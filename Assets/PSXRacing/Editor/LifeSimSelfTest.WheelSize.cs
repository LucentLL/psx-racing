using System;
using System.Collections.Generic;
using PSXRacing.LifeSim;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    public static partial class LifeSimSelfTest
    {
        /// <summary>Wheels in sizes alone: RunWheelSize, result PSXRacing_selftest_wheelsize.txt.</summary>
        public static void RunWheelSize()
        {
            log = new System.Text.StringBuilder(); failures = 0; Guard(nameof(TestWheelSize), TestWheelSize); Guard(nameof(TestWheelFit), TestWheelFit); Guard(nameof(TestWheelTrade), TestWheelTrade); Line(failures == 0 ? "WHEEL SIZES OK" : "WHEEL SIZES FAILED (" + failures + ")");
            Debug.Log(log.ToString()); System.IO.File.WriteAllText(System.IO.Path.Combine(Application.dataPath, "../PSXRacing_selftest_wheelsize.txt"), log.ToString());
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(failures == 0 ? 0 : 1);
        }
        static WheelSize.Set Z(int dia, int half, int offset) => new WheelSize.Set(new WheelSize.Axle(dia, half, offset), new WheelSize.Axle(dia, half, offset));

        static void TestWheelSize()
        {
            Line("WHEELS IN SIZES (owner, 12-31)"); var z = new WheelSize.Set(new WheelSize.Axle(17, 18, 25), new WheelSize.Axle(17, 19, -5)); string key = WheelSize.Sized("@w:x:gold", z);
            Check(key == "@w:x:gold:17x9.0+25/17x9.5-5" && WheelSize.Read(key, out var back) && back.f.Same(z.f) && back.r.Same(z.r) && WheelSize.Bare(key) == "@w:x:gold", "a size goes into the key and comes back out", key);
            var culture = System.Threading.Thread.CurrentThread.CurrentCulture; bool abroad; try { System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("de-DE"); abroad = z.ToString() == "17x9.0+25/17x9.5-5" && WheelSize.Read(key, out _); } finally { System.Threading.Thread.CurrentThread.CurrentCulture = culture; }
            Check(abroad, "on a computer that writes 9,0 too");
            string bad = ""; foreach (var t in new[] { "", "civic_eg", "@t:civic_eg:gold", "@w:x::", "@w:x::17x9.0+25", "@w:x::17x9.3+25/17x9.0+25", "@w:x::99x9.0+25/17x9.0+25", "@w:x::17+25/17+25" }) if (WheelSize.Has(t)) bad += "[" + t + "] "; Check(bad == "", "no size where there is none, or a broken one", bad);
            string odd = ""; float most = 0f, apart = 0f; int cars = 0; foreach (var c in CarCatalog.All)
            {
                cars++; var own = WheelSize.Stock(c); if (own.f.dia < 12 || own.r.dia > 20 || WheelSize.Tire(c, 0, own.f) != c.tyreFWidthMm || WheelSize.Tire(c, 1, own.r) != c.tyreRWidthMm) odd += c.id + " " + own + ", "; var same = WheelSize.On(c, own, false); if (Mathf.Abs(same.gripF - 1f) + Mathf.Abs(same.gripR - 1f) + Mathf.Abs(same.trackF) + Mathf.Abs(same.trackR) > 1e-4f) odd += c.id + " changes on its own size, ";
                var start = WheelSize.Start(c); for (int i = 0; i < 2; i++) if (!WheelSize.Made(c, i, start.Of(i))) odd += c.id + " starts at " + start + ", ";
                for (int d = WheelSize.MinDia; d <= WheelSize.MaxDia; d++) for (int h = WheelSize.MinHalf; h <= WheelSize.MaxHalf; h++) for (int r = WheelSize.MinHalf; r <= WheelSize.MaxHalf; r += 5)
                { var e = WheelSize.On(c, new WheelSize.Set(new WheelSize.Axle(d, h, 20), new WheelSize.Axle(d, r, 20)), true); most = Mathf.Max(most, Mathf.Abs(e.gripF - 1f), Mathf.Abs(e.gripR - 1f)); apart = Mathf.Max(apart, Mathf.Abs(e.gripF - e.gripR)); if (e.pull > 1f) odd += c.id + " pulls harder, "; if (e.kg < -4f * WheelSize.MostSaved - 0.01f || e.kg < -WheelSize.TrackKg(c) - 0.01f) odd += c.id + " saves " + (-e.kg).ToString("0.0") + " kg, "; }
            }
            Check(cars > 300 && odd == "", "every car has its own size, changes nothing on it, and the page starts at one that is made", cars + " cars " + odd); Check(most <= 0.05f + 1e-4f && apart <= 0.03f + 1e-4f, "never more than 5 percent of grip on an axle, never more than 3 between the two", most.ToString("0.000") + ", " + apart.ToString("0.000"));
            var road = CarCatalog.Get("honda_s2000__99"); var wide = WheelSize.On(road, Z(17, 18, 25), true); var small = WheelSize.On(road, Z(15, 14, 45), true);
            Check(WheelSize.Label(road, 0, Z(17, 18, 25).f) == "255/40-17" && WheelSize.Label(road, 0, Z(15, 14, 45).f) == "205/60-15", "its tires", WheelSize.Label(road, 0, Z(17, 18, 25).f)); Check(WheelSize.Words(wide, small) == "MORE GRIP, A LITTLE HEAVIER" && Mathf.Abs(wide.trackF - 0.040f) < 1e-4f, "from 15x7 to 17x9 in words, and the track", WheelSize.Words(wide, small) + ", " + wide.trackF.ToString("0.000"));
            Check(WheelSize.Price(900, Z(15, 14, 45)) == 900 && WheelSize.Price(900, Z(17, 18, 25)) == 1120 && WheelSize.UsedShare(Z(16, 15, 40)) == 0.5f && WheelSize.UsedShare(Z(17, 18, 25)) < 0.4f, "what it costs, and that a wide one brings less", "$" + WheelSize.Price(900, Z(17, 18, 25)));
        }

        /// <summary>A set in a size in his hands: color, price, offer, and the cars it does not go on. Needs one wheel out of a folder (WheelImport).</summary>
        static void TestWheelTrade()
        {
            Line("A SET IN A SIZE: BOUGHT, SOLD, AND HELD AGAINST ANOTHER CAR"); string id = null; foreach (var g in Resources.LoadAll<GameObject>("Wheels")) { var d = g.GetComponent<WheelDesign>(); if (d != null) { id = d.id; break; } }
            Check(id != null, "a wheel of the shop's own is in the game (WheelImport)", id ?? "none"); if (id == null) return; var z = Z(17, 18, 25); string key = WheelSize.Sized(WheelKinds.Own + id + ":", z);
            Check(WheelSize.Short(z) == "17X9.0 +25" && WheelKinds.InPaint(key, 2) == WheelKinds.Own + id + ":gold:" + z && WheelKinds.PaintOf(WheelKinds.InPaint(key, 2)) == 2, "another color keeps the size", WheelKinds.InPaint(key, 2));
            var s = new LifeState { day = 400, money = 10000 }; s.cars.Add(new OwnedCar { id = "m", specId = "honda_s2000__99" }); s.activeCar = "m"; var spec = CarCatalog.Get(s.ActiveCar); string loses = ""; foreach (int d in new[] { 14, 15, 17, 19 }) foreach (int h in new[] { 11, 14, 18, 21 }) foreach (int o in new[] { 0, 25, 55 }) { string k = WheelSize.Sized(key, Z(d, h, o)); int tag = WheelKinds.Tag(s, s.ActiveCar, spec, k), back = WheelKinds.Offer(s, new WheelKinds.Stored { key = k }); if (tag <= 0 || back >= tag * 0.8f) loses += k + " " + tag + "/" + back + ", "; }
            Check(loses == "", "bought and sold again always costs him, in every size", loses); Check(WheelKinds.Offer(s, new WheelKinds.Stored { key = WheelSize.Sized(key, Z(16, 15, 40)) }) > 0, "and they take it");
            // one that no small car's strut clears: judged for the car it is held against, never by the one it came from
            CarSpec small = CarCatalog.Get("honda_civic_sir_ii__eg___92"); string no = WheelSize.Sized(key, Z(17, 18, 55)); var car = new OwnedCar { id = "sz", specId = small.id, noWheels = true }; s.cars.Add(car); s.wheelRack.Clear(); s.wheelRack.Add(no); WheelSets.Fit(s, car, small, no);
            Check(WheelSets.NoFit(small, no) != null && s.wheelRack.Count == 1 && car.noWheels, "a set that does not clear the strut is not put on, and not lost", WheelSets.NoFit(small, no)); Check(!Shells.On || Shells.NeedsWheels(s) == car, "and is no set for a car on stands: the yard has one");
            s.wheelRack.Add(CarModelLibrary.KeyFor(small)); Check(Shells.NeedsWheels(s) == null, "with its own in storage it needs none"); Check(WheelKinds.LeavesBare(s, new WheelKinds.Stored { key = CarModelLibrary.KeyFor(small) }) == car, "and selling those is warned about, whatever else lies there");
            // ---- a used set at the yard, and round and round with sizes at the shop, the yard and in the garage ----
            bool wasNew = WheelKinds.NewOnes, wasOn = PlaceShops.WheelsOn; try
            {
                WheelKinds.NewOnes = PlaceShops.WheelsOn = true; int seen = 0, weeks = 0; string cheap = "", same = ""; for (int w = 1; w <= 104; w++) { s.day = w * 7; s.usedSetWeek = 0; weeks++; string k = UsedSets.AtTheYard(s); if (k != UsedSets.AtTheYard(s)) same += w + " "; if (k == null) continue; seen++; int ask = UsedSets.Price(s, k), give = WheelKinds.Offer(s, new WheelKinds.Stored { key = k }); if (give >= ask * 0.85f * 0.98f || !WheelSize.Has(k)) cheap += k + " " + ask + "/" + give + ", "; }
                Check(seen > 30 && seen < 90 && cheap == "" && same == "", "some weeks the yard has a used set; it asks more than the shop gives", seen + " of " + weeks + " weeks " + cheap + same);
                var me = s.ActiveCar; s.cars.Remove(car); s.wheelRack.Clear(); s.rackRash.Clear(); s.relations = null; s.money = 200000; s.calendarLog.Clear(); me.wheelKey = ""; me.noWheels = false; var rnd = new System.Random(11); int sets = 1, buys = 0, sales = 0, used = 0, refused = 0; string up = "";
                int Worth() { int sum = s.money; foreach (var k in s.wheelRack) sum += WheelKinds.Offer(s, new WheelKinds.Stored { key = k }); if (!me.noWheels) sum += WheelKinds.Offer(s, new WheelKinds.Stored { key = WheelSets.Current(me, spec) }); return sum; }
                int had = Worth(), start = had; for (int i = 0; i < 600 && up == ""; i++)
                {
                    Town.TownReturn.Pending = true; Town.TownReturn.VenueName = PlaceShops.WheelsName; string what = ""; int dice = rnd.Next(6); s.day = 7 * (1 + i / 4);
                    if (dice == 0) { string k = WheelSize.Sized(WheelKinds.InPaint(WheelKinds.Own + id + ":", rnd.Next(WheelKinds.RarePaint)), new WheelSize.Set(new WheelSize.Axle(rnd.Next(14, 20), rnd.Next(11, 22), 5 * rnd.Next(0, 12)), new WheelSize.Axle(rnd.Next(14, 20), rnd.Next(11, 22), 5 * rnd.Next(0, 12)))); string said = me.noWheels ? "-" : WheelKinds.Buy(s, me, spec, k, false); if (said == null) { buys++; sets++; what = "buy " + k; } else if (said == "DOES NOT GO ON") refused++; }
                    else if (dice == 1 && s.wheelRack.Count > 0) { var l = WheelKinds.Mine(s); if (WheelKinds.Sell(s, l[rnd.Next(l.Count)]) == null) { sales++; sets--; what = "sell"; } } else if (dice == 2 && s.wheelRack.Count > 0) { string k = s.wheelRack[rnd.Next(s.wheelRack.Count)]; what = "put on " + k; if (me.noWheels) WheelSets.Fit(s, me, spec, k); else WheelKinds.Buy(s, me, spec, k, true); }
                    else if (dice == 3) { what = "take off"; WheelSets.Store(s, me, spec); } else if (dice == 4) { string k = UsedSets.AtTheYard(s); if (k != null && UsedSets.Buy(s, k) == null) { used++; sets++; what = "the yard's " + k; if (UsedSets.AtTheYard(s) != null) up += "the same used set twice; "; } } else if (Shells.NeedsWheels(s) == me && Shells.BuyWheelSet(s, me) == null) { sets++; what = "a plain set"; }
                    int now = Worth(); if (now > had) up += what + " +$" + (now - had) + "; "; had = now; if (s.wheelRack.Count + (me.noWheels ? 0 : 1) != sets) up += what + ": a set too many or too few; "; if (!me.noWheels && WheelSets.NoFit(spec, WheelSets.Current(me, spec)) != null) up += what + ": on the car and does not go on it; ";
                }
                Check(up == "" && buys > 10 && sales > 10 && used > 3 && refused > 5 && had < start, "600 steps with sizes: never a dollar more, never a set out of nothing, never one on the car that does not go on it", buys + " bought, " + refused + " refused, " + used + " used ones, " + sales + " sold, $" + start + " to $" + had + " " + up); s.cars.Add(car);
            }
            finally { WheelKinds.NewOnes = wasNew; PlaceShops.WheelsOn = wasOn; Town.TownReturn.Clear(); }
            string rubs = null; foreach (var c in CarCatalog.All) if (WheelFit.Of(c, z).result == WheelFit.Result.Rubs) { rubs = c.name; var o = new OwnedCar { id = "rb", specId = c.id }; s.wheelRack.Clear(); s.wheelRack.Add(key); WheelSets.Fit(s, o, c, key); Check(o.wheelKey == key && WheelFit.Wear(o) > 1f, "a set that rubs goes on, and wears its tires", c.name); break; } if (rubs == null) Line("  --   17x9 +25 rubs on no car: not checked");
        }

        static void TestWheelFit()
        {
            Line("A SIZE ON A CAR"); string own = "", gone = ""; var count = new Dictionary<WheelFit.Result, int>(); foreach (WheelFit.Result r in Enum.GetValues(typeof(WheelFit.Result))) count[r] = 0;
            foreach (var c in CarCatalog.All) { var v = WheelFit.Of(c, WheelSize.Stock(c)); if (v.result != WheelFit.Result.Fits) own += c.id + " " + v.why + ", "; count[WheelFit.Of(c, Z(17, 18, 25)).result]++; if (WheelFit.Of(c, Z(17, 18, 55)).result == WheelFit.Result.Fits && c.tyreFWidthMm < 200) gone += c.id + ", "; }
            Check(own == "", "every car fits on its own size", own); Check(gone == "", "nine inches with the offset of a narrow one never clears a small car's strut", gone); Check(count[WheelFit.Result.Fits] > 0 && count[WheelFit.Result.Fits] < 300, "17x9 +25: fits some cars, not all", string.Join(", ", new List<string>(Array.ConvertAll((WheelFit.Result[])Enum.GetValues(typeof(WheelFit.Result)), r => r + " " + count[r]))));
            string a = ""; foreach (var id in new[] { "honda_s2000__99", "honda_civic_sir_ii__eg___92", "nismo_skyline_gt_r_r_tune__r34___99" }) { var c = CarCatalog.Get(id); foreach (var s in new[] { Z(15, 14, 45), Z(16, 15, 40), Z(17, 18, 25), Z(18, 19, 10) }) { var v = WheelFit.Of(c, s); a += "\n         " + c.name + " " + s.f + ": " + v.why + " (out " + v.outMm.ToString("0") + " mm, strut " + v.strutMm.ToString("0") + " mm, lock " + v.lockDeg + ")"; } } Line("  --   the same sets on three cars:" + a);
            var civic = CarCatalog.Get("honda_civic_sir_ii__eg___92"); var mine = new OwnedCar { specId = civic.id }; int kg = Upgrades.EffectiveKg(mine, civic); WheelKinds.Wear(mine, civic, WheelSize.Sized("@w:x:", Z(18, 20, 10)), CarModelLibrary.KeyFor(civic)); int with = Upgrades.EffectiveKg(mine, civic);
            Check(with - kg == WheelSize.KgOn(mine.wheelKey, civic) && !Upgrades.HasMod(mine, Upgrades.Mod.TrackWheels), "its weight is on the scales once, not twice", kg + " to " + with + " kg"); WheelKinds.Wear(mine, civic, CarModelLibrary.KeyFor(civic), mine.wheelKey); Check(Upgrades.EffectiveKg(mine, civic) == kg && WheelFit.Wear(mine) == 1f, "and gone with it");
            var set = WheelSize.Sized("@w:x:", Z(17, 18, 25)); Check(WheelFit.Of(CarCatalog.Get("honda_s2000__99"), "roadster_99").result == WheelFit.Result.Fits && WheelFit.Of(CarCatalog.Get("honda_s2000__99"), set).why != null, "a set without a size fits as it is; one with a size is judged by the car it is held against");
        }
    }
}
