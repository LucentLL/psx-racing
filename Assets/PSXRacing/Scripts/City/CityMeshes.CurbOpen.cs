using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    public static partial class CityMeshes
    {
        // ==================================================================
        //  CURB OPENINGS SEEN IN THE OVERHEAD PHOTOS (2026-12-26)
        //
        //  Where a driveway or a small street that the map lacks meets a road, the curb ran on and grass lay across the way in. The list
        //  Resources/charlotte_curbopen.bytes ("COPN" v1; read off photos, staged like the lane plan) says where the curb is open:
        //  four-cornered patches in map meters, a few meters of curb each, from just inside the curb to the depth of the paving behind it.
        //  Each is an entrance's apron (curb down to the lip, the sidewalk carried across, paving to its depth). No file: nothing changes.
        // ==================================================================
        public static int CurbOpenings;   // patches laid
        static Dictionary<long, List<int>> copnIn; static readonly List<Vector2[]> copnQuads = new List<Vector2[]>();

        static void CurbOpenInstall(CityMap map)
        {
            EnsureLots(map); if (copnIn == apronsByTile) return; copnIn = apronsByTile; CurbOpenings = 0; copnQuads.Clear();
            var ta = Resources.Load<TextAsset>("charlotte_curbopen"); if (ta == null) return;
            var add = new List<Vector2[]>();
            try
            {
                using (var r = new System.IO.BinaryReader(new System.IO.MemoryStream(ta.bytes)))
                {
                    if (r.ReadUInt32() != 0x4E504F43u || r.ReadInt32() != 1) throw new System.Exception("not a COPN v1 file");
                    for (int n = r.ReadInt32(); n > 0; n--)
                    {
                        var Q = new Vector2[4]; for (int k = 0; k < 4; k++) Q[k] = new Vector2(r.ReadSingle(), r.ReadSingle()) * CityMap.LayoutScale;
                        add.Add(Q);
                    }
                }
            }
            catch (System.Exception ex) { Debug.LogWarning("[City] charlotte_curbopen.bytes not used: " + ex.Message); return; }
            CurbOpenings = add.Count; if (add.Count == 0) return; copnQuads.AddRange(add);
            int at = apronQuads.Length; System.Array.Resize(ref apronQuads, at + add.Count);
            for (int i = 0; i < add.Count; i++)
            {
                var Q = apronQuads[at + i] = add[i]; Vector2 lo = Q[0], hi = Q[0]; foreach (var p in Q) { lo = Vector2.Min(lo, p); hi = Vector2.Max(hi, p); }
                for (int tx = Mathf.FloorToInt(lo.x / TileSize); tx <= Mathf.FloorToInt(hi.x / TileSize); tx++)
                    for (int tz = Mathf.FloorToInt(lo.y / TileSize); tz <= Mathf.FloorToInt(hi.y / TileSize); tz++)
                    { long k = LotTileKey(tx, tz); if (!apronsByTile.TryGetValue(k, out var l)) apronsByTile[k] = l = new List<int>(4); l.Add(at + i); }
            }
            Debug.Log($"[City] curb openings from the photos: {CurbOpenings} patches");
        }
        /// <summary>A surveyed car park keeps off a street by its walk and a strip of grass (SurveyRoadStrips). Not in an opening: there it runs up to the walk.
        /// Cut out of each strip: the openings' patches (convex, so what is left is convex pieces).</summary>
        static void CurbOpenStrips()
        {
            if (copnQuads.Count == 0 || tileStrips.Count == 0) return;
            for (int i = tileStrips.Count - 1; i >= 0; i--)
            {
                var bd = tileStrips[i]; List<Vector2[]> left = null;
                foreach (var Q in copnQuads)
                {
                    if (Mathf.Min(Mathf.Min(Q[0].x, Q[1].x), Mathf.Min(Q[2].x, Q[3].x)) > bd.x1 || Mathf.Max(Mathf.Max(Q[0].x, Q[1].x), Mathf.Max(Q[2].x, Q[3].x)) < bd.x0 ||
                        Mathf.Min(Mathf.Min(Q[0].y, Q[1].y), Mathf.Min(Q[2].y, Q[3].y)) > bd.z1 || Mathf.Max(Mathf.Max(Q[0].y, Q[1].y), Mathf.Max(Q[2].y, Q[3].y)) < bd.z0) continue;
                    if (left == null) left = new List<Vector2[]> { bd.poly };
                    var next = new List<Vector2[]>(); float turn = CoArea2(Q) >= 0f ? 1f : -1f;
                    foreach (var p in left)
                    {
                        var rest = p;
                        for (int k = 0; k < 4 && rest != null; k++)
                        {
                            var o = CoHalf(rest, Q[k], Q[(k + 1) & 3], -turn); if (o != null) next.Add(o);
                            rest = CoHalf(rest, Q[k], Q[(k + 1) & 3], turn);
                        }
                    }
                    left = next;
                }
                if (left == null) continue;
                tileStrips.RemoveAt(i);
                foreach (var p in left)
                {
                    var n = new LotBand { poly = p, x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue };
                    foreach (var v in p) { n.x0 = Mathf.Min(n.x0, v.x); n.z0 = Mathf.Min(n.z0, v.y); n.x1 = Mathf.Max(n.x1, v.x); n.z1 = Mathf.Max(n.z1, v.y); }
                    tileStrips.Add(n);
                }
            }
        }
        static float CoArea2(Vector2[] p) { float a = 0f; for (int k = 0; k < p.Length; k++) { var u = p[k]; var w = p[(k + 1) % p.Length]; a += u.x * w.y - w.x * u.y; } return a; }
        /// <summary>The part of a polygon on one side of the line a-b (side +1: left of it); null: nothing worth keeping.</summary>
        static Vector2[] CoHalf(Vector2[] p, Vector2 a, Vector2 b, float side)
        {
            var o = new List<Vector2>(p.Length + 1); var d = b - a; if (d.sqrMagnitude < 1e-8f) return side > 0f ? p : null;
            float S(Vector2 v) => side * (d.x * (v.y - a.y) - d.y * (v.x - a.x));
            for (int k = 0; k < p.Length; k++) { var u = p[k]; var w = p[(k + 1) % p.Length]; float su = S(u), sw = S(w); if (su >= 0f) o.Add(u); if ((su >= 0f) != (sw >= 0f)) o.Add(Vector2.Lerp(u, w, su / (su - sw))); }
            if (o.Count < 3) return null; var r = o.ToArray(); return Mathf.Abs(CoArea2(r)) < 0.01f ? null : r;
        }
    }
}
