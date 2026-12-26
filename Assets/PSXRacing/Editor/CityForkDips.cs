using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using PSXRacing.City;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// A ROAD THAT GOES THIN BEFORE ITS FORK (LANES-144, 12-25: I-485 West's lanes at Wilkinson Boulevard; three lanes, 7 m of pavement and no lane lines on the bridge, then 2 + 1 lanes). For every place on a freeway or
    /// ramp where one roadway becomes two (or two become one) and the lanes add up: how wide the pavement between the edge lines gets on the last 200 m of the one roadway against its lanes, over how many metres it is
    /// thin, and over how many metres a lane line is missing. PSX_FD_OUT=file.
    /// </summary>
    public static class CityForkDips
    {
        public static void Run()
        {
            int code = 0; var I = CultureInfo.InvariantCulture; string f = Environment.GetEnvironmentVariable("PSX_FD_OUT") ?? "forkdips.tsv";
            try
            {
                var map = CityMap.Get(); CityMeshes.ZoneRejectAll = new List<(int edge, int node, string why)>(); CityMeshes.SurveyPatchOn = true; CityMeshes.OnePaveReset(); var go = new GameObject("~dips"); var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll(); var trims = world.NodeTrims;
                CityMeshes.EnsureMarks(map, trims); var at = new List<LineModel.LineAt>(16); var why = new Dictionary<int, string>(); foreach (var r in CityMeshes.ZoneRejectAll) why[r.node] = "e" + r.edge + ": " + r.why;
                var zone = new Dictionary<int, string>(); foreach (var z in CityMeshes.Zones) zone[z.node] = $"zone {z.style} k {z.k} taper {z.lt:0} at {z.xf:0} nose {z.D:0}{(z.backToBack ? " back to back" : "")}{(z.clamp != null ? " " + z.clamp : "")}";
                int seen = 0, thin = 0; using (var w = new StreamWriter(f))
                {
                    w.WriteLine("node\tx\tz\tkind\tedge\troad\tlanes\tothers\tnarrowest_m\tat_m\tthin_m\tno_line_m\ttrim\tzone\trefused\tthin_on_deck");
                    for (int n = 0; n < map.nodes.Length; n++)
                    {
                        var es = map.nodeEdges[n]; if (es == null || es.Count != 3 || es.Any(i => !map.edges[i].oneway || map.edges[i].a == map.edges[i].b || !(map.edges[i].cls >= 4 || map.edges[i].link))) continue;
                        var inn = es.Where(i => map.edges[i].b == n).ToList(); var outg = es.Where(i => map.edges[i].a == n).ToList(); if (inn.Count == 0 || outg.Count == 0) continue; bool fork = inn.Count == 1; var one = map.edges[fork ? inn[0] : outg[0]]; if (one.cls < 4) continue;
                        int Lanes(CityMap.Edge e) => RoadProfiles.All[e.profile].lanes; int nl = Lanes(one), sum = (fork ? outg : inn).Sum(i => Lanes(map.edges[i])); if (nl < 2 || sum < nl) continue; seen++;
                        float min = float.MaxValue, minAt = 0f, thinM = 0f, noLine = 0f, deck = 0f, d = 0f; var e2 = one; int guard = 0;
                        while (e2 != null && d < 200f && guard++ < 20)
                        {
                            if (Lanes(e2) != nl) break; var lay = LineModel.LayoutOf(e2); var ms = CityMeshes.MarksOf(e2.index);
                            for (float q = 1f; q < e2.length && d + q < 200f; q += 2f)
                            {
                                float s = fork ? e2.length - q : q; if (s < trims.TrimAt(e2, e2.a) || s > e2.length - trims.TrimAt(e2, e2.b)) continue; LineModel.LinesAt(e2, s, at); float lp = float.NaN, lm = float.NaN; int dashes = 0;
                                foreach (var l in at) { byte k = lay.kind[l.k]; if (k == LineModel.KEdgeP) lp = l.lat; else if (k == LineModel.KEdgeM) lm = l.lat; else if (k == LineModel.KWhiteDash && (ms == null || !ms.Any(m => m.style == CityMeshes.MkOff && m.k == l.k && s >= m.s0 && s <= m.s1))) dashes++; }
                                float wd = Mathf.Abs(lp - lm); if (float.IsNaN(wd)) continue; if (wd < min) { min = wd; minAt = d + q; } bool t = wd < nl * RoadProfiles.LaneM - 1.2f; if (t) { thinM += 2f; if (e2.bridge) deck += 2f; } if (dashes < nl - 1) noLine += 2f;
                            }
                            d += e2.length; int m2 = fork ? e2.a : e2.b; var nx = map.nodeEdges[m2]; if (nx == null || nx.Count != 2) break; var o = map.edges[nx[0] == e2.index ? nx[1] : nx[0]]; e2 = o.oneway && (fork ? o.b == m2 : o.a == m2) ? o : null;
                        }
                        if (min == float.MaxValue) continue; bool bad = min < nl * RoadProfiles.LaneM - 1.2f; if (bad) thin++; zone.TryGetValue(n, out var zs); why.TryGetValue(n, out var ws);
                        w.WriteLine(string.Join("\t", n, map.nodes[n].x.ToString("0", I), map.nodes[n].y.ToString("0", I), fork ? "fork" : "join", one.index, one.name, nl, sum, min.ToString("0.00", I), minAt.ToString("0", I), thinM.ToString("0", I), noLine.ToString("0", I), trims.TrimAt(one, n).ToString("0.0", I), zs ?? "-", ws ?? "-", deck.ToString("0", I)));
                    }
                    foreach (var q in LineModel.ForkHoldLog) w.WriteLine("# hold " + q);
                    w.WriteLine($"# {seen} places, {thin} of them thinner than their lanes by more than 1.2 m");
                }
                // PSX_FD_EDGES=file with PSX_FD_EDGENODES=n,n: the outer edges of the pavement of every one-way piece within 200 m of these nodes, a point a metre, with what stands there (deck, or a road that may carry a barrier)
                string fe = Environment.GetEnvironmentVariable("PSX_FD_EDGES"); if (!string.IsNullOrEmpty(fe))
                    using (var w = new StreamWriter(fe))
                        foreach (var q in (Environment.GetEnvironmentVariable("PSX_FD_EDGENODES") ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            int n0 = int.Parse(q); var dist = new Dictionary<int, float> { [n0] = 0f }; var todo = new Queue<int>(); todo.Enqueue(n0); var seenE = new HashSet<int>();
                            while (todo.Count > 0)
                            {
                                int n = todo.Dequeue(); if (dist[n] > 200f) continue;
                                foreach (int ei in map.nodeEdges[n])
                                {
                                    var e = map.edges[ei]; int o = e.a == n ? e.b : e.a; if (!e.oneway || !seenE.Add(ei)) continue; if (!dist.ContainsKey(o)) { dist[o] = dist[n] + e.length; todo.Enqueue(o); }
                                    for (float s = 0f; s <= e.length; s += 1f)
                                    {
                                        LineModel.Extents(e, s, out float mM, out float mP); var c = e.PointAt(s); var tn = e.TangentAt(s); var lf = new Vector2(-tn.y, tn.x); var L = c + lf * mP; var R = c - lf * mM;
                                        w.WriteLine(string.Join("\t", n0, ei, s.ToString("0.0", I), (e.a == n ? dist[n] + s : dist[n] + e.length - s).ToString("0", I), L.x.ToString("0.00", I), L.y.ToString("0.00", I), R.x.ToString("0.00", I), R.y.ToString("0.00", I), e.ElevatedAt(s) ? 1 : 0, CityMeshes.Barriered(e) ? 1 : 0));
                                    }
                                }
                            }
                        }
                // PSX_FD_ARROWS=file: the arrow pairs of the two-way middle lanes (road, metres from its node a)
                string fa = Environment.GetEnvironmentVariable("PSX_FD_ARROWS"); if (!string.IsNullOrEmpty(fa)) File.WriteAllLines(fa, CityMeshes.MidPairs.Select(p => p.edge + "\t" + p.s.ToString("0.0", I)).Prepend($"# {CityMeshes.MidPairs.Count} pairs, {CityMeshes.MidMissed} places without room"));
                Debug.Log($"[ForkDips] {seen} places, {thin} thin"); UnityEngine.Object.DestroyImmediate(go);
            }
            catch (Exception ex) { Debug.LogError("[ForkDips] " + ex); code = 1; }
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }
    }
}
