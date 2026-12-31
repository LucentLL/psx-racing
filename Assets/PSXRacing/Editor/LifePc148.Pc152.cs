using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    public static partial class LifePc148
    {
        /// <summary>PC152: the order page with two cars, the color on the phone, a shell in the yard. PSX_PC152_SAVE = a copy of his career.</summary>
        public static void ShotsPc152()
        {
            LifeSimManager.UseScratchSave("Life148");
            string dir = Path.Combine(Out, "pc152"); Directory.CreateDirectory(dir);
            var sizes = new[] { ("owner", 2572, 1447), ("phone", 2340, 1080), ("4x3", 1280, 960) };
            string only = Environment.GetEnvironmentVariable("PSX_LIFE148_ONLY") ?? "", his = Environment.GetEnvironmentVariable("PSX_PC152_SAVE");
            int cut = 0;
            bool bootsWas = DeskSet.Boots, onlineWas = LifeHomeScreen.PcOnline;
            void Page(string label, string tab, Func<LifeState, (OwnedCar, (string, object)[])> set)
            {
                if (only != "" && !Array.Exists(only.Split(','), label.Contains)) return;
                LifeSimManager.StartNewGame("ROBIN", 25, LifeRules.DefaultJobIndex);
                var s = JsonUtility.FromJson<LifeState>(File.ReadAllText(his));
                typeof(LifeSimManager).GetField("state", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).SetValue(null, s);
                var (car, more) = set(s);
                LifeSimManager.Save();
                Duty.lastNotice = null;
                var f = new System.Collections.Generic.List<(string, object)>(more) { ("garageCarId", car.id) };
                int was = LifeHomePreview.clipCount;
                LifeHomePreview.Shoot(dir, label, tab, garageCar: car.id, sizes: sizes, fields: f.ToArray());
                cut += LifeHomePreview.clipCount - was;
            }
            OwnedCar Of(LifeState s, string name) => s.cars.Find(c => c.displayName.Contains(name));
            void List(OwnedCar c)
            {
                foreach (var (k, n) in new[] { ("brakes", 3), ("suspension", 3), ("tires", 2), ("engine_na", 3), ("lsd", 1) }) WorkOrder.Pick(c, PartShop.Find(k), n);
            }
            try
            {
                DeskSet.Boots = false; LifeHomeScreen.PcOnline = true;
                Page("7_order", "workorder", s => { var c = Of(s, "Camaro SS `69"); List(c); s.money = 90000; return (c, new (string, object)[] { ("partsCall", "mechanic") }); });
                Page("7_which", "workcar", s => { var c = Of(s, "Corvette"); List(c); s.money = 90000; return (c, new (string, object)[] { ("partsCall", "mechanic"), ("workCarFrom", "workorder") }); });
                Page("7_shop", "tune", s => (Of(s, "Camaro SS `69"), new (string, object)[] { ("partsCall", "mechanic") }));
                Page("6_color", "paint", s => (Of(s, "Camaro SS `69"), new (string, object)[] { ("colorCall", BodyShop.Shop.id), ("paintPick", PaintMix.Code(new Color32(170, 24, 20, 255))) }));
                Page("9_yard", "junkyard", s => { s.yardShells.Clear(); Shells.Roll(s, new System.Random(5), s.day + 4); var c = Of(s, "Camaro SS `69"); return (c, new (string, object)[0]); });
                foreach (bool looked in new[] { false, true }) Page(looked ? "9_shell_after" : "9_shell_before", "viewing", s =>
                {
                    s.yardShells.Clear();
                    CarListing ad = null;
                    for (int i = 0; i < 400; i++)
                    {
                        ad = Shells.Roll(s, new System.Random(i), s.day + 4); var c = Shells.Car(s, ad, "x");
                        if (c.noWheels && !string.IsNullOrEmpty(c.paintSkin) && c.faults.Exists(f => f.id == DamageModel.PanelId && f.zone1 == DamageModel.ZFront)) break;
                        s.yardShells.Clear();
                    }
                    var v = Viewings.Open(s, ad, "yard");
                    s.activeViewing = v.key;
                    if (looked) { UnityEngine.Random.InitState(4); Viewings.LookOver(s, v); }
                    return (Of(s, "Camaro SS `69"), new (string, object)[0]);
                });
                Page("9_shell_ad", "buy", s =>
                {
                    CarListing ad = null;
                    for (int d = 0; d < 400 && ad == null; d++) { s.newspaper.Clear(); CarMarket.RefreshListings(s); ad = s.newspaper.Find(l => l.shell); }
                    return (Of(s, "Camaro SS `69"), new (string, object)[] { ("buyTarget", ad) });
                });
                Page("8_dyno", "dyno", s =>
                {
                    var c = Of(s, "Corvette"); var v = DynoShop.Of(s); v.state = 1; v.carId = c.id; v.price = DynoShop.Price; v.day = s.day; v.slot = s.slotIndex; DynoShop.Arrive(s);
                    v.pulls.Add(Dyno.Measure(s, c));
                    return (c, new (string, object)[0]);
                });
            }
            finally { DeskSet.Boots = bootsWas; LifeHomeScreen.PcOnline = onlineWas; LifeSimManager.UseCareerSave(); }
            Debug.Log("[LifePc148] pc152 pages -> " + dir + (cut == 0 ? ", no label clipped" : ", CLIPPED " + cut));
        }
    }
}
