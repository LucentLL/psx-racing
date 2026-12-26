using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using PSXRacing.LifeSim;

namespace PSXRacing.Town
{
    /// <summary>
    /// THE ROADS OF A PLACE, FOR A MAP ON PAPER: plan lines with names, and the houses. Whoever stands in the scene hands them
    /// over (TownWorld.Roads for the town); the map and the way there are worked out from whatever is in it, so another place
    /// with deliveries needs only its own roads.
    /// </summary>
    public sealed class RoadPlan
    {
        /// <summary>x = east, y = north, in meters: the lines one after the other, how many points each has, and its name.</summary>
        public Vector2[] points = new Vector2[0];
        public int[] runs = new int[0];
        public string[] names = new string[0];
        /// <summary>Doors that are drawn as a small mark each.</summary>
        public Vector2[] houses = new Vector2[0];

        public string Name(int run) => names != null && run >= 0 && run < names.Length && !string.IsNullOrEmpty(names[run]) ? names[run] : "THE ROAD";

        // =================== the way from one door to another ===================

        public struct Step
        {
            public string road;
            public float meters;
            /// <summary>-1 left, 0 straight on, 1 right (into this road); at the first step the side does not count.</summary>
            public int turn;
            public Vector2 dir;
        }

        /// <summary>A road's end that stands this near another road joins it (half a wide road and its edge).</summary>
        const float JoinM = 25f;

