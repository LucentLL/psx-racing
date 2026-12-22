using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using PSXRacing.City;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    public static partial class CityRefSpots
    {
        /// <summary>
        /// (MEDIANS-1222) EVERY CROSSING GATE OF THE CITY against the drawn pavement: PC136's place and the new rule's
        /// (CityRail.GateClear.cs), and the run-time table for tiles baked before it (CityRail.GateMoves.Data.cs).
        ///   -executeMethod PSXRacing.EditorTools.CityRefSpots.RunGateCensus
        ///     PSX_GATE_DIR (out: gates.tsv, gates.txt), PSX_GATE_DATA (write the table here; unset: gates.txt only counts it)
        /// A gate stands wrong where its foot is on pavement, or its mechanism (0.5 m toward the road) less than 0.6 m past a kerb, or its
        /// foot less than 1.8 m past the edge line where there is no kerb, or it is a second set between two tracks of one crossing.
        /// </summary>
        public static void RunGateCensus()
        {
            var inv = CultureInfo.InvariantCulture; int code = 0;
            string dir = System.Environment.GetEnvironmentVariable("PSX_GATE_DIR") ?? "Screenshots/City/gates"; Directory.CreateDirectory(dir);
            var go = new GameObject("~gates");
            try
            {
                var map = CityMap.Get(); var world = go.AddComponent<CityWorld>();
                world.EnsureRing(new Vector3(0f, 0f, 0f), 0); world.DropAll();
                var trims = world.NodeTrims; var bld = world.Buildings;
                CityRail.On = true; CityRail.Census(map, trims, bld);
                var tsv = new StringBuilder("verdict\tdir\troad\tcls\tedge\tx\tz\twas_x\twas_z\twas_clear\twas_in_m\tnow_x\tnow_z\tnow_clear\tnow_need\tback\tside\tmoved_m\tarm_was\tarm_now\n");
                var data = new StringBuilder(); var marks = new StringBuilder(); int markRows = 0; var n = new SortedDictionary<string, int>(System.StringComparer.Ordinal); int rows = 0;
                void Count(string k) { n.TryGetValue(k, out int v); n[k] = v + 1; }
                foreach (var (c, d, was, now) in CityRail.GateList(map, trims, bld))
                {
                    if (!CityRail.InCity(map, c.at)) continue;
                    Count("approaches");
                    bool Kerb(CityRail.Gate g) => CityMeshes.KerbedSide(map, map.edges[g.edge], g.dir > 0 ? -g.side : g.side);
                    float inM = 0f; string v;
                    if (!was.has && !now.has) v = "none";
                    else if (!was.has) v = "MISSING";
                    else if (!now.has) v = "SECOND SET";
                    else
                    {
                        if (was.clear <= 0f) for (inM = 0.1f; inM < 25f; inM += 0.1f) if (CityMeshes.PavementClear(map, trims, was.foot + was.right * inM, was.roadY, 1f, out _) > 0f) break;
                        v = was.clear <= 0f ? "IN THE ROAD" : was.clear < (Kerb(was) ? 1.1f : 1.7f) ? "TOO NEAR" : "ok";
                    }
                    if (was.has) Count("PC136 " + v); else Count("PC136 " + v);
                    if (now.has) { float need = Kerb(now) ? CityRail.GateKerbM : CityRail.GateOpenM; Count(now.clear <= 0f ? "NEW in the road" : now.clear < need - 0.16f ? "NEW too near" : "NEW ok"); }
                    var e = map.edges[c.edge]; float mv = was.has && now.has ? Vector2.Distance(was.foot, now.foot) : 0f;
                    tsv.Append(string.Format(inv, "{0}\t{1}\t{2}\t{3}\t{4}\t{5:0.0}\t{6:0.0}\t{7:0.00}\t{8:0.00}\t{9:0.00}\t{10:0.0}\t{11:0.00}\t{12:0.00}\t{13:0.00}\t{14:0.00}\t{15:0.0}\t{16}\t{17:0.00}\t{18:0.0}\t{19:0.0}\n", v, d, c.road, c.cls, c.edge, c.at.x, c.at.y,
                        was.foot.x, was.foot.y, was.clear, inM, now.foot.x, now.foot.y, now.clear, now.has ? (Kerb(now) ? CityRail.GateKerbM : CityRail.GateOpenM) : 0f, now.back, now.side, mv, was.armL, now.armL));
                    float Y(CityRail.Gate g) => Mathf.Max(CityMeshes.SharedGroundAt(map, trims, bld, g.foot.x, g.foot.y), g.roadY - 0.3f);
                    if (v == "SECOND SET") { data.Append(string.Format(inv, "            {0:0.###}f, {1:0.###}f, float.NaN, float.NaN, 0f, 0f,   // {2}, second set\n", was.foot.x, was.foot.y, c.road)); rows++; }
                    else if ((v == "IN THE ROAD" || v == "TOO NEAR") && mv > 0.1f)
                    {
                        // the turn that carries the old look onto the new one; a mast moved to the median turns no farther (its arm then leans away from the road)
                        float turn = Mathf.Atan2(was.fwd.x * now.fwd.y - was.fwd.y * now.fwd.x, Vector2.Dot(was.fwd, now.fwd));
                        data.Append(string.Format(inv, "            {0:0.###}f, {1:0.###}f, {2:0.###}f, {3:0.###}f, {4:0.###}f, {5:0.####}f,   // {6}, {7}\n", was.foot.x, was.foot.y, now.foot.x, now.foot.y, Y(now) - Y(was), turn, c.road, v.ToLowerInvariant())); rows++;
                    }
                }
                foreach (var c in CityRail.Crossings)
                {
                    if (c.kind != "AT-GRADE" || c.edge < 0 || !CityRail.IsLevel(c) || !CityRail.InCity(map, c.at)) continue;
                    for (int d = -1; d <= 1; d += 2)
                    {
                        var was = CityRail.Marks(map, trims, c, c.way, d, false); var now = CityRail.Marks(map, trims, c, c.way, d, true); bool second = was.Count > 0 && !CityRail.GateNew(map, trims, bld, c.way, c, d).has;
                        foreach (var m in was)
                        {
                            string what = m.lane < 0 ? "stop line" : "RXR"; Count("marks PC136 " + what); string row = string.Format(inv, "            {0:0.###}f, {1:0.###}f, {2:0.####}f, {3:0.###}f, {4:0.##}f, ", m.c.x, m.c.y, Mathf.Atan2(m.fwd.x, m.fwd.y), m.ha, m.hl);
                            if (second) { Count("marks between two tracks: " + what); marks.Append(row + "float.NaN, 0f, 0f, 1f, 0f, 0f,   // " + c.road + "\n"); markRows++; continue; }
                            int j = now.FindIndex(x => x.lane == m.lane); if (j < 0) { Count("marks the rule leaves out: " + what); continue; }
                            var q = now[j]; float off = Vector2.Distance(q.c, m.c), side = Mathf.Abs(Vector2.Dot(q.c - m.c, new Vector2(m.fwd.y, -m.fwd.x))); if (side > 0.5f || Mathf.Abs(q.ha - m.ha) > 0.4f) Count("marks off their lanes by over 0.5 m: " + what);
                            if (off < 0.15f && Mathf.Abs(q.ha - m.ha) < 0.1f) continue;
                            float up = map.edges[q.edge].YAt(CityRail.ArcAt(map.edges[q.edge], q.c)) - map.edges[m.edge].YAt(CityRail.ArcAt(map.edges[m.edge], m.c));
                            marks.Append(row + string.Format(inv, "{0:0.###}f, {1:0.###}f, {2:0.####}f, {3:0.####}f, {4:0.###}f, 0f,   // {5} {6}\n", q.c.x, q.c.y, Mathf.Atan2(q.fwd.x, q.fwd.y), q.ha / Mathf.Max(0.1f, m.ha), up, c.road, what)); markRows++;
                        }
                    }
                }
                File.WriteAllText(Path.Combine(dir, "gates.tsv"), tsv.ToString());
                var log = new StringBuilder("CROSSING GATES " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\n"); foreach (var kv in n) log.Append(kv.Key + "\t" + kv.Value + "\n"); log.Append("rows for the run-time table\t" + rows + " gates, " + markRows + " marks\n");
                File.WriteAllText(Path.Combine(dir, "gates.txt"), log.ToString()); Debug.Log(log.ToString());
                string df = System.Environment.GetEnvironmentVariable("PSX_GATE_DATA");
                if (!string.IsNullOrEmpty(df))
                    File.WriteAllText(df, "namespace PSXRacing.City\n{\n    /// <summary>(MEDIANS-1222) Made by CityRefSpots.RunGateCensus: do not edit. One row a gate the tiles baked before PSX_CITY_RXRCLEAR\n    /// hold at a wrong place: old x, z; new x, z (NaN: a second set between two tracks of one crossing, taken out); height change; turn (rad).</summary>\n    public static class CityRailGateMoves\n    {\n        public static readonly float[] D =\n        {\n"
                        + data + "        };\n        /// <summary>One row a stop line or RXR marking: its middle x, z, heading (rad), half size across and along; the new middle (NaN: taken out),\n        /// heading, scale across, height change, 0.</summary>\n        public static readonly float[] M =\n        {\n" + marks + "        };\n    }\n}\n");
            }
            catch (System.Exception e) { Debug.LogError(e.ToString()); code = 1; }
            finally { Object.DestroyImmediate(go); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>
        /// (MEDIANS-1222) THE RUN-TIME MOVE CHECKED ON A REAL BAKE: every tile of the table read twice from PSX_GATE_TILES (a bake's CityTiles
        /// folder), as baked and with the moves; each mast's base corner looked for at its old and its new place, the drawn asphalt under each,
        /// the paint's height over the road under it.   -executeMethod PSXRacing.EditorTools.CityRefSpots.RunGateMoveCheck, out PSX_GATE_DIR/moves.txt
        /// </summary>
        public static void RunGateMoveCheck()
        {
            int code = 0; string dir = System.Environment.GetEnvironmentVariable("PSX_GATE_DIR") ?? "Screenshots/City/gates", tiles = System.Environment.GetEnvironmentVariable("PSX_GATE_TILES"); Directory.CreateDirectory(dir);
            try
            {
                var log = new StringBuilder("RUN-TIME GATE MOVES on " + tiles + "\n"); var n = new SortedDictionary<string, int>(System.StringComparer.Ordinal); void Count(string k) { n.TryGetValue(k, out int v); n[k] = v + 1; }
                float T = CityMeshes.TileSize; var D = CityRailGateMoves.D; var M = CityRailGateMoves.M; var set = new SortedSet<(int, int)>();
                for (int i = 0; i + 6 <= D.Length; i += 6) set.Add((Mathf.FloorToInt(D[i] / T), Mathf.FloorToInt(D[i + 1] / T)));
                for (int i = 0; i + 11 <= M.Length; i += 11) set.Add((Mathf.FloorToInt(M[i] / T), Mathf.FloorToInt(M[i + 1] / T)));
                foreach (var (tx, tz) in set)
                {
                    CityTileCache.GateMovesOn = false; var was = CityTileCache.Apply(CityTileCache.Read(tiles, tx, tz, false)); CityTileCache.GateMovesOn = true; var now = CityTileCache.Apply(CityTileCache.Read(tiles, tx, tz, false));
                    if (was == null || now == null || was.rail == null) { Count("tile not read"); log.Append($"{tx},{tz} not read\n"); continue; }
                    var o = was.origin; var av = was.rail.vertices; var bv = now.rail.vertices; var uv = was.rail.uv; var ix = new HashSet<int>(was.rail.GetTriangles(2)); var rv = was.roads.vertices; var rt = new List<int>();
                    for (int s = 0; s < was.roads.subMeshCount; s++) if (CityMeshes.RoadSlot((int)was.roadSlots[s], out _, out _)) rt.AddRange(was.roads.GetTriangles(s));
                    // the road's height under a point (NaN: none within 0.7 m of y)
                    float Road(float x, float z, float y)
                    {
                        float best = float.NaN;
                        for (int q = 0; q + 2 < rt.Count; q += 3)
                        {
                            Vector3 a = rv[rt[q]], b = rv[rt[q + 1]], c = rv[rt[q + 2]]; float dd = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z); if (Mathf.Abs(dd) < 1e-7f) continue;
                            float u = ((b.z - c.z) * (x - c.x) + (c.x - b.x) * (z - c.z)) / dd, w = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / dd; if (u < -1e-4f || w < -1e-4f || u + w > 1.0001f) continue;
                            float h = u * a.y + w * b.y + (1f - u - w) * c.y; if (Mathf.Abs(h - y) < 0.7f && (float.IsNaN(best) || h > best)) best = h;
                        }
                        return best;
                    }
                    bool Base(Vector3[] v, float x, float z, out float y) { y = 0f; bool any = false; foreach (int k in ix) { float dx = v[k].x - x, dz = v[k].z - z; if (Mathf.Abs(dx * dx + dz * dz - 0.08f) < 0.005f) { y = any ? Mathf.Min(y, v[k].y) : v[k].y; any = true; } } return any; }
                    for (int i = 0; i + 6 <= D.Length; i += 6)
                    {
                        if (Mathf.FloorToInt(D[i] / T) != tx || Mathf.FloorToInt(D[i + 1] / T) != tz) continue; Count("gates in the table");
                        float ox = D[i] - o.x, oz = D[i + 1] - o.z, nx = D[i + 2] - o.x, nz = D[i + 3] - o.z; bool a = Base(av, ox, oz, out float ya), left = Base(bv, ox, oz, out _); Count(a ? "gate found in the bake at its old place" : "gate NOT in the bake at its old place");
                        if (!a) { log.Append($"no gate at {D[i]:0.0}, {D[i + 1]:0.0}\n"); continue; }
                        if (!float.IsNaN(Road(ox, oz, ya))) Count("old place: foot on drawn asphalt"); if (left) { Count("old place: still a gate after the move"); log.Append($"left at {D[i]:0.0}, {D[i + 1]:0.0}\n"); }
                        if (float.IsNaN(D[i + 2])) { Count("second set taken out"); continue; }
                        bool b = Base(bv, nx, nz, out float yb); Count(b ? "gate stands at its new place" : "gate NOT at its new place"); if (!b) log.Append($"not at {D[i + 2]:0.0}, {D[i + 3]:0.0}\n");
                        if (b && !float.IsNaN(Road(nx, nz, yb))) { Count("new place: foot on drawn asphalt"); log.Append($"on asphalt at {D[i + 2]:0.0}, {D[i + 3]:0.0}\n"); }
                    }
                    int moved = 0, onRoad = 0, buried = 0; foreach (int k in ix)
                    {
                        if (!CityRail.IsPaintUvForTools(uv[k]) || (av[k] - bv[k]).sqrMagnitude < 1e-8f || bv[k].y < -500f) continue; moved++; float h = Road(bv[k].x, bv[k].z, bv[k].y); if (float.IsNaN(h)) continue; onRoad++; if (bv[k].y < h) buried++;
                    }
                    n.TryGetValue("paint vertices moved", out int m0); n["paint vertices moved"] = m0 + moved; n.TryGetValue("paint vertices moved, on asphalt", out m0); n["paint vertices moved, on asphalt"] = m0 + onRoad; n.TryGetValue("paint vertices moved, under the asphalt", out m0); n["paint vertices moved, under the asphalt"] = m0 + buried;
                }
                foreach (var kv in n) log.Append(kv.Key + "\t" + kv.Value + "\n"); log.Append("error\t" + (CityTileCache.gateError ?? "none") + "\n");
                File.WriteAllText(Path.Combine(dir, "moves.txt"), log.ToString()); Debug.Log(log.ToString()); System.Console.WriteLine(log.ToString());
            }
            catch (System.Exception e) { Debug.LogError(e.ToString()); System.Console.WriteLine(e.ToString()); code = 1; }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}
