using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  THE GREEN OUTLINES (city-ground round 3, item 5, 2026-12-04, with the
    //  owner's yes: "do not make them too accurate out of respect for the
    //  cemeteries and to avoid issues with schools"). OpenStreetMap parks,
    //  mapped grass, gardens, recreation grounds, cemeteries and school
    //  grounds, as ONE class of coarse outlines with no name or tag
    //  (Resources/charlotte_green.bytes, tools/city/green_ground.py). Inside
    //  one the ground is green: no asphalt yard, no yard rows or islands, no
    //  Uptown plaza reaching across; a building there keeps only its narrow
    //  apron, and trees stand as the canopy map asks. Nothing else is drawn
    //  from them: no layout, no sign, no name.
    //  PSX_CITY_GREEN=0: without them (the ground as the parcels alone make it).
    // ======================================================================
    public static partial class CityMeshes
    {
        public static bool GreenOn = System.Environment.GetEnvironmentVariable("PSX_CITY_GREEN") != "0";

        sealed class GreenRing { public Vector2[] ring; public bool hole; public Vector4 box; }
        static GreenRing[] greens;
        static Dictionary<long, List<int>> greenTiles;
        static bool greensTried;
        public static int GreenRingCount => greens != null ? greens.Length : 0;

        static void EnsureGreens()
        {
            if (greensTried || !CharlotteData.Ready) return;
            greensTried = true;
            var list = new List<GreenRing>();
            greenTiles = new Dictionary<long, List<int>>();
            var ta = CharlotteData.Load("charlotte_green");
            if (ta == null) { Debug.LogWarning("[City] charlotte_green.bytes missing - no green outlines (tools/city/green_ground.py)"); greens = list.ToArray(); return; }
            var bytes = ta.bytes; Resources.UnloadAsset(ta);
            using (var r = new BinaryReader(new MemoryStream(bytes)))
            {
                if (r.ReadUInt32() != 0x4E524750 || r.ReadInt32() != 1) { Debug.LogError("[City] charlotte_green.bytes: bad header"); greens = list.ToArray(); return; }
                int n = r.ReadInt32();
                for (int i = 0; i < n; i++)
                {
                    r.ReadByte(); byte flags = r.ReadByte(); int m = r.ReadUInt16();
                    float x0 = r.ReadSingle(), z0 = r.ReadSingle();
                    var ring = new Vector2[m];
                    float a = float.MaxValue, b = float.MaxValue, c = float.MinValue, d = float.MinValue;
                    for (int k = 0; k < m; k++)
                    {
                        var p = new Vector2(x0 + r.ReadInt16() * 0.5f, z0 + r.ReadInt16() * 0.5f) * CityMap.LayoutScale;
                        ring[k] = p; a = Mathf.Min(a, p.x); b = Mathf.Min(b, p.y); c = Mathf.Max(c, p.x); d = Mathf.Max(d, p.y);
                    }
                    int idx = list.Count;
                    list.Add(new GreenRing { ring = ring, hole = (flags & 1) != 0, box = new Vector4(a, b, c, d) });
                    for (int tx = Mathf.FloorToInt(a / TileSize); tx <= Mathf.FloorToInt(c / TileSize); tx++)
                        for (int tz = Mathf.FloorToInt(b / TileSize); tz <= Mathf.FloorToInt(d / TileSize); tz++)
                        {
                            long key = ((long)tx << 32) ^ (uint)tz;
                            if (!greenTiles.TryGetValue(key, out var l)) greenTiles[key] = l = new List<int>(4);
                            l.Add(idx);
                        }
                }
            }
            greens = list.ToArray();
        }

        /// <summary>Is a plan point green by the outlines (in an outer ring, in no hole)?</summary>
        public static bool GreenAt(Vector2 p)
        {
            if (!GreenOn) return false;
            EnsureGreens();
            if (greens == null || greens.Length == 0) return false;
            if (!greenTiles.TryGetValue(((long)Mathf.FloorToInt(p.x / TileSize) << 32) ^ (uint)Mathf.FloorToInt(p.y / TileSize), out var l)) return false;
            bool inOuter = false;
            foreach (int i in l)
            {
                var g = greens[i];
                if (p.x < g.box.x || p.x > g.box.z || p.y < g.box.y || p.y > g.box.w || !G2InPoly(g.ring, p)) continue;
                if (g.hole) return false;
                inOuter = true;
            }
            return inOuter;
        }

        /// <summary>(G2PrepareParcels) the green rings' edges in the window among the lines a cell is cut along,
        /// where a yard or Uptown's core could pave next to them.</summary>
        static void G2PrepareGreen(CityMap map)
        {
            if (!GreenOn) return;
            float X0 = g2GridX0, Z0 = g2GridZ0, X1 = X0 + G2GridN * G2GridCell, Z1 = Z0 + G2GridN * G2GridCell;
            var mid = new Vector2(0.5f * (X0 + X1), 0.5f * (Z0 + Z1));
            if (!g2AnyYard && Vector2.Distance(mid, map.uptown) > G2UptownCoreM + 400f) return;
            EnsureGreens();
            if (greens == null || greens.Length == 0) return;
            var seen = new HashSet<int>();
            for (int tx = Mathf.FloorToInt(X0 / TileSize); tx <= Mathf.FloorToInt((X1 - 0.01f) / TileSize); tx++)
                for (int tz = Mathf.FloorToInt(Z0 / TileSize); tz <= Mathf.FloorToInt((Z1 - 0.01f) / TileSize); tz++)
                {
                    if (!greenTiles.TryGetValue(((long)tx << 32) ^ (uint)tz, out var l)) continue;
                    foreach (int gi in l)
                    {
                        if (!seen.Add(gi)) continue;
                        var g = greens[gi];
                        if (g.box.z < X0 || g.box.x > X1 || g.box.w < Z0 || g.box.y > Z1) continue;
                        var ring = G2ClipRing(g.ring, X0 - 1f, Z0 - 1f, X1 + 1f, Z1 + 1f);
                        if (ring == null) continue;
                        for (int e = 0; e < ring.Length; e++)
                        {
                            var s0 = ring[e]; var s1 = ring[(e + 1) % ring.Length];
                            if ((s1 - s0).sqrMagnitude < 1e-6f) continue;
                            int si = g2PSegs.Count;
                            g2PSegs.Add(new[] { s0, s1 });
                            G2Register(g2SGrid, si, Mathf.Min(s0.x, s1.x), Mathf.Min(s0.y, s1.y), Mathf.Max(s0.x, s1.x), Mathf.Max(s0.y, s1.y));
                        }
                    }
                }
        }

        /// <summary>(the yards' layout) clear the raster's cells inside a green outline near the parcel.</summary>
        static void YardClearGreen(Vector4 box)
        {
            if (!GreenOn) return;
            EnsureGreens();
            if (greens == null || greens.Length == 0) return;
            var seen = new HashSet<int>();
            for (int tx = Mathf.FloorToInt(box.x / TileSize); tx <= Mathf.FloorToInt(box.z / TileSize); tx++)
                for (int tz = Mathf.FloorToInt(box.y / TileSize); tz <= Mathf.FloorToInt(box.w / TileSize); tz++)
                {
                    if (!greenTiles.TryGetValue(((long)tx << 32) ^ (uint)tz, out var l)) continue;
                    foreach (int gi in l)
                    {
                        var g = greens[gi];
                        if (g.hole || !seen.Add(gi) || g.box.z < box.x || g.box.x > box.z || g.box.w < box.y || g.box.y > box.w) continue;
                        YardScan(g.ring, false);
                    }
                }
        }
    }
}
