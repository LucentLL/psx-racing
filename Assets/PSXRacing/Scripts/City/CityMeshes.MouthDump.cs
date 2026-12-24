#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  DRIVES-1221 (tools, editor only): every driveway and lot-entrance mouth
    //  of the tile being built, with the triangles round it exactly as the
    //  passes before the mouth grade left them, written to a file - so the
    //  grade (CityMeshes.MouthGrade.cs) is worked on and tested outside Unity
    //  (scratch drives\harness). Nothing in the game calls it.
    // ======================================================================
    public static partial class CityMeshes
    {
        public static BinaryWriter MouthDumpTo;
        public static int MouthDumpN, MouthDumpMax = 600;

        static void MouthDumpTile(CityMap map, TileMeshes tm, Vector2 min)
        {
            if (MouthDumpTo == null) return;
            foreach (var d in tileDrives)
            {
                if (d.toLot) continue;
                float hw = 0.5f * (d.quad[1] - d.quad[0]).magnitude;
                MouthDumpOne(map, tm, min, d.owner < 0 ? 1 : 0, d.edge, d.s, d.foot, d.nrm, d.along, hw, d.len);
            }
            if (map.lotEntrances != null)
                foreach (var en in map.lotEntrances)
                {
                    var e = map.edges[en.edge]; float s = Mathf.Clamp(en.s, 0f, e.length);
                    var p = e.PointAt(s); if (p.x < min.x - 40f || p.x > min.x + TileSize + 40f || p.y < min.y - 40f || p.y > min.y + TileSize + 40f) continue;
                    var left = LineModel.SectionLeft(e, s); LineModel.Extents(e, s, out float eM, out float eP);
                    var nrm = left * en.side;
                    MouthDumpOne(map, tm, min, 2, en.edge, s, p + nrm * (en.side > 0 ? eP : eM), nrm, e.TangentAt(s), en.half, 6f);
                }
        }

        static void MouthDumpOne(CityMap map, TileMeshes tm, Vector2 min, int kind, int edge, float s, Vector2 F, Vector2 nrm, Vector2 tan, float hw, float len)
        {
            if (MouthDumpN >= MouthDumpMax) return;
            if (F.x < min.x || F.x >= min.x + TileSize || F.y < min.y || F.y >= min.y + TileSize) return;
            var w = MouthDumpTo; var e = map.edges[edge]; var o = tm.origin;
            w.Write(0x4D4F5554); w.Write(kind); w.Write(edge); w.Write(s); w.Write(e.cls); w.Write(e.name ?? "");
            foreach (var v in new[] { F, nrm, tan, min }) { w.Write(v.x); w.Write(v.y); }
            w.Write(hw); w.Write(len); w.Write(Cs3WalkW(map, e)); w.Write(Cs3NoCut(map, e));
            // the road's edge by the line model, every 0.25 m along
            float side = Vector2.Dot(nrm, LineModel.SectionLeft(e, s)) > 0f ? 1f : -1f; int na = Mathf.CeilToInt((hw + 4f) / 0.25f);
            w.Write(na);
            for (int i = -na; i <= na; i++)
            {
                float sa = Mathf.Clamp(s + i * 0.25f, 0f, e.length); LineModel.Extents(e, sa, out float eM, out float eP);
                var q = e.PointAt(sa) + LineModel.SectionLeft(e, sa) * (side > 0f ? eP : -eM);
                w.Write(q.x); w.Write(e.YAt(sa)); w.Write(q.y);
            }
            // the lattice's corners round it
            int ix0 = Mathf.FloorToInt(F.x / LatticeCell) - 3, iz0 = Mathf.FloorToInt(F.y / LatticeCell) - 3; const int LN = 8;
            w.Write(LatticeCell); w.Write(ix0); w.Write(iz0); w.Write(LN);
            for (int z = 0; z < LN; z++) for (int x = 0; x < LN; x++) w.Write(LatticeVertex(map, ix0 + x, iz0 + z));
            // the triangles
            float vMax = 20f, aMax = hw + 4f;
            var keep = new List<(int slot, bool baseT, Bucket bk, int i0, int i1, int i2)>();
            void Gather(int slot, Bucket bk)
            {
                if (bk == null) return;
                for (int k = 0; k + 2 < bk.t.Count; k += 3)
                {
                    float v0 = float.MaxValue, v1 = float.MinValue, a0 = float.MaxValue, a1 = float.MinValue;
                    for (int j = 0; j < 3; j++)
                    {
                        var p = bk.v[bk.t[k + j]]; var q = new Vector2(p.x + o.x, p.z + o.z) - F;
                        float vv = Vector2.Dot(q, nrm), aa = Vector2.Dot(q, tan);
                        v0 = Mathf.Min(v0, vv); v1 = Mathf.Max(v1, vv); a0 = Mathf.Min(a0, aa); a1 = Mathf.Max(a1, aa);
                    }
                    if (v1 < -4f || v0 > vMax || a1 < -aMax || a0 > aMax) continue;
                    keep.Add((slot, false, bk, bk.t[k], bk.t[k + 1], bk.t[k + 2]));
                }
            }
            for (int bi = 0; bi < buckets.Length; bi++)
            {
                if (bi == (int)Slot.Water || (bi >= (int)Slot.FacadeTower && bi <= (int)Slot.RoofFlat) || bi == (int)Slot.Crown || bi == (int)Slot.HousePaint || bi == (int)Slot.DeckRoom || bi == (int)Slot.DeckFloor || bi >= (int)Slot.HouseDetail) continue;
                Gather(bi, buckets[bi]);
            }
            Gather(100001, structBucket); Gather(100002, kerbBucket); Gather(100003, bankBucket); Gather(100004, barrierBucket); Gather(100005, guardBucket); Gather(100006, lampBucket);
            w.Write(keep.Count);
            foreach (var t in keep)
            {
                w.Write(t.slot);
                foreach (int i in new[] { t.i0, t.i1, t.i2 }) { var p = t.bk.v[i]; var u = i < t.bk.uv.Count ? t.bk.uv[i] : Vector2.zero; w.Write(p.x + o.x); w.Write(p.y + o.y); w.Write(p.z + o.z); w.Write(u.x); w.Write(u.y); }
            }
            MouthDumpN++;
        }
    }
}
#endif
