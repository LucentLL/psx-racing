using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using PSXRacing.LifeSim;
using PSXRacing.People;

namespace PSXRacing.EditorTools
{
    /// <summary>THE CLOTHING SHOP AND THE WHEEL SHOP (2026-12-31, PlaceShops.cs, save v43): places, prices, closet, what deliveries are worth, older careers.</summary>
    public static partial class LifeSimSelfTest
    {
        public static void RunShops154()
        {
            log = new StringBuilder(); failures = 0; var editionWas = Edition.Simulated; Edition.Simulate(EditionKind.All);
            try { LifeSimManager.UseScratchSave("selftest.shops154"); BenchWorld(50f); Guard(nameof(TestClothesShop), TestClothesShop); Guard(nameof(TestCloset), TestCloset); Guard(nameof(TestWheelShop), TestWheelShop); }
            finally { LifeSimManager.UseCareerSave(); Edition.Simulate(editionWas); }
            Line(failures == 0 ? "SHOPS154 SELF-TEST OK" : "SHOPS154 SELF-TEST FAILED (" + failures + ")"); Debug.Log(log.ToString()); File.WriteAllText(Path.Combine(Application.dataPath, "../PSXRacing_selftest_shops154.txt"), log.ToString());
        }

        /// <summary>A test from before the two shops, which counts the places of the town: without them.</summary>
        static void NoShops(Action test) { bool c = PlaceShops.ClothesOn, w = PlaceShops.WheelsOn; PlaceShops.ClothesOn = PlaceShops.WheelsOn = false; try { test(); } finally { PlaceShops.ClothesOn = c; PlaceShops.WheelsOn = w; } }

        static Wear.Look TestLook() { var l = Wear.Start(0); l.top = "top_011"; l.topColor = "#74303c"; l.topSecondary = ""; l.bottom = "bottom_014"; l.bottomColor = l.bottomSecondary = ""; l.shoes = "shoes_019"; l.shoesColor = l.shoesSecondary = ""; l.hat = "hat_017"; l.hatColor = l.hatSecondary = ""; l.glasses = l.extra = ""; return l; }

