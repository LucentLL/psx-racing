using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing
{
    /// <summary>
    /// WHICH ROAD IS THIS (asphalt-1221, 2026-12-22; the owner: "a little repetitive ... new asphalt would be darker with
    /// fewer damages").
    ///
    /// A city road's own V starts again at every way split (CityMeshes.ChainContinuity keeps only its phase), so the
    /// shader, which had nothing else, laid the same cracks, cuts and paving joints at the same metres of every block of a
    /// street, and could not know one road from the next. Here every asphalt vertex of a standing tile is told, in a colour
    /// of its own: how many repeats of the texture its road has run before this edge (so what the shader draws runs on
    /// through a way split, once), a number for the road (one per chain of edges, the seed of its surface's age), and what
    /// class of road it is. PSXAsphalt.cginc makes of it the road's age (new, middle, old), its paving jobs and its damage.
    ///
    /// No baked tile knows about it and nothing is baked for it: a tile is read once, on a city worker, after it stood
    /// up, and gets four bytes a vertex (<see cref="OwnMesh"/>: as the colours of its own mesh). A vertex without them
    /// (a stage's road, a junction slab, a tile whose numbers are still to come) reads white, and the shader takes the
    /// material's own numbers. The Windows build's HD tier with the road surface on; every other build and tier: nothing.
    /// </summary>
    public static class AsphaltRoads
    {
        const float T = City.CityMeshes.RoadVTile;
        /// <summary>Repeats before a road's count starts again (8 km: the shader keeps its millimetre).</summary>
        public const int Wrap = 672;

        /// <summary>Since load, for the log and the tools: tiles done, triangles laid to a road, and those no road claims.</summary>
        public static int Tiles { get; private set; }
        public static long Matched { get; private set; }
        public static long Unmatched { get; private set; }
        public static double WorstMs { get; private set; }

        /// <summary>
        /// WHERE THE FOUR BYTES GO (GPUCRASH, 12-24). True: into the tile's own road mesh, as its vertex colours, which no road has of its
        /// own (a drivable deck's faces in that mesh do: they keep theirs, <see cref="Own"/>); the renderer draws one mesh as every other. Until PC139 they hung on the renderer as a second mesh (MeshRenderer.
        /// additionalVertexStreams, the one use of it in the game). PC139 froze the card in Charlotte with his older rows on and did not
        /// with them off (sep139: K and H froze, R clean over twelve places), Windows' recorder said "page fault" among the first
        /// opaque draws of the frame's first pass, and this row is the only one that hangs a resource of its own on what every pass draws first.
        /// NOT PROVEN to be the fault: read, not seen. The same bytes reach the shader either way (COLOR), so the picture is the same.
        /// PSX_ASPHALT_OWNMESH=0: the second mesh again.
        /// </summary>
        public static readonly bool OwnMesh = System.Environment.GetEnvironmentVariable("PSX_ASPHALT_OWNMESH") != "0";
        /// <summary>The longest the main thread took to put one tile's numbers in (ms), and tiles let go because they changed meanwhile.</summary>
        public static double WorstPutMs { get; private set; }
        public static int Changed { get; private set; }

        /// <summary>The colours a road mesh came with stay on every face that is no lane (<see cref="Own"/>). PSX_ASPHALT_KEEP=0: written over, as until PC142.</summary>
        public static bool KeepOwn = System.Environment.GetEnvironmentVariable("PSX_ASPHALT_KEEP") != "0";

        static bool wired;

        /// <summary>From AsphaltLook.Push: the tiles that stand get their stream, and every tile after them.</summary>
        internal static void Want(bool on)
        {
            if (on == wired) return;
            wired = on;
            City.CityWorld.TileBuilt -= OnTile;
            if (!on) return;
            City.CityWorld.TileBuilt += OnTile;
            var w = City.CityWorld.Active;
            if (w != null) foreach (Transform t in w.transform) if (t.name.StartsWith("Tile_")) Tile(w, t);
        }

        static void OnTile(City.CityWorld.TileTiming tt)
        {
            var w = City.CityWorld.Active;
            if (w == null) return;
            var t = w.transform.Find("Tile_" + tt.tx + "_" + tt.tz);
            if (t != null) Tile(w, t);
        }

        /// <summary>One submesh of asphalt with lanes, and its half width.</summary>
        struct Sub { public int index; public float halfW; public bool two; }
        /// <summary>An unmarked street is the two-lane texture's paint-free band (columns 15.5 to 120.5 of 256, CityMeshes.LfBand)
        /// laid across the whole road: PSXAsphalt.cginc's ASPH_BAND0 / 1.</summary>
        const float Band0 = 15.5f / 256f, Band1 = 120.5f / 256f;

        /// <summary>The roads of one standing tile (any root CityWorld.Attach stood its meshes under).</summary>
        public static void Tile(City.CityWorld w, Transform tile)
        {
            if (w == null || tile == null || w.Map == null || w.NodeTrims == null) return;
            var roads = tile.Find("Roads");
            if (roads == null || roads.TryGetComponent<AsphaltRoadStream>(out _)) return;
            if (!roads.TryGetComponent<MeshRenderer>(out var mr) || !roads.TryGetComponent<MeshFilter>(out var mf) || mf.sharedMesh == null) return;
            var mesh = mf.sharedMesh;
            if (!mesh.isReadable) return;
            var mats = mr.sharedMaterials;
            var subs = new List<Sub>();
            for (int i = 0; i < mats.Length && i < mesh.subMeshCount; i++)
            {
                var tex = mats[i] != null && mats[i].HasProperty("_MainTex") ? mats[i].mainTexture : null;
                if (tex == null) continue;
                // (12-23: by the ORIGINAL's name, as TextureHD reads it. The two-lane street is the one road texture with an Enhanced
                //  twin, and the twin's own name says nothing here: every two-lane street of PC137 went without its number, so every
                //  block of it began with the same cuts)
                var orig = TextureTier.OriginalOf(tex);
                AsphaltLook.VectorsFor((orig != null ? orig : tex).name, out var lane, out var lane2);
                if (lane.w > 0.5f && lane.z > 0.5f) subs.Add(new Sub { index = i, halfW = lane2.x * 0.5f, two = lane.z > 1.5f && lane.z < 2.5f && lane.x < 0.5f });
            }
            var stream = roads.gameObject.AddComponent<AsphaltRoadStream>();   // (the mark that it is done, or on its way)
            if (subs.Count == 0) return;
            var map = w.Map; var trims = w.NodeTrims;
            var at = w.transform.InverseTransformPoint(roads.position);
            var org = new Vector2(at.x, at.z);
            int n = mesh.vertexCount;
            var data = Mesh.AcquireReadOnlyMeshData(mesh);
            Color32[] col = null; long hit = 0, miss = 0;
            City.CityWorker.Run(() =>
            {
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                var road = Table(map, trims);
                col = Colours(map, road, data[0], subs, org, n, out hit, out miss);
                double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                if (ms > WorstMs) WorstMs = ms;
            }, () =>
            {
                data.Dispose();
                if (col == null || stream == null || mr == null || mf == null) return;
                if (mesh == null || mf.sharedMesh != mesh || mesh.vertexCount != n)
                {
                    if (Changed++ < 5) Debug.LogWarning($"[AsphaltRoads] {tile.name}: its road mesh is another now ({n} vertices read, {(mesh != null ? mesh.vertexCount : 0)} there): no road ages on it");
                    return;
                }
                long p0 = System.Diagnostics.Stopwatch.GetTimestamp();
                if (OwnMesh) mesh.SetColors(col, 0, n, MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
                else HangOn(mr, stream, mesh, col, n);
                WorstPutMs = System.Math.Max(WorstPutMs, (System.Diagnostics.Stopwatch.GetTimestamp() - p0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
                Tiles++; Matched += hit; Unmatched += miss;
                if (Tiles == 1 || Tiles == 50 || Tiles == 400) Debug.Log($"[AsphaltRoads] road ages on {Tiles} tiles ({(OwnMesh ? "in the tile's own mesh" : "in a second stream")}): {Matched} triangles on their roads, {Unmatched} on none, worst tile {WorstMs:0.0} ms on a worker, {WorstPutMs:0.0} ms to put in; {Changed} changed meanwhile");
            });
        }

        /// <summary>The way until PC139 (<see cref="OwnMesh"/> off): a second mesh that holds the colours alone, on the renderer.</summary>
        static void HangOn(MeshRenderer mr, AsphaltRoadStream stream, Mesh mesh, Color32[] col, int n)
        {
            var m = new Mesh { name = "road ages", hideFlags = HideFlags.DontSave };
            m.SetVertexBufferParams(n, new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4));
            m.SetVertexBufferData(col, 0, 0, n, 0, MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers);
            m.bounds = mesh.bounds;
            stream.mesh = m;
            mr.additionalVertexStreams = m;
        }

        // ------------------------------------------------------------------
        //  the roads
        // ------------------------------------------------------------------
        sealed class Roads
        {
            public City.CityMap map;
            public double[] at0;     // metres its chain has run at s = 0 (then vDir each way)
            public byte[] id, cls;   // 1..255; 0 freeway, 1 main street, 2 side street, 3 ramp
        }
        static Roads made;
        static readonly object gate = new object();

        static Roads Table(City.CityMap map, City.CityMeshes.Trims trims)
        {
            lock (gate)
            {
                if (made == null || made.map != map) made = Build(map, trims);
                return made;
            }
        }

        /// <summary>Tools: what the shader is told of an edge at arc position s: the metres its road has run there, its number, its class.</summary>
        public static void Where(City.CityMap map, City.CityMeshes.Trims trims, int edge, float s, out double metres, out int number, out int cls)
        {
            var r = Table(map, trims);
            double wrap = Wrap * (double)T;
            metres = r.at0[edge] + map.edges[edge].vDir * (double)s; metres -= System.Math.Floor(metres / wrap) * wrap;
            number = r.id[edge]; cls = r.cls[edge];
        }

        /// <summary>The chains as CityMeshes.ChainContinuity walks them (the same head, the same way round: V's phase is
        /// theirs), with the metres kept that it folds into one repeat; and a ramp counted on from the road it leaves or
        /// joins, so that the two are one paving job where they touch.</summary>
        static Roads Build(City.CityMap map, City.CityMeshes.Trims t)
        {
            int ne = map.edges.Length;
            var r = new Roads { map = map, at0 = new double[ne], id = new byte[ne], cls = new byte[ne] };
            var seen = new bool[ne];
            var chain = new List<int>(64); var fwds = new List<bool>(64);
            var ramps = new List<int[]>();   // the ramps of each chain, in its order
            var runs = new List<Run>();
            int Partner(City.CityMap.Edge e, int node)
            {
                if (t.mitre == null || !t.mitre[node]) return -1;
                int o = t.throughA[node] == e.index ? t.throughB[node] : t.throughB[node] == e.index ? t.throughA[node] : -1;
                if (o < 0 || o == e.index || map.edges[o].a == map.edges[o].b) return -1;
                return o;
            }
            bool Lower(Vector2 p, Vector2 q) => p.x < q.x || (p.x == q.x && p.y < q.y);
            Vector2 End(int ei, bool first) { var e = map.edges[ei]; return first ? e.pts[0] : e.pts[e.pts.Length - 1]; }
            for (int i = 0; i < ne; i++)
            {
                var e0 = map.edges[i];
                r.cls[i] = (byte)(e0.link ? 3 : e0.cls >= 4 ? 0 : e0.cls >= 2 ? 1 : 2);
                r.id[i] = IdOf(e0.hasAgeSeed ? e0.ageSeed : e0.pts[0]);
                if (seen[i] || e0.a == e0.b) continue;
                int cur = i, entry = e0.a, guard = 0;
                bool ring = false;
                for (;;)
                {
                    int p = Partner(map.edges[cur], entry);
                    if (p == i) { ring = true; break; }
                    if (p < 0 || seen[p] || ++guard > ne) break;
                    var pe = map.edges[p];
                    entry = pe.a == entry ? pe.b : pe.a;
                    cur = p;
                }
                if (ring) { cur = i; entry = e0.a; }
                chain.Clear(); fwds.Clear();
                guard = 0;
                while (cur >= 0 && !seen[cur] && ++guard <= ne)
                {
                    var e = map.edges[cur];
                    seen[cur] = true;
                    bool fwd = entry == e.a;
                    chain.Add(cur); fwds.Add(fwd);
                    int exit = fwd ? e.b : e.a;
                    cur = Partner(e, exit);
                    entry = exit;
                }
                int n = chain.Count;
                if (ring)
                {
                    int best = 0;
                    for (int k = 1; k < n; k++) if (Lower(End(chain[k], fwds[k]), End(chain[best], fwds[best]))) best = k;
                    if (best > 0)
                    {
                        var c2 = new List<int>(n); var f2 = new List<bool>(n);
                        for (int k = 0; k < n; k++) { c2.Add(chain[(best + k) % n]); f2.Add(fwds[(best + k) % n]); }
                        chain.Clear(); chain.AddRange(c2); fwds.Clear(); fwds.AddRange(f2);
                    }
                }
                else if (Lower(End(chain[n - 1], !fwds[n - 1]), End(chain[0], fwds[0])))
                {
                    chain.Reverse(); fwds.Reverse();
                    for (int k = 0; k < n; k++) fwds[k] = !fwds[k];
                }
                double acc = 0;
                for (int k = 0; k < n; k++)
                {
                    var e = map.edges[chain[k]];
                    r.at0[chain[k]] = fwds[k] ? acc : acc + e.length;
                    acc += e.length;
                }
                {
                    var h = map.edges[chain[0]]; var q = map.edges[chain[n - 1]];
                    runs.Add(new Run { edges = chain.ToArray(), len = acc, head = fwds[0] ? h.a : h.b, tail = fwds[n - 1] ? q.b : q.a });
                }
                var links = chain.FindAll(c => map.edges[c].link);
                if (links.Count > 0) ramps.Add(links.ToArray());
            }
            Lay(r, runs);
            // the first of a ramp's pieces that leaves or joins a road says for all of them (a piece of its own number would
            // begin a new paving in the middle of the ramp)
            if (t.branchA != null)
                foreach (var ramp in ramps)
                    foreach (int i in ramp)
                    {
                        var e = map.edges[i];
                        int ha = t.branchA[i], hb = t.branchB[i], h = ha >= 0 && !map.edges[ha].link ? ha : hb >= 0 && !map.edges[hb].link ? hb : -1;
                        if (h < 0) continue;
                        int node = h == ha ? e.a : e.b;
                        var H = map.edges[h];
                        double want = r.at0[h] + H.vDir * (H.a == node ? 0f : H.length), have = r.at0[i] + e.vDir * (e.a == node ? 0f : e.length);
                        double by = System.Math.Round((want - have) / T) * T;
                        foreach (int k in ramp) { r.at0[k] += by; r.id[k] = r.id[h]; r.cls[k] = r.cls[h]; }
                        break;
                    }
            return r;
        }

        sealed class Run { public int[] edges; public double len, at; public int head, tail; public bool laid; }

        /// <summary>One road's chains laid end to end (12-23). A chain ends at every junction that is no plain way through, and
        /// each began to count at nought: the blocks of one street, which have one number, had the same cracks at the same
        /// metres. Now a chain counts on from the one it meets (its V moved by whole repeats, so nothing shifts on the road:
        /// the metres jump by up to half a repeat inside the junction), or, where two meet head to head, from past the road's
        /// end so far. So the road keeps its age through the junction too, and no two blocks of it are alike.</summary>
        static void Lay(Roads r, List<Run> runs)
        {
            var at = new Dictionary<int, List<int>>();
            void Put(int node, int k) { if (!at.TryGetValue(node, out var l)) at[node] = l = new List<int>(4); if (!l.Contains(k)) l.Add(k); }
            for (int k = 0; k < runs.Count; k++) { Put(runs[k].head, k); Put(runs[k].tail, k); }
            byte Id(Run u, bool head) => r.id[head ? u.edges[0] : u.edges[u.edges.Length - 1]];
            var group = new List<Run>(); var todo = new Queue<Run>();
            foreach (var first in runs)
            {
                if (first.laid) continue;
                group.Clear(); group.Add(first); first.laid = true; todo.Enqueue(first);
                double lo = 0, hi = first.len;
                bool Free(double a, double b) { foreach (var g in group) if (a < g.at + g.len - 1.0 && b > g.at + 1.0) return false; return true; }
                while (todo.Count > 0)
                {
                    var u = todo.Dequeue();
                    for (int end = 0; end < 2; end++)
                    {
                        bool uh = end == 0;
                        foreach (int k in at[uh ? u.head : u.tail])
                        {
                            var o = runs[k];
                            if (o.laid) continue;
                            bool oh = o.head == (uh ? u.head : u.tail);
                            if (Id(o, oh) != Id(u, uh)) continue;
                            double a = uh ? u.at - o.len : u.at + u.len;
                            if (oh == uh || !Free(a, a + o.len)) a = hi;
                            o.at = a; o.laid = true; lo = System.Math.Min(lo, a); hi = System.Math.Max(hi, a + o.len);
                            group.Add(o); todo.Enqueue(o);
                        }
                    }
                }
                foreach (var g in group)
                {
                    double by = System.Math.Round((g.at - lo) / T) * T;
                    if (by != 0) foreach (int e in g.edges) r.at0[e] += by;
                }
            }
        }

        static byte IdOf(Vector2 seed)
        {
            unchecked
            {
                uint h = (uint)((int)(seed.x * 100f) * (int)0x9e3779b1) ^ (uint)((int)(seed.y * 100f) * 0x6a09e667);
                h ^= h >> 15; h *= 0x2c1b3c6d; h ^= h >> 12; h *= 0x297a2d39; h ^= h >> 15;
                return (byte)(1 + h % 255u);
            }
        }

        // ------------------------------------------------------------------
        //  the vertices
        // ------------------------------------------------------------------
        /// <summary>What the mesh has, white where a road's number may come (12-25, the owner's picture of 7 LEVELS: every ceiling, wall and floor of a
        /// drivable deck striped yellow and black). A tile with such a deck carries its faces in the roads' mesh (the slot DeckFloor), and
        /// PSX/DeckRoom reads from their colours what each face is; they were written white here with everything else, and white read as the
        /// hazard bar. The numbers go on the lanes' own triangles alone, whichever way they reach the card.</summary>
        static Color32[] Own(Mesh.MeshData d, List<Sub> subs, int n)
        {
            var col = new Color32[n];
            var white = new Color32(255, 255, 255, 255);
            if (!KeepOwn || !d.HasVertexAttribute(VertexAttribute.Color)) { for (int i = 0; i < n; i++) col[i] = white; return col; }
            using (var had = new NativeArray<Color32>(n, Allocator.Persistent, NativeArrayOptions.UninitializedMemory)) { d.GetColors(had); had.CopyTo(col); }
            foreach (var sb in subs)
            {
                int ni = d.GetSubMesh(sb.index).indexCount;
                if (ni < 3) continue;
                using var ix = new NativeArray<int>(ni, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
                d.GetIndices(ix, sb.index);
                for (int k = 0; k < ni; k++) col[ix[k]] = white;
            }
            return col;
        }

        static Color32[] Colours(City.CityMap map, Roads road, Mesh.MeshData d, List<Sub> subs, Vector2 org, int n, out long hit, out long miss)
        {
            hit = miss = 0;
            var col = Own(d, subs, n);
            var white = new Color32(255, 255, 255, 255);
            using var pos = new NativeArray<Vector3>(n, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            using var uv = new NativeArray<Vector2>(n, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            d.GetVertices(pos); d.GetUVs(0, uv);
            var near = new HashSet<int>();
            foreach (var sb in subs)
            {
                int ni = d.GetSubMesh(sb.index).indexCount;
                if (ni < 3) continue;
                using var ix = new NativeArray<int>(ni, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
                d.GetIndices(ix, sb.index);
                int last = -1;
                for (int k = 0; k + 2 < ni; k += 3)
                {
                    int a = ix[k], b = ix[k + 1], c = ix[k + 2];
                    // the second triangle of a quad is its first's
                    var had = col[a].a < 128 ? col[a] : col[b].a < 128 ? col[b] : col[c].a < 128 ? col[c] : white;
                    if (had.a < 128) { col[a] = col[b] = col[c] = had; hit++; continue; }
                    Vector3 pa = pos[a], pb = pos[b], pc = pos[c];
                    var m = new Vector2((pa.x + pb.x + pc.x) / 3f + org.x, (pa.z + pb.z + pc.z) / 3f + org.y);
                    float v = (uv[a].y + uv[b].y + uv[c].y) / 3f;
                    // the way V grows here (plan), to tell a road from the one it crosses
                    Vector2 e1 = new Vector2(pb.x - pa.x, pb.z - pa.z), e2 = new Vector2(pc.x - pa.x, pc.z - pa.z);
                    float v1 = uv[b].y - uv[a].y, v2 = uv[c].y - uv[a].y, u1 = uv[b].x - uv[a].x, u2 = uv[c].x - uv[a].x;
                    float det = e1.x * e2.y - e1.y * e2.x;
                    Vector2 g = Mathf.Abs(det) > 1e-7f ? new Vector2((v1 * e2.y - v2 * e1.y) / det, (v2 * e1.x - v1 * e2.x) / det) : Vector2.zero;
                    float best = float.MaxValue; int be = -1; double bt = 0;
                    if (last >= 0 && Try(map, road, last, m, v, g, sb.halfW, out float s0, out double t0) && s0 < 0.6f) { best = s0; be = last; bt = t0; }
                    if (be < 0)
                    {
                        near.Clear();
                        var rr = new Vector2(sb.halfW + 8f, sb.halfW + 8f);
                        map.EdgeSegsNear(m - rr, m + rr, near);
                        int prev = -1;
                        foreach (int packed in near)
                        {
                            int ei = packed >> 12;
                            if (ei == prev) continue;
                            prev = ei;
                            if (Try(map, road, ei, m, v, g, sb.halfW, out float sc, out double tt) && sc < best) { best = sc; be = ei; bt = tt; }
                        }
                    }
                    if (be < 0) { miss++; continue; }
                    last = be;
                    int rep = (int)System.Math.Round(bt / T - v) % Wrap; if (rep < 0) rep += Wrap;
                    col[a] = col[b] = col[c] = new Color32((byte)(rep & 255), (byte)((rep >> 8) | (road.cls[be] << 4)), road.id[be], sb.two ? Wide(map, be, pos, uv, a, b, c, org) : (byte)0);
                    hit++;
                }
            }
            return col;
        }

        /// <summary>The width of an unmarked street's road in tenths of a metre, 0 for a triangle that is not that band across the
        /// whole road (12-23: half of the two-lane pavement. Its lane's width of texels lay across 8 to 12 m, so a cut 2 m wide
        /// was drawn 5 m wide and the two lanes had one pair of wheel paths between them).</summary>
        static byte Wide(City.CityMap map, int ei, NativeArray<Vector3> pos, NativeArray<Vector2> uv, int a, int b, int c, Vector2 org)
        {
            int lo = uv[b].x < uv[a].x ? b : a, hi = uv[b].x > uv[a].x ? b : a;
            if (uv[c].x < uv[lo].x) lo = c;
            if (uv[c].x > uv[hi].x) hi = c;
            if (Mathf.Abs(uv[lo].x - Band0) > 0.002f || Mathf.Abs(uv[hi].x - Band1) > 0.002f) return 0;
            float l = Side(map, ei, new Vector2(pos[lo].x, pos[lo].z) + org), h = Side(map, ei, new Vector2(pos[hi].x, pos[hi].z) + org), w = Mathf.Abs(h - l);
            // (a strip of a marked road wears the same band: it is narrow, or lies to one side)
            if (w < 4.2f || w > 12.7f || Mathf.Abs(h + l) * 0.5f > 0.15f * w + 0.3f) return 0;
            return (byte)Mathf.RoundToInt(w * 10f);
        }

        /// <summary>Metres to the left (-) or right (+) of an edge's line.</summary>
        static float Side(City.CityMap map, int ei, Vector2 p)
        {
            var P = map.edges[ei].pts;
            float d2 = float.MaxValue, side = 0f;
            for (int i = 0; i + 1 < P.Length; i++)
            {
                Vector2 a = P[i], ab = P[i + 1] - a, ap = p - a;
                float L2 = ab.sqrMagnitude;
                if (L2 < 1e-8f) continue;
                float q = (ab * Mathf.Clamp01(Vector2.Dot(ap, ab) / L2) - ap).sqrMagnitude;
                if (q < d2) { d2 = q; side = (ab.y * ap.x - ab.x * ap.y) / Mathf.Sqrt(L2); }
            }
            return side;
        }

        /// <summary>How well a piece of road at <paramref name="m"/> with texture V <paramref name="v"/>, V growing along
        /// <paramref name="g"/>, fits an edge: metres outside its pavement, and more for a V whose phase is not that
        /// edge's; false: it is not this one. <paramref name="total"/>: the metres its chain has run there.</summary>
        static bool Try(City.CityMap map, Roads road, int ei, Vector2 m, float v, Vector2 g, float halfW, out float score, out double total)
        {
            score = 0f; total = 0;
            var e = map.edges[ei];
            var P = e.pts;
            float d2 = float.MaxValue, s = 0f; Vector2 dir = Vector2.right;
            for (int i = 0; i + 1 < P.Length; i++)
            {
                Vector2 a = P[i], ab = P[i + 1] - a;
                float L2 = ab.sqrMagnitude;
                if (L2 < 1e-8f) continue;
                float t = Mathf.Clamp01(Vector2.Dot(m - a, ab) / L2);
                float q = (a + ab * t - m).sqrMagnitude;
                if (q < d2) { d2 = q; float L = Mathf.Sqrt(L2); s = e.s[i] + L * t; dir = ab / L; }
            }
            float lat = Mathf.Sqrt(d2);
            if (lat > halfW + 8f) return false;
            float gl = g.magnitude;
            if (gl > 1e-4f && Vector2.Dot(g / gl, dir) * e.vDir < 0.8f) score += 3f;
            total = road.at0[ei] + e.vDir * (double)s;
            double f = total / T - v;
            score += Mathf.Max(0f, lat - halfW) + Mathf.Abs((float)(f - System.Math.Round(f))) * 12f + Mathf.Abs(City.RoadProfiles.All[e.profile].Width * 0.5f - halfW) * 0.8f;
            return true;
        }
    }

    /// <summary>The mark that a tile's roads have been read; with the second stream (AsphaltRoads.OwnMesh off) its mesh too, which goes with the tile.</summary>
    [DisallowMultipleComponent]
    public sealed class AsphaltRoadStream : MonoBehaviour
    {
        [System.NonSerialized] public Mesh mesh;
        void OnDestroy()
        {
            if (mesh == null) return;
            if (Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh);
            mesh = null;
        }
    }
}
