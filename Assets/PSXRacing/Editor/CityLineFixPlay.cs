using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// LINEFIX-1221: the bake gates in ONE play session (silent: -psx-mute; tiles built live, PSX_CITY_CACHE=0), with
    /// PSX_CITY_LINEFIX off and on in turn (CityMeshes.LineFixOn flipped, the world dropped and streamed again):
    ///   PLACES (six the switch changes: two tile borders, two lane drops, two joints): the car set on the road (four
    ///     wheels on the road), the Road collider's height profile along both lane centres over 30 m (largest step between
    ///     5 cm samples), and the car driven through at 20 m/s (largest vertical acceleration, g).
    ///   COST: two tours at 25 m/s, first and second pass, frame ms; roads triangles in the scene.
    ///   TRAFFIC: 60 s parked at n7842 with the city's traffic running; errors and exceptions logged in the whole session.
    ///   NODES: what the paint reads at n12594 and n9017 (and their roads' other ends).
    ///   LINE GATE: CityAudit.RunLineGate on two boxes, OFF and ON (copies of city_linegate.txt: linefix_lg_*.txt).
    /// Report: &lt;project&gt;/PSXRacing_linefix_play.txt. -executeMethod PSXRacing.EditorTools.CityLineFixPlay.Run
    /// </summary>
    public static class CityLineFixPlay
    {
        internal static StringBuilder log = new StringBuilder();
        internal static int errors; internal static readonly List<string> errorText = new List<string>();
        public static void Run()
        {
            log.Clear(); errors = 0; errorText.Clear();
            Application.logMessageReceived += OnLog;
            CityPlayCheck.log = new StringBuilder(); CityPlayCheck.failures = 0;
            CityPlayCheck.roamIdx = TrackCatalog.IndexOf("Charlotte");
            var scenes = EditorBuildSettings.scenes;
            int si = CityPlayCheck.roamIdx >= 0 ? TrackCatalog.SceneIndex(CityPlayCheck.roamIdx) : -1;
            if (si < 0 || si >= scenes.Length || !File.Exists(scenes[si].path)) { log.AppendLine("FAIL Charlotte scene not built"); Finish(1); return; }
            EditorSceneManager.OpenScene(scenes[si].path);
            CityPlayCheck.PrimeRoam();
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }
        static void OnLog(string msg, string stack, LogType t)
        {
            if (t != LogType.Error && t != LogType.Exception && t != LogType.Assert) return;
            errors++; if (errorText.Count < 12) errorText.Add(t + ": " + (msg.Length > 200 ? msg.Substring(0, 200) : msg));
        }
        static void OnState(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            new GameObject("CityLineFixPlayRunner").AddComponent<CityLineFixPlayRunner>();
        }
        internal static void Finish(int code)
        {
            Application.logMessageReceived -= OnLog;
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_linefix_play.txt"), log.ToString());
            Debug.Log("[LINEFIX-PLAY]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }

    public class CityLineFixPlayRunner : MonoBehaviour
    {
        static readonly (string id, float x, float z)[] Places =
        {
            ("b9328_1 tile border", -17280.8f, -14592.6f), ("b20246_1 tile border", -17152.2f, -14407.0f),
            ("n6117 lane drop", -8929.3f, 1382.2f), ("n16106 lane drop", 1064.6f, 18230.2f),
            ("n12595 joint", -3107.3f, 17839.7f), ("n2521 joint", -2766.5f, 18218.9f),
        };
        static readonly (string id, float x, float z)[] Tours = { ("tour A from n7842", -2449.7f, 3250.1f), ("tour B from n18230", -4640.2f, 863.5f) };
        const int TourFrames = 900;
        float bornAt; bool done;
        static readonly CultureInfo inv = CultureInfo.InvariantCulture;
        static StringBuilder L => CityLineFixPlay.log;

        void Awake() { bornAt = Time.realtimeSinceStartup; DontDestroyOnLoad(gameObject); }
        void Update()
        {
            if (done || Time.realtimeSinceStartup - bornAt < 9000f) return;
            done = true; L.AppendLine("FAIL HUNG after 9000 s"); CityLineFixPlay.Finish(1);
        }

        IEnumerator Start()
        {
            yield return null; yield return new WaitForFixedUpdate(); yield return null;
            var mode = CityMode.Instance;
            if (mode == null || mode.player == null || mode.world == null || mode.world.Map == null) { L.AppendLine("FAIL no free-roam session"); done = true; CityLineFixPlay.Finish(1); yield break; }
            var map = mode.world.Map; var car = mode.player;
            L.AppendLine("LINEFIX PLAY CHECK " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + ", graph " + map.graphHash.ToString("x8") + ", tile cache " + (CityTileCache.On ? "ON (!)" : "off: tiles built live from the code") + ", muted " + (System.Environment.CommandLine.Contains("-psx-mute") ? "yes" : "NO"));
            // ---- nodes ----
            CityMeshes.LineFixOn = true; CityMeshes.OnePaveReset();
            foreach (int n0 in new[] { 12594, 9017 })
            {
                if (n0 >= map.nodeEdges.Length) continue;
                L.Append(CityMeshes.LfDescribeNode(map, n0));
                foreach (int ei in map.nodeEdges[n0]) { var e = map.edges[ei]; int o = e.a == n0 ? e.b : e.a; L.Append("   other end: ").Append(CityMeshes.LfDescribeNode(map, o)); }
            }
            int fails = 0;
            var rb = car.GetComponent<Rigidbody>();
            foreach (bool on in new[] { false, true })
            {
                CityMeshes.LineFixOn = on; CityMeshes.OnePaveReset();
                mode.world.DropAll();
                L.AppendLine(on ? "\n== NEW (PSX_CITY_LINEFIX on)" : "\n== OLD (PSX_CITY_LINEFIX off)");
                foreach (var pl in Places)
                {
                    if (!map.NearestRoadPoint(new Vector2(pl.x, pl.z), 60f, false, out int ei, out float s0, out _)) { L.AppendLine("  " + pl.id + ": no road within 60 m"); fails++; continue; }
                    var e = map.edges[ei];
                    float s = s0;
                    Vector2 p = e.PointAt(s), t = e.TangentAt(s), rgt = new Vector2(t.y, -t.x);
                    float lane = Mathf.Min(1.8f, e.HalfMax * 0.5f);
                    Vector2 pc = p + rgt * lane; float y = e.YAt(s);
                    car.TeleportTo(new Vector3(pc.x, y + 0.6f, pc.y), Quaternion.LookRotation(new Vector3(t.x, 0f, t.y)));
                    float tw0 = Time.realtimeSinceStartup; bool ready = false;
                    while (Time.realtimeSinceStartup - tw0 < 90f)
                    {
                        if (Physics.Raycast(new Vector3(pc.x, y + 30f, pc.y), Vector3.down, out _, 60f, 1 << CityWorld.RoadLayer, QueryTriggerInteraction.Ignore)) { ready = true; break; }
                        car.TeleportTo(new Vector3(pc.x, y + 0.6f, pc.y), Quaternion.LookRotation(new Vector3(t.x, 0f, t.y)));
                        yield return null;
                    }
                    if (!ready) { L.AppendLine("  FAIL " + pl.id + ": no road collider after 90 s"); fails++; continue; }
                    for (int k = 0; k < 30; k++) yield return null;   // the ring round it
                    car.TeleportTo(new Vector3(pc.x, y + 0.6f, pc.y), Quaternion.LookRotation(new Vector3(t.x, 0f, t.y)));
                    float t1 = Time.time; while (Time.time - t1 < 2f) yield return new WaitForFixedUpdate();
                    int onRoad = 0; for (int w = 0; w < 4; w++) { var wc = car.wheelContacts[w]; if (wc.onRoad && wc.grounded) onRoad++; }
                    // the collider's profile along both lane centres, 15 m either way, every 5 cm
                    float worst = 0f; Vector3 worstAt = Vector3.zero; int holes = 0;
                    foreach (float side in new[] { -1f, 1f })
                    {
                        float prev = float.NaN;
                        for (float d = -15f; d <= 15f; d += 0.05f)
                        {
                            float ss = Mathf.Clamp(s + d, 0f, e.length);
                            Vector2 q = e.PointAt(ss), tq = e.TangentAt(ss); q += new Vector2(tq.y, -tq.x) * lane * side;
                            if (!Physics.Raycast(new Vector3(q.x, e.YAt(ss) + 5f, q.y), Vector3.down, out var h, 10f, 1 << CityWorld.RoadLayer, QueryTriggerInteraction.Ignore)) { holes++; prev = float.NaN; continue; }
                            if (!float.IsNaN(prev) && Mathf.Abs(h.point.y - prev) > worst) { worst = Mathf.Abs(h.point.y - prev); worstAt = h.point; }
                            prev = h.point.y;
                        }
                    }
                    // driven through at 20 m/s from 15 m back
                    float sb0 = Mathf.Clamp(s - 15f, 0f, e.length); Vector2 pb = e.PointAt(sb0) + rgt * lane; Vector2 tb = e.TangentAt(sb0);
                    car.TeleportTo(new Vector3(pb.x, e.YAt(sb0) + 0.6f, pb.y), Quaternion.LookRotation(new Vector3(tb.x, 0f, tb.y)));
                    float t2 = Time.time; while (Time.time - t2 < 0.6f) yield return new WaitForFixedUpdate();
                    float kick = 0f;
                    if (rb != null)
                    {
                        rb.linearVelocity = new Vector3(tb.x, 0f, tb.y) * 20f;
                        float vy = rb.linearVelocity.y; float t3 = Time.time;
                        while (Time.time - t3 < 1.8f)
                        {
                            yield return new WaitForFixedUpdate();
                            float a = Mathf.Abs(rb.linearVelocity.y - vy) / Time.fixedDeltaTime / 9.81f; vy = rb.linearVelocity.y;
                            if (Time.time - t3 > 0.15f) kick = Mathf.Max(kick, a);
                        }
                    }
                    bool ok = onRoad == 4 && car.onRoad && worst <= 0.010f && holes == 0;
                    if (!ok) fails++;
                    L.AppendLine(string.Format(inv, "  {0} {1} e{2} s {3:0.0}: {4}/4 wheels on the road, car on road {5}; largest step along the lanes {6:0.0} mm at ({7:0.0},{8:0.0}), holes {9}; driven at 20 m/s: largest vertical accel {10:0.00} g",
                        ok ? "ok  " : "FAIL", pl.id, ei, s, onRoad, car.onRoad, worst * 1000f, worstAt.x, worstAt.z, holes, kick));
                }
                // ---- frame cost ----
                foreach (var tour in Tours)
                {
                    for (int pass = 0; pass < 2; pass++)
                    {
                        var ft = new List<float>(TourFrames);
                        if (!map.NearestRoadPoint(new Vector2(tour.x, tour.z), 60f, false, out int ei, out float s, out _)) { L.AppendLine("  " + tour.id + ": no road"); break; }
                        int dir = 1;
                        for (int f = 0; f < TourFrames; f++)
                        {
                            var e = map.edges[ei];
                            s += dir * 25f / 30f;
                            if (s > e.length || s < 0f)
                            {
                                int node = s > e.length ? e.b : e.a; Vector2 tin = e.TangentAt(Mathf.Clamp(s, 0f, e.length)) * dir;
                                int best = -1; float bd = -2f; int bdir = 1;
                                foreach (int ne in map.nodeEdges[node])
                                {
                                    if (ne == ei) continue; var e2 = map.edges[ne];
                                    int d2 = e2.a == node ? 1 : -1; if (e2.oneway && d2 < 0) continue;
                                    float dd = Vector2.Dot(tin, e2.TangentAt(d2 > 0 ? 0f : e2.length) * d2);
                                    if (dd > bd) { bd = dd; best = ne; bdir = d2; }
                                }
                                if (best < 0) { dir = -dir; s = Mathf.Clamp(s, 0f, e.length); }
                                else { ei = best; dir = bdir; s = dir > 0 ? 0f : map.edges[ei].length; }
                                e = map.edges[ei];
                            }
                            Vector2 p = e.PointAt(s), t = e.TangentAt(s) * dir;
                            car.TeleportTo(new Vector3(p.x, e.YAt(s) + 0.6f, p.y), Quaternion.LookRotation(new Vector3(t.x, 0f, t.y)));
                            yield return null;
                            ft.Add(Time.unscaledDeltaTime * 1000f);
                        }
                        ft.Sort(); float sum = 0f; foreach (var v in ft) sum += v;
                        long tris = 0; int roadsObjs = 0;
                        foreach (var mf in FindObjectsByType<MeshFilter>(FindObjectsInactive.Exclude))
                            if (mf.gameObject.layer == CityWorld.RoadLayer && mf.sharedMesh != null && mf.name == "Roads") { tris += mf.sharedMesh.triangles.Length / 3; roadsObjs++; }
                        L.AppendLine(string.Format(inv, "  {0}, {1}: frame ms avg {2:0.0} p50 {3:0.0} p95 {4:0.0} max {5:0.0}; roads meshes {6} ({7} triangles)",
                            tour.id, pass == 0 ? "first pass (stream + build)" : "second pass (resident)", sum / ft.Count, ft[ft.Count / 2], ft[(int)(ft.Count * 0.95f)], ft[ft.Count - 1], roadsObjs, tris));
                    }
                }
                // ---- traffic, 60 s ----
                {
                    int err0 = CityLineFixPlay.errors;
                    if (map.NearestRoadPoint(new Vector2(-2449.7f, 3250.1f), 60f, false, out int ei, out float s, out _))
                    {
                        var e = map.edges[ei]; s = Mathf.Clamp(s + 30f, 0f, e.length); Vector2 p = e.PointAt(s), t = e.TangentAt(s);
                        Vector2 side = new Vector2(t.y, -t.x) * (e.HalfMax + 3f);
                        car.TeleportTo(new Vector3(p.x + side.x, e.YAt(s) + 0.6f, p.y + side.y), Quaternion.LookRotation(new Vector3(t.x, 0f, t.y)));
                    }
                    float t0 = Time.realtimeSinceStartup; int frames = 0;
                    while (Time.realtimeSinceStartup - t0 < 60f) { frames++; yield return null; }
                    int cars = 0; foreach (var mb in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude)) if (mb.GetType().Name.Contains("Traffic")) cars++;
                    L.AppendLine(string.Format(inv, "  traffic 60 s at n7842: {0} frames, traffic components live {1}, errors in these 60 s {2}", frames, cars, CityLineFixPlay.errors - err0));
                }
            }
            // ---- the line gate, OFF and ON, two boxes ----
            string root = Path.GetDirectoryName(Application.dataPath);
            foreach (var bx in new[] { ("std", "-2700,3100,-2200,3600"), ("north", "-3400,17600,-2600,18300") })
                foreach (bool on in new[] { false, true })
                {
                    CityMeshes.LineFixOn = on; CityMeshes.OnePaveReset();
                    System.Environment.SetEnvironmentVariable("PSX_LG_BOX", bx.Item2);
                    System.Environment.SetEnvironmentVariable("PSX_LG_TAG", "LF_" + bx.Item1 + (on ? "_ON" : "_OFF"));
                    System.Environment.SetEnvironmentVariable("PSX_LG_PLANS", "0");
                    try { CityAudit.RunLineGate(); }
                    catch (System.Exception ex) { L.AppendLine("  line gate " + bx.Item1 + " FAILED " + ex.Message); fails++; }
                    string src = Path.Combine(root, "city_linegate.txt"), dst = Path.Combine(root, "linefix_lg_" + bx.Item1 + (on ? "_on" : "_off") + ".txt");
                    if (File.Exists(src)) { File.Copy(src, dst, true); L.AppendLine("  line gate " + bx.Item1 + (on ? " ON" : " OFF") + ": " + dst); }
                    yield return null;
                }
            int errGates = CityLineFixPlay.errors;
            // ---- the fault census on a quarter of the city, OLD then NEW (after the gates: it builds tiles of its own) ----
            if (System.Environment.GetEnvironmentVariable("PSX_LFP_CENSUS") != "0")
            {
                string cdir = Path.Combine(root, "lf_census");
                System.Environment.SetEnvironmentVariable("PSX_FC_DIR", cdir);
                System.Environment.SetEnvironmentVariable("PSX_FC_PART", System.Environment.GetEnvironmentVariable("PSX_LFP_PART") ?? "1/4");
                System.Environment.SetEnvironmentVariable("PSX_FC_DUMP", "8506.1,2038.6,3");
                System.Environment.SetEnvironmentVariable("PSX_FC_AB", null);
                try { CityRefSpots.LineFixCensusPair(); L.AppendLine("  census (quarter city) OLD and NEW: " + cdir); }
                catch (System.Exception ex) { L.AppendLine("  census FAILED " + ex.Message); }
                yield return null;
            }
            L.AppendLine(string.Format(inv, "\nerrors / exceptions logged up to the end of the gates: {0}; in the whole session: {1}", errGates, CityLineFixPlay.errors));
            foreach (var et in CityLineFixPlay.errorText) L.AppendLine("  " + et);
            L.AppendLine(fails == 0 ? "\nLINEFIX PLAY OK" : "\n" + fails + " FAILURE(S)");
            done = true;
            CityLineFixPlay.Finish(fails == 0 ? 0 : 1);
        }
    }
}