        static void TestClothesShop()
        {
            Line("SECOND GEAR, THE CLOTHING SHOP (owner, 12-31, slide 15)");
            bool onWas = PlaceShops.ClothesOn, wheelsWas = PlaceShops.WheelsOn, testWas = PlaceShops.TestWardrobe; PlaceShops.ClothesOn = PlaceShops.WheelsOn = PlaceShops.TestWardrobe = true;
            try
            {
                var s = LifeSimManager.State; s.money = 1000; s.relations = null; s.closet = new List<ClosetPiece>(); s.person = PersonLook.Of(8); HomeCalls.TaxiVenue = ""; HomeCalls.TaxiPlaceId = ""; HomeCalls.TaxiVisitOrd = -1;
                var p = Places.ById(PlaceShops.ClothesId); var q = Places.ById(PlaceShops.WheelsId);
                var phones = new HashSet<string>(); bool twice = false; foreach (var x in Places.All) twice |= x.HasPhone && !phones.Add(x.phone);
                Check(p != null && q != null && Places.IsKnown(s, p) && Places.IsKnown(s, q) && !twice, "two new places, known from the first day, and no number is given twice", p?.phone + ", " + q?.phone);
                Check(CarWhere.PageOf(p) == PlaceShops.ClothesPage && CarWhere.PageOf(q) == PlaceShops.WheelsPage && !CarWhere.IsServicePlace(p) && ShopTalk.Answers(p, 2) && !ShopTalk.Answers(p, 5), "each has its counter's page, no car is left there, and nobody picks up at night");
                PlaceShops.ClothesOn = PlaceShops.WheelsOn = false; Check(!Places.IsKnown(s, p) && !Places.IsKnown(s, q) && !Relations.DrivableShops(s).Contains(p), "LAB rows off: neither is there"); PlaceShops.ClothesOn = PlaceShops.WheelsOn = true;
                bool apart = true; for (int n = 6; n <= 20; n++) { var at = new HashSet<int>(); foreach (var id in new[] { Relations.NightShiftId, Relations.SprayId, PlaceShops.ClothesId, PlaceShops.WheelsId }) apart &= at.Add(Relations.DoorIndex(id, n)); }
                Check(apart && Relations.DrivableShops(s).Contains(p), "driven to, and no two shops behind one door");
                int lo = 999, hi = 0, count = 0; foreach (var id in PlaceShops.Stock) { count++; lo = Mathf.Min(lo, PlaceShops.Tag(id)); hi = Mathf.Max(hi, PlaceShops.Tag(id)); } Check(count > 40 && lo >= 12 && hi <= 140 && !PlaceShops.Sold("extra_087"), "what it sells has prices of 1999; the staff pass is not for sale", count + " pieces, $" + lo + " to $" + hi);
                if (Wear.Ready) { string none = ""; foreach (var id in PlaceShops.Stock) { if (!Wear.Hang(id, true, out var h) || h == null || h.size.y < 0.02f || h.size.x > 0.9f) none += id + " " + (h != null ? h.size.ToString("F2") : "-") + ", "; if (h != null) UnityEngine.Object.DestroyImmediate(h.mesh); } Wear.ShopShut(); Check(none == "", "every piece is in this build's wardrobe and hangs on its rail", none); }
                else Line("  --   no wardrobe in this box: the garments were not looked at");

                Check(PlaceShops.No(s, "top_011", "", "") == "MAKE YOUR OWN PERSON FIRST", "a ready person's clothes do not come off: he is told"); s.person = PersonLook.Of(TestLook(), 8); Closet.Fill(s); int had = s.closet.Count;
                Check(had == 7 && Closet.Find(s, "top_011", "#74303c", "") != null && Closet.Has(s, "shoes_014"), "the closet begins with what he chose and the three basics", had);
                Check(PlaceShops.Buy(s, "shoes_020", "", "", "x") == "PAID AT THE COUNTER" && s.money == 1000, "not from home"); string cab = HomeCalls.TaxiToPlace(s, p, PlaceShops.ClothesPage); int m = s.money; Check(cab == null && PlaceShops.Here(s, PlaceShops.ClothesId) && !PlaceShops.Here(s, PlaceShops.WheelsId), "the cab sets him down there", cab);
                int diary = s.calendarLog.Count; Check(PlaceShops.Buy(s, "shoes_020", "", "", "Combat boots") == null && s.money == m - 90 && Closet.Has(s, "shoes_020") && s.calendarLog.Count == diary + 1, "boots: paid, in the closet, in the diary", s.calendarLog[s.calendarLog.Count - 1]);
                Check(PlaceShops.Buy(s, "shoes_020", "", "", "") == "YOU HAVE THIS ONE" && PlaceShops.Buy(s, "shoes_020", PlaceShops.Colors("shoes_020")[1].hex, "", "") == null, "the same pair is not sold twice, another color is"); s.money = 20; Check(PlaceShops.Buy(s, "top_005", "", "", "") == "$110 SHORT" && s.money == 20, "too dear: nothing happens", PlaceShops.No(s, "top_005", "", "")); s.money = 1000;
                var cs = PlaceShops.Colors("top_001"); var names = new HashSet<string>(); foreach (var c in cs) names.Add(c.name); Check(cs.Count == 6 && names.Count == 6 && cs[0].hex == "" && PlaceShops.Colors("top_001")[3].hex == cs[3].hex, "six colors, the same ones every day", string.Join(", ", names));

                // ---- a pizza well delivered ----
                var good = RelDrop(50f, 60f, 1f); var late = RelDrop(90f, 60f, 1f); string id0 = PlaceShops.ClothesId; Check(Relations.HasStanding(p) && Relations.Businesses(s).Contains(p), "they order from Tony's like the others"); Check(PlaceShops.Price(s, "top_014") == 110 && !PlaceShops.Shown(s, "top_019"), "a stranger pays the tag and does not see everything");
                for (int i = 0; i < 3; i++) Relations.JudgeDelivery(s, id0, false, good, 1f); Check(PlaceShops.Price(s, "top_014") == 99 && !PlaceShops.Family(s, id0), "three good ones: 10 percent", PlaceShops.Price(s, "top_014")); for (int i = 0; i < 3; i++) Relations.JudgeDelivery(s, id0, false, good, 1f);
                Check(PlaceShops.Family(s, id0) && PlaceShops.Price(s, "top_014") == 94 && PlaceShops.Shown(s, "top_019") && PlaceShops.No(s, "top_019", "", "") == null, "six: 15 percent, and what is kept in the back", PlaceShops.Price(s, "top_014") + " " + PlaceShops.Says(s, id0)); Relations.JudgeDelivery(s, id0, false, late, 1f);
                Check(!PlaceShops.Family(s, id0) && PlaceShops.No(s, "top_019", "", "") == "NOT FOR SALE", "one late one and the rack in the back is shut again", PlaceShops.Price(s, "top_014")); bool quotes = true; for (int i = 0; i < 9; i++) { string say = PlaceShops.Says(s, id0); quotes &= say.StartsWith("\"") && say.EndsWith("\"") && say.Length < 130; Relations.JudgeDelivery(s, id0, false, late, 1f); } Check(quotes, "the one at the counter always has something to say", PlaceShops.Says(s, id0));
                foreach (string key in new[] { "clothes.hello", "clothes.what", "clothes.hours", "clothes.kept", "wheels.hello", "wheels.what", "wheels.hours", "wheels.kept", "ask.goods.what", "ask.goods.hours", "ask.goods.kept", "ask.goods.cab", "note.goods.shut" }) if (PhoneTexts.All(key).Count == 0) Check(false, "the phone has words for " + key);
            }
            finally { PlaceShops.ClothesOn = onWas; PlaceShops.WheelsOn = wheelsWas; PlaceShops.TestWardrobe = testWas; HomeCalls.TaxiVisitOrd = -1; HomeCalls.TaxiPlaceId = ""; }
        }

