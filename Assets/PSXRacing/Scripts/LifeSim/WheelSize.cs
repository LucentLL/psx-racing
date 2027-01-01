using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// WHEELS IN SIZES (owner, 2026-12-31: "I want aftermarket wheels to be different diameters, widths, and offsets"). The size belongs to the set, as the
    /// fourth part of its key: "@w:DESIGN:COLOR:17x9.0+25/17x9.5+22", front then rear: diameter and width of the rim in inches, offset in mm. It is stored,
    /// sold and put on another car with the key. A set of a car (a shell's key) or a key without a size fits every car as it is, the rule of 11-06.
    ///
    /// The tire keeps the car's own overall height: gearing, speedometer and the car's stance stay. What changes: how far out the wheel stands (offset), how
    /// wide the tire is, how high its sidewall, what it weighs. <see cref="On"/> says what a size does on ONE car; no number in here is for a certain car
    /// except what its sheet and Resources/wheel_stock.txt (the rim size off its tire label, tools/gt4/wheel_stock.py) say.
    /// </summary>
    public static class WheelSize
    {
        /// <summary>One axle: rim diameter (in), rim width in HALF inches, offset (mm; more = the wheel sits further in).</summary>
        public struct Axle
        {
            public int dia, half, offset;
            public Axle(int dia, int half, int offset) { this.dia = dia; this.half = half; this.offset = offset; }
            public float Inches => half * 0.5f;
            public override string ToString() => dia + "x" + Inches.ToString("0.0", CultureInfo.InvariantCulture) + (offset < 0 ? "-" : "+") + Mathf.Abs(offset);
            public bool Same(Axle o) => dia == o.dia && half == o.half && offset == o.offset;
        }
        public struct Set
        {
            public Axle f, r;
            public Set(Axle f, Axle r) { this.f = f; this.r = r; }
            public Axle Of(int axle) => axle == 0 ? f : r;
            public Set With(int axle, Axle a) => axle == 0 ? new Set(a, r) : new Set(f, a);
            public bool Staggered => f.dia != r.dia || f.half != r.half;
            public override string ToString() => f + "/" + r;
        }

        // ---- what is sold ----------------------------------------------------------------------------------------------------------------------------
        public const int MinDia = 14, MaxDia = 19, MinHalf = 11, MaxHalf = 21, MinOffset = 0, MaxOffset = 55, OffsetStep = 5;
        /// <summary>The least sidewall a tire is made with here (mm): a rim that leaves less is not sold for this car.</summary>
        public const float LeastSidewall = 55f;

        // ---- ASSUMPTIONS, all of them in this one place --------------------------------------------------------------------------------------------------
        /// <summary>The car table has no offset. A factory wheel is taken to sit at +45 up to seven inches, and 7.5 mm further out for every inch more. Only the
        /// DIFFERENCE from it counts on a car.</summary>
        public static int StockOffset(int half) => Mathf.RoundToInt(45f - 7.5f * Mathf.Max(0f, half * 0.5f - 7f));
        /// <summary>Nothing says where a car's struts are. One rule for all: the tire's inner edge may come an inch further in than the factory's.</summary>
        public const float StrutRoom = 25.4f;
        /// <summary>The brakes need the factory's rim, or one an inch smaller.</summary>
        public const int SmallerRim = 1;
        /// <summary>How far a wheel comes up in a hard corner or over a bump at full lock (m).</summary>
        public const float Bump = 0.05f;
        /// <summary>NO DATA HAS THE WEIGHT OF A WHEEL, neither the car table nor GT4's sheet. ASSUMED, one rule for every car: kg for each square inch of rim
        /// (diameter times width), an ordinary factory casting, one from the shop, and a light one. It is too much for a car that left the factory on forged
        /// wheels (by the rule 12.4 kg a rim on the '99 R34, in life roughly 10), and that is why there is a limit. With a light 17x9 it cuts in on 102 of the 321 cars:</summary>
        const float FactoryMetal = 0.069f, ShopMetal = 0.060f, LightMetal = 0.045f;
        /// <summary>...no set saves more than this a corner, rim and tire together (coordinator, 12-31), and none more on the whole car than the part TRACK
        /// WHEELS takes off it (<see cref="TrackKg"/>). So no size is quicker on a straight than that part.</summary>
        public const float MostSaved = 2.5f;
        /// <summary>The lock every car has at low speed (CarController.maxSteerLowSpeedDeg, as it leaves the factory).</summary>
        public const int FullLock = 34;

        // ---- the key -------------------------------------------------------------------------------------------------------------------------------------
        static string Fourth(string key) { if (string.IsNullOrEmpty(key) || key[0] != '@') return null; var p = key.Split(':'); return p.Length > 3 && p[3].Length > 0 ? p[3] : null; }
        public static bool Has(string key) => Read(key, out _);
        /// <summary>The size in a key. False: it has none (it fits as it is), or one nobody makes.</summary>
        public static bool Read(string key, out Set size)
        {
            size = default; string t = Fourth(key); if (t == null) return false; var p = t.Split('/'); return p.Length == 2 && One(p[0], out size.f) && One(p[1], out size.r);
        }
        static bool One(string t, out Axle a)
        {
            a = default; int x = t.IndexOf('x'), s = t.LastIndexOfAny(new[] { '+', '-' }); if (x < 1 || s < x + 2) return false;
            if (!int.TryParse(t.Substring(0, x), NumberStyles.None, CultureInfo.InvariantCulture, out a.dia) || !float.TryParse(t.Substring(x + 1, s - x - 1), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out float w)
                || !int.TryParse(t.Substring(s + 1), NumberStyles.None, CultureInfo.InvariantCulture, out a.offset)) return false;
            a.half = Mathf.RoundToInt(w * 2f); if (t[s] == '-') a.offset = -a.offset;
            return a.dia >= 10 && a.dia <= 24 && a.half >= 8 && a.half <= 28 && Mathf.Abs(w * 2f - a.half) < 1e-3f && Mathf.Abs(a.offset) <= 90;
        }
        /// <summary>The same wheel in this size (its other parts stay).</summary>
        public static string Sized(string key, Set size)
        {
            var p = new List<string>((key ?? "").Split(':')); while (p.Count < 3) p.Add(""); if (p.Count > 3) p.RemoveRange(3, p.Count - 3); p.Add(size.ToString()); return string.Join(":", p);
        }
        /// <summary>As a shelf says it: 17X9.0 +25, and the rear beside it where it is another.</summary>
        public static string Short(Set z) { string One(Axle a) => a.ToString().ToUpperInvariant().Replace("+", " +").Replace("-", " -"); return z.f.Same(z.r) ? One(z.f) : One(z.f) + " / " + One(z.r); }
        /// <summary>The key without its size.</summary>
        public static string Bare(string key) { if (Fourth(key) == null) return key; var p = key.Split(':'); return p[0] + ":" + p[1] + ":" + p[2]; }

        // ---- what a car has from the factory ---------------------------------------------------------------------------------------------------------------
        static Dictionary<string, (int f, int r)> rims;
        static (int f, int r) Rims(string id)
        {
            if (rims == null)
            {
                rims = new Dictionary<string, (int, int)>(); var t = Resources.Load<TextAsset>("wheel_stock"); if (t == null) Debug.LogWarning("WheelSize: no table of the factory rims");
                else foreach (var line in t.text.Split('\n')) { var p = line.Trim().Split(' '); if (p.Length >= 3 && int.TryParse(p[1], out int f) && int.TryParse(p[2], out int r)) rims[p[0]] = (f, r); }
            }
            return id != null && rims.TryGetValue(id, out var v) ? v : (15, 15);
        }
        static int TireMm(CarSpec s, int axle) { int f = s != null && s.tyreFWidthMm > 0 ? s.tyreFWidthMm : 205; return axle == 0 ? f : s != null && s.tyreRWidthMm > 0 ? s.tyreRWidthMm : f; }
        static int TallMm(CarSpec s, int axle) { int f = s != null && s.tyreFDiaMm > 0 ? s.tyreFDiaMm : 620; return axle == 0 ? f : s != null && s.tyreRDiaMm > 0 ? s.tyreRDiaMm : f; }

        /// <summary>The tire that goes on a rim this wide: from 5.5 in by half inches.</summary>
        static readonly int[] Tires = { 175, 185, 195, 205, 215, 225, 235, 255, 265, 275, 295 };
        static int TireFor(int half) => half < MinHalf ? 165 : Tires[Mathf.Clamp(half - MinHalf, 0, Tires.Length - 1)] + 10 * Mathf.Max(0, half - MaxHalf);
        public static int HalfFor(int tireMm) { int best = MinHalf, gap = 999; for (int h = MinHalf - 1; h <= MaxHalf + 6; h++) { int g = Mathf.Abs(TireFor(h) - tireMm); if (g < gap) { gap = g; best = h; } } return best; }

        /// <summary>The car's own size: the rim off its label, the width that carries its tire, the offset as assumed above.</summary>
        public static Set Stock(CarSpec s)
        {
            var d = Rims(s?.id); int f = HalfFor(TireMm(s, 0)), r = HalfFor(TireMm(s, 1)); return new Set(new Axle(d.f, f, StockOffset(f)), new Axle(d.r, r, StockOffset(r)));
        }
        /// <summary>The tire's width on this car, mm: its own on a rim of its own width.</summary>
        public static int Tire(CarSpec s, int axle, Axle a) => TireOn(TireMm(s, axle), a);
        public static int TireOn(int own, Axle a) => a.half == HalfFor(own) ? own : TireFor(a.half);
        /// <summary>The height of its sidewall on this car, mm: the tire is as tall as the car's own.</summary>
        public static float Sidewall(CarSpec s, int axle, Axle a) => (TallMm(s, axle) - a.dia * 25.4f) * 0.5f;
        /// <summary>As it stands on a tire: 255/40-17.</summary>
        public static string Label(CarSpec s, int axle, Axle a) { int w = Tire(s, axle, a); return w + "/" + Mathf.RoundToInt(Sidewall(s, axle, a) / w * 20f) * 5 + "-" + a.dia; }
        /// <summary>Whether this rim is sold for this car at all: what is made, room for a tire, room for the brakes.</summary>
        public static bool Made(CarSpec s, int axle, Axle a)
        {
            int own = Stock(s).Of(axle).dia; return a.dia >= MinDia && a.dia <= MaxDia && a.half >= MinHalf && a.half <= MaxHalf && a.offset >= MinOffset && a.offset <= MaxOffset && a.dia >= own - SmallerRim && Sidewall(s, axle, a) >= LeastSidewall;
        }
        /// <summary>What the page starts at: the car's own size, or the nearest that is made.</summary>
        public static Set Start(CarSpec s)
        {
            var o = Stock(s); for (int i = 0; i < 2; i++)
            {
                var a = o.Of(i); a.dia = Mathf.Clamp(a.dia, MinDia, MaxDia); while (a.dia > MinDia && Sidewall(s, i, a) < LeastSidewall) a.dia--;
                a.half = Mathf.Clamp(a.half, MinHalf, MaxHalf); a.offset = Mathf.Clamp(Mathf.RoundToInt(a.offset / (float)OffsetStep) * OffsetStep, MinOffset, MaxOffset); o = o.With(i, a);
            }
            return o;
        }

        // ---- on the road ---------------------------------------------------------------------------------------------------------------------------------
        /// <summary>At most this much grip more or less an axle, and at most this much between the two (coordinator for the owner, 12-31).</summary>
        public const float GripMost = 0.05f, GripApart = 0.03f, GripPerMm = 0.0007f;
        /// <summary>What a size does to one car, against the car on its own wheels.</summary>
        public struct Effect
        {
            /// <summary>Grip of each axle in the dry; what standing water takes off on top of what it takes off any tire.</summary>
            public float gripF, gripR, wetF, wetR;
            /// <summary>Track of each axle (m more), weight of the car (kg more), share of its pull that is left.</summary>
            public float trackF, trackR, kg, pull;
        }
        /// <summary>A rim of this size and its tire, kg. <paramref name="metal"/>: 0 the factory's casting, 1 an ordinary one from the shop, 2 a light one.</summary>
        static float RimKg(Axle a, int metal) => a.dia * a.Inches * (metal == 2 ? LightMetal : metal == 1 ? ShopMetal : FactoryMetal);
        static float TireKg(int mm, float wall) => 0.032f * mm + 0.018f * wall;
        /// <summary>The weight of a corner as the engine feels it beyond what the scales say: a rim has most of its metal near its edge, a tire nearly all of it at the tread.</summary>
        static float SpinKg(Axle a, int metal, int tire, float wall, float tall) { float e = 0.80f * a.dia * 25.4f / tall; return RimKg(a, metal) * e * e + TireKg(tire, wall) * 0.85f; }

        public static Effect On(CarSpec s, Set size, bool light)
        {
            var own = Stock(s); var e = new Effect { gripF = 1f, gripR = 1f, wetF = 1f, wetR = 1f, pull = 1f }; float spin = 0f;
            for (int i = 0; i < 2; i++)
            {
                Axle a = size.Of(i), o = own.Of(i); int t = Tire(s, i, a), was = TireMm(s, i); float wall = Sidewall(s, i, a), wallWas = Sidewall(s, i, o), tall = TallMm(s, i);
                float g = Mathf.Clamp(1f + GripPerMm * (t - was), 1f - GripMost, 1f + GripMost), w = Mathf.Clamp(1f - 2f * GripPerMm * Mathf.Max(0, t - was), 1f - 2f * GripMost, 1f), track = 2f * (o.offset - a.offset) * 0.001f;
                if (i == 0) { e.gripF = g; e.wetF = w; e.trackF = track; } else { e.gripR = g; e.wetR = w; e.trackR = track; }
                e.kg += 2f * Mathf.Max(-MostSaved, RimKg(a, light ? 2 : 1) + TireKg(t, wall) - RimKg(o, 0) - TireKg(was, wallWas)); spin += 2f * Mathf.Max(-MostSaved, SpinKg(a, light ? 2 : 1, t, wall, tall) - SpinKg(o, 0, was, wallWas, tall));
            }
            if (s != null) e.kg = Mathf.Max(e.kg, -TrackKg(s));
            // (never more than so far apart, and always by taking from the better axle: a size cannot make a car loose, nor faster that way)
            e.gripF = Mathf.Min(e.gripF, e.gripR + GripApart); e.gripR = Mathf.Min(e.gripR, e.gripF + GripApart);
            float m = Mathf.Max(400f, s != null ? s.kg : 1200f); e.pull = Mathf.Clamp(m / (m + spin), 0.9f, 1f); return e;
        }
        /// <summary>What the part TRACK WHEELS takes off this car, kg. A car built to race keeps its sheet's weight: nothing.</summary>
        public static int TrackKg(CarSpec s) => s == null || s.IsBuiltToTune ? 0 : Mathf.Max(0, s.kg - CarTune.WeightAtStage(s.kg, s.minKg, CarTune.WeightCode(1 << Upgrades.WeightJob(Upgrades.Mod.TrackWheels))));
        /// <summary>What a set weighs more than this car's own wheels, whole kg: on the scales and on the road. 0 for a set without a size (the part TRACK WHEELS says what those save).</summary>
        public static int KgOn(string key, CarSpec s) => s != null && Read(key, out var z) ? Mathf.RoundToInt(On(s, z, WheelKinds.Light(key)).kg) : 0;
        /// <summary>In words, as the shop says it before he pays, against what is on the car now (<paramref name="had"/>): MORE GRIP, A LITTLE HEAVIER.</summary>
        public static string Words(Effect e, Effect had)
        {
            float g = (e.gripF + e.gripR - had.gripF - had.gripR) * 0.5f, kg = e.kg - had.kg; string a = g > 0.025f ? "MORE GRIP" : g > 0.005f ? "A LITTLE MORE GRIP" : g < -0.025f ? "LESS GRIP" : g < -0.005f ? "A LITTLE LESS GRIP" : "SAME GRIP";
            string b = kg > 15f ? "HEAVIER" : kg > 1.5f ? "A LITTLE HEAVIER" : kg < -15f ? "LIGHTER" : kg < -1.5f ? "A LITTLE LIGHTER" : "SAME WEIGHT"; return a + ", " + b;
        }

        // ---- money -----------------------------------------------------------------------------------------------------------------------------------------
        /// <summary>A set of four in this size, from the price of the design in 15 x 7.</summary>
        public static int Price(int basePrice, Set z)
        {
            float more = 0f; for (int i = 0; i < 2; i++) more += 25f * (z.Of(i).dia - 15) + 15f * (z.Of(i).half - 14); return Mathf.Max(Mathf.RoundToInt(basePrice * 0.8f / 5f) * 5, Mathf.RoundToInt((basePrice + more) / 5f) * 5);
        }
        /// <summary>A size many cars take sells again; a wide one, a low offset or another size behind waits for its car.</summary>
        public static bool Common(Set z) => !z.Staggered && z.f.dia >= 14 && z.f.dia <= 17 && z.f.half <= 16 && z.f.offset >= 30 && z.r.offset >= 30;
        /// <summary>The share of its new price the shop gives for it.</summary>
        public static float UsedShare(Set z) => Common(z) ? 0.5f : 0.35f;
    }
}
