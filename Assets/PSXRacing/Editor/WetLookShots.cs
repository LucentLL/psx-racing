using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PSXRacing.LifeSim;
using PSXRacing.OnFoot;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// WET-LOOK-1217's one look (batch: -executeMethod PSXRacing.WetLookShots.Run). Writes Screenshots/wetlook/.
    ///  PAINT: on a stage (WL_SCENE, default LakeLure) a dark HD shell and a light older one, from the bonnet,
    ///   every hour x CLEAR / OVERCAST / RAIN, OLD | NEW (WetLook.PaintAlways): the coat's reflection strength =
    ///   the mean lift of the car's pixels over the same frame with every reflection off (_PSXPaintProbe), in 0-255.
    ///  DAMP: the road DAMP from the bonnet and from 40 m up, OLD | NEW (WetLook.DampEven), and LIGHT RAIN.
    ///  FAR: the road ahead at noon and at dusk on a damp road, OLD | NEW (WetLook.FarKeep), and with no water at all.
    /// </summary>
    public static class WetLookShots
    {
        static readonly StringBuilder log = new StringBuilder();
        static string Env(string k, string d) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }
        static readonly int ProbeId = Shader.PropertyToID("_PSXPaintProbe");
        static string outDir;
        static Camera cam; static PSXCameraOutput output; static Light sun; static PSXGlobals g;

        /// <summary>The weather page first (DebugBenchPreview.CaptureWorld), then the frames.</summary>
        public static void All()
        {
            try { DebugBenchPreview.CaptureWorld(); } catch (System.Exception e) { Debug.LogException(e); }
            Run();
        }

        public static void Run()
        {
            log.Clear();
            outDir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "wetlook");
            Directory.CreateDirectory(outDir);
            System.Environment.SetEnvironmentVariable("PSX_PROFILE", "PC");
            int keepW = CarDotsShots.W, keepH = CarDotsShots.H;
            var t0 = System.DateTime.Now;
            try
            {
                string scenePath = "Assets/PSXRacing/Scenes/" + Env("WL_SCENE", "LakeLure") + ".unity";
                EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)) c.enabled = false;
                output = Object.FindFirstObjectByType<PSXCameraOutput>();
                cam = output != null ? output.GetComponent<Camera>() : Camera.main;
                sun = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).FirstOrDefault(l => l.type == LightType.Directional);
                g = Object.FindFirstObjectByType<PSXGlobals>();
                Rain2.PushGlass2(); TireSpray.PushCarDrops2(); RainLook.Push();
                var player = Object.FindFirstObjectByType<CarController>();
                var sp = new GameObject("WL_Spot").transform;
                sp.SetPositionAndRotation(player.transform.position, Quaternion.Euler(0f, player.transform.eulerAngles.y, 0f));
                sp.position += sp.forward * float.Parse(Env("WL_AHEAD", "0"), System.Globalization.CultureInfo.InvariantCulture);
                if (Physics.Raycast(sp.position + Vector3.up * 5f, Vector3.down, out var hit, 50f)) sp.position = hit.point;
                foreach (var cc in Object.FindObjectsByType<CarController>(FindObjectsSortMode.None))
                    foreach (var r in cc.GetComponentsInChildren<Renderer>()) r.enabled = false;
                cam.nearClipPlane = 0.05f; cam.farClipPlane = 3000f;
                log.AppendLine($"scene {scenePath} spot {sp.position} yaw {sp.eulerAngles.y:0}");
                foreach (var part in Env("WL_PARTS", "coat2").Split(','))
                {
                    try
                    {
                        if (part == "paint") Paint(sp);
                        else if (part == "damp") Damp(sp);
                        else if (part == "far") Far(sp);
                        else if (part == "spots") Spots();
                        else if (part == "coat") Coat();
                        else if (part == "coat2") Coat2();
                        else if (part == "city") CityPart();
                    }
                    catch (System.Exception e) { log.AppendLine("EXCEPTION " + part + " " + e); Debug.LogException(e); }
                }
            }
            finally
            {
                CarDotsShots.W = keepW; CarDotsShots.H = keepH;
                Shader.SetGlobalFloat(ProbeId, 0f);
                WetLook.DampEven = WetLook.PaintAlways = WetLook.FarKeep = true; WetLook.Push();
                RaceHandoff.ClearAll();
                log.AppendLine($"WETLOOK DONE in {(System.DateTime.Now - t0).TotalSeconds:0} s");
                File.WriteAllText(Path.Combine(outDir, "wetlook.txt"), log.ToString());
            }
        }

        // ---- the world state -----------------------------------------------------------------------------
        static void World(int hour, int weather, int sky, float rate, int road)
        {
            RaceHandoff.TimeOfDayIndex = hour;
            RaceHandoff.WeatherOverride = weather; RaceHandoff.SkyOverride = sky;
            RaceHandoff.RainRateOverride = rate; RaceHandoff.RoadOverride = road;
            Seasons.Invalidate();
            if (sun != null) { TimeOfDay.Apply(hour, sun); Seasons.Invalidate(); TimeOfDay.Apply(hour, sun); }
            WetLook.Push();
            if (g != null) g.Apply();
            bool rain = weather == (int)Weather.Rain;
            Shader.SetGlobalFloat(PaintGloss.CarWetId, rain ? 1f : 0f);
            Shader.SetGlobalVector(PaintGloss.CarDropsId, new Vector4(rain ? 1f : 0f, 0f, 0f, 0f));
            if (rain) WeatherFx.Preview(Weather.Rain, cam, 2.5f); else WeatherFx.PreviewClear();
        }

        static void Look(Vector3 eye, Vector3 at, float fov)
        {
            cam.fieldOfView = fov;
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(at - eye));
            StreetLights.Push(eye, cam.transform.forward);
        }

        static Texture2D Shot() => CarDotsShots.Render(cam, output, true);

        static void Save(Texture2D t, string name)
        {
            File.WriteAllBytes(Path.Combine(outDir, name + ".png"), t.EncodeToPNG());
            Object.DestroyImmediate(t);
        }

        // ---- PAINT -----------------------------------------------------------------------------------------
        static readonly (string name, int w, int sky, float rate)[] Skies =
        {
            ("clear", (int)Weather.Clear, -1, -1f),
            ("overcast", (int)Weather.Clear, (int)SkyKind.Overcast, -1f),
            ("rain", (int)Weather.Rain, -1, -1f),
        };

        static void Paint(Transform sp)
        {
            var cars = CarDotsShots.ParseCars(Env("WL_CARS", "coupe_03:0,rally_sedan_99:0"));
            string[] colours = Env("WL_COLOURS", "black,white").Split(',');
            int ci = 0;
            foreach (var (key, skin) in cars)
            {
                string colour = colours[Mathf.Min(ci++, colours.Length - 1)];
                var def = CarModelLibrary.Load(key);
                if (def == null || skin >= def.SkinCount) { log.AppendLine($"paint: {key}:{skin} missing"); continue; }
                var shell = CarShell.Spawn(sp, def, skin, out _, solid: false);
                PSXTexDecode.StampTree(shell.gameObject);
                CarMatMask.Apply(def);
                PaintReflShots.Remember(shell.GetComponentsInChildren<Renderer>(true));
                PaintReflShots.Repaint(key, colour == "black" ? new Color(0.025f, 0.025f, 0.028f) : new Color(0.86f, 0.86f, 0.84f));
                PaintGloss.WriteAll(shell, 1f);
                var rends = shell.GetComponentsInChildren<Renderer>(true);
                Vector3 c = sp.position, f = sp.forward, up = Vector3.up;
                // the bonnet eye (slide 13): over the windscreen's foot, looking down the road
                var bonnetEye = c + up * 1.25f + f * 0.2f;
                var bonnetAt = c + f * 30f + up * 0.6f;
                // a 3/4 eye, the way the chase view shows the flank and the roof
                var qEye = c + f * 4.6f - sp.right * 3.6f + up * 1.55f;
                var qAt = c + f * 0.3f + up * 0.55f;
                CarDotsShots.W = 480; CarDotsShots.H = 270;
                log.AppendLine($"PAINT {key}:{skin} {colour} (mask {(rends.Any(r => r.sharedMaterial != null && r.sharedMaterial.HasProperty(CarMatMask.OnId) && r.sharedMaterial.GetFloat(CarMatMask.OnId) > 0.5f))}) - coat lift on the car's pixels, 0-255, OLD / NEW; bonnet | 3/4");
                foreach (var s in Skies)
                {
                    var line = new StringBuilder($"  {s.name,-9}");
                    for (int h = 0; h < TimeOfDay.Count; h++)
                    {
                        World(h, s.w, s.sky, s.rate, -1);
                        line.Append($" {TimeOfDay.Label(h)}");
                        foreach (var (eye, at, fov) in new[] { (bonnetEye, bonnetAt, 55f), (qEye, qAt, 40f) })
                        {
                            Look(eye, at, fov);
                            CarReflections.CaptureNow(shell, cam);
                            foreach (var r in rends) r.enabled = false;
                            var bare = Shot();
                            foreach (var r in rends) r.enabled = true;
                            Shader.SetGlobalFloat(ProbeId, 1f);
                            var off = Shot();
                            Shader.SetGlobalFloat(ProbeId, 0f);
                            WetLook.PaintAlways = false; WetLook.Push();
                            var old = Shot();
                            WetLook.PaintAlways = true; WetLook.Push();
                            var nu = Shot();
                            line.Append($" {Lift(bare, off, old):0.0}/{Lift(bare, off, nu):0.0}");
                            foreach (var t in new[] { bare, off, old, nu }) Object.DestroyImmediate(t);
                        }
                        line.Append(" |");
                    }
                    log.AppendLine(line.ToString());
                }
                // the frames: his slide 13 (clear afternoon, the bonnet) and an overcast dusk, OLD | NEW at 1280
                CarDotsShots.W = 1280; CarDotsShots.H = 720;
                foreach (var (tag, h, s) in new[] { ("afternoon_clear", TimeOfDay.Afternoon, Skies[0]), ("dusk_overcast", TimeOfDay.Dusk, Skies[1]) })
                {
                    World(h, s.w, s.sky, s.rate, -1);
                    foreach (var (vn, eye, at, fov) in new[] { ("bonnet", bonnetEye, bonnetAt, 55f), ("quarter", qEye, qAt, 40f) })
                    {
                        Look(eye, at, fov);
                        CarReflections.CaptureNow(shell, cam);
                        WetLook.PaintAlways = false; WetLook.Push(); Save(Shot(), $"paint_{key}_{colour}_{tag}_{vn}_OLD");
                        WetLook.PaintAlways = true; WetLook.Push(); Save(Shot(), $"paint_{key}_{colour}_{tag}_{vn}_NEW");
                    }
                }
                PaintReflShots.Restore();
                CarReflections.Off();
                Object.DestroyImmediate(shell.gameObject);
            }
        }

        /// <summary>The coat's mean lift over the bare paint, on the car's pixels (those the car changes).</summary>
        static float Lift(Texture2D bare, Texture2D off, Texture2D on)
        {
            var b = bare.GetPixels32(); var o = off.GetPixels32(); var n = on.GetPixels32();
            double sum = 0; int count = 0;
            for (int i = 0; i < b.Length; i++)
            {
                int d = Mathf.Abs(o[i].r - b[i].r) + Mathf.Abs(o[i].g - b[i].g) + Mathf.Abs(o[i].b - b[i].b);
                if (d < 9) continue;
                count++;
                sum += (n[i].r + n[i].g + n[i].b - o[i].r - o[i].g - o[i].b) / 3.0;
            }
            return count > 0 ? (float)(sum / count) : 0f;
        }

        // ---- DAMP ------------------------------------------------------------------------------------------
        static void Damp(Transform sp)
        {
            CarDotsShots.W = 1280; CarDotsShots.H = 720;
            Vector3 c = sp.position, f = sp.forward, up = Vector3.up;
            var views = new[]
            {
                ("bonnet", c + up * 1.2f, c + f * 60f + up * 0.2f, 55f),
                ("above", c - f * 4f + up * 22f, c + f * 22f, 60f),
            };
            foreach (var (tag, w, rate, road) in new[]
            {
                ("damp_road", (int)Weather.Clear, -1f, (int)SurfaceKind.Damp),
                ("light_rain", (int)Weather.Rain, 0.45f, -1),
            })
            {
                World(TimeOfDay.Afternoon, w, -1, rate, road);
                log.AppendLine($"DAMP {tag}: road water {Seasons.Now.road.water:0.00} precip {Seasons.Now.precipRate:0.00} ({RainRule.Level(Seasons.Now.precipRate)})");
                foreach (var (vn, eye, at, fov) in views)
                {
                    Look(eye, at, fov);
                    WetLook.DampEven = false; WetLook.Push(); Save(Shot(), $"{tag}_{vn}_OLD");
                    WetLook.DampEven = true; WetLook.Push(); Save(Shot(), $"{tag}_{vn}_NEW");
                }
            }
        }

        // ---- FAR -------------------------------------------------------------------------------------------
        static void Far(Transform sp)
        {
            CarDotsShots.W = 1280; CarDotsShots.H = 720;
            Vector3 c = sp.position, f = sp.forward, up = Vector3.up;
            Look(c + up * 1.2f + f * 0.5f, c + f * 120f + up * 1.0f, 45f);
            foreach (var (tag, h, road) in new[] { ("noon_dry", TimeOfDay.Noon, -1), ("noon_damp", TimeOfDay.Noon, (int)SurfaceKind.Damp), ("dusk_dry", TimeOfDay.Dusk, -1) })
            {
                World(h, (int)Weather.Clear, -1, -1f, road);
                WetLook.FarKeep = false; WetLook.Push(); Save(Shot(), $"far_{tag}_OLD");
                WetLook.FarKeep = true; WetLook.Push(); Save(Shot(), $"far_{tag}_NEW");
                // no water at all: what the far glow is when the mirror is gone
                if (g != null) { g.wetness = g.wetWater = g.wetDamp = 0f; g.Apply(); Save(Shot(), $"far_{tag}_NOWATER"); }
            }
        }

        // ---- SPOTS: his slide 13 and slide 16 places, by the HUD's km to go --------------------------------
        static TrackPath Path0() => Object.FindFirstObjectByType<TrackPath>();

        /// <summary>The station the HUD would call <paramref name="togoM"/> to go, its point on the right lane and its heading.</summary>
        static bool At(TrackPath tp, float togoM, float laneOff, out Vector3 pos, out Vector3 fwd)
        {
            int fin = tp.finishIndex > 0 ? tp.finishIndex : tp.Count - 1;
            int i = Mathf.Clamp(fin - Mathf.RoundToInt(togoM / tp.spacing), 0, tp.Count - 2);
            fwd = (tp.waypoints[i + 1] - tp.waypoints[i]); fwd.y = 0f; fwd.Normalize();
            var right = Vector3.Cross(Vector3.up, fwd);
            pos = tp.waypoints[i] + right * laneOff;
            if (Physics.Raycast(pos + Vector3.up * 6f, Vector3.down, out var hit, 30f)) pos = hit.point;
            return true;
        }

        static void Spots()
        {
            var tp = Path0();
            if (tp == null) { log.AppendLine("spots: no TrackPath"); return; }
            log.AppendLine($"SPOTS path {tp.name}: {tp.Count} stations x {tp.spacing} m = {tp.TotalLength:0} m, finish {tp.finishIndex}, p2p {tp.pointToPoint}, reversed {tp.reversed}");
            RaceHandoff.CalendarDay = DebugWorldOps.DayIn(Season.Summer);
            CarDotsShots.W = 989 * 2 / 2; CarDotsShots.H = 874 * 2 / 2;
            // slide 16 and its neighbours: a chase eye 6 m behind, 2 m up; the renderers on his pixel's ray
            foreach (var km in Env("WL_KM16", "").Split(new[] { ',' }, System.StringSplitOptions.RemoveEmptyEntries))
            {
                float togo = float.Parse(km, System.Globalization.CultureInfo.InvariantCulture) * 1000f;
                At(tp, togo, 1.8f, out var pos, out var fwd);
                World(TimeOfDay.Noon, (int)Weather.Clear, -1, -1f, -1);
                var eye = pos - fwd * 6f + Vector3.up * 2.1f;
                Look(eye, pos + fwd * 40f + Vector3.up * 1.2f, 60f);
                WetLook.FarKeep = false; WetLook.Push(); Save(Shot(), $"s16_{km}km_OLD");
                WetLook.FarKeep = true; WetLook.Push(); Save(Shot(), $"s16_{km}km_NEW");
                Look(eye, pos + fwd * 40f + Vector3.up * 1.2f, 22f);
                WetLook.FarKeep = false; WetLook.Push(); Save(Shot(), $"s16_{km}km_zoom_OLD");
                WetLook.FarKeep = true; WetLook.Push(); Save(Shot(), $"s16_{km}km_zoom_NEW");
                var ray = cam.ViewportPointToRay(new Vector3(490f / 989f, 1f - 332f / 874f, 0f));
                var ray2 = cam.ViewportPointToRay(new Vector3(650f / 989f, 1f - 410f / 874f, 0f));
                log.AppendLine($"  {km} km to go: eye {eye} heading {fwd}");
                foreach (var (tag, r) in new (string, Ray)[0])
                    foreach (var rd in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                    {
                        if (!rd.enabled || !rd.gameObject.activeInHierarchy) continue;
                        var b = rd.bounds;
                        if (b.size.magnitude > 400f) continue;
                        if (!b.IntersectRay(r, out float d) || d < 15f || d > 300f) continue;
                        var m = rd.sharedMaterial;
                        string tex = m != null && m.HasProperty("_MainTex") && m.GetTexture("_MainTex") != null ? m.GetTexture("_MainTex").name : "-";
                        log.AppendLine($"    {tag} {d:0} m  {rd.name} [{rd.GetType().Name}] size {b.size} shader {(m != null ? m.shader.name : "-")} mat {(m != null ? m.name : "-")} tex {tex}");
                    }
            }
            // slide 13: the bonnet at 9.65 km to go, clear summer afternoon
            var def = CarModelLibrary.Load(Env("WL_CAR13", "coupe_03"));
            At(tp, 9650f, 1.8f, out var p13, out var f13);
            var spot = new GameObject("WL_13").transform;
            spot.SetPositionAndRotation(p13, Quaternion.LookRotation(f13));
            var shell = CarShell.Spawn(spot, def, 0, out _, solid: false);
            PSXTexDecode.StampTree(shell.gameObject);
            CarMatMask.Apply(def);
            PaintReflShots.Remember(shell.GetComponentsInChildren<Renderer>(true));
            PaintReflShots.Repaint(Env("WL_CAR13", "coupe_03"), new Color(0.025f, 0.025f, 0.028f));
            PaintGloss.WriteAll(shell, 1f);
            CarDotsShots.W = 1280; CarDotsShots.H = 685;
            foreach (var (where, togo13) in new[] { ("forest", 9650f), ("open", float.Parse(Env("WL_OPEN_KM", "11.6"), System.Globalization.CultureInfo.InvariantCulture) * 1000f) })
            foreach (int h in new[] { TimeOfDay.Noon })
            {
                World(h, (int)Weather.Clear, -1, -1f, -1);
                At(tp, togo13, 1.8f, out p13, out f13);
                spot.SetPositionAndRotation(p13, Quaternion.LookRotation(f13));
                shell.SetPositionAndRotation(p13, Quaternion.LookRotation(f13));
                // THE GAME'S HOOD LENS (ChaseCamera.HoodFor, the box the game falls back to): its place and pitch
                var hl = ChaseCamera.HoodFor(new Vector3(0f, 0.72f, 0.05f), new Vector3(1.72f, 1.0f, 4.1f), def);
                var be = spot.TransformPoint(hl.pos);
                cam.fieldOfView = ChaseCamera.FOVFor(ChaseCamera.View.Hood, 58f, 25f, 60f, 1280f / 685f);
                cam.transform.SetPositionAndRotation(be, spot.rotation * Quaternion.Euler(hl.pitch, 0f, 0f));
                StreetLights.Push(be, cam.transform.forward);
                log.AppendLine($"  hood lens local {hl.pos} pitch {hl.pitch:0.0} fov {cam.fieldOfView:0.0} cut {hl.cut}");
                if (hl.cut)
                {
                    foreach (var r in shell.GetComponentsInChildren<Renderer>(true)) if (CabinClip.Cuts(r)) CabinClip.Mark(r);
                    CabinClip.Open(shell, hl.cutZ, new Vector3(0f, 0.72f, 0.05f), new Vector3(1.72f, 1.0f, 4.1f));
                }
                CarReflections.CaptureNow(shell, cam);
                log.AppendLine($"  13 at {p13} {TimeOfDay.Label(h)}: envOn {Shader.GetGlobalFloat("_PSXEnvOn")} paintWorld {Shader.GetGlobalVector("_PSXPaintWorld")} exposure {Shader.GetGlobalFloat("_PSXExposure")}");
                WetLook.PaintAlways = false; WetLook.Push(); Save(Shot(), $"s13_{where}_bonnet_OLD");
                WetLook.PaintAlways = true; WetLook.Push(); Save(Shot(), $"s13_{where}_bonnet_NEW");
                // what the game draws when the panorama is missing (reflections off / not yet drawn)
                CarReflections.Off();
                WetLook.PaintAlways = false; WetLook.Push(); Save(Shot(), $"s13_{where}_bonnet_NOPANO_OLD");
                WetLook.PaintAlways = true; WetLook.Push(); Save(Shot(), $"s13_{where}_bonnet_NOPANO_NEW");
            }
            CabinClip.Close();
            PaintReflShots.Restore();
            Object.DestroyImmediate(shell.gameObject);
        }


        // ---- COAT (paint-1217): the coat's trade, OLD | NEW (WetLook.PaintAlways), the hood at 9650 m and the chase
        // view on four colours at noon in the open, under the trees, at dusk and in rain ----------------------------
        static void Coat()
        {
            var tp = Path0();
            if (tp == null) { log.AppendLine("coat: no TrackPath"); return; }
            string key = Env("WL_CAR13", "coupe_03");
            var def = CarModelLibrary.Load(key);
            var spot = new GameObject("WL_COAT").transform;
            At(tp, 9650f, 1.8f, out var p0, out var f0);
            spot.SetPositionAndRotation(p0, Quaternion.LookRotation(f0));
            var shell = CarShell.Spawn(spot, def, 0, out _, solid: false);
            PSXTexDecode.StampTree(shell.gameObject);
            CarMatMask.Apply(def);
            PaintReflShots.Remember(shell.GetComponentsInChildren<Renderer>(true));
            var colours = new (string n, Color c)[]
            {
                ("mint", new Color(0.57f, 0.68f, 0.61f)), ("white", new Color(0.86f, 0.86f, 0.84f)),
                ("red", new Color(0.72f, 0.06f, 0.05f)), ("black", new Color(0.025f, 0.025f, 0.028f)),
            };
            var conds = new (string n, float togo, int hour, int w)[]
            {
                ("open_noon", 11600f, TimeOfDay.Noon, (int)Weather.Clear),
                ("trees_noon", 9650f, TimeOfDay.Noon, (int)Weather.Clear),
                ("trees_dusk", 9650f, TimeOfDay.Dusk, (int)Weather.Clear),
                ("open_rain", 11600f, TimeOfDay.Noon, (int)Weather.Rain),
            };
            CarDotsShots.W = 640; CarDotsShots.H = 360;
            void Place(float togo)
            {
                At(tp, togo, 1.8f, out var p, out var f);
                spot.SetPositionAndRotation(p, Quaternion.LookRotation(f));
                shell.SetPositionAndRotation(p, Quaternion.LookRotation(f));
            }
            void Pair(string name)
            {
                CarReflections.CaptureNow(shell, cam);
                WetLook.PaintAlways = false; WetLook.Push(); Save(Shot(), name + "_OLD");
                WetLook.PaintAlways = true; WetLook.Push(); Save(Shot(), name + "_NEW");
            }
            // the hood at his place, mint (PC129's pale car), noon
            PaintReflShots.Repaint(key, colours[0].c);
            PaintGloss.WriteAll(shell, 1f);
            Place(9650f);
            World(TimeOfDay.Noon, (int)Weather.Clear, -1, -1f, -1);
            var hl = ChaseCamera.HoodFor(new Vector3(0f, 0.72f, 0.05f), new Vector3(1.72f, 1.0f, 4.1f), def);
            if (hl.cut)
            {
                foreach (var r in shell.GetComponentsInChildren<Renderer>(true)) if (CabinClip.Cuts(r)) CabinClip.Mark(r);
                CabinClip.Open(shell, hl.cutZ, new Vector3(0f, 0.72f, 0.05f), new Vector3(1.72f, 1.0f, 4.1f));
            }
            var be = spot.TransformPoint(hl.pos);
            cam.fieldOfView = ChaseCamera.FOVFor(ChaseCamera.View.Hood, 58f, 25f, 60f, 16f / 9f);
            cam.transform.SetPositionAndRotation(be, spot.rotation * Quaternion.Euler(hl.pitch, 0f, 0f));
            StreetLights.Push(be, cam.transform.forward);
            CarDotsShots.W = 1280; CarDotsShots.H = 720;
            Pair("coat_hood_mint");
            CabinClip.Close();
            CarDotsShots.W = 640; CarDotsShots.H = 360;
            foreach (var cd in conds)
            {
                Place(cd.togo);
                World(cd.hour, cd.w, -1, -1f, -1);
                var eye = spot.position - spot.forward * 6.2f + Vector3.up * 2.1f + spot.right * 0.6f;
                cam.fieldOfView = 55f;
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(spot.position + Vector3.up * 0.7f + spot.forward * 2f - eye));
                StreetLights.Push(eye, cam.transform.forward);
                foreach (var col in colours)
                {
                    PaintReflShots.Repaint(key, col.c);
                    PaintGloss.WriteAll(shell, 1f);
                    Pair($"coat_{cd.n}_{col.n}");
                }
            }
            PaintReflShots.Restore();
            Object.DestroyImmediate(shell.gameObject);
            log.AppendLine("coat: done");
        }

        // ---- COAT 2 (paint-1217 r2): the bonnet OLD | R1 | NEW on mint, white, silver; rear quarters; the flank's loss ----
        static readonly int CoatR1Id = Shader.PropertyToID("_PSXCoatR1");
        static void Coat2()
        {
            var tp = Path0();
            string key = Env("WL_CAR13", "coupe_03");
            var def = CarModelLibrary.Load(key);
            var spot = new GameObject("WL_COAT2").transform;
            At(tp, 9650f, 1.8f, out var p0, out var f0);
            spot.SetPositionAndRotation(p0, Quaternion.LookRotation(f0));
            var shell = CarShell.Spawn(spot, def, 0, out _, solid: false);
            PSXTexDecode.StampTree(shell.gameObject);
            CarMatMask.Apply(def);
            PaintReflShots.Remember(shell.GetComponentsInChildren<Renderer>(true));
            var rends = shell.GetComponentsInChildren<Renderer>(true);
            var cols = new (string n, Color c)[]
            {
                ("mint", new Color(0.57f, 0.68f, 0.61f)), ("white", new Color(0.86f, 0.86f, 0.84f)),
                ("silver", new Color(0.66f, 0.67f, 0.69f)), ("red", new Color(0.72f, 0.06f, 0.05f)),
            };
            World(TimeOfDay.Noon, (int)Weather.Clear, -1, -1f, -1);
            void Mode(int m) { WetLook.PaintAlways = m > 0; WetLook.Push(); Shader.SetGlobalFloat(CoatR1Id, m == 1 ? 1f : 0f); }
            // 1. the bonnet from the hood lens
            var hl = ChaseCamera.HoodFor(new Vector3(0f, 0.72f, 0.05f), new Vector3(1.72f, 1.0f, 4.1f), def);
            foreach (var r in rends) if (CabinClip.Cuts(r)) CabinClip.Mark(r);
            CabinClip.Open(shell, hl.cutZ, new Vector3(0f, 0.72f, 0.05f), new Vector3(1.72f, 1.0f, 4.1f));
            var be = spot.TransformPoint(hl.pos);
            cam.fieldOfView = ChaseCamera.FOVFor(ChaseCamera.View.Hood, 58f, 25f, 60f, 16f / 9f);
            cam.transform.SetPositionAndRotation(be, spot.rotation * Quaternion.Euler(hl.pitch, 0f, 0f));
            StreetLights.Push(be, cam.transform.forward);
            CarReflections.CaptureNow(shell, cam);
            CarDotsShots.W = 1280; CarDotsShots.H = 720;
            foreach (var c in cols)
            {
                if (c.n == "red") continue;
                PaintReflShots.Repaint(key, c.c); PaintGloss.WriteAll(shell, 1f);
                foreach (var (m, tag) in new[] { (0, "OLD"), (1, "R1"), (2, "NEW") }) { Mode(m); Save(Shot(), $"coat2_hood_{c.n}_{tag}"); }
            }
            CabinClip.Close();
            // 2. rear quarter close-ups, NEW, under the trees
            var rq = spot.position - spot.forward * 4.0f - spot.right * 3.0f + Vector3.up * 1.3f;
            cam.fieldOfView = 45f;
            cam.transform.SetPositionAndRotation(rq, Quaternion.LookRotation(spot.position + Vector3.up * 0.6f - rq));
            StreetLights.Push(rq, cam.transform.forward);
            CarReflections.CaptureNow(shell, cam);
            foreach (var c in cols)
            {
                if (c.n != "white" && c.n != "red") continue;
                PaintReflShots.Repaint(key, c.c); PaintGloss.WriteAll(shell, 1f);
                Mode(0); Save(Shot(), $"coat2_quarter_{c.n}_OLD");
                Mode(2); Save(Shot(), $"coat2_quarter_{c.n}_NEW");
            }
            // 3. the flank seen square on, 5 m off: the coat's loss against the bare paint (every reflection off)
            var se = spot.position - spot.right * 5f + Vector3.up * 0.75f;
            cam.fieldOfView = 40f;
            cam.transform.SetPositionAndRotation(se, Quaternion.LookRotation(spot.position + Vector3.up * 0.65f - se));
            StreetLights.Push(se, cam.transform.forward);
            CarReflections.CaptureNow(shell, cam);
            CarDotsShots.W = 640; CarDotsShots.H = 360;
            foreach (var c in cols)
            {
                PaintReflShots.Repaint(key, c.c); PaintGloss.WriteAll(shell, 1f);
                foreach (var r in rends) r.enabled = false;
                var bare = Shot();
                foreach (var r in rends) r.enabled = true;
                Shader.SetGlobalFloat(ProbeId, 1f); Mode(2); var off = Shot(); Shader.SetGlobalFloat(ProbeId, 0f);
                var line = new StringBuilder($"FLANK {c.n} square on, mean of the car's pixels vs the bare paint:");
                foreach (var (m, tag) in new[] { (0, "OLD"), (1, "R1"), (2, "NEW") })
                {
                    Mode(m); var t = Shot();
                    line.Append($" {tag} {Ratio(bare, off, t):0.000}");
                    if (m == 2) Save(t, $"coat2_flank_{c.n}_NEW"); else Object.DestroyImmediate(t);
                }
                log.AppendLine(line.ToString());
                Object.DestroyImmediate(bare); Object.DestroyImmediate(off);
            }
            Mode(2);
            PaintReflShots.Restore();
            Object.DestroyImmediate(shell.gameObject);
            log.AppendLine("coat2: done");
        }

        /// <summary>Mean luminance of the car's pixels in <paramref name="on"/> over the same in <paramref name="off"/>.</summary>
        static float Ratio(Texture2D bare, Texture2D off, Texture2D on)
        {
            var b = bare.GetPixels32(); var o = off.GetPixels32(); var n = on.GetPixels32();
            double so = 0, sn = 0;
            for (int i = 0; i < b.Length; i++)
            {
                int d = Mathf.Abs(o[i].r - b[i].r) + Mathf.Abs(o[i].g - b[i].g) + Mathf.Abs(o[i].b - b[i].b);
                if (d < 9) continue;
                so += o[i].r * 0.2126 + o[i].g * 0.7152 + o[i].b * 0.0722;
                sn += n[i].r * 0.2126 + n[i].g * 0.7152 + n[i].b * 0.0722;
            }
            return so > 0 ? (float)(sn / so) : 0f;
        }
        // ---- CITY: a manhole lid and a rail crossing from the driver's eye at 20 / 60 / 100 / 150 m ----------
        static void CityPart()
        {
            bool cacheWas = PSXRacing.City.CityTileCache.Enabled;
            try
            {
                PSXRacing.City.CityTileCache.Enabled = false;
                var def = TrackCatalog.At(TrackCatalog.IndexOf("Charlotte"));
                if (!PSXScreenshotTool.Open(def, out var ccam, out var player)) { log.AppendLine("city: Charlotte did not open"); return; }
                cam = ccam; output = Object.FindFirstObjectByType<PSXCameraOutput>();
                sun = NightLookShots.FindSun(); g = Object.FindAnyObjectByType<PSXGlobals>();
                var world = Object.FindAnyObjectByType<PSXRacing.City.CityWorld>();
                var map = PSXRacing.City.CityMap.Get();
                foreach (var cc in Object.FindObjectsByType<CarController>(FindObjectsSortMode.None))
                    foreach (var r in cc.GetComponentsInChildren<Renderer>()) r.enabled = false;
                cam.nearClipPlane = 0.05f; cam.farClipPlane = 3000f;
                // N Graham St (the integ shots' edge 20287): a lid ahead of the eye
                var eg = map.edges[20287];
                Vector2 p0 = eg.PointAt(eg.length * 0.5f);
                PSXRacing.City.CityMeshes.RecordHardware = true; PSXRacing.City.CityMeshes.LidsBuilt.Clear();
                world.DropAll(); world.EnsureRing(new Vector3(p0.x, eg.YAt(eg.length * 0.5f), p0.y), 2); Physics.SyncTransforms();
                PSXRacing.City.CityMeshes.RecordHardware = false;
                var targets = new List<(string name, Vector3 at, Vector3 fwd)>();
                float bd = 1e9f; Vector3 lid = Vector3.zero, lidF = Vector3.forward;
                foreach (var (c, rad) in PSXRacing.City.CityMeshes.LidsBuilt)
                {
                    if (rad < 0.25f) continue;   // a manhole, not a valve lid
                    float d = Vector2.Distance(new Vector2(c.x, c.z), p0);
                    if (d < bd) { bd = d; lid = c; }
                }
                if (bd < 1e8f)
                {
                    // the lid's road: the nearest edge's tangent there
                    float best = 1e9f;
                    foreach (var e in map.edges)
                    {
                        if (e.length < 30f) continue;
                        for (float s0 = 0f; s0 <= e.length; s0 += 5f)
                        {
                            var q = e.PointAt(s0); float d = Vector2.Distance(q, new Vector2(lid.x, lid.z));
                            if (d < best) { best = d; var t = e.TangentAt(s0); lidF = new Vector3(t.x, 0f, t.y).normalized; }
                        }
                    }
                    targets.Add(("lid", lid, lidF));
                }
                else log.AppendLine("city: no manhole lid near N Graham St");
                // an at-grade rail crossing: the first one solved
                world.DropAll();
                PSXRacing.City.CityRail.Crossing xing = null;
                foreach (var x in PSXRacing.City.CityRail.Crossings) if (x.kind == "AT-GRADE" && x.edge >= 0) { xing = x; break; }
                if (xing == null)
                {
                    // build round the city's rail till one is solved
                    foreach (var w in PSXRacing.City.CityRail.Ways)
                    {
                        if (w == null) continue;
                        var tw = w.GetType().GetField("pts")?.GetValue(w) as Vector2[];
                        if (tw == null || tw.Length == 0) continue;
                        world.EnsureRing(new Vector3(tw[tw.Length / 2].x, 0f, tw[tw.Length / 2].y), 1);
                        foreach (var x in PSXRacing.City.CityRail.Crossings) if (x.kind == "AT-GRADE" && x.edge >= 0) { xing = x; break; }
                        if (xing != null) break;
                    }
                }
                if (xing != null)
                {
                    var e = map.edges[xing.edge];
                    float best = 1e9f, sb = 0f;
                    for (float s0 = 0f; s0 <= e.length; s0 += 1f) { float d = Vector2.Distance(e.PointAt(s0), xing.at); if (d < best) { best = d; sb = s0; } }
                    var t = e.TangentAt(sb);
                    targets.Add(("rail", new Vector3(xing.at.x, xing.roadY, xing.at.y), new Vector3(t.x, 0f, t.y).normalized));
                    log.AppendLine($"city: rail crossing on {xing.road} at {xing.at}");
                }
                else log.AppendLine("city: no at-grade rail crossing found");
                CarDotsShots.W = 1280; CarDotsShots.H = 720;
                foreach (var (name, at, f0) in targets)
                {
                    world.DropAll(); world.EnsureRing(at, 2); Physics.SyncTransforms();
                    var at2 = at; if (Physics.Raycast(at + Vector3.up * 5f, Vector3.down, out var hit, 20f)) at2.y = hit.point.y;
                    foreach (int h in new[] { TimeOfDay.Noon, TimeOfDay.Afternoon })
                    {
                        World(h, (int)Weather.Clear, -1, -1f, (int)SurfaceKind.Dry);
                        if (g != null) { g.wetness = g.wetWater = g.wetDamp = 0f; g.Apply(); }
                        foreach (float d in new[] { 20f, 60f, 100f, 150f })
                        {
                            foreach (float sgn in new[] { 1f, -1f })   // whichever way the road is clear
                            {
                                var f = f0 * sgn;
                                var right = Vector3.Cross(Vector3.up, f);
                                var eye = at2 - f * d + right * 1.6f + Vector3.up * 1.15f;
                                if (Physics.Raycast(eye + Vector3.up * 30f, Vector3.down, out var eh, 60f)) eye.y = eh.point.y + 1.15f;
                                cam.fieldOfView = 50f;
                                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(at2 + Vector3.up * 0.1f - eye));
                                StreetLights.Push(eye, cam.transform.forward);
                                foreach (bool nu in new[] { false, true })
                                {
                                    WetLook.FarKeep = nu; WetLook.Push();
                                    var t2 = Shot();
                                    var sp2 = cam.WorldToScreenPoint(at2 + Vector3.up * 0.02f);
                                    float sx = sp2.x * t2.width / cam.pixelWidth, sy = sp2.y * t2.height / cam.pixelHeight;
                                    float inner = Lum(t2, sx, sy, 0, 2), ring = Lum(t2, sx, sy, 8, 14);
                                    log.AppendLine($"  {name} {TimeOfDay.Label(h)} {d:0} m dir {sgn:+0;-0} {(nu ? "NEW" : "OLD")}: object {inner:0.0} road round it {ring:0.0} ratio {(ring > 0 ? inner / ring : 0):0.00} (px {sx:0},{sy:0})");
                                    if (sgn > 0) Save(t2, $"city_{name}_{h}_{d:0}m_{(nu ? "NEW" : "OLD")}"); else Object.DestroyImmediate(t2);
                                }
                            }
                        }
                    }
                }
                world.DropAll();
            }
            finally { PSXRacing.City.CityTileCache.Enabled = cacheWas; }
        }

        /// <summary>Mean luminance (0-255) of the pixels between radius r0 and r1 (square) round (x, y).</summary>
        static float Lum(Texture2D t, float x, float y, int r0, int r1)
        {
            double sum = 0; int n = 0;
            int cx = Mathf.RoundToInt(x), cy = Mathf.RoundToInt(y);
            for (int j = -r1; j <= r1; j++)
                for (int i = -r1; i <= r1; i++)
                {
                    if (Mathf.Max(Mathf.Abs(i), Mathf.Abs(j)) < r0) continue;
                    int px = cx + i, py = cy + j;
                    if (px < 0 || py < 0 || px >= t.width || py >= t.height) continue;
                    var c = t.GetPixel(px, py);
                    sum += (0.2126 * c.r + 0.7152 * c.g + 0.0722 * c.b) * 255.0; n++;
                }
            return n > 0 ? (float)(sum / n) : 0f;
        }
    }
}
