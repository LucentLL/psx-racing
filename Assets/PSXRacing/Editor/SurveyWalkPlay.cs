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
    /// TRUTH-1220 round 3: the survey-walk drive (silent: -psx-mute; PSX_TILECACHE=0 so the tiles are built live).
    /// Charlotte free roam. For each place, OFF then ON (CityMeshes.SurveyWalksOn flipped, Curbs3Reset, the world dropped
    /// and streamed again): the player's car is carried at 50 km/h along the right-hand lane from 60 m before the place,
    /// through it and 60 m on, by its own physics (the body's horizontal velocity and heading are set each physics step;
    /// the height is the suspension's): wheels down and on the road per step, the hardest vertical kick (g), the body's
    /// highest climb rate, and any collider struck. Report: &lt;project&gt;/PSXRacing_surveywalk_play.txt.
    ///   -executeMethod PSXRacing.EditorTools.SurveyWalkPlay.Run  (PSX_SWP_PLACES "id x z|id x z|...")
    /// </summary>
    public static class SurveyWalkPlay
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
            new GameObject("SurveyWalkPlayRunner").AddComponent<SurveyWalkPlayRunner>();
        }
        internal static void Finish(int code)
        {
            System.IO.File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.dataPath), "PSXRacing_surveywalk_play.txt"), log.ToString());
            Debug.Log("[SWPLAY]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }

    public class SurveyWalkPlayHits : MonoBehaviour
    {
        public readonly List<string> hits = new List<string>();
        void OnCollisionEnter(Collision c)
        {
            if (c.collider == null || c.collider.gameObject.layer == CityWorld.RoadLayer) return;
            hits.Add(LayerMask.LayerToName(c.collider.gameObject.layer) + "/" + c.collider.name);
        }
    }

    public class SurveyWalkPlayRunner : MonoBehaviour
    {
        float bornAt; bool done;
        static readonly CultureInfo inv = CultureInfo.InvariantCulture;
        static StringBuilder L => SurveyWalkPlay.log;
        const float V = 50f / 3.6f;

        void Awake() { bornAt = Time.realtimeSinceStartup; DontDestroyOnLoad(gameObject); }
        void Update()
        {
            if (done || Time.realtimeSinceStartup - bornAt < 1500f) return;
            done = true; L.AppendLine("FAIL HUNG after 1500 s"); SurveyWalkPlay.Finish(1);
        }

        /// <summary>The lane path: from 60 m before the place on the road nearest it, on through the node by the straightest arm, 60 m on.</summary>
        internal static List<Vector3> PathThrough(CityMap map, Vector2 at)
        {
            var pts = new List<Vector3>();
            if (!map.NearestRoadPoint(at, 60f, false, out int ei, out float s, out _)) return pts;
            var e = map.edges[ei];
            int dir = e.oneway ? 1 : (s > e.length * 0.5f ? 1 : -1);
            // start 60 m back against the travel direction (clamped to this edge)
            s = Mathf.Clamp(s - dir * 60f, 0f, e.length);
            float run = 0f;
            while (run < 150f)
            {
                e = map.edges[ei];
                Vector2 p = e.PointAt(s), t = e.TangentAt(s) * dir, rgt = new Vector2(t.y, -t.x);
                p += rgt * (e.oneway ? 0f : Mathf.Min(1.8f, e.HalfMax * 0.5f));
                pts.Add(new Vector3(p.x, e.YAt(s), p.y));
                s += dir * 1f; run += 1f;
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
                    if (best < 0) break;
                    ei = best; dir = bdir; s = dir > 0 ? 0f : map.edges[ei].length;
                }
            }
            // (round 4) the lane offset jumps where the path changes edge (1.5 m sideways at n7502's node: the car was
            // yanked across): smooth the plan over 9 m, keep the heights
            var sm = new List<Vector3>(pts.Count);
            for (int k = 0; k < pts.Count; k++)
            {
                Vector3 acc = Vector3.zero; int n = 0;
                for (int j = Mathf.Max(0, k - 4); j <= Mathf.Min(pts.Count - 1, k + 4); j++) { acc += pts[j]; n++; }
                acc /= n; sm.Add(new Vector3(acc.x, pts[k].y, acc.z));
            }
            return sm;
        }

        IEnumerator Start()
        {
            yield return null; yield return new WaitForFixedUpdate(); yield return null;
            var mode = CityMode.Instance;
            if (mode == null || mode.player == null || mode.world == null || mode.world.Map == null) { L.AppendLine("FAIL no free-roam session"); done = true; SurveyWalkPlay.Finish(1); yield break; }
            L.AppendLine("SURVEY WALK DRIVE " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + ", tile cache " + (CityTileCache.On ? "ON (!)" : "off: tiles built live") + ", muted " + (System.Environment.CommandLine.Contains("-psx-mute") ? "yes" : "NO") + ", survey edges " + CityMeshes.SurveyWalkEdges);
            var places = new List<(string id, Vector2 p)>();
            foreach (var part in (System.Environment.GetEnvironmentVariable("PSX_SWP_PLACES") ?? "").Split('|'))
            {
                var q = part.Trim().Split(' '); if (q.Length < 3) continue;
                places.Add((q[0], new Vector2(float.Parse(q[1], inv), float.Parse(q[2], inv))));
            }
            var car = mode.player; var hitsC = car.gameObject.GetComponent<SurveyWalkPlayHits>() ?? car.gameObject.AddComponent<SurveyWalkPlayHits>();
            int fails = 0;
            foreach (bool on in new[] { false, true })
            {
                CityMeshes.SurveyWalksOn = on; CityMeshes.Curbs3Reset();
                mode.world.DropAll();
                L.AppendLine(on ? "\n== ON (PSX_CITY_SURVEYWALKS=1)" : "\n== OFF");
                foreach (var pl in places)
                {
                    var map = mode.world.Map;
                    var path = PathThrough(map, pl.p);
                    if (path.Count < 20) { L.AppendLine("  " + pl.id + ": no path"); fails++; continue; }
                    var fwd0 = path[1] - path[0]; fwd0.y = 0f;
                    // wait for the road under the start
                    float t0 = Time.realtimeSinceStartup; bool ready = false;
                    while (Time.realtimeSinceStartup - t0 < 90f)
                    {
                        car.TeleportTo(path[0] + Vector3.up * 0.6f, Quaternion.LookRotation(fwd0));
                        bool all = true;
                        foreach (int k in new[] { 0, path.Count / 2, path.Count - 1 })
                            if (!Physics.Raycast(path[k] + Vector3.up * 30f, Vector3.down, 60f, 1 << CityWorld.RoadLayer, QueryTriggerInteraction.Ignore)) all = false;
                        if (all) { ready = true; break; }
                        yield return null;
                    }
                    if (!ready) { L.AppendLine("  " + pl.id + ": FAIL no road collider along the path after 90 s"); fails++; continue; }
                    car.TeleportTo(path[0] + Vector3.up * 0.6f, Quaternion.LookRotation(fwd0));
                    float tw = Time.time; while (Time.time - tw < 1f) yield return new WaitForFixedUpdate();
                    hitsC.hits.Clear();
                    var rb = car.Body;
                    float along = 0f; int steps = 0, offRoad = 0, air = 0; float maxKick = 0f, maxClimb = 0f, prevVy = rb != null ? rb.linearVelocity.y : 0f; string worst = "";
                    while (along < path.Count - 2)
                    {
                        yield return new WaitForFixedUpdate();
                        float dt = Time.fixedDeltaTime; along += V * dt;
                        int i = Mathf.Clamp((int)along, 0, path.Count - 2); float f = along - i;
                        var target = Vector3.Lerp(path[i], path[i + 1], f);
                        var tang = path[i + 1] - path[i]; tang.y = 0f; if (tang.sqrMagnitude < 1e-6f) continue;
                        if (rb != null)
                        {
                            var pos = rb.position; var err = target - pos; err.y = 0f;
                            var v = tang.normalized * V + err * 2f;   // hold the lane: a soft pull to the lane's line
                            rb.linearVelocity = new Vector3(v.x, rb.linearVelocity.y, v.z);
                            rb.MoveRotation(Quaternion.Euler(rb.rotation.eulerAngles.x, Quaternion.LookRotation(tang).eulerAngles.y, rb.rotation.eulerAngles.z));
                            float vy = rb.linearVelocity.y; float kick = Mathf.Abs(vy - prevVy) / dt / 9.81f; prevVy = vy;
                            if (steps > 5 && kick > maxKick) { maxKick = kick; worst = string.Format(inv, "at {0:0} m", along); }
                            maxClimb = Mathf.Max(maxClimb, vy);
                        }
                        steps++;
                        int down = 0, road = 0;
                        for (int w = 0; w < 4; w++) { var wc = car.wheelContacts[w]; if (wc.grounded) down++; if (wc.grounded && wc.onRoad) road++; }
                        if (down < 4) air++;
                        if (road < 4) offRoad++;
                    }
                    bool ok = offRoad == 0 && air == 0 && hitsC.hits.Count == 0 && maxKick < 0.5f;
                    if (!ok) fails++;
                    L.AppendLine(string.Format(inv, "  {0} {1}: {2} physics steps over {3:0} m at 50 km/h; steps with a wheel off the road {4}, with a wheel in the air {5}; hardest vertical kick {6:0.00} g {7}; fastest climb {8:0.00} m/s; struck: {9}",
                        ok ? "ok  " : "FAIL", pl.id, steps, along, offRoad, air, maxKick, worst, maxClimb, hitsC.hits.Count == 0 ? "nothing" : string.Join(", ", hitsC.hits)));
                }
            }
            // (INTEG-1221) a city tour with traffic, the switches as built: the player carried at 50 km/h along the road
            // graph from Uptown for PSX_SWP_TOUR seconds; exceptions and errors logged meanwhile; the traffic sampled every
            // 5 s (cars live, cars standing within 30 m of a signal they approach, cars holding at a red)
            if (int.TryParse(System.Environment.GetEnvironmentVariable("PSX_SWP_TOUR"), out int tourS) && tourS > 0)
            {
                int errs = 0, excs = 0; var firstErr = new List<string>();
                Application.LogCallback cb = (msg, st, type) =>
                {
                    if (type == LogType.Exception) { excs++; if (firstErr.Count < 5) firstErr.Add("EXC " + msg); }
                    else if (type == LogType.Error || type == LogType.Assert) { errs++; if (firstErr.Count < 5) firstErr.Add("ERR " + msg); }
                };
                Application.logMessageReceived += cb;
                var map = mode.world.Map;
                // (LANES-2) PSX_SWP_TOUR_AT "x z|x z": the tours start there (one tourS each), and the traffic is checked
                // every second on steady road: a wheel off the pavement, and how far a car not changing lanes is from the
                // middle of the lane it is in (between two painted lines)
                var starts = new List<Vector2>();
                foreach (var part in (System.Environment.GetEnvironmentVariable("PSX_SWP_TOUR_AT") ?? "").Split('|'))
                { var q = part.Trim().Split(' '); if (q.Length >= 2) starts.Add(new Vector2(float.Parse(q[0], inv), float.Parse(q[1], inv))); }
                if (starts.Count == 0) starts.Add(map.uptown);
                int carSamples = 0, offPave = 0, offLane = 0; float worstLane = 0f; string worstAt = "";
                var linesTmp = new List<LineModel.LineAt>(); var mids = new List<float>(); var samples = new List<string>();
                foreach (var st0 in starts) {
                var tour = PathThrough(map, st0);
                // a longer path: chain PathThrough runs on from each end
                for (int g = 0; g < 8 && tour.Count > 2; g++) { var more = PathThrough(map, new Vector2(tour[tour.Count - 1].x, tour[tour.Count - 1].z)); if (more.Count < 100) break; tour.AddRange(more.GetRange(70, more.Count - 70)); }
                float t0 = Time.time, along = 0f, nextSample = 0f;
                var traffic = CityTraffic.Instance;
                var liveF = typeof(CityTraffic).GetField("live", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                while (Time.time - t0 < tourS && tour.Count > 2)
                {
                    yield return null;
                    along = Mathf.Min(along + V * Time.deltaTime, tour.Count - 2);
                    int i = (int)along; var p = Vector3.Lerp(tour[i], tour[i + 1], along - i); var tg = tour[i + 1] - tour[i]; tg.y = 0f;
                    if (tg.sqrMagnitude > 1e-6f) car.TeleportTo(p + Vector3.up * 0.6f, Quaternion.LookRotation(tg));
                    if (Time.time - t0 >= nextSample)
                    {
                        nextSample += 5f;
                        int live = 0, atSig = 0, redHold = 0;
                        if (traffic != null && liveF != null && liveF.GetValue(traffic) is System.Collections.IList lst)
                            foreach (var c in lst)
                            {
                                var ty = c.GetType();
                                if (!(bool)ty.GetField("active").GetValue(c)) continue;
                                live++;
                                float sp = (float)ty.GetField("speed").GetValue(c); byte ctl = (byte)ty.GetField("appCtl").GetValue(c); float ad = (float)ty.GetField("appDist").GetValue(c);
                                if (sp < 0.3f && ctl == 4 && ad < 30f) atSig++;
                                if ((int)ty.GetField("redStopKey").GetValue(c) >= 0) redHold++;
                            }
                        samples.Add(string.Format(inv, "t {0:0}s: traffic live {1}, standing within 30 m of a signal {2}, holding at a red {3}", Time.time - t0, live, atSig, redHold));
                    }
                    if (traffic != null && liveF != null && Time.frameCount % 30 == 0 && liveF.GetValue(traffic) is System.Collections.IList lst2)
                        foreach (var c in lst2)
                        {
                            var ty = c.GetType();
                            if (!(bool)ty.GetField("active").GetValue(c)) continue;
                            var cp = (Vector2)ty.GetField("pos").GetValue(c); float hw = (float)ty.GetField("halfW").GetValue(c); bool lc = (bool)ty.GetField("lc").GetValue(c);
                            if (!map.NearestRoadPoint(cp, 12f, false, out int ce, out float cs, out _)) continue;
                            var E = map.edges[ce];
                            if (cs < 25f || cs > E.length - 25f || E.a == E.b || E.bridge) continue;
                            var tn = E.TangentAt(cs); var lat = Vector2.Dot(cp - E.PointAt(cs), new Vector2(-tn.y, tn.x));
                            LineModel.Extents(E, cs, out float xm, out float xp);
                            carSamples++;
                            if (lat + hw > xp + 0.15f || -lat + hw > xm + 0.15f) { offPave++; }
                            if (lc) continue;
                            LineModel.LinesAt(E, cs, linesTmp); mids.Clear();
                            var ls = new List<float>(); foreach (var la in linesTmp) ls.Add(la.lat); ls.Sort();
                            for (int k = 0; k + 1 < ls.Count; k++) if (ls[k + 1] - ls[k] > 2.5f) mids.Add(0.5f * (ls[k] + ls[k + 1]));
                            if (mids.Count == 0) continue;
                            float bd2 = float.MaxValue; foreach (var m in mids) bd2 = Mathf.Min(bd2, Mathf.Abs(lat - m));
                            if (bd2 > 0.6f) offLane++;
                            if (bd2 > worstLane) { worstLane = bd2; worstAt = string.Format(inv, "e{0} s {1:0} ({2:0},{3:0})", ce, cs, cp.x, cp.y); }
                        }
                }
                }
                Application.logMessageReceived -= cb;
                L.AppendLine(string.Format(inv, "\n== TOUR {0} s x {4} starts with traffic ({1:0} m of road): exceptions {2}, errors {3}", tourS, 0, excs, errs, starts.Count));
                L.AppendLine(string.Format(inv, "  traffic on steady road: {0} car samples; a wheel off the pavement {1}; not changing lanes and over 0.6 m from a lane's middle {2}; worst {3:0.00} m at {4}", carSamples, offPave, offLane, worstLane, worstAt));
                foreach (var s2 in samples) L.AppendLine("  " + s2);
                foreach (var s2 in firstErr) L.AppendLine("  " + s2);
                if (excs > 0) fails++;
            }
            L.AppendLine(fails == 0 ? "\nSURVEY WALK DRIVE OK" : "\n" + fails + " FAILURE(S)");
            done = true;
            SurveyWalkPlay.Finish(fails == 0 ? 0 : 1);
        }
    }
}
