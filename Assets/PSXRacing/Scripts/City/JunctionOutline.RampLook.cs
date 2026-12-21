#if UNITY_EDITOR
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// RAMPS (12-21): the look tool's half that needs the generator's own insides. Editor only.
    /// RampLookDump writes the line model as it stands (every edge: centre line, both pavement edges with and without the
    /// merge zones' lanes, the painted lines and their styles), every merge zone, every node: enough to draw and measure a
    /// ramp end outside Unity against the county's survey. RampLookPlaces lists every ramp end, merge and split of the city
    /// by what the generator does there (a zone of which style, or why there is none), with the camera stations.
    /// </summary>
    public static partial class CityMeshes
    {
        /// <summary>Why a branch end has no merge zone ((edge << 32) | node -> reason); kept while not null.</summary>
        public static Dictionary<long, string> ZoneRejectMap = new Dictionary<long, string>();

        public sealed class RlPlace
        {
            public string id, cat; public int node, branch = -1, host = -1; public bool merge; public float dNose, dPhys, D;
            /// <summary>The plan view: its centre, the host's direction of travel there, the length to show along it.</summary>
            public Vector2 c, dir; public float len;
            /// <summary>The cameras: name, where the eye stands, where it looks (plan).</summary>
            public List<(string name, Vector2 eye, Vector2 look)> eyes = new List<(string, Vector2, Vector2)>();
        }

        static Vector2 RlLane(CityMap.Edge e, float s) => LineModel.LanePoint(e, Mathf.Clamp(s, 0f, e.length));

        /// <summary>An eye on the road d metres out along a chain, looking 30 m along the travel (toward the node or away from it).
        /// side: 0 the lanes' own centre, else the outermost lane on that side of the chain's left.</summary>
        static bool RlEye(Chain ch, float d, bool towardNode, int side, out Vector2 eye, out Vector2 look)
        {
            eye = look = default;
            Vector2 At(float x)
            {
                ch.Walk(Mathf.Clamp(x, 0f, ch.Length - 0.01f), out var E, out float sE, out var p, out var dir);
                if (side == 0) return RlLane(E, sE);
                LineModel.Extents(E, sE, out float eM, out float eP);
                var t = E.TangentAt(sE); var L = new Vector2(-t.y, t.x); var cl = new Vector2(-dir.y, dir.x) * side;
                bool plus = Vector2.Dot(L, cl) >= 0f; float ext = plus ? eP : eM, sh = plus ? E.shl : E.shr;
                return p + cl * Mathf.Max(0f, ext - sh - 1.85f);
            }
            if (ch.pts.Count < 2) return false;
            d = Mathf.Clamp(d, 0f, ch.Length - 1f);
            eye = At(d); float dl = towardNode ? Mathf.Max(0f, d - 30f) : Mathf.Min(ch.Length - 0.02f, d + 30f);
            look = At(dl);
            if ((look - eye).sqrMagnitude < 4f) { ch.Walk(d, out _, out _, out _, out var dir2); look = eye + (towardNode ? -dir2 : dir2) * 30f; }
            return true;
        }

        public static List<RlPlace> RampLookPlaces(CityMap map, Trims t)
        {
            var o = new List<RlPlace>(); var inBranch = new HashSet<int>();
            for (int ei = 0; ei < map.edges.Length; ei++)
                for (int end = 0; end < 2; end++)
                {
                    int hi = end == 0 ? t.branchA[ei] : t.branchB[ei]; if (hi < 0) continue;
                    var L = map.edges[ei]; if (L.a == L.b) continue;
                    int n = end == 0 ? L.a : L.b; var M = map.edges[hi];
                    if (!L.oneway || !M.oneway) continue;     // one-way roads that part or join: ramps, splits, merges
                    inBranch.Add(n);
                    var pl = new RlPlace { node = n, branch = ei, host = hi, merge = L.b == n, id = "n" + n + "e" + ei };
                    var z = ZoneAt(ei, n);
                    if (z != null) { pl.cat = (z.bay ? "bay " : "") + "zone " + (z.merge ? "merge " : "exit ") + z.style; pl.D = z.D; }
                    else { ZoneRejectMap.TryGetValue(((long)ei << 32) | (uint)n, out var why); pl.cat = "no zone: " + (CityTier.Of(M) != 1 ? "host not tier 1" : why ?? "?"); }
                    RlFrame(map, t, pl, L, M);
                    o.Add(pl);
                }
            for (int n = 0; n < map.nodes.Length; n++)
            {
                if (inBranch.Contains(n) || map.nodeEdges[n].Count < 3) continue;
                bool one = true, link = false; int ins = 0, outs = 0; CityMap.Edge first = null, second = null;
                foreach (int i in map.nodeEdges[n]) { var e = map.edges[i]; if (e.a == e.b) { one = false; break; } one &= e.oneway; link |= e.link; if (e.a == n) outs++; else ins++; }
                if (!one || (ins == 0 || outs == 0)) continue;
                // the two arms most nearly alongside: the parting (or joining) pair
                float best = -2f;
                foreach (int i in map.nodeEdges[n]) foreach (int j in map.nodeEdges[n])
                {
                    if (j <= i) continue; var a = map.edges[i]; var b = map.edges[j]; if ((a.a == n) != (b.a == n)) continue;
                    float c = Vector2.Dot(OutDir(a, n), OutDir(b, n)); if (c > best) { best = c; first = a; second = b; }
                }
                if (first == null) continue;
                var pl = new RlPlace { node = n, branch = second.index, host = first.index, merge = second.b == n, id = "n" + n,
                                       cat = "fan " + (link ? "ramp " : "") + (second.b == n ? "merge" : "split") + (best < 0.766f ? " wide" : "") };
                RlFrame(map, t, pl, second, first);
                o.Add(pl);
            }
            return o;
        }

        /// <summary>A place by its node alone (a lane drop, a two-way road that divides): an eye 45 m out on every arm, looking at it.</summary>
        public static RlPlace RampLookAt(CityMap map, Trims t, int n)
        {
            var arms = new List<CityMap.Edge>(); foreach (int i in map.nodeEdges[n]) if (map.edges[i].a != map.edges[i].b) arms.Add(map.edges[i]);
            if (arms.Count < 2) return null;
            var pl = new RlPlace { node = n, id = "n" + n, cat = "named, " + arms.Count + " arms", branch = arms[1].index, host = arms[0].index, c = map.nodes[n], dir = -OutDir(arms[0], n), len = 130f, dNose = 30f, dPhys = 60f };
            for (int k = 0; k < arms.Count && k < 4; k++)
            {
                var ch = BuildChain(map, arms[k], n, arms[k].link, 120f, null);
                if (RlEye(ch, 45f, !(arms[k].oneway && arms[k].a == n), 0, out var a, out var b)) pl.eyes.Add(("arm" + k, a, b));
            }
            return pl;
        }

        static void RlFrame(CityMap map, Trims t, RlPlace pl, CityMap.Edge L, CityMap.Edge M)
        {
            int n = pl.node;
            var host = BuildChain(map, M, n, M.link, 320f, null);
            var br = BuildChain(map, L, n, true, 320f, host);
            // where the two pavements part, and where they stand 4.5 m apart (the physical nose)
            float dn = -1f, dp = -1f;
            for (float tt = 0f; tt <= Mathf.Min(300f, br.Length); tt += 1f)
            {
                if (!br.Walk(tt, out var E, out float sE, out var p, out var dL)) break;
                host.Project(p, out var H, out float sM, out var q, out var dM, out bool atEnd); if (atEnd) break;
                var r = p - q; float off = r.magnitude; if (off < 1e-3f) continue; r /= off;
                var rL = new Vector2(-dL.y, dL.x); var rM = new Vector2(-dM.y, dM.x);
                float inL = ExtToward(E, sE, rL, Vector2.Dot(rL, r) >= 0f ? -1f : 1f), inM = ExtToward(H, sM, rM, Vector2.Dot(rM, r) >= 0f ? 1f : -1f);
                float gap = off - inL - inM;
                if (dn < 0f && gap >= 0f) dn = tt; else if (gap < 0f) dn = -1f;
                if (dn >= 0f && gap >= 4.5f) { dp = tt; break; }
            }
            if (dn < 0f) dn = Mathf.Min(60f, br.Length); if (dp < 0f) dp = Mathf.Min(dn + 40f, br.Length);
            pl.dNose = dn; pl.dPhys = dp;
            // the road the pair becomes on the node's other side
            CityMap.Edge other = null; float bd = -0.5f;
            foreach (int i in map.nodeEdges[n]) { var e = map.edges[i]; if (e == L || e == M || e.a == e.b) continue; float c = -Vector2.Dot(OutDir(e, n), OutDir(M, n)); if (c > bd) { bd = c; other = e; } }
            host.Walk(Mathf.Min(dp * 0.5f, host.Length - 0.1f), out _, out _, out var hc, out var hd);
            var np = map.nodes[n]; var dN = OutDir(M, n);
            pl.c = np + dN * (dp * 0.5f); if (dp > 60f) pl.c = 0.5f * (np + hc) + 0.5f * (hc - np) * 0f + (hc - np) * 0.5f; pl.dir = pl.merge ? -hd : hd; pl.len = dp + 70f;
            var bN = OutDir(L, n); int sd = Vector2.Dot(new Vector2(-dN.y, dN.x), bN) >= 0f ? 1 : -1;   // the branch's side of the host chain's left
            Vector2 a, b;
            if (pl.merge)
            {
                if (RlEye(br, dp + 25f, true, 0, out a, out b)) pl.eyes.Add(("ramp", a, b));
                if (RlEye(host, dp + 25f, true, sd, out a, out b)) pl.eyes.Add(("road", a, b));
                if (RlEye(host, Mathf.Max(8f, dn * 0.6f), true, sd, out a, out b)) pl.eyes.Add(("join", a, b));
            }
            else
            {
                if (other != null)
                {
                    var oc = BuildChain(map, other, n, other.link, 200f, null); var dO = OutDir(other, n); int so = Vector2.Dot(new Vector2(-dO.y, dO.x), new Vector2(-dN.y, dN.x) * sd) >= 0f ? 1 : -1;
                    if (RlEye(oc, 45f, true, so, out a, out b)) pl.eyes.Add(("road", a, b));
                }
                if (RlEye(host, Mathf.Max(2f, dn - 25f), false, sd, out a, out b)) pl.eyes.Add(("nose", a, b));
                if (RlEye(br, Mathf.Max(2f, dn - 12f), false, 0, out a, out b)) pl.eyes.Add(("ramp", a, b));
            }
        }

        public static string RampLookDump(CityMap map, Trims t, string dir, List<RlPlace> places)
        {
            var inv = CultureInfo.InvariantCulture; var clock = System.Diagnostics.Stopwatch.StartNew();
            EnsureMarks(map, t);
            var sb = new StringBuilder("edge\ta\tb\tname\tcls\tlink\toneway\tbridge\ttunnel\tlanes\tprofile\twidth\tshl\tshr\tlength\tatA\tatB\tbranchA\tbranchB\ttier\tsurface\tlmPlus\tlmMinus\tlmOff\tinternal\n");
            foreach (var e in map.edges)
                sb.Append(string.Format(inv, "{0}\t{1}\t{2}\t{3}\t{4}\t{5}\t{6}\t{7}\t{8}\t{9}\t{10}\t{11:0.00}\t{12:0.00}\t{13:0.00}\t{14:0.0}\t{15:0.00}\t{16:0.00}\t{17}\t{18}\t{19}\t{20}\t{21:0.00}\t{22:0.00}\t{23:0.00}\t{24}\n",
                    e.index, e.a, e.b, e.name, e.cls, e.link ? 1 : 0, e.oneway ? 1 : 0, e.bridge ? 1 : 0, e.tunnel ? 1 : 0, e.lanes, e.profile, e.width, e.shl, e.shr, e.length, t.atA[e.index], t.atB[e.index], t.branchA[e.index], t.branchB[e.index],
                    CityTier.Of(e), (int)SurfaceOf(e, false), e.lmPlus, e.lmMinus, e.lmOff, t.Internal(e.index) ? 1 : 0));
            File.WriteAllText(Path.Combine(dir, "rl_edges.tsv"), sb.ToString());
            sb.Clear(); sb.Append("node\tx\tz\ty\tarms\tmitre\tpatch\tthroughA\tthroughB\tcluster\n");
            for (int n = 0; n < map.nodes.Length; n++)
                sb.Append(string.Format(inv, "{0}\t{1:0.00}\t{2:0.00}\t{3:0.00}\t{4}\t{5}\t{6}\t{7}\t{8}\t{9}\n", n, map.nodes[n].x, map.nodes[n].y, map.nodeY != null ? map.nodeY[n] : 0f, map.nodeEdges[n].Count, t.mitre[n] ? 1 : 0, t.patch[n] ? 1 : 0, t.throughA[n], t.throughB[n], t.clusterOf != null && n < t.clusterOf.Length ? t.clusterOf[n] : -1));
            File.WriteAllText(Path.Combine(dir, "rl_nodes.tsv"), sb.ToString());
            sb.Clear(); sb.Append("id\tnode\tbranch\thost\tother\tmerge\tstyle\tk\tside\ttheta\tD\twN\ttarget\txf\tlt\tls\tlReq\tbay\tclamp\tcutEdge\tsCut\tendInX\tendInZ\tendOutX\tendOutZ\tfilR\tfilT\tfilD\txP\n");
            foreach (var z in Zones)
                sb.Append(string.Format(inv, "{0}\t{1}\t{2}\t{3}\t{4}\t{5}\t{6}\t{7}\t{8}\t{9:0.0}\t{10:0.0}\t{11:0.00}\t{12:0.00}\t{13:0.0}\t{14:0.0}\t{15:0.0}\t{16:0.0}\t{17}\t{18}\t{19}\t{20:0.00}\t{21:0.00}\t{22:0.00}\t{23:0.00}\t{24:0.00}\t{25:0.0}\t{26:0.0}\t{27:0.00}\t{28:0.0}\n",
                    z.id, z.node, z.branch, z.host, z.other, z.merge ? 1 : 0, z.style, z.k, z.side, z.theta, z.D, z.wN, z.target, z.xf, z.lt, z.ls, z.lReq, z.bay ? 1 : 0, z.clamp, z.cutEdge, z.sCut, z.endInner.x, z.endInner.y, z.endOuter.x, z.endOuter.y, z.filR, z.filT, z.filD,
                    MarkStats.gore.TryGetValue(z.id, out var g) ? g.xP : 0f));
            File.WriteAllText(Path.Combine(dir, "rl_zones.tsv"), sb.ToString());
            sb.Clear(); sb.Append("id\tcat\tnode\tx\tz\tbranch\thost\tmerge\tdNose\tdPhys\tD\tcx\tcz\tdx\tdz\tlen\n");
            foreach (var p in places)
                sb.Append(string.Format(inv, "{0}\t{1}\t{2}\t{3:0.0}\t{4:0.0}\t{5}\t{6}\t{7}\t{8:0.0}\t{9:0.0}\t{10:0.0}\t{11:0.0}\t{12:0.0}\t{13:0.0000}\t{14:0.0000}\t{15:0.0}\n", p.id, p.cat, p.node, map.nodes[p.node].x, map.nodes[p.node].y, p.branch, p.host, p.merge ? 1 : 0, p.dNose, p.dPhys, p.D, p.c.x, p.c.y, p.dir.x, p.dir.y, p.len));
            File.WriteAllText(Path.Combine(dir, "rl_places_all.tsv"), sb.ToString());
            // the ribbons: every edge's stations every 2 m (and its ends)
            using (var f = new BinaryWriter(new BufferedStream(File.Create(Path.Combine(dir, "rl_ribbons.bin")), 1 << 20)))
            {
                f.Write(map.edges.Length);
                foreach (var e in map.edges)
                {
                    int n = e.length < 0.5f ? 2 : Mathf.Max(2, Mathf.CeilToInt(e.length / 2f) + 1);
                    f.Write(e.index); f.Write(n);
                    for (int i = 0; i < n; i++)
                    {
                        float s = i == n - 1 ? e.length : e.length * i / (n - 1);
                        var p = e.PointAt(s); var L = LineModel.SectionLeft(e, s);
                        LineModel.Extents(e, s, out float eM, out float eP); LineModel.ExtentsNoAux(e, s, out float nM, out float nP);
                        f.Write(s); f.Write(p.x); f.Write(p.y); f.Write(L.x); f.Write(L.y); f.Write(eM); f.Write(eP); f.Write(nM); f.Write(nP); f.Write(e.YAt(s));
                    }
                }
            }
            // the painted lines of the roads near a place: every 2 m, each model line's offset, kind and the marks' style; the marks' own lines
            var want = new HashSet<int>();
            foreach (var p in places)
            {
                var L = map.edges[p.branch]; var M = map.edges[p.host];
                foreach (var ed in BuildChain(map, L, p.node, true, 200f, null).edges) want.Add(ed.index);
                foreach (var ed in BuildChain(map, M, p.node, M.link, 200f, null).edges) want.Add(ed.index);
                foreach (int i in map.nodeEdges[p.node]) want.Add(i);
            }
            using (var f = new BinaryWriter(new BufferedStream(File.Create(Path.Combine(dir, "rl_lines.bin")), 1 << 20)))
            {
                f.Write(want.Count); var ls = new List<LineModel.LineAt>(16);
                foreach (int ei in want)
                {
                    var e = map.edges[ei]; var lay = LineModel.LayoutOf(e); int n = e.length < 0.5f ? 2 : Mathf.Max(2, Mathf.CeilToInt(e.length / 2f) + 1);
                    f.Write(ei); f.Write(n);
                    for (int i = 0; i < n; i++)
                    {
                        float s = i == n - 1 ? e.length : e.length * i / (n - 1);
                        LineModel.LinesAt(e, s, ls); f.Write((byte)Mathf.Min(255, ls.Count));
                        for (int k = 0; k < ls.Count && k < 255; k++) { f.Write((byte)ls[k].k); f.Write(lay.kind[ls[k].k]); f.Write(OverrideAt(e, ls[k].k, s)); f.Write(ls[k].lat); }
                    }
                    var mk = MarksOf(ei); f.Write(mk != null ? mk.Count : 0);
                    if (mk != null) foreach (var m in mk) { f.Write(m.style); f.Write(m.k); f.Write(m.side); f.Write(m.s0); f.Write(m.s1); f.Write(m.zone); }
                }
            }
            return string.Format(inv, "dump: {0} edges, {1} zones, {2} places, lines of {3} edges, {4:0.0} s", map.edges.Length, Zones.Count, places.Count, want.Count, clock.Elapsed.TotalSeconds);
        }
    }
}
#endif
