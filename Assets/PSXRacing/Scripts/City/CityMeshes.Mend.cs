using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// (ROADSALL, 12-23) THE MENDING PLAN: what the seat census (Editor/CityRefSpots.SeatCensus.cs) still finds open in the
    /// finished city is closed at the bake, piece by piece: a hole in the pavement gets a piece of the asphalt round it, a
    /// hand's breadth under its rim all round and 1 cm lower; a step standing free in the grass gets a slope of grass on its
    /// low side. <project>/CityPlan/charlotte_mend.bytes ("MEND" v1, bake only), written by tools/city/mend_plan.py from the census's own finds; it holds
    /// only what the generator itself drew, no county geometry. PSX_CITY_MEND=0: off; without the plan nothing happens.
    /// </summary>
    public static partial class CityMeshes
    {
        public static readonly bool MendOn = System.Environment.GetEnvironmentVariable("PSX_CITY_MEND") != "0";
        public static int MendPlugs, MendSlopes, MendDropped;
        sealed class MendItem { public byte kind, surf; public Vector3[] p; }
        static Dictionary<long, List<MendItem>> mendAt; static bool mendTried;
        static bool MendLoaded()
        {
            if (mendTried) return mendAt != null; mendTried = true; if (!MendOn) return false;
            if (CityPlayerView) return false; var by = CityPlanBytes("charlotte_mend.bytes"); if (by == null) { Debug.LogWarning("[Mend] CityPlan/charlotte_mend.bytes missing: nothing mended"); return false; }
            var d = new Dictionary<long, List<MendItem>>(); int n = 0;
            using (var r = new System.IO.BinaryReader(new System.IO.MemoryStream(by)))
            {
                if (new string(r.ReadChars(4)) != "MEND" || r.ReadInt32() != 1) { Debug.LogWarning("[Mend] charlotte_mend.bytes is not MEND v1"); return false; }
                n = r.ReadInt32();
                for (int i = 0; i < n; i++)
                {
                    var it = new MendItem { kind = r.ReadByte(), surf = r.ReadByte() }; int x = r.ReadInt32(), y = r.ReadInt32(), z = r.ReadInt32(), m = r.ReadUInt16(); it.p = new Vector3[m]; int tx = Mathf.FloorToInt(x * 0.001f / TileSize), tz = Mathf.FloorToInt(z * 0.001f / TileSize);
                    for (int k = 0; k < m; k++) { int dx = r.ReadInt16(), dy = r.ReadInt16(), dz = r.ReadInt16(); it.p[k] = new Vector3((float)((x + dx) * 0.001 - tx * (double)TileSize), (y + dy) * 0.001f, (float)((z + dz) * 0.001 - tz * (double)TileSize)); }
                    long key = ((long)tx << 32) ^ (uint)tz; if (!d.TryGetValue(key, out var l)) d[key] = l = new List<MendItem>(); l.Add(it);
                }
            }
            mendAt = d; Debug.Log($"[Mend] mending plan loaded: {n} pieces in {d.Count} tiles"); return true;
        }
        /// <summary>(ROADSALL-68) Kind 2: a loose piece of kerb or sidewalk is taken away, by hand and by place: every sidewalk and kerb triangle whose middle lies in the item's own triangles (plan view), within 0.6 m of its height.
        /// First of its kind: a scrap of 4.6 m on the asphalt at Shopping Center Drive / North Tryon (n2266).</summary>
        static void MendDrop(MendItem it, float ox, float oz)
        {
            MendDropIn(it, ox, oz, WalkBucket); MendDropIn(it, ox, oz, structBucket);   // (the kerb's drawn face stands in the structure mesh: Cs2RenderFace)
        }

        static void MendDropIn(MendItem it, float ox, float oz, Bucket bk)
        {
            int w = 0; float oy = tileOrigin.y;
            for (int k = 0; k + 2 < bk.t.Count; k += 3)
            {
                var c = (bk.v[bk.t[k]] + bk.v[bk.t[k + 1]] + bk.v[bk.t[k + 2]]) / 3f; bool inside = false;
                for (int q = 0; q + 2 < it.p.Length && !inside; q += 3)
                {
                    float S(Vector3 a, Vector3 b) => (b.x - a.x) * (c.z - a.z - oz) - (b.z - a.z) * (c.x - a.x - ox); float s0 = S(it.p[q], it.p[q + 1]), s1 = S(it.p[q + 1], it.p[q + 2]), s2 = S(it.p[q + 2], it.p[q]);
                    inside = (s0 >= 0f && s1 >= 0f && s2 >= 0f || s0 <= 0f && s1 <= 0f && s2 <= 0f) && Mathf.Abs(c.y + oy - it.p[q].y) < 0.6f;
                }
                if (inside) { MendDropped++; continue; }
                if (w != k) { bk.t[w] = bk.t[k]; bk.t[w + 1] = bk.t[k + 1]; bk.t[w + 2] = bk.t[k + 2]; } w += 3;
            }
            if (w < bk.t.Count) bk.t.RemoveRange(w, bk.t.Count - w);
        }
        /// <summary>(CROSSING 144; PSX_CITY_MENDSEAT=0: as before) The plan keeps the heights of the city it was measured on. Where the road has moved since, a piece stood up to 16 cm over the asphalt it mends (a
        /// square of 1.3 m on South Kings Drive at -1661,2291; University City Boulevard at 6084,12010): its corners follow the drawn asphalt under its rim, 1 cm down, the corners inside the hole the nearest of
        /// those; and a piece whose hole is no longer there is not laid. Pieces that still fit are laid as written.</summary>
        public static readonly bool MendSeatOn = System.Environment.GetEnvironmentVariable("PSX_CITY_MENDSEAT") == "1";   // (off, 12-25 21:15: with PC143's plan and with one counted on the same roads no tile differs; it is for a plan older than the roads)
        public static int MendSeated, MendGone; const float MendReachY = 0.5f, MendFitM = 0.015f;
        static bool MendSeat(MendItem it, float ox, float oz, float oy, out float[] seat)
        {
            seat = null; float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue; var P = it.p;
            foreach (var q in P) { x0 = Mathf.Min(x0, q.x + ox); x1 = Mathf.Max(x1, q.x + ox); z0 = Mathf.Min(z0, q.z + oz); z1 = Mathf.Max(z1, q.z + oz); }
            var T = new List<Vector3>();
            for (int s = 0; s < buckets.Length; s++)
            {
                var bk = buckets[s]; if (bk == null || bk.t.Count == 0 || !RoadSlot(s, out _, out _)) continue;
                for (int k = 0; k + 2 < bk.t.Count; k += 3)
                {
                    Vector3 a = bk.v[bk.t[k]], b = bk.v[bk.t[k + 1]], c = bk.v[bk.t[k + 2]];
                    if (Mathf.Max(a.x, Mathf.Max(b.x, c.x)) < x0 || Mathf.Min(a.x, Mathf.Min(b.x, c.x)) > x1 || Mathf.Max(a.z, Mathf.Max(b.z, c.z)) < z0 || Mathf.Min(a.z, Mathf.Min(b.z, c.z)) > z1) continue; T.Add(a); T.Add(b); T.Add(c);
                }
            }
            // how far the nearest drawn asphalt over or under a point lies off y; NaN: none within reach
            float Off(float x, float z, float y)
            {
                float best = float.NaN;
                for (int k = 0; k < T.Count; k += 3)
                {
                    Vector3 a = T[k], b = T[k + 1], c = T[k + 2]; float d = (b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x); if (Mathf.Abs(d) < 1e-7f) continue;
                    float w1 = ((x - a.x) * (c.z - a.z) - (z - a.z) * (c.x - a.x)) / d, w2 = ((b.x - a.x) * (z - a.z) - (b.z - a.z) * (x - a.x)) / d; if (w1 < -1e-4f || w2 < -1e-4f || w1 + w2 > 1.0001f) continue;
                    float h = a.y + (b.y - a.y) * w1 + (c.y - a.y) * w2 - y; if (Mathf.Abs(h) <= MendReachY && (float.IsNaN(best) || Mathf.Abs(h) < Mathf.Abs(best))) best = h;
                }
                return best;
            }
            int n = P.Length; var dy = new float[n]; var at = new Dictionary<Vector3, float>(); var rim = new List<(float x, float z, float dy)>(); float worst = 0f;
            for (int i = 0; i < n; i++)
            {
                if (at.TryGetValue(P[i], out float was)) { dy[i] = was; continue; }
                float h = Off(P[i].x + ox, P[i].z + oz, P[i].y - oy); if (!float.IsNaN(h)) { h -= 0.01f; rim.Add((P[i].x, P[i].z, h)); worst = Mathf.Max(worst, Mathf.Abs(h)); } at[P[i]] = dy[i] = h;
            }
            if (worst <= MendFitM || rim.Count == 0) return true;   // (it fits, or nothing here says otherwise)
            float all = 0f, shut = 0f;
            for (int k = 0; k + 2 < n; k += 3)
            {
                Vector3 a = P[k], b = P[k + 1], c = P[k + 2]; float ar = Mathf.Abs((b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x)); all += ar; var m = (a + b + c) / 3f; if (!float.IsNaN(Off(m.x + ox, m.z + oz, m.y - oy))) shut += ar;
            }
            if (shut >= 0.97f * all) return false;   // (asphalt all over it: the hole is gone)
            seat = dy; MendSeated++;
            for (int i = 0; i < n; i++)
            {
                if (!float.IsNaN(seat[i])) continue; float ws = 0f, hs = 0f; foreach (var (x, z, h) in rim) { float dx = x - P[i].x, dz = z - P[i].z, w = 1f / (dx * dx + dz * dz + 1e-3f); w *= w; ws += w; hs += w * h; } seat[i] = hs / ws;
            }
            // the grass under a piece: it lay under it before, and must again (the lawn's corner at South Kings Drive, -1648,2286, came up through its own patch)
            var G = new List<Vector3>();
            for (int s = 0; s < buckets.Length; s++)
            {
                var bk = buckets[s]; if (bk == null || bk.t.Count == 0 || RoadSlot(s, out _, out _)) continue;
                for (int k = 0; k + 2 < bk.t.Count; k += 3)
                {
                    Vector3 a = bk.v[bk.t[k]], b = bk.v[bk.t[k + 1]], c = bk.v[bk.t[k + 2]];
                    if (Mathf.Max(a.x, Mathf.Max(b.x, c.x)) < x0 || Mathf.Min(a.x, Mathf.Min(b.x, c.x)) > x1 || Mathf.Max(a.z, Mathf.Max(b.z, c.z)) < z0 || Mathf.Min(a.z, Mathf.Min(b.z, c.z)) > z1) continue; G.Add(a); G.Add(b); G.Add(c);
                }
            }
            float Over(float x, float z, float y)
            {
                float most = 0f;
                for (int k = 0; k < G.Count; k += 3)
                {
                    Vector3 a = G[k], b = G[k + 1], c = G[k + 2]; float d = (b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x); if (Mathf.Abs(d) < 1e-7f) continue;
                    float w1 = ((x - a.x) * (c.z - a.z) - (z - a.z) * (c.x - a.x)) / d, w2 = ((b.x - a.x) * (z - a.z) - (b.z - a.z) * (x - a.x)) / d; if (w1 < -1e-4f || w2 < -1e-4f || w1 + w2 > 1.0001f) continue;
                    float h = a.y + (b.y - a.y) * w1 + (c.y - a.y) * w2 + 0.015f - y; if (h > most && h < 0.3f) most = h;
                }
                return most;
            }
            for (int pass = 0; pass < 3 && G.Count > 0; pass++)
            {
                var up = new Dictionary<Vector3, float>();
                for (int k = 0; k + 2 < n; k += 3)
                {
                    float need = 0f; for (int i = 0; i <= 4; i++) for (int j = 0; i + j <= 4; j++) { float u = i / 4f, w = j / 4f, t = 1f - u - w; need = Mathf.Max(need, Over(P[k].x * t + P[k + 1].x * u + P[k + 2].x * w + ox, P[k].z * t + P[k + 1].z * u + P[k + 2].z * w + oz, (P[k].y + seat[k]) * t + (P[k + 1].y + seat[k + 1]) * u + (P[k + 2].y + seat[k + 2]) * w - oy)); }
                    if (need > 0f) for (int i = 0; i < 3; i++) up[P[k + i]] = Mathf.Max(up.TryGetValue(P[k + i], out float was) ? was : 0f, need);
                }
                if (up.Count == 0) break; for (int i = 0; i < n; i++) if (up.TryGetValue(P[i], out float r)) seat[i] = Mathf.Min(seat[i] + r, Mathf.Max(seat[i], 0f));   // (never higher than it was)
            }
            return true;
        }

        /// <summary>The tile's own pieces, after every pass that cuts or joins its sheets.</summary>
        static void MendTile(TileMeshes tm, int tx, int tz)
        {
            if (!MendOn || !MendLoaded() || !mendAt.TryGetValue(((long)tx << 32) ^ (uint)tz, out var l)) return; var o = tm.origin; float ox = (float)(tx * (double)TileSize - o.x), oz = (float)(tz * (double)TileSize - o.z);
            foreach (var it in l)
            {
                if (Outline145On && OlStale(it, tx, tz)) { OlMendsLeft++; continue; }
                if (it.kind == 2) { MendDrop(it, ox, oz); continue; }
                bool road = it.kind == 0; float[] seat = null; if (road && (MendSeatOn || MtMendNear(it, tx, tz)) && !MendSeat(it, ox, oz, o.y, out seat)) { MendGone++; continue; }
                var bk = road ? buckets[(int)SlotOf(JunctionProfile, (Surface)it.surf)] : GroundBucket(false); int v0 = bk.v.Count, vi = 0;
                foreach (var q in it.p)
                {
                    var p = new Vector3(q.x + ox, q.y - o.y, q.z + oz); if (seat != null) p.y += seat[vi]; vi++; float wx = p.x + o.x, wz = p.z + o.z; bk.v.Add(p); bk.uv.Add(road ? new Vector2(wx / 12f, wz / 12f) : GroundUV(false, wx, wz));
                    if (bk.col != null) bk.col.Add(Bucket.Tint); if (bk.fac != null) bk.fac.Add(Vector4.zero);
                }
                for (int k = 0; k + 2 < it.p.Length; k += 3)
                {
                    int a = v0 + k, b = a + 1, c = a + 2; var n = Vector3.Cross(bk.v[b] - bk.v[a], bk.v[c] - bk.v[a]); bk.t.Add(a); if (n.y >= 0f) { bk.t.Add(b); bk.t.Add(c); } else { bk.t.Add(c); bk.t.Add(b); }
                }
                if (road) MendPlugs++; else MendSlopes++;
            }
        }
    }
}
