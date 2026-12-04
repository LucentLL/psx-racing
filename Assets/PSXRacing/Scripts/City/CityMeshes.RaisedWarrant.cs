using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  ROAD KERBS ROUND 3 (12-04): THE GROUND WARRANT (PSX_CITY_RAISED=1).
    //  A barrier the span plan puts on the GROUND (sf.rail; not on a deck, not a bridge approach, not on a retaining
    //  face, not a wedge) because the graded land falls away stood wherever DropFrom found a critical fall (the OLD
    //  threshold: RoadsideRules.IsCriticalFall - more than 1.5 m within WarrantReachM 5 m, steeper than 1V:3H, on the
    //  finished surface). Now it stands only where:
    //    fast roads (class 3+: primary, trunk, motorway, and their links): the land within 4 m of the edge lies more
    //      than 1.5 m below it; slower streets (class 0-2): more than 2.5 m;
    //    any class: another road's pavement more than 1 m below within 6 m, or the squeeze's own step to a
    //      neighbour (as before). Water and railways are not tested (no railway layer; water not read here).
    //  A warranted ground run is then made 20 m or more: gaps under 15 m of open roadside joined, a lone short run
    //  grown both ways over open roadside. Its ends are planned as before (sloped, or a W-beam terminal).
    //  The DEVICE is unchanged: the span plan's W-beam runs (CityMeshes.Bridges.cs WBeamEligible) already turn a
    //  ground rail into steel where they can; what stays concrete is a parapet's sloped continuation or a rail next
    //  to a deck or retaining face.
    // ======================================================================
    public static partial class CityMeshes
    {
        public const float RaisedFastFallM = 1.5f, RaisedSlowFallM = 2.5f, RaisedFallReachM = 4f, RaisedRoadBelowReachM = 6f;
        public const float RaisedRunMinM = 20f, RaisedRunJoinM = 15f;
        /// <summary>Totals since load (census only): ground rail span metres and spans by road class 0-5, [0] the old
        /// rule's, [1] kept by the warrant; removed spans whose land 1 m out lies over 0.3 m below the edge.</summary>
        public static readonly double[,] RaisedGroundM = new double[6, 2];
        public static readonly int[,] RaisedGroundSpans = new int[6, 2];
        public static int RaisedFaceLeft;

        static bool RaisedGroundWarrant(CityMap map, Trims trims, TileMeshes tm, CityMap.Edge e, Section A, Section B, int side, bool stepWarrant)
        {
            int cls = Mathf.Clamp(e.cls, 0, 5);
            bool fast = cls >= 3;
            float need = fast ? RaisedFastFallM : RaisedSlowFallM;
            float worst = 0f, face = 0f; bool roadBelow = false;
            var o = tm.origin;
            Vector2 mid = default;
            for (int q = 0; q < 3; q++)
            {
                float t = q * 0.5f;
                var ed = Vector3.Lerp(A.Edge(side), B.Edge(side), t);
                var outw = Vector2.Lerp(A.Out(side), B.Out(side), t);
                if (outw.sqrMagnitude < 1e-6f) continue;
                outw.Normalize();
                var p = new Vector2(ed.x + o.x, ed.z + o.z);
                if (q == 1) mid = p;
                for (float d = 1f; d <= RaisedFallReachM + 0.01f; d += 1f)
                {
                    var g = p + outw * d;
                    float fall = ed.y - LatticeY(map, g.x, g.y);
                    worst = Mathf.Max(worst, fall);
                    if (d <= 1.01f) face = Mathf.Max(face, fall);
                }
                GatherNear(map, p, p, RaisedRoadBelowReachM + 1f);
                float run = ClearRun(map, trims, p, outw, ed.y, RaisedRoadBelowReachM, out float otherY);
                if (run < RaisedRoadBelowReachM && ed.y - otherY > 1f) roadBelow = true;
            }
            bool keep = stepWarrant || roadBelow || worst > need;
            if (RaisedCensusOn)
            {
                float len = Vector2.Distance(new Vector2(A.Edge(side).x, A.Edge(side).z), new Vector2(B.Edge(side).x, B.Edge(side).z));
                bool mine = mid.x >= tileOrigin.x && mid.x < tileOrigin.x + TileSize && mid.y >= tileOrigin.z && mid.y < tileOrigin.z + TileSize;
                if (mine)
                {
                    lock (RaisedGroundM)
                    {
                        RaisedGroundM[cls, 0] += len; RaisedGroundSpans[cls, 0]++;
                        if (keep) { RaisedGroundM[cls, 1] += len; RaisedGroundSpans[cls, 1]++; }
                        else if (face > 0.3f) RaisedFaceLeft++;
                    }
                    RaisedEndAt(mid, keep ? (fast ? 'K' : 'k') : (face > 0.3f ? 'v' : fast ? 'X' : 'x'));
                }
            }
            return keep;
        }

        /// <summary>Per side: ground rail runs (a rail not on a deck, approach or retaining face) joined across gaps of open
        /// roadside under RaisedRunJoinM and grown to RaisedRunMinM over open roadside.</summary>
        static void RaisedGroundRuns(CityMap.Edge e, int n, int w0, int w1)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                bool Ground(int i) { if (i < 1 || i >= n) return false; var f = spanFlags[i]; var s = f[side]; return s.rail && !f.elev && !f.approach && !s.retain; }
                bool Open(int i)
                {
                    if (i < 1 || i >= n) return false;
                    var f = spanFlags[i]; var s = f[side];
                    return f.decided && !f.elev && !f.approach && !f.wedge && !f.skip && !s.gap && !s.union && !s.rail && !s.cut && !s.median && !s.retain
                           && !sections[i - 1].collapsed && !sections[i].collapsed && sections[i - 1].Strip(side) < 0f && sections[i].Strip(side) < 0f;
                }
                void Mark(int i) { var f = spanFlags[i]; var s = f[side]; s.rail = true; f[side] = s; spanFlags[i] = f; }
                int last = -1;
                for (int i = 1; i < n; i++)
                {
                    if (!Ground(i)) continue;
                    if (last >= 1 && i > last + 1 && sections[i - 1].s - sections[last].s < RaisedRunJoinM)
                    {
                        bool all = true;
                        for (int j = last + 1; j < i; j++) if (!Open(j)) { all = false; break; }
                        if (all) for (int j = last + 1; j < i; j++) Mark(j);
                    }
                    last = i;
                }
                int k = 1;
                while (k < n)
                {
                    if (!Ground(k)) { k++; continue; }
                    int r0 = k; while (k < n && Ground(k)) k++;
                    int r1 = k - 1;
                    float len = sections[r1].s - sections[r0 - 1].s;
                    int lo = r0 - 1, hi = r1 + 1; bool grew = true;
                    while (len < RaisedRunMinM && grew)
                    {
                        grew = false;
                        if (Open(hi)) { Mark(hi); len += sections[hi].s - sections[hi - 1].s; hi++; grew = true; if (len >= RaisedRunMinM) break; }
                        if (Open(lo)) { Mark(lo); len += sections[lo].s - sections[lo - 1].s; lo--; grew = true; }
                    }
                    k = Mathf.Max(k, hi);
                }
            }
        }
    }
}
