using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// CARS-1219 (owner 12-19, slide 10: "Need license plate lights for cars"). Every car - the player's, rivals and
    /// traffic - lights its rear plate with the running lamps: a small warm incandescent wash over the plate panel,
    /// brightest under the lamp at its top edge, the way a 1999 car's two 5 W plate bulbs light it. No light source of
    /// its own: one additive quad per car (PSX/Glow, one shared material), on and off with the tail lamps.
    ///
    /// Where: <see cref="Table"/> (PlateLamps.Table.cs), measured on every shell by PlateLampProbe.Measure - the flat
    /// upright panel on the centre line nearest under the tail-lamp line. A shell not in it: a hand under the tail lamps.
    /// LAB row "platelamps" (default OFF since PC133; PSX_PLATELAMPS=1 or the LAB row turns it on).
    /// </summary>
    public static partial class PlateLamps
    {
        public static bool On = System.Environment.GetEnvironmentVariable("PSX_PLATELAMPS") == "1";   // OFF until every shell's plate place is checked (PC133: the sedan showed two plates)

        /// <summary>A US plate is 12 x 6 in; the lit patch is the plate and a finger of panel round it.</summary>
        public static readonly Vector2 Size = new Vector2(0.34f, 0.17f);
        /// <summary>Incandescent, a touch warmer than the headlamp's halogen.</summary>
        public static readonly Color Warm = new Color(1.00f, 0.82f, 0.58f);
        /// <summary>PSX/Glow strength: a lit plate, well under the halation knee (no halo, no star).</summary>
        public const float Strength = 0.30f;

        /// <summary>The plate's centre and outward normal in the car's frame, from the table; false if the shell was
        /// not measured.</summary>
        /// <summary>TOOLS: a fresh measurement (PlateLampProbe.Measure) read before the compiled table, so one editor
        /// job can measure and shoot. B: x, width, height.</summary>
        public static Dictionary<string, Vector4> Measured, MeasuredB;

        /// <summary>The plate's centre, outward normal and size in the car's frame (round 3: over the shell's own plate
        /// art or in its recess where it has one, else on the flat panel under the lamps); false if not measured.</summary>
        public static bool For(string key, out Vector3 pos, out Vector3 normal, out Vector2 size)
        {
            Vector4 v = default, w = default;
            bool got = !string.IsNullOrEmpty(key) && ((Measured != null && Measured.TryGetValue(key, out v)) || Table.TryGetValue(key, out v));
            if (got)
            {
                bool gotB = (MeasuredB != null && MeasuredB.TryGetValue(key, out w)) || Table.TryGetValue(key + "#b", out w);
                pos = new Vector3(gotB ? w.x : 0f, v.x, v.y);
                normal = new Vector3(0f, v.z, v.w).normalized;
                size = gotB && w.y > 0.05f ? new Vector2(w.y, w.z) : PlateSize;
                return true;
            }
            pos = Vector3.zero; normal = Vector3.back; size = PlateSize;
            return false;
        }

        public static int Count => Table.Count;

        // ---- round 2 (coordinator 12-19): the PLATE ITSELF, lit by the scene like the body, day and night ----
        /// <summary>A 1999 US plate, 12 x 6 in.</summary>
        public static readonly Vector2 PlateSize = new Vector2(0.305f, 0.152f);
        /// <summary>The lamp's light: the plate and a hand of bumper under it (its spill).</summary>
        public static readonly Vector2 WashSize = new Vector2(0.36f, 0.24f);
        /// <summary>The wash's centre sits this far under the plate's: the bulbs are at the plate's top edge and
        /// their light spills down onto the bumper.</summary>
        public const float WashDrop = 0.035f;

        // 5 x 7 glyphs, rows top to bottom, '#' = ink. Letters without I, O, Q (never on a plate: read as 1 / 0).
        const string GlyphChars = "ABCDEFGHJKLMNPRSTUVWXYZ0123456789";
        static readonly Dictionary<char, string[]> font = BuildFont();
        static Dictionary<char, string[]> BuildFont()
        {
            var f = new Dictionary<char, string[]>();
            void G(char c, params string[] rows) => f[c] = rows;
            G('A', ".###.", "#...#", "#...#", "#####", "#...#", "#...#", "#...#");
            G('B', "####.", "#...#", "#...#", "####.", "#...#", "#...#", "####.");
            G('C', ".###.", "#...#", "#....", "#....", "#....", "#...#", ".###.");
            G('D', "####.", "#...#", "#...#", "#...#", "#...#", "#...#", "####.");
            G('E', "#####", "#....", "#....", "####.", "#....", "#....", "#####");
            G('F', "#####", "#....", "#....", "####.", "#....", "#....", "#....");
            G('G', ".###.", "#...#", "#....", "#.###", "#...#", "#...#", ".###.");
            G('H', "#...#", "#...#", "#...#", "#####", "#...#", "#...#", "#...#");
            G('J', "..###", "...#.", "...#.", "...#.", "...#.", "#..#.", ".##..");
            G('K', "#...#", "#..#.", "#.#..", "##...", "#.#..", "#..#.", "#...#");
            G('L', "#....", "#....", "#....", "#....", "#....", "#....", "#####");
            G('M', "#...#", "##.##", "#.#.#", "#.#.#", "#...#", "#...#", "#...#");
            G('N', "#...#", "##..#", "#.#.#", "#..##", "#...#", "#...#", "#...#");
            G('P', "####.", "#...#", "#...#", "####.", "#....", "#....", "#....");
            G('R', "####.", "#...#", "#...#", "####.", "#.#..", "#..#.", "#...#");
            G('S', ".####", "#....", "#....", ".###.", "....#", "....#", "####.");
            G('T', "#####", "..#..", "..#..", "..#..", "..#..", "..#..", "..#..");
            G('U', "#...#", "#...#", "#...#", "#...#", "#...#", "#...#", ".###.");
            G('V', "#...#", "#...#", "#...#", "#...#", "#...#", ".#.#.", "..#..");
            G('W', "#...#", "#...#", "#...#", "#.#.#", "#.#.#", "##.##", "#...#");
            G('X', "#...#", "#...#", ".#.#.", "..#..", ".#.#.", "#...#", "#...#");
            G('Y', "#...#", "#...#", ".#.#.", "..#..", "..#..", "..#..", "..#..");
            G('Z', "#####", "....#", "...#.", "..#..", ".#...", "#....", "#####");
            G('0', ".###.", "#...#", "#..##", "#.#.#", "##..#", "#...#", ".###.");
            G('1', "..#..", ".##..", "..#..", "..#..", "..#..", "..#..", ".###.");
            G('2', ".###.", "#...#", "....#", "...#.", "..#..", ".#...", "#####");
            G('3', "####.", "....#", "....#", ".###.", "....#", "....#", "####.");
            G('4', "...#.", "..##.", ".#.#.", "#..#.", "#####", "...#.", "...#.");
            G('5', "#####", "#....", "####.", "....#", "....#", "#...#", ".###.");
            G('6', ".###.", "#....", "#....", "####.", "#...#", "#...#", ".###.");
            G('7', "#####", "....#", "...#.", "..#..", ".#...", ".#...", ".#...");
            G('8', ".###.", "#...#", "#...#", ".###.", "#...#", "#...#", ".###.");
            G('9', ".###.", "#...#", "#...#", ".####", "....#", "....#", ".###.");
            return f;
        }

        /// <summary>A generic plate number, stable for one seed: three letters, a gap, four digits.</summary>
        public static string NumberFor(int seed)
        {
            uint h = (uint)seed * 2654435761u ^ 0x9E3779B9u;
            uint Next() { h ^= h << 13; h ^= h >> 17; h ^= h << 5; return h; }
            var c = new char[8];
            for (int i = 0; i < 3; i++) c[i] = GlyphChars[(int)(Next() % 23)];
            c[3] = ' ';
            for (int i = 4; i < 8; i++) c[i] = (char)('0' + (int)(Next() % 10));
            return new string(c);
        }

        static readonly Dictionary<string, Texture2D> faces = new Dictionary<string, Texture2D>();

        /// <summary>The plate's face for one number: off-white, a thin raised rim (light outer edge, shadowed inner),
        /// dark embossed characters with a light top-left edge and a shadow under them. Generated, point-sampled.</summary>
        public static Texture2D FaceTex(string number)
        {
            if (faces.TryGetValue(number, out var t) && t != null) return t;
            const int W = 192, H = 96;
            t = new Texture2D(W, H, TextureFormat.RGBA32, false)
            { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point, name = "Plate " + number };
            var px = new Color32[W * H];
            var field = new Color32(222, 220, 208, 255);
            var rimHi = new Color32(240, 240, 234, 255);
            var rimLo = new Color32(150, 150, 146, 255);
            var ink = new Color32(30, 36, 62, 255);
            var inkHi = new Color32(90, 98, 128, 255);
            var shade = new Color32(176, 175, 166, 255);
            for (int i = 0; i < px.Length; i++) px[i] = field;
            void P(int x, int y, Color32 c) { if (x >= 0 && x < W && y >= 0 && y < H) px[(H - 1 - y) * W + x] = c; }   // y down
            for (int x = 0; x < W; x++) { P(x, 0, rimLo); P(x, 1, rimHi); P(x, 2, rimHi); P(x, 3, rimLo); P(x, H - 1, rimLo); P(x, H - 2, rimHi); P(x, H - 3, rimHi); P(x, H - 4, rimLo); }
            for (int y = 0; y < H; y++) { P(0, y, rimLo); P(1, y, rimHi); P(2, y, rimHi); P(3, y, rimLo); P(W - 1, y, rimLo); P(W - 2, y, rimHi); P(W - 3, y, rimHi); P(W - 4, y, rimLo); }
            // two mounting holes
            foreach (int hx in new[] { 40, W - 41 }) for (int dy = 0; dy < 3; dy++) for (int dx = 0; dx < 3; dx++) P(hx + dx, 9 + dy, rimLo);
            const int sx = 3, sy = 7, gw = 5 * sx, gap = 4, space = 14;
            int total = 7 * gw + 6 * gap + space;
            int x0 = (W - total) / 2, y0 = (H - 7 * sy) / 2 + 4;
            int cx = x0;
            foreach (char ch in number)
            {
                if (ch == ' ') { cx += space - gap; continue; }
                if (!font.TryGetValue(ch, out var rows)) { cx += gw + gap; continue; }
                for (int r = 0; r < 7; r++)
                    for (int col = 0; col < 5; col++)
                    {
                        if (rows[r][col] != '#') continue;
                        for (int yy = 0; yy < sy; yy++)
                            for (int xx = 0; xx < sx; xx++)
                            {
                                int X = cx + col * sx + xx, Y = y0 + r * sy + yy;
                                P(X + 1, Y + 2, shade);   // the emboss's shadow, down-right
                            }
                    }
                for (int r = 0; r < 7; r++)
                    for (int col = 0; col < 5; col++)
                    {
                        if (rows[r][col] != '#') continue;
                        bool topEdge = r == 0 || rows[r - 1][col] != '#';
                        for (int yy = 0; yy < sy; yy++)
                            for (int xx = 0; xx < sx; xx++)
                                P(cx + col * sx + xx, y0 + r * sy + yy, topEdge && yy == 0 ? inkHi : ink);
                    }
                cx += gw + gap;
            }
            t.SetPixels32(px);
            t.Apply(false, false);
            if (faces.Count > 96) faces.Clear();
            faces[number] = t;
            return t;
        }

        static Material faceBase;
        static readonly Dictionary<string, Material> faceMats = new Dictionary<string, Material>();
        /// <summary>The plate's material: PSX/Lit (the scene's light, sun, lamps and fog, like the paint's), one per
        /// number.</summary>
        public static Material FaceMat(string number)
        {
            if (faceMats.TryGetValue(number, out var m) && m != null) return m;
            if (faceBase == null)
            {
                var sh = Shader.Find("PSX/Lit");
                if (sh == null) return null;
                faceBase = new Material(sh) { name = "Plate" };
            }
            m = new Material(faceBase) { name = "Plate " + number, mainTexture = FaceTex(number) };
            if (m.HasProperty("_Color")) m.SetColor("_Color", Color.white);
            if (faceMats.Count > 96) faceMats.Clear();
            faceMats[number] = m;
            return m;
        }

        static Texture2D washTex;
        /// <summary>The lamp's light (round 2): two small bulbs hidden over the plate's top edge. Brightest along that
        /// edge, falling off down the plate and to its corners, a little spill on the bumper under it, nothing above
        /// the bulbs. The quad is <see cref="WashSize"/>, the plate's top edge at 0.80 of its height.</summary>
        public static Texture2D WashTex
        {
            get
            {
                if (washTex != null) return washTex;
                const int w = 72, h = 48;
                washTex = new Texture2D(w, h, TextureFormat.RGBA32, false)
                { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "PlateWash" };
                var px = new Color32[w * h];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        float u = (x + 0.5f) / w * WashSize.x, v = (y + 0.5f) / h * WashSize.y;   // metres, v up
                        float topY = WashSize.y * 0.80f;
                        float a = 0f;
                        foreach (float bx in new[] { WashSize.x * 0.30f, WashSize.x * 0.70f })
                        {
                            float dx = u - bx, dy = topY + 0.01f - v;
                            if (dy < 0f) continue;                          // above the bulbs: dark
                            float d2 = dx * dx * 1.6f + dy * dy;
                            a += 0.0045f / (0.0045f + d2 * 1.0f);          // a bulb's falloff (half at ~7 cm)
                        }
                        a = Mathf.Clamp01(a * 0.62f);
                        float edgeX = Mathf.Clamp01(Mathf.Min(u, WashSize.x - u) / 0.03f);
                        float edgeY = Mathf.Clamp01(v / 0.04f);
                        a *= edgeX * edgeY;
                        px[y * w + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                    }
                washTex.SetPixels32(px);
                washTex.Apply();
                return washTex;
            }
        }
    }
}