        /// <summary>The shortest way along the roads, as points (both ends on the road in front of the door), and what to say
        /// about it. Empty when there is no way.</summary>
        public List<Vector2> Way(Vector2 from, Vector2 to, List<Step> steps)
        {
            var way = new List<Vector2>();
            steps?.Clear();
            // every line as pieces, each with the places it has to be cut at
            var a = new List<Vector2>(); var b = new List<Vector2>(); var of = new List<int>();
            var cuts = new List<List<float>>();
            for (int run = 0, at = 0; run < runs.Length; at += runs[run], run++)
                for (int i = at + 1; i < at + runs[run] && i < points.Length; i++)
                    if ((points[i] - points[i - 1]).sqrMagnitude > 0.01f) { a.Add(points[i - 1]); b.Add(points[i]); of.Add(run); cuts.Add(new List<float> { 0f, 1f }); }
            if (a.Count == 0) return way;
            float On(int s, Vector2 p) { var d = b[s] - a[s]; return Mathf.Clamp01(Vector2.Dot(p - a[s], d) / d.sqrMagnitude); }
            int Near(Vector2 p, int notRun, out float t, out float dist)
            {
                int best = -1; t = 0f; dist = float.MaxValue;
                for (int s = 0; s < a.Count; s++)
                {
                    if (of[s] == notRun) continue;
                    float u = On(s, p), d = (Vector2.Lerp(a[s], b[s], u) - p).magnitude;
                    if (d < dist) { dist = d; t = u; best = s; }
                }
                return best;
            }
            var links = new List<(Vector2 p, Vector2 q)>();
            for (int run = 0, at = 0; run < runs.Length; at += runs[run], run++)
            {
                if (runs[run] < 2) continue;
                foreach (int i in new[] { at, at + runs[run] - 1 })
                {
                    int s = Near(points[i], run, out float t, out float dist);
                    if (s < 0 || dist > JoinM) continue;
                    cuts[s].Add(t);
                    links.Add((points[i], Vector2.Lerp(a[s], b[s], t)));
                }
            }
            // (two lines that cross in the middle of both)
            if (a.Count < 600)
                for (int s = 0; s < a.Count; s++)
                    for (int q = s + 1; q < a.Count; q++)
                    {
                        if (of[s] == of[q]) continue;
                        Vector2 r = b[s] - a[s], w = b[q] - a[q];
                        float den = r.x * w.y - r.y * w.x;
                        if (Mathf.Abs(den) < 1e-4f) continue;
                        var o = a[q] - a[s];
                        float t = (o.x * w.y - o.y * w.x) / den, u = (o.x * r.y - o.y * r.x) / den;
                        if (t > 0f && t < 1f && u > 0f && u < 1f) { cuts[s].Add(t); cuts[q].Add(u); }
                    }
            int s0 = Near(from, -1, out float t0, out _), s1 = Near(to, -1, out float t1, out _);
            cuts[s0].Add(t0); cuts[s1].Add(t1);

            var node = new List<Vector2>(); var next = new List<List<(int to, float m, int run)>>();
            int Node(Vector2 p)
            {
                for (int i = 0; i < node.Count; i++) if ((node[i] - p).sqrMagnitude < 0.09f) return i;
                node.Add(p); next.Add(new List<(int, float, int)>());
                return node.Count - 1;
            }
            void Tie(int i, int j, int run)
            {
                if (i == j) return;
                float m = (node[i] - node[j]).magnitude;
                next[i].Add((j, m, run)); next[j].Add((i, m, run));
            }
            for (int s = 0; s < a.Count; s++)
            {
                cuts[s].Sort();
                int was = Node(Vector2.Lerp(a[s], b[s], cuts[s][0]));
                for (int k = 1; k < cuts[s].Count; k++) { int now = Node(Vector2.Lerp(a[s], b[s], cuts[s][k])); Tie(was, now, of[s]); was = now; }
            }
            foreach (var l in links) Tie(Node(l.p), Node(l.q), -1);
            int start = Node(Vector2.Lerp(a[s0], b[s0], t0)), end = Node(Vector2.Lerp(a[s1], b[s1], t1));

            var far = new float[node.Count]; var by = new int[node.Count]; var byRun = new int[node.Count]; var done = new bool[node.Count];
            for (int i = 0; i < far.Length; i++) { far[i] = float.MaxValue; by[i] = -1; }
            far[start] = 0f;
            while (true)
            {
                int n = -1;
                for (int i = 0; i < far.Length; i++) if (!done[i] && far[i] < float.MaxValue && (n < 0 || far[i] < far[n])) n = i;
                if (n < 0 || n == end) break;
                done[n] = true;
                foreach (var e in next[n]) if (far[n] + e.m < far[e.to]) { far[e.to] = far[n] + e.m; by[e.to] = n; byRun[e.to] = e.run; }
            }
            if (start != end && by[end] < 0) return way;
            var roads = new List<int>();
            for (int i = end; i >= 0; i = by[i]) { way.Add(node[i]); if (by[i] >= 0) roads.Add(byRun[i]); }
            way.Reverse(); roads.Reverse();
            if (steps != null)
                for (int i = 0; i < roads.Count; i++)
                {
                    var d = way[i + 1] - way[i];
                    // (a short link at a corner belongs to the road it leads into)
                    int run = roads[i];
                    if (run < 0) run = i + 1 < roads.Count ? roads[i + 1] : i > 0 ? roads[i - 1] : 0;
                    string road = Name(run);
                    if (steps.Count > 0 && steps[steps.Count - 1].road == road) { var last = steps[steps.Count - 1]; last.meters += d.magnitude; steps[steps.Count - 1] = last; continue; }
                    var into = d.normalized;
                    // the turn is measured where the road is under way, not on the corner's few feet
                    for (int k = i; k < roads.Count; k++) { var dk = way[k + 1] - way[k]; if (dk.magnitude > 8f) { into = dk.normalized; break; } }
                    int side = 0;
                    if (i > 0)
                    {
                        var before = (way[i] - way[i - 1]).normalized;
                        for (int k = i - 1; k >= 0; k--) { var dk = way[k + 1] - way[k]; if (dk.magnitude > 8f) { before = dk.normalized; break; } }
                        float c = before.x * into.y - before.y * into.x;
                        side = c > 0.35f ? -1 : c < -0.35f ? 1 : 0;
                    }
                    steps.Add(new Step { road = road, meters = d.magnitude, turn = side, dir = into });
                }
            return way;
        }

        // =================== in words ===================

        static string Heading(Vector2 d) => Mathf.Abs(d.x) >= Mathf.Abs(d.y) ? (d.x > 0f ? "EAST" : "WEST") : d.y > 0f ? "NORTH" : "SOUTH";

        /// <summary>American: feet by fifties under a thousand, else miles.</summary>
        public static string Far(float meters)
        {
            float ft = meters * 3.28084f;
            return ft < 1000f ? Mathf.Max(50, Mathf.RoundToInt(ft / 50f) * 50) + " FEET" : (meters / 1609.344f).ToString("0.0") + " MILES";
        }

