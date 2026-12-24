using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// HOW FAST THE WATER RUNS (seaspeed-1223). The owner on PC138B: "water is flowing at 1000mph, regardless of land around it".
    /// Every picture of that sea had been judged standing still, and standing still it looks right. This measures the motion.
    ///
    /// The scene's own water meshes with their own materials are drawn straight from above, the surface's tilt written out
    /// (PSXWaterHD.cginc, _PSXWaterDebug 5), at two moments a 64th of a second apart - or, where it runs too fast for that (a wave
    /// may not pass half its own length in between), a 4096th. Each wave of the picture (its Fourier parts) has then moved on by a
    /// share of its own length, and that share is its speed:
    ///   the current   the one velocity that explains all the waves together best: what the eye reads as a stream
    ///   the waves     how fast waves of each length run, against what water of that length does, sqrt(g L / 2 pi)
    /// Wrong by any cause (a channel read as a current, a scale in other units, a clock) it shows here as mph.
    /// And THE CONTRACT: every mesh drawn with this water whose second uv channel is missing, by name.
    ///
    /// -executeMethod PSXRacing.EditorTools.WaterPaceCheck.Run (needs graphics, no play mode, no -quit: it exits itself).
    /// Env: PSX_PACE_SCENES=EmeraldIsle,LakeLure ; PSX_PACE_SHADER=(another shader's name, to hold an old one against it).
    /// Writes PSXRacing_water_pace.txt; exit code 1 when something fails.
    /// </summary>
    public static class WaterPaceCheck
    {
        const int N = 512;
        const float Quick = 1f / 4096f, Slow = 1f / 64f, T0 = 4.25f, Mph = 2.23694f;
        const float FastMph = 12f, ShortestM = 0.25f;
        /// <summary>What may still pass: a sea shows no current above this, a lake neither; a river of this county no more than this.</summary>
        const float SeaCurrentMph = 3f, LakeCurrentMph = 1.5f, RiverMph = 6.5f, OffBedDeg = 25f;
        /// <summary>Waves of a length band may run this much faster than the band's longest does in deep water.</summary>
        const float WaveSlack = 1.25f, SurfMph = 15f;

        static readonly StringBuilder log = new StringBuilder();
        static int failures;
        static void Say(string s) { log.AppendLine(s); Debug.Log("[WaterPace] " + s); }
        static void Check(bool ok, string s) { if (!ok) failures++; Say("  " + (ok ? "ok   " : "FAIL ") + s); }

        struct Spot { public string name, kind; public Vector3 at; public Vector2 bed; }

        public static void Run() { int bad = Go(); if (Application.isBatchMode) EditorApplication.Exit(bad == 0 ? 0 : 1); }

        /// <summary>The check without leaving the editor: how many things failed.</summary>
        public static int Go()
        {
            log.Clear(); failures = 0;
            string scenes = WaterPlayCheck.Env("PSX_PACE_SCENES", "EmeraldIsle"), other = WaterPlayCheck.Env("PSX_PACE_SHADER", "");
            Say($"WATER PACE CHECK {System.DateTime.Now:MM-dd HH:mm}, {SystemInfo.graphicsDeviceType}{(other != "" ? ", with the shader " + other : "")}");
            try { foreach (var id in scenes.Split(',')) Scene(id.Trim(), other); }
            catch (System.Exception e) { Check(false, "THREW " + e.Message); Debug.LogException(e); }
            Say(failures == 0 ? "WATER PACE CHECK: ALL HOLD." : failures + " FAILURE(S).");
            File.WriteAllText(Path.Combine(Directory.GetParent(Application.dataPath).FullName, "PSXRacing_water_pace.txt"), log.ToString());
            return failures;
        }

        static void Scene(string id, string other)
        {
            string path = "Assets/PSXRacing/Scenes/" + id + ".unity";
            if (!File.Exists(path)) { Check(false, path + " is built"); return; }
            EditorSceneManager.OpenScene(path);
            Say(id);
            var water = new List<MeshRenderer>(); var without = new List<string>();
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include))
            {
                var m = r.sharedMaterial;
                if (m == null || m.shader == null || m.shader.name != WaterLook.ShaderName) continue;
                var mesh = r.GetComponent<MeshFilter>()?.sharedMesh;
                if (mesh == null) continue;
                water.Add(r);
                if (!mesh.HasVertexAttribute(VertexAttribute.TexCoord1)) without.Add(r.name);
            }
            Check(without.Count == 0, $"{water.Count} water meshes, {without.Count} without the second uv{(without.Count > 0 ? ": " + string.Join(", ", without) : "")}");
            if (water.Count == 0) return;
            var swap = new Dictionary<Material, Material>();
            foreach (var r in water)
            {
                if (swap.ContainsKey(r.sharedMaterial)) continue;
                var m = new Material(r.sharedMaterial);
                if (other != "") { m.shader = Shader.Find(other); if (m.shader == null) { Check(false, "no shader " + other); return; } }
                swap[r.sharedMaterial] = m;
            }
            foreach (var s in Spots(id, water)) Measure(s, water, swap);
        }

        // ------------------------------------------------------------------ where
        static List<Spot> Spots(string id, List<MeshRenderer> water)
        {
            var o = new List<Spot>();
            Vector3 Near(System.Func<Vector3, Color32, bool> ok, Vector3 to, string only = null)
            {
                Vector3 best = Vector3.positiveInfinity; float d = float.MaxValue;
                foreach (var r in water)
                {
                    if (only != null && !r.name.StartsWith(only)) continue;
                    var mesh = r.GetComponent<MeshFilter>().sharedMesh; var v = mesh.vertices; var c = mesh.colors32;
                    for (int k = 0; k < v.Length; k++)
                    {
                        float q = new Vector2(v[k].x - to.x, v[k].z - to.z).sqrMagnitude;
                        if (q < d && (c.Length == 0 || ok(v[k], c[k]))) { d = q; best = v[k]; }
                    }
                }
                return best;
            }
            float DepthM(Color32 c) => (c.r / 255f - 0.5f) * 24f;
            void Add(string name, string kind, Vector3 at, Vector2 bed = default) { if (at.x < 1e9f) o.Add(new Spot { name = name, kind = kind, at = at, bed = bed }); else Say("  (no spot: " + name + ")"); }
            bool sea = false; foreach (var r in water) sea |= r.sharedMaterial.GetFloat("_OceanWaves") > 0.5f;
            if (sea)
            {
                var b = default(Bounds); foreach (var r in water) if (r.name == "Sea") b = r.bounds;
                if (id == "EmeraldIsle") Add("the water by the owner's spot, 12-23 (the cove north of the start)", "sea", Near((p, c) => DepthM(c) > 1f && c.g < 12, new Vector3(-1672f, 0f, -196f), "Sea"));
                else Add("sheltered water nearest the map's middle", "sea", Near((p, c) => DepthM(c) > 1f && c.g < 12, Vector3.zero, "Sea"));
                // (the wide picture is 307 m across: no surf strip in it, whose breaking fronts are carried by a wave ten times their length)
                var surf = new List<Bounds>(); foreach (var r in water) if (r.name.StartsWith("SeaSurf")) { var e = r.bounds; e.Expand(new Vector3(320f, 1000f, 320f)); surf.Add(e); }
                bool Clear(Vector3 p) { foreach (var e in surf) if (e.Contains(p)) return false; return true; }
                Add("open water, clear of the surf strip", "ocean", Near((p, c) => DepthM(c) > 2.5f && c.g > 240 && Clear(p), new Vector3(-600f, 0f, -900f), "Sea"));
                Add("the sea's far west end", "sea", Near((p, c) => DepthM(c) > 1f && c.g < 250, new Vector3(b.min.x + 60f, 0f, b.center.z), "Sea"));
                Add("the surf strip", "surf", Near((p, c) => DepthM(c) > 1.2f && DepthM(c) < 2f, new Vector3(-600f, 0f, -480f), "SeaSurf"));
                return o;
            }
            // a river: its fastest place, its middle one, and a lake's middle
            var run = new List<(float speed, Vector3 at, Vector2 way)>(); Vector3 lake = Vector3.positiveInfinity; float deepest = 0f;
            foreach (var r in water)
            {
                var mesh = r.GetComponent<MeshFilter>().sharedMesh; var v = mesh.vertices; var c = mesh.colors32; var f = new List<Vector2>(); mesh.GetUVs(1, f);
                if (f.Count != v.Length || c.Length != v.Length) continue;
                for (int k = 0; k < v.Length; k++)
                {
                    if (f[k].sqrMagnitude > 0.0025f && DepthM(c[k]) > 0.35f) run.Add((f[k].magnitude, v[k], f[k].normalized));
                    else if (f[k].sqrMagnitude < 1e-6f && DepthM(c[k]) > deepest) { deepest = DepthM(c[k]); lake = v[k]; }
                }
            }
            run.Sort((a, b) => a.speed.CompareTo(b.speed));
            if (run.Count > 0)
            {
                foreach (var (share, name) in new[] { (0.999f, "the river where it runs fastest"), (0.5f, "the river at its middle speed") })
                { var q = run[(int)((run.Count - 1) * share)]; Add($"{name} ({q.speed * Mph:0.0} mph in its mesh)", "river", q.at, q.way); }
            }
            Add("the lake", "lake", lake);
            return o;
        }

        // ------------------------------------------------------------------ the measurement
        static void Measure(Spot s, List<MeshRenderer> water, Dictionary<Material, Material> swap)
        {
            Say($"  {s.name}: world ({s.at.x:0}, {s.at.z:0}), {new Vector2(s.at.x, s.at.z).magnitude:0} m from the map's origin");
            bool hdWas = Shader.IsKeywordEnabled(WaterLook.Keyword);
            Shader.EnableKeyword(WaterLook.Keyword);
            WaterLook.Weather(out var wind, out _, out _);
            if (wind.magnitude < 1f) wind = new Vector2(3f, 2f);
            try
            {
                foreach (float span in s.kind == "ocean" ? new[] { 25.6f, 307.2f } : new[] { s.kind == "river" ? 12.8f : 25.6f })
                {
                    var map = Draw(s.at, span, T0, 6f, water, swap, wind);
                    // which way the picture's rows and columns lie on the ground
                    int mid = N / 2 * N + N / 2;
                    Vector2 right = (new Vector2(map[mid + 64].r, map[mid + 64].g) - new Vector2(map[mid].r, map[mid].g)) / 64f, up = (new Vector2(map[mid + 64 * N].r, map[mid + 64 * N].g) - new Vector2(map[mid].r, map[mid].g)) / 64f;
                    if (right.magnitude < 1e-4f || up.magnitude < 1e-4f) { Check(false, "no water in the picture"); continue; }
                    var a = Draw(s.at, span, T0, 5f, water, swap, wind); var b = Draw(s.at, span, T0 + Quick, 5f, water, swap, wind);
                    if (Pace(s, span, a, b, Quick, right, up, false) <= (span > 100f ? 1e6f : FastMph)) Pace(s, span, a, Draw(s.at, span, T0 + Slow, 5f, water, swap, wind), Slow, right, up, true);
                    else Pace(s, span, a, b, Quick, right, up, true);
                }
            }
            finally { if (!hdWas) Shader.DisableKeyword(WaterLook.Keyword); }
        }

        static Color[] Draw(Vector3 at, float span, float t, float debug, List<MeshRenderer> water, Dictionary<Material, Material> swap, Vector2 wind)
        {
            var rt = new RenderTexture(N, N, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear); rt.Create();
            var eye = at + Vector3.up * 30f;
            var view = Matrix4x4.Scale(new Vector3(1f, 1f, -1f)) * Matrix4x4.TRS(eye, Quaternion.LookRotation(Vector3.down, Vector3.forward), Vector3.one).inverse;
            var proj = Matrix4x4.Ortho(-span * 0.5f, span * 0.5f, -span * 0.5f, span * 0.5f, 0.3f, 80f);
            var cmd = new CommandBuffer { name = "water pace" };
            cmd.SetRenderTarget(rt); cmd.ClearRenderTarget(true, true, Color.clear);
            cmd.SetViewProjectionMatrices(view, proj);
            cmd.SetGlobalVector("_Time", new Vector4(t / 20f, t, t * 2f, t * 3f));
            cmd.SetGlobalVector("_WorldSpaceCameraPos", eye); cmd.SetGlobalVector("_ScreenParams", new Vector4(N, N, 1f + 1f / N, 1f + 1f / N)); cmd.SetGlobalVector("_ProjectionParams", new Vector4(1f, 0.3f, 80f, 1f / 80f));
            cmd.SetGlobalFloat("_PSXWaterDebug", debug); cmd.SetGlobalVector("_PSXWaterTier", new Vector4(0f, 0f, 1f, 0f)); cmd.SetGlobalFloat("_PSXWaterRain", 0f); cmd.SetGlobalFloat("_PSXWaterRiver2", 2f); cmd.SetGlobalFloat("_PSXSnap", 0f);
            cmd.SetGlobalVector("_PSXWaterWind", new Vector4(wind.normalized.x, wind.normalized.y, wind.magnitude, 1f));
            var box = new Bounds(at, new Vector3(span, 400f, span));
            foreach (var r in water)
                if (r.bounds.Intersects(box)) cmd.DrawMesh(r.GetComponent<MeshFilter>().sharedMesh, r.transform.localToWorldMatrix, swap[r.sharedMaterial], 0, 0);
            cmd.SetGlobalFloat("_PSXWaterDebug", 0f);
            Graphics.ExecuteCommandBuffer(cmd); cmd.Release();
            var was = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(N, N, TextureFormat.RGBAFloat, false, true); tex.ReadPixels(new Rect(0, 0, N, N), 0, 0); RenderTexture.active = was;
            var px = tex.GetPixels(); Object.DestroyImmediate(tex); rt.Release(); Object.DestroyImmediate(rt);
            return px;
        }

        static readonly float[] Bands = { 0.25f, 0.5f, 1f, 2f, 4f, 8f, 16f, 32f, 64f, 128f };

        /// <summary>The current between two moments, mph; tell = judge it and write it down.</summary>
        static float Pace(Spot s, float span, Color[] a, Color[] b, float dt, Vector2 right, Vector2 up, bool tell)
        {
            // the cross spectrum of the two moments, both tilts together
            var re = new double[N * N]; var im = new double[N * N]; double all = 0;
            for (int ch = 0; ch < 2; ch++)
            {
                var fa = Spectrum(a, ch, out var fai); var fb = Spectrum(b, ch, out var fbi);
                for (int k = 0; k < re.Length; k++) { re[k] += fb[k] * fa[k] + fbi[k] * fai[k]; im[k] += fbi[k] * fa[k] - fb[k] * fai[k]; }
            }
            // a picture (row, column) frequency to a ground one: p = right x col + up x row (metres), both axes square to each other
            double pxX = right.magnitude, pxY = up.magnitude; Vector2 ex = right.normalized, ey = up.normalized;
            double sxx = 0, sxy = 0, syy = 0, bx = 0, by = 0; int B = Bands.Length - 1;
            var P = new double[B]; var V = new double[B]; double shortest = System.Math.Max(ShortestM, 4 * System.Math.Max(pxX, pxY)), longest = span / 3.0;
            for (int r = 0; r < N; r++)
                for (int c = 0; c < N; c++)
                {
                    int kc = c < N / 2 ? c : c - N, kr = r < N / 2 ? r : r - N;
                    if (kc == 0 && kr == 0) continue;
                    double kx = 2 * System.Math.PI * kc / (N * pxX), ky = 2 * System.Math.PI * kr / (N * pxY), kk = System.Math.Sqrt(kx * kx + ky * ky), L = 2 * System.Math.PI / kk;
                    if (L < shortest || L > longest) continue;
                    int i = r * N + c; double p = System.Math.Sqrt(re[i] * re[i] + im[i] * im[i]), turn = -System.Math.Atan2(im[i], re[i]) / dt;   // rad/s, + = along k
                    sxx += p * kx * kx; sxy += p * kx * ky; syy += p * ky * ky; bx += p * kx * turn; by += p * ky * turn; all += p;
                    for (int q = 0; q < B; q++) if (L >= Bands[q] && L < Bands[q + 1]) { P[q] += p; V[q] += p * (turn / kk) * (turn / kk); break; }
                }
            if (all <= 1e-12) { if (tell) Check(false, "there are no waves in the picture"); return 0f; }
            double det = sxx * syy - sxy * sxy; Vector2 cur = ex * (float)((bx * syy - by * sxy) / det) + ey * (float)((by * sxx - bx * sxy) / det);
            float mph = cur.magnitude * Mph, head = Mathf.Repeat(Mathf.Atan2(cur.x, cur.y) * Mathf.Rad2Deg, 360f);
            if (!tell) return mph;
            string where = span > 100f ? "swell and chop" : "ripples";
            if (s.kind == "surf") Check(mph <= SurfMph, $"{where}: runs {mph:0.0} mph toward {head:0} deg (a breaking wave in 1-2 m of water: up to {SurfMph:0})");
            else if (s.kind == "river")
            {
                float ang = Vector2.Angle(cur, s.bed);
                Check(mph <= RiverMph && ang <= OffBedDeg, $"{where}: the current is {mph:0.0} mph toward {head:0} deg, {ang:0} deg off its bed (at most {RiverMph:0.0} mph, {OffBedDeg:0} deg)");
                return mph;   // (its waves ride the current)
            }
            else if (span < 100f) { float lim = s.kind == "lake" ? LakeCurrentMph : SeaCurrentMph; Check(mph <= lim, $"{where}: the current is {mph:0.0} mph toward {head:0} deg (at most {lim:0.0})"); }
            for (int q = 0; q < B; q++)
            {
                if (P[q] < all * 0.02) continue;
                float v = Mathf.Sqrt((float)(V[q] / P[q])) * Mph, deep = Mathf.Sqrt(9.81f * Bands[q + 1] / (2f * Mathf.PI)) * Mph, lim = s.kind == "surf" ? SurfMph : deep * WaveSlack;
                Check(v <= lim, $"  waves {Bands[q]:0.##}-{Bands[q + 1]:0.##} m ({100 * P[q] / all:0} % of the picture) run {v:0.0} mph (real ones up to {deep:0.0})");
            }
            return mph;
        }

        static double[] Spectrum(Color[] px, int ch, out double[] im)
        {
            var re = new double[N * N]; im = new double[N * N]; double mean = 0;
            for (int k = 0; k < re.Length; k++) { re[k] = ch == 0 ? px[k].r : px[k].g; mean += re[k]; }
            mean /= re.Length;
            for (int r = 0; r < N; r++) for (int c = 0; c < N; c++) re[r * N + c] = (re[r * N + c] - mean) * (0.5 - 0.5 * System.Math.Cos(2 * System.Math.PI * c / N)) * (0.5 - 0.5 * System.Math.Cos(2 * System.Math.PI * r / N));
            var lr = new double[N]; var li = new double[N];
            for (int r = 0; r < N; r++) { for (int c = 0; c < N; c++) { lr[c] = re[r * N + c]; li[c] = 0; } FFT(lr, li); for (int c = 0; c < N; c++) { re[r * N + c] = lr[c]; im[r * N + c] = li[c]; } }
            for (int c = 0; c < N; c++) { for (int r = 0; r < N; r++) { lr[r] = re[r * N + c]; li[r] = im[r * N + c]; } FFT(lr, li); for (int r = 0; r < N; r++) { re[r * N + c] = lr[r]; im[r * N + c] = li[r]; } }
            return re;
        }

        static void FFT(double[] re, double[] im)
        {
            int n = re.Length;
            for (int i = 1, j = 0; i < n; i++)
            {
                int bit = n >> 1; for (; (j & bit) != 0; bit >>= 1) j ^= bit; j ^= bit;
                if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); }
            }
            for (int len = 2; len <= n; len <<= 1)
            {
                double ang = -2 * System.Math.PI / len, wr = System.Math.Cos(ang), wi = System.Math.Sin(ang);
                for (int i = 0; i < n; i += len)
                {
                    double cr = 1, ci = 0;
                    for (int k = 0; k < len / 2; k++)
                    {
                        int p = i + k, q = p + len / 2; double tr = re[q] * cr - im[q] * ci, ti = re[q] * ci + im[q] * cr;
                        re[q] = re[p] - tr; im[q] = im[p] - ti; re[p] += tr; im[p] += ti;
                        double nr = cr * wr - ci * wi; ci = cr * wi + ci * wr; cr = nr;
                    }
                }
            }
        }
    }
}
