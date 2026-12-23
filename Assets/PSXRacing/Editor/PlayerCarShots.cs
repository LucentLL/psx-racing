using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using PSXRacing.LifeSim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// A SHELL AS THE PLAYER'S CAR (12-23): everything traffic never shows. The car menu's turntable (rear, front, the wheels
    /// off, the left door and the tail crumpled) and a venue at noon and at night: the chase camera, the brake lamps, the nose
    /// with its headlamps lit. The cockpit and its door mirrors are <see cref="DoorMirrorShots"/>'s. No career is opened and
    /// no save is written: the owned car lives in a state of its own that is thrown away.
    /// PSX_PLAYER_ROWS = catalog ids (default: four of the saloon's twelve rows; "masks" among them = one row for every body
    /// with a material mask); PSX_SHOT_VENUE=none = the turntable alone. Writes Screenshots/playercar/&lt;id&gt;_*.png
    /// and playercar.txt.
    /// </summary>
    public static class PlayerCarShots
    {
        const string DefaultRows = "lexus_gs300__91,subaru_legacy_b4_rsk__98,lotus_carlton__90,infiniti_g20__90";
        static string dir;
        static StringBuilder log;

        [MenuItem("PSX Racing/Cars/Shell As The Player's Car")]
        public static void Capture()
        {
            dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "playercar");
            Directory.CreateDirectory(dir);
            log = new StringBuilder();
            string e = System.Environment.GetEnvironmentVariable("PSX_PLAYER_ROWS");
            var rows = new List<CarSpec>();
            // "masks": the first catalog row of every body that carries a material mask (its broken glass goes by the mask)
            if (e != null && e.Contains("masks"))
                e = e.Replace("masks", string.Join(",", Resources.LoadAll<Texture2D>(CarMatMask.ResourceDir.TrimEnd('/'))
                    .Select(t => t.name.Replace(CarMatMask.Suffix, "")).OrderBy(k => k, System.StringComparer.Ordinal)
                    .Select(k => CarCatalog.All.FirstOrDefault(c => CarModelLibrary.KeyFor(c) == k)).Where(c => c != null).Select(c => c.id)));
            foreach (var id in (string.IsNullOrEmpty(e) ? DefaultRows : e).Split(','))
            {
                var s = CarCatalog.Get(id.Trim());
                if (s != null) rows.Add(s); else log.AppendLine("FAIL no row " + id);
            }
            foreach (var s in rows) try { Turntable(s); } catch (System.Exception x) { log.AppendLine("FAIL turntable " + s.id + ": " + x); }
            try { Venue(rows); } catch (System.Exception x) { log.AppendLine("FAIL venue: " + x); }
            log.AppendLine("PLAYERCAR DONE");
            File.WriteAllText(Path.Combine(dir, "playercar.txt"), log.ToString());
            Debug.Log("[PlayerCar]\n" + log);
            if (Application.isBatchMode && log.ToString().Contains("FAIL ")) EditorApplication.Exit(1);
        }

        static void Turntable(CarSpec spec)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Random.InitState(1999);
            var st = LifeRules.SeedNewGame("SHOTS", 25, LifeRules.DefaultJobIndex);
            var car = CarMarket.MakeOwnedCar(st, spec, 90, 60000f, spec.price);
            car.faults.Clear();
            var host = new GameObject("PlayerCarViewer");
            var viewer = host.AddComponent<CarViewer>();
            viewer.width = 1280; viewer.height = 800;
            viewer.ShowOwned(car, spec);
            viewer.SetVisible(true);
            viewer.RenderNow();
            var cam = host.GetComponentInChildren<Camera>(true);
            var rig = viewer.BodyRenderer.transform.parent;
            var def = viewer.Shown;
            var fit = CarModelLibrary.Fit(def, spec);
            Vector3 o = viewer.ShownSlide;
            float half = def.colliderSize.z * fit.sz * 0.5f, cz = fit.P(def.colliderCenter).z, belt = def.cowlY + fit.dy;
            int skin = Paint.SkinFor(car, spec, def);
            log.AppendLine($"{spec.name}: shell {def.key}, colour {Paint.LabelOf(def, skin)} (catalog {spec.color}), {def.SkinCount} colours: " +
                           string.Join(", ", Enumerable.Range(0, def.SkinCount).Select(i => Paint.LabelOf(def, i))) +
                           $"; own wheel sheet {(def.wheelMaterial != null ? def.wheelMaterial.name : "none")}; HD {CarHD.Want}");
            void Frame(string f, Vector3 from, Vector3 at, float fov)
            {
                cam.fieldOfView = fov;
                Vector3 p = rig.TransformPoint(o + from), q = rig.TransformPoint(o + at);
                cam.transform.SetPositionAndRotation(p, Quaternion.LookRotation(q - p, Vector3.up));
                viewer.RenderNow();
                var keep = RenderTexture.active;
                var rt = viewer.Picture;
                RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                tex.Apply();
                RenderTexture.active = keep;
                File.WriteAllBytes(Path.Combine(dir, spec.id + "_menu_" + f + ".png"), tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
            }
            void Rear(string f) => Frame(f, new Vector3(-3.4f, 1.9f, cz - half - 3.6f), new Vector3(0f, 0.62f, cz - 0.2f), 34f);
            Rear("rear");
            Frame("front", new Vector3(3.3f, 1.8f, cz + half + 3.4f), new Vector3(0f, 0.6f, cz + 0.2f), 34f);
            Frame("side", new Vector3(-7.2f, 0.95f, cz), new Vector3(0f, 0.72f, cz), 36f);
            viewer.SetWheelsOff(true);
            Rear("wheels_off");
            viewer.SetWheelsOff(false);
            // the crash bank's own rows: the left door crumpled (its glass gone), the tail with its bar pushed in
            LifeSimSelfTest.DvCrash(st, car, 93100, DamageModel.ZSide, -1, 7f, (DamageModel.PanelId, 3, DamageModel.ZSide, -1));
            LifeSimSelfTest.DvCrash(st, car, 93101, DamageModel.ZRear, 0, 7.5f, (DamageModel.PanelId, 3, DamageModel.ZRear, 0), (DamageModel.BarId, 2, DamageModel.ZRear, 0));
            viewer.ShowOwned(car, spec);
            viewer.SetVisible(true);
            Rear("damage_rear");
            Frame("damage_side", new Vector3(-3.4f, belt + 0.35f, cz + 0.6f), new Vector3(-0.6f, belt - 0.15f, cz - 0.1f), 40f);
            Object.DestroyImmediate(host);
        }

        static void Venue(List<CarSpec> rows)
        {
            string v = System.Environment.GetEnvironmentVariable("PSX_SHOT_VENUE"); if (string.IsNullOrEmpty(v)) v = "LakeLure";
            if (v == "none") return;                       // the turntable alone
            var track = System.Array.Find(TrackCatalog.All, d => d.id == v);
            if (track == null || !PSXScreenshotTool.Open(track, out var cam, out var player)) { log.AppendLine("FAIL " + v + " did not open"); return; }
            foreach (var cv in Object.FindObjectsByType<CockpitView>(FindObjectsSortMode.None)) cv.PreviewShow(false);
            foreach (var cv in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None)) cv.enabled = false;
            foreach (var cc in Object.FindObjectsByType<CarController>(FindObjectsSortMode.None)) if (cc.gameObject != player) cc.gameObject.SetActive(false);
            var output = cam.GetComponent<PSXCameraOutput>();
            var sun = GameObject.Find("Sun")?.GetComponent<Light>();
            var globals = Object.FindFirstObjectByType<PSXGlobals>();
            var body = player.GetComponentInChildren<CarBody>(true);
            var lights = player.GetComponent<CarLights>();
            var car = player.transform;
            const int W = 1600, H = 860;
            int kw = CarDotsShots.W, kh = CarDotsShots.H;
            CarDotsShots.W = W; CarDotsShots.H = H;
            void Take(string name)
            {
                if (globals != null) globals.Apply();
                CarLights.PushGlobals();
                SunShadows.RenderFor(cam);
                var tex = CarDotsShots.Render(cam, output, true);
                File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
            }
            void At(Vector3 from, Vector3 at, float fov)
            {
                cam.ResetProjectionMatrix();
                cam.aspect = W / (float)H; cam.fieldOfView = fov;
                Vector3 p = car.TransformPoint(from);
                cam.transform.SetPositionAndRotation(p, Quaternion.LookRotation(car.TransformPoint(at) - p, Vector3.up));
            }
            try
            {
                foreach (var spec in rows)
                {
                    body.ApplySpec(spec);
                    PSXTexDecode.StampTree(player);
                    CarMatMask.Apply(body.Def);
                    foreach (var (hour, tag) in new[] { (TimeOfDay.Noon, "noon"), (TimeOfDay.Night, "night") })
                    {
                        TimeOfDay.Apply(hour, sun);
                        bool lit = TimeOfDay.At(hour).lightsOn;
                        NightGlow.PreviewAll(lit);
                        foreach (bool brake in new[] { false, true })
                        {
                            lights.PreviewBuild(lit, brake);
                            ChaseCamera.SteadyPose(ChaseCamera.View.Chase, W / (float)H, 0f, ChaseCamera.DefaultSpeedFullMps, car, ChaseCamera.FrameOf(player),
                                                   ChaseCamera.LiveDials(), out var eye, out var look, out var fov, out var shift);
                            cam.transform.SetPositionAndRotation(eye, look);
                            cam.ResetProjectionMatrix();
                            cam.fieldOfView = fov; cam.aspect = W / (float)H;
                            if (Mathf.Abs(shift) > 1e-5f) cam.projectionMatrix = ChaseCamera.ShiftedProjection(fov, W / (float)H, cam.nearClipPlane, cam.farClipPlane, shift);
                            Take($"{spec.id}_{tag}_chase{(brake ? "_brake" : "")}");
                        }
                        lights.PreviewBuild(lit, true);
                        At(new Vector3(-0.9f, 1.05f, -4.9f), new Vector3(0f, 0.62f, -1.2f), 34f);
                        Take($"{spec.id}_{tag}_tail_brake");
                        lights.PreviewBuild(lit, false);
                        At(new Vector3(2.3f, 1.2f, 5.6f), new Vector3(0f, 0.6f, 0.6f), 40f);
                        Take($"{spec.id}_{tag}_nose");
                    }
                    // PSX_PLAYER_TURNS=n: the noon chase picture from n headings, the car turned on the spot (a pane shows its facets
                    // only where it mirrors something bright)
                    if (int.TryParse(System.Environment.GetEnvironmentVariable("PSX_PLAYER_TURNS"), out int turns) && turns > 0)
                    {
                        TimeOfDay.Apply(TimeOfDay.Noon, sun);
                        NightGlow.PreviewAll(false);
                        lights.PreviewBuild(false, false);
                        var stand = car.rotation;
                        for (int k = 0; k < turns; k++)
                        {
                            car.rotation = Quaternion.AngleAxis(360f * k / turns, Vector3.up) * stand;
                            Physics.SyncTransforms();
                            At(new Vector3(0f, 2.3f, -5.6f), new Vector3(0f, 0.95f, -1.2f), 26f);
                            Take($"{spec.id}_turn{360 * k / turns:000}");
                        }
                        car.rotation = stand;
                        Physics.SyncTransforms();
                    }
                    foreach (var mr in player.GetComponentsInChildren<MeshRenderer>(true))
                        if (mr.name == "PlateLamp" || mr.name == "PlateFace")
                            log.AppendLine($"  {spec.id}: {mr.name} at {car.InverseTransformPoint(mr.transform.position)} on {mr.enabled}");
                }
            }
            finally { CarDotsShots.W = kw; CarDotsShots.H = kh; cam.ResetProjectionMatrix(); }
        }
    }
}
