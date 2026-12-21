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
        /// DOT-1 (2026-12-21): junction markings OFF | ON (PSX_CITY_DOTMARKS, flipped in this run).
        ///   PSX_DOT_DIR     the output folder
        ///   PSX_DOT_SAMPLE  the census sample (id kind node x z r arms); the five crossings plus seven more drawn with seed
        ///                   1220 from the places whose nearest junction the game signalises or that are wide
        ///   PSX_DOT_PHASES  "city,places" (city: the city counts OFF | ON; places: plan + driver's eye frames, the diag)
        /// Writes dot_report.txt, dot_places.tsv, &lt;id&gt;_top_OFF/ON.png (the census plan extent: ortho r*1.05, 1280x720,
        /// north up) and &lt;id&gt;_eye_OFF/ON.png (behind the busiest approach's stop line).
        /// </summary>
        public static void RunDotMarks()
        {
            int code = 0; var inv = CultureInfo.InvariantCulture; var log = new StringBuilder();
            string dir = System.Environment.GetEnvironmentVariable("PSX_DOT_DIR") ?? "dot";
            string phases = System.Environment.GetEnvironmentVariable("PSX_DOT_PHASES") ?? "city,places";
            Directory.CreateDirectory(dir);
            var go = new GameObject("~cityDot");
            bool was = CityMeshes.DotMarksOn;
            try
            {
                var map = CityMap.Get(); PSXRacingBuilder.EnsureCityTextures();
                var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll();
                var trims = world.NodeTrims; var bld = world.Buildings;
                log.AppendLine($"DOT-1 {System.DateTime.Now:yyyy-MM-dd HH:mm}; PSX_CITY_DOTMARKS at start {(was ? "1" : "0")}");

                void SetState(bool on)
                {
                    CityMeshes.DotMarksOn = on;
                    CitySignals.DotReset(); CityMeshes.ResetMarks();
                    CitySignals.All(map, trims); CityMeshes.EnsureMarks(map, trims);
                }

                // ---- the places
                var rows = new List<string[]>();
                string sp = System.Environment.GetEnvironmentVariable("PSX_DOT_SAMPLE");
                if (sp != null && File.Exists(sp)) rows = File.ReadAllLines(sp).Skip(1).Where(l => l.Trim().Length > 0).Select(l => l.Split('\t')).ToList();
                string[] five = { "n7842", "n16227", "n7519", "n19689", "n18230" };
                SetState(false);
                var allJ = CitySignals.All(map, trims);
                CitySignals.Junction NearJ(Vector2 c, float r)
                {
                    CitySignals.Junction best = null; float bd = r;
                    foreach (var j in allJ) { float d = Vector2.Distance(j.centre, c); if (d < bd) { bd = d; best = j; } }
                    return best;
                }
                var places = rows.Where(r => five.Contains(r[0])).ToList();
                var cand = new List<(string[] row, string why)>();
                foreach (var r in rows)
                {
                    if (five.Contains(r[0]) || r[2] == "-1") continue;
                    var c = new Vector2(float.Parse(r[3], inv), float.Parse(r[4], inv));
                    var j = NearJ(c, 35f);
                    float rr = float.Parse(r[5], inv);
                    if (j != null && j.signal) cand.Add((r, "signalised j" + j.id));
                    else if (rr >= 23f && int.Parse(r[6]) >= 3) cand.Add((r, "wide (r " + r[5] + ")"));
                }
                var rng = new System.Random(1220);
                var drawn = cand.OrderBy(x => rng.Next()).Take(7).ToList();
                if (drawn.Count < 7)
                {
                    var rest = rows.Where(r => !five.Contains(r[0]) && r[2] != "-1" && drawn.All(d => d.row[0] != r[0])).OrderBy(x => rng.Next()).Take(7 - drawn.Count);
                    foreach (var r in rest) drawn.Add((r, "filler (seed 1220): not signalised, not wide"));
                }
                log.AppendLine($"places: the five + {drawn.Count} drawn with seed 1220 from {cand.Count} candidates (signalised or wide): " + string.Join(", ", drawn.Select(d => d.row[0] + " " + d.why)));
                places.AddRange(drawn.Select(d => d.row));

                HashSet<long> arrowKeysOff = null;
                // ---- the city counts, OFF then ON
                if (phases.Contains("city"))
                    foreach (bool on in new[] { false, true })
                    {
                        SetState(on);
                        var clock = System.Diagnostics.Stopwatch.StartNew();
                        int bars = 0, refused = 0, sigJ = 0, stopsBuilt = 0, tiles = 0, tris = 0;
                        foreach (var t in CitySignals.Tiles(map, trims))
                        {
                            var st = CitySignals.Build(map, trims, bld, null, null, t.x, t.y);
                            bars += st.stopBars; refused += st.refused; sigJ += st.signalJunctions; stopsBuilt += st.stops.Count; tiles++;
                            if (st.mesh != null) { tris += st.mesh.triangles.Length / 3; Object.DestroyImmediate(st.mesh); }
                            if (st.lamps != null) Object.DestroyImmediate(st.lamps);
                            if (st.halos != null) Object.DestroyImmediate(st.halos);
                        }
                        float ms = (float)clock.Elapsed.TotalMilliseconds;
                        var cws = CitySignals.Crosswalks(map, trims);
                        int cwJ = cws.Select(c => c.junction).Distinct().Count();
                        var ms2 = CityMeshes.MarkStats;
                        var D = CitySignals.Dot;
                        log.AppendLine(string.Format(inv, "CITY {0}: {1} junction tiles, {2} signalised junctions; stop bars {3} (STOP approaches with no sign: {4}, signs {5}); crosswalks {6} at {7} junctions (marks drawn {8}, two-line {9}); arrows: {10} arrow+ONLY groups, {11} pocket arrows, {12} left / {13} right; extension lines {14} at {15} junctions, {16} dashes, {17:0} m; fallbacks: no receiving arm {18}, off the pavement {19}; narrow (none needed) {20}, not the main street's through movement {24}; crosswalks laid as furniture paint on unmarked arms {25}; furniture triangles {21}; build {22:0} ms; marks {23:0} ms",
                            on ? "ON" : "OFF", tiles, sigJ, bars, refused, stopsBuilt, cws.Count, cwJ, ms2.crosswalks, D.twoLines, ms2.groups, ms2.pocketArrows, ms2.arrowsL, ms2.arrowsR,
                            D.extLines, D.extJunctions, D.extDashes, D.extM, D.extNoArm, D.extOffPave, D.extSkippedNarrow, tris, ms, ms2.buildMs, D.extNotMain, D.cwFurniture));
                        if (!on) arrowKeysOff = new HashSet<long>(CityMeshes.MarkStats.f2TurnKept);
                        else if (arrowKeysOff != null)
                        {
                            var lostK = arrowKeysOff.Where(q => !CityMeshes.MarkStats.f2TurnKept.Contains(q)).ToList();
                            log.AppendLine($"  approaches with a turn arrow OFF {arrowKeysOff.Count}, ON {CityMeshes.MarkStats.f2TurnKept.Count}; OFF approaches that lost every arrow ON: {lostK.Count}" + (lostK.Count > 0 ? " (e.g. " + string.Join(", ", lostK.Take(8).Select(q => "e" + (q >> 1) + (((q & 1) != 0) ? "->b" : "->a"))) + ")" : ""));
                        }
                        log.AppendLine(string.Format(inv, "  {0}: arrows kept alone behind a new crosswalk {1}, arrows lost {2}; lane lines made solid into their bar {3} ({4:0} m); 6 ft crosswalks on short arms {5}",
                            on ? "ON" : "OFF", CityMeshes.DotArrowsAlone, CityMeshes.DotArrowsLost, CityMeshes.DotLaneBarLines, CityMeshes.DotLaneBarM, D.narrowCrosswalks));
                        if (on)
                        {
                            File.WriteAllLines(Path.Combine(dir, "dot_ext_log.txt"), CitySignals.DotLog);
                            // one signalised junction that took extension lines (an offset or skew), shot as a place
                            if (CitySignals.DotExtSeen.Count > 0)
                            {
                                var xs = CitySignals.DotExtSeen.OrderBy(q => Vector2.Distance(q.c, map.uptown)).First();
                                places.Add(new[] { "ext_j" + xs.id, "extension lines", "-1", xs.c.x.ToString("0.0", inv), xs.c.y.ToString("0.0", inv), "23.2", "4" });
                                log.AppendLine($"  the extension-line place: j{xs.id} at ({xs.c.x:0},{xs.c.y:0}), the nearest of {CitySignals.DotExtSeen.Count} to uptown");
                            }
                        }
                        if (!on)
                        {
                            // the control list: where what the game stands differs from the map's control flags
                            var ct = new StringBuilder("junction\tx\tz\tnames\tgame\tmap_flags\trule\n");
                            int nMis = 0;
                            foreach (var j in CitySignals.All(map, trims))
                            {
                                int fl = 0; foreach (int n in j.nodes) if (map.nodeControl != null && n < map.nodeControl.Length) fl |= map.nodeControl[n];
                                bool stops = j.approaches.Any(q => q.ctl == 2);
                                string game = j.signal ? "signal" : j.allWay ? "all-way STOP" : stops ? "STOP" : "yield";
                                bool mapSig = (fl & 4) != 0, mapStop = (fl & 2) != 0;
                                bool mis = j.signal ? !mapSig : stops ? !mapStop : false;
                                if (!mis) continue;
                                nMis++;
                                string rule = j.signal ? (j.warrant ? "MUTCD signal warrant (CitySignals.Control), OSM silent" : "an OSM traffic_signals tag on an approach, walked to this junction (Signals2)")
                                                       : (j.warrant ? (j.allWay ? "warrant: all-way STOP (CitySignals.Control)" : "warrant: two-way STOP on the minor road (CitySignals.Control)") : "an OSM stop tag on an approach, walked to this junction");
                                var names = string.Join(" / ", j.approaches.Select(q => map.edges[q.edge].name).Where(q => !string.IsNullOrEmpty(q)).Distinct());
                                ct.Append(string.Format(inv, "j{0}\t{1:0.0}\t{2:0.0}\t{3}\t{4}\t{5}\t{6}\n", j.id, j.centre.x, j.centre.y, names, game, fl == 0 ? "none" : ((fl & 4) != 0 ? "signal " : "") + ((fl & 2) != 0 ? "stop " : "") + ((fl & 1) != 0 ? "yield" : ""), rule));
                            }
                            // map signals the game stands no signal at
                            var inSig = new HashSet<int>(); foreach (var j in CitySignals.All(map, trims)) if (j.signal) foreach (int n in j.nodes) inSig.Add(n);
                            int nNo = 0;
                            if (map.nodeControl != null)
                                for (int n = 0; n < map.nodeControl.Length && n < map.nodes.Length; n++)
                                    if ((map.nodeControl[n] & 4) != 0 && !inSig.Contains(n))
                                    {
                                        nNo++;
                                        var names = string.Join(" / ", map.nodeEdges[n].Select(ei => map.edges[ei].name).Where(q => !string.IsNullOrEmpty(q)).Distinct());
                                        ct.Append(string.Format(inv, "n{0}\t{1:0.0}\t{2:0.0}\t{3}\tno signal\tsignal\tthe signal cluster was refused (CitySignals Sig2Refused: arms / approaches / no crossing)\n", n, map.nodes[n].x, map.nodes[n].y, names));
                                    }
                            ct.Append("# photo-known: n19689 (Remount Rd x Greenland Ave): map STOP, the game stands 4 STOP signs and bars; the road has no paint (truth DOT_LIST). n18230 (Anson St x Hartford Ave): map none, the game stands a warrant all-way STOP; the road has 4 short bars.\n");
                            File.WriteAllText(Path.Combine(dir, "CONTROL_MISMATCH.tsv"), ct.ToString());
                            log.AppendLine($"  control list: {nMis} junctions whose game control differs from the map flags, {nNo} map signal nodes with no game signal (CONTROL_MISMATCH.tsv)");
                        }
                    }

                // ---- the places: diag + frames
                if (phases.Contains("places"))
                {
                    Noon();
                    var eyes = new Dictionary<string, (Vector3 eye, Vector3 look)>();
                    var tsv = new StringBuilder("id\tkind\tx\tz\tr\tstate\tjunction\tsignal\twarrant\tapproaches\tcrosswalks\texplain\n");
                    foreach (bool on in new[] { false, true })
                    {
                        SetState(on);
                        var js = CitySignals.All(map, trims);
                        var cws = CitySignals.Crosswalks(map, trims);
                        foreach (var r in places)
                        {
                            string id = r[0]; var c = new Vector2(float.Parse(r[3], inv), float.Parse(r[4], inv)); float rr = float.Parse(r[5], inv);
                            CitySignals.Junction j = null; float bd = 40f;
                            foreach (var q in js) { float d = Vector2.Distance(q.centre, c); if (d < bd) { bd = d; j = q; } }
                            var dsb = new StringBuilder();
                            int ncw = 0;
                            if (j != null)
                            {
                                foreach (var a in j.approaches)
                                {
                                    var e = map.edges[a.edge];
                                    dsb.Append(string.Format(inv, "e{0} '{1}' cls {2}{3} {4}{5} lanesIn {6} in {7:0.0}..{8:0.0} sStop {9:0.0} ctl {10} at ({11:0.0},{12:0.0}) u ({13:0.00},{14:0.00}); ",
                                        a.edge, e.name, e.cls, e.link ? "L" : "", e.oneway ? "1way" : "2way", CityMeshes.WalkEdge(map, e) ? " walk" : "", a.lanesIn, a.inL, a.inR, a.sStop, a.ctl, a.at.x, a.at.y, a.u.x, a.u.y));
                                }
                                ncw = cws.Count(q => q.junction == j.id);
                            }
                            tsv.Append($"{id}\t{r[1]}\t{r[3]}\t{r[4]}\t{r[5]}\t{(on ? "ON" : "OFF")}\t{(j != null ? "j" + j.id : "-")}\t{(j != null && j.signal ? 1 : 0)}\t{(j != null && j.warrant ? 1 : 0)}\t{dsb}\t{ncw}\t{(j != null && on ? CitySignals.DotExplain(map, trims, j) : "")}\n");
                            // the eyes, from the OFF state's busiest approach (the same frame both states)
                            if (!on)
                            {
                                Vector3 eye, look;
                                if (j != null && j.approaches.Count > 0)
                                {
                                    var a = j.approaches.OrderByDescending(q => q.lanesIn).ThenByDescending(q => map.edges[q.edge].cls).First();
                                    var p = a.at + a.Right * (0.5f * (a.inL + a.inR)) - a.u * 7f;
                                    eye = new Vector3(p.x, a.roadY + 1.25f, p.y);
                                    var l = a.at + a.u * 30f; look = new Vector3(l.x, a.roadY + 0.3f, l.y);
                                }
                                else { float ry = map.NearestRoadPoint(c, 60f, false, out int rei, out float rs, out _) ? map.edges[rei].YAt(rs) : 0f; eye = new Vector3(c.x, ry + 30f, c.y - 30f); look = new Vector3(c.x, ry, c.y); }
                                eyes[id] = (eye, look);
                            }
                            float hh = rr * 1.05f;
                            float gy = j != null ? j.roadY : (map.NearestRoadPoint(c, 60f, false, out int gei, out float gs, out _) ? map.edges[gei].YAt(gs) : 0f);
                            var top = new Vector3(c.x, gy + 12f, c.y);
                            world.EnsureRing(top, 1);
                            Shoot(dir, id + "_top_" + (on ? "ON" : "OFF"), top, Quaternion.LookRotation(Vector3.down, Vector3.forward), hh, 1280, 720);
                            var ey = eyes[id];
                            Shoot(dir, id + "_eye_" + (on ? "ON" : "OFF"), ey.eye, Quaternion.LookRotation(ey.look - ey.eye), 0f, 1280, 720);
                            // DOT-2: the driver's eye from every approach of n7842 (the OFF state's lines, both states)
                            if (id == "n7842" && j != null)
                            {
                                for (int ai = 0; ai < j.approaches.Count; ai++)
                                {
                                    string key = id + "_A" + ai;
                                    if (!on)
                                    {
                                        var a = j.approaches[ai];
                                        var p = a.at + a.Right * (0.5f * (a.inL + a.inR)) - a.u * 7f;
                                        var l = a.at + a.u * 30f;
                                        eyes[key] = (new Vector3(p.x, a.roadY + 1.25f, p.y), new Vector3(l.x, a.roadY + 0.3f, l.y));
                                    }
                                    if (!eyes.ContainsKey(key)) continue;
                                    var ek = eyes[key];
                                    world.EnsureRing(ek.eye, 1);
                                    Shoot(dir, key + "_eye_" + (on ? "ON" : "OFF"), ek.eye, Quaternion.LookRotation(ek.look - ek.eye), 0f, 1280, 720);
                                }
                            }
                            world.DropAll();
                        }
                    }
                    File.WriteAllText(Path.Combine(dir, "dot_places.tsv"), tsv.ToString());
                    log.AppendLine($"  place frames: median noses cut to concrete before a crosswalk {CitySignals.DotNoseCuts}, island sections held back off a crosswalk {CitySignals.DotIslandSectionsCut} (counted over every tile built for the frames, both states)");
                }
                log.AppendLine("DOT OK");
            }
            catch (System.Exception ex) { log.AppendLine("DOT FAILED " + ex); Debug.LogException(ex); code = 1; }
            finally { CityMeshes.DotMarksOn = was; CitySignals.DotReset(); CityMeshes.ResetMarks(); Object.DestroyImmediate(go); }
            File.WriteAllText(Path.Combine(dir, "dot_report.txt"), log.ToString());
            Debug.Log("[DOT]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}
