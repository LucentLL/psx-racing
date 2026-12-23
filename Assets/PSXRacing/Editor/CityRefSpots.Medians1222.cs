using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using PSXRacing.City;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// (MEDIANS-1222, the owner's slides 20 and 21 of PC136: "failed medians, chunks of ground missing, dashed white line, grass appearing
    /// in road") THE MEDIAN CENSUS: what lies between the two carriageways of every divided surface street, read off the built tiles.
    ///   -executeMethod PSXRacing.EditorTools.CityRefSpots.RunMedianCensus
    ///     PSX_MC_DIR (out), PSX_MC_TAG, PSX_MC_PART=k/n (tile rows in stripes of three), PSX_MC_NEAR=x,z,r, PSX_MC_DUMP=1 (every section as letters)
    /// Every metre along each such pair (once a pair) the line from one carriageway's mapped line to the other's is read every 0.25 m:
    /// the top surface there and its height over the plane between the two roads. In a median (at most 12 m from edge to edge):
    ///   HOLE   nothing there, or the top more than 0.18 m under the road's plane (a pit, "chunks of ground missing")
    ///   FLUSH  land (grass, paving, mulch) level with the asphalt with no kerb round it: a loose tongue, "grass appearing in road"
    ///   ONLANE land on a carriageway's own lanes (0.6 m or more inside its mapped edge)
    ///   OPEN   a raised top beside asphalt or a hole with no kerb face between them (a sheet seen from the side)
    ///   PAINT  a line or a dash in the gap that lies on no carriageway
    ///   BITS   pieces of raised island under 4 m2
    /// A place is a stretch of one pair, 12 m or less between faults. Out: mc_TAG[_pK].tsv (a row a place) and .txt (sums by kind).
    /// </summary>
    public static partial class CityRefSpots
    {
        struct McTri { public Vector3 a, b, c; public short cls; public Vector2 ua, ub, uc; public int slot; }
        sealed class McTile { public McTri[] tri; public List<int>[] cell; public List<Vector4> face; public List<int>[] faceCell; public Vector3 o; }
        const float McCell = 2f; const int McN = 129;   // 256 m tile
        const short McAsphalt = 1, McGrass = 2, McPaved = 3, McWalk = 4, McBed = 5, McConc = 6;

        /// <summary>The track's bed and the water as well (what lies where the ground was cut out).</summary>
        static bool McWhole;
        static McTile McRead(CityMeshes.TileMeshes tm)
        {
            var t = new McTile { o = tm.origin, cell = new List<int>[McN * McN], face = new List<Vector4>(), faceCell = new List<int>[McN * McN] };
            var l = new List<McTri>(1 << 16);
            void Cell(List<int>[] g, int id, float x0, float z0, float x1, float z1)
            {
                int i0 = Mathf.Clamp(Mathf.FloorToInt(x0 / McCell), 0, McN - 1), i1 = Mathf.Clamp(Mathf.FloorToInt(x1 / McCell), 0, McN - 1), j0 = Mathf.Clamp(Mathf.FloorToInt(z0 / McCell), 0, McN - 1), j1 = Mathf.Clamp(Mathf.FloorToInt(z1 / McCell), 0, McN - 1);
                for (int j = j0; j <= j1; j++) for (int i = i0; i <= i1; i++) (g[j * McN + i] ?? (g[j * McN + i] = new List<int>(8))).Add(id);
            }
            void Take(Mesh m, Func<int, (short cls, int slot)> of)
            {
                if (m == null) return; var v = m.vertices; var uv = m.uv; bool hu = uv != null && uv.Length == v.Length;
                for (int s = 0; s < m.subMeshCount; s++)
                {
                    var (cls, slot) = of(s); if (cls == 0) continue; var ix = m.GetTriangles(s);
                    for (int i = 0; i + 2 < ix.Length; i += 3)
                    {
                        Vector3 a = v[ix[i]], b = v[ix[i + 1]], c = v[ix[i + 2]]; var n = Vector3.Cross(b - a, c - a); float nn = n.sqrMagnitude; if (nn < 1e-10f) continue;
                        float x0 = Mathf.Min(a.x, Mathf.Min(b.x, c.x)), x1 = Mathf.Max(a.x, Mathf.Max(b.x, c.x)), z0 = Mathf.Min(a.z, Mathf.Min(b.z, c.z)), z1 = Mathf.Max(a.z, Mathf.Max(b.z, c.z));
                        if (n.y > 0f && n.y * n.y > 0.5f * nn)
                        {
                            Cell(t.cell, l.Count, x0, z0, x1, z1); l.Add(new McTri { a = a, b = b, c = c, cls = cls, slot = slot, ua = hu ? uv[ix[i]] : default, ub = hu ? uv[ix[i + 1]] : default, uc = hu ? uv[ix[i + 2]] : default });
                        }
                        else
                        {
                            // a face: its middle and its height span
                            float y0 = Mathf.Min(a.y, Mathf.Min(b.y, c.y)), y1 = Mathf.Max(a.y, Mathf.Max(b.y, c.y)); if (y1 - y0 < 0.03f) continue;
                            Vector2 p = new Vector2(a.x, a.z), q = new Vector2(b.x, b.z), r = new Vector2(c.x, c.z); if ((q - p).sqrMagnitude < (r - q).sqrMagnitude) { p = r; } if ((q - p).sqrMagnitude < (r - new Vector2(a.x, a.z)).sqrMagnitude) { p = new Vector2(a.x, a.z); q = r; }
                            Cell(t.faceCell, t.face.Count, x0 - 0.3f, z0 - 0.3f, x1 + 0.3f, z1 + 0.3f); t.face.Add(new Vector4(p.x, p.y, q.x, q.y));
                        }
                    }
                }
            }
            Take(tm.ground, s =>
            {
                if (tm.groundSlots == null || s >= tm.groundSlots.Length) return ((short)0, 0); var k = tm.groundSlots[s];
                return (k == CityMeshes.Slot.Ground ? McGrass : k == CityMeshes.Slot.Pavement ? McPaved : k == CityMeshes.Slot.MedianBed ? McBed : McWalk, (int)k);
            });
            Take(tm.roads, s =>
            {
                if (tm.roadSlots == null || s >= tm.roadSlots.Length) return ((short)0, 0); int k = (int)tm.roadSlots[s];
                return (CityMeshes.RoadSlot(k, out _, out _) ? McAsphalt : k == (int)CityMeshes.Slot.Concrete ? McConc : (short)0, k);
            });
            Take(tm.kerbs, s => (McConc, (int)CityMeshes.Slot.Concrete)); Take(tm.banks, s => (McGrass, 0)); Take(tm.barriers, s => (McConc, 0)); if (McWhole) { Take(tm.rail, s => (McConc, 1000)); Take(tm.water, s => (McConc, 1001)); }
            t.tri = l.ToArray(); return t;
        }

        /// <summary>The top surface over a plan point between yLo and yHi.</summary>
        static bool McTop(McTile t, float x, float z, float yLo, float yHi, out float y, out McTri tri)
        {
            y = float.MinValue; tri = default; float lx = x - t.o.x, lz = z - t.o.z; int i = Mathf.FloorToInt(lx / McCell), j = Mathf.FloorToInt(lz / McCell); if (i < 0 || j < 0 || i >= McN || j >= McN) return false;
            var l = t.cell[j * McN + i]; if (l == null) return false; bool any = false;
            foreach (int k in l)
            {
                ref var q = ref t.tri[k]; float d = (q.b.z - q.c.z) * (q.a.x - q.c.x) + (q.c.x - q.b.x) * (q.a.z - q.c.z); if (Mathf.Abs(d) < 1e-9f) continue;
                float u = ((q.b.z - q.c.z) * (lx - q.c.x) + (q.c.x - q.b.x) * (lz - q.c.z)) / d, w = ((q.c.z - q.a.z) * (lx - q.c.x) + (q.a.x - q.c.x) * (lz - q.c.z)) / d; if (u < -1e-4f || w < -1e-4f || u + w > 1.0001f) continue;
                float h = u * q.a.y + w * q.b.y + (1f - u - w) * q.c.y; if (h < yLo || h > yHi || h <= y) continue; y = h; tri = q; any = true;
            }
            return any;
        }
        /// <summary>The same with the tiles across a border within 16 m (a road's pieces are laid by the tile their middle lies in).</summary>
        static bool McTopAll(Func<float, float, McTile> at, float x, float z, float yLo, float yHi, out float y, out McTri tri, out McTile from)
        {
            y = float.MinValue; tri = default; from = null; bool any = false; float T = CityMeshes.TileSize; var seen0 = at(x, z);
            if (seen0 != null && McTop(seen0, x, z, yLo, yHi, out float y0, out var t0)) { y = y0; tri = t0; from = seen0; any = true; }
            float fx = x - Mathf.Floor(x / T) * T, fz = z - Mathf.Floor(z / T) * T; int dx = fx < 16f ? -1 : fx > T - 16f ? 1 : 0, dz = fz < 16f ? -1 : fz > T - 16f ? 1 : 0;
            for (int k = 1; k < 4; k++)
            {
                int ox = (k & 1) != 0 ? dx : 0, oz = (k & 2) != 0 ? dz : 0; if (((k & 1) != 0 && dx == 0) || ((k & 2) != 0 && dz == 0)) continue; var t = at(x + ox * 17f, z + oz * 17f); if (t == null || t == seen0) continue;
                if (McTopWide(t, x, z, yLo, yHi, out float y1, out var t1) && y1 > y) { y = y1; tri = t1; from = t; any = true; }
            }
            return any;
        }
        /// <summary>McTop at a point outside the tile's own square: its border cells hold what hangs over (Cell clamps).</summary>
        static bool McTopWide(McTile t, float x, float z, float yLo, float yHi, out float y, out McTri tri)
        {
            y = float.MinValue; tri = default; float lx = x - t.o.x, lz = z - t.o.z; int i = Mathf.Clamp(Mathf.FloorToInt(lx / McCell), 0, McN - 1), j = Mathf.Clamp(Mathf.FloorToInt(lz / McCell), 0, McN - 1); var l = t.cell[j * McN + i]; if (l == null) return false; bool any = false;
            foreach (int k in l)
            {
                ref var q = ref t.tri[k]; float d = (q.b.z - q.c.z) * (q.a.x - q.c.x) + (q.c.x - q.b.x) * (q.a.z - q.c.z); if (Mathf.Abs(d) < 1e-9f) continue;
                float u = ((q.b.z - q.c.z) * (lx - q.c.x) + (q.c.x - q.b.x) * (lz - q.c.z)) / d, w = ((q.c.z - q.a.z) * (lx - q.c.x) + (q.a.x - q.c.x) * (lz - q.c.z)) / d; if (u < -1e-4f || w < -1e-4f || u + w > 1.0001f) continue;
                float h = u * q.a.y + w * q.b.y + (1f - u - w) * q.c.y; if (h < yLo || h > yHi || h <= y) continue; y = h; tri = q; any = true;
            }
            return any;
        }
        static bool McFace(McTile t, float x, float z, float r)
        {
            float lx = x - t.o.x, lz = z - t.o.z; int i = Mathf.FloorToInt(lx / McCell), j = Mathf.FloorToInt(lz / McCell); if (i < 0 || j < 0 || i >= McN || j >= McN) return true;
            var l = t.faceCell[j * McN + i]; if (l == null) return false; var p = new Vector2(lx, lz);
            foreach (int k in l) { var f = t.face[k]; Vector2 a = new Vector2(f.x, f.y), d = new Vector2(f.z - f.x, f.w - f.y); float L = d.sqrMagnitude, s = L > 1e-9f ? Mathf.Clamp01(Vector2.Dot(p - a, d) / L) : 0f; if ((a + d * s - p).sqrMagnitude < r * r) return true; }
            return false;
        }

        /// <summary>The opposite carriageway across from e at arc s: the nearest one-way of the same name running the other way, met by the
        /// line to the left within 45 m of the mapped line.</summary>
        static bool McTwin(CityMap map, CityMap.Edge e, float s, HashSet<int> scratch, out CityMap.Edge tw, out float sTw, out Vector2 q)
        {
            tw = null; sTw = 0f; q = default; var p = e.PointAt(s); var t = e.TangentAt(s); var left = new Vector2(-t.y, t.x); scratch.Clear();
            map.EdgeSegsInRect(Vector2.Min(p, p + left * 40f) - Vector2.one, Vector2.Max(p, p + left * 40f) + Vector2.one, scratch); float best = 40f;
            foreach (int pk in scratch)
            {
                var o = map.edges[pk >> 12]; if (o == e || !o.oneway || o.link || o.tunnel || o.name != e.name) continue; int k = pk & 0xFFF; if (k + 1 >= o.pts.Length) continue;
                Vector2 a = o.pts[k], d = o.pts[k + 1] - a; float den = left.x * d.y - left.y * d.x; if (Mathf.Abs(den) < 1e-6f) continue; var ap = a - p;
                float r = (ap.x * d.y - ap.y * d.x) / den, u = (ap.x * left.y - ap.y * left.x) / den; if (r < 0.5f || r >= best || u < -1e-3f || u > 1.001f) continue;
                if (Vector2.Dot(d.normalized, t) > -0.6f) continue; best = r; tw = o; sTw = o.s[k] + (o.s[k + 1] - o.s[k]) * Mathf.Clamp01(u); q = a + d * u;
            }
            return tw != null;
        }

        sealed class McPlace { public int e; public float s0, s1; public Vector2 at; public float hole, flush, lane, paint; public int open, bits, n; public string why = ""; public float gap; public float Score => hole * 2f + flush * 1f + lane * 4f + open * 0.5f + bits * 2f + paint * 2f; }

        /// <summary>Every run of retaining wall beside a track in the city (CityRail.WallRuns) -> PSX_MC_DIR/railwalls.tsv.</summary>
        public static void RunRailWalls()
        {
            int code = 0; string dir = FcEnv("PSX_MC_DIR") ?? "Screenshots/City/medians"; Directory.CreateDirectory(dir); var go = new GameObject("~railwalls");
            try
            {
                var map = CityMap.Get(); var world = go.AddComponent<CityWorld>(); world.EnsureRing(new Vector3(0f, 0f, 0f), 0); world.DropAll(); var l = CityRail.WallRuns(map, world.NodeTrims, new Dictionary<long, List<CityBuildings.B>>());
                l.Insert(0, "way\tkind\tside\tx\tz\tlen\th\ttorn\tbridge\tedge\tpast\troad"); File.WriteAllText(Path.Combine(dir, "railwalls.tsv"), string.Join("\n", l.ToArray()) + "\n"); Debug.Log("[railwalls] " + (l.Count - 1) + " runs");
            }
            catch (System.Exception ex) { Debug.LogException(ex); code = 1; }
            UnityEngine.Object.DestroyImmediate(go); if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }
        /// <summary>Tools: a road's two extents from its map line every two metres, and the lane bands (LaneClip) over a point: PSX_MC_EDGE=edge, PSX_MC_AT=x,z.</summary>
        public static void RunExtents()
        {
            int code = 0; var go = new GameObject("~extents"); var inv = CultureInfo.InvariantCulture;
            try
            {
                var map = CityMap.Get(); var world = go.AddComponent<CityWorld>(); world.EnsureRing(new Vector3(0f, 0f, 0f), 0); world.DropAll();
                foreach (var tok in (FcEnv("PSX_MC_EDGE") ?? "").Split(',')) if (int.TryParse(tok, out int ei)) { var e = map.edges[ei]; for (float s = 0f; s <= e.length; s += 2f) { LineModel.Extents(e, s, out float m, out float q); var c = e.PointAt(s); Debug.Log(string.Format(inv, "[ext] e{0} s {1:0} at ({2:0.0}, {3:0.0}) right {4:0.00} left {5:0.00} shoulders r {6:0.00} l {7:0.00} trims {8:0.0} {9:0.0}", ei, s, c.x, c.y, m, q, e.shr, e.shl, world.NodeTrims.atA[ei], world.NodeTrims.atB[ei])); } }
                var at = (FcEnv("PSX_MC_AT") ?? "").Split(','); if (at.Length == 2) foreach (var l in CityMeshes.LaneBandsAt(map, world.NodeTrims, new Vector2(float.Parse(at[0], inv), float.Parse(at[1], inv)))) Debug.Log("[ext] " + l);
            }
            catch (System.Exception ex) { Debug.LogException(ex); code = 1; }
            UnityEngine.Object.DestroyImmediate(go); if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }
        /// <summary>Every arm of every signalised junction as text, for tools/city/walk_arms.py: PSX_MC_DIR, PSX_MC_TAG -> arms_TAG.tsv. mouth: the arm's arc
        /// position where the junction's slab ends, from its node; ux, uz: out of the junction; el, er: the pavement left and right of the map line, looking
        /// out; cw: a crosswalk stands there now, from near to far (metres from the node), why: why not.</summary>
        public static void RunWalkArms()
        {
            var inv = CultureInfo.InvariantCulture; int code = 0; string dir = FcEnv("PSX_MC_DIR") ?? "Screenshots/City/medians", tag = FcEnv("PSX_MC_TAG") ?? "x"; Directory.CreateDirectory(dir); var go = new GameObject("~arms");
            try
            {
                var map = CityMap.Get(); var world = go.AddComponent<CityWorld>(); world.EnsureRing(new Vector3(0f, 0f, 0f), 0); world.DropAll(); var trims = world.NodeTrims; int n = 0; var at = new Dictionary<long, CitySignals.Crosswalk>();
                var onRoute = new Dictionary<int, string>(); foreach (var r in map.routes) if (r.edges != null) foreach (int ei in r.edges) onRoute[ei] = onRoute.TryGetValue(ei, out var had) ? (had.Contains(r.id) ? had : had + "," + r.id) : r.id;
                foreach (var c in CitySignals.Crosswalks(map, trims)) at[((long)c.edge << 1) | (map.edges[c.edge].b == c.node ? 1L : 0L)] = c;
                using (var w = new StreamWriter(Path.Combine(dir, $"arms_{tag}.tsv")))
                {
                    w.NewLine = "\n"; w.WriteLine("j\tcx\tcz\tnode\tedge\tname\tcls\tlink\toneway\tarrives\tlen\tmouth\tpx\tpz\tux\tuz\tel\ter\tcw\tnear\tfar\tpatch\twalkL\twalkR\twhy\troutes");
                    foreach (var j in CitySignals.All(map, trims))
                    {
                        if (!j.signal) continue; var own = new HashSet<int>(j.nodes);
                        foreach (int nd in j.nodes) foreach (int ei in map.nodeEdges[nd])
                        {
                            var e = map.edges[ei]; if (e.a == e.b) continue; bool atA = e.a == nd; if (own.Contains(atA ? e.b : e.a)) continue; float m = atA ? trims.atA[ei] : trims.atB[ei], s = Mathf.Clamp(atA ? m : e.length - m, 0f, e.length), s3 = Mathf.Clamp(atA ? m + 3f : e.length - m - 3f, 0f, e.length);
                            var p = e.PointAt(s); var u = e.TangentAt(s3) * (atA ? 1f : -1f); LineModel.Extents(e, s3, out float em, out float ep); bool has = at.TryGetValue(((long)ei << 1) | (atA ? 0L : 1L), out var cw); float D(float q) => atA ? q : e.length - q;
                            n++; w.WriteLine(string.Format(inv, "{0}\t{1:0.0}\t{2:0.0}\t{3}\t{4}\t{5}\t{6}\t{7}\t{8}\t{9}\t{10:0.0}\t{11:0.00}\t{12:0.00}\t{13:0.00}\t{14:0.0000}\t{15:0.0000}\t{16:0.00}\t{17:0.00}\t{18}\t{19:0.00}\t{20:0.00}\t{21}\t{22:0.0}\t{23:0.0}\t{24}\t{25}", j.id, j.centre.x, j.centre.y, nd, ei, e.name, e.cls, e.link ? 1 : 0, e.oneway ? 1 : 0, !e.oneway || !atA ? 1 : 0, e.length, m, p.x, p.y, u.x, u.y, atA ? ep : em, atA ? em : ep, has ? 1 : 0, has ? D(cw.sNear) : 0f, has ? D(cw.sFar) : 0f, JunctionSurfaces.AtNode(nd) is { survey: true } ? 1 : 0,
                                CityMeshes.PlannedWalkW(map, e, atA ? 1 : -1, s3), CityMeshes.PlannedWalkW(map, e, atA ? -1 : 1, s3), CitySignals.DotCrosswalkWhy(map, trims, e, nd), onRoute.TryGetValue(ei, out var rts) ? rts : "-"));
                        }
                    }
                }
                Debug.Log($"[arms] {n} arms -> arms_{tag}.tsv");
            }
            catch (Exception ex) { Debug.LogError("[arms] FAILED " + ex); code = 1; }
            UnityEngine.Object.DestroyImmediate(go); if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }
        /// <summary>An arm's marks from the junction out: crosswalk, stop bar, then arrows and words. Every arrow or word that lies in front of its arm's
        /// bar, or on a piece of road inside a signalised junction, and every signal arm's count of them: PSX_MC_DIR, PSX_MC_TAG -> order_TAG.tsv.</summary>
        public static void RunMarkOrder()
        {
            var inv = CultureInfo.InvariantCulture; int code = 0; string dir = FcEnv("PSX_MC_DIR") ?? "Screenshots/City/medians", tag = FcEnv("PSX_MC_TAG") ?? "x"; Directory.CreateDirectory(dir); var go = new GameObject("~order");
            try
            {
                var map = CityMap.Get(); var world = go.AddComponent<CityWorld>(); world.EnsureRing(new Vector3(0f, 0f, 0f), 0); world.DropAll(); var trims = world.NodeTrims; int bad = 0, inside = 0, glyphs = 0, near = 0; CityMeshes.EnsureMarks(map, trims);
                var bar = new Dictionary<long, float>(); foreach (var c in CitySignals.Crosswalks(map, trims)) { var e = map.edges[c.edge]; bar[((long)c.edge << 1) | (e.b == c.node ? 1L : 0L)] = e.a == c.node ? c.sStop : e.length - c.sStop; }
                using (var w = new StreamWriter(Path.Combine(dir, $"order_{tag}.tsv")))
                {
                    w.NewLine = "\n"; w.WriteLine("what\tnode\tedge\tname\tx\tz\tmark\tfrom\tto\tbar\tcrosswalk");
                    foreach (var j in CitySignals.All(map, trims))
                    {
                        if (!j.signal) continue; var own = new HashSet<int>(j.nodes); var seen = new HashSet<int>(); if (j.approaches != null) foreach (var a in j.approaches) { long k = ((long)a.edge << 1) | (map.edges[a.edge].b == a.node ? 1L : 0L); if (!bar.ContainsKey(k)) bar[k] = map.edges[a.edge].a == a.node ? a.sStop : map.edges[a.edge].length - a.sStop; }
                        foreach (int nd in j.nodes) foreach (int ei in map.nodeEdges[nd])
                        {
                            var e = map.edges[ei]; if (e.a == e.b || !seen.Add(ei)) continue; var ms = CityMeshes.MarksOf(ei); if (ms == null) continue; bool atA = e.a == nd, whole = own.Contains(atA ? e.b : e.a); float B = 0f; bar.TryGetValue(((long)ei << 1) | (atA ? 0L : 1L), out B); bool cw = CitySignals.CpFar(e, nd) > 0f;
                            foreach (var m in ms)
                            {
                                if (m.style != CityMeshes.MkGlyph || m.what == "crosswalk" || m.what == null || m.what.StartsWith("yield")) continue; glyphs++; float d0 = atA ? m.s0 : e.length - m.s1, d1 = atA ? m.s1 : e.length - m.s0; string what = null;
                                if (whole && e.length < 60f) { what = "inside"; inside++; } else if (B > 0f && d0 < B + 0.2f) { what = "before the bar"; bad++; } else if (B > 0f && d0 < B + 2.6f) near++;
                                if (what == null) continue; var p = e.PointAt(0.5f * (m.s0 + m.s1)); w.WriteLine(string.Format(inv, "{0}\t{1}\t{2}\t{3}\t{4:0.0}\t{5:0.0}\t{6}\t{7:0.0}\t{8:0.0}\t{9:0.0}\t{10}", what, nd, ei, e.name, p.x, p.y, m.what, d0, d1, B, cw ? 1 : 0));
                            }
                        }
                    }
                }
                Debug.Log($"[order] {glyphs} arrows and words on the arms of signals: {bad} in front of their stop bar, {inside} on a piece inside the junction, {near} nearer than 2.6 m behind the bar; groups laid in the city {CityMeshes.MarkStats.groups}, left out {CityMeshes.MarkStats.groupsSkipped}, lost behind a crosswalk {CityMeshes.DotArrowsLost}"); Debug.Log(CitySignals.CpReport());
            }
            catch (Exception ex) { Debug.LogError("[order] FAILED " + ex); code = 1; }
            UnityEngine.Object.DestroyImmediate(go); if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }
        /// <summary>Every median pair's stations (each second metre) as text, for tools/city/median_plan.py: PSX_MC_DIR, PSX_MC_TAG -> pairs_TAG.tsv.</summary>
        public static void RunMedianPairs()
        {
            var inv = CultureInfo.InvariantCulture; int code = 0; string dir = FcEnv("PSX_MC_DIR") ?? "Screenshots/City/medians", tag = FcEnv("PSX_MC_TAG") ?? "x"; Directory.CreateDirectory(dir); var go = new GameObject("~pairs");
            try
            {
                var map = CityMap.Get(); var world = go.AddComponent<CityWorld>(); world.EnsureRing(new Vector3(0f, 0f, 0f), 0); world.DropAll(); var trims = world.NodeTrims; int n = 0;
                using (var w = new StreamWriter(Path.Combine(dir, $"pairs_{tag}.tsv")))
                {
                    w.NewLine = "\n"; w.WriteLine("c\tS\te\ts\ttw\tts\tpx\tpz\tnx\tnz\tD\tra\trb\tst\twe\two");
                    CityMeshes.MsDump(map, trims, 2, (c, S, e, s, tw, ts, P, N, D, ra, rb, st) => { LineModel.Extents(map.edges[e], s, out float em, out _); LineModel.Extents(map.edges[tw], ts, out float tm, out _); n++; w.WriteLine(string.Format(inv, "{0}\t{1:0.0}\t{2}\t{3:0.00}\t{4}\t{5:0.00}\t{6:0.00}\t{7:0.00}\t{8:0.0000}\t{9:0.0000}\t{10:0.00}\t{11:0.00}\t{12:0.00}\t{13}\t{14:0.00}\t{15:0.00}", c, S, e, s, tw, ts, P.x, P.y, N.x, N.y, D, ra, rb, st, em, tm)); });
                }
                Debug.Log($"[pairs] {n} stations -> pairs_{tag}.tsv");
            }
            catch (Exception ex) { Debug.LogError("[pairs] FAILED " + ex); code = 1; }
            UnityEngine.Object.DestroyImmediate(go); if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }

        public static void RunMedianCensus()
        {
            var inv = CultureInfo.InvariantCulture; int code = 0; string dir = FcEnv("PSX_MC_DIR") ?? "Screenshots/City/medians", tag = FcEnv("PSX_MC_TAG") ?? "x"; Directory.CreateDirectory(dir);
            var go = new GameObject("~medians"); CityMeshes.ToolsGroundOnly = FcEnv("PSX_MC_LEAN") != "0";
            try
            {
                var map = CityMap.Get(); var world = go.AddComponent<CityWorld>(); world.EnsureRing(new Vector3(0f, 0f, 0f), 0); world.DropAll(); var trims = world.NodeTrims; var noBld = FcEnv("PSX_MC_BLD") == "1" ? world.Buildings : new Dictionary<long, List<CityBuildings.B>>();  WalkProbe(map, trims, dir);
                float T = CityMeshes.TileSize; string part = FcEnv("PSX_MC_PART"); int pk = 0, pn = 1; if (part != null) { var q = part.Split('/'); pk = int.Parse(q[0]); pn = int.Parse(q[1]); }
                Vector3 near = Vector3.zero; if (FcEnv("PSX_MC_NEAR") != null) { var q = FcEnv("PSX_MC_NEAR").Split(','); near = new Vector3(float.Parse(q[0], inv), float.Parse(q[1], inv), float.Parse(q[2], inv)); }
                bool dump = FcEnv("PSX_MC_DUMP") == "1"; var dumpSb = new StringBuilder();
                if (FcEnv("PSX_MC_SLIPS") == "1") { var sb = new StringBuilder("edge\tlen\tcls\tx\tz\tname\n"); foreach (var e in map.edges) if (e.link && CityMeshes.KrSlip(map, e, out _)) { var m = e.PointAt(e.length * 0.5f); sb.Append(string.Format(inv, "{0}\t{1:0.0}\t{2}\t{3:0.0}\t{4:0.0}\t{5}\n", e.index, e.length, e.cls, m.x, m.y, e.name)); } File.WriteAllText(Path.Combine(dir, "slips.tsv"), sb.ToString()); return; }
                // the pairs' stations, sorted by tile
                var st = new List<(int tz, int tx, int e, float s)>(); var scratch = new HashSet<int>(); float pairM = 0f;
                foreach (var e in map.edges)
                {
                    if (!e.oneway || e.link || e.tunnel || e.bridge || e.cls >= 5 || string.IsNullOrEmpty(e.name) || e.a == e.b) continue;
                    for (float s = 0f; s <= e.length; s += 1f)
                    {
                        var p = e.PointAt(s); if (near.z > 0f && (p - new Vector2(near.x, near.y)).magnitude > near.z) continue;
                        int tz = Mathf.FloorToInt(p.y / T), tx = Mathf.FloorToInt(p.x / T); if (((tz / 3) % pn + pn) % pn != pk) continue;
                        st.Add((tz, tx, e.index, s));
                    }
                }
                st.Sort((a, b) => a.tz != b.tz ? a.tz.CompareTo(b.tz) : a.tx != b.tx ? a.tx.CompareTo(b.tx) : a.e != b.e ? a.e.CompareTo(b.e) : a.s.CompareTo(b.s));
                KcAcc kc = null; HashSet<(int tz, int tx)> kcTiles = null; if (FcEnv("PSX_MC_CORNERS") != "0") { kc = new KcAcc { map = map, near = near }; kcTiles = KcTiles(map, near, pk, pn); CityMeshes.KrTrace = r => kc.recs.Add(r); }   // the kerb returns on the same tiles
                Console.WriteLine($"[MC] {st.Select(q => (q.tz, q.tx)).Distinct().Count()} tiles with pairs, {(kcTiles != null ? kcTiles.Count : 0)} with junctions, {(kcTiles != null ? st.Select(q => (q.tz, q.tx)).Concat(kcTiles).Distinct().Count() : 0)} in all");
                var swept = new StringBuilder("slot\tx\tz\tm2\n"); CityMeshes.MsBesideAt = new List<(int, int, Vector2)>(); CityMeshes.CiSweepTrace = (n, p, a) => { if (a > 0.02f) swept.Append(string.Format(inv, "{0}\t{1:0.0}\t{2:0.0}\t{3:0.00}\n", n, p.x, p.z, a)); };
                var trace = new StringBuilder(); if (dump) CityMeshes.MsTrace = x => trace.Append(x).Append('\n');
                var cache = new Dictionary<long, McTile>(); int row = int.MinValue, built = 0; var clock = System.Diagnostics.Stopwatch.StartNew();
                McTile At(float x, float z)
                {
                    int tx = Mathf.FloorToInt(x / T), tz = Mathf.FloorToInt(z / T); long key = ((long)tx << 32) ^ (uint)tz; if (cache.TryGetValue(key, out var t)) return t;
                    kc?.recs.Clear(); var tm = CityMeshes.Build(map, trims, noBld, tx, tz); built++; if (built % 25 == 0) Console.WriteLine($"[MC] {built} tiles, {clock.Elapsed.TotalSeconds:0} s; the builder's phases, s: {string.Join(" ", CityMeshes.PhaseMs.Select(q => (q / 1000).ToString("0", inv)))}"); if (tm != null) { t = McRead(tm); McDrop(tm); if (kc != null && ((tz / 3) % pn + pn) % pn == pk && kcTiles.Remove((tz, tx))) kc.Tile(t); }
                    cache[key] = t; return t;
                }
                if (FcEnv("PSX_MC_AT") != null)
                {
                    // what lies at these points: "x,z;x,z", every upward face of the tile and its neighbours over each
                    var sb = new StringBuilder(); if (dump) CityMeshes.KrTrace = r => { };
                    foreach (var one in FcEnv("PSX_MC_AT").Split(';'))
                    {
                        var c = one.Split(','); float px = float.Parse(c[0], inv), pz = float.Parse(c[1], inv); sb.Append(string.Format(inv, "at {0:0.00},{1:0.00}\n", px, pz));
                        for (int k = 0; k < 9; k++)
                        {
                            float qx = px + (k % 3 - 1) * T, qz = pz + (k / 3 - 1) * T; if (k != 4 && (Mathf.Abs(Mathf.Floor((px + (k % 3 - 1) * 20f) / T) - Mathf.Floor(px / T)) != Mathf.Abs(k % 3 - 1) || Mathf.Abs(Mathf.Floor((pz + (k / 3 - 1) * 20f) / T) - Mathf.Floor(pz / T)) != Mathf.Abs(k / 3 - 1))) continue;
                            var t = At(qx, qz); if (t == null) continue; float lx = px - t.o.x, lz = pz - t.o.z;
                            foreach (var q in t.tri)
                            {
                                float d = (q.b.z - q.c.z) * (q.a.x - q.c.x) + (q.c.x - q.b.x) * (q.a.z - q.c.z); if (Mathf.Abs(d) < 1e-9f) continue; float u = ((q.b.z - q.c.z) * (lx - q.c.x) + (q.c.x - q.b.x) * (lz - q.c.z)) / d, w = ((q.c.z - q.a.z) * (lx - q.c.x) + (q.a.x - q.c.x) * (lz - q.c.z)) / d; if (u < -1e-4f || w < -1e-4f || u + w > 1.0001f) continue;
                                sb.Append(string.Format(inv, "  y {0:0.000} class {1} slot {2} tile {3} : ({4:0.00},{5:0.00},{6:0.00}) ({7:0.00},{8:0.00},{9:0.00}) ({10:0.00},{11:0.00},{12:0.00})\n", u * q.a.y + w * q.b.y + (1f - u - w) * q.c.y, q.cls, q.slot, k, q.a.x + t.o.x, q.a.y, q.a.z + t.o.z, q.b.x + t.o.x, q.b.y, q.b.z + t.o.z, q.c.x + t.o.x, q.c.y, q.c.z + t.o.z));
                            }
                        }
                    }
                    File.WriteAllText(Path.Combine(dir, $"at_{tag}.txt"), sb.ToString()); if (dump) File.WriteAllText(Path.Combine(dir, $"at_{tag}_trace.txt"), trace.ToString()); return;
                }
                var rows = new List<McPlace>(); McPlace cur = null; int curE = -1; float curS = 0f; var prev = new short[400]; int done = 0;
                foreach (var (tz, tx, ei, s) in st)
                {
                    if (tz != row) { row = tz; foreach (var k in cache.Keys.ToList()) if ((int)(uint)(k & 0xffffffff) < tz - 2) cache.Remove(k); }
                    if (++done % 20000 == 0) Debug.Log($"[MC] {done} of {st.Count} sections, {built} tiles, {rows.Count} places, {clock.Elapsed.TotalSeconds:0} s");
                    var e = map.edges[ei]; if (!McTwin(map, e, s, scratch, out var tw, out float sTw, out var Q)) continue; if (tw.bridge || tw.index < e.index) continue;   // one of the two reads the pair
                    var P = e.PointAt(s); float D = Vector2.Distance(P, Q); if (D < 2f) continue; var dir2 = (Q - P) / D;
                    LineModel.Extents(e, s, out _, out float eP); LineModel.Extents(tw, sTw, out _, out float tP); float gap = D - eP - tP; if (gap < 0.3f || gap > 24f) continue; pairM += 1f;
                    float yP = e.YAt(s), yQ = tw.YAt(sTw); if (Mathf.Abs(yP - yQ) > 0.8f) continue;
                    float hole = 0f, flush = 0f, lane = 0f, paint = 0f; int open = 0; string why = ""; int n = Mathf.Min(399, Mathf.FloorToInt(D / 0.25f)); short last = 0; float lastX = 0f, lastZ = 0f; int runRaised = 0; var letters = dump ? new StringBuilder() : null; bool wallA = false, wallB = false;
                    // the land is judged against the pavement on both sides of it, as drawn (a carriageway may lean)
                    float yA = yP, yB = yQ; { var pa = P + dir2 * (eP - 0.5f); var ta = At(pa.x, pa.y); if (ta != null && McTopAll(At, pa.x, pa.y, yP - 0.6f, yP + 0.6f, out float ya0, out var t0, out _) && t0.cls == McAsphalt) yA = ya0; pa = P + dir2 * (D - tP + 0.5f); ta = At(pa.x, pa.y); if (ta != null && McTopAll(At, pa.x, pa.y, yQ - 0.6f, yQ + 0.6f, out ya0, out t0, out _) && t0.cls == McAsphalt) yB = ya0; }
                    bool track = CityMeshes.MedianTrackBand(P, dir2, eP, D - tP, out float tr0, out float tr1);   // (the bed of a track along the median is the railway's: no island there)
                    for (int i = 0; i <= n; i++)
                    {
                        float d = i * 0.25f; var p = P + dir2 * d; float plane = Mathf.Lerp(yA, yB, Mathf.Clamp01((d - eP) / gap)); var t = At(p.x, p.y); if (t == null) continue; bool inGap = d > eP + 0.05f && d < D - tP - 0.05f, inLane = d < eP - 0.6f || d > D - tP + 0.6f;
                        bool has = McTopAll(At, p.x, p.y, plane - 2.5f, plane + 1.3f, out float y, out var tri, out var tFrom); float h = y - plane; short kind;   // 1 asphalt, 2 hole, 3 flush land, 4 raised
                        if (has && tri.cls == McAsphalt && h > -1.5f && h < 0.075f) kind = 1; else if (!has || h < -0.18f) kind = 2; else if (tri.cls == McAsphalt) kind = 1; else if (h < 0.075f) kind = 3; else kind = 4;
                        if (letters != null) letters.Append(!has ? '!' : kind == 2 ? (tri.cls == McGrass ? 'v' : 'u') : kind == 1 ? (inGap ? '-' : '.') : kind == 3 ? (tri.cls == McGrass ? 'g' : tri.cls == McBed ? 'b' : tri.cls == McPaved ? 'p' : 'w') : tri.cls == McGrass ? 'G' : tri.cls == McBed ? 'B' : tri.cls == McPaved ? 'P' : tri.cls == McWalk ? 'W' : 'C');
                        bool onBed = track && d > tr0 - 0.3f && d < tr1 + 0.3f; if (inGap && !onBed) { if (kind == 2) hole += 0.25f; if (kind == 3) flush += 0.25f; }
                        if (inLane && kind != 1) lane += 0.25f;
                        if (kind == 4 && tri.cls == McConc) { wallA |= Mathf.Abs(d - eP) < 0.8f; wallB |= Mathf.Abs(d - (D - tP)) < 0.8f; }
                        if (inGap && kind == 1 && has)
                        {
                            var tex = FcTexOf(tri.slot); if (tex.w > 1)
                            {
                                float lx = p.x - tFrom.o.x, lz = p.y - tFrom.o.z, dd = (tri.b.z - tri.c.z) * (tri.a.x - tri.c.x) + (tri.c.x - tri.b.x) * (tri.a.z - tri.c.z), u = ((tri.b.z - tri.c.z) * (lx - tri.c.x) + (tri.c.x - tri.b.x) * (lz - tri.c.z)) / dd, w = ((tri.c.z - tri.a.z) * (lx - tri.c.x) + (tri.a.x - tri.c.x) * (lz - tri.c.z)) / dd;
                                var uv = tri.ua * u + tri.ub * w + tri.uc * (1f - u - w); int px = Mathf.FloorToInt(Mathf.Repeat(uv.x, 1f) * tex.w), pz = Mathf.FloorToInt(Mathf.Repeat(uv.y, 1f) * tex.h);
                                if (tex.cls[Mathf.Clamp(pz, 0, tex.h - 1) * tex.w + Mathf.Clamp(px, 0, tex.w - 1)] != 0) { paint += 0.25f; if (letters != null) letters[letters.Length - 1] = '='; }
                            }
                        }
                        if (i > 0 && inGap && !onBed && (kind == 4) != (last == 4) && !McFace(t, 0.5f * (p.x + lastX), 0.5f * (p.y + lastZ), 0.4f)) open++;
                        last = kind; lastX = p.x; lastZ = p.y; if (kind == 4 && inGap) runRaised++;
                    }
                    if (letters != null) dumpSb.Append(string.Format(inv, "e{0}\t{1:0}\te{2}\t{3:0.0}\t{4:0.0}\tgap {5:0.0}\t{6}\n", ei, s, tw.index, 0.5f * (P.x + Q.x), 0.5f * (P.y + Q.y), gap, letters));
                    if (CityMeshes.MedianFlatFor(map, e, tw, gap)) { flush = 0f; open = 0; }
                    if (wallA && wallB) { hole = flush = 0f; open = 0; }   // (a barrier along both sides: an expressway's own median, no island)   // (a fast road's grass median has no kerb: by the rules, no fault)
                    float bad = hole + flush + lane + paint + open * 0.25f; if (bad < 0.3f) continue;
                    var mid = (P + dir2 * (eP + 0.5f * gap));
                    if (cur == null || curE != ei || s - curS > 12f) { cur = new McPlace { e = ei, s0 = s }; rows.Add(cur); }
                    curE = ei; curS = s; cur.s1 = s; cur.hole += hole; cur.flush += flush; cur.lane += lane; cur.paint += paint; cur.open += open; cur.n++; cur.at += mid; cur.gap += gap;
                }
                if (FcEnv("PSX_KR_RAIL") != null) { var q = FcEnv("PSX_KR_RAIL").Split(','); File.WriteAllText(Path.Combine(dir, "raildump.txt"), CityRail.DumpNear(map, new Vector2(float.Parse(q[0], inv), float.Parse(q[1], inv)), float.Parse(q[2], inv))); }
                foreach (var r in rows) { r.at /= r.n; r.gap /= r.n; }
                if (kc != null) { cache.Clear(); foreach (var (tz, tx) in kcTiles.ToList()) { cache.Clear(); At((tx + 0.5f) * T, (tz + 0.5f) * T); } Debug.Log(kc.Write(dir, tag, part != null ? "_p" + pk : "", built, clock.Elapsed.TotalSeconds)); CityMeshes.KrTrace = null; }
                var tsv = new StringBuilder("score\troad\tcls\tedge\ts0\ts1\tx\tz\tgap\thole_m2\tflush_m2\tonlane_m2\topen_n\tpaint_m2\tlat\tlon\n");
                foreach (var r in rows.OrderByDescending(r => r.Score)) { var e = map.edges[r.e]; tsv.Append(string.Format(inv, "{0:0.0}\t{1}\t{2}\t{3}\t{4:0}\t{5:0}\t{6:0.0}\t{7:0.0}\t{8:0.0}\t{9:0.0}\t{10:0.0}\t{11:0.0}\t{12}\t{13:0.0}\t{14:0.000000}\t{15:0.000000}\n", r.Score, e.name, e.cls, r.e, r.s0, r.s1, r.at.x, r.at.y, r.gap, r.hole, r.flush, r.lane, r.open, r.paint, 35.18456015184093 + r.at.y / 111132.0, -80.81770185962013 + r.at.x / (111320.0 * Math.Cos(35.18456015184093 * Math.PI / 180.0)))); }
                string sfx = part != null ? "_p" + pk : ""; File.WriteAllText(Path.Combine(dir, $"mc_{tag}{sfx}.tsv"), tsv.ToString()); if (dump) { File.WriteAllText(Path.Combine(dir, $"mc_{tag}{sfx}_dump.txt"), dumpSb.ToString()); File.WriteAllText(Path.Combine(dir, $"mc_{tag}{sfx}_trace.txt"), trace.ToString()); CityMeshes.MsTrace = null; }
                var sum = string.Format(inv, "MEDIAN CENSUS {0} {1}\npairs read\t{2:0} m\nplaces\t{3}\nholes m2\t{4:0}\nflush land m2\t{5:0}\nland on lanes m2\t{6:0}\nopen sides\t{7}\npaint in the gap m2\t{8:0}\nplaces of score 5 and more\t{9}\nplaces of score 20 and more\t{10}\ntiles {11}, {12:0} s\n", tag, DateTime.Now.ToString("yyyy-MM-dd HH:mm"), pairM, rows.Count,
                    rows.Sum(r => r.hole), rows.Sum(r => r.flush), rows.Sum(r => r.lane), rows.Sum(r => r.open), rows.Sum(r => r.paint), rows.Count(r => r.Score >= 5f), rows.Count(r => r.Score >= 20f), built, clock.Elapsed.TotalSeconds);
                if (CityMeshes.KerbReturnOn) sum += string.Format(inv, "corner islands {0} ({1:0} m2), blades of land paved {2}, {3} triangles, {4:0.0} s\n", CityMeshes.CiCount, CityMeshes.CiAreaM2, CityMeshes.CiPaved, CityMeshes.CiTris, CityMeshes.CiMs / 1000.0) + string.Format(inv, "swept off the asphalt {0} ({1:0} m2): {2}\n", CityMeshes.CiSwept, CityMeshes.CiSweptM2, string.Join(", ", CityMeshes.CiSweptBy.Select(q => string.Format(inv, "{0} {1} ({2:0.0} m2)", q.Key, q.Value.n, q.Value.m2))));
                if (CityMeshes.ClipAreaOn) sum += string.Format(inv, "ground pieces of 0.05 m2 and more the old area sum lost (holes): {0}, {1:0} m2\n", CityMeshes.ClipAreaKept, CityMeshes.ClipAreaKeptM2);
                if (CityMeshes.MedianSolidOn) sum += string.Format(inv, "solid: islands {0}, their length {1:0} m, asphalt laid over {2:0} m, triangles {3} + {4}, {5:0} ms in all\n", CityMeshes.MsIslands, CityMeshes.MsIslandM, CityMeshes.MsOpenM, CityMeshes.MsSolidTris, CityMeshes.MsSheetTris, CityMeshes.MsMs);
                if (CityMeshes.KerbReturnOn) { File.WriteAllText(Path.Combine(dir, $"sw_{tag}{sfx}.tsv"), swept.ToString()); File.WriteAllLines(Path.Combine(dir, $"la_{tag}{sfx}.tsv"), CityMeshes.MsBesideAt.Select(q => string.Format(inv, "{0}\t{1}\t{2:0.0}\t{3:0.0}", q.e, q.m, q.at.x, q.at.y)).Distinct()); }
                File.WriteAllText(Path.Combine(dir, $"mc_{tag}{sfx}.txt"), sum); Debug.Log(sum); Console.WriteLine(sum);
            }
            catch (Exception e) { Debug.LogError(e.ToString()); Console.WriteLine(e.ToString()); code = 1; }
            finally { UnityEngine.Object.DestroyImmediate(go); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}
