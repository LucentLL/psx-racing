using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  RAMPS (12-21, PSX_CITY_RAMPSTRIP=1): WHERE A ROAD LEAVES OR JOINS ANOTHER IT IS ONE PAVEMENT.
    //
    //  The owner, 12-20: "Where roads meet, merge, or branch off, something needs to be fundamentally overhauled"; "I still
    //  see MANY areas that have overlapping lines, dashes, or slight gaps in roads or road material types"; "Razor thin
    //  asphalt that you can see under". A disc round the node (the survey patch) is the wrong shape for a ramp end: the two
    //  roads lie against each other for 40 to 200 m. The construct here is a STRIP along that length, between the host's
    //  own drawn edge and the branch's own drawn edge:
    //
    //    FILL     the gore was one quad per 6 m station in the junction slab's texture (stretched to whatever width it had),
    //             laid AN INCH UNDER both roads and cut straight across where they are 4.5 m apart. Now a flush sheet from
    //             edge to edge at the two roads' own heights, a station every RpStepM, in the host's own slot and texels
    //             (its paint-free band at the host's density, mirrored about the strip's middle, V on the host's chain):
    //             the freeway's asphalt runs on into the gore. The old inch-lower bed stays under it as its thickness.
    //    NOSE     the pavement ends where the surveyed gore ends (the ramp plan) or where the two edges are RpNoseGapM
    //             apart, in a half circle tangent to both edges, with a lip down to the grass. No point, no straight cut.
    //    CHEVRONS between the two solid white lines, points toward the traffic coming (MUTCD 3B.24), cut into the strip and
    //             into both shoulders by ONE set of world polygons (JunctionOutline.RampSheet.cs).
    //    ONE TONE the branch's first piece wears its host's pavement age: no seam of two asphalts along the gore; the
    //             change of pavement is a joint across the ramp at its next node.
    //    ONE SHEET where the two ribbons (or a bed and a ribbon) still lie on one place, the guest is cut away along the
    //             owner's drawn edge (JunctionOutline.RampSheet.cs).
    //    MOUTHS   a shallow join with no merge lane: the host's edge line is dotted for exactly as long as the branch's
    //             lane lies across it (JunctionOutline.RampMouth.cs).
    //
    //  The fill, nose, chevrons, one sheet and the measured mouth are the shallow-fork round's (road-survey 8944757f,
    //  12-01, never merged), taken without its through-road swap and its deck carry (the parts that failed its gates), and
    //  changed: flush instead of an inch down, 2 m stations instead of 6, a nose with a lip, every node.
    //  Baked into the tiles: an env switch only, default OFF; identical tiles when off.
    // ======================================================================
    public static partial class CityMeshes
    {
        public static bool RampStripOn = System.Environment.GetEnvironmentVariable("PSX_CITY_RAMPSTRIP") == "1";
        /// <summary>Sub-switches for telling the parts apart (=0): the one-sheet cut, the dotted mouths, the one tone, the chevrons.</summary>
        public static bool RpSheetOn = System.Environment.GetEnvironmentVariable("PSX_CITY_RAMPSTRIP_SHEET") != "0";
        public static bool RpMouthsOn = System.Environment.GetEnvironmentVariable("PSX_CITY_RAMPSTRIP_MOUTHS") != "0";
        public static bool RpToneOn = System.Environment.GetEnvironmentVariable("PSX_CITY_RAMPSTRIP_TONE") != "0";
        public static bool RpChevronsOn = System.Environment.GetEnvironmentVariable("PSX_CITY_RAMPSTRIP_CHEVRONS") != "0";

        /// <summary>The pavement gap at which a gore the plan says nothing about ends (ROAD_RULES section 3).</summary>
        public const float RpNoseGapM = 2.4f;
        const float RpStepM = 2f, RpLipM = 0.09f;
        public const float RpChevBarM = 0.45f, RpChevStepM = 6f, RpChevMinM = 1.2f, RpChevOffM = 0.25f;
        /// <summary>Since the editor started: strips laid, fill spans, noses, land spans, ends left on structure; since the last marks: gores with chevrons, bars.</summary>
        public static int RpGores, RpFills, RpNoses, RpLands, RpDeckEnds, RpChevGores, RpChevBars;

        // ---- which pairs ------------------------------------------------------------------------------------------------
        /// <summary>Two one-way arms in opposite senses at a node: a divided road's two carriageways where they part. The
        /// splits and medians rounds own those; nothing here touches them.</summary>
        static bool RpOpposed(CityMap.Edge L, CityMap.Edge M, int node) => L.oneway && M.oneway && (L.a == node) != (M.a == node);

        /// <summary>L is one of two (or more) branches of host M at this node on one side of it, the same way: each one's gap to
        /// the host holds the other's pavement, so neither is a gore of its own.</summary>
        static bool RpOuterSibling(CityMap map, Trims t, CityMap.Edge L, CityMap.Edge M, int node)
        {
            var dM = OutDir(M, node); var dL = OutDir(L, node);
            float crossL = dM.x * dL.y - dM.y * dL.x; bool leaves = L.a == node;
            foreach (int ki in map.nodeEdges[node])
            {
                if (ki == L.index || ki == M.index) continue;
                var K = map.edges[ki];
                if (K.a == K.b || t.BranchAt(K, node) != M.index || (K.a == node) != leaves) continue;
                var dK = OutDir(K, node); float crossK = dM.x * dK.y - dM.y * dK.x;
                if ((crossK >= 0f) == (crossL >= 0f)) return true;
            }
            return false;
        }

        static bool RpGoreAt(CityMap map, Trims t, CityMap.Edge L, CityMap.Edge M, int node, MergeZone zone) =>
            RampStripOn && L.oneway && M.oneway && !RpOpposed(L, M, node) && !(zone != null && zone.bay) && !LineModel.IsBayEdge(L.index) && !RpOuterSibling(map, t, L, M, node);

        /// <summary>A branch's host as one polyline: a host that is itself a link goes on as the straightest arm at each node,
        /// link or road (its chain stopped at the first node where that arm was a link, so a ramp merging into a ramp was cut
        /// only along the host's first piece and lay over the next: n566, 15 m of doubled pavement).</summary>
        static Chain RpHostChain(CityMap map, CityMap.Edge M, int node) =>
            BuildChain(map, M, node, linkChain: false, GoreReach + 60f, null, anyKind: RampStripOn && M.link);

        // ---- one tone -----------------------------------------------------------------------------------------------------
        static readonly Dictionary<int, bool> rpFresh = new Dictionary<int, bool>();
        static void RpAges(CityMap map, Trims t)
        {
            rpFresh.Clear();
            if (!RampStripOn || !RpToneOn) return;
            // where a one-way road leaves or joins another the same way, its first piece wears the host's age; along links it runs
            // on through every node of links alone (a ramp that forks is one pavement), each link from the road it lies nearest to
            var q = new SortedSet<(float d, int e, bool fresh)>(); var links = new HashSet<int>();
            for (int ei = 0; ei < map.edges.Length; ei++)
                for (int end = 0; end < 2; end++)
                {
                    int hi = end == 0 ? t.branchA[ei] : t.branchB[ei];
                    if (hi < 0) continue;
                    var e = map.edges[ei]; var h = map.edges[hi]; int n = end == 0 ? e.a : e.b;
                    if (!e.oneway || !h.oneway || e.a == e.b || (h.a != n && h.b != n) || RpOpposed(e, h, n)) continue;
                    if (e.link) { if (!h.link) q.Add((0f, ei, IsFresh(AgeSeedOf(h)))); }
                    else if (!rpFresh.ContainsKey(ei)) rpFresh[ei] = IsFresh(AgeSeedOf(h));
                }
            while (q.Count > 0)
            {
                var top = q.Min; q.Remove(top);
                if (!links.Add(top.e)) continue;
                rpFresh[top.e] = top.fresh; var e = map.edges[top.e];
                for (int end = 0; end < 2; end++)
                {
                    int n = end == 0 ? e.a : e.b; bool only = true;
                    foreach (int oi in map.nodeEdges[n]) if (!map.edges[oi].link) { only = false; break; }
                    if (!only) continue;
                    foreach (int oi in map.nodeEdges[n]) if (oi != top.e && !links.Contains(oi) && map.edges[oi].a != map.edges[oi].b) q.Add((top.d + e.length, oi, top.fresh));
                }
            }
            // two ramps of different roads that join: the branch's last piece wears its host's, the joint lies across it a node back
            for (int pass = 0; pass < 3; pass++)
                for (int ei = 0; ei < map.edges.Length; ei++)
                    for (int end = 0; end < 2; end++)
                    {
                        int hi = end == 0 ? t.branchA[ei] : t.branchB[ei];
                        if (hi < 0) continue;
                        var e = map.edges[ei]; var h = map.edges[hi]; int n = end == 0 ? e.a : e.b;
                        if (!e.link || !h.link || !e.oneway || !h.oneway || e.a == e.b || (h.a != n && h.b != n) || RpOpposed(e, h, n)) continue;
                        rpFresh[ei] = rpFresh.TryGetValue(hi, out bool hf) ? hf : IsFresh(AgeSeedOf(h));
                    }
        }

        // ---- the ramp plan ------------------------------------------------------------------------------------------------
        /// <summary>What the county's survey says about a ramp end, as a few numbers (Resources/charlotte_rampplan.bytes, "RPLN":
        /// int count; per record int node, int branch edge, float nose gap (m between the two drawn edges where the surveyed
        /// pavement ends; 0 unknown), float full (m from the node, past it, to where the merge lane's full width ends; NaN
        /// unknown), float taper (m)). No outline. Missing file: the rules' numbers.</summary>
        struct RpRec { public float nose, full, taper; }
        static Dictionary<long, RpRec> rpPlan;
        public static int RpPlanRecords => rpPlan != null ? rpPlan.Count : 0;
        public static void RpPlanReset() { rpPlan = null; }
        static bool RpPlanAt(int node, int branch, out RpRec r)
        {
            if (rpPlan == null)
            {
                rpPlan = new Dictionary<long, RpRec>();
                var ta = Resources.Load<TextAsset>("charlotte_rampplan"); var b = ta != null ? ta.bytes : null;
                if (b != null && b.Length >= 8 && b[0] == 'R' && b[1] == 'P' && b[2] == 'L' && b[3] == 'N')
                {
                    int n = System.BitConverter.ToInt32(b, 4), p = 8;
                    for (int i = 0; i < n && p + 20 <= b.Length; i++, p += 20)
                        rpPlan[((long)System.BitConverter.ToInt32(b, p) << 32) | (uint)System.BitConverter.ToInt32(b, p + 4)] = new RpRec { nose = System.BitConverter.ToSingle(b, p + 8), full = System.BitConverter.ToSingle(b, p + 12), taper = System.BitConverter.ToSingle(b, p + 16) };
                    Debug.Log($"[RampStrip] ramp plan loaded: {rpPlan.Count} ramp ends from the county's survey");
                }
            }
            return rpPlan.TryGetValue(((long)node << 32) | (uint)branch, out r);
        }
        /// <summary>The widest a surveyed gore is paved to (between the two DRAWN edges, whose shoulders are often narrower than the real ones).</summary>
        public const float RpNoseMaxM = 9f;
        static float RpNoseGapAt(int node, int branch) => RpPlanAt(node, branch, out var r) && r.nose > 0.5f ? Mathf.Clamp(r.nose, 1.2f, RpNoseMaxM) : RpNoseGapM;
        /// <summary>How far apart the two edges may stand while the branch still counts as attached: a nose and the grass's first metres beyond it.</summary>
        static float RpReachAt(int node, int branch) => Mathf.Max(GoreMaxGap, RpNoseGapAt(node, branch) + 1.6f);

        /// <summary>The merge lane as surveyed: where its full width ends and how long its taper is (style T zones: the lanes
        /// OSM does not carry; never longer than the rule found room for).</summary>
        static void RpPlanZone(MergeZone z)
        {
            if (!RampStripOn || z.style != 'T' || z.bay || !RpPlanAt(z.node, z.branch, out var r) || float.IsNaN(r.full) || r.taper < 5f) return;
            float room = Mathf.Max(z.avail, z.lt - z.xf);          // how far past the node the rule's lane may reach
            float xf = -r.full, lt = r.taper;
            if (lt - xf > room) lt = Mathf.Max(5f, room + xf);
            if (lt - xf > room + 0.5f) return;
            z.xf = Mathf.Min(z.D, xf); z.lt = lt;
        }

        /// <summary>The ramp's outer edge line where it crosses the host's cross-line at N, as metres out from the host's own edge
        /// line there: the pavement added at N, less the ramp's outer shoulder (across the angle), plus the host's.</summary>
        static float RpLineAtNose(CityMap map, MergeZone z)
        {
            if (z.cutEdge < 0 || z.hostChain == null || !z.hostChain.Walk(z.D, out var H, out float sH, out _, out var dH)) return 0f;
            var E = map.edges[z.cutEdge]; var nOut = new Vector2(-dH.y, dH.x) * z.side; var tE = E.TangentAt(z.sCut); var lE = new Vector2(-tE.y, tE.x);
            float shR = Vector2.Dot(lE, nOut) >= 0f ? E.shl : E.shr; var tH = H.TangentAt(sH); float shH = Vector2.Dot(new Vector2(-tH.y, tH.x), nOut) >= 0f ? H.shl : H.shr;
            float w = z.wN + shH - shR / Mathf.Max(0.5f, Mathf.Abs(Vector2.Dot(tE, tH)));
            return w > 0.5f ? w : 0f;
        }

        // ---- the strip ----------------------------------------------------------------------------------------------------
        /// <summary>One cross-line of a gore: the host's drawn edge point (o) and the branch's (i), each as it is (top) and as the
        /// bed under it has it (a seam's reach under the pavement, an inch down); all tile-local.</summary>
        struct RpX { public Vector3 o, i, oU, iU; public float gap, v; public CityMap.Edge H; public float s; }
        static RpX RpLerp(in RpX a, in RpX b, float t) => new RpX
        {
            o = Vector3.Lerp(a.o, b.o, t), i = Vector3.Lerp(a.i, b.i, t), oU = Vector3.Lerp(a.oU, b.oU, t), iU = Vector3.Lerp(a.iU, b.iU, t),
            gap = Mathf.Lerp(a.gap, b.gap, t), v = Mathf.Lerp(a.v, b.v, t), H = t < 0.5f ? a.H : b.H, s = t < 0.5f ? a.s : b.s,
        };
        static readonly List<RpX> rpX = new List<RpX>(128);
        static readonly List<List<Vector3>> rpPieces = new List<List<Vector3>>(8), rpNext = new List<List<Vector3>>(8), rpWhite = new List<List<Vector3>>(8);
        static readonly List<Vector2[]> rpCh = new List<Vector2[]>(8);

        static RpX RpStation(TileMeshes tm, in BranchSample s, int side)
        {
            var org = tm.origin;
            float yI = s.yIn, yO = s.yOut, w = Mathf.Max(0.05f, s.gap), dy = Mathf.Abs(yO - yI), sink = Mathf.Min(dy, dy * GoreSeamM / w);
            float yIU = yI, yOU = yO; if (yOU > yIU) yIU -= sink; else yOU -= sink;
            var iU = s.inner - s.rL * (s.lSign * GoreSeamM); var oU = s.outer - s.rM * (side * GoreSeamM);
            return new RpX
            {
                o = new Vector3(s.outer.x - org.x, yO, s.outer.y - org.z), i = new Vector3(s.inner.x - org.x, yI, s.inner.y - org.z),
                oU = new Vector3(oU.x - org.x, yOU - RoadsideRules.EdgeDropM, oU.y - org.z), iU = new Vector3(iU.x - org.x, yIU - RoadsideRules.EdgeDropM, iU.y - org.z),
                gap = s.gap, v = (s.H.vOff + s.H.vDir * s.sM) / RoadVTile, H = s.H, s = s.sM,
            };
        }

        /// <summary>EmitBranch, after its walk: this branch end's strip (its own stations, on the same drawn edges).</summary>
        static int RpGore(CityMap map, Trims trims, TileMeshes tm, Vector2 min, Vector2 max, Chain host, Chain br, CityMap.Edge L, CityMap.Edge M, int node, int side, float attachedTo, MergeZone zone)
        {
            rpX.Clear(); int sd = side;
            for (float tt = 0f; ; tt += RpStepM)
            {
                bool lastOne = tt >= attachedTo - 1e-3f; float t1 = Mathf.Min(tt, attachedTo);
                if (!SampleBranch(map, trims, host, br, t1, ref sd, out var s, RpReachAt(node, L.index)) || !s.attached) break;
                bool ok = ZoneCutOwner(s.E, s.sE) == null      // (the host carries the lane inside a zone's cut)
                    && s.hostArc > 0.5f && s.hostArc < host.Length - 0.5f && !(R11GoreFanOn && trims.patch[node] && s.hostArc < trims.TrimAt(M, node));
                if (ok) rpX.Add(RpStation(tm, s, side)); else rpX.Clear();
                if (lastOne) break;
            }
            if (rpX.Count < 2) return 0;
            // the last stretch over which the two stand apart: from where the gap opens for good
            int from = rpX.Count - 1; while (from > 0 && rpX[from].gap > 0f) from--;
            if (rpX[rpX.Count - 1].gap <= 0f) from = 0;
            float noseGap = RpNoseGapAt(node, L.index);
            rpCh.Clear(); if (zone != null && RpChevronsOn && rpChev.TryGetValue(zone.id, out var zc)) RpLocalChevrons(tm, zc.polys);
            int n = 0; bool past = false;
            for (int k = Mathf.Max(1, from + 1); k < rpX.Count; k++)
            {
                var a = rpX[k - 1]; var b = rpX[k];
                if (a.gap <= 0f && b.gap <= 0f) continue;
                if (a.gap < 0f) a = RpLerp(a, b, Mathf.Clamp01(-a.gap / Mathf.Max(1e-4f, b.gap - a.gap)));
                else if (b.gap < 0f) b = RpLerp(a, b, Mathf.Clamp01(a.gap / Mathf.Max(1e-4f, a.gap - b.gap)));
                // V runs on across a node where the host's next piece counts its own way
                if (a.H != b.H) a.v = b.v + (a.v < b.v ? -1f : 1f) * Vector2.Distance(new Vector2(a.o.x, a.o.z), new Vector2(b.o.x, b.o.z)) / RoadVTile;
                var m = 0.25f * (a.o + a.i + b.o + b.i);
                bool mine = m.x + tm.origin.x >= min.x && m.x + tm.origin.x < max.x && m.z + tm.origin.z >= min.y && m.z + tm.origin.z < max.y;
                var H = b.H; bool conc = SurfaceJoinOn ? SurfaceConcreteAt(map, H, b.s) : H.ElevatedAt(b.s), deck = H.ElevatedAt(b.s);
                if (deck) { if (mine) { RpFill(tm, H, conc, a, b); n++; if (k == rpX.Count - 1) RpDeckEnds++; } continue; }   // no land on a structure
                if (past || a.gap >= noseGap) { past = true; if (mine) { RpLand(tm, a, b); n++; } continue; }
                if (b.gap < noseGap) { if (mine) { RpFill(tm, H, conc, a, b); n++; } continue; }
                // the nose stands in this span: the tip on X, where the gap is the nose's
                past = true;
                var X = RpLerp(a, b, Mathf.Clamp01((noseGap - a.gap) / Mathf.Max(1e-3f, b.gap - a.gap)));
                if (mine) { RpFill(tm, H, conc, a, X); RpNose(tm, H, conc, X, rpX, k, b); RpLand(tm, X, b); n += 2; }
            }
            if (n > 0) RpGores++;
            return n;
        }

        static void RpBand(CityMap.Edge H, out LineModel.Layout tex, out float lo, out float hi)
        {
            var lay = LineModel.LayoutOf(H); tex = lay.tex ?? lay; float tw = tex.texW;
            lo = (tex.bandLo + 0.25f) / tw; hi = (tex.bandHi + 0.75f) / tw;
            if (LineFixOn) LfBand(tex.bandLo, tex.bandHi, tw, ref hi, ref lo);
        }
        /// <summary>U for a point d metres off the nearer edge of the strip: the band at the road's own density, folded back and
        /// forth inside it (never stretched, never held on one texel column).</summary>
        static float RpU(LineModel.Layout tex, float lo, float hi, float d)
        {
            float span = Mathf.Max(1e-4f, hi - lo), f = Mathf.Max(0f, d) / Mathf.Max(1f, tex.W) / span;
            int k = Mathf.FloorToInt(f); f -= k;
            return (k & 1) == 0 ? hi - f * span : lo + f * span;
        }
        static float RpDist(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

        /// <summary>The paved strip between two cross-lines: the bed, and the flush top in two halves, chevrons cut in.</summary>
        static void RpFill(TileMeshes tm, CityMap.Edge H, bool conc, in RpX a, in RpX b)
        {
            int slot = (int)RoadSlot(H, conc); var bk = buckets[slot]; RpBand(H, out var tex, out float lo, out float hi);
            float one = (hi - lo) * tex.W, wA = Mathf.Min(one, RpDist(a.oU, a.iU)), wB = Mathf.Min(one, RpDist(b.oU, b.iU));
            int v0 = bk.Count;
            bk.Up(a.oU, b.oU, b.iU, a.iU, new Vector2(hi, a.v), new Vector2(hi, b.v), new Vector2(RpU(tex, lo, hi, wB), b.v), new Vector2(RpU(tex, lo, hi, wA), a.v));
            OsGore(bk, slot, v0, bk.Count, H.index);   // the bed under a ribbon's edge stays; one that lies on a ribbon goes (one sheet)
            Vector3 mA = 0.5f * (a.o + a.i), mB = 0.5f * (b.o + b.i);
            float uA = RpU(tex, lo, hi, 0.5f * RpDist(a.o, a.i)), uB = RpU(tex, lo, hi, 0.5f * RpDist(b.o, b.i)), wU;
            { int jw = LineOfKind(tex, LineModel.KEdgeM); if (jw < 0) jw = 0; wU = (tex.x0[jw] + tex.x1[jw] + 1f) * 0.5f / tex.texW; }
            for (int half = 0; half < 2; half++)
            {
                Vector3 e0 = half == 0 ? a.o : a.i, e1 = half == 0 ? b.o : b.i;
                RpTop(bk, e0, e1, mB, new Vector2(hi, a.v), new Vector2(hi, b.v), new Vector2(uB, b.v), wU);
                RpTop(bk, e0, mB, mA, new Vector2(hi, a.v), new Vector2(uB, b.v), new Vector2(uA, a.v), wU);
            }
            RpFills++;
        }

        /// <summary>One flush triangle, the chevrons that reach it cut in.</summary>
        static void RpTop(Bucket bk, Vector3 p0, Vector3 p1, Vector3 p2, Vector2 u0, Vector2 u1, Vector2 u2, float wU)
        {
            float den = (p1.z - p2.z) * (p0.x - p2.x) + (p2.x - p1.x) * (p0.z - p2.z);
            if (Mathf.Abs(den) < 1e-6f) return;
            float x0 = Mathf.Min(p0.x, Mathf.Min(p1.x, p2.x)), x1 = Mathf.Max(p0.x, Mathf.Max(p1.x, p2.x)), z0 = Mathf.Min(p0.z, Mathf.Min(p1.z, p2.z)), z1 = Mathf.Max(p0.z, Mathf.Max(p1.z, p2.z));
            rpPieces.Clear(); rpWhite.Clear(); bool any = false;
            foreach (var q in rpCh)
            {
                float a0 = float.MaxValue, a1 = float.MinValue, b0 = float.MaxValue, b1 = float.MinValue;
                foreach (var c in q) { a0 = Mathf.Min(a0, c.x); a1 = Mathf.Max(a1, c.x); b0 = Mathf.Min(b0, c.y); b1 = Mathf.Max(b1, c.y); }
                if (a1 < x0 || a0 > x1 || b1 < z0 || b0 > z1) continue;
                if (!any) { rpPieces.Add(new List<Vector3>(3) { p0, p1, p2 }); any = true; }
                rpNext.Clear();
                foreach (var pc in rpPieces) RpCut(pc, q, rpWhite, rpNext);
                rpPieces.Clear(); rpPieces.AddRange(rpNext);
            }
            if (!any) { RpTri(bk, p0, p1, p2, u0, u1, u2); return; }
            Vector2 UV(Vector3 v)
            {
                float w0 = ((p1.z - p2.z) * (v.x - p2.x) + (p2.x - p1.x) * (v.z - p2.z)) / den, w1 = ((p2.z - p0.z) * (v.x - p2.x) + (p0.x - p2.x) * (v.z - p2.z)) / den;
                return u0 * w0 + u1 * w1 + u2 * (1f - w0 - w1);
            }
            foreach (var pc in rpPieces) for (int m = 1; m + 1 < pc.Count; m++) RpTri(bk, pc[0], pc[m], pc[m + 1], UV(pc[0]), UV(pc[m]), UV(pc[m + 1]));
            foreach (var pc in rpWhite) for (int m = 1; m + 1 < pc.Count; m++) RpTri(bk, pc[0], pc[m], pc[m + 1], new Vector2(wU, UV(pc[0]).y), new Vector2(wU, UV(pc[m]).y), new Vector2(wU, UV(pc[m + 1]).y));
        }

        /// <summary>A piece against one convex polygon (anticlockwise, plan): its inside to white, the rest to rest.</summary>
        static void RpCut(List<Vector3> pc, Vector2[] q, List<List<Vector3>> white, List<List<Vector3>> restOut)
        {
            var inside = pc;
            for (int j = 0; j < q.Length && inside.Count >= 3; j++) inside = HalfPlane(inside, q[j], q[(j + 1) % q.Length], true);
            if (inside.Count < 3 || LcArea(inside) < 1e-4f) { restOut.Add(pc); return; }
            white.Add(inside);
            var rest = pc;
            for (int j = 0; j < q.Length && rest.Count >= 3; j++)
            {
                var outPart = HalfPlane(rest, q[j], q[(j + 1) % q.Length], false);
                if (outPart.Count >= 3 && LcArea(outPart) > 1e-4f) restOut.Add(outPart);
                rest = HalfPlane(rest, q[j], q[(j + 1) % q.Length], true);
            }
        }

        /// <summary>A triangle that faces up whatever order its corners arrive in.</summary>
        static void RpTri(Bucket bk, Vector3 a, Vector3 b, Vector3 c, Vector2 ua, Vector2 ub, Vector2 uc)
        {
            float area = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z);
            if (Mathf.Abs(area) < 1e-6f) return;
            if (area >= 0f) bk.Tri(a, b, c, ua, ub, uc); else bk.Tri(a, c, b, ua, uc, ub);
        }

        /// <summary>The land between the two pavement edges beyond the nose: ground, an inch down, closed under both.</summary>
        static void RpLand(TileMeshes tm, in RpX a, in RpX b)
        {
            var bk = GroundBucket(false); var o = tm.origin; int v0 = bk.Count;
            Vector2 G(Vector3 v) => GroundUV(false, v.x + o.x, v.z + o.z);
            bk.Up(a.oU, b.oU, b.iU, a.iU, G(a.oU), G(b.oU), G(b.iU), G(a.iU));
            OsLand(bk, v0, bk.Count); RpLands++;
        }

        /// <summary>
        /// THE NOSE on the cross-line X (the gap is the nose's there): the grass begins past X in a half circle tangent to both
        /// pavement edges; the pavement runs on past X in the two corners beside it. The strip's fill has been laid to X, so the
        /// tip lies ON X: the circle's middle a radius further, where the edges are a little wider apart (its radius meets them).
        /// </summary>
        static void RpNose(TileMeshes tm, CityMap.Edge H, bool conc, in RpX X, List<RpX> st, int k, in RpX next)
        {
            int slot = (int)RoadSlot(H, conc); var bk = buckets[slot]; RpBand(H, out var tex, out float lo, out float hi);
            // the cross-line C a radius past X: walked along the stations; the radius half the gap there
            var C = next; float run = 0f; var prev = X; bool found = false;
            for (int j = k; j < st.Count && !found; j++)
            {
                var q = st[j]; float len = RpDist(0.5f * (prev.o + prev.i), 0.5f * (q.o + q.i));
                for (int g = 1; g <= 8 && !found; g++) { var c = RpLerp(prev, q, g / 8f); if (run + len * g / 8f >= 0.5f * c.gap) { C = c; found = true; } }
                if (!found) { run += len; prev = q; C = q; }
            }
            Vector3 M = 0.5f * (C.o + C.i), T = 0.5f * (X.o + X.i);
            var ac = new Vector2(C.o.x - C.i.x, C.o.z - C.i.z); float wid = ac.magnitude; if (wid < 0.5f) return; ac /= wid;
            var back = new Vector2(T.x - M.x, T.z - M.z); float lb = back.magnitude; if (lb < 0.05f) return; back /= lb;
            const int Seg = 14;
            var arc = new Vector3[Seg + 1];
            for (int i = 0; i <= Seg; i++)
            {
                float phi = Mathf.PI * i / Seg, cs = Mathf.Cos(phi), sn = Mathf.Sin(phi);           // 0 the host's edge, half way the tip, pi the branch's
                var p = new Vector2(M.x, M.z) + ac * (0.5f * wid * cs) + back * (lb * sn);
                float f = 0.5f - 0.5f * cs;
                arc[i] = new Vector3(p.x, Mathf.Lerp(Mathf.Lerp(C.o.y, C.i.y, f), Mathf.Lerp(X.o.y, X.i.y, f), sn), p.y);
            }
            float vC = C.v, vX = X.v;
            Vector2 UV(Vector3 v)
            {
                var d = new Vector2(v.x - M.x, v.z - M.z); float across = 0.5f * wid - Mathf.Abs(Vector2.Dot(d, ac)), g = Vector2.Dot(d, back) / lb;
                return new Vector2(RpU(tex, lo, hi, across), Mathf.Lerp(vC, vX, g));
            }
            // the corners: the host's, from X's edge point over the arc's host half; the branch's likewise
            for (int i = Seg / 2; i > 0; i--) RpTri(bk, X.o, arc[i], arc[i - 1], UV(X.o), UV(arc[i]), UV(arc[i - 1]));
            for (int i = Seg / 2; i < Seg; i++) RpTri(bk, X.i, arc[i], arc[i + 1], UV(X.i), UV(arc[i]), UV(arc[i + 1]));
            // the lip: the pavement's edge has a thickness down into the grass
            for (int i = 0; i < Seg; i++)
            {
                Vector3 a = arc[i], b = arc[i + 1], al = a + Vector3.down * RpLipM, bl = b + Vector3.down * RpLipM; var mid = 0.5f * (a + b);
                bk.Face(al, a, b, bl, new Vector3(M.x - mid.x, 0f, M.z - mid.z), new Vector2(hi, vC), new Vector2(hi, vC + 0.01f), new Vector2(lo, vC + 0.01f), new Vector2(lo, vC));
            }
            RpNoses++;
        }

        // ---- the marks' side: a zone's chevrons ----------------------------------------------------------------------------
        sealed class RpChevSet { public List<Vector2[]> polys; public HashSet<int> on; }
        static readonly Dictionary<int, RpChevSet> rpChev = new Dictionary<int, RpChevSet>();
        static void RpLocalChevrons(TileMeshes tm, List<Vector2[]> world)
        {
            var o = new Vector2(tm.origin.x, tm.origin.z);
            foreach (var w in world)
            {
                var q = new Vector2[w.Length]; for (int i = 0; i < w.Length; i++) q[i] = w[i] - o;
                float area = 0f; for (int i = 0; i < q.Length; i++) { var u = q[i]; var v = q[(i + 1) % q.Length]; area += u.x * v.y - v.x * u.y; }
                if (area < 0f) System.Array.Reverse(q);   // anticlockwise: HalfPlane's inside is the left
                rpCh.Add(q);
            }
        }

        /// <summary>The chevrons of one zone's gore, from the host's edge line to the branch's inner edge line (pd over px, the
        /// host chain's arcs), from xFrom to xTo: bars at 45 degrees, their points toward the traffic coming, as world polygons.</summary>
        static void RpChevrons(CityMap map, MergeZone z, Chain host, Chain br, float[] px, float[] pd, float xFrom, float xTo)
        {
            rpChev.Remove(z.id);
            if (!RampStripOn || !RpChevronsOn || z.bay || px == null || px.Length < 2 || xTo - xFrom < 3f) return;
            var lines = new List<LineModel.LineAt>(16);
            bool DA(float x, out float d)
            {
                d = 0f; if (!z.HostAt(map, x, out var H, out float s, out int sideH)) return false;
                LineModel.LinesAt(H, s, lines); var lay = LineModel.LayoutOf(H); byte want = sideH > 0 ? LineModel.KEdgeP : LineModel.KEdgeM;
                foreach (var l in lines) if (lay.kind[l.k] == want) { d = sideH * l.lat; return true; }
                return false;
            }
            bool World(float x, float d, out Vector2 w)
            {
                w = default; if (x < 0f || x > host.Length || !host.Walk(x, out _, out _, out var p, out var dir)) return false;
                w = p + new Vector2(-dir.y, dir.x) * (z.side * d); return true;
            }
            float dirX = z.merge ? -1f : 1f, wx = RpChevBarM * 1.41421356f;   // the bars trail away from the traffic coming
            var world = new List<Vector2[]>(16); int bars = 0;
            for (float x0 = z.merge ? xTo - 0.5f : xFrom; z.merge ? x0 > xFrom : x0 < xTo - 0.5f; x0 += dirX * RpChevStepM)
            {
                if (!DA(x0, out float a0)) continue;
                float b0 = GoreInterp(px, pd, x0), wN = b0 - a0; if (wN < RpChevMinM) continue;
                float dM = 0.5f * (a0 + b0), half = 0.5f * wN - RpChevOffM, xe = x0 + dirX * half, xl = xe + dirX * wx;
                if (Mathf.Min(x0, xl) < xFrom - 0.01f || Mathf.Max(x0, xl) > xTo + 0.01f || !DA(xe, out float ae) || !DA(xl, out float al)) continue;
                float be = GoreInterp(px, pd, xe), bl = GoreInterp(px, pd, xl);
                for (int arm = 0; arm < 2; arm++)
                {
                    float dE = arm == 0 ? ae + RpChevOffM : be - RpChevOffM, dL = arm == 0 ? al + RpChevOffM : bl - RpChevOffM;
                    var q = new[] { new Vector2(dM, x0), new Vector2(dM, x0 + dirX * wx), new Vector2(dL, xl), new Vector2(dE, xe) };
                    var w = new Vector2[4]; bool ok = true; for (int i = 0; i < 4 && ok; i++) ok = World(q[i].y, q[i].x, out w[i]);
                    if (ok) world.Add(w);
                }
                bars++;
            }
            if (bars == 0) return;
            var on = new HashSet<int>(); foreach (var h in host.edges) on.Add(h.index); foreach (var b in br.edges) on.Add(b.index);
            rpChev[z.id] = new RpChevSet { polys = world, on = on };
            RpChevGores++; RpChevBars += bars;
        }
        static void RpMarksReset() { rpChev.Clear(); RpChevGores = RpChevBars = 0; RpMouths = RpMouthPieces = 0; RpMouthM = 0f; }

        /// <summary>Tools: the switch, with everything built under it thrown away.</summary>
        public static void RampStripReset(bool on) { RampStripOn = on; RpPlanReset(); ResetMarks(); OnePaveReset(); }
        public static string RampStripReport() => $"RAMPSTRIP {(RampStripOn ? "ON" : "off")}: plan {RpPlanRecords} ramp ends; strips {RpGores}, fill spans {RpFills}, noses {RpNoses}, land spans {RpLands}, ends on structure {RpDeckEnds}; " +
            $"gores with chevrons {RpChevGores} ({RpChevBars} bars, {OsChevronCuts} ribbon triangles cut); one sheet: {OneSheetTested} tested, {OneSheetDropped} dropped, {OneSheetCut} cut, {OneSheetMs:0} ms; mouths dotted {RpMouths} ({RpMouthM:0} m); ramps in their host's tone {rpFresh.Count}; nose fillets {FilMade} of {FilZones}, left: " + string.Join("; ", FilLeft);
    }
}
