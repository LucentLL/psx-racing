using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ROADSALL-37 (12-23): WHAT THE DRIVER'S SEAT SHOWED AND THE DRAWINGS HID, counted over the whole city from the baked
    /// meshes (never from the plan), as part of the fault census. PSX_FC_SEAT=1: beside the other classes; =only: these alone.
    /// At every node where two or more roads meet, a disc 26-30 m round (a junction) / as the census (a joint):
    ///
    ///   H  A HOLE: grass (or nothing) inside the pavement: a patch of 0.04 to 6 m2 with neither road nor kerb nor concrete on
    ///      it, at least 15 cm wide, half or more of its edge against the driving surface (n1403: before the island's nose).
    ///   C  A CORNER in a line of the road that runs through (no signal, neither half stops): the painted line is followed on
    ///      the mesh from one side to the other; the directions of the 2 m before and the 2 m after a point differ by over
    ///      5 degrees more than 2.5 m to either side (a curve is not a corner).
    ///   G  A GAP over 0.3 m in such a line where it goes on beyond (not where a road joins on that side of an edge line, not
    ///      over a crosswalk's bars).
    ///   E  A PAVEMENT EDGE (or any steep face of the ground) STANDING FREE IN THE GRASS: grass on both sides, 5 cm to 1 m apart
    ///      in height, with a break in the ground there (an even slope over a buried face is none) (metres).
    ///   L  A LINE THINNER THAN 4.5 cm for over a metre (the rest of a solid line under a broken one: n7842).
    ///   M  A LOOSE MARK: a painted stroke of a line's width, 0.3 to 4.5 m long, on the road (not in a car park) with no stroke of its colour in line
    ///      with it within 14 m on either side, none beside it within 1.6 m (a crosswalk, a hatching, an arrow's parts, an edge line's double) and
    ///      none touching it (South Boulevard: single dashes and a thick arc alone in the open asphalt).
    ///   W  GRASS OVER A SIDEWALK: a patch of 0.25 m2 or more where the lawn lies on top of the walk (n10465).
    /// Out: fc_seat_(tag).tsv one row a place, fc_seatat_(tag).tsv one row a find.
    /// </summary>
    public static partial class CityRefSpots
    {
        static readonly bool scOn = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PSX_FC_SEAT")), scOnly = Environment.GetEnvironmentVariable("PSX_FC_SEAT") == "only";
        static readonly StringBuilder scMend = Environment.GetEnvironmentVariable("PSX_FC_MEND") == "1" ? new StringBuilder() : null; static StringBuilder scTsv, scAt; static float[] scGrass, scWalk; static StringBuilder scPan;
        /// <summary>The gutter pan's faults as its builder meets them, every tile the census builds (CityMeshes.PanChain).</summary>
        static void ScPans() { if (!scOn || scPan != null) return; scPan = new StringBuilder(); CityMeshes.PanFault = (k, p, v) => { lock (scPan) scPan.Append(string.Format(CultureInfo.InvariantCulture, "{0}\t{1:0.00}\t{2:0.00}\t{3:0.00}\n", k, p.x, p.y, v)); }; } static byte[] scMark; static readonly Dictionary<string, int> scSlots = new Dictionary<string, int>();
        static readonly float[] scPr = new float[11]; static readonly bool scWhy = Environment.GetEnvironmentVariable("PSX_FC_SEATWHY") == "1";
        static readonly Vector3 scDbg = ScDbg(); static Vector3 ScDbg() { var v = Environment.GetEnvironmentVariable("PSX_FC_SEATAT"); if (string.IsNullOrEmpty(v)) return default; var q = v.Split(','); return new Vector3(float.Parse(q[0], CultureInfo.InvariantCulture), float.Parse(q[1], CultureInfo.InvariantCulture), float.Parse(q[2], CultureInfo.InvariantCulture)); }   // PSX_FC_SEATAT=x,z,r: the steep faces there, to the log
        const float ScHoleMinM2 = 0.04f, ScHoleMaxM2 = 6f, ScKinkDeg = 5f, ScGapM = 0.3f, ScThinM = 0.045f;

        /// <summary>A tile's other ground: lying triangles (grass and all that is not raised pavement) and the steep ones.</summary>
        static void ScRead(CityMeshes.TileMeshes tm, FcTile t)
        {
            if (!scOn) return; var gv = new List<Vector3>(); var wv = new List<Vector3>(); var gt = new List<Vector3>(); var ss = new List<ushort>(); if (tm.ground == null || tm.groundSlots == null) { t.xv = t.sv = new Vector3[0]; t.ss = new ushort[0]; return; }
            var v = tm.ground.vertices;
            for (int sub = 0; sub < tm.ground.subMeshCount && sub < tm.groundSlots.Length; sub++)
            {
                var s = tm.groundSlots[sub]; bool solid = s == CityMeshes.Slot.Sidewalk || s == CityMeshes.Slot.WalkPaver || s == CityMeshes.Slot.MedianBed || s == CityMeshes.Slot.Pavement; var tr = tm.ground.GetTriangles(sub);
                for (int i = 0; i + 2 < tr.Length; i += 3)
                {
                    var a = v[tr[i]]; var b = v[tr[i + 1]]; var c = v[tr[i + 2]]; var n = Vector3.Cross(b - a, c - a); if (n.sqrMagnitude < 1e-10f) continue;
                    if (n.y > 0f && n.y * n.y >= 0.25f * n.sqrMagnitude) { if (!solid) { gv.Add(a); gv.Add(b); gv.Add(c); } else if (s == CityMeshes.Slot.Sidewalk || s == CityMeshes.Slot.WalkPaver) { wv.Add(a); wv.Add(b); wv.Add(c); } }
                    else if (n.y * n.y < 0.25f * n.sqrMagnitude) { gt.Add(a); gt.Add(b); gt.Add(c); ss.Add((ushort)s); }
                }
            }
            // the faces under open edges: in the road's own mesh, a step under the land's height with the kerbs (CityMeshes.Skirts)
            foreach (var (mesh, id) in new[] { (tm.roads, 9999), (tm.kerbs, 9998), (tm.structure, 9997) }) if (mesh != null) { var rv = mesh.vertices; for (int sub = 0; sub < mesh.subMeshCount; sub++) { var tr = mesh.GetTriangles(sub); for (int i = 0; i + 2 < tr.Length; i += 3) { var a = rv[tr[i]]; var b = rv[tr[i + 1]]; var c = rv[tr[i + 2]]; var n = Vector3.Cross(b - a, c - a); if (n.sqrMagnitude < 1e-10f || n.y * n.y >= 0.25f * n.sqrMagnitude) continue; gt.Add(a); gt.Add(b); gt.Add(c); ss.Add((ushort)id); } } }
            t.xv = gv.ToArray(); t.wv = wv.ToArray(); t.sv = gt.ToArray(); t.ss = ss.ToArray();
        }

        /// <summary>The road that runs through a node: the straightest pair neither of which stops, a name in common first; false at a signal or an all-way stop.</summary>
        static bool ScThrough(CityMap map, int n, List<FcArm> arms, out int iA, out int iB)
        {
            iA = iB = -1; float best = -0.5f; if (fcTrims == null) return false;
            for (int i = 0; i < arms.Count; i++) for (int j = i + 1; j < arms.Count; j++)
            {
                var A = map.edges[arms[i].edge]; var B = map.edges[arms[j].edge]; if (A.oneway && B.oneway && arms[i].fromA == arms[j].fromA) continue;
                float d = Vector2.Dot(arms[i].dir, arms[j].dir); if (d >= -0.5f) continue;
                if (arms.Count >= 3) { int ctl = CitySignals.ControlAt(map, fcTrims, n, A.index, B.index, out bool stops); if (ctl == 4 || ctl == 3) return false; if (stops) continue; }
                if (!string.IsNullOrEmpty(A.name) && A.name == B.name) d -= 1f; if (d < best) { best = d; iA = i; iB = j; }
            }
            return iA >= 0;
        }

        static Dictionary<long, List<int>> scNodes; static CityMap scNodesOf;
        static List<int> ScNodesNear(CityMap map, Vector2 p, float r)
        {
            const float C = 32f; if (!ReferenceEquals(scNodesOf, map)) { scNodesOf = map; scNodes = new Dictionary<long, List<int>>(); for (int i = 0; i < map.nodes.Length; i++) { var q = map.nodes[i]; long k = ((long)Mathf.FloorToInt(q.x / C) << 32) ^ (uint)Mathf.FloorToInt(q.y / C); if (!scNodes.TryGetValue(k, out var l)) scNodes[k] = l = new List<int>(); l.Add(i); } }
            var res = new List<int>(); for (int x = Mathf.FloorToInt((p.x - r) / C); x <= Mathf.FloorToInt((p.x + r) / C); x++) for (int y = Mathf.FloorToInt((p.y - r) / C); y <= Mathf.FloorToInt((p.y + r) / C); y++) if (scNodes.TryGetValue(((long)x << 32) ^ (uint)y, out var l)) foreach (int i in l) if ((map.nodes[i] - p).sqrMagnitude <= r * r) res.Add(i); return res;
        }

        static Dictionary<int, List<CitySignals.Approach>> scBars; static CityMap scBarsOf;
        static void ScPlace(CityMap map, FcPlace pl, Func<int, int, FcTile> tileAt, int N, float half, float c, float jx, float jz)
        {
            if (pl.node < 0) return; var inv = CultureInfo.InvariantCulture; int NN = N * N, h2 = N / 2; long rc2 = (long)(h2 - 3) * (h2 - 3);
            if (scTsv == null) { scTsv = new StringBuilder("id\tkind\tnode\tx\tz\tr\tarms\tholes\thole_m2\tcorners\tgaps\tgap_m\tfree_m\tthin_m\tloose\tbar\tgrown\n"); scAt = new StringBuilder("id\tclass\tx\tz\tvalue\n"); }
            if (scGrass == null) { scWalk = new float[FcNMax * FcNMax]; scGrass = new float[FcNMax * FcNMax]; scMark = new byte[FcNMax * FcNMax]; }
            bool In(int i, int j) => i >= 0 && j >= 0 && i < N && j < N && (long)(i - h2) * (i - h2) + (long)(j - h2) * (j - h2) <= rc2;
            float Cx(int i) => -half + (i + 0.5f) * c + jx; float Cz(int j) => -half + (j + 0.5f) * c + jz;
            int Ci(float x) => Mathf.FloorToInt((x - jx + half) / c); int Cj(float z) => Mathf.FloorToInt((z - jz + half) / c);
            void At(string cls, float x, float z, float val) => scAt.Append(string.Format(inv, "{0}\t{1}\t{2:0.00}\t{3:0.00}\t{4:0.00}\n", pl.id, cls, pl.p.x + x, pl.p.y + z, val));
            for (int i = 0; i < NN; i++) scGrass[i] = scWalk[i] = float.NaN; Array.Clear(scMark, 0, NN);
            // ---- the grass, and the steep faces ----
            float T = CityMeshes.TileSize, R = pl.r; var steep = new List<(Vector3 a, Vector3 b, Vector3 c, int s)>();
            int tx0 = Mathf.FloorToInt((pl.p.x - R) / T), tx1 = Mathf.FloorToInt((pl.p.x + R) / T), tz0 = Mathf.FloorToInt((pl.p.y - R) / T), tz1 = Mathf.FloorToInt((pl.p.y + R) / T);
            for (int tz = tz0; tz <= tz1; tz++) for (int tx = tx0; tx <= tx1; tx++)
            {
                var tl = tileAt(tx, tz); if (tl == null || tl.xv == null) continue; float ox = (float)((double)tl.origin.x - pl.p.x), oz = (float)((double)tl.origin.z - pl.p.y);
                bool Near(ref Vector3 A, ref Vector3 B, ref Vector3 C)
                {
                    A.x += ox; A.z += oz; B.x += ox; B.z += oz; C.x += ox; C.z += oz;
                    if ((A.x < -half && B.x < -half && C.x < -half) || (A.x > half && B.x > half && C.x > half) || (A.z < -half && B.z < -half && C.z < -half) || (A.z > half && B.z > half && C.z > half)) return false;
                    return Mathf.Abs(A.y - pl.y) <= 4f;
                }
                for (int t = 0; t + 2 < tl.xv.Length; t += 3)
                {
                    var A = tl.xv[t]; var B = tl.xv[t + 1]; var C = tl.xv[t + 2]; if (!Near(ref A, ref B, ref C)) continue;
                    FcRaster(A, B, C, N, half, jx, jz, (idx, wa, wb, wc) => { float y = wa * A.y + wb * B.y + wc * C.y; if (float.IsNaN(scGrass[idx]) || y > scGrass[idx]) scGrass[idx] = y; });
                }
                if (tl.wv != null) for (int t = 0; t + 2 < tl.wv.Length; t += 3)
                {
                    var A = tl.wv[t]; var B = tl.wv[t + 1]; var C = tl.wv[t + 2]; if (!Near(ref A, ref B, ref C)) continue;
                    FcRaster(A, B, C, N, half, jx, jz, (idx, wa, wb, wc) => { float y = wa * A.y + wb * B.y + wc * C.y; if (float.IsNaN(scWalk[idx]) || y > scWalk[idx]) scWalk[idx] = y; });
                }
                for (int t = 0, q = 0; t + 2 < tl.sv.Length; t += 3, q++) { var A = tl.sv[t]; var B = tl.sv[t + 1]; var C = tl.sv[t + 2]; if (Near(ref A, ref B, ref C)) steep.Add((A, B, C, tl.ss[q])); }
            }
            bool Road(int idx) => fcLay[idx] != 0; bool Solid(int idx) => fcLay[idx] != 0 || !float.IsNaN(fcRaised[idx]);

            // ---- what closes them (PSX_FC_MEND=1: fc_mend_(tag).tsv, for tools/city/mend_plan.py) ----
            var sm = new List<(int q, Vector2 p, Vector2 low, float hi, float lo)>();
            void Mend(char kind, int surf, float area, List<Vector3> tri)
            {
                if (tri.Count < 3) return; double sx = 0, sy = 0, sz = 0; foreach (var v in tri) { sx += v.x; sy += v.y; sz += v.z; } int n = tri.Count; sx = Math.Round(sx / n + pl.p.x, 3); sy = Math.Round(sy / n, 3); sz = Math.Round(sz / n + pl.p.y, 3);
                scMend.Append(string.Format(inv, "{0}\t{1}\t{2}\t{3:0.000}\t{4:0.000}\t{5:0.000}\t{6:0.00}\t", pl.id, kind, surf, sx, sy, sz, area));
                foreach (var v in tri) scMend.Append(string.Format(inv, "{0:0},{1:0},{2:0} ", (v.x + pl.p.x - sx) * 1000.0, (v.y - sy) * 1000.0, (v.z + pl.p.y - sz) * 1000.0)); scMend.Append('\n');
            }
            // a hole: blocks of 4 x 4 cells over it and 20 cm under its rim, 1 cm below the pavement there
            void MendHole(List<int> cells, float area)
            {
                var near = new HashSet<int>(); var rim = new List<(float x, float z, float y)>(); var surfs = new int[4];
                foreach (int k in cells) for (int dj = -5; dj <= 5; dj++) for (int di = -5; di <= 5; di++) { int x = k % N + di, z = k / N + dj; if (x < 0 || z < 0 || x >= N || z >= N) continue; int w = z * N + x; if (!near.Add(w) || !Road(w) || fcRaised[w] - fcTop[w] > 0.04f) continue; rim.Add((Cx(x), Cz(z), fcTop[w])); if (CityMeshes.RoadSlot(fcTris[fcTriAt[w]].slot, out _, out int sf)) surfs[sf]++; }
                if (rim.Count < 8) return; int surf = 1; for (int s = 0; s < 4; s++) if (surfs[s] > surfs[surf]) surf = s;
                float Y(int i, int j)
                {
                    float x = Cx(i) - 0.5f * c, z = Cz(j) - 0.5f * c; double wy = 0, ws = 0; foreach (var r in rim) { double d2 = (r.x - x) * (double)(r.x - x) + (r.z - z) * (double)(r.z - z) + 1e-3, w = 1.0 / (d2 * d2); wy += w * r.y; ws += w; } float y = (float)(wy / ws) - 0.010f;
                    for (int dj = -1; dj <= 0; dj++) for (int di = -1; di <= 0; di++) { int a = i + di, b = j + dj; if (a < 0 || b < 0 || a >= N || b >= N) continue; int w = b * N + a; if (Road(w)) y = Mathf.Min(y, fcTop[w] - 0.008f); else if (!Solid(w) && !float.IsNaN(scGrass[w]) && scGrass[w] > y - 0.006f && scGrass[w] < y + 0.12f) y = scGrass[w] + 0.006f; } return y;
                }
                var tri = new List<Vector3>(); var done = new HashSet<int>();
                foreach (int k in near)
                {
                    int bi = (k % N) / 4 * 4, bj = (k / N) / 4 * 4; if (!done.Add(bj * N + bi)) continue; if (bi + 4 >= N || bj + 4 >= N) continue;
                    // (never up through anything lower than the pavement: a gutter, a lower road)
                    bool low = false; float y00 = Y(bi, bj), y10 = Y(bi + 4, bj), y01 = Y(bi, bj + 4), y11 = Y(bi + 4, bj + 4), top = Mathf.Max(Mathf.Max(y00, y10), Mathf.Max(y01, y11)); bool any = false;
                    for (int dj = 0; dj < 4; dj++) for (int di = 0; di < 4; di++) { int w = (bj + dj) * N + bi + di; if (!Solid(w)) { any = true; continue; } float t = Road(w) ? fcTop[w] : fcRaised[w]; if (!float.IsNaN(fcRaised[w])) t = Road(w) ? Mathf.Max(t, fcRaised[w]) : t; if (t < top - 0.03f) low = true; } if (low && !any) continue;
                    float x0 = Cx(bi) - 0.5f * c, z0 = Cz(bj) - 0.5f * c, x1 = x0 + 4 * c, z1 = z0 + 4 * c; var A = new Vector3(x0, y00, z0); var B = new Vector3(x1, y10, z0); var C = new Vector3(x1, y11, z1); var D = new Vector3(x0, y01, z1); tri.Add(A); tri.Add(C); tri.Add(B); tri.Add(A); tri.Add(D); tri.Add(C);
                }
                Mend('H', surf, area, tri);
            }
            // a step in the grass: a slope from its top edge down over the low side, no farther than the next pavement
            void MendStep(List<(int q, Vector2 p, Vector2 low, float hi, float lo)> l, Vector2 dir, float step)
            {
                for (int s = 0; s < l.Count;)
                {
                    int e = s; while (e + 1 < l.Count && l[e + 1].q - l[e].q <= 2 && Vector2.Dot(l[e + 1].low, l[s].low) > 0f) e++;
                    var rows = new List<Vector3[]>(); int n = Mathf.Max(1, Mathf.CeilToInt((e - s) * step / 0.4f));
                    float G(Vector2 p, float dflt) { int i = Ci(p.x), j = Cj(p.y); if (!In(i, j)) return dflt; float g = scGrass[j * N + i]; return float.IsNaN(g) ? dflt : g; }
                    for (int k = 0; k <= n; k++)
                    {
                        var r = l[s + (e - s) * k / n]; var p = r.p + dir * (k == 0 ? -0.06f : k == n ? 0.06f : 0f); float st = r.hi - r.lo, w = Mathf.Clamp(4f * st, 0.35f, 1.2f); for (float t = 0.05f; t <= w; t += 0.05f) { var z = p + r.low * t; int i = Ci(z.x), j = Cj(z.y); if (In(i, j) && Solid(j * N + i)) { w = t - 0.04f; break; } } if (w < 0.12f) w = 0.12f;
                        var a = p - r.low * 0.12f; var m = p + r.low * (0.5f * w); var b = p + r.low * w; float ya = Mathf.Max(r.hi, G(a, r.hi)) + 0.004f, yb = G(b, r.lo) - 0.01f, ym = Mathf.Max(0.5f * (ya + yb), G(m, r.lo) + 0.006f);
                        rows.Add(new[] { new Vector3(a.x, ya, a.y), new Vector3(m.x, ym, m.y), new Vector3(b.x, yb, b.y) });
                    }
                    var tri = new List<Vector3>(); for (int k = 0; k + 1 < rows.Count; k++) for (int z = 0; z < 2; z++) { var A = rows[k][z]; var B = rows[k + 1][z]; var C = rows[k + 1][z + 1]; var D = rows[k][z + 1]; tri.Add(A); tri.Add(B); tri.Add(C); tri.Add(A); tri.Add(C); tri.Add(D); }
                    Mend('E', 0, (e - s + 1) * step, tri); s = e + 1;
                }
            }

            // ---- H: grass inside the pavement ----
            var lotsNear = new List<CityMap.Lot>(); foreach (var l in map.lots) if (l.ring != null && l.box.x <= pl.p.x + R && l.box.z >= pl.p.x - R && l.box.y <= pl.p.y + R && l.box.w >= pl.p.y - R) lotsNear.Add(l);
            bool LotAt(float x, float z) { var q = new Vector2(x, z); if (CityMeshes.SurveyPavedAt(map, q, 0.05f)) return true; foreach (var l in lotsNear) { bool ins = false; var r = l.ring; for (int u = 0, v = r.Length - 1; u < r.Length; v = u++) if ((r[u].y > z) != (r[v].y > z) && x < (r[v].x - r[u].x) * (z - r[u].y) / (r[v].y - r[u].y) + r[u].x) ins = !ins; if (ins) return true; } return false; }
            // open cells = 3 x 3 cells of nothing but grass (a crack under 15 cm joins nothing)
            int holes = 0; float holeM2 = 0f; bool junction = pl.arms.Count >= 3;
            for (int j = 1; j < N - 1; j++) for (int i = 1; i < N - 1; i++)
            {
                int idx = j * N + i; bool open = true;
                for (int dj = -1; dj <= 1 && open; dj++) for (int di = -1; di <= 1; di++) if (Solid(idx + dj * N + di)) { open = false; break; }
                if (open) scMark[idx] = 1;
            }
            var comp = new List<int>();
            for (int j = 1; j < N - 1; j++) for (int i = 1; i < N - 1; i++)
            {
                int s0 = j * N + i; if (scMark[s0] != 1 || !In(i, j)) continue;
                comp.Clear(); comp.Add(s0); scMark[s0] = 2; bool outside = false; int nRoad = 0, nSolid = 0, nLot = 0;
                for (int h = 0; h < comp.Count; h++)
                {
                    int k = comp[h], x = k % N, z = k / N; if (!In(x, z)) { outside = true; continue; }
                    for (int d = 0; d < 4; d++)
                    {
                        int nx = x + (d == 0 ? 1 : d == 1 ? -1 : 0), nz = z + (d == 2 ? 1 : d == 3 ? -1 : 0); if (nx < 1 || nz < 1 || nx >= N - 1 || nz >= N - 1) { outside = true; continue; }
                        int q = nz * N + nx; if (scMark[q] == 1) { scMark[q] = 2; comp.Add(q); continue; } if (scMark[q] != 0) continue;
                        // the edge of the open patch: what stands two cells on
                        int qx = x + (nx - x) * 2, qz = z + (nz - z) * 2; if (qx < 0 || qz < 0 || qx >= N || qz >= N) continue; int w = qz * N + qx; if (Road(w) && !(fcRaised[w] - fcTop[w] > 0.04f)) { nRoad++; if (LotAt(Cx(qx) + pl.p.x, Cz(qz) + pl.p.y)) nLot++; } else if (Solid(w)) nSolid++;
                    }
                }
                // (the patch without its rim: half a cell and more on every side)
                float area = comp.Count * c * c; if (outside || !junction || area < ScHoleMinM2 || area > ScHoleMaxM2 || nRoad < 2 * nSolid || nLot * 5 > nRoad) continue;   // (a planting strip between a walk or the road and a car park is none)
                float mx = 0f, mz = 0f; foreach (int k in comp) { mx += Cx(k % N); mz += Cz(k / N); } holes++; holeM2 += area; At("H", mx / comp.Count, mz / comp.Count, area); if (scMend != null) MendHole(comp, area);
            }

            // ---- W: grass over a sidewalk (n10465: a block of lawn across the walk) ----
            int grown = 0; Array.Clear(scMark, 0, NN); for (int k = 0; k < NN; k++) if (!Road(k) && !float.IsNaN(scWalk[k]) && !float.IsNaN(scGrass[k]) && scGrass[k] > scWalk[k] + 0.004f && scGrass[k] < scWalk[k] + 0.5f) scMark[k] = 1;
            for (int s0 = 0; s0 < NN; s0++)
            {
                if (scMark[s0] != 1 || !In(s0 % N, s0 / N)) continue; comp.Clear(); comp.Add(s0); scMark[s0] = 2;
                for (int h = 0; h < comp.Count; h++) { int k = comp[h], x = k % N, z = k / N; for (int d = 0; d < 4; d++) { int nx = x + (d == 0 ? 1 : d == 1 ? -1 : 0), nz = z + (d == 2 ? 1 : d == 3 ? -1 : 0); if (nx < 0 || nz < 0 || nx >= N || nz >= N) continue; int q = nz * N + nx; if (scMark[q] == 1) { scMark[q] = 2; comp.Add(q); } } }
                float area = comp.Count * c * c; if (area < 0.25f) continue; bool broad = false; foreach (int k in comp) { int x = k % N, z = k / N; if (x < 4 || z < 4 || x >= N - 4 || z >= N - 4) continue; bool all = true; for (int dz = -4; dz <= 4 && all; dz += 2) for (int dx = -4; dx <= 4 && all; dx += 2) all = scMark[k + dz * N + dx] == 2; if (all) { broad = true; break; } } if (!broad) continue;   // (0.45 m each way: grass over the back of a lot's 0.3 m kerb is no fault)
                float mx = 0f, mz = 0f; foreach (int k in comp) { mx += Cx(k % N); mz += Cz(k / N); } grown++; At("W", mx / comp.Count, mz / comp.Count, area);
            }

            // ---- E: a steep face with grass on both sides ----
            Array.Clear(scMark, 0, NN); float freeM = 0f;
            // (PSX_FC_SEATWHY=1) the ground 40 cm to either side of a find, every 5 cm
            string ScAcross(Vector2 p, Vector2 nr) { var sb = new StringBuilder(); for (int z = -8; z <= 8; z++) { var pz = p + nr * (z * 0.05f); int iz = Ci(pz.x), jz = Cj(pz.y); if (!In(iz, jz)) { sb.Append(" out"); continue; } int k = jz * N + iz; sb.Append(Solid(k) ? (Road(k) ? " R" : " S") : " g"); if (!float.IsNaN(scGrass[k])) sb.Append((scGrass[k] * 100f).ToString("0", inv)); } return sb.ToString(); }
            foreach (var (a, b, cc, slot) in steep)
            {
                // the longest edge in plan
                var pa = new Vector2(a.x, a.z); var pb = new Vector2(b.x, b.z); var pc = new Vector2(cc.x, cc.z); float l0 = (pb - pa).magnitude, l1 = (pc - pb).magnitude, l2 = (pa - pc).magnitude; Vector3 u, v;
                if (l0 >= l1 && l0 >= l2) { u = a; v = b; } else if (l1 >= l2) { u = b; v = cc; } else { u = cc; v = a; }
                var d = new Vector2(v.x - u.x, v.z - u.z); float len = d.magnitude; if (len < 0.2f) continue; d /= len; var nr = new Vector2(-d.y, d.x); int m = Mathf.CeilToInt(len / c); float hot = 0f; Vector2 mid = default; sm.Clear();
                if (scDbg.z > 0f && ((new Vector2(u.x + v.x, u.z + v.z) * 0.5f) + pl.p - new Vector2(scDbg.x, scDbg.y)).magnitude < scDbg.z)
                {
                    var sb = new StringBuilder($"[seat] {pl.id} slot {slot} ({u.x + pl.p.x:0.00},{u.y:0.000},{u.z + pl.p.y:0.00})-({v.x + pl.p.x:0.00},{v.y:0.000},{v.z + pl.p.y:0.00}) low {Mathf.Min(a.y, Mathf.Min(b.y, cc.y)):0.000} |"); var pm = new Vector2(u.x + v.x, u.z + v.z) * 0.5f;
                    for (int z = -4; z <= 4; z++) { var pz = pm + nr * (z * 0.05f); int iz = Ci(pz.x), jz2 = Cj(pz.y); if (!In(iz, jz2)) { sb.Append(" out"); continue; } int kz = jz2 * N + iz; sb.Append(fcLay[kz] != 0 ? $" R{fcTop[kz]:0.000}" : "").Append(!float.IsNaN(fcRaised[kz]) ? $" S{fcRaised[kz]:0.000}" : "").Append(float.IsNaN(scGrass[kz]) ? " -" : $" g{scGrass[kz]:0.000}"); } Debug.Log(sb.ToString());
                }
                for (int q = 0; q < m; q++)
                {
                    var p = new Vector2(u.x, u.z) + d * ((q + 0.5f) * len / m); int i = Ci(p.x), j = Cj(p.y); if (!In(i, j)) continue; int idx = j * N + i; if (scMark[idx] != 0) continue;
                    var p1 = p + nr * 0.12f; var p2 = p - nr * 0.12f; int i1 = Ci(p1.x), j1 = Cj(p1.y), i2 = Ci(p2.x), j2 = Cj(p2.y); if (!In(i1, j1) || !In(i2, j2)) continue; int k1 = j1 * N + i1, k2 = j2 * N + i2;
                    if (Solid(k1) || Solid(k2)) continue; float y1 = scGrass[k1], y2 = scGrass[k2]; if (float.IsNaN(y1) || float.IsNaN(y2)) continue; 
                    // the lowest ground from 12 cm on one side to 12 cm on the other (two strips a hand apart show the face between them), against the higher side
                    float lo = Mathf.Min(y1, y2); bool clear = true; for (int z = -2; z <= 2 && clear; z++) { var pz = p + nr * (z * 0.05f); int iz = Ci(pz.x), jz2 = Cj(pz.y); if (!In(iz, jz2)) continue; int kz = jz2 * N + iz; if (Solid(kz)) clear = false; else if (!float.IsNaN(scGrass[kz])) lo = Mathf.Min(lo, scGrass[kz]); } if (!clear) continue;
                    float hi = Mathf.Max(y1, y2), st = hi - lo; if (st < 0.05f || st > 1f) continue; float yf = Mathf.Max(a.y, Mathf.Max(b.y, cc.y)); if (yf < lo + 0.04f || Mathf.Min(a.y, Mathf.Min(b.y, cc.y)) > hi - 0.02f) continue;   // (the face lies under the grass, or over it)
                    // (12-23, second reading: ground that falls evenly over a face buried under it shows no edge, however steep it is. The height must break within
                    // one or two cells by 3.5 or 5 cm more than the ground's own fall to either side)
                    for (int z = -5; z <= 5; z++) { var pz = p + nr * (z * 0.05f); int iz = Ci(pz.x), jz2 = Cj(pz.y); scPr[z + 5] = !In(iz, jz2) || Solid(jz2 * N + iz) ? float.NaN : scGrass[jz2 * N + iz]; }
                    float Fall(int from, int way) { for (int w = 3; w >= 1; w--) { int o = from + way * w; if (o < 0 || o > 10 || float.IsNaN(scPr[o]) || float.IsNaN(scPr[from])) continue; return Mathf.Abs(scPr[o] - scPr[from]) / w; } return 0f; }
                    bool breaks = false; for (int w = 1; w <= 2 && !breaks; w++) for (int z = 3; z + w <= 7 && !breaks; z++) if (!float.IsNaN(scPr[z]) && !float.IsNaN(scPr[z + w])) breaks = Mathf.Abs(scPr[z + w] - scPr[z]) - w * Mathf.Max(Fall(z, -1), Fall(z + w, 1)) >= (w == 1 ? 0.035f : 0.05f);
                    if (!breaks) continue;
                    for (int dj = -1; dj <= 1; dj++) for (int di = -1; di <= 1; di++) { int z = idx + dj * N + di; if (z >= 0 && z < NN) scMark[z] = 1; }
                    hot += len / m; mid = p; if (scMend != null) { bool up = y1 > y2; sm.Add((q, p, up ? -nr : nr, hi, lo)); }
                }
                if (hot > 0f && scMend != null) MendStep(sm, d, len / m);
                if (hot > 0f) { hot = Mathf.Max(hot, c); freeM += hot; string sn = slot == 9999 ? "road" : slot == 9998 ? "with the kerbs" : slot == 9997 ? "structure" : ((CityMeshes.Slot)slot).ToString(); scSlots.TryGetValue(sn, out int sc); scSlots[sn] = sc + 1; if (hot >= 0.15f) { At("E", mid.x, mid.y, hot); if (scWhy) Debug.Log(string.Format(inv, "[E] {0} {1} {2:0.00} m ({3:0.00},{4:0.000},{5:0.00})-({6:0.00},{7:0.000},{8:0.00}) low {9:0.000} at ({10:0.00},{11:0.00}) {12}", pl.id, sn, hot, u.x + pl.p.x, u.y, u.z + pl.p.y, v.x + pl.p.x, v.y, v.z + pl.p.y, Mathf.Min(a.y, Mathf.Min(b.y, cc.y)), mid.x + pl.p.x, mid.y + pl.p.y, ScAcross(mid, nr))); } }
            }

            // ---- C, G: the lines of the road that runs through ----
            int corners = 0, gaps = 0; float gapM = 0f;
            if (ScThrough(map, pl.node, pl.arms, out int iA, out int iB))
            {
                var found = new List<Vector2>(); byte PaintAt(Vector2 p) { int i = Ci(p.x), j = Cj(p.y); return In(i, j) && fcLay[j * N + i] != 0 ? fcPaint[j * N + i] : (byte)0; }
                // the middle of the painted run of this colour nearest to p on the line through it across D (within w); NaN: none
                float Across(Vector2 p, Vector2 D, float w, byte col, out float wide)
                {
                    var nr = new Vector2(-D.y, D.x); float best = float.NaN, at = float.NaN; wide = 0f; int m = Mathf.CeilToInt((w + 0.2f) / 0.025f); float from = float.NaN;
                    for (int q = -m; q <= m + 1; q++)
                    {
                        float o = q * 0.025f; bool on = q <= m && PaintAt(p + nr * o) == col;
                        if (on && float.IsNaN(from)) from = o; if (on || float.IsNaN(from)) continue;
                        float cen = 0.5f * (from + o - 0.025f), wd = o - from; from = float.NaN; if (wd > 0.4f || Mathf.Abs(cen) > w) continue; if (float.IsNaN(best) || Mathf.Abs(cen) < best) { best = Mathf.Abs(cen); at = cen; wide = wd; }
                    }
                    return at;
                }
                var arA = pl.arms[iA]; var arB = pl.arms[iB]; var eA = map.edges[arA.edge]; float d0 = Mathf.Min(R - 1.5f, eA.length - 0.5f); float sA = arA.fromA ? d0 : eA.length - d0;
                // another road's mouth within r of a gap (it belongs to another node: a divided road, a joint beside the junction)
                bool Mouth(Vector2 g0, float r)
                {
                    var g = g0 + pl.p;
                    foreach (int m in ScNodesNear(map, g, r)) { if (m == pl.node) continue; int k = 0; foreach (int ei in map.nodeEdges[m]) if (map.edges[ei].a != map.edges[ei].b) k++; if (k >= 3) return true; }
                    return false;
                }
                // is there a road on the left / right of the way A to B?
                bool sideL = false, sideR = false; var way = -arA.dir;
                for (int q = 0; q < pl.arms.Count; q++) { if (q == iA || q == iB) continue; float tb = Vector2.SignedAngle(way, arB.dir), tq = Vector2.SignedAngle(way, pl.arms[q].dir); if (tq > tb) sideL = true; else sideR = true; }
                if (d0 > 4f)
                {
                    var P0 = eA.PointAt(sA) - pl.p; var D0 = eA.TangentAt(sA) * (arA.fromA ? -1f : 1f); var nr0 = new Vector2(-D0.y, D0.x); var starts = new List<(Vector2 p, byte col, float lat)>();
                    // every painted run across the road, looked for on 5 m of it (a broken line's gap)
                    float wd0 = arA.half + 3f; byte cur = 0; float fr = 0f;
                    for (float o = -wd0; o <= wd0; o += 0.025f) { byte q = PaintAt(P0 + nr0 * o); if (q == cur) continue; if (cur != 0 && o - fr <= 0.4f) starts.Add((P0 + nr0 * (0.5f * (fr + o)), cur, 0.5f * (fr + o))); cur = q; fr = o; }
                    float latL = float.MinValue, latR = float.MaxValue; foreach (var st in starts) if (st.col == 1) { latL = Mathf.Max(latL, st.lat); latR = Mathf.Min(latR, st.lat); }
                    foreach (var st in starts)
                    {
                        bool white = st.col == 1; if (white && st.lat != latL && st.lat != latR) continue; bool left = latL == latR ? st.lat > 0f : st.lat == latL; if (white && arA.half - Mathf.Abs(st.lat) > 2.5f) continue;
                        var path = new List<Vector2> { st.p }; var brk = new List<int>(); var D = D0; var P = st.p; float run = 0f; bool solid = true, lost = false; var gl = new List<(Vector2 a, Vector2 b)>();
                        for (int step = 0; step < 600 && !lost; step++)
                        {
                            var nx = P + D * 0.25f; float o = Across(nx, D, 0.22f, st.col, out _);
                            if (!float.IsNaN(o))
                            {
                                P = nx + new Vector2(-D.y, D.x) * o; path.Add(P); run += 0.25f; int k0 = brk.Count > 0 ? brk[brk.Count - 1] : 0; int bk = Mathf.Max(k0, path.Count - 7);
                                if (path.Count - 1 - bk >= 4) D = (P - path[bk]).normalized; continue;
                            }
                            // lost: does it go on ahead?
                            lost = true;
                            for (float g = 0.5f; g <= 14f; g += 0.25f)
                            {
                                var q = P + D * g; if (!In(Ci(q.x), Cj(q.y))) break; float o2 = Across(q, D, Mathf.Min(1.5f, 0.25f + 0.12f * g), st.col, out _); if (float.IsNaN(o2)) continue;
                                var P2 = q + new Vector2(-D.y, D.x) * o2; gl.Add((P, P2)); P = P2; if (g >= 1.25f) brk.Add(path.Count); path.Add(P); lost = false; break;
                            }
                            if (path.Count > 1 && gl.Count > 0 && run < 4.5f) { solid = false; break; }   // a broken line
                        }
                        if (!solid || run < 5f) continue; var end = path[path.Count - 1]; if (Vector2.Dot(end, arB.dir) < 4f) continue;   // it does not go through
                        // corners
                        float Dir(int a0, int a1)
                        {
                            double sx = 0, sy = 0, sxx = 0, syy = 0, sxy = 0; int m = a1 - a0 + 1; for (int q = a0; q <= a1; q++) { sx += path[q].x; sy += path[q].y; } sx /= m; sy /= m; for (int q = a0; q <= a1; q++) { double x = path[q].x - sx, y = path[q].y - sy; sxx += x * x; syy += y * y; sxy += x * y; }
                            float th = (float)(0.5 * Math.Atan2(2 * sxy, sxx - syy)) * Mathf.Rad2Deg; var ch = path[a1] - path[a0]; if (Mathf.Cos(th * Mathf.Deg2Rad) * ch.x + Mathf.Sin(th * Mathf.Deg2Rad) * ch.y < 0f) th += 180f; return th;
                        }
                        float Turn(int i) { if (i - 8 < 0 || i + 8 >= path.Count) return float.NaN; foreach (int b in brk) if (b > i - 8 && b <= i + 8) return float.NaN; return Mathf.Abs(Mathf.DeltaAngle(Dir(i - 8, i), Dir(i, i + 8))); }
                        for (int i = 8; i + 8 < path.Count; i++)
                        {
                            float t = Turn(i); if (float.IsNaN(t) || t <= ScKinkDeg) continue; float t1 = Turn(i - 10), t2 = Turn(i + 10); if (float.IsNaN(t1)) t1 = 0f; if (float.IsNaN(t2)) t2 = 0f; if (t - Mathf.Max(t1, t2) <= ScKinkDeg) continue;
                            // the sharpest of the next 2 m
                            int bi = i; float bt = t; for (int q = i + 1; q < i + 8 && q + 8 < path.Count; q++) { float tq = Turn(q); if (tq > bt) { bt = tq; bi = q; } } i += 12;
                            bool have = false; foreach (var f in found) if ((f - path[bi]).sqrMagnitude < 1.5f) have = true; if (have) continue; found.Add(path[bi]); corners++; At(white ? "Cw" : "Cy", path[bi].x, path[bi].y, bt);
                        }
                        foreach (var (ga, gb) in gl)
                        {
                            float g = (gb - ga).magnitude - 0.25f; if (g <= ScGapM) continue; if (white ? (left ? sideL : sideR) || Mouth(0.5f * (ga + gb), 0.5f * g + 6f)
                                : g >= 3.5f && ((map.edges[arA.edge].oneway && map.edges[arB.edge].oneway ? sideL : sideL || sideR) || Mouth(0.5f * (ga + gb), 0.5f * g + 6f))) continue;   // (a yellow line opens where a road joins, on either side: MUTCD 3B.01 - by a road's width, 3.5 m and more; a shorter opening is a broken line, and one half's yellow line opens to the left alone; a divided road's side street hangs on the other half's node)
                            // a crosswalk's bars, a stop line beside the gap
                            var gd = (gb - ga).normalized; var gn = new Vector2(-gd.y, gd.x); bool bars = false; for (float s = 0.2f; s < g && !bars; s += 0.15f) for (float o = -1.5f; o <= 1.5f && !bars; o += 0.1f) if (Mathf.Abs(o) > 0.3f && PaintAt(ga + gd * s + gn * o) == 1 && PaintAt(ga + gd * s + gn * (o + 0.15f)) == 1) bars = true; if (bars) continue;
                            var gm = 0.5f * (ga + gb); bool have = false; foreach (var f in found) if ((f - gm).sqrMagnitude < 1.5f) have = true; if (have) continue; found.Add(gm); gaps++; gapM += g; At(white ? "Gw" : "Gy", gm.x, gm.y, g);
                        }
                    }
                }
            }

            // ---- B: a stop line nearer to its crosswalk than 4 ft (1.2 m; counted under 1.0 m) ----
            int close = 0; if (scBars == null || !ReferenceEquals(scBarsOf, map)) { scBarsOf = map; scBars = new Dictionary<int, List<CitySignals.Approach>>(); foreach (var jn in CitySignals.All(map, CityMeshes.NodeTrims(map))) if (jn.approaches != null) foreach (var a in jn.approaches) if (jn.signal || a.ctl == 2) { if (!scBars.TryGetValue(a.node, out var bl)) scBars[a.node] = bl = new List<CitySignals.Approach>(); bl.Add(a); } }
            if (scBars.TryGetValue(pl.node, out var bars9)) foreach (var a in bars9)
            {
                int hit = 0; float near = 9f; Vector2 at9 = default; for (float o = a.inL + 0.3f; o <= a.inR - 0.3f; o += 0.2f)
                {
                    var p0 = a.at + a.Right * o - pl.p; bool bar = false; float d0 = 0f; for (float d = -0.6f; d <= 0.6f && !bar; d += 0.05f) { int i = Ci(p0.x + a.u.x * d), j2 = Cj(p0.y + a.u.y * d); bar = In(i, j2) && fcPaint[j2 * N + i] == 1; d0 = d; } if (!bar) continue;
                    float from = d0; while (from < d0 + 0.9f) { var q = p0 + a.u * from; int i = Ci(q.x), j2 = Cj(q.y); if (!In(i, j2) || fcPaint[j2 * N + i] != 1) break; from += 0.025f; }
                    if (from > d0 + 0.85f) continue;   // (along a lane line, no bar)
                    for (float d = from + 0.05f; d < from + 1.0f; d += 0.025f) { var q = p0 + a.u * d; int i = Ci(q.x), j2 = Cj(q.y); if (!In(i, j2)) break; if (fcPaint[j2 * N + i] == 1) { hit++; if (d - from < near) { near = d - from; at9 = q; } break; } }
                }
                if (hit >= 4) { close++; At("B", at9.x, at9.y, near); }
            }
            // ---- M: loose marks ----
            int loose = 0;
            {
                Array.Clear(scMark, 0, NN); var st = new List<(Vector2 a, Vector2 b, Vector2 d, float len, float wide, byte col, int n)>(); var q = new List<int>();
                for (int j = 1; j < N - 1; j++) for (int i = 1; i < N - 1; i++)
                {
                    int s0 = j * N + i; byte col = fcPaint[s0]; if (col == 0 || fcLay[s0] == 0 || scMark[s0] != 0) continue; q.Clear(); q.Add(s0); scMark[s0] = 1; double sx = 0, sy = 0, sxx = 0, syy = 0, sxy = 0;
                    for (int h = 0; h < q.Count; h++)
                    {
                        int k = q[h], x = k % N, z = k / N; double wx = Cx(x), wz = Cz(z); sx += wx; sy += wz; sxx += wx * wx; syy += wz * wz; sxy += wx * wz; if (x < 1 || z < 1 || x >= N - 1 || z >= N - 1) continue;
                        for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++) { int w = k + dz * N + dx; if (scMark[w] == 0 && fcPaint[w] == col && fcLay[w] != 0) { scMark[w] = 1; q.Add(w); } }
                    }
                    int m = q.Count; if (m < 6) continue; double mx = sx / m, my = sy / m, cxx = sxx / m - mx * mx, cyy = syy / m - my * my, cxy = sxy / m - mx * my; double th = 0.5 * Math.Atan2(2 * cxy, cxx - cyy); var d = new Vector2((float)Math.Cos(th), (float)Math.Sin(th));
                    float lo = float.MaxValue, hi = float.MinValue; foreach (int k in q) { float t = Vector2.Dot(new Vector2(Cx(k % N), Cz(k / N)), d); lo = Mathf.Min(lo, t); hi = Mathf.Max(hi, t); } float len = hi - lo + c, wide = m * c * c / len; var mid = new Vector2((float)mx, (float)my); float tm = Vector2.Dot(mid, d);
                    st.Add((mid + d * (lo - tm), mid + d * (hi - tm), d, len, wide, col, m));
                }
                foreach (var s in st)
                {
                    if (s.len < 0.3f || s.len > 4.5f || s.wide > 0.26f || s.len < 2.2f * s.wide) continue; var mid = 0.5f * (s.a + s.b); int mi = Ci(mid.x), mj = Cj(mid.y); if (!In(mi, mj) || LotAt(mid.x + pl.p.x, mid.y + pl.p.y)) continue; bool has = false;
                    var e0 = s.a - s.d * 14f; var e1 = s.b + s.d * 14f; if (!In(Ci(e0.x), Cj(e0.y)) && !In(Ci(e1.x), Cj(e1.y))) continue;
                    foreach (var o in st)
                    {
                        if (o.a == s.a && o.b == s.b) continue;
                        // near its side or touching: the nearest point of the other stroke
                        for (int z = 0; z <= 8 && !has; z++) { var p = Vector2.Lerp(o.a, o.b, z / 8f) - mid; float t = Mathf.Abs(Vector2.Dot(p, s.d)) - 0.5f * s.len, l = Mathf.Abs(p.x * -s.d.y + p.y * s.d.x); if (t <= 0.4f && l <= 1.6f) has = true; else if (o.col == s.col && t > 0f && t <= 14f && l <= 0.5f + 0.12f * t) has = true; }
                        if (!has) { var ab = o.b - o.a; float l2 = ab.sqrMagnitude; for (int z = 0; z < 3 && !has; z++) { var p = z == 0 ? s.a : z == 1 ? s.b : mid; float t = l2 > 1e-6f ? Mathf.Clamp01(Vector2.Dot(p - o.a, ab) / l2) : 0f; if ((o.a + ab * t - p).magnitude < 1.2f) has = true; } }
                        if (has) break;
                    }
                    if (has) continue; if ((!In(Ci(e0.x), Cj(e0.y)) || !In(Ci(e1.x), Cj(e1.y))) && s.len > 1.5f) continue;   // (its neighbour may lie outside the disc)
                    loose++; At("M", mid.x, mid.y, s.len);
                }
            }

            // ---- L: lines a hair wide ----
            float thinM = 0f;
            for (int k = 0; k < fcTris.Count; k++)
            {
                var t = fcTris[k]; if (!t.narrow) continue; var pa = new Vector2(t.a.x, t.a.z); var pb = new Vector2(t.b.x, t.b.z); var pc = new Vector2(t.c.x, t.c.z); float l0 = (pb - pa).magnitude, l1 = (pc - pb).magnitude, l2 = (pa - pc).magnitude, L = Mathf.Max(l0, Mathf.Max(l1, l2));
                float ar = Mathf.Abs((pb.x - pa.x) * (pc.y - pa.y) - (pc.x - pa.x) * (pb.y - pa.y)); if (L < 0.5f || ar / L > 0.045f || ar / L < 0.002f) continue;
                byte Cls(in FcTri q, Vector2 p, out float y)
                {
                    y = float.MinValue; double area = (double)(q.b.x - q.a.x) * (q.c.z - q.a.z) - (double)(q.c.x - q.a.x) * (q.b.z - q.a.z); if (Math.Abs(area) < 1e-12) return 255;
                    double wa = ((q.b.x - p.x) * (double)(q.c.z - p.y) - (q.c.x - p.x) * (double)(q.b.z - p.y)) / area, wb = ((q.c.x - p.x) * (double)(q.a.z - p.y) - (q.a.x - p.x) * (double)(q.c.z - p.y)) / area, wc = 1.0 - wa - wb; if (wa < 0 || wb < 0 || wc < 0) return 255;
                    y = (float)(wa * q.a.y + wb * q.b.y + wc * q.c.y); float u = (float)(wa * q.ua.x + wb * q.ub.x + wc * q.uc.x), v = (float)(wa * q.ua.y + wb * q.ub.y + wc * q.uc.y); u -= Mathf.Floor(u); v -= Mathf.Floor(v);
                    return q.tex.cls[Mathf.Min(q.tex.h - 1, (int)(v * q.tex.h)) * q.tex.w + Mathf.Min(q.tex.w - 1, (int)(u * q.tex.w))];
                }
                var cen = (pa + pb + pc) / 3f; int ci = Ci(cen.x), cj = Cj(cen.y); if (!In(ci, cj)) continue; byte col = Cls(t, cen, out float y0); if (col == 0 || col == 255 || y0 < fcTop[cj * N + ci] - 0.02f) continue;
                var ld = l0 >= l1 && l0 >= l2 ? pb - pa : l1 >= l2 ? pc - pb : pa - pc; ld /= L; var ln = new Vector2(-ld.y, ld.x); float wide = 0f;
                var cand = new List<int>(); for (int q = 0; q < fcTris.Count; q++) { var w = fcTris[q]; if (Mathf.Min(w.a.x, Mathf.Min(w.b.x, w.c.x)) > cen.x + 0.1f || Mathf.Max(w.a.x, Mathf.Max(w.b.x, w.c.x)) < cen.x - 0.1f || Mathf.Min(w.a.z, Mathf.Min(w.b.z, w.c.z)) > cen.y + 0.1f || Mathf.Max(w.a.z, Mathf.Max(w.b.z, w.c.z)) < cen.y - 0.1f) continue; cand.Add(q); }
                for (int sg = -1; sg <= 1; sg += 2)
                    for (int st = sg < 0 ? 0 : 1; st <= 14; st++)
                    {
                        var p = cen + ln * (sg * st * 0.005f); float yb = float.MinValue; byte cb = 0; foreach (int q in cand) { byte cq = Cls(fcTris[q], p, out float y); if (cq != 255 && y > yb) { yb = y; cb = cq; } }
                        if (cb != col) break; wide += 0.005f;
                    }
                if (wide >= ScThinM || wide < 0.002f) continue; thinM += L * 0.5f; At("L", cen.x, cen.y, L * 0.5f);
            }
            if (thinM < 1f) thinM = 0f;
            scTsv.Append(string.Format(inv, "{0}\t{1}\t{2}\t{3:0.0}\t{4:0.0}\t{5:0.0}\t{6}\t{7}\t{8:0.00}\t{9}\t{10}\t{11:0.0}\t{12:0.00}\t{13:0.0}\t{14}\t{15}\t{16}\n", pl.id, pl.kind, pl.node, pl.p.x, pl.p.y, pl.r, pl.arms.Count, holes, holeM2, corners, gaps, gapM, freeM, thinM, loose, close, grown));
        }
        static void ScWrite(string dir, string tagsfx, StringBuilder log)
        {
            if (scPan != null) File.WriteAllText(Path.Combine(dir, "fc_pan_" + tagsfx + ".tsv"), "class\tx\tz\tvalue\n" + scPan);
            if (scTsv == null) return; File.WriteAllText(Path.Combine(dir, "fc_seat_" + tagsfx + ".tsv"), scTsv.ToString()); File.WriteAllText(Path.Combine(dir, "fc_seatat_" + tagsfx + ".tsv"), scAt.ToString()); if (scMend != null) File.WriteAllText(Path.Combine(dir, "fc_mend_" + tagsfx + ".tsv"), scMend.ToString());
            var sb = new StringBuilder("  (seat) steep faces with grass on both sides, by slot:"); foreach (var kv in scSlots) sb.Append(' ').Append(kv.Key).Append(' ').Append(kv.Value); log.AppendLine(sb.ToString());
        }
    }
}
