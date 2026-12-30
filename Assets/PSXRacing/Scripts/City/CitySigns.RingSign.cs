using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  THE ARROWS ON A ROUNDABOUT'S MIDDLE (GROUND 145, 12-30). MUTCD R6-4b: a white plate, 60 x 24 in, three black chevrons that point
    //  to the right, on the middle island across from every entry, so that a driver sees from far that he goes round it to the right.
    //  Where: on the line from the ring's middle to the entry lane, 3 ft inside the lawn's outer edge, on the lawn as built.
    //  The entries are those of the ring's plan (its yield signs). PSX_CITY_ROUNDABOUT=1; else nothing here runs.
    // ======================================================================
    public static partial class CityMeshes
    {
        static readonly Dictionary<long, List<(Vector3 foot, Vector2 look)>> rbArrows = new Dictionary<long, List<(Vector3, Vector2)>>();
        public static int RbArrowsStood, RbArrowsNoLawn;

        /// <summary>The arrow plates of the ring middles laid in this tile (once), or null.</summary>
        internal static List<(Vector3 foot, Vector2 look)> TakeRingArrows(int tx, int tz) { long key = LKey(tx, tz); if (!rbArrows.TryGetValue(key, out var l)) return null; rbArrows.Remove(key); return l; }

        /// <summary>The places on one ring's middle as built (corner k at V(k)).</summary>
        static void RbArrowPlaces(RbPatch p, int tx, int tz, System.Func<int, Vector3> V)
        {
            foreach (var g in rbRings)
            {
                if (g.id != p.ring || g.yields.Count == 0) continue; var parts = new List<RbPatch>(); foreach (var l in rbAt.Values) foreach (var q in l) if (q.ring == g.id) parts.Add(q);   // a middle on a tile's border is cut in two
                foreach (var (at, up) in g.yields)
                {
                    // the yield sign stands right of the entry lane: the lane's middle is 3 m to its left
                    var look = (at + new Vector2(up.y, -up.x) * 3f - g.c).normalized; float edge = -1f;
                    for (float d = 0f; d < 40f; d += 0.25f) { bool on = false; foreach (var q in parts) if (Lawn(q, g.c + look * d, null, out _)) { on = true; break; } if (!on) break; edge = d; }
                    var spot = g.c + look * (edge - 0.9f); if (edge < 2f) { RbArrowsNoLawn++; continue; }
                    if (!Lawn(p, spot, V, out var foot)) continue;   // the part in the other tile holds it
                    long key = LKey(tx, tz); if (!rbArrows.TryGetValue(key, out var l2)) rbArrows[key] = l2 = new List<(Vector3, Vector2)>(); l2.Add((foot, look));
                }
            }
            static bool Lawn(RbPatch p, Vector2 q, System.Func<int, Vector3> V, out Vector3 on)
            {
                on = default;
                for (int i = 0; i + 2 < p.tri.Length; i += 3)
                {
                    if (p.mat[i / 3] != RbGrass) continue; Vector2 a = p.p[p.tri[i]], b = p.p[p.tri[i + 1]] - a, c = p.p[p.tri[i + 2]] - a, r = q - a; float D = b.x * c.y - b.y * c.x; if (Mathf.Abs(D) < 1e-6f) continue;
                    float s = (r.x * c.y - r.y * c.x) / D, t = (b.x * r.y - b.y * r.x) / D; if (s < -1e-4f || t < -1e-4f || s + t > 1.0002f) continue;
                    if (V == null) return true; float y0 = V(p.tri[i]).y, y1 = V(p.tri[i + 1]).y, y2 = V(p.tri[i + 2]).y; on = new Vector3(q.x, y0 + s * (y1 - y0) + t * (y2 - y0), q.y); return true;
                }
                return false;
            }
        }
    }

    public static partial class CitySigns
    {
        /// <summary>The arrow plates of the ring middles in this tile (after every other sign: what stands already stays).</summary>
        static void RingArrows(RoadsideOccupancy occ, int tx, int tz)
        {
            var l = CityMeshes.TakeRingArrows(tx, tz); if (l == null) return;
            foreach (var (foot, look) in l)
            {
                var p = new Vector2(foot.x, foot.z); bool taken = (occ.At(p) & (byte)(RoadsideOccupancy.Building | RoadsideOccupancy.Other)) != 0; if (taken || !OffPoles(p, p, 0.4f)) { Debug.LogWarning($"[Roundabouts] no arrows at ({p.x:0.0},{p.y:0.0}): {(taken ? "the ground is taken" : "a pole")}"); continue; }
                RingArrow(foot, look); occ.MarkCapsule(p, p, 0.8f + RoadsideOccupancy.CellPadM, RoadsideOccupancy.Other); CityMeshes.RbArrowsStood++;
            }
        }

        static void RingArrow(Vector3 at, Vector2 look)
        {
            Vector3 up = Vector3.up, n = new Vector3(look.x, 0f, look.y).normalized, r = Vector3.Cross(n, up).normalized;   // r: the driver's right
            const float hw = 0.762f, hh = 0.305f, foot = 1.22f, post = 0.026f, thick = 0.006f, gap = 0.46f;   // 60 x 24 in, its lower edge 4 ft over the lawn
            float head = foot + 2f * hh - 0.04f; for (int s = -1; s <= 1; s += 2) GBox(at + r * (s * gap) + up * (0.5f * (head - 0.3f)) - n * (post + thick), r, up, n, post, 0.5f * (head + 0.3f), post, CityGuideFont.Galv, true);
            var c = at + up * (foot + hh); GBox(c - n * (0.5f * thick), r, up, n, hw, hh, 0.5f * thick, CityGuideFont.Alum, false); GQuadAt(c - r * hw + up * hh, c + r * hw + up * hh, c + r * hw - up * hh, c - r * hw - up * hh, n, CityGuideFont.SolidWhite);
            bool was = legendLead; legendLead = true; Vector3 P(float x, float y) => c + n * 0.002f + r * x + up * y; void Ink(Vector3 a, Vector3 b, Vector3 e, Vector3 f) => GQuadAt(a, b, e, f, n, CityGuideFont.SolidBlack);
            const float h = 0.215f, w = 0.20f, reach = 0.215f;   // one chevron: half its height, its stroke along the plate, how far its point leads
            for (int k = -1; k <= 1; k++) { float x = k * 0.46f - 0.5f * (w + reach); Ink(P(x, h), P(x + w, h), P(x + w + reach, 0f), P(x + reach, 0f)); Ink(P(x + reach, 0f), P(x + w + reach, 0f), P(x + w, -h), P(x, -h)); }
            const float rim = 0.016f; float ix = hw - 0.03f, iy = hh - 0.03f, jx = ix + rim, jy = iy + rim;                                                                       // the thin black border
            Ink(P(-jx, jy), P(jx, jy), P(ix, iy), P(-ix, iy)); Ink(P(ix, iy), P(jx, jy), P(jx, -jy), P(ix, -iy)); Ink(P(-ix, -iy), P(ix, -iy), P(jx, -jy), P(-jx, -jy)); Ink(P(-jx, jy), P(-ix, iy), P(-ix, -iy), P(-jx, -jy));
            legendLead = was;
        }
    }
}
