using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// ONE CROSSWALK AND ONE STOP BAR PER ARM (MEDIANS 145, 12-30, PSX_CITY_ONEPAINT=1; off: the tiles as before). Seen on the University City lap: the crosswalk traced from the photograph (a zone of the paint plan over the
    /// crosswalk's own strip) and, a yard beside it, the one of the rules (North Tryon Street at University City Boulevard and at West W.T. Harris Boulevard); a second, shorter stop bar 6 ft in front of the first one where a street
    /// goes on inside its own signal in a short piece (University City Boulevard at Shopping Center Drive); a stop bar that ran on over a raised island. The traced crosswalk stands, the first bar stands, and a bar ends at the curb.
    /// </summary>
    public static partial class CityMeshes
    {
        public static readonly bool OnePaintOn = System.Environment.GetEnvironmentVariable("PSX_CITY_ONEPAINT") == "1"; public static int OpWalksOut, OpBarsOut, OpBarsCut;
        static readonly List<PpShape> opStrokes = new List<PpShape>();   // the paint plan's strokes: v0 = the piece of street they lie on
        static bool OpHasStrokes() => OnePaintOn && LineSheetsOn && PaintPlanOn && PpLoad() && opStrokes.Count > 0;
        /// <summary>The strokes of chevrons and hatching, each one shape on the map's own coordinates with its ends along the lines it joins: laid piece by piece they were torn at every joint of two pieces and at every row of the road.</summary>
        static void OpStrokes(CityMap map)
        {
            if (!OpHasStrokes()) return; int n = 0;
            foreach (var q in opStrokes)
            {
                int ei = Mathf.RoundToInt(q.v0); if (ei < 0 || ei >= map.edges.Length) continue; var e = map.edges[ei]; CityElevation.ProjectOn(e, q.at, out float s); s = Mathf.Clamp(s, 0f, e.length); if ((e.PointAt(s) - q.at).sqrMagnitude > 900f) continue;
                q.y = e.YAt(s); q.leveled = true; lsAll.Add(q); n++;
            }
            Debug.Log($"[City] strokes of chevrons and hatching: {n} of {opStrokes.Count}");
        }
        static readonly List<(Vector2 c, Vector2 u, float half)> opTraced = new List<(Vector2, Vector2, float)>();   // the bars traced from the photograph
        /// <summary>Where a line of a piece meets a traced stop bar it ends there, along the bar's own slant: no line of a lane goes on past the bar into the crossing.
        /// Returned: 1 = its far end stands at a bar, 2 = its near end, 0 = no bar.</summary>
        static int OpEndAtBar(CityMap.Edge e, System.Func<float, float> at, ref float s0, ref float s1)
        {
            int at_ = 0; foreach (var z in opTraced)
            {
                if (z.half < 1.25f) continue; CityElevation.ProjectOn(e, z.c, out float sc); float s = Mathf.Clamp(sc, 0f, e.length); if ((e.PointAt(s) - z.c).sqrMagnitude > 900f) continue; bool ok = false; Vector2 p = Vector2.zero, t = Vector2.up;
                for (int i = 0; i < 5; i++)
                {
                    float c = Mathf.Clamp(s, 0f, e.length); t = e.TangentAt(c); p = e.PointAt(c) + t * (s - c) + new Vector2(-t.y, t.x) * at(c); float tu = t.x * z.u.y - t.y * z.u.x; if (Mathf.Abs(tu) < 0.7f) break; float ds = -((p.x - z.c.x) * z.u.y - (p.y - z.c.y) * z.u.x) / tu; s += ds; ok = Mathf.Abs(ds) < 0.02f;
                }
                if (!ok || Mathf.Abs(Vector2.Dot(p - z.c, z.u)) > z.half + 0.6f) continue;
                bool toB = e.oneway; if (!toB) { float c = Mathf.Clamp(sc, 0f, e.length); var tc = e.TangentAt(c); toB = Vector2.Dot(z.c - e.PointAt(c), new Vector2(-tc.y, tc.x)) < 0f; }
                if (toB) { if (Mathf.Abs(s1 - s) < PwBarReachM) { s1 = Mathf.Min(e.length, s); at_ |= 1; } } else if (Mathf.Abs(s0 - s) < PwBarReachM) { s0 = Mathf.Max(0f, s); at_ |= 2; }
            }
            return at_;
        }
        static readonly HashSet<int> opSecond = new HashSet<int>();   // piece * 2 + (1 at its end b): a stop bar with the same road's own bar right behind it

        static void OpBars(CityMap map, Trims t)
        {
            opSecond.Clear(); opTraced.Clear(); if (!OnePaintOn || pwPhase.Count == 0) return; var why = new System.Text.StringBuilder();
            foreach (var j in CitySignals.All(map, t))
            {
                if (j.approaches == null) continue;
                foreach (var a in j.approaches)
                {
                    if (!j.signal && a.ctl != 2 || !pwPhase.ContainsKey(a.edge)) continue; var ea = map.edges[a.edge]; if (string.IsNullOrEmpty(ea.name)) continue;
                    foreach (var b in j.approaches)
                    {
                        if (b.edge == a.edge || !j.signal && b.ctl != 2 || map.edges[b.edge].name != ea.name || Vector2.Dot(a.u, b.u) < 0.95f) continue; var d = a.at - b.at; float on = Vector2.Dot(d, a.u); if (on < 1f || on > 14f) continue;
                        float side = Vector2.Dot(d, a.Right); if (side + a.inR < b.inL + 0.5f || side + a.inL > b.inR - 0.5f) continue;
                        if (opSecond.Add(a.edge * 2 + (ea.b == a.node ? 1 : 0))) why.Append($" {a.edge} behind {b.edge} at ({a.at.x:0},{a.at.y:0}), {on:0.0} m;"); break;
                    }
                }
            }
            // (the bar traced from the photograph: a narrow zone of the paint plan straight across the lanes)
            if (PaintPlanOn && PpLoad())
            {
                var T = opTraced;
                foreach (var z in ppZones) { if (z.p.Length != 4) continue; Vector2 a = z.p[1] - z.p[0], b = z.p[2] - z.p[1]; float la = a.magnitude, lb = b.magnitude; if (Mathf.Min(la, lb) > 1.8f || Mathf.Max(la, lb) < 2.5f) continue; T.Add((0.25f * (z.p[0] + z.p[1] + z.p[2] + z.p[3]), la > lb ? a / la : b / lb, 0.5f * Mathf.Max(la, lb))); }
                if (T.Count > 0) foreach (var j in CitySignals.All(map, t))
                {
                    if (j.approaches == null) continue;
                    foreach (var a in j.approaches)
                    {
                        if (!j.signal && a.ctl != 2 || !pwPhase.ContainsKey(a.edge)) continue; var m = a.at + a.Right * (0.5f * (a.inL + a.inR)); float wide = a.inR - a.inL;
                        foreach (var z in T) { var d = z.c - m; if (Mathf.Abs(Vector2.Dot(d, a.u)) > 14f || Mathf.Abs(Vector2.Dot(z.u, a.u)) > 0.65f || Mathf.Abs(Vector2.Dot(d, a.Right)) > z.half + 0.5f * wide - Mathf.Min(1.5f, 0.4f * wide)) continue; if (opSecond.Add(a.edge * 2 + (map.edges[a.edge].b == a.node ? 1 : 0))) why.Append($" {a.edge} beside the traced bar at ({z.c.x:0},{z.c.y:0});"); break; }
                    }
                }
            }
            OpBarsOut = opSecond.Count; Debug.Log($"[City] second stop bars left out: {OpBarsOut} |{why}");
        }
        internal static bool OpSecond(CityMap map, int edge, int node) => opSecond.Count > 0 && opSecond.Contains(edge * 2 + (map.edges[edge].b == node ? 1 : 0));

        /// <summary>A stop bar from l to r to the right of its place: false = none (a second one), else as far as the raised island beside its lanes.</summary>
        internal static bool OpBar(CityMap map, CitySignals.Approach a, ref float l, ref float r)
        {
            if (!OnePaintOn || map == null) return true; if (OpSecond(map, a.edge, a.node)) return false; if (!pwPhase.ContainsKey(a.edge) || !IpReady() || r - l < 1f) return true;
            int n = Mathf.CeilToInt((r - l) / 0.1f), best = 0, from = -1; float bl = l, br = r; bool any = false; var side = a.Right;
            for (int i = 0; i <= n + 1; i++)
            {
                bool on = i <= n && IpRaisedAt(a.at + side * Mathf.Lerp(l, r, (float)i / n)); any |= on; if (i <= n && !on) { if (from < 0) from = i; continue; }
                if (from >= 0 && i - 1 - from > best) { best = i - 1 - from; bl = Mathf.Lerp(l, r, (float)from / n); br = Mathf.Lerp(l, r, (float)(i - 1) / n); } from = -1;
            }
            if (!any || best == 0) return true; if (bl > l + 0.05f) bl += 0.15f; if (br < r - 0.05f) br -= 0.15f; l = bl; r = br; OpBarsCut++; return true;
        }
        static bool IpRaisedAt(Vector2 p)
        {
            for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++)
                if (ipOf.TryGetValue(LKey(Mathf.FloorToInt(p.x / TileSize) + x, Mathf.FloorToInt(p.y / TileSize) + z), out var l)) foreach (var q in l)
                {
                    if (q.flat || p.x < q.lo.x || p.x > q.hi.x || p.y < q.lo.y || p.y > q.hi.y) continue; for (int k = 0; k + 2 < q.tri.Length; k += 3) if (InTri(q.v[q.tri[k]].p, q.v[q.tri[k + 1]].p, q.v[q.tri[k + 2]].p, p) || InTri(q.v[q.tri[k]].p, q.v[q.tri[k + 2]].p, q.v[q.tri[k + 1]].p, p)) return true;
                }
            return false;
        }

        /// <summary>A crosswalk of the rules beside one that was traced: the traced one stands. (A traced crosswalk's zone is a narrow strip; zones over a whole crossing take the rules' paint out by themselves.)</summary>
        static void OpWalks(CityMap map)
        {
            OpWalksOut = 0; if (!OnePaintOn || !PaintPlanOn || !PpLoad()) return; var S = new List<(Vector2 c, Vector2 u, float half)>(); var why = new System.Text.StringBuilder();
            foreach (var z in ppZones) { Vector2 u = Vector2.zero, c = Vector2.zero; float len = 0f; for (int k = 0; k < z.p.Length; k++) { c += z.p[k] / z.p.Length; var d = z.p[(k + 1) % z.p.Length] - z.p[k]; if (d.magnitude > len) { len = d.magnitude; u = d / len; } } var nl = new Vector2(-u.y, u.x); float w0 = float.MaxValue, w1 = float.MinValue; foreach (var q in z.p) { float w = Vector2.Dot(q - c, nl); w0 = Mathf.Min(w0, w); w1 = Mathf.Max(w1, w); } if (w1 - w0 < 7f && len > 3f) S.Add((c, u, 0.5f * len)); }
            if (S.Count == 0) return;
            foreach (var kv in Marks)
            {
                var e = map.edges[kv.Key]; for (int i = kv.Value.Count - 1; i >= 0; i--)
                {
                    var m = kv.Value[i]; if (m.style != MkGlyph || m.what != "crosswalk" || m.pieces == null || m.pieces.Count == 0) continue; float reach = TracedOn && OlTracedArms(map).Contains(kv.Key) ? 26f : 6f; int n = 0, near = 0; Vector2 mid = Vector2.zero;
                    foreach (var pc in m.pieces)
                    {
                        Vector2 q = Vector2.zero; foreach (var v in pc) q += v / pc.Length; float s = Mathf.Clamp(q.y, 0f, e.length); var t = e.TangentAt(s); var p = e.PointAt(s) + new Vector2(-t.y, t.x) * q.x; mid += p; n++;
                        foreach (var z in S) { var d = p - z.c; if (Mathf.Abs(Vector2.Dot(d, z.u)) < z.half + 0.5f && Mathf.Abs(d.x * z.u.y - d.y * z.u.x) < reach && Mathf.Abs(Vector2.Dot(z.u, t)) < 0.8f) { near++; break; } }
                    }
                    if (near * 2 < n) continue; kv.Value.RemoveAt(i); OpWalksOut++; why.Append($" {kv.Key} ({mid.x / n:0},{mid.y / n:0});");
                }
            }
            Debug.Log($"[City] crosswalks of the rules beside a traced one left out: {OpWalksOut} |{why}");
        }
    }
}
