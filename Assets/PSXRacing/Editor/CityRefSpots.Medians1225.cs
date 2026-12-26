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
                var P = new List<(int r, int e, float s, Vector2 p, Vector2 n, float d, float w, float gap)>(); CityMeshes.SeamStations(map, (r, e, s, p, n, d, w, gap, tw, ts) => P.Add((r, e, s, p, n, d, w, gap)));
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
        /// <summary>The steps on the interchanges' decks: the top of the roads' mesh each 0.25 m, every pair of neighbours more than 3 cm apart; with the levelling off and on.
        /// PSX_BW_DIR, PSX_BW_TAG.</summary>
        public static void PlateSteps()
        {
            var inv = CultureInfo.InvariantCulture; int code = 0; string dir = FcEnv("PSX_BW_DIR"), tag = FcEnv("PSX_BW_TAG") ?? "x"; var go = new GameObject("ps");
            try
            {
                var map = CityMap.Get(); var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll(); var trims = world.NodeTrims; var noBld = new Dictionary<long, List<CityBuildings.B>>(); const float T = CityMeshes.TileSize, G = 0.25f;
                var o = new StringBuilder("plate\tlevel\tx\tz\tstep_m\tpairs\tlayers\n");
                foreach (var pl in CityMeshes.Plates().ToList())
                    for (int on = 0; on < 2; on++)
                    {
                        CityMeshes.DeckLevelOn = on == 1; int nx = Mathf.CeilToInt((pl.mx.x - pl.mn.x) / G) + 1, nz = Mathf.CeilToInt((pl.mx.y - pl.mn.y) / G) + 1; var h = new float[nx * nz]; for (int k = 0; k < h.Length; k++) h[k] = float.NaN;
                        for (int tz = Mathf.FloorToInt(pl.mn.y / T); tz <= Mathf.FloorToInt(pl.mx.y / T); tz++) for (int tx = Mathf.FloorToInt(pl.mn.x / T); tx <= Mathf.FloorToInt(pl.mx.x / T); tx++)
                        {
                            var tm = CityMeshes.Build(map, trims, noBld, tx, tz); if (tm?.roads == null) continue; var v = tm.roads.vertices;
                            for (int s = 0; s < tm.roads.subMeshCount; s++)
                            {
                                var ix = tm.roads.GetTriangles(s);
                                for (int i = 0; i + 2 < ix.Length; i += 3)
                                {
                                    Vector3 a = v[ix[i]] + tm.origin, b = v[ix[i + 1]] + tm.origin, c = v[ix[i + 2]] + tm.origin; float x0 = Mathf.Min(a.x, Mathf.Min(b.x, c.x)), x1 = Mathf.Max(a.x, Mathf.Max(b.x, c.x)), z0 = Mathf.Min(a.z, Mathf.Min(b.z, c.z)), z1 = Mathf.Max(a.z, Mathf.Max(b.z, c.z)); if (x1 < pl.mn.x || x0 > pl.mx.x || z1 < pl.mn.y || z0 > pl.mx.y) continue;
                                    float den = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z); if (Mathf.Abs(den) < 1e-5f || Mathf.Abs(a.y - pl.y) > 2.5f) continue;
                                    for (int j = Mathf.Max(0, Mathf.CeilToInt((z0 - pl.mn.y) / G)); j < nz && pl.mn.y + j * G <= z1; j++) for (int k = Mathf.Max(0, Mathf.CeilToInt((x0 - pl.mn.x) / G)); k < nx && pl.mn.x + k * G <= x1; k++)
                                    {
                                        float px = pl.mn.x + k * G, pz = pl.mn.y + j * G, w0 = ((b.z - c.z) * (px - c.x) + (c.x - b.x) * (pz - c.z)) / den, w1 = ((c.z - a.z) * (px - c.x) + (a.x - c.x) * (pz - c.z)) / den; if (w0 < 0f || w1 < 0f || w0 + w1 > 1f) continue;
                                        float y = w0 * a.y + w1 * b.y + (1f - w0 - w1) * c.y; int q = j * nx + k; if (float.IsNaN(h[q]) || y > h[q]) h[q] = y;
                                    }
                                }
                            }
                        }
                        int pairs = 0, big = 0, open = 0; float worst = 0f; var cell = new Dictionary<(int, int), (int n, float d, Vector2 p)>();
                        for (int j = 0; j < nz; j++) for (int k = 0; k < nx; k++)
                        {
                            var p = new Vector2(pl.mn.x + k * G, pl.mn.y + j * G); if (!pl.has(p)) continue; if (float.IsNaN(h[j * nx + k])) { open++; continue; }
                            for (int d = 0; d < 2; d++) { int k2 = k + (d == 0 ? 1 : 0), j2 = j + d; if (k2 >= nx || j2 >= nz || float.IsNaN(h[j2 * nx + k2]) || !pl.has(new Vector2(pl.mn.x + k2 * G, pl.mn.y + j2 * G))) continue; float dy = Mathf.Abs(h[j2 * nx + k2] - h[j * nx + k]); if (dy < 0.03f) continue; pairs++; if (dy > 0.08f) big++; worst = Mathf.Max(worst, dy); var c = (Mathf.FloorToInt(p.x / 3f), Mathf.FloorToInt(p.y / 3f)); cell.TryGetValue(c, out var q); cell[c] = (q.n + 1, Mathf.Max(q.d, dy), dy > q.d ? p : q.p); }
                        }
                        Console.WriteLine(string.Format(inv, "[PS] {0}, level {1}: {2} neighbours more than 3 cm apart ({3:0} m of step), {4} more than 8 cm, worst {5:0.000} m, points without a floor {6}", pl.name, on == 1 ? "on" : "off", pairs, pairs * G, big, worst, open));
                        foreach (var c in cell.Values.OrderByDescending(q => q.d * q.n).Take(25)) o.Append(string.Format(inv, "{0}\t{1}\t{2:0.0}\t{3:0.0}\t{4:0.000}\t{5}\t{6}\n", pl.name, on, c.p.x, c.p.y, c.d, c.n, CityMeshes.PlateLayers(map, trims, c.p)));
                    }
                File.WriteAllText(Path.Combine(dir, "platesteps_" + tag + ".tsv"), o.ToString());
            }
            catch (Exception ex) { Debug.LogError("[PS] FAILED " + ex); code = 1; }
            UnityEngine.Object.DestroyImmediate(go); if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }
        /// <summary>The yellow lines beside every row and 40 m past both ends by the line model, no tile built: where they stand with the strips and without -> seamlines_TAG.tsv
        /// (medians\\med_cs\\bend2.py reads the bends and the gaps).</summary>
        public static void SeamLines()
        {
            var inv = CultureInfo.InvariantCulture; int code = 0; string dir = FcEnv("PSX_BW_DIR"), tag = FcEnv("PSX_BW_TAG") ?? "x"; var go = new GameObject("sl");
            try
            {
                var map = CityMap.Get(); var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll(); var trims = world.NodeTrims; CityMeshes.EnsureMarks(map, trims); CityMeshes.AppStripOn = true; var ls = new List<LineModel.LineAt>(16); foreach (var job in (FcEnv("PSX_SL_RUNS") ?? tag + ":" + (CityMeshes.AppEaseOn ? "1" : "0") + ":").Split(';')) { var jq = job.Split(new[] { ':' }, 3); tag = jq[0]; CityMeshes.AppEaseOn = jq[1] == "1"; if (jq[2].Length > 0) Environment.SetEnvironmentVariable("PSX_APPSEAM_FILE", jq[2]); CityMeshes.AsForget(map, trims);   // tag:ease:table;tag:ease:table: one load of the city
                var o = new StringBuilder("row\te\ts\ttw\tts\tw\tgap\tD\tye\tne\tye0\tyt\tnt\tyt0\tx\tz\tnx\tnz\ttx\ttz\ttnx\ttnz\tname\n"); int n = 0;
                void Two(CityMap.Edge q, float s, bool on, out float y, out float nx) { y = nx = float.NaN; if (s < trims.TrimAt(q, q.a) || s > q.length - trims.TrimAt(q, q.b)) return; CityMeshes.AppStripOn = on; ls.Clear(); LineModel.LinesAt(q, s, ls); CityMeshes.AppStripOn = true; y = nx = float.NaN; var ly = LineModel.LayoutOf(q); float a = float.MinValue, b = float.MinValue; foreach (var z in ls) { byte kd = ly.kind[z.k]; if (kd == LineModel.KYellow || kd == LineModel.KYellowDash || (q.oneway && kd == LineModel.KEdgeP)) a = Mathf.Max(a, z.lat); } foreach (var z in ls) if (z.lat < a - 1f) b = Mathf.Max(b, z.lat); if (a > float.MinValue) y = a; if (a > float.MinValue && b > float.MinValue) nx = b; }
                string F(float v) => float.IsNaN(v) ? "" : v.ToString("0.000", inv);
                CityMeshes.SeamStations(map, (r, ei, s, p, pn, d, w, gap, twi, ts) =>
                {
                    var e = map.edges[ei]; var tw = map.edges[twi]; Two(e, s, true, out float ye, out float ne); Two(e, s, false, out float ye0, out _); Two(tw, ts, true, out float yt, out float nt); Two(tw, ts, false, out float yt0, out _); var tp = tw.PointAt(ts); var tt = tw.TangentAt(ts); n++;
                    o.Append(string.Format(inv, "{0}\t{1}\t{2:0.00}\t{3}\t{4:0.00}\t{5:0.00}\t{6:0.00}\t{7:0.00}\t", r, ei, s, twi, ts, w, gap, d)).Append(string.Join("\t", new[] { ye, ne, ye0, yt, nt, yt0, p.x, p.y, pn.x, pn.y, tp.x, tp.y, -tt.y, tt.x }.Select(F))).Append('\t').Append(e.name).Append('\n');
                }, 0.5f, 40f);
                File.WriteAllText(Path.Combine(dir, "seamlines_" + tag + ".tsv"), o.ToString()); Console.WriteLine($"[SL] {tag} {n} stations"); foreach (var q in (FcEnv("PSX_SL_TELL") ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)) Console.WriteLine("[AE] " + CityMeshes.AeTell(int.Parse(q))); }
            }
            catch (Exception ex) { Debug.LogError("[SL] FAILED " + ex); code = 1; }
            UnityEngine.Object.DestroyImmediate(go); if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }
        /// <summary>Every metre where two halves stand too near for a strip -> tight_TAG.tsv (the moves of PSX_CITY_HALVESAPART -> halves_TAG.tsv). No tiles.</summary>
        public static void TightScan()
        {
            var inv = CultureInfo.InvariantCulture; int code = 0; string dir = FcEnv("PSX_BW_DIR"), tag = FcEnv("PSX_BW_TAG") ?? "x"; var go = new GameObject("ts");
            try
            {
                var map = CityMap.Get(); var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll(); var trims = world.NodeTrims; var o = new StringBuilder("e\ts\ttw\tts\tgap\tD\tx\tz\tlen\ta\tb\tarmsa\tarmsb\tpatcha\tpatchb\ttrima\ttrimb\tplus\tminus\ttplus\ttminus\tname\n"); int n = 0;
                CityMeshes.AsTightScan(map, float.TryParse(FcEnv("PSX_TS_UNDER"), NumberStyles.Float, inv, out float un) ? un : 0.6f, (e, s, tw, ts, gap, D) =>
                {
                    n++; var p = e.PointAt(s); LineModel.Extents(e, s, out float em, out float ep); LineModel.Extents(tw, ts, out float tm, out float tp);
                    o.Append(string.Format(inv, "{0}\t{1:0.00}\t{2}\t{3:0.00}\t{4:0.00}\t{5:0.00}\t{6:0.0}\t{7:0.0}\t{8:0.0}\t{9}\t{10}\t{11}\t{12}\t{13}\t{14}\t{15:0.0}\t{16:0.0}\t{17:0.00}\t{18:0.00}\t{19:0.00}\t{20:0.00}\t{21}\n", e.index, s, tw.index, ts, gap, D, p.x, p.y, e.length, e.a, e.b, map.nodeEdges[e.a].Count, map.nodeEdges[e.b].Count, CityMeshes.AsHasPatch(map, e.a) ? 1 : 0, CityMeshes.AsHasPatch(map, e.b) ? 1 : 0, trims.TrimAt(e, e.a), trims.TrimAt(e, e.b), ep, em, tp, tm, e.name));
                });
                File.WriteAllText(Path.Combine(dir, "tight_" + tag + ".tsv"), o.ToString()); if (LineModel.HaTell != null) File.WriteAllLines(Path.Combine(dir, "halves_" + tag + ".tsv"), LineModel.HaTell); Console.WriteLine($"[TS] {n} metres too near, {LineModel.HaPlaces} places moved apart");
            }
            catch (Exception ex) { Debug.LogError("[TS] FAILED " + ex); code = 1; }
            UnityEngine.Object.DestroyImmediate(go); if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }
        /// <summary>The coordinator's check of 12-25, every half metre of every row, on the finished tile with the switch on: where the island lies across the pair, the lines
        /// left and right of it, the lane beside it, the stop bar and the crosswalk. One line a station -> seamcheck_TAG.tsv; the verdict a row is medians\\med_cs\\rowcheck.py's.</summary>
        public static void SeamCheck()
        {
            var inv = CultureInfo.InvariantCulture; int code = 0; string dir = FcEnv("PSX_BW_DIR"), tag = FcEnv("PSX_BW_TAG") ?? "x"; var go = new GameObject("sk");
            try
            {
                var map = CityMap.Get(); var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll(); var trims = world.NodeTrims; var noBld = new Dictionary<long, List<CityBuildings.B>>(); const float T = CityMeshes.TileSize; CityMeshes.EnsureMarks(map, trims); CityMeshes.AppStripOn = true; CityMeshes.RecordTap = true; var paint = new Dictionary<int, List<(float a, float b, Vector2 pa, Vector2 pb, byte kind)>>();
                var P = new List<(int r, int e, float s, Vector2 p, Vector2 n, float d, float w, float gap, int tw, float ts)>(); CityMeshes.SeamStations(map, (r, e, s, p, n, d, w, gap, tw, ts) => P.Add((r, e, s, p, n, d, w, gap, tw, ts)), 0.5f, 3f);
                var bar = new Dictionary<int, List<(float s, int into)>>(); void Bar(int e, float s, int into) { if (map.edges[e].oneway && into < 0) return; if (!bar.TryGetValue(e, out var l)) bar[e] = l = new List<(float, int)>(); foreach (var q in l) if (Mathf.Abs(q.s - s) < 0.2f) return; l.Add((s, into)); }
                foreach (var c in CitySignals.Crosswalks(map, trims)) Bar(c.edge, c.sStop, map.edges[c.edge].b == c.node ? 1 : -1); foreach (var j in CitySignals.All(map, trims)) if (j.approaches != null) foreach (var a in j.approaches) if (a.sStop > 0f) Bar(a.edge, a.sStop, map.edges[a.edge].b == a.node ? 1 : -1);
                int bars = 0; foreach (int q in P.Select(v => v.e).Concat(P.Select(v => v.tw)).Distinct().ToList()) foreach (var m in CityMeshes.MarksOf(q) ?? new List<CityMeshes.PaintMark>()) if (m.style == CityMeshes.MkGlyph && !m.yellow && m.pieces != null && m.what != "crosswalk") foreach (var pc in m.pieces) { float x0 = 1e9f, x1 = -1e9f, y0 = 1e9f, y1 = -1e9f; foreach (var v in pc) { x0 = Mathf.Min(x0, v.x); x1 = Mathf.Max(x1, v.x); y0 = Mathf.Min(y0, v.y); y1 = Mathf.Max(y1, v.y); } if (x1 - x0 > 2.2f && y1 - y0 < 1f && y1 - y0 > 0.2f) { Bar(q, y0, 1); if (bars++ < 40) Console.WriteLine($"[SK] bar e{q} s {y0:0.0} {m.what} wide {x1 - x0:0.0}"); } }
                var tiles = new Dictionary<(int, int), List<(Vector3 a, Vector3 b, Vector3 c, char k)>>(); int built = 0;
                List<(Vector3 a, Vector3 b, Vector3 c, char k)> Tile(int tx, int tz)
                {
                    if (tiles.TryGetValue((tx, tz), out var l)) return l; l = new List<(Vector3, Vector3, Vector3, char)>(); tiles[(tx, tz)] = l; var tm = CityMeshes.Build(map, trims, noBld, tx, tz); built++; if (tm == null) return l;
                    if (tm.tap != null && tm.roads != null)
                    {
                        // the paint as the tile drew it: every span's painted columns, their middle line in the plan, the kind by the texture column
                        var rv = tm.roads.vertices; var uv = tm.roads.uv;
                        foreach (var sp in tm.tap.spans)
                        {
                            int sb = Array.IndexOf(tm.roadSlots, (CityMeshes.Slot)sp.slot); if (sb < 0 || sb >= tm.tap.slotBase.Length) continue; var le = map.edges[sp.edge]; var lay = LineModel.LayoutOf(le); var tex = lay.tex ?? lay; if (tex.m.Length == 0) continue; if (!paint.TryGetValue(sp.edge, out var pl)) paint[sp.edge] = pl = new List<(float, float, Vector2, Vector2, byte)>();
                            for (int k = 0; k < Math.Max(1, sp.strips); k++) { int i = tm.tap.slotBase[sb] + sp.bucketV + 4 * k; if (i + 3 >= rv.Length || i + 3 >= uv.Length) continue; float u = 0.5f * (uv[i].x + uv[i + 3].x) * lay.W, wide = Mathf.Abs(uv[i].x - uv[i + 3].x) * lay.W; if (wide > 3f * lay.half + 0.05f) { if (sp.strips <= 1) foreach (int j in Enumerable.Range(0, tex.m.Length)) { float f = (uv[i].x * lay.W - tex.m[j]) / Mathf.Max(1e-4f, (uv[i].x - uv[i + 3].x) * lay.W); if (f <= 0f || f >= 1f) continue; Vector3 qa = Vector3.Lerp(rv[i], rv[i + 3], f) + tm.origin, qb = Vector3.Lerp(rv[i + 1], rv[i + 2], f) + tm.origin; pl.Add((sp.sA, sp.sB, new Vector2(qa.x, qa.z), new Vector2(qb.x, qb.z), tex.kind[j])); } continue; }
                                int bj = -1; for (int j = 0; j < tex.m.Length; j++) if (Mathf.Abs(tex.m[j] - u) < 0.12f && (bj < 0 || Mathf.Abs(tex.m[j] - u) < Mathf.Abs(tex.m[bj] - u))) bj = j; if (bj < 0) continue; Vector3 a = 0.5f * (rv[i] + rv[i + 3]) + tm.origin, b = 0.5f * (rv[i + 1] + rv[i + 2]) + tm.origin; pl.Add((sp.sA, sp.sB, new Vector2(a.x, a.z), new Vector2(b.x, b.z), tex.kind[bj])); }
                        }
                    }
                    var near = P.Where(q => { var m = q.p + q.n * 0.5f * q.d; return m.x > tx * T - 20f && m.x < (tx + 1) * T + 20f && m.y > tz * T - 20f && m.y < (tz + 1) * T + 20f; }).Select(q => q.p + q.n * 0.5f * q.d).ToList();
                    void Add(Mesh m, Func<int, char> kind) { if (m == null) return; var v = m.vertices; for (int s = 0; s < m.subMeshCount; s++) { char k = kind(s); var ix = m.GetTriangles(s); for (int i = 0; i + 2 < ix.Length; i += 3) { Vector3 a = v[ix[i]] + tm.origin, b = v[ix[i + 1]] + tm.origin, c = v[ix[i + 2]] + tm.origin; if (Mathf.Abs((b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z)) < 1e-5f) continue; float x0 = Mathf.Min(a.x, Mathf.Min(b.x, c.x)) - 14f, x1 = Mathf.Max(a.x, Mathf.Max(b.x, c.x)) + 14f, z0 = Mathf.Min(a.z, Mathf.Min(b.z, c.z)) - 14f, z1 = Mathf.Max(a.z, Mathf.Max(b.z, c.z)) + 14f; bool on = false; foreach (var q in near) if (q.x > x0 && q.x < x1 && q.y > z0 && q.y < z1) { on = true; break; } if (on) l.Add((a, b, c, k)); } } }
                    Add(tm.roads, _ => 'a'); Add(tm.ground, x => tm.groundSlots[x] == CityMeshes.Slot.Ground ? 'g' : 'i'); Add(tm.kerbs, _ => 'i'); return l;
                }
                var o = new StringBuilder("row\te\ts\ttw\tts\tw\tgap\tD\ti0\ti1\tye\tyt\tne\tnt\toe\tot\tinside\tbar\twalk\traw\tx\tz\tname\tdrawn\n"); var ls = new List<LineModel.LineAt>(16); var lt = new List<LineModel.LineAt>(16); int n = 0;
                foreach (var x in P.OrderBy(q => Mathf.FloorToInt((q.p.y + q.n.y * 0.5f * q.d) / T)).ThenBy(q => Mathf.FloorToInt((q.p.x + q.n.x * 0.5f * q.d) / T)))
                {
                    var e = map.edges[x.e]; var tw = map.edges[x.tw]; Vector2 A = x.p - x.n * 1f, B = x.p + x.n * (x.d + 1f); var tri = new List<(Vector3 a, Vector3 b, Vector3 c, char k)>(); int tx0 = Mathf.FloorToInt(Mathf.Min(A.x, B.x) / T), tx1 = Mathf.FloorToInt(Mathf.Max(A.x, B.x) / T), tz0 = Mathf.FloorToInt(Mathf.Min(A.y, B.y) / T), tz1 = Mathf.FloorToInt(Mathf.Max(A.y, B.y) / T); float bx0 = Mathf.Min(A.x, B.x), bx1 = Mathf.Max(A.x, B.x), bz0 = Mathf.Min(A.y, B.y), bz1 = Mathf.Max(A.y, B.y), y0 = e.YAt(x.s);
                    for (int tz = tz0; tz <= tz1; tz++) for (int tx = tx0; tx <= tx1; tx++) foreach (var q in Tile(tx, tz)) if (Mathf.Max(q.a.x, Mathf.Max(q.b.x, q.c.x)) >= bx0 && Mathf.Min(q.a.x, Mathf.Min(q.b.x, q.c.x)) <= bx1 && Mathf.Max(q.a.z, Mathf.Max(q.b.z, q.c.z)) >= bz0 && Mathf.Min(q.a.z, Mathf.Min(q.b.z, q.c.z)) <= bz1) tri.Add(q);
                    char Top(float d) { var q = x.p + x.n * d; char k = '0'; float y = float.MinValue; foreach (var (a, b, c, kk) in tri) { float den = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z), w0 = ((b.z - c.z) * (q.x - c.x) + (c.x - b.x) * (q.y - c.z)) / den, w1 = ((c.z - a.z) * (q.x - c.x) + (a.x - c.x) * (q.y - c.z)) / den; if (w0 < 0f || w1 < 0f || w0 + w1 > 1f) continue; float h = w0 * a.y + w1 * b.y + (1f - w0 - w1) * c.y; if (Mathf.Abs(h - y0) > 1.2f) continue; if (h > y) { y = h; k = kk; } } return k; }
                    float i0 = float.NaN, i1 = float.NaN; int raw = 0; LineModel.Extents(e, x.s, out _, out float ep); LineModel.Extents(tw, x.ts, out _, out float tp); float from = Mathf.Max(0f, Mathf.Min(ep, x.d - tp) - 1.6f), till = Mathf.Min(x.d, Mathf.Max(ep, x.d - tp) + 1.6f); for (float d = from; d <= till; d += 0.05f) { char k = Top(d); if (k == 'i') { if (float.IsNaN(i0)) i0 = d; i1 = d; } if (k == 'g' || k == '0') raw++; } if (!float.IsNaN(i0)) { while (i0 > from - 6f && Top(i0 - 0.05f) == 'i') i0 -= 0.05f; while (i1 < till + 6f && Top(i1 + 0.05f) == 'i') i1 += 0.05f; }
                    int drawn = 0; void Lines(CityMap.Edge q, float s, List<LineModel.LineAt> into)
                    {
                        into.Clear(); var ms9 = CityMeshes.MarksOf(q.index); bool curve = false;
                        if (CityMeshes.AppStripOn)
                        {
                            if (ms9 != null) foreach (var mk in ms9) if (mk.yellow && mk.pieces != null && s >= mk.s0 && s <= mk.s1) foreach (var pc in mk.pieces) { float y0 = 1e9f, y1 = -1e9f, xs = 0f; foreach (var v in pc) { y0 = Mathf.Min(y0, v.y); y1 = Mathf.Max(y1, v.y); xs += v.x / pc.Length; } if (s < y0 || s > y1 || y1 - y0 > 3f) continue; bool two = false; foreach (var z in into) if (Mathf.Abs(z.lat - xs) < 0.05f) two = true; if (!two) { into.Add(new LineModel.LineAt { k = 100 + LineModel.KYellow, lat = xs }); curve = true; } }
                            int own = into.Count; if (paint.TryGetValue(q.index, out var pl)) { var qp = q.PointAt(s); var qt = q.TangentAt(s); var qn = new Vector2(-qt.y, qt.x); foreach (var g in pl) { float da = Vector2.Dot(g.pa - qp, qt), db = Vector2.Dot(g.pb - qp, qt); if ((da > 0f) == (db > 0f) || Mathf.Abs(da) + Mathf.Abs(db) > 60f) continue; var m = Vector2.Lerp(g.pa, g.pb, da / (da - db)); float lat = Vector2.Dot(m - qp, qn); if (Mathf.Abs(lat) > 25f) continue; bool two = false; foreach (var z in into) if (Mathf.Abs(z.lat - lat) < 0.05f) two = true; if (!two) into.Add(new LineModel.LineAt { k = 100 + g.kind, lat = lat }); } }
                            if (into.Count > own) { drawn++; return; }
                        }
                        var tmp = new List<LineModel.LineAt>(12); try { CityMeshes.AuditView.DrawnLinesAt(map, trims, q, s, tmp); } catch (Exception) { tmp.Clear(); } if (tmp.Count == 0) LineModel.LinesAt(q, s, tmp); var ly = LineModel.LayoutOf(q);
                        foreach (var z in tmp) { byte kd = ly.kind[z.k], ov = CityMeshes.OverrideAt(q, z.k, s); if (ov == CityMeshes.MkOff) continue; bool yel = (kd == LineModel.KYellow || kd == LineModel.KYellowDash || (q.oneway && kd == LineModel.KEdgeP)) && ov != CityMeshes.MkLS && ov != CityMeshes.MkDW && ov != CityMeshes.MkCH; if (yel && curve) continue; into.Add(new LineModel.LineAt { k = 100 + (yel ? LineModel.KYellow : LineModel.KEdgeM), lat = z.lat }); } }
                    Lines(e, x.s, ls); Lines(tw, x.ts, lt); float ye = float.NaN, yt = float.NaN, ne = float.NaN, nt = float.NaN, oe = float.NaN, ot = float.NaN; void Two(List<LineModel.LineAt> l, out float y, out float nx) { y = nx = float.NaN; float a = float.MinValue, b = float.MinValue; foreach (var q in l) if (q.k < 100 || q.k == 100 + LineModel.KYellow || q.k == 100 + LineModel.KYellowDash || q.k == 100 + LineModel.KEdgeP) a = Mathf.Max(a, q.lat); foreach (var q in l) if (q.lat < a - 1f) b = Mathf.Max(b, q.lat); if (a > float.MinValue) y = a; if (b > float.MinValue) nx = b; }
                    Two(ls, out ye, out ne); Two(lt, out yt, out nt); int inside = 0; if (!float.IsNaN(i0)) { foreach (var q in ls) if (q.lat > i0 - 0.05f && q.lat < i1 + 0.05f) inside++; foreach (var q in lt) if (x.d - q.lat > i0 - 0.05f && x.d - q.lat < i1 + 0.05f) inside++; }
                    CityMeshes.AppStripOn = false; Lines(e, x.s, ls); Lines(tw, x.ts, lt); CityMeshes.AppStripOn = true; Two(ls, out float ye0, out float ne0); Two(lt, out float yt0, out float nt0); oe = ye0 - ne0; ot = yt0 - nt0;
                    float past = -99f, walk = 0f; int seen = drawn; void Ends(int ed, float s) { if (bar.TryGetValue(ed, out var l)) foreach (var q in l) { float a = (s - q.s) * q.into; if (a > past && a < 30f) past = a; } var ms = CityMeshes.MarksOf(ed); if (ms != null) foreach (var m in ms) if (m.what == "crosswalk" && s > m.s0 - 0.3f && s < m.s1 + 0.3f) walk = 1f; } Ends(x.e, x.s); Ends(x.tw, x.ts);
                    string F(float v) => float.IsNaN(v) ? "" : v.ToString("0.00", inv); var mid = x.p + x.n * 0.5f * x.d; n++;
                    o.Append(x.r).Append('\t').Append(x.e).Append('\t').Append(F(x.s)).Append('\t').Append(x.tw).Append('\t').Append(F(x.ts)).Append('\t').Append(F(x.w)).Append('\t').Append(F(x.gap)).Append('\t').Append(F(x.d)).Append('\t').Append(F(i0)).Append('\t').Append(F(i1)).Append('\t').Append(F(ye)).Append('\t').Append(F(x.d - yt)).Append('\t').Append(F(ye - ne)).Append('\t').Append(F(yt - nt)).Append('\t').Append(F(oe)).Append('\t').Append(F(ot)).Append('\t').Append(inside).Append('\t').Append(F(past)).Append('\t').Append(F(walk)).Append('\t').Append(raw).Append('\t').Append(F(mid.x)).Append('\t').Append(F(mid.y)).Append('\t').Append(e.name).Append('\t').Append(seen).Append('\n');
                }
                CityMeshes.RecordTap = false; File.WriteAllText(Path.Combine(dir, "seamcheck_" + tag + ".tsv"), o.ToString()); Console.WriteLine($"[SK] {n} stations of {P.Select(q => q.r).Distinct().Count()} rows on {built} tiles, {bar.Values.Sum(q => q.Count)} stop bars");
            }
            catch (Exception ex) { Debug.LogError("[SK] FAILED " + ex); code = 1; }
            UnityEngine.Object.DestroyImmediate(go); if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }
    }
}
