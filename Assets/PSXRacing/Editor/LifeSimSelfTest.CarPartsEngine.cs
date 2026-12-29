using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using PSXRacing.OnFoot;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// CARPARTS STAGE 4: the engine library (the catalog's shapes, the four
    /// unknown rows), the STAND-IN engines and kit, the mirror rule on both
    /// synthetic test cars with a one-sided engine (and that the test fails
    /// when the rule is off), the clear-box fit, both kit placement paths, the
    /// engine shown only with the hood off its seat, and ten load/release and
    /// open/shut cycles leaking nothing. Edit mode (the loads are at once
    /// here; the async load and the lid's wait are the play check's).
    /// </summary>
    public static partial class LifeSimSelfTest
    {
        static void TestCarPartsEngine()
        {
            Line("CARPARTS STAGE 4: the engine in the bay (STAND-IN engines and kit)");
            var anchor = new GameObject("CP_Test4");
            int keepOverride = CarPartsStandIn.Override;
            bool keepOn = CarParts.On, keepReal = EngineReal.On;
            try
            {
                CarParts.On = true;
                EngineReal.On = false;   // (the stand-ins first; the finished models have their own part below)
                // ---- the library ------------------------------------------------
                var cars = CarCatalog.All;
                var byKey = new Dictionary<string, int>();
                foreach (var c in cars) { var k = EngineLibrary.Choose(c, null).key; byKey.TryGetValue(k, out int n); byKey[k] = n + 1; }
                Line("    the catalog by engine model: " + string.Join(", ", byKey.OrderByDescending(kv => kv.Value).Select(kv => kv.Key + " " + kv.Value)));
                var unknown = new (string id, string want)[] { ("mitsubishi_pajero_rally_raid_car__85", EngineLibrary.V6), ("spoon_integra_type_r__dc2___99", EngineLibrary.I4),
                                                               ("ford_gt40_race_car__69", EngineLibrary.V8), ("panoz_esperante_gtr_1_race_car__98", EngineLibrary.V8) };
                foreach (var (id, want) in unknown)
                {
                    var c = CarCatalog.Get(id);
                    var ch = EngineLibrary.Choose(c, null);
                    Check(c != null && ch.key == want, $"eType \"-\": row {id} takes its shape from engineFamily -> {want}", c != null ? ch.key + " (" + ch.source + ")" : "no row");
                }
                foreach (var c in cars.Where(c => (c.eType ?? "").Contains("(-)")))
                {
                    var ch = EngineLibrary.Choose(c, null);
                    Line($"    top end \"-\": {c.id} {c.eType} ({c.engineFamily}) -> {ch.key}{(ch.key == EngineLibrary.V8 ? (ch.pushrod ? " pushrod" : " overhead-cam") : "")}, {ch.layout}, gearbox {ch.gearbox}");
                }
                var undecided = cars.Where(c => c.drv == "MR" || c.drv == "RR" || c.drv == "4WD").Count();
                Line($"    layout by default (no Engine_Mount, no table row): FF transverse, FR/MR/RR/4WD longitudinal - {undecided} MR / RR / 4WD rows taken as longitudinal by default (the catalog does not say)");

                // ---- the stand-in assets ---------------------------------------
                foreach (var key in EngineLibrary.Keys.Concat(new[] { EngineLibrary.BayKit }))
                {
                    var d = CarEngineBay.EngineAssets.Get(key);
                    bool kit = key == EngineLibrary.BayKit;
                    int hd = d != null ? d.Tris(true) : 0, low = d != null ? d.Tris(false) : 0;
                    Check(d != null && d.standIn && d.pieces.Length >= (kit ? 10 : 25) && hd <= (kit ? 3600 : 16000) && low <= (kit ? 1300 : 5000),
                          $"{key}: a STAND-IN in Resources/EngineModels, {(kit ? "the kit's items" : "one piece per fault-table object")}",
                          d != null ? $"{d.pieces.Length} pieces, every option {hd} tris HD / {low} low, exhaust {(d.exhaustSide > 0 ? "+X" : d.exhaustSide < 0 ? "-X" : "both")}" : "missing");
                }

                // ---- THE MIRROR, on both test cars, a one-sided engine -----------
                foreach (var key in CarModelBaker.TestKeys)
                {
                    var def = CarModelBaker.LoadTestCar(key);
                    if (def == null) { CarModelBaker.BakeTestCars(); def = CarModelBaker.LoadTestCar(key); }
                    if (def == null || !def.hasEngineMount) { Check(false, key + ": baked with an Engine_Mount"); continue; }
                    bool four = key.Contains("4door");
                    foreach (bool rule in new[] { true, false })
                    {
                        EngineLibrary.Table[def.key] = new EngineLibrary.Row { key = EngineLibrary.I4 };
                        CarEngineBay.NoReflect = !rule;
                        var shell = CarShell.Spawn(anchor.transform, def, 0, out _, solid: false);
                        var mf = shell.Find("Body").GetComponent<MeshFilter>();
                        var bay = CarEngineBay.Preload(mf, def);
                        if (bay == null || !bay.Ready) { Check(false, key + ": the engine loads"); Object.DestroyImmediate(shell.gameObject); continue; }
                        var eng = CarEngineBay.EngineAssets.Get(EngineLibrary.I4);
                        var man = eng.pieces.First(p => p.name == "Eng_ExhaustManifold");
                        var c = (man.min + man.max) * 0.5f;
                        if (bay.Reflected) c.x = -c.x;
                        var et = bay.EngineRenderer.transform;
                        // in the CAR's frame (the shell root: +X right, +Z forward), against what was AUTHORED:
                        // the two-door's downpipe is on the car's right; the four-door's behind its transverse engine
                        var m = shell.InverseTransformPoint(et.TransformPoint(c));
                        var o = shell.InverseTransformPoint(et.position);
                        bool rightSide = four ? m.z < o.z : m.x > o.x;
                        string where = four ? (m.z < o.z ? "behind the engine (the downpipe's side)" : "IN FRONT of the engine") : (m.x > o.x ? "on the car's right (the downpipe's side)" : "ON THE LEFT");
                        if (rule)
                        {
                            Check(rightSide, $"{key} ({(four ? "transverse" : "longitudinal")}): the inline-4's exhaust manifold on the downpipe's side, {where}",
                                  $"reflected {bay.Reflected}, car downpipe side {def.engineDownpipeSide}, engine exhaust {eng.exhaustSide}");
                            int at = bay.EngineRenderer.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3;
                            Check(at <= 13000, $"{key}: the assembled engine (the pieces this car needs) inside the ~12,000 budget", at + " tris HD/low as the profile");
                        }
                        else
                            Check(!rightSide, $"{key}: with the mirror rule off the same test FAILS (it can tell a wrong sign): {where}");
                        CarEngineBay.Release(mf);
                        Object.DestroyImmediate(shell.gameObject);
                    }
                    CarEngineBay.NoReflect = false;
                    EngineLibrary.Table.Remove(def.key);

                    // ---- the fit, the kit's two paths, shown only with the hood up ----
                    var sh2 = CarShell.Spawn(anchor.transform, def, 0, out _, solid: false);
                    var mf2 = sh2.Find("Body").GetComponent<MeshFilter>();
                    var b2 = CarEngineBay.Preload(mf2, def);
                    Check(b2 != null && b2.Scale >= EngineLibrary.ScaleMin && b2.Scale <= EngineLibrary.ScaleMax,
                          $"{key}: the engine at x{b2?.Scale:0.000} (0.92-1.08) for its clear box{(b2 != null && b2.Why.Length > 0 ? " - " + b2.Why : "")}", b2 != null ? b2.Choice.key + " " + b2.Choice.layout : "-");
                    var kp = b2 != null ? b2.KitPieces : new List<string>();
                    Check(kp.Contains("Bay_Battery @Kit_Battery") && kp.Contains("Bay_Radiator @Kit_Radiator") && kp.Any(p => p.EndsWith("@default")),
                          $"{key}: the kit at the car's Kit_ empties where it has them, at the defaults otherwise", string.Join(", ", kp));
                    Check(b2 != null && !b2.EngineRenderer.enabled && !b2.KitRenderer.enabled, $"{key}: loaded, the engine and kit drawn not at all while the hood is shut");
                    var cp = CarParts.Set(mf2, def, CarParts.Hood, true);
                    Check(b2 != null && b2.EngineRenderer.enabled && b2.KitRenderer.enabled, $"{key}: hood open, the engine and kit drawn");
                    CarParts.Set(mf2, def, 0, true);
                    Check(b2 != null && !b2.EngineRenderer.enabled, $"{key}: hood shut, off again");
                    // DAMAGE-1224, the row "crashbody": OFF the kit is one mesh as it always was; ON the same metal at the same
                    // places, its radiator, fan and front intercooler on a node of their own
                    {
                        bool keepRow = CrashShape.On;
                        List<Vector3> Metal(CarEngineBay bay)
                        {
                            var all = new List<Vector3>();
                            foreach (var f in bay.Node.GetComponentsInChildren<MeshFilter>(true))
                                if (f.name.StartsWith("BayKit")) foreach (var v in f.sharedMesh.vertices) all.Add(bay.Node.InverseTransformPoint(f.transform.TransformPoint(v)));
                            return all.OrderBy(v => v.z).ThenBy(v => v.x).ThenBy(v => v.y).ToList();
                        }
                        CrashShape.On = false;
                        CarEngineBay.Release(mf2);
                        var bOff = CarEngineBay.Preload(mf2, def);
                        int nOff = bOff.Node.childCount;
                        var mOff = Metal(bOff);
                        Vector3 kitOff = bOff.KitRenderer.transform.localPosition;
                        int kitVerts = bOff.KitRenderer.GetComponent<MeshFilter>().sharedMesh.vertexCount;
                        Check(nOff == 2 && kitOff == Vector3.zero && kitVerts == mOff.Count, $"{key}: the crash row OFF: the engine and one kit mesh, nothing else in the bay", $"{nOff} nodes, {kitVerts} of {mOff.Count} points in the kit");
                        CrashShape.On = true;
                        CarEngineBay.Release(mf2);
                        var bOn = CarEngineBay.Preload(mf2, def);
                        var mOn = Metal(bOn);
                        float far = mOn.Count == mOff.Count ? 0f : float.MaxValue;
                        for (int i = 0; i < mOff.Count && mOn.Count == mOff.Count; i++) far = Mathf.Max(far, (mOn[i] - mOff[i]).magnitude);
                        Check(bOn.Node.childCount == 3 && far < 0.002f, $"{key}: the crash row ON: the same kit at the same places, its front on a node of its own", $"{bOn.Node.childCount} nodes, {mOn.Count} points, the farthest {far * 1000f:0.00} mm off");
                        CrashShape.On = keepRow;
                        CarEngineBay.Release(mf2);
                        b2 = CarEngineBay.Preload(mf2, def);
                    }
                    // ten open-shut cycles and ten load / release cycles
                    int me0 = Resources.FindObjectsOfTypeAll<Mesh>().Length, go0 = Resources.FindObjectsOfTypeAll<GameObject>().Length;
                    for (int i = 0; i < 10; i++)
                    {
                        CarParts.Set(mf2, def, CarParts.Hood, true);
                        CarParts.Set(mf2, def, 0, true);
                        CarEngineBay.Release(mf2);
                        CarEngineBay.Preload(mf2, def);
                    }
                    int me1 = Resources.FindObjectsOfTypeAll<Mesh>().Length, go1 = Resources.FindObjectsOfTypeAll<GameObject>().Length;
                    Check(me1 == me0 && go1 == go0 && CarEngineBay.LiveCount == 1, $"{key}: ten open-shut and ten load-release cycles: meshes, objects as before, one bay live",
                          $"meshes {me0}->{me1}, objects {go0}->{go1}, live {CarEngineBay.LiveCount}");
                    CarEngineBay.Release(mf2);
                    Check(CarEngineBay.EngineAssets.Users(b2 != null ? b2.Choice.key : "") == 0, $"{key}: released, nobody holds its engine");
                    Object.DestroyImmediate(sh2.gameObject);
                }
                TestFinishedEngines(anchor.transform);
                Line("  THE ENGINE FOLLOWS THE CRUSH (147b)");
                if (PlatformProfile.PC) EngineCrush.Test(anchor.transform, (ok, what, detail) => Check(ok, what, detail), Line);
                Line("  THE PANELS WEAR THE BODY'S FINISH (147b)");
                PanelLook.Test(anchor.transform, (ok, what, detail) => Check(ok, what, detail), Line);
                Line("  THE CABIN BEHIND AN OPEN DOOR (147b)");
                CabinCheck.Test(anchor.transform, (ok, what, detail) => Check(ok, what, detail), Line);
                if (CarEngineBay.FitFails.Count > 0) Line("    still too big for their clear box at 0.92: " + string.Join(", ", CarEngineBay.FitFails));

                // ---- a car without parts: nothing --------------------------------
                CarPartsStandIn.Override = 0;
                var plain = CarModelLibrary.Load(CarPartsStandIn.Key);
                var ps = CarShell.Spawn(anchor.transform, plain, 0, out _, solid: false);
                var pmf = ps.Find("Body").GetComponent<MeshFilter>();
                Check(CarEngineBay.Preload(pmf, plain) == null && pmf.GetComponent<CarEngineBay>() == null, "a car without parts: no engine loaded, no component");
                Object.DestroyImmediate(ps.gameObject);
            }
            finally
            {
                EngineReal.On = keepReal;
                CarEngineBay.NoReflect = false;
                CarParts.ShutAllNow();
                CarParts.On = keepOn;
                CarPartsStandIn.Override = keepOverride;
                CarPartsStandIn.Forget();
                Object.DestroyImmediate(anchor);
            }
        }

        /// <summary>engines147-1228, the LAB row "realengines": off, nothing of it; on, the finished models - whole, on the right side, live both ways.</summary>
        static void TestFinishedEngines(Transform anchor)
        {
            Line("  THE FINISHED ENGINES (LAB realengines)");
            Line("    held when this part begins: " + string.Join(", ", EngineLibrary.Keys.Concat(EngineReal.Engines).Select(k => k + " " + CarEngineBay.EngineAssets.Users(k))));
            var row = LabSwitches.Find("realengines");
            Check(row != null && row.pcOnly && row.when == LabWhen.Now && row.Default == PlatformProfile.PC, "the LAB row: live, PC only, ON by default there");
            var cars = CarCatalog.All;
            EngineReal.On = false;
            Check(cars.All(c => { var ch = EngineLibrary.Choose(c, null); return EngineReal.Engine(ch) == ch.key && EngineReal.Kit(ch) == EngineLibrary.BayKit; }), "off: every car of the catalog asks for its stand-in and the plain kit");
            EngineReal.On = true;
            if (!PlatformProfile.PC)
            {
                Check(cars.All(c => { var ch = EngineLibrary.Choose(c, null); return EngineReal.Engine(ch) == ch.key; }), "not a PC: the row changes nothing");
                EngineReal.On = false;
                return;
            }
            var by = cars.GroupBy(c => EngineReal.Engine(EngineLibrary.Choose(c, null))).OrderByDescending(g => g.Count());
            Line("    on, the catalog by asset: " + string.Join(", ", by.Select(g => g.Key + " " + g.Count())));
            Check(cars.All(c => { var ch = EngineLibrary.Choose(c, null); string e = EngineReal.Engine(ch); return ch.key != EngineLibrary.V8 && ch.key != EngineLibrary.V6 && ch.key != EngineLibrary.F4 && ch.key != EngineLibrary.F6 && ch.key != EngineLibrary.R2 || e == ch.key; }),
                  "on: V6, V8, flat and rotary engines keep their stand-ins");
            foreach (var key in EngineReal.Engines.Concat(EngineReal.Kits))
            {
                var d = CarEngineBay.EngineAssets.Get(key);
                bool kit = EngineReal.Kits.Contains(key);
                if (d == null) { Check(false, key + ": baked"); continue; }
                int hd = d.Tris(true), low = d.Tris(false);
                bool whole = d.pieces.All(p => p.hd != null && p.low != null && p.hd.normals.Length == p.hd.vertexCount && p.hd.colors32.Length == p.hd.vertexCount && p.hd.uv.Length == p.hd.vertexCount);
                Check(!d.standIn && d.isKit == kit && d.pieces.Length >= (kit ? 9 : 24) && hd <= (kit ? 3600 : 13000) && low <= (kit ? 1300 : 5000) && whole, $"{key}: finished, every piece in both tiers with its normals, its shade and its picture",
                      $"{d.pieces.Length} pieces, {hd} triangles HD / {low} light");
                var m = d.material;
                Check(m != null && m.mainTexture != null && m.GetTexture("_HDNormal") != null && m.GetTexture("_HDRough") != null && m.IsKeywordEnabled("PSX_SKYVIS"), key + ": its colour, relief and gloss maps, and the shade in the bay", m != null ? m.name : "-");
                if (kit) continue;
                var old = CarEngineBay.EngineAssets.Get(key == EngineReal.I6FR ? EngineLibrary.I6 : EngineLibrary.I4);
                var gone = old.pieces.Where(p => string.IsNullOrEmpty(p.option) && d.pieces.All(q => q.name != p.name)).Select(p => p.name).ToList();
                Check(gone.Count <= 2 && d.exhaustSide == -1, key + ": the fault table's objects by their names", gone.Count == 0 ? "all" : "not in the model: " + string.Join(", ", gone));
            }
            foreach (var key in CarModelBaker.TestKeys)
            {
                var def = CarModelBaker.LoadTestCar(key); if (def == null) continue;
                bool four = key.Contains("4door");
                foreach (var shape in four ? new[] { EngineLibrary.I4 } : new[] { EngineLibrary.I4, EngineLibrary.I6 })
                {
                    EngineLibrary.Table[def.key] = new EngineLibrary.Row { key = shape };
                    EngineReal.On = false;
                    string want = four ? EngineReal.I4FF : shape == EngineLibrary.I6 ? EngineReal.I6FR : EngineReal.I4FR;
                    int held = CarEngineBay.EngineAssets.Users(shape), heldNew = CarEngineBay.EngineAssets.Users(want);   // (what an earlier part of the suite left behind)
                    var shell = CarShell.Spawn(anchor, def, 0, out _, solid: false); var mf = shell.Find("Body").GetComponent<MeshFilter>();
                    var bay = CarEngineBay.Preload(mf, def);
                    CarParts.Set(mf, def, CarParts.Hood, true);
                    string was = bay.EngineAsset + " + " + bay.KitAsset;
                    EngineReal.On = true; EngineReal.Flip();
                    string now = bay.EngineAsset;
                    Check(now == want && bay.Ready && bay.EngineRenderer != null && bay.EngineRenderer.enabled && bay.KitRenderer.enabled, $"{key}: hood open, the row flipped on: the finished engine at once", was + " -> " + now + " + " + bay.KitAsset);
                    var eng = CarEngineBay.EngineAssets.Get(now); var man = eng.pieces.First(p => p.name == "Eng_ExhaustManifold"); var c = (man.min + man.max) * 0.5f; if (bay.Reflected) c.x = -c.x;
                    var et = bay.EngineRenderer.transform; var at = shell.InverseTransformPoint(et.TransformPoint(c)); var o = shell.InverseTransformPoint(et.position);
                    Check(eng.keepHand ? !bay.Reflected && c.x < 0f : four ? at.z < o.z : at.x > o.x, $"{key}: {now}: " + (eng.keepHand ? "its own hand kept, its cover reads" : "the exhaust on the downpipe's side"), $"reflected {bay.Reflected}, x{bay.Scale:0.000} {bay.Why}");
                    // authored normals: the mirror keeps every face looking the way its normals look
                    var em = bay.EngineRenderer.GetComponent<MeshFilter>().sharedMesh; var v = em.vertices; var n = em.normals; var t = em.triangles; int wrong = 0;
                    for (int i = 0; i < t.Length; i += 3) if (Vector3.Dot(Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]), n[t[i]] + n[t[i + 1]] + n[t[i + 2]]) < 0f) wrong++;
                    Check(wrong < t.Length / 3 / 100, $"{key}: {now}: its faces look outwards", $"{wrong} of {t.Length / 3} against their normals");
                    int me0 = Resources.FindObjectsOfTypeAll<Mesh>().Length, go0 = Resources.FindObjectsOfTypeAll<GameObject>().Length;
                    for (int i = 0; i < 10; i++) { EngineReal.On = i % 2 != 0; EngineReal.Flip(); }
                    int me1 = Resources.FindObjectsOfTypeAll<Mesh>().Length, go1 = Resources.FindObjectsOfTypeAll<GameObject>().Length;
                    Check(bay.EngineAsset == want && me1 == me0 && go1 == go0 && CarEngineBay.EngineAssets.Users(shape) == held && CarEngineBay.EngineAssets.Users(want) == heldNew + 1, $"{key}: ten flips: nothing left over",
                          $"meshes {me0}->{me1}, objects {go0}->{go1}, users of {shape} {held}->{CarEngineBay.EngineAssets.Users(shape)}, of {want} {heldNew}->{CarEngineBay.EngineAssets.Users(want)}");
                    EngineReal.On = false; EngineReal.Flip();
                    Check(bay.EngineAsset + " + " + bay.KitAsset == was && bay.EngineRenderer.enabled, $"{key}: the row off again: the stand-in is back", bay.EngineAsset);
                    // shut again: not drawn; let go: nobody holds either model
                    CarParts.Set(mf, def, 0, true);
                    bool drawn = bay.EngineRenderer.enabled || bay.KitRenderer.enabled;
                    CarEngineBay.Release(mf); Object.DestroyImmediate(shell.gameObject); EngineLibrary.Table.Remove(def.key);
                    Check(!drawn && CarEngineBay.EngineAssets.Users(shape) == held && CarEngineBay.EngineAssets.Users(want) == heldNew, $"{key}: hood shut: not drawn; let go: nobody holds {want}");
                }
            }
            // every car of the game whose hood opens (the Type X; the Civic when it comes): nothing through its shut hood
            foreach (var tx in CarModelLibrary.RacerKeys.Concat(CarModelLibrary.KeptKeys).Distinct().Select(k => CarModelLibrary.Load(k)).Where(d => d != null && d.hasEngineMount).ToList())
                foreach (var shape in tx.engineLayout == EngineLayout.Transverse ? new[] { EngineLibrary.I4 } : new[] { EngineLibrary.I4, EngineLibrary.I6 })
                {
                    EngineLibrary.Table[tx.key] = new EngineLibrary.Row { key = shape };
                    EngineReal.On = true;
                    var shell = CarShell.Spawn(anchor, tx, 0, out _, solid: false); var mf = shell.Find("Body").GetComponent<MeshFilter>();
                    var bay = CarEngineBay.Preload(mf, tx);
                    string r = EngineRealShots.UnderTheHood(mf, tx, bay);
                    Check(r.Contains(" 0 outside"), $"{tx.key}, {bay.EngineAsset} x{bay.Scale:0.000}: nothing through the shut hood", r);
                    CarEngineBay.Release(mf); Object.DestroyImmediate(shell.gameObject); EngineLibrary.Table.Remove(tx.key);
                }
            EngineReal.On = false;
        }
    }
}
