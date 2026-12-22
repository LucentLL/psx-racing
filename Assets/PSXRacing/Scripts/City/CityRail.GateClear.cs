using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// (MEDIANS-1222, the owner's slide 21 of PC136: "Train crossing indicators are placed in the middle of the roads in some places")
    /// WHERE A CROSSING'S GATE STANDS. PC136 stood the mast half the road's NOMINAL width plus 1.25 m off the road's mapped line, at
    /// the crossing's own arc. The pavement that is drawn there is often wider or elsewhere: a turn bay, lanes laid to one side of the
    /// line, a junction's slab, a second road beside this one. Now the DRAWN pavement decides (every ribbon's outline and every
    /// junction fan near it, CityMeshes.PavementClear): from the road's middle out to the driver's right, the first place that is
    ///   - clear of all pavement by <see cref="GateKerbM"/> where that side has a kerb (4 ft 1 in from the kerb's face to the mast: the
    ///     mechanism reaches 0.5 m toward the road, so nothing stands nearer than 0.7 m; MUTCD 8D.01 asks 0.6 m), or by
    ///     <see cref="GateOpenM"/> where it has none (over 1.8 m from the travelled lane),
    ///   - before the approach's first track, 12 ft from its nearest rail, and off every track's bed;
    /// if the right has no such place within <see cref="GateMaxOutM"/> of the edge, farther back from the track; then, on a one-way
    /// carriageway, the median where it is wide enough for both sides. The approach's road is followed back through nodes (the city's
    /// roads are cut at every node: a track 3 m past one had its set left out, or a second set between the rails). The arm is as long
    /// as its own lanes ask.
    /// Baked into the tiles: PSX_CITY_RXRCLEAR=1 (OFF: PC136's, vertex for vertex). For tiles baked without it the same places come as
    /// a table of moves (<see cref="CityRailGateMoves"/>, run time).
    /// </summary>
    public static partial class CityRail
    {
        public static bool GateClearOn = System.Environment.GetEnvironmentVariable("PSX_CITY_RXRCLEAR") == "1";
        public const float GateKerbM = 1.25f, GateOpenM = 2.0f, GateMaxOutM = 7f, GateBackMaxM = 9f;

        /// <summary>One approach's gate: where it stands, the way its driver looks, his right, the raised arm's length.</summary>
        public struct Gate
        {
            public bool has;
            public Vector2 foot, fwd, right;
            public float armL, s, clear, back;
            public int edge, dir, side;     // side +1 the driver's right, -1 the median
            public float roadY;
        }

        /// <summary>Is a vertex of the signs' submesh road paint (a stop line, an RXR marking), by its place in the atlas? (CityTileCache.GateMoves)</summary>
        internal static bool IsPaintUv(Vector2 uv) => uv.x >= UvWhite.xMin - 1e-4f && uv.x <= UvWhite.xMax + 1e-4f && uv.y >= UvWhite.yMin - 1e-4f && uv.y <= UvWhite.yMax + 1e-4f;

        /// <summary>From a station that ran off its edge's end, back along the same road through the node: the arm it came by (same
        /// name, straightest within 35 degrees, open to this direction of travel).</summary>
        static bool BackAlong(CityMap map, ref CityMap.Edge e, ref float s, ref int dir)
        {
            for (int hop = 0; hop < 5; hop++)
            {
                if (s >= 0f && s <= e.length) return true;
                bool atA = s < 0f; if (atA != dir > 0) return false;      // ran on past the track's side: not an approach
                int n = atA ? e.a : e.b; float over = atA ? -s : s - e.length;
                var T = e.TangentAt(atA ? 0f : e.length) * dir;
                int best = -1, bd = 0; float bDot = 0.82f;
                foreach (int oi in map.nodeEdges[n])
                {
                    var o = map.edges[oi]; if (o == e || o.a == o.b || o.tunnel || o.link != e.link || (o.name ?? "") != (e.name ?? "")) continue;
                    int od = o.b == n ? 1 : -1; if (o.oneway && od < 0) continue;
                    float dot = Vector2.Dot(o.TangentAt(od > 0 ? o.length : 0f) * od, T);
                    if (dot > bDot) { bDot = dot; best = oi; bd = od; }
                }
                if (best < 0) return false;
                e = map.edges[best]; dir = bd; s = bd > 0 ? e.length - over : over;
            }
            return s >= 0f && s <= e.length;
        }

        /// <summary>Does traffic arriving at sX of e in direction dir meet another track within <see cref="OneCrossingM"/> before this one,
        /// the road's earlier edges included? Then that one carries the hardware.</summary>
        static bool EarlierTrack(CityMap map, CityMap.Edge e, Crossing c, float sX, int dir)
        {
            float gone = 0f, s = sX; bool first = true;
            for (int hop = 0; hop < 6; hop++)
            {
                foreach (var o in Crossings)
                {
                    if (o == c || o.edge != e.index || o.kind != "AT-GRADE" || o.way == null || o.way.st == null || o.way.st[(o.i0 + o.i1) / 2] != StCross) continue;
                    float back = (s - ArcOf(e, o.at)) * dir;
                    if (first && Mathf.Abs(back) <= 0.5f) { if (o.way.id < c.way.id) return true; continue; }
                    if (back > (first ? 0.5f : -0.5f) && gone + back < OneCrossingM) return true;
                }
                float toEnd = dir > 0 ? s : e.length - s; gone += toEnd;
                if (gone >= OneCrossingM) return false;
                var e2 = e; int d2 = dir; float s2 = dir > 0 ? -0.01f : e.length + 0.01f;
                if (!BackAlong(map, ref e2, ref s2, ref d2)) return false;
                e = e2; dir = d2; s = s2; first = false;
            }
            return false;
        }

        /// <summary>Crossing angle and which way a skew leans (EmitFurniture's own terms).</summary>
        struct Skew
        {
            public float sX, sin, kS, mS, half; public Vector2 track;
            public float Back(float D, float r) => (D + half) / sin + r * mS / kS;
        }
        static Skew SkewOf(CityMap.Edge e, Way w, Crossing c)
        {
            var k = new Skew { sX = ArcOf(e, c.at), half = Gauge * 0.5f + HeadW }; var tg = e.TangentAt(k.sX); int mi = (c.i0 + c.i1) / 2;
            k.track = new Vector2(w.nrm[mi].y, -w.nrm[mi].x);
            k.sin = Mathf.Max(0.35f, Mathf.Abs(tg.x * k.track.y - tg.y * k.track.x));
            k.kS = k.track.x * tg.y - k.track.y * tg.x >= 0f ? k.sin : -k.sin; k.mS = -(tg.x * k.track.x + tg.y * k.track.y);
            return k;
        }

        /// <summary>PC136's place for one approach's mast (EmitFurniture with <see cref="Fix19"/>): what the baked tiles hold.</summary>
        public static Gate GateOld(CityMap map, CityMeshes.Trims trims, Way w, Crossing c, int dir)
        {
            var g = new Gate(); var e = map.edges[c.edge]; var k = SkewOf(e, w, c);
            if ((e.oneway && dir < 0) || !FirstTrack(e, c, k.sX, dir)) return g;
            float eR = e.plan != null ? CityMeshes.PlannedEdge(e, dir > 0 ? -1 : 1, k.sX) : e.width * 0.5f, eL = e.plan != null ? CityMeshes.PlannedEdge(e, dir > 0 ? 1 : -1, k.sX) : e.width * 0.5f;
            float l0 = e.oneway ? -eL : 0f, l1 = eR;
            float sStop = k.sX - dir * Mathf.Max(k.Back(StopFromRail19M, l0 + 0.3f), k.Back(StopFromRail19M, l1 - 0.3f)), sMast = k.sX - dir * k.Back(MastFromRailM, eR + MastOut19M);
            if (sStop < 0f || sStop > e.length || sMast < 0f || sMast > e.length) return g;
            g.has = true; g.fwd = e.TangentAt(sMast) * dir; g.right = new Vector2(g.fwd.y, -g.fwd.x); g.foot = e.PointAt(sMast) + g.right * (eR + MastOut19M);
            g.armL = Mathf.Clamp(e.oneway ? (e.plan != null ? eL + eR : e.width) - 0.5f : eR - 0.3f, 2.5f, 9f) + MastOut19M - 0.4f;
            g.edge = e.index; g.s = sMast; g.dir = dir; g.side = 1; g.roadY = e.YAt(sMast); g.clear = CityMeshes.PavementClear(map, trims, g.foot, g.roadY, 4f, out _);
            return g;
        }

        /// <summary>The place by the rule above.</summary>
        public static Gate GateNew(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> bld, Way w, Crossing c, int dir)
        {
            var none = new Gate(); var e0 = map.edges[c.edge]; var k = SkewOf(e0, w, c);
            if ((e0.oneway && dir < 0) || EarlierTrack(map, e0, c, k.sX, dir)) return none;
            var best = none; float bestScore = float.MinValue;
            for (int side = 1; side >= -1; side -= 2)
            {
                if (side < 0 && !e0.oneway) break;
                for (float back = 0f; back <= GateBackMaxM; back += 1.5f)
                {
                    float edgeR = float.NaN;
                    for (float r = 0.6f; r < 30f; r += 0.1f)
                    {
                        var e = e0; int d = dir; float s = k.sX - dir * (k.Back(MastFromRailM, side * r) + back);
                        if (!BackAlong(map, ref e, ref s, ref d)) break;
                        var fwd = e.TangentAt(s) * d; var right = new Vector2(fwd.y, -fwd.x); var p = e.PointAt(s) + right * (side * r); float y = e.YAt(s);
                        // the kerb is the one of the road's own side: the right of travel (left for the median)
                        int es = d > 0 ? -side : side; float need = CityMeshes.KerbedSide(map, e, es) ? GateKerbM : GateOpenM;
                        float clear = CityMeshes.PavementClear(map, trims, p, y, need + 0.6f, out _);
                        if (clear <= 0f) { if (!float.IsNaN(edgeR) && r - edgeR > 0.5f && side < 0) break; edgeR = float.NaN; continue; }
                        if (float.IsNaN(edgeR)) edgeR = r - 0.1f;
                        if (r - edgeR > GateMaxOutM) break;
                        bool bed = clear >= Mathf.Min(need, 0.9f) && OnBed(map, trims, bld, p);
                        if (clear >= need && !bed)
                        {
                            return new Gate { has = true, foot = p, fwd = fwd, right = right, armL = 0f, edge = e.index, s = s, dir = d, side = side, roadY = y, clear = clear, back = back }.WithArm(map, e, r);
                        }
                        // the best that can be had, if nowhere is wide enough
                        float score = Mathf.Min(clear, need) - 0.05f * back - (side < 0 ? 0.1f : 0f) - (bed ? 1f : 0f);
                        if (score > bestScore) { bestScore = score; best = new Gate { has = true, foot = p, fwd = fwd, right = right, edge = e.index, s = s, dir = d, side = side, roadY = y, clear = clear, back = back }.WithArm(map, e, r); }
                    }
                }
            }
            return best;
        }

        /// <summary>The raised arm: from the mechanism to 0.3 m short of the far side of the lanes it closes.</summary>
        static Gate WithArm(this Gate g, CityMap map, CityMap.Edge e, float r)
        {
            LineModel.Extents(e, Mathf.Clamp(g.s, 0f, e.length), out float eMinus, out float ePlus);
            // the driver's left limit off the line: the carriageway's far edge on a one-way, the centre line on a two-way road
            float farther = e.oneway ? (g.side > 0 ? (g.dir > 0 ? ePlus : eMinus) : (g.dir > 0 ? eMinus : ePlus)) : 0f;
            g.armL = Mathf.Clamp(r + farther - 0.8f, 2.5f, 12f);
            return g;
        }

        static void EmitFurnitureClear(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> bld, Way w, Crossing c, Vector2 min, Vector2 max)
        {
            var e0 = map.edges[c.edge]; var k = SkewOf(e0, w, c);
            for (int dir = -1; dir <= 1; dir += 2)
            {
                if ((e0.oneway && dir < 0) || EarlierTrack(map, e0, c, k.sX, dir)) continue;
                {
                    var e = e0; int d = dir; float eR = e0.width * 0.5f, l0q = e0.oneway ? -eR : 0f;
                    float s = k.sX - dir * Mathf.Max(k.Back(StopFromRail19M, l0q + 0.3f), k.Back(StopFromRail19M, eR - 0.3f));
                    if (BackAlong(map, ref e, ref s, ref d))
                    {
                        eR = e.plan != null ? CityMeshes.PlannedEdge(e, d > 0 ? -1 : 1, s) : e.width * 0.5f; float eL = e.plan != null ? CityMeshes.PlannedEdge(e, d > 0 ? 1 : -1, s) : e.width * 0.5f;
                        float l0 = e.oneway ? -eL : 0f, l1 = eR; var fwd = e.TangentAt(s) * d; var right = new Vector2(fwd.y, -fwd.x); var cS = e.PointAt(s);
                        if (InTile(cS + right * ((l0 + l1) * 0.5f), min, max) && !InMouth(map, trims, e.index, s, MouthClearM)) Paint(e, s, cS, fwd, right, l0 + 0.3f, l1 - 0.3f, -0.3f, 0.3f);
                        float sR = s - d * RxrBackM;
                        if (sR > 6f && sR < e.length - 6f && !InMouth(map, trims, e.index, sR - 4.5f, MouthClearM) && !InMouth(map, trims, e.index, sR + 4.5f, MouthClearM))
                        {
                            var cR = e.PointAt(sR); var fR = e.TangentAt(sR) * d; var rR = new Vector2(fR.y, -fR.x);
                            int lanes = Mathf.Max(1, e.oneway ? e.lanes : (e.lanes + 1) / 2); float lw = (l1 - l0) / lanes;
                            for (int ln = 0; ln < lanes; ln++) { float lc = l0 + lw * (ln + 0.5f); if (InTile(cR + rR * lc, min, max)) Rxr(e, sR, cR + rR * lc, fR, rR, Mathf.Min(lw - 0.6f, 3.0f)); }
                        }
                    }
                }
                var g = GateNew(map, trims, bld, w, c, dir);
                if (!g.has || !InTile(g.foot, min, max)) continue;
                float gy = CityMeshes.SharedGroundAt(map, trims, bld, g.foot.x, g.foot.y);
                Mast19(g.foot, Mathf.Max(gy, g.roadY - 0.3f), g.fwd, g.right, g.armL, g.side);
            }
        }

        /// <summary>Tools: every approach of every level crossing in the city with PC136's gate and the new one.</summary>
        public static List<(Crossing c, int dir, Gate was, Gate now)> GateList(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> bld)
        {
            var l = new List<(Crossing, int, Gate, Gate)>();
            foreach (var c in Crossings)
            {
                if (c.kind != "AT-GRADE" || c.edge < 0 || c.way == null || c.way.st == null || c.way.st[(c.i0 + c.i1) / 2] != StCross) continue;
                for (int dir = -1; dir <= 1; dir += 2)
                {
                    if (map.edges[c.edge].oneway && dir < 0) continue;
                    l.Add((c, dir, GateOld(map, trims, c.way, c, dir), GateNew(map, trims, bld, c.way, c, dir)));
                }
            }
            return l;
        }
    }
}
