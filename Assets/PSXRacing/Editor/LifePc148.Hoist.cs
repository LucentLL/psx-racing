using System;
using System.Collections.Generic;
using UnityEngine;
using PSXRacing.LifeSim;
using PSXRacing.OnFoot;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// The engine on the garage's hoist (HoistLook.Engine.cs), life148b-1229.
    ///   HoistRoom:  no pictures. Every car of the catalog in the bay beside every engine that can hang there: how much room is left to
    ///               the car, the shelves, the walls and the crane itself; and that the crane's leg stands clear of the front wheel.
    ///   ShotsHoist: the pictures, with a car of each kind and one whose engine has no model, in the garage and in the town.
    /// </summary>
    public static partial class LifePc148
    {
        /// <summary>A car whose engine is this model (null: one with none), a catalog row with a fine shell first.</summary>
        internal static CarSpec CarWith(string key, params string[] first)
        {
            CarSpec any = null;
            foreach (bool named in new[] { true, false })
                foreach (var spec in CarCatalog.All)
                {
                    var def = CarModelLibrary.LoadFor(spec);
                    if (def == null || named && Array.IndexOf(first, def.key) < 0) continue;
                    string k = EngineReal.Engine(EngineLibrary.Choose(spec, CarParts.PartsDef(def)));
                    if (Array.IndexOf(EngineReal.Engines, k) < 0) k = null;
                    if (k != key) continue;
                    if (named) return spec;
                    any = any ?? spec;
                }
            return any;
        }

        static GarageWorld HoistScene(CarSpec spec, out HoistLook hoist)
        {
            LifeSimManager.UseScratchSave("Life148");
            LifeSimManager.StartNewGame("Life148", 25, LifeRules.DefaultJobIndex);
            var s = LifeSimManager.State;
            LifeRules.SeedFallbackCar(s);
            s.ActiveCar.specId = spec.id;
            s.ActiveCar.upPower = 2; s.ActiveCar.upTires = 1; s.ActiveCar.upBrakes = 2;
            LifeSimManager.Save();
            OpenRoom();
            var world = UnityEngine.Object.FindFirstObjectByType<GarageWorld>();
            HoistLook.Expect(world.bays[0], s);
            world.PreviewBuild();
            HoistLook.Find(world.bays[0], world.rigMaterial);
            hoist = UnityEngine.Object.FindFirstObjectByType<HoistLook>();
            const System.Reflection.BindingFlags F = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            typeof(HoistLook).GetMethod("Start", F).Invoke(hoist, null);
            return world;
        }

        /// <summary>The surface of a thing as points, 5 mm apart or closer, in the frame of <paramref name="to"/>, inside the box.</summary>
        static void Points(Renderer r, Matrix4x4 to, Bounds box, List<Vector3> into)
        {
            var mf = r.GetComponent<MeshFilter>();
            var mesh = mf != null ? mf.sharedMesh : null;
            if (mesh == null) return;
            var m = to * r.transform.localToWorldMatrix;
            var v = mesh.vertices; for (int i = 0; i < v.Length; i++) v[i] = m.MultiplyPoint3x4(v[i]);
            var t = mesh.triangles;
            void Cut(Vector3 a, Vector3 b, Vector3 c)
            {
                Vector3 lo = Vector3.Min(a, Vector3.Min(b, c)), hi = Vector3.Max(a, Vector3.Max(b, c));
                if (hi.x < box.min.x || hi.y < box.min.y || hi.z < box.min.z || lo.x > box.max.x || lo.y > box.max.y || lo.z > box.max.z) return;
                float ab = (a - b).sqrMagnitude, bc = (b - c).sqrMagnitude, ca = (c - a).sqrMagnitude;
                if (Mathf.Max(ab, Mathf.Max(bc, ca)) < 36e-6f) { into.Add((a + b + c) / 3f); return; }
                if (ab >= bc && ab >= ca) { var m0 = (a + b) * 0.5f; Cut(a, m0, c); Cut(m0, b, c); }
                else if (bc >= ca) { var m0 = (b + c) * 0.5f; Cut(a, b, m0); Cut(a, m0, c); }
                else { var m0 = (c + a) * 0.5f; Cut(a, b, m0); Cut(m0, b, c); }
            }
            for (int i = 0; i + 2 < t.Length; i += 3) Cut(v[t[i]], v[t[i + 1]], v[t[i + 2]]);
        }

        /// <summary>The least distance between two sets of points, no more than <paramref name="far"/>, and where.</summary>
        static float Apart(List<Vector3> a, List<Vector3> b, float far, out Vector3 where)
        {
            where = Vector3.zero;
            var cell = new Dictionary<Vector3Int, List<Vector3>>();
            Vector3Int C(Vector3 p) => new Vector3Int(Mathf.FloorToInt(p.x / far), Mathf.FloorToInt(p.y / far), Mathf.FloorToInt(p.z / far));
            foreach (var p in a) { var k = C(p); if (!cell.TryGetValue(k, out var l)) cell[k] = l = new List<Vector3>(); l.Add(p); }
            float best = far * far;
            foreach (var p in b)
            {
                var k = C(p);
                for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) for (int z = -1; z <= 1; z++)
                    if (cell.TryGetValue(new Vector3Int(k.x + x, k.y + y, k.z + z), out var l))
                        foreach (var q in l) { float d = (q - p).sqrMagnitude; if (d < best) { best = d; where = p; } }
            }
            return Mathf.Sqrt(best);
        }

        /// <summary>For each centimeter of height and depth, how far a thing reaches to this side (+1 right, -1 left).</summary>
        static Dictionary<long, float> Reach(List<Vector3> p, int side)
        {
            var d = new Dictionary<long, float>();
            foreach (var q in p)
            {
                long k = Mathf.FloorToInt(q.y * 100f) * 100000L + Mathf.FloorToInt(q.z * 100f) + 50000;
                float x = q.x * side;
                if (!d.TryGetValue(k, out var was) || x > was) d[k] = x;
            }
            return d;
        }

        /// <summary>The room from the thing on the left to the one on the right, sideways (less than nothing: one is in the other).</summary>
        static float Between(Dictionary<long, float> leftsRight, Dictionary<long, float> rightsLeft, out string at)
        {
            float least = 9f; at = "";
            foreach (var kv in leftsRight)
                if (rightsLeft.TryGetValue(kv.Key, out var x) && -x - kv.Value < least)
                { least = -x - kv.Value; long y = kv.Key / 100000L, z = kv.Key % 100000L - 50000; at = "y " + (y / 100f).ToString("0.00") + " z " + (z / 100f).ToString("0.00"); }
            return least;
        }

        public static void HoistRoom()
        {
            bool failed = false;
            var specs = new Dictionary<string, CarSpec> { { EngineReal.I4FR, CarWith(EngineReal.I4FR, "fastback_96") }, { EngineReal.I4FF, CarWith(EngineReal.I4FF, "civic_eg") }, { EngineReal.I6FR, CarWith(EngineReal.I6FR) } };
            var engines = new Dictionary<string, List<Vector3>>();
            foreach (var kv in specs)
            {
                if (kv.Value == null) { Debug.LogError("[Life148] HOIST FAILED: no car for " + kv.Key); return; }
                var world = HoistScene(kv.Value, out var hoist);
                if (hoist == null || hoist.HungKey != kv.Key) { Debug.LogError("[Life148] HOIST FAILED: " + kv.Key + " does not hang for " + kv.Value.id); failed = true; continue; }
                var room = RoomIn(world); var back = room.inverse;
                var er = hoist.Hung.GetComponent<MeshRenderer>();
                Bounds B(Renderer r) { var b = new Bounds(back.MultiplyPoint3x4(r.bounds.center), Vector3.zero); foreach (var x in new[] { -1f, 1f }) foreach (var y in new[] { -1f, 1f }) foreach (var z in new[] { -1f, 1f }) b.Encapsulate(back.MultiplyPoint3x4(r.bounds.center + Vector3.Scale(r.bounds.extents, new Vector3(x, y, z)))); return b; }
                var box = B(er); var all = new List<Vector3>(); Points(er, back, box, all); engines[kv.Key] = all;
                var wide = box; wide.Expand(new Vector3(1.6f, 0.3f, 0.3f));
                Debug.Log($"[Life148] HOIST {kv.Key} for {kv.Value.id}: x {box.min.x:0.000}..{box.max.x:0.000} y {box.min.y:0.000}..{box.max.y:0.000} z {box.min.z:0.000}..{box.max.z:0.000}, {er.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3} triangles, {er.sharedMaterials.Length} material " +
                          $"({(er.sharedMaterial == CarEngineBay.EngineAssets.Get(kv.Key).material ? "the shared one" : "A COPY")}), picture {(hoist.transform.Find("EngineSprite").gameObject.activeSelf ? "STILL THERE" : "away")}, hung in steps of {HoistLook.HangSteps} ms");
                if (er.sharedMaterial != CarEngineBay.EngineAssets.Get(kv.Key).material || hoist.transform.Find("EngineSprite").gameObject.activeSelf) failed = true;
                // the crane (its own mesh: legs, mast, ram, boom, hook), the sling's chains, and all else in the room
                var crane = new List<Vector3>(); Points(hoist.transform.Find("HoistCrane").GetComponent<MeshRenderer>(), back, wide, crane);
                float c = Apart(all, crane, 0.04f, out var at);
                Debug.Log($"[Life148] HOIST {kv.Key} to the crane: {(c < 0.0399f ? c.ToString("0.000") + " m at " + at.ToString("0.00") : "over 4 cm")}"); failed |= c < 0.01f;
                var hall = new Bounds(new Vector3(-2.3f, 1f, -4.2f), new Vector3(1.0f, 2.1f, 1.9f)); var whole = new List<Vector3>(); Points(hoist.transform.Find("HoistCrane").GetComponent<MeshRenderer>(), back, hall, whole);
                var chain = new List<Vector3>(); Points(hoist.Hung.transform.Find("HoistSling").GetComponent<MeshRenderer>(), back, wide, chain);
                var above = chain.FindAll(p => p.y > box.max.y - 0.005f);
                c = Apart(all, chain, 0.02f, out at); float c2 = Apart(all, above, 0.05f, out var at2);
                Debug.Log($"[Life148] HOIST {kv.Key} sling: brackets {c * 1000f:0.0} mm from the metal at {at.ToString("0.00")}, chains {c2 * 1000f:0} mm at {at2.ToString("0.00")}"); failed |= c > 0.006f;
                all.AddRange(chain);   // (the flywheel with it)
                float least = 9f; string who = "";
                var right = Reach(all, 1);
                foreach (var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                {
                    if (!r.enabled || r.transform.IsChildOf(hoist.transform) || r.name == "Shadow" || !B(r).Intersects(hall)) continue;
                    bool car = Array.Exists(world.bays, x => r.transform.IsChildOf(x));
                    var pts = new List<Vector3>(); Points(r, back, hall, pts); pts.RemoveAll(p => p.y < 0.012f); if (pts.Count == 0) continue;
                    c = Apart(whole, pts, 0.03f, out at);
                    if (c < 0.0299f) Debug.Log($"[Life148] HOIST crane to {r.name}: {c:0.000} m at {at.ToString("0.00")}");
                    if (!car) failed |= c < 0.005f;
                    c = Apart(all, pts, 0.04f, out at);
                    if (c < 0.0399f) Debug.Log($"[Life148] HOIST {kv.Key} to {r.name}: {c:0.000} m at {at.ToString("0.00")}");
                    failed |= c < 0.01f;
                    if (car) continue;
                    float side = Between(right, Reach(pts, -1), out var w); if (side < least && side > -0.5f) { least = side; who = r.name + " " + w; }
                }
                Debug.Log($"[Life148] HOIST {kv.Key} to the right: {least:0.000} m to {who}");
            }
            // ---- every car there is, in the bay ----
            if (DeskShots.Env("PSX_LIFE148_ROOM", "Garage") == "Garage")
            {
                var world = HoistScene(specs[EngineReal.I4FF], out var hoist);
                var back = RoomIn(world).inverse;
                foreach (var r in world.bays[0].GetComponentsInChildren<Renderer>()) r.enabled = false;
                var leg = new List<Vector3>(); Points(hoist.transform.Find("HoistCrane").GetComponent<MeshRenderer>(), back, new Bounds(new Vector3(-2.5f, 0.08f, -4.2f), new Vector3(1.4f, 0.2f, 1.7f)), leg);
                var legL = Reach(leg, -1);
                var seen = new HashSet<string>(); var log = new List<(float d, string s)>(); var legs = new List<(float d, string s)>(); int n = 0;
                foreach (var spec in CarCatalog.All)
                {
                    var def = CarModelLibrary.LoadFor(spec);
                    if (def == null || !seen.Add(def.key + spec.widthMm + "/" + spec.lengthMm)) continue;
                    n++;
                    var shell = CarShell.Spawn(world.bays[0], def, 0, out _, owned: null, standsHere: false, widthMm: spec.widthMm, spec: spec);
                    if (shell == null) continue;
                    var pts = new List<Vector3>(); var low = new List<Vector3>();
                    var zone = new Bounds(new Vector3(-2.6f, 0.95f, -4.55f), new Vector3(1.4f, 1.1f, 1.0f)); var under = new Bounds(new Vector3(-2.7f, 0.08f, -4.2f), new Vector3(1.0f, 0.18f, 1.8f));
                    foreach (var r in shell.GetComponentsInChildren<MeshRenderer>()) { if (!r.enabled || r.name == "Shadow") continue; Points(r, back, zone, pts); Points(r, back, under, low); }
                    var carR = Reach(pts, 1);
                    foreach (var kv in engines) { float d = Between(carR, Reach(kv.Value, -1), out var at); if (d < 9f) log.Add((d, kv.Key + " " + def.key + " (" + spec.id + ") " + at)); }
                    float g = Between(Reach(low, 1), legL, out var w); if (g < 9f) legs.Add((g, def.key + " (" + spec.id + ") " + w));
                    UnityEngine.Object.DestroyImmediate(shell.gameObject);
                }
                log.Sort((a, b) => a.d.CompareTo(b.d)); legs.Sort((a, b) => a.d.CompareTo(b.d));
                Debug.Log($"[Life148] HOIST {n} cars in the bay; beside an engine: {log.FindAll(x => x.d < 0f).Count} of {log.Count} in it, {log.FindAll(x => x.d < 0.02f).Count} nearer than 2 cm; beside the crane's leg: {legs.FindAll(x => x.d < 0f).Count} of {legs.Count} in it. The nearest:");
                for (int i = 0; i < Mathf.Min(25, log.Count); i++) Debug.Log($"[Life148]   engine {log[i].d:0.000} {log[i].s}");
                for (int i = 0; i < Mathf.Min(25, legs.Count); i++) Debug.Log($"[Life148]   leg {legs[i].d:0.000} {legs[i].s}");
            }
            Debug.Log("[Life148] HOIST " + (failed ? "FAILED" : "ALL OK"));
        }

        public static void ShotsHoist()
        {
            foreach (var (tag, key, first) in new[] { ("sr20", EngineReal.I4FR, "fastback_96"), ("b18", EngineReal.I4FF, "civic_eg"), ("1jz", EngineReal.I6FR, "supra_a80"), ("picture", null, "mustang_fox") })
            {
                var spec = CarWith(key, first);
                if (spec == null) { Debug.LogError("[Life148] no car for " + tag); continue; }
                var world = HoistScene(spec, out var hoist);
                Debug.Log("[Life148] " + tag + ": " + spec.id + ", hangs " + (hoist != null ? hoist.HungKey ?? "the picture" : "NOTHING"));
                var cam = GameObject.Find("PSXCamera")?.GetComponent<Camera>(); if (cam == null) cam = Camera.main;
                UnityEngine.Object.FindFirstObjectByType<PSXGlobals>()?.SendMessage("Apply", SendMessageOptions.DontRequireReceiver);
                PSXScreenshotTool.HeightOverride = 900;
                var room = RoomIn(world); var back = room.inverse;
                Vector3 h = back.MultiplyPoint3x4(hoist.transform.Find("HoistCrane").TransformPoint(HoistLook.HookBowl)), mid = h + new Vector3(0f, -0.55f, 0f);
                string who = "hoist_" + (DeskShots.Env("PSX_LIFE148_ROOM", "") + "_").TrimStart('_') + tag + "_";
                void At(string name, Vector3 eye, Vector3 aim) => PSXScreenshotTool.ShotAs(cam, who + name, room.MultiplyPoint3x4(eye), Quaternion.LookRotation(room.MultiplyVector((aim - eye).normalized), Vector3.up));
                At("door", new Vector3(-2.75f, 1.62f, h.z - 1.75f), mid + Vector3.up * 0.1f);
                At("room", new Vector3(-3.0f, 2.05f, -5.9f), new Vector3(-2.35f, 0.75f, -2.6f));
                At("near", h + new Vector3(-0.42f, 0.06f, -0.95f), h + new Vector3(0f, -0.50f, 0f));
                At("sling", h + new Vector3(-0.30f, 0.12f, -0.55f), h + new Vector3(0f, -0.20f, 0f));
                At("legs", h + new Vector3(-0.35f, -0.95f, -1.35f), h + new Vector3(0.02f, -1.05f, 0f));
                At("behind", new Vector3(-2.52f, 1.62f, h.z + 1.75f), h + new Vector3(0f, -0.45f, 0f));
                PSXScreenshotTool.HeightOverride = 0;
            }
            Debug.Log("[Life148] HOIST PICTURES DONE");
        }
    }
}
