using System;
using System.IO;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    public static partial class LifePc148
    {
        /// <summary>The pages of the owner's list of 12-30: the bench with a set of wheels taken off and put away, the invitation's letter,
        /// the start page and the list, the engine's ways and their stages. PSX_LIFE148_ONLY: part of a label, comma between.</summary>
        public static void ShotsOwner1230()
        {
            LifeSimManager.UseScratchSave("Life148");
            string dir = Path.Combine(Out, "owner1230"); Directory.CreateDirectory(dir);
            var sizes = new[] { ("owner", 2572, 1447), ("phone", 2340, 1080), ("4x3", 1280, 960) };
            string only = Environment.GetEnvironmentVariable("PSX_LIFE148_ONLY") ?? "";
            int cut = 0;
            bool bootsWas = DeskSet.Boots, onlineWas = LifeHomeScreen.PcOnline;
            void Page(string label, string tab, Func<LifeState, OwnedCar, (string, object)[]> set, string carId = "honda_civic_sir_ii__eg___91")
            {
                if (only != "" && !Array.Exists(only.Split(','), label.Contains)) return;
                LifeSimManager.StartNewGame("ROBIN", 25, LifeRules.DefaultJobIndex);
                var s = LifeSimManager.State;
                s.garageSlots = 6; s.cars.Clear();
                var spec = CarCatalog.Get(carId);
                var car = CarMarket.MakeOwnedCar(s, spec, 82, 88000f, spec.price);
                s.activeCar = car.id; s.mechSkill = 40f; s.money = 24800;
                var more = set?.Invoke(s, car) ?? new (string, object)[0];
                LifeSimManager.Save();
                Duty.lastNotice = null;
                var f = new System.Collections.Generic.List<(string, object)>(more) { ("garageCarId", car.id) };
                int was = LifeHomePreview.clipCount;
                LifeHomePreview.Shoot(dir, label, tab, garageCar: car.id, sizes: sizes, fields: f.ToArray());
                cut += LifeHomePreview.clipCount - was;
            }
            (string, object)[] Bench(LifeState s, OwnedCar car, bool off, bool stored)
            {
                foreach (var id in new[] { Toolbox.Lift, Toolbox.Impact, Toolbox.Scope, Toolbox.Lamp }) if (!s.tools.Contains(id)) s.tools.Add(id);
                Toolbox.SetRaise(s, car, Toolbox.Raise.Lift);
                if (stored) WheelSets.Store(s, car, CarCatalog.Get(car.specId));
                return new (string, object)[] { ("inspectCarId", car.id), ("benchCarId", car.id), ("inspectComp", Inspection.Comp.Wheels), ("inspectWheelsOff", off) };
            }
            void Invited(LifeState s) { s.streetRep = Blacklist.InviteRep + 1f; Blacklist.CheckInvite(s); }
            const string R34 = "nissan_skyline_gt_r__r34___99";
            try
            {
                DeskSet.Boots = false; LifeHomeScreen.PcOnline = true;   // (the pages, not the dial-up)
                Page("1_bench_wheels_off", "inspect", (s, c) => Bench(s, c, true, false));
                Page("1_bench_stored", "inspect", (s, c) => Bench(s, c, false, true));
                Page("2_letter", "mail", (s, c) => { Invited(s); return new (string, object)[] { ("mailOpen", s.mail[s.mail.Count - 1]) }; });
                Page("2_start_page", "computer", (s, c) => { Invited(s); return new (string, object)[] { ("pcView", "web") }; });
                Page("2_list", "computer", (s, c) => { Invited(s); return new (string, object)[] { ("pcView", "ranks") }; });
                Page("3_shop", "tune", null);
                Page("3_engine_stock", "enginepaths", null);
                Page("3_engine_na_build", "enginepaths", (s, c) => { Upgrades.SetStage(c, Upgrades.Kind.Power, 2); return null; });
                Page("3_engine_blower", "enginepaths", (s, c) => { Upgrades.SetStage(c, Upgrades.Kind.Power, 4); c.supercharged = true; return null; });
                Page("3_engine_turbo_booked", "enginepaths", (s, c) => { s.mechSkill = 90f; Upgrades.Order(s, c, CarCatalog.Get(c.specId), Upgrades.Kind.Power, false, true); return null; });
                Page("3_engine_closed", "enginepaths", null, "mazda_rx_7_type_rs__fd___98");
                Page("3_engine_r34_stock", "enginepaths", null, R34);
                Page("3_engine_r34", "enginepaths", (s, c) => { Upgrades.SetStage(c, Upgrades.Kind.Power, 1); return null; }, R34);
                Page("3_stages_blower", "partline", (s, c) => new (string, object)[] { ("partGroup", PartShop.Group.Engine), ("partLine", "supercharger"), ("engineWay", EnginePaths.Path.Blower) });
                Page("3_stages_blower_na2", "partline", (s, c) => { Upgrades.SetStage(c, Upgrades.Kind.Power, 1); c.supercharged = true;
                    return new (string, object)[] { ("partGroup", PartShop.Group.Engine), ("partLine", "engine_na"), ("partStage", 2) }; });
                Page("3_stages_turbo", "partline", (s, c) => new (string, object)[] { ("partGroup", PartShop.Group.Engine), ("partLine", "turbo_kit") });
                // for PC149, 12-30 03:30: the inspection's lost words, the blower in every figure, the entry that stands
                Page("4_bench_ground", "inspect", (s, c) => new (string, object)[] { ("inspectCarId", c.id), ("benchCarId", c.id), ("inspectComp", Inspection.Comp.Engine), ("inspectFound", new System.Collections.Generic.List<string> { "WORN PLUGS", "CRACKED BUSHING", "LEAKING STRUT" }) }, R34);
                Page("4_bench_stands", "inspect", (s, c) => { Toolbox.SetRaise(s, c, Toolbox.Raise.Stands); return new (string, object)[] { ("inspectCarId", c.id), ("benchCarId", c.id), ("inspectComp", Inspection.Comp.Body) }; });
                Page("4_bench_seller", "inspect", (s, c) =>
                {
                    var spec = CarCatalog.Get("mazda_rx_7_type_rs__fd___98") ?? CarCatalog.Get(R34);
                    var theirs = CarMarket.MakeOwnedCar(s, spec, 60, 90000f, spec.price); s.cars.Remove(theirs);
                    s.viewings.Add(new Viewing { car = theirs, source = "paper", standsAsked = true, standsRefused = true });
                    return new (string, object)[] { ("inspectCarId", theirs.id), ("benchCarId", theirs.id), ("inspectComp", Inspection.Comp.Suspension) };
                });
                // a factory turbo with the figures without it
                const string S14 = "nissan_silvia_k_s_aero__s14___93";
                Page("6_turbo_three_ways", "enginepaths", null, S14);
                Page("6_turbo_off_stage1", "partline", (s, c) => new (string, object)[] { ("partGroup", PartShop.Group.Engine), ("partLine", "engine_na") }, S14);
                Page("6_turbo_off_built", "enginepaths", (s, c) => { c.turboOff = true; Upgrades.SetStage(c, Upgrades.Kind.Power, 2); return null; }, S14);
                Page("6_turbo_off_specs", "specs", (s, c) => { c.turboOff = c.supercharged = true; Upgrades.SetStage(c, Upgrades.Kind.Power, 2); return null; }, S14);
                Page("5_specs_blower", "specs", (s, c) => { c.supercharged = true; return null; });
                Page("5_event_stands", "prerace", (s, c) =>
                {
                    var ev = Events.ById("rookie");
                    Events.SignUp(s, ev, out _);
                    var e = Events.ActiveEntry(s, ev); e.blowerCounts = false;
                    c.supercharged = true;
                    s.day = Events.RaceDay(ev, e.edition, 0); s.slotIndex = Events.RaceSlot(ev, 0);
                    return null;
                });
                // the evening's list of 12-30: the shift that is on starts at Tony's
                (string, object)[] Shift(LifeState s, OwnedCar c)
                {
                    s.jobFrom = 0;
                    for (int d = s.day; d < s.day + 9 && !WorkSchedule.CanClockOn(s); d++) { s.day = d; for (s.slotIndex = 0; s.slotIndex < LifeRules.SlotCount - 1 && !WorkSchedule.CanClockOn(s);) s.slotIndex++; }
                    foreach (var id in new[] { S14, "mazda_rx_7_type_rs__fd___98", R34 }) { var more = CarCatalog.Get(id); s.cars.Add(CarMarket.MakeOwnedCar(s, more, 82, 60000f, more.price)); }
                    for (int i = s.cars.Count - 1; i > 0; i--) if (s.cars.IndexOf(s.cars[i]) != i) s.cars.RemoveAt(i);
                    return null;
                }
                Page("7_shift_main", "main", Shift);
                Page("7_shift_job", "jobs", Shift);
                Page("7_shift_drive", "drive", Shift);
                Debug.Log("[Life148] OWNER 12-30 PICTURES DONE, " + cut + " cut texts -> " + dir);
            }
            finally { DeskSet.Boots = bootsWas; LifeHomeScreen.PcOnline = onlineWas; MenuKit.ScreenSizeOverride = Vector2.zero; LifeSimManager.DeleteSave(); LifeSimManager.UseCareerSave(); }
        }
    }
}
