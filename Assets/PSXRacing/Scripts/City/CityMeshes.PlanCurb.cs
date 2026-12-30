using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    public static partial class CityMeshes
    {
        // ==================================================================
        //  NO EXTRA LANE OUTSIDE A SURVEYED CURB (GROUND, 2026-12-29)
        //
        //  Where the lane plan holds both the lanes and the curb as they are (its rows of kind 16, "the survey rules"), the exit and turn
        //  lanes are already in it. The merge zones and the ramps' aprons still laid their own lane on top: Wilkinson Boulevard by the
        //  car lots had three lanes and the right curb in the plan and stood 12 ft too wide (e13564, e10316, e9750). A traced curb has
        //  held such lanes in since LANES 145 (CtFree); the same now goes for a curb of the plan.
        //  Past the end of such a piece the extra lane comes back over PcRun, so that the road's edge does not step at the joint.
        //  Off unless PSX_CITY_AUXINCURB=1.
        // ==================================================================
        static readonly bool AuxInCurbOn = System.Environment.GetEnvironmentVariable("PSX_CITY_AUXINCURB") != "0";
        const float PcRun = 25f;
        static readonly HashSet<int> pcHeld = new HashSet<int>();                                   // edge * 2 + (0 left, 1 right): the plan holds this curb over the whole piece
        static readonly Dictionary<int, Vector2> pcRun = new Dictionary<int, Vector2>();   // the same key, the piece after: from where on the extra lane may come back (x: a runs out from s = 0, y: from s = y back; -1 none)

        /// <summary>Called once the plan's edges are on the pieces.</summary>
        static void PcBuild(CityMap map)
        {
            pcHeld.Clear(); pcRun.Clear(); if (!AuxInCurbOn) return;
            foreach (int ei in SlRule)
            {
                var pl = ei >= 0 && ei < map.edges.Length && CityParts.Street(ei) ? map.edges[ei].plan : null; if (pl == null || pl.tp == null) continue; bool p = true, m = true;
                for (int i = 0; i < pl.tp.Length; i++) { p &= !float.IsNaN(pl.tp[i]); m &= !float.IsNaN(pl.tm[i]); }
                if (p) pcHeld.Add(ei * 2); if (m) pcHeld.Add(ei * 2 + 1);
            }
            var keep = new List<int>(pcHeld); keep.Sort();
            foreach (int key in keep)
            {
                var e = map.edges[key / 2]; if (e.a == e.b) continue;
                for (int end = 0; end < 2; end++)
                {
                    int n = end == 0 ? e.a : e.b; var d = -OutDir(e, n); CityMap.Edge go = null; float best = 0.85f;
                    foreach (int k in map.nodeEdges[n])
                    {
                        var o = map.edges[k]; if (o == e || o.a == o.b || o.link != e.link || o.oneway != e.oneway || o.name != e.name) continue;
                        float c = Vector2.Dot(d, OutDir(o, n)); if (c > best) { best = c; go = o; }
                    }
                    if (go == null || !CityParts.Here(map.nodes[n])) continue; bool flip = (go.a == n) == (e.a == n); int k2 = go.index * 2 + ((key & 1) ^ (flip ? 1 : 0)); if (pcHeld.Contains(k2)) continue;
                    if (!pcRun.TryGetValue(k2, out var v)) v = new Vector2(-1f, -1f); if (go.a == n) v.x = 0f; else v.y = go.length; pcRun[k2] = v;
                }
            }
            Debug.Log($"[City] curbs of the plan that hold extra lanes in: {pcHeld.Count} sides, {pcRun.Count} sides where such a lane comes back");
        }

        /// <summary>The stretch a..b of an extra lane's own line, cut to where at least half of the lane is laid; b = a where none is.</summary>
        static void PcTrim(int ei, bool plus, ref float a, ref float b)
        {
            if (!AuxInCurbOn) return; while (a < b && PcFree(ei, a, plus) < 0.5f) a += 0.5f; while (b > a && PcFree(ei, b, plus) < 0.5f) b -= 0.5f; if (b < a) b = a;
        }

        /// <summary>0 where the plan holds the curb of this side, rising to 1 over PcRun on the piece after it.</summary>
        internal static float PcFree(int ei, float s, bool plus)
        {
            if (!AuxInCurbOn) return 1f; int key = ei * 2 + (plus ? 0 : 1); if (pcHeld.Contains(key)) return 0f;
            if (!pcRun.TryGetValue(key, out var v)) return 1f; float t = PcRun; if (v.x >= 0f) t = Mathf.Min(t, s); if (v.y >= 0f) t = Mathf.Min(t, v.y - s);
            return Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / PcRun));
        }
    }
}
