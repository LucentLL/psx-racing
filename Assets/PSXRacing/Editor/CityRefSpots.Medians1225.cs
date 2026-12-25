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
    // (MEDIANS-143, the owner's slide 20 of 12-22) the islands read off the photos, counted on the built tiles
    public static partial class CityRefSpots
    {
        /// <summary>Every metre of every row of CityMeshes.ApproachStrip.cs, with the switch off and on: what lies on top in the middle of the pair (island, asphalt,
        /// raw ground), how much raw ground shows between the two outer lanes, how high the island stands; and the tiles that change, against the rows' places.
        /// PSX_BW_DIR, PSX_BW_TAG, PSX_SC_OTHER = so many other tiles that must not change.</summary>
        public static void SeamCensus()
        {
            var inv = CultureInfo.InvariantCulture; int code = 0; string dir = FcEnv("PSX_BW_DIR"), tag = FcEnv("PSX_BW_TAG") ?? "x"; int other = int.Parse(FcEnv("PSX_SC_OTHER") ?? "60", inv); var go = new GameObject("sc");
            try
            {
                var map = CityMap.Get(); var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll(); var trims = world.NodeTrims; var noBld = new Dictionary<long, List<CityBuildings.B>>(); const float T = CityMeshes.TileSize;
                var P = new List<(int r, int e, float s, Vector2 p, Vector2 n, float d, float w, float gap)>(); CityMeshes.SeamStations(map, (r, e, s, p, n, d, w, gap) => P.Add((r, e, s, p, n, d, w, gap)));
                long Key(Vector2 m) => ((long)Mathf.FloorToInt(m.y / T) << 32) ^ (uint)Mathf.FloorToInt(m.x / T);
                var G = P.GroupBy(x => Key(x.p + x.n * 0.5f * x.d)).OrderBy(x => x.Key).ToList(); Console.WriteLine($"[SC] {P.Count} m in {P.Select(x => x.r).Distinct().Count()} rows on {G.Count} tiles");
                var res = new Dictionary<int, (char mid, int raw, float h, char twice)>[] { new Dictionary<int, (char, int, float, char)>(), new Dictionary<int, (char, int, float, char)>() }; var at = P.Select((x, i) => (x, i)).ToDictionary(q => q.x, q => q.i); int built = 0;
                foreach (var g in G)
                {
                    int tz = (int)(g.Key >> 32), tx = (int)(uint)g.Key;
                    for (int on = 0; on < 2; on++)
                    {
                        CityMeshes.AppStripOn = on == 1; var tm = CityMeshes.Build(map, trims, noBld, tx, tz); built++; if (tm == null || tm.roads == null) continue;
                        float x0 = g.Min(p => p.p.x) - 25f, x1 = g.Max(p => p.p.x) + 25f, z0 = g.Min(p => p.p.y) - 25f, z1 = g.Max(p => p.p.y) + 25f; var tri = new List<(Vector3 a, Vector3 b, Vector3 c, char k)>();
                        void Add(Mesh m, Func<int, char> kind) { if (m == null) return; var v = m.vertices; for (int s = 0; s < m.subMeshCount; s++) { char k = kind(s); if (k == ' ') continue; var ix = m.GetTriangles(s); for (int i = 0; i + 2 < ix.Length; i += 3) { Vector3 a = v[ix[i]] + tm.origin, b = v[ix[i + 1]] + tm.origin, c = v[ix[i + 2]] + tm.origin; if (Mathf.Max(a.x, Mathf.Max(b.x, c.x)) < x0 || Mathf.Min(a.x, Mathf.Min(b.x, c.x)) > x1 || Mathf.Max(a.z, Mathf.Max(b.z, c.z)) < z0 || Mathf.Min(a.z, Mathf.Min(b.z, c.z)) > z1) continue; if (Mathf.Abs((b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z)) < 1e-5f) continue; tri.Add((a, b, c, k)); } } }
                        Add(tm.roads, s => 'a'); Add(tm.ground, s => tm.groundSlots[s] == CityMeshes.Slot.Ground ? 'g' : 'i'); Add(tm.kerbs, s => 'i');
                        foreach (var x in g)
                        {
                            (char k, float y, char tw) Top(Vector2 q, float y0) { char k = '0', k2 = '0'; float y = float.MinValue, y2 = float.MinValue; foreach (var (A, B, C, kk) in tri) { float den = (B.z - C.z) * (A.x - C.x) + (C.x - B.x) * (A.z - C.z), w0 = ((B.z - C.z) * (q.x - C.x) + (C.x - B.x) * (q.y - C.z)) / den, w1 = ((C.z - A.z) * (q.x - C.x) + (A.x - C.x) * (q.y - C.z)) / den; if (w0 < 0f || w1 < 0f || w0 + w1 > 1f) continue; float h = w0 * A.y + w1 * B.y + (1f - w0 - w1) * C.y; if (Mathf.Abs(h - y0) > 1.2f) continue; if (h > y) { y2 = y; k2 = k; y = h; k = kk; } else if (h > y2) { y2 = h; k2 = kk; } } return (k, y, y - y2 < 0.008f && k2 != k ? k2 : ' '); }
                            float y0 = map.edges[x.e].YAt(x.s); LineModel.Extents(map.edges[x.e], x.s, out _, out float ep); float mid = 0.5f * x.d; if (x.gap < 3f) mid = ep + 0.5f * x.gap; var c = Top(x.p + x.n * mid, y0); int raw = 0; float edge = float.MinValue; for (float d = 0f; d <= x.d; d += 0.25f) { var q = Top(x.p + x.n * d, y0); if (q.k == 'g' || q.k == '0') raw++; }
                            var l = Top(x.p + x.n * (mid - 0.5f * Mathf.Max(x.gap, 1f) - 0.4f), y0); edge = l.y; res[on][at[x]] = (c.k, raw, c.y - edge, c.tw);
                        }
                    }
                }
                var o = new StringBuilder("row\te\ts\tx\tz\tw\tgap\toff\ton\trawOff\trawOn\thOff\thOn\ttwice\tname\n"); int strip = 0, isl0 = 0, isl1 = 0, cutM = 0, cut0 = 0, cut1 = 0, raw0 = 0, raw1 = 0, tw1 = 0;
                for (int i = 0; i < P.Count; i++)
                {
                    if (!res[0].TryGetValue(i, out var a) || !res[1].TryGetValue(i, out var b)) continue; var x = P[i]; var m = x.p + x.n * 0.5f * x.d; bool Isl(char k) => k == 'i'; if (x.w >= 1f) { strip++; if (Isl(a.mid)) isl0++; if (Isl(b.mid)) isl1++; } else if (x.w <= 0f) { cutM++; if (Isl(a.mid)) cut0++; if (Isl(b.mid)) cut1++; } if (a.raw > 0) raw0++; if (b.raw > 0) raw1++; if (b.twice != ' ') tw1++;
                    o.Append(string.Format(inv, "{0}\t{1}\t{2:0.0}\t{3:0.0}\t{4:0.0}\t{5}\t{6:0.00}\t{7}\t{8}\t{9}\t{10}\t{11:0.00}\t{12:0.00}\t{13}\t{14}\n", x.r, x.e, x.s, m.x, m.y, x.w, x.gap, a.mid, b.mid, a.raw, b.raw, a.h, b.h, b.twice, map.edges[x.e].name));
                }
                File.WriteAllText(Path.Combine(dir, "seamcensus_" + tag + ".tsv"), o.ToString());
                Console.WriteLine($"[SC] strip rows {strip} m: island on top off {isl0}, on {isl1}; cut rows {cutM} m: island on top off {cut0}, on {cut1}; metres with raw ground between the lanes' middles off {raw0}, on {raw1}; doubled surface on {tw1}; {built} tiles built");
                // the other tiles
                var near = new HashSet<long>(G.Select(g => g.Key)); foreach (long k in near.ToList()) for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++) near.Add(((long)((int)(k >> 32) + dz) << 32) ^ (uint)((int)(uint)k + dx));
                ulong Hash(CityMeshes.TileMeshes tm) { ulong h = 1469598103934665603UL; void B(int v) { h = (h ^ (uint)v) * 1099511628211UL; } if (tm == null) return 0; foreach (var fi in typeof(CityMeshes.TileMeshes).GetFields().Where(q => q.FieldType == typeof(Mesh)).OrderBy(q => q.Name)) { var m = (Mesh)fi.GetValue(tm); if (m == null) { B(7); continue; } foreach (var v in m.vertices) { B(BitConverter.SingleToInt32Bits(v.x)); B(BitConverter.SingleToInt32Bits(v.y)); B(BitConverter.SingleToInt32Bits(v.z)); } for (int s = 0; s < m.subMeshCount; s++) { B(s); foreach (int t in m.GetTriangles(s)) B(t); } } return h; }
                var rnd = new System.Random(143); int same = 0, diff = 0; var ow = map.edges.Where(e => e.oneway && e.cls >= 1 && e.length > 20f).ToList(); var seen = new HashSet<long>();
                for (int n = 0; n < other * 20 && same + diff < other; n++)
                {
                    var e = ow[rnd.Next(ow.Count)]; var p = e.PointAt(0.5f * e.length); long k = Key(p); if (near.Contains(k) || !seen.Add(k)) continue; int tz = (int)(k >> 32), tx = (int)(uint)k;
                    CityMeshes.AppStripOn = false; ulong h0 = Hash(CityMeshes.Build(map, trims, noBld, tx, tz)); CityMeshes.AppStripOn = true; ulong h1 = Hash(CityMeshes.Build(map, trims, noBld, tx, tz)); if (h0 == h1) same++; else { diff++; Console.WriteLine($"[SC] tile {tx},{tz} differs, no row near it ({p.x:0},{p.y:0}) {e.name}"); }
                }
                Console.WriteLine($"[SC] other tiles with a one-way road: {same} the same with the switch on, {diff} not");
            }
            catch (Exception ex) { Debug.LogError("[SC] FAILED " + ex); code = 1; }
            UnityEngine.Object.DestroyImmediate(go); if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }
    }
}
