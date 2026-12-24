using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// ROADSALL-1 (12-21): THE LANE PLAN'S OWN PART OF A ROAD'S SECTION. PSX_CITY_SURVEYLANES moves two things the rules
    /// never moved: the kerb line of each side (a pavement-only MEASURE ease: a parking lane, a wide shoulder, or a side cut
    /// back to the lane) and the whole lane band (a SHIFT ease that follows the surveyed centre). Code written for the rules'
    /// roads reads "the pavement's edge" where it means "the edge of the lanes" and "the edge stands where the profile puts
    /// it" where it means "no taper here". With the plan on both readings fail: 1,636 turn-arrow groups fell to 451 (LANES-3's
    /// own logs, u_lg_off / u_lg_on), stop bars and signal heads spread over the parking lane. Those readers take this part
    /// out. Zero with the switch off, on an edge the plan does not touch, and for every other ease.
    /// </summary>
    public static partial class LineModel
    {
        /// <summary>The plan's widening of the minus / plus side at s (metres, + = wider) and its lane shift (+ = plus side).</summary>
        public static void PlanPart(CityMap.Edge e, float s, out float wMinus, out float wPlus, out float shift)
        {
            wMinus = wPlus = shift = 0f;
            if (!CityMeshes.SurveyLanesOn || e == null || e.lmEase == null) return;
            long tag = CityMeshes.SurveyLaneTag(e.index); var ez = e.lmEase;
            for (int i = 0; i < ez.Length; i++)
            {
                if (ez[i].tag != tag) continue;
                float r = Reduction(e, ez[i], s);
                if (ez[i].shift) shift += r;
                else if (ez[i].measure && ez[i].widen) { if (ez[i].side > 0) wPlus += r; else wMinus += r; }
            }
        }
        /// <summary>The plan's lane shift at s (+ left of a->b); 0 with the plan off.</summary>
        public static float PlanShift(CityMap.Edge e, float s) { PlanPart(e, s, out _, out _, out float sh); return sh; }
        /// <summary>Under this much beside the lanes a side is a wide curb lane: its stop bar runs to the curb.</summary>
        public const float PlanBesideM = 1.0f;
        /// <summary>The parking or bike lane the plan paves beside the lanes on a side (PaveEdgeM's side: + right of a->b): what an
        /// approach's lanes, stop bar and signal heads do not count. 0 where the plan keeps no edge line there and widens the side
        /// by under a metre, and where it cuts a side back (a stop bar never runs onto the grass).</summary>
        public static float PlanExtra(CityMap.Edge e, float s, int side)
        {
            PlanPart(e, s, out float wM, out float wP, out _);
            float w = side > 0 ? wM : wP; if (w <= 0f) return 0f;
            bool keeps = (CityMeshes.SurveyKeepEdge(e) & (side > 0 ? 2 : 1)) != 0;   // (bit 1 the left of a->b, bit 2 the right)
            return keeps || w > PlanBesideM ? w : 0f;
        }

        // ---- (LANES-6, 12-23) A TURN LANE'S LINE WHERE THE LANE OPENS OR CLOSES ----
        // A line with no partner on the other side of a joint is not drawn until its lane is 3.0 m wide (JointLaneMinM), and not at
        // all while the lane set changes hands beside a painted median: Steele Creek Road e7651 had no line beside its turn lane for
        // 69 m, Monroe Road e4678 for 106 m. The photographs show it: a dotted line at the through lane's edge from where the turn
        // lane is about a metre wide. So with the surveyed lanes on (PSX_CITY_SURVEYLANES=1) that line is a line of the model there
        // too, one lane's width in from the next line on the through lanes' side; CityMeshes.TurnMarks lays it dotted.
        public const float TurnLineLeastM = 0.9f;
        [System.ThreadStatic] static List<int> tlWs;
        /// <summary>The line between turn lane and through lanes per direction: layout index k, the line beyond it on the through
        /// side (kOut) and on the turn lane's side (kIn); -1 where there is none.</summary>
        public static void TurnLineOf(CityMap.Edge e, Layout lay, bool forward, bool right, out int k, out int kThrough, out int kTurn)
        {
            k = kThrough = kTurn = -1;
            if (e == null || !e.hasLset || (e.lsFlags & 1) == 0 || e.a == e.b || (e.lsTurnOnly == 0 && (e.lsFlags & 6) == 0) || (e.oneway && !forward)) return;
            CityMeshes.TurnOnly(e, out int fwd, out int bwd, out int nF, out int nB, out _);
            int bits = forward ? fwd : bwd, n = forward ? nF : nB; if (bits == 0 || n < 2) return;
            float lo = float.MaxValue, hi = float.MinValue; int yLo = -1, yHi = -1, eP = -1, eM = -1;
            for (int i = 0; i < lay.m.Length; i++)
            {
                byte q = lay.kind[i];
                if (q == KEdgeP) eP = i; else if (q == KEdgeM) eM = i;
                else if (q == KYellow || q == KYellowDash) { if (lay.m[i] < lo) { lo = lay.m[i]; yLo = i; } if (lay.m[i] > hi) { hi = lay.m[i]; yHi = i; } }
            }
            if (!e.oneway && yLo < 0) return;
            float mid = 0.5f * (lo + hi); var ws = tlWs ??= new List<int>(8); ws.Clear();
            for (int i = 0; i < lay.m.Length; i++) if (lay.kind[i] == KWhiteDash && (e.oneway || (forward ? lay.m[i] > mid : lay.m[i] < mid))) ws.Add(i);
            if (ws.Count != n - 1) return;
            // from the centre (a one-way road: its left edge) out
            for (int i = 1; i < ws.Count; i++) for (int j = i; j > 0 && (forward ? lay.m[ws[j]] < lay.m[ws[j - 1]] : lay.m[ws[j]] > lay.m[ws[j - 1]]); j--) (ws[j], ws[j - 1]) = (ws[j - 1], ws[j]);
            int inner = e.oneway ? eP : forward ? yHi : yLo, outer = forward ? eM : eP;
            for (int i = 0; i < n - 1; i++)
            {
                bool a = ((bits >> i) & 1) != 0, b = ((bits >> (i + 1)) & 1) != 0;
                if (a == b || b != right) continue;
                int li = i > 0 ? ws[i - 1] : inner, lo_ = i + 1 < ws.Count ? ws[i + 1] : outer;
                k = ws[i]; kThrough = right ? li : lo_; kTurn = right ? lo_ : li; return;
            }
        }
        static void TurnLineIn(CityMap.Edge e, Layout lay, List<LineAt> into)
        {
            if (!e.hasLset || (e.lsTurnOnly == 0 && (e.lsFlags & 6) == 0)) return;
            for (int q = 0; q < 4; q++)
            {
                TurnLineOf(e, lay, (q & 1) == 0, q > 1, out int k, out int kO, out int kT);
                if (k < 0 || kO < 0 || kT < 0) continue;
                float lO = float.NaN, lT = float.NaN; int at = into.Count; bool has = false;
                for (int i = 0; i < into.Count; i++)
                {
                    if (into[i].k == k) { has = true; break; }
                    if (into[i].k == kO) lO = into[i].lat; else if (into[i].k == kT) lT = into[i].lat;
                }
                if (has || float.IsNaN(lO) || float.IsNaN(lT)) continue;
                // the through lane keeps the width it has in the layout; what is left is the turn lane
                float lat = lO + (lay.m[kO] - lay.m[k]);
                float room = lay.m[k] > lay.m[kT] ? lT - lat : lat - lT;
                if (room < TurnLineLeastM) continue;
                for (int i = 0; i < into.Count; i++) if (into[i].k < k) { at = i; break; }
                into.Insert(at, new LineAt { k = k, lat = lat });
            }
        }
        /// <summary>Line k of the edge is there at s only as an opening turn lane's line (dotted).</summary>
        public static bool TurnLineOpening(CityMap.Edge e, float s, int k)
        {
            var ez = e.lmEase; if (ez == null) return false;
            for (int i = 0; i < ez.Length; i++)
            {
                if (ez[i].shift || ez[i].aux || ez[i].centreOnly || ez[i].widen) continue;
                float r = Reduction(e, ez[i], s); if (r <= 1e-4f) continue;
                if (ez[i].relay) { if (ez[i].partner == null || k >= ez[i].partner.Length || float.IsNaN(ez[i].partner[k])) return true; }
                else if ((ez[i].partner == null || k >= ez[i].partner.Length || float.IsNaN(ez[i].partner[k])) && !JointLaneLineAt(ez[i], r)) return true;
            }
            return false;
        }
    }
}
