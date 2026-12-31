using System;
using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>A visit to the dyno: booked by phone, then under way. Saved, so a career put down between two pulls goes on there.</summary>
    [Serializable]
    public class DynoVisit
    {
        /// <summary>0 nothing, 1 booked, 2 the car is on the rollers.</summary>
        public int state;
        public string carId = "";
        /// <summary>Whose floor it is: <see cref="DynoShop.AtShop"/>. (His own garage is a question he has not answered yet; it would go here.)</summary>
        public string where = DynoShop.AtShop;
        /// <summary>The block it is booked for, and the price they said on the phone.</summary>
        public int day, slot, price;
        /// <summary>life152: paid when the car was strapped down, the sheet and the file with it; a session of an older save has not.</summary>
        public bool paid;
        /// <summary>How hot the engine stood after the last pull, C. 0: as the drive over left it.</summary>
        public float heatC;
        public List<DynoRun> pulls = new List<DynoRun>();
    }

    /// <summary>
    /// THE DYNO SHOP (step C, 2026-12-26): a call, a booking, the car on the rollers, up to three pulls, cash at the counter, a
    /// sheet of paper and the file on the computer. The page is LifeHomeScreen.DynoShop.cs, the call PhoneTalk.Dyno.cs, the
    /// numbers are <see cref="Dyno"/>'s. Like the video store it is a page and takes one block; there is no drive to it.
    ///
    /// HEAT is the drive's own model (EngineTemp) stood still: the shop's fan is not counted, or it would hide a dead one on the
    /// car. A sound car never notices. The engine cannot be lost here: the operator lifts first (<see cref="LiftAtC"/>).
    /// </summary>
    public static class DynoShop
    {
        public const string AtShop = "shop";
        // ---------------- the numbers, all of them ----------------
        /// <summary>For the session, in cash, before the first pull: whatever number of pulls, the printed sheet and the file with it. (A mechanic's inspection starts at $120.)</summary>
        public const int Price = 75;
        public const int Pulls = 3;
        /// <summary>He does not strap down a car with less than this in the tank, or in the cooling system (percent).</summary>
        public const float FuelPct = 5f, CoolantPct = 25f;
        /// <summary>Seconds of idling: rolled on and strapped down, and between two pulls.</summary>
        public const float StrapSeconds = 90f, RestSeconds = 60f;
        /// <summary>The operator's own limit: he shuts it down here in a pull, and does not start another above the second one. (The engine
        /// can go from <see cref="EngineTemp.SeizeFromC"/>, 130.)</summary>
        public const float LiftAtC = 126f, NoMoreAtC = 118f;
        /// <summary>Two pulls closer together than this, in tenths of a horsepower or pound-foot, are the same pull.</summary>
        public const int Same10 = 5;
        /// <summary>How many times the phone offers.</summary>
        public const int Offers = 3;

        public static DynoVisit Of(LifeState s) => s.dynoVisit ?? (s.dynoVisit = new DynoVisit());
        public static bool Booked(LifeState s) => Dyno.Up && s != null && Of(s).state == 1;
        public static bool There(LifeState s) => Dyno.Up && s != null && Of(s).state == 2;
        public static OwnedCar CarOf(LifeState s) => s.FindCar(Of(s).carId);
        public static bool DueNow(LifeState s) => Booked(s) && Of(s).day == s.day && Of(s).slot == s.slotIndex;
        static int Ord(DynoVisit v) => Duty.Ord(v.day, v.slot);

        /// <summary>He is somewhere else with a car or by cab: he goes home first.</summary>
        public static bool Out(LifeState s) => Town.TownReturn.Pending || HomeCalls.ByTaxi(s) || CarWhere.HerePlace(s) != null;

        /// <summary>Why this car does not go on the rollers now, in a few capitals; null = it does.</summary>
        public static string No(LifeState s, OwnedCar car)
        {
            if (car == null || CarCatalog.Get(car) == null) return "NO CAR";
            if (!CarWhere.Available(s, car)) return "AT " + CarWhere.ShopName(CarWhere.PlaceOf(s, car));
            if (car.engineBlown) return "ENGINE IS GONE";
            if (car.noWheels) return "NO WHEELS ON IT";
            if (LifeRules.DriveRefusal(s, car) != null) return "CANNOT BE DRIVEN";
            if (car.fuel <= FuelPct) return "TANK IS DRY";
            if (car.coolant < CoolantPct) return "NO COOLANT IN IT";
            return null;
        }

        /// <summary>A race of his is written into this block.</summary>
        public static bool RaceIn(LifeState s, int day, int slot) => LifeRules.BookingAt(s, day, slot) != null || Events.On && Events.RaceAt(s, day, slot).Valid;

        /// <summary>The next blocks they are open and he has no race in, from this one when <paramref name="now"/> (one that has begun can still be used).</summary>
        public static List<int> Times(LifeState s, bool now)
        {
            var l = new List<int>();
            var p = Places.ById(Dyno.PlaceId);
            for (int o = Duty.NowOrd(s) + (now ? 0 : 1); l.Count < Offers && o < Duty.NowOrd(s) + 4 * LifeRules.SlotCount; o++)
                if (ShopTalk.Answers(p, o % LifeRules.SlotCount) && !RaceIn(s, o / LifeRules.SlotCount, o % LifeRules.SlotCount)) l.Add(o);
            return l;
        }

        public static void Book(LifeState s, OwnedCar car, int ord)
        {
            s.dynoVisit = new DynoVisit { state = 1, carId = car.id, day = ord / LifeRules.SlotCount, slot = ord % LifeRules.SlotCount, price = Price };
        }

        public static void Forget(LifeState s) => s.dynoVisit = new DynoVisit();

        /// <summary>An appointment that went by, or a car that is gone: off the book. True = something was.</summary>
        public static bool Tidy(LifeState s)
        {
            if (!Dyno.Up || s == null) return false;
            var v = Of(s);
            if (v.state == 0) return false;
            bool gone = CarOf(s) == null, late = v.state == 1 && Ord(v) < Duty.NowOrd(s);
            if (!gone && !late) return false;
            if (late) s.calendarLog.Add(LifeRules.LogDate(v.day) + ": never showed up at the dyno with the " + PhoneTalk.CarTold(s.cars, CarOf(s)));
            Forget(s);
            return true;
        }

        /// <summary>There: the car he booked is the one he drove.</summary>
        public static void Arrive(LifeState s)
        {
            var v = Of(s);
            v.state = 2;
            v.heatC = 0f;
            v.pulls.Clear();
            s.activeCar = v.carId;
            Charge(s);
        }

        /// <summary>
        /// THE SESSION IS PAID ONCE (life152; owner, 12-31, slide 8: "The printout should be complementary after paying for the dyno
        /// session"): when the car is strapped down. Nothing at the end costs anything. (He was asked for the cash before he set out;
        /// should some be missing now, they take what there is.)
        /// </summary>
        public static void Charge(LifeState s)
        {
            var v = Of(s);
            if (v.state != 2 || v.paid) return;
            v.price = Mathf.Clamp(s.money, 0, v.price);
            s.money -= v.price;
            v.paid = true;
        }

        /// <summary>This visit's last pull, or the car's last one in the folder.</summary>
        public static DynoRun Before(LifeState s)
        {
            var v = Of(s);
            return v.pulls.Count > 0 ? v.pulls[v.pulls.Count - 1] : Dyno.Last(s, v.carId);
        }

        public static bool Alike(DynoRun a, DynoRun b) => a != null && b != null && Mathf.Abs(a.hp10 - b.hp10) < Same10 && Mathf.Abs(a.tq10 - b.tq10) < Same10;

        /// <summary>The pulls worth a file: the first, and every one that came out different from those before it.</summary>
        public static List<DynoRun> Files(DynoVisit v)
        {
            var l = new List<DynoRun>();
            foreach (var r in v.pulls) if (!l.Exists(x => Alike(x, r))) l.Add(r);
            return l;
        }

        /// <summary>What the paper shows: the car's last visit if it had one, today's best pull, and today's last if it came out different.</summary>
        public static List<DynoRun> OnSheet(LifeState s)
        {
            var v = Of(s);
            var l = new List<DynoRun>();
            var was = Dyno.Last(s, v.carId);
            if (was != null) l.Add(was);
            if (v.pulls.Count == 0) return l;
            DynoRun best = v.pulls[0], end = v.pulls[v.pulls.Count - 1];
            foreach (var r in v.pulls) if (r.hp10 > best.hp10) best = r;
            if (Alike(best, end)) { l.Add(v.pulls.Find(r => Alike(r, best))); return l; }
            bool first = v.pulls.IndexOf(best) < v.pulls.IndexOf(end);
            l.Add(first ? best : end);
            l.Add(first ? end : best);
            return l;
        }

        /// <summary>Done: the files go to the computer, the sheet to the printed pages, the block is gone. All of it was in the price.</summary>
        public static Printout Done(LifeState s)
        {
            var v = Of(s);
            if (v.state != 2 || v.pulls.Count == 0) return null;
            Charge(s);
            var paper = Dyno.Sheet(s, OnSheet(s));
            LifeHomeScreen.KeepPrint(s, paper);
            foreach (var r in Files(v)) Dyno.Keep(s, r);
            var last = v.pulls[v.pulls.Count - 1];
            s.calendarLog.Add(LifeRules.LogDate(s.day) + ": " + last.car + " on the dyno, " + last.Hp + " hp and " + last.Lbft + " lb-ft at the wheels, " + MenuKit.Money(v.price));
            Forget(s);
            LifeRules.SpendActivitySlot(s);
            return paper;
        }

        /// <summary>Rolled off again without a pull: he has his money back, the block is gone all the same.</summary>
        public static void Leave(LifeState s)
        {
            var v = Of(s);
            if (v.state == 2 && v.paid && v.pulls.Count == 0) s.money += v.price;
            Forget(s);
            LifeRules.SpendActivitySlot(s);
        }

        /// <summary>What he says about a pull next to the one before it on the same visit. He says what the two papers show.</summary>
        public static string Versus(DynoRun before, DynoRun now)
        {
            if (before == null || now == null) return now != null ? now.said : "";
            if (Alike(before, now)) return "Same as the last one, line on line.";
            int d = now.Hp - before.Hp;
            if (d == 0) return "Close to the last one. Not the same.";
            return Mathf.Abs(d) + (d > 0 ? " more than the last one." : " less than the last one.") + (now.heated ? " Look at the needle." : "");
        }
    }
}
