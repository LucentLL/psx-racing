using System;
using System.Linq;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// PC153, slides 10 and 11: the garage as a page. Room = the whole set (nothing bought, everything bought, each thing's page, no car, the
    /// car at the shop, a full rack) at the owner's size, 4:3 and phone. Still = the first two only.
    /// </summary>
    public static partial class Garage153Shots
    {
        /// <summary>The page pressed with a pad, the keys, a mouse and a finger (DeskPlayCheck.Garage.cs).</summary>
        public static void PlayGarage() { GarageRoom.Forget(); GarageRoom.On = true; LifePc148.Play("garage"); }

        internal static LifeState RoomSave(bool all, int cars = 2, params string[] ids)
        {
            if (ids.Length == 0) ids = new[] { EK, Spyder };
            LifeSimManager.StartNewGame("ROBIN", 25, LifeRules.DefaultJobIndex);
            var s = LifeSimManager.State; s.cars.Clear(); s.tools.Clear(); s.wheelRack.Clear(); s.partsShelf?.Clear(); s.money = 4300;
            for (int i = 0; i < cars; i++) { var c = Car(ids[i % ids.Length], false); c.fuel = 62f - 40f * i; s.cars.Add(c); }
            s.activeCar = cars > 0 ? s.cars[0].id : "";
            if (all)
            {
                foreach (var t in Toolbox.All) s.tools.Add(t.id);
                s.partsShelf ??= new System.Collections.Generic.List<SparePart>();
                foreach (var (label, stat, grade, kind, stage, paid) in new[] { ("RADIATOR, LOW MILES", "engine", 82, "", 0, 60), ("BRAKE CALIPERS", "engine", 64, "", 0, 45), ("SPORT EXHAUST", "engine", 71, "power", 1, 180), ("ALTERNATOR", "engine", 48, "", 0, 35), ("COILOVERS", "engine", 90, "suspension", 2, 320) })
                    s.partsShelf.Add(new SparePart { id = "g153_" + s.partsShelf.Count, label = label, stat = stat, grade = grade, add = 18, basePrice = paid * 3, upgradeKind = kind, maxStage = stage, paid = paid, donorName = "HONDA CIVIC SIR-II (EG) `93", dayPulled = 1 });
                if (cars > 0) for (int i = 0; i < 3; i++) { var set = WheelSets.Current(s.cars[0], CarCatalog.Get(s.cars[0])); if (!string.IsNullOrEmpty(set)) s.wheelRack.Add(set); }
            }
            LifeSimManager.Save();
            return s;
        }

        static void RoomRun(Action<Action<string, string, (string, object)[]>> pages)
        {
            GarageRoom.Forget();
            LifeSimManager.UseScratchSave("garage153");
            int cut = LifeHomePreview.clipCount;
            try { pages((label, tab, f) => LifeHomePreview.Shoot(Out, label, tab, sizes: Sizes, fields: f)); }
            finally { LifeSimManager.DeleteSave(); LifeSimManager.UseCareerSave(); }
            Debug.Log("[Garage153] room pages -> " + Out + (GarageRoom.Ready ? "" : ", THE ROOM IS NOT READY") + (LifeHomePreview.clipCount == cut ? ", no label clipped" : ", CLIPPED " + (LifeHomePreview.clipCount - cut)));
        }

        /// <summary>In one editor start (PSX_ENV_ROOMS=Home, on the card, after a bake without it): the panoramas, the garage, slides 4 and 5.</summary>
        public static void All() { EnvRoomBuilder.Panos(); Still(); Slides45(); }
        /// <summary>After a quick bake: does everything stand right, and from where the overflow tank shows.</summary>
        public static void Look() { EnvRoomBuilder.Panos(); Still(); Eyes(); }
        /// <summary>After the full bake (a picture device: the card, or the software one): every picture of slides 4, 5, 10 and 11, then the self-test.</summary>
        public static void Final() { EnvRoomBuilder.Panos(); Room(); Slides45(); LifeSimSelfTest.RunGarage153(); }
        /// <summary>The full bake (first in its run, see EnvRoomPlans.Part), the garage's pictures, the self-test.</summary>
        public static void BakeAndLook() { EnvRoomBuilder.Build(); Room(); LifeSimSelfTest.RunGarage153(); }
        public static void LastLook() { NoCar(); LifeSimSelfTest.RunGarage153(); }
        public static void NoCar() => RoomRun(shoot => { RoomSave(true, 0); shoot("garage_no_car", "garage", null); });
        /// <summary>A floor picture changed, the baked light did not: the panoramas and the garage's pictures.</summary>
        public static void Again() { EnvRoomBuilder.Panos(); Room(); }
        /// <summary>The whole self-test (PSX_SELFTEST_FROM / _TO), then the page pressed (no -quit, no picture device).</summary>
        public static void TestAndPlay() { LifeSimSelfTest.Run(); PlayGarage(); }
        /// <summary>The same without a picture device (no -quit), then the page pressed.</summary>
        public static void BakeAndPlay() { EnvRoomBuilder.Build(); LifeSimSelfTest.RunGarage153(); PlayGarage(); }

        public static void Still() => RoomRun(shoot =>
        {
            RoomSave(false); shoot("garage_nothing", "garage", null);
            RoomSave(true); shoot("garage_all", "garage", null);
            AtRest(shoot);
        });

        public static void Room() => RoomRun(shoot =>
        {
            RoomSave(false); shoot("garage_nothing", "garage", null);
            shoot("garage_nothing_tools", "toolbox", null); shoot("garage_nothing_wheels", "wheels", null);
            RoomSave(true); shoot("garage_all", "garage", null);
            foreach (var p in new[] { "toolbox", "wheels", "parts", "garagejack", "garagegas" }) shoot("garage_all_" + p, p, null);
            AtRest(shoot);
            RoomSave(true, 0); shoot("garage_no_car", "garage", null);
        });

        /// <summary>The page as it stands most of the time: the names gone, the pointer on one thing; a low car, a long one.</summary>
        static void AtRest(Action<string, string, (string, object)[]> shoot)
        {
            try
            {
                foreach (var (label, thing, car, all) in new[] { ("rx7", "car", "mazda_rx_7_type_r__fd__j___91", true), ("camaro67", "rack", "chevrolet_camaro_ss_350__67", true), ("camaro67_nothing", "gas", "chevrolet_camaro_ss_350__67", false) })
                { RoomSave(all, 2, car, EK); LifeHomeScreen.GarageAtRest = thing; shoot("garage_rest_" + label, "garage", null); }
            }
            finally { LifeHomeScreen.GarageAtRest = null; }
        }
    }
}
