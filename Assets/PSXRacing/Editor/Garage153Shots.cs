using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor.SceneManagement;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// PC153, slides 4, 5 and 10-11: pictures and the table. PSX_PROFILE=PC, PSX_HD=1. PSX_GARAGE_OUT = the folder.
    ///   Table    every car with a real engine model, straight and with a bent nose: is each engine, gearbox and cooling row's part lit?
    ///   Slides45 the inspection page of slides 4 and 5 at the owner's size, 4:3 and phone.
    /// On a scratch save.
    /// </summary>
    public static partial class Garage153Shots
    {
        internal static string Out
        {
            get { string d = Environment.GetEnvironmentVariable("PSX_GARAGE_OUT"); if (string.IsNullOrEmpty(d)) d = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "garage153"); Directory.CreateDirectory(d); return d; }
        }
        internal static readonly (string name, int w, int h)[] Sizes = { ("owner", 2572, 1447), ("4x3", 1280, 960), ("phone", 2340, 1080) };
        const string EK = "honda_civic_type_r__ek___97", Spyder = "toyota_mr2_spyder__99";

        static OwnedCar Car(string specId, bool bent)
        {
            var spec = CarCatalog.Get(specId);
            var car = new OwnedCar { id = "g153_" + specId + (bent ? "_bent" : ""), specId = spec.id, displayName = spec.name, catalogPrice = spec.price, paidPrice = spec.price, odoMiles = 60000f };
            if (bent) car.faults.Add(new CarFault { id = DamageModel.PanelId, label = "Panel damage", zone1 = DamageModel.ZFront, stage = 1.6f, hitId = 77 });
            return car;
        }

        /// <summary>What the pieces the room is furnished with are called and how big they are.</summary>
        public static void Dump()
        {
            var sb = new StringBuilder();
            void One(string path)
            {
                var p = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path); if (p == null) { sb.AppendLine(path + " MISSING"); return; }
                var go = UnityEngine.Object.Instantiate(p); go.transform.position = Vector3.zero;
                sb.AppendLine("== " + path);
                foreach (var r in go.GetComponentsInChildren<Renderer>(true)) { var b = r.bounds; sb.AppendLine($"{r.name} | c {b.center:F3} | s {b.size:F3} | {string.Join(",", r.sharedMaterials.Select(m => m != null ? m.name + ":" + m.shader.name : "-"))}"); }
                UnityEngine.Object.DestroyImmediate(go);
            }
            foreach (var n in new[] { "ENG_V8", "ENG_I4_FR", "ENG_I6_FR", "Bay_Kit_FR" }) One("Assets/PSXRacing/Resources/EngineModels/" + n + ".prefab");
            foreach (var n in new[] { "brakes", "fastback_96" }) One("Assets/PSXRacing/Resources/RunningGearHD/" + n + ".prefab");
            foreach (var n in new[] { "Cart", "CartDrawer", "JerryCan", "CardboxBase", "LiftBase", "Vice", "Wrench", "Hammer", "ScrewBox", "AirCompressor" }) One("Assets/StoreAssets/FANNC/CarShop/Prefabs/" + n + ".prefab");
            foreach (var n in new[] { "Drawer_01", "Tirerack_01", "Update 1.1/Tirerack_02", "Props__03" }) One("Assets/StoreAssets/FANNC/Service/Prefabs/" + n + ".prefab");
            File.WriteAllText(Path.Combine(Out, "pieces.txt"), sb.ToString());
        }

        public static void Slides45() { Table(); Pages45(); }

        /// <summary>From where the overflow tank shows most over each open hood: degrees round (on its own side), degrees up.</summary>
        public static void Eyes()
        {
            var sb = new StringBuilder(); var done = new System.Collections.Generic.HashSet<string>();
            foreach (var id in EngineReal.KnownIds)
            {
                var spec = CarCatalog.Get(id); var def = spec != null ? Paint.DefFor(spec) : null;
                if (def == null || !CarViewer.HasBay(def) || !done.Add(def.key)) continue;
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var v = new GameObject("Viewer").AddComponent<CarViewer>(); v.width = 390; v.height = 150;
                v.ShowInspect(Car(id, id == EK), spec, CarViewer.InspectView.Bay, BenchPicture.Pieces(Inspection.Comp.Cooling, "overflow", BenchPicture.EngineOf(spec, def)), false, 2.6f); v.SetVisible(true); v.RenderNow(); v.RenderNow();
                var was = v.InspectFrom; float side = Mathf.Sign(was.x);
                sb.AppendLine($"{def.key} {id}: {v.LitCount} lit, {InspectPictureShots.Seen(v):0.0} from {was.x:0}/{was.y:0}");
                foreach (float up in new[] { 30f, 45f, 58f, 72f })
                {
                    sb.Append("   up " + up + ":");
                    for (float az = -80f; az <= 80f; az += 20f) { var e = v.InspectFrom; v.InspectTurn(az * side - e.x, up - e.y); var n = v.InspectFrom; sb.Append($"  {n.x * side:0}/{n.y:0} {InspectPictureShots.Seen(v):0.0}"); }
                    sb.AppendLine();
                }
            }
            File.WriteAllText(Path.Combine(Out, "overflow_eyes.txt"), sb.ToString());
        }

        public static void Table()
        {
            var sb = new StringBuilder(); int was = 0, now = 0, rows = 0, none = 0;
            sb.AppendLine("car | nose | part | view | pieces lit before | after | thousandths of the picture (after)");
            foreach (var id in EngineReal.KnownIds)
            {
                var spec = CarCatalog.Get(id); var def = spec != null ? Paint.DefFor(spec) : null;
                if (def == null) { sb.AppendLine(id + ": no shell"); continue; }
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var v = new GameObject("Viewer").AddComponent<CarViewer>(); v.width = 390; v.height = 150;
                foreach (bool bent in new[] { false, true })
                {
                    var car = Car(id, bent);
                    foreach (var c in new[] { Inspection.Comp.Engine, Inspection.Comp.Transmission, Inspection.Comp.Cooling })
                        foreach (var sub in Inspection.SubsOf(c))
                        {
                            var pic = BenchPicture.For(c, sub.key, spec, def, false, out _, out _);
                            var pieces = BenchPicture.Pieces(c, sub.key, BenchPicture.EngineOf(spec, def));
                            if (pic == CarViewer.InspectView.None || pieces == null || pieces.All(p => p.StartsWith("+"))) continue;
                            v.ShowInspect(car, spec, pic, pieces, false, 2.6f); v.SetVisible(true); v.RenderNow(); v.RenderNow();
                            var f = v.GetComponentsInChildren<CarEngineBay>(true).FirstOrDefault() ?? UnityEngine.Object.FindObjectsByType<CarEngineBay>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault();
                            int before = pic != CarViewer.InspectView.Bay ? v.LitCount : f == null ? 0 : pieces.Count(p => f.PieceAt(p, out _, out _, out _, out _, out _, out _));
                            float seen = v.LitCount > 0 ? InspectPictureShots.Seen(v) : 0f;
                            rows++; if (before == 0) was++; if (v.LitCount == 0) now++; if (v.LitCount > 0 && seen < 0.5f) none++;
                            sb.AppendLine($"{id} | {(bent ? "bent" + (f != null && f.CrushedNow ? " (bay crushed)" : "") : "straight")} | {sub.key} | {pic} | {(before == 0 ? "NOT ON THIS MODEL" : before.ToString())} | {(v.LitCount == 0 ? "NOT ON THIS MODEL" : v.LitCount.ToString())} | {seen:0.0}");
                            if (id == EK && c == Inspection.Comp.Cooling) InspectPictureShots.Save(v.Target2, "table_ek_" + (bent ? "bent_" : "") + sub.key);
                        }
                }
            }
            sb.Insert(0, $"{rows} rows; NOT ON THIS MODEL before {was}, after {now}; lit and yet hidden from this eye {none}\n");
            File.WriteAllText(Path.Combine(Out, "slide4_table.txt"), sb.ToString());
            Debug.Log("[Garage153] table: " + sb.ToString().Split('\n')[0]);
        }

        public static void Pages45()
        {
            LifeSimManager.UseScratchSave("garage153");
            int cut = LifeHomePreview.clipCount; bool draw = BenchPicture.Drawing;
            try
            {
                BenchPicture.Drawing = false;
                void Page(string label, string spec, bool bent, Inspection.Comp c, string part, Toolbox.Raise up, bool lift, bool big = false, bool jack = true)
                {
                    LifeSimManager.StartNewGame("ROBIN", 25, LifeRules.DefaultJobIndex);
                    var s = LifeSimManager.State; var car = Car(spec, bent);
                    s.cars.Add(car); s.activeCar = car.id; s.money = 9000;
                    if (jack) s.tools.Add(Toolbox.Jack);
                    if (lift) s.tools.Add(Toolbox.Lift);
                    Toolbox.SetRaise(s, car, up); Inspection.Enter(s, car); LifeSimManager.Save();
                    LifeHomePreview.Shoot(Out, label, "inspect", sizes: Sizes, fields: new (string, object)[]
                    { ("inspectCarId", car.id), ("benchCarId", car.id), ("inspectComp", c), ("benchSubKey", part), ("benchPicBig", big) });
                }
                var W = Toolbox.Raise.Ground; var St = Toolbox.Raise.Stands; var L = Toolbox.Raise.Lift;
                Page("slide4_radiator", EK, true, Inspection.Comp.Cooling, "radcore", W, false);
                Page("slide4_hoses", EK, true, Inspection.Comp.Cooling, "hoses", W, false);
                Page("slide4_overflow", EK, true, Inspection.Comp.Cooling, "overflow", W, false);
                Page("slide4_large", EK, true, Inspection.Comp.Cooling, "radcore", W, false, true);
                Page("slide5_rails_wheels", Spyder, false, Inspection.Comp.Body, "framerails", W, false);
                Page("slide5_rails_stands", Spyder, false, Inspection.Comp.Body, "framerails", St, false);
                Page("slide5_rails_lift", Spyder, false, Inspection.Comp.Body, "framerails", L, true);
                Page("slide5_tierods_wheels", Spyder, false, Inspection.Comp.Steering, "tierods", W, false);
                Page("slide5_oilpan_stands", EK, false, Inspection.Comp.Engine, "oilpan", St, false);
                Page("slide5_transpan_stands", Spyder, false, Inspection.Comp.Transmission, "transpan", St, false);
                Page("slide5_exhaust_stands", Spyder, false, Inspection.Comp.Body, "exhaust", St, false);
                // 12-31 19:11: no jack yet - the sentence, and who sells it
                Page("jack_new_career", EK, false, Inspection.Comp.Body, "framerails", W, false, false, false);
                Page("jack_new_career_system", EK, false, Inspection.Comp.Body, "", W, false, false, false);
            }
            finally { BenchPicture.Drawing = draw; LifeSimManager.DeleteSave(); LifeSimManager.UseCareerSave(); }
            Debug.Log("[Garage153] pages 4 + 5 -> " + Out + (LifeHomePreview.clipCount == cut ? ", no label clipped" : ", CLIPPED " + (LifeHomePreview.clipCount - cut)));
        }
    }
}
