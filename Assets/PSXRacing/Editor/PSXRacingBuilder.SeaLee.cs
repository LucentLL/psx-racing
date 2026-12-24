using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE SEA KNOWS ITS SHORE (seaspeed-1223). The owner on PC138B's Emerald Isle: "water is flowing at 1000mph,
    /// regardless of land around it". A sea has no current, so its mesh's second uv channel is free for what the land round it
    /// does to its waves (PSXWaterHD.cginc, HDLee and the surf lines):
    ///   x, y  the lean, z the mean, over the compass, of how far wind waves have grown here: they grow with the root of
    ///         the open water upwind (all of it by <see cref="FullFetchM"/>), and a sandbar makes them start again. For wind blowing
    ///         toward d the share is z - dot(xy, d).
    ///   w     metres to the nearest shore: the swell's crests bend along it and break in its shallows.
    /// Read from the sea's own mesh (its red is the depth), so a scene that is already built can be given it too.
    /// </summary>
    public sealed class SeaLee
    {
        public const float CellM = 15f, FullFetchM = 900f;
        const float StepM = 12f, FarM = 400f;
        const int Ways = 8;

        readonly float x0, z0;
        readonly int C, R;
        readonly bool[] land;
        readonly float[] off;
        readonly Dictionary<int, Vector3> made = new Dictionary<int, Vector3>();

        public SeaLee(Vector3[] v, Color32[] c, int[] tri)
        {
            float x1 = float.MinValue, z1 = float.MinValue; x0 = z0 = float.MaxValue;
            foreach (var p in v) { x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); z0 = Mathf.Min(z0, p.z); z1 = Mathf.Max(z1, p.z); }
            C = Mathf.RoundToInt((x1 - x0) / CellM) + 1; R = Mathf.RoundToInt((z1 - z0) / CellM) + 1;
            land = new bool[C * R];
            for (int k = 0; k < land.Length; k++) land[k] = true;   // (the builder lays no sea where all is land)
            for (int k = 0; k + 2 < tri.Length; k += 3)
            {
                Vector3 a = v[tri[k]], b = v[tri[k + 1]], d = v[tri[k + 2]];
                float ha = Depth(c[tri[k]]), hb = Depth(c[tri[k + 1]]), hd = Depth(c[tri[k + 2]]);
                int c0 = Col(Mathf.Min(a.x, Mathf.Min(b.x, d.x))), c1 = Col(Mathf.Max(a.x, Mathf.Max(b.x, d.x)));
                int r0 = Row(Mathf.Min(a.z, Mathf.Min(b.z, d.z))), r1 = Row(Mathf.Max(a.z, Mathf.Max(b.z, d.z)));
                float det = (b.x - a.x) * (d.z - a.z) - (d.x - a.x) * (b.z - a.z);
                if (Mathf.Abs(det) < 1e-3f) continue;
                for (int r = r0; r <= r1; r++)
                    for (int q = c0; q <= c1; q++)
                    {
                        float px = x0 + q * CellM - a.x, pz = z0 + r * CellM - a.z;
                        float u = (px * (d.z - a.z) - (d.x - a.x) * pz) / det, w = ((b.x - a.x) * pz - px * (b.z - a.z)) / det;
                        if (u < -0.01f || w < -0.01f || u + w > 1.01f) continue;
                        land[r * C + q] = ha + (hb - ha) * u + (hd - ha) * w <= 0.05f;
                    }
            }
            // (the corners under the surf strip belong to no triangle of the plate)
            for (int k = 0; k < v.Length; k++) land[Row(v[k].z) * C + Col(v[k].x)] = Depth(c[k]) <= 0.05f;
            off = PSXRacingBuilder.ShoreDistance(land, C, R, CellM);
            for (int k = 0; k < off.Length; k++) off[k] = Mathf.Min(FarM, Mathf.Max(0f, off[k] - CellM * 0.5f));
            // the grid's stairs out of it: over 3 x 3 cells, twice
            for (int pass = 0; pass < 2; pass++)
            {
                var t = (float[])off.Clone();
                for (int r = 1; r < R - 1; r++)
                    for (int q = 1; q < C - 1; q++)
                    {
                        float s = 0f;
                        for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++) s += t[(r + j) * C + q + i];
                        off[r * C + q] = s / 9f;
                    }
            }
        }

        static float Depth(Color32 c) => (c.r / 255f - 0.5f) * 24f;
        int Col(float x) => Mathf.Clamp(Mathf.RoundToInt((x - x0) / CellM), 0, C - 1);
        int Row(float z) => Mathf.Clamp(Mathf.RoundToInt((z - z0) / CellM), 0, R - 1);

        /// <summary>How far wind waves have grown at grid point (c, r) with the wind coming from d: 0.12 .. 1.</summary>
        float Share(int c, int r, Vector2 d)
        {
            float m = StepM;
            for (; m < FullFetchM; m += StepM)
            {
                int q = Mathf.RoundToInt(c + d.x * m / CellM), s = Mathf.RoundToInt(r + d.y * m / CellM);
                if (q < 0 || s < 0 || q >= C || s >= R) return 1f;   // (past the plate the sea goes on)
                if (land[s * C + q]) break;
            }
            return Mathf.Max(0.12f, Mathf.Sqrt(Mathf.Min(1f, m / FullFetchM)));
        }

        Vector3 Point(int c, int r)
        {
            int k = r * C + c;
            if (made.TryGetValue(k, out var v)) return v;
            for (int w = 0; w < Ways; w++)
            {
                float a = w * Mathf.PI * 2f / Ways; var d = new Vector2(Mathf.Sin(a), Mathf.Cos(a));
                float s = Share(c, r, d) / Ways;
                v.z += s; v.x += 2f * s * d.x; v.y += 2f * s * d.y;
            }
            return made[k] = v;
        }

        /// <summary>The sea's second uv at world (x, z).</summary>
        public Vector4 At(float x, float z)
        {
            float fx = Mathf.Clamp((x - x0) / CellM, 0f, C - 1.001f), fz = Mathf.Clamp((z - z0) / CellM, 0f, R - 1.001f);
            int c = (int)fx, r = (int)fz; float u = fx - c, w = fz - r;
            if (u < 0.02f) u = 0f; if (w < 0.02f) w = 0f;
            Vector4 One(int i, int j) { var p = Point(c + i, r + j); return new Vector4(p.x, p.y, p.z, off[(r + j) * C + c + i]); }
            var a = u > 0f ? Vector4.Lerp(One(0, 0), One(1, 0), u) : One(0, 0);
            return w > 0f ? Vector4.Lerp(a, u > 0f ? Vector4.Lerp(One(0, 1), One(1, 1), u) : One(0, 1), w) : a;
        }

        public Vector4[] All(IList<Vector3> v)
        {
            var o = new Vector4[v.Count];
            for (int k = 0; k < o.Length; k++) o[k] = At(v[k].x, v[k].z);
            return o;
        }

        public string Says()
        {
            float lo = 1f, sum = 0f; int n = 0;
            foreach (var p in made.Values) { lo = Mathf.Min(lo, p.z); sum += p.z; n++; }
            return $"{C}x{R} cells of {CellM:0} m, {n} points: wind waves {(n > 0 ? sum / n : 0f) * 100f:0} % grown on the mean, {lo * 100f:0} % at the most sheltered";
        }
    }

    public static partial class PSXRacingBuilder
    {
        internal static float[] ShoreDistance(bool[] land, int C, int R, float cell) => Chamfer(land, C, R, cell);

        /// <summary>The sea being built (BuildStageSea's plate, then its surf strips).</summary>
        static SeaLee seaLee;

        /// <summary>
        /// SCENES BUILT BEFORE THIS: their seas given it in place, no bake. Batch, no graphics needed:
        ///   Unity.exe -batchmode -nographics -projectPath [project] -buildTarget StandaloneWindows64 -executeMethod PSXRacing.EditorTools.PSXRacingBuilder.GiveSeasTheirShore -logFile [log]
        /// (no -quit: it leaves by itself, 0 = good). PSX_SEA_SCENES=EmeraldIsle,... narrows it; left out: every stage with a sea.
        /// It writes the sea meshes' own asset files (Generated/LAB_[scene]_*.asset) and nothing else, no scene; what already has it
        /// is left alone, so a second run writes nothing. The line to look for: "[SeaLee] SEAS HAVE THEIR SHORE: OK".
        /// </summary>
        public static void GiveSeasTheirShore()
        {
            bool ok = false;
            try { ok = TreatSeas(System.Environment.GetEnvironmentVariable("PSX_SEA_SCENES")); }
            catch (System.Exception e) { Debug.LogException(e); Debug.Log("[SeaLee] SEAS HAVE THEIR SHORE: FAILED, " + e.Message); }
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        internal static bool TreatSeas(string scenes)
        {
            if (string.IsNullOrEmpty(scenes)) scenes = "EmeraldIsle,AtlanticBeachBridge,LangstonBridge";
            int meshes = 0, wrote = 0, done = 0; var files = new List<string>(); var bad = new List<string>();
            foreach (var one in scenes.Split(','))
            {
                string id = one.Trim(), path = Root + "/Scenes/" + id + ".unity";
                if (!System.IO.File.Exists(path)) { bad.Add(id + ": no scene"); continue; }
                EditorSceneManager.OpenScene(path);
                string said = GiveShoreHere(ref meshes, ref wrote, files);
                Debug.Log("[SeaLee] " + id + ": " + said);
                if (said.StartsWith("NOT")) bad.Add(id + ": " + said); else done++;
            }
            foreach (var f in files) Debug.Log("[SeaLee] written: " + f + ", " + new System.IO.FileInfo(f).Length + " bytes");
            Debug.Log("[SeaLee] SEAS HAVE THEIR SHORE: " + (bad.Count == 0 ? "OK" : "FAILED, " + string.Join("; ", bad)) + $" ({done} scenes, {meshes} meshes, {wrote} written, {meshes - wrote} had it already, {files.Count} files)");
            return bad.Count == 0;
        }

        /// <summary>The open scene's sea plate and surf strips; says what it did, "NOT ..." when it could not.</summary>
        static string GiveShoreHere(ref int meshes, ref int wrote, List<string> files)
        {
            var seas = new List<Mesh>(); Mesh plate = null;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include))
            {
                var m = r.sharedMaterial;
                if (m == null || m.shader == null || m.shader.name != WaterLook.ShaderName || m.GetFloat("_OceanWaves") < 0.5f) continue;
                var mesh = r.GetComponent<MeshFilter>()?.sharedMesh;
                if (mesh == null || !mesh.isReadable) return "NOT done, the mesh of " + r.name + " cannot be read";
                if (!AssetDatabase.Contains(mesh)) return "NOT done, the mesh of " + r.name + " is in no file";
                if (r.name == "Sea") plate = mesh;
                seas.Add(mesh);
            }
            if (plate == null) return "NOT done, no sea in it";
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var lee = new SeaLee(plate.vertices, plate.colors32, plate.triangles);
            var paths = new HashSet<string>(); int here = 0;
            foreach (var mesh in seas)
            {
                meshes++;
                var want = lee.All(mesh.vertices); var have = new List<Vector4>(); mesh.GetUVs(1, have);
                if (SameShore(want, have)) continue;
                mesh.SetUVs(1, want); EditorUtility.SetDirty(mesh); wrote++; here++;
                paths.Add(AssetDatabase.GetAssetPath(mesh));
            }
            foreach (var p in paths) { AssetDatabase.SaveAssetIfDirty(AssetDatabase.GUIDFromAssetPath(p)); if (!files.Contains(p)) files.Add(p); }
            return $"{seas.Count} meshes, {here} written; {lee.Says()}; {clock.Elapsed.TotalSeconds:0.0} s";
        }

        /// <summary>The same but for what squeezing the mesh into its file takes off (a share to 0.02, a distance to 1.5 m).</summary>
        static bool SameShore(Vector4[] a, List<Vector4> b)
        {
            if (a.Length != b.Count) return false;
            for (int k = 0; k < a.Length; k++)
                if (Mathf.Abs(a[k].x - b[k].x) > 0.02f || Mathf.Abs(a[k].y - b[k].y) > 0.02f || Mathf.Abs(a[k].z - b[k].z) > 0.02f || Mathf.Abs(a[k].w - b[k].w) > 1.5f) return false;
            return true;
        }
    }
}
