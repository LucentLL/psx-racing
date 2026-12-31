using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  TREES WHERE THE PHOTO HAS THEM (GROUND 12-31). The game plants its city by canopy density: no tree of it comes nearer to a lane than its
    //  low leaves allow, so the rows in the grass strips and in the planted medians of the big roads are missing, and these are the trees a
    //  driver sees first. Here they come from a list of points read off the photo.
    //  THE LIST   <project>/CityPlan/charlotte_treepoints.bytes ("TPNT" v1: count, then per tree x, z in city meters and the crown's width in
    //             decimeters, one byte, and 1 for an evergreen, one byte). Baking only, never committed, never in a player.
    //  HOW        each point becomes a street tree on the finished ground of its tile: a clear stem of 14 ft with the crown above it, solid as any
    //             city trunk a car can reach. One that would stand on asphalt is left out and named in the log.
    //  PSX_CITY_TREEPOINTS=1: on. Anything else: off, the tiles as before.
    // ======================================================================
    public static partial class CityMeshes
    {
        public static readonly bool TreePointsOn = System.Environment.GetEnvironmentVariable("PSX_CITY_TREEPOINTS") == "1";
        /// <summary>A tree of the list (StreetTree.dress); its station is the crown's width in decimeters, its side 1, or 2 for an evergreen.</summary>
        public const int DressPoint = 4;
        static List<(Vector2 p, short w, sbyte kind)> tpAll;

        static void TreePoints(CityMap map, TileMeshes tm, Vector2 min, Vector2 max)
        {
            if (tpAll == null)
            {
                tpAll = new List<(Vector2, short, sbyte)>(); var by = CityPlanBytes("charlotte_treepoints.bytes"); if (by == null) { Debug.LogWarning("[TreePoints] CityPlan/charlotte_treepoints.bytes missing"); return; }
                using (var r = new System.IO.BinaryReader(new System.IO.MemoryStream(by)))
                {
                    if (new string(r.ReadChars(4)) != "TPNT" || r.ReadInt32() != 1) { Debug.LogWarning("[TreePoints] charlotte_treepoints.bytes is not TPNT v1"); return; }
                    for (int n = r.ReadInt32(); n > 0; n--) tpAll.Add((new Vector2(r.ReadSingle(), r.ReadSingle()), r.ReadByte(), (sbyte)r.ReadByte()));
                }
            }
            var o = tm.origin; ffTri.Clear(); ffSlot.Clear(); ffAt.Clear(); var mine = new List<int>();
            for (int i = 0; i < tpAll.Count; i++) { var p = tpAll[i].p; if (p.x < min.x || p.x >= max.x || p.y < min.y || p.y >= max.y) continue; mine.Add(i); FfWant(p.x - o.x, p.y - o.z, 0f); }
            if (mine.Count == 0) return; FfGather(); var segs = new HashSet<int>(); int stood = 0;
            foreach (int i in mine)
            {
                var p = tpAll[i].p; float x = p.x - o.x, z = p.y - o.z, top = float.NaN; Vector3 g = default;
                if (ffAt.TryGetValue(FfKey(x, z), out var l)) foreach (int f in l)
                {
                    Vector3 a = ffTri[3 * f], b = ffTri[3 * f + 1], c = ffTri[3 * f + 2]; float d = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z); if (Mathf.Abs(d) < 1e-7f) continue;
                    float u = ((x - a.x) * (c.z - a.z) - (c.x - a.x) * (z - a.z)) / d, w = ((b.x - a.x) * (z - a.z) - (x - a.x) * (b.z - a.z)) / d; if (u < -1e-4f || w < -1e-4f || u + w > 1.0001f) continue;
                    float h = a.y + u * (b.y - a.y) + w * (c.y - a.y); if (float.IsNaN(top) || h > top) { top = h; g = new Vector3(x, h, z); }
                }
                bool road = false; for (int s = 0; s < buckets.Length && !road && !float.IsNaN(top); s++) if (RoadSlot(s, out _, out _)) road = TpOver(buckets[s], g);
                if (float.IsNaN(top) || road) { Debug.LogWarning(System.FormattableString.Invariant($"[TreePoints] tree at ({p.x:0.0}, {p.y:0.0}): {(road ? "asphalt" : "no ground")} there, left out")); continue; }
                int edge = -1; float best = 60f * 60f; segs.Clear(); map.EdgeSegsInRect(p - Vector2.one * 60f, p + Vector2.one * 60f, segs);
                foreach (int k in segs) { var e = map.edges[k >> 12]; int j = k & 0xFFF; if (j + 1 >= e.pts.Length) continue; Vector2 a = e.pts[j], ab = e.pts[j + 1] - a; float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude)), q = (a + ab * t - p).sqrMagnitude; if (q < best || q == best && e.index < edge) { best = q; edge = e.index; } }
                if (edge < 0) continue; tm.streetTrees.Add(new StreetTree { foot = g, edge = edge, side = (sbyte)(1 + tpAll[i].kind), dress = (byte)DressPoint, station = tpAll[i].w }); stood++;
            }
            // (GROUND 12-31) the game's own street tree within 15 ft of one read off the photo is that same tree, a little beside it: it goes
            int own = tm.streetTrees.RemoveAll(q => { if (q.dress == DressPoint) return false; foreach (int i in mine) { var p = tpAll[i].p; float dx = p.x - o.x - q.foot.x, dz = p.y - o.z - q.foot.z; if (dx * dx + dz * dz < 4.5f * 4.5f) return true; } return false; });
            Debug.Log($"[TreePoints] {stood} of {mine.Count} trees of the list stand in this tile, {own} of the game's own beside them left out");
        }
        static bool TpOver(Bucket b, Vector3 g)
        {
            for (int i = 0; i + 2 < b.t.Count; i += 3)
            {
                Vector3 p = b.v[b.t[i]], q = b.v[b.t[i + 1]], r = b.v[b.t[i + 2]]; float d = (q.x - p.x) * (r.z - p.z) - (r.x - p.x) * (q.z - p.z); if (Mathf.Abs(d) < 1e-6f) continue;
                float u = ((g.x - p.x) * (r.z - p.z) - (r.x - p.x) * (g.z - p.z)) / d, w = ((q.x - p.x) * (g.z - p.z) - (g.x - p.x) * (q.z - p.z)) / d; if (u < 0f || w < 0f || u + w > 1f) continue;
                float h = p.y + u * (q.y - p.y) + w * (r.y - p.y); if (h > g.y && h < g.y + 3f) return true;
            }
            return false;
        }

        /// <summary>The slab of a driveway on a road laid as one surface: the sidewalk's own concrete from the curb to the lot, one poured piece as on the photo (it wore the medians' brown concrete behind the walk).</summary>
        static void OlTracedAprons(CityMap map, TileMeshes tm)
        {
            var o = tm.origin; var pv = buckets[(int)Slot.Pavement]; var sw = buckets[(int)Slot.Sidewalk]; if (pv.t.Count == 0) return; var ds = new List<CityHouses.Driveway>();
            foreach (var d in tileDrives) if (d.owner < 0 && OlTraced(map, d.foot)) ds.Add(d);
            if (ds.Count == 0) return; int w = 0;
            for (int k = 0; k + 2 < pv.t.Count; k += 3)
            {
                Vector3 a = pv.v[pv.t[k]], b = pv.v[pv.t[k + 1]], c = pv.v[pv.t[k + 2]]; var m = new Vector2((a.x + b.x + c.x) / 3f + o.x, (a.z + b.z + c.z) / 3f + o.z); CityHouses.Driveway at = null;
                foreach (var d in ds) if (m.x > d.min.x && m.x < d.max.x && m.y > d.min.y && m.y < d.max.y && (CityHouses.InConvex(d.quad, m, 0f) || CityHouses.InConvex(d.flare, m, 0f))) { at = d; break; }
                if (at == null) { pv.t[w] = pv.t[k]; pv.t[w + 1] = pv.t[k + 1]; pv.t[w + 2] = pv.t[k + 2]; w += 3; continue; }
                int v0 = sw.v.Count; foreach (var p in new[] { a, b, c }) { var q = new Vector2(p.x + o.x, p.z + o.z) - at.foot; sw.v.Add(p); sw.uv.Add(new Vector2(Vector2.Dot(q, at.along) / WalkTexM, Vector2.Dot(q, at.nrm) / WalkTexM)); }
                sw.t.Add(v0); sw.t.Add(v0 + 1); sw.t.Add(v0 + 2);
            }
            if (w < pv.t.Count) pv.t.RemoveRange(w, pv.t.Count - w);
        }
    }
}
