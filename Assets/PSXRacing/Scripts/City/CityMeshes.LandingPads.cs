using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// (MEDIANS 12-30) WHERE A CROSSWALK ENDS AT A WIDE MEDIAN. A median side of a divided street has a curb and no sidewalk (PwMedianSide), so a crosswalk traced from the photo ran against a full curb there: North Tryon
    /// Street at University Pointe, McCullough and W.T. Harris, 10 of the 17 ends without a ramp on the first race lap. The photo has concrete there and a ramp. Now the curb has a sidewalk's pad behind it, LpWideM deep and
    /// a little wider than the crosswalk, and the ramp comes of itself (CityMeshes.CurbRamps.cs). Only at crosswalks that stand in the traced list (charlotte_walkstrip.bytes); on a street's piece and round the crossing's own corner alike.
    /// PSX_CITY_LANDPAD=1 (OFF: as before), with PSX_CITY_WALKSTRIP=1.
    /// </summary>
    public static partial class CityMeshes
    {
        public static bool LandPadOn = System.Environment.GetEnvironmentVariable("PSX_CITY_LANDPAD") != "0";
        const float LpWideM = 3.0f, LpBesideM = 1.0f, LpBeforeM = 3.5f, LpBehindM = 5f, LpStepM = 0.8f;
        /// <summary>Is this point of a curb where a traced crosswalk ends (outw the way out there; more: metres added on both sides)?</summary>
        static bool LpAt(CityMap map, Vector2 p, Vector2 outw, float more = 0f)
        {
            if (!LandPadOn || !WsLoaded(map)) return false;
            foreach (var (a, b, half) in wsTraced)
            {
                var d = b - a; if ((p - a).sqrMagnitude > 900f && (p - b).sqrMagnitude > 900f) continue; float l = d.magnitude; if (l < 0.5f) continue; d /= l;
                for (int z = 0; z < 2; z++)
                {
                    var end = z == 0 ? b : a; var on = z == 0 ? d : -d; var q = p - end; float along = Vector2.Dot(q, on); if (along < -LpBeforeM - more || along > LpBehindM + more || Mathf.Abs(q.x * on.y - q.y * on.x) > half + LpBesideM + more) continue;
                    if (outw != Vector2.zero && Vector2.Dot(outw, on) < 0.3f) continue; if (PpZoneAt(0.5f * (a + b)) && CityParts.Here(0.5f * (a + b))) return true;
                }
            }
            return false;
        }
        /// <summary>The curb's own width at a median's side, or a pad's where a traced crosswalk ends.</summary>
        static float LpMedianW(CityMap map, CityMap.Edge e, float s)
        {
            if (!LandPadOn) return CurbOnlyW; float c = Mathf.Clamp(s, 0f, e.length); var left = LineModel.SectionLeft(e, c); LineModel.Extents(e, c, out _, out float eP); return LpAt(map, e.PointAt(c) + left * eP, left) ? LpWideM : CurbOnlyW;
        }
        /// <summary>Sections at a pad's two ends, or it would fall between two far ones.</summary>
        static void LpStations(CityMap map, CityMap.Edge e, float sMin, float sMax, List<float> S)
        {
            if (!PwMedianSide(e, 1) || !WsLoaded(map)) return;
            foreach (var (a, b, half) in wsTraced)
                for (int z = 0; z < 2; z++)
                {
                    var end = z == 0 ? b : a; CityElevation.ProjectOn(e, end, out float s0); if (s0 <= sMin - 6f || s0 >= sMax + 6f || (e.PointAt(Mathf.Clamp(s0, 0f, e.length)) - end).sqrMagnitude > 400f) continue;
                    // (how far along the street the pad reaches: a crosswalk may run slanted over it) every 0.4 m where the answer changes
                    bool was = LpMedianW(map, e, Mathf.Max(sMin, s0 - 12f)) > CurbOnlyW;
                    for (float s = Mathf.Max(sMin, s0 - 12f) + 0.4f; s <= Mathf.Min(sMax, s0 + 12f); s += 0.4f) { bool now = LpMedianW(map, e, s) > CurbOnlyW; if (now != was) { Put(s - 0.4f); Put(s); } was = now; }
                }
            void Put(float s) { if (s <= sMin + 0.3f || s >= sMax - 0.3f) return; int k = 0; while (k < S.Count && S[k] < s) k++; if ((k < S.Count && S[k] - s < 0.15f) || (k > 0 && s - S[k - 1] < 0.15f)) return; S.Insert(k, s); }
        }
    }
}
