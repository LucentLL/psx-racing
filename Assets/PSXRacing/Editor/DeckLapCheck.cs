using System.Collections;
using System.Collections.Generic;
using System.Text;
using PSXRacing.City;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// PARKING DECKS, part 1 (2026-10-05): PLAYS Charlotte's free roam and has
    /// an AIDriver drive each deck's lap (street, driveway, up the helix, the
    /// roof's loop, down, out) on the player's own car, judging every physics
    /// step: STUCK (under 0.5 m/s for 8 s), FELL (a level under the path),
    /// LAUNCH (off the floor over 0.35 s, or rising over 3.5 m/s), LEFT (6 m
    /// off the path), RECOVERED (the AI's own stuck recovery). Lap times are
    /// the result part 2's time trial starts from.
    ///
    /// PSX_DECK_IDS="way,way,..." the decks to lap (default: every listed
    /// one); PSX_DECK_SHOTS=way photographs that deck's five views (street
    /// facade, driver's eye at the entrance, inside a level, the ramp, the roof)
    /// into Screenshots/Decks with tag PSX_DECK_TAG; PSX_DECK_HOUR=night shoots
    /// at night (inside + roof only). PSX_DECK_LAPS=0 photographs only.
    /// Writes PSXRacing_deck_lap.txt; exit 1 on any failure.
    ///
    /// FAST (decks3-1224; a run with no photographs, unless PSX_DECK_FAST=0): nothing is drawn - no paint faces, no mirrors, a
    /// camera that sees no layer and draws no frame - and the clock runs PSX_DECK_SPEED (12) times as fast; the physics keeps its step, so the car
    /// drives the same lap. tools/deck-lap.ps1 runs all of them with no graphics (the paint faces alone filled a gigabyte of log there).
    /// The render pipeline itself stays: taken away in play, the editor stood still for good (12-25).
    /// </summary>
    public static class DeckLapCheck
    {
        /// <summary><paramref name="P"/> resampled every <paramref name="step"/> metres in plan.</summary>
        internal static string shotSuffix = "";

        internal static Vector3[] Even(Vector3[] P, float step)
        {
            var arcs = new float[P.Length];
            for (int i = 1; i < P.Length; i++) arcs[i] = arcs[i - 1] + new Vector2(P[i].x - P[i - 1].x, P[i].z - P[i - 1].z).magnitude;
            float total = arcs[P.Length - 1];
            int n = Mathf.Max(2, Mathf.FloorToInt(total / step) + 1), seg = 0;
            var w = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                float s = Mathf.Min(i * step, total);
                while (seg < P.Length - 2 && arcs[seg + 1] < s) seg++;
                float L = arcs[seg + 1] - arcs[seg];
                w[i] = Vector3.Lerp(P[seg], P[seg + 1], L > 1e-5f ? Mathf.Clamp01((s - arcs[seg]) / L) : 0f);
            }
            return w;
        }

        internal static readonly StringBuilder log = new StringBuilder();
        internal static int failures;

        [MenuItem("PSX Racing/Check Parking Deck Laps")]
        public static void Run()
        {
            log.Clear(); failures = 0;
            int roamIdx = TrackCatalog.IndexOf("Charlotte");
            var scenes = EditorBuildSettings.scenes;
            int s = roamIdx >= 0 ? TrackCatalog.SceneIndex(roamIdx) : -1;
            if (s < 0 || s >= scenes.Length || !System.IO.File.Exists(scenes[s].path)) { Fail("Charlotte scene not built"); Finish(); return; }
            // (light154) on the tiles a build ships (PSX_TILECACHE_DIR), whatever number this checkout would give them: what the player drives on. Built live
            // here the road's end at deck 1053094969's drive has another shape.
            string folder = System.Environment.GetEnvironmentVariable("PSX_TILECACHE_DIR");
            // this check's own switches are no generator's: with them in the signature every tile was called another build's
            if (typeof(City.CityTileCache).GetField("RuntimeOnly", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)?.GetValue(null) is HashSet<string> own)
                own.UnionWith(new[] { "PSX_DECK_IDS", "PSX_DECK_FAST", "PSX_DECK_SPEED", "PSX_DECK_HOUR", "PSX_DECK_LAPS", "PSX_DECK_SHOTS", "PSX_DECK_TAG" });
            if (!string.IsNullOrEmpty(folder))
            {
                System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(CityTileBake).TypeHandle);
                var m = CityTileCache.Manifest.Load(folder);
                if (m != null) { CityTileCache.EditorFingerprint = () => m.fingerprint; CityTileCache.Reset(); }
                Line(m == null ? "NO TILES in " + folder : (CityTileCache.On ? "tiles: " : "NO TILES: ") + CityTileCache.Why);
            }
            else Line("the city is built live, not read off a build's tiles (PSX_TILECACHE_DIR)");
            EditorSceneManager.OpenScene(scenes[s].path);
            bool night = System.Environment.GetEnvironmentVariable("PSX_DECK_HOUR") == "night";
            bool ok = PSXRacing.LifeSim.CityFrontEnd.FillFreeRoam(PSXRacing.LifeSim.CityFrontEnd.DefaultCarId(),
                                                                  night ? TimeOfDay.Night : TimeOfDay.Noon, 0, out int scene);
            // (a message a line: what the renderer says without a card came with twenty lines of stack each time)
            foreach (var lt in new[] { LogType.Log, LogType.Warning, LogType.Error, LogType.Assert }) Application.SetStackTraceLogType(lt, StackTraceLogType.None);
            Line("free roam handoff " + (ok ? "filled" : "NOT FILLED") + ", hour " + (night ? "night" : "noon"));
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }

        static void OnState(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            new GameObject("DeckLapRunner").AddComponent<DeckLapRunner>();
        }

        internal static void Line(string s) { log.AppendLine(s); Debug.Log("[DeckLap] " + s); }
        internal static void Fail(string s) { failures++; Line("  FAIL " + s); }
        /// <summary>What a fast run changed for the whole editor, put back before it exits (Exit runs no OnDestroy).</summary>
        internal static System.Action restore;
        internal static void Finish()
        {
            restore?.Invoke(); restore = null;
            Line(failures == 0 ? "DECK LAP OK" : "DECK LAP FAILED: " + failures);
            System.IO.File.WriteAllText("PSXRacing_deck_lap.txt", log.ToString());
            EditorApplication.Exit(failures == 0 ? 0 : 1);
        }
    }

    public class DeckLapRunner : MonoBehaviour
    {
        const float HangSeconds = 2400f, LapTimeout = 900f;
        float bornAt; bool finished;
        bool fast; float nextQuiet, keepMax;
        /// <summary>What draws by its own hand: taken off the cars and cameras while the laps are only driven.</summary>
        static readonly HashSet<string> Drawers = new HashSet<string> { "CarReflections", "CarReflectionsTurn", "DoorMirrors", "CockpitInterior" };
        void Awake()
        {
            bornAt = Time.realtimeSinceStartup; DontDestroyOnLoad(gameObject);
            string f = System.Environment.GetEnvironmentVariable("PSX_DECK_FAST");
            fast = f != "0" && string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("PSX_DECK_SHOTS"));
            if (!fast) return;
            keepMax = Time.maximumDeltaTime;
            Quiet(); DeckLapCheck.restore = Loud;
            UnityEngine.Rendering.OnDemandRendering.renderFrameInterval = 10000;
            DeckLapCheck.Line("fast: nothing is drawn");
        }
        void OnDestroy() { DeckLapCheck.restore?.Invoke(); DeckLapCheck.restore = null; }
        void Loud() { UnityEngine.Rendering.OnDemandRendering.renderFrameInterval = 1; Time.timeScale = 1f; Time.maximumDeltaTime = keepMax; }
        void Quiet()
        {
            foreach (var c in Camera.allCameras) { c.cullingMask = 0; c.clearFlags = CameraClearFlags.Nothing; }
            foreach (var m in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None)) if (m != null && m.enabled && Drawers.Contains(m.GetType().Name)) m.enabled = false;
        }
        /// <summary>The clock while a lap is driven (Arrive waits for the tiles in real time).</summary>
        void Pace(bool on)
        {
            if (!fast) return;
            float k = float.TryParse(System.Environment.GetEnvironmentVariable("PSX_DECK_SPEED"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 12f;
            Time.timeScale = on ? k : 1f; Time.maximumDeltaTime = on ? 0.5f : keepMax;
        }
        void Update()
        {
            if (fast && !finished && Time.realtimeSinceStartup > nextQuiet) { nextQuiet = Time.realtimeSinceStartup + 1f; Quiet(); }
            if (finished || Time.realtimeSinceStartup - bornAt < HangSeconds) return;
            finished = true; DeckLapCheck.Fail("HUNG"); DeckLapCheck.Finish();
        }

        static uint[] Ids(string env, uint[] dflt)
        {
            var v = System.Environment.GetEnvironmentVariable(env);
            if (string.IsNullOrEmpty(v)) return dflt;
            var l = new List<uint>();
            foreach (var t in v.Split(',')) if (uint.TryParse(t.Trim(), out var u)) l.Add(u);
            return l.ToArray();
        }
        static uint[] AllListed() { var l = new List<uint>(); foreach (var d in CityDecks.All) if (d.Listed) l.Add(d.way); return l.ToArray(); }
        static CityDecks.Deck Find(uint way) { foreach (var d in CityDecks.All) if (d.way == way) return d; return null; }

        IEnumerator Start()
        {
            yield return null; yield return new WaitForFixedUpdate(); yield return null;
            var mode = CityMode.Instance;
            if (mode == null || mode.player == null || mode.world == null || mode.world.Map == null)
            { DeckLapCheck.Fail("free roam did not start"); finished = true; DeckLapCheck.Finish(); yield break; }
            var map = mode.world.Map;
            var carGo = mode.player.gameObject;
            var car = carGo.GetComponent<CarController>();
            var rb = carGo.GetComponent<Rigidbody>();
            foreach (var mb in carGo.GetComponents<MonoBehaviour>())
                if (mb is PlayerCarInput || mb is StuckRecovery) mb.enabled = false;

            // the counts, every deck OSM has
            int listed = 0, solved = 0;
            var reasons = new Dictionary<string, int>();
            foreach (var d in CityDecks.All)
            {
                if (!d.Listed) continue;
                listed++;
                if (CityDecks.Solve(map, d)) solved++;
                else { reasons.TryGetValue(d.why, out int c); reasons[d.why] = c + 1; DeckLapCheck.Line("  listed deck " + d.way + " stays solid: " + d.why); }
            }
            DeckLapCheck.Line("decks in OSM " + CityDecks.All.Length + ", listed " + listed + ", solved drivable " + solved);

            var shotId = Ids("PSX_DECK_SHOTS", new uint[0]);
            // several decks: each one's views carry its way after the tag
            foreach (var sid in shotId)
            {
                var d = Find(sid);
                DeckLapCheck.shotSuffix = shotId.Length > 1 ? "_" + sid : "";
                if (d == null || !d.ok) DeckLapCheck.Fail("photo deck " + sid + " not drivable");
                else yield return Shots(d, map, car, rb);
            }
            if (System.Environment.GetEnvironmentVariable("PSX_DECK_LAPS") != "0")
                foreach (var id in Ids("PSX_DECK_IDS", AllListed()))
                {
                    var d = Find(id);
                    if (d == null || !d.ok) { DeckLapCheck.Fail("deck " + id + " not drivable: " + (d != null ? d.why : "unknown id")); continue; }
                    yield return Lap(d, car, rb, carGo);
                }
            finished = true;
            DeckLapCheck.Finish();
        }

        /// <summary>Park the car at a point and wait until the deck's tile is
        /// built and its floor answers a ray.</summary>
        IEnumerator Arrive(CityDecks.Deck d, CarController car, Rigidbody rb, Vector3 at, Vector3 toward)
        {
            rb.isKinematic = true;
            var rot = Quaternion.LookRotation(Vector3.ProjectOnPlane(toward - at, Vector3.up).normalized, Vector3.up);
            car.TeleportTo(at + Vector3.up * 0.6f, rot);
            float t0 = Time.realtimeSinceStartup;
            var c = d.W3(0f, 0f, 0f);
            bool road = false, bay = false;
            while (Time.realtimeSinceStartup - t0 < (fast ? 300f : 120f))
            {
                yield return null;
                road = Physics.Raycast(new Vector3(at.x, at.y + 3f, at.z), Vector3.down, 6f, (1 << 8));
                bay = Physics.Raycast(new Vector3(c.x, c.y + 1.5f, c.z) + new Vector3(d.U.x, 0f, d.U.y) * (d.x0 - d.T * 0.5f), Vector3.down, 3f, (1 << 8));
                if (d.built && road && bay) break;
            }
            if (!(d.built && road && bay)) DeckLapCheck.Line("  waited " + (Time.realtimeSinceStartup - t0).ToString("0") + " s: built " + d.built + ", road under the car " + road + ", floor of the bay " + bay);
            for (int i = 0; i < 30; i++) yield return null;
            // ON the surface (light154, 12-31): the lap's first point is the driveway's own height, and the street over it may lie higher - deck
            // 1053094969's own drive by 0.29 m. Set down by that height the car stood in the road with its floor and never left it.
            float y = Physics.Raycast(new Vector3(at.x, at.y + 1.5f, at.z), Vector3.down, out var top, 3f, (1 << 8) | 1, QueryTriggerInteraction.Ignore) ? top.point.y : at.y;
            if (Mathf.Abs(y - at.y) > 0.1f) DeckLapCheck.Line("  the car stands on the road, " + (y - at.y).ToString("+0.00;-0.00") + " m from the lap's own height");
            car.TeleportTo(new Vector3(at.x, Mathf.Max(y, at.y), at.z) + Vector3.up * 0.4f, rot);
            rb.isKinematic = false;
            yield return new WaitForFixedUpdate();
        }

        /// <summary>(light154) THE RACES of this deck as the game builds them (UP, DOWN, UP and DOWN): how far each path, from its grid to its last point, lies
        /// over or under the surface a wheel meets there.</summary>
        void RacePaths(CityMap map, CityDecks.Deck d)
        {
            foreach (var t in TrackCatalog.All)
            {
                if (!t.IsDeckRun || t.deckWay != d.way) continue;
                var go = new GameObject("DeckRacePath"); var tp = go.AddComponent<TrackPath>();
                if (!DeckRun.BuildPath(map, d, tp, out int line, t.deckLeg)) { DeckLapCheck.Fail(t.id + ": no path"); Destroy(go); continue; }
                float up = 0f, down = 0f; int iUp = 0, iDown = 0, off = 0, none = 0;
                for (int i = 0; i < tp.waypoints.Length; i++)
                {
                    var p = tp.waypoints[i];
                    if (!Physics.Raycast(p + Vector3.up * 1.5f, Vector3.down, out var h, 4f, (1 << 8) | 1, QueryTriggerInteraction.Ignore)) { none++; continue; }
                    float e = h.point.y - p.y;
                    if (Mathf.Abs(e) > 0.15f) off++;
                    if (e > up) { up = e; iUp = i; }
                    if (e < down) { down = e; iDown = i; }
                }
                // THE GRID as CityMode.SetupDeckRun stands it (9 m behind the line, 6.5 m a row, 0.35 m up): the floor of each car over the surface
                if (t.deckLeg != DeckRun.Down)
                {
                    var grid = new StringBuilder("  race " + t.id + ", the grid's places over the surface (0.35 is right, under 0.1 stands in the road):");
                    for (int k = 0; k < 4; k++)
                    {
                        float f = Mathf.Clamp(line - (9f + k * 6.5f) / tp.spacing, 0f, tp.Count - 1.001f); int i0 = Mathf.FloorToInt(f); var c = Vector3.Lerp(tp.GetPoint(i0), tp.GetPoint(i0 + 1), f - i0); var fw = tp.GetTangent(i0); fw.y = 0f; fw.Normalize();
                        float low = 9f; foreach (float a in new[] { -2f, -1f, 0f, 1f, 2f }) foreach (float b in new[] { -0.8f, 0.8f })
                            { var q = c + fw * a + Vector3.Cross(Vector3.up, fw) * b; if (Physics.Raycast(q + Vector3.up * 1.5f, Vector3.down, out var g, 4f, (1 << 8) | 1, QueryTriggerInteraction.Ignore)) low = Mathf.Min(low, q.y + 0.35f - g.point.y); }
                        grid.Append(low > 8f ? " nothing" : " " + low.ToString("0.00"));
                    }
                    DeckLapCheck.Line(grid.ToString());
                }
                DeckLapCheck.Line("  race " + t.id + ": " + tp.waypoints.Length + " points, line " + line + "; surface up to " + up.ToString("0.00") + " m over the path (" + iUp + " " + tp.waypoints[iUp].ToString("0.0") +
                                  ") and " + (-down).ToString("0.00") + " m under it (" + iDown + " " + tp.waypoints[iDown].ToString("0.0") + "); " + off + " points off by more than 0.15 m, " + none + " with nothing under them");
                Destroy(go);
            }
        }

        IEnumerator Lap(CityDecks.Deck d, CarController car, Rigidbody rb, GameObject carGo)
        {
            // the lap at an even LapStepM, as DeckRun.BuildPath gives it to a
            // race: the raw lap leaves ~10 m between the roof loop's ends and the
            // bay runs, and a car halfway along read 5-6.5 m "off the path"
            var w = DeckLapCheck.Even(d.lap, CityDecks.LapStepM);
            DeckLapCheck.Line("deck " + d.way + " (" + d.Label + ", " + (2 * d.hv).ToString("0") + " x " + (2 * d.hu).ToString("0") +
                              " m, bays " + (d.slope * 100f).ToString("0.0") + "%, driveway " + d.driveLen.ToString("0.0") + " m, " + w.Length + " waypoints):");
            yield return Arrive(d, car, rb, w[0], w[2]);
            if (!d.built) { DeckLapCheck.Fail(d.way + ": its tile never drew the deck (" + d.why + ")"); yield break; }
            DeckLapCheck.Line("  triangles " + d.trisDeck + "; tile draws " + TileDraws(d));
            RacePaths(CityMode.Instance.world.Map, d);
            var go = new GameObject("DeckLapPath");
            var tp = go.AddComponent<TrackPath>();
            int n = w.Length;
            var curv = new float[n];
            for (int i = 0; i < n; i++)
            {
                Vector3 a = w[Mathf.Max(0, i - 1)], b = w[i], c = w[Mathf.Min(n - 1, i + 1)];
                a.y = b.y = c.y = 0f;
                float len = Mathf.Max(0.5f, 0.5f * (Vector3.Distance(a, b) + Vector3.Distance(b, c)));
                curv[i] = (i == 0 || i == n - 1) ? 0f : Vector3.Angle(b - a, c - b) * Mathf.Deg2Rad / len;
            }
            var sm = new float[n];
            for (int i = 0; i < n; i++) { float s = 0f; int k = 0; for (int o = -2; o <= 2; o++) { int j = i + o; if (j < 0 || j >= n) continue; s += curv[j]; k++; } sm[i] = s / k; }
            // a deck is driven at deck speed: the curvature the AI reads is 2.5x the
            // drawn one (a 16 m turning-bay arc taken as if it were 6.4 m)
            for (int i = 0; i < n; i++) sm[i] *= 2.5f;
            CityDecks.RoofCap(d, w, sm);
            tp.waypoints = w; tp.curvatures = sm; tp.spacing = CityDecks.LapStepM; tp.roadWidth = 3f; tp.drag = false; tp.pointToPoint = true;
            var ai = carGo.AddComponent<AIDriver>();
            ai.path = tp; ai.skill = 0.95f;
            float t = 0f, slowFor = 0f, airFor = 0f, maxOff = 0f;
            int idx = 0, best = 0, launches = 0, falls = 0, lefts = 0, recov = 0;
            string lastWhy = ai.LastRecoveryWhy;
            bool done = false, stuck = false; float real0 = Time.realtimeSinceStartup; Pace(true);
            while (t < LapTimeout)
            {
                yield return new WaitForFixedUpdate();
                t += Time.fixedDeltaTime;
                var p = rb.position;
                idx = tp.NearestIndex(p, idx, 12);
                if (idx > best) best = idx;
                var q = w[idx];
                float off = new Vector2(p.x - q.x, p.z - q.z).magnitude;
                maxOff = Mathf.Max(maxOff, off);
                if (off > 6f) { if (lefts++ == 0) DeckLapCheck.Line("  LEFT the path at wp " + idx + " (" + off.ToString("0.0") + " m)"); }
                if (p.y < q.y - 2f) { if (falls++ == 0) DeckLapCheck.Line("  FELL at wp " + idx + " (" + (q.y - p.y).ToString("0.0") + " m under)"); }
                bool ground = Physics.Raycast(p + Vector3.up * 0.5f, Vector3.down, 1.6f, (1 << 8) | 1, QueryTriggerInteraction.Ignore);
                airFor = ground ? 0f : airFor + Time.fixedDeltaTime;
                if (airFor > 0.35f || rb.linearVelocity.y > 3.5f) { if (launches++ == 0) DeckLapCheck.Line("  LAUNCH at wp " + idx + " (air " + airFor.ToString("0.00") + " s, vy " + rb.linearVelocity.y.ToString("0.0") + ")"); airFor = 0f; }
                slowFor = rb.linearVelocity.magnitude < 0.5f ? slowFor + Time.fixedDeltaTime : 0f;
                if (ai.LastRecoveryWhy != lastWhy) { recov++; lastWhy = ai.LastRecoveryWhy; DeckLapCheck.Line("  RECOVERED at wp " + idx + ": " + lastWhy); }
                if (slowFor > 8f)
                {
                    stuck = true; DeckLapCheck.Line("  STUCK at wp " + best + " of " + n + " " + p + ", path y " + q.y.ToString("0.00"));
                    // what holds it: every collider within 3 m that is not the car
                    foreach (var c in Physics.OverlapSphere(p, 3f, ~0, QueryTriggerInteraction.Ignore))
                        if (c.attachedRigidbody != rb) DeckLapCheck.Line("    touching " + c.name + " (" + c.GetType().Name + ", layer " + c.gameObject.layer + ")");
                    break;
                }
                if (best >= n - 3) { done = true; break; }
            }
            Pace(false);
            Object.Destroy(ai); Object.Destroy(go);
            rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
            float pathM = 0f; for (int i = 1; i < n; i++) pathM += Vector3.Distance(w[i - 1], w[i]);
            DeckLapCheck.Line("  lap " + (done ? "COMPLETE" : "INCOMPLETE") + " in " + t.ToString("0.0") + " s over " + pathM.ToString("0") + " m (avg " +
                              (pathM / Mathf.Max(t, 0.1f) * 3.6f).ToString("0") + " km/h); max off path " + maxOff.ToString("0.0") + " m; launches " + launches +
                              ", falls " + falls + ", left " + lefts + ", recoveries " + recov + (stuck ? ", STUCK" : "") + (fast ? "; driven in " + (Time.realtimeSinceStartup - real0).ToString("0") + " s" : ""));
            if (!done || stuck || launches > 0 || falls > 0 || lefts > 0 || recov > 0) DeckLapCheck.Fail(d.way + ": lap not clean");
        }

        static int TileDraws(CityDecks.Deck d)
        {
            // from high over the deck, any layer: with decks off the cast from
            // inside the solid building met nothing (-1); climb to the Tile_
            var c = d.W3(0f, 300f, 0f);
            if (!Physics.Raycast(c, Vector3.down, out var hit, 600f)) return -1;
            var root = hit.collider.transform;
            while (root != null && !root.name.StartsWith("Tile_")) root = root.parent;
            if (root == null) return -2;
            int n = 0;
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true)) if (r.enabled) n += r.sharedMaterials.Length;
            return n;
        }

        // ---- the photographs (normal game views: the game's camera, its renderer) ----
        IEnumerator Shots(CityDecks.Deck d, CityMap map, CarController car, Rigidbody rb)
        {
            string tag = (System.Environment.GetEnvironmentVariable("PSX_DECK_TAG") ?? "after") + DeckLapCheck.shotSuffix;
            bool night = System.Environment.GetEnvironmentVariable("PSX_DECK_HOUR") == "night";
            var cam = Camera.main;
            var chase = cam != null ? cam.GetComponent<ChaseCamera>() : null;
            if (chase != null) chase.enabled = false;
            if (CityDecks.Enabled)
            {
                // the car waits in the ground turning bay, out of every frame -
                // SETTLED on its wheels first: frozen one step after Arrive's
                // drop it hung 0.4 m over the floor (the "floating car" of the
                // first facade shot)
                yield return Arrive(d, car, rb, d.W3(-d.hu + 3f, 0f, d.hv * 0.5f), d.W3(0f, 0f, d.hv * 0.5f));
                for (int i = 0; i < 120; i++) yield return new WaitForFixedUpdate();
                rb.isKinematic = true;
                DeckLapCheck.Line("  shot car parked: " + (Physics.Raycast(car.transform.position + Vector3.up, Vector3.down, out var gh, 6f, 1 << 8)
                                  ? "body " + (car.transform.position.y - gh.point.y).ToString("0.00") + " m over the floor it stands on" : "no floor under it"));
            }
            else
            {
                // PSX_DECKS=0 (the BEFORE photos): the deck is the solid
                // building, so the car waits on the street behind the facade
                // camera and the shots wait for the tile to be built
                var behind = d.EntryP + d.EntryN * (d.driveLen + 40f);
                rb.isKinematic = true;
                car.TeleportTo(new Vector3(d.W(behind.x, behind.y).x, d.roadY + 0.5f, d.W(behind.x, behind.y).y), Quaternion.identity);
                var probe = d.W3(0f, 0f, 0f);
                float t0 = Time.realtimeSinceStartup;
                while (Time.realtimeSinceStartup - t0 < 120f && !Physics.Raycast(new Vector3(probe.x, d.y0 + d.levels * 3.05f + 30f, probe.z), Vector3.down, 80f, 1 << 8))
                    yield return null;
                for (int i = 0; i < 60; i++) yield return null;
            }
            DeckLapCheck.Line("deck " + d.way + " shots (" + tag + "): tile draws " + TileDraws(d) + ", deck drawn " + d.built + ", triangles " + d.trisDeck);
            float hz = d.hv * 0.5f, H = CityDecks.FloorM; int top = d.levels - 1;
            Vector2 E = d.EntryP, nL = d.EntryN;
            var views = new List<(string name, Vector3 eye, Vector3 at)>();
            var far = E + nL * (d.driveLen + 16f);
            if (!night)
            {
                views.Add(("1_facade", new Vector3(d.W(far.x, far.y).x, d.roadY + 1.6f, d.W(far.x, far.y).y), d.W3(0f, top * H * 0.5f, 0f)));
                var dr = E + nL * (d.driveLen + 1f);
                views.Add(("2_entrance", new Vector3(d.W(dr.x, dr.y).x, d.roadY + 1.2f, d.W(dr.x, dr.y).y), d.W3(E.x - nL.x * 12f, 1.0f, E.y - nL.y * 12f)));
            }
            float xi = d.x0 + 3f;
            views.Add(("3_inside", d.W3(xi, CityDecks.BayA(d, 1, xi) + 1.3f, -hz - 1.2f), d.W3(d.x1, CityDecks.BayA(d, 1, d.x1) + 1.0f, -hz)));
            if (!night) views.Add(("4_ramp", d.W3(d.x0 - 4f, CityDecks.TurnLo(1) + 1.3f, -hz), d.W3(d.x1, CityDecks.BayA(d, 1, d.x1) + 0.3f, -hz)));
            views.Add(("5_roof", d.W3(-d.hu + 2f, CityDecks.TurnLo(top) + 1.7f, d.hv - 2f), d.W3(d.x1, CityDecks.BayB(d, top - 1, d.x1) + 3f, -hz)));
            var dir = System.IO.Path.Combine("Screenshots", "Decks");
            System.IO.Directory.CreateDirectory(dir);
            var rt = new RenderTexture(1280, 720, 24);
            foreach (var v in views)
            {
                cam.transform.position = v.eye;
                cam.transform.rotation = Quaternion.LookRotation(v.at - v.eye, Vector3.up);
                for (int i = 0; i < 20; i++) yield return null;
                var keep = cam.targetTexture;
                cam.targetTexture = rt; cam.Render(); cam.targetTexture = keep;
                RenderTexture.active = rt;
                var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
                RenderTexture.active = null;
                string file = System.IO.Path.Combine(dir, tag + (night ? "_night_" : "_noon_") + v.name + ".png");
                System.IO.File.WriteAllBytes(file, tex.EncodeToPNG());
                Object.Destroy(tex);
                DeckLapCheck.Line("  shot " + file);
            }
            if (chase != null) chase.enabled = true;
            rb.isKinematic = false;
        }
    }
}
