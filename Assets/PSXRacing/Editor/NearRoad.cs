using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// WHAT CAN STOP A CAR DEAD BESIDE THE ROAD? (physics-1225; the owner lost 115 mph in one step near waypoint 457 of the Blue Ridge
    /// stage, and his log did not say to what.) PSX_NEAR="scene:waypoint:metres to each side;...", PSX_NEAR_OUT=report,
    /// PSX_NEAR_SPOTS=eyes for Align1217Shots. The scene is opened, read and not saved; the trunks TreeTrunks would stand up are stood here.
    ///   1. every solid thing within 6 ft of the road's edge, by level rays every 0.1 m at eight heights (0.2 to 1.4 m);
    ///   2. a car's body (1.76 x 4.3 m, 0.2 to 1.2 m over the ground it runs on) sent straight off both lanes every 4 m at up to 30 degrees
    ///      to each side: what it meets first, and how squarely. 0 = square on, 90 = along the face. A long thing (wall, rail, rock, kerb)
    ///      met squarely by a car that leaves the road at a small angle is a corner a car should slide past.
    /// </summary>
    public static class NearRoad
    {
        const float Mph = 115f, BodyW = 1.76f, BodyL = 4.3f, Low = 0.2f, High = 1.2f, Ft = 3.28084f;
        static string S(float f, string t = "0.0") => f.ToString(t, CultureInfo.InvariantCulture);

        static string NameOf(Collider c)
        {
            string s = c.name, p = c.transform.parent != null ? c.transform.parent.name : "";
            return p.Length > 0 && p != s && p != "Track" ? p + "/" + s : s;
        }

        class Meet { public string what; public Collider c; public Vector3 at, start, dir; public float off, leave, run, side; public int wp; }

        public static void Run()
        {
            var log = new StringBuilder(); string outf = Environment.GetEnvironmentVariable("PSX_NEAR_OUT"); int code = 0;
            try
            {
                var eyes = new List<string>();
                foreach (string job in Environment.GetEnvironmentVariable("PSX_NEAR").Split(';')) One(job.Split(':'), log, eyes);
                string spots = Environment.GetEnvironmentVariable("PSX_NEAR_SPOTS"); if (!string.IsNullOrEmpty(spots)) File.WriteAllText(spots, "{\"venues\":[" + string.Join(",", eyes) + "]}");
                log.AppendLine("done");
            }
            catch (Exception e) { log.AppendLine("THREW " + e); code = 1; }
            File.WriteAllText(outf, log.ToString()); EditorApplication.Exit(code);
        }

        static void One(string[] job, StringBuilder log, List<string> eyes)
        {
            string scene = job[0]; int wp0 = int.Parse(job[1]); float each = float.Parse(job[2], CultureInfo.InvariantCulture);
            EditorSceneManager.OpenScene($"Assets/PSXRacing/Scenes/{scene}.unity");
            var path = UnityEngine.Object.FindAnyObjectByType<TrackPath>(FindObjectsInactive.Include); var way = path.waypoints; int n = way.Length; float half = path.roadWidth * 0.5f;
            Vector3 W(int i) => path.HasEnds ? way[Mathf.Clamp(i, 0, n - 1)] : way[((i % n) + n) % n];
            // the lap line every 0.1 m, "each" metres to both sides of the waypoint
            int a = wp0, b = wp0; float da = 0f, db = 0f; while (da < each && a > wp0 - n / 2) { da += (W(a) - W(a - 1)).magnitude; a--; } while (db < each + 80f && b < wp0 + n / 2) { db += (W(b + 1) - W(b)).magnitude; b++; }
            var pts = new List<Vector3>(); var wps = new List<int>();
            for (int i = a; i < b; i++) { Vector3 p = W(i), q = W(i + 1); int m = Mathf.Max(1, Mathf.RoundToInt((q - p).magnitude / 0.1f)); for (int k = 0; k < m; k++) { pts.Add(Vector3.Lerp(p, q, k / (float)m)); wps.Add(i); } }
            Vector3 Dir(int i) { Vector3 f = pts[Mathf.Min(i + 20, pts.Count - 1)] - pts[Mathf.Max(0, i - 20)]; f.y = 0f; return f.normalized; }
            int last = pts.Count - 800;                                   // (80 m of road behind the stretch, so a car sent off at its end has somewhere to go)
            log.AppendLine($"{scene}: waypoint {wp0} of {n}, at {pts[(int)Mathf.Min(da * 10f, pts.Count - 1)]:F1}, waypoints {S((W(wp0 + 1) - W(wp0)).magnitude)} m apart, road {S(path.roadWidth)} m wide ({(path.HasEnds ? "point to point" : "circuit")}); read {S(da, "0")} m before to {S(db - 80f, "0")} m behind it");
            // the trunks, as the running game stands them
            int trees = 0, near = 0;
            foreach (var tt in UnityEngine.Object.FindObjectsByType<TreeTrunks>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                for (int i = 0; i < tt.Count; i++)
                {
                    Vector3 p = tt.BaseOf(i); trees++; bool close = false; for (int k = 0; k < pts.Count && !close; k += 100) close = (new Vector2(p.x - pts[k].x, p.z - pts[k].z)).sqrMagnitude < 90f * 90f; if (!close) continue;
                    var g = new GameObject("tree trunk") { layer = TreeTrunks.SolidLayer }; g.transform.position = p; var cap = g.AddComponent<CapsuleCollider>(); cap.radius = tt.RadiusOf(i); cap.height = tt.trunkHeight; cap.center = Vector3.up * tt.trunkHeight * 0.5f; near++;
                }
            Physics.SyncTransforms(); log.AppendLine($"  tree trunks: {trees} in the stage, {near} stood here");
            int solid = ~(1 << 2), ground = (1 << 0) | (1 << 8);
            bool Skip(Collider c) => c == null || c.isTrigger || c.attachedRigidbody != null;
            bool Ground(Vector3 p, float from, out RaycastHit best) { best = default; bool ok = false; foreach (var h in Physics.RaycastAll(p + Vector3.up * from, Vector3.down, from + 6f, ground, QueryTriggerInteraction.Ignore)) if (!Skip(h.collider) && (!ok || h.point.y > best.point.y)) { best = h; ok = true; } return ok; }

            // 1. WHAT STANDS WITHIN 6 FT OF THE ROAD'S EDGE
            var by = new Dictionary<Collider, (float off, int from, int to, int at, int side, float low)>();
            for (int i = 0; i < last; i++)
                foreach (int sd in new[] { -1, 1 })
                {
                    Vector3 r = Vector3.Cross(Vector3.up, Dir(i)).normalized * sd; float edge = Ground(pts[i] + r * half, 1.5f, out var gh) ? gh.point.y : pts[i].y;
                    foreach (float h in new[] { 0.2f, 0.35f, 0.5f, 0.65f, 0.8f, 1f, 1.2f, 1.4f })
                    {
                        Vector3 o = pts[i] + r * (half - 1f); o.y = edge + h;
                        foreach (var hit in Physics.RaycastAll(o, r, 1f + 1.83f, solid, QueryTriggerInteraction.Ignore))
                        {
                            if (Skip(hit.collider) || Mathf.Abs(hit.normal.y) > 0.7f) continue; float off = hit.distance - 1f;
                            if (!by.TryGetValue(hit.collider, out var q)) q = (99f, i, i, i, sd, h); if (off < q.off) { q.off = off; q.at = i; q.side = sd; } q.from = Mathf.Min(q.from, i); q.to = Mathf.Max(q.to, i); q.low = Mathf.Min(q.low, h); by[hit.collider] = q;
                        }
                    }
                }
            log.AppendLine($"  1. solid things within 6 ft of the road's edge: {by.Count}");
            foreach (var g in by.GroupBy(q => NameOf(q.Key)).OrderByDescending(g => g.Count())) log.AppendLine($"     {g.Count(),4} x {g.Key} (layer {g.First().Key.gameObject.layer}), nearest {S(g.Min(q => q.Value.off) * Ft)} ft off the edge");
            foreach (var q in by.OrderBy(q => q.Value.off).Take(45)) log.AppendLine($"       {NameOf(q.Key)}: waypoint {wps[q.Value.at]}, {(q.Value.side < 0 ? "left" : "right")}, {S(q.Value.off * Ft)} ft off the edge, {S((q.Value.to - q.Value.from) * 0.1f + 0.1f)} m long beside the road, from {S(q.Value.low * Ft)} ft up, {pts[q.Value.at]:F0}");

            // 2. A CAR LEAVES ITS LANE
            var met = new List<Meet>(); int sent = 0; float[] turns = { 0f, 3f, 6f, 10f, 15f, 20f, 30f }; Vector3 halfBox = new Vector3(BodyW * 0.5f, (High - Low) * 0.5f, BodyL * 0.5f);
            for (int i = 0; i < last; i += 40)
                foreach (float lane in new[] { -half * 0.5f, half * 0.5f })
                    foreach (float turn in turns.SelectMany(t => t == 0f ? new[] { 0f } : new[] { -t, t }))
                    {
                        sent++; Vector3 f0 = Dir(i), f = Quaternion.Euler(0f, turn, 0f) * f0, p = pts[i] + Vector3.Cross(Vector3.up, f0).normalized * lane; if (!Ground(p, 1.5f, out var gh)) continue; p.y = gh.point.y; Vector3 start = p; Quaternion rot = Quaternion.LookRotation(f);
                        for (float run = 0f; run < 90f; run += 0.5f)
                        {
                            Vector3 q = p + f * 0.5f; if (!Ground(q, 1f, out var g1)) break; q.y = g1.point.y; if (q.y < p.y - 1.5f) break;          // (over an edge: in the air)
                            float yF = Ground(q + f * 1.4f, 1f, out var gf) ? gf.point.y : q.y, yB = Ground(q - f * 1.4f, 1f, out var gb) ? gb.point.y : q.y; Quaternion pitch = Quaternion.LookRotation((f * 2.8f + Vector3.up * Mathf.Clamp(yF - yB, -1.5f, 1.5f)).normalized);
                            Vector3 mid = Vector3.up * ((Low + High) * 0.5f), from = p + mid, to = q + mid; Vector3 d = to - from; RaycastHit best = default; bool any = false;
                            foreach (var h in Physics.BoxCastAll(from, halfBox, d.normalized, pitch, d.magnitude, solid, QueryTriggerInteraction.Ignore))
                            {
                                if (Skip(h.collider) || h.distance <= 0f && h.point == Vector3.zero || Mathf.Abs(h.normal.y) > 0.7f) continue; Vector3 nf = h.normal; nf.y = 0f; if (Vector3.Dot(nf.normalized, f) > -0.17f) continue;   // (sliding along it, or away from it)
                                if (!any || h.distance < best.distance) { best = h; any = true; }
                            }
                            rot = pitch;
                            if (any)
                            {
                                int k = 0; float bd = 1e9f; for (int z = 0; z < pts.Count; z += 5) { float dd = (new Vector2(pts[z].x - best.point.x, pts[z].z - best.point.z)).sqrMagnitude; if (dd < bd) { bd = dd; k = z; } }
                                Vector3 nn = best.normal; nn.y = 0f; Vector3 rr = Vector3.Cross(Vector3.up, Dir(k)).normalized;
                                met.Add(new Meet { what = NameOf(best.collider), c = best.collider, at = best.point, start = start, dir = f, off = Vector3.Angle(f, -nn), leave = Mathf.Abs(Vector3.SignedAngle(Dir(k), f, Vector3.up)), run = run, wp = wps[k], side = Vector3.Dot(best.point - pts[k], rr) }); break;
                            }
                            p = q;
                        }
                    }
            string Kind(Meet m) => m.off < 30f ? "square" : m.off < 60f ? "slanting" : "along";
            log.AppendLine($"  2. sent off {sent} times, met something {met.Count} times. Square = within 30 degrees of head on (at {Mph:0} mph {S(Mph * Mathf.Cos(30f * Mathf.Deg2Rad), "0")} mph and more into the face)");
            foreach (var g in met.GroupBy(m => m.what).OrderByDescending(g => g.Count(m => Kind(m) == "square"))) log.AppendLine($"     {g.Key}: {g.Count()} times; square {g.Count(m => Kind(m) == "square")}, slanting {g.Count(m => Kind(m) == "slanting")}, along {g.Count(m => Kind(m) == "along")}; left the road's direction by less than 25 degrees and met it squarely: {g.Count(m => m.leave < 25f && m.off < 30f)}");
            var bad = met.Where(m => m.leave < 25f && m.off < 45f).GroupBy(m => m.c).Select(g => (g: g.OrderBy(m => m.off).First(), n: g.Count(), square: g.Count(m => m.off < 30f))).OrderByDescending(q => q.square).ThenByDescending(q => q.n).ToList();
            log.AppendLine($"     THINGS THAT STOP A CAR LEAVING THE ROAD AT UNDER 25 DEGREES: {bad.Count}");
            foreach (var q in bad.Take(40)) log.AppendLine($"       {q.g.what}: waypoint {q.g.wp}, {S(Mathf.Abs(q.g.side) - half)} m off the edge {(q.g.side < 0f ? "left" : "right")}, {q.n} paths ({q.square} square), squarest {S(q.g.off, "0")} degrees off head on, {S(Mph * Mathf.Cos(q.g.off * Mathf.Deg2Rad), "0")} of {Mph:0} mph into it, path {S(q.g.leave, "0")} degrees to the road, {S(q.g.run, "0")} m after leaving, hit at {q.g.at:F1}");
            var ev = new List<string>(); int no = 0;
            foreach (var q in bad.Take(12))
            {
                no++; foreach (float back in new[] { 30f, 9f })
                {
                    Vector3 e = q.g.at - q.g.dir * (Mathf.Min(back, q.g.run + 2f)); if (Ground(e, 3f, out var ge)) e.y = ge.point.y + 1.15f; Vector3 l = q.g.at;
                    ev.Add($"{{\"name\":\"n{no}_{back:0}\",\"mode\":\"world\",\"wp\":{q.g.wp},\"dir\":1,\"back\":0,\"ahead\":0,\"fov\":55,\"eye\":[{S(e.x, "0.00")},{S(e.y, "0.00")},{S(e.z, "0.00")}],\"look\":[{S(l.x, "0.00")},{S(l.y, "0.00")},{S(l.z, "0.00")}]}}");
                }
            }
            eyes.Add($"{{\"id\":\"{scene}\",\"eyes\":[{string.Join(",", ev)}]}}");
        }
    }
}