        /// <summary>The directions, a line a road, and the side the door is on.</summary>
        public static List<string> Words(List<Step> steps, List<Vector2> way, Vector2 door)
        {
            var lines = new List<string>();
            for (int i = 0; i < steps.Count; i++)
            {
                var s = steps[i];
                lines.Add(i == 0 ? "OUT OF THE LOT, GO " + Heading(s.dir) + " ON " + s.road + ", " + Far(s.meters)
                    : (s.turn < 0 ? "TURN LEFT ON " : s.turn > 0 ? "TURN RIGHT ON " : "STRAIGHT ON INTO ") + s.road + ", " + Far(s.meters));
            }
            if (way.Count > 1)
            {
                var d = way[way.Count - 1] - way[way.Count - 2];
                var off = door - way[way.Count - 1];
                float c = d.x * off.y - d.y * off.x;
                lines.Add(off.magnitude < 3f ? "THE DOOR IS RIGHT THERE" : "THE DOOR IS ON YOUR " + (c > 0f ? "LEFT" : "RIGHT"));
            }
            return lines;
        }
    }

    /// <summary>THE MAP OF A DELIVERY, on white paper: the roads gray with their names, the houses, the way as a heavy black line,
    /// the shop a square, the door a ring. As the printed track map (PaperMap): it reads without color.</summary>
    public sealed class RoadMap : MaskableGraphic
    {
        static readonly Color Ink = new Color(0.06f, 0.06f, 0.07f, 1f), Road = new Color(0.74f, 0.74f, 0.75f, 1f), Edge = new Color(0.46f, 0.46f, 0.48f, 1f), House = new Color(0.60f, 0.60f, 0.62f, 1f);
        readonly List<Vector2[]> roads = new List<Vector2[]>();
        readonly List<Vector2> houses = new List<Vector2>(), way = new List<Vector2>();
        Vector2 shop, door;
        float roadW = 14f;

