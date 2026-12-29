using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PSXRacing.OnFoot;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// engines147's pictures and measures: the hood open, the stand-in and the finished engine from the same eye, 1.62 m over the floor,
    /// in the walk-in garage and on the seller's drive at noon; and the shut hood over every point of the engine and its kit.
    ///   PSX_ENG_CASES  name:shell:catalog id or -:forced engine or -   (a comma list)
    ///   PSX_ENG_PLACES garage,drive    Writes Screenshots/engines147/*.png + engines147.txt. Batch, silent, no play mode.
    /// </summary>
    public static class EngineRealShots
    {
        const int W = 1600, H = 1000;
        static string outDir;
        static readonly StringBuilder log = new StringBuilder();
        static string Env(string k, string d) { var v = Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }
        static void Line(string s) { log.AppendLine(s); File.WriteAllText(Path.Combine(outDir, "engines147.txt"), log.ToString()); }

        /// <summary>One editor start for what PSX_ENG_DO names, in this order: bake, test, shots.</summary>
        public static void All()
        {
            var what = Env("PSX_ENG_DO", "bake,test,shots").Split(',');
            if (what.Contains("bake")) EngineRealBaker.Bake();
            // (for a picture only, in a sandbox: a shell another branch has converted)
            string shells = Env("PSX_ENG_SHELLS", "");
            if (shells != "") { CarModelBaker.BakeKeys(shells.Split(',')); File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_engine_shells.txt"), string.Join("\n", CarModelBaker.LastLog)); }
            if (what.Contains("test")) try { LifeSimSelfTest.RunCarParts(); } catch (Exception e) { Debug.LogException(e); }
            if (what.Contains("lab")) try { LifeSimSelfTest.RunLab(); } catch (Exception e) { Debug.LogException(e); }
            if (what.Contains("measure")) Measure();
            if (what.Contains("crush"))
            {
                var l = new StringBuilder(); var go = new GameObject("EC_Test"); int fails = 0;
                try { EngineCrush.Test(go.transform, (ok, w, d) => { if (!ok) fails++; l.AppendLine((ok ? "  ok   " : "  FAIL ") + w + (d != "" ? " (" + d + ")" : "")); }, t => l.AppendLine(t)); } catch (Exception e) { l.AppendLine("EXCEPTION " + e); }
                l.AppendLine(fails == 0 ? "CRUSH OK" : "CRUSH FAILED " + fails);
                UnityEngine.Object.DestroyImmediate(go); File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_enginecrush.txt"), l.ToString());
            }
            if (what.Contains("panels"))
            {
                var l = new StringBuilder(); var go = new GameObject("PL_Test"); int fails = 0;
                try { PanelLook.Test(go.transform, (ok, w, d) => { if (!ok) fails++; l.AppendLine((ok ? "  ok   " : "  FAIL ") + w + (d != "" ? " (" + d + ")" : "")); }, t => l.AppendLine(t)); } catch (Exception e) { fails++; l.AppendLine("EXCEPTION " + e); }
                l.AppendLine(fails == 0 ? "PANELS OK" : "PANELS FAILED " + fails);
                UnityEngine.Object.DestroyImmediate(go); File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_panellook.txt"), l.ToString());
            }
            if (what.Contains("cabintest"))
            {
                var l = new StringBuilder(); var go = new GameObject("CC_Test"); int fails = 0;
                try { CabinCheck.Test(go.transform, (ok, w, d) => { if (!ok) fails++; l.AppendLine((ok ? "  ok   " : "  FAIL ") + w + (d != "" ? " (" + d + ")" : "")); }, t => l.AppendLine(t)); } catch (Exception e) { fails++; l.AppendLine("EXCEPTION " + e); }
                l.AppendLine(fails == 0 ? "CABIN OK" : "CABIN FAILED " + fails);
                UnityEngine.Object.DestroyImmediate(go); File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_cabin.txt"), l.ToString());
            }
            if (what.Contains("cabinshots")) Cabins();
            if (what.Contains("look")) Looks();
            if (what.Contains("scuff")) Scuffs();
            if (what.Contains("wreck")) Wrecks();
            if (what.Contains("shots")) Run(); else if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        public static void Run()
        {
            outDir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "engines147" + Env("PSX_ENG_TAG", ""));
            Directory.CreateDirectory(outDir); log.Clear();
            bool keep = EngineReal.On, parts = CarParts.On; int code = 0;
            int kw = CarDotsShots.W, kh = CarDotsShots.H; CarDotsShots.W = W; CarDotsShots.H = H;
            try
            {
                CarParts.On = true;
                var bare = CarModelLibrary.RacerKeys.Concat(CarModelLibrary.KeptKeys).Distinct().Select(k => CarModelLibrary.Load(k)).Where(d => d != null && d.hasEngineMount).ToList();
                Line("shells with an engine mount: " + string.Join(", ", bare.Select(d => d.key)));
                foreach (var d in bare)
                    foreach (var c in CarCatalog.All.Where(c => CarModelLibrary.KeyFor(c) == d.key)) { var ch = EngineLibrary.Choose(c, d); Line($"  {d.key}: {c.id} {c.eType} {c.asp} {c.drv} -> {ch.key} {ch.layout}, turbos {ch.turbos}"); }
                foreach (var place in Env("PSX_ENG_PLACES", "garage,drive").Split(','))
                    foreach (var one in Env("PSX_ENG_CASES", "typex:fastback_96:-:-,six:fastback_96:-:ENG_I6").Split(','))
                        try { Case(place, one.Split(':')); } catch (Exception e) { Line("EXCEPTION " + place + " " + one + ": " + e); code = 2; }
            }
            catch (Exception e) { Line("EXCEPTION " + e); code = 2; }
            finally { EngineReal.On = keep; CarParts.On = parts; CarDotsShots.W = kw; CarDotsShots.H = kh; }
            Line("DONE");
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>147b's pictures on the drive: PSX_ENG_WRECKS = name:shell:catalog id or -:forced engine or -:where:mph:- or hood (torn off).</summary>
        static void Wrecks()
        {
            outDir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "engines147" + Env("PSX_ENG_TAG", "b"));
            Directory.CreateDirectory(outDir); log.Clear();
            bool keep = EngineReal.On, parts = CarParts.On, crash = CrashShape.On; int kw = CarDotsShots.W, kh = CarDotsShots.H; CarDotsShots.W = W; CarDotsShots.H = H;
            EngineReal.On = CarParts.On = CrashShape.On = true;
            foreach (var one in Env("PSX_ENG_WRECKS", "civic35:civic_eg:-:-:straight:35:-,civic45:civic_eg:-:-:straight:45:-").Split(','))
                try
                {
                    var c = one.Split(':');
                    if (!Place(Env("PSX_ENG_PLACES", "drive"))) break;
                    var def = CarModelLibrary.Load(c[1]); var spec = c[2] != "-" ? CarCatalog.Get(c[2]) : CarCatalog.All.FirstOrDefault(s => CarModelLibrary.KeyFor(s) == c[1]);
                    if (c[3] != "-") { EngineLibrary.Table[def.key] = new EngineLibrary.Row { key = c[3] }; if (spec != null) EngineLibrary.Table[spec.id] = EngineLibrary.Table[def.key]; }
                    var shell = CarShell.Spawn(spot, def, 0, out _, solid: false); PSXTexDecode.StampTree(shell.gameObject);
                    var mf = shell.Find("Body").GetComponent<MeshFilter>(); var fit = CarModelLibrary.Fit(def, CarModelLibrary.SpecGeometry.WidthOnly(0));
                    var bay = CarEngineBay.Preload(mf, def, spec);
                    if (c[4] != "none") CrashBody.Apply(mf, EngineCrush.ToBox(shell, mf, def, fit), new List<Dent> { EngineCrush.At(def, fit, c[4], float.Parse(c[5])).dent }, true, true, def);
                    if (c[6] == "hood") EngineCrush.TearOff(mf, def, CarParts.Hood); else if (c[6] == "open") CarParts.Set(mf, def, CarParts.Hood, instant: true);
                    bay = CarEngineBay.Of(mf); PSXTexDecode.StampTree(shell.gameObject);
                    EngineReal.Dress(CarEngineBay.EngineAssets.Get(bay.EngineAsset)); EngineReal.Dress(CarEngineBay.EngineAssets.Get(bay.KitAsset));
                    var cp = CarParts.Find(mf);
                    Line($"{c[0]}: {bay.EngineAsset} + {bay.KitAsset}, drawn {bay.EngineRenderer.enabled}, crushed {bay.CrushedNow}, the engine back {CarEngineBay.CrushSlid * 100f:0.0} cm, the farthest point {CarEngineBay.CrushMost * 100f:0} cm; hanging {(cp != null ? cp.Hanging : 0)}, gone {(cp != null ? cp.Gone : 0)}");
                    Vector3 f = shell.forward, r = shell.right; var b = mf.GetComponent<Renderer>().bounds; float floor = shell.position.y, nose = def.colliderSize.z * 0.5f;
                    var o = new Vector3(shell.position.x, floor, shell.position.z);
                    foreach (var (vn, side, ahead, up, aim, aimUp, fov) in new[] { ("quarter", 2.3f, nose + 2.3f, 1.35f, nose - 0.9f, 0.55f, 34f), ("front", 0f, nose + 3.1f, 1.45f, nose - 0.8f, 0.55f, 34f), ("side", 3.0f, nose - 0.2f, 1.05f, nose - 0.7f, 0.55f, 34f), ("over", 0.5f, nose + 0.45f, 1.7f, nose - 0.75f, 0.55f, 44f) })
                    {
                        var eye = o + f * ahead + r * side + Vector3.up * up;
                        cam.fieldOfView = fov; cam.nearClipPlane = 0.03f; cam.aspect = W / (float)H;
                        cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(o + f * aim + Vector3.up * aimUp - eye));
                        var tex = CarDotsShots.Render(cam, output, true);
                        File.WriteAllBytes(Path.Combine(outDir, $"wreck_{c[0]}_{vn}.png"), tex.EncodeToPNG());
                        UnityEngine.Object.DestroyImmediate(tex);
                    }
                    CarParts.TearDown(mf); CarEngineBay.Release(mf); UnityEngine.Object.DestroyImmediate(shell.gameObject);
                    EngineLibrary.Table.Remove(def.key); if (spec != null) EngineLibrary.Table.Remove(spec.id);
                }
                catch (Exception e) { Line("EXCEPTION " + one + ": " + e); }
            EngineReal.On = keep; CarParts.On = parts; CrashShape.On = crash; CarDotsShots.W = kw; CarDotsShots.H = kh;
            Line("WRECKS DONE");
        }

        /// <summary>147b's other pictures: a car in tired paint with its hood and doors open, the panels before the cure and after it, under the garage's
        /// lamps and outdoors. PSX_ENG_LOOKS = name:shell:paint, comma separated.</summary>
        static void Looks()
        {
            outDir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "engines147" + Env("PSX_ENG_TAG", "b"));
            Directory.CreateDirectory(outDir); log.Clear();
            bool parts = CarParts.On; int kw = CarDotsShots.W, kh = CarDotsShots.H; CarDotsShots.W = W; CarDotsShots.H = H; CarParts.On = true;
            foreach (var place in Env("PSX_ENG_PLACES", "garage,drive").Split(','))
                foreach (var one in Env("PSX_ENG_LOOKS", "civic30:civic_eg:30").Split(','))
                    try
                    {
                        var c = one.Split(':');
                        if (!Place(place)) break;
                        var def = CarModelLibrary.Load(c[1]); var spec = CarCatalog.All.FirstOrDefault(s => CarModelLibrary.KeyFor(s) == c[1]);
                        var shell = CarShell.Spawn(spot, def, 0, out _, solid: false, spec: spec, owned: new LifeSim.OwnedCar { id = "look", specId = spec.id, paint = float.Parse(c[2]) });
                        var mf = shell.Find("Body").GetComponent<MeshFilter>(); CarEngineBay.Preload(mf, def, spec);
                        foreach (bool cured in new[] { false, true })
                        {
                            CarParts.BodysLook = cured;
                            CarParts.TearDown(mf); CarParts.Set(mf, def, CarParts.Hood | (place == "garage" ? CarParts.DoorR : CarParts.DoorL), instant: true); PSXTexDecode.StampTree(shell.gameObject);
                            var bay = CarEngineBay.Of(mf); if (bay != null) { EngineReal.Dress(CarEngineBay.EngineAssets.Get(bay.EngineAsset)); EngineReal.Dress(CarEngineBay.EngineAssets.Get(bay.KitAsset)); }
                            var br = mf.GetComponent<Renderer>();
                            Line($"{place} {c[0]} {(cured ? "after" : "before")}: the body's shine {PanelLook.Gloss(br):0.000}, its panels' {string.Join(", ", CarParts.Find(mf).Renderers.Where(r => r.sharedMaterial == br.sharedMaterial).Select(r => r.name + " " + PanelLook.Gloss(r).ToString("0.000")))}");
                            Vector3 f = shell.forward, r0 = shell.right; float nose = def.colliderSize.z * 0.5f; var o = shell.position;
                            foreach (var (vn, side, ahead, up, aimSide, aim, aimUp, fov) in place == "garage"
                                         ? new[] { ("quarter", 1.35f, nose + 0.45f, 1.62f, 0.35f, 0.4f, 0.75f, 72f), ("door", 2.2f, 1.0f, 1.5f, 0.45f, 0.1f, 0.8f, 72f) }      // (its first bay stands beside a wall)
                                         : new[] { ("quarter", -2.4f, nose + 0.9f, 1.55f, -0.25f, 0.35f, 0.72f, 58f), ("door", -2.7f, 0.9f, 1.35f, -0.4f, 0.2f, 0.75f, 58f) })
                            {
                                var eye = o + f * ahead + r0 * side + Vector3.up * up;
                                cam.fieldOfView = fov; cam.nearClipPlane = 0.03f; cam.aspect = W / (float)H;
                                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(o + f * aim + r0 * aimSide + Vector3.up * aimUp - eye));
                                var tex = CarDotsShots.Render(cam, output, true);
                                File.WriteAllBytes(Path.Combine(outDir, $"look_{c[0]}_{place}_{vn}_{(cured ? "after" : "before")}.png"), tex.EncodeToPNG());
                                UnityEngine.Object.DestroyImmediate(tex);
                                if (!cured || vn != "door") continue;
                                // what the shader takes each place for: red glass, green metal, blue trim, black neither (paint, or nothing at all)
                                Shader.SetGlobalFloat("_PSXPaintDebug", 19f); tex = CarDotsShots.Render(cam, output, false); Shader.SetGlobalFloat("_PSXPaintDebug", 0f);
                                File.WriteAllBytes(Path.Combine(outDir, $"look_{c[0]}_{place}_{vn}_mask.png"), tex.EncodeToPNG());
                                UnityEngine.Object.DestroyImmediate(tex);
                            }
                        }
                        CarParts.TearDown(mf); CarEngineBay.Release(mf); UnityEngine.Object.DestroyImmediate(shell.gameObject);
                    }
                    catch (Exception e) { Line("EXCEPTION " + one + ": " + e); }
            CarParts.BodysLook = true; CarParts.On = parts; CarDotsShots.W = kw; CarDotsShots.H = kh;
            Line("LOOKS DONE");
        }

        /// <summary>A Civic into a yellow wall at 45 mph and along a yellow barrier, in paint as new and in dead paint: the colour that rubbed off, on the
        /// hanging hood and the door beside the body. The dents of a real drive carry it (Dent.tint); here they are given.</summary>
        static void Scuffs()
        {
            outDir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "engines147" + Env("PSX_ENG_TAG", "b"));
            Directory.CreateDirectory(outDir); log.Clear();
            bool parts = CarParts.On, crash = CrashShape.On; int kw = CarDotsShots.W, kh = CarDotsShots.H; CarDotsShots.W = W; CarDotsShots.H = H; CarParts.On = CrashShape.On = true;
            foreach (float paint in new[] { 100f, 3f })
                try
                {
                    if (!Place("drive")) break;
                    var def = CarModelLibrary.Load("civic_eg"); var spec = CarCatalog.All.First(s => CarModelLibrary.KeyFor(s) == "civic_eg");
                    var car = new LifeSim.OwnedCar { id = "scuffs", specId = spec.id, paint = paint };
                    car.faults.Add(new LifeSim.CarFault { id = DamageModel.PanelId, zone1 = DamageModel.ZFront, stage = 3f, hitId = 77 });
                    car.faults.Add(new LifeSim.CarFault { id = DamageModel.PanelId, zone1 = DamageModel.ZSide, stage = 1f, hitId = 78 });
                    var fit = CarModelLibrary.Fit(def, CarModelLibrary.SpecGeometry.Of(spec));
                    var shell = CarShell.Spawn(spot, def, 0, out _, solid: false, spec: spec, owned: car); var mf = shell.Find("Body").GetComponent<MeshFilter>(); CarEngineBay.Preload(mf, def, spec);
                    int yellow = 0x1000000 | 0xE0B020; float half = def.colliderSize.x * fit.sx * 0.5f;
                    var nose = EngineCrush.At(def, fit, "straight", 45f).dent; nose.tint = yellow;
                    var side = new Dent { p = new Vector3(-half, -0.12f, 0.1f), d = Vector3.right, a = 1.5f, b = 0.10f, depth = 0.03f, kind = CrashShape.Groove, seed = 1.7f, tint = yellow };
                    CrashBody.Apply(mf, EngineCrush.ToBox(shell, mf, def, fit), new List<Dent> { nose, side }, true, true, def);
                    CarParts.Find(mf)?.Step(0.016f); CarParts.Find(mf)?.Step(0.016f); PSXTexDecode.StampTree(shell.gameObject);
                    var bay = CarEngineBay.Of(mf); if (bay != null) { EngineReal.Dress(CarEngineBay.EngineAssets.Get(bay.EngineAsset)); EngineReal.Dress(CarEngineBay.EngineAssets.Get(bay.KitAsset)); }
                    var br = mf.GetComponent<Renderer>(); var cp = CarParts.Find(mf); var mb = new MaterialPropertyBlock();
                    string Rub(Renderer r) { r.GetPropertyBlock(mb); var v = mb.GetVector("_PSXDentRub"); return $"{PanelLook.Gloss(r):0.000} / {v.x:0.00} {v.y:0.00} {v.z:0.00}"; }
                    Line($"paint {paint:0}: shine / rubbed colour of the body {Rub(br)}; {(cp == null ? "no panels" : string.Join(", ", cp.Renderers.Where(r => r.sharedMaterial == br.sharedMaterial).Select(r => r.name + " " + Rub(r))))}");
                    Vector3 f = shell.forward, r0 = shell.right; float n = def.colliderSize.z * 0.5f; var o = shell.position;
                    foreach (var (vn, sd, ahead, up, aim, aimUp, fov) in new[] { ("quarter", -2.6f, n + 1.7f, 1.35f, 0.7f, 0.6f, 44f), ("side", -3.4f, 0.7f, 1.1f, 0.5f, 0.6f, 44f), ("nose", -0.7f, n + 1.5f, 1.6f, n - 0.7f, 0.65f, 44f) })
                    {
                        var eye = o + f * ahead + r0 * sd + Vector3.up * up;
                        cam.fieldOfView = fov; cam.nearClipPlane = 0.03f; cam.aspect = W / (float)H;
                        cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(o + f * aim + Vector3.up * aimUp - eye));
                        var tex = CarDotsShots.Render(cam, output, true);
                        File.WriteAllBytes(Path.Combine(outDir, $"scuff_{paint:0}_{vn}.png"), tex.EncodeToPNG());
                        UnityEngine.Object.DestroyImmediate(tex);
                    }
                    CarParts.TearDown(mf); CarEngineBay.Release(mf); UnityEngine.Object.DestroyImmediate(shell.gameObject);
                }
                catch (Exception e) { Line("EXCEPTION " + paint + ": " + e); }
            CarParts.On = parts; CrashShape.On = crash; CarDotsShots.W = kw; CarDotsShots.H = kh;
            Line("SCUFFS DONE");
        }

        /// <summary>A car with its doors, its hatch or its hood open, by day and by night with its lamps on and the brakes held: from where a player
        /// stands. Each as PC147 had it and as it is now. PSX_ENG_CABINS = shells. (across from the wheel's side, up, ahead) of the eye and its aim.</summary>
        static void Cabins()
        {
            outDir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "engines148" + Env("PSX_ENG_TAG", ""));
            Directory.CreateDirectory(outDir); log.Clear();
            bool parts = CarParts.On; int kw = CarDotsShots.W, kh = CarDotsShots.H; CarDotsShots.W = W; CarDotsShots.H = H; CarParts.On = true;
            Line($"profile {(PlatformProfile.PC ? "PC" : "NOT PC: the stand-in engines (set PSX_PROFILE=PC)")}, real engines {EngineReal.Active}");
            foreach (var place in Env("PSX_ENG_PLACES", "day,night,mycars").Split(','))
                try
                {
                    if (place == "mycars") { CabinCheck.MyCars(outDir, W, H, Line); continue; }
                    if (!Place(place == "garage" ? place : "drive")) continue;
                    var globals = UnityEngine.Object.FindFirstObjectByType<PSXGlobals>();
                    bool night = place.StartsWith("night");
                    if (night)
                    {
                        var sun = (Light)typeof(CarPartsShots).GetField("sun", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
                        TimeOfDay.Apply(TimeOfDay.Night, sun); if (globals != null) globals.Apply();
                    }
                    foreach (var key in Env("PSX_ENG_CABINS", "civic_eg").Split(','))
                    {
                        var def = CarModelLibrary.Load(key); var spec = CarCatalog.All.First(s => CarModelLibrary.KeyFor(s) == key); var fit = CarModelLibrary.Fit(def, CarModelLibrary.SpecGeometry.Of(spec));
                        var car = new GameObject("CabinCar"); car.transform.SetParent(spot, false);
                        var shell = CarShell.Spawn(car.transform, def, 0, out _, solid: false, spec: spec, owned: new LifeSim.OwnedCar { id = "cabin", specId = spec.id, paint = 80f }); var mf = shell.Find("Body").GetComponent<MeshFilter>(); CarEngineBay.Preload(mf, def, spec);
                        var lamps = night ? car.AddComponent<CarLights>() : null; if (lamps != null) { lamps.shellDef = def; lamps.shellZ = -def.colliderCenter.z; }
                        // (a street lamp over the kerb ahead of the car: without one a night picture shows nothing to judge)
                        if (night) StreetLights.Add(car, shell.position + shell.rotation * new Vector3((DriveSide.IsRHD(spec.id) ? 1f : -1f) * 3.2f, 6.5f, 1.6f), 22f, new Color(1f, 0.80f, 0.55f), 1.4f, StreetLights.Kind.Street);
                        float s = DriveSide.IsRHD(spec.id) ? 1f : -1f; int door = s > 0f ? CarParts.DoorR : CarParts.DoorL; float nose = def.colliderSize.z * 0.5f; Line($"{place} {key} {spec.id}: driven from the {(s > 0f ? "right" : "left")}");
                        var views = new List<(string n, int mask, Vector3 eye, Vector3 aim, float fov)>();
                        if ((CarParts.Available(def) & door) != 0) views.AddRange(new[] {
                            ("door", door, new Vector3(2.7f, 1.55f, -0.75f), new Vector3(0.2f, 0.62f, 0.25f), 42f), ("doorclose", door, new Vector3(1.75f, 1.45f, -0.40f), new Vector3(0.1f, 0.55f, 0.45f), 60f),
                            ("doors", CarParts.DoorL | CarParts.DoorR, new Vector3(2.4f, 1.35f, 2.6f), new Vector3(0.2f, 0.8f, 0.6f), 42f),
                            ("hatch", CarParts.Trunk, new Vector3(0.9f, 1.7f, -3.6f), new Vector3(0f, 0.9f, -0.6f), 38f), ("hatchslit", CarParts.Trunk, new Vector3(0.9f, 1.7f, -3.6f), new Vector3(-0.68f, 0.96f, -0.5f), 8f),
                            ("hatchslitother", CarParts.Trunk, new Vector3(-0.9f, 1.7f, -3.6f), new Vector3(0.68f, 0.96f, -0.5f), 8f), ("ground", door, new Vector3(4.2f, 2.2f, 3.4f), new Vector3(0.4f, 0f, -0.6f), 50f) });
                        if ((CarParts.Available(def) & CarParts.Hood) != 0) views.Add(("hood", CarParts.Hood, new Vector3(0.9f, 1.62f, nose + 0.8f), new Vector3(0f, 0.6f, nose - 0.7f), 48f));
                        Vector3 o = shell.position, f = shell.forward, r = shell.right; Vector3 At(Vector3 p) => o + r * (p.x * s) + Vector3.up * p.y + f * p.z;
                        foreach (var look in CabinCheck.Looks)
                        {
                            foreach (var v in views)
                            {
                                CabinCheck.Wear(mf, def, v.mask, look);
                                var bay = v.n == "hood" ? CarEngineBay.Of(mf) : null;
                                if (bay != null) { EngineReal.Dress(CarEngineBay.EngineAssets.Get(bay.EngineAsset)); EngineReal.Dress(CarEngineBay.EngineAssets.Get(bay.KitAsset)); if (look != "1pc147") Line($"{place} {key}: {bay.EngineAsset} and {bay.KitAsset} in the bay"); }
                                if (lamps != null) { lamps.PreviewBuild(true, true); CarParts.Find(mf)?.Step(0.016f); CarParts.LookOf(mf.GetComponent<Renderer>()); }
                                cam.fieldOfView = v.fov; cam.nearClipPlane = 0.03f; cam.aspect = W / (float)H;
                                cam.transform.SetPositionAndRotation(At(v.eye), Quaternion.LookRotation(At(v.aim) - At(v.eye)));
                                if (globals != null) globals.Apply(); if (lamps != null) CarLights.PushGlobals(); SunShadows.RenderFor(cam);
                                var tex = CarDotsShots.Render(cam, output, true);
                                File.WriteAllBytes(Path.Combine(outDir, $"{key}_{place}_{v.n}_{look}.png"), tex.EncodeToPNG());
                                // how red the middle of the picture is, over its green
                                var px = tex.GetPixels32(); double red = 0; int n = 0; for (int y = H / 4; y < H * 3 / 4; y += 2) for (int x = W / 4; x < W * 3 / 4; x += 2) { var q = px[y * tex.width + x]; red += q.r - q.g; n++; }
                                Line($"{place} {key} {v.n} {look}: {CabinCheck.State(mf)}; red over green {red / n:0.0}; lamps {Shader.GetGlobalFloat("_PSXLampCount"):0}");
                                UnityEngine.Object.DestroyImmediate(tex);
                            }
                        }
                        if (Env("PSX_ENG_COST", "") != "" && (CarParts.Available(def) & door) != 0)
                        {
                            CabinCheck.Wear(mf, def, door, CabinCheck.Looks[CabinCheck.Looks.Length - 1]);
                            cam.fieldOfView = 60f; cam.nearClipPlane = 0.03f; cam.transform.SetPositionAndRotation(At(new Vector3(1.75f, 1.45f, -0.40f)), Quaternion.LookRotation(At(new Vector3(0.1f, 0.55f, 0.45f)) - At(new Vector3(1.75f, 1.45f, -0.40f))));
                            Cost(place, mf);
                        }
                        CarParts.TearDown(mf); CarEngineBay.Release(mf); StreetLights.RemoveAll(car); UnityEngine.Object.DestroyImmediate(car);
                    }
                }
                catch (Exception e) { Line("EXCEPTION " + place + ": " + e); }
            CarParts.Backs = CarParts.Carpet = CarParts.Dash = StreetLights.AimedTailLamps = true; CarParts.On = parts; CarDotsShots.W = kw; CarDotsShots.H = kh;
            Line("CABINS DONE");
        }

        /// <summary>What the dash costs a picture taken close through the open door (PSX_ENG_COST=1, on the card): with and without it in turns, the card
        /// waited for with one pixel. Medians, ms.</summary>
        static void Cost(string place, MeshFilter mf)
        {
            var dash = mf.GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault(r => r.name == "Dash"); if (dash == null) { Line("no dash to measure"); return; }
            var one = new Texture2D(1, 1, TextureFormat.RGB24, false); var small = new RenderTexture(1, 1, 0); double Mid(List<double> l) => l.OrderBy(x => x).ElementAt(l.Count / 2);
            foreach (var (w, h) in new[] { (1920, 1080), (3840, 2160) })
            {
                var rt = new RenderTexture(w, h, 32, RenderTextureFormat.ARGB32); rt.Create(); var req = new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = rt }; cam.aspect = w / (float)h;
                var all = new[] { new List<double>(), new List<double>() }; var own = new[] { new List<double>(), new List<double>() }; var pair = new List<double>();
                for (int i = 0; i < 240; i++)
                {
                    int with = (i ^ (i >> 1)) & 1; dash.enabled = with == 1; var sw = System.Diagnostics.Stopwatch.StartNew();
                    for (int k = 0; k < 4; k++) UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, req);
                    double cpu = sw.Elapsed.TotalMilliseconds / 4.0; Graphics.Blit(rt, small); var keep = RenderTexture.active; RenderTexture.active = small; one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); RenderTexture.active = keep;
                    if (i >= 40) { all[with].Add(sw.Elapsed.TotalMilliseconds / 4.0); own[with].Add(cpu); if (all[0].Count == all[1].Count) pair.Add(all[1][all[1].Count - 1] - all[0][all[0].Count - 1]); }
                }
                pair.Sort(); Line($"the dash {place} {w}x{h} on {SystemInfo.graphicsDeviceName}: a picture {Mid(all[0]):0.000} ms without it, {Mid(all[1]):0.000} with it; pair by pair {Mid(pair):+0.000;-0.000} (middle half {pair[pair.Count / 4]:+0.000;-0.000} to {pair[pair.Count * 3 / 4]:+0.000;-0.000}); of it the game's own thread {Mid(own[1]) - Mid(own[0]):+0.000;-0.000}");
                rt.Release(); UnityEngine.Object.DestroyImmediate(rt);
            }
            dash.enabled = true; small.Release(); UnityEngine.Object.DestroyImmediate(small); UnityEngine.Object.DestroyImmediate(one);
        }

        /// <summary>What each model costs: a cold load (nothing of it in memory), its pictures and its meshes.</summary>
        static void Measure()
        {
            var l = new List<string>();
            foreach (var key in EngineReal.Engines.Concat(EngineReal.Kits).Concat(new[] { EngineLibrary.I4, EngineLibrary.I6, EngineLibrary.BayKit }))
            {
                EditorUtility.UnloadUnusedAssetsImmediate(); GC.Collect();
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var d = Resources.Load<GameObject>("EngineModels/" + key)?.GetComponent<EngineKitDef>(); double ms = sw.Elapsed.TotalMilliseconds;
                if (d == null) { l.Add(key + " missing"); continue; }
                long tex = 0, mesh = 0; var names = new List<string>();
                foreach (var n in new[] { "_MainTex", "_HDNormal", "_HDRough", "_HDAO" }) if (d.material.HasProperty(n) && d.material.GetTexture(n) is Texture2D t) { long k = UnityEngine.Experimental.Rendering.GraphicsFormatUtility.ComputeMipChainSize(t.width, t.height, t.graphicsFormat, t.mipmapCount); tex += k; names.Add($"{t.name} {t.width}x{t.height} {t.format}"); }
                foreach (var p in d.pieces) mesh += p.hd.vertexCount * 36L + p.hd.GetIndexCount(0) * 2L + p.low.vertexCount * 36L + p.low.GetIndexCount(0) * 2L;
                l.Add($"{key}: cold load {ms:0} ms (editor), pictures {tex / 1048576f:0.0} MB ({string.Join(", ", names)}), meshes {mesh / 1048576f:0.0} MB, {d.Tris(true)} / {d.Tris(false)} triangles");
            }
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_engine_measure.txt"), string.Join("\n", l));
        }

        static Camera cam; static PSXCameraOutput output; static Transform spot;

        static bool Place(string place)
        {
            if (place == "drive")
            {
                const BindingFlags F = BindingFlags.NonPublic | BindingFlags.Static; var t = typeof(CarPartsShots);
                if (!(bool)t.GetMethod("SetupPad", F).Invoke(null, null)) return false;
                cam = (Camera)t.GetField("cam", F).GetValue(null); spot = (Transform)t.GetField("spot", F).GetValue(null);
                output = cam.GetComponent<PSXCameraOutput>();
                return true;
            }
            EditorSceneManager.OpenScene("Assets/PSXRacing/Scenes/Garage.unity", OpenSceneMode.Single);
            output = UnityEngine.Object.FindFirstObjectByType<PSXCameraOutput>(); cam = output != null ? output.GetComponent<Camera>() : Camera.main;
            var gw = UnityEngine.Object.FindFirstObjectByType<GarageWorld>();
            if (cam == null || gw == null) { Line("no garage"); return false; }
            spot = gw.bays[0];
            var g = UnityEngine.Object.FindFirstObjectByType<PSXGlobals>(); if (g != null) g.Apply();
            return true;
        }

        static void Case(string place, string[] c)
        {
            if (!Place(place)) return;
            var def = CarModelLibrary.Load(c[1]) is CarModelDef d0 && d0.key == c[1] ? d0 : CarModelBaker.LoadTestCar(c[1]);
            // NA: the first four without a turbo along the car, in this shell
            var spec = c[2] == "NA" ? CarCatalog.All.FirstOrDefault(s => { var h = EngineLibrary.Choose(s, def); return h.key == EngineLibrary.I4 && h.turbos == 0 && h.layout == EngineLayout.Longitudinal && s.drv == "FR"; }) : c[2] != "-" ? CarCatalog.Get(c[2]) : CarCatalog.All.FirstOrDefault(s => CarModelLibrary.KeyFor(s) == c[1]);
            if (c[3] != "-") { EngineLibrary.Table[def.key] = new EngineLibrary.Row { key = c[3] }; if (spec != null) EngineLibrary.Table[spec.id] = EngineLibrary.Table[def.key]; }
            try
            {
                var shell = CarShell.Spawn(spot, def, 0, out _, solid: false);
                PSXTexDecode.StampTree(shell.gameObject);
                var mf = shell.Find("Body").GetComponent<MeshFilter>();
                foreach (bool real in new[] { false, true })
                {
                    EngineReal.On = real;
                    CarEngineBay.Release(mf);
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    var bay = CarEngineBay.Preload(mf, def, spec);
                    double ms = sw.Elapsed.TotalMilliseconds;
                    if (bay == null || !bay.Ready) { Line($"{place} {c[0]} {(real ? "new" : "old")}: NO BAY"); continue; }
                    int T(Renderer r) => r != null ? (int)r.GetComponent<MeshFilter>().sharedMesh.GetIndexCount(0) / 3 : 0;
                    int front = bay.Front != null ? T(bay.Front.GetComponent<Renderer>()) : 0;
                    Line($"{place} {c[0]} {(real ? "new" : "old")}: {def.key} {(spec != null ? spec.id : "-")}: {bay.EngineAsset} + {bay.KitAsset}, x{bay.Scale:0.000}{(bay.Reflected ? " reflected" : "")} {bay.Why}, " +
                         $"{T(bay.EngineRenderer)} + {T(bay.KitRenderer) + front} triangles, up {ms:0} ms (editor), HD relief {bay.EngineRenderer.sharedMaterial.IsKeywordEnabled(TextureHD.Keyword)}; kit {string.Join(", ", bay.KitPieces)}");
                    if (place == "garage" || real) Line("    " + UnderTheHood(mf, def, bay));
                    CarParts.Set(mf, def, CarParts.Hood, instant: true);
                    PSXTexDecode.StampTree(shell.gameObject);
                    EngineReal.Dress(CarEngineBay.EngineAssets.Get(bay.EngineAsset)); EngineReal.Dress(CarEngineBay.EngineAssets.Get(bay.KitAsset));
                    var at = bay.EngineRenderer.bounds.center; Vector3 f = shell.forward, r = shell.right;
                    var b = mf.GetComponent<Renderer>().bounds; float floor = b.min.y;
                    float nose = Mathf.Abs(Vector3.Dot(b.extents, new Vector3(Mathf.Abs(f.x), Mathf.Abs(f.y), Mathf.Abs(f.z))));
                    foreach (var (vn, side, ahead, up, fov) in new[] { ("front", 0.55f, 0.55f, 1.62f, 42f), ("left", -1.25f, -0.25f, 1.62f, 42f), ("right", 1.25f, -0.25f, 1.62f, 42f), ("close", 0.35f, -0.15f, 1.50f, 38f) })
                    {
                        var eye = new Vector3(b.center.x, floor + up, b.center.z) + f * (nose + ahead) + r * side;
                        cam.fieldOfView = fov; cam.nearClipPlane = 0.03f; cam.aspect = W / (float)H;
                        cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(at + Vector3.up * 0.05f - eye));
                        var tex = CarDotsShots.Render(cam, output, true);
                        File.WriteAllBytes(Path.Combine(outDir, $"{place}_{c[0]}_{vn}_{(real ? "new" : "old")}.png"), tex.EncodeToPNG());
                        UnityEngine.Object.DestroyImmediate(tex);
                    }
                    Line("    pictures taken");
                    CarParts.Set(mf, def, 0, instant: true); CarParts.TearDown(mf);
                }
                CarEngineBay.Release(mf);
                UnityEngine.Object.DestroyImmediate(shell.gameObject);
            }
            finally { EngineLibrary.Table.Remove(def.key); if (spec != null) EngineLibrary.Table.Remove(spec.id); }
        }

        /// <summary>The shut car's own skin over every point of the engine and the kit: the least room, and how many points stand outside.</summary>
        internal static string UnderTheHood(MeshFilter body, CarModelDef def, CarEngineBay bay)
        {
            var g = new GameObject("Shut"); g.transform.SetParent(body.transform, false);
            var mc = g.AddComponent<MeshCollider>(); mc.sharedMesh = def.bodyMesh; Physics.SyncTransforms();
            bool back = Physics.queriesHitBackfaces; Physics.queriesHitBackfaces = true;
            int n = 0, outside = 0; float least = 9f; Vector3 where = Vector3.zero; string who = "-";
            foreach (var f in bay.Node.GetComponentsInChildren<MeshFilter>(true))
                foreach (var v in f.sharedMesh.vertices)
                {
                    var w = f.transform.TransformPoint(v); n++;
                    if (!mc.Raycast(new Ray(new Vector3(w.x, w.y + 3f, w.z), Vector3.down), out var h, 6f)) { outside++; continue; }
                    float room = h.point.y - w.y;
                    if (room < 0f) outside++;
                    if (room < least) { least = room; where = body.transform.parent.InverseTransformPoint(w); who = f.name; }
                }
            Physics.queriesHitBackfaces = back;
            UnityEngine.Object.DestroyImmediate(g);
            return $"under the shut hood: {n} points, {outside} outside the skin, the least room {least * 1000f:0} mm ({who} at right {where.x:0.00}, up {where.y:0.00}, ahead {where.z:0.00})";
        }
    }
}
