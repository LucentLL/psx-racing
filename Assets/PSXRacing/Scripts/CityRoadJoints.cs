using System.Buffers;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing
{
    /// <summary>
    /// ROAD JOINTS WITHOUT WALLS (perf4-1225, 12-25; found by GROUND, told by the coordinator). A tile closes each road at the
    /// tile's end with an upright face under the asphalt, 1 to 25 cm deep, because its build does not know that the next tile
    /// goes on there (CityMeshes.Skirts, CityMeshes.RoadSlab). In the picture nobody sees it. In the collider it stands across
    /// the lanes, a millimetre under the road and facing the oncoming cars: a car that sinks a hair into the road meets a wall.
    ///
    /// On: once a tile stands, a worker copies its road's corners and triangles, folds each such face to a point (the list keeps
    /// its length, so every other triangle keeps its number) and cooks the copy; then the road's collider takes the copy. The
    /// drawn mesh, the tile files and the bake are not touched, and nothing here lies in Scripts/City. Off: nothing is read,
    /// nothing is made, the collider is the one the city gave the tile.
    ///
    /// Only faces that <see cref="Rule"/> names: upright, at the tile's end, with a street that runs on through them. Never a
    /// triangle a wheel can stand on. PSX_ROADJOINTS=1 / 0, LAB "roadjoints".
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
        /// <summary>Tiles whose road collider is the copy now, or was while they stood; faces folded; tiles that had none.</summary>
        public static int Tiles { get; private set; }
        public static int Faces { get; private set; }
        public static int Without { get; private set; }
        /// <summary>The main thread's share: all of it, one tile's most, ms; and the worker's.</summary>
        public static double MainMs { get; private set; }
        public static double WorstMainMs { get; private set; }
        public static double WorkerMs { get; private set; }
        /// <summary>The copies' corners and triangle lists that are held now, bytes (the drawn mesh holds its own beside them).</summary>
        public static long Bytes { get; internal set; }
        /// <summary>Tiles between their stand-up and their copy.</summary>
        public static int Pending { get; private set; }
        static readonly double ToMs = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        static long Now => System.Diagnostics.Stopwatch.GetTimestamp();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Wire()
        {
            City.CityWorld.TileBuilt -= OnTile;
            City.CityWorld.TileBuilt += OnTile;
        }

        static void OnTile(City.CityWorld.TileTiming tt)
        {
            if (!On || tt.treeFrame || !Application.isPlaying) return;
            var w = City.CityWorld.Active;
            if (w == null) return;
            long t0 = Now;
            var t = w.transform.Find("Tile_" + tt.tx + "_" + tt.tz);
            if (t != null) Begin(w, t, t0);
        }

        /// <summary>The LAB row was turned: the tiles that stand follow (a few frames later, as their copies are cooked).</summary>
        public static void Push()
        {
            var w = City.CityWorld.Active;
            if (w == null || !Application.isPlaying) return;
            foreach (Transform t in w.transform)
            {
                if (!t.name.StartsWith("Tile_", System.StringComparison.Ordinal)) continue;
                if (On) Begin(w, t, Now);
                else if (t.Find("Roads") is Transform r && r != null && r.TryGetComponent<CityRoadJoint>(out var j)) j.Back();
            }
        }

        static void Begin(City.CityWorld w, Transform tile, long t0)
        {
            if (!City.CityWorker.Threaded || w.Map == null) return;   // (one thread: never a tile's cooking in a frame)
            var roads = tile.Find("Roads");
            if (roads == null || !roads.TryGetComponent<MeshCollider>(out var mc) || roads.TryGetComponent<CityRoadJoint>(out _)) return;
            var src = mc.sharedMesh;
            if (src == null || !src.isReadable) return;
            var j = roads.gameObject.AddComponent<CityRoadJoint>();   // (the mark that it is done, or on its way)
            j.collider = mc; j.drawn = src; j.busy = true;
            var map = w.Map;
            var org = w.transform.InverseTransformPoint(roads.position);
            var from = Mesh.AcquireReadOnlyMeshData(src);
            var to = Mesh.AllocateWritableMeshData(1);
            var box = src.bounds;
            var opts = mc.cookingOptions;
            int faces = 0; long bytes = 0;
            Pending++;
            City.CityWorker.Run(() => { long w0 = Now; faces = Copy(map, org, from[0], to[0], box, out bytes); j.workerMs = (Now - w0) * ToMs; }, () =>
            {
                long t1 = Now;
                from.Dispose();
                if (faces <= 0 || j == null || j.gone || mc == null || !On)
                {
                    to.Dispose(); Pending--; WorkerMs += j.workerMs;
                    if (faces == 0) Without++;
                    if (j != null) { j.busy = false; if (!On) Object.Destroy(j); }   // (turned off meanwhile: the next turn begins anew)
                    Count(j.mainMs + (Now - t1) * ToMs);
                    return;
                }
                var m = new Mesh { name = "Roads (joints)", hideFlags = HideFlags.DontSave };
                Mesh.ApplyAndDisposeWritableMeshData(to, m, Quiet);
                m.bounds = box;
                j.mesh = m; j.bytes = bytes; Bytes += bytes;
                var id = m.GetEntityId();
                City.CityWorker.Run(() => { long w0 = Now; Physics.BakeMesh(id, false, opts); j.workerMs += (Now - w0) * ToMs; }, () =>
                {
                    long t2 = Now;
                    Pending--; j.busy = false; WorkerMs += j.workerMs;
                    if (j == null || j.gone || mc == null || mc.sharedMesh != src || !On) { j.Free(); if (j != null) Object.Destroy(j); return; }
                    mc.sharedMesh = m;
                    Tiles++; Faces += faces;
                    Count(j.mainMs + (Now - t2) * ToMs);
                    if (Tiles == 1 || Tiles == 50 || Tiles == 200 || Tiles == 1000)
                        Debug.Log($"[RoadJoints] {Tiles} tiles, {Faces} upright faces out of their road colliders, {Without} tiles without one; main thread {MainMs / (Tiles + Without):0.000} ms a tile, {WorstMainMs:0.000} at most; worker {WorkerMs / (Tiles + Without):0.0} ms a tile; {Bytes / 1048576.0:0.0} MB held");
                });
                j.mainMs += (Now - t1) * ToMs;
            });
            j.mainMs = (Now - t0) * ToMs;
        }

        const MeshUpdateFlags Quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers | MeshUpdateFlags.DontResetBoneBounds;

        static void Count(double ms) { MainMs += ms; if (ms > WorstMainMs) WorstMainMs = ms; }

        /// <summary>(a worker) The road's corners and triangles copied, the faces the rule names folded to a point: how many; 0 = no copy is needed.</summary>
        static int Copy(City.CityMap map, Vector3 org, Mesh.MeshData from, Mesh.MeshData to, Bounds box, out long bytes)
        {
            bytes = 0;
            int nv = from.vertexCount; if (nv < 3) return 0;
            bool small = from.indexFormat == IndexFormat.UInt16;
            var i16 = small ? from.GetIndexData<ushort>() : default; var i32 = small ? default : from.GetIndexData<uint>();
            int ni = small ? i16.Length : i32.Length;
            var v = ArrayPool<Vector3>.Shared.Rent(nv); var ix = ArrayPool<int>.Shared.Rent(ni);
            var pos = new NativeArray<Vector3>(nv, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            try
            {
                from.GetVertices(pos); NativeArray<Vector3>.Copy(pos, 0, v, 0, nv);
                if (small) for (int i = 0; i < ni; i++) ix[i] = i16[i]; else for (int i = 0; i < ni; i++) ix[i] = (int)i32[i];
                var outs = new List<int>(64);
                Rule(map, org, v, ix, ni, outs);
                if (outs.Count == 0) return 0;
                to.SetVertexBufferParams(nv, new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3));
                to.GetVertexData<Vector3>().CopyFrom(pos);
                to.SetIndexBufferParams(ni, from.indexFormat);
                if (small) { var d = to.GetIndexData<ushort>(); d.CopyFrom(i16); foreach (int k in outs) d[k * 3 + 1] = d[k * 3 + 2] = d[k * 3]; }
                else { var d = to.GetIndexData<uint>(); d.CopyFrom(i32); foreach (int k in outs) d[k * 3 + 1] = d[k * 3 + 2] = d[k * 3]; }
                to.subMeshCount = from.subMeshCount;
                for (int s = 0; s < from.subMeshCount; s++)
                {
                    var q = from.GetSubMesh(s);
                    to.SetSubMesh(s, new SubMeshDescriptor(q.indexStart, q.indexCount, q.topology) { baseVertex = q.baseVertex, firstVertex = q.firstVertex, vertexCount = q.vertexCount, bounds = q.bounds }, Quiet);
                }
                bytes = nv * 12L + ni * (small ? 2L : 4L);
                return outs.Count;
            }
            finally { pos.Dispose(); ArrayPool<Vector3>.Shared.Return(v); ArrayPool<int>.Shared.Return(ix); }
        }

        // ---- the rule (GROUND's) ------------------------------------------------------------------------------------------
        /// <summary>A face is upright when its normal leans less than this from the level; higher than this from foot to top; and as long.</summary>
        public const float UprightNy = 0.05f, LeastHighM = 0.005f, LeastLongM = 0.05f;
        /// <summary>The face stands this near the tile's border (a street's cut is square to the street, not on the border's line).</summary>
        public const float BorderM = 9f;
        /// <summary>A street within this of the face's middle, square to it to this much (cosine), that goes on beyond it for this long or meets another there.</summary>
        public const float StreetM = 14f, SquareCos = 0.9f, OnM = 0.6f;

        /// <summary>The faces of a tile's road that a street runs on through, by their triangle's number in the whole list.
        /// Reads its own tile and the map: any thread.</summary>
        public static void Rule(City.CityMap map, Vector3 org, Vector3[] v, int[] ix, int ni, List<int> outs)
        {
            var near = new HashSet<int>();
            const float T = City.CityMeshes.TileSize;
            for (int k = 0; k + 2 < ni; k += 3)
            {
                Vector3 a = v[ix[k]], b = v[ix[k + 1]], c = v[ix[k + 2]];
                Vector3 n = Vector3.Cross(b - a, c - a);
                float flat = Mathf.Sqrt(n.x * n.x + n.z * n.z);
                if (Mathf.Abs(n.y) >= UprightNy * n.magnitude || flat < 1e-12f) continue;
                if (Mathf.Max(a.y, Mathf.Max(b.y, c.y)) - Mathf.Min(a.y, Mathf.Min(b.y, c.y)) <= LeastHighM) continue;
                float hx = n.x / flat, hz = n.z / flat;
                // its two ends in plan, along the face
                float wa = -hz * a.x + hx * a.z, wb = -hz * b.x + hx * b.z, wc = -hz * c.x + hx * c.z;
                Vector3 lo = a, hi = a; float l = wa, h = wa;
                if (wb < l) { l = wb; lo = b; } if (wb > h) { h = wb; hi = b; }
                if (wc < l) { l = wc; lo = c; } if (wc > h) { h = wc; hi = c; }
                if (h - l < LeastLongM) continue;
                float mx = (lo.x + hi.x) * 0.5f, mz = (lo.z + hi.z) * 0.5f;
                if (Mathf.Min(Mathf.Min(mx, T - mx), Mathf.Min(mz, T - mz)) >= BorderM) continue;
                if (RunsOn(map, new Vector2(mx + org.x, mz + org.z), new Vector2(hx, hz), near)) outs.Add(k / 3);
            }
        }

        /// <summary>Does a street run through this place square to the face, and on beyond it?</summary>
        static bool RunsOn(City.CityMap map, Vector2 p, Vector2 dir, HashSet<int> near)
        {
            near.Clear();
            var r = new Vector2(StreetM, StreetM);
            map.EdgeSegsNear(p - r, p + r, near);
            float best = StreetM; int be = -1; float bs = 0f; bool ahead = false;
            foreach (int packed in near)
            {
                int ei = packed >> 12, si = packed & 0xFFF;
                var e = map.edges[ei];
                Vector2 a = e.pts[si], d = e.pts[si + 1] - a;
                float len = d.magnitude;
                if (len < 1e-6f) continue;
                float al = (d.x * dir.x + d.y * dir.y) / len;
                if (Mathf.Abs(al) <= SquareCos) continue;
                float u = Mathf.Clamp01(Vector2.Dot(p - a, d) / (len * len));
                float D = Vector2.Distance(a + d * u, p);
                if (D < best || D == best && ei < be) { best = D; be = ei; bs = e.s[si] + u * len; ahead = al > 0f; }
            }
            if (be < 0) return false;
            var q = map.edges[be];
            if ((ahead ? q.length - bs : bs) > OnM) return true;
            var at = map.nodeEdges[ahead ? q.b : q.a];
            return at != null && at.Count >= 2;
        }

        /// <summary>The road's collider has its own mesh: held here, and let go with its tile.</summary>
        internal static void Give(Mesh m) { if (m != null) Object.Destroy(m); }
    }

    /// <summary>On a tile's "Roads" object: the collider's own copy of the mesh, freed with the tile.</summary>
    public sealed class CityRoadJoint : MonoBehaviour
    {
        [System.NonSerialized] internal new MeshCollider collider;
        [System.NonSerialized] internal Mesh drawn, mesh;
        [System.NonSerialized] internal bool busy, gone;
        [System.NonSerialized] internal long bytes;
        [System.NonSerialized] internal double mainMs, workerMs;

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
