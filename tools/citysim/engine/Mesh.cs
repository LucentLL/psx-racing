// CITYSIM: a mesh as plain managed arrays, with Unity's own reading rules (copies out, one index list a submesh).
using System;
using System.Collections.Generic;
using UnityEngine.Rendering;

namespace UnityEngine
{
    public sealed class Mesh : Object
    {
        public struct MeshDataArray { }   // (a field of the game has this type: without it Assembly.GetTypes throws, and the heights file cannot be written)
        Vector3[] v = new Vector3[0], n = new Vector3[0]; Vector4[] tg = new Vector4[0]; readonly Vector4[][] uvs = new Vector4[8][]; Vector2[] uv0; readonly int[] uvDim = new int[8];
        Color32[] c32; Color[] cf; int[][] sub = { new int[0] }; MeshTopology[] topo = { MeshTopology.Triangles }; Bounds box;
        public IndexFormat indexFormat { get; set; }
        public bool isReadable { get; private set; } = true;
        public Mesh() { }
        internal Mesh SimCopy()
        {
            var m = new Mesh { v = (Vector3[])v.Clone(), n = (Vector3[])n.Clone(), tg = (Vector4[])tg.Clone(), uv0 = (Vector2[])uv0?.Clone(), c32 = (Color32[])c32?.Clone(), cf = (Color[])cf?.Clone(), topo = (MeshTopology[])topo.Clone(), box = box, indexFormat = indexFormat };
            m.sub = new int[sub.Length][]; for (int i = 0; i < sub.Length; i++) m.sub[i] = (int[])sub[i].Clone();
            for (int i = 0; i < 8; i++) { m.uvs[i] = (Vector4[])uvs[i]?.Clone(); m.uvDim[i] = uvDim[i]; }
            return m;
        }
        public void Clear() => Clear(true);
        public void Clear(bool keepVertexLayout) { v = new Vector3[0]; n = new Vector3[0]; tg = new Vector4[0]; uv0 = null; c32 = null; cf = null; for (int i = 0; i < 8; i++) { uvs[i] = null; uvDim[i] = 0; } sub = new[] { new int[0] }; topo = new[] { MeshTopology.Triangles }; box = default; }
        public int vertexCount => v.Length;
        public Bounds bounds { get => box; set => box = value; }
        public void MarkDynamic() { }
        public void Optimize() { }
        public void OptimizeIndexBuffers() { }
        public void OptimizeReorderVertexBuffer() { }
        public void MarkModified() { }
        public void UploadMeshData(bool markNoLongerReadable) { if (markNoLongerReadable) isReadable = false; }
        static T[] Take<T>(T[] a, int s, int c) { var r = new T[c]; Array.Copy(a, s, r, 0, c); return r; }
        static void Fill<T>(List<T> l, T[] a) { l.Clear(); if (a != null) l.AddRange(a); }

        // ---- vertices, normals, tangents
        public Vector3[] vertices { get => (Vector3[])v.Clone(); set => SetV((Vector3[])value?.Clone() ?? new Vector3[0]); }
        void SetV(Vector3[] a) { if (a.Length != v.Length) { if (n.Length != a.Length) n = new Vector3[0]; if (tg.Length != a.Length) tg = new Vector4[0]; } v = a; }
        public void SetVertices(List<Vector3> l) => SetV(l.ToArray());
        public void SetVertices(List<Vector3> l, int s, int c) => SetV(l.GetRange(s, c).ToArray());
        public void SetVertices(List<Vector3> l, int s, int c, MeshUpdateFlags f) => SetVertices(l, s, c);
        public void SetVertices(Vector3[] a) => SetV((Vector3[])a.Clone());
        public void SetVertices(Vector3[] a, int s, int c) => SetV(Take(a, s, c));
        public void SetVertices(Vector3[] a, int s, int c, MeshUpdateFlags f) => SetV(Take(a, s, c));
        public void GetVertices(List<Vector3> l) => Fill(l, v);
        public Vector3[] normals { get => (Vector3[])n.Clone(); set => n = (Vector3[])value?.Clone() ?? new Vector3[0]; }
        public void SetNormals(List<Vector3> l) => n = l.ToArray();
        public void SetNormals(Vector3[] a) => n = (Vector3[])a.Clone();
        public void SetNormals(Vector3[] a, int s, int c) => n = Take(a, s, c);
        public void SetNormals(Vector3[] a, int s, int c, MeshUpdateFlags f) => n = Take(a, s, c);
        public void GetNormals(List<Vector3> l) => Fill(l, n);
        public Vector4[] tangents { get => (Vector4[])tg.Clone(); set => tg = (Vector4[])value?.Clone() ?? new Vector4[0]; }
        public void SetTangents(List<Vector4> l) => tg = l.ToArray();
        public void SetTangents(Vector4[] a) => tg = (Vector4[])a.Clone();
        public void SetTangents(Vector4[] a, int s, int c) => tg = Take(a, s, c);
        public void GetTangents(List<Vector4> l) => Fill(l, tg);
        public void RecalculateTangents() { }

