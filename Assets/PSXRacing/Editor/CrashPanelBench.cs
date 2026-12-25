using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE PANELS (DAMAGE-1224): a pop-up car with every panel cut out of its own body (tools/carmodels/test/cut_standin.mjs,
    /// key <see cref="CarModelBaker.CutKey"/>, never in the catalog). Shut, open, lamps down and up; then struck: which
    /// panel holds, hangs or is gone, seen from the four corners; then repaired. PSX_CB_OUT = the pictures; the report is
    /// PSXRacing_crashbench.txt.
    /// </summary>
    public static partial class CrashBench
    {
        public static void Panels()
        {
            log = new StringBuilder();
            string root = Directory.GetParent(Application.dataPath).FullName;
            string outDir = Env("PSX_CB_OUT", Path.Combine(root, "Screenshots", "crashpanels"));
            Directory.CreateDirectory(outDir);
            int fails = 0;
            void Say(bool ok, string s) { if (!ok) fails++; L((ok ? "  ok   " : "  FAIL ") + s); }
            bool keep = CrashShape.On, keepParts = CarParts.On;
            try
            {
                string key = CarModelBaker.CutKey, dir = "Assets/PSXRacing/Art/Car/Models/" + key;
                if (!File.Exists(dir + "/" + key + "_parts.json")) { Say(false, key + " is not exported (node tools/carmodels/test/cut_standin.mjs, then export_models.mjs " + key + ")"); return; }
                foreach (var f in Directory.GetFiles(dir, "*.obj"))
                {
                    var im = AssetImporter.GetAtPath(f.Replace('\\', '/')) as ModelImporter;
                    if (im != null && !im.isReadable) { im.isReadable = true; im.SaveAndReimport(); }
                }
                CarModelBaker.BakeTestCars(key);
                var def = CarModelBaker.LoadTestCar(key);
                if (def == null) { Say(false, key + " did not bake"); return; }
                Say(def.HasParts && def.openingParts.Length == 4 && def.HasLoose && def.looseParts.Length == 4 && def.bodyOpenMesh != null && def.bodyOpenUpMesh != null && def.lampsUpMesh != null,
                    $"baked from the converter's files: opens {string.Join(", ", def.openingParts.Select(p => p.name))}; loose {string.Join(", ", (def.looseParts ?? new CarModelDef.OpeningPart[0]).Select(p => p.name))}; an open body for each lamp state; covers {def.coverMesh != null}/{def.coverOpenMesh != null}/{def.coverUpMesh != null}/{def.coverOpenUpMesh != null}");

                Random.InitState(1999);
                LifeSimManager.UseScratchSave("crashpanels");
                TitleScreen.Skip = true;
                LifeSimManager.StartNewGame("CRASH", 25, LifeRules.DefaultJobIndex);
                var st = LifeSimManager.State;
                LifeRules.SeedFallbackCar(st);
                var vdef = TrackCatalog.All.FirstOrDefault(d => d.id == Env("PSX_CB_VENUE", "BeechGap"));
                if (vdef == null || !PSXScreenshotTool.Open(vdef, out var cam, out var player)) { Say(false, "venue"); return; }
                PCLook.On(log);
                foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)) c.enabled = false;
                TimeOfDay.Apply(TimeOfDay.Noon, GameObject.Find("Sun")?.GetComponent<Light>());
                var globals = Object.FindFirstObjectByType<PSXGlobals>();
                if (globals != null) globals.Apply();
                var t = player.transform;
                foreach (var o in Object.FindObjectsByType<CarController>(FindObjectsSortMode.None))
                    if (o != null && o.gameObject != player && (o.transform.position - t.position).magnitude < 40f) o.gameObject.SetActive(false);
                var body = player.GetComponent<CarBody>();
                var box = player.GetComponent<BoxCollider>();
                var car = player.GetComponent<CarController>();
                ChaseCamera.PreviewView(ChaseCamera.View.Chase);
                var ci = player.GetComponentInChildren<CockpitInterior>(true);
                if (ci != null) ci.Show(false, false);
                cam.nearClipPlane = 0.05f;
                CrashShape.On = true;
                CarParts.On = true;

                var spec = CarCatalog.All.FirstOrDefault(x => CarModelLibrary.KeyFor(x) == "fastback_96") ?? CarCatalog.All[0];
                var owned = CarMarket.MakeOwnedCar(st, spec, 92, 60000f, spec.price);
                owned.id = "cb_" + key;
                st.cars.Add(owned);
                body.Apply(def, 0);
                Physics.SyncTransforms();
                var lights = player.GetComponent<CarLights>();
                lights.shellDef = def;
                lights.PreviewBuild(false);
                var f0 = body.bodyFilter;
                var radii = new float[4];
                for (int i = 0; i < 4; i++) radii[i] = car.WheelRadiusOf(i);
                var sh = DamageModel.Shell.FromDef(def);
                sh.half = box.size * 0.5f;
                void Dress() => DamageView.Dress(t, body.bodyRenderer, box.center, box.size, owned, def, body.LengthScale, body.wheelRenderers, radii);
                void Picture(string name, params string[] views)
                {
                    foreach (var view in views)
                    {
                        float x = view.EndsWith("R") ? 1f : -1f, z = view.StartsWith("F") ? 1f : -1f;
                        Vector3 g = new Vector3(0f, box.center.y - def.colliderCenter.y, 0f);
                        Vector3 eye = t.TransformPoint(new Vector3(x * 3.1f, 1.45f, z * 4.6f) + g), at = t.TransformPoint(new Vector3(0f, 0.55f, z * 0.35f) + g);
                        cam.fieldOfView = 34f;
                        cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(at - eye, Vector3.up));
                        PCLook.Trees(cam);
                        var tex = PCLook.Shot(cam, W, H);
                        File.WriteAllBytes(Path.Combine(outDir, name + "_" + view + ".png"), tex.EncodeToPNG());
                        Object.DestroyImmediate(tex);
                    }
                }
                string Names(int mask) => mask == 0 ? "none" : string.Join(", ", def.openingParts.Concat(def.looseParts).Where(p => (CarParts.BitOf(p.name) & mask) != 0).Select(p => p.name));
                bool Wears(Mesh m) => CrashBody.Wears(f0) == m && CrashBody.Rest(f0.sharedMesh) == m;
                Mesh Cover() { var c = f0.transform.Find(CarCovers.ChildName); return c != null && c.gameObject.activeSelf ? CrashBody.Rest(c.GetComponent<MeshFilter>().sharedMesh) : null; }

                // ---- shut, lamps down and up
                Dress();
                Say(Wears(def.bodyMesh) && CarParts.Find(f0) == null, "whole and shut: the one closed body, no panel component");
                Picture("a_shut_down", "FL");
                lights.PreviewBuild(true);
                Say(Wears(def.lampsUpMesh) && Cover() == def.coverUpMesh, "lamps on: the closed body with the lamps up, its covers");
                Picture("b_shut_up", "FL");
                lights.PreviewBuild(false);
                // ---- every part open, lamps down and up
                CarParts.Set(f0, def, CarParts.All, true);
                Say(Wears(def.bodyOpenMesh) && Cover() == def.coverOpenMesh, "all open, lamps down: the open body, its covers");
                Picture("c_open_down", "FL", "RR");
                lights.PreviewBuild(true);
                var open = CarParts.Find(f0);
                Say(open != null && open.OpenNow == CarParts.All - CarParts.DoorRL - CarParts.DoorRR && Wears(def.bodyOpenUpMesh) && Cover() == def.coverOpenUpMesh, "lamps on with everything open: the open body with the lamps up, its covers, the parts stay open");
                Picture("d_open_up", "FL", "FR");
                CarParts.Set(f0, def, 0, true);
                Say(Wears(def.lampsUpMesh) && CarParts.Find(f0) == null, "shut with the lamps on: the closed body with the lamps up");
                lights.PreviewBuild(false);
                Say(Wears(def.bodyMesh), "lamps off: the plain closed body");

                // ---- struck
                foreach (var c in Cases(sh))
                {
                    Wipe(owned);
                    StrikeCase(st, owned, sh, c);
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    Dress();
                    double ms = sw.Elapsed.TotalMilliseconds;
                    var cp = CarParts.Find(f0);
                    int hang = cp != null ? cp.Hanging : 0, off = cp != null ? cp.Gone : 0;
                    L($"    {c.id}: hanging {Names(hang)}; gone {Names(off)}; the whole call {ms:0} ms (editor, everything on the main thread)");
                    if (c.id == "light") Say(cp == null || (hang | off) == 0, "light: nothing comes loose");
                    if (c.id == "heavy") Say((off & CarParts.BumperF) != 0, "heavy on the nose: the front bumper is gone");
                    if (c.id == "side") Say(((hang | off) & CarParts.DoorL) != 0 && ((hang | off) & CarParts.DoorR) == 0, "a car in the left door: that door lets go, the other holds");
                    if (c.id == "rear") Say(((hang | off) & CarParts.BumperR) != 0 && ((hang | off) & CarParts.BumperF) == 0, "the tail: the rear bumper lets go, the front one holds");
                    if (cp != null) Say(CrashBody.Rest(f0.sharedMesh) == def.bodyOpenMesh && CrashBody.Rest(f0.sharedMesh) != f0.sharedMesh, c.id + ": the open body, and it is bent");
                    Picture("s_" + c.id, c.id == "rear" ? new[] { "RL", "RR" } : c.id == "medium" || c.id == "heavy" ? new[] { "FL", "FR", "RL" } : new[] { "FL" });
                    if (c.id == "medium")
                    {
                        lights.PreviewBuild(true);
                        Say(CrashBody.Rest(f0.sharedMesh) == (cp != null ? def.bodyOpenUpMesh : def.lampsUpMesh) && CrashBody.Rest(f0.sharedMesh) != f0.sharedMesh, "medium, then the lamps on: the lamps come up and the dents stay");
                        Picture("t_medium_up", "FL");
                        lights.PreviewBuild(false);
                    }
                }
                Wipe(owned); Dress();
                Say(Wears(def.bodyMesh) && CarParts.Find(f0) == null && f0.transform.Find("CarParts") == null, "repaired: the one closed body, every panel back");
                Picture("z_repaired", "FL");
            }
            catch (System.Exception e) { fails++; L("FAIL " + e); }
            finally
            {
                CrashShape.On = keep; CarParts.On = keepParts;
                L(fails == 0 ? "CRASH PANELS: ALL HOLD." : fails + " FAILURE(S).");
                File.WriteAllText(Path.Combine(outDir, "PSXRacing_crashbench.txt"), log.ToString());
                LifeSimManager.UseCareerSave();
                TitleScreen.Skip = false;
            }
        }
    }
}
