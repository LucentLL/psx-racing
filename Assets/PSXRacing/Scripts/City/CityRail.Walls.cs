using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// (MEDIANS-1222) A TRACK ON A FILL WITH NO ROOM FOR A SLOPE STANDS BETWEEN RETAINING WALLS. The light rail climbs to its bridges in
    /// North Tryon Street's median: a slope of 1 in 1.5 from 4 m up needs 6 m, the carriageway begins 3 m from the track. The
    /// earthwork is not laid inside the roads' plan (CityMeshes.RailEarthTri), so of such a slope single faces were left standing with the
    /// sky between them (Harris Boulevard, University City Boulevard; Norfolk Southern's bridge at 36th Street). There the real line
    /// runs between concrete walls: the wall's face stands at the formation's edge, down to the ground, its top just over the ballast.
    /// WHERE is decided by the map alone (the solved track, the ground beside it, the roads' pavement), so two tiles agree: the slope
    /// would reach a road's pavement, two pieces farther to each side, gaps of up to five pieces closed. The side toward a track of
    /// the same bank has none. It is of the abutment's own concrete, 0.3 m thick at the
    /// top; a face in the barriers' mesh 4 cm behind the drawn one is what a car meets.
    /// Baked into the tiles: PSX_CITY_RAILWALL=1 (OFF: as before, vertex for vertex).
    /// </summary>
    public static partial class CityRail
    {
        public static bool WallsOn = System.Environment.GetEnvironmentVariable("PSX_CITY_RAILWALL") != "0";
        const float WallFaceM = FormHalf, WallThickM = 0.3f, WallTopM = 0f, WallFootM = 0.6f, WallNeedM = 0.6f, WallLowM = 0.3f, WallSolidM = 0.04f, WallByRoadM = 3.2f;
        const int WallGrow = 2, WallClose = 5;
        /// <summary>Tools: metres of wall face laid since load.</summary>
        public static float StatWallM;
        /// <summary>The tile's hook (CityMeshes.Rail.cs): the face a car meets, from a to b (each its foot and its top), just behind the drawn one.</summary>
        public static System.Action<Vector2, Vector2, float, float, float, float, Vector2> WallSolid;
        /// <summary>One upright face in the abutments' own concrete (the structure atlas, its form lines upright, the same scale).</summary>
        static void WallFace(Vector2 a, Vector2 b, float a0, float a1, float b0, float b1, Vector2 outw, float u0, float u1)
        {
            float V(float y, float lo) => Mathf.Lerp(BandWall.x, BandWall.y, Mathf.Clamp01((y - lo) / Mathf.Max(3f, Mathf.Max(a1 - a0, b1 - b0))));
            Quad(P(a, a1), P(b, b1), P(b, b0), P(a, a0), new Vector3(outw.x, 0f, outw.y), new Vector2(u0, V(a1, a0)), new Vector2(u1, V(b1, b0)), new Vector2(u1, BandWall.x), new Vector2(u0, BandWall.x));
        }

        /// <summary>How high the formation stands over the ground beside it at a station: the map's height, or the road's where one lies close by (the
        /// ground there is laid to the road).</summary>
        static float WallH(Way w, int i, float sg)
        {
            float g = sg > 0f ? w.gl[i] : w.gr[i];
            if (rMap != null) { Roads(rMap, w.p[i] + w.nrm[i] * (sg * (FormHalf + 0.1f)), out _, out float past, out float ry, out float deck, out _); if (past < WallByRoadM && float.IsNaN(deck)) g = Mathf.Min(g, ry); }
            return w.tor[i] - TorOverBed - BedRise - g;
        }

        /// <summary>Would the slope of a fill at station i, on this side, come down on a road or its sidewalk, or within a metre of the pavement? (There the
        /// slope was thrown away, or halved again and again until an upright face of earth was left, or it buried the walk.)</summary>
        static bool NoRoom(Way w, int i, float sg)
        {
            float h; if (rMap == null || (h = WallH(w, i, sg)) < WallNeedM) return false;
            float far = Mathf.Min(h, ShoulderMaxM) * EarthRun + 0.3f, F = w.tor[i] - TorOverBed - BedRise, g = sg > 0f ? w.gl[i] : w.gr[i];
            for (float o = 0.1f; ; o = Mathf.Min(o + 0.5f, far))
            {
                var q = w.p[i] + w.nrm[i] * (sg * (FormHalf + o)); Roads(rMap, q, out int ei, out float past, out _, out float deck, out _, out float s);
                if (Wall2On && CityParts.Here(w.p[i])) { if (float.IsNaN(deck) && past < Mathf.Max(Wall2RoomM, WallKeep(q, ei, s)) || OutlineAt != null && OutlineAt(rMap, q)) return true; if (o >= far) return false; continue; }
                if (past < WallByRoadM && float.IsNaN(deck) && past < WallKeep(q, ei, s)) return true;
                if (o >= far || (past > WallByRoadM && F - o / EarthRun <= g)) return false;
            }
        }
        /// <summary>(GROUND 12-30, PSX_CITY_RAILWALL2, off unless 1) Grass stood upright before the light rail's walls (University City Boulevard and W.T. Harris at North Tryon, 281 m2 against 9). A lane plan that lies to
        /// one side of its street's line gave the bank's road test its larger half on BOTH sides (CityMap.Edge.PaveHalf): a road over the tracks where none is, and the bank was halved four times, to an upright face, while the wall rule read the
        /// drawn pavement and saw room. With the switch the bank's test takes each side's own width (CityMeshes.RailBuildK), and a wall stands wherever the slope's foot would come within 2.5 m of a road or onto a surveyed crossing.</summary>
        public static readonly bool Wall2On = System.Environment.GetEnvironmentVariable("PSX_CITY_RAILWALL2") != "0";
        const float Wall2RoomM = 2.5f;
        /// <summary>Is this point on a surveyed crossing's pavement (the outline file: the same answer in every tile)?</summary>
        public static System.Func<CityMap, Vector2, bool> OutlineAt;
        /// <summary>How near a bank's foot may come to this road's pavement here: a metre, or the walk's width and its kerb.</summary>
        static float WallKeep(Vector2 q, int ei, float s)
        {
            if (ei < 0) return 0f; var e = rMap.edges[ei]; Vector2 t = e.TangentAt(s), d = q - e.PointAt(s);
            float wk = CityMeshes.PlannedWalkW(rMap, e, t.x * d.y - t.y * d.x > 0f ? 1 : -1, s); return Mathf.Max(1f, wk > 0f ? wk + 0.4f : 0f);
        }
        /// <summary>Places kept as they were for PC139 (the coordinator, 12-23): West Charlotte Avenue, whose road is drawn a lane too wide (LANES cures it, then the
        /// slope has its room). East Charlotte Avenue was seen from the seat with the neighbour tiles and is in. PSX_CITY_RAILWALL_ALL=1: with every wall.</summary>
        static readonly (Vector2 at, float r, string road)[] wallSkip = System.Environment.GetEnvironmentVariable("PSX_CITY_RAILWALL_ALL") == "1" ? new (Vector2, float, string)[0]
            : new[] { (new Vector2(-18211f, 12625f), 170f, "West Charlotte Avenue") };
        static bool WallSkipped(Vector2 p) { foreach (var k in wallSkip) if ((p - k.at).sqrMagnitude < k.r * k.r) return true; return false; }
        static bool WallFill(Way w, int i) => i >= 0 && i < w.n && w.st[i] == StDress && w.st[i + 1] == StDress && !DeckPiece(w, i);

        /// <summary>Does the piece from station i to i + 1 stand on a wall on this side (sg +1: along its normal)?</summary>
        static bool WallPiece(Way w, int i, float sg)
        {
            if (!WallsOn || w.kind == KTram || i < 0 || i >= w.n) return false;
            var a = sg > 0f ? w.wallL : w.wallR;
            if (a == null)
            {
                a = new bool[w.n]; var raw = new bool[w.n];
                for (int k = 0; k < w.n; k++) raw[k] = WallFill(w, k) && (NoRoom(w, k, sg) || NoRoom(w, k + 1, sg));
                for (int k = 0; k < w.n; k++) if (raw[k]) for (int q = Mathf.Max(0, k - WallGrow); q <= Mathf.Min(w.n - 1, k + WallGrow); q++) a[q] = true;
                for (int k = 0, last = -1; k < w.n; k++) if (a[k]) { if (last >= 0 && k - last > 1 && k - last - 1 <= WallClose) for (int q = last + 1; q < k; q++) a[q] = true; last = k; }
                for (int k = 0; k < w.n; k++) a[k] &= !WallSkipped(w.p[k]) && WallFill(w, k) && Mathf.Max(WallH(w, k, sg), WallH(w, k + 1, sg)) > WallLowM;
                if (EarthWatch.z > 0f) for (int k = 0; k < w.n; k++) if (EarthWatched(new Vector3(w.p[k].x, 0f, w.p[k].y)))
                { Roads(rMap, w.p[k] + w.nrm[k] * (sg * (FormHalf + 0.1f)), out int we, out float wp, out float wy, out float wd, out _); Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture, "[wall] way {0} st {1} side {2} ({3:0.0}, {4:0.0}) state {5} F {6:0.00} ground {7:0.00} height {8:0.00} road e{9} past {10:0.00} y {11:0.00} deck {12:0.00} no room {13} deck piece {14} wall {15}", w.id, k, sg > 0f ? "L" : "R", w.p[k].x, w.p[k].y, w.st[k], w.tor[k] - TorOverBed - BedRise, sg > 0f ? w.gl[k] : w.gr[k], WallH(w, k, sg), we, wp, wy, wd, NoRoom(w, k, sg), DeckPiece(w, k), a[k])); }
                if (sg > 0f) w.wallL = a; else w.wallR = a;
            }
            return a[i];
        }

        /// <summary>The ground at the wall's foot between two stations: the lowest of three readings of what is drawn, or the map's.</summary>
        static float WallFoot(Way w, Stn S, float sg, float F)
        {
            float g = DrawnSurfaceY != null ? DrawnSurfaceY(S.p + S.n * (sg * (WallFaceM + 0.12f)), F + 0.3f) : float.NaN;
            float m = sg > 0f ? S.gl : S.gr; return (float.IsNaN(g) ? m : Mathf.Min(g, m)) - WallFootM;
        }

        /// <summary>One piece's wall on one side: its face, its top, its inner face over the ballast's foot; where the next piece has a slope
        /// again, the slope's end is closed (an upright face over its section).</summary>
        static void LayWall(Way w, Stn A, Stn B, int pc, float sg, Ext ea, Ext eb)
        {
            T = T0;
            float FA = A.tor - TorOverBed - BedRise, FB = B.tor - TorOverBed - BedRise, tA = FA + BedRise + WallTopM, tB = FB + BedRise + WallTopM, inn = WallFaceM - WallThickM;
            float gA = WallFoot(w, A, sg, FA), gB = WallFoot(w, B, sg, FB), u0 = A.s / StructRepM, u1 = B.s / StructRepM; Vector2 oA = A.p + A.n * (sg * WallFaceM), oB = B.p + B.n * (sg * WallFaceM), iA = A.p + A.n * (sg * inn), iB = B.p + B.n * (sg * inn), outw = (A.n + B.n) * sg;
            WallFace(oA, oB, Mathf.Min(gA, FA - 0.1f), tA, Mathf.Min(gB, FB - 0.1f), tB, outw, u0, u1);
            WallFace(iA, iB, FA - 0.1f, tA, FB - 0.1f, tB, -outw, u0, u1);
            float vt = BandWall.x + (BandWall.y - BandWall.x) * 0.1f; Quad(P(iA, tA), P(iB, tB), P(oB, tB), P(oA, tA), Vector3.up, new Vector2(u0, vt), new Vector2(u1, vt), new Vector2(u1, BandWall.x), new Vector2(u0, BandWall.x));
            if (WallSolid != null) { Vector2 back = outw.normalized * WallSolidM; WallSolid(oA - back, oB - back, Mathf.Min(gA, FA - 0.1f), tA - WallSolidM, Mathf.Min(gB, FB - 0.1f), tB - WallSolidM, outw); }
            StatWallM += Vector2.Distance(oA, oB);
            for (int end = 0; end < 2; end++)
            {
                int o = end == 0 ? pc - 1 : pc + 1; var S = end == 0 ? A : B; if (S.i != (end == 0 ? pc : pc + 1) || (o >= 0 && o < w.n && WallPiece(w, o, sg))) continue;
                float g = end == 0 ? gA : gB, F = end == 0 ? FA : FB, t = end == 0 ? tA : tB; var along = (B.p - A.p).normalized * (end == 0 ? -1f : 1f); Vector2 q0 = end == 0 ? iA : iB, q1 = end == 0 ? oA : oB;
                WallFace(q0, q1, Mathf.Min(g, F - 0.1f), t, Mathf.Min(g, F - 0.1f), t, along, 0f, WallThickM / StructRepM);   // the wall's own end
                if (!WallFill(w, o)) continue; var e = end == 0 ? ea : eb; float r = sg > 0f ? e.rL : e.rR, y = sg > 0f ? e.yL : e.yR; if ((sg > 0f ? e.kL : e.kR) != 1 || r < WallFaceM + 0.05f) continue;
                WallFace(q1, S.p + S.n * (sg * r), Mathf.Min(g, y - 0.4f), F, y - 0.4f, y, -along, 0f, (r - WallFaceM) / StructRepM);   // the slope that begins there, closed toward the wall
            }
        }
        /// <summary>Tools: every run of retaining wall in the city, a line each (a run is a place where the slope had no room: without the walls
        /// its faces are torn).</summary>
        public static List<string> WallRuns(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> bld)
        {
            var o = new List<string>(); bool was = WallsOn; WallsOn = true; var inv = System.Globalization.CultureInfo.InvariantCulture;
            try
            {
                foreach (var w in Ways)
                {
                    if (!w.Drawn || w.tunnel) continue; Solve(map, trims, bld, w);
                    for (int side = 0; side < 2; side++)
                    {
                        float sg = side == 0 ? 1f : -1f;
                        for (int i = 0; i < w.n; i++)
                        {
                            if (!WallPiece(w, i, sg)) continue; int a = i; float len = 0f, h = 0f; int raw = 0; while (i < w.n && WallPiece(w, i, sg)) { len += Vector2.Distance(w.p[i], w.p[i + 1]); h = Mathf.Max(h, Mathf.Max(WallH(w, i, sg), WallH(w, i + 1, sg))); if (NoRoom(w, i, sg) || NoRoom(w, i + 1, sg)) raw++; i++; }
                            int m = (a + i) / 2; Roads(map, w.p[m] + w.nrm[m] * (sg * FormHalf), out int ei, out float past, out _, out _, out _); bool br = (a > 0 && DeckPiece(w, a - 1)) || (i < w.n && DeckPiece(w, i)) || (a == 0 && BridgeRunsOn(w, 0)) || (i == w.n && BridgeRunsOn(w, 1));
                            o.Add(string.Format(inv, "{0}\t{1}\t{2}\t{3:0}\t{4:0}\t{5:0}\t{6:0.0}\t{7}\t{8}\t{9}\t{10:0.0}\t{11}", w.id, KindName(w.kind), side == 0 ? "L" : "R", w.p[m].x, w.p[m].y, len, h, raw, br ? 1 : 0, ei, past, ei >= 0 ? map.edges[ei].name : ""));
                        }
                    }
                }
            }
            finally { WallsOn = was; }
            return o;
        }
        /// <summary>The side's earth ends at the wall.</summary>
        static Ext WallExt(Ext e, bool l, bool r) { if (l) { e.rL = WallFaceM; e.fL = Mathf.Min(e.fL > 0f ? e.fL : WallFaceM, WallFaceM); } if (r) { e.rR = WallFaceM; e.fR = Mathf.Min(e.fR > 0f ? e.fR : WallFaceM, WallFaceM); } return e; }
    }
}