        /// <summary>Draw it with its top left at (left, top) of the sheet.</summary>
        public static void Build(RectTransform sheet, RoadPlan plan, List<Vector2> way, Vector2 shop, Vector2 door, string doorWord, float left, float top, float w, float h)
        {
            var frame = MenuKit.Rect(sheet, "RoadMap", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(left, top), new Vector2(w, h), Ink);
            frame.GetComponent<Image>().raycastTarget = false;
            var ground = MenuKit.Stretch(frame, "Ground", Vector2.zero, Vector2.one, 2f, 2f, 2f, -2f, Color.white);
            ground.gameObject.AddComponent<RectMask2D>();
            float iw = w - 4f, ih = h - 4f;
            var span = Span(plan, way, shop, door, out var mid);
            float s = Mathf.Min((iw - SideRoom) / span.x, (ih - TopRoom) / span.y);
            Vector2 L(Vector2 p) => (p - mid) * s;

            var go = new GameObject("Roads", typeof(RectTransform), typeof(CanvasRenderer));
            go.transform.SetParent(ground, false);
            var g = go.AddComponent<RoadMap>();
            g.raycastTarget = false;
            g.rectTransform.anchorMin = g.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            g.rectTransform.sizeDelta = new Vector2(iw, ih);
            g.roadW = Mathf.Clamp(11f * s, 11f, 20f);
            for (int run = 0, at = 0; run < plan.runs.Length; at += plan.runs[run], run++)
            {
                var line = new Vector2[Mathf.Min(plan.runs[run], plan.points.Length - at)];
                for (int i = 0; i < line.Length; i++) line[i] = L(plan.points[at + i]);
                g.roads.Add(line);
            }
            var shown = new Rect(-iw * 0.5f, -ih * 0.5f, iw, ih);
            foreach (var p in plan.houses) { var at = L(p); if ((p - door).sqrMagnitude > 1f && shown.Contains(at)) g.houses.Add(at); }
            foreach (var p in way) g.way.Add(L(p));
            g.shop = L(shop); g.door = L(door);

            // ---- the words: each road once, along it, and the two ends ----
            var taken = new List<Rect> { Around(g.shop, 26f, 26f), Around(g.door, 30f, 30f) };
            void Word(string t, Vector2 at, float turn, int size, bool bold)
            {
                var lab = MenuKit.Label(g.rectTransform, t, size, new Vector2(0.5f, 0.5f), at, TextAnchor.MiddleCenter, Ink, WordW(t, size), 24f, bold);
                lab.gameObject.name = "MapWord";
                var ol = lab.GetComponent<Outline>();
                if (ol != null) ol.enabled = false;
                lab.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                lab.rectTransform.anchoredPosition = at;
                lab.rectTransform.localRotation = Quaternion.Euler(0f, 0f, turn);
            }
            bool Free(Rect r, bool offWay)
            {
                if (r.xMin < shown.xMin + 4f || r.xMax > shown.xMax - 4f || r.yMin < shown.yMin + 4f || r.yMax > shown.yMax - 4f) return false;
                foreach (var o in taken) if (o.Overlaps(r)) return false;
                if (offWay)
                    foreach (var line in g.roads)
                        for (int i = 1; i < line.Length; i++)
                            if (Hits(r, line[i - 1], line[i])) return false;
                // (and off the two thin lines, from the road to the door and to the shop)
                if (g.way.Count > 0 && (Hits(r, g.way[g.way.Count - 1], g.door) || Hits(r, g.way[0], g.shop))) return false;
                foreach (var q in g.houses) if (r.Overlaps(Around(q, 14f, 14f))) return false;
                return true;
            }
            void End(string t, Vector2 mark)
            {
                float tw = WordW(t, 18);
                bool At(Vector2 c, float wide, float high)
                {
                    var r = Around(c, wide, high);
                    if (!Free(r, true)) return false;
                    taken.Add(r);
                    return true;
                }
                foreach (float reach in new[] { 1f, 1.7f, 2.6f })
                    foreach (var d in new[] { new Vector2(0f, 1f), new Vector2(0f, -1f), new Vector2(1f, 0f), new Vector2(-1f, 0f), new Vector2(1f, 1f), new Vector2(-1f, 1f), new Vector2(1f, -1f), new Vector2(-1f, -1f) })
                    {
                        var c = mark + new Vector2(d.x * (18f + tw * 0.5f), d.y * 28f * reach);
                        if (!At(c, tw, 24f)) continue;
                        Word(t, c, 0f, 18, true);
                        return;
                    }
                // a long name near the map's edge: pushed in from it, and where even that is too wide, on two rows
                int half = -1;
                for (int i = 0; i < t.Length; i++) if (t[i] == ' ' && (half < 0 || Mathf.Abs(i - t.Length / 2) < Mathf.Abs(half - t.Length / 2))) half = i;
                for (int rows = 1; rows <= (half > 0 ? 2 : 1); rows++)
                {
                    string a = rows == 1 ? t : t.Substring(0, half), b = rows == 1 ? "" : t.Substring(half + 1);
                    float wide = Mathf.Max(WordW(a, 18), WordW(b, 18)), high = rows * 22f + 2f;
                    if (wide > shown.width - 10f) continue;
                    foreach (float reach in new[] { 1f, 1.7f, 2.6f, 3.4f })
                        foreach (float up in new[] { 1f, -1f })
                        {
                            var c = new Vector2(Mathf.Clamp(mark.x, shown.xMin + 5f + wide * 0.5f, shown.xMax - 5f - wide * 0.5f), mark.y + up * (28f * reach + (rows - 1) * 11f));
                            if (!At(c, wide, high)) continue;
                            Word(a, c + new Vector2(0f, rows == 1 ? 0f : 11f), 0f, 18, true);
                            if (rows == 2) Word(b, c - new Vector2(0f, 11f), 0f, 18, true);
                            return;
                        }
                }
            }
            End("TONY'S", g.shop);
            if (!string.IsNullOrEmpty(doorWord)) End(doorWord, g.door);
            var said = new HashSet<string>();
            for (int run = 0; run < g.roads.Count; run++)
            {
                string t = plan.Name(run);
                if (said.Contains(t)) continue;
                var line = g.roads[run];
                float tw = WordW(t, 17);
                bool put = false;
                for (int i = 1; i < line.Length && !put; i++)
                {
                    var d = line[i] - line[i - 1];
                    if (d.magnitude < 40f) continue;
                    bool flat = Mathf.Abs(d.x) >= Mathf.Abs(d.y);
                    float turn = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
                    if (turn > 90f) turn -= 180f; else if (turn <= -90f) turn += 180f;
                    var side = new Vector2(-d.y, d.x).normalized;
                    foreach (float off in new[] { 1f, -1f, 2.2f, -2.2f })
                    {
                        foreach (float u in new[] { 0.5f, 0.35f, 0.65f, 0.2f, 0.8f, 0.1f, 0.9f })
                        {
                            var c = Vector2.Lerp(line[i - 1], line[i], u) + side * off * (g.roadW * 0.5f + 15f);
                            var r = flat ? Around(c, tw, 24f + Mathf.Abs(Mathf.Sin(turn * Mathf.Deg2Rad)) * tw) : Around(c, 24f + Mathf.Abs(Mathf.Cos(turn * Mathf.Deg2Rad)) * tw, tw);
                            if (!Free(r, false)) continue;
                            taken.Add(r);
                            Word(t, c, turn, 17, false);
                            said.Add(t);
                            put = true;
                            break;
                        }
                        if (put) break;
                    }
                }
            }
            // north, in the corner that is free
            foreach (var c in new[] { new Vector2(shown.xMax - 20f, shown.yMax - 28f), new Vector2(shown.xMin + 20f, shown.yMax - 28f), new Vector2(shown.xMax - 20f, shown.yMin + 28f), new Vector2(shown.xMin + 20f, shown.yMin + 28f) })
            {
                var r = Around(c, 26f, 46f);
                if (!Free(r, true)) continue;
                g.north = c; g.hasNorth = true;
                Word("N", c + new Vector2(0f, -13f), 0f, 18, true);
                break;
            }
        }