        // ---- UVs
        Vector2[] Get2(int ch) { if (ch == 0 && uv0 != null) return (Vector2[])uv0.Clone(); var a = uvs[ch]; if (a == null) return new Vector2[0]; var r = new Vector2[a.Length]; for (int i = 0; i < r.Length; i++) r[i] = new Vector2(a[i].x, a[i].y); return r; }
        Vector4[] Get4(int ch) { if (ch == 0 && uv0 != null) { var q = new Vector4[uv0.Length]; for (int i = 0; i < q.Length; i++) q[i] = new Vector4(uv0[i].x, uv0[i].y, 0f, 0f); return q; } return uvs[ch] == null ? new Vector4[0] : (Vector4[])uvs[ch].Clone(); }
        void Set2(int ch, Vector2[] a)
        {
            uvs[ch] = null; uvDim[ch] = a == null || a.Length == 0 ? 0 : 2;
            if (ch == 0) { uv0 = uvDim[0] == 0 ? null : a; return; }
            if (uvDim[ch] == 0) return;
            var r = new Vector4[a.Length]; for (int i = 0; i < r.Length; i++) r[i] = new Vector4(a[i].x, a[i].y, 0f, 0f); uvs[ch] = r;
        }
        void Set4(int ch, Vector4[] a, int d) { if (ch == 0) uv0 = null; bool none = a == null || a.Length == 0; uvs[ch] = none ? null : a; uvDim[ch] = none ? 0 : d; }
        static Vector4[] Up(List<Vector3> l) { var r = new Vector4[l.Count]; for (int i = 0; i < r.Length; i++) r[i] = new Vector4(l[i].x, l[i].y, l[i].z, 0f); return r; }
        public Vector2[] uv { get => Get2(0); set => Set2(0, (Vector2[])value?.Clone()); }
        public Vector2[] uv2 { get => Get2(1); set => Set2(1, value); }
        public Vector2[] uv3 { get => Get2(2); set => Set2(2, value); }
        public Vector2[] uv4 { get => Get2(3); set => Set2(3, value); }
        public Vector2[] uv5 { get => Get2(4); set => Set2(4, value); }
        public Vector2[] uv6 { get => Get2(5); set => Set2(5, value); }
        public Vector2[] uv7 { get => Get2(6); set => Set2(6, value); }
        public Vector2[] uv8 { get => Get2(7); set => Set2(7, value); }
        public void SetUVs(int ch, List<Vector2> l) => Set2(ch, l.ToArray());
        public void SetUVs(int ch, List<Vector2> l, int s, int c) => Set2(ch, l.GetRange(s, c).ToArray());
        public void SetUVs(int ch, List<Vector3> l) => Set4(ch, Up(l), 3);
        public void SetUVs(int ch, List<Vector4> l) => Set4(ch, l.ToArray(), 4);
        public void SetUVs(int ch, Vector2[] a) => Set2(ch, (Vector2[])a?.Clone());
        public void SetUVs(int ch, Vector2[] a, int s, int c) => Set2(ch, Take(a, s, c));
        public void SetUVs(int ch, Vector2[] a, int s, int c, MeshUpdateFlags f) => Set2(ch, Take(a, s, c));
        public void SetUVs(int ch, Vector3[] a) => Set4(ch, Up(new List<Vector3>(a)), 3);
        public void SetUVs(int ch, Vector3[] a, int s, int c) => Set4(ch, Up(new List<Vector3>(Take(a, s, c))), 3);
        public void SetUVs(int ch, Vector4[] a) => Set4(ch, (Vector4[])a?.Clone(), 4);
        public void SetUVs(int ch, Vector4[] a, int s, int c) => Set4(ch, Take(a, s, c), 4);
        public void SetUVs(int ch, Vector4[] a, int s, int c, MeshUpdateFlags f) => Set4(ch, Take(a, s, c), 4);
        public void GetUVs(int ch, List<Vector2> l) => Fill(l, Get2(ch));
        public void GetUVs(int ch, List<Vector3> l) { l.Clear(); foreach (var q in Get4(ch)) l.Add(new Vector3(q.x, q.y, q.z)); }
        public void GetUVs(int ch, List<Vector4> l) => Fill(l, Get4(ch));

