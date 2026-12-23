using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using PSXRacing.City;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// LANES-1 (12-21): PSX_CITY_SURVEYLANES proof, one switch state per run (the lane plan is read at parse). Batch:
    ///   Unity -batchmode -executeMethod PSXRacing.EditorTools.CityRefSpots.RunSurveyLaneShots
    ///   PSX_LN_DIR=out dir, PSX_LN_TAG=off|on, PSX_LN_PLACES=tsv (id x z r [eyeBack]), PSX_LN_WALKS=county_walks.bytes
    ///   (editor only: its 10 m sample grid, so the dump lines up with tools/city/lanes_census.py).
    /// Writes per place a plan view from above (orthographic r*1.05, north up) and a driver's eye in the right-hand lane
    /// 25 m back on the nearest road, both at noon; the line model's pavement extents of EVERY edge at every survey
    /// sample ("PLXT" v1: per edge u16 n, then n x f32 eMinus, ePlus) for the census; and a report of each place's edge:
    /// profile, lanes, extents, lane centre and painted lines.
    /// </summary>
    public static partial class CityRefSpots
    {
        public static void RunSurveyLaneShots()
        {
            if (FcEnv("PSX_FC_WHY") == "1") { CityMeshes.groupWhy = new List<(int edge, bool fwd, float s, string why, float a, float b)>(); CityMeshes.ZoneRejectAll = new List<(int edge, int node, string why)>(); }   // (before the city is read: its marks are laid then)
            int code = 0; var inv = CultureInfo.InvariantCulture; var log = new StringBuilder();
            string dir = Environment.GetEnvironmentVariable("PSX_LN_DIR") ?? "ln", tag = Environment.GetEnvironmentVariable("PSX_LN_TAG") ?? "run";
            string places = Environment.GetEnvironmentVariable("PSX_LN_PLACES"), walks = Environment.GetEnvironmentVariable("PSX_LN_WALKS");
            Directory.CreateDirectory(dir);
            var go = new GameObject("~cityLN");
            try
            {
                var map = CityMap.Get(); PSXRacingBuilder.EnsureCityTextures();
                var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll();
                log.AppendLine($"SURVEYLANES {(CityMeshes.SurveyLanesOn ? "ON" : "OFF")}: dropped {CityMeshes.SlDropped} (left {CityMeshes.SlSkipped}), shifted {CityMeshes.SlShifted}, sides {CityMeshes.SlSides}, floored m {CityMeshes.SlFloored}, feed {CityMeshes.SlMs:0} ms");
                Noon();
                int picW = int.TryParse(Environment.GetEnvironmentVariable("PSX_LN_W"), out int pw) ? pw : 1280, picH = picW * 9 / 16;
                var lines = new List<LineModel.LineAt>();
                if (!string.IsNullOrEmpty(places) && File.Exists(places))
                    foreach (var ln in File.ReadAllLines(places))
                    {
                        var q = ln.Split('\t'); if (q.Length < 4 || q[0] == "id") continue;
                        var p = new Vector2(float.Parse(q[1], inv), float.Parse(q[2], inv)); float r = float.Parse(q[3], inv);
                        float backM = q.Length > 4 ? float.Parse(q[4], inv) : 25f;
                        if (!map.NearestRoadPoint(p, 60f, true, out int ei, out float s, out _)) { log.AppendLine(q[0] + ": no road"); continue; }
                        var e = map.edges[ei]; float y = e.YAt(s);
                        world.EnsureRing(new Vector3(p.x, 0f, p.y), 1);
                        Shoot(dir, q[0] + "_" + tag + "_top", new Vector3(p.x, y + 150f, p.y), Quaternion.Euler(90f, 0f, 0f), r * 1.05f, picW, picH);
                        // the driver's eye: backM before the place along the edge, in the right-hand lane, looking along the road
                        float dirS = backM >= 0f ? 1f : -1f; float sb = Mathf.Clamp(s - dirS * Mathf.Abs(backM), 0.5f, e.length - 0.5f);
                        var tan = e.TangentAt(sb) * dirS; var right = new Vector2(tan.y, -tan.x);
                        var lp = LineModel.LanePoint(e, sb) + (e.oneway ? Vector2.zero : right * (RoadProfiles.LaneM * 0.5f));
                        var eye = new Vector3(lp.x, e.YAt(sb) + 1.15f, lp.y);
                        var aimP = e.PointAt(Mathf.Clamp(sb + dirS * 60f, 0f, e.length)); var look = new Vector3(aimP.x, e.YAt(Mathf.Clamp(sb + dirS * 60f, 0f, e.length)) + 0.6f, aimP.y);
                        Shoot(dir, q[0] + "_" + tag + "_eye", eye, Quaternion.LookRotation(look - eye), 0f, picW, picH);
                        world.DropAll();
                        LineModel.Extents(e, s, out float eM, out float eP);
                        LineModel.LinesAt(e, s, lines);
                        var ls = new StringBuilder(); foreach (var la in lines) ls.Append(la.lat.ToString("0.00", inv)).Append(' ');
                        log.AppendLine(string.Format(inv, "{0}\te{1} '{2}' {3} lanes {4} ({5}+{6} c{7}) s {8:0.0}/{9:0}: left {10:0.00} right {11:0.00} (width {12:0.00}), lane centre {13:+0.00;-0.00}, shift {14:+0.00;-0.00}; lines {15}",
                            q[0], ei, e.name, RoadProfiles.All[e.profile].key, e.lanes, e.lsNF, e.lsNB, e.lsCentre, s, e.length, eP, eM, eP + eM, LineModel.LaneCentre(e, s), LineModel.ShiftAt(e, s), ls));
                    }
                // (LANES-3) PSX_LN_JOINTS "eA,eB,node;...": both edges' extents at the shared node, and every ease there
                foreach (var jt in (Environment.GetEnvironmentVariable("PSX_LN_JOINTS") ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var q = jt.Split(','); int nd = int.Parse(q[2], inv);
                    for (int k = 0; k < 2; k++)
                    {
                        var e = map.edges[int.Parse(q[k], inv)]; float s = e.a == nd ? 0f : e.length;
                        LineModel.Extents(e, s, out float eM, out float eP); LineModel.ExtentsBefore(e, s, out float lM, out float lP);
                        var sb2 = new StringBuilder();
                        if (e.lmEase != null) foreach (var z in e.lmEase)
                            {
                                float d = z.d0 + (z.fromA ? s : e.length - s);
                                string kind = z.shift ? "shift" : z.measure ? "measure" : z.aux ? "aux" : z.widen ? "widen" : z.relay ? "relay" : z.centreOnly ? "centre" : "taper";
                                sb2.Append(string.Format(inv, " [{0} side {1} tag {2} dw {3:0.00} len {4:0.0} d {5:0.0} prof {6}]", kind, z.side, z.tag, z.dw, z.len, d, z.prof != null ? z.prof.Length.ToString() : "-"));
                            }
                        log.AppendLine(string.Format(inv, "JOINT n{0} e{1} ({2} {3}, s {4:0.0}/{5:0.0}): pave L {6:0.00} R {7:0.00}; lanes frame L {8:0.00} R {9:0.00}; shift {10:+0.00;-0.00}; eases{11}",
                            nd, e.index, RoadProfiles.All[e.profile].key, e.a == nd ? "A" : "B", s, e.length, eP, eM, lP, lM, LineModel.ShiftAt(e, s), sb2));
                    }
                }
                // (LANES-4) every junction's state: fan / mitre, cluster, trims, through lines
                {
                    var tr = CityWorld.TrimsFor(map); var st = new StringBuilder("node\tkind\tcluster\tthrough\tarms\n");
                    for (int n = 0; n < map.nodes.Length; n++) if (map.nodeEdges[n].Count >= 2) st.Append(CityMeshes.SlNodeState(map, tr, n)).Append('\n');
                    File.WriteAllText(Path.Combine(dir, "nodes_" + tag + ".tsv"), st.ToString());
                }
                // the extents dump on the survey's sample grid
                if (!string.IsNullOrEmpty(walks) && File.Exists(walks))
                {
                    var b = File.ReadAllBytes(walks);
                    using (var rd = new BinaryReader(new MemoryStream(b)))
                    using (var wr = new BinaryWriter(File.Create(Path.Combine(dir, "extents_" + tag + ".bin"))))
                    {
                        if (new string(rd.ReadChars(4)) != "PCWK" || rd.ReadInt32() != 1) throw new Exception("not PCWK v1");
                        int ne = rd.ReadInt32();
                        if (ne != map.edges.Length) throw new Exception($"walks {ne} edges, map {map.edges.Length}");
                        wr.Write("PLXT".ToCharArray()); wr.Write(1); wr.Write(ne);
                        for (int i = 0; i < ne; i++)
                        {
                            int n = rd.ReadUInt16(); float s0 = rd.ReadSingle(), st = rd.ReadSingle();
                            rd.BaseStream.Position += n * 13;
                            var e = map.edges[i];
                            wr.Write((ushort)n);
                            for (int k = 0; k < n; k++)
                            {
                                float s = Mathf.Clamp(s0 + k * st, 0f, e.length);
                                LineModel.Extents(e, s, out float eM, out float eP);
                                wr.Write(eM); wr.Write(eP);
                            }
                        }
                    }
                    log.AppendLine("extents dumped: extents_" + tag + ".bin");
                }
            }
            catch (Exception ex) { log.AppendLine("FAILED " + ex); code = 1; }
            finally { UnityEngine.Object.DestroyImmediate(go); }
            File.WriteAllText(Path.Combine(dir, "ln_report_" + tag + ".txt"), log.ToString());
            Debug.Log("[SurveyLanes probe]\n" + log);
            // (LANES-4) PSX_LN_CHAIN "fc,lg": the fault census and the line gate in the same editor (one start-up, not three; the
            // line gate exits the editor itself, so it is last)
            string chain = Environment.GetEnvironmentVariable("PSX_LN_CHAIN") ?? "";
            if (chain.Contains("fc")) { try { code |= FcCensusOnce(null); } catch (Exception ex) { Debug.LogException(ex); code = 1; } }
            if (chain.Contains("lg")) { CityAudit.RunLineGate(); return; }
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }
    }
}
