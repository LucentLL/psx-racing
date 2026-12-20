using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// CARS-1219 (owner 12-19, slides 2 and 10).
    ///
    /// <see cref="PopUpRoles"/>: for every shell with a lamp control map, which of its triangles the map lights as a REAR
    /// lamp (R running / G brake) while they stand in the front half of the car - the pop-up pods' red glow in the intro
    /// race. Read from the map at every triangle's own texels, both bodies (lamps down, lamps up).
    ///
    /// <see cref="Measure"/>: the licence plate's place on every shell's tail - the flat upright panel on the car's centre
    /// line nearest under the tail-lamp line - written to Scripts/PlateLamps.Table.cs (CarLights' plate lamp).
    /// </summary>
    public static class PlateLampProbe
    {
        const string MapDir = "Assets/PSXRacing/Resources/CarLights/";

        static Color32[] LoadMap(string key, out int w, out int h)
        {
            w = h = 0;
            string p = MapDir + key + "_lightmask.png";
            if (!File.Exists(p)) p = MapDir + key + "_lightmask_rg.png";
            if (!File.Exists(p)) return null;
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            t.LoadImage(File.ReadAllBytes(p));
            w = t.width; h = t.height;
            var px = t.GetPixels32();
            Object.DestroyImmediate(t);
            return px;
        }

        /// <summary>The map's rear strength (max of R, G) over a triangle: its centroid and its three corners pulled a
        /// third of the way in.</summary>
        static float RearOn(Color32[] px, int w, int h, CarLampFinder.Tri t, out bool brake)
        {
            float best = 0f; brake = false;
            Vector2 c = (t.ua + t.ub + t.uc) / 3f;
            foreach (var uv in new[] { c, Vector2.Lerp(t.ua, c, 0.34f), Vector2.Lerp(t.ub, c, 0.34f), Vector2.Lerp(t.uc, c, 0.34f) })
            {
                int x = Mathf.Clamp(Mathf.FloorToInt(Mathf.Repeat(uv.x, 1f) * w), 0, w - 1);
                int y = Mathf.Clamp(Mathf.FloorToInt(Mathf.Repeat(uv.y, 1f) * h), 0, h - 1);
                var p = px[y * w + x];
                float v = Mathf.Max(p.r, p.g) / 255f;
                if (p.g > 25) brake = true;
                best = Mathf.Max(best, v);
            }
            return best;
        }

        public static void PopUpRoles()
        {
            var sb = new StringBuilder("[PlateLampProbe] rear-lamp texels in the FRONT half (car frame z > 0):\n");
            int bad = 0;
            foreach (var m in CarModelLibrary.Models)
            {
                var def = CarModelLibrary.Load(m.key);
                if (def == null) continue;
                var px = LoadMap(def.key, out int w, out int h);
                if (px == null) continue;
                foreach (var mesh in new[] { def.bodyMesh, def.lampsUpMesh })
                {
                    if (mesh == null) continue;
                    var tris = CarLampFinder.RigTris(def, mesh, null);
                    float area = 0f, brakeArea = 0f, totalRear = 0f; int n = 0;
                    var bb = new Bounds(); bool any = false;
                    foreach (var t in tris)
                    {
                        float on = RearOn(px, w, h, t, out bool brk);
                        if (on < 0.1f) continue;
                        totalRear += t.area;
                        Vector3 c = (t.a + t.b + t.c) / 3f;
                        if (c.z <= 0f) continue;
                        n++; area += t.area; if (brk) brakeArea += t.area;
                        if (!any) { bb = new Bounds(c, Vector3.zero); any = true; } else bb.Encapsulate(c);
                    }
                    string which = mesh == def.lampsUpMesh ? "UP  " : "DOWN";
                    sb.AppendLine($"  {def.key,-22} {which} rear-lit {totalRear * 1e4f,7:0} cm2, of it in front {area * 1e4f,6:0} cm2 ({n} tris, brake {brakeArea * 1e4f:0} cm2)" +
                                  (any ? $" at {bb.center.x:0.00},{bb.center.y:0.00},{bb.center.z:0.00} size {bb.size.x:0.00}x{bb.size.y:0.00}x{bb.size.z:0.00}" : ""));
                    if (area > 0f) bad++;
                }
            }
            sb.AppendLine($"  bodies with rear lamp texels in front: {bad}");
            Debug.Log(sb.ToString());
        }

        const string TablePath = "Assets/PSXRacing/Scripts/PlateLamps.Table.cs";

        /// <summary>The plate's place on one shell, in the car's frame: rays from behind along the centre line every
        /// centimetre; the plate is the flat upright run (facing back, depth steady) nearest the tail-lamp line from
        /// below, centred on it (a plate's 15 cm in a longer flat panel sits a hand under the lamps).</summary>
        static bool PlateOf(CarModelDef def, out Vector3 pos, out Vector3 nrm, out string how)
        {
            pos = nrm = Vector3.zero; how = "";
            var tris = CarLampFinder.RigTris(def, def.bodyMesh, null);
            if (tris.Count == 0) { how = "no mesh"; return false; }
            float tailY = def.tailLampSize.x > 0f ? def.tailLamp.y : 0.75f;
            const float Step = 0.01f;
            float lo = Mathf.Max(0.18f, tailY - 0.50f), hi = tailY + 0.12f;
            int n = Mathf.CeilToInt((hi - lo) / Step) + 1;
            var hz = new float[n]; var hn = new Vector3[n]; var ok = new bool[n];
            for (int i = 0; i < n; i++)
            {
                float y = lo + i * Step;
                if (CarLampFinder.Raycast(tris, new Vector3(0f, y, -10f), Vector3.forward, out var hit, out var nn))
                { hz[i] = hit.z; hn[i] = nn; ok[i] = nn.z < -0.80f; }
            }
            // runs of facing samples whose depth changes under 7 mm a centimetre
            int bestA = -1, bestB = -1; float bestScore = float.MaxValue;
            int a = 0;
            while (a < n)
            {
                if (!ok[a]) { a++; continue; }
                int b = a;
                while (b + 1 < n && ok[b + 1] && Mathf.Abs(hz[b + 1] - hz[b]) < 0.007f) b++;
                float len = (b - a + 1) * Step;
                // (round 2) a plate stands upright or leans back a little; a face turned to the ground (the FD's
                // lower bumper lip, normal y -0.38) is not where a plate goes
                float ny = 0f; for (int k = a; k <= b; k++) ny += hn[k].y; ny /= (b - a + 1);
                if (len >= 0.10f && ny > -0.22f)
                {
                    float mid = lo + (a + b) * 0.5f * Step;
                    float target = tailY - 0.06f;
                    float score = Mathf.Abs(mid - target) - Mathf.Min(len, 0.2f) * 0.5f;
                    if (score < bestScore) { bestScore = score; bestA = a; bestB = b; }
                }
                a = b + 1;
            }
            int c;
            if (bestA >= 0)
            {
                float runLo = lo + bestA * Step, runHi = lo + bestB * Step;
                float y = (runHi - runLo) > 0.22f ? Mathf.Clamp(tailY - 0.06f, runLo + 0.08f, runHi - 0.08f) : (runLo + runHi) * 0.5f;
                c = Mathf.Clamp(Mathf.RoundToInt((y - lo) / Step), bestA, bestB);
                how = $"flat run {runLo:0.00}..{runHi:0.00}";
            }
            else
            {
                c = Mathf.Clamp(Mathf.RoundToInt((tailY - 0.08f - lo) / Step), 0, n - 1);
                while (c > 0 && hz[c] == 0f) c--;
                if (hz[c] == 0f) { how = "no hit"; return false; }
                how = "NO FLAT RUN (under the lamps)";
            }
            pos = new Vector3(0f, lo + c * Step, hz[c]);
            nrm = hn[c]; nrm.x = 0f;
            if (nrm.sqrMagnitude < 1e-4f || nrm.z > -0.5f) nrm = Vector3.back;
            nrm.Normalize();
            return true;
        }

        /// <summary>Measure every shell's plate and write the table CarLights reads (PlateLamps.Table.cs).</summary>
        public static void Measure()
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var rows = new StringBuilder();
            var log = new StringBuilder("[PlateLampProbe] plates:\n");
            int okN = 0, all = 0;
            PlateLamps.Measured = new Dictionary<string, Vector4>();
            foreach (var m in CarModelLibrary.Models)
            {
                var def = CarModelLibrary.Load(m.key);
                if (def == null || def.bodyMesh == null) continue;
                all++;
                if (!PlateOf(def, out var p, out var nn, out string how)) { log.AppendLine($"  {def.key,-24} -- {how}"); continue; }
                okN++;
                PlateLamps.Measured[def.key] = new Vector4(p.y, p.z, nn.y, nn.z);
                log.AppendLine($"  {def.key,-24} y {p.y:0.00} z {p.z:0.00} n {nn.y:0.00},{nn.z:0.00}  tail lamp y {def.tailLamp.y:0.00}  {how}");
                rows.AppendLine(string.Format(inv, "            {{ \"{0}\", new Vector4({1:0.000}f, {2:0.000}f, {3:0.000}f, {4:0.000}f) }},",
                    def.key, p.y, p.z, nn.y, nn.z));
            }
            log.AppendLine($"  measured {okN} of {all}");
            var src = new StringBuilder();
            src.AppendLine("// GENERATED by PSXRacing.EditorTools.PlateLampProbe.Measure (CARS-1219). Do not edit by hand.");
            src.AppendLine("using System.Collections.Generic;");
            src.AppendLine("using UnityEngine;");
            src.AppendLine();
            src.AppendLine("namespace PSXRacing");
            src.AppendLine("{");
            src.AppendLine("    public static partial class PlateLamps");
            src.AppendLine("    {");
            src.AppendLine("        /// <summary>Per shell: the plate's centre on the tail (car frame, x 0): y, z, and the panel's normal y, z.</summary>");
            src.AppendLine("        static readonly Dictionary<string, Vector4> Table = new Dictionary<string, Vector4>");
            src.AppendLine("        {");
            src.Append(rows);
            src.AppendLine("        };");
            src.AppendLine("    }");
            src.AppendLine("}");
            File.WriteAllText(TablePath, src.ToString());
            Debug.Log(log.ToString());
        }

        /// <summary>Slide 14: MY CARS with a rear-engine 4WD (CTR2), mid-engine 4WD (205 T16, RS200), MR, RR and a
        /// front-engine 4WD, each on the stage, at the owner's window. Screenshots/cars1219/garage_*.</summary>
        public static void Garage()
        {
            string outDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "cars1219");
            Directory.CreateDirectory(outDir);
            bool keep = PSXRacing.LifeSim.Showroom.On;
            try
            {
                PSXRacing.LifeSim.Showroom.On = true;
                PSXRacing.LifeSim.LifeSimManager.DeleteSave();
                PSXRacing.LifeSim.LifeSimManager.StartNewGame("VINCE", 25, PSXRacing.LifeSim.LifeRules.DefaultJobIndex);
                var st = PSXRacing.LifeSim.LifeSimManager.State;
                var ids = new[] { "ruf_ctr2__96", "peugeot_205_turbo_16__85", "ford_rs200__84", "honda_nsx__90",
                                  "alpine_a110_1600s__73", "subaru_impreza_sedan_wrx_sti__gc___94" };
                foreach (var id in ids)
                {
                    var spec = CarCatalog.Get(id);
                    if (spec == null) { Debug.LogWarning("[CARS1219] no row " + id); continue; }
                    PSXRacing.LifeSim.CarMarket.MakeOwnedCar(st, spec, 90, 1000f, spec.price);
                    Debug.Log($"[CARS1219] {id}: drv {spec.drv} engine {spec.EnginePos} words {PSXRacing.LifeSim.Showroom.DrvWords(spec.drv, spec.EnginePos)}");
                }
                PSXRacing.LifeSim.LifeSimManager.Save();
                foreach (var car in st.cars)
                {
                    if (System.Array.IndexOf(ids, car.specId) < 0) continue;
                    LifeHomePreview.Shoot(outDir, "garage_" + car.specId, "garage", sizes: new[] { ("owner", 2000, 1077) },
                        fields: new[] { ("garageShowId", (object)car.id) });
                }
            }
            catch (System.Exception e) { Debug.LogError("[CARS1219] garage threw " + e); }
            finally { PSXRacing.LifeSim.Showroom.On = keep; }
        }

        static readonly string[] EyeCars =
        {
            "rx7_fd_93", "midship_coupe", "roadster_na_popup", "fixed_roof_99", "hatch_83_popup", "civic_eg",
            "fullsize_taxi",
        };

        /// <summary>The player's car on the Lake Lure road as the game builds it (CarBody), each shell in turn: the
        /// HOOD eye at the intro's hour with lamps on and the brakes on (slide 2), and the CHASE eye at night with
        /// the plate lamps OFF and ON (slide 10). Screenshots/cars1219/eye_*.</summary>
        public static void Eyes()
        {
            string outDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "cars1219");
            Directory.CreateDirectory(outDir);
            // the PC build draws the HD car tier (its mipped lamp maps); the editor only with PSX_CAR_HD=1
            System.Environment.SetEnvironmentVariable("PSX_CAR_HD", "1");
            CarLights.ForgetLampMaps();
            var def = System.Array.Find(TrackCatalog.All, d => d.id == "LakeLure");
            if (def == null || !PSXScreenshotTool.Open(def, out var cam, out var player)) { Debug.LogError("[CARS1219] LakeLure did not open"); return; }
            foreach (var cv in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None)) cv.enabled = false;
            foreach (var cv in Object.FindObjectsByType<CockpitView>(FindObjectsSortMode.None)) cv.PreviewShow(false);
            foreach (var cc in Object.FindObjectsByType<CarController>(FindObjectsSortMode.None))
                if (cc.gameObject != player) cc.gameObject.SetActive(false);
            var output = cam.GetComponent<PSXCameraOutput>();
            var sun = GameObject.Find("Sun")?.GetComponent<Light>();
            var globals = Object.FindFirstObjectByType<PSXGlobals>();
            var body = player.GetComponentInChildren<CarBody>(true);
            var lights = player.GetComponent<CarLights>();
            var car = player.transform;
            const int W = 1600, H = 860;
            int kw = CarDotsShots.W, kh = CarDotsShots.H;
            CarDotsShots.W = W; CarDotsShots.H = H;
            bool keepPlate = PlateLamps.On;
            var log = new StringBuilder("[CARS1219] eyes\n");
            try
            {
                foreach (var key in EyeCars)
                {
                    var cdef = CarModelLibrary.Load(key);
                    if (cdef == null || body == null || lights == null) { log.AppendLine("  " + key + " missing"); continue; }
                    body.Apply(cdef, 0);
                    PSXTexDecode.StampTree(player);
                    CarMatMask.Apply(cdef);
                    { var lm = CarLights.LampMapFor(cdef.key); var bm = body.bodyFilter != null ? body.bodyFilter.GetComponent<Renderer>()?.sharedMaterial : null;
                      log.AppendLine($"  {key}: lamp map {(lm != null ? lm.width + "x" + lm.height + " mips " + lm.mipmapCount : "none")} HD {(bm != null ? CarHD.Diag(bm) : "-")}"); }
                    foreach (var (hour, view, brake, tag) in new[]
                    {
                        (TimeOfDay.Dusk, ChaseCamera.View.Hood, true, "hood_dusk_brake"),
                        (TimeOfDay.Night, ChaseCamera.View.Hood, true, "hood_night_brake"),
                        (TimeOfDay.Night, ChaseCamera.View.Chase, false, "chase_night"),
                    })
                    {
                        TimeOfDay.Apply(hour, sun);
                        NightGlow.PreviewAll(true);
                        if (globals != null) globals.Apply();
                        foreach (bool nu in new[] { false, true })
                        {
                            bool chase = view == ChaseCamera.View.Chase;
                            PlateLamps.On = !chase || nu;
                            StreetLights.AimedTailLamps = chase || nu;
                            CarLights.LampMapMip0 = chase || nu;
                            lights.PreviewBuild(true, brake);
                            Vector3 eye; Quaternion look; float fov, shift = 0f;
                            if (chase)
                            {
                                var frame = ChaseCamera.FrameOf(player);
                                ChaseCamera.SteadyPose(view, W / (float)H, 0f, ChaseCamera.DefaultSpeedFullMps, car, frame,
                                                       ChaseCamera.LiveDials(), out eye, out look, out fov, out shift);
                            }
                            else
                            {
                                var box = player.GetComponent<BoxCollider>();
                                var hood = ChaseCamera.HoodFor(box != null ? box.center : new Vector3(0f, 0.72f, 0.05f),
                                                               box != null ? box.size : new Vector3(1.72f, 1f, 4.1f), cdef, body.LengthScale, body.BodyLift);
                                eye = car.TransformPoint(hood.pos);
                                look = car.rotation * Quaternion.Euler(hood.pitch, 0f, 0f);
                                fov = ChaseCamera.ViewFOV(ChaseCamera.View.Hood, 58f);
                                if (hood.cut) CabinClip.Open(car, hood.cutZ, box.center, box.size);
                            }
                            bool plate = nu;
                            cam.transform.SetPositionAndRotation(eye, look);
                            cam.fieldOfView = fov;
                            cam.ResetProjectionMatrix();
                            cam.aspect = W / (float)H;
                            if (Mathf.Abs(shift) > 1e-5f) cam.projectionMatrix = ChaseCamera.ShiftedProjection(fov, W / (float)H, cam.nearClipPlane, cam.farClipPlane, shift);
                            if (globals != null) globals.Apply();
                            CarLights.PushGlobals();
                            SunShadows.RenderFor(cam);
                            var tex = CarDotsShots.Render(cam, output, true);
                            CabinClip.Close();
                            string stem = $"eye_{key}_{tag}" + (plate ? "_NEW" : "_OLD");
                            File.WriteAllBytes(Path.Combine(outDir, stem + ".png"), tex.EncodeToPNG());
                            Object.DestroyImmediate(tex);
                            log.AppendLine($"  {stem}: eye {car.InverseTransformPoint(eye)} lamps {Shader.GetGlobalFloat("_PSXLampCount"):0} points {Shader.GetGlobalFloat("_PSXLampPoints"):0}");
                        }
                    }
                    // what the lamps are, in the car's frame, for the record
                    foreach (var mr in player.GetComponentsInChildren<MeshRenderer>(true))
                        if (mr.name.StartsWith("Headlight") || mr.name.StartsWith("Taillight") || mr.name == "PlateLamp")
                            log.AppendLine($"    {mr.name} at {car.InverseTransformPoint(mr.transform.position)} on {mr.enabled} mat {(mr.sharedMaterial != null ? mr.sharedMaterial.name : "-")}");
                }
            }
            catch (System.Exception e) { log.AppendLine("threw " + e); }
            finally
            {
                PlateLamps.On = keepPlate;
                StreetLights.AimedTailLamps = System.Environment.GetEnvironmentVariable("PSX_TAILLAMP_AIM") == "1";
                CarLights.LampMapMip0 = System.Environment.GetEnvironmentVariable("PSX_LAMPMAP_MIP0") == "1";
                CarDotsShots.W = kw; CarDotsShots.H = kh;
                cam.ResetProjectionMatrix();
            }
            Debug.Log(log.ToString());
        }

        /// <summary>The picture job: the garage (slide 14), then the eyes on the road (slides 2 and 10).
        /// The lamp bench (CarLampPreview, PSX_LAMP_EYES=1) has the same two eyes for every shell.</summary>
        public static void Shots()
        {
            Garage();
            Eyes();
            // the lamp bench (CarLampPreview with PSX_LAMP_EYES=1) is left out: the eyes on the road say more
        }

        /// <summary>Round 2 (coordinator 12-19): the plate and its lamp, chase eye, night and noon, plate lamps OFF and
        /// ON: civic_eg and rx7_fd_93 on the player's path (CarBody), fullsize_taxi and sedan_98 on the TRAFFIC path
        /// (CarShell + CarLights.shellDef, as TrafficSystem builds one). Measures first, so the table's new rule is used.
        /// Screenshots/cars1219/r2_*.</summary>
        public static void Round2()
        {
            Measure();
            string outDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "cars1219");
            Directory.CreateDirectory(outDir);
            System.Environment.SetEnvironmentVariable("PSX_CAR_HD", "1");
            CarLights.ForgetLampMaps();
            var def = System.Array.Find(TrackCatalog.All, d => d.id == "LakeLure");
            if (def == null || !PSXScreenshotTool.Open(def, out var cam, out var player)) { Debug.LogError("[CARS1219] LakeLure did not open"); return; }
            foreach (var cv in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None)) cv.enabled = false;
            foreach (var cv in Object.FindObjectsByType<CockpitView>(FindObjectsSortMode.None)) cv.PreviewShow(false);
            foreach (var cc in Object.FindObjectsByType<CarController>(FindObjectsSortMode.None))
                if (cc.gameObject != player) cc.gameObject.SetActive(false);
            var output = cam.GetComponent<PSXCameraOutput>();
            var sun = GameObject.Find("Sun")?.GetComponent<Light>();
            var globals = Object.FindFirstObjectByType<PSXGlobals>();
            var body = player.GetComponentInChildren<CarBody>(true);
            var lights = player.GetComponent<CarLights>();
            var car = player.transform;
            const int W = 1600, H = 860;
            int kw = CarDotsShots.W, kh = CarDotsShots.H;
            CarDotsShots.W = W; CarDotsShots.H = H;
            bool keepPlate = PlateLamps.On;
            var log = new StringBuilder("[CARS1219] round 2\n");
            void Shoot(Transform target, GameObject frameOf, string stem)
            {
                var frame = ChaseCamera.FrameOf(frameOf);
                ChaseCamera.SteadyPose(ChaseCamera.View.Chase, W / (float)H, 0f, ChaseCamera.DefaultSpeedFullMps, target, frame,
                                       ChaseCamera.LiveDials(), out var eye, out var look, out var fov, out var shift);
                cam.transform.SetPositionAndRotation(eye, look);
                cam.fieldOfView = fov;
                cam.ResetProjectionMatrix();
                cam.aspect = W / (float)H;
                if (Mathf.Abs(shift) > 1e-5f) cam.projectionMatrix = ChaseCamera.ShiftedProjection(fov, W / (float)H, cam.nearClipPlane, cam.farClipPlane, shift);
                if (globals != null) globals.Apply();
                CarLights.PushGlobals();
                SunShadows.RenderFor(cam);
                var tex = CarDotsShots.Render(cam, output, true);
                File.WriteAllBytes(Path.Combine(outDir, stem + ".png"), tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
            }
            try
            {
                foreach (var (hour, tag) in new[] { (TimeOfDay.Night, "night"), (TimeOfDay.Noon, "day") })
                {
                    TimeOfDay.Apply(hour, sun);
                    NightGlow.PreviewAll(TimeOfDay.At(hour).lightsOn);
                    if (globals != null) globals.Apply();
                    bool lit = TimeOfDay.At(hour).lightsOn;
                    foreach (var key in new[] { "civic_eg", "rx7_fd_93" })
                    {
                        var cdef = CarModelLibrary.Load(key);
                        if (cdef == null || body == null || lights == null) continue;
                        body.Apply(cdef, 0);
                        PSXTexDecode.StampTree(player);
                        CarMatMask.Apply(cdef);
                        foreach (bool on in new[] { false, true })
                        {
                            PlateLamps.On = on;
                            lights.PreviewBuild(lit, false);
                            Shoot(car, player, $"r2_{key}_{tag}_{(on ? "NEW" : "OLD")}");
                        }
                        foreach (var mr in player.GetComponentsInChildren<MeshRenderer>(true))
                            if (mr.name == "PlateLamp" || mr.name == "PlateFace")
                                log.AppendLine($"  {key} {tag} {mr.name} at {car.InverseTransformPoint(mr.transform.position)} on {mr.enabled} mat {(mr.sharedMaterial != null ? mr.sharedMaterial.name : "-")}");
                    }
                    // the traffic path, where the player's car stood
                    Vector3 at = car.position; Quaternion rot = car.rotation;
                    car.position = at + Vector3.down * 300f;   // out of the picture (still active: its frame is read)
                    foreach (var key in new[] { "fullsize_taxi", "sedan_98" })
                    {
                        var tdef = CarModelLibrary.Load(key);
                        if (tdef == null) continue;
                        var go = new GameObject("Traffic_" + key);
                        go.transform.SetPositionAndRotation(at, rot);
                        OnFoot.CarShell.Spawn(go.transform, tdef, 0, out _, solid: false);
                        var tl = go.AddComponent<CarLights>();
                        tl.shellDef = tdef;
                        tl.shellZ = -tdef.colliderCenter.z;
                        foreach (bool on in new[] { false, true })
                        {
                            PlateLamps.On = on;
                            tl.PreviewBuild(lit, false);
                            Shoot(go.transform, player, $"r2_traffic_{key}_{tag}_{(on ? "NEW" : "OLD")}");
                        }
                        foreach (var mr in go.GetComponentsInChildren<MeshRenderer>(true))
                            if (mr.name == "PlateLamp" || mr.name == "PlateFace")
                                log.AppendLine($"  traffic {key} {tag} {mr.name} at {go.transform.InverseTransformPoint(mr.transform.position)} on {mr.enabled}");
                        Object.DestroyImmediate(go);
                    }
                    car.SetPositionAndRotation(at, rot);
                }
            }
            catch (System.Exception e) { log.AppendLine("threw " + e); }
            finally
            {
                PlateLamps.On = keepPlate;
                CarDotsShots.W = kw; CarDotsShots.H = kh;
                cam.ResetProjectionMatrix();
            }
            Debug.Log(log.ToString());
        }

        /// <summary>Everything in one editor job: probe, measure (in memory for the shots), pictures.</summary>
        public static void All()
        {
            try { Run(); } catch (System.Exception e) { Debug.LogError("[CARS1219] run threw " + e); }
            Shots();
        }

        /// <summary>One job: the pop-up probe, then the plates.</summary>
        public static void Run()
        {
            PopUpRoles();
            Measure();
        }
    }
}
