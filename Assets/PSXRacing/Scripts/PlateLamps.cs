using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// CARS-1219 / PLATES-1220 (owner 12-19 slide 10, 12-20 slides 2 and 3). Every car - the player's, rivals and
    /// traffic - wears ONE rear plate where that car's plate goes, in the style of a 1999 North Carolina plate (our own
    /// artwork: reflective white, dark blue embossed characters, red NORTH CAROLINA along the bottom, a faint early
    /// biplane and dune grass, a month and a year sticker, two bolts, a thin rim; no slogan, no seal), lit at night by
    /// two small bulbs over its top edge.
    ///
    /// The LAMP (PLATES-1220): the plate's own material lights its face - texel x lamp colour x the bulbs' share, which
    /// rides in the plate mesh's TEXCOORD2.x (strong along the top, dimmer down the plate; PSX/Lit's lit-sign path) - so the
    /// dark characters stay dark on the lit white and read. PC133's additive wash over the face (round 2) brightened ink
    /// and field alike: at night the plate was a blank tan card (slide 3). The wash now only spills onto the panel
    /// under and round the plate, never over it.
    ///
    /// Where: <see cref="Table"/> (PlateLamps.Table.cs), measured on every shell by PlateLampProbe.Measure.
    /// LAB row "platelamps" (default ON since PLATES-1220); PSX_PLATELAMPS=0 = none.
    /// </summary>
    public static partial class PlateLamps
    {
        public static bool On = System.Environment.GetEnvironmentVariable("PSX_PLATELAMPS") != "0";   // PLATES-1220: ON - all 58 shells checked by day and night (PSX_PLATELAMPS=0 = none)

        /// <summary>A US plate is 12 x 6 in; the lit patch is the plate and a finger of panel round it.</summary>
        public static readonly Vector2 Size = new Vector2(0.34f, 0.17f);
        /// <summary>Incandescent, a touch warmer than the headlamp's halogen.</summary>
        public static readonly Color Warm = new Color(1.00f, 0.82f, 0.58f);
        /// <summary>PSX/Glow strength of the spill on the panel round the plate (not on the plate).</summary>
        public const float Strength = 0.22f;
        /// <summary>The bulbs' share of light at the plate's top edge and at its bottom (UV2.x; PSX/Lit gains it by
        /// GUIDE_LIT_GAIN 1.6): about 0.9 of white at the top, a third of that at the bottom - lit, under the tail lamps.</summary>
        public const float LampTop = 0.62f, LampBottom = 0.20f;

        /// <summary>TOOLS: a fresh measurement (PlateLampProbe.Measure) read before the compiled table, so one editor
        /// job can measure and shoot. B: x, width, height. H: the holder's width, height (0 = none).</summary>
        public static Dictionary<string, Vector4> Measured, MeasuredB, MeasuredH;

        /// <summary>The plate's centre, outward normal and size in the car's frame; false if not measured.</summary>
        public static bool For(string key, out Vector3 pos, out Vector3 normal, out Vector2 size)
            => For(key, out pos, out normal, out size, out _);

        /// <summary>... and the plate holder behind it (black plastic, the size of the shell's own plate art where that
        /// art is bigger than a US plate; zero = none).</summary>
        public static bool For(string key, out Vector3 pos, out Vector3 normal, out Vector2 size, out Vector2 holder)
        {
            Vector4 v = default, w = default, h = default;
            holder = Vector2.zero;
            bool got = !string.IsNullOrEmpty(key) && ((Measured != null && Measured.TryGetValue(key, out v)) || Table.TryGetValue(key, out v));
            if (got)
            {
                bool gotB = (MeasuredB != null && MeasuredB.TryGetValue(key, out w)) || Table.TryGetValue(key + "#b", out w);
                bool gotH = (MeasuredH != null && MeasuredH.TryGetValue(key, out h)) || Table.TryGetValue(key + "#h", out h);
                pos = new Vector3(gotB ? w.x : 0f, v.x, v.y);
                normal = new Vector3(0f, v.z, v.w).normalized;
                size = gotB && w.y > 0.05f ? new Vector2(w.y, w.z) : PlateSize;
                if (gotH && h.x > 0.05f) holder = new Vector2(h.x, h.y);
                return true;
            }
            pos = Vector3.zero; normal = Vector3.back; size = PlateSize;
            return false;
        }

        public static int Count => Table.Count;

        /// <summary>A 1999 US plate, 12 x 6 in.</summary>
        public static readonly Vector2 PlateSize = new Vector2(0.305f, 0.152f);
        /// <summary>The spill's quad: the plate and a hand of panel under it.</summary>
        public static readonly Vector2 WashSize = new Vector2(0.36f, 0.24f);
        /// <summary>The wash's centre sits this far under the plate's: the bulbs are at the plate's top edge and
        /// their light spills down onto the bumper.</summary>
        public const float WashDrop = 0.035f;

        // ---------------------------------------------------------------- the text ----------------------------------
        /// <summary>What a plate may carry (the player's CHANGE PLATE keys): A-Z, 0-9, space and dash.</summary>
        public const string Allowed = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789 -";
        public const int MaxChars = 8;
        // the issued series skip I, O, Q (read as 1 / 0)
        const string IssueLetters = "ABCDEFGHJKLMNPRSTUVWXYZ";

        /// <summary>Upper case, only <see cref="Allowed"/>, at most <see cref="MaxChars"/>; null/empty stays empty.</summary>
        public static string Clean(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new System.Text.StringBuilder(MaxChars);
            foreach (char c0 in s.ToUpperInvariant())
            {
                if (Allowed.IndexOf(c0) < 0) continue;
                if (sb.Length >= MaxChars) break;
                sb.Append(c0);
            }
            return sb.ToString().Trim();
        }

        /// <summary>A stable hash of a string (string.GetHashCode is not promised to be stable between runs).</summary>
        public static int StableHash(string s)
        {
            unchecked
            {
                uint h = 2166136261u;
                if (s != null) foreach (char c in s) { h ^= c; h *= 16777619u; }
                return (int)h;
            }
        }

        /// <summary>An issued number, stable for one seed: ABC-1234.</summary>
        public static string NumberFor(int seed)
        {
            uint h = (uint)seed * 2654435761u ^ 0x9E3779B9u;
            uint Next() { h ^= h << 13; h ^= h >> 17; h ^= h << 5; return h; }
            Next();
            var c = new char[8];
            for (int i = 0; i < 3; i++) c[i] = IssueLetters[(int)(Next() % (uint)IssueLetters.Length)];
            c[3] = '-';
            for (int i = 4; i < 8; i++) c[i] = (char)('0' + (int)(Next() % 10));
            return new string(c);
        }

        // numbers on cars that exist now: a rival or traffic car never shows one another car shows
        static readonly Dictionary<string, int> live = new Dictionary<string, int>();
        /// <summary>A random issued number no live car wears (rivals and traffic), and hold it. Drawn from a pool of
        /// 64 numbers so a traffic spawn reuses a face already drawn (a new face costs a few ms of CPU once).</summary>
        public static string Fresh(int seed)
        {
            const int Pool = 64;
            int s0 = (int)((uint)seed % Pool);
            string n = null;
            for (int k = 0; k < Pool; k++)
            {
                string c = NumberFor((s0 + k) % Pool * 7919 + 1999);
                if (!live.ContainsKey(c)) { n = c; break; }
            }
            if (n == null) n = NumberFor(seed);
            Hold(n);
            return n;
        }
        public static void Hold(string n) { if (string.IsNullOrEmpty(n)) return; live.TryGetValue(n, out int c); live[n] = c + 1; }
        public static void Release(string n)
        {
            if (string.IsNullOrEmpty(n) || !live.TryGetValue(n, out int c)) return;
            if (c <= 1) live.Remove(n); else live[n] = c - 1;
        }

        /// <summary>An owned car's plate: its saved text, or (first asked) an issued number from its id, kept.</summary>
        public static string PlateOf(LifeSim.OwnedCar car)
        {
            if (car == null) return "";
            string t = Clean(car.plate);
            if (t.Length == 0) { t = NumberFor(StableHash(car.id ?? car.displayName)); car.plate = t; }
            return t;
        }

        /// <summary>The plate of the car the player drives now (a tape's, the race's car, else the active one); null with no career.</summary>
        public static string PlayerPlate()
        {
            try
            {
                string told = Clean(RaceHandoff.CarPlate);
                if (told.Length > 0) return told;
                var s = LifeSim.LifeSimManager.Loaded;
                if (s == null) return null;
                var car = (!string.IsNullOrEmpty(RaceHandoff.CarId) ? s.FindCar(RaceHandoff.CarId) : null) ?? s.ActiveCar;
                return car != null ? PlateOf(car) : null;
            }
            catch { return null; }
        }

        // ---------------------------------------------------------------- the artwork -------------------------------
        // Stroke glyphs on a 4 x 8 grid (y down), polylines split by '|': the condensed, square-shouldered letters of
        // a stamped plate. Our own drawing.
        static readonly Dictionary<char, string> glyphSrc = new Dictionary<char, string>
        {
            { 'A', "0,8 0,2 1,0 3,0 4,2 4,8|0,4.6 4,4.6" },
            { 'B', "0,0 3,0 4,1 4,3 3,4 0,4|3,4 4,5 4,7 3,8 0,8 0,0" },
            { 'C', "4,1.2 3,0 1,0 0,1 0,7 1,8 3,8 4,6.8" },
            { 'D', "0,0 2.8,0 4,1.2 4,6.8 2.8,8 0,8 0,0" },
            { 'E', "4,0 0,0 0,8 4,8|0,4 3,4" },
            { 'F', "4,0 0,0 0,8|0,4 3,4" },
            { 'G', "4,1.2 3,0 1,0 0,1 0,7 1,8 3,8 4,7 4,4.4 2.2,4.4" },
            { 'H', "0,0 0,8|4,0 4,8|0,4 4,4" },
            { 'I', "0.8,0 3.2,0|2,0 2,8|0.8,8 3.2,8" },
            { 'J', "4,0 4,7 3,8 1,8 0,7 0,5.8" },
            { 'K', "0,0 0,8|4,0 0,5|1.4,3.6 4,8" },
            { 'L', "0,0 0,8 4,8" },
            { 'M', "0,8 0,0 2,4.2 4,0 4,8" },
            { 'N', "0,8 0,0 4,8 4,0" },
            { 'O', "1,0 3,0 4,1 4,7 3,8 1,8 0,7 0,1 1,0" },
            { 'P', "0,8 0,0 3,0 4,1 4,3.4 3,4.4 0,4.4" },
            { 'Q', "1,0 3,0 4,1 4,7 3,8 1,8 0,7 0,1 1,0|2.4,5.8 4,8" },
            { 'R', "0,8 0,0 3,0 4,1 4,3.4 3,4.4 0,4.4|2,4.4 4,8" },
            { 'S', "4,1 3,0 1,0 0,1 0,3 1,4 3,4 4,5 4,7 3,8 1,8 0,7" },
            { 'T', "0,0 4,0|2,0 2,8" },
            { 'U', "0,0 0,7 1,8 3,8 4,7 4,0" },
            { 'V', "0,0 2,8 4,0" },
            { 'W', "0,0 0.9,8 2,3.2 3.1,8 4,0" },
            { 'X', "0,0 4,8|4,0 0,8" },
            { 'Y', "0,0 2,4 4,0|2,4 2,8" },
            { 'Z', "0,0 4,0 0,8 4,8" },
            { '0', "1,0 3,0 4,1 4,7 3,8 1,8 0,7 0,1 1,0" },
            { '1', "0.8,1.6 2,0 2,8|0.8,8 3.2,8" },
            { '2', "0,1 1,0 3,0 4,1 4,3 0,8 4,8" },
            { '3', "0,1 1,0 3,0 4,1 4,3 3,4 1.6,4|3,4 4,5 4,7 3,8 1,8 0,7" },
            { '4', "3,8 3,0 0,5.6 4,5.6" },
            { '5', "4,0 0,0 0,3.6 3,3.6 4,4.6 4,7 3,8 1,8 0,7" },
            { '6', "4,1 3,0 1,0 0,1 0,7 1,8 3,8 4,7 4,5 3,4 0,4" },
            { '7', "0,0 4,0 1.6,8" },
            { '8', "1,4 0,3 0,1 1,0 3,0 4,1 4,3 3,4 1,4 0,5 0,7 1,8 3,8 4,7 4,5 3,4" },
            { '9', "4,4 1,4 0,3 0,1 1,0 3,0 4,1 4,7 3,8 1,8 0,7" },
            { '-', "0.7,4 3.3,4" },
        };
        static Dictionary<char, List<Vector2[]>> glyphs;
        static List<Vector2[]> GlyphOf(char c)
        {
            if (glyphs == null)
            {
                glyphs = new Dictionary<char, List<Vector2[]>>();
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                foreach (var kv in glyphSrc)
                {
                    var lines = new List<Vector2[]>();
                    foreach (var part in kv.Value.Split('|'))
                    {
                        var pts = part.Split(' ');
                        var arr = new Vector2[pts.Length];
                        for (int i = 0; i < pts.Length; i++)
                        {
                            var xy = pts[i].Split(',');
                            arr[i] = new Vector2(float.Parse(xy[0], inv), float.Parse(xy[1], inv));
                        }
                        lines.Add(arr);
                    }
                    glyphs[kv.Key] = lines;
                }
            }
            return glyphs.TryGetValue(c, out var g) ? g : null;
        }

        static float SegDist(float px, float py, Vector2 a, Vector2 b)
        {
            float vx = b.x - a.x, vy = b.y - a.y, wx = px - a.x, wy = py - a.y;
            float t = Mathf.Clamp01((wx * vx + wy * vy) / Mathf.Max(vx * vx + vy * vy, 1e-6f));
            float dx = wx - vx * t, dy = wy - vy * t;
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>Lay polylines (pixel coords, y down) into a coverage layer, anti-aliased, round ends.</summary>
        static void StrokeLines(float[] cov, int W, int H, List<Vector2[]> lines, float r)
        {
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            foreach (var l in lines) foreach (var p in l) { x0 = Mathf.Min(x0, p.x); y0 = Mathf.Min(y0, p.y); x1 = Mathf.Max(x1, p.x); y1 = Mathf.Max(y1, p.y); }
            int ix0 = Mathf.Max(0, Mathf.FloorToInt(x0 - r - 2)), ix1 = Mathf.Min(W - 1, Mathf.CeilToInt(x1 + r + 2));
            int iy0 = Mathf.Max(0, Mathf.FloorToInt(y0 - r - 2)), iy1 = Mathf.Min(H - 1, Mathf.CeilToInt(y1 + r + 2));
            for (int y = iy0; y <= iy1; y++)
                for (int x = ix0; x <= ix1; x++)
                {
                    float px = x + 0.5f, py = y + 0.5f, d = float.MaxValue;
                    foreach (var l in lines)
                        for (int i = 0; i + 1 < l.Length; i++) d = Mathf.Min(d, SegDist(px, py, l[i], l[i + 1]));
                    float c = Mathf.Clamp01(r + 0.5f - d);
                    if (c > cov[y * W + x]) cov[y * W + x] = c;
                }
        }

        // (PLATES-1220) each character is drawn once per size into a stamp and then stamped: a new face costs a few
        // copies, not a distance field per pixel (26 ms a face in the editor before)
        static readonly Dictionary<string, (int w, int h, float[] a)> stamps = new Dictionary<string, (int, int, float[])>();
        static (int w, int h, float[] a) Stamp(char ch, float ux, float uy, float r)
        {
            string key = ch + "|" + ux.ToString("0.###") + "|" + uy.ToString("0.###") + "|" + r.ToString("0.###");
            if (stamps.TryGetValue(key, out var st)) return st;
            var g = GlyphOf(ch);
            float k = ch == '-' ? 0.8f : 1f;
            int w = Mathf.CeilToInt(k * 4f * ux + 2f * r) + 3, h = Mathf.CeilToInt(8f * uy + 2f * r) + 3;
            var a = new float[w * h];
            if (g != null)
            {
                var lines = new List<Vector2[]>();
                foreach (var l in g)
                {
                    var p = new Vector2[l.Length];
                    for (int i = 0; i < l.Length; i++) p[i] = new Vector2(1f + r + (l[i].x - (ch == '-' ? 0.4f : 0f)) * ux * k, 1f + r + l[i].y * uy);
                    lines.Add(p);
                }
                StrokeLines(a, w, h, lines, r);
            }
            st = (w, h, a);
            if (stamps.Count > 400) stamps.Clear();
            stamps[key] = st;
            return st;
        }

        /// <summary>One line of text in the stroke font; returns its width. ux / uy: px per grid unit, r: half stroke.</summary>
        static float Text(float[] cov, int W, int H, string s, float x, float y, float ux, float uy, float r, float gap, bool draw = true)
        {
            float cx = x;
            foreach (char ch in s)
            {
                if (ch == ' ') { cx += (4f * ux + 2f * r) * 0.6f + gap; continue; }
                float cw = (ch == '-' ? 0.8f : 1f) * (4f * ux) + 2f * r;
                if (draw && GlyphOf(ch) != null)
                {
                    var st = Stamp(ch, ux, uy, r);
                    int ox = Mathf.RoundToInt(cx) - 1, oy = Mathf.RoundToInt(y) - 1;
                    for (int j = 0; j < st.h; j++)
                    {
                        int yy = oy + j;
                        if (yy < 0 || yy >= H) continue;
                        for (int i = 0; i < st.w; i++)
                        {
                            int xx = ox + i;
                            if (xx < 0 || xx >= W) continue;
                            float c = st.a[j * st.w + i];
                            if (c > cov[yy * W + xx]) cov[yy * W + xx] = c;
                        }
                    }
                }
                cx += cw + gap;
            }
            return cx - x - gap;
        }

        static readonly string[] Months = { "JAN", "FEB", "MAR", "APR", "MAY", "JUN", "JUL", "AUG", "SEP", "OCT", "NOV", "DEC" };
        /// <summary>The face's pixels: 384 x 192 (32 px to the inch).</summary>
        public const int FaceW = 384, FaceH = 192;
        static readonly Dictionary<string, Texture2D> faces = new Dictionary<string, Texture2D>();
        static Color32[] baseArt;

        /// <summary>The shared artwork every plate starts from (no characters, no stickers).</summary>
        static Color32[] BaseArt()
        {
            if (baseArt != null) return baseArt;
            const int W = FaceW, H = FaceH;
            var px = new Color32[W * H];
            var plane = new float[W * H]; var dune = new float[W * H]; var grass = new float[W * H]; var red = new float[W * H];
            // an early biplane, side on, flying left: two long wings with struts, the elevator ahead on booms, the rudder behind
            var pl = new List<Vector2[]>
            {
                new[] { new Vector2(118, 44), new Vector2(266, 38) },
                new[] { new Vector2(122, 61), new Vector2(270, 55) },
                new[] { new Vector2(140, 43.5f), new Vector2(141, 60.5f) }, new[] { new Vector2(176, 42), new Vector2(177, 59) },
                new[] { new Vector2(212, 40.5f), new Vector2(213, 57.5f) }, new[] { new Vector2(248, 39), new Vector2(249, 56) },
                new[] { new Vector2(78, 52), new Vector2(104, 50) }, new[] { new Vector2(80, 57), new Vector2(104, 55.5f) },
                new[] { new Vector2(104, 51), new Vector2(122, 47) }, new[] { new Vector2(104, 55.5f), new Vector2(124, 58) },
                new[] { new Vector2(266, 41), new Vector2(294, 46) }, new[] { new Vector2(270, 55), new Vector2(294, 52) },
                new[] { new Vector2(294, 41), new Vector2(295, 57) },
            };
            // climbing away to the left (its nose, the elevator, is on the left): reads as flight, not as a flat frame
            {
                float ang = 9f * Mathf.Deg2Rad, ca = Mathf.Cos(ang), sa = Mathf.Sin(ang);
                for (int li = 0; li < pl.Count; li++)
                    for (int pi = 0; pi < pl[li].Length; pi++)
                    {
                        var q = pl[li][pi] - new Vector2(186f, 50f);
                        pl[li][pi] = new Vector2(186f + q.x * ca - q.y * sa, 46f + q.x * sa + q.y * ca);
                    }
                pl.Add(new[] { new Vector2(184f, 50f), new Vector2(188f, 49.5f) });   // the man on the wing
            }
            StrokeLines(plane, W, H, pl, 1.6f);
            // dune grass along the bottom: low dunes, tufts of blades
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float top = 150f + 9f * Mathf.Sin(x * 0.021f + 0.6f) + 4f * Mathf.Sin(x * 0.057f + 2f);
                    dune[y * W + x] = Mathf.Clamp01((y - top) / 3f);
                }
            var rnd = new System.Random(1999);
            foreach (float bx in new[] { 26f, 52f, 78f, 300f, 326f, 352f })
                for (int k = 0; k < 7; k++)
                {
                    float x0 = bx + (float)rnd.NextDouble() * 14f - 7f, y0 = 154f + 9f * Mathf.Sin(x0 * 0.021f + 0.6f);
                    float lean = ((float)rnd.NextDouble() - 0.5f) * 22f, tall = 18f + (float)rnd.NextDouble() * 20f;
                    StrokeLines(grass, W, H, new List<Vector2[]> { new[] { new Vector2(x0, y0), new Vector2(x0 + lean * 0.4f, y0 - tall * 0.6f), new Vector2(x0 + lean, y0 - tall) } }, 0.7f);
                }
            // NORTH CAROLINA, red, along the bottom
            float tw = Text(red, W, H, "NORTH CAROLINA", 0, 0, 1.75f, 1.6f, 1.25f, 3f, false);
            Text(red, W, H, "NORTH CAROLINA", (W - tw) * 0.5f, 165f, 1.75f, 1.6f, 1.25f, 3f);
            var hash = new System.Random(77);
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x;
                    // reflective sheeting: white, a breath of grain, a little brighter toward the top
                    float g = 0.925f + 0.025f * (1f - y / (float)H) + ((float)hash.NextDouble() - 0.5f) * 0.012f;
                    Color c = new Color(g, g, g * 0.985f);
                    c = Color.Lerp(c, new Color(0.85f, 0.84f, 0.76f), dune[i] * 0.55f);
                    c = Color.Lerp(c, new Color(0.70f, 0.76f, 0.62f), grass[i] * 0.45f);
                    c = Color.Lerp(c, new Color(0.80f, 0.82f, 0.86f), plane[i] * 0.55f);
                    c = Color.Lerp(c, new Color(0.70f, 0.11f, 0.15f), red[i]);
                    // the stamped rim: a raised bead 5 px in, the edge itself darker metal
                    int e = Mathf.Min(Mathf.Min(x, W - 1 - x), Mathf.Min(y, H - 1 - y));
                    if (e <= 1) c = new Color(0.56f, 0.57f, 0.58f);
                    else if (e == 4) c *= (x < W / 2 && y < H / 2) || (x < y) ? 1.06f : 0.80f;
                    else if (e == 5) c *= 0.90f;
                    px[(H - 1 - y) * W + x] = c;
                }
            // the lower two holes (no bolts)
            foreach (int hx in new[] { 80, 304 }) Disc(px, W, H, hx, 176, 3.2f, new Color(0.10f, 0.10f, 0.11f), 1f);
            baseArt = px;
            return px;
        }

        static void Disc(Color32[] px, int W, int H, float cx, float cy, float r, Color c, float a)
        {
            for (int y = Mathf.FloorToInt(cy - r - 1); y <= Mathf.CeilToInt(cy + r + 1); y++)
                for (int x = Mathf.FloorToInt(cx - r - 1); x <= Mathf.CeilToInt(cx + r + 1); x++)
                {
                    if (x < 0 || y < 0 || x >= W || y >= H) continue;
                    float d = Mathf.Sqrt((x + 0.5f - cx) * (x + 0.5f - cx) + (y + 0.5f - cy) * (y + 0.5f - cy));
                    float k = Mathf.Clamp01(r + 0.5f - d) * a;
                    if (k <= 0f) continue;
                    int i = (H - 1 - y) * W + x;
                    px[i] = Color.Lerp(px[i], c, k);
                }
        }

        /// <summary>The plate's face for one text (cached): the shared artwork, the stickers (month and year from the
        /// text, so a car keeps its own), two bolts, and the characters embossed in dark blue. Mipmapped so it reads at
        /// a distance without shimmer.</summary>
        public static Texture2D FaceTex(string number)
        {
            number = number ?? "";
            if (faces.TryGetValue(number, out var t) && t != null) return t;
            const int W = FaceW, H = FaceH;
            var px = (Color32[])BaseArt().Clone();
            int hsh = StableHash(number);
            // stickers: the month top left, the year top right ("9X": 98 or 99)
            int month = (int)((uint)hsh % 12u);
            string year = ((uint)hsh / 12u) % 3u == 0 ? "98" : "99";
            var stk = new float[W * H];
            Rect(px, W, H, 14, 9, 50, 26, new Color(0.13f, 0.27f, 0.62f));
            Rect(px, W, H, 320, 9, 50, 26, year == "99" ? new Color(0.93f, 0.55f, 0.12f) : new Color(0.25f, 0.58f, 0.30f));
            float mw = Text(stk, W, H, Months[month], 0, 0, 2.0f, 2.1f, 1.3f, 2.5f, false);
            Text(stk, W, H, Months[month], 14 + (50 - mw) * 0.5f, 12f, 2.0f, 2.1f, 1.3f, 2.5f);
            for (int i = 0; i < stk.Length; i++) if (stk[i] > 0f) { int y = i / W, x = i % W; int j = (H - 1 - y) * W + x; px[j] = Color.Lerp(px[j], Color.white, stk[i]); }
            System.Array.Clear(stk, 0, stk.Length);
            float yw = Text(stk, W, H, year, 0, 0, 2.6f, 2.1f, 1.4f, 3f, false);
            Text(stk, W, H, year, 320 + (50 - yw) * 0.5f, 12f, 2.6f, 2.1f, 1.4f, 3f);
            for (int i = 0; i < stk.Length; i++) if (stk[i] > 0f) { int y = i / W, x = i % W; int j = (H - 1 - y) * W + x; px[j] = Color.Lerp(px[j], new Color(0.06f, 0.06f, 0.07f), stk[i]); }
            // the characters: condensed, 2.6 in tall, stamped up from the face
            var ink = new float[W * H];
            const float ux = 6.6f, uy = 9.4f, r = 4.4f, gap = 7f;
            string s = number.Length > 0 ? number : " ";
            float cwid = Text(ink, W, H, s, 0, 0, ux, uy, r, gap, false);
            float k = cwid > W - 40 ? (W - 40) / cwid : 1f;
            Text(ink, W, H, s, (W - cwid * k) * 0.5f, 62f, ux * k, uy, r * Mathf.Lerp(1f, k, 0.5f), gap * k);
            var inkC = new Color(0.08f, 0.14f, 0.40f);
            var inkHi = new Color(0.36f, 0.44f, 0.70f);
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float c = ink[y * W + x];
                    float ul = x >= 2 && y >= 2 ? ink[(y - 2) * W + x - 2] : 0f;       // up-left (the light comes from there)
                    int j = (H - 1 - y) * W + x;
                    Color p = px[j];
                    if (c < 1f && ul > 0f) p = Color.Lerp(p, p * 0.70f, ul * (1f - c));   // the stamp's shadow on the face, down-right
                    if (c > 0f)
                    {
                        float edge = Mathf.Clamp01(c - ul);                              // the top-left shoulder catches the light
                        p = Color.Lerp(p, Color.Lerp(inkC, inkHi, edge), c);
                    }
                    px[j] = p;
                }
            // two bolts in the top holes: dull zinc heads, a slot
            foreach (int hx in new[] { 80, 304 })
            {
                Disc(px, W, H, hx + 1, 19, 7.5f, new Color(0.25f, 0.25f, 0.26f), 0.8f);
                Disc(px, W, H, hx, 18, 7f, new Color(0.62f, 0.63f, 0.64f), 1f);
                Disc(px, W, H, hx - 2, 16, 3.5f, new Color(0.82f, 0.83f, 0.84f), 0.6f);
                for (int x = hx - 5; x <= hx + 5; x++) { int j = (H - 1 - 18) * W + x; px[j] = new Color32(70, 70, 74, 255); }
            }
            t = new Texture2D(W, H, TextureFormat.RGBA32, true)
            { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4, name = "Plate " + number };
            t.SetPixels32(px);
            t.Apply(true, false);
            if (faces.Count > 96)
            {
                // faces no live car wears go (a car holds its number while it lives: Hold / Release)
                var gone = new List<string>();
                foreach (var kv in faces) if (!live.ContainsKey(kv.Key)) gone.Add(kv.Key);
                foreach (var key in gone)
                {
                    var f = faces[key]; faces.Remove(key);
                    if (f != null) { if (Application.isPlaying) Object.Destroy(f); else Object.DestroyImmediate(f); }
                }
            }
            faces[number] = t;
            return t;
        }

        static void Rect(Color32[] px, int W, int H, int x0, int y0, int w, int h, Color c)
        {
            for (int y = y0; y < y0 + h; y++)
                for (int x = x0; x < x0 + w; x++)
                {
                    if (x < 0 || y < 0 || x >= W || y >= H) continue;
                    bool rim = x == x0 || y == y0 || x == x0 + w - 1 || y == y0 + h - 1;
                    px[(H - 1 - y) * W + x] = rim ? c * 0.8f : c;
                }
        }

        /// <summary>12-26: patches of a shell's own blank plate came through ours in pictures 23 km from the map's middle. Off until a
        /// picture there shows which of the two holds. PSX_PLATE_PULL=1: plate, holder and wash stand 8 mm further off the panel, as
        /// on a real bracket; 2: the plate's depth is drawn nearer, about 1.2 mm for every meter to the eye (less than SpeedBlur's
        /// own pull, or the plate would be blurred as road); 3: both.</summary>
        public static int Pull { get; private set; } = int.TryParse(System.Environment.GetEnvironmentVariable("PSX_PLATE_PULL"), out int pull) ? pull & 3 : 0;
        /// <summary>How far off the panel they stand, metres.</summary>
        public static float FaceOff => 0.006f + Further;
        public static float HolderOff => 0.003f + Further;
        public static float WashOff => 0.009f + Further;
        static float Further => (Pull & 1) != 0 ? 0.008f : 0f;
        const float FaceUnits = -14000f, HolderUnits = -7000f;
        static void PullNear(Material m, float units) { if (m != null && m.HasProperty("_ZOffU")) m.SetFloat("_ZOffU", (Pull & 2) != 0 ? units : 0f); }
        /// <summary>Another value while the game runs (a test that takes all four pictures from one place): the plates that are up move at once.</summary>
        public static void SetPull(int v)
        {
            float was = FaceOff; Pull = v & 3;
            PullNear(faceMat, FaceUnits); PullNear(holderMat, HolderUnits);
            foreach (var l in Object.FindObjectsByType<CarLights>(FindObjectsInactive.Include, FindObjectsSortMode.None)) l.ShiftPlate(FaceOff - was);
        }

        static Material faceMat, holderMat;
        /// <summary>ONE plate material for every car (PSX/Lit: the scene's sun, lamps and fog; its lit-sign path is
        /// the plate lamp). Each car's face texture and its lamp on/off ride in a property block (<see cref="Apply"/>).</summary>
        public static Material FaceMat
        {
            get
            {
                if (faceMat != null) return faceMat;
                var sh = Shader.Find("PSX/Lit");
                if (sh == null) return null;
                faceMat = new Material(sh) { name = "Plate", renderQueue = CarDots.PlateQueue };
                if (faceMat.HasProperty("_Color")) faceMat.SetColor("_Color", Color.white);
                faceMat.SetFloat("_NightVtx", 1f);
                faceMat.SetColor("_NightTint", Warm);
                if (Pull != 0) PullNear(faceMat, FaceUnits);
                return faceMat;
            }
        }
        /// <summary>The black plastic holder behind a plate on a shell whose own plate art is bigger than a US plate.</summary>
        public static Material HolderMat
        {
            get
            {
                if (holderMat != null) return holderMat;
                var sh = Shader.Find("PSX/Lit");
                if (sh == null) return null;
                holderMat = new Material(sh) { name = "PlateHolder", renderQueue = CarDots.PlateQueue };
                if (holderMat.HasProperty("_Color")) holderMat.SetColor("_Color", new Color(0.055f, 0.055f, 0.06f));
                if (Pull != 0) PullNear(holderMat, HolderUnits);
                return holderMat;
            }
        }

        /// <summary>Both plate materials at the queue the row asks for (CarDots.PlateQueue; LAB "platedots").</summary>
        public static void Requeue()
        {
            if (faceMat != null) faceMat.renderQueue = CarDots.PlateQueue;
            if (holderMat != null) holderMat.renderQueue = CarDots.PlateQueue;
        }

        static MaterialPropertyBlock mpb;
        /// <summary>Put one car's face on its plate renderer, the lamp on or off.</summary>
        public static void Apply(Renderer r, string number, bool lamp)
        {
            if (r == null) return;
            if (mpb == null) mpb = new MaterialPropertyBlock();
            r.GetPropertyBlock(mpb);
            mpb.SetTexture("_MainTex", FaceTex(number));
            mpb.SetFloat("_NightVtx", lamp ? 1f : 0f);
            r.SetPropertyBlock(mpb);
        }

        static Mesh plateMesh;
        /// <summary>The plate: a unit quad (x, y -0.5..0.5) on a 5 x 5 grid whose TEXCOORD2.x (mesh uv3) carries the two bulbs' light:
        /// strongest along the top edge under the bulbs (a third and two thirds across), falling off down the face.</summary>
        public static Mesh PlateMesh
        {
            get
            {
                if (plateMesh != null) return plateMesh;
                const int N = 5;
                var v = new Vector3[N * N]; var uv = new Vector2[N * N]; var uv2 = new Vector2[N * N];
                for (int j = 0; j < N; j++)
                    for (int i = 0; i < N; i++)
                    {
                        float u = i / (N - 1f), w = j / (N - 1f);
                        v[j * N + i] = new Vector3(u - 0.5f, w - 0.5f, 0f);
                        uv[j * N + i] = new Vector2(u, w);
                        float bulb = Mathf.Max(Mathf.Exp(-Mathf.Pow((u - 0.3f) / 0.32f, 2f)), Mathf.Exp(-Mathf.Pow((u - 0.7f) / 0.32f, 2f)));
                        float share = Mathf.Lerp(LampBottom, LampTop, Mathf.Pow(w, 1.4f)) * Mathf.Lerp(0.82f, 1f, bulb);
                        uv2[j * N + i] = new Vector2(share, 0f);
                    }
                var tri = new List<int>();
                for (int j = 0; j < N - 1; j++)
                    for (int i = 0; i < N - 1; i++)
                    {
                        int a = j * N + i, b = a + 1, c = a + N, d = c + 1;
                        tri.AddRange(new[] { a, c, d, a, d, b });
                    }
                plateMesh = new Mesh { name = "Plate", vertices = v, uv = uv, uv3 = uv2, triangles = tri.ToArray() };   // PSX/Lit reads the lamp from TEXCOORD2 (as CitySigns.Guide)
                plateMesh.RecalculateNormals();
                plateMesh.RecalculateBounds();
                return plateMesh;
            }
        }

        static Texture2D washTex;
        /// <summary>The lamp's spill round the plate (PSX/Glow, additive): nothing over the plate itself (its own material
        /// is lit), a soft fall of light on the panel under it, a finger at its sides, nothing above the bulbs. The quad
        /// is <see cref="WashSize"/>, the plate's top edge at 0.80 of its height.</summary>
        public static Texture2D WashTex
        {
            get
            {
                if (washTex != null) return washTex;
                const int w = 72, h = 48;
                washTex = new Texture2D(w, h, TextureFormat.RGBA32, false)
                { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "PlateWash" };
                var px = new Color32[w * h];
                float topY = WashSize.y * 0.80f, botY = topY - PlateSize.y, halfX = PlateSize.x * 0.5f;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        float u = (x + 0.5f) / w * WashSize.x, v = (y + 0.5f) / h * WashSize.y;   // metres, v up
                        float a = 0f;
                        foreach (float bx in new[] { WashSize.x * 0.35f, WashSize.x * 0.65f })
                        {
                            float dx = u - bx, dy = topY + 0.01f - v;
                            if (dy < 0f) continue;                          // above the bulbs: dark
                            float d2 = dx * dx * 1.6f + dy * dy;
                            a += 0.0045f / (0.0045f + d2 * 1.0f);
                        }
                        a = Mathf.Clamp01(a * 0.5f);
                        // the plate itself: none (2 mm soft edge); the sides: a finger only
                        float ox = Mathf.Abs(u - WashSize.x * 0.5f) - halfX, oy = Mathf.Max(botY - v, v - topY);
                        float outside = Mathf.Max(ox, oy);
                        a *= Mathf.Clamp01(outside / 0.004f);
                        if (v > botY) a *= Mathf.Clamp01(1f - ox / 0.03f);   // beside the plate: fades in 3 cm
                        float edgeX = Mathf.Clamp01(Mathf.Min(u, WashSize.x - u) / 0.03f);
                        float edgeY = Mathf.Clamp01(v / 0.05f);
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
