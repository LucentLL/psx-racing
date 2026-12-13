using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using PSXRacing;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE HOUSE MENU's pictures (2026-12-13): the new tab strip on MAIN, the
    /// INVENTORY page, the COMPUTER (the dial-up, the city map, a web page of
    /// each kind) and the PHONE (the list, a call from a web page, an event
    /// sign-up), then the calendar with the booking the phone made - at a wide
    /// phone, 16:9, 4:3 and the owner's 2000x1077 window. Every picture logs
    /// its clipped text and pad reach (LifeHomePreview's reports) and its
    /// control overlaps (NavScrollPreview's check).
    ///   menu: PSX Racing/Preview House Menu -> Screenshots/homepc
    /// </summary>
    public static class HomePcPreview
    {
        static readonly (string name, int w, int h)[] Sizes =
        {
            ("phone_wide", 1998, 891),
            ("landscape_16x9", 1280, 720),
            ("tablet_4x3", 1024, 768),
            ("owner_2000x1077", 2000, 1077),
        };

        static int fails;
        static void Fail(string s) { fails++; Debug.LogError("[HomePcPreview] FAIL " + s); }

        static void Overlaps(LifeHomeScreen screen, string where)
        {
            var body = typeof(LifeHomeScreen).GetField("body", BindingFlags.NonPublic | BindingFlags.Instance)
                ?.GetValue(screen) as RectTransform;
            if (body == null) { Fail(where + " no body"); return; }
            if (NavScrollPreview.ReportControlOverlap(body.root, where) > 0) Fail(where + " a control or text over a control");
        }

        static void Shoot(string outDir, string label, string tab, (string, object)[] fields = null, float scrollTo = 1f) =>
            LifeHomePreview.Shoot(outDir, label, tab, scrollTo: scrollTo, sizes: Sizes, fields: fields, probe: Overlaps);

        [MenuItem("PSX Racing/Preview House Menu")]
        public static void Capture()
        {
            string root = Directory.GetParent(Application.dataPath).FullName;
            string outDir = Path.Combine(root, "Screenshots", "homepc");
            Directory.CreateDirectory(outDir);
            foreach (var f in Directory.GetFiles(outDir, "*.png")) File.Delete(f);
            fails = 0;
            bool menuWas = HomeMenu.On, onlineWas = LifeHomeScreen.PcOnline;
            try
            {
                HomeMenu.On = true;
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
                car.fuel = 95f;
                s.activeCar = car.id;
                s.money = 9000;
                s.racingRep = 12f;
                s.blInvited = false;
                Junkyard.RefreshStock(s);
                CarMarket.RefreshListings(s);
                CarMarket.RefreshLot(s);
                var jp = Clubs.ById("japanese");
                Clubs.Invite(s, jp, "preview");
                Places.Learn(s, Clubs.ById("american"), "preview");
                Events.Post(s, 1, "US74 R1: BUCK (AMERICAN) WINS");
                Clubs.Post(s, 1, "JAPANESE CLUB: KENJI TAKES THE BOARD");
                Duty.lastNotice = null;
                Places.lastHeard = null;
                LifeSimManager.Save();
                Debug.Log("[HomePcPreview] career: " + car.displayName + ", knows " + Places.Known(s).Count + " places");

                // ---- the house menu's strip, and the inventory ----
                LifeHomePreview.Shoot(outDir, "house_main", "main", mustFit: true, sizes: Sizes, probe: Overlaps);
                Shoot(outDir, "house_inventory", "inventory");
                Shoot(outDir, "house_mycars", "garage");

                // ---- the computer ----
                LifeHomeScreen.PcOnline = false;
                Shoot(outDir, "pc_dial", "computer", new (string, object)[] { ("pcDialStep", 1) });
                LifeHomeScreen.PcOnline = true;
                Shoot(outDir, "pc_map", "computer", new (string, object)[] { ("pcView", "map") });
                Shoot(outDir, "pc_map_end", "computer", new (string, object)[] { ("pcView", "map") }, scrollTo: 0f);
                foreach (var id in new[] { "junkyard", "dealer", "herald", "mechanic", "paint", "tow", "taxi", "club:japanese", "event:rookie" })
                {
                    string tag = id.Replace(":", "_");
                    Shoot(outDir, "pc_site_" + tag, "computer", new (string, object)[] { ("pcView", "site"), ("pcPlace", id) });
                    Shoot(outDir, "pc_site_" + tag + "_end", "computer",
                        new (string, object)[] { ("pcView", "site"), ("pcPlace", id) }, scrollTo: 0f);
                }

                // ---- the phone ----
                Shoot(outDir, "phone_list", "phone");
                Shoot(outDir, "phone_list_end", "phone", scrollTo: 0f);
                Shoot(outDir, "phone_junkyard_from_web", "phone",
                    new (string, object)[] { ("phonePlace", "junkyard"), ("phoneFrom", "computer") });
                Shoot(outDir, "phone_mechanic", "phone", new (string, object)[] { ("phonePlace", "mechanic") });
                Shoot(outDir, "phone_herald", "phone", new (string, object)[] { ("phonePlace", "herald") });
                Shoot(outDir, "phone_club_invited", "phone", new (string, object)[] { ("phonePlace", "club:japanese") });
                Shoot(outDir, "phone_event", "phone", new (string, object)[] { ("phonePlace", "event:rookie") });
                // The tow truck and the taxi (HomeCalls), and the lot as the cab leaves the player on it.
                Shoot(outDir, "phone_tow", "phone", new (string, object)[] { ("phonePlace", "tow") });
                Shoot(outDir, "phone_taxi", "phone", new (string, object)[] { ("phonePlace", "taxi") });
                HomeCalls.TaxiVisitOrd = Duty.NowOrd(s);
                Shoot(outDir, "dealer_by_taxi", "dealer", new (string, object)[] { ("phoneDoor", "dealer") });
                HomeCalls.TaxiVisitOrd = -1;
                // The yard's order page as the phone opens it (BACK is the phone).
                Shoot(outDir, "phone_junkyard_desk", "junkyard", new (string, object)[] { ("phoneDoor", "junkyard") });

                // ---- a booking by phone, and the calendar that has it ----
                bool ok = Events.SignUp(s, Events.ById("rookie"), out string line);
                Debug.Log("[HomePcPreview] sign-up by the phone's call: " + ok + " - " + line);
                if (!ok) Fail("the ROOKIE CUP sign-up was refused: " + line);
                Duty.lastNotice = null;
                LifeSimManager.Save();
                Shoot(outDir, "phone_event_signed", "phone", new (string, object)[] { ("phonePlace", "event:rookie") });
                LifeHomePreview.Shoot(outDir, "calendar_week_after_call", "main", calView: "Week", sizes: Sizes, probe: Overlaps);

                // ---- the unlock ----
                Places.Learn(s, Places.TestPlaceId, "debug");
                Places.lastHeard = null;
                LifeSimManager.Save();
                Shoot(outDir, "pc_map_unlocked", "computer", new (string, object)[] { ("pcView", "map") });

                // ---- the old tabs, the switch OFF: a no-change check ----
                HomeMenu.On = false;
                LifeHomePreview.Shoot(outDir, "old_main_switch_off", "main", mustFit: true, sizes: Sizes, probe: Overlaps);
                LifeHomePreview.Shoot(outDir, "old_news_switch_off", "news", sizes: Sizes, probe: Overlaps);
            }
            finally
            {
                HomeMenu.On = menuWas;
                LifeHomeScreen.PcOnline = onlineWas;
                MenuKit.ScreenSizeOverride = Vector2.zero;
                RaceHandoff.ClearAll();
                Duty.lastNotice = null;
                Places.lastHeard = null;
            }
            Debug.Log("[HomePcPreview] DONE, " + fails + " FAIL(s)");
        }
    }
}
