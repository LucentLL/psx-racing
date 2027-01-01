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
            log = new System.Text.StringBuilder(); failures = 0; Guard(nameof(TestWheelSize), TestWheelSize); Guard(nameof(TestWheelFit), TestWheelFit); Line(failures == 0 ? "WHEEL SIZES OK" : "WHEEL SIZES FAILED (" + failures + ")");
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
                { var e = WheelSize.On(c, new WheelSize.Set(new WheelSize.Axle(d, h, 20), new WheelSize.Axle(d, r, 20)), true); most = Mathf.Max(most, Mathf.Abs(e.gripF - 1f), Mathf.Abs(e.gripR - 1f)); apart = Mathf.Max(apart, Mathf.Abs(e.gripF - e.gripR)); if (e.pull > 1f) odd += c.id + " pulls harder, "; }
            }
            Check(cars > 300 && odd == "", "every car has its own size, changes nothing on it, and the page starts at one that is made", cars + " cars " + odd); Check(most <= 0.05f + 1e-4f && apart <= 0.03f + 1e-4f, "never more than 5 percent of grip on an axle, never more than 3 between the two", most.ToString("0.000") + ", " + apart.ToString("0.000"));
            var road = CarCatalog.Get("honda_s2000__99"); var wide = WheelSize.On(road, Z(17, 18, 25), true); var small = WheelSize.On(road, Z(15, 14, 45), true);
            Check(WheelSize.Label(road, 0, Z(17, 18, 25).f) == "255/40-17" && WheelSize.Label(road, 0, Z(15, 14, 45).f) == "205/60-15", "its tires", WheelSize.Label(road, 0, Z(17, 18, 25).f)); Check(WheelSize.Words(wide, small) == "MORE GRIP, A LITTLE HEAVIER" && Mathf.Abs(wide.trackF - 0.040f) < 1e-4f, "from 15x7 to 17x9 in words, and the track", WheelSize.Words(wide, small) + ", " + wide.trackF.ToString("0.000"));
            Check(WheelSize.Price(900, Z(15, 14, 45)) == 900 && WheelSize.Price(900, Z(17, 18, 25)) == 1120 && WheelSize.UsedShare(Z(16, 15, 40)) == 0.5f && WheelSize.UsedShare(Z(17, 18, 25)) < 0.4f, "what it costs, and that a wide one brings less", "$" + WheelSize.Price(900, Z(17, 18, 25)));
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
