using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.Devices
{
    /// <summary>
    /// THE SMALL SCREEN of the phone: dark dots on pale green, 96 by 72 of them, drawn here into the 384 x 288 picture the
    /// handset's Screen part shows (4 x 4 pixels a dot, a hair of green between them, as on those screens). Our own letters.
    /// </summary>
    public sealed class PhoneLcd
    {
        public const int W = 96, H = 72, Dot = 4;
        static readonly Color32 On = new Color32(26, 34, 22, 255), Off = new Color32(142, 164, 104, 255), Seam = new Color32(137, 158, 100, 255), Dark = new Color32(116, 134, 86, 255);

        readonly bool[] dots = new bool[W * H];
        readonly Color32[] px = new Color32[W * Dot * H * Dot];
        public readonly Texture2D Picture;
        string drawn;
        bool drawnLit;

        public PhoneLcd()
        {
            Picture = new Texture2D(W * Dot, H * Dot, TextureFormat.RGBA32, true) { name = "PhoneLcd", filterMode = FilterMode.Trilinear, anisoLevel = 4,   // (small on the desk: without its smaller pictures the letters lose dots)
                wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
        }

        public void Free() { if (Application.isPlaying) Object.Destroy(Picture); else Object.DestroyImmediate(Picture); }

        /// <summary>What is on it: a line at the top (small), up to three in the middle (large where they fit), one at the foot. Drawn only when it has changed (true).</summary>
        public bool Show(string top, string[] middle, string foot, bool bars, bool lit)
        {
            string all = top + "\n" + string.Join("\n", middle) + "\n" + foot + bars;
            if (all == drawn && lit == drawnLit) return false;
            drawn = all; drawnLit = lit;
            System.Array.Clear(dots, 0, dots.Length);
            if (bars)
            {   // signal at the left, charge at the right
                for (int i = 0; i < 4; i++) { Fill(3, 57 - i * 8, 2 + i, 6); Fill(W - 5 - i, 57 - i * 8, 2 + i, 6); }
            }
            int l = bars ? 9 : 1, w = W - 2 * l;
            Line(top, l, 7, w, 1);   // (some dots off the edges: a housing's round window covers them)
            int n = 0;
            foreach (var m in middle) if (!string.IsNullOrEmpty(m)) n++;
            bool large = n < 3;
            foreach (var m in middle) if (!string.IsNullOrEmpty(m) && m.Length * 12 > w + 2) large = false;   // (a name in two lines: both of one size)
            int y = n <= 1 ? 29 : n == 2 ? large ? 21 : 26 : 18;
            foreach (var m in middle)
            {
                if (string.IsNullOrEmpty(m)) continue;
                int size = large ? 2 : 1;
                Line(m, l, y, w, size);
                y += size == 2 ? 18 : 12;
            }
            Line(foot, l, H - 14, w, 1);
            var ground = lit ? Off : Dark; var seam = lit ? Seam : Dark;
            for (int j = 0; j < H; j++)
                for (int i = 0; i < W; i++)
                {
                    bool on = dots[j * W + i];
                    int at = (H - 1 - j) * Dot * W * Dot + i * Dot;
                    for (int b = 0; b < Dot; b++)
                        for (int a = 0; a < Dot; a++)
                            px[at + b * W * Dot + a] = on && a < Dot - 1 && b > 0 ? On : a == Dot - 1 || b == 0 ? seam : ground;
                }
            Picture.SetPixels32(px);
            Picture.Apply(true);
            return true;
        }

        void Fill(int x, int y, int w, int h)
        {
            for (int j = y; j < y + h; j++) for (int i = x; i < x + w; i++) if (i >= 0 && i < W && j >= 0 && j < H) dots[j * W + i] = true;
        }

        /// <summary>One line in the middle of its width; what does not fit loses whole words at its end, then letters.</summary>
        void Line(string s, int l, int y, int w, int size)
        {
            if (string.IsNullOrEmpty(s)) return;
            s = s.ToUpperInvariant();
            int most = (w + size) / (6 * size);
            while (s.Length > most && s.LastIndexOf(' ') > 3) s = s.Substring(0, s.LastIndexOf(' '));
            if (s.Length > most) s = s.Substring(0, most);
            int x = l + (w - s.Length * 6 * size + size) / 2;
            foreach (char c in s) { Letter(dots, W, H, c, x, y, size); x += 6 * size; }
        }

        // ---------------- our own letters, 5 x 7 ----------------
        // A row is five bits, the left one first.
        static readonly Dictionary<char, byte[]> Font = new Dictionary<char, byte[]>
        {
            { 'A', B(14, 17, 17, 31, 17, 17, 17) }, { 'B', B(30, 17, 17, 30, 17, 17, 30) }, { 'C', B(14, 17, 16, 16, 16, 17, 14) }, { 'D', B(30, 17, 17, 17, 17, 17, 30) },
            { 'E', B(31, 16, 16, 30, 16, 16, 31) }, { 'F', B(31, 16, 16, 30, 16, 16, 16) }, { 'G', B(14, 17, 16, 23, 17, 17, 15) }, { 'H', B(17, 17, 17, 31, 17, 17, 17) },
            { 'I', B(14, 4, 4, 4, 4, 4, 14) }, { 'J', B(7, 2, 2, 2, 2, 18, 12) }, { 'K', B(17, 18, 20, 24, 20, 18, 17) }, { 'L', B(16, 16, 16, 16, 16, 16, 31) },
            { 'M', B(17, 27, 21, 21, 17, 17, 17) }, { 'N', B(17, 25, 21, 19, 17, 17, 17) }, { 'O', B(14, 17, 17, 17, 17, 17, 14) }, { 'P', B(30, 17, 17, 30, 16, 16, 16) },
            { 'Q', B(14, 17, 17, 17, 21, 18, 13) }, { 'R', B(30, 17, 17, 30, 20, 18, 17) }, { 'S', B(15, 16, 16, 14, 1, 1, 30) }, { 'T', B(31, 4, 4, 4, 4, 4, 4) },
            { 'U', B(17, 17, 17, 17, 17, 17, 14) }, { 'V', B(17, 17, 17, 17, 17, 10, 4) }, { 'W', B(17, 17, 17, 21, 21, 27, 17) }, { 'X', B(17, 17, 10, 4, 10, 17, 17) },
            { 'Y', B(17, 17, 10, 4, 4, 4, 4) }, { 'Z', B(31, 1, 2, 4, 8, 16, 31) },
            { '0', B(14, 17, 19, 21, 25, 17, 14) }, { '1', B(4, 12, 4, 4, 4, 4, 14) }, { '2', B(14, 17, 1, 6, 8, 16, 31) }, { '3', B(30, 1, 1, 14, 1, 1, 30) },
            { '4', B(2, 6, 10, 18, 31, 2, 2) }, { '5', B(31, 16, 30, 1, 1, 17, 14) }, { '6', B(6, 8, 16, 30, 17, 17, 14) }, { '7', B(31, 1, 2, 4, 8, 8, 8) },
            { '8', B(14, 17, 17, 14, 17, 17, 14) }, { '9', B(14, 17, 17, 15, 1, 2, 12) },
            { '-', B(0, 0, 0, 14, 0, 0, 0) }, { '.', B(0, 0, 0, 0, 0, 12, 12) }, { ',', B(0, 0, 0, 0, 12, 4, 8) }, { '\'', B(4, 4, 8, 0, 0, 0, 0) }, { '&', B(12, 18, 20, 8, 21, 18, 13) },
            { ':', B(0, 12, 12, 0, 12, 12, 0) }, { '?', B(14, 17, 1, 2, 4, 0, 4) }, { '!', B(4, 4, 4, 4, 4, 0, 4) }, { '/', B(1, 1, 2, 4, 8, 16, 16) },
            { '#', B(10, 10, 31, 10, 31, 10, 10) }, { '*', B(0, 4, 21, 14, 21, 4, 0) }, { '$', B(4, 15, 20, 14, 5, 30, 4) }, { '(', B(2, 4, 8, 8, 8, 4, 2) }, { ')', B(8, 4, 2, 2, 2, 4, 8) },
            { '+', B(0, 4, 4, 31, 4, 4, 0) },
        };
        static byte[] B(params byte[] rows) => rows;

        /// <summary>One letter into a field of dots, its upper left corner at x, y (row 0 on top).</summary>
        public static void Letter(bool[] field, int w, int h, char c, int x, int y, int size)
        {
            if (!Font.TryGetValue(char.ToUpperInvariant(c), out var rows)) return;
            for (int r = 0; r < 7 * size; r++)
                for (int k = 0; k < 5 * size; k++)
                {
                    if ((rows[r / size] >> (4 - k / size) & 1) == 0) continue;
                    int i = x + k, j = y + r;
                    if (i >= 0 && i < w && j >= 0 && j < h) field[j * w + i] = true;
                }
        }
    }
}
