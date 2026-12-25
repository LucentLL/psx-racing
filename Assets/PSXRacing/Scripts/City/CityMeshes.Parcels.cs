using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  THE PARCELS (city-ground round 2, 2026-12-03): the OpenStreetMap
    //  landuse=commercial / retail / industrial outlines
    //  (Resources/charlotte_landuse.bytes, tools/city/landuse_ground.py) that
    //  bound the ground's asphalt YARDS: a yard is paved only inside its
    //  parcel, and (G2YardRule 2) only where the canopy map has no trees -
    //  its edges are the parcel's lines, the kerbs and the canopy's contour.
    // ======================================================================
    public static partial class CityMeshes
    {
        /// <summary>Per parcel kind (1 commercial, 2 retail, 3 industrial): 0 no yard, 1 the parcel,
        /// 2 the parcel where the canopy map has less than <see cref="G2CanopyThr"/>.</summary>
        public static readonly int[] G2YardRule = { 0, 2, 2, 2 };
        /// <summary>A yard only in a parcel a non-house building stands in.</summary>
        public static bool G2YardNeedsBuilding = true;
        /// <summary>The canopy fraction (CityCanopy.Fraction, bilinear) at which the ground stays green.</summary>
        public static float G2CanopyThr = 0.2f;

        sealed class Parcel { public Vector2[] ring; public byte kind; public bool hole; public Vector4 box; public sbyte hasBld; }
        static Parcel[] parcels;
        static Dictionary<long, List<int>> parcelTiles;
        static bool parcelsTried;

        static void EnsureParcels()
        {
            if (parcelsTried) return;
            if (!CharlotteData.Ready) return;
            parcelsTried = true;
            var list = new List<Parcel>();
            parcelTiles = new Dictionary<long, List<int>>();
            var ta = CharlotteData.Load("charlotte_landuse");
            if (ta == null) { Debug.LogWarning("[City] charlotte_landuse.bytes missing - no yards (tools/city/landuse_ground.py)"); parcels = list.ToArray(); return; }
            var bytes = ta.bytes; Resources.UnloadAsset(ta);
            using (var r = new BinaryReader(new MemoryStream(bytes)))
            {
                if (r.ReadUInt32() != 0x444E4C50 || r.ReadInt32() != 1) { Debug.LogError("[City] charlotte_landuse.bytes: bad header"); parcels = list.ToArray(); return; }
                int n = r.ReadInt32();
                for (int i = 0; i < n; i++)
                {
                    byte kind = r.ReadByte(), flags = r.ReadByte(); int m = r.ReadUInt16();
                    float x0 = r.ReadSingle(), z0 = r.ReadSingle();
                    var ring = new Vector2[m];
                    float a = float.MaxValue, b = float.MaxValue, c = float.MinValue, d = float.MinValue;
                    for (int k = 0; k < m; k++)
                    {
                        var p = new Vector2(x0 + r.ReadInt16() * 0.1f, z0 + r.ReadInt16() * 0.1f) * CityMap.LayoutScale;
                        ring[k] = p; a = Mathf.Min(a, p.x); b = Mathf.Min(b, p.y); c = Mathf.Max(c, p.x); d = Mathf.Max(d, p.y);
                    }
                    int idx = list.Count;
                    list.Add(new Parcel { ring = ring, kind = kind, hole = (flags & 1) != 0, box = new Vector4(a, b, c, d), hasBld = -1 });
                    for (int tx = Mathf.FloorToInt(a / TileSize); tx <= Mathf.FloorToInt(c / TileSize); tx++)
                        for (int tz = Mathf.FloorToInt(b / TileSize); tz <= Mathf.FloorToInt(d / TileSize); tz++)
                        {
                            long key = ((long)tx << 32) ^ (uint)tz;
                            if (!parcelTiles.TryGetValue(key, out var l)) parcelTiles[key] = l = new List<int>(4);
                            l.Add(idx);
                        }
                }
            }
            parcels = list.ToArray();
        }

        /// <summary>Does a non-house building's middle stand in parcel <paramref name="pi"/> (cached)?</summary>
        static bool ParcelHasBuilding(CityMap map, int pi)
        {
            var pc = parcels[pi];
            if (pc.hasBld >= 0) return pc.hasBld == 1;
            bool has = false;
            for (int tx = Mathf.FloorToInt(pc.box.x / TileSize); tx <= Mathf.FloorToInt(pc.box.z / TileSize) && !has; tx++)
                for (int tz = Mathf.FloorToInt(pc.box.y / TileSize); tz <= Mathf.FloorToInt(pc.box.w / TileSize) && !has; tz++)
                {
                    var l = map.FootprintsInTile(tx, tz);
                    if (l == null) continue;
                    foreach (int fi in l)
                    {
                        var f = map.footprints[fi];
                        if (f.GroundHouse || f.gable || f.part || f.replaced) continue;
                        var c = f.centre;
                        if (c.x < pc.box.x || c.x > pc.box.z || c.y < pc.box.y || c.y > pc.box.w) continue;
                        if (G2InPoly(pc.ring, c)) { has = true; break; }
                    }
                }
            pc.hasBld = (sbyte)(has ? 1 : 0);
            return has;
        }

        /// <summary>The yard rule at a plan point from the whole parcel set (no tile state): the parcel
        /// kind whose outer ring holds it and whose rule paves it (0 none). The trees ask this.</summary>
        static int ParcelYardKindAt(CityMap map, Vector2 p)
        {
            EnsureParcels();
            if (parcels == null || parcels.Length == 0 || (!Ground3On && SurveyGroundAt(map, p))) return 0;
            long key = ((long)Mathf.FloorToInt(p.x / TileSize) << 32) ^ (uint)Mathf.FloorToInt(p.y / TileSize);
            if (!parcelTiles.TryGetValue(key, out var l)) return 0;
            int kind = 0;
            foreach (int pi in l)
            {
                var pc = parcels[pi];
                if (p.x < pc.box.x || p.x > pc.box.z || p.y < pc.box.y || p.y > pc.box.w || !G2InPoly(pc.ring, p)) continue;
                if (pc.hole) return 0;
                if (G2YardRule[pc.kind] == 0 || (G2YardNeedsBuilding && !ParcelHasBuilding(map, pi))) continue;
                if (Ground3On && !G3YardAt(map, pi, p)) continue;   // (GROUND-1224) the patch it lies in, whole
                kind = pc.kind;
            }
            return kind;
        }

        /// <summary>SMALL BUILDINGS 13: the landuse parcel kind at a point (0 none) and nothing else. Read before the filling stations have taken
        /// their lots (CityMeshes.Feet.cs): asking whether the parcel holds a building there would keep an answer that counts the station's own
        /// outline, and pave yards that are lawn (24 tiles of the city, the first proof of letter f).</summary>
        static int ParcelKindOnly(CityMap map, Vector2 p)
        {
            EnsureParcels();
            if (parcels == null) return 0;
            long key = ((long)Mathf.FloorToInt(p.x / TileSize) << 32) ^ (uint)Mathf.FloorToInt(p.y / TileSize);
            if (!parcelTiles.TryGetValue(key, out var l)) return 0;
            int kind = 0;
            foreach (int pi in l)
            {
                var pc = parcels[pi];
                if (p.x < pc.box.x || p.x > pc.box.z || p.y < pc.box.y || p.y > pc.box.w || !G2InPoly(pc.ring, p)) continue;
                if (pc.hole) return 0;
                kind = pc.kind;
            }
            return kind;
        }

        /// <summary>For the ground audit: the landuse parcel kind at a point (0 none), whatever the rule.</summary>
        public static int ParcelKindForTools(CityMap map, Vector2 p, out bool hasBuilding)
        {
            EnsureParcels(); hasBuilding = false;
            if (parcels == null) return 0;
            long key = ((long)Mathf.FloorToInt(p.x / TileSize) << 32) ^ (uint)Mathf.FloorToInt(p.y / TileSize);
            if (!parcelTiles.TryGetValue(key, out var l)) return 0;
            int kind = 0;
            foreach (int pi in l)
            {
                var pc = parcels[pi];
                if (p.x < pc.box.x || p.x > pc.box.z || p.y < pc.box.y || p.y > pc.box.w || !G2InPoly(pc.ring, p)) continue;
                if (pc.hole) return 0;
                kind = pc.kind; hasBuilding |= ParcelHasBuilding(map, pi);
            }
            return kind;
        }

        // ---- the tile's parcels (PrepareGround2): rings clipped to the window, their edges on the grid
        sealed class TileParcel { public int index; public Vector2[] ring; public byte kind; public bool hole; public bool yard; public Vector4 box; }
        static readonly List<TileParcel> g2Parcels = new List<TileParcel>(16);
        static readonly List<Vector2[]> g2PSegs = new List<Vector2[]>(512);
        static readonly List<int>[] g2PGrid = new List<int>[G2GridN * G2GridN];     // parcel indices per grid cell
        static readonly List<int>[] g2SGrid = new List<int>[G2GridN * G2GridN];     // parcel edge indices per grid cell
        static bool g2AnyYard;

        static void G2PrepareParcels(CityMap map)
        {
            g2Parcels.Clear(); g2PSegs.Clear(); g2AnyYard = false;
            foreach (var l in g2PGrid) l?.Clear();
            foreach (var l in g2SGrid) l?.Clear();
            EnsureParcels();
            if (parcels == null || parcels.Length == 0) return;
            float X0 = g2GridX0, Z0 = g2GridZ0, X1 = X0 + G2GridN * G2GridCell, Z1 = Z0 + G2GridN * G2GridCell;
            var seen = new HashSet<int>();
            for (int tx = Mathf.FloorToInt(X0 / TileSize); tx <= Mathf.FloorToInt((X1 - 0.01f) / TileSize); tx++)
                for (int tz = Mathf.FloorToInt(Z0 / TileSize); tz <= Mathf.FloorToInt((Z1 - 0.01f) / TileSize); tz++)
                {
                    if (!parcelTiles.TryGetValue(((long)tx << 32) ^ (uint)tz, out var l)) continue;
                    foreach (int pi in l)
                    {
                        if (!seen.Add(pi)) continue;
                        var pc = parcels[pi];
                        if (pc.box.z < X0 || pc.box.x > X1 || pc.box.w < Z0 || pc.box.y > Z1) continue;
                        bool yard = !pc.hole && G2YardRule[pc.kind] != 0 && (!G2YardNeedsBuilding || ParcelHasBuilding(map, pi));
                        var ring = G2ClipRing(pc.ring, X0 - 1f, Z0 - 1f, X1 + 1f, Z1 + 1f);
                        if (ring == null) continue;
                        float a = float.MaxValue, b = float.MaxValue, c = float.MinValue, d = float.MinValue;
                        foreach (var q in ring) { a = Mathf.Min(a, q.x); b = Mathf.Min(b, q.y); c = Mathf.Max(c, q.x); d = Mathf.Max(d, q.y); }
                        int k = g2Parcels.Count;
                        g2Parcels.Add(new TileParcel { index = pi, ring = ring, kind = pc.kind, hole = pc.hole, yard = yard, box = new Vector4(a, b, c, d) });
                        g2AnyYard |= yard;
                        G2Register(g2PGrid, k, a, b, c, d);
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

        static void G2Register(List<int>[] grid, int idx, float x0, float z0, float x1, float z1)
        {
            int gx0 = Mathf.Max(0, Mathf.FloorToInt((x0 - g2GridX0) / G2GridCell)), gx1 = Mathf.Min(G2GridN - 1, Mathf.FloorToInt((x1 - g2GridX0) / G2GridCell));
            int gz0 = Mathf.Max(0, Mathf.FloorToInt((z0 - g2GridZ0) / G2GridCell)), gz1 = Mathf.Min(G2GridN - 1, Mathf.FloorToInt((z1 - g2GridZ0) / G2GridCell));
            for (int gz = gz0; gz <= gz1; gz++)
                for (int gx = gx0; gx <= gx1; gx++)
                {
                    ref var l = ref grid[gz * G2GridN + gx];
                    if (l == null) l = new List<int>(4);
                    l.Add(idx);
                }
        }

        /// <summary>Sutherland-Hodgman against a box (an even-odd test inside the box is kept).</summary>
        static Vector2[] G2ClipRing(Vector2[] ring, float x0, float z0, float x1, float z1)
        {
            var cur = new List<Vector2>(ring);
            for (int edge = 0; edge < 4 && cur.Count > 0; edge++)
            {
                var nxt = new List<Vector2>(cur.Count + 4);
                for (int i = 0; i < cur.Count; i++)
                {
                    var a = cur[i]; var b = cur[(i + 1) % cur.Count];
                    bool ia = ClipIn(a, edge, x0, z0, x1, z1), ib = ClipIn(b, edge, x0, z0, x1, z1);
                    if (ia) nxt.Add(a);
                    if (ia != ib) nxt.Add(ClipX(a, b, edge, x0, z0, x1, z1));
                }
                cur = nxt;
            }
            return cur.Count >= 3 ? cur.ToArray() : null;
        }
        static bool ClipIn(Vector2 p, int e, float x0, float z0, float x1, float z1) =>
            e == 0 ? p.x >= x0 : e == 1 ? p.x <= x1 : e == 2 ? p.y >= z0 : p.y <= z1;
        static Vector2 ClipX(Vector2 a, Vector2 b, int e, float x0, float z0, float x1, float z1)
        {
            float t = e == 0 ? (x0 - a.x) / (b.x - a.x) : e == 1 ? (x1 - a.x) / (b.x - a.x) : e == 2 ? (z0 - a.y) / (b.y - a.y) : (z1 - a.y) / (b.y - a.y);
            return a + (b - a) * t;
        }

        /// <summary>Is a plan point in a yard: in a yard parcel of this tile's window (no hole) and, by
        /// the parcel's rule, out of the canopy?</summary>
        static bool G2InYard(Vector2 p)
        {
            if (!g2AnyYard) return false;
            int gx = Mathf.FloorToInt((p.x - g2GridX0) / G2GridCell), gz = Mathf.FloorToInt((p.y - g2GridZ0) / G2GridCell);
            if ((uint)gx >= G2GridN || (uint)gz >= G2GridN) return false;
            var l = g2PGrid[gz * G2GridN + gx];
            if (l == null || l.Count == 0) return false;
            int kind = 0;
            foreach (int k in l)
            {
                var pc = g2Parcels[k];
                if (p.x < pc.box.x || p.x > pc.box.z || p.y < pc.box.y || p.y > pc.box.w || !G2InPoly(pc.ring, p)) continue;
                if (pc.hole) return false;
                if (pc.yard && !(Ground3On && surveyMapFor != null && !G3YardAt(surveyMapFor, pc.index, p))) kind = pc.kind;
            }
            if (kind == 0 || (!Ground3On && SurveyGroundAt(surveyMapFor, p))) return false;
            return G2YardRule[kind] == 1 || CityCanopy.Fraction(p.x, p.y) < G2CanopyThr;
        }

        /// <summary>Does the cell (world box) meet a yard parcel of the window?</summary>
        static bool G2CellNearYard(float cx0, float cz0, float cx1, float cz1)
        {
            if (!g2AnyYard) return false;
            int gx = Mathf.FloorToInt((0.5f * (cx0 + cx1) - g2GridX0) / G2GridCell), gz = Mathf.FloorToInt((0.5f * (cz0 + cz1) - g2GridZ0) / G2GridCell);
            if ((uint)gx >= G2GridN || (uint)gz >= G2GridN) return false;
            var l = g2PGrid[gz * G2GridN + gx];
            if (l == null) return false;
            foreach (int k in l)
            {
                var pc = g2Parcels[k];
                if (pc.yard && pc.box.z >= cx0 && pc.box.x <= cx1 && pc.box.w >= cz0 && pc.box.y <= cz1) return true;
            }
            return false;
        }

        /// <summary>The trees (CityTrees.TryPlant): would the new ground pave a plan point - a yard, an
        /// apron, an Uptown frontage? Needs no tile state (the tile's ground may be another's by then).</summary>
        public static bool G2PavedForTrees(CityMap map, Vector2 p)
        {
            if (!Ground2On) return false;
            // a yard
            int yk = ParcelYardKindAt(map, p);
            if (yk != 0 && (G2YardRule[yk] == 1 || CityCanopy.Fraction(p.x, p.y) < G2CanopyThr)) return true;
            // an apron (to its wall, measured to every edge, the footprint inside too) - 0.5 m generous
            int tx = Mathf.FloorToInt(p.x / TileSize), tz = Mathf.FloorToInt(p.y / TileSize);
            for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    var l = map.FootprintsInTile(tx + dx, tz + dz);
                    if (l == null) continue;
                    foreach (int fi in l)
                    {
                        var f = map.footprints[fi];
                        float w = G2ApronOf(map, fi);
                        if (w <= 0f || f.pts == null || f.pts.Length < 3) continue;
                        float reach = Mathf.Sqrt(f.hu * f.hu + f.hv * f.hv) + w + 1f;
                        float reach2 = reach + (Vector2.Distance(f.centre, map.uptown) < G2UptownCoreM ? G2CoreGapM : 0f);
                        if ((f.centre - p).sqrMagnitude > reach2 * reach2) continue;
                        if (G2InPoly(f.pts, p)) return true;
                        { // the box apron a plain rectangle gets (PrepareGround2), as a superset
                            var q0 = p - f.centre; var vv = new Vector2(-f.u.y, f.u.x);
                            if (Mathf.Abs(Vector2.Dot(q0, f.u)) <= f.hu + w + 0.5f && Mathf.Abs(Vector2.Dot(q0, vv)) <= f.hv + w + 0.5f) return true;
                        }
                        if (G2CoreGapM > 0f && Vector2.Distance(f.centre, map.uptown) < G2UptownCoreM)
                        {
                            if ((f.centre - p).sqrMagnitude <= (reach + G2CoreGapM) * (reach + G2CoreGapM) && G2CoreAprons(map, fi, w, p)) return true;
                            continue;
                        }
                        for (int k = 0; k < f.pts.Length; k++)
                        {
                            // as G2Add's band: along the wall and w past each end, w either side (+0.5 m)
                            Vector2 a = f.pts[k], d = f.pts[(k + 1) % f.pts.Length] - a;
                            float L = d.magnitude; if (L < 0.05f) continue;
                            var uu = d / L; var q = p - a;
                            float s = Vector2.Dot(q, uu), tt = Mathf.Abs(uu.x * q.y - uu.y * q.x);
                            if (s >= -w - 0.5f && s <= L + w + 0.5f && tt <= w + 0.5f) return true;
                        }
                    }
                }
            // the Uptown frontage band
            if (WalksOn && G2FrontageUptownM > 0f && Vector2.Distance(p, map.uptown) < G2UptownM + 50f)
            {
                EnsureWalkCache(map);
                treeSegs.Clear();
                float reach = 30f;
                map.EdgeSegsInRect(p - Vector2.one * reach, p + Vector2.one * reach, treeSegs);
                foreach (int packed in treeSegs)
                {
                    var e = map.edges[packed >> 12]; int si = packed & 0xFFF;
                    if (si + 1 >= e.pts.Length || !WalkEdge(map, e) || Cs3Residential(map, e)) continue;
                    if (Vector2.Distance(0.5f * (e.pts[si] + e.pts[si + 1]), map.uptown) >= G2UptownM) continue;
                    Vector2 a = e.pts[si], d = e.pts[si + 1] - a;
                    float L2 = d.sqrMagnitude, tt = L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, d) / L2) : 0f;
                    float hw = e.PaveHalf + WalkW + G2FrontageUptownM + 0.5f;
                    if ((a + d * tt - p).sqrMagnitude <= hw * hw) return true;
                }
            }
            return false;
        }
        static readonly HashSet<int> treeSegs = new HashSet<int>();
    }
}
