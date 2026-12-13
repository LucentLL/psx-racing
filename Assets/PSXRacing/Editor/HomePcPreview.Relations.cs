using System.IO;
using UnityEditor;
using UnityEngine;
using PSXRacing;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ROUND RELATIONS' pictures (2026-12-13): the city map with places at
    /// different standings and its legend (and the same map with the LAB row
    /// off, for the OLD side), a place's page with its standing line, each
    /// hidden shop's page, the phone list with their numbers, the yard's
    /// counter at a TRUSTED driver's prices, and the debug row - at the house
    /// menu's four sizes, with its three reports (clipped text, pad reach,
    /// control overlaps).
    ///   menu: PSX Racing/Preview Relations -> Screenshots/relations
    /// </summary>
    public static partial class HomePcPreview
    {
        static void Stand(LifeState s, string id, int points, int good, int bad) =>
            s.relations.standing.Add(new PlaceStanding { id = id, points = points, good = good, bad = bad, lastDay = s.day });

        [MenuItem("PSX Racing/Preview Relations")]
        public static void CaptureRelations()
        {
            string root = Directory.GetParent(Application.dataPath).FullName;
            string outDir = Path.Combine(root, "Screenshots", "relations");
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
                car.fuel = 60f;
                s.activeCar = car.id;
                s.money = 9000;
                Junkyard.RefreshStock(s);
                CarMarket.RefreshListings(s);
                CarMarket.RefreshLot(s);
                Clubs.Invite(s, Clubs.ById("japanese"), "preview");
                Duty.lastNotice = null;
                Places.lastHeard = null;
                LifeSimManager.Save();

                // ---- day one: every business neutral ----
                Shoot(outDir, "map_all_neutral", "computer", new (string, object)[] { ("pcView", "map") });
                Shoot(outDir, "site_dealer_neutral", "computer", new (string, object)[] { ("pcView", "site"), ("pcPlace", "dealer") });

                // ---- a career with a history: one place at each level, one hidden shop known ----
                Stand(s, "junkyard", Relations.TrustedAt, 3, 0);
                Stand(s, "dealer", Relations.GoodAt, 1, 0);
                Stand(s, "paint", Relations.PoorAt, 0, 1);
                Stand(s, "taxi", Relations.BadAt, 0, 3);
                Stand(s, "tow", Relations.GoodAt + 1, 2, 1);
                Places.Learn(s, Relations.NightShiftId, "a special delivery");
                Stand(s, Relations.NightShiftId, Relations.SpecialStartPoints, 1, 0);
                s.relations.drops = 11; s.relations.goodDrops = 7; s.relations.goodRun = 1;
                Places.lastHeard = null;
                LifeSimManager.Save();
                Shoot(outDir, "map_standings", "computer", new (string, object)[] { ("pcView", "map") });
                Shoot(outDir, "map_standings_end", "computer", new (string, object)[] { ("pcView", "map") }, scrollTo: 0f);
                foreach (var id in new[] { "junkyard", "dealer", "mechanic", "paint", "tow", "taxi", "herald", Relations.NightShiftId })
                {
                    Shoot(outDir, "site_" + id, "computer", new (string, object)[] { ("pcView", "site"), ("pcPlace", id) });
                    Shoot(outDir, "site_" + id + "_end", "computer",
                        new (string, object)[] { ("pcView", "site"), ("pcPlace", id) }, scrollTo: 0f);
                }
                Shoot(outDir, "phone_list_one_hidden", "phone");
                Shoot(outDir, "phone_list_one_hidden_end", "phone", null, 0f);
                Shoot(outDir, "phone_nightshift", "phone", new (string, object)[] { ("phonePlace", Relations.NightShiftId) });
                HomeCalls.TaxiVisitOrd = Duty.NowOrd(s);
                Shoot(outDir, "yard_counter_trusted", "junkyard", new (string, object)[] { ("phoneDoor", "junkyard") });
                Shoot(outDir, "dealer_counter_good", "dealer", new (string, object)[] { ("phoneDoor", "dealer") });
                HomeCalls.TaxiVisitOrd = -1;
                Shoot(outDir, "phone_taxi_bad_standing", "phone", new (string, object)[] { ("phonePlace", "taxi") });
                Shoot(outDir, "phone_tow_good_standing", "phone", new (string, object)[] { ("phonePlace", "tow") });

                // ---- both hidden shops known ----
                Places.Learn(s, Relations.SprayId, "a special delivery");
                Stand(s, Relations.SprayId, Relations.SpecialStartPoints, 1, 0);
                Places.lastHeard = null;
                LifeSimManager.Save();
                Shoot(outDir, "map_both_hidden_known", "computer", new (string, object)[] { ("pcView", "map") });
                Shoot(outDir, "map_both_hidden_known_end", "computer", new (string, object)[] { ("pcView", "map") }, scrollTo: 0f);
                Shoot(outDir, "site_" + Relations.SprayId, "computer", new (string, object)[] { ("pcView", "site"), ("pcPlace", Relations.SprayId) });
                Shoot(outDir, "phone_" + Relations.SprayId, "phone", new (string, object)[] { ("phonePlace", Relations.SprayId) });

                // ---- the debug row (OPTIONS, a debug career) ----
                s.debugMode = true;
                Shoot(outDir, "options_debug_row", "options");
                Shoot(outDir, "options_debug_row_end", "options", null, 0f);
                s.debugMode = false;

                // ---- the LAB row off: the same career, the map as it was ----
                Relations.On = false;
                Shoot(outDir, "old_map_switch_off", "computer", new (string, object)[] { ("pcView", "map") });
                Shoot(outDir, "old_site_junkyard_switch_off", "computer", new (string, object)[] { ("pcView", "site"), ("pcPlace", "junkyard") });
                Shoot(outDir, "old_phone_list_switch_off", "phone");
                Shoot(outDir, "old_phone_list_switch_off_end", "phone", null, 0f);
                Relations.On = true;
            }
            finally
            {
                HomeMenu.On = menuWas;
                Relations.On = relWas;
                LifeHomeScreen.PcOnline = onlineWas;
                HomeCalls.TaxiVisitOrd = -1;
                MenuKit.ScreenSizeOverride = Vector2.zero;
                RaceHandoff.ClearAll();
                Duty.lastNotice = null;
                Places.lastHeard = null;
            }
            Debug.Log("[HomePcPreview] RELATIONS DONE, " + fails + " FAIL(s)");
        }
    }
}