        static void TestCloset()
        {
            Line("HIS CLOSET (save v43)"); bool onWas = PlaceShops.ClothesOn, testWas = PlaceShops.TestWardrobe; PlaceShops.ClothesOn = PlaceShops.TestWardrobe = true;
            try
            {
                var s = new LifeState { day = 30, saveVersion = 42, person = PersonLook.Of(TestLook(), 8) }; s.closet = null; LifeSimManager.MigrateToCloset(s); int n = s.closet != null ? s.closet.Count : -1; string was = s.person.wear; LifeSimManager.MigrateToCloset(s);
                Check(n == 7 && s.closet.Count == 7 && s.saveVersion == 43 && s.person.wear == was && Closet.Find(s, "top_011", "#74303c", "") != null && Closet.Has(s, "hat_017"), "an older career keeps all he has on, and gets the basics; twice changes nothing", n);
                var r = new LifeState { day = 30, saveVersion = 42, person = PersonLook.Of(12) }; LifeSimManager.MigrateToCloset(r); Check(r.closet.Count == 0 && !Closet.Kept(r) && r.person.ReadyFigure == 12, "a ready person stays as he is; the closet begins when he makes one of his own"); var none = new LifeState { person = null, saveVersion = 42 }; LifeSimManager.MigrateToCloset(none); LifeSimManager.MigrateToCloset(null);
                var back = JsonUtility.FromJson<LifeState>(JsonUtility.ToJson(s)); Check(back.closet.Count == 7 && back.closet[0].id == s.closet[0].id && back.closet[0].first == s.closet[0].first, "it is written and read");
                // ---- what the creator may offer ----
                var worn = Wear.Read(s.person.wear); var l = worn.Copy(); l.top = "top_005"; l.topColor = ""; l.hat = "hat_beanie"; l.face = "face_023"; l.skinColor = "#6a432f"; Closet.Only(s, l, worn); Check(l.top == "top_011" && l.topColor == "#74303c" && l.hat == "hat_017" && l.face == "face_023" && l.skinColor == "#6a432f", "a ready look changes his face, not his clothes", l.top + " " + l.hat);
                l = worn.Copy(); l.topColor = "#395646"; Closet.Only(s, l, worn); Check(l.topColor == "#74303c", "a shirt keeps the color it was bought in"); l = worn.Copy(); l.hat = ""; l.hatColor = ""; Closet.Only(s, l, worn); Check(l.hat == "", "a hat can stay at home");
                var rnd = new System.Random(4); bool all = true, other = false; for (int i = 0; i < 60; i++) { l = worn.Copy(); Closet.Any(s, l, () => (float)rnd.NextDouble()); for (int k = Wear.Top; k <= Wear.Extra; k++) all &= l.Piece(k) == "" ? k >= Wear.Hat : Closet.Find(s, l.Piece(k), l.Color(k, false), l.Color(k, true)) != null; other |= l.top != worn.top; } Check(all && other, "SHUFFLE dresses him out of his own closet");
                PlaceShops.ClothesOn = false; l = worn.Copy(); l.top = "top_005"; Check(!Closet.Kept(s) && Closet.Only(s, l, worn).top == "top_005", "LAB row off: every piece is free, as before");
            }
            finally { PlaceShops.ClothesOn = onWas; PlaceShops.TestWardrobe = testWas; }
        }

