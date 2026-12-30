using System;
using System.Collections.Generic;
using PSXRacing.City;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE TREE'S LAMPS AND THE SCORE BOARDS (dragtree-1225). 1999: every lamp is a bulb behind a tinted lens under a black visor,
    /// and a board is a grid of small bulbs. A bulb takes a moment to come up and longer to go out. One mesh and one 32-texel
    /// picture for both trees, one picture a board; a picture is written only when a lamp or a figure changes.
    /// </summary>
    public sealed class DragTree
    {
        // seven rows from the top: pre-stage, stage (two small bulbs each), three ambers, green, red
        static readonly float[] Rows = { 2.58f, 2.41f, 2.13f, 1.85f, 1.57f, 1.29f, 1.01f };
        static readonly Color32[] Lit =
        {
            new Color32(255, 214, 120, 255), new Color32(255, 214, 120, 255), new Color32(255, 176, 44, 255), new Color32(255, 176, 44, 255),
            new Color32(255, 176, 44, 255), new Color32(96, 236, 168, 255), new Color32(255, 62, 30, 255),
        };
        static readonly Color32[] Dark =
        {
            new Color32(52, 44, 26, 255), new Color32(52, 44, 26, 255), new Color32(46, 32, 8, 255), new Color32(46, 32, 8, 255),
            new Color32(46, 32, 8, 255), new Color32(8, 36, 24, 255), new Color32(46, 10, 8, 255),
        };
        /// <summary>A lamp's colour, lit or dark (the small picture on the HUD).</summary>
        internal static Color32 Of(int lamp, bool on) => on ? Lit[lamp] : Dark[lamp];
        const float TreeS = 12.2f, Face = 0.11f, SideT = 0.24f, UpTau = 0.035f, OutTau = 0.075f, HaloMul = 0.34f;
        /// <summary>The two trees' places across the strip: one for the two lanes on each side of the middle wall.</summary>
        public static readonly float[] TreeT = { -9.3f, 9.3f };

        readonly float[] level = new float[2 * 2 * DragClock.Lamps], want = new float[2 * 2 * DragClock.Lamps];
        readonly Texture2D lamps; readonly Color32[] px = new Color32[32]; readonly Mesh haloMesh; readonly MeshRenderer haloRenderer; readonly Color32[] haloCols;
        readonly Board[] boards = new Board[2];
        bool haloShown;

        public DragTree(DragSite site, Transform under, Material lens, Material black)
        {
            var root = new GameObject("Drag tree"); root.transform.SetParent(under, false);
            var o = site.World(TreeS, 0f, 0f); root.transform.position = o;
            lamps = new Texture2D(32, 1, TextureFormat.RGBA32, false) { name = "DragStrip tree", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = DragStrip.WithCity };
            var L = new Solid(); var V = new Solid(); var at = new List<Vector3>();
            for (int tree = 0; tree < 2; tree++)
            {
                float foot = Foot(site, TreeS, TreeT[tree]);
                for (int side = 0; side < 2; side++)
                    for (int k = 0; k < DragClock.Lamps; k++)
                    {
                        float t = TreeT[tree] + (side == 0 ? -SideT : SideT), y = foot + Rows[k]; var uv = new Vector2((Index(tree, side, k) + 0.5f) / 32f, 0.5f);
                        bool small = k < 2; float r = small ? 0.045f : 0.095f;
                        for (int b = small ? -1 : 0; b <= (small ? 1 : 0); b += 2)
                        {
                            float c = t + b * 0.075f;
                            Disc(L, site, o, TreeS - Face - 0.012f, c, y, r, uv);
                            Visor(V, site, o, TreeS - Face, c, y, r + 0.012f, small ? 0.05f : 0.13f);
                            if (!small) break;
                        }
                        at.Add(site.World(TreeS - Face - 0.05f, t, y) - o);
                    }
            }
            var mat = new Material(lens) { name = "DragStrip tree lamps", hideFlags = DragStrip.WithCity, mainTexture = lamps };
            mat.SetColor("_Color", Color.white); mat.SetFloat("_Emission", 1f);
            Stand(root.transform, "lamps", L.Mesh("Drag tree lamps"), mat); Stand(root.transform, "visors", V.Mesh("Drag tree visors"), black);
            haloMesh = NightGlow.BuildHaloMesh(at, HaloMul); haloMesh.hideFlags = DragStrip.WithCity;
            // (each glow only toward the start: PSX/Halo's own cut, as a traffic signal's)
            float yaw = Mathf.Atan2(-site.Down.x, -site.Down.z); var uv1 = new Vector2[haloMesh.vertexCount]; for (int i = 0; i < uv1.Length; i++) uv1[i] = new Vector2(HaloMul, 10f + yaw);
            haloMesh.uv2 = uv1; haloCols = new Color32[haloMesh.vertexCount];
            haloRenderer = Stand(root.transform, "glow", haloMesh, CitySignals.HaloMaterial()); haloRenderer.enabled = false;
            for (int i = 0; i < 2; i++) boards[i] = new Board(site, root.transform, lens, i);
            Write();
        }

        static int Index(int tree, int side, int lamp) => (tree * 2 + side) * DragClock.Lamps + lamp;
        /// <summary>The paving's height (the site's lawn lies 5 cm under it).</summary>
        internal static float Foot(DragSite site, float s, float t) => site.Lawn(s, t) + 0.05f;

        /// <summary>The lamps of a tree's side as they should stand now.</summary>
        public void Show(int tree, int side, DragClock.Lamp on)
        {
            for (int k = 0; k < DragClock.Lamps; k++) want[Index(tree, side, k)] = ((int)on & (1 << k)) != 0 ? 1f : 0f;
        }
        public void Dim(int tree) { Show(tree, 0, DragClock.Lamp.None); Show(tree, 1, DragClock.Lamp.None); }

        /// <summary>Once a frame.</summary>
        public void Tick(float dt)
        {
            bool moved = false;
            for (int i = 0; i < level.Length; i++)
            {
                if (level[i] == want[i]) continue;
                float to = Mathf.Lerp(want[i], level[i], Mathf.Exp(-dt / (want[i] > level[i] ? UpTau : OutTau)));
                level[i] = Mathf.Abs(to - want[i]) < 0.01f ? want[i] : to; moved = true;
            }
            bool night = NightGlow.On; if (night != haloShown) { haloShown = night; haloRenderer.enabled = night && haloRenderer.sharedMaterial != null; moved = true; }
            if (moved) Write();
        }
        void Write()
        {
            for (int i = 0; i < level.Length; i++)
            {
                int k = i % DragClock.Lamps; px[i] = Color32.Lerp(Dark[k], Lit[k], level[i]);
                var h = Color32.Lerp(new Color32(0, 0, 0, 255), Lit[k], k < 2 ? 0.45f * level[i] : level[i]); int v = i * 4;
                haloCols[v] = haloCols[v + 1] = haloCols[v + 2] = haloCols[v + 3] = h;
            }
            lamps.SetPixels32(px); lamps.Apply(false, false);
            if (haloShown) haloMesh.colors32 = haloCols;
        }

        public void Post(int pair, string a, string b, string c, string d) { boards[pair].Post(a, b, c, d); posted[pair] = Time.time; }
        readonly float[] posted = { -99f, -99f };
        /// <summary>The strip is shut: the boards say so, a run's times first for a quarter of a minute.</summary>
        public void Closed(int pair, string why) { if (Time.time - posted[pair] > 15f) boards[pair].Post(why, "", why == "" ? "" : "CLOSED", ""); }

        // ---- the shapes ----------------------------------------------------------------------------------------------
        sealed class Solid
        {
            public readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>(); public readonly List<Vector2> uv = new List<Vector2>(); public readonly List<int> t = new List<int>();
            public Mesh Mesh(string name)
            {
                var m = new Mesh { name = name, hideFlags = DragStrip.WithCity }; m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0); m.RecalculateBounds(); m.UploadMeshData(true); return m;
            }
        }
        static MeshRenderer Stand(Transform under, string name, Mesh m, Material mat)
        {
            var go = new GameObject("Drag tree " + name); go.transform.SetParent(under, false); go.AddComponent<MeshFilter>().sharedMesh = m;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off; SunShadows.Exclude(go);
            return r;
        }
        /// <summary>A round face toward the start (clockwise as the driver sees it).</summary>
        static void Disc(Solid m, DragSite site, Vector3 o, float s, float t, float y, float r, Vector2 uv)
        {
            const int N = 16; int i0 = m.v.Count; var n = -site.Down;
            m.v.Add(site.World(s, t, y) - o); m.n.Add(n); m.uv.Add(uv);
            for (int i = 0; i < N; i++) { float a = 2f * Mathf.PI * i / N; m.v.Add(site.World(s, t + r * Mathf.Sin(a), y + r * Mathf.Cos(a)) - o); m.n.Add(n); m.uv.Add(uv); }
            for (int i = 0; i < N; i++) { m.t.Add(i0); m.t.Add(i0 + 1 + i); m.t.Add(i0 + 1 + (i + 1) % N); }
        }
        /// <summary>The hood over a lens: the upper three fifths of a tube, seen from both sides.</summary>
        static void Visor(Solid m, DragSite site, Vector3 o, float s, float t, float y, float r, float deep)
        {
            const int N = 10; const float From = -1.9f, To = 1.9f;
            for (int i = 0; i < N; i++)
            {
                float a = Mathf.Lerp(From, To, i / (float)N), b = Mathf.Lerp(From, To, (i + 1) / (float)N), mid = 0.5f * (a + b);
                Vector3 P(float w, float back) => site.World(s - back, t + r * Mathf.Sin(w), y + r * Mathf.Cos(w)) - o;
                Vector3 A = P(a, 0f), B = P(b, 0f), C = P(b, deep), D = P(a, deep), up = (site.Right * Mathf.Sin(mid) + Vector3.up * Mathf.Cos(mid)).normalized;
                for (int side = 0; side < 2; side++)
                {
                    int k = m.v.Count; var n = side == 0 ? up : -up; m.v.Add(A); m.v.Add(B); m.v.Add(C); m.v.Add(D); for (int q = 0; q < 4; q++) { m.n.Add(n); m.uv.Add(new Vector2(0.5f, 0.5f)); }
                    bool flip = Vector3.Dot(Vector3.Cross(B - A, C - A), n) < 0f;
                    if (!flip) { m.t.Add(k); m.t.Add(k + 1); m.t.Add(k + 2); m.t.Add(k); m.t.Add(k + 2); m.t.Add(k + 3); } else { m.t.Add(k); m.t.Add(k + 2); m.t.Add(k + 1); m.t.Add(k); m.t.Add(k + 3); m.t.Add(k + 2); }
                }
            }
        }

        // ---- the boards ------------------------------------------------------------------------------------------------
        /// <summary>One board past the finish: four lines of seven figures, 44 by 32 bulbs on 25 by 18 feet.</summary>
        sealed class Board
        {
            const int W = 44, H = 32, Dot = 4; readonly Texture2D tex; readonly Color32[] px = new Color32[W * Dot * H * Dot]; readonly bool[] on = new bool[W * H]; string was;
            static readonly Color32 Bulb = new Color32(255, 206, 110, 255), Out = new Color32(40, 36, 28, 255), Sheet = new Color32(12, 12, 13, 255);
            static readonly string[] Shape = { "01110100011001110101110011000101110", "00100011000010000100001000010001110", "01110100010000100010001000100011111", "11111000100010000010000011000101110",
                "00010001100101010010111110001000010", "11111100001111000001000011000101110", "00110010001000011110100011000101110", "11111000010001000100010000100001000", "01110100011000101110100011000101110", "01110100011000101111000010001001100" };
            const string L_ = "10000100001000010000100001000011111", R_ = "11110100011000111110101001001010001", E_ = "11111100001000011110100001000011111", D_ = "11100100101000110001100011001011100", W_ = "10001100011000110101101011010101010",
                A_ = "01110100011000111111100011000110001", C_ = "01110100011000010000100001000101110", S_ = "01111100001000001110000010000111110", T_ = "11111001000010000100001000010000100",
                I_ = "01110001000010000100001000010001110", N_ = "10001100011100110101100111000110001", F_ = "11111100001000011110100001000010000", U_ = "10001100011000110001100011000101110", O_ = "01110100011000110001100011000101110";
            internal static string Of(char c)
            {
                if (c >= '0' && c <= '9') return Shape[c - '0'];
                if (c == '<') return "00010001100111011111011100011000010"; if (c == '>') return "01000011000111011111011100110001000";
                switch (c) { case 'L': return L_; case 'R': return R_; case 'E': return E_; case 'D': return D_; case 'W': return W_; case 'I': return I_; case 'N': return N_; case 'F': return F_; case 'U': return U_; case 'O': return O_; case 'A': return A_; case 'C': return C_; case 'S': return S_; case 'T': return T_; }
                return null;
            }
            public Board(DragSite site, Transform under, Material lens, int pair)
            {
                float t = pair == 0 ? -28f : 26f, s = 412.5f, y = Foot(site, s, t) + 5.3f; const float hw = 3.8f, h = 5.5f;
                tex = new Texture2D(W * Dot, H * Dot, TextureFormat.RGBA32, true) { name = "DragStrip board " + pair, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, anisoLevel = 4, hideFlags = DragStrip.WithCity };
                var m = new Solid(); var o = under.position;
                m.v.Add(site.World(s, t - hw, y) - o); m.v.Add(site.World(s, t - hw, y + h) - o); m.v.Add(site.World(s, t + hw, y + h) - o); m.v.Add(site.World(s, t + hw, y) - o);
                m.uv.Add(new Vector2(0f, 0f)); m.uv.Add(new Vector2(0f, 1f)); m.uv.Add(new Vector2(1f, 1f)); m.uv.Add(new Vector2(1f, 0f)); for (int i = 0; i < 4; i++) m.n.Add(-site.Down);
                m.t.AddRange(new[] { 0, 1, 2, 0, 2, 3 });
                var mat = new Material(lens) { name = tex.name, hideFlags = DragStrip.WithCity, mainTexture = tex }; mat.SetColor("_Color", Color.white); mat.SetFloat("_Emission", 1f);
                Stand(under, "board " + pair, m.Mesh(tex.name), mat);
                Post("", "", "", "");
            }
            public void Post(string a, string b, string c, string d)
            {
                string all = a + "|" + b + "|" + c + "|" + d; if (all == was) return; was = all;
                Array.Clear(on, 0, on.Length); Line(a, 0); Line(b, 1); Line(c, 2); Line(d, 3);
                Paint(px, on, W, H); tex.SetPixels32(px); tex.Apply(true, false);
            }
            internal static void Paint(Color32[] px, bool[] on, int w, int h)
            {
                for (int y = 0; y < h * Dot; y++)
                    for (int x = 0; x < w * Dot; x++)
                    {
                        float dx = x % Dot - 1.5f, dy = y % Dot - 1.5f; bool round = dx * dx + dy * dy < 3f; int row = h - 1 - y / Dot;
                        px[y * w * Dot + x] = !round ? Sheet : on[row * w + x / Dot] ? Bulb : Out;
                    }
            }
            /// <summary>Right-aligned; a point takes two columns, a figure six.</summary>
            void Line(string s, int line)
            {
                if (string.IsNullOrEmpty(s)) return;
                int wide = 0; foreach (char c in s) wide += c == '.' ? 2 : 6; int x = W - 1 - wide + 1;
                foreach (char c in s)
                {
                    if (c == '.') { Set(x, line * 8 + 6); x += 2; continue; }
                    var f = Of(c); if (f != null) for (int i = 0; i < 35; i++) if (f[i] == '1') Set(x + i % 5, line * 8 + i / 5);
                    x += 6;
                }
            }
            void Set(int x, int y) { if (x >= 0 && x < W && y >= 0 && y < H) on[y * W + x] = true; }
        }

        /// <summary>The sign ahead of the line: an arrow and two lane numbers in bulbs, on two posts. Dark while nobody is called.</summary>
        public sealed class Sign
        {
            const int W = 20, H = 9, Dot = 4; readonly Texture2D tex; readonly Color32[] px = new Color32[W * Dot * H * Dot]; string was;
            public Sign(DragSite site, Transform under, Material lens, Material black, float s, float t)
            {
                var root = new GameObject("Drag line sign"); root.transform.SetParent(under, false); float foot = Foot(site, s, t); var o = site.World(s, t, foot); root.transform.position = o;
                var n = (site.Down * 6.5f - site.Right * 16.5f).normalized; var right = Vector3.Cross(Vector3.up, -n); const float hw = 0.95f, y0 = 1.75f, h = 0.855f;
                tex = new Texture2D(W * Dot, H * Dot, TextureFormat.RGBA32, true) { name = "DragStrip line sign", filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, anisoLevel = 4, hideFlags = DragStrip.WithCity };
                var m = new Solid(); m.v.Add(-right * hw + Vector3.up * y0); m.v.Add(-right * hw + Vector3.up * (y0 + h)); m.v.Add(right * hw + Vector3.up * (y0 + h)); m.v.Add(right * hw + Vector3.up * y0);
                m.uv.Add(new Vector2(0f, 0f)); m.uv.Add(new Vector2(0f, 1f)); m.uv.Add(new Vector2(1f, 1f)); m.uv.Add(new Vector2(1f, 0f)); for (int i = 0; i < 4; i++) m.n.Add(n); m.t.AddRange(new[] { 0, 1, 2, 0, 2, 3 });
                var mat = new Material(lens) { name = tex.name, hideFlags = DragStrip.WithCity, mainTexture = tex }; mat.SetColor("_Color", Color.white); mat.SetFloat("_Emission", 1f);
                Stand(root.transform, "line sign", m.Mesh(tex.name), mat);
                var b = new Solid(); Block(b, -n * 0.10f + Vector3.up * (y0 + 0.5f * h), right * (hw + 0.06f), Vector3.up * (0.5f * h + 0.06f), n * 0.085f);
                for (int i = -1; i <= 1; i += 2) Block(b, -n * 0.13f + right * (i * 0.6f) + Vector3.up * (0.5f * y0 - 0.15f), right * 0.045f, Vector3.up * (0.5f * y0 + 0.15f), n * 0.045f);
                Stand(root.transform, "line sign frame", b.Mesh("Drag line sign frame"), black);
                var solid = new GameObject("solid"); solid.transform.SetParent(root.transform, false); solid.transform.rotation = Quaternion.LookRotation(n);
                var box = solid.AddComponent<BoxCollider>(); box.center = new Vector3(0f, 1.3f, -0.12f); box.size = new Vector3(1.5f, 2.6f, 0.2f);
                Post("");
            }
            static void Block(Solid m, Vector3 at, Vector3 x, Vector3 y, Vector3 z)
            {
                void Face(Vector3 n, Vector3 u, Vector3 v)
                {
                    int i = m.v.Count; m.v.Add(at + n - u - v); m.v.Add(at + n - u + v); m.v.Add(at + n + u + v); m.v.Add(at + n + u - v); for (int k = 0; k < 4; k++) { m.n.Add(n.normalized); m.uv.Add(new Vector2(0.5f, 0.5f)); }
                    bool flip = Vector3.Dot(Vector3.Cross(v, u + v), n) < 0f; m.t.AddRange(flip ? new[] { i, i + 2, i + 1, i, i + 3, i + 2 } : new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
                }
                Face(z, x, y); Face(-z, x, y); Face(x, z, y); Face(-x, z, y); Face(y, x, z); Face(-y, x, z);
            }
            /// <summary>Four letters, four bulbs wide: RAIN, SNOW.</summary>
            static string Slim(char c)
            {
                switch (c)
                {
                    case 'R': return "1110100110011110101010011001"; case 'A': return "0110100110011111100110011001"; case 'I': return "1110010001000100010001001110"; case 'N': return "1001110111011011101110011001";
                    case 'S': return "0111100010000110000100011110"; case 'O': return "0110100110011001100110010110"; case 'W': return "1001100110011001111111111001"; default: return null;
                }
            }
            public void Post(string s)
            {
                if (s == was) return; was = s; var on = new bool[W * H]; int x = 1;
                if (s.Length == 4) { x = 0; foreach (char c in s) { var f = Slim(c); if (f != null) for (int i = 0; i < 28; i++) if (f[i] == '1') on[(1 + i / 4) * W + x + i % 4] = true; x += 5; } Board.Paint(px, on, W, H); tex.SetPixels32(px); tex.Apply(true, false); return; }
                foreach (char c in s) { var f = Board.Of(c); if (f != null) for (int i = 0; i < 35; i++) if (f[i] == '1') on[(1 + i / 5) * W + x + i % 5] = true; x += 6; if (x + 5 > W) break; }
                Board.Paint(px, on, W, H); tex.SetPixels32(px); tex.Apply(true, false);
            }
        }
    }
}
