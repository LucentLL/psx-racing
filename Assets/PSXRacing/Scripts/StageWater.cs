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
        [Serializable] class Data { public float lakeY; public Ring[] lake; public RiverLine river; }

        const float LakeCellM = 6f, RiverCellM = 3f;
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
            // a scene built since 12-22 carries its own river (its lips, its boulders, its edges on the ground)
            var own = UnityEngine.Object.FindAnyObjectByType<StageRiver>(FindObjectsInactive.Include);
            if (own != null && own.line != null && own.line.y != null && own.line.y.Length > 1) d.river = own.line;
            return d;
        }

        // ---- the river's picture ----
        static readonly List<Renderer> built = new List<Renderer>(), drawn = new List<Renderer>();
        static int drawnScene = int.MinValue;

        /// <summary>
        /// The rapids' foam lies in the river's own metres, which its mesh carries in the uv: 6.5 km of them. A player build
        /// keeps that channel at half precision (ProjectSettings' VertexChannelCompressionMask, and static batching takes it
        /// over): measured in PC135's level file, past the fourth kilometre a true 6 m span reads 4 m or 8 m by turns, so the
        /// foam would be squeezed and stretched by turns too, though the editor shows it whole. So the ribbon is drawn from this data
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
        static readonly int FoamId = Shader.PropertyToID("_PSXRiverFoam"), FoamPId = Shader.PropertyToID("_PSXRiverFoamP");
        static Texture2D foam; static int foamScene = int.MinValue; static Vector4 foamP;
        /// <summary>LAB "riverwhite": its foam map read, or not (then no white water anywhere on the river).</summary>
        public static void ShowFoam() => Shader.SetGlobalVector(FoamPId, WaterLook.Rapids ? foamP : Vector4.zero);
        /// <summary>The boulders the river breaks at, for tools: place at the surface, and how strongly (w).</summary>
        public static readonly System.Collections.Generic.List<Vector4> Breaks = new System.Collections.Generic.List<Vector4>();

        // ---- the sheltered shore: no wash where no swell comes ----
        static readonly int CalmId = Shader.PropertyToID("_PSXShoreCalm"); static int calmScene = int.MinValue;
        /// <summary>
        /// (seaspeed-1223) The sand's wave line runs on a clock of its own, up every shore alike: at the owner's place, a cove behind
        /// the island, a white line crept up three metres of sand and ran along it with no wave under it. Where the ocean beach is
        /// drawn by the surf strip, the strips' centres give the ocean front as one line on the map (Emerald Isle: 16 m at worst off
        /// it), and PSX/Lit takes the sand well behind that line for sheltered. Three strips or more, or nothing changes.
        /// </summary>
        public static void ShoreCalm(System.Collections.Generic.List<Renderer> water, int scene)
        {
            double n = 0, x = 0, z = 0, xx = 0, xz = 0;
            foreach (var r in water)
            {
                if (r == null || !r.name.StartsWith("SeaSurf", StringComparison.Ordinal)) continue;
                var c = r.bounds.center; n++; x += c.x; z += c.z; xx += (double)c.x * c.x; xz += (double)c.x * c.z;
            }
            double d = n * xx - x * x;
            calmScene = scene;
            if (n < 3 || d < 1.0) { Shader.SetGlobalVector(CalmId, Vector4.zero); return; }
            double k = (n * xz - x * z) / d;
            Shader.SetGlobalVector(CalmId, new Vector4((float)k, (float)((z - k * x) / n), 0f, 1f));
            Debug.Log($"[StageWater] the shore behind the island is calm: ocean front z = {k:0.000} x {(z - k * x) / n:+0;-0} from {n:0} strips");
        }

        /// <summary>No other scene's water may read this river's map.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook()
        {
            Shader.SetGlobalVector(FoamPId, Vector4.zero); Shader.SetGlobalVector(CalmId, Vector4.zero);
            SceneManager.sceneUnloaded += s => { if (s.GetHashCode() == calmScene) { calmScene = int.MinValue; Shader.SetGlobalVector(CalmId, Vector4.zero); } };
            SceneManager.sceneUnloaded += s => { if (s.GetHashCode() != foamScene) return; Shader.SetGlobalVector(FoamPId, Vector4.zero); if (foam != null) UnityEngine.Object.Destroy(foam); foam = null; foamScene = int.MinValue; };
        }

        static void FoamFor(string scene, int hash)
        {
            if (hash == foamScene && (foam != null || Application.isPlaying)) return;
            foamScene = hash; foamP = Vector4.zero;
            Shader.SetGlobalVector(FoamPId, Vector4.zero);
            Breaks.Clear();
            var r = Load(scene)?.river;
            if (r == null || r.rocks == null || r.rocks.Length < 4 || r.y == null || r.y.Length < 2) return;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var along = RiverShape.Along(r);
            int W = RiverShape.FoamW, H = RiverShape.FoamH;
            float strip = (W - 2 * RiverShape.FoamPad) * RiverShape.FoamTexelM;
            int strips = Mathf.Max(1, Mathf.CeilToInt(along[along.Length - 1] / strip)), used = 0, lips = r.lips != null ? r.lips.Length / 4 : 0;
            var px = new byte[W * H * strips];
            for (int k = 0; k < lips; k++)
            {
                float a = r.lips[4 * k];
                int i = Array.BinarySearch(along, a); i = Mathf.Clamp(i < 0 ? ~i : i, 0, along.Length - 1);
                RiverShape.Way(r, i, out float left, out float right);
                RiverShape.PaintLip(px, strips, strip, a, r.lips[4 * k + 1], r.lips[4 * k + 2], r.lips[4 * k + 3], left, right);
            }
            for (int k = 0, lip = 0; k + 3 < r.rocks.Length; k += 4)
            {
                float a = r.rocks[k], fall = RiverShape.Fall(RiverShape.Grade(along, r.y, a));
                if (lips > 0)
                {
                    // in a pool the water has calmed down by the next lip
                    while (lip + 1 < lips && r.lips[4 * (lip + 1)] <= a) lip++;
                    float past = a - r.lips[4 * lip] - r.lips[4 * lip + 2];
                    fall *= past < -0.5f ? 0.35f : Mathf.Lerp(0.35f, 1f, Mathf.Exp(-Mathf.Max(0f, past) / 6f));
                }
                if (!RiverShape.PaintRock(px, strips, strip, a, r.rocks[k + 1], r.rocks[k + 2], r.rocks[k + 3], fall)) continue;
                used++;
                Vector3 at = RiverShape.At(r, along, a, r.rocks[k + 1], out _);
                Breaks.Add(new Vector4(at.x, at.y, at.z, fall * r.rocks[k + 2] * RiverShape.Step(0.02f, 0.16f, r.rocks[k + 3])));
            }
            if (foam != null) UnityEngine.Object.DestroyImmediate(foam);
            foam = new Texture2D(W, H * strips, TextureFormat.R8, true, true) { name = "RiverFoam", filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, anisoLevel = 4, hideFlags = HideFlags.DontSave };
            foam.SetPixelData(px, 0); foam.Apply(true, true);
            Shader.SetGlobalTexture(FoamId, foam);
            foamP = new Vector4(strip, strips, RiverShape.FoamTexelM, RiverShape.FoamHalfM); ShowFoam();
            Debug.Log($"[StageWater] {scene}: white water at {used} of {r.rocks.Length / 4} boulders (the rest stand where the river does not fall) and {lips} lips, map {W}x{H * strips}, {clock.Elapsed.TotalMilliseconds:0} ms");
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
            int n = r.y.Length, verts = 0; var along = RiverShape.Along(r);
            for (int i0 = 0; i0 < n - 1; i0 += StationsPerPiece)
            {
                var mesh = RiverShape.Ribbon(r, along, i0, Mathf.Min(StationsPerPiece, n - 1 - i0));
                mesh.name = "RiverDrawn" + drawn.Count;
                verts += mesh.vertexCount;
                mesh.UploadMeshData(true);
                var go = new GameObject(mesh.name) { layer = like.gameObject.layer };
                go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = like.sharedMaterial;
                mr.shadowCastingMode = like.shadowCastingMode; mr.receiveShadows = like.receiveShadows;
                mr.lightProbeUsage = like.lightProbeUsage; mr.reflectionProbeUsage = like.reflectionProbeUsage;
                mr.renderingLayerMask = like.renderingLayerMask;
                drawn.Add(mr);
                WaterLook.QueueIfHD(mr);
            }
            Debug.Log($"[StageWater] {scene}: the river drawn in full precision for the rapids: {drawn.Count} pieces, {verts} corners, {along[n - 1] / 1000f:0.0} km, for the scene's {built.Count}; {clock.Elapsed.TotalMilliseconds:0} ms");
        }

        static WaterSurface Piece(string name, Transform root)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            return go.AddComponent<WaterSurface>();
        }

        static int MakeRiver(RiverLine r, Transform root)
        {
            if (r == null || r.xz == null || r.y == null || r.y.Length < 2) return 0;
            int n = r.y.Length, made = 0;
            for (int i0 = 0; i0 < n - 1; i0 += StationsPerPiece)
            {
                int m = Mathf.Min(StationsPerPiece, n - 1 - i0);
                var v = new Vector3[(m + 1) * 2]; var f = new Vector2[v.Length]; var t = new int[m * 6];
                for (int k = 0; k <= m; k++)
                {
                    int i = i0 + k;
                    var way = RiverShape.Way(r, i, out float left, out float right);
                    v[2 * k] = new Vector3(r.xz[2 * i] + way.y * right, r.y[i], r.xz[2 * i + 1] - way.x * right);
                    v[2 * k + 1] = new Vector3(r.xz[2 * i] - way.y * left, r.y[i], r.xz[2 * i + 1] + way.x * left);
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
