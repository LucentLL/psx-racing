using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// Road-surface stage 1 (Docs/ROAD_RULES.md section 2, "one owner per surface"): a junction the measures source
    /// names is drawn as ONE PAVED SURFACE - JunctionSurfaces solves its outline once per load; here its end rows become
    /// the arms' ribbon trims, the old fan and what it lays down are skipped for its nodes, and its own pieces are drawn:
    /// the fill at true height (no lift), a kerb with real thickness along every free edge of the outline (on the fill's
    /// own boundary vertices), each island a closed solid on its hole's own vertices, the land behind a median end
    /// closed against its kerb, a verge from the outer kerbs to the ground.
    /// PSX_CITY_ROADSURFACE=1 (LAB row "JUNCTIONS AS ONE SURFACE", default OLD). Needs PSX_CITY_MEASURES (HAND) today.
    /// NOT DONE in stage 1 (HANDOFF.md): the lane paint and the traffic lines inside the outline still follow the map's
    /// lines, not the measured pavement; the control trim (stop lines, signals, traffic) moves with the ribbon trim.
    /// </summary>
    public static partial class CityMeshes
    {
        public static bool RoadSurfaceOn = System.Environment.GetEnvironmentVariable("PSX_CITY_ROADSURFACE") != "0";   // (11-27) on: it acts only at junctions the measures name
        /// <summary>The kerb: a 6 in (0.15 m) face and a 6 in top (NCDOT standard 2 ft 6 in curb and gutter, std. dwg
        /// 846.01; the gutter pan is pavement here).</summary>
        public const float RsKerbH = 0.15f, RsKerbW = 0.15f;
        public static int RsJunctions, RsTris, RsKerbTris, RsLandTris, RsMaskedTris, RsThroughLines; public static double RsBuildMs; public static float RsKerbM;
        static readonly List<Vector3> rsNoSteiner = new List<Vector3>(0);

        // ONE OWNER PER SURFACE (Docs/ROAD_RULES.md section 2): while the roads' own emitters run (gores and branches,
        // ribbons and their roadside, junction pieces, centre medians, corner pans, island solids), a quad or triangle
        // whose centre lies inside a solved junction's outline is not laid - the junction's own pieces are (rsOwn).
        // The lattice, the lots, the buildings and the closing pass are not masked.
        static bool RsMaskOn, RsPaintMaskOn, rsOwn;
        static readonly List<JunctionSurfaces.Built> rsHere = new List<JunctionSurfaces.Built>(4);
        static Vector3 rsOrigin;
        static void RsTileBegin(TileMeshes tm, Vector2 min, Vector2 max)
        {
            rsHere.Clear(); rsPaintLines.Clear(); rsShoulderLines.Clear(); RsMaskOn = false; RsPaintMaskOn = false; rsOwn = false; rsOrigin = tm.origin;
            if (!RoadSurfaceOn) return;
            foreach (var b in JunctionSurfaces.All)
            {
                if (!b.Solved) continue;
                var lo = b.min + b.origin; var hi = b.max + b.origin;
                if (hi.x < min.x - 20f || lo.x > max.x + 20f || hi.y < min.y - 20f || lo.y > max.y + 20f) continue;
                rsHere.Add(b);
            }
            RsPaintLinesFor(CityMap.Get(), min, max);
        }
        /// <summary>(round 2) THE PAINTED SIDES: the measured edge lines of sides the measure calls paint or line (a painted
        /// median's middle, a lane line with pavement beyond). The rule's kerb, verge and median pieces within
        /// RsPaintMaskM of one are not laid (the two ribbons lap there: one pavement).</summary>
        static readonly List<Vector2[]> rsPaintLines = new List<Vector2[]>(8);
        static readonly List<Vector2[]> rsShoulderLines = new List<Vector2[]>(8);
        const float RsPaintMaskM = 0.9f;
        static void RsPaintLinesFor(CityMap map, Vector2 min, Vector2 max)
        {
            rsPaintLines.Clear(); rsShoulderLines.Clear();
            var set = JunctionMeasures.Current;
            if (map == null || set == null || JunctionMeasures.Fits.Count == 0) return;
            foreach (var f in JunctionMeasures.Fits.Values)
            {
                if (!set.edges.TryGetValue(f.edge, out var em)) continue;
                var e = map.edges[f.edge];
                for (int side = 0; side < 2; side++)
                {
                    byte kd = side == 0 ? em.kindL : em.kindR;
                    if (kd == 0) continue;
                    var pts = new List<Vector2>(64); bool near = false;
                    for (float s = 0f; ; s += 2f)
                    {
                        float sc = Mathf.Min(s, e.length);
                        if (f.Lerp(f.wgt, sc) >= 0.5f && JunctionMeasures.KindAt(em, side == 0, sc) == kd)
                        {
                            var t = e.TangentAt(sc); var q = e.PointAt(sc) + new Vector2(-t.y, t.x) * (side == 0 ? f.Lerp(f.leftRaw, sc) : f.Lerp(f.rightRaw, sc));
                            pts.Add(q);
                            near |= q.x > min.x - 20f && q.x < max.x + 20f && q.y > min.y - 20f && q.y < max.y + 20f;
                        }
                        if (s >= e.length) break;
                    }
                    if (near && pts.Count >= 2) (kd == 1 ? rsShoulderLines : rsPaintLines).Add(pts.ToArray());
                }
            }
        }
        static bool RsOnPaint(Vector3 localCentre, bool kerb = false)
        {
            if (rsOwn) return false;
            var w = new Vector2(localCentre.x + rsOrigin.x, localCentre.z + rsOrigin.z);
            float r2 = RsPaintMaskM * RsPaintMaskM;
            int np = rsPaintLines.Count, n = np + (kerb ? rsShoulderLines.Count : 0);
            for (int i = 0; i < n; i++)
            {
                var pl = i < np ? rsPaintLines[i] : rsShoulderLines[i - np];
                for (int k = 0; k + 1 < pl.Length; k++)
                {
                    var a = pl[k]; var ab = pl[k + 1] - a; float l2 = ab.sqrMagnitude;
                    float t = l2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(w - a, ab) / l2) : 0f;
                    if ((a + ab * t - w).sqrMagnitude < r2) return true;
                }
            }
            return false;
        }
        static bool RsSoft(Bucket b) => ReferenceEquals(b, kerbBucket) || ReferenceEquals(b, buckets[(int)Slot.Ground]) || ReferenceEquals(b, buckets[(int)Slot.Pavement]);
        static bool RsMasked(Vector3 localCentre)
        {
            if (rsOwn) return false;
            var w = new Vector2(localCentre.x + rsOrigin.x, localCentre.z + rsOrigin.z);
            for (int i = 0; i < rsHere.Count; i++)
            {
                var b = rsHere[i]; var p = w - b.origin;
                if (p.x < b.min.x || p.x > b.max.x || p.y < b.min.y || p.y > b.max.y) continue;
                if (JunctionOutline.InPoly(b.res.outline, p) && !(DeckMaskOn && OtherLevel(b, p, localCentre.y + rsOrigin.y))) return true;   // (MEDIANS-1224) a road over or under the junction is not the junction's (CityMeshes.DeckMask.cs)
            }
            return false;
        }

        static Trims surfFrom, surfTrims;
        static Dictionary<int, bool> rsFresh;
        /// <summary>The tile build's trims: the rules' (control) trims with the rows of every solved junction as its
        /// arms' ribbon trims. The rules' trims themselves when the switch is off or no junction is solved. Cached per
        /// control trims.</summary>
        public static Trims SurfaceTrims(CityMap map, Trims rule)
        {
            if (!RoadSurfaceOn || rule == null) { rsFresh = null; return rule; }
            if (rule.control != null) return rule;   // surface trims already
            if (ReferenceEquals(surfFrom, rule) && surfTrims != null) return surfTrims;
            var built = JunctionSurfaces.Ensure(map, (e, node) => e.a == node ? rule.atA[e.index] : rule.atB[e.index]);
            // (ROADS-2) the T junctions and plain crossings solved by rule (PSX_CITY_JOUTLINE)
            if ((JOutlineOn || SurveyPatchOn) && !JunctionSurfaces.RulesDone(rule)) { JunctionSurfaces.AddRules(rule, JoSolveAll(map, rule)); built = new List<JunctionSurfaces.Built>(JunctionSurfaces.All); }
            var t = rule;
            bool any = false; foreach (var b in built) any |= b.Solved;
            if (any)
            {
                t = rule.CloneForSurface();
                t.throughA = (int[])rule.throughA.Clone(); t.throughB = (int[])rule.throughB.Clone();
                if (rule.branchA != null) t.branchA = (int[])rule.branchA.Clone();
                if (rule.branchB != null) t.branchB = (int[])rule.branchB.Clone();
            }
            spSlotEdges.Clear();
            foreach (var b in built)
            {
                if (!b.Solved) continue;
                SpSlotNote(map, b);
                // (round 2) AN ARM'S RIBBON ENDS SQUARE AT ITS ROW: no mitre onto a through partner and no clip against a
                // host at a node the junction owns (the rule cut a branch's end along its host: a wedge of the junction's
                // row stayed unpaved). A merged bay keeps its clip: it is its host's lane.
                foreach (int n in b.nodes) { t.throughA[n] = -1; t.throughB[n] = -1; }
                foreach (var kv in b.rowOf)
                {
                    if (b.bayFrom.ContainsKey(kv.Key)) continue;
                    var e = map.edges[kv.Key];
                    if (b.nodes.Contains(e.a)) { if (t.branchA != null) t.branchA[e.index] = -1; }
                    else if (t.branchB != null) t.branchB[e.index] = -1;
                }
                foreach (var kv in b.rowOf)
                {
                    var e = map.edges[kv.Key];
                    if (b.nodes.Contains(e.a)) t.atA[e.index] = kv.Value; else t.atB[e.index] = kv.Value;
                }
                foreach (int ei in b.inside) { var e = map.edges[ei]; t.atA[e.index] = e.length; t.atB[e.index] = 0f; }
            }
            // (round 2) ONE PAVEMENT, ONE AGE: a junction's arms and inside edges take its main arm's asphalt age (the fill
            // has it: the rule's age is per OSM way, and an arm of another way met the fill with a tone step at its row)
            Dictionary<int, bool> fr = null;
            foreach (var b in built)
            {
                // (ROADS-2) not a rule junction: its fill takes its main road's age and every arm keeps its own (the side road's
                // own surface begins on its row, a joint square across it; one age map across neighbouring junctions)
                if (!b.Solved || b.mainEdge < 0 || b.rule) continue;
                var me = map.edges[b.mainEdge];
                bool mf = IsFresh(AgeSeedOf(me));
                fr ??= new Dictionary<int, bool>();
                foreach (int ei in b.rowOf.Keys) fr[ei] = mf;
                foreach (int ei in b.inside) fr[ei] = mf;
            }
            rsFresh = fr;
            if (MouthSeatOn) MtStored(map, t, built);   // (GROUND 145) CityMeshes.MouthSeat.cs
            surfFrom = rule; surfTrims = t; SurveyDrivesAgain();   // (GROUND-143) the driveways are judged by the drawn junctions
            LanePhaseEnsure(map, rule);   // (LANES-13) the broken lines' rhythm, before the first tile is laid
            return t;
        }

        /// <summary>Keep the vertices a straight run needs: a vertex goes when it lies within 2 mm (plan) and 5 mm (height)
        /// of the chord between its kept neighbours and that chord is at most 5 m.</summary>
        static List<int> RsThin(List<Vector2> p, List<float> y)
        {
            var keep = new List<int> { 0 }; int n = p.Count;
            int i = 0;
            while (i < n - 1)
            {
                int j = i + 1;
                for (int c = i + 2; c < n; c++)
                {
                    var ab = p[c] - p[i]; float len = ab.magnitude;
                    if (len > 5f || len < 1e-4f) break;
                    bool ok = true;
                    for (int q = i + 1; q < c && ok; q++)
                    {
                        float tt = Vector2.Dot(p[q] - p[i], ab) / (len * len);
                        ok = (p[i] + ab * tt - p[q]).magnitude <= 0.002f && Mathf.Abs(Mathf.Lerp(y[i], y[c], tt) - y[q]) <= 0.005f;
                    }
                    if (!ok) break;
                    j = c;
                }
                keep.Add(j); i = j;
            }
            return keep;
        }

        static void RsTop(TileMeshes tm, Vector2 org, JunctionOutline.Result r, List<Vector2> ring, float lift, bool paved)
        {
            var f = JunctionOutline.FillOnly(ring, null);
            var bk = GroundBucket(paved); var o = tm.origin;
            for (int i = 0; i + 2 < f.tris.Count; i += 3)
            {
                var a = f.fillVerts[f.tris[i]]; var b = f.fillVerts[f.tris[i + 1]]; var c = f.fillVerts[f.tris[i + 2]];
                Vector3 P(Vector2 p) => new Vector3(p.x + org.x - o.x, r.HeightAt(p) + lift, p.y + org.y - o.z);
                bk.Tri(P(a), P(b), P(c), GroundUV(paved, a.x + org.x, a.y + org.y), GroundUV(paved, b.x + org.x, b.y + org.y), GroundUV(paved, c.x + org.x, c.y + org.y));
                RsLandTris++;
            }
        }

        static void EmitRoadSurface(CityMap map, Trims trims, TileMeshes tm, JunctionSurfaces.Built js)
        {
            rsOwn = true;
            try { EmitRoadSurfaceCore(map, trims, tm, js); }
            finally { rsOwn = false; }
        }

        static void EmitRoadSurfaceCore(CityMap map, Trims trims, TileMeshes tm, JunctionSurfaces.Built js)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var r = js.res; var o = tm.origin; var org = js.origin;
            Vector3 W(Vector2 p, float y) => new Vector3(p.x + org.x - o.x, y, p.y + org.y - o.z);

            // 1. THE PAVEMENT: the fill, at its own heights (no lift), in its main arm's surface
            var me = map.edges[js.mainEdge];
            var bk = buckets[(int)SlotOf(JunctionProfile, js.rule ? JoFillSurface(map, js)
                                                                 : ArmSurface(map, trims, me, js.mainNode))];
            // THE LANE PAINT: where one road goes on through the junction (a through corner between two arms) its lines
            // are carried from one arm's row to the other's (CityMeshes.Minor ThroughPair: lines of one kind within 0.3 m
            // of each other, on the arms' own tangents; an edge line only on the side the kerb runs on) and CUT INTO the
            // fill (EmitCutFan): paint lies only where the junction's own triangles are - none off the outline, none
            // under an island
            ReleaseStrips();
            int na = r.arms.Count; var seen = new HashSet<long>();
            // (ROADS-2) a rule junction: the through road's lines as the old fan carried them (ThroughLines: the edge
            // line stops at a side road's mouth and runs on along the kerb side, the lane lines keep their phase), cut
            // into the outline's fill below
            if (js.survey) { SpThroughLines(map, trims, js, tm.origin); SpCarryLines(map, trims, js, tm.origin); SbBare(map, trims, js, tm.origin); SpEdgeLines(map, js, tm.origin); SpGlyphs(map, trims, js, tm.origin); SpStopBars(map, trims, js, tm.origin); SpMarkLines(map, trims, js, tm.origin); na = 0;
                // (PATCH-4) the paint lies on the patch's own asphalt: each strip in its road profile (its line texture) but the
                // fill's surface, so no band of the arm's asphalt shows round a line on the patch (the census's f1 / i)
                var fs = JoFillSurface(map, js);
                foreach (var st in throughStrips) if (RoadSlot(st.slot, out int pr0, out _) && pr0 >= 0) st.slot = (int)SlotOf(pr0, fs);
            }   // (PATCH-1)
            else if (js.rule) { ThroughLines(map, trims, js.ownerNode, tm.origin, false); na = 0; }
            for (int i = 0; i < na && na >= 2; i++)
            {
                var c = r.corners[i];
                if (c.shape != "through" && c.shape != "through-taper" && !c.through) continue;
                var A = map.edges[r.arms[i].id]; var B = map.edges[r.arms[(i + 1) % na].id];
                // one NAMED road going on (a split's approach and its slip are a through corner too: their lines do not pair)
                if (string.IsNullOrEmpty(A.name) || A.name != B.name) continue;
                long key = ((long)Mathf.Min(A.index, B.index) << 32) | (uint)Mathf.Max(A.index, B.index);
                if (!seen.Add(key)) continue;
                int nA = js.nodes.Contains(A.a) ? A.a : A.b, nB = js.nodes.Contains(B.a) ? B.a : B.b;
                // this corner's side is the kerb's (closed); the other side is open unless the two arms are the whole junction
                var other = r.corners[(i + 1) % na];
                bool otherOpen = !(na == 2 && (other.shape == "through" || other.shape == "through-taper"));
                var travel = -OutDir(A, nA);
                var rel = (c.pts.Count > 0 ? c.pts[c.pts.Count / 2] + org : map.nodes[nA]) - map.nodes[nA];
                bool closedLeft = travel.x * rel.y - travel.y * rel.x > 0f;
                // (round 2) paired in the world; no edge line across (the measured kerb runs there)
                bool ne0 = tpNoEdges; tpNoEdges = true; tpWorldTol = 1.3f;
                try { RsThroughLines += ThroughPair(map, trims, A, nA, B, nB, closedLeft ? false : otherOpen, closedLeft ? otherOpen : false, tm.origin, false, null); }
                finally { tpNoEdges = ne0; tpWorldTol = 0f; }
            }
            // (round 2) the junction's own paint: lines along islands, an inside edge's lanes, picks (RoadSurfacePaint.cs)
            if (!js.rule) RsPaint(map, trims, tm, js);
            int t0 = bk.t.Count;
            if (throughStrips.Count > 0 || (js.survey && SpWeldOn))
            {
                var fv = new List<FanCorner>(r.fillVerts.Count);
                for (int i = 1; i < r.fillVerts.Count; i++) fv.Add(new FanCorner { pos = W(r.fillVerts[i], r.fillY[i]) });
                cutWeld = js.survey;   // (PATCH-2) a survey patch's sheet is welded at its cuts
                if (cutWeld) { spWeldJs = js; spWeldMap = map; spWeldTrims = trims; }
                try { EmitCutFan(tm, js.ownerNode, bk, fv, W(r.fillVerts[0], r.fillY[0]), rsNoSteiner, r.tris, out _, out _); }
                finally { cutWeld = false; weldPieces.Clear(); spWeldJs = null; spWeldMap = null; spWeldTrims = null; }
                ReleaseStrips();
            }
            else
            {
                int v0 = bk.v.Count;
                for (int i = 0; i < r.fillVerts.Count; i++)
                {
                    var p = r.fillVerts[i];
                    bk.v.Add(W(p, r.fillY[i])); bk.uv.Add(new Vector2((p.x + org.x) / 12f, (p.y + org.y) / 12f));
                    if (bk.col != null) bk.col.Add(Bucket.Tint);
                    if (bk.fac != null) bk.fac.Add(Vector4.zero);
                }
                // anticlockwise in map view is clockwise seen from above: up (as the fan's)
                for (int i = 0; i + 2 < r.tris.Count; i += 3) { bk.t.Add(v0 + r.tris[i]); bk.t.Add(v0 + r.tris[i + 2]); bk.t.Add(v0 + r.tris[i + 1]); }
                ProvHook?.Invoke(bk, bk.t, t0);
            }
            tm.patchCount++; RsJunctions++; RsTris += r.tris.Count / 3;

            // 2. THE FREE EDGES: the outer ring's runs between the end rows, each with its kerb
            var ring = r.ringOuter; int n = ring.Count;
            int RowOf(Vector2 a, Vector2 b)
            {
                for (int i = 0; i < r.rowR.Length; i++)
                {
                    var p = r.rowR[i]; var d = r.rowL[i] - p; float l2 = d.sqrMagnitude; if (l2 < 1e-6f) continue;
                    float ta = Vector2.Dot(a - p, d) / l2, tb = Vector2.Dot(b - p, d) / l2;
                    if (ta < -1e-3f || ta > 1.001f || tb < -1e-3f || tb > 1.001f) continue;
                    if ((p + d * ta - a).magnitude < 0.003f && (p + d * tb - b).magnitude < 0.003f) return i;
                }
                return -1;
            }
            // (ROADS-2) a rule junction's CORNER WALKS: the old corner-walk builder (CornerWalkOf / EmitCornerWalk: its
            // kerb, walk, ramps and verge) on the outline's own ring - the arms' walks ask the same ring (CornerKindAt ->
            // FanCorners -> JoRing), so both agree. A corner with a walk takes no second kerb below.
            var walked = new HashSet<long>();
            if (js.rule && WalksOn && !(trims.bulb != null && trims.bulb[js.ownerNode]) && (KerbReturnOn || trims.ClusterOfNode(js.ownerNode) == null))
            {
                var jr = new List<FanCorner>(24);
                if (JoRing(map, trims, js.ownerNode, tm.origin, jr))
                    for (int i = 0; i < jr.Count; i++)
                    {
                        var kg = jr[i];
                        if (kg.arc || kg.mouthNext) continue;
                        int kind = CornerWalkOf(map, trims, js.ownerNode, jr, i, tm.origin, out var cwk);
                        KrNote(map, js.ownerNode, jr, i, tm.origin, kind, noneWhyNow);
                        if (JoLogOn) Debug.Log($"[JOutline] n{js.ownerNode} corner at e{kg.edge} side {kg.side}: walk kind {kind}{(kind == 0 ? " (none: why " + noneWhyNow + ")" : "")}; ring {jr.Count} corners");
                        if (kind == 0) { WalkStats.cornersNone++; WalkStats.noneWhy[noneWhyNow]++; JoCornerNone[Mathf.Clamp(noneWhyNow, 0, 15)]++; continue; }
                        // (PATCH-3) a survey patch takes walk / no walk from the walk plan, never from the old corner rule
                        if (js.survey && !SpKerb7On && !SpWalkPlanned(map, js, jr[cwk.g0].edge, jr[cwk.g0].side) && !SpWalkPlanned(map, js, jr[cwk.g1].edge, jr[cwk.g1].side)) { SpWalksRefused++; continue; }
                        if (js.survey && SpKerb7On)
                        {
                            // (PATCH-7) one kerb rule: neither ribbon builds a kerb there (a country section) = grass to the edge;
                            // both a curb alone = the curb return alone; else the old corner's walk
                            float pw0 = SpPlanW(map, js, jr[cwk.g0].edge, jr[cwk.g0].side), pw1 = SpPlanW(map, js, jr[cwk.g1].edge, jr[cwk.g1].side);
                            if (pw0 <= 0f && pw1 <= 0f) { SpWalksRefused++; continue; }
                            if (pw0 < 1f && pw1 < 1f)
                            {
                                cwk.w0 = Mathf.Min(cwk.w0, CurbOnlyW); cwk.w1 = Mathf.Min(cwk.w1, CurbOnlyW); kind = 2;
                                if (!RingStripFits(jr, cwk, tm.origin)) { SpWalksRefused++; continue; }
                            }
                        }
                        EmitCornerWalk(map, trims, tm, jr, kind, cwk);
                        walked.Add(((long)jr[cwk.g0].edge << 32) | (uint)jr[cwk.g1].edge);
                        JoCornerWalks++;
                    }
            }
            var isRow = new bool[n]; int firstRow = -1;
            for (int i = 0; i < n; i++) { isRow[i] = RowOf(ring[i], ring[(i + 1) % n]) >= 0; if (isRow[i] && firstRow < 0) firstRow = i; }
            if (firstRow >= 0)
            {
                int i = firstRow;
                for (int guard = 0; guard < n; )
                {
                    while (guard < n && isRow[i]) { i = (i + 1) % n; guard++; }
                    if (guard >= n) break;
                    var cp = new List<Vector2>(); var cy = new List<float>();
                    cp.Add(ring[i]);
                    while (guard < n && !isRow[i]) { i = (i + 1) % n; guard++; cp.Add(ring[i]); }
                    foreach (var p in cp) cy.Add(r.HeightAt(p));
                    // which corner the run holds: a median end's land is enclosed (closed against the kerb); else open ground
                    JunctionOutline.Corner corner = null; float bd = 0.05f;
                    foreach (var c in r.corners)
                    {
                        if (c.pts.Count == 0) continue;
                        var m = c.pts[c.pts.Count / 2];
                        foreach (var p in cp) { float d = (p - m).magnitude; if (d < bd) { bd = d; corner = c; } }
                    }
                    bool median = corner != null && (corner.shape == "connector" || corner.shape == "nose");
                    // (round 2) two arms abreast (a corner paved up to a line): the piece of their cut line between
                    // their rows is open pavement, no kerb
                    if (corner != null && corner.shape == "abreast") continue;
                    // (ROADS-2) its corner walk laid the kerb and the verge
                    if (corner != null && walked.Contains(((long)corner.a << 32) | (uint)corner.b)) continue;
                    // (round 2) THE EDGE KIND: a run between two sides the measure calls a shoulder has no kerb
                    bool flush = false;
                    if (corner != null && !median)
                    {
                        var mset = JunctionMeasures.Current;
                        JunctionOutline.Arm armA = null, armB = null;
                        foreach (var ar in r.arms) { if (ar.id == corner.a) armA = ar; if (ar.id == corner.b) armB = ar; }
                        if (mset != null && armA != null && armB != null && mset.edges.TryGetValue(corner.a, out var ma) && mset.edges.TryGetValue(corner.b, out var mb))
                            flush = (armA.fromA ? ma.kindL : ma.kindR) == 1 && (armB.fromA ? mb.kindR : mb.kindL) == 1;
                    }
                    // (PATCH-1) a survey patch: kerb where an arm beside the run has one, else flush (grass to the edge)
                    if (js.survey) { flush = SpFlushRun(map, js, cp, walked, out bool skipRun); median = false; if (skipRun) continue; }
                    EmitRsRun(map, trims, tm, js, cp, cy, median, corner, flush);
                }
            }

            // 3. THE ISLANDS: each a closed solid on its hole's own vertices (the kerb face up from the pavement, the top)
            for (int h = 0; h < r.ringHoles.Count; h++)
            {
                var hr = r.ringHoles[h]; int m = hr.Count; if (m < 3 || (js.survey && SpHoleTaken(r, hr, js.origin))) continue;
                float kh = h < r.holeKerb.Count ? r.holeKerb[h] : RsKerbH; int kind = h < r.holeKind.Count ? r.holeKind[h] : -1;
                float run = 0f;
                for (int k = 0; k < m; k++)
                {
                    var a = hr[k]; var b = hr[(k + 1) % m]; var d = b - a; float len = d.magnitude; if (len < 1e-4f) continue;
                    float ya = r.HeightAt(a), yb = r.HeightAt(b);
                    // the ring runs clockwise: the pavement is on its left
                    kerbBucket.WallSloped(W(a, 0f), W(b, 0f), ya, ya + kh, yb, yb + kh, new Vector2(-d.y, d.x) / len, run * 0.3f, (run + len) * 0.3f, 0f, 0.05f);
                    run += len; RsKerbTris += 2;
                }
                RsKerbM += run;
                RsTop(tm, org, r, hr, kh, kind != 0);
            }
            // 4. (round 2) THE MEDIAN ALONG THE RIBBONS beyond the rows, of the measured nose's kind (RoadSurfaceMedians.cs)
            EmitRsMedians(map, tm, js);
            RsBuildMs += sw.Elapsed.TotalMilliseconds;
        }

        /// <summary>One free run of the outline (anticlockwise: the land on its right): the kerb's face and top on the run's
        /// own vertices (thinned on straights), then the verge (open ground) or the median's land closed against it.</summary>
        static void EmitRsRun(CityMap map, Trims trims, TileMeshes tm, JunctionSurfaces.Built js, List<Vector2> cp, List<float> cy, bool median, JunctionOutline.Corner corner, bool flush = false)
        {
            if (flush)
            {
                // a shoulder: no kerb; the open ground starts at the pavement's own edge, at its height
                if (js.survey && SpVergeRun(map, trims, tm, js, cp, cy)) return;   // (ROADSALL) one verge with the roads' own
                var o0 = tm.origin; var org0 = js.origin;
                Vector3 W0(Vector2 p, float y) => new Vector3(p.x + org0.x - o0.x, y, p.y + org0.y - o0.z);
                var kp = RsThin(cp, cy);
                for (int k = 0; k + 1 < kp.Count; k++)
                {
                    var a = cp[kp[k]]; var b = cp[kp[k + 1]]; var d0 = b - a; float l0 = d0.magnitude; if (l0 < 1e-4f) continue;
                    var n0 = new Vector2(d0.y, -d0.x) / l0;
                    if (groundLog != null) groundTag = $"road-surface shoulder {js.name}";
                    EmitVergeLine(map, trims, tm, W0(a, cy[kp[k]]), W0(b, cy[kp[k + 1]]), n0, n0, 0.3f);
                }
                return;
            }
            var r = js.res; var o = tm.origin; var org = js.origin;
            Vector3 W(Vector2 p, float y) => new Vector3(p.x + org.x - o.x, y, p.y + org.y - o.z);
            var keep = RsThin(cp, cy); int m = keep.Count; if (m < 2) return;
            var p2 = new List<Vector2>(m); var y2 = new List<float>(m);
            foreach (int k in keep) { p2.Add(cp[k]); y2.Add(cy[k]); }
            // vertex normals to the land side (the right of the run), mitred so the kerb's back keeps its width
            var nr = new Vector2[m];
            for (int k = 0; k < m; k++)
            {
                Vector2 d0 = k > 0 ? (p2[k] - p2[k - 1]).normalized : (p2[1] - p2[0]).normalized;
                Vector2 d1 = k + 1 < m ? (p2[k + 1] - p2[k]).normalized : d0;
                var n0 = new Vector2(d0.y, -d0.x); var n1 = new Vector2(d1.y, -d1.x);
                var s = (n0 + n1).normalized; float c = Mathf.Max(0.5f, Vector2.Dot(s, n0));
                nr[k] = s / c;
            }
            var back = new List<Vector2>(m);
            float run = 0f;
            for (int k = 0; k < m; k++) back.Add(p2[k] + nr[k] * RsKerbW);
            for (int k = 0; k + 1 < m; k++)
            {
                float len = (p2[k + 1] - p2[k]).magnitude; if (len < 1e-4f) continue;
                var d = (p2[k + 1] - p2[k]) / len; var into = new Vector2(-d.y, d.x);   // the pavement side
                float u0 = run * 0.3f, u1 = (run + len) * 0.3f;
                kerbBucket.WallSloped(W(p2[k], 0f), W(p2[k + 1], 0f), y2[k], y2[k] + RsKerbH, y2[k + 1], y2[k + 1] + RsKerbH, into, u0, u1, 0f, 0.05f);
                kerbBucket.Up(W(p2[k], y2[k] + RsKerbH), W(p2[k + 1], y2[k + 1] + RsKerbH), W(back[k + 1], y2[k + 1] + RsKerbH), W(back[k], y2[k] + RsKerbH),
                              new Vector2(u0, 0f), new Vector2(u1, 0f), new Vector2(u1, 0.05f), new Vector2(u0, 0.05f));
                run += len; RsKerbTris += 4;
                if (!median)
                {
                    // (round 2) the kerb's BACK, down into the ground: where the land falls away behind it the kerb is a
                    // closed solid from the land side too (the island gate's SEETHRU: its face seen from behind at 81)
                    kerbBucket.WallSloped(W(back[k], 0f), W(back[k + 1], 0f), y2[k] - 0.4f, y2[k] + RsKerbH, y2[k + 1] - 0.4f, y2[k + 1] + RsKerbH, -into, u0, u1, 0f, 0.05f);
                    RsKerbTris += 2;
                    if (groundLog != null) groundTag = $"road-surface verge {js.name}";
                    EmitVergeLine(map, trims, tm, W(back[k], y2[k] + RsKerbH), W(back[k + 1], y2[k + 1] + RsKerbH), nr[k].normalized, nr[k + 1].normalized, 0.3f);
                }
            }
            RsKerbM += run;
            // the run's two ends (at the rows): the kerb's own cross-section closed
            for (int end = 0; end < 2; end++)
            {
                int k = end == 0 ? 0 : m - 1;
                var dir = end == 0 ? (p2[0] - p2[1]).normalized : (p2[m - 1] - p2[m - 2]).normalized;
                kerbBucket.WallSloped(W(p2[k], 0f), W(back[k], 0f), y2[k], y2[k] + RsKerbH, y2[k], y2[k] + RsKerbH, dir, 0f, RsKerbW * 0.3f, 0f, 0.05f);
                RsKerbTris += 2;
            }
            if (median && m >= 3)
            {
                // the land's far end, across the median at the rows: a face down into the ground, so nothing behind the
                // kerbs is seen from the ribbons' side (the island gate's SEETHRU)
                {
                    var ea = back[0]; var eb = back[m - 1]; var ed = eb - ea; float el = ed.magnitude;
                    if (el > 0.05f)
                    {
                        var inner = Vector2.zero; foreach (var q in back) inner += q; inner /= back.Count;
                        var outw = new Vector2(ed.y, -ed.x) / el; if (Vector2.Dot(outw, 0.5f * (ea + eb) - inner) < 0f) outw = -outw;
                        float ya = y2[0] + RsKerbH, yb = y2[m - 1] + RsKerbH;
                        kerbBucket.WallSloped(W(ea, 0f), W(eb, 0f), ya - 0.6f, ya, yb - 0.6f, yb, outw, 0f, el * 0.3f, 0f, 0.05f);
                        RsKerbTris += 2;
                    }
                }
                // the land between the two carriageways from the nose out to the rows: the kerb's back line, closed across
                // the median at the rows (where the ribbons' own median takes over)
                float w = (back[0] - back[m - 1]).magnitude;
                int kind = corner != null ? corner.kind : -1;
                bool paved = kind == 1 || (kind < 0 && w < 1.8f);
                var land = new List<Vector2>(back);
                if (JunctionOutline.SelfCross(land) == null) RsTop(tm, org, r, land, RsKerbH, paved);
                else Debug.Log($"[RoadSurface] {js.name}: the land behind corner e{corner.a}/e{corner.b} crosses itself (its kerb's back line): not filled");
            }
        }
    }
}
