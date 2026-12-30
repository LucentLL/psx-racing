using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// THE LANES OF A STREET WITH A PROFILE STAND WHERE THE PROFILE HAS THEM (LANES 145, 12-30, rows of kind 38 of the lane plan). The profile's white and yellow lines were laid as they are (CityMeshes.ProfileLines.cs), but the
    /// lanes the cars, the arrows and the stop bars go by were still worked out from numbers of lanes, tapers and a middle, piece by piece, and stood up to a lane beside the paint where a turn lane opens on a two-way street.
    ///   kind 38, the side of a lane: traffic byte = 0 the direction a to b, 1 the other one; side = its number from the middle of the street outward (0 = the inner side of the first lane, n = the outer side of the last);
    ///   a0 = place along the piece, a1 = metres left of the piece's own line there. A lane that is not there yet has both sides at one place.
    ///   kind 39, a strip that belongs to no lane (a guide island or a hatched strip between a turn lane and the through lanes): traffic byte = direction; side = number of the lane that lies outside of it; a1 = how wide it is
    ///   at a0. The line goes to the turn lane's side of it; the lane outside begins behind it, for the cars and for the arrows.
    /// Every line of the piece's own layout is put on the side it stands for: the yellow lines on the two inner sides (10 cm off, the broken ones of a middle lane 10 cm into it), the edge lines on the outer sides, the white
    /// ones between. No such rows, or not as many as the piece has lanes: the rules as before.
    /// </summary>
    public static partial class LineModel
    {
        const float PlYellowM = 0.1f, PlThereM = 1.2f;   // a line is there when the lanes on both sides of it are at least that wide
        static readonly Dictionary<int, List<Vector2>> plSides = new Dictionary<int, List<Vector2>>();   // piece * 32 + direction * 16 + number
        static readonly Dictionary<int, int> plCount = new Dictionary<int, int>();                       // piece * 2 + direction: sides known
        static readonly HashSet<int> plSorted = new HashSet<int>();
        internal static void ProfileLanesClear() { plSides.Clear(); plCount.Clear(); plSorted.Clear(); plStrips.Clear(); }
        internal static void ProfileLaneAdd(int e, int dir, int j, float s, float lat)
        {
            int key = e * 32 + (dir & 1) * 16 + (j & 15); if (!plSides.TryGetValue(key, out var l)) plSides[key] = l = new List<Vector2>(8); l.Add(new Vector2(s, lat));
            int c = e * 2 + (dir & 1); plCount.TryGetValue(c, out int n); if (j + 1 > n) plCount[c] = j + 1;
        }
        static readonly Dictionary<int, List<Vector2>> plStrips = new Dictionary<int, List<Vector2>>();   // piece * 32 + direction * 16 + lane from the middle outward: (place, width) of the strip inside of that lane, in the order of the rows
        internal static void ProfileStripAdd(int e, int dir, int j, float s, float wide) { int key = e * 32 + (dir & 1) * 16 + (j & 15); if (!plStrips.TryGetValue(key, out var l)) plStrips[key] = l = new List<Vector2>(8); l.Add(new Vector2(s, wide)); }
        static float PlStrip(int e, int dir, int j, float s)
        {
            if (plStrips.Count == 0 || !plStrips.TryGetValue(e * 32 + dir * 16 + j, out var l) || s < l[0].x || s > l[l.Count - 1].x) return 0f;
            for (int k = 1; k < l.Count; k++) if (s <= l[k].x) return Mathf.Lerp(l[k - 1].y, l[k].y, Mathf.InverseLerp(l[k - 1].x, l[k].x, s)); return 0f;
        }
        /// <summary>The two sides of a car lane (numbered from the right-hand edge of its direction inward, + left of a to b) without the strip that lies inside of it.</summary>
        internal static void PlLaneRoom(CityMap.Edge e, int dir, int lane, float s, ref float bl, ref float br)
        {
            if (plStrips.Count == 0 || !PlHas(e)) return; int d = dir > 0 ? 0 : 1, n = plCount[e.index * 2 + d] - 1; float w = PlStrip(e.index, d, n - 1 - lane, s); if (w <= 0f || bl - br < w + 1.5f) return;
            if (dir > 0) bl -= w; else br += w;
        }
        static float PlSide(int e, int dir, int j, float s)
        {
            int key = e * 32 + dir * 16 + j; if (!plSides.TryGetValue(key, out var l)) return float.NaN; if (plSorted.Add(key)) l.Sort((a, b) => a.x.CompareTo(b.x));
            if (s <= l[0].x) return l[0].y; for (int k = 1; k < l.Count; k++) if (s <= l[k].x) return Mathf.Lerp(l[k - 1].y, l[k].y, Mathf.InverseLerp(l[k - 1].x, l[k].x, s)); return l[l.Count - 1].y;
        }
        /// <summary>The profile has every lane of this piece.</summary>
        internal static bool PlHas(CityMap.Edge e)
        {
            if (plCount.Count == 0 || !plCount.TryGetValue(e.index * 2, out int f)) return false; plCount.TryGetValue(e.index * 2 + 1, out int b);
            if (e.oneway) return f == RoadProfiles.All[Mathf.Clamp(e.profile, 0, RoadProfiles.Count - 1)].lanes + 1;
            return e.hasLset && f == e.lsNF + 1 && b == e.lsNB + 1;
        }
        /// <summary>A place across the road counted in full, even lanes (where the lane sets put an arrow) -> the same place of the same lane where the profile has that lane at s.</summary>
        static bool PlMap(CityMap.Edge e, float s, ref float lat)
        {
            if (!PlHas(e)) return false; int i = e.index, nF = plCount[i * 2] - 1, nB = e.oneway ? 0 : plCount[i * 2 + 1] - 1; float plus = e.lmPlus != 0f || e.lmMinus != 0f ? e.lmPlus : e.width * 0.5f, w = RoadProfiles.LaneM;
            float inF = plus - e.shl - (nB + (!e.oneway && e.lsCentre == 2 ? 1 : 0)) * w, inB = plus - e.shl - nB * w;   // the inner side of either direction's first lane, in even lanes
            bool fwd = nB == 0 || lat <= 0.5f * (inF + inB); if (nB > 0 && lat > inF && lat < inB) { lat = Mathf.Lerp(PlSide(i, 0, 0, s), PlSide(i, 1, 0, s), (lat - inF) / (inB - inF)); return true; }
            float x = fwd ? (inF - lat) / w : (lat - inB) / w; int n = fwd ? nF : nB, d = fwd ? 0 : 1, j = Mathf.Clamp((int)Mathf.Floor(x), 0, n - 1); float a = PlSide(i, d, j, s), b = PlSide(i, d, j + 1, s); if (float.IsNaN(a) || float.IsNaN(b)) return false;
            x -= j; float outward = fwd ? -w : w; { float st = PlStrip(i, d, j, s); if (Mathf.Abs(b - a) > st + 1.5f) a += fwd ? -st : st; } lat = x < 0f ? a + x * outward : x > 1f ? b + (x - 1f) * outward : Mathf.Lerp(a, b, x); return true;
        }
        /// <summary>The lines of the piece at s, the right-hand edge first. False: no profile lanes here.</summary>
        static bool PlLines(CityMap.Edge e, float s, Layout lay, List<LineAt> into, List<LineAt> hid)
        {
            if (!PlHas(e)) return false; int i = e.index, nF = plCount[i * 2] - 1, nB = e.oneway ? 0 : plCount[i * 2 + 1] - 1, n = lay.m.Length, w = 0, y = 0, yn = 0, whites = 0;
            for (int k = 0; k < n; k++) { if (lay.kind[k] == KYellow || lay.kind[k] == KYellowDash) yn++; else if (lay.kind[k] == KWhiteDash) whites++; }
            if (whites != nF - 1 + (nB > 0 ? nB - 1 : 0) || !e.oneway && yn != 1 && yn != 2 && yn != 4) return false;
            float F(int j) => PlSide(i, 0, j, s); float B(int j) => PlSide(i, 1, j, s);
            for (int k = n - 1; k >= 0; k--)
            {
                float lat; bool there = true; byte d = lay.kind[k];
                if (d == KEdgeM) lat = F(nF);
                else if (d == KEdgeP) lat = e.oneway ? F(0) : B(nB);
                else if (d == KWhiteDash)
                {
                    if (w < nF - 1) { int j = nF - 1 - w; lat = F(j); there = lat - F(j + 1) > PlThereM && F(j - 1) - lat > PlThereM; }
                    else { int j = w - (nF - 1) + 1; lat = B(j); there = B(j + 1) - lat > PlThereM && lat - B(j - 1) > PlThereM; }
                    w++;
                }
                else { lat = yn == 1 ? 0.5f * (F(0) + B(0)) : y < yn / 2 ? F(0) + (y == 0 ? -PlYellowM : PlYellowM) : B(0) + (y == yn - 1 ? PlYellowM : -PlYellowM); if (d == KYellowDash) there = B(0) - F(0) > PlThereM; y++; }
                if (float.IsNaN(lat)) return false; if (there) into.Add(new LineAt { k = k, lat = lat }); else hid?.Add(new LineAt { k = k, lat = lat });
            }
            return true;
        }
    }
}
