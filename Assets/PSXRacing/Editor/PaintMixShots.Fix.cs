using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor.SceneManagement;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// carfix145's pictures (owner, 12-26, PC145). CF_TAG names the folder (before | after), CF_PARTS what is drawn:
    ///   rim    "a white line of paint around the third brake light on the 180sx Type x after changing paint from white to red":
    ///          his car from his angle in the road, the sheet's colour and the mix (CF_RIM: shell:RRGGBB[:front], a comma list).
    ///   plate  "Car had serious damage and license plate is floating in space": a car of a COPY of his save (CF_SAVE) on MY CARS
    ///          and the other pages, turned as his picture has it (CF_YAW), and with the trunk open.
    ///   hits   the same row at 20, 35 and 55 mph on other tails (CF_TAILS, shells): how far the plate stands off the bent skin.
    /// Writes Screenshots/carfix/&lt;tag&gt;/*.png + carfix.txt. Batch, silent, no play mode.
    /// </summary>
    public static partial class PaintMixShots
    {
        public static void Fix()
        {
            outDir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "carfix", Env("CF_TAG", "after"));
            Directory.CreateDirectory(outDir); log.Clear();
            // (a box whose code was swapped can come up with scripts that have no class: every page is empty then)
            int all = 0, linked = 0; foreach (var g in UnityEditor.AssetDatabase.FindAssets("t:MonoScript", new[] { "Assets/PSXRacing/Scripts" })) { all++; var ms = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEditor.MonoScript>(UnityEditor.AssetDatabase.GUIDToAssetPath(g)); if (ms != null && ms.GetClass() != null) linked++; }
            Line($"scripts {all}, with a class {linked}");
            if (linked == 0) { UnityEditor.AssetDatabase.ImportAsset("Assets/PSXRacing/Scripts", UnityEditor.ImportAssetOptions.ImportRecursive | UnityEditor.ImportAssetOptions.ForceUpdate | UnityEditor.ImportAssetOptions.ForceSynchronousImport); Line("imported again: START THE EDITOR ONCE MORE"); UnityEditor.EditorApplication.Exit(3); return; }
            int keepW = CarDotsShots.W, keepH = CarDotsShots.H;
            foreach (var part in Env("CF_PARTS", "rim,plate,hits").Split(','))
                try
                {
                    if (part == "rim") Road(false, "rim");
                    else if (part == "plate" || part == "hits") Plates(part == "hits");
                    else if (part == "test") { LifeSimSelfTest.RunPaintMix(out string text); Line(text); LifeSimSelfTest.RunCarParts(); Line(File.ReadAllText(Path.Combine(Application.dataPath, "../PSXRacing_selftest_carparts.txt"))); }
                    Line("-- " + part + " done");
                }
                catch (System.Exception e) { Line("EXCEPTION in " + part + ": " + e); }
                finally { PaintMix.ForceBase = null; LifeHomePreview.afterStart = null; LeaveAssets(part); }
            CarDotsShots.W = keepW; CarDotsShots.H = keepH;
            Line("CARFIX DONE");
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(0);
        }

        static void Rims(CarBody body, CarController player)
        {
            Hour(TimeOfDay.Noon); PaintMix.ForceBase = null; PaintMix.Forget();
            foreach (var item in Env("CF_RIM", "fastback_96:A41107,fastback_96:101214,liftback_95:101214,gt_hardtop_73:101214,rx7_fd_99:101214,civic_eg:101214,pony_fastback_69:101214,coupe_99:101214,longnose_71:101214,sedan_98:101214,fastback_96:A41107:front,rx7_fd_99:101214:front,liftback_95:101214:front,fastback_96:A41107:low").Split(','))
            {
                var p = item.Split(':'); var def = CarModelLibrary.Load(p[0]); ColorUtility.TryParseHtmlString("#" + p[1], out var col);
                if (def == null || def.key != p[0] || !PaintMix.Can(def)) { Line("rim: " + item + " NOT DRAWN"); continue; }
                bool front = p.Contains("front"), low = p.Contains("low"), side = p.Contains("side");
                Hour(low ? TimeOfDay.Dusk : TimeOfDay.Afternoon);
                // the sun behind the camera and a little to its right, as in his picture: the end that is looked at is lit
                var was = player.transform.rotation; var l = Vector3.ProjectOnPlane(sun.transform.forward, Vector3.up); if (l.sqrMagnitude > 1e-4f) player.transform.rotation = Quaternion.LookRotation(front ? -l : l) * Quaternion.Euler(0f, side ? -65f : 25f, 0f);
                body.Apply(def, PaintMix.Code(col)); PSXTexDecode.StampTree(player.gameObject);
                CarDotsShots.W = 1600; CarDotsShots.H = 1200; Physics.SyncTransforms();
                var b = body.bodyFilter.GetComponent<Renderer>().bounds; var car = player.transform;
                float half = Mathf.Max(b.size.x, b.size.z) * 0.5f; var way = front ? car.forward : -car.forward;
                Vector3 end = new Vector3(b.center.x, b.min.y, b.center.z) + way * half;
                Vector3 eye = end + way * 1.7f + Vector3.up * 1.95f + (front ? car.right * 0.9f : Vector3.zero), at = end + Vector3.up * 0.75f - way * 0.25f;
                if (side) { end = new Vector3(b.center.x, b.min.y, b.center.z) + car.forward * 1.1f + car.right * 0.8f; eye = end + car.right * 2.1f + car.forward * 0.7f + Vector3.up * 1.1f; at = end + Vector3.up * 0.55f; }
                cam.fieldOfView = 33f; cam.aspect = 4f / 3f; cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(at - eye));
                PaintGloss.WriteAll(car, 1f); CarReflections.CaptureNow(car, cam);
                Save(CarDotsShots.Render(cam, output, true), "rim_" + item.Replace(':', '_'), false);
                var m = body.bodyFilter.GetComponent<Renderer>().sharedMaterial; var t = m.GetTexture("_CarMatMask");
                Line($"rim: {item} mask {(t != null ? t.name + " " + t.width + "x" + t.height + " mips " + t.mipmapCount + " " + t.filterMode : "NONE")}, HD sheet {m.IsKeywordEnabled("PSX_CAR_HD")}, mix {m.IsKeywordEnabled(PaintMix.Keyword)}");
                player.transform.rotation = was;
            }
            CarReflections.Off();
        }

        static readonly (string name, int w, int h)[] Wide = { ("16x9", 1920, 1080) };

        static void Plates(bool hits)
        {
            LifeSimManager.UseScratchSave("carfix");
            try
            {
                PlayerPrefs.SetString(LifeSimManager.SaveKey, File.ReadAllText(Env("CF_SAVE", "")));
                var s = LifeSimManager.State; string id = Env("CF_CAR", "toyota_corolla_levin_gt_apex__ae86___83#153432"); var his = s.FindCar(id);
                Line($"plate: the copy of his save has {s.cars.Count} cars; {(his != null ? his.displayName + ", plate " + his.plate + ", rows " + string.Join(", ", his.faults.Select(f => f.id + " " + f.causeNote)) : "HIS CAR IS NOT IN IT")}");
                if (his == null) return;
                float yaw = float.Parse(Env("CF_YAW", "60"), System.Globalization.CultureInfo.InvariantCulture);
                if (!hits)
                {
                    {   // the test of the test: the same car whole
                        var whole = JsonUtility.FromJson<OwnedCar>(JsonUtility.ToJson(his)); whole.id = "cf#whole"; whole.faults.Clear(); whole.history.Clear(); s.cars.Add(whole);
                        Page("whole_mycars", "garage", whole, yaw, false, ("garageShowId", whole.id)); s.cars.Remove(whole);
                    }
                    foreach (var a in Env("CF_YAWS", "60,20").Split(',')) Page("his_mycars_" + a, "garage", his, float.Parse(a, System.Globalization.CultureInfo.InvariantCulture), false, ("garageShowId", his.id));
                    foreach (var tab in new[] { "carmenu", "specs", "service", "plate", "paint" }) Page("his_" + tab, tab, his, yaw, false);
                    return;
                }
                int n = 0;
                foreach (var k in CarModelLibrary.RacerKeys.Concat(CarModelLibrary.KeptKeys)) { var q = CarModelLibrary.Load(k); if (q != null && q.key == k && (q.HasLoose || q.HasParts)) Line($"hits: {k} has loose panels: {(q.looseParts != null ? string.Join(" ", q.looseParts.Select(o => o.name)) : "")} | opening ones: {(q.openingParts != null ? string.Join(" ", q.openingParts.Select(o => o.name)) : "")}"); }
                foreach (var key in Env("CF_TAILS", "sedan_98,fastback_96,roadster_na_popup,coupe_97,civic_eg").Split(','))
                    foreach (var mph in Env("CF_MPH", "20,35,55").Split(','))
                    {
                        var spec = CarCatalog.All.FirstOrDefault(c => c != null && CarModelLibrary.KeyFor(c) == key); if (spec == null) { Line("hits: no car on shell " + key); break; }
                        var car = JsonUtility.FromJson<OwnedCar>(JsonUtility.ToJson(his)); car.id = "cf#" + n++; car.specId = spec.id; car.displayName = spec.id; car.plate = "CF-" + mph;
                        car.faults.RemoveAll(f => f.id != "panel_look"); float v = float.Parse(mph) * 0.44704f;
                        // the shape the drive writes for a wall at that speed, square on, a little to the right (his own blow was a pole's: 24 cm wide)
                        var hit = car.history.FindLast(e => e.dents != null && e.dents.Count > 0); car.history.RemoveAll(e => e != hit); hit.hitId = 7100 + n; hit.dv = v;
                        var d = hit.dents[0]; hit.dents.Clear(); float half = CarModelLibrary.Load(key).colliderSize.z * 0.5f;
                        hit.dents.Add(new Dent { p = new Vector3(0.25f, d.p.y, -half), d = Vector3.forward, a = 0.65f, b = 0.40f, depth = DentRules.Depth(DamageModel.ZRear, v, false, false), seed = 1.7f, tint = d.tint });
                        foreach (var f in car.faults) { f.mag = v; f.hitMps = v; f.hitId = hit.hitId; }
                        if (v <= 0f) { car.faults.Clear(); car.history.Clear(); }      // (the test of the test: the same car whole)
                        Line($"hits: {spec.id} at {mph} mph: {hit.dents[0].depth * 100f:0} cm deep");
                        s.cars.Add(car);
                        Page($"hit_{key}_{mph}", "garage", car, 40f, false, ("garageShowId", car.id));
                        if (key != CarPartsStandIn.Key) continue;
                        // (no car of the game has a trunk that opens yet: the opening code's own stand-in lid)
                        bool on = CarParts.On; CarParts.On = true; CarPartsStandIn.Override = 1;
                        try { Page($"hit_{key}_{mph}_trunk", "garage", car, 25f, true, ("garageShowId", car.id)); } finally { CarParts.On = on; CarPartsStandIn.Override = -1; }
                        s.cars.Remove(car);
                    }
            }
            finally { LifeSimManager.DeleteSave(); LifeSimManager.UseCareerSave(); }
        }

        /// <summary>One page with the car turned to <paramref name="yaw"/>, and where its plate stands against the skin that is drawn.</summary>
        static void Page(string name, string tab, OwnedCar car, float yaw, bool trunk, params (string, object)[] fields)
        {
            LifeHomePreview.afterStart = (screen, w) =>
            {
                foreach (var v in Object.FindObjectsByType<CarViewer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (!v.Visible) continue;
                    typeof(CarViewer).GetField("yaw", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(v, yaw);
                    var body = (MeshFilter)typeof(CarViewer).GetField("bodyFilter", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(v);
                    if (trunk) Line($"{name}: opens its trunk: {CarParts.Set(body, v.Shown, CarParts.Trunk, true) != null}");
                    v.RenderNow(); Canvas.ForceUpdateCanvases();
                    Line($"{name}: {Stand(v, body)}");
                }
            };
            LifeHomePreview.Shoot(outDir, name, tab, garageCar: car.id, sizes: Wide, fields: fields.Length > 0 ? fields : null);
        }

        /// <summary>The plate's face against every triangle drawn of the car (its body and its loose panels): 5 x 3 rays from the plate towards
        /// the car, along the plate's own normal, from 30 cm outside it. A plate on its skin has the skin 0 to a few cm behind it, everywhere.</summary>
        static string Stand(CarViewer v, MeshFilter body)
        {
            var quad = v.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "PlateFace");
            if (quad == null) return "NO PLATE";
            if (!quad.gameObject.activeInHierarchy || !quad.GetComponent<MeshRenderer>().enabled) return "the plate is not drawn (" + quad.parent.name + ")";
            var tri = new List<Vector3>();
            foreach (var f in body.GetComponentsInChildren<MeshFilter>(false))
            {
                if (f.sharedMesh == null || f.name.StartsWith("Plate") || f.GetComponent<MeshRenderer>() is not { enabled: true }) continue;
                var p = f.sharedMesh.vertices; for (int i = 0; i < p.Length; i++) p[i] = f.transform.TransformPoint(p[i]);
                foreach (int i in f.sharedMesh.triangles) tri.Add(p[i]);
            }
            var mb = quad.GetComponent<MeshFilter>().sharedMesh; var n0 = mb.normals.Length > 0 ? mb.normals[0] : Vector3.back; Vector3 n = quad.TransformDirection(n0).normalized;
            float lo = 9f, hi = -9f, sum = 0f; int hit = 0, all = 0; var b = mb.bounds;
            for (int x = -2; x <= 2; x++) for (int y = -1; y <= 1; y++)
            {
                var at = quad.TransformPoint(b.center + new Vector3(b.extents.x * x * 0.45f, b.extents.y * y * 0.85f, 0f)); all++;
                float best = 9f; var ray = new Ray(at + n * 0.3f, -n);
                for (int i = 0; i + 2 < tri.Count; i += 3)
                {
                    Vector3 e1 = tri[i + 1] - tri[i], e2 = tri[i + 2] - tri[i], q = Vector3.Cross(ray.direction, e2); float d = Vector3.Dot(e1, q); if (Mathf.Abs(d) < 1e-9f) continue;
                    Vector3 s = ray.origin - tri[i]; float u = Vector3.Dot(s, q) / d; if (u < 0f || u > 1f) continue;
                    Vector3 r = Vector3.Cross(s, e1); float w = Vector3.Dot(ray.direction, r) / d; if (w < 0f || u + w > 1f) continue;
                    float t = Vector3.Dot(e2, r) / d; if (t > 0f && t < best) best = t;
                }
                if (best > 1.3f) continue;
                best -= 0.3f; hit++; sum += best; lo = Mathf.Min(lo, best); hi = Mathf.Max(hi, best);
            }
            return $"plate on {quad.parent.name}: the skin is {(hit > 0 ? $"{lo * 100f:0.0} to {hi * 100f:0.0} cm behind its face, {sum / hit * 100f:0.0} on average" : "nowhere")} ({hit} of {all} points have skin behind them)";
        }
    }
}
