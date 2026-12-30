using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  POLES IN THE PLANTING STRIP (GROUND, 12-26; PSX_CITY_WALKSTRIP=1). Where the sidewalk lies behind a strip of lawn (CityMeshes.WalkStrip.cs)
    //  the utility poles stand in that strip, as they do along the real streets; their old places (the clear zone and a metre) are on the walk
    //  there. A station whose strip is too narrow, or has driveways and crosswalks all along, stands right behind the walk, else at its usual
    //  places. A station is given up only where no such place is free, as before.
    // ======================================================================
    public static partial class CityPoles
    {
        static readonly float[] StripNudges = { 0f, 2f, -2f, 4f, -4f, 6f, -6f, 9f, -9f, 12f, -12f };
        /// <summary>A foot's least distance from the pavement's edge (an arterial's curb: 2 ft and half a pole) and from the walk.</summary>
        const float StripFromRoadM = 0.75f, StripFromWalkM = 0.35f, StripFromCornerM = 3f;
        public static int StripStood, StripBehind;

        static bool StripStand(int chain, int k, int ei, float s, int side, float clear, bool inStrip, out Decision d)
        {
            d = new Decision(); var map = mapNow; var e = map.edges[ei]; var L = lines;
            foreach (float dS in StripNudges)
            {
                float s2 = s + dS; if (s2 < 0.5f || s2 > e.length - 0.5f || e.ElevatedAt(s2)) continue;
                if (!CityMeshes.WalkBandNear(map, e, -side, s2, out float a, out _, out float b)) continue;   // (the walk builder's left is +1, here the right is)
                if (s2 < trimsNow.atA[e.index] + StripFromCornerM || s2 > e.length - trimsNow.atB[e.index] - StripFromCornerM) continue;   // (at a corner the walk turns across the strip)
                if (inStrip && a < StripFromRoadM + StripFromWalkM) continue;
                float off = inStrip ? Mathf.Clamp(0.5f * a, StripFromRoadM, a - StripFromWalkM) : Mathf.Max(b + StripFromWalkM + 0.15f, clear + 0.5f);
                var p = e.PointAt(s2); var t = e.TangentAt(s2); var outward = new Vector2(t.y, -t.x) * side; LineModel.Extents(e, s2, out float eM, out float eP); var f = p + outward * (Mathf.Max(e.PaveEdgeM(s2, side), side > 0 ? eM : eP) + off);
                if (Uptown(map, f) || InMyersPark(f)) continue;
                { float d0 = CityMeshes.JunctionPavementDistance(map, trimsNow, f, 8f); if (d0 < 8f && d0 < (inStrip ? a - StripFromWalkM : CityMeshes.CornerWalkReach(map, f, CornerWalkM))) continue; }   // (a corner's walk goes its own way)
                // the mask's pavement and clear zone are cells of 2 m, half a cell wide of the mark: in the strip the roads themselves are asked
                byte bits = (byte)(RoadsideOccupancy.StaticAt(map, trimsNow, buildingsNow, f) & ~(RoadsideOccupancy.Pavement | RoadsideOccupancy.Clear)); if (bits != 0) continue;
                if (!StripRoadsClear(map, f, inStrip ? StripFromRoadM - 0.1f : Mathf.Min(clear, off - 0.05f)) || CityMeshes.WsCrossed(map, trimsNow, f, 0.9f) || CityMeshes.FootOnRoad(map, trimsNow, f, 0.3f)) continue;
                float roadY = e.YAt(s2), ground = Mathf.Min(CityMeshes.SharedGroundAt(map, trimsNow, buildingsNow, f.x, f.y), CityElevation.GroundY(map, f.x, f.y)); if (Mathf.Abs(ground - roadY) > MaxBankM) continue;
                float h = Mathf.Lerp(MinHeightM, MaxHeightM, Hash01(chain, k, 7)), footY = ground - SinkM, top = footY + h, lensY = Mathf.Clamp(roadY + LensOverRoadM, footY + LensOverFootM, top - LensUnderTopM);
                var lens = f - outward * Mathf.Clamp(off - ArmBackM, ArmMinM, ArmMaxM);
                d = new Decision
                {
                    standing = true,
                    pole = new Pole { chain = chain, k = k, edge = ei, s = s2, foot = new Vector3(f.x, footY, f.y), top = top, outward = outward, along = t * L.dirOf[ei], lens = new Vector3(lens.x, lensY, lens.y), levels = L.levelsOf[chain], roadY = roadY },
                };
                if (inStrip) StripStood++; else StripBehind++; return true;
            }
            return false;
        }

        static readonly System.Collections.Generic.HashSet<int> stripSegs = new System.Collections.Generic.HashSet<int>();
        /// <summary>Is a point at least keep metres off every road's drawn edge?</summary>
        static bool StripRoadsClear(CityMap map, Vector2 p, float keep)
        {
            stripSegs.Clear(); map.EdgeSegsInRect(p - Vector2.one * 25f, p + Vector2.one * 25f, stripSegs);
            foreach (int packed in stripSegs)
            {
                var e = map.edges[packed >> 12]; int si = packed & 0xFFF; if (e.tunnel) continue; Vector2 a = e.pts[si], ab = e.pts[si + 1] - a; float l2 = ab.sqrMagnitude, tq = l2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / l2) : 0f, at = e.s[si] + Mathf.Sqrt(l2) * tq;
                var v = p - (a + ab * tq); if (v.magnitude - e.PaveEdgeM(at, v.x * ab.y - v.y * ab.x > 0f ? 1 : -1) < keep) return false;
            }
            return true;
        }
    }
}
