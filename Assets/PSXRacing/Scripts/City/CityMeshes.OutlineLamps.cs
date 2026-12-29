using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  STREET LAMPS AT A JUNCTION ON ITS SURVEYED OUTLINE (GROUND, 12-28).
    //
    //  THE FAULT. At the five rings of Oakdale Road 21 street lamps stood within 260 ft of the middles, and 2 after the outlines were laid; at an ordinary
    //  crossing one of five was missing. TWO CAUSES. (1) A lamp is stood along a street's own drawn edge, station by station. A piece that lies wholly inside an
    //  outline has no drawn edge (the junction's sheet is its pavement), and an arm's begins only at its row: every station before it was gone.
    //  (2) A post keeps out of a junction by a disc round the node, as far as its farthest corner. An outline reaches 300 to 1,200 ft: the disc covered whole
    //  blocks beside the pavement.
    //  THE RULE HERE. A street that touches an outline keeps the stations it had before the outline, by the trims before it. Where the station lies in the
    //  outline the post stands behind the outline's own curb, straight across from the street; and what it keeps clear of is the outline itself, not a disc.
    //  Only with PSX_CITY_OUTLINELAMPS=1 beside PSX_CITY_OUTLINE145=1; without it the lamps are as they were.
    // ======================================================================
    public static partial class CityMeshes
    {
        static readonly bool olLampsEnv = System.Environment.GetEnvironmentVariable("PSX_CITY_OUTLINELAMPS") == "1";
        static bool OutlineLampsOn => Outline145On && olLampsEnv && olOf.Count > 0;
        /// <summary>The curb of an outline across from a station, while a lamp is tried on it (<see cref="TryLamp"/> reads it in the place of the drawn edge).</summary>
        static bool olHit; static Vector2 olHitAt, olHitOut; static float olHitY;
        public static int OlLampsTried, OlLampsStood; public static readonly int[] OlLampWhy = new int[LampRejectCount];

        static bool OlLampEdge(CityMap.Edge e) => OutlineLampsOn && (olOf.ContainsKey(e.a) || olOf.ContainsKey(e.b));

        /// <summary>A piece the junction's sheet has swallowed whole: its stations, on the outline's curb.</summary>
        static void OlLampsInside(CityMap map, Trims trims, TileMeshes tm, CityMap.Edge e, Vector2 min, Vector2 max)
        {
            if (!OlLampEdge(e)) return; sections.Clear(); PlaceLamps(map, trims, tm, e, min, max);
        }

        /// <summary>The trims before the outlines were laid: what a street's stations are counted from.</summary>
        static Trims OlLampTrims(Trims trims, bool on) => on && surfFrom != null && ReferenceEquals(surfTrims, trims) ? surfFrom : trims;

        /// <summary>One post at a station of a street that touches an outline: on the street's own edge where it is drawn, else on the outline's curb.</summary>
        static int LampAt(CityMap map, Trims trims, TileMeshes tm, CityMap.Edge e, float s, int side, float height, byte kind, float speed, bool ol)
        {
            int n = sections.Count; if (!ol || (n >= 2 && s > sections[0].s + 0.5f && s < sections[n - 1].s - 0.5f)) return TryLamp(map, trims, tm, e, s, side, height, kind, speed);
            var x = OlAt(e, s); if (x == null) return LampRejectSide; OlLampsTried++; int why = OlCurbAcross(x, e, s, side) ? OlPost(map, trims, tm, e, s, side, height, kind, speed) : LampRejectSide;
            if (why == 0) OlLampsStood++; else OlLampWhy[why]++; return why;
        }
        /// <summary>The outline a street's line lies in at s: a piece inside it, or an arm before its row.</summary>
        static OlRec OlAt(CityMap.Edge e, float s)
        {
            OlRec x = null; if (olOf.TryGetValue(e.a, out var xa) && (xa.b.inside.Contains(e.index) || (xa.b.rowOf.TryGetValue(e.index, out float ra) && ArmAt(xa, e.index, true) && s <= ra + 0.5f))) x = xa;
            else if (olOf.TryGetValue(e.b, out var xb) && (xb.b.inside.Contains(e.index) || (xb.b.rowOf.TryGetValue(e.index, out float rb) && ArmAt(xb, e.index, false) && s >= e.length - rb - 0.5f))) x = xb;
            return x;
        }
        /// <summary>The post behind the curb point that <see cref="olHitAt"/> names: in the strip before a ring's walk, behind that walk, or as along any street.</summary>
        static int OlPost(CityMap map, Trims trims, TileMeshes tm, CityMap.Edge e, float s, int side, float height, byte kind, float speed)
        {
            int why = LampRejectSide; olHit = true;
            try
            {
                float[] offs = OlWalkBack(olHitAt, out float gap, out float back) ? (gap >= 1.1f ? new[] { Mathf.Clamp(0.5f * gap, 0.75f, gap - 0.35f), back + 0.4f } : new[] { back + 0.4f }) : null;
                if (offs == null) why = TryLamp(map, trims, tm, e, s, side, height, kind, speed);
                else foreach (float o in offs) { why = TryLamp(map, trims, tm, e, s, side, height, kind, speed, 0f, o); if (why == 0) break; }
            }
            finally { olHit = false; }
            return why;
        }
        /// <summary>No post fits across from the station nor a few steps along the street (a ring's pieces are 50 ft long, with an arm at either end): the nearest place on the outline's curb that takes one, within 80 ft and 60 ft from any other lamp of the tile.</summary>
        static bool OlLampNear(CityMap map, Trims trims, TileMeshes tm, CityMap.Edge e, float s, int side, float height, byte kind, float speed)
        {
            var x = OlAt(e, s); if (x == null) return false; var o = x.b.res.outline; int n = o.Count; var p = e.PointAt(s) - x.b.origin; var c = new List<(float d, int i, float v)>();
            for (int i = 0; i < n; i++) { Vector2 a = o[i], q = o[(i + 1) % n] - a; float l = q.magnitude; if (l < 1e-3f) continue; int m = Mathf.Max(1, Mathf.CeilToInt(l / 2f)); for (int k = 0; k < m; k++) { float v = (k + 0.5f) / m, d = (a + q * v - p).magnitude; if (d < 24f) c.Add((d, i, v)); } }
            c.Sort((u, w) => u.d != w.d ? u.d.CompareTo(w.d) : u.i != w.i ? u.i.CompareTo(w.i) : u.v.CompareTo(w.v));
            foreach (var (_, i, v) in c)
            {
                Vector2 h = Vector2.Lerp(o[i], o[(i + 1) % n], v), w = (o[(i + 1) % n] - o[i]).normalized, nor = new Vector2(w.y, -w.x); if (JunctionOutline.InPoly(o, h + nor * 0.05f)) nor = -nor; if (!OlFree(x, h)) continue;
                bool near = false; foreach (var l in tm.lamps) if (l.kind <= 2 || IsAcornKind(l.kind)) { float dx = l.foot.x + tm.origin.x - x.b.origin.x - h.x, dz = l.foot.z + tm.origin.z - x.b.origin.y - h.y; if (dx * dx + dz * dz < 18f * 18f) { near = true; break; } } if (near) continue;
                olHitAt = h + x.b.origin; olHitOut = nor; olHitY = x.b.res.HeightAt(h); if (OlPost(map, trims, tm, e, s, side, height, kind, speed) == 0) { OlLampsStood++; return true; }
            }
            return false;
        }
        /// <summary>No arm goes on at this place of the outline, and no driveway or street the map does not have.</summary>
        static bool OlFree(OlRec x, Vector2 h)
        {
            var r = x.b.res; for (int k = 0; k < r.arms.Count; k++) if (PvSeg(h, r.rowR[k], r.rowL[k]) < 1.5f) return false; foreach (var m in x.mouths) if (PvSeg(h + x.b.origin, m.a, m.b) < 1.5f) return false; return true;
        }

        /// <summary>Straight across from the street's line at s to the outline's curb: the place, its outward direction and the pavement's height there. None where the way runs out along an arm or a mouth, or meets the curb at a slant.</summary>
        static bool OlCurbAcross(OlRec x, CityMap.Edge e, float s, int side)
        {
            var b = x.b; var o = b.res.outline; int n = o.Count; var p = e.PointAt(s) - b.origin; var t = e.TangentAt(s); var d = new Vector2(-t.y, t.x) * side; if (!JunctionOutline.InPoly(o, p)) return false;
            float best = 40f; int at = -1;
            for (int i = 0; i < n; i++)
            {
                Vector2 a = o[i], q = o[(i + 1) % n] - a; float den = Cross2(d, q); if (Mathf.Abs(den) < 1e-6f) continue; float u = Cross2(a - p, q) / den, v = Cross2(a - p, d) / den; if (u < 0.05f || u >= best || v < -1e-4f || v > 1.0001f) continue; best = u; at = i;
            }
            if (at < 0) return false; Vector2 A = o[at], B = o[(at + 1) % n], h = p + d * best, w = (B - A).normalized, nor = new Vector2(w.y, -w.x); if (JunctionOutline.InPoly(o, h + nor * 0.05f)) nor = -nor; if (Vector2.Dot(nor, d) < 0.6f) return false;
            if (!OlFree(x, h)) return false;
            olHitAt = h + b.origin; olHitOut = nor; olHitY = b.res.HeightAt(h); return true;
        }

        /// <summary>At a ring: the strip before the walk and the walk's back edge, from the curb point nearest to h.</summary>
        static bool OlWalkBack(Vector2 h, out float gap, out float back)
        {
            gap = back = 0f; if (!RoundaboutOn || !RbReady()) return false; float best = 2.5f * 2.5f; bool any = false;
            foreach (var g in rbRings) foreach (var l in g.lines) for (int i = 0; i < l.p.Length; i++) { float d = (l.p[i] - h).sqrMagnitude; if (d >= best) continue; best = d; any = l.walk > 0.05f; gap = l.gap[i]; back = l.gap[i] + l.walk; }
            return any;
        }

        /// <summary>On a walk that leaves the curb of a ring for a crossing, or beside a yield sign.</summary>
        static bool OlOnPath(Vector2 p)
        {
            if (!RoundaboutOn || !RbReady()) return false;
            foreach (var g in rbRings)
            {
                foreach (var q in g.paths) for (int i = 0; i + 1 < q.l.Length; i++) if (PvSeg(p, 0.5f * (q.l[i] + q.r[i]), 0.5f * (q.l[i + 1] + q.r[i + 1])) < 0.5f * (q.l[i] - q.r[i]).magnitude + 0.3f) return true;
                foreach (var y in g.yields) if ((y.at - p).sqrMagnitude < 2.25f) return true;
            }
            return false;
        }

        /// <summary>A post keeps clear of an outline by its own shape: a metre behind its curb (a little less, so that a post in the strip before a walk stands).</summary>
        static bool OlLampOn(OlRec x, Vector2 foot)
        {
            float k = 0.65f; var q = foot - x.b.origin; if (q.x < x.b.min.x - k || q.y < x.b.min.y - k || q.x > x.b.max.x + k || q.y > x.b.max.y + k) return false;
            var o = x.b.res.outline; if (JunctionOutline.InPoly(o, q)) return true; for (int i = 0; i < o.Count; i++) if (PvSeg(q, o[i], o[(i + 1) % o.Count]) < k) return true; return false;
        }
    }
}
