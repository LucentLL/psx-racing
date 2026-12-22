using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// Road-surface stage 1: THE MEASURES SOURCE. The map has centre lines and lane counts, not kerbs; the junction
    /// outline solver (JunctionOutline) is the shape engine (tangent arcs, rounded noses, tapers) and this source hands
    /// it the NUMBERS. Three providers, one data shape:
    ///   RULES   (default; nothing loaded): the class table - LineModel.Extents for the borders, 15 / 12 / 9 / 6 m kerb
    ///           returns, noses where the map's links put them.
    ///   HAND    a text file named by PSX_CITY_MEASURES: numbers read off a reference by hand. It is a stand-in for
    ///           surveyed data and lives OUTSIDE the repository (nothing traced from a photo is checked in or baked).
    ///   SURVEY  (later) the same numbers computed from a surveyed pavement-polygon layer (HANDOFF.md, "THE MEASURES:
    ///           the spec for surveyed data", says how each number is computed and what a polygon cannot give).
    /// The numbers:
    ///   edge      per map edge, at stations (metres from the edge's a end): the pavement's offset LEFT and RIGHT of the
    ///             map line (in the edge's own direction). It replaces LineModel.Extents in the outline's arm borders
    ///             there, is held from the first station to the junction, and is blended back to the rule's width over
    ///             'blend' metres beyond the last station (where the ribbon, drawn by the rule, takes over).
    ///   return    per corner (edge A's left border, edge B's right border, anticlockwise): the kerb return's radius.
    ///   nose      per median end (edge A's left border, edge B's right border): two points of the nose's front (its cap
    ///             line), the shoulder radius, the kind (raised grass / raised concrete). A PAINTED median is no nose:
    ///             its edge measures carry the pavement across it and the two carriageways solve as one (abreast).
    ///   island    an island or channel strip the map lacks: a short closed polygon, a rounding radius per vertex, the
    ///             kind and the kerb height.
    ///   drop      a side arm the map has and the reference lacks.   join: two map nodes that are one junction.
    /// Plan coordinates are the map's (x east, z north, metres); the solver works about the cluster's origin.
    /// </summary>
    public static partial class JunctionMeasures
    {
        public sealed class Station { public float s, left = float.NaN, right = float.NaN; }
        public sealed class EdgeM
        {
            public int edge; public float blend = 12f; public List<Station> st = new List<Station>();
            /// <summary>The measure is HELD from its first station to the edge's a end / from its last to its b end (the
            /// end at a measured junction: the kerb runs on to it); the other way it blends back to the rule.</summary>
            public bool holdA, holdB;
            /// <summary>THE LANES' MEASURE (NaN: none): the lane bundle's sideways move off the rule's place (+ left of
            /// a -> b), held and blended as the offsets are. Without it the line model centres the rule's lanes in the
            /// measured pavement where BOTH sides are measured and leaves them where one side or none is. It is what a
            /// pavement edge cannot give: which lanes go on through a junction when the rule's lane count is off.</summary>
            public float shift = float.NaN;
            /// <summary>(round 2) A lane count that caps the fit (0: none; the state's through-lane count later).</summary>
            public int lanes;
            /// <summary>(round 2) THE EDGE KIND per side: 0 kerbed (the measure is the kerb's face: lanes start at it, no
            /// edge line), 1 a paved shoulder of shoulderL / shoulderR metres with an edge line, 2 a PAINTED MEDIAN: the
            /// measure is its middle (pavement goes on beyond), its doubled yellow line lies shoulderL metres inside and
            /// the strip between is hatched; 3 a lane line only (pavement goes on beyond it, no hatch).</summary>
            public byte kindL, kindR; public float shoulderL, shoulderR;
            /// <summary>(round 2) A side's measure BREAKS at this station (NaN: no break): the stations up to it and those
            /// beyond it are two measures with no curve between (where a merge lane joins: a lane LINE up to it, the far
            /// KERB beyond). Beyond it the side's kind is kerb; with no station beyond it the side is the rule's at once.</summary>
            public float untilL = float.NaN, untilR = float.NaN;
            /// <summary>(round 2) LANE PICKS: see JunctionMeasures.Fit.cs.</summary>
            public List<LineM> lines = new List<LineM>();
            /// <summary>(round 2, hand file) Turn arrows: (station of the head, offset of the lane's middle, -1 left / +1 right).</summary>
            public List<Vector3> arrows = new List<Vector3>();
            /// <summary>(round 2, hand file) The stop line's station (NaN: none).</summary>
            public float stop = float.NaN;
        }
        public const byte LkBroken = 0, LkSolid = 1, LkYellow2 = 2, LkEdge = 3, LkNone = 4, LkYellow = 5;

        /// <summary>A picked line of an edge: the band's boundary index (from the right; over the layout's count or
        /// paintOnly: a line of paint that bounds no lane, a bay's or a buffer's), its kind, (station, offset) rows.</summary>
        public sealed class LineM
        {
            public int index; public byte kind; public bool paintOnly; public List<Vector2> st = new List<Vector2>();
            /// <summary>A STRIPED BUFFER: the strip between the lanes' left line and this (paint-only) line carries white
            /// diagonal bars.</summary>
            public bool hatch;
            public bool At(float s, out float off, out float w)
            {
                off = 0f; w = 0f;
                int n = st.Count; if (n == 0) return false;
                // the pick fades in and out over 3 m at its ends (the fit, or nothing, beyond)
                if (s < st[0].x - 3f || s > st[n - 1].x + 3f) return false;
                w = s < st[0].x ? 1f - (st[0].x - s) / 3f : s > st[n - 1].x ? 1f - (s - st[n - 1].x) / 3f : 1f;
                if (s <= st[0].x) { off = st[0].y; return true; }
                if (s >= st[n - 1].x) { off = st[n - 1].y; return true; }
                int i = 0; while (i + 2 < n && st[i + 1].x < s) i++;
                float x0 = st[i].x, x1 = st[i + 1].x, h = Mathf.Max(1e-3f, x1 - x0), t = (s - x0) / h;
                float m0 = i > 0 ? (st[i + 1].y - st[i - 1].y) / Mathf.Max(1e-3f, st[i + 1].x - st[i - 1].x) : (st[i + 1].y - st[i].y) / h;
                float m1 = i + 2 < n ? (st[i + 2].y - st[i].y) / Mathf.Max(1e-3f, st[i + 2].x - st[i].x) : (st[i + 1].y - st[i].y) / h;
                float t2 = t * t, t3 = t2 * t;
                off = (2 * t3 - 3 * t2 + 1) * st[i].y + (t3 - 2 * t2 + t) * h * m0 + (-2 * t3 + 3 * t2) * st[i + 1].y + (t3 - t2) * h * m1;
                return true;
            }
        }

        public sealed class NoseM { public int a, b; public Vector2 capA, capB; public float r = 1.2f; public int kind; }
        public sealed class ReturnM { public int a, b; public float r; }
        public sealed class PavedM { public int a, b; public bool open, squareB; public float at; public List<Vector2> pts = new List<Vector2>(); }
        public sealed class IslandM { public List<Vector2> pts = new List<Vector2>(); public List<float> r = new List<float>(); public int kind = 1; public float kerb = 0.15f; }
        public sealed class JunctionM
        {
            public string name = ""; public List<int> nodes = new List<int>();
            public List<NoseM> noses = new List<NoseM>(); public List<ReturnM> returns = new List<ReturnM>(); public List<IslandM> islands = new List<IslandM>();
            public List<PavedM> paved = new List<PavedM>();
            public List<int> drop = new List<int>(); public List<(int a, int b)> join = new List<(int, int)>();
            public Dictionary<int, float> rows = new Dictionary<int, float>();   // per edge: its end row at least this far out
        }
        public sealed class Set
        {
            public string provider = "hand";
            public Dictionary<int, EdgeM> edges = new Dictionary<int, EdgeM>();
            public List<JunctionM> junctions = new List<JunctionM>();
            /// <summary>The junction measure that names any of these map nodes (null: the rules).</summary>
            public JunctionM For(ICollection<int> clusterNodes)
            {
                foreach (var j in junctions) foreach (int n in j.nodes) if (clusterNodes.Contains(n)) return j;
                return null;
            }
        }

        static Set current; static bool loaded;
        /// <summary>The provider in force: null = RULES. HAND when PSX_CITY_MEASURES names a readable file.</summary>
        public static Set Current
        {
            get
            {
                if (loaded) return current;
                loaded = true; current = null;
                string path = System.Environment.GetEnvironmentVariable("PSX_CITY_MEASURES");   // (keyed as the shipped ones: the old map's numbers)
                if (!string.IsNullOrEmpty(path) && System.IO.File.Exists(path))
                {
                    current = Parse(System.IO.File.ReadAllText(path));
                    Debug.Log($"[JunctionMeasures] provider {current.provider}: {current.edges.Count} edges, {current.junctions.Count} junctions from {path}");
                }
                if (current == null)
                {
                    // (11-27, the owner's ruling: measured numbers may ship as data) no file named: the measures that
                    // ship with the game, Resources/charlotte_measures.bytes (in the tile bake's fingerprint as city data)
                    var ta = Resources.Load<TextAsset>("charlotte_measures");
                    if (ta != null && ta.bytes != null && ta.bytes.Length > 0)
                    {
                        current = Parse(System.Text.Encoding.UTF8.GetString(ta.bytes));
                        Debug.Log($"[JunctionMeasures] provider {current.provider}: {current.edges.Count} edges, {current.junctions.Count} junctions from Resources/charlotte_measures");
                    }
                }
                if (current != null && mapFor != null && mapFor.baseHash != 0u) OntoPieces(current, mapFor);
                return current;
            }
        }
        public static void Reset() { loaded = false; current = null; }

        /// <summary>(SIDE STREETS, 12-21) The map the measures are read for (CityMap.Parse says so before anything asks): on one
        /// with the ring, a measure taken along a road that is now cut goes to the pieces it lies on.</summary>
        static CityMap mapFor;
        public static void For(CityMap map) { if (!ReferenceEquals(map, mapFor)) { mapFor = map; Reset(); } }

        /// <summary>Measures keyed by the old map's edges and arcs, laid onto the grafted map's: each piece gets the stations on
        /// it, and one at its cut end where the measure runs across the cut (held there: the next piece carries it on); an arm
        /// named at a junction becomes the piece that touches that junction.</summary>
        static void OntoPieces(Set set, CityMap map)
        {
            foreach (int b in new List<int>(set.edges.Keys))
            {
                var pieces = map.PiecesOfBase(b); if (pieces == null) continue;
                var m = set.edges[b]; set.edges.Remove(b);
                float lo = float.MaxValue, hi = float.MinValue;
                foreach (var st in m.st) { lo = Mathf.Min(lo, st.s); hi = Mathf.Max(hi, st.s); }
                foreach (int pe in pieces)
                {
                    float s0 = map.edges[pe].baseS0, s1 = s0 + map.edges[pe].length;
                    var q = new EdgeM { edge = pe, blend = m.blend, shift = m.shift, lanes = m.lanes, kindL = m.kindL, kindR = m.kindR, shoulderL = m.shoulderL, shoulderR = m.shoulderR,
                                        holdA = pe == pieces[0] && m.holdA, holdB = pe == pieces[pieces.Length - 1] && m.holdB };
                    // a side's break: before this piece the side is beyond it all along (kerb), after it not reached
                    if (!float.IsNaN(m.untilL)) { if (m.untilL <= s0) { q.kindL = 0; q.shoulderL = 0f; } else if (m.untilL < s1) q.untilL = m.untilL - s0; }
                    if (!float.IsNaN(m.untilR)) { if (m.untilR <= s0) { q.kindR = 0; q.shoulderR = 0f; } else if (m.untilR < s1) q.untilR = m.untilR - s0; }
                    void Cut(float at, float here, bool aEnd)
                    {
                        if (at <= lo + 0.5f || at >= hi - 0.5f) return;
                        var st = new Station { s = here };
                        if (Side(m, true, at, out float vl, out float l0, out float l1) && at >= l0 && at <= l1) st.left = vl;
                        if (Side(m, false, at, out float vr, out float r0, out float r1) && at >= r0 && at <= r1) st.right = vr;
                        if (float.IsNaN(st.left) && float.IsNaN(st.right)) return;
                        q.st.Add(st); if (aEnd) q.holdA = true; else q.holdB = true;
                    }
                    if (pe != pieces[0]) Cut(s0, 0f, true);
                    foreach (var st in m.st) if (st.s > s0 + 0.01f && st.s < s1 - 0.01f || (pe == pieces[0] && st.s <= s0 + 0.01f) || (pe == pieces[pieces.Length - 1] && st.s >= s1 - 0.01f)) q.st.Add(new Station { s = st.s - s0, left = st.left, right = st.right });
                    if (pe != pieces[pieces.Length - 1]) Cut(s1, s1 - s0, false);
                    foreach (var l in m.lines)
                    {
                        var ql = new LineM { index = l.index, kind = l.kind, paintOnly = l.paintOnly, hatch = l.hatch };
                        foreach (var p in l.st) if (p.x >= s0 && p.x <= s1) ql.st.Add(new Vector2(p.x - s0, p.y));
                        if (ql.st.Count > 0) q.lines.Add(ql);
                    }
                    foreach (var a in m.arrows) if (a.x >= s0 && a.x <= s1) q.arrows.Add(new Vector3(a.x - s0, a.y, a.z));
                    if (!float.IsNaN(m.stop) && m.stop >= s0 && m.stop <= s1) q.stop = m.stop - s0;
                    if (q.st.Count > 0 || q.lines.Count > 0 || q.arrows.Count > 0 || !float.IsNaN(q.stop)) set.edges[pe] = q;
                }
            }
            foreach (var j in set.junctions)
            {
                int Arm(int e) { if (map.PiecesOfBase(e) == null) return e; foreach (int n in j.nodes) { int k = map.ArmOfBase(e, n); if (k >= 0) return k; } return e; }
                foreach (var x in j.noses) { x.a = Arm(x.a); x.b = Arm(x.b); }
                foreach (var x in j.returns) { x.a = Arm(x.a); x.b = Arm(x.b); }
                foreach (var x in j.paved) { x.a = Arm(x.a); x.b = Arm(x.b); }
                for (int i = 0; i < j.drop.Count; i++) j.drop[i] = Arm(j.drop[i]);
                foreach (int e in new List<int>(j.rows.Keys)) { int k = Arm(e); if (k != e) { j.rows[k] = j.rows[e]; j.rows.Remove(e); } }
            }
        }

        /// <summary>A measures file's content as 8 hex digits (FNV-1a), "none" when it cannot be read: the tile bake's
        /// signature carries it (CityTileCache.Settings).</summary>
        public static string ContentTag(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !System.IO.File.Exists(path)) return "none";
                uint h = 2166136261u;
                foreach (byte b in System.IO.File.ReadAllBytes(path)) { h ^= b; h *= 16777619u; }
                return h.ToString("x8");
            }
            catch (System.Exception) { return "none"; }
        }

        /// <summary>The text form (one item a line, '#' comments):
        ///   provider hand|survey
        ///   edge ID [blend M] [hold a|b|ab] [shift M] [lanes N] [left kerb|shoulder M|paint M|line] [right kerb|shoulder M|line]
        ///           [leftuntil S] [rightuntil S]
        ///                                               then lines:  s STATION LEFT RIGHT   ('-' = no measure on that side)
        ///                                                            line INDEX broken|solid|yellow2|yellow|edge|none [paint] [hatch]
        ///                                                            p STATION OFFSET   (rows of the line above)
        ///                                                            arrow STATION OFFSET left|right
        ///                                                            stop STATION
        ///   junction NAME nodes N N ...  then lines:  nose A B X1 Z1 X2 Z2 r M kind grass|concrete
        ///                                             return A B r M
        ///                                             island kind concrete|grass kerb M pts X,Z,R X,Z,R ...
        ///                                             paved A B open at M [onb] | paved A B pts X,Z X,Z ... (a corner paved up to a line;
        ///                                                 onb: the cut stands square across B at M along B - a merge's host)
        ///                                             row EDGE M (the edge's end row at least M out)
        ///                                             drop EDGE      join N N</summary>
        public static Set Parse(string text)
        {
            var inv = CultureInfo.InvariantCulture;
            var set = new Set(); EdgeM e = null; JunctionM j = null; LineM ln = null;
            float F(string v) => float.Parse(v, inv);
            int Kind(string v) => v == "concrete" ? 1 : v == "painted" ? 2 : 0;
            foreach (var raw in text.Split('\n'))
            {
                string line = raw; int hash = line.IndexOf('#'); if (hash >= 0) line = line.Substring(0, hash);
                var t = line.Trim().Split(new[] { ' ', '\t' }, System.StringSplitOptions.RemoveEmptyEntries);
                if (t.Length == 0) continue;
                switch (t[0])
                {
                    case "provider": set.provider = t[1]; break;
                    case "edge":
                        e = new EdgeM { edge = int.Parse(t[1], inv) }; j = null;
                        ln = null;
                        for (int i = 2; i + 1 < t.Length; i += 2)
                        {
                            if (t[i] == "blend") e.blend = F(t[i + 1]);
                            else if (t[i] == "hold") { e.holdA = t[i + 1].Contains("a"); e.holdB = t[i + 1].Contains("b"); }
                            else if (t[i] == "shift") e.shift = F(t[i + 1]);
                            else if (t[i] == "lanes") e.lanes = int.Parse(t[i + 1], inv);
                            else if (t[i] == "leftuntil") e.untilL = F(t[i + 1]);
                            else if (t[i] == "rightuntil") e.untilR = F(t[i + 1]);
                            else if (t[i] == "left" || t[i] == "right")
                            {
                                // left|right kerb | shoulder M | paint M | line
                                byte kd = t[i + 1] == "shoulder" ? (byte)1 : t[i + 1] == "paint" ? (byte)2 : t[i + 1] == "line" ? (byte)3 : (byte)0;
                                float sw = 0f; bool took = false;
                                if ((kd == 1 || kd == 2) && i + 2 < t.Length && float.TryParse(t[i + 2], NumberStyles.Float, inv, out float swv)) { sw = swv; took = true; }
                                if (t[i] == "left") { e.kindL = kd; e.shoulderL = sw; } else { e.kindR = kd; e.shoulderR = sw; }
                                if (took) i++;
                            }
                        }
                        set.edges[e.edge] = e; break;
                    case "line":
                        // line INDEX broken|solid|yellow2|yellow|edge|none [paint]
                        if (e == null) break;
                        ln = new LineM { index = int.Parse(t[1], inv), kind = t[2] == "solid" ? LkSolid : t[2] == "yellow2" ? LkYellow2 : t[2] == "yellow" ? LkYellow : t[2] == "edge" ? LkEdge : t[2] == "none" ? LkNone : LkBroken,
                                         paintOnly = t.Length > 3 && t[3] == "paint", hatch = System.Array.IndexOf(t, "hatch") >= 3 };
                        e.lines.Add(ln); break;
                    case "p":
                        if (ln != null) ln.st.Add(new Vector2(F(t[1]), F(t[2])));
                        break;
                    case "stop": if (e != null) e.stop = F(t[1]); break;
                    case "arrow":
                        // arrow STATION OFFSET left|right
                        if (e != null) e.arrows.Add(new Vector3(F(t[1]), F(t[2]), t.Length > 3 && t[3] == "right" ? 1f : -1f));
                        break;
                    case "s":
                        if (e == null) break;
                        e.st.Add(new Station { s = F(t[1]), left = t[2] == "-" ? float.NaN : F(t[2]), right = t[3] == "-" ? float.NaN : F(t[3]) }); break;
                    case "junction":
                        j = new JunctionM { name = t[1] }; e = null;
                        for (int i = 3; i < t.Length; i++) j.nodes.Add(int.Parse(t[i], inv));
                        set.junctions.Add(j); break;
                    case "nose":
                        if (j == null) break;
                        { var ns = new NoseM { a = int.Parse(t[1], inv), b = int.Parse(t[2], inv), capA = new Vector2(F(t[3]), F(t[4])), capB = new Vector2(F(t[5]), F(t[6])) };
                          for (int i = 7; i + 1 < t.Length; i += 2) { if (t[i] == "r") ns.r = F(t[i + 1]); else if (t[i] == "kind") ns.kind = Kind(t[i + 1]); }
                          j.noses.Add(ns); }
                        break;
                    case "return":
                        if (j == null) break;
                        { var rt = new ReturnM { a = int.Parse(t[1], inv), b = int.Parse(t[2], inv) };
                          for (int i = 3; i + 1 < t.Length; i += 2) if (t[i] == "r") rt.r = F(t[i + 1]);
                          j.returns.Add(rt); }
                        break;
                    case "island":
                        if (j == null) break;
                        { var im = new IslandM(); int i = 1;
                          for (; i + 1 < t.Length && t[i] != "pts"; i += 2) { if (t[i] == "kind") im.kind = Kind(t[i + 1]); else if (t[i] == "kerb") im.kerb = F(t[i + 1]); }
                          for (i++; i < t.Length; i++) { var c = t[i].Split(','); im.pts.Add(new Vector2(F(c[0]), F(c[1]))); im.r.Add(c.Length > 2 ? F(c[2]) : 0.5f); }
                          if (im.pts.Count >= 3) j.islands.Add(im); }
                        break;
                    case "paved":
                        // paved A B open at M   |   paved A B pts X,Z X,Z ...
                        if (j == null) break;
                        { var pv = new PavedM { a = int.Parse(t[1], inv), b = int.Parse(t[2], inv) }; int i = 3;
                          for (; i < t.Length && t[i] != "pts"; i++) { if (t[i] == "open") pv.open = true; else if (t[i] == "onb") pv.squareB = true; else if (t[i] == "at" && i + 1 < t.Length) { pv.at = F(t[i + 1]); i++; } }
                          for (i++; i < t.Length; i++) { var c = t[i].Split(','); pv.pts.Add(new Vector2(F(c[0]), F(c[1]))); }
                          j.paved.Add(pv); }
                        break;
                    case "row": if (j != null) j.rows[int.Parse(t[1], inv)] = F(t[2]); break;
                    case "drop": if (j != null) j.drop.Add(int.Parse(t[1], inv)); break;
                    case "join": if (j != null) j.join.Add((int.Parse(t[1], inv), int.Parse(t[2], inv))); break;
                }
            }
            foreach (var em in set.edges.Values) { em.st.Sort((p, q) => p.s.CompareTo(q.s)); foreach (var l in em.lines) l.st.Sort((p, q) => p.x.CompareTo(q.x)); }
            return set;
        }

        /// <summary>The measure of one side at an edge station: Catmull-Rom through the stations that carry that side
        /// (held beyond the ends). False when the side has no station.</summary>
        static bool Side(EdgeM m, bool left, float s, out float v, out float sMin, out float sMax)
        {
            v = 0f; sMin = sMax = 0f;
            var xs = new List<float>(); var ys = new List<float>();
            float brk = left ? m.untilL : m.untilR; bool hasBrk = !float.IsNaN(brk), beyond = hasBrk && s > brk;
            foreach (var st in m.st) { float y = left ? st.left : st.right; if (!float.IsNaN(y) && (!hasBrk || (st.s > brk) == beyond)) { xs.Add(st.s); ys.Add(y); } }
            int n = xs.Count; if (n == 0) return false;
            sMin = xs[0]; sMax = xs[n - 1];
            if (s <= xs[0]) { v = ys[0]; return true; }
            if (s >= xs[n - 1]) { v = ys[n - 1]; return true; }
            int i = 0; while (i + 2 < n && xs[i + 1] < s) i++;
            float x0 = xs[i], x1 = xs[i + 1], t = (s - x0) / Mathf.Max(x1 - x0, 1e-4f);
            // slopes: the neighbours' secant (zero at the ends: the measure is held beyond them)
            float m0 = i > 0 ? (ys[i + 1] - ys[i - 1]) / Mathf.Max(xs[i + 1] - xs[i - 1], 1e-4f) : 0f;
            float m1 = i + 2 < n ? (ys[i + 2] - ys[i]) / Mathf.Max(xs[i + 2] - xs[i], 1e-4f) : 0f;
            float h = x1 - x0, t2 = t * t, t3 = t2 * t;
            v = (2 * t3 - 3 * t2 + 1) * ys[i] + (t3 - 2 * t2 + t) * h * m0 + (-2 * t3 + 3 * t2) * ys[i + 1] + (t3 - t2) * h * m1;
            return true;
        }

        /// <summary>One side of an edge's measure at station s as the line model takes it: the offset and its weight
        /// (1 on the measured stations and toward a held end; easing to 0, the rule, over 'blend' beyond the others).</summary>
        public static bool SideAt(EdgeM m, bool left, float s, out float off, out float w, float edgeLength = float.MaxValue)
        {
            w = 0f;
            if (!Side(m, left, s, out off, out float sMin, out float sMax)) return false;
            // the blend ends half a metre before the edge does (the next edge is the rule's)
            if (s < sMin) w = m.holdA ? 1f : 1f - Mathf.SmoothStep(0f, 1f, (sMin - s) / Mathf.Max(1f, Mathf.Min(m.blend, sMin - 0.5f)));
            else if (s > sMax) w = m.holdB ? 1f : 1f - Mathf.SmoothStep(0f, 1f, (s - sMax) / Mathf.Max(1f, Mathf.Min(m.blend, edgeLength - 0.5f - sMax)));
            else w = 1f;
            return true;
        }

        /// <summary>(round 2) The kind of a side at a station: the measure's, or kerb beyond the side's break.</summary>
        public static byte KindAt(EdgeM m, bool left, float s)
        {
            float brk = left ? m.untilL : m.untilR;
            if (!float.IsNaN(brk) && s > brk) return 0;
            return left ? m.kindL : m.kindR;
        }

        /// <summary>An arm's borders from an edge measure. The arm is sampled every JunctionOutline.Step out from the
        /// junction; 'fwd' = it leaves from the edge's a end. The measure is held from its nearest station in to the
        /// junction and blended back to the border given (the rule's) over m.blend beyond its farthest station; the
        /// arm's measEnd is where that blend ends (its row lies at or beyond it).</summary>
        public static void ApplyToArm(JunctionOutline.Arm arm, bool fwd, float edgeLength, EdgeM m, bool rowsWait = true)
        {
            if (m == null || m.st.Count == 0) return;
            float step = JunctionOutline.Step; int n = arm.C.Count;
            float armLen = (n - 1) * step;
            for (int side = 0; side < 2; side++)
            {
                bool edgeLeft = side == 0;
                if (!Side(m, edgeLeft, 0f, out _, out float sMin, out float sMax)) continue;
                // the measured stretch in arm distance (out from the junction)
                float dFar = fwd ? sMax : edgeLength - sMin;
                dFar = Mathf.Clamp(dFar, 0f, armLen);
                float blend = Mathf.Max(1f, Mathf.Min(m.blend, armLen - step - dFar));
                bool armLeft = fwd ? edgeLeft : !edgeLeft;
                var border = armLeft ? arm.L : arm.R;
                for (int k = 0; k < n; k++)
                {
                    float d = k * step, s = fwd ? d : edgeLength - d;
                    bool sideOk = Side(m, edgeLeft, s, out float off, out _, out _);
                    var t = (arm.C[Mathf.Min(k + 1, n - 1)] - arm.C[Mathf.Max(k - 1, 0)]).normalized;
                    var left = new Vector2(-t.y, t.x);
                    float sign = armLeft ? 1f : -1f;
                    float rule = Vector2.Dot(border[k] - arm.C[k], left) * sign;
                    float w = d <= dFar ? 1f : 1f - Mathf.SmoothStep(0f, 1f, (d - dFar) / blend);
                    float until = edgeLeft ? m.untilL : m.untilR;
                    if (!float.IsNaN(until) && s > until) w = sideOk ? 1f : 0f;
                    if (!sideOk) w = 0f;
                    border[k] = arm.C[k] + left * (sign * Mathf.Lerp(rule, off, w));
                }
                if (armLeft) arm.measL = true; else arm.measR = true;
                // rowsWait: the ribbon beyond the row is the RULE's, so the row waits for the blend's end; false when the
                // line model carries the measure (JunctionMeasures.FeedLineModel): the ribbon has the measured edges too
                if (rowsWait) arm.measEnd = Mathf.Max(arm.measEnd, Mathf.Min(dFar + blend, armLen - step));
            }
        }

        /// <summary>A junction's measures for the solver, about the cluster's origin.</summary>
        public static JunctionOutline.Measures ToSolver(Set set, JunctionM j, Vector2 origin)
        {
            var m = new JunctionOutline.Measures { provider = set != null ? set.provider : "rules" };
            if (j == null) return m;
            foreach (var ns in j.noses) m.noses.Add(new JunctionOutline.Nose { a = ns.a, b = ns.b, capA = ns.capA - origin, capB = ns.capB - origin, r = ns.r, kind = ns.kind });
            foreach (var rt in j.returns) m.returns.Add(new JunctionOutline.Return { a = rt.a, b = rt.b, r = rt.r });
            foreach (var pv in j.paved) { var q = new JunctionOutline.Paved { a = pv.a, b = pv.b, open = pv.open, at = pv.at, squareB = pv.squareB }; foreach (var p in pv.pts) q.pts.Add(p - origin); m.paved.Add(q); }
            foreach (var kv in j.rows) m.rows[kv.Key] = kv.Value;
            foreach (var im in j.islands)
            {
                var o = new JunctionOutline.Island { kind = im.kind, kerb = im.kerb };
                foreach (var p in im.pts) o.pts.Add(p - origin);
                o.r.AddRange(im.r);
                m.islands.Add(o);
            }
            return m;
        }
    }
}