        const float SideRoom = 110f, TopRoom = 90f;

        /// <summary>The way fills the sheet, with a margin for its words, however long and thin it is; and a stretch of the door's
        /// own street is on it (the first houses of it had no room for its name).</summary>
        static Vector2 Span(RoadPlan plan, List<Vector2> way, Vector2 shop, Vector2 door, out Vector2 mid)
        {
            Vector2 lo = Vector2.Min(shop, door), hi = Vector2.Max(shop, door);
            foreach (var p in way) { lo = Vector2.Min(lo, p); hi = Vector2.Max(hi, p); }
            foreach (var p in Stretch(plan, door, 90f)) { lo = Vector2.Min(lo, p); hi = Vector2.Max(hi, p); }
            mid = (lo + hi) * 0.5f;
            return hi - lo + Vector2.one * 8f;
        }

        /// <summary>How tall a map of this width has use for: a way along one straight street needs no tall one.</summary>
        public static float Tall(RoadPlan plan, List<Vector2> way, Vector2 shop, Vector2 door, float w)
        {
            var span = Span(plan, way, shop, door, out _);
            return Mathf.Max(190f, span.y * (w - 4f - SideRoom) / span.x + TopRoom + 60f);
        }

        /// <summary>The street the door stands at, as far as so many meters from it.</summary>
        static List<Vector2> Stretch(RoadPlan plan, Vector2 door, float reach)
        {
            var best = new List<Vector2>();
            float near = float.MaxValue;
            for (int run = 0, at = 0; run < plan.runs.Length; at += plan.runs[run], run++)
            {
                var some = new List<Vector2>();
                float nearest = float.MaxValue;
                for (int i = at + 1; i < Mathf.Min(at + plan.runs[run], plan.points.Length); i++)
                {
                    Vector2 a = plan.points[i - 1], b = plan.points[i];
                    int steps = Mathf.Max(1, Mathf.CeilToInt((b - a).magnitude / 5f));
                    for (int k = 0; k <= steps; k++)
                    {
                        var p = Vector2.Lerp(a, b, k / (float)steps);
                        float d = (p - door).magnitude;
                        nearest = Mathf.Min(nearest, d);
                        if (d <= reach) some.Add(p);
                    }
                }
                if (nearest < near) { near = nearest; best = some; }
            }
            return best;
        }

        Vector2 north;
        bool hasNorth;

        /// <summary>A word's width: capitals and figures are at most two thirds of their size wide.</summary>
        static float WordW(string t, int size) => t.Length * Mathf.Max(size, MenuKit.MinLabelSize) * 0.67f + 12f;

