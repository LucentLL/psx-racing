using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PSXRacing
{
    /// <summary>
    /// THE WATER'S SURFACES FOR A STAGE SCENE BUILT BEFORE THEM (water3-1221). A stage builder gives every lake and river
    /// it draws a <see cref="WaterSurface"/> since water-1221, but a scene built earlier has none, and in a player static
    /// batching leaves no mesh to read one from: the shared water physics did nothing in Lake Lure and the Rocky Broad
    /// until the next scene build. The lake's outline and the river's line are small, so they ship as data
    /// (Resources/stagewater_&lt;scene&gt;.json, tools/water/stage_water.py from the stage's own world file) and the surfaces
    /// are made from them - once per scene, and only when the physics is on (LAB "waterphys") and the scene brought none:
    /// OFF, or in a scene built since, this file is never read.
    /// </summary>
    public static class StageWater
    {
        [Serializable] class Ring { public float[] xz; }
        [Serializable] class River { public float[] xz, y, w, speed; }
        [Serializable] class Data { public float lakeY; public Ring[] lake; public River river; }

        const float LakeCellM = 6f, RiverCellM = 3f, BankM = 1.2f;   // (the river's ribbon stands 1.2 m into its banks, as the builder draws it)
        const int StationsPerPiece = 50;
        static int seen = int.MinValue;

        /// <summary>True when this scene has water surfaces after the call. One look per scene.</summary>
        public static bool Ensure()
        {
            var scene = SceneManager.GetActiveScene();
            int h = scene.GetHashCode();
            if (h == seen) return WaterBodies.Count > 0;
            seen = h;
            var file = Resources.Load<TextAsset>("stagewater_" + scene.name);
            if (file == null) return false;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var d = JsonUtility.FromJson<Data>(file.text);
            Resources.UnloadAsset(file);
            if (d == null) return false;
            var root = new GameObject("StageWaterSurfaces");
            int river = MakeRiver(d.river, root.transform);
            bool lake = MakeLake(d, root.transform);
            Debug.Log($"[StageWater] {scene.name}: {(lake ? "the lake" : "no lake")} and {river} pieces of river from its data, {clock.Elapsed.TotalMilliseconds:0} ms");
            return WaterBodies.Count > 0;
        }

        static WaterSurface Piece(string name, Transform root)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            return go.AddComponent<WaterSurface>();
        }

        static int MakeRiver(River r, Transform root)
        {
            if (r == null || r.xz == null || r.y == null || r.y.Length < 2) return 0;
            int n = r.y.Length, made = 0;
            for (int i0 = 0; i0 < n - 1; i0 += StationsPerPiece)
            {
                int m = Mathf.Min(StationsPerPiece, n - 1 - i0);
                var v = new Vector3[(m + 1) * 2]; var f = new Vector2[v.Length]; var t = new int[m * 6];
                for (int k = 0; k <= m; k++)
                {
                    int i = i0 + k, a = Mathf.Max(0, i - 1), b = Mathf.Min(n - 1, i + 1);
                    var way = new Vector2(r.xz[2 * b] - r.xz[2 * a], r.xz[2 * b + 1] - r.xz[2 * a + 1]).normalized;
                    float hw = r.w[i] * 0.5f + BankM;
                    v[2 * k] = new Vector3(r.xz[2 * i] + way.y * hw, r.y[i], r.xz[2 * i + 1] - way.x * hw);
                    v[2 * k + 1] = new Vector3(r.xz[2 * i] - way.y * hw, r.y[i], r.xz[2 * i + 1] + way.x * hw);
                    f[2 * k] = f[2 * k + 1] = way * r.speed[i];
                    if (k == m) continue;
                    int q = 2 * k, j = 6 * k;
                    t[j] = q; t[j + 1] = q + 1; t[j + 2] = q + 3; t[j + 3] = q; t[j + 4] = q + 3; t[j + 5] = q + 2;
                }
                var mesh = new Mesh { vertices = v, triangles = t };
                mesh.SetUVs(1, f);
                Piece("River_" + made, root).Build(mesh, Matrix4x4.identity, RiverCellM);
                UnityEngine.Object.Destroy(mesh);
                made++;
            }
            return made;
        }

        static bool MakeLake(Data d, Transform root)
        {
            if (d.lake == null || d.lake.Length == 0) return false;
            float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
            foreach (var r in d.lake)
                for (int i = 0; i + 1 < r.xz.Length; i += 2)
                { x0 = Mathf.Min(x0, r.xz[i]); x1 = Mathf.Max(x1, r.xz[i]); z0 = Mathf.Min(z0, r.xz[i + 1]); z1 = Mathf.Max(z1, r.xz[i + 1]); }
            int cols = Mathf.CeilToInt((x1 - x0) / LakeCellM), rows = Mathf.CeilToInt((z1 - z0) / LakeCellM);
            if (cols < 1 || rows < 1 || (long)cols * rows > 4000000) return false;
            var mask = new byte[(cols * rows + 7) >> 3];
            // a line through the middle of each row, in and out of the outline (its islands turn it over again)
            var xs = new System.Collections.Generic.List<float>();
            for (int r = 0; r < rows; r++)
            {
                float z = z0 + (r + 0.5f) * LakeCellM;
                xs.Clear();
                foreach (var ring in d.lake)
                {
                    var p = ring.xz; int n = p.Length / 2;
                    for (int i = 0, j = n - 1; i < n; j = i++)
                        if ((p[2 * i + 1] > z) != (p[2 * j + 1] > z)) xs.Add(p[2 * i] + (z - p[2 * i + 1]) / (p[2 * j + 1] - p[2 * i + 1]) * (p[2 * j] - p[2 * i]));
                }
                xs.Sort();
                for (int k = 0; k + 1 < xs.Count; k += 2)
                    for (int c = Mathf.Max(0, Mathf.CeilToInt((xs[k] - x0) / LakeCellM - 0.5f)); c < cols && x0 + (c + 0.5f) * LakeCellM <= xs[k + 1]; c++)
                    { int i = r * cols + c; mask[i >> 3] |= (byte)(1 << (i & 7)); }
            }
            Piece("Lake", root).SetGrid(x0, z0, LakeCellM, cols, rows, d.lakeY, mask);
            return true;
        }
    }
}
