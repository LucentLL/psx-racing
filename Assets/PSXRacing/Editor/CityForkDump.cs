using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ROADS 11-30: what the generator decided round a shallow fork, as the tiles draw it (edit-mode batch, no play mode).
    ///   -executeMethod PSXRacing.EditorTools.CityForkDump.Run
    ///   PSX_FD_AT="name:x,z,r;name:x,z,r"   PSX_FD_TAG=name -> city_forkdump_name.txt in the project folder
    /// Per node: kind (fan / mitre), through pair. Per edge: class, lanes, one-way, link, bridge, name, way, trims, branch
    /// hosts, the line model's extents every 5 m, the stations (arc, height, on structure), the shallow-fork record, the
    /// merge zone, and the sections as the tile holding its middle draws them (clip / collapse / deck flags).
    /// </summary>
    public static class CityForkDump
    {
        public static void Run()
        {
            var inv = CultureInfo.InvariantCulture;
            string tag = System.Environment.GetEnvironmentVariable("PSX_FD_TAG") ?? "run";
            string root = Directory.GetParent(Application.dataPath).FullName;
            var sb = new StringBuilder($"FORK DUMP {System.DateTime.Now:yyyy-MM-dd HH:mm} tag {tag}; SHALLOWFORK {(CityMeshes.ShallowForkOn ? 1 : 0)}\n");
            int code = 0;
            try
            {
                var map = CityMap.Get();
                var trims = CityMeshes.NodeTrims(map);
                var buildings = CityBuildings.Precompute(map);
                sb.Append(CityMeshes.ShallowForkReport(map) + "\n");
                foreach (var item in (System.Environment.GetEnvironmentVariable("PSX_FD_AT") ?? "").Split(';'))
                {
                    var nv = item.Split(':'); if (nv.Length < 2) continue;
                    var c = nv[1].Split(',');
                    var p = new Vector2(float.Parse(c[0], inv), float.Parse(c[1], inv)); float r = float.Parse(c[2], inv);
                    sb.Append($"== {nv[0]} ({p.x:0.0}, {p.y:0.0}) r {r:0}\n");
                    var edges = new HashSet<int>();
                    for (int n = 0; n < map.nodes.Length; n++)
                    {
                        if ((map.nodes[n] - p).magnitude > r) continue;
                        sb.Append(string.Format(inv, "node {0} ({1:0.00}, {2:0.00}) y {3:0.00} {4} through e{5}/e{6} edges {7}\n", n, map.nodes[n].x, map.nodes[n].y, map.nodeY[n],
                            trims.patch[n] ? "FAN" : trims.mitre[n] ? "MITRE" : "-", trims.throughA[n], trims.throughB[n], string.Join(",", map.nodeEdges[n])));
                        foreach (int ei in map.nodeEdges[n]) edges.Add(ei);
                    }
                    // the tiles the spot covers, built so the clips and sections are the drawn ones
                    int tx0 = Mathf.FloorToInt((p.x - r) / CityMeshes.TileSize), tx1 = Mathf.FloorToInt((p.x + r) / CityMeshes.TileSize);
                    int tz0 = Mathf.FloorToInt((p.y - r) / CityMeshes.TileSize), tz1 = Mathf.FloorToInt((p.y + r) / CityMeshes.TileSize);
                    foreach (int ei in edges.OrderBy(x => x))
                    {
                        var e = map.edges[ei];
                        sb.Append(string.Format(inv, "edge {0} n{1}->n{2} cls {3} lanes {4} ow {5} link {6} bridge {7} tunnel {8} layer {9} len {10:0.0} w {11:0.00} way {12} name '{13}' atA {14:0.0} atB {15:0.0} branchA {16} branchB {17}\n",
                            ei, e.a, e.b, e.cls, e.lanes, e.oneway ? 1 : 0, e.link ? 1 : 0, e.bridge ? 1 : 0, e.tunnel ? 1 : 0, e.layer, e.length, e.width, e.wayId, e.name ?? "",
                            trims.atA[ei], trims.atB[ei], trims.branchA[ei], trims.branchB[ei]));
                        var ext = new List<string>();
                        for (float s = 0f; s <= e.length + 1e-3f; s += 5f) { LineModel.Extents(e, s, out float eM, out float eP); ext.Add(string.Format(inv, "{0:0}:{1:0.0}/{2:0.0}", s, eP, eM)); }
                        sb.Append("   ext(left/right) " + string.Join(" ", ext) + "\n");
                        if (e.stS != null)
                        {
                            var st = new List<string>();
                            for (int i = 0; i < e.stS.Length; i++) st.Add(string.Format(inv, "{0:0.0}:{1:0.00}{2}", e.stS[i], e.stY[i], e.stElev[i] ? "D" : ""));
                            sb.Append("   stations " + string.Join(" ", st) + "\n");
                        }
                        sb.Append("   pts " + string.Join(" ", e.pts.Select(q => string.Format(inv, "{0:0.0},{1:0.0}", q.x, q.y))) + "\n");
                        string z = CityMeshes.ShallowForkEdgeNote(map, ei);
                        if (z.Length > 0) sb.Append("   " + z + "\n");
                        var mid = e.PointAt(e.length * 0.5f);
                        int tx = Mathf.Clamp(Mathf.FloorToInt(mid.x / CityMeshes.TileSize), tx0, tx1), tz = Mathf.Clamp(Mathf.FloorToInt(mid.y / CityMeshes.TileSize), tz0, tz1);
                        CityMeshes.Build(map, trims, buildings, tx, tz);
                        sb.Append(CityMeshes.DescribeSections(map, trims, e));
                    }
                }
            }
            catch (System.Exception ex) { sb.Append("FAILED: " + ex + "\n"); code = 1; }
            // (roads 12-01) PSX_FD_KINK="x,z,r;...": every kink the spot table's KINK counts within r of the point
            try
            {
                var kmap = CityMap.Get(); var ktrims = CityMeshes.NodeTrims(kmap);
                foreach (var item in (System.Environment.GetEnvironmentVariable("PSX_FD_KINK") ?? "").Split(';'))
                {
                    var c = item.Split(','); if (c.Length < 3) continue;
                    var kp = new Vector2(float.Parse(c[0], inv), float.Parse(c[1], inv)); float kr = float.Parse(c[2], inv);
                    CityKinkProbe.KinkNotes = new List<string>();
                    int kn = CityKinkProbe.KinksNear(kmap, ktrims, kp, kr);
                    sb.Append(string.Format(inv, "== kinks within {0:0.0} m of ({1:0.0}, {2:0.0}): {3}\n", kr, kp.x, kp.y, kn));
                    foreach (var ln in CityKinkProbe.KinkNotes) sb.Append("  " + ln + "\n");
                    CityKinkProbe.KinkNotes = null;
                }
            }
            catch (System.Exception ex) { sb.Append("KINK FAILED: " + ex + "\n"); }
            // PSX_FD_TRI="x,z,r;...": every road triangle (its tap owner, plan corners, heights, u range) touching that disc
            try
            {
                var map = CityMap.Get();
                var trims = CityMeshes.NodeTrims(map);
                var buildings = CityBuildings.Precompute(map);
                CityMeshes.RecordTap = true;
                foreach (var item in (System.Environment.GetEnvironmentVariable("PSX_FD_TRI") ?? "").Split(';'))
                {
                    var c = item.Split(','); if (c.Length < 3) continue;
                    var p = new Vector2(float.Parse(c[0], inv), float.Parse(c[1], inv)); float r = float.Parse(c[2], inv);
                    var tm = CityMeshes.Build(map, trims, buildings, Mathf.FloorToInt(p.x / CityMeshes.TileSize), Mathf.FloorToInt(p.y / CityMeshes.TileSize));
                    sb.Append(string.Format(inv, "== triangles within {0:0.0} m of ({1:0.0}, {2:0.0})\n", r, p.x, p.y));
                    // (roads 11-30) what stands on the ground there too (the island gate's non-road meshes)
                    foreach (var (name, m) in new[] { ("ground", tm.ground), ("kerbs", tm.kerbs), ("barriers", tm.barriers), ("banks", tm.banks), ("structure", tm.structure), ("guardrails", tm.guardrails) })
                    {
                        if (m == null) continue;
                        var mv = m.vertices; var mo = tm.origin;
                        for (int sm = 0; sm < m.subMeshCount; sm++)
                        {
                            var t = m.GetTriangles(sm);
                            for (int i = 0; i + 2 < t.Length; i += 3)
                            {
                                Vector3 a = mv[t[i]] + mo, b = mv[t[i + 1]] + mo, cc = mv[t[i + 2]] + mo;
                                float x0 = Mathf.Min(a.x, Mathf.Min(b.x, cc.x)), x1 = Mathf.Max(a.x, Mathf.Max(b.x, cc.x)), z0 = Mathf.Min(a.z, Mathf.Min(b.z, cc.z)), z1 = Mathf.Max(a.z, Mathf.Max(b.z, cc.z));
                                if (p.x < x0 - r || p.x > x1 + r || p.y < z0 - r || p.y > z1 + r) continue;
                                if (x1 - x0 > 40f || z1 - z0 > 40f) continue;   // the lattice's big cells say nothing
                                sb.Append(string.Format(inv, "  {0} sub {1}: ({2:0.00},{3:0.00},{4:0.000}) ({5:0.00},{6:0.00},{7:0.000}) ({8:0.00},{9:0.00},{10:0.000})\n",
                                    name, sm, a.x, a.z, a.y, b.x, b.z, b.y, cc.x, cc.z, cc.y));
                            }
                        }
                    }
                    if (tm.roads == null) continue;
                    var own = CityForkCheck.OwnersOf(tm); var v = tm.roads.vertices; var uv = tm.roads.uv; var o = tm.origin;
                    for (int sm = 0; sm < tm.roads.subMeshCount && sm < tm.roadSlots.Length; sm++)
                    {
                        var t = tm.roads.GetTriangles(sm);
                        for (int i = 0; i + 2 < t.Length; i += 3)
                        {
                            Vector3 a = v[t[i]] + o, b = v[t[i + 1]] + o, cc = v[t[i + 2]] + o;
                            float x0 = Mathf.Min(a.x, Mathf.Min(b.x, cc.x)), x1 = Mathf.Max(a.x, Mathf.Max(b.x, cc.x)), z0 = Mathf.Min(a.z, Mathf.Min(b.z, cc.z)), z1 = Mathf.Max(a.z, Mathf.Max(b.z, cc.z));
                            if (p.x < x0 - r || p.x > x1 + r || p.y < z0 - r || p.y > z1 + r) continue;
                            sb.Append(string.Format(inv, "  slot {0} owner {1} v{2}: ({3:0.00},{4:0.00},{5:0.000}) ({6:0.00},{7:0.00},{8:0.000}) ({9:0.00},{10:0.00},{11:0.000}) u {12:0.000} {13:0.000} {14:0.000}\n",
                                tm.roadSlots[sm], own[t[i]], t[i], a.x, a.z, a.y, b.x, b.z, b.y, cc.x, cc.z, cc.y, uv[t[i]].x, uv[t[i + 1]].x, uv[t[i + 2]].x));
                        }
                    }
                }
            }
            catch (System.Exception ex) { sb.Append("TRI FAILED: " + ex + "\n"); }
            File.WriteAllText(Path.Combine(root, $"city_forkdump_{tag}.txt"), sb.ToString());
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }
    }
}
