using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// (GROUND 12-26, ON for the road build; PSX_CITY_LOTSTEP=0: nothing) A STEP IN THE ASPHALT OF A DRIVEWAY IS DRIVEN OVER AS A SLOPE. The way in from the street and the lot behind it are laid by
    /// different passes, and where the grade of the one ends beside the other the asphalt stood 3 to 8 in high in the way (a shop's lot on Little Rock Road, South Boulevard north of
    /// Magnolia). Round every mouth of a lot or a driveway the finished asphalt is read on a grid of 0.2 m; where two sheets meet at two heights the lower one gets a slope from the
    /// upper one's edge down, 1 in 12, on top of it. A lawn that lies in a pit behind a walk or beside a lot's asphalt, half a foot and more down, is filled the same way with grass, 1 in 3.
    /// Never filled: a street, a junction, a walk, anything past a curb.
    /// </summary>
    public static partial class CityMeshes
    {
        public static readonly bool LotStepOn = System.Environment.GetEnvironmentVariable("PSX_CITY_LOTSTEP") != "0";
        public static int LotStepCells, LotStepPlaces; public static float LotStepMostM;
        const float LsCell = 0.2f, LsLeastM = 0.022f, LsMostM = 0.36f, LsSlope = 0.08f, LsUnderM = 0.012f, LsPitM = 0.15f, LsPitMostM = 0.75f, LsBank = 0.33f;

        static int LsLawn(short[] s, Dictionary<int, (float e, float top)> d, short g) { int n = 0; foreach (int q in d.Keys) if (s[q] == g) n++; return n; }
        static float MostOf(Dictionary<int, (float e, float top)> d) { float m = 0f; foreach (var v in d.Values) m = Mathf.Max(m, v.e); return m; }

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
            if (up.Count == 0) return;
            while (todo.Count > 0)
            {
                var f = todo.Min; todo.Remove(f); int q = f.q, i = q % N, j = q / N; var (e, top) = up[q];
                for (int k = 0; k < 8; k++) { int a = i + di[k], b = j + dj[k]; if (a < i0 || a > i1 || b < j0 || b > j1) continue; int p = b * N + a; bool lawn = S[q] == Grass; if (lawn ? S[p] != Grass : S[p] == Pad ? S[q] != Pad && !Lot(q) : S[p] < 0 || S[p] >= Other || !Lot(p)) continue; Put(p, e - (lawn ? LsBank : LsSlope) * LsCell * (k < 4 ? 1f : 1.4142f), top); }
            }
            Debug.Log($"[LotStep] tile {Mathf.RoundToInt(min.x / TileSize)}_{Mathf.RoundToInt(min.y / TileSize)}: {up.Count} cells filled at the steps, {LsLawn(S, up, Grass)} of them lawn, up to {MostOf(up) / 0.0254f:0.0} in");
            // the slope: its rim under the asphalt that stays, under a curb or a walk that stands higher
            var at = new Dictionary<int, int>(); var done = new HashSet<int>();
            float Y(int q, float level)
            {
                if (up.TryGetValue(q, out var u)) return H[q] + u.e; if (S[q] < 0) return float.NaN; if (S[q] < Other || S[q] == Grass || S[q] == Pad) return H[q] - LsUnderM; return H[q] > level - 0.25f ? Mathf.Min(level, H[q] - LsUnderM) : float.NaN;
            }
            foreach (var kv in up)
            {
                LotStepCells++; LotStepMostM = Mathf.Max(LotStepMostM, kv.Value.e); int i = kv.Key % N, j = kv.Key / N; bool lawn = S[kv.Key] == Grass, pad = S[kv.Key] == Pad; var bk = lawn || pad ? GroundBucket(pad) : buckets[S[kv.Key]]; int sl = lawn ? 99 : pad ? 98 : S[kv.Key];
                for (int c = 0; c < 4; c++)
                {
                    int a = i - (c & 1), b = j - (c >> 1); if (a < i0 || b < j0 || a + 1 > i1 || b + 1 > j1 || !done.Add(b * N + a)) continue; int q00 = b * N + a, q10 = q00 + 1, q01 = q00 + N, q11 = q01 + 1; float lv = H[kv.Key] + kv.Value.e;
                    float y00 = Y(q00, lv), y10 = Y(q10, lv), y01 = Y(q01, lv), y11 = Y(q11, lv); if (float.IsNaN(y00) || float.IsNaN(y10) || float.IsNaN(y01) || float.IsNaN(y11)) continue;
                    if (Mathf.Max(Mathf.Max(y00, y10), Mathf.Max(y01, y11)) - Mathf.Min(Mathf.Min(y00, y10), Mathf.Min(y01, y11)) > 0.5f) continue;
                    int Vx(int q, float y)
                    {
                        int key = q * 100 + sl; bool share = S[q] != Other && S[q] != Walk; if (share && at.TryGetValue(key, out int v)) return v; var p = new Vector3((q % N) * LsCell - ox, y, (q / N) * LsCell - oz); v = bk.v.Count; bk.v.Add(p); bk.uv.Add(lawn || pad ? GroundUV(pad, p.x + o.x, p.z + o.z) : new Vector2((p.x + o.x) / 12f, (p.z + o.z) / 12f));
                        if (bk.col != null) bk.col.Add(Bucket.Tint); if (bk.fac != null) bk.fac.Add(Vector4.zero); if (share) at[key] = v; return v;
                    }
                    int v00 = Vx(q00, y00), v10 = Vx(q10, y10), v01 = Vx(q01, y01), v11 = Vx(q11, y11);
                    bk.t.Add(v00); bk.t.Add(v01); bk.t.Add(v11); bk.t.Add(v00); bk.t.Add(v11); bk.t.Add(v10);
                }
            }
        }
    }
}