        // ---- colours (bytes unless they were set as floats, as Unity stores them)
        static byte B(float f) => (byte)(f <= 0f ? 0 : f >= 1f ? 255 : (int)(f * 255f + 0.5f));
        public Color32[] colors32
        {
            get { if (c32 != null) return (Color32[])c32.Clone(); if (cf == null) return new Color32[0]; var r = new Color32[cf.Length]; for (int i = 0; i < r.Length; i++) r[i] = new Color32(B(cf[i].r), B(cf[i].g), B(cf[i].b), B(cf[i].a)); return r; }
            set => SetColors(value ?? new Color32[0]);
        }
        public Color[] colors
        {
            get { if (cf != null) return (Color[])cf.Clone(); if (c32 == null) return new Color[0]; var r = new Color[c32.Length]; for (int i = 0; i < r.Length; i++) r[i] = c32[i]; return r; }
            set => SetColors(value ?? new Color[0]);
        }
        public void SetColors(List<Color32> l) { cf = null; c32 = l.Count == 0 ? null : l.ToArray(); }
        public void SetColors(List<Color> l) { c32 = null; cf = l.Count == 0 ? null : l.ToArray(); }
        public void SetColors(Color32[] a) { cf = null; c32 = a.Length == 0 ? null : (Color32[])a.Clone(); }
        public void SetColors(Color[] a) { c32 = null; cf = a.Length == 0 ? null : (Color[])a.Clone(); }
        public void SetColors(Color32[] a, int s, int c) { cf = null; c32 = c == 0 ? null : Take(a, s, c); }
        public void SetColors(Color32[] a, int s, int c, MeshUpdateFlags f) => SetColors(a, s, c);
        public void SetColors(Color[] a, int s, int c) { c32 = null; cf = c == 0 ? null : Take(a, s, c); }
        public void GetColors(List<Color32> l) => Fill(l, colors32);
        public void GetColors(List<Color> l) => Fill(l, colors);

