using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace PSXRacing
{
    /// <summary>
    /// THE BROWN SLABS OVER EMERALD ISLE'S SAND (water3-1222). A stage draws its ground twice: 12 m cells near the road, 60 m
    /// cells beyond, the two overlapping from 280 m off it so that their seam stays closed. On a hillside the coarse one lies
    /// under the fine one. At the beach it does not: a 60 m triangle runs straight from the 8 m dune down to the sea's bed and
    /// hangs over the hollow beach between them - a brown roof over the sand and the water's edge, with its shadow below.
    ///
    /// The scenes are built and cannot be changed in a player build without their own rebuild, so this looks once, when a coast
    /// stage has loaded: every far triangle lying over a near chunk (its collider knows the near ground's height) and standing
    /// above it anywhere is left out, and the far ground is drawn from a copy without them. The near chunk covers all of that
    /// ground by itself, so nothing opens. Only stages with a sea; never in the city. LAB "farcut" (default ON,
    /// live); PSX_FARCUT=0 holds it off: as built.
    /// </summary>
    public static class FarGroundCut
    {
        const float NearChunk = 240f;   // PSXRacingBuilder's near chunk; a far cell is 60 m on the same lines
        const float OverM = 0.03f;      // (the far ground is sunk 0.4 m where the two agree)
        const string RootName = "FarGroundCut";

        /// <summary>Tests: read the mesh back from the graphics card even where the processor still has it (a player's case).</summary>
        public static bool ForceGpu = Environment.GetEnvironmentVariable("PSX_FARCUT_GPU") == "1";
        /// <summary>The last run in one line (tests, the log).</summary>
        public static string Report = "";
        public static int Dropped;
        /// <summary>Triangles that hang but have no near ground under a part of them: left where they are.</summary>
        public static int Kept;
        /// <summary>The highest any left-out triangle stood over the near ground (m), and the near ground's point under it.</summary>
        public static float WorstM; public static Vector3 WorstAt;

        static readonly List<(MeshRenderer was, GameObject now)> swaps = new List<(MeshRenderer, GameObject)>();
        /// <summary>LAB "farcut": the cut shown, or the scene as it was built, at once (both are at hand, nothing is read
        /// again). Off when the stage loads: nothing is read at all; the first ON makes the cut then.</summary>
        [UnityEngine.Scripting.Preserve]
        public static bool On
        {
            get => on;
            set
            {
                on = value;
                foreach (var (was, now) in swaps) { if (was != null) was.enabled = !on; if (now != null) now.SetActive(on); }
                if (on && Application.isPlaying) Safe();   // (this stage loaded with it off; a stage already cut is left alone)
            }
        }
        static bool on = Environment.GetEnvironmentVariable("PSX_FARCUT") != "0";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Hook()
        {
            SceneManager.sceneLoaded += (s, m) => Safe();
            Safe();
        }

        static void Safe()
        {
            if (!on) return;   // (the owner's choice stands over every load)
            try { Run(); }
            catch (Exception e) { Debug.LogWarning("[FarGroundCut] left as built: " + e.GetType().Name + " " + e.Message); }
        }

        /// <summary>Once per scene; true when something was cut. (The editor's picture tools call it on the open scene.)</summary>
        public static bool Run()
        {
            if (GameObject.Find("Sea") == null || GameObject.Find(RootName) != null) return false;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var near = new Dictionary<(int, int), Collider>();
            var far = new List<MeshRenderer>();
            foreach (var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
            {
                string n = r.gameObject.name;
                if (n.StartsWith("GroundF_", StringComparison.Ordinal)) far.Add(r);
                else if (n.StartsWith("GroundN_", StringComparison.Ordinal) && r.TryGetComponent(out MeshCollider c))
                {
                    var p = n.Split('_');
                    if (p.Length == 3 && int.TryParse(p[1], out int cx) && int.TryParse(p[2], out int cz)) near[(cx, cz)] = c;
                }
            }
            if (near.Count == 0 || far.Count == 0) return false;
            Dropped = 0; Kept = 0; WorstM = 0f; swaps.Clear(); on = true;
            Transform root = null;
            int pieces = 0, tris = 0; bool gpu = false;
            var meshes = new Dictionary<Mesh, Raw>();
            foreach (var r in far)
            {
                if (!r.enabled || !Over(r.bounds, near)) continue;
                var mesh = r.GetComponent<MeshFilter>()?.sharedMesh;
                if (mesh == null) continue;
                if (!meshes.TryGetValue(mesh, out var raw)) { meshes[mesh] = raw = Raw.Of(mesh); gpu |= raw != null && raw.fromGpu; }
                if (raw == null) continue;
                // (static batching: the renderer draws its own sub-mesh of one big mesh whose corners already stand in the world)
                bool batched = r.isPartOfStaticBatch;
                int sub = batched ? r.subMeshStartIndex : 0;
                if (sub >= mesh.subMeshCount) continue;
                var toWorld = batched ? Matrix4x4.identity : r.transform.localToWorldMatrix;
                var d = mesh.GetSubMesh(sub);
                var keep = new List<int>(d.indexCount);
                int cut = 0;
                for (int k = d.indexStart; k + 2 < d.indexStart + d.indexCount; k += 3)
                {
                    int a = raw.index[k] + d.baseVertex, b = raw.index[k + 1] + d.baseVertex, c = raw.index[k + 2] + d.baseVertex;
                    tris++;
                    if (Hangs(toWorld.MultiplyPoint3x4(raw.At(a)), toWorld.MultiplyPoint3x4(raw.At(b)), toWorld.MultiplyPoint3x4(raw.At(c)), near)) { cut++; continue; }
                    keep.Add(a); keep.Add(b); keep.Add(c);
                }
                if (cut == 0) continue;
                Dropped += cut;
                if (root == null) root = new GameObject(RootName).transform;
                GameObject go = null;
                if (keep.Count > 0)
                {
                    go = new GameObject(r.gameObject.name + "_cut") { layer = r.gameObject.layer };
                    go.transform.SetParent(root, false);
                    if (!batched) go.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation);
                    go.AddComponent<MeshFilter>().sharedMesh = raw.Copy(keep, go.name);
                    var q = go.AddComponent<MeshRenderer>();
                    q.sharedMaterials = r.sharedMaterials;
                    q.shadowCastingMode = r.shadowCastingMode; q.receiveShadows = r.receiveShadows;
                    q.lightProbeUsage = r.lightProbeUsage; q.reflectionProbeUsage = r.reflectionProbeUsage;
                    q.renderingLayerMask = r.renderingLayerMask;
                }
                r.enabled = false;
                swaps.Add((r, go));
                pieces++;
            }
            Report = $"{SceneManager.GetActiveScene().name}: {Dropped} of {tris} far triangles stood over the near ground and are left out ({Kept} more kept: no near ground under all of them), up to {WorstM:0.0} m over it, {pieces} pieces redrawn, read from the {(gpu ? "graphics card" : "processor's copy")}, {clock.Elapsed.TotalMilliseconds:0} ms";
            Debug.Log("[FarGroundCut] " + Report);
            return Dropped > 0;
        }

        static (int, int) ChunkAt(float x, float z) => (Mathf.FloorToInt(x / NearChunk), Mathf.FloorToInt(z / NearChunk));

        static bool Over(Bounds b, Dictionary<(int, int), Collider> near)
        {
            var lo = ChunkAt(b.min.x + 1f, b.min.z + 1f); var hi = ChunkAt(b.max.x - 1f, b.max.z - 1f);
            for (int x = lo.Item1; x <= hi.Item1; x++)
                for (int z = lo.Item2; z <= hi.Item2; z++)
                    if (near.ContainsKey((x, z))) return true;
            return false;
        }

        /// <summary>Does this triangle stand above the near ground under it anywhere, with that ground under all of it (so
        /// that leaving it out opens nothing)? Asked every 10 m or so.</summary>
        static bool Hangs(Vector3 a, Vector3 b, Vector3 c, Dictionary<(int, int), Collider> near)
        {
            Vector3 mid = (a + b + c) / 3f;
            if (!near.TryGetValue(ChunkAt(mid.x, mid.z), out var ground)) return false;   // its square lies outside the near chunks
            const int n = 6;
            int asked = 0, got = 0; bool over = false; float worst = 0f; Vector3 worstAt = default;
            for (int i = 0; i <= n; i++)
                for (int j = 0; j <= n - i; j++)
                {
                    float u = i / (float)n, v = j / (float)n;
                    Vector3 p = Vector3.Lerp(a * u + b * v + c * (1f - u - v), mid, 0.01f);   // (a hair inside: the chunk's rim has no floor beyond it)
                    asked++;
                    if (!ground.Raycast(new Ray(new Vector3(p.x, p.y + 400f, p.z), Vector3.down), out var hit, 900f)) continue;
                    got++;
                    float up = p.y - hit.point.y;
                    over |= up > OverM;
                    if (up > worst) { worst = up; worstAt = hit.point; }
                }
            if (over && got < asked) Kept++;
            if (!over || got != asked) return false;
            if (worst > WorstM) { WorstM = worst; WorstAt = worstAt; }
            return true;
        }

        /// <summary>A mesh's own bytes, from the processor's copy or, in a player (a static batch leaves none), from the card.</summary>
        sealed class Raw
        {
            public int[] index;
            public bool fromGpu;
            byte[] data; int stride, posAt;
            VertexAttributeDescriptor[] layout;

            public static Raw Of(Mesh m)
            {
                var layout = m.GetVertexAttributes();
                int posAt = m.GetVertexAttributeOffset(VertexAttribute.Position);
                if (m.vertexBufferCount != 1 || posAt < 0 || m.GetVertexAttributeFormat(VertexAttribute.Position) != VertexAttributeFormat.Float32) return null;
                var o = new Raw { layout = layout, stride = m.GetVertexBufferStride(0), posAt = posAt };
                bool cpu = m.isReadable && !ForceGpu;
                if (!cpu && (Application.isMobilePlatform || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)) return null;
                o.data = new byte[m.vertexCount * o.stride];
                if (cpu)
                {
                    using (var a = Mesh.AcquireReadOnlyMeshData(m)) a[0].GetVertexData<byte>(0).CopyTo(o.data);
                    var all = new List<int>();
                    for (int s = 0; s < m.subMeshCount; s++)
                    {
                        var d = m.GetSubMesh(s);
                        while (all.Count < d.indexStart + d.indexCount) all.Add(0);
                        var t = m.GetIndices(s, false);
                        for (int k = 0; k < t.Length; k++) all[d.indexStart + k] = t[k];
                    }
                    o.index = all.ToArray();
                    return o;
                }
                o.fromGpu = true;
                using (var vb = m.GetVertexBuffer(0)) { if (vb == null || (long)vb.count * vb.stride < o.data.Length) return null; vb.GetData(o.data, 0, 0, o.data.Length); }
                using (var ib = m.GetIndexBuffer())
                {
                    if (ib == null) return null;
                    var raw = new byte[ib.count * ib.stride];
                    ib.GetData(raw);
                    bool wide = m.indexFormat == IndexFormat.UInt32;
                    o.index = new int[raw.Length / (wide ? 4 : 2)];
                    for (int k = 0; k < o.index.Length; k++) o.index[k] = wide ? BitConverter.ToInt32(raw, 4 * k) : BitConverter.ToUInt16(raw, 2 * k);
                }
                // what came back must be this mesh: its corners inside its own bounds, not a block of zeros
                var b = m.bounds; b.Expand(2f); int seen = 0;
                for (int k = 0; k < m.vertexCount; k += Mathf.Max(1, m.vertexCount / 64)) { if (!b.Contains(o.At(k))) return null; if (o.At(k) != Vector3.zero) seen++; }
                return seen > 0 ? o : null;
            }

            public Vector3 At(int v)
            {
                int k = v * stride + posAt;
                return new Vector3(BitConverter.ToSingle(data, k), BitConverter.ToSingle(data, k + 4), BitConverter.ToSingle(data, k + 8));
            }

            public Mesh Copy(List<int> tris, string name)
            {
                var to = new Dictionary<int, int>();
                var t = new int[tris.Count];
                for (int k = 0; k < t.Length; k++)
                {
                    if (!to.TryGetValue(tris[k], out int n)) to[tris[k]] = n = to.Count;
                    t[k] = n;
                }
                var bytes = new byte[to.Count * stride];
                foreach (var kv in to) Buffer.BlockCopy(data, kv.Key * stride, bytes, kv.Value * stride, stride);
                var m = new Mesh { name = name };
                m.SetVertexBufferParams(to.Count, layout);
                m.SetVertexBufferData(bytes, 0, 0, bytes.Length);
                m.indexFormat = to.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
                m.SetTriangles(t, 0);
                m.RecalculateBounds();
                return m;
            }
        }
    }
}
