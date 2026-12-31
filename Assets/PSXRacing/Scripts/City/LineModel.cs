using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// THE LINE MODEL (Charlotte refinement WP-11b; plan amendment A4 and A8).
    /// The owner, after ten minutes on /city/ (2026-09-29): "All sections of
    /// road that add an additional lane for a turn lane, instead expand a lane
    /// and widen on both sides, as if center aligned. Two lane to three lane to
    /// two lane. In reality it is just two lanes keeping consistent lanes with
    /// an additional lane added to left or right side for turn lane."
    ///
    /// Every drawn lateral position - both ribbon edges and every painted line
    /// - is the edge's OSM line plus an offset from here:
    ///
    ///   OFFSET   the lanes' centre sits <c>lmOff</c> off the OSM line (section
    ///            TAPR, WP-10: the through lanes keep their position along a
    ///            chain, so a 2 -> 3 -> 2 piece is offset by half the added lane
    ///            and its ribbon grows on ONE side), each side with its own
    ///            shoulder (a freeway's 1.2 m inside, 3 m outside: the lanes,
    ///            not the pavement, are centred).
    ///   TAPERS   where two through ribbons meet mitred and one side's edge
    ///            steps, only THAT side eases, on the wider arm, over TAPR's
    ///            MUTCD length (smoothstep; never clamped to one OSM piece: it
    ///            runs on through the next mitred joints), or a class default
    ///            where TAPR has no record. The other edge and every line on
    ///            the fixed side stay straight.
    ///   LINES    each painted line of the profile's texture is drawn as its
    ///            own column pair at a fixed U (CityMeshes: no squeezed
    ///            texture). Across a taper a line with a partner in the narrow
    ///            layout eases to it; a line with none (the added lane's line)
    ///            ends where the taper reaches full width.
    ///
    /// Traffic, the AI and the city race path read <see cref="LaneCentre"/>,
    /// so they drive the lanes the paint shows.
    /// </summary>
    public static partial class LineModel
    {
        /// <summary>One TAPR record: a lane-count change on the wide run's
        /// edge at one of its ends (0 a, 1 b). side 0 = the left of a->b moves,
        /// 1 the right; flags 1 turn bay, 2 full width at the node, 4 a drop,
        /// 8 untagged, 16 a SHIFT (roads pass L4: a run re-anchored at a
        /// junction eases back onto its line past it; off = the shift at the
        /// node, edge frame, len the shifting taper); dw the width change, len
        /// the MUTCD length (0: none). A change that widens both directions
        /// (Q4) has a record for each side.</summary>
        public struct Tapr { public int edge; public byte end, side, src, flags; public float dw, len, room, off; }

        /// <summary>One eased one-sided taper on an edge: the side (+1 left of
        /// a->b, the ribbon's plus side; -1 right), the reduction dw at the
        /// join, easing to 0 over len; d0 = the chain distance from the join
        /// to this edge's near end (fromA: the a end). narrow: the profile of
        /// the narrow arm at the join (the line matching). relay (roads pass
        /// L4): no width change - the lines move from this edge's layout to
        /// partner[k] at the join (dw = 1: the blend; span the largest move).
        /// twoRole (L4, owner Q4): one of a pair easing BOTH edges at once
        /// (each direction on its own outside) over one length, dwOther the
        /// other side's; the lead (1) carries the lines between the edges, the
        /// other (2) only its own edge line.</summary>
        public struct Ease
        {
            public sbyte side; public bool fromA, narrowFlip, shift, relay; public float dw, len, d0, span, dwOther, hold; public byte twoRole; public int narrow; public float[] partner; public Layout narrowLay;
            /// <summary>Roads pass L5: the join this ease was made for
            /// (<see cref="EaseTag"/>; every edge it runs on through carries
            /// the same tag), and CENTRE ONLY - a merge zone's host now carries
            /// the lane at full width (<see cref="CityMeshes.MergeZone"/>), so
            /// the pavement ignores this ease while the lanes' centre (traffic,
            /// the AI, the race line) still eases over it as before.</summary>
            public long tag; public bool centreOnly;
            /// <summary>(the road-lines round, 11-17) lines pair by PLACE, not by kind: a line of the wide edge goes to
            /// the narrow edge's line within 0.3 m of it and stays; with none there it ends (an outer turn lane that
            /// ends beside a centre lane changing hands: the TWLTL's near yellows end where the bay's white begins).</summary>
            public bool coin;
            /// <summary>(LANES 145) a closed stretch of the OUTER lane of a direction (its right-turn lane): the lines between the lanes stay where they are and only the outer one ends; without it the lane beside the middle opens (a left-turn lane).</summary>
            public bool outer;
            /// <summary>Roads pass L5, THE AUX LANE: a merge zone WIDENS the
            /// host on <see cref="side"/> (never a reduction). x = the host-chain
            /// distance from the zone's node, + into the zone arm (auxArm +1),
            /// - into the other arm (auxArm -1): full width auxW over
            /// [auxXF, auxD] (auxD = the nose N; the last auxLs before N eases
            /// from auxWN, the ramp's own outer edge there), a smoothstep taper
            /// to 0 over the auxLt before auxXF, nothing past N.</summary>
            public bool aux; public sbyte auxArm; public float auxD, auxWN, auxW, auxLs, auxXF, auxLt; public int auxZone;
            /// <summary>(road forks 12-05) the ramp's own lanes' width at N: where the ramp brings more lanes than the
            /// aux lane carries, the outer edge line follows the pavement edge out to the ramp's outer lane edge over
            /// the last auxLs before N (<see cref="AuxLineShift"/>); 0: none.</summary>
            public float auxLineN;
            /// <summary>(ramp forks 12-06, PSX_CITY_FORKS2) the nose fillet: its radius and the length before N over
            /// which the aux lane's outer edge curves out to meet the ramp's outer edge tangentially (0: none).</summary>
            public float auxFilR, auxFilT;
            /// <summary>(round A, 12-13, THE NOSE) ONE TAPER: the aux lane's outer pavement edge and its edge line run from
            /// the ramp's own outer edge at N to nothing on ONE cubic over auxLt (the whole zone's length from N): at N it
            /// has the ramp's own direction (auxTan = the tangent of the ramp's angle to its host there), at its end the
            /// host's. No ease to a full width, no full-width run, no second curve where the angle and the length allow
            /// (tan x length / width between 1.5 and 3); never a corner at N unless the angle is over what the length
            /// can turn (capped at 3 x width / length).</summary>
            public bool auxOne; public float auxTan;
            /// <summary>(round A, 12-13/14) THE SECOND LANE OPENS ON A TAPER: the edge line follows the pavement out to a wider ramp's outer lane edge on an ease of <see cref="AuxOpenRatio"/> : 1 or flatter (the forks rule asks 12 : 1).</summary>
            public bool auxOpen;
            /// <summary>The medians pass round 2 (2026-11-02), A REFUGE
            /// ISLAND'S PROFILE: the value is sampled, not eased - prof[k] at
            /// k * profDs from this edge's near end (chain distance profD0 =
            /// d0). On a shift ease it is the shift (edge frame); a WIDEN ease
            /// widens the PAVEMENT only on <see cref="side"/> (like an aux
            /// lane: the lanes, the lines and traffic never see it) - the
            /// centre lane's space beside the island.</summary>
            public float[] prof; public float profD0, profDs; public bool widen;
            /// <summary>(LANES 145) A CLOSED STRETCH: the narrow road runs from win[0] to win[1] (metres of this edge), the lane closes over the first win[2] of it and opens over the last win[3] (0: at a joint, narrow right up to it).</summary>
            public float[] win;
            /// <summary>Road-surface stage 1 (JunctionMeasures.FeedLineModel): a MEASURED edge's profile ease. Its widen
            /// is SUMMED on its side (it is what is left to the measured pavement edge after everything the rule
            /// widens or trims there, aux lanes included; it may be negative), pavement only; no island's.</summary>
            public bool measure;
        }

        /// <summary>The tag of the eases one mitred join makes on its wide
        /// arm W on a side (W's frame).</summary>
        public static long EaseTag(int node, int wide, int side) => ((long)(node + 1) << 33) | ((long)wide << 1) | (side > 0 ? 1L : 0L);
        static Dictionary<long, List<int>> taggedEdges;

        /// <summary>Roads pass L5: make every ease of a join's wide-arm side
        /// CENTRE ONLY (the pavement no longer narrows there; the lanes'
        /// centre still eases). Returns how many eases it touched.</summary>
        public static int CentreOnly(CityMap map, long tag, bool on = true)
        {
            if (taggedEdges == null || !taggedEdges.TryGetValue(tag, out var list)) return 0;
            int n = 0;
            foreach (int ei in list)
            {
                var ez = map.edges[ei].lmEase;
                if (ez == null) continue;
                if (on && CityMeshes.OlKeepsWidth(map, ei)) continue;   // (GROUND 12-29) its curb is the surveyed one already: the lane would count twice
                for (int i = 0; i < ez.Length; i++) if (ez[i].tag == tag && !ez[i].aux) { ez[i].centreOnly = on; n++; }
            }
            return n;
        }

        /// <summary>The edges a join's tag runs on (null: none).</summary>
        public static List<int> EdgesOfTag(long tag) => taggedEdges != null && taggedEdges.TryGetValue(tag, out var l) ? l : null;

        /// <summary>Roads pass L5: one aux-lane ease added to an edge.</summary>
        public static void AddAux(CityMap.Edge e, Ease z)
        {
            z.aux = true;
            var ez = e.lmEase;
            if (ez == null) { e.lmEase = new[] { z }; return; }
            var n = new Ease[ez.Length + 1];
            System.Array.Copy(ez, n, ez.Length);
            n[ez.Length] = z;
            e.lmEase = n;
        }

        /// <summary>The aux widening of one aux ease at arc s.</summary>
        public static float AuxAt(CityMap.Edge e, in Ease z, float s)
        {
            float d = z.d0 + (z.fromA ? s : e.length - s);
            return AuxProfile(z, z.auxArm * d) * CityMeshes.PcFree(e.index, s, z.side > 0);   // (GROUND 12-29) none where the plan holds the curb: pavement, edge line and marks alike
        }

        /// <summary>The aux widening at host-chain distance x (see
        /// <see cref="Ease.aux"/>).</summary>
        public static float AuxProfile(in Ease z, float x)
        {
            if (x > z.auxD + 1e-3f) return 0f;
            if (z.auxOne) return AuxOne(z, x, z.auxWN);
            // at N itself always the ramp's own outer edge (the shared vertex; (forks2) out by the nose fillet)
            if (x >= z.auxD - 1e-3f) return z.auxWN + AuxFillet(z, x);
            if (x >= z.auxXF) return AuxFull(z, x) + AuxFillet(z, x);
            if (z.auxLt > 1e-3f && x > z.auxXF - z.auxLt)
            {
                // the taper starts from whatever the full width is where it
                // starts (the ramp's own edge when it starts at N)
                float w0 = z.auxXF >= z.auxD - 1e-3f ? z.auxWN : AuxFull(z, z.auxXF);
                return w0 * Smooth((x - (z.auxXF - z.auxLt)) / z.auxLt) + AuxFillet(z, x);
            }
            return 0f;
        }
        /// <summary>(round A, 12-13) the one-taper profile from w0 at N (<see cref="Ease.auxOne"/>).</summary>
        public static float AuxOne(in Ease z, float x, float w0)
        {
            float L = z.auxLt, d = z.auxD - x;
            if (d <= 0f) return w0;
            if (L < 1e-3f || d >= L) return 0f;
            float t = d / L, m = -Mathf.Min(z.auxTan * L, 3f * w0);
            return w0 * (2f * t * t * t - 3f * t * t + 1f) + m * (t * t * t - 2f * t * t + t);
        }
        static float AuxFull(in Ease z, float x) =>
            z.auxLs > 1e-3f && x > z.auxD - z.auxLs ? z.auxW + (z.auxWN - z.auxW) * Smooth((x - (z.auxD - z.auxLs)) / z.auxLs) : z.auxW;

        /// <summary>One SPLT record (WP-11, critic C11): where an undivided
        /// road opens into its two carriageways - the node, the undivided edge,
        /// the carriageway leaving and the one arriving, their centre offsets
        /// at the node in the undivided edge's frame (+ = left of its direction
        /// into the node), and the MUTCD shifting-taper rate.</summary>
        public struct Split { public int node, u, a, b; public float offA, offB, rate; }

        public static float Smooth(float t) => t <= 0f ? 0f : t >= 1f ? 1f : t * t * (3f - 2f * t);

        static Dictionary<long, int> taprAt;
        static CityMap taprMap;
        /// <summary>A lane-count record's key: (edge, end, side) - a change that
        /// widens both directions (Q4, roads pass L4) has one per side.</summary>
        static long TaprKey(int edge, int end, int side) => ((long)edge << 2) | ((long)end << 1) | (long)side;

        /// <summary>At parse, before the elevation solve: each edge's lane
        /// centre offset and full extents. Eases come later
        /// (<see cref="BuildEases"/>, from CityMeshes.ComputeTrims).</summary>
        public static void Init(CityMap map, float[] taprOff)
        {
            foreach (var e in map.edges)
            {
                float off = taprOff != null && e.index < taprOff.Length ? taprOff[e.index] : 0f;
                float lanesHalf = (e.width - e.shl - e.shr) * 0.5f;
                e.lmOff = off;
                e.lmPlus = lanesHalf + e.shl + off;
                e.lmMinus = lanesHalf + e.shr - off;
                e.lmEase = null;
            }
            taprAt = new Dictionary<long, int>();
            taprMap = map;
            if (map.tapr != null)
                for (int i = 0; i < map.tapr.Length; i++)
                    if ((map.tapr[i].flags & 16) == 0) taprAt[TaprKey(map.tapr[i].edge, map.tapr[i].end, map.tapr[i].side)] = i;
            MirroredFixed = 0; MirroredLeft = 0;
            if (map.tapr != null) foreach (var t in map.tapr) if ((t.flags & 16) == 0) FixMirrored(map, t);
            // the splits round (PSX_CITY_BAYEND): bays that serve no street of the graph, ended
            ApplyBayEnds(map);
        }

        /// <summary>WP-10's data: 14 of its 7,652 lane-count changes (all two
        /// lanes, at junction nodes) carry the narrow run's offset MIRRORED - the
        /// side TAPR says moves is the one whose edges line up (I-277 at US 74:
        /// I-277's two lanes were drawn as the right pair of the four, and US 74's
        /// two, joining on the right, squeezed them 4.4 m). TAPR's side is the
        /// one the tags and the geometry agree on, so the narrow run is moved to
        /// line up with the wide one's FIXED edge: along its 2-arm continuation
        /// with the same profile and offset, out to the junction at its far end
        /// (where the next mouth absorbs the move). Left alone if the run meets
        /// another lane change first.</summary>
        public static int MirroredFixed, MirroredLeft;
        static void FixMirrored(CityMap map, Tapr t)
        {
            if (t.edge < 0 || t.edge >= map.edges.Length) return;
            var W = map.edges[t.edge];
            int n = t.end == 0 ? W.a : W.b;
            Vector2 OutD(CityMap.Edge e, int node) => e.a == node ? e.TangentAt(0f) : -e.TangentAt(e.length);
            var dW = OutD(W, n);
            CityMap.Edge N = null; float bd = -0.85f;
            foreach (var oi in map.nodeEdges[n])
            {
                var o = map.edges[oi];
                if (o == W || o.a == o.b) continue;
                float d = Vector2.Dot(dW, OutD(o, n));
                if (d < bd) { bd = d; N = o; }
            }
            if (N == null) return;
            bool same = (N.b == n) == (W.a == n);          // N's plus is W's plus
            float nPlus = same ? N.lmPlus : N.lmMinus, nMinus = same ? N.lmMinus : N.lmPlus;
            float dPlus = W.lmPlus - nPlus, dMinus = W.lmMinus - nMinus;
            float moving = t.side == 0 ? dPlus : dMinus, fixd = t.side == 0 ? dMinus : dPlus;
            if (!(Mathf.Abs(moving) <= 0.05f && Mathf.Abs(fixd - t.dw) <= 0.3f)) return;
            // the move in W's frame that lines N's fixed side up: fixed plus ->
            // N.plus += fixd (its offset +fixd); fixed minus -> N.minus += fixd
            // (its offset -fixd)
            float deltaW = t.side == 0 ? -fixd : fixd;      // N's offset change, W's frame
            // the narrow run: N, then on through 2-arm nodes while the profile and offset hold
            var run = new List<(CityMap.Edge e, float sign)>();
            var cur = N; int at = n; float sign = same ? 1f : -1f;
            for (int guard = 0; guard < 64; guard++)
            {
                run.Add((cur, sign));
                int far = cur.a == at ? cur.b : cur.a;
                if (map.nodeEdges[far].Count != 2) break;   // a junction (or a dead end): the mouth absorbs it
                int nxI = map.nodeEdges[far][0] == cur.index ? map.nodeEdges[far][1] : map.nodeEdges[far][0];
                var nx = map.edges[nxI];
                if (nx == cur || nx.a == nx.b) break;
                if (nx.profile != cur.profile || Mathf.Abs(nx.lmOff * ((nx.a == far) == (cur.b == far) ? 1f : -1f) - cur.lmOff) > 0.05f)
                { MirroredLeft++; return; }
                // through far: nx runs the same way as cur if cur arrives (b) and nx leaves (a)
                sign *= ((nx.a == far) == (cur.b == far)) ? 1f : -1f;
                cur = nx; at = far;
            }
            foreach (var (e, sg) in run)
            {
                float d = deltaW * sg;
                e.lmOff += d; e.lmPlus += d; e.lmMinus -= d;
            }
            MirroredFixed++;
        }

        /// <summary>The ribbon's extents off the OSM line at arc position s:
        /// ePlus to the left of a->b (CityMeshes' R vertex, p + right * ePlus),
        /// eMinus to the right (its L vertex, p - right * eMinus), tapers
        /// applied. An edge the model never saw is centred at half its width.</summary>
        public static void Extents(CityMap.Edge e, float s, out float eMinus, out float ePlus)
        {
            Ext(e, s, true, out eMinus, out ePlus);
            if (stW != null || beOf != null) { ePlus += SplitTaperAt(e, s, 1) + BeExtra(e, s, 1); eMinus += SplitTaperAt(e, s, -1) + BeExtra(e, s, -1); }   // (LANES 143) a split's outer edge as one taper
            if (CityMeshes.TracedOn) CityMeshes.OlOwnExt(e, s, ref eMinus, ref ePlus);   // (GROUND 12-31) a road laid as one surface
        }

        /// <summary>pave: the PAVEMENT (aux lanes in, centre-only eases out);
        /// otherwise the LANES' frame the centre is read from (aux lanes out,
        /// centre-only eases in: traffic drives the through lanes as before).</summary>
        static void Ext(CityMap.Edge e, float s, bool pave, out float eMinus, out float ePlus, bool nose = true, bool survey = true)
        {
            Ext0(e, s, pave, out eMinus, out ePlus, nose, survey); if (kcSq != null) KcExt(e, s, ref eMinus, ref ePlus); if (tlSq != null) TlExt(e, s, ref eMinus, ref ePlus);   // (LANES 144) what a half gives to the median beside it
        }
        static void Ext0(CityMap.Edge e, float s, bool pave, out float eMinus, out float ePlus, bool nose, bool survey)
        {
            ePlus = e.lmPlus; eMinus = e.lmMinus;
            if (ePlus == 0f && eMinus == 0f) { ePlus = eMinus = e.width * 0.5f; return; }
            var ez = e.lmEase;
            if (ez == null) return;
            float rp = 0f, rm = 0f, sh = 0f, ap = 0f, am = 0f, np = 0f, nm = 0f, mp = 0f, mm = 0f, xp = 0f, xm = 0f; bool planned = e.plan != null;
            for (int i = 0; i < ez.Length; i++)
            {
                if (ez[i].relay) continue;
                // (road-surface stage 1) a measured edge's widen: summed, pavement only
                if (ez[i].measure && ez[i].widen) { if (pave && (survey || !planned)) { float w = Reduction(e, ez[i], s); if (ez[i].side > 0) mp += w; else mm += w; } continue; }
                if (ez[i].aux || ez[i].widen)
                {
                    if (!pave) continue;
                    if (!nose && ez[i].widen && ez[i].tag == NoseFilletTag) continue;   // (forks2) the host's own edge
                    float w = ez[i].widen ? Reduction(e, ez[i], s) : AuxAt(e, ez[i], s);
                    // the splits round's flush nose: a NEGATIVE widen trims the inner shoulder where
                    // the two carriageways' lane bands are closer than their shoulders (only the
                    // axis-frame profile writes one; every other widen is >= 0 as before)
                    if (w < 0f) { if (ez[i].side > 0) { if (w < np) np = w; } else if (w < nm) nm = w; continue; }
                    // (LANES-4) on a planned road the exit or turn lane lies on the surveyed pavement: past it only where it is wider
                    if (planned && ez[i].aux) { if (!survey) continue; w *= CityMeshes.CtFree(e.index, s, ez[i].side > 0); if (ez[i].side > 0) { if (w > xp) xp = w; } else if (w > xm) xm = w; continue; }
                    if (planned && ez[i].widen && ez[i].tag == CityMeshes.ApronTag) w *= CityMeshes.CtFree(e.index, s, ez[i].side > 0) * CityMeshes.PcFree(e.index, s, ez[i].side > 0);   // (LANES 145) nor does a ramp's apron where the curb is traced (W.T. Harris at I-85: 12 ft too wide past the ramp)
                    if (ez[i].side > 0) { if (w > ap) ap = w; } else if (w > am) am = w;
                    continue;
                }
                float cf = 1f;
                if (pave && ez[i].centreOnly)
                {
                    // (LANES 145) a lane added at a ramp: the merge zone takes the taper out of the pavement, but where the curb is traced
                    // its width was measured with the taper in (W.T. Harris past the I-85 ramp stood a lane too wide)
                    if (!planned || (cf = 1f - CityMeshes.CtFree(e.index, s, ez[i].side > 0)) <= 0f) continue;
                }
                float r = Reduction(e, ez[i], s) * cf;
                if (ez[i].shift) { sh += r; continue; }
                if (ez[i].side > 0) { if (r > rp) rp = r; } else if (r > rm) rm = r;
            }
            ePlus -= rp - sh; eMinus -= rm + sh;
            if (planned) { ePlus += PlanOut(ap + np + mp, xp); eMinus += PlanOut(am + nm + mm, xm); return; }
            ePlus += ap + np + mp; eMinus += am + nm + mm;
        }

        /// <summary>(LANES-4, 12-22, with ROADSALL) A planned side's edge past the rule's: the survey's widening w, or the exit / turn
        /// lane where that reaches further. Where the survey stands INSIDE the rule's edge (w under 0) and no such lane runs, w itself:
        /// Max(w, 0) left the ribbon at the rule's width while corners, trims and kerbs stood on the plan. An opening lane takes the
        /// edge over within its first metre of width, no step.</summary>
        static float PlanOut(float w, float aux) => w >= aux ? w : w >= 0f ? aux : aux <= 0f ? w : Mathf.Lerp(w, aux, aux);

        /// <summary>The pavement's extents with no aux lane (roads pass L5):
        /// the host's own edge, where a merge zone's lane is added.</summary>
        public static void ExtentsNoAux(CityMap.Edge e, float s, out float eMinus, out float ePlus)
        {
            // (LANES-4) a planned road: the lanes and the rule's shoulder, without what the survey adds outside them (the exit lane
            // starts at the through lanes, not at the far side of a parking lane)
            Ext(e, s, true, out eMinus, out ePlus, nose: false, survey: false);
            var ez = e.lmEase;
            if (ez == null || e.plan != null) return;
            float ap = 0f, am = 0f;
            for (int i = 0; i < ez.Length; i++)
            {
                if (!ez[i].aux) continue;
                float w = AuxAt(e, ez[i], s);
                if (ez[i].side > 0) { if (w > ap) ap = w; } else if (w > am) am = w;
            }
            ePlus -= ap; eMinus -= am;
        }

        /// <summary>The pavement as L4 drew it (roads pass L5's BEFORE, for the
        /// MERGE report): no aux lane, every mouth ease narrowing it.</summary>
        public static void ExtentsBefore(CityMap.Edge e, float s, out float eMinus, out float ePlus)
        {
            Ext(e, s, false, out eMinus, out ePlus);
        }

        /// <summary>How far the edge line on a side (+1 plus, -1 minus) moves
        /// out with an aux lane at s: the lane's own width over the full-width
        /// run (the shoulder beside it is the ramp's at N, the host's past
        /// its ease), the eased edge through the taper. The outer edge line
        /// rides the aux lane; the line between it and the through lanes is
        /// A8's (L6).</summary>
        public static float AuxLineShift(CityMap.Edge e, float s, int side)
        {
            var ez = e.lmEase;
            if (ez == null) return 0f;
            float a = 0f;
            for (int i = 0; i < ez.Length; i++)
            {
                if (!ez[i].aux || (ez[i].side > 0) != (side > 0)) continue;
                float x = ez[i].auxArm * (ez[i].d0 + (ez[i].fromA ? s : e.length - s));
                // (round A, 12-13) one taper: the edge line runs from the ramp's lanes' outer edge at N on the pavement's own curve
                if (ez[i].auxOne) { float wl = x > ez[i].auxD + 1e-3f ? 0f : AuxOne(ez[i], x, ez[i].auxW); if (wl > a) a = wl; continue; }
                float w = x > ez[i].auxD + 1e-3f ? 0f : x >= ez[i].auxXF ? ez[i].auxW : AuxProfile(ez[i], x);
                // (road forks 12-05, rules 3 / 4 / 7) the pavement widens to the ramp's own width over the last auxLs
                // before N; where the ramp brings more lanes than the aux lane carries, the edge line follows that
                // edge (it stayed a lane out and ran into the ramp's lane line at N, the new lane growing outside it)
                // (only where that ease is a taper, 12:1 or flatter: a shorter one would put a jog in the line)
                if (ForkLinesOn && ez[i].auxLineN > ez[i].auxW + 0.3f && ez[i].auxLs >= (ez[i].auxOpen ? AuxOpenRatio : AuxLineRatio) * (ez[i].auxLineN - ez[i].auxW) && x <= ez[i].auxD + 1e-3f && x >= ez[i].auxXF && x > ez[i].auxD - ez[i].auxLs)
                    w = ez[i].auxW + (ez[i].auxLineN - ez[i].auxW) * Smooth((x - (ez[i].auxD - ez[i].auxLs)) / ez[i].auxLs);
                // (forks2) the edge line rides the nose fillet with its pavement (in the taper AuxProfile has it)
                if (x >= ez[i].auxXF && x <= ez[i].auxD + 1e-3f) w += AuxFillet(ez[i], x);
                if (w > a) a = w;
            }
            return a;
        }

        /// <summary>The aux widening on a side (+1 plus, -1 minus) at s.</summary>
        public static float AuxWidth(CityMap.Edge e, float s, int side)
        {
            var ez = e.lmEase;
            if (ez == null) return 0f;
            float a = 0f;
            for (int i = 0; i < ez.Length; i++)
                if (ez[i].aux && (ez[i].side > 0) == (side > 0))
                    // (forks2) the lane's width: the nose fillet is pavement beside it, not lane
                    a = Mathf.Max(a, AuxAt(e, ez[i], s) - AuxFillet(ez[i], ez[i].auxArm * (ez[i].d0 + (ez[i].fromA ? s : e.length - s))));
            return a;
        }

        /// <summary>The median tapers' lateral shift at s (+ left of a->b).</summary>
        public static float ShiftAt(CityMap.Edge e, float s)
        {
            var ez = e.lmEase;
            if (ez == null) return 0f;
            float sh = 0f;
            for (int i = 0; i < ez.Length; i++) if (ez[i].shift) sh += Reduction(e, ez[i], s);
            return sh;
        }

        /// <summary>One ease's own value at s (for reports).</summary>
        public static float EaseAt(CityMap.Edge e, in Ease z, float s) => Reduction(e, z, s);
        static float Reduction(CityMap.Edge e, in Ease z, float s)
        {
            float d = z.d0 + (z.fromA ? s : e.length - s);
            if (z.prof != null) return ProfAt(z, d);
            if (z.win != null) return z.dw * ShutAt(z.win, s);
            if (d >= z.len) return 0f;
            return z.dw * (1f - Smooth(Mathf.Max(0f, d - z.hold) / (z.len - z.hold)));   // (hold: LANES-8, the narrow road goes on that far past the joint; 0 without a photograph)
        }

        /// <summary>How far a closed stretch is closed at s: 0 open, 1 shut.</summary>
        static float ShutAt(float[] w, float s)
        {
            if (w[2] <= 0f ? s < w[0] - 1f : s <= w[0]) return 0f; if (w[3] <= 0f ? s > w[1] + 1f : s >= w[1]) return 0f;
            float k = 1f; if (w[2] > 0f) k = Mathf.Min(k, Smooth(Mathf.Clamp01((s - w[0]) / w[2]))); if (w[3] > 0f) k = Mathf.Min(k, Smooth(Mathf.Clamp01((w[1] - s) / w[3])));
            return k;
        }
        /// <summary>A profile ease's value at chain distance d (linear between
        /// its samples, held past its ends).</summary>
        static float ProfAt(in Ease z, float d)
        {
            var p = z.prof;
            float x = (d - z.profD0) / z.profDs;
            if (x <= 0f) return p[0];
            int n = p.Length;
            if (x >= n - 1) return p[n - 1];
            int i = (int)x;
            return p[i] + (p[i + 1] - p[i]) * (x - i);
        }

        /// <summary>Half width and centre offset (+ left of a->b) at s: the
        /// ribbon is centre ± half about p + right * centre.</summary>
        public static void CentreAt(CityMap.Edge e, float s, out float centre, out float half)
        {
            Extents(e, s, out float eM, out float eP);
            centre = 0.5f * (eP - eM); half = 0.5f * (eP + eM);
        }

        /// <summary>The LANES' centre off the OSM line (+ left of a->b): halfway
        /// between the two edges less their shoulders, eased with any taper.
        /// Traffic, the AI and the race path drive about this line.</summary>
        public static float LaneCentre(CityMap.Edge e, float s)
        {
            Ext(e, s, false, out float eM, out float eP);
            return 0.5f * ((eP - e.shl) - (eM - e.shr));
        }

        /// <summary>The point on the lanes' centre at s (world plan).</summary>
        public static Vector2 LanePoint(CityMap.Edge e, float s)
        {
            // roads pass L5 (plan A9): a ramp between its nose and its node
            // drives the host's aux lane (the ramp's own ribbon ends at N)
            if (CityMeshes.ZoneLanePoint(e, s, out var zp))
            {
                // (road-surface round 2) a bay inside its junction: its own line through the opening
                if (CityMeshes.RoadSurfaceOn && JunctionSurfaces.BayLane(e, s, zp, out var bp)) return bp;
                return zp;
            }
            return OwnLanePoint(e, s);
        }

        /// <summary>The point on the lanes' centre at s, the edge's own (no
        /// merge zone mapping).</summary>
        public static Vector2 OwnLanePoint(CityMap.Edge e, float s)
        {
            if (RefugeNormal(e, s, out var nL)) return e.PointAt(s) + nL * LaneCentre(e, s);
            // at a polyline vertex, the bisector (the ribbon's own section)
            var t = e.TangentAt(Mathf.Max(0f, s - 0.01f)) + e.TangentAt(Mathf.Min(e.length, s + 0.01f));
            t = t.sqrMagnitude > 1e-8f ? t.normalized : e.TangentAt(s);
            return e.PointAt(s) + new Vector2(-t.y, t.x) * LaneCentre(e, s);
        }

        // ================================================================
        //  Tapers: built once per map from the mitred joins
        // ================================================================

        /// <summary>Every mitred through join (node, the two edges), and the
        /// mitre partner of an edge at a node (-1: none) to run a taper on
        /// through. Clears and rebuilds every edge's eases.</summary>
        public static void BuildEases(CityMap map, List<(int node, int e, int o)> joins, System.Func<CityMap.Edge, int, int> partner)
        {
            var add = new List<Ease>[map.edges.Length]; stW = null; kcSq = null; tlSq = null; BranchEndsClear();
            foreach (var e in map.edges) e.lmEase = null;
            var lap = System.Diagnostics.Stopwatch.StartNew(); float lapAt = 0f;
            float Lap() { float now = (float)lap.Elapsed.TotalMilliseconds, d = now - lapAt; lapAt = now; return d; }
            // the splits round: the line sets for the current scope (the gate switches it in-process)
            if (bayEndMap != map || bayEndScope != SplitAxis) ApplyBayEnds(map);
            ClearSplitFrames();
            taggedEdges = new Dictionary<long, List<int>>();
            EasedJoins = 0; EasedDefault = 0; EaseSteps = 0; SplitTapers = 0; HeldJoins = 0; CrossedJoins = 0; JointTapersRaised = JointTapersShort = JointTapersBay = 0; JointTapersAddedM = 0f; JointTaperEdgeSet.Clear(); JointSplitHolds = 0; JointSplitHoldLog.Clear();
            BranchDropHeld = 0; BranchDropFound = 0; BranchDropLog.Clear(); BranchDropHeldAt.Clear(); ForkHolds = 0; ForkHoldLog.Clear();
            TwoSidedJoins = 0; PocketsHeld = 0; OuterLaneEnds = 0; RelayJoins = 0; RelayShort = 0; ReShifts = 0; RelayNoseLive = 0; TaperFloorRaised = 0; TaperFloorShort = 0; TaperFloorShortLog.Clear(); RelayHandOvers = 0; RelayBayCross = 0;
            var splitAt = new Dictionary<int, Split>();
            if (map.splt != null) foreach (var sp in map.splt) splitAt[sp.node] = sp;
            // the joins whose two arms agree in width but not in their lines
            // (roads pass L4): found first, so a relay at one end of an edge
            // knows whether the other end needs its room too
            var relayJoin = new HashSet<int>(); var relayNode = new HashSet<int>();
            // Round 5: the refuge pairs this build draws (the accepted list) are
            // known before the relays, so the relay's nose clearance reaches only
            // their noses - every other split node relays exactly as live does
            var planClock = System.Diagnostics.Stopwatch.StartNew();
            var plan = RefugeOn ? PlanRefuges(map, splitAt) : null;
            RefugePlanMs = (float)planClock.Elapsed.TotalMilliseconds;
            relayNoses = null;
            if (plan != null && plan.Count > 0)
            {
                relayNoses = new HashSet<int>();
                foreach (var pl in plan) { relayNoses.Add(pl.sp.node); relayNoses.Add(pl.s2.node); }
            }
            for (int j = 0; j < joins.Count; j++)
            {
                var (n, ei, oi) = joins[j];
                if (ei == oi || (splitAt.TryGetValue(n, out var sj) && (ei == sj.u || oi == sj.u))) continue;
                if (NeedsRelay(map.edges[ei], map.edges[oi], n)) { relayJoin.Add(j); relayNode.Add(n); }
            }
            for (int jn = 0; jn < joins.Count; jn++)
            {
                var (n, ei, oi) = joins[jn];
                var E = map.edges[ei]; var O = map.edges[oi];
                if (E == O) continue;
                // where an undivided road opens into its carriageways, the one
                // it mitres with takes its half by the median taper below; the
                // other half is the other carriageway's (no taper there)
                if (splitAt.TryGetValue(n, out var spj) && (ei == spj.u || oi == spj.u)) continue;
                if (ForkHoldAt(map, add, partner, E, O, n)) continue;   // (LANES-144) the road keeps its lanes to the fork: LineModel.ForkHold.cs
                bool eIn = E.b == n, oOut = O.a == n;   // travel: along E into n, along O out of n
                // BOTH EDGES STEP (a lane-count change the data centred on the
                // node - a junction the builder mitres, a one-way carriageway
                // leaving a two-way road): never widened on both sides (A8).
                // One edge is held: the narrow arm is shifted over to it on a
                // shifting taper, and the wide arm eases the whole difference
                // on the other side.
                {
                    float DStep(int sideT)
                    {
                        int es = eIn ? sideT : -sideT, os = oOut ? sideT : -sideT;
                        return (es > 0 ? E.lmPlus : E.lmMinus) - (os > 0 ? O.lmPlus : O.lmMinus);
                    }
                    float dLt = DStep(1), dRt = DStep(-1);
                    if ((dLt > 0.02f && dRt > 0.02f) || (dLt < -0.02f && dRt < -0.02f))
                    {
                        bool eWide = dLt > 0f;
                        var W = eWide ? E : O; var N = eWide ? O : E;
                        // travel frame (+1 left): which side is held
                        int fixT; bool outerTurn = false;
                        bool nForward = N == E ? eIn : oOut;     // N's a->b runs the travel way
                        bool wForward = W == E ? eIn : oOut;
                        if (N.oneway != W.oneway)
                        {
                            // a one-way carriageway keeps its direction's half: its
                            // travel-right edge is the held one
                            var ow = N.oneway ? N : W;
                            bool owForward = ow == E ? eIn : oOut;
                            fixT = owForward ? -1 : 1;
                        }
                        else if (TwoSided(W, n)) fixT = 0;   // Q4: each direction widens on its own outside
                        else if (SurveyLaneSide(W, N, wForward, nForward, out int laneT)) { fixT = laneT; SurveyLaneSides++; }
                        // the road-lines round (PSX_CITY_ROADLINES): a CENTRE LANE opens - the wide arm carries the
                        // narrow arm's lanes each way and a two-way left-turn lane between them (six lanes into the
                        // seven-lane street): both directions move out half a lane, each on its own side
                        else if (RoadLinesOn && !W.oneway && !N.oneway && W.hasLset && N.hasLset && W.lsCentre == 2 && N.lsCentre == 1
                                 && (((W.a == n) != (N.a == n)) ? (W.lsNF == N.lsNF && W.lsNB == N.lsNB) : (W.lsNF == N.lsNB && W.lsNB == N.lsNF))
                                 && Mathf.Abs(Mathf.Abs(dLt) - Mathf.Abs(dRt)) < 0.05f) fixT = 0;
                        else if (taprAt != null && (taprAt.TryGetValue(TaprKey(W.index, W.a == n ? 0 : 1, 0), out int tiW)
                                                    || taprAt.TryGetValue(TaprKey(W.index, W.a == n ? 0 : 1, 1), out tiW)))
                        {
                            int mW = taprMap.tapr[tiW].side == 0 ? 1 : -1;       // the moving side, W's frame
                            fixT = -(wForward ? mW : -mW);
                        }
                        else if (RoadLinesOn && OuterTurnLaneEnds(W, N, wForward, nForward, Mathf.Abs(dLt) + Mathf.Abs(dRt), out int outerT)) { fixT = -outerT; OuterLaneEnds++; outerTurn = true; }
                        else fixT = Mathf.Abs(dRt) <= Mathf.Abs(dLt) ? -1 : 1;   // the smaller step is held: the fewest lanes move
                        if (fixT == 0)
                        {
                            // TWO-SIDED (owner Q4): both edges ease on the wide
                            // arm - the centre line and the through lanes stay put
                            TwoSidedJoins++;
                            // one length for both (the longer record's, within
                            // the room both sides share): the lines between the
                            // edges then move once, to where the narrow arm has them
                            float dl2 = eWide ? dLt : -dLt, dr2 = eWide ? dRt : -dRt, len2 = 0f; bool fromT2 = true;
                            for (int sideT = -1; sideT <= 1; sideT += 2)
                            {
                                float d = sideT > 0 ? dl2 : dr2;
                                if (d <= 0.005f) continue;
                                len2 = Mathf.Max(len2, LengthFor(W, n, sideT * (wForward ? 1 : -1), d, out bool ft));
                                fromT2 &= ft;
                            }
                            len2 = Mathf.Max(0.5f, Mathf.Min(len2, RoomAlong(map, partner, W, n, 1, true)));
                            bool lead = true;
                            for (int sideT = 1; sideT >= -1; sideT -= 2)
                            {
                                float d = sideT > 0 ? dl2 : dr2, dO = sideT > 0 ? dr2 : dl2;
                                if (d <= 0.005f) continue;
                                int wSd = sideT * (wForward ? 1 : -1);
                                EasedJoins++; if (!fromT2) EasedDefault++;
                                Propagate(map, add, partner, W, n, wSd, d, len2, 0f, N, (W.a == n) == (N.a == n), 0, Mathf.Max(0f, dO), (byte)(lead ? 1 : 2));
                                lead = false;
                            }
                            continue;
                        }
                        float dFix = Mathf.Abs(fixT > 0 ? dLt : dRt), dMove = Mathf.Abs(dLt) + Mathf.Abs(dRt);
                        // N shifts toward the held side (in its own frame)
                        float shiftN = fixT * dFix * (nForward ? 1f : -1f);
                        float shLen = Mathf.Max(FloorOf(N), dFix * ShiftRate(N));
                        PropagateShift(map, add, partner, N, n, shiftN, shLen, 0f, 0);
                        int wSide = -fixT * (wForward ? 1 : -1);
                        // (wedlane 11-06) the lane leaves on the branch: W holds its width to the node
                        if (JointSplitHold(map, add, partner, W, N, n, wSide) || BranchDropAt(map, add, partner, W, N, n, wSide, shiftN) || PocketHolds(map, W, n, wSide, dMove)) { HeldJoins++; continue; }   // (round D: LineModel.Joints.cs)
                        float len = LengthFor(W, n, wSide, dMove, out bool fromTapr);
                        // an outer TURN lane that ends: its traffic turns off, nobody merges - the bay's taper (8:1 to
                        // 15:1, AASHTO's deceleration-lane taper) at the node, not the merging taper W S that ran it out
                        // over 165 m (North Tryon at Dorton St: over the whole seven-lane piece the owner stood on)
                        if (outerTurn && !fromTapr) len = Mathf.Max(BayCrossMinM, dMove * BayTaperRate(Mathf.Max(SpeedMph(W), SpeedMph(N))));
                        EasedJoins++; HeldJoins++; if (!fromTapr) EasedDefault++;
                        Propagate(map, add, partner, W, n, wSide, dMove, len, 0f, N, (W.a == n) == (N.a == n), 0, coin: outerTurn);
                        continue;
                    }
                    // CROSSED: each arm sticks out on a different side - the two
                    // ribbons' lanes are off each other (the data re-anchored at a
                    // junction the builder mitres). Easing each side on its wider
                    // arm pinched the road to what the two share. The narrower arm
                    // is shifted instead (by the least that makes one edge flush),
                    // and the wider eases what is left, on the other side.
                    if ((dLt > 0.02f && dRt < -0.02f) || (dLt < -0.02f && dRt > 0.02f))
                    {
                        bool eWider = E.lmPlus + E.lmMinus >= O.lmPlus + O.lmMinus;
                        var W = eWider ? E : O; var N = eWider ? O : E;
                        float sg = eWider ? 1f : -1f;                   // (W - N) = sg * (E - O)
                        float dLw = sg * dLt, dRw = sg * dRt;
                        // shift N (travel frame, + left): dLw flushes the left, -dRw the right
                        float shT = Mathf.Abs(dLw) <= Mathf.Abs(dRw) ? dLw : -dRw;
                        int openT = Mathf.Abs(dLw) <= Mathf.Abs(dRw) ? -1 : 1;   // the side left to ease
                        bool nForward = N == E ? eIn : oOut, wForward = W == E ? eIn : oOut;
                        float shiftN = shT * (nForward ? 1f : -1f);
                        float shLen = Mathf.Max(FloorOf(N), Mathf.Abs(shT) * ShiftRate(N));
                        PropagateShift(map, add, partner, N, n, shiftN, shLen, 0f, 0);
                        CrossedJoins++;
                        float rest = dLw + dRw;                         // W's extra width, on the open side
                        if (rest > 0.005f)
                        {
                            int wSide = openT * (wForward ? 1 : -1);
                            if (PocketHolds(map, W, n, wSide, rest)) continue;
                            float len = LengthFor(W, n, wSide, rest, out bool fromTapr);
                            EasedJoins++; if (!fromTapr) EasedDefault++;
                            Propagate(map, add, partner, W, n, wSide, rest, len, 0f, N, (W.a == n) == (N.a == n), 0);
                        }
                        continue;
                    }
                }
                if (relayJoin.Contains(jn)) { Relay(map, add, E, O, n, relayNode); continue; }
                for (int sideT = -1; sideT <= 1; sideT += 2)
                {
                    int eSide = eIn ? sideT : -sideT, oSide = oOut ? sideT : -sideT;
                    float extE = eSide > 0 ? E.lmPlus : E.lmMinus, extO = oSide > 0 ? O.lmPlus : O.lmMinus;
                    float d = extE - extO;
                    if (Mathf.Abs(d) <= 0.005f) continue;
                    var W = d > 0f ? E : O; var N = d > 0f ? O : E;
                    int wSide = d > 0f ? eSide : oSide;
                    if (JointSplitHold(map, add, partner, W, N, n, wSide) || BranchDropAt(map, add, partner, W, N, n, wSide) || PocketHolds(map, W, n, wSide, Mathf.Abs(d))) continue;   // (wedlane 11-06; round D: LineModel.Joints.cs)
                    float len = LengthFor(W, n, wSide, Mathf.Abs(d), out bool fromTapr);
                    if (len < 0.5f) { EaseSteps++; continue; }
                    EasedJoins++; if (!fromTapr) EasedDefault++;
                    // the narrow arm's painter frame against the wide's: flipped
                    // when the two run opposite ways through the node (a one-way
                    // layout's yellow left edge is then on the wide one's right)
                    bool flip = (W.a == n) == (N.a == n);
                    Propagate(map, add, partner, W, n, wSide, Mathf.Abs(d), len, 0f, N, flip, 0);
                }
            }
            NarrowStarts(map, add, partner); ShutStretches(map, add);
            // THE MEDIAN TAPERS (critic C11, section SPLT): each carriageway
            // starts where its lanes are in the undivided road and eases onto
            // its own line over the MUTCD shifting taper - two carriageways,
            // never one road that bulges into two
            PartJoinsMs = Lap();
            var refuge = RefugeOn ? FindRefuges(map, add, partner, plan) : null;
            if (!RefugeOn) ClearRefuges();
            PartRefugesMs = Lap();
            // the splits round (J1 Phase B, PSX_CITY_SPLITAXIS): the axis-frame profile at in-scope split nodes
            HashSet<int> splitNodeSet = null; HashSet<long> refugeEndSet = null;
            if (SplitsOn)
            {
                splitNodeSet = new HashSet<int>(splitAt.Keys);
                refugeEndSet = refuge != null ? new HashSet<long>(refuge.Keys) : new HashSet<long>();
            }
            // Phase C: the tight twins (two carriageways mapped closer than their own lanes) pushed apart, before
            // any split's profile reads their lines
            if (SplitsOn && (CityPhaseC || TwinsEverywhere) && PhaseCTightOn) BuildTightTwins(map, add, partner, splitAt, splitNodeSet, refugeEndSet);
            PartTwinsMs = Lap();
            ssOf.Clear(); SsHalves = 0; SsTell?.Clear();
            foreach (var sp in splitAt.Values)
            {
                if (sp.u < 0 || sp.u >= map.edges.Length) continue;
                var U = map.edges[sp.u];
                var framed = SplitsOn && (InSplitScope(map, sp.node) || TwinScopeNode(sp.node)) ? BuildSplitNode(map, add, partner, sp, splitNodeSet, refugeEndSet) : null;
                var tu = U.a == sp.node ? -U.TangentAt(0f) : U.TangentAt(U.length);   // into the node
                var leftU = new Vector2(-tu.y, tu.x);
                for (int c = 0; c < 2; c++)
                {
                    int ci = c == 0 ? sp.a : sp.b;
                    float offC = c == 0 ? sp.offA : sp.offB;
                    if (ci < 0 || ci >= map.edges.Length) continue;
                    var C = map.edges[ci];
                    if (C.a != sp.node && C.b != sp.node) continue;
                    var tc = C.a == sp.node ? C.TangentAt(0f) : C.TangentAt(C.length);
                    float sign = Vector2.Dot(leftU, new Vector2(-tc.y, tc.x)) >= 0f ? 1f : -1f;
                    // the carriageway's OUTER edge (away from the other one: the
                    // side SPLT's offset points to) runs on flush with the
                    // undivided road's edge on that side
                    float out1 = Mathf.Sign(offC * sign);           // C's frame: +1 its plus side
                    if (out1 == 0f) continue;
                    // U's extent on that side (U's plus is leftU when it runs into the node)
                    bool outIsLeftU = out1 * sign > 0f, uPlusIsLeftU = U.b == sp.node;
                    float uOut = outIsLeftU == uPlusIsLeftU ? U.lmPlus : U.lmMinus;
                    float cOut = out1 > 0f ? C.lmPlus : C.lmMinus;
                    float shift0 = out1 * (uOut - cOut);
                    if (Mathf.Abs(shift0) < 0.02f) continue;
                    float len = Mathf.Max(FloorOf(C), Mathf.Max(10f, sp.rate) * Mathf.Abs(shift0));
                    // A REFUGE ISLAND (the owner, 2026-11-02): the shift fades
                    // out by mid-island, so the island is OSM's own width there
                    // round 2: the island's own profile drew this carriageway end
                    // to end. Round 5: only accepted pairs are refuges at all (no
                    // round-1 cap); any other split tapers exactly as live
                    if (refuge != null && refuge.ContainsKey(RefugeKey(sp.node, ci))) { RefugeTapers++; SsTell?.Add($"{sp.node}\te{ci}\trefuge"); continue; }
                    if (framed != null && framed.Contains(ci)) { SsTell?.Add($"{sp.node}\te{ci}\tframed"); continue; }   // the splits round: drawn by its axis-frame profile
                    if (!(SplitStraightOn && StraightShift(map, partner, sp.node, C, OtherHalf(map, sp, c), offC, c == 0 ? sp.offB : sp.offA, out1, shift0, len)))   // (LANES 143) only what the half's own line has not moved yet
                    PropagateShift(map, add, partner, C, sp.node, shift0, len, 0f, 0);
                    SplitTapers++;
                }
            }
            // the splits round (J1 Phase B): the same profile at same-name fan meetings (a two-way
            // road meeting its own carriageways at a junction, no SPLT record: n7868, n9152 on
            // Beatties Ford) - PSX_CITY_SPLITMEET=0 leaves them as live (no taper at a fan)
            PartSplitsMs = Lap();
            if (SplitsOn && SplitMeetOn)
                foreach (var ms in SameNameMeetings(map, splitAt))
                    BuildSplitNode(map, add, partner, ms, splitNodeSet, refugeEndSet);
            PartMeetingsMs = Lap();
            // SHIFT records (roads pass L4, plan B6 FX3): a run re-anchored at
            // a junction starts where the lanes were and eases back onto its
            // line past it - never a jump across the junction
            if (map.tapr != null)
                foreach (var t in map.tapr)
                {
                    if ((t.flags & 16) == 0 || t.edge < 0 || t.edge >= map.edges.Length) continue;
                    var e = map.edges[t.edge];
                    if (e.a == e.b) continue;
                    // at a MITRED node the join's own eases already draw the
                    // step smoothly (held / crossed above): no second shift
                    if (partner(e, t.end == 0 ? e.a : e.b) >= 0) continue;
                    // J1b: the record was written at L/2 in places: at least the floored length
                    float shL = TaperFloorOn ? Mathf.Max(t.len, FlooredLength(e, Mathf.Abs(t.off))) : t.len;
                    if (TaperFloorOn && shL > t.len + 0.05f) TaperFloorRaised++;
                    PropagateShift(map, add, partner, e, t.end == 0 ? e.a : e.b, t.off, Mathf.Max(0.5f, shL), 0f, 0);
                    ReShifts++;
                }
            if (SplitStraightOn) StraightFlush(map, add);
            for (int i = 0; i < add.Length; i++) if (add[i] != null) map.edges[i].lmEase = add[i].ToArray();
            // (LANES-4, PSX_CITY_SURVEYLANES) the planned pavement edges and lane places, before everything that reads an extent
            if (CityMeshes.SurveyLanesOn) CityMeshes.SurveyLanesFeed(map);
            if (CityMeshes.TracedOn) CityMeshes.OlOwnBuild(map);
            // c7roads round 3 (R1): arm pairs that leave a node on the same side pushed apart (LineModel.Gores.cs)
            BuildGoreSplits(map, partner, splitAt);
            // round J2 (12-07, PSX_CITY_JTHRU): a fan's straight-through pairs lined up at the box (LineModel.Through.cs)
            if (JunctionFix.ThruOn) BuildThroughShifts(map, partner);
            else { ThruPairs = ThruAligned = 0; ThruLog.Clear(); ThruTurnAdd.Clear(); }
            BuildHalvesApart(map, partner);   // (MEDIANS-144, off) the two halves side by side to the stop bar (LineModel.HalvesApart.cs)
        }
        public static int SplitTapers, HeldJoins, CrossedJoins, ReShiftsPlanned;

        // ================================================================
        //  Refuge islands (the medians pass, 2026-11-02)
        // ================================================================
        // The owner on Beatties Ford: "curbs blocking turn lanes", a wide
        // grass island where the real one is a 1.5-2 m planted strip. Where
        // a 5-lane road opens into two carriageways for a short island and
        // closes again, each split node's median taper shifted its
        // carriageway out by the undivided road's half width less its own
        // (5.49 m there) over the whole island: RoomAlong let each taper run
        // to the far node, and two smoothsteps from opposite ends sum to one,
        // so the shift was a constant 5.49 m from end to end - an island of
        // 1.9 + 2 x 5.49 = 12.9 m, the road's outer edges bulging by 5 m.
        // Now the taper of a REFUGE carriageway (its chain reaches another
        // split node of the same road within RefugeMaxM, on a road that is
        // not Barriered, both ends without a lane-count mismatch) is capped
        // at half the chain: the shift fades to nothing at mid-island and
        // the island takes OSM's own width there. An island OSM draws
        // narrower than RefugeMinIslandM keeps that much: the cap is solved
        // so the two ends' shifts add up to the shortfall at mid.

        /// <summary>PSX_CITY_REFUGE=0: today's tapers (the A/B). Not readonly:
        /// the medians gate measures both in one run.</summary>
        public static bool RefugeOn = System.Environment.GetEnvironmentVariable("PSX_CITY_REFUGE") != "0";
        public const float RefugeMaxM = 150f, RefugeMinIslandM = 1.2f, RefugeMismatchM = 1f;
        /// <summary>For the audit: carriageway tapers capped, tapers left as
        /// they were (OSM's island too narrow for the cap to help), pairs.</summary>
        public static int RefugeTapers, RefugeHeld;
        /// <summary>Round 2, for the audit: carriageways drawn by the full
        /// profile, and pairs left on round 1's cap (no room for an island).</summary>
        public static int RefugeProfiled, RefugeFallback, RefugeFlush;
        /// <summary>One carriageway of a refuge island: the split node, the
        /// carriageway edge leaving it into the island, the chain of edges to
        /// the far split node (in travel order away from this node), its
        /// length, the island's width in OSM at mid-chain, and how much wider
        /// than that it is held (round 1's cap). Round 2 (profiled): the
        /// island's frame - the axis (the undivided road's line carried
        /// through, a Hermite curve between the two nodes on their approach
        /// tangents), this carriageway's OUTER side (so: +1 left of the axis
        /// from node to far), the undivided road's outer half width at each
        /// end on that side, the lanes' outward move at mid (4-lane case,
        /// 0 with a centre lane) and its ease length, the island's half width
        /// at mid, the nose set-backs from each end, its taper and tip
        /// radius.</summary>
        public sealed class Refuge
        {
            public int node, far, edge; public int[] chain; public float lc, osmIsland, extra;
            public bool profiled; public int so; public Vector2[] ax; public float[] axS; public float axLen;
            public float uOut1, uOut2, move, moveLen, half, x0s, x0e, ln, rn;
            /// <summary>Why a pair is not drawn by the profile (the audit).</summary>
            public string why;
            /// <summary>Round 4: the undivided road's outer edge at each node
            /// once the common-mode shift is on the undivided roads (o1/o2);
            /// the lanes' reference (the OSM line's place, outward from the
            /// axis) - constant along the island, so every through lane runs
            /// straight - and the outer pavement widening at each node where
            /// the undivided road is wider than the carriageway's lanes reach
            /// (linear between them: a turn lane's space opening, pavement
            /// only); the shifts put on the undivided roads (axis-left, at each
            /// node), their ease lengths asked and given; a real separated
            /// median (not an island); the self-check's verdict.</summary>
            public float o1, o2, r1, r2, w1, w2, uShift1, uShift2, uLen1, uLen2, uRoom1, uRoom2;
            public bool separated; public string check = ""; public long tag;
            /// <summary>Round 5: the list's mode (1 auto, 2 flush), the pair key,
            /// and the undivided edges the common-mode shift was put on (the gate
            /// measures their lines, edges and paths).</summary>
            public byte mode; public long pk; public int[] uEdges = System.Array.Empty<int>();
            /// <summary>The undivided road's outer edge at axis arc u (from the axis, outward).</summary>
            public float OuterTarget(float u) => Mathf.Lerp(o1, o2, axLen > 1e-3f ? Mathf.Clamp01(u / axLen) : 0f);
            /// <summary>Round 4: where the lanes' reference (the shifted OSM
            /// line) runs at axis arc u, outward from the axis: a straight line
            /// between its flush places at the two nodes, plus the 4-lane move.</summary>
            public float LaneRef(float u) => Mathf.Lerp(r1, r2, axLen > 1e-3f ? Mathf.Clamp01(u / axLen) : 0f) + MoveAt(u);
            /// <summary>Round 4: the outer pavement widening at axis arc u.</summary>
            public float OuterWiden(float u) => Mathf.Max(0f, Mathf.Lerp(w1, w2, axLen > 1e-3f ? Mathf.Clamp01(u / axLen) : 0f));
            public void CopyProfile(Refuge o) { half = o.half; x0s = o.x0s; x0e = o.x0e; ln = o.ln; rn = o.rn; move = o.move; moveLen = o.moveLen; r1 = o.r1; r2 = o.r2; w1 = o.w1; w2 = o.w2; profiled = o.profiled; }
            /// <summary>The lanes' outward move at axis arc u (4-lane case).</summary>
            public float MoveAt(float u) => move <= 0f ? 0f : move * Smooth(Mathf.Min(u, axLen - u) / Mathf.Max(1f, moveLen));
            /// <summary>The island's design half width at axis arc u (before
            /// the carriageways' own room limits it).</summary>
            public float NoseHalf(float u)
            {
                float x = Mathf.Min(u - x0s, axLen - u - x0e), h = half;
                if (x <= 0f || h <= 0f) return 0f;
                if (x >= ln) return h;
                float r = Mathf.Min(rn, h);
                // round 5b (load cost): the flank's tangent point once per nose shape
                if (!nfOk || nfH != h || nfLn != ln || nfR != r) { NoseFlank(h, ln, r, out nfArc, out nfT); nfH = h; nfLn = ln; nfR = r; nfOk = true; }
                return NoseHalfAt(x, h, ln, r, nfArc, nfT);
            }
            float nfH, nfLn, nfR; bool nfOk, nfArc; Vector2 nfT;
            /// <summary>Axis arc and lateral (outward +) of a world point.</summary>
            public void Local(Vector2 p, out float u, out float lat)
            {
                AxisClosest(ax, axS, p, out u, out var at, out var left);
                lat = so * Vector2.Dot(p - at, left);
            }
            /// <summary>Round 4 (the self-check runs at load): Local, searching
            /// a few axis pieces about the last answer first (hint: the piece
            /// index, carried by the caller); the whole axis when the best is at
            /// the window's edge. Same answer as Local.</summary>
            public void LocalNear(Vector2 p, ref int hint, out float u, out float lat) { LocalNear(p, ref hint, out u, out lat, out _); }
            public void LocalNear(Vector2 p, ref int hint, out float u, out float lat, out Vector2 left)
            {
                int n = ax.Length - 1, lo = Mathf.Max(1, hint - 3), hi = Mathf.Min(n, hint + 3);
                int k = ClosestPiece(p, lo, hi, out u, out var at, out left);
                if (hint <= 0 || (k == lo && lo > 1) || (k == hi && hi < n)) k = ClosestPiece(p, 1, n, out u, out at, out left);
                hint = k;
                lat = so * Vector2.Dot(p - at, left);
            }
            /// <summary>The last axis piece RefugeNormal found (its search hint).</summary>
            public int hintK;
            int ClosestPiece(Vector2 p, int lo, int hi, out float u, out Vector2 at, out Vector2 left)
            {
                // round 5b (load cost): plain float arithmetic in the scan (the
                // editor's Mono does not inline Vector2's operators); the winner's
                // point, arc and normal are worked out once, after the scan. Not
                // bit-identical to the Vector2 form: where a point is equally near
                // two pieces (at an axis vertex) the tie can fall the other way -
                // the gate's measures moved by a few mm, the decision did not
                float best = float.MaxValue, bt = 0f; int bk = -1;
                float px = p.x, py = p.y;
                var axs = ax;
                for (int k = lo; k <= hi; k++)
                {
                    float ax0 = axs[k - 1].x, ay0 = axs[k - 1].y;
                    float abx = axs[k].x - ax0, aby = axs[k].y - ay0;
                    float l2 = abx * abx + aby * aby;
                    if (l2 < 1e-8f) continue;
                    float t = ((px - ax0) * abx + (py - ay0) * aby) / l2;
                    t = t < 0f ? 0f : t > 1f ? 1f : t;
                    float dx = px - (ax0 + abx * t), dy = py - (ay0 + aby * t);
                    float d = dx * dx + dy * dy;
                    if (d < best) { best = d; bk = k; bt = t; }
                }
                if (bk < 0) { u = 0f; at = ax[0]; left = Vector2.up; return lo; }
                Vector2 a = ax[bk - 1], ab = ax[bk] - a;
                at = a + ab * bt; u = axS[bk - 1] + bt * (axS[bk] - axS[bk - 1]);
                var tn = ab / Mathf.Sqrt(ab.sqrMagnitude); left = new Vector2(-tn.y, tn.x);
                return bk;
            }
        }
        public static readonly List<Refuge> Refuges = new List<Refuge>();
        static long RefugeKey(int node, int edge) => ((long)node << 32) | (uint)edge;

        /// <summary>The taper length that leaves <paramref name="residual"/>
        /// of a <paramref name="shift"/> at mid-chain (Lc/2): Lc/2 for none,
        /// at most Lc (two ends then sum to the full shift everywhere).</summary>
        static float RefugeLen(float lc, float shift, float residual)
        {
            float half = 0.5f * lc;
            if (residual <= 1e-3f || shift <= 1e-3f) return half;
            if (residual >= 0.5f * shift) return lc;
            float lo = half, hi = lc;
            for (int it = 0; it < 24; it++)
            {
                float mid = 0.5f * (lo + hi);
                if (shift * (1f - Smooth(half / mid)) < residual) lo = mid; else hi = mid;
            }
            return 0.5f * (lo + hi);
        }

        /// <summary>Walk a carriageway from a split node along its own road
        /// (same name, one-way the same way, no link; a side street may join)
        /// to the next split node within RefugeMaxM.</summary>
        static bool RefugeChain(CityMap map, Dictionary<int, Split> splitAt, int ei, int node, List<int> chain, out int far, out float len)
        {
            chain.Clear(); far = -1; len = 0f;
            if (ei < 0 || ei >= map.edges.Length) return false;
            var e = map.edges[ei];
            int from = node;
            for (int g = 0; g < 30; g++)
            {
                if (e.a == e.b) return false;
                chain.Add(e.index);
                len += e.length;
                far = e.a == from ? e.b : e.a;
                if (splitAt.ContainsKey(far)) return far != node && len <= RefugeMaxM;
                if (len > RefugeMaxM) return false;
                bool arrives = e.b == far;
                CityMap.Edge next = null; int n = 0;
                foreach (int i in map.nodeEdges[far])
                {
                    if (i == e.index) continue;
                    var o = map.edges[i];
                    if (o.name != e.name || !o.oneway || o.link || o.a == o.b || (o.a == far) != arrives) continue;
                    next = o; n++;
                }
                if (n != 1) return false;
                e = next; from = far;
            }
            return false;
        }

        /// <summary>A point a distance d along a chain from its node.</summary>
        static Vector2 ChainPoint(CityMap map, int[] chain, int node, float d)
        {
            int from = node;
            for (int k = 0; k < chain.Length; k++)
            {
                var e = map.edges[chain[k]];
                bool fwd = e.a == from;
                if (d <= e.length || k == chain.Length - 1)
                {
                    float s = Mathf.Clamp(fwd ? d : e.length - d, 0f, e.length);
                    return e.PointAt(s);
                }
                d -= e.length; from = fwd ? e.b : e.a;
            }
            return map.nodes[node];
        }

        static float DistToEdge(CityMap.Edge e, Vector2 p)
        {
            float best = float.MaxValue;
            for (int k = 1; k < e.pts.Length; k++)
            {
                Vector2 a = e.pts[k - 1], ab = e.pts[k] - a;
                float l2 = ab.sqrMagnitude;
                float u = l2 > 1e-6f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / l2) : 0f;
                best = Mathf.Min(best, Vector2.Distance(p, a + ab * u));
            }
            return best;
        }

        /// <summary>The refuge carriageways, keyed (split node, carriageway
        /// edge at it), both ends of every pair: every split node whose two
        /// carriageway chains reach the same other split node within
        /// RefugeMaxM. Round 2: each pair's two carriageways get the island's
        /// own profile (shift + widen eases, <see cref="BuildRefugePair"/>);
        /// a pair with no room for an island keeps round 1's cap.</summary>
        // ---- round 5: PER-PAIR ALL-OR-NOTHING ------------------------------
        // Four rounds left about a dozen pairs (OSM lane-add tapers inside the
        // island) failing one gate or another while the owner's library and
        // bend pairs were good. Now a pair is drawn by the profile only if it
        // is on the ACCEPTED LIST (LineModel.RefugeList.cs), which the medians
        // gate (CityAudit.RunMedianGates) writes after measuring every pair on
        // the drawn geometry and reverting each that fails any check. A pair
        // not on the list is no refuge at all: its split nodes taper, relay and
        // paint exactly as live does. Each entry carries a fingerprint of the
        // pair's own data (nodes, chains, widths, line-model extents), and the
        // list the city's edge and node counts: a pair whose data changed, or
        // a list from another city export, falls back to live (fail safe), and
        // the gate fails until the list is regenerated. No check runs at load.
        public struct RPlan { public Split sp, s2; public int[] ca, cb; public float la, lb; public byte mode; public long pk; }
        /// <summary>A pair the detection found (accepted or not), for the gate.</summary>
        public struct RefugeCand { public long pk; public uint fp; public int n1, n2, e1, e2, u1, u2; public int[] ca, cb; }
        public static readonly List<RefugeCand> RefugeCandidates = new List<RefugeCand>();
        /// <summary>Editor (the gate's decision runs): pair key -> mode (1 the
        /// profile's own choice, 2 forced flush) in place of the compiled list.
        /// Null: the compiled list.</summary>
        public static Dictionary<long, byte> RefugeOverride;
        public const byte RefugeModeAuto = 1, RefugeModeFlush = 2;
        /// <summary>For the gate: pairs found, drawn from the list, not on it,
        /// on it with a fingerprint that no longer matches; the list made for
        /// another city export (all pairs live); FindRefuges' cost.</summary>
        public static int RefugeFound, RefugeListedN, RefugeUnlisted, RefugeStaleFp; public static bool RefugeListStale; public static float RefugeBuildMs;
        /// <summary>Round 5b: PlanRefuges' cost (detection + fingerprints); the load cost is this plus RefugeBuildMs.</summary>
        public static float RefugePlanMs;
        static CityMap refugeLoggedFor;
        /// <summary>Pairs on the list the builder could not draw (why on pair[0]).</summary>
        public static readonly List<Refuge> RefugeNotDrawn = new List<Refuge>();
        public static long RefugePairKey(int a, int b) => ((long)Mathf.Min(a, b) << 32) | (uint)Mathf.Max(a, b);

        /// <summary>PSX_CITY_REFUGEREAD=0: an island between two halves whose lanes were read from the photographs is dropped, as every listed pair whose data moved.</summary>
        public static readonly bool RefugeReadOn = System.Environment.GetEnvironmentVariable("PSX_CITY_REFUGEREAD") != "0";
        static Dictionary<long, (byte mode, uint fp)> compiledList; static CityMap compiledFor; static int compiledScope;
        static Dictionary<long, (byte mode, uint fp)> CompiledRefugeList(CityMap map)
        {
            // the splits round: an entry carrying scope bits (16 = PSX_CITY_SPLITAXIS=0, 32 = bfr,
            // 64 = all) is drawn only under those scopes; one without any, under every scope
            int bit = SplitScopeBit;
            if (compiledFor == map && compiledList != null && compiledScope == bit) return compiledList;
            compiledFor = map; compiledScope = bit; compiledList = new Dictionary<long, (byte, uint)>();
            RefugeListStale = map.listEdges != RefugeListEdges || map.listNodes != RefugeListNodes;
            if (RefugeListStale) return compiledList;
            for (int i = 0; i + 2 < RefugeListData.Length; i += 3)
            {
                int md = (int)RefugeListData[i + 2];
                if ((md & RefugeScopeMask) != 0 && (md & bit) == 0) continue;
                compiledList[RefugeListData[i]] = ((byte)(md & 3), (uint)RefugeListData[i + 1]);
            }
            return compiledList;
        }
        /// <summary>The compiled list's pairs for a scope bit (the gate's report).</summary>
        public static int CompiledRefugeCount(int bit)
        {
            int n = 0;
            for (int i = 0; i + 2 < RefugeListData.Length; i += 3)
            {
                int md = (int)RefugeListData[i + 2];
                if ((md & RefugeScopeMask) == 0 || (md & bit) != 0) n++;
            }
            return n;
        }

        /// <summary>The pair's own data, hashed (FNV-1a over ids and mm-rounded widths/extents/positions).</summary>
        public static uint RefugeFingerprint(CityMap map, Split sp, Split s2, int[] ca, int[] cb)
        {
            uint h = 2166136261u;
            void I(int v) { unchecked { h = (h ^ (uint)v) * 16777619u; } }
            void F(float v) => I(Mathf.RoundToInt(v * 1000f));
            // Round 5b (WebGL/IL2CPP): only values read from the city file (or
            // one float multiply away from it, which every IEEE platform rounds
            // alike) - never a derived sum (length, lmPlus), whose last bit can
            // differ between the editor's Mono and wasm and flip a mm rounding.
            // The profile index stands for width and shoulders (a fixed table).
            void E(int i)
            {
                var e = map.edges[i];
                I(i); I(e.a); I(e.b); I(e.profile); I(e.cls); I(e.oneway ? 1 : 0); I(e.pts.Length);
                F(e.lmOff);
                foreach (var p in e.pts) { F(p.x); F(p.y); }
            }
            I(sp.node); I(s2.node); F(sp.offA); F(sp.offB); F(s2.offA); F(s2.offB); F(sp.rate); F(s2.rate);
            E(sp.u); E(s2.u); E(sp.a); E(sp.b); E(s2.a); E(s2.b);
            foreach (int i in ca) E(i);
            foreach (int i in cb) E(i);
            return h;
        }

        /// <summary>Every refuge pair the detection finds (RefugeCandidates),
        /// and of them those to draw: on the override, or on the compiled list
        /// with a matching fingerprint.</summary>
        static List<RPlan> PlanRefuges(CityMap map, Dictionary<int, Split> splitAt)
        {
            RefugeCandidates.Clear(); RefugeFound = 0; RefugeListedN = 0; RefugeUnlisted = 0; RefugeStaleFp = 0;
            var plan = new List<RPlan>();
            var list = RefugeOverride == null ? CompiledRefugeList(map) : null;
            var done = new HashSet<long>();
            var ca = new List<int>(8); var cb = new List<int>(8);
            bool Bad(int i) => i < 0 || i >= map.edges.Length || CityMeshes.Barriered(map.edges[i]);
            float Nose(Split s) => map.edges[s.u].width - map.edges[s.a].width - map.edges[s.b].width;
            foreach (var sp in splitAt.Values)
            {
                if (Bad(sp.u) || Bad(sp.a) || Bad(sp.b)) continue;
                if (!RefugeChain(map, splitAt, sp.a, sp.node, ca, out int fa, out float la)) continue;
                if (!RefugeChain(map, splitAt, sp.b, sp.node, cb, out int fb, out float lb)) continue;
                if (fa != fb) continue;
                var s2 = splitAt[fa];
                if (Bad(s2.u) || Bad(s2.a) || Bad(s2.b)) continue;
                if (Nose(sp) < -RefugeMismatchM || Nose(s2) < -RefugeMismatchM) continue;
                long pk = RefugePairKey(sp.node, fa);
                if (!done.Add(pk)) continue;                 // the far end: built with this one
                RefugeFound++;
                var A = ca.ToArray(); var B = cb.ToArray();
                uint fp = RefugeFingerprint(map, sp, s2, A, B);
                RefugeCandidates.Add(new RefugeCand { pk = pk, fp = fp, n1 = sp.node, n2 = fa, e1 = A[0], e2 = B[0], u1 = sp.u, u2 = s2.u, ca = A, cb = B });
                byte mode;
                if (RefugeOverride != null) { if (!RefugeOverride.TryGetValue(pk, out mode)) { RefugeUnlisted++; continue; } }
                else
                {
                    if (!list.TryGetValue(pk, out var en)) { RefugeUnlisted++; continue; }
                    if (en.fp != fp)
                    {
                        // (LANES-144) lanes read from the photographs give a street another width, and the island between its two halves was gone. The pair is the list's; the profile looks for the island's room itself
                        bool read = CityMeshes.SlOtherLanes(sp.u) || CityMeshes.SlOtherLanes(s2.u); foreach (int i in A) read |= CityMeshes.SlOtherLanes(i); foreach (int i in B) read |= CityMeshes.SlOtherLanes(i);
                        if (RefugeCandidates.Count > 0 && refugeLoggedFor != map) Debug.Log($"[city] refuge pair n{sp.node}-n{fa} {map.edges[A[0]].name} ({map.nodes[sp.node].x:0},{map.nodes[sp.node].y:0}): other lanes than on the list{(read ? RefugeReadOn ? ", its island stays" : ", by the photographs" : "")}");
                        if (!read || !RefugeReadOn) { RefugeStaleFp++; continue; }
                    }
                    mode = en.mode;
                }
                RefugeListedN++;
                plan.Add(new RPlan { sp = sp, s2 = s2, ca = A, cb = B, la = la, lb = lb, mode = mode, pk = pk });
            }
            return plan;
        }

        static Dictionary<long, Refuge> FindRefuges(CityMap map, List<Ease>[] add, System.Func<CityMap.Edge, int, int> partner, List<RPlan> plan)
        {
            ClearRefuges();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var res = new Dictionary<long, Refuge>();
            foreach (var pl in plan)
            {
                var sp = pl.sp; var s2 = pl.s2; int fa = s2.node;
                var pair = new Refuge[2];
                for (int c = 0; c < 2; c++)
                {
                    var arr = c == 0 ? pl.ca : pl.cb; var other = c == 0 ? pl.cb : pl.ca;
                    float lc = c == 0 ? pl.la : pl.lb;
                    var p = ChainPoint(map, arr, sp.node, 0.5f * lc);
                    float sep = float.MaxValue;
                    foreach (int oi in other) sep = Mathf.Min(sep, DistToEdge(map.edges[oi], p));
                    float isl = sep - 0.5f * (map.edges[sp.a].width + map.edges[sp.b].width);
                    pair[c] = new Refuge { node = sp.node, far = fa, edge = arr[0], chain = arr, lc = lc, osmIsland = isl,
                                           extra = Mathf.Max(0f, 0.5f * (RefugeMinIslandM - isl)), mode = pl.mode, pk = pl.pk };
                }
                pair[0].tag = pair[1].tag = -(Refuges.Count / 2 + RefugeNotDrawn.Count + 1);
                bool prof = BuildRefugePair(map, add, partner, sp, s2, pair, pl.mode == RefugeModeFlush);
                if (!prof)
                {
                    // round 5: not drawable (or a real separated median, Moores
                    // Chapel's 24 m): no refuge - the split's ordinary tapers
                    if (pair[0].separated) { Separated.Add(pair[0]); Separated.Add(pair[1]); }
                    RefugeNotDrawn.Add(pair[0]); RefugeFallback++;
                    continue;
                }
                RefugeProfiled += 2;
                for (int c = 0; c < 2; c++)
                {
                    var r = pair[c];
                    Refuges.Add(r);
                    res[RefugeKey(sp.node, r.chain[0])] = r;
                    res[RefugeKey(fa, r.chain[r.chain.Length - 1])] = r;
                }
            }
            RefugeBuildMs = (float)clock.Elapsed.TotalMilliseconds;
            // Round 5b: one line at city load, so a published (WebGL) build can be
            // checked in the browser console - every listed pair should draw
            if (RefugeOverride == null && refugeLoggedFor != map)
            {
                refugeLoggedFor = map;
                Debug.Log($"[city] refuge pairs listed {RefugeListedN}/{CompiledRefugeCount(SplitScopeBit)} (PSX_CITY_SPLITAXIS {SplitAxis}; drawn {Refuges.Count / 2}; stale fingerprints {RefugeStaleFp}; list {(RefugeListStale ? "STALE" : "ok")}; plan {RefugePlanMs:0.0} ms + build {RefugeBuildMs:0.0} ms)");
            }
            return res;
        }

        // ---- round 2: the island's own profile ---------------------------
        static readonly Dictionary<int, Refuge> refugeEdge = new Dictionary<int, Refuge>();

        /// <summary>THE SECTION DIRECTION on a refuge carriageway (round 2):
        /// the island axis's normal, not the OSM edge's - OSM's centreline
        /// fans up to 25 degrees off the road there, and a cross-section
        /// square to IT draws every lateral (lane lines, edges, traffic)
        /// compressed by the cosine, so no shift could keep them straight.
        /// left: unit, on the edge's left (its plus side). False: not a
        /// refuge carriageway (the edge's own normal).</summary>
        /// <summary>Are two edges the two carriageways of one profiled refuge island?</summary>
        /// <summary>The profiled refuge island a carriageway edge runs past (round 3: its kerb), or null.</summary>
        public static Refuge RefugeOf(int edge) => refugeEdge.Count > 0 && refugeEdge.TryGetValue(edge, out var r) ? r : null;

        /// <summary>Round 5: is this a split node of a drawn (accepted) refuge pair?</summary>
        public static bool IsRefugeNode(int node) => refugeNodeDir.Count > 0 && refugeNodeDir.ContainsKey(node);

        public static bool SameRefuge(int a, int b) =>
            refugeEdge.Count > 0 && refugeEdge.TryGetValue(a, out var ra) && refugeEdge.TryGetValue(b, out var rb) && ra != rb && ra.node == rb.node && ra.far == rb.far;

        public static bool RefugeNormal(CityMap.Edge e, float s, out Vector2 left)
        {
            left = default;
            if (refugeEdge.Count == 0 || !refugeEdge.TryGetValue(e.index, out var r)) return SplitFrameNormal(e, s, out left);
            Vector2 lf;
            // at its split node exactly the undivided road's end cut (round 3:
            // the 64-piece axis's first chord is a few hundredths off it)
            if (s <= 1e-3f && (e.a == r.node || e.a == r.far) && refugeNodeDir.TryGetValue(e.a, out var dA)) lf = new Vector2(-dA.y, dA.x);
            else if (s >= e.length - 1e-3f && (e.b == r.node || e.b == r.far) && refugeNodeDir.TryGetValue(e.b, out var dB)) lf = new Vector2(-dB.y, dB.x);
            else { int h = r.hintK; r.LocalNear(e.PointAt(s), ref h, out _, out _, out lf); r.hintK = h; }
            var t = e.TangentAt(s);
            left = Vector2.Dot(lf, new Vector2(-t.y, t.x)) >= 0f ? lf : -lf;
            return true;
        }

        // Round 3: ONE SECTION NORMAL at a profiled split node. The two
        // carriageways are cut square to the island's axis; the undivided
        // road's end at that node was still cut on its mitre with one of
        // them (OSM's fanned centreline), so the two cuts parted in a wedge
        // across a carriageway - narrow at the nose, a metre at the kerb
        // (review r2: a tan crack and a kerb gap at every nose). The axis
        // leaves the node along the undivided road's own approach chord, so
        // cutting that road's END square to it too closes the wedge.
        static readonly Dictionary<int, Vector2> refugeNodeDir = new Dictionary<int, Vector2>();
        /// <summary>Round 4 (review r3): the edges the node cut applies to -
        /// the undivided road and the two carriageway ends at each profiled
        /// split node, keyed (node, edge); a side street meeting the node
        /// keeps its own normal.</summary>
        static readonly HashSet<long> refugeNodeEdge = new HashSet<long>();
        /// <summary>Round 4: pairs that are real separated medians (two
        /// carriageways on their own lines), kept for the audit.</summary>
        public static readonly List<Refuge> Separated = new List<Refuge>();
        /// <summary>Round 5b (load cost): FindRefuges' parts, in Stopwatch ticks -
        /// frame (axis, stray walk, common mode), profile samples, profile plan, eases.</summary>
        public static readonly long[] RefugeTicks = new long[4];
        public static string RefugeCostParts()
        {
            double f = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            return $"frame {RefugeTicks[0] * f:0.0} / samples {RefugeTicks[1] * f:0.0} / plan {RefugeTicks[2] * f:0.0} / eases {RefugeTicks[3] * f:0.0} ms";
        }
        static void ClearRefuges()
        {
            System.Array.Clear(RefugeTicks, 0, RefugeTicks.Length);
            Refuges.Clear(); Separated.Clear(); RefugeNotDrawn.Clear(); refugeEdge.Clear(); refugeNodeDir.Clear(); refugeNodeEdge.Clear();
            RefugeTapers = 0; RefugeHeld = 0; RefugeProfiled = 0; RefugeFallback = 0; RefugeFlush = 0; RefugeUShifts = 0;
        }

        /// <summary>THE SECTION NORMAL every consumer uses (round 3): a refuge
        /// carriageway's axis normal; the undivided road's end at a profiled
        /// split node, the axis normal there; false: the edge's own normal
        /// (the caller's usual rule). left: unit, on e's left (+ side).</summary>
        public static bool SectionNormal(CityMap.Edge e, float s, out Vector2 left)
        {
            if (RefugeNormal(e, s, out left)) return true;
            if (BranchEndNormal(e, s, out left)) return true;   // (CROSSING 144) the third road of a split ends on the other two's line
            if (refugeNodeDir.Count == 0 && splitNodeDir.Count == 0) return false;
            Vector2 d;
            bool Dir(int n, out Vector2 v) => refugeNodeDir.TryGetValue(n, out v) || splitNodeDir.TryGetValue(n, out v);
            if (s <= 1e-3f && refugeNodeEdge.Contains(RefugeKey(e.a, e.index)) && Dir(e.a, out d)) { }
            else if (s >= e.length - 1e-3f && refugeNodeEdge.Contains(RefugeKey(e.b, e.index)) && Dir(e.b, out d)) { }
            else return false;
            var t = e.TangentAt(s);
            var lf = new Vector2(-d.y, d.x);
            left = Vector2.Dot(lf, new Vector2(-t.y, t.x)) >= 0f ? lf : -lf;
            return true;
        }

        /// <summary>The section's left normal at s: <see cref="SectionNormal"/>,
        /// else the edge's own tangent's - the shared helper for the Extents
        /// readers that lay a point off the line.</summary>
        public static Vector2 SectionLeft(CityMap.Edge e, float s)
        {
            if (SectionNormal(e, s, out var l)) return l;
            var t = e.TangentAt(s);
            return new Vector2(-t.y, t.x);
        }

        /// <summary>Extents measured along the OSM line's own normal (the
        /// scalar readers: PaveEdgeM, "is q within e's pavement"): on a refuge
        /// carriageway the drawn edge runs along the axis, so its distance
        /// along OSM's normal is the extent over the cosine between them.</summary>
        public static void ExtentsAlongOsm(CityMap.Edge e, float s, out float eMinus, out float ePlus)
        {
            Extents(e, s, out eMinus, out ePlus);
            if ((refugeEdge.Count == 0 && splitFrameEdge.Count == 0) || !RefugeNormal(e, s, out var nL)) return;
            var t = e.TangentAt(s);
            float c = Mathf.Max(0.5f, Vector2.Dot(nL, new Vector2(-t.y, t.x)));
            eMinus /= c; ePlus /= c;
        }

        /// <summary>THE TRAFFIC PATH'S TANGENT on a refuge carriageway (round
        /// 3): the way a point lat off the line, keeping its place in the
        /// shifted band (lat follows ShiftAt), actually moves - the axis
        /// direction plus the shift's slope - not OSM's centreline tangent,
        /// which fans up to 24 degrees off it at a nose (cars crabbed). a->b;
        /// false: not a refuge carriageway.</summary>
        public static bool RefugeTangent(CityMap.Edge e, float s, float lat, out Vector2 tan)
        {
            tan = default;
            if (!refugeEdge.ContainsKey(e.index) && !splitFrameEdge.ContainsKey(e.index)) return false;
            float s0 = Mathf.Max(0f, s - 0.5f), s1 = Mathf.Min(e.length, s + 0.5f);
            if (s1 - s0 < 1e-3f) return false;
            // round 4: the lane band's own move (shift + the joins' relays and
            // tapers on the lanes), not the shift alone
            float sh = LaneCentre(e, s);
            Vector2 P(float x)
            {
                if (!RefugeNormal(e, x, out var n)) { var tx = e.TangentAt(x); n = new Vector2(-tx.y, tx.x); }
                return e.PointAt(x) + n * (lat + LaneCentre(e, x) - sh);
            }
            var d = P(s1) - P(s0);
            if (d.sqrMagnitude < 1e-8f) return false;
            tan = d.normalized;
            if (Vector2.Dot(tan, e.TangentAt(s)) < 0f) tan = -tan;
            return true;
        }

        // The owner, looking at round 1 (2026-11-02): "roads are not made
        // like this". On the real road the through lanes and the outer
        // edges run DEAD STRAIGHT past a refuge island; the island sits in
        // the centre lane's space and tapers to a rounded nose at each end.
        // Round 1 only capped the taper, so the drawn road still followed
        // OSM's fanning centrelines (an S-wobble). Now each carriageway's
        // shift is sampled every RefugeDs along its chain so that its OUTER
        // edge lies on the undivided road's edge line - carried through
        // between the two nodes along an axis on their approach tangents -
        // whatever OSM's line does in between (sh = target - OSM offset). The
        // centre lane's space between the two carriageways is pavement (a
        // WIDEN ease, pavement only) except the island: wI = OSM's island
        // width clamped to RefugeMinIslandM..RefugeMaxIslandM, a rounded
        // nose RefugeTipM in from each node tapering to full width over
        // clamp(Lc/4, 4, 10) m. A 4-lane road (no centre lane) has no room:
        // its lanes move out by what the island needs, eased over at least
        // RefugeMoveMinM so no lane line slopes more than RefugeSlope.
        public const float RefugeDs = 0.25f, RefugeMaxIslandM = 2.4f, RefugeTipM = 0.3f, RefugeMoveMinM = 20f, RefugeMoveMaxM = 1.3f, RefugeSlope = 0.06f, RefugeDesignSlope = 0.05f, RefugeMaxStrayM = 12f;

        /// <summary>A rounded nose's half width at x past its tip: 0 before
        /// it, a kerb arc of radius r at the tip, then a straight flank tangent
        /// to it reaching h at x = ln, h beyond.</summary>
        public static float NoseHalf(float x, float h, float ln, float r)
        {
            if (x <= 0f || h <= 0f) return 0f;
            if (x >= ln) return h;
            r = Mathf.Min(r, h);
            NoseFlank(h, ln, r, out bool arc, out var T);
            return NoseHalfAt(x, h, ln, r, arc, T);
        }

        /// <summary>Round 5b (load cost): NoseHalf's flank tangent point (T),
        /// which depends on the nose only, not on x - worked out once per nose
        /// (Refuge.NoseHalf caches it). arc: the flank is too short for a
        /// tangent (the nose is the arc alone). r is already min(r, h).</summary>
        static void NoseFlank(float h, float ln, float r, out bool arc, out Vector2 T)
        {
            // the flank from (ln, h) tangent to the circle about (r, 0)
            var C = new Vector2(r, 0f); var Q = new Vector2(ln, h);
            var v = Q - C; float D = v.magnitude;
            arc = D <= r + 1e-4f; T = default;
            if (arc) return;
            float a = Mathf.Acos(Mathf.Clamp(r / D, -1f, 1f));
            var vn = v / D;
            T = C + r * new Vector2(vn.x * Mathf.Cos(a) - vn.y * Mathf.Sin(a), vn.x * Mathf.Sin(a) + vn.y * Mathf.Cos(a));
        }

        static float NoseHalfAt(float x, float h, float ln, float r, bool arc, Vector2 T)
        {
            if (arc) return x <= r ? Mathf.Sqrt(Mathf.Max(0f, r * r - (r - x) * (r - x))) : h;
            if (x <= T.x) return Mathf.Sqrt(Mathf.Max(0f, r * r - (r - x) * (r - x)));
            return Mathf.Min(h, T.y + (h - T.y) * (x - T.x) / Mathf.Max(1e-4f, ln - T.x));
        }

        /// <summary>The closest point of a polyline axis to p: its arc u, the
        /// point, and the left normal there.</summary>
        public static void AxisClosest(Vector2[] ax, float[] axS, Vector2 p, out float u, out Vector2 at, out Vector2 left)
        {
            // round 5b (load cost): scalar scan, the winner worked out once (as Refuge.ClosestPiece)
            float best = float.MaxValue, bt = 0f; int bk = -1; u = 0f; at = ax[0]; left = Vector2.up;
            float px = p.x, py = p.y;
            for (int k = 1; k < ax.Length; k++)
            {
                float ax0 = ax[k - 1].x, ay0 = ax[k - 1].y;
                float abx = ax[k].x - ax0, aby = ax[k].y - ay0;
                float l2 = abx * abx + aby * aby;
                if (l2 < 1e-8f) continue;
                float t = ((px - ax0) * abx + (py - ay0) * aby) / l2;
                t = t < 0f ? 0f : t > 1f ? 1f : t;
                float dx = px - (ax0 + abx * t), dy = py - (ay0 + aby * t);
                float d = dx * dx + dy * dy;
                if (d < best) { best = d; bk = k; bt = t; }
            }
            if (bk > 0)
            {
                Vector2 a = ax[bk - 1], ab = ax[bk] - a;
                at = a + ab * bt; u = axS[bk - 1] + bt * (axS[bk] - axS[bk - 1]);
                var tn = ab / Mathf.Sqrt(ab.sqrMagnitude); left = new Vector2(-tn.y, tn.x);
            }
        }

        /// <summary>The chain edge (index k) and its s at distance d along a
        /// chain from its node.</summary>
        static void ChainAt(CityMap map, int[] chain, int node, float d, out int k, out float s)
        {
            int from = node;
            for (k = 0; k < chain.Length; k++)
            {
                var e = map.edges[chain[k]];
                bool fwd = e.a == from;
                if (d <= e.length || k == chain.Length - 1)
                {
                    s = Mathf.Clamp(fwd ? d : e.length - d, 0f, e.length);
                    return;
                }
                d -= e.length; from = fwd ? e.b : e.a;
            }
            k = chain.Length - 1; s = 0f;
        }

        /// <summary>An undivided road's extent on a side (world vector) at its node.</summary>
        static float ExtentToward(CityMap.Edge U, int node, Vector2 side)
        {
            var t = U.a == node ? U.TangentAt(0f) : U.TangentAt(U.length);
            return Vector2.Dot(new Vector2(-t.y, t.x), side) > 0f ? U.lmPlus : U.lmMinus;
        }

        /// <summary>The direction an undivided road runs INTO its node, as a
        /// chord from 10 m out (or half the edge).</summary>
        static Vector2 ChordInto(CityMap map, CityMap.Edge U, int node)
        {
            float d = Mathf.Min(10f, U.length * 0.49f);
            var p = U.PointAt(U.a == node ? d : U.length - d);
            var v = map.nodes[node] - p;
            if (v.sqrMagnitude > 1e-4f) return v.normalized;
            return U.a == node ? -U.TangentAt(0f) : U.TangentAt(U.length);
        }

        /// <summary>Build one refuge pair's profile eases (both carriageways).
        /// False (nothing added): no room for an island - round 1's cap.</summary>
        static void Why(Refuge[] pr, string w) { foreach (var r in pr) r.why = w; }

        static bool BuildRefugePair(CityMap map, List<Ease>[] add, System.Func<CityMap.Edge, int, int> partner, Split sp, Split s2, Refuge[] pr, bool forceFlush)
        {
            long tk0 = System.Diagnostics.Stopwatch.GetTimestamp();
            var U1 = map.edges[sp.u]; var U2 = map.edges[s2.u];
            foreach (var r in pr) foreach (int ei in r.chain) { var e = map.edges[ei]; if (e.lmPlus == 0f && e.lmMinus == 0f) { Why(pr, "no line model"); return false; } }
            if ((U1.lmPlus == 0f && U1.lmMinus == 0f) || (U2.lmPlus == 0f && U2.lmMinus == 0f)) { Why(pr, "no line model (U)"); return false; }
            // THE AXIS: the undivided road's line carried through on both approach tangents
            Vector2 P1 = map.nodes[sp.node], P2 = map.nodes[s2.node];
            Vector2 t1 = ChordInto(map, U1, sp.node), t2 = -ChordInto(map, U2, s2.node);
            // the splits round (J1, risk 4): in scope, the axis leaves on a 30 m chord (the exporter's
            // fillet bends the undivided road's last 6-7 m by ~10 degrees; the 10 m chord followed it)
            List<(int e, int at)> chord1 = null, chord2 = null; float cg1 = 0f, cg2 = 0f;
            // OFF by default (PSX_CITY_REFUGECHORD=1 on): the medians gate's relay census measures the
            // undivided edges in their own (OSM) frame, so the eased last metres read as a 0.11-0.19
            // lateral slope where live reads 0 (live follows the bend) - every Beatties Ford pair failed
            if (RefugeChordOn && SplitsOn && InSplitScope(map, sp.node) && InSplitScope(map, s2.node))
            {
                chord1 = new List<(int e, int at)>(4); chord2 = new List<(int e, int at)>(4);
                var c1 = ChordBack(map, partner, U1, sp.node, SplitChordM, out cg1, chord1);
                var c2 = ChordBack(map, partner, U2, s2.node, SplitChordM, out cg2, chord2);
                if (cg1 >= 8f) t1 = c1;
                if (cg2 >= 8f) t2 = -c2;
            }
            float L = Vector2.Distance(P1, P2);
            if (L < 8f || Vector2.Dot(t1, (P2 - P1) / L) < 0.5f || Vector2.Dot(t2, (P2 - P1) / L) < 0.5f) { Why(pr, "axis: short or turned"); return false; }
            const int NA = 64;
            var ax = new Vector2[NA + 1]; var axS = new float[NA + 1];
            for (int i = 0; i <= NA; i++)
            {
                float t = i / (float)NA, tt = t * t, t3 = tt * t;
                ax[i] = (2f * t3 - 3f * tt + 1f) * P1 + (t3 - 2f * tt + t) * L * t1 + (-2f * t3 + 3f * tt) * P2 + (t3 - tt) * L * t2;
                if (i > 0) axS[i] = axS[i - 1] + Vector2.Distance(ax[i - 1], ax[i]);
            }
            float axLen = axS[NA];
            var left1 = new Vector2(-t1.y, t1.x); var left2 = new Vector2(-t2.y, t2.x);
            for (int c = 0; c < 2; c++) { pr[c].ax = ax; pr[c].axS = axS; pr[c].axLen = axLen; pr[c].so = 1; }
            // each carriageway's outer side: SPLT's offset at the first node (U's frame = the axis's)
            int soA = sp.offA > 0.05f ? 1 : sp.offA < -0.05f ? -1 : 0, soB = sp.offB > 0.05f ? 1 : sp.offB < -0.05f ? -1 : 0;
            int SideOfMid(Refuge r)
            {
                var p = ChainPoint(map, r.chain, r.node, 0.5f * r.lc);
                AxisClosest(ax, axS, p, out _, out var at, out var lf);
                return Vector2.Dot(p - at, lf) >= 0f ? 1 : -1;
            }
            if (soA == 0 || soB == 0 || soA == soB) { soA = SideOfMid(pr[0]); soB = SideOfMid(pr[1]); }
            if (soA == soB) { Why(pr, "sides"); return false; }
            // pr[0] is sp.a's chain (FindRefuges walks sp.a first)
            int[] so = { soA, soB };
            for (int c = 0; c < 2; c++)
            {
                var r = pr[c];
                r.so = so[c];
                // round 4: the undivided road's DRAWN edge at the node (its own eases in)
                r.uOut1 = DrawnToward(add, U1, sp.node, so[c] * left1);
                r.uOut2 = DrawnToward(add, U2, s2.node, so[c] * left2);
            }
            // a chain that strays far from the axis (or onto the wrong side of
            // it) is not a refuge island the axis describes. Round 4: that is a
            // REAL SEPARATED MEDIAN (Moores Chapel's 24 m) - the two
            // carriageways keep their own lines and the split's ordinary
            // tapers, never round 1's cap. Round 5b (load cost): only where the
            // gate decides (RefugeOverride) - a pair drawn from the compiled list
            // with a matching fingerprint passed this walk on the same data when
            // the gate decided it, and the gate fails a list its own (walked)
            // decision differs from
            if (RefugeOverride != null)
            foreach (var r in pr)
            {
                int hint = 0;
                for (float d = 0f; d <= r.lc; d += 1f)
                {
                    ChainAt(map, r.chain, r.node, d, out int k, out float s);
                    r.LocalNear(map.edges[r.chain[k]].PointAt(s), ref hint, out float u, out float q);
                    if (q > RefugeMaxStrayM || q < -3f || u < -1f || u > axLen + 1f)
                    {
                        Why(pr, $"stray: q {q:0.0} m at u {u:0.0} of {axLen:0.0}");
                        if (q > RefugeMaxStrayM) foreach (var rr in pr) rr.separated = true;
                        return false;
                    }
                }
            }
            // ROUND 4, THE COMMON MODE: where the undivided road's edges at the
            // two nodes differ by more than the design slope allows over the
            // island (its pavement sits off its OSM line by a different amount
            // at each end - Harris Road +7.62/-0.30 at one node, +-5.79 at the
            // other), the part both edges share (a sideways move of the whole
            // road) goes onto the undivided roads as a shift eased over a
            // length that keeps it under the design slope; only the half-width
            // change stays on the island (an outer widening, pavement only).
            float A = RefugeDesignSlope * axLen;
            int iL = pr[0].so > 0 ? 0 : 1, iR = 1 - iL;
            // the lanes' flush places' change across the island (each
            // carriageway's own lane adds in: its drawn extents at the ends)
            float LaneDelta(Refuge r)
            {
                var sm = SampleChain(map, add, r, 4f);
                return (r.uOut2 - sm[sm.Count - 1].oE) - (r.uOut1 - sm[0].oE);
            }
            float dL = LaneDelta(pr[iL]), dR = LaneDelta(pr[iR]);
            float D = 0f;
            if (Mathf.Max(Mathf.Abs(dL), Mathf.Abs(dR)) > A)
            {
                float lo = Mathf.Max(-A - dL, dR - A), hi = Mathf.Min(A - dL, dR + A);
                D = lo <= hi ? Mathf.Clamp(0f, lo, hi) : 0.5f * (dR - dL);
            }
            float d1 = 0f, d2 = 0f;
            if (Mathf.Abs(D) > 0.02f)
            {
                float rm1 = RoomAlong(map, partner, U1, sp.node, 1, true), rm2 = RoomAlong(map, partner, U2, s2.node, 1, true);
                float f1 = rm1 + rm2 > 1e-3f ? rm1 / (rm1 + rm2) : 0.5f;
                d1 = -D * f1; d2 = D * (1f - f1);
                float l1 = Mathf.Max(RefugeMoveMinM, 1.5f * Mathf.Abs(d1) / RefugeDesignSlope), l2 = Mathf.Max(RefugeMoveMinM, 1.5f * Mathf.Abs(d2) / RefugeDesignSlope);
                // U's own frame: plus = axis-left where U runs along the axis's direction there
                shiftLog = new List<int>();
                if (Mathf.Abs(d1) > 0.01f) PropagateShift(map, add, partner, U1, sp.node, (U1.b == sp.node ? 1f : -1f) * d1, l1, 0f, 0);
                if (Mathf.Abs(d2) > 0.01f) PropagateShift(map, add, partner, U2, s2.node, (U2.a == s2.node ? 1f : -1f) * d2, l2, 0f, 0);
                var ue = shiftLog.ToArray(); shiftLog = null;
                foreach (var r in pr) { r.uShift1 = d1; r.uShift2 = d2; r.uLen1 = l1; r.uLen2 = l2; r.uRoom1 = rm1; r.uRoom2 = rm2; r.uEdges = ue; }
                RefugeUShifts++;
            }
            foreach (var r in pr) { r.o1 = r.uOut1 + r.so * d1; r.o2 = r.uOut2 + r.so * d2; }
            RefugeTicks[0] += System.Diagnostics.Stopwatch.GetTimestamp() - tk0;
            RefugeProfile(map, add, pr, forceFlush);
            foreach (var r in pr) foreach (int ei in r.chain) refugeEdge[ei] = r;
            refugeNodeDir[sp.node] = t1; refugeNodeDir[s2.node] = -t2;
            if (chord1 != null && cg1 >= 8f) UChordEase(map, add, chord1, sp.node, map.nodes[sp.node], t1, cg1);
            if (chord2 != null && cg2 >= 8f) UChordEase(map, add, chord2, s2.node, map.nodes[s2.node], -t2, cg2);
            refugeNodeEdge.Add(RefugeKey(sp.node, sp.u)); refugeNodeEdge.Add(RefugeKey(s2.node, s2.u));
            foreach (var r in pr) { refugeNodeEdge.Add(RefugeKey(r.node, r.chain[0])); refugeNodeEdge.Add(RefugeKey(r.far, r.chain[r.chain.Length - 1])); }
            return true;
        }
        public static int RefugeUShifts;

        /// <summary>Round 4: an undivided road's DRAWN extent on a side (world
        /// vector) at its node, with the eases built so far.</summary>
        static float DrawnToward(List<Ease>[] add, CityMap.Edge U, int node, Vector2 side)
        {
            float s = U.a == node ? 0f : U.length;
            var keep = U.lmEase; U.lmEase = add[U.index]?.ToArray();
            Ext(U, s, true, out float eM, out float eP);
            U.lmEase = keep;
            var t = U.TangentAt(s);
            return Vector2.Dot(new Vector2(-t.y, t.x), side) > 0f ? eP : eM;
        }

        /// <summary>One sample of a refuge carriageway (round 4): chain
        /// distance, axis arc, the OSM line's lateral (outward), the drawn
        /// extents outward / inward with the joins' own eases (no profile).</summary>
        struct RSmp { public float d, u, q, oE, iE; }

        static List<RSmp> SampleChain(CityMap map, List<Ease>[] add, Refuge r, float step)
        {
            var res = new List<RSmp>(Mathf.CeilToInt(r.lc / step) + 4);
            int from = r.node; float d0 = 0f; int hint = 0;
            foreach (int ei in r.chain)
            {
                var e = map.edges[ei];
                bool fwd = e.a == from;
                var keep = e.lmEase; e.lmEase = PreEases(add, e);
                int se = OuterSign(r, e);
                int n = Mathf.Max(2, Mathf.CeilToInt(e.length / step) + 1);
                float ds = e.length / (n - 1);
                for (int k = 0; k < n; k++)
                {
                    float x = k * ds, s = fwd ? x : e.length - x;
                    r.LocalNear(e.PointAt(s), ref hint, out float u, out float q);
                    Ext(e, s, true, out float eM, out float eP);
                    res.Add(new RSmp { d = d0 + x, u = u, q = q, oE = se > 0 ? eP : eM, iE = se > 0 ? eM : eP });
                }
                e.lmEase = keep;
                d0 += e.length; from = fwd ? e.b : e.a;
            }
            return res;
        }

        /// <summary>The eases on an edge so far, less any refuge profile's (the joins' own) - and with a
        /// tight twin's push (tags from -3000000 down): that push IS the carriageway's own line, the one a
        /// split's profile blends onto.</summary>
        static Ease[] PreEases(List<Ease>[] add, CityMap.Edge e)
        {
            var l = add[e.index];
            if (l == null) return null;
            var o = new List<Ease>(l.Count);
            foreach (var z in l) if (z.tag >= 0 || z.prof == null || z.tag <= -3000000) o.Add(z);
            return o.Count > 0 ? o.ToArray() : null;
        }

        /// <summary>+1 when the edge's left (its plus side) is the carriageway's outer side.</summary>
        static int OuterSign(Refuge r, CityMap.Edge e)
        {
            var pm = e.PointAt(0.5f * e.length); var tm = e.TangentAt(0.5f * e.length);
            AxisClosest(r.ax, r.axS, pm, out _, out _, out var lfm);
            return Vector2.Dot(new Vector2(-tm.y, tm.x), r.so * lfm) >= 0f ? 1 : -1;
        }

        /// <summary>Round 4: a pair's profile from its frame (axis, sides,
        /// node targets o1/o2): the lanes' straight reference, the island's
        /// size and noses, and the eases (tagged with the pair). forceFlush:
        /// the self-check's fallback - straight, a flush painted median.
        /// Always draws (never round 1's cap).</summary>
        static void RefugeProfile(CityMap map, List<Ease>[] add, Refuge[] pr, bool forceFlush)
        {
            long tk = System.Diagnostics.Stopwatch.GetTimestamp();
            float axLen = pr[0].axLen;
            var smp = new List<RSmp>[2];
            for (int c = 0; c < 2; c++)
            {
                var r = pr[c];
                smp[c] = SampleChain(map, add, r, 0.5f);
                var a = smp[c][0]; var b = smp[c][smp[c].Count - 1];
                // THE LANES' REFERENCE: a straight line between the places that
                // put the carriageway flush with the undivided road at each
                // node (its own lane adds in: the drawn extents). Where that
                // would slope more than the design allows, the lanes move only
                // that much and the wider end's rest is an outer widening
                // (pavement only, linear) - a turn lane's space opening.
                float R1 = r.o1 - a.oE, R2 = r.o2 - b.oE, dR = R2 - R1, lim = 0.045f * axLen;
                r.w1 = r.w2 = 0f; r.r1 = R1; r.r2 = R2;
                if (Mathf.Abs(dR) > 0.055f * axLen)
                {
                    if (dR > 0f) { r.r2 = R1 + lim; r.w2 = R2 - r.r2; }
                    else { r.r1 = R2 + lim; r.w1 = R1 - r.r1; }
                }
                r.move = 0f; r.moveLen = 0f;
            }
            { long t2 = System.Diagnostics.Stopwatch.GetTimestamp(); RefugeTicks[1] += t2 - tk; tk = t2; }
            float wI = Mathf.Clamp(0.5f * (pr[0].osmIsland + pr[1].osmIsland), RefugeMinIslandM, RefugeMaxIslandM);
            float half = 0.5f * wI;
            // round 5 (load cost): the samples sorted by axis arc, for the
            // range and nearest queries below (binary search, not a full scan)
            var su = new float[2][]; var si = new float[2][];
            for (int c = 0; c < 2; c++)
            {
                var l = new List<RSmp>(smp[c]);
                l.Sort((x, y) => x.u.CompareTo(y.u));
                su[c] = new float[l.Count]; si[c] = new float[l.Count];
                for (int i = 0; i < l.Count; i++) { su[c][i] = l[i].u; si[c][i] = l[i].iE; }
            }
            int Lower(float[] a, float v) { int lo = 0, hi = a.Length; while (lo < hi) { int m = (lo + hi) >> 1; if (a[m] < v) lo = m + 1; else hi = m; } return lo; }
            // the least room each carriageway leaves along the island's middle
            // (its inner edge from the axis with the lanes on their reference)
            float MinGap(int c, float uLo, float uHi)
            {
                var r = pr[c]; float g = float.MaxValue;
                var U = su[c]; var I = si[c];
                for (int i = Lower(U, uLo); i < U.Length && U[i] <= uHi; i++) g = Mathf.Min(g, r.LaneRef(U[i]) - I[i]);
                return g;
            }
            float lnG = Mathf.Clamp(0.25f * axLen, 4f, 10f);
            float uLoG = Mathf.Min(0.5f * axLen, RefugeTipM + lnG), uHiG = Mathf.Max(0.5f * axLen, axLen - RefugeTipM - lnG);
            // a carriageway's inner edge (outward from the axis) at axis arc u:
            // a flush median only needs the two not to overlap
            float GapAtU(int c, float u)
            {
                var r = pr[c]; var U = su[c];
                int k = Mathf.Min(Lower(U, u), U.Length - 1);
                if (k > 0 && Mathf.Abs(U[k - 1] - u) <= Mathf.Abs(U[k] - u)) k--;
                return r.LaneRef(u) - si[c][k];
            }
            float Overlap()
            {
                float o = 0f;
                for (float u = uLoG; u <= uHiG; u += 0.5f) o = Mathf.Max(o, -(GapAtU(0, u) + GapAtU(1, u)));
                return o;
            }
            void Moves(float want, float shared = -1f)
            {
                for (int c = 0; c < 2; c++)
                {
                    var r = pr[c];
                    r.move = 0f; r.moveLen = 0f;
                    float g = MinGap(c, uLoG, uHiG);
                    float need = shared >= 0f ? shared : want - g;
                    if (need <= 0.02f) continue;
                    // the outer widening already slopes the edge line: the
                    // lanes' move takes what is left of RefugeSlope (less a margin)
                    float ds = 0.045f - Mathf.Abs(r.w2 - r.w1) / Mathf.Max(1f, axLen);
                    if (ds < 0.015f) continue;
                    ds = Mathf.Min(ds, RefugeDesignSlope);
                    // 4-LANE: no centre lane - the lanes move out, gently, over RefugeMoveMinM or more
                    float mlen = Mathf.Min(0.5f * axLen, Mathf.Max(RefugeMoveMinM, 1.5f * need / ds));
                    if (mlen < RefugeMoveMinM) continue;
                    r.moveLen = mlen;
                    r.move = Mathf.Min(need, Mathf.Min(RefugeMoveMaxM, ds * mlen / 1.5f));
                }
            }
            bool flush = forceFlush;
            float x0s = RefugeTipM, x0e = RefugeTipM, ln = lnG;
            if (!flush)
            {
                Moves(half);
                // where the lanes have finished moving out (4-lane) - the noses taper inside that
                float mL = Mathf.Max(pr[0].moveLen, pr[1].moveLen);
                float lo2 = Mathf.Min(0.5f * axLen, Mathf.Max(uLoG, mL)), hi2 = Mathf.Max(0.5f * axLen, axLen - Mathf.Max(axLen - uHiG, mL));
                for (int c = 0; c < 2; c++) half = Mathf.Min(half, MinGap(c, lo2, hi2));
                if (half < 0.5f * RefugeMinIslandM - 0.15f) flush = true;
            }
            if (!flush)
            {
                // the nose set-backs: RefugeTipM, or (4-lane) where both
                // carriageways have moved out far enough for the tip
                float SetBack(bool fromStart)
                {
                    if (pr[0].move <= 0f && pr[1].move <= 0f) return RefugeTipM;
                    for (float u = 0f; u < 0.5f * axLen; u += 0.25f)
                    {
                        float uu = fromStart ? u : axLen - u, room = float.MaxValue;
                        for (int c = 0; c < 2; c++) room = Mathf.Min(room, MinGap(c, uu - 0.3f, uu + 0.3f));
                        if (room >= 0.6f * half) return Mathf.Max(RefugeTipM, u);
                    }
                    return 0.5f * axLen;
                }
                x0s = SetBack(true); x0e = SetBack(false);
                // the splits round (PSX_CITY_NOSE): where a bay opens at the
                // island's end (LaSalle St's at n10238), the tip stands 0.6 m
                // off the bay's start (Iowa DM 6A-11), no hatch across its entry
                if (BayOpensAt(pr[0].node)) x0s = Mathf.Max(x0s, BayOpenTipM);
                if (BayOpensAt(pr[0].far)) x0e = Mathf.Max(x0e, BayOpenTipM);
                ln = Mathf.Min(lnG, Mathf.Max(1.5f, 0.5f * (axLen - 1f - x0s - x0e)));
                // ROUND 4 (n12028): both noses must reach the full width before
                // mid with some island between them - else the flanks meet in a
                // diamond narrower than designed at mid: flush, straight
                if (x0s + ln > 0.5f * axLen - 0.5f || x0e + ln > 0.5f * axLen - 0.5f) flush = true;
            }
            if (!flush)
            {
                // the island never wider than the room either carriageway
                // leaves anywhere past its noses (so never narrowing toward mid)
                float uLo = Mathf.Min(0.5f * axLen, x0s + ln), uHi = Mathf.Max(0.5f * axLen, axLen - x0e - ln);
                for (int c = 0; c < 2; c++) half = Mathf.Min(half, MinGap(c, uLo, uHi));
                if (half < 0.5f * RefugeMinIslandM - 0.15f) flush = true;
            }
            if (flush)
            {
                // NO ROOM FOR A KERBED ISLAND: straight carriageways and a flush
                // painted median (the two pavements meet on the axis). Lanes
                // that would overlap past the axis move out (gently) to meet there.
                // round 4: the inner edges meet wherever they do (a turn lane
                // may cross the axis where the other carriageway leaves room);
                // only a true overlap moves the lanes
                half = 0f; Moves(0f, 0f);
                float ov = Overlap();
                if (ov > 0.02f) Moves(0f, 0.5f * ov);
                x0s = x0e = RefugeTipM; ln = lnG;
                RefugeFlush += 2;
            }
            float rn = Mathf.Min(CityMeshes.MedianNoseR, 0.5f * half);
            foreach (var r in pr) { r.half = half; r.x0s = x0s; r.x0e = x0e; r.ln = ln; r.rn = rn; r.profiled = true; }
            { long t2 = System.Diagnostics.Stopwatch.GetTimestamp(); RefugeTicks[2] += t2 - tk; tk = t2; }
            // THE EASES, edge by edge: the shift (edge frame), the inner
            // widening (the centre lane's space to the island) and the outer
            // widening (the wider end's extra), sampled every RefugeDs
            for (int c = 0; c < 2; c++)
            {
                var r = pr[c];
                int from = r.node; float d0 = 0f; int hint = 0;
                foreach (int ei in r.chain)
                {
                    var e = map.edges[ei];
                    bool fwd = e.a == from;
                    int se = OuterSign(r, e);
                    var keep = e.lmEase; e.lmEase = PreEases(add, e);
                    int n = Mathf.Max(2, Mathf.CeilToInt(e.length / RefugeDs) + 1);
                    float ds = e.length / (n - 1);
                    var sh = new float[n]; var wd = new float[n]; var wo = new float[n]; float woMax = 0f;
                    for (int k = 0; k < n; k++)
                    {
                        float x = k * ds, s = fwd ? x : e.length - x;
                        r.LocalNear(e.PointAt(s), ref hint, out float u, out float q);
                        Ext(e, s, true, out float eM, out float eP);
                        float iE = se > 0 ? eM : eP, R = r.LaneRef(u);
                        sh[k] = se * (R - q);
                        // flush: the pavement reaches the axis, or the other
                        // carriageway's inner edge where that crosses it
                        float to = half > 0f ? r.NoseHalf(u) : Mathf.Max(0f, -GapAtU(1 - c, u));
                        wd[k] = Mathf.Max(0f, R - iE - to);
                        wo[k] = r.OuterWiden(u); woMax = Mathf.Max(woMax, wo[k]);
                    }
                    e.lmEase = keep;
                    var list = add[e.index] ??= new List<Ease>(3);
                    list.Add(new Ease { shift = true, fromA = fwd, dw = 1f, len = d0 + e.length + 1f, d0 = d0, prof = sh, profD0 = d0, profDs = ds, tag = r.tag });
                    list.Add(new Ease { widen = true, side = (sbyte)(-se), fromA = fwd, dw = 1f, len = d0 + e.length + 1f, d0 = d0, prof = wd, profD0 = d0, profDs = ds, tag = r.tag });
                    if (woMax > 0.005f)
                        list.Add(new Ease { widen = true, side = (sbyte)se, fromA = fwd, dw = 1f, len = d0 + e.length + 1f, d0 = d0, prof = wo, profD0 = d0, profDs = ds, tag = r.tag });
                    d0 += e.length; from = fwd ? e.b : e.a;
                }
            }
            RefugeTicks[3] += System.Diagnostics.Stopwatch.GetTimestamp() - tk;
        }

        /// <summary>A profile ease's sections: wherever the sampled value
        /// departs from the chord since the last section by over 1 cm (or
        /// every 4 m), so the nose's arc and the shift are not faceted.</summary>
        static void ProfSamples(CityMap.Edge e, in Ease z, float sMin, float sMax, List<float> into)
        {
            var p = z.prof; int n = p.Length;
            int j = 0;
            for (int i = 2; i < n; i++)
            {
                // (LANES-4) a planned edge runs straight for tens of metres: a section where it bends, not every 4 m
                bool cut = (i - j) * z.profDs > (z.tag <= CityMeshes.SlTag ? 60f : 4f);
                for (int m = j + 1; m < i && !cut; m++)
                {
                    float f = (m - j) / (float)(i - j);
                    if (Mathf.Abs(p[m] - (p[j] + (p[i] - p[j]) * f)) > 0.01f) cut = true;
                }
                if (!cut) continue;
                j = i - 1;
                float x = j * z.profDs, sv = z.fromA ? x : e.length - x;
                if (sv > sMin + 0.05f && sv < sMax - 0.05f) into.Add(sv);
            }
        }

        /// <summary>Roads pass L4, for the audit: joins widened on both sides
        /// by two records (Q4), relays (lines moved between two layouts of one
        /// width), of them shorter than the MUTCD length (no room), and SHIFT
        /// records drawn.</summary>
        public static int TwoSidedJoins, RelayJoins, RelayShort, ReShifts;

        /// <summary>Does the wide arm carry a record on each side at this node (Q4)?</summary>
        static bool TwoSided(CityMap.Edge w, int node)
        {
            if (taprAt == null) return false;
            int end = w.a == node ? 0 : 1;
            return taprAt.ContainsKey(TaprKey(w.index, end, 0)) && taprAt.ContainsKey(TaprKey(w.index, end, 1));
        }

        // ================================================================
        //  The relay (roads pass L4): one width, two line sets
        // ================================================================

        /// <summary>Two two-way arms of one width meeting mitred whose lines
        /// do not meet: a 2+1 split against a 1+2, a double yellow against a
        /// TWLTL. L2 drew each edge's own split, and at 681 such joins the
        /// centre line jumped a lane.</summary>
        static bool NeedsRelay(CityMap.Edge E, CityMap.Edge O, int n)
        {
            if (E.oneway || O.oneway || E.a == E.b || O.a == O.b) return false;
            bool eIn = E.b == n, oOut = O.a == n;
            float eP = eIn ? E.lmPlus : E.lmMinus, eM = eIn ? E.lmMinus : E.lmPlus;
            float oP = oOut ? O.lmPlus : O.lmMinus, oM = oOut ? O.lmMinus : O.lmPlus;
            if (Mathf.Abs(eP - oP) > 0.02f || Mathf.Abs(eM - oM) > 0.02f) return false;
            var lE = LayoutOf(E); var lO = LayoutOf(O);
            if (lE.m.Length == 0 || lO.m.Length == 0 || Mathf.Abs(lE.W - lO.W) > 0.02f) return false;
            // O's lines in E's frame (E's a->b): flipped when the two run opposite ways
            var oL = (E.a == n) == (O.a == n) ? Flipped(lO) : lO;
            if (lE.m.Length != oL.m.Length) return true;
            for (int k = 0; k < lE.m.Length; k++)
                if (Mathf.Abs(lE.m[k] - oL.m[k]) > 0.02f) return true;
            return false;
        }

        /// <summary>(LANES-4) The relays laid, for the lane plan's builder (edge, at its A end) -> length; null unless asked for
        /// (CityMeshes.SurveyLanesFeed, PSX_SL_RELAYS).</summary>
        internal static Dictionary<(int e, bool atA), float> RelayList;

        /// <summary>The relay at one join: each arm's lines ease to the middle
        /// of the two layouts (weighted by the two shares) over its share of
        /// the MUTCD length - the merging taper where a lane line ends (a
        /// direction loses a lane), the shifting taper (half) where lines only
        /// move - centred on the node, the share an arm has no room for given
        /// to the other. A line with no partner on the other side ends where
        /// its arm's share reaches full width.</summary>
        static void Relay(CityMap map, List<Ease>[] add, CityMap.Edge E, CityMap.Edge O, int n, HashSet<int> relayNode)
        {
            var lE = LayoutOf(E); var lO = LayoutOf(O);
            bool same = (E.a == n) != (O.a == n);              // one arrives, one leaves: one a->b frame
            var oInE = same ? lO : Flipped(lO);
            // the road-lines round (PSX_CITY_ROADLINES): the centre lane changes hands. Against a two-way
            // left-turn lane no line moves; between two opposing bays only the double yellow crosses the
            // centre lane, over the bay taper (no through lane follows it)
            // (LANES-9) on a planned road always: Matthews-Mint Hill e19193's left-turn line swung a lane sideways to nothing
            // where the two-way lane begins (the photograph: it runs straight on)
            bool handOver = (RoadLinesOn || E.plan != null || O.plan != null) && CentreHandOver(E, O, lE, oInE, same);
            if (handOver && (E.lsCentre == 2 || O.lsCentre == 2)) { RelayHandOvers++; return; }
            var pE = RelayPairs(lE, oInE);                      // E line k -> O's m (E frame), or NaN
            var eInO = same ? lE : Flipped(lE);
            var pO = RelayPairs(lO, eInO);
            float move = 0f; bool ends = false;
            for (int k = 0; k < pE.Length; k++) { if (float.IsNaN(pE[k])) ends |= lE.kind[k] == KWhiteDash; else move = Mathf.Max(move, Mathf.Abs(pE[k] - lE.m[k])); }
            for (int k = 0; k < pO.Length; k++) if (float.IsNaN(pO[k])) ends |= lO.kind[k] == KWhiteDash;
            if (move < 0.005f && !ends) return;
            float mph = Mathf.Max(SpeedMph(E), SpeedMph(O));
            float rate = Mathf.Max(10f, mph <= 40f ? mph * mph / 60f : mph);
            // J1b: the shifting taper's L/2 only to 35 mph; full L from 40 (and the smoothstep's Rmin)
            // (LANES-4) on a planned road the whole L: the road's own move onto the surveyed pavement comes on top of the relay's
            float half = TaperFloorOn && mph > 37.5f || E.plan != null || O.plan != null ? 1f : 0.5f;
            float L = Mathf.Max(Mathf.Max(FloorOf(E), FloorOf(O)), Mathf.Max(move, ends ? RoadProfiles.LaneM : 0f) * rate * (ends ? 1f : half));
            if (TaperFloorOn && !ends) L = Mathf.Max(L, Mathf.Sqrt(6f * move * RminAt(mph)));
            if (handOver) L = Mathf.Max(BayCrossMinM, move * BayTaperRate(mph));
            // Round 4 (review r3 #5): an arm whose far end is a carriageway
            // split's nose keeps the nose approach (RelayNoseKeepM) clear of the
            // relay - at n10229 a 46 m relay from the junction behind left the
            // left-turn bay's line only the last 5 m, a lone hatch bar
            float Room(CityMap.Edge x, bool keepNose)
            {
                int far = x.a == n ? x.b : x.a;
                float r = x.length * (relayNode.Contains(far) ? 0.45f : 0.9f);
                if (keepNose && relayNoses != null && relayNoses.Contains(far)) r = Mathf.Min(r, Mathf.Max(0.25f * x.length, x.length - RelayNoseKeepM));
                return r;
            }
            float rE = Room(E, true), rO = Room(O, true);
            float lenE = Mathf.Min(rE, Mathf.Max(0.5f * L, L - rO)), lenO = Mathf.Min(rO, L - lenE);
            // Round 5 (review r4 #9): the nose clearance may only move the relay
            // onto the other arm, never shorten it - where it would, the relay
            // is laid exactly as live (the relay census: Beatties Ford e8621's
            // yellow line went 0.099 -> 0.179 when the clearance squeezed it)
            {
                float rE0 = Room(E, false), rO0 = Room(O, false);
                float lenE0 = Mathf.Min(rE0, Mathf.Max(0.5f * L, L - rO0)), lenO0 = Mathf.Min(rO0, L - lenE0);
                if (lenE0 < 0.5f) lenE0 = 0f;
                if (lenO0 < 0.5f) lenO0 = 0f;
                float a = (lenE < 0.5f ? 0f : lenE) + (lenO < 0.5f ? 0f : lenO);
                if (a < lenE0 + lenO0 - 0.01f) { lenE = lenE0; lenO = lenO0; RelayNoseLive++; }
            }
            // (LANES-7) where a photograph shows how soon a road has its lanes, the relay is no longer than that on it (Steele Creek e7651: full
            // 12 m past the joint, drawn over 62 m of its 69); never steeper than 1 in 8 in all, the rest on the other arm
            {
                bool kE = CityMeshes.SurveyOpenM(E.index, E.a == n, out float mE), kO = CityMeshes.SurveyOpenM(O.index, O.a == n, out float mO);
                if (kE || kO)
                {
                    float least = Mathf.Max(BayCrossMinM, 8f * move);
                    if (kE) lenE = Mathf.Min(lenE, Mathf.Max(6f, mE));
                    if (kO) lenO = Mathf.Min(lenO, Mathf.Max(6f, mO));
                    if (!kE) lenE = Mathf.Max(lenE, Mathf.Min(rE, least - lenO));
                    if (!kO) lenO = Mathf.Max(lenO, Mathf.Min(rO, least - lenE));
                    if (lenE + lenO < least) lenE = Mathf.Min(rE, least - lenO);
                    if (lenE + lenO < least) lenO = Mathf.Min(rO, least - lenE);
                }
            }
            // a share under half a metre is no taper: the other arm takes it all
            if (lenE < 0.5f) lenE = 0f;
            if (lenO < 0.5f) lenO = 0f;
            if (lenE + lenO < 0.5f) return;
            if (lenE + lenO < L - 0.5f) RelayShort++;
            RelayJoins++;
            if (handOver) RelayBayCross++;
            float fE = lenE + lenO > 1e-3f ? lenE / (lenE + lenO) : 0.5f;
            if (RelayList != null) { RelayList[(E.index, E.a == n)] = lenE; RelayList[(O.index, O.a == n)] = lenO; }
            AddRelay(add, E, n, lE, pE, fE, lenE);
            AddRelay(add, O, n, lO, pO, 1f - fE, lenO);
        }

        // ================================================================
        //  THE CENTRE LANE CHANGES HANDS (the road-lines round, 2026-11-17)
        // ================================================================
        // 788 joins city-wide relay between two line sets of one profile; at 428 of them (and at the
        // untagged ones on the odd, centre-turn-lane profiles) the only thing that differs is WHOSE the
        // centre lane is: one direction's left bay, the other's, or a two-way left-turn lane (East 7th
        // Street, Gleneagles Road, Beam Road...: 3 + 2 / 2 + 3, 2 + 1 / 1 + 2 piece after piece). Every
        // line of the two layouts is in the same place - the lane's two boundaries only change kind (the
        // double yellow is on its far side, a white bay line on its near side) - but the relay paired
        // yellow with yellow and carried the double yellow diagonally ACROSS the centre lane and back at
        // the next piece: the owner's S, 214 times. A real centre lane's boundaries never move: where a
        // bay begins the two-way lane's broken yellow ends and a white line starts in its place. So:
        // where the two layouts' lines all sit within 0.3 m of a line of the other, and each direction's
        // THROUGH lanes are the same on both pieces (an inner turn-only lane, the centre lane of an odd
        // profile, or a TWLTL is not a through lane), the join is a HAND-OVER:
        //   - a two-way left-turn lane against a bay: no relay at all; each piece draws its own lines to
        //     the join (the far pair becomes the double yellow where it is, the near pair ends, the bay's
        //     line starts);
        //   - one direction's bay against the other's (back-to-back bays): the double yellow does cross
        //     the centre lane - the real reverse taper - but over the BAY taper (8:1 to 30 mph, 15:1 from
        //     50: no through lane follows it), not the merging taper W S that swept it along whole pieces;
        //     the bay lines end at the taper's ends and the through lanes' lines stay where they are.
        // A bay too short to hold its tapers and 30 m of storage between two such joins is drawn as a
        // two-way left-turn lane (LineModel.ApplyCentreRuns, at load). A join where a through lane really
        // ends keeps its relay (and its taper length).
        public static int RelayHandOvers, RelayBayCross;
        public const float BayStorageM = 30f, BayCrossMinM = 12f;
        public static float BayTaperRate(float mph) => Mathf.Lerp(8f, 15f, Mathf.InverseLerp(30f, 50f, mph));
        static void ThruOf(CityMap.Edge e, out int tf, out int tb)
        {
            CityMeshes.TurnOnly(e, out int fw, out int bw, out int nF, out int nB, out _);
            tf = nF - ((fw & 1) != 0 && nF >= 2 ? 1 : 0);
            tb = nB - ((bw & 1) != 0 && nB >= 2 ? 1 : 0);
            // an odd profile's middle lane IS the centre lane (RoadProfiles.IndexFor): on an uneven split
            // with a double yellow the larger direction's extra lane is that lane, tagged as a bay or not
            if (e.lsCentre == 1 && RoadProfiles.All[e.profile].turnLane && nF != nB)
            {
                int k = (RoadProfiles.All[e.profile].lanes - 1) / 2;
                if (nF == k + 1 && nB == k) tf = Mathf.Min(tf, k);
                else if (nB == k + 1 && nF == k) tb = Mathf.Min(tb, k);
            }
        }
        // ================================================================
        //  AN OUTER TURN LANE ENDS (the road-lines round, 2026-11-17)
        // ================================================================
        // Two two-way pieces one lane apart in width, both centred on the mapped line, where the wide piece's extra
        // lane is ONE direction's OUTER turn-only lane (a right-turn lane) and every other lane - through lanes and
        // the centre lane - is on both: on the street the right-turn lane ends at its corner and nothing else moves.
        // The pavement narrows on THAT direction's outer side only. The old rule ("the smaller step is held") had
        // equal steps here (half a lane each side) and always held the travel-right edge: half of these joins eased
        // the wrong side, and the opposing through lanes shifted half a lane (North Tryon Street at Dorton Street,
        // behind the owner's pose). outerT = the side (travel frame, +1 left) that eases.
        public static int OuterLaneEnds;
        /// <summary>(LANES-9) A one-way carriageway of the lane plan gains or loses lanes: which side stands is told by what the lanes ARE.
        /// A right-turn lane that goes (The Plaza e3210 -> e3211, left | through | right -> left | through) or opens (Monroe Road e8975 ->
        /// e10805) is the right-hand one; by the smaller step, a tie on a centred road, it was always the left-hand one, and the left-turn
        /// lane's place was taken by the through lane. heldT: the side that stands in the travel frame (+1 left).</summary>
        public static int SurveyLaneSides;
        static bool SurveyLaneSide(CityMap.Edge W, CityMap.Edge N, bool wForward, bool nForward, out int heldT)
        {
            heldT = 0;
            if (W.oneway && N.oneway && wForward == nForward && CityMeshes.SurveyLanesOn && CityMeshes.SlStands.TryGetValue(W.index, out int stands)) { heldT = stands * (wForward ? 1 : -1); return true; }   // (LANES 145) seen in the photograph
            if (W.plan == null && N.plan == null || W.oneway != N.oneway || !W.hasLset || !N.hasLset || (W.lsFlags & 1) == 0 || (N.lsFlags & 1) == 0) return false;
            if (!W.oneway)
            {
                // a two-way road where ONE direction gains or loses a lane: the other direction's lanes and the yellow line stand (South Tryon
                // Street e2203: the double yellow swung a whole lane over 25 m where the photograph has it straight)
                if (W.lsCentre != N.lsCentre) return false;
                int f = W.lsNF - (wForward == nForward ? N.lsNF : N.lsNB), g = W.lsNB - (wForward == nForward ? N.lsNB : N.lsNF);
                if (f > 0 == g > 0 || f < 0 || g < 0) return false;
                heldT = (f > 0 ? 1 : -1) * (wForward ? 1 : -1);
                return true;
            }
            if (wForward != nForward) return false;
            CityMeshes.TurnOnly(W, out int wb, out _, out int nW, out _, out _); CityMeshes.TurnOnly(N, out int nb, out _, out int nN, out _, out _);
            if (nW <= nN || nN < 1 || (wb == 0 && nb == 0)) return false;
            // 0 through, 1 left-turn only, 2 right-turn only (lane 0 is the left-hand one, seen in the direction of travel)
            int Kind(int bits, int n, int i) { if ((bits >> i & 1) == 0) return 0; int l = 0; while (l < n && (bits >> l & 1) != 0) l++; return i < l && (l < n || i * 2 < n) ? 1 : 2; }
            int left = 0, right = 0;
            for (int i = 0; i < nN; i++) { int k = Kind(nb, nN, i); if (Kind(wb, nW, i) == k) left++; if (Kind(wb, nW, nW - nN + i) == k) right++; }
            if (left == right) return false;
            heldT = (left > right ? 1 : -1) * (wForward ? 1 : -1);
            return true;
        }
        /// <summary>The last load's BuildEases time (ms): the line model's cost, logged by CityMeshes.</summary>
        public static float BuildEasesMs;
        /// <summary>Its parts (ms): the joins (tapers, relays), the refuge pairs, the tight twins, the split nodes, the
        /// same-name meetings (the rest = BuildEasesMs less these).</summary>
        public static float PartJoinsMs, PartRefugesMs, PartTwinsMs, PartSplitsMs, PartMeetingsMs;
        static bool OuterTurnLaneEnds(CityMap.Edge W, CityMap.Edge N, bool wForward, bool nForward, float dW, out int outerT)
        {
            outerT = 0;
            if (W.oneway || N.oneway || !W.hasLset || !N.hasLset || (W.lsFlags & 1) == 0 || (N.lsFlags & 1) == 0) return false;
            if (Mathf.Abs(dW - RoadProfiles.LaneM) > 0.35f) return false;
            CityMeshes.TurnOnly(W, out int wf, out int wb, out int wnF, out int wnB, out _);
            CityMeshes.TurnOnly(N, out int nf, out int nb, out int nnF, out int nnB, out _);
            // per direction in the TRAVEL frame: 0 = with travel (its outer side is travel-right), 1 = against
            int[] wn = { wForward ? wnF : wnB, wForward ? wnB : wnF }, wbits = { wForward ? wf : wb, wForward ? wb : wf };
            int[] nn = { nForward ? nnF : nnB, nForward ? nnB : nnF }, nbits = { nForward ? nf : nb, nForward ? nb : nf };
            // each direction's lanes less an inner bay (the centre lane, where one direction has it): equal on both
            // pieces but for ONE direction, whose wide piece has one more and that one is its outer turn lane - then
            // the widths differ by that lane alone (dW) and every other line is on both
            int Core(int n, int bits) => n - ((bits & 1) != 0 && n >= 2 ? 1 : 0);
            int x = -1;
            for (int d = 0; d < 2; d++)
            {
                int cw = Core(wn[d], wbits[d]), cn = Core(nn[d], nbits[d]);
                if (cw == cn) continue;
                bool outer = wn[d] >= 2 && (wbits[d] & (1 << (wn[d] - 1))) != 0;
                if (cw - cn != 1 || !outer || x >= 0) return false;
                x = d;
            }
            if (x < 0) return false;
            outerT = x == 0 ? -1 : 1;
            return true;
        }

        static bool CentreHandOver(CityMap.Edge E, CityMap.Edge O, Layout a, Layout b, bool same)
        {
            if (E.profile != O.profile || a.m.Length == 0 || b.m.Length == 0) return false;
            ThruOf(E, out int ef, out int eb); ThruOf(O, out int of, out int ob);
            if (!same) { int q = of; of = ob; ob = q; }
            if (ef != of || eb != ob) return false;
            const float tol = 0.30f;
            bool Has(Layout l, float m) { for (int i = 0; i < l.m.Length; i++) if (Mathf.Abs(l.m[i] - m) <= tol) return true; return false; }
            for (int i = 0; i < a.m.Length; i++) if (!Has(b, a.m[i])) return false;
            for (int i = 0; i < b.m.Length; i++) if (!Has(a, b.m[i])) return false;
            return true;
        }

        /// <summary>Round 5: the split nodes of the refuge pairs drawn (null: none).</summary>
        static HashSet<int> relayNoses;
        /// <summary>Round 5: relays at a drawn pair's nose laid as live (the clearance would have shortened them).</summary>
        public static int RelayNoseLive;
        /// <summary>Round 4: the length before a split nose a relay leaves alone (the nose hatch's longest, 30 m).</summary>
        public const float RelayNoseKeepM = 30f;

        static void AddRelay(List<Ease>[] add, CityMap.Edge x, int n, Layout lay, float[] partnerM, float f, float len)
        {
            if (len < 0.5f || f <= 1e-4f) return;
            float plus = x.lmPlus != 0f || x.lmMinus != 0f ? x.lmPlus : x.width * 0.5f;
            var z = new Ease { relay = true, fromA = x.a == n, dw = 1f, len = len, d0 = 0f, partner = new float[lay.m.Length] };
            for (int k = 0; k < lay.m.Length; k++)
            {
                if (float.IsNaN(partnerM[k])) { z.partner[k] = float.NaN; continue; }
                float m = lay.m[k] + f * (partnerM[k] - lay.m[k]);    // the meeting place: the middle, by shares
                z.partner[k] = plus - m;
                z.span = Mathf.Max(z.span, Mathf.Abs(m - lay.m[k]));
            }
            (add[x.index] ??= new List<Ease>(2)).Add(z);
        }

        /// <summary>Each line of <paramref name="a"/> against <paramref name="b"/>
        /// (one frame, one width): its partner's m, or NaN. Edge lines pair
        /// with edge lines; solid yellows with solid yellows and broken
        /// yellows with broken yellows, in order, when both have as many;
        /// white lines on each side of the centre in order from that side's
        /// edge, so the outer lanes keep their place and a lane that ends or
        /// begins is the one beside the centre.</summary>
        static float[] RelayPairs(Layout a, Layout b)
        {
            var r = new float[a.m.Length];
            for (int k = 0; k < r.Length; k++) r[k] = float.NaN;
            float ca = YellowMid(a), cb = YellowMid(b);
            for (byte kind = 0; kind <= KWhiteDash; kind++)
            {
                if (kind == KWhiteDash)
                {
                    for (int sideG = 0; sideG < 2; sideG++)
                    {
                        var la = new List<int>(); var lb = new List<int>();
                        for (int i = 0; i < a.m.Length; i++) if (a.kind[i] == kind && ((a.m[i] < ca) == (sideG == 0))) la.Add(i);
                        for (int i = 0; i < b.m.Length; i++) if (b.kind[i] == kind && ((b.m[i] < cb) == (sideG == 0))) lb.Add(i);
                        // from that side's edge: the plus side (small m) ascending, the minus side descending
                        if (sideG == 1) { la.Reverse(); lb.Reverse(); }
                        for (int q = 0; q < la.Count && q < lb.Count; q++) r[la[q]] = b.m[lb[q]];
                    }
                    continue;
                }
                var xa = new List<int>(); var xb = new List<int>();
                for (int i = 0; i < a.m.Length; i++) if (a.kind[i] == kind) xa.Add(i);
                for (int i = 0; i < b.m.Length; i++) if (b.kind[i] == kind) xb.Add(i);
                if (xa.Count != xb.Count) continue;
                for (int q = 0; q < xa.Count; q++) r[xa[q]] = b.m[xb[q]];
            }
            return r;
        }

        /// <summary>The middle of a layout's yellow lines (m), or its middle.</summary>
        static float YellowMid(Layout l)
        {
            float lo = float.MaxValue, hi = float.MinValue;
            for (int i = 0; i < l.m.Length; i++)
                if (l.kind[i] == KYellow || l.kind[i] == KYellowDash) { lo = Mathf.Min(lo, l.m[i]); hi = Mathf.Max(hi, l.m[i]); }
            return lo <= hi ? 0.5f * (lo + hi) : 0.5f * l.W;
        }

        public static float SpeedMph(CityMap.Edge e) => e.speedKmh > 0 ? e.speedKmh / 1.609344f : e.link ? 35f : ClassMph[Mathf.Clamp(e.cls, 0, 5)];

        /// <summary>Is a relay moving this edge's lines at s? (The builder
        /// draws such a span line by line, never as the texture's one quad.)</summary>
        public static bool Relayed(CityMap.Edge e, float s)
        {
            if (yaMove != null && YaAt(e, s) > 1e-3f) return true;
            var ez = e.lmEase;
            if (ez == null) return false;
            for (int i = 0; i < ez.Length; i++) if (ez[i].relay && Reduction(e, ez[i], s) > 1e-4f) return true;
            return false;
        }

        /// <summary>How far a run goes from a join: this edge, and on through
        /// mitred joints while the next edge is as wide on that side (both
        /// sides for a shift) - up to the next change.</summary>
        static float RoomAlong(CityMap map, System.Func<CityMap.Edge, int, int> partner, CityMap.Edge e, int fromNode, int side, bool bothSides)
        {
            float total = e.length;
            var cur = e; int from = fromNode, sd = side;
            for (int guard = 0; guard < 12; guard++)
            {
                int far = cur.a == from ? cur.b : cur.a;
                int pi = partner(cur, far);
                if (pi < 0) break;
                var p = map.edges[pi];
                if (p == cur || p.a == p.b) break;
                int sideT = cur.a == from ? sd : -sd;
                int pSide = p.a == far ? sideT : -sideT;
                float c1 = sd > 0 ? cur.lmPlus : cur.lmMinus, p1 = pSide > 0 ? p.lmPlus : p.lmMinus;
                if (Mathf.Abs(c1 - p1) > 0.05f) break;
                if (bothSides)
                {
                    float c2 = sd > 0 ? cur.lmMinus : cur.lmPlus, p2 = pSide > 0 ? p.lmMinus : p.lmPlus;
                    if (Mathf.Abs(c2 - p2) > 0.05f) break;
                }
                total += p.length;
                cur = p; from = far; sd = pSide;
            }
            return total;
        }
        /// <summary>MUTCD shifting-taper rate (metres along per metre across):
        /// S^2/60 to 40 mph, S from 45.</summary>
        public static float ShiftRateOf(CityMap.Edge e) => ShiftRate(e);
        static float ShiftRate(CityMap.Edge e)
        {
            float mph = e.speedKmh > 0 ? e.speedKmh / 1.609344f : e.link ? 35f : ClassMph[Mathf.Clamp(e.cls, 0, 5)];
            return Mathf.Max(10f, mph <= 40f ? mph * mph / 60f : mph);
        }

        /// <summary>Round 5: while a refuge pair's common-mode shift is laid, the edges it reaches.</summary>
        static List<int> shiftLog;
        // THE SHIFT RUNS ON (11-17 roads3, PSX_CITY_SHIFTRUN=1; North Tryon e14081 behind the owner's pose). Where one
        // edge is held at a width change, the narrow arm's lines shift over on the MUTCD shifting taper - but that
        // shift stopped at the next width change along (RoomAlong: "the next change owns the ribbon"): on North Tryon
        // east of Dorton St the 1.83 m shift had 28.7 m for its 82 m (45 mph), the lane lines swung 17 deg and back.
        // A shift moves the whole cross-section, so it may run on through a two-arm joint where the width changes:
        // both sides of that joint move together and its own step is untouched. It still stops at a junction (no
        // through partner). Default OFF until the gate has judged it.
        public static bool ShiftRunOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SHIFTRUN") == "1";
        static float RoomAlongShift(CityMap map, System.Func<CityMap.Edge, int, int> partner, CityMap.Edge e, int fromNode)
        {
            float total = e.length;
            var cur = e; int from = fromNode;
            for (int guard = 0; guard < 12; guard++)
            {
                int far = cur.a == from ? cur.b : cur.a;
                int pi = partner(cur, far);
                if (pi < 0) break;
                var p = map.edges[pi];
                if (p == cur || p.a == p.b || p.oneway != cur.oneway) break;
                if (map.nodeEdges[far].Count != 2) break;
                total += p.length;
                cur = p; from = far;
            }
            return total;
        }
        static void PropagateShift(CityMap map, List<Ease>[] add, System.Func<CityMap.Edge, int, int> partner,
                                   CityMap.Edge e, int fromNode, float shift, float len, float d0, int depth)
        {
            // (LANES-6) on a surveyed road the plan carries the lanes across this joint at their real place: a shift here would be a second bend
            if (depth == 0 && CityMeshes.SurveyLanesOn && (CityMeshes.SurveyJoinShift(e, fromNode, shift) || LrHas(e))) { ReShiftsPlanned++; return; }
            if (depth == 0) len = Mathf.Max(0.5f, Mathf.Min(len, ShiftRunOn || forkHoldRun ? RoomAlongShift(map, partner, e, fromNode) : RoomAlongFloor(map, partner, e, fromNode, 1, true, len)));
            (add[e.index] ??= new List<Ease>(2)).Add(new Ease { shift = true, fromA = e.a == fromNode, dw = shift, len = len, d0 = d0 });
            shiftLog?.Add(e.index);
            if (d0 + e.length >= len || depth >= 12) return;
            int far = e.a == fromNode ? e.b : e.a;
            int pi = partner(e, far);
            if (pi < 0) return;
            var p = map.edges[pi];
            if (p == e || p.a == p.b) return;
            // the shift in p's own frame
            float ps = ((e.a == fromNode) == (p.a == far)) ? shift : -shift;
            PropagateShift(map, add, partner, p, far, ps, len, d0 + e.length, depth + 1);
        }
        /// <summary>For the audit: joins eased, of them on the class default
        /// length (no TAPR record for that side), and steps left (none: a
        /// join always eases).</summary>
        public static int EasedJoins, EasedDefault, EaseSteps;

        static void Propagate(CityMap map, List<Ease>[] add, System.Func<CityMap.Edge, int, int> partner,
                              CityMap.Edge e, int fromNode, int side, float dw, float len, float d0, CityMap.Edge narrow, bool flip, int depth,
                              float dwOther = 0f, byte twoRole = 0, long tag = 0, bool coin = false, int narrowProf = -1, float hold = 0f)
        {
            if (depth == 0 && LrJoint(e, fromNode, side, dw, narrow, ref coin)) return;   // (MEDIANS 145) the plan has the lanes of both pieces at one place
            // the join's tag (roads pass L5): set at the join, carried on through
            if (depth == 0) tag = EaseTag(fromNode, e.index, side);
            // never longer than the run it eases: the next change along owns the
            // ribbon from there (a default length ran past a 35 m piece into the
            // next join, whose own step it then did not see)
            if (depth == 0) { len = Mathf.Max(0.5f, Mathf.Min(len, RoomAlongFloor(map, partner, e, fromNode, side, false, len))); hold = OpeningHold(e, fromNode, dw + dwOther, len); }
            var z = new Ease { hold = hold, side = (sbyte)side, fromA = e.a == fromNode, dw = dw, len = len, d0 = d0, narrow = narrowProf >= 0 ? narrowProf : narrow.profile, narrowLay = narrowProf >= 0 ? LayoutOf(narrowProf) : LayoutOf(narrow), narrowFlip = flip, dwOther = dwOther, twoRole = twoRole, tag = tag, coin = coin };
            if (taggedEdges != null) { if (!taggedEdges.TryGetValue(tag, out var tl)) taggedEdges[tag] = tl = new List<int>(2); tl.Add(e.index); }
            var lay = LayoutOf(e);
            z.partner = new float[lay.m.Length];
            for (int k = 0; k < lay.m.Length; k++) z.partner[k] = PartnerLat(e, lay, k, z);
            (add[e.index] ??= new List<Ease>(2)).Add(z);
            if (d0 + e.length >= len || depth >= 12) return;
            int far = e.a == fromNode ? e.b : e.a;
            int pi = partner(e, far);
            if (pi < 0) return;
            var p = map.edges[pi];
            if (p == e || p.a == p.b) return;
            // the side in the travel frame (away from the join), then in p's own
            int sideT = e.a == fromNode ? side : -side;
            int pSide = p.a == far ? sideT : -sideT;
            // only on through the same run: p must be as wide on that side as e
            float extE = side > 0 ? e.lmPlus : e.lmMinus, extP = pSide > 0 ? p.lmPlus : p.lmMinus;
            if (Mathf.Abs(extE - extP) > 0.05f) return;
            bool pFlip = flip ^ ((e.a == fromNode) != (p.a == far));
            Propagate(map, add, partner, p, far, pSide, dw, len, d0 + e.length, narrow, pFlip, depth + 1, dwOther, twoRole, tag, coin, narrowProf, hold);
        }

        /// <summary>A taper's length: TAPR's MUTCD length where the exporter
        /// recorded this change on this side (a zero one - "full width at the
        /// node" - is a junction mouth's, and at a MITRED join that would be
        /// a step, so the class default eases it instead); otherwise the
        /// default: L = W S^2 / 60 to 40 mph, W S from 45 (MUTCD 6C-3), floors
        /// street 15, arterial 30, freeway 90 m.</summary>
        // ------------------------------------------------------------------
        //  THE LANE THAT LEAVES ON A BRANCH (wedlane 11-06; Weddington Road
        //  southbound at n4263, 9819,20272: its right lane becomes the link
        //  e3041 there). The exporter records such a drop as "full width at
        //  the node", its side from the diverging branch (TAPR src 4, flag
        //  2). At a mitred join LengthFor tapered it anyway, over the class
        //  floor (30 m), so the lane narrowed away BEFORE the link began: the
        //  last 15 m of e9409's right lane were verge, a right-lane car ran
        //  its right wheels along the tapered edge, and the edge's column
        //  overlap (run along the centre line, 7.4 deg off a tapered edge)
        //  left a 0.3 mm hairline to the lattice 0.97 m down under that
        //  wheel track. Now the wide arm keeps its width to the node and the
        //  branch leaving on that side is shifted over onto the dropped lane
        //  (its outer edge flush with the wide arm's, eased out over the
        //  MUTCD shifting taper), as the through arm already is onto the
        //  held lanes. A lane ADDED at a merge keeps the class floor taper as
        //  before. PSX_CITY_BRANCHDROP=0: as before; =all: every drop the
        //  rule finds (unchecked); PSX_CITY_BRANCHDROP_SHIFT=0: the wide arm
        //  held but the branch left where it was (the outer corner then
        //  notches at the node).
        // ------------------------------------------------------------------
        public static bool BranchDropOn = System.Environment.GetEnvironmentVariable("PSX_CITY_BRANCHDROP") != "0";
        /// <summary>The rule finds 53 such drops city-wide; some are freeway
        /// exits whose ramp would move 4-14 m. It runs only at the nodes it
        /// was checked at (<see cref="BranchDropNodes"/>), on the export it was
        /// checked on; PSX_CITY_BRANCHDROP=all runs it everywhere (unchecked);
        /// PSX_CITY_BRANCHDROP=n,n,... runs it at those nodes only (=4263 is
        /// the Weddington-only scope of 02e1c602).</summary>
        public static bool BranchDropAll = System.Environment.GetEnvironmentVariable("PSX_CITY_BRANCHDROP") == "all";
        public static bool BranchDropShiftOn = System.Environment.GetEnvironmentVariable("PSX_CITY_BRANCHDROP_SHIFT") != "0";        const uint BranchDropGraph = 0xb2aa3453u;
        /// <summary>
        /// THE DROPS HELD (branchdrop-city 11-06), on graph b2aa3453. The
        /// census (each drop's dropped lane cm-gridded 6 m and 14 m before
        /// its node on live 02e1c602) found 16 of the 53 where the lane was
        /// not paved: the old taper had turned it into verge before the
        /// branch began. Those that passed the drive (out onto the branch and
        /// straight through from both lanes, 30/50/70: no wheel off over
        /// 0.10 s, no body vy over 0.5 m/s, no step over 3 cm under a wheel)
        /// are held here (n4263 Weddington, the first); the others stay as on
        /// live, each with its cause in <see cref="BranchDropExcluded"/>.
        /// </summary>
        static readonly HashSet<int> BranchDropNodes = BranchDropNodesFromEnv() ?? new HashSet<int>
        {
            4263,   // Weddington Rd sb -> link e3041 (wedlane, 02e1c602)
            5126,   // Reese Blvd -> link
            5737,   // Tuckaseegee Rd -> link (a 3.1-3.6 cm seam 70 m up the approach, as on live)
            5939,   // Poplar Tent Rd, two-lane drop (dw 7.32) onto a 7.9 m link
            6021,   // Reese Blvd -> link
            6137,   // ramp drop -> link (shift taper 46 m: the branch's run; a 39-55 cm step at the
                    // through arm's far node, 42 m on, is on live too)
            6227,   // E Independence Blvd -> link (branch moves 7.1 m)
            7186,   // Mount Holly-Huntersville Rd -> link
            9863,   // ramp drop -> link
        };
        /// <summary>The drops the rule finds that stay as they were, each with
        /// its cause (printed on its sweep / lap log line). The other 36
        /// found on b2aa3453 are listed by <see cref="BranchDropPavedCause"/>:
        /// their dropped lane is already paved on live to the node (the
        /// census grids: road at 6 m and 14 m back), so holding it changes
        /// nothing a car meets except the branch's position - including
        /// every freeway / boulevard exit whose ramp would move 4-14 m.</summary>
        static readonly Dictionary<int, string> BranchDropExcluded = new Dictionary<int, string>
        {
            // Poplar Tent Rd over I-85: the taper's edge is a railed bridge
            // edge 6.9 m above I-85; the lane cannot be paved there without
            // widening the structure.
            { 5636, "taper edge is a railed edge above I-85 (6.9 m drop): no lane without widening the structure" },
            // Two-lane drops (7.32 m) onto a 6.06 m ramp: with the branch's
            // outer edge flush, a 1.26 m strip of the held pavement ends at
            // the node with nothing beyond it (a straight-through car from the
            // dropped lane met 4-9 cm onto the verge there at n2930, 24 cm at
            // n11860; widening the branch's pavement over the gap left a 37 cm
            // hairline hole at n2930 and a 5-6 cm gore crack at n11860).
            // n2930's exit also steps 16-34 cm 60 m down the branch.
            { 2930, "branch 6.06 m narrower than the 7.32 m held: a 1.26 m strip ends at the node (straight-through 4-9 cm onto the verge)" },
            { 11860, "branch 6.06 m narrower than the 7.32 m held: a 1.26 m strip ends at the node (straight-through 24 cm onto the verge)" },
            // Poplar Tent Rd: the shifted branch and the through arm meet in a
            // 3 cm road-on-road fold along their seam (exit 3.3-3.4 cm at
            // 11353.2,24230.6) and a 16 cm hole at the nose (11360,24227).
            { 5760, "3.3 cm road-on-road fold along the branch / through-arm seam on the exit, 16 cm hole at the nose" },
            // Single-lane drops whose straight-through from the dropped lane
            // crosses a seam at the node at 50 km/h (their exits pass):
            // n4 3.1 cm road-on-road at (-12556.8,-13729.7) - Gold Hill Rd's
            // bridge e2911 also carries the dropped lane, its rail moved out
            // with the edge; n13685 4.8 cm onto the verge at the node.
            { 4, "straight-through from the dropped lane: 3.1 cm seam step at the node at 50 km/h (exit passes)" },
            { 13685, "straight-through from the dropped lane: 4.8 cm onto the verge at the node at 50 km/h (exit passes)" },
            // Perimeter Pkwy: straight-through from the dropped lane 3.7-6.7 cm
            // at (-3180.2,18381.7), the exit 3.1 cm at 50.
            { 9923, "straight-through from the dropped lane 3.7-6.7 cm 15 m past the node; exit 3.1 cm at 50 km/h" },
            // Poplar Tent Rd: the exit at 70 lifts the body 0.56 m/s at the
            // node (live 0.64): a grade break there, not the lane.
            { 5951, "exit at 70 km/h: body vy 0.56 m/s at the node (live 0.64), a grade break the hold does not cure" },
        };
        // Paved on live (excluded, BranchDropPavedCause): n229 236 239 301 346
        // 364 368 384 394 422 438 467 680 733 1154 1934 2208 2309 2469 2667
        // 2728 2913 2919 3108 3395 3779 3925 4449 4927 5118 5466 6270 10032
        // 10062 14664 17150 (the I-85 exits n368 / n680 and the boulevard
        // exits n364 / n394 / n10062 / n14664 among them).
        const string BranchDropPavedCause = "lane already paved on live";
        static HashSet<int> BranchDropNodesFromEnv()
        {
            var v = System.Environment.GetEnvironmentVariable("PSX_CITY_BRANCHDROP");
            if (string.IsNullOrEmpty(v) || v == "0" || v == "all") return null;
            var set = new HashSet<int>();
            foreach (var t in v.Split(',')) if (int.TryParse(t.Trim(), out int k)) set.Add(k);
            return set.Count > 0 ? set : null;
        }
        /// <summary>For the report: the drops the rule finds city-wide, those
        /// held to the node (in scope), and each one's "node wide-edge ->
        /// branch shift".</summary>
        public static int BranchDropHeld, BranchDropFound;
        public static readonly List<string> BranchDropLog = new List<string>();
        /// <summary>Each held drop's node and how far its branch was moved out.</summary>
        static readonly Dictionary<int, float> BranchDropHeldAt = new Dictionary<int, float>();
        /// <summary>PSX_CITY_BRANCHDROP_POLES=0: a utility pole (CityPoles) or a
        /// street lamp (CityMeshes.PlaceLamps) refused beside a held drop is
        /// not tried further out (as 02e1c602).</summary>
        public static bool BranchDropPolesOn = System.Environment.GetEnvironmentVariable("PSX_CITY_BRANCHDROP_POLES") != "0";
        /// <summary>(branchdrop 11-06) For the pole line (CityPoles): how far
        /// the branch of a drop held at either end of <paramref name="e"/> was
        /// moved out onto the held lane, else 0. At n4263 the pole that stood
        /// by the old taper (on e3023's right, 9807.7,20273.0) found every
        /// foot in the shifted link e3041's clear zone and stood none.</summary>
        public static float BranchDropHeldShift(CityMap.Edge e)
        {
            if (!BranchDropPolesOn || BranchDropHeldAt.Count == 0) return 0f;
            float a = BranchDropHeldAt.TryGetValue(e.a, out float sa) ? sa : 0f;
            float b = BranchDropHeldAt.TryGetValue(e.b, out float sb) ? sb : 0f;
            return Mathf.Max(a, b);
        }

        /// <summary>True (and the branch shifted) where the wide arm W, coming
        /// INTO <paramref name="n"/> in travel, loses its <paramref name="wSide"/>
        /// lane to a one-way branch leaving n on that side, by the exporter's
        /// record (src 4: the side from that branch; flag 2: full width at the
        /// node).</summary>
        static bool BranchDropAt(CityMap map, List<Ease>[] add, System.Func<CityMap.Edge, int, int> partner,
                                 CityMap.Edge W, CityMap.Edge N, int n, int wSide, float shiftN = 0f)
        {
            if (!BranchDropOn || taprAt == null || !W.oneway || W.b != n || W.a == W.b) return false;
            if (!taprAt.TryGetValue(TaprKey(W.index, 1, wSide > 0 ? 0 : 1), out int ti)) return false;
            var t = taprMap.tapr[ti];
            if (t.src != 4 || (t.flags & 2) == 0 || (t.side == 0 ? 1 : -1) != wSide) return false;
            // W runs a->b into n: its plus side is travel's left
            var tw = W.TangentAt(W.length);
            var toSide = new Vector2(-tw.y, tw.x) * wSide;
            CityMap.Edge br = null; float bestSide = 0f;
            foreach (int oi in map.nodeEdges[n])
            {
                var o = map.edges[oi];
                if (o == W || o == N || !o.oneway || o.a != n || o.a == o.b) continue;
                var to = o.TangentAt(0f);
                float fwd = Vector2.Dot(to, tw), sd = Vector2.Dot(to, toSide);
                if (fwd < 0.5f || sd <= bestSide) continue;   // diverging ahead, on the dropped lane's side
                bestSide = sd; br = o;
            }
            if (br == null) return false;
            // the branch's frame is travel's too (a->b out of n): flush its outer edge with W's
            float wOut = wSide > 0 ? W.lmPlus : W.lmMinus, bOut = wSide > 0 ? br.lmPlus : br.lmMinus;
            float shift = wSide * (wOut - bOut);
            bool inScope = BranchDropAll || (map.listHash == BranchDropGraph && BranchDropNodes.Contains(n));
            BranchDropFound++;
            string why = inScope ? " HELD"
                : map.listHash != BranchDropGraph ? " excluded: not the export it was checked on"
                : BranchDropExcluded.TryGetValue(n, out var cause) ? " excluded: " + cause
                : BranchDropNodesFromEnv() != null ? " excluded: not in PSX_CITY_BRANCHDROP"
                : " excluded: " + BranchDropPavedCause;
            // the shift's taper: as wanted (MUTCD), and as the branch's run lets it go (RoomAlong)
            float shWant = Mathf.Max(FloorOf(br), Mathf.Abs(shift) * ShiftRate(br));
            float shRoom = RoomAlong(map, partner, br, n, 1, true);
            // THE GAP at the node between the through arm's edge and the
            // shifted branch's inner edge (+: a strip of W's held pavement that
            // ends at the node with nothing beyond; -: the two overlap and the
            // branch is clipped), logged for each drop.
            float brIn = wSide > 0 ? br.lmMinus : br.lmPlus;
            float nOutX = wSide > 0 ? (N.a == n ? N.lmPlus + shiftN : N.lmMinus - shiftN)
                                    : (N.a == n ? -N.lmMinus + shiftN : -(N.lmPlus + shiftN));
            float gap = wSide * ((shift - wSide * brIn) - nOutX);
            if (BranchDropLog.Count < 400)
                BranchDropLog.Add($"n{n} e{W.index} -> e{br.index} {shift:+0.00;-0.00} taper {Mathf.Min(shWant, shRoom):0} of {shWant:0} m gap {gap:+0.00;-0.00}{why}");
            if (!inScope) return false;
            BranchDropHeldAt[n] = Mathf.Max(Mathf.Abs(shift), BranchDropHeldAt.TryGetValue(n, out float was) ? was : 0f);
            if (BranchDropShiftOn && Mathf.Abs(shift) >= 0.02f)
                PropagateShift(map, add, partner, br, n, shift, Mathf.Max(FloorOf(br), Mathf.Abs(shift) * ShiftRate(br)), 0f, 0);
            BranchDropHeld++;
            return true;
        }

        /// <summary>(LANES-6, 12-23) The lane that opens at this node on this side of w is its right-turn lane: nobody has to move over, only
        /// the edge line goes out, so it opens on a bay's taper (the photographs: 15 to 35 m) and not on the merging one (Ridge Road e17137:
        /// 97 m of dots, where the lane is solid with its arrows).</summary>
        static bool RightTurnLaneOpens(CityMap.Edge w, int node, int side, float dw)
        {
            if (!w.hasLset || (w.lsFlags & 1) == 0 || Mathf.Abs(dw - RoadProfiles.LaneM) > 0.35f) return false;
            bool forward = w.a == node; if (!forward && w.oneway) return false;   // the traffic that leaves the node
            if (side != (forward ? -1 : 1)) return false;                         // its right (+ is left of a->b)
            CityMeshes.TurnOnly(w, out int wf, out int wb, out int nF, out int nB, out _);
            int bits = forward ? wf : wb, n = forward ? nF : nB;
            return n >= 2 && (bits & (1 << (n - 1))) != 0;
        }

        /// <summary>(LANES-7, 12-23) A TURN LANE STANDS FULL AT ITS OWN STOP LINE. The road across the junction has not got the lane, so the join
        /// eased it away towards the very junction it turns at (Sardis Road e20190: three lanes back at the pocket's start, none left at the
        /// bar). On a planned road the lanes whose traffic turns at this node keep their width to it; the road across begins with its own.</summary>
        static bool PocketHolds(CityMap map, CityMap.Edge W, int n, int wSide, float d)
        {
            if (!CityMeshes.SurveyLanesOn || W.plan == null || !W.hasLset || (W.lsFlags & 1) == 0 || W.a == W.b) return false;
            var arms = map.nodeEdges[n]; if (arms == null || arms.Count < 3) return false;
            bool forward = W.b == n; if (!forward && W.oneway) return false;        // the traffic that arrives
            CityMeshes.TurnOnly(W, out int wf, out int wb, out int nF, out int nB, out _);
            int bits = forward ? wf : wb, cnt = forward ? nF : nB; if (cnt < 2 || bits == 0) return false;
            bool left = wSide == (forward ? 1 : -1); int k = 0;                       // (+ is left of a->b)
            while (k < cnt - 1 && (bits & (1 << (left ? k : cnt - 1 - k))) != 0) k++;
            if (k == 0 || d > k * RoadProfiles.LaneM + 0.35f) return false;
            PocketsHeld++;
            return true;
        }
        public static int PocketsHeld;

        static float LengthFor(CityMap.Edge w, int node, int side, float dw, out bool fromTapr)
        {
            float rule = LengthByRule(w, node, side, dw, out fromTapr);
            if (LaneOpenSeenOn && laneOpenSeen.TryGetValue(w.index * 2 + (w.a == node ? 0 : 1), out float bay)) return Mathf.Min(rule, bay);   // (LANES 143) a photographed lane that opens in a short bay taper
            // (LANES-6) where a photograph shows the road's lanes complete sooner than the rule would have them: there (Harris Boulevard e6356:
            // four lanes 44 m past the joint, the rule opened two over the whole 170 m and drew no line between them); never steeper than a bay
            // at 30 mph (1:8) for it, and later than the rule only where the photograph itself shows it later
            if (CityMeshes.SurveyOpenM(w.index, w.a == node, out float seenM))
                LoTell?.Add(System.FormattableString.Invariant($"{node}\te{w.index}\t{(w.a == node ? "a" : "b")}\t{side}\t{dw:0.0}\t{rule:0.0}\t{seenM:0.0}\t{(CityMeshes.SurveyOpenAtMost(w.index, w.a == node) ? 1 : 0)}\t{w.name}"));
            if (CityMeshes.SurveyOpenM(w.index, w.a == node, out seenM))
                return seenM > rule ? (CityMeshes.SurveyOpenAtMost(w.index, w.a == node) ? rule : seenM) : Mathf.Min(rule, Mathf.Max(BayCrossMinM, Mathf.Max(CityMeshes.SurveyTaperM(w.index, w.a == node, out float seenT) ? seenT : 8f * dw, seenM)));
            if (CityMeshes.SurveyLanesOn && w.plan != null && RightTurnLaneOpens(w, node, side, dw)) return Mathf.Min(rule, Mathf.Max(BayCrossMinM, dw * BayTaperRate(SpeedMph(w))));
            return rule;
        }
        /// <summary>(LANES 145) The length a lane takes to open after this node: as photographed (kind 10 of the plan's trailer), else a bay's taper.</summary>
        static float OpenTaperM(CityMap.Edge w, int node, float dw) => CityMeshes.SurveyTaperM(w.index, w.a == node, out float seen) ? seen : Mathf.Max(BayCrossMinM, dw * BayTaperRate(SpeedMph(w)));
        /// <summary>(LANES-8) Where a photograph has the lanes complete only far down the road (a pocket at the other end of a long block), the narrow
        /// road goes on to there and the lane opens in a bay's taper, not in one slow widening over the whole block.</summary>
        static float OpeningHold(CityMap.Edge w, int node, float dw, float len)
        {
            if (!CityMeshes.SurveyOpenM(w.index, w.a == node, out float seenM) || CityMeshes.SurveyOpenAtMost(w.index, w.a == node)) return 0f;
            float hold = Mathf.Min(seenM, len) - OpenTaperM(w, node, dw);
            return hold > 3f ? hold : 0f;
        }
        /// <summary>(LANES-11, 12-23) A LANE THAT OPENS PART-WAY ALONG A BLOCK THAT STARTS AT A JUNCTION. There is no narrower road before it for
        /// a taper to start from, so the block had all its lanes from its first metre (North Tryon e2269: four over 578 m, the photograph has
        /// two for 470 of them). The lane plan says how many are missing at that end and where they are complete: one ease a side and step,
        /// against the same road with that many lanes less, held to a bay's taper before the place. Not where a joint already eases there.</summary>
        static void NarrowStarts(CityMap map, List<Ease>[] add, System.Func<CityMap.Edge, int, int> partner)
        {
            NarrowLaid = NarrowJoint = NarrowNoRoom = NarrowOwn = 0; if (!CityMeshes.SurveyLanesOn) return;
            var cleared = new HashSet<int>(); var had = new HashSet<int>();                                     // edge ends that ease already, by a joint (2 x edge + end)
            foreach (var q in CityMeshes.SlNarrow)
            {
                var l = q.edge < map.edges.Length ? add[q.edge] : null; if (l == null) continue;
                foreach (var z in l) if (z.fromA == q.atA && !z.shift && !z.relay && !z.aux && !z.widen && !z.centreOnly && z.dw > 0.5f) had.Add(q.edge * 2 + (q.atA ? 0 : 1));
            }
            foreach (var (ei, atA, side, lanes, m) in CityMeshes.SlNarrow)
            {
                if (ei >= map.edges.Length) continue; var e = map.edges[ei]; int n = atA ? e.a : e.b, pi = partner(e, n);
                bool easy = had.Contains(ei * 2 + (atA ? 0 : 1)), joint = easy || pi >= 0 && pi != ei;
                bool own = CityMeshes.SlNarrowOwn.Contains(ei * 2 + (atA ? 0 : 1));
                if (e.plan == null || joint && !own && !(NarrowJointOn && easy && pi >= 0 && pi != ei)) { NarrowJoint++; continue; }          // a joint the builder mitres, its neighbour as wide: a step
                var pr = RoadProfiles.All[e.profile]; int nF, nB, c;
                if (e.hasLset) { nF = e.lsNF; nB = e.lsNB; c = e.lsCentre; } else RoadProfiles.DefaultSplit(pr, out nF, out nB, out c);
                if (e.oneway) { if (lanes >= pr.lanes) { NarrowNoRoom++; continue; } nF = pr.lanes - lanes; nB = 0; c = 0; }
                else if (side == 2) { if (c != 2 && !e.lsHatch) { NarrowNoRoom++; continue; } c = 1; }
                else if (side == 1) nF -= lanes; else nB -= lanes;
                if (nF < 1 || (!e.oneway && nB < 1)) { NarrowNoRoom++; continue; }
                bool hatch = e.lsHatch && side != 2; int count = nF + nB + (!e.oneway && (c == 2 || hatch) ? 1 : 0);
                int np = RoadProfiles.RowOf(pr.kind, count); if (np < 0) { NarrowNoRoom++; continue; }
                if (own) { if (joint && cleared.Add(ei * 2 + (atA ? 0 : 1)) && add[ei] != null) add[ei].RemoveAll(z => z.fromA == atA && !z.shift && !z.relay && !z.aux && !z.widen && !z.centreOnly && z.dw > 0.5f); if (joint) NarrowOwn++; }
                else if (joint)
                {
                    // (LANES 145) the neighbour is exactly as wide as this road's narrow start, but uses its middle for another thing (Colony Road e3342: a left-turn lane before the side street, a painted median behind it).
                    // The joint's own ease took the neighbour's lanes along (two lanes forward where the photograph has one and the median): the plan's start counts, the two meet at the same width.
                    var x = map.edges[pi]; if (x.oneway || e.oneway || RoadProfiles.All[x.profile].lanes != count) { NarrowJoint++; continue; }
                    add[ei].RemoveAll(z => z.fromA == atA && !z.shift && !z.relay && !z.aux && !z.widen && !z.centreOnly && z.dw > 0.5f); NarrowOwn++;
                }
                var lay = LayoutFor(np, nF, nB, c, hatch, CityMeshes.LfMarked(e, (e.lsFlags & 1) != 0));
                float dw = (side == 2 ? 1 : lanes) * RoadProfiles.LaneM, len = Mathf.Min(m, e.length - 4f);
                float taper = OpenTaperM(e, n, dw), hold = Mathf.Max(0f, len - taper); if (len < 10f) { NarrowNoRoom++; continue; }
                void Lay(int sd, float d, float other, byte role)
                {
                    var z = new Ease { hold = hold, side = (sbyte)sd, fromA = atA, dw = d, len = len, d0 = 0f, narrow = np, narrowLay = lay, dwOther = other, twoRole = role, tag = EaseTag(n, ei, sd) };
                    var L = LayoutOf(e); z.partner = new float[L.m.Length]; for (int k = 0; k < L.m.Length; k++) z.partner[k] = PartnerLat(e, L, k, z);
                    (add[ei] ??= new List<Ease>(2)).Add(z);
                }
                if (side == 2) { Lay(1, 0.5f * dw, 0.5f * dw, 1); Lay(-1, 0.5f * dw, 0.5f * dw, 2); } else Lay(side == 0 ? 1 : -1, dw, 0f, 0);
                NarrowLaid++;
            }
        }
        public static int NarrowLaid, NarrowJoint, NarrowNoRoom, NarrowOwn, ShutLaid, ShutNoRoom, ShutOpen;
        /// <summary>(LANES 145) The lanes a closed stretch of this direction takes away are its right-turn lanes: the outermost ones turn only as read on the photograph and the leftmost do not. (Eastway Drive e15672: the right-turn lane opens at the joint, and the second through lane had begun there instead.)</summary>
        static bool OuterTurns(CityMap.Edge e, bool forward, int n, int lanes)
        {
            if (!e.hasLset || lanes >= n) return false; int m = forward ? e.lsTurnOnly & 255 : e.lsTurnOnly >> 8, inner = (1 << lanes) - 1; return (m & (inner << (n - lanes))) == inner << (n - lanes) && (m & inner) == 0;
        }
        /// <summary>The length a bay takes to open or close where the plan names none (kind 10): 50 ft.</summary>
        const float ShutTaperM = 15f;
        /// <summary>(LANES 145, 12-29) TURN LANES WITH A START AND AN END. A block of a mile has a left-turn lane at every opening of its median; the plan's old rows knew one a side and end, so the others were missing (Providence Road e7311,
        /// Albemarle Road e6644), and two that begin together at a joint opened one after the other, each on the joint's own taper. One ease a closed stretch, against the same road with that many lanes less. A stretch that touches an end
        /// takes the joint's own easing there away: the lane is shut right up to the joint.</summary>
        static void ShutStretches(CityMap map, List<Ease>[] add)
        {
            ShutLaid = ShutNoRoom = ShutOpen = 0; if (!CityMeshes.SurveyLanesOn) return; var cleared = new HashSet<int>(); var why = new SortedDictionary<string, List<int>>(System.StringComparer.Ordinal);
            void Bad(string w, int ei) { ShutNoRoom++; if (!why.TryGetValue(w, out var l)) why[w] = l = new List<int>(); l.Add(ei); }
            foreach (var (ei, side4, lanes, r0, r1) in CityMeshes.SlShut)
            {
                if (ei < 0 || ei >= map.edges.Length) continue; int side = side4 & 1; var e = map.edges[ei]; bool overA = lanes > 0 && r0 < -1f, overB = lanes > 0 && r1 > e.length + 1f; float a0 = overA ? r0 : Mathf.Max(0f, r0), a1 = overB ? r1 : Mathf.Min(e.length, r1); bool atA = a0 < 1f, atB = a1 > e.length - 1f;   // (a row that reaches past the end of its piece: the taper runs on over the joint, and the neighbor has the same row in its own metres)
                // the joint's own easing at that end goes, and with it what it carried on into the pieces behind (one tag: 7952's ran through 7954 into Eastway e7989 and opened its left lane 13 m late)
                void Clear(bool fa)
                {
                    if (!cleared.Add(ei * 2 + (fa ? 0 : 1)) || add[ei] == null) return;
                    bool Joint(Ease z) => z.win == null && !z.shift && !z.relay && !z.aux && !z.widen && !z.centreOnly && z.dw > 0.5f;
                    foreach (var z in add[ei].FindAll(z => Joint(z) && z.fromA == fa))
                        if (taggedEdges != null && taggedEdges.TryGetValue(z.tag, out var run)) { long tg = z.tag; foreach (int o in run) if (o != ei) add[o]?.RemoveAll(y => y.tag == tg && Joint(y)); }
                    add[ei].RemoveAll(z => Joint(z) && z.fromA == fa);
                }
                if (lanes == 0) { if (atA) Clear(true); if (atB) Clear(false); ShutOpen++; continue; }   // the photograph has every lane right up to this end
                if (a1 - a0 < 6f) { Bad("under 6 m", ei); continue; }   // (a street without curb stations closes too: its pavement then narrows with the lane)
                var pr = RoadProfiles.All[e.profile]; int nF, nB, c; if (e.hasLset) { nF = e.lsNF; nB = e.lsNB; c = e.lsCentre; } else RoadProfiles.DefaultSplit(pr, out nF, out nB, out c);
                if (e.oneway) { nF = pr.lanes - lanes; nB = 0; c = 0; } else if (side == 1) nF -= lanes; else nB -= lanes;
                if (nF < 1 || (!e.oneway && nB < 1)) { Bad("no lane left", ei); continue; }
                bool outer = !e.oneway && (side4 >= 4 || OuterTurns(e, side == 1, (side == 1 ? nF : nB) + lanes, lanes));
                bool hatch = e.lsHatch; int np = RoadProfiles.RowOf(pr.kind, nF + nB + (!e.oneway && (c == 2 || hatch) ? 1 : 0)); if (np < 0) { Bad("no profile", ei); continue; }
                if (atA) Clear(true); if (atB) Clear(false);
                // the taper inside the stretch, at every end that is no end of the piece
                float room = a1 - a0, tO = atB && !overB ? 0f : CityMeshes.SurveyTaperM(ei, true, out float m0) ? m0 : ShutTaperM, tC = atA && !overA ? 0f : CityMeshes.SurveyTaperM(ei, false, out float m1) ? m1 : ShutTaperM;
                if (tO + tC > room) { float k = room / (tO + tC); tO *= k; tC *= k; }
                int sd = side == 0 ? 1 : -1; var lay = LayoutFor(np, nF, nB, c, hatch, CityMeshes.LfMarked(e, (e.lsFlags & 1) != 0));
                var x = new Ease { side = (sbyte)sd, fromA = !(atB && !atA), dw = lanes * RoadProfiles.LaneM, len = e.length, d0 = 0f, narrow = np, narrowLay = lay, win = new[] { a0, a1, tC, tO }, outer = outer, tag = atA && !overA || atB && !overB ? EaseTag(atA && !overA ? e.a : e.b, ei, sd) : 0 };
                var L = LayoutOf(e); x.partner = new float[L.m.Length]; for (int k = 0; k < L.m.Length; k++) x.partner[k] = PartnerLat(e, L, k, x);
                (add[ei] ??= new List<Ease>(2)).Add(x); ShutLaid++;
            }
            if (ShutLaid + ShutNoRoom + ShutOpen > 0) Debug.Log($"[LineModel] closed stretches of turn lanes: {ShutLaid} laid, {ShutNoRoom} refused, {ShutOpen} ends open to the joint" + string.Concat(System.Linq.Enumerable.Select(why, kv => $"; {kv.Key} {kv.Value.Count} ({string.Join(" ", kv.Value.GetRange(0, Mathf.Min(12, kv.Value.Count)))})")));
        }
        /// <summary>(LANES 145) a road that starts narrower than it goes on keeps its own start at a joint with a road of that same width. PSX_CITY_NARROWJOINT=1; off: the joint's ease, as before (not yet seen as a picture).</summary>
        public static bool NarrowJointOn = System.Environment.GetEnvironmentVariable("PSX_CITY_NARROWJOINT") == "1";

        static float LengthByRule(CityMap.Edge w, int node, int side, float dw, out bool fromTapr)
        {
            fromTapr = false;
            if (taprAt != null && taprAt.TryGetValue(TaprKey(w.index, w.a == node ? 0 : 1, side > 0 ? 0 : 1), out int ti))
            {
                var t = taprMap.tapr[ti];
                int tSide = t.side == 0 ? 1 : -1;
                // (round D, PSX_CITY_JOINTFIX) at a plain two-arm joint the record's length is raised to MUTCD's (a bay's to the
                // bay taper) within the wide run's room: LineModel.Joints.cs
                if (tSide == side && t.len >= 0.5f) { fromTapr = true; return JointTaperLength(w, node, side, dw, TaperFloorOn ? Mathf.Max(t.len, FlooredLength(w, dw)) : t.len, t.flags); }
                // "full width at the node" (a junction mouth) that the builder
                // mitres - a lane that opens at a merge, beside the branch
                // that brings it: the shortest taper the class allows
                if (tSide == side && (t.flags & 2) != 0) return FloorOf(w);
            }
            float mph = w.speedKmh > 0 ? w.speedKmh / 1.609344f : w.link ? 35f : ClassMph[Mathf.Clamp(w.cls, 0, 5)];
            float rate = mph <= 40f ? mph * mph / 60f : mph;
            if (TaperFloorOn) return FlooredLength(w, dw);
            return Mathf.Max(FloorOf(w), dw * rate);
        }
        static readonly float[] ClassMph = { 25f, 35f, 40f, 45f, 55f, 65f };
        /// <summary>The taper floors (plan A4 WP-10 item 6): street 15,
        /// arterial 30, freeway 90 m. J1b (TaperFloorOn): every urban street
        /// 30.5 m (MUTCD's 100 ft), freeways 90 m as before.</summary>
        static float FloorOf(CityMap.Edge w) => (w.cls >= 5 || (w.cls == 4 && w.oneway && !w.link)) ? 90f : TaperFloorOn ? TaperUrbanFloorM : (w.link || w.cls >= 2) ? 30f : 15f;

        // ================================================================
        //  J1b, THE TAPER FLOORS (splits2, Phase C; PSX_CITY_TAPERFLOOR)
        // ================================================================
        // MUTCD 11th 3B.12-3B.13 (2009 3B.09-3B.10): a lateral move of W needs
        // L = W S^2/60 to 40 mph and W S from 45 mph; never under 100 ft
        // (30.5 m) urban, 200 ft (61 m) rural; and a smoothstep of W over L
        // has its least radius L^2/(6W), so L >= sqrt(6 W Rmin(S)) keeps it
        // inside Green Book's Rmin at -2 %. The exporter wrote TAPR lengths and
        // SHIFT records at L/2 in places, the street floor was 15 m, and the
        // relays used L/2 at every speed. Now (scope city by default):
        //   * every taper (a TAPR record's own length too) at least
        //     max(floor, r(S) W, sqrt(6 W Rmin(S)));
        //   * the street floor 30.5 m (Charlotte is urban);
        //   * a relay's shifting taper L/2 only to 35 mph, full L from 40;
        //   * a SHIFT record's ease at least the floored length;
        // each still within the room RoomAlong gives (a short room is counted,
        // TaperFloorShort, never squeezed further than before).
        public const float TaperUrbanFloorM = 30.5f;
        static readonly string taperFloorEnv = System.Environment.GetEnvironmentVariable("PSX_CITY_TAPERFLOOR");
        /// <summary>PSX_CITY_TAPERFLOOR=1 on in every scope, =0 off; unset: on under the scope 'city' only.</summary>
        public static bool TaperFloorOn => taperFloorEnv == "1" || (taperFloorEnv != "0" && CityPhaseC);
        public static int TaperFloorRaised, TaperFloorShort;
        static float FlooredLength(CityMap.Edge w, float dw)
        {
            float mph = SpeedMph(w);
            float rate = mph <= 40f ? mph * mph / 60f : mph;
            return Mathf.Max(FloorOf(w), Mathf.Max(dw * rate, Mathf.Sqrt(6f * Mathf.Max(0f, dw) * SplitRminOf(mph))));
        }
        static float SplitRminOf(float mph) => RminAt(mph);
        /// <summary>J1b: the room for a taper, counted (and the first 300 listed) where the floored length
        /// does not fit: listed, never squeezed further than the room.</summary>
        public static readonly List<string> TaperFloorShortLog = new List<string>();
        static float RoomAlongFloor(CityMap map, System.Func<CityMap.Edge, int, int> partner, CityMap.Edge e, int fromNode, int side, bool shift, float want)
        {
            float room = RoomAlong(map, partner, e, fromNode, side, shift);
            if (TaperFloorOn && room < want - 0.5f)
            {
                TaperFloorShort++;
                if (TaperFloorShortLog.Count < 300) TaperFloorShortLog.Add($"e{e.index} '{e.name}' from n{fromNode}: room {room:0.0} m for {want:0.0} m ({(shift ? "shift" : "taper")})");
            }
            return room;
        }

        /// <summary>Where along an edge its tapers start and end (arc
        /// positions), for the builder's sections (every taper end is a
        /// section, and a taper is sectioned densely enough that the eased edge
        /// is faceted within 2 cm).</summary>
        /// <summary>The eased edges' facet limit: 2 cm, or rule 4's 1 cm under PSX_CITY_SMOOTHCURB (c7roads round 4).</summary>
        static float TaperSagM => CityMeshes.SmoothCurbOn ? CityMeshes.SmoothCurbSagM : 0.02f;
        public static void TaperSamples(CityMap.Edge e, float sMin, float sMax, List<float> into)
        {
            if (yaMove != null) YaSamples(e, sMin, sMax, into);
            if (stW != null) StSamples(e, sMin, sMax, into);
            if (beOf != null) BeSamples(e, sMin, sMax, into);
            if (kcSq != null) KcSamples(e, sMin, sMax, into); if (tlSq != null) TlSamples(e, sMin, sMax, into);
            var ez = e.lmEase;
            if (ez == null) return;
            foreach (var z in ez)
            {
                if (z.aux) { AuxSamples(e, z, sMin, sMax, into); continue; }
                if (z.prof != null) { ProfSamples(e, z, sMin, sMax, into); continue; }
                if (z.win != null)
                {
                    for (int q = 0; q < 2; q++)
                    {
                        float t = z.win[2 + q], from = q == 0 ? z.win[0] : z.win[1] - t; if (t <= 0f) continue; float kw = 6f * Mathf.Abs(z.dw) / (t * t), st = Mathf.Sqrt(8f * TaperSagM / Mathf.Max(1e-6f, kw));
                        int nw = Mathf.Max(1, Mathf.CeilToInt(t / Mathf.Max(0.5f, st))); for (int i = 0; i <= nw; i++) { float sv = from + t * i / nw; if (sv > sMin + 0.3f && sv < sMax - 0.3f) into.Add(sv); }
                    }
                    continue;
                }
                // the full-width end, in edge s
                float sEnd = z.fromA ? z.len - z.d0 : e.length - (z.len - z.d0);
                float sJoin = z.fromA ? -z.d0 : e.length + z.d0;
                if (sEnd > sMin + 0.3f && sEnd < sMax - 0.3f) into.Add(sEnd);
                // sagitta of the eased edge: max curvature 6 dw / L^2, chord c
                // gives c^2 k / 8 <= 2 cm
                float run = z.len - z.hold, k = 6f * (z.relay ? z.span : Mathf.Abs(z.dw)) / (run * run);
                float step = k > 1e-6f ? Mathf.Sqrt(8f * TaperSagM / k) : run;
                int n = Mathf.Max(1, Mathf.CeilToInt(run / Mathf.Max(0.5f, step)));
                for (int i = z.hold > 0f ? 0 : 1; i < n; i++)
                {
                    float d = z.hold + run * i / n;
                    float sv = z.fromA ? d - z.d0 : e.length - (d - z.d0);
                    if (sv > sMin + 0.3f && sv < sMax - 0.3f) into.Add(sv);
                }
                if (sJoin > sMin + 0.3f && sJoin < sMax - 0.3f) into.Add(sJoin);
            }
        }

        /// <summary>An aux ease's section positions (roads pass L5): the nose
        /// N, the shoulder ease, the full-width end and the taper (faceted
        /// within 2 cm). The step at N itself is forced by the builder.</summary>
        static void AuxSamples(CityMap.Edge e, in Ease z, float sMin, float sMax, List<float> into)
        {
            float d0 = z.d0, len = e.length; bool fromA = z.fromA; int arm = z.auxArm;
            void At(float x)
            {
                float d = x * arm;
                if (d < d0 - 1e-3f || d > d0 + len + 1e-3f) return;
                float sv = fromA ? d - d0 : len - (d - d0);
                if (sv > sMin + 0.3f && sv < sMax - 0.3f) into.Add(sv);
            }
            At(z.auxD);
            // (forks2) the nose fillet, faceted within the taper's sag
            if (NoseFilletOn && z.auxFilT > 0f)
            {
                float step = Mathf.Clamp(Mathf.Sqrt(8f * TaperSagM * z.auxFilR), 0.5f, 1.5f);
                int n = Mathf.Max(2, Mathf.CeilToInt(z.auxFilT / step));
                for (int i = 1; i <= n; i++) At(z.auxD - z.auxFilT * i / n);
            }
            if (z.auxLs > 1e-3f)
            {
                float k = 6f * Mathf.Abs(z.auxWN - z.auxW) / (z.auxLs * z.auxLs);
                float step = k > 1e-6f ? Mathf.Sqrt(8f * TaperSagM / k) : z.auxLs;
                int n = Mathf.Max(1, Mathf.CeilToInt(z.auxLs / Mathf.Max(0.5f, step)));
                for (int i = 0; i <= n; i++) At(z.auxD - z.auxLs * i / n);
            }
            At(z.auxXF);
            if (z.auxLt > 1e-3f)
            {
                float k = 6f * Mathf.Abs(z.auxW) / (z.auxLt * z.auxLt);
                float step = k > 1e-6f ? Mathf.Sqrt(8f * TaperSagM / k) : z.auxLt;
                int n = Mathf.Max(1, Mathf.CeilToInt(z.auxLt / Mathf.Max(0.5f, step)));
                for (int i = 1; i <= n; i++) At(z.auxXF - z.auxLt * i / n);
            }
        }

        // ================================================================
        //  Paint: the profile's lines, and where each one is drawn
        // ================================================================

        public const byte KEdgeP = 0, KEdgeM = 1, KYellow = 2, KYellowDash = 3, KWhiteDash = 4;
        /// <summary>The narrowest half line (12 cm lines); a layout's own is
        /// <see cref="Layout.half"/> (Q3: at least two texels).</summary>
        public const float PaintHalf = 0.06f;

        /// <summary>One profile's painted lines as its texture carries them -
        /// or, for an EDGE (<see cref="LayoutOf(CityMap.Edge)"/>, roads pass
        /// L2), the lines its line set paints on that profile: m from the
        /// painter's LEFT edge (u = m / W; the left of travel, the ribbon's
        /// plus side), kind, and the texels each one is drawn from (x0..x1 of
        /// texW). An edge line is drawn from a column of its profile's texture
        /// that carries the same paint: <see cref="srcM"/> (= m where the
        /// texture has that very line), or - a broken line whose texture has no
        /// broken line of that colour - from the solid column, cut into 10 ft
        /// dashes by the builder (<see cref="synth"/>).</summary>
        public sealed class Layout
        {
            public float W; public int texW;
            public float[] m; public byte[] kind; public int[] x0, x1;
            public bool twoWay;
            /// <summary>Half a line's width on this profile (Q3), and a
            /// two-way centre yellow's (<see cref="RoadProfiles.YellowHalfOf"/>).</summary>
            public float half, yHalf;
            /// <summary>Where each line's paint is in the texture (m), and
            /// whether it is a broken line cut from a solid column.</summary>
            public float[] srcM; public bool[] synth;
            /// <summary>The profile texture's own layout (this one for a
            /// texture layout), and true when this IS it: the texture's lines,
            /// drawn as one quad where the sections allow.</summary>
            public Layout tex; public bool isDefault;
            /// <summary>Texture layouts: the widest paint-free texel run
            /// (pavement for an edge layout's strips).</summary>
            public int bandLo, bandHi;
            internal Layout flippedCache;
        }
        static Layout[] layouts;

        public static Layout LayoutOf(int profile)
        {
            if (layouts == null) layouts = new Layout[RoadProfiles.Count];
            var l = layouts[profile];
            if (l != null) return l;
            var pr = RoadProfiles.All[profile];
            var ms = new List<float>(); var ks = new List<byte>();
            RoadProfiles.PaintLines(pr, ms, ks);
            l = Build(pr, ms, ks, null);
            l.tex = l; l.isDefault = true;
            // the widest paint-free run of texels: an edge layout's pavement
            int bestLo = 0, bestHi = -1, from = 0;
            for (int j = 0; j <= l.m.Length; j++)
            {
                int to = j < l.m.Length ? l.x0[j] - 1 : l.texW - 1;
                if (to - from > bestHi - bestLo) { bestLo = from; bestHi = to; }
                if (j < l.m.Length) from = l.x1[j] + 1;
            }
            l.bandLo = bestLo; l.bandHi = Mathf.Max(bestLo, bestHi);
            layouts[profile] = l;
            return l;
        }

        /// <summary>A layout from (m, kind) lines, sorted left to right, with
        /// each line's texels; tex null: the texture's own (src = m).</summary>
        static Layout Build(RoadProfiles.Profile pr, List<float> ms, List<byte> ks, Layout tex)
        {
            var idx = new List<int>(); for (int i = 0; i < ms.Count; i++) idx.Add(i);
            idx.Sort((a, b) => ms[a].CompareTo(ms[b]));
            var l = new Layout { W = pr.Width, texW = RoadProfiles.TexWidthOf(pr), twoWay = !pr.oneway, half = RoadProfiles.PaintHalfOf(pr), yHalf = RoadProfiles.YellowHalfOf(pr), tex = tex };
            int n = idx.Count;
            l.m = new float[n]; l.kind = new byte[n]; l.x0 = new int[n]; l.x1 = new int[n];
            l.srcM = new float[n]; l.synth = new bool[n];
            for (int j = 0; j < n; j++)
            {
                float m = ms[idx[j]];
                l.m[j] = m; l.kind[j] = ks[idx[j]];
                l.srcM[j] = m;
                if (tex != null) SourceOf(tex, m, l.kind[j], out l.srcM[j], out l.synth[j]);
                TexelsOf(l, l.srcM[j], SourceKind(tex ?? l, l.srcM[j], l.kind[j]), out l.x0[j], out l.x1[j]);
            }
            return l;
        }

        /// <summary>The texels a line at m covers in its texture (the
        /// painter's test: the texel centre within half of m; a two-way
        /// centre yellow's half is <see cref="Layout.yHalf"/>).</summary>
        public static void TexelsOf(Layout l, float m, byte kind, out int lo, out int hi)
        {
            float half = l.twoWay && (kind == KYellow || kind == KYellowDash) ? l.yHalf : l.half;
            lo = int.MaxValue; hi = int.MinValue;
            int c = Mathf.FloorToInt(m / l.W * l.texW);
            for (int x = c - 4; x <= c + 4; x++)
            {
                if (x < 0 || x >= l.texW) continue;
                float mx = (x + 0.5f) / l.texW * l.W;
                if (Mathf.Abs(mx - m) < half) { lo = Mathf.Min(lo, x); hi = Mathf.Max(hi, x); }
            }
            if (lo > hi) { lo = hi = Mathf.Clamp(c, 0, l.texW - 1); }
        }

        /// <summary>Where the texture carries the paint of a line of this
        /// kind at m: that very line if the texture has it there; else a
        /// column of the same paint (a solid white is the right edge line's,
        /// a solid yellow the double yellow's or a one-way's left edge); a
        /// broken line with no broken column of its colour is cut from the
        /// solid one (synth).</summary>
        static void SourceOf(Layout tex, float m, byte kind, out float src, out bool synth)
        {
            synth = false;
            for (int i = 0; i < tex.m.Length; i++)
                if (tex.kind[i] == kind && Mathf.Abs(tex.m[i] - m) < 1e-3f) { src = tex.m[i]; return; }
            byte want = kind;
            if (kind == KEdgeP && tex.twoWay) want = KEdgeM;                 // white solid
            if (kind == KEdgeM) want = KEdgeM;
            int j = FindKind(tex, want);
            if (j < 0 && kind == KYellowDash) { j = FindKind(tex, KYellow); synth = j >= 0; }
            if (j < 0 && kind == KWhiteDash) { j = FindKind(tex, KEdgeM); synth = j >= 0; }
            if (j < 0 && kind == KYellow && !tex.twoWay) j = FindKind(tex, KEdgeP); // a one-way's left edge is yellow
            src = j >= 0 ? tex.m[j] : m;
        }
        static int FindKind(Layout l, byte kind) { for (int i = 0; i < l.kind.Length; i++) if (l.kind[i] == kind) return i; return -1; }
        /// <summary>The kind of the texture line at m (the paint a source
        /// column carries), or the drawn kind where the texture has none.</summary>
        static byte SourceKind(Layout tex, float m, byte kind)
        {
            for (int i = 0; i < tex.m.Length; i++) if (Mathf.Abs(tex.m[i] - m) < 1e-3f) return tex.kind[i];
            return kind;
        }

        /// <summary>
        /// THE EDGE'S OWN LINES (roads pass L2): its line set (section LSET:
        /// lanes each way, the centre, marked or not) laid out on its profile
        /// by <see cref="RoadProfiles.LinesFor"/>, cached by (profile, nF, nB,
        /// centre, marked). The profile's texture layout itself when the set is
        /// the profile's default - drawn exactly as before.
        /// </summary>
        public static Layout LayoutOf(CityMap.Edge e)
        {
            var tex = LayoutOf(e.profile);
            if (!e.hasLset) return tex;
            var pr = RoadProfiles.All[e.profile];
            RoadProfiles.DefaultSplit(pr, out int dF, out int dB, out int dC);
            bool marked = CityMeshes.LfMarked(e, (e.lsFlags & 1) != 0);   // (LINEFIX-1221: one marking from junction to junction)
            if (marked && e.lsNF == dF && e.lsNB == dB && e.lsCentre == dC && !e.lsHatch) return tex;
            int key = (e.profile << 24) | (e.lsNF << 16) | (e.lsNB << 8) | (e.lsHatch ? 8 : 0) | (e.lsCentre << 1) | (marked ? 1 : 0);
            edgeLayouts ??= new Dictionary<int, Layout>();
            if (edgeLayouts.TryGetValue(key, out var l)) return l;
            var ms = new List<float>(); var ks = new List<byte>();
            RoadProfiles.LinesFor(pr, e.lsNF, e.lsNB, e.lsHatch ? 3 : e.lsCentre, marked, ms, ks);
            l = Build(pr, ms, ks, tex);
            // the same lines as the texture after all (a one-way's split is its own)
            l.isDefault = SameLines(l, tex);
            if (l.isDefault) l = tex;
            edgeLayouts[key] = l;
            return l;
        }
        static Dictionary<int, Layout> edgeLayouts;
        /// <summary>The lines of a road of that profile with that split (no edge has it: a road where some of its lanes are not there yet).</summary>
        static Layout LayoutFor(int profile, int nF, int nB, int centre, bool hatch, bool marked)
        {
            var tex = LayoutOf(profile); var pr = RoadProfiles.All[profile]; RoadProfiles.DefaultSplit(pr, out int dF, out int dB, out int dC);
            if (marked && nF == dF && nB == dB && centre == dC && !hatch) return tex;
            int key = (profile << 24) | (nF << 16) | (nB << 8) | (hatch ? 8 : 0) | (centre << 1) | (marked ? 1 : 0); edgeLayouts ??= new Dictionary<int, Layout>();
            if (edgeLayouts.TryGetValue(key, out var l)) return l;
            var ms = new List<float>(); var ks = new List<byte>(); RoadProfiles.LinesFor(pr, nF, nB, hatch ? 3 : centre, marked, ms, ks);
            l = Build(pr, ms, ks, tex); l.isDefault = SameLines(l, tex); if (l.isDefault) l = tex; edgeLayouts[key] = l; return l;
        }
        static bool SameLines(Layout a, Layout b)
        {
            if (a.m.Length != b.m.Length) return false;
            for (int i = 0; i < a.m.Length; i++) if (a.kind[i] != b.kind[i] || Mathf.Abs(a.m[i] - b.m[i]) > 1e-4f) return false;
            return true;
        }

        /// <summary>The lateral (+ left of a->b, full extents: no taper) of
        /// the middle between the two directions' lanes on a two-way edge -
        /// the double yellow, or the centre of the TWLTL - from its line set
        /// (the lanes' centre, lmOff, on a symmetric one).</summary>
        public static float DividerLat(CityMap.Edge e)
        {
            float plus = e.lmPlus != 0f || e.lmMinus != 0f ? e.lmPlus : e.width * 0.5f;
            int nB; int centre;
            if (e.hasLset) { nB = e.lsNB; centre = e.lsCentre; }
            else { RoadProfiles.DefaultSplit(RoadProfiles.All[e.profile], out _, out nB, out centre); }
            return plus - e.shl - (nB + (centre == 2 ? 0.5f : 0f)) * RoadProfiles.LaneM;
        }

        /// <summary>A layout seen from the other direction of travel: m from
        /// the other edge, the left and right edge lines swapped.</summary>
        static Layout Flipped(Layout l)
        {
            if (l.flippedCache != null) return l.flippedCache;
            int n = l.m.Length;
            var f = new Layout { W = l.W, texW = l.texW, twoWay = l.twoWay, half = l.half, yHalf = l.yHalf, tex = l.tex, isDefault = l.isDefault,
                                 bandLo = l.bandLo, bandHi = l.bandHi,
                                 m = new float[n], kind = new byte[n], x0 = new int[n], x1 = new int[n], srcM = new float[n], synth = new bool[n] };
            for (int j = 0; j < n; j++)
            {
                int i = n - 1 - j;
                f.m[j] = l.W - l.m[i];
                f.kind[j] = l.kind[i] == KEdgeP ? KEdgeM : l.kind[i] == KEdgeM ? KEdgeP : l.kind[i];
                f.x0[j] = l.texW - 1 - l.x1[i]; f.x1[j] = l.texW - 1 - l.x0[i];
                f.srcM[j] = l.W - l.srcM[i]; f.synth[j] = l.synth[i];
            }
            return l.flippedCache = f;
        }

        /// <summary>A painted line where the model draws it: its index in the
        /// layout and its lateral off the OSM line (+ = left of a->b).</summary>
        public struct LineAt { public int k; public float lat; }

        /// <summary>Every line of the edge's profile that the model draws at s,
        /// in the edge's own frame, ordered by lateral ascending (right edge
        /// first). Unsqueezed, unclipped: the builder trims them to what it
        /// draws.</summary>
        public static void LinesAt(CityMap.Edge e, float s, List<LineAt> into)
        {
            if (!TaperLinesOn || e.lmEase == null || PlHas(e)) { LinesAt(e, s, into, null); return; }
            var hid = tlHid ?? (tlHid = new List<LineAt>(8)); LinesAt(e, s, into, hid); if (hid.Count > 0) TaperLinesIn(LayoutOf(e), into, hid);
        }
        /// <summary>(LANES 12-25) ... and in <paramref name="hid"/> the lines that are not painted here (their lane is still opening, or closed already), at their own place.</summary>
        public static void LinesAt(CityMap.Edge e, float s, List<LineAt> into, List<LineAt> hid)
        {
            into.Clear(); hid?.Clear();
            var lay = LayoutOf(e); if (plCount.Count > 0) { if (PlLines(e, s, lay, into, hid)) return; into.Clear(); hid?.Clear(); }   // (LANES 145) LineModel.ProfileLanes.cs
            int n = lay.m.Length;
            // the active taper each side: the largest reduction there
            int zp = -1, zm = -1; float rp = 0f, rm = 0f;
            var ez = e.lmEase;
            if (ez != null)
                for (int i = 0; i < ez.Length; i++)
                {
                    if (ez[i].shift || ez[i].relay || ez[i].aux || ez[i].centreOnly || ez[i].widen) continue;
                    float r = Reduction(e, ez[i], s);
                    if (r <= 1e-4f) continue;
                    if (ez[i].side > 0) { if (r > rp) { rp = r; zp = i; } } else if (r > rm) { rm = r; zm = i; }
                }
            float plus0 = e.lmPlus != 0f || e.lmMinus != 0f ? e.lmPlus : e.width * 0.5f;
            float sh = ShiftAt(e, s);
            float auxP = AuxLineShift(e, s, 1), auxM = AuxLineShift(e, s, -1);
            // (forks2) a ramp's edge line rides its nose fillet
            if (NoseFilletOn && ez != null) { auxP += NoseFilletAt(e, s, 1); auxM += NoseFilletAt(e, s, -1); }
            if (stW != null || beOf != null) { auxP += SplitTaperAt(e, s, 1) + BeExtra(e, s, 1); auxM += SplitTaperAt(e, s, -1) + BeExtra(e, s, -1); }   // (LANES 143) the edge line goes with a split's taper
            for (int k = n - 1; k >= 0; k--)   // m descending = lateral ascending
            {
                float full = plus0 - lay.m[k];
                float lat = full;
                bool ok = true;
                // a relay (L4) first: the line where the two layouts meet ...
                if (ez != null)
                    for (int i = 0; i < ez.Length && ok; i++)
                    {
                        if (!ez[i].relay) continue;
                        float r = Reduction(e, ez[i], s);
                        if (r > 1e-4f) ok &= Shift(e, k, ez[i], r, full, ref lat);
                    }
                // ... then a width taper moves it from THERE toward its partner
                // (from the line's own place where no relay runs: as before)
                float from = lat;
                // of a two-sided pair (Q4) only the lead moves the lines between the edges
                bool interior = lay.kind[k] != KEdgeP && lay.kind[k] != KEdgeM;
                if (ok && zp >= 0 && !(interior && ez[zp].twoRole == 2)) ok &= Shift(e, k, ez[zp], rp, from, ref lat);
                if (ok && zm >= 0 && !(interior && ez[zm].twoRole == 2)) ok &= Shift(e, k, ez[zm], rm, from, ref lat);
                // roads pass L5: the edge line on an aux lane's side rides it
                if (auxP > 0f && lay.kind[k] == KEdgeP) lat += auxP;
                if (auxM > 0f && lay.kind[k] == KEdgeM) lat -= auxM;
                if (ok) into.Add(new LineAt { k = k, lat = lat + sh }); else hid?.Add(new LineAt { k = k, lat = lat + sh });   // the whole layout rides the median taper's shift
            }
            if (kcSq != null) KcLines(e, s, into, hid); if (tlSq != null) TlLines(e, s, into, hid);   // (LANES 144) the lines of a half that gives width to the median
            if (yaMove != null) YaApply(e, lay, s, into);   // (LANES-23) the left edge line off the other carriageway's
            if (CityMeshes.SurveyLanesOn && e.plan != null && into.Count < n) TurnLineIn(e, lay, into);   // (LANES-6) the line of a turn lane that opens here
            // (road-surface round 2) a measured edge's lanes are FITTED into its clear pavement
            if (JunctionMeasures.Fits.Count > 0) JunctionMeasures.FitLines(e, s, lay, into);
            if (CityMeshes.AppStripOn) CityMeshes.AsYellow(e, s, into);   // (MEDIANS-143) beside a strip of concrete between the halves
        }

        /// <summary>Move line k by the taper z at reduction r from
        /// <paramref name="from"/> toward its partner in the narrow layout (or,
        /// a relay, the meeting place); false when it has none (it ends where
        /// the taper reaches full width).</summary>
        static bool Shift(CityMap.Edge e, int k, in Ease z, float r, float from, ref float lat)
        {
            float target = z.partner != null && k < z.partner.Length ? z.partner[k] : float.NaN;
            // (round D, PSX_CITY_JOINTFIX: LineModel.Joints.cs) a lane's own line is painted from where the lane is 3.0 m wide
            if (float.IsNaN(target)) return JointLaneLineAt(z, r);
            lat += (target - from) * (r / z.dw);
            return true;
        }

        /// <summary>Line k's partner in the narrow layout, as a lateral in the
        /// wide edge's frame at the join (the fixed edge in common, the moving
        /// one in by dw), or NaN. Edge lines pair with edge lines; the centre
        /// (yellow) group pairs in order from the fixed edge; the white lines
        /// on the fixed side of the centre pair in order from the fixed edge,
        /// those beyond it in order from the moving edge.</summary>
        static float PartnerLat(CityMap.Edge e, Layout lay, int k, in Ease z)
        {
            var narL = z.narrowLay ?? LayoutOf(Mathf.Clamp(z.narrow, 0, RoadProfiles.Count - 1));
            var nar = z.narrowFlip ? Flipped(narL) : narL;
            float plus = e.lmPlus != 0f || e.lmMinus != 0f ? e.lmPlus : e.width * 0.5f;
            float minus = e.lmPlus != 0f || e.lmMinus != 0f ? e.lmMinus : e.width * 0.5f;
            // the narrow ribbon at the join, laterals in the wide frame
            // anchored on the FIXED side (the narrow layout's width may differ
            // from W - dw): its left (plus) edge in the wide frame
            float nLeft = z.side > 0 ? -minus + nar.W : plus;
            float nLat(float m) => nLeft - m;
            byte kind = lay.kind[k];
            // the MOVING side's edge line rides its edge (its shoulder in from
            // it): the fixed side need not be the same on every edge a taper
            // runs on through (another change on that side at a joint), the
            // moving edge is (the taper runs on only while it is)
            if (kind == KEdgeP && z.side > 0) { int j = Find(nar, KEdgeP, 0); return j < 0 ? float.NaN : (plus - z.dw) - nar.m[j]; }
            if (kind == KEdgeM && z.side < 0) { int j = Find(nar, KEdgeM, 0); return j < 0 ? float.NaN : -(minus - z.dw) + (nar.W - nar.m[j]); }
            if (kind == KEdgeP) { int j = Find(nar, KEdgeP, 0); return j < 0 ? float.NaN : nLat(nar.m[j]); }
            if (kind == KEdgeM) { int j = Find(nar, KEdgeM, 0); return j < 0 ? float.NaN : nLat(nar.m[j]); }
            if (z.coin)
            {
                // a line the narrow piece has too (within 0.3 m) stays; one that it has not but that lies on the narrow
                // piece's MOVING edge line - the line of the lane that opens or ends - rides with that edge (MUTCD: a
                // lane line starts / ends where its lane's taper does, not at the full-width section); else it ends
                float own = plus - lay.m[k], best = 0.3f, at = float.NaN;
                for (int i = 0; i < nar.m.Length; i++)
                {
                    if (nar.kind[i] == KEdgeP || nar.kind[i] == KEdgeM) continue;
                    float d = Mathf.Abs(nLat(nar.m[i]) - own);
                    if (d <= best) { best = d; at = nLat(nar.m[i]); }
                }
                if (float.IsNaN(at))
                {
                    int j = Find(nar, z.side > 0 ? KEdgeP : KEdgeM, 0);
                    if (j >= 0)
                    {
                        float edgeAt = z.side > 0 ? (plus - z.dw) - nar.m[j] : -(minus - z.dw) + (nar.W - nar.m[j]);
                        if (Mathf.Abs(edgeAt - own) <= 0.3f) at = own;           // it IS the line at the edge: it stays put
                        else if (Mathf.Abs(edgeAt - own) <= RoadProfiles.LaneM + 0.3f)
                        {
                            // the lane line next to the moving edge: is it the nearest line of the wide layout to that edge?
                            float nearest = float.MaxValue;
                            for (int i = 0; i < lay.m.Length; i++)
                            {
                                if (lay.kind[i] == KEdgeP || lay.kind[i] == KEdgeM) continue;
                                nearest = Mathf.Min(nearest, Mathf.Abs(edgeAt - (plus - lay.m[i])));
                            }
                            if (Mathf.Abs(Mathf.Abs(edgeAt - own) - nearest) < 0.01f) at = edgeAt;
                        }
                    }
                }
                return at;
            }
            if (z.twoRole != 0)
            {
                // BOTH EDGES (Q4): the narrow layout sits in by each side's dw,
                // its centre on the wide one's; lines pair by kind from the
                // centre outward (the lanes each direction adds are its OUTER
                // ones). The second ease of the pair moves nothing between the edges.
                float dwPlus = z.side > 0 ? z.dw : z.dwOther;
                float t2 = PairFromCentre(lay, k, nar, plus - dwPlus);
                return z.twoRole == 2 && !float.IsNaN(t2) ? plus - lay.m[k] : t2;
            }
            // distance from the FIXED edge, for the wide line and the narrow ones
            bool fixedPlus = z.side < 0;
            float WideD(int i) => fixedPlus ? lay.m[i] : lay.W - lay.m[i];
            float NarD(int i) => fixedPlus ? nar.m[i] : nar.W - nar.m[i];
            float wideCentre = CentreD(lay, fixedPlus), narCentre = CentreD(nar, fixedPlus);
            bool yellow = kind == KYellow || kind == KYellowDash;
            // the group: same kind, and for white lines the same side of the centre
            bool wBeyond = !yellow && lay.twoWay && WideD(k) > wideCentre;
            var wl = new List<int>(); var nl = new List<int>();
            for (int i = 0; i < lay.m.Length; i++)
                if (lay.kind[i] == kind && (yellow || !lay.twoWay || (WideD(i) > wideCentre) == wBeyond)) wl.Add(i);
            for (int i = 0; i < nar.m.Length; i++)
                if (nar.kind[i] == kind && (yellow || !nar.twoWay || (NarD(i) > narCentre) == wBeyond)) nl.Add(i);
            // order: from the fixed edge, or (whites beyond the centre) from the moving edge
            if (wBeyond && !z.outer) { wl.Sort((a, b) => WideD(b).CompareTo(WideD(a))); nl.Sort((a, b) => NarD(b).CompareTo(NarD(a))); }
            else { wl.Sort((a, b) => WideD(a).CompareTo(WideD(b))); nl.Sort((a, b) => NarD(a).CompareTo(NarD(b))); }
            int rank = wl.IndexOf(k);
            if (rank < 0 || rank >= nl.Count) return float.NaN;
            return nLat(nar.m[nl[rank]]);
        }

        /// <summary>Line k of <paramref name="lay"/> against the narrow layout
        /// whose left edge is at <paramref name="nLeft"/> (the wide frame): its
        /// partner's lateral, or NaN. Yellows of a kind pair in order when both
        /// have as many; white lines on each side of the centre pair by their
        /// order from it.</summary>
        static float PairFromCentre(Layout lay, int k, Layout nar, float nLeft)
        {
            byte kind = lay.kind[k];
            if (kind == KYellow || kind == KYellowDash)
            {
                var a = new List<int>(); var b = new List<int>();
                for (int i = 0; i < lay.m.Length; i++) if (lay.kind[i] == kind) a.Add(i);
                for (int i = 0; i < nar.m.Length; i++) if (nar.kind[i] == kind) b.Add(i);
                int r = a.IndexOf(k);
                return a.Count != b.Count || r < 0 ? float.NaN : nLeft - nar.m[b[r]];
            }
            float cw = YellowMid(lay), cn = YellowMid(nar);
            bool plusSide = lay.m[k] < cw;
            var wl = new List<int>(); var nl = new List<int>();
            for (int i = 0; i < lay.m.Length; i++) if (lay.kind[i] == kind && (lay.m[i] < cw) == plusSide) wl.Add(i);
            for (int i = 0; i < nar.m.Length; i++) if (nar.kind[i] == kind && (nar.m[i] < cn) == plusSide) nl.Add(i);
            wl.Sort((x, y) => Mathf.Abs(lay.m[x] - cw).CompareTo(Mathf.Abs(lay.m[y] - cw)));
            nl.Sort((x, y) => Mathf.Abs(nar.m[x] - cn).CompareTo(Mathf.Abs(nar.m[y] - cn)));
            int rank = wl.IndexOf(k);
            return rank < 0 || rank >= nl.Count ? float.NaN : nLeft - nar.m[nl[rank]];
        }

        static int Find(Layout l, byte kind, int nth)
        {
            for (int i = 0; i < l.kind.Length; i++) if (l.kind[i] == kind && nth-- == 0) return i;
            return -1;
        }

        /// <summary>Distance from the fixed edge to the centre (yellow) group's
        /// middle; a one-way layout's is past its far edge.</summary>
        static float CentreD(Layout l, bool fixedPlus)
        {
            if (!l.twoWay) return float.MaxValue;
            float lo = float.MaxValue, hi = float.MinValue;
            for (int i = 0; i < l.m.Length; i++)
                if (l.kind[i] == KYellow || l.kind[i] == KYellowDash)
                {
                    float d = fixedPlus ? l.m[i] : l.W - l.m[i];
                    lo = Mathf.Min(lo, d); hi = Mathf.Max(hi, d);
                }
            return lo <= hi ? 0.5f * (lo + hi) : l.W * 0.5f;
        }
    }
}