        // ---- indices
        public int subMeshCount
        {
            get => sub.Length;
            set { int o = sub.Length; if (value == o) return; Array.Resize(ref sub, value); Array.Resize(ref topo, value); for (int i = o; i < value; i++) { sub[i] = new int[0]; topo[i] = MeshTopology.Triangles; } }
        }
        void SetI(int[] ix, int s, MeshTopology t, bool calc, int baseVertex)
        {
            if (s < 0 || s >= sub.Length) { Debug.LogError("Failed setting triangles. Submesh index is out of bounds."); return; }
            if (baseVertex != 0) for (int i = 0; i < ix.Length; i++) ix[i] += baseVertex;
            sub[s] = ix; topo[s] = t; if (calc) RecalculateBounds();
        }
        public int[] triangles
        {
            get
            {
                if (sub.Length == 1) return topo[0] == MeshTopology.Triangles ? (int[])sub[0].Clone() : new int[0];
                int c = 0; for (int i = 0; i < sub.Length; i++) if (topo[i] == MeshTopology.Triangles) c += sub[i].Length;
                var r = new int[c]; c = 0;
                for (int i = 0; i < sub.Length; i++) if (topo[i] == MeshTopology.Triangles) { Array.Copy(sub[i], 0, r, c, sub[i].Length); c += sub[i].Length; }
                return r;
            }
            set { subMeshCount = 1; SetI((int[])value?.Clone() ?? new int[0], 0, MeshTopology.Triangles, true, 0); }
        }
        public int[] GetTriangles(int s) => GetTriangles(s, true);
        public int[] GetTriangles(int s, bool applyBaseVertex) => s < 0 || s >= sub.Length || topo[s] != MeshTopology.Triangles ? new int[0] : (int[])sub[s].Clone();
        public void GetTriangles(List<int> l, int s) => Fill(l, GetTriangles(s));
        public void GetTriangles(List<int> l, int s, bool applyBaseVertex) => Fill(l, GetTriangles(s));
        public int[] GetIndices(int s) => (int[])sub[s].Clone();
        public void GetIndices(List<int> l, int s) => Fill(l, sub[s]);
        public void GetIndices(List<int> l, int s, bool applyBaseVertex) => Fill(l, sub[s]);
        public uint GetIndexCount(int s) => (uint)sub[s].Length;
        public uint GetIndexStart(int s) { uint c = 0; for (int i = 0; i < s; i++) c += (uint)sub[i].Length; return c; }
        public uint GetBaseVertex(int s) => 0;
        public MeshTopology GetTopology(int s) => topo[s];
        public SubMeshDescriptor GetSubMesh(int s) => new SubMeshDescriptor((int)GetIndexStart(s), sub[s].Length, topo[s]);
        public void SetTriangles(int[] a, int s) => SetI((int[])a.Clone(), s, MeshTopology.Triangles, true, 0);
        public void SetTriangles(int[] a, int s, bool calculateBounds) => SetI((int[])a.Clone(), s, MeshTopology.Triangles, calculateBounds, 0);
        public void SetTriangles(int[] a, int s, bool calculateBounds, int baseVertex) => SetI((int[])a.Clone(), s, MeshTopology.Triangles, calculateBounds, baseVertex);
        public void SetTriangles(int[] a, int st, int c, int s, bool calculateBounds, int baseVertex) => SetI(Take(a, st, c), s, MeshTopology.Triangles, calculateBounds, baseVertex);
        public void SetTriangles(ushort[] a, int st, int c, int s, bool calculateBounds, int baseVertex) { var r = new int[c]; for (int i = 0; i < c; i++) r[i] = a[st + i]; SetI(r, s, MeshTopology.Triangles, calculateBounds, baseVertex); }
        public void SetTriangles(List<int> l, int s) => SetI(l.ToArray(), s, MeshTopology.Triangles, true, 0);
        public void SetTriangles(List<int> l, int s, bool calculateBounds) => SetI(l.ToArray(), s, MeshTopology.Triangles, calculateBounds, 0);
        public void SetTriangles(List<int> l, int s, bool calculateBounds, int baseVertex) => SetI(l.ToArray(), s, MeshTopology.Triangles, calculateBounds, baseVertex);
        public void SetTriangles(List<int> l, int st, int c, int s, bool calculateBounds, int baseVertex) => SetI(l.GetRange(st, c).ToArray(), s, MeshTopology.Triangles, calculateBounds, baseVertex);
        public void SetIndices(int[] a, MeshTopology t, int s) => SetI((int[])a.Clone(), s, t, true, 0);
        public void SetIndices(int[] a, MeshTopology t, int s, bool calculateBounds) => SetI((int[])a.Clone(), s, t, calculateBounds, 0);
        public void SetIndices(int[] a, MeshTopology t, int s, bool calculateBounds, int baseVertex) => SetI((int[])a.Clone(), s, t, calculateBounds, baseVertex);
        public void SetIndices(int[] a, int st, int c, MeshTopology t, int s, bool calculateBounds, int baseVertex) => SetI(Take(a, st, c), s, t, calculateBounds, baseVertex);
        public void SetIndices(ushort[] a, int st, int c, MeshTopology t, int s, bool calculateBounds, int baseVertex) { var r = new int[c]; for (int i = 0; i < c; i++) r[i] = a[st + i]; SetI(r, s, t, calculateBounds, baseVertex); }
        public void SetIndices(List<int> l, MeshTopology t, int s) => SetI(l.ToArray(), s, t, true, 0);
        public void SetIndices(List<int> l, MeshTopology t, int s, bool calculateBounds, int baseVertex) => SetI(l.ToArray(), s, t, calculateBounds, baseVertex);
        public void SetSubMesh(int i, SubMeshDescriptor d, MeshUpdateFlags f) { }

