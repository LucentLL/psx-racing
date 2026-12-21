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
        /// <summary>How far the plan's pavement runs on past the lanes' own shoulder on a side (PaveEdgeM's side: + right of
        /// a->b), never negative: a side the plan cuts back keeps its real edge (a stop bar never runs onto the grass).</summary>
        public static float PlanExtra(CityMap.Edge e, float s, int side)
        {
            PlanPart(e, s, out float wM, out float wP, out _);
            return Mathf.Max(0f, side > 0 ? wM : wP);
        }
    }
}
