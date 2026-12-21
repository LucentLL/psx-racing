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
        /// DOT-3 (2026-12-21): controls from the map (PSX_CITY_MAPCTL) and lane-use arrows from turn:lanes
        /// (PSX_CITY_TURNLANES), OFF | ON (both flipped in this run; tiles built live: run with PSX_TILECACHE=0).
        ///   PSX_DOT3_DIR     the output folder
        ///   PSX_DOT3_PHASES  "city,places"
        ///   PSX_DOT3_PLACES  "id,x,z,r;..." (default the three DOT crossings); "+new3" adds three junctions that gain a signal
        /// Writes dot3_report.txt, dot3_new_signals.tsv, dot3_places.tsv, &lt;id&gt;_top_OFF/ON.png and &lt;id&gt;_A&lt;k&gt;_eye_OFF/ON.png
        /// (every approach of the ON junction, 24 m back from its stop line, driver's eye height).
        /// </summary>
        public static bool Dot3NoExit;
        public static void RunDot3()
        {
            int code = 0; var inv = CultureInfo.InvariantCulture; var log = new StringBuilder();
            string dir = System.Environment.GetEnvironmentVariable("PSX_DOT3_DIR") ?? "dot3";
            string phases = System.Environment.GetEnvironmentVariable("PSX_DOT3_PHASES") ?? "city,places";
            string placeSpec = System.Environment.GetEnvironmentVariable("PSX_DOT3_PLACES") ?? "n7842,-2449.7,3250.1,30;n16227,-3297.6,4091.7,30;n7519,-2407.6,4842.7,30;+new3;+guide";
            Directory.CreateDirectory(dir);
            var go = new GameObject("~cityDot3");
            bool wasC = CitySignals.MapCtlOn, wasT = CityMeshes.TurnLanesOn, wasG = CitySignals.TurnGuideOn, wasN = CityMeshes.DotNoseOn;
            try
            {
                var map = CityMap.Get(); PSXRacingBuilder.EnsureCityTextures();
                var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll();
                var trims = world.NodeTrims; var bld = world.Buildings;
                log.AppendLine($"DOT-3 {System.DateTime.Now:yyyy-MM-dd HH:mm}; DOTMARKS {(CityMeshes.DotMarksOn ? "on" : "off")}, SURVEYWALKS {(CityMeshes.SurveyWalksOn ? "on" : "off")}");

                void SetState(bool on)
                {
                    CitySignals.MapCtlOn = on; CityMeshes.TurnLanesOn = on; CitySignals.TurnGuideOn = on; CityMeshes.DotNoseOn = on;
                    CitySignals.DotReset(); CityMeshes.ResetMarks();
                    CitySignals.All(map, trims); CityMeshes.EnsureMarks(map, trims);
                }
                string Key(CitySignals.Junction j) => string.Join(",", j.nodes.OrderBy(n => n));
                string Ctl(CitySignals.Junction j) => j.signal ? (j.warrant ? "signal (warrant)" : "signal") : j.allWay ? "all-way STOP" : j.approaches.Any(a => a.ctl == 2) ? "STOP" : "yield";
                string Names(CitySignals.Junction j) => string.Join(" / ", j.approaches.Select(a => map.edges[a.edge].name).Where(s => !string.IsNullOrEmpty(s)).Distinct());

                Dictionary<long, int> arrowsOff = new Dictionary<long, int>(); var newSig = new List<(CitySignals.Junction j, string kind)>(); var guideAt = new List<Vector2>();
                // ---- the city, OFF then ON
                if (phases.Contains("city") || placeSpec.Contains("+new3") || placeSpec.Contains("+guide"))
                {
                    var byNodeOff = new Dictionary<int, string>();
                    var sigKeysOff = new HashSet<string>();
                    foreach (bool on in new[] { false, true })
                    {
                        SetState(on);
                        var js = CitySignals.All(map, trims);
                        int sigs = js.Count(j => j.signal), sigApp = js.Where(j => j.signal).Sum(j => j.approaches.Count);
                        log.AppendLine(string.Format(inv, "CITY {0}: {1} signalised junctions ({2} approaches), {3} STOP / yield junctions", on ? "ON" : "OFF", sigs, sigApp, js.Count - sigs));
                        log.AppendLine("  " + CitySignals.Signals2Report());
                        if (on) log.AppendLine("  " + CitySignals.MapCtlReport());
                        if (on) { CitySignals.TurnGuideCount(map, trims); log.AppendLine("  " + CitySignals.TurnGuideReport()); File.WriteAllLines(Path.Combine(dir, "dot3_guides.txt"), CitySignals.TurnGuideLog); foreach (var gl in CitySignals.TurnGuideLog) if (gl.StartsWith("guide: j")) { var m = System.Text.RegularExpressions.Regex.Match(gl, @"\((-?\d+),(-?\d+)\)"); if (m.Success) guideAt.Add(new Vector2(float.Parse(m.Groups[1].Value, inv), float.Parse(m.Groups[2].Value, inv))); } }
                        if (on) { log.AppendLine("  " + CityMeshes.TurnLanesReport()); foreach (var l in CitySignals.MapCtlLog.Take(60)) log.AppendLine("    refused mid-block: " + l); }
                        var ms = CityMeshes.MarkStats;
                        log.AppendLine(string.Format(inv, "  marks: {0} arrow groups ({1} left / {2} right-or-through), {3} turn-only lines solid", ms.groups, ms.arrowsL, ms.arrowsR, ms.lsLines));
                        // map signal nodes with no game signal
                        var inSig = new HashSet<int>(); foreach (var j in js) if (j.signal) foreach (int n in j.nodes) inSig.Add(n);
                        int mapSig = 0, none = 0, nearSig = 0;
                        if (map.nodeControl != null)
                            for (int n = 0; n < map.nodeControl.Length && n < map.nodes.Length; n++)
                            {
                                if ((map.nodeControl[n] & 4) == 0) continue;
                                mapSig++;
                                if (inSig.Contains(n)) continue;
                                bool near = js.Any(j => j.signal && Vector2.Distance(j.centre, map.nodes[n]) < 50f);
                                if (near) nearSig++; else none++;
                            }
                        log.AppendLine($"  map signal nodes {mapSig}: in a game signal {mapSig - none - nearSig}, beside one (within 50 m: walked to it) {nearSig}, NO game signal within 50 m {none}");
                        if (!on)
                        {
                            foreach (var j in js) { sigKeysOff.Add(Key(j) + "|" + Ctl(j)); foreach (int n in j.nodes) byNodeOff[n] = Ctl(j); }
                            arrowsOff = new Dictionary<long, int>(CityMeshes.MarkStats.arrowsPerApp);
                        }
                        else
                        {
                            // (round 2) the arrow census: every approach's turn and lane-use arrows OFF | ON; a loss is listed
                            var aOn = CityMeshes.MarkStats.arrowsPerApp; int fewer = 0, more = 0, same = 0, totOff = 0, totOn = 0;
                            var lost = new StringBuilder("approach\tedge\tname\toff\ton\n");
                            foreach (var kv in arrowsOff) totOff += kv.Value;
                            foreach (var kv in aOn) totOn += kv.Value;
                            var keysA = new HashSet<long>(arrowsOff.Keys); keysA.UnionWith(aOn.Keys);
                            foreach (long k in keysA)
                            {
                                arrowsOff.TryGetValue(k, out int a0); aOn.TryGetValue(k, out int a1);
                                if (a1 < a0) { fewer++; var le = map.edges[(int)(k >> 1)]; lost.Append($"e{k >> 1}{((k & 1) != 0 ? "->b" : "->a")}\t{k >> 1}\t{le.name}\t{a0}\t{a1}\n"); }
                                else if (a1 > a0) more++; else same++;
                            }
                            File.WriteAllText(Path.Combine(dir, "dot3_arrows_lost.tsv"), lost.ToString());
                            log.AppendLine($"  arrow census per approach: OFF {totOff} arrows on {arrowsOff.Count} approaches, ON {totOn} on {aOn.Count}; approaches with MORE arrows {more}, the same {same}, FEWER {fewer} (dot3_arrows_lost.tsv)");
                            // the map signals still without one, and why
                            var un = new StringBuilder("node\tx\tz\tdegree\tarms\tnearest game signal m\n");
                            int nUn = 0;
                            if (map.nodeControl != null)
                                for (int n = 0; n < map.nodeControl.Length && n < map.nodes.Length; n++)
                                {
                                    if ((map.nodeControl[n] & 4) == 0) continue;
                                    float dn = float.MaxValue; foreach (var j in js) if (j.signal) dn = Mathf.Min(dn, Vector2.Distance(j.centre, map.nodes[n]));
                                    if (dn < 50f) continue;
                                    nUn++;
                                    var arms = string.Join(", ", map.nodeEdges[n].Select(ei => { var x = map.edges[ei]; return $"e{ei} '{x.name}' cls {x.cls}{(x.link ? " ramp" : "")}{(x.bridge ? " bridge" : "")}{(x.tunnel ? " tunnel" : "")}{(x.roundabout ? " roundabout" : "")}{(x.oneway ? " 1way" : "")} {x.length:0} m"; }));
                                    un.Append(string.Format(CultureInfo.InvariantCulture, "n{0}\t{1:0.0}\t{2:0.0}\t{3}\t{4}\t{5:0}\n", n, map.nodes[n].x, map.nodes[n].y, map.nodeEdges[n].Count, arms, dn));
                                }
                            File.WriteAllText(Path.Combine(dir, "dot3_unbuilt.tsv"), un.ToString());
                            log.AppendLine($"  map signal nodes still with no game signal within 50 m: {nUn} (dot3_unbuilt.tsv); mid-block refusals: " + string.Join(" | ", CitySignals.MapCtlLog.Take(20)));
                            var tsv = new StringBuilder("junction\tx\tz\tnames\twas\tnow\tkind\tapproaches\tnodes\tcrosswalks\tnearest game lot entrance m\n"); var cwsOn = CitySignals.Crosswalks(map, trims);
                            var kinds = new SortedDictionary<string, int>();
                            foreach (var j in js)
                            {
                                if (sigKeysOff.Contains(Key(j) + "|" + Ctl(j))) continue;
                                string was = "nothing";
                                foreach (int n in j.nodes) if (byNodeOff.TryGetValue(n, out var w)) { was = w; break; }
                                bool mid = j.nodes.Any(n => CitySignals.IsMidSignalNode(n));
                                string kind = j.signal ? (mid ? "mid-block signal (the side street is not in the game)" : "signal: an untagged map signal 20-45 m out walked to it") : "other";
                                string k2 = was + " -> " + Ctl(j) + (j.signal ? (mid ? " (mid-block)" : " (walked)") : "");
                                kinds[k2] = kinds.TryGetValue(k2, out int c) ? c + 1 : 1;
                                if (j.signal) newSig.Add((j, mid ? "mid" : "walked"));
                                CityMeshes.LotEntranceNear(map, j.centre, out float led); tsv.Append(string.Format(inv, "j{0}\t{1:0.0}\t{2:0.0}\t{3}\t{4}\t{5}\t{6}\t{7}\t{8}\t{9}\t{10:0}\n", j.id, j.centre.x, j.centre.y, Names(j), was, Ctl(j), kind, j.approaches.Count, string.Join(" ", j.nodes.Select(n => "n" + n)), cwsOn.Count(c => c.junction == j.id), led));
                            }
                            File.WriteAllText(Path.Combine(dir, "dot3_new_signals.tsv"), tsv.ToString());
                            log.AppendLine("  what changes, by kind (junctions whose control or node set differs from OFF):");
                            foreach (var kv in kinds) log.AppendLine($"    {kv.Value,5}  {kv.Key}");
                        }
                    }
                }

                // ---- the places
                var places = new List<(string id, Vector2 c, float r)>();
                foreach (var p in placeSpec.Split(';'))
                {
                    if (p == "+new3")
                    {
                        // three junctions that gain a signal, nearest uptown: two mid-block, one walked (or what there is)
                        var pick = newSig.Where(q => q.kind == "mid").OrderBy(q => Vector2.Distance(q.j.centre, map.uptown)).Take(2)
                                   .Concat(newSig.Where(q => q.kind == "walked").OrderBy(q => Vector2.Distance(q.j.centre, map.uptown)).Take(1)).ToList();
                        if (pick.Count < 3) pick.AddRange(newSig.Where(q => !pick.Contains(q)).OrderBy(q => Vector2.Distance(q.j.centre, map.uptown)).Take(3 - pick.Count));
                        foreach (var q in pick) places.Add(("new_j" + q.j.id + "_" + q.kind, q.j.centre, 30f));
                        continue;
                    }
                    if (p == "+guide") { if (guideAt.Count > 0) { var g = guideAt.OrderBy(q => Vector2.Distance(q, map.uptown)).First(); places.Add(("guide_" + g.x.ToString("0", inv) + "_" + g.y.ToString("0", inv), g, 30f)); } continue; }
                    var f = p.Split(','); if (f.Length < 4) continue;
                    places.Add((f[0], new Vector2(float.Parse(f[1], inv), float.Parse(f[2], inv)), float.Parse(f[3], inv)));
                }
                // the median tool trace (PSX_DOT3_TRACE = "edge,edge"): why each section of these edges has an island or not
                var trace = new List<string>();
                string trEdges = System.Environment.GetEnvironmentVariable("PSX_DOT3_TRACE");
                if (!string.IsNullOrEmpty(trEdges))
                {
                    CityMeshes.CurbMedianTraceEdges = new HashSet<int>(trEdges.Split(',').Select(q => int.Parse(q)));
                    CityMeshes.CurbMedianTrace = (ei, s, why) => { if (trace.Count < 4000) trace.Add($"{(CityMeshes.DotNoseOn ? "ON" : "OFF")} e{ei} s {s:0.0}: {why}"); };
                    foreach (int ei in CityMeshes.CurbMedianTraceEdges)
                    {
                        var e = map.edges[ei];
                        foreach (bool on in new[] { false, true })
                        {
                            SetState(on);
                            trace.Add($"{(on ? "ON" : "OFF")} e{ei} '{e.name}' a n{e.a} b n{e.b} len {e.length:0.0} trims {trims.atA[ei]:0.0}/{trims.atB[ei]:0.0}; island back at a {CityMeshes.DotIslandBackForTools(map, trims, e, e.a):0.00}, at b {CityMeshes.DotIslandBackForTools(map, trims, e, e.b):0.00}; control a {CitySignals.ControlAt(map, trims, e.a, ei, ei, out _)}, b {CitySignals.ControlAt(map, trims, e.b, ei, ei, out _)}; crosswalk reach a {CitySignals.DotCrosswalkReach(e, e.a):0.00}, b {CitySignals.DotCrosswalkReach(e, e.b):0.00}");
                        }
                    }
                }
                CityMeshes.DotPaveQuads = 0; CityMeshes.DotIslandEndsHeld = 0; CitySignals.SLT = default;
                if (phases.Contains("places") && places.Count > 0)
                {
                    Noon();
                    var eyes = new Dictionary<string, (Vector3 eye, Vector3 look)>();
                    var ptsv = new StringBuilder("id\tstate\tjunction\tcontrol\tapproach\tedge\tname\tlanesIn\tturn:lanes\tarrows\n");
                    // the eyes from the ON state's approaches (a new signal has none OFF)
                    SetState(true);
                    var jsOn = CitySignals.All(map, trims);
                    foreach (var pl in places)
                    {
                        CitySignals.Junction j = null; float bd = 45f;
                        foreach (var q in jsOn) { float d = Vector2.Distance(q.centre, pl.c); if (d < bd) { bd = d; j = q; } }
                        if (j == null) continue;
                        for (int ai = 0; ai < j.approaches.Count; ai++)
                        {
                            var a = j.approaches[ai];
                            // 24 m back along the approach's own edge (or as far as it goes), at the road's height THERE
                            var ae = map.edges[a.edge]; bool toB = ae.b == a.node;
                            float se = toB ? Mathf.Max(0.5f, a.sStop - 24f) : Mathf.Min(ae.length - 0.5f, a.sStop + 24f);
                            var tg = ae.TangentAt(se); if (!toB) tg = -tg;
                            var rr = new Vector2(tg.y, -tg.x);
                            var p = ae.PointAt(se) + rr * (0.5f * (a.inL + a.inR));
                            var l = a.at + a.u * 25f;
                            eyes[pl.id + "_A" + ai] = (new Vector3(p.x, ae.YAt(se) + 1.15f, p.y), new Vector3(l.x, a.roadY + 0.4f, l.y));
                        }
                    }
                    foreach (bool on in new[] { false, true })
                    {
                        SetState(on);
                        var js = CitySignals.All(map, trims);
                        foreach (var pl in places)
                        {
                            CitySignals.Junction j = null; float bd = 45f;
                            foreach (var q in js) { float d = Vector2.Distance(q.centre, pl.c); if (d < bd) { bd = d; j = q; } }
                            if (j != null)
                                for (int ai = 0; ai < j.approaches.Count; ai++)
                                {
                                    var a = j.approaches[ai]; var e = map.edges[a.edge]; bool fwd = e.b == a.node;
                                    var tl = CityMeshes.TurnLanesOn ? CityMeshes.TurnLanesOf(e, fwd) : null;
                                    int glyphs = CityMeshes.MarksOf(a.edge)?.Count(m => m.style == CityMeshes.MkGlyph && m.what != null && (m.what.Contains("turn") || m.what.Contains("lane-use"))) ?? 0;
                                    ptsv.Append($"{pl.id}\t{(on ? "ON" : "OFF")}\tj{j.id}\t{Ctl(j)}\tA{ai}\te{a.edge}\t{e.name}\t{a.lanesIn}\t{(tl == null ? "-" : string.Join("|", tl.Select(b => b.ToString())))}\t{glyphs}\n");
                                }
                            float gy = j != null ? j.roadY : (map.NearestRoadPoint(pl.c, 60f, false, out int gei, out float gs, out _) ? map.edges[gei].YAt(gs) : 0f);
                            var top = new Vector3(pl.c.x, gy + 12f, pl.c.y);
                            world.EnsureRing(top, 1);
                            Shoot(dir, pl.id + "_top_" + (on ? "ON" : "OFF"), top, Quaternion.LookRotation(Vector3.down, Vector3.forward), pl.r * 1.05f, 1280, 720);
                            foreach (var kv in eyes)
                            {
                                if (!kv.Key.StartsWith(pl.id + "_A")) continue;
                                world.EnsureRing(kv.Value.eye, 1);
                                Shoot(dir, kv.Key + "_eye_" + (on ? "ON" : "OFF"), kv.Value.eye, Quaternion.LookRotation(kv.Value.look - kv.Value.eye), 0f, 1280, 720);
                            }
                            world.DropAll();
                        }
                    }
                    File.WriteAllText(Path.Combine(dir, "dot3_places.tsv"), ptsv.ToString());
                    log.AppendLine($"  nose sheets paved to the bar over the place frames (both states' tiles; ON only): {CityMeshes.DotNoseSheets} sheets, {CityMeshes.DotNoseTris} station triangles");
                    log.AppendLine("places: " + string.Join(", ", places.Select(p => $"{p.id} ({p.c.x:0},{p.c.y:0})")));
                }
                if (trace.Count > 0) File.WriteAllLines(Path.Combine(dir, "dot3_trace.txt"), trace);
                CityMeshes.CurbMedianTrace = null; CityMeshes.CurbMedianTraceEdges = null;
                log.AppendLine($"  unmarked signal approaches given lane lines (place frames, both states): {CitySignals.SLT.approaches} approaches, {CitySignals.SLT.lines} lines, {CitySignals.SLT.arrows} arrows; skipped marked {CitySignals.SLT.skippedMarked}, short {CitySignals.SLT.skippedShort}");
                log.AppendLine($"  median: island ends held behind a bar {CityMeshes.DotIslandEndsHeld}, gap quads paved {CityMeshes.DotPaveQuads} (place frames, both states)");
                log.AppendLine("DOT3 OK");
            }
            catch (System.Exception ex) { log.AppendLine("DOT3 FAILED " + ex); Debug.LogException(ex); code = 1; }
            finally { CitySignals.MapCtlOn = wasC; CityMeshes.TurnLanesOn = wasT; CitySignals.TurnGuideOn = wasG; CityMeshes.DotNoseOn = wasN; CitySignals.DotReset(); CityMeshes.ResetMarks(); Object.DestroyImmediate(go); }
            File.WriteAllText(Path.Combine(dir, "dot3_report.txt"), log.ToString());
            Debug.Log("[DOT3]\n" + log);
            if (Application.isBatchMode && !Dot3NoExit) EditorApplication.Exit(code);
        }
    }
}
