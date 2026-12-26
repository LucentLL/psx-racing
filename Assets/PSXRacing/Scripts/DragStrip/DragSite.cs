using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE DRAG STRIP'S SITE (dragstrip-1225; owner, 2026-12-25: a sanctioned drag strip in Concord to drive to, wait in line at
    /// and race on). Everything measured is made offline by tools/dragstrip/gen.py from one table (tools/dragstrip/layout.py) and
    /// read here from Resources/DragStrip/site.bytes: the site's own frame, the lawn's height and the distance to the paving on a
    /// 4 m grid, the city tiles it stands on, and its meshes in pieces.
    ///
    /// The frame: s = metres down the track from the start line, t = metres to the driver's right, both from the middle wall. Once
    /// read it is never written again, so any thread may ask it.
    /// </summary>
    public sealed class DragSite
    {
        public const string ResourcePath = "DragStrip/site";
        /// <summary>A quarter mile, m.</summary>
        public const float QuarterMile = 402.336f;
        /// <summary>The middles of the four lanes, t.</summary>
        public static readonly float[] Lanes = { -13.95f, -4.68f, 4.68f, 13.95f };

        public enum Kind : byte { Paving, Unused, Thing, Solid, Paint }
        public enum Mat : byte { Asphalt, Launch, Grip, Cast, Sand, Metal, Seat, Siding, Roof, Glass, Black, White, Yellow, Lens, Orange, Apron, Rubber, Fascia, Worn, Wall, Field, COUNT }

        public sealed class Piece
        {
            public Kind kind; public Vector3 at;
            public Vector3[] v, n; public Vector2[] uv; public int[] idx;
            public (Mat mat, int start, int count)[] subs;
        }
        public struct LampHead { public float s, t, y, aimS, aimT; }
        public struct Box { public float s, t, y, w, h, d; }
        public struct PoleMove { public float t, by, from, to; }
        public sealed class Path { public string name; public Vector3[] stY; }

        double x0, z0; float dx, dz;
        int ns, nt; float s0, t0, step, yMin;
        ushort[] lawn, ground; byte[] dist;
        float edgeA, edgeB;
        int tx0, tz0, tw, th; bool[] mine; Vector2Int[] tiles;
        public Vector2Int[] Tiles => tiles;
        public PoleMove[] Poles { get; private set; }
        public Piece[] Pieces { get; private set; }
        public LampHead[] Lamps { get; private set; }
        /// <summary>Where the floodlights are aimed: s, t, the light's height, and its strength in street lamps.</summary>
        public Vector4[] Pools { get; private set; }
        public Box[] Boxes { get; private set; }
        public Path[] Paths { get; private set; }

        /// <summary>Is a city tile one the site stands on? Three compares and a table: asked for every tile of the city.</summary>
        public bool Touches(int tx, int tz)
        {
            int i = tx - tx0, j = tz - tz0;
            return (uint)i < (uint)tw && (uint)j < (uint)th && mine[j * tw + i];
        }

        public Vector2 Strip(double x, double z) { double a = x - x0, b = z - z0; return new Vector2((float)(a * dx + b * dz), (float)(a * dz - b * dx)); }
        public Vector3 World(float s, float t, float y) => new Vector3((float)(x0 + dx * (double)s + dz * (double)t), y, (float)(z0 + dz * (double)s - dx * (double)t));
        /// <summary>Down the track, and to the right.</summary>
        public Vector3 Down => new Vector3(dx, 0f, dz);
        public Vector3 Right => new Vector3(dz, 0f, -dx);
        /// <summary>The boulevard's edge toward the site, s.</summary>
        public float RoadEdge(float t) => edgeA + edgeB * t;

        void Cell(float s, float t, out int k, out float u, out float v)
        {
            float a = Mathf.Clamp((s - s0) / step, 0f, ns - 1.001f), b = Mathf.Clamp((t - t0) / step, 0f, nt - 1.001f);
            int i = (int)a, j = (int)b; u = a - i; v = b - j; k = j * ns + i;
        }
        /// <summary>Metres to the site's paving: below 0 on it (to -20), at most 43 m away from it.</summary>
        public float Dist(float s, float t)
        {
            if (s < s0 || t < t0 || s > s0 + (ns - 1) * step || t > t0 + (nt - 1) * step) return 43f;
            Cell(s, t, out int k, out float u, out float v);
            return ((dist[k] * (1 - u) + dist[k + 1] * u) * (1 - v) + (dist[k + ns] * (1 - u) + dist[k + ns + 1] * u) * v) * 0.25f - 20f;
        }
        float Pick(ushort[] g, float s, float t)
        {
            Cell(s, t, out int k, out float u, out float v);
            float a = g[k], b = g[k + 1], c = g[k + ns], d = g[k + ns + 1];   // (the two triangles the rim is made of)
            return yMin + 0.002f * (u >= v ? a + u * (b - a) + v * (d - b) : a + v * (c - a) + u * (d - c));
        }
        /// <summary>The lawn's height round the site; on the paving, 5 cm under it.</summary>
        public float Lawn(float s, float t) => Pick(lawn, s, t);
        /// <summary>The city's own ground there when the site was measured.</summary>
        public float CityGround(float s, float t) => Pick(ground, s, t);
        public Vector3 LawnNormal(float s, float t)
        {
            const float E = 3f;
            float gs = (Lawn(s + E, t) - Lawn(s - E, t)) / (2 * E), gt = (Lawn(s, t + E) - Lawn(s, t - E)) / (2 * E);
            return new Vector3(-(gs * dx + gt * dz), 1f, -(gs * dz - gt * dx)).normalized;
        }
        public int GridS => ns;
        public int GridT => nt;
        public float Step => step;
        public Vector2 Node(int i, int j) => new Vector2(s0 + i * step, t0 + j * step);

        // ---- reading ---------------------------------------------------------------------------------------------
        byte[] raw; int piecesAt;
        /// <summary>The frame, the grids and the lists; the meshes wait for <see cref="ReadPieces"/>.</summary>
        public static DragSite Read(byte[] b)
        {
            var d = new DragSite { raw = b };
            using (var r = new BinaryReader(new MemoryStream(b, false)))
            {
                if (r.ReadUInt32() != 0x47415244u || r.ReadInt32() != 2) throw new IOException("not the drag strip's site");
                d.x0 = r.ReadDouble(); d.z0 = r.ReadDouble(); d.dx = (float)r.ReadDouble(); d.dz = (float)r.ReadDouble();
                d.ns = r.ReadInt32(); d.nt = r.ReadInt32(); d.s0 = r.ReadSingle(); d.t0 = r.ReadSingle(); d.step = r.ReadSingle(); d.yMin = r.ReadSingle();
                int n = d.ns * d.nt;
                d.lawn = Shorts(r, n); d.dist = r.ReadBytes(n); d.ground = Shorts(r, n);
                d.edgeA = r.ReadSingle(); d.edgeB = r.ReadSingle();
                d.Poles = new PoleMove[r.ReadInt32()];
                for (int i = 0; i < d.Poles.Length; i++) d.Poles[i] = new PoleMove { t = r.ReadSingle(), by = r.ReadSingle(), from = r.ReadSingle(), to = r.ReadSingle() };
                d.tiles = new Vector2Int[r.ReadInt32()];
                int ax = int.MaxValue, az = int.MaxValue, bx = int.MinValue, bz = int.MinValue;
                for (int i = 0; i < d.tiles.Length; i++)
                {
                    var q = d.tiles[i] = new Vector2Int(r.ReadInt32(), r.ReadInt32());
                    ax = Math.Min(ax, q.x); bx = Math.Max(bx, q.x); az = Math.Min(az, q.y); bz = Math.Max(bz, q.y);
                }
                d.tx0 = ax; d.tz0 = az; d.tw = bx - ax + 1; d.th = bz - az + 1; d.mine = new bool[d.tw * d.th];
                foreach (var q in d.tiles) d.mine[(q.y - az) * d.tw + q.x - ax] = true;
                d.piecesAt = (int)r.BaseStream.Position;
            }
            return d;
        }
        static ushort[] Shorts(BinaryReader r, int n) { var a = new ushort[n]; Buffer.BlockCopy(r.ReadBytes(n * 2), 0, a, 0, n * 2); return a; }

        /// <summary>The meshes' arrays, the lamps, the boxes and the paths (a worker). The file's bytes are let go.</summary>
        public void ReadPieces()
        {
            if (Pieces != null) return;
            using (var r = new BinaryReader(new MemoryStream(raw, false)))
            {
                r.BaseStream.Position = piecesAt;
                var ps = new Piece[r.ReadInt32()];
                for (int i = 0; i < ps.Length; i++)
                {
                    var p = ps[i] = new Piece { kind = (Kind)r.ReadByte(), at = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()) };
                    int n = r.ReadInt32(); p.v = new Vector3[n]; p.n = new Vector3[n]; p.uv = new Vector2[n];
                    for (int k = 0; k < n; k++) p.v[k] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    for (int k = 0; k < n; k++) { p.n[k] = new Vector3(r.ReadSByte(), r.ReadSByte(), r.ReadSByte()).normalized; r.ReadSByte(); }
                    for (int k = 0; k < n; k++) p.uv[k] = new Vector2(r.ReadSingle(), r.ReadSingle());
                    p.subs = new (Mat, int, int)[r.ReadInt32()]; int at = 0;
                    for (int k = 0; k < p.subs.Length; k++) { var m = (Mat)r.ReadByte(); int c = r.ReadInt32(); p.subs[k] = (m, at, c); at += c; }
                    p.idx = new int[at]; Buffer.BlockCopy(r.ReadBytes(at * 4), 0, p.idx, 0, at * 4);
                }
                Lamps = new LampHead[r.ReadInt32()];
                for (int i = 0; i < Lamps.Length; i++) Lamps[i] = new LampHead { s = r.ReadSingle(), t = r.ReadSingle(), y = r.ReadSingle(), aimS = r.ReadSingle(), aimT = r.ReadSingle() };
                Pools = new Vector4[r.ReadInt32()];
                for (int i = 0; i < Pools.Length; i++) Pools[i] = new Vector4(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                Boxes = new Box[r.ReadInt32()];
                for (int i = 0; i < Boxes.Length; i++) Boxes[i] = new Box { s = r.ReadSingle(), t = r.ReadSingle(), y = r.ReadSingle(), w = r.ReadSingle(), h = r.ReadSingle(), d = r.ReadSingle() };
                Paths = new Path[r.ReadInt32()];
                for (int i = 0; i < Paths.Length; i++)
                {
                    var p = Paths[i] = new Path { name = Encoding.ASCII.GetString(r.ReadBytes(r.ReadByte())) }; p.stY = new Vector3[r.ReadInt32()];
                    for (int k = 0; k < p.stY.Length; k++) p.stY[k] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                }
                Pieces = ps;
            }
            raw = null;
        }
    }
}
