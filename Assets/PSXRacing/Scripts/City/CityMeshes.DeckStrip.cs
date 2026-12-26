using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// THE ISLAND ON A BRIDGE REACHES THE BRIDGE'S JOINT, ONCE (PC143; Eastway Drive, Blair Road). Three faults of one strip, the
    /// raised median between the two roads of one bridge:
    ///   JOINT   its run ends where the table of pairs last saw the two side by side, up to 12 m before the deck does: past it an open
    ///           slot down to the land under the bridge, a wall along each side of it, then the island of the approach. The run now goes
    ///           on to where the first of the two decks ends, through a plain node too.
    ///   ONCE    a run owned by one road and a run owned by the other lay on each other, to the millimetre (Eastway Drive, its whole
    ///           30 m): two surfaces in one place flicker. The approach's run ends where the bridge's begins.
    ///   ISLAND  where the roads also meet at a node within GoreReach the painted gore of that node took the strip, from both ends of
    ///           the bridge (Blair Road: two gores within 5 mm of each other over 74 m, and no median). A raised median or a Jersey
    ///           between two roads on one deck stands before a gore.
    /// PSX_CITY_DECKSTRIP=0 off. Recount 12-25 on all 143 bridge tiles: open slots 32 places, 136 m -> 0; doubled strips 204 m -> 70 m.
    /// </summary>
    public static partial class CityMeshes
    {
        public static bool DeckStripOn = System.Environment.GetEnvironmentVariable("PSX_CITY_DECKSTRIP") != "0";
        const float DeckStripMaxM = 80f, DeckStripGapMaxM = 9f, DeckStripGapMinM = 0.25f, DeckStripFlushM = 4f;
        static int deckStripEnds, deckStripCuts, deckStripDrops; static float deckStripM;
        static string DeckStripReport() => DeckStripOn ? $"; bridge strips: {deckStripEnds} ends on to the joint ({deckStripM:0} m), {deckStripCuts} cut and {deckStripDrops} dropped where another lies" : "";

        static void DeckStrips(CityMap map, Trims t)
        {
            deckStripEnds = deckStripCuts = deckStripDrops = 0; deckStripM = 0f;
            if (!DeckStripOn) return;
            StripsToJoint(map, t);
            StripsOnce(map, t);
        }

        /// <summary>The strip beside arc <paramref name="x"/> of X: both roads on the deck, at one level, apart, and nothing laid there yet.</summary>
        static bool StripOpenAt(CityMap map, Trims t, UnionRun r, CityMap.Edge X, int side, int[] across, float x, bool one = false)
        {
            if (x < 0f || x > X.length || (!one && !X.ElevatedAt(x))) return false;
            var p = X.PointAt(x);
            if (!FootOn(map, across, p, 0.5f, out var Y, out float y, out float d) || Y == X || (one ? !X.ElevatedAt(x) && !Y.ElevatedAt(y) : !Y.ElevatedAt(y))) return false;
            if (SideToward(X, x, Y.PointAt(y)) != side || Mathf.Abs(X.YAt(x) - Y.YAt(y)) > UnionSplitDyM) return false;
            LineModel.Extents(X, x, out float xm, out float xp); LineModel.Extents(Y, y, out float ym, out float yp);
            float gap = d - (side > 0 ? xp : xm) - (SideToward(Y, y, p) > 0 ? yp : ym);
            if (gap < DeckStripGapMinM || gap > DeckStripGapMaxM) return false;
            var l = t.unions[X.index];
            if (l != null) foreach (var o in l)
            {
                if (o == r || o.side != side) continue;
                DrawnRange(map, o, out float o0, out float o1); if (x > o0 + 0.05f && x < o1 - 0.05f) return false;
            }
            return true;
        }

        /// <summary>How far on from arc s the strip stays open, to the centimetre, at most <paramref name="max"/>.</summary>
        static float StripReach(CityMap map, Trims t, UnionRun r, CityMap.Edge X, int side, int[] across, float s, int dir, float max, bool one = false)
        {
            const float step = 0.25f; float at = s, end = dir > 0 ? X.length : 0f;
            for (float d = step; d <= max + 1e-3f; d += step)
            {
                float x = s + dir * d; bool last = (end - x) * dir <= 0f; if (last) x = end;
                if (StripOpenAt(map, t, r, X, side, across, Mathf.Clamp(x - dir * 0.01f, 0f, X.length), one)) { at = x; if (last) break; continue; }
                float lo = at, hi = x; for (int k = 0; k < 6; k++) { float m = 0.5f * (lo + hi); if (StripOpenAt(map, t, r, X, side, across, m, one)) lo = m; else hi = m; }
                at = lo; if (MsTrace != null && DeckJointOn) DjStripStop(map, X, side, across, Mathf.Clamp(at + dir * 0.3f, 0f, X.length)); break;
            }
            return at;
        }

        static void StripsToJoint(CityMap map, Trims t)
        {
            var E = map.edges; var add = new List<(UnionRun r, CityMap.Edge X, int side, int[] across, float a, float b)>();
            var owners = new List<UnionRun>();
            foreach (var l in t.unions) if (l != null) foreach (var r in l) if (r.owner && (r.median == DeckPairs.Median.Raised || r.median == DeckPairs.Median.Flush) && r.pair >= 0 && r.across != null) owners.Add(r);
            foreach (var r in owners)
                for (int end = 0; end < 2; end++)
                {
                    var X = E[r.edge]; int dir = end == 0 ? -1 : 1; float s = Mathf.Clamp(end == 0 ? r.s0 : r.s1, 0f, X.length);
                    if (!X.ElevatedAt(Mathf.Clamp(s - dir * 0.3f, 0f, X.length))) continue;
                    var across = WithContinuations(map, t, r.across);
                    float reach = StripReach(map, t, r, X, r.side, across, s, dir, DeckStripMaxM);
                    if (DeckJointOn && r.median == DeckPairs.Median.Raised) { float on = StripReach(map, t, r, X, r.side, across, reach, dir, DjSkewM, true); if (Mathf.Abs(on - reach) > 0.3f) { reach = on; r.skew = true; } }   // (MEDIANS-144) beside the longer of two decks
                    float went = Mathf.Abs(reach - s);
                    if (r.median == DeckPairs.Median.Flush && went < DeckStripFlushM) continue;   // (a painted strip: only a real slot, South Boulevard's 10 m; a gore lies in the short ones)
                    if (went > 0.05f)
                    {
                        r.across = across; if (end == 0) r.s0 = reach; else r.s1 = reach;
                        add.Add((r, X, r.side, across, Mathf.Min(s, reach), Mathf.Max(s, reach))); deckStripEnds++; deckStripM += went;
                    }
                    // through a plain node onto the deck's next piece
                    if (Mathf.Abs(reach - (dir > 0 ? X.length : 0f)) > 0.05f) continue;
                    int node = dir > 0 ? X.b : X.a; var N = MitredNext(map, t, X, node); if (N == null) continue;
                    bool at0 = N.a == node; float n0 = at0 ? 0f : N.length; int nd = at0 ? 1 : -1, ns = (at0 ? 1 : -1) == dir ? r.side : -r.side;
                    float nr = StripReach(map, t, null, N, ns, across, n0, nd, DeckStripMaxM - went); bool sk = false;
                    if (DeckJointOn && r.median == DeckPairs.Median.Raised) { float on = StripReach(map, t, null, N, ns, across, nr, nd, DjSkewM, true); if (Mathf.Abs(on - nr) > 0.3f) { nr = on; sk = true; } }   // (MEDIANS-144) this deck ends at the node, the one across goes on
                    if (Mathf.Abs(nr - n0) < 0.5f) continue;
                    float a = Mathf.Min(n0, nr), b = Mathf.Max(n0, nr);
                    var rn = new UnionRun { edge = N.index, nb = r.nb, side = ns, s0 = a, s1 = b, median = r.median, owner = true, pair = r.pair, approach = true, across = across, skew = sk };
                    AddRun(t, rn); add.Add((rn, N, ns, across, a, b)); deckStripEnds++; deckStripM += b - a;
                }
            // the edges across stand down beside the new slab
            foreach (var (r, X, side, across, a, b) in add)
            {
                var acrossX = ChainAround(map, t, X);
                foreach (int ci in across) { var rb = AddExactPartner(map, t, r, X, a, b, E[ci], acrossX); if (rb != null && r.mirror == null) r.mirror = rb; }
                if (r.mirror == null) r.mirror = new UnionRun { edge = r.nb, nb = X.index, side = -side, median = r.median, pair = r.pair, approach = true, across = acrossX };
            }
        }

        /// <summary>An owner's run where the road across already draws the strip (a partner run here whose owner is another run): cut back to
        /// the other's end, or dropped whole. The approaches' runs give way first.</summary>
        static void StripsOnce(CityMap map, Trims t)
        {
            var gone = new HashSet<UnionRun>();
            for (int pass = 0; pass < 2; pass++)
                for (int ei = 0; ei < t.unions.Length; ei++)
                {
                    var l = t.unions[ei]; if (l == null || l.Count < 2) continue; var X = map.edges[ei];
                    foreach (var r in l)
                    {
                        if (!r.owner || r.median != DeckPairs.Median.Raised || r.approach != (pass == 0) || gone.Contains(r)) continue;   // (the freeways' Jerseys: cut there, a metre of wall was missing at five joints)
                        foreach (var o in l)
                        {
                            if (o.owner || o.side != r.side || o.mirror == null || !o.mirror.owner || o.mirror == r || gone.Contains(o.mirror) || o.mirror.s1 - o.mirror.s0 < 0.05f) continue;
                            if (!X.ElevatedAt(0.5f * (Mathf.Max(r.s0, o.s0) + Mathf.Min(r.s1, o.s1)))) continue;
                            DrawnRange(map, o, out float lo, out float hi); if (Mathf.Min(hi, r.s1) - Mathf.Max(lo, r.s0) < 0.05f) continue;
                            if (lo <= r.s0 + 0.5f && hi >= r.s1 - 0.5f) { gone.Add(r); deckStripDrops++; break; }
                            if (lo <= r.s0 + 0.05f) { r.s0 = hi; deckStripCuts++; }
                            else if (hi >= r.s1 - 0.05f) { r.s1 = lo; deckStripCuts++; }
                        }
                    }
                }
            if (gone.Count > 0) foreach (var l in t.unions) l?.RemoveAll(r => gone.Contains(r) || (r.mirror != null && !r.owner && gone.Contains(r.mirror)));
        }

        /// <summary>ISLAND: is a raised median or a Jersey laid between these two roads here, both on the deck?</summary>
        static bool DeckIsleBetween(Trims t, CityMap.Edge A, float sa, CityMap.Edge B, float sb)
        {
            if (!DeckStripOn || t.unions == null || !A.ElevatedAt(sa) || !B.ElevatedAt(sb)) return false;
            return On(A, sa, B) || On(B, sb, A);
            bool On(CityMap.Edge x, float s, CityMap.Edge other)
            {
                var l = t.unions[x.index]; if (l == null) return false;
                foreach (var r in l) if (r.owner && r.median != DeckPairs.Median.Flush && r.median != DeckPairs.Median.None && r.Covers(s, 0f) && UnionDrawsSolid(r) && r.across != null && System.Array.IndexOf(r.across, other.index) >= 0) return true;
                return false;
            }
        }
        /// <summary>...and for a span of a road's side: the island is drawn there, whatever gore opens along it.</summary>
        static bool DeckIsleSpan(CityMap map, Trims t, CityMap.Edge e, int side, in Section A, in Section B, Vector3 origin)
        {
            if (!DeckStripOn) return false;
            var r = UnionSideHere(map, t, e, side, A, B, origin);
            return r != null && r.median != DeckPairs.Median.Flush && r.median != DeckPairs.Median.None && UnionDrawsSolid(r.owner || r.mirror == null ? r : r.mirror);
        }
    }
}
