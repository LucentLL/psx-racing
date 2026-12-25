using System.Buffers;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing
{
    /// <summary>
    /// ROAD JOINTS WITHOUT WALLS (perf4-1225, 12-25; found by GROUND, told by the coordinator). Wherever two sheets of a road
    /// meet - a junction's and a street's, one tile's and the next one's - each is closed by an upright face under the asphalt,
    /// 1 to 25 cm deep (CityMeshes.Skirts, CityMeshes.RoadSlab: so that no eye looks through the crack). In the collider those
    /// faces stand across the lanes, a millimetre under the road and facing the oncoming cars: a car that sinks a hair into the
    /// road meets a wall.
    ///
    /// On: once a tile and the tiles round it stand, a worker looks for the upright faces of its road that lie between level road
    /// on both sides (<see cref="Buried"/>), copies its road's places and triangles with those faces folded to a point (the list
    /// keeps its length, so every other triangle keeps its number) and cooks the copy; then the road's collider takes it. The
    /// drawn mesh, the tile files and the bake are not touched, and nothing here lies in Scripts/City. Off: nothing is read,
    /// nothing is made, the collider is the one the city gave the tile.
    ///
    /// Never a triangle a wheel can stand on: only upright ones go. PSX_ROADJOINTS=1 / 0, LAB "roadjoints".
    /// </summary>
    public static class CityRoadJoints
    {
        /// <summary>What it is when nobody says otherwise, and the default of its LAB row.</summary>
        public static readonly bool Standard = false;
        public static bool On = Pick("PSX_ROADJOINTS", Standard);

        static bool Pick(string name, bool standard)
        {
            string e = System.Environment.GetEnvironmentVariable(name);
            return e == "1" || e != "0" && standard;
        }

        // ---- what it cost, since the program began ----------------------------------------------------------------------
        /// <summary>Tiles whose road collider took a copy; faces folded; tiles looked at that had none.</summary>
        public static int Tiles { get; private set; }
        public static int Faces { get; private set; }
        public static int Without { get; private set; }
        /// <summary>The main thread's share: all of it, one tile's most, one frame's most, ms; and the workers'.</summary>
        public static double MainMs { get; private set; }
        public static double WorstMainMs { get; private set; }
        public static double WorstFrameMs { get; private set; }
        public static double WorkerMs { get; private set; }
        /// <summary>The copies' places and triangle lists that are held now, bytes (the drawn mesh holds its own beside them).</summary>
        public static long Bytes { get; internal set; }
        /// <summary>Tiles with a worker now, and tiles that wait for their neighbours.</summary>
        public static int Pending { get; private set; }
        public static int Waiting => waiting.Count;
        public static string Summary => $"{Tiles} tiles, {Faces} upright faces out of their road colliders, {Without} tiles without one, {Waiting} wait for a neighbour; main thread {MainMs / System.Math.Max(1, Tiles + Without):0.000} ms a tile, {WorstMainMs:0.000} at most, {WorstFrameMs:0.000} in one frame; worker {WorkerMs / System.Math.Max(1, Tiles + Without):0.0} ms a tile; {Bytes / 1048576.0:0.0} MB held";
        static readonly double ToMs = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        static long Now => System.Diagnostics.Stopwatch.GetTimestamp();

        // ---- the tiles that stand -----------------------------------------------------------------------------------------
        sealed class Stood
        {
            public int tx, tz;
            public Transform root;
            public MeshCollider collider;   // of its "Roads"; null: a tile without a road
            public Mesh drawn;
            public float at;                // when it stood
            public Vector3 org;
            public bool done;
            public double mainMs, workerMs;
        }
        static readonly Dictionary<long, Stood> stood = new Dictionary<long, Stood>();
        static readonly List<long> waiting = new List<long>();
        static City.CityWorld world;
        static int turn;
        static float sortedAt, px, pz;
        static readonly System.Comparison<long> Nearer = (a, b) => Far(a).CompareTo(Far(b));
        static float Far(long k) { float x = (int)(k >> 24) - px, z = (int)((k << 40) >> 40) - pz; return x * x + z * z; }
        /// <summary>A tile is read this long after the last of its neighbours stood: by then the road ages are written into the
        /// drawn meshes (AsphaltRoads), and nobody writes into a mesh that a worker reads.</summary>
        const float SettleS = 0.5f;
        static long Key(int tx, int tz) => ((long)tx << 24) ^ (tz & 0xFFFFFF);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Wire()
        {
            stood.Clear(); waiting.Clear(); world = null;
            City.CityWorld.TileBuilt -= OnTile;
            City.CityWorld.TileBuilt += OnTile;
        }

        static void OnTile(City.CityWorld.TileTiming tt)
        {
            if (!On || tt.treeFrame || !Application.isPlaying || !City.CityWorker.Threaded) return;   // (one thread: never a tile's cooking in a frame)
            var w = City.CityWorld.Active;
            if (w == null) return;
            long t0 = Now;
            Follow(w);
            // it is the last one that came in
            string name = "Tile_" + tt.tx + "_" + tt.tz; Transform t = null;
            for (int i = w.transform.childCount - 1, k = 0; i >= 0 && k < 3 && t == null; i--, k++) { var c = w.transform.GetChild(i); if (c.name == name) t = c; }
            if (t == null) t = w.transform.Find(name);
            double ms = 0;
            if (t != null) { var s = Note(w, t, tt.tx, tt.tz); s.mainMs = ms = (Now - t0) * ToMs; }
            Frame(ms);
        }

        static void Follow(City.CityWorld w)
        {
            if (world == w) return;
            world = w; stood.Clear(); waiting.Clear();
            if (!w.TryGetComponent<CityRoadJointClock>(out _)) w.gameObject.AddComponent<CityRoadJointClock>();
        }

        static Stood Note(City.CityWorld w, Transform t, int tx, int tz)
        {
            var s = new Stood { tx = tx, tz = tz, root = t, at = Time.realtimeSinceStartup };
            var roads = t.Find("Roads");
            if (roads != null && roads.TryGetComponent(out s.collider)) { s.drawn = s.collider.sharedMesh; s.org = w.transform.InverseTransformPoint(roads.position); }
            long k = Key(tx, tz);
            stood[k] = s;
            if (s.drawn != null && s.drawn.isReadable && !waiting.Contains(k)) waiting.Add(k);
            return s;
        }

        /// <summary>The LAB row was turned: the tiles that stand follow (as their copies are cooked).</summary>
        public static void Push()
        {
            var w = City.CityWorld.Active;
            if (w == null || !Application.isPlaying || !City.CityWorker.Threaded) return;
            if (On)
            {
                world = null; Follow(w);
                foreach (Transform t in w.transform)
                {
                    var p = t.name.Split('_');
                    if (p.Length == 3 && p[0] == "Tile" && int.TryParse(p[1], out int tx) && int.TryParse(p[2], out int tz)) Note(w, t, tx, tz);
                }
                return;
            }
            stood.Clear(); waiting.Clear();
            foreach (var j in w.GetComponentsInChildren<CityRoadJoint>(true)) j.Back();
        }

        /// <summary>Once a frame (CityRoadJointClock): the next tile whose neighbours all stand goes to a worker; one a frame, two on their way at most.</summary>
        internal static void Tick()
        {
            if (!On || waiting.Count == 0 || Pending >= 2 || world == null) return;
            long t0 = Now;
            // the nearest to the car first, sorted again every second; a few looked at each frame, in turn: most wait for a tile
            // that comes seconds later
            float now = Time.realtimeSinceStartup;
            if (now - sortedAt > 1f || now < sortedAt)
            {
                sortedAt = now; turn = 0;
                if (world.player != null)
                {
                    var at = world.transform.InverseTransformPoint(world.player.position) / City.CityMeshes.TileSize; px = at.x - 0.5f; pz = at.z - 0.5f;
                    waiting.Sort(Nearer);
                }
            }
            for (int n = Mathf.Min(6, waiting.Count); n > 0; n--)
            {
                if (turn >= waiting.Count) turn = 0;
                long k = waiting[turn];
                if (!stood.TryGetValue(k, out var s) || s.collider == null) { waiting.RemoveAt(turn); if (s != null && s.root == null) stood.Remove(k); continue; }
                if (!Ready(s)) { turn++; continue; }
                waiting.RemoveAt(turn);
                Begin(s);
                s.mainMs += (Now - t0) * ToMs;
                break;
            }
            Frame((Now - t0) * ToMs);
        }

        static readonly Stood[] round = new Stood[9];
        /// <summary>Do all eight neighbours stand (or are none in the city's tiles), and the last of them for a moment?</summary>
        static bool Ready(Stood s)
        {
            float last = Time.realtimeSinceStartup - SettleS;
            if (s.at > last) return false;
            int i = 0;
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++, i++)
                {
                    round[i] = null;
                    if (dx == 0 && dz == 0) { round[i] = s; continue; }
                    if (stood.TryGetValue(Key(s.tx + dx, s.tz + dz), out var q) && q.root != null) { if (q.at > last) return false; round[i] = q; }
                    else if (!City.CityTileCache.On || City.CityTileCache.Has(s.tx + dx, s.tz + dz)) return false;
                }
            return true;
        }

        static void Begin(Stood s)
        {
            if (s.collider.TryGetComponent<CityRoadJoint>(out _)) return;
            var src = s.drawn; var mc = s.collider;
            if (src == null || mc.sharedMesh != src) return;
            var j = mc.gameObject.AddComponent<CityRoadJoint>();   // (the mark that it is on its way, or done)
            j.collider = mc; j.drawn = src; j.busy = true;
            // its own road and its neighbours', as they are now (no copy: a worker reads them where they lie)
            var list = new List<Mesh>(9); var org = new Vector3[9]; var which = new int[9];
            for (int i = 0; i < 9; i++)
            {
                which[i] = -1; var q = round[i];
                if (q == null || q.drawn == null || !q.drawn.isReadable) continue;
                which[i] = list.Count; org[i] = q.org - s.org; list.Add(q.drawn);
            }
            var from = Mesh.AcquireReadOnlyMeshData(list);
            var to = Mesh.AllocateWritableMeshData(1);
            var box = src.bounds; var opts = mc.cookingOptions;
            int faces = 0; long bytes = 0;
            Pending++;
            City.CityWorker.Run(() => { long w0 = Now; try { faces = Copy(from, which, org, to[0], box, out bytes); } finally { s.workerMs += (Now - w0) * ToMs; } }, () =>
            {
                long t1 = Now;
                from.Dispose();
                if (faces <= 0 || j == null || j.gone || mc == null || !On)
                {
                    to.Dispose(); Pending--;
                    j.busy = false; if (!On && j != null) Object.Destroy(j);   // (turned off meanwhile: the next turn begins anew)
                    if (faces == 0) Without++;
                    s.mainMs += (Now - t1) * ToMs; Count(s); return;
                }
                var m = new Mesh { name = "Roads (joints)", hideFlags = HideFlags.DontSave };
                Mesh.ApplyAndDisposeWritableMeshData(to, m, Quiet);
                m.bounds = box;
                j.mesh = m; j.bytes = bytes; Bytes += bytes;
                var id = m.GetEntityId();
                s.mainMs += (Now - t1) * ToMs; Frame((Now - t1) * ToMs);
                City.CityWorker.Run(() => { long w0 = Now; Physics.BakeMesh(id, false, opts); s.workerMs += (Now - w0) * ToMs; }, () =>
                {
                    long t2 = Now;
                    Pending--; j.busy = false;
                    if (j == null || j.gone || mc == null || mc.sharedMesh != src || !On) { j.Free(); if (j != null) Object.Destroy(j); return; }
                    mc.sharedMesh = m;
                    s.done = true; Tiles++; Faces += faces;
                    s.mainMs += (Now - t2) * ToMs; Frame((Now - t2) * ToMs); Count(s);
                    if (Tiles == 1 || Tiles == 50 || Tiles == 200 || Tiles == 1000) Debug.Log("[RoadJoints] " + Summary);
                });
            });
        }

        const MeshUpdateFlags Quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers | MeshUpdateFlags.DontResetBoneBounds;

        static void Count(Stood s) { MainMs += s.mainMs; WorkerMs += s.workerMs; if (s.mainMs > WorstMainMs) WorstMainMs = s.mainMs; }
        static void Frame(double ms) { if (ms > WorstFrameMs) WorstFrameMs = ms; }

        // ---- the worker's part --------------------------------------------------------------------------------------------
        /// <summary>A road mesh as plain numbers: places (in its own tile), triangles, and where its tile lies from the one looked at.</summary>
        public struct Sheet { public Vector3[] v; public int nv; public int[] ix; public int ni; public Vector3 org; }

        static Sheet Read(Mesh.MeshData d, Vector3 org)
        {
            var s = new Sheet { nv = d.vertexCount, org = org };
            s.v = ArrayPool<Vector3>.Shared.Rent(System.Math.Max(s.nv, 1));
            using (var pos = new NativeArray<Vector3>(s.nv, Allocator.Persistent, NativeArrayOptions.UninitializedMemory)) { d.GetVertices(pos); NativeArray<Vector3>.Copy(pos, 0, s.v, 0, s.nv); }
            if (d.indexFormat == IndexFormat.UInt16) { var a = d.GetIndexData<ushort>(); s.ni = a.Length; s.ix = ArrayPool<int>.Shared.Rent(System.Math.Max(s.ni, 1)); for (int i = 0; i < s.ni; i++) s.ix[i] = a[i]; }
            else { var a = d.GetIndexData<int>(); s.ni = a.Length; s.ix = ArrayPool<int>.Shared.Rent(System.Math.Max(s.ni, 1)); NativeArray<int>.Copy(a, 0, s.ix, 0, s.ni); }
            for (int k = 0; k < d.subMeshCount; k++) { var q = d.GetSubMesh(k); if (q.baseVertex != 0) for (int i = 0; i < q.indexCount; i++) s.ix[q.indexStart + i] += q.baseVertex; }
            return s;
        }
        static void Back(ref Sheet s) { if (s.v != null) ArrayPool<Vector3>.Shared.Return(s.v); if (s.ix != null) ArrayPool<int>.Shared.Return(s.ix); s = default; }

        /// <summary>The road's places and triangles copied, its buried faces folded to a point: how many; 0 = no copy is needed.</summary>
        static int Copy(Mesh.MeshDataArray from, int[] which, Vector3[] org, Mesh.MeshData to, Bounds box, out long bytes)
        {
            bytes = 0;
            var own = Read(from[which[4]], Vector3.zero); var near = default(Sheet);
            try
            {
                var outs = new List<int>(64);
                Buried(own, i => { Back(ref near); if (which[i] >= 0) near = Read(from[which[i]], org[i]); return near; }, outs);
                if (outs.Count == 0) return 0;
                foreach (int k in outs) own.ix[k * 3 + 1] = own.ix[k * 3 + 2] = own.ix[k * 3];
                int nv = Weld(own.v, own.nv, own.ix, own.ni), ni = own.ni, ns = from[which[4]].subMeshCount; bool small = nv <= 65535;
                to.SetVertexBufferParams(nv, new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3));
                NativeArray<Vector3>.Copy(own.v, 0, to.GetVertexData<Vector3>(), 0, nv);
                to.SetIndexBufferParams(ni, small ? IndexFormat.UInt16 : IndexFormat.UInt32);
                if (small) { var d = to.GetIndexData<ushort>(); for (int i = 0; i < ni; i++) d[i] = (ushort)own.ix[i]; }
                else NativeArray<int>.Copy(own.ix, 0, to.GetIndexData<int>(), 0, ni);
                to.subMeshCount = ns;
                for (int k = 0; k < ns; k++)
                {
                    var q = from[which[4]].GetSubMesh(k);
                    to.SetSubMesh(k, new SubMeshDescriptor(q.indexStart, q.indexCount, q.topology) { baseVertex = 0, firstVertex = 0, vertexCount = nv, bounds = box }, Quiet);
                }
                bytes = nv * 12L + ni * (small ? 2L : 4L);
                return outs.Count;
            }
            finally { Back(ref own); Back(ref near); }
        }

        /// <summary>The drawn road has a corner for every colour and lane number that meets at a place; the collider needs the place
        /// once (its cooking joins them too). Equal to the bit, in the order the triangles use them; those no triangle uses go.</summary>
        public static int Weld(Vector3[] v, int nv, int[] ix, int ni)
        {
            int cap = 16; while (cap < nv * 2) cap <<= 1;
            var slot = ArrayPool<int>.Shared.Rent(cap); var to = ArrayPool<int>.Shared.Rent(nv); var at = ArrayPool<Vector3>.Shared.Rent(nv);
            try
            {
                System.Array.Clear(slot, 0, cap);
                for (int i = 0; i < nv; i++) to[i] = -1;
                int n = 0;
                for (int i = 0; i < ni; i++)
                {
                    int o = ix[i], t = to[o];
                    if (t < 0)
                    {
                        Vector3 p = v[o]; int x = System.BitConverter.SingleToInt32Bits(p.x), y = System.BitConverter.SingleToInt32Bits(p.y), z = System.BitConverter.SingleToInt32Bits(p.z);
                        uint h = ((uint)x * 73856093u ^ (uint)y * 19349663u ^ (uint)z * 83492791u) * 2654435761u; int k = (int)((h ^ h >> 15) & (uint)(cap - 1));
                        for (; ; k = (k + 1) & (cap - 1))
                        {
                            int q = slot[k] - 1;
                            if (q < 0) { slot[k] = n + 1; at[n] = p; t = n++; break; }
                            Vector3 r = at[q];
                            if (System.BitConverter.SingleToInt32Bits(r.x) == x && System.BitConverter.SingleToInt32Bits(r.y) == y && System.BitConverter.SingleToInt32Bits(r.z) == z) { t = q; break; }
                        }
                        to[o] = t;
                    }
                    ix[i] = t;
                }
                System.Array.Copy(at, v, n);
                return n;
            }
            finally { ArrayPool<int>.Shared.Return(slot); ArrayPool<int>.Shared.Return(to); ArrayPool<Vector3>.Shared.Return(at); }
        }

        // ---- which faces (GROUND's test, hit/truth.py) --------------------------------------------------------------------
        /// <summary>A face is upright when its normal leans less than this from the level; it is higher than this from foot to top; and longer than this in plan.</summary>
        public const float UprightNy = 0.05f, LeastHighM = 0.005f, LeastLongM = 0.05f;
        /// <summary>... and wider than this across its longest side: the road's surface has splinters a few thousandths of a millimetre
        /// wide, whose normal is nothing but rounding (five on the nine courses read as upright; they stay).</summary>
        public const double LeastWideM = 0.001;
        /// <summary>Road lies on both sides of it, this far before and behind it, at three places along it ...</summary>
        const double BesideM = 0.05;
        static readonly double[] Along = { 0.5, 0.15, 0.85 };
        /// <summary>... at one height: to this much within the tile, to this much where the next tile goes on. (Vertices of two tiles
        /// come from one road; within a tile a junction lies up to 12 mm over the street that ends in it.)</summary>
        const double LevelOwnM = 0.02, LevelNextM = 0.01;
        /// <summary>... and that road is the one that lies on the face: not lower than its foot by more than this, not over its top by more than this
        /// (a wall under a bridge has the deck over it, metres above).</summary>
        const double UnderFootM = 0.02; public static double OverTopM = 0.10;
        const float Cell = 4f; const int Cells = 90; const float From = -52f;   // (a tile's roads reach some way over its border)

        struct Ask { public int face; public double x, z, y; public bool met; }

        /// <summary>The upright faces of a tile's road that lie between level road on both sides: their triangles' numbers in the
        /// whole list. <paramref name="next"/> hands a neighbour's road (0..8, row by row from the south-west, 4 is the tile
        /// itself; no places: none stands there); it is asked only for faces that need it. Any thread; touches no Unity object.</summary>
        public static void Buried(Sheet own, System.Func<int, Sheet> next, List<int> outs)
        {
            int nt = own.ni / 3; var v = own.v; var ix = own.ix;
            var head = ArrayPool<int>.Shared.Rent(Cells * Cells + 1); int[] cell = null;
            try
            {
                // the lying triangles by 4 m cells
                System.Array.Clear(head, 0, Cells * Cells + 1);
                int total = 0;
                for (int pass = 0; pass < 2; pass++)
                {
                    for (int k = 0; k < nt; k++)
                    {
                        Vector3 a = v[ix[3 * k]], b = v[ix[3 * k + 1]], c = v[ix[3 * k + 2]];
                        if (!Lies(a, b, c)) continue;
                        Span(a.x, b.x, c.x, out int x0, out int x1); Span(a.z, b.z, c.z, out int z0, out int z1);
                        for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++) if (pass == 0) { head[z * Cells + x]++; total++; } else cell[--head[z * Cells + x]] = k;
                    }
                    if (pass == 1) break;
                    cell = ArrayPool<int>.Shared.Rent(System.Math.Max(total, 1));
                    int sum = 0; for (int i = 0; i < Cells * Cells; i++) { sum += head[i]; head[i] = sum; } head[Cells * Cells] = sum;   // (each cell's end; the second pass counts down to its begin)
                }
                double Road(double x, double z, double y)
                {
                    int cx = At((float)x), cz = At((float)z); double best = double.NaN, by = double.MaxValue;
                    for (int i = head[cz * Cells + cx], e = head[cz * Cells + cx + 1]; i < e; i++)
                    {
                        int k = cell[i];
                        if (!Over(v[ix[3 * k]], v[ix[3 * k + 1]], v[ix[3 * k + 2]], x, z, out double h)) continue;
                        double d = System.Math.Abs(h - y); if (d < by) { by = d; best = h; }
                    }
                    return best;
                }
                List<Ask> asks = null; var open = new List<(int face, int first, int n)>();
                for (int k = 0; k < nt; k++)
                {
                    Vector3 a = v[ix[3 * k]], b = v[ix[3 * k + 1]], c = v[ix[3 * k + 2]];
                    if (!Upright(a, b, c, out double hx, out double hz)) continue;
                    double top = System.Math.Max(a.y, System.Math.Max(b.y, c.y)), foot = System.Math.Min(a.y, System.Math.Min(b.y, c.y));
                    if (top - foot <= LeastHighM) continue;
                    double wa = -hz * a.x + hx * a.z, wb = -hz * b.x + hx * b.z, wc = -hz * c.x + hx * c.z;
                    Vector3 lo = a, hi = a; double l = wa, h = wa;
                    if (wb < l) { l = wb; lo = b; } if (wb > h) { h = wb; hi = b; }
                    if (wc < l) { l = wc; lo = c; } if (wc > h) { h = wc; hi = c; }
                    if (h - l < LeastLongM) continue;
                    bool ok = true; int first = asks != null ? asks.Count : 0;
                    foreach (double f in Along)
                    {
                        double x = lo.x * (1 - f) + hi.x * f, z = lo.z * (1 - f) + hi.z * f;
                        double before = Road(x - hx * BesideM, z - hz * BesideM, top);
                        if (double.IsNaN(before) || before < foot - UnderFootM || before > top + OverTopM) { ok = false; break; }
                        double behind = Road(x + hx * BesideM, z + hz * BesideM, before);
                        if (System.Math.Abs(behind - before) < LevelOwnM) continue;   // (none: NaN, never)
                        (asks ??= new List<Ask>(64)).Add(new Ask { face = k, x = x + hx * BesideM, z = z + hz * BesideM, y = before });
                    }
                    int n = (asks != null ? asks.Count : 0) - first;
                    if (!ok) { if (n > 0) asks.RemoveRange(first, n); continue; }
                    if (n == 0) outs.Add(k); else open.Add((k, first, n));
                }
                if (open.Count == 0) return;
                // what the next tiles say of the rest: the places still asked for by the same cells, each cell's in a chain
                System.Array.Clear(head, 0, Cells * Cells); var chain = new int[asks.Count];
                for (int n = 0; n < asks.Count; n++) { int q = At((float)asks[n].z) * Cells + At((float)asks[n].x); chain[n] = head[q]; head[q] = n + 1; }
                for (int i = 0; i < 9; i++)
                {
                    if (i == 4) continue;
                    float ox = (i % 3 - 1) * City.CityMeshes.TileSize, oz = (i / 3 - 1) * City.CityMeshes.TileSize, S = City.CityMeshes.TileSize + 50f;
                    double x0 = double.MaxValue, x1 = double.MinValue, z0 = double.MaxValue, z1 = double.MinValue; bool any = false;
                    foreach (var q in asks) if (!q.met && q.x > ox - 50f && q.x < ox + S && q.z > oz - 50f && q.z < oz + S) { any = true; x0 = System.Math.Min(x0, q.x); x1 = System.Math.Max(x1, q.x); z0 = System.Math.Min(z0, q.z); z1 = System.Math.Max(z1, q.z); }
                    if (!any) continue;
                    var s = next(i); if (s.v == null) continue;
                    float bx0 = (float)x0 - 0.01f, bx1 = (float)x1 + 0.01f, bz0 = (float)z0 - 0.01f, bz1 = (float)z1 + 0.01f;
                    for (int k = 0; 3 * k + 2 < s.ni; k++)
                    {
                        Vector3 a = s.v[s.ix[3 * k]] + s.org, b = s.v[s.ix[3 * k + 1]] + s.org, c = s.v[s.ix[3 * k + 2]] + s.org;
                        float tx0 = Mathf.Min(a.x, Mathf.Min(b.x, c.x)), tx1 = Mathf.Max(a.x, Mathf.Max(b.x, c.x)); if (tx1 < bx0 || tx0 > bx1) continue;
                        float tz0 = Mathf.Min(a.z, Mathf.Min(b.z, c.z)), tz1 = Mathf.Max(a.z, Mathf.Max(b.z, c.z)); if (tz1 < bz0 || tz0 > bz1) continue;
                        Span(a.x, b.x, c.x, out int cx0, out int cx1); Span(a.z, b.z, c.z, out int cz0, out int cz1); int lies = -1;
                        for (int z = cz0; z <= cz1; z++) for (int x = cx0; x <= cx1; x++)
                            for (int n = head[z * Cells + x] - 1; n >= 0; n = chain[n] - 1)
                            {
                                var q = asks[n];
                                if (q.met || q.x < tx0 - 0.001 || q.x > tx1 + 0.001 || q.z < tz0 - 0.001 || q.z > tz1 + 0.001) continue;
                                if (lies < 0) lies = Lies(a, b, c) ? 1 : 0;
                                if (lies == 1 && Over(a, b, c, q.x, q.z, out double h) && System.Math.Abs(h - q.y) < LevelNextM) { q.met = true; asks[n] = q; }
                            }
                    }
                }
                foreach (var (face, first, n) in open)
                {
                    bool all = true; for (int i = first; i < first + n; i++) all &= asks[i].met;
                    if (all) outs.Add(face);
                }
            }
            finally { ArrayPool<int>.Shared.Return(head); if (cell != null) ArrayPool<int>.Shared.Return(cell); }
        }

        static int At(float x) => Mathf.Clamp((int)((x - From) / Cell), 0, Cells - 1);
        static void Span(float a, float b, float c, out int lo, out int hi) { lo = At(Mathf.Min(a, Mathf.Min(b, c)) - 0.001f); hi = At(Mathf.Max(a, Mathf.Max(b, c)) + 0.001f); }

        static void Normal(Vector3 a, Vector3 b, Vector3 c, out double x, out double y, out double z, out double m)
        {
            double ux = (double)b.x - a.x, uy = (double)b.y - a.y, uz = (double)b.z - a.z, wx = (double)c.x - a.x, wy = (double)c.y - a.y, wz = (double)c.z - a.z;
            x = uy * wz - uz * wy; y = uz * wx - ux * wz; z = ux * wy - uy * wx; m = System.Math.Sqrt(x * x + y * y + z * z);
        }
        static bool Lies(Vector3 a, Vector3 b, Vector3 c) { Normal(a, b, c, out _, out double y, out _, out double m); return m > 1e-9 && System.Math.Abs(y) > 0.5 * m; }
        static bool Upright(Vector3 a, Vector3 b, Vector3 c, out double hx, out double hz)
        {
            Normal(a, b, c, out hx, out double y, out hz, out double m);
            if (m <= 1e-9 || System.Math.Abs(y) >= UprightNy * m) return false;
            double far = System.Math.Max((b - a).sqrMagnitude, System.Math.Max((c - b).sqrMagnitude, (a - c).sqrMagnitude));
            if (m * m <= LeastWideM * LeastWideM * far) return false;
            double f = System.Math.Sqrt(hx * hx + hz * hz); hx /= f; hz /= f;
            return true;
        }
        /// <summary>Does the triangle lie over this place (its edges with it), and at what height?</summary>
        static bool Over(Vector3 a, Vector3 b, Vector3 c, double x, double z, out double y)
        {
            double bx = (double)b.x - a.x, bz = (double)b.z - a.z, cx = (double)c.x - a.x, cz = (double)c.z - a.z, px = x - a.x, pz = z - a.z, d = bx * cz - bz * cx;
            y = 0; if (System.Math.Abs(d) < 1e-10) return false;
            double u = (px * cz - pz * cx) / d, w = (bx * pz - bz * px) / d;
            if (u < -1e-6 || w < -1e-6 || u + w > 1 + 1e-6) return false;
            y = a.y + ((double)b.y - a.y) * u + ((double)c.y - a.y) * w;
            return true;
        }

        internal static void Give(Mesh m) { if (m != null) Object.Destroy(m); }
    }

    /// <summary>On the city: looks once a frame whether a tile's neighbours have come (<see cref="CityRoadJoints.Tick"/>).</summary>
    public sealed class CityRoadJointClock : MonoBehaviour
    {
        void Update() => CityRoadJoints.Tick();
    }

    /// <summary>On a tile's "Roads" object: the collider's own copy of the mesh, freed with the tile.</summary>
    public sealed class CityRoadJoint : MonoBehaviour
    {
        [System.NonSerialized] internal new MeshCollider collider;
        [System.NonSerialized] internal Mesh drawn, mesh;
        [System.NonSerialized] internal bool busy, gone;
        [System.NonSerialized] internal long bytes;

        internal void Free() { CityRoadJoints.Bytes -= bytes; bytes = 0; CityRoadJoints.Give(mesh); mesh = null; }

        /// <summary>The LAB row was turned off: the collider takes the drawn mesh again, cooked by a worker first.</summary>
        internal void Back()
        {
            if (busy) return;   // (its copy is on its way: it sees the switch when it arrives)
            if (mesh == null || drawn == null || collider == null) { Destroy(this); return; }
            busy = true;
            var id = drawn.GetEntityId(); var opts = collider.cookingOptions;
            City.CityWorker.Run(() => Physics.BakeMesh(id, false, opts), () =>
            {
                busy = false;
                if (this == null || gone || drawn == null) { Free(); return; }
                if (CityRoadJoints.On) return;   // (turned on again: the copy is still there)
                if (collider != null) collider.sharedMesh = drawn;
                Free(); Destroy(this);
            });
        }

        void OnDestroy() { gone = true; if (!busy) Free(); }
    }
}
