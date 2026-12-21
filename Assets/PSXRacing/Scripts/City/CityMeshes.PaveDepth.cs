using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    public static partial class CityMeshes
    {
        // =====================================================================
        //  PAVEMENT HAS DEPTH (ROADS-3, owner 2026-12-20, the third time: "many
        //  seams in the asphalt, especially parking lots ... have no depth.
        //  Just pixel thin ... Uneven surfaces are realistic. Razor thin asphalt
        //  that you can see under isnt." and "Roads had depth because I
        //  specifically requested it and I saw it in game. Was it removed?").
        //  Baked into the tiles, so an environment switch only:
        //  PSX_CITY_PAVEDEPTH=1 on, 0 = the picture of PC134. Settable (the
        //  editor's before / after rebuilds the tiles between).
        // =====================================================================

        /// <summary>PSX_CITY_PAVEDEPTH (0 = as PC134).</summary>
        public static bool PaveDepthOn = System.Environment.GetEnvironmentVariable("PSX_CITY_PAVEDEPTH") == "1";

        /// <summary>PSX_CITY_LOTEDGE (ROADS-3B): a lot's open edge (grass or bare
        /// ground beside it, no walk, apron, road or other lot) gets a kerb or a
        /// lip of the ground. 0 = as PC134 (the asphalt a decal on the land).</summary>
        public static bool LotEdgeOn = System.Environment.GetEnvironmentVariable("PSX_CITY_LOTEDGE") == "1";

        /// <summary>A step no taller than this always takes the road slab's face (RoadSlab.cs).</summary>
        const float PaveStepFaceM = 0.06f;
        /// <summary>A sheet's edge standing this little over the pavement past it is a lap,
        /// not a step (a fan's FanProudM 12 mm over a ribbon; a lot or an aisle a few mm
        /// over the next sheet): welded down onto that pavement (<see cref="WeldLaps"/>).</summary>
        const float LapMaxM = 0.015f, LapMinM = 0.0005f;
        public static int lapEdges, lapVerts;

        /// <summary>A lot's piece into its bucket. Under PSX_CITY_PAVEDEPTH each vertex takes the drawn
        /// land's own height there (<see cref="LatticeY"/>, the ground mesh's triangle): pieces cut by
        /// different passes (a lot, the gap between two lots, a lot cut along an apron) met along a lattice
        /// diagonal 3-6 mm apart, a lot lapping a lot (ROADS-3B audit: 4.3 km on 20 tiles).</summary>
        static void EmitLotFlat(Bucket bk, List<Vector3> piece, Vector3 o, bool stall)
        {
            if (PaveDepthOn && lotMapFor != null)
                for (int k = 0; k < piece.Count; k++) { var p = piece[k]; piece[k] = new Vector3(p.x, LatticeY(lotMapFor, p.x + o.x, p.z + o.z), p.z); }
            EmitFlat(bk, piece, o, stall);
        }

        static bool RoadNearLot(float x, float z)
        {
            var q = new Vector2(x, z);
            return OnBand(q) || OnFan(q) || (lotMapFor != null && ApronAt(lotMapFor, x, z));
        }

        // ------------------------------------------------------------------
        //  CLASS B, THE LAPS (ROADS-3B; owner: "many seams in the asphalt ...
        //  Just pixel thin"). Two paved sheets that are one slab in the world
        //  (an aisle in its lot, lot beside lot, a lot at its apron or street, a
        //  ribbon's end under a fan's mouth) met with one standing 2-12 mm over
        //  the other: a riser face that tall reads as a pixel line, and a
        //  millimetre of air shows under it from a low eye. The proud sheet's
        //  edge is brought down onto the pavement past (the height taken up
        //  across its first triangles inside), every copy of that vertex in the
        //  road buckets alike, so the two meet on one plane: a flush joint
        //  (the slab's join face closes the crack under it).
        // ------------------------------------------------------------------
        static readonly Dictionary<long, Vector2> lapSnap = new Dictionary<long, Vector2>();   // plan key -> (y was, y now)
        static long LapKey(Vector3 v) => ((long)Mathf.RoundToInt(v.x * 2000f) << 32) ^ (uint)Mathf.RoundToInt(v.z * 2000f);

        static float LapPast(Vector3 P, Vector2 nrm, float d)
        {
            float y = roadGrid.Between(P.x + nrm.x * d, P.z + nrm.y * d, P.y - LapMaxM, P.y - LapMinM);
            if (y == float.NegativeInfinity) return float.NaN;
            // nothing level with it or over it there (then it is a join, not a lap)
            if (roadGrid.Between(P.x + nrm.x * d, P.z + nrm.y * d, P.y - LapMinM + 0.0001f, P.y + 0.05f) > float.NegativeInfinity) return float.NaN;
            return y;
        }

        static void WeldLaps()
        {
            lapEdges = lapVerts = 0;
            if (!PaveDepthOn) return;
            lapSnap.Clear();
            for (int ei = 0; ei < skirtOpen.Count && ei < skirtOpenOwn.Count; ei++)
            {
                var (_, _, nrm, bi) = skirtOpen[ei];
                var (ga, gb) = skirtOpenOwn[ei];
                if (bi >= skirtSheets.Count) continue;
                var bk = skirtSheets[bi];
                int la = ga - openSheetOff[bi], lb = gb - openSheetOff[bi];
                if (la < 0 || lb < 0 || la >= bk.v.Count || lb >= bk.v.Count) continue;
                Vector3 A = bk.v[la], B = bk.v[lb];
                if (PlanD2(A, B) < 0.0004f) continue;
                // a lap along its whole length: pavement 0.5-15 mm under it just past, at the middle too
                var M = (A + B) * 0.5f;
                if (slabProbeAt.x > -1e8f && slabProbeLog != null && Vector2.Distance(new Vector2(M.x + slabFor.origin.x, M.z + slabFor.origin.z), slabProbeAt) < 4f)
                    slabProbeLog.Add($"LAP PROBE ({A.x + slabFor.origin.x:0.00},{A.y:0.000},{A.z + slabFor.origin.z:0.00})-({B.x + slabFor.origin.x:0.00},{B.y:0.000},{B.z + slabFor.origin.z:0.00}) nrm ({nrm.x:0.00},{nrm.y:0.00}) mid {LapPast(M, nrm, 0.02f):0.0000} A {LapPast(A, nrm, 0.003f):0.0000} B {LapPast(B, nrm, 0.003f):0.0000} below2cm {roadGrid.Between(M.x + nrm.x * 0.02f, M.z + nrm.y * 0.02f, M.y - 0.05f, M.y + 0.05f):0.0000}");
                float sM = LapPast(M, nrm, 0.02f);
                if (float.IsNaN(sM)) continue;
                // a lot's own edge is left as it is: brought down, it opened a slot under the lot's next piece
                // (the quarter's see-under at lots 21 -> 365 m)
                if (lotMapFor != null && LotPaved(lotMapFor, new Vector2(M.x + slabFor.origin.x - nrm.x * 0.3f, M.z + slabFor.origin.z - nrm.y * 0.3f))) continue;
                // each end onto the pavement just past it; where none is found there (a corner another
                // sheet meets) by the middle's own drop
                float sA = LapPast(A, nrm, 0.003f), sB = LapPast(B, nrm, 0.003f);
                if (float.IsNaN(sA)) sA = A.y - (M.y - sM);
                if (float.IsNaN(sB)) sB = B.y - (M.y - sM);
                lapEdges++;
                foreach (var (P, s) in new[] { (A, sA), (B, sB) })
                {
                    long k = LapKey(P);
                    if (!lapSnap.TryGetValue(k, out var was) || s < was.y) lapSnap[k] = new Vector2(P.y, s);
                }
            }
            if (lapSnap.Count == 0) return;
            foreach (var bk in skirtSheets)
                for (int i = 0; i < bk.v.Count; i++)
                {
                    var v = bk.v[i];
                    if (!lapSnap.TryGetValue(LapKey(v), out var sn) || Mathf.Abs(v.y - sn.x) > 0.001f) continue;
                    bk.v[i] = new Vector3(v.x, sn.y, v.z);
                    lapVerts++;
                }
        }

        // ------------------------------------------------------------------
        //  CLASS C, A LOT ON OPEN LAND (ROADS-3B). A lot laid on the land's own
        //  plane against grass or bare ground read as a decal. A real lot ends at
        //  a kerb, or the ground comes up over its edge. Where no road, walk,
        //  apron or other lot lies within 4.5 m outside its ring: a large lot
        //  (3,000 m2 box, or within 1.5 km of Uptown) a kerb 0.15 m tall and wide
        //  in the pavement concrete; a smaller one a lip of the ground, 50-80 mm
        //  over the asphalt at 0.1 m out, back down to the land 0.9 m out, its
        //  height and reach wandering metre by metre.
        // ------------------------------------------------------------------
        public static int lotKerbM, lotLipM;
        const float LotKerbH = 0.15f, LotKerbW = 0.15f;

        static void AddQuad(Bucket bk, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 want, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
        {
            int v0 = bk.v.Count;
            bk.v.Add(a); bk.v.Add(b); bk.v.Add(c); bk.v.Add(d);
            bk.uv.Add(ua); bk.uv.Add(ub); bk.uv.Add(uc); bk.uv.Add(ud);
            bool flip = Vector3.Dot(Vector3.Cross(b - a, c - a), want) < 0f;   // front: Cross(b-a, c-a) toward the eye, as the island curb
            if (!flip) { bk.t.Add(v0); bk.t.Add(v0 + 1); bk.t.Add(v0 + 2); bk.t.Add(v0); bk.t.Add(v0 + 2); bk.t.Add(v0 + 3); }
            else { bk.t.Add(v0); bk.t.Add(v0 + 2); bk.t.Add(v0 + 1); bk.t.Add(v0); bk.t.Add(v0 + 3); bk.t.Add(v0 + 2); }
            ProvHook?.Invoke(bk, bk.t, bk.t.Count - 6);
        }

        static float Wander(float x, float z, int salt)
        {
            uint h = (uint)(Mathf.FloorToInt(x * 0.7f) * 73856093) ^ (uint)(Mathf.FloorToInt(z * 0.7f) * 19349663) ^ (uint)(salt * 83492791);
            h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
            return (h & 0xFFFF) / 65535f;
        }

        static void EmitLotEdges(CityMap map, Bucket curb, Vector3 o, Vector2 min)
        {
            var grass = buckets[(int)Slot.Ground];
            // (a winding probe: which way the island code's quads face)
            foreach (int li in tileLots)
            {
                var lot = map.lots[li];
                if (lot.ring == null || lot.ring.Length < 3) continue;
                // the outer ring, and the holes the ground shows in (a building's plot: kind 0), outward = away from the asphalt
                for (int ri = -1; ri < lot.holes.Length; ri++)
                {
                if (ri >= 0 && lot.holeKind[ri] != 0) continue;
                var r = ri < 0 ? lot.ring : lot.holes[ri];
                if (r == null || r.Length < 3) continue;
                float area2 = 0f;
                for (int a = r.Length - 1, c = 0; c < r.Length; a = c++) area2 += r[a].x * r[c].y - r[c].x * r[a].y;
                float sgn = (area2 > 0f ? 1f : -1f) * (ri < 0 ? 1f : -1f);
                var lc = new Vector2(0.5f * (lot.box.x + lot.box.z), 0.5f * (lot.box.y + lot.box.w));
                bool kerb = (lot.box.z - lot.box.x) * (lot.box.w - lot.box.y) >= 3000f || Vector2.Distance(lc, map.uptown) < 1500f;
                for (int a = r.Length - 1, c = 0; c < r.Length; a = c++)
                {
                    var d = r[c] - r[a]; float L = d.magnitude; if (L < 0.05f) continue;
                    var t = d / L; var n = new Vector2(t.y, -t.x) * sgn;   // out of the lot
                    int k = Mathf.Max(1, Mathf.CeilToInt(L / 0.5f));
                    for (int j = 0; j < k; j++)
                    {
                        var p = r[a] + d * (j / (float)k); var q = r[a] + d * ((j + 1) / (float)k);
                        var m = (p + q) * 0.5f;
                        if (m.x < min.x || m.x >= min.x + TileSize || m.y < min.y || m.y >= min.y + TileSize) continue;
                        // open land outside: no road, apron or lot within 1.5 m
                        bool open = true;
                        foreach (float dd in new[] { 0.3f, 1.5f })
                        {
                            var po = m + n * dd;
                            if (RoadNearLot(po.x, po.y) || LotPaved(map, po)) { open = false; break; }
                        }
                        if (!open) continue;
                        float yp = LatticeY(map, p.x, p.y), yq = LatticeY(map, q.x, q.y);
                        Vector3 P = new Vector3(p.x - o.x, yp, p.y - o.z), Q = new Vector3(q.x - o.x, yq, q.y - o.z);
                        Vector3 N = new Vector3(n.x, 0f, n.y);
                        float s0 = Vector2.Distance(r[a], p), s1 = Vector2.Distance(r[a], q);
                        if (kerb)
                        {
                            Vector3 up = Vector3.up * LotKerbH, dn = Vector3.down * 0.05f, w = N * LotKerbW;
                            var U0 = new Vector2(s0 / 6f, 0f); var U1 = new Vector2(s1 / 6f, 0f); var T0 = new Vector2(s0 / 6f, 0.035f); var T1 = new Vector2(s1 / 6f, 0.035f);
                            AddQuad(curb, P + dn, P + up, Q + up, Q + dn, -N, U0, T0, T1, U1);                   // the face to the lot
                            AddQuad(curb, P + up, P + up + w, Q + up + w, Q + up, Vector3.up, T0, U0, U1, T1);   // the top
                            AddQuad(curb, P + w + dn, P + w + up, Q + w + up, Q + w + dn, N, U0, T0, T1, U1);     // the back, into the land
                            lotKerbM++;
                        }
                        else
                        {
                            // the lip: up 50-80 mm at 0.08-0.14 m out, down to 1 cm under the land at 0.8-1.0 m out
                            float hP = 0.05f + 0.03f * Wander(p.x, p.y, li), hQ = 0.05f + 0.03f * Wander(q.x, q.y, li);
                            float cP = 0.08f + 0.06f * Wander(p.x, p.y, li + 7), cQ = 0.08f + 0.06f * Wander(q.x, q.y, li + 7);
                            float fP = 0.8f + 0.2f * Wander(p.x, p.y, li + 13), fQ = 0.8f + 0.2f * Wander(q.x, q.y, li + 13);
                            Vector3 Pc = P + N * cP + Vector3.up * hP, Qc = Q + N * cQ + Vector3.up * hQ;
                            Vector3 Pf = P + N * fP, Qf = Q + N * fQ;
                            Pf.y = LatticeY(map, Pf.x + o.x, Pf.z + o.z) - 0.01f; Qf.y = LatticeY(map, Qf.x + o.x, Qf.z + o.z) - 0.01f;
                            Vector3 P0 = P + Vector3.down * 0.02f, Q0 = Q + Vector3.down * 0.02f;
                            Vector2 G(Vector3 v) => GroundUV(false, v.x + o.x, v.z + o.z);
                            AddQuad(grass, P0, Pc, Qc, Q0, -N + Vector3.up * 0.3f, G(P0), G(Pc), G(Qc), G(Q0));     // the short face to the lot
                            AddQuad(grass, Pc, Pf, Qf, Qc, Vector3.up, G(Pc), G(Pf), G(Qf), G(Qc));                   // back down to the land
                            lotLipM++;
                        }
                    }
                }
                }
            }
        }

        static bool LotPaved(CityMap map, Vector2 q) => LotsOn && map.lots != null && LotPavementAt(map, q) >= 0;
    }
}
