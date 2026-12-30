using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  THE THROUGH ROAD KEEPS ITS OWN PLANE (GROUND 12-30, found by LANES on W.T. Harris, where the exit to University City Boulevard leaves, 6447,12992). Inside a surveyed
    //  outline every street kept its height along its LINE, and between the lines the surface was a mean by distance. Beside an exit that drops away the main road's right lane
    //  tilted after the ramp, 6 in at its edge line, and came back up to its own level within 12 ft behind the nose: a hump at road speed, and a jog in every line on it.
    //  Now one street goes through each junction (the highest class with an arm on both sides, the same name first, then the wider), and its whole pavement, edge to edge, lies
    //  at its own height, both halves of a divided one. Ramps, turn bays and side streets are fitted to it outside its edge, over ThBlendM, and still meet their own rows.
    //  PSX_CITY_THRUPLANE=1 with PSX_CITY_OUTLINEPROFILE=1 (off: the surface as it was).
    // ======================================================================
    public static partial class CityMeshes
    {
        public static readonly bool ThruPlaneOn = System.Environment.GetEnvironmentVariable("PSX_CITY_THRUPLANE") == "1";
        public static int ThPlanes, ThCross; public static readonly List<string> ThNone = new List<string>();
        static void OlThru(CityMap map, JunctionSurfaces.Built b)
        {
            var r = b.res; r.thru = null; r.cross = null; foreach (int ei in b.inside) if (map.edges[ei].roundabout) return;
            Vector2 Head(int ei, bool fromA) { var e = map.edges[ei]; float l = Mathf.Min(12f, e.length); return fromA ? (e.PointAt(l) - e.PointAt(0f)).normalized : (e.PointAt(e.length - l) - e.PointAt(e.length)).normalized; }
            var A = new List<(int id, bool fromA, Vector2 h)>(); foreach (var a in r.arms) { var e = map.edges[a.id]; if (!e.link && !e.tunnel && !e.roundabout && !b.inside.Contains(a.id) && b.rowOf.ContainsKey(a.id)) A.Add((a.id, a.fromA, Head(a.id, a.fromA))); }
            float Wide(CityMap.Edge e) => PlannedEdge(e, 1, 0.5f * e.length) + PlannedEdge(e, -1, 0.5f * e.length);
            int bi = -1, bj = -1; float best = float.MinValue;
            for (int i = 0; i < A.Count; i++) for (int j = i + 1; j < A.Count; j++)
            {
                if (Vector2.Dot(A[i].h, A[j].h) > -0.7f) continue; var e = map.edges[A[i].id]; var f = map.edges[A[j].id]; bool same = !string.IsNullOrEmpty(e.name) && e.name == f.name;
                float v = 1000f * Mathf.Min(e.cls, f.cls) + (same ? 300f : 0f) + Wide(e) + Wide(f); if (v > best + 1e-3f) { best = v; bi = i; bj = j; }
            }
            if (bi < 0) { ThNone.Add(b.ownerNode.ToString()); return; }
            // both halves of a divided street, and every piece of it between the arms
            var u = (A[bi].h - A[bj].h).normalized; int cls = Mathf.Min(map.edges[A[bi].id].cls, map.edges[A[bj].id].cls); string n0 = map.edges[A[bi].id].name, n1 = map.edges[A[bj].id].name;
            bool Is(CityMap.Edge e, Vector2 h) => !e.link && !e.tunnel && e.cls >= cls && (e.name == n0 || e.name == n1) && Mathf.Abs(Vector2.Dot(h, u)) > 0.7f;
            var L = new List<(Vector2[], float[], float[], float[])>(); var M = L;
            void Line(int ei, float s0, float s1)
            {
                var e = map.edges[ei]; if (s1 - s0 < 0.5f) return; int n = Mathf.Max(1, Mathf.CeilToInt((s1 - s0) / 3f)); var q = new Vector2[n + 1]; var y = new float[n + 1]; var hl = new float[n + 1]; var hr = new float[n + 1];
                for (int i = 0; i <= n; i++) { float s = Mathf.Lerp(s0, s1, i / (float)n); q[i] = e.PointAt(s) - b.origin; y[i] = e.YAt(s); hl[i] = PlannedEdge(e, 1, s); hr[i] = PlannedEdge(e, -1, s); }
                M.Add((q, y, hl, hr));
            }
            foreach (int ei in b.inside) { var e = map.edges[ei]; if (e.length > 0.5f && Is(e, (e.PointAt(e.length) - e.PointAt(0f)).normalized)) Line(ei, 0f, e.length); }
            foreach (var (id, fromA, h) in A) { var e = map.edges[id]; if (!Is(e, h)) continue; float row = b.rowOf[id]; if (fromA) Line(id, 0f, Mathf.Min(row, e.length)); else Line(id, Mathf.Max(0f, e.length - row), e.length); }
            if (L.Count == 0) return; r.thru = L; ThPlanes++;
            // another street of about the same rank that goes straight across (Tryon at University City Boulevard, the Harris link with its south arm): there the two share the surface, as before
            var B = new List<(int id, bool fromA, Vector2 h, float row)>(); foreach (var a in r.arms) { var e = map.edges[a.id]; if (!e.tunnel && !b.inside.Contains(a.id) && b.rowOf.TryGetValue(a.id, out float row)) { var h = Head(a.id, a.fromA); if (Mathf.Abs(Vector2.Dot(h, u)) < 0.7f) B.Add((a.id, a.fromA, h, row)); } }
            float mw = Mathf.Max(Wide(map.edges[A[bi].id]), Wide(map.edges[A[bj].id])); var X = new List<(Vector2[], float[], float[], float[])>(); M = X; var had = new HashSet<int>();
            for (int i = 0; i < B.Count; i++) for (int j = i + 1; j < B.Count; j++)
            {
                if (Vector2.Dot(B[i].h, B[j].h) > -0.7f) continue; var e = map.edges[B[i].id]; var f = map.edges[B[j].id]; if (Mathf.Min(e.cls, f.cls) < cls - 1 || Mathf.Min(Wide(e), Wide(f)) < 0.6f * mw) continue; var v = (B[i].h - B[j].h).normalized;
                foreach (var a in new[] { B[i], B[j] }) if (had.Add(a.id)) { var g = map.edges[a.id]; if (a.fromA) Line(a.id, 0f, Mathf.Min(a.row, g.length)); else Line(a.id, Mathf.Max(0f, g.length - a.row), g.length); }
                foreach (int ei in b.inside) { var g = map.edges[ei]; if (g.length > 0.5f && Mathf.Abs(Vector2.Dot((g.PointAt(g.length) - g.PointAt(0f)).normalized, v)) > 0.7f && !(Is(g, (g.PointAt(g.length) - g.PointAt(0f)).normalized)) && had.Add(ei)) Line(ei, 0f, g.length); }
            }
            if (X.Count > 0) { r.cross = X; ThCross++; }
        }
    }
    public static partial class JunctionOutline
    {
        public sealed partial class Result
        {
            /// <summary>(CityMeshes.ThruPlane.cs) The through road's lines inside the outline: points, its own heights, its pavement's reach left and right of the line. Null: none.</summary>
            public List<(Vector2[] q, float[] y, float[] hl, float[] hr)> thru;
            /// <summary>The lines of a street of its rank that crosses it: in its carriageway the surface is shared.</summary>
            public List<(Vector2[] q, float[] y, float[] hl, float[] hr)> cross;
            public const float ThBlendM = 8f;
            /// <summary>How far a point lies outside a carriageway, and the street's height beside it.</summary>
            static float Band((Vector2[] q, float[] y, float[] hl, float[] hr) c, Vector2 p, out float by)
            {
                float bd = float.MaxValue; by = 0f; var (q, y, hl, hr) = c;
                for (int i = 0; i + 1 < q.Length; i++)
                {
                    var ab = q[i + 1] - q[i]; float l = ab.magnitude; if (l < 1e-4f) continue; var t = ab / l; var v = p - q[i]; float s = Vector2.Dot(v, t), k = Mathf.Clamp01(s / l), lat = t.x * v.y - t.y * v.x;
                    float side = Mathf.Max(0f, lat >= 0f ? lat - Mathf.Lerp(hl[i], hl[i + 1], k) : -lat - Mathf.Lerp(hr[i], hr[i + 1], k)), along = s < 0f ? -s : s > l ? s - l : 0f, d = side * side + along * along;
                    if (d < bd) { bd = d; by = Mathf.Lerp(y[i], y[i + 1], k); }
                }
                return Mathf.Sqrt(bd);
            }
            float ThruBlend(Vector2 p, float own)
            {
                float us = 0f, ys = 0f, most = 0f, near = float.MaxValue;
                foreach (var l in thru)
                {
                    float bd = Band(l, p, out float by); if (bd >= ThBlendM) continue; float x = 1f - bd / ThBlendM, w = x * x * (3f - 2f * x), u = w / (1.001f - w); us += u; ys += u * by; most = Mathf.Max(most, w); near = Mathf.Min(near, bd);
                }
                if (us > 0f && cross != null) { float cb = float.MaxValue; foreach (var l in cross) cb = Mathf.Min(cb, Band(l, p, out _)); if (cb < ThBlendM) { float x = 1f - cb / ThBlendM; most *= 1f - x * x * (3f - 2f * x); } }
                if (us <= 0f) return own; if (near <= 0.01f) return Mathf.Lerp(own, ys / us, most);
                // outside its edge: at another street's own row that street's height
                float dr = float.MaxValue; for (int i = 0; i < rowR.Length; i++) { var ab = rowL[i] - rowR[i]; float l2 = ab.sqrMagnitude, t = l2 > 1e-6f ? Mathf.Clamp01(Vector2.Dot(p - rowR[i], ab) / l2) : 0f; dr = Mathf.Min(dr, (rowR[i] + ab * t - p).sqrMagnitude); }
                dr = Mathf.Sqrt(dr); float f = dr >= ProfRowM ? 1f : dr / (dr + near * (1f - dr / ProfRowM)); return Mathf.Lerp(own, ys / us, most * f);
            }
        }
    }
}
