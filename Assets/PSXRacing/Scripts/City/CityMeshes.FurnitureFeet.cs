using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  THE WALK'S FURNITURE STANDS ON THE WALK (MEDIANS-145; the owner on PC145: "I see two trash cans and benches not level in the ground").
    //  EmitStreetFurniture sets benches, bins and planters along both sides of every piece of Tryon and Trade Streets, at the road line's own
    //  height plus a curb. A divided street is two one-way pieces: both set theirs on the grass between them, in the same places, and nothing
    //  there has the height of a curb over the road line.
    //  THE RULE    a thing stands where the main street's own brick walk lies under every one of its feet, or not at all; at the walk's height,
    //              and leaning with it; and never where another thing, a street tree or a lamp stands, over the roads and the tile borders.
    //  HOW         the stations are the old ones. Read off the FINISHED ground of the tile, just before its mesh is made. A station that does
    //              not fit is tried up to 3 m either way along the walk, then left out.
    //              The posts of the ornamental lamps, the street trees and the Square's four statues are set to the same ground: the lamps stood
    //              a foot and more down in the walk (the height was the verge's, under the walk), so their bases were never seen.
    //  PSX_CITY_FURNFEET=1: on. Anything else: off, the tiles as before.
    // ======================================================================
    public static partial class CityMeshes
    {
        public static readonly bool FurnFeetOn = System.Environment.GetEnvironmentVariable("PSX_CITY_FURNFEET") != "0";
        /// <summary>Tools: stations asked, stood, moved along to fit, left out for no walk, left out for something in the way.</summary>
        public static int FfAsked, FfStood, FfMoved, FfNoWalk, FfTaken, FfOther, FfLamps, FfTrees, FfTreesOut;

        /// <summary>(CITY PART 1) Does this tile hold a main street of a finished place?</summary>
        static bool FfHere(CityMap map, Vector2 o)
        {
            if (!FurnFeetOn) return false; if (CityParts.Everywhere) return true; if (CityParts.Count == 0) return false;
            dressSegs.Clear(); map.EdgeSegsInRect(o - Vector2.one * 8f, o + Vector2.one * (TileSize + 8f), dressSegs);
            foreach (int pk in dressSegs) if (CityParts.Street(pk >> 12) && StreetDressOf(map, map.edges[pk >> 12]) == DressMain) return true;
            return false;
        }
        const float FfUnevenM = 0.012f, FfSteep = 0.12f, FfSeamM = 0.8f, FfCell = 4f, FfApartM = 1.5f;
        static readonly float[] FfNudges = { 0f, 0.5f, -0.5f, 1f, -1f, 1.5f, -1.5f, 2f, -2f, 2.5f, -2.5f, 3f, -3f };
        static readonly List<Vector3> ffTri = new List<Vector3>(4096); static readonly List<Slot> ffSlot = new List<Slot>(1024);
        static readonly Dictionary<int, List<int>> ffAt = new Dictionary<int, List<int>>();
        static readonly List<(Vector2 at, float r)> ffTaken = new List<(Vector2, float)>(64); static readonly List<Vector2> ffMid = new List<Vector2>(64); static readonly List<int> ffEdges = new List<int>(), ffOver = new List<int>(); static readonly List<Vector3> ffUp = new List<Vector3>(64);
        static readonly Slot[] FfSlots = { Slot.WalkPaver, Slot.Sidewalk, Slot.Ground, Slot.Pavement, Slot.MedianBed };
        static int FfKey(float x, float z) => (Mathf.FloorToInt(x / FfCell) + 256) * 1024 + Mathf.FloorToInt(z / FfCell) + 256;

        static void FfWant(float x, float z, float reach) { for (float a = x - reach; ; a = Mathf.Min(a + FfCell, x + reach)) { for (float b = z - reach; ; b = Mathf.Min(b + FfCell, z + reach)) { int k = FfKey(a, b); if (!ffAt.ContainsKey(k)) ffAt[k] = new List<int>(16); if (b >= z + reach) break; } if (a >= x + reach) break; } }
        /// <summary>The tile's finished ground in the cells asked for.</summary>
        static void FfGather()
        {
            foreach (var sl in FfSlots)
            {
                var b = buckets[(int)sl];
                for (int i = 0; i + 2 < b.t.Count; i += 3)
                {
                    Vector3 p = b.v[b.t[i]], q = b.v[b.t[i + 1]], r = b.v[b.t[i + 2]]; var n = Vector3.Cross(q - p, r - p); if (n.y <= 0.2f * n.magnitude) continue; int f = -1;
                    int x0 = Mathf.FloorToInt(Mathf.Min(p.x, Mathf.Min(q.x, r.x)) / FfCell), x1 = Mathf.FloorToInt(Mathf.Max(p.x, Mathf.Max(q.x, r.x)) / FfCell), z0 = Mathf.FloorToInt(Mathf.Min(p.z, Mathf.Min(q.z, r.z)) / FfCell), z1 = Mathf.FloorToInt(Mathf.Max(p.z, Mathf.Max(q.z, r.z)) / FfCell);
                    for (int x = x0; x <= x1; x++) for (int z = z0; z <= z1; z++) if (ffAt.TryGetValue((x + 256) * 1024 + z + 256, out var l)) { if (f < 0) { f = ffSlot.Count; ffSlot.Add(sl); ffTri.Add(p); ffTri.Add(q); ffTri.Add(r); } l.Add(f); }
                }
            }
        }

        /// <summary>The top of the finished ground under a tile-local place near height y; false where that is not the brick walk.</summary>
        static bool FfTop(float x, float z, float y, out float top) => FfTop(x, z, y, out top, out var sl) && sl == Slot.WalkPaver;
        static bool FfTop(float x, float z, float y, out float top, out Slot what)
        {
            top = float.NaN; what = Slot.Water; if (!ffAt.TryGetValue(FfKey(x, z), out var l)) return false;
            foreach (int f in l)
            {
                Vector3 a = ffTri[3 * f], b = ffTri[3 * f + 1], c = ffTri[3 * f + 2]; float d = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z); if (Mathf.Abs(d) < 1e-7f) continue;
                float u = ((x - a.x) * (c.z - a.z) - (c.x - a.x) * (z - a.z)) / d, w = ((b.x - a.x) * (z - a.z) - (x - a.x) * (b.z - a.z)) / d; if (u < -1e-4f || w < -1e-4f || u + w > 1.0001f) continue;
                float h = a.y + u * (b.y - a.y) + w * (c.y - a.y); if (Mathf.Abs(h - y) > 0.9f || (!float.IsNaN(top) && h <= top)) continue; top = h; what = ffSlot[f];
            }
            return !float.IsNaN(top);
        }

        /// <summary>Four feet at p (tile-local), hx along the model's own x and hz along its z: the height and the lean that put all four on the walk (none in the air).</summary>
        static bool FfSeat(Vector2 p, Vector2 front, float hx, float hz, float yNear, out float y, out float sx, out float sz)
        {
            y = sx = sz = 0f; var ax = new Vector2(front.y, -front.x); var h = new float[4]; float lo = float.MaxValue, mean = 0f;
            for (int k = 0; k < 4; k++) { var q = p + ax * ((k & 1) == 0 ? -hx : hx) + front * ((k & 2) == 0 ? -hz : hz); if (!FfTop(q.x, q.y, yNear, out h[k])) return false; mean += 0.25f * h[k]; }
            if (!FfTop(p.x, p.y, yNear, out float mid)) return false;
            sx = (h[1] + h[3] - h[0] - h[2]) / (4f * hx); sz = (h[2] + h[3] - h[0] - h[1]) / (4f * hz); if (Mathf.Abs(sx) > FfSteep || Mathf.Abs(sz) > FfSteep) return false;
            for (int k = 0; k < 4; k++) { float r = h[k] - (mean + sx * ((k & 1) == 0 ? -hx : hx) + sz * ((k & 2) == 0 ? -hz : hz)); if (Mathf.Abs(r) > FfUnevenM) return false; lo = Mathf.Min(lo, r); }
            if (Mathf.Abs(mid - mean) > 2f * FfUnevenM) return false; y = mean + lo; return true;
        }

        static bool FfFree(Vector2 at, float r) { foreach (var q in ffTaken) if (Vector2.Distance(q.at, at) < q.r + r + 0.25f) return false; return true; }

        /// <summary>One thing stood: the kit's socket with its lean, or the boxes.</summary>
        static void FfStand(byte kind, Vector2 p, Vector2 front, float y, float sx, float sz, bool drawnOnly)
        {
            var props = gfTm.props; bool kit = CityPropKit.Socket(props, kind, new Vector3(p.x, y, p.y), front, 0f, CityPropKit.TiltOf(sx, sz), drawnOnly); var last = props[props.Count - 1]; last.flags |= CityPropKit.Tilted; props[props.Count - 1] = last;
            gfA = p + new Vector2(gfTm.origin.x, gfTm.origin.z);
            if (kind == CityPropKit.Bench) { if (kit) FurnitureStats.benches++; else FurnBench(y); }
            else if (kind == CityPropKit.Bin) { if (kit) FurnitureStats.bins++; else FurnBin(y, 0f); }
            else if (kit) { FurnShrub(y); FurnitureStats.planters++; }
            else FurnPlanter(y);
        }

        /// <summary>The benches, bins and planters of this tile's main streets on its finished walks.</summary>
        static void FurnitureStands(CityMap map, Trims trims, TileMeshes tm)
        {
            if (!FfHere(map, new Vector2(tm.origin.x, tm.origin.z)) || !StreetFurnitureOn || !StreetDressOn || skylineBuild || proxyBuild) return;
            var o = new Vector2(tm.origin.x, tm.origin.z); ffEdges.Clear(); ffTaken.Clear(); ffMid.Clear(); dressSegs.Clear();
            map.EdgeSegsInRect(o - Vector2.one * 8f, o + Vector2.one * (TileSize + 8f), dressSegs); foreach (int pk in dressSegs) if (!ffEdges.Contains(pk >> 12) && StreetDressOf(map, map.edges[pk >> 12]) == DressMain) ffEdges.Add(pk >> 12); ffEdges.Sort();
            ffTri.Clear(); ffSlot.Clear(); ffAt.Clear(); foreach (var t in tm.streetTrees) FfWant(t.foot.x, t.foot.z, 0f); foreach (var l in tm.lamps) if (IsAcornKind(l.kind)) FfWant(l.foot.x, l.foot.z, 0f); foreach (var q in tm.props) if (q.kind >= CityPropKit.StatueA && q.kind < CityPropKit.StatueA + 4) FfWant(q.pos.x, q.pos.z, 2f);
            foreach (int ei in ffEdges) { var e = map.edges[ei]; for (float s = 0f; ; s += FfCell) { var c = e.PointAt(Mathf.Min(s, e.length)) - o; float w = e.HalfMax + 9f; if (c.x > -w && c.x < TileSize + w && c.y > -w && c.y < TileSize + w) FfWant(c.x, c.y, w); if (s >= e.length) break; } }
            if (ffAt.Count == 0) return; FfGather();
            // the lamps, the trees and the statues on it
            // (a post over the tile's border stands on the next tile's ground: it is raised as much as the nearest post of this tile)
            ffUp.Clear(); ffOver.Clear();
            for (int i = 0; i < tm.lamps.Count; i++)
            {
                var l = tm.lamps[i]; if (!IsAcornKind(l.kind)) continue; if (!FfTop(l.foot.x, l.foot.z, l.foot.y + 0.3f, out float g, out _)) { if (l.foot.x < 0f || l.foot.z < 0f || l.foot.x >= TileSize || l.foot.z >= TileSize) ffOver.Add(i); continue; } byte k = l.kind == LampTwin ? CityPropKit.LampTwin : CityPropKit.LampAcorn; float up = (CityPropKit.Has(k) ? g : g - LampSinkM) - l.foot.y; l.foot.y += up; l.head.y += up; tm.lamps[i] = l; FfLamps++; ffUp.Add(new Vector3(l.foot.x, up, l.foot.z));
            }
            foreach (int i in ffOver)
            {
                var l = tm.lamps[i]; float best = 80f * 80f, up = 0f; foreach (var u in ffUp) { float d = (u.x - l.foot.x) * (u.x - l.foot.x) + (u.z - l.foot.z) * (u.z - l.foot.z); if (d < best) { best = d; up = u.y; } }
                if (up != 0f) { l.foot.y += up; l.head.y += up; tm.lamps[i] = l; FfLamps++; }
            }
            for (int i = tm.streetTrees.Count - 1; i >= 0; i--)
            {
                var t = tm.streetTrees[i]; if (FfTop(t.foot.x, t.foot.z, t.foot.y, out float g, out var sl) && (sl == Slot.Sidewalk || sl == Slot.WalkPaver)) { if (Mathf.Abs(g - t.foot.y) > 0.005f) { t.foot.y = g; tm.streetTrees[i] = t; FfTrees++; } } else { tm.streetTrees.RemoveAt(i); FfTreesOut++; }
            }
            for (int i = 0; i < tm.props.Count; i++)
            {
                var q = tm.props[i]; if (q.kind < CityPropKit.StatueA || q.kind >= CityPropKit.StatueA + 4) continue; if (!FfTop(q.pos.x, q.pos.z, q.pos.y, out float mid, out _)) continue; float lo = mid; for (int k = 0; k < 4; k++) { float w = (q.yaw + 45f + 90f * k) * Mathf.Deg2Rad; if (FfTop(q.pos.x + 1.27f * Mathf.Sin(w), q.pos.z + 1.27f * Mathf.Cos(w), q.pos.y, out float g, out _) && g > mid - 0.25f) lo = Mathf.Min(lo, g); } /* (a corner far lower hangs over the curb or another floor) */ if (Mathf.Abs(lo - q.pos.y) < 0.15f) { q.pos.y = lo; tm.props[i] = q; }   // (more than that: the walk under it is laid later, its own height is the better one)
            }
            foreach (var t in tm.streetTrees) ffTaken.Add((new Vector2(t.foot.x, t.foot.z), 0.6f)); foreach (var l in tm.lamps) ffTaken.Add((new Vector2(l.foot.x, l.foot.z), 0.35f)); foreach (var q in tm.props) if (q.kind >= CityPropKit.StatueA && q.kind < CityPropKit.StatueA + 4) ffTaken.Add((new Vector2(q.pos.x, q.pos.z), 1.2f));
            var keep = Bucket.Tint; bool keepOn = Bucket.FacOn, keepNc = Bucket.NoCollide; gfMap = map; gfTrims = trims; gfTm = tm;
            foreach (int ei in ffEdges)
            {
                var e = map.edges[ei]; if (!StreetTreePlan(map, trims, e, out float lo, out float step, out int n) || n < 2) continue;
                for (int k = 0; k < n; k++) for (int side = -1; side <= 1; side += 2)
                {
                    int what = (k + (side > 0 ? 2 : 0)) & 3; if (what != 1 && what != 3) continue; float s0 = lo + (k + 0.75f) * step; if (s0 > e.length - 2f) continue;
                    RoadsideOccupancy.RoadEdgeAt(e, trims, s0, out var c, out var r, out float hl, out float hr); var p0 = c + r * side * ((side > 0 ? hr : hl) + TreeOutM + 0.15f) - o; if (p0.x < 0f || p0.x >= TileSize || p0.y < 0f || p0.y >= TileSize) continue;
                    FfAsked++; int why = 0; bool stood = false;
                    foreach (float ds in FfNudges)
                    {
                        float s = s0 + ds; if (Mathf.Abs(ds) > 0.35f * step || s < 1f || s > e.length - 2f) continue; RoadsideOccupancy.RoadEdgeAt(e, trims, s, out c, out r, out hl, out hr); var outw = r * side; var along = e.TangentAt(s); float half = side > 0 ? hr : hl;
                        // (where the walk begins further out than the road's own edge, the same 3 ft behind its front)
                        float yRef = e.YAt(s) + CurbH, d0 = half + TreeOutM + 0.15f, front = -1f; for (float d = half - 0.5f; d < half + 6f; d += 0.1f) { var q = c + outw * d - o; if (FfTop(q.x, q.y, yRef, out _)) { front = d; break; } }
                        if (front < 0f) { why = Mathf.Max(why, 1); continue; } var p = c + outw * Mathf.Max(d0, front + 0.75f) - o; Vector2 bin = p + along * 1.55f; bool pair = what == 1;
                        float x0 = Mathf.Min(p.x, pair ? bin.x : p.x), x1 = Mathf.Max(p.x, pair ? bin.x : p.x), z0 = Mathf.Min(p.y, pair ? bin.y : p.y), z1 = Mathf.Max(p.y, pair ? bin.y : p.y);
                        if (x0 < FfSeamM || z0 < FfSeamM || x1 > TileSize - FfSeamM || z1 > TileSize - FfSeamM) { why = Mathf.Max(why, 3); continue; }
                        float y1, sx1, sz1, y2 = 0f, sx2 = 0f, sz2 = 0f; if (!FfSeat(p, outw, pair ? 0.76f : 0.52f, pair ? 0.21f : 0.52f, yRef, out y1, out sx1, out sz1) || (pair && !FfSeat(bin, outw, 0.24f, 0.24f, yRef, out y2, out sx2, out sz2))) { why = Mathf.Max(why, 1); continue; }
                        if (!FurnitureFits(map, trims, e, s, p + o, along, 1.3f)) { why = Mathf.Max(why, 3); continue; }
                        bool free = true; if (pair) { for (int q = -1; q <= 1 && free; q++) free = FfFree(p + along * (0.55f * q), 0.3f); free = free && FfFree(bin, 0.3f); } else free = FfFree(p, 0.6f);
                        foreach (var m in ffMid) if (Vector2.Distance(m, p) < FfApartM + 0.1f || (pair && Vector2.Distance(m, bin) < FfApartM + 0.1f)) { free = false; break; }
                        if (!free) { why = Mathf.Max(why, 2); continue; }
                        bool runOff = RaceRunOff.Inside(map, trims, p + o); Bucket.NoCollide = runOff; if (runOff) FurnitureStats.drawnOnly++; gfD = along; gfN = outw; gfLen = 1f;
                        if (pair) { FfStand(CityPropKit.Bench, p, outw, y1, sx1, sz1, runOff); FfStand(CityPropKit.Bin, bin, outw, y2, sx2, sz2, runOff); for (int q = -1; q <= 1; q++) ffTaken.Add((p + along * (0.55f * q), 0.3f)); ffTaken.Add((bin, 0.3f)); ffMid.Add(p); ffMid.Add(bin); }
                        else { FfStand(CityPropKit.PlanterSquare, p, outw, y1, sx1, sz1, runOff); ffTaken.Add((p, 0.6f)); ffMid.Add(p); }
                        stood = true; FfStood++; if (ds != 0f) FfMoved++; break;
                    }
                    if (!stood) { FurnitureStats.refused++; if (why == 2) FfTaken++; else if (why == 3) FfOther++; else FfNoWalk++; }
                }
            }
            Bucket.Tint = keep; Bucket.FacOn = keepOn; Bucket.NoCollide = keepNc; gfDarkUv = false; ffTri.Clear(); ffSlot.Clear(); ffAt.Clear();
        }
    }
}
