using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE CITY SANITY CHECK, JOINTS AND OVERLAPPING ROAD PIECES (round D, 12-08; the owner on PC108's Uptown Loop:
    /// "I also still see inconsistent road paths/lines"; the route sweep: an edge line that jumps close to a lane
    /// width where a bridge deck starts and swings back, thin solid lines crossing the dashes at an angle where
    /// two road pieces lie over each other).
    ///
    /// AS BUILT: the part builds every road tile with the road tap on and reads the drawn ribbon quads (the line
    /// gate's reader, CityAudit.RunLineGate - so one run gives the line gate's totals too, in city_linegate.*),
    /// never the line model's answers (CityAudit.JointsRead.cs holds the reading and the definitions):
    ///   K1   plain joints (one road piece in, one out: a way boundary, a deck's start or end, a lane-count or width
    ///        change) where a PAINTED line steps, moves sideways faster than any taper, or swings out and back,
    ///        within 60 m - counted at 0.3 m, 1 m and 1.8 m
    ///   K1p  the same for the PAVEMENT's edges (written apart: a turn bay's or a bus bay's own flare is in it)
    ///   K2   pairs of road pieces drawn over each other at one level (0.5 m2 or more), their m2, and how many
    ///        carry paint from both; by what the two pieces are to each other in the graph
    ///   K2s  pavement strips drawn with their texture squeezed (the dark stripe between dashes) or stretched
    /// Writes city_sanity_joints.csv (K1 / K1p, one row a joint, world x / z) and city_sanity_overlaps.csv (K2, one
    /// row a pair).
    ///   PSX_SANITY_ONLY=Joints          this part
    ///   PSX_LG_BOX / PSX_LG_TILES       only those tiles (a box run for one place; the gate's own scoping)
    ///   PSX_JOINTS_SPOTS=name,x,z,r;... every line's (w, lat) at the joints near those points (the worklist)
    /// </summary>
    public static partial class CitySanity
    {
        public static void PartJoints()
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            string k1Csv = CsvPath("joints"), k2Csv = CsvPath("overlaps");
            foreach (var f in new[] { k1Csv, k2Csv }) if (File.Exists(f)) File.Delete(f);
            var map0 = CityMap.Get();      // the fit runs at load
            Line($"JOINTS: PSX_CITY_JOINTFIX {(LineModel.JointFixOn ? "on" : "off")}; {LineModel.JointFixReport()}");
            {
                // what the fit changed, for the record (and round A: the merge / split nodes whose trunk changed)
                var fl = new List<string>(LineModel.JointFixLog);
                var en = new List<int>(LineModel.JointFitEndNodes); en.Sort();
                fl.Add("END NODES (a merge or split whose trunk the fit changed): " + string.Join(" ", en));
                File.WriteAllLines(Path.Combine(Root, "city_sanity_jointfix.txt"), fl);
            }
            var n = CityAudit.JointsAsBuilt(Line, k1Csv, k2Csv, Root);
            Line($"JOINTS (after the trims solve): {LineModel.JointFixReport()}");
            foreach (var hl in LineModel.JointSplitHoldLog) Line("    hold: " + hl);
            {
                // the ramp ends the merge-zone code turned away (for the record: a ramp joining ON a twin deck keeps the old
                // drawing, its lane clipped to a sliver - sweep u04950, u06250, u06450; nobody's fix tonight)
                var zr = new StringBuilder();
                foreach (var kv in CityMeshes.ZoneRejects) zr.Append(kv.Value).Append(" '").Append(kv.Key).Append("', ");
                int drawn = 0; foreach (var z in CityMeshes.Zones) if (z.k > 0) drawn++;
                Line($"  merge zones drawn {drawn} of {CityMeshes.Zones.Count}; ramp ends turned away: {zr}");
            }
            // IS THE TRIMS SOLVE THE SAME EVERY TIME? (the sweep's frames at u00450 / u03350 show lane lines the
            // editor does not draw at the same commit.) The solve the tiles above were built from, then two more in
            // this process: the merge zones and a sum over every ease must not change.
            if (System.Environment.GetEnvironmentVariable("PSX_JOINTS_SOLVES") != "0" && map0 != null)
            {
                string Sig()
                {
                    double sum = 0; int eases = 0, aux = 0;
                    foreach (var e in map0.edges)
                    {
                        if (e.lmEase == null) continue;
                        foreach (var z in e.lmEase) { eases++; if (z.aux) aux++; sum += e.index * 1e-3 + z.dw * 3.1 + z.len * 0.7 + z.d0 * 0.3 + z.auxD + z.auxW * 2.0 + z.auxXF * 0.5 + z.auxLt; }
                    }
                    int zk = 0; foreach (var z in CityMeshes.Zones) if (z.k > 0) zk++;
                    return string.Format(inv, "{0} merge zones ({1} drawn), {2} eases ({3} aux), ease sum {4:0.000}", CityMeshes.Zones.Count, zk, eases, aux, sum);
                }
                string s0 = Sig();
                CityMeshes.ComputeTrims(map0); string s1 = Sig();
                CityMeshes.ComputeTrims(map0); string s2 = Sig();
                Line("  trims solve as the tiles were built: " + s0);
                Line("  the next solve in this process:     " + s1 + (s1 == s0 ? "" : "   <-- DIFFERS"));
                Line("  and the one after:                   " + s2 + (s2 == s1 ? "" : "   <-- DIFFERS"));
            }
            {
                // the tiles the fit touches (every changed edge and the edges within two joints of it, sampled every
                // 2 m, a neighbour tile where within 40 m of its border): the line gate's PSX_LG_TILES for the A/B
                if (map0 != null && LineModel.JointFitEdgeSet.Count + LineModel.JointTaperEdgeSet.Count > 0)
                {
                    var near = new HashSet<int>(LineModel.JointFitEdgeSet);
                    near.UnionWith(LineModel.JointTaperEdgeSet);
                    for (int hop = 0; hop < 2; hop++)
                    {
                        var add = new List<int>();
                        foreach (int ei in near)
                            foreach (int nd in new[] { map0.edges[ei].a, map0.edges[ei].b })
                                foreach (int o in map0.nodeEdges[nd]) if (!near.Contains(o)) add.Add(o);
                        foreach (int o in add) near.Add(o);
                    }
                    var tiles = new HashSet<long>(); var tl = new StringBuilder();
                    float T = CityMeshes.TileSize;
                    foreach (int ei in near)
                    {
                        var e = map0.edges[ei];
                        for (float s = 0f; ; s += 2f)
                        {
                            var p = e.PointAt(Mathf.Min(s, e.length));
                            int tx = Mathf.FloorToInt(p.x / T), tz = Mathf.FloorToInt(p.y / T);
                            float bx = p.x - tx * T, bz = p.y - tz * T;
                            for (int dx = -1; dx <= 1; dx++)
                                for (int dz = -1; dz <= 1; dz++)
                                {
                                    if (dx < 0 && bx > 40f) continue; if (dx > 0 && bx < T - 40f) continue;
                                    if (dz < 0 && bz > 40f) continue; if (dz > 0 && bz < T - 40f) continue;
                                    long key = ((long)(tx + dx) << 32) ^ (uint)(tz + dz);
                                    if (tiles.Add(key)) tl.Append(tx + dx).Append(' ').Append(tz + dz).Append('\n');
                                }
                            if (s >= e.length) break;
                        }
                    }
                    File.WriteAllText(Path.Combine(Root, "city_sanity_joints_tiles.txt"), tl.ToString());
                    Line($"  the fit touches {LineModel.JointFitEdgeSet.Count} edges (lane counts) and {LineModel.JointTaperEdgeSet.Count} (longer tapers), {near.Count} with their neighbours within two joints, {tiles.Count} tiles (city_sanity_joints_tiles.txt)");
                }
            }
            Report("K1", n.k1a, string.Format(inv,
                "plain joints where a painted line steps, moves faster than a taper or swings out and back by 0.3 m or more within 60 m, as drawn; >= 1 m {0}, >= 1.8 m {1}; of {2} joints read ({3} in the map); at deck joints {4} of {5}, at lane-count changes {6} of {7}; lines that step at the joint itself {8}; worst {9:0.00} m at {10}; of the K1 joints {11} are within 60 m of a junction and pass at the turn bay's taper (8:1 to 15:1): a turn lane opening or ending there",
                n.k1b, n.k1c, n.judged, n.joints, n.deckK1, n.deckJoints, n.laneK1, n.laneJoints, n.steps, n.worst, n.worstAt, n.k1Bay));
            Report("K1p", n.k1pa, string.Format(inv, "plain joints where a PAVEMENT edge does the same; >= 1 m {0}, >= 1.8 m {1}", n.k1pb, n.k1pc));
            var keys = new List<string>(n.k1By.Keys);
            keys.Sort((a, b) => n.k1By[b][0] != n.k1By[a][0] ? n.k1By[b][0].CompareTo(n.k1By[a][0]) : string.CompareOrdinal(a, b));
            foreach (var k in keys) Line(string.Format(inv, "  K1 {0}: {1} (>= 1 m {2}, >= 1.8 m {3})", k, n.k1By[k][0], n.k1By[k][1], n.k1By[k][2]));
            Report("K2", n.k2Pairs, string.Format(inv,
                "pairs of road pieces drawn over each other at one level (0.5 m2 or more a pair), {0:0} m2 in all; {1} pairs ({2:0} m2) carry paint from both",
                n.k2Area, n.k2Both, n.k2BothArea));
            var k2 = new List<string>(n.k2By.Keys);
            k2.Sort((a, b) => n.k2By[b][1].CompareTo(n.k2By[a][1]));
            foreach (var k in k2) Line(string.Format(inv, "  K2 {0}: {1:0} pairs, {2:0} m2, paint from both {3:0}", k, n.k2By[k][0], n.k2By[k][1], n.k2By[k][2]));
            Report("K2s", n.stripeQuads, string.Format(inv, "pavement strips under 0.5 m wide drawn with more than three times their width of texture squeezed into them (the flat dark stripe between a broken line's dashes, with a light border), {0:0} m of them; and {1:0} m of ribbon with a strip of 1.5 m or more stretched or squeezed past 1.25x", n.stripeM, n.stretchedM));
            Report("K2x", n.k2xEdges, string.Format(inv, "road pieces with 0.5 m2 or more under (or over) pavement that another emitter draws at the same level (a pocket, a patch, a median strip; counted apart, not in K2), {0:0} m2 in all", n.k2xArea));
            Line($"  joints CSV: {k1Csv}; overlaps CSV: {k2Csv} ({clock.Elapsed.TotalSeconds:0} s with the line gate's build)");
        }
    }
}
