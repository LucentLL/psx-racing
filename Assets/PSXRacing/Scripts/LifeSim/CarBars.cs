using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// MENUS-1222: what a car's condition bars may say. A part of the car with a KNOWN fault reads FAULT, never MINT or
    /// GOOD beside the list that names it. A fault nobody has found changes nothing: the bar stays as wear alone makes it
    /// (the owner, 12-22: the player shouldn't know). Every page's bars and words ask here.
    /// </summary>
    public static class CarBars
    {
        public enum Part { Engine, Cooling, Tires, Body, Paint }

        /// <summary>The bar a fault belongs to, or null: a slipping gearbox or a bent strut has none.</summary>
        static Part? BarOf(string id)
        {
            if (id == "tire_wear") return Part.Tires;
            if (id == "paint_bubble") return Part.Paint;
            if (id == "frame_bent" || id == "subframe_failed") return Part.Body;
            switch (FaultClass.Of(id))
            {
                case FaultClassKind.EngineInternal:
                case FaultClassKind.LongBlock:
                case FaultClassKind.Charging:
                case FaultClassKind.Sensors: return Part.Engine;
                case FaultClassKind.Cooling: return Part.Cooling;
                case FaultClassKind.Body: return Part.Body;
                case FaultClassKind.PaintFinish: return Part.Paint;
                default: return null;
            }
        }

        /// <summary>Somebody has found a fault in this part of the car (<see cref="FaultView.Known"/>, the one gate).</summary>
        public static bool Fault(OwnedCar car, Part part) =>
            car != null && car.faults != null && car.faults.Exists(f => FaultView.Known(f) && BarOf(f.id) == part);

        /// <summary>
        /// The cooling as the player can know it. A cooling fault takes the radiator and the hoses down the moment it is
        /// there (<see cref="CoolingModel.Seed"/>), found or not, so while it is not found the bar goes by the fan, which
        /// the fault leaves alone and which starts ten points over the other two. Not for his own repair that did not
        /// hold: that one had its condition put right when he called it done, and reads as one that held.
        /// </summary>
        public static float Cooling(OwnedCar car)
        {
            float real = CoolingModel.Health(car);
            bool unfound = car != null && car.faults != null &&
                           car.faults.Exists(f => f != null && !FaultView.Known(f) && !f.botched && FaultClass.Of(f.id) == FaultClassKind.Cooling);
            return unfound ? Mathf.Max(real, car.fan - 10f) : real;
        }

        /// <summary>The word beside a bar.</summary>
        public static string Word(OwnedCar car, Part part, float value) => Fault(car, part) ? "FAULT" : LifeRules.ConditionLabel(value);

        /// <summary>The coolant is a level in a tank, not a condition.</summary>
        public static string LevelWord(float pct) =>
            pct >= 90f ? "FULL" : pct >= 60f ? "OK" : pct >= 30f ? "LOW" : pct >= 5f ? "VERY LOW" : "EMPTY";
    }
}
