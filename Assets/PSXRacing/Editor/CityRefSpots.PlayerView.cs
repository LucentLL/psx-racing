using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using PSXRacing.City;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ROADSALL (PC139): DOES THE PLAYER SEE THE CITY THAT WAS BAKED? The patch plan is bake only. What a player works out from the
    /// road graph while it runs (junction trims, signals and their channels, crosswalks and stop lines, the traffic's stop places and its
    /// ways through every junction, the racers' kerbs) is written out once as the bake sees it and once with PSX_CITY_PLAYERVIEW=1:
    /// the two files must be equal line for line. Phases of RunRoadsAll:
    ///   patchnodes   charlotte_patchnodes.bytes from the plan in CityPlan (PSX_PN_OUT)
    ///   playerview   pv_TAG.txt, and pv_ways_TAG.tsv: ways whose car would leave the drawn pavement, node by node
    /// </summary>
    public static partial class CityRefSpots
    {
        static void RaPatchNodes(string dir, string tag)
        {
            var map = CityMap.Get(); CityMeshes.SurfaceTrims(map, CityWorld.TrimsFor(map)); var b = CityMeshes.SpNodesWrite(map); if (b == null) throw new Exception("no patch plan in CityPlan");
            string f = RaEnv("PSX_PN_OUT", Path.Combine(dir, "charlotte_patchnodes.bytes")); File.WriteAllBytes(f, b); Debug.Log($"[PATCHNODES] {b.Length} bytes -> {f}");
        }

        static void RaPlayerView(string dir, string tag)
        {
            var c = CultureInfo.InvariantCulture; var map = CityMap.Get(); var rule = CityWorld.TrimsFor(map); var L = new List<string>(400000);
            // the bake builds tiles first: its surface trims are there before anybody asks for a signal
            if (!CityMeshes.PlayerViewForTools) { CityMeshes.SurfaceTrims(map, rule); CityMeshes.EnsureMarks(map, rule); }
            for (int i = 0; i < map.edges.Length; i++) L.Add(string.Format(c, "E {0} {1:0.0000} {2:0.0000} {3} {4} {5:0.000} {6:0.000}", i, rule.atA[i], rule.atB[i], rule.branchA?[i], rule.branchB?[i], map.edges[i].PaveEdgeM(map.edges[i].length * 0.5f, 1), map.edges[i].PaveEdgeM(map.edges[i].length * 0.5f, -1)));
            for (int n = 0; n < map.nodes.Length; n++) L.Add($"N {n} {rule.patch[n]} {rule.mitre[n]} {rule.throughA[n]} {rule.throughB[n]}");
            foreach (var j in CitySignals.All(map, rule)) foreach (var a in j.approaches) L.Add(string.Format(c, "A {0} {1} {2} {3:0.000} {4:0.000} {5:0.000} {6:0.000} {7:0.000} {8} {9} {10}", j.id, a.edge, a.node, a.sStop, a.at.x, a.at.y, a.inL, a.inR, a.lanesIn, a.group, a.channel));
            foreach (var w in CitySignals.Crosswalks(map, rule)) L.Add(string.Format(c, "W {0} {1} {2:0.000} {3:0.000} {4:0.000} {5:0.0000} {6}", w.edge, w.node, w.sNear, w.sFar, w.sStop, w.k, w.twin));
            var segs = new List<Vector2>(); for (int n = 0; n < map.nodes.Length; n++) { if (!rule.patch[n]) continue; CityMeshes.FanKerbs(map, rule, n, segs); var h = Vector2.zero; float len = 0f; for (int i = 0; i + 1 < segs.Count; i += 2) { h += segs[i]; len += (segs[i + 1] - segs[i]).magnitude; } L.Add(string.Format(c, "K {0} {1} {2:0.00} {3:0.00} {4:0.00}", n, segs.Count, h.x, h.y, len)); }
            var tr = CityTraffic.ForAudit(map, rule); L.AddRange(tr.StopsForAudit());
            // the ways against the drawn pavement: the car's sides 0.95 m either way
            CityMeshes.PlayerViewForTools = false; var ways = new List<string> { "node\tpatched\tx\tz\tfrom\tto\tlaneIn\tlaneOut\toffMax\toffM\tatx\tatz" }; int nWays = 0;
            for (int n = 0; n < map.nodes.Length; n++)
            {
                if (!rule.patch[n]) continue; bool pat = CityMeshes.PvPatched(n);
                tr.WaysForAudit(n, (e1, d1, e2, d2, l1, l2, p) =>
                {
                    var sum = Vector2.zero; for (int i = 0; i < p.Count; i++) sum += p[i] * (i + 1); L.Add(string.Format(c, "P {0} {1} {2} {3} {4} {5} {6:0.00} {7:0.00}", n, e1, e2, l1, l2, p.Count, sum.x, sum.y)); nWays++;
                    float worst = 0f, m = 0f; var at = Vector2.zero;
                    for (int i = 0; i < p.Count; i++)
                    {
                        var t = (p[Mathf.Min(i + 1, p.Count - 1)] - p[Mathf.Max(i - 1, 0)]).normalized; var r = new Vector2(t.y, -t.x); float o = Mathf.Max(CityMeshes.PvOff(map, rule, n, p[i] + r * 0.95f), CityMeshes.PvOff(map, rule, n, p[i] - r * 0.95f));
                        if (o > 0.15f) m += 1f; if (o > worst) { worst = o; at = p[i]; }
                    }
                    if (worst > 0.15f) ways.Add(string.Format(c, "{0}\t{1}\t{2:0.0}\t{3:0.0}\t{4}\t{5}\t{6}\t{7}\t{8:0.00}\t{9:0}\t{10:0.0}\t{11:0.0}", n, pat ? 1 : 0, map.nodes[n].x, map.nodes[n].y, e1, e2, l1, l2, worst, m, at.x, at.y));
                });
            }
            // the racers' corners (Checkpoints/RacingTurns): an arc may come to 1.15 m of the rule's fan kerbs. Where the drawn pavement ends before that: m2 a racer may plan over
            var fans = new List<string> { "node\tpatched\tx\tz\tarea\tdeepest\tatx\tatz" }; var ringSegs = new List<Vector2>();
            for (int n = 0; n < map.nodes.Length; n++)
            {
                if (!rule.patch[n]) continue; var ring = CityMeshes.FanRingOf(map, rule, n); if (ring == null) continue; CityMeshes.FanKerbs(map, rule, n, ringSegs); if (ringSegs.Count < 2) continue;
                Vector2 lo = ring[0], hi = ring[0]; foreach (var p in ring) { lo = Vector2.Min(lo, p); hi = Vector2.Max(hi, p); } float area = 0f, deep = 0f; var at = Vector2.zero; const float G = 0.5f;
                for (float z = lo.y; z <= hi.y; z += G) for (float x = lo.x; x <= hi.x; x += G)
                    {
                        var q = new Vector2(x, z); if (!CityMeshes.PvInRing(ring, q)) continue; float kd = 99f; for (int i = 0; i + 1 < ringSegs.Count; i += 2) kd = Mathf.Min(kd, CityMeshes.PvSeg(q, ringSegs[i], ringSegs[i + 1])); if (kd < 1.15f) continue;
                        // the car's own half width past its line
                        float o = CityMeshes.PvOff(map, rule, n, q); if (o <= 0f) continue; area += G * G; if (o > deep) { deep = o; at = q; }
                    }
                if (area > 0f) fans.Add(string.Format(c, "{0}\t{1}\t{2:0.0}\t{3:0.0}\t{4:0.0}\t{5:0.00}\t{6:0.0}\t{7:0.0}", n, CityMeshes.PvPatched(n) ? 1 : 0, map.nodes[n].x, map.nodes[n].y, area, deep, at.x, at.y));
            }
            File.WriteAllLines(Path.Combine(dir, $"pv_fans_{tag}.tsv"), fans);
            File.WriteAllLines(Path.Combine(dir, $"pv_{tag}.txt"), L); File.WriteAllLines(Path.Combine(dir, $"pv_ways_{tag}.tsv"), ways);
            Debug.Log($"[PLAYERVIEW] {tag}: {L.Count} lines; {nWays} ways, {ways.Count - 1} with a side more than 0.15 m off the pavement");
        }
    }
}
