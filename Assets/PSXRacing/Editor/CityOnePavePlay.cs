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
    /// ROADS-1B: THE ROAD AS THE CAR READS IT, with PSX_CITY_ONEPAVE off and on in turn in ONE play session (silent:
    /// -psx-mute). Charlotte free roam; the tiles are built live from the code (PSX_TILECACHE=0 in the job), so the two
    /// sides differ by the switch alone (CityMeshes.OnePaveOn flipped, the world dropped and streamed again).
    ///   SURFACE: at six places of the fixed census sample the player's car is set on the road, left two seconds, and its
    ///     four wheels' own readings are written: on road (the wheel ray's collider layer: grip, tyre sound, smoke, marks,
    ///     stuck recovery and the replays read this), the surface kind and wetness (RoadSurface: the hour and the world
    ///     position), plus what a ray from above hits there (layer, the road mesh's material = which slot).
    ///   COST: two tours, the car carried along the road graph at 25 m/s, 1/30 s of road a frame, the same frames on both
    ///     sides: a first pass (tiles stream and build) and a second over the same road (tiles resident): frame ms
    ///     avg / p50 / p95 / max; the roads meshes' triangles in the scene.
    /// Report: &lt;project&gt;/PSXRacing_onepave_play.txt. -executeMethod PSXRacing.EditorTools.CityOnePavePlay.Run
    /// </summary>
    public static class CityOnePavePlay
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
            new GameObject("CityOnePavePlayRunner").AddComponent<CityOnePavePlayRunner>();
        }
        internal static void Finish(int code)
        {
            System.IO.File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.dataPath), "PSXRacing_onepave_play.txt"), log.ToString());
            Debug.Log("[ONEPAVE-PLAY]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }

    public class CityOnePavePlayRunner : MonoBehaviour
    {
        static readonly (string id, float x, float z)[] Places =
        {
            ("n17914 T", 1301.6f, 6489.3f), ("n7842 crossing", -2449.7f, 3250.1f), ("n1403 branch", 562.5f, 14486.8f),
            ("n7484 merge", 12239.8f, -5250.3f), ("n4096 ramp nose", 9733.5f, 14715.9f), ("b20426_4 tile border", -12032.4f, 788.5f),
        };
        static readonly (string id, float x, float z)[] Tours = { ("tour A from n7842", -2449.7f, 3250.1f), ("tour B from n18230", -4640.2f, 863.5f) };
        const int TourFrames = 1500;   // 50 s of road at 1/30 s a frame
        float bornAt; bool done;
        static readonly CultureInfo inv = CultureInfo.InvariantCulture;
        static StringBuilder L => CityOnePavePlay.log;

        void Awake() { bornAt = Time.realtimeSinceStartup; DontDestroyOnLoad(gameObject); }
        void Update()
        {
            if (done || Time.realtimeSinceStartup - bornAt < 1500f) return;
            done = true; L.AppendLine("FAIL HUNG after 1500 s"); CityOnePavePlay.Finish(1);
        }

        IEnumerator Start()
        {
            yield return null; yield return new WaitForFixedUpdate(); yield return null;
            var mode = CityMode.Instance;
            if (mode == null || mode.player == null || mode.world == null || mode.world.Map == null) { L.AppendLine("FAIL no free-roam session"); done = true; CityOnePavePlay.Finish(1); yield break; }
            L.AppendLine("ONEPAVE PLAY CHECK " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + ", graph " + mode.world.Map.graphHash.ToString("x8") + ", tile cache " + (CityTileCache.On ? "ON (!)" : "off: tiles built live from the code") + ", muted " + (System.Environment.CommandLine.Contains("-psx-mute") ? "yes" : "NO"));
            int fails = 0;
            foreach (bool on in new[] { false, true })
            {
                CityMeshes.OnePaveOn = on; CityMeshes.OnePaveReset();
                mode.world.DropAll();
                L.AppendLine(on ? "\n== NEW (PSX_CITY_ONEPAVE on)" : "\n== OLD (PSX_CITY_ONEPAVE off = PC133's roads)");
                // ---- the surface under the wheels ----
                foreach (var pl in Places)
                {
                    var map = mode.world.Map; var car = mode.player;
                    if (!map.NearestRoadPoint(new Vector2(pl.x, pl.z), 60f, false, out int ei, out float s, out _)) { L.AppendLine("  " + pl.id + ": no road within 60 m"); fails++; continue; }
                    var e = map.edges[ei];
                    // 4 m along the road from the node, on the right-hand lane's centre
                    s = Mathf.Clamp(s + (s < e.length * 0.5f ? 6f : -6f), 0f, e.length);
                    Vector2 p = e.PointAt(s), t = e.TangentAt(s), rgt = new Vector2(t.y, -t.x);
                    p += rgt * Mathf.Min(1.8f, e.HalfMax * 0.5f);
                    float y = e.YAt(s);
                    car.TeleportTo(new Vector3(p.x, y + 0.6f, p.y), Quaternion.LookRotation(new Vector3(t.x, 0f, t.y)));
                    float t0 = Time.realtimeSinceStartup; bool ready = false;
                    while (Time.realtimeSinceStartup - t0 < 60f)
                    {
                        if (Physics.Raycast(new Vector3(p.x, y + 30f, p.y), Vector3.down, out var h0, 60f, 1 << CityWorld.RoadLayer, QueryTriggerInteraction.Ignore)) { ready = true; break; }
                        car.TeleportTo(new Vector3(p.x, y + 0.6f, p.y), Quaternion.LookRotation(new Vector3(t.x, 0f, t.y)));
                        yield return null;
                    }
                    if (!ready) { L.AppendLine("  " + pl.id + ": FAIL no road collider under the spot after 60 s"); fails++; continue; }
                    car.TeleportTo(new Vector3(p.x, y + 0.6f, p.y), Quaternion.LookRotation(new Vector3(t.x, 0f, t.y)));
                    float t1 = Time.time; while (Time.time - t1 < 2f) yield return new WaitForFixedUpdate();
                    var sb = new StringBuilder();
                    int onRoad = 0;
                    for (int w = 0; w < 4; w++)
                    {
                        var wc = car.wheelContacts[w];
                        if (wc.onRoad && wc.grounded) onRoad++;
                        sb.Append(string.Format(inv, " w{0} {1}{2} {3} wet {4:0.00};", w, wc.grounded ? "down" : "AIR", wc.onRoad ? " road" : " OFF-ROAD", wc.surface, wc.wetT));
                    }
                    string what = "nothing";
                    if (Physics.Raycast(new Vector3(p.x, y + 30f, p.y), Vector3.down, out var hit, 60f, ~0, QueryTriggerInteraction.Ignore))
                    {
                        what = LayerMask.LayerToName(hit.collider.gameObject.layer) + " / " + hit.collider.name;
                        var mc = hit.collider as MeshCollider; var mr = hit.collider.GetComponent<MeshRenderer>();
                        if (mc != null && mc.sharedMesh != null && mr != null && hit.triangleIndex >= 0)
                        {
                            var m = mc.sharedMesh; int idx = hit.triangleIndex * 3;
                            for (int k = 0; k < m.subMeshCount; k++)
                            {
                                var sd = m.GetSubMesh(k);
                                if (idx >= sd.indexStart && idx < sd.indexStart + sd.indexCount) { what += " / " + (k < mr.sharedMaterials.Length && mr.sharedMaterials[k] != null ? mr.sharedMaterials[k].name : "submesh " + k); break; }
                            }
                        }
                    }
                    bool ok = onRoad == 4 && car.onRoad;
                    if (!ok) fails++;
                    L.AppendLine(string.Format(inv, "  {0} {1} e{2} s {3:0.0}: car on road {4}, {5}/4 wheels down on the road;{6} | from above: {7}", ok ? "ok  " : "FAIL", pl.id, ei, s, car.onRoad, onRoad, sb, what));
                }
                // ---- cost: two tours ----
                foreach (var tour in Tours)
                {
                    for (int pass = 0; pass < 2; pass++)
                    {
                        var ft = new List<float>(TourFrames);
                        var map = mode.world.Map; var car = mode.player;
                        if (!map.NearestRoadPoint(new Vector2(tour.x, tour.z), 60f, false, out int ei, out float s, out _)) { L.AppendLine("  " + tour.id + ": no road"); break; }
                        int dir = 1, prevNode = -1; float km = 0f;
                        for (int f = 0; f < TourFrames; f++)
                        {
                            var e = map.edges[ei];
                            s += dir * 25f / 30f; km += 25f / 30f;
                            if (s > e.length || s < 0f)
                            {
                                int node = s > e.length ? e.b : e.a; Vector2 tin = e.TangentAt(Mathf.Clamp(s, 0f, e.length)) * dir;
                                int best = -1; float bd = -2f; int bdir = 1;
                                foreach (int ne in map.nodeEdges[node])
                                {
                                    if (ne == ei) continue; var e2 = map.edges[ne];
                                    int d2 = e2.a == node ? 1 : -1; if (e2.oneway && d2 < 0) continue;
                                    var t2 = e2.TangentAt(d2 > 0 ? 0f : e2.length) * d2; float dd = Vector2.Dot(tin, t2);
                                    if (dd > bd) { bd = dd; best = ne; bdir = d2; }
                                }
                                if (best < 0) { dir = -dir; s = Mathf.Clamp(s, 0f, e.length); }
                                else { ei = best; dir = bdir; s = dir > 0 ? 0f : map.edges[ei].length; prevNode = node; }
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
                        L.AppendLine(string.Format(inv, "  {0}, {1}: {2} frames, {3:0.0} km: frame ms avg {4:0.0} p50 {5:0.0} p95 {6:0.0} p99 {7:0.0} max {8:0.0}; roads meshes in the scene {9} ({10} triangles)",
                            tour.id, pass == 0 ? "first pass (tiles stream + build)" : "second pass (tiles resident)", ft.Count, km / 1000f, sum / ft.Count, ft[ft.Count / 2], ft[(int)(ft.Count * 0.95f)], ft[(int)(ft.Count * 0.99f)], ft[ft.Count - 1], roadsObjs, tris));
                    }
                }
            }
            L.AppendLine(fails == 0 ? "\nONEPAVE PLAY OK" : "\n" + fails + " FAILURE(S)");
            done = true;
            CityOnePavePlay.Finish(fails == 0 ? 0 : 1);
        }
    }
}
