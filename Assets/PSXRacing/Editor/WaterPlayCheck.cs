using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE WATER, DRIVEN (water3-1221). The shared water physics (WaterBodies, LAB waterphys) in play mode with the
    /// real player car on its own pedals, the stage's rivals under their own drivers and traffic on the road, silent:
    ///   LAKE LURE     into the lake from beside the road; through a ford of the Rocky Broad on the throttle; parked in
    ///                 its current with the brake on; a rival into the lake (is it back in the race, does it block,
    ///                 does it blow up); a traffic car knocked into the lake
    ///   EMERALD ISLE  off the beach into the sea; along the wash with two wheels wet
    /// Every spot comes from the registered water surfaces and the ground's colliders, never from a typed coordinate.
    /// THE CHECK THAT WAS MISSING (water-1221's run said ALL HOLD with a dry car): every drive must first prove that
    /// the car was in the water - how deep, for how long - and a spot that is not found is a failure.
    /// Each drive prints a line every half second: what the car did, not only a verdict.
    /// With graphics on, frames from the game's own chase camera at the moments that matter: Screenshots\waterplay\.
    ///
    /// Env: PSX_WATERPHYS=1 (the row held on), PSX_WATERPLAY=lure,beach (none: no play mode), PSX_WATERPLAY_STEPS (scenes
    /// built and edit-mode frames taken first, in order; see Run). Writes PSXRacing_water_play_check.txt.
    /// -executeMethod PSXRacing.EditorTools.WaterPlayCheck.Run (no -quit: it exits itself).
    /// </summary>
    public static class WaterPlayCheck
    {
        internal static StringBuilder log = new StringBuilder();
        internal static int failures;
        internal static void Check(bool ok, string what) { if (!ok) failures++; log.AppendLine("  " + (ok ? "ok   " : "FAIL ") + what); Save(); }
        internal static void Note(string s) { log.AppendLine("  " + s); Save(); }

        internal static string Env(string n, string d) { var s = System.Environment.GetEnvironmentVariable(n); return string.IsNullOrEmpty(s) ? d : s; }

        static void Save()
        {
            // every line at once: a run that dies still says how far it came
            try { File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_water_play_check.txt"), log.ToString()); } catch (IOException) { }
        }

        public static void Run()
        {
            log.Clear(); failures = 0;
            log.AppendLine("WATER PLAY CHECK " + System.DateTime.Now.ToString("MM-dd HH:mm") + ", graphics " + SystemInfo.graphicsDeviceType + ", PSX_WATERPHYS=" + Env("PSX_WATERPHYS", "unset"));
            // the steps before play, in order: "build:EmeraldIsle:PSX_BEACH_SHORE=0;shots:w3beach:PSX_W3_TAG=old;build:EmeraldIsle:..."
            foreach (var step in Env("PSX_WATERPLAY_STEPS", "").Split(';'))
            {
                var part = step.Trim().Split(':');
                if (part.Length < 2) continue;
                if (part.Length > 2)
                    foreach (var kv in part[2].Split(',')) { int eq = kv.IndexOf('='); if (eq > 0) System.Environment.SetEnvironmentVariable(kv.Substring(0, eq), kv.Substring(eq + 1)); }
                var clock = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    if (part[0] == "build")
                    {
                        TrackCatalog.TrackDef def = null;
                        foreach (var d in TrackCatalog.Scened) if (d.id == part[1]) def = d;
                        string p = def != null ? PSXRacingBuilder.BuildOneForLab(def) : null;
                        if (p != null) File.Copy(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_lab_build_log.txt"),
                                                 Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_lab_build_log_" + part[1] + ".txt"), true);
                        Note($"scene built: {p ?? "NONE for " + part[1]} ({(part.Length > 2 ? part[2] : "as it ships")}) in {clock.Elapsed.TotalSeconds:0} s");
                    }
                    else if (part[0] == "shots")
                    {
                        System.Environment.SetEnvironmentVariable("PSX_WATERSHOT_SETS", part[1]);
                        System.Environment.SetEnvironmentVariable("PSX_WATERSHOT_KEEP", "1");
                        WaterShots.Run();
                        Note($"frames: {part[1]} ({(part.Length > 2 ? part[2] : "")}) in {clock.Elapsed.TotalSeconds:0} s");
                    }
                }
                catch (System.Exception e) { Check(false, step + " THREW " + e.Message); Debug.LogException(e); }
            }
            string parts = Env("PSX_WATERPLAY", "lure,beach");
            if (parts == "none") { Finish(); EditorApplication.Exit(failures == 0 ? 0 : 1); return; }
            string first = parts.StartsWith("beach") ? "EmeraldIsle" : "LakeLure";
            string scenePath = "Assets/PSXRacing/Scenes/" + first + ".unity";
            if (!File.Exists(scenePath)) { Check(false, scenePath + " is built"); Finish(); EditorApplication.Exit(1); return; }
            EditorSceneManager.OpenScene(scenePath);
            // a scene built before WaterSurface has none on its lake and river: built now, as the builder does
            int n = 0, had = 0;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>())
            {
                var m = r.sharedMaterial;
                if (m == null || m.shader == null || m.shader.name != WaterLook.ShaderName) continue;
                if (r.GetComponent<WaterSurface>() != null) { had++; continue; }
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable || r.name == "Sea") continue;
                r.gameObject.AddComponent<WaterSurface>().Build(mf.sharedMesh, r.transform.localToWorldMatrix, m.name.Contains("River") ? 3f : 4f);
                n++;
            }
            Note($"{first}: {had} water surfaces in the scene, {n} built before play");
            Handoff(first);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }

        internal static void Handoff(string id)
        {
            RaceHandoff.ClearAll();
            RaceHandoff.TrackIndex = TrackCatalog.IndexOf(id);
            RaceHandoff.TimeOfDayIndex = TimeOfDay.Noon;
            RaceHandoff.Solo = false;
            RaceHandoff.TrafficLevel = TrafficLevels.Medium;
        }

        static void OnState(PlayModeStateChange st)
        {
            if (st != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            new GameObject("WaterPlayCheckRunner").AddComponent<WaterPlayCheckRunner>();
        }

        internal static void Finish()
        {
            log.AppendLine(failures == 0 ? "WATER PLAY CHECK: ALL HOLD." : failures + " FAILURE(S).");
            Save();
            Debug.Log("[WaterPlay]\n" + log);
        }
    }

    public class WaterPlayCheckRunner : MonoBehaviour
    {
        const float WallClockLimitS = 1500f;
        float wallStart;

        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            AudioListener.volume = 0f;
            wallStart = Time.realtimeSinceStartup;
            // stepped by hand: one drive that throws ends that drive, not the run
            var stack = new Stack<IEnumerator>();
            stack.Push(Body());
            while (stack.Count > 0)
            {
                object cur = null; bool more;
                try { more = stack.Peek().MoveNext(); if (more) cur = stack.Peek().Current; }
                catch (System.Exception e)
                {
                    WaterPlayCheck.Check(false, "THREW " + e.GetType().Name + ": " + e.Message);
                    Debug.LogException(e);
                    rec = null; stack.Pop(); continue;
                }
                if (Time.realtimeSinceStartup - wallStart > WallClockLimitS) { WaterPlayCheck.Check(false, "the run took over " + WallClockLimitS + " s: stopped"); break; }
                if (!more) { stack.Pop(); continue; }
                if (cur is IEnumerator inner) { stack.Push(inner); continue; }
                yield return cur;
            }
            Time.captureDeltaTime = 0f;
            WaterPlayCheck.Finish();
            EditorApplication.Exit(WaterPlayCheck.failures == 0 ? 0 : 1);
        }

        IEnumerator Body()
        {
            Time.captureDeltaTime = 1f / 30f;   // the readbacks take real time; the game's clock does not follow them
            string parts = WaterPlayCheck.Env("PSX_WATERPLAY", "lure,beach");
            foreach (var part in parts.Split(','))
            {
                if (part.Trim() == "lure") yield return Lure();
                else if (part.Trim() == "beach") yield return Beach();
            }
        }

        // ------------------------------------------------------------------ the world, read
        static CarController Player()
        {
            foreach (var c in FindObjectsByType<CarController>()) if (c.GetComponent<PlayerCarInput>() != null) return c;
            return null;
        }

        static readonly RaycastHit[] hits = new RaycastHit[32];
        static readonly Collider[] cols = new Collider[32];

        /// <summary>The highest standing surface under (x, fromY, z), cars and loose bodies ignored.</summary>
        static bool Ground(float x, float fromY, float z, float reach, out float y)
        {
            y = float.NegativeInfinity;
            int n = Physics.RaycastNonAlloc(new Vector3(x, fromY, z), Vector3.down, hits, reach, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (hits[i].collider.attachedRigidbody == null && hits[i].point.y > y) y = hits[i].point.y;
            return !float.IsNegativeInfinity(y);
        }

        /// <summary>Anything solid (not a car) in a car-sized box over the ground there?</summary>
        static bool Solid(Vector3 on, Vector3 dir, float halfLen = 1.2f)
        {
            int n = Physics.OverlapBoxNonAlloc(on + Vector3.up * 1.15f, new Vector3(0.95f, 0.5f, halfLen), cols, Quaternion.LookRotation(dir, Vector3.up), ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (cols[i].attachedRigidbody == null) return true;
            return false;
        }

        /// <summary>A run a car can take from <paramref name="a"/>: ground under every 2 m of it that falls and rises no
        /// faster than a car rolls, and nothing solid in the way.</summary>
        static bool ClearRun(Vector3 a, Vector3 dir, float len, out float drop)
        {
            drop = 0f;
            if (!Ground(a.x, a.y + 3f, a.z, 8f, out float y)) return false;
            float y0 = y;
            for (float m = 0f; m <= len; m += 2f)
            {
                Vector3 p = a + dir * m;
                if (!Ground(p.x, y + 3f, p.z, 9f, out float g)) return false;
                if (g - y > 0.8f || y - g > 1.8f) return false;
                y = g; p.y = g;
                if (Solid(p, dir)) return false;
            }
            drop = y0 - y;
            return true;
        }

        struct Spot { public bool ok; public Vector3 at, dir; public string what; public float score; }

        // ------------------------------------------------------------------ Lake Lure
        IEnumerator WaitForRace()
        {
            float t = 0f;
            while (!DriveSession.Live && t < 25f) { t += Time.deltaTime; yield return null; }
            WaterPlayCheck.Check(DriveSession.Live, $"the race is under way ({t:0.0} s of countdown)");
        }

        IEnumerator Lure()
        {
            yield return WaitForRace();
            var car = Player();
            WaterPlayCheck.Check(car != null, "LAKE LURE: a player car");
            if (car == null) yield break;
            var path = FindAnyObjectByType<TrackPath>();
            var ais = new List<CarController>();
            foreach (var c in FindObjectsByType<CarController>()) if (c != car && c.GetComponent<AIDriver>() != null) ais.Add(c);
            ArmLedger(car);
            int dead = 0; foreach (var s in WaterBodies.All) if (s == null) dead++;
            var ts = TrafficSystem.Instance;
            WaterPlayCheck.Note($"rivals {ais.Count}, traffic {(ts != null ? ts.Obstacles.Count + " cars near, level " + RaceHandoff.TrafficLevel : "none on this stage")}; water surfaces {WaterBodies.Count} ({dead} dead); physics {(WaterBodies.PhysicsOn ? "ON" : "OFF")}; damage ledger {(LedgerOf(car) != null ? (LedgerOf(car).Acts ? "acts" : "census") : "none")}");
            WaterPlayCheck.Check(WaterBodies.PhysicsOn && dead == 0, "the water physics is on and its surfaces are alive");

            var lake = LakeSpot(path);
            Spot ford = default, current = default;
            RiverSpots(ref ford, ref current);
            WaterPlayCheck.Check(lake.ok, "a run into the lake from beside the road: " + (lake.ok ? lake.what : "NONE FOUND"));
            WaterPlayCheck.Check(ford.ok, "a ford of the Rocky Broad a car can reach: " + (ford.ok ? ford.what : "NONE FOUND"));
            WaterPlayCheck.Check(current.ok, "a stand in the Rocky Broad's current: " + (current.ok ? current.what : "NONE FOUND"));

            if (lake.ok)
            {
                yield return Drive(car, "lake60", "PLAYER into Lake Lure at 60 km/h, throttle down", lake.at, lake.dir, 60f / 3.6f, 1f, false, 9f, 0.5f, 1, true);
                yield return Drive(car, "lake120", "PLAYER into Lake Lure again at 120 km/h", lake.at, lake.dir, 120f / 3.6f, 1f, false, 7f, 0.5f, 0, true);
            }
            if (ford.ok)
            {
                yield return Drive(car, "ford40", "PLAYER across the ford at 40 km/h, throttle down", ford.at, ford.dir, 40f / 3.6f, 1f, false, 7f, 0.05f, -1, true);
                yield return Drive(car, "ford80", "PLAYER across the ford at 80 km/h, throttle down", ford.at, ford.dir, 80f / 3.6f, 1f, false, 5f, 0.05f, -1, false);
            }
            if (current.ok) yield return Drive(car, "current", "PLAYER parked in the current, brake on", current.at, current.dir, 0f, 0f, true, 9f, 0.2f, -1, true);
            if (lake.ok && ais.Count > 0) yield return Rival(ais, lake, path);
            if (lake.ok && ts != null) yield return KnockedTraffic(ts, lake, path);
        }

        static Spot LakeSpot(TrackPath path)
        {
            var best = new Spot { score = 1e9f };
            int still = 0, deep = 0, tried = 0;
            for (int i = 4; i < path.Count - 4; i += 3)
            {
                Vector3 p = path.GetPoint(i);
                Vector3 f = path.GetTangent(i); f.y = 0f; f.Normalize();
                foreach (float side in new[] { 1f, -1f })
                {
                    Vector3 r = Vector3.Cross(Vector3.up, f) * side;
                    for (float m = 8f; m <= 130f && m < best.score; m += 3f)
                    {
                        Vector3 q = p + r * m;
                        if (!WaterBodies.SurfaceAt(q, out float wy, out Vector2 fl) || fl.sqrMagnitude > 0.01f || wy > p.y) continue;
                        still++;
                        if (!Ground(q.x, wy + 1f, q.z, 12f, out float gy) || wy - gy < 1.5f) continue;
                        deep++; tried++;
                        // from beside the road, else from the last dry 26 m of bank before the water
                        float edge = path.roadWidth * 0.5f + 1.5f;
                        foreach (float from in new[] { edge, Mathf.Max(edge, m - 34f) })
                        {
                            Vector3 a = p + r * from;
                            if (!Ground(a.x, p.y + 4f, a.z, 40f, out float ay)) continue;
                            a.y = ay;
                            if (WaterBodies.SurfaceAt(a, out float awy) && awy > ay) continue;
                            if (!ClearRun(a, r, m - from + 4f, out float drop)) continue;
                            float score = m + (from > edge ? 40f : 0f);
                            if (score < best.score)
                                best = new Spot { ok = true, at = a, dir = r, score = score, what = $"station {i} ({side:+0;-0}), starts {from:0} m from the centreline, water {wy - gy:0.0} m deep at {m:0} m, {drop:0.0} m down" };
                            break;
                        }
                        break;   // the first deep water on this side is the one a car reaches
                    }
                }
            }
            if (!best.ok) WaterPlayCheck.Note($"  (lake search: {still} still-water samples, {deep} over 1.5 m deep, {tried} runs tried)");
            return best;
        }

        static void RiverSpots(ref Spot ford, ref Spot current)
        {
            ford.score = 1e9f; current.score = 1e9f;
            int cells = 0, shallow = 0, strong = 0;
            foreach (var s in WaterBodies.All)
            {
                if (s == null || s.flow == null) continue;
                for (int k = 0; k < s.cols * s.rows; k += 5)
                {
                    float x = s.ox + (k % s.cols + 0.5f) * s.cell, z = s.oz + (k / s.cols + 0.5f) * s.cell;
                    if (!s.Sample(x, z, out float wy, out Vector2 fl) || fl.magnitude < 0.3f) continue;
                    if (!Ground(x, wy + 1.2f, z, 6f, out float gy)) continue;
                    cells++;
                    float d = wy - gy;
                    Vector3 down = new Vector3(fl.x, 0f, fl.y).normalized;
                    if (d > 0.18f && d < 0.55f && Mathf.Abs(d - 0.32f) < ford.score)
                    {
                        shallow++;
                        Vector3 across = Vector3.Cross(Vector3.up, down);
                        foreach (float side in new[] { 1f, -1f })
                        {
                            Vector3 a = new Vector3(x, gy, z) - across * (side * 14f);
                            if (!Ground(a.x, gy + 8f, a.z, 14f, out float ay)) continue;
                            a.y = ay;
                            if (!ClearRun(a, across * side, 26f, out _)) continue;
                            ford = new Spot { ok = true, at = a, dir = across * side, score = Mathf.Abs(d - 0.32f), what = $"({x:0}, {z:0}), {d:0.00} m deep, runs {fl.magnitude:0.0} m/s across the car" };
                            break;
                        }
                    }
                    if (d > 0.5f && d < 1.0f && fl.magnitude > 1.0f && -fl.magnitude < current.score)
                    {
                        strong++;
                        Vector3 on = new Vector3(x, gy, z);
                        Vector3 side = Vector3.Cross(Vector3.up, down);
                        if (Solid(on, side, 2.4f)) continue;   // parked broadside: what the current has most of
                        current = new Spot { ok = true, at = on, dir = side, score = -fl.magnitude, what = $"({x:0}, {z:0}), {d:0.00} m deep, runs {fl.magnitude:0.0} m/s against its side" };
                    }
                }
            }
            if (!ford.ok || !current.ok) WaterPlayCheck.Note($"  (river search: {cells} running cells, {shallow} ford-deep, {strong} strong and deep)");
        }

        // ------------------------------------------------------------------ Emerald Isle
        IEnumerator Beach()
        {
            const string scene = "Assets/PSXRacing/Scenes/EmeraldIsle.unity";
            if (!File.Exists(scene)) { WaterPlayCheck.Check(false, scene + " is built"); yield break; }
            if (SceneManager.GetActiveScene().name != "EmeraldIsle")
            {
                WaterPlayCheck.Handoff("EmeraldIsle");
                var op = EditorSceneManager.LoadSceneAsyncInPlayMode(scene, new LoadSceneParameters(LoadSceneMode.Single));
                while (op != null && !op.isDone) yield return null;
                yield return null;
            }
            yield return WaitForRace();
            var car = Player();
            WaterPlayCheck.Check(car != null, "EMERALD ISLE: a player car");
            if (car == null) yield break;
            var path = FindAnyObjectByType<TrackPath>();
            WaterPlayCheck.Note($"water surfaces {WaterBodies.Count}; physics {(WaterBodies.PhysicsOn ? "ON" : "OFF")}; sea at y {(car.GetComponent<StuckRecovery>() != null ? car.GetComponent<StuckRecovery>().SeaY : float.NaN):0.00}");
            ArmLedger(car);
            // THE BEACH: south of the road, the first water that stays water; where the run to it is clearest
            Spot sea = new Spot { score = 1e9f };
            for (int i = 10; i < path.Count - 10; i += 8)
            {
                Vector3 p = path.GetPoint(i);
                float edge = -1f, wy = 0f;
                for (float m = 40f; m < 700f; m += 4f)
                {
                    Vector3 q = p + Vector3.back * m;
                    if (!WaterBodies.SurfaceAt(q, out wy) || !Ground(q.x, wy + 12f, q.z, 24f, out float gy)) continue;
                    if (gy < wy - 0.02f) { edge = m; break; }
                }
                if (edge < 0f || edge >= sea.score) continue;
                Vector3 a = p + Vector3.back * (edge - 26f);
                if (!Ground(a.x, wy + 14f, a.z, 24f, out float ay)) continue;
                a.y = ay;
                if (!ClearRun(a, Vector3.back, 40f, out float drop)) continue;
                sea = new Spot { ok = true, at = a, dir = Vector3.back, score = edge, what = $"station {i}, the water {edge:0} m south of the road; the run starts 26 m up the beach, {drop:0.0} m down over 40 m" };
            }
            WaterPlayCheck.Check(sea.ok, "a run down the beach into the sea: " + (sea.ok ? sea.what : "NONE FOUND"));
            if (!sea.ok) yield break;
            {
                // the beach's own profile, along the run: what the car and the surf stand on
                var sb = new StringBuilder("beach profile (m from the start: ground over the sea):");
                for (float m = 0f; m <= 90f; m += 6f)
                {
                    Vector3 q = sea.at + sea.dir * m;
                    if (WaterBodies.SurfaceAt(q, out float wy) && Ground(q.x, wy + 12f, q.z, 24f, out float gy)) sb.Append($" {m:0}:{gy - wy:+0.00;-0.00}");
                }
                WaterPlayCheck.Note(sb.ToString());
            }
            yield return Drive(car, "sea60", "PLAYER off the beach into the sea at 60 km/h, throttle down", sea.at, sea.dir, 60f / 3.6f, 1f, false, 9f, 0.4f, 1, true);
            yield return Drive(car, "sea110", "PLAYER off the beach into the sea again at 110 km/h", sea.at, sea.dir, 110f / 3.6f, 1f, false, 7f, 0.4f, 0, true);
            // ALONG THE WASH: two wheels in a hand's depth of water
            {
                Vector3 along = Vector3.right; bool found = false; Vector3 at = default; float wash = 0f;
                for (float m = 0f; m < 60f && !found; m += 0.5f)
                {
                    Vector3 q = sea.at + sea.dir * m;
                    if (!WaterBodies.SurfaceAt(q, out float wy) || !Ground(q.x, wy + 12f, q.z, 24f, out float gy)) continue;
                    if (wy - gy > 0.10f) { at = new Vector3(q.x, gy, q.z); wash = wy - gy; found = true; }
                }
                if (found) yield return Drive(car, "wash", $"PLAYER along the wash at 70 km/h ({wash:0.00} m of water under it)", at - along * 30f, along, 70f / 3.6f, 1f, false, 5f, 0.02f, -1, true);
                else WaterPlayCheck.Check(false, "a hand's depth of water along the beach: NONE FOUND");
            }
        }

        // ------------------------------------------------------------------ one drive
        sealed class Rec
        {
            public CarController car; public Rigidbody rb; public float mass;
            public float t, peakWaterG, peakWetG, peakYaw, maxWheel, maxBody, wetFor, firstWet = -1f, topOverWater = float.NegativeInfinity, peakUp, minUp = 1f, lowestV = 1e9f;
            public bool finite = true; public int jumps; public float next;
            public Vector3 v0, p0, p1; public bool started;
            public readonly StringBuilder lines = new StringBuilder();
        }
        Rec rec;

        void FixedUpdate()
        {
            var k = rec;
            if (k == null || k.rb == null) return;
            float dt = Time.fixedDeltaTime;
            Vector3 v = k.rb.linearVelocity, p = k.rb.position;
            if (!k.started) { k.started = true; k.v0 = v; k.p1 = p; return; }
            k.t += dt;
            var r = WaterBodies.LastFor(k.car);
            bool wet = Mathf.Max(r.wheelDepth, r.bodyDepth) > 0.02f;
            if (wet && k.firstWet < 0f) k.firstWet = k.t;
            if (wet) k.wetFor += dt;
            k.maxWheel = Mathf.Max(k.maxWheel, r.wheelDepth); k.maxBody = Mathf.Max(k.maxBody, r.bodyDepth);
            float wg = r.dragN / (k.mass * 9.81f);
            k.peakWaterG = Mathf.Max(k.peakWaterG, wg);
            bool jump = (p - k.p1).magnitude > 8f;
            if (jump) k.jumps++;
            float g = (v - k.v0).magnitude / dt / 9.81f;
            if (!jump && k.firstWet >= 0f) { k.peakWetG = Mathf.Max(k.peakWetG, g); k.peakYaw = Mathf.Max(k.peakYaw, Mathf.Abs(k.rb.angularVelocity.y) * Mathf.Rad2Deg); k.peakUp = Mathf.Max(k.peakUp, v.y); }
            if (k.jumps == 0) k.minUp = Mathf.Min(k.minUp, k.car.transform.up.y);
            if (k.firstWet >= 0f && k.jumps == 0 && WaterBodies.SurfaceAt(p, out float wy)) k.topOverWater = Mathf.Max(k.topOverWater, p.y - wy);
            if (float.IsNaN(p.x + p.y + p.z) || float.IsInfinity(p.x + p.y + p.z)) k.finite = false;
            if (k.jumps == 0 && k.firstWet >= 0f) k.lowestV = Mathf.Min(k.lowestV, v.magnitude);
            if (k.t >= k.next)
            {
                k.next += 0.5f;
                k.lines.AppendLine($"      {k.t:0.0} s  {v.magnitude * 3.6f,5:0} km/h  wheels {r.wheelDepth:0.00} body {r.bodyDepth:0.00} m under  water {wg:0.00} g  lift {r.liftN / (k.mass * 9.81f):0.00}  up {v.y:+0.0;-0.0} m/s  yaw {k.rb.angularVelocity.y * Mathf.Rad2Deg:0} deg/s  tilt {k.car.transform.up.y:0.00}{(k.jumps > 0 ? "  (back on the road)" : "")}");
            }
            k.v0 = v; k.p1 = p;
        }

        /// <summary>A ledger that acts, as an arcade race with FULL damage arms it (ArcadeDamage.Arm), so the flooding rule runs.</summary>
        static void ArmLedger(CarController car)
        {
            var resp = car.GetComponent<CollisionResponder>();
            if (resp == null || resp.Damage != null && resp.Damage.Acts) return;
            resp.Damage = new DamageLedger(car, resp, false, 1221) { LiveFx = true };
        }

        static DamageLedger LedgerOf(CarController car)
        {
            var resp = car != null ? car.GetComponent<CollisionResponder>() : null;
            return resp != null ? resp.Damage : null;
        }

        static int CountWater(DamageLedger L)
        {
            if (L == null) return 0;
            int n = 0; foreach (var i in L.incidents) if (i.kind == DamageModel.KWater) n++;
            return n;
        }

        /// <summary><paramref name="incidents"/>: water incidents this drive must add (-1: at most one, it depends how deep).</summary>
        IEnumerator Drive(CarController car, string id, string what, Vector3 at, Vector3 dir, float v, float throttle, bool brake, float seconds, float needDepth, int incidents, bool pictures)
        {
            var input = car.GetComponent<PlayerCarInput>();
            var stuck = car.GetComponent<StuckRecovery>();
            if (input != null) input.enabled = false;    // no hands on the pad: the pedals below
            Ground(at.x, at.y + 3f, at.z, 10f, out float gy);
            var pos = new Vector3(at.x, gy + 0.45f, at.z);
            Vector3 up = Vector3.up;
            if (Ground(at.x + dir.x * 2f, at.y + 4f, at.z + dir.z * 2f, 12f, out float gy2)) up = Vector3.Cross(new Vector3(dir.x * 2f, gy2 - gy, dir.z * 2f), Vector3.Cross(Vector3.up, dir)).normalized;
            if (up.y < 0f) up = -up;
            var rot = Quaternion.LookRotation(Vector3.ProjectOnPlane(dir, up), up);
            var temp = car.GetComponent<EngineTemp>();
            int before = CountWater(LedgerOf(car));
            car.throttleInput = 0f; car.brakeInput = 1f; car.steerInput = 0f; car.handbrakeInput = false;
            car.TeleportTo(pos, rot);
            for (int i = 0; i < 20; i++) { car.throttleInput = 0f; car.brakeInput = 1f; yield return null; }   // it settles on its springs
            car.TeleportTo(car.Body.position, rot);
            car.Body.linearVelocity = (rot * Vector3.forward) * v; car.Body.angularVelocity = Vector3.zero;
            Vector3 from = car.Body.position;
            var k = new Rec { car = car, rb = car.Body, mass = car.Body.mass };
            rec = k;
            string prompt = null; bool shotWet = false, shotIn = false;
            float t = 0f; int respawnAt = -1;
            while (t < seconds)
            {
                car.throttleInput = throttle; car.brakeInput = brake ? 1f : 0f; car.steerInput = 0f; car.handbrakeInput = brake;
                yield return null;
                t += Time.deltaTime;
                if (stuck != null && !string.IsNullOrEmpty(stuck.Prompt)) prompt = stuck.Prompt;
                if (pictures && !shotWet && k.firstWet >= 0f) { shotWet = true; Png("play_" + id + "_1_in"); }
                if (pictures && !shotIn && k.firstWet >= 0f && k.t - k.firstWet > 0.7f && k.jumps == 0) { shotIn = true; Png("play_" + id + "_2_after"); }
                if (k.jumps > 0 && respawnAt < 0) { respawnAt = Mathf.RoundToInt(t * 10f); if (t > 1f) break; }
            }
            rec = null;
            if (pictures) Png("play_" + id + "_3_end");
            var L = LedgerOf(car);
            int added = CountWater(L) - before;
            Vector3 end = car.Body.position;
            WaterPlayCheck.Note($"{what}");
            WaterPlayCheck.log.Append(k.lines);
            WaterPlayCheck.Note($"  = in the water {k.wetFor:0.0} s (first at {k.firstWet:0.0} s), wheels {k.maxWheel:0.00} m, body {k.maxBody:0.00} m under; water's own force at most {k.peakWaterG:0.00} g, " +
                                $"everything together {k.peakWetG:0.0} g; turned at most {k.peakYaw:0} deg/s; rose at most {k.peakUp:0.0} m/s, never more than {k.topOverWater:0.0} m over the water; tilt {k.minUp:0.00}; " +
                                $"moved {Vector3.Distance(new Vector3(end.x, 0, end.z), new Vector3(from.x, 0, from.z)):0} m; put back on the road {k.jumps}; prompt '{prompt?.Replace('\n', ' ')}'; " +
                                $"water incidents +{added}{(L != null ? "" : " (no ledger)")}; engine {(temp != null && temp.Seized ? "SEIZED" : "runs")}");
            WaterPlayCheck.Check(Mathf.Max(k.maxWheel, k.maxBody) >= needDepth, id + $": the car really was in the water (needs {needDepth:0.00} m, had {Mathf.Max(k.maxWheel, k.maxBody):0.00})");
            WaterPlayCheck.Check(k.finite, id + ": every position finite");
            WaterPlayCheck.Check(k.peakWaterG <= 3.0f, id + $": under 3 g from the water alone ({k.peakWaterG:0.00})");
            WaterPlayCheck.Check(k.topOverWater < 1.3f && k.peakUp < 5f, id + $": no launch (up {k.peakUp:0.0} m/s, {k.topOverWater:0.0} m over the water)");
            WaterPlayCheck.Check(k.peakYaw < 140f, id + $": no spin ({k.peakYaw:0} deg/s)");
            if (incidents >= 0 && L != null) WaterPlayCheck.Check(added == incidents, id + $": the engine floods {(incidents == 1 ? "once" : "no second time")} (+{added})");
            // the next drive starts with a running engine and the car on the road
            if (temp != null && temp.Seized) temp.StartCold(20f);
            if (input != null) input.enabled = true;
        }

        // ------------------------------------------------------------------ a rival, and a traffic car
        IEnumerator Rival(List<CarController> ais, Spot lake, TrackPath path)
        {
            CarController ai = null;
            foreach (var c in ais) if (c != null && !c.GetComponent<AIDriver>().Retired) { ai = c; break; }
            if (ai == null) { WaterPlayCheck.Check(false, "a rival still in the race"); yield break; }
            var drv = ai.GetComponent<AIDriver>();
            Ground(lake.at.x, lake.at.y + 3f, lake.at.z, 10f, out float gy);
            var rot = Quaternion.LookRotation(lake.dir, Vector3.up);
            ai.TeleportTo(new Vector3(lake.at.x, gy + 0.5f, lake.at.z), rot);
            ai.Body.linearVelocity = lake.dir * (90f / 3.6f);
            var k = new Rec { car = ai, rb = ai.Body, mass = ai.Body.mass };
            rec = k;
            float t = 0f, back = -1f, wetEnd = -1f; Vector3 backAt = default; float drove = 0f; bool shot = false;
            while (t < 24f)
            {
                yield return null; t += Time.deltaTime;
                if (!shot && k.firstWet >= 0f && k.t - k.firstWet > 1.5f) { shot = true; }
                if (back < 0f && k.jumps > 0) { back = t; wetEnd = k.t; backAt = ai.Body.position; rec = null; }
                if (back >= 0f)
                {
                    drove = Vector3.Distance(ai.Body.position, backAt);
                    if (drove > 60f) break;
                }
            }
            rec = null;
            WaterPlayCheck.Note($"RIVAL ({ai.name}) into the lake at 90 km/h, its own driver at the wheel");
            WaterPlayCheck.log.Append(k.lines);
            WaterPlayCheck.Note($"  = wheels {k.maxWheel:0.00} m, body {k.maxBody:0.00} m under, water at most {k.peakWaterG:0.00} g, all {k.peakWetG:0.0} g, turned at most {k.peakYaw:0} deg/s, up {k.peakUp:0.0} m/s; " +
                                (back >= 0f ? $"back on the road after {back:0.0} s ({drv.LastRecoveryWhy}), then drove {drove:0} m" : "NEVER BACK ON THE ROAD") + $"; retired {drv.Retired}");
            WaterPlayCheck.Check(k.maxBody > 0.4f, "rival: it really was in the lake");
            WaterPlayCheck.Check(k.finite && k.peakUp < 5f && k.peakWaterG <= 3f && k.topOverWater < 1.3f, "rival: no launch, no explosion, under 3 g from the water");
            WaterPlayCheck.Check(back >= 0f || drv.Retired, "rival: it does not stay in the lake as an obstacle");
            if (!drv.Retired) WaterPlayCheck.Check(drove > 40f, $"rival: it races on after ({drove:0} m)");
        }

        IEnumerator KnockedTraffic(TrafficSystem ts, Spot lake, TrackPath path)
        {
            // a pool car stood as a wreck (what a hard knock makes of one), then sent down the same run
            var had = new HashSet<Rigidbody>(ts.Obstacles);
            int near = path.NearestIndex(lake.at, -1);
            float perM = path.TotalLength / Mathf.Max(1, path.Count - 1);
            if (!ts.StageWreck(near * perM, 0f)) { WaterPlayCheck.Note("traffic: no free pool car to knock into the lake (not tested)"); yield break; }
            yield return new WaitForFixedUpdate(); yield return null;
            Rigidbody rb = null; foreach (var o in ts.Obstacles) if (o != null && !had.Contains(o)) rb = o;
            if (rb == null) { WaterPlayCheck.Note("traffic: the staged wreck did not appear (not tested)"); yield break; }
            Ground(lake.at.x, lake.at.y + 3f, lake.at.z, 10f, out float gy);
            rb.position = new Vector3(lake.at.x, gy + 0.4f, lake.at.z); rb.rotation = Quaternion.LookRotation(lake.dir, Vector3.up);
            rb.transform.SetPositionAndRotation(rb.position, rb.rotation);
            rb.linearVelocity = lake.dir * 18f; rb.angularVelocity = Vector3.zero;
            float t = 0f, deepest = 0f, peakG = 0f, up = 0f, yaw = 0f; bool finite = true, wet = false; Vector3 pv = rb.linearVelocity;
            var lines = new StringBuilder(); float next = 0f;
            while (t < 7f)
            {
                yield return new WaitForFixedUpdate(); t += Time.fixedDeltaTime;
                Vector3 p = rb.position, v = rb.linearVelocity;
                float d = WaterBodies.DepthAt(p);
                if (d > 0.05f) wet = true;
                deepest = Mathf.Max(deepest, d);
                if (wet) { peakG = Mathf.Max(peakG, (v - pv).magnitude / Time.fixedDeltaTime / 9.81f); up = Mathf.Max(up, v.y); yaw = Mathf.Max(yaw, Mathf.Abs(rb.angularVelocity.y) * Mathf.Rad2Deg); }
                if (float.IsNaN(p.x + p.y + p.z)) finite = false;
                pv = v;
                if (t >= next) { next += 0.5f; lines.AppendLine($"      {t:0.0} s  {v.magnitude * 3.6f,5:0} km/h  {d:0.00} m under  up {v.y:+0.0;-0.0} m/s  yaw {rb.angularVelocity.y * Mathf.Rad2Deg:0} deg/s"); }
            }
            WaterPlayCheck.Note("TRAFFIC CAR knocked into the lake at 65 km/h");
            WaterPlayCheck.log.Append(lines);
            WaterPlayCheck.Note($"  = {deepest:0.00} m under, all together {peakG:0.0} g, up {up:0.0} m/s, turned {yaw:0} deg/s");
            WaterPlayCheck.Check(deepest > 0.4f, "traffic: it really was in the lake");
            WaterPlayCheck.Check(finite && up < 5f, "traffic: no launch, no explosion");
        }

        // ------------------------------------------------------------------ what the player sees
        static string OutDir => Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "waterplay");

        static void Png(string name)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            var cam = GameObject.Find("PSXCamera")?.GetComponent<Camera>();
            if (cam == null) return;
            const int w = 1920, h = 1080;
            var keep = cam.targetTexture;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point };
            rt.Create();
            var request = new RenderPipeline.StandardRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(cam, request))
            {
                RenderPipeline.SubmitRenderRequest(cam, request);
                var shown = PSXScreenshotTool.Dithered(rt);
                var prev = RenderTexture.active;
                RenderTexture.active = shown;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
                RenderTexture.active = prev == rt || prev == shown ? null : prev;
                if (shown != rt) { shown.Release(); DestroyImmediate(shown); }
                Directory.CreateDirectory(OutDir);
                File.WriteAllBytes(Path.Combine(OutDir, name + ".png"), tex.EncodeToPNG());
                DestroyImmediate(tex);
            }
            cam.targetTexture = keep;
            rt.Release(); DestroyImmediate(rt);
        }
    }
}
