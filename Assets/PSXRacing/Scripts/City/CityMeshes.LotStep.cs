using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// (GROUND 12-26, PSX_CITY_LOTSTEP=1; off: nothing) A STEP IN THE ASPHALT OF A DRIVEWAY IS DRIVEN OVER AS A SLOPE. The way in from the street and the lot behind it are laid by
    /// different passes, and where the grade of the one ends beside the other the asphalt stood 3 to 8 in high in the way (a shop's lot on Little Rock Road, South Boulevard north of
    /// Magnolia). Round every mouth of a lot or a driveway the finished asphalt is read on a grid of 0.2 m; where two sheets meet at two heights the lower one gets a slope from the
    /// upper one's edge down, 1 in 12, on top of it. A lawn that lies in a pit behind a walk or beside a lot's asphalt, half a foot and more down, is filled the same way with grass, 1 in 3.
    /// Never filled: a street, a junction, a walk, anything past a curb.
    /// </summary>
    public static partial class CityMeshes
    {
        public static readonly bool LotStepOn = System.Environment.GetEnvironmentVariable("PSX_CITY_LOTSTEP") == "1";
        /// <summary>(GROUND 145, PSX_CITY_LAWNISLE=1, with PSX_CITY_LOTSTEP; off: nothing) a lawn shut in between a walk, curbs and a lot's asphalt lies level from edge to edge, not in a hollow of the
        /// land under it (beside a restaurant's way in on Little Rock Road it lay 14 in under the asphalt and 17 in under the street's curb).</summary>
        public static readonly bool LawnIsleOn = System.Environment.GetEnvironmentVariable("PSX_CITY_LAWNISLE") == "1";
        public static int LawnIsles;
        const float LiLeastM = 0.10f, LiMostM = 1.0f; const int LiMostCells = 5000;
        public static int LotStepCells, LotStepPlaces, LotStepBig; public static float LotStepMostM;
        const float LsCell = 0.2f, LsLeastM = 0.022f, LsMostM = 0.36f, LsSlope = 0.08f, LsUnderM = 0.012f, LsPitM = 0.15f, LsPitMostM = 0.75f, LsBank = 0.33f;

        /// <summary>(GROUND 12-29, with PSX_CITY_OUTLINEPROFILE=1; the lots along Davidson Street) Beside the edge it comes from the slope starts half an inch under the plane of that sheet. It started level with
        /// the sheet's height one square farther in, broke through it here and there, and a straight edge between concrete and asphalt became a saw.</summary>
        static void LsRim(Dictionary<int, (float e, float top)> up, float[] H, float[] Gx, float[] Gz, short[] S, int N, short Grass)
        {
            var low = new List<(int p, float e)>();
            foreach (var kv in up)
            {
                int p = kv.Key, i = p % N, j = p / N; if (S[p] == Grass) continue; float e = kv.Value.e, y = H[p] + e, cap = y;
                for (int dj = -1; dj <= 1; dj++) for (int di = -1; di <= 1; di++)
                    {
                        int a = i + di, b = j + dj; if (di == 0 && dj == 0 || a < 0 || b < 0 || a >= N || b >= N) continue; int q = b * N + a; if (S[q] < 0 || S[q] == Grass || up.ContainsKey(q) || H[q] - H[p] < LsLeastM || Gx[q] * Gx[q] + Gz[q] * Gz[q] > 0.04f) continue;
                        float t = H[q] - (Gx[q] * di + Gz[q] * dj) * LsCell - LsUnderM; if (t > y - 0.05f) cap = Mathf.Min(cap, t);
                    }
                if (cap < y) low.Add((p, Mathf.Max(0.003f, cap - H[p])));
            }
            foreach (var (p, e) in low) up[p] = (e, up[p].top);
        }
        static int LsLawn(short[] s, Dictionary<int, (float e, float top)> d, short g) { int n = 0; foreach (int q in d.Keys) if (s[q] == g) n++; return n; }
        static float MostOf(Dictionary<int, (float e, float top)> d) { float m = 0f; foreach (var v in d.Values) m = Mathf.Max(m, v.e); return m; }

        /// <summary>The lawns shut in on all sides, among the cells read round the ways in: each gets the sheet that spans its edge (the walk, the top of its curbs, the asphalt as it now lies), where it
        /// lies 4 in and more under it. Raised only, never lowered; a yard over 200 m2 or more than 3 ft deep is land, and stays.</summary>
        static void LiFill(Vector2 min, int N, int i0, int i1, int j0, int j1, float[] H, float[] Gx, float[] Gz, short[] S, Dictionary<int, (float e, float top)> up, short Grass, short Walk, short Pad, short Other)
        {
            var seen = new HashSet<int>(); var reg = new List<int>(); var at = new Dictionary<int, int>(); int[] di = { 1, -1, 0, 0 }, dj = { 0, 0, 1, -1 };
            bool Steep(int p) => Gx[p] * Gx[p] + Gz[p] * Gz[p] > 0.0625f; bool Back(int p) => Gx[p] * Gx[p] + Gz[p] * Gz[p] > 0.25f;   // a curb's own face or back, no walk is as steep
            float Crest(int p) { float t = H[p]; int i = p % N, j = p / N; for (int b = Mathf.Max(j0, j - 2); b <= Mathf.Min(j1, j + 2); b++) for (int a = Mathf.Max(i0, i - 2); a <= Mathf.Min(i1, i + 2); a++) { int q = b * N + a; if (S[q] == Walk && H[q] > t && H[q] < H[p] + 0.3f) t = H[q]; } return t; }
            for (int jj = j0; jj <= j1; jj++) for (int ii = i0; ii <= i1; ii++)
                {
                    int q0 = jj * N + ii; if (S[q0] != Grass || !seen.Add(q0)) continue; reg.Clear(); at.Clear(); reg.Add(q0); at[q0] = 0; bool open = false;
                    for (int r = 0; r < reg.Count; r++)
                    {
                        int q = reg[r], a = q % N, b = q / N;
                        for (int k = 0; k < 4; k++) { int c = a + di[k], d = b + dj[k]; if (c < i0 || c > i1 || d < j0 || d > j1) { open = true; continue; } int p = d * N + c; if (S[p] < 0) { open = true; continue; } if (S[p] == Grass && seen.Add(p)) { at[p] = reg.Count; reg.Add(p); } }
                    }
                    if (open || reg.Count < 12 || reg.Count > LiMostCells) continue; int lawn = reg.Count;
                    // the back of a curb, up to its top, is covered by the lawn
                    for (int r = 0, stop = lawn, ring = 0; r < stop; r++, stop = r == stop && ring++ == 0 ? reg.Count : stop)   // (the lawn's own cells, then one more ring)
                    {
                        int q = reg[r], a = q % N, b = q / N;
                        for (int k = 0; k < 4; k++) { int c = a + di[k], d = b + dj[k]; if (c < i0 || c > i1 || d < j0 || d > j1) continue; int p = d * N + c; if (S[p] != Walk || at.ContainsKey(p) || !Back(p) || Gx[p] * di[k] + Gz[p] * dj[k] <= 0f || H[p] > Crest(p) - 0.02f) continue; at[p] = reg.Count; reg.Add(p); }
                    }
                    // the sheet: every cell the mean of its four neighbors, the edge held
                    int n = reg.Count; var T = new float[n]; var nb = new int[n * 4]; var hold = new float[n * 4]; float sum = 0f; int held = 0;
                    for (int r = 0; r < n; r++)
                    {
                        int q = reg[r], a = q % N, b = q / N;
                        for (int k = 0; k < 4; k++)
                        {
                            nb[r * 4 + k] = -2; int c = a + di[k], d = b + dj[k]; if (c < i0 || c > i1 || d < j0 || d > j1) continue; int p = d * N + c; if (at.TryGetValue(p, out int o)) { nb[r * 4 + k] = o; continue; } if (S[p] < 0 || S[p] == Other) continue;
                            float h = S[p] == Walk ? (Steep(p) ? Crest(p) : H[p]) - 0.02f : H[p] + (up.TryGetValue(p, out var u) ? u.e : 0f) - 0.012f; nb[r * 4 + k] = -1; hold[r * 4 + k] = h; sum += h; held++;
                        }
                    }
                    if (held < 8) continue; for (int r = 0; r < n; r++) T[r] = sum / held;
                    for (int turn = 0; turn < 600; turn++)
                    {
                        float most = 0f; for (int r = 0; r < n; r++) { float t = 0f; int c = 0; for (int k = r * 4; k < r * 4 + 4; k++) { if (nb[k] == -2) continue; t += nb[k] < 0 ? hold[k] : T[nb[k]]; c++; } if (c == 0) continue; float dT = 1.7f * (t / c - T[r]); T[r] += dT; most = Mathf.Max(most, Mathf.Abs(dT)); }
                        if (most < 0.0004f) break;
                    }
                    float deep = 0f; for (int r = 0; r < lawn; r++) deep = Mathf.Max(deep, T[r] - H[reg[r]]); if (deep < LiLeastM || deep > LiMostM) continue;
                    for (int r = 0; r < n; r++) { int q = reg[r]; float e = T[r] - H[q]; if (up.TryGetValue(q, out var was)) e = Mathf.Max(e, was.e); if (r >= lawn) { e = Mathf.Min(e, Crest(q) - 0.02f - H[q]); } if (e < 0.003f) continue; S[q] = Grass; up[q] = (e, H[q] + e); }
                    LawnIsles++; var w = min + new Vector2(ii, jj) * LsCell; Debug.Log($"[LawnIsle] ({w.x:0.0},{w.y:0.0}): a lawn of {lawn * LsCell * LsCell / 0.0929f:0} sq ft, up to {deep / 0.0254f:0.0} in under its edges, spans them now");
                }
        }

        static void LotSteps(CityMap map, TileMeshes tm, Vector2 min)
        {
            GatherMouths(map, min); var P = new List<(Vector2 F, Vector2 n, Vector2 t, float w, float far)>(); foreach (var m in mouthRecs) P.Add((m.F - min, m.n, m.t, m.hw + 5f, 22f));
            // the openings in the curb read from the photos
            foreach (var Q in copnQuads)
            {
                Vector2 c = (Q[0] + Q[1] + Q[2] + Q[3]) * 0.25f - min; if (c.x < -25f || c.y < -25f || c.x > TileSize + 25f || c.y > TileSize + 25f) continue; Vector2 d = (Q[2] + Q[3] - Q[0] - Q[1]) * 0.5f, s = (Q[1] + Q[2] - Q[0] - Q[3]) * 0.5f; float l = d.magnitude; if (l < 0.5f) continue; var n = d / l;
                P.Add((c - n * (l * 0.5f + 1.5f), n, new Vector2(-n.y, n.x), s.magnitude * 0.5f + 1.5f, l + 3f));
            }
            // a street that ends in a lot: the ground round its end
            for (int k = 0; k < map.nodes.Length; k++)
            {
                var c = map.nodes[k] - min; if (c.x < -25f || c.y < -25f || c.x > TileSize + 25f || c.y > TileSize + 25f || map.nodeEdges[k].Count != 1) continue; var e = map.edges[map.nodeEdges[k][0]]; if (e.link || e.a == e.b) continue;
                var n = -OutDir(e, k); P.Add((c - n * 3f, n, new Vector2(-n.y, n.x), e.HalfMax + 4f, 13f));
            }
            if (P.Count == 0) return; var o = tm.origin; float ox = o.x - min.x, oz = o.z - min.y; int N = Mathf.RoundToInt(TileSize / LsCell) + 1;
            // where: the way in of every mouth and what lies beside it
            var near = new bool[N * N]; var room = new float[N * N]; int i0 = N, i1 = -1, j0 = N, j1 = -1;
            foreach (var m in P)
            {
                float w = m.w, far = m.far; var F = m.F; float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
                for (int k = 0; k < 4; k++) { var q = F + m.n * (k < 2 ? 0f : far) + m.t * ((k & 1) == 0 ? -w : w); x0 = Mathf.Min(x0, q.x); x1 = Mathf.Max(x1, q.x); z0 = Mathf.Min(z0, q.y); z1 = Mathf.Max(z1, q.y); }
                for (int j = Mathf.Max(0, (int)(z0 / LsCell)); j <= Mathf.Min(N - 1, (int)(z1 / LsCell) + 1); j++) for (int i = Mathf.Max(0, (int)(x0 / LsCell)); i <= Mathf.Min(N - 1, (int)(x1 / LsCell) + 1); i++)
                    {
                        var d = new Vector2(i * LsCell, j * LsCell) - F; float v = Vector2.Dot(d, m.n), a = Vector2.Dot(d, m.t); if (v < 0f || v > far || a < -w || a > w) continue;
                        near[j * N + i] = true; room[j * N + i] = Mathf.Max(room[j * N + i], Mathf.Min(w - Mathf.Abs(a), far - v)); i0 = Mathf.Min(i0, i); i1 = Mathf.Max(i1, i); j0 = Mathf.Min(j0, j); j1 = Mathf.Max(j1, j);
                    }
            }
            if (i1 < 0) return;
            // (a lawn beside a way in reaches past it: read a little further, room 0, so that no step is looked for there)
            if (LawnIsleOn) foreach (var m in P)
                {
                    float w = m.w + 9f, far = m.far + 6f; float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
                    for (int k = 0; k < 4; k++) { var q = m.F + m.n * (k < 2 ? -4f : far) + m.t * ((k & 1) == 0 ? -w : w); x0 = Mathf.Min(x0, q.x); x1 = Mathf.Max(x1, q.x); z0 = Mathf.Min(z0, q.y); z1 = Mathf.Max(z1, q.y); }
                    for (int j = Mathf.Max(0, (int)(z0 / LsCell)); j <= Mathf.Min(N - 1, (int)(z1 / LsCell) + 1); j++) for (int i = Mathf.Max(0, (int)(x0 / LsCell)); i <= Mathf.Min(N - 1, (int)(x1 / LsCell) + 1); i++)
                        {
                            var d = new Vector2(i * LsCell, j * LsCell) - m.F; float v = Vector2.Dot(d, m.n), a = Vector2.Dot(d, m.t); if (v < -4f || v > far || a < -w || a > w) continue;
                            near[j * N + i] = true; i0 = Mathf.Min(i0, i); i1 = Mathf.Max(i1, i); j0 = Mathf.Min(j0, j); j1 = Mathf.Max(j1, j);
                        }
                }
            // what lies on top there: height, the face's own slope, the slot; a lot's asphalt, other pavement, anything else
            var H = new float[N * N]; var Gx = new float[N * N]; var Gz = new float[N * N]; var S = new short[N * N]; for (int k = 0; k < H.Length; k++) { H[k] = float.NaN; S[k] = -1; }
            void Raster(Bucket bk, short slot)
            {
                if (bk == null) return; var t = bk.t; var V = bk.v;
                for (int k = 0; k + 2 < t.Count; k += 3)
                {
                    Vector3 a = V[t[k]], b = V[t[k + 1]], c = V[t[k + 2]]; float d = (b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x); if (Mathf.Abs(d) < 1e-6f) continue;
                    int a0 = Mathf.Max(i0, Mathf.CeilToInt((Mathf.Min(a.x, Mathf.Min(b.x, c.x)) + ox) / LsCell - 1e-3f)), a1 = Mathf.Min(i1, Mathf.FloorToInt((Mathf.Max(a.x, Mathf.Max(b.x, c.x)) + ox) / LsCell + 1e-3f)); if (a0 > a1) continue;
                    int b0 = Mathf.Max(j0, Mathf.CeilToInt((Mathf.Min(a.z, Mathf.Min(b.z, c.z)) + oz) / LsCell - 1e-3f)), b1 = Mathf.Min(j1, Mathf.FloorToInt((Mathf.Max(a.z, Mathf.Max(b.z, c.z)) + oz) / LsCell + 1e-3f)); if (b0 > b1) continue;
                    float gx = ((b.y - a.y) * (c.z - a.z) - (c.y - a.y) * (b.z - a.z)) / d, gz = ((b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y)) / d;
                    for (int j = b0; j <= b1; j++) for (int i = a0; i <= a1; i++)
                        {
                            int q = j * N + i; if (!near[q]) continue; float x = i * LsCell - ox - a.x, z = j * LsCell - oz - a.z, w1 = (x * (c.z - a.z) - z * (c.x - a.x)) / d, w2 = ((b.x - a.x) * z - (b.z - a.z) * x) / d; if (w1 < -1e-4f || w2 < -1e-4f || w1 + w2 > 1.0002f) continue;
                            float h = a.y + gx * x + gz * z; if (!float.IsNaN(H[q]) && h <= H[q]) continue; H[q] = h; Gx[q] = gx; Gz[q] = gz; S[q] = slot;
                        }
                }
            }
            const short Other = 10000, Grass = 10001, Walk = 10002, Pad = 10003;   // (the last two: a lawn, which may be filled up; a walk or a curb, which it is filled up to)
            for (int s = 0; s < buckets.Length; s++) { if (RoadSlot(s, out int pf, out _)) Raster(buckets[s], pf == JunctionProfile ? (short)s : (short)(s + 2000)); else if (MouthGroundSlot(s)) Raster(buckets[s], s == (int)Slot.Ground ? Grass : s == (int)Slot.Sidewalk || s == (int)Slot.WalkPaver ? Walk : s == (int)Slot.Pavement ? Pad : Other); }
            Raster(structBucket, Other); Raster(kerbBucket, Walk);
            // what may be filled up: a lot's asphalt, and the concrete pad of a way in (from its own kind or from asphalt: a floor slab beside it stays a slab)
            bool Low(int p, int q) => S[p] == Pad ? S[q] == Pad || S[q] < Other : S[p] >= 0 && S[p] < Other && S[q] != Pad && Lot(p);
            var own = new Dictionary<int, bool>();
            bool Lot(int q)   // asphalt of a lot or a driveway, no junction's
            {
                if (S[q] < 0 || S[q] >= 2000) return false; if (own.TryGetValue(q, out bool y)) return y; var w = min + new Vector2(q % N, q / N) * LsCell; y = true;
                foreach (var f in fanFloors) if (f.ring != null && w.x >= f.x0 && w.x <= f.x1 && w.y >= f.z0 && w.y <= f.z1 && InRing(f.ring, w)) { y = false; break; }
                return own[q] = y;
            }
            // the steps: the lower side's fill, and the height it comes from
            var up = new Dictionary<int, (float e, float top)>(); var todo = new SortedSet<(float e, int q)>(); int[] di = { 1, -1, 0, 0, 1, 1, -1, -1 }, dj = { 0, 0, 1, -1, 1, -1, 1, -1 };
            void Put(int q, float e, float top) { e = Mathf.Min(Mathf.Min(e, top - H[q]), LsBank * room[q]); if (e < 0.003f || up.TryGetValue(q, out var was) && was.e >= e - 1e-4f) return; if (up.ContainsKey(q)) todo.Remove((-was.e, q)); up[q] = (e, top); todo.Add((-e, q)); }
            for (int j = j0; j <= j1; j++) for (int i = i0; i <= i1; i++)
                {
                    int q = j * N + i; if (S[q] < 0 || S[q] == Other || S[q] == Grass) continue;
                    for (int k = 0; k < 4; k++)
                    {
                        int a = i + di[k], b = j + dj[k]; if (a < i0 || a > i1 || b < j0 || b > j1) continue; int p = b * N + a; bool lawn = S[p] == Grass; if (!lawn && (S[q] == Walk || !Low(p, q))) continue; float d = H[q] - H[p], least = lawn ? LsPitM : LsLeastM; if (d < least || d > (lawn ? LsPitMostM : LsMostM)) continue;
                        float s1 = d + (Gx[q] * di[k] + Gz[q] * dj[k]) * LsCell, s2 = d + (Gx[p] * di[k] + Gz[p] * dj[k]) * LsCell;   // what is left of the difference when either face goes on as it lies
                        if (Mathf.Min(Mathf.Abs(s1), Mathf.Abs(s2)) < least) continue; Put(p, lawn ? d - 0.02f : d, H[q]); LotStepPlaces++;
                    }
                }
            if (up.Count == 0 && !LawnIsleOn) return;
            void Run() { while (todo.Count > 0)
            {
                var f = todo.Min; todo.Remove(f); int q = f.q, i = q % N, j = q / N; var (e, top) = up[q];
                for (int k = 0; k < 8; k++) { int a = i + di[k], b = j + dj[k]; if (a < i0 || a > i1 || b < j0 || b > j1) continue; int p = b * N + a; bool lawn = S[q] == Grass; if (lawn ? S[p] != Grass : S[p] == Pad ? S[q] != Pad && !Lot(q) : S[p] < 0 || S[p] >= Other || !Lot(p)) continue; Put(p, e - (lawn ? LsBank : LsSlope) * LsCell * (k < 4 ? 1f : 1.4142f), top); }
            } }
            Run();
            // ...and a lawn beside asphalt that was raised comes up to it
            foreach (int q in new List<int>(up.Keys))
            {
                if (S[q] == Grass) continue; float h = H[q] + up[q].e; int i = q % N, j = q / N;
                for (int k = 0; k < 4; k++) { int a = i + di[k], b = j + dj[k]; if (a < i0 || a > i1 || b < j0 || b > j1) continue; int p = b * N + a; float d = h - H[p]; if (S[p] == Grass && d > 0.05f && d < LsPitMostM) Put(p, d - 0.02f, h); }
            }
            Run();
            if (LawnIsleOn) LiFill(min, N, i0, i1, j0, j1, H, Gx, Gz, S, up, Grass, Walk, Pad, Other);
            // (GROUND 12-30, PSX_CITY_WALKBANK=1) no lawn is raised where the street's sidewalk lies: near a tile's border that walk belongs to the next tile, this one saw a pit there and laid grass over it
            if (WalkBankOn && WalkStripOn) foreach (int q in new List<int>(up.Keys)) if (S[q] == Grass && WsOnWalk(map, min + new Vector2(q % N, q / N) * LsCell, 0.1f, true)) up.Remove(q);
            if (LawnIsleOn) foreach (var kv in up) if (S[kv.Key] == Grass) LawnTopPut(min.x + kv.Key % N * LsCell, min.y + kv.Key / N * LsCell, kv.Value.top + o.y);
            if (up.Count == 0) return;
            Debug.Log($"[LotStep] tile {Mathf.RoundToInt(min.x / TileSize)}_{Mathf.RoundToInt(min.y / TileSize)}: {up.Count} cells filled at the steps, {LsLawn(S, up, Grass)} of them lawn, up to {MostOf(up) / 0.0254f:0.0} in");
            if (LotStepThinOn) LtSmooth(up, H, S, N, Grass);
            if (OutlineProfileOn) LsRim(up, H, Gx, Gz, S, N, Grass); var thin = new Dictionary<int, LtSheet>(); var stay = new HashSet<int>(); void Stay(int m) { stay.Add(m); stay.Add(m + 1); stay.Add(m + N); stay.Add(m + N + 1); } int thin0 = LotThinFrom, thin1 = LotThinTo;
            // the slope: its rim under the asphalt that stays, under a curb or a walk that stands higher
            var at = new Dictionary<int, int>(); var done = new HashSet<int>();
            // where asphalt meets lawn the slope ends on the line on which they met before, not in steps of the grid: that line is read from the faces in those cells
            var mix = new Dictionary<int, List<(Vector3 a, Vector3 b, Vector3 c, bool grass)>>(); bool G(int q) => S[q] == Grass;
            foreach (int q in up.Keys) for (int c = 0; c < 4; c++) { int m = q - (c & 1) - (c >> 1) * N; if (m >= 0 && m + N + 1 < S.Length && (G(m) || G(m + 1) || G(m + N) || G(m + N + 1)) && !(G(m) && G(m + 1) && G(m + N) && G(m + N + 1)) && !mix.ContainsKey(m)) mix[m] = new List<(Vector3, Vector3, Vector3, bool)>(); }
            void Gather(Bucket bk, bool grass)
            {
                if (bk == null) return; var V = bk.v; var T = bk.t;
                for (int k = 0; k + 2 < T.Count; k += 3)
                {
                    Vector3 a = V[T[k]], b = V[T[k + 1]], c = V[T[k + 2]]; int a0 = Mathf.FloorToInt((Mathf.Min(a.x, Mathf.Min(b.x, c.x)) + ox) / LsCell), a1 = Mathf.FloorToInt((Mathf.Max(a.x, Mathf.Max(b.x, c.x)) + ox) / LsCell), b0 = Mathf.FloorToInt((Mathf.Min(a.z, Mathf.Min(b.z, c.z)) + oz) / LsCell), b1 = Mathf.FloorToInt((Mathf.Max(a.z, Mathf.Max(b.z, c.z)) + oz) / LsCell);
                    if (a1 < i0 || a0 > i1 || b1 < j0 || b0 > j1) continue;
                    if ((long)(a1 - a0 + 1) * (b1 - b0 + 1) > mix.Count) { foreach (var kv in mix) { int i = kv.Key % N, j = kv.Key / N; if (i >= a0 && i <= a1 && j >= b0 && j <= b1) kv.Value.Add((a, b, c, grass)); } continue; }
                    for (int j = Mathf.Max(b0, 0); j <= Mathf.Min(b1, N - 1); j++) for (int i = Mathf.Max(a0, 0); i <= Mathf.Min(a1, N - 1); i++) if (mix.TryGetValue(j * N + i, out var l)) l.Add((a, b, c, grass));
                }
            }
            if (mix.Count > 0) { for (int s = 0; s < buckets.Length; s++) if (RoadSlot(s, out _, out _) || MouthGroundSlot(s)) Gather(buckets[s], s == (int)Slot.Ground); Gather(structBucket, false); Gather(kerbBucket, false); }
            bool LawnAt(int m, float x, float z)
            {
                float top = float.MinValue; bool g = true;
                foreach (var f in mix[m])
                {
                    float d = (f.b.x - f.a.x) * (f.c.z - f.a.z) - (f.b.z - f.a.z) * (f.c.x - f.a.x); if (Mathf.Abs(d) < 1e-7f) continue; float w1 = ((x - f.a.x) * (f.c.z - f.a.z) - (z - f.a.z) * (f.c.x - f.a.x)) / d, w2 = ((f.b.x - f.a.x) * (z - f.a.z) - (f.b.z - f.a.z) * (x - f.a.x)) / d;
                    if (w1 < -1e-4f || w2 < -1e-4f || w1 + w2 > 1.0002f) continue; float h = f.a.y + w1 * (f.b.y - f.a.y) + w2 * (f.c.y - f.a.y); if (h > top) { top = h; g = f.grass; }
                }
                return g;
            }
            var ring = new List<Vector3>(8); var cut = new List<bool>(8);
            bool Paved(int q) => S[q] >= 0 && S[q] < Other || S[q] == Pad; bool Meets(int m) => (G(m) || Paved(m)) && (G(m + 1) || Paved(m + 1)) && (G(m + N) || Paved(m + N)) && (G(m + N + 1) || Paved(m + N + 1));   // lawn and asphalt alone, no curb between
            float Y(int q, float level, bool lawn = false)
            {
                if (up.TryGetValue(q, out var u)) return H[q] + u.e - (lawn && S[q] != Grass ? 2f * LsUnderM : 0f); if (S[q] < 0) return float.NaN; if (S[q] < Other || S[q] == Grass || S[q] == Pad) return H[q] - LsUnderM; return H[q] > level - 0.25f ? Mathf.Min(level, H[q] - LsUnderM) : float.NaN;
            }
            // where the slope is flat enough (1/6 in, a lawn 3/4 in) a square of up to 1.6 m takes two triangles, not two for every 0.2 m: the cars' collision runs on these faces too
            if (!LotStepThinOn) foreach (int size in new[] { 8, 4, 2 }) foreach (int q in new List<int>(up.Keys))
                {
                    int a = q % N, b = q / N; if (a % size != 0 || b % size != 0 || a + size > i1 || b + size > j1) continue; short kind = S[q]; bool lawn = kind == Grass, pad = kind == Pad, ok = true; if (kind == Other || kind == Walk) continue;
                    float At(int u, int v) { int p = (b + v) * N + a + u; return H[p] + up[p].e; }
                    for (int v = 0; v <= size && ok; v++) for (int u = 0; u <= size && ok; u++) { int p = (b + v) * N + a + u; if (S[p] != kind || !up.ContainsKey(p) || u < size && v < size && done.Contains(lawn ? -1 - p : p)) ok = false; }
                    if (!ok) continue; float y00 = At(0, 0), y10 = At(size, 0), y01 = At(0, size), y11 = At(size, size);
                    for (int v = 0; v <= size && ok; v++) for (int u = 0; u <= size && ok; u++) { float x = (float)u / size, z = (float)v / size, y = z >= x ? y00 + (y01 - y00) * z + (y11 - y01) * x : y00 + (y10 - y00) * x + (y11 - y10) * z; if (Mathf.Abs(At(u, v) - y) > (lawn ? 0.02f : 0.004f)) ok = false; }
                    if (!ok) continue; for (int v = 0; v < size; v++) for (int u = 0; u < size; u++) { int p = (b + v) * N + a + u; done.Add(lawn ? -1 - p : p); }
                    var bk = lawn || pad ? GroundBucket(pad) : buckets[kind]; int sl = lawn ? 99 : pad ? 98 : kind; LotStepBig++;
                    int C(int u, int v)
                    {
                        int p = (b + v) * N + a + u, key = p * 100 + sl; if (at.TryGetValue(key, out int w)) return w; var P0 = new Vector3((p % N) * LsCell - ox, At(u, v), (p / N) * LsCell - oz); w = bk.v.Count; bk.v.Add(P0); bk.uv.Add(lawn || pad ? GroundUV(pad, P0.x + o.x, P0.z + o.z) : new Vector2((P0.x + o.x) / 12f, (P0.z + o.z) / 12f));
                        if (bk.col != null) bk.col.Add(Bucket.Tint); if (bk.fac != null) bk.fac.Add(Vector4.zero); at[key] = w; return w;
                    }
                    int v00 = C(0, 0), v10 = C(size, 0), v01 = C(0, size), v11 = C(size, size); bk.t.Add(v00); bk.t.Add(v01); bk.t.Add(v11); bk.t.Add(v00); bk.t.Add(v11); bk.t.Add(v10);
                }
            foreach (var kv in up)
            {
                LotStepCells++; LotStepMostM = Mathf.Max(LotStepMostM, kv.Value.e); int i = kv.Key % N, j = kv.Key / N; bool lawn = S[kv.Key] == Grass, pad = S[kv.Key] == Pad; var bk = lawn || pad ? GroundBucket(pad) : buckets[S[kv.Key]]; int sl = lawn ? 99 : pad ? 98 : S[kv.Key];
                for (int c = 0; c < 4; c++)
                {
                    int a = i - (c & 1), b = j - (c >> 1); if (a < i0 || b < j0 || a + 1 > i1 || b + 1 > j1 || !done.Add(lawn ? -1 - (b * N + a) : b * N + a)) continue; int q00 = b * N + a, q10 = q00 + 1, q01 = q00 + N, q11 = q01 + 1; float lv = H[kv.Key] + kv.Value.e;
                    float y00 = Y(q00, lv, lawn), y10 = Y(q10, lv, lawn), y01 = Y(q01, lv, lawn), y11 = Y(q11, lv, lawn); if (float.IsNaN(y00) || float.IsNaN(y10) || float.IsNaN(y01) || float.IsNaN(y11)) { Stay(q00); continue; }
                    if (Mathf.Max(Mathf.Max(y00, y10), Mathf.Max(y01, y11)) - Mathf.Min(Mathf.Min(y00, y10), Mathf.Min(y01, y11)) > 0.5f) { Stay(q00); continue; }
                    if (mix.ContainsKey(q00) && (!lawn || Meets(q00)))
                    {
                        // the part of the cell that was asphalt, up to the line where the lawn begins, and an edge down there; or the lawn's part, up to the same line
                        ring.Clear(); cut.Clear(); int[] cq = { q00, q10, q11, q01 }; float[] cy = { y00, y10, y11, y01 }; Vector3 Pt(int k) => new Vector3((cq[k] % N) * LsCell - ox, cy[k], (cq[k] / N) * LsCell - oz);
                        for (int k = 0; k < 4; k++)
                        {
                            int l = (k + 1) & 3; bool gk = G(cq[k]), gl = G(cq[l]); if (gk == lawn) { ring.Add(Pt(k)); cut.Add(false); } if (gk == gl) continue; Vector3 I = Pt(gk ? l : k), O = Pt(gk ? k : l); int qi = cq[gk ? l : k]; float lo = 0f, hi = 1f;
                            for (int w = 0; w < 7; w++) { float m = 0.5f * (lo + hi); var x = Vector3.Lerp(I, O, m); if (LawnAt(q00, x.x, x.z)) hi = m; else lo = m; }
                            var X = Vector3.Lerp(I, O, 0.5f * (lo + hi)); X.y = (lawn ? H[qi] + (up.TryGetValue(qi, out var ui) ? ui.e : 0f) - 0.008f : I.y) + (S[qi] < Other || S[qi] == Pad ? Mathf.Clamp(Gx[qi] * (X.x - I.x) + Gz[qi] * (X.z - I.z), -0.03f, 0.03f) : 0f); ring.Add(X); cut.Add(!lawn && gl && !gk);
                        }
                        if (ring.Count < 3) continue; int r0 = bk.v.Count;
                        void Vr(Vector3 v, float dn) { bk.v.Add(v + Vector3.down * dn); bk.uv.Add(pad || lawn ? GroundUV(pad, v.x + o.x, v.z + o.z + dn) : new Vector2((v.x + o.x) / 12f, (v.z + o.z + dn) / 12f)); if (bk.col != null) bk.col.Add(Bucket.Tint); if (bk.fac != null) bk.fac.Add(Vector4.zero); }
                        foreach (var v in ring) Vr(v, 0f); for (int k = 1; k + 1 < ring.Count; k++) { bk.t.Add(r0); bk.t.Add(r0 + k + 1); bk.t.Add(r0 + k); }
                        for (int k = 0; k < ring.Count; k++) if (cut[k]) { var P0 = ring[k]; var Q0 = ring[(k + 1) % ring.Count]; if ((P0 - Q0).sqrMagnitude < 1e-6f) continue; int s0 = bk.v.Count; Vr(P0, 0f); Vr(Q0, 0f); Vr(Q0, 0.25f); Vr(P0, 0.25f); bk.t.Add(s0); bk.t.Add(s0 + 1); bk.t.Add(s0 + 2); bk.t.Add(s0); bk.t.Add(s0 + 2); bk.t.Add(s0 + 3); }
                        continue;
                    }
                    if (LotStepThinOn)
                    {
                        if (!thin.TryGetValue(sl, out var sh)) thin[sl] = sh = new LtSheet();
                        bool Mix(int m) => mix.ContainsKey(m) && (!lawn || Meets(m));   // (a square cut along a lawn's edge has its own corners: those of this one beside it stay)
                        bool Foot(int q) { if (S[q] != S[kv.Key] || up.ContainsKey(q)) return false; for (int v = -1; v <= 1; v++) for (int u = -1; u <= 1; u++) { int p = q + v * N + u; if (p >= 0 && p < S.Length && up.TryGetValue(p, out var x) && x.e > 0.045f) return false; } return true; }
                        int Cn(int q, float y) { int a0 = q % N, b0 = q / N; return sh.Corner(q, new Vector3(a0 * LsCell - ox, y, b0 * LsCell - oz), a0 == 0 || b0 == 0 || a0 == N - 1 || b0 == N - 1 || Mix(q) || a0 > 0 && Mix(q - 1) || b0 > 0 && Mix(q - N) || a0 > 0 && b0 > 0 && Mix(q - N - 1), Foot(q)); }
                        int c00 = Cn(q00, y00), c10 = Cn(q10, y10), c01 = Cn(q01, y01), c11 = Cn(q11, y11); sh.Tri(c00, c01, c11); sh.Tri(c00, c11, c10); continue;
                    }
                    int Vx(int q, float y)
                    {
                        int key = q * 100 + sl; bool share = S[q] != Other && S[q] != Walk; if (share && at.TryGetValue(key, out int v)) return v; var p = new Vector3((q % N) * LsCell - ox, y, (q / N) * LsCell - oz); v = bk.v.Count; bk.v.Add(p); bk.uv.Add(lawn || pad ? GroundUV(pad, p.x + o.x, p.z + o.z) : new Vector2((p.x + o.x) / 12f, (p.z + o.z) / 12f));
                        if (bk.col != null) bk.col.Add(Bucket.Tint); if (bk.fac != null) bk.fac.Add(Vector4.zero); if (share) at[key] = v; return v;
                    }
                    int v00 = Vx(q00, y00), v10 = Vx(q10, y10), v01 = Vx(q01, y01), v11 = Vx(q11, y11);
                    bk.t.Add(v00); bk.t.Add(v01); bk.t.Add(v11); bk.t.Add(v00); bk.t.Add(v11); bk.t.Add(v10);
                }
            }
            if (thin.Count == 0) return; var clock = System.Diagnostics.Stopwatch.StartNew();
            foreach (var kv in thin)
            {
                int sl = kv.Key; bool lawn = sl == 99, pad = sl == 98; var sh = kv.Value; foreach (var c in sh.at) if (stay.Contains(c.Key)) sh.hold[c.Value] = true; LtThin(sh, lawn ? LtLawnTolM : LtTolM); var bk = lawn || pad ? GroundBucket(pad) : buckets[sl]; var id = new Dictionary<int, int>();
                foreach (int k in sh.t)
                {
                    if (!id.TryGetValue(k, out int w)) { var p = sh.v[k]; id[k] = w = bk.v.Count; bk.v.Add(p); bk.uv.Add(lawn || pad ? GroundUV(pad, p.x + o.x, p.z + o.z) : new Vector2((p.x + o.x) / 12f, (p.z + o.z) / 12f)); if (bk.col != null) bk.col.Add(Bucket.Tint); if (bk.fac != null) bk.fac.Add(Vector4.zero); }
                    bk.t.Add(w);
                }
            }
            Debug.Log($"[LotStep] {LotThinFrom - thin0} triangles thinned to {LotThinTo - thin1}, {clock.Elapsed.TotalMilliseconds:0} ms");
        }
    }
}
