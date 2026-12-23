using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>LINEFIX-4 (12-21, fleet 5.6): the fault census with ONE ROW A FAULT (fc_rows_TAG.tsv): every line end, overlap
    /// patch, seam, doubled line, with who laid the sheets there (CityMeshes.ProvHook and the stack), the roads at that point and
    /// what the line model draws just before and past it. The rows are for reading by cause; the census's own counts do not
    /// change. fcRows == null: nothing is recorded.</summary>
    public static partial class CityRefSpots
    {
        static StringBuilder fcRows;
        sealed class EmTile { public Vector3 o; public List<(Vector3 a, Vector3 b, Vector3 c, short slot, short tag)> t = new List<(Vector3, Vector3, Vector3, short, short)>(4096); }
        static readonly Dictionary<long, EmTile> emTiles = new Dictionary<long, EmTile>();
        static readonly Dictionary<string, short> emIds = new Dictionary<string, short>();
        static readonly List<string> emNames = new List<string>();
        static EmTile emNow; static Dictionary<object, short> emSlot;

        static string EmFrame(System.Diagnostics.StackFrame f)
        {
            var m = f.GetMethod(); if (m == null) return "?";
            string n = m.Name, d = m.DeclaringType?.Name ?? "";
            if (n == "MoveNext") { int a = d.IndexOf('<'), b = d.IndexOf('>'); return a >= 0 && b > a + 1 ? d.Substring(a + 1, b - a - 1) : d; }
            if (n.StartsWith("<")) { int b = n.IndexOf('>'); return b > 1 ? n.Substring(1, b - 1) + "'" : n; }
            return n;
        }
        static readonly HashSet<string> emSkip = new HashSet<string> { "Quad", "Tri", "Up", "Down", "Wall", "Face", "TriUp", "EmHook", "Invoke" };
        static readonly HashSet<string> emStop = new HashSet<string> { "Build", "BuildSteps", "FcCensusOnce", "TileAt", "FcAnalyze" };
        static void EmHook(object bucket, List<int> tl, int t0)
        {
            if (emNow == null) return;
            if (emSlot == null)
            {
                emSlot = new Dictionary<object, short>();
                var f = typeof(CityMeshes).GetField("buckets", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                var arr = f?.GetValue(null) as Array; if (arr != null) for (int i = 0; i < arr.Length; i++) if (CityMeshes.RoadSlot(i, out _, out _)) emSlot[arr.GetValue(i)] = (short)i;
            }
            if (!emSlot.TryGetValue(bucket, out short slot)) return;
            var v = CityMeshes.ProvVerts(bucket); if (v == null) return;
            var st = new System.Diagnostics.StackTrace(1, false); var sb = new StringBuilder(); int got = 0; string last = null;
            for (int i = 0; i < st.FrameCount && got < 5; i++)
            {
                string n = EmFrame(st.GetFrame(i)); if (emSkip.Contains(n) || n == last) continue; if (emStop.Contains(n)) break;
                if (got > 0) sb.Append('<'); sb.Append(n); got++; last = n;
            }
            string s = sb.ToString(); if (!emIds.TryGetValue(s, out short id)) { id = (short)emNames.Count; emNames.Add(s); emIds[s] = id; }
            for (int i = t0; i + 2 < tl.Count; i += 3) emNow.t.Add((v[tl[i]], v[tl[i + 1]], v[tl[i + 2]], slot, id));
        }
        static void EmBegin(int tx, int tz) { emNow = null; if (fcRows == null) return; emNow = new EmTile(); CityMeshes.ProvHook = EmHook; }
        static void EmEnd(int tx, int tz, CityMeshes.TileMeshes tm)
        {
            if (fcRows == null) return;
            CityMeshes.ProvHook = null; if (emNow != null && tm != null) { emNow.o = tm.origin; emTiles[((long)tx << 32) ^ (uint)tz] = emNow; }
            emNow = null;
        }
        static void EmDropBelow(int tz) { foreach (long key in emTiles.Keys.ToList()) if ((int)(uint)(key & 0xffffffff) < tz - 1) emTiles.Remove(key); }

        /// <summary>Who laid the sheet of <paramref name="slot"/> at the world point (height y, 6 cm): the writer's name.</summary>
        static string EmAt(Vector2 w, float y, int slot)
        {
            float T = CityMeshes.TileSize; int tx = Mathf.FloorToInt(w.x / T), tz = Mathf.FloorToInt(w.y / T); string best = "?"; float bd = 0.03f;
            for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++)
            {
                if (!emTiles.TryGetValue(((long)(tx + dx) << 32) ^ (uint)(tz + dz), out var e)) continue;
                float px = (float)((double)w.x - e.o.x), pz = (float)((double)w.y - e.o.z), py = y - e.o.y;
                foreach (var q in e.t)
                {
                    if (q.slot != slot) continue;
                    if (Mathf.Min(q.a.x, Mathf.Min(q.b.x, q.c.x)) > px + 0.03f || Mathf.Max(q.a.x, Mathf.Max(q.b.x, q.c.x)) < px - 0.03f || Mathf.Min(q.a.z, Mathf.Min(q.b.z, q.c.z)) > pz + 0.03f || Mathf.Max(q.a.z, Mathf.Max(q.b.z, q.c.z)) < pz - 0.03f) continue;
                    float d = FcPtTri(q.a, q.b, q.c, px, pz, out float ty); if (d >= bd || Mathf.Abs(ty - py) > 0.06f) continue;
                    bd = d; best = emNames[q.tag]; if (d <= 0f) return best;
                }
            }
            return best;
        }
        /// <summary>Plan distance from a point to a triangle (0 inside) and the triangle's height at the nearest place.</summary>
        static float FcPtTri(Vector3 a, Vector3 b, Vector3 c, float px, float pz, out float y)
        {
            double area = (double)(b.x - a.x) * (c.z - a.z) - (double)(c.x - a.x) * (b.z - a.z); y = a.y;
            if (Math.Abs(area) < 1e-10) return 99f;
            double wa = ((double)(b.x - px) * (c.z - pz) - (double)(c.x - px) * (b.z - pz)) / area, wb = ((double)(c.x - px) * (a.z - pz) - (double)(a.x - px) * (c.z - pz)) / area, wc = 1 - wa - wb;
            if (wa >= 0 && wb >= 0 && wc >= 0) { y = (float)(wa * a.y + wb * b.y + wc * c.y); return 0f; }
            float best = 99f, by = a.y;
            void Seg(Vector3 p, Vector3 q)
            {
                float dx = q.x - p.x, dz = q.z - p.z, l2 = dx * dx + dz * dz; float t = l2 > 1e-12f ? Mathf.Clamp01(((px - p.x) * dx + (pz - p.z) * dz) / l2) : 0f;
                float ex = p.x + dx * t - px, ez = p.z + dz * t - pz, d = Mathf.Sqrt(ex * ex + ez * ez); if (d < best) { best = d; by = p.y + (q.y - p.y) * t; }
            }
            Seg(a, b); Seg(b, c); Seg(c, a); y = by; return best;
        }

        /// <summary>PSX_LF4_MAPS=file (place ids): what the census sees there, from above, 5 cm a pixel (map_ID_STATE.ppm, north up):
        /// sheets by kind, paint, doubled pavement (red), raised tops (green), line ends (red cross), seams (magenta).</summary>
        static HashSet<string> fcMapIds; static string fcMapTag = "", fcMapDir = "."; static readonly List<(float x, float z, int k)> fcMapMarks = new List<(float, float, int)>();
        static void FcMapMark(float x, float z, int k) { fcMapMarks.Add((x, z, k)); }
        static void FcMapOut(FcPlace pl, int N)
        {
            var px = new byte[N * N * 3]; float half = N * FcCell * 0.5f;
            for (int j = 0; j < N; j++) for (int i = 0; i < N; i++)
            {
                int id = j * N + i, o = ((N - 1 - j) * N + i) * 3; int r = 38, g = 58, b = 34;
                if (fcLay[id] != 0)
                {
                    var t = fcTris[fcTriAt[id]]; CityMeshes.RoadSlot(t.slot, out int prof, out int surf); int v = surf == 0 ? 70 : surf == 1 ? 100 : 150; r = g = b = v;
                    if (prof == CityMeshes.JunctionProfile) { r = v - 18; b = v + 22; }
                    if (((fcTriAt[id] * 7) & 15) < 8) { r -= 5; g -= 5; b -= 5; }
                    if (fcPaint[id] == 1) r = g = b = 255; else if (fcPaint[id] == 2) { r = 255; g = 200; b = 0; }
                    if (fcLay[id] == 2) { r = Mathf.Min(255, r + 70); g = g * 3 / 4; b = b * 3 / 4; }
                }
                if (!float.IsNaN(fcRaised[id]) && (fcLay[id] == 0 || fcRaised[id] - fcTop[id] > 0.04f)) { r = 120; g = 150; b = 110; }
                px[o] = (byte)Mathf.Clamp(r, 0, 255); px[o + 1] = (byte)Mathf.Clamp(g, 0, 255); px[o + 2] = (byte)Mathf.Clamp(b, 0, 255);
            }
            void Dot(int i, int j, int r, int g, int b) { if (i < 0 || j < 0 || i >= N || j >= N) return; int o = ((N - 1 - j) * N + i) * 3; px[o] = (byte)r; px[o + 1] = (byte)g; px[o + 2] = (byte)b; }
            foreach (var (x, z, k) in fcMapMarks)
            {
                int i = Mathf.FloorToInt((x + half) / FcCell), j = Mathf.FloorToInt((z + half) / FcCell);
                if (k == 1) for (int q = -7; q <= 7; q++) { Dot(i + q, j + q, 255, 40, 40); Dot(i + q, j - q, 255, 40, 40); Dot(i + q + 1, j + q, 255, 40, 40); Dot(i + q + 1, j - q, 255, 40, 40); }
                else for (int q = 0; q < 4; q++) Dot(i + (q & 1), j + (q >> 1), k == 2 ? 0 : 255, k == 2 ? 255 : 0, 255);
            }
            fcMapMarks.Clear();
            var head = Encoding.ASCII.GetBytes($"P6\n{N} {N}\n255\n"); var all = new byte[head.Length + px.Length]; Buffer.BlockCopy(head, 0, all, 0, head.Length); Buffer.BlockCopy(px, 0, all, head.Length, px.Length);
            File.WriteAllBytes(Path.Combine(fcMapDir, "map_" + pl.id + "_" + fcMapTag + ".ppm"), all);
        }

        static readonly HashSet<int> fcRowSegs = new HashSet<int>(); static readonly List<LineModel.LineAt> fcRowLines = new List<LineModel.LineAt>(16);
        /// <summary>The roads at a world point (their ribbon within 1.5 m): index, arc / length, lateral / half width, ends' trims and degrees, class.</summary>
        static List<(int e, float s, float lat, float over)> FcRoadsAt(CityMap map, Vector2 w)
        {
            fcRowSegs.Clear(); map.EdgeSegsInRect(w - new Vector2(25f, 25f), w + new Vector2(25f, 25f), fcRowSegs);
            var seen = new HashSet<int>(); var l = new List<(int, float, float, float)>();
            foreach (int packed in fcRowSegs)
            {
                int ei = packed >> 12; if (!seen.Add(ei)) continue; var e = map.edges[ei]; if (e.length < 0.5f) continue;
                float bs = 0f, bd = float.MaxValue, acc = 0f;
                for (int i = 0; i + 1 < e.pts.Length; i++)
                {
                    Vector2 a = e.pts[i], d = e.pts[i + 1] - a; float L2 = d.sqrMagnitude, L = Mathf.Sqrt(L2), t = L2 > 1e-10f ? Mathf.Clamp01(Vector2.Dot(w - a, d) / L2) : 0f; float dd = (w - a - d * t).magnitude;
                    if (dd < bd) { bd = dd; bs = acc + L * t; } acc += L;
                }
                float s = acc > 1e-3f ? bs * e.length / acc : bs; var c = e.PointAt(s); var tg = e.TangentAt(s); float lat = (w.x - c.x) * -tg.y + (w.y - c.y) * tg.x;
                float over = Mathf.Max(Mathf.Abs(lat) - Mathf.Max(e.HalfMax, e.width * 0.5f), bd - Mathf.Abs(lat)); if (over < 1.5f) l.Add((ei, s, lat, over));
            }
            l.Sort((p, q) => p.Item4.CompareTo(q.Item4)); return l;
        }
        static string FcRoadNote(CityMap map, Vector2 w, int max = 3)
        {
            var inv = CultureInfo.InvariantCulture; var sb = new StringBuilder(); int n = 0;
            foreach (var (ei, s, lat, over) in FcRoadsAt(map, w))
            {
                if (n++ >= max) break; var e = map.edges[ei]; float ta = fcTrims != null ? fcTrims.atA[ei] : 0f, tb = fcTrims != null ? fcTrims.atB[ei] : 0f;
                sb.Append(string.Format(inv, "e{0} s{1:0.0}/{2:0.0} t{3:0.0},{4:0.0} lat{5:0.00}/{6:0.0} d{7},{8} c{9}{10}{11}{12} p{13} n{14}; ", ei, s, e.length, ta, tb, lat, Mathf.Max(e.HalfMax, e.width * 0.5f), map.nodeEdges[e.a].Count, map.nodeEdges[e.b].Count, e.cls, e.oneway ? "o" : "", e.link ? "L" : "", e.bridge ? "B" : "", e.profile, LineModel.LayoutOf(e).m.Length));
            }
            return sb.ToString();
        }
        /// <summary>The line model's line nearest the point on each road, 1 m before and 1 m past it along <paramref name="ax"/>:
        /// kind and how far off, "-" none within 0.6 m, "X" past the ribbon's trimmed end.</summary>
        static string FcModelNote(CityMap map, Vector2 w, Vector2 ax)
        {
            var inv = CultureInfo.InvariantCulture; var sb = new StringBuilder(); int n = 0;
            foreach (var (ei, s, lat, over) in FcRoadsAt(map, w))
            {
                if (n++ >= 2) break; var e = map.edges[ei]; var tg = e.TangentAt(s); float c = Vector2.Dot(ax, tg); if (Mathf.Abs(c) < 0.7f) continue; float sg = Mathf.Sign(c);
                float s0 = fcTrims != null ? fcTrims.atA[ei] : 0f, s1 = e.length - (fcTrims != null ? fcTrims.atB[ei] : 0f); var lay = LineModel.LayoutOf(e);
                sb.Append('e').Append(ei).Append(sg > 0 ? "+" : "-");
                foreach (float d in new[] { -1f, -0.1f, 0.1f, 1f, 3f })
                {
                    float sq = s + sg * d; if (sq < s0 - 0.01f || sq > s1 + 0.01f) { sb.Append(" X"); continue; }
                    LineModel.LinesAt(e, sq, fcRowLines); int bk = -1; float bd = 0.6f;
                    foreach (var l in fcRowLines) if (Mathf.Abs(l.lat - lat) < bd) { bd = Mathf.Abs(l.lat - lat); bk = l.k; }
                    sb.Append(bk < 0 ? " -" : string.Format(inv, " k{0}:{1:0.00}", lay.kind[bk], bd));
                }
                sb.Append(string.Format(inv, " noE{0} jcl{1}; ", CityMeshes.CurbNoEdgeLines(e), CityMeshes.IsJcl(e) ? 1 : 0));
            }
            return sb.ToString();
        }
        const string FcRowHeader = "cls\tid\tkind\tx\tz\tdx\tdz\tlen\tval\tslotA\tbyA\tslotB\tbyB\tdy\tgap\tborder\tcol\troads\tmodel\textra\n";
        static void FcRow(string cls, FcPlace pl, Vector2 w, Vector2 dir, float len, float val, int slotA, string byA, int slotB, string byB, float dy, float gap, bool border, int col, string roads, string model, string extra)
        {
            fcRows.Append(string.Format(CultureInfo.InvariantCulture, "{0}\t{1}\t{2}\t{3:0.000}\t{4:0.000}\t{5:0.000}\t{6:0.000}\t{7:0.000}\t{8:0.000}\t{9}\t{10}\t{11}\t{12}\t{13:0.0000}\t{14:0.0000}\t{15}\t{16}\t{17}\t{18}\t{19}\n", cls, pl.id, pl.kind, w.x, w.y, dir.x, dir.y, len, val, slotA, byA, slotB, byB, dy, gap, border ? 1 : 0, col, roads, model, extra));
        }
        static bool FcOnBorder(Vector2 a, Vector2 b)
        {
            float T = CityMeshes.TileSize; bool On(float p, float q) { float k = Mathf.Round(p / T) * T; return Mathf.Abs(p - k) < 0.02f && Mathf.Abs(q - k) < 0.02f; }
            return On(a.x, b.x) || On(a.y, b.y);
        }

        /// <summary>A line's end (from class d).</summary>
        static void FcRowEnd(CityMap map, FcPlace pl, Vector2 E, Vector2 ax, byte col, float L, float W, int N, float half, float c, float jx, float jz)
        {
            var w = pl.p + E; int Ci(float x) => Mathf.FloorToInt((x - jx + half) / c); int Cj(float z) => Mathf.FloorToInt((z - jz + half) / c);
            string By(Vector2 q, out int slot, out float y) { slot = -1; y = 0f; int i = Ci(q.x), j = Cj(q.y); if (i < 0 || j < 0 || i >= N || j >= N || fcLay[j * N + i] == 0) return "-"; var t = fcTris[fcTriAt[j * N + i]]; slot = t.slot; y = fcTop[j * N + i]; return EmAt(pl.p + q, y, slot); }
            string a = By(E - ax * 0.12f, out int sa, out float ya), b = By(E + ax * 0.15f, out int sb, out float yb);
            // what lies ahead on the line's own straight: metres to the first cell of paint, of no pavement, of a raised top, and of another sheet
            float dPaint = -1f, dOff = -1f, dRaise = -1f, dSlot = -1f; var nrm = new Vector2(-ax.y, ax.x);
            for (float d = 0.1f; d <= 25f; d += 0.05f)
            {
                var P = E + ax * d; int i = Ci(P.x), j = Cj(P.y); if (i < 0 || j < 0 || i >= N || j >= N) break; int id = j * N + i;
                if (dPaint < 0f && fcLay[id] != 0 && fcPaint[id] != 0) dPaint = d;
                if (dOff < 0f && fcLay[id] == 0) dOff = d;
                if (dRaise < 0f && !float.IsNaN(fcRaised[id]) && (fcLay[id] == 0 || fcRaised[id] - fcTop[id] > 0.04f)) dRaise = d;
                if (dSlot < 0f && fcLay[id] != 0 && fcTris[fcTriAt[id]].slot != sa) dSlot = d;
                if (dPaint > 0f && dOff > 0f && dRaise > 0f && dSlot > 0f) break;
            }
            // raised kerb beginning beside the end within 8 m ahead (as FcEndNote)
            float kerb = -1f;
            for (float d = 0f; d <= 8f && kerb < 0f; d += 0.25f) for (float lt = -1f; lt <= 1.01f; lt += 0.25f)
            { var P = E + ax * d + nrm * lt; int i = Ci(P.x), j = Cj(P.y); if (i < 0 || j < 0 || i >= N || j >= N) continue; int id = j * N + i; if (!float.IsNaN(fcRaised[id]) && (fcLay[id] == 0 || fcRaised[id] - fcTop[id] > 0.04f)) { kerb = d; break; } }
            // the nearest pavement edge to either side
            float side = -1f; for (float d = 0.05f; d <= 4f && side < 0f; d += 0.05f) for (int sg = -1; sg <= 1; sg += 2) { var P = E - ax * 0.3f + nrm * (sg * d); int i = Ci(P.x), j = Cj(P.y); if (i < 0 || j < 0 || i >= N || j >= N) continue; if (fcLay[j * N + i] == 0) { side = sg * d; break; } }
            FcRow("d", pl, w, ax, L, W, sa, a, sb, b, yb - ya, 0f, FcOnBorder(w, w), col, FcRoadNote(map, w), FcModelNote(map, w, ax), string.Format(CultureInfo.InvariantCulture, "paint {0:0.00} off {1:0.00} raise {2:0.00} slot {3:0.00} kerb {4:0.00} side {5:0.00} r {6:0.0}", dPaint, dOff, dRaise, dSlot, kerb, side, E.magnitude));
        }

        /// <summary>Every patch of doubled pavement (class b's cells joined) of 8 cells or more: size, both sheets, the paint on them.</summary>
        static void FcRowOverlaps(CityMap map, FcPlace pl, int N, float half, float c, float jx, float jz, Func<int, int, bool> In)
        {
            var seen = new HashSet<int>(); var stack = new Stack<int>(); var cells = new List<int>();
            for (int j0 = 1; j0 < N - 1; j0++) for (int i0 = 1; i0 < N - 1; i0++)
            {
                int s0 = j0 * N + i0; if (fcLay[s0] != 2 || seen.Contains(s0) || !In(i0, j0)) continue;
                cells.Clear(); stack.Push(s0); seen.Add(s0); int painted = 0, differ = 0;
                while (stack.Count > 0)
                {
                    int cur = stack.Pop(); cells.Add(cur); int ci = cur % N, cj = cur / N; if (fcPaint[cur] != 0 || fcPaintLow[cur] != 0) painted++; if (fcPaint[cur] != fcPaintLow[cur]) differ++;
                    for (int dj = -1; dj <= 1; dj++) for (int di = -1; di <= 1; di++) { int ni = ci + di, nj = cj + dj; if (!In(ni, nj)) continue; int q = nj * N + ni; if (fcLay[q] == 2 && seen.Add(q)) stack.Push(q); }
                }
                if (cells.Count < 8) continue;
                double sx = 0, sz = 0, sxx = 0, szz = 0, sxz = 0; foreach (int q in cells) { double x = -half + (q % N + 0.5f) * c + jx, z = -half + (q / N + 0.5f) * c + jz; sx += x; sz += z; sxx += x * x; szz += z * z; sxz += x * z; }
                int n = cells.Count; double mx = sx / n, mz = sz / n, vxx = sxx / n - mx * mx, vzz = szz / n - mz * mz, vxz = sxz / n - mx * mz, th = 0.5 * Math.Atan2(2 * vxz, vxx - vzz); var ax = new Vector2((float)Math.Cos(th), (float)Math.Sin(th));
                float lo = float.MaxValue, hi = float.MinValue; int at = cells[0]; float bd = float.MaxValue;
                foreach (int q in cells) { float x = -half + (q % N + 0.5f) * c + jx, z = -half + (q / N + 0.5f) * c + jz, t = x * ax.x + z * ax.y; if (t < lo) lo = t; if (t > hi) hi = t; float d = (x - (float)mx) * (x - (float)mx) + (z - (float)mz) * (z - (float)mz); if (d < bd) { bd = d; at = q; } }
                float px = -half + (at % N + 0.5f) * c + jx, pz = -half + (at / N + 0.5f) * c + jz; var w = pl.p + new Vector2(px, pz);
                // the two top sheets there
                int k1 = -1, k2 = -1; float y1 = float.MinValue, y2 = float.MinValue;
                for (int k = 0; k < fcTris.Count; k++) { var t = fcTris[k]; if (!FcInTri(t, px, pz)) continue; float y = FcYOn(t, px, pz); if (y > y1) { k2 = k1; y2 = y1; k1 = k; y1 = y; } else if (y > y2) { k2 = k; y2 = y; } }
                string a = k1 >= 0 ? EmAt(w, y1, fcTris[k1].slot) : "-", b = k2 >= 0 ? EmAt(w, y2, fcTris[k2].slot) : "-";
                float L = hi - lo + c;
                FcRow("b", pl, w, ax, L, n * c * c, k1 >= 0 ? fcTris[k1].slot : -1, a, k2 >= 0 ? fcTris[k2].slot : -1, b, y1 - y2, n * c * c / L, false, painted, FcRoadNote(map, w), "", $"differ {differ}");
            }
        }

        /// <summary>One open pavement edge of class h: its own sheet, the sheet past it, how far apart they stand, on a tile border or not.</summary>
        static void FcRowSeam(CityMap map, FcPlace pl, FcTri own, Vector3 A, Vector3 B, Vector2 n, float seam, int outTri, float dy)
        {
            var mid = new Vector2(0.5f * (A.x + B.x), 0.5f * (A.z + B.z)); var w = pl.p + mid; var ab = new Vector2(B.x - A.x, B.z - A.z); float len = ab.magnitude;
            var t = fcTris[outTri]; float gap = 99f; for (int q = 0; q <= 4; q++) { float f = 0.1f + 0.2f * q; float px = A.x + (B.x - A.x) * f, pz = A.z + (B.z - A.z) * f; gap = Mathf.Min(gap, FcPtTri(t.a, t.b, t.c, px, pz, out _)); }
            // the nearest open vertex pair: how far each end of this edge is from any vertex of the other sheet's triangles
            float VD(Vector3 p) { float bd = 9f; foreach (var q in fcTris) { if (Mathf.Abs(q.a.y - p.y) > 0.3f) continue; for (int k = 0; k < 3; k++) { var v = k == 0 ? q.a : k == 1 ? q.b : q.c; float dx = v.x - p.x, dz = v.z - p.z, d = Mathf.Sqrt(dx * dx + dz * dz); if (d > 1e-5f && d < bd && ((v - own.a).sqrMagnitude > 1e-10f && (v - own.b).sqrMagnitude > 1e-10f && (v - own.c).sqrMagnitude > 1e-10f)) bd = d; } } return bd; }
            var inP = mid - n * 0.06f; var outP = mid + n * 0.06f; float yi = FcYOn(own, inP.x, inP.y), yo = FcYOn(t, outP.x, outP.y);
            FcRow("h", pl, w, len > 0 ? ab / len : Vector2.right, len, seam, own.slot, EmAt(pl.p + inP, yi, own.slot), t.slot, EmAt(pl.p + outP, yo, t.slot), dy, gap, FcOnBorder(pl.p + new Vector2(A.x, A.z), pl.p + new Vector2(B.x, B.z)), 0, FcRoadNote(map, w), "", string.Format(CultureInfo.InvariantCulture, "vA {0:0.0000} vB {1:0.0000} yA {2:0.000} yB {3:0.000}", VD(A), VD(B), A.y, B.y));
        }

        /// <summary>A sample of class a (every fourth): the sheet that ends, the one that begins again d metres on.</summary>
        static void FcRowGap(CityMap map, FcPlace pl, FcTri own, float px, float pz, Vector2 n, float w, float d, int outTri, float dy)
        {
            var at = new Vector2(px, pz); var t = fcTris[outTri]; var inP = at - n * 0.03f; var outP = at + n * d;
            FcRow("a", pl, pl.p + at, n, w, d, own.slot, EmAt(pl.p + inP, FcYOn(own, inP.x, inP.y), own.slot), t.slot, EmAt(pl.p + outP, FcYOn(t, outP.x, outP.y), t.slot), dy, d, false, 0, FcRoadNote(map, pl.p + at), "", "");
        }

        static void FcRowPair(CityMap map, FcPlace pl, string cls, Vector2 at, Vector2 ax, float len, float off, float gapE, int colA, int colB, int N, float half, float c, float jx, float jz, Vector2 atB)
        {
            int Ci(float x) => Mathf.FloorToInt((x - jx + half) / c); int Cj(float z) => Mathf.FloorToInt((z - jz + half) / c);
            string By(Vector2 q, out int slot, out float y) { slot = -1; y = 0f; int i = Ci(q.x), j = Cj(q.y); if (i < 0 || j < 0 || i >= N || j >= N || fcLay[j * N + i] == 0) return "-"; var t = fcTris[fcTriAt[j * N + i]]; slot = t.slot; y = fcTop[j * N + i]; return EmAt(pl.p + q, y, slot); }
            string a = By(at, out int sa, out float ya), b = By(atB, out int sb, out float yb);
            FcRow(cls, pl, pl.p + at, ax, len, off, sa, a, sb, b, yb - ya, gapE, false, colA * 10 + colB, FcRoadNote(map, pl.p + at), FcModelNote(map, pl.p + at, ax), "");
        }

        /// <summary>LINEFIX-4's one run: the census OLD and NEW with a row a fault (writers' names with NEW), the line gate's two
        /// boxes OFF and ON with the old and the new reading of abutting pieces, then the pictures (PSX_FC_SAMPLE, PSX_FC_HD).
        /// PSX_LF4_STATES (default "OLD,NEW"; NEW2 = NEW with PSX_CITY_LINEFIX4 parts), PSX_LF4_GATE=1, PSX_FC_PART.
        /// -executeMethod PSXRacing.EditorTools.CityRefSpots.RunLineFix4</summary>
        public static void RunLineFix4()
        {
            string dir = FcEnv("PSX_FC_DIR") ?? "fc"; Directory.CreateDirectory(dir); string root = Path.GetDirectoryName(Application.dataPath);
            bool on0 = CityMeshes.LineFixOn; var log = new StringBuilder(); var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                foreach (var st in (FcEnv("PSX_LF4_STATES") ?? "OLD,NEW").Split(','))
                {
                    if (st == "none") break;
                    Lf4State(st);
                    fcRows = new StringBuilder(FcRowHeader); emTiles.Clear(); fcMapDir = dir; fcMapTag = st; fcMapMarks.Clear();
                    if (FcEnv("PSX_LF4_MAPS") != null) fcMapIds = new HashSet<string>(File.ReadAllLines(FcEnv("PSX_LF4_MAPS")).Select(l => l.Split('\t', ' ', ',')[0].Trim()).Where(s => s.Length > 0));
                    FcCensusOnce(st);
                    File.WriteAllText(Path.Combine(dir, "fc_rows_" + st + ".tsv"), fcRows.ToString()); fcRows = null; emTiles.Clear();
                    log.AppendLine($"census {st}: {sw.Elapsed.TotalSeconds:0} s"); File.WriteAllText(Path.Combine(dir, "lf4.txt"), log.ToString());
                }
                // the pictures before the gates (they appear while the rest runs); the HD materials they stamp never reach a census
                if (!string.IsNullOrEmpty(FcEnv("PSX_FC_SAMPLE"))) { fcNoExit = true; try { RunFaultShots(); } finally { fcNoExit = false; } log.AppendLine($"pictures: {sw.Elapsed.TotalSeconds:0} s"); }
                if (FcEnv("PSX_LF4_GATE") == "1")
                    foreach (var bx in new[] { ("std", "-2700,3100,-2200,3600"), ("north", "-3400,17600,-2600,18300") })
                        foreach (var st in (FcEnv("PSX_LF4_GATESTATES") ?? "OLD,NEW").Split(','))
                            foreach (bool oldJoin in new[] { true, false })
                            {
                                Lf4State(st); CityAudit.LgOldJoin = oldJoin; string n = bx.Item1 + "_" + st + (oldJoin ? "_oldread" : "_newread");
                                Environment.SetEnvironmentVariable("PSX_LG_BOX", bx.Item2); Environment.SetEnvironmentVariable("PSX_LG_TAG", "LF4_" + n); Environment.SetEnvironmentVariable("PSX_LG_PLANS", "0");
                                try { CityAudit.RunLineGate(); } catch (Exception ex) { Debug.LogException(ex); }
                                foreach (var ext in new[] { ".txt", ".csv" }) { string src = Path.Combine(root, "city_linegate" + ext); if (File.Exists(src)) File.Copy(src, Path.Combine(dir, "lg_" + n + ext), true); }
                                log.AppendLine($"gate {n}: {sw.Elapsed.TotalSeconds:0} s"); File.WriteAllText(Path.Combine(dir, "lf4.txt"), log.ToString());
                            }
            }
            catch (Exception ex) { log.AppendLine("LF4 FAILED " + ex); Debug.LogException(ex); }
            finally { CityMeshes.ProvHook = null; fcRows = null; fcMapIds = null; CityAudit.LgOldJoin = false; bool f4 = Environment.GetEnvironmentVariable("PSX_CITY_LINEFIX4") == "1"; Lf4State(on0 ? (f4 ? "NEW4" : "NEW") : "OLD"); }
            log.AppendLine($"done {sw.Elapsed.TotalSeconds:0} s"); File.WriteAllText(Path.Combine(dir, "lf4.txt"), log.ToString());
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(0);
        }
        static bool fcNoExit;

        static void Lf4State(string st)
        {
            // OLD: PSX_CITY_LINEFIX off (PC135); P136 / NEW: on as in tonight's PC136; NEW4: with PSX_CITY_LINEFIX4
            CityMeshes.lineFix4Env = st == "NEW4";
            CityMeshes.LineFixOn = st != "OLD"; CityMeshes.lineFixLapsEnv = st != "LAPS"; CityMeshes.lineFixEndsEnv = st != "NOENDS"; CityMeshes.lineFixEdgeEnv = st != "NOEDGE";
            CityMeshes.OnePaveReset();
        }
    }
}
