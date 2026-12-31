using System.Collections.Generic;
using System.IO;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing.People
{
    // THE PANES ALONE (12-31): the three passes that open a car's glass drew the whole shell each, 10,000 to 16,000 triangles, for the 400 to 1,500 that
    // carry glass. Which ones do is read off the shell and its mask in the editor (DriverShots, PSX_DRV_PARTS=cut) and kept in Resources/CarPanes.bytes:
    // a build has the shells' corners but not the mask's. A mesh the file does not know (a door or a hatch that is a piece of its own, a shell
    // that was changed since) is drawn whole, as before.
    public sealed partial class Drivers
    {
        /// <summary>TOOLS: 0 all of it, 1 the panes' passes alone, 2 he and his seats alone, 3 all of it with whole shells for the panes.</summary>
        public static int Part;

        static Dictionary<(string key, int tris, int corners), byte[]> cuts; static readonly Dictionary<(Mesh, string), Mesh> cutOf = new Dictionary<(Mesh, string), Mesh>();

        public static void ReadCuts(byte[] file)
        {
            cuts = new Dictionary<(string, int, int), byte[]>(); foreach (var m in cutOf.Values) if (m != null) Object.Destroy(m); cutOf.Clear(); if (file == null || file.Length < 4) return;
            using (var r = new BinaryReader(new MemoryStream(file))) for (int n = r.ReadInt32(); n > 0; n--) { string key = r.ReadString(); int tris = r.ReadInt32(), corners = r.ReadInt32(); cuts[(key, tris, corners)] = r.ReadBytes((tris + 7) / 8); }
        }

        /// <summary>The triangles of a shell that carry glass, corner for corner as the shell has them; the shell itself where that is not known.</summary>
        static Mesh Cut(string key, Mesh whole)
        {
            if (whole == null || Part == 3) return whole; if (cutOf.TryGetValue((whole, key), out var had)) return had != null ? had : whole;
            if (cuts == null) { var t = Resources.Load<TextAsset>("CarPanes"); ReadCuts(t != null ? t.bytes : null); }
            Mesh made = null; if (whole.isReadable && whole.subMeshCount == 1 && cuts.TryGetValue((key, (int)whole.GetIndexCount(0) / 3, whole.vertexCount), out var bits)) made = Few(whole, bits);
            cutOf[(whole, key)] = made; return made != null ? made : whole;
        }

        static Mesh Few(Mesh whole, byte[] bits)
        {
            var t = whole.triangles; var to = new int[whole.vertexCount]; var used = new List<int>(); var few = new List<int>();
            for (int k = 0; k < t.Length; k += 3) if ((bits[k / 3 >> 3] >> (k / 3 & 7) & 1) != 0) for (int i = 0; i < 3; i++) { int v = t[k + i]; if (to[v] == 0) { used.Add(v); to[v] = used.Count; } few.Add(to[v] - 1); }
            if (few.Count == 0 || used.Count > 65535) return null;
            using (var from = Mesh.AcquireReadOnlyMeshData(whole))
            {
                var w = Mesh.AllocateWritableMeshData(1); var o = w[0]; o.SetVertexBufferParams(used.Count, whole.GetVertexAttributes());
                for (int s = 0; s < whole.vertexBufferCount; s++) { int st = whole.GetVertexBufferStride(s); var a = from[0].GetVertexData<byte>(s); var b = o.GetVertexData<byte>(s); for (int i = 0; i < used.Count; i++) NativeArray<byte>.Copy(a, used[i] * st, b, i * st, st); }
                o.SetIndexBufferParams(few.Count, IndexFormat.UInt16); var ix = o.GetIndexData<ushort>(); for (int i = 0; i < few.Count; i++) ix[i] = (ushort)few[i];
                o.subMeshCount = 1; o.SetSubMesh(0, new SubMeshDescriptor(0, few.Count), MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
                var m = new Mesh { name = whole.name + " panes", hideFlags = HideFlags.DontSave }; Mesh.ApplyAndDisposeWritableMeshData(w, m, MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices); m.bounds = whole.bounds; m.UploadMeshData(true); return m;
            }
        }
    }
}