        static Rect Around(Vector2 c, float w, float h) => new Rect(c.x - w * 0.5f, c.y - h * 0.5f, w, h);

        static bool Hits(Rect r, Vector2 p, Vector2 q)
        {
            float a = 0f, b = 1f;
            var d = q - p;
            for (int k = 0; k < 2; k++)
            {
                float o = p[k], v = d[k], lo = r.min[k] - 5f, hi = r.max[k] + 5f;
                if (Mathf.Abs(v) < 1e-5f) { if (o < lo || o > hi) return false; continue; }
                float t0 = (lo - o) / v, t1 = (hi - o) / v;
                if (t0 > t1) (t0, t1) = (t1, t0);
                a = Mathf.Max(a, t0); b = Mathf.Min(b, t1);
                if (a > b) return false;
            }
            return true;
        }

        static void Line(VertexHelper vh, Vector2 a, Vector2 b, float w, Color c)
        {
            var d = b - a;
            if (d.sqrMagnitude < 1e-4f) return;
            var n = new Vector2(-d.y, d.x).normalized * (w * 0.5f);
            int i = vh.currentVertCount;
            vh.AddVert(a - n, c, Vector2.zero); vh.AddVert(a + n, c, Vector2.zero); vh.AddVert(b + n, c, Vector2.zero); vh.AddVert(b - n, c, Vector2.zero);
            vh.AddTriangle(i, i + 1, i + 2); vh.AddTriangle(i, i + 2, i + 3);
        }

        static void Dot(VertexHelper vh, Vector2 at, float r, Color c)
        {
            int i = vh.currentVertCount;
            vh.AddVert(at, c, Vector2.zero);
            for (int k = 0; k <= 20; k++) { float a = k / 20f * Mathf.PI * 2f; vh.AddVert(at + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r, c, Vector2.zero); if (k > 0) vh.AddTriangle(i, i + k + 1, i + k); }
        }

        static void Path(VertexHelper vh, IList<Vector2> p, float w, Color c)
        {
            for (int i = 1; i < p.Count; i++) Line(vh, p[i - 1], p[i], w, c);
            foreach (var q in p) Dot(vh, q, w * 0.5f, c);
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            foreach (var r in roads) Path(vh, r, roadW + 3f, Edge);
            foreach (var r in roads) Path(vh, r, roadW, Road);
            foreach (var h in houses) Line(vh, h - new Vector2(5f, 0f), h + new Vector2(5f, 0f), 10f, House);
            Path(vh, way, 5f, Ink);
            // from the road to the door: a thin line
            if (way.Count > 0) { Line(vh, way[way.Count - 1], door, 2f, Ink); Line(vh, way[0], shop, 2f, Ink); }
            Line(vh, shop - new Vector2(9f, 0f), shop + new Vector2(9f, 0f), 18f, Ink);
            Dot(vh, door, 12f, Ink); Dot(vh, door, 8.5f, Color.white); Dot(vh, door, 4.5f, Ink);
            if (hasNorth)
            {
                Line(vh, north + new Vector2(0f, -1f), north + new Vector2(0f, 20f), 3f, Ink);
                Line(vh, north + new Vector2(0f, 21f), north + new Vector2(-6f, 11f), 3f, Ink);
                Line(vh, north + new Vector2(0f, 21f), north + new Vector2(6f, 11f), 3f, Ink);
            }
        }
    }

    /// <summary>
    /// THE DELIVERY'S SHEET: the map, the address, what is in the boxes, the money, the time, and the way in words. The same
    /// sheet on the shop's computer, out of its printer and among the printed pages at home.
    /// </summary>
    public static class OrderSheet
    {
        /// <summary>What is printed: the order as it is now, with its roads (the page has to be readable at home, where the town's roads are not).</summary>
        public static Printout Page(PizzaRun.Order o, RoadPlan plan, Vector2 shop, LifeState s)
        {
            var p = new Printout { kind = "order", title = Title(o), day = s != null ? s.day : 1 };
            p.lines.Add(Contents(o));
            p.lines.Add("ON THE BILL $" + o.pay);
            p.lines.Add("PROMISED IN " + LifeRules.DeliveryClock(o.par));
            if (o.special) p.lines.Add("SPECIAL DELIVERY: ON TIME AND INTACT");
            else if (!string.IsNullOrEmpty(o.club)) p.lines.Add("FOR " + (Clubs.ById(o.club)?.name ?? "A CLUB") + "'S GARAGE NIGHT");
            else if (!string.IsNullOrEmpty(o.place)) p.lines.Add("A BUSINESS ORDER: IT COUNTS WITH THEM");
            if (plan != null && o.house >= 0)
            {
                var steps = new List<RoadPlan.Step>();
                p.way = plan.Way(shop, o.at, steps);
                p.words = RoadPlan.Words(steps, p.way, o.at);
                p.roads = new List<Vector2>(plan.points); p.runs = new List<int>(plan.runs); p.names = new List<string>(plan.names); p.houses = new List<Vector2>(plan.houses);
                p.from = shop; p.to = o.at;
                p.mark = o.address.Length > 0 ? Number(o.address) : o.name;
            }
            return p;
        }

