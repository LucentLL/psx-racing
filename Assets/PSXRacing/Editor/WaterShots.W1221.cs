using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// WATER-1221's frames and checks (the owner, 2026-12-21: "the new water assets are only used on Lake Lure, but
    /// not the river next to the road in Bat Cave/Chimney Rock. New water assets/physics not used in Charlotte or
    /// beach maps"). Sets for WaterShots.Run (PSX_WATERSHOT_SETS):
    ///   w1221phys   the shared water physics on a synthetic car (no scene): wading drag, a hub-deep ford, deep
    ///               water, a running river; numbers to PSXRacing_water1221_phys.txt
    ///   w1221lure   Lake Lure: every route station's road checked dry against the stage's water surfaces (no
    ///               phantom water on a bridge or a road); the Rocky Broad beside US 64/74A from the chase camera
    ///               and the driver's eye: CLASSIC | HD as PC135 draws it | HD with LAB river2
    ///   w1221beach  Emerald Isle's surf (STAGED, the beach) and Bogue Sound from the Langston deck (driver's eye):
    ///               the classic sea | the HD water (LAB seahd)
    ///   w1221city   Charlotte, the lane beside Lake Wylie and the bridge over it: CLASSIC | HD; the city tiles'
    ///               water surfaces built and every nearby road point checked dry
    /// Frames: Screenshots\water\&lt;pose&gt;_&lt;variant&gt;_&lt;hd|base&gt;.png.
    /// </summary>
    public static partial class WaterShots
    {
        static StringBuilder w1221Log;

        static void W1221Note(string s) { w1221Log ??= new StringBuilder(); w1221Log.AppendLine(s); Debug.Log("[W1221] " + s); }

        static void W1221Flush()
        {
            if (w1221Log == null) return;
            File.WriteAllText(Path.Combine(Directory.GetParent(Application.dataPath).FullName, "PSXRacing_water1221.txt"), w1221Log.ToString());
        }

        // ------------------------------------------------------------------ physics
        static void W1221Phys()
        {
            var keepMode = Physics.simulationMode;
            bool keepOn = WaterBodies.PhysicsOn; WaterBodies.PhysicsOn = true;
            Physics.simulationMode = SimulationMode.Script;
            var made = new List<Object>();
            try
            {
                W1221Note("PHYSICS (synthetic sled car 1280 kg, frictionless on its bed, so only the water slows it):");
                W1221PhysCase(made, "dry (no water)", bedY: -0.5f, waterY: float.NaN, flow: Vector2.zero, v0: 15f, seconds: 3f);
                W1221PhysCase(made, "ford 0.20 m deep", bedY: -0.2f, waterY: 0f, flow: Vector2.zero, v0: 15f, seconds: 3f);
                W1221PhysCase(made, "ford 0.50 m deep (over the sills)", bedY: -0.5f, waterY: 0f, flow: Vector2.zero, v0: 15f, seconds: 3f);
                W1221PhysCase(made, "lake 3 m deep, driven in at 54 km/h", bedY: -3f, waterY: 0f, flow: Vector2.zero, v0: 15f, seconds: 5f);
                W1221PhysCase(made, "river 0.6 m deep running 2 m/s across, car parked", bedY: -0.6f, waterY: 0f, flow: new Vector2(2f, 0f), v0: 0f, seconds: 6f);
            }
            finally
            {
                foreach (var o in made) if (o != null) Object.DestroyImmediate(o);
                Physics.simulationMode = keepMode; WaterBodies.PhysicsOn = keepOn;
                W1221Flush();
            }
        }

        static void W1221PhysCase(List<Object> made, string what, float bedY, float waterY, Vector2 flow, float v0, float seconds)
        {
            var slick = new PhysicsMaterial("slick") { dynamicFriction = 0f, staticFriction = 0f, frictionCombine = PhysicsMaterialCombine.Minimum };
            made.Add(slick);
            var bed = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bed.name = "~w1221bed"; made.Add(bed);
            bed.transform.position = new Vector3(5000f, bedY - 0.5f, 5000f);
            bed.transform.localScale = new Vector3(400f, 1f, 400f);
            bed.GetComponent<Collider>().sharedMaterial = slick;
            WaterSurface ws = null;
            if (!float.IsNaN(waterY))
            {
                var wgo = new GameObject("~w1221water"); made.Add(wgo);
                ws = wgo.AddComponent<WaterSurface>();
                // a 400 m square at waterY, its flow as the contract's uv2
                var m = new Mesh();
                m.vertices = new[] { new Vector3(4800f, waterY, 4800f), new Vector3(5200f, waterY, 4800f), new Vector3(4800f, waterY, 5200f), new Vector3(5200f, waterY, 5200f) };
                m.triangles = new[] { 0, 2, 3, 0, 3, 1 };
                m.SetUVs(1, new List<Vector2> { flow, flow, flow, flow });
                made.Add(m);
                ws.Build(m, Matrix4x4.identity, 4f);
                WaterBodies.Add(ws);
            }
            var car = new GameObject("~w1221car"); made.Add(car);
            var rb = car.AddComponent<Rigidbody>();
            rb.mass = 1280f; rb.linearDamping = 0f; rb.angularDamping = 0.05f; rb.interpolation = RigidbodyInterpolation.None;
            var box = car.AddComponent<BoxCollider>();
            box.size = new Vector3(1.75f, 0.9f, 4.3f); box.center = new Vector3(0f, 0.3f, 0f); box.sharedMaterial = slick;
            var cc = car.AddComponent<CarController>();
            cc.wheelRadius = 0.31f;
            for (int i = 0; i < 4; i++)
            {
                var h = new GameObject("hub" + i).transform;
                h.SetParent(car.transform, false);
                h.localPosition = new Vector3(i % 2 == 0 ? -0.75f : 0.75f, 0.16f, i < 2 ? 1.3f : -1.3f);   // contact patch = the box's bottom
                cc.wheelHubs[i] = h;
            }
            // the sled's box bottom (local -0.15) on the bed: the hubs' contact patches 0.16 m under that (as the real
            // cars' sills stand over the road)
            car.transform.position = new Vector3(5000f, bedY + 0.15f + 0.02f, 4900f);
            rb.linearVelocity = new Vector3(0f, 0f, v0);
            Physics.SyncTransforms();
            float dt = 0.02f, t = 0f, dist = 0f, peakDrag = 0f, peakLift = 0f, maxSpeed = 0f;
            var marks = new List<string>();
            float next = 0.5f; float start = car.transform.position.z;
            float stopAt = -1f;
            while (t < seconds)
            {
                WaterBodies.Apply(cc, rb, dt);
                Physics.Simulate(dt);
                t += dt;
                var r = WaterBodies.LastFor(cc);
                peakDrag = Mathf.Max(peakDrag, r.dragN); peakLift = Mathf.Max(peakLift, r.liftN);
                maxSpeed = Mathf.Max(maxSpeed, rb.linearVelocity.magnitude);
                if (stopAt < 0f && v0 > 0f && rb.linearVelocity.z < 0.5f) stopAt = t;
                if (t >= next - 1e-4f)
                {
                    marks.Add($"{t:0.0}s v=({rb.linearVelocity.x:0.00},{rb.linearVelocity.y:0.00},{rb.linearVelocity.z:0.00}) m/s y={car.transform.position.y - bedY:0.00} over the bed, wheel depth {r.wheelDepth:0.00} body {r.bodyDepth:0.00}");
                    next += 0.5f;
                }
            }
            dist = car.transform.position.z - start;
            W1221Note($"  {what}: from {v0 * 3.6f:0} km/h, after {seconds:0.0} s travelled {dist:0.0} m along, " +
                      (stopAt > 0f ? $"down to walking pace at {stopAt:0.00} s, " : "") +
                      $"drift across {car.transform.position.x - 5000f:0.0} m, peak water drag {peakDrag / 1000f:0.0} kN ({peakDrag / (rb.mass * 9.81f):0.00} g), peak lift {peakLift / 1000f:0.0} kN ({peakLift / (rb.mass * 9.81f):0.00} of its weight), fastest {maxSpeed:0.0} m/s");
            foreach (var s in marks) W1221Note("      " + s);
            if (ws != null) WaterBodies.Remove(ws);
        }

        /// <summary>Frame cost OLD vs NEW at the camera's current pose: the whole render at 1080 lines, alternating,
        /// drained each time (the GPU's work inside the clock), 30 each, medians.</summary>
        static void W1221Time(Camera cam, string name, System.Action setOld, System.Action setNew)
        {
            var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point };
            rt.Create();
            var one = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            var a = new List<double>(); var b = new List<double>();
            var sw = new System.Diagnostics.Stopwatch();
            for (int i = 0; i < 70; i++)
            {
                bool nu = (i & 1) == 1;
                if (nu) setNew(); else setOld();
                sw.Restart(); Submit(cam, rt); Drain(rt, one); sw.Stop();
                if (i >= 10) (nu ? b : a).Add(sw.Elapsed.TotalMilliseconds);
            }
            setOld();
            W1221Note($"  COST {name}: OLD {Median(a):0.00} ms, NEW {Median(b):0.00} ms per 1920x1080 render (median of {a.Count}; the shared GPU's noise is a few tenths)");
            Object.DestroyImmediate(one); rt.Release(); Object.DestroyImmediate(rt);
        }

        // ------------------------------------------------------------------ Lake Lure
        static List<WaterSurface> W1221Surfaces(IEnumerable<Renderer> waters, System.Func<Renderer, float> cellFor)
        {
            var list = new List<WaterSurface>();
            foreach (var r in waters)
            {
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                var s = r.GetComponent<WaterSurface>();
                bool baked = s != null;
                if (!baked)
                {
                    s = r.gameObject.AddComponent<WaterSurface>();
                    if (r.name == "Sea") s.SetFlat(r.bounds, 8f);
                    else if (mf.sharedMesh.isReadable) s.Build(mf.sharedMesh, r.transform.localToWorldMatrix, cellFor(r));
                }
                WaterBodies.Add(s);
                list.Add(s);
            }
            return list;
        }

        static void W1221Lure()
        {
            TrackCatalog.TrackDef def = null;
            foreach (var d0 in TrackCatalog.Scened) if (d0.id == "LakeLure") def = d0;
            if (def == null || !PSXScreenshotTool.Open(def, out var cam, out var car)) { W1221Note("LAKE LURE: cannot open"); W1221Flush(); return; }
            var sun = GameObject.Find("Sun")?.GetComponent<Light>();
            var globals = Object.FindAnyObjectByType<PSXGlobals>();
            var path = Object.FindAnyObjectByType<TrackPath>();
            QuietKeepCar();
            var waters = WaterRenderers();
            var riverR = waters.FindAll(r => r.sharedMaterial != null && r.sharedMaterial.name.Contains("River")).ToArray();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var surfs = W1221Surfaces(waters, r => r.sharedMaterial != null && r.sharedMaterial.name.Contains("River") ? 3f : 4f);
            int cells = 0; foreach (var s in surfs) cells += s.cols * s.rows;
            W1221Note($"LAKE LURE: {waters.Count} water renderers ({riverR.Length} river), {surfs.Count} surfaces, {cells} cells, built in {clock.ElapsedMilliseconds} ms");
            // THE GATE: no road under water (a bridge over the river, the lake road)
            int wet = 0, over = 0; float worst = 0f; int worstI = -1;
            float metresPer = path.TotalLength / Mathf.Max(1, path.Count - 1);
            for (int i = 0; i < path.Count; i++)
            {
                Vector3 p = path.GetPoint(i);
                if (!WaterBodies.SurfaceAt(p, out float wy)) continue;
                over++;
                if (wy > p.y + 0.02f) { wet++; if (wy - p.y > worst) { worst = wy - p.y; worstI = i; } }
            }
            W1221Note($"  road dry check: {path.Count} stations, {over} over a water surface's footprint (bridges, the lake shore), {wet} with the water ABOVE the road" +
                      (wet > 0 ? $" (worst {worst:0.00} m at wp {worstI}, {worstI * metresPer:0} m)" : "") + (wet == 0 ? " - PASS" : " - FAIL"));
            // the river's own numbers along the road
            int n = path.Count;
            var poses = new List<Drive>();
            foreach (var (from, to, name, what) in new[] { (0.56f, 0.80f, "r_gorge", "the Rocky Broad beside US 64/74A, Chimney Rock to the gorge"),
                                                           (0.80f, 1.00f, "r_batcave", "the Rocky Broad beside the road at the Bat Cave end") })
            {
                int best = -1; float bestSh = 0f;
                for (int i = Mathf.Max(2, (int)(n * from)); i < Mathf.Min(n - 3, (int)(n * to)); i += 8)
                {
                    var d = W1221At(path, i, name, what, metresPer);
                    PlaceCar(car, d.road, d.fwd);
                    ChaseCamera.SteadyPose(ChaseCamera.View.Chase, 16f / 9f, 0f, ChaseCamera.DefaultSpeedFullMps, car.transform,
                                           ChaseCamera.FrameOf(car), default, out Vector3 eye, out Quaternion look, out float fov, out float shift);
                    float sh = WaterShare(cam, eye, look, fov, shift, riverR);
                    if (sh > bestSh) { bestSh = sh; best = i; }
                }
                if (best < 0) { W1221Note($"  {name}: no station shows the river"); continue; }
                var p = W1221At(path, best, name, what, metresPer);
                float dsh = ScorePose(cam, car, ref p, riverR, out float csh);
                p.what += $"; river in view: chase {csh * 100f:0}%, driver {dsh * 100f:0}%";
                poses.Add(p);
                W1221Note($"  pose {name}: {p.what}");
            }
            foreach (var p in poses)
            {
                foreach (var (hour, chase) in new[] { ("NOON", true), ("SUNSET", false) })
                    foreach (var (variant, classic, r2) in new[] { ("classic", true, false), ("hd", false, false), ("hdr2", false, true) })
                    {
                        WaterLook.ForceClassic = classic; WaterLook.River2 = r2;
                        var q = p; q.name = p.name + "_" + variant;
                        ShootDrive(cam, q, hour, false, true, chase, car, globals, sun, path, def);
                    }
                WaterLook.ForceClassic = false; WaterLook.River2 = WaterLook.River2Default;
                PlaceCar(car, p.road, p.fwd);
                ChaseCamera.SteadyPose(ChaseCamera.View.Chase, 16f / 9f, 0f, ChaseCamera.DefaultSpeedFullMps, car.transform, ChaseCamera.FrameOf(car), default, out Vector3 ce, out Quaternion cl, out float cf, out float cs);
                cam.transform.SetPositionAndRotation(ce, cl); cam.fieldOfView = cf; cam.aspect = 16f / 9f; cam.ResetProjectionMatrix();
                WaterLook.ForceCamera = cam; WaterLook.ForceTier = 2;
                W1221Time(cam, p.name + " chase, river2", () => WaterLook.River2 = false, () => WaterLook.River2 = true);
                W1221Time(cam, p.name + " chase, classic vs HD+river2 (the tier a phone never gets)", () => WaterLook.ForceClassic = true, () => { WaterLook.ForceClassic = false; WaterLook.River2 = true; });
                WaterLook.ForceClassic = false; WaterLook.River2 = WaterLook.River2Default;
            }
            foreach (var s in surfs) WaterBodies.Remove(s);
            W1221Flush();
        }

        static Drive W1221At(TrackPath path, int i, string name, string what, float metresPer)
        {
            Vector3 at = path.GetPoint(i);
            Vector3 f = path.GetPoint(Mathf.Min(path.Count - 1, i + 2)) - path.GetPoint(Mathf.Max(0, i - 2)); f.y = 0f; f.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, f).normalized;
            return new Drive { name = name, road = at + right * (path.roadWidth * 0.25f), fwd = f, pitch = -2f, waterY = float.NaN,
                               what = $"wp {i} ({i * metresPer:0} m along the stage), {what}" };
        }

        // ------------------------------------------------------------------ the beach
        static void W1221Beach()
        {
            foreach (var id in new[] { "EmeraldIsle", "LangstonBridge" })
            {
                if (!OpenStage(id, out var cam, out var sun, out var globals, out var path)) { W1221Note(id + ": cannot open"); continue; }
                var sea = GameObject.Find("Sea")?.GetComponent<Renderer>();
                if (sea == null) { W1221Note(id + ": no Sea"); continue; }
                ApplyLook(sea, PSXRacingBuilder.WaterPreset.Sea);
                float seaY = sea.bounds.center.y;
                var surfs = W1221Surfaces(new[] { sea }, r => 8f);
                int wet = 0;
                for (int i = 0; i < path.Count; i++) { Vector3 p = path.GetPoint(i); if (WaterBodies.SurfaceAt(p, out float wy) && wy > p.y + 0.02f) wet++; }
                W1221Note($"{id}: sea at y {seaY:0.00}; road dry check {path.Count} stations, {wet} under the sea's surface {(wet == 0 ? "- PASS" : "- FAIL")}");
                var shots = new List<(string name, Vector3 eye, Vector3 dir, float pitch, string what)>();
                if (id == "EmeraldIsle")
                {
                    int bestI = -1; float bestD = 1e9f; Vector3 edge = Vector3.zero;
                    for (int i = 5; i < path.Count - 5; i += 6)
                    {
                        Vector3 pt = path.GetPoint(i);
                        for (float m = 30f; m < 900f; m += 10f)
                        {
                            if (!Physics.Raycast(pt + Vector3.back * m + Vector3.up * 80f, Vector3.down, out RaycastHit hh, 200f)) continue;
                            if (hh.point.y > seaY + 0.05f) continue;
                            if (m < bestD) { bestD = m; bestI = i; edge = pt + Vector3.back * m; }
                            break;
                        }
                    }
                    if (bestI >= 0)
                    {
                        Vector3 beach = edge + Vector3.forward * 25f;
                        beach.y = Ground(beach, seaY + 30f) + 1.7f;
                        shots.Add(("b_surf", beach, Vector3.back, -5f, $"STAGED: standing on the beach 25 m from the water, {bestD:0} m south of wp {bestI}"));
                        Vector3 rd = path.GetPoint(bestI); Vector3 eye = rd + Vector3.up * DriverEyeM;
                        shots.Add(("b_road", eye, (Vector3.back * 0.9f + Vector3.right * 0.4f).normalized, -1f, $"DRIVER'S EYE on Emerald Drive at wp {bestI}, looking toward the ocean"));
                    }
                }
                else
                {
                    int crest = 0, low = 0;
                    for (int i = 0; i < path.Count; i++) { if (path.GetPoint(i).y > path.GetPoint(crest).y) crest = i; if (path.GetPoint(i).y < path.GetPoint(low).y) low = i; }
                    int mid = (crest * 2 + low) / 3;
                    Vector3 at = path.GetPoint(mid);
                    Vector3 fwd = path.GetTangent(mid); fwd.y = 0f; fwd.Normalize();
                    Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
                    shots.Add(("b_sound", at + Vector3.up * DriverEyeM + right * 1.5f, (right * 0.7f + fwd * 0.7f).normalized, -6f,
                               $"DRIVER'S EYE on the Langston deck wp {mid} ({at.y - seaY:0.0} m over the sound), looking out over it"));
                }
                foreach (var s in shots)
                    foreach (var hour in new[] { "NOON", "SUNSET" })
                    {
                        SetHour(hour, false, sun, globals);
                        foreach (var (variant, seaOn) in new[] { ("classic", false), ("hd", true) })
                        {
                            WaterLook.SeaOn = seaOn; WaterLook.Refresh(false);
                            var sm = sea.sharedMaterial;
                            W1221Note($"    {s.name} {variant}: SeaOn {WaterLook.SeaOn} On {WaterLook.On} ActiveHere {WaterLook.ActiveHere()} keyword {Shader.IsKeywordEnabled(WaterLook.Keyword)} sea shader {sm?.shader?.name} queue {sm?.renderQueue} ocean {(sm != null && sm.HasProperty("_OceanWaves") ? sm.GetFloat("_OceanWaves") : -1f)} localKw [{(sm != null ? string.Join(",", sm.shaderKeywords) : "")}]");
                            Shoot(cam, $"{s.name}_{hour.ToLowerInvariant()}_{variant}", s.eye, s.dir, s.pitch);
                        }
                        W1221Note($"  {s.name} {hour}: {s.what}");
                    }
                if (shots.Count > 0)
                {
                    SetHour("NOON", false, sun, globals);
                    var s0 = shots[0];
                    cam.transform.SetPositionAndRotation(s0.eye, Quaternion.LookRotation(s0.dir) * Quaternion.Euler(-s0.pitch, 0f, 0f));
                    WaterLook.ForceCamera = cam; WaterLook.ForceTier = 2;
                    W1221Time(cam, id + " " + s0.name + ", seahd", () => { WaterLook.SeaOn = false; WaterLook.Refresh(false); }, () => { WaterLook.SeaOn = true; WaterLook.Refresh(false); });
                }
                WaterLook.SeaOn = WaterLook.SeaDefault; WaterLook.Refresh(false);
                foreach (var s in surfs) WaterBodies.Remove(s);
            }
            W1221Flush();
        }

        // ------------------------------------------------------------------ Charlotte
        static void W1221City()
        {
            var def = TrackCatalog.At(TrackCatalog.IndexOf("Charlotte"));
            if (def.id != "Charlotte" || !PSXScreenshotTool.Open(def, out var cam, out var car)) { W1221Note("CHARLOTTE: did not open"); W1221Flush(); return; }
            var world = Object.FindAnyObjectByType<CityWorld>();
            var map = CityMap.Get();
            var sun = GameObject.Find("Sun")?.GetComponent<Light>();
            var globals = Object.FindAnyObjectByType<PSXGlobals>();
            var path = Object.FindAnyObjectByType<TrackPath>();
            QuietKeepCar();
            PSXRacingBuilder.EnsureCityTextures();
            PSXRacingBuilder.CityWaterMat();
            RaceHandoff.CalendarDay = ColourSpots.DayIn(Season.Summer);
            CityMap.Water wylie = null;
            foreach (var w in map.waters)
                if (w.lake && (w.name ?? "").Contains("Wylie") && (wylie == null || Area(w) > Area(wylie))) wylie = w;
            SetHour("NOON", false, sun, globals);
            var poses = new List<Drive>();
            if (wylie != null)
                foreach (bool onBridge in new[] { true })
                {
                    var cands = LanesBy(map, wylie, onBridge, 4);
                    Drive best = default; float bestSc = -1f;
                    foreach (var c0 in cands)
                    {
                        var c = c0;
                        world.DropAll();
                        world.EnsureRing(c.road + c.fwd * 60f, 1);
                        float sh = ScorePose(cam, car, ref c, WaterRenderers().ToArray(), out float csh);
                        float score = sh + 0.5f * csh;
                        if (score > bestSc) { bestSc = score; best = c; best.what += $"; water in view: driver {sh * 100f:0}%, chase {csh * 100f:0}%"; }
                    }
                    if (bestSc < 0f) continue;
                    best.name = onBridge ? "c_wylie_bridge" : "c_wylie_lane";
                    poses.Add(best);
                }
            // a road bridge over a mapped stream (round 2: by data): the first of these with water in view
            foreach (var want in new[] { "Little Sugar Creek", "Briar Creek", "Irwin Creek", "Sugar Creek", "Catawba River" })
            {
                bool got = false;
                foreach (var w in map.waters)
                {
                    if (w.lake || w.ravine || (w.name ?? "") != want) continue;
                    var cands = LanesBy(map, w, true, 6);
                    if (cands.Count == 0) cands = LanesBy(map, w, false, 4);
                    Drive best = default; float bestSc = -1f;
                    foreach (var c0 in cands)
                    {
                        var c = c0;
                        world.DropAll();
                        world.EnsureRing(c.road + c.fwd * 60f, 1);
                        float sh = ScorePose(cam, car, ref c, WaterRenderers().ToArray(), out float csh);
                        float score = sh + 0.5f * csh;
                        if (score > bestSc) { bestSc = score; best = c; best.what += $"; water in view: driver {sh * 100f:0}%, chase {csh * 100f:0}%"; }
                    }
                    W1221Note($"  stream '{want}': {cands.Count} candidate lanes, best water share {bestSc * 100f:0.0}%");
                    if (bestSc <= 0.004f) continue;
                    best.name = "c_stream";
                    poses.Add(best);
                    got = true;
                    break;
                }
                if (got) break;
            }
            foreach (var p in poses)
            {
                world.DropAll();
                world.EnsureRing(p.road + p.fwd * 60f, 2);
                var waters = WaterRenderers();
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var surfs = W1221Surfaces(waters, r => 2f);
                long ms = clock.ElapsedMilliseconds;
                int wet = 0, pts = 0;
                foreach (var e in map.edges)
                {
                    var a = e.PointAt(0f);
                    if (Vector2.Distance(a, new Vector2(p.road.x, p.road.z)) > 600f + e.length) continue;
                    for (float s = 0f; s <= e.length; s += 8f)
                    {
                        var q = e.PointAt(s);
                        if (Vector2.Distance(q, new Vector2(p.road.x, p.road.z)) > 600f) continue;
                        pts++;
                        if (WaterBodies.SurfaceAt(new Vector3(q.x, 0f, q.y), out float wy) && wy > e.YAt(s) + 0.05f) wet++;
                    }
                }
                W1221Note($"CHARLOTTE {p.name}: {p.what}; {waters.Count} water renderers -> {surfs.Count} surfaces in {ms} ms; road dry check {pts} points within 600 m, {wet} under water {(wet == 0 ? "- PASS" : "- look")}");
                foreach (var hour in new[] { "NOON", "SUNSET" })
                    foreach (var (variant, classic) in new[] { ("classic", true), ("hd", false) })
                    {
                        WaterLook.ForceClassic = classic;
                        var q = p; q.name = p.name + "_" + variant;
                        ShootDrive(cam, q, hour, false, true, hour == "NOON", car, globals, sun, path, def);
                    }
                WaterLook.ForceClassic = false;
                // LAB cityflow: the tiles' water given depth and flow, as a play load does with the row NEW
                var shares = new List<string>();
                foreach (var r in waters)
                {
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf != null && mf.sharedMesh != null && mf.sharedMesh.isReadable) shares.Add($"{WaterBodies.CityWaterContract(mf.sharedMesh) * 100f:0}%");
                }
                W1221Note($"  cityflow: running share of each tile's water triangles: {string.Join(", ", shares)}");
                foreach (var s in surfs) WaterBodies.Remove(s);
                foreach (var r in waters) { var ws = r.GetComponent<WaterSurface>(); if (ws != null) Object.DestroyImmediate(ws); }
                surfs = W1221Surfaces(waters, r => 2f);
                int flowing = 0; foreach (var s in surfs) if (s.flow != null) flowing++;
                W1221Note($"  cityflow: {flowing} of {surfs.Count} tile surfaces carry a flow for the physics");
                foreach (var hour in new[] { "NOON", "SUNSET" })
                {
                    var q = p; q.name = p.name + "_hdr2";
                    ShootDrive(cam, q, hour, false, true, hour == "NOON", car, globals, sun, path, def);
                }
                {
                    SetHour("NOON", false, sun, globals);
                    PlaceCar(car, p.road, p.fwd);
                    ChaseCamera.SteadyPose(ChaseCamera.View.Chase, 16f / 9f, 0f, ChaseCamera.DefaultSpeedFullMps, car.transform, ChaseCamera.FrameOf(car), default, out Vector3 ce, out Quaternion cl, out float cf, out float cs);
                    cam.transform.SetPositionAndRotation(ce, cl); cam.fieldOfView = cf; cam.aspect = 16f / 9f; cam.ResetProjectionMatrix();
                    WaterLook.ForceCamera = cam; WaterLook.ForceTier = 2;
                    W1221Time(cam, p.name + " chase, classic vs HD + cityflow (the ring of tiles loaded)", () => WaterLook.ForceClassic = true, () => WaterLook.ForceClassic = false);
                    WaterLook.ForceClassic = false;
                }
                foreach (var s in surfs) WaterBodies.Remove(s);
            }
            W1221Flush();
        }
    }
}
