using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE DYNO's pages for the desk's picture tool (<see cref="DeskShots"/>, dyno-1226): the folder with one run, two, and
    /// more than fit; a disc in the drive; the CDs; the sheet in its window and as the house's full page.
    ///   PSX_DYNO=1 PSX_DESKSET=1 PSX_DESKSHOTS_ONLY=dyno_
    /// </summary>
    internal static class DynoShots
    {
        static CarSpec Named(Predicate<CarSpec> p) { foreach (var c in CarCatalog.All) if (p(c)) return c; return CarCatalog.All[0]; }

        /// <summary>A month of one car: worn plugs, new plugs, a stage of power. As the shop will write them (Dyno.Measure).</summary>
        static OwnedCar Month(LifeState s, string begins = "Nissan 240SX")
        {
            s.dynoRuns.Clear(); s.dynoDiscs.Clear(); s.dynoSheets = 0;
            var spec = Named(c => c.name.StartsWith(begins));
            var car = new OwnedCar { id = "dyno_a", specId = spec.id, displayName = spec.name, odoMiles = 98214f };
            s.cars.Add(car);
            s.day = LifeRules.NewGameDay + 82;
            s.slotIndex = 1;
            car.faults.Add(new CarFault { id = "spark_plugs" });
            Dyno.Keep(s, Dyno.Measure(s, car));
            car.faults.Clear();
            s.day += 2; car.odoMiles += 36f;
            Dyno.Keep(s, Dyno.Measure(s, car));
            Upgrades.SetStage(car, Upgrades.Kind.Power, 1);
            s.day += 5; car.odoMiles += 151f;
            Dyno.Keep(s, Dyno.Measure(s, car));
            return car;
        }

        /// <summary>A turbo kit going in on a second car, twenty runs of it, the longest names there are.</summary>
        internal static void Many(LifeState s)
        {
            Month(s);
            CarSpec spec = null;
            foreach (var c in CarCatalog.All) if (c.CanFitTurboKit && (spec == null || LifeHomeScreen.ShortCar(c.name).Length > LifeHomeScreen.ShortCar(spec.name).Length)) spec = c;
            var car = new OwnedCar { id = "dyno_b", specId = spec.id, displayName = spec.name, odoMiles = 141880f };
            s.cars.Add(car);
            Dyno.Keep(s, Dyno.Measure(s, car));
            car.turbo = true;
            for (int i = 0; i < 20; i++)
            {
                Upgrades.SetStage(car, Upgrades.Kind.Power, Mathf.Min(4, i / 4));
                s.day++; car.odoMiles += 90f;
                Dyno.Keep(s, Dyno.Measure(s, car));
            }
        }

        static List<DynoRun> Runs(LifeState s, params int[] at) { var l = new List<DynoRun>(); foreach (int i in at) l.Add(s.dynoRuns[i]); return l; }

        internal static IEnumerable<(string label, Action<LifeHomeScreen> set, bool night, Action<LifeState> before, bool house)> Pages()
        {
            const BindingFlags Inst = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
            void Set(object o, string n, object v) => o.GetType().GetField(n, Inst).SetValue(o, v);
            Action<LifeHomeScreen> Folder(string car, params int[] pick) => s =>
            {
                Set(s, "pcView", "win"); Set(s, "pcWinKey", "dyno"); Set(s, "dynoCar", car);
                var l = (List<string>)typeof(LifeHomeScreen).GetField("dynoPick", Inst).GetValue(s);
                l.Clear();
                foreach (int i in pick) l.Add(LifeSimManager.State.dynoRuns[i].id);
            };
            Action<LifeHomeScreen> Cds = s => { Set(s, "pcView", "win"); Set(s, "pcWinKey", "cds"); };
            Action<LifeHomeScreen> InWindow = s =>
            {
                var list = (List<Printout>)typeof(LifeHomeScreen).GetField("pcSheets", Inst).GetValue(s);
                list.Clear();
                list.Add(LifeSimManager.State.prints[LifeSimManager.State.prints.Count - 1]);
                Set(s, "pcView", "win"); Set(s, "pcWinKey", "sheet:0");
            };
            Action<LifeHomeScreen> FullPage = s => { Set(s, "tab", "print"); Set(s, "printOpen", LifeSimManager.State.prints.Count - 1); };
            Action<LifeState> Printed(Action<LifeState> how, params int[] at) => s => { how(s); s.prints.Add(Dyno.Sheet(s, Runs(s, at))); };

            yield return ("dyno_two", Folder("dyno_a", 0, 2), false, s => Month(s), false);
            yield return ("dyno_two_dark", Folder("dyno_a", 0, 1), true, s => Month(s), false);
            yield return ("dyno_one", Folder("dyno_a", 2), false, s => Month(s), false);
            yield return ("dyno_many", Folder("dyno_b", 3, 23), false, s => { Many(s); Dyno.Burn(s, Runs(s, 0, 2), out _); Dyno.Burn(s, Runs(s, 3, 23), out _); }, false);
            yield return ("dyno_two_cds", Folder("dyno_a", 0, 2), false, s => { Month(s); Dyno.Burn(s, Runs(s, 0, 2), out _); }, false);
            yield return ("dyno_none_cds", Folder(""), false, s => { Month(s); Dyno.Burn(s, Runs(s, 0, 2), out _); s.dynoRuns.Clear(); }, false);
            yield return ("dyno_desk", s => Set(s, "pcView", "desktop"), false, s => Month(s), false);
            yield return ("dyno_none", Folder(""), false, null, false);
            yield return ("dyno_disc", s =>
            {
                Set(s, "pcView", "win"); Set(s, "pcWinKey", "dyno"); Set(s, "dynoDisc", LifeSimManager.State.dynoDiscs[0].id);
            }, false, s => { Month(s); Dyno.Burn(s, Runs(s, 0, 2), out _); s.dynoRuns.Clear(); }, false);
            Action<LifeState> Discs = s =>
            {
                Month(s);
                Dyno.Burn(s, Runs(s, 0, 2), out _); s.day++;
                Dyno.Burn(s, Runs(s, 1), out _);
            };
            yield return ("dyno_cds", Cds, false, s => { Discs(s); for (int i = 0; i < 2; i++) s.discs.Add(new FootageDisc { id = "d" + i, title = "Gillespie Gap, 2nd of 4", price = 48 + 31 * i, day = s.day - i }); }, false);
            yield return ("dyno_cds_only", Cds, false, s => { s.discs.Clear(); Discs(s); }, false);
            yield return ("dyno_sheet", InWindow, false, Printed(s => Month(s), 0, 2), false);
            yield return ("dyno_sheet_three", InWindow, false, Printed(s => Month(s), 0, 1, 2), false);
            // the house's own pages: the list, the sheet as large as it gets
            yield return ("dyno_prints", s => Set(s, "tab", "prints"), false, Printed(s => Month(s), 0, 2), true);
            yield return ("dyno_page", FullPage, false, Printed(s => Month(s), 0, 2), true);
            yield return ("dyno_page_one", FullPage, false, Printed(s => Month(s), 2), true);
            yield return ("dyno_page_three", FullPage, false, Printed(Many, 3, 9, 23), true);

            // ---- step C: the shop (PSX_DESKSHOTS_ONLY=dynoshop_) ----
            object Call(LifeHomeScreen s, string n, params object[] a) => typeof(LifeHomeScreen).GetMethod(n, Inst).Invoke(s, a);
            Action<LifeHomeScreen> Tab(string t) => s => Set(s, "tab", t);
            var none = Tab("dyno");
            // the car on the rollers, the pull so many seconds in (0: not started)
            Action<LifeHomeScreen> At(float t) => s =>
            {
                Set(s, "tab", "dyno");
                var car = DynoShop.CarOf(LifeSimManager.State);
                var spec = CarCatalog.Get(car.specId);
                Call(s, "DynoEngineOn", DynoShop.Of(LifeSimManager.State), car, spec);
                if (t <= 0f) return;
                var three = (DynoCar)typeof(LifeHomeScreen).GetField("dynoCar3", Inst).GetValue(s);
                var e = Dyno.EngineOf(car, spec);
                var roll = new Dyno.Roll(e, CarController.DefaultDrivetrainEfficiency, FaultCatalog.Aggregate_(car).accelMult, three.Heat);
                while (!roll.Done && roll.Due <= t) roll.Next();
                Set(s, "dynoRoll", roll); Set(s, "dynoRpm", roll.Last.rpm); Set(s, "dynoAuto", true); Set(s, "dynoSaid", "Keep your foot in it.");
                Set(s, "dynoPhase", roll.Done ? 0 : 2);
                if (!roll.Done) return;
                var v = DynoShop.Of(LifeSimManager.State);
                var was = v.pulls.Count > 0 ? v.pulls[v.pulls.Count - 1] : null;
                var run = Dyno.Paper(LifeSimManager.State, car, spec, roll.made, DynoShop.Before(LifeSimManager.State));
                v.pulls.Add(run);
                Set(s, "dynoLast", run); Set(s, "dynoAuto", false); Set(s, "dynoSaid", DynoShop.Versus(was, run));
            };
            Action<LifeState> On(string begins, bool there, int pulls, bool hot = false) => s =>
            {
                s.money = 1240;
                Month(s, "Toyota SUPRA RZ");
                var car = s.FindCar("dyno_a");
                if (begins != null)
                {
                    var spec = Named(c => c.name.StartsWith(begins));
                    car = new OwnedCar { id = "dyno_c", specId = spec.id, displayName = spec.name, odoMiles = 61240f };
                    s.cars.Add(car);
                }
                if (hot) { car.fan = 0f; car.radiator = 20f; }
                DynoShop.Book(s, car, Duty.NowOrd(s) + (there ? 0 : 3));
                if (there) DynoShop.Arrive(s);
                for (int i = 0; i < pulls; i++) DynoShop.Of(s).pulls.Add(Dyno.Measure(s, car));
            };
            yield return ("dynoshop_nothing", none, false, s => { Month(s); s.activeCar = "dyno_a"; }, true);
            yield return ("dynoshop_booked", none, false, On(null, false, 0), true);
            yield return ("dynoshop_due", none, false, s => { On(null, false, 0)(s); DynoShop.Of(s).day = s.day; DynoShop.Of(s).slot = s.slotIndex; }, true);
            yield return ("dynoshop_calendar", Tab("main"), false, s => { On(null, false, 0)(s); DynoShop.Of(s).day = s.day; DynoShop.Of(s).slot = s.slotIndex; }, true);
            yield return ("dynoshop_ready", At(0f), false, On(null, true, 0), true);
            yield return ("dynoshop_pull", At(5.6f), false, On(null, true, 0), true);
            yield return ("dynoshop_pull_front", At(7.4f), false, On("Honda PRELUDE", true, 0), true);
            yield return ("dynoshop_pull_all", At(4.2f), false, On("Mitsubishi Lancer Evolution", true, 1), true);
            yield return ("dynoshop_made", At(99f), false, On(null, true, 0), true);
            yield return ("dynoshop_last", At(99f), false, On("Mazda", true, 2), true);
            yield return ("dynoshop_hot", At(0f), false, On(null, true, 1, true), true);
            yield return ("dynoshop_drive", Tab("drive"), false, s => { On(null, false, 0)(s); DynoShop.Of(s).day = s.day; DynoShop.Of(s).slot = s.slotIndex; }, true);
            yield return ("dynoshop_later", s => { Set(s, "tab", "main"); Set(s, "calSelDay", LifeSimManager.State.day); Set(s, "calSelSlot", DynoShop.Of(LifeSimManager.State).slot); }, false, On(null, false, 0), true);
            yield return ("dynoshop_web", s => { var w = typeof(DeskShots).GetMethod("Window", BindingFlags.NonPublic | BindingFlags.Static); w.Invoke(null, new object[] { s, "site:" + Dyno.PlaceId, "site", Dyno.PlaceId, 1, true, -1 }); }, false, null, false);
            yield return ("dynoshop_folder", Folder(""), false, null, false);
            yield return ("dynoshop_folder_booked", Folder(""), false, s => { On(null, false, 0)(s); s.dynoRuns.Clear(); }, false);
        }
    }
}
