using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// (RAIL-1217, the owner's slides 20 to 26: tracks that stop in a field, a streetcar line "like the path of a drunk
    /// driver", tracks "going up into the sky") THE TRACK AS ONE NETWORK, with the level look (PSX_CITY_RAILGRADE, the
    /// default). Where the earlier rounds solved one way after the other and left out what did not fit, this solves every
    /// way at once and leaves nothing out:
    ///   1. JOINED (<see cref="NetJoin"/>): two open ends in line across a gap are one track; a disused or removed way of the
    ///      map that links drawn track is drawn; the map's rail tunnels (under a building, a deck) are drawn.
    ///   2. THE STREETCAR LIES IN ITS LANE (<see cref="NetLanes"/>): each track takes the lane of the road AS DRAWN (the line
    ///      model's lanes, the ones the traffic drives) nearest the map's line, one lane for a whole block, and follows that
    ///      lane's centre; a change of lane is a long taper through the junction.
    ///   3. ONE SOLVE OF THE HEIGHTS (<see cref="NetHeights"/>) over the graph of all stations (along the ways, through the
    ///      switches, across to the track beside): at every road crossed at grade the rail is at the road; over every road under
    ///      a rail bridge it is at least <see cref="RoomM"/> over the road; under every deck it keeps its room; the grade's limit
    ///      carries each of those out along the track as far as it needs; between them the line follows the ground, rather a low
    ///      bank than a cut; then long vertical curves.
    ///   4. STATES: a bed, a crossing, a street's lane, or a rail bridge's deck (<see cref="StBridge"/>). No station is left out.
    /// The map, its roads and the shared ground only: the same in every tile. Solved once, about as long as the old solve.
    /// </summary>
    public static partial class CityRail
    {
        public const byte StBridge = 4;
        /// <summary>The room under a rail bridge (a through girder: the floor is thin), the floor's depth under the bed's top.</summary>
        public const float RoomM = 4.1f, FloorD = 0.75f;
        /// <summary>How far over the road the top of rail stands on a bridge.</summary>
        public const float OverM = RoomM + FloorD + TorOverBed;
        public const float GapJoinM = 45f, ThruM = 16f, DeckGapM = 40f, XingLevelM = 9f, CutShareM = 0.9f, DeepM = 1.8f, UnderM = 4.4f;

        static bool netSolved;
        static int baseWays;
        public static readonly List<string> NetLog = new List<string>();

        // ---- the ways as the map has them, put back before every solve -----------------------------------------
        static void SetLine(Way w, List<Vector2> pts)
        {
            var o = new List<Vector2>(pts.Count);
            foreach (var q in pts) if (o.Count == 0 || (o[o.Count - 1] - q).sqrMagnitude >= 0.0004f) o.Add(q);
            if (o.Count < 2) return;
            w.pts = o.ToArray(); w.s = new float[o.Count]; w.min = w.max = o[0];
            for (int i = 1; i < o.Count; i++)
            {
                w.s[i] = w.s[i - 1] + Vector2.Distance(o[i - 1], o[i]);
                w.min = Vector2.Min(w.min, o[i]); w.max = Vector2.Max(w.max, o[i]);
            }
            w.length = w.s[o.Count - 1];
        }

        static void NetRestore()
        {
            if (ways == null) return;
            if (baseWays > 0 && ways.Length > baseWays) System.Array.Resize(ref ways, baseWays);
            baseWays = ways.Length;
            foreach (var w in ways)
            {
                w.solved = false; w.extra = false; w.tunnel = w.mapTunnel; w.open0 = w.openN = 0; w.laneE = null; w.laneS = null; w.thru = null;
                if (w.raw != null && w.pts != w.raw) SetLine(w, new List<Vector2>(w.raw));
            }
            allGrid = null; netSolved = false;
        }

        // ---- 1. joined --------------------------------------------------------------------------------------
        class SegGrid
        {
            const float C = 16f;
            readonly Dictionary<long, List<(Way w, int i)>> g = new Dictionary<long, List<(Way w, int i)>>();
            static long K(int x, int z) => ((long)x << 32) ^ (uint)z;
            public void Add(Way w)
            {
                for (int i = 0; i + 1 < w.pts.Length; i++)
                {
                    Vector2 a = w.pts[i], b = w.pts[i + 1];
                    for (int x = Mathf.FloorToInt(Mathf.Min(a.x, b.x) / C); x <= Mathf.FloorToInt(Mathf.Max(a.x, b.x) / C); x++)
                        for (int z = Mathf.FloorToInt(Mathf.Min(a.y, b.y) / C); z <= Mathf.FloorToInt(Mathf.Max(a.y, b.y) / C); z++)
                        {
                            if (!g.TryGetValue(K(x, z), out var l)) g[K(x, z)] = l = new List<(Way, int)>(4);
                            l.Add((w, i));
                        }
                }
            }
            /// <summary>Every way within r of p (not self), its nearest arc position.</summary>
            public void Near(Vector2 p, float r, Way self, List<(Way w, float s, float d)> into)
            {
                into.Clear();
                for (int x = Mathf.FloorToInt((p.x - r) / C); x <= Mathf.FloorToInt((p.x + r) / C); x++)
                    for (int z = Mathf.FloorToInt((p.y - r) / C); z <= Mathf.FloorToInt((p.y + r) / C); z++)
                    {
                        if (!g.TryGetValue(K(x, z), out var l)) continue;
                        foreach (var (w, i) in l)
                        {
                            if (w == self) continue;
                            Vector2 a = w.pts[i], e = w.pts[i + 1] - a;
                            float t = Mathf.Clamp01(Vector2.Dot(p - a, e) / Mathf.Max(1e-8f, e.sqrMagnitude));
                            float d = (a + e * t - p).magnitude;
                            if (d > r) continue;
                            float s = Mathf.Lerp(w.s[i], w.s[i + 1], t);
                            int k = into.FindIndex(q => q.w == w);
                            if (k < 0) into.Add((w, s, d)); else if (d < into[k].d) into[k] = (w, s, d);
                        }
                    }
            }
        }

        static Vector2 EndP(Way w, int end) => end == 0 ? w.pts[0] : w.pts[w.pts.Length - 1];
        static Vector2 EndDir(Way w, int end)
        {
            // the way's heading out of its end, over its last 6 m
            float s = end == 0 ? Mathf.Min(6f, w.length) : Mathf.Max(0f, w.length - 6f);
            var d = EndP(w, end) - PointAt(w, s, out _);
            return d.sqrMagnitude > 1e-6f ? d.normalized : Vector2.right;
        }

        static void NetJoin()
        {
            NetLog.Clear();
            foreach (var w in ways) w.tunnel = false;   // the map's rail tunnels (under a building, a deck) are track
            var near = new List<(Way w, float s, float d)>();
            var drawn = new SegGrid(); var rest = new SegGrid();
            foreach (var w in ways) if (w.Drawn) drawn.Add(w); else rest.Add(w);
            var open = new List<(Way w, int end)>();
            foreach (var w in ways)
            {
                if (!w.Drawn) continue;
                for (int e = 0; e < 2; e++) { drawn.Near(EndP(w, e), 1.5f, w, near); if (near.Count == 0) open.Add((w, e)); }
            }
            // (a) a way the map has as disused, removed or not yet open, linking drawn track at two places or more: the piece between them
            var touch = new Dictionary<Way, (float lo, float hi, int n)>();
            void Touch(Way w, float s) { touch[w] = touch.TryGetValue(w, out var t) ? (Mathf.Min(t.lo, s), Mathf.Max(t.hi, s), t.n + 1) : (s, s, 1); }
            foreach (var (w, e) in open) { rest.Near(EndP(w, e), 2f, w, near); foreach (var q in near) Touch(q.w, q.s); }
            foreach (var w in ways)
            {
                if (w.Drawn) continue;
                for (int e = 0; e < 2; e++) { drawn.Near(EndP(w, e), 2f, w, near); if (near.Count > 0) Touch(w, e == 0 ? 0f : w.length); }
            }
            int linked = 0; float linkedM = 0f;
            foreach (var kv in touch)
            {
                var w = kv.Key; var t = kv.Value;
                if (t.n < 2 || t.hi - t.lo < 2f) continue;
                var pts = new List<Vector2> { PointAt(w, t.lo, out _) };
                for (int i = 0; i < w.pts.Length; i++) if (w.s[i] > t.lo + 0.05f && w.s[i] < t.hi - 0.05f) pts.Add(w.pts[i]);
                pts.Add(PointAt(w, t.hi, out _));
                SetLine(w, pts); w.extra = true; linked++; linkedM += w.length;
                NetLog.Add(string.Format(CultureInfo.InvariantCulture, "LINK w{0} {1} {2:0} m ({3:0}, {4:0}) - ({5:0}, {6:0})", w.id, KindName(w.kind), w.length, w.pts[0].x, w.pts[0].y, pts[pts.Count - 1].x, pts[pts.Count - 1].y));
                drawn.Add(w);
            }
            // (b) two open ends in line with each other, or an end that stops just short of another track: one track
            open.RemoveAll(o => { drawn.Near(EndP(o.w, o.end), 1.5f, o.w, near); return near.Count > 0; });
            var add = new List<Way>(); var used = new bool[open.Count];
            void Gap(Way a, int ea, Vector2 q, Vector2 outOfQ)
            {
                Vector2 p = EndP(a, ea), dp = EndDir(a, ea); float L = Vector2.Distance(p, q);
                var pts = new List<Vector2>(); int n = Mathf.Max(2, Mathf.CeilToInt(L));
                for (int k = 0; k <= n; k++)
                {
                    float t = k / (float)n, t2 = t * t, t3 = t2 * t;
                    pts.Add(p * (2f * t3 - 3f * t2 + 1f) + dp * (L * (t3 - 2f * t2 + t)) + q * (3f * t2 - 2f * t3) + outOfQ * (L * (t3 - t2)));
                }
                var w = new Way { id = 9000000000L + add.Count, kind = a.kind, service = a.service, layer = a.layer, extra = true };
                SetLine(w, pts); w.raw = w.pts;
                if (w.pts != null && w.length >= 0.5f) { add.Add(w); NetLog.Add(string.Format(CultureInfo.InvariantCulture, "GAP {0:0.0} m closed at ({1:0}, {2:0}) w{3}", L, p.x, p.y, a.id)); }
            }
            for (int i = 0; i < open.Count; i++)
            {
                if (used[i]) continue;
                var (a, ea) = open[i]; Vector2 p = EndP(a, ea), d = EndDir(a, ea);
                int best = -1; float bd = GapJoinM;
                for (int j = 0; j < open.Count; j++)
                {
                    if (j == i || used[j] || open[j].w == a) continue;
                    var (b, eb) = open[j]; Vector2 v = EndP(b, eb) - p; float L = v.magnitude;
                    if (L >= bd || L < 0.5f || Vector2.Dot(d, EndDir(b, eb)) > -0.8f) continue;
                    if (Vector2.Dot(v / L, d) < (L < 6f ? 0.7f : 0.9f)) continue;
                    bd = L; best = j;
                }
                if (best >= 0) { used[i] = used[best] = true; Gap(a, ea, EndP(open[best].w, open[best].end), -EndDir(open[best].w, open[best].end)); continue; }
                // just short of another track (a switch's point)
                drawn.Near(p + d * 5f, 5f, a, near);
                foreach (var q in near)
                {
                    var at = PointAt(q.w, q.s, out var qd); var v = at - p; float L = v.magnitude;
                    if (L < 0.5f || L > 10f || Vector2.Dot(v / L, d) < 0.85f || Mathf.Abs(Vector2.Dot(qd, d)) < 0.85f) continue;
                    used[i] = true; Gap(a, ea, at, Vector2.Dot(qd, d) > 0f ? qd : -qd); break;
                }
            }
            if (add.Count > 0) { int n0 = ways.Length; System.Array.Resize(ref ways, n0 + add.Count); for (int k = 0; k < add.Count; k++) ways[n0 + k] = add[k]; }
            NetLog.Add(string.Format(CultureInfo.InvariantCulture, "JOINED: {0} ways of removed or closed track linking drawn track ({1:0} m), {2} gaps closed", linked, linkedM, add.Count));
        }

        // ---- 2. the streetcar in its lane --------------------------------------------------------------------
        static readonly List<float> laneL = new List<float>(8);
        /// <summary>The lanes of a road at s as drawn: their centres, offsets left of a->b.</summary>
        static void LanesAt(CityMap.Edge e, float s, List<float> into)
        {
            if (JunctionMeasures.LaneCentres(e, s, into, out _, out _)) return;
            into.Clear();
            LineModel.ExtentsBefore(e, s, out float eM, out float eP);
            int n = Mathf.Max(1, e.lanes);
            float lw = Mathf.Max(2.6f, (eP + eM - e.shl - e.shr) / n), c = LineModel.LaneCentre(e, s);
            for (int k = 0; k < n; k++) into.Add(c + (k - 0.5f * (n - 1)) * lw);
        }
        static Vector2 LeftOf(CityMap.Edge e, float s)
        {
            if (LineModel.RefugeNormal(e, s, out var nL)) return nL;
            var t = e.TangentAt(Mathf.Max(0f, s - 0.01f)) + e.TangentAt(Mathf.Min(e.length, s + 0.01f));
            t = t.sqrMagnitude > 1e-8f ? t.normalized : e.TangentAt(s);
            return new Vector2(-t.y, t.x);
        }

        struct LaneC { public int e, k; public float s, cost; public Vector2 p; public bool firm; }

        static void NetLanes(CityMap map, CityMeshes.Trims trims)
        {
            // the streetcar's ways in chains, each end to end with the one it runs straight on into
            var tram = new List<Way>(); foreach (var w in ways) if (w.Drawn && w.kind == KTram) tram.Add(w);
            if (tram.Count == 0) return;
            (Way, int) Next(Way w, int end)
            {
                Way best = null; int be = 0; float bd = 0.6f; Vector2 q = EndP(w, end), d = EndDir(w, end);
                foreach (var o in tram)
                    for (int e = 0; e < 2; e++)
                    {
                        if (o == w || (EndP(o, e) - q).sqrMagnitude > 2.25f) continue;
                        float dt = -Vector2.Dot(d, EndDir(o, e));
                        if (dt > bd) { bd = dt; best = o; be = e; }
                    }
                return (best, be);
            }
            tramRaw = new SegGrid(); tramOf.Clear();
            foreach (var w in tram) { var c = new Way { id = w.id, kind = KTram }; SetLine(c, new List<Vector2>(w.pts)); tramRaw.Add(c); tramOf[c] = w; }
            var done = new HashSet<Way>();
            tram.Sort((x, y) => x.length != y.length ? y.length.CompareTo(x.length) : x.id.CompareTo(y.id));
            var laid = new List<(Vector2 raw, Vector2 d)>();   // every laid sample's shift: a branch starts at its host's
            foreach (var w0 in tram)
            {
                if (done.Contains(w0)) continue;
                var chain = new List<(Way w, bool rev)> { (w0, false) }; done.Add(w0);
                for (int dir = 0; dir < 2; dir++)
                    for (int guard = 0; guard < 64; guard++)
                    {
                        var (cw, rev) = dir == 0 ? chain[chain.Count - 1] : chain[0];
                        int outEnd = dir == 0 ? (rev ? 0 : 1) : (rev ? 1 : 0);
                        var (o, oe) = Next(cw, outEnd);
                        if (o == null || done.Contains(o)) break;
                        var (bk, be) = Next(o, oe);
                        if (bk != cw || be != outEnd) break;   // it runs on into another one
                        done.Add(o);
                        if (dir == 0) chain.Add((o, oe == 1)); else chain.Insert(0, (o, oe == 0));
                    }
                LayChain(map, trims, chain, laid);
            }
        }

        static SegGrid tramRaw; static readonly Dictionary<Way, Way> tramOf = new Dictionary<Way, Way>();   // the streetcar's lines as the map has them
        static void LayChain(CityMap map, CityMeshes.Trims trims, List<(Way w, bool rev)> chain, List<(Vector2 raw, Vector2 d)> laid)
        {
            // samples about 2 m apart, each way's own first and last kept (two ways share the sample they meet at)
            var q = new List<Vector2>(); var from = new int[chain.Count]; var to = new int[chain.Count];
            for (int c = 0; c < chain.Count; c++)
            {
                var (w, rev) = chain[c]; int n = Mathf.Max(1, Mathf.RoundToInt(w.length / 2f));
                from[c] = c == 0 ? 0 : q.Count - 1;
                for (int i = c == 0 ? 0 : 1; i <= n; i++) q.Add(PointAt(w, w.length * (rev ? n - i : i) / n, out _));
                to[c] = q.Count - 1;
            }
            int N = q.Count;
            var cand = new List<LaneC>[N]; var segs2 = new HashSet<int>();
            var back = new int[N][]; var score = new float[N][]; var beside = new List<(Way w, float s, float d)>(); var mine = new HashSet<Way>(); foreach (var (w, _) in chain) mine.Add(w);
            for (int i = 0; i < N; i++)
            {
                var l = new List<LaneC>(8);
                var p = q[i]; Vector2 dir = (q[Mathf.Min(N - 1, i + 2)] - q[Mathf.Max(0, i - 2)]).normalized;
                segs2.Clear(); map.EdgeSegsInRect(p - Vector2.one * 16f, p + Vector2.one * 16f, segs2);
                var bestOf = new Dictionary<int, (float d2, float s)>();
                foreach (int pk in segs2)
                {
                    int ei = pk >> 12, si = pk & 0xFFF; var e = map.edges[ei];
                    if (si + 1 >= e.pts.Length || e.tunnel || e.a == e.b) continue;
                    Vector2 a = e.pts[si], d = e.pts[si + 1] - a; float L2 = d.sqrMagnitude;
                    if (L2 < 1e-6f) continue;
                    float tt = Vector2.Dot(p - a, d) / L2, t = Mathf.Clamp01(tt);
                    float d2 = (a + d * t - p).sqrMagnitude;
                    if (Mathf.Abs(Vector2.Dot(dir, d) / Mathf.Sqrt(L2)) < 0.8f) continue;   // a street it crosses
                    if ((si == 0 && tt < -0.5f / Mathf.Sqrt(L2)) || (si + 2 == e.pts.Length && tt > 1f + 0.5f / Mathf.Sqrt(L2))) continue;   // past the road's end
                    float s = e.s[si] + (e.s[si + 1] - e.s[si]) * t;
                    if (!bestOf.TryGetValue(ei, out var b) || d2 < b.d2) bestOf[ei] = (d2, s);
                }
                foreach (var kv in bestOf)
                {
                    var e = map.edges[kv.Key]; float s = kv.Value.s;
                    if (kv.Value.d2 > (e.HalfMax + 8f) * (e.HalfMax + 8f)) continue;
                    var left = LeftOf(e, s); var c0 = e.PointAt(s); float lat = Vector2.Dot(p - c0, left);
                    LanesAt(e, s, laneL);
                    float tA = trims.atA[kv.Key], tB = trims.atB[kv.Key];
                    bool firm = s >= tA && s <= e.length - tB;
                    // both rails on the pavement as drawn there, whatever the rule's lane is (a road whose lines are shifted, a narrowing)
                    LineModel.Extents(e, s, out float xM, out float xP); float inl = Mathf.Min(1.05f, 0.5f * (xM + xP));
                    for (int k = 0; k < laneL.Count; k++) laneL[k] = Mathf.Clamp(laneL[k], -xM + inl, xP - inl);
                    for (int k = 0; k < laneL.Count; k++)
                    {
                        float off = Mathf.Abs(laneL[k] - lat);
                        if (off > 8.5f) continue;
                        if (!e.oneway && (e.turnLane || e.lsCentre == 2) && laneL.Count > 2 && (laneL.Count & 1) == 1 && k == laneL.Count / 2) continue;   // never down the middle turn lane
                        l.Add(new LaneC { e = kv.Key, k = k, s = s, p = c0 + left * laneL[k], cost = 0.5f * Mathf.Min(off, 5f), firm = firm });
                    }
                }
                // THE OTHER TRACK OF THE PAIR runs beside this one: this one's lane leaves the other a lane on its side (two tracks never share one)
                tramRaw.Near(p, 7.5f, null, beside); Vector2 lft = new Vector2(-dir.y, dir.x);
                foreach (var b in beside)
                {
                    if (b.d < 2.2f || mine.Contains(tramOf[b.w])) continue;
                    var q2 = PointAt(b.w, b.s, out var bd2); if (Mathf.Abs(Vector2.Dot(bd2, dir)) < 0.94f) continue;
                    float sd = Vector2.Dot(q2 - p, lft) > 0f ? 1f : -1f;
                    for (int j = 0; j < l.Count; j++)
                    {
                        bool room = false; foreach (var o in l) if ((Vector2.Dot(o.p - l[j].p, lft)) * sd > 2.2f) { room = true; break; }
                        if (!room) { var c = l[j]; c.cost += 2f; l[j] = c; }
                    }
                    break;
                }
                l.Add(new LaneC { e = -1, k = -1, p = p, cost = l.Count > 0 ? 3.2f : 0f, firm = l.Count == 0 });   // its own ground
                cand[i] = l;
                score[i] = new float[l.Count]; back[i] = new int[l.Count];
                for (int j = 0; j < l.Count; j++)
                {
                    if (i == 0) { score[i][j] = l[j].cost; continue; }
                    float best = float.MaxValue; int bj = 0;
                    for (int m = 0; m < cand[i - 1].Count; m++)
                    {
                        var A = cand[i - 1][m]; var B = l[j]; float tr;
                        if (A.e == B.e) tr = A.k == B.k ? 0f : 60f;   // one lane for the whole block
                        else if (A.e < 0 || B.e < 0) tr = 8f;
                        else
                        {
                            var ea = map.edges[A.e]; var eb = map.edges[B.e];
                            bool meet = ea.a == eb.a || ea.a == eb.b || ea.b == eb.a || ea.b == eb.b;
                            float side = Mathf.Abs((B.p.x - A.p.x) * dir.y - (B.p.y - A.p.y) * dir.x);
                            tr = (meet ? 0.5f : 5f) + 4f * side;
                        }
                        float sc = score[i - 1][m] + tr;
                        if (sc < best) { best = sc; bj = m; }
                    }
                    score[i][j] = best + l[j].cost; back[i][j] = bj;
                }
            }
            var pick = new int[N];
            for (int j = 1; j < score[N - 1].Length; j++) if (score[N - 1][j] < score[N - 1][pick[N - 1]]) pick[N - 1] = j;
            for (int i = N - 1; i > 0; i--) pick[i - 1] = back[i][pick[i]];
            // where one road runs straight on into the next (a split, a median's opening) the lane is followed to 3 m of the node: only a
            // turn uses the junction's whole width
            for (int i = 0; i < N;)
            {
                int j = i; int ei = cand[i][pick[i]].e; while (j + 1 < N && cand[j + 1][pick[j + 1]].e == ei) j++;
                if (ei >= 0)
                {
                    var e = map.edges[ei]; bool fwd = cand[j][pick[j]].s >= cand[i][pick[i]].s;
                    for (int end = 0; end < 2; end++)
                    {
                        int k = end == 0 ? i - 1 : j + 1; if (k < 0 || k >= N) continue;
                        int eo = cand[k][pick[k]].e; if (eo < 0) continue;
                        var o = map.edges[eo]; bool atB = (end == 1) == fwd; int node = atB ? e.b : e.a;
                        if (o.a != node && o.b != node) continue;
                        Vector2 te = e.TangentAt(atB ? e.length : 0f) * (atB ? 1f : -1f), tn = o.TangentAt(o.a == node ? 0f : o.length) * (o.a == node ? 1f : -1f);
                        if (Vector2.Dot(te, tn) < 0.82f) continue;
                        for (int m = i; m <= j; m++) { var c = cand[m][pick[m]]; float dn = atB ? e.length - c.s : c.s; if (dn < e.length * 0.5f && dn >= 3f) { c.firm = true; cand[m][pick[m]] = c; } }
                    }
                }
                i = j + 1;
            }
            // the shift from the map's line to the lane where it is firm (outside the junctions); between two firm places it eases
            var D = new Vector2[N]; var firmAt = new bool[N];
            for (int i = 0; i < N; i++) { var c = cand[i][pick[i]]; if (c.firm) { firmAt[i] = true; D[i] = c.p - q[i]; } }
            for (int e = 0; e < 2; e++)
            {
                // an end on a track laid before (a switch): that track's shift there
                int i = e == 0 ? 0 : N - 1; float bd = 1.5f * 1.5f; int bk = -1;
                for (int k = 0; k < laid.Count; k++) { float d2 = (laid[k].raw - q[i]).sqrMagnitude; if (d2 < bd) { bd = d2; bk = k; } }
                if (bk < 0) continue;
                for (int k = 0; k < Mathf.Min(8, N); k++) firmAt[e == 0 ? k : N - 1 - k] = false;
                firmAt[i] = true; D[i] = laid[bk].d;
            }
            for (int i = 0; i < N;)
            {
                if (firmAt[i]) { i++; continue; }
                int j = i; while (j + 1 < N && !firmAt[j + 1]) j++;
                int a = i - 1, b = j + 1;
                for (int k = i; k <= j; k++)
                {
                    if (a < 0 && b >= N) D[k] = Vector2.zero;
                    else if (a < 0) D[k] = D[b];
                    else if (b >= N) D[k] = D[a];
                    else { float t = (k - a) / (float)(b - a); D[k] = Vector2.Lerp(D[a], D[b], t * t * (3f - 2f * t)); }
                }
                i = j + 1;
            }
            // smooth: the shift over 8 m, then the line itself over 4 m (the road's own line is a polyline)
            Vector2[] Sm(Vector2[] v, float sig)
            {
                int R = Mathf.CeilToInt(sig * 2.5f); var o = new Vector2[N];
                for (int i = 0; i < N; i++)
                {
                    int r = Mathf.Min(R, Mathf.Min(i, N - 1 - i)); Vector2 sum = Vector2.zero; float sw = 0f;
                    for (int k = -r; k <= r; k++) { float g = Mathf.Exp(-0.5f * (k / sig) * (k / sig)); sum += v[i + k] * g; sw += g; }
                    o[i] = sum / sw;
                }
                return o;
            }
            D = Sm(D, 4f);
            var P2 = new Vector2[N]; for (int i = 0; i < N; i++) P2[i] = q[i] + D[i];
            P2 = Sm(P2, 2f);
            for (int i = 0; i < N; i++) laid.Add((q[i], P2[i] - q[i]));
            for (int c = 0; c < chain.Count; c++)
            {
                var (w, rev) = chain[c]; var pts = new List<Vector2>();
                int n = to[c] - from[c]; w.laneE = new int[n + 1]; w.laneS = new float[n + 1];
                for (int i = 0; i <= n; i++)
                {
                    int k = rev ? to[c] - i : from[c] + i; var cd = cand[k][pick[k]];
                    pts.Add(P2[k]); w.laneE[i] = cd.e; w.laneS[i] = cd.s;
                }
                SetLine(w, pts);
            }
        }

        /// <summary>The road whose lane a streetcar's station lies in (the lane chosen for it; a bridge's deck too) and its height there.</summary>
        static bool LaneRoad(CityMap map, Way w, int i, out int edge, out float y)
        {
            edge = -1; y = 0f;
            if (w.laneE == null) return false;
            edge = w.laneE[Mathf.Clamp(Mathf.RoundToInt(i / (float)w.n * (w.laneE.Length - 1)), 0, w.laneE.Length - 1)];
            if (edge < 0) return false;
            var e = map.edges[edge]; var p = w.p[i]; float best = float.MaxValue, s = 0f;
            for (int k = 0; k + 1 < e.pts.Length; k++)
            {
                Vector2 a = e.pts[k], d = e.pts[k + 1] - a; float t = Mathf.Clamp01(Vector2.Dot(p - a, d) / Mathf.Max(1e-8f, d.sqrMagnitude));
                float d2 = (a + d * t - p).sqrMagnitude; if (d2 < best) { best = d2; s = Mathf.Lerp(e.s[k], e.s[k + 1], t); }
            }
            y = e.YAt(s);
            return true;
        }

        // ---- 3. one solve of the heights -----------------------------------------------------------------------
        static float[] nLo, nUp, nG, nGr, nY, nStep; static Way[] nW; static int[] nI, nExt, nWi; static List<int>[] nLinkOf; static bool[] nEq;
        static readonly List<(int a, int b, float d)> nLink = new List<(int a, int b, float d)>();   // switches, ends and the track beside

        static void NetSolve(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> bld)
        {
            if (map != null) { rMap = map; rTrims = trims; rBld = bld; }
            if (netSolved) return;
            NetRestore(); netSolved = true;
            NetJoin();
            NetLanes(map, trims);
            int total = 0;
            foreach (var w in ways)
            {
                NetStations(w); w.nb = -1;
                if (!w.Drawn) continue;
                w.nb = total; total += w.n + 1;
            }
            nLo = new float[total]; nUp = new float[total]; nG = new float[total]; nGr = new float[total]; nStep = new float[total]; nW = new Way[total]; nI = new int[total]; nExt = new int[total]; nEq = new bool[total];
            foreach (var w in ways) if (w.nb >= 0) for (int i = 0; i <= w.n; i++) { int v = w.nb + i; nW[v] = w; nI[v] = i; nStep[v] = w.length / w.n; nLo[v] = float.NegativeInfinity; nUp[v] = float.PositiveInfinity; nExt[v] = -1; }
            nWi = new int[total]; for (int wi = 0; wi < ways.Length; wi++) if (ways[wi].nb >= 0) for (int i = 0; i <= ways[wi].n; i++) nWi[ways[wi].nb + i] = wi;
            var clk = System.Diagnostics.Stopwatch.StartNew(); double t0 = 0; void Tick(string what) { double t = clk.Elapsed.TotalSeconds; NetLog.Add($"  {what}: {t - t0:0.0} s"); t0 = t; }
            NetLinks();
            nLinkOf = new List<int>[ways.Length];
            for (int li = 0; li < nLink.Count; li++) foreach (int v in new[] { nLink[li].a, nLink[li].b }) { int o = nWi[v]; (nLinkOf[o] ?? (nLinkOf[o] = new List<int>(8))).Add(li); }
            Tick("links");
            NetBounds(map, trims, bld); Tick("ground, roads and bounds");
            NetHeights(total); Tick("heights");
            NetStates(map, trims); Tick("states");
            nLo = nUp = nG = nGr = nY = nStep = null; nW = null; nI = nExt = nWi = null; nLinkOf = null; nEq = null; nLink.Clear();
        }

        static void NetStations(Way w)
        {
            w.solved = true; w.xings.Clear(); w.isBridge = false; w.bridgeFault = false; w.median = null;
            int n = Mathf.Max(1, Mathf.CeilToInt(w.length / StepM));
            w.n = n;
            w.p = new Vector2[n + 1]; w.nrm = new Vector2[n + 1]; w.g = new float[n + 1]; w.gl = new float[n + 1]; w.gr = new float[n + 1];
            w.tor = new float[n + 1]; w.roadY = new float[n + 1]; w.st = new byte[n + 1]; w.mouth = new bool[n + 1]; w.thru = new bool[n + 1]; w.past = new float[n + 1];
            for (int i = 0; i <= n; i++) { w.p[i] = PointAt(w, w.length * i / n, out _); w.roadY[i] = float.NaN; w.past[i] = float.MaxValue; w.st[i] = StNone; }
            for (int i = 0; i <= n; i++)
            {
                Vector2 d = i == 0 ? w.p[1] - w.p[0] : i == n ? w.p[n] - w.p[n - 1] : w.p[i + 1] - w.p[i - 1];
                d = d.sqrMagnitude > 1e-8f ? d.normalized : Vector2.right;
                w.nrm[i] = new Vector2(-d.y, d.x);
            }
        }

        static void NetLinks()
        {
            nLink.Clear();
            var grid = new Dictionary<long, List<int>>();
            for (int v = 0; v < nW.Length; v++)
            {
                var p = nW[v].p[nI[v]]; long k = TrackKey(Mathf.FloorToInt(p.x / TrackCell), Mathf.FloorToInt(p.y / TrackCell));
                if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<int>(8);
                l.Add(v);
            }
            var bestD = new Dictionary<Way, (int u, float d)>();
            for (int v = 0; v < nW.Length; v++)
            {
                var w = nW[v]; int i = nI[v]; var p = w.p[i]; bool end = i == 0 || i == w.n;
                bestD.Clear();
                int cx = Mathf.FloorToInt(p.x / TrackCell), cz = Mathf.FloorToInt(p.y / TrackCell);
                for (int dx = -1; dx <= 1; dx++)
                    for (int dz = -1; dz <= 1; dz++)
                        if (grid.TryGetValue(TrackKey(cx + dx, cz + dz), out var l))
                            foreach (int u in l)
                            {
                                if (nW[u] == w) continue;
                                float d = (nW[u].p[nI[u]] - p).magnitude;
                                if (d < 6f && (!bestD.TryGetValue(nW[u], out var b) || d < b.d)) bestD[nW[u]] = (u, d);
                            }
                foreach (var kv in bestD)
                {
                    int u = kv.Value.u; float d = kv.Value.d; var o = nW[u];
                    bool para = Mathf.Abs(Vector2.Dot(o.nrm[nI[u]], w.nrm[i])) > 0.94f;
                    if (end)
                    {
                        // an end ON the other track (its nearest station is at most half a step along it)
                        Vector2 a = o.p[Mathf.Max(0, nI[u] - 1)], b = o.p[Mathf.Min(o.n, nI[u] + 1)], c = o.p[nI[u]];
                        float on = Mathf.Min(Mathf.Sqrt(SegDist2(p, a, c)), Mathf.Sqrt(SegDist2(p, c, b)));
                        if (on < 1.6f)
                        {
                            nLink.Add((v, u, Mathf.Max(0.01f, d)));
                            // which station carries the line on past this end (its vertical curve runs through)
                            Vector2 outw = EndDir(w, i == 0 ? 0 : 1); int dir = Vector2.Dot(b - a, outw) > 0f ? 1 : -1;
                            int ux = nI[u] + dir;
                            if (para && ux >= 0 && ux <= o.n && (nExt[v] < 0 || o.length > nW[nExt[v]].length)) nExt[v] = o.nb + ux;
                            continue;
                        }
                    }
                    if (para && v < u && d > 1f && w.kind != KTram && o.kind != KTram) nLink.Add((v, u, d));
                }
            }
        }

        class Run { public Way w; public int i, j, edge; public bool over, mapped; }

        static void NetBounds(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> bld)
        {
            int T = nW.Length;
            var edge = new int[T]; var rY = new float[T]; var dY = new float[T]; var dE = new int[T]; var eS = new float[T];
            var runs = new List<Run>();
            foreach (var w in ways)
            {
                if (w.nb < 0) continue;
                for (int i = 0; i <= w.n; i++)
                {
                    int v = w.nb + i; var p = w.p[i];
                    w.g[i] = CityMeshes.SharedGroundAt(map, trims, bld, p.x, p.y);
                    var a = p + w.nrm[i] * (BedHalf + 1.2f); var b = p - w.nrm[i] * (BedHalf + 1.2f);
                    w.gl[i] = CityMeshes.SharedGroundAt(map, trims, bld, a.x, a.y); w.gr[i] = CityMeshes.SharedGroundAt(map, trims, bld, b.x, b.y);
                    Roads(map, p, out edge[v], out w.past[i], out rY[v], out dY[v], out dE[v], out eS[v]);
                    nG[v] = BaseAt(map, w, p, w.nrm[i], w.g[i]) + BedRise + TorOverBed;
                    nGr[v] = w.kind == KRail ? GradeHeavy : GradeLight;
                    if (w.kind == KTram)
                    {
                        nGr[v] = 0.09f;
                        if (LaneRoad(map, w, i, out int le, out float ly)) { edge[v] = le; rY[v] = ly; w.past[i] = Mathf.Min(w.past[i], -0.5f); dY[v] = float.NaN; }
                        if (w.past[i] < 0.3f) { nEq[v] = true; nLo[v] = nUp[v] = rY[v] + FlushM; w.roadY[i] = rY[v]; w.st[i] = StEmbed; }
                        else w.st[i] = StDress;
                        continue;
                    }
                    w.st[i] = StDress;
                    if (w.past[i] < 0f) w.roadY[i] = rY[v];
                }
                // the ground under a pavement is the road's: the line's own ground there is read from the ground beside the road
                for (int i = 0; i <= w.n;)
                {
                    if (w.past[i] >= ClearM || w.kind == KTram) { i++; continue; }
                    int j = i; while (j + 1 <= w.n && w.past[j + 1] < ClearM) j++;
                    for (int k = i; k <= j; k++)
                    {
                        float ya = i > 0 ? nG[w.nb + i - 1] : j < w.n ? nG[w.nb + j + 1] : nG[w.nb + k], yb = j < w.n ? nG[w.nb + j + 1] : ya;
                        nG[w.nb + k] = Mathf.Lerp(ya, yb, (k - i + 1) / (float)(j - i + 2));
                    }
                    i = j + 1;
                }
                var sm = new float[w.n + 1]; System.Array.Copy(nG, w.nb, sm, 0, w.n + 1);
                sm = Gauss(sm, 12f); System.Array.Copy(sm, 0, nG, w.nb, w.n + 1);
                if (w.kind == KTram) continue;
                for (int i = 0; i <= w.n;)
                {
                    if (w.past[i] >= 0f) { i++; continue; }
                    int j = i; while (j + 1 <= w.n && w.past[j + 1] < 0f) j++;
                    var r = new Run { w = w, i = i, j = j, edge = edge[w.nb + (i + j) / 2], over = w.bridge || w.layer > 0 };
                    var at = w.p[(i + j) / 2];
                    foreach (var nd in Nodes) if (nd.level && (nd.p - at).sqrMagnitude < 15f * 15f) { r.mapped = true; break; }
                    runs.Add(r); i = j + 1;
                }
            }
            // a spur's last 100 m may come down to its ground at 5 %: it does not end on a bank
            foreach (var w in ways)
            {
                if (w.nb < 0 || w.kind == KTram) continue;
                for (int e = 0; e < 2; e++)
                    if (OpenEnd(w, e)) for (int k = 0; k <= w.n && k * nStep[w.nb] < 100f; k++) { int v = w.nb + (e == 0 ? k : w.n - k); nGr[v] = Mathf.Max(nGr[v], 0.05f); }
            }
            // A BRIDGE IN THE MAP IS SHORTER THAN THE GAME'S ROAD: the road's pavement past the bridge's ends, and the other carriageway
            // a few metres on, are under the same bridge
            var links = new Dictionary<int, List<int>>();
            foreach (var (a, b, d) in nLink)
            {
                bool ends = nI[a] == 0 || nI[a] == nW[a].n; if (!ends || d > 2.5f) continue;
                if (!links.TryGetValue(a, out var la)) links[a] = la = new List<int>(2); la.Add(b);
                if (!links.TryGetValue(b, out var lb)) links[b] = lb = new List<int>(2); lb.Add(a);
            }
            var over = new bool[T]; var dist = new float[T]; var qu = new Queue<int>();
            void Spread(float reach)
            {
                for (int v = 0; v < T; v++) dist[v] = over[v] ? 0f : float.MaxValue;
                qu.Clear(); for (int v = 0; v < T; v++) if (over[v]) qu.Enqueue(v);
                while (qu.Count > 0)
                {
                    int v = qu.Dequeue(); var w = nW[v]; int i = nI[v]; float d1 = dist[v] + nStep[v];
                    if (d1 <= reach) { if (i > 0 && dist[v - 1] > d1 + 1e-3f) { dist[v - 1] = d1; qu.Enqueue(v - 1); } if (i < w.n && dist[v + 1] > d1 + 1e-3f) { dist[v + 1] = d1; qu.Enqueue(v + 1); } }
                    if (links.TryGetValue(v, out var ll)) foreach (int u in ll) if (dist[u] > dist[v] + 0.5f) { dist[u] = dist[v] + 0.5f; qu.Enqueue(u); }
                }
            }
            for (int round = 0; round < 4; round++)
            {
                for (int v = 0; v < T; v++) over[v] = nW[v].bridge && nW[v].kind != KTram;
                foreach (var r in runs) if (r.over) for (int k = r.i; k <= r.j; k++) over[r.w.nb + k] = true;
                Spread(18f);
                bool more = false;
                foreach (var r in runs)
                {
                    if (r.over || r.mapped) continue;
                    for (int k = r.i; k <= r.j; k++) if (dist[r.w.nb + k] <= 18f) { r.over = true; more = true; break; }
                }
                if (!more) break;
            }
            // the bounds
            var atD = new float[T]; for (int v = 0; v < T; v++) atD[v] = float.MaxValue;
            foreach (var r in runs)
            {
                var w = r.w; int nb = w.nb;
                var e = r.edge >= 0 ? map.edges[r.edge] : null;
                var c = new Crossing { way = w, i0 = r.i, i1 = r.j, at = w.p[(r.i + r.j) / 2], edge = r.edge, cls = e != null ? e.cls : -1, mapped = r.mapped, road = e != null ? (string.IsNullOrEmpty(e.name) ? (e.link ? "(ramp)" : "(unnamed)") : e.name) : "?" };
                float hi = float.NegativeInfinity, lo = float.PositiveInfinity;
                for (int k = r.i; k <= r.j; k++) { hi = Mathf.Max(hi, rY[nb + k]); lo = Mathf.Min(lo, rY[nb + k]); }
                c.roadY = hi; c.lineY = nG[nb + (r.i + r.j) / 2];
                if (r.over)
                {
                    c.kind = "RAIL-OVER";
                    for (int k = Mathf.Max(0, r.i - 1); k <= Mathf.Min(w.n, r.j + 1); k++) { nLo[nb + k] = Mathf.Max(nLo[nb + k], hi + OverM); over[nb + k] = true; }
                }
                else
                {
                    c.kind = "AT-GRADE";
                    bool flat = hi - lo < 0.25f; int ext = Mathf.CeilToInt(XingLevelM / StepM);
                    for (int k = Mathf.Max(0, r.i - ext); k <= Mathf.Min(w.n, r.j + ext); k++)
                    {
                        float off = k < r.i ? r.i - k : k > r.j ? k - r.j : 0f; int v = nb + k;
                        if (off >= atD[v]) continue;
                        atD[v] = off; nEq[v] = true;
                        nLo[v] = nUp[v] = (flat ? 0.5f * (hi + lo) : rY[nb + Mathf.Clamp(k, r.i, r.j)]) + FlushM;
                    }
                }
                Crossings.Add(c); w.xings.Add(c);
            }
            // over and under what stands on structure, and over a track below
            for (int v = 0; v < T; v++)
            {
                var w = nW[v]; int i = nI[v];
                if (w.kind == KTram || float.IsNaN(dY[v])) continue;
                var e = dE[v] >= 0 ? map.edges[dE[v]] : null;
                if (w.bridge && e != null && w.layer > e.layer) { nLo[v] = Mathf.Max(nLo[v], dY[v] + OverM); over[v] = true; continue; }
                if (nEq[v]) continue;
                nUp[v] = Mathf.Min(nUp[v], Mathf.Max(dY[v] - UnderM, w.g[i] + BedRise + TorOverBed - DeepM));
                if (over[v]) nLo[v] = float.NegativeInfinity;
            }
            // A PAVED LOT IS NOT CUT (its slab is a driving surface): over one the stone's top stands clear of the slab, never under it
            for (int v = 0; v < T; v++)
            {
                var w = nW[v]; if (w.kind == KTram || nEq[v] || over[v] || !float.IsNaN(dY[v])) continue;
                if (CityMeshes.RailOnLotSlab(map, w.p[nI[v]])) nLo[v] = Mathf.Max(nLo[v], nG[v] - BedRise + 0.06f);
            }
            foreach (var w in ways)
            {
                if (w.nb < 0 || w.kind == KTram) continue;
                for (int i = 0; i <= w.n;)
                {
                    if (float.IsNaN(dY[w.nb + i]) || over[w.nb + i]) { i++; continue; }
                    int j = i; while (j + 1 <= w.n && !float.IsNaN(dY[w.nb + j + 1]) && !over[w.nb + j + 1]) j++;
                    int m = w.nb + (i + j) / 2; var e = dE[m] >= 0 ? map.edges[dE[m]] : null;
                    Crossings.Add(new Crossing { way = w, i0 = i, i1 = j, at = w.p[(i + j) / 2], edge = dE[m], roadY = dY[m], kind = "ROAD-OVER", cls = e != null ? e.cls : -1, road = e != null ? (string.IsNullOrEmpty(e.name) ? (e.link ? "(ramp)" : "(unnamed)") : e.name) : "?" });
                    i = j + 1;
                }
            }
            // between two bridges a few metres apart the deck runs on
            foreach (var w in ways)
            {
                if (w.nb < 0 || w.kind == KTram) continue;
                for (int i = 0; i <= w.n;)
                {
                    if (over[w.nb + i]) { i++; continue; }
                    int j = i; while (j + 1 <= w.n && !over[w.nb + j + 1]) j++;
                    bool L = i > 0 || BeyondOver(w.nb, links, over), R = j < w.n || BeyondOver(w.nb + w.n, links, over);
                    bool x = false; for (int k = i; k <= j && !x; k++) x = nEq[w.nb + k];
                    if (L && R && !x && (j - i + 1) * StepM <= DeckGapM) for (int k = i; k <= j; k++) over[w.nb + k] = true;
                    i = j + 1;
                }
                for (int i = 0; i <= w.n; i++) if (over[w.nb + i]) w.st[i] = StBridge;
            }
        }
        static bool BeyondOver(int v, Dictionary<int, List<int>> links, bool[] over)
        {
            if (links.TryGetValue(v, out var l)) foreach (int u in l) if (over[u]) return true;
            return false;
        }

        /// <summary>Carries a bound out along the network at each place's grade: +1 the least line at or over y, -1 the greatest at or under it.
        /// Way by way: a way is gone over again only when one beside it or at its end has moved it.</summary>
        static void Envelope(float[] y, bool up, float share)
        {
            float sg = up ? 1f : -1f, hs = 0.5f * share;
            var q = new Queue<int>(); var inQ = new bool[ways.Length];
            for (int wi = 0; wi < ways.Length; wi++) if (ways[wi].nb >= 0) { q.Enqueue(wi); inQ[wi] = true; }
            for (int guard = 0; q.Count > 0 && guard < 400000; guard++)
            {
                int wi = q.Dequeue(); inQ[wi] = false;
                var w = ways[wi]; int a = w.nb, b = w.nb + w.n; float dh = w.length / w.n * hs;
                for (int v = a + 1; v <= b; v++) { float k = y[v - 1] - sg * dh * (nGr[v - 1] + nGr[v]); if ((k - y[v]) * sg > 0f) y[v] = k; }
                for (int v = b - 1; v >= a; v--) { float k = y[v + 1] - sg * dh * (nGr[v + 1] + nGr[v]); if ((k - y[v]) * sg > 0f) y[v] = k; }
                var ll = nLinkOf[wi]; if (ll == null) continue;
                foreach (int li in ll)
                {
                    var (la, lb, d) = nLink[li]; int u = la, v = lb; if (u < a || u > b) { u = lb; v = la; }
                    float k = y[u] - sg * hs * d * (nGr[u] + nGr[v]);
                    if (!((k - y[v]) * sg > 1e-3f)) continue;
                    y[v] = k;
                    int o = nWi[v]; if (!inQ[o]) { inQ[o] = true; q.Enqueue(o); }
                }
            }
        }

        public static int StatTight;
        static void NetHeights(int T)
        {
            float[] Lo = null, Up = null;
            for (int round = 0; ; round++)
            {
                Lo = (float[])nLo.Clone(); Envelope(Lo, true, 1f); Up = (float[])nUp.Clone(); Envelope(Up, false, 1f);
                // two fixed places too close for the grade (a bridge beside a crossing): the grade between them is let up, there alone
                int tight = 0;
                for (int v = 0; v < T; v++) if (Lo[v] > Up[v] + 0.01f) { tight++; if (round < 7 && nGr[v] < 0.08f) nGr[v] = Mathf.Min(0.08f, nGr[v] * 1.35f); }
                if (round == 0) NetLog.Add($"HEIGHTS: {T} stations; {tight} between two fixed places too close for the grade");
                StatTight = tight;
                if (tight == 0 || round >= 7) break;
            }
            var hi = (float[])nG.Clone(); Envelope(hi, true, 0.8f); var lo = (float[])nG.Clone(); Envelope(lo, false, 0.8f);
            nY = new float[T];
            float Hold(int v, float y)
            {
                if (nEq[v]) return nLo[v];
                if (Lo[v] > Up[v]) return 0.5f * (Lo[v] + Up[v]);
                return Mathf.Clamp(y, Lo[v], Up[v]);
            }
            for (int v = 0; v < T; v++) nY[v] = Hold(v, Mathf.Min(hi[v], 0.5f * (hi[v] + lo[v]) + CutShareM));
            // the vertical curves: every station toward the middle of its neighbours, the line running on through the switches
            var y2 = new float[T]; var ends = new List<(int a, int b, float d)>(); var side = new List<(int a, int b, float d)>();
            foreach (var l in nLink) if (l.d <= 2.5f && (nI[l.a] == 0 || nI[l.a] == nW[l.a].n)) ends.Add(l); else side.Add(l);
            for (int it = 0; it < 140; it++)
            {
                foreach (var w in ways)
                {
                    if (w.nb < 0) continue;
                    if (w.kind == KTram && it > 12) { System.Array.Copy(nY, w.nb, y2, w.nb, w.n + 1); continue; }
                    for (int i = 0; i <= w.n; i++)
                    {
                        int v = w.nb + i;
                        float a = i > 0 ? nY[v - 1] : nExt[v] >= 0 ? nY[nExt[v]] : nY[v], b = i < w.n ? nY[v + 1] : nExt[v] >= 0 ? nY[nExt[v]] : nY[v];
                        y2[v] = Hold(v, 0.25f * a + 0.5f * nY[v] + 0.25f * b);
                    }
                }
                foreach (var (a, b, d) in side)
                {
                    if (nEq[a] || nEq[b]) continue;
                    float m = (y2[b] - y2[a]) * 0.2f; y2[a] = Hold(a, y2[a] + m); y2[b] = Hold(b, y2[b] - m);
                }
                foreach (var (a, b, d) in ends)
                {
                    // an end lies on its host: the host's line there
                    float yb = y2[b];
                    if (nI[b] == 0 || nI[b] == nW[b].n) { if (!nEq[b] && !nEq[a] && a < b) { float m = 0.5f * (y2[a] + y2[b]); y2[a] = m; y2[b] = m; continue; } }
                    if (nEq[a] && !nEq[b]) y2[b] = y2[a]; else y2[a] = yb;
                }
                var t = nY; nY = y2; y2 = t;
            }
            for (int v = 0; v < T; v++) nW[v].tor[nI[v]] = nY[v];
        }

        // ---- 4. the states ------------------------------------------------------------------------------------
        static void NetStates(CityMap map, CityMeshes.Trims trims)
        {
            foreach (var w in ways)
            {
                if (w.nb < 0 || w.kind == KTram) continue;
                int n = w.n;
                foreach (var c in w.xings)
                {
                    if (c.kind != "AT-GRADE") continue;
                    int a = c.i0, b = c.i1;
                    while (a - 1 >= 0 && w.past[a - 1] < ClearM && w.st[a - 1] == StDress) a--;
                    while (b + 1 <= n && w.past[b + 1] < ClearM && w.st[b + 1] == StDress) b++;
                    for (int k = a; k <= b; k++)
                    {
                        w.st[k] = StCross;
                        Roads(map, w.p[k], out int ek, out _, out _, out _, out _, out float sk);
                        if (ek >= 0 && InMouth(map, trims, ek, sk, 0f)) { w.mouth[k] = true; c.mouth = true; }
                    }
                }
                // A NARROW ISLAND between two pavements of one crossing: the crossing's panels run on through it
                w.xings.Sort((x, y) => x.i0.CompareTo(y.i0));
                Crossing prev = null;
                foreach (var c in w.xings)
                {
                    if (c.kind != "AT-GRADE") { prev = null; continue; }
                    if (prev != null && (c.i0 - prev.i1) * StepM <= ThruM)
                        for (int k = prev.i1; k <= c.i0; k++) { w.st[k] = StCross; w.thru[k] = true; }
                    prev = c;
                }
                // a bridge of the map over nothing the game has, with no height under it: plain track
                for (int i = 0; i <= n;)
                {
                    if (w.st[i] != StBridge) { i++; continue; }
                    int j = i; while (j + 1 <= n && w.st[j + 1] == StBridge) j++;
                    float h = 0f; bool road = false;
                    for (int k = i; k <= j; k++) { h = Mathf.Max(h, w.tor[k] - TorOverBed - w.g[k]); road |= w.past[k] < 1f; }
                    if (!road && h < 1.8f) for (int k = i; k <= j; k++) w.st[k] = StDress;
                    i = j + 1;
                }
                foreach (var c in w.xings) if (c.kind == "RAIL-OVER") { c.lineY = w.tor[(c.i0 + c.i1) / 2]; c.why = string.Format(CultureInfo.InvariantCulture, "room {0:0.0} m", c.lineY - TorOverBed - FloorD - c.roadY); }
            }
        }

        /// <summary>How far the track's earthwork moves the natural ground at p, by the map alone (+ a bank's height over it, - a cut's depth).</summary>
        public static float EarthShift(Vector2 p)
        {
            if (!On || !Round3 || rMap == null) return 0f;
            Load(); if (!netSolved) NetSolve(rMap, rTrims, rBld);
            float best = 0f, sh = BedHalf + BedRise * SlopeRun, g = float.NaN;
            foreach (var w in ways)
            {
                if (!w.Drawn || w.st == null || p.x < w.min.x - 22f || p.y < w.min.y - 22f || p.x > w.max.x + 22f || p.y > w.max.y + 22f) continue;
                for (int i = 0; i < w.n; i++)
                {
                    if ((w.p[i] - p).sqrMagnitude > 25f * 25f || !BedPiece(w, i) || DeckPiece(w, i)) continue;
                    Vector2 a = w.p[i], d = w.p[i + 1] - a; float t = Mathf.Clamp01(Vector2.Dot(p - a, d) / Mathf.Max(1e-8f, d.sqrMagnitude)), L = (a + d * t - p).magnitude;
                    if (float.IsNaN(g)) g = CityMeshes.SharedGroundAt(rMap, rTrims, rBld, p.x, p.y);
                    float bed = Mathf.Lerp(w.tor[i], w.tor[i + 1], t) - TorOverBed;
                    float cut = bed + Mathf.Max(0f, L - sh) / EarthRun - g, fill = bed - BedRise - Mathf.Max(0f, L - FormHalf) / EarthRun - g;
                    if (cut < 0f && cut < best) best = cut; else if (fill > 0f && best >= 0f && fill > best) best = fill;
                }
            }
            return best;
        }
        /// <summary>How far p stands from the nearest drawn track's centre line on the ground (99: none within 12 m).</summary>
        public static float TrackGap(Vector2 p)
        {
            if (!On || rMap == null) return 99f;
            Load(); if (Round3 && !netSolved) NetSolve(rMap, rTrims, rBld);
            float best = 12f * 12f; bool any = false;
            foreach (var w in ways)
            {
                if (!w.Drawn || w.st == null || p.x < w.min.x - 12f || p.y < w.min.y - 12f || p.x > w.max.x + 12f || p.y > w.max.y + 12f) continue;
                for (int i = 0; i < w.n; i++) { if (w.st[i] == StNone || w.st[i + 1] == StNone || DeckPiece(w, i)) continue; float d2 = SegDist2(p, w.p[i], w.p[i + 1]); if (d2 < best) { best = d2; any = true; } }
            }
            return any ? Mathf.Sqrt(best) : 99f;
        }
        /// <summary>A gantry's leg clears the ties by this from the track's centre, or it is not built there.</summary>
        public const float LegGapM = 2.0f;
        public static bool OnTies(Vector2 p) => Round3 ? TrackGap(p) < LegGapM : OnTrack(p);

        /// <summary>The depth (0 or less) a roadside object's foot goes down at p to stand in the track's cut.</summary>
        public static float CutAt(Vector2 p) => Round3 ? Mathf.Min(0f, EarthShift(p)) : 0f;

        /// <summary>Does a drawn rail bridge carry on past this end of the way (no abutment there)?</summary>
        static bool BridgeRunsOn(Way w, int end)
        {
            Vector2 q = EndP(w, end);
            foreach (var o in ways)
            {
                if (o == w || !o.Drawn || o.st == null) continue;
                if (q.x < o.min.x - 2f || q.y < o.min.y - 2f || q.x > o.max.x + 2f || q.y > o.max.y + 2f) continue;
                for (int e = 0; e < 2; e++) if ((EndP(o, e) - q).sqrMagnitude < 2.25f && o.st[e == 0 ? 0 : o.n] == StBridge) return true;
            }
            return false;
        }
        /// <summary>The piece from station i to i+1 is a rail bridge's deck.</summary>
        static bool DeckPiece(Way w, int i) => Round3 ? w.st[i] == StBridge && w.st[i + 1] == StBridge : w.isBridge;
    }
}
