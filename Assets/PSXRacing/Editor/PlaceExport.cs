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
    /// The colliders of a stage round one waypoint, in the file TileCatch and SweepSafe read (the city's come from the tiles):
    /// PSX_PLACES="BlueRidge:244,BlueRidge:856", PSX_PLACES_OUT=folder. The scene is opened, read and not saved. Meshes and boxes
    /// within 130 m, their triangles within 45 m of the lap line; the lap line 120 m to both sides, the place is its point 61.
    /// </summary>
    public static class PlaceExport
    {
        /// <summary>HOW ABRUPTLY DOES A REAL ROAD TURN UP? Whole laps (PSX_KINK_SCENES), five lines in the lanes, the ground under a wheel read
        /// every step at 40, 80 and 120 mph, against the plane that wheel has been riding on (which follows at 90 degrees a second, as
        /// CarController.Curb.cs has it). PSX_KINKS_OUT: file.</summary>
        public static void Kinks()
        {
            var log = new StringBuilder(); string S(float f) => f.ToString("0.0", CultureInfo.InvariantCulture);
            foreach (string scene in System.Environment.GetEnvironmentVariable("PSX_KINK_SCENES").Split(','))
            {
                EditorSceneManager.OpenScene($"Assets/PSXRacing/Scenes/{scene}.unity"); Physics.SyncTransforms(); var path = Object.FindAnyObjectByType<TrackPath>(FindObjectsInactive.Include); if (path == null) { log.AppendLine(scene + ": no lap"); continue; } var way = path.waypoints; int n = way.Length; float half = path.roadWidth * 0.5f;
                // the lap in steps of 0.25 m
                var pts = new List<Vector3>(); var wps = new List<int>(); for (int i = 0; i < (path.HasEnds ? n - 1 : n); i++) { Vector3 a = way[i], b = way[(i + 1) % n]; int m = Mathf.Max(1, Mathf.RoundToInt((b - a).magnitude / 0.25f)); for (int k = 0; k < m; k++) { pts.Add(Vector3.Lerp(a, b, k / (float)m)); wps.Add(i); } }
                log.AppendLine($"{scene}: lap {S(pts.Count * 0.25f)} m, road {S(path.roadWidth)} m wide"); var over = new List<(float ang, int wp, float lat, float mph, string on, float rise)>(); float steepest = 0f; int steepAt = 0; int gone = 0;
                foreach (float lat in new[] { -half + 0.6f, -half * 0.5f, 0f, half * 0.5f, half - 0.6f })
                {
                    // the ground once along the whole line
                    var nrm = new Vector3[pts.Count]; var ys = new float[pts.Count]; var road = new bool[pts.Count]; var on = new string[pts.Count];
                    for (int i = 0; i < pts.Count; i++) { Vector3 f = pts[Mathf.Min(i + 2, pts.Count - 1)] - pts[Mathf.Max(0, i - 2)]; Vector3 o = pts[i] + Vector3.Cross(Vector3.up, f).normalized * lat; if (Physics.Raycast(o + Vector3.up * 1.2f, Vector3.down, out var h, 3f, ~((1 << 2) | (1 << 9)), QueryTriggerInteraction.Ignore)) { nrm[i] = h.normal; ys[i] = h.point.y; road[i] = h.collider.gameObject.layer == 8; on[i] = h.collider.name; float g = Vector3.Angle(h.normal, Vector3.up); if (road[i] && g > steepest) { steepest = g; steepAt = wps[i]; } } else { nrm[i] = Vector3.zero; gone++; } }
                    foreach (float mph in new[] { 40f, 80f, 120f })
                    {
                        float step = mph * 0.44704f / 60f / 0.25f; Vector3 ride = nrm.First(q => q != Vector3.zero); float last = ys[0];
                        for (float x = 0f; x < pts.Count; x += step) { int i = (int)x; if (nrm[i] == Vector3.zero) continue; ride = Vector3.RotateTowards(ride, nrm[i], 1.5f * Mathf.Deg2Rad, 0f); float ang = Vector3.Angle(ride, nrm[i]); if (ang > 4f) over.Add((ang, wps[i], lat, mph, on[i], ys[i] - last)); last = ys[i]; }
                    }
                }
                log.AppendLine($"  steepest triangle of the road {S(steepest)} degrees at waypoint {steepAt}; {gone} readings without ground");
                foreach (float mph in new[] { 40f, 80f, 120f }) { var o = over.Where(q => q.mph == mph).ToList(); log.AppendLine($"  {mph} mph: steps more than 4 degrees off the plane ridden {o.Count}, 6: {o.Count(q => q.ang > 6f)}, 8: {o.Count(q => q.ang > 8f)}, 12: {o.Count(q => q.ang > 12f)}"); }
                foreach (var g in over.Where(q => q.ang > 6f).GroupBy(q => (q.wp / 3, q.lat)).OrderByDescending(g => g.Max(q => q.ang)).Take(10)) { var q = g.OrderByDescending(z => z.ang).First(); log.AppendLine($"    waypoint {q.wp}, {S(q.lat)} m from the line, {q.mph} mph: {S(q.ang)} degrees on {q.on}, the ground {S(q.rise * 100f)} cm higher than a step before"); }
                File.WriteAllText(System.Environment.GetEnvironmentVariable("PSX_KINKS_OUT"), log.ToString());
            }
            log.AppendLine("done"); File.WriteAllText(System.Environment.GetEnvironmentVariable("PSX_KINKS_OUT"), log.ToString()); EditorApplication.Exit(0);
        }

        /// <summary>WHAT DOES A CAR'S SIDE MEET ALONG A WALL? Whole laps (PSX_KINK_SCENES), both sides, a level ray every 0.1 m at seven heights
        /// from 0.3 to 1.2 m, the nearest solid counts. A bulge: the face comes out against the way by 12 cm and more, somewhere steeper
        /// than 1 in 1 over 10 cm (a car that leans on the wall meets it with its nose). PSX_KINKS_OUT: file.</summary>
        public static void Bulges()
        {
            var log = new StringBuilder(); string S(float x, string f = "0.0") => x.ToString(f, CultureInfo.InvariantCulture); float[] hs = { 0.3f, 0.45f, 0.6f, 0.75f, 0.9f, 1.05f, 1.2f };
            foreach (string scene in System.Environment.GetEnvironmentVariable("PSX_KINK_SCENES").Split(','))
            {
                if (!File.Exists($"Assets/PSXRacing/Scenes/{scene}.unity")) { log.AppendLine(scene + ": no scene here"); continue; }
                EditorSceneManager.OpenScene($"Assets/PSXRacing/Scenes/{scene}.unity"); Physics.SyncTransforms(); var path = Object.FindAnyObjectByType<TrackPath>(FindObjectsInactive.Include); if (path == null) { log.AppendLine(scene + ": no lap"); continue; } var way = path.waypoints; int n = way.Length; float half = path.roadWidth * 0.5f, reach = half + 5f;
                var pts = new List<Vector3>(); var dir = new List<Vector3>(); var wps = new List<int>(); for (int i = 0; i < (path.HasEnds ? n - 1 : n); i++) { Vector3 a = way[i], b = way[(i + 1) % n]; int m = Mathf.Max(1, Mathf.RoundToInt((b - a).magnitude / 0.1f)); for (int k = 0; k < m; k++) { pts.Add(Vector3.Lerp(a, b, k / (float)m)); dir.Add((b - a).normalized); wps.Add(i); } }
                var all = new List<(int wp, string side, string way, float cm, float len, float steep, string on, float off)>(); float walled = 0f;
                foreach (int sd in new[] { -1, 1 })
                {
                    var face = new float[pts.Count]; var on = new string[pts.Count];
                    for (int i = 0; i < pts.Count; i++)
                    {
                        // (the ray stands square to the way as it runs over 4 m, so a bend of the line is not a step of the wall)
                        Vector3 f = pts[Mathf.Min(i + 20, pts.Count - 1)] - pts[Mathf.Max(0, i - 20)]; f.y = 0f; Vector3 r = Vector3.Cross(Vector3.up, f).normalized * sd; face[i] = 99f; on[i] = "";
                        foreach (float h in hs) if (Physics.Raycast(pts[i] + Vector3.up * h, r, out var hit, reach, 1 << 9, QueryTriggerInteraction.Ignore) && hit.distance < face[i]) { face[i] = hit.distance; on[i] = hit.collider.name; }
                        if (face[i] < 99f) walled += 0.1f;
                    }
                    foreach (int w in new[] { 1, -1 })
                    {
                        int N = pts.Count; float At(int q) => face[w > 0 ? q : N - 1 - q];
                        for (int q = 0; q + 1 < N; q++)
                        {
                            if (At(q) > 98f || At(q + 1) > 98f || At(q + 1) > At(q) - 0.012f) continue; int j = q; float steep = 0f; while (j + 1 < N && At(j + 1) < At(j) - 0.005f) { steep = Mathf.Max(steep, At(j) - At(j + 1)); j++; }
                            float o = At(q) - At(j); if (o > 0.12f && steep > 0.1f) all.Add((wps[w > 0 ? j : N - 1 - j], sd < 0 ? "left" : "right", w > 0 ? "forward" : "backward", o * 100f, (j - q) * 0.1f, Mathf.Atan2(steep, 0.1f) * Mathf.Rad2Deg, on[w > 0 ? j : N - 1 - j], At(j) - half)); q = j;
                        }
                    }
                }
                log.AppendLine($"{scene}: lap {S(pts.Count * 0.1f)} m, road {S(path.roadWidth)} m wide, a solid within 5 m of the road's edge along {S(walled)} m (both sides added); bulges of 12 cm and more, steeper than 45 degrees: {all.Count}, over 25 cm {all.Count(q => q.cm > 25f)}, over 50 cm {all.Count(q => q.cm > 50f)}; nearer than 1.5 m to the road's edge {all.Count(q => q.off < 1.5f)}");
                foreach (var g in all.GroupBy(q => (q.side, q.way)).OrderBy(g => g.Key.side)) log.AppendLine($"  {g.Key.side}, {g.Key.way}: {g.Count()}; on " + string.Join(", ", g.GroupBy(q => System.Text.RegularExpressions.Regex.Replace(q.on, "[0-9_-]+$", "")).OrderByDescending(z => z.Count()).Take(6).Select(z => $"{z.Key} {z.Count()}")));
                foreach (var q in all.OrderByDescending(q => q.cm).Take(25)) log.AppendLine($"    waypoint {q.wp}, {q.side}, {q.way}: {S(q.cm, "0")} cm out over {S(q.len)} m, steepest {S(q.steep, "0")} degrees, {S(q.off)} m off the road's edge, {q.on}");
                File.WriteAllText(System.Environment.GetEnvironmentVariable("PSX_KINKS_OUT"), log.ToString()); System.Console.WriteLine("[Bulges] " + scene + " read");
            }
            log.AppendLine("done"); File.WriteAllText(System.Environment.GetEnvironmentVariable("PSX_KINKS_OUT"), log.ToString()); EditorApplication.Exit(0);
        }

        static string F(float f) => f.ToString("0.0000", CultureInfo.InvariantCulture);
        public static void Run()
        {
            string dir = System.Environment.GetEnvironmentVariable("PSX_PLACES_OUT"); string open = ""; int bad = 0; var log = new StringBuilder();
            foreach (string job in System.Environment.GetEnvironmentVariable("PSX_PLACES").Split(','))
            {
                string scene = job.Split(':')[0]; int wp = int.Parse(job.Split(':')[1]); if (scene != open) { EditorSceneManager.OpenScene($"Assets/PSXRacing/Scenes/{scene}.unity"); open = scene; }
                var path = Object.FindAnyObjectByType<TrackPath>(FindObjectsInactive.Include); var way = path.waypoints; int n = way.Length; Vector3 W(int i) => path.HasEnds ? way[Mathf.Clamp(i, 0, n - 1)] : way[((i % n) + n) % n];
                // the line in steps of 2 m, the place its point 61
                var line = new List<Vector3> { W(wp) }; int a = wp; Vector3 p = W(wp); while (line.Count < 75) { float left = 2f; while (left > (W(a + 1) - p).magnitude) { left -= (W(a + 1) - p).magnitude; p = W(++a); if (a > wp + 400) break; } p += (W(a + 1) - p).normalized * left; line.Add(p); if (a > wp + 400) break; }
                a = wp; p = W(wp); int back = 0; while (back < 60) { float left = 2f; while (left > (W(a - 1) - p).magnitude) { left -= (W(a - 1) - p).magnitude; p = W(--a); if (a < wp - 400) break; } p += (W(a - 1) - p).normalized * left; line.Insert(0, p); back++; if (a < wp - 400) break; }
                Vector3 at = W(wp); var got = new List<(string name, int layer, Vector3 o, Vector3[] v, int[] t)>(); int tris = 0;
                foreach (var c in Object.FindObjectsByType<Collider>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (c.isTrigger || c.attachedRigidbody != null || c.gameObject.layer == 2) continue; Mesh m = null; Matrix4x4 to = c.transform.localToWorldMatrix; Vector3[] v; int[] t;
                    if (c is MeshCollider mc) { m = mc.sharedMesh; if (m == null) continue; v = m.vertices.Select(q => to.MultiplyPoint3x4(q)).ToArray(); t = m.triangles; }
                    else if (c is BoxCollider b) { v = Enumerable.Range(0, 8).Select(i => to.MultiplyPoint3x4(b.center + Vector3.Scale(b.size * 0.5f, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f)))).ToArray(); t = new[] { 0, 2, 1, 1, 2, 3, 5, 7, 4, 4, 7, 6, 4, 6, 0, 0, 6, 2, 1, 3, 5, 5, 3, 7, 2, 6, 3, 3, 6, 7, 4, 0, 5, 5, 0, 1 }; }
                    else continue;
                    if (to.determinant < 0f) for (int i = 0; i + 2 < t.Length; i += 3) (t[i + 1], t[i + 2]) = (t[i + 2], t[i + 1]);
                    var bounds = new Bounds(v[0], Vector3.zero); foreach (var q in v) bounds.Encapsulate(q); if (bounds.SqrDistance(at) > 130f * 130f) continue;
                    var keep = new List<int>();
                    for (int i = 0; i + 2 < t.Length; i += 3) { var tb = new Bounds(v[t[i]], Vector3.zero); tb.Encapsulate(v[t[i + 1]]); tb.Encapsulate(v[t[i + 2]]); bool near = false; for (int k = 0; k < line.Count && !near; k += 4) near = tb.SqrDistance(line[k]) < 45f * 45f; if (near) { keep.Add(t[i]); keep.Add(t[i + 1]); keep.Add(t[i + 2]); } }
                    if (keep.Count == 0) continue; var map = new Dictionary<int, int>(); var nv = new List<Vector3>(); Vector3 o = new Vector3(Mathf.Round(at.x), Mathf.Round(at.y), Mathf.Round(at.z)); for (int i = 0; i < keep.Count; i++) { if (!map.TryGetValue(keep[i], out int id)) { id = nv.Count; nv.Add(v[keep[i]] - o); map[keep[i]] = id; } keep[i] = id; }
                    got.Add((c.name, c.gameObject.layer, o, nv.ToArray(), keep.ToArray())); tris += keep.Count / 3;
                }
                string f = Path.Combine(dir, $"{scene}_{wp}");
                using (var w = new BinaryWriter(File.Create(f + ".bin"))) { w.Write(got.Count); foreach (var g in got) { var s = Encoding.UTF8.GetBytes(g.name); w.Write(s.Length); w.Write(s); w.Write(g.layer); w.Write(g.o.x); w.Write(g.o.y); w.Write(g.o.z); w.Write(g.v.Length); foreach (var q in g.v) { w.Write(q.x); w.Write(q.y); w.Write(q.z); } w.Write(g.t.Length); foreach (int i in g.t) w.Write(i); } }
                File.WriteAllLines(f + ".txt", new[] { $"# {scene}, waypoint {wp} of {n}, road {path.roadWidth} m wide; the place is point 61" }.Concat(line.Select(q => $"{F(q.x)} {F(q.y)} {F(q.z)}")));
                log.AppendLine($"{scene} {wp}: {got.Count} colliders, {tris} triangles, {line.Count} points: " + string.Join(", ", got.GroupBy(g => g.name + "/" + g.layer).Select(g => g.Key + " " + g.Sum(q => q.t.Length / 3)))); if (line.Count != 135) bad++;
            }
            File.WriteAllText(Path.Combine(dir, "places.log"), log.ToString()); Debug.Log("[PlaceExport]\n" + log); EditorApplication.Exit(bad);
        }
    }
}
