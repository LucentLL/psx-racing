using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// WHAT A SIZE DOES ON ONE CAR (WheelSize): it fits, it sticks out of the fender, it rubs, or it does not go on. Judged anew for every car the set is held
    /// against, both axles, from that car's own body: the room over the tire at every steer angle (ArchCeilings) and the outer edge of its fender.
    ///
    /// The exact arch table (ArchHubs) is made for the sizes the cars leave the factory on and knows no other. So another size is measured in the coarser field,
    /// and the field's own error, known at the factory size, is taken off again. The struts are not in any data: WheelSize.StrutRoom.
    /// </summary>
    public static class WheelFit
    {
        public enum Result { Fits, SticksOut, Rubs, NoClear }
        public struct Verdict
        {
            public Result result;
            /// <summary>How far the tire stands past the fender (mm; 0 or less: under it), and how much room is left to the strut (mm).</summary>
            public float outMm, strutMm;
            /// <summary>The steer angle up to which nothing touches in a hard corner. Less than the full lock: it rubs there; 0: it rubs over bumps too.</summary>
            public int lockDeg;
            /// <summary>The axle the result is about (0 front).</summary>
            public int axle;
            public string why;
            /// <summary>He may have it put on (a set that rubs too, he has been told).</summary>
            public bool Goes => result != Result.NoClear;
        }
        const float Touch = 0.003f;
        /// <summary>A tire that rubs is worn out this much sooner; any other car: 1.</summary>
        public static float Wear(OwnedCar car) => car != null && WheelSize.Has(car.wheelKey) && Of(CarCatalog.Get(car), car.wheelKey).result == Result.Rubs ? 1.35f : 1f;

        static readonly Dictionary<string, (Verdict f, Verdict r)> known = new Dictionary<string, (Verdict f, Verdict r)>();
        public static void Forget() => known.Clear();

        /// <summary>A set on a car by its key. One without a size fits every car as it is.</summary>
        public static Verdict Of(CarSpec spec, string key) => WheelSize.Read(key, out var z) ? Of(spec, z) : new Verdict { lockDeg = WheelSize.FullLock, strutMm = WheelSize.StrutRoom };
        /// <summary>The worse of its two axles.</summary>
        public static Verdict Of(CarSpec spec, WheelSize.Set z) { var b = Both(spec, z); return b.r.result > b.f.result || b.r.result == b.f.result && b.r.outMm > b.f.outMm ? b.r : b.f; }
        /// <summary>One axle alone, for the drawing of it.</summary>
        public static Verdict At(CarSpec spec, WheelSize.Set z, int axle) { var b = Both(spec, z); return axle == 0 ? b.f : b.r; }
        static (Verdict f, Verdict r) Both(CarSpec spec, WheelSize.Set z)
        {
            if (spec == null) return default; string k = spec.id + "|" + CarModelLibrary.KeyFor(spec) + "|" + z; if (known.TryGetValue(k, out var v)) return v;
            var def = CarModelLibrary.Load(CarModelLibrary.KeyFor(spec)); var own = CarModelLibrary.Fit(def, spec); var f = Sized(own, CarModelLibrary.SpecGeometry.Of(spec), z); v = (Axle(spec, def, own, f, z, 0), Axle(spec, def, own, f, z, 1)); if (known.Count > 400) known.Clear(); known[k] = v; return v;
        }

        /// <summary>The car's fit with this set on it: the wheels further out or in and the tires wider or narrower, the body as it was (its arches are not drawn
        /// out for them, and they stand upright as its own do).</summary>
        public static CarModelLibrary.ShellFit Sized(CarModelLibrary.ShellFit f, CarModelLibrary.SpecGeometry g, WheelSize.Set z)
        {
            if (f.sized) f = f.Factory(); f.sized = true; f.ownTrackF = f.trackF; f.ownTrackR = f.trackR; f.ownWideF = f.wheelScaleF.x; f.ownWideR = f.wheelScaleR.x;
            for (int i = 0; i < 2; i++)
            {
                int mine = i == 0 || g.tyreRWidthMm <= 0 ? g.tyreFWidthMm : g.tyreRWidthMm; if (mine <= 0) mine = 205;
                float move = (WheelSize.StockOffset(WheelSize.HalfFor(mine)) - z.Of(i).offset) * 0.001f, was = mine, t = WheelSize.TireOn(mine, z.Of(i)), more = (t - was) * 0.0005f;
                if (i == 0) { f.trackF += 2f * move; f.wheelScaleF.x *= t / was; f.pokeF += move + more; } else { f.trackR += 2f * move; f.wheelScaleR.x *= t / was; f.pokeR += move + more; }
            }
            return f;
        }

        static Verdict Axle(CarSpec spec, CarModelDef def, CarModelLibrary.ShellFit own, CarModelLibrary.ShellFit f, WheelSize.Set z, int axle)
        {
            WheelSize.Axle a = z.Of(axle), o = WheelSize.Stock(spec).Of(axle); float t = WheelSize.Tire(spec, axle, a), was = WheelSize.Tire(spec, axle, o), move = o.offset - a.offset;
            var v = new Verdict { axle = axle, strutMm = WheelSize.StrutRoom - ((t - was) * 0.5f - move), lockDeg = WheelSize.FullLock };
            // the fender: what the body's outermost edge over the hub leaves free; a car whose own tire already stands out is not worse for that
            float half = f.Track(axle * 2) * 0.5f + t * 0.0005f, ownHalf = own.Track(axle * 2) * 0.5f + was * 0.0005f; v.outMm = (half - Mathf.Max(Lip(def, own, axle), ownHalf)) * 1000f;
            string where = axle == 0 ? "IN FRONT" : "BEHIND";
            if (a.dia < o.dia - WheelSize.SmallerRim) { v.result = Result.NoClear; v.why = "DOES NOT CLEAR THE BRAKES " + where; return v; }
            if (a.dia > o.dia && WheelSize.Sidewall(spec, axle, a) < WheelSize.LeastSidewall) { v.result = Result.NoClear; v.why = "NO TIRE IS MADE THIS LOW FOR IT " + where; return v; }
            if (v.strutMm < 0f) { v.result = Result.NoClear; v.why = "DOES NOT CLEAR THE STRUT " + where; return v; }
            v.lockDeg = Lock(spec, def, own, f, axle);
            if (v.lockDeg < WheelSize.FullLock) { v.result = Result.Rubs; v.why = v.lockDeg <= 0 || axle == 1 ? "RUBS OVER BUMPS " + where : "RUBS AT FULL LOCK"; return v; }
            if (v.outMm > 3f) { v.result = Result.SticksOut; v.why = "STICKS OUT " + (v.outMm / 25.4f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " IN " + where; return v; }
            v.result = Result.Fits; v.why = "FITS"; return v;
        }

        /// <summary>The outer edge of the fender over the hub, from the car's middle (m). 0: this body was never measured.</summary>
        static float Lip(CarModelDef def, CarModelLibrary.ShellFit f, int axle)
        {
            var s = def != null ? ArchCeilings.Get(def.key) : null; if (s == null || s.cells[axle] == null) return 0f; int mid = ArchCeilings.Rows / 2, near = Mathf.RoundToInt(0.10f / ArchCeilings.RowStep);
            for (int lane = ArchCeilings.Lanes - 1; lane >= 0; lane--)
                for (int row = mid - near; row <= mid + near; row++) if (s.cells[axle][lane * ArchCeilings.Rows + row] != ArchCeilings.Open) return (s.hubX[axle] - ArchCeilings.HalfX + (lane + 0.5f) * ArchCeilings.LaneStep) * f.sx;
            return 0f;
        }

        /// <summary>How far he can steer before this tire touches with the wheel up by WheelSize.Bump. What the car's own tire would touch as well does not count.</summary>
        static int Lock(CarSpec spec, CarModelDef def, CarModelLibrary.ShellFit own, CarModelLibrary.ShellFit f, int axle)
        {
            float rake = CarController.RideRakeOf(spec) * 0.5f, rest = f.Radius(axle * 2) + (axle == 0 ? rake : -rake) + WheelSize.Bump; int good = 0;
            for (int deg = 0; deg <= WheelSize.FullLock; deg += 2)
            {
                for (int side = -1; side <= 1; side += 2)
                    for (int i = axle * 2; i < axle * 2 + 2; i++)
                    {
                        float now = HubMax(def, own, f, i, side * deg), stock = ArchCeilings.HubMax(def, own, i, side * deg); if (now < rest && now < stock - Touch) return deg == 0 ? 0 : good;
                    }
                if (axle == 1) return WheelSize.FullLock;   // (the rear wheels do not steer)
                good = deg;
            }
            return WheelSize.FullLock;
        }

        /// <summary>How high wheel <paramref name="i"/>'s hub may come (m) with a set of another size: the field's answer with the field's error at the car's own size taken off.</summary>
        public static float HubMax(CarModelDef def, CarModelLibrary.ShellFit own, CarModelLibrary.ShellFit f, int i, float deg)
        {
            float field = ArchCeilings.FieldHubMax(def, f, i, deg); if (float.IsInfinity(field)) return field; field += f.Flare(i);
            float exact = ArchCeilings.HubMax(def, own, i, deg), coarse = ArchCeilings.FieldHubMax(def, own, i, deg); if (!float.IsInfinity(exact) && !float.IsInfinity(coarse)) field += exact - (coarse + own.Flare(i)); return field;
        }
    }
}