        public static string Title(PizzaRun.Order o) => "ORDER " + o.number + "  -  " + Address(o);

        public static string Address(PizzaRun.Order o) =>
            (!string.IsNullOrEmpty(o.place) && !o.special && o.address.Length > 0 ? o.name + ", " + o.address : o.name).ToUpperInvariant();

        /// <summary>The house number alone, for the map.</summary>
        static string Number(string address)
        {
            int cut = address.IndexOf(' ');
            return cut > 0 && char.IsDigit(address[0]) ? address.Substring(0, cut) : address;
        }

        public static string Contents(PizzaRun.Order o) =>
            (o.Boxes == 1 ? "1 PIZZA" : o.Boxes + " PIZZAS") + (o.bottles == 1 ? ", 1 BOTTLE" : o.bottles > 1 ? ", " + o.bottles + " BOTTLES" : "");

        /// <summary>Written on a sheet of <paramref name="w"/> by <paramref name="h"/> units. False when its words did not have room.</summary>
        public static bool Into(RectTransform sheet, Printout p, float w, float h)
        {
            Color ink = new Color(0.08f, 0.08f, 0.10f, 1f), soft = new Color(0.33f, 0.33f, 0.36f, 1f);
            bool fits = true;
            float m = 16f, y = -10f, iw = w - 2f * m;
            Text T(string s, int size, float x, float ty, float tw, float th, Color c, TextAnchor a = TextAnchor.MiddleLeft, bool bold = false)
            {
                var t = MenuKit.Label(sheet, s, size, new Vector2(0f, 1f), new Vector2(a == TextAnchor.MiddleRight ? x + tw : x, ty), a, c, tw, th, bold);
                var ol = t.GetComponent<Outline>();
                if (ol != null) ol.enabled = false;
                fits &= LifeHomeScreen.FitNoCut(t, tw);
                return t;
            }
            var cut = (p.title ?? "").Split(new[] { "  -  " }, 2, System.StringSplitOptions.None);
            // the name and the number; on a small sheet they take a row each
            string title = cut.Length > 1 ? cut[1] : cut[0];
            var head = new List<List<string>>();
            Rows(sheet, new List<string> { title }, 24, iw * 0.94f, head);   // (0.94: these letters are bold)
            foreach (string row in head[0]) { T(row, 26, m, y, iw, 34f, ink, bold: true); y -= 34f; }
            // the facts in one line; where they have no room side by side the price and the promise have one of their own
            bool across = w > h * 1.25f;
            var facts = p.lines ?? new List<string>();
            var wide3 = Widths(sheet, facts, 20);
            float side = iw - wide3[0] - wide3[1] - wide3[2];
            bool slim = side < 36f;
            for (int i = 0; i < facts.Count; i++)
            {
                bool wide = i >= 3;
                if (!wide && slim)
                {
                    T(facts[i], 20, m + (i == 2 ? iw - wide3[2] - 1f : 0f), y, i == 0 ? iw : wide3[i] + 1f, 26f, i == 0 ? ink : soft);
                    if (i == 0 && facts.Count > 1) y -= 28f;
                }
                else if (!wide) T(facts[i], 20, m + (i == 0 ? 0f : i == 1 ? wide3[0] + side * 0.5f : iw - wide3[2] - 1f), y, wide3[i] + 1f, 26f, i == 0 ? ink : soft);
                if (i == 2 || i == facts.Count - 1 && i < 2) y -= 28f;
                if (wide) { T(facts[i], 20, m, y, iw, 26f, ink, bold: true); y -= 28f; }
            }
            // The way in words, in the largest letters the map leaves room for (a line may take two rows for it), then the map in the rest.
            var words = p.words ?? new List<string>();
            var plan = p.way != null && p.way.Count > 1 ? new RoadPlan { points = p.roads.ToArray(), runs = p.runs.ToArray(), names = p.names.ToArray(), houses = p.houses.ToArray() } : null;
            // (A low, wide sheet - before a driver's eyes on a phone - has the map at the left and the words beside it.)
            across &= plan != null;
            float mapW = across ? Mathf.Min(iw * 0.44f, 360f) : iw, wx = across ? m + mapW + 14f : m, ww = across ? iw - mapW - 14f : iw;
            float left = h + y - (across ? 14f : 20f), map = plan != null && !across ? RoadMap.Tall(plan, p.way, p.from, p.to, iw) : 0f, below = 0f;
            var rows = new List<List<string>>();
            int letter = Largest;
            for (; ; letter -= 2)
            {
                Rows(sheet, words, letter, ww - Hang(letter), rows);
                int n = 0;
                foreach (var r in rows) n += r.Count;
                below = n * RowH(letter) + Mathf.Max(0, rows.Count - 1) * (letter - Least) * 0.75f;
                if (letter <= Least || below + map <= left) break;
            }
            float mapH = across ? left : left - below;
            y -= 4f;
            if (plan != null && mapH > 90f)
            {
                RoadMap.Build(sheet, plan, p.way, p.from, p.to, p.mark, m, y, mapW, mapH);
                if (!across) y -= mapH + 8f;
            }
            for (int i = 0; i < rows.Count; i++)
            {
                T((i + 1) + ".", letter, wx, y, Hang(letter), RowH(letter), ink);
                foreach (string row in rows[i]) { T(row, letter, wx + Hang(letter), y, ww - Hang(letter), RowH(letter), ink); y -= RowH(letter); }
                y -= (letter - Least) * 0.75f;
            }
            return fits && -y <= h + 1f;
        }

