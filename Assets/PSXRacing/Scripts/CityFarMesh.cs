using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing
{
    /// <summary>
    /// HOW THE FAR BUILDINGS' MESH REACHES THE GRAPHICS CARD (perf3-1225, 12-25; the owner on PC140: "Charlotte FPS bogged
    /// occasionally"). City/CityProxies keeps two merged meshes: one is drawn, the other is filled over some thirty frames,
    /// then they change places. Every write to the mesh goes through here, so that this can change without a new city bake.
    ///
    /// AS IT WAS (the switch OFF): a part is written into the mesh's copy in main memory, and the engine sends the WHOLE
    /// mesh in the first frame that draws it. In Uptown that is half a million corners and more, about every two seconds
    /// while he drives on: 188 such frames in 450 s of hidden drives, each about 10 ms longer than its neighbours.
    ///
    /// SENT AS IT IS WRITTEN (CityStandUp.FarStream): the part goes to the card in the frame that writes it, straight into
    /// the hidden mesh's buffers, and nothing is left to send when the meshes change places. The same corners, triangles
    /// and ranges, in the same frames; the picture is the same. The mesh's copy in main memory then holds nothing: only
    /// tools read it, and they run with the switch off (not in play, or without a card).
    ///
    /// What is chosen holds for a mesh's life (asked once, when it is made): the row counts from the next load on.
    /// </summary>
    public static class CityFarMesh
    {
        sealed class Card
        {
            public GraphicsBuffer v, i;
            public void Close() { v?.Dispose(); i?.Dispose(); v = i = null; }
        }

        /// <summary>The meshes that are sent part by part.</summary>
        static readonly Dictionary<Mesh, Card> cards = new Dictionary<Mesh, Card>();

        /// <summary>Corners a frame writes at least while a refill runs (then the chunk it is in ends). 16,384 are 0.85 MB
        /// and about 0.1 MB of triangles.</summary>
        public static int PartVerts = 16384;

        /// <summary>The triangles the old way (whole, about a tenth of the bytes), only the corners in parts: the way back,
        /// should the engine send a mesh's triangles anew when its ranges change.</summary>
        public static bool TrianglesWhole = System.Environment.GetEnvironmentVariable("PSX_FARSTREAM_TRI") == "0";

        // ---- numbers, for the checks ----
        public static int Parts { get; private set; }
        public static long Bytes { get; private set; }
        /// <summary>The largest single write, corners (a chunk is written whole).</summary>
        public static int LargestPart { get; private set; }

        /// <summary>Only where it has been thought through: Windows, Direct3D 11 or 12, a running game.</summary>
        static bool Can =>
            Application.isPlaying && !Application.isMobilePlatform &&
            (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Direct3D12 || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Direct3D11);

        public static bool Streamed(Mesh m) => m != null && cards.TryGetValue(m, out var c) && c.v != null;

        /// <summary>One of the two meshes has been made (empty still).</summary>
        public static void Made(Mesh m)
        {
            // (a mesh that is written once and drawn from the card's own memory: not marked as changing every frame)
            if (CityStandUp.FarStream && Can) cards[m] = new Card();
            else m.MarkDynamic();
        }

        /// <summary>Its buffers have been given their size (they only grow, and only before a refill's first part).</summary>
        public static void Sized(Mesh m, int capV, int capI)
        {
            if (!cards.TryGetValue(m, out var c)) return;
            c.Close();
            if (capV <= 0 || capI <= 0) return;
            m.UploadMeshData(false);   // the buffers on the card, empty
            c.v = m.GetVertexBuffer(0);
            c.i = m.GetIndexBuffer();
            if (c.v != null && c.i != null && c.v.count >= capV && c.i.count >= capI) return;
            Debug.LogWarning($"[CityFarMesh] {m.name}: no buffers to write to ({(c.v != null ? c.v.count : -1)} and {(c.i != null ? c.i.count : -1)} of {capV} and {capI}); sent in one piece, as before");
            c.Close();
            cards.Remove(m);
        }

        /// <summary>A chunk's corners, from corner <paramref name="at"/> on.</summary>
        public static void Vertices<T>(Mesh m, T[] v, int at, MeshUpdateFlags flags) where T : struct
        {
            if (cards.TryGetValue(m, out var c) && c.v != null)
            {
                c.v.SetData(v, 0, at, v.Length);
                Parts++; Bytes += (long)v.Length * c.v.stride;
                if (v.Length > LargestPart) LargestPart = v.Length;
            }
            else m.SetVertexBufferData(v, 0, at, v.Length, 0, flags);
        }

        /// <summary>The first <paramref name="n"/> of <paramref name="idx"/>, from index <paramref name="at"/> on.</summary>
        public static void Indices(Mesh m, int[] idx, int at, int n, MeshUpdateFlags flags)
        {
            if (!TrianglesWhole && cards.TryGetValue(m, out var c) && c.i != null)
            {
                c.i.SetData(idx, 0, at, n);
                Bytes += 4L * n;
            }
            else m.SetIndexBufferData(idx, 0, at, n, flags);
        }

        /// <summary>The refill is whole: which triangles belong to which material.</summary>
        public static void Ranges(Mesh m, SubMeshDescriptor[] d, int n, MeshUpdateFlags flags) => m.SetSubMeshes(d, 0, n, flags);

        /// <summary>The mesh is about to be destroyed.</summary>
        public static void Drop(Mesh m)
        {
            if (m is null || !cards.TryGetValue(m, out var c)) return;
            c.Close();
            cards.Remove(m);
        }
    }
}
