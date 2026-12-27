using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// The dyno's chart, on paper and on the screen: horsepower as a full line, torque as a broken one, both on the one scale
    /// they share in American units (they cross at 5,252). A run is told by its color AND its number, so a black and white
    /// printer loses nothing. Drawn from the runs' own frozen points (<see cref="DynoRun"/>).
    /// </summary>
    public sealed class DynoChart : MaskableGraphic
    {
        /// <summary>The colors of a place: the ground it is drawn on, its words, its grid, the runs in order.</summary>
        public sealed class Look
        {
            public Color ground, ink, soft, grid;
            public Color[] run;
        }

        public static readonly Look Paper = new Look
        {
            ground = new Color(0.97f, 0.96f, 0.92f), ink = new Color(0.08f, 0.08f, 0.10f), soft = new Color(0.33f, 0.33f, 0.36f), grid = new Color(0.82f, 0.81f, 0.76f),
            run = new Color[] { new Color32(0x1f, 0x4f, 0xa8, 255), new Color32(0xc8, 0x10, 0x2e, 255), new Color32(0x1a, 0x1a, 0x1e, 255) },
        };

        /// <summary>Writes a word where the chart wants it, in the coordinates the chart was asked for in.</summary>
        public delegate Text Word(string s, int size, float x, float y, float w, float h, Color c, TextAnchor a, bool bold);

        struct Stroke { public Vector2[] p; public Color c; public float w; public bool dash; }
        struct Dot { public Vector2 at; public float r; public Color c; }
        readonly List<Stroke> strokes = new List<Stroke>();
        readonly List<Dot> dots = new List<Dot>();
        Color ground;

        const float Left = 46f, Under = 26f, Row = 26f, Side = 24f;

        /// <summary>
        /// The chart into <paramref name="frame"/>, a rect of w by h whose top left corner stands at x, y in the words' coordinates
        /// (y down is negative): its title over it, the scales, the key under it.
        /// </summary>
        public static DynoChart Into(RectTransform frame, Word word, float x, float y, float w, float h, IList<DynoRun> runs, Look look, DynoRun room = null)
        {
            var go = new GameObject("DynoChart", typeof(RectTransform), typeof(CanvasRenderer));
            go.transform.SetParent(frame, false);
            var g = go.AddComponent<DynoChart>();
            g.raycastTarget = false;
            g.ground = look.ground;
            var rt = g.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(w, h);

            int lo = int.MaxValue, hi = 0;
            float most = 1f;
            foreach (var r in runs)
            {
                lo = Mathf.Min(lo, r.from); hi = Mathf.Max(hi, r.from + r.step * (r.Count - 1));
                most = Mathf.Max(most, Mathf.Max(r.hp10, r.tq10) * 0.1f);
            }
            if (room != null)   // (a run still to come: the scales have room for it)
            {
                lo = Mathf.Min(lo, room.from); hi = Mathf.Max(hi, room.from + room.step * (room.Count - 1));
                most = Mathf.Max(most, Mathf.Max(room.hp10, room.tq10) * 0.1f);
            }
            float x0 = Mathf.Floor(lo / 500f) * 500f, x1 = Mathf.Ceil(hi / 500f) * 500f;
            bool many = runs.Count > 1;
            float pl = Left, pr = w - (many ? Side : 6f), pt = -Row - 4f, pb = -h + Under + Row;
            float step = 1000f;
            foreach (float s in new[] { 10f, 20f, 25f, 50f, 100f, 200f, 250f, 500f }) if (most * 1.03f / s <= 6f && (pt - pb) / Mathf.Ceil(most * 1.03f / s) >= 26f) { step = s; break; }
            float top = Mathf.Ceil(most * 1.03f / step) * step;
            float X(float rpm) => Mathf.Lerp(pl, pr, (rpm - x0) / (x1 - x0));
            float Y(float v) => Mathf.Lerp(pb, pt, v / top);

            g.liveX = X; g.liveY = Y; g.liveTop = pt; g.liveFoot = pb;
            word("HP AND LB-FT AT THE WHEELS", 20, x + pl, y, w - pl, Row, look.soft, TextAnchor.MiddleLeft, false);
            for (float v = 0f; v <= top + 0.5f; v += step)
            {
                g.Add(look.grid, 1.4f, false, new Vector2(pl, Y(v)), new Vector2(pr, Y(v)));
                word(Mathf.RoundToInt(v).ToString(), 20, x, y + Y(v) + 12f, Left - 8f, 24f, look.ink, TextAnchor.MiddleRight, false);
            }
            for (int k = Mathf.CeilToInt(x0 / 1000f); k * 1000f <= x1 + 0.5f; k++)
            {
                float at = X(k * 1000f);
                g.Add(look.grid, 1.4f, false, new Vector2(at, pb), new Vector2(at, pt));
                word(k.ToString(), 20, x + at - 20f, y + pb - 2f, 40f, 24f, look.ink, TextAnchor.MiddleCenter, false);
            }
            g.Add(look.ink, 2f, false, new Vector2(pl, pt), new Vector2(pl, pb), new Vector2(pr, pb));

            // the key, and what the bottom scale counts
            float ky = pb - Under - Row * 0.5f;
            float ks = pr - pl < 350f ? 28f : 44f, k2 = pl + ks + 52f;   // (a narrow screen has shorter samples)
            g.Add(look.ink, 2.6f, false, new Vector2(pl, ky), new Vector2(pl + ks, ky));
            word("HP", 20, x + pl + ks + 6f, y + ky + Row * 0.5f, 34f, Row, look.ink, TextAnchor.MiddleLeft, false);
            g.Add(look.ink, 2.6f, true, new Vector2(k2, ky), new Vector2(k2 + ks + 4f, ky));
            word("LB-FT", 20, x + k2 + ks + 10f, y + ky + Row * 0.5f, 62f, Row, look.ink, TextAnchor.MiddleLeft, false);
            word("1,000 RPM", 20, x + pr - 110f, y + ky + Row * 0.5f, 110f, Row, look.soft, TextAnchor.MiddleRight, false);

            // torque first, so that horsepower lies on top of it; the last run over the ones before
            for (int pass = 0; pass < 2; pass++)
                for (int k = 0; k < runs.Count; k++)
                {
                    var r = runs[k];
                    bool hp = pass == 1;
                    var pts = new Vector2[r.Count];
                    for (int i = 0; i < pts.Length; i++) pts[i] = new Vector2(X(r.RpmAt(i)), Y(hp ? r.HpAt(i) : r.LbftAt(i)));
                    g.strokes.Add(new Stroke { p = pts, c = look.run[Mathf.Min(k, look.run.Length - 1)], w = 2.8f, dash = !hp });
                    float pk = hp ? r.At(r.hpRpm, true) : r.At(r.tqRpm, false);
                    if (pk > 0f) g.dots.Add(new Dot { at = new Vector2(X(hp ? r.hpRpm : r.tqRpm), Y(pk)), r = 5f, c = look.run[Mathf.Min(k, look.run.Length - 1)] });
                }
            if (many)
            {
                // each run's number at the end of its horsepower line, on a clear spot; pushed apart where two end together
                var ends = new List<(int k, float x, float y)>();
                for (int k = 0; k < runs.Count; k++) ends.Add((k, X(runs[k].RpmAt(runs[k].Count - 1)) + 13f, Y(runs[k].HpAt(runs[k].Count - 1))));
                ends.Sort((a, b) => b.y.CompareTo(a.y));
                for (int i = 0; i < ends.Count; i++)
                {
                    var (k, ex, ey) = ends[i];
                    for (int j = 0; j < i; j++) if (Mathf.Abs(ends[j].x - ex) < 22f) ey = Mathf.Min(ey, ends[j].y - 22f);
                    ends[i] = (k, ex, ey);
                    g.dots.Add(new Dot { at = new Vector2(ex, ey), r = 8f, c = look.ground });
                    word((k + 1).ToString(), 20, x + ex - 11f, y + ey + 12f, 22f, 24f, look.ink, TextAnchor.MiddleCenter, true);
                }
            }
            g.SetVerticesDirty();
            return g;
        }

        void Add(Color c, float w, bool dash, params Vector2[] p) => strokes.Add(new Stroke { p = p, c = c, w = w, dash = dash });

        // ---- the run being made (the shop's screen) ----
        System.Func<float, float> liveX, liveY;
        float liveTop, liveFoot;
        readonly List<Stroke> live = new List<Stroke>();

        /// <summary>The curve as far as it has come, over the others, and the line it draws at. Nothing = it is taken off.</summary>
        public void Live(IList<Dyno.Moment> m, Color c, bool cursor)
        {
            live.Clear();
            if (m != null && m.Count > 1)
            {
                int every = 5, n = (m.Count - 1) / every + 2;
                Vector2[] hp = new Vector2[n], tq = new Vector2[n];
                for (int i = 0; i < n; i++)
                {
                    var at = m[Mathf.Min(i * every, m.Count - 1)];
                    hp[i] = new Vector2(liveX(at.rpm), liveY(at.hp)); tq[i] = new Vector2(liveX(at.rpm), liveY(at.lbft));
                }
                live.Add(new Stroke { p = tq, c = c, w = 3f, dash = true });
                live.Add(new Stroke { p = hp, c = c, w = 3f });
                float x = liveX(m[m.Count - 1].rpm);
                if (cursor) live.Add(new Stroke { p = new[] { new Vector2(x, liveTop), new Vector2(x, liveFoot) }, c = new Color(1f, 1f, 1f, 0.8f), w = 1.6f });
            }
            SetVerticesDirty();
        }

        // ---- the drawing ----

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            foreach (var s in strokes) if (!s.dash) Strip(vh, s.p, s.w, s.c); else Dashes(vh, s);
            foreach (var s in live) if (!s.dash) Strip(vh, s.p, s.w, s.c); else Dashes(vh, s);
            foreach (var d in dots) { Disc(vh, d.at, d.r + 2f, ground); Disc(vh, d.at, d.r, d.c); }
        }

        static void Dashes(VertexHelper vh, Stroke s)
        {
            const float On = 11f, Off = 7f;
            var piece = new List<Vector2> { s.p[0] };
            bool ink = true;
            float left = On;
            for (int i = 1; i < s.p.Length; i++)
            {
                Vector2 a = s.p[i - 1], b = s.p[i];
                float len = Vector2.Distance(a, b), at = 0f;
                while (len - at > left)
                {
                    at += left;
                    var q = Vector2.Lerp(a, b, at / len);
                    if (ink) { piece.Add(q); Strip(vh, piece, s.w, s.c); }
                    piece.Clear();
                    piece.Add(q);
                    ink = !ink;
                    left = ink ? On : Off;
                }
                left -= len - at;
                piece.Add(b);
            }
            if (ink && piece.Count > 1) Strip(vh, piece, s.w, s.c);
        }

        /// <summary>A line of one width through the points, with a soft edge of a unit: a bare edge crawls in steps on a chart.</summary>
        internal static void Strip(VertexHelper vh, IList<Vector2> p, float w, Color c)
        {
            const float Soft = 0.9f;
            var clear = c;
            clear.a = 0f;
            int first = vh.currentVertCount, n = 0;
            for (int i = 0; i < p.Count; i++)
            {
                Vector2 a = i > 0 ? (p[i] - p[i - 1]).normalized : Vector2.zero, b = i < p.Count - 1 ? (p[i + 1] - p[i]).normalized : Vector2.zero;
                var dir = (a + b).normalized;
                if (dir == Vector2.zero) dir = a != Vector2.zero ? a : Vector2.right;
                var one = i > 0 && a != Vector2.zero ? a : dir;
                var nrm = new Vector2(-dir.y, dir.x);
                float grow = 1f / Mathf.Max(0.5f, Mathf.Abs(Vector2.Dot(nrm, new Vector2(-one.y, one.x))));
                float half = w * 0.5f * grow;
                vh.AddVert(p[i] + nrm * (half + Soft), clear, Vector2.zero);
                vh.AddVert(p[i] + nrm * half, c, Vector2.zero);
                vh.AddVert(p[i] - nrm * half, c, Vector2.zero);
                vh.AddVert(p[i] - nrm * (half + Soft), clear, Vector2.zero);
                if (n++ == 0) continue;
                int v = first + (n - 1) * 4;
                for (int k = 0; k < 3; k++) { vh.AddTriangle(v - 4 + k, v + k, v + k + 1); vh.AddTriangle(v - 4 + k, v + k + 1, v - 3 + k); }
            }
        }

        internal static void Disc(VertexHelper vh, Vector2 c, float r, Color col, int K = 18)
        {
            var clear = col;
            clear.a = 0f;
            int m = vh.currentVertCount;
            vh.AddVert(c, col, Vector2.zero);
            for (int k = 0; k < K; k++)
            {
                float a = k * Mathf.PI * 2f / K;
                var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                vh.AddVert(c + d * r, col, Vector2.zero);
                vh.AddVert(c + d * (r + 0.9f), clear, Vector2.zero);
            }
            for (int k = 0; k < K; k++)
            {
                int a = m + 1 + k * 2, b = m + 1 + (k + 1) % K * 2;
                vh.AddTriangle(m, a, b);
                vh.AddTriangle(a, a + 1, b + 1);
                vh.AddTriangle(a, b + 1, b);
            }
        }
    }
}
