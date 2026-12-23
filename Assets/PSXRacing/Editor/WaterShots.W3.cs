using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// WATER3-1221's frames, drawn as the PC draws them (PCLook: the HD tier, mesh trees, the player's occlusion, eight
    /// bits, 1920x1080). Every camera is one the game can put there: the chase rig behind the car, or the driver's eye.
    ///   w3beach   Emerald Isle's ocean beach, the car on the sand: along the wash, and turned to the sea. The scene is
    ///             whichever is built (PSX_W3_TAG says old or new shore); classic sea | HD sea; noon, one at sunset
    ///   w3river   the Rocky Broad beside US 64/74A from the chase camera and the driver's eye: LAB rapids off | on
    ///   w3city    a Charlotte creek from the car: as a play load stands it up with the rows off | on
    /// Frames: Screenshots\water\w3_&lt;pose&gt;_&lt;view&gt;_&lt;hour&gt;_&lt;variant&gt;.png; the costs and every pose in PSXRacing_water1221.txt.
    /// </summary>
    public static partial class WaterShots
    {
        static string W3Tag => Env("PSX_W3_TAG", "new");

        static void W3Shot(Camera cam, string name, Vector3 eye, Quaternion rot, float fov, float shift, GameObject car, PSXGlobals globals, Light sun,
                           TrackPath path, TrackCatalog.TrackDef def, CityWorld world, string note)
        {
            cam.transform.SetPositionAndRotation(eye, rot);
            cam.fieldOfView = fov;
            cam.aspect = 1920f / 1080f;
            if (Mathf.Abs(shift) > 1e-5f) cam.projectionMatrix = ChaseCamera.ShiftedProjection(fov, cam.aspect, cam.nearClipPlane, cam.farClipPlane, shift);
            else cam.ResetProjectionMatrix();
            if (globals != null && car != null)
            {
                globals.adapt = ExposureAdapt.SteadyFor(eye, car.transform, sun != null ? -sun.transform.forward : Vector3.up, globals.night, path, def, globals.dayFill);
                globals.Apply();
            }
            WaterLook.ForceCamera = cam; WaterLook.ForceTier = 2;
            WetReflections.PreviewSet(cam, 1);
            SunShadows.RenderFor(cam);
            PCLook.Trees(cam, world);
            var tex = PCLook.Shot(cam, 1920, 1080);
            File.WriteAllBytes(Path.Combine(dir, "w3_" + name + ".png"), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            cam.ResetProjectionMatrix(); cam.ResetAspect();
            W1221Note($"    w3_{name}: {note}; eye {eye} fov {fov:0}; HD water {(Shader.IsKeywordEnabled(WaterLook.Keyword) ? "on" : "off")}, river2 {Shader.GetGlobalFloat("_PSXWaterRiver2"):0}, rapids {(WaterLook.Rapids ? "on" : "off")}, wind {Shader.GetGlobalVector("_PSXWaterWind")}");
        }

        /// <summary>The car standing on the ground there as its wheels would (the ground's own tilt), facing <paramref name="fwd"/>.</summary>
        static void W3Place(GameObject car, Vector3 on, Vector3 fwd, float top)
        {
            fwd.y = 0f; fwd.Normalize();
            car.transform.position += Vector3.up * 900f; Physics.SyncTransforms();   // (out of its own ground probes)
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            float gf = Ground(on + fwd * 1.4f, top), gb = Ground(on - fwd * 1.4f, top), gl = Ground(on - right * 0.8f, top), gr = Ground(on + right * 0.8f, top);
            Vector3 f = (fwd * 2.8f + Vector3.up * (gf - gb)).normalized, r = (right * 1.6f + Vector3.up * (gr - gl)).normalized;
            Vector3 up = Vector3.Cross(f, r).normalized; if (up.y < 0f) up = -up;
            var rot = Quaternion.LookRotation(f, up);
            var at = new Vector3(on.x, (gf + gb + gl + gr) * 0.25f, on.z) + up * 0.35f;
            var cc = car.GetComponent<CarController>();
            if (cc != null) cc.TeleportTo(at, rot); else car.transform.SetPositionAndRotation(at, rot);
            Physics.SyncTransforms();
        }

        /// <summary>The chase frame and the driver's eye from where the car stands now.</summary>
        static void W3Both(Camera cam, GameObject car, string name, string variant, string hour, float yaw, float pitch, bool driver, PSXGlobals globals, Light sun,
                           TrackPath path, TrackCatalog.TrackDef def, CityWorld world, string what)
        {
            CarReflections.CaptureNow(car.transform, cam);
            ChaseCamera.SteadyPose(ChaseCamera.View.Chase, 16f / 9f, 0f, ChaseCamera.DefaultSpeedFullMps, car.transform, ChaseCamera.FrameOf(car), default,
                                   out Vector3 eye, out Quaternion look, out float fov, out float shift);
            // no car in the picture unless its HD sheet is here (PSX_W3_CAR=1): the low-poly one is not what he drives
            var rs = car.GetComponentsInChildren<Renderer>(true);
            var was = new bool[rs.Length];
            bool show = Env("PSX_W3_CAR", "0") == "1";
            for (int k = 0; k < rs.Length; k++) { was[k] = rs[k].forceRenderingOff; if (!show) rs[k].forceRenderingOff = true; }
            W3Shot(cam, $"{name}_chase_{hour.ToLowerInvariant()}_{variant}", eye, look, fov, shift, car, globals, sun, path, def, world, "CHASE CAMERA (the game's rig at rest" + (show ? "" : ", the car hidden") + "), " + what);
            if (!driver) { for (int k = 0; k < rs.Length; k++) rs[k].forceRenderingOff = was[k]; return; }
            for (int k = 0; k < rs.Length; k++) rs[k].forceRenderingOff = true;
            Vector3 e = car.transform.position + Vector3.up * (DriverEyeM - 0.35f) - car.transform.right * 0.35f;
            Vector3 flat = car.transform.forward; flat.y = 0f;
            var q = Quaternion.LookRotation(Quaternion.Euler(0f, yaw, 0f) * flat.normalized) * Quaternion.Euler(-pitch, 0f, 0f);
            W3Shot(cam, $"{name}_driver_{hour.ToLowerInvariant()}_{variant}", e, q, 60f, 0f, car, globals, sun, path, def, world, $"DRIVER'S EYE, looking {yaw:0} deg off the car's nose, " + what);
            for (int k = 0; k < rs.Length; k++) rs[k].forceRenderingOff = was[k];
        }

        // ------------------------------------------------------------------ the ocean beach
        static void W3Beach()
        {
            TrackCatalog.TrackDef def = null;
            foreach (var d0 in TrackCatalog.Scened) if (d0.id == "EmeraldIsle") def = d0;
            if (def == null || !PSXScreenshotTool.Open(def, out var cam, out var car)) { W1221Note("EMERALD ISLE: cannot open"); W1221Flush(); return; }
            var sun = GameObject.Find("Sun")?.GetComponent<Light>();
            var globals = Object.FindAnyObjectByType<PSXGlobals>();
            var path = Object.FindAnyObjectByType<TrackPath>();
            QuietKeepCar();
            PCLook.On(w1221Log ??= new System.Text.StringBuilder());
            var sea = GameObject.Find("Sea")?.GetComponent<Renderer>();
            if (sea == null) { W1221Note("EMERALD ISLE: no Sea"); W1221Flush(); return; }
            ApplyLook(sea, PSXRacingBuilder.WaterPreset.Sea);
            float seaY = sea.bounds.center.y;
            var strip = GameObject.Find(PSXRacingBuilder.SurfObjectName);
            var mesh = sea.GetComponent<MeshFilter>()?.sharedMesh;
            W1221Note($"EMERALD ISLE, {W3Tag} shore: sea at y {seaY:0.00}, its mesh {(mesh != null && mesh.colors32.Length > 0 ? "carries" : "HAS NO")} depth and openness; surf strip {(strip != null ? strip.transform.childCount + " pieces" : "none")}");
            float top = seaY + 40f;
            // the beach: a third of the way along, the waterline south of the road
            foreach (float share in new[] { 0.34f, 0.62f, 0.5f })
            {
                Vector3 p = path.GetPoint(Mathf.RoundToInt(path.Count * share));
                float line = -1f;
                for (float m = 60f; m < 640f; m += 0.5f)
                    if (Ground(p + Vector3.back * m, top) < seaY + 0.02f) { line = m; break; }
                if (line < 0f) continue;
                var prof = new System.Text.StringBuilder("  profile, m inland of the waterline: height over the sea:");
                for (float m = 60f; m >= -60f; m -= 6f) prof.Append($" {m:0}:{Ground(p + Vector3.back * (line - m), top) - seaY:+0.00;-0.00}");
                W1221Note(prof.ToString());
                Vector3 At(float inland) { var q = p + Vector3.back * (line - inland); q.y = Ground(q, top); return q; }
                var poses = new List<(string id, Vector3 on, Vector3 fwd, float yaw, string what)>
                {
                    ("along", At(8f), Quaternion.Euler(0f, 6f, 0f) * Vector3.right, 38f, "the car on the wet sand 8 m from the still waterline, driving east along the beach"),
                    ("sea", At(24f), (Vector3.back + Vector3.right * 0.8f).normalized, 0f, "the car 24 m up the beach, turned to the sea"),
                };
                // THE OLD SHORE'S BROWN SLABS (FarGroundCut): the scene as built, then with the cut a player's load makes
                bool old = strip == null;
                if (old)
                {
                    FarGroundCut.ForceGpu = false; bool cpu = FarGroundCut.Run(); W1221Note("  FarGroundCut, processor's copy: " + (cpu ? FarGroundCut.Report : "NOTHING CUT"));
                    FarGroundCut.On = false;
                    int n0 = FarGroundCut.Dropped;
                    var first = GameObject.Find("FarGroundCut");
                    if (first != null) Object.DestroyImmediate(first);
                    FarGroundCut.ForceGpu = true; bool gpu = FarGroundCut.Run(); W1221Note("  FarGroundCut, read from the card as in a player: " + (gpu ? FarGroundCut.Report : "NOTHING CUT") + (FarGroundCut.Dropped == n0 ? " (the same triangles)" : $" - DIFFERS from {n0}"));
                    FarGroundCut.ForceGpu = false;
                }
                var variants = old ? new[] { ("asbuilt_hd", true, false), ("cut_hd", true, true), ("cut_classic", false, true) }
                                   : new[] { ("hd", true, true), ("classic", false, true) };
                foreach (var ps in poses)
                    foreach (var hour in ps.id == "sea" ? new[] { "NOON" } : new[] { "NOON", "SUNSET" })
                    {
                        SetHour(hour, false, sun, globals);
                        W3Place(car, ps.on, ps.fwd, top);
                        CarLightsFor(car, HourIndex(hour));
                        foreach (var (variant, hd, cut) in variants)
                        {
                            if (!hd && hour != "NOON") continue;
                            if (old) FarGroundCut.On = cut;
                            WaterLook.SeaOn = hd; WaterLook.Refresh(false);
                            W3Both(cam, car, "beach_" + ps.id, W3Tag + "_" + variant, hour, ps.yaw, -4f, true, globals, sun, path, def, null, ps.what);
                        }
                    }
                // ON FOOT: eyes 1.65 m over the sand, 14 m up from the waterline, along the wash and out over the breakers
                // FROM THE ROAD: the driver's eye at the station whose glance to the south holds the most sea
                var rsCar = car.GetComponentsInChildren<Renderer>(true);
                foreach (var r in rsCar) r.forceRenderingOff = true;
                var feet = At(14f) + Vector3.up * 1.65f;
                var stands = new List<(string id, Vector3 eye, Quaternion rot, float fov, string what)>
                {
                    ("foot_along", feet, Quaternion.LookRotation(Quaternion.Euler(0f, 28f, 0f) * Vector3.right) * Quaternion.Euler(5f, 0f, 0f), 60f, "ON FOOT, eyes 1.65 m over the sand 14 m from the waterline, along the wash"),
                    ("foot_out", feet, Quaternion.LookRotation(Vector3.back + Vector3.right * 0.25f) * Quaternion.Euler(6f, 0f, 0f), 60f, "ON FOOT, the same spot, out to sea"),
                };
                float bestSea = 0f; int bestAt = -1; float bestYaw = 0f; var seaR = new[] { sea };
                for (int i = 4; i < path.Count - 4; i += Mathf.Max(1, path.Count / 160))
                {
                    Vector3 q = path.GetPoint(i), f = path.GetPoint(i + 2) - path.GetPoint(i - 2); f.y = 0f; f.Normalize();
                    var e = new Vector3(q.x, Ground(q, top), q.z) + Vector3.up * DriverEyeM - Vector3.Cross(Vector3.up, f) * 0.35f;
                    float south = Vector3.SignedAngle(f, Vector3.back, Vector3.up);
                    foreach (float yaw in new[] { Mathf.Sign(south) * Mathf.Min(90f, Mathf.Abs(south)), Mathf.Sign(south) * Mathf.Min(45f, Mathf.Abs(south)) })
                    {
                        float sh = WaterShare(cam, e, Quaternion.LookRotation(Quaternion.Euler(0f, yaw, 0f) * f), 60f, 0f, seaR);
                        if (sh > bestSea) { bestSea = sh; bestAt = i; bestYaw = yaw; }
                    }
                }
                W1221Note($"  from the road, every {path.TotalLength / 160f:0} m: the most sea in a driver's glance to the south is {bestSea * 100f:0.0}% at {(bestAt < 0 ? 0f : bestAt * path.TotalLength / (path.Count - 1)):0} m");
                if (bestAt >= 0)
                {
                    Vector3 q = path.GetPoint(bestAt), f = path.GetPoint(bestAt + 2) - path.GetPoint(bestAt - 2); f.y = 0f; f.Normalize();
                    stands.Add(("road", new Vector3(q.x, Ground(q, top), q.z) + Vector3.up * DriverEyeM - Vector3.Cross(Vector3.up, f) * 0.35f,
                                Quaternion.LookRotation(Quaternion.Euler(0f, bestYaw, 0f) * f), 60f, $"DRIVER'S EYE ON THE BEACH ROAD, glancing {bestYaw:0} deg off the nose, sea {bestSea * 100f:0.0}% of the picture"));
                }
                foreach (var st in stands)
                    foreach (var hour in new[] { "NOON", "SUNSET" })
                    {
                        SetHour(hour, false, sun, globals);
                        foreach (var (variant, hd, cut) in variants)
                        {
                            if (!hd) continue;
                            if (old) FarGroundCut.On = cut;
                            WaterLook.SeaOn = hd; WaterLook.Refresh(false);
                            W3Shot(cam, $"beach_{st.id}_{hour.ToLowerInvariant()}_{W3Tag}_{variant}", st.eye, st.rot, st.fov, 0f, car, globals, sun, path, def, null, st.what);
                        }
                    }
                foreach (var r in rsCar) r.forceRenderingOff = false;
                if (old) FarGroundCut.On = true;
                SetHour("NOON", false, sun, globals);
                W3Place(car, poses[0].on, poses[0].fwd, top);
                ChaseCamera.SteadyPose(ChaseCamera.View.Chase, 16f / 9f, 0f, ChaseCamera.DefaultSpeedFullMps, car.transform, ChaseCamera.FrameOf(car), default,
                                       out Vector3 ce, out Quaternion cl, out float cf, out float cs);
                cam.transform.SetPositionAndRotation(ce, cl); cam.fieldOfView = cf; cam.aspect = 16f / 9f; cam.ResetProjectionMatrix();
                WaterLook.ForceCamera = cam; WaterLook.ForceTier = 2;
                WaterLook.SeaOn = false; WaterLook.Refresh(false);
                if (strip != null) W1221Time(cam, "beach along, classic sea: the surf strip hidden vs shown", () => strip.SetActive(false), () => strip.SetActive(true));
                W1221Time(cam, "beach along: classic sea vs HD sea", () => { WaterLook.SeaOn = false; WaterLook.Refresh(false); }, () => { WaterLook.SeaOn = true; WaterLook.Refresh(false); });
                if (strip != null) strip.SetActive(true);
                break;
            }
            WaterLook.SeaOn = WaterLook.SeaDefault; WaterLook.Refresh(false);
            W1221Flush();
        }

        /// <summary>The three coast stages as they are built: what FarGroundCut leaves out of each, and a walker's look at the
        /// worst slab with and without it.</summary>
        static void W3Cut()
        {
            foreach (var id in new[] { "EmeraldIsle", "AtlanticBeachBridge", "LangstonBridge" })
            {
                TrackCatalog.TrackDef def = null;
                foreach (var d0 in TrackCatalog.Scened) if (d0.id == id) def = d0;
                if (def == null || !PSXScreenshotTool.Open(def, out var cam, out var car)) { W1221Note(id + ": cannot open"); continue; }
                var sun = GameObject.Find("Sun")?.GetComponent<Light>();
                var globals = Object.FindAnyObjectByType<PSXGlobals>();
                var path = Object.FindAnyObjectByType<TrackPath>();
                QuietKeepCar();
                PCLook.On(w1221Log ??= new System.Text.StringBuilder());
                bool cut = FarGroundCut.Run();
                W1221Note($"{id} far ground: " + (cut ? FarGroundCut.Report : "NOTHING CUT"));
                if (!cut) continue;
                SetHour("NOON", false, sun, globals);
                foreach (var r in car.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = true;
                // 26 m off to the side that lies lowest and dry, eyes 1.65 m over the ground
                Vector3 at = FarGroundCut.WorstAt; float top = at.y + 30f, bestY = float.MaxValue; Vector3 from = at + Vector3.back * 26f;
                for (int k = 0; k < 12; k++)
                {
                    Vector3 q = at + Quaternion.Euler(0f, k * 30f, 0f) * Vector3.forward * 26f;
                    q.y = Ground(q, top);
                    if (WaterBodies.SurfaceAt(q, out float wy) && q.y < wy) continue;
                    if (q.y < bestY) { bestY = q.y; from = q; }
                }
                from.y = Ground(from, top);
                var rot = Quaternion.LookRotation(at + Vector3.up * 1.2f - (from + Vector3.up * 1.65f));
                foreach (var on in new[] { false, true })
                {
                    FarGroundCut.On = on;
                    W3Shot(cam, $"cut_{id}_{(on ? "cut" : "asbuilt")}", from + Vector3.up * 1.65f, rot, 62f, 0f, car, globals, sun, path, def, null, $"a walker 26 m from the highest slab ({FarGroundCut.WorstM:0.0} m over the ground)");
                }
            }
            W1221Flush();
        }

        // ------------------------------------------------------------------ the Rocky Broad
        /// <summary>PSX_W3_POSE=boulder,flat: only these of the river's four places (gorge, batcave, boulder, flat). Unset: all.</summary>
        static bool W3Wants(string place)
        {
            string only = System.Environment.GetEnvironmentVariable("PSX_W3_POSE");
            return string.IsNullOrEmpty(only) || System.Array.IndexOf(only.Split(','), place) >= 0;
        }

        static void W3River()
        {
            TrackCatalog.TrackDef def = null;
            foreach (var d0 in TrackCatalog.Scened) if (d0.id == "LakeLure") def = d0;
            if (def == null || !PSXScreenshotTool.Open(def, out var cam, out var car)) { W1221Note("LAKE LURE: cannot open"); W1221Flush(); return; }
            var sun = GameObject.Find("Sun")?.GetComponent<Light>();
            var globals = Object.FindAnyObjectByType<PSXGlobals>();
            var path = Object.FindAnyObjectByType<TrackPath>();
            QuietKeepCar();
            PCLook.On(w1221Log ??= new System.Text.StringBuilder());
            var riverR = WaterRenderers().FindAll(r => r.sharedMaterial != null && r.sharedMaterial.name.Contains("River")).ToArray();
            float metresPer = path.TotalLength / Mathf.Max(1, path.Count - 1);
            int n = path.Count;
            SetHour("NOON", false, sun, globals);
            foreach (var (from, to, name, what) in new[] { (0.56f, 0.80f, "gorge", "the Rocky Broad beside US 64/74A, Chimney Rock to the gorge"),
                                                           (0.80f, 1.00f, "batcave", "the Rocky Broad beside the road at the Bat Cave end") })
            {
                if (!W3Wants(name)) continue;
                int best = -1; float bestSh = 0f;
                for (int i = Mathf.Max(2, (int)(n * from)); i < Mathf.Min(n - 3, (int)(n * to)); i += 10)
                {
                    var d = W1221At(path, i, name, what, metresPer);
                    PlaceCar(car, d.road, d.fwd);
                    ChaseCamera.SteadyPose(ChaseCamera.View.Chase, 16f / 9f, 0f, ChaseCamera.DefaultSpeedFullMps, car.transform, ChaseCamera.FrameOf(car), default,
                                           out Vector3 eye, out Quaternion look, out float fov, out float shift);
                    float sh = WaterShare(cam, eye, look, fov, shift, riverR);
                    if (sh > bestSh) { bestSh = sh; best = i; }
                }
                if (best < 0) { W1221Note($"  {name}: no station shows the river"); continue; }
                var p = W1221At(path, best, name, what, metresPer);
                float dsh = ScorePose(cam, car, ref p, riverR, out float csh);
                foreach (var (variant, rapids) in new[] { ("old", false), ("new", true) })
                {
                    WaterLook.Rapids = rapids; WaterLook.Refresh(false);
                    SetHour("NOON", false, sun, globals);
                    PlaceCar(car, p.road, p.fwd);
                    CarLightsFor(car, HourIndex("NOON"));
                    W3Both(cam, car, "river_" + name, variant, "NOON", p.yawToWater, p.pitch, true, globals, sun, path, def, null, p.what + $"; river in view: chase {csh * 100f:0}%, driver {dsh * 100f:0}%");
                }
                WaterLook.ForceCamera = cam; WaterLook.ForceTier = 2;
                W1221Time(cam, "river " + name + ", rapids", () => { WaterLook.Rapids = false; WaterLook.Push(cam); }, () => { WaterLook.Rapids = true; WaterLook.Push(cam); });
            }
            // the owner's rule of 12-22: white at a boulder where the river falls, nothing on flat water without one
            WaterLook.Rapids = true; WaterLook.Refresh(false);
            W1221Note($"  the river breaks at {StageWater.Breaks.Count} boulders");
            foreach (bool rocky in new[] { true, false })
            {
                if (!W3Wants(rocky ? "boulder" : "flat")) continue;
                int best = -1; float bestS = 0f, yawTo = 0f; string say = "";
                for (int i = Mathf.Max(2, (int)(n * 0.30f)); i < n - 3; i += rocky ? 4 : 12)
                {
                    var d = W1221At(path, i, "", "", metresPer);
                    Vector3 e = DriverEye(d); float s = 0f, top = 0f, yaw = 0f; int near = 0;
                    foreach (var b in StageWater.Breaks)
                    {
                        Vector3 to = new Vector3(b.x, b.y, b.z) - e; float far = to.magnitude;
                        if (far > (rocky ? 60f : 110f)) continue;
                        near++;
                        float yw = Vector3.SignedAngle(d.fwd, new Vector3(to.x, 0f, to.z), Vector3.up);
                        if (!rocky || far < 8f || Mathf.Abs(yw) > 70f || Physics.Linecast(e, new Vector3(b.x, b.y + 0.5f, b.z))) continue;
                        float w = b.w / far; s += w;
                        if (w > top) { top = w; yaw = yw; }
                    }
                    if (rocky ? s <= bestS : near > 0) continue;
                    PlaceCar(car, d.road, d.fwd);
                    if (rocky)
                    {
                        // (trees have no collider: the picture itself says whether the water there is in view)
                        yaw = Mathf.Clamp(yaw, -58f, 58f); d.yawToWater = yaw;
                        if (WaterShare(cam, DriverEye(d), DriverRot(d), 60f, 0f, riverR) < 0.04f) continue;
                    }
                    else
                    {
                        s = 0f;
                        foreach (float yw in new[] { -35f, 35f }) { d.yawToWater = yw; float sh = WaterShare(cam, DriverEye(d), DriverRot(d), 60f, 0f, riverR); if (sh > s) { s = sh; yaw = yw; } }
                        if (s <= bestS) continue;
                    }
                    best = i; bestS = s; yawTo = yaw; say = rocky ? $"{near} breaking boulders within 60 m" : $"no breaking boulder within 110 m, river {s * 100f:0}% of the view";
                }
                string name = rocky ? "river_boulder" : "river_flat";
                if (best < 0) { W1221Note($"  {name}: no station found"); continue; }
                var p = W1221At(path, best, name, say, metresPer);
                foreach (var (variant, rapids) in new[] { ("old", false), ("new", true) })
                {
                    WaterLook.Rapids = rapids; WaterLook.Refresh(false);
                    SetHour("NOON", false, sun, globals);
                    PlaceCar(car, p.road, p.fwd);
                    CarLightsFor(car, HourIndex("NOON"));
                    W3Both(cam, car, name, variant, "NOON", yawTo, p.pitch - 4f, true, globals, sun, path, def, null, p.what);
                }
            }
            WaterLook.Rapids = WaterLook.RapidsDefault; WaterLook.Refresh(false);
            W1221Flush();
        }

        // ------------------------------------------------------------------ a Charlotte creek
        static void W3City()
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
            PCLook.On(w1221Log ??= new System.Text.StringBuilder());
            SetHour("NOON", false, sun, globals);
            // THE BANK A CAR CAN REACH: a street within 45 m of a named creek, the car driven off it to the creek's edge
            Drive best = default; float bestSc = 0f; string bestWhat = null; int tried = 0;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            foreach (var want in new[] { "Little Sugar Creek", "Briar Creek", "Sugar Creek", "McAlpine Creek", "Irwin Creek" })
            {
                foreach (var w in map.waters)
                {
                    if (w.lake || w.ravine || (w.name ?? "") != want || w.pts == null || w.pts.Length < 4) continue;
                    for (int i = 2; i + 2 < w.pts.Length && tried < 14 && clock.Elapsed.TotalSeconds < 420; i += Mathf.Max(1, w.pts.Length / 7))
                    {
                        Vector2 a = w.pts[i], dir2 = (w.pts[i + 1] - w.pts[i - 1]).normalized;
                        if (!map.NearestRoadPoint(a, 60f, false, out int ei, out float at, out float dist) || dist < 14f || dist > 45f) continue;
                        tried++;
                        Vector2 side = map.edges[ei].PointAt(at) - a; side.Normalize();
                        var c = a + side * (w.width * 0.5f + 7.5f);
                        world.DropAll();
                        world.EnsureRing(new Vector3(a.x, 0f, a.y), 1);
                        var on = new Vector3(c.x, 0f, c.y);
                        on.y = Ground(on, map.edges[ei].YAt(at) + 30f);
                        Vector3 along = new Vector3(dir2.x, 0f, dir2.y), to = new Vector3(-side.x, 0f, -side.y);
                        var d = new Drive { name = "creek", road = on, fwd = (along + to * 0.45f).normalized, pitch = -8f, waterY = float.NaN };
                        float sh = ScorePose(cam, car, ref d, WaterRenderers().ToArray(), out float csh);
                        float score = csh + 0.6f * sh;
                        if (score > bestSc) { bestSc = score; best = d; bestWhat = $"'{want}' at ({a.x:0}, {a.y:0}), {dist:0} m off '{map.edges[ei].name}', the car on the bank; water in view: chase {csh * 100f:0}%, driver {sh * 100f:0}%"; }
                    }
                    if (tried >= 14) break;
                }
                if (bestSc > 0.12f) break;
            }
            W1221Note($"CHARLOTTE creek: {tried} banks tried in {clock.Elapsed.TotalSeconds:0} s; best: {bestWhat ?? "NONE with water in view"}");
            if (bestWhat != null)
                foreach (var (variant, on) in new[] { ("old", false), ("new", true) })
                {
                    WaterLook.Rapids = on; WaterLook.Refresh(false);
                    world.DropAll();
                    world.EnsureRing(best.road, 2);
                    // what a play load does with the rows on (CityWorld: the tile's own water mesh)
                    float share = 0f; int nw = 0;
                    if (on) foreach (var r in WaterRenderers()) { var mf = r.GetComponent<MeshFilter>(); if (mf != null && mf.sharedMesh != null && mf.sharedMesh.isReadable) { share += WaterBodies.CityWaterContract(mf.sharedMesh); nw++; } }
                    SetHour("NOON", false, sun, globals);
                    PlaceCar(car, best.road, best.fwd);
                    CarLightsFor(car, HourIndex("NOON"));
                    W3Both(cam, car, "creek", variant, "NOON", best.yawToWater, best.pitch, true, globals, sun, path, def, world, bestWhat + (on ? $"; {nw} tiles, running share {share / Mathf.Max(1, nw) * 100f:0}%" : ""));
                }
            WaterLook.Rapids = WaterLook.RapidsDefault; WaterLook.Refresh(false);
            W1221Flush();
        }
    }
}
