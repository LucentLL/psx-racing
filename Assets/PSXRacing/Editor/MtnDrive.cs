using System.Collections; using System.Collections.Generic;
using System.Linq; using System.Globalization; using System.Text;
using UnityEditor; using UnityEngine;
namespace PSXRacing.EditorTools
{
    /// <summary>MTNROADS, box only (never committed): the race check with a watch on the wide mile of Blowing Rock.
    /// PSX_MTN_SOLO=1: his car alone through the mile in each lane, then his reset at several places.</summary>
    public static class MtnDrive
    {
        public static void Run()
        {
            string v = System.Environment.GetEnvironmentVariable("PSX_RACE_VENUE"), p = "Assets/PSXRacing/Scenes/" + v + ".unity"; var l = EditorBuildSettings.scenes.ToList();
            if (System.IO.File.Exists(p) && !l.Any(x => x.path == p)) { l.Add(new EditorBuildSettingsScene(p, true)); EditorBuildSettings.scenes = l.ToArray(); Debug.Log("[MtnDrive] scene added to the box's list: " + p); }
            EditorApplication.playModeStateChanged += On; RacePlayCheck.Run();
        }
        static void On(PlayModeStateChange st) { if (st != PlayModeStateChange.EnteredPlayMode) return; EditorApplication.playModeStateChanged -= On; new GameObject("MtnDriveWatch").AddComponent<MtnDriveWatch>(); }
    }
    public class MtnDriveWatch : MonoBehaviour
    {
        int A = 1939, B = 2359;      // the piece's two rings
        static readonly CultureInfo IC = CultureInfo.InvariantCulture;
        RaceManager rm; TrackPath path; int mask; readonly StringBuilder o = new StringBuilder(); System.IO.StreamWriter tr;
        string Dir => System.IO.Path.GetDirectoryName(Application.dataPath);
        bool solo, live; float t0, next, nextTraffic; int tick;
        class Pass { public string name; public float vMin = 1e9f, vMax, latMin = 1e9f, latMax = -1e9f, air4, air1, low, endAir, worstLow, offRoad, t; public int n; public bool seen; public HashSet<string> under = new HashSet<string>(); }
        readonly Dictionary<string, Pass> cars = new Dictionary<string, Pass>(), traffic = new Dictionary<string, Pass>();
        void L(string s) { o.AppendLine(s); Debug.Log("[MtnDrive] " + s); System.IO.File.WriteAllText(Dir + "/PSXRacing_mtn_drive.txt", o.ToString()); }
        static string F(float v, string f = "0.00") => v.ToString(f, IC);
        void At(float s, float lat, out Vector3 p, out Vector3 tan, out Vector3 right)
        {
            float u = s / path.spacing; int i = Mathf.FloorToInt(u); float k = u - i; p = Vector3.Lerp(path.GetPoint(i), path.GetPoint(i + 1), k);
            tan = Vector3.Slerp(path.GetTangent(i), path.GetTangent(i + 1), k); tan.y = 0f; tan.Normalize(); right = Vector3.Cross(Vector3.up, tan).normalized; p += right * lat;
        }
        static readonly RaycastHit[] hits = new RaycastHit[32];
        /// <summary>The highest thing the wheels could stand on under a point, cars left out.</summary>
        bool Top(Vector3 p, float up, out RaycastHit best)
        {
            int n = Physics.RaycastNonAlloc(new Vector3(p.x, p.y + up, p.z), Vector3.down, hits, up + 12f, mask, QueryTriggerInteraction.Ignore); best = default; float y = -1e9f; bool ok = false;
            for (int i = 0; i < n; i++) if (hits[i].rigidbody == null && hits[i].point.y > y) { y = hits[i].point.y; best = hits[i]; ok = true; }
            return ok;
        }
        void Scan(string name, System.Func<float, float> lat, float s0, float s1)
        {
            int n = (int)((s1 - s0) / 0.1f); var y = new float[n]; var who = new string[n]; int holes = 0; float at = -1f;
            for (int k = 0; k < n; k++) { float s = s0 + k * 0.1f, v = lat(s); if (float.IsNaN(v)) { y[k] = float.NaN; continue; } At(s, v, out var p, out _, out _); if (Top(p, 3.5f, out var h)) { y[k] = h.point.y; who[k] = h.collider.name; } else { y[k] = float.NaN; holes++; at = s; } }
            int steps = 0, humps = 0; float worst = 0f, ws = 0f, wh = 0f, whs = 0f; var where = new StringBuilder(); var names = new Dictionary<string, int>();
            for (int k = 0; k < n; k++) if (who[k] != null) names[who[k]] = names.TryGetValue(who[k], out int q) ? q + 1 : 1;
            for (int k = 1; k < n - 2; k++)
            {
                float d = y[k + 1] - y[k] - 0.5f * ((y[k] - y[k - 1]) + (y[k + 2] - y[k + 1])); if (float.IsNaN(d)) continue; d = Mathf.Abs(d);
                if (d > worst) { worst = d; ws = s0 + k * 0.1f; } if (d > 0.0254f) { steps++; if (steps <= 12) where.Append(F(s0 + k * 0.1f, "0.0")).Append(" (").Append(F(d / 0.0254f, "0.0")).Append(" in, ").Append(who[k]).Append(") "); }
            }
            for (int k = 10; k < n - 10; k++) { float d = y[k] - 0.5f * (y[k - 10] + y[k + 10]); if (float.IsNaN(d)) continue; if (Mathf.Abs(d) > Mathf.Abs(wh)) { wh = d; whs = s0 + k * 0.1f; } if (Mathf.Abs(d) > 0.0254f) humps++; }
            var nm = new StringBuilder(); foreach (var kv in names) nm.Append(kv.Key).Append(' ').Append(kv.Value).Append("; ");
            L($"SCAN {name}: {n} points 4 in apart, holes {holes}{(holes > 0 ? " (last at " + F(at, "0") + " m)" : "")}, steps over 1 in {steps}, largest step {F(worst / 0.0254f)} in at {F(ws, "0.0")} m; bump over 1 in within 3 ft either side: {humps} points, most {F(wh / 0.0254f)} in at {F(whs, "0.0")} m  {where}| {nm}");
        }
        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject); solo = System.Environment.GetEnvironmentVariable("PSX_MTN_SOLO") == "1";
            for (int k = 0; k < 5; k++) yield return new WaitForFixedUpdate();
            rm = RaceManager.Instance; path = rm != null ? rm.path : null; if (path == null) { L("no race"); yield break; }
            if (path.HasWide) { int f0 = System.Array.FindIndex(path.wideFlag, x => (x & 1) != 0), f1 = System.Array.FindLastIndex(path.wideFlag, x => (x & 1) != 0); if (f0 >= 0) { A = Mathf.Max(1, f0 - 1); B = f1 + 1; } } mask = rm.playerCar.SuspensionMask; tr = new System.IO.StreamWriter(Dir + "/PSXRacing_mtn_trace" + (solo ? "_solo" : "") + ".csv"); tr.WriteLine("t,car,s,lat,kmh,wheels,overroad");
            L($"path {path.Count} points of {F(path.spacing)} m, wide data {path.HasWide}, reversed {path.reversed}, gates {(path.gates != null ? path.gates.Length : 0)}, car {rm.playerCar.name} {RaceHandoff.CarSpecId}, solo {solo}");
            float s0 = (A - 12) * path.spacing, s1 = (B + 12) * path.spacing;
            for (float v = -9f; v <= 9.01f; v += 0.5f)
            {
                float w = v; Scan("lengthwise " + F(w, "+0.0;-0.0") + " m", s => { int i = Mathf.RoundToInt(s / path.spacing); return Mathf.Abs(w) <= path.HalfAt(i, w) - 0.4f ? w : float.NaN; }, s0, s1);
                if ((int)((v + 9f) * 2f) % 8 == 7) yield return null;
            }
            foreach (float d in new[] { -0.8f, 0.8f }) { float e = d; Scan("oncoming traffic's lane " + F(e, "+0.0;-0.0"), s => (path.WideFlags(Mathf.RoundToInt(s / path.spacing)) & 3) == 1 ? -path.roadWidth * 0.25f + path.LaneShift(s, -1) + e : float.NaN, s0, s1); }
            while (rm.State == RaceManager.RaceState.Countdown) yield return null;
            t0 = Time.time; live = true; if (System.Environment.GetEnvironmentVariable("PSX_MTN_COUNT") == "1") { yield return Count(); yield break; }
            if (System.Environment.GetEnvironmentVariable("PSX_MTN_FRAME") == "1") { yield return Frames(); yield break; }
            if (solo) { yield return new WaitForSeconds(2f); yield return Solo(); }
            if (System.Environment.GetEnvironmentVariable("PSX_MTN_ENDTEST") != null) yield return Ends();
        }
        static readonly bool TraceAll = System.Environment.GetEnvironmentVariable("PSX_MTN_TRACE_ALL") == "1";
        void FixedUpdate()
        {
            if (!live || rm == null || path == null) return; tick++;
            foreach (var c in rm.allCars)
            {
                if (c == null || !c.gameObject.activeInHierarchy) continue; int i = path.NearestIndex(c.transform.position, -1, path.Count); if (i < A - 10 || i > B + 10) { if (TraceAll && tick % 10 == 0) tr.WriteLine($"{F(Time.time - t0)},{c.name.Replace(',', ' ')},{i * path.spacing},{F(Vector3.Dot(c.transform.position - path.GetPoint(i), Vector3.Cross(Vector3.up, path.GetTangent(i)).normalized))},{F(Mathf.Abs(c.forwardSpeed) * 3.6f, "0")},4,0"); continue; }
                if (!cars.TryGetValue(c.name, out var p)) cars[c.name] = p = new Pass { name = c.name };
                Vector3 r = Vector3.Cross(Vector3.up, path.GetTangent(i)).normalized; float lat = Vector3.Dot(c.transform.position - path.GetPoint(i), r), v = Mathf.Abs(c.forwardSpeed) * 3.6f; int g = 0; float over = 0f; float dt = Time.fixedDeltaTime;
                for (int w = 0; w < 4; w++) { var k = c.wheelContacts[w]; if (!k.grounded) continue; g++; if (!k.onRoad) p.offRoad += dt * 0.25f; if (tick % 4 == 0 && Top(k.point, 1.2f, out var h)) { float below = h.point.y - k.point.y; if (below > 0.03f) { p.low += dt; p.worstLow = Mathf.Max(p.worstLow, below); p.under.Add(h.collider.name); } } }
                bool end = Mathf.Abs(i - A) <= 4 || Mathf.Abs(i - B) <= 4; if (g == 0) p.air4 += dt; if (g < 4) { p.air1 += dt; if (end) p.endAir += dt; }
                p.n++; p.t += dt; p.vMin = Mathf.Min(p.vMin, v); p.vMax = Mathf.Max(p.vMax, v); p.latMin = Mathf.Min(p.latMin, lat); p.latMax = Mathf.Max(p.latMax, lat);
                if (tick % 10 == 0) { if (Top(c.transform.position, 1.2f, out var h)) over = c.transform.position.y - h.point.y; tr.WriteLine($"{F(Time.time - t0)},{c.name.Replace(',', ' ')},{i * path.spacing},{F(lat)},{F(v, "0")},{g},{F(over)}"); }
            }
            if (Time.time >= nextTraffic && TrafficSystem.Instance != null)
            {
                nextTraffic = Time.time + 0.5f;
                foreach (var b in TrafficSystem.Instance.Obstacles)
                {
                    if (b == null || !b.gameObject.activeInHierarchy) continue; int i = path.NearestIndex(b.position, -1, path.Count); Vector3 t = path.GetTangent(i); float along = Vector3.Dot(b.rotation * Vector3.forward, t); if (i < A - 5 || i > B + 5) { if (TraceAll) tr.WriteLine($"{F(Time.time - t0)},TRAFFIC {(along > 0f ? "with" : "against")} {b.name} {b.GetHashCode()},{i * path.spacing},{F(Vector3.Dot(b.position - path.GetPoint(i), Vector3.Cross(Vector3.up, t).normalized))},{F(b.linearVelocity.magnitude * 3.6f, "0")},4,0"); continue; }
                    float lat = Vector3.Dot(b.position - path.GetPoint(i), Vector3.Cross(Vector3.up, t).normalized); string key = (along > 0f ? "with the race" : "against it") + " " + b.GetHashCode(); if (!traffic.TryGetValue(key, out var p)) traffic[key] = p = new Pass { name = b.name };
                    float want = (along > 0f ? 1f : -1f) * path.roadWidth * 0.25f + path.LaneShift(i * path.spacing, along > 0f ? 1 : -1), off = lat - want; float v = b.linearVelocity.magnitude * 3.6f; p.n++; p.vMin = Mathf.Min(p.vMin, v); p.vMax = Mathf.Max(p.vMax, v); p.latMin = Mathf.Min(p.latMin, off); p.latMax = Mathf.Max(p.latMax, off);
                    if (Top(b.position, 1.2f, out var h)) { p.under.Add(h.collider.name); float up = b.position.y - h.point.y; p.worstLow = Mathf.Max(p.worstLow, Mathf.Abs(up)); } else p.low++;
                    tr.WriteLine($"{F(Time.time - t0)},TRAFFIC {(along > 0f ? "with" : "against")} {b.GetHashCode()},{i * path.spacing},{F(lat)},{F(v, "0")},{(b.useGravity ? -1 : 4)},{F(off)}");
                }
            }
            if (Time.time >= next) { next = Time.time + 15f; tr.Flush(); Report(); }
        }
        void Report()
        {
            var s = new StringBuilder(o.ToString()); s.AppendLine($"\nAT {F(Time.time - t0, "0")} s OF THE RACE"); var ts = TrafficSystem.Instance; s.AppendLine(ts == null ? "  no traffic system" : $"  traffic: level {ts.Level}, two-way {ts.TwoWay}, cars on the road now {ts.Obstacles.Count} (with the race {ts.ObstacleDir.Count(d => d > 0)}, against it {ts.ObstacleDir.Count(d => d < 0)}), waypoints without oncoming cars {ts.OneWayWaypoints}");
            foreach (var p in cars.Values) s.AppendLine($"  CAR {p.name}: {F(p.t, "0.0")} s on the mile, {F(p.vMin / 1.609f, "0")} to {F(p.vMax / 1.609f, "0")} mph, across {F(p.latMin, "+0.0;-0.0")} to {F(p.latMax, "+0.0;-0.0")} m; all four wheels up {F(p.air4)} s, any wheel up {F(p.air1)} s, within 50 ft of an end {F(p.endAir)} s; a wheel under a surface {F(p.low)} s (most {F(p.worstLow)} m {string.Join(" ", p.under)}); off the road layer {F(p.offRoad)} s");
            foreach (var kv in traffic) s.AppendLine($"  TRAFFIC {kv.Key} {kv.Value.name}: {kv.Value.n} looks, {F(kv.Value.vMin / 1.609f, "0")} to {F(kv.Value.vMax / 1.609f, "0")} mph, off its lane {F(kv.Value.latMin, "+0.0;-0.0")} to {F(kv.Value.latMax, "+0.0;-0.0")} m, nothing under it {kv.Value.low}, most over the surface {F(kv.Value.worstLow)} m, on {string.Join(" ", kv.Value.under)}");
            foreach (var c in rm.allCars) { var p = c != null ? rm.GetProgress(c) : null; if (p != null) s.AppendLine($"  RACE {c.name}: lap {p.lap}, gate {p.gate}, progress {F(p.progress, "0")}, finished {p.finished}, retired {p.retired}, time {F(p.raceTime, "0")}"); }
            System.IO.File.WriteAllText(Dir + "/PSXRacing_mtn_drive.txt", s.ToString());
        }
        void OnDestroy() { if (tr != null) { tr.Dispose(); tr = null; } if (rm != null && path != null && live) Report(); }
        // ---- the end of a stage: four rivals home, four on their way, traffic all round: does the road past the finish stay open?
        IEnumerator Ends()
        {
            float fin = float.Parse(System.Environment.GetEnvironmentVariable("PSX_MTN_ENDTEST"), IC), T = 300f; yield return new WaitForSeconds(1f); int n = 0; float lane = path.roadWidth * 0.25f; L($"ENDTEST finish {fin} m, road ends {path.Count * path.spacing} m, FinishDriveOn {AIDriver.FinishDriveOnOn}");
            var rb = rm.playerCar.GetComponent<Rigidbody>(); var pai = rm.playerCar.GetComponent<AIDriver>(); if (pai != null) pai.enabled = false; rm.playerCar.enabled = false; rb.isKinematic = true; float back = float.Parse(System.Environment.GetEnvironmentVariable("PSX_MTN_ENDBACK") ?? "260", IC); At(fin - back, 0f, out var pp, out _, out _); rb.position = pp + Vector3.up * 45f; rm.playerCar.transform.position = rb.position;
            // his car is led there along the road: put there at once, the traffic's window stayed 680 m short of it (the road doubles back close by), so none came as far as the finish
            float lead = 60f, startAt = fin - 1700f; while (lead < startAt) { lead = Mathf.Min(lead + 12f, startAt); At(lead, 0f, out pp, out _, out _); rb.position = pp + Vector3.up * 45f; rm.playerCar.transform.position = rb.position; yield return new WaitForFixedUpdate(); }
            var riv = rm.allCars.Where(c => c != null && c != rm.playerCar).ToList();
            foreach (var c in riv)
            {
                float s = n < 4 ? fin - 150f - 26f * n : fin - 700f - 190f * (n - 4); n++; At(s, lane, out var p, out var t, out _); if (Top(p, 3f, out var h)) p = h.point; c.TeleportTo(p + Vector3.up * 0.45f, Quaternion.LookRotation(t, Vector3.up)); var pg = rm.GetProgress(c); if (pg != null) pg.nearestIdx = path.NearestIndex(c.transform.position, -1, path.Count); c.GetComponent<AIDriver>()?.ReseedPath(); yield return new WaitForFixedUpdate(); c.Body.linearVelocity = t * 14f;
            }
            const System.Reflection.BindingFlags NP = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic; float nextTell = 0f; float b = Time.time; while (Time.time - b < T)
            {
                foreach (var c in riv) { var ai = c.GetComponent<AIDriver>(); if (ai == null || ai.ShuttingDown) continue; int i = path.NearestIndex(c.transform.position, -1, path.Count); if (i * path.spacing >= fin) { ai.ShutDown(); L($"HOME {c.name} at {F(Time.time - t0, "0")} s"); } }
                if (Time.time >= nextTell) { nextTell = Time.time + 1f; foreach (var c in riv) { var ai = c.GetComponent<AIDriver>(); if (ai == null || !ai.ShuttingDown) continue; int ni = (int)typeof(AIDriver).GetField("nearestIdx", NP).GetValue(ai); float lo = (float)typeof(AIDriver).GetField("lineOffset", NP).GetValue(ai); L($"TELL {F(Time.time - t0, "0")} {c.name} idx {ni} s {path.NearestIndex(c.transform.position, -1, path.Count) * path.spacing} kmh {F(c.forwardSpeed * 3.6f)} thr {F(c.throttleInput)} brk {F(c.brakeInput)} hb {c.handbrakeInput} bias {F(ai.DebugBias)} line {F(lo)} driving {ai.driving} retired {ai.Retired} on {ai.enabled} kin {c.Body.isKinematic} gear {c.currentGear} grade {F(Mathf.Asin(c.transform.forward.y) * 57.3f)}"); } }
                if (lead < fin - back) { lead += 15f * Time.fixedDeltaTime; At(lead, 0f, out pp, out _, out _); rb.position = pp + Vector3.up * 45f; rm.playerCar.transform.position = rb.position; }
                yield return new WaitForFixedUpdate();
            }
            L("ENDTEST done"); Report(); tr.Flush(); EditorApplication.Exit(0);
        }
        // ---- his car alone
        float LaneLat(float s, bool left)
        {
            float r = path.roadWidth * 0.25f + path.LaneShift(s, 1); int i = Mathf.RoundToInt(s / path.spacing); bool room = true;
            for (int k = -12; k <= 12; k += 2) { int j = i + k; if ((path.WideFlags(j) & 1) == 0 || path.roadWidth * 0.25f + path.LaneShift(j * path.spacing, 1) - 3.5f - 1.2f < -path.HalfAt(j, -1f)) room = false; }
            return left && room ? r - 3.5f : r;
        }
        // ---- the cars in each lane of the traffic's window over a long drive: the old rule beside the new one, the same dice
        IEnumerator Count()
        {
            foreach (var c in rm.allCars) if (c != rm.playerCar) c.gameObject.SetActive(false);
            rm.enabled = false; var car = rm.playerCar; var ai = car.GetComponent<AIDriver>(); if (ai != null) ai.enabled = false; car.enabled = false; var rb = car.GetComponent<Rigidbody>(); rb.isKinematic = true; live = false;
            var sw = typeof(TrafficSystem).GetField("LongGapsOn", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic); if (sw == null) { L("no LongGapsOn"); Report(); EditorApplication.Exit(1); yield break; }
            var beg = typeof(TrafficSystem).GetMethod("Begin"); Time.maximumDeltaTime = 0.34f; float T = 900f, vP = 27f; float total = path.TotalLength;
            bool medOnly = System.Environment.GetEnvironmentVariable("PSX_MTN_MEDIUM") == "1"; foreach (int lev in medOnly ? new[] { 2 } : new[] { 1, 2 }) foreach (int seed in medOnly ? new[] { 2, 3 } : new[] { 1, 2, 3 }) foreach (bool neu in new[] { false, true })
            {
                if (TrafficSystem.Instance != null) DestroyImmediate(TrafficSystem.Instance.gameObject);
                sw.SetValue(null, neu); RaceHandoff.TrafficLevel = lev; float s = 60f; At(s, 0f, out var p, out _, out _); rb.position = p + Vector3.up * 40f; car.transform.position = rb.position; Random.InitState(seed); TrafficSystem.Begin(rm);
                float begin = Time.time; double sumF = 0, sumB = 0; int nn = 0; double mF = 0, mB = 0; int mn = 0; int minute = 1; var rowF = new StringBuilder(); var rowB = new StringBuilder(); float nextLook = 0f; double s10F = 0, s10B = 0; int s10 = 0; float dryF = 0f, dryB = 0f, longF = 0f, longB = 0f;
                while (Time.time - begin < T)
                {
                    yield return new WaitForFixedUpdate(); Time.captureDeltaTime = 0.2f;
                    s += vP * Time.fixedDeltaTime; if (s >= total) s -= total; At(s, 0f, out p, out var tn, out _); rb.position = p + Vector3.up * 40f; car.transform.position = rb.position;
                    float t = Time.time - begin; var ts = TrafficSystem.Instance; if (ts == null || t < nextLook) continue; nextLook += 1f;
                    int f = 0, b = 0; foreach (int d in ts.ObstacleDir) if (d > 0) f++; else b++;
                    if (f == 0) { dryF += 1f; longF = Mathf.Max(longF, dryF); } else dryF = 0f; if (b == 0) { dryB += 1f; longB = Mathf.Max(longB, dryB); } else dryB = 0f;
                    mF += f; mB += b; mn++; if (t > 10f) { sumF += f; sumB += b; nn++; } if (t > 600f) { s10F += f; s10B += b; s10++; }
                    if (t >= minute * 30f) { rowF.Append(f).Append(' '); rowB.Append(b).Append(' '); mF = mB = 0; mn = 0; minute++; }
                }
                L($"COUNT {(lev == 1 ? "LIGHT" : "MEDIUM")} dice {seed} {(neu ? "NEW" : "OLD")}: level {TrafficSystem.Instance.Level}, {F(TrafficLevels.PerKm[lev])} per km and lane = {F(TrafficLevels.PerKm[lev] * 0.9f)} in the 900 m window | cars every 30 s, with the player {rowF}| against him {rowB}| mean {F((float)(sumF / nn))} and {F((float)(sumB / nn))}, from minute 10 on {F((float)(s10F / s10))} and {F((float)(s10B / s10))}, longest empty {F(longF, "0")} s and {F(longB, "0")} s"); Report();
            }
            L("COUNT done"); Report(); EditorApplication.Exit(0);
        }
        // ---- the wide road's own cost: at each spot its drawing on and off by turns, so that the machine's other work falls on both alike
        IEnumerator WideOnOff(Dictionary<string, Unity.Profiling.ProfilerRecorder> recs)
        {
            var car = rm.playerCar; var root = GameObject.Find("WideRoad"); if (root == null) { L("no WideRoad"); yield break; } var rs = root.GetComponentsInChildren<Renderer>(true); L($"WideRoad: {rs.Length} renderers, {rs.Sum(r => r.sharedMaterials.Length)} submeshes, {rs.Count(r => r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off)} throw shadows");
            foreach (float at in new[] { 7600f, 7800f, 8000f, 8260f, 8700f, 9000f, 9300f, 9600f })
            {
                At(at, 1.6f, out var p, out var t, out _); if (Top(p, 2f, out var h)) p = h.point; car.TeleportTo(p + Vector3.up * 0.45f, Quaternion.LookRotation(t, Vector3.up)); float b0 = Time.realtimeSinceStartup;
                while (Time.realtimeSinceStartup - b0 < 4f) { car.throttleInput = 0f; car.brakeInput = 1f; car.handbrakeInput = true; Application.targetFrameRate = -1; QualitySettings.vSyncCount = 0; yield return null; }
                var ms = new[] { new List<float>(), new List<float>() }; var sp = new double[2]; var tr3 = new double[2]; var nn = new int[2];
                for (int turn = 0; turn < 12; turn++)
                {
                    int on = turn % 2; foreach (var r in rs) if (r != null) r.enabled = on == 1; for (int k = 0; k < 8; k++) { car.brakeInput = 1f; car.handbrakeInput = true; yield return null; }
                    float b1 = Time.realtimeSinceStartup, last = b1;
                    while (Time.realtimeSinceStartup - b1 < 1.2f) { car.throttleInput = 0f; car.brakeInput = 1f; car.handbrakeInput = true; yield return null; float now = Time.realtimeSinceStartup; ms[on].Add((now - last) * 1000f); last = now; sp[on] += recs["SetPass Calls Count"].LastValue; tr3[on] += recs["Triangles Count"].LastValue; nn[on]++; }
                }
                ms[0].Sort(); ms[1].Sort(); float Q(int o1, float q) => ms[o1][(int)(ms[o1].Count * q)];
                L($"ONOFF at {F(at, "0")} m: road drawn {F(Q(1, 0.5f))} ms (fastest quarter {F(Q(1, 0.25f))}), not drawn {F(Q(0, 0.5f))} ms ({F(Q(0, 0.25f))}) | SetPass {F((float)(sp[1] / nn[1]), "0")} / {F((float)(sp[0] / nn[0]), "0")}, triangles {F((float)(tr3[1] / nn[1]), "0")} / {F((float)(tr3[0] / nn[0]), "0")}, frames {nn[1]} / {nn[0]}"); Report();
            }
        }
        // ---- item 2 of 12-28: the bank with the HD relief (PC146) against the bank as PC145 drew it (HD colour, no relief), the same frame, turn about
        IEnumerator BankOnOff()
        {
            var car = rm.playerCar; var ms_ = Resources.FindObjectsOfTypeAll<Material>().Where(m => m.name.StartsWith(path.gameObject.scene.name + "_Bank")).ToList(); var used = FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Where(r => r.sharedMaterials.Any(m => ms_.Contains(m))).ToList();
            foreach (var m in ms_) L($"BANK material {m.name}: relief keyword {m.IsKeywordEnabled("PSX_HD")}, picture {(m.mainTexture != null ? m.mainTexture.name + " " + m.mainTexture.width : "none")}"); L($"BANK on {used.Count} meshes; {SystemInfo.graphicsDeviceName}, {Screen.width}x{Screen.height}");
            var ft = new FrameTiming[1];
            foreach (float at in new[] { 600f, 1400f, 2300f, 3100f, 3900f, 4800f, 5700f, 6600f, 7400f, 8700f })
            {
                At(at, 1.6f, out var p, out var t, out _); if (Top(p, 2f, out var h)) p = h.point; car.TeleportTo(p + Vector3.up * 0.45f, Quaternion.LookRotation(t, Vector3.up)); float b0 = Time.realtimeSinceStartup;
                while (Time.realtimeSinceStartup - b0 < 4f) { car.throttleInput = 0f; car.brakeInput = 1f; car.handbrakeInput = true; Application.targetFrameRate = -1; QualitySettings.vSyncCount = 0; yield return null; }
                var ms = new[] { new List<float>(), new List<float>() }; var gp = new[] { new List<float>(), new List<float>() };
                for (int turn = 0; turn < 12; turn++)
                {
                    int on = turn % 2; foreach (var m in ms_) if (on == 1) m.EnableKeyword("PSX_HD"); else m.DisableKeyword("PSX_HD"); for (int k = 0; k < 10; k++) { car.brakeInput = 1f; car.handbrakeInput = true; yield return null; }
                    float b1 = Time.realtimeSinceStartup, last = b1;
                    while (Time.realtimeSinceStartup - b1 < 1.2f) { car.throttleInput = 0f; car.brakeInput = 1f; car.handbrakeInput = true; yield return null; float now = Time.realtimeSinceStartup; ms[on].Add((now - last) * 1000f); last = now; FrameTimingManager.CaptureFrameTimings(); if (FrameTimingManager.GetLatestTimings(1, ft) > 0 && ft[0].gpuFrameTime > 0) gp[on].Add((float)ft[0].gpuFrameTime); }
                }
                foreach (var l in ms) l.Sort(); foreach (var l in gp) l.Sort(); string Q(List<float> l, float q) => l.Count > 0 ? F(l[(int)(l.Count * q)]) : "-";
                L($"BANK at {F(at, "0")} m: with relief {Q(ms[1], 0.5f)} ms (fastest quarter {Q(ms[1], 0.25f)}, card {Q(gp[1], 0.5f)}), without {Q(ms[0], 0.5f)} ms ({Q(ms[0], 0.25f)}, card {Q(gp[0], 0.5f)}), frames {ms[1].Count} / {ms[0].Count}"); Report();
            }
        }
        // ---- the frame: standing at the spots and driving the mile, uncapped
        IEnumerator Frames()
        {
            foreach (var c in rm.allCars) if (c != rm.playerCar) c.gameObject.SetActive(false);
            var car = rm.playerCar; var ai = car.GetComponent<AIDriver>(); if (ai != null) ai.enabled = false; car.throttleInput = 0f; car.brakeInput = 1f; car.handbrakeInput = true; Time.captureDeltaTime = 0f; Time.timeScale = 1f; QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            var recs = new Dictionary<string, Unity.Profiling.ProfilerRecorder>(); foreach (var nm in new[] { "Draw Calls Count", "SetPass Calls Count", "Triangles Count", "Batches Count", "CPU Main Thread Frame Time", "CPU Render Thread Frame Time" }) recs[nm] = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, nm);
            var cam = Camera.main; L($"FRAMES on {SystemInfo.graphicsDeviceName}, screen {Screen.width}x{Screen.height}, camera {(cam != null ? cam.name + " " + cam.pixelWidth + "x" + cam.pixelHeight : "none")}, wide data {path.HasWide}");
            var ft = new FrameTiming[1]; if (System.Environment.GetEnvironmentVariable("PSX_MTN_AB") == "2") { yield return BankOnOff(); L("FRAMES done"); Report(); EditorApplication.Exit(0); yield break; } if (System.Environment.GetEnvironmentVariable("PSX_MTN_AB") == "1") { yield return WideOnOff(recs); L("FRAMES done"); Report(); EditorApplication.Exit(0); yield break; }
            for (int round = 0; round < 2; round++) foreach (float at in new[] { 7600f, 7800f, 8000f, 8160f, 8260f, 8400f, 8700f, 9000f, 9300f, 9600f })
            {
                float s = at; At(s, 1.6f, out var p, out var t, out _); if (Top(p, 2f, out var h)) p = h.point; car.TeleportTo(p + Vector3.up * 0.45f, Quaternion.LookRotation(t, Vector3.up)); float b0 = Time.realtimeSinceStartup;
                while (Time.realtimeSinceStartup - b0 < (round == 0 ? 6f : 4f)) { car.throttleInput = 0f; car.brakeInput = 1f; car.handbrakeInput = true; Application.targetFrameRate = -1; QualitySettings.vSyncCount = 0; yield return null; }
                var ms = new List<float>(); var gpu = new List<float>(); var sum = new Dictionary<string, double>(); foreach (var k in recs.Keys) sum[k] = 0; float b1 = Time.realtimeSinceStartup, last = b1;
                while (Time.realtimeSinceStartup - b1 < 6f)
                {
                    yield return null; float now = Time.realtimeSinceStartup; ms.Add((now - last) * 1000f); last = now; car.throttleInput = 0f; car.brakeInput = 1f; car.handbrakeInput = true; foreach (var kv in recs) sum[kv.Key] += kv.Value.LastValue;
                    FrameTimingManager.CaptureFrameTimings(); if (FrameTimingManager.GetLatestTimings(1, ft) > 0 && ft[0].gpuFrameTime > 0) gpu.Add((float)ft[0].gpuFrameTime);
                }
                ms.Sort(); gpu.Sort(); int n = ms.Count; var ex = new StringBuilder(); foreach (var kv in sum) ex.Append(kv.Key.Replace(" Count", "").Replace(" Frame Time", " ms")).Append(' ').Append(F((float)(kv.Key.EndsWith("Time") ? kv.Value / n / 1e6 : kv.Value / n), kv.Key.EndsWith("Time") ? "0.00" : "0")).Append("; ");
                L($"FRAME round {round + 1} at {F(at, "0")} m: {n} frames, middle {F(ms[n / 2])} ms, fastest 10 % under {F(ms[n / 10])} ms, slowest 5 % over {F(ms[(int)(n * 0.95f)])} ms, card {(gpu.Count > 0 ? F(gpu[gpu.Count / 2]) : "-")} ms | {ex}"); Report();
            }
            L("FRAMES done"); Report(); EditorApplication.Exit(0);
        }
        IEnumerator Solo()
        {
            var car = rm.playerCar; var ai = car.GetComponent<AIDriver>(); if (ai != null) ai.enabled = false; float mph = 62f; float.TryParse(System.Environment.GetEnvironmentVariable("PSX_MTN_MPH") ?? "62", NumberStyles.Float, IC, out mph); float vT = mph * 0.44704f;
            foreach (bool left in new[] { false, true })
            {
                float s = A * path.spacing - 156f; At(s, LaneLat(s, left), out var p, out var t, out _); if (Top(p, 2f, out var h)) p = h.point; car.TeleportTo(p + Vector3.up * 0.45f, Quaternion.LookRotation(t, Vector3.up)); yield return new WaitForFixedUpdate(); car.Body.linearVelocity = t * 18f;
                cars.Clear(); float begin = Time.time, lat = LaneLat(s, left), err = 0f, errAt = 0f; int hint = path.NearestIndex(car.transform.position, -1, path.Count);
                while (Time.time - begin < 150f)
                {
                    hint = path.NearestIndex(car.transform.position, -1, path.Count); Vector3 tn = path.GetTangent(hint); s = hint * path.spacing + Vector3.Dot(car.transform.position - path.GetPoint(hint), tn); if (s > B * path.spacing + 124f) break;
                    float v = Mathf.Max(1f, car.forwardSpeed), la = 6f + 0.55f * v; float want = LaneLat(s + la, left); lat = want; At(s + la, lat, out var q, out _, out _); Vector3 lo = car.transform.InverseTransformPoint(q); float al = Mathf.Atan2(lo.x, lo.z), delta = Mathf.Atan(2f * car.wheelbase * Mathf.Sin(al) / la) * Mathf.Rad2Deg;
                    car.steerInput = Mathf.Clamp(delta * 1.25f / Mathf.Max(4f, car.CurrentMaxSteerDeg), -1f, 1f); float cap = vT; for (float m = 0f; m < 90f; m += 6f) { At(s + m, 0f, out _, out var ta, out _); At(s + m + 8f, 0f, out _, out var tb, out _); float k = Vector3.Angle(ta, tb) * Mathf.Deg2Rad / 8f; if (k > 1e-4f) { float vb = Mathf.Sqrt(6.5f / k); cap = Mathf.Min(cap, Mathf.Sqrt(vb * vb + 2f * 5f * m)); } }
                    car.throttleInput = v < cap ? Mathf.Clamp01((cap - v) * 0.4f) : 0f; car.brakeInput = v > cap + 1f ? Mathf.Clamp01((v - cap) * 0.2f) : 0f; car.handbrakeInput = false;
                    float now = Vector3.Dot(car.transform.position - path.GetPoint(hint), Vector3.Cross(Vector3.up, tn).normalized); float e = Mathf.Abs(now - LaneLat(s, left)); if (s > A * path.spacing + 4f && s < B * path.spacing - 36f && e > err) { err = e; errAt = s; }
                    yield return new WaitForFixedUpdate();
                }
                Report(); foreach (var c in cars.Values) if (c.name == car.name) L($"SOLO {(left ? "left" : "right")} lane: to {F(s, "0")} m in {F(Time.time - begin, "0")} s, {F(c.vMin / 1.609f, "0")} to {F(c.vMax / 1.609f, "0")} mph, across {F(c.latMin, "+0.0;-0.0")} to {F(c.latMax, "+0.0;-0.0")} m, most {F(err)} m off its lane at {F(errAt, "0")} m; all four wheels up {F(c.air4)} s, any wheel up {F(c.air1)} s, near an end {F(c.endAir)} s; a wheel under a surface {F(c.low)} s (most {F(c.worstLow)} m {string.Join(" ", c.under)}); off the road layer {F(c.offRoad)} s");
            }
            car.steerInput = 0f; car.throttleInput = 0f; car.brakeInput = 0f;
            for (int sp = 0; sp < 14; sp++)
            {
                var st = (Item1: Mathf.Lerp(A * path.spacing + 14f, B * path.spacing - 6f, sp / 13f), Item2: new[] { 6f, -7f, 0f, 9f, -7f, 2f, 10f, -11f, 8f, -9f, 9f, -10f, 5f, -5f }[sp]); At(st.Item1, st.Item2, out var p, out var t, out _); if (Top(p, 3f, out var h)) p = h.point; car.TeleportTo(p + Vector3.up * 0.6f, Quaternion.LookRotation(Vector3.Cross(Vector3.up, t), Vector3.up)); yield return new WaitForSeconds(0.6f);
                var pg = rm.GetProgress(car); if (pg != null) pg.nearestIdx = path.NearestIndex(car.transform.position, -1, path.Count); rm.RespawnCar(car, true); yield return new WaitForSeconds(1.5f); int i = path.NearestIndex(car.transform.position, -1, path.Count); Vector3 r = Vector3.Cross(Vector3.up, path.GetTangent(i)).normalized; float lat = Vector3.Dot(car.transform.position - path.GetPoint(i), r); int g = 0; for (int w = 0; w < 4; w++) if (car.wheelContacts[w].grounded && car.wheelContacts[w].onRoad) g++;
                Top(car.transform.position, 1.2f, out var hh); L($"RESET from {F(st.Item1, "0")} m, {F(st.Item2, "+0;-0")} m across: stands at {i * path.spacing} m, {F(lat, "+0.0;-0.0")} m across (pavement {F(-path.HalfAt(i, -1f), "0.0")} to {F(path.HalfAt(i, 1f), "0.0")}), wheels on the road {g} of 4, tilt {F(Vector3.Angle(car.transform.up, Vector3.up), "0")} deg, heading {F(Vector3.SignedAngle(path.GetTangent(i), car.transform.forward, Vector3.up), "0")} deg off the race, on {(hh.collider != null ? hh.collider.name : "nothing")}");
            }
            L("SOLO done"); Report(); tr.Flush(); EditorApplication.Exit(0);
        }
    }
}
