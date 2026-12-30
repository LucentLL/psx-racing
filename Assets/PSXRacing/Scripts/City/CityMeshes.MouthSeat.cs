using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// A SIDE STREET'S MOUTH ON THE THROUGH ROAD'S EDGE (GROUND 145, 2026-12-26). A side street that comes in at a slant ends far from the crossing's middle, with one corner already on the edge of the wide road
    /// it meets. Every street is level across, at its own height at its own station: Shamrock Drive's corner lay 7.4 in above Eastway Drive's outer lane beside it, (3846.8, 5787.3), and at the other side of the
    /// crossing 7.4 in below, (3802.1, 5817.3): an edge 6 to 13 yards long across the lanes. That corner has the through road's height now, the street's other corner keeps its own, and the difference runs
    /// out along the street, an inch in 8 ft (S-curve, 20 ft at least, 66 ft at most). The street's edge line, its curb, walk, crossing paint and drain are all laid from these sections and corners: they follow.
    /// Nothing moves in plan: the stop line stays where it is.
    /// NOT where the difference is over 12 in, not at a bridge, a tunnel, a railroad or a ramp, not where the street would lean 8 % and more at its mouth (it takes what fits), not where a slip lane lies on the edge that would move, not on the piece between a divided road's halves, not at the junctions of ClNamed.
    /// PSX_CITY_MOUTHSEAT=1 (OFF: as PC144).
    /// </summary>
    public static partial class CityMeshes
    {
        public static bool MouthSeatOn = System.Environment.GetEnvironmentVariable("PSX_CITY_MOUTHSEAT") != "0";
        const float MtMostM = 0.3048f, MtLeastM = 0.0254f, MtLeastStoredM = 0.0508f, MtLeanMax = 0.08f, MtRunPerM = 100f, MtRunMinM = 6.1f, MtRunMaxM = 20.1f, MtRunGrade = 0.025f, MtAtM = 2f, MtReachM = 4f, MtRailM = 8f, MtInsideM = 3f, MtThrough = -0.85f, MtAcrossM = 40f;

        /// <summary>One end of a street: where its ribbon ends (m from the node), what its two corners there are moved by (minus: the L vertex, plus: the R one), and how far the difference runs out.</summary>
        public struct MtSeat { public float row, far, dm, dp, run; public int by; }
        static readonly Dictionary<long, MtSeat> mtSeats = new Dictionary<long, MtSeat>(); static float[] mtFor;   // (under a lock; by edge and end; anew when the map's heights are)

        /// <summary>Streets whose mouth stays as it was: moved, the check over the whole city found one step more or a higher one beside it (North Sutton Road, South McDowell Street, Statesville Avenue, Brook Road).</summary>
        static readonly HashSet<int> MtKept = new HashSet<int> { 5165, 5985, 6411, 21493 };
        static float MtRow(Trims trims, CityMap.Edge e, bool atA)
        {
            var b = JunctionSurfaces.AtNode(atA ? e.a : e.b); if (b != null && b.rowOf.TryGetValue(e.index, out float r)) return r; return atA ? trims.atA[e.index] : trims.atB[e.index];
        }
        static MtSeat MtAt(CityMap map, Trims trims, CityMap.Edge e, bool atA)
        {
            float row = MtRow(trims, e, atA), far = MtRow(trims, e, !atA); long key = ((long)e.index << 1) | (atA ? 0L : 1L);
            lock (mtSeats)
            {
                if (!ReferenceEquals(mtFor, map.nodeY)) { mtSeats.Clear(); mtFor = map.nodeY; }
                if (mtSeats.TryGetValue(key, out var z) && z.row == row && z.far == far) return z;
                z = MtSolve(map, trims, e, atA, row, far, out _); mtSeats[key] = z; return z;
            }
        }

        /// <summary>What the two corners at this end of a street are moved by (none: zeros, and why).</summary>
        static MtSeat MtSolve(CityMap map, Trims trims, CityMap.Edge e, bool atA, float row, float far, out string why)
        {
            var z = new MtSeat { row = row, far = far, by = -1 }; why = "no street";
            if (e.a == e.b || e.link || e.bridge || e.tunnel || e.cls >= 5 || e.stY == null || e.stY.Length == 0 || e.length < 12f || row < 0.5f || row >= e.length) return z;
            why = "kept: the check found it worse moved"; if (MtKept.Contains(e.index)) return z;
            int n = atA ? e.a : e.b; if (!CityParts.Here(map.nodes[n])) { why = "no finished place"; return z; } var built = JunctionSurfaces.AtNode(n); var cl = built == null ? trims.ClusterOfNode(n) : null; IEnumerable<int> nodes = built != null ? (IEnumerable<int>)built.nodes : cl != null ? cl.nodes : new[] { n };
            why = "no crossing"; if (trims.Internal(e.index) || (built != null && built.inside.Contains(e.index)) || trims.BranchAt(e, n) >= 0 || ClHere(map, n)) return z;
            var inSet = new HashSet<int>(nodes); var arms = new List<(CityMap.Edge e, bool a, Vector2 d)>(6);
            foreach (int m in inSet) foreach (int ei in map.nodeEdges[m])
            {
                var E = map.edges[ei]; if (E.a == E.b || E.stY == null || E.stY.Length == 0 || (inSet.Contains(E.a) && inSet.Contains(E.b))) continue; bool a = E.a == m; float r = Mathf.Min(MtRow(trims, E, a) + 2f, E.length); arms.Add((E, a, (a ? E.TangentAt(r) : -E.TangentAt(E.length - r)).normalized));
            }
            if (arms.Count < 3) return z; Vector2 mine = Vector2.zero; foreach (var a in arms) if (a.e == e && a.a == atA) mine = a.d; if (mine == Vector2.zero) return z;
            int own = -1; float od = MtThrough; for (int i = 0; i < arms.Count; i++) { if (arms[i].e == e) continue; float dot = Vector2.Dot(arms[i].d, mine); if (dot < od) { od = dot; own = i; } }   // (the street goes on over there)
            float s0 = atA ? row : e.length - row, y0 = e.YAt(s0); var P = e.PointAt(s0); var right = RightAt(map, trims, e, s0, out float widen); LineModel.Extents(e, s0, out float eM, out float eP); eM *= widen; eP *= widen; if (eM + eP < 2.5f) return z; float wide = eM + eP; why = "no greater road's edge at a corner";
            float dM = 0f, dP = 0f, rank = e.cls * 100f + wide; bool over = false;
            for (int side = -1; side <= 1; side += 2)
            {
                var q = side < 0 ? P - right * eM : P + right * eP; float best = 0f, bestOut = 99f;
                for (int gi = 0; gi < arms.Count; gi++)
                {
                    var G = arms[gi]; if (G.e == e || gi == own || G.e.link || G.e.cls >= 5 || G.e.tunnel) continue; if (!string.IsNullOrEmpty(e.name) && G.e.name == e.name) continue;   // (its own other half)
                    int to = -1; float gd = MtThrough; for (int k = 0; k < arms.Count; k++) { if (k == gi || arms[k].e == e || arms[k].e.link) continue; float dot = Vector2.Dot(arms[k].d, G.d); if (dot < gd) { gd = dot; to = k; } } if (to < 0) continue;   // (not a road that goes through)
                    LineModel.Extents(G.e, G.a ? 0f : G.e.length, out float gm, out float gp); if (own >= 0 ? G.e.cls * 100f + gm + gp < rank + 2f : G.e.cls < e.cls) continue;
                    // along it, and along what it goes on as
                    var H = G.e; bool ha = G.a; float gone = 0f;
                    for (int hop = 0; hop < 4 && gone < 80f; hop++)
                    {
                        CityElevation.ProjectOn(H, q, out float s); float d = ha ? s : H.length - s;
                        if (d <= 0.02f) break;
                        if (d < H.length - 0.02f || hop == 3)
                        {
                            if (d >= H.length - 0.02f) break; var nrm = LineModel.SectionLeft(H, s); LineModel.Extents(H, s, out float hm, out float hp); float lat = Vector2.Dot(q - H.PointAt(s), nrm), outM = Mathf.Max(lat - hp, -lat - hm); if (outM > MtReachM) break;
                            if (H.bridge || H.tunnel || H.ElevatedAt(s)) { over = true; break; } float dy = H.YAt(s) - y0; if (Mathf.Abs(dy) > MtMostM) { over = true; break; }
                            if (outM < bestOut) { bestOut = outM; best = dy * (1f - Mathf.Clamp01((outM - MtAtM) / (MtReachM - MtAtM))); z.by = H.index; } break;
                        }
                        gone += H.length; int nx = ha ? H.b : H.a; if (map.nodeEdges[nx].Count > 4) break; var hd = ha ? H.TangentAt(H.length) : -H.TangentAt(0f); CityMap.Edge on = null; float bd = 0.9f; bool oa = false;
                        foreach (int ei in map.nodeEdges[nx]) { var E = map.edges[ei]; if (E == H || E == e || E.a == E.b || E.link || E.stY == null || E.stY.Length == 0) continue; bool a = E.a == nx; float dot = Vector2.Dot(a ? E.TangentAt(0f) : -E.TangentAt(E.length), hd); if (dot > bd) { bd = dot; on = E; oa = a; } }
                        if (on == null) break; H = on; ha = oa;
                    }
                }
                if (side < 0) dM = best; else dP = best;
            }
            if (over) { why = "over 12 in, or a bridge"; return z; }
            if (Mathf.Max(Mathf.Abs(dM), Mathf.Abs(dP)) < (built != null ? MtLeastStoredM : MtLeastM)) {   // (a stored crossing is filled anew as a whole: its paving rose 0.6 in at the nose of Queens Road's median, a lip, for 1.6 in at a corner: not for less than 2 in)
                 if (z.by >= 0) why = "under an inch"; return z; }
            float lean = Mathf.Abs(dM - dP) / wide; if (lean > MtLeanMax) { float f = MtLeanMax / lean; dM *= f; dP *= f; }
            float most = Mathf.Max(Mathf.Abs(dM), Mathf.Abs(dP)), room = e.length - row - far - 1f, run = Mathf.Min(Mathf.Clamp(most * MtRunPerM, MtRunMinM, MtRunMaxM), room); if (run < MtRunMinM || most / run > MtRunGrade) { why = "no room to run out"; return z; }
            float sEnd = atA ? row + run + 2f : e.length - row - run - 2f; Vector2 lo = P, hi = P;
            for (int k = 0; k <= 12; k++) { float s = Mathf.Clamp(Mathf.Lerp(atA ? 0f : e.length, sEnd, k / 12f), 0f, e.length); if (e.ElevatedAt(s)) { why = "a bridge"; return z; } var p = e.PointAt(s); lo = Vector2.Min(lo, p); hi = Vector2.Max(hi, p); }
            var rails = new List<(Vector2 a, Vector2 b)>(); CityRail.TracksNear(lo - Vector2.one * 20f, hi + Vector2.one * 20f, rails, true);
            foreach (var t in rails) for (int k = 0; k <= 24; k++) if (DistToSeg(e.PointAt(Mathf.Clamp(Mathf.Lerp(atA ? 0f : e.length, sEnd, k / 24f), 0f, e.length)), t.a, t.b) < MtRailM + 0.5f * wide) { why = "a railroad"; return z; }
            if (MtLaneBeside(map, e, atA, row, run, eM, eP, inSet, dM, dP)) { why = "a slip lane beside it"; return z; }
            if (MtAcross(map, e, n, z.by)) { why = "a piece across a divided road"; return z; }
            why = null; z.dm = dM; z.dp = dP; z.run = run; return z;
        }
        /// <summary>The short piece between the two halves of a divided road is no side street: its edges are the median's opening, paved by the median's builder on both sides (Hemby Road between the halves of Providence Road, 62 ft: (4779.2, -17077.4) got a step of 2.5 in).</summary>
        static bool MtAcross(CityMap map, CityMap.Edge e, int n, int by)
        {
            if (by < 0 || e.length > MtAcrossM || string.IsNullOrEmpty(map.edges[by].name)) return false; string nm = map.edges[by].name;
            foreach (int ei in map.nodeEdges[e.a == n ? e.b : e.a]) if (ei != e.index && map.edges[ei].name == nm) return true; return false;
        }
        /// <summary>Does a slip lane, or a road that leaves this one, lie on the street's edge where it would move? Its paving ties to the street's old edge (EmitBranch), and the step would only change its place: at Lawyers Road and
        /// Albemarle Road 5.4 in between the street and its slip lane, (8526.9, 2040.1). Such a mouth keeps its height.</summary>
        static bool MtLaneBeside(CityMap map, CityMap.Edge e, bool atA, float row, float run, float eM, float eP, HashSet<int> inSet, float dM, float dP)
        {
            var at = new List<Vector2>(48); Vector2 lo = Vector2.one * float.MaxValue, hi = -lo;
            for (float d = row; d <= row + run; d += 1f)
            {
                float s = Mathf.Clamp(atA ? d : e.length - d, 0f, e.length); var p = e.PointAt(s); var r = LineModel.SectionLeft(e, s); if (Mathf.Abs(dM) >= MtLeastM) at.Add(p - r * eM); if (Mathf.Abs(dP) >= MtLeastM) at.Add(p + r * eP); lo = Vector2.Min(lo, p); hi = Vector2.Max(hi, p);
            }
            var segs = new HashSet<int>(); map.EdgeSegsInRect(lo - Vector2.one * 20f, hi + Vector2.one * 20f, segs); var had = new HashSet<int>();
            foreach (int sg in segs)
            {
                var o = map.edges[sg >> 12]; if (o == e || !had.Add(o.index) || o.a == o.b || o.bridge || o.tunnel || o.stY == null || o.stY.Length == 0 || inSet.Contains(o.a) || inSet.Contains(o.b)) continue;
                foreach (var q in at)
                {
                    CityElevation.ProjectOn(o, q, out float s); if (s <= 0.05f || s >= o.length - 0.05f) continue; LineModel.Extents(o, s, out float oM, out float oP); float lat = Vector2.Dot(q - o.PointAt(s), LineModel.SectionLeft(o, s));
                    if (Mathf.Max(lat - oP, -lat - oM) < (o.link ? 0.5f : -0.5f)) return true;
                }
            }
            return false;
        }

        /// <summary>What the street's surface is moved by at a station (u 0: its L vertex, 1: its R one).</summary>
        static float MtDy(CityMap map, Trims trims, CityMap.Edge e, float s, float u)
        {
            if (!MouthSeatOn || trims == null || map.nodeY == null || e.stY == null || e.stY.Length == 0) return 0f; float y = 0f;
            for (int end = 0; end < 2; end++)
            {
                var z = MtAt(map, trims, e, end == 0); if (z.run <= 0f) continue; float d = (end == 0 ? s : e.length - s) - z.row; if (d >= z.run) continue;
                y += (d >= 0f ? 1f - LineModel.Smooth(d / z.run) : Mathf.Max(0f, 1f + d / Mathf.Max(z.row, 0.1f))) * Mathf.Lerp(z.dm, z.dp, u);
            }
            return y;
        }
        /// <summary>The same at a distance left of the street's line (m).</summary>
        public static float MtDyAt(CityMap map, Trims trims, CityMap.Edge e, float s, float lat) { if (!MouthSeatOn || map.nodeY == null || trims == null) return 0f; LineModel.Extents(e, s, out float eM, out float eP); return MtDy(map, trims, e, s, eM + eP > 0.1f ? Mathf.Clamp01((lat + eM) / (eM + eP)) : 0.5f); }

        static void MtSection(CityMap map, Trims trims, CityMap.Edge e, float s, ref Section sec)
        {
            if (sec.collapsed || sec.zoneEnd || sec.elev) return; if (!(sec.clippedIn && sec.innerSide < 0)) sec.L.y += MtDy(map, trims, e, s, 0f); if (!(sec.clippedIn && sec.innerSide > 0)) sec.R.y += MtDy(map, trims, e, s, 1f);
        }
        /// <summary>Sections along the run-out, or its curve would be cut short between two far ones.</summary>
        static void MtStations(CityMap map, Trims trims, CityMap.Edge e, float sMin, float sMax, List<float> S)
        {
            if (map.nodeY == null || e.stY == null || e.stY.Length == 0) return;
            for (int end = 0; end < 2; end++)
            {
                var z = MtAt(map, trims, e, end == 0); if (z.run <= 0f) continue;
                for (int i = 1; i <= 8; i++) { float d = z.row + z.run * i / 8f, s = end == 0 ? d : e.length - d; if (s <= sMin + 0.3f || s >= sMax - 0.3f) continue; int k = 0; while (k < S.Count && S[k] < s) k++; if ((k < S.Count && S[k] - s < 0.4f) || (k > 0 && s - S[k - 1] < 0.4f)) continue; S.Insert(k, s); }
            }
        }
        /// <summary>The crossing's own corners: a moved street's two, and what is laid along its edges between them and the middle, less with every foot.</summary>
        static void MtRing(CityMap map, Trims trims, List<FanArm> arms, Vector3 origin, List<FanCorner> ring)
        {
            if (map.nodeY == null) return;
            foreach (var A in arms)
            {
                var e = map.edges[A.edge]; if (e.stY == null || e.stY.Length == 0) continue; bool atA = e.a == A.node; var z = MtAt(map, trims, e, atA); if (z.run <= 0f) continue;
                for (int i = 0; i < ring.Count; i++)
                {
                    var c = ring[i]; if (c.edge != A.edge) continue; var q = new Vector2(c.pos.x + origin.x, c.pos.z + origin.z); CityElevation.ProjectOn(e, q, out float s); if (!c.extra) s = atA ? z.row : e.length - z.row;
                    LineModel.Extents(e, s, out float eM, out float eP); float lat = Vector2.Dot(q - e.PointAt(s), LineModel.SectionLeft(e, s)), off = Mathf.Max(0f, Mathf.Max(lat - eP, -lat - eM)); if (!c.extra) off = 0f;
                    float dy = MtDyAt(map, trims, e, s, lat) * Mathf.Max(0f, 1f - off / MtInsideM); if (dy == 0f) continue; c.pos.y += dy; c.yArm += dy; ring[i] = c;
                }
            }
        }
        // The land at a moved corner: the tile that lays the crossing lays its corner's walk and verge as far as they go, over the tile's border too, but knew only the islands within 2 m of it:
        // at Shamrock Drive its verge stood an inch over the pavement of the island's tile, now that this lies lower. It knows the islands at a moved corner now, as far as it lays.
        static readonly List<Vector2> mtNear = new List<Vector2>(); static readonly HashSet<int> mtSegs = new HashSet<int>(); const float MtLandM = 50f, MtLandByM = 3f;
        static void MtGather(CityMap map, Trims trims, Vector2 min, Vector2 max)
        {
            mtNear.Clear(); if (!MouthSeatOn || map.nodeY == null) return; mtSegs.Clear(); map.EdgeSegsInRect(min - Vector2.one * (MtLandM + 10f), max + Vector2.one * (MtLandM + 10f), mtSegs); var had = new HashSet<int>();
            foreach (int sg in mtSegs)
            {
                var e = map.edges[sg >> 12]; if (!had.Add(e.index) || e.stY == null || e.stY.Length == 0 || e.a == e.b) continue;
                for (int end = 0; end < 2; end++) { var z = MtAt(map, trims, e, end == 0); if (z.run <= 0f) continue; float s = end == 0 ? z.row : e.length - z.row; var p = e.PointAt(s); var r = RightAt(map, trims, e, s, out float w); LineModel.Extents(e, s, out float eM, out float eP); mtNear.Add(p - r * (eM * w)); mtNear.Add(p + r * (eP * w)); }
            }
        }
        /// <summary>How far outside its border a tile knows this land.</summary>
        static float MtReach(Vector2 lo, Vector2 hi) { foreach (var q in mtNear) if (q.x > lo.x - MtLandByM && q.x < hi.x + MtLandByM && q.y > lo.y - MtLandByM && q.y < hi.y + MtLandByM) return MtLandM; return 2f; }
        /// <summary>Does this edge of the asphalt round an island lie within the run-out of a moved mouth?</summary>
        static bool MtRunsBy(Vector3 a, Vector3 b)
        {
            if (!MouthSeatOn || mtNear.Count == 0) return false; float r = MtRunMaxM + MtReachM; var p = new Vector2(a.x, a.z); var q = new Vector2(b.x, b.z);
            foreach (var m in mtNear) if (DistToSeg(m, p, q) < r) return true; return false;
        }
        /// <summary>A long edge of that asphalt along such a street: a point every 2 1/2 ft on the street's own height (straight from end to end it lay 1.2 in over the curve beside the curb of Statesville Avenue, (-1713.4, 6051.2)).</summary>
        static void MtOnRoad(Vector3 a, Vector3 b, float L, List<(float t, Vector3 p)> on)
        {
            int m = Mathf.CeilToInt(L / 0.75f);
            for (int k = 1; k < m; k++) { var w = Vector3.Lerp(a, b, k / (float)m); if (MsRoadAt(new Vector2(w.x, w.z), w.y, 0.05f, out float y) && Mathf.Abs(y - w.y) > 0.004f && Mathf.Abs(y - w.y) < 0.3f) { w.y = y; on.Add((L * k / m, w)); } }
        }
        /// <summary>A stored piece of asphalt within the run-out of a moved mouth: it has the height of the city it was measured on, and Ardsley Road's, by the median of Queens Road West (-1297.7, 1745.8), let 22 square feet of grass through. It takes the height of the asphalt round it (MendSeat).</summary>
        static bool MtMendNear(MendItem it, int tx, int tz)
        {
            if (!MouthSeatOn || mtNear.Count == 0) return false; float bx = tx * TileSize, bz = tz * TileSize, r = MtRunMaxM + MtReachM;
            foreach (var q in mtNear) foreach (var v in it.p) { float dx = v.x + bx - q.x, dz = v.z + bz - q.y; if (dx * dx + dz * dz < r * r) return true; }
            return false;
        }
        /// <summary>Does this chord of a crossing's outline start or end at a moved street?</summary>
        static bool MtSeated(CityMap map, Trims trims, FanCorner a, FanCorner b)
        {
            if (!MouthSeatOn || map.nodeY == null) return false;
            for (int k = 0; k < 2; k++) { var c = k == 0 ? a : b; if (c.edge < 0) continue; var e = map.edges[c.edge]; if (e.stY == null || e.stY.Length == 0) continue; if ((e.a == c.node && MtAt(map, trims, e, true).run > 0f) || (e.b == c.node && MtAt(map, trims, e, false).run > 0f)) return true; }
            return false;
        }
        /// <summary>The surfaces out of the stored plan: their rows on the moved corners, filled again. (Once, when every junction of the map is in place.)</summary>
        static void MtStored(CityMap map, Trims trims, List<JunctionSurfaces.Built> built)
        {
            MtStoredN = MtStoredRefused = 0; if (map.nodeY == null) return;
            foreach (var b in built)
            {
                if (!b.Solved || b.res.rowR == null) continue; var r = b.res; float[] yR = null, yL = null;
                for (int i = 0; i < r.arms.Count; i++)
                {
                    var a = r.arms[i]; var e = map.edges[a.id]; if (!b.rowOf.ContainsKey(a.id)) continue; var z = MtAt(map, trims, e, a.fromA); if (z.run <= 0f) continue; yR ??= (float[])r.yR.Clone(); yL ??= (float[])r.yL.Clone();
                    yL[i] += a.fromA ? z.dp : z.dm; yR[i] += a.fromA ? z.dm : z.dp;
                }
                if (yR == null) continue; var keep = (r.yR, r.yL, r.quad, r.qc, r.warp, r.rise, r.cut); r.yR = yR; r.yL = yL; var holes = new List<List<Vector2>>(r.holes); int nh = holes.Count; var hk = r.holeKind; var kerb = r.holeKerb; bool ok = JunctionOutline.FitRows(r) == null, lean = JunctionOutline.Lean; float floor = JunctionOutline.LeanFloorM;
                if (ok) { JunctionOutline.Lean = true; JunctionOutline.LeanFloorM = 2.5f; try { ok = JunctionOutline.Refill(r, new List<Vector2>(r.outline), holes); } finally { JunctionOutline.Lean = lean; JunctionOutline.LeanFloorM = floor; } }
                if (ok) { if (r.holes.Count == nh) { r.holeKind = hk; r.holeKerb = kerb; } b.floor = null; MtStoredN++; continue; }
                (r.yR, r.yL, r.quad, r.qc, r.warp, r.rise, r.cut) = keep; MtStoredRefused++;
                foreach (var a in r.arms) lock (mtSeats) { long key = ((long)a.id << 1) | (a.fromA ? 0L : 1L); if (mtSeats.TryGetValue(key, out var z)) { z.dm = z.dp = z.run = 0f; mtSeats[key] = z; } }   // (the street keeps its height with it)
            }
        }
        public static int MtStoredN, MtStoredRefused;

        /// <summary>(tools) Every mouth on a greater road's edge: moved, or why not. PSX_GM_MOUTHSEAT=file.</summary>
        public static List<string> MtTell(CityMap map, Trims trims)
        {
            var ci = System.Globalization.CultureInfo.InvariantCulture; var o = new List<string> { "edge\tnode\tx\tz\tstreet\tby\tgreater\tstored\tminus_cm\tplus_cm\twide\trow\trun\twhy" };
            foreach (var e in map.edges) for (int end = 0; end < 2; end++)
            {
                if (e.a == e.b || e.stY == null || e.stY.Length == 0) continue; int n = end == 0 ? e.a : e.b; if (map.nodeEdges[n].Count < 3 && trims.ClusterOfNode(n) == null) continue; float row = MtRow(trims, e, end == 0); var z = MtSolve(map, trims, e, end == 0, row, MtRow(trims, e, end != 0), out string why); if (z.by < 0 && why != "over 12 in, or a bridge") continue;
                var k = MtAt(map, trims, e, end == 0); var p = e.PointAt(end == 0 ? row : e.length - row); o.Add(string.Format(ci, "{0}\t{1}\t{2:0.0}\t{3:0.0}\t{4}\t{5}\t{6}\t{7}\t{8:0.0}\t{9:0.0}\t{10:0.0}\t{11:0.0}\t{12:0.0}\t{13}", e.index, n, p.x, p.y, e.name, z.by, z.by >= 0 ? map.edges[z.by].name : "", JunctionSurfaces.AtNode(n) != null ? 1 : 0, 100f * z.dm, 100f * z.dp, e.width, row, k.run, why ?? (k.run > 0f ? "moved" : "refused by the stored surface")));
            }
            return o;
        }
    }
}
