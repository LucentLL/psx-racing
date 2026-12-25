using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE PHONE AS CONVERSATIONS, every screen as a picture (EDITOR, outside play mode): who to call, the call about the towed
    /// car, the estimate, prices, picking, the order with the answers in brackets, ready and the bill, the answering machine, the
    /// ringing phone, their tape at night, the engine, the dealer, the other numbers, and the old page after the same tow.
    ///   PSX_PHONE_SHOTS = names (comma list, a part is enough; empty: all)   PSX_PHONE_SIZES = his,720,phone,43,tall
    ///   -> Screenshots/phone1224, PSXRacing_phone1224.txt (clipped text, overlaps, what a pad cannot reach)
    /// </summary>
    public static partial class HomePcPreview
    {
        static readonly (string name, int w, int h)[] PhoneSizes =
        {
            ("his", 2572, 1447), ("720", 1280, 720), ("phone", 2400, 1080), ("43", 1600, 1200), ("tall", 2560, 1080),
        };

        public static void CapturePhone()
        {
            string root = Directory.GetParent(Application.dataPath).FullName, outDir = Path.Combine(root, "Screenshots", "phone1224");
            Directory.CreateDirectory(outDir);
            string only = System.Environment.GetEnvironmentVariable("PSX_PHONE_SHOTS") ?? "", sz = System.Environment.GetEnvironmentVariable("PSX_PHONE_SIZES") ?? "";
            var sizes = PhoneSizes.Where(x => sz == "" || sz.Split(',').Contains(x.name)).ToArray();
            var log = new System.Text.StringBuilder();
            void Hear(string msg, string stack, LogType type)
            {
                if (msg.Contains("] CLIP ") || msg.Contains("UNREACHABLE") || msg.Contains("FAIL") || msg.Contains("SCROLLS") || type == LogType.Exception || type == LogType.Error)
                    log.AppendLine("  ! " + msg.Split('\n')[0]);
            }
            Application.logMessageReceived += Hear;
            bool menuWas = HomeMenu.On, onWas = ShopTalk.On;
            fails = 0;
            int shots = 0;
            LifeState s = null;
            OwnedCar car = null, other = null;

            // ---- the career: two cars, his money, the shop's standing ----
            void Career(int money, params string[] faults)
            {
                LifeSimManager.DeleteSave();
                LifeSimManager.StartNewGame("VINCE", 25, LifeRules.DefaultJobIndex);
                s = LifeSimManager.State;
                s.day = 40; s.slotIndex = 2; s.jobFrom = Duty.Ord(400, 0);
                s.money = money;
                s.cars.Clear();
                s.pendingParts.Clear();
                var civic = CarCatalog.All.FirstOrDefault(c => c.id.Contains("civic_sir_ii__eg")) ?? CarCatalog.All.First(c => !c.IsRaceCar && c.origin == "jpn");
                var second = CarCatalog.All.FirstOrDefault(c => c.id.Contains("subaru_impreza_sedan_wrx_sti__gc")) ?? civic;
                car = CarMarket.MakeOwnedCar(s, civic, 82, 91000f, civic.price);
                if (!s.cars.Contains(car)) s.cars.Add(car);
                other = CarMarket.MakeOwnedCar(s, second, 90, 40000f, second.price);
                if (!s.cars.Contains(other)) s.cars.Add(other);
                foreach (var c in s.cars) { c.faults.Clear(); c.fuel = 80f; c.tires = 90f; c.coolant = 95f; c.engine = 88f; }
                foreach (var id in faults) { var f = FaultCatalog.MakeById(id, "jpn"); if (f != null) { f.hidden = true; car.faults.Add(f); } }
                s.activeCar = car.id;
                s.mechSkill = 15f; s.streetRep = 0f; s.racingRep = 0f;
                Junkyard.RefreshStock(s); CarMarket.RefreshListings(s); CarMarket.RefreshLot(s);
                Duty.lastNotice = null; Places.lastHeard = null; LifeRules.lastDropOff = null;
                ShopTalk.Ringing = null; ShopTalk.lastNews = null; ShopTalk.lastBill = null;
                ShopTalk.FullDayOverride = 0;
                Relations.NowOverride = null;
            }
            Place P(string id) => Places.ById(id);
            void Towed(string to = "mechanic") { s.money += HomeCalls.TowFee; HomeCalls.Tow(s, car, to); }
            void Friend(string id, int points, int good, int jobs)
            {
                Relations.Knock(s, id, 1);
                var st = Relations.Find(s, id);
                if (st != null) { st.points = points; st.good = good; }
                if (jobs > 0) ShopTalk.CountPaid(s, id, jobs, 1460, true);
            }
            ShopCase Estimate(string to = "mechanic")
            {
                Towed(to);
                var c = ShopTalk.StartLook(s, car, P(to), false);
                foreach (var f in car.faults) f.hidden = false;
                ShopTalk.Look(s, c);
                return c;
            }
            bool Pick(Talk t, string key) { foreach (var a in t.Answers()) if (a.key == key) { t.Choose(a); return true; } Fail("no answer " + key + " at " + t.node); return false; }
            void Shot(string label, string tab, params (string, object)[] f)
            {
                if (only != "" && !only.Split(',').Any(x => label.Contains(x))) return;
                Duty.lastNotice = null; Places.lastHeard = null; LifeRules.lastDropOff = null;
                try { LifeHomePreview.Shoot(outDir, label, tab, sizes: sizes, fields: f, probe: Overlaps); shots += sizes.Length; }
                catch (System.Exception e) { Fail(label + " THREW " + (e.InnerException ?? e)); }
            }
            void Call(string label, Talk t) => Shot(label, "phone", ("phonePlace", t.place.id), ("talk", t));
            void Number(string label, string id, params (string, object)[] f) => Shot(label, "phone", new (string, object)[] { ("phonePlace", id) }.Concat(f).ToArray());

            try
            {
                HomeMenu.On = true;
                ShopTalk.On = false;
                Career(3200, "ball_joint", "alternator", "minor_rust");
                Towed();
                Shot("00_old_contacts", "phone");
                Number("00_old_mechanic_after_tow", "mechanic");
                ShopTalk.On = true;

                // ---- who to call ----
                Career(3200, "ball_joint", "alternator", "minor_rust");
                Shot("01_contacts_nothing", "phone");
                Towed();
                Shot("02_contacts_car_there", "phone");
                Friend("mechanic", 3, 1, 1);
                Call("03_mechanic_here", PhoneTalk.Call(s, P("mechanic")));
                Friend("mechanic", 5, 4, 5);
                s.mechSkill = 45f;
                Call("04_mechanic_here_tags", PhoneTalk.Call(s, P("mechanic")));
                var t0 = PhoneTalk.Call(s, P("mechanic"));
                Pick(t0, "look");
                Call("05_mechanic_look_ok", t0);
                Call("06_mechanic_looking", PhoneTalk.Call(s, P("mechanic")));
                ShopTalk.FullDayOverride = 1;
                Career(3200, "ball_joint", "alternator", "minor_rust");
                ShopTalk.FullDayOverride = 1;
                Towed();
                t0 = PhoneTalk.Call(s, P("mechanic"));
                Pick(t0, "look");
                Call("07_mechanic_full", t0);

                // ---- they call back ----
                Career(3200, "ball_joint", "alternator", "minor_rust");
                Friend("mechanic", 5, 4, 5);
                s.mechSkill = 45f;
                var c0 = Estimate();
                var m = new PhoneMessage { place = "mechanic", carId = car.id, kind = ShopTalk.MsgEstimate, ord = Duty.NowOrd(s) };
                ShopTalk.Book(s).messages.Add(m);
                ShopTalk.Ringing = m;
                Shot("10_ringing", "main");
                ShopTalk.Ringing = null;
                Shot("11_contacts_message", "phone");
                m.heard = false;
                Shot("12_machine", "phone", ("phonePlace", "#machine"));
                m.heard = false;
                Call("13_estimate", PhoneTalk.PickUp(s, m));
                var t1 = PhoneTalk.Call(s, P("mechanic"));
                Pick(t1, "much");
                Call("14_prices", t1);
                Pick(t1, "pick");
                t1.Choose(t1.Answers()[2]);
                Call("15_pick", t1);
                c0.leftOut.Clear();
                s.racingRep = 40f;
                t1 = PhoneTalk.Call(s, P("mechanic"));
                Pick(t1, "all");
                Call("16_ordered_tags", t1);
                Pick(t1, "rush.pizza");
                Call("17_rush_pizza", t1);
                Call("18_working", PhoneTalk.Call(s, P("mechanic")));
                Shot("19_contacts_working", "phone");
                s.pendingParts.Clear();
                car.faults.Clear();
                c0.state = ShopTalk.Ready;
                Call("20_ready", PhoneTalk.Call(s, P("mechanic")));
                Shot("21_mycars_ready", "garage", ("garageShowId", car.id));
                HomeCalls.TaxiToPlace(s, P("mechanic"), "service");
                Shot("22_counter_collect", "service", ("garageCarId", car.id));
                HomeCalls.TaxiVisitOrd = -1;

                // ---- a shop with a grudge; no money; many jobs ----
                Career(3200, "ball_joint", "alternator");
                Friend("mechanic", -8, 0, 0);
                s.mechSkill = 45f;
                Estimate();
                Call("30_padded", PhoneTalk.Call(s, P("mechanic")));
                Career(240, "ball_joint", "alternator", "minor_rust");
                Estimate();
                t1 = PhoneTalk.Call(s, P("mechanic"));
                Pick(t1, "all");
                Call("31_short", t1);
                Career(9200, "ball_joint", "alternator", "minor_rust", "strut_wear", "rotor_warp", "spark_plugs", "ps_leak", "trans_slip", "exhaust_rot");
                Estimate();
                t1 = PhoneTalk.Call(s, P("mechanic"));
                Pick(t1, "much");
                Call("32_many", t1);
                Pick(t1, "pick");
                Call("33_many_pick", t1);
                Career(9200, "alternator");
                car.engineBlown = true; car.engine = 0f;
                Estimate();
                t1 = PhoneTalk.Call(s, P("mechanic"));
                Call("34_engine", t1);
                Pick(t1, "much");
                Call("35_engine_prices", t1);

                // ---- at night; the Night Shift; bringing one ----
                Career(3200, "ball_joint");
                Towed();
                s.slotIndex = 5;
                Shot("40_contacts_night", "phone");
                Call("41_tape", PhoneTalk.Call(s, P("mechanic")));
                Places.Learn(s, Relations.NightShiftId, "preview");
                Places.lastHeard = null;
                s.streetRep = 60f;
                Career(4200, "trans_slip", "ball_joint");
                Places.Learn(s, Relations.NightShiftId, "preview");
                s.slotIndex = 5; s.streetRep = 60f;
                Estimate(Relations.NightShiftId);
                t1 = PhoneTalk.Call(s, P(Relations.NightShiftId));
                Pick(t1, "all");
                Call("42_nightshift", t1);
                Career(3200, "ball_joint");
                s.streetRep = 60f;
                t1 = PhoneTalk.Call(s, P("mechanic"));
                Call("43_hello", t1);
                Pick(t1, "bring");
                Call("44_which", t1);
                t1.Choose(t1.Answers()[0]);
                Call("45_what", t1);
                Pick(t1, "lookover");
                Call("46_how", t1);
                Pick(t1, "drive");
                Call("47_expected", t1);
                Career(5200, "alternator");
                Towed("dealer");
                Call("48_dealer_here", PhoneTalk.Call(s, P("dealer")));

                // ---- everybody else ----
                Career(3200, "ball_joint");
                Number("50_tow_1", "tow", ("towStep", 0));
                Number("51_tow_2", "tow", ("towStep", 1), ("towCarId", car.id));
                Number("52_tow_3", "tow", ("towStep", 2), ("towCarId", car.id), ("towDest", "mechanic"));
                Towed();
                Number("53_tow_done", "tow", ("towStep", 0), ("towDoneCar", car.id), ("phoneSaid", "\"It's on the hook. They'll have it at Delmar Auto before you find your shoes.\""));
                Number("54_taxi", "taxi");
                Number("55_insurer", "insurer", ("towStep", 0));
                Number("56_yard", "junkyard");
                Number("57_yard_hold", "junkyard", ("phoneHoldShelf", 0));
                Number("58_paint", "paint");
                Number("59_paper", "herald");
                Clubs.Invite(s, Clubs.ById("japanese"), "preview");
                Number("60_club", "club:japanese");
                Number("61_dealer", "dealer");
            }
            finally
            {
                Application.logMessageReceived -= Hear;
                HomeMenu.On = menuWas; ShopTalk.On = onWas;
                ShopTalk.FullDayOverride = -1; ShopTalk.Ringing = null; ShopTalk.lastNews = null;
                HomeCalls.TaxiVisitOrd = -1;
                MenuKit.ScreenSizeOverride = Vector2.zero;
                RaceHandoff.ClearAll();
                log.Insert(0, "THE PHONE'S PICTURES: " + shots + " drawn, " + fails + " failures\n");
                log.AppendLine("DONE");
                File.WriteAllText(Path.Combine(root, "PSXRacing_phone1224.txt"), log.ToString());
                Debug.Log(log.ToString());
            }
        }
    }
}
