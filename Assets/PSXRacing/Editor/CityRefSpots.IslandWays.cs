using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using PSXRacing.City;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>(MEDIANS-145) Does a car drive over a raised median? Every way the city's traffic takes through every junction (CityTraffic.WaysForAudit), and every lane beside it, laid over every station of every
    /// median as the median pass reads it (CityMeshes.MsDump). No tile is built. PSX_IW_DIR, PSX_IW_TAG -> islandways_TAG.tsv: one row a station that the side of a car (0.95 m either way) comes over, the deepest way only.
    /// With PSX_MS_TRACE=file the same run writes why each station is an island (key: c and S).</summary>
    public static partial class CityRefSpots
    {
        /// <summary>Every place where three or more street ends meet, with the junction the signals' code makes of it: PSX_IW_DIR, PSX_IW_TAG -> crossings_TAG.tsv. Held against the map's pedestrian signals and the photo.</summary>
        public static void RunCrossingList()
        {
            string dir = Environment.GetEnvironmentVariable("PSX_IW_DIR"), tag = Environment.GetEnvironmentVariable("PSX_IW_TAG"); if (string.IsNullOrEmpty(dir)) dir = "."; var c = CultureInfo.InvariantCulture; var map = CityMap.Get(); var trims = CityWorld.TrimsFor(map); CityMeshes.SurfaceTrims(map, trims); CityMeshes.EnsureMarks(map, trims);
            var of = new Dictionary<int, CitySignals.Junction>(); foreach (var j in CitySignals.All(map, trims)) foreach (int n in j.nodes) of[n] = j; var rows = new List<string> { "node\tx\tz\tends\tjunction\tsignal\twarrant\tallway\twalks\tapproaches\tstreets" };
            for (int n = 0; n < map.nodes.Length; n++)
            {
                if (map.nodeEdges[n].Count < 3 && !of.ContainsKey(n)) continue; of.TryGetValue(n, out var j); var names = new SortedSet<string>(); foreach (int e in map.nodeEdges[n]) names.Add(string.IsNullOrEmpty(map.edges[e].name) ? "-" : map.edges[e].name);
                rows.Add(string.Format(c, "{0}\t{1:0.0}\t{2:0.0}\t{3}\t{4}\t{5}\t{6}\t{7}\t{8}\t{9}\t{10}", n, map.nodes[n].x, map.nodes[n].y, map.nodeEdges[n].Count, j == null ? -1 : j.id, j != null && j.signal ? 1 : 0, j != null && j.warrant ? 1 : 0, j != null && j.allWay ? 1 : 0, j != null && j.walks ? 1 : 0, j == null ? 0 : j.approaches.Count, string.Join(" / ", names)));
            }
            File.WriteAllLines(Path.Combine(dir, $"crossings_{tag}.tsv"), rows); File.WriteAllLines(Path.Combine(dir, $"mapctl_{tag}.txt"), CitySignals.MapCtlLog); Debug.Log($"[CROSSINGLIST] {tag}: {rows.Count - 1} rows");
        }
        /// <summary>Every way a car takes near a few places, for the check of finished tiles: the traffic's turns and lanes on streets of both kinds, and the rivals' line (RoutedPath) over every pair of streets that a turn joins.
        /// PSX_IW_DIR, PSX_IW_TAG, PSX_IW_GATE "x,z;x,z", PSX_IW_R (meters, 110) -> gate_TAG.tsv (kind, node, from, to, lane in, lane out) and gate_TAG.bin (x, z, y, way).</summary>
        public static void RunGateWays()
        {
            string dir = Environment.GetEnvironmentVariable("PSX_IW_DIR"), tag = Environment.GetEnvironmentVariable("PSX_IW_TAG"); var c = CultureInfo.InvariantCulture; if (!float.TryParse(Environment.GetEnvironmentVariable("PSX_IW_R"), NumberStyles.Float, c, out float r)) r = 110f;
            var at = new List<Vector2>(); foreach (var q in (Environment.GetEnvironmentVariable("PSX_IW_GATE") ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)) { var k = q.Split(','); at.Add(new Vector2(float.Parse(k[0], c), float.Parse(k[1], c))); }
            bool Near(Vector2 p) { foreach (var q in at) if ((q - p).sqrMagnitude < r * r) return true; return false; }
            var map = CityMap.Get(); var trims = CityWorld.TrimsFor(map); CityMeshes.SurfaceTrims(map, trims); CityMeshes.EnsureMarks(map, trims); var tr = CityTraffic.ForAudit(map, trims);
            var ways = new List<string>(); var pts = new List<Vector4>(); var pairs = new HashSet<(int, int)>(); int race = 0, bad = 0;
            void Put(Vector2 p, float y) { if (Near(p)) pts.Add(new Vector4(p.x, p.y, y, ways.Count - 1)); }
            for (int n = 0; n < map.nodes.Length; n++)
            {
                bool close = false; foreach (var q in at) if ((q - map.nodes[n]).magnitude < r + 60f) close = true; if (!close) continue;
                tr.WaysForAudit(n, (e1, d1, e2, d2, l1, l2, p) =>
                {
                    ways.Add($"turn\t{n}\t{e1}\t{e2}\t{l1}\t{l2}"); var f = map.edges[e1]; var g = map.edges[e2]; float y0 = f.YAt(d1 > 0 ? f.length : 0f), y1 = g.YAt(d2 > 0 ? 0f : g.length); pairs.Add((e1 * 2 + (d1 > 0 ? 0 : 1), e2 * 2 + (d2 > 0 ? 0 : 1)));
                    for (int i = 0; i < p.Count; i++) Put(p[i], Mathf.Lerp(y0, y1, i / (float)Mathf.Max(1, p.Count - 1)));
                });
            }
            foreach (var e in map.edges)
            {
                if (e.a == e.b) continue; bool close = false; for (float s = 0f; s <= e.length && !close; s += 20f) close = Near(e.PointAt(s)); if (!close && !Near(e.PointAt(e.length))) continue;
                tr.LanesForAudit(e, 1f, (d, l, p) => { ways.Add($"lane\t{d}\t{e.index}\t{e.index}\t{l}\t{l}"); for (int i = 0; i < p.Count; i++) Put(p[i], e.YAt(d > 0 || e.oneway ? Mathf.Min(e.length, i) : Mathf.Max(0f, e.length - i))); });
            }
            var go = new GameObject("~gateways");
            foreach (var q in pairs)
            {
                var tp = go.AddComponent<TrackPath>(); var pieces = new List<RoutedPath.Piece>(); foreach (int st in new[] { q.Item1, q.Item2 }) pieces.Add(new RoutedPath.Piece { st = st, t0 = 0f, t1 = map.edges[st >> 1].length });
                if (!RoutedPath.Build(map, pieces, tp, 12f) || tp.waypoints == null) { bad++; continue; }
                race++; ways.Add($"race\t-1\t{q.Item1 >> 1}\t{q.Item2 >> 1}\t{q.Item1 & 1}\t{q.Item2 & 1}"); foreach (var w in tp.waypoints) Put(new Vector2(w.x, w.z), w.y);
            }
            using (var w = new BinaryWriter(File.Create(Path.Combine(dir, $"gate_{tag}.bin")))) foreach (var q in pts) { w.Write(q.x); w.Write(q.y); w.Write(q.z); w.Write(q.w); }
            File.WriteAllLines(Path.Combine(dir, $"gate_{tag}.tsv"), ways); Debug.Log($"[GATEWAYS] {tag}: {ways.Count} ways ({race} of the rivals, {bad} not built), {pts.Count} points");
        }
        /// <summary>Where the road textures carry paint, for the count of painted marks in finished tiles: PSX_IW_DIR -> paintcols.tsv, one row a line column (slot, 0 white 1 yellow, U from, U to, its kind, profile).</summary>
        public static void RunPaintColumns()
        {
            var c = CultureInfo.InvariantCulture; var rows = new List<string>();
            for (int s = 0; s < 4096; s++)
            {
                if (!CityMeshes.RoadSlot(s, out int prof, out _) || prof < 0 || prof == CityMeshes.JunctionProfile) continue;
                var l = LineModel.LayoutOf(prof);
                for (int k = 0; k < l.kind.Length; k++)
                    rows.Add(string.Format(c, "c\t{0}\t{1}\t{2:0.000000}\t{3:0.000000}\t{4}\t{5}", s, l.kind[k] == LineModel.KYellow || l.kind[k] == LineModel.KYellowDash || l.kind[k] == LineModel.KEdgeP && !l.twoWay ? 1 : 0, l.x0[k] / (float)l.texW, (l.x1[k] + 1f) / l.texW, l.kind[k], prof));
            }
            File.WriteAllLines(Path.Combine(Environment.GetEnvironmentVariable("PSX_IW_DIR") ?? ".", "paintcols.tsv"), rows); Debug.Log($"[PAINTCOLUMNS] {rows.Count} columns");
        }
        const float IwCar = 0.95f;
        public static void RunIslandWays()
        {
            string dir = Environment.GetEnvironmentVariable("PSX_IW_DIR"), tag = Environment.GetEnvironmentVariable("PSX_IW_TAG"); if (string.IsNullOrEmpty(dir)) dir = "."; var c = CultureInfo.InvariantCulture;
            var map = CityMap.Get(); var trims = CityWorld.TrimsFor(map); CityMeshes.SurfaceTrims(map, trims); CityMeshes.EnsureMarks(map, trims); var tr = CityTraffic.ForAudit(map, trims);
            var pts = new List<(Vector2 p, float y, int way)>(4000000); var ways = new List<string>(); var grid = new Dictionary<long, List<int>>(); long Key(Vector2 p) => ((long)Mathf.FloorToInt(p.x / 4f) << 32) ^ (uint)Mathf.FloorToInt(p.y / 4f);
            void Add(Vector2 p, float y) { long k = Key(p); if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<int>(4); l.Add(pts.Count); pts.Add((p, y, ways.Count - 1)); }
            for (int n = 0; n < map.nodes.Length; n++)
                tr.WaysForAudit(n, (e1, d1, e2, d2, l1, l2, p) => { ways.Add($"turn\t{n}\t{e1}\t{e2}\t{l1}\t{l2}"); var f = map.edges[e1]; var g = map.edges[e2]; float y0 = f.YAt(d1 > 0 ? f.length : 0f), y1 = g.YAt(d2 > 0 ? 0f : g.length); for (int i = 0; i < p.Count; i++) { float y = Mathf.Lerp(y0, y1, i / (float)Mathf.Max(1, p.Count - 1)); Add(p[i], y); if (i + 1 < p.Count) Add(0.5f * (p[i] + p[i + 1]), y); } });
            int nTurn = ways.Count; foreach (var e in map.edges) if (e.a != e.b && e.oneway) tr.LanesForAudit(e, 1f, (d, l, p) => { ways.Add($"lane\t-1\t{e.index}\t{e.index}\t{l}\t{l}"); for (int i = 0; i < p.Count; i++) Add(p[i], e.YAt(Mathf.Min(e.length, i))); }); if (Environment.GetEnvironmentVariable("PSX_IW_ALL") == "1") foreach (var e in map.edges) if (e.a != e.b && !e.oneway) tr.LanesForAudit(e, 1f, (d, l, p) => { ways.Add($"lane2\t{d}\t{e.index}\t{e.index}\t{l}\t{l}"); for (int i = 0; i < p.Count; i++) Add(p[i], e.YAt(Mathf.Min(e.length, i))); });   // (the lanes of two-way streets too)
            using (var w = new BinaryWriter(File.Create(Path.Combine(dir, $"ways_{tag}.bin")))) foreach (var q in pts) { w.Write(q.p.x); w.Write(q.p.y); w.Write(q.y); w.Write((float)q.way); } File.WriteAllLines(Path.Combine(dir, $"ways_{tag}.tsv"), ways);   // (for a real tile's stations: the dump below sees no drawn slab)
            var rows = new List<string> { "chain\tS\tedge\ts\ttwin\tx\tz\tra\trb\tdepth\tmiddle\tkind\tnode\tfrom\tto\tlaneIn\tlaneOut\tatx\tatz" }; int stations = 0, over = 0; var plan = new List<string> { "chain\tS\tedge\ts\ttwin\tts\tx\tz\tra\trb\tstate\tkindE\taE\tbE\tkindT\taT\tbT" };
            CityMeshes.MsDump(map, trims, 1, (ch, S, e, s, tw, ts, P, N, D, ra, rb, st) =>
            {
                if (tw >= 0) { byte ke = CityMeshes.MedianPlanForAudit(map, e, s, out float a0, out float b0), kt = CityMeshes.MedianPlanForAudit(map, tw, ts, out float a1, out float b1); plan.Add(string.Format(c, "{0}\t{1:0}\t{2}\t{3:0.0}\t{4}\t{5:0.0}\t{6:0.0}\t{7:0.0}\t{8:0.00}\t{9:0.00}\t{10}\t{11}\t{12:0.00}\t{13:0.00}\t{14}\t{15:0.00}\t{16:0.00}", ch, S, e, s, tw, ts, P.x + N.x * 0.5f * (ra + rb), P.y + N.y * 0.5f * (ra + rb), ra, rb, st, ke, a0, b0, kt, a1, b1)); }
                if (st != 1) return; stations++; var T = new Vector2(N.y, -N.x); var M = P + N * (0.5f * (ra + rb)); float hw = 0.5f * (rb - ra), best = 0f, yM = map.edges[e].YAt(s); int way = -1; var at = Vector2.zero; bool mid = false;
                int x0 = Mathf.FloorToInt((M.x - hw - 2f) / 4f), x1 = Mathf.FloorToInt((M.x + hw + 2f) / 4f), z0 = Mathf.FloorToInt((M.y - hw - 2f) / 4f), z1 = Mathf.FloorToInt((M.y + hw + 2f) / 4f);
                for (int gx = x0; gx <= x1; gx++) for (int gz = z0; gz <= z1; gz++)
                    {
                        if (!grid.TryGetValue(((long)gx << 32) ^ (uint)gz, out var l)) continue;
                        foreach (int i in l) { if (Mathf.Abs(pts[i].y - yM) > 2.5f) continue; var q = pts[i].p - P; if (Mathf.Abs(Vector2.Dot(q, T)) > 0.5f) continue; float lat = Vector2.Dot(q, N), dep = Mathf.Min(lat - ra, rb - lat) + IwCar; if (dep <= best) continue; best = dep; way = pts[i].way; at = pts[i].p; mid = lat > ra && lat < rb; }
                    }
                if (way < 0) return; over++; rows.Add(string.Format(c, "{0}\t{1:0}\t{2}\t{3:0.0}\t{4}\t{5:0.0}\t{6:0.0}\t{7:0.00}\t{8:0.00}\t{9:0.00}\t{10}\t{11}\t{12:0.0}\t{13:0.0}", ch, S, e, s, tw, M.x, M.y, ra, rb, best, mid ? 1 : 0, ways[way], at.x, at.y));
            });
            File.WriteAllLines(Path.Combine(dir, $"islandways_{tag}.tsv"), rows); File.WriteAllLines(Path.Combine(dir, $"islandplan_{tag}.tsv"), plan); Debug.Log($"[ISLANDWAYS] {tag}: {nTurn} ways through junctions, {ways.Count - nTurn} lanes, {stations} stations of raised median, {over} with a car's side over them");
        }
    }
}
