using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// (water4-1223) What a picture of the beach shows, measured on the picture itself. The first shoreline check read "ok"
    /// from the strip's own numbers while the picture had white squares on the dry sand and a line in 12 m straight pieces.
    ///   * WHITE ABOVE THE WAVE: every 10 cm of sand within 28 m of the lens is looked up in the picture; above the edge of the
    ///     wave that runs up now (once it drains: above its reach) none of it may be white, whether that sand is dry or still
    ///     wet from the wave before. (Until 01:40 it asked only the dry sand above the last TWO waves, and a white spot planted
    ///     between the two went by.) A spot much smaller than 10 cm can fall between the samples.
    ///   * THE LONGEST STRAIGHT PIECE of the white line (the seen one, traced in the picture), and the sharpest corner of the
    ///     waterline in the ground under it.
    /// Used by the tour (WaterDrive.ShoreLook) and, word for word, by the art bench.
    /// </summary>
    public static class ShoreCheck
    {
        public const float NearM = 2f, FarM = 28f, StepM = 0.1f;
        public const float StraightTolM = 0.12f;   // a piece is straight while the line stays this near its chord
        public const float StraightMaxM = 8f;      // the waves' lobes are 4 to 12 m wide: half of one, and some more
        public const float CornerMaxDeg = 20f;     // over 2 m of waterline (the 12 m squares turned by 45)

        public sealed class Seen
        {
            public int sand, whiteDry, linePoints; public float straight, corner; public Vector3 worst, straightAt, cornerAt;
            public bool judged; public bool CanJudge => judged && sand >= 400;
            public bool DryOk => CanJudge && whiteDry == 0;
            public bool LineOk => linePoints >= 40 && straight <= StraightMaxM;
            public bool CornerOk => corner <= CornerMaxDeg;
            static string P(Vector3 p) => p.x.ToString("0.0", CultureInfo.InvariantCulture) + ", " + p.z.ToString("0.0", CultureInfo.InvariantCulture);
            public string Dry() => !CanJudge ? $"white above the wave: CANNOT JUDGE, only {sand} spots of sand above it in the picture" : $"white above the wave: {whiteDry} of {sand} spots" + (whiteDry > 0 ? " (one at " + P(worst) + ")" : "");
            public string Line() => linePoints < 40 ? $"white line: CANNOT JUDGE, only {linePoints} spots of it in the picture" : $"white line: longest straight piece {straight:0.0} m of {linePoints * StepM:0} m seen (at most {StraightMaxM:0}; at {P(straightAt)})";
            public string Corner() => $"waterline in the ground: sharpest corner {corner:0} degrees within 2 m (at most {CornerMaxDeg:0}; at {P(cornerAt)})";
        }

        // PSXSurf.cginc's own numbers: how far up the sand (m) wave n comes at "along"
        static float Wob(float al) => 0.20f * Mathf.Sin(al * 0.0187f + 0.7f) + 0.12f * Mathf.Sin(al * 0.0531f + 2.1f) + 0.035f * Mathf.Sin(al * 0.163f + 4.0f);
        static float Amp(float n, float al) => Mathf.Clamp(0.66f + 0.22f * Mathf.Sin(n * 2.3999f + al * 0.0083f) + 0.20f * Mathf.Sin(n * 1.113f + 1.7f - al * 0.0217f) + 0.06f * Mathf.Sin(n * 4.1f + al * 0.071f), 0.2f, 1f);
        static float Reach(float n, float al) => 10f * (0.45f + 0.85f * Amp(n, al)) * (1f + 0.16f * (0.5f * Mathf.Sin(al * 0.52f + n * 1.7f) + 0.3f * Mathf.Sin(al * 1.31f + n * 2.9f) + 0.2f * Mathf.Sin(al * 0.233f - n)));

        static float Run(float a) => a < 0.36f ? 1f - Mathf.Pow(1f - a / 0.36f, 1.6f) : 1f;   // (it drains, but what it carried up may lie at its reach)

        /// <summary>Metres over the still sea above which nothing may be white now.</summary>
        static float WhiteEnds(bool newShore, float al, float t)
        {
            if (!newShore) return 0.40f + 0.50f + 0.08f + 0.03f;   // PSXLit's SWASH_BASE + RUN + LOBE (the old shore: its highest reach)
            float q = t / 8.5f + Wob(al), n = Mathf.Floor(q);
            return (Reach(n, al) * Run(q - n) + 0.3f) * 0.048f;
        }

        /// <param name="px">the picture, bottom row first</param>
        /// <param name="ground">the sand's height at world x, z (NaN: none)</param>
        /// <param name="hidden">true where something stands in front of that pixel (x, y of the picture, 0..1)</param>
        public static Seen Look(Color32[] px, int w, int h, Matrix4x4 worldToClip, Vector3 eye, float seaY, bool newShore, float t, Func<float, float, float> ground, Func<Vector2, bool> hidden = null)
        {
            var s = new Seen();
            int n = Mathf.CeilToInt(FarM / StepM);
            var spots = new List<(int col, int row, float x, float z, float h, Color32 c)>(60000);
            int side = 2 * n + 1; var bright = new short[side * side]; for (int k = 0; k < bright.Length; k++) bright[k] = -1;
            var blue = new List<int>(20000); var low = new List<int>(20000);
            for (int i = -n; i <= n; i++)
            {
                float x = eye.x + i * StepM;
                for (int j = -n; j <= n; j++)
                {
                    float z = eye.z + j * StepM, d2 = (x - eye.x) * (x - eye.x) + (z - eye.z) * (z - eye.z);
                    if (d2 < NearM * NearM || d2 > FarM * FarM) continue;
                    // (in the picture? asked first with the sea's height: the ground costs a ray)
                    if (!At(worldToClip, new Vector3(x, seaY + 0.5f, z), out var rough) || rough.x < -0.1f || rough.x > 1.1f || rough.y < -0.1f || rough.y > 1.1f) continue;
                    float y = ground(x, z);
                    if (float.IsNaN(y) || y < seaY + 0.02f || y > seaY + 2.2f) continue;
                    if (!At(worldToClip, new Vector3(x, y, z), out var v) || v.x < 0f || v.x >= 1f || v.y < 0f || v.y >= 1f || hidden != null && hidden(v)) continue;
                    var c = px[Mathf.Min(h - 1, (int)(v.y * h)) * w + Mathf.Min(w - 1, (int)(v.x * w))];
                    float over = y - seaY - WhiteEnds(newShore, x, t);
                    spots.Add((i + n, j + n, x, z, over, c)); bright[(j + n) * side + i + n] = c.b;
                    if (over > 0.10f) blue.Add(c.b); else if (over > 0f) low.Add(c.b);
                }
            }
            s.sand = 0; foreach (var p in spots) if (p.h > 0f) s.sand++;
            // (the sand's own colour: from well above the wave, or, when the picture has little of that, from just above it)
            if (blue.Count < 200) blue.AddRange(low);
            s.judged = blue.Count >= 200;
            if (s.judged)
            {
                blue.Sort(); float mid = blue[blue.Count / 2];
                bool White(Color32 c) { int hi = Mathf.Max(c.r, Mathf.Max(c.g, c.b)), lo = Mathf.Min(c.r, Mathf.Min(c.g, c.b)); return c.b > mid * 1.4f + 6f && hi - lo < 0.22f * hi; }
                // (a spot behind a rise in the sand: the picture shows something else there. Asked only of the white ones)
                bool Behind(float x, float z)
                {
                    float y = ground(x, z);
                    for (int k = 1; k < 24; k++) { float f = k / 24f, g = ground(Mathf.Lerp(eye.x, x, f), Mathf.Lerp(eye.z, z, f)); if (!float.IsNaN(g) && g > Mathf.Lerp(eye.y, y, f) + 0.02f) return true; }
                    return false;
                }
                // (wet sand mirrors a pale sky: what is white there is also far brighter than the sand 0.6 m around it)
                var ring = new List<int>(16);
                bool Stands(int col, int row, int own)
                {
                    ring.Clear();
                    for (int k = 0; k < 16; k++) { int x = col + Mathf.RoundToInt(6f * Mathf.Cos(k * 0.3927f)), y = row + Mathf.RoundToInt(6f * Mathf.Sin(k * 0.3927f)); if (x >= 0 && y >= 0 && x < side && y < side && bright[y * side + x] >= 0) ring.Add(bright[y * side + x]); }
                    if (ring.Count < 5) return true;
                    ring.Sort(); return own > ring[ring.Count / 4] * 1.25f + 6f;
                }
                var line = new Dictionary<int, Vector2>();
                foreach (var p in spots)
                {
                    if (!White(p.c) || Behind(p.x, p.z)) continue;
                    if (p.h > 0f) { if (!Stands(p.col, p.row, p.c.b)) continue; s.whiteDry++; s.worst = new Vector3(p.x, 0f, p.z); }
                    else if (!line.TryGetValue(p.col, out var was) || p.z > was.y) line[p.col] = new Vector2(p.x, p.z);   // (the beach faces south: the most inland one)
                }
                s.linePoints = line.Count;
                var cols = new List<int>(line.Keys); cols.Sort();
                for (int a = 0; a < cols.Count; a++)
                {
                    Vector2 A = line[cols[a]];
                    for (int b = a + 1; b < cols.Count && cols[b] - cols[b - 1] <= 15; b++)   // (the thread may be missing for 1.5 m)
                    {
                        Vector2 B = line[cols[b]], D = B - A; float len = D.magnitude; if (len <= s.straight) continue;
                        bool ok = true; for (int k = a + 1; k < b && ok; k++) { Vector2 q = line[cols[k]] - A; ok = Mathf.Abs(q.x * D.y - q.y * D.x) <= StraightTolM * len; }
                        if (ok) { s.straight = len; s.straightAt = new Vector3(A.x, 0f, A.y); }
                    }
                }
            }
            // the waterline in the ground itself, 60 m of it
            var w2 = new List<Vector2>();
            for (float x = eye.x - 30f; x <= eye.x + 30f; x += 1f)
            {
                float last = float.NaN;
                for (float z = eye.z + 40f; z > eye.z - 80f; z -= 0.25f)
                {
                    float y = ground(x, z) - seaY; if (float.IsNaN(y)) { last = y; continue; }
                    if (y <= 0f && last > 0f) { w2.Add(new Vector2(x, z + 0.25f * (0f - y) / Mathf.Max(last - y, 1e-4f))); break; }
                    last = y;
                }
            }
            for (int k = 2; k + 2 < w2.Count; k++)
            {
                if (w2[k + 2].x - w2[k - 2].x > 4.5f) continue;
                float deg = Vector2.Angle(w2[k] - w2[k - 2], w2[k + 2] - w2[k]);
                if (deg > s.corner) { s.corner = deg; s.cornerAt = new Vector3(w2[k].x, 0f, w2[k].y); }
            }
            return s;
        }

        static bool At(Matrix4x4 m, Vector3 p, out Vector2 v)
        {
            var c = m * new Vector4(p.x, p.y, p.z, 1f); v = default; if (c.w <= 0.05f) return false;
            v = new Vector2(c.x / c.w * 0.5f + 0.5f, c.y / c.w * 0.5f + 0.5f); return true;
        }
    }
}
