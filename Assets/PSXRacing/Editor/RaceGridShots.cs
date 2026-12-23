using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using PSXRacing.City;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// EVERY CITY RACE'S GRID, IN THE GAME (STARTSIDE 12-22; owner, slide 19). Play mode, one editor session:
    ///   PSX_GRID_VENUES  comma list of venue ids (empty: every city race, forward and back, and free roam)
    ///   PSX_GRID_SHOTS   folder for the pictures (empty: none, -nographics will do)
    ///   -executeMethod PSXRacing.EditorTools.RaceGridShots.Run
    /// Each race is loaded as the menus hand it over, eight cars, and the cars are read where they STAND once the ground
    /// is under them: which half of the road, on the pavement, facing along it (RaceSideCheck.Judge). Pictures: from
    /// behind the player's car (slide 19's view) and from above. Report: &lt;project&gt;/PSXRacing_race_grids.txt.
    /// </summary>
    public static class RaceGridShots
    {
        internal static readonly List<int> queue = new List<int>();
        internal static readonly StringBuilder log = new StringBuilder();
        internal static int failures;
        internal static string ReportPath => Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_race_grids.txt");

        public static void Run()
        {
            queue.Clear(); log.Clear(); failures = 0;
            File.Delete(ReportPath);
            string want = System.Environment.GetEnvironmentVariable("PSX_GRID_VENUES");
            for (int i = 0; i < TrackCatalog.Count; i++)
            {
                var t = TrackCatalog.At(i);
                bool listed = false;
                if (!string.IsNullOrEmpty(want)) foreach (var p in want.Split(',')) if (p.Trim() == t.id) listed = true;
                if (string.IsNullOrEmpty(want) ? t.IsCityRace && !t.IsDeckRun || t.IsRoam && TrackCatalog.Offered(i) : listed) queue.Add(i);
            }
            if (queue.Count == 0) { File.WriteAllText(ReportPath, "FAIL no such venue: " + want); EditorApplication.Exit(1); return; }
            EditorSceneManager.OpenScene(EditorBuildSettings.scenes[TrackCatalog.SceneIndex(queue[0])].path);
            Prime(queue[0]);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }

        static void OnState(PlayModeStateChange st)
        {
            if (st != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            new GameObject("RaceGridShotsRunner").AddComponent<RaceGridShotsRunner>();
        }

        internal static void Prime(int venue)
        {
            RaceHandoff.ClearAll();
            RaceHandoff.FromLifeSim = true;
            RaceHandoff.TrackIndex = venue;
            RaceHandoff.TimeOfDayIndex = TimeOfDay.Noon;
            var cars = CarCatalog.All;
            int b = Mathf.Clamp(20, 0, cars.Count - RaceField.MaxCars - 1);
            RaceHandoff.CarSpecId = cars[b].id;
            if (TrackCatalog.At(venue).IsRoam) return;
            var ids = new List<string>(); var sk = new List<string>();
            for (int k = 1; k < RaceField.MaxCars; k++) { ids.Add(cars[b + k].id); sk.Add("0.95"); }
            RaceHandoff.OpponentSpecIds = string.Join(";", ids);
            RaceHandoff.OpponentSkills = string.Join(";", sk);
        }
    }

    public class RaceGridShotsRunner : MonoBehaviour
    {
        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            string dir = System.Environment.GetEnvironmentVariable("PSX_GRID_SHOTS");
            bool shots = !string.IsNullOrEmpty(dir) && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;
            if (shots) Directory.CreateDirectory(dir);
            for (int i = 0; i < RaceGridShots.queue.Count; i++)
            {
                int v = RaceGridShots.queue[i];
                var t = TrackCatalog.At(v);
                if (i > 0) { RaceGridShots.Prime(v); SceneManager.LoadScene(TrackCatalog.SceneIndex(v)); yield return null; }
                yield return null;
                float until = Time.realtimeSinceStartup + 4f;
                while (Time.realtimeSinceStartup < until) yield return null;
                if (t.IsRoam) Roam(t, dir, shots); else Race(t, dir, shots);
                File.WriteAllText(RaceGridShots.ReportPath, RaceGridShots.log.ToString());
            }
            if (CityMap.Get() != null)
            {
                RaceGridShots.log.AppendLine("--- the table of every city race (RaceSideCheck), same session");
                RaceGridShots.failures += RaceSideCheck.Table(RaceGridShots.log);
            }
            RaceGridShots.log.AppendLine(RaceGridShots.failures == 0 ? "ALL PASS" : RaceGridShots.failures + " FAIL(s)");
            File.WriteAllText(RaceGridShots.ReportPath, RaceGridShots.log.ToString());
            Debug.Log(RaceGridShots.log.ToString());
            EditorApplication.Exit(RaceGridShots.failures == 0 ? 0 : 1);
        }

        static void Race(TrackCatalog.TrackDef t, string dir, bool shots)
        {
            var log = RaceGridShots.log;
            var rm = RaceManager.Instance;
            var mode = Object.FindAnyObjectByType<CityMode>(FindObjectsInactive.Include);
            var map = CityMap.Get();
            var route = mode != null ? map.RouteById(mode.routeId) : null;
            if (rm == null || rm.path == null || route == null) { log.AppendLine("FAIL " + t.id + ": no race, path or route"); RaceGridShots.failures++; return; }
            int bad = 0; var each = new StringBuilder();
            var mid = Vector3.zero; int n = 0;
            foreach (var c in rm.allCars)
            {
                if (c == null || !c.gameObject.activeInHierarchy) continue;
                RaceSideCheck.Judge(map, route, false, c.transform.position, c.transform.rotation, out string where, out bool onRoad, out int side);
                float up = c.transform.position.y - RoadY(map, route, c.transform.position);
                bool ok = side >= 0 && onRoad && up > -0.3f && up < 1.2f;
                if (!ok) bad++;
                each.Append((n > 0 ? ", " : "") + where + (onRoad ? "" : " OFF THE PAVEMENT") + (up > -0.3f && up < 1.2f ? "" : " HEIGHT " + up.ToString("0.0")));
                mid += c.transform.position; n++;
            }
            if (bad > 0 || n != RaceField.MaxFor(rm.path, t)) RaceGridShots.failures++;
            log.AppendLine($"{(bad > 0 ? "FAIL" : "ok  ")} {t.id} on {mode.routeId}: {n} cars, {bad} on the wrong side or off the road; checkpoints {(rm.Checkpoints != null ? "yes" : "NO")}; finish wp {rm.path.finishIndex} of {rm.path.Count}, reversed {rm.path.reversed}; " + each);
            if (shots && rm.playerCar != null && n > 0) Pictures(t.id, dir, rm.playerCar.transform, mid / n);
        }

        static void Roam(TrackCatalog.TrackDef t, string dir, bool shots)
        {
            var log = RaceGridShots.log;
            var mode = CityMode.Instance;
            if (mode == null || mode.player == null) { log.AppendLine("FAIL " + t.id + ": no free roam"); RaceGridShots.failures++; return; }
            var map = CityMap.Get(); var p = mode.player.transform;
            map.NearestRoadPoint(new Vector2(p.position.x, p.position.z), 30f, false, out int ei, out _, out _);
            var one = new CityMap.Route { id = "spawn", edges = new[] { ei }, dirs = new sbyte[] { 1 } };
            RaceSideCheck.Judge(map, one, false, p.position, p.rotation, out string where, out bool onRoad, out int side);
            bool ok = side > 0 && onRoad;
            if (!ok) RaceGridShots.failures++;
            log.AppendLine($"{(ok ? "ok  " : "FAIL")} {t.id}: the player starts on {map.edges[ei].name} ({(map.edges[ei].oneway ? "one-way" : "two-way")}), {where}{(onRoad ? "" : " OFF THE PAVEMENT")}");
            if (shots) Pictures(t.id, dir, p, p.position);
        }

        static float RoadY(CityMap map, CityMap.Route route, Vector3 p)
        {
            float best = float.MaxValue, y = 0f;
            foreach (int ei in route.edges)
            {
                var e = map.edges[ei];
                for (int i = 0; i + 1 < e.pts.Length; i++)
                {
                    Vector2 a = e.pts[i], d = e.pts[i + 1] - a, q = new Vector2(p.x, p.z);
                    float u = d.sqrMagnitude > 1e-8f ? Mathf.Clamp01(Vector2.Dot(q - a, d) / d.sqrMagnitude) : 0f;
                    float dd = (q - (a + d * u)).sqrMagnitude;
                    if (dd < best) { best = dd; y = e.YAt(e.s[i] + d.magnitude * u); }
                }
            }
            return y;
        }

        internal static void Pictures(string id, string dir, Transform player, Vector3 mid)
        {
            var cam = Camera.main;
            if (cam == null) return;
            var chase = cam.GetComponent<ChaseCamera>();
            bool was = chase != null && chase.enabled;
            if (chase != null) chase.enabled = false;
            var pos = cam.transform.position; var rot = cam.transform.rotation; float fov = cam.fieldOfView;
            var f = player.forward; f.y = 0f; f.Normalize();
            var tag = (System.Environment.GetEnvironmentVariable("PSX_GRID_TAG") ?? "new") + "_" + id;
            try
            {
                Take(cam, player.position - f * 9f + Vector3.up * 3.4f, player.position + f * 22f + Vector3.up * 0.5f, 60f, Path.Combine(dir, tag + "_behind.png"));
                Take(cam, mid - f * 34f + Vector3.up * 30f, mid + f * 14f, 60f, Path.Combine(dir, tag + "_above.png"));
            }
            catch (System.Exception e) { RaceGridShots.log.AppendLine("  no picture: " + e.Message); }
            cam.transform.SetPositionAndRotation(pos, rot); cam.fieldOfView = fov;
            if (chase != null) chase.enabled = was;
        }

        static bool look;
        static void Take(Camera cam, Vector3 from, Vector3 to, float fov, string file)
        {
            cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(to - from, Vector3.up));
            cam.fieldOfView = fov;
            if (!look) { PCLook.On(RaceGridShots.log); look = true; }
            PCLook.Trees(cam, CityWorld.Active, from, 2);
            var tex = PCLook.Shot(cam, 1916, 1027);
            File.WriteAllBytes(file, tex.EncodeToPNG());
            Object.Destroy(tex);
            RaceGridShots.log.AppendLine("  shot " + file);
        }
    }
}
