using System; using System.IO; using System.Collections.Generic; using System.Globalization; using System.Linq; using System.Text;
using UnityEngine;
using PSXRacing.City;
namespace PSXRacing.EditorTools
{
    public static partial class CityRefSpots
    {
        /// <summary>(MEDIANS-1224) The raised medians that run over a bridge deck, by union run, and what lies in the strip.</summary>
        public static void DeckIslands()
        {
            var inv = CultureInfo.InvariantCulture; int code = 0; string dir = FcEnv("PSX_BW_DIR"), tag = FcEnv("PSX_BW_TAG") ?? "x"; var go = new GameObject("di");
            try
            {
                var map = CityMap.Get(); var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll(); var trims = world.NodeTrims; var noBld = new Dictionary<long, List<CityBuildings.B>>();
                var race = new HashSet<int>(); foreach (var r in map.routes) foreach (int x in r.edges) race.Add(x);
                var o = new StringBuilder("edge\tside\tnb\ts0\ts1\tdeckm\tgap0\tgapm\tgap1\tkind\tsolid\trace\tx\tz\tname\n");
                for (int ei = 0; ei < map.edges.Length; ei++)
                {
                    var l = trims.unions?[ei]; if (l == null) continue; var e = map.edges[ei];
                    foreach (var u in l)
                    {
                        if (!u.owner) continue; float dm = 0f, g0 = 1e9f, g1 = 0f, gs = 0f, sm = 0f; int n = 0;
                        for (float s = u.s0 + 0.5f; s < u.s1; s += 1f)
                        {
                            if (!e.ElevatedAt(s)) continue; dm += 1f; var p = e.PointAt(s); var q = map.edges[u.nb]; CityElevation.ProjectOn(q, p, out float t);
                            CityMeshes.LaneExtents(map, trims, e, s, out float hL, out float hR); CityMeshes.LaneExtents(map, trims, q, t, out float oL, out float oR);
                            var pq = q.PointAt(t); var tq = q.TangentAt(t); float c = Vector2.Dot(p - pq, new Vector2(-tq.y, tq.x)); float g = (p - pq).magnitude - (u.side > 0 ? hR : hL) - (c > 0f ? oR : oL); g0 = Mathf.Min(g0, g); g1 = Mathf.Max(g1, g); gs += g; sm += s; n++;
                        }
                        if (n < 2) continue; var m = e.PointAt(sm / n);
                        o.Append(string.Format(inv, "{0}\t{1}\t{2}\t{3:0.0}\t{4:0.0}\t{5:0}\t{6:0.0}\t{7:0.0}\t{8:0.0}\t{9}\t{10}\t{11}\t{12:0}\t{13:0}\t{14}\n", ei, u.side, u.nb, u.s0, u.s1, dm, g0, gs / n, g1, u.median, CityMeshes.UnionDrawsSolid(u) ? 1 : 0, race.Contains(ei) ? 1 : 0, m.x, m.y, e.name));
                    }
                }
                File.WriteAllText(Path.Combine(dir, "bridgewall_" + tag + ".txt"), typeof(CityMeshes).GetField("bridgeWallLog", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).GetValue(null) + " | " + string.Join(" ", ((Dictionary<int, List<int>>)typeof(CityMeshes).GetField("bridgeOwnOf", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).GetValue(null)).Select(k => k.Key + ":" + string.Join(",", k.Value))));
                File.WriteAllText(Path.Combine(dir, "deckislands_" + tag + ".tsv"), o.ToString());
                var L = new StringBuilder();
                foreach (var w in (FcEnv("PSX_DI_AT") ?? "").Split(';'))
                {
                    if (w.Length == 0) continue; var c = w.Split(','); var P = new Vector2(float.Parse(c[0], inv), float.Parse(c[1], inv)); const float T = CityMeshes.TileSize;
                    L.Append("AT " + w + "\n");
                    for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++)
                    {
                    var tm = CityMeshes.Build(map, trims, noBld, Mathf.FloorToInt(P.x / T) + dx, Mathf.FloorToInt(P.y / T) + dz); if (tm == null) continue; L.Append($" tile {dx},{dz}\n");
                    void Look(string nm, Mesh m, CityMeshes.Slot[] sl)
                    {
                        if (m == null) return; var v = m.vertices;
                        for (int s = 0; s < m.subMeshCount; s++)
                        {
                            var ix = m.GetTriangles(s);
                            for (int i = 0; i + 2 < ix.Length; i += 3)
                            {
                                Vector3 a = v[ix[i]] + tm.origin, b = v[ix[i + 1]] + tm.origin, d = v[ix[i + 2]] + tm.origin; float den = (b.z - d.z) * (a.x - d.x) + (d.x - b.x) * (a.z - d.z); if (Mathf.Abs(den) < 1e-6f) continue;
                                float u = ((b.z - d.z) * (P.x - d.x) + (d.x - b.x) * (P.y - d.z)) / den, t = ((d.z - a.z) * (P.x - d.x) + (a.x - d.x) * (P.y - d.z)) / den; if (u < 0f || t < 0f || u + t > 1f) continue;
                                L.Append(string.Format(inv, "  {0}/{1} y {2:0.000} {3} tri ({4:0.0},{5:0.00},{6:0.0}) ({7:0.0},{8:0.00},{9:0.0}) ({10:0.0},{11:0.00},{12:0.0})\n", nm, sl != null ? sl[s].ToString() : s.ToString(), u * a.y + t * b.y + (1 - u - t) * d.y, Vector3.Cross(b - a, d - a).y > 0 ? "up" : "down", a.x, a.y, a.z, b.x, b.y, b.z, d.x, d.y, d.z));
                            }
                        }
                    }
                    Look("roads", tm.roads, tm.roadSlots); Look("ground", tm.ground, tm.groundSlots); Look("kerbs", tm.kerbs, null); Look("bar", tm.barriers, null);
                    }
                }
                File.WriteAllText(Path.Combine(dir, "deckstack_" + tag + ".txt"), L.ToString()); Console.WriteLine("[DI] done");
            }
            catch (Exception ex) { Debug.LogError("[DI] FAILED " + ex); code = 1; }
            UnityEngine.Object.DestroyImmediate(go); if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }
    }
}
