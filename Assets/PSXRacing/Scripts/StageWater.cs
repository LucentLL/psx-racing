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
        [Serializable] class River { public float[] xz, y, w, speed, white, rocks; }   // rocks: down the river, across it, half width, top over the water (m), four to a boulder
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
            var scene = SceneManager.GetActiveScene();
            int h = scene.GetHashCode();
            if (on) FoamFor(scene.name, h);
            if (!Application.isPlaying) return;   // (the editor's own mesh is whole)
            if (h != drawnScene)
            {
                if (!on) return;
                drawnScene = h; built.Clear(); drawn.Clear();
                Redraw(scene.name);
            }
            foreach (var r in built) if (r != null) r.forceRenderingOff = on;
            foreach (var r in drawn) if (r != null) r.forceRenderingOff = !on;
        }

        // ---- the foam map: white water only at the river's own boulders ----
        const float FoamTexelM = 0.3f, FoamHalfM = 19.2f; const int FoamW = 2048, FoamH = 128, FoamPad = 4;
        static readonly int FoamId = Shader.PropertyToID("_PSXRiverFoam"), FoamPId = Shader.PropertyToID("_PSXRiverFoamP");
        static Texture2D foam; static int foamScene = int.MinValue;
        /// <summary>The boulders the river breaks at, for tools: place at the surface, and how strongly (w).</summary>
        public static readonly System.Collections.Generic.List<Vector4> Breaks = new System.Collections.Generic.List<Vector4>();

        /// <summary>No other scene's water may read this river's map.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook()
        {
            Shader.SetGlobalVector(FoamPId, Vector4.zero);
            SceneManager.sceneUnloaded += s => { if (s.GetHashCode() != foamScene) return; Shader.SetGlobalVector(FoamPId, Vector4.zero); if (foam != null) UnityEngine.Object.Destroy(foam); foam = null; foamScene = int.MinValue; };
        }

        static void FoamFor(string scene, int hash)
        {
            if (hash == foamScene && (foam != null || Application.isPlaying)) return;
            foamScene = hash;
            Shader.SetGlobalVector(FoamPId, Vector4.zero);
            Breaks.Clear();
            var r = Load(scene)?.river;
            if (r == null || r.rocks == null || r.rocks.Length < 4 || r.y == null || r.y.Length < 2) return;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            int n = r.y.Length;
            var along = new float[n];
            for (int i = 1; i < n; i++) along[i] = along[i - 1] + new Vector2(r.xz[2 * i] - r.xz[2 * i - 2], r.xz[2 * i + 1] - r.xz[2 * i - 1]).magnitude;
            float strip = (FoamW - 2 * FoamPad) * FoamTexelM;
            int strips = Mathf.Max(1, Mathf.CeilToInt(along[n - 1] / strip)), used = 0;
            var px = new byte[FoamW * FoamH * strips];
            for (int k = 0; k + 3 < r.rocks.Length; k += 4)
            {
                float a = r.rocks[k], g = Grade(along, r.y, a);
                if (!PaintRock(px, strips, strip, a, r.rocks[k + 1], r.rocks[k + 2], r.rocks[k + 3], g)) continue;
                used++;
                int j = Mathf.Clamp(~Mathf.Min(-1, Array.BinarySearch(along, a)), 1, n - 1);
                Vector2 p0 = new Vector2(r.xz[2 * j - 2], r.xz[2 * j - 1]), d = new Vector2(r.xz[2 * j], r.xz[2 * j + 1]) - p0;
                Vector2 q = p0 + d * Mathf.Clamp01((a - along[j - 1]) / Mathf.Max(1e-3f, along[j] - along[j - 1])) + new Vector2(-d.y, d.x).normalized * r.rocks[k + 1];
                Breaks.Add(new Vector4(q.x, Lookup(along, r.y, a), q.y, Step(0.014f, 0.034f, g) * r.rocks[k + 2] * Step(-0.4f, 0.02f, r.rocks[k + 3])));
            }
            if (foam != null) UnityEngine.Object.DestroyImmediate(foam);
            foam = new Texture2D(FoamW, FoamH * strips, TextureFormat.R8, true, true) { name = "RiverFoam", filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, anisoLevel = 4, hideFlags = HideFlags.DontSave };
            foam.SetPixelData(px, 0); foam.Apply(true, true);
            Shader.SetGlobalTexture(FoamId, foam);
            Shader.SetGlobalVector(FoamPId, new Vector4(strip, strips, FoamTexelM, FoamHalfM));
            Debug.Log($"[StageWater] {scene}: white water at {used} of {r.rocks.Length / 4} boulders (the rest stand where the river does not fall, or deep), map {FoamW}x{FoamH * strips}, {clock.Elapsed.TotalMilliseconds:0} ms");
        }

        /// <summary>The river's fall there over 30 m of it.</summary>
        static float Grade(float[] along, float[] y, float a) => (Lookup(along, y, a - 15f) - Lookup(along, y, a + 15f)) / 30f;
        static float Lookup(float[] x, float[] y, float a)
        {
            int k = Array.BinarySearch(x, a); if (k >= 0) return y[k];
            k = ~k; if (k <= 0) return y[0]; if (k >= x.Length) return y[x.Length - 1];
            return Mathf.Lerp(y[k - 1], y[k], (a - x[k - 1]) / Mathf.Max(1e-4f, x[k] - x[k - 1]));
        }
        static float Step(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }
        static float Bell(float x) => Mathf.Exp(-x * x);

        /// <summary>One boulder's white water: the pillow on its upstream face, the two seams off its shoulders, the broken
        /// water behind; one that lies awash makes a hump. Nothing where the river falls under 1.4 in a hundred.</summary>
        static bool PaintRock(byte[] px, int strips, float strip, float a, float c, float half, float top, float grade)
        {
            float e = Step(0.014f, 0.034f, grade), show = Step(-0.40f, 0.02f, top);
            if (e * show < 0.03f) return false;
            float R = Mathf.Max(half, 0.35f), tail = R * (2.6f + 5.5f * e) + 1.2f * e, dry = Step(-0.12f, 0.12f, top), th = 0.16f + 0.20f * R;
            float from = a - R * 2.2f, to = a + tail + R;
            for (int s = Mathf.Max(0, Mathf.FloorToInt((from - FoamPad * FoamTexelM) / strip)); s < strips && s * strip - FoamPad * FoamTexelM < to; s++)
            {
                float o = s * strip - FoamPad * FoamTexelM;
                int i0 = Mathf.Max(0, (int)((from - o) / FoamTexelM)), i1 = Mathf.Min(FoamW - 1, (int)((to - o) / FoamTexelM) + 1);
                int j0 = Mathf.Max(0, (int)((c - R * 2.4f + FoamHalfM) / FoamTexelM)), j1 = Mathf.Min(FoamH - 1, (int)((c + R * 2.4f + FoamHalfM) / FoamTexelM) + 1);
                for (int j = j0; j <= j1; j++)
                    for (int i = i0; i <= i1; i++)
                    {
                        float A = o + (i + 0.5f) * FoamTexelM - a, C = (j + 0.5f) * FoamTexelM - FoamHalfM - c, d = Mathf.Max(1e-3f, Mathf.Sqrt(A * A + C * C));
                        float pillow = Bell((d - R * 1.03f - th * 0.5f) / th) * Step(0.35f, -0.75f, A / d);
                        float x = Mathf.Max(A - R * 0.25f, 0f), wide = R * (0.98f - 0.62f * Mathf.Clamp01(x / tail));
                        float seam = A > R * 0.1f ? Bell((Mathf.Abs(C) - wide) / (0.13f + 0.10f * R + 0.03f * x)) * Mathf.Exp(-x / (tail * 0.42f)) : 0f;
                        float boil = Bell(C / (wide * 0.9f + 0.1f)) * Step(R * 0.9f, R * 2f, A) * Mathf.Exp(-Mathf.Max(A - R * 2f, 0f) / (tail * 0.35f)) * 0.75f;
                        float hump = Bell((A - R * 0.7f) / (R * 0.45f + 0.15f)) * Bell(C / (R * 0.95f));
                        float f = e * show * (dry * Mathf.Max(pillow * 0.95f, seam * 0.85f, boil * (0.35f + 0.65f * e)) + (1f - dry) * Mathf.Max(hump * 0.9f, boil * 0.6f));
                        int q = (s * FoamH + j) * FoamW + i;
                        px[q] = (byte)Mathf.RoundToInt(255f * (1f - (1f - px[q] / 255f) * (1f - Mathf.Clamp01(f))));
                    }
            }
            return true;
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
