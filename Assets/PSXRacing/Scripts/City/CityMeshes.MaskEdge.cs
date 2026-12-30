using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  A PIECE OF ROAD ACROSS A CROSSING'S EDGE IS CUT THERE, NOT TAKEN AWAY WHOLE (GROUND, PC145). Pineville-Matthews Road at (-2944.6, -10762.9): two holes in the lanes,
    //  13 in deep to the ground, where the road's strip meets the crossing's own surface at a slant.
    //
    //  THE CAUSE. One owner per surface (RsMasked): inside a crossing's outline only its own surface is laid. The road's strip is laid in cells, a lane wide and up to a few
    //  metres long, and a cell was left out whole when its MIDDLE lay inside the outline. What of it lay outside was left out too, and nothing else covers that.
    //
    //  THE RULE    A cell of road pavement whose middle is inside keeps what lies outside the crossing's own triangles, cut at their edge, where that edge is the row the road
    //  joins at; past a curb line nothing is laid (there it would stick out into the walk). Pieces narrower than MeNarrowM are left out.
    //  Curbs, walks, medians and grass keep the rule of the middle. PSX_CITY_MASKEDGE=1 (OFF: as PC144).
    // ======================================================================
    public static partial class CityMeshes
    {
        public static bool MaskEdgeOn = System.Environment.GetEnvironmentVariable("PSX_CITY_MASKEDGE") != "0";
        const float MeNarrowM = 0.02f, MeLeastM2 = 0.004f;
        public static int MeCells; public static float MeArea;
        static HashSet<Bucket> meRoad;
        static bool MeIsRoad(Bucket b)
        {
            if (meRoad == null) { var h = new HashSet<Bucket>(); foreach (var s in RoadAndStructureSlots) if (s != Slot.Concrete && s != Slot.DeckFloor) h.Add(buckets[(int)s]); meRoad = h; } return meRoad.Contains(b);
        }
        static bool MeOut(Vector3 p) => !RsMasked(p);

        /// <summary>Is the crossing's edge nearest to the point (local to the crossing) a row where a road joins, with the point straight out from it?</summary>
        static bool MeAtRow(JunctionSurfaces.Built j, Vector2 q)
        {
            var r = j.res; if (r.rowR == null || r.rowL == null) return false; float all = float.MaxValue, row = float.MaxValue;
            for (int i = 0; i < r.rowR.Length; i++)
            {
                var d = r.rowL[i] - r.rowR[i]; float l2 = d.sqrMagnitude; if (l2 < 1e-6f) continue; float t = Vector2.Dot(q - r.rowR[i], d) / l2; if (t < 0f || t > 1f) continue; row = Mathf.Min(row, (r.rowR[i] + d * t - q).magnitude);
            }
            if (row > 12f) return false; int n = r.ringOuter.Count;
            for (int i = 0; i < n; i++) { var a = r.ringOuter[i]; var d = r.ringOuter[(i + 1) % n] - a; float l2 = d.sqrMagnitude; float t = l2 > 1e-10f ? Mathf.Clamp01(Vector2.Dot(q - a, d) / l2) : 0f; all = Mathf.Min(all, (a + d * t - q).magnitude); }
            return row <= all + 0.02f;
        }

        /// <summary>What the rule of the middle leaves out of a cell (n corners): the parts of it outside every crossing's triangles, laid.</summary>
        static void MeRest(Bucket bk, int n, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
        {
            if (!MaskEdgeOn || rsOwn || !MeIsRoad(bk) || !CityParts.Here(new Vector2(a.x + rsOrigin.x, a.z + rsOrigin.z))) return;
            if (!(MeOut(a) || MeOut(b) || MeOut(c) || (n == 4 && MeOut(d)))) return;
            float x0 = Mathf.Min(a.x, Mathf.Min(b.x, c.x)), x1 = Mathf.Max(a.x, Mathf.Max(b.x, c.x)), z0 = Mathf.Min(a.z, Mathf.Min(b.z, c.z)), z1 = Mathf.Max(a.z, Mathf.Max(b.z, c.z));
            if (n == 4) { x0 = Mathf.Min(x0, d.x); x1 = Mathf.Max(x1, d.x); z0 = Mathf.Min(z0, d.z); z1 = Mathf.Max(z1, d.z); }
            var cur = new List<List<SpV>> { new List<SpV> { new SpV { p = a, uv = ua }, new SpV { p = b, uv = ub }, new SpV { p = c, uv = uc } } };
            if (n == 4) cur.Add(new List<SpV> { new SpV { p = a, uv = ua }, new SpV { p = c, uv = uc }, new SpV { p = d, uv = ud } });
            var mid = n == 4 ? 0.25f * (a + b + c + d) : (a + b + c) / 3f;
            JunctionSurfaces.Built at = null;   // (the one whose outline holds the cell's middle)
            foreach (var j in rsHere)
            {
                var r = j.res; float ox = j.origin.x - rsOrigin.x, oz = j.origin.y - rsOrigin.z; if (x1 < j.min.x + ox || x0 > j.max.x + ox || z1 < j.min.y + oz || z0 > j.max.y + oz) continue;
                if (DeckMaskOn && OtherLevel(j, new Vector2(mid.x - ox, mid.z - oz), mid.y + rsOrigin.y)) continue; if (JunctionOutline.InPoly(r.outline, new Vector2(mid.x - ox, mid.z - oz))) at = j;
                for (int t = 0; t + 2 < r.tris.Count && cur.Count > 0; t += 3)
                {
                    Vector2 A = r.fillVerts[r.tris[t]], B = r.fillVerts[r.tris[t + 1]], C = r.fillVerts[r.tris[t + 2]]; A.x += ox; A.y += oz; B.x += ox; B.y += oz; C.x += ox; C.y += oz;
                    if (Mathf.Max(A.x, Mathf.Max(B.x, C.x)) < x0 || Mathf.Min(A.x, Mathf.Min(B.x, C.x)) > x1 || Mathf.Max(A.y, Mathf.Max(B.y, C.y)) < z0 || Mathf.Min(A.y, Mathf.Min(B.y, C.y)) > z1) continue;
                    if ((B.x - A.x) * (C.y - A.y) - (C.x - A.x) * (B.y - A.y) < 1e-5f) continue;
                    var next = new List<List<SpV>>(cur.Count + 2);
                    foreach (var pc in cur)
                    {
                        var ins = SpHalf(SpHalf(SpHalf(pc, A, B, 0f, true), B, C, 0f, true), C, A, 0f, true); if (ins.Count < 3 || SpArea3(ins) < 1e-5f) { next.Add(pc); continue; }
                        var rest = pc; for (int k = 0; k < 3 && rest.Count >= 3; k++) { var p = k == 0 ? A : k == 1 ? B : C; var q = k == 0 ? B : k == 1 ? C : A; var o = SpHalf(rest, p, q, 0f, false); if (o.Count >= 3 && SpArea3(o) > 1e-5f) next.Add(o); rest = SpHalf(rest, p, q, 0f, true); }
                    }
                    cur = next;
                }
                if (cur.Count == 0) return;
            }
            float area = 0f; foreach (var pc in cur) area += SpArea3(pc); if (area < MeLeastM2) return;
            bool own = rsOwn; rsOwn = true; float laid = 0f;
            try
            {
                foreach (var pc in cur)
                {
                    var g = Vector3.zero; foreach (var v in pc) g += v.p; g /= pc.Count; if (at != null && !MeAtRow(at, new Vector2(g.x + rsOrigin.x, g.z + rsOrigin.z) - at.origin)) continue;
                    float ar = SpArea3(pc), len = 0f; for (int i = 0; i < pc.Count; i++) for (int k = i + 1; k < pc.Count; k++) len = Mathf.Max(len, (pc[i].p - pc[k].p).sqrMagnitude); if (ar < MeNarrowM * Mathf.Sqrt(len) * 0.5f) continue; laid += ar;
                    for (int q = 1; q + 1 < pc.Count; q++) bk.Tri(pc[0].p, pc[q].p, pc[q + 1].p, pc[0].uv, pc[q].uv, pc[q + 1].uv);
                }
            }
            finally { rsOwn = own; }
            if (laid <= 0f) return; MeCells++; MeArea += laid;
            if (MsTrace != null) MsTrace(string.Format(System.Globalization.CultureInfo.InvariantCulture, "REST {0:0.0} {1:0.0} y {2:0.00} laid {3:0.000} m2 of {4:0.000}", mid.x + rsOrigin.x, mid.z + rsOrigin.z, mid.y + rsOrigin.y, laid, 0.5f * (Mathf.Abs((c.x - a.x) * (b.z - a.z) - (b.x - a.x) * (c.z - a.z)) + (n == 4 ? Mathf.Abs((d.x - a.x) * (c.z - a.z) - (c.x - a.x) * (d.z - a.z)) : 0f))));
        }
    }
}
