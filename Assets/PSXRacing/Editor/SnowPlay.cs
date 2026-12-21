using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using PSXRacing.City;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// (snow 12-21, fleet 5.6) THE SNOW IN PLAY MODE, one Unity run, silent (batch mode, -psx-mute; no -quit): each venue
    /// loaded through the game's own handoff on the climate's first day after a snowfall, noon, solo, no traffic; the car
    /// stood on the road and the game's own chase camera behind it; the MESH trees in the frame (the round-4 bench and
    /// every edit-mode picture before it drew the old crossed cards instead: nothing asked the forest to draw).
    ///   PICTURES at 1920 x 1080 through the game's own display pass, OLD and NEW of the LAB row "snowhd" in ONE frame:
    ///     the chase view, the driver's eye (the car's shell hidden), both roadsides from the driver's eye, the nearest
    ///     conifer and broadleaf to the road, the street with the most roofs, and from 25 m up for the roofs.
    ///   COST: at the picture places, the chase view drawn to a texture in blocks of renders waited for (a 1-pixel read
    ///     back), ABBA pairs of the whole snow / one part off, plus a null A/A; 3840 x 2160 (his screen) and 1920 x 1080.
    ///     Submit = the main thread's share. A part off is a property of the materials already worn (no re-dress between).
    ///   PSX_SNOWPLAY = "LakeLure,ChimneyRock,Charlotte"  PSX_SNOWPLAY_PICS / _COST / _COMPILE = "0" leaves one out
    ///   PSX_SNOWPLAY_CITY = "dilworth,tryon,independence"   PSX_SNOWPLAY_ROUNDS = 10
    ///   -executeMethod PSXRacing.EditorTools.SnowPlay.RunAll
    /// Report: PSXRacing_snowplay.txt beside Assets; frames: Screenshots\snowhd_*.png.
    /// </summary>
    public static class SnowPlay
    {
        internal static bool done;
        static double hardUntil;
        internal static string Env(string k, string d) { var v = Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }
        internal static string OutFile => Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_snowplay.txt");
        internal static void Say(string s) { File.AppendAllText(OutFile, s + "\n"); Debug.Log("[SnowPlay] " + s); }
        internal static string[] Ids => Env("PSX_SNOWPLAY", "LakeLure,ChimneyRock,Charlotte").Split(',');

        public static void RunAll()
        {
            if (File.Exists(OutFile)) File.Delete(OutFile);
            Say($"SNOW PLAY {DateTime.Now:yyyy-MM-dd HH:mm:ss}; muted {(Environment.CommandLine.Contains("-psx-mute") ? "yes" : "NO")}; PC profile {PlatformProfile.PC}; {SystemInfo.graphicsDeviceName} {SystemInfo.graphicsDeviceType}");
            TexturePrefs.Enhanced = true;   // (PC_LOOK, EYES 12-21: the owner's tier; the rest of it is the environment's)
            done = false;
            hardUntil = EditorApplication.timeSinceStartup + 60.0 * float.Parse(Env("PSX_SNOWPLAY_MAXMIN", "45"), CultureInfo.InvariantCulture);
            EditorApplication.update += Watchdog;
            try
            {
                if (Env("PSX_SNOWPLAY_COMPILE", "1") != "0") SnowHDShots.CompileOnly(Say);
                if (!Handoff(Ids[0].Trim(), out int scene)) { Finish(1); return; }
                EditorSceneManager.OpenScene(EditorBuildSettings.scenes[scene].path);
                EditorSettings.enterPlayModeOptionsEnabled = true;
                EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
                EditorApplication.playModeStateChanged += OnState;
                EditorApplication.EnterPlaymode();
            }
            catch (Exception e) { Say("FAILED before play: " + e); Finish(1); }
        }

        /// <summary>What the game hands over for a free drive at a venue on the climate's day after snow.</summary>
        internal static bool Handoff(string id, out int scene)
        {
            int ti = TrackCatalog.IndexOf(id);
            scene = ti >= 0 ? TrackCatalog.SceneIndex(ti) : -1;
            var scenes = EditorBuildSettings.scenes;
            if (scene < 0 || scene >= scenes.Length || !File.Exists(scenes[scene].path)) { Say("no built scene for " + id); return false; }
            bool city = id == "Charlotte";
            RaceHandoff.ClearAll();
            RaceHandoff.FromLifeSim = true;
            RaceHandoff.FreeRoam = city;
            RaceHandoff.TrackIndex = ti;
            RaceHandoff.Solo = true;
            RaceHandoff.TrafficLevel = TrafficLevels.None;
            RaceHandoff.TimeOfDayIndex = TimeOfDay.Noon;
            RaceHandoff.StartFuelPct = 100f;
            var cars = CarCatalog.All;
            RaceHandoff.CarSpecId = CarCatalog.Get("sileighty__98") != null ? "sileighty__98" : cars[Mathf.Clamp(20, 0, cars.Count - 1)].id;   // one of the owner's cars, with its HD sheet
            // the first noon, Dec - Feb 1999-2008, with 3 cm or more lying, nothing falling and no fog
            int day = 0;
            int d0 = LifeRules.DayNumber(new DateTime(1999, 12, 1)), d1 = LifeRules.DayNumber(new DateTime(2008, 3, 1));
            for (int d = d0; d < d1 && day == 0; d++) { var c = Seasons.At(d, TimeOfDay.Noon, id); if (c.snowDepthCm >= 3f && c.precip == PrecipKind.None && !c.fog) day = d; }
            if (day == 0) { Say(id + ": no climate day after snow"); return false; }
            RaceHandoff.CalendarDay = day;
            Seasons.VenueOverride = id; Seasons.Forced = null; Seasons.Invalidate();
            var w = Seasons.At(day, TimeOfDay.Noon, id);
            Say($"\n== {id}: {LifeRules.DateLabel(day)}, snow {w.snowDepthCm:0} cm, road water {w.road.water:0.00} slush {w.road.slush:0.00} snow {w.road.snow:0.00}, sky {w.sky}");
            return true;
        }

        static void OnState(PlayModeStateChange s)
        {
            if (s == PlayModeStateChange.EnteredPlayMode) new GameObject("SnowPlayRunner").AddComponent<SnowPlayRunner>();
            else if (s == PlayModeStateChange.EnteredEditMode) { EditorApplication.playModeStateChanged -= OnState; Finish(done ? 0 : 2); }
        }

        static void Watchdog()
        {
            if (EditorApplication.timeSinceStartup < hardUntil) return;
            Say("HARD TIME LIMIT: ended by the watchdog");
            Finish(3);
        }

        static void Finish(int code)
        {
            EditorApplication.update -= Watchdog;
            Say("DONE " + DateTime.Now.ToString("HH:mm:ss") + " code " + code);
            EditorApplication.Exit(code);
        }
    }

    /// <summary>The bench's camera, held where a job wants it: after the chase and cockpit cameras, before the forest's cull.</summary>
    [DefaultExecutionOrder(1390)]
    public class SnowPlayRig : MonoBehaviour
    {
        public bool on; public Vector3 pos; public Quaternion rot; public float fov;
        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam == null) return;
            cam.aspect = 16f / 9f;   // (batch mode's window is 4:3: the forest would be culled to a narrower view than the picture's)
            if (!on) return;
            cam.transform.SetPositionAndRotation(pos, rot);
            if (fov > 1f) cam.fieldOfView = fov;
        }
    }

    // (after every camera script of the frame, and after the forests queued their draws for it)
    [DefaultExecutionOrder(20000)]
    public class SnowPlayRunner : MonoBehaviour
    {
        static void Say(string s) => SnowPlay.Say(s);
        static readonly CultureInfo I = CultureInfo.InvariantCulture;
        SnowPlayRig rig;
        Action late; int lateWait;
        string shots;
        CarController car;
        Rigidbody body;

        void LateUpdate()
        {
            if (late == null) return;
            if (lateWait > 0) { lateWait--; return; }
            var j = late; late = null;
            try { j(); } catch (Exception e) { Say("THREW " + e); }
        }

        /// <summary>Do this at the end of a frame drawn from here (the forest culled and queued for this very view).</summary>
        IEnumerator At(Vector3 pos, Quaternion rot, float fov, Action job, int settle = 3)
        {
            rig.pos = pos; rig.rot = rot; rig.fov = fov; rig.on = true;
            lateWait = settle; late = job;
            while (late != null) yield return null;
        }

        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            QualitySettings.vSyncCount = 0; Time.captureFramerate = 30;
            rig = gameObject.AddComponent<SnowPlayRig>();
            shots = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots"); Directory.CreateDirectory(shots);
            string ao = CarDotsShots.PlayerAO.Set(true);   // the player's occlusion (PlatformProfile.ApplyAO stops in the editor)
            Say("occlusion as the player's: " + (string.IsNullOrEmpty(ao) ? "set" : ao.Trim().Replace("\n", " ")));
            var ids = SnowPlay.Ids;
            for (int k = 0; k < ids.Length; k++)
            {
                string id = ids[k].Trim();
                if (k > 0)
                {
                    if (!SnowPlay.Handoff(id, out int scene)) continue;
                    rig.on = false; car = null; body = null;
                    SceneManager.LoadScene(scene);
                    yield return null; yield return null;
                }
                IEnumerator b = Venue(id);
                while (true)
                {
                    object cur = null; bool more;
                    try { more = b.MoveNext(); if (more) cur = b.Current; }
                    catch (Exception e) { more = false; Say(id + " THREW " + e); }
                    if (!more) break;
                    yield return cur;
                }
            }
            SnowPlay.done = true;
            CarDotsShots.PlayerAO.Restore();
            Time.captureFramerate = 0;
            EditorApplication.ExitPlaymode();
        }

        // ------------------------------------------------------------------ a venue
        IEnumerator Venue(string id)
        {
            bool city = id == "Charlotte";
            float until = Time.realtimeSinceStartup + 120f;
            while (Time.realtimeSinceStartup < until)
            {
                car = city ? (CityMode.Instance != null ? CityMode.Instance.player : null) : (RaceManager.Instance != null ? RaceManager.Instance.playerCar : null);
                if (car != null && Camera.main != null && (!city || (CityMode.Instance.world != null && CityMode.Instance.world.Map != null))) break;
                yield return null;
            }
            if (car == null || Camera.main == null) { Say(id + ": no car or camera after 120 s"); yield break; }
            body = car.GetComponent<Rigidbody>();
            var input = car.GetComponent<PlayerCarInput>();
            if (input != null) { input.inputEnabled = false; input.enabled = false; }
            foreach (var cv in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude)) cv.enabled = false;
            ChaseCamera.PreviewView(ChaseCamera.View.Chase);
            if (!city)
            {
                until = Time.realtimeSinceStartup + 30f;
                while (RaceManager.Instance.State == RaceManager.RaceState.Countdown && Time.realtimeSinceStartup < until) yield return null;
            }
            for (int i = 0; i < 20; i++) yield return null;
            int st = PSXTexDecode.StampAll();
            Say($"tier: profile {(PlatformProfile.PC ? "PC" : "WEB (!)")}, HD textures {(TextureHD.Want ? "ON" : "OFF (!)")} {TextureHD.SetCount} sets, live on {TextureHD.Applied} materials, enhanced {TextureTier.WantEnhanced}, HD car {(CarHD.Want ? "ON" : "OFF (!)")} {CarHD.Loaded} sheets, target {EditorUserBuildSettings.activeBuildTarget}, {st} materials stamped, car {RaceHandoff.CarSpecId}");
            Say($"{id}: ready {DateTime.Now:HH:mm:ss}, dress {SeasonDress.AppliedDress}, snow cover {Shader.GetGlobalFloat("_PSXSnowCover")}, HD twins {SnowHD.Count}, built {(SnowHD.Built ?? "STAGED")}, mesh trees {MeshForest.MeshTreesOn}");
            if (city) yield return CityPlaces(); else yield return StagePlaces(id);
        }

        // ------------------------------------------------------------------ a mountain stage
        IEnumerator StagePlaces(string id)
        {
            var path = RaceManager.Instance.path;
            var spots = new List<(string name, int i, bool cost)>();
            spots.Add((id == "LakeLure" ? "road" : "bend", path.Wrap(Mathf.RoundToInt((id == "LakeLure" ? 0.40f : 0.50f) * path.Count)), true));
            int ti = TownSpot(path, out int roofs);
            if (ti >= 0) spots.Add(("town", ti, true)); else Say("  no town roofs on this stage");
            foreach (var s in spots)
            {
                yield return Stand(path.GetPoint(s.i), path.GetTangent(s.i), path.roadWidth * 0.25f);
                if (s.name == "town") Say($"  town: path point {s.i}, {roofs} roof cells in view");
                yield return Views(id + "_" + s.name, s.name == "town", s.cost);
            }
            foreach (bool con in new[] { true, false })
            {
                if (!TreeSpot(path, con, out var foot, out float h, out string kind, out int pi)) { Say("  no " + (con ? "conifer" : "broadleaf") + " model near the road"); continue; }
                Vector3 p = path.GetPoint(pi), f = path.GetTangent(pi); f.y = 0f; f.Normalize();
                Vector3 r = Vector3.Cross(Vector3.up, f);
                float side = Mathf.Sign(Vector3.Dot(foot - p, r));
                // the driver's eye in the lane nearer the tree, 9 m short of it
                Vector3 eye = path.GetPoint(path.Wrap(pi - Mathf.RoundToInt(9f / path.spacing))) + r * (side * path.roadWidth * 0.25f) + Vector3.up * 1.25f;
                yield return Stand(eye - Vector3.up * 1.25f, f, 0f);
                Say($"  {(con ? "conifer" : "broadleaf")} {kind}, {h:0.0} m tall, {Vector3.Distance(eye, foot):0.0} m from the eye");
                Vector3 look = foot + Vector3.up * Mathf.Min(h * 0.42f, 5f) - eye;
                yield return Pair(id + "_tree" + (con ? "Conifer" : "Broadleaf"), eye, Quaternion.LookRotation(look), 58f, true);
            }
        }

        /// <summary>The path point with the most roof within 12-75 m ahead (3 m cells of the roof submeshes' triangles).</summary>
        int TownSpot(TrackPath path, out int cells)
        {
            cells = 0;
            var seen = new HashSet<Vector3Int>();
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
            {
                var mats = r.sharedMaterials;
                for (int k = 0; k < mats.Length; k++)
                {
                    if (mats[k] == null || !SnowHD.IsStageRoof(SnowHD.Original(mats[k]).name)) continue;
                    var mesh = r.GetComponent<MeshFilter>()?.sharedMesh;
                    if (mesh == null || !mesh.isReadable || r.isPartOfStaticBatch) { seen.Add(Vector3Int.RoundToInt(r.bounds.center / 3f)); continue; }
                    var v = mesh.vertices; var t = mesh.GetTriangles(Mathf.Min(k, mesh.subMeshCount - 1)); var m = r.localToWorldMatrix;
                    for (int q = 0; q + 2 < t.Length; q += 3) seen.Add(Vector3Int.RoundToInt(m.MultiplyPoint3x4((v[t[q]] + v[t[q + 1]] + v[t[q + 2]]) / 3f) / 3f));
                }
            }
            if (seen.Count == 0) return -1;
            var pts = new List<Vector3>(); foreach (var c in seen) pts.Add((Vector3)c * 3f);
            int best = -1; float bs = 0f;
            for (int i = 10; i < path.Count - 25; i += 3)
            {
                Vector3 p = path.GetPoint(i), f = path.GetPoint(i + 4) - p; f.y = 0f; f.Normalize();
                float s = 0f; int n = 0;
                foreach (var q in pts)
                {
                    Vector3 d = q - p; d.y = 0f; float m = d.magnitude;
                    if (m < 12f || m > 75f || Vector3.Dot(d, f) < m * 0.80f) continue;
                    s += 1f / (1f + m / 30f); n++;
                }
                if (s > bs) { bs = s; best = i; cells = n; }
            }
            return best;
        }

        /// <summary>The forest model of a kind nearest 6.5 m from the road's edge, away from the ends.</summary>
        bool TreeSpot(TrackPath path, bool conifer, out Vector3 foot, out float height, out string kind, out int pi)
        {
            foot = default; height = 0f; kind = null; pi = -1;
            var mf = FindAnyObjectByType<MeshForest>();
            if (mf == null || mf.inst == null || mf.variants == null) return false;
            var grid = new Dictionary<Vector2Int, List<int>>();
            for (int i = path.Count / 10; i < path.Count * 9 / 10; i++)
            {
                var p = path.GetPoint(i); var c = new Vector2Int(Mathf.FloorToInt(p.x / 16f), Mathf.FloorToInt(p.z / 16f));
                if (!grid.TryGetValue(c, out var l)) grid[c] = l = new List<int>(); l.Add(i);
            }
            float best = 1e9f, half = path.roadWidth * 0.5f;
            var root = mf.transform.localToWorldMatrix;
            for (int i = 0; i < mf.inst.Length; i++)
            {
                int vi = (int)mf.instScaleVar[i].y; var va = mf.variants[vi];
                if (va == null || va.conifer != conifer) continue;
                float h = va.height * mf.instScaleVar[i].x; if (h < 6f) continue;
                var q = root.MultiplyPoint3x4(new Vector3(mf.inst[i].x, mf.inst[i].y, mf.inst[i].z));
                int cx = Mathf.FloorToInt(q.x / 16f), cz = Mathf.FloorToInt(q.z / 16f);
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                        if (grid.TryGetValue(new Vector2Int(cx + dx, cz + dz), out var l))
                            foreach (int k in l)
                            {
                                var p = path.GetPoint(k); float d = new Vector2(p.x - q.x, p.z - q.z).magnitude - half;
                                if (d < 1f || d > 12f || Mathf.Abs(p.y - q.y) > 1.5f) continue;
                                float sc = Mathf.Abs(d - 3.5f);
                                if (sc < best) { best = sc; foot = q; height = h; pi = k; kind = va.lods[0] != null ? va.lods[0].name : "?"; }
                            }
            }
            return pi >= 0;
        }

        // ------------------------------------------------------------------ Charlotte
        IEnumerator CityPlaces()
        {
            var world = CityMode.Instance.world; var map = world.Map;
            // the kit's own table as this code builds it (a sandbox's city kit may be older than its slots)
            try { PSXRacingBuilder.EnsureCityTextures(); world.materials = PSXRacingBuilder.CityMaterials(); world.DropAll(); } catch (Exception e) { Say("  city materials: " + e.Message); }
            foreach (var raw in SnowPlay.Env("PSX_SNOWPLAY_CITY", "dilworth,tryon,independence").Split(','))
            {
                string n = raw.Trim(); Vector3 pos; Vector3 fwd; string street;
                if (n == "dilworth" || n == "millvillage")
                {
                    Vector2 at = n == "dilworth" ? CityRefSpots.LL(35.205589, -80.858297) : CityRefSpots.LL(35.244547, -80.800925);
                    if (!map.NearestRoadPoint(at, 120f, true, out int ei, out float s, out _)) { Say("  " + n + ": no road"); continue; }
                    var e = map.edges[ei]; Vector2 q = e.PointAt(s), t = e.TangentAt(s).normalized;
                    fwd = new Vector3(t.x, 0f, t.y); pos = new Vector3(q.x, e.YAt(s), q.y) + Vector3.Cross(Vector3.up, fwd) * (e.oneway ? 0f : e.width * 0.25f); street = e.name;
                }
                else if (!RouteStart(map, n, out pos, out fwd, out street)) { Say("  no route " + n); continue; }
                float t0 = Time.realtimeSinceStartup;
                car.TeleportTo(pos + Vector3.up * 0.6f, Quaternion.LookRotation(fwd));
                world.EnsureRing(pos, 2);
                yield return Stand(pos, fwd, 0f);
                // the streamed trees: every tile's fit done
                var mt = CityMeshTrees.Instance;
                while (Time.realtimeSinceStartup - t0 < 150f && (CityMeshTrees.Instance == null || CityMeshTrees.Instance.JobsPending > 0)) yield return null;
                PSXTexDecode.StampAll();   // (the new tiles' materials into the tier)
                yield return Stand(pos, fwd, 0f);
                mt = CityMeshTrees.Instance;
                Say($"  {n}: {street}, ready after {Time.realtimeSinceStartup - t0:0} s, mesh trees {(mt == null ? "none (cards)" : mt.JobsPending + " tiles pending, " + (mt.Forest != null ? mt.Forest.PoolUsed : 0) + " slots")}, HD twins {SnowHD.Count}");
                yield return Views("city_" + n, true, true);
                yield return CityTree("city_" + n, mt, pos);
            }
        }

        static bool RouteStart(CityMap map, string rid, out Vector3 pos, out Vector3 fwd, out string street)
        {
            pos = default; fwd = default; street = null;
            var r = map.RouteById(rid);
            if (r == null || r.edges == null) return false;
            float acc = 0f;
            for (int k = 0; k < r.edges.Length && k < r.dirs.Length; k++)
            {
                var e = map.edges[r.edges[k]];
                if (acc + e.length < r.startM) { acc += e.length; continue; }
                float into = Mathf.Clamp(r.startM - acc, 0f, e.length); bool fd = r.dirs[k] > 0; float s = fd ? into : e.length - into;
                Vector2 p = e.PointAt(s), t = e.TangentAt(s) * (fd ? 1f : -1f);
                fwd = new Vector3(t.x, 0f, t.y).normalized; street = e.name;
                pos = new Vector3(p.x, e.YAt(s), p.y) + Vector3.Cross(Vector3.up, fwd) * (e.oneway ? 0f : e.width * 0.25f);
                return true;
            }
            return false;
        }

        /// <summary>The street tree nearest the car, from the driver's eye 9 m short of it.</summary>
        IEnumerator CityTree(string name, CityMeshTrees mt, Vector3 at)
        {
            if (mt == null || mt.Forest == null) yield break;
            Vector3 foot = default; float h = 0f, bd = 1e9f; string kind = null;
            foreach (long key in mt.FittedKeys)
                foreach (var pl in mt.PlantsOf(key))
                {
                    float d = Vector3.Distance(new Vector3(pl.pos.x, at.y, pl.pos.z), at);
                    if (d < 7f || d > 70f || d > bd) continue;
                    var va = mt.Forest.variants[pl.variant]; float hh = va.height * pl.scale; if (hh < 5f) continue;
                    bd = d; foot = pl.pos; h = hh; kind = va.lods[0] != null ? va.lods[0].name : "?";
                }
            if (kind == null) { Say("  no mesh tree within 70 m"); yield break; }
            Vector3 to = foot - at; to.y = 0f; to.Normalize();
            Vector3 eye = foot - to * 9f; eye.y = Mathf.Max(at.y, foot.y) + 1.25f;
            Say($"  street tree {kind}, {h:0.0} m tall, {bd:0} m from the car");
            yield return Pair(name + "_tree", eye, Quaternion.LookRotation(foot + Vector3.up * Mathf.Min(h * 0.42f, 5f) - eye), 58f, true);
        }

        // ------------------------------------------------------------------ the pictures
        /// <summary>The car stood on the road here, facing along it, settled, the chase camera come round behind it.</summary>
        IEnumerator Stand(Vector3 p, Vector3 f, float lateral)
        {
            rig.on = false;
            f.y = 0f; f.Normalize();
            Vector3 pos = p + Vector3.Cross(Vector3.up, f) * lateral;
            if (Physics.Raycast(pos + Vector3.up * 4f, Vector3.down, out var hit, 12f, ~0, QueryTriggerInteraction.Ignore) && (hit.collider.attachedRigidbody == null)) pos = hit.point;
            pos += Vector3.up * 0.6f;
            for (int k = 0; k < 75; k++)
            {
                if (k < 20 || (body != null && body.linearVelocity.magnitude > 0.5f && k < 40)) car.TeleportTo(pos, Quaternion.LookRotation(f));
                yield return null;
            }
        }

        IEnumerator Views(string name, bool above, bool cost)
        {
            var cam = Camera.main;
            yield return null;
            Vector3 cp = cam.transform.position; Quaternion cr = cam.transform.rotation; float cf = cam.fieldOfView;
            Vector3 f = car.transform.forward; f.y = 0f; f.Normalize(); Vector3 r = Vector3.Cross(Vector3.up, f);
            Vector3 eye = car.transform.position + Vector3.up * 1.0f - r * 0.37f + f * 0.2f;
            if (SnowPlay.Env("PSX_SNOWPLAY_PICS", "1") != "0")
            {
                yield return Pair(name + "_chase", cp, cr, cf, false);
                yield return Pair(name + "_driver", eye, Quaternion.LookRotation(f * 20f + r * 3f - Vector3.up * 1.0f), 62f, true);
                yield return Pair(name + "_right", eye, Quaternion.LookRotation(f * 0.6f + r + Vector3.up * 0.05f), 62f, true);
                yield return Pair(name + "_left", eye, Quaternion.LookRotation(f * 0.6f - r + Vector3.up * 0.05f), 62f, true);
                if (above) yield return Pair(name + "_above", car.transform.position - f * 22f + Vector3.up * 25f, Quaternion.LookRotation(f * 60f - Vector3.up * 24f), 58f, false);
            }
            if (cost && SnowPlay.Env("PSX_SNOWPLAY_COST", "1") != "0") yield return Cost(name, cp, cr, cf);
        }

        /// <summary>OLD and NEW in one frame: the same view, light, trees and clouds.</summary>
        IEnumerator Pair(string name, Vector3 pos, Quaternion rot, float fov, bool hideCar)
        {
            var shell = hideCar ? car.GetComponentsInChildren<Renderer>() : new Renderer[0];
            var was = new List<Renderer>(); foreach (var r in shell) if (r.enabled) was.Add(r);
            yield return At(pos, rot, fov, () =>
            {
                foreach (var r in was) r.enabled = false;
                // PC135 the 128 px turf; OLD = PC136 as it ships (the pack's ground alone); NEW = every row of this round
                foreach (string state in new[] { "PC135", "OLD", "NEW" })
                {
                    bool nw = state == "NEW";
                    SnowHD.Near = SnowHD.Bank = SnowHD.Trees = SnowHD.Town = nw; SnowHD.Live = state != "PC135";
                    var cam = Camera.main;
                    cam.transform.SetPositionAndRotation(pos, rot);
                    StreetLights.Push(pos, rot * Vector3.forward);
                    // as the PC player's window shows it: full size, all eight bits, FXAA, the film grade and the halation
                    int w0 = CarDotsShots.W, h0 = CarDotsShots.H; CarDotsShots.W = 1920; CarDotsShots.H = 1080;
                    var tex = CarDotsShots.Render(cam, FindAnyObjectByType<PSXCameraOutput>(), true);
                    CarDotsShots.W = w0; CarDotsShots.H = h0;
                    if (tex == null) { Say("  no picture " + name); continue; }
                    File.WriteAllBytes(Path.Combine(shots, "snowhd_" + name + "_" + state + ".png"), tex.EncodeToPNG());
                    Destroy(tex);
                }
                foreach (var r in was) if (r != null) r.enabled = true;
            });
            rig.on = false;
        }

        // ------------------------------------------------------------------ the cost
        static void Part(string p, bool off)
        {
            float v = off ? 1f : 0f; var o = SnowHD.BenchOff;
            switch (p)
            {
                case "ALL SNOW": SnowHD.BenchOld(off); SnowWindrow.Shown = !off; return;
                case "ALL NEW ROWS": SnowWindrow.Shown = !off; SnowHD.Near = !off; return;   // (trees and town: no reads of their own)
                case "not lean": SnowHD.Lean = off; return;                                   // (+ = what being lean saves)
                case "bank": SnowWindrow.Shown = !off; return;
                case "near crust": o.x = v; break;
                case "sparkle": o.y = v; break;
                case "2nd normal": o.z = v; break;
                case "drifts": o.w = v; break;
                case "deep patches": SnowHD.DeepBlend = !off; return;
                case "HD path": SnowHD.BenchHD = !off; return;
            }
            SnowHD.BenchOff = o; SnowHD.PushGlobals();
        }

        IEnumerator Cost(string name, Vector3 pos, Quaternion rot, float fov)
        {
            int rounds = int.Parse(SnowPlay.Env("PSX_SNOWPLAY_ROUNDS", "10"), I);
            const int per = 5;
            foreach (var size in new[] { (w: 3840, h: 2160, parts: new[] { "ALL SNOW", "ALL NEW ROWS", "not lean", "bank", "near crust", "sparkle", "2nd normal", "drifts", "deep patches", "HD path" }),
                                         (w: 1920, h: 1080, parts: new[] { "ALL SNOW", "ALL NEW ROWS", "not lean" }) })
            {
                var rt = new RenderTexture(size.w, size.h, 32, RenderTextureFormat.ARGB32); rt.Create();
                var one = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                var sw = new System.Diagnostics.Stopwatch();
                (double all, double sub) Block()
                {
                    sw.Restart();
                    for (int k = 0; k < per; k++) RenderPipeline.SubmitRenderRequest(Camera.main, new RenderPipeline.StandardRequest { destination = rt });
                    double s = sw.Elapsed.TotalMilliseconds;
                    var prev = RenderTexture.active; RenderTexture.active = rt; one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); one.Apply(); RenderTexture.active = prev;
                    return (sw.Elapsed.TotalMilliseconds / per, s / per);
                }
                Say($"  COST {name} {size.w} x {size.h}: ABBA, {rounds} rounds x {per} renders, ms a frame; + = what the part costs");
                foreach (var p in size.parts)
                {
                    var d = new List<double>(); var ds = new List<double>(); var dn = new List<double>(); var with = new List<double>();
                    for (int r = 0; r < rounds; r++)
                        yield return At(pos, rot, fov, () =>
                        {
                            if (r == 0) { Block(); Part(p, true); Block(); Part(p, false); Block(); }   // both sides' variants warm
                            var a1 = Block(); Part(p, true); Block1(); var b1 = Block(); var b2 = Block(); Part(p, false); Block1(); var a2 = Block(); var a3 = Block();
                            d.Add((a1.all + a2.all - b1.all - b2.all) * 0.5); ds.Add((a1.sub + a2.sub - b1.sub - b2.sub) * 0.5); dn.Add(a3.all - a2.all); with.Add((a1.all + a2.all) * 0.5);
                            void Block1() => RenderPipeline.SubmitRenderRequest(Camera.main, new RenderPipeline.StandardRequest { destination = rt });
                        }, r == 0 ? 3 : 0);
                    Say($"    {p,-13} {Med(d),6:+0.00;-0.00} median  {Mean(d),6:+0.00;-0.00} +- {Se(d):0.00} mean   (main thread {Med(ds):+0.00;-0.00}; null {Med(dn):+0.00;-0.00} +- {Se(dn):0.00})   frame with it {Med(with):0.00}");
                }
                rig.on = false;
                rt.Release(); Destroy(rt); Destroy(one);
            }
        }

        static double Mean(List<double> l) { double s = 0; foreach (var x in l) s += x; return s / Math.Max(1, l.Count); }
        static double Med(List<double> l) { var c = new List<double>(l); c.Sort(); return c.Count == 0 ? 0 : c.Count % 2 == 1 ? c[c.Count / 2] : (c[c.Count / 2 - 1] + c[c.Count / 2]) * 0.5; }
        static double Se(List<double> l) { double m = Mean(l), s = 0; foreach (var x in l) s += (x - m) * (x - m); return Math.Sqrt(s / Math.Max(1, l.Count - 1) / Math.Max(1, l.Count)); }
    }
}
