using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using PSXRacing.City;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// (MEDIANS-1222, the owner's slides 20 and 21 of PC136: "failed medians, chunks of ground missing, dashed white line, grass appearing
    /// in road") THE MEDIAN CENSUS: what lies between the two carriageways of every divided surface street, read off the built tiles.
    ///   -executeMethod PSXRacing.EditorTools.CityRefSpots.RunMedianCensus
    ///     PSX_MC_DIR (out), PSX_MC_TAG, PSX_MC_PART=k/n (tile rows in stripes of three), PSX_MC_NEAR=x,z,r, PSX_MC_DUMP=1 (every section as letters)
    /// Every metre along each such pair (once a pair) the line from one carriageway's mapped line to the other's is read every 0.25 m:
    /// the top surface there and its height over the plane between the two roads. In a median (at most 12 m from edge to edge):
    ///   HOLE   nothing there, or the top more than 0.18 m under the road's plane (a pit, "chunks of ground missing")
    ///   FLUSH  land (grass, paving, mulch) level with the asphalt with no kerb round it: a loose tongue, "grass appearing in road"
    ///   ONLANE land on a carriageway's own lanes (0.6 m or more inside its mapped edge)
    ///   OPEN   a raised top beside asphalt or a hole with no kerb face between them (a sheet seen from the side)
    ///   PAINT  a line or a dash in the gap that lies on no carriageway
    ///   BITS   pieces of raised island under 4 m2
    /// A place is a stretch of one pair, 12 m or less between faults. Out: mc_TAG[_pK].tsv (a row a place) and .txt (sums by kind).
    /// </summary>
    public static partial class CityRefSpots
    {
        struct McTri { public Vector3 a, b, c; public short cls; public Vector2 ua, ub, uc; public int slot; }
        sealed class McTile { public McTri[] tri; public List<int>[] cell; public List<Vector4> face; public List<int>[] faceCell; public Vector3 o; }
        const float McCell = 2f; const int McN = 129;   // 256 m tile
        const short McAsphalt = 1, McGrass = 2, McPaved = 3, McWalk = 4, McBed = 5, McConc = 6;

        static McTile McRead(CityMeshes.TileMeshes tm)
        {
            var t = new McTile { o = tm.origin, cell = new List<int>[McN * McN], face = new List<Vector4>(), faceCell = new List<int>[McN * McN] };
            var l = new List<McTri>(1 << 16);
            void Cell(List<int>[] g, int id, float x0, float z0, float x1, float z1)
            {
                int i0 = Mathf.Clamp(Mathf.FloorToInt(x0 / McCell), 0, McN - 1), i1 = Mathf.Clamp(Mathf.FloorToInt(x1 / McCell), 0, McN - 1), j0 = Mathf.Clamp(Mathf.FloorToInt(z0 / McCell), 0, McN - 1), j1 = Mathf.Clamp(Mathf.FloorToInt(z1 / McCell), 0, McN - 1);
                for (int j = j0; j <= j1; j++) for (int i = i0; i <= i1; i++) (g[j * McN + i] ?? (g[j * McN + i] = new List<int>(8))).Add(id);
            }
            void Take(Mesh m, Func<int, (short cls, int slot)> of)
            {
                if (m == null) return; var v = m.vertices; var uv = m.uv; bool hu = uv != null && uv.Length == v.Length;
                for (int s = 0; s < m.subMeshCount; s++)
                {
                    var (cls, slot) = of(s); if (cls == 0) continue; var ix = m.GetTriangles(s);
                    for (int i = 0; i + 2 < ix.Length; i += 3)
                    {
                        Vector3 a = v[ix[i]], b = v[ix[i + 1]], c = v[ix[i + 2]]; var n = Vector3.Cross(b - a, c - a); float nn = n.sqrMagnitude; if (nn < 1e-10f) continue;
                        float x0 = Mathf.Min(a.x, Mathf.Min(b.x, c.x)), x1 = Mathf.Max(a.x, Mathf.Max(b.x, c.x)), z0 = Mathf.Min(a.z, Mathf.Min(b.z, c.z)), z1 = Mathf.Max(a.z, Mathf.Max(b.z, c.z));
                        if (n.y > 0f && n.y * n.y > 0.5f * nn)
                        {
                            Cell(t.cell, l.Count, x0, z0, x1, z1); l.Add(new McTri { a = a, b = b, c = c, cls = cls, slot = slot, ua = hu ? uv[ix[i]] : default, ub = hu ? uv[ix[i + 1]] : default, uc = hu ? uv[ix[i + 2]] : default });
                        }
                        else
                        {
                            // a face: its middle and its height span
                            float y0 = Mathf.Min(a.y, Mathf.Min(b.y, c.y)), y1 = Mathf.Max(a.y, Mathf.Max(b.y, c.y)); if (y1 - y0 < 0.03f) continue;
                            Vector2 p = new Vector2(a.x, a.z), q = new Vector2(b.x, b.z), r = new Vector2(c.x, c.z); if ((q - p).sqrMagnitude < (r - q).sqrMagnitude) { p = r; } if ((q - p).sqrMagnitude < (r - new Vector2(a.x, a.z)).sqrMagnitude) { p = new Vector2(a.x, a.z); q = r; }
                            Cell(t.faceCell, t.face.Count, x0 - 0.3f, z0 - 0.3f, x1 + 0.3f, z1 + 0.3f); t.face.Add(new Vector4(p.x, p.y, q.x, q.y));
                        }
                    }
                }
            }
            Take(tm.ground, s =>
            {
                if (tm.groundSlots == null || s >= tm.groundSlots.Length) return ((short)0, 0); var k = tm.groundSlots[s];
                return (k == CityMeshes.Slot.Ground ? McGrass : k == CityMeshes.Slot.Pavement ? McPaved : k == CityMeshes.Slot.MedianBed ? McBed : McWalk, (int)k);
            });
            Take(tm.roads, s =>
            {
                if (tm.roadSlots == null || s >= tm.roadSlots.Length) return ((short)0, 0); int k = (int)tm.roadSlots[s];
                return (CityMeshes.RoadSlot(k, out _, out _) ? McAsphalt : k == (int)CityMeshes.Slot.Concrete ? McConc : (short)0, k);
            });
            Take(tm.kerbs, s => (McConc, (int)CityMeshes.Slot.Concrete)); Take(tm.banks, s => (McGrass, 0)); Take(tm.barriers, s => (McConc, 0));
            t.tri = l.ToArray(); return t;
        }

        /// <summary>The top surface over a plan point between yLo and yHi.</summary>
        static bool McTop(McTile t, float x, float z, float yLo, float yHi, out float y, out McTri tri)
        {
            y = float.MinValue; tri = default; float lx = x - t.o.x, lz = z - t.o.z; int i = Mathf.FloorToInt(lx / McCell), j = Mathf.FloorToInt(lz / McCell); if (i < 0 || j < 0 || i >= McN || j >= McN) return false;
            var l = t.cell[j * McN + i]; if (l == null) return false; bool any = false;
            foreach (int k in l)
            {
                ref var q = ref t.tri[k]; float d = (q.b.z - q.c.z) * (q.a.x - q.c.x) + (q.c.x - q.b.x) * (q.a.z - q.c.z); if (Mathf.Abs(d) < 1e-9f) continue;
                float u = ((q.b.z - q.c.z) * (lx - q.c.x) + (q.c.x - q.b.x) * (lz - q.c.z)) / d, w = ((q.c.z - q.a.z) * (lx - q.c.x) + (q.a.x - q.c.x) * (lz - q.c.z)) / d; if (u < -1e-4f || w < -1e-4f || u + w > 1.0001f) continue;
                float h = u * q.a.y + w * q.b.y + (1f - u - w) * q.c.y; if (h < yLo || h > yHi || h <= y) continue; y = h; tri = q; any = true;
            }
            return any;
        }
        static bool McFace(McTile t, float x, float z, float r)
        {
            float lx = x - t.o.x, lz = z - t.o.z; int i = Mathf.FloorToInt(lx / McCell), j = Mathf.FloorToInt(lz / McCell); if (i < 0 || j < 0 || i >= McN || j >= McN) return true;
            var l = t.faceCell[j * McN + i]; if (l == null) return false; var p = new Vector2(lx, lz);
            foreach (int k in l) { var f = t.face[k]; Vector2 a = new Vector2(f.x, f.y), d = new Vector2(f.z - f.x, f.w - f.y); float L = d.sqrMagnitude, s = L > 1e-9f ? Mathf.Clamp01(Vector2.Dot(p - a, d) / L) : 0f; if ((a + d * s - p).sqrMagnitude < r * r) return true; }
            return false;
        }

        /// <summary>The opposite carriageway across from e at arc s: the nearest one-way of the same name running the other way, met by the
        /// line to the left within 45 m of the mapped line.</summary>
        static bool McTwin(CityMap map, CityMap.Edge e, float s, HashSet<int> scratch, out CityMap.Edge tw, out float sTw, out Vector2 q)
        {
            tw = null; sTw = 0f; q = default; var p = e.PointAt(s); var t = e.TangentAt(s); var left = new Vector2(-t.y, t.x); scratch.Clear();
            map.EdgeSegsInRect(Vector2.Min(p, p + left * 40f) - Vector2.one, Vector2.Max(p, p + left * 40f) + Vector2.one, scratch); float best = 40f;
            foreach (int pk in scratch)
            {
                var o = map.edges[pk >> 12]; if (o == e || !o.oneway || o.link || o.tunnel || o.name != e.name) continue; int k = pk & 0xFFF; if (k + 1 >= o.pts.Length) continue;
                Vector2 a = o.pts[k], d = o.pts[k + 1] - a; float den = left.x * d.y - left.y * d.x; if (Mathf.Abs(den) < 1e-6f) continue; var ap = a - p;
                float r = (ap.x * d.y - ap.y * d.x) / den, u = (ap.x * left.y - ap.y * left.x) / den; if (r < 0.5f || r >= best || u < -1e-3f || u > 1.001f) continue;
                if (Vector2.Dot(d.normalized, t) > -0.6f) continue; best = r; tw = o; sTw = o.s[k] + (o.s[k + 1] - o.s[k]) * Mathf.Clamp01(u); q = a + d * u;
            }
            return tw != null;
        }

        sealed class McPlace { public int e; public float s0, s1; public Vector2 at; public float hole, flush, lane, paint; public int open, bits, n; public string why = ""; public float gap; public float Score => hole * 2f + flush * 1f + lane * 4f + open * 0.5f + bits * 2f + paint * 2f; }

        public static void RunMedianCensus()
        {
            var inv = CultureInfo.InvariantCulture; int code = 0; string dir = FcEnv("PSX_MC_DIR") ?? "Screenshots/City/medians", tag = FcEnv("PSX_MC_TAG") ?? "x"; Directory.CreateDirectory(dir);
            var go = new GameObject("~medians");
            try
            {
                var map = CityMap.Get(); var world = go.AddComponent<CityWorld>(); world.EnsureRing(new Vector3(0f, 0f, 0f), 0); world.DropAll(); var trims = world.NodeTrims; var noBld = new Dictionary<long, List<CityBuildings.B>>();
                float T = CityMeshes.TileSize; string part = FcEnv("PSX_MC_PART"); int pk = 0, pn = 1; if (part != null) { var q = part.Split('/'); pk = int.Parse(q[0]); pn = int.Parse(q[1]); }
                Vector3 near = Vector3.zero; if (FcEnv("PSX_MC_NEAR") != null) { var q = FcEnv("PSX_MC_NEAR").Split(','); near = new Vector3(float.Parse(q[0], inv), float.Parse(q[1], inv), float.Parse(q[2], inv)); }
                bool dump = FcEnv("PSX_MC_DUMP") == "1"; var dumpSb = new StringBuilder();
                // the pairs' stations, sorted by tile
                var st = new List<(int tz, int tx, int e, float s)>(); var scratch = new HashSet<int>(); float pairM = 0f;
                foreach (var e in map.edges)
                {
                    if (!e.oneway || e.link || e.tunnel || e.bridge || e.cls >= 5 || string.IsNullOrEmpty(e.name) || e.a == e.b) continue;
                    for (float s = 0f; s <= e.length; s += 1f)
                    {
                        var p = e.PointAt(s); if (near.z > 0f && (p - new Vector2(near.x, near.y)).magnitude > near.z) continue;
                        int tz = Mathf.FloorToInt(p.y / T), tx = Mathf.FloorToInt(p.x / T); if (((tz / 3) % pn + pn) % pn != pk) continue;
                        st.Add((tz, tx, e.index, s));
                    }
                }
                st.Sort((a, b) => a.tz != b.tz ? a.tz.CompareTo(b.tz) : a.tx != b.tx ? a.tx.CompareTo(b.tx) : a.e != b.e ? a.e.CompareTo(b.e) : a.s.CompareTo(b.s));
                var cache = new Dictionary<long, McTile>(); int row = int.MinValue, built = 0; var clock = System.Diagnostics.Stopwatch.StartNew();
                McTile At(float x, float z)
                {
                    int tx = Mathf.FloorToInt(x / T), tz = Mathf.FloorToInt(z / T); long key = ((long)tx << 32) ^ (uint)tz; if (cache.TryGetValue(key, out var t)) return t;
                    var tm = CityMeshes.Build(map, trims, noBld, tx, tz); built++; if (tm != null) { t = McRead(tm); foreach (var m in new[] { tm.ground, tm.roads, tm.barriers, tm.kerbs, tm.water, tm.banks, tm.buildings, tm.buildingCollider, tm.lampPosts, tm.guardrails, tm.structure, tm.medianPlants, tm.noiseWalls, tm.rail }) if (m != null) UnityEngine.Object.DestroyImmediate(m); }
                    cache[key] = t; return t;
                }
                var rows = new List<McPlace>(); McPlace cur = null; int curE = -1; float curS = 0f; var prev = new short[400]; int done = 0;
                foreach (var (tz, tx, ei, s) in st)
                {
                    if (tz != row) { row = tz; foreach (var k in cache.Keys.ToList()) if ((int)(uint)(k & 0xffffffff) < tz - 1) cache.Remove(k); }
                    if (++done % 20000 == 0) Debug.Log($"[MC] {done} of {st.Count} sections, {built} tiles, {rows.Count} places, {clock.Elapsed.TotalSeconds:0} s");
                    var e = map.edges[ei]; if (!McTwin(map, e, s, scratch, out var tw, out float sTw, out var Q)) continue; if (tw.bridge || tw.index < e.index) continue;   // one of the two reads the pair
                    var P = e.PointAt(s); float D = Vector2.Distance(P, Q); if (D < 2f) continue; var dir2 = (Q - P) / D;
                    LineModel.Extents(e, s, out _, out float eP); LineModel.Extents(tw, sTw, out _, out float tP); float gap = D - eP - tP; if (gap < 0.3f || gap > 12f) continue; pairM += 1f;
                    float yP = e.YAt(s), yQ = tw.YAt(sTw); if (Mathf.Abs(yP - yQ) > 0.8f) continue;
                    float hole = 0f, flush = 0f, lane = 0f, paint = 0f; int open = 0; string why = ""; int n = Mathf.Min(399, Mathf.FloorToInt(D / 0.25f)); short last = 0; float lastX = 0f, lastZ = 0f; int runRaised = 0; var letters = dump ? new StringBuilder() : null;
                    for (int i = 0; i <= n; i++)
                    {
                        float d = i * 0.25f; var p = P + dir2 * d; float plane = Mathf.Lerp(yP, yQ, d / D); var t = At(p.x, p.y); if (t == null) continue; bool inGap = d > eP + 0.05f && d < D - tP - 0.05f, inLane = d < eP - 0.6f || d > D - tP + 0.6f;
                        bool has = McTop(t, p.x, p.y, plane - 2.5f, plane + 1.3f, out float y, out var tri); float h = y - plane; short kind;   // 1 asphalt, 2 hole, 3 flush land, 4 raised
                        if (!has || h < -0.18f) kind = 2; else if (tri.cls == McAsphalt) kind = 1; else if (h < 0.075f) kind = 3; else kind = 4;
                        if (letters != null) letters.Append(!has ? '!' : kind == 2 ? (tri.cls == McGrass ? 'v' : 'u') : kind == 1 ? (inGap ? '-' : '.') : kind == 3 ? (tri.cls == McGrass ? 'g' : tri.cls == McBed ? 'b' : tri.cls == McPaved ? 'p' : 'w') : tri.cls == McGrass ? 'G' : tri.cls == McBed ? 'B' : tri.cls == McPaved ? 'P' : tri.cls == McWalk ? 'W' : 'C');
                        if (inGap) { if (kind == 2) hole += 0.25f; if (kind == 3) flush += 0.25f; }
                        if (inLane && kind != 1) lane += 0.25f;
                        if (inGap && kind == 1 && has)
                        {
                            var tex = FcTexOf(tri.slot); if (tex.w > 1)
                            {
                                float lx = p.x - t.o.x, lz = p.y - t.o.z, dd = (tri.b.z - tri.c.z) * (tri.a.x - tri.c.x) + (tri.c.x - tri.b.x) * (tri.a.z - tri.c.z), u = ((tri.b.z - tri.c.z) * (lx - tri.c.x) + (tri.c.x - tri.b.x) * (lz - tri.c.z)) / dd, w = ((tri.c.z - tri.a.z) * (lx - tri.c.x) + (tri.a.x - tri.c.x) * (lz - tri.c.z)) / dd;
                                var uv = tri.ua * u + tri.ub * w + tri.uc * (1f - u - w); int px = Mathf.FloorToInt(Mathf.Repeat(uv.x, 1f) * tex.w), pz = Mathf.FloorToInt(Mathf.Repeat(uv.y, 1f) * tex.h);
                                if (tex.cls[Mathf.Clamp(pz, 0, tex.h - 1) * tex.w + Mathf.Clamp(px, 0, tex.w - 1)] != 0) { paint += 0.25f; if (letters != null) letters[letters.Length - 1] = '='; }
                            }
                        }
                        if (i > 0 && inGap && (kind == 4) != (last == 4) && !McFace(t, 0.5f * (p.x + lastX), 0.5f * (p.y + lastZ), 0.4f)) open++;
                        last = kind; lastX = p.x; lastZ = p.y; if (kind == 4 && inGap) runRaised++;
                    }
                    if (letters != null) dumpSb.Append(string.Format(inv, "e{0}\t{1:0}\te{2}\t{3:0.0}\t{4:0.0}\tgap {5:0.0}\t{6}\n", ei, s, tw.index, 0.5f * (P.x + Q.x), 0.5f * (P.y + Q.y), gap, letters));
                    float bad = hole + flush + lane + paint + open * 0.25f; if (bad < 0.3f) continue;
                    var mid = (P + dir2 * (eP + 0.5f * gap));
                    if (cur == null || curE != ei || s - curS > 12f) { cur = new McPlace { e = ei, s0 = s }; rows.Add(cur); }
                    curE = ei; curS = s; cur.s1 = s; cur.hole += hole; cur.flush += flush; cur.lane += lane; cur.paint += paint; cur.open += open; cur.n++; cur.at += mid; cur.gap += gap;
                }
                foreach (var r in rows) { r.at /= r.n; r.gap /= r.n; }
                var tsv = new StringBuilder("score\troad\tcls\tedge\ts0\ts1\tx\tz\tgap\thole_m2\tflush_m2\tonlane_m2\topen_n\tpaint_m2\tlat\tlon\n");
                foreach (var r in rows.OrderByDescending(r => r.Score)) { var e = map.edges[r.e]; tsv.Append(string.Format(inv, "{0:0.0}\t{1}\t{2}\t{3}\t{4:0}\t{5:0}\t{6:0.0}\t{7:0.0}\t{8:0.0}\t{9:0.0}\t{10:0.0}\t{11:0.0}\t{12}\t{13:0.0}\t{14:0.000000}\t{15:0.000000}\n", r.Score, e.name, e.cls, r.e, r.s0, r.s1, r.at.x, r.at.y, r.gap, r.hole, r.flush, r.lane, r.open, r.paint, 35.18456015184093 + r.at.y / 111132.0, -80.81770185962013 + r.at.x / (111320.0 * Math.Cos(35.18456015184093 * Math.PI / 180.0)))); }
                string sfx = part != null ? "_p" + pk : ""; File.WriteAllText(Path.Combine(dir, $"mc_{tag}{sfx}.tsv"), tsv.ToString()); if (dump) File.WriteAllText(Path.Combine(dir, $"mc_{tag}{sfx}_dump.txt"), dumpSb.ToString());
                var sum = string.Format(inv, "MEDIAN CENSUS {0} {1}\npairs read\t{2:0} m\nplaces\t{3}\nholes m2\t{4:0}\nflush land m2\t{5:0}\nland on lanes m2\t{6:0}\nopen sides\t{7}\npaint in the gap m2\t{8:0}\nplaces of score 5 and more\t{9}\nplaces of score 20 and more\t{10}\ntiles {11}, {12:0} s\n", tag, DateTime.Now.ToString("yyyy-MM-dd HH:mm"), pairM, rows.Count,
                    rows.Sum(r => r.hole), rows.Sum(r => r.flush), rows.Sum(r => r.lane), rows.Sum(r => r.open), rows.Sum(r => r.paint), rows.Count(r => r.Score >= 5f), rows.Count(r => r.Score >= 20f), built, clock.Elapsed.TotalSeconds);
                File.WriteAllText(Path.Combine(dir, $"mc_{tag}{sfx}.txt"), sum); Debug.Log(sum); Console.WriteLine(sum);
            }
            catch (Exception e) { Debug.LogError(e.ToString()); Console.WriteLine(e.ToString()); code = 1; }
            finally { UnityEngine.Object.DestroyImmediate(go); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}
