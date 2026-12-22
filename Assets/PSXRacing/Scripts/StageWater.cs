using System;
using System.Collections.Generic;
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
        [Serializable] class River { public float[] xz, y, w, speed, white; }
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
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var d = Load(scene.name);
            if (d == null) return false;
            var root = new GameObject("StageWaterSurfaces");
            int river = MakeRiver(d.river, root.transform);
            bool lake = MakeLake(d, root.transform);
            Debug.Log($"[StageWater] {scene.name}: {(lake ? "the lake" : "no lake")} and {river} pieces of river from its data, {clock.Elapsed.TotalMilliseconds:0} ms");
            return WaterBodies.Count > 0;
        }

        static Data Load(string scene)
        {
            var file = Resources.Load<TextAsset>("stagewater_" + scene);
            if (file == null) return null;
            var d = JsonUtility.FromJson<Data>(file.text);
            Resources.UnloadAsset(file);
            return d;
        }

        // ---- the river's picture, while LAB "rapids" is on ----
        static readonly List<Renderer> built = new List<Renderer>(), drawn = new List<Renderer>();
        static int drawnScene = int.MinValue;

        /// <summary>
        /// The rapids' foam lies in the river's own metres, which its mesh carries in the uv: 6.5 km of them. A player build
        /// keeps that channel at half precision (ProjectSettings' VertexChannelCompressionMask, and static batching takes it
        /// over): measured in PC135's level file, past the fourth kilometre a true 6 m span reads 4 m or 8 m by turns, so the
        /// foam would be squeezed and stretched by turns too, though the editor shows it whole. So while the rapids are on the ribbon is drawn from this data
        /// instead - corner for corner what PSXRacingBuilder.BuildWorldRiver makes - with its uv in full, and the scene's
        /// own is hidden. Off, or in a stage without the data: nothing.
        /// </summary>
        public static void DrawRiver(bool on)
        {
            if (!Application.isPlaying) return;   // (the editor's own mesh is whole)
            var scene = SceneManager.GetActiveScene();
            int h = scene.GetHashCode();
            if (h != drawnScene)
            {
                if (!on) return;
                drawnScene = h; built.Clear(); drawn.Clear();
                Redraw(scene.name);
            }
            foreach (var r in built) if (r != null) r.forceRenderingOff = on;
            foreach (var r in drawn) if (r != null) r.forceRenderingOff = !on;
        }

        static void Redraw(string scene)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var r = Load(scene)?.river;
            if (r == null || r.y == null || r.white == null || r.y.Length < 2 || r.white.Length != r.y.Length) return;
            foreach (var q in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include))
            {
                var m = q.sharedMaterial;
                if (m != null && m.shader != null && m.shader.name == WaterLook.ShaderName && m.name.Contains("RiverWater")) built.Add(q);
            }
            if (built.Count == 0) return;
            var like = built[0];
            var root = new GameObject("StageRiverDrawn").transform;
            const int across = 6, row = across + 1;
            int n = r.y.Length, verts = 0; float along = 0f;
            for (int i0 = 0; i0 < n - 1; i0 += StationsPerPiece)
            {
                int m = Mathf.Min(StationsPerPiece, n - 1 - i0);
                var v = new Vector3[(m + 1) * row]; var nrm = new Vector3[v.Length]; var col = new Color32[v.Length];
                var uv = new Vector2[v.Length]; var flow = new Vector2[v.Length]; var t = new int[m * across * 6];
                for (int k = 0; k <= m; k++)
                {
                    int i = i0 + k, a = Mathf.Max(0, i - 1), b = Mathf.Min(n - 1, i + 1);
                    float x = r.xz[2 * i], z = r.xz[2 * i + 1], hw = r.w[i] * 0.5f + BankM;
                    var way = new Vector2(r.xz[2 * b] - r.xz[2 * a], r.xz[2 * b + 1] - r.xz[2 * a + 1]).normalized;
                    if (k > 0) along += Mathf.Sqrt((x - r.xz[2 * i - 2]) * (x - r.xz[2 * i - 2]) + (z - r.xz[2 * i - 1]) * (z - r.xz[2 * i - 1]));
                    for (int c = 0; c < row; c++)
                    {
                        float u = -1f + 2f * c / across;
                        int q = k * row + c;
                        v[q] = new Vector3(x - way.y * (u * hw), r.y[i], z + way.x * (u * hw));
                        nrm[q] = Vector3.up;
                        float depth = Mathf.Lerp(-0.3f, 1.6f, 1f - u * u) * Mathf.Clamp(r.w[i] / 18f, 0.6f, 1.6f);
                        col[q] = new Color32(WaterBodies.Depth(depth), 0, (byte)Mathf.RoundToInt(Mathf.Clamp01(r.white[i] * Mathf.Lerp(0.55f, 1f, 1f - Mathf.Abs(u))) * 255f), 255);
                        uv[q] = new Vector2(u * hw / WaterBodies.RapidUvM, along / WaterBodies.RapidUvM);
                        flow[q] = way * r.speed[i];
                        if (k == m || c == across) continue;
                        int j = (k * across + c) * 6;
                        t[j] = q; t[j + 1] = q + row + 1; t[j + 2] = q + row; t[j + 3] = q; t[j + 4] = q + 1; t[j + 5] = q + row + 1;
                    }
                }
                var mesh = new Mesh { name = "RiverDrawn" + drawn.Count, vertices = v, normals = nrm, colors32 = col, uv = uv, triangles = t };
                mesh.SetUVs(1, flow);
                mesh.UploadMeshData(true);
                var go = new GameObject(mesh.name) { layer = like.gameObject.layer };
                go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = like.sharedMaterial;
                mr.shadowCastingMode = like.shadowCastingMode; mr.receiveShadows = like.receiveShadows;
                mr.lightProbeUsage = like.lightProbeUsage; mr.reflectionProbeUsage = like.reflectionProbeUsage;
                mr.renderingLayerMask = like.renderingLayerMask;
                drawn.Add(mr); verts += v.Length;
                WaterLook.QueueIfHD(mr);
            }
            Debug.Log($"[StageWater] {scene}: the river drawn in full precision for the rapids: {drawn.Count} pieces, {verts} corners, {along / 1000f:0.0} km, for the scene's {built.Count}; {clock.Elapsed.TotalMilliseconds:0} ms");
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
            var xs = new List<float>();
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
