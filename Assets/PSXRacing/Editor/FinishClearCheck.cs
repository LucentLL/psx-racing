using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE ROAD PAST THE FLAG STAYS OPEN - on every race that ends at a line and not at a lap.
    ///
    /// Rivals that were home stood in the lane past the line (Gillespie Gap, 12-29: seven of seven, and in the race before it the
    /// field behind them stood for 64 s). This drives the end of such a race and counts who stands where: seven rivals are set down
    /// before the line, four of them together, three more on their way, with heavy traffic, and in the 130 s after it not one of them, and not
    /// one car of the traffic, may stand on the pavement past it.
    ///
    ///   PSX_RACE_VENUE=GillespieGap ... -executeMethod PSXRacing.EditorTools.FinishClearCheck.Run -> PSXRacing_finish_clear_check.txt
    ///   -executeMethod PSXRacing.EditorTools.FinishClearCheck.List: the races it applies to, with a scene in this project
    ///   PSX_AI_FINISH_PARK=0: the old way, for the comparison; PSX_FINISH_SHOT=<file.png>: the finish from above at the end (needs a renderer)
    ///   -executeMethod PSXRacing.EditorTools.FinishClearCheck.BackUp: rivals behind a blocked road (AIDriver.BackWaitOn), same result file
    /// </summary>
    public static class FinishClearCheck
    {
        /// <summary>Races from a line to a line with rivals in them (a drag strip's cars roll out by themselves).</summary>
        static IEnumerable<string> Venues()
        {
            var scenes = EditorBuildSettings.scenes;
            for (int i = 0; i < TrackCatalog.Count; i++)
            {
                var d = TrackCatalog.At(i); if (d == null || d.drag || d.dragEvent || d.IsRoam || d.FinishIndex <= 0) continue;
                int s = TrackCatalog.SceneIndex(i); string p = s >= 0 && s < scenes.Length ? scenes[s].path : "";
                yield return d.id + (File.Exists(p) ? "" : "   (no scene here)");
            }
        }
        public static void List() { foreach (string v in Venues()) Debug.Log("[FinishClear] VENUE " + v); if (Application.isBatchMode) EditorApplication.Exit(0); }

        public static void BackUp() { SessionState.SetBool("FinishClear.BackUp", true); Go(); }
        public static void Run() { SessionState.SetBool("FinishClear.BackUp", false); Go(); }
        static void Go()
        {
            // a scene that is in the project but not in the build list is put there for this run
            string id = System.Environment.GetEnvironmentVariable("PSX_RACE_VENUE"); var l = EditorBuildSettings.scenes.ToList();
            for (int i = 0; i < TrackCatalog.Count; i++)
            {
                if (TrackCatalog.At(i).id != id) continue; string p = "Assets/PSXRacing/Scenes/" + TrackCatalog.SceneIdOf(i) + ".unity";
                if (File.Exists(p) && !l.Any(x => x.path == p)) { l.Add(new EditorBuildSettingsScene(p, true)); EditorBuildSettings.scenes = l.ToArray(); }
            }
            EditorApplication.playModeStateChanged += On;
            RacePlayCheck.Run();
        }
        static void On(PlayModeStateChange st)
        {
            if (st != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= On;
            new GameObject("FinishClearWatch").AddComponent<FinishClearWatch>();
        }
    }

    public class FinishClearWatch : MonoBehaviour
    {
        const float LastsS = 130f, StandS = 10f;
        static readonly CultureInfo IC = CultureInfo.InvariantCulture;
        readonly StringBuilder o = new StringBuilder();
        RaceManager rm; TrackPath path;
        class Rec { public float since = -1f, longest, at, lat; public bool traffic; public string name; }
        readonly Dictionary<Object, Rec> recs = new Dictionary<Object, Rec>();
        void L(string s) { o.AppendLine(s); Debug.Log("[FinishClear] " + s); File.WriteAllText(Path.GetDirectoryName(Application.dataPath) + "/PSXRacing_finish_clear_check.txt", o.ToString()); }
        static string F(float v, string f = "0.0") => v.ToString(f, IC);

        void At(float s, float lat, out Vector3 p, out Vector3 tan)
        {
            float u = Mathf.Clamp(s / path.spacing, 0f, path.Count - 1.001f); int i = Mathf.FloorToInt(u); p = Vector3.Lerp(path.GetPoint(i), path.GetPoint(i + 1), u - i);
            tan = Vector3.Slerp(path.GetTangent(i), path.GetTangent(i + 1), u - i).normalized; p += Vector3.Cross(Vector3.up, tan).normalized * lat;
        }
        /// <summary>Where a car stands: metres along, metres right of the path, and how far its body reaches over the pavement's edge onto the road.</summary>
        void Place(Vector3 at, float halfW, out float s, out float lat, out float onRoad)
        {
            int i = path.NearestIndex(at, -1, path.Count); Vector3 t = path.GetTangent(i), d = at - path.GetPoint(i); lat = Vector3.Dot(d, Vector3.Cross(Vector3.up, t).normalized); s = i * path.spacing + Vector3.Dot(d, t);
            float half = path.Routed ? (lat >= 0f ? path.halfR[path.Wrap(i)] : path.halfL[path.Wrap(i)]) : path.HalfAt(i, lat); onRoad = half - (Mathf.Abs(lat) - halfW);
        }

        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject); for (int k = 0; k < 5; k++) yield return new WaitForFixedUpdate();
            rm = RaceManager.Instance; path = rm != null ? rm.path : null; string venue = TrackCatalog.At(RaceHandoff.TrackIndex).id;
            if (path == null || !path.HasEnds || path.finishIndex <= 0) { L("RESULT " + venue + ": not a race from a line to a line"); EditorApplication.Exit(2); yield break; }
            while (rm.State == RaceManager.RaceState.Countdown) yield return null;
            yield return new WaitForSeconds(1f);
            if (SessionState.GetBool("FinishClear.BackUp", false)) { yield return BackUps(venue); yield break; }
            float sp = path.spacing, fin = path.finishIndex * sp, end = (path.Count - 1) * sp;
            L($"{venue}: finish {F(fin, "0")} m, road ends {F(end, "0")} m, road {F(path.roadWidth)} m wide, parks {AIDriver.FinishParkOn}");
            // The player's car is led along beside and above the road: the traffic's window goes with it, and it stands in nobody's way
            var pc = rm.playerCar; var pai = pc.GetComponent<AIDriver>(); if (pai != null) pai.enabled = false; pc.enabled = false; var rb = pc.GetComponent<Rigidbody>(); rb.isKinematic = true;
            float lead = 60f, from = Mathf.Max(60f, fin - 1400f);
            void Lead() { At(lead, -25f, out var q, out _); rb.position = q + Vector3.up * 45f; pc.transform.position = rb.position; }
            while (lead < from) { lead = Mathf.Min(lead + 12f, from); Lead(); yield return new WaitForFixedUpdate(); }

            var riv = rm.allCars.Where(c => c != null && c != pc).ToList(); int n = 0;
            foreach (var c in riv)
            {
                float s = Mathf.Max(30f + 12f * n, n < 4 ? fin - 150f - 26f * n : fin - 700f - 190f * (n - 4)); At(s, path.roadWidth * 0.25f + path.LaneShift(s, 1), out var p, out var t);
                if (Physics.Raycast(p + Vector3.up * 3f, Vector3.down, out var h, 12f, pc.SuspensionMask, QueryTriggerInteraction.Ignore)) p = h.point;
                c.TeleportTo(p + Vector3.up * 0.45f, Quaternion.LookRotation(t, Vector3.up)); var pg = rm.GetProgress(c); if (pg != null) pg.nearestIdx = path.NearestIndex(p, -1, path.Count); c.GetComponent<AIDriver>()?.ReseedPath();
                yield return new WaitForFixedUpdate(); c.Body.linearVelocity = t * 14f; n++;
            }

            var homeAt = new Dictionary<Object, float>(); var late = new HashSet<Object>(); var touch = new Dictionary<Object, float>(); var slow = new Dictionary<Object, float>();
            bool shot = !string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("PSX_FINISH_SHOT"));
            float t0 = Time.time, next = 0f, tell = 0f; int came = 0, through = 0, mostAhead = 0; var seen = new HashSet<Object>(); var gone = new HashSet<Object>();
            while (Time.time - t0 < LastsS || came < 2 && Time.time - t0 < 260f && TrafficSystem.Instance != null && TrafficSystem.Instance.PoolCount > 0)   // a quiet road: until the traffic has shown itself
            {
                yield return new WaitForFixedUpdate();
                if (lead < fin - 300f) { lead += 8f * Time.fixedDeltaTime; Lead(); }
                foreach (var c in riv) { var ai = c.GetComponent<AIDriver>(); if (ai != null && !ai.ShuttingDown && path.NearestIndex(c.transform.position, -1, path.Count) >= path.finishIndex) { ai.ShutDown(); homeAt[c] = Time.time; L($"  home {c.name} at {F(Time.time - t0, "0")} s"); } }
                foreach (var kv in homeAt)
                {
                    var c = (CarController)kv.Key; if (Gone(c)) continue; var cr = c.GetComponent<CollisionResponder>(); if (cr != null && cr.InSolidContact) { touch.TryGetValue(c, out float q); touch[c] = q + Time.fixedDeltaTime; }
                    Place(c.transform.position, 0.9f, out float cs, out float cl, out float co); float v = c.Body.linearVelocity.magnitude;
                    if (co > 0.05f && cs < fin + 40f && v < 5f) { slow.TryGetValue(c, out float q); slow[c] = q + Time.fixedDeltaTime; }   // a car crossing at speed would meet it there
                    if (Time.time - kv.Value > 20f && co > 0.05f && v < 0.7f && late.Add(c)) L($"  STANDS 20 s AFTER ITS FINISH {c.name} at {F(cs, "0")} m, {F(co)} m of it over the road");
                }
                if (Time.time < next) continue; next = Time.time + 0.5f;
                if (shot) foreach (var cam in Camera.allCameras) cam.enabled = false;   // only the one picture at the end is wanted
                foreach (var c in riv) if (!Gone(c)) Look(c, c.name, c.Body, false, 0.9f, fin);
                var ts = TrafficSystem.Instance; if (ts == null) continue;
                int ahead = 0, against = 0; float nearest = -9999f; for (int i = 0; i < ts.Obstacles.Count && i < ts.ObstacleS.Count; i++) { if (ts.Obstacles[i] == null) continue; if (ts.ObstacleDir[i] < 0) { against++; continue; } ahead++; if (ts.ObstacleS[i] <= fin) nearest = Mathf.Max(nearest, ts.ObstacleS[i]); }
                mostAhead = Mathf.Max(mostAhead, ahead); if (Time.time >= tell) { tell = Time.time + 20f; L($"  {F(Time.time - t0, "0")} s: traffic on the road {ahead} with the race, {against} against it, the nearest one before the line {F(fin - nearest, "0")} m away; pool {ts.PoolCount}; with the race: {string.Join(", ", Enumerable.Range(0, Mathf.Min(ts.Obstacles.Count, ts.ObstacleS.Count)).Where(i => ts.Obstacles[i] != null && ts.ObstacleDir[i] > 0).Select(i => $"{ts.Obstacles[i].name} {F(ts.ObstacleS[i], "0")} m {F(ts.Obstacles[i].linearVelocity.magnitude * 2.237f, "0")} mph"))}"); }
                for (int i = 0; i < ts.Obstacles.Count; i++)
                {
                    var b = ts.Obstacles[i]; if (b == null) continue; Look(b, b.name, b, true, i < ts.ObstacleHalfW.Count ? ts.ObstacleHalfW[i] : 0.95f, fin);
                    if (i >= ts.ObstacleS.Count || ts.ObstacleDir[i] < 0) continue; float os = ts.ObstacleS[i];
                    if (os < fin - 200f) { seen.Remove(b); gone.Remove(b); } else if (os > fin - 60f && seen.Add(b)) came++; if (os > end - 25f && seen.Contains(b) && gone.Add(b)) through++;
                }
            }
            int cars = 0, traffic = 0, home = 0, none = 0, left = riv.Count(Gone);
            foreach (var kv in recs) if (kv.Value.longest > StandS) { if (kv.Value.traffic) traffic++; else cars++; L($"  STANDS ON THE ROAD {kv.Value.name}: {F(kv.Value.longest, "0")} s at {F(kv.Value.at, "0")} m, {F(kv.Value.lat, "+0.0;-0.0")} m across"); }
            foreach (var c in riv)
            {
                var ai = c.GetComponent<AIDriver>(); Place(c.transform.position, 0.9f, out float s, out float lat, out float on); if (ai != null && ai.ShuttingDown) home++; if (ai != null && ai.FinishNoPlace) none++; if (Gone(c)) { L($"  {c.name}: found no place, drove off by the end of the road"); continue; }
                L($"  {c.name}: {F(s, "0")} m, {F(lat, "+0.0;-0.0")} m across, {(on > 0.05f ? F(on) + " m of it over the road" : "off the road by " + F(-on) + " m")}, {F(c.Body.linearVelocity.magnitude * 3.6f, "0")} km/h{(ai != null && ai.FinishNoPlace ? ", found no place" : "")}");
            }
            int bad = 0, across = 0;
            foreach (var c in riv)
            {
                if (Gone(c)) continue; int low = 0; float deep = 0f; var b0 = c.transform.position; for (int i = 0; i < 4; i++)
                {
                    Vector3 w = b0 + c.transform.forward * (i < 2 ? 1.3f : -1.3f) + c.transform.right * (i % 2 == 0 ? 0.75f : -0.75f) + Vector3.up;
                    if (!Physics.Raycast(w, Vector3.down, out var g, 12f, pc.SuspensionMask, QueryTriggerInteraction.Ignore)) { low++; deep = 12f; } else if (g.distance > 1.9f) { low++; deep = Mathf.Max(deep, g.distance - 1f); }
                }
                touch.TryGetValue(c, out float tc); slow.TryGetValue(c, out float sl); float tilt = Vector3.Angle(c.transform.up, Vector3.up); bool wrong = low > 0 || tilt > 25f || tc > 0.25f; if (wrong) bad++;
                L($"  {c.name}: wheels with no ground under them {low}{(low > 0 ? " (" + F(deep) + " m)" : "")}, leans {F(tilt, "0")} deg, against something solid {F(tc)} s, under 11 mph on the road within 40 m of the line {F(sl)} s");
            }
            // every line a car can take over the line and on to the road's end, with a body 2 m wide: nobody on it
            var own = new HashSet<Rigidbody>(riv.Select(c => c.Body));
            for (float s = fin - 40f; s < end - 8f; s += 2f) for (float v = -path.roadWidth * 0.5f + 1.1f; v <= path.roadWidth * 0.5f - 1.1f; v += 0.5f)
                { At(s, v, out var p, out var t); foreach (var h in Physics.OverlapBox(p + Vector3.up, new Vector3(1f, 0.8f, 1f), Quaternion.LookRotation(t), ~0, QueryTriggerInteraction.Ignore)) if (h.attachedRigidbody != null && own.Contains(h.attachedRigidbody)) across++; }
            Shot(fin, end);
            bool carries = mostAhead > 0, tested = home >= riv.Count - 1 && (came >= 2 || !carries);
            L($"RESULT {venue}: {(cars + traffic + late.Count + bad + across == 0 && tested ? "ok" : "FAIL")} | rivals standing on the road {cars}, traffic {traffic}, 20 s after their finish {late.Count} | over a drop, leaning or against something {bad} | places on the road from 40 m before the line to its end with a rival in them {across} | home {home} of {riv.Count}, no place for {none} (drove off by the road's end {left}) | {(carries ? $"traffic that came to the finish {came}, drove on to the end of the road {through}" : "this road carries no traffic")}{(tested ? "" : " <- THE TEST ITSELF DID NOT WORK")}");
            EditorApplication.Exit(cars + traffic + late.Count + bad + across == 0 && tested ? 0 : 1);
        }

        /// <summary>The finish from above, road up the picture: from 30 m before the line to the road's end.</summary>
        void Shot(float fin, float end)
        {
            string f = System.Environment.GetEnvironmentVariable("PSX_FINISH_SHOT"); if (string.IsNullOrEmpty(f) || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            float a = fin - 30f, z = Mathf.Min(end, fin + 130f); At((a + z) * 0.5f, 0f, out var mid, out _); At(a, 0f, out var p0, out _); At(z, 0f, out var p1, out _); Vector3 up = Vector3.ProjectOnPlane(p1 - p0, Vector3.up);
            var go = new GameObject("FinishShot"); var cam = go.AddComponent<Camera>(); cam.orthographic = true; cam.orthographicSize = up.magnitude * 0.5f + 8f; cam.nearClipPlane = 1f; cam.farClipPlane = 260f; cam.transform.SetPositionAndRotation(mid + Vector3.up * 120f, Quaternion.LookRotation(Vector3.down, up.normalized));
            var rt = new RenderTexture(900, 1600, 24); cam.targetTexture = rt; for (int i = 0; i < 3; i++) cam.Render(); RenderTexture.active = rt; var tx = new Texture2D(900, 1600, TextureFormat.RGB24, false); tx.ReadPixels(new Rect(0, 0, 900, 1600), 0, 0); tx.Apply(); RenderTexture.active = null;
            File.WriteAllBytes(f, tx.EncodeToPNG()); cam.targetTexture = null; Destroy(go); L("  picture " + f);
        }

        /// <summary>Two places on the road blocked for 14 s by two standing rivals side by side, others come up behind: how long each stands before it backs up, how fast and
        /// how far it backs, and whether its tail goes over the centre line. Then the left lane is freed.</summary>
        IEnumerator BackUps(string venue)
        {
            var pc = rm.playerCar; var pai = pc.GetComponent<AIDriver>(); if (pai != null) pai.enabled = false; pc.enabled = false; var rb = pc.GetComponent<Rigidbody>(); rb.isKinematic = true;
            var riv = rm.allCars.Where(c => c != null && c != pc).ToList(); float total = path.Count * path.spacing; int ups = 0, bad = 0, put = 0, by = 0, looked = 0;
            string ev = System.Environment.GetEnvironmentVariable("PSX_BACK_AT"); var spots = string.IsNullOrEmpty(ev) ? new[] { total * 0.25f, total * 0.5f, total * 0.7f } : ev.Split(',').Select(x => float.Parse(x, IC)).ToArray();
            IEnumerator Set(CarController c, float s, float lat, float mps)
            {
                At(s, lat, out var p, out var t); if (Physics.Raycast(p + Vector3.up * 3f, Vector3.down, out var h, 12f, pc.SuspensionMask, QueryTriggerInteraction.Ignore)) p = h.point;
                c.TeleportTo(p + Vector3.up * 0.45f, Quaternion.LookRotation(t, Vector3.up)); var pg = rm.GetProgress(c); if (pg != null) pg.nearestIdx = path.NearestIndex(p, -1, path.Count); c.GetComponent<AIDriver>()?.ReseedPath();
                yield return new WaitForFixedUpdate(); c.Body.linearVelocity = t * mps;
            }
            L($"{venue}: rivals behind a blocked road, waits first {AIDriver.BackWaitOn}"); float lead = 60f, lane = path.roadWidth * 0.25f;
            foreach (float at in spots)
            {
                void Lead() { At(lead, -25f, out var q, out _); rb.position = q + Vector3.up * 45f; pc.transform.position = rb.position; }
                while (Mathf.Abs(lead - at) > 1f) { lead = Mathf.MoveTowards(lead, at, 12f); Lead(); yield return new WaitForFixedUpdate(); }
                for (int i = 0; i < riv.Count; i++) riv[i].GetComponent<AIDriver>().enabled = i > 1 && i < 5;
                yield return Set(riv[0], at, lane, 0f); yield return Set(riv[1], at, -lane, 0f); for (int i = 2; i < 5; i++) yield return Set(riv[i], at - 45f * (i - 1), lane, 13f);
                for (int i = 5; i < riv.Count; i++) yield return Set(riv[i], Mathf.Max(at - 400f - 12f * i, 20f), lane, 0f);
                var stood = new float[riv.Count]; var was = new bool[riv.Count]; var from = new Vector3[riv.Count]; var room0 = new float[riv.Count]; var vMax = new float[riv.Count]; var dMax = new float[riv.Count]; var room = new float[riv.Count]; var last = new Vector3[riv.Count]; var before = new float[riv.Count];
                for (int i = 0; i < riv.Count; i++) last[i] = riv[i].transform.position; float t0 = Time.time; bool freed = false;
                while (Time.time - t0 < 45f)
                {
                    yield return new WaitForFixedUpdate();
                    if (!freed && Time.time - t0 > 24f) { freed = true; yield return Set(riv[1], Mathf.Max(at - 600f, 40f), lane, 0f); last[1] = riv[1].transform.position; }
                    foreach (int i in new[] { 0, 1, 5, 6 }) { if (i >= riv.Count) continue; riv[i].throttleInput = 0f; riv[i].brakeInput = 1f; riv[i].handbrakeInput = true; riv[i].allowReverse = false; }
                    for (int i = 2; i < 5; i++)
                    {
                        var c = riv[i]; var ai = c.GetComponent<AIDriver>(); bool now = ai.DebugBackingUp; Vector3 p = c.transform.position; int k = path.NearestIndex(p, -1, path.Count);
                        Vector3 r = Vector3.Cross(Vector3.up, path.GetTangent(k)).normalized; float tail = Vector3.Dot(p - c.transform.forward * 2.3f - path.GetPoint(k), r) - 0.9f * Mathf.Abs(Vector3.Dot(c.transform.right, r));
                        if ((p - last[i]).magnitude > 4f) { put++; L($"  {c.name} was put back on the road at {F(Time.time - t0)} s ({ai.LastRecoveryWhy})"); } last[i] = p;
                        if (now && !was[i]) { from[i] = p; before[i] = stood[i]; vMax[i] = dMax[i] = 0f; room0[i] = room[i] = tail; }
                        if (now) { vMax[i] = Mathf.Max(vMax[i], -c.forwardSpeed); dMax[i] = Mathf.Max(dMax[i], (p - from[i]).magnitude); room[i] = Mathf.Min(room[i], tail); }
                        if (!now && was[i])
                        {
                            ups++; bool wrong = before[i] < 5.9f || vMax[i] > 2.3f || dMax[i] > 4.8f || (room[i] < -0.15f && room[i] < room0[i] - 0.15f); if (wrong) bad++;
                            L($"  {(wrong ? "WRONG " : "")}{c.name} at {F(k * path.spacing, "0")} m: stood {F(before[i])} s, backed {F(dMax[i])} m at most {F(vMax[i])} m/s ({F(vMax[i] * 2.237f, "0")} mph), its tail {F(room[i], "+0.0;-0.0")} m from the centre line (at the start {F(room0[i], "+0.0;-0.0")})");
                        }
                        was[i] = now; stood[i] = c.Body.linearVelocity.magnitude < 0.8f ? stood[i] + Time.fixedDeltaTime : now ? stood[i] : 0f;
                    }
                }
                for (int i = 2; i < 5; i++) { looked++; float s = path.NearestIndex(riv[i].transform.position, -1, path.Count) * path.spacing; if (s > at + 5f) by++; L($"  {riv[i].name}: {F(s - at, "+0;-0")} m from the blocked place after 45 s"); }
            }
            bool tested = ups >= 2; L($"RESULT BACKUP {venue}: {(bad == 0 && tested ? "ok" : "FAIL")} | back-ups {ups}, against the rule {bad} | put back on the road {put} | past the blocked place once it was free {by} of {looked}{(tested ? "" : " <- THE TEST ITSELF DID NOT WORK")}");
            EditorApplication.Exit(bad == 0 && tested ? 0 : 1);
        }

        /// <summary>It left by the end of the road (no place beside this one).</summary>
        static bool Gone(CarController c) { var ai = c != null ? c.GetComponent<AIDriver>() : null; return ai != null && ai.FinishGone; }

        void Look(Object who, string name, Rigidbody b, bool traffic, float halfW, float fin)
        {
            if (b == null || !b.gameObject.activeInHierarchy) return; if (!recs.TryGetValue(who, out var r)) recs[who] = r = new Rec { traffic = traffic, name = name };
            Place(b.position, halfW, out float s, out float lat, out float on); bool stands = s > fin - 60f && on > 0.05f && on < 40f && b.linearVelocity.magnitude < 0.7f;
            if (!stands) { r.since = -1f; return; } if (r.since < 0f) r.since = Time.time; if (Time.time - r.since > r.longest) { r.longest = Time.time - r.since; r.at = s; r.lat = lat; }
        }
    }
}
