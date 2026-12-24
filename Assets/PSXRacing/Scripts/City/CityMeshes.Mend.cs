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
        /// <summary>The tile's own pieces, after every pass that cuts or joins its sheets.</summary>
        static void MendTile(TileMeshes tm, int tx, int tz)
        {
            if (!MendOn || !MendLoaded() || !mendAt.TryGetValue(((long)tx << 32) ^ (uint)tz, out var l)) return; var o = tm.origin; float ox = (float)(tx * (double)TileSize - o.x), oz = (float)(tz * (double)TileSize - o.z);
            foreach (var it in l)
            {
                if (it.kind == 2) { MendDrop(it, ox, oz); continue; }
                bool road = it.kind == 0; var bk = road ? buckets[(int)SlotOf(JunctionProfile, (Surface)it.surf)] : GroundBucket(false); int v0 = bk.v.Count;
                foreach (var q in it.p)
                {
                    var p = new Vector3(q.x + ox, q.y - o.y, q.z + oz); float wx = p.x + o.x, wz = p.z + o.z; bk.v.Add(p); bk.uv.Add(road ? new Vector2(wx / 12f, wz / 12f) : GroundUV(false, wx, wz));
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
