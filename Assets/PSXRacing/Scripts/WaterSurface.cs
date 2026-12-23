using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// One body of water's surface for <see cref="WaterBodies"/>: a grid of cells over its footprint, which cells hold
    /// water (null = all of them), the surface's height in each (null = one flat height) and its flow (null = still).
    /// Built by the stage builder from the water mesh it draws (serialized with the scene: a player's static batching
    /// leaves no mesh to read), or at runtime from a city tile's water mesh (<see cref="Build"/>).
    /// </summary>
    public class WaterSurface : MonoBehaviour
    {
        public float ox, oz, cell = 4f, baseY;
        public int cols, rows;
        /// <summary>One bit per cell: water drawn there. Null = every cell.</summary>
        public byte[] mask;
        /// <summary>The surface over <see cref="baseY"/> in cm per cell. Null = flat at baseY.</summary>
        public short[] dyCm;
        /// <summary>Flow per cell, x then z, in 0.05 m/s steps offset by 128. Null = still.</summary>
        public byte[] flow;

        [System.NonSerialized] internal readonly List<long> hashed = new List<long>();

        void OnEnable() => WaterBodies.Add(this);
        void OnDisable() => WaterBodies.Remove(this);

        public void SetFlat(Bounds b, float cellM)
        {
            WaterBodies.Remove(this);
            cell = cellM; ox = b.min.x; oz = b.min.z;
            cols = Mathf.Max(1, Mathf.CeilToInt(b.size.x / cell)); rows = Mathf.Max(1, Mathf.CeilToInt(b.size.z / cell));
            baseY = b.center.y; mask = null; dyCm = null; flow = null;
            if (isActiveAndEnabled) WaterBodies.Add(this);
        }

        /// <summary>A flat body from a ready mask, one bit a cell (StageWater: a lake from its outline).</summary>
        public void SetGrid(float gx, float gz, float cellM, int c, int r, float y, byte[] bits)
        {
            WaterBodies.Remove(this);
            ox = gx; oz = gz; cell = cellM; cols = c; rows = r; baseY = y; mask = bits; dyCm = null; flow = null;
            if (isActiveAndEnabled) WaterBodies.Add(this);
        }

        public bool Sample(float x, float z, out float y, out Vector2 f)
        {
            y = baseY; f = Vector2.zero;
            int c = Mathf.FloorToInt((x - ox) / cell), r = Mathf.FloorToInt((z - oz) / cell);
            if (c < 0 || r < 0 || c >= cols || r >= rows) return false;
            int i = r * cols + c;
            // (water3) none of the three = null when made at runtime, but an EMPTY array once it has been saved with a scene: Unity
            // writes no null arrays. The saved sea threw here at the first look, every step (Emerald Isle, 12-21 21:20).
            if (mask != null && mask.Length > 0 && (mask[i >> 3] & (1 << (i & 7))) == 0) return false;
            if (dyCm != null && dyCm.Length > 0) y = baseY + dyCm[i] * 0.01f;
            if (flow != null && flow.Length > 0) f = new Vector2((flow[2 * i] - 128) * 0.05f, (flow[2 * i + 1] - 128) * 0.05f);
            return true;
        }

        /// <summary>The grid from a water mesh: every cell whose centre lies in a triangle (or that holds a triangle
        /// smaller than a cell) holds water, at the triangle's height there; flow from the mesh's uv2 (the water
        /// contract: world x, z m/s) when it has one.</summary>
        public void Build(Mesh mesh, Matrix4x4 toWorld, float cellM)
        {
            // (review136) nobody asks for a grid while the water physics is off (LAB "waterphys", OLD by default): in play it
            // is worked out only then, so a city water tile's stand-up copies no mesh and makes no arrays for it
            if (Application.isPlaying && !WaterBodies.PhysicsOn)
            {
                waitMesh = mesh; waitTo = toWorld; waitCell = cellM;
                if (!waiting.Contains(this)) waiting.Add(this);
                return;
            }
            BuildNow(mesh, toWorld, cellM);
        }

        static readonly List<WaterSurface> waiting = new List<WaterSurface>();
        Mesh waitMesh; Matrix4x4 waitTo; float waitCell;

        /// <summary>(review136) The water physics was switched on: the grids that waited for it.</summary>
        internal static void BuildWaiting()
        {
            var l = waiting.ToArray();
            waiting.Clear();
            foreach (var s in l)
            {
                if (s == null) continue;
                var m = s.waitMesh; s.waitMesh = null;
                if (m != null && m.isReadable) s.BuildNow(m, s.waitTo, s.waitCell);
            }
        }

        void OnDestroy() => waiting.Remove(this);

        void BuildNow(Mesh mesh, Matrix4x4 toWorld, float cellM)
        {
            WaterBodies.Remove(this);
            cell = cellM;
            var v = mesh.vertices; var tri = mesh.triangles;
            var uv2 = new List<Vector2>(); mesh.GetUVs(1, uv2);
            bool hasFlow = uv2.Count == v.Length;
            if (hasFlow) { hasFlow = false; foreach (var u in uv2) if (u.sqrMagnitude > 1e-4f) { hasFlow = true; break; } }
            var w = new Vector3[v.Length];
            float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
            for (int i = 0; i < v.Length; i++)
            {
                w[i] = toWorld.MultiplyPoint3x4(v[i]);
                x0 = Mathf.Min(x0, w[i].x); x1 = Mathf.Max(x1, w[i].x); z0 = Mathf.Min(z0, w[i].z); z1 = Mathf.Max(z1, w[i].z);
                y0 = Mathf.Min(y0, w[i].y); y1 = Mathf.Max(y1, w[i].y);
            }
            if (v.Length == 0) { cols = rows = 0; return; }
            ox = x0; oz = z0; baseY = y0;
            cols = Mathf.Max(1, Mathf.CeilToInt((x1 - x0) / cell) + 1); rows = Mathf.Max(1, Mathf.CeilToInt((z1 - z0) / cell) + 1);
            int n = cols * rows;
            var m = new byte[(n + 7) >> 3];
            bool flat = y1 - y0 < 0.02f;
            var dy = flat ? null : new short[n];
            var fl = hasFlow ? new byte[2 * n] : null;
            if (fl != null) for (int i = 0; i < fl.Length; i++) fl[i] = 128;
            void Stamp(int c, int r, float y, Vector2 f)
            {
                if (c < 0 || r < 0 || c >= cols || r >= rows) return;
                int i = r * cols + c;
                m[i >> 3] |= (byte)(1 << (i & 7));
                if (dy != null) dy[i] = (short)Mathf.Clamp(Mathf.RoundToInt((y - y0) * 100f), short.MinValue, short.MaxValue);
                if (fl != null)
                {
                    fl[2 * i] = (byte)Mathf.Clamp(Mathf.RoundToInt(f.x / 0.05f) + 128, 0, 255);
                    fl[2 * i + 1] = (byte)Mathf.Clamp(Mathf.RoundToInt(f.y / 0.05f) + 128, 0, 255);
                }
            }
            for (int k = 0; k + 2 < tri.Length; k += 3)
            {
                int ia = tri[k], ib = tri[k + 1], ic = tri[k + 2];
                Vector3 a = w[ia], b = w[ib], cc = w[ic];
                Vector2 fa = hasFlow ? uv2[ia] : Vector2.zero, fb = hasFlow ? uv2[ib] : Vector2.zero, fc = hasFlow ? uv2[ic] : Vector2.zero;
                float d = (b.z - cc.z) * (a.x - cc.x) + (cc.x - b.x) * (a.z - cc.z);
                if (Mathf.Abs(d) < 1e-6f) continue;
                int c0 = Mathf.FloorToInt((Mathf.Min(a.x, Mathf.Min(b.x, cc.x)) - ox) / cell), c1 = Mathf.FloorToInt((Mathf.Max(a.x, Mathf.Max(b.x, cc.x)) - ox) / cell);
                int r0 = Mathf.FloorToInt((Mathf.Min(a.z, Mathf.Min(b.z, cc.z)) - oz) / cell), r1 = Mathf.FloorToInt((Mathf.Max(a.z, Mathf.Max(b.z, cc.z)) - oz) / cell);
                bool any = false;
                for (int r = r0; r <= r1; r++)
                    for (int c = c0; c <= c1; c++)
                    {
                        float px = ox + (c + 0.5f) * cell, pz = oz + (r + 0.5f) * cell;
                        float l1 = ((b.z - cc.z) * (px - cc.x) + (cc.x - b.x) * (pz - cc.z)) / d;
                        float l2 = ((cc.z - a.z) * (px - cc.x) + (a.x - cc.x) * (pz - cc.z)) / d;
                        float l3 = 1f - l1 - l2;
                        if (l1 < -1e-4f || l2 < -1e-4f || l3 < -1e-4f) continue;
                        Stamp(c, r, l1 * a.y + l2 * b.y + l3 * cc.y, fa * l1 + fb * l2 + fc * l3);
                        any = true;
                    }
                if (!any)
                {
                    Vector3 g = (a + b + cc) / 3f;
                    Stamp(Mathf.FloorToInt((g.x - ox) / cell), Mathf.FloorToInt((g.z - oz) / cell), g.y, (fa + fb + fc) / 3f);
                }
            }
            mask = m; dyCm = dy; flow = fl;
            if (isActiveAndEnabled) WaterBodies.Add(this);
        }
    }
}
