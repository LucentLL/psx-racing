using System.Collections.Generic;
using PSXRacing.City;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE FLOOR OF A CITY WOOD (ground-1224; the owner, 12-24, slide 6: "Sections off road still regularly have sharp angles and
    /// random patches"). Under every tree of a wood's edge lay a square of bark mulch, 3.8 or 8.4 m, square to the map: side by
    /// side they made saw teeth, diamonds and single squares in the lawn.
    ///
    /// NOW ONE FLOOR A TILE. The trees of the wood give a smooth field, "metres inside the wood", on the ground's own lattice; small
    /// holes are closed, small islands dropped, and it ends before the pavement. The mesh carries the field in its vertex
    /// alpha and PSX/Lit (_WoodFloor) draws the edge: it wanders by a metre or two and thins out leaf by leaf into the grass, so the
    /// mesh's own triangles are never seen. The litter is blended over whatever ground lies under it (no copy of the lawn, no second
    /// lawn), it writes no depth, and the grass blades stop where it lies (PSX/LawnField).
    ///
    /// Run time only: no city bake. The litter is the owner's forest packs' leaf litter, as on the mountain stages
    /// (<see cref="WoodFloorSet"/>, made by the editor); a build without it wears the median beds' mulch as before, in the new shape.
    /// </summary>
    public static class WoodFloor
    {
        public static readonly bool Default = true;
        static bool on = Read("PSX_WOODFLOOR", Default);
        static bool Read(string k, bool d) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v != "0"; }
        /// <summary>LAB "woodfloor", live: false = OLD, a square under every tree.</summary>
        public static bool On
        {
            get => on;
            [UnityEngine.Scripting.Preserve] set { if (on == value) return; on = value; if (CityMeshTrees.Instance != null) CityMeshTrees.Instance.FloorsAgain(); }
        }

        /// <summary>The field's step (half a lattice cell, so every triangle lies in the ground's own) and how far past the tile it runs.</summary>
        const float Step = 4f; const int Over = 2, N = 64 + 2 * Over, W = N + 1;
        /// <summary>Metres the vertex alpha spans, 0 to 1 (the shader's own number: PSXWoodShare).</summary>
        public const float SpanM = 12f;
        /// <summary>Over the ground's lattice (m). The material's depth offset does the rest.</summary>
        const float LiftM = 0.035f;
        /// <summary>The kernels: how far a skirt tree's, a row tree's and a deep tree's floor reaches, and how softly they join (m).</summary>
        public static float SkirtM = 1.7f, RowM = 3.3f, DeepM = 3.0f, SoftM = 1.6f;
        /// <summary>The floor's edge stays this far off a pavement (m).</summary>
        public static float RoadM = 2.4f;
        /// <summary>An island under this is dropped, a hole under this is closed (m2).</summary>
        public static float IslandM2 = 90f, HoleM2 = 260f;

        static readonly float[] f = new float[W * W], h = new float[W * W];
        static readonly byte[] seen = new byte[W * W];
        static readonly int[] stack = new int[W * W], at = new int[W * W];
        static readonly HashSet<int> segs = new HashSet<int>();
        /// <summary>Milliseconds the floors have taken, and how many (tools).</summary>
        public static double BuildMs; public static int Built;

        static float KernelOf(in CityTrees.Tree t)
        {
            float s = t.stem;
            if (s == CityTrees.StemSkirt) return SkirtM;
            if (s == CityTrees.StemWallRow || s == CityTrees.StemPineRow || s == CityTrees.StemBackRow) return RowM;
            return s == CityTrees.StemCard ? DeepM : -1f;
        }

        /// <summary>The floor of tile (tx, tz) from the trees that stand on it, in the tile's own frame. The triangles it holds; 0: none.</summary>
        public static int Build(CityMap map, int tx, int tz, List<CityTrees.Tree> trees, List<CityTrees.Tree> more,
                                List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<Color32> c, List<int> t)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            v.Clear(); n.Clear(); uv.Clear(); c.Clear(); t.Clear();
            float x0 = tx * CityMeshes.TileSize - Over * Step, z0 = tz * CityMeshes.TileSize - Over * Step;
            System.Array.Clear(f, 0, f.Length);
            int planted = 0;
            for (int pass = 0; pass < 2; pass++)
            {
                var list = pass == 0 ? trees : more;
                if (list == null) continue;
                foreach (var tr in list)
                {
                    float r = KernelOf(tr);
                    if (r < 0f) continue;
                    planted++;
                    float reach = r + 3.5f * SoftM, fx = (tr.foot.x - x0) / Step, fz = (tr.foot.z - z0) / Step, fr = reach / Step;
                    int ia = Mathf.Max(0, Mathf.CeilToInt(fx - fr)), ib = Mathf.Min(N, Mathf.FloorToInt(fx + fr));
                    int ja = Mathf.Max(0, Mathf.CeilToInt(fz - fr)), jb = Mathf.Min(N, Mathf.FloorToInt(fz + fr));
                    for (int j = ja; j <= jb; j++)
                        for (int i = ia; i <= ib; i++)
                        {
                            float dx = (i - fx) * Step, dz = (j - fz) * Step, d = Mathf.Sqrt(dx * dx + dz * dz);
                            if (d < reach) f[j * W + i] += Mathf.Exp((r - d) / SoftM);
                        }
                }
            }
            if (planted == 0) return 0;
            const float Out = -SpanM * 0.5f;
            for (int k = 0; k < f.Length; k++) f[k] = f[k] > 1e-3f ? Mathf.Clamp(SoftM * Mathf.Log(f[k]), Out, -Out) : Out;
            KeepOffRoads(map, x0, z0);
            // holes first (a gap between two trees is no clearing), then islands
            Tidy(false, HoleM2); Tidy(true, IslandM2);
            // where it cannot be seen it is not drawn: the shader's edge wanders by less than this
            const float Seen = -1.9f, Full = 2.4f;
            for (int k = 0; k < at.Length; k++) at[k] = -1;
            int tris = 0;
            for (int j = 0; j < N; j += 2)
                for (int i = 0; i < N; i += 2)
                {
                    // a whole lattice cell inside the wood is the ground's own two triangles
                    bool full = true;
                    for (int q = 0; q < 9 && full; q++) full = f[(j + q / 3) * W + i + q % 3] >= Full;
                    if (full) { Quad(i, j, 2, map, x0, z0, tx, tz, v, n, uv, c, t); tris += 2; continue; }
                    for (int q = 0; q < 4; q++)
                    {
                        int a = i + (q & 1), b = j + (q >> 1), k = b * W + a;
                        if (f[k] < Seen && f[k + 1] < Seen && f[k + W] < Seen && f[k + W + 1] < Seen) continue;
                        Quad(a, b, 1, map, x0, z0, tx, tz, v, n, uv, c, t); tris += 2;
                    }
                }
            BuildMs += clock.Elapsed.TotalMilliseconds; Built++;
            return tris;
        }

        static void Quad(int i, int j, int s, CityMap map, float x0, float z0, int tx, int tz, List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<Color32> c, List<int> t)
        {
            int V(int a, int b)
            {
                int k = b * W + a;
                if (at[k] >= 0) return at[k];
                float x = x0 + a * Step, z = z0 + b * Step, y = CityMeshes.LatticeAt(map, x, z);
                // (the ground's slope over a lattice cell: the light the lawn round it has)
                float sx = CityMeshes.LatticeAt(map, x + Step, z) - CityMeshes.LatticeAt(map, x - Step, z), sz = CityMeshes.LatticeAt(map, x, z + Step) - CityMeshes.LatticeAt(map, x, z - Step);
                v.Add(new Vector3(x - tx * CityMeshes.TileSize, y + LiftM, z - tz * CityMeshes.TileSize));
                n.Add(new Vector3(-sx, 2f * Step, -sz).normalized);
                uv.Add(new Vector2(x, z));   // (metres: the material's tiling is its repeat)
                c.Add(new Color32(255, 255, 255, (byte)Mathf.Clamp(Mathf.RoundToInt((f[k] / SpanM + 0.5f) * 255f), 0, 255)));
                return at[k] = v.Count - 1;
            }
            int p00 = V(i, j), p10 = V(i + s, j), p01 = V(i, j + s), p11 = V(i + s, j + s);
            // (the lattice's diagonal, from the low corner to the high one: CityMeshes.LatticeY)
            t.Add(p00); t.Add(p01); t.Add(p11); t.Add(p00); t.Add(p11); t.Add(p10);
        }

        /// <summary>No litter on a pavement or its mown edge: the field falls to nothing <see cref="RoadM"/> off it.</summary>
        static void KeepOffRoads(CityMap map, float x0, float z0)
        {
            segs.Clear();
            var lo = new Vector2(x0, z0); float side = N * Step;
            map.EdgeSegsInRect(lo - Vector2.one * 20f, lo + Vector2.one * (side + 20f), segs);
            foreach (int packed in segs)
            {
                var e = map.edges[packed >> 12]; int si = packed & 0xFFF;
                if (e.tunnel) continue;
                Vector2 a = e.pts[si], b = e.pts[si + 1], d = b - a;
                float L2 = d.sqrMagnitude, hw = e.width * 0.5f + RoadM, r = hw + SpanM * 0.5f;
                int ia = Mathf.Max(0, Mathf.CeilToInt((Mathf.Min(a.x, b.x) - r - x0) / Step)), ib = Mathf.Min(N, Mathf.FloorToInt((Mathf.Max(a.x, b.x) + r - x0) / Step));
                int ja = Mathf.Max(0, Mathf.CeilToInt((Mathf.Min(a.y, b.y) - r - z0) / Step)), jb = Mathf.Min(N, Mathf.FloorToInt((Mathf.Max(a.y, b.y) + r - z0) / Step));
                for (int j = ja; j <= jb; j++)
                    for (int i = ia; i <= ib; i++)
                    {
                        int k = j * W + i;
                        if (f[k] <= -SpanM * 0.5f) continue;
                        var p = new Vector2(x0 + i * Step, z0 + j * Step);
                        float s = L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, d) / L2) : 0f;
                        float m = Vector2.Distance(p, a + d * s) - hw;
                        if (m >= f[k]) continue;
                        // (a road on a bridge over the wood shades it, it does not clear it)
                        if (e.YAt(e.s[si] + Mathf.Sqrt(L2) * s) - CityMeshes.LatticeAt(map, p.x, p.y) > 4.5f) continue;
                        f[k] = Mathf.Max(m, -SpanM * 0.5f);
                    }
            }
        }

        /// <summary>Islands of floor (<paramref name="island"/>) or holes in it smaller than this go. One that runs out of the tile's window is left.</summary>
        static void Tidy(bool island, float m2)
        {
            System.Array.Clear(seen, 0, seen.Length);
            int most = Mathf.CeilToInt(m2 / (Step * Step));
            for (int k0 = 0; k0 < f.Length; k0++)
            {
                if (seen[k0] != 0 || f[k0] > 0f != island) continue;
                int top = 0, count = 0; bool edge = false;
                stack[top++] = k0; seen[k0] = 1;
                int head = 0;   // (the stack is kept whole: it is the list of the part's nodes)
                while (head < top)
                {
                    int k = stack[head++], i = k % W, j = k / W;
                    count++;
                    if (i <= Over || j <= Over || i >= N - Over || j >= N - Over) edge = true;
                    if (i > 0) Go(k - 1); if (i < N) Go(k + 1); if (j > 0) Go(k - W); if (j < N) Go(k + W);
                }
                void Go(int k) { if (seen[k] == 0 && f[k] > 0f == island) { seen[k] = 1; stack[top++] = k; } }
                if (edge || count > most) continue;
                for (int q = 0; q < top; q++) f[stack[q]] = island ? -SpanM * 0.5f : 1.6f;
            }
        }

        // ---- what it wears ----
        static readonly int IdFloor = Shader.PropertyToID("_WoodFloor");
        static Material[] mats;
        static WoodFloorSet set; static bool looked;
        /// <summary>The floor's material in dress <paramref name="dress"/>; null under a full cover of snow (the snow lies on it).</summary>
        public static Material MaterialFor(int dress, bool patchy)
        {
            if (dress == Seasons.DressSnow) return null;
            if (mats == null || (mats.Length > 0 && mats[0] == null && mats[1] == null && mats[2] == null && mats[3] == null)) mats = new Material[4];
            dress = Mathf.Clamp(dress, 0, 3);
            var m = mats[dress];
            if (m == null)
            {
                if (!looked) { looked = true; set = Resources.Load<WoodFloorSet>(WoodFloorSet.ResourcePath); }
                var ck = CityKit.Get();
                var b = ck != null ? ck.MaterialFor(CityMeshes.Slot.MedianBed) : null;
                if (b == null) return null;
                m = new Material(b) { name = "WoodFloor_" + dress, hideFlags = HideFlags.DontSave };
                bool own = set != null && set.tex != null && dress < set.tex.Length && set.tex[dress] != null;
                float repeat = own ? set.repeatM : 4f;
                if (own) { m.mainTexture = set.tex[dress]; m.color = set.tint[dress]; }
                else { var c0 = b.color; var ft = CityMeshTrees.FloorTint; m.color = new Color(c0.r * ft.r, c0.g * ft.g, c0.b * ft.b, c0.a); }
                m.mainTextureScale = Vector2.one / repeat;
                if (m.HasProperty("_HDNormal")) m.SetTexture("_HDNormal", null);
                m.DisableKeyword("PSX_HD");
                // over the ground it lies on, blended, no depth of its own; the picture's alpha (the lights' halo) stays the ground's
                m.SetFloat("_BlSrc", (float)UnityEngine.Rendering.BlendMode.SrcAlpha); m.SetFloat("_BlDst", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_BlSrcA", (float)UnityEngine.Rendering.BlendMode.Zero); m.SetFloat("_BlDstA", (float)UnityEngine.Rendering.BlendMode.One);
                m.SetFloat("_SkyZWrite", 0f);
                m.SetFloat("_ZOffF", -1f); m.SetFloat("_ZOffU", -2f);
                m.renderQueue = Queue;
                m.enableInstancing = false;
                PSXTexDecode.Stamp(m);
                mats[dress] = m;
            }
            m.SetVector(IdFloor, new Vector4(1f, 0f, patchy ? PatchySnow.PatchM : 0f, PatchySnow.Share));
            return m;
        }
        /// <summary>After every opaque ground, road and car, before the cut-out leaves.</summary>
        public const int Queue = 2440;
    }
}
