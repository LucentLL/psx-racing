using System;
using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>A river as its builder drew it: stations down its middle, metres. A stage's old data file has the first line only.</summary>
    [Serializable]
    public class RiverLine
    {
        public float[] xz, y, w, speed, white, rocks;   // rocks: down the river, across it, half width, top over the water, four to a boulder
        public float[] hl, hr;      // the water's edge left and right of the middle (none: half the width and 1.2 m into the bank)
        public float[] rag;         // a lip's own number where a station belongs to one (0: none): that row runs ragged across
        public float[] lips;        // down the river, metres of fall, metres long, its number: four to a lip
        public byte[] deep;         // the water's depth at every corner, DepthRed (none: a trough)
        public int across;          // cells across (0: six)
    }

    /// <summary>
    /// (water3-1222) THE RIVER'S SHAPE, one place for the stage builder and the game. The owner, 12-22: "the white rapids
    /// didn't make much sense on a flat water surface without rocks". A mountain river does not slide down an even slope: it
    /// stands in pools and drops over lips of rock between them. <see cref="WithSteps"/> gives the line that profile where it
    /// falls more than about 2 in 100 and leaves the rest alone; <see cref="Ribbon"/> is its mesh; <see cref="PaintRock"/> and
    /// <see cref="PaintLip"/> are the only places white water comes from (StageWater's foam map, PSXWaterHD.cginc).
    /// </summary>
    public static class RiverShape
    {
        public const float BankM = 1.2f, FoamTexelM = 0.2f, FoamHalfM = 19.2f;
        public const int FoamW = 2048, FoamH = 192, FoamPad = 4;

        public static float Step(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }
        static float Bell(float x) => Mathf.Exp(-x * x);

        public static float[] Along(RiverLine r)
        {
            var a = new float[r.y.Length];
            for (int i = 1; i < a.Length; i++) a[i] = a[i - 1] + new Vector2(r.xz[2 * i] - r.xz[2 * i - 2], r.xz[2 * i + 1] - r.xz[2 * i - 1]).magnitude;
            return a;
        }

        public static float Lookup(float[] x, float[] y, float a)
        {
            int k = Array.BinarySearch(x, a); if (k >= 0) return y[k];
            k = ~k; if (k <= 0) return y[0]; if (k >= x.Length) return y[x.Length - 1];
            return Mathf.Lerp(y[k - 1], y[k], (a - x[k - 1]) / Mathf.Max(1e-4f, x[k] - x[k - 1]));
        }

        /// <summary>The river's fall there, over 30 m of it.</summary>
        public static float Grade(float[] along, float[] y, float a) => (Lookup(along, y, a - 15f) - Lookup(along, y, a + 15f)) / 30f;
        /// <summary>0 where it lies flat or nearly, 1 where it falls 3.4 in 100 and more: how hard water breaks at a rock.</summary>
        public static float Fall(float grade) => Step(0.014f, 0.034f, grade);

        /// <summary>The place <paramref name="a"/> metres down the river and <paramref name="c"/> to its left.</summary>
        public static Vector3 At(RiverLine r, float[] along, float a, float c, out Vector2 way)
        {
            int k = Array.BinarySearch(along, a); if (k < 0) k = ~k;
            k = Mathf.Clamp(k, 1, along.Length - 1);
            Vector2 p0 = new Vector2(r.xz[2 * k - 2], r.xz[2 * k - 1]), d = new Vector2(r.xz[2 * k], r.xz[2 * k + 1]) - p0;
            way = d.normalized;
            float u = Mathf.Clamp01((a - along[k - 1]) / Mathf.Max(1e-4f, along[k] - along[k - 1]));
            Vector2 q = p0 + d * u + new Vector2(-way.y, way.x) * c;
            return new Vector3(q.x, Mathf.Lerp(r.y[k - 1], r.y[k], u), q.y);
        }

        /// <summary>A lip crosses the river at a slant (up to 1 in 5), not square like a weir.</summary>
        static float LipSlant(float number, float c) => 0.2f * Mathf.Sin(number * 7.3f) * Mathf.Clamp(c, -11f, 11f);
        /// <summary>And it is no ruler's edge: how far down the river it lies, c metres left of the middle.</summary>
        public static float LipRag(float number, float c) => number == 0f ? 0f : LipSlant(number, c) + LipTeeth(number, c);
        static float LipTeeth(float number, float c) => 0.45f * Mathf.Sin(c * 0.83f + number) + 0.25f * Mathf.Sin(c * 1.9f + number * 1.7f) + 0.1f * Mathf.Sin(c * 4.3f + number * 2.3f);

        /// <summary>The line with its falls in lips: pools that run at under 0.8 in 100, and between them drops of 0.2 to 0.9 m
        /// over a metre or two, every 10 to 30 m, closer the steeper it is. Its height never leaves the old one's by more than
        /// half a drop, and where the river falls less than about 2 in 100 nothing changes.</summary>
        public static RiverLine WithSteps(RiverLine r, System.Random rng)
        {
            var along = Along(r); float end = along[along.Length - 1];
            var lipAt = new List<float>();
            for (float a = 12f; a < end - 25f;)
            {
                float e = Fall(Grade(along, r.y, a));
                if (e < 0.35f) { a += 6f; continue; }
                lipAt.Add(a);
                a += Mathf.Lerp(27f, 13f, e) * (0.75f + 0.6f * (float)rng.NextDouble());
            }
            // from the middle of one pool to the middle of the next, each with one lip
            var seg = new List<(float a0, float s0, float s1, float a1, float y0, float drop, float y1, float number)>();
            for (int k = 0; k < lipAt.Count; k++)
            {
                float a = lipAt[k];
                float m0 = k > 0 && a - lipAt[k - 1] < 45f ? 0.5f * (a + lipAt[k - 1]) : a - 9f;
                float m1 = k + 1 < lipAt.Count && lipAt[k + 1] - a < 45f ? 0.5f * (a + lipAt[k + 1]) : a + 9f;
                float y0 = Lookup(along, r.y, m0), y1 = Lookup(along, r.y, m1), all = y0 - y1;
                float drop = all - Mathf.Min(0.3f * all, 0.008f * (m1 - m0));
                float len = 0.7f + 1.5f * drop;
                if (drop < 0.18f) continue;
                seg.Add((m0, a - 0.5f * len, a + 0.5f * len, m1, y0, drop, y1, 1f + 40f * (float)rng.NextDouble()));
            }
            // the stations: the old ones clear of the lips, and each lip's own five
            var st = new List<(float a, float y, float rag, float run)>();
            int s = 0;
            for (int i = 0; i < along.Length; i++)
            {
                float a = along[i];
                while (s < seg.Count && seg[s].a1 < a) s++;
                if (s < seg.Count && a >= seg[s].a0)
                {
                    var g = seg[s];
                    if (a > g.s0 - 4.4f && a < g.s1 + 4.4f) continue;   // (a slanted lip's rows reach 2.2 m up and down the river at its ends)
                    float pool = ((g.y0 - g.y1) - g.drop) / Mathf.Max(0.1f, (g.s0 - g.a0) + (g.a1 - g.s1));
                    st.Add((a, a < g.s0 ? g.y0 - pool * (a - g.a0) : g.y1 + pool * (g.a1 - a), 0f, 0.8f));
                }
                else st.Add((a, r.y[i], 0f, 1f));
            }
            var lips = new List<float>();
            foreach (var g in seg)
            {
                float pool = ((g.y0 - g.y1) - g.drop) / Mathf.Max(0.1f, (g.s0 - g.a0) + (g.a1 - g.s1));
                float top = g.y0 - pool * (g.s0 - g.a0), foot = g.y1 + pool * (g.a1 - g.s1), len = g.s1 - g.s0;
                st.Add((g.s0 - 1.6f, top + pool * 1.6f, -g.number, 1f));      // (minus: half as ragged, so no two rows cross)
                st.Add((g.s0, top, g.number, 1.5f));
                st.Add((g.s0 + 0.4f * len, Mathf.Lerp(top, foot, 0.30f), g.number, 2f));    // (it bends over the edge, then falls)
                st.Add((g.s1, foot, g.number, 1.8f));
                st.Add((g.s1 + 1.6f, foot - pool * 1.6f, -g.number, 1.1f));
                lips.Add(g.s0); lips.Add(g.drop); lips.Add(len); lips.Add(g.number);
            }
            st.Sort((p, q) => p.a.CompareTo(q.a));
            int n = st.Count;
            var o = new RiverLine { xz = new float[2 * n], y = new float[n], w = new float[n], speed = new float[n], white = new float[n], rag = new float[n], lips = lips.ToArray(), across = 12 };
            for (int i = 0; i < n; i++)
            {
                Vector3 p = At(r, along, st[i].a, 0f, out _);
                o.xz[2 * i] = p.x; o.xz[2 * i + 1] = p.z; o.y[i] = st[i].y; o.rag[i] = st[i].rag;
                o.w[i] = Lookup(along, r.w, st[i].a); o.white[i] = Lookup(along, r.white, st[i].a); o.speed[i] = Lookup(along, r.speed, st[i].a) * st[i].run;
            }
            return o;
        }

        /// <summary>The offset down the river of a station's corner (its lip's rag; the rows before and after go half as far).</summary>
        public static float Rag(RiverLine r, int i, float c) => r.rag == null || r.rag.Length == 0 || r.rag[i] == 0f ? 0f : r.rag[i] > 0f ? LipRag(r.rag[i], c) : LipSlant(-r.rag[i], c) + 0.5f * LipTeeth(-r.rag[i], c);

        /// <summary>Which way station i runs, and its two edges (metres left and right of the middle, both positive).</summary>
        public static Vector2 Way(RiverLine r, int i, out float left, out float right)
        {
            int n = r.y.Length, a = Mathf.Max(0, i - 1), b = Mathf.Min(n - 1, i + 1);
            left = r.hl != null && r.hl.Length == n ? r.hl[i] : r.w[i] * 0.5f + BankM;
            right = r.hr != null && r.hr.Length == n ? r.hr[i] : r.w[i] * 0.5f + BankM;
            return new Vector2(r.xz[2 * b] - r.xz[2 * a], r.xz[2 * b + 1] - r.xz[2 * a + 1]).normalized;
        }

        /// <summary>Stations i0 to i0 + m as a ribbon: colour r depth, b how steep the river runs, uv the river's own metres
        /// / 8 (across, down), uv2 its flow, normals true.</summary>
        public static Mesh Ribbon(RiverLine r, float[] along, int i0, int m)
        {
            int across = r.across > 0 ? r.across : 6, row = across + 1;
            var v = new Vector3[(m + 1) * row]; var nrm = new Vector3[v.Length]; var col = new Color32[v.Length];
            var uv = new Vector2[v.Length]; var flow = new Vector2[v.Length]; var t = new int[m * across * 6];
            bool deep = r.deep != null && r.deep.Length == r.y.Length * row;
            for (int k = 0; k <= m; k++)
            {
                int i = i0 + k;
                Vector2 way = Way(r, i, out float left, out float right);
                for (int c = 0; c < row; c++)
                {
                    float u = -1f + 2f * c / across, x = u < 0f ? u * right : u * left, rag = Rag(r, i, x);
                    int q = k * row + c;
                    v[q] = new Vector3(r.xz[2 * i] - way.y * x + way.x * rag, r.y[i], r.xz[2 * i + 1] + way.x * x + way.y * rag);
                    nrm[q] = Vector3.up;
                    float depth = Mathf.Lerp(-0.3f, 1.6f, 1f - u * u) * Mathf.Clamp(r.w[i] / 18f, 0.6f, 1.6f);
                    col[q] = new Color32(deep ? r.deep[i * row + c] : WaterBodies.Depth(depth), 0, (byte)Mathf.RoundToInt(Mathf.Clamp01(r.white[i] * Mathf.Lerp(0.55f, 1f, 1f - Mathf.Abs(u))) * 255f), 255);
                    uv[q] = new Vector2(x / WaterBodies.RapidUvM, (along[i] + rag) / WaterBodies.RapidUvM);
                    flow[q] = way * r.speed[i];
                    if (k == m || c == across) continue;
                    int j = (k * across + c) * 6;
                    t[j] = q; t[j + 1] = q + row + 1; t[j + 2] = q + row; t[j + 3] = q; t[j + 4] = q + 1; t[j + 5] = q + row + 1;
                }
            }
            var mesh = new Mesh { indexFormat = v.Length > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16, vertices = v, normals = nrm, colors32 = col, uv = uv, triangles = t };
            mesh.SetUVs(1, flow);
            if (r.lips != null && r.lips.Length > 0) mesh.RecalculateNormals();   // (a lip leans; an old river's sheet stays level, as it was)
            return mesh;
        }

        // ---- the foam map ----
        static void Put(byte[] px, int q, float f) { if (f > 0f) px[q] = (byte)Mathf.RoundToInt(255f * (1f - (1f - px[q] / 255f) * (1f - Mathf.Clamp01(f)))); }

        /// <summary>One boulder's white water: piled on its upstream face, thinning to nothing before the stone's widest part,
        /// and a short broken tail that starts at its back. The flanks stay open and every edge is torn: the first one ran round
        /// the stone and read as a painted loop. half = its half width where the water meets it. A stone the river covers draws
        /// nothing: white water without a rock to see is what the owner sent back. fall = Fall() there: 0 draws nothing.</summary>
        public static bool PaintRock(byte[] px, int strips, float strip, float a, float c, float half, float top, float fall)
        {
            float e = fall, show = Step(0.02f, 0.16f, top);
            if (e * show < 0.03f) return false;
            float R = Mathf.Max(half, 0.2f), tail = R * (1f + 2.2f * e) + 0.5f * e, th = 0.10f + 0.22f * R;
            float seed = Mathf.Repeat(a * 0.731f + c * 1.37f, 97f) + 40f;   // (Perlin noise repeats itself mirrored below 0)
            float from = a - R * 2.2f, to = a + R + tail * 2.2f;
            for (int s = Mathf.Max(0, Mathf.FloorToInt((from - FoamPad * FoamTexelM) / strip)); s < strips && s * strip - FoamPad * FoamTexelM < to; s++)
            {
                float o = s * strip - FoamPad * FoamTexelM;
                int i0 = Mathf.Max(0, (int)((from - o) / FoamTexelM)), i1 = Mathf.Min(FoamW - 1, (int)((to - o) / FoamTexelM) + 1);
                int j0 = Mathf.Max(0, (int)((c - R * 2.4f + FoamHalfM) / FoamTexelM)), j1 = Mathf.Min(FoamH - 1, (int)((c + R * 2.4f + FoamHalfM) / FoamTexelM) + 1);
                for (int j = j0; j <= j1; j++)
                    for (int i = i0; i <= i1; i++)
                    {
                        float A = o + (i + 0.5f) * FoamTexelM - a, C = (j + 0.5f) * FoamTexelM - FoamHalfM - c, d = Mathf.Max(1e-3f, Mathf.Sqrt(A * A + C * C)), f = 0f;
                        if (A < 0f && d > R * 0.55f)
                        {
                            float torn = Mathf.Clamp(0.45f + 1.1f * Mathf.PerlinNoise(C * 1.9f + seed, A * 1.9f + seed * 0.7f), 0.3f, 1.4f);
                            f = 0.95f * Bell(Mathf.Max(d - R, 0f) / (th * torn)) * Step(0.30f, 0.80f, -A / d);
                        }
                        else if (A > R * 0.55f)
                        {
                            float x = Mathf.Max(A - R * 0.8f, 0f), wide = R * (0.62f - 0.30f * Mathf.Clamp01(x / (tail * 1.6f))) + 0.05f;
                            float streak = Step(0.30f, 0.68f, Mathf.PerlinNoise(C * 2.6f / Mathf.Max(R, 0.35f) + seed * 1.3f, A * 0.9f + seed));
                            f = Bell(C / wide) * Mathf.Exp(-Mathf.Pow(x / tail, 1.5f)) * (0.25f + 0.75f * streak) * (0.45f + 0.45f * e);
                        }
                        Put(px, (s * FoamH + j) * FoamW + i, e * show * f);
                    }
            }
            return true;
        }

        /// <summary>A lip's white water: it breaks as it goes over, in tongues with smooth water between them, and dies in the
        /// pool below, sooner the lower the drop.</summary>
        public static void PaintLip(byte[] px, int strips, float strip, float a, float drop, float len, float number, float left, float right)
        {
            float big = Step(0.10f, 0.42f, drop), fade = 0.9f + 4.2f * drop, from = a - 3.4f, to = a + len + 3.2f * fade + 3.4f;
            for (int s = Mathf.Max(0, Mathf.FloorToInt((from - FoamPad * FoamTexelM) / strip)); s < strips && s * strip - FoamPad * FoamTexelM < to; s++)
            {
                float o = s * strip - FoamPad * FoamTexelM;
                int i0 = Mathf.Max(0, (int)((from - o) / FoamTexelM)), i1 = Mathf.Min(FoamW - 1, (int)((to - o) / FoamTexelM) + 1);
                for (int j = 0; j < FoamH; j++)
                {
                    float c = (j + 0.5f) * FoamTexelM - FoamHalfM;
                    if (c < -right || c > left) continue;
                    float rag = LipRag(number, c), tongue = Step(0.36f, 0.62f, Mathf.PerlinNoise(c * 0.55f + number * 3.1f, number)), edge = Step(0f, 1.2f, Mathf.Min(c + right, left - c));
                    for (int i = i0; i <= i1; i++)
                    {
                        float x = o + (i + 0.5f) * FoamTexelM - a - rag;
                        float on = Step(0.1f * len, 0.55f * len, x);
                        float f = on * Mathf.Exp(-Mathf.Max(x - len, 0f) / fade) * Mathf.Lerp(0.30f, 1f, tongue);
                        Put(px, (s * FoamH + j) * FoamW + i, 0.95f * big * edge * f);
                    }
                }
            }
        }
    }

    /// <summary>The river as this scene was built with it (PSXRacingBuilder.BuildWorldRiver), for StageWater: the shipped data
    /// file describes the river of scenes built before it.</summary>
    public class StageRiver : MonoBehaviour
    {
        [HideInInspector] public RiverLine line;
    }
}
