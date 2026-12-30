using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ROADSALL (12-23): WHERE TWO AGES OF ASPHALT MEET ON A PATCH. A patch wears one asphalt, its through road's, out to the rows, 10 to 30 m
    // up every arm: a side road of the other age changed its colour in the middle of its lane, with a tongue of the junction's asphalt behind
    // the stop bar. The seam lies at the bar's back edge now (the rule the old mouths have too: no strip shows between bar and crosswalk): what
    // the patch paves behind the bar wears the arm's own asphalt, paint and all. An arm without a bar keeps its seam at the row.
    // Survey patches only; PSX_CITY_SP_BARSEAM=0: as before.
    public static partial class CityMeshes
    {
        public static readonly bool SpBarSeamOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SP_BARSEAM") != "0";
        public static int SpBarSeams;
        static readonly Dictionary<int, (Vector2 a, Vector2 b)> spBarOf = new Dictionary<int, (Vector2, Vector2)>();

        /// <summary>An arm with a crosswalk and no bar (a one-way road going out): the seam lies just beyond the crosswalk.</summary>
        static void SpWalkSeams(CityMap map, JunctionSurfaces.Built js)
        {
            foreach (var kv in js.rowOf)
            {
                if (spBarOf.ContainsKey(kv.Key)) continue; var e = map.edges[kv.Key]; var ms = MarksOf(e.index); if (ms == null) continue; bool atA = js.nodes.Contains(e.a);
                float l0 = float.MaxValue, l1 = float.MinValue, d0 = 0f, d1 = 0f;
                foreach (var mk in ms) if (mk.style == MkGlyph && mk.pieces != null && mk.what == "crosswalk") foreach (var pc in mk.pieces) if (pc != null) foreach (var q in pc)
                { float d = atA ? q.y : e.length - q.y; if (d > kv.Value) continue; if (q.x < l0 - 0.3f || (q.x < l0 + 0.3f && d > d0)) { l0 = Mathf.Min(l0, q.x); d0 = d; } if (q.x > l1 + 0.3f || (q.x > l1 - 0.3f && d > d1)) { l1 = Mathf.Max(l1, q.x); d1 = d; } }
                if (l1 - l0 < 2f) continue;
                Vector2 At(float lat, float d) { float s = Mathf.Clamp(atA ? d : e.length - d, 0f, e.length); var t = e.TangentAt(s); var p = e.PointAt(s) + new Vector2(-t.y, t.x) * lat; return new Vector2(p.x - tileOrigin.x, p.y - tileOrigin.z); }
                spBarOf[e.index] = (At(l0, d0 + 0.08f), At(l1, d1 + 0.08f));
            }
        }
        static void SpAgeSplit(CityMap map, JunctionSurfaces.Built js)
        {
            if (!SpBarSeamOn || js == null || !js.survey) return; SpWalkSeams(map, js); if (spBarOf.Count == 0) return; var fs = JoFillSurface(map, js); var arms = js.res.arms; int na = arms.Count; if (na < 2) return;
            Vector2 Out(int i) { var e = map.edges[arms[i].id]; return OutDir(e, js.nodes.Contains(e.a) ? e.a : e.b).normalized; }
            for (int i = 0; i < na; i++)
            {
                var e = map.edges[arms[i].id]; var sf = SurfaceOf(e, false); if (sf == fs || !spBarOf.TryGetValue(e.index, out var bar)) continue;
                // (GROUND 145, with PSX_CITY_THRUTONE) one seam an arm: where the road itself carries the junction's asphalt on past its row (SpSeamAt), the split behind the bar laid a gray wedge between two black strips (East 4th Street at Davidson)
                if (ThruToneOn && spWeldTrims != null && !ttIn && CityParts.Here(map.nodes[js.ownerNode]) && SpSeamAt(map, spWeldTrims, e, out var sq) && (js.nodes.Contains(e.a) ? sq.a >= 0f && sq.sa == fs : sq.b < 1e9f && sq.sb == fs)) continue;
                var od = Out(i); var d = (bar.b - bar.a).normalized; if (Cross2(d, od) < 0f) { d = -d; bar = (bar.b, bar.a); } var n = new Vector2(-d.y, d.x); var p0 = bar.a + n * 0.225f;
                // behind the bar's back edge, and on this arm's side of the line half way to its neighbours
                var cut = new List<(Vector2 a, Vector2 b)> { (p0, p0 + d) }; var c = 0.5f * (bar.a + bar.b);
                for (int s = 0; s < 2 && na > 2; s++) { int k = (i + (s == 0 ? 1 : na - 1)) % na; if (k == i) continue; var ok = Out(k); var m = od + ok; if (m.sqrMagnitude < 0.04f || Vector2.Dot(od, ok) < -0.2f) continue; var x0 = new Vector2(js.origin.x - tileOrigin.x, js.origin.y - tileOrigin.z); m.Normalize(); cut.Add(Cross2(m, c - x0) > 0f ? (x0, x0 + m) : (x0, x0 - m)); }
                int nw = weldPieces.Count; bool any = false;
                for (int w = 0; w < nw; w++)
                {
                    var wp = weldPieces[w]; var inn = new List<Vector3>(wp.p); var rest = new List<List<Vector3>>(); bool hit = true;
                    foreach (var (a, b) in cut)
                    {
                        var x = new List<Vector3>(); var y = new List<Vector3>(); ClipHalfPlane(inn, a, b, true, x); ClipHalfPlane(inn, a, b, false, y); bool hx = x.Count >= 3 && PolyArea(x) > 1e-5f, hy = y.Count >= 3 && PolyArea(y) > 1e-5f;
                        if (!hx) { hit = false; break; } if (hy) { rest.Add(y); inn = x; }
                    }
                    if (!hit) continue; int slot = System.Array.IndexOf(buckets, wp.bk); if (slot < 0) continue; int prof = wp.st == null ? -1 : RoadSlot(slot, out int pr, out _) ? pr : -1; if (wp.st != null && prof < 0) continue;
                    foreach (var q in rest) weldPieces.Add(new WeldPiece { p = q, bk = wp.bk, st = wp.st, qi = wp.qi, c0 = wp.c0, c1 = wp.c1 });
                    wp.p = inn; wp.bk = buckets[(int)SlotOf(wp.st == null ? JunctionProfile : prof, sf)]; any = true;
                }
                if (any) SpBarSeams++;
            }
        }
    }
}
