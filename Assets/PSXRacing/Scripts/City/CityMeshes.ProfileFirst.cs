using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// WHERE A STREET HAS A PROFILE, NOTHING ELSE SPEAKS (LANES 145, 12-30). A piece with a row of kind 37 in the lane plan (CityMeshes.ProfileLines.cs) takes its lanes, edges and lines from its street's one profile. Two other
    /// files knew such pieces too and moved or cut them a second time: the hand measures of November (charlotte_measures.bytes: lanes and edges fitted into a pavement measured by hand) and the paint traced from photographs
    /// (charlotte_paintplan.bytes: lines and car lanes of a whole place). Both are taken out here for a profile's pieces, and every case is printed: the piece, what the other file said, by how much. Then the rules: every
    /// piece where the lane model still puts a line more than a foot beside the profile's is printed too (the white lines are the profile's all the same; the cars' lanes are the model's).
    /// Kept: zones whose last number is 2 (MEDIANS, 12-30): one crosswalk or stop bar of a profile street's crossing, read from the photo for these very lines.
    /// Without a profile everything counts as before; no row of kind 37 in the plan: nothing here runs.
    /// </summary>
    public static partial class CityMeshes
    {
        const float PoTellM = 0.3f, PoPlaceM = 8f, PoTouchM = 0.05f;
        static readonly List<JunctionMeasures.EdgeM> poMeasured = new List<JunctionMeasures.EdgeM>();
        static readonly HashSet<int> poPieces = new HashSet<int>();   // the profile's pieces: kept when the rows are read again

        internal static bool PwHas(int edge) => poPieces.Contains(edge);

        /// <summary>The hand measures of a profile's pieces go. Called for every set that is read, and once more when the plan's rows are known.</summary>
        internal static void ProfileOverMeasures(JunctionMeasures.Set set)
        {
            if (set == null || poPieces.Count == 0) return;
            foreach (int e in new List<int>(set.edges.Keys)) if (poPieces.Contains(e)) { var m = set.edges[e]; poMeasured.RemoveAll(q => q.edge == e); poMeasured.Add(m); set.edges.Remove(e); }
        }
        /// <summary>... and a corner measured by hand that such a piece runs into: its curbs were drawn for the measured edges.</summary>
        static void ProfileOverCorners(CityMap map, JunctionMeasures.Set set)
        {
            if (set == null || poPieces.Count == 0) return; var nodes = new HashSet<int>(); foreach (int e in poPieces) if (e >= 0 && e < map.edges.Length) { nodes.Add(map.edges[e].a); nodes.Add(map.edges[e].b); }
            for (int i = set.junctions.Count - 1; i >= 0; i--)
            {
                var j = set.junctions[i]; bool on = false; foreach (int n in j.nodes) on |= nodes.Contains(n); if (!on) continue; set.junctions.RemoveAt(i);
                Debug.Log($"[Profile] overrules the measured crossing '{j.name}' (nodes {string.Join(" ", j.nodes)}): {j.noses.Count} noses, {j.returns.Count} corners, {j.islands.Count} islands, {j.paved.Count} paved patches by hand");
            }
        }

        /// <summary>Traced places a profile's street runs through for 8 m or more go whole: zones, shapes, lines, the cars' lanes, bars and curbs. Two sets of lines on one road do not meet.</summary>
        static void ProfileOverPaint(CityMap map)
        {
            if (poPieces.Count == 0 || !PaintPlanOn || !PpLoad()) return; int n = ppZones.Count; var g = new int[n]; for (int i = 0; i < n; i++) g[i] = i;
            int Find(int i) { while (g[i] != i) i = g[i] = g[g[i]]; return i; }
            bool In(PpShape z, Vector2 p) { for (int k = 0; k < z.p.Length; k++) { var a = z.p[k]; var b = z.p[(k + 1) % z.p.Length]; if ((b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x) < 0f) return false; } return true; }
            // two zones touch when no side of either keeps them apart
            bool Apart(PpShape a, PpShape b)
            {
                for (int k = 0; k < a.p.Length; k++) { var u = a.p[k]; var d = a.p[(k + 1) % a.p.Length] - u; float l = d.magnitude; if (l < 1e-4f) continue; float far = float.MinValue; foreach (var q in b.p) far = Mathf.Max(far, (d.x * (q.y - u.y) - d.y * (q.x - u.x)) / l); if (far < -PoTouchM) return true; }
                return false;
            }
            for (int i = 0; i < n; i++) for (int k = i + 1; k < n; k++)
                { var a = ppZones[i]; var b = ppZones[k]; if (a.v0 > 1.5f || b.v0 > 1.5f || a.x0 > b.x1 + PoTouchM || b.x0 > a.x1 + PoTouchM || a.z0 > b.z1 + PoTouchM || b.z0 > a.z1 + PoTouchM || Apart(a, b) || Apart(b, a)) continue; int p = Find(i), q = Find(k); if (p != q) g[Mathf.Max(p, q)] = Mathf.Min(p, q); }
            var on = new SortedDictionary<int, SortedDictionary<int, float>>(); var ids = new List<int>(poPieces); ids.Sort();
            foreach (int ei in ids)
            {
                if (ei < 0 || ei >= map.edges.Length) continue; var e = map.edges[ei]; if (e.pts == null || e.pts.Length < 2) continue;
                for (float s = 0.5f; s < e.length; s += 1f) { var p = e.PointAt(s); for (int i = 0; i < n; i++) { var z = ppZones[i]; if (z.v0 > 1.5f || p.x < z.x0 || p.x > z.x1 || p.y < z.z0 || p.y > z.z1 || !In(z, p)) continue; int r = Find(i); if (!on.TryGetValue(r, out var by)) on[r] = by = new SortedDictionary<int, float>(); by.TryGetValue(ei, out float m); by[ei] = m + 1f; break; } }
            }
            var gone = new HashSet<int>(); foreach (var q in on) { float m = 0f; foreach (var v in q.Value) m += v.Value; if (m < PoPlaceM) continue; if (RoundaboutOn && OnRing(q.Key)) { Debug.Log($"[Profile] the place at a roundabout keeps its own paint; {q.Value.Count} pieces of a profile end there"); continue; } gone.Add(q.Key); }
            // (GROUND 145, 12-30) a roundabout's paint is made for its circle, islands and arms: a street with a profile ends there, it does not run through
            bool OnRing(int r) { for (int i = 0; i < n; i++) if (Find(i) == r && RbInside(new Vector2(0.5f * (ppZones[i].x0 + ppZones[i].x1), 0.5f * (ppZones[i].z0 + ppZones[i].z1)))) return true; return false; }
            if (gone.Count == 0) return; var out_ = new List<PpShape>(); for (int i = 0; i < n; i++) if (gone.Contains(Find(i))) out_.Add(ppZones[i]);
            bool Out(Vector2 p) { foreach (var z in out_) if (p.x >= z.x0 - 0.3f && p.x <= z.x1 + 0.3f && p.y >= z.z0 - 0.3f && p.y <= z.z1 + 0.3f && In(z, p)) return true; return false; }
            int Drop(List<Vector2[]> l) => l == null ? 0 : l.RemoveAll(c => { int k = 0; foreach (var p in c) if (Out(p)) k++; return 2 * k >= c.Length; });
            foreach (int r in gone)
            {
                float x = 0f, y = 0f; int c = 0; for (int i = 0; i < n; i++) if (Find(i) == r) { x += 0.5f * (ppZones[i].x0 + ppZones[i].x1); y += 0.5f * (ppZones[i].z0 + ppZones[i].z1); c++; }
                var s = new System.Text.StringBuilder(); foreach (var v in on[r]) s.Append($" {v.Key} ({v.Value:0} m)"); Debug.Log($"[Profile] overrules the traced paint of the place at ({x / c:0}, {y / c:0}), {c} zones, on the pieces{s}");
            }
            int sh = ppShapes.RemoveAll(q => { var m = Vector2.zero; foreach (var p in q.p) m += p; return Out(m / q.p.Length); }), li = Drop(ppLines), la = Drop(ppLanes), ba = Drop(ppBars), cu = Drop(ppCurbs);
            var keep = new List<PpShape>(); for (int i = 0; i < n; i++) if (!gone.Contains(Find(i))) keep.Add(ppZones[i]); ppZones.Clear(); ppZones.AddRange(keep); PpZones = ppZones.Count; PpShapes = ppShapes.Count;
            Debug.Log($"[Profile] traced paint taken out: {n - keep.Count} zones, {sh} shapes, {li} lines, {la} car lanes, {ba} bars, {cu} curbs; {PpZones} zones and {PpShapes} shapes left");
        }

        /// <summary>The line model stands: what the measures wanted, and where the rules still put a line beside the profile's.</summary>
        static void ProfileOverSay(CityMap map)
        {
            if (poPieces.Count == 0) return; poMeasured.Sort((a, b) => a.edge.CompareTo(b.edge));
            foreach (var m in poMeasured)
            {
                if (m.edge < 0 || m.edge >= map.edges.Length) continue; var e = map.edges[m.edge]; float dl = 0f, dr = 0f;
                for (float s = 0f; s <= e.length; s += 2f)
                {
                    LineModel.Extents(e, s, out float eM, out float eP);
                    if (JunctionMeasures.SideAt(m, true, s, out float o, out float w, e.length) && w > 0.99f && Mathf.Abs(o - eP) > Mathf.Abs(dl)) dl = o - eP;
                    if (JunctionMeasures.SideAt(m, false, s, out o, out w, e.length) && w > 0.99f && Mathf.Abs(o - eM) > Mathf.Abs(dr)) dr = eM - o;
                }
                Debug.Log($"[Profile] piece {m.edge}: overrules the hand measure ({m.st.Count} stations, {m.lines.Count} lines, {m.arrows.Count} arrows): the left edge there up to {dl:+0.0;-0.0;0} m, the right edge up to {dr:+0.0;-0.0;0} m beside the profile's");
            }
            var ln = new List<LineModel.LineAt>(8); var log = new System.Text.StringBuilder(); int pieces = 0; float all = 0f, off = 0f;
            var ids = new List<int>(poPieces); ids.Sort();
            foreach (int ei in ids)
            {
                if (ei < 0 || ei >= map.edges.Length || !pwRows.TryGetValue(ei, out var by)) continue; var e = map.edges[ei]; if (e.a == e.b || e.length < 2f || LineModel.LayoutOf(e) == null) continue; float worst = 0f, at = 0f, bad = 0f;
                for (float s = 1f; s < e.length - 0.5f; s += 2f)
                {
                    LineModel.LinesAt(e, s, ln); if (ln.Count == 0) continue; float most = 0f;
                    foreach (var q in by)
                    {
                        if (q.Key / 256 > 1) continue; var l = q.Value; if (l.Count < 2 || s < l[0].x || s > l[l.Count - 1].x) continue; float y = l[0].y; for (int k = 1; k < l.Count; k++) if (s <= l[k].x) { y = Mathf.Lerp(l[k - 1].y, l[k].y, Mathf.InverseLerp(l[k - 1].x, l[k].x, s)); break; }
                        float near = 99f; foreach (var a in ln) if (Mathf.Abs((LineModel.PlHas(e) ? a.lat : LineModel.SqueezeLat(e, s, a.lat)) - y) < Mathf.Abs(near)) near = (LineModel.PlHas(e) ? a.lat : LineModel.SqueezeLat(e, s, a.lat)) - y; if (Mathf.Abs(near) < 90f && Mathf.Abs(near) > Mathf.Abs(most)) most = near;
                    }
                    all += 2f; if (Mathf.Abs(most) > PoTellM) { bad += 2f; if (Mathf.Abs(most) > Mathf.Abs(worst)) { worst = most; at = s; } }
                }
                if (bad >= 4f) { pieces++; off += bad; log.Append($"\n  piece {ei}: {bad:0} of {e.length:0} m, up to {worst:+0.0;-0.0} m at {at:0} m"); }
            }
            Debug.Log($"[Profile] the rules' lane lines lie over {PoTellM} m beside the profile's on {off:0} of {all:0} m, {pieces} of {poPieces.Count} pieces (white lines are the profile's; cars follow the rules' lanes there):{log}");
        }
    }
}
