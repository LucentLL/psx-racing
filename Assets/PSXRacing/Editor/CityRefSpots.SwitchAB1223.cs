using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using PSXRacing.City;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// (MEDIANS-1222) PSX_CITY_HALFARMS off against on at every junction it touches: the ground's top surface on a 0.2 m raster within PSX_MC_R (45) metres.
    ///   HOLE     nothing there before, a surface now       NEWHOLE  a surface before, nothing now: must be none
    ///   WALKLOST a sidewalk before, something else now     WALKNEW  the other way round
    ///   DOUBLE   two faces within 3 cm that were not there before.
    /// Out: half_TAG.tsv, a row a place (cells within 1 m), and a line a junction. PSX_MC_DIR, PSX_MC_TAG.
    /// </summary>
    public static partial class CityRefSpots
    {
        public static void RunHalfArmsCensus()
        {
            var inv = CultureInfo.InvariantCulture; int code = 0; string dir = FcEnv("PSX_MC_DIR") ?? "Screenshots/City/medians", tag = FcEnv("PSX_MC_TAG") ?? "x"; Directory.CreateDirectory(dir);
            float rad = FcEnv("PSX_MC_R") != null ? float.Parse(FcEnv("PSX_MC_R"), inv) : 45f; var go = new GameObject("~halfarms"); CityMeshes.ToolsGroundOnly = true; bool was = CityMeshes.HalfArmsOn; McWhole = true;
            try
            {
                var map = CityMap.Get(); var world = go.AddComponent<CityWorld>(); world.EnsureRing(new Vector3(0f, 0f, 0f), 0); world.DropAll(); var noBld = new Dictionary<long, List<CityBuildings.B>>(); float T = CityMeshes.TileSize;
                CityMeshes.HalfArmsOn = true; var trims = CityMeshes.NodeTrims(map); var nodes = new List<int>();
                for (int n = 0; n < map.nodes.Length; n++) foreach (int ei in map.nodeEdges[n]) if (CityMeshes.MpHalfArm(map, trims, map.edges[ei], n)) { nodes.Add(n); break; }
                Console.WriteLine($"[HA] {nodes.Count} junctions"); var tiles = new HashSet<(int, int)>();
                foreach (int n in nodes) { Vector2 p = map.nodes[n]; for (int j = Mathf.FloorToInt((p.y - rad) / T); j <= Mathf.FloorToInt((p.y + rad) / T); j++) for (int i = Mathf.FloorToInt((p.x - rad) / T); i <= Mathf.FloorToInt((p.x + rad) / T); i++) tiles.Add((i, j)); }
                Dictionary<(int, int), McTile> State(bool on)
                {
                    CityMeshes.HalfArmsOn = on; var tr = CityMeshes.NodeTrims(map); var d = new Dictionary<(int, int), McTile>(); foreach (var (i, j) in tiles) { var tm = CityMeshes.Build(map, tr, noBld, i, j); if (tm == null) continue; d[(i, j)] = McRead(tm); McDrop(tm); }
                    Console.WriteLine($"[HA] {(on ? "on" : "off")}: {d.Count} tiles"); return d;
                }
                var A = State(false); var B = State(true); McTile Of(Dictionary<(int, int), McTile> d, float x, float z) => d.TryGetValue((Mathf.FloorToInt(x / T), Mathf.FloorToInt(z / T)), out var t) ? t : null; McTile AtA(float x, float z) => Of(A, x, z); McTile AtB(float x, float z) => Of(B, x, z);
                bool Walk(int slot) => ((CityMeshes.Slot)slot).ToString().IndexOf("alk", StringComparison.Ordinal) >= 0; const float R = 0.2f; var o = new StringBuilder("kind\tnode\tx\tz\ty\tm2\tfrom\tto\n"); var sum = new SortedDictionary<string, (int n, float m2)>(StringComparer.Ordinal); var trans = new Dictionary<(string, string), float>(); string Sl(int k) => k < 0 ? "-" : k == 1000 ? "Rail" : k == 1001 ? "Water" : ((CityMeshes.Slot)k).ToString();
                foreach (int n in nodes)
                {
                    Vector2 c = map.nodes[n]; McTopAll(AtA, c.x + 0.0003f, c.y + 0.0003f, -300f, 900f, out float yn, out _, out _); var cells = new Dictionary<(string, int, int), (float y, int a, int b)>(); int K = Mathf.CeilToInt(rad / R); float walkA = 0f, walkB = 0f;
                    for (int j = -K; j <= K; j++) for (int i = -K; i <= K; i++)
                        {
                            if (i * i + j * j > K * K) continue; float x = c.x + i * R + 0.0003f, z = c.y + j * R + 0.0003f; bool ha = McTopAll(AtA, x, z, yn - 6f, yn + 4f, out float ya, out var ta, out _), hb = McTopAll(AtB, x, z, yn - 6f, yn + 4f, out float yb, out var tb, out _); int sa = ha ? ta.slot : -1, sb = hb ? tb.slot : -1;
                            if (ha && Walk(sa)) walkA += R * R; if (hb && Walk(sb)) walkB += R * R;
                            if (sa != sb) { var k = (Sl(sa), Sl(sb)); trans.TryGetValue(k, out float m); trans[k] = m + R * R; }
                            if (!ha && !hb) continue; if (!ha) cells[("HOLE", i, j)] = (yb, sa, sb); else if (!hb) cells[("NEWHOLE", i, j)] = (ya, sa, sb);
                            else
                            {
                                if (Walk(sa) && !Walk(sb)) cells[("WALKLOST", i, j)] = (yb, sa, sb); else if (Walk(sb) && !Walk(sa)) cells[("WALKNEW", i, j)] = (yb, sa, sb);
                                if (McTopAll(AtB, x, z, yb - 0.03f, yb - 0.0015f, out _, out _, out _) && !McTopAll(AtA, x, z, ya - 0.03f, ya - 0.0015f, out _, out _, out _)) cells[("DOUBLE", i, j)] = (yb, sa, sb);
                            }
                        }
                    var line = new StringBuilder($"[HA] n{n} {string.Format(inv, "{0:0.0}:{1:0.0} walk {2:0} -> {3:0}", c.x, c.y, walkA, walkB)}");
                    foreach (var g in cells.GroupBy(q => q.Key.Item1).OrderBy(q => q.Key, StringComparer.Ordinal))
                    {
                        float tot = 0f; var left = g.ToDictionary(q => (q.Key.Item2, q.Key.Item3), q => q.Value);
                        while (left.Count > 0)
                        {
                            var first = left.First(); var st = new Stack<(int, int)>(); st.Push(first.Key); left.Remove(first.Key); var got = new List<(int i, int j)>();
                            while (st.Count > 0) { var (i, j) = st.Pop(); got.Add((i, j)); for (int dj = -5; dj <= 5; dj++) for (int di = -5; di <= 5; di++) if (left.Remove((i + di, j + dj))) st.Push((i + di, j + dj)); }
                            float m2 = got.Count * R * R; tot += m2; sum.TryGetValue(g.Key, out var s); sum[g.Key] = (s.n + 1, s.m2 + m2);
                            o.Append(string.Format(inv, "{0}\t{1}\t{2:0.0}\t{3:0.0}\t{4:0.00}\t{5:0.00}\t{6}\t{7}\n", g.Key, n, c.x + (float)got.Average(q => q.i) * R, c.y + (float)got.Average(q => q.j) * R, first.Value.y, m2, Sl(first.Value.a), Sl(first.Value.b)));
                        }
                        line.Append(string.Format(inv, "  {0} {1:0.0}", g.Key, tot));
                    }
                    Console.WriteLine(line);
                }
                File.WriteAllText(Path.Combine(dir, $"half_{tag}.tsv"), o.ToString());
                foreach (var k in sum) Console.WriteLine(string.Format(inv, "[HA] {0}: {1} places, {2:0.0} m2", k.Key, k.Value.n, k.Value.m2)); foreach (var k in trans.OrderByDescending(k => k.Value).Take(16)) Console.WriteLine(string.Format(inv, "[HA]   {0} -> {1}: {2:0.0} m2", k.Key.Item1, k.Key.Item2, k.Value));
            }
            catch (Exception ex) { Debug.LogError("[HA] FAILED " + ex); Console.WriteLine("[HA] FAILED " + ex); code = 1; }
            CityMeshes.HalfArmsOn = was; CityMeshes.ToolsGroundOnly = false; McWhole = false; UnityEngine.Object.DestroyImmediate(go); if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }
    }
}
