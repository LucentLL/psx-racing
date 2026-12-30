using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// YELLOW PAINT STAYS PAINT, AND A STRIP HAS NO GAP THE PHOTO DOES NOT SHOW (MEDIANS-145). The survey's median record sometimes runs on over the painted part of a median, or names a piece on a crossing's slab
    /// that is open road: a raised piece stood loose between the yellow lines, or in the path of a left turn. The other way round one metre without an answer cut a strip in two. Each stretch below was
    /// looked at in the state's overhead photo; the raised curb ends where the photo's does. Streets by the numbers of the hand lists (CityMap.listHash). PSX_CITY_LOOSEEND=1 (OFF: as PC144).
    /// </summary>
    public static partial class CityMeshes
    {
        public static bool LooseEndOn = System.Environment.GetEnvironmentVariable("PSX_CITY_LOOSEEND") != "0";
        // street, metres from, metres to: no raised median here
        static readonly (int e, float s0, float s1)[] leOpen =
        {
            (3119, 4.4f, 10.6f),    // Mallard Creek Road, tile (14,59): a 20-ft piece in the path of the left turn, in front of its stop line
            (9765, 68.9f, 111f),    // Little Rock Road, tile (-43,25): the raised strip ends 110 ft before the place where the two halves meet; the rest is a painted turn lane
            (7841, 0f, 19.6f),      // The Plaza, tile (23,27): yellow lines only, north-east of the strip's end
            (10897, 92.9f, 116f),   // Archdale Drive, tile (-22,-14): yellow lines only, west of the planted end
            (5795, 143.9f, 153f),   // Reedy Creek Road, tile (58,30): yellow hatching
        };
        // the strip runs on through these: a metre or two without an answer between two stretches of it
        static readonly (int e, float s0, float s1)[] leShut =
        {
            (1734, 24.4f, 25.6f),   // Harrisburg Road, tile (58,31)
            (3119, 22.4f, 23.6f),   // Mallard Creek Road, tile (14,59): beside the left-turn lane
        };
        static bool LeIn((int e, float s0, float s1)[] rows, CityMap map, int e, float s)
        {
            if (!LooseEndOn || map.listHash != 0xb2aa3453u) return false; foreach (var q in rows) if (q.e == e && s >= q.s0 && s <= q.s1) return true; return false;
        }
        // ------------------------------------------------------------------ the notch where the map only splits a street in two
        // An opening of up to 10 ft between two stretches of a raised median: no car turns through that, and nothing crosses there. It stood at 112 places of the city, where one half's line changes its piece (the map
        // splits it for a speed limit, a lane count or a side street on the OUTER side) and the node counts as a junction. The photo shows one strip. PSX_CITY_NOTCH=1 (OFF: as PC144).
        public static bool NotchOn = System.Environment.GetEnvironmentVariable("PSX_CITY_NOTCH") != "0";
        const int LeNotchM = 3, LeNotchBesideM = 4; public static int LeNotches;
        static readonly HashSet<int> lnSegs = new HashSet<int>();
        /// <summary>Does another street, on this height, lie in the strip between the halves beside station j (3 m along either way)?</summary>
        static bool LeCrossed(CityMap map, MsRun R, int j)
        {
            var mid = R.P[j] + R.N[j] * (0.5f * (R.ra[j] + R.rb[j])); float hw = Mathf.Max(0.3f, 0.5f * (R.rb[j] - R.ra[j]) - 0.3f); var T = new Vector2(R.N[j].y, -R.N[j].x); lnSegs.Clear(); map.EdgeSegsInRect(mid - Vector2.one * (hw + 4f), mid + Vector2.one * (hw + 4f), lnSegs);
            foreach (int pk in lnSegs)
            {
                var e = map.edges[pk >> 12]; if (e.index == R.e[j] || e.index == R.tw[j] || e.tunnel) continue; int k = pk & 4095; if (k + 1 >= e.pts.Length) continue; Vector2 p = e.pts[k] - mid, q = e.pts[k + 1] - mid;
                for (int i = 0; i <= 8; i++) { var w = Vector2.Lerp(p, q, i / 8f); if (Mathf.Abs(Vector2.Dot(w, T)) < 4f && Mathf.Abs(Vector2.Dot(w, R.N[j])) < hw) { CityElevation.ProjectOn(e, mid + w, out float s); if (Mathf.Abs(e.YAt(s) - 0.5f * (R.ya[j] + R.yb[j])) < 2.5f) return true; } }
            }
            return false;
        }
        static void LeNotch(CityMap map, MsRun R, byte[] track, string[] why)
        {
            if (!NotchOn) return;
            for (int i = 1; i < R.n; i++)
            {
                if (R.st[i] != MsOpen || R.st[i - 1] != MsIsland) continue; int a = i; while (i < R.n && R.st[i] == MsOpen) i++; if (i >= R.n || R.st[i] != MsIsland || i - a > LeNotchM) continue; int l = 0, r = 0; while (a - 1 - l >= 0 && R.st[a - 1 - l] == MsIsland) l++; while (i + r < R.n && R.st[i + r] == MsIsland) r++; if (l < LeNotchBesideM || r < LeNotchBesideM) continue;
                bool no = false;
                for (int j = a; j < i && !no; j++)
                {
                    if ((track != null && track[j] != 0) || LeOpenAt(map, R, j) || (R.joint != null && R.joint[j] != 0) || MsRail(R.P[j] + R.N[j] * R.ra[j], R.P[j] + R.N[j] * R.rb[j], new Vector2(R.N[j].y, -R.N[j].x)) != 0) { no = true; break; }
                    MsCut(R.P[j], R.N[j], R.D[j], R.yP[j], R.yQ[j]); foreach (var v in msIv) if (v.d0 > R.ra[j] + 0.06f && v.d1 < R.rb[j] - 0.06f && v.d1 - v.d0 > 0.15f) { no = true; break; }
                    if (!no && LeCrossed(map, R, j)) no = true;
                }
                if (no || !CityParts.Here(R.P[a])) continue; for (int j = a; j < i; j++) { R.st[j] = MsIsland; if (why != null) why[j] = "a notch closed: " + why[j]; } LeNotches++;
            }
        }
        /// <summary>Tools: the photo's median record at a place along a street (kinds: CityMeshes.MedianPlan.cs).</summary>
        public static byte MedianPlanForAudit(CityMap map, int e, float s, out float a, out float b) { a = b = 0f; return MedianPlanLoaded(map) ? MedianPlanAt(e, s, out a, out b) : (byte)0; }
        static bool LeOpenAt(CityMap map, MsRun R, int i) => LeIn(leOpen, map, R.e[i], R.s[i]) && CityParts.Here(R.P[i]);
        /// <summary>The named gaps: the island goes on from the last station before to the first one behind, eased from the one to the other.</summary>
        static void LeShut(CityMap map, MsRun R, string[] why)
        {
            if (!LooseEndOn) return;
            for (int i = 1; i < R.n - 1; i++)
            {
                if (R.st[i] == MsIsland || R.st[i - 1] != MsIsland || !LeIn(leShut, map, R.e[i], R.s[i]) || !CityParts.Here(R.P[i])) continue; int b = i; while (b < R.n && R.st[b] != MsIsland && LeIn(leShut, map, R.e[b], R.s[b])) b++; if (b >= R.n || R.st[b] != MsIsland) continue; int a = i - 1;
                for (int j = i; j < b; j++)
                {
                    float t = (j - a) / (float)(b - a); R.ra[j] = Mathf.Lerp(R.ra[a], R.ra[b], t); R.rb[j] = Mathf.Lerp(R.rb[a], R.rb[b], t); R.ya[j] = Mathf.Lerp(R.ya[a], R.ya[b], t); R.yb[j] = Mathf.Lerp(R.yb[a], R.yb[b], t); R.st[j] = MsIsland; if (why != null) why[j] = "the strip runs on: " + why[j];
                }
                i = b;
            }
        }
    }
}
