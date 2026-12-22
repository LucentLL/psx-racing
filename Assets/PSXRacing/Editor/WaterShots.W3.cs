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
            W1221Note($"    w3_{name}: {note}; eye {eye} fov {fov:0}; HD water {(Shader.IsKeywordEnabled(WaterLook.Keyword) ? "on" : "off")}, river2 {Shader.GetGlobalFloat("_PSXWaterRiver2"):0}, wind {Shader.GetGlobalVector("_PSXWaterWind")}");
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
                foreach (var ps in poses)
                    foreach (var hour in ps.id == "along" ? new[] { "NOON", "SUNSET" } : new[] { "NOON" })
                    {
                        SetHour(hour, false, sun, globals);
                        W3Place(car, ps.on, ps.fwd, top);
                        CarLightsFor(car, HourIndex(hour));
                        foreach (var (variant, hd) in new[] { ("classic", false), ("hd", true) })
                        {
                            WaterLook.SeaOn = hd; WaterLook.Refresh(false);
                            W3Both(cam, car, "beach_" + ps.id, W3Tag + "_" + variant, hour, ps.yaw, -4f, hour == "NOON", globals, sun, path, def, null, ps.what);
                        }
                    }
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

        // ------------------------------------------------------------------ the Rocky Broad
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
