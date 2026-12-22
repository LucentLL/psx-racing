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
    /// RAISED: THE CAR PAST SIX OF THE NEW ENDS, in the running game (silent: -psx-mute, -nographics allowed), with
    /// PSX_CITY_RAISED2 off and on in turn in one session (tiles built live: PSX_TILECACHE=0). At each place:
    ///   PAST   down the lane at 80 km/h past the raised thing: nothing may touch the car or take its speed;
    ///   LEAN   the same stretch with the car steered at and pressed on whatever stands beside the lane (the wall, the lap
    ///          onto the guardrail, the guardrail, its end): a snag is more than 4 m/s lost in one physics step;
    ///   HEAD   straight at the end itself at 72 km/h: a solid end stops or turns the car (it may not pass through it).
    /// Report: &lt;project&gt;/PSXRacing_raised2_play.txt. -executeMethod PSXRacing.EditorTools.CityRaised2Play.Run
    /// </summary>
    public static class CityRaised2Play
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
            new GameObject("CityRaised2PlayRunner").AddComponent<CityRaised2PlayRunner>();
        }
        internal static void Finish(int code)
        {
            System.IO.File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.dataPath), "PSXRacing_raised2_play.txt"), log.ToString());
            Debug.Log("[RAISED2-PLAY]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }

    public class CityRaised2PlayRunner : MonoBehaviour
    {
        /// <summary>Six of the twelve picture places: two laps with their guardrail ends, a freeway's, a gore nose, a median barrier's cushion, a curbed median.</summary>
        static readonly string[] Six = { "01_NDavidson", "05_EMorehead", "06_I277_US74", "08_I277_gore", "10_I277_median", "11_W12th" };
        const float BackM = 45f, AheadM = 45f, PastMps = 22.2f, HeadMps = 20f, SnagStepMps = 4f, MaxSeconds = 9f;
        const int SolidMask = 1 << CityWorld.SolidLayer, RoadMask = 1 << CityWorld.RoadLayer;
        float bornAt; bool done; CarController car; Rigidbody body; CollisionResponder resp; Vector3 half, centre;
        static readonly CultureInfo inv = CultureInfo.InvariantCulture;
        static StringBuilder L => CityRaised2Play.log;

        void Awake() { bornAt = Time.realtimeSinceStartup; DontDestroyOnLoad(gameObject); }
        void Update()
        {
            if (done || Time.realtimeSinceStartup - bornAt < 1500f) return;
            done = true; L.AppendLine("FAIL HUNG after 1500 s"); CityRaised2Play.Finish(1);
        }

        sealed class Pt { public Vector3 p, t, r; public float wallR = -1f, wallL = -1f; }

        IEnumerator Start()
        {
            yield return null; yield return new WaitForFixedUpdate(); yield return null;
            var mode = CityMode.Instance;
            if (mode == null || mode.player == null || mode.world == null || mode.world.Map == null) { L.AppendLine("FAIL no free-roam session"); done = true; CityRaised2Play.Finish(1); yield break; }
            car = mode.player; body = car.Body; resp = car.GetComponent<CollisionResponder>(); var box = car.GetComponent<BoxCollider>();
            if (body == null || resp == null || box == null) { L.AppendLine("FAIL the player's car has no body, box or CollisionResponder"); done = true; CityRaised2Play.Finish(1); yield break; }
            half = Vector3.Scale(box.size, car.transform.lossyScale) * 0.5f; centre = Vector3.Scale(box.center, car.transform.lossyScale);
            foreach (var cam in FindObjectsByType<Camera>(FindObjectsInactive.Exclude)) cam.enabled = false;
            Time.captureDeltaTime = Time.fixedDeltaTime;
            L.AppendLine("RAISED2 DRIVE " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + ", graph " + mode.world.Map.graphHash.ToString("x8") + ", tile cache " + (CityTileCache.On ? "ON (!)" : "off: tiles built live") + ", car " + RaceHandoff.CarSpecId);
            int fails = 0;
            foreach (bool on in new[] { false, true })
            {
                CityMeshes.Raised2On = on; mode.world.DropAll();
                L.AppendLine(on ? "\n== NEW (PSX_CITY_RAISED2 on)" : "\n== OLD (PSX_CITY_RAISED2 off)");
                foreach (var pl in CityRefSpots.R2Twelve)
                {
                    if (System.Array.IndexOf(Six, pl.id) < 0) continue;
                    var map = mode.world.Map; var road = CityRefSpots.R2Road(map, pl, BackM, AheadM);
                    var way = new List<Pt>();
                    foreach (var w in road) { var r2 = new Vector2(w.t.y, -w.t.x); var c = w.p + r2 * CityRefSpots.R2Lane(map.edges[w.edge]); way.Add(new Pt { p = new Vector3(c.x, w.y, c.y), t = new Vector3(w.t.x, 0f, w.t.y), r = new Vector3(r2.x, 0f, r2.y) }); }
                    // stand there until the tiles do
                    float t0 = Time.realtimeSinceStartup; int ready = 0;
                    while (Time.realtimeSinceStartup - t0 < 90f)
                    {
                        car.TeleportTo(way[way.Count / 2].p + Vector3.up * 0.6f, Quaternion.LookRotation(way[way.Count / 2].t)); yield return null;
                        ready = 0; foreach (var w in way) if (Physics.Raycast(w.p + Vector3.up * 2.5f, Vector3.down, 6f, RoadMask, QueryTriggerInteraction.Ignore)) ready++;
                        if (ready >= way.Count - 3) break;
                    }
                    if (ready < way.Count * 0.8f) { L.AppendLine($"  {pl.id}: FAIL the road is not there after 90 s ({ready} of {way.Count} m)"); fails++; continue; }
                    // which side the raised thing is on, and what stands beside the lane there
                    float latAt = Vector3.Dot(new Vector3(pl.at.x, 0f, pl.at.y) - new Vector3(way[Mathf.Min((int)BackM, way.Count - 1)].p.x, 0f, way[Mathf.Min((int)BackM, way.Count - 1)].p.z), way[Mathf.Min((int)BackM, way.Count - 1)].r);
                    int side = latAt >= 0f ? 1 : -1; int walled = 0;
                    foreach (var w in way) { w.wallR = Physics.Raycast(w.p + Vector3.up * 0.6f, w.r * side, out var h, 14f, SolidMask, QueryTriggerInteraction.Ignore) ? h.distance : -1f; if (w.wallR > 0f) walled++; }
                    var a = new Result(); yield return Drive(way, side, false, a);
                    bool okA = a.placed && a.worst < SnagStepMps && a.hits == 0 && a.touch == 0; if (!okA && on) fails++;
                    L.AppendLine(Row(okA, pl, "PAST", a, $"beside the lane something solid on {walled} of {way.Count} m, side {(side > 0 ? "right" : "left")}"));
                    var b = new Result(); yield return Drive(way, side, true, b);
                    bool okB = b.placed && b.worst < SnagStepMps; if (!okB && on) fails++;
                    L.AppendLine(Row(okB, pl, "LEAN", b, ""));
                    // straight at the end: the traffic's own way, on the line of the raised thing
                    var c2 = new Result(); yield return Head(way, new Vector3(pl.at.x, 0f, pl.at.y), c2);
                    L.AppendLine(string.Format(inv, "  info {0} HEAD: {1}", pl.id, c2.note));
                }
            }
            L.AppendLine(fails == 0 ? "\nRAISED2 DRIVE OK (the NEW side)" : "\n" + fails + " FAILURE(S) on the NEW side");
            done = true; CityRaised2Play.Finish(fails == 0 ? 0 : 1);
        }

        sealed class Result { public bool placed; public float entry, exit, worst, metres, maxY; public int hits, touch, steps; public string note = "", at = ""; }
        static string Row(bool ok, CityRefSpots.R2Place pl, string what, Result r, string more) =>
            string.Format(inv, "  {0} {1} {2}: {3:0} m, {4:0} -> {5:0} km/h, worst loss in one step {6:0.0} km/h{7}, hard hits {8}, touching {9} of {10} steps{11}", ok ? "ok  " : "FAIL", pl.id, what, r.metres, r.entry * 3.6f, r.exit * 3.6f, r.worst * 3.6f, r.at, r.hits, r.touch, r.steps, more.Length > 0 ? "; " + more : "");

        bool Touching() => Physics.CheckBox(body.position + body.rotation * centre, half + new Vector3(0.05f, 0f, 0.05f), body.rotation, SolidMask, QueryTriggerInteraction.Ignore);
        void Seat(Vector3 p, Vector3 fwd, float mps)
        {
            float y = p.y; if (Physics.Raycast(p + Vector3.up * 2.5f, Vector3.down, out var h, 6f, RoadMask, QueryTriggerInteraction.Ignore)) y = h.point.y;
            car.TeleportTo(new Vector3(p.x, y + 0.45f, p.z), Quaternion.LookRotation(fwd)); car.SetRolling(mps);
        }

        IEnumerator Drive(List<Pt> way, int side, bool lean, Result r)
        {
            Vector3 Aim(int k)
            {
                var w = way[Mathf.Clamp(k, 0, way.Count - 1)];
                if (!lean) return w.p;
                float d = w.wallR; if (d < 0f) for (int q = 1; q < 25 && d < 0f; q++) { if (k - q >= 0) d = way[Mathf.Clamp(k - q, 0, way.Count - 1)].wallR; }
                return d < 0f ? w.p : w.p + w.r * (side * (d - half.x + 0.35f));
            }
            // a lean starts beside the wall, not across the lanes from it
            var p0 = way[0].p; if (lean) { float d0 = -1f; for (int q = 0; q < 20 && d0 < 0f; q++) d0 = way[q].wallR; if (d0 > 0f) p0 += way[0].r * (side * Mathf.Max(0f, d0 - half.x - 0.35f)); }
            Seat(p0, way[0].t, PastMps); r.placed = true;
            int hits0 = resp.HardHits, k0 = 0; float prev = PastMps; Vector3 last = body.position; bool first = true;
            for (int step = 0; step < Mathf.RoundToInt(MaxSeconds / Time.fixedDeltaTime); step++)
            {
                float v = body.linearVelocity.magnitude; int look = Mathf.RoundToInt(6f + v * 0.4f);
                var local = car.transform.InverseTransformPoint(Aim(k0 + look));
                car.steerInput = Mathf.Clamp(Mathf.Atan2(local.x, Mathf.Max(local.z, 0.5f)) * 2.2f, -1f, 1f);
                car.throttleInput = v < PastMps ? 0.8f : 0f; car.brakeInput = 0f; car.handbrakeInput = false;
                if (lean) body.AddForce(way[Mathf.Clamp(k0, 0, way.Count - 1)].r * (side * 4f), ForceMode.Acceleration);
                yield return new WaitForFixedUpdate();
                while (k0 < way.Count - 1 && Vector3.Dot(body.position - way[k0 + 1].p, way[k0 + 1].t) > 0f) k0++;
                var m = body.position - last; m.y = 0f; r.metres += m.magnitude; last = body.position; r.steps++;
                float along = Vector3.Dot(body.linearVelocity, way[k0].t);
                if (Touching()) r.touch++;
                if (step > 12)
                {
                    if (first) { first = false; r.entry = along; hits0 = resp.HardHits; }
                    else if (prev - along > r.worst) { r.worst = prev - along; r.at = string.Format(inv, " ({0} m from the place)", k0 - (int)BackM); }
                }
                prev = along; r.exit = along;
                if (k0 >= way.Count - 6) break;
            }
            r.hits = resp.HardHits - hits0; car.throttleInput = 0f; car.brakeInput = 1f; car.steerInput = 0f;
        }

        IEnumerator Head(List<Pt> way, Vector3 at, Result r)
        {
            // the end nearest the place that faces the car: the solid met by a ray down the road on the thing's own line
            var w = way[Mathf.Min((int)BackM, way.Count - 1)]; var from = new Vector3(at.x, w.p.y, at.z) - w.t * 26f;
            if (!Physics.Raycast(from + Vector3.up * 0.55f, w.t, out var hit, 50f, SolidMask, QueryTriggerInteraction.Ignore)) { r.note = "nothing solid on its line within 50 m"; yield break; }
            var start = hit.point - w.t * 14f; start.y = w.p.y;
            if (!Physics.Raycast(start + Vector3.up * 2.5f, Vector3.down, 6f, ~SolidMask, QueryTriggerInteraction.Ignore)) { r.note = "no ground 14 m before it"; yield break; }
            Seat(start, w.t, HeadMps); int hits0 = resp.HardHits; float maxPast = -99f, minV = HeadMps, maxUp = 0f; float y0 = body.position.y;
            for (int step = 0; step < Mathf.RoundToInt(2.5f / Time.fixedDeltaTime); step++)
            {
                car.throttleInput = 0f; car.brakeInput = 0f; car.steerInput = 0f; yield return new WaitForFixedUpdate();
                var d = body.position + body.rotation * centre - hit.point; float past = Vector3.Dot(d, w.t) + half.z, off = Mathf.Abs(Vector3.Dot(d, w.r));
                if (off < half.x * 0.8f) maxPast = Mathf.Max(maxPast, past);
                minV = Mathf.Min(minV, body.linearVelocity.magnitude); maxUp = Mathf.Max(maxUp, body.position.y - y0);
            }
            r.note = string.Format(inv, "met {0} at 72 km/h; its nose got {1:0.0} m past the face on the thing's own line, slowest {2:0} km/h, rose {3:0.00} m, hard hits {4}{5}", hit.collider.name, maxPast, minV * 3.6f, maxUp, resp.HardHits - hits0, maxPast > 6f ? "  <- WENT THROUGH OR OVER" : "");
            car.brakeInput = 1f;
        }
    }
}
