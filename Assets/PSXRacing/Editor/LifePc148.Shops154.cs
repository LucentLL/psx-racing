using System;
using System.IO;
using UnityEngine;
using PSXRacing.LifeSim;
using PSXRacing.People;

namespace PSXRacing.EditorTools
{
    public static partial class LifePc148
    {
        /// <summary>The two shops from the inside (PSX_LIFE148_ONLY picks; PSX_PC152_SAVE = a copy of his career).</summary>
        public static void ShotsShops154()
        {
            LifeSimManager.UseScratchSave("Life148"); string dir = Path.Combine(Out, "shops154"); Directory.CreateDirectory(dir); var sizes = new[] { ("owner", 2572, 1447), ("phone", 2340, 1080), ("4x3", 1280, 960) };
            string only = Environment.GetEnvironmentVariable("PSX_LIFE148_ONLY") ?? "", his = Environment.GetEnvironmentVariable("PSX_PC152_SAVE"), hand = ""; if (Environment.GetEnvironmentVariable("PSX_SHOT_ONESIZE") == "1") sizes = new[] { sizes[0] }; int cut = 0; PlaceShops.ClothesOn = PlaceShops.WheelsOn = true;
            void Page(string label, string tab, string shop, string inHand, Action<LifeState> set)
            {
                if (only != "" && !Array.Exists(only.Split(','), label.Contains)) return; LifeSimManager.StartNewGame("ROBIN", 25, LifeRules.DefaultJobIndex); var s = JsonUtility.FromJson<LifeState>(File.ReadAllText(his)); typeof(LifeSimManager).GetField("state", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).SetValue(null, s);
                if (s.saveVersion < 43) s.closet = null; set(s); LifeSimManager.MigrateToCloset(s); if (shop != null) { string no = HomeCalls.TaxiToPlace(s, Places.ById(shop), tab); if (no != null) Debug.LogError("[LifePc148] no cab: " + no); } LifeSimManager.Save(); Duty.lastNotice = null; hand = inHand; int was = LifeHomePreview.clipCount;
                LifeHomePreview.Shoot(dir, label, tab, garageCar: s.activeCar, sizes: sizes, fields: new (string, object)[0]); cut += LifeHomePreview.clipCount - was; HomeCalls.TaxiVisitOrd = -1; Town.TownReturn.Clear();
            }
            LifeHomePreview.afterStart = (screen, name) =>
            {
                foreach (var z in sizes) if (name.EndsWith("/" + z.Item1)) PersonStage.ToolScale = z.Item3 / (float)MenuKit.DesignHeight;
                Canvas.ForceUpdateCanvases(); foreach (var w in screen.GetComponentsInChildren<LifeHomeScreen.ClothesWall>(true)) { w.Now(hand); Debug.Log("[LifePc148] " + name + ": " + w.Count + " pieces, all here " + w.Loaded + ", room " + (w.Room.Picture != null ? w.Room.Picture.width + "x" + w.Room.Picture.height : "none")); }
                foreach (var w in screen.GetComponentsInChildren<LifeHomeScreen.WheelWall>(true)) { w.Now(hand); Debug.Log("[LifePc148] " + name + ": " + w.Count + " pieces, all here, room " + (w.Room.Picture != null)); }
            };
            Action<LifeState> Drove(Action<LifeState> set) => s => { set(s); Town.TownReturn.Pending = true; Town.TownReturn.VenueName = PlaceShops.WheelsName; };
            void Made(LifeState s) { var l = Wear.Start(3); l.hat = l.glasses = l.extra = ""; s.person = PersonLook.Of(l, 8); }
            void Well(LifeState s, string shop, int n) { s.relations = null; for (int i = 0; i < n; i++) Relations.JudgeDelivery(s, shop, false, new LifeRules.DeliveryOutcome { seconds = 50f, parSeconds = 60f, condition = 1f, consumable = 1f, quoted = 20, tip = 15 }, 1f); }
            try
            {
                Page("clothes_in", PlaceShops.ClothesPage, PlaceShops.ClothesId, "", Made); Page("clothes_jacket", PlaceShops.ClothesPage, PlaceShops.ClothesId, "top_014", Made); Page("clothes_rare", PlaceShops.ClothesPage, PlaceShops.ClothesId, "top_019", s => { Made(s); Well(s, PlaceShops.ClothesId, 6); });
                Page("clothes_shoes", PlaceShops.ClothesPage, PlaceShops.ClothesId, "shoes_001", Made); Page("clothes_hat", PlaceShops.ClothesPage, PlaceShops.ClothesId, "hat_017", Made); Page("clothes_ready", PlaceShops.ClothesPage, PlaceShops.ClothesId, "bottom_080", s => { }); Page("clothes_ways", PlaceShops.ClothesPage, null, "", Made);
                Page("wheels_in", PlaceShops.WheelsPage, null, "", Drove(s => { })); Page("wheels_sets", PlaceShops.WheelsPage, null, "#last", Drove(s => { s.wheelRack.Add("rx7_fd_93"); s.wheelRack.Add("gtr_99"); s.wheelRack.Add("@t:gtr_99:gold"); })); Page("wheels_sure", PlaceShops.WheelsPage, null, "#sure", Drove(s => { s.wheelRack.Add("rx7_fd_93"); })); Page("wheels_many", PlaceShops.WheelsPage, null, "#many", Drove(s => { foreach (var c in CarCatalog.All) { string k = CarModelLibrary.KeyFor(c); if (s.wheelRack.Count < 19 && !s.wheelRack.Contains(k)) s.wheelRack.Add(k); } })); Page("wheels_sold", PlaceShops.WheelsPage, null, "+:bronze", Drove(s => { s.money += 3000; })); Page("wheels_gold", PlaceShops.WheelsPage, null, ":gold", Drove(s => { s.wheelRack.Add("rx7_fd_93"); s.wheelRack.Add("gtr_99"); })); Page("wheels_red", PlaceShops.WheelsPage, null, ":red", Drove(s => Well(s, PlaceShops.WheelsId, 6)));
            }
            finally { Town.TownReturn.Clear(); LifeHomePreview.afterStart = null; PersonStage.ToolScale = 0f; LifeSimManager.UseCareerSave(); }
            Debug.Log("[LifePc148] shops154 pages -> " + dir + (cut == 0 ? ", no label clipped" : ", CLIPPED " + cut));
        }
    }
}
