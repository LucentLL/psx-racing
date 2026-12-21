using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// PATCH-1 (a copy of ROADS-2C's CityJOutlinePlay): THE SURVEY PATCHES AS THE CAR READS THEM, OFF then ON
    /// (PSX_CITY_SURVEYPATCH; the nodes: PSX_SPP_NODES, comma list) in ONE silent play session (-psx-mute; tiles built live: PSX_TILECACHE=0 in the job; the
    /// one-surface spans as the job's env says). At six junctions the rule builds:
    ///   THE CROSSING: the road collider read every 0.25 m on a line 25 m in along the widest arm's right lane, through
    ///     the node and 25 m out along its opposite arm: no gap (a ray that finds no road) and the largest step between
    ///     two readings (a bump at a row: over 1 cm counts); the car set down every 10 m on that line and left 1 s: its
    ///     four wheels on the road.
    ///   WHAT STANDS THERE: over the junction's own outline (NEW: the rule's) every 0.5 m, a ray from above: anything
    ///     that is not the road and stands more than 0.2 m over it (a pole, a signal, a sign, a lamp, a kerb) is counted
    ///     and named.
    /// Report: &lt;project&gt;/PSXRacing_joutline_play.txt. -executeMethod PSXRacing.EditorTools.CitySurveyPatchPlay.Run
    /// </summary>
    public static class CitySurveyPatchPlay
    {
        internal static StringBuilder log = new StringBuilder();
        public static void Run()
        {
            log.Clear();
            CityPlayCheck.log = new StringBuilder(); CityPlayCheck.failures = 0;
            CityPlayCheck.roamIdx = TrackCatalog.IndexOf("Charlotte");
            var scenes = EditorBuildSettings.scenes;
            int si = CityPlayCheck.roamIdx >= 0 ? TrackCatalog.SceneIndex(CityPlayCheck.roamIdx) : -1;
            if (si < 0 || si >= scenes.Length || !System.IO.File.Exists(scenes[si].path)) { log.AppendLine("FAIL Charlotte scene not built"); Finish(1); return; }
            EditorSceneManager.OpenScene(scenes[si].path);
            CityPlayCheck.PrimeRoam();
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }
        static void OnState(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            new GameObject("CitySurveyPatchPlayRunner").AddComponent<CitySurveyPatchPlayRunner>();
        }
        internal static void Finish(int code)
        {
            System.IO.File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.dataPath), "PSXRacing_surveypatch_play.txt"), log.ToString());
            Debug.Log("[SURVEYPATCH-PLAY]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }

    public class CitySurveyPatchPlayRunner : MonoBehaviour
    {
        static int[] Nodes => System.Array.ConvertAll((System.Environment.GetEnvironmentVariable("PSX_SPP_NODES") ?? "1403").Split(','), int.Parse);
        float bornAt; bool done;
        static readonly CultureInfo inv = CultureInfo.InvariantCulture;
        static StringBuilder L => CitySurveyPatchPlay.log;

        void Awake() { bornAt = Time.realtimeSinceStartup; DontDestroyOnLoad(gameObject); }
        void Update()
        {
            if (done || Time.realtimeSinceStartup - bornAt < 1500f) return;
            done = true; L.AppendLine("FAIL HUNG after 1500 s"); CitySurveyPatchPlay.Finish(1);
        }

        static bool RoadY(Vector2 p, float yHint, out float y)
        {
            y = 0f;
            if (!Physics.Raycast(new Vector3(p.x, yHint + 30f, p.y), Vector3.down, out var h, 60f, 1 << CityWorld.RoadLayer, QueryTriggerInteraction.Ignore)) return false;
            y = h.point.y; return true;
        }

        IEnumerator Start()
        {
            yield return null; yield return new WaitForFixedUpdate(); yield return null;
            var mode = CityMode.Instance;
            if (mode == null || mode.player == null || mode.world == null || mode.world.Map == null) { L.AppendLine("FAIL no free-roam session"); done = true; CitySurveyPatchPlay.Finish(1); yield break; }
            L.AppendLine("SURVEYPATCH PLAY CHECK " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + ", tile cache " + (CityTileCache.On ? "ON (!)" : "off: tiles built live") + ", muted " + (System.Environment.CommandLine.Contains("-psx-mute") ? "yes" : "NO") + ", PSX_CITY_ONEPAVE " + (CityMeshes.OnePaveOn ? "on" : "OFF"));
            int fails = 0;
            foreach (bool on in new[] { false, true })
            {
                CityMeshes.SurveyPatchOn = on; CityMeshes.OnePaveReset();
                mode.world.DropAll();
                L.AppendLine(on ? "\n== NEW (PSX_CITY_SURVEYPATCH on)" : "\n== OLD (off)");
                var map = mode.world.Map; var car = mode.player;
                foreach (int n in Nodes)
                {
                    var np = map.nodes[n];
                    // the widest arm and the arm most nearly opposite it
                    int ia = -1; float wide = -1f;
                    foreach (int ei in map.nodeEdges[n]) { var e = map.edges[ei]; if (e.a != e.b && e.width > wide) { wide = e.width; ia = ei; } }
                    if (ia < 0) { L.AppendLine($"  n{n}: no arm"); fails++; continue; }
                    var A = map.edges[ia]; var dA = A.a == n ? A.TangentAt(0f) : -A.TangentAt(A.length);
                    int ib = -1; float best = 1f;
                    foreach (int ei in map.nodeEdges[n]) { if (ei == ia) continue; var e = map.edges[ei]; var d = e.a == n ? e.TangentAt(0f) : -e.TangentAt(e.length); float c = Vector2.Dot(d, dA); if (c < best) { best = c; ib = ei; } }
                    var dIn = -dA; var rgt = new Vector2(dIn.y, -dIn.x);
                    float lane = Mathf.Min(1.8f, A.HalfMax * 0.5f);
                    Vector2 P0 = np + dA * 25f + rgt * lane;
                    Vector2 dB = ib >= 0 ? (map.edges[ib].a == n ? map.edges[ib].TangentAt(0f) : -map.edges[ib].TangentAt(map.edges[ib].length)) : dIn;
                    Vector2 P2 = np + dB * 25f + new Vector2(dB.y, -dB.x) * -lane;   // the same side of the road going on
                    float yHint = map.nodeY != null ? map.nodeY[n] : A.YAt(A.a == n ? 0f : A.length);
                    // stream the tiles in
                    float t0 = Time.realtimeSinceStartup; bool ready = false;
                    while (Time.realtimeSinceStartup - t0 < 90f)
                    {
                        car.TeleportTo(new Vector3(np.x, yHint + 0.6f, np.y), Quaternion.LookRotation(new Vector3(dIn.x, 0f, dIn.y)));
                        if (RoadY(np + dA * 20f, yHint, out _) && RoadY(np, yHint, out _)) { ready = true; break; }
                        yield return null;
                    }
                    if (!ready) { L.AppendLine($"  n{n}: FAIL no road collider after 90 s"); fails++; continue; }
                    // the line: P0 -> node -> P2, a reading every 0.25 m
                    var pts = new List<Vector2>();
                    for (int k = 0; k <= 100; k++) pts.Add(P0 + (np + rgt * lane - P0) * (k / 100f));
                    for (float d = 0.25f; d <= 25f; d += 0.25f) pts.Add((np + rgt * lane) + (P2 - (np + rgt * lane)) * (d / 25f));
                    int gaps = 0; float worst = 0f; Vector2 worstAt = Vector2.zero; float prev = float.NaN;
                    foreach (var q in pts)
                    {
                        if (!RoadY(q, yHint, out float y)) { gaps++; prev = float.NaN; continue; }
                        if (!float.IsNaN(prev) && Mathf.Abs(y - prev) > worst) { worst = Mathf.Abs(y - prev); worstAt = q; }
                        prev = y;
                    }
                    // the car set down every 10 m on the line
                    int sets = 0, good = 0;
                    for (int k = 0; k < pts.Count; k += 40)
                    {
                        var q = pts[k]; var dir = k + 1 < pts.Count ? (pts[k + 1] - q).normalized : dB;
                        if (!RoadY(q, yHint, out float y)) continue;
                        car.TeleportTo(new Vector3(q.x, y + 0.6f, q.y), Quaternion.LookRotation(new Vector3(dir.x, 0f, dir.y)));
                        float t1 = Time.time; while (Time.time - t1 < 1f) yield return new WaitForFixedUpdate();
                        int w4 = 0; for (int w = 0; w < 4; w++) { var wc = car.wheelContacts[w]; if (wc.onRoad && wc.grounded) w4++; }
                        sets++; if (w4 == 4 && car.onRoad) good++;
                    }
                    // what stands over the pavement: the rule outline (NEW) or a 12 m disc (OLD)
                    var b = on ? JunctionSurfaces.AtNode(n) : null;
                    List<Vector2> poly = null;
                    if (b != null && b.survey) { poly = new List<Vector2>(); foreach (var q in b.res.outline) poly.Add(q + b.origin); }
                    int cells = 0, stand = 0; var names = new Dictionary<string, int>();
                    for (float x = -18f; x <= 18f; x += 0.5f)
                        for (float z = -18f; z <= 18f; z += 0.5f)
                        {
                            var q = np + new Vector2(x, z);
                            if (poly != null ? !JunctionOutline.InPoly(poly, q) : q.sqrMagnitude > 0f && (q - np).magnitude > 6f) continue;
                            if (!RoadY(q, yHint, out float ry)) continue;
                            cells++;
                            if (Physics.Raycast(new Vector3(q.x, ry + 30f, q.y), Vector3.down, out var h, 60f, ~0, QueryTriggerInteraction.Ignore)
                                && h.collider.gameObject.layer != CityWorld.RoadLayer && h.point.y > ry + 0.2f)
                            {
                                stand++; string nm = h.collider.name; names.TryGetValue(nm, out int c); names[nm] = c + 1;
                            }
                        }
                    bool ok = gaps == 0 && worst <= 0.01f && good == sets && stand == 0;
                    if (!ok) fails++;
                    var sb = new StringBuilder(); foreach (var kv in names) sb.Append($" {kv.Key} x{kv.Value};");
                    L.AppendLine(string.Format(inv, "  {0} n{1} ({2}, {3}): line {4} readings, {5} without road; largest step {6:0.000} m at ({7:0.0},{8:0.0}); car set down {9}x, 4/4 wheels on the road {10}x | over the {11} ({12} cells): {13} standing{14}",
                        ok ? "ok  " : "FAIL", n, np.x.ToString("0.0", inv), np.y.ToString("0.0", inv), pts.Count, gaps, worst, worstAt.x, worstAt.y, sets, good,
                        poly != null ? "patch outline" : "6 m about the node", cells, stand, sb));
                }
            }
            L.AppendLine(fails == 0 ? "\nSURVEYPATCH PLAY OK" : "\n" + fails + " FAILURE(S)");
            done = true;
            CitySurveyPatchPlay.Finish(fails == 0 ? 0 : 1);
        }
    }
}
