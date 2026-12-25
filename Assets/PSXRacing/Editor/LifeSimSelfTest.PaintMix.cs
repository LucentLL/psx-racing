using System.Text;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>PAINT MIX (paint-1224): the colour as an index and in a save, with the row on and off; what an old save shows.</summary>
    public static partial class LifeSimSelfTest
    {
        public static void RunPaintMix(out string text)
        {
            log = new StringBuilder();
            failures = 0;
            Guard(nameof(TestPaintMix), TestPaintMix);
            Guard(nameof(TestPaintShop), TestPaintShop);
            Line(failures == 0 ? "PAINT MIX SELF-TEST OK" : "PAINT MIX SELF-TEST FAILED (" + failures + ")");
            text = log.ToString();
        }

        static void TestPaintMix()
        {
            Line("paint mix:");
            bool was = PaintMix.On;
            int visit = HomeCalls.TaxiVisitOrd; string place = HomeCalls.TaxiPlaceId;
            try
            {
                Check(!PaintMix.Default, "the sliders are off by default (LAB)");
                int mix = PaintMix.FromSliders(268f, 62f, 38f);
                Check(PaintMix.IsMix(mix) && !PaintMix.IsMix(0) && !PaintMix.IsMix(6) && !PaintMix.IsMix(-1), "a mixed colour is told from a livery's index", mix.ToString("X"));
                Check(PaintMix.TryParse(PaintMix.SaveName(mix), out int back) && back == mix, "and back from the save's text", PaintMix.SaveName(mix));
                Check(!PaintMix.TryParse("coupe_97_red_512x256", out _) && !PaintMix.TryParse("", out _) && !PaintMix.TryParse("#12", out _) && !PaintMix.TryParse("#GGGGGG", out _),
                      "a livery's name is no mixed colour");
                PaintMix.ToSliders(PaintMix.ColorOf(mix), out float h, out float s1, out float b);
                Check(Mathf.Abs(h - 268f) <= 2f && Mathf.Abs(s1 - 62f) <= 1f && Mathf.Abs(b - 38f) <= 1f, "the sliders come back where they stood", $"{h} / {s1} / {b}");
                foreach (var (c, name) in new[] { (new Color32(17, 18, 20, 255), "BLACK"), (new Color32(226, 227, 223, 255), "WHITE"), (new Color32(163, 167, 173, 255), "SILVER"),
                                                  (new Color32(176, 16, 24, 255), "RED"), (new Color32(24, 50, 124, 255), "DARK BLUE"), (new Color32(228, 176, 20, 255), "YELLOW") })
                    Check(PaintMix.NameOf(PaintMix.Code(c)) == name, "a " + name.ToLowerInvariant() + " is called so", PaintMix.NameOf(PaintMix.Code(c)));

                int n = 0, can = 0;
                foreach (var key in System.Linq.Enumerable.Concat(CarModelLibrary.RacerKeys, CarModelLibrary.KeptKeys))
                {
                    n++;
                    var d = CarModelLibrary.Load(key);
                    if (d != null && d.key == key && PaintMix.Can(d)) can++; else Line("    the sliders do not work on " + key);
                }
                Check(can == n, "the sliders work on every player shell", can + " of " + n);

                int rows = 0, rowsCan = 0;
                var without = new System.Collections.Generic.SortedSet<string>();
                foreach (var c in CarCatalog.All)
                {
                    if (c == null) continue;
                    rows++;
                    if (PaintMix.Can(Paint.DefFor(c))) rowsCan++; else without.Add(CarModelLibrary.KeyFor(c));
                }
                Check(rowsCan == rows, "and for every car in the catalogue", rowsCan + " of " + rows + (without.Count > 0 ? ", not on " + string.Join(", ", without) : ""));
                // the emergency car of a save without a catalogue row stands on the first pack shell: its page stays the old one
                Check(!PaintMix.Can(CarModelLibrary.Load(CarModelLibrary.Default)) == !CarModelLibrary.OwnerShell(CarModelLibrary.Default),
                      "a shell without a mask keeps the ready-made colours", CarModelLibrary.Default);

                var s = LifeRules.SeedNewGame("TESTER", 25, LifeRules.DefaultJobIndex);
                var spec = System.Linq.Enumerable.First(CarCatalog.All, c => c != null && CarModelLibrary.KeyFor(c) == "coupe_97");
                var car = CarMarket.MakeOwnedCar(s, spec, 90, 61000f, spec.price);
                s.cars.Add(car); s.activeCar = car.id;
                var def = Paint.DefFor(spec);
                int factory = Paint.FactorySkin(spec, def);
                s.money = 500000;
                // a shop takes an order at its counter only: stand in the paint shop, the car too
                HomeCalls.TaxiVisitOrd = Duty.NowOrd(s);
                foreach (var pl in Places.Listed(s)) if (CarWhere.VenueOfKind(pl.kind) == CarWhere.VenuePaint) { HomeCalls.TaxiPlaceId = pl.id; car.standAt = pl.id; break; }
                Check(CarWhere.CounterRefusal(s, car, CarWhere.VenuePaint) == null, "at the paint shop's counter", CarWhere.CounterRefusal(s, car, CarWhere.VenuePaint));
                PaintMix.On = false;
                Check(Paint.Respray(s, car, mix) != null, "row off: a mix cannot be booked");
                PaintMix.On = true;
                Check(Paint.SkinFor(car, spec, def) == factory, "row on: a car never resprayed keeps its factory livery");
                // the price: the same car, the same morning, once in a ready-made colour and once in a mixed one
                string bill = JsonUtility.ToJson(s); int Paid(int skin) { var t = JsonUtility.FromJson<LifeState>(bill); int had = t.money; return Paint.Respray(t, t.FindCar(car.id), skin) == null ? had - t.money : -1; }
                int ready = System.Array.FindIndex(def.skinNames, x => x.Contains("_blue_")), a1 = Paid(ready), a2 = Paid(mix), a3 = Paid(PaintMix.FromSliders(0f, 0f, 0f));
                Check(a1 > 0 && a2 == a1 && a3 == a1, "a mixed colour costs what a ready-made one costs", $"${a1} ready-made, ${a2} and ${a3} mixed");
                string err = Paint.Respray(s, car, mix);
                Check(err == null, "row on: a mix is booked", err);
                Check(Paint.InBooth(s, car) != null && Paint.InBooth(s, car).paintSkin == PaintMix.SaveName(mix), "the job carries the colour", Paint.InBooth(s, car)?.paintSkin);
                LifeRules.SleepUntilMorning(s);
                Check(Paint.SkinFor(car, spec, def) == mix, "the next morning the car wears it", Paint.LabelOf(def, Paint.SkinFor(car, spec, def)));
                var round = JsonUtility.FromJson<LifeState>(JsonUtility.ToJson(s)).FindCar(car.id);
                Check(round != null && Paint.SkinFor(round, spec, def) == mix, "and after a save and a load");
                PaintMix.On = false;
                int off = Paint.SkinFor(car, spec, def);
                Check(off >= 0 && off < def.SkinCount, "row off: the nearest ready-made livery, no error", Paint.LabelOf(def, off));
                PaintMix.On = true;

                var m1 = PaintMix.MaterialFor(def, mix); var m2 = PaintMix.MaterialFor(def, mix);
                Check(m1 == m2 && m1 != null && m1.GetVector("_PSXTint").w == 1f && m1.IsKeywordEnabled(PaintMix.Keyword), "one material for a car and a colour");
                bool clean = true;
                foreach (var m in def.skinMaterials) if (m.GetVector("_PSXTint").w != 0f || m.IsKeywordEnabled(PaintMix.Keyword)) clean = false;
                Check(clean && PaintMix.MaterialFor(def, 0) == def.skinMaterials[0], "the liveries themselves are untouched");
            }
            finally { PaintMix.On = was; HomeCalls.TaxiVisitOrd = visit; HomeCalls.TaxiPlaceId = place; }
        }
    }
}
