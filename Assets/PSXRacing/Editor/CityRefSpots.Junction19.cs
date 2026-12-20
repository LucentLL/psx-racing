using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    public static partial class CityRefSpots
    {
        /// <summary>
        /// JUNCTION-1219 (the owner's slide 16: the pale patch where two roads part). PSX_J19_PHASES:
        ///   census  every place where two one-way pavements that are one surface change asphalt / concrete on two
        ///           lines (CityMeshes.SurfaceJoin.cs), OLD (found) and NEW (left after the rule): j19_pairs_TAG.tsv;
        ///   frames  the eyes of PSX_J19_EYES = "id,eyeX,eyeZ,lookX,lookZ,up[,lookUp[,ortho]];..." shot NEW, then OLD
        ///           (the rule switched off in this run): id_new.png, id_old.png.
        /// PSX_J17_DIR, PSX_J17_TAG name the output.
        /// </summary>
        public static void RunJunction19()
        {
            int code = 0; var inv = CultureInfo.InvariantCulture; var log = new StringBuilder();
            string dir = System.Environment.GetEnvironmentVariable("PSX_J17_DIR") ?? "j19", tag = System.Environment.GetEnvironmentVariable("PSX_J17_TAG") ?? "NEW";
            string phases = System.Environment.GetEnvironmentVariable("PSX_J19_PHASES") ?? "census,frames";
            Directory.CreateDirectory(dir);
            var go = new GameObject("~cityJ19");
            try
            {
                var map = CityMap.Get(); PSXRacingBuilder.EnsureCityTextures();
                var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll();
                var trims = world.NodeTrims; var bld = world.Buildings;
                bool ruleOn = CityMeshes.SurfaceJoinOn;
                log.AppendLine($"J19 {System.DateTime.Now:yyyy-MM-dd HH:mm} tag {tag}; PSX_CITY_SURFJOIN {(ruleOn ? "ON" : "OFF")}, reach {CityMeshes.SurfJoinReachM:0} m");
                if (phases.Contains("census"))
                {
                    var pairs = CityMeshes.SurfJoinCensus(map);
                    var tsv = new StringBuilder("a\tb\tsA\tsB\tstep_m\tgap_m\tx\tz\tjoined\tpass\tnameA\tnameB\tclsA\tclsB\n");
                    foreach (var p in pairs.OrderByDescending(q => q.stepM))
                    {
                        var A = map.edges[p.a]; var B = map.edges[p.b];
                        tsv.Append(string.Format(inv, "e{0}\te{1}\t{2:0.0}\t{3:0.0}\t{4:0.0}\t{5:0.0}\t{6:0.0}\t{7:0.0}\t{8}\t{9}\t{10}\t{11}\t{12}{13}\t{14}{15}\n",
                            p.a, p.b, p.sA, p.sB, p.stepM, p.gapM, p.at.x, p.at.y, p.joined ? 1 : 0, p.pass, A.name, B.name, A.cls, A.link ? "L" : "", B.cls, B.link ? "L" : ""));
                    }
                    File.WriteAllText(Path.Combine(dir, "j19_pairs_" + tag + ".tsv"), tsv.ToString());
                    // places: pairs within 60 m of each other are one place
                    int Places(IEnumerable<CityMeshes.SurfJoinPair> set)
                    {
                        var pts = new List<Vector2>();
                        foreach (var p in set) { bool near = false; foreach (var q in pts) if ((q - p.at).sqrMagnitude < 60f * 60f) { near = true; break; } if (!near) pts.Add(p.at); }
                        return pts.Count;
                    }
                    string Row(string what, System.Func<CityMeshes.SurfJoinPair, bool> f)
                    {
                        var all = pairs.Where(f).ToList(); var left = all.Where(p => !p.joined).ToList();
                        return string.Format(inv, "  {0}: OLD {1} pairs at {2} places | NEW {3} pairs at {4} places", what, all.Count, Places(all), left.Count, Places(left));
                    }
                    log.AppendLine("ONE PAVEMENT, TWO CHANGE LINES (two one-way pavements side by side as one surface, the asphalt / concrete line out of step):");
                    log.AppendLine(Row("out of step 0.75 m or more", p => true));
                    log.AppendLine(Row("out of step 3 m or more", p => p.stepM >= 3f));
                    log.AppendLine(Row("out of step 10 m or more", p => p.stepM >= 10f));
                    log.AppendLine(Row("touching or lapping (gap under 0.3 m)", p => p.gapM < 0.3f));
                    log.AppendLine(Row("a paved gore strip between (gap 0.3 to 4.5 m)", p => p.gapM >= 0.3f));
                    log.AppendLine(string.Format(inv, "  the rule: {0} roads take {1:0} m of concrete to a neighbour's line; solved in {2:0} ms", CityMeshes.SjEdges, CityMeshes.SjMetres, CityMeshes.SjMs));
                    foreach (var p in pairs.OrderByDescending(q => q.stepM).Take(12))
                        log.AppendLine(string.Format(inv, "  e{0} s {1:0} | e{2} s {3:0}: {4:0.0} m out of step, gap {5:0.0} m, at ({6:0}, {7:0}) {8}{9}", p.a, p.sA, p.b, p.sB, p.stepM, p.gapM, p.at.x, p.at.y, map.edges[p.a].name, p.joined ? "" : "  LEFT (beyond the reach)"));
                    foreach (var p in pairs.Where(q => (q.at - new Vector2(4040f, 1735f)).sqrMagnitude < 150f * 150f))
                        log.AppendLine(string.Format(inv, "  THE OWNER'S PLACE: e{0} s {1:0.0} | e{2} s {3:0.0}: {4:0.0} m out of step, gap {5:0.0} m, at ({6:0.0}, {7:0.0}), pass {8}, joined {9}", p.a, p.sA, p.b, p.sB, p.stepM, p.gapM, p.at.x, p.at.y, p.pass, p.joined));
                    // (round 2) the painted gores at splits of two non-ramp roads
                    CityMeshes.EnsureMarks(map, trims);
                    log.AppendLine($"FORK GORES (splits of two one-way roads, neither a ramp): {CityMeshes.FgSplits} splits found, {CityMeshes.FgPainted} painted ({CityMeshes.FgGoreM:0} m of gore, {CityMeshes.FgChevrons} chevrons); left: " + string.Join("; ", CityMeshes.FgLeft.Select(kv => kv.Value + " " + kv.Key)));
                    File.WriteAllLines(Path.Combine(dir, "j19_forkgores_" + tag + ".tsv"), CityMeshes.FgLog);
                    foreach (var s in CityMeshes.FgLog.Where(q => q.StartsWith("n3583"))) log.AppendLine("  " + s);
                    foreach (int ei in new[] { 3521, 2370, 13593 })
                    {
                        var e = map.edges[ei]; var sb = new StringBuilder($"  e{ei} stations:");
                        for (int i = 0; i < e.stS.Length; i++) sb.Append(string.Format(inv, " {0:0.0}{1}", e.stS[i], e.stElev[i] ? "E" : ""));
                        log.AppendLine(sb.ToString());
                    }
                }
                if (phases.Contains("frames"))
                {
                    Noon();
                    bool forkOn = CityMeshes.ForkGoreOn, skewOn = CityMeshes.SurfJoinSkewOn;
                    foreach (int state in new[] { 2, 1, 0 })   // NEW, round 1 (one concrete line, the old paint), OLD
                    {
                        bool on = state > 0;
                        CityMeshes.SurfaceJoinOn = on; CityMeshes.ForkGoreOn = state == 2 && forkOn; CityMeshes.SurfJoinSkewOn = state == 2 && skewOn;
                        CityMeshes.SurfJoinReset(); CityMeshes.ResetMarks();
                        foreach (var item in (System.Environment.GetEnvironmentVariable("PSX_J19_EYES") ?? "").Split(new[] { ';' }, System.StringSplitOptions.RemoveEmptyEntries))
                        {
                            var f = item.Split(','); var ep = new Vector2(float.Parse(f[1], inv), float.Parse(f[2], inv)); var lp = new Vector2(float.Parse(f[3], inv), float.Parse(f[4], inv));
                            float up = float.Parse(f[5], inv), lu = f.Length > 6 ? float.Parse(f[6], inv) : 0.3f, ortho = f.Length > 7 ? float.Parse(f[7], inv) : 0f;
                            float Gy(Vector2 q) => map.NearestRoadPoint(q, 12f, false, out int ei, out float s, out float dd) && dd < map.edges[ei].width * 0.5f + 0.5f ? map.edges[ei].YAt(s) : CityMeshes.SharedGroundAt(map, trims, bld, q.x, q.y);
                            var eye = new Vector3(ep.x, Gy(ep) + up, ep.y); var lk = new Vector3(lp.x, Gy(lp) + lu, lp.y);
                            world.EnsureRing(eye, 1);
                            ShootW(dir, f[0] + (state == 2 ? "_new" : state == 1 ? "_r1" : "_old"), eye, Quaternion.LookRotation(lk - eye), ortho, 1920, 1080);
                            world.DropAll();
                            if (state == 2) log.AppendLine(string.Format(inv, "  frame {0}: eye ({1:0.0}, {2:0.00}, {3:0.0})", f[0], eye.x, eye.y, eye.z));
                        }
                    }
                    CityMeshes.SurfaceJoinOn = ruleOn; CityMeshes.ForkGoreOn = forkOn; CityMeshes.SurfJoinSkewOn = skewOn; CityMeshes.SurfJoinReset(); CityMeshes.ResetMarks();
                }
                log.AppendLine("J19 OK");
            }
            catch (System.Exception ex) { log.AppendLine("J19 FAILED " + ex); Debug.LogException(ex); code = 1; }
            finally { Object.DestroyImmediate(go); }
            File.WriteAllText(Path.Combine(dir, "j19_" + tag + ".txt"), log.ToString());
            Debug.Log("[J19]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}
