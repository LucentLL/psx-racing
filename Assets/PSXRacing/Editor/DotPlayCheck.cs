using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// DOT-1 (2026-12-21): one silent play run of Charlotte free roam at three signalised junctions (PSX_DOT_SPOTS =
    /// "x,z;x,z;x,z", default n7842, n16227, n7519). At each, PSX_DOT_SECONDS of rush-hour traffic with the player a
    /// parked ghost; for every car on a signal approach: the furthest its front stood past the stop line while stopped
    /// (a FAIL over 0.5 m), how many stopped within 30 m of the line and how many of those pulled away again.
    /// Writes PSXRacing_dot_play.txt in the project folder. Run with PSX_CITY_DOTMARKS=1 (the lines it moves).
    /// </summary>
    public static class DotPlayCheck
    {
        internal static StringBuilder log; internal static int failures;

        public static void Run()
        {
            EditionParking.RecoverIfNeeded();
            log = new StringBuilder(); failures = 0;
            int roam = TrackCatalog.IndexOf("Charlotte");
            var scenes = EditorBuildSettings.scenes;
            int si = roam >= 0 ? TrackCatalog.SceneIndex(roam) : -1;
            if (si < 0 || si >= scenes.Length || !System.IO.File.Exists(scenes[si].path)) { log.AppendLine("FAIL Charlotte scene not built"); Finish(); EditorApplication.Exit(1); return; }
            EditorSceneManager.OpenScene(scenes[si].path);
            RaceHandoff.ClearAll();
            RaceHandoff.FromLifeSim = true; RaceHandoff.FreeRoam = true; RaceHandoff.TrackIndex = roam;
            var cars = CarCatalog.All; if (cars.Count > 0) RaceHandoff.CarSpecId = cars[0].id;
            RaceHandoff.StartFuelPct = 100f; RaceHandoff.TimeOfDayIndex = TimeOfDay.Afternoon;
            CityTraffic.Enabled = true; CityTraffic.Suspended = false; CityTraffic.ClockOverride = 17.25f;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }

        static void OnState(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            new GameObject("DotPlayCheckRunner").AddComponent<DotPlayRunner>();
        }

        internal static void Finish()
        {
            CityTraffic.ClockOverride = -1f;
            log.AppendLine(failures == 0 ? "DOT PLAY OK." : failures + " FAILURE(S).");
            System.IO.File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.dataPath), "PSXRacing_dot_play.txt"), log.ToString());
            Debug.Log("[DOTPLAY]\n" + log);
        }
    }

    public class DotPlayRunner : MonoBehaviour
    {
        float born; bool done;
        void Awake() { born = Time.realtimeSinceStartup; }
        void Update()
        {
            if (done || Time.realtimeSinceStartup - born < 1200f) return;
            done = true; DotPlayCheck.failures++; DotPlayCheck.log.AppendLine("FAIL hung"); DotPlayCheck.Finish(); EditorApplication.Exit(1);
        }

        /// <summary>(INTEG-2) a stopped car's junction state, read from the traffic's own car record (reflection):
        /// its lane, the turn it takes next, the stop and red keys, the right-on-red state, when it committed.</summary>
        static string DotCarState(CityTraffic traffic, int id, string phase)
        {
            try
            {
                var liveF = typeof(CityTraffic).GetField("live", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                if (!(liveF?.GetValue(traffic) is System.Collections.IList lst)) return "no car record";
                foreach (var c in lst)
                {
                    var ty = c.GetType();
                    if ((int)ty.GetField("id").GetValue(c) != id) continue;
                    object F(string n) => ty.GetField(n)?.GetValue(c);
                    return string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        "lane {0} -> {1}, turnNext {2}, appCtl {3}, appDist {4:0.0}, committed {5}, stopKey {6}, redStopKey {7}, rtorKey {8}, rtorStopKey {9}, waitKey {10}, heldClear {11}, lcHold {12}, u {13:0.0}, leadId {14} (-1 = first car), blockWhy {15}, stopAt {16:0.0}, lineD {17:0.0}, lineKey {18}, goKey {19}, phase {20}, why {21}, ctlWhy {22}, ctlNode {23}, gap {24:0.0}",
                        F("lane"), F("laneTo"), F("turnNext"), F("appCtl"), F("appDist"), F("committed"), F("stopKey"), F("redStopKey"), F("rtorKey"), F("rtorStopKey"), F("waitKey"), F("heldClear"), F("lcHold"), F("u"),
                        F("leadId"), F("blockWhy"), F("stopAt"), F("lineD"), F("lineKey"), F("goKey"), phase, F("why"), F("ctlWhy"), F("ctlNode"), F("gap")) + LegState();
                    // (FIXNEXT 6, REVIEW136: who it waits for and the road it is on, to tell a wait for a lane from a queue)
                    string LegState()
                    {
                        if (!(F("legs") is System.Collections.IList legs) || legs.Count == 0 || legs[0] == null) return "";
                        object G(string n) => legs[0].GetType().GetField(n)?.GetValue(legs[0]);
                        return string.Format(System.Globalization.CultureInfo.InvariantCulture, ", leadKind {0}, legs {1}, leg 0: edge {2}, s0 {3:0.0}, len {4:0.0}, laneOut {5}", F("leadKind"), F("legCount"), G("edge"), G("s0"), G("len"), G("laneOut"));
                    }
                }
                return "car gone";
            }
            catch (System.Exception ex) { return "state unread: " + ex.Message; }
        }

        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            for (int i = 0; i < 300 && (CityMode.Instance == null || CityTraffic.Instance == null); i++) yield return null;
            var mode = CityMode.Instance; var traffic = CityTraffic.Instance;
            var L = DotPlayCheck.log;
            L.AppendLine($"DOT-1 play: PSX_CITY_DOTMARKS {(CityMeshes.DotMarksOn ? "ON" : "OFF")}, PSX_CITY_SURVEYPATCH {(CityMeshes.SurveyPatchOn ? "ON" : "OFF")}");
            if (mode == null || traffic == null || mode.world == null) { DotPlayCheck.failures++; L.AppendLine("FAIL no free-roam session or traffic"); End(); yield break; }
            var map = mode.world.Map; var trims = mode.world.NodeTrims; var player = mode.player;
            foreach (var mb in player.GetComponents<MonoBehaviour>()) if (mb is PlayerCarInput || mb is StuckRecovery) mb.enabled = false;
            player.enabled = false;
            foreach (var c in player.GetComponentsInChildren<Collider>()) c.enabled = false;
            player.Body.isKinematic = true;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            // (PATCH-3) PSX_DOT_ANYCTL=1: a STOP-controlled junction counts too (its bars are the STOP approaches')
            bool dotAnyCtl = System.Environment.GetEnvironmentVariable("PSX_DOT_ANYCTL") == "1";
            string spots = System.Environment.GetEnvironmentVariable("PSX_DOT_SPOTS") ?? "-2449.7,3250.1;-3297.6,4091.7;-2407.6,4842.7";
            float secs = float.TryParse(System.Environment.GetEnvironmentVariable("PSX_DOT_SECONDS") ?? "", System.Globalization.NumberStyles.Float, inv, out float sv) ? sv : 90f;
            var view = new List<CityTraffic.CarView>();
            foreach (var sp in spots.Split(';'))
            {
                var f = sp.Split(','); var at = new Vector2(float.Parse(f[0], inv), float.Parse(f[1], inv));
                CitySignals.Junction j = null; float bd = 40f;
                foreach (var q in CitySignals.All(map, trims)) { float d = Vector2.Distance(q.centre, at); if ((q.signal || dotAnyCtl) && d < bd) { bd = d; j = q; } }
                if (j == null) { L.AppendLine($"  ({at.x:0},{at.y:0}): no signalised junction within 40 m (not a check)"); continue; }
                float y = j.roadY;
                var p = new Vector3(at.x, y + 30f, at.y);
                player.Body.position = p; player.transform.position = p; mode.world.EnsureRing(p, 1);
                for (int i = 0; i < 30; i++) yield return null;
                var past = new Dictionary<int, float>(); var worstWhere = new Dictionary<int, string>(); var stoppedNear = new HashSet<int>(); var pulled = new HashSet<int>(); var lastD = new Dictionary<int, float>(); var crossed = new Dictionary<int, string>(); var greenPast = new Dictionary<int, string>();
                int samples = 0; bool shotTaken = false; string shotDir = System.Environment.GetEnvironmentVariable("PSX_DOT_SHOTS");
                float t0 = Time.time;
                while (Time.time - t0 < secs)
                {
                    yield return new WaitForSeconds(0.25f);
                    traffic.Snapshot(view); samples++;
                    foreach (var c in view)
                    {
                        if (c.wrecked) continue;
                        // (DOT-3) a car that stopped at a line and is later moving anywhere has pulled away: at a mid-block
                        // signal the next edge starts 1.2 m past the bar, so it leaves the approach edge before 4 m/s
                        if (stoppedNear.Contains(c.id) && c.speed > 4f) pulled.Add(c.id);
                        foreach (var a in j.approaches)
                        {
                            if (c.edge != a.edge || c.turning || (!j.signal && a.ctl != 2)) continue;
                            var e = map.edges[a.edge];
                            int toward = e.b == a.node ? 1 : -1;
                            if (c.dir != toward) continue;
                            var fwd = c.rot * Vector3.forward;
                            var front = new Vector2(c.pos.x + fwd.x * 2.3f, c.pos.z + fwd.z * 2.3f);
                            float d = Vector2.Dot(front - a.at, a.u);
                            if (d < -30f || d > 8f) continue;
                            // (INTEG-2) the moment its front crosses the bar: speed, the signal, its state
                            if (lastD.TryGetValue(c.id, out float ld) && ld < 0f && d >= 0f) crossed[c.id] = string.Format(inv, "crossed the bar at {0:0.0} m/s on {1} ({2})", c.speed, CitySignals.AspectNow(a), DotCarState(traffic, c.id, CitySignals.AspectNow(a).ToString()));
                            lastD[c.id] = d;
                            // (INTEG-3) the gate counts a car standing past its bar on RED or AMBER only (a car crawling past
                            // it on a green is moving through: logged apart as an open item, not a stop-line fault)
                            bool held = CitySignals.AspectNow(a) != CitySignals.Aspect.Green;
                            if (c.speed < 0.3f && !held && d > 0.5f && !greenPast.ContainsKey(c.id)) greenPast[c.id] = string.Format(inv, "car {0} on e{1} {2:0.00} m past on GREEN at {3:0.0} m/s ({4})", c.id, a.edge, d, c.speed, DotCarState(traffic, c.id, "Green"));
                            if (c.speed < 0.3f && held)
                            {
                                // (DOT-3) one frame from the driver's seat of the queue: 26 m behind this approach's bar, once a spot
                                if (shotDir != null && !shotTaken && d > -12f) { shotTaken = true; DotShot(System.IO.Path.Combine(shotDir, $"dotplay_j{j.id}.png"), a, map); }
                                stoppedNear.Add(c.id);
                                if (!past.TryGetValue(c.id, out float m) || d > m) { past[c.id] = d; if (d > 0.5f) worstWhere[c.id] = $"car {c.id} on e{a.edge} (approach sStop {a.sStop:0.0}, car s {c.s:0.0}, lane lat {c.lat:0.0}, speed {c.speed:0.0}; {DotCarState(traffic, c.id, CitySignals.AspectNow(a).ToString())})"; }
                            }
                            else if (c.speed > 4f && stoppedNear.Contains(c.id)) pulled.Add(c.id);
                        }
                    }
                }
                float worst = float.MinValue; int over = 0;
                foreach (var kv in past) { worst = Mathf.Max(worst, kv.Value); if (kv.Value > 0.5f) over++; }
                int cw = 0; foreach (var c in CitySignals.Crosswalks(map, trims)) if (c.junction == j.id) cw++;
                bool ok = over == 0;
                foreach (var kv in worstWhere) { L.AppendLine("      past the line: " + kv.Value + string.Format(inv, ", {0:0.00} m", past[kv.Key])); if (crossed.TryGetValue(kv.Key, out var cs)) L.AppendLine("        " + cs); }
                foreach (var gp in greenPast.Values) L.AppendLine("      open (not gated): " + gp);
                if (!ok) DotPlayCheck.failures++;
                L.AppendLine(string.Format(inv, "  {0} j{1} at ({2:0},{3:0}), {4} approaches, {5} crosswalks: {6} samples over {7:0} s; {8} cars stopped within 30 m of a line, {9} of them pulled away; the furthest a stopped car's front stood past its line {10:0.00} m; {11} stopped past it by over 0.5 m",
                    ok ? "ok  " : "FAIL", j.id, at.x, at.y, j.approaches.Count, cw, samples, secs, stoppedNear.Count, pulled.Count, past.Count > 0 ? worst : float.NaN, over));
            }
            End();
        }

        /// <summary>(DOT-3) a 1280x720 frame from 1.15 m over the road, 26 m behind approach a's stop bar in its lanes, looking on.</summary>
        static void DotShot(string path, CitySignals.Approach a, CityMap map)
        {
            try
            {
                var e = map.edges[a.edge]; bool toB = e.b == a.node;
                float se = toB ? Mathf.Max(0.5f, a.sStop - 26f) : Mathf.Min(e.length - 0.5f, a.sStop + 26f);
                var tg = e.TangentAt(se); if (!toB) tg = -tg;
                var p = e.PointAt(se) + new Vector2(tg.y, -tg.x) * (0.5f * (a.inL + a.inR));
                var eye = new Vector3(p.x, e.YAt(se) + 1.15f, p.y);
                var l = a.at + a.u * 25f; var look = new Vector3(l.x, a.roadY + 1.5f, l.y);
                var go = new GameObject("~dotShotCam"); var cam = go.AddComponent<Camera>();
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye)); cam.fieldOfView = 55f; cam.farClipPlane = 2000f;
                var rt = new RenderTexture(1280, 720, 24); cam.targetTexture = rt; cam.Render();
                RenderTexture.active = rt; var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
                RenderTexture.active = null; cam.targetTexture = null;
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
                System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.Destroy(tex); Object.Destroy(rt); Object.Destroy(go);
            }
            catch (System.Exception ex) { DotPlayCheck.log.AppendLine("      shot failed: " + ex.Message); }
        }

        void End() { done = true; DotPlayCheck.Finish(); EditorApplication.Exit(DotPlayCheck.failures == 0 ? 0 : 1); }
    }
}
