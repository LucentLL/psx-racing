using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using PSXRacing.City;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// DRIVES-1221: PSX_CITY_SURVEYLOTS shots and numbers (the switch is read at the map's parse: run once per state,
    /// a separate Unity process each).
    ///   -executeMethod PSXRacing.EditorTools.CityRefSpots.RunSurveyLotShots   PSX_SL_DIR, PSX_SL_PLACES (tsv: id kind x z r ex ez lx lz edge s)
    /// Per place: the plan from above (orthographic r*1.05, 1280x720, north up), the driver's eye from the street lane
    /// 25 m before the mouth (1.15 m), the same from 0.5 m (a low look at the paving's edge), and from inside the paving
    /// heading out. Report sl_report_&lt;on|off&gt;.txt: the plan's numbers, the driveways round each place (the game's own
    /// and the survey's), the map's footprints standing in surveyed paving.
    /// </summary>
    public static partial class CityRefSpots
    {
        public static void RunSurveyLotShots()
        {
            int code = 0; var inv = CultureInfo.InvariantCulture; var log = new StringBuilder();
            string dir = Environment.GetEnvironmentVariable("PSX_SL_DIR") ?? "sl";
            string st = CityMeshes.SurveyLotsOn ? "on" : "off";
            Directory.CreateDirectory(dir);
            var go = new GameObject("~citySL");
            try
            {
                var map = CityMap.Get(); PSXRacingBuilder.EnsureCityTextures();
                log.AppendLine("SURVEYLOTS " + st.ToUpperInvariant() + " " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + ": " + CityMeshes.SurveyLotStats.report + "; map lots " + map.lots.Length + " (survey from " + map.surveyLotsFrom + ")");
                var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll();
                Noon();
                var trims = CityMeshes.ComputeTrims(map);
                var drives = new List<CityHouses.Driveway>();
                foreach (var ln in File.ReadAllLines(Environment.GetEnvironmentVariable("PSX_SL_PLACES")))
                {
                    var q = ln.Split('\t'); if (q.Length < 11 || q[0] == "id") continue;
                    string id = q[0];
                    var c = new Vector2(float.Parse(q[2], inv), float.Parse(q[3], inv)); float r = float.Parse(q[4], inv);
                    var E = new Vector2(float.Parse(q[5], inv), float.Parse(q[6], inv)); var Lk = new Vector2(float.Parse(q[7], inv), float.Parse(q[8], inv));
                    int edge = int.Parse(q[9], inv); float s = float.Parse(q[10], inv);
                    var em = map.edges[edge]; float yM = em.YAt(Mathf.Clamp(s, 0f, em.length));
                    float yE = map.NearestRoadPoint(E, 25f, false, out int ee, out float es, out _) ? map.edges[ee].YAt(es) : yM;
                    var clk = System.Diagnostics.Stopwatch.StartNew();
                    world.EnsureRing(new Vector3(c.x, 0f, c.y), 1);
                    long buildMs = clk.ElapsedMilliseconds;
                    long verts = 0, tris = 0; int meshes = 0, subs = 0;
                    foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
                    {
                        var mm = mf.sharedMesh; if (mm == null) continue;
                        meshes++; subs += mm.subMeshCount; verts += mm.vertexCount;
                        for (int k = 0; k < mm.subMeshCount; k++) tris += (long)mm.GetIndexCount(k) / 3;
                    }
                    Physics.SyncTransforms();
                    float yL = Physics.Raycast(new Vector3(Lk.x, yM + 40f, Lk.y), Vector3.down, out var hit, 80f) ? hit.point.y : yM;
                    float yC = Physics.Raycast(new Vector3(c.x, yM + 60f, c.y), Vector3.down, out var hc, 120f) ? hc.point.y : yM;
                    Shoot(dir, id + "_" + st + "_top", new Vector3(c.x, yC + 150f, c.y), Quaternion.Euler(90f, 0f, 0f), r * 1.05f, 1280, 720);
                    var eye = new Vector3(E.x, yE + 1.15f, E.y); var look = new Vector3(Lk.x, yL + 0.3f, Lk.y);
                    Shoot(dir, id + "_" + st + "_eye", eye, Quaternion.LookRotation(look - eye), 0f, 1280, 720);
                    var low = new Vector3(E.x, yE + 0.5f, E.y);
                    Shoot(dir, id + "_" + st + "_low", low, Quaternion.LookRotation(look - low), 0f, 1280, 720);
                    var foot = em.PointAt(Mathf.Clamp(s, 0f, em.length));
                    var inside = new Vector3(Lk.x, yL + 1.15f, Lk.y) + (new Vector3(Lk.x - foot.x, 0f, Lk.y - foot.y)).normalized * 6f;
                    float yI = Physics.Raycast(inside + Vector3.up * 40f, Vector3.down, out var hi, 80f) ? hi.point.y : yL;
                    inside.y = yI + 1.15f;
                    Shoot(dir, id + "_" + st + "_out", inside, Quaternion.LookRotation(new Vector3(foot.x, yM + 0.6f, foot.y) - inside), 0f, 1280, 720);
                    // the driveways round the place: the game's own (owner >= 0) and the survey's mouths (owner < 0)
                    CityHouses.DrivewaysNearBound(map, c - Vector2.one * r, c + Vector2.one * r, drives);
                    int own = 0, sv = 0; foreach (var d in drives) if (d.owner >= 0) own++; else sv++;
                    log.AppendLine(string.Format(inv, "{0}\t{1}\t({2:0.0}, {3:0.0}) r {4:0}\tdriveways in the box: the game's own {5}, survey mouths {6}\tmouth edge e{7} s {8:0.0} '{9}' cls {10}\tring of 9 tiles: built in {11} ms, {12} meshes, {13} submeshes (draws), {14} vertices, {15} triangles",
                        id, q[1], c.x, c.y, r, own, sv, edge, s, em.name, em.cls, buildMs, meshes, subs, verts, tris));
                    world.DropAll();
                }
                log.AppendLine("lots (all tiles shot): " + CityMeshes.LotStatsLineForTools());
                if (CityMeshes.SurveyLotsOn && map.surveyLotsFrom >= 0)
                {
                    // every mouth: built, or why not (the junction's fan, too far, on a structure, a frontage served by an entrance)
                    int built = 0;
                    for (int i = 0; i < CityMeshes.SurveyMouthCount; i++) if (CityMeshes.SurveyDriveForTools(map, trims, i) != null) built++;
                    log.AppendLine(string.Format(inv, "mouths: {0} in the plan, built {1}; not built: at a junction's fan {2}, too far from the game's road edge {3}, on a structure {4}, frontage served by an existing entrance {5}",
                        CityMeshes.SurveyMouthCount, built, CityMeshes.SurveyLotStats.mouthsJunction, CityMeshes.SurveyLotStats.mouthsFar, CityMeshes.SurveyLotStats.mouthsElevated, CityMeshes.SurveyLotStats.mouthsFrontageServed));
                    // the map's footprints standing in surveyed paving (centre in the ring, not in a hole)
                    int inPave = 0, fpAll = 0;
                    var seen = new HashSet<int>();
                    for (int li = map.surveyLotsFrom; li < map.lots.Length; li++)
                    {
                        var L = map.lots[li]; var b = L.box;
                        for (int tx = Mathf.FloorToInt(b.x / 256f); tx <= Mathf.FloorToInt(b.z / 256f); tx++)
                            for (int tz = Mathf.FloorToInt(b.y / 256f); tz <= Mathf.FloorToInt(b.w / 256f); tz++)
                            {
                                var fl = map.FootprintsInTile(tx, tz); if (fl == null) continue;
                                foreach (int fi in fl)
                                {
                                    var f = map.footprints[fi]; if (f.pts == null || f.pts.Length < 3) continue;
                                    Vector2 m = Vector2.zero; foreach (var p in f.pts) m += p; m /= f.pts.Length;
                                    if (m.x < b.x || m.x > b.z || m.y < b.y || m.y > b.w || !InRingT(L.ring, m)) continue;
                                    bool hole = false; foreach (var h in L.holes) if (InRingT(h, m)) { hole = true; break; }
                                    if (hole) continue;
                                    if (seen.Add(fi)) inPave++;
                                }
                            }
                    }
                    foreach (var f in map.footprints) if (f != null) fpAll++;
                    log.AppendLine(string.Format(inv, "map footprints whose middle stands in surveyed paving (not in a hole): {0} of {1}", inPave, fpAll));
                }
                log.AppendLine("SL OK");
            }
            catch (Exception ex) { log.AppendLine("SL FAILED " + ex); Debug.LogException(ex); code = 1; }
            finally { UnityEngine.Object.DestroyImmediate(go); }
            File.WriteAllText(Path.Combine(dir, "sl_report_" + st + ".txt"), log.ToString());
            Debug.Log("[SL]\n" + log);
            // one Unity run for the machine (NOTICE 12-21 11:00): PSX_SL_THEN_PLAY=1 goes on to the silent drive
            if (code == 0 && Environment.GetEnvironmentVariable("PSX_SL_THEN_PLAY") == "1") { SurveyLotPlay.Run(); return; }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static bool InRingT(Vector2[] ring, Vector2 q)
        {
            bool c = false;
            for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++)
            {
                Vector2 a = ring[i], b = ring[j];
                if ((a.y > q.y) != (b.y > q.y) && q.x < (b.x - a.x) * (q.y - a.y) / (b.y - a.y) + a.x) c = !c;
            }
            return c;
        }
    }

    /// <summary>
    /// DRIVES-1221: the silent drive into and across surveyed lots (-psx-mute; PSX_TILECACHE=0, tiles built live;
    /// PSX_CITY_SURVEYLOTS=1). For each place (PSX_SLP_PLACES "id x z|..."): the survey mouth nearest the place; the car
    /// is carried by its own physics at 20 km/h from 30 m back in the street's lane on the mouth's side, through the
    /// mouth, the apron and 30 m on into the paving. Per run: steps with a wheel in the air, the hardest vertical kick,
    /// what it struck. Report &lt;project&gt;/PSXRacing_surveylot_play.txt.
    ///   -executeMethod PSXRacing.EditorTools.SurveyLotPlay.Run
    /// </summary>
    public static class SurveyLotPlay
    {
        internal static StringBuilder log = new StringBuilder();
        public static void Run()
        {
            log.Clear();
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
        static void OnState(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            new GameObject("SurveyLotPlayRunner").AddComponent<SurveyLotPlayRunner>();
        }
        internal static void Finish(int code)
        {
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_surveylot_play.txt"), log.ToString());
            Debug.Log("[SLPLAY]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }

    /// <summary>What the car struck that it does not drive on (the road layer and the ground mesh are driven on).</summary>
    public class SurveyLotPlayHits : MonoBehaviour
    {
        public readonly List<string> hits = new List<string>();
        void OnCollisionEnter(Collision c)
        {
            if (c.collider == null || c.collider.gameObject.layer == CityWorld.RoadLayer || c.collider.name == "Ground") return;
            hits.Add(LayerMask.LayerToName(c.collider.gameObject.layer) + "/" + c.collider.name);
        }
    }

    public class SurveyLotPlayRunner : MonoBehaviour
    {
        float bornAt; bool done;
        static readonly CultureInfo inv = CultureInfo.InvariantCulture;
        static StringBuilder L => SurveyLotPlay.log;
        const float V = 20f / 3.6f;

        void Awake() { bornAt = Time.realtimeSinceStartup; DontDestroyOnLoad(gameObject); }
        void Update()
        {
            if (done || Time.realtimeSinceStartup - bornAt < 1200f) return;
            done = true; L.AppendLine("FAIL HUNG after 1200 s"); SurveyLotPlay.Finish(1);
        }

        IEnumerator Start()
        {
            yield return null; yield return new WaitForFixedUpdate(); yield return null;
            var mode = CityMode.Instance;
            if (mode == null || mode.player == null || mode.world == null || mode.world.Map == null) { L.AppendLine("FAIL no free-roam session"); done = true; SurveyLotPlay.Finish(1); yield break; }
            var map = mode.world.Map;
            L.AppendLine("SURVEY LOT DRIVE " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + ", tile cache " + (CityTileCache.On ? "ON (!)" : "off: tiles built live") + ", muted " + (Environment.CommandLine.Contains("-psx-mute") ? "yes" : "NO") + ", " + CityMeshes.SurveyLotStats.report);
            var trims = CityMeshes.ComputeTrims(map);
            var car = mode.player; var hitsC = car.gameObject.GetComponent<SurveyLotPlayHits>() ?? car.gameObject.AddComponent<SurveyLotPlayHits>();
            int fails = 0;
            foreach (var part in (Environment.GetEnvironmentVariable("PSX_SLP_PLACES") ?? "").Split('|'))
            {
                var q = part.Trim().Split(' '); if (q.Length < 3) continue;
                string id = q[0]; var at = new Vector2(float.Parse(q[1], inv), float.Parse(q[2], inv));
                // the nearest built mouth
                CityHouses.Driveway best = null; float bd = 80f; int bestI = -1;
                for (int i = 0; i < CityMeshes.SurveyMouthCount; i++)
                {
                    var m = CityMeshes.SurveyMouthForTools(i);
                    var e0 = map.edges[m.edge]; var mp = e0.PointAt(Mathf.Clamp(m.s, 0f, e0.length));
                    if ((mp - at).sqrMagnitude > bd * bd) continue;
                    var d = CityMeshes.SurveyDriveForTools(map, trims, i);
                    if (d == null) continue;
                    float dd = Vector2.Distance(d.foot, at); if (dd < bd) { bd = dd; best = d; bestI = i; }
                }
                if (best == null) { L.AppendLine("  " + id + ": no built survey mouth within 80 m"); fails++; continue; }
                var e = map.edges[best.edge];
                // the lane on the mouth's side, travelling with the mouth on the right
                var travel = new Vector2(-best.nrm.y, best.nrm.x);   // its right is the mouth's normal
                if (Vector2.Dot(new Vector2(travel.y, -travel.x), best.nrm) < 0f) travel = -travel;
                var lane = best.foot - best.nrm * Mathf.Min(1.8f, e.HalfMax * 0.5f);
                var path = new List<Vector2>();
                for (float k = -30f; k <= 0f; k += 1f) path.Add(lane + travel * k);
                // a quarter turn into the mouth (radius 6 m), then on along the mouth's normal 30 m into the paving
                var c0 = lane + best.nrm * 6f;
                for (int k = 1; k <= 10; k++)
                {
                    float a = k / 10f * Mathf.PI * 0.5f;
                    path.Add(c0 - best.nrm * 6f * Mathf.Cos(a) + travel * 6f * Mathf.Sin(a));
                }
                var turnEnd = path[path.Count - 1];
                // on into the paving and stop: 12 m into a lot, 4 m past the mouth into a driveway (a house stands at its end)
                bool drvKind = map.lots[CityMeshes.SurveyMouthForTools(bestI).poly].survey == 2;
                float into = drvKind ? 4f : 12f;
                for (float k = 1f; k <= into; k += 1f) path.Add(turnEnd + best.nrm * k);
                // wait for the ground under the path
                var p0 = path[0]; var fwd0 = new Vector3(travel.x, 0f, travel.y);
                float t0 = Time.realtimeSinceStartup; bool ready = false; float y0 = e.YAt(best.s);
                while (Time.realtimeSinceStartup - t0 < 90f)
                {
                    car.TeleportTo(new Vector3(p0.x, y0 + 0.8f, p0.y), Quaternion.LookRotation(fwd0));
                    bool all = true;
                    foreach (int k in new[] { 0, path.Count / 2, path.Count - 1 })
                        if (!Physics.Raycast(new Vector3(path[k].x, y0 + 40f, path[k].y), Vector3.down, 80f, ~0, QueryTriggerInteraction.Ignore)) all = false;
                    if (all) { ready = true; break; }
                    yield return null;
                }
                if (!ready) { L.AppendLine("  " + id + ": FAIL no ground along the path after 90 s"); fails++; continue; }
                car.TeleportTo(new Vector3(p0.x, y0 + 0.8f, p0.y), Quaternion.LookRotation(fwd0));
                float tw = Time.time; while (Time.time - tw < 1f) yield return new WaitForFixedUpdate();
                hitsC.hits.Clear();
                var rb = car.Body;
                float along = 0f; int steps = 0, air = 0; float maxKick = 0f, prevVy = rb != null ? rb.linearVelocity.y : 0f; string worst = "";
                float minY = float.MaxValue, maxY = float.MinValue;
                while (along < path.Count - 2)
                {
                    yield return new WaitForFixedUpdate();
                    float dt = Time.fixedDeltaTime; along += V * dt;
                    int i = Mathf.Clamp((int)along, 0, path.Count - 2); float f = along - i;
                    var target = Vector2.Lerp(path[i], path[i + 1], f);
                    var tang = path[i + 1] - path[i]; if (tang.sqrMagnitude < 1e-6f) continue;
                    if (rb != null)
                    {
                        var pos = rb.position; var err = new Vector3(target.x - pos.x, 0f, target.y - pos.z);
                        var v = new Vector3(tang.x, 0f, tang.y).normalized * V + err * 2f;
                        rb.linearVelocity = new Vector3(v.x, rb.linearVelocity.y, v.z);
                        rb.MoveRotation(Quaternion.Euler(rb.rotation.eulerAngles.x, Quaternion.LookRotation(new Vector3(tang.x, 0f, tang.y)).eulerAngles.y, rb.rotation.eulerAngles.z));
                        float vy = rb.linearVelocity.y; float kick = Mathf.Abs(vy - prevVy) / dt / 9.81f; prevVy = vy;
                        if (steps > 5 && kick > maxKick) { maxKick = kick; worst = string.Format(inv, "at {0:0} m of {1}", along, path.Count); }
                        minY = Mathf.Min(minY, pos.y); maxY = Mathf.Max(maxY, pos.y);
                    }
                    steps++;
                    int down = 0;
                    for (int w = 0; w < 4; w++) if (car.wheelContacts[w].grounded) down++;
                    if (down < 4) air++;
                }
                // the surface under the path every 0.25 m (what the wheels meet): the largest step and what is either side of it
                float stepMax = 0f; string stepAt = "-"; float prevY = float.NaN; string prevN = "";
                for (int lane2 = -1; lane2 <= 1; lane2++)
                {
                prevY = float.NaN;
                for (int i2 = 0; i2 + 1 < path.Count; i2++)
                    for (int q2 = 0; q2 < 4; q2++)
                    {
                        var dir2 = (path[i2 + 1] - path[i2]).normalized;
                        // the centre line and both wheel tracks (0.8 m either side)
                        var pp = Vector2.Lerp(path[i2], path[i2 + 1], q2 / 4f) + new Vector2(dir2.y, -dir2.x) * (0.8f * lane2);
                        if (!Physics.Raycast(new Vector3(pp.x, y0 + 30f, pp.y), Vector3.down, out var rh, 60f, ~0, QueryTriggerInteraction.Ignore)) continue;
                        if (rh.collider != null && rh.collider.attachedRigidbody == rb) continue;
                        string nm = rh.collider != null ? LayerMask.LayerToName(rh.collider.gameObject.layer) + "/" + rh.collider.name : "?";
                        if (!float.IsNaN(prevY) && Mathf.Abs(rh.point.y - prevY) > stepMax)
                        { stepMax = Mathf.Abs(rh.point.y - prevY); stepAt = string.Format(inv, "{0:0.0} m, track {7} ({1:0.0}, {2:0.0}): {3} {4:0.00} -> {5} {6:0.00}", i2 + q2 / 4f, pp.x, pp.y, prevN, prevY, nm, rh.point.y, lane2 == 0 ? "centre" : lane2 < 0 ? "left wheels" : "right wheels"); }
                        prevY = rh.point.y; prevN = nm;
                    }
                }
                L.AppendLine(string.Format(inv, "      surface under the path: largest step between 0.25 m samples {0:0.000} m at {1}", stepMax, stepAt));
                bool ok = hitsC.hits.Count == 0 && maxKick < 0.5f;
                if (!ok) fails++;
                L.AppendLine(string.Format(inv, "  {0} {1} ({15}): mouth on e{2} '{3}' s {4:0.0}, {5:0.0} m wide, {6:0.0} m long; {7} steps at 20 km/h over {8:0} m; steps with a wheel in the air {9}; hardest vertical kick {10:0.00} g {11}; body height {12:0.00}..{13:0.00}; struck: {14}",
                    ok ? "ok  " : "FAIL", id, best.edge, e.name, best.s, 2f * Vector2.Distance(best.quad[0], best.quad[1]) * 0.5f, best.len, steps, along, air, maxKick, worst, minY, maxY,
                    hitsC.hits.Count == 0 ? "nothing" : string.Join(", ", hitsC.hits), drvKind ? "driveway" : "lot"));
            }
            L.AppendLine(fails == 0 ? "\nSURVEY LOT DRIVE OK" : "\n" + fails + " FAILURE(S)");
            done = true;
            SurveyLotPlay.Finish(fails == 0 ? 0 : 1);
        }
    }
}
