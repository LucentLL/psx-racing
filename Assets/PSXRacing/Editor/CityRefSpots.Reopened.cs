using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using PSXRacing.City;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// CROSSING144 (12-25): ARE THE STREETS PUT BACK USED? For every piece behind the old list (tools/city/reopened_ways.json, edges listEdges and up) the
    /// game's own route finder (CityRouter: the GPS line, the ruler, the AI) goes from 250 m before it to 250 m past it, and the game's own traffic
    /// (CityTraffic.Extend) picks its way on 400 times at each end. Needs no graphics card (tools\citysim.ps1).
    ///   -executeMethod PSXRacing.EditorTools.CityRefSpots.RunReopened      PSX_RO_DIR, PSX_RO_TAG
    ///   PSX_RO_PLACES "name:x,z>x,z;..." the same route finder between two places (the old road file has no such pieces: how far round was it?)
    /// </summary>
    public static partial class CityRefSpots
    {
        /// <summary>The joints of two streets at a tile's border where the gutter now goes straight on (PSX_CITY_PANJOINT): the whole city, and the tiles they lie in.</summary>
        public static void RunPanJoints()
        {
            string dir = Environment.GetEnvironmentVariable("PSX_RO_DIR") ?? ".", tag = Environment.GetEnvironmentVariable("PSX_RO_TAG") ?? "ro"; var map = CityMap.Get(); CityWorld.TrimsFor(map); var l = CityMeshes.PanJointList(map); var o = new StringBuilder("street\tjunction\tside\tx\tz\ttile\tclass\tname\n");
            foreach (var (e, n, side) in l) { var p = map.nodes[n]; var q = map.edges[e]; var m = q.PointAt(q.a == n ? 0.5f : q.length - 0.5f); o.AppendLine($"{e}\t{n}\t{side}\t{p.x:0.0}\t{p.y:0.0}\t{Mathf.FloorToInt(m.x / CityMeshes.TileSize)} {Mathf.FloorToInt(m.y / CityMeshes.TileSize)}\t{q.cls}\t{q.name}"); }
            File.WriteAllText(Path.Combine(dir, $"panjoints_{tag}.tsv"), o.ToString()); Debug.Log($"PANJOINTS {l.Count} curb ends at {l.Select(q => q.node).Distinct().Count()} joints of two streets, of {map.nodeEdges.Count(q => q.Count == 2)} joints in the city");
        }
        public static void RunReopened()
        {
            string dir = Environment.GetEnvironmentVariable("PSX_RO_DIR") ?? ".", tag = Environment.GetEnvironmentVariable("PSX_RO_TAG") ?? "ro"; var o = new StringBuilder(); int bad = 0;
            var map = CityMap.Get(); var R = CityRouter.For(map); o.AppendLine($"REOPENED STREETS {DateTime.Now:s}: graph {map.graphHash:x8}, {map.edges.Length} streets, {map.nodes.Length} junctions; the old list {map.listHash:x8}, {map.listEdges} streets");
            string Name(int e) => $"{e}{(e >= map.listEdges ? "*" : "")} {(string.IsNullOrEmpty(map.edges[e].name) ? "-" : map.edges[e].name)}";
            void Way(string what, Vector2 a, Vector2 b, int must)
            {
                if (!R.Nearest(new Vector3(a.x, 0f, a.y), 30f, 0f, -1, 0f, out int ea, out float sa, out _) || !R.Nearest(new Vector3(b.x, 0f, b.y), 30f, 0f, -1, 0f, out int eb, out float sb, out _)) { o.AppendLine($"  {what}: no street at an end"); bad++; return; }
                var seeds = new List<CityRouter.Seed>(); for (int d = 0; d < 2; d++) if (R.legal[eb * 2 + d]) seeds.Add(new CityRouter.Seed { st = eb * 2 + d, g = R.TOn(eb * 2 + d, sb) }); var F = R.Build(seeds, true, false);
                float best = float.PositiveInfinity; int st = -1; for (int d = 0; d < 2; d++) if (R.legal[ea * 2 + d]) { float c = R.CostFrom(F, ea * 2 + d, R.TOn(ea * 2 + d, sa)); if (c < best) { best = c; st = ea * 2 + d; } }
                var way = new List<int>(); if (st < 0 || !R.Descend(F, st, R.TOn(st, sa), way, out float last)) { o.AppendLine($"  {what}: NO WAY from {Name(ea)} to {Name(eb)}"); bad++; return; }
                float m = way.Count == 1 ? last - R.TOn(st, sa) : R.len[st] - R.TOn(st, sa) + last; for (int i = 1; i < way.Count - 1; i++) m += R.len[way[i]]; bool uses = must < 0 || way.Any(w => w >> 1 == must); if (!uses) bad++;
                o.AppendLine($"  {what}: {m:0} m by road, {Vector2.Distance(a, b):0} m as the crow flies{(must < 0 ? "" : uses ? ", over the new piece" : ", NOT OVER THE NEW PIECE")}: {string.Join(" > ", way.Select(w => Name(w >> 1)))}");
            }
            // from a street's end on along the same street, m metres (a place to start or to go to)
            (int e, Vector2 p) Off(int from, int node, float m)
            {
                int e = from, n = node; for (int g = 0; g < 40; g++)
                {
                    int next = -1; float turn = 0.7f; var d = map.edges[e].a == n ? map.edges[e].TangentAt(0f) : -map.edges[e].TangentAt(map.edges[e].length);
                    foreach (int q in map.nodeEdges[n]) { var x = map.edges[q]; if (q == e || x.a == x.b) continue; var t = x.a == n ? x.TangentAt(0f) : -x.TangentAt(x.length); float c = -Vector2.Dot(d, t); if (c > turn) { turn = c; next = q; } }
                    if (next < 0) return (e, map.edges[e].PointAt(map.edges[e].a == n ? 1f : map.edges[e].length - 1f)); var w = map.edges[next]; if (m <= w.length) return (next, w.PointAt(w.a == n ? m : w.length - m)); m -= w.length; n = w.a == n ? w.b : w.a; e = next;
                }
                return (e, map.nodes[n]);
            }
            // the traffic's own tables and its own choice
            var T = typeof(CityTraffic); const BindingFlags BF = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public; object tr = null; MethodInfo ext = null; Type carT = T.GetNestedType("Car", BindingFlags.NonPublic), legT = T.GetNestedType("Leg", BindingFlags.NonPublic);
            try
            {
                tr = Activator.CreateInstance(T, true); T.GetField("map", BF).SetValue(tr, map); T.GetField("trims", BF).SetValue(tr, CityWorld.TrimsFor(map)); T.GetMethod("Prepare", BF).Invoke(tr, null); ext = T.GetMethod("Extend", BF);
            }
            catch (Exception ex) { o.AppendLine("  traffic: its tables could not be made here: " + (ex.InnerException ?? ex)); bad++; tr = null; }
            string Traffic(int from, int n)
            {
                if (tr == null) return "not tried"; var e = map.edges[from]; int d = e.b == n ? 1 : -1; if (d < 0 && e.oneway) return "one way, the other direction"; var cnt = new Dictionary<int, int>(); int none = 0;
                for (int k = 0; k < 400; k++)
                {
                    var car = Activator.CreateInstance(carT, true); var legs = (Array)carT.GetField("legs", BF).GetValue(car); var l = Activator.CreateInstance(legT);
                    legT.GetField("edge", BF).SetValue(l, from); legT.GetField("dir", BF).SetValue(l, (sbyte)d); legT.GetField("node", BF).SetValue(l, n); legT.GetField("s0", BF).SetValue(l, d > 0 ? 0f : e.length); legT.GetField("s1", BF).SetValue(l, d > 0 ? e.length : 0f); legT.GetField("app", BF)?.SetValue(l, -1); legT.GetField("key", BF)?.SetValue(l, -1); legT.GetField("len", BF)?.SetValue(l, e.length);
                    legs.SetValue(l, 0); carT.GetField("legCount", BF).SetValue(car, 1); if (!(bool)ext.Invoke(tr, new[] { car })) { none++; continue; } int to = (int)legT.GetField("edge2", BF).GetValue(legs.GetValue(1)); cnt[to] = cnt.TryGetValue(to, out int c) ? c + 1 : 1;
                }
                return string.Join(", ", cnt.OrderByDescending(q => q.Value).Select(q => $"{Name(q.Key)} {q.Value / 4f:0} %")) + (none > 0 ? $", no way on {none / 4f:0} %" : "");
            }
            for (int i = map.listEdges; i < map.edges.Length; i++)
            {
                var e = map.edges[i]; o.AppendLine($"{Name(i)}: {e.length:0.0} m, junctions {e.a} > {e.b}{(e.oneway ? ", one way" : "")}{(e.bridge ? ", bridge" : "")}, height {e.YAt(0f):0.00} > {e.YAt(e.length):0.00}, {e.lsNF}+{e.lsNB} lanes, drivable for traffic: {(tr == null ? "?" : ((CityTraffic)tr).Routable(i).ToString())}");
                var A = Off(i, e.a, 250f); var B = Off(i, e.b, 250f); Way("GPS forward", A.p, B.p, i); if (!e.oneway) Way("GPS back", B.p, A.p, i);
                foreach (int n in new[] { e.a, e.b }) foreach (int q in map.nodeEdges[n]) if (q != i && q < map.listEdges) o.AppendLine($"  traffic that comes to junction {n} on {Name(q)} goes on: {Traffic(q, n)}");
            }
            foreach (var s in (Environment.GetEnvironmentVariable("PSX_RO_PLACES") ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var h = s.Split(':'); var v = h[1].Split('>', ',').Select(q => float.Parse(q, System.Globalization.CultureInfo.InvariantCulture)).ToArray(); Way(h[0], new Vector2(v[0], v[1]), new Vector2(v[2], v[3]), -1); Way(h[0] + " back", new Vector2(v[2], v[3]), new Vector2(v[0], v[1]), -1);
            }
            o.AppendLine(bad == 0 ? "RO OK" : $"RO FAILED: {bad}"); File.WriteAllText(Path.Combine(dir, $"ro_{tag}.txt"), o.ToString()); Debug.Log(o.ToString());
        }
    }
}
