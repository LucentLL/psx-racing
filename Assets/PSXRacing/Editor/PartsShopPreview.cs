using System.Collections.Generic;
using System.IO;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// PARTSUI-1222: every state of the parts shop (three levels, repairs) and of the tuning page, through
    /// LifeHomePreview.Shoot, so the CLIP / OVERLAP report and the pad-reach walk run on every shot.
    /// Sizes: a 4K screen, the owner's own window, a small 16:9 one and a phone (PSX_PARTS_SIZES picks some by name).
    /// PSX_PARTS_ONLY: shoot only the labels that contain one of these words (comma between).
    /// PSX_SHOT_DIR: where to; else Screenshots/partsshop.
    /// PSX_PARTS_BUDGET: minutes of shooting at most (the rest is named in the log).
    /// Batch: -executeMethod PSXRacing.EditorTools.PartsShopPreview.Capture   (with -quit)
    ///        ... PartsShopPreview.CaptureThenPlay   (no -quit): the pictures, then PartsShopPlayCheck, in one start
    /// </summary>
    public static class PartsShopPreview
    {
        static readonly (string name, int w, int h)[] AllSizes =
        {
            ("uhd_3840x2160", 3840, 2160),
            ("owner_3840x2054", 3840, 2054),
            ("hd_1920x1080", 1920, 1080),
            ("phone_2400x1080", 2400, 1080),
        };

        static string outDir;
        static (string name, int w, int h)[] sizes;
        static string[] only;
        static System.DateTime until = System.DateTime.MaxValue;
        /// <summary>A 4K screen has the 1080p one's shape, so the same layout: a few pages at 4K are enough.</summary>
        static readonly string[] In4K = { "1_shop_stock", "1_shop_build", "2_group_suspension_build", "3_brakes_next", "3_turbo_kit_next", "3_engine_fitted_revert",
            "4_repairs_faults", "5_tuning_locked_tiresbrakes", "5_tuning_full_springs", "5_tuning_full_gearing", "5_tuning_full_alignment" };

        public static void CaptureThenPlay()
        {
            try { Capture(); }
            catch (System.Exception e) { Debug.LogError("[PartsShop] pictures stopped: " + e); }
            // PSX_PARTS_ALSO=<class.method>: another picture tool in the same start.
            string also = System.Environment.GetEnvironmentVariable("PSX_PARTS_ALSO") ?? "";
            int dot = also.LastIndexOf('.');
            if (dot > 0)
            {
                try { typeof(PartsShopPreview).Assembly.GetType("PSXRacing.EditorTools." + also.Substring(0, dot))?.GetMethod(also.Substring(dot + 1))?.Invoke(null, null); }
                catch (System.Exception e) { Debug.LogError("[PartsShop] " + also + " stopped: " + e); }
            }
            MenuKit.ScreenSizeOverride = Vector2.zero;
            if (System.Environment.GetEnvironmentVariable("PSX_PARTS_SELFTEST") == "1") LifeSimSelfTest.Run();
            PartsShopPlayCheck.Run();
        }

        static void Shot(string label, string tab, OwnedCar car, SetupPage? page = null, params (string, object)[] fields)
        {
            if (only.Length > 0 && !System.Array.Exists(only, o => label.Contains(o))) return;
            if (System.DateTime.Now > until) { Debug.Log("[PartsShop] OUT OF TIME, not shot: " + label); return; }
            PartShop.ForgetPictures();   // a new empty scene unloads what the last one drew
            var at = System.Array.FindAll(sizes, z => z.w != 3840 || z.h != 2160 || sizes.Length == 1 || System.Array.IndexOf(In4K, label) >= 0);
            LifeSimManager.Save();
            var all = new List<(string, object)>(fields) { ("garageCarId", car.id) };
            LifeHomePreview.Shoot(outDir, label, tab, mustFit: tab != "carmenu" && tab != "service", setupPage: page, garageCar: car.id,
                                  sizes: at, fields: all.ToArray());
        }

        static void Part(string label, OwnedCar car, string key, int stage = 0, int how = -1, bool armed = false)
        {
            var l = PartShop.Find(key);
            Shot(label, "partline", car, null, ("partGroup", l.group), ("partLine", key), ("partStage", stage), ("partHow", how), ("partRevertArmed", armed));
        }

        static string[] Words(string env)
        {
            string s = System.Environment.GetEnvironmentVariable(env);
            return string.IsNullOrEmpty(s) ? new string[0] : s.Split(',');
        }

        public static void Capture()
        {
            outDir = System.Environment.GetEnvironmentVariable("PSX_SHOT_DIR");
            if (string.IsNullOrEmpty(outDir)) outDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "partsshop");
            Directory.CreateDirectory(outDir);
            only = Words("PSX_PARTS_ONLY");
            var ws = Words("PSX_PARTS_SIZES");
            sizes = ws.Length == 0 ? AllSizes : System.Array.FindAll(AllSizes, z => System.Array.Exists(ws, w => z.name.StartsWith(w)));
            LifeSimManager.UseScratchSave("partspreview");   // never the career of an editor open on this PC
            LifeHomePreview.clipCount = 0;
            until = int.TryParse(System.Environment.GetEnvironmentVariable("PSX_PARTS_BUDGET"), out int min) ? System.DateTime.Now.AddMinutes(min) : System.DateTime.MaxValue;

            LifeSimManager.DeleteSave();
            LifeSimManager.StartNewGame("VINCE", 25, LifeRules.DefaultJobIndex);
            var s = LifeSimManager.State;
            s.garageSlots = 12;
            s.cars.Clear();
            var eg = CarCatalog.Get("honda_civic_sir_ii__eg___91");
            var car = CarMarket.MakeOwnedCar(s, eg, 82, 88000f, eg.price);
            s.activeCar = car.id;
            s.mechSkill = 15f;
            s.money = 4200;

            // ---- a stock car: the first look at the shop ----
            Shot("1_shop_stock", "tune", car);
            Shot("2_group_drivetrain", "partgroup", car, null, ("partGroup", PartShop.Group.Drivetrain));
            Shot("2_group_suspension", "partgroup", car, null, ("partGroup", PartShop.Group.Suspension));
            Shot("2_engine_paths", "enginepaths", car);
            Part("3_brakes_next", car, "brakes");
            Part("3_brakes_next_shop", car, "brakes", 0, 1);
            Part("3_brakes_locked", car, "brakes", 3);
            Part("3_engine_na_next", car, "engine_na");
            Part("3_turbo_kit_next", car, "turbo_kit");
            Part("3_seat_next", car, "seat");
            Part("3_strip", car, "strip");
            Part("3_track_wheels", car, "track_wheels");
            Part("3_seat_fixed", car, "seat", 4);
            Part("3_tires_next", car, "tires");
            Part("3_lsd_no_skill", car, "lsd");
            Shot("4_repairs_none", "repairs", car);
            foreach (SetupPage p in System.Enum.GetValues(typeof(SetupPage)))
                Shot("5_tuning_locked_" + p.ToString().ToLowerInvariant(), "setup", car, p);

            // ---- a build under way ----
            s.mechSkill = 60f; s.money = 38650;
            Upgrades.SetStage(car, Upgrades.Kind.Power, 2);
            Upgrades.SetStage(car, Upgrades.Kind.Weight, 1);
            Upgrades.SetStage(car, Upgrades.Kind.Brakes, 2);
            Upgrades.SetStage(car, Upgrades.Kind.Suspension, 2);
            Upgrades.SetStage(car, Upgrades.Kind.Tires, 2);
            car.lsd = true;
            string err = Upgrades.Order(s, car, eg, Upgrades.Kind.Suspension, false);
            Debug.Log("[PartsShop] order suspension at home: " + (err ?? "ok"));
            Shot("1_shop_build", "tune", car);
            Shot("2_group_suspension_build", "partgroup", car, null, ("partGroup", PartShop.Group.Suspension));
            Shot("2_engine_paths_build", "enginepaths", car);
            Part("3_suspension_coming", car, "suspension", 3);
            Part("3_suspension_after_coming", car, "suspension", 4);
            Part("3_brakes_fitted", car, "brakes", 2);
            Part("3_brakes_3", car, "brakes");
            Part("3_engine_fitted_revert", car, "engine_na", 2, -1, true);
            Part("3_turbo_shut", car, "turbo_kit");
            Part("3_lsd_fitted", car, "lsd");
            Part("3_gear_set", car, "gear_set");
            Part("3_welded", car, "welded_diff");
            Spares.Shelve(s, new YardPart { label = "SEMI-SLICKS, ONE WEEKEND", upgradeKind = "tires", maxStage = 3, grade = 74, stat = "engine", donorHint = "one season on it" }, "", "A WRECK", 180);
            Part("3_tires_spare", car, "tires");
            foreach (SetupPage p in System.Enum.GetValues(typeof(SetupPage)))
                Shot("5_tuning_build_" + p.ToString().ToLowerInvariant(), "setup", car, p);

            // ---- everything on, and set up ----
            var full = CarMarket.MakeOwnedCar(s, eg, 95, 64000f, eg.price);
            for (var k = (Upgrades.Kind)0; k <= Upgrades.LastKind; k++) Upgrades.SetStage(full, k, Upgrades.MaxStage);
            full.swayBars = full.steeringRack = full.lsd = full.finalDriveSet = full.gearSet = full.supercharged = true;
            var set = CarSetupGate.SetupOf(full);
            set.EnsureGears(CarSetupGate.BasisFor(full, eg).GearCount);
            set.Set(SetupParam.CamberFront, -0.4f); set.Set(SetupParam.SpringFront, 0.3f); set.Set(SetupParam.SpringRear, 0.6f);
            set.Set(SetupParam.RideHeight, -0.5f); set.Set(SetupParam.BrakeBalance, 0.2f); set.Set(SetupParam.BrakePressure, 0.3f);
            set.Set(SetupParam.FinalDrive, 0.5f); set.Set(SetupParam.Gear5, -0.4f); set.Set(SetupParam.DiffAccel, 0.4f);
            Shot("1_shop_full", "tune", full);
            Part("3_brakes_full", full, "brakes", 4);
            Part("3_supercharger_fitted", full, "supercharger");
            foreach (SetupPage p in System.Enum.GetValues(typeof(SetupPage)))
                Shot("5_tuning_full_" + p.ToString().ToLowerInvariant(), "setup", full, p);

            // ---- a factory turbo with four driven wheels, faults known on it, away at the shop ----
            CarSpec awd = null;
            foreach (var c in CarCatalog.All) if (c.IsTurbo && c.drv == "4WD" && !c.IsRaceCar && !c.IsRallyCar && !c.IsBuiltToTune) { awd = c; break; }
            if (awd != null)
            {
                var t = CarMarket.MakeOwnedCar(s, awd, 60, 131000f, awd.price);
                foreach (var id in new[] { "valve_cover_gasket", "timing_belt", "tire_wear" })
                {
                    var f = FaultCatalog.MakeById(id, awd.origin);
                    if (f != null) { f.hidden = false; f.diagnosed = true; t.faults.Add(f); }
                }
                Shot("1_shop_factory_turbo", "tune", t);
                Part("3_engine_boost", t, "engine_boost");
                Shot("4_repairs_faults", "repairs", t);
                Shot("5_tuning_awd_differential", "setup", t, SetupPage.Differential);
                Shot("6_door_carmenu", "carmenu", t);
                Shot("6_door_counter", "service", t);
                err = Upgrades.Order(s, t, awd, Upgrades.Kind.Brakes, true);
                Debug.Log("[PartsShop] order brakes at the shop: " + (err ?? "ok"));
                Part("3_brakes_at_shop", t, "brakes");
                Part("3_tires_car_away", t, "tires");
            }
            CarSpec race = null;
            foreach (var c in CarCatalog.All) if (c.IsRaceCar) { race = c; break; }
            if (race != null)
            {
                var r = CarMarket.MakeOwnedCar(s, race, 90, 3000f, race.price);
                Shot("1_shop_race_car", "tune", r);
                Shot("5_tuning_race_aero", "setup", r, SetupPage.Aero);
            }
            Debug.Log("[PartsShop] CLIP TOTAL " + LifeHomePreview.clipCount);
            Debug.Log("[PartsShop] done");
        }
    }
}
