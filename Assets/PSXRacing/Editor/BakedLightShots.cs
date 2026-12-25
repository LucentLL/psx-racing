using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE BAKED SKY LIGHT ROLLOUT, photographed (2026-10-16): a venue's
    /// scene opened BY PATH (a lab-built stage need not be in the build
    /// settings), a race handed over as the LifeSim hands one (summer, clear,
    /// no traffic), the field let go, then the player parked on a spot.
    ///
    /// PSX_BL_VENUE (BlueRidge), PSX_BL_SPOT ("bridge" = mid-span of the
    /// longest deck, or a route fraction), PSX_BL_VIEWS (comma list:
    /// "chase"; "sideL"/"sideR" = standing on the land 18 m off that side of
    /// the deck, looking back at it; "highL"/"highR" = 12 m over the road,
    /// looking down at the land 14 m off that side; "mouthL"/"mouthR" =
    /// a driver stopped 15 m before it, looking into a side road), PSX_BL_PAIR (1: each
    /// view twice, the bake on (after_) and PSX_SKYVIS off on every material
    /// (before_) - the colour is read only under the keyword, so off is
    /// exactly the venue without the bake), PSX_BL_PREFIX (the file prefix
    /// without a pair), PSX_BL_NAME (the file stem), PSX_BL_HOUR (noon),
    /// PSX_BL_CAR, PSX_BL_OUT. Files: &lt;prefix&gt;_&lt;name&gt;_&lt;view&gt;.png.
    /// Needs a device (a watched editor). PSXRacing.EditorTools.BakedLightShots.Run
    /// </summary>
    public static class BakedLightShots
    {
        internal static string outDir, prefix, name, spot, carId;
        internal static string[] views;
        internal static bool pair, land;       // land: OLD = the ground, the side roads and the rock without their baked sky (skybake-1223)
        internal static bool relief;           // relief: OLD | NEW = the LAB row "hdrelief" (the normal maps the right way round, 12-25)
        internal static string[] hours;        // PSX_BL_HOURS: every view at each of these, one after the other
        internal static readonly System.Text.StringBuilder log = new System.Text.StringBuilder();
        static string ProjectDir => Path.GetDirectoryName(Application.dataPath);

        static string Env(string k, string d)
        {
            string v = System.Environment.GetEnvironmentVariable(k);
            return string.IsNullOrEmpty(v) ? d : v;
        }

        public static void Run()
        {
            string venue = Env("PSX_BL_VENUE", "BlueRidge");
            carId = Env("PSX_BL_CAR", "dodge_viper_gts__99");
            outDir = Env("PSX_BL_OUT", Path.Combine(ProjectDir, "Screenshots", "bakedlight"));
            prefix = Env("PSX_BL_PREFIX", "shot");
            name = Env("PSX_BL_NAME", venue);
            spot = Env("PSX_BL_SPOT", "0.3");
            views = Env("PSX_BL_VIEWS", "chase").Split(',');
            land = Env("PSX_BL_PAIR", "0") == "land";
            relief = Env("PSX_BL_PAIR", "0") == "relief";
            pair = Env("PSX_BL_PAIR", "0") == "1" || land || relief;
            hours = Env("PSX_BL_HOURS", "").Split(new[] { ',' }, System.StringSplitOptions.RemoveEmptyEntries);
            Directory.CreateDirectory(outDir);
            int trackIndex = -1;
            for (int i = 0; i < TrackCatalog.Count; i++) if (TrackCatalog.At(i).id == venue) trackIndex = i;
            int hour = System.Array.FindIndex(TimeOfDay.All, t => t.name.Equals(Env("PSX_BL_HOUR", "noon"), System.StringComparison.OrdinalIgnoreCase));
            if (hour < 0) hour = TimeOfDay.Noon;
            log.AppendLine($"baked light shots: {venue}, spot {spot}, views {string.Join(",", views)}, pair {pair}");
            string scene = "Assets/PSXRacing/Scenes/" + venue + ".unity";
            if (trackIndex < 0 || !File.Exists(Path.Combine(ProjectDir, scene))) { Finish("no venue or scene " + scene); return; }
            EditorSceneManager.OpenScene(scene);
            StageLookPasses.BeforePlay();   // (12-23)
            RaceHandoff.ClearAll();
            RaceHandoff.FromLifeSim = true;
            RaceHandoff.TrackIndex = trackIndex;
            RaceHandoff.TimeOfDayIndex = hour;
            RaceHandoff.WeatherOverride = (int)(System.Enum.TryParse(Env("PSX_BL_WEATHER", "Clear"), true, out Weather wx) ? wx : Weather.Clear);
            RaceHandoff.TrafficLevel = 0;
            int day = 1;
            while (day < 400 && Seasons.Of(day) != Season.Summer) day++;
            RaceHandoff.CalendarDay = int.TryParse(Env("PSX_BL_DAY", ""), out int calDay) ? calDay : day + 20;
            RaceHandoff.CarSpecId = carId;
            var cars = CarCatalog.All;
            int b = Mathf.Clamp(20, 0, cars.Count - 5);
            RaceHandoff.OpponentSpecIds = cars[b + 1].id + ";" + cars[b + 2].id + ";" + cars[b + 3].id;
            RaceHandoff.OpponentSkills = "1.0;0.95;0.9";
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }

        static void OnState(PlayModeStateChange st)
        {
            if (st != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            new GameObject("BakedLightShotsRunner").AddComponent<BakedLightShotsRunner>();
        }

        internal static void Done(string why)
        {
            EditorApplication.playModeStateChanged += st =>
            {
                if (st == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += () => Finish(why);
            };
            EditorApplication.ExitPlaymode();
        }

        static void Finish(string why)
        {
            log.AppendLine(why);
            File.WriteAllText(Path.Combine(ProjectDir, "PSXRacing_bakedlight_shots.txt"), log.ToString());
            Debug.Log("[BakedLightShots] " + log);
            EditorApplication.Exit(0);
        }
    }

    // (after every camera script of the frame, and after the forests queued their draws)
    [DefaultExecutionOrder(20000)]
    public class BakedLightShotsRunner : MonoBehaviour
    {
        // a hidden run (-batchmode, with a graphics card) draws no frames: the camera is rendered on request, as FallShots does
        string want; Camera wantCam;
        void LateUpdate()
        {
            if (want == null) return;
            PSXScreenshotTool.ShotAs(wantCam, "bakedlight/" + want, wantCam.transform.position, wantCam.transform.rotation);
            want = null;
        }

        IEnumerator Start()
        {
            var L = BakedLightShots.log;
            Camera cam = null;
            for (int i = 0; i < 600 && cam == null; i++)
            {
                var go = GameObject.Find("PSXCamera");
                if (go != null) cam = go.GetComponent<Camera>();
                yield return null;
            }
            if (Application.isBatchMode) { QualitySettings.vSyncCount = 0; Time.captureFramerate = 30; }
            var rm = Object.FindAnyObjectByType<RaceManager>();
            var player = rm != null ? rm.playerCar : null;
            if (cam == null || player == null || rm.path == null || rm.path.Count < 8) { BakedLightShots.Done("no camera, player or path"); yield break; }
            // the bake's keyword on the scene's materials (and how many wear it)
            var keyed = new HashSet<Material>();
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
                foreach (var m in r.sharedMaterials)
                    if (m != null && m.IsKeywordEnabled("PSX_SKYVIS")) keyed.Add(m);
            L.AppendLine($"  {keyed.Count} materials wear PSX_SKYVIS; dress {SeasonDress.AppliedDress}, weather {Seasons.CurrentWeather}");
            yield return Wait(12f);

            var path = rm.path;
            var def = TrackCatalog.At(RaceHandoff.TrackIndex);
            TrackCatalog.EnsureStage(def);
            var rig = cam.GetComponent<ChaseCamera>();
            // "0.3;bridge@chase+highL": spots split by ';', each with its own
            // views after '@' (else PSX_BL_VIEWS); a file names its spot
            // when there are several
            string[] spots = BakedLightShots.spot.Split(';');
            foreach (var spotRaw in spots)
            {
                string[] sv = spotRaw.Trim().Split('@');
                string spotId = sv[0].Trim();
                if (spotId.Length == 0) continue;
                string[] views = sv.Length > 1 ? sv[1].Split('+') : BakedLightShots.views;
                string stem = BakedLightShots.name + (spots.Length > 1 ? "_" + spotId : "");
                if (spotId == "limbs" || spotId == "snowedge" || spotId == "citybark" || spotId == "trunks")   // (12-23) StageLookPasses: "limbs", "snowedge@7868,2579", "citybark@7868"
                {
                    PSXScreenshotTool.HeightOverride = 1080;
                    System.Func<string, IEnumerator> grab = f => Grab(cam, f);
                    if (spotId == "limbs") yield return StageLookPasses.Limbs(this, cam, path, player, grab);
                    else if (spotId == "trunks") yield return StageLookPasses.Trunks(sv[1], cam, path, player, grab);
                    else if (spotId == "citybark") yield return StageLookPasses.CityBark(sv[1], cam, path, player, grab);
                    else yield return StageLookPasses.SnowEdge(sv[1], cam, path, player, grab, f => { want = f; wantCam = cam; });
                    PSXScreenshotTool.HeightOverride = 0;
                    continue;
                }
            int i0;
            if (spotId == "bridge")
            {
                if (def.bridges == null || def.bridges.Length == 0) { L.AppendLine("  no bridges here"); continue; }
                Vector2 best = def.bridges[0];
                foreach (var b in def.bridges) if (b.y - b.x > best.y - best.x) best = b;
                i0 = Mathf.Clamp(Mathf.RoundToInt((best.x + best.y) * 0.5f / path.spacing), 1, path.Count - 2);
                L.AppendLine($"  longest deck {best.x:0}-{best.y:0} m: wp {i0}");
            }
            else if (spotId.StartsWith("side"))
            {
                // side1: before the mouth of a side road whose slope is rock, near the race road, the largest first; side2 the next ...
                var near = new List<(int tri, int wp, string who)>();
                foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Exclude))
                {
                    var m = mf.sharedMesh; var mr = mf.GetComponent<MeshRenderer>();
                    if (m == null || mr == null || !mf.name.StartsWith("SideRoad_") || !mf.name.EndsWith("_Edge")) continue;
                    var v = m.vertices; var ms = mr.sharedMaterials;
                    for (int k = 0; k < m.subMeshCount && k < ms.Length; k++)
                    {
                        if (ms[k] == null || !ms[k].name.Contains("_Bank")) continue;
                        var ix = m.GetTriangles(k); float best = 25f; int at0 = -1;
                        for (int q = 0; q < ix.Length; q += 9)
                        {
                            Vector3 p = mf.transform.TransformPoint(v[ix[q]]); int w = path.NearestIndex(p); Vector3 d = p - path.GetPoint(w); d.y = 0f;
                            if (d.magnitude < best) { best = d.magnitude; at0 = w; }
                        }
                        if (at0 >= 0) near.Add((ix.Length / 3, at0, $"{mf.name}, rock {best:0} m from the road's middle"));
                    }
                }
                near.Sort((x, y) => y.tri.CompareTo(x.tri));
                int ks = int.Parse(spotId.Substring(4)) - 1;
                if (ks >= near.Count) { L.AppendLine("  no " + spotId); continue; }
                i0 = Mathf.Clamp(near[ks].wp - Mathf.RoundToInt(16f / path.spacing), 1, path.Count - 2);
                L.AppendLine($"  {spotId} = wp {i0} ({i0 * path.spacing:0} m), {near[ks].who}");
            }
            else if (spotId.StartsWith("open") || spotId.StartsWith("wood"))
            {
                // open1 / wood1: where the baked ground beside the road (4 to 14 m off its middle) sees the most / the least sky,
                // over 25 m of road; open2, wood2 the next ... (150 m apart)
                bool wood = spotId.StartsWith("wood");
                var sum = new float[path.Count]; var num = new int[path.Count];
                foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Exclude))
                {
                    var m = mf.sharedMesh; var mr = mf.GetComponent<MeshRenderer>();
                    if (m == null || mr == null || mr.sharedMaterial == null || !(mr.sharedMaterial.name.EndsWith("_Ground") || mr.sharedMaterial.name.Contains("_Ground_") || mr.sharedMaterial.name.Contains("_RoadEdge"))) continue;
                    if (m.name.Contains("BankTop") || m.name.Contains("BankLip")) continue;
                    var c = m.colors32; var v = m.vertices; if (c == null || c.Length != v.Length) continue;
                    for (int k = 0; k < v.Length; k += 5)
                    {
                        Vector3 p = mf.transform.TransformPoint(v[k]); int w = path.NearestIndex(p);
                        Vector3 d = p - path.GetPoint(w); d.y = 0f;
                        if (d.magnitude < 4f || d.magnitude > 14f) continue;
                        sum[w] += c[k].r / 255f; num[w]++;
                    }
                }
                int half = Mathf.Max(1, Mathf.RoundToInt(12f / path.spacing));
                var list = new List<(float a, int wp)>();
                for (int w = half; w < path.Count - half - 1; w++)
                {
                    float ss = 0f; int nn = 0;
                    for (int q = w - half; q <= w + half; q++) { ss += sum[q]; nn += num[q]; }
                    if (nn >= 12) list.Add((wood ? ss / nn : -ss / nn, w));
                }
                list.Sort((x, y) => x.a.CompareTo(y.a));
                var got = new List<(float a, int wp)>();
                foreach (var c in list) if (!got.Exists(g => Mathf.Abs(g.wp - c.wp) * path.spacing < 150f)) got.Add(c);
                int k0 = int.Parse(spotId.Substring(4)) - 1;
                if (k0 >= got.Count) { L.AppendLine("  no " + spotId); continue; }
                i0 = Mathf.Clamp(got[k0].wp - Mathf.RoundToInt(10f / path.spacing), 1, path.Count - 2);
                L.AppendLine($"  {spotId} = wp {i0} ({i0 * path.spacing:0} m), the ground beside it sees {Mathf.Abs(got[k0].a):0.00} of the sky");
            }
            else if (spotId[0] == 'm' && float.TryParse(spotId.Substring(1), out float metres))
            {
                i0 = Mathf.Clamp(Mathf.RoundToInt(metres / path.spacing), 1, path.Count - 2);      // m1234: that far along the road
                L.AppendLine($"  {spotId} = wp {i0}");
            }
            else if (spotId.StartsWith("rock"))
            {
                // rock1: the largest road cut's middle, rock2 the next ... (each at least 150 m from those before it)
                var cuts = new List<(float a, int wp)>();
                foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Exclude))
                {
                    var m = mf.sharedMesh;
                    if (m == null || m.name.IndexOf("_StageBank", System.StringComparison.Ordinal) < 0 || m.name.Contains("Lip")) continue;
                    cuts.Add((m.bounds.size.y * Mathf.Max(m.bounds.size.x, m.bounds.size.z), path.NearestIndex(mf.transform.TransformPoint(m.bounds.center))));
                }
                cuts.Sort((x, y) => y.a.CompareTo(x.a));
                var far = new List<int>();
                foreach (var c in cuts) if (!far.Exists(w => Mathf.Abs(w - c.wp) * path.spacing < 150f)) far.Add(c.wp);
                int k = int.Parse(spotId.Substring(4)) - 1;
                if (k >= far.Count) { L.AppendLine("  no " + spotId); continue; }
                i0 = Mathf.Clamp(far[k] - Mathf.RoundToInt(14f / path.spacing), 1, path.Count - 2);
                L.AppendLine($"  {spotId} = wp {i0} ({i0 * path.spacing:0} m)");
            }
            else
            {
                float f = float.Parse(spotId, System.Globalization.CultureInfo.InvariantCulture);
                i0 = Mathf.Clamp(Mathf.RoundToInt(f * (path.Count - 1)), 1, path.Count - 2);
                L.AppendLine($"  spot {f} = wp {i0}");
            }
            var t = player.transform;
            float lift = t.position.y - path.GetPoint(path.NearestIndex(t.position)).y;
            Vector3 at = path.GetPoint(i0);
            Vector3 fwd = path.GetPoint(i0 + 1) - path.GetPoint(i0 - 1); fwd.y = 0f; fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
            player.TeleportTo(at + right * (path.roadWidth * 0.25f) + Vector3.up * lift, Quaternion.LookRotation(fwd, Vector3.up));
            yield return Wait(3f);

            foreach (var raw in views)
            {
                string v = raw.Trim();
                if (v.Length == 0) continue;
                bool posed = v != "chase" && v != "seat";
                var keepView = ChaseCamera.Current;
                if (v == "seat") { ChaseCamera.SetView(ChaseCamera.View.Cockpit); yield return Wait(1.5f); }
                if (posed)
                {
                    float side = v.EndsWith("L") ? -1f : 1f;
                    Vector3 eye, look;
                    if (v.StartsWith("mouth"))      // from the driver's eye, stopped before a side road and looking into it (m = its own metres)
                    {
                        eye = at - fwd * 15f + right * (path.roadWidth * (side > 0f ? -0.25f : 0.25f)) + Vector3.up * 1.25f;
                        look = at + right * (side * 14f) + Vector3.up * 1.6f;
                    }
                    else if (v.StartsWith("side"))
                    {
                        Vector3 foot = at + right * (side * 18f) - fwd * 6f;
                        eye = new Vector3(foot.x, Ground(foot, at.y) + 3f, foot.z);
                        look = at + right * (side * 6f) + fwd * 8f + Vector3.down * 4f;
                    }
                    else
                    {
                        eye = at + right * (side * 4f) - fwd * 8f + Vector3.up * 12f;
                        Vector3 land = at + right * (side * 14f) + fwd * 10f;
                        look = new Vector3(land.x, Ground(land, at.y), land.z);
                    }
                    if (rig != null) rig.enabled = false;
                    cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye));
                    L.AppendLine($"  {v}: eye {eye.x:0.0},{eye.y:0.0},{eye.z:0.0} ({eye.y - at.y:0.0} m off the road), looking at {look.y - at.y:0.0} m");
                }
                var sunL = Object.FindAnyObjectByType<PSXGlobals>()?.sun;
                foreach (var hr in BakedLightShots.hours.Length > 0 ? BakedLightShots.hours : new[] { "" })
                {
                string tail = "_" + v;
                if (hr.Length > 0)
                {
                    int hi = System.Array.FindIndex(TimeOfDay.All, t0 => t0.name.Equals(hr.Trim(), System.StringComparison.OrdinalIgnoreCase));
                    if (hi < 0 || sunL == null) { L.AppendLine("  no hour " + hr + (sunL == null ? " (no sun)" : "")); continue; }
                    TimeOfDay.Apply(hi, sunL); tail += "_" + hr.Trim(); yield return Wait(1.5f);
                }
                if (BakedLightShots.relief)
                {
                    Time.timeScale = 0f; PSXScreenshotTool.HeightOverride = 1080;
                    HDRelief.On = false; yield return Grab(cam, "old_" + stem + tail);
                    HDRelief.On = true; yield return Grab(cam, "new_" + stem + tail);
                    HDRelief.On = HDRelief.Default; Time.timeScale = 1f; PSXScreenshotTool.HeightOverride = 0;
                }
                else if (BakedLightShots.land)
                {
                    Time.timeScale = 0f;      // (one moment for both: the wind moves every leaf between two frames)
                    PSXScreenshotTool.HeightOverride = 1080;
                    bool was = GroundSky.On;
                    GroundSky.On = true; yield return Grab(cam, "new_" + stem + tail);
                    // (a third picture where rock stands: LAB rockshade ON over the same baked sky)
                    if (spotId.StartsWith("rock") || spotId.StartsWith("side")) { bool rs = RockShade.On; RockShade.On = true; yield return Grab(cam, "shade_" + stem + tail); RockShade.On = rs; }
                    GroundSky.On = false;
                    foreach (var m in keyed) if (m.name.Contains("_Bank")) m.DisableKeyword("PSX_SKYVIS");
                    yield return Grab(cam, "old_" + stem + tail);
                    foreach (var m in keyed) if (m.name.Contains("_Bank")) m.EnableKeyword("PSX_SKYVIS");
                    GroundSky.On = was; Time.timeScale = 1f; PSXScreenshotTool.HeightOverride = 0;
                }
                else if (BakedLightShots.pair)
                {
                    yield return Grab(cam, "after_" + stem + tail);
                    foreach (var m in keyed) m.DisableKeyword("PSX_SKYVIS");
                    yield return Grab(cam, "before_" + stem + tail);
                    foreach (var m in keyed) m.EnableKeyword("PSX_SKYVIS");
                }
                else { PSXScreenshotTool.HeightOverride = 1080; yield return Grab(cam, BakedLightShots.prefix + "_" + stem + tail); PSXScreenshotTool.HeightOverride = 0; }
                }
                if (v == "seat") ChaseCamera.SetView(keepView);
                if (posed && rig != null) rig.enabled = true;
            }
            }
            BakedLightShots.Done("done");
        }

        /// <summary>The land under (x, z): the highest GROUND collider hit
        /// from 200 m over the road (not a trunk, not a deck), else the
        /// lowest hit, else the road's own height.</summary>
        static float Ground(Vector3 p, float roadY)
        {
            var hits = Physics.RaycastAll(new Vector3(p.x, roadY + 200f, p.z), Vector3.down, 600f, ~0, QueryTriggerInteraction.Ignore);
            float ground = float.NegativeInfinity, lowest = float.PositiveInfinity;
            foreach (var h in hits)
            {
                if (h.collider.attachedRigidbody != null) continue;   // a car
                if (h.collider.name.Contains("Ground") && h.point.y > ground) ground = h.point.y;
                if (h.point.y < lowest) lowest = h.point.y;
            }
            return !float.IsNegativeInfinity(ground) ? ground : lowest < float.PositiveInfinity ? lowest : roadY;
        }

        static IEnumerator Wait(float s)
        {
            float until = Time.realtimeSinceStartup + s;
            while (Time.realtimeSinceStartup < until) yield return null;
        }

        IEnumerator Grab(Camera cam, string file)
        {
            yield return null;
            yield return null;
            yield return null;
            if (Application.isBatchMode)
            {
                want = file; wantCam = cam;
                while (want != null) yield return null;
                BakedLightShots.log.AppendLine("  shot Screenshots/bakedlight/" + file + ".png");
                yield break;
            }
            var rt = cam.targetTexture;
            if (rt == null) { BakedLightShots.log.AppendLine("  " + file + ": camera has no target"); yield break; }
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            string full = Path.Combine(BakedLightShots.outDir, file + ".png");
            File.WriteAllBytes(full, tex.EncodeToPNG());
            Destroy(tex);
            BakedLightShots.log.AppendLine($"  shot {full} ({rt.width}x{rt.height})");
        }
    }
}
