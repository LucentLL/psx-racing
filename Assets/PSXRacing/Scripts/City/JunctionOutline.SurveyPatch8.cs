using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// ROADSALL (12-23): A JUNCTION WITH ITS SLIP ROADS IS ONE PAVEMENT (the owner's Rocky River Road, n2717). The map draws a
    /// right-turn slip road as a line of its own, 30 to 80 m long, whose two ends are junctions of their own on two arms of the
    /// main one. Solved one by one none of the three has a row clear of the others, so all three stayed on the old builder:
    /// strips with a wedge of grass between them, where the county has one closed pavement and the photograph a raised corner
    /// island. Here the main junction, the slips' ends and the plain joints between them are ONE patch (416 slips at 382
    /// junctions). The land left between its roads that touches no outer edge is a RAISED CONCRETE ISLAND: the corner triangle,
    /// and the divided road's median as far as it lies inside.
    /// Solve time only (the patch plan carries the result, "PPLN" v3): with no plan staged nothing here runs.
    /// </summary>
    public static partial class CityMeshes
    {
        /// <summary>PSX_CITY_SP_SLIPS=0: the slips' ends are junctions of their own again (tools, at the solve).</summary>
        public static bool SpSlipsOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SP_SLIPS") != "0";
        const float SpSlipLegM = 80f, SpSlipLenM = 120f, SpExtReachM = 78f, SpExtArmM = 45f;
        sealed class SpExt { public int main, owner, slips; public HashSet<int> core, nodes = new HashSet<int>(); public bool tried; public List<(HashSet<int> nodes, int main, HashSet<int> core)> each = new List<(HashSet<int>, int, HashSet<int>)>(); }
        public static int SpOwnSide, SpCrossSets, SpCrossTaken; public static readonly SortedDictionary<string, int> SpCrossWhy = new SortedDictionary<string, int>(System.StringComparer.Ordinal);
        static readonly Dictionary<int, JunctionSurfaces.Built> spExtDone = new Dictionary<int, JunctionSurfaces.Built>();
        static Trims spExtFor; static Dictionary<int, SpExt> spExtOf;
        public static int SpSlipSets, SpSlipTaken, SpSlipIslands; public static readonly SortedDictionary<string, int> SpSlipWhy = new SortedDictionary<string, int>(System.StringComparer.Ordinal);

        /// <summary>From node p along edge ei through plain joints to the first real junction: its node and the way there.</summary>
        static bool SpWalkTo(CityMap map, int p, int ei, float lim, System.Predicate<CityMap.Edge> ok, out int end, out float len, List<int> via)
        {
            end = -1; len = 0f; int cur = ei, at = p;
            for (int guard = 0; guard < 12; guard++)
            {
                var e = map.edges[cur]; if (e.a == e.b || (ok != null && !ok(e))) return false;
                len += e.length; if (len > lim) return false;
                at = e.a == at ? e.b : e.a; var es = map.nodeEdges[at];
                if (es.Count >= 3) { end = at; return at != p; }
                if (es.Count < 2) return false;
                via.Add(at); cur = es[0] == cur ? es[1] : es[0];
            }
            return false;
        }

        static void SpExtEnsure(CityMap map, Trims t)
        {
            if (ReferenceEquals(spExtFor, t)) return;
            spExtFor = t; spExtOf = new Dictionary<int, SpExt>(); spExtDone.Clear(); SpSlipSets = SpSlipTaken = SpSlipIslands = SpCrossSets = SpCrossTaken = SpOwnSide = 0; SpSlipWhy.Clear(); SpCrossWhy.Clear();
            if (!SpSlipsOn) return;
            // A STREET ACROSS A DIVIDED ROAD IS ONE JUNCTION: the map gives each half its own node 10 to 30 m apart (two divided roads: four)
            var up = new Dictionary<int, int>(); int Root(int n) { while (up.TryGetValue(n, out int p)) n = p; return n; }
            void Join(int a, int b) { a = Root(a); b = Root(b); if (a != b) up[Mathf.Max(a, b)] = Mathf.Min(a, b); }
            bool Half(int n, CityMap.Edge c, Vector2 d, out Vector2 T, out string name)
            {
                T = default; name = null;
                foreach (int gi in map.nodeEdges[n]) { var g = map.edges[gi]; if (gi == c.index || !g.oneway || g.link || g.roundabout || g.a == g.b || string.IsNullOrEmpty(g.name)) continue; var o = OutDir(g, n); if (g.b == n) o = -o; if (Mathf.Abs(Vector2.Dot(o, d)) > 0.65f) continue; T = o; name = g.name; return true; }
                return false;
            }
            var core = new Dictionary<int, HashSet<int>>();
            foreach (var c in map.edges)
            {
                if (c.a == c.b || c.link || c.roundabout || c.bridge || c.tunnel || c.length > 36f || map.nodeEdges[c.a].Count < 3 || map.nodeEdges[c.b].Count < 3) continue;
                var d = (map.nodes[c.b] - map.nodes[c.a]).normalized; if (!Half(c.a, c, d, out var Ta, out var na) || !Half(c.b, c, d, out var Tb, out var nb) || na != nb || Vector2.Dot(Ta, Tb) > -0.7f || SpCross(Ta, d) < 0f) continue;
                Join(c.a, c.b);
            }
            foreach (int n0 in new List<int>(up.Keys)) { var c = t.ClusterOfNode(n0); if (c != null) foreach (int m in c.nodes) Join(n0, m); var c1 = t.ClusterOfNode(Root(n0)); if (c1 != null) foreach (int m in c1.nodes) Join(n0, m); }
            foreach (int n0 in new List<int>(up.Keys)) { int r = Root(n0); if (!core.TryGetValue(r, out var h)) core[r] = h = new HashSet<int> { r }; h.Add(n0); }
            HashSet<int> Core(int n) { if (core.TryGetValue(Root(n), out var h)) return h; var s = new HashSet<int> { n }; var c = t.ClusterOfNode(n); if (c != null) foreach (int m in c.nodes) s.Add(m); return s; }
            int KeyOf(int n) { int k = n; foreach (int m in Core(n)) k = Mathf.Min(k, m); return k; }
            int MidOf(HashSet<int> h) { int q = -1; float bd = float.MaxValue; foreach (int a in h) { float r = 0f; foreach (int b in h) r = Mathf.Max(r, (map.nodes[a] - map.nodes[b]).magnitude); if (r < bd - 0.01f || (r < bd + 0.01f && a < q)) { bd = r; q = a; } } return q; }
            var cand = new List<(float legs, int key, int x, int y, List<int> via, int at)>();
            bool Slip(CityMap.Edge e) => e.oneway && e.link && !e.roundabout && !e.bridge && !e.tunnel;
            foreach (var e0 in map.edges)
            {
                if (!Slip(e0) || map.nodeEdges[e0.a].Count < 3) continue;
                int x = e0.a; var viaS = new List<int>();
                if (!SpWalkTo(map, x, e0.index, SpSlipLenM, Slip, out int y, out _, viaS)) continue;
                int lastS = viaS.Count == 0 ? e0.index : -1;
                (float legs, int key, List<int> via, int at) best = (float.MaxValue, -1, null, -1); bool two = false;
                foreach (int e1 in map.nodeEdges[x])
                {
                    if (e1 == e0.index) continue; var v1 = new List<int>();
                    if (!SpWalkTo(map, x, e1, SpSlipLegM, null, out int n1, out float l1, v1) || n1 == y) continue;
                    foreach (int e2 in map.nodeEdges[y])
                    {
                        if (e2 == e0.index || e2 == e1) continue; var v2 = new List<int>();
                        if (!SpWalkTo(map, y, e2, SpSlipLegM, null, out int n2, out float l2, v2) || n2 == x) continue;
                        if (viaS.Count > 0 && v2.Count > 0 && v2[0] == viaS[viaS.Count - 1]) continue;   // back along the slip itself
                        if (l1 + l2 >= best.legs) continue; if (KeyOf(n1) != KeyOf(n2)) { two = true; continue; }
                        var via = new List<int>(viaS); via.AddRange(v1); via.AddRange(v2); best = (l1 + l2, KeyOf(n1), via, n1);
                    }
                }
                if (best.key < 0) SpNot(two ? "(a slip not taken: its legs end at two junctions)" : "(a slip not taken: no two legs within 80 m)");
                if (best.key >= 0) cand.Add((best.legs, best.key, x, y, best.via, best.at));
            }
            cand.Sort((p, q) => p.legs != q.legs ? p.legs.CompareTo(q.legs) : p.x.CompareTo(q.x));
            var mains = new Dictionary<int, SpExt>();
            foreach (var c in cand)
            {
                var add = new HashSet<int>(c.via);
                foreach (int n in new[] { c.key, c.x, c.y }) add.UnionWith(Core(n));
                var home = map.nodes[c.at]; bool far = false; foreach (int m in add) far |= (map.nodes[m] - home).magnitude > SpExtReachM; if (far) { SpNot("(a slip not taken: an end over 78 m from the main junction)"); continue; }
                mains.TryGetValue(c.key, out var s);
                var with = new List<SpExt>(); foreach (int m in add) if (spExtOf.TryGetValue(m, out var o) && !ReferenceEquals(o, s) && !with.Contains(o)) with.Add(o);
                if (with.Count > 0)
                {
                    // two slip junctions that share a node are one, where one survey disc holds them both
                    var all = new HashSet<int>(add); if (s != null) with.Insert(0, s); foreach (var o in with) all.UnionWith(o.nodes); int mid = -1; float bd = SpExtReachM;
                    var tryAt = new List<int> { c.at }; foreach (var o in with) tryAt.Add(o.main); foreach (int q in tryAt) { float r = 0f; foreach (int m in all) r = Mathf.Max(r, (map.nodes[m] - map.nodes[q]).magnitude); if (r < bd) { bd = r; mid = q; } }
                    if (mid < 0) { SpNot("(a slip not taken: its nodes belong to another slip junction, too far for one)"); continue; }
                    var u = new SpExt { main = mid, core = Core(mid) }; foreach (var o in with) { u.nodes.UnionWith(o.nodes); u.slips += o.slips; u.each.AddRange(o.each); foreach (var kv in new List<KeyValuePair<int, SpExt>>(mains)) if (ReferenceEquals(kv.Value, o)) mains[kv.Key] = u; }
                    foreach (int m in u.nodes) spExtOf[m] = u; mains[c.key] = u; s = u;
                }
                if (s == null) { s = new SpExt { main = c.at, core = Core(c.at) }; mains[c.key] = s; }
                foreach (int m in add) { s.nodes.Add(m); spExtOf[m] = s; }
                s.slips++; s.each.Add((add, c.at, Core(c.at)));
            }
            foreach (var s in new HashSet<SpExt>(mains.Values)) { SpExtGrow(map, s); SpSlipSets++; }
            foreach (var h in core.Values)
            {
                bool taken = false; foreach (int m in h) taken |= spExtOf.ContainsKey(m); if (taken) continue;
                var s = new SpExt { main = MidOf(h), core = h }; s.nodes.UnionWith(h); foreach (int m in h) spExtOf[m] = s; SpExtGrow(map, s); SpCrossSets++;
            }
        }
        static void SpNot(string w) { SpSlipWhy.TryGetValue(w, out int c); SpSlipWhy[w] = c + 1; }
        /// <summary>An arm that ends at a plain joint before its row can stand clear goes on past it; the owner = the lowest real junction.</summary>
        static void SpExtGrow(CityMap map, SpExt s)
        {
            for (int round = 0; round < 3; round++)
                foreach (int m in new List<int>(s.nodes))
                    foreach (int ei in map.nodeEdges[m])
                    {
                        var e = map.edges[ei]; int f = e.a == m ? e.b : e.a;
                        if (e.a == e.b || e.length >= SpExtArmM || s.nodes.Contains(f) || spExtOf.ContainsKey(f) || map.nodeEdges[f].Count != 2 || e.bridge || e.tunnel) continue;
                        if ((map.nodes[f] - map.nodes[s.main]).magnitude > SpExtReachM - 12f) continue;
                        s.nodes.Add(f); spExtOf[f] = s;
                    }
            s.owner = int.MaxValue; foreach (int m in s.nodes) if (map.nodeEdges[m].Count >= 3) s.owner = Mathf.Min(s.owner, m);
        }

        /// <summary>The slip junction whose lowest real node this is, solved on the main junction's survey; null: none, or it does not close.</summary>
        static JunctionSurfaces.Built SpTrySlip(CityMap map, Trims t, int n)
        {
            if (!SpSlipsOn) return null;
            SpExtEnsure(map, t);
            if (spExtDone.TryGetValue(n, out var done)) return done;
            if (!spExtOf.TryGetValue(n, out var s) || s.owner != n || s.tried) return null;
            s.tried = true; var tr = JoTruthSource?.Invoke(s.main); string first = null;
            // the whole junction first; where it does not close, without one of its slips, then with one only (the others stay as today)
            var tries = new List<SpExt> { s };
            int ns = s.each.Count;
            if (ns >= 3) for (int o = 0; o < ns; o++) { var x = new SpExt { main = s.main, core = s.core, slips = ns - 1 }; for (int q = 0; q < ns; q++) if (q != o) x.nodes.UnionWith(s.each[q].nodes); tries.Add(x); }
            if (ns >= 2) for (int o = 0; o < ns; o++) { var x = new SpExt { main = s.each[o].main, core = s.each[o].core, slips = 1 }; x.nodes.UnionWith(s.each[o].nodes); tries.Add(x); }
            if (ns >= 1) { var seenC = new List<HashSet<int>>(); foreach (var q in s.each) { if (q.core.Count < 2 || seenC.Exists(z => z.SetEquals(q.core))) continue; seenC.Add(q.core); var x = new SpExt { main = q.main, core = q.core }; x.nodes.UnionWith(q.core); tries.Add(x); } }
            foreach (var x in tries)
            {
                if (!ReferenceEquals(x, s)) SpExtGrowOne(map, x);
                tr = JoTruthSource?.Invoke(x.main);
                string why = null; JunctionSurfaces.Built b = null;
                try { b = SpSolve(map, t, x.owner, tr, out why, false, x, true); if (b == null) b = SpSolve(map, t, x.owner, tr, out _, false, x); }
                catch (System.Exception ex) { why = "exception " + ex.GetType().Name; if (SpLogOn) Debug.LogException(ex); }
                if (first == null && b == null) first = (why ?? "?") + (SpWhere.TryGetValue(x.owner, out var w) ? " | " + w : ""); SpWhere.Remove(x.owner);
                if (b == null) continue;
                if (x.slips == 0) SpCrossTaken++; else SpSlipTaken++; if (x.slips < ns) { SpSlipPart++; SpSlipNote[s.main] = $"{x.slips} of {ns} slips; whole: {first}"; }
                SpTaken[SpK(b.surveyKind)]++; spExtDone[x.owner] = b; return x.owner == n ? b : null;
            }
            { string w0 = first ?? "?"; int bar = w0.IndexOf(" | "); string w1 = bar > 0 ? w0.Substring(0, bar) : w0; if (ns > 0) SpNot(w1); else { SpCrossWhy.TryGetValue(w1, out int cw); SpCrossWhy[w1] = cw + 1; w0 = "divided crossing: " + w0; } SpSlipNote[s.main] = w0; }
            return null;
        }
        public static int SpSlipPart;
        /// <summary>SpExtGrow for a part of a slip junction (nothing registered).</summary>
        static void SpExtGrowOne(CityMap map, SpExt s)
        {
            var keep = new HashSet<int>(s.nodes); bool Real(int m) => map.nodeEdges[m].Count >= 3;
            for (int round = 0; round < 3; round++)
                foreach (int m in new List<int>(keep))
                    foreach (int ei in map.nodeEdges[m])
                    {
                        var e = map.edges[ei]; int f = e.a == m ? e.b : e.a;
                        if (e.a == e.b || e.length >= SpExtArmM || keep.Contains(f) || Real(f) || map.nodeEdges[f].Count != 2 || e.bridge || e.tunnel || (map.nodes[f] - map.nodes[s.main]).magnitude > SpExtReachM - 12f) continue;
                        keep.Add(f);
                    }
            s.nodes = keep; s.owner = int.MaxValue; foreach (int m in keep) if (Real(m)) s.owner = Mathf.Min(s.owner, m);
        }
        public static readonly Dictionary<int, string> SpSlipNote = new Dictionary<int, string>();

        // ------------------------------------------------------------------ the median between a divided road's two halves
        /// <summary>
        /// A divided road's rows stand far out (past the slip, the turn pocket), its median does not end there. The two inner edges are
        /// followed from the rows in to where the old junction began (each half along its own arm and on along the roads inside the patch),
        /// as far as they stay apart: that strip is no part of the patch, and the median's own builder lays its one solid in it from beyond
        /// the rows to the nose. False: the halves run together at once (nothing added; the rows' chord is open pavement).
        /// </summary>
        public static int SpSlots, SpSlotsOn;
        static bool SpMedianSlot(CityMap map, Trims t, SpExt ext, HashSet<int> cset, JunctionOutline.Arm a, int kA, JunctionOutline.Arm b, int kB, Vector2 origin, List<Vector2> ring)
        {
            var ctl = t.control ?? t; HashSet<int> main = cset;
            if (ext != null) main = ext.core;
            // each half's inner edge from its row in, and beside it the lane's own edge line there
            List<Vector2> Side(JunctionOutline.Arm z, int k0, bool left, List<Vector2> L, List<Vector2> D, out int at)
            {
                Vector2 Line(CityMap.Edge q, float s, bool plus) { float lat = plus ? -99f : 99f; LineModel.LinesAt(q, s, spOwn); foreach (var l in spOwn) lat = plus ? Mathf.Max(lat, l.lat) : Mathf.Min(lat, l.lat); if (Mathf.Abs(lat) > 90f) { LineModel.Extents(q, s, out float m0, out float p0); lat = plus ? p0 : -m0; } var tq = q.TangentAt(s); return q.PointAt(s) - origin + new Vector2(-tq.y, tq.x) * lat; }
                var P = new List<Vector2>(); var e = map.edges[z.id]; int n = z.fromA ? e.a : e.b; float St = JunctionOutline.Step, stop = main.Contains(n) ? SpNoseAt(map, ctl, e, n) : 0f;
                for (int k = k0 - 1; k >= 0 && k * St >= stop; k--) { P.Add(left ? z.L[k] : z.R[k]); D.Add(z.fromA ? e.TangentAt(k * St) : -e.TangentAt(e.length - k * St)); L.Add(Line(e, z.fromA ? k * St : e.length - k * St, left == z.fromA)); }
                for (int guard = 0; guard < 12 && !main.Contains(n); guard++)
                {
                    int f = -1; float bd = 0.7f; var back = -OutDir(e, n);
                    foreach (int fi in map.nodeEdges[n]) { var g = map.edges[fi]; if (fi == e.index || !g.oneway || g.link || g.a == g.b || !cset.Contains(g.a) || !cset.Contains(g.b) || (g.a == n) != (e.b == n)) continue; float d = Vector2.Dot(OutDir(g, n), back); if (d > bd) { bd = d; f = fi; } }
                    if (f < 0) break;
                    e = map.edges[f]; bool toA = e.b == n; n = toA ? e.a : e.b; float end = main.Contains(n) ? SpNoseAt(map, ctl, e, n) : 0f;   // (toA: the junction lies at its a)
                    for (float q = e.length; q >= end; q -= St)
                    {
                        float s = toA ? q : e.length - q; var tg = e.TangentAt(s); if (!toA) tg = -tg; var lf = new Vector2(-tg.y, tg.x); LineModel.Extents(e, s, out float eM, out float eP);
                        var c = e.PointAt(s) - origin; P.Add(left ? c + lf * (toA ? eP : eM) : c - lf * (toA ? eM : eP)); L.Add(Line(e, s, left == toA)); D.Add(tg);
                    }
                }
                at = main.Contains(n) ? n : -1; return P;
            }
            var LA = new List<Vector2>(); var LB = new List<Vector2>(); var DA = new List<Vector2>(); var A = Side(a, kA, true, LA, DA, out int na); var B = Side(b, kB, false, LB, new List<Vector2>(), out int nb); if (A.Count < 4 || B.Count < 4) return false;
            int uE = 0, vE = 0, v0 = 0;
            for (int u = 0; u < A.Count; u++)
            {
                int bv = v0; float bd = float.MaxValue; for (int v = v0; v < Mathf.Min(B.Count, v0 + 24); v++) { float d = (B[v] - A[u]).sqrMagnitude; if (d < bd) { bd = d; bv = v; } }
                var o = u > 0 ? A[u - 1] - A[u] : A[u] - A[u + 1]; if (o.sqrMagnitude < 1e-8f) continue; o = o.normalized; var w = B[bv] - A[u];
                if (Vector2.Dot(w, new Vector2(-o.y, o.x)) < 0.4f || Mathf.Abs(Vector2.Dot(w, o)) > 1.5f) { if (uE > 0) break; continue; }   // (one row may stand farther out than the other)
                uE = u; vE = bv; v0 = bv;
            }
            // THE ROAD DIVIDES AT THE JUNCTION ITSELF (both halves end on one node, n2717): their ribbons run together over the last 10 to 40 m, the
            // median does not end there. It goes on between the two inner lines, no wider than it was, to where the lanes leave it no room.
            var XA = new List<Vector2>(); var XB = new List<Vector2>();
            if (na >= 0 && na == nb && uE > 0)
            {
                Vector2 Out(int u) { var o = Vector2.zero; for (int q = Mathf.Max(0, u - 3); q <= Mathf.Min(A.Count - 1, u + 3); q++) o += DA[q]; return o.normalized; }   // (the road's own way: its inner edge may step 2 m where its lanes change)
                int Near(int u, int from) { int r = from; float bd = float.MaxValue; for (int v = from; v < Mathf.Min(B.Count, from + 24); v++) { float d = (B[v] - A[u]).sqrMagnitude; if (d < bd) { bd = d; r = v; } } return r; }
                int uS = -1, vS = -1, vv = 0; float W = 0f;
                for (int u = 0; u <= uE; u++) { vv = Near(u, vv); var o = Out(u); float w = Vector2.Dot(B[vv] - A[u], new Vector2(-o.y, o.x)); if (w >= 1.3f) { uS = u; vS = vv; W = Mathf.Min(w, 2.2f); } }
                if (uS >= 0)
                {
                    vv = vS; var o0 = Out(uS); var n0 = new Vector2(-o0.y, o0.x); float gA = Vector2.Dot(A[uS] - LA[uS], n0), gB = Vector2.Dot(LB[vS] - B[vS], n0); bool byA = gA <= gB; float hug = Mathf.Max(0.25f, byA ? gA : gB);   // (it keeps its distance to the nearer inner line: straight on)
                    for (int u = uS + 1; u < A.Count; u++)
                    {
                        vv = Near(u, vv); if (vv >= B.Count - 1) break; var o = Out(u); var nr = new Vector2(-o.y, o.x); float gap = Vector2.Dot(LB[vv] - LA[u], nr); if (gap < 1.3f + 0.5f) break;
                        float w = Mathf.Min(W, gap - 0.5f); float g8 = Mathf.Clamp(hug, 0.25f, gap - w - 0.25f); var m = byA ? LA[u] + nr * (g8 + 0.5f * w) : LB[vv] - nr * (g8 + 0.5f * w); XA.Add(m - nr * (0.5f * w)); XB.Add(m + nr * (0.5f * w)); W = w;
                    }
                    if (XA.Count >= 4)
                    {
                        // (the ribbon's own inner edge steps where its lanes change: the strip runs over into the new line, 1 in 6)
                        var rA = A[uS] - XA[0]; var rB = B[vS] - XB[0]; float la = Vector2.Dot(rA, n0), lb = Vector2.Dot(rB, n0), run = 0f; var ln = new List<Vector2>(XA); int vq = vS;
                        for (int q = 0; q < XA.Count; q++)
                        {
                            if (q > 0) run += (ln[q] - ln[q - 1]).magnitude; int u = uS + 1 + q; vq = Near(Mathf.Min(u, A.Count - 1), vq); var o = Out(Mathf.Min(u, A.Count - 1)); var nr = new Vector2(-o.y, o.x);
                            float da = Mathf.Sign(la) * Mathf.Max(0f, Mathf.Abs(la) - run / 6f), db = Mathf.Sign(lb) * Mathf.Max(0f, Mathf.Abs(lb) - run / 6f);
                            // (never nearer to a lane's own line than 0.25 m)
                            if (da < 0f) da = Mathf.Min(0f, Mathf.Max(da, Vector2.Dot(LA[u] - XA[q], nr) + 0.25f)); if (db > 0f) db = Mathf.Max(0f, Mathf.Min(db, Vector2.Dot(LB[vq] - XB[q], nr) - 0.25f));
                            if (da > 0f || db < 0f) { float w = Vector2.Dot(XB[q] - XA[q], nr), nw = w + db - da; if (nw < 1.3f) { float s = Mathf.Max(0f, w - 1.3f) / Mathf.Max(1e-3f, w - nw); if (da > 0f) da *= s; if (db < 0f) db *= s; } }
                            XA[q] += nr * da; XB[q] += nr * db;
                        }
                    }
                    // (the strip goes on inward from the last pair, never a step back beside it)
                    { int cut = 0; while (cut < XA.Count && (Vector2.Dot(A[uS] - XA[cut], o0) < 0.15f || Vector2.Dot(B[vS] - XB[cut], o0) < 0.15f)) cut++; XA.RemoveRange(0, cut); XB.RemoveRange(0, cut); }
                    if (XA.Count >= 4) { uE = uS; vE = vS; SpSlotsOn++; } else { XA.Clear(); XB.Clear(); }
                }
            }
            if ((uE < 4 || vE < 2) && XA.Count < 4) return false;
            if (SpLogOn && SpDiagNodes.Contains(na)) { var sb = new System.Text.StringBuilder($"[SurveyPatch] slot n{na}/{nb} e{a.id} e{b.id} uE {uE} vE {vE} XA {XA.Count}\n"); for (int u = 0; u < A.Count; u++) sb.Append($"A{u} {A[u] + origin:0.00} L {LA[u] + origin:0.00}\n"); for (int v = 0; v < B.Count; v++) sb.Append($"B{v} {B[v] + origin:0.00} L {LB[v] + origin:0.00}\n"); for (int q = 0; q < XA.Count; q++) sb.Append($"X{q} {XA[q] + origin:0.00} {XB[q] + origin:0.00}\n"); Debug.Log(sb.ToString()); }
            var last = ring[ring.Count - 1]; void Put(Vector2 p) { if ((p - last).sqrMagnitude < 0.0004f) return; ring.Add(p); last = p; }
            for (int u = 0; u <= uE; u++) Put(A[u]); foreach (var p in XA) Put(p); for (int k = XB.Count - 1; k >= 0; k--) Put(XB[k]); for (int v = vE; v >= 0; v--) Put(B[v]);
            return true;
        }
        /// <summary>The halves of divided roads whose median runs into a patch: for the median's builder the junction begins at the old mouth there, not at the row.</summary>
        static readonly HashSet<int> spSlotEdges = new HashSet<int>();
        static void SpSlotNote(CityMap map, JunctionSurfaces.Built b)
        {
            if (!SpGen8On || !b.survey) return; var r = b.res; int na = r.arms.Count; if (b.slip) foreach (int ei in b.inside) spSlotEdges.Add(ei);
            for (int i = 0; i < na; i++)
            {
                var x = r.arms[i]; var y = r.arms[(i + 1) % na]; var A = map.edges[x.id]; var B = map.edges[y.id]; if (!A.oneway || !B.oneway || x.fromA == y.fromA || SpOpenPairs.Contains(((long)x.id << 32) | (uint)y.id)) continue;
                int nA = b.nodes.Contains(A.a) ? A.a : A.b, nB = b.nodes.Contains(B.a) ? B.a : B.b; if (Vector2.Dot(OutDir(A, nA), OutDir(B, nB)) < 0.8f) continue;
                spSlotEdges.Add(x.id); spSlotEdges.Add(y.id);
            }
        }
        /// <summary>The island's end at a junction, as a distance from the node: past the crosswalk where one keeps it back, else from its own clear point.</summary>
        static float SpMedianEnd(CityMap map, Trims t, CityMap.Edge e, bool atA, float back)
        {
            if (t.control != null && spSlotEdges.Contains(e.index) && (back <= 0.6f || (SpMouthsOn && !SpWalkAcross(map, e, atA ? e.a : e.b)))) return SpNoseAt(map, t.control, e, atA ? e.a : e.b) + 0.6f;
            return SpMedianTrim(t, e, atA) + Mathf.Max(0.6f, back);
        }
        /// <summary>Does a crosswalk run over this road here, on either half? (A stop bar alone holds no island back: the photographs' noses stand past it.)</summary>
        static bool SpWalkAcross(CityMap map, CityMap.Edge e, int n)
        {
            if (CitySignals.DotCrosswalkReach(e, n) > 0f) return true; if (string.IsNullOrEmpty(e.name)) return false; var c = map.nodes[n]; dotNear.Clear(); map.EdgeSegsInRect(c - new Vector2(30f, 30f), c + new Vector2(30f, 30f), dotNear);
            foreach (int pk in dotNear) { int fi = pk >> 12; var f = map.edges[fi]; if (fi == e.index || !f.oneway || f.name != e.name || f.a == f.b) continue; foreach (int m in new[] { f.a, f.b }) if (Vector2.Distance(map.nodes[m], c) <= 30f && map.nodeEdges[m].Count >= 3 && Vector2.Dot(OutDir(f, m), OutDir(e, n)) > 0.5f && CitySignals.DotCrosswalkReach(f, m) > 0f) return true; }
            return false;
        }
        static float SpMedianTrim(Trims t, CityMap.Edge e, bool atA) { if (t.control != null && spSlotEdges.Contains(e.index)) t = t.control; return atA ? t.atA[e.index] : t.atB[e.index]; }

        /// <summary>PSX_CITY_SP_MOUTHS=0: an arm's mouth stays at the far end of the corner's curve.</summary>
        public static bool SpMouthsOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SP_MOUTHS") != "0";
        /// <summary>AN ARM'S MOUTH AT A PATCHED JUNCTION (what the median's nose, the crosswalk, the stop bar and the lines stand by) is where its
        /// pavement clears the crossing road's, as in the photographs, not the far end of the corner's curve: the patch paves the corner. The aerials
        /// have the crosswalk's near edge 0 to 4 m off the crossing road's kerb line (n8590, n3410, n11619, n7842); by the curve ours lay 8 to 12 m
        /// farther out. The two halves of a road that divides at the junction itself share one mouth. -1: nothing nearer.</summary>
        static float SpTwinMouth(CityMap map, Trims t, CityMap.Edge e, int n)
        {
            if (e.a == e.b || t.Internal(e.index) || e.roundabout) return -1f; CityMap.Edge tw = null; var d = OutDir(e, n);
            if (e.oneway && !e.link) foreach (int fi in map.nodeEdges[n]) { var f = map.edges[fi]; if (f == e || !f.oneway || f.link || f.a == f.b || (f.a == n) == (e.a == n) || RoadKey(f.name) != RoadKey(e.name) || Vector2.Dot(OutDir(f, n), d) < 0.5f) continue; tw = f; }
            if (tw != null && t.Internal(tw.index)) return -1f; if (tw == null && (!SpMouthsOn || map.nodeEdges[n].Count < 3 || t.BranchAt(e, n) >= 0)) return -1f; float m = tw != null ? Mathf.Max(In(e), In(tw)) : In(e), old = t.TrimAt(e, n); return m < old - 0.5f ? m : -1f;
            float In(CityMap.Edge q) { float s = t.TrimAt(q, n); if (!SpClearAt(map, q, tw != null ? (q == e ? tw : e) : null, n, s, false)) return s; while (s - 0.25f >= 3f && SpClearAt(map, q, tw != null ? (q == e ? tw : e) : null, n, s - 0.25f, false)) s -= 0.25f; return s; }
        }
        /// <summary>Where the median's nose may begin: its own side of the half clears the crossing road (a skewed road's far lanes clear it later).</summary>
        static float SpNoseAt(CityMap map, Trims t, CityMap.Edge e, int n)
        {
            float m = SpMouthAt(map, t, e, n); if (!SpGen8On || !SpMouthsOn || !e.oneway || e.link || e.a == e.b || t.Internal(e.index)) return m; CityMap.Edge tw = null; var d = OutDir(e, n);
            foreach (int fi in map.nodeEdges[n]) { var f = map.edges[fi]; if (f != e && f.oneway && !f.link && f.a != f.b && (f.a == n) != (e.a == n) && RoadKey(f.name) == RoadKey(e.name) && Vector2.Dot(OutDir(f, n), d) >= 0.5f) tw = f; }
            while (m - 0.25f >= 3f && SpClearAt(map, e, tw, n, m - 0.25f, true)) m -= 0.25f; return m;
        }
            static bool SpClearAt(CityMap map, CityMap.Edge q, CityMap.Edge twin, int n, float s, bool inner)
            {
                float at = q.a == n ? s : q.length - s; var c = q.PointAt(at); var tg = q.TangentAt(at); var lf = new Vector2(-tg.y, tg.x); LineModel.Extents(q, at, out float eM, out float eP);
                foreach (int fi in map.nodeEdges[n])
                {
                    var f = map.edges[fi]; if (f == q || f == twin || f.a == f.b || Vector2.Dot(OutDir(f, n), OutDir(q, n)) < ThroughCos) continue;
                    for (int k = inner ? 1 : 0; k < (inner ? 2 : 3); k++)
                    {
                        var p = k == 0 ? c : k == 1 ? c + lf * eP : c - lf * eM; CityElevation.ProjectOn(f, p, out float sf); if ((f.a == n ? sf : f.length - sf) < 0.05f) continue;
                        var tf = f.TangentAt(sf); var v = p - f.PointAt(sf); float lat = v.x * -tf.y + v.y * tf.x; LineModel.Extents(f, sf, out float fM, out float fP); if (lat > -fM - 0.6f && lat < fP + 0.6f) return false;
                    }
                }
                return true;
            }
        static float SpMouthAt(CityMap map, Trims t, CityMap.Edge e, int n) { float m = SpTwinMouth(map, t, e, n); return m >= 0f ? m : t.TrimAt(e, n); }
        public static int SpTwinMouthCount; public static float SpTwinMouthM;
        /// <summary>The control trims of the junctions with a survey patch: those halves' mouths moved in.</summary>
        static void SpTwinMouths(CityMap map, Trims t)
        {
            SpTwinMouthCount = 0; SpTwinMouthM = 0f; if (!SpGen8On || !SurveyPatchOn || !SurveyLanesOn) return; SpPlanEnsure(map); var to = new List<(int e, bool atA, float m)>();
            if (spPlan == null) { if (SpNodeListed(map, -1)) to = spMouths; }   // (PC139) a player: the mouths as the bake found them
            else foreach (var b in spPlan.Values) { if (SpPlanExclude.Contains(b.ownerNode) || SpKindOf(b.surveyKind) == "ramp nose") continue; foreach (int n in b.nodes) foreach (int ei in map.nodeEdges[n]) { var e = map.edges[ei]; float m = SpTwinMouth(map, t, e, n); if (m >= 0f) to.Add((ei, e.a == n, m)); } }
            spMouths = to; foreach (var x in to) { ref float at = ref (x.atA ? t.atA : t.atB)[x.e]; if (x.m >= at) continue; SpTwinMouthCount++; SpTwinMouthM += at - x.m; at = x.m; }
            if (SpTwinMouthCount > 0) Debug.Log($"[SurveyPatch] {SpTwinMouthCount} mouths at patched junctions moved in to the crossing road, {SpTwinMouthM / SpTwinMouthCount:0.0} m on average");
        }

        // ------------------------------------------------------------------ for the tools: where the medians' noses lie
        /// <summary>The tiles that hold the medians at the patched junctions' divided roads (row to 70 m out).</summary>
        public static List<Vector2Int> SpNoseTiles(CityMap map)
        {
            var o = new HashSet<Vector2Int>(); SpPlanEnsure(map); if (spPlan == null) return new List<Vector2Int>(); MsChains(map);
            foreach (var b in spPlan.Values)
            {
                if (SpPlanExclude.Contains(b.ownerNode)) continue;
                foreach (int n in b.nodes) foreach (int ei in map.nodeEdges[n])
                {
                    var e = map.edges[ei]; if (!e.oneway || e.link || msOf[ei] == null) continue;
                    for (float d = 0f; d <= 70f; d += 10f) { var p = e.PointAt(e.a == n ? Mathf.Min(d, e.length) : Mathf.Max(0f, e.length - d)); o.Add(new Vector2Int(Mathf.FloorToInt(p.x / TileSize), Mathf.FloorToInt(p.y / TileSize))); }
                }
            }
            var l = new List<Vector2Int>(o); l.Sort((x, y) => x.y != y.y ? x.y.CompareTo(y.y) : x.x.CompareTo(y.x)); return l;
        }
        /// <summary>The medians of one tile, read row by row (MsTrace says each row).</summary>
        public static void MsSolveForTools(CityMap map, Trims world, Vector2 min, Vector2 max) { var t = SurfaceTrims(map, world); MsSolve(map, t, min, max); }

        // ------------------------------------------------------------------ the raised islands inside a slip junction
        /// <summary>The land between the roads inside an outline (all in the patch's frame): everything the ribbons and the
        /// member junctions' own mouths leave free, at least 0.9 m wide, that touches neither the outline nor a surveyed island.
        /// Clockwise rings.</summary>
        static List<List<Vector2>> SpIslandsOf(CityMap map, Trims t, SpExt ext, HashSet<int> nodes, List<JunctionOutline.Arm> arms, float[] row, Vector2 origin, List<Vector2> outline, List<List<Vector2>> holes)
        {
            const float G = 0.2f, Inset = 0.15f, Open = 0.45f, MinArea = 6f, MaxArea = 450f;
            var res = new List<List<Vector2>>();
            Vector2 lo = outline[0], hi = outline[0]; foreach (var p in outline) { lo = Vector2.Min(lo, p); hi = Vector2.Max(hi, p); }
            lo -= Vector2.one; hi += Vector2.one;
            int w = Mathf.CeilToInt((hi.x - lo.x) / G) + 1, h = Mathf.CeilToInt((hi.y - lo.y) / G) + 1; if ((long)w * h > 2500000L) return res;
            var m = new byte[w * h];   // 0 outside, 1 free, 2 a road, 3 a surveyed island
            void Fill(List<Vector2> poly, byte v, byte only)
            {
                var xs = new List<float>(8);
                for (int j = 0; j < h; j++)
                {
                    float y = lo.y + j * G; xs.Clear();
                    for (int i = 0, k = poly.Count - 1; i < poly.Count; k = i++) { var a = poly[i]; var b = poly[k]; if ((a.y > y) != (b.y > y)) xs.Add(a.x + (y - a.y) / (b.y - a.y) * (b.x - a.x)); }
                    xs.Sort();
                    for (int q = 0; q + 1 < xs.Count; q += 2)
                    {
                        int i0 = Mathf.Max(0, Mathf.CeilToInt((xs[q] - lo.x) / G)), i1 = Mathf.Min(w - 1, Mathf.FloorToInt((xs[q + 1] - lo.x) / G));
                        for (int i = i0; i <= i1; i++) if (only == 255 || m[j * w + i] == only) m[j * w + i] = v;
                    }
                }
            }
            Fill(outline, 1, 255); foreach (var hh in holes) Fill(hh, 3, 1);
            void Ribbon(CityMap.Edge e, float s0, float s1)
            {
                // piece by piece (a curved road's whole border can cross itself)
                float ps = s0; Vector2 pl = default, pr = default; bool first = true;
                for (float s = s0; ; s += 1f)
                {
                    float q = Mathf.Min(s, s1); var tg = e.TangentAt(q); var lf = new Vector2(-tg.y, tg.x); LineModel.Extents(e, q, out float eM, out float eP);
                    var c = e.PointAt(q) - origin; var l = c + lf * eP; var r = c - lf * eM;
                    if (!first) Fill(new List<Vector2> { pl, l, r, pr }, 2, 1);
                    first = false; pl = l; pr = r; ps = q; if (q >= s1 - 1e-4f) break;
                }
            }
            var done = new HashSet<int>();
            foreach (int n in nodes)
                foreach (int ei in map.nodeEdges[n]) { var e = map.edges[ei]; if (e.a == e.b || !nodes.Contains(e.a) || !nodes.Contains(e.b) || !done.Add(ei)) continue; Ribbon(e, 0f, e.length); }
            for (int i = 0; i < arms.Count; i++) { var e = map.edges[arms[i].id]; float r = Mathf.Min(row[i] + 1f, e.length); if (arms[i].fromA) Ribbon(e, 0f, r); else Ribbon(e, e.length - r, e.length); }
            // the member junctions' own mouths: the hull of the arms' corners at the rule's trims
            var seen = new HashSet<int>();
            foreach (int n in nodes)
            {
                if (map.nodeEdges[n].Count < 3 || !seen.Add(n)) continue;
                var P = new List<Vector2>(); var cl = t.ClusterOfNode(n); var mem = new List<int>(); if (ext.core.Contains(n)) { foreach (int q in ext.core) { mem.Add(q); seen.Add(q); } } else if (cl != null) { foreach (int q in cl.nodes) { mem.Add(q); seen.Add(q); } } else mem.Add(n);
                foreach (int q in mem)
                    foreach (int ei in map.nodeEdges[q])
                    {
                        var e = map.edges[ei]; if (e.a == e.b || (mem.Contains(e.a) && mem.Contains(e.b))) continue; bool fa = e.a == q; float tm = Mathf.Min((t.control ?? t).TrimAt(e, q), e.length * 0.5f);
                        if (!e.link) tm = Mathf.Max(tm, Mathf.Min(SpCapOf(e, q) < 25f ? SpCapOf(e, q) + 3.6f : 0f, e.length * 0.5f));   // as far as its crosswalk
                        float s = fa ? tm : e.length - tm; var tg = e.TangentAt(s); var lf = new Vector2(-tg.y, tg.x); LineModel.Extents(e, s, out float eM, out float eP); var c = e.PointAt(s) - origin;
                        P.Add(c + lf * eP); P.Add(c - lf * eM);
                    }
                if (P.Count >= 3) Fill(SpHull(P), 2, 1);
            }
            // the distance of every free place to the nearest road (chamfer 5-7-11, metres)
            var d = new float[w * h]; const float A = 1f, B = 1.4142f, C = 2.2361f;
            for (int i = 0; i < d.Length; i++) d[i] = m[i] == 1 ? 1e6f : 0f;
            for (int j = 0; j < h; j++) for (int i = 0; i < w; i++)
                { int k = j * w + i; if (d[k] == 0f) continue; float v = d[k];
                  void T(int di, int dj, float c) { int x = i + di, y = j + dj; if (x < 0 || y < 0 || x >= w || y >= h) { v = Mathf.Min(v, c); return; } v = Mathf.Min(v, d[y * w + x] + c); }
                  T(-1, 0, A); T(0, -1, A); T(-1, -1, B); T(1, -1, B); T(-2, -1, C); T(2, -1, C); T(-1, -2, C); T(1, -2, C); d[k] = v; }
            for (int j = h - 1; j >= 0; j--) for (int i = w - 1; i >= 0; i--)
                { int k = j * w + i; if (d[k] == 0f) continue; float v = d[k];
                  void T(int di, int dj, float c) { int x = i + di, y = j + dj; if (x < 0 || y < 0 || x >= w || y >= h) { v = Mathf.Min(v, c); return; } v = Mathf.Min(v, d[y * w + x] + c); }
                  T(1, 0, A); T(0, 1, A); T(1, 1, B); T(-1, 1, B); T(2, 1, C); T(-2, 1, C); T(1, 2, C); T(-1, 2, C); d[k] = v; }
            for (int i = 0; i < d.Length; i++) d[i] = Mathf.Max(0f, d[i] - 0.5f) * G;
            // each piece of the land: it touches the outline or a surveyed island (open ground, a shoulder: not ours) or it is an island
            var lab = new int[w * h]; int nl = 0; var st = new Stack<int>();
            for (int k0 = 0; k0 < d.Length; k0++)
            {
                if (lab[k0] != 0 || d[k0] < Inset + Open) continue;
                nl++; lab[k0] = nl; st.Push(k0); var cells = new List<int>(); bool open = false; float fat = 0f;
                while (st.Count > 0)
                {
                    int k = st.Pop(); cells.Add(k); fat = Mathf.Max(fat, d[k]); int i = k % w, j = k / w;
                    int rr = Mathf.CeilToInt((Inset + Open) / G) + 3;
                    if (cells.Count % 3 == 0) for (int dj = -rr; dj <= rr && !open; dj += rr) for (int di = -rr; di <= rr; di += rr) { int x = i + di, y = j + dj; if (x < 0 || y < 0 || x >= w || y >= h || m[y * w + x] == 0 || m[y * w + x] == 3) { open = true; break; } }
                    for (int q = 0; q < 4; q++) { int x = i + (q == 0 ? 1 : q == 1 ? -1 : 0), y = j + (q == 2 ? 1 : q == 3 ? -1 : 0); if (x < 0 || y < 0 || x >= w || y >= h) continue; int kk = y * w + x; if (lab[kk] == 0 && d[kk] >= Inset + Open) { lab[kk] = nl; st.Push(kk); } }
                }
                if (open) continue;
                // a fat piece (a corner triangle) keeps 0.45 m off the roads, a narrow one (a median) 0.15 m
                float inset = fat > 1.6f ? Inset + 0.3f : Inset, lev = inset + Open;
                var ringI = SpContour(d, lab, nl, w, h, lev, lo, G); if (ringI == null || ringI.Count < 4) continue;
                ringI = SpSimplify(ringI, 0.1f); if (ringI.Count < 3) continue; ringI = SpRound(ringI, true);
                var grown = SpGrow(ringI, Open); if (grown == null) continue;
                float ar = Mathf.Abs(SpArea(grown)); if (ar < MinArea || ar > MaxArea) continue;
                bool ok = true; foreach (var p in grown) if (!JunctionOutline.InPoly(outline, p)) { ok = false; break; }
                if (!ok) continue;
                if (SpArea(grown) > 0f) grown.Reverse();
                res.Add(grown);
            }
            return res;
        }
        static List<Vector2> SpHull(List<Vector2> P)
        {
            P.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y)); var H = new List<Vector2>();
            for (int pass = 0; pass < 2; pass++)
            {
                int start = H.Count;
                foreach (var p in P) { while (H.Count >= start + 2 && SpCross(H[H.Count - 1] - H[H.Count - 2], p - H[H.Count - 2]) <= 0f) H.RemoveAt(H.Count - 1); H.Add(p); }
                H.RemoveAt(H.Count - 1); P.Reverse();
            }
            return H;
        }
        /// <summary>The outer line of one labelled piece at the level (marching squares, linear), anticlockwise or clockwise as found.</summary>
        static List<Vector2> SpContour(float[] d, int[] lab, int id, int w, int h, float lev, Vector2 lo, float G)
        {
            float V(int i, int j) => i < 0 || j < 0 || i >= w || j >= h ? 0f : d[j * w + i];
            bool Mine(int i, int j) { for (int dj = 0; dj <= 1; dj++) for (int di = 0; di <= 1; di++) { int x = i + di, y = j + dj; if (x >= 0 && y >= 0 && x < w && y < h && lab[y * w + x] == id) return true; } return false; }
            var next = new Dictionary<long, (long to, Vector2 at)>();
            long HKey(int i, int j) => ((long)j * (w + 2) + i) * 2L;          // the crossing on the edge (i,j)-(i+1,j)
            long VKey(int i, int j) => ((long)j * (w + 2) + i) * 2L + 1L;     // on (i,j)-(i,j+1)
            Vector2 HP(int i, int j) { float a = V(i, j), b = V(i + 1, j); return lo + new Vector2((i + Mathf.Clamp01((lev - a) / (b - a))) * G, j * G); }
            Vector2 VP(int i, int j) { float a = V(i, j), b = V(i, j + 1); return lo + new Vector2(i * G, (j + Mathf.Clamp01((lev - a) / (b - a))) * G); }
            for (int j = 0; j + 1 < h; j++) for (int i = 0; i + 1 < w; i++)
            {
                if (!Mine(i, j)) continue;
                int c = (V(i, j) >= lev ? 1 : 0) | (V(i + 1, j) >= lev ? 2 : 0) | (V(i + 1, j + 1) >= lev ? 4 : 0) | (V(i, j + 1) >= lev ? 8 : 0); if (c == 0 || c == 15) continue;
                void Seg(int a, int b) { long K(int s) => s == 0 ? HKey(i, j) : s == 1 ? VKey(i + 1, j) : s == 2 ? HKey(i, j + 1) : VKey(i, j); Vector2 Q(int s) => s == 0 ? HP(i, j) : s == 1 ? VP(i + 1, j) : s == 2 ? HP(i, j + 1) : VP(i, j); next[K(a)] = (K(b), Q(a)); }
                // the piece on the left of every step (anticlockwise)
                switch (c) { case 1: Seg(0, 3); break; case 2: Seg(1, 0); break; case 3: Seg(1, 3); break; case 4: Seg(2, 1); break; case 5: Seg(0, 3); Seg(2, 1); break; case 6: Seg(2, 0); break; case 7: Seg(2, 3); break;
                    case 8: Seg(3, 2); break; case 9: Seg(0, 2); break; case 10: Seg(1, 0); Seg(3, 2); break; case 11: Seg(1, 2); break; case 12: Seg(3, 1); break; case 13: Seg(0, 1); break; case 14: Seg(3, 0); break; }
            }
            List<Vector2> best = null; float ba = 0f; var used = new HashSet<long>();
            foreach (var k0 in new List<long>(next.Keys))
            {
                if (used.Contains(k0)) continue; var l = new List<Vector2>(); long k = k0; bool closed = false;
                while (next.TryGetValue(k, out var nx)) { if (!used.Add(k)) break; l.Add(nx.at); k = nx.to; if (k == k0) { closed = true; break; } }
                if (!closed || l.Count < 4) continue; float a = Mathf.Abs(SpArea(l)); if (a > ba) { ba = a; best = l; }
            }
            return best;
        }
        /// <summary>A closed ring with the points a chord of tol keeps (Douglas-Peucker from its two farthest points).</summary>
        static List<Vector2> SpSimplify(List<Vector2> r, float tol)
        {
            int n = r.Count, ia = 0, ib = 0; float bd = -1f; for (int i = 0; i < n; i++) { float d = (r[i] - r[0]).sqrMagnitude; if (d > bd) { bd = d; ib = i; } }
            bd = -1f; for (int i = 0; i < n; i++) { float d = (r[i] - r[ib]).sqrMagnitude; if (d > bd) { bd = d; ia = i; } }
            var keep = new bool[n]; keep[ia] = keep[ib] = true; var st = new Stack<(int, int)>(); st.Push((ia, ib)); st.Push((ib, ia));
            while (st.Count > 0)
            {
                var (a, b) = st.Pop(); int cnt = (b - a + n) % n; if (cnt < 2) continue; var A = r[a]; var D = r[b] - A; float L = D.magnitude; float worst = tol; int wi = -1;
                for (int q = 1; q < cnt; q++) { int k = (a + q) % n; float d = L > 1e-5f ? Mathf.Abs(SpCross(D, r[k] - A)) / L : (r[k] - A).magnitude; if (d > worst) { worst = d; wi = k; } }
                if (wi >= 0) { keep[wi] = true; st.Push((a, wi)); st.Push((wi, b)); }
            }
            var o = new List<Vector2>(); for (int i = 0; i < n; i++) if (keep[i]) o.Add(r[i]); return o;
        }
        /// <summary>An anticlockwise ring grown by g with round corners.</summary>
        static List<Vector2> SpGrow(List<Vector2> r, float g)
        {
            if (SpArea(r) < 0f) r.Reverse(); int n = r.Count; var o = new List<Vector2>(n * 3);
            for (int i = 0; i < n; i++)
            {
                var a = r[(i + n - 1) % n]; var b = r[i]; var c = r[(i + 1) % n]; var d0 = (b - a).normalized; var d1 = (c - b).normalized; if (d0.sqrMagnitude < 0.5f || d1.sqrMagnitude < 0.5f) continue;
                var n0 = new Vector2(d0.y, -d0.x); var n1 = new Vector2(d1.y, -d1.x); float turn = Mathf.Atan2(SpCross(d0, d1), Vector2.Dot(d0, d1));
                if (turn <= 0.05f) { var s = (n0 + n1).normalized; o.Add(b + s * (g / Mathf.Max(0.5f, Vector2.Dot(s, n0)))); continue; }
                int q = Mathf.Max(1, Mathf.CeilToInt(turn / 0.4f)); for (int z = 0; z <= q; z++) { float an = turn * z / q, cs = Mathf.Cos(an), sn = Mathf.Sin(an); o.Add(b + new Vector2(n0.x * cs - n0.y * sn, n0.x * sn + n0.y * cs) * g); }
            }
            for (int i = o.Count - 1; i > 0; i--) if ((o[i] - o[i - 1]).sqrMagnitude < 0.0025f) o.RemoveAt(i);
            return o.Count >= 3 ? o : null;
        }

        /// <summary>A mark whose line has a lateral of its own (not a layout line's): a gore's two lines, an aux lane's.</summary>
        static bool SpOwnLat(PaintMark mk) => SpGen8On && (mk.style == MkCH || mk.style == MkGoreCH || ((mk.style == MkAuxDW || mk.style == MkAuxLS) && mk.lanes < 2));
        static readonly List<LineModel.LineAt> spOwn = new List<LineModel.LineAt>(12);
        static float SpMarkLat(PaintMark mk, CityMap.Edge e, float s, List<PaintMark> all)
        {
            if (mk.style == MkCH) { LineModel.LinesAt(e, s, spOwn); foreach (var l in spOwn) if (l.k == mk.k) return l.lat; return float.NaN; }
            if (mk.style == MkGoreCH)
            {
                foreach (var h in all) if (h.style == MkCH && h.zone == mk.zone && h.k >= 0) { LineModel.LinesAt(e, s, spOwn); foreach (var l in spOwn) if (l.k == h.k) return GoreDrawn(mk, e, s, l.lat); break; }
                return GoreLat(mk, e, s);
            }
            float la = AuxThroughLat(e, s, mk.side); if (float.IsNaN(la) || mk.style == MkAuxLS || !mk.mirror) return la;
            return la + mk.side * (LineModel.AuxLineShift(e, s, mk.side) - LineModel.AuxFilletAt(e, s, mk.side) - mk.lanes * RoadProfiles.LaneM);
        }

        /// <summary>The ribbon does not draw layout line k there: switched off, or a mark in its place: a gore's wide white line, (LANES-9) a turn
        /// lane's solid line, its dots. A carried line is one strip with its gaps in the texture: it took the whole place, and the solid line of the
        /// mark was never seen inside a patch (The Plaza e3210: dashes between the turn lanes for 35 m).</summary>
        static bool SpLineAway(CityMap.Edge e, int k, float s)
        {
            if (SpLineOff(e, k, s)) return true; if (!SpGen8On) return false; var ms = MarksOf(e.index); if (ms == null) return false;
            foreach (var mk in ms) if ((mk.style == MkCH || (SpSolidLineOn && (mk.style == MkLS || mk.style == MkYS || mk.style == MkDW))) && mk.k == k && k >= 0 && s >= Mathf.Min(mk.s0, mk.s1) && s <= Mathf.Max(mk.s0, mk.s1)) return true; return false;
        }
        /// <summary>Does the medians' pass lay the island in this hole (one owner: its solid)?</summary>
        static bool SpHoleTaken(JunctionOutline.Result r, List<Vector2> h, Vector2 org)
        {
            if (!KerbReturnOn || !MedianSolidOn) return false; int hit = 0, all = 0;
            for (int i = 0; i < h.Count; i++) { var a = h[i]; var d = h[(i + 1) % h.Count] - a; float L = d.magnitude; if (L < 0.4f) continue; d /= L; var m = a + d * (0.5f * L) + new Vector2(d.y, -d.x) * 0.5f; if (!JunctionOutline.InPoly(h, m)) continue; all++; if (MsStripAt(m + org, r.HeightAt(m))) hit++; }
            return all > 0 && hit * 2 > all;
        }

        /// <summary>On an island the patch itself raises (the sweep of ground lying on pavement leaves it).</summary>
        static bool SpOnIsland(Vector3 w)
        {
            for (int i = 0; i < rsHere.Count; i++)
            {
                var b = rsHere[i]; if (!b.survey || b.res.ringHoles.Count == 0) continue; var p = new Vector2(w.x, w.z) - b.origin; if (p.x < b.min.x || p.x > b.max.x || p.y < b.min.y || p.y > b.max.y) continue;
                foreach (var h in b.res.ringHoles) if (JunctionOutline.InPoly(h, p) && w.y > b.res.HeightAt(p) + 0.05f) return true;
            }
            return false;
        }
        /// <summary>The slips among the roads inside: a link that leaves a road at an acute angle at both its ends, neither end on the main junction
        /// (a ramp that runs through the patch to the main junction is a leg, not a slip).</summary>
        static HashSet<int> SpSlipEdges(CityMap map, JunctionSurfaces.Built js)
        {
            if (js.slipEdges != null) return js.slipEdges; var got = new HashSet<int>();
            if (js.slip)
                foreach (int e0 in js.inside)
                {
                    if (!map.edges[e0].link || got.Contains(e0)) continue; var chain = new List<int> { e0 }; bool ok = true;
                    for (int end = 0; end < 2 && ok; end++)
                    {
                        int cur = e0, n = end == 0 ? map.edges[e0].a : map.edges[e0].b;
                        for (int g = 0; g < 8 && map.nodeEdges[n].Count == 2; g++) { int o = map.nodeEdges[n][0] == cur ? map.nodeEdges[n][1] : map.nodeEdges[n][0]; if (!map.edges[o].link || !js.inside.Contains(o)) break; chain.Add(o); cur = o; n = map.edges[o].a == n ? map.edges[o].b : map.edges[o].a; }
                        if (n == js.mainNode) { ok = false; break; } var d = OutDir(map.edges[cur], n); float best = -1f; foreach (int fi in map.nodeEdges[n]) if (fi != cur) best = Mathf.Max(best, Vector2.Dot(d, OutDir(map.edges[fi], n))); ok = best > 0.6f;
                    }
                    if (ok) foreach (int c in chain) got.Add(c);
                }
            return js.slipEdges = got;
        }
        /// <summary>Where a slip leaves a road the road itself goes straight on: its lines run to the node, not to the old junction's mouth.</summary>
        static bool SpSlipJoint(CityMap map, JunctionSurfaces.Built js, int e, int n)
        {
            if (!js.slip) return false; var S = SpSlipEdges(map, js); if (S.Contains(e)) return false; bool slip = false; int on = -1, more = 0; foreach (int fi in map.nodeEdges[n]) { if (fi == e) continue; if (S.Contains(fi)) slip = true; else { on = fi; more++; } }
            return slip && more == 1 && Vector2.Dot(OutDir(map.edges[e], n), OutDir(map.edges[on], n)) < -0.8f;
        }

        /// <summary>Does road e end on road f, which goes straight on there (a side road's lines stop at f's edge line, n307)?</summary>
        static bool SpGivesTo(CityMap map, int e, int f)
        {
            var E = map.edges[e]; var F = map.edges[f]; int n = E.a == F.a || E.a == F.b ? E.a : E.b == F.a || E.b == F.b ? E.b : -1; if (n < 0) return false; bool on = false;
            foreach (int gi in map.nodeEdges[n]) { if (gi == f) continue; var g = map.edges[gi]; float d = Vector2.Dot(OutDir(g, n), OutDir(F, n)); if (d >= -0.9f) continue; if (gi == e) return false; if (SpAwayOn && ((F.link && !E.link) || (F.link == E.link && Vector2.Dot(OutDir(g, n), OutDir(E, n)) < d))) return false;   // (that road runs on into e, straighter than into f: the slip gives way, not the road)
                on |= !g.link || F.link; }
            return on;
        }
        /// <summary>WHERE A SLIP LEAVES ITS ROAD the two roads' edge lines meet at the nose and end there: no line of the slip on the
        /// road's lanes, no edge line of the road across the slip's lane (their ribbons lie over one another as far as the nose).</summary>
        static void SpSlipTidy(CityMap map, JunctionSurfaces.Built js, Vector3 origin)
        {
            var o = new Vector2(origin.x, origin.z); var roads = new List<int>(js.inside); foreach (var a in js.res.arms) roads.Add(a.id);
            var slips = SpSlipEdges(map, js);
            foreach (var st in throughStrips)
            {
                if (st.armA < 0 || st.armB == -4 || st.c.Count < 2 || (st.c.Count == 2 && (st.c[1] - st.c[0]).sqrMagnitude < 9f) || SpGlyph(st)) continue;   // (glyphs, bars)
                bool link = slips.Contains(st.armA) || (st.armB >= 0 && slips.Contains(st.armB));
                // (a straight line is one long piece: read every half metre)
                { var c2 = new List<Vector2>(); var n2 = new List<Vector2>(); var v2 = new List<float>(); var p2 = new List<bool>(); for (int q = 0; q < st.c.Count; q++) { if (q > 0) { float L = (st.c[q] - st.c[q - 1]).magnitude; int m = Mathf.Max(1, Mathf.CeilToInt(L / 0.5f)); for (int z = 1; z < m; z++) { float f = z / (float)m; c2.Add(Vector2.Lerp(st.c[q - 1], st.c[q], f)); n2.Add(Vector2.Lerp(st.n[q - 1], st.n[q], f).normalized); v2.Add(Mathf.Lerp(st.v[q - 1], st.v[q], f)); p2.Add(st.paint[q - 1]); } p2.Add(st.paint[q - 1]); } c2.Add(st.c[q]); n2.Add(st.n[q]); v2.Add(st.v[q]); } st.c.Clear(); st.c.AddRange(c2); st.n.Clear(); st.n.AddRange(n2); st.v.Clear(); st.v.AddRange(v2); st.paint.Clear(); st.paint.AddRange(p2); }
                var cutq = new bool[st.paint.Count]; bool anyCut = false;
                for (int q = 0; q + 1 < st.c.Count && q < st.paint.Count; q++)
                {
                    var p = 0.5f * (st.c[q] + st.c[q + 1]) + o; int edgeLine = -1;
                    foreach (int fi in roads)
                    {
                        if (fi == st.armA || fi == st.armB) continue; var f = map.edges[fi]; bool gives = st.armB < 0 && SpGivesTo(map, st.armA, fi); if (slips.Contains(fi) == link && !gives) continue;
                        CityElevation.ProjectOn(f, p, out float s); if (s < 0.05f || s > f.length - 0.05f) continue;
                        var t = f.TangentAt(s); var d = p - f.PointAt(s); float lat = d.x * -t.y + d.y * t.x; LineModel.Extents(f, s, out float eM, out float eP);
                        if (lat > eP - 0.25f || lat < -eM + 0.25f) continue;
                        if (!link && !gives)
                        {
                            // a lane line of the road goes on; its edge line opens for the slip's lane
                            if (edgeLine < 0)
                            {
                                edgeLine = 0; var e = map.edges[st.armA]; CityElevation.ProjectOn(e, p, out float se);
                                if ((se < 0.05f || se > e.length - 0.05f) && st.armB >= 0) { e = map.edges[st.armB]; CityElevation.ProjectOn(e, p, out se); }
                                var te = e.TangentAt(se); var de = p - e.PointAt(se); float le = de.x * -te.y + de.y * te.x; LineModel.LinesAt(e, se, spOwn); foreach (var l in spOwn) if (Mathf.Abs(l.lat - le) < 0.3f && SpIsEdgeLine(e, l.k)) edgeLine = 1;
                                // (the edge line on the side away from the slip runs on: at its end the slip's ribbon lies across the whole road)
                                if (edgeLine == 1 && SpAwayOn) { float far = 0f; foreach (float ds in new[] { -12f, 12f }) { var q9 = f.PointAt(Mathf.Clamp(s + ds, 0f, f.length)); CityElevation.ProjectOn(e, q9, out float s9); var t9 = e.TangentAt(s9); var d9 = q9 - e.PointAt(s9); float l9 = d9.x * -t9.y + d9.y * t9.x; if (Mathf.Abs(l9) > Mathf.Abs(far)) far = l9; } if (Mathf.Abs(far) > 1f && far * le < 0f) { SpAwayThrough++; edgeLine = -1; continue; } }
                            }
                            if (edgeLine == 0) break;
                        }
                        cutq[q] = anyCut = true; break;
                    }
                }
                if (anyCut)
                {
                    // a slip's line ends where it first meets the road: what comes out on the far side of the lane is no line
                    int b0 = -1, bn = 0; for (int q = 0; q < cutq.Length; q++) { if (cutq[q]) continue; int e0 = q; while (e0 < cutq.Length && !cutq[e0]) e0++; if (e0 - q > bn) { bn = e0 - q; b0 = q; } q = e0; }
                    for (int q = 0; q < cutq.Length; q++) if (cutq[q] || (link && (q < b0 || q >= b0 + bn))) st.paint[q] = false;
                }
                SpThinStrip(st);
            }
        }

        // (ROADSALL-67) A bar of a crosswalk is no line: it is never cut where a line comes over it. Bars under 3 m were left out by their length alone; the photo's 10 ft ones (3.00 m, some 3.0001) were cut,
        // and SpCutAt gives a cut end a line's unit normal: a bar 0.6 m wide ended 2 m wide, six of them one white saw-toothed band (Wendover Road at Monroe, n10094). PSX_CITY_SP_GLYPHWHOLE=0: as before.
        static readonly bool SpGlyphWholeOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SP_GLYPHWHOLE") != "0";
        /// <summary>A crosswalk's bar, an arrow, a letter: RsPoly's strips carry their half width in the normal (half = 1).</summary>
        static bool SpGlyph(ThroughStrip s) => SpGlyphWholeOn && s.half >= 0.99f;
        /// <summary>The tools: every junction whose crosswalk bars or arrows a line's crossing cuts (PSX_CITY_SP_GLYPHWHOLE=0 shows the ones that were).</summary>
        public static List<string> SpCutGlyphs(CityMap map, Trims world)
        {
            var r = new List<string>(); var t = SurfaceTrims(map, world);
            foreach (var js in JunctionSurfaces.All)
            {
                if (!js.survey || !js.Solved) continue; int n = 0; Vector2 at = default;
                try { ReleaseStrips(); SpThroughLines(map, t, js, Vector3.zero); SpCarryLines(map, t, js, Vector3.zero); SpEdgeLines(map, js, Vector3.zero); SpGlyphs(map, t, js, Vector3.zero); SpStopBars(map, t, js, Vector3.zero); SpMarkLines(map, t, js, Vector3.zero); foreach (var st in throughStrips) if (st.half >= 0.99f && st.c.Count > 2) { n++; at = st.c[1]; } } catch (System.Exception ex) { r.Add($"n{js.ownerNode}\t{ex.GetType().Name}"); }
                ReleaseStrips(); if (n > 0) r.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "n{0}\t{1}\t{2:0.0}\t{3:0.0}", js.ownerNode, n, at.x, at.y));
            }
            return r;
        }
        public static int SpCrossCut;
        /// <summary>TWO ROADS' LINES NEVER CROSS IN A PATCH: where the line of one comes over the line of another, the one that is only carried in
        /// from its row ends there (two such lines: both, the point of a gore); of two that run through, the slip's, then the lesser road's.</summary>
        static void SpCrossTidy(CityMap map, JunctionSurfaces.Built js, Vector3 origin)
        {
            if (!LineModel.PatchLinesOn || !js.survey || SpStays(map, js)) { SpCrossTidyCore(map, js, origin, false); return; }
            // (LANES 12-24) on a road that arrives here nothing was ever 'on its row', and sometimes the wrong end of its line was dropped (n3604: 2 m of double yellow missing). Both ways, and the
            // right rows are taken only where they leave more line than today: two halves' lines that meet would both end by them (n14827, n1051: the street without a yellow line)
            var S = throughStrips; var was = new List<(List<Vector2> c, List<Vector2> n, List<float> v, List<bool> p)>(S.Count); foreach (var s in S) was.Add((new List<Vector2>(s.c), new List<Vector2>(s.n), new List<float>(s.v), new List<bool>(s.paint)));
            float Painted() { float m = 0f; foreach (var s in S) for (int i = 0; i + 1 < s.c.Count && i < s.paint.Count; i++) if (s.paint[i]) m += (s.c[i + 1] - s.c[i]).magnitude; return m; }
            void Back(List<(List<Vector2> c, List<Vector2> n, List<float> v, List<bool> p)> k) { for (int i = 0; i < S.Count; i++) { S[i].c.Clear(); S[i].c.AddRange(k[i].c); S[i].n.Clear(); S[i].n.AddRange(k[i].n); S[i].v.Clear(); S[i].v.AddRange(k[i].v); S[i].paint.Clear(); S[i].paint.AddRange(k[i].p); } }
            int cut = SpCrossCut; SpCrossTidyCore(map, js, origin, true); if (SpCrossCut == cut) return; float mine = Painted(); int cutMine = SpCrossCut; var hold = new List<(List<Vector2> c, List<Vector2> n, List<float> v, List<bool> p)>(S.Count); foreach (var s in S) hold.Add((new List<Vector2>(s.c), new List<Vector2>(s.n), new List<float>(s.v), new List<bool>(s.paint)));
            Back(was); SpCrossCut = cut; SpCrossTidyCore(map, js, origin, false); if (mine > Painted() + 0.5f) { Back(hold); SpCrossCut = cutMine; SpRowRight++; }
        }
        /// <summary>A patch where the seat census (12-24) finds one kind of fault more than before with these repairs (n13140: a corner in a white line): it stays as it is.</summary>
        static bool SpStays(CityMap map, JunctionSurfaces.Built js) => map.listHash == 0xb2aa3453u && js.nodes.Contains(13140);
        /// <summary>Patches where the right rows left more of a line (counter for the tools).</summary>
        public static int SpRowRight;
        static void SpCrossTidyCore(CityMap map, JunctionSurfaces.Built js, Vector3 origin, bool rows)
        {
            var o = new Vector2(origin.x, origin.z); var S = throughStrips; int n = S.Count; var slipE = SpSlipEdges(map, js);
            // 1 / 2: the strip starts / ends on its arm's row
            int At(ThroughStrip s, Vector2 p) { if (!js.rowOf.TryGetValue(s.armA, out float r) && !(s.armB >= 0 && js.rowOf.TryGetValue(s.armB, out r))) return 0; foreach (int ei in new[] { s.armA, s.armB }) if (ei >= 0 && js.rowOf.TryGetValue(ei, out float row)) { var eR = map.edges[ei]; CityElevation.ProjectOn(eR, p + o, out float sp); if (rows && !js.nodes.Contains(eR.a)) sp = eR.length - sp;   /* (from the junction) */ if (Mathf.Abs(sp - row) < 0.8f) return 1; } return 0; }
            int Rank(int e) => e < 0 ? 0 : map.edges[e].link ? 1 : 10 + map.edges[e].cls;   // (a slip gives way to the ramp it leaves)
            for (int i = 0; i < n; i++)
            {
                var A = S[i]; if (A.armA < 0 || A.armB == -4 || A.c.Count < 2 || SpGlyph(A)) continue;
                for (int j = i + 1; j < n; j++)
                {
                    var B = S[j]; if (B.armA < 0 || B.armB == -4 || B.c.Count < 2 || SpGlyph(B)) continue; if (A.armA == B.armA || (A.armB >= 0 && (A.armB == B.armA || A.armB == B.armB)) || (B.armB >= 0 && B.armB == A.armA)) continue;
                    if (A.c.Count <= 2 && B.c.Count <= 2 && ((A.c[1] - A.c[0]).sqrMagnitude < 9f || (B.c[1] - B.c[0]).sqrMagnitude < 9f)) continue; if (A.x1 < B.x0 || B.x1 < A.x0 || A.z1 < B.z0 || B.z1 < A.z0) continue;
                    for (int qa = 0; qa + 1 < A.c.Count && qa < A.paint.Count; qa++)
                        for (int qb = 0; qb + 1 < B.c.Count && qb < B.paint.Count; qb++)
                        {
                            if (!A.paint[qa] || !B.paint[qb] || !SpSegX(A.c[qa], A.c[qa + 1], B.c[qb], B.c[qb + 1])) continue;
                            // a piece of line is cut at the crossing, not dropped whole
                            var da = A.c[qa + 1] - A.c[qa]; var db = B.c[qb + 1] - B.c[qb]; float den = SpCross(da, db); if (Mathf.Abs(den) < 1e-9f) continue; float f = SpCross(B.c[qb] - A.c[qa], db) / den, g = SpCross(B.c[qb] - A.c[qa], da) / den;
                            int a0 = At(A, A.c[0]), a1 = At(A, A.c[A.c.Count - 1]), b0 = At(B, B.c[0]), b1 = At(B, B.c[B.c.Count - 1]); bool ca = a0 + a1 == 1, cb = b0 + b1 == 1; bool cutA, cutB;
                            bool sa = slipE.Contains(A.armA), sb = slipE.Contains(B.armA); if (sa != sb) { cutA = sa; cutB = sb; } else if (ca && cb) cutA = cutB = true; else if (ca != cb) { cutA = ca; cutB = cb; } else { int ra = Mathf.Max(Rank(A.armA), Rank(A.armB)), rb = Mathf.Max(Rank(B.armA), Rank(B.armB)); cutA = ra != rb ? ra < rb : A.c.Count < B.c.Count; cutB = !cutA; }
                            if (cutA) { SpCutAt(A, qa, f, a0 != a1 ? a0 == 1 : 2 * qa >= A.c.Count); SpCrossCut++; }
                            if (cutB) { SpCutAt(B, qb, g, b0 != b1 ? b0 == 1 : 2 * qb >= B.c.Count); SpCrossCut++; }
                        }
                }
            }
        }
        /// <summary>Ends a strip at the share f of its piece q: everything after it (keepStart) or before it is not painted.</summary>
        static void SpCutAt(ThroughStrip st, int q, float f, bool keepStart)
        {
            { float back = 0.08f / Mathf.Max(0.01f, (st.c[q + 1] - st.c[q]).magnitude); f = keepStart ? Mathf.Max(f - back, 0.5f * f) : Mathf.Min(f + back, 0.5f * (1f + f)); }   // (a hand short of the other line)
            st.c.Insert(q + 1, Vector2.Lerp(st.c[q], st.c[q + 1], f)); st.n.Insert(q + 1, Vector2.Lerp(st.n[q], st.n[q + 1], f).normalized); st.v.Insert(q + 1, Mathf.Lerp(st.v[q], st.v[q + 1], f)); st.paint.Insert(q + 1, st.paint[q]);
            if (keepStart) for (int k = q + 1; k < st.paint.Count; k++) st.paint[k] = false; else for (int k = 0; k <= q; k++) st.paint[k] = false;
        }

        /// <summary>The slip junction solved at this node (null: none).</summary>
        static JunctionSurfaces.Built SpSlipAt(Trims trims, int node) { if (trims == null || trims.control == null || !SurveyPatchOn) return null; var b = JunctionSurfaces.AtNode(node); return b != null && b.survey && b.slip && b.Solved ? b : null; }
        /// <summary>Along a slip junction's long side the kerb and walk are those of the road it runs beside (its surveyed walk there: a walk,
        /// the kerb alone, in the country neither), not one arm's walk carried 60 m round to the next.</summary>
        static float SpInsideWalkW(CityMap map, JunctionSurfaces.Built js, Vector2 p, float want)
        {
            float bd = 6f, res = want;
            foreach (int ei in js.inside)
            {
                var e = map.edges[ei]; CityElevation.ProjectOn(e, p, out float s); if (s < 0.05f || s > e.length - 0.05f) continue;
                var t = e.TangentAt(s); var d = p - e.PointAt(s); float lat = d.x * -t.y + d.y * t.x; LineModel.Extents(e, s, out float eM, out float eP); int side = lat > 0f ? 1 : -1; float off = Mathf.Abs(lat) - (side > 0 ? eP : eM);
                if (off < -1.5f || Mathf.Abs(off) >= bd) continue; bd = Mathf.Abs(off);
                float w = SurveyWalkAt(map, e, side, s); res = w < 0f ? want : w == 0f ? (SurveyRuralAt(map, e, s) ? 0f : Mathf.Min(want, CurbOnlyW)) : Mathf.Clamp(w, WalkMinM, 4f);
            }
            return res;
        }

        // ------------------------------------------------------------------ the paint of the roads inside
        /// <summary>The roads that lie wholly inside a slip junction (its legs, the slip) keep the lines, marks and bars their
        /// ribbons had between the old junctions' mouths, drawn on the patch.</summary>
        static void SpInsidePaint(CityMap map, Trims trims, JunctionSurfaces.Built js, Vector3 origin)
        {
            if (!js.slip || !ThroughPaintOn || trims.control == null) return;
            var c0 = trims.control; if (MarksOn) EnsureMarks(map, trims); var slipE = SpSlipEdges(map, js);
            foreach (int ei in js.inside)
            {
                var e = map.edges[ei]; float lo = map.nodeEdges[e.a].Count >= 3 && !SpSlipJoint(map, js, ei, e.a) ? c0.TrimAt(e, e.a) : 0f, hi = e.length - (map.nodeEdges[e.b].Count >= 3 && !SpSlipJoint(map, js, ei, e.b) ? c0.TrimAt(e, e.b) : 0f);
                if (hi - lo < 0.5f) continue;
                var lay = LineModel.LayoutOf(e); int slot = (int)SlotOf(e.profile, SurfaceOf(e, false));
                SpRibbonLines(e, 0.5f * (lo + hi), spCarry); var ks = new List<LineModel.LineAt>(spCarry);
                foreach (var la in ks)
                {
                    if (PwInsideOn && PwOff(e, la.k)) continue;   // (LANES 145, 12-30) its lines come from the street's profile, laid below with the marks: the ribbon's own edge line lay beside them and ran on into the median's nose (Cameron Boulevard, e11652)
                    var st = throughPool.Count > 0 ? throughPool.Pop() : new ThroughStrip(); st.armA = e.index; st.armB = -1;
                    float PH = lay.half, srcM = lay.srcM[la.k];
                    // (a turning lane round an island has white lines on both sides, not a ramp's yellow on its left)
                    if (slipE.Contains(e.index) && (lay.kind[la.k] == LineModel.KEdgeP || lay.kind[la.k] == LineModel.KYellow)) for (int k2 = 0; k2 < lay.kind.Length; k2++) if (lay.kind[k2] == LineModel.KEdgeM && !lay.synth[k2]) { srcM = lay.srcM[k2]; break; }
                    st.half = PH; st.slot = slot; st.uR = (srcM + PH) / lay.W; st.uL = (srcM - PH) / lay.W;
                    st.x0 = st.z0 = float.MaxValue; st.x1 = st.z1 = float.MinValue; bool synth = lay.synth[la.k];
                    int steps = Mathf.Max(1, Mathf.CeilToInt((hi - lo) / 0.5f)); float prev = lo;
                    for (int q = 0; q <= steps; q++)
                    {
                        float s = Mathf.Lerp(lo, hi, q / (float)steps); SpRibbonLines(e, s, raLines); float lat = float.NaN; foreach (var l2 in raLines) if (l2.k == la.k) { lat = l2.lat; break; }
                        bool gone = float.IsNaN(lat); if (gone) lat = la.lat;
                        var tg = e.TangentAt(s); var lf = new Vector2(-tg.y, tg.x); var p = e.PointAt(s) + lf * lat; var cq = new Vector2(p.x - origin.x, p.y - origin.z);
                        st.c.Add(cq); st.n.Add(lf); st.v.Add((e.vOff + e.vDir * s) / RoadVTile);
                        st.x0 = Mathf.Min(st.x0, cq.x - PH); st.x1 = Mathf.Max(st.x1, cq.x + PH); st.z0 = Mathf.Min(st.z0, cq.y - PH); st.z1 = Mathf.Max(st.z1, cq.y + PH);
                        if (q > 0) { bool dash = !synth || Mathf.Repeat(0.5f * (st.v[q] + st.v[q - 1]), 1f) < 0.25f; st.paint.Add(dash && !gone && !SpLineAway(e, la.k, 0.5f * (s + prev))); }
                        prev = s;
                    }
                    SpThinStrip(st); throughStrips.Add(st);
                }
                var ms = MarksOn ? MarksOf(e.index) : null; if (ms == null) continue;
                foreach (var mk in ms)
                {
                    if (mk.style != MkGlyph || mk.pieces == null || Mathf.Max(mk.s0, mk.s1) <= lo + 0.01f || Mathf.Min(mk.s0, mk.s1) >= hi - 0.01f) continue;
                    foreach (var pc in mk.pieces) if (pc != null && (pc.Length == 3 || pc.Length == 4)) { int g0 = throughStrips.Count; RsPoly(origin, e, pc, mk.yellow); for (int g = g0; g < throughStrips.Count; g++) throughStrips[g].armA = e.index; }
                }
            }
            foreach (var j in CitySignals.All(map, c0))
            {
                if (j.approaches == null) continue;
                foreach (var a in j.approaches)
                {
                    if (!js.nodes.Contains(a.node) || (!j.signal && a.ctl != 2) || !js.inside.Contains(a.edge)) continue;
                    float bL = a.inL, bR = a.inR; if (!OpBar(map, a, ref bL, ref bR)) continue;   // (MEDIANS 145) CityMeshes.OnePaint.cs
                    var e = map.edges[a.edge]; RsPaintU(e, false, out int slot, out float uR, out float uL); var r = a.Right; var nl = new Vector2(-r.y, r.x).normalized;
                    var st = throughPool.Count > 0 ? throughPool.Pop() : new ThroughStrip(); st.armA = a.edge; st.armB = -1; st.half = 0.225f; st.slot = slot; st.uR = uR; st.uL = uL;
                    var p0 = a.at + r * bL; var p1 = a.at + r * bR; var q0 = new Vector2(p0.x - origin.x, p0.y - origin.z); var q1 = new Vector2(p1.x - origin.x, p1.y - origin.z);
                    st.c.Add(q0); st.c.Add(q1); st.n.Add(nl); st.n.Add(nl); st.v.Add(0f); st.v.Add(0f); st.paint.Add(true);
                    st.x0 = Mathf.Min(q0.x, q1.x) - 0.5f; st.x1 = Mathf.Max(q0.x, q1.x) + 0.5f; st.z0 = Mathf.Min(q0.y, q1.y) - 0.5f; st.z1 = Mathf.Max(q0.y, q1.y) + 0.5f;
                    throughStrips.Add(st); SpBars++;
                }
            }
        }

        // ------------------------------------------------------------------ where two ages of asphalt meet
        /// <summary>THE SEAM LIES BEHIND THE CROSSWALK: where a road of one age meets a junction of the other, the junction's asphalt runs
        /// out on the road as far as its crosswalk (0.5 m past it) and ends there in one straight cut across the road. The ribbon began at
        /// the mouth in its own asphalt, so a dark rectangle of the side road lay in the crossing in front of the crosswalk (n7842). An arm
        /// with no crosswalk keeps its seam at the mouth. PSX_CITY_SP_SEAM=0: as before.</summary>
        public static readonly bool SpSeamOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SP_SEAM") != "0";
        const float SpSeamBackM = 0.5f, SpSeamMaxM = 45f;
        public static int SpSeams;
        static Trims spSeamFor; static readonly Dictionary<long, float> spSeamFar = new Dictionary<long, float>(); static readonly Dictionary<int, Vector2Int> spSeamIn = new Dictionary<int, Vector2Int>();   // (road inside a signal's junction: the two nodes of the signal it runs between)
        struct SpSeam { public float a, b; public Surface sa, sb; }   // (arcs from e.a: up to a, and from b on; a < 0, b > length: none)
        static readonly Dictionary<int, SpSeam> spSeamOf = new Dictionary<int, SpSeam>();
        /// <summary>From one node of a signal along a road, over the joints where only its name or its tags change (a track's crossing in the median), to the next node of the same signal within 60 m.</summary>
        static void SpInside(CityMap map, int[] ns, int jn, int first)
        {
            if (map.nodeEdges[jn].Count < 3) return; spWay.Clear(); int n = jn, ei = first; float len = 0f;
            for (int hop = 0; hop < 6; hop++)
            {
                var e = map.edges[ei]; if (e.a == e.b || e.link && !(OneAsphaltOn && e.length <= 30f) || e.tunnel || (len += e.length) > 60f) return;   /* (LANES-144) a short turn lane between two nodes of one signal is the junction's paving too: the dark specks in South Boulevard at Woodlawn */ spWay.Add(ei); n = e.a == n ? e.b : e.a; if (n == jn) return;
                if (map.nodeEdges[n].Count >= 3 && System.Array.IndexOf(ns, n) >= 0) { foreach (int w in spWay) spSeamIn[w] = new Vector2Int(jn, n); return; }
                var ne = map.nodeEdges[n]; if (ne.Count != 2) return; ei = ne[0] == ei ? ne[1] : ne[0];
            }
        }
        static readonly List<int> spWay = new List<int>();
        const float SpSeamFar2M = 60f;
        /// <summary>(LANES-144) One straight cut also where the halves are no pair of crosswalks: the half that leaves a signal changes its asphalt where the stop line of the half that arrives, carried across, meets it.</summary>
        static void SpHalves(CityMap map, Trims t)
        {
            spSigNodes.Clear(); SpHalfCuts = 0; foreach (var j in CitySignals.All(map, t)) if (j.signal && j.nodes != null) foreach (int n in j.nodes) spSigNodes.Add(n);
            foreach (var j in CitySignals.All(map, t))
            {
                if (!j.signal || j.nodes == null || j.approaches == null) continue;
                foreach (var ap in j.approaches)
                {
                    var e = map.edges[ap.edge]; if (!e.oneway || e.link || e.a == e.b || string.IsNullOrEmpty(e.name) || !spSeamFar.TryGetValue(((long)ap.edge << 1) | (e.b == ap.node ? 1L : 0L), out float d)) continue; float s = Mathf.Clamp(e.a == ap.node ? d : e.length - d, 0f, e.length); var p = e.PointAt(s); var u = e.TangentAt(s) * (e.a == ap.node ? 1f : -1f);
                    CityMap.Edge b = null; bool ba = false; float side = 45f, at = 0f;
                    foreach (int n in j.nodes) foreach (int oi in map.nodeEdges[n])
                    {
                        var o = map.edges[oi]; if (oi == ap.edge || !o.oneway || o.link || o.a == o.b || o.name != e.name || o.a != n || t.Internal(oi) || System.Array.IndexOf(j.nodes, o.b) >= 0) continue; if (Vector2.Dot(o.TangentAt(Mathf.Min(3f, o.length)), u) < 0.85f) continue;
                        float x = Mathf.Abs(Vector2.Dot(o.PointAt(0f) - p, new Vector2(u.y, -u.x))); if (x > side) continue; float so = -1f, last = 0f; for (float q = 0f; q <= Mathf.Min(SpSeamFar2M, o.length); q += 0.5f) { float y = Vector2.Dot(o.PointAt(q) - p, u); if (q > 0f && last < 0f && y >= 0f) { so = q - 0.5f * y / Mathf.Max(1e-4f, y - last); break; } last = y; if (q == 0f && y >= 0f) { so = 0f; break; } }
                        if (so < 0f) continue; side = x; b = o; ba = true; at = so;
                    }
                    if (!ba) continue; long kb = (long)b.index << 1; if (at < 0.5f) at = 0.5f; if (spSeamFar.TryGetValue(kb, out float was) && Mathf.Abs(was - at) < 0.3f) continue; SpHalfCuts++;
                    if (was > at + 6f && d + was - at < SpSeamFar2M) spSeamFar[((long)ap.edge << 1) | (e.b == ap.node ? 1L : 0L)] = d + was - at;   // the leaving half's own crosswalk stands well behind that line: both change there
                    else spSeamFar[kb] = at;
                }
            }
        }
        public static int SpHalfCuts;
        static readonly HashSet<int> spSigNodes = new HashSet<int>();
        static bool SpSignalNode(int n) => spSigNodes.Contains(n);
        /// <summary>Is this road the way across inside one signal's junction (no stop bar, no crosswalk on it)?</summary>
        static bool SpInsideSignal(CityMap map, Trims t, CityMap.Edge e) { if (e.length > 60f || e.link || !SpSeamOn || !SpGen8On || !SurveyPatchOn || !SurveyLanesOn) return false; SpSeamAt(map, t, e, out _); return spSeamIn.ContainsKey(e.index) && !spSeamFar.ContainsKey((long)e.index << 1) && !spSeamFar.ContainsKey(((long)e.index << 1) | 1L); }
        static Trims ttFor; static readonly Dictionary<int, Surface> ttWhole = new Dictionary<int, Surface>();
        static bool SpSeamAt(CityMap map, Trims t, CityMap.Edge e, out SpSeam q)
        {
            if (!ThruToneOn) return SpSeamAt0(map, t, e, out q);
            // (GROUND 145: ThruSeen reads these lines, they never read it)
            bool was = ttIn, y; ttIn = true; try { y = SpSeamAt0(map, t, e, out q); } finally { ttIn = was; }
            if (!y || was || e.link || e.name == null || RoadKey(e.name).Length == 0) return y;
            if (!ReferenceEquals(ttFor, t)) { ttFor = t; ttWhole.Clear(); }
            if (!ttWhole.TryGetValue(e.index, out var s))
            {
                // a few steps of the road's own asphalt between two pieces of one other tone: all of it goes with them
                var own = SurfaceOf(e, false); s = own; float lo = q.a >= 0f ? q.a : t.atA[e.index], hi = q.b < 1e9f ? q.b : e.length - t.atB[e.index];
                if (hi > lo && hi - lo < TtShortM) { var l = q.a >= 0f ? q.sa : FanSurface(map, t, e.a); var r = q.b < 1e9f ? q.sb : FanSurface(map, t, e.b); if (l == r && l != own && (l == Surface.AsphaltNew || l == Surface.AsphaltOld)) s = l; }
                ttWhole[e.index] = s;
            }
            if (s != SurfaceOf(e, false)) q = new SpSeam { a = e.length + 1f, sa = s, b = float.MaxValue };
            return true;
        }
        static bool SpSeamAt0(CityMap map, Trims t, CityMap.Edge e, out SpSeam q)
        {
            q = default; if (!SpSeamOn || !SpGen8On || !SurveyPatchOn || !SurveyLanesOn || t == null || e.link && !OneAsphaltOn) return false;
            if (!ReferenceEquals(spSeamFor, t))
            {
                spSeamFor = t; spSeamFar.Clear(); spSeamOf.Clear(); spSeamIn.Clear(); SpSeams = 0;
                foreach (var cw in CitySignals.Crosswalks(map, t))
                {
                    var ce = map.edges[cw.edge]; bool atA = ce.a == cw.node; float d = atA ? Mathf.Max(cw.sNear, cw.sFar) : ce.length - Mathf.Min(cw.sNear, cw.sFar);
                    long key = ((long)cw.edge << 1) | (atA ? 0L : 1L); d += CitySignals.CpLeanOf(map, cw) + SpSeamBackM; if (MouthPlanOn) { float bar = atA ? cw.sStop : ce.length - cw.sStop; d = ce.oneway && !atA ? bar : Mathf.Max(d, bar); }   // (MEDIANS-1222) the stop bar hides the seam
                    if (!spSeamFar.TryGetValue(key, out float o) || d > o) spSeamFar[key] = d;
                }
                // (MEDIANS-1222) a divided road's halves change their asphalt on ONE line, the stop bar's, carried across to the half that leaves the junction
                if (MouthPlanOn) foreach (var cw in CitySignals.Crosswalks(map, t))
                {
                    if (cw.twin < 0) continue; var ce = map.edges[cw.edge]; var te = map.edges[cw.twin >> 1]; bool atA = ce.a == cw.node, tA = (cw.twin & 1) == 0; if (!ce.oneway || !te.oneway || atA || !tA) continue;   // (ce arrives, te leaves)
                    CityElevation.ProjectOn(te, ce.PointAt(cw.sStop), out float sT); if (!spSeamFar.TryGetValue(cw.twin, out float dT)) continue; float lean = 2f; if (CitySignals.CwAtPhotoOn) foreach (var c2 in CitySignals.Crosswalks(map, t)) if (((long)c2.edge << 1 | (map.edges[c2.edge].a == c2.node ? 0L : 1L)) == cw.twin) lean = Mathf.Max(2f, 2f * CitySignals.CpLeanOf(map, c2) + 0.5f);   // (LANES-144) a slanted crosswalk's outermost corner is far out on one side only: the line is still the stop bar's
                    if (sT < dT - lean || sT > dT + 8f) continue;   // (a slanted crosswalk's outermost corner may stand a step past the line)
                    spSeamFar[cw.twin] = sT;
                }
                // (MEDIANS-1222) a road between two nodes of one signal is the junction's own pavement: the crossing between a divided road's halves
                if (MouthPlanOn) foreach (var j in CitySignals.All(map, t)) if (j.signal && j.nodes != null && j.nodes.Length > 1) foreach (int jn in j.nodes) foreach (int ei in map.nodeEdges[jn]) SpInside(map, j.nodes, jn, ei);
                if (MouthPlanOn && MpWatch != null) foreach (var j in CitySignals.All(map, t)) foreach (var w in MpWatch.Split(',')) if (j.nodes != null && int.TryParse(w, out int wn) && System.Array.IndexOf(j.nodes, wn) >= 0) { var sb = new System.Text.StringBuilder(); foreach (var kv in spSeamIn) if (System.Array.IndexOf(j.nodes, kv.Value.x) >= 0) sb.Append($" e{kv.Key} {map.edges[kv.Key].length:0} m {FanSurface(map, t, kv.Value.x)}/{FanSurface(map, t, kv.Value.y)} own {SurfaceOf(map.edges[kv.Key], false)} up {map.edges[kv.Key].ElevatedAt(map.edges[kv.Key].length * 0.5f)}"); Debug.Log($"[Mouths] signal {j.id} nodes {string.Join(",", j.nodes)} inside:{sb}"); }
                if (MouthPlanOn) foreach (var j in CitySignals.All(map, t)) if (j.signal && j.approaches != null) foreach (var ap in j.approaches) { long key = ((long)ap.edge << 1) | (map.edges[ap.edge].b == ap.node ? 1L : 0L); if (!spSeamFar.ContainsKey(key)) spSeamFar[key] = map.edges[ap.edge].a == ap.node ? ap.sStop : map.edges[ap.edge].length - ap.sStop; }
                if (OneAsphaltOn && MouthPlanOn) SpHalves(map, t);
            }
            if (e.link && !spSeamIn.ContainsKey(e.index)) return false;
            if (!spSeamOf.TryGetValue(e.index, out q))
            {
                q = new SpSeam { a = -1f, b = float.MaxValue }; var own = SurfaceOf(e, false);
                for (int end = 0; end < 2; end++)
                {
                    int n = end == 0 ? e.a : e.b; float trim = end == 0 ? t.atA[e.index] : t.atB[e.index];
                    if (spSeamIn.TryGetValue(e.index, out var ends)) { if (end == 1 || e.ElevatedAt(e.length * 0.5f)) break; var fa = FanSurface(map, t, ends.x); var fb = FanSurface(map, t, ends.y); if (fa == fb && fa != own && (fa == Surface.AsphaltNew || fa == Surface.AsphaltOld)) { q.a = e.length + 1f; q.sa = fa; SpSeams++; } break; }
                    if (!spSeamFar.TryGetValue(((long)e.index << 1) | (end == 0 ? 0L : 1L), out float d) || d < trim + (MouthPlanOn ? 0.3f : 0.8f) || d > (OneAsphaltOn ? SpSeamFar2M : SpSeamMaxM)) continue;
                    // (a short piece: the crosswalk may lie at its far end or on the next one's line - then all of it goes with the junction)
                    float far = e.length - (end == 0 ? t.atB[e.index] : t.atA[e.index]); int o = end == 0 ? e.b : e.a; if (map.nodeEdges[o].Count >= 3 ? d > e.length * 0.6f && !(OneAsphaltOn && d <= far - 1f && !SpSignalNode(o)) : d > far + 6f) continue;
                    if (d > far - 1f) d = e.length + 1f;
                    { float dd = Mathf.Min(d, e.length); if (e.ElevatedAt(end == 0 ? dd : e.length - dd) || e.ElevatedAt(end == 0 ? trim : e.length - trim)) continue; }
                    var fs = FanSurface(map, t, n); if (fs == own || (fs != Surface.AsphaltNew && fs != Surface.AsphaltOld)) continue;
                    if (end == 0) { q.a = d; q.sa = fs; } else { q.b = e.length - d; q.sb = fs; } SpSeams++;
                }
                spSeamOf[e.index] = q;
            }
            return q.a >= 0f || q.b < 1e9f;
        }
        /// <summary>The asphalt a road wears at s: the junction's as far as its crosswalk, then its own.</summary>
        static Surface SpSurfaceAt(CityMap map, Trims t, CityMap.Edge e, float s) =>
            !SpSeamAt(map, t, e, out var q) ? SurfaceOf(e, false) : s < q.a ? q.sa : s > q.b ? q.sb : SurfaceOf(e, false);
        /// <summary>A section exactly at each seam, so both halves of a divided road are cut on one line.</summary>
        static void SpSeamStations(CityMap map, Trims t, CityMap.Edge e, float sMin, float sMax, List<float> S)
        {
            if (!SpSeamAt(map, t, e, out var q)) return;
            for (int end = 0; end < 2; end++)
            {
                float s = end == 0 ? q.a : q.b; if (s < sMin + 0.3f || s > sMax - 0.3f) continue;
                int k = 0; while (k < S.Count && S[k] < s) k++;
                if ((k < S.Count && S[k] - s < 0.02f) || (k > 0 && s - S[k - 1] < 0.02f)) continue;
                S.Insert(k, s);
            }
        }
    }
}
