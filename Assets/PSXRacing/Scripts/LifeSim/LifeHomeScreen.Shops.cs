using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// THE COUNTER (round SHOPS, 2026-12-13, save v32, LAB homemenu NEW).
    ///
    /// The owner: "I'd like car purchases and payments for services to be done
    /// in person (on-site) not over computer or phone." The shop pages (the
    /// mechanic's, the paint shop's, the inspections) are ONE set of pages:
    /// at home they say where the work is done and offer the two ways to get
    /// the car there (DRIVE IT THERE, CALL THE TOW TRUCK); at the counter
    /// (CarWhere.HerePlace: walked in from the forecourt, or set down by the
    /// cab) with the car there, the same rows take the money. The rows' gate
    /// is CarWhere.RefuseWork -> CarWhere.CounterRefusal; this file only draws
    /// the panel above them. Generic over service places: a place's kind says
    /// which counter it is.
    /// </summary>
    public partial class LifeHomeScreen
    {
        /// <summary>Why this car cannot be driven to a shop now, or null.</summary>
        string DriveThereRefusal(OwnedCar car)
        {
            if (car == null) return "no car";
            if (CarWhere.Away(S, car)) return "it is at " + PhoneTalk.Sentence(CarWhere.WhereName(S, car));
            if (CrashFates.Undrivable(car)) return "it won't drive";
            if (Town.TownReturn.Pending || HomeCalls.ByTaxi(S)) return "you are out";
            return LifeRules.DriveRefusal(S, car);
        }

        /// <summary>
        /// The panel above a shop page's rows (house menu on only). Returns
        /// nothing: the rows grey themselves through RefuseWork.
        /// </summary>
        void CounterPanel(ref float y, OwnedCar car, int venue)
        {
            if (!HomeMenu.On || car == null || venue <= CarWhere.VenueDiy) return;
            var here = CarWhere.HerePlace(S);
            float bw = Mathf.Min(ColW, 560f);
            float half = (bw - 12f) * 0.5f;
            float bx = MenuKit.ColLeft(ColL, bw);
            var st = CarWhere.StandPlace(S, car);
            bool atCounter = here != null && CarWhere.VenueOfKind(here.kind) == venue;

            if (!atCounter)
            {
                bool standsHere = st != null && CarWhere.VenueOfKind(st.kind) == venue;
                string shop = standsHere ? st.name : CarWhere.ShopNameOf(venue);
                string line = "PAID IN PERSON at " + shop + ", with the car there.";
                if (st != null) line += " The car is at " + st.name + " - " + CarWhere.ReadyLabel(S, car).ToLowerInvariant() + ".";
                // round MENU-OPEN: a waiting car can be fetched in another one.
                if (st != null && CarWhere.WaitingAt(S, car) && S.cars != null && S.cars.Count > 1)
                    line += " Take a cab there, or drive another car there and swap.";
                // integrate1: a known hidden shop of this kind has no forecourt in the town.
                if (st == null)
                    foreach (var hp in Places.Listed(S))
                        if (CarWhere.IsServicePlace(hp) && !hp.isPublic && CarWhere.VenueOfKind(hp.kind) == venue)
                            line += Relations.Drivable(S, hp)   // round MENU-OPEN: by road too
                                ? " Also " + hp.name + ": no sign - drive it there (its door is marked in town), or have it towed there and take a cab."
                                : " Also " + hp.name + ": no forecourt - have the car towed there and take a cab.";
                MenuKit.Para(body, line, MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(ColL, y), out float lh,
                    TextAnchor.UpperLeft, MenuKit.Accent, ColW);
                y -= lh + 10f;
                if (standsHere)
                {
                    string no = HomeCalls.TaxiRefusal(S);
                    var stCap = st;
                    var cab = MenuKit.Button(body, no == null ? "TAKE A CAB THERE - " + MenuKit.Money(HomeCalls.TaxiReturnFare) + " THERE AND BACK"
                                                             : "TAKE A CAB THERE - " + no.ToUpperInvariant(),
                        new Vector2(0.5f, 1f), new Vector2(bx, y), new Vector2(bw, 46f),
                        no == null ? Timed("THE CAB THERE AND BACK", "GO ANYWAY", () =>
                        {
                            string err = HomeCalls.TaxiToPlace(S, stCap, CarWhere.PageOf(stCap));
                            if (err != null) { Toast(err.ToUpperInvariant()); return; }
                            garageCarId = car.id;
                            paintPick = -1;
                            LifeSimManager.Save();
                            tab = CarWhere.PageOf(stCap);
                            Rebuild();
                            Toast("THE CAB SETS YOU DOWN AT " + stCap.name);
                        }) : null, 16, no == null ? GoBg : MenuKit.BtnBgDisabled);
                    cab.gameObject.name = "Btn_counter_cab";
                    MenuKit.FitOneLine(cab.GetComponentInChildren<UnityEngine.UI.Text>(), bw - 20f);
                    y -= 54f;
                    return;
                }
                if (st != null) return;   // at another shop: fetch it from there first
                string noDrive = DriveThereRefusal(car);
                var drive = MenuKit.Button(body, noDrive == null ? "DRIVE IT THERE" : "DRIVE IT THERE - " + noDrive.ToUpperInvariant(),
                    new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(ColL, half), y), new Vector2(half, 46f),
                    noDrive == null ? (UnityEngine.Events.UnityAction)(() =>
                    {
                        S.activeCar = car.id;
                        LifeSimManager.Save();
                        tab = "drive";
                        Rebuild();
                        Relations.DriveDest = "";
                        Toast("DRIVE TO THE SHOPS AND WALK IN AT " + shop);
                    }) : null, 15, noDrive == null ? GoBg : MenuKit.BtnBgDisabled);
                drive.gameObject.name = "Btn_counter_drive";
                MenuKit.FitOneLine(drive.GetComponentInChildren<UnityEngine.UI.Text>(), half - 16f);
                var tow = MenuKit.Button(body, "CALL THE TOW TRUCK", new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(ColL + half + 12f, half), y),
                    new Vector2(half, 46f), () =>
                    {
                        if (OverOn)
                        {
                            PhoneRing("tow", PhoneLine.AboutCar, car.id);
                            if (OverUp) { towDest = CarWhere.DefaultPlaceId(venue); towStep = 2; }   // (what he will say, once they answer)
                            return;
                        }
                        towCarId = car.id;
                        towDest = CarWhere.DefaultPlaceId(venue);
                        phonePlace = "tow";
                        towStep = 2;   // round MENUS-1217: the car and the place are chosen here, so the call opens on its summary
                        phoneFrom = "";
                        phoneSaid = "";
                        tab = "phone";
                        Rebuild();
                    }, 15);
                tow.gameObject.name = "Btn_counter_tow";
                MenuKit.FitOneLine(tow.GetComponentInChildren<UnityEngine.UI.Text>(), half - 16f);
                y -= 54f;
                HiddenDriveRows(ref y, bx, bw, car, venue);   // round MENU-OPEN
                return;
            }

            // ---- at the counter ----
            MenuKit.FitOneLine(MenuKit.Label(body, "AT THE COUNTER - " + here.name, MenuKit.Tiny, new Vector2(0.5f, 1f),
                new Vector2(ColL, y), TextAnchor.MiddleLeft, MenuKit.Good, ColW, height: 24f, bold: true), ColW);
            y -= 30f;
            // integrate1: the place's deal, said once above the rows its factor prices.
            RelationsDealLine(here.id, ref y);
            var drivenIn = DrivenHere();
            if (drivenIn != null && drivenIn != car && CarWhere.WaitingAt(S, car) && CarWhere.CarAt(S, car, here))
            {
                // round MENU-OPEN: arrived in another car - drive this one home, leave that one.
                SwapButton(ref y, bx, bw, car, drivenIn, here);
            }
            else if (CarWhere.WaitingAt(S, car) && CarWhere.CarAt(S, car, here))
            {
                bool dead = CrashFates.Undrivable(car);
                var go = MenuKit.Button(body, dead ? "READY FOR PICKUP - IT WON'T DRIVE: CALL THE TOW TRUCK"
                    : ShopTalk.BillOf(S, car) > 0 ? "PAY " + MenuKit.Money(ShopTalk.BillOf(S, car)) + " - READY FOR PICKUP, DRIVE IT HOME" : "READY FOR PICKUP - DRIVE IT HOME",   // v36: what was ordered by phone
                    new Vector2(0.5f, 1f), new Vector2(bx, y), new Vector2(bw, 46f),
                    !dead && HomeCalls.ByTaxi(S) ? (UnityEngine.Events.UnityAction)(() =>
                    {
                        string err = HomeCalls.CollectAndDriveHome(S, car);
                        LifeSimManager.Save();
                        if (err == null) tab = "garage";
                        Rebuild();
                        Toast(err != null ? err.ToUpperInvariant() : ShortCarName(car).ToUpperInvariant() + " COLLECTED - DRIVEN HOME");
                    }) : null, 16, !dead && HomeCalls.ByTaxi(S) ? GoBg : MenuKit.BtnBgDisabled);
                go.gameObject.name = "Btn_counter_collect";
                MenuKit.FitOneLine(go.GetComponentInChildren<UnityEngine.UI.Text>(), bw - 20f);
                y -= 54f;
            }
            else if (Town.TownReturn.Pending && Town.TownReturn.CarId == car.id && st == null && CarWhere.AwayJob(S, car) == null)
            {
                bool can = S.money >= HomeCalls.TaxiOneWayFare;
                var hereCap = here;
                var leave = MenuKit.Button(body, "LEAVE IT HERE, CAB HOME - " + MenuKit.Money(HomeCalls.TaxiOneWayFare),
                    new Vector2(0.5f, 1f), new Vector2(bx, y), new Vector2(bw, 46f),
                    can ? Timed("THE CAB HOME", "GO HOME ANYWAY", () =>
                    {
                        string err = HomeCalls.LeaveAndCabHome(S, car, hereCap);
                        LifeSimManager.Save();
                        if (err == null) tab = "garage";
                        Rebuild();
                        Toast(err != null ? err.ToUpperInvariant() : ShortCarName(car).ToUpperInvariant() + " LEFT AT " + hereCap.name + " - CAB HOME");
                    }) : null, 16, can ? (Color?)null : MenuKit.BtnBgDisabled);
                leave.gameObject.name = "Btn_counter_leave";
                MenuKit.FitOneLine(leave.GetComponentInChildren<UnityEngine.UI.Text>(), bw - 20f);
                y -= 54f;
                SwapRowsFor(ref y, bx, bw, car, here);   // round MENU-OPEN: or go home in one that waits here
            }
            else if (!CarWhere.CarAt(S, car, here))
            {
                MenuKit.Para(body, "Your " + ShortCarName(car) + " is not here (" + PhoneTalk.Sentence(CarWhere.WhereName(S, car)) +
                    "). Have it towed in, or drive it in.", MenuKit.Tiny, new Vector2(0.5f, 1f), new Vector2(ColL, y), out float nh,
                    TextAnchor.UpperLeft, MenuKit.Bad, ColW);
                y -= nh + 10f;
            }
        }
    }
}
