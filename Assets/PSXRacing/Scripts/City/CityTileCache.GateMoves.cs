using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// (MEDIANS-1222, the owner's slide 21 of PC136: crossing gates "in the middle of the roads in some places") THE BAKED TILES' GATES
    /// MOVED TO WHERE THEY BELONG, AT RUN TIME. A crossing's gate, lights and crossbuck are drawn into its tile's rail mesh; tiles baked
    /// without PSX_CITY_RXRCLEAR hold them at PC136's places. <see cref="CityRailGateMoves.D"/> (made by the editor tool
    /// CityRefSpots.RunGateCensus from the same map) lists each one that stands wrong and where the rule of CityRail.GateClear.cs
    /// stands it. As a tile is read (its worker thread), the vertices of that one mast in the signs' submesh are carried over: no new
    /// mesh, no new draw call, nothing on the main thread. A tile baked with the new rule holds no mast at the old place: nothing to do.
    /// PSX_RXR_MOVES=0: the tiles as baked.
    /// </summary>
    public static partial class CityTileCache
    {
        public static bool GateMovesOn = System.Environment.GetEnvironmentVariable("PSX_RXR_MOVES") != "0";
        /// <summary>Gates moved / taken out since the start (tools, the log).</summary>
        public static int GatesMoved;
        const int GateRailMesh = 13, GateRoadMesh = 1, GateSignSub = 2, GateCols = 6, MarkCols = 11;
        const float GateReachM = 1.4f;
        static Dictionary<long, List<int>> gateAt, markAt;
        static readonly object gateLock = new object();

        static long GateTile(float x, float z) => ((long)Mathf.FloorToInt(x / CityMeshes.TileSize) << 32) ^ (uint)Mathf.FloorToInt(z / CityMeshes.TileSize);

        static void MoveGates(Decoded d)
        {
            if (!GateMovesOn || d.tm == null) return;
            try { MoveGatesCore(d); }
            catch (System.Exception e) { lock (gateLock) if (gateError == null) gateError = e.GetType().Name + ": " + e.Message; }   // the tile stays as baked
        }
        /// <summary>The first thing that went wrong, for the log (null: nothing).</summary>
        public static string gateError;

        static void MoveGatesCore(Decoded d)
        {
            var ma = d.meshes[GateRailMesh]; var D = CityRailGateMoves.D;
            if (ma == null || ma.subs <= GateSignSub || ma.uvDim[0] != 2) return;
            lock (gateLock)
                if (gateAt == null)
                {
                    var g = new Dictionary<long, List<int>>();
                    for (int i = 0; i + GateCols <= D.Length; i += GateCols)
                    {
                        long k = GateTile(D[i], D[i + 1]); if (!g.TryGetValue(k, out var l)) g[k] = l = new List<int>(2);
                        l.Add(i);
                    }
                    var M = CityRailGateMoves.M; markAt = new Dictionary<long, List<int>>();
                    for (int i = 0; i + MarkCols <= M.Length; i += MarkCols)
                    {
                        long k = GateTile(M[i], M[i + 1]); if (!markAt.TryGetValue(k, out var l)) markAt[k] = l = new List<int>(4);
                        l.Add(i);
                    }
                    gateAt = g;
                }
            var o = d.tm.origin;
            var uv = (Vector2[])ma.uv[0]; int[] ix = ma.idx[GateSignSub]; int nIx = ma.idxN[GateSignSub];
            long here = GateTile(o.x + CityMeshes.TileSize * 0.5f, o.z + CityMeshes.TileSize * 0.5f);
            if (!gateAt.TryGetValue(here, out var mine)) { if (markAt.ContainsKey(here)) MoveMarks(d, ma, uv, ix, nIx, o); return; }
            var grow = ma.bounds;
            // every gate of the tile found first, then moved: one gate's new place may lie beside another's old one
            var jobs = new List<(List<int> verts, int row)>(mine.Count);
            foreach (int i in mine)
            {
                float ox = D[i] - o.x, oz = D[i + 1] - o.z; bool foot = false;
                var seen = new HashSet<int>(); var vs = new List<int>(400);
                for (int q = 0; q < nIx; q++)
                {
                    int v = ix[q]; if (v < 0 || v >= ma.n) continue;
                    float dx = ma.v[v].x - ox, dz = ma.v[v].z - oz; if (dx * dx + dz * dz > GateReachM * GateReachM || !seen.Add(v)) continue;
                    if (CityRail.IsPaintUv(uv[v])) continue;      // the stop line beside it stays
                    vs.Add(v);
                    if (Mathf.Abs(dx * dx + dz * dz - 0.08f) < 0.004f) foot = true;      // the base's corner, 0.2 m either way: this gate IS here
                }
                if (foot) jobs.Add((vs, i));
            }
            // the prop kit's gate, where the bake put a socket instead of the drawn one
            var props = d.tm.props;
            for (int k = 0; k < props.Count; k++)
            {
                if (props[k].kind != CityPropKit.RxrGate) continue;
                foreach (int i in mine)
                {
                    var pl = props[k]; float dx = pl.pos.x - (D[i] - o.x), dz = pl.pos.z - (D[i + 1] - o.z); if (dx * dx + dz * dz > 0.04f) continue;
                    if (float.IsNaN(D[i + 2])) { props.RemoveAt(k--); GatesMoved++; break; }
                    pl.pos = new Vector3(D[i + 2] - o.x, pl.pos.y + D[i + 4], D[i + 3] - o.z); pl.yaw -= D[i + 5] * Mathf.Rad2Deg; props[k] = pl; GatesMoved++;
                    break;
                }
            }
            MoveMarks(d, ma, uv, ix, nIx, o);
            foreach (var (vs, i) in jobs)
            {
                float ox = D[i] - o.x, oz = D[i + 1] - o.z, nx = D[i + 2] - o.x, nz = D[i + 3] - o.z, dy = D[i + 4], yaw = D[i + 5];
                float c = Mathf.Cos(yaw), s = Mathf.Sin(yaw); bool drop = float.IsNaN(D[i + 2]);
                foreach (int v in vs)
                {
                    var p = ma.v[v];
                    if (drop) { ma.v[v] = new Vector3(ox, p.y - 1000f, oz); continue; }
                    float dx = p.x - ox, dz = p.z - oz;
                    p = new Vector3(nx + dx * c - dz * s, p.y + dy, nz + dx * s + dz * c); ma.v[v] = p; grow.Encapsulate(p);
                    if (ma.nrm != null) { var n = ma.nrm[v]; ma.nrm[v] = new Vector3(n.x * c - n.z * s, n.y, n.x * s + n.z * c); }
                }
                System.Threading.Interlocked.Increment(ref GatesMoved);
            }
            ma.bounds = grow;
        }

        /// <summary>The stop lines and RXR markings of those crossings, carried across onto the lanes they are for (PC136 laid them half the
        /// nominal width either side of the mapped line: beside the lanes wherever the road is laid to one side of it), each vertex at its
        /// height over the road drawn there.</summary>
        static void MoveMarks(Decoded d, MeshArrays ma, Vector2[] uv, int[] ix, int nIx, Vector3 o)
        {
            if (!markAt.TryGetValue(GateTile(o.x + CityMeshes.TileSize * 0.5f, o.z + CityMeshes.TileSize * 0.5f), out var mine)) return;
            var M = CityRailGateMoves.M; var jobs = new List<(int v, Vector3 to)>(256); float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue; var seen = new HashSet<int>();
            foreach (int i in mine)
            {
                var c = new Vector2(M[i] - o.x, M[i + 1] - o.z); var f = new Vector2(Mathf.Sin(M[i + 2]), Mathf.Cos(M[i + 2])); var r = new Vector2(f.y, -f.x); float ha = M[i + 3], hl = M[i + 4];
                bool drop = float.IsNaN(M[i + 5]); var c2 = new Vector2(M[i + 5] - o.x, M[i + 6] - o.z); var f2 = new Vector2(Mathf.Sin(M[i + 7]), Mathf.Cos(M[i + 7])); var r2 = new Vector2(f2.y, -f2.x); float k = M[i + 8], up = M[i + 9];
                seen.Clear();
                for (int q = 0; q < nIx; q++)
                {
                    int v = ix[q]; if (v < 0 || v >= ma.n) continue; var p = new Vector2(ma.v[v].x, ma.v[v].z) - c; float a = Vector2.Dot(p, r), b = Vector2.Dot(p, f);
                    if (Mathf.Abs(a) > ha + 0.25f || Mathf.Abs(b) > hl + 0.03f || !CityRail.IsPaintUv(uv[v]) || !seen.Add(v)) continue;
                    if (drop) { jobs.Add((v, new Vector3(c.x, ma.v[v].y - 1000f, c.y))); continue; }
                    var t = c2 + r2 * (a * k) + f2 * b; jobs.Add((v, new Vector3(t.x, ma.v[v].y + up, t.y)));
                    x0 = Mathf.Min(x0, t.x); x1 = Mathf.Max(x1, t.x); z0 = Mathf.Min(z0, t.y); z1 = Mathf.Max(z1, t.y);
                }
            }
            if (jobs.Count == 0) return;
            // the road under the new places
            var rm = d.meshes[GateRoadMesh]; var tri = new List<Vector3>(512);
            if (rm != null && d.tm.roadSlots != null)
                for (int s = 0; s < rm.subs && s < d.tm.roadSlots.Length; s++)
                {
                    if (!CityMeshes.RoadSlot((int)d.tm.roadSlots[s], out _, out _)) continue;
                    var ri = rm.idx[s]; int rn = rm.idxN[s];
                    for (int q = 0; q + 2 < rn; q += 3)
                    {
                        Vector3 a = rm.v[ri[q]], b = rm.v[ri[q + 1]], c = rm.v[ri[q + 2]];
                        if ((a.x < x0 && b.x < x0 && c.x < x0) || (a.x > x1 && b.x > x1 && c.x > x1) || (a.z < z0 && b.z < z0 && c.z < z0) || (a.z > z1 && b.z > z1 && c.z > z1)) continue;
                        tri.Add(a); tri.Add(b); tri.Add(c);
                    }
                }
            foreach (var (v, to) in jobs)
            {
                float best = float.NaN;
                for (int q = 0; q + 2 < tri.Count; q += 3)
                {
                    Vector3 a = tri[q], b = tri[q + 1], c = tri[q + 2]; float dd = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z); if (Mathf.Abs(dd) < 1e-7f) continue;
                    float u = ((b.z - c.z) * (to.x - c.x) + (c.x - b.x) * (to.z - c.z)) / dd, w = ((c.z - a.z) * (to.x - c.x) + (a.x - c.x) * (to.z - c.z)) / dd; if (u < -1e-4f || w < -1e-4f || u + w > 1.0001f) continue;
                    float y = u * a.y + w * b.y + (1f - u - w) * c.y; if (Mathf.Abs(y - to.y) < 0.6f && (float.IsNaN(best) || y > best)) best = y;
                }
                ma.v[v] = new Vector3(to.x, float.IsNaN(best) ? to.y : best + CityRail.PaintUpM, to.z);
            }
        }
    }

    public static partial class CityRail
    {
        /// <summary>Is a vertex of the signs' submesh road paint (a stop line, an RXR marking), by its place in the atlas? (CityTileCache.GateMoves)</summary>
        public static bool IsPaintUvForTools(Vector2 uv) => IsPaintUv(uv);
        internal static bool IsPaintUv(Vector2 uv) => uv.x >= UvWhite.xMin - 1e-4f && uv.x <= UvWhite.xMax + 1e-4f && uv.y >= UvWhite.yMin - 1e-4f && uv.y <= UvWhite.yMax + 1e-4f;
    }
}
