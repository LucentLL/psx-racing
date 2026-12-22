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
                var data = new StringBuilder(); var n = new SortedDictionary<string, int>(System.StringComparer.Ordinal); int rows = 0;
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
                File.WriteAllText(Path.Combine(dir, "gates.tsv"), tsv.ToString());
                var log = new StringBuilder("CROSSING GATES " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\n"); foreach (var kv in n) log.Append(kv.Key + "\t" + kv.Value + "\n"); log.Append("rows for the run-time table\t" + rows + "\n");
                File.WriteAllText(Path.Combine(dir, "gates.txt"), log.ToString()); Debug.Log(log.ToString());
                string df = System.Environment.GetEnvironmentVariable("PSX_GATE_DATA");
                if (!string.IsNullOrEmpty(df))
                    File.WriteAllText(df, "namespace PSXRacing.City\n{\n    /// <summary>(MEDIANS-1222) Made by CityRefSpots.RunGateCensus: do not edit. One row a gate the tiles baked before PSX_CITY_RXRCLEAR\n    /// hold at a wrong place: old x, z; new x, z (NaN: a second set between two tracks of one crossing, taken out); height change; turn (rad).</summary>\n    public static class CityRailGateMoves\n    {\n        public static readonly float[] D =\n        {\n"
                        + data + "        };\n    }\n}\n");
            }
            catch (System.Exception e) { Debug.LogError(e.ToString()); code = 1; }
            finally { Object.DestroyImmediate(go); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}
