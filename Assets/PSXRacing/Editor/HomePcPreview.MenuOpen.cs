using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using PSXRacing;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ROUND MENU-OPEN's pictures (2026-12-13): the yard's hold on the phone
    /// (the offer, the racks, a rack's parts, the hold), the yard's web page
    /// and counter with HELD FOR YOU, the swap at a counter (on either car's
    /// page), the shop pages and web pages of a hidden shop with the road to
    /// it, the departure screen with one and two hidden shops, and the pause
    /// menu's covered rows - at the house menu's four sizes, with its reports.
    ///   menu: PSX Racing/Preview Menu Open -> Screenshots/menuopen
    /// </summary>
    public static partial class HomePcPreview
    {
        [MenuItem("PSX Racing/Preview Menu Open")]
        public static void CaptureMenuOpen()
        {
            string root = Directory.GetParent(Application.dataPath).FullName;
            string outDir = Path.Combine(root, "Screenshots", "menuopen");
            Directory.CreateDirectory(outDir);
            foreach (var f in Directory.GetFiles(outDir, "*.png")) File.Delete(f);
            fails = 0;
            bool menuWas = HomeMenu.On, onlineWas = LifeHomeScreen.PcOnline, relWas = Relations.On;
            try
            {
                HomeMenu.On = true;
                Relations.On = true;
                LifeHomeScreen.PcOnline = true;
                LifeSimManager.DeleteSave();
                LifeSimManager.StartNewGame("VINCE", 25, LifeRules.DefaultJobIndex);
                var s = LifeSimManager.State;
                CarSpec spec = null, spec2 = null;
                foreach (var c in CarCatalog.All)
                    if (!c.IsRaceCar && !c.IsRallyCar && c.origin == "jpn" && CarSpec.ToHp(c.hp) <= 170 &&
                        PSXRacing.OnFoot.CarShell.DefFor(c) != null)
                    {
                        if (spec == null) spec = c;
                        else if (spec2 == null || c.name.Length > spec2.name.Length) spec2 = c;   // the longest name for the swap's button
                    }
                if (spec == null || spec2 == null) { Fail("no cars"); return; }
                s.cars.Clear();
                var carA = CarMarket.MakeOwnedCar(s, spec, 92, 3000f, spec.price);
                if (!s.cars.Contains(carA)) s.cars.Add(carA);
                var carB = CarMarket.MakeOwnedCar(s, spec2, 80, 20000f, spec2.price);
                if (!s.cars.Contains(carB)) s.cars.Add(carB);
                carA.fuel = 95f;
                carB.fuel = 80f;
                s.activeCar = carA.id;
                s.money = 9000;
                Junkyard.RefreshStock(s);
                Duty.lastNotice = null;
                Places.lastHeard = null;
                LifeSimManager.Save();
                (string, object)[] Site(string id) => new (string, object)[] { ("pcView", "site"), ("pcPlace", id) };
                (string, object)[] Gc(OwnedCar c) => new (string, object)[] { ("garageCarId", c.id) };

                // ---- 1. the hold ----
                Shoot(outDir, "hold_phone_offer", "phone", new (string, object)[] { ("phonePlace", "junkyard") });
                Shoot(outDir, "hold_phone_racks", "phone", new (string, object)[] { ("phonePlace", "junkyard"), ("phoneHoldShelf", -2),
                    ("phoneSaid", "\"One part, until we close tomorrow. You pay when you come for it. Which rack?\"") });
                Shoot(outDir, "hold_phone_parts", "phone", new (string, object)[] { ("phonePlace", "junkyard"), ("phoneHoldShelf", 0), ("phoneSaid", "\"Which one?\"") });
                Shoot(outDir, "hold_phone_parts_end", "phone", new (string, object)[] { ("phonePlace", "junkyard"), ("phoneHoldShelf", 0), ("phoneSaid", "\"Which one?\"") }, scrollTo: 0f);
                YardPart longest = null;
                foreach (var p in s.junkyard) if (longest == null || p.label.Length > longest.label.Length) longest = p;
                if (longest == null) { Fail("the yard is empty"); return; }
                string holdErr = Junkyard.Hold(s, longest);
                if (holdErr != null) Fail("the hold was refused: " + holdErr);
                LifeSimManager.Save();
                Shoot(outDir, "hold_phone_held", "phone", new (string, object)[] { ("phonePlace", "junkyard"),
                    ("phoneSaid", "\"It has your name on it until we close on " + LifeRules.LogDate(longest.heldUntil) + ". Cash at the counter.\"") });
                Shoot(outDir, "hold_pc_site_yard", "computer", Site("junkyard"));
                Shoot(outDir, "hold_pc_site_yard_end", "computer", Site("junkyard"), scrollTo: 0f);
                HomeCalls.TaxiToPlace(s, Places.ById("junkyard"), "junkyard");
                Shoot(outDir, "hold_yard_counter", "junkyard");
                Shoot(outDir, "hold_yard_counter_mid", "junkyard", scrollTo: 0.5f);
                Shoot(outDir, "hold_yard_counter_end", "junkyard", scrollTo: 0f);
                HomeCalls.TaxiVisitOrd = -1;
                Junkyard.DropHold(s);

                // ---- 2. the swap ----
                carA.standAt = "mechanic";   // waits there, its work done
                s.activeCar = carB.id;
                LifeSimManager.Save();
                Shoot(outDir, "swap_service_at_home_car_waits", "service", Gc(carA));
                Town.TownReturn.Pending = true;
                Town.TownReturn.VenueName = CarWhere.MechanicName;
                Town.TownReturn.CarId = carB.id;
                Shoot(outDir, "swap_counter_on_driven_car", "service", Gc(carB));
                Shoot(outDir, "swap_counter_on_waiting_car", "service", Gc(carA));
                Town.TownReturn.Clear();
                carA.standAt = "";
                s.activeCar = carA.id;

                // ---- 4. the hidden shops by road ----
                // OLD side of the departure screen: no hidden shop known, the row as it was.
                var departOld = typeof(LifeHomePreview).GetMethod("ShootDepart", BindingFlags.NonPublic | BindingFlags.Static);
                if (departOld != null) departOld.Invoke(null, new object[] { outDir, "hidden_depart_none", Sizes, false });
                Places.Learn(s, Relations.NightShiftId, "preview", quiet: true);
                Places.lastHeard = null;
                LifeSimManager.Save();
                Shoot(outDir, "hidden_service_at_home", "service", Gc(carA));
                Shoot(outDir, "hidden_pc_site_nightshift", "computer", Site(Relations.NightShiftId));
                Shoot(outDir, "hidden_pc_site_nightshift_end", "computer", Site(Relations.NightShiftId), scrollTo: 0f);
                var depart = typeof(LifeHomePreview).GetMethod("ShootDepart", BindingFlags.NonPublic | BindingFlags.Static);
                if (depart == null) Fail("no LifeHomePreview.ShootDepart");
                else depart.Invoke(null, new object[] { outDir, "hidden_depart_one", Sizes, false });
                Places.Learn(s, Relations.SprayId, "preview", quiet: true);
                Places.lastHeard = null;
                LifeSimManager.Save();
                Shoot(outDir, "hidden_paint_at_home", "paint", Gc(carA));
                Shoot(outDir, "hidden_pc_site_unit9", "computer", Site(Relations.SprayId));
                Shoot(outDir, "hidden_pc_site_unit9_end", "computer", Site(Relations.SprayId), scrollTo: 0f);
                if (depart != null) depart.Invoke(null, new object[] { outDir, "hidden_depart_two", Sizes, false });
                // The hidden shop's counter after driving in (the door sets the forecourt, as GoToShop does).
                Town.TownReturn.Pending = true;
                Town.TownReturn.VenueName = Places.ById(Relations.NightShiftId).name;
                Town.TownReturn.CarId = carA.id;
                Shoot(outDir, "hidden_nightshift_counter_driven", "service", Gc(carA));
                Town.TownReturn.Clear();

                // ---- 3. the insurer on the road: the pause menu's two rows ----
                PauseMenu.PreviewCoverWords = "COVERED - 1 OF 2 LEFT";
                DebugBenchPreview.ShootPause(outDir, "pause_covered");
                PauseMenu.PreviewCoverWords = null;
                DebugBenchPreview.ShootPause(outDir, "pause_not_covered");
                Debug.Log("[HomePcPreview] MENU OPEN DONE fails " + fails);
            }
            finally
            {
                PauseMenu.PreviewCoverWords = null;
                HomeMenu.On = menuWas;
                Relations.On = relWas;
                LifeHomeScreen.PcOnline = onlineWas;
                MenuKit.ScreenSizeOverride = Vector2.zero;
                Town.TownReturn.Clear();
                HomeCalls.TaxiVisitOrd = -1;
                RaceHandoff.ClearAll();
            }
        }
        /// <summary>
        /// The yard's page with the row whose second line used to run past the
        /// row at 4:3 (a spare for the shelf that also carries a fault risk),
        /// held for the player: 3 scroll positions x 4 sizes.
        ///   menu: PSX Racing/Preview Yard Row -> Screenshots/menuopen_yard
        /// </summary>
        [MenuItem("PSX Racing/Preview Yard Row")]
        public static void CaptureYardRow()
        {
            string root = Directory.GetParent(Application.dataPath).FullName;
            string outDir = Path.Combine(root, "Screenshots", "menuopen_yard");
            Directory.CreateDirectory(outDir);
            foreach (var f in Directory.GetFiles(outDir, "*.png")) File.Delete(f);
            fails = 0;
            bool menuWas = HomeMenu.On, onlineWas = LifeHomeScreen.PcOnline, relWas = Relations.On;
            try
            {
                HomeMenu.On = true;
                Relations.On = true;
                LifeHomeScreen.PcOnline = true;
                LifeSimManager.DeleteSave();
                LifeSimManager.StartNewGame("VINCE", 25, LifeRules.DefaultJobIndex);
                var s = LifeSimManager.State;
                CarSpec spec = null;
                foreach (var c in CarCatalog.All)
                    if (!c.IsRaceCar && !c.IsRallyCar && c.origin == "jpn" && CarSpec.ToHp(c.hp) <= 170 &&
                        PSXRacing.OnFoot.CarShell.DefFor(c) != null) { spec = c; break; }
                if (spec == null) { Fail("no car"); return; }
                s.cars.Clear();
                var car = CarMarket.MakeOwnedCar(s, spec, 92, 3000f, spec.price);
                if (!s.cars.Contains(car)) s.cars.Add(car);
                s.activeCar = car.id;
                s.money = 9000;
                Junkyard.RefreshStock(s);
                Duty.lastNotice = null;
                Places.lastHeard = null;
                // The longest second line: a spare for the shelf with a fault risk.
                YardPart longest = null;
                int best = -1;
                bool placed = false;
                foreach (var p in s.junkyard)
                {
                    var q = Junkyard.GetQuote(s, car, spec, p);
                    if (q.available) continue;
                    int len = (q.blockedReason ?? "").Length + (p.donorHint ?? "").Length + (q.risk > 0 ? 40 : 0);
                    if (len > best) { best = len; longest = p; }
                }
                if (longest == null) { Fail("no spare-only part on the racks"); return; }
                for (int g = longest.grade; g > 5 && Junkyard.GetQuote(s, car, spec, longest).risk <= 0; g -= 10) { longest.grade = g; placed = true; }
                var lq = Junkyard.GetQuote(s, car, spec, longest);
                Debug.Log("[HomePcPreview] yard row: " + longest.label + " on shelf " + longest.shelf + ", risk " + lq.risk + "%, reason '" + lq.blockedReason +
                          "', hint '" + longest.donorHint + "'" + (placed ? " (PLACED: its grade was lowered to " + longest.grade + " so it carries a risk)" : ""));
                Junkyard.Hold(s, longest);
                LifeSimManager.Save();
                HomeCalls.TaxiToPlace(s, Places.ById("junkyard"), "junkyard");
                Shoot(outDir, "yardrow_top", "junkyard");
                Shoot(outDir, "yardrow_mid", "junkyard", scrollTo: 0.5f);
                Shoot(outDir, "yardrow_end", "junkyard", scrollTo: 0f);
                Debug.Log("[HomePcPreview] YARD ROW DONE fails " + fails);
            }
            finally
            {
                HomeMenu.On = menuWas;
                Relations.On = relWas;
                LifeHomeScreen.PcOnline = onlineWas;
                MenuKit.ScreenSizeOverride = Vector2.zero;
                Town.TownReturn.Clear();
                HomeCalls.TaxiVisitOrd = -1;
            }
        }
    }
}
