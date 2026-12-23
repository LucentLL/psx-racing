using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using PSXRacing.City;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// WHERE THE FREE-ROAM CAR IS PUT DOWN (STARTSIDE 12-22). PC137 set it in its lane and then a second rule set it back
    /// on the double yellow. Play mode, the game's own start code: the Charlotte scene is loaded once per street, the
    /// scene's spawn moved to that street before any Start runs, and then nothing is touched. Asked of every start:
    ///   placed once and only once (CarController.Teleported), and still where it was placed after it settled;
    ///   in a lane: under 0.5 m from the middle between the two PAINTED lines beside it (the drawn lines, not RoadSide's
    ///   own sums; an unpainted street: RoadSide.OwnLanes, said in the line);
    ///   right of every yellow line, facing along the lane, on its wheels at the road's height, clear of the junctions;
    ///   no traffic car born within 30 m of it.
    /// Then DRIVE TO THE START, the debug map's jump and R reset, the same questions. The scene's own start also stands
    /// 20 s with nobody at the wheel.
    ///   -executeMethod PSXRacing.EditorTools.RoamStartCheck.Run   (-nographics will do) [PSX_ROAM_SHOTS=folder: two pictures of the start; PSX_ROAM_ONLY=part of a case's name]
    /// Report: PSXRacing_roam_start.txt at the project root, last line ALL PASS or n FAIL(s).
    /// </summary>
    public static class RoamStartCheck
    {
        internal static int venue = -1;
        internal static string ReportPath => Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_roam_start.txt");

        public static void Run()
        {
            File.Delete(ReportPath);
            for (int i = 0; i < TrackCatalog.Count && venue < 0; i++) if (TrackCatalog.At(i).IsRoam) venue = i;   // Offered() never lists free roam
            if (venue < 0) { File.WriteAllText(ReportPath, "FAIL no free roam in this build"); EditorApplication.Exit(1); return; }
            EditorSceneManager.OpenScene(EditorBuildSettings.scenes[TrackCatalog.SceneIndex(venue)].path);
            NoCameras();
            RaceGridShots.Prime(venue);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }

        /// <summary>-nographics: URP's city passes crash without a device, and nothing is looked at.</summary>
        internal static void NoCameras()
        {
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            foreach (var c in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None)) c.enabled = false;
            // no chase camera, no reflections: the paint's render six views of their own in the first LateUpdate, camera or
            // not, and every shader is compiled first, minutes each on a full machine
            foreach (var c in Object.FindObjectsByType<ChaseCamera>(FindObjectsInactive.Include, FindObjectsSortMode.None)) c.enabled = false;
        }

        static void OnState(PlayModeStateChange st)
        {
            if (st != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            new GameObject("RoamStartCheckRunner").AddComponent<RoamStartCheckRunner>();
        }
    }

    public class RoamStartCheckRunner : MonoBehaviour
    {
        class Case { public string what; public int edge = -1; public float s; public bool along = true; public int race = -1; }

        readonly StringBuilder log = new StringBuilder();
        readonly List<(Vector3 from, Vector3 to)> placed = new List<(Vector3, Vector3)>();
        readonly List<LineModel.LineAt> lines = new List<LineModel.LineAt>();
        readonly List<float> own = new List<float>();
        readonly HashSet<GameObject> traffic = new HashSet<GameObject>();
        CarController player; Case now; int failures; float bornNear;

        void Line(string s) { log.AppendLine(s); Debug.Log("[RoamStart] " + s); File.WriteAllText(RoamStartCheck.ReportPath, log.ToString()); }

        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            var map = CityMap.Get();
            while (CityMode.Instance == null || CityMode.Instance.world == null || CityMode.Instance.world.Map == null || CityMode.Instance.player == null) yield return null;
            for (int f = 0; f < 5; f++) yield return null;
            map = CityMode.Instance.world.Map;
            CarController.Teleported += (c, a, b) => { if (player != null && c == player) placed.Add((a, b)); };
            SceneManager.sceneLoaded += Loaded;
            var cases = Cases(map);
            string only = System.Environment.GetEnvironmentVariable("PSX_ROAM_ONLY");   // part of a case's name: that one alone
            if (!string.IsNullOrEmpty(only)) cases.RemoveAll(c => c.what.IndexOf(only, System.StringComparison.OrdinalIgnoreCase) < 0);
            foreach (var c in cases)
            {
                now = c; player = null; placed.Clear(); traffic.Clear(); bornNear = float.MaxValue;
                RaceGridShots.Prime(RoamStartCheck.venue);
                // the gates and DRIVE TO THE START are the CITY edition's; in the full game the start is the usual one
                Edition.Simulate(c.race >= 0 ? EditionKind.City : (EditionKind?)null);
                if (c.race >= 0) RaceHandoff.RoamAtVenue = c.race;
                SceneManager.LoadScene(TrackCatalog.SceneIndex(RoamStartCheck.venue));
                yield return null;
                float give = Time.realtimeSinceStartup + 240f;
                while ((CityMode.Instance == null || !CityMode.Instance.Live) && Time.realtimeSinceStartup < give) { Births(); yield return null; }
                if (CityMode.Instance == null || !CityMode.Instance.Live) { failures++; Line("FAIL " + c.what + ": the drive never went live"); continue; }
                float until = Time.time + 2f;
                while (Time.time < until) { Births(); yield return null; }
                Judge(c.what, map, true);
                if (c == cases[0] && c.edge < 0 && c.race < 0)
                {
                    string dir = System.Environment.GetEnvironmentVariable("PSX_ROAM_SHOTS");
                    if (!string.IsNullOrEmpty(dir) && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                    {
                        float w = Time.realtimeSinceStartup + 20f;
                        while (Time.realtimeSinceStartup < w) yield return null;
                        Directory.CreateDirectory(dir); RaceGridShotsRunner.Pictures("RoamStart", dir, player.transform, player.transform.position);
                    }
                    var p0 = player.transform.position; float far = 0f;
                    for (int k = 1; k <= 10; k++)
                    {
                        float t = Time.time + 2f; while (Time.time < t) yield return null;
                        var p = player.transform.position; far = Mathf.Max(far, Flat(p - p0).magnitude);
                        Line("     +" + (k * 2) + " s: " + Flat(p - p0).magnitude.ToString("0.00") + " m from there, speed " + player.forwardSpeed.ToString("0.00") + ", brake " + player.brakeInput.ToString("0.00") +
                             ", throttle " + player.throttleInput.ToString("0.00") + ", lever " + player.handbrakeInput + ", " + Read(map, out _));
                    }
                    Say(far < 0.5f && placed.Count > 0, "stands still for 20 s with nobody at the wheel: moved " + far.ToString("0.00") + " m");
                }
            }
            Edition.Simulate(null);
            // the map's jump and R reset, in the drive that is up
            var mode = CityMode.Instance;
            for (int k = 1; k < cases.Count && k <= 9; k += 2)
            {
                if (cases[k].edge < 0) continue;
                var e = map.edges[cases[k].edge];
                placed.Clear();
                bool ok = mode.DebugTeleport(e.PointAt(e.length * 0.45f), out _);
                yield return Settle();
                if (!ok) { failures++; Line("FAIL the map's jump to " + e.name + ": refused"); continue; }
                Judge("the map's jump, " + cases[k].what, map, false);
                // off the street, facing back, then R
                var side = player.transform.right;
                player.TeleportTo(player.transform.position + side * 4f + Vector3.up * 0.5f, player.transform.rotation * Quaternion.Euler(0f, 160f, 0f));
                yield return null;
                placed.Clear();
                DriveSession.Respawn(player);
                yield return Settle();
                Judge("R reset, " + cases[k].what, map, false);
            }
            Line(failures == 0 ? "ALL PASS" : failures + " FAIL(s)");
            EditorApplication.Exit(failures == 0 ? 0 : 1);
        }

        void Update() => RoamStartCheck.NoCameras();   // one made or switched on since

        static IEnumerator Settle() { float t = Time.time + 1.5f; while (Time.time < t) yield return null; }
        static Vector2 Flat(Vector3 v) => new Vector2(v.x, v.z);
        void Say(bool ok, string s) { if (!ok) failures++; Line((ok ? "ok   " : "FAIL ") + s); }

        /// <summary>After every Awake, before any Start: the scene as if it had been built with its spawn on this street.</summary>
        void Loaded(Scene sc, LoadSceneMode m)
        {
            RoamStartCheck.NoCameras();
            var mode = FindAnyObjectByType<CityMode>(FindObjectsInactive.Include);
            player = mode != null ? mode.player : null;
            if (player == null || now == null || now.edge < 0) return;
            var e = CityMap.Get().edges[now.edge];
            var t = e.TangentAt(now.s); if (!now.along) t = -t;
            // 3 m off the road's line and a little askew, as a builder's spawn is
            var q = e.PointAt(now.s) + new Vector2(t.y, -t.x) * 3f;
            var pos = new Vector3(q.x, e.YAt(now.s) + 1f, q.y);
            var rot = Quaternion.LookRotation(new Vector3(t.x, 0f, t.y), Vector3.up) * Quaternion.Euler(0f, 12f, 0f);
            player.transform.SetPositionAndRotation(pos, rot);
            var rb = player.GetComponent<Rigidbody>(); if (rb != null) { rb.position = pos; rb.rotation = rot; }
        }

        /// <summary>The nearest a traffic car came into the world to the player's car.</summary>
        void Births()
        {
            if (player == null || CityTraffic.Instance == null) return;
            foreach (var c in FindObjectsByType<CityTrafficContact>(FindObjectsSortMode.None))
                if (traffic.Add(c.gameObject)) bornNear = Mathf.Min(bornNear, Flat(c.transform.position - player.transform.position).magnitude);
        }

        /// <summary>Ten streets of ten kinds, the nearest of each to the scene's own spawn that is over 300 m away.</summary>
        List<Case> Cases(CityMap map)
        {
            var list = new List<Case> { new Case { what = "the start as the scene has it" } };
            var home = Flat(CityMode.Instance.player.transform.position);
            var used = new HashSet<string>();
            void Pick(string what, System.Func<int, int, bool, CityMap.Edge, bool> fits, float at, bool along)
            {
                int best = -1; float bestD = float.MaxValue;
                for (int i = 0; i < map.edges.Length; i++)
                {
                    var e = map.edges[i];
                    if (e.link || e.length < 80f || string.IsNullOrEmpty(e.name) || used.Contains(e.name)) continue;
                    float d = (e.PointAt(e.length * 0.5f) - home).magnitude;
                    if (d < 300f || d >= bestD) continue;
                    int nF, nB, centre;
                    if (e.hasLset) { nF = e.lsNF; nB = e.lsNB; centre = e.lsCentre; }
                    else RoadProfiles.DefaultSplit(RoadProfiles.All[e.profile], out nF, out nB, out centre);
                    if (e.oneway) { nF = e.lanes; nB = 0; }
                    if (!fits(nF, nB, centre == 2, e)) continue;
                    best = i; bestD = d;
                }
                if (best < 0) { Line("(no street for: " + what + ")"); return; }
                var b = map.edges[best]; used.Add(b.name);
                list.Add(new Case { what = what + ", " + b.name, edge = best, s = at < 0f ? b.length + at : at < 1f ? b.length * at : at, along = along });
            }
            Pick("one lane each way", (f, b, t, e) => !e.oneway && f == 1 && b == 1 && !t, 0.5f, true);
            Pick("one lane each way, against the map's direction", (f, b, t, e) => !e.oneway && f == 1 && b == 1 && !t, 0.4f, false);
            Pick("one lane each way and a turn lane", (f, b, t, e) => !e.oneway && f == 1 && b == 1 && t, 0.5f, false);
            Pick("two lanes each way", (f, b, t, e) => !e.oneway && f == 2 && b == 2 && !t, 0.5f, true);
            Pick("two lanes each way and a turn lane", (f, b, t, e) => !e.oneway && f == 2 && b == 2 && t, 0.5f, false);
            Pick("uneven lanes", (f, b, t, e) => !e.oneway && f != b && f > 0 && b > 0, 0.5f, true);
            Pick("one-way, two lanes", (f, b, t, e) => e.oneway && f == 2, 0.5f, false);
            Pick("one-way, three lanes", (f, b, t, e) => e.oneway && f == 3, 0.5f, true);
            Pick("the spawn IN the junction ahead", (f, b, t, e) => !e.oneway && f == 1 && b == 1 && map.nodeEdges[e.b].Count >= 4, -1f, true);
            Pick("the spawn IN the junction behind", (f, b, t, e) => !e.oneway && f == 2 && b == 2 && map.nodeEdges[e.a].Count >= 4, 1f, true);
            for (int i = 0; i < TrackCatalog.Count; i++)
                if (TrackCatalog.At(i).id == "TryonSprint" || TrackCatalog.At(i).id == "UptownLoop") list.Add(new Case { what = "DRIVE TO THE START, " + TrackCatalog.At(i).id, race = i });
            return list;
        }

        /// <summary>The street under the car and how it stands on it; <paramref name="bad"/> what is wrong, "" for nothing.</summary>
        string Read(CityMap map, out string bad, bool start = false)
        {
            bad = "";
            var p = Flat(player.transform.position); var f = Flat(player.transform.forward).normalized; float y = player.transform.position.y;
            CityMap.Edge e = null; float s = 0f, best = 40f;
            foreach (var c in map.edges)
                for (int i = 0; i + 1 < c.pts.Length; i++)
                {
                    Vector2 a = c.pts[i], d = c.pts[i + 1] - a; float L = d.magnitude;
                    if (L < 1e-4f || (p - a).sqrMagnitude > (L + 40f) * (L + 40f)) continue;
                    float u = Mathf.Clamp01(Vector2.Dot(p - a, d) / (L * L)), q = (p - (a + d * u)).magnitude, si = c.s[i] + L * u;
                    if (q >= best || Mathf.Abs(Vector2.Dot(f, d) / L) < 0.7f || Mathf.Abs(c.YAt(si) - y) > 3f) continue;
                    best = q; e = c; s = si;
                }
            if (e == null) { bad = " NO STREET UNDER IT"; return "no street"; }
            var t = e.TangentAt(s); bool along = e.oneway || Vector2.Dot(f, t) >= 0f; if (!along) t = -t;
            var right = new Vector2(t.y, -t.x); float r = Vector2.Dot(p - e.PointAt(s), right);
            // the lines as they are drawn (+ left of a to b), as metres right of the road's line the way it faces
            CityMeshes.AuditView.DrawnLinesAt(map, CityMode.Instance.world.NodeTrims ?? CityWorld.TrimsFor(map), e, s, lines);
            var lay = LineModel.LayoutOf(e);
            float yellow = float.NegativeInfinity, lo = float.NegativeInfinity, hi = float.PositiveInfinity;
            foreach (var l in lines)
            {
                float x = along ? -l.lat : l.lat; byte k = lay.kind[l.k];
                if (!e.oneway && (k == LineModel.KYellow || k == LineModel.KYellowDash)) yellow = Mathf.Max(yellow, x);
                if (x <= r) lo = Mathf.Max(lo, x); else hi = Mathf.Min(hi, x);
            }
            float off; string how;
            if (hi - lo > 2.6f && hi - lo < 4.7f) { off = r - (lo + hi) * 0.5f; how = " m from the middle of its painted lane (" + (hi - lo).ToString("0.0") + " m wide)"; }
            else
            {
                off = float.MaxValue;
                if (e.oneway) { float mid = Vector2.Dot(LineModel.LanePoint(e, s) - e.PointAt(s), right); for (int k = 0; k < e.lanes; k++) own.Add(mid + (k - (e.lanes - 1) * 0.5f) * RoadProfiles.LaneM); }
                else RoadSide.OwnLanes(e, s, along, own, out _);
                foreach (float c in own) if (Mathf.Abs(r - c) < Mathf.Abs(off)) off = r - c;
                own.Clear(); how = " m from its lane's middle (no painted lane there)";
                if (!e.oneway && float.IsNegativeInfinity(yellow)) yellow = (LineModel.DividerLat(e) + LineModel.ShiftAt(e, s)) * (along ? -1f : 1f);
            }
            float dot = Vector2.Dot(f, t), up = y - e.YAt(s); int wheels = 0; foreach (var w in player.wheelContacts) if (w.grounded) wheels++;
            if (Mathf.Abs(off) >= 0.5f) bad += " NOT IN A LANE";
            if (!e.oneway && r - 0.9f < yellow) bad += " ON OR OVER THE YELLOW";
            if (dot < 0.995f) bad += " NOT FACING ALONG IT";
            if (wheels < 3 || up < -0.3f || up > 1.2f) bad += " NOT ON THE GROUND";
            bool junction = RoadSide.OnJunction(map, e, s, out float toA, out float toB);
            if (start && junction) bad += " ON A JUNCTION OR CROSSWALK";
            return e.name + (e.oneway ? " (one-way, " : " (") + e.lanes + " lanes), " + (along ? s : e.length - s).ToString("0") + " of " + e.length.ToString("0") + " m: " + off.ToString("+0.00;-0.00") + how +
                   (e.oneway ? "" : ", " + (r - yellow).ToString("+0.0;-0.0") + " m right of the yellow") + ", heading " + (Mathf.Acos(Mathf.Clamp(dot, -1f, 1f)) * Mathf.Rad2Deg).ToString("0.0") + " deg off, " + wheels + " wheels down";
        }

        void Judge(string what, CityMap map, bool start)
        {
            string at = Read(map, out string bad, start);
            int n = 0; Vector3 last = player.transform.position; string all = "";
            foreach (var (a, b) in placed) { float d = Flat(b - a).magnitude; all += (all == "" ? "" : ", then ") + d.ToString("0.0") + " m"; if (d > 0.05f) n++; last = b; }
            if (n != 1) bad += " PLACED " + n + " TIMES (moves: " + all + ")";
            float moved = Flat(player.transform.position - last).magnitude;
            if (moved > 0.6f) bad += " MOVED " + moved.ToString("0.0") + " m SINCE";
            if (start && bornNear < 30f) bad += " TRAFFIC BORN " + bornNear.ToString("0") + " m AWAY";
            if (start && now.race >= 0 && RouteGeo.StartPose(TrackCatalog.At(now.race), out var line, out var way))
            {
                var f = Flat(player.transform.forward).normalized; float ahead = Vector2.Dot(line - Flat(player.transform.position), f);
                at += ", its race's line " + ahead.ToString("0") + " m ahead";
                if (ahead < 30f || ahead > 120f || Vector2.Dot(f, way) < 0.7f) bad += " NOT SHORT OF ITS RACE'S LINE";
            }
            Say(bad == "", what + ": " + at + (start && bornNear < 1e6f ? ", nearest traffic born " + bornNear.ToString("0") + " m away" : "") + (bad == "" ? "" : " ->" + bad));
        }
    }
}