        const int Largest = 28, Least = 20;
        static float RowH(int letter) => letter * 1.4f;
        static float Hang(int letter) => letter * 1.5f;

        /// <summary>How wide the first three lines are at this size of letter.</summary>
        static float[] Widths(RectTransform sheet, List<string> lines, int letter)
        {
            var probe = MenuKit.Label(sheet, "", letter, new Vector2(0f, 1f), Vector2.zero, TextAnchor.MiddleLeft, Color.clear, 400f, 40f);
            probe.horizontalOverflow = HorizontalWrapMode.Overflow;
            probe.fontSize = letter;
            var w = new float[3];
            for (int i = 0; i < 3 && i < lines.Count; i++) { probe.text = lines[i]; w[i] = probe.preferredWidth; }
            probe.gameObject.SetActive(false);
            if (Application.isPlaying) Object.Destroy(probe.gameObject); else Object.DestroyImmediate(probe.gameObject);
            return w;
        }

        /// <summary>Each line on as many rows as it takes at this size of letter.</summary>
        static void Rows(RectTransform sheet, List<string> words, int letter, float w, List<List<string>> into)
        {
            into.Clear();
            var probe = MenuKit.Label(sheet, "", letter, new Vector2(0f, 1f), Vector2.zero, TextAnchor.MiddleLeft, Color.clear, w, 40f);
            probe.horizontalOverflow = HorizontalWrapMode.Overflow;
            probe.fontSize = letter;
            float Wide(string s) { probe.text = s; return probe.preferredWidth; }
            foreach (string line in words)
            {
                var rows = new List<string>();
                string row = "";
                foreach (string word in line.Split(' '))
                {
                    string more = row.Length > 0 ? row + " " + word : word;
                    if (row.Length > 0 && Wide(more) > w) { rows.Add(row); row = word; } else row = more;
                }
                rows.Add(row);
                into.Add(rows);
            }
            probe.gameObject.SetActive(false);
            if (Application.isPlaying) Object.Destroy(probe.gameObject); else Object.DestroyImmediate(probe.gameObject);
        }
    }
}
