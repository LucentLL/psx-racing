using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// DOT-3 (2026-12-21) LANE-USE ARROWS FROM THE MAP - PSX_CITY_TURNLANES=1 (baked; off: today's arrows, bit for bit).
    /// Today an approach's arrows come from LSET's turn-ONLY bits alone (tools/city/lib/lineset.mjs): which lanes turn,
    /// not which way (the side of the road was taken as the turn), and nothing for a shared lane (left + through,
    /// through + right) - so a driver at n7842 or n16227 could not tell which lane goes where. OpenStreetMap's
    /// turn:lanes says it per lane. Resources/charlotte_turnlanes.bytes (tools/city/turn_lanes.mjs, from the same
    /// Overpass cache the city export read; OSM data, no county data) carries it per way, in LSET's frame.
    ///
    /// THE RULE (MUTCD 3B.20, Figure 3B-24): where the map tags an approach's lanes and their count is the count the
    /// game draws, every tagged lane before its junction gets its own lane-use arrow at TurnMarks' place (behind the
    /// stop bar or crosswalk, all lanes level): a turn-only lane the turn arrow and ONLY (the word dropped where only
    /// the arrow fits), a shared lane the combined through-and-turn arrow, a through lane the straight arrow (only on
    /// an approach that has a turn lane: the arrows then tell the lanes apart). A lane tagged "none" stays bare. Same
    /// roads as today (tier 1-2, no freeway, a junction of three roads or more, not into a refuge nose). Where the
    /// count differs (the game draws more or fewer lanes than the tag) or the map says nothing, today's arrows stand.
    /// Traffic's lane choice reads LSET's turn-only bits, from the same tags (unchanged).
    /// </summary>
    public static partial class CityMeshes
    {
        /// <summary>How far behind today's place the arrow set may move to find full-width lanes, and the step.</summary>
        public const float ArrowSeekM = 45f, ArrowSeekStepM = 1.5f;
        static bool groupDryRun;
        public static bool TurnLanesOn = System.Environment.GetEnvironmentVariable("PSX_CITY_TURNLANES") != "0";

        // the lane byte (tools/city/turn_lanes.mjs)
        public const int TlLeft = 1 | 2 | 4, TlThrough = 8, TlRight = 16 | 32 | 64, TlReverse = 128;

        static Dictionary<uint, (byte[] f, byte[] b)> turnLanes;
        static bool turnLanesLoaded;

        public struct TurnLaneTally { public int upstream, movedBack, laneAlone, approaches, countMismatch, lanesTurnOnly, lanesShared, lanesThrough, lanesNone, laid, wordDropped, lost, thruSkipped; }
        public static TurnLaneTally TL;

        static void EnsureTurnLanes()
        {
            if (turnLanesLoaded) return;
            turnLanesLoaded = true;
            turnLanes = new Dictionary<uint, (byte[], byte[])>();
            var ta = Resources.Load<TextAsset>("charlotte_turnlanes");
            if (ta == null) { Debug.LogWarning("[City] Resources/charlotte_turnlanes.bytes missing (node tools/city/turn_lanes.mjs) - PSX_CITY_TURNLANES draws today's arrows."); return; }
            var b = ta.bytes;
            if (b.Length < 12 || b[0] != 'P' || b[1] != 'T' || b[2] != 'L' || b[3] != 'N') { Debug.LogError("[City] charlotte_turnlanes.bytes: bad magic"); return; }
            int n = System.BitConverter.ToInt32(b, 8), p = 12;
            for (int i = 0; i < n && p + 6 <= b.Length; i++)
            {
                uint id = System.BitConverter.ToUInt32(b, p); int nf = b[p + 4], nb = b[p + 5]; p += 6;
                if (p + nf + nb > b.Length) break;
                var f = new byte[nf]; var bk = new byte[nb];
                System.Array.Copy(b, p, f, 0, nf); System.Array.Copy(b, p + nf, bk, 0, nb); p += nf + nb;
                turnLanes[id] = (f, bk);
            }
            Resources.UnloadAsset(ta);
            Debug.Log($"[City] turn:lanes: {turnLanes.Count} ways (PSX_CITY_TURNLANES on)");
        }

        /// <summary>The map's lanes for edge e's forward (a->b) or backward traffic, left to right in travel (null: untagged).</summary>
        public static byte[] TurnLanesOf(CityMap.Edge e, bool forward)
        {
            if (!TurnLanesOn || e == null) return null;
            EnsureTurnLanes();
            if (!turnLanes.TryGetValue(e.wayId, out var v)) return null;
            var l = forward ? v.f : (e.oneway ? null : v.b);
            if (l == null || l.Length == 0) return null;
            bool any = false; foreach (byte q in l) if ((q & (TlLeft | TlRight)) != 0) any = true;
            return any ? l : null;
        }

        /// <summary>Is either direction of e tagged (TurnMarks must not skip an edge with shared lanes only)?</summary>
        static bool TurnLanesAny(CityMap.Edge e) => TurnLanesOf(e, true) != null || TurnLanesOf(e, false) != null;

        /// <summary>The arrows of one tagged approach: every lane at sRef. False: the count differs (today's arrows stand).</summary>
        static int TurnsReadArrows;
        static bool TurnLanesLay(CityMap map, Trims t, CityMap.Edge e, bool forward, int n, float sRef, float cwBack, int nd)
        {
            if (ArrowsRead(e, forward)) return true;   // (LANES 145) CityMeshes.ReadPaint.cs
            var tl = TurnLanesOf(e, forward);
            if (tl == null) return false;
            if (tl.Length != n) { TL.countMismatch++; return false; }
            TL.approaches++;
            var pr = RoadProfiles.All[e.profile];
            int readF = TurnsReadHere(e) ? (forward ? e.lsTurnOnly & 255 : e.lsTurnOnly >> 8) : 0;
            bool anyTurn = false;
            foreach (byte q in tl) if ((q & (TlLeft | TlRight)) != 0) anyTurn = true;
            // a TAPR left-turn bay the tags leave blank (today's rule paints it): its leftmost lane turns left
            bool bayHere = (e.lsFlags & (forward || e.oneway ? 2 : 4)) != 0;
            // the lanes to mark: lane index, glyph, turn, ONLY
            var want = new List<(int i, int glyph, int turn, bool only)>(n);
            for (int i = 0; i < n; i++)
            {
                int q = tl[i];
                if ((q & TlReverse) != 0) q |= 1;                       // a U-turn lane reads as a left
                if (i == 0 && bayHere && (q & (TlLeft | TlRight)) == 0) q = 1;
                // (LANES 145) read on the photograph as a lane that only turns: no straight on in its arrow (Eastway before Central Avenue: the map has "straight and right")
                if (readF != 0 && ((readF >> i) & 1) != 0 && (q & TlThrough) != 0) { q &= ~TlThrough; if ((q & (TlLeft | TlRight)) == 0) q |= i < n - 1 - i ? TlLeft : TlRight; TurnsReadArrows++; }
                bool L = (q & TlLeft) != 0, T = (q & TlThrough) != 0, R = (q & TlRight) != 0;
                if (!L && !T && !R) { TL.lanesNone++; continue; }
                if (T && !L && !R) { TL.lanesThrough++; if (!anyTurn) continue; }
                else if (T) TL.lanesShared++; else TL.lanesTurnOnly++;
                want.Add((i, (L ? 1 : 0) | (T ? 2 : 0) | (R ? 4 : 0), L && !R ? -1 : R && !L ? 1 : 0, !T));
            }
            // DOT-3 round 2: where real arrows go - the set level across the lanes at the nearest place behind the bar where
            // every lane runs at full width (today's place first, then back up to ArrowSeekM), the word only where it fits;
            // a lane that fits nowhere with the others takes its own nearest place. Round 3: where no lane fits anywhere on
            // the approach's own piece of road (a short piece all taper, n7842's NW Morehead), the piece before it of the same
            // road, direction and lane count takes the set (counted).
            bool inside = CitySignals.CpInside(e);   // (MEDIANS-1222) the stop bar stands before this piece: so do the arrows
            int laid = inside ? 0 : LaySet(map, t, e, forward, sRef, cwBack, want, nd, true);
            if (laid == 0 && want.Count > 0)
            {
                int far = forward ? e.a : e.b;
                if (map.nodeEdges[far].Count == 2 || inside)   // a joint only: past a junction the arrows would speak for the wrong one
                foreach (int ui in map.nodeEdges[far])
                {
                    var U = map.edges[ui];
                    if (U == e || U.a == U.b || U.name != e.name || !U.hasLset || (U.lsFlags & 1) == 0) continue;
                    bool uf = U.b == far;                                   // U's traffic arrives at the joint, then runs on into e
                    if (U.oneway && !uf) continue;
                    if (inside && map.nodeEdges[far].Count > 2 && (CitySignals.CpInside(U) || TurnLanesOf(U, uf) != null || Vector2.Dot(uf ? U.TangentAt(U.length) : -U.TangentAt(0f), forward ? e.TangentAt(0f) : -e.TangentAt(e.length)) < 0.8f)) continue;   // the road before it straight on, without arrows of its own
                    TurnOnly(U, out _, out _, out int unF, out int unB, out _);
                    if ((uf ? unF : unB) != n) continue;
                    float uEnd = uf ? U.length - t.TrimAt(U, far) : t.TrimAt(U, far);
                    float uBack = inside ? CitySignals.CrosswalkStopBack(map, t, U, far) + CitySignals.CpMarkBack : 2f, uRef = uf ? uEnd - uBack : uEnd + uBack;
                    laid = LaySet(map, t, U, uf, uRef, 0f, want, nd, false);
                    if (laid > 0) { TL.upstream++; break; }
                }
            }
            TL.laid += laid; TL.lost += want.Count - laid;            return true;
        }

        /// <summary>A lane's lateral (PlusOf frame) on edge E for its traffic toward b (fwd) or a, OSM lane i from the left.</summary>
        static float LaneLatOf(CityMap.Edge E, bool fwd, int i)
        {
            var pr = RoadProfiles.All[E.profile];
            float m;
            if (E.oneway) m = pr.shl + (i + 0.5f) * RoadProfiles.LaneM;
            else
            {
                float medStart = pr.shl + E.lsNB * RoadProfiles.LaneM;
                float farStart = medStart + (E.lsCentre == 2 ? RoadProfiles.LaneM : 0f);
                m = fwd ? farStart + (i + 0.5f) * RoadProfiles.LaneM : medStart - (i + 0.5f) * RoadProfiles.LaneM;
            }
            return PlusOf(E) - m;
        }

        /// <summary>The set on edge E (traffic toward b if fwd), ending at sRef or up to ArrowSeekM before it; returns lanes laid.
        /// own: E is the approach itself (the 3/4 fallback behind a crosswalk applies).</summary>
        static int LaySet(CityMap map, Trims t, CityMap.Edge E, bool fwd, float sRef, float cwBack, List<(int i, int glyph, int turn, bool only)> want, int nd, bool own)
        {
            bool Fits(int w, float sR, bool word, float sy)
            {
                groupDryRun = true;
                try { return Group(map, t, E, sR, fwd, LaneLatOf(E, fwd, want[w].i), want[w].turn, sy, "lane-use (turn:lanes)", word, want[w].glyph); }
                finally { groupDryRun = false; }
            }
            float SAt(float back) => fwd ? sRef - back : sRef + back;
            float bestBack = 0f; int bestFit = -1;
            for (float back = 0f; back <= ArrowSeekM + 1e-3f; back += ArrowSeekStepM)
            {
                int fit = 0;
                for (int w = 0; w < want.Count; w++) if (Fits(w, SAt(back), false, 1f)) fit++;
                if (fit > bestFit) { bestFit = fit; bestBack = back; }
                if (fit == want.Count) break;
            }
            // (the readout: a set that fits nowhere says why at its first place and 12 m behind it; Group lays nothing there, it does not fit)
            if (bestFit <= 0 && (groupWhy != null || MarkList != null) && want.Count > 0)
                for (float back = 0f; back <= 12f; back += 12f) if (!Fits(0, SAt(back), false, 1f)) Group(map, t, E, SAt(back), fwd, LaneLatOf(E, fwd, want[0].i), want[0].turn, 1f, "lane-use (turn:lanes)", false, want[0].glyph);
            if (bestFit <= 0 && !(own && cwBack > 0f)) return 0;
            if (bestBack > 0f) TL.movedBack++;
            int laid = 0;
            for (int w = 0; w < want.Count; w++)
            {
                var L = want[w]; float lat = LaneLatOf(E, fwd, L.i);
                float sR = SAt(bestBack);
                bool ok = Fits(w, sR, false, 1f);
                if (!ok)
                    for (float back = 0f; back <= ArrowSeekM + 1e-3f && !ok; back += ArrowSeekStepM)
                        if (Fits(w, SAt(back), false, 1f)) { sR = SAt(back); ok = true; TL.laneAlone++; }
                if (!ok && own && cwBack > 0f && Fits(w, SAt(0f), false, 0.75f))
                    ok = Group(map, t, E, SAt(0f), fwd, lat, L.turn, 0.75f, "lane-use (turn:lanes)", false, L.glyph);
                else if (ok)
                {
                    bool word = L.only && Fits(w, sR, true, 1f);
                    if (L.only && !word) TL.wordDropped++;
                    Group(map, t, E, sR, fwd, lat, L.turn, 1f, "lane-use (turn:lanes)", word, L.glyph);
                }
                if (ok) { laid++; MarkStats.f2TurnKept.Add(((long)E.index << 1) | (fwd ? 1L : 0L)); MarkStats.f2NodesKept.Add(nd); }
            }
            return laid;
        }
        /// <summary>A lane-use arrow (MUTCD Figure 3B-24) by glyph bits (1 left, 2 through, 4 right), y 0..ArrowH, x to the
        /// driver's right: a lone turn is today's turn arrow; a through arrow is a stem and head on the lane's centre, a
        /// shared lane's turn branches off that stem at mid-height.</summary>
        static void LaneArrow(List<Vector2[]> into, int glyph, Vector2? at = null)
        {
            const float H = ArrowH;
            bool L = (glyph & 1) != 0, T = (glyph & 2) != 0, R = (glyph & 4) != 0;
            if (ArrowShapeOn && (at == null || CityParts.Here(at.Value))) { ShapeLane(into, L, T, R); return; }   // (LANES 145) CityMeshes.ArrowShape.cs
            if (!T) { if (L) Arrow(into, -1, at); else if (R) Arrow(into, 1, at); return; }
            const float sw = 0.125f, headY = H - 0.95f;
            GRect(into, -sw, sw, 0f, headY);                                                   // the stem
            into.Add(new[] { new Vector2(-0.45f, headY), new Vector2(0.45f, headY), new Vector2(0f, H) });   // the head
            for (int side = -1; side <= 1; side += 2)
            {
                if ((side < 0 && !L) || (side > 0 && !R)) continue;
                float y0 = 0.36f * H, y1 = y0 + 0.28f, ym = 0.5f * (y0 + y1);
                var ps = new List<Vector2[]>(2);
                GRect(ps, 0.05f, 0.72f, y0, y1);                                                // the arm, off the stem
                ps.Add(new[] { new Vector2(0.72f, ym - 0.48f), new Vector2(1.25f, ym), new Vector2(0.72f, ym + 0.48f) });   // its head
                foreach (var p in ps) { if (side < 0) for (int i = 0; i < p.Length; i++) p[i].x = -p[i].x; into.Add(p); }
            }
        }

        /// <summary>DOT-3 round 3: a lane-use group's pieces in a local frame (x to the driver's right, y forward from the
        /// group's upstream end): the arrow over 0..ArrowH, the word ONLY (when asked) after GroupGap; out: its length.</summary>
        public static List<Vector2[]> LaneGlyphPieces(int glyph, bool word, out float length, Vector2? at = null)
        {
            var arrow = new List<Vector2[]>(8); LaneArrow(arrow, glyph, at);
            var res = new List<Vector2[]>(32); res.AddRange(arrow);
            length = ArrowH;
            if (word)
            {
                var w = new List<Vector2[]>(24); Only(w);
                float y0 = ArrowH + GroupGap;
                foreach (var p in w) { var q = new Vector2[p.Length]; for (int i = 0; i < p.Length; i++) q[i] = new Vector2(p[i].x, p[i].y + y0); res.Add(q); }
                length = y0 + WordH;
            }
            return res;
        }

        public static string TurnLanesReport() => !TurnLanesOn ? "turn:lanes arrows OFF (PSX_CITY_TURNLANES)" :
            $"turn:lanes arrows ON: {TL.approaches} approaches drawn from the map ({TL.countMismatch} keep today's: the map's lane count is not the game's); lanes: turn-only {TL.lanesTurnOnly}, shared {TL.lanesShared}, through {TL.lanesThrough}, none {TL.lanesNone}; arrows laid {TL.laid} (ONLY dropped for room {TL.wordDropped}; sets moved back for full-width lanes {TL.movedBack}, lanes on their own place {TL.laneAlone}, sets on the piece before the approach {TL.upstream}), lost for room {TL.lost}; the through pass's added arrows skipped on tagged approaches {TL.thruSkipped}";
    }
}
