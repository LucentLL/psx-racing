using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing
{
    /// <summary>
    /// ONE PIECE OUT OF A BIGGER MESH (knock-1226): its triangles are blanked in the live mesh - a few dozen numbers of the index
    /// buffer, nothing else is written - and the same vertices, byte for byte, stand up as a mesh of their own round their own
    /// middle, so the piece looks the same in the paint's and the lamps' light. Main thread; the meshes are the game's own copies
    /// (made at run time or loaded with the scene), never an asset on disk.
    /// </summary>
    public static class KnockCut
    {
        const MeshUpdateFlags Quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers | MeshUpdateFlags.DontResetBoneBounds;
        static ushort[] zero16 = new ushort[512];
        static int[] zero32 = new int[512];
        /// <summary>The last hide and the last copy, ms on the main thread (the probe).</summary>
        public static double HideMs, CopyMs, WorstHideMs, WorstCopyMs;

        /// <summary>Its triangles gone from the mesh: every index 0, so each is a point. What stood there is kept for <see cref="Show"/>.</summary>
        public static void Hide(KnockThing t)
        {
            if (t.mesh == null || t.runs == null) return;
            double t0 = KnockWorld.Now;
            bool small = t.mesh.indexFormat == IndexFormat.UInt16;
            if (t.kept == null) t.kept = Read(t.mesh, t.runs);
            foreach (var r in t.runs)
            {
                if (small)
                {
                    if (zero16.Length < r.count) zero16 = new ushort[r.count * 2];
                    t.mesh.SetIndexBufferData(zero16, 0, r.start, r.count, Quiet);
                }
                else
                {
                    if (zero32.Length < r.count) zero32 = new int[r.count * 2];
                    t.mesh.SetIndexBufferData(zero32, 0, r.start, r.count, Quiet);
                }
            }
            HideMs = KnockWorld.Now - t0; WorstHideMs = System.Math.Max(WorstHideMs, HideMs);
        }

        /// <summary>...and back again.</summary>
        public static void Show(KnockThing t)
        {
            if (t.mesh == null || t.runs == null || t.kept == null) return;
            bool small = t.mesh.indexFormat == IndexFormat.UInt16;
            for (int k = 0; k < t.runs.Length; k++)
            {
                var r = t.runs[k]; var a = t.kept[k];
                if (small)
                {
                    var b = new ushort[a.Length];
                    for (int i = 0; i < a.Length; i++) b[i] = (ushort)a[i];
                    t.mesh.SetIndexBufferData(b, 0, r.start, r.count, Quiet);
                }
                else t.mesh.SetIndexBufferData(a, 0, r.start, r.count, Quiet);
            }
            t.kept = null;
        }

        static int[][] Read(Mesh m, KnockRun[] runs)
        {
            var o = new int[runs.Length][];
            using (var all = Mesh.AcquireReadOnlyMeshData(m))
            {
                var d = all[0];
                bool small = d.indexFormat == IndexFormat.UInt16;
                NativeArray<ushort> s16 = small ? d.GetIndexData<ushort>() : default;
                NativeArray<uint> s32 = small ? default : d.GetIndexData<uint>();
                for (int k = 0; k < runs.Length; k++)
                {
                    var a = o[k] = new int[runs[k].count];
                    for (int i = 0; i < a.Length; i++) a[i] = small ? s16[runs[k].start + i] : (int)s32[runs[k].start + i];
                }
            }
            return o;
        }

        /// <summary>The piece as a mesh of its own round <paramref name="middle"/> (the mesh's own frame); its vertices there too, for
        /// the body's points. <paramref name="mats"/>: a material for each of its submeshes. <paramref name="m"/> is filled in, whatever it
        /// held before. Call before <see cref="Hide"/>. False when there is nothing of it.</summary>
        public static bool Copy(KnockThing t, Vector3 middle, List<Vector3> points, List<Material> mats, Mesh m)
        {
            double t0 = KnockWorld.Now;
            var src = t.mesh;
            if (t.kept == null) t.kept = Read(src, t.runs);
            int v0 = int.MaxValue, v1 = -1, ni = 0;
            foreach (var a in t.kept) { ni += a.Length; foreach (int i in a) { if (i < v0) v0 = i; if (i > v1) v1 = i; } }
            if (v1 < v0) return false;
            // the vertices of one sign lie together; the ones of a stage's sign in two groups (faces, posts): each used one once
            map.Clear(); used.Clear(); subs.Clear();
            foreach (var a in t.kept) foreach (int i in a) if (!map.ContainsKey(i)) { map[i] = used.Count; used.Add(i); }
            var att = src.GetVertexAttributes();
            m.Clear(false);
            m.SetVertexBufferParams(used.Count, att);
            using (var all = Mesh.AcquireReadOnlyMeshData(src))
            {
                var d = all[0];
                int ps = src.GetVertexAttributeStream(VertexAttribute.Position), po = src.GetVertexAttributeOffset(VertexAttribute.Position);
                for (int s = 0; s < d.vertexBufferCount; s++)
                {
                    int stride = d.GetVertexBufferStride(s);
                    if (stride <= 0) continue;
                    var from = d.GetVertexData<byte>(s);
                    var to = new NativeArray<byte>(used.Count * stride, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
                    for (int k = 0; k < used.Count; k++)
                    {
                        NativeArray<byte>.Copy(from, used[k] * stride, to, k * stride, stride);
                        if (s != ps) continue;
                        var cell = to.GetSubArray(k * stride + po, 12);
                        var p = cell.ReinterpretLoad<Vector3>(0);
                        points?.Add(p);
                        cell.ReinterpretStore(0, p - middle);
                    }
                    m.SetVertexBufferData(to, 0, 0, to.Length, s, Quiet);
                    to.Dispose();
                }
            }
            // one submesh for each material it had
            foreach (var r in t.runs) if (!subs.Contains(r.sub)) subs.Add(r.sub);
            m.SetIndexBufferParams(ni, IndexFormat.UInt16);
            m.subMeshCount = subs.Count;
            if (ixs.Length < ni) ixs = new ushort[ni * 2]; var ix = ixs; int at = 0;
            var desc = new SubMeshDescriptor[subs.Count];
            for (int s = 0; s < subs.Count; s++)
            {
                int a0 = at;
                for (int k = 0; k < t.runs.Length; k++) if (t.runs[k].sub == subs[s]) foreach (int i in t.kept[k]) ix[at++] = (ushort)map[i];
                desc[s] = new SubMeshDescriptor(a0, at - a0) { vertexCount = used.Count };
                mats?.Add(t.mats != null && subs[s] < t.mats.Length ? t.mats[subs[s]] : null);
            }
            m.SetIndexBufferData(ix, 0, 0, ni, Quiet);
            for (int s = 0; s < subs.Count; s++) m.SetSubMesh(s, desc[s], Quiet);
            m.RecalculateBounds();
            CopyMs = KnockWorld.Now - t0; WorstCopyMs = System.Math.Max(WorstCopyMs, CopyMs);
            return true;
        }
        static readonly Dictionary<int, int> map = new Dictionary<int, int>(256);
        static readonly List<int> used = new List<int>(256), subs = new List<int>(4);
        static ushort[] ixs = new ushort[1024];
    }
}
