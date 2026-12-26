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
        static Dictionary<long, List<int>> copnIn;

        static void CurbOpenInstall(CityMap map)
        {
            EnsureLots(map); if (copnIn == apronsByTile) return; copnIn = apronsByTile; CurbOpenings = 0;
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
            CurbOpenings = add.Count; if (add.Count == 0) return;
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
    }
}
