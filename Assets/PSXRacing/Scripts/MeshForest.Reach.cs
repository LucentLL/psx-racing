using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// NO DRAW FOR A LIST THAT HOLDS NOTHING (perf-1221, 2026-12-21). The GPU path issues one draw a species, level
    /// and submesh (a cutout two: its depth, then its colour), and the CPU decides which by CHUNK: a chunk is a
    /// 256 m city tile, so a tile under the car puts every species it holds into all four levels, wherever in the
    /// tile they stand. Measured in PC135 (race on C7, forest HIGH): 331 draws a frame, 207 with a plant in them, and
    /// the forest is 680 of the frame's 1,070 set-pass calls. An empty draw shows nothing and costs the same.
    ///
    /// Here each slot of the city's streamed forest is cut in 8 x 8 cells once (when it is filled, on first use), and a
    /// level is reached by a species only from a cell that (a) can hold a foot at that level's distance and (b) touches
    /// the very frustum the GPU cull tests the plants against. Both tests are the cull's own, taken wide (the cell's box
    /// of the plants' bounding spheres; a metre on every distance), so a list left out is one the cull leaves empty: the
    /// tour's "in lists no drawn chunk reached: 0 triangles" is the check, and must stay 0.
    ///
    /// LAB row "forestreach" (PSX_FOREST_FINEREACH): live. Off, nothing here runs. The mountain stages' forests keep the
    /// chunk rule (their chunks are small).
    /// </summary>
    public partial class MeshForest
    {
        public static bool FineReach = System.Environment.GetEnvironmentVariable("PSX_FOREST_FINEREACH") == "1";
        /// <summary>With it: the levels past MID without the depth pre-pass (one draw a cutout, not two). The picture is the
        /// same either way (the nearest leaf wins); a switch of its own because the two sides are paid in different places -
        /// a draw on the CPU, a little more shading on the card.</summary>
        public static bool FineReachPre = true;

        const int ReachSide = 8, ReachCells = ReachSide * ReachSide;
        struct ReachCell
        {
            public Vector3 foot0, foot1;    // the plants' origins
            public Vector3 body0, body1;    // their bounding spheres (mesh and far card)
            public ulong lo, hi;            // the species
        }
        ReachCell[] reachCell;
        bool[] reachBuilt;
        // per species at scale 1: how far a plant reaches sideways from its foot, down and up; how far its origin sits from its foot
        float[] spSide, spDown, spUp, spOff;

        void ReachSpecies()
        {
            int nv = variants.Length;
            spSide = new float[nv]; spDown = new float[nv]; spUp = new float[nv]; spOff = new float[nv];
            for (int v = 0; v < nv; v++)
            {
                var pre = variants[v].pre;
                float k = Mathf.Max(pre.GetColumn(0).magnitude, Mathf.Max(pre.GetColumn(1).magnitude, pre.GetColumn(2).magnitude));
                spOff[v] = ((Vector3)pre.GetColumn(3)).magnitude;
                void Take(Vector4 s)
                {
                    if (s.w <= 0f) return;
                    Vector3 c = pre.MultiplyPoint3x4(s);
                    float w = s.w * k;
                    spSide[v] = Mathf.Max(spSide[v], Mathf.Sqrt(c.x * c.x + c.z * c.z) + w);
                    spDown[v] = Mathf.Min(spDown[v], c.y - w);
                    spUp[v] = Mathf.Max(spUp[v], c.y + w);
                }
                Take(gpuInfos[v].sphere);
                Take(gpuInfos[v].impSphere);
            }
        }

        void ReachBuild(int slot)
        {
            reachBuilt[slot] = true;
            int at = slot * ReachCells;
            for (int k = at; k < at + ReachCells; k++) reachCell[k] = default;
            int i0 = slot * poolPer, i1 = i0 + poolPer;
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
            for (int i = i0; i < i1; i++)
            {
                var p = inst[i];
                if (p.x >= PoolNowhere.x * 0.5f) continue;     // an empty place in the slot
                if (p.x < x0) x0 = p.x; if (p.x > x1) x1 = p.x;
                if (p.z < z0) z0 = p.z; if (p.z > z1) z1 = p.z;
            }
            if (x1 < x0) return;
            float kx = ReachSide / Mathf.Max(1f, x1 - x0), kz = ReachSide / Mathf.Max(1f, z1 - z0);
            for (int i = i0; i < i1; i++)
            {
                var p = inst[i];
                if (p.x >= PoolNowhere.x * 0.5f) continue;
                int v = (int)instScaleVar[i].y;
                float s = instScaleVar[i].x;
                int cx = Mathf.Min(ReachSide - 1, (int)((p.x - x0) * kx)), cz = Mathf.Min(ReachSide - 1, (int)((p.z - z0) * kz));
                ref ReachCell c = ref reachCell[at + cz * ReachSide + cx];
                float off = spOff[v] * s, side = spSide[v] * s;
                var f0 = new Vector3(p.x - off, p.y - off, p.z - off); var f1 = new Vector3(p.x + off, p.y + off, p.z + off);
                var b0 = new Vector3(p.x - side, p.y + spDown[v] * s, p.z - side); var b1 = new Vector3(p.x + side, p.y + spUp[v] * s, p.z + side);
                if ((c.lo | c.hi) == 0UL) { c.foot0 = f0; c.foot1 = f1; c.body0 = b0; c.body1 = b1; }
                else
                {
                    c.foot0 = Vector3.Min(c.foot0, f0); c.foot1 = Vector3.Max(c.foot1, f1);
                    c.body0 = Vector3.Min(c.body0, b0); c.body1 = Vector3.Max(c.body1, b1);
                }
                if (v < 64) c.lo |= 1UL << v; else if (v < 128) c.hi |= 1UL << (v - 64);
            }
        }

        /// <summary>The cull's own five planes (GpuFrame's instPlanes) against a box.</summary>
        bool ReachSeen(in Vector3 b0, in Vector3 b1)
        {
            for (int k = 0; k < 5; k++)
            {
                var n = planeVec[k];
                float x = n.x >= 0f ? b1.x : b0.x, y = n.y >= 0f ? b1.y : b0.y, z = n.z >= 0f ? b1.z : b0.z;
                if (n.x * x + n.y * y + n.z * z + n.w < 0f) return false;
            }
            return true;
        }

        /// <summary>The reach masks again, by cells (128 kinds: the first two words of each level). After the chunk pass (its flags) and the cull's planes.</summary>
        void ReachFine(Vector3 eye)
        {
            if (reachCell == null) { reachCell = new ReachCell[chunks.Length * ReachCells]; reachBuilt = new bool[chunks.Length]; ReachSpecies(); }
            // where each level can be asked for: the level's own range and every species' hand-over band round it (the cull's
            // fade.z / fade.w), a metre wider
            float e0 = lod0To, e1 = lod1To, e2 = meshRange, s1 = lod0To, s2 = lod1To, s3 = meshRange;
            for (int v = 0; v < fadeOf.Length; v++)
            {
                var f = fadeOf[v]; var h = handOver[v];
                if (h[0]) { e0 = Mathf.Max(e0, f[0].w); s1 = Mathf.Min(s1, f[0].z); }
                if (h[1]) { e1 = Mathf.Max(e1, f[1].w); s2 = Mathf.Min(s2, f[1].z); }
                if (h[2]) { e2 = Mathf.Max(e2, f[2].w); s3 = Mathf.Min(s3, f[2].z); }
            }
            e0 = (e0 + 1f) * (e0 + 1f); e1 = (e1 + 1f) * (e1 + 1f); e2 = (e2 + 1f) * (e2 + 1f);
            s1 = Mathf.Max(0f, s1 - 1f); s2 = Mathf.Max(0f, s2 - 1f); s3 = Mathf.Max(0f, s3 - 1f);
            s1 *= s1; s2 *= s2; s3 *= s3;
            System.Array.Clear(reach, 0, reach.Length);
            for (int ci = 0; ci < chunkWorld.Length; ci++)
            {
                uint f = chunkFlag[ci];
                if (f != 1u && f != 2u) continue;
                bool farOnly = f == 2u;     // a far chunk: its canopy's far cards alone
                if (farOnly && ((chunkMask[ci * MaskW] & ~reach[3 * MaskW]) | (chunkMask[ci * MaskW + 1] & ~reach[3 * MaskW + 1])) == 0UL) continue;
                if (!reachBuilt[ci]) ReachBuild(ci);
                int at = ci * ReachCells;
                for (int k = at; k < at + ReachCells; k++)
                {
                    ref ReachCell c = ref reachCell[k];
                    ulong a = c.lo, z = c.hi;
                    if ((a | z) == 0UL) continue;
                    bool l0, l1, l2, l3;
                    if (farOnly) { l0 = l1 = l2 = false; l3 = true; }
                    else
                    {
                        float nx = Mathf.Max(0f, Mathf.Max(c.foot0.x - eye.x, eye.x - c.foot1.x)), ny = Mathf.Max(0f, Mathf.Max(c.foot0.y - eye.y, eye.y - c.foot1.y)),
                              nz = Mathf.Max(0f, Mathf.Max(c.foot0.z - eye.z, eye.z - c.foot1.z));
                        float fx = Mathf.Max(eye.x - c.foot0.x, c.foot1.x - eye.x), fy = Mathf.Max(eye.y - c.foot0.y, c.foot1.y - eye.y), fz = Mathf.Max(eye.z - c.foot0.z, c.foot1.z - eye.z);
                        float dn = nx * nx + ny * ny + nz * nz, df = fx * fx + fy * fy + fz * fz;
                        l0 = dn < e0; l1 = dn < e1 && df > s1; l2 = dn < e2 && df > s2; l3 = df > s3;
                    }
                    // nothing here that is not already asked for: no plane test
                    if (!((l0 && ((a & ~reach[0]) | (z & ~reach[1])) != 0UL) || (l1 && ((a & ~reach[MaskW]) | (z & ~reach[MaskW + 1])) != 0UL) ||
                          (l2 && ((a & ~reach[2 * MaskW]) | (z & ~reach[2 * MaskW + 1])) != 0UL) || (l3 && ((a & ~reach[3 * MaskW]) | (z & ~reach[3 * MaskW + 1])) != 0UL))) continue;
                    if (!ReachSeen(c.body0, c.body1)) continue;
                    if (l0) { reach[0] |= a; reach[1] |= z; }
                    if (l1) { reach[MaskW] |= a; reach[MaskW + 1] |= z; }
                    if (l2) { reach[2 * MaskW] |= a; reach[2 * MaskW + 1] |= z; }
                    if (l3) { reach[3 * MaskW] |= a; reach[3 * MaskW + 1] |= z; }
                }
            }
        }
    }
}
