using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ROAD JOINTS WITHOUT WALLS, read off finished tiles (perf4-1225): which faces <see cref="CityRoadJoints.Buried"/> takes out
    /// of the road colliders of whole courses, and that it takes nothing else. Reads tiles, writes a text; no scene, no physics
    /// (tools/citysim.ps1 -Method PSXRacing.EditorTools.RoadJointsCheck.Run runs it without Unity).
    ///   PSX_RJ_DIR    a bake's folder (t*.bin)
    ///   PSX_RJ_TILES  "tx,tz tx,tz .." or x0:x1,z0:z1; empty: every tile within one of the courses in Resources/CityTracks
    ///   PSX_RJ_OUT    the text; beside it OUT.tris = "tx tz triangle" for each face taken out
    /// </summary>
    public static class RoadJointsCheck
    {
        public static void Run()
        {
            int code = 1; string to = Env("PSX_RJ_OUT") ?? Path.Combine(Path.GetTempPath(), "roadjoints.txt");
            try { string s = Text(out int bad); File.WriteAllText(to, s); Debug.Log(s); code = bad == 0 ? 0 : 1; }
            catch (Exception e) { File.WriteAllText(to, "FAIL " + e); Debug.LogException(e); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static string Env(string k) { var v = Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? null : v; }

        /// <summary>The route's points in a course file, read plainly ("pts":[x,z,x,z,..] of its "route").</summary>
        static float[] Points(string file)
        {
            string s = File.ReadAllText(file); int r = s.IndexOf("\"route\"", StringComparison.Ordinal), p = s.IndexOf("\"pts\"", r, StringComparison.Ordinal), a = s.IndexOf('[', p), b = s.IndexOf(']', a);
            var q = s.Substring(a + 1, b - a - 1).Split(','); var v = new float[q.Length];
            for (int i = 0; i < v.Length; i++) v[i] = float.Parse(q[i].Trim(), CultureInfo.InvariantCulture);
            return v;
        }

        static SortedDictionary<string, HashSet<Vector2Int>> Tiles()
        {
            var r = new SortedDictionary<string, HashSet<Vector2Int>>(StringComparer.Ordinal);
            string list = Env("PSX_RJ_TILES");
            if (list != null)
            {
                var h = r["list"] = new HashSet<Vector2Int>();
                foreach (var q in list.Split(new[] { ' ', ';' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var p = q.Split(','); var x = p[0].Split(':'); var z = p[1].Split(':');
                    for (int tx = int.Parse(x[0]); tx <= int.Parse(x[x.Length - 1]); tx++) for (int tz = int.Parse(z[0]); tz <= int.Parse(z[z.Length - 1]); tz++) h.Add(new Vector2Int(tx, tz));
                }
                return r;
            }
            foreach (var f in Directory.GetFiles(Env("PSX_RJ_COURSES") ?? "Assets/PSXRacing/Resources/CityTracks", "*.json"))
            {
                var pts = Points(f); var h = r[Path.GetFileNameWithoutExtension(f)] = new HashSet<Vector2Int>();
                int n = pts.Length / 2;
                for (int i = 0; i < n; i++)
                {
                    var a = new Vector2(pts[2 * i], pts[2 * i + 1]); var b = new Vector2(pts[2 * ((i + 1) % n)], pts[2 * ((i + 1) % n) + 1]);
                    if (i == n - 1 && (b - a).magnitude > 400f) b = a;   // (a sprint does not close)
                    for (float s = 0f; s < 1f; s += 16f / Mathf.Max((b - a).magnitude, 16f))
                    {
                        var p = Vector2.Lerp(a, b, s); int tx = Mathf.FloorToInt(p.x / CityMeshes.TileSize), tz = Mathf.FloorToInt(p.y / CityMeshes.TileSize);
                        for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++) h.Add(new Vector2Int(tx + dx, tz + dz));
                    }
                }
            }
            return r;
        }

        /// <summary>One tile's count. n: 0 a tile, 1 with a road, triangles facing 2 up, 3 down, 4 upright, 5 taken out, and after it 6 up, 7 down, 8 upright.</summary>
        sealed class Count { public readonly long[] n = new long[9]; public long bytes, whole; }

        static string Text(out int bad)
        {
            bad = 0; var ci = CultureInfo.InvariantCulture; var sb = new StringBuilder(); string dir = Env("PSX_RJ_DIR");
            if (dir == null || !Directory.Exists(dir)) { bad = 1; return "FAIL no folder PSX_RJ_DIR"; }
            var tris = new StringBuilder(); var seen = new Dictionary<Vector2Int, Count>(); var clock = new System.Diagnostics.Stopwatch(); double worst = 0;
            sb.AppendLine("tiles from " + dir);
            if (Env("PSX_RJ_OVERTOP") is string ot) { CityRoadJoints.OverTopM = double.Parse(ot, ci); sb.AppendLine("the road over a face at most " + ot + " m over its top"); }
            foreach (var kv in Tiles())
            {
                var S = new long[9]; int missing = 0;
                foreach (var t in kv.Value)
                {
                    if (!seen.TryGetValue(t, out var c)) seen[t] = c = One(dir, t, sb, tris, clock, ref worst, ref bad);
                    if (c == null) { missing++; continue; }
                    for (int i = 0; i < 9; i++) S[i] += c.n[i];
                }
                bool ok = S[2] == S[6] && S[3] == S[7] && S[4] - S[5] == S[8]; if (!ok) bad++;
                sb.AppendLine($"{(ok ? "OK  " : "FAIL")} {kv.Key}: {S[0]} tiles ({S[1]} with a road, {missing} not in the bake); triangles facing up {S[2]} -> {S[6]}, down {S[3]} -> {S[7]}, upright {S[4]} -> {S[8]} ({S[5]} taken out)");
            }
            int n = 0, copies = 0; long all = 0, most = 0, whole = 0;
            foreach (var c in seen.Values) { if (c == null) continue; n++; if (c.bytes > 0) { copies++; all += c.bytes; whole += c.whole; most = Math.Max(most, c.bytes); } }
            sb.AppendLine(string.Format(ci, "together {0} different tiles, {1} of them need a copy: {2:0} KB on average ({6:0} with every corner), {3:0} KB at most; the test itself {4:0.00} ms a tile, {5:0.0} at most", n, copies, copies > 0 ? all / 1024.0 / copies : 0, most / 1024.0, n > 0 ? clock.Elapsed.TotalMilliseconds / n : 0, worst, copies > 0 ? whole / 1024.0 / copies : 0));
            sb.AppendLine(bad == 0 ? "OK every triangle but the ones named is as it was, corner by corner" : "FAIL " + bad);
            File.WriteAllText((Env("PSX_RJ_OUT") ?? Path.Combine(Path.GetTempPath(), "roadjoints.txt")) + ".tris", tris.ToString());
            return sb.ToString();
        }

        static Count One(string dir, Vector2Int t, StringBuilder sb, StringBuilder tris, System.Diagnostics.Stopwatch clock, ref double worst, ref int bad)
        {
            if (!File.Exists(CityTileCache.PathOf(dir, t.x, t.y))) return null;
            var dec = CityTileCache.Read(dir, t.x, t.y, false);
            if (dec.error != null) { sb.AppendLine($"FAIL tile {t.x},{t.y}: {dec.error}"); bad++; return null; }
            dec.Release(); var c = new Count(); c.n[0] = 1; var own = Road(dir, t);
            if (own.v != null)
            {
                c.n[1] = 1; var v = own.v; var was = own.ix; var ix = (int[])was.Clone(); var outs = new List<int>();
                double t0 = clock.Elapsed.TotalMilliseconds; clock.Start(); CityRoadJoints.Buried(own, i => { clock.Stop(); var q = Road(dir, new Vector2Int(t.x + i % 3 - 1, t.y + i / 3 - 1)); q.org = new Vector3((i % 3 - 1) * CityMeshes.TileSize, 0f, (i / 3 - 1) * CityMeshes.TileSize); clock.Start(); return q; }, outs); clock.Stop(); outs.Sort(); double took = clock.Elapsed.TotalMilliseconds - t0; worst = Math.Max(worst, took); if (took > 40.0) sb.AppendLine(FormattableString.Invariant($"slow tile {t.x},{t.y}: {took:0.0} ms, {was.Length / 3} triangles, {outs.Count} out"));
                foreach (int k in outs) { ix[3 * k + 1] = ix[3 * k + 2] = ix[3 * k]; tris.Append(t.x).Append(' ').Append(t.y).Append(' ').Append(k).Append('\n'); }
                var gone = new HashSet<int>(outs); c.n[5] = outs.Count;
                for (int k = 0; 3 * k + 2 < ix.Length; k++)
                {
                    int a = Kind(v, was, k), b = Kind(v, ix, k);
                    if (a >= 0) c.n[2 + a]++; if (b >= 0) c.n[6 + b]++;
                    // only an upright one may be gone, and every other one is what it was, corner by corner
                    bool same = was[3 * k] == ix[3 * k] && was[3 * k + 1] == ix[3 * k + 1] && was[3 * k + 2] == ix[3 * k + 2];
                    if (gone.Contains(k) ? a != 2 || b != -1 : !same) { if (bad++ < 10) sb.AppendLine($"FAIL tile {t.x},{t.y} triangle {k}: was kind {a}, is {b}"); }
                }
                if (outs.Count > 0)
                {
                    // the places joined, as the copy has them: the same place at every corner, to the bit
                    var jv = (Vector3[])v.Clone(); var ji = (int[])ix.Clone(); int nj = CityRoadJoints.Weld(jv, jv.Length, ji, ji.Length);
                    for (int i = 0; i < ix.Length; i++) { Vector3 p = v[ix[i]], q = jv[ji[i]]; if (ji[i] < 0 || ji[i] >= nj || BitConverter.SingleToInt32Bits(p.x) != BitConverter.SingleToInt32Bits(q.x) || BitConverter.SingleToInt32Bits(p.y) != BitConverter.SingleToInt32Bits(q.y) || BitConverter.SingleToInt32Bits(p.z) != BitConverter.SingleToInt32Bits(q.z)) { if (bad++ < 10) sb.AppendLine($"FAIL tile {t.x},{t.y} corner {i}: another place after joining"); } }
                    c.bytes = nj * 12L + ix.Length * (nj <= 65535 ? 2L : 4L);
                    c.whole = v.Length * 12L + ix.Length * (v.Length <= 65535 ? 2L : 4L);
                }
            }
            return c;
        }

        static readonly Dictionary<Vector2Int, CityRoadJoints.Sheet> roads = new Dictionary<Vector2Int, CityRoadJoints.Sheet>(); static readonly Queue<Vector2Int> order = new Queue<Vector2Int>();
        /// <summary>A tile's road as plain numbers, read off its file (no places: no road, or no tile).</summary>
        static CityRoadJoints.Sheet Road(string dir, Vector2Int t)
        {
            if (roads.TryGetValue(t, out var r)) return r;
            if (File.Exists(CityTileCache.PathOf(dir, t.x, t.y)))
            {
                var tm = CityTileCache.Apply(CityTileCache.Read(dir, t.x, t.y, false)); var m = tm?.roads;
                if (m != null) { r.v = m.vertices; r.nv = r.v.Length; var all = new List<int>(); for (int s = 0; s < m.subMeshCount; s++) all.AddRange(m.GetTriangles(s)); r.ix = all.ToArray(); r.ni = r.ix.Length; }
                if (tm != null) foreach (var q in new[] { tm.ground, tm.roads, tm.barriers, tm.kerbs, tm.water, tm.banks, tm.buildings, tm.buildingCollider, tm.lampPosts, tm.guardrails, tm.structure, tm.medianPlants, tm.noiseWalls, tm.rail })
                    if (q != null) UnityEngine.Object.DestroyImmediate(q);
            }
            roads[t] = r; order.Enqueue(t); if (order.Count > 60) roads.Remove(order.Dequeue());
            return r;
        }

        /// <summary>0 facing up, 1 down, 2 upright, -1 no area.</summary>
        static int Kind(Vector3[] v, int[] ix, int k)
        {
            Vector3 a = v[ix[3 * k]], n = Vector3.Cross(v[ix[3 * k + 1]] - a, v[ix[3 * k + 2]] - a); float m = n.magnitude;
            if (m < 1e-12f) return -1;
            return Mathf.Abs(n.y) < CityRoadJoints.UprightNy * m ? 2 : n.y > 0f ? 0 : 1;
        }
    }
}
