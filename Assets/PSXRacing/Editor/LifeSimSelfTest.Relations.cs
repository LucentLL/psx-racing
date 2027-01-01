using System.Collections.Generic;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ROUND RELATIONS (2026-12-13, <see cref="Relations"/>, save v33): the
    /// standing with each business, what a delivery does to it, what it does
    /// to a price, the orders at the counter, the special delivery and the two
    /// hidden shops, the LAB row, and the v33 step.
    /// </summary>
    public static partial class LifeSimSelfTest
    {
        static LifeRules.DeliveryOutcome RelDrop(float seconds, float par, float condition, bool refused = false) =>
            new LifeRules.DeliveryOutcome
            {
                seconds = seconds, parSeconds = par, condition = condition, refused = refused,
                consumable = refused ? 0f : 1f, quoted = 20, tip = refused ? 0 : 15,
            };

        static void TestRelations()
        {
            Line("relations - the standing with the town's businesses (v33):");
            bool onWas = Relations.On;
            string heardWas = Places.lastHeard;
            var nowWas = Relations.NowOverride;
            try
            {
                Relations.On = true;
                Places.lastHeard = null;
                var s = new LifeState { day = 4, slotIndex = LifeRules.NoonSlot, money = 5000 };
                var good = RelDrop(50f, 60f, 1f);
                var late = RelDrop(90f, 60f, 1f);
                var dmg = RelDrop(50f, 60f, 0.5f);
                var both = RelDrop(90f, 60f, 0.5f);

                // ---- the places ----
                var ns = Places.ById(Relations.NightShiftId);
                var u9 = Places.ById(Relations.SprayId);
                Check(ns != null && u9 != null && !ns.isPublic && !u9.isPublic && ns.kind == PlaceKind.Mechanic && u9.kind == PlaceKind.Paint,
                      "two hidden shops are declared: a mechanic and a paint shop, neither public", ns?.name + " / " + u9?.name);
                Check(Relations.ShopKind(Relations.NightShiftId) == PlaceKind.Mechanic && Relations.ShopKind(Relations.SprayId) == PlaceKind.Paint &&
                      Relations.ShopKind("dealer") == PlaceKind.Hidden,
                      "a counter can read whose work each does (mechanic-like, paint-like)");
                Check(!Places.IsKnown(s, ns) && !Places.IsKnown(s, u9) && Places.Listed(s).FindAll(p => !p.offMap).Count == (Dyno.Up && ShopTalk.On ? 10 : 9) + (DragVisit.InMenu ? 1 : 0),
                      "neither is known on day one: the map still has its nine markers (the insurer, round SHOPS), one more each with the dyno and the drag strip", Places.Listed(s).Count);
                var biz = Relations.Businesses(s);
                var bizIds = new List<string>();
                foreach (var b in biz) bizIds.Add(b.id);
                Check(biz.Count == 6 && bizIds.Contains("dealer") && bizIds.Contains("junkyard") && bizIds.Contains("mechanic") &&
                      bizIds.Contains("paint") && bizIds.Contains("tow") && bizIds.Contains("taxi"),
                      "six public businesses take orders: the dealer, the yard, the mechanic, the paint shop, the tow and cab companies",
                      string.Join(",", bizIds.ToArray()));
                Check(!Relations.HasStanding(Places.ById("herald")) && !Relations.HasStanding(Places.ById(Places.BoardId)) &&
                      !Relations.HasStanding(Places.ById(Places.TestPlaceId)),
                      "the paper, the events board and the test place have no standing");

                // ---- every place starts neutral ----
                bool neutral = true;
                foreach (var b in biz)
                    if (Relations.Level(s, b.id) != 2 || Relations.Factor(s, b.id) != 1f || Relations.Price(s, b.id, 137) != 137) neutral = false;
                Check(neutral && Relations.LevelName(s, "dealer") == "NEUTRAL", "every public business starts NEUTRAL, at its list price");
                Check(Relations.LevelNames.Length == 5 && Relations.LevelFactor.Length == 5 && Relations.LevelMarks.Length == 5 &&
                      Relations.LevelColors.Length == 5 && Relations.LevelFactor[2] == 1f,
                      "five levels: two below neutral, neutral, two above", string.Join(" / ", Relations.LevelNames));
                Check(Relations.LevelOfPoints(Relations.BadAt) == 0 && Relations.LevelOfPoints(Relations.BadAt + 1) == 1 &&
                      Relations.LevelOfPoints(Relations.PoorAt) == 1 && Relations.LevelOfPoints(Relations.PoorAt + 1) == 2 &&
                      Relations.LevelOfPoints(Relations.GoodAt - 1) == 2 && Relations.LevelOfPoints(Relations.GoodAt) == 3 &&
                      Relations.LevelOfPoints(Relations.TrustedAt - 1) == 3 && Relations.LevelOfPoints(Relations.TrustedAt) == 4,
                      "the thresholds fall where the numbers say");

                // ---- a delivery moves the standing, by the job's own measure ----
                int logWas = s.calendarLog.Count;
                string l1 = Relations.JudgeDelivery(s, "junkyard", false, good, 1f);
                Check(Relations.Points(s, "junkyard") == Relations.GoodDelta && Relations.LevelName(s, "junkyard") == "GOOD" &&
                      l1 == "ON TIME AND INTACT - STANDING NOW GOOD",
                      "on time and intact raises it: one good delivery to the yard is GOOD", l1);
                Check(l1 != null && l1.Length <= 48, "the line is short enough for the delivery-done panel's note (48 letters at most)", l1?.Length);
                Check(s.calendarLog.Count == logWas + 1, "and the diary has it");
                Check(Mathf.Approximately(Relations.Factor(s, "junkyard"), 0.95f) && Relations.Price(s, "junkyard", 200) == 190 &&
                      Relations.DealText(s, "junkyard") == "5% off: they know you",
                      "GOOD is 5% off there", Relations.DealText(s, "junkyard"));
                Check(Relations.Level(s, "dealer") == 2 && Relations.Price(s, "dealer", 200) == 200, "and nowhere else");
                Relations.JudgeDelivery(s, "junkyard", false, good, 1f);
                Relations.JudgeDelivery(s, "junkyard", false, good, 1f);
                Check(Relations.LevelName(s, "junkyard") == "TRUSTED" && Relations.Price(s, "junkyard", 200) == 180,
                      "three good deliveries: TRUSTED, 10% off", Relations.Points(s, "junkyard"));
                string l2 = Relations.JudgeDelivery(s, "dealer", false, late, 1f);
                Check(Relations.Points(s, "dealer") == Relations.LateDelta && Relations.LevelName(s, "dealer") == "POOR" &&
                      Relations.Price(s, "dealer", 10000) == 10500 && l2.Contains("LATE") && l2.Contains("NOW POOR"),
                      "a late delivery lowers it: POOR, 5% more", l2);
                string l3 = Relations.JudgeDelivery(s, "paint", false, dmg, 1f);
                Check(Relations.Points(s, "paint") == Relations.DamagedDelta && l3.Contains("DAMAGED"), "a damaged delivery lowers it", l3);
                string l4 = Relations.JudgeDelivery(s, "mechanic", false, both, 1f);
                Check(Relations.Points(s, "mechanic") == Relations.BothDelta && l4.Contains("LATE AND DAMAGED"), "late and damaged lowers it more", l4);
                Relations.JudgeDelivery(s, "mechanic", false, RelDrop(50f, 60f, 0f, refused: true), 0f);
                Check(Relations.LevelName(s, "mechanic") == "BAD" && Relations.Price(s, "mechanic", 100) == 110,
                      "refused on top of that: BAD, 10% more", Relations.Points(s, "mechanic"));
                for (int i = 0; i < 12; i++) Relations.JudgeDelivery(s, "tow", false, good, 1f);
                for (int i = 0; i < 12; i++) Relations.JudgeDelivery(s, "taxi", false, both, 1f);
                Check(Relations.Points(s, "tow") == Relations.MaxPoints && Relations.Points(s, "taxi") == -Relations.MaxPoints,
                      "the standing stops at its ends", Relations.Points(s, "tow") + " / " + Relations.Points(s, "taxi"));
                int pts = Relations.Points(s, "junkyard");
                Check(Relations.JudgeDelivery(s, "", false, good, 1f) == null && Relations.Points(s, "junkyard") == pts,
                      "a delivery to a neighbour's house moves no standing");
                var back = JsonUtility.FromJson<LifeState>(JsonUtility.ToJson(s));
                Check(Relations.Points(back, "junkyard") == pts && Relations.LevelName(back, "taxi") == "BAD" && back.relations.drops == s.relations.drops,
                      "the standings and the record survive a save and a load", back.relations.standing.Count);

                // ---- where the player pays ----
                var ps = LifeRules.SeedNewGame("RELPAY", 30, LifeRules.DefaultJobIndex);
                Junkyard.RefreshStock(ps);
                if (ps.ActiveCar == null)
                {
                    CarSpec road = null;
                    foreach (var c in CarCatalog.All) if (!c.IsRaceCar && !c.IsRallyCar) { road = c; break; }
                    if (road != null)
                    {
                        var made = CarMarket.MakeOwnedCar(ps, road, 80, 20000f, road.price);
                        if (!ps.cars.Contains(made)) ps.cars.Add(made);
                        ps.activeCar = made.id;
                    }
                }
                var pcar = ps.ActiveCar;
                var pspec = pcar != null ? CarCatalog.Get(pcar.specId) : null;
                YardPart fit = null;
                foreach (var part in ps.junkyard)
                    if (part != null && (fit == null || Junkyard.GetQuote(ps, pcar, pspec, part).price > Junkyard.GetQuote(ps, pcar, pspec, fit).price)) fit = part;
                if (fit != null && Junkyard.GetQuote(ps, pcar, pspec, fit).price < 10) fit = null;
                if (fit != null)
                {
                    Relations.NowOverride = ps;
                    int q0 = Junkyard.GetQuote(ps, pcar, pspec, fit).price, k0 = Junkyard.RackKeepPrice(fit),
                        pull0 = Junkyard.PullKeepPrice(ps, fit) - Junkyard.ToolRental(ps);
                    for (int i = 0; i < 3; i++) Relations.JudgeDelivery(ps, "junkyard", false, good, 1f);
                    int q1 = Junkyard.GetQuote(ps, pcar, pspec, fit).price, k1 = Junkyard.RackKeepPrice(fit),
                        pull1 = Junkyard.PullKeepPrice(ps, fit) - Junkyard.ToolRental(ps);
                    Check(q1 == Mathf.RoundToInt(q0 * 0.90f) && k1 == Mathf.RoundToInt(k0 * 0.90f) && pull1 == Mathf.RoundToInt(pull0 * 0.90f),
                          "at the yard a TRUSTED driver pays 10% less: a part fitted, a part kept, a part pulled",
                          q0 + ">" + q1 + ", " + k0 + ">" + k1 + ", " + pull0 + ">" + pull1);
                }
                else Check(false, "a yard part to price", "car " + (pcar != null ? pcar.displayName : "none") + ", " + ps.junkyard.Count + " parts");
                Relations.NowOverride = ps;
                int fare0 = HomeCalls.TaxiReturnFare;
                Relations.JudgeDelivery(ps, "taxi", false, late, 1f);
                Check(fare0 == HomeCalls.TaxiBaseFare && HomeCalls.TaxiReturnFare == Mathf.RoundToInt(HomeCalls.TaxiBaseFare * 1.05f),
                      "the cab's fare follows the standing with the cab company", fare0 + " > " + HomeCalls.TaxiReturnFare);
                if (pcar != null)
                {
                    pcar.fuel = 30f;
                    int fuel0 = LifeRules.CallOutRefuelCost(pcar);
                    Relations.JudgeDelivery(ps, "tow", false, good, 1f);
                    Check(LifeRules.CallOutRefuelCost(pcar) == Mathf.RoundToInt(fuel0 * 0.95f),
                          "the fuel call-out follows the standing with the tow company", fuel0 + " > " + LifeRules.CallOutRefuelCost(pcar));
                }
                var lot = new Viewing { source = "lot", askPrice = 10000 };
                var paper = new Viewing { source = "paper", askPrice = 10000 };
                int lot0 = Viewings.Reprice(lot);
                Relations.JudgeDelivery(ps, "dealer", false, good, 1f);
                Check(lot0 == 10000 && Viewings.Reprice(lot) == 9500 && Viewings.Reprice(paper) == 10000,
                      "on the dealer's lot the price follows the standing; a private seller's does not",
                      Viewings.Reprice(lot) + " / " + Viewings.Reprice(paper));
                Relations.NowOverride = null;
                Check(Relations.PriceNow("dealer", 10000) == Relations.Price(LifeSimManager.Loaded, "dealer", 10000),
                      "with no career handed to it the rule reads the one in memory, and loads none");

                // ---- the orders at the counter ----
                var o = new LifeState { day = 2, slotIndex = LifeRules.NoonSlot };
                bool sp;
                Check(Relations.RollOrder(o, true, 0.99f, 0.99f, 0, out sp) == null && !sp, "most orders are for a house");
                string b0 = Relations.RollOrder(o, false, 0.99f, 0f, 0, out sp), b5 = Relations.RollOrder(o, false, 0.99f, 0.34f, 5, out sp);
                Check(b0 == "dealer" && b5 == "taxi" && !sp, "some are for a business the player knows", b0 + ", " + b5);
                Check(Relations.RollOrder(o, false, 0.99f, Relations.BusinessOrderChance, 0, out sp) == null, "by the chance the numbers give");
                Check(Relations.RollOrder(o, true, 0f, 0.99f, 0, out sp) == null && !sp && !Relations.RecordGood(o),
                      "no special delivery comes in without a good record");
                for (int i = 0; i < Relations.SpecialMinGoodRun; i++) Relations.JudgeDelivery(o, "", false, good, 1f);
                Check(Relations.RecordGood(o), "the record is good after " + Relations.SpecialMinGoodRun + " deliveries in a row on time and intact",
                      o.relations.goodRun);
                Check(Relations.RollOrder(o, false, 0f, 0.99f, 0, out sp) == null && !sp, "it is rolled at the first order of a shift only");
                Check(Relations.RollOrder(o, true, Relations.SpecialChancePerShift, 0.99f, 0, out sp) == null && !sp, "and then by the chance the numbers give");
                string sid = Relations.RollOrder(o, true, 0.1f, 0.99f, 0, out sp);
                Check(sid == Relations.NightShiftId && sp, "then a special delivery comes in: the first hidden shop the player does not know", sid);

                // ---- failed: nothing is revealed, and it can come round again ----
                Places.lastHeard = null;
                string f1 = Relations.JudgeDelivery(o, sid, true, late, 1f);
                Check(f1 != null && f1.StartsWith("SPECIAL DELIVERY FAILED") && !Places.IsKnown(o, sid) && Places.lastHeard == null &&
                      Relations.Find(o, sid) == null && !f1.Contains(Relations.NightShiftName),
                      "a failed special delivery reveals nothing, not even the name", f1);
                Check(!Relations.RecordGood(o) && Relations.RollOrder(o, true, 0f, 0.99f, 0, out sp) == null,
                      "the record is broken: none comes until it is good again");
                o.relations.forceSpecial = true;
                Check(Relations.RollOrder(o, false, 0.99f, 0.99f, 0, out sp) == sid && sp && !o.relations.forceSpecial,
                      "DEBUG: the next order is a special delivery, once");

                // ---- made: the place is heard of, on the map and the phone, above neutral ----
                int listed = Places.Listed(o).FindAll(p => p.kind != PlaceKind.Event).Count;   // (without the events: a shop that likes him also tells him of the first street one, Events.Vouch)
                string m1 = Relations.JudgeDelivery(o, sid, true, good, 1f);
                Check(m1 == "MADE IT - YOU HEARD ABOUT " + Relations.NightShiftName && m1.Length <= 48, "made on time and intact: the line says who", m1);
                Check(Places.IsKnown(o, sid) && Places.Learned(o, sid) && Places.Listed(o).FindAll(p => p.kind != PlaceKind.Event).Count == listed + 1 && Places.ById(sid).HasPhone,
                      "the hidden shop is known: a marker on the map and a number in the phone list");
                Check(Places.Listed(o).TrueForAll(p => p.kind != PlaceKind.Event || PhoneLine.On && Events.Vouch(o, p.ev)?.id == sid),
                      "and a street event on the map only by its word, with the calls over the screen", Places.Listed(o).FindAll(p => p.kind == PlaceKind.Event).Count);
                Check(Places.lastHeard == "YOU HEARD ABOUT " + Relations.NightShiftName, "the toast is waiting", Places.lastHeard);
                Check(Relations.LevelName(o, sid) == "GOOD" && Relations.Points(o, sid) == Relations.SpecialStartPoints,
                      "and the standing with it starts above neutral", Relations.LevelName(o, sid));
                Check(Mathf.Approximately(Relations.Factor(o, sid), Relations.NightShiftBase * 0.95f) &&
                      Relations.Price(o, sid, 100) == 76 && Relations.DealText(o, sid).StartsWith("24% under the day shop's price"),
                      "its price: its own factor times the standing's", Relations.DealText(o, sid));
                Check(Relations.Businesses(o).Count == 7, "it takes ordinary orders now, as any business does", Relations.Businesses(o).Count);
                for (int i = 0; i < Relations.SpecialMinGoodRun; i++) Relations.JudgeDelivery(o, "", false, good, 1f);
                string sid2 = Relations.RollOrder(o, true, 0f, 0.99f, 0, out sp);
                Check(sid2 == Relations.SprayId && sp, "the next special delivery is the other hidden shop's", sid2);
                Relations.JudgeDelivery(o, sid2, true, good, 1f);
                Check(Places.IsKnown(o, sid2) && Relations.NextHidden(o) == null && Relations.RollOrder(o, true, 0f, 0.99f, 0, out sp) == null,
                      "both known: no more special deliveries");
                Check(Relations.DebugForceSpecial(o).Contains("NO SPECIAL DELIVERY"), "and the debug row says so", Relations.DebugForceSpecial(o));
                string dbg = Relations.DebugForceBusiness(o);
                Check(dbg.EndsWith(CarWhere.DealerName) && Relations.RollOrder(o, false, 0.99f, 0.99f, 0, out sp) == "dealer" && o.relations.forceBusiness == "",
                      "DEBUG: the next order is for a business, once", dbg);
                Check(Relations.AddressShare("tow") != Relations.AddressShare("taxi") && Relations.AddressShare(Relations.NightShiftId) != Relations.AddressShare(Relations.SprayId),
                      "the places with no spot on the town's map are served at different addresses");

                // ---- the switch ----
                Relations.On = false;
                Check(!Places.IsKnown(o, sid) && !Places.IsKnown(o, sid2) && Places.Listed(o).Count == listed,
                      "LAB OFF: the hidden shops stay hidden, learned or not", Places.Listed(o).Count);
                Check(Relations.Factor(s, "junkyard") == 1f && Relations.Price(s, "taxi", 20) == 20 && Relations.DealText(s, "junkyard") == "" &&
                      Relations.StandingLine(s, Places.ById("junkyard")) == "",
                      "LAB OFF: every price is the list price, and no page says a standing");
                o.relations.forceSpecial = true;
                int drops = o.relations.drops;
                Check(Relations.RollOrder(o, true, 0f, 0f, 0, out sp) == null && !sp && Relations.JudgeDelivery(o, "dealer", false, late, 1f) == null &&
                      o.relations.drops == drops && Relations.Points(o, "dealer") == 0,
                      "LAB OFF: no business order, no special delivery, nothing judged");
                o.relations.forceSpecial = false;
                Relations.On = true;
                Check(Places.IsKnown(o, sid) && Relations.Price(s, "junkyard", 200) == 180, "LAB ON again: as it was");
                var row = LabSwitches.Rows().Find(r => r.id == "relations");
                Check(row != null && row.Present && row.Default, "LAB has the row, NEW by default", row != null ? row.name : "none");

                // ---- v33: a career from before it ----
                var old = JsonUtility.FromJson<LifeState>("{\"saveVersion\":31,\"day\":50,\"placesSeededAt\":31}");
                old.relations = null;
                LifeSimManager.Migrate(old);
                Check(old.saveVersion >= 33 && old.saveVersion == new LifeState().saveVersion, "a v31 save is stamped v33, the current version", old.saveVersion);
                bool allNeutral = old.relations != null && old.relations.standing != null && old.relations.standing.Count == 0 && old.relations.drops == 0;
                foreach (var b in Relations.Businesses(old)) if (Relations.Level(old, b.id) != 2) allNeutral = false;
                Check(allNeutral && Relations.Businesses(old).Count == 6, "every place is neutral and nothing is on the record");
                Check(!Places.IsKnown(old, Relations.NightShiftId) && !Places.IsKnown(old, Relations.SprayId), "and no hidden shop is known");
                string once = JsonUtility.ToJson(old);
                LifeSimManager.Migrate(old);
                Check(JsonUtility.ToJson(old) == once, "a second pass changes nothing");
                LifeSimManager.MigrateToTrackRecords(o);   // (v35: this test's career has not begun its month of track times)
                LifeSimManager.MigrateToPhone(o);          // (v36: the step above stamps its own version)
                LifeSimManager.MigrateToFootage(o);        // (v37: the career's own mark)
                LifeSimManager.MigrateToTrunk(o);          // (v38: what lies in the trunk)
                LifeSimManager.MigrateToPistons(o);        // (v39: the pistons under a blower)
                LifeSimManager.MigrateToShells(o);         // (v40: the shells, the clubs)
                LifeSimManager.MigrateToWear(o);           // (v41: the person he made)
                LifeSimManager.MigrateToDriverFile(o);     // (v42: his own page, the floor jack)
                LifeSimManager.MigrateToCloset(o);         // (v43: what he owns to wear)
                var worked = JsonUtility.FromJson<LifeState>(JsonUtility.ToJson(o));
                string before = JsonUtility.ToJson(worked);
                worked.saveVersion = 31;
                LifeSimManager.Migrate(worked);
                Check(JsonUtility.ToJson(worked) == before, "the step run again on a career with standings and both shops known changes nothing", FirstDifference(before, JsonUtility.ToJson(worked)));
                var v30 = JsonUtility.FromJson<LifeState>("{\"saveVersion\":30,\"day\":50}");
                LifeSimManager.Migrate(v30);
                Check(v30.saveVersion >= 33 && v30.relations != null, "a v30 save comes through v31 and v33", v30.saveVersion);
                var born = LifeRules.SeedNewGame("RELBORN", 30, LifeRules.DefaultJobIndex);
                Check(born.saveVersion >= 33 && born.relations != null && born.relations.standing.Count == 0 && Relations.NextHidden(born) == Relations.NightShiftId,
                      "a new career is born at v33: neutral everywhere, both shops hidden", born.saveVersion);
                LifeSimManager.MigrateToRelations(null);
                Check(true, "the step throws nothing on a null");
            }
            finally
            {
                Relations.On = onWas;
                Relations.NowOverride = nowWas;
                Places.lastHeard = heardWas;
            }
        }
    }
}
