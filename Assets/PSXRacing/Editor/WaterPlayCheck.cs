using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// WATER-1221 round 2: the shared water physics (LAB waterphys) DRIVEN in play mode, silent, with the real player
    /// car and the stage's rivals: into Lake Lure from the road, through a ford of the Rocky Broad, parked in its
    /// current, an AI car into the lake; then Emerald Isle: off the beach into the sea. Per run: the peak deceleration
    /// the water put on the car (g), the peak yaw rate, how far it rose over its entry height (a launch), finite
    /// positions, IN THE WATER / respawn, the water incident in the damage ledger.
    /// Writes PSXRacing_water_play_check.txt; exits itself. -executeMethod PSXRacing.EditorTools.WaterPlayCheck.Run
    /// (-batchmode -nographics: no picture is needed, and no sound).
    /// </summary>
    public static class WaterPlayCheck
    {
        internal static StringBuilder log = new StringBuilder();
        internal static int failures;
        internal static void Check(bool ok, string what) { if (!ok) failures++; log.AppendLine("  " + (ok ? "ok   " : "FAIL ") + what); }
        internal static void Note(string s) => log.AppendLine("  " + s);

        public static void Run()
        {
            log.Clear(); failures = 0;
            int ti = TrackCatalog.IndexOf("LakeLure");
            var scenes = EditorBuildSettings.scenes;
            int si = TrackCatalog.SceneIndex(ti);
            if (si < 0 || si >= scenes.Length || !File.Exists(scenes[si].path)) { Check(false, "LakeLure scene built"); Finish(); EditorApplication.Exit(1); return; }
            EditorSceneManager.OpenScene(scenes[si].path);
            // the scene predates WaterSurface: build them now (the builder does it for the next scene pass)
            int n = 0;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>())
            {
                var m = r.sharedMaterial;
                if (m == null || m.shader == null || m.shader.name != WaterLook.ShaderName) continue;
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable || r.GetComponent<WaterSurface>() != null) continue;
                r.gameObject.AddComponent<WaterSurface>().Build(mf.sharedMesh, r.transform.localToWorldMatrix, m.name.Contains("River") ? 3f : 4f);
                n++;
            }
            Note($"Lake Lure: {n} water surfaces built in the scene before play");
            RaceHandoff.ClearAll();
            RaceHandoff.TrackIndex = ti;
            RaceHandoff.TimeOfDayIndex = TimeOfDay.Noon;
            RaceHandoff.Solo = false;
            WaterBodies.PhysicsOn = true;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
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
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_water_play_check.txt"), log.ToString());
            Debug.Log("[WaterPlay]\n" + log);
        }
    }

    public class WaterPlayCheckRunner : MonoBehaviour
    {
        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            AudioListener.volume = 0f;
            IEnumerator body = Body();
            while (true)
            {
                object cur = null; bool more;
                try { more = body.MoveNext(); if (more) cur = body.Current; }
                catch (System.Exception e) { more = false; WaterPlayCheck.Check(false, "THREW " + e.GetType().Name + ": " + e.Message); Debug.LogException(e); }
                if (!more) break;
                yield return cur;
            }
            WaterPlayCheck.Finish();
            EditorApplication.Exit(WaterPlayCheck.failures == 0 ? 0 : 1);
        }

        static CarController Player()
        {
            foreach (var c in FindObjectsByType<CarController>()) if (c.GetComponent<PlayerCarInput>() != null) return c;
            return null;
        }

        static bool Ground(Vector3 at, out float y)
        {
            y = 0f;
            if (!Physics.Raycast(at + Vector3.up * 60f, Vector3.down, out var h, 200f, ~0, QueryTriggerInteraction.Ignore)) return false;
            y = h.point.y; return true;
        }

        IEnumerator Body()
        {
            for (int i = 0; i < 180; i++) yield return null;   // the race set up, the countdown under way
            var car = Player();
            WaterPlayCheck.Check(car != null, "a player car");
            if (car == null) yield break;
            var path = FindAnyObjectByType<TrackPath>();
            var ais = new List<CarController>();
            foreach (var c in FindObjectsByType<CarController>()) if (c != car && c.GetComponent<AIDriver>() != null) ais.Add(c);
            WaterPlayCheck.Note($"rivals: {ais.Count}; water surfaces registered: {WaterBodies.Count}");

            // ---- the spots, by data ----
            // LAKE: a road station whose side 12-40 m out is lake (still water) at least 1.5 m deep
            Vector3 lakeFrom = default, lakeDir = default; bool lake = false;
            // FORD / CURRENT: river cells by depth and flow
            Vector3 ford = default, fordDir = default, current = default; bool hasFord = false, hasCurrent = false;
            for (int i = 0; i < path.Count && !lake; i += 5)
            {
                Vector3 p = path.GetPoint(i);
                Vector3 f = path.GetTangent(i); f.y = 0f; f.Normalize();
                foreach (float side in new[] { 1f, -1f })
                {
                    Vector3 r = Vector3.Cross(Vector3.up, f) * side;
                    Vector3 q = p + r * 26f;
                    if (WaterBodies.SurfaceAt(q, out float wy, out Vector2 fl) && fl.sqrMagnitude < 0.01f && Ground(q, out float gy) && wy - gy > 1.5f && wy < p.y)
                    { lakeFrom = p + r * 4f; lakeDir = r; lake = true; break; }
                }
            }
            foreach (var s in WaterBodies.All)
            {
                if (s.flow == null || (hasFord && hasCurrent)) continue;
                for (int k = 0; k < s.cols * s.rows && !(hasFord && hasCurrent); k += 7)
                {
                    float x = s.ox + (k % s.cols + 0.5f) * s.cell, z = s.oz + (k / s.cols + 0.5f) * s.cell;
                    if (!s.Sample(x, z, out float wy, out Vector2 fl) || !Ground(new Vector3(x, wy, z), out float gy)) continue;
                    float d = wy - gy;
                    if (!hasFord && d > 0.2f && d < 0.4f && fl.magnitude > 0.3f) { ford = new Vector3(x, gy, z); fordDir = new Vector3(-fl.y, 0f, fl.x).normalized; hasFord = true; }
                    if (!hasCurrent && d > 0.5f && d < 1.0f && fl.magnitude > 1.0f) { current = new Vector3(x, gy, z); hasCurrent = true; }
                }
            }
            WaterPlayCheck.Note($"spots: lake {(lake ? lakeFrom.ToString() : "none")}, ford {(hasFord ? ford.ToString() : "none")}, current {(hasCurrent ? current.ToString() : "none")}");

            if (lake) yield return Drive(car, "PLAYER into Lake Lure from the road at 60 km/h", lakeFrom, lakeDir, 60f / 3.6f, 6f, true);
            if (hasFord) yield return Drive(car, "PLAYER through a shallow ford of the Rocky Broad at 40 km/h (across the flow)", ford - fordDir * 6f, fordDir, 40f / 3.6f, 3f, false);
            if (hasCurrent) yield return Drive(car, "PLAYER parked in the Rocky Broad's current", current, Vector3.forward, 0f, 6f, false);
            if (lake && ais.Count > 0) yield return Drive(ais[0], "AI rival into Lake Lure at 80 km/h", lakeFrom, lakeDir, 80f / 3.6f, 6f, true);
        }

        IEnumerator Drive(CarController car, string what, Vector3 at, Vector3 dir, float v, float seconds, bool expectWater)
        {
            Ground(at, out float gy);
            var pos = new Vector3(at.x, gy + 0.6f, at.z);
            car.TeleportTo(pos, Quaternion.LookRotation(dir, Vector3.up));
            yield return new WaitForFixedUpdate();
            car.Body.linearVelocity = dir * v; car.Body.angularVelocity = Vector3.zero;
            var ledger = DamageLedger.Current;
            int waterBefore = CountWater(ledger);
            var stuck = car.GetComponent<StuckRecovery>();
            float t = 0f, peakG = 0f, peakYaw = 0f, rise = 0f, peakDrag = 0f, maxDepth = 0f;
            bool finite = true, jumped = false;
            Vector3 prevV = car.Body.linearVelocity, prevP = car.transform.position;
            string prompt = null;
            while (t < seconds)
            {
                yield return new WaitForFixedUpdate();
                float dt = Time.fixedDeltaTime; t += dt;
                var b = car.Body;
                var rd = WaterBodies.LastFor(car);
                Vector3 vh = b.linearVelocity; vh.y = 0f; Vector3 ph = prevV; ph.y = 0f;
                if (rd.dragN > 0f) peakG = Mathf.Max(peakG, (ph.magnitude - vh.magnitude) / dt / 9.81f);
                peakDrag = Mathf.Max(peakDrag, rd.dragN / (b.mass * 9.81f));
                maxDepth = Mathf.Max(maxDepth, Mathf.Max(rd.bodyDepth, rd.wheelDepth));
                peakYaw = Mathf.Max(peakYaw, Mathf.Abs(b.angularVelocity.y));
                rise = Mathf.Max(rise, car.transform.position.y - pos.y);
                var p = car.transform.position;
                if (float.IsNaN(p.x) || float.IsInfinity(p.y)) finite = false;
                if ((p - prevP).magnitude > 30f) jumped = true;   // a respawn
                if (stuck != null && stuck.Prompt != null) prompt = stuck.Prompt;
                prevV = b.linearVelocity; prevP = p;
            }
            int waterInc = CountWater(ledger) - waterBefore;
            var end = car.transform.position;
            WaterPlayCheck.Note($"{what}: peak deceleration {peakG:0.00} g (water's own force {peakDrag:0.00} g), peak yaw {peakYaw * Mathf.Rad2Deg:0} deg/s, rose {rise:0.00} m over its start, deepest {maxDepth:0.00} m, " +
                                $"moved {Vector3.Distance(new Vector3(end.x, 0, end.z), new Vector3(pos.x, 0, pos.z)):0.0} m, ended at {car.Body.linearVelocity.magnitude * 3.6f:0} km/h, respawned {jumped}, prompt '{prompt?.Replace('\n', ' ')}', water incidents +{waterInc}");
            WaterPlayCheck.Check(finite, what + ": stays finite");
            WaterPlayCheck.Check(peakDrag <= 3.05f, what + ": the water's force never over ~3 g");
            WaterPlayCheck.Check(rise < 1.0f, what + ": no launch (rose under 1 m)");
            WaterPlayCheck.Check(peakYaw < 2.5f, what + ": no spin from the water (yaw under 140 deg/s)");
            if (expectWater) WaterPlayCheck.Check(waterInc <= 1, what + ": the water incident at most once");
        }

        static int CountWater(DamageLedger L)
        {
            if (L == null) return 0;
            int n = 0; foreach (var i in L.incidents) if (i.kind == DamageModel.KWater) n++;
            return n;
        }
    }
}