        static void TestWheelShop()
        {
            Line("ROLLING STOCK, THE WHEEL SHOP"); bool was = PlaceShops.WheelsOn; Check(was == PlaceShops.WheelsDefault || Environment.GetEnvironmentVariable("PSX_WHEELSHOP") != null, "its row as it ships", was); PlaceShops.WheelsOn = true;
            try
            {
                var s = LifeSimManager.State; s.money = 9000; s.relations = null; s.wheelRack.Clear(); var car = s.ActiveCar; var spec = CarCatalog.Get(car); car.wheelKey = ""; car.noWheels = false; car.upWeight = 0; string own = CarModelLibrary.KeyFor(spec); int kg = Upgrades.EffectiveKg(car, spec);
                var kinds = WheelKinds.Stock(spec); string track = kinds[0], gold = WheelKinds.InPaint(track, 2); var names = new HashSet<string>(); bool spokes = false; foreach (var k in kinds) { names.Add(WheelKinds.Name(k)); spokes |= WheelKinds.Name(k).Contains("SPOKE"); } Check(kinds.Count >= 1 && names.Count == kinds.Count && !spokes && WheelKinds.Name(track) == "TRACK WHEELS", "what it sells, by kind, none by its spokes", string.Join(", ", names));
                var def = CarModelLibrary.Load(gold); Check(def != null && def.wheelMesh == CarModelLibrary.Load(own).wheelMesh && def.displayName == "TRACK WHEELS, GOLD" && def == CarModelLibrary.Load(gold) && def.wheelMaterial != CarModelLibrary.WheelMaterial(CarModelLibrary.Load(own)), "the look of the car's own, in gold", def != null ? def.displayName : "-");
                HomeCalls.TaxiVisitOrd = -1; Check(WheelKinds.Buy(s, car, spec, gold, false) == "PAID AT THE COUNTER", "not from home");
                Town.TownReturn.Pending = true; Town.TownReturn.VenueName = PlaceShops.WheelsName; Check(WheelKinds.CarHere(s), "he drove there: the car is outside"); int m = s.money, p = WheelKinds.Price(s, car, spec, gold);
                Check(p > 300 && WheelKinds.Buy(s, car, spec, gold, false) == null && s.money == m - p && car.wheelKey == gold && s.wheelRack.Count == 1 && s.wheelRack[0] == own && Upgrades.EffectiveKg(car, spec) < kg, "bought: on the car, lighter, the old set in storage", "$" + p + ", " + kg + " to " + Upgrades.EffectiveKg(car, spec) + " kg");
                Check(WheelKinds.No(s, car, spec, gold, false) == "ON YOUR CAR NOW" && WheelSets.Label(WheelSets.Current(car, spec)) == "TRACK WHEELS, GOLD", "and named as what they are"); m = s.money;
                Check(WheelKinds.Buy(s, car, spec, own, true) == null && s.money == m - WheelKinds.MountFee && car.wheelKey == "" && Upgrades.EffectiveKg(car, spec) == kg && s.wheelRack.Contains(gold) && s.wheelRack.Count == 1, "his own set put back on, the weight is back too", Upgrades.EffectiveKg(car, spec));
                WheelSets.Store(s, car, spec); Check(car.noWheels && !WheelKinds.CarHere(s) && s.wheelRack.Contains(WheelSets.Current(car, spec)), "on stands: what it wore is known and can be put back"); WheelSets.Fit(s, car, spec, gold); Check(car.wheelKey == gold && Upgrades.EffectiveKg(car, spec) < kg && !car.noWheels, "a set out of storage at home"); WheelSets.Fit(s, car, spec, own);
                Town.TownReturn.Clear(); s.calendarLog.Clear(); string cab = HomeCalls.TaxiToPlace(s, Places.ById(PlaceShops.WheelsId), PlaceShops.WheelsPage); string black = WheelKinds.InPaint(track, 5); int had = s.wheelRack.Count; Check(cab == null && WheelKinds.Buy(s, car, spec, black, false) == null && s.wheelRack.Count == had + 1 && car.wheelKey == "", "by cab: the set goes to the garage", cab);
                string red = WheelKinds.InPaint(track, WheelKinds.RarePaint); bool not = WheelKinds.No(s, car, spec, red, false) == "NOT FOR SALE"; for (int i = 0; i < 6; i++) Relations.JudgeDelivery(s, PlaceShops.WheelsId, false, RelDrop(50f, 60f, 1f), 1f); Check(not && WheelKinds.No(s, car, spec, red, false) == null && WheelKinds.Price(s, car, spec, red) < WheelKinds.Tag(s, car, spec, red), "six good deliveries: the color they kept back, 15 percent off", WheelKinds.Price(s, car, spec, red) + " of " + WheelKinds.Tag(s, car, spec, red)); s.relations = null;
                // ---- one price for one wheel, here and on the parts page (left at the shop) ----
                string dear = ""; foreach (var id in new[] { "nissan_240sx__96", "honda_nsx__95", "toyota_mr2_spyder__99" }) { var sp = CarCatalog.Get(id); if (sp == null) { dear += id + "? "; continue; } var oc = new OwnedCar { id = id, specId = id, displayName = id }; var it = WorkOrder.For(s, oc, sp, PartShop.Find("track_wheels"), 1); int here = WheelKinds.Tag(s, oc, sp, WheelKinds.Stock(sp)[0]), there = it != null ? it.parts + it.labor : -1; dear += "$" + here + " "; if (here != there || here != 960) dear += "but $" + there + " there "; } Check(!dear.Contains("but") && !dear.Contains("?"), "the track wheels have one price: the parts page's, and the same for every car", dear);
                // ---- scratched rims ----
                car.faults.RemoveAll(f => f.id.StartsWith(WheelScuff.Id)); s.rackRash.Clear(); s.wheelRack.Clear(); s.wheelRack.Add(gold); car.faults.Add(new CarFault { id = WheelScuff.IdFor(2), stage = 2f }); WheelSets.Fit(s, car, spec, gold); bool off = !car.faults.Exists(f => f.id.StartsWith(WheelScuff.Id)) && s.rackRash.Count == 1; WheelSets.Fit(s, car, spec, own);
                Check(off && car.faults.Exists(f => f.id == WheelScuff.IdFor(2)) && s.rackRash.Count == 0, "a scratched rim takes its scratches to the garage and brings them back");
                bool Rash() => car.faults.Exists(f => f.id.StartsWith(WheelScuff.Id)); WheelSets.Store(s, car, spec); bool bare = !Rash(); s.wheelRack.Add(own); WheelSets.Fit(s, car, spec, own, true); bool clean = !Rash(); WheelSets.Fit(s, car, spec, own);
                Check(bare && clean && Rash() && s.rackRash.Count == 0, "taken off they go with the rims; a new set of the same kind is clean, the old one is not", bare + " " + clean + " " + Rash()); car.faults.RemoveAll(f => f.id.StartsWith(WheelScuff.Id));
                // ---- a car that has the part TRACK WHEELS from before ----
                car.wheelKey = ""; car.upWeight = CarTune.WeightCode(1 << Upgrades.WeightJob(Upgrades.Mod.TrackWheels)); int light = Upgrades.EffectiveKg(car, spec); Check(WheelSets.Current(car, spec) == track, "the part TRACK WHEELS is the same set"); s.wheelRack.Add(own); WheelSets.Fit(s, car, spec, own); Check(!Upgrades.HasMod(car, Upgrades.Mod.TrackWheels) && s.wheelRack.Contains(track), "it comes off as one"); WheelSets.Fit(s, car, spec, track); Check(car.wheelKey == "" && Upgrades.EffectiveKg(car, spec) == light, "and goes on as one");
                PlaceShops.WheelsOn = false; Check(WheelSets.Current(car, spec) == own, "LAB row off: sets as before"); Check(CarModelLibrary.Load("@w:WHL_NotHere:") == null, "a wheel this build does not have: the car keeps its own");
            }
            finally { PlaceShops.WheelsOn = was; Town.TownReturn.Clear(); HomeCalls.TaxiVisitOrd = -1; HomeCalls.TaxiPlaceId = ""; }
        }
    }
}