        public void RecalculateBounds() => RecalculateBounds(MeshUpdateFlags.Default);
        public void RecalculateBounds(MeshUpdateFlags f)
        {
            if (v.Length == 0) { box = default; return; }
            float ax = float.PositiveInfinity, ay = ax, az = ax, bx = float.NegativeInfinity, by = bx, bz = bx;
            foreach (var p in v) { if (p.x < ax) ax = p.x; if (p.y < ay) ay = p.y; if (p.z < az) az = p.z; if (p.x > bx) bx = p.x; if (p.y > by) by = p.y; if (p.z > bz) bz = p.z; }
            box = new Bounds(new Vector3((ax + bx) * 0.5f, (ay + by) * 0.5f, (az + bz) * 0.5f), new Vector3(bx - ax, by - ay, bz - az));
        }
        public void RecalculateNormals() => RecalculateNormals(MeshUpdateFlags.Default);
        public void RecalculateNormals(MeshUpdateFlags f)
        {
            n = new Vector3[v.Length];
            for (int s = 0; s < sub.Length; s++)
                if (topo[s] == MeshTopology.Triangles)
                {
                    var t = sub[s];
                    for (int i = 0; i + 2 < t.Length; i += 3) { var k = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]); n[t[i]] += k; n[t[i + 1]] += k; n[t[i + 2]] += k; }
                }
            for (int i = 0; i < n.Length; i++) n[i] = n[i].normalized;
        }
        public bool HasVertexAttribute(VertexAttribute a)
        {
            switch (a) { case VertexAttribute.Position: return v.Length > 0; case VertexAttribute.Normal: return n.Length > 0; case VertexAttribute.Tangent: return tg.Length > 0; case VertexAttribute.Color: return c32 != null || cf != null; }
            int ch = (int)a - (int)VertexAttribute.TexCoord0; return ch >= 0 && ch < 8 && uvDim[ch] > 0;
        }
        public VertexAttributeFormat GetVertexAttributeFormat(VertexAttribute a) => a == VertexAttribute.Color && c32 != null ? VertexAttributeFormat.UNorm8 : VertexAttributeFormat.Float32;
        public int GetVertexAttributeDimension(VertexAttribute a)
        {
            if (!HasVertexAttribute(a)) return 0;
            switch (a) { case VertexAttribute.Position: case VertexAttribute.Normal: return 3; case VertexAttribute.Tangent: case VertexAttribute.Color: return 4; }
            return uvDim[(int)a - (int)VertexAttribute.TexCoord0];
        }
        public void SetVertexBufferParams(int c, params VertexAttributeDescriptor[] a) => throw new NotSupportedException("citysim: Mesh.SetVertexBufferParams");
        public void CombineMeshes(CombineInstance[] c, bool mergeSubMeshes, bool useMatrices) => CombineMeshes(c, mergeSubMeshes, useMatrices, false);
        public void CombineMeshes(CombineInstance[] c, bool mergeSubMeshes, bool useMatrices, bool hasLightmapData)
        {
            var V = new List<Vector3>(); var N = new List<Vector3>(); var U = new List<Vector2>(); var C = new List<Color32>(); var T = new List<int[]>();
            foreach (var k in c)
            {
                int b = V.Count; var m = k.mesh; if (m == null) continue; var mv = m.v;
                foreach (var p in mv) V.Add(useMatrices ? k.transform.MultiplyPoint3x4(p) : p);
                for (int i = 0; i < mv.Length; i++) N.Add(i < m.n.Length ? useMatrices ? k.transform.MultiplyVector(m.n[i]).normalized : m.n[i] : Vector3.up);
                var mu = m.uv; for (int i = 0; i < mv.Length; i++) U.Add(i < mu.Length ? mu[i] : Vector2.zero);
                var mc = m.colors32; for (int i = 0; i < mv.Length; i++) C.Add(i < mc.Length ? mc[i] : new Color32(255, 255, 255, 255));
                var t = (int[])m.sub[k.subMeshIndex].Clone(); for (int i = 0; i < t.Length; i++) t[i] += b; T.Add(t);
            }
            Clear(); v = V.ToArray(); n = N.ToArray(); Set2(0, U.ToArray()); c32 = C.ToArray();
            if (mergeSubMeshes) { var all = new List<int>(); foreach (var t in T) all.AddRange(t); sub[0] = all.ToArray(); }
            else { subMeshCount = T.Count; for (int i = 0; i < T.Count; i++) sub[i] = T[i]; }
            RecalculateBounds();
        }
    }
    public struct CombineInstance { public Mesh mesh { get; set; } public int subMeshIndex { get; set; } public Matrix4x4 transform { get; set; } }
    public sealed class MeshFilter : Component { public Mesh sharedMesh { get; set; } public Mesh mesh { get => sharedMesh; set => sharedMesh = value; } }

    public class Renderer : Component
    {
        Material[] mats = new Material[1]; internal MaterialPropertyBlock simBlock;
        public bool enabled { get; set; } = true;
        public virtual Bounds bounds { get { var mf = simGo.GetComponent<MeshFilter>(); return mf == null || mf.sharedMesh == null ? new Bounds(transform.position, Vector3.zero) : CitySim.Native.Move(mf.sharedMesh.bounds, transform); } set { } }
        public bool isVisible => false;
        public Material sharedMaterial { get => mats.Length > 0 ? mats[0] : null; set { if (mats.Length == 0) mats = new Material[1]; mats[0] = value; } }
        public Material[] sharedMaterials { get => (Material[])mats.Clone(); set => mats = (Material[])value?.Clone() ?? new Material[0]; }
        public Material material { get => sharedMaterial; set => sharedMaterial = value; }
        public Material[] materials { get => sharedMaterials; set => sharedMaterials = value; }
        public void GetSharedMaterials(List<Material> l) { l.Clear(); l.AddRange(mats); }
        public void SetSharedMaterials(List<Material> l) => mats = l.ToArray();
        public void SetPropertyBlock(MaterialPropertyBlock b) => simBlock = b?.SimCopy();
        public void SetPropertyBlock(MaterialPropertyBlock b, int i) => simBlock = b?.SimCopy();
        public void GetPropertyBlock(MaterialPropertyBlock b) { b.SimTake(simBlock); }
        public bool HasPropertyBlock() => simBlock != null;
        public ShadowCastingMode shadowCastingMode { get; set; } = ShadowCastingMode.On;
        public bool receiveShadows { get; set; } = true;
        public LightProbeUsage lightProbeUsage { get; set; }
        public ReflectionProbeUsage reflectionProbeUsage { get; set; }
        public bool allowOcclusionWhenDynamic { get; set; }
        public uint renderingLayerMask { get; set; } = 1;
        public int sortingOrder { get; set; }
        public int lightmapIndex { get; set; } = -1;
        public int rendererPriority { get; set; }
        public bool forceRenderingOff { get; set; }
        public MotionVectorGenerationMode motionVectorGenerationMode { get; set; }
        public Bounds localBounds { get; set; }
    }
    public class MeshRenderer : Renderer { uint simUser; public uint GetShaderUserValue() => simUser; public void SetShaderUserValue(uint v) => simUser = v; }
    public class SkinnedMeshRenderer : Renderer { uint simUser; public uint GetShaderUserValue() => simUser; public void SetShaderUserValue(uint v) => simUser = v; public Mesh sharedMesh { get; set; } public Transform[] bones { get; set; } = new Transform[0]; }
}
