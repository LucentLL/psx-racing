using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ROUND D (12-08; the owner on PC108: "I also still see inconsistent road paths/lines"), THE AS-BUILT READING
    /// for CitySanity.Joints.cs. It reads what the line gate has read out of the DRAWN meshes (every ribbon quad of
    /// every built tile: <see cref="RunLineGate"/> - strands of painted line and pavement edge per edge, the span
    /// polygons), never the line model's answers, so a fix cannot move the measure by changing a value it reads.
    ///
    ///   K1   JOINTS. At every plain joint (a node of exactly two arms that the builder mitres: one road piece in,
    ///        one out - a way boundary, a deck's start or end, a lane-count or width change) each drawn line is
    ///        followed 60 m each way (through further plain joints, never past a junction) in the ROAD's frame
    ///        (w = metres along from the joint, lat = metres left of travel off the map line, which runs through the
    ///        joint unbroken). Two numbers per line:
    ///          FAST  the largest sideways move no taper explains: max over w1 &lt; w2 of |lat2 - lat1| - 1.6 (w2 - w1) / r
    ///                (r = the gate's taper rate for the road's speed: MUTCD W S, W S^2 / 60 under 45 mph; 25:1 at a
    ///                freeway ramp terminal; 1.6 / r is just over the steepest slope of a smoothstep taper of full
    ///                length, so a legal taper reads 0 and a step reads its whole size);
    ///          S     the largest there-and-back: max over w1 &lt; w2 &lt; w3 of min(|lat2 - lat1|, |lat3 - lat2|), the two
    ///                moves in opposite senses (a line that swings out and returns: an S, a hook).
    ///        The joint's value is the larger over its painted lines (K1) and, apart, over its pavement edges (K1p);
    ///        counted at 0.3 m, 1 m and 1.8 m. A move is the joint's when it comes within 10 m of it (else the
    ///        reading is repeated within 25 m). A line's two unlinked ends at the joint that lie within 2.4 m of
    ///        each other are one line that STEPS (its whole step is in FAST).
    ///   K2   OVERLAPS. Two ribbons of different edges drawn over each other at one level (within 0.6 m in height):
    ///        the polygons' own intersection, summed per pair of edges (0.5 m2 or more), by what the two are to each
    ///        other in the graph (successive pieces, legs at one merge / split node, arms of one junction, no shared
    ///        node), and whether paint of BOTH lies inside the other's pavement.
    ///   K2s  SMEARED STRIPS. Pavement strips drawn with their texture squeezed or stretched across the road: quads under
    ///        0.5 m wide whose U covers more than three times their width of texture (the flat dark stripe between the
    ///        dashes of a broken line, with a light border: read on PC108 as a second surface under the line), in
    ///        metres; and ribbon with a strip of 1.5 m or more stretched or squeezed past 1.25x. The line gate's own
    ///        census of every drawn quad's corners and UVs (LgCollect, LgSurface).
    /// </summary>
    public static partial class CityAudit
    {
        public sealed class JointsNumbers
        {
            public int joints, judged, k1a, k1b, k1c, k1pa, k1pb, k1pc, steps, deckJoints, deckK1, laneJoints, laneK1;
            /// <summary>Of K1: joints within 60 m of a junction whose worst line passes (under 0.3 m) when its move is
            /// read at the turn bay's taper (AASHTO 8:1 at 30 mph to 15:1 at 50, the gate's BayRate) instead of
            /// MUTCD's: a turn lane opening or ending at its junction. Counted beside K1, never taken out of it.</summary>
            public int k1Bay;
            public int k2Pairs, k2Both, k2xEdges; public double k2Area, k2BothArea, k2xArea;
            /// <summary>K2s: pavement strips under 0.5 m wide drawn with a band of texture squeezed to under a third (the dark
            /// smooth stripe between dashes), and the ribbon with a strip of 1.5 m or more stretched or squeezed past 1.25x
            /// (the gate's own census of the drawn quads' UVs).</summary>
            public int stripeQuads; public double stripeM, stretchedM;
            public readonly Dictionary<string, int[]> k1By = new Dictionary<string, int[]>();      // reason -> [>=0.3, >=1, >=1.8]
            public readonly Dictionary<string, double[]> k2By = new Dictionary<string, double[]>(); // relation -> [pairs, m2, both]
            public float worst; public string worstAt = "";
        }

        struct JkPt { public float w, lat; public double x, z; public int e; public float s; }
        sealed class JkTrack
        {
            public int cat;            // 0 pavement edge right of travel, 1 left, 2 white paint, 3 yellow paint
            public string kind = "";
            public bool hasA, hasB, broken;
            public readonly List<JkPt> p = new List<JkPt>(64);
        }
        struct JkWalk { public int e; public float baseD; public bool atA; public int side; }
        struct JkRead { public float fast, s; public float f0, f1, s0, s1, s2; public float fl0, fl1; }

        const float JkWindow = 60f, JkNear = 25f, JkReach = 10f, JkSlopeK = 1.6f, JkStepMax = 2.4f;

        static void JkWalkSide(CityMap map, CityMeshes.Trims t, int node, int first, int side, List<JkWalk> into)
        {
            int cur = first, at = node; float baseD = 0f;
            for (int guard = 0; guard < 24 && baseD < JkWindow; guard++)
            {
                var e = map.edges[cur];
                if (e.a == e.b) break;
                bool atA = e.a == at;
                into.Add(new JkWalk { e = cur, baseD = baseD, atA = atA, side = side });
                baseD += e.length;
                int far = atA ? e.b : e.a;
                var arms = map.nodeEdges[far];
                if (arms.Count != 2 || t.mitre == null || !t.mitre[far]) break;
                int nx = arms[0] == cur ? arms[1] : arms[0];
                if (nx == cur) break;
                cur = nx; at = far;
            }
        }

        /// <summary>FAST and S of one line (points sorted by w) inside |w| &lt;= win.</summary>
        static JkRead JkMeasure(List<JkPt> p, float win, float slope)
        {
            var r = new JkRead();
            int n = p.Count, i0 = 0, i1 = n - 1;
            while (i0 < n && p[i0].w < -win) i0++;
            while (i1 >= 0 && p[i1].w > win) i1--;
            if (i1 - i0 < 1) return r;
            // FAST: max_j (g_j - min_{i<j} g_i), g = +-lat - slope w
            for (int sg = -1; sg <= 1; sg += 2)
            {
                float best = float.MaxValue; int bi = i0;
                for (int j = i0; j <= i1; j++)
                {
                    float g = sg * p[j].lat - slope * p[j].w;
                    if (j > i0)
                    {
                        float v = g - best;
                        if (v > r.fast) { r.fast = v; r.f0 = p[bi].w; r.f1 = p[j].w; r.fl0 = p[bi].lat; r.fl1 = p[j].lat; }
                    }
                    if (g < best) { best = g; bi = j; }
                }
            }
            // S: there and back
            int m = i1 - i0 + 1;
            var preMin = new float[m]; var preMax = new float[m]; var sufMin = new float[m]; var sufMax = new float[m];
            var preMinI = new int[m]; var preMaxI = new int[m]; var sufMinI = new int[m]; var sufMaxI = new int[m];
            for (int k = 0; k < m; k++)
            {
                float v = p[i0 + k].lat;
                if (k == 0 || v < preMin[k - 1]) { preMin[k] = v; preMinI[k] = k; } else { preMin[k] = preMin[k - 1]; preMinI[k] = preMinI[k - 1]; }
                if (k == 0 || v > preMax[k - 1]) { preMax[k] = v; preMaxI[k] = k; } else { preMax[k] = preMax[k - 1]; preMaxI[k] = preMaxI[k - 1]; }
            }
            for (int k = m - 1; k >= 0; k--)
            {
                float v = p[i0 + k].lat;
                if (k == m - 1 || v < sufMin[k + 1]) { sufMin[k] = v; sufMinI[k] = k; } else { sufMin[k] = sufMin[k + 1]; sufMinI[k] = sufMinI[k + 1]; }
                if (k == m - 1 || v > sufMax[k + 1]) { sufMax[k] = v; sufMaxI[k] = k; } else { sufMax[k] = sufMax[k + 1]; sufMaxI[k] = sufMaxI[k + 1]; }
            }
            for (int k = 1; k < m - 1; k++)
            {
                float v = p[i0 + k].lat;
                float up = Mathf.Min(v - preMin[k], v - sufMin[k]);
                if (up > r.s) { r.s = up; r.s0 = p[i0 + preMinI[k]].w; r.s1 = p[i0 + k].w; r.s2 = p[i0 + sufMinI[k]].w; }
                float dn = Mathf.Min(preMax[k] - v, sufMax[k] - v);
                if (dn > r.s) { r.s = dn; r.s0 = p[i0 + preMaxI[k]].w; r.s1 = p[i0 + k].w; r.s2 = p[i0 + sufMaxI[k]].w; }
            }
            return r;
        }

        static double JkCross(double ax, double az, double bx, double bz) => ax * bz - az * bx;

        /// <summary>The area two convex quads share (Sutherland-Hodgman, either winding).</summary>
        static double JkQuadOverlap(in LgPoly a, in LgPoly b, out double cx, out double cz)
        {
            cx = cz = 0;
            var sx = new double[16]; var sz = new double[16]; var tx = new double[16]; var tz = new double[16];
            sx[0] = a.x0; sz[0] = a.z0; sx[1] = a.x1; sz[1] = a.z1; sx[2] = a.x2; sz[2] = a.z2; sx[3] = a.x3; sz[3] = a.z3;
            int n = 4;
            var qx = new double[] { b.x0, b.x1, b.x2, b.x3 }; var qz = new double[] { b.z0, b.z1, b.z2, b.z3 };
            double qa = 0;
            for (int i = 0; i < 4; i++) { int j = (i + 1) & 3; qa += qx[i] * qz[j] - qx[j] * qz[i]; }
            if (Math.Abs(qa) < 1e-6) return 0;
            double sgn = qa > 0 ? 1 : -1;
            for (int i = 0; i < 4 && n > 0; i++)
            {
                int j = (i + 1) & 3;
                double ex = qx[j] - qx[i], ez = qz[j] - qz[i];
                if (ex * ex + ez * ez < 1e-12) continue;
                int m = 0;
                for (int k = 0; k < n; k++)
                {
                    int k2 = (k + 1) % n;
                    double d1 = sgn * JkCross(ex, ez, sx[k] - qx[i], sz[k] - qz[i]), d2 = sgn * JkCross(ex, ez, sx[k2] - qx[i], sz[k2] - qz[i]);
                    if (d1 >= 0) { tx[m] = sx[k]; tz[m] = sz[k]; m++; }
                    if ((d1 >= 0) != (d2 >= 0))
                    {
                        double f = d1 / (d1 - d2);
                        tx[m] = sx[k] + (sx[k2] - sx[k]) * f; tz[m] = sz[k] + (sz[k2] - sz[k]) * f; m++;
                    }
                    if (m >= 15) break;
                }
                n = m;
                var sw = sx; sx = tx; tx = sw; sw = sz; sz = tz; tz = sw;
            }
            if (n < 3) return 0;
            double area = 0, mx = 0, mz = 0;
            for (int k = 0; k < n; k++) { int k2 = (k + 1) % n; area += sx[k] * sz[k2] - sx[k2] * sz[k]; mx += sx[k]; mz += sz[k]; }
            cx = mx / n; cz = mz / n;
            return Math.Abs(area) * 0.5;
        }

        /// <summary>The WORKLIST's side of a spot dump (never part of a measure): what the line model holds on every
        /// edge near the spots - offsets, extents, each ease with its numbers, the merge zones, the twin-deck runs -
        /// and the drawn pavement edges and lines (LinesAt) every 10 m.</summary>
        static void JkModelDump(CityMap map, CityMeshes.Trims t, List<(string name, float x, float z, float r)> spots, string path)
        {
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            var zoneById = new Dictionary<int, CityMeshes.MergeZone>();
            foreach (var z in CityMeshes.Zones) zoneById[z.id] = z;
            var done = new HashSet<int>();
            var la = new List<LineModel.LineAt>(16);
            foreach (var sp in spots)
            {
                sb.Append("=== ").Append(sp.name).Append(string.Format(inv, " ({0:0},{1:0}) r {2:0}\n", sp.x, sp.z, sp.r));
                foreach (var e in map.edges)
                {
                    if (e.a == e.b || e.pts == null || e.cls < 3 && !e.link) continue;
                    bool near = false;
                    for (float s = 0f; !near; s += 5f)
                    {
                        var p = e.PointAt(Mathf.Min(s, e.length));
                        near = (p.x - sp.x) * (p.x - sp.x) + (p.y - sp.z) * (p.y - sp.z) <= sp.r * sp.r;
                        if (s >= e.length) break;
                    }
                    if (!near || !done.Add(e.index)) continue;
                    sb.Append(string.Format(inv, "e{0} '{1}' n{2}[{3}]->n{4}[{5}] L {6:0.0} lanes {7} prof {8} {9}{10}{11} off {12:0.00} plus {13:0.00} minus {14:0.00} trims {15:0.0}/{16:0.0} mitre {17}/{18} unions {19}\n",
                        e.index, e.name, e.a, map.nodeEdges[e.a].Count, e.b, map.nodeEdges[e.b].Count, e.length, e.lanes, RoadProfiles.All[e.profile].key,
                        e.oneway ? "1way" : "2way", e.link ? " LINK" : "", e.bridge ? " BRIDGE" : "", e.lmOff, e.lmPlus, e.lmMinus, t.atA[e.index], t.atB[e.index],
                        t.mitre[e.a] ? 1 : 0, t.mitre[e.b] ? 1 : 0, t.unions != null && e.index < t.unions.Length && t.unions[e.index] != null ? t.unions[e.index].Count : 0));
                    if (t.unions != null && e.index < t.unions.Length && t.unions[e.index] != null)
                        foreach (var u in t.unions[e.index])
                            sb.Append(string.Format(inv, "    union run s {0:0.0}..{1:0.0} with e{2} side {3} owner {4} approach {5}\n", u.s0, u.s1, u.nb, u.side, u.owner, u.approach));
                    if (e.lmEase != null)
                        foreach (var z in e.lmEase)
                        {
                            string kind = z.prof != null ? (z.measure ? "measure" : z.widen ? "widen-profile" : z.shift ? "shift-profile" : "profile") : z.aux ? "AUX" : z.relay ? "relay" : z.shift ? "shift" : z.centreOnly ? "centre-only taper" : z.twoRole != 0 ? "two-sided taper" : "taper";
                            sb.Append(string.Format(inv, "    {0} side {1} fromA {2} dw {3:0.00} len {4:0.0} d0 {5:0.0} tag {6:x}", kind, z.side, z.fromA, z.dw, z.len, z.d0, z.tag));
                            if (z.aux)
                            {
                                sb.Append(string.Format(inv, " arm {0} D {1:0.0} wN {2:0.00} W {3:0.00} Ls {4:0.0} XF {5:0.0} Lt {6:0.0} lineN {7:0.00} zone {8}", z.auxArm, z.auxD, z.auxWN, z.auxW, z.auxLs, z.auxXF, z.auxLt, z.auxLineN, z.auxZone));
                                if (zoneById.TryGetValue(z.auxZone, out var mz))
                                    sb.Append(string.Format(inv, " [n{0} branch e{1} host e{2} other e{3} {4} style {5} k {6} lReq {7:0} need {8:0} avail {9:0} clamp {10}]",
                                        mz.node, mz.branch, mz.host, mz.other, mz.merge ? "merge" : "diverge", mz.style, mz.k, mz.lReq, mz.need, mz.avail, mz.clamp ?? "-"));
                            }
                            sb.Append('\n');
                        }
                    for (float s = 0f; ; s += 10f)
                    {
                        float ss = Mathf.Min(s, e.length);
                        LineModel.Extents(e, ss, out float eM, out float eP);
                        LineModel.LinesAt(e, ss, la);
                        sb.Append(string.Format(inv, "      s {0,6:0.0}: pave -{1:0.00} .. +{2:0.00}; lines", ss, eM, eP));
                        foreach (var l in la) sb.Append(string.Format(inv, " {0:0.00}", l.lat));
                        sb.Append('\n');
                        if (s >= e.length) break;
                    }
                }
            }
            File.WriteAllText(path, sb.ToString());
        }

        static string JkRoadKind(CityMap.Edge e) => e.link ? "ramp" : e.oneway ? (e.cls >= 4 ? "freeway" : "one-way") : (e.cls >= 3 ? "two-way arterial" : "two-way street");

        /// <summary>Round D's reading. Runs the line gate (its collection of every built tile; PSX_LG_BOX /
        /// PSX_LG_TILES scope it as they scope the gate) and reads K1 / K2 from what it collected.
        /// PSX_JOINTS_SPOTS = "name,x,z,r;..." also dumps every line's (w, lat) at the joints within r of each spot
        /// (city_sanity_joints_spots.tsv).</summary>
        public static JointsNumbers JointsAsBuilt(Action<string> line, string csvK1, string csvK2, string root)
        {
            var inv = CultureInfo.InvariantCulture;
            RunLineGate();
            var map = lgMap; var t = lgTrims;
            var num = new JointsNumbers();
            num.stripeQuads = lgStripeQuads; num.stripeM = lgStripeM; num.stretchedM = lgStretchedM;
            if (map == null || t == null || lgByEdge == null) { line("  joints: the line gate collected nothing"); return num; }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var splitEdges = new HashSet<int>();
            if (map.splt != null) foreach (var sp in map.splt) { splitEdges.Add(sp.u); splitEdges.Add(sp.a); splitEdges.Add(sp.b); }

            // ---- the spots to dump ----
            var spots = new List<(string name, float x, float z, float r)>();
            string spotEnv = Environment.GetEnvironmentVariable("PSX_JOINTS_SPOTS");
            if (!string.IsNullOrWhiteSpace(spotEnv))
                foreach (var one in spotEnv.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var q = one.Split(',');
                    if (q.Length >= 3) spots.Add((q[0].Trim(), float.Parse(q[1], inv), float.Parse(q[2], inv), q.Length > 3 ? float.Parse(q[3], inv) : 120f));
                }
            var dump = spots.Count > 0 ? new StringBuilder("spot\tnode\tedgeA\tedgeB\ttrack\tcat\tkind\tw\tlat\tx\tz\tedge\ts\n") : null;

            // =========================== K1 ===========================
            var csv = new StringBuilder("class,x,z,node,edge_a,edge_b,name,road,joint,lanes_a,lanes_b,mph,rate,k1_m,k1_kind,k1_line,k1_from_w,k1_to_w,k1p_m,k1p_kind,k1p_from_w,k1p_to_w,steps,near,cause,k1_at_bay_rate_m,bay_pass\n");
            var walk = new List<JkWalk>(16);
            var ids = new List<int>(64); var parent = new Dictionary<int, int>(64);
            var walkOf = new Dictionary<int, JkWalk>(16);
            var tracks = new Dictionary<int, JkTrack>(32);
            var endsA = new List<(int id, float lat, int cat)>(16); var endsB = new List<(int id, float lat, int cat)>(16);
            var cand = new List<(float d, int a, int b)>(16);
            var brk = new List<int>(16);
            int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            for (int n = 0; n < map.nodes.Length; n++)
            {
                var arms = map.nodeEdges[n];
                if (arms == null || arms.Count != 2 || t.mitre == null || !t.mitre[n]) continue;
                int ia = arms[0], ib = arms[1];
                if (ia == ib) continue;
                var A = map.edges[ia]; var B = map.edges[ib];
                if (A.a == A.b || B.a == B.b || t.Internal(ia) || t.Internal(ib)) continue;
                num.joints++;
                if (lgByEdge[ia] == null || lgByEdge[ib] == null) continue;      // not built in this run's scope
                // travel: along A into the joint, along B out of it (a one-way pair's own direction where it has one)
                if (A.oneway && B.oneway && A.a == n && B.b == n) { var sw = A; A = B; B = sw; int si = ia; ia = ib; ib = si; }
                walk.Clear();
                JkWalkSide(map, t, n, ia, -1, walk);
                JkWalkSide(map, t, n, ib, +1, walk);
                walkOf.Clear();
                bool loop = false;
                foreach (var wk in walk) { if (walkOf.ContainsKey(wk.e)) loop = true; else walkOf[wk.e] = wk; }
                if (loop) continue;                                                // a short ring: read from neither side
                // every strand of the walked edges
                ids.Clear(); parent.Clear();
                foreach (var wk in walk)
                {
                    var l = lgByEdge[wk.e];
                    if (l == null) continue;
                    foreach (int id in l)
                    {
                        var st = lgStrands[id];
                        if (st.role == 3 || (st.role == 2 && st.channel) || st.p.Count < 2) continue;
                        ids.Add(id); parent[id] = id;
                    }
                }
                foreach (int id in ids)
                {
                    var st = lgStrands[id];
                    if (st.linkA >= 0 && parent.ContainsKey(st.linkA)) parent[Find(id)] = Find(st.linkA);
                    if (st.linkB >= 0 && parent.ContainsKey(st.linkB)) parent[Find(id)] = Find(st.linkB);
                }
                // the points, in the joint's frame
                tracks.Clear(); endsA.Clear(); endsB.Clear();
                foreach (int id in ids)
                {
                    var st = lgStrands[id];
                    var wk = walkOf[st.edge];
                    var e = map.edges[st.edge];
                    bool travelAB = (wk.side > 0) == wk.atA;
                    int cat = st.role == 2 ? (st.yellow ? 3 : 2) : ((st.role == 0) == travelAB ? 0 : 1);
                    float nearD = float.MaxValue, nearLat = 0f;
                    int root0 = Find(id);
                    if (!tracks.TryGetValue(root0, out var tr)) tracks[root0] = tr = new JkTrack { cat = cat, kind = st.Kind };
                    if (st.broken) tr.broken = true;
                    foreach (var p in st.p)
                    {
                        float d = wk.baseD + (wk.atA ? p.s : e.length - p.s);
                        float lat = travelAB ? p.lat : -p.lat;
                        if (d < nearD) { nearD = d; nearLat = lat; }
                        if (d > JkWindow + 0.5f) continue;
                        tr.p.Add(new JkPt { w = wk.side * d, lat = lat, x = p.x, z = p.z, e = st.edge, s = p.s });
                    }
                    if (wk.side < 0) tr.hasA = true; else tr.hasB = true;
                    // an end at the joint itself (the first walked edge each side)
                    if (wk.baseD == 0f && nearD <= (st.role == 2 && st.broken ? 12.5f : 0.75f))
                        (wk.side < 0 ? endsA : endsB).Add((id, nearLat, cat));
                }
                // a broken line's dashes that the gate left apart (its chain takes 0.1 m to the side; a dashed line
                // that swings takes more): a dash goes on in the next one within a cycle (13 m) and 1.2 m to the side
                brk.Clear();
                foreach (var kv in tracks)
                {
                    kv.Value.p.Sort((x, y) => x.w.CompareTo(y.w));
                    if (kv.Value.cat >= 2 && kv.Value.broken && kv.Value.p.Count >= 2) brk.Add(kv.Key);
                }
                brk.Sort((x, y) => tracks[x].p[0].w.CompareTo(tracks[y].p[0].w));
                for (int i = 1; i < brk.Count; i++)
                {
                    var T = tracks[brk[i]]; float tw0 = T.p[0].w, tl0 = T.p[0].lat; int bestK = -1; float bm = 1.2f;
                    for (int k = 0; k < i; k++)
                    {
                        if (!tracks.TryGetValue(brk[k], out var P) || P.cat != T.cat) continue;
                        var pe = P.p[P.p.Count - 1];
                        if (pe.w > tw0 + 0.05f || tw0 - pe.w > 13f) continue;
                        float miss = Mathf.Abs(pe.lat - tl0);
                        if (miss < bm) { bm = miss; bestK = k; }
                    }
                    if (bestK < 0) continue;
                    var Pb = tracks[brk[bestK]];
                    Pb.p.AddRange(T.p); Pb.hasA |= T.hasA; Pb.hasB |= T.hasB;
                    parent[Find(brk[i])] = Find(brk[bestK]);
                    tracks.Remove(brk[i]);
                }
                // unlinked ends at the joint within 2.4 m of each other: one line that steps
                cand.Clear();
                foreach (var ea in endsA)
                    foreach (var eb in endsB)
                    {
                        if (ea.cat != eb.cat || Find(ea.id) == Find(eb.id)) continue;
                        float d = Mathf.Abs(ea.lat - eb.lat);
                        if (d <= JkStepMax) cand.Add((d, ea.id, eb.id));
                    }
                cand.Sort((x, y) => x.d.CompareTo(y.d));
                int steps = 0;
                foreach (var c in cand)
                {
                    int ra = Find(c.a), rb = Find(c.b);
                    if (ra == rb) continue;
                    if (!tracks.TryGetValue(ra, out var ta) || !tracks.TryGetValue(rb, out var tb)) continue;
                    if ((ta.hasA && ta.hasB) || (tb.hasA && tb.hasB)) continue;      // already runs through the joint
                    parent[rb] = ra;
                    ta.p.AddRange(tb.p); ta.hasA |= tb.hasA; ta.hasB |= tb.hasB; ta.broken |= tb.broken;
                    tracks.Remove(rb);
                    if (c.d > 0.05f) steps++;
                }
                // the rate
                float mph = Mathf.Max(LineGateRules.Mph(A), LineGateRules.Mph(B));
                bool terminal = LgAtRampTerminal(map, ia, A.a == n ? 0f : A.length) || LgAtRampTerminal(map, ib, B.a == n ? 0f : B.length);
                float rate = terminal ? Mathf.Min(LineGateRules.TerminalRate, LineGateRules.TaperRate(mph)) : LineGateRules.TaperRate(mph);
                float slope = JkSlopeK / Mathf.Max(1f, rate);
                float k1 = 0f, k1p = 0f, k1w0 = 0f, k1w1 = 0f, k1pw0 = 0f, k1pw1 = 0f; string k1Kind = "", k1Line = "", k1pKind = "";
                float k1bay = 0f, slopeBay = JkSlopeK / Mathf.Max(1f, LineGateRules.BayRate(mph));
                bool nearSpot = false; string spotName = "";
                if (dump != null)
                {
                    var o = map.nodes[n];
                    foreach (var sp in spots) if ((o.x - sp.x) * (o.x - sp.x) + (o.y - sp.z) * (o.y - sp.z) <= sp.r * sp.r) { nearSpot = true; spotName = sp.name; break; }
                }
                int ti = 0;
                foreach (var kv in tracks)
                {
                    var tr = kv.Value;
                    if (tr.p.Count < 2) continue;
                    tr.p.Sort((x, y) => x.w.CompareTo(y.w));
                    if (nearSpot)
                    {
                        foreach (var p in tr.p)
                            dump.Append(spotName).Append('\t').Append(n).Append('\t').Append(ia).Append('\t').Append(ib).Append('\t').Append(ti).Append('\t').Append(tr.cat).Append('\t').Append(tr.kind).Append('\t')
                                .Append(p.w.ToString("0.00", inv)).Append('\t').Append(p.lat.ToString("0.000", inv)).Append('\t').Append(p.x.ToString("0.00", inv)).Append('\t').Append(p.z.ToString("0.00", inv)).Append('\t')
                                .Append(p.e).Append('\t').Append(p.s.ToString("0.00", inv)).Append('\n');
                    }
                    ti++;
                    var rd = JkMeasure(tr.p, JkWindow, slope);
                    // the joint's own: the move comes within 10 m of it; else read again within 25 m
                    bool fastHere = rd.f0 - JkReach <= 0f && rd.f1 + JkReach >= 0f, sHere = rd.s0 - JkReach <= 0f && rd.s2 + JkReach >= 0f;
                    if ((!fastHere && rd.fast >= 0.3f) || (!sHere && rd.s >= 0.3f))
                    {
                        var rn = JkMeasure(tr.p, JkNear, slope);
                        if (!fastHere) { rd.fast = rn.fast; rd.f0 = rn.f0; rd.f1 = rn.f1; rd.fl0 = rn.fl0; rd.fl1 = rn.fl1; }
                        if (!sHere) { rd.s = rn.s; rd.s0 = rn.s0; rd.s1 = rn.s1; rd.s2 = rn.s2; }
                    }
                    float v = Mathf.Max(rd.fast, rd.s);
                    if (tr.cat >= 2) k1bay = Mathf.Max(k1bay, Mathf.Max(JkMeasure(tr.p, JkWindow, slopeBay).fast, rd.s));
                    bool isS = rd.s > rd.fast;
                    string kd = isS ? "S" : (rd.f1 - rd.f0 < 0.5f ? "step" : "fast");
                    float w0 = isS ? rd.s0 : rd.f0, w1 = isS ? rd.s2 : rd.f1;
                    if (tr.cat >= 2) { if (v > k1) { k1 = v; k1Kind = kd; k1Line = tr.kind; k1w0 = w0; k1w1 = w1; } }
                    else if (v > k1p) { k1p = v; k1pKind = kd; k1pw0 = w0; k1pw1 = w1; }
                }
                num.judged++;
                bool deck = A.bridge != B.bridge, lanes = A.lanes != B.lanes;
                if (deck) num.deckJoints++;
                if (lanes) num.laneJoints++;
                if (steps > 0) num.steps++;
                if (k1 >= 0.3f) num.k1a++; if (k1 >= 1f) num.k1b++; if (k1 >= 1.8f) num.k1c++;
                if (k1p >= 0.3f) num.k1pa++; if (k1p >= 1f) num.k1pb++; if (k1p >= 1.8f) num.k1pc++;
                if (k1 < 0.3f && k1p < 0.3f) continue;
                if (deck && k1 >= 0.3f) num.deckK1++;
                if (lanes && k1 >= 0.3f) num.laneK1++;
                string joint = (deck ? "deck " : "") + (lanes ? "lanes " : "") + (Mathf.Abs(A.width - B.width) > 0.05f && !lanes ? "width " : "") + (A.wayId != B.wayId ? "way" : "piece");
                bool junctionNear = LgJunctionWithin(map, ia, A.a == n ? 0f : A.length, JkWindow);
                bool bayPass = k1 >= 0.3f && k1bay < 0.3f && junctionNear;
                if (bayPass) num.k1Bay++;
                string near = (terminal ? "ramp terminal " : "") + (junctionNear ? "junction within 60 m" : "open road");
                string road = JkRoadKind(A) == JkRoadKind(B) ? JkRoadKind(A) : JkRoadKind(A) + " / " + JkRoadKind(B);
                string cause = LgCauseOf(map, t, splitEdges, A, 0f, A.length);
                { string cb = LgCauseOf(map, t, splitEdges, B, 0f, B.length); if (cb.Length > 0 && cb != cause) cause = cause.Length > 0 ? cause + " | " + cb : cb; }
                if (k1 >= 0.3f)
                {
                    string reason = (deck ? "deck joint" : lanes ? "lane-count change" : "plain joint") + ", " + (terminal ? "at a ramp terminal" : junctionNear ? "a junction within 60 m" : "open road") + ", " + (road.Contains("ramp") || road.Contains("freeway") || road.Contains("one-way") ? "one-way" : "two-way");
                    if (!num.k1By.TryGetValue(reason, out var by)) num.k1By[reason] = by = new int[3];
                    by[0]++; if (k1 >= 1f) by[1]++; if (k1 >= 1.8f) by[2]++;
                    if (k1 > num.worst) { num.worst = k1; num.worstAt = string.Format(inv, "n{0} e{1} / e{2} '{3}' ({4:0},{5:0}) {6} of the {7}", n, ia, ib, A.name, map.nodes[n].x, map.nodes[n].y, k1Kind, k1Line); }
                }
                var nn = map.nodes[n];
                string nm = A.name == B.name ? A.name : A.name + " / " + B.name;
                csv.Append(k1 >= 0.3f ? "K1" : "K1p").Append(',').Append(nn.x.ToString("0.0", inv)).Append(',').Append(nn.y.ToString("0.0", inv)).Append(',')
                   .Append(n).Append(',').Append(ia).Append(',').Append(ib).Append(',').Append('"').Append((nm ?? "").Replace("\"", "'")).Append("\",")
                   .Append(road).Append(',').Append(joint).Append(',').Append(A.lanes).Append(',').Append(B.lanes).Append(',').Append(mph.ToString("0", inv)).Append(',').Append(rate.ToString("0.0", inv)).Append(',')
                   .Append(k1.ToString("0.00", inv)).Append(',').Append(k1Kind).Append(',').Append(k1Line).Append(',').Append(k1w0.ToString("0.0", inv)).Append(',').Append(k1w1.ToString("0.0", inv)).Append(',')
                   .Append(k1p.ToString("0.00", inv)).Append(',').Append(k1pKind).Append(',').Append(k1pw0.ToString("0.0", inv)).Append(',').Append(k1pw1.ToString("0.0", inv)).Append(',')
                   .Append(steps).Append(',').Append(near).Append(',').Append('"').Append(cause.Replace("\"", "'")).Append("\",").Append(k1bay.ToString("0.00", inv)).Append(',').Append(bayPass ? 1 : 0).Append('\n');
            }
            File.WriteAllText(csvK1, csv.ToString());
            if (dump != null)
            {
                File.WriteAllText(Path.Combine(root, "city_sanity_joints_spots.tsv"), dump.ToString());
                JkModelDump(map, t, spots, Path.Combine(root, "city_sanity_joints_spots_model.txt"));
            }
            double k1S = clock.Elapsed.TotalSeconds;

            // =========================== K2 ===========================
            var pair = new Dictionary<long, double[]>(4096);       // [area, sum x * a, sum z * a, y]
            var otherOn = new Dictionary<int, double[]>(4096);     // ribbon edge -> [area, sum x * a, sum z * a] under another emitter's pavement
            var stamp = new int[lgPolys.Count];
            for (int i = 0; i < stamp.Length; i++) stamp[i] = -1;
            for (int i = 0; i < lgPolys.Count; i++)
            {
                var a = lgPolys[i];
                if (a.edge < -1) continue;                      // gores and fans: paint and junction boxes, not ribbons
                float mnx = Mathf.Min(Mathf.Min(a.x0, a.x1), Mathf.Min(a.x2, a.x3)), mxx = Mathf.Max(Mathf.Max(a.x0, a.x1), Mathf.Max(a.x2, a.x3));
                float mnz = Mathf.Min(Mathf.Min(a.z0, a.z1), Mathf.Min(a.z2, a.z3)), mxz = Mathf.Max(Mathf.Max(a.z0, a.z1), Mathf.Max(a.z2, a.z3));
                int cx0 = (int)Math.Floor(mnx / LgPolyCell), cx1 = (int)Math.Floor(mxx / LgPolyCell), cz0 = (int)Math.Floor(mnz / LgPolyCell), cz1 = (int)Math.Floor(mxz / LgPolyCell);
                if (cx1 - cx0 > 40 || cz1 - cz0 > 40) continue;
                for (int cx = cx0; cx <= cx1; cx++)
                    for (int cz = cz0; cz <= cz1; cz++)
                    {
                        if (!lgPolyGrid.TryGetValue(((long)cx << 32) ^ (uint)cz, out var l)) continue;
                        foreach (int j in l)
                        {
                            if (j <= i || stamp[j] == i) continue;
                            stamp[j] = i;
                            var b = lgPolys[j];
                            if (b.edge < -1 || b.edge == a.edge || Mathf.Abs(b.y - a.y) > 0.6f) continue;
                            if (Mathf.Max(Mathf.Max(b.x0, b.x1), Mathf.Max(b.x2, b.x3)) < mnx || Mathf.Min(Mathf.Min(b.x0, b.x1), Mathf.Min(b.x2, b.x3)) > mxx) continue;
                            if (Mathf.Max(Mathf.Max(b.z0, b.z1), Mathf.Max(b.z2, b.z3)) < mnz || Mathf.Min(Mathf.Min(b.z0, b.z1), Mathf.Min(b.z2, b.z3)) > mxz) continue;
                            double ar = JkQuadOverlap(a, b, out double ox, out double oz);
                            if (ar < 1e-4) continue;
                            if (a.edge < 0 || b.edge < 0)
                            {
                                // a ribbon under (or over) pavement another emitter draws (a pocket, a patch, a median strip)
                                int re = Math.Max(a.edge, b.edge);
                                if (!otherOn.TryGetValue(re, out var oa)) otherOn[re] = oa = new double[3];
                                oa[0] += ar; oa[1] += ox * ar; oa[2] += oz * ar;
                                continue;
                            }
                            long key = ((long)Math.Min(a.edge, b.edge) << 32) | (uint)Math.Max(a.edge, b.edge);
                            if (!pair.TryGetValue(key, out var acc)) pair[key] = acc = new double[4];
                            acc[0] += ar; acc[1] += ox * ar; acc[2] += oz * ar; acc[3] = 0.5 * (a.y + b.y);
                        }
                    }
            }
            // paint of one edge lying on the other's pavement
            var paintOn = new Dictionary<long, float>(4096);        // (painted edge, under edge) -> metres
            for (int ei = 0; ei < map.edges.Length; ei++)
            {
                var pcs = lgPieces[ei];
                if (pcs == null) continue;
                foreach (var pc in pcs)
                {
                    if (pc.glyph) continue;
                    double mx = 0.5 * (pc.ax + pc.bx), mz = 0.5 * (pc.az + pc.bz); float my = 0.5f * (pc.yA + pc.yB);
                    if (!lgPolyGrid.TryGetValue(((long)(int)Math.Floor(mx / LgPolyCell) << 32) ^ (uint)(int)Math.Floor(mz / LgPolyCell), out var l)) continue;
                    float px = (float)mx, pz = (float)mz; int last = -1;
                    foreach (int id in l)
                    {
                        var q = lgPolys[id];
                        if (q.edge < 0 || q.edge == ei || q.edge == last || Mathf.Abs(q.y - my) > 0.6f) continue;
                        if (!(LgInTri(px, pz, q.x0, q.z0, q.x1, q.z1, q.x2, q.z2) || LgInTri(px, pz, q.x0, q.z0, q.x2, q.z2, q.x3, q.z3))) continue;
                        long key = ((long)ei << 32) | (uint)q.edge;
                        paintOn.TryGetValue(key, out float m0);
                        paintOn[key] = m0 + (pc.sB - pc.sA);
                        last = q.edge;
                    }
                }
            }
            var csv2 = new StringBuilder("class,x,z,edge_a,edge_b,name_a,name_b,relation,node,area_m2,paint_a_on_b_m,paint_b_on_a_m,both,road_a,road_b,lanes_a,lanes_b,bridge_a,bridge_b,y\n");
            var keys = new List<long>(pair.Keys);
            keys.Sort((x, y) => pair[y][0].CompareTo(pair[x][0]));
            foreach (long key in keys)
            {
                var acc = pair[key];
                if (acc[0] < 0.5) continue;
                int e1 = (int)(key >> 32), e2 = (int)(key & 0xFFFFFFFF);
                var E1 = map.edges[e1]; var E2 = map.edges[e2];
                int shared = E1.a == E2.a || E1.a == E2.b ? E1.a : E1.b == E2.a || E1.b == E2.b ? E1.b : -1;
                string rel;
                if (shared >= 0)
                {
                    int deg = map.nodeEdges[shared].Count;
                    if (deg == 2) rel = "successive pieces";
                    else
                    {
                        int oneway = 0, links = 0;
                        foreach (int o in map.nodeEdges[shared]) { if (map.edges[o].oneway) oneway++; if (map.edges[o].link) links++; }
                        rel = (E1.oneway && E2.oneway) && (oneway == deg || links > 0) && deg == 3 ? "legs of one merge / split" : (E1.oneway || E2.oneway || links > 0) ? "arms at one ramp junction" : "arms of one junction";
                    }
                }
                else
                {
                    // one piece between them?
                    bool hop = false;
                    foreach (int nd in new[] { E1.a, E1.b })
                        foreach (int o in map.nodeEdges[nd])
                        {
                            if (o == e1) continue;
                            var X = map.edges[o];
                            if (X.a == E2.a || X.a == E2.b || X.b == E2.a || X.b == E2.b) hop = true;
                        }
                    rel = hop ? "one piece between them" : "no shared node";
                }
                paintOn.TryGetValue(((long)e1 << 32) | (uint)e2, out float p12);
                paintOn.TryGetValue(((long)e2 << 32) | (uint)e1, out float p21);
                bool both = p12 > 0.5f && p21 > 0.5f;
                num.k2Pairs++; num.k2Area += acc[0];
                if (both) { num.k2Both++; num.k2BothArea += acc[0]; }
                if (!num.k2By.TryGetValue(rel, out var by2)) num.k2By[rel] = by2 = new double[3];
                by2[0]++; by2[1] += acc[0]; if (both) by2[2]++;
                csv2.Append("K2,").Append((acc[1] / acc[0]).ToString("0.0", inv)).Append(',').Append((acc[2] / acc[0]).ToString("0.0", inv)).Append(',').Append(e1).Append(',').Append(e2).Append(',')
                    .Append('"').Append((E1.name ?? "").Replace("\"", "'")).Append("\",\"").Append((E2.name ?? "").Replace("\"", "'")).Append("\",").Append(rel).Append(',').Append(shared).Append(',')
                    .Append(acc[0].ToString("0.0", inv)).Append(',').Append(p12.ToString("0.0", inv)).Append(',').Append(p21.ToString("0.0", inv)).Append(',').Append(both ? 1 : 0).Append(',')
                    .Append(JkRoadKind(E1)).Append(',').Append(JkRoadKind(E2)).Append(',').Append(E1.lanes).Append(',').Append(E2.lanes).Append(',').Append(E1.bridge ? 1 : 0).Append(',').Append(E2.bridge ? 1 : 0).Append(',')
                    .Append(acc[3].ToString("0.0", inv)).Append('\n');
            }
            foreach (var kv in otherOn)
            {
                if (kv.Value[0] < 0.5) continue;
                num.k2xEdges++; num.k2xArea += kv.Value[0];
                var Ex = map.edges[kv.Key];
                csv2.Append("K2x,").Append((kv.Value[1] / kv.Value[0]).ToString("0.0", inv)).Append(',').Append((kv.Value[2] / kv.Value[0]).ToString("0.0", inv)).Append(',').Append(kv.Key).Append(",-1,")
                    .Append('"').Append((Ex.name ?? "").Replace("\"", "'")).Append("\",\"\",another emitter's pavement,-1,").Append(kv.Value[0].ToString("0.0", inv)).Append(",0,0,0,")
                    .Append(JkRoadKind(Ex)).Append(",,").Append(Ex.lanes).Append(",,").Append(Ex.bridge ? 1 : 0).Append(",,").Append('\n');
            }
            File.WriteAllText(csvK2, csv2.ToString());
            line($"  joints read as built from {lgTiles} tiles ({lgStrands.Count} strands, {lgPolys.Count} pavement polygons): K1 {k1S:0.0} s, K2 {clock.Elapsed.TotalSeconds - k1S:0.0} s");
            return num;
        }
    }
}
