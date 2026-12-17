using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// JUNCTION-1217: ROADS THAT MEET STAND AT ONE HEIGHT (the owner, 12-15: "Some intersections look like they were
    /// involved in an earthquake"). STEPS-1215 put each ramp back on the road it is seated on, one edge at a time; what it
    /// could not cure is two HOSTS at two heights a few metres apart: the halves of a divided road at a signal (Idlewild
    /// Road, 0.72 m over 30 m), a slip 16 m long between two roads, a side street whose pavement touches the main road's
    /// beside their junction. Whatever joins them was stepped or bent.
    ///
    /// THE RULE, for the whole city at once, on the drawn profile and BEFORE the links are seated (CloseSeats): every place
    /// where two pavements must be one surface is a CONTACT - what one road's change less the other's has to be - and one
    /// smooth change D(s) of every road is solved that meets them all. A road is a beam: D costs the square of its
    /// curvature, weighted by the line gate's own grade-break limit at the road's speed (a freeway is some twenty times as
    /// stiff as a ramp), and, a little, its size, so a change dies away over 40 to 60 m and the greater road moves least.
    /// At a junction's node D is ONE PLANE (a height and a plan gradient every arm shares), so a junction that was smooth
    /// stays smooth. Between stations D is the beam's own cubic (C1 everywhere), so no ease ever has to be fitted into
    /// whatever metres lie between two roads: both roads give way along their whole approach.
    ///
    /// The contacts:
    ///   SEAT   a ramp or branch inside or against its host's pavement (the solve's seats, the stations past a seat's end);
    ///   TOUCH  a lesser road's pavement touching a greater road's with no seat (TouchPlan), read where they overlap;
    ///   HALF   the two halves of one divided road within JlJoinFarM of a place they are joined (a median opening, a
    ///          signal, a cross street, a turn-around, the node they merge at): level but for a gentle cross fall at the
    ///          opening, a planted slope of 1:6 at most by JlJoinFarM; further apart than JlHalfMaxM = two levels, left;
    ///   CROSS  the short piece that joins two halves: no steeper than JlCrossFall.
    /// What does not move: a deck, a tunnel, a station a deck's clearance holds (only into its room), and any road further
    /// than JlReachM from a contact that is off. The stations (stS/stY) stay as solved, like everything the drawn profile does.
    ///
    /// PSX_CITY_JLEVEL=0: off, exactly as PC129. Baked into the city's tiles (the bake signature reads every PSX_CITY_).
    /// </summary>
    public static partial class CityElevation
    {
        public static readonly bool JunctionLevelOn = System.Environment.GetEnvironmentVariable("PSX_CITY_JLEVEL") != "0";
        /// <summary>The editor's census lists the contacts with the rule off too (the OLD column).</summary>
        public static bool JlListAlways = !string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("PSX_STEPS_TAG"));

        const float JlReachM = 170f;        // how far along the roads a change may run from a contact that is off
        const float JlLambdaM = 40f;        // a street's change dies away over about this
        const float JlTolM = 0.015f;        // a contact further off than this starts a change
        const float JlSeatMaxM = 0.7f, JlTouchMaxM = 0.6f, JlHalfMaxM = 1.3f;
        const float JlHalfGapM = 14f;       // two halves with more ground than this between them are two roads
        const float JlJoinNearM = 25f, JlJoinFarM = 150f;
        const float JlCrossM = 60f, JlCrossFall = 0.02f, JlLinkFall = 0.06f, JlBankFall = 1f / 6f;
        const float JlOpenFall = 0.045f;    // the cross fall of a median opening, over the ground between the two pavements
        const double JlSpring = 0.05, JlPin = 4.0;
        /// <summary>How hard a contact may pull, in the grade break it makes: at a point the curvature turns by F / EI a metre, which the
        /// line gate (|2 g(10 m) - g(20 m)|) reads as 33 F / EI. Over this many limits of the softer road the contact gives way (a few
        /// centimetres stay) instead of putting a kink in the road. PSX_CITY_JLEVEL_PULL.</summary>
        static readonly double JlPull = VsEnvF("PSX_CITY_JLEVEL_PULL", 2.5f);
        static double JlStiff(CityMap.Edge e) { double lim = JlLimit(e); return System.Math.Min(20.0, System.Math.Max(0.6, 0.81 / (lim * lim))); }

        public enum JlKind : byte { Seat, Touch, Half, Cross }
        public struct JlContact
        {
            public JlKind kind; public int e, h; public float s, hs;   // the road, the road it meets, the arcs
            public float off, allow, w;                                // how far e stands over h before (m), what is allowed, the spring's share
            public bool change;                                        // a soft seat: compared by CHANGE, not by height
        }
        public static readonly List<JlContact> JlContacts = new List<JlContact>(8192);
        public static string JlReport = "";
        /// <summary>Where the rule moved a road by 5 mm or more (edge, arc, metres): the tiles a gate has to read again.</summary>
        public static readonly List<(int edge, float s, float d)> JlMoved = new List<(int, float, float)>(4096);

        static float JlLimit(CityMap.Edge e)
        {
            float mph = e.speedKmh > 0 ? e.speedKmh / 1.609344f : e.link ? 35f : VsGateMph[Mathf.Clamp(e.cls, 0, 5)];
            return Mathf.Clamp(mph <= 40f ? 1.2f - 0.02f * (mph - 20f) : mph <= 50f ? 0.8f - 0.02f * (mph - 40f) : 0.6f - 0.02f * (mph - 50f), 0.2f, 1.2f);
        }
        static bool JlDeck(CityMap.Edge e, float s) => e.bridge || e.tunnel || e.ElevatedAt(s);
        /// <summary>How far contact c stands off now (m).</summary>
        public static float JlOffNow(CityMap map, in JlContact c)
        {
            var e = map.edges[c.e]; var h = map.edges[c.h];
            float d = e.YAt(c.s) - h.YAt(c.hs);
            if (c.change) d -= e.StationYAt(c.s) - h.StationYAt(c.hs);
            return d;
        }

        /// <summary>Soft seats read by height (one surface), and those that are the HALF rule's (SeatOffAt).</summary>
        static readonly HashSet<long> jlByHeight = new HashSet<long>(), jlFree = new HashSet<long>();
        /// <summary>The editor's census only: each moved road's profile as it was.</summary>
        static readonly Dictionary<int, (float[] s, float[] y)> jlOrig = new Dictionary<int, (float[] s, float[] y)>();
        static bool JlHalf(CityMap.Edge e) => e.oneway && !e.link && !e.bridge && !e.tunnel && e.a != e.b && e.stS != null && e.length >= 4f;
        static bool JlPair(CityMap.Edge e, CityMap.Edge o) => o != e && JlHalf(e) && JlHalf(o) && Mathf.Abs(o.cls - e.cls) <= 1
            && (string.IsNullOrEmpty(e.name) || string.IsNullOrEmpty(o.name) ? o.cls == e.cls : e.name == o.name);

        // ------------------------------------------------------------------ the contacts
        static void JlFindContacts(CityMap map)
        {
            JlContacts.Clear();
            // SEATS (the same stations CloseSeats reads)
            jlByHeight.Clear(); jlFree.Clear();
            void Seat(int ei, int st, int h, float hs, bool hard, bool past)
            {
                var e = map.edges[ei];
                if (!hard)
                {
                    // a SOFT seat (a street branch) was compared by its change: the two kept whatever the solve had left between them. The two
                    // halves of one road are the HALF rule's; any other is one surface, or (further off) two levels, as before
                    if (JlPair(e, map.edges[h])) { if (JunctionLevelOn) jlFree.Add(((long)ei << 20) | (uint)st); return; }
                    if (Mathf.Abs(e.YAt(e.stS[st]) - map.edges[h].YAt(hs)) <= JlTouchMaxM) { hard = true; if (JunctionLevelOn) jlByHeight.Add(((long)ei << 20) | (uint)st); }
                }
                if (e.a == e.b || e.bridge || e.tunnel || (e.stElev != null && st < e.stElev.Length && e.stElev[st])) return;
                var c = new JlContact { kind = JlKind.Seat, e = ei, h = h, s = e.stS[st], hs = hs, w = 1f, change = !hard };
                c.off = JlOffNow(map, c);
                if (past)
                {
                    // past the seat's end: the verge between the two pavements may lean
                    var H = map.edges[h];
                    float gap = (e.PointAt(c.s) - H.PointAt(hs)).magnitude - solveTrims.HalfWidthAt(e, c.s) - solveTrims.HalfWidthAt(H, hs);
                    c.allow = JlBankFall * 0.5f * Mathf.Max(0f, gap);
                }
                if (Mathf.Abs(c.off) > JlSeatMaxM) return;
                JlContacts.Add(c);
            }
            foreach (var e in map.edges)
            {
                var hs = vsHost[e.index]; if (hs == null) continue;
                bool two = false;   // a seat station further off than one surface can be: two levels with a wall, the whole edge left (CloseSeats)
                for (int i = 0; i < hs.Length && !two; i++)
                    if (hs[i] >= 0 && Mathf.Abs(SeatOffAt(map, e, i, hs[i], vsHostS[e.index][i], e.SeatedAt(i))) > VsSeatCloseMaxM) two = true;
                if (two) continue;
                for (int i = 0; i < hs.Length; i++) if (hs[i] >= 0) Seat(e.index, i, hs[i], vsHostS[e.index][i], e.SeatedAt(i), false);
            }
            foreach (var (ei, st, h, hs, hard) in vsFollow) Seat(ei, st, h, hs, hard, true);

            // TOUCH: read in the middle of the overlap
            foreach (var (ei, st, h, hs, gap) in vsTouch)
            {
                var e = map.edges[ei]; var H = map.edges[h];
                if (H.bridge || H.tunnel || H.ElevatedAt(hs)) continue;
                float s = e.stS[st];
                var te = e.TangentAt(s); var th = H.TangentAt(hs);
                var p = e.PointAt(s) + new Vector2(-te.y, te.x) * solveTrims.CentreAt(e, s);
                var q = H.PointAt(hs) + new Vector2(-th.y, th.x) * solveTrims.CentreAt(H, hs);
                var u = q - p; float um = u.magnitude;
                var P = um > 0.5f ? p + u / um * Mathf.Clamp(solveTrims.HalfWidthAt(e, s) + 0.5f * Mathf.Min(0f, gap), 0f, um) : p;
                ProjectOn(e, P, out float sP); ProjectOn(H, P, out float hP);
                var c = new JlContact { kind = JlKind.Touch, e = ei, h = h, s = sP, hs = hP, w = 1f };
                c.off = JlOffNow(map, c);
                if (Mathf.Abs(c.off) <= JlTouchMaxM) JlContacts.Add(c);
            }
            JlFindHalves(map);
        }

        /// <summary>The halves of the divided roads near the places they are joined, and the short pieces that join them.</summary>
        static void JlFindHalves(CityMap map)
        {
            int N = map.nodes.Length;
            bool Half(CityMap.Edge e) => JlHalf(e);
            bool Pair(CityMap.Edge e, CityMap.Edge o) => JlPair(e, o);
            // o beside e's arc s: the arc on o, the ground between the two pavements
            bool Beside(CityMap.Edge e, float s, CityMap.Edge o, out float so, out float gap)
            {
                var p = e.PointAt(s);
                ProjectOn(o, p, out so);
                var q = o.PointAt(so);
                float d = (p - q).magnitude;
                gap = d - e.HalfMax - o.HalfMax;
                if (gap > JlHalfGapM || d < 0.3f) return false;
                if (Vector2.Dot(e.TangentAt(s), o.TangentAt(so)) > -0.8f) return false;
                return Mathf.Abs(Vector2.Dot((p - q) / d, o.TangentAt(so))) < 0.3f;   // beside it, not past its end
            }
            var halvesAt = new Dictionary<int, List<int>>();
            foreach (var e in map.edges)
            {
                if (!Half(e)) continue;
                for (int k = 0; k < 2; k++) { int n = k == 0 ? e.a : e.b; if (!halvesAt.TryGetValue(n, out var l)) halvesAt[n] = l = new List<int>(2); l.Add(e.index); }
            }
            // the joins: distance 0 on their nodes
            var join = new float[N]; for (int n = 0; n < N; n++) join[n] = float.MaxValue;
            var open = new Queue<int>();
            for (int n = 0; n < N; n++)
            {
                if (!halvesAt.TryGetValue(n, out var l)) continue;
                for (int i = 0; i < l.Count && join[n] > 0f; i++)
                    for (int j = i + 1; j < l.Count; j++)
                    {
                        var e = map.edges[l[i]]; var o = map.edges[l[j]];
                        if (!Pair(e, o)) continue;
                        bool eOut = e.a == n, oOut = o.a == n;
                        if (eOut == oOut) continue;                                                    // one runs in, the other out ...
                        var de = eOut ? e.TangentAt(0f) : -e.TangentAt(e.length); var dk = oOut ? o.TangentAt(0f) : -o.TangentAt(o.length);
                        if (Vector2.Dot(de, dk) < 0.3f) continue;                                      // ... on the same side of the node
                        join[n] = 0f; open.Enqueue(n); break;
                    }
            }
            foreach (var c in map.edges)
            {
                if (c.a == c.b || c.bridge || c.tunnel || c.length > JlCrossM || c.length < 1f || c.stS == null) continue;
                var dir = map.nodes[c.b] - map.nodes[c.a]; float dm = dir.magnitude; if (dm < 1f) continue; dir /= dm;
                bool joins = false;
                if (halvesAt.TryGetValue(c.a, out var la) && halvesAt.TryGetValue(c.b, out var lb))
                    foreach (int i in la)
                    {
                        if (i == c.index || joins) continue;
                        var e = map.edges[i];
                        var te = e.a == c.a ? e.TangentAt(0f) : e.TangentAt(e.length);
                        if (Mathf.Abs(Vector2.Dot(te, dir)) > 0.85f) continue;   // runs along the half: not across the median
                        foreach (int j in lb)
                        {
                            if (j == c.index || j == i) continue;
                            var o = map.edges[j];
                            if (!Pair(e, o)) continue;
                            var to = o.a == c.b ? o.TangentAt(0f) : o.TangentAt(o.length);
                            if (Vector2.Dot(te, to) > -0.8f) continue;
                            joins = true; break;
                        }
                    }
                bool linkOnly = !joins && c.link && c.length <= 45f && map.nodeEdges[c.a].Count >= 3 && map.nodeEdges[c.b].Count >= 3;
                if (!joins && !linkOnly) continue;
                if (joins)
                {
                    if (join[c.a] > 0f) { join[c.a] = 0f; open.Enqueue(c.a); }
                    if (join[c.b] > 0f) { join[c.b] = 0f; open.Enqueue(c.b); }
                }
                if (JlDeck(c, 0f) || JlDeck(c, c.length)) continue;
                var k = new JlContact { kind = JlKind.Cross, e = c.index, h = c.index, s = 0f, hs = c.length, w = 1f, allow = Mathf.Max(0.02f, (joins ? JlCrossFall : JlLinkFall) * c.length) };
                k.off = JlOffNow(map, k);
                if (Mathf.Abs(k.off) <= JlHalfMaxM + k.allow) JlContacts.Add(k);
            }
            // ... and along the halves from them
            while (open.Count > 0)
            {
                int n = open.Dequeue(); float d0 = join[n];
                if (!halvesAt.TryGetValue(n, out var l)) continue;
                foreach (int ei in l)
                {
                    var e = map.edges[ei]; int far = e.a == n ? e.b : e.a; float d = d0 + e.length;
                    if (d < JlJoinFarM && d < join[far] - 0.01f) { join[far] = d; open.Enqueue(far); }
                }
            }
            var segs = new HashSet<int>(); var cand = new List<CityMap.Edge>(8); var seen = new HashSet<int>();
            foreach (var e in map.edges)
            {
                if (!Half(e) || Mathf.Min(join[e.a], join[e.b]) >= JlJoinFarM) continue;
                // the halves that could lie beside it, once for the edge
                Vector2 lo = e.pts[0], hi = e.pts[0];
                foreach (var p in e.pts) { lo = Vector2.Min(lo, p); hi = Vector2.Max(hi, p); }
                float pad = e.HalfMax + JlHalfGapM + 12f;
                segs.Clear(); seen.Clear(); cand.Clear();
                map.EdgeSegsInRect(lo - Vector2.one * pad, hi + Vector2.one * pad, segs);
                foreach (int packed in segs)
                {
                    int oi = packed >> 12;
                    if (oi > e.index && seen.Add(oi) && Pair(e, map.edges[oi])) cand.Add(map.edges[oi]);
                }
                if (cand.Count == 0) continue;
                cand.Sort((x, y) => x.index.CompareTo(y.index));
                foreach (var o in cand)
                    for (int i = 0; i < e.stS.Length; i++)
                    {
                        float s = e.stS[i];
                        if (!Beside(e, s, o, out float so, out float gap)) continue;
                        float dist = Mathf.Min(Mathf.Min(join[e.a] + s, join[e.b] + e.length - s), Mathf.Min(join[o.a] + so, join[o.b] + o.length - so));
                        if (dist >= JlJoinFarM || (JlDeck(e, s) && JlDeck(o, so))) continue;
                        float x = Mathf.Clamp01((dist - JlJoinNearM) / (JlJoinFarM - JlJoinNearM)); x = x * x * (3f - 2f * x);
                        float g = Mathf.Max(0f, gap);
                        var c = new JlContact { kind = JlKind.Half, e = e.index, h = o.index, s = s, hs = so, allow = 0.015f + Mathf.Lerp(JlOpenFall, JlBankFall, x) * g };
                        c.w = 1f - Mathf.Clamp01((dist - 0.8f * JlJoinFarM) / (0.2f * JlJoinFarM));
                        c.off = JlOffNow(map, c);
                        if (c.w <= 0.01f || Mathf.Abs(c.off) > JlHalfMaxM) continue;
                        JlContacts.Add(c);
                    }
            }
        }

        // ------------------------------------------------------------------ the solve
        static void LevelJunctions(CityMap map)
        {
            JlContacts.Clear(); JlMoved.Clear(); JlReport = ""; jlOrig.Clear(); jlByHeight.Clear(); jlFree.Clear();
            if (solveTrims == null || (!JunctionLevelOn && !JlListAlways)) return;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            JlFindContacts(map);
            long msFind = clock.ElapsedMilliseconds;
            if (!JunctionLevelOn) { JlReport = $"junction levels OFF (PSX_CITY_JLEVEL=0); {JlContacts.Count} contacts listed"; return; }
            int E = map.edges.Length, N = map.nodes.Length, C = JlContacts.Count;

            // ---- one number per node and per inner station
            var baseOf = new int[E]; int total = N;
            foreach (var e in map.edges) { baseOf[e.index] = total; total += e.stS != null ? Mathf.Max(0, e.stS.Length - 2) : 0; }
            int VarOf(CityMap.Edge e, int i) => i == 0 ? e.a : i == e.stS.Length - 1 ? e.b : baseOf[e.index] + i - 1;
            int StationNear(CityMap.Edge e, float s) { int i = JlSpan(e, s); return s - e.stS[i] <= e.stS[i + 1] - s ? i : i + 1; }

            // ---- what can move: along the roads, and across the contacts, from every contact that is off
            var dist = new float[total]; for (int i = 0; i < total; i++) dist[i] = float.MaxValue;
            var edgeOfVar = new int[total - N];
            foreach (var e in map.edges) if (e.stS != null) for (int i = 1; i + 1 < e.stS.Length; i++) edgeOfVar[baseOf[e.index] + i - 1 - N] = e.index;
            var across = new Dictionary<int, List<int>>();
            void Join(int a, int b) { if (!across.TryGetValue(a, out var l)) across[a] = l = new List<int>(2); if (!l.Contains(b)) l.Add(b); }
            var heap = new JlHeap();
            foreach (var c in JlContacts)
            {
                var e = map.edges[c.e]; var h = map.edges[c.h];
                int va = VarOf(e, StationNear(e, c.s)), vb = VarOf(h, StationNear(h, c.hs));
                Join(va, vb); Join(vb, va);
                if (Mathf.Abs(c.off) <= c.allow + JlTolM) continue;
                if (dist[va] > 0f) { dist[va] = 0f; heap.Push(0f, va); }
                if (dist[vb] > 0f) { dist[vb] = 0f; heap.Push(0f, vb); }
            }
            void To(int u, float nd) { if (nd < JlReachM && nd < dist[u] - 1e-3f) { dist[u] = nd; heap.Push(nd, u); } }
            while (heap.Count > 0)
            {
                heap.Pop(out float d, out int v);
                if (d > dist[v] + 1e-4f) continue;
                if (across.TryGetValue(v, out var al)) foreach (int u in al) To(u, d + 0.5f);
                if (v < N)
                {
                    foreach (int ei in map.nodeEdges[v])
                    {
                        var e = map.edges[ei]; if (e.stS == null || e.stS.Length < 2) continue;
                        int n = e.stS.Length;
                        if (e.a == v) To(VarOf(e, 1), d + Mathf.Max(0.5f, e.stS[1] - e.stS[0]));
                        if (e.b == v) To(VarOf(e, n - 2), d + Mathf.Max(0.5f, e.stS[n - 1] - e.stS[n - 2]));
                    }
                }
                else
                {
                    var e = map.edges[edgeOfVar[v - N]]; int i = v - baseOf[e.index] + 1;
                    To(VarOf(e, i - 1), d + Mathf.Max(0.5f, e.stS[i] - e.stS[i - 1])); To(VarOf(e, i + 1), d + Mathf.Max(0.5f, e.stS[i + 1] - e.stS[i]));
                }
            }

            // ---- the unknowns: a node's height and plan gradient, a station's height and grade
            var dof = new int[total]; int vars = 0; var dims = new List<int>(1 << 16);
            for (int v = 0; v < total; v++) { if (dist[v] >= JlReachM) { dof[v] = -1; continue; } dof[v] = vars++; dims.Add(v < N ? 3 : 2); }
            if (vars == 0) { JlReport = "junction levels: nothing off"; return; }
            var active = new List<int>();
            foreach (var e in map.edges)
            {
                if (e.stS == null || e.stS.Length < 2 || e.length < 0.05f) continue;
                bool any = dof[e.a] >= 0 || dof[e.b] >= 0;
                for (int i = 1; i + 1 < e.stS.Length && !any; i++) any = dof[baseOf[e.index] + i - 1] >= 0;
                if (any) active.Add(e.index);
            }
            // which of them ever meet in one equation: along a road, and across a contact
            var R = new JlChol(dims.ToArray());
            foreach (int ei in active)
            {
                var e = map.edges[ei];
                for (int k = 0; k + 1 < e.stS.Length; k++) R.Link(dof[VarOf(e, k)], dof[VarOf(e, k + 1)]);
            }
            foreach (var c in JlContacts)
            {
                var e = map.edges[c.e]; var h = map.edges[c.h]; int k = JlSpan(e, c.s), q = JlSpan(h, c.hs);
                for (int a = 0; a < 2; a++) for (int b = 0; b < 2; b++) R.Link(dof[VarOf(e, k + a)], dof[VarOf(h, q + b)]);
                R.Link(dof[VarOf(e, k)], dof[VarOf(e, k + 1)]); R.Link(dof[VarOf(h, q)], dof[VarOf(h, q + 1)]);
            }
            R.Order();
            long msOrder = clock.ElapsedMilliseconds - msFind;
            void End(CityMap.Edge e, int i, double cd, double cg)
            {
                int v = VarOf(e, i), q = dof[v]; if (q < 0) return;
                R.Term(q, 0, cd);
                if (v >= N) { R.Term(q, 1, cg); return; }
                var t = e.TangentAt(i == 0 ? 0f : e.length);
                R.Term(q, 1, cg * t.x); R.Term(q, 2, cg * t.y);
            }
            // a road's change (or its second derivative) at arc s as a sum over the unknowns
            void Terms(CityMap.Edge e, int k, float s, double sign, bool bend)
            {
                double L = System.Math.Max(0.01, e.stS[k + 1] - e.stS[k]), x = System.Math.Min(1.0, System.Math.Max(0.0, (s - e.stS[k]) / L));
                double n1, n2, n3, n4;
                if (bend) { n1 = (-6 + 12 * x) / (L * L); n2 = (-4 + 6 * x) / L; n3 = -n1; n4 = (-2 + 6 * x) / L; }
                else { double x2 = x * x, x3 = x2 * x; n1 = 1 - 3 * x2 + 2 * x3; n2 = L * (x - 2 * x2 + x3); n3 = 3 * x2 - 2 * x3; n4 = L * (x3 - x2); }
                End(e, k, sign * n1, sign * n2); End(e, k + 1, sign * n3, sign * n4);
            }
            // the beams and the beds
            var bed = new double[vars]; var pinned = new bool[total];
            foreach (int ei in active)
            {
                var e = map.edges[ei]; int n = e.stS.Length;
                double EI = JlStiff(e);
                double ks = 4.0 / (JlLambdaM * JlLambdaM * JlLambdaM * (double)JlLambdaM) * (e.link ? 0.7 : e.cls >= 5 ? 8.0 : e.cls == 4 ? 5.0 : e.cls == 3 ? 2.5 : e.cls == 2 ? 1.5 : 1.0);
                for (int k = 0; k + 1 < n; k++)
                {
                    int va = VarOf(e, k), vb = VarOf(e, k + 1);
                    if (dof[va] < 0 && dof[vb] < 0) continue;
                    double L = System.Math.Max(0.01, e.stS[k + 1] - e.stS[k]);
                    double w = EI * L * 0.5 * System.Math.Min(1.0, (L / 6.0) * (L / 6.0) * (L / 6.0));
                    float m = 0.5f * (e.stS[k] + e.stS[k + 1]), o = 0.28867513f * (float)L;
                    for (int g = -1; g <= 1; g += 2) { R.Begin(); Terms(e, k, m + g * o, 1.0, true); R.End(w, 0.0); }
                    if (dof[va] >= 0) bed[dof[va]] += 0.5 * L * ks;
                    if (dof[vb] >= 0) bed[dof[vb]] += 0.5 * L * ks;
                }
                for (int i = 0; i < n; i++) if (e.bridge || e.tunnel || (e.stElev != null && i < e.stElev.Length && e.stElev[i])) pinned[VarOf(e, i)] = true;
            }
            for (int v = 0; v < total; v++)
            {
                int q = dof[v]; if (q < 0) continue;
                R.Diag(q, 0, bed[q] + (pinned[v] ? JlPin : 0.0));
                int gs = v < N ? 2 : 1;
                for (int g = 1; g <= gs; g++) R.Diag(q, g, pinned[v] ? 4.0 : 1e-4);
            }
            R.Keep();
            // the rows that depend on the state: contacts with an allowance, stations a deck's clearance holds
            var on = new sbyte[C];
            for (int i = 0; i < C; i++) { var c = JlContacts[i]; on[i] = c.allow <= 0f ? (sbyte)2 : c.off > c.allow ? (sbyte)1 : c.off < -c.allow ? (sbyte)-1 : (sbyte)0; }
            var hold = new Dictionary<long, float>();
            var X = new double[vars][]; for (int i = 0; i < vars; i++) X[i] = new double[dims[i]];
            void EndNow(CityMap.Edge e, int i, out double d, out double g)
            {
                int v = VarOf(e, i), q = dof[v]; d = g = 0; if (q < 0) return;
                var x = X[q]; d = x[0];
                if (v >= N) { g = x[1]; return; }
                var t = e.TangentAt(i == 0 ? 0f : e.length); g = x[1] * t.x + x[2] * t.y;
            }
            double At(CityMap.Edge e, float s)
            {
                int k = JlSpan(e, s); double L = System.Math.Max(0.01, e.stS[k + 1] - e.stS[k]), x = System.Math.Min(1.0, System.Math.Max(0.0, (s - e.stS[k]) / L)), x2 = x * x, x3 = x2 * x;
                EndNow(e, k, out double d0, out double g0); EndNow(e, k + 1, out double d1, out double g1);
                return (1 - 3 * x2 + 2 * x3) * d0 + L * (x - 2 * x2 + x3) * g0 + (3 * x2 - 2 * x3) * d1 + L * (x3 - x2) * g1;
            }
            int rounds = 0, gave = 0;
            var give = new double[C]; for (int i = 0; i < C; i++) give[i] = 1.0;
            for (int round = 0; round < 8; round++)
            {
                rounds++;
                R.Back();
                for (int i = 0; i < C; i++)
                {
                    if (on[i] == 0) continue;
                    var c = JlContacts[i]; var e = map.edges[c.e]; var h = map.edges[c.h];
                    R.Begin();
                    Terms(e, JlSpan(e, c.s), c.s, 1.0, false); Terms(h, JlSpan(h, c.hs), c.hs, -1.0, false);
                    R.End(JlSpring * c.w * give[i], (on[i] == 2 ? 0f : on[i] * c.allow) - c.off);
                }
                foreach (var kv in hold) { var e = map.edges[(int)(kv.Key >> 20)]; int i = (int)(kv.Key & 0xFFFFF); R.Begin(); End(e, i, 1.0, 0.0); R.End(JlPin, kv.Value); }
                R.Solve(X);
                int changed = 0; gave = 0;
                for (int i = 0; i < C; i++)
                {
                    if (on[i] != 0)
                    {
                        // the pull it makes now, against the most it may
                        var c0 = JlContacts[i]; var e0 = map.edges[c0.e]; var h0 = map.edges[c0.h];
                        double miss = System.Math.Abs(c0.off + At(e0, c0.s) - At(h0, c0.hs) - (on[i] == 2 ? 0f : on[i] * c0.allow));
                        double most = JlPull * 0.01 / 33.0 * System.Math.Min(JlStiff(e0) * JlLimit(e0), JlStiff(h0) * JlLimit(h0));
                        double g1 = System.Math.Min(1.0, most / System.Math.Max(1e-12, JlSpring * c0.w * miss));
                        if (System.Math.Abs(g1 - give[i]) > 0.15 * give[i]) changed++;
                        give[i] = g1; if (g1 < 0.5) gave++;
                    }
                    if (on[i] == 2) continue;
                    var c = JlContacts[i]; double r = c.off + At(map.edges[c.e], c.s) - At(map.edges[c.h], c.hs);
                    sbyte want = on[i];
                    if (on[i] == 0) want = r > c.allow + 0.004 ? (sbyte)1 : r < -c.allow - 0.004 ? (sbyte)-1 : (sbyte)0;
                    else if (on[i] * r < c.allow - 0.002) want = 0;   // the spring would have to push the two apart
                    if (want != on[i]) { on[i] = want; changed++; }
                }
                foreach (int ei in active)
                {
                    var e = map.edges[ei];
                    for (int i = 1; i + 1 < e.stS.Length; i++)
                    {
                        int v = VarOf(e, i); if (dof[v] < 0 || pinned[v]) continue;
                        double d = X[dof[v]][0]; if (System.Math.Abs(d) < 0.004) continue;
                        long key = ((long)ei << 20) | (uint)i; if (hold.ContainsKey(key)) continue;
                        float cur = e.YAt(e.stS[i]) - e.stY[i];
                        byte hc = vsHiC[ei][i], lc = vsLoC[ei][i];
                        float up = hc == VsCauseDeck || hc == VsCauseStructure ? Mathf.Max(0f, vsHi[ei][i] - cur) : 99f;
                        float dn = lc == VsCauseDeck || lc == VsCauseStructure ? Mathf.Min(0f, vsLo[ei][i] - cur) : -99f;
                        if (d > up + 0.004) { hold[key] = up; changed++; } else if (d < dn - 0.004) { hold[key] = dn; changed++; }
                    }
                }
                if (changed == 0) break;
            }
            long msSolve = clock.ElapsedMilliseconds - msFind;

            // ---- onto the drawn profile
            int edges = 0; float worst = 0f; string worstAt = "";
            var ks2 = new List<float>(256);
            foreach (int ei in active)
            {
                var e = map.edges[ei];
                var src = e.vS ?? e.stS;
                ks2.Clear();
                float big = 0f;
                // D's own curvature sets the step: a knot is added only where one chord to the next would turn by more than the drawn
                // profile's own rule allows (VsKnotTheta; a third of it on the fast roads). No knot more than that: each one is another
                // section of the ribbon, and the plan is read where the sections stand
                float theta = e.cls >= 4 && !e.link ? VsKnotTheta / 3f : VsKnotTheta;
                for (int i = 0; i + 1 < src.Length; i++)
                {
                    float a = src[i], b = src[i + 1]; ks2.Add(a);
                    float len = b - a; if (len < 3f) continue;
                    double m = At(e, 0.5f * (a + b)), l = At(e, a + 0.02f * len), r2 = At(e, b - 0.02f * len), hh = 0.48 * len;
                    double turn = System.Math.Abs(l - 2 * m + r2) / (hh * hh) * len;
                    int pc = Mathf.Clamp(Mathf.CeilToInt((float)(turn * 1.2 / theta)), 1, Mathf.Max(1, Mathf.FloorToInt(len / 1.5f)));
                    for (int q = 1; q < pc; q++) ks2.Add(a + len * q / pc);
                }
                ks2.Add(src[src.Length - 1]);
                var ys = new float[ks2.Count];
                for (int i = 0; i < ks2.Count; i++) { float d = (float)At(e, ks2[i]); ys[i] = e.YAt(ks2[i]) + d; if (Mathf.Abs(d) > Mathf.Abs(big)) big = d; }
                if (Mathf.Abs(big) < 0.001f) continue;
                for (int i = 0; i < e.stS.Length; i++) { float d = (float)At(e, e.stS[i]); if (Mathf.Abs(d) >= 0.005f) JlMoved.Add((ei, e.stS[i], d)); }
                if (JlListAlways) jlOrig[ei] = ((float[])src.Clone(), (float[])(e.vY ?? e.stY).Clone());
                e.vS = ks2.ToArray(); e.vY = ys; edges++;
                if (Mathf.Abs(big) > Mathf.Abs(worst)) { worst = big; worstAt = $"e{ei}"; }
            }
            for (int n = 0; n < N; n++) if (dof[n] >= 0) map.nodeY[n] += (float)X[dof[n]][0];
            JlReport = $"junction levels (JUNCTION-1217): {C} contacts; {active.Count} roads of {E} in reach, {vars} stations, {edges} moved (most {worst:+0.000;-0.000} m, {worstAt}); {hold.Count} stations held by a deck; {gave} contacts gave way; {rounds} rounds, {R.Fill} numbers; find {msFind} ms, order {msOrder} ms, solve {msSolve - msOrder} ms, draw {clock.ElapsedMilliseconds - msFind - msSolve} ms";
        }

        static int JlSpan(CityMap.Edge e, float s)
        {
            int lo = 0, hi = e.stS.Length - 2;
            while (lo < hi) { int mid = (lo + hi + 1) >> 1; if (e.stS[mid] <= s) lo = mid; else hi = mid - 1; }
            return Mathf.Max(0, lo);
        }

        /// <summary>
        /// A least-squares system laid row by row into its normal equations and solved DIRECTLY (block Cholesky, the unknowns taken
        /// in order of fewest neighbours: a road net is thin, so the factor stays a few times the size of the net). Conjugate
        /// gradients took 2,500 steps and 44 s for the same city.
        /// </summary>
        sealed class JlChol
        {
            readonly int V; readonly int[] dim; List<int>[] adj;
            int[] order, pos; int[][] st, off; int[] start, rows; double[] val, keep, rhs; int[] at;
            readonly List<(int v, int c, double k)> row = new List<(int, int, double)>(16);
            public int Fill => val != null ? val.Length : 0;
            public JlChol(int[] dims) { dim = dims; V = dims.Length; adj = new List<int>[V]; for (int i = 0; i < V; i++) adj[i] = new List<int>(6); }
            public void Link(int a, int b) { if (a < 0 || b < 0 || a == b || adj[a].Contains(b)) return; adj[a].Add(b); adj[b].Add(a); }
            /// <summary>Fewest neighbours first; an unknown taken joins its neighbours to each other. What is left of its list is its column.</summary>
            public void Order()
            {
                order = new int[V]; pos = new int[V]; st = new int[V][]; off = new int[V][]; start = new int[V + 1]; rows = new int[V];
                for (int i = 0; i < V; i++) pos[i] = -1;
                var buckets = new List<List<int>>();
                void Put(int v) { int d = adj[v].Count; while (buckets.Count <= d) buckets.Add(new List<int>()); buckets[d].Add(v); }
                for (int i = V - 1; i >= 0; i--) Put(i);
                var mark = new int[V]; int stamp = 0, lowest = 0;
                for (int n = 0; n < V; n++)
                {
                    int v = -1;
                    while (v < 0)
                    {
                        while (buckets[lowest].Count == 0) lowest++;
                        var b = buckets[lowest]; int c = b[b.Count - 1]; b.RemoveAt(b.Count - 1);
                        if (pos[c] < 0 && adj[c].Count == lowest) v = c;
                    }
                    order[n] = v; pos[v] = n;
                    var nb = adj[v];
                    foreach (int u in nb)
                    {
                        var au = adj[u]; stamp++;
                        for (int i = au.Count - 1; i >= 0; i--) { if (au[i] == v) { au[i] = au[au.Count - 1]; au.RemoveAt(au.Count - 1); } }
                        foreach (int x in au) mark[x] = stamp;
                        foreach (int x in nb) if (x != u && mark[x] != stamp) au.Add(x);
                        if (au.Count < lowest) lowest = au.Count;
                        Put(u);
                    }
                    st[v] = nb.ToArray(); adj[v] = null;
                }
                int size = 0;
                for (int v = 0; v < V; v++)
                {
                    System.Array.Sort(st[v], (a, b) => pos[a].CompareTo(pos[b]));
                    var o = off[v] = new int[st[v].Length]; int r = dim[v];
                    for (int i = 0; i < o.Length; i++) { o[i] = r; r += dim[st[v][i]]; }
                    rows[v] = r; start[v] = size; size += r * dim[v];
                }
                start[V] = size;
                val = new double[size]; at = new int[V + 1]; for (int v = 0; v < V; v++) at[v + 1] = at[v] + dim[v]; rhs = new double[at[V]];
                adj = null;
            }
            int Slot(int col, int other) { var s = st[col]; for (int i = 0; i < s.Length; i++) if (s[i] == other) return off[col][i]; return -1; }
            public void Diag(int v, int c, double w) { val[start[v] + c * dim[v] + c] += w; }
            public void Begin() { row.Clear(); }
            public void Term(int v, int c, double k) { row.Add((v, c, k)); }
            public void End(double w, double r)
            {
                for (int i = 0; i < row.Count; i++)
                {
                    var (a, ca, ka) = row[i];
                    if (r != 0.0) rhs[at[a] + ca] += w * ka * r;
                    for (int j = 0; j < row.Count; j++)
                    {
                        var (b, cb, kb) = row[j];
                        if (a == b) { if (cb <= ca) val[start[a] + ca * dim[a] + cb] += w * ka * kb; }
                        else if (pos[a] < pos[b]) { int o = Slot(a, b); val[start[a] + (o + cb) * dim[a] + ca] += w * ka * kb; }
                    }
                }
            }
            /// <summary>What has been laid so far stays; what is laid after goes with <see cref="Back"/>.</summary>
            public void Keep() { keep = (double[])val.Clone(); }
            public void Back() { System.Array.Copy(keep, val, val.Length); System.Array.Clear(rhs, 0, rhs.Length); }
            public void Solve(double[][] x)
            {
                for (int n = 0; n < V; n++)
                {
                    int v = order[n], d = dim[v], s0 = start[v], R = rows[v];
                    // the pivot
                    for (int c = 0; c < d; c++)
                    {
                        double p = val[s0 + c * d + c]; for (int k = 0; k < c; k++) { double l = val[s0 + c * d + k]; p -= l * l; }
                        p = System.Math.Sqrt(System.Math.Max(p, 1e-14)); val[s0 + c * d + c] = p;
                        for (int r = c + 1; r < R; r++)
                        {
                            int q = s0 + r * d; double t = val[q + c]; for (int k = 0; k < c; k++) t -= val[q + k] * val[s0 + c * d + k];
                            val[q + c] = t / p;
                        }
                    }
                    // what it leaves on the unknowns it touches
                    var s = st[v]; var o = off[v];
                    for (int a = 0; a < s.Length; a++)
                    {
                        int ta = s[a], da = dim[ta], sa = start[ta], oa = s0 + o[a] * d; var stA = st[ta]; var ofA = off[ta]; int w = 0;
                        for (int b = a; b < s.Length; b++)
                        {
                            int tb = s[b], db = dim[tb], ob = s0 + o[b] * d, ro = 0;
                            if (b > a) { while (stA[w] != tb) w++; ro = ofA[w]; }
                            for (int i = 0; i < db; i++)
                                for (int j = 0; j < da; j++)
                                {
                                    double t = 0; for (int k = 0; k < d; k++) t += val[ob + i * d + k] * val[oa + j * d + k];
                                    val[sa + (ro + i) * da + j] -= t;
                                }
                        }
                    }
                }
                var y = (double[])rhs.Clone();
                for (int n = 0; n < V; n++)
                {
                    int v = order[n], d = dim[v], s0 = start[v];
                    for (int c = 0; c < d; c++)
                    {
                        double t = y[at[v] + c]; for (int k = 0; k < c; k++) t -= val[s0 + c * d + k] * y[at[v] + k];
                        y[at[v] + c] = t / val[s0 + c * d + c];
                    }
                    var s = st[v]; var o = off[v];
                    for (int a = 0; a < s.Length; a++) for (int i = 0; i < dim[s[a]]; i++) { double t = 0; for (int k = 0; k < d; k++) t += val[s0 + (o[a] + i) * d + k] * y[at[v] + k]; y[at[s[a]] + i] -= t; }
                }
                for (int n = V - 1; n >= 0; n--)
                {
                    int v = order[n], d = dim[v], s0 = start[v]; var s = st[v]; var o = off[v];
                    for (int a = 0; a < s.Length; a++) for (int i = 0; i < dim[s[a]]; i++) { double t = y[at[s[a]] + i]; for (int k = 0; k < d; k++) y[at[v] + k] -= val[s0 + (o[a] + i) * d + k] * t; }
                    for (int c = d - 1; c >= 0; c--)
                    {
                        double t = y[at[v] + c]; for (int k = c + 1; k < d; k++) t -= val[s0 + k * d + c] * y[at[v] + k];
                        y[at[v] + c] = t / val[s0 + c * d + c];
                    }
                    for (int c = 0; c < d; c++) x[v][c] = y[at[v] + c];
                }
            }
        }

        sealed class JlHeap
        {
            readonly List<(float k, int v)> a = new List<(float, int)>(1 << 14);
            public int Count => a.Count;
            public void Push(float k, int v)
            {
                a.Add((k, v)); int i = a.Count - 1;
                while (i > 0) { int p = (i - 1) >> 1; if (a[p].k <= a[i].k) break; (a[p], a[i]) = (a[i], a[p]); i = p; }
            }
            public void Pop(out float k, out int v)
            {
                (k, v) = a[0]; int n = a.Count - 1; a[0] = a[n]; a.RemoveAt(n);
                int i = 0;
                while (true)
                {
                    int c = 2 * i + 1; if (c >= n) break;
                    if (c + 1 < n && a[c + 1].k < a[c].k) c++;
                    if (a[i].k <= a[c].k) break;
                    (a[c], a[i]) = (a[i], a[c]); i = c;
                }
            }
        }
    }
}
