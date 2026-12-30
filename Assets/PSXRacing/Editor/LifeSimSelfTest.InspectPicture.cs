using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using PSXRacing.LifeSim;
using PictureOf = PSXRacing.LifeSim.BenchPicture;

namespace PSXRacing.EditorTools
{
    /// <summary>INSPECT's picture field (pc149): no engine is shown as the car's own that is not, every part of the inspection has its
    /// words, the pieces it names exist in the models, and the brakes behind a wheel are twelve.</summary>
    public static partial class LifeSimSelfTest
    {
        public static void RunInspectPicture()
        {
            log = new StringBuilder(); failures = 0;
            Guard(nameof(TestInspectPicture), TestInspectPicture);
            Line(failures == 0 ? "INSPECT PICTURE SELF-TEST OK" : "INSPECT PICTURE SELF-TEST FAILED (" + failures + ")");
            Debug.Log(log.ToString());
            File.WriteAllText(Path.Combine(Application.dataPath, "../PSXRacing_selftest_inspectpicture.txt"), log.ToString());
        }

        static void TestInspectPicture()
        {
            Line("the inspection's picture (BenchPicture, CarViewer.Inspect):");
            bool real = EngineReal.On, layout = EngineReal.ShowLayout;
            try
            {
                EngineReal.On = true; EngineReal.ShowLayout = false;
                if (!EngineReal.Active) { Line("  (not the PC profile: the drawing, nothing to test)"); return; }
                // ---- how near the engine is ----
                var lost = EngineReal.KnownIds.Where(i => CarCatalog.Get(i) == null).ToList();
                Check(lost.Count == 0, "every car in the engine table is in the catalog", string.Join(" ", lost));
                var n = new Dictionary<EngineReal.Likeness, int>(); var views = new Dictionary<CarViewer.InspectView, int>(); var wrong = new List<string>();
                foreach (var s in CarCatalog.All)
                {
                    var def = Paint.DefFor(s);
                    if (def == null) continue;
                    var c = EngineLibrary.Choose(s, CarParts.PartsDef(def) ?? def);
                    var near = EngineReal.LikenessOf(s, c);
                    n[near] = n.TryGetValue(near, out int k) ? k + 1 : 1;
                    var v = PictureOf.For(Inspection.Comp.Engine, "", s, def, false, out _, out string note);
                    views[v] = views.TryGetValue(v, out k) ? k + 1 : 1;
                    bool shown = v != CarViewer.InspectView.None;
                    if (shown != (near >= EngineReal.Likeness.Family)) wrong.Add(s.id + ": " + near + " and " + v);
                    if (near != EngineReal.Likeness.Own && string.IsNullOrEmpty(note)) wrong.Add(s.id + ": nothing says it is not his engine");
                    if (near == EngineReal.Likeness.Own && !string.IsNullOrEmpty(note)) wrong.Add(s.id + ": his own engine, and yet '" + note + "'");
                }
                Line("    " + string.Join(", ", n.Select(p => p.Key + " " + p.Value)) + "; engine picture: " + string.Join(", ", views.Select(p => p.Key + " " + p.Value)));
                Check(n.TryGetValue(EngineReal.Likeness.Own, out int own) && own == 12 && n.TryGetValue(EngineReal.Likeness.Family, out int fam) && fam == 17,
                      "12 cars show their own engine, 17 one of its family", own);
                Check(wrong.Count == 0, "no other engine is ever shown, and what is not his own says so", string.Join("; ", wrong.Take(5)));
                EngineReal.ShowLayout = true;
                int stand = 0; var silent = new List<string>();
                foreach (var s in CarCatalog.All)
                {
                    var def = Paint.DefFor(s);
                    if (def == null) continue;
                    if (EngineReal.LikenessOf(s, EngineLibrary.Choose(s, CarParts.PartsDef(def) ?? def)) != EngineReal.Likeness.Layout) continue;
                    var v = PictureOf.For(Inspection.Comp.Engine, "", s, def, false, out _, out string note);
                    if (v != CarViewer.InspectView.None) stand++;
                    if (note == null || !note.StartsWith("STAND-IN: ")) silent.Add(s.id);
                }
                Check(stand > 100 && silent.Count == 0, "with the LAB row on, a stand-in is called one", stand + " cars; " + string.Join(" ", silent.Take(4)));
                EngineReal.ShowLayout = false;

                // ---- every part has its words, every engine piece it names is in a model ----
                var have = new HashSet<string>();
                foreach (var key in EngineReal.Engines.Concat(EngineReal.Kits))
                {
                    var d = CarEngineBay.EngineAssets.Get(key);
                    Check(d != null && !d.standIn, key + " is there and is a finished model");
                    if (d != null) foreach (var p in d.pieces) have.Add(p.name);
                }
                var gear = Resources.Load<GameObject>("RunningGearHD/fastback_96");
                if (gear != null) foreach (var f in gear.GetComponentsInChildren<MeshFilter>(true)) have.Add(f.name);
                bool Is(string p) => p.EndsWith("*") ? have.Any(h => h.StartsWith(p.TrimEnd('*'))) : have.Contains(p);
                var bare = new List<string>(); var none = new List<string>();
                foreach (var c in Inspection.Order)
                    foreach (var sub in Inspection.SubsOf(c))
                    {
                        if (c == Inspection.Comp.Body && sub.key != "exhaust") continue;      // (the whole car: nothing to light)
                        if (!PictureOf.Parts.TryGetValue(sub.key, out var p)) { bare.Add(sub.key); continue; }
                        foreach (var q in p.pieces) if (!q.StartsWith("+") && !Is(q)) none.Add(sub.key + ": " + q);
                        Check(p.words.Length <= 38, sub.key + ": its words fit the picture's foot", p.words);
                    }
                Check(bare.Count == 0, "every part of the inspection has a picture and its words", string.Join(" ", bare));
                foreach (var q in PictureOf.Covered)
                {
                    var d = CarEngineBay.EngineAssets.Get(q.Key.Split('/')[0]);
                    foreach (var piece in q.Value.pieces) if (!piece.StartsWith("+") && (d == null || !d.pieces.Any(e => e.name == piece))) none.Add(q.Key + ": " + piece);
                    Check(PictureOf.Parts.ContainsKey(q.Key.Split('/')[1]) && q.Value.words.Length <= 38, q.Key + ": a part of the page, its words fit", q.Value.words);
                }
                Check(none.Count == 0, "every piece a part names is in a model", string.Join(", ", none));
                Check(PictureOf.NotFromAbove.All(k => PictureOf.Parts.ContainsKey(k.Split('/').Last())), "what is not seen from above is a part of the page");
                var eg = CarCatalog.Get("honda_civic_sir_ii__eg___95");
                var cover = PictureOf.For(Inspection.Comp.Engine, "valvecover", eg, Paint.DefFor(eg), false, out string at0, out _);
                var pan = PictureOf.For(Inspection.Comp.Engine, "oilpan", eg, Paint.DefFor(eg), false, out string at1, out _);
                Check(cover == CarViewer.InspectView.Bay && at0 == null && pan == CarViewer.InspectView.Engine && at1 != null,
                      "the valve cover is looked at over the bay, the oil pan on the engine out of the car", at1);

                // ---- the brakes behind a wheel ----
                var set = Resources.Load<GameObject>("RunningGearHD/brakes");
                Check(set != null, "the brake set is there");
                if (set != null)
                {
                    var fs = set.GetComponentsInChildren<MeshFilter>(true);
                    Check(fs.Length == 12 && fs.All(f => f.sharedMesh != null && f.GetComponent<MeshRenderer>().sharedMaterial != null), "hub, caliper and knuckle at four corners, each with its mesh and its material", fs.Length);
                    float r = fs.Where(f => f.name.StartsWith("RG_Hub_F")).Max(f => f.sharedMesh.bounds.extents.y);
                    Check(r > 0.12f && r < 0.16f, "the disc is an inch or two smaller than the rim it stands in", r);
                }

                // ---- what a page holds is named where it is let go ----
                Check(PictureOf.For(Inspection.Comp.Suspension, "struts", CarCatalog.Get("nissan_240sx__96"), Paint.DefFor(CarCatalog.Get("nissan_240sx__96")), true, out _, out _) == CarViewer.InspectView.Under,
                      "a car with running gear is looked at from below");
                Check(PictureOf.For(Inspection.Comp.Suspension, "springs", CarCatalog.Get("nissan_240sx__96"), Paint.DefFor(CarCatalog.Get("nissan_240sx__96")), true, out _, out _, true) == CarViewer.InspectView.Wheels,
                      "...its springs through the arch when the wheels are off");
                // (the disc is on the shell's own wall: no second one is set in front of it)
                Check(new[] { "civic_eg", "coupe_88", "rally_coupe_98" }.All(k => CarViewer.OwnBrakes(CarModelLibrary.Load(k))) && !CarViewer.OwnBrakes(CarModelLibrary.Load("gtr_99")), "three shells keep their own discs, a bare one gets the set");
                Check(PictureOf.For(Inspection.Comp.Suspension, "struts", CarCatalog.Get("nissan_skyline_gt_r__r34___99"), Paint.DefFor(CarCatalog.Get("nissan_skyline_gt_r__r34___99")), false, out _, out string why) == CarViewer.InspectView.None && !string.IsNullOrEmpty(why),
                      "one without keeps the drawing, and the page says why", why);
            }
            finally { EngineReal.On = real; EngineReal.ShowLayout = layout; }
        }
    }
}
