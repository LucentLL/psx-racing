using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using PSXRacing;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ALL FOUR WHEELS OF EVERY TRAFFIC CAR ON THE ROAD, AT EVERY DISTANCE (TrafficStance, 2026-12-23; the owner on PC138B:
    /// "I keep seeing traffic cars driving on two wheels, then the drop on four wheels as I approach").
    ///
    /// A race with its traffic on each venue, everybody on autopilot, and the drawn wheels measured once a frame
    /// (TrafficWheelProbe). An arm is "new" (the stance) or "old" (the level body of PC138B, PSX_TRAFFIC_STANCE=0): the
    /// check passes on the new one and FAILS on the old one, which is what it is for. Hidden and silent in batch mode.
    ///   PSX_TWC_VENUES   ids, comma separated (default GillespieGap)      PSX_TWC_ARMS     old,new (default new)
    ///   PSX_TWC_SECONDS  of the race, game time (default 60)              PSX_TWC_TRAFFIC  0..4 (default: the hour's own)
    ///   PSX_TWC_OUT      folder for the rows (a row a car ten times a second, and every jump) and the before / after pictures
    /// Report: PSXRacing_traffic_wheels.txt at the project root, each line written as it is found.
    /// Menu: PSX Racing/Check Traffic Wheels (play mode); tools\traffic-wheel-check.ps1.
    /// </summary>
    public static class TrafficWheelCheck
    {
        internal static StringBuilder log; internal static int failures;
        internal static readonly List<int> venues = new List<int>(); internal static readonly List<bool> arms = new List<bool>();
        internal static string outDir;

        static string Env(string n) => System.Environment.GetEnvironmentVariable(n);

        [MenuItem("PSX Racing/Check Traffic Wheels (play mode)")]
        public static void Run()
        {
            log = new StringBuilder(); failures = 0; venues.Clear(); arms.Clear();
            foreach (string id in (string.IsNullOrEmpty(Env("PSX_TWC_VENUES")) ? "GillespieGap" : Env("PSX_TWC_VENUES")).Split(','))
            {
                if (TrackCatalog.TryIndexOf(id.Trim(), out int at) && File.Exists(ScenePath(at))) venues.Add(at);
                else Check(false, "the venue " + id + " is built");
            }
            foreach (string a in (string.IsNullOrEmpty(Env("PSX_TWC_ARMS")) ? "new" : Env("PSX_TWC_ARMS")).Split(',')) arms.Add(a.Trim() != "old");
            outDir = Env("PSX_TWC_OUT"); if (!string.IsNullOrEmpty(outDir)) Directory.CreateDirectory(outDir);
            if (venues.Count == 0) { Finish(); if (Application.isBatchMode) EditorApplication.Exit(1); return; }
            // the bought cars' far level comes from the kit: bake it with this code first (a player build always does)
            if (Env("PSX_TWC_BAKEKIT") == "1") Line("the bought cars baked again: " + (TrafficUaaBaker.Ensure(true) != null ? "done" : "NO KIT"));
            EditorSceneManager.OpenScene(ScenePath(venues[0]));
            Prime(venues[0], arms[0]);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }

        internal static string ScenePath(int venue)
        {
            string byName = "Assets/PSXRacing/Scenes/" + TrackCatalog.SceneIdOf(venue) + ".unity";
            if (File.Exists(byName)) return byName;
            var scenes = EditorBuildSettings.scenes; int s = TrackCatalog.SceneIndex(venue);
            return s >= 0 && s < scenes.Length ? scenes[s].path : "Assets/PSXRacing/Scenes/" + TrackCatalog.SceneIdOf(venue) + ".unity";
        }

        internal static void Prime(int venue, bool stance)
        {
            RaceHandoff.ClearAll();
            if (Application.isBatchMode) Camcorder.MicOn = false;
            TrafficStance.On = stance;
            RaceHandoff.FromLifeSim = true;
            RaceHandoff.TrackIndex = venue;
            RaceHandoff.TimeOfDayIndex = TimeOfDay.Morning;
            if (int.TryParse(Env("PSX_TWC_TRAFFIC") ?? "", out int lvl)) RaceHandoff.TrafficLevel = lvl;
            var cars = CarCatalog.All;
            if (cars.Count > 6)
            {
                RaceHandoff.CarSpecId = cars[0].id;
                RaceHandoff.OpponentSpecIds = cars[1].id + ";" + cars[2].id + ";" + cars[3].id + ";" + cars[4].id + ";" + cars[5].id;
                RaceHandoff.OpponentSkills = "1.0;0.97;0.95;0.9;0.88";
            }
        }

        static void OnState(PlayModeStateChange st)
        {
            if (st != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            new GameObject("TrafficWheelCheckRunner").AddComponent<TrafficWheelCheckRunner>();
        }

        internal static void Check(bool ok, string what, object got = null)
        {
            if (!ok) failures++;
            Line("  " + (ok ? "ok   " : "FAIL ") + what + (got != null ? "  [" + got + "]" : ""));
        }
        internal static void Line(string l)
        {
            log.AppendLine(l);
            try { File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_traffic_wheels.txt"), log.ToString()); } catch (IOException) { }
        }
        internal static void Finish()
        {
            Line(failures == 0 ? "FOUR WHEELS ON THE ROAD." : failures + " FAILURE(S).");
            Debug.Log(log.ToString());
        }
    }

    /// <summary>Last of all the LateUpdates: the cars are where this frame draws them.</summary>
    [DefaultExecutionOrder(32000)]
    public class TrafficWheelCheckRunner : MonoBehaviour
    {
        TrafficWheelProbe probe;
        void LateUpdate() { Blind(); if (probe != null) probe.Frame(); }
        void Awake() => Blind();

        /// <summary>With no graphics card (-nographics) the pipeline still compiles every shader it would have drawn with, minutes
        /// a frame: the cameras see nothing then, and the cabin is not drawn ahead of its first use. The wheels are read off
        /// the transforms.</summary>
        static void Blind()
        {
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null || System.Environment.GetEnvironmentVariable("PSX_TWC_DRAW") == "1") return;
            ShaderUtil.allowAsyncCompilation = true;
            // every frame's "no render target" with its call stack made a gigabyte of log a run
            foreach (LogType t in new[] { LogType.Error, LogType.Warning, LogType.Log, LogType.Assert }) Application.SetStackTraceLogType(t, StackTraceLogType.None);
            foreach (var r in FindObjectsByType<CarReflections>(FindObjectsInactive.Exclude)) if (r.enabled) r.enabled = false;
            foreach (var c in Camera.allCameras) if (c.cullingMask != 0) c.cullingMask = 0;
            foreach (var v in FindObjectsByType<CockpitView>(FindObjectsInactive.Exclude)) if (v.enabled) v.enabled = false;
        }

        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            float secs = float.TryParse(System.Environment.GetEnvironmentVariable("PSX_TWC_SECONDS") ?? "", out float q) ? q : 60f;
            bool first = true;
            foreach (int venue in TrafficWheelCheck.venues)
                foreach (bool stance in TrafficWheelCheck.arms)
                {
                    if (!first)
                    {
                        TrafficWheelCheck.Prime(venue, stance);
                        yield return EditorSceneManager.LoadSceneAsyncInPlayMode(TrafficWheelCheck.ScenePath(venue), new LoadSceneParameters(LoadSceneMode.Single));
                    }
                    first = false;
                    TrafficStance.On = stance;
                    yield return One(TrackCatalog.At(venue).id, stance, secs);
                }
            if (System.Environment.GetEnvironmentVariable("PSX_TWC_OLDHITS") == "1")
            {
                // the staged tests of the old body in the same run, to set the hits side by side (it fails, as it should)
                int v0 = TrafficWheelCheck.venues[0]; int bad = TrafficWheelCheck.failures;
                TrafficWheelCheck.Prime(v0, false);
                yield return EditorSceneManager.LoadSceneAsyncInPlayMode(TrafficWheelCheck.ScenePath(v0), new LoadSceneParameters(LoadSceneMode.Single));
                TrafficStance.On = false; yield return One(TrackCatalog.At(v0).id, false, 5f); TrafficWheelCheck.failures = bad;
            }
            Time.captureDeltaTime = 0f;
            TrafficWheelCheck.Finish();
            EditorApplication.ExitPlaymode();
            if (Application.isBatchMode) EditorApplication.Exit(TrafficWheelCheck.failures == 0 ? 0 : 1);
        }

        IEnumerator One(string id, bool stance, float secs)
        {
            yield return null; yield return new WaitForFixedUpdate();
            var rm = RaceManager.Instance; var car = rm != null ? rm.playerCar : null;
            TrafficWheelCheck.Line(id + (stance ? ", the stance on:" : ", the stance off (PC138B's level body):"));
            TrafficWheelCheck.Check(car != null && rm.path != null, "a race, a player and a path");
            if (car == null || rm.path == null) yield break;
            float until = Time.realtimeSinceStartup + 60f;
            while (rm.State == RaceManager.RaceState.Countdown && Time.realtimeSinceStartup < until) yield return null;
            var ts = TrafficSystem.Instance;
            TrafficWheelCheck.Check(rm.State == RaceManager.RaceState.Racing && ts != null && ts.PoolCount > 0, "the race goes live with traffic on the road", ts != null ? ts.PoolCount + " cars in the pool" : "none");
            if (ts == null || ts.PoolCount == 0) yield break;
            var input = car.GetComponent<PlayerCarInput>(); if (input != null) input.inputEnabled = false;
            var auto = car.gameObject.AddComponent<AIDriver>(); auto.path = rm.path; auto.skill = 0.9f;
            // the game's own frames, sixty a second of its clock however long the editor takes over one
            Time.captureDeltaTime = 1f / 60f;
            TrafficSystem.StepMs.Clear(); long rays0 = TrafficStance.Rays; int wrecks0 = ts.WreckLog.Count, soft0 = ts.SoftKnockLog.Count;
            probe = new TrafficWheelProbe();
            float t0 = Time.time;
            while (Time.time - t0 < secs) yield return null;
            var p = probe; probe = null;
            Time.captureDeltaTime = 0f;
            var ms = new List<float>(TrafficSystem.StepMs); ms.Sort(); float sum = 0f; foreach (float m in ms) sum += m;
            foreach (string l in p.Summary().Split('\n')) if (l.Length > 0) TrafficWheelCheck.Line("  " + l);
            TrafficWheelCheck.Line($"  the traffic's step: {(ms.Count > 0 ? sum / ms.Count : 0f):0.000} ms mean, {(ms.Count > 0 ? ms[(int)(ms.Count * 0.99f)] : 0f):0.000} ms at 99 %, {ms.Count} steps, rays {(ms.Count > 0 ? (TrafficStance.Rays - rays0) / (float)ms.Count : 0f):0.0} a step; wrecks {ts.WreckLog.Count - wrecks0}, soft knocks {ts.SoftKnockLog.Count - soft0}");
            for (int i = wrecks0; i < ts.WreckLog.Count && i < wrecks0 + 12; i++) TrafficWheelCheck.Line("    wreck: " + ts.WreckLog[i]);
            string tag = id + (stance ? "_new" : "_old"), dir = TrafficWheelCheck.outDir;
            if (!string.IsNullOrEmpty(dir)) { File.WriteAllText(Path.Combine(dir, tag + "_rows.csv"), p.Rows); File.WriteAllText(Path.Combine(dir, tag + "_jumps.csv"), p.JumpRows); }
            TrafficWheelCheck.Check(p.Samples > 500 && p.Cars >= 3, "enough of the traffic was seen", p.Cars + " cars, " + p.Samples + " car-frames");
            TrafficWheelCheck.Check(p.GapAt(0.99f) < 0.025f, "99 of 100 wheels stand within 2.5 cm of the road under them, at any distance", (p.GapAt(0.99f) * 100f).ToString("0.0") + " cm");
            TrafficWheelCheck.Check(p.TiltAt(0.99f) < 1f, "and the car stands square to the road (99 of 100 within 1 degree)", p.TiltAt(0.99f).ToString("0.00") + " deg");
            TrafficWheelCheck.Check(p.AllJumps <= p.Samples / 2000, "no wheel jumps more than 2 cm from one frame to the next (at most one in 2,000 car-frames: a kerb, a joint)", p.AllJumps + " jumps, worst " + (p.WorstJump * 100f).ToString("0.0") + " cm");
            if (System.Environment.GetEnvironmentVariable("PSX_TWC_STAGED") != "0") yield return Staged(id, stance, ts, rm, car, auto);
            if (!string.IsNullOrEmpty(dir) && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null && stance) yield return Pictures(id, ts, rm.path, dir);
        }

        static int Bend(TrackPath path)
        {
            int at = -1; float best = 0f;
            for (int i = 60; i < path.Count - 60; i++)
            {
                Vector3 a = path.GetTangent(i - 3), b = path.GetTangent(i + 3); float climb = Mathf.Abs(path.GetTangent(i).y);
                a.y = b.y = 0f;
                float score = (path.HasBank ? Mathf.Abs(path.CrossSlopeRight(i, 1.5f)) : 0f) + (Vector3.Angle(a, b) > 16f ? climb : 0f);
                if (score > best) { best = score; at = i; }
            }
            return at;
        }

        static string D(float v, string f = "0.0") => v.ToString(f, System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>
        /// Three staged tests, one traffic car alone with the player's car held still on the road:
        /// (a) TOUCHED: oncoming, 380 m off, brushed from behind by a rival; its tilt from then on, by time and by distance.
        /// (b) NOT TOUCHED: three of the pool's cars, each through the stage's steepest banked bend.
        /// (c) HIT: from behind and from the side, fast: it has to spin, slide and come to rest as it always did.
        /// </summary>
        IEnumerator Staged(string id, bool stance, TrafficSystem ts, RaceManager rm, CarController player, AIDriver auto)
        {
            var path = rm.path; float total = path.Count * path.spacing;
            Time.captureDeltaTime = 1f / 60f;
            auto.enabled = false;
            CarController rival = null;
            foreach (var c in rm.allCars) { if (c == null || c == player) continue; if (rival == null && c.gameObject.activeInHierarchy) rival = c; else c.gameObject.SetActive(false); }
            if (rival == null) { TrafficWheelCheck.Check(false, "a rival to touch with"); yield break; }
            var ra = rival.GetComponent<AIDriver>(); if (ra != null) ra.enabled = false;
            var rb = rival.GetComponent<Rigidbody>(); var pb = player.GetComponent<Rigidbody>();
            void Hold(CarController c, Rigidbody b, float s, float lat)
            {
                b.constraints = RigidbodyConstraints.None;
                int i = Mathf.Clamp(Mathf.RoundToInt(s / path.spacing), 2, path.Count - 3);
                Vector3 t = path.GetTangent(i), r = Vector3.Cross(Vector3.up, t).normalized;
                c.TeleportTo(path.GetPoint(i) + r * lat + Vector3.up * 0.6f, Quaternion.LookRotation(t, Vector3.up));
                b.constraints = RigidbodyConstraints.FreezeAll;
            }
            var kinds = new List<int>(); var named = new HashSet<string>();
            for (int j = 0; j < ts.PoolCount && kinds.Count < 3; j++) if (named.Add(ts.PoolCar(j).name)) kinds.Add(j);
            float away = total * 0.5f;

            bool onlyHits = System.Environment.GetEnvironmentVariable("PSX_TWC_STAGED") == "c";
            // (a)
            int A = kinds[0]; float ps = total * 0.3f;
            for (int turn = onlyHits ? 2 : 0; turn < 3; turn++)
            {
                Hold(player, pb, ps, 2f); Hold(rival, rb, Mathf.Repeat(ps + away, total), 2f);
                for (int k = 0; k < 30; k++) yield return new WaitForFixedUpdate();
                ts.DebugAlone(A, ps + 385f, -1);
                for (int k = 0; k < 50; k++) yield return new WaitForFixedUpdate();
                var body = ts.PoolCar(A).GetComponent<Rigidbody>(); int knocks = ts.SoftKnockLog.Count, wrecks = ts.WreckLog.Count;
                probe = new TrafficWheelProbe(); var p = probe;
                if (turn == 1) Throw(rival, rb, body, -5.4f, 1.1f, 4f, 0f);
                if (turn == 2) Throw(rival, rb, body, -1.3f, 3.6f, 5f, 90f);
                float t0 = Time.time; bool gone = turn == 0; var binTilt = new float[14]; var binHigh = new float[14]; var binSpin = new float[14]; var binD = new float[14]; float first = 0f, after = 0f;
                while (Time.time - t0 < 32f)
                {
                    yield return null;
                    float t = Time.time - t0;
                    if (!gone && t > 1.2f) { Hold(rival, rb, Mathf.Repeat(ps + away, total), 2f); ts.DebugRefind(); gone = true; }
                    if (!ts.PoolDriven(A)) break;
                    if (!p.Now.TryGetValue(A, out var now) || now.t < Time.time - 0.05f) continue;
                    int b = Mathf.Min(13, (int)(t / 2.5f)); binTilt[b] = Mathf.Max(binTilt[b], now.tilt); binHigh[b] = Mathf.Max(binHigh[b], now.high); binSpin[b] = Mathf.Max(binSpin[b], now.spin); binD[b] = now.dist;
                    first = Mathf.Max(first, now.tilt); if (t > 1.5f) after = Mathf.Max(after, now.tilt);
                }
                probe = null;
                TrafficWheelCheck.Line($"  ({(turn == 0 ? "a0) the same drive, nobody touches it" : turn == 1 ? "a) brushed from behind by a rival, 4 m/s faster" : "a2) pushed in the rear flank by a rival, 5 m/s")}: {ts.PoolCar(A).name}, {ts.SoftKnockLog.Count - knocks} knocks {(ts.SoftKnockLog.Count > knocks ? "(" + ts.SoftKnockLog[ts.SoftKnockLog.Count - 1] + ")" : "")}, {(ts.WreckLog.Count > wrecks ? "WRECKED: " + ts.WreckLog[ts.WreckLog.Count - 1] : "drives on")}");
                TrafficWheelCheck.Line("     seconds after | metres from the camera | tilt to the road deg | highest wheel cm | spin rad/s  (the most in each 2.5 s)");
                for (int b = 0; b < 13; b++) if (binD[b] > 0f) TrafficWheelCheck.Line($"     {D(b * 2.5f)}-{D(b * 2.5f + 2.5f)} | {binD[b]:0} | {D(binTilt[b])} | {D(binHigh[b] * 100f)} | {D(binSpin[b], "0.00")}");
                if (turn > 0 && ts.WreckLog.Count == wrecks) TrafficWheelCheck.Check(after < 1.5f, "touched, it stands on four wheels again within a second and a half and stays there", D(after) + " deg after, " + D(first) + " deg at the most");
                if (!string.IsNullOrEmpty(TrafficWheelCheck.outDir)) File.WriteAllText(Path.Combine(TrafficWheelCheck.outDir, id + (stance ? "_new" : "_old") + (turn == 0 ? "_a0.csv" : turn == 1 ? "_a.csv" : "_a2.csv")), p.Rows);
            }

            // (b)
            int bend = Bend(path); float bs = bend * path.spacing;
            Hold(player, pb, Mathf.Repeat(bs - 200f, total), 2f); Hold(rival, rb, Mathf.Repeat(bs + away, total), 2f);
            if (!onlyHits) foreach (int j in kinds)
            {
                ts.DebugAlone(j, bs + 90f, -1); yield return null;
                probe = new TrafficWheelProbe(); var p = probe; float t0 = Time.time, tilt = 0f, spin = 0f, high = 0f, spinEnd = 0f; int wrecks = ts.WreckLog.Count;
                while (Time.time - t0 < 14f && ts.PoolDriven(j))
                {
                    yield return null;
                    if (!p.Now.TryGetValue(j, out var now)) continue;
                    tilt = Mathf.Max(tilt, now.tilt); spin = Mathf.Max(spin, now.spin); high = Mathf.Max(high, now.high); spinEnd = now.spin;
                }
                probe = null;
                TrafficWheelCheck.Line($"  (b) not touched, through the steepest banked bend (waypoint {bend}, bank {(path.HasBank ? D(path.CrossSlopeRight(bend, 1.5f) * 100f) : "0")} %, climb {D(path.GetTangent(bend).y * 100f)} %): {ts.PoolCar(j).name}: tilt to the road up to {D(tilt)} deg, highest wheel {D(high * 100f)} cm, spin up to {D(spin, "0.000")}, at the end {D(spinEnd, "0.000")} rad/s{(ts.WreckLog.Count > wrecks ? ", WRECKED: " + ts.WreckLog[ts.WreckLog.Count - 1] : "")}");
            }

            // (c) the same hits from the same places for the old body and the new one
            Hold(player, pb, ps, 2f);
            (string name, bool him, float along, float side, float faster, float turn)[] hits =
            {
                ("from behind by a rival, 20 m/s faster", false, -5.6f, 0.5f, 20f, 0f), ("from behind by a rival, 30 m/s faster", false, -6f, 0.5f, 30f, 0f),
                ("in the flank by a rival, 20 m/s", false, 0.4f, 4.2f, 20f, 90f), ("in the rear flank by a rival, 30 m/s", false, -1.4f, 4.4f, 30f, 90f),
                ("from behind by the PLAYER, 20 m/s faster", true, -7f, 0.9f, 20f, 0f), ("from behind by the PLAYER, 30 m/s faster", true, -6f, 0.5f, 30f, 0f),
                ("head-on by the PLAYER, 20 m/s", true, 12f, 0.6f, 20f, 180f),
            };
            int wrecked = 0;
            for (int kind = 0; kind < hits.Length; kind++)
            {
                var h = hits[kind];
                Hold(rival, rb, Mathf.Repeat(ps + away, total), 2f); Hold(player, pb, ps, 2f);
                ts.DebugAlone(A, ps + 160f, -1);
                for (int k = 0; k < 50; k++) yield return new WaitForFixedUpdate();
                var body = ts.PoolCar(A).GetComponent<Rigidbody>(); int wrecks = ts.WreckLog.Count, soft = ts.SoftKnockLog.Count;
                Throw(h.him ? player : rival, h.him ? pb : rb, body, h.along, h.side, h.faster, h.turn);
                Vector3 from = body.position; Quaternion q = body.rotation; float yaw = 0f, tilt = 0f, spinMost = 0f, knock = 0f, t0 = Time.time, rest = -1f, first = -1f;
                while (Time.time - t0 < 12f)
                {
                    yield return new WaitForFixedUpdate();
                    if (!ts.PoolOn(A)) break;   // driven on and out of the traffic's stretch of road
                    if (ts.DebugServo(body, out var cmd, out _, out _, out bool isWreck, out _, out _, out _, out _) && !isWreck)
                    { float kn = (body.linearVelocity - cmd).magnitude; if (kn > 1f && first < 0f) first = Time.time - t0; knock = Mathf.Max(knock, kn); }
                    float dy = Mathf.DeltaAngle(q.eulerAngles.y, body.rotation.eulerAngles.y); q = body.rotation; yaw += dy;
                    tilt = Mathf.Max(tilt, Vector3.Angle(body.rotation * Vector3.up, Vector3.up)); spinMost = Mathf.Max(spinMost, body.angularVelocity.magnitude);
                    if (ts.WreckLog.Count > wrecks && body.linearVelocity.magnitude < 0.15f && body.angularVelocity.magnitude < 0.1f) { rest = Time.time - t0; break; }
                }
                bool wreck = ts.WreckLog.Count > wrecks; if (wreck) wrecked++;
                TrafficWheelCheck.Line($"  (c{kind + 1}) hit {h.name}: {(wreck ? "a WRECK" : "drives on")}, first blow after {D(first, "0.00")} s, strongest in one step {D(knock)} m/s, {ts.SoftKnockLog.Count - soft} light knocks; turned {D(yaw, "0")} deg, spin up to {D(spinMost)} rad/s, leaned up to {D(tilt, "0")} deg, {D((body.position - from).magnitude, "0")} m from there {(rest >= 0f ? "at rest after " + D(rest) + " s" : ts.PoolOn(A) ? "after 12 s, " + D(body.linearVelocity.magnitude) + " m/s" : "gone from the road")}");
            }
            TrafficWheelCheck.Check(wrecked >= 4, "cars that are really hit become wrecks (at least 4 of the 7 hits)", wrecked + " of " + hits.Length);
            pb.constraints = RigidbodyConstraints.FreezeAll;
            ts.DebugAlone(-1, 0f, 1);
            Time.captureDeltaTime = 0f;
        }

        /// <summary>A racer set down beside or behind a traffic car (metres along its heading and to its right), pointing
        /// <paramref name="turn"/> degrees off it (90: at its flank, 180: coming at it, at that speed), at the traffic car's own speed plus so much (from the side: so much, plus its speed along).</summary>
        static void Throw(CarController c, Rigidbody b, Rigidbody at, float along, float side, float faster, float turn)
        {
            b.constraints = RigidbodyConstraints.None;
            Vector3 f = at.rotation * Vector3.forward; f.y = 0f; f.Normalize(); var r = new Vector3(f.z, 0f, -f.x);
            Vector3 p = at.position + f * along + r * side;
            if (Physics.Raycast(p + Vector3.up * 3f, Vector3.down, out var h, 8f, 1 << 8 | 1, QueryTriggerInteraction.Ignore)) p.y = h.point.y;
            c.TeleportTo(p + Vector3.up * 0.45f, Quaternion.LookRotation(turn == 0f ? f : turn == 180f ? -f : -r, Vector3.up));
            Vector3 v = at.linearVelocity;
            b.linearVelocity = turn == 0f ? f * (Vector3.Dot(v, f) + faster) : turn == 180f ? -f * faster : v - r * faster;
        }

        /// <summary>One car on the stage's steepest banked bend, the clock held, as PC138B stood it and as it stands now.</summary>
        IEnumerator Pictures(string id, TrafficSystem ts, TrackPath path, string dir)
        {
            int at = Bend(path);
            if (at < 0) yield break;
            int car = -1; for (int j = 0; j < ts.PoolCount; j++) if (ts.PoolDriven(j)) { car = j; break; }
            if (car < 0) yield break;
            Time.timeScale = 0f;
            var go = new GameObject("TwcCam"); var cam = go.AddComponent<Camera>(); var main = Camera.main;
            if (main != null) cam.CopyFrom(main); cam.depth = -50; cam.fieldOfView = 34f; cam.nearClipPlane = 0.1f;
            var rt = new RenderTexture(1920, 1080, 24); cam.targetTexture = rt;
            foreach (bool on in new[] { false, true })
            {
                TrafficStance.On = on; ts.DebugStandAt(car, at * path.spacing);
                var c = ts.PoolCar(car);
                Vector3 f = c.forward; f.y = 0f; f.Normalize(); var r = new Vector3(f.z, 0f, -f.x);
                Vector3 from = c.position - f * 7.5f + r * 1.2f; if (Physics.Raycast(from + Vector3.up * 3f, Vector3.down, out var h, 8f, 1 << 8 | 1)) from = h.point;
                cam.transform.position = from + Vector3.up * 0.7f; cam.transform.LookAt(c.position + Vector3.up * 0.45f);
                for (int k = 0; k < 12; k++) yield return null;
                cam.Render();
                var was = RenderTexture.active; RenderTexture.active = rt; var t = new Texture2D(1920, 1080, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); t.Apply(); RenderTexture.active = was;
                File.WriteAllBytes(Path.Combine(dir, id + (on ? "_2_new.png" : "_1_old.png")), t.EncodeToPNG()); Destroy(t);
            }
            TrafficWheelCheck.Line($"  pictures: {id}_1_old.png and {id}_2_new.png, waypoint {at}, bank {(path.HasBank ? path.CrossSlopeRight(at, 1.5f) * 100f : 0f):0.0} %, climb {path.GetTangent(at).y * 100f:0.0} %");
            Destroy(go); Time.timeScale = 1f; TrafficStance.On = true;
        }
    }
}
