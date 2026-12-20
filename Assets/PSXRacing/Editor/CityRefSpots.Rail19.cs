using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    public static partial class CityRefSpots
    {
        /// <summary>
        /// (RAIL-1219, the owner's slides 6 and 8 of PC132) -executeMethod PSXRacing.EditorTools.CityRefSpots.RunRail19, OLD
        /// (PSX_CITY_RAIL19=0, PC132) | NEW. PSX_RAIL19_PHASES:
        ///   sets    the sets of crossing hardware the whole city stands (no tile is built);
        ///   piers   every tile with a road bridge over a track is built: the piers of those tiles against the track's clearance
        ///           box, the ballast and the ground (a cap lying in the earth);
        ///   kerbs   every tile with a level crossing is built (NEW only): the kerb pieces cut out of the track;
        ///   frames  PSX_RAIL19_EYES = "id,eyeX,eyeZ,lookX,lookZ,up[,lookUp];..." at noon, and the piers within 80 m of each look
        ///           point whose id starts with p.
        /// PSX_RAIL_DIR/rail19.txt, rail19_OLD.txt, rail19_NEW.txt.
        /// </summary>
        public static void RunRail19()
        {
            int code = 0; var inv = CultureInfo.InvariantCulture; var log = new StringBuilder();
            string dir = System.Environment.GetEnvironmentVariable("PSX_RAIL_DIR") ?? Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "City", "rail");
            string phases = System.Environment.GetEnvironmentVariable("PSX_RAIL19_PHASES") ?? "sets,frames", only = System.Environment.GetEnvironmentVariable("PSX_RAIL19_LOOK");
            Directory.CreateDirectory(dir);
            var go = new GameObject("~cityRail19"); bool keep = CityRail.Fix19;
            try
            {
                var map = CityMap.Get(); PSXRacingBuilder.EnsureCityTextures();
                var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll();
                var trims = world.NodeTrims; var bld = world.Buildings;
                CityRail.Unsolve(); CityRail.SolveAll(map, trims, bld);
                var over = new HashSet<(int, int)>(); var level = new HashSet<(int, int)>(); int nOver = 0, nLevel = 0;
                void Tiles(HashSet<(int, int)> set, Vector2 at, float r)
                {
                    for (int tx = Mathf.FloorToInt((at.x - r) / CityMeshes.TileSize); tx <= Mathf.FloorToInt((at.x + r) / CityMeshes.TileSize); tx++)
                        for (int tz = Mathf.FloorToInt((at.y - r) / CityMeshes.TileSize); tz <= Mathf.FloorToInt((at.y + r) / CityMeshes.TileSize); tz++) set.Add((tx, tz));
                }
                foreach (var c in CityRail.Crossings)
                {
                    if (!CityRail.InCity(map, c.at)) continue;
                    if (c.kind == "ROAD-OVER" || c.kind == "LOW-DECK") { nOver++; Tiles(over, c.at, 45f); }
                    else if (c.kind == "AT-GRADE") { nLevel++; Tiles(level, c.at, 8f); }
                }
                log.Append(string.Format(inv, "crossings in the city: road over track {0} (on {1} tiles), at grade {2} (on {3} tiles)\n", nOver, over.Count, nLevel, level.Count));
                if (phases.Contains("sets"))
                {
                    CityRail.HardwareCensus(map, out int tracks, out int setsOld, out int setsNew);
                    log.Append(string.Format(inv, "CROSSING HARDWARE, whole city: {0} tracks cross a road at grade; sets (one approach's stop line, RXR, mast and gate) OLD {1} | NEW {2}: {3} sets stood between or beyond the rails of their own crossing\n", tracks, setsOld, setsNew, setsOld - setsNew));
                }
                for (int look = 0; look < 2; look++)
                {
                    if ((only == "new" && look == 0) || (only == "old" && look == 1)) continue;
                    CityRail.Fix19 = look == 1;
                    string tag = look == 0 ? "OLD" : "NEW"; var list = new StringBuilder();
                    if (phases.Contains("piers"))
                    {
                        CityMeshes.AuditView.BeginRecord(); CityMeshes.PierColumnLog = new List<Vector4>();
                        CityRail.StatPierBox = 0; CityMeshes.PierBuried19 = 0;
                        var clock = System.Diagnostics.Stopwatch.StartNew();
                        foreach (var (tx, tz) in over) CityMeshes.Build(map, trims, bld, tx, tz);
                        CityMeshes.AuditView.EndRecord(); var cols = CityMeshes.PierColumnLog; CityMeshes.PierColumnLog = null;
                        int all = cols.Count, near = 0, box = 0, ballast = 0, low = 0; float bal = CityRail.BedHalf + CityRail.BedRise * CityRail.SlopeRun;
                        foreach (var q4 in cols)
                        {
                            var c2 = new Vector2(q4.x, q4.y);
                            float d = CityRail.TrackToRect(c2, Vector2.right, Vector2.up, q4.z * 0.886f, q4.z * 0.886f, q4.w, out float tor);   // a round column as the square of its area
                            float show = q4.w - CityMeshes.SharedGroundAt(map, trims, bld, c2.x, c2.y) - Mathf.Max(0f, CityRail.EarthShift(c2));
                            if (d < 12f) near++; if (d < CityRail.PierBoxM) box++; if (d < bal) ballast++; if (d < 12f && show < 1.5f) low++;
                            if (d < CityRail.PierBoxM || (d < 12f && show < 1.5f))
                                list.Append(string.Format(inv, "  {0}{1} column ({2:0.0}, {3:0.0}) r {4:0.00}: track {5:0.00} m from its face (rail {6:0.00}), top {7:0.00}, shows {8:0.0} m\n", d < bal ? "BALLAST " : d < CityRail.PierBoxM ? "BOX " : "", show < 1.5f ? "LOW" : "", c2.x, c2.y, q4.z, d, tor, q4.w, show));
                        }
                        list.Append("the piers as the audit records them (a union's bent is one record as wide as the bent):\n");
                        PierCount(map, trims, bld, CityMeshes.AuditView.Piers, list, out int recs, out _, out _, out _, out _);
                        log.Append(string.Format(inv, "{0} PIERS on the {1} tiles with a road bridge over a track ({2:0} s): {13} piers, {3} columns, {4} of them within 12 m of a track below; IN THE CLEARANCE BOX (face under {5:0.00} m from the centre line) {6}, of them ON THE BALLAST (under {7:0.00} m) {8}; near a track and showing under {9:0.0} m of column over the ground {10}; places refused: box {11}, earth {12}\n",
                            tag, over.Count, clock.Elapsed.TotalSeconds, all, near, CityRail.PierBoxM, box, CityRail.BedHalf + CityRail.BedRise * CityRail.SlopeRun, ballast, 1.5f, low, CityRail.StatPierBox, CityMeshes.PierBuried19, recs));
                    }
                    if (phases.Contains("kerbs") && look == 1)
                    {
                        long t0 = CityMeshes.RailKerbCut; int b0 = CityRail.StatKerbBands;
                        var clock = System.Diagnostics.Stopwatch.StartNew();
                        foreach (var (tx, tz) in level) CityMeshes.Build(map, trims, bld, tx, tz);
                        log.Append(string.Format(inv, "NEW KERBS on the {0} tiles with a level crossing ({1:0} s): {2} pavement edges where a track leaves a road, {3} triangles of kerb, walk edge or island standing over the rails cut out there (OLD: all of them stood)\n",
                            level.Count, clock.Elapsed.TotalSeconds, CityRail.StatKerbBands - b0, CityMeshes.RailKerbCut - t0));
                    }
                    string dbg = System.Environment.GetEnvironmentVariable("PSX_RAIL19_DEBUG");
                    if (phases.Contains("debug") && !string.IsNullOrEmpty(dbg))
                    {
                        // what stands over a line of points before and after the track is built (PSX_RAIL19_DEBUG = x0,z0,dirX,dirZ,t0,t1,step)
                        var q = dbg.Split(','); var L = new float[7]; for (int k = 0; k < 7; k++) L[k] = float.Parse(q[k], inv);
                        CityMeshes.RailDebugLine = L; CityMeshes.RailDebugLog = new StringBuilder();
                        CityMeshes.Build(map, trims, bld, Mathf.FloorToInt(L[0] / CityMeshes.TileSize), Mathf.FloorToInt(L[1] / CityMeshes.TileSize));
                        File.WriteAllText(Path.Combine(dir, "rail19_debug_" + tag + ".txt"), CityMeshes.RailDebugLog.ToString());
                        CityMeshes.RailDebugLine = null; CityMeshes.RailDebugLog = null;
                    }
                    if (phases.Contains("frames"))
                    {
                        Noon();
                        foreach (var item in (System.Environment.GetEnvironmentVariable("PSX_RAIL19_EYES") ?? "").Split(new[] { ';' }, System.StringSplitOptions.RemoveEmptyEntries))
                        {
                            var f = item.Split(','); var ep = new Vector2(float.Parse(f[1], inv), float.Parse(f[2], inv)); var lp = new Vector2(float.Parse(f[3], inv), float.Parse(f[4], inv));
                            float up = float.Parse(f[5], inv), lu = f.Length > 6 ? float.Parse(f[6], inv) : 0.3f;
                            float Gy(Vector2 q) => map.NearestRoadPoint(q, 12f, false, out int ei, out float s, out float dd) && dd < map.edges[ei].width * 0.5f + 0.5f ? map.edges[ei].YAt(s) : CityMeshes.SharedGroundAt(map, trims, bld, q.x, q.y);
                            var eye = new Vector3(ep.x, Gy(ep) + up, ep.y); var lk = new Vector3(lp.x, Gy(lp) + lu, lp.y);
                            bool piers = f[0].StartsWith("p");
                            if (piers) CityMeshes.AuditView.BeginRecord();
                            world.EnsureRing(eye, 1);
                            if (piers)
                            {
                                CityMeshes.AuditView.EndRecord();
                                var here = new List<CityMeshes.AuditView.PierRecord>();
                                foreach (var p in CityMeshes.AuditView.Piers) if ((new Vector2(p.foot.x, p.foot.z) - lp).sqrMagnitude < 80f * 80f) here.Add(p);
                                list.Append("piers within 80 m of " + f[0] + ":\n");
                                PierCount(map, trims, bld, here, list, out _, out _, out _, out _, out _);
                            }
                            ShootW(dir, f[0] + "_" + tag, eye, Quaternion.LookRotation(lk - eye), 0f, 1920, 1080);
                            world.DropAll();
                        }
                    }
                    File.WriteAllText(Path.Combine(dir, "rail19_" + tag + ".txt"), list.ToString());
                }
            }
            catch (System.Exception ex) { log.AppendLine("FAILED " + ex); Debug.LogException(ex); code = 1; }
            finally { CityRail.Fix19 = keep; Object.DestroyImmediate(go); }
            File.WriteAllText(Path.Combine(dir, "rail19.txt"), log.ToString());
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>The piers against the tracks below them and the ground: one line each for the ones near a track or low.</summary>
        static void PierCount(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> bld, IReadOnlyList<CityMeshes.AuditView.PierRecord> piers, StringBuilder list,
                              out int all, out int near, out int box, out int ballast, out int low)
        {
            var inv = CultureInfo.InvariantCulture; all = near = box = ballast = low = 0;
            float bal = CityRail.BedHalf + CityRail.BedRise * CityRail.SlopeRun;
            foreach (var p in piers)
            {
                all++;
                var c = new Vector2(p.foot.x, p.foot.z); var across = new Vector2(-p.along.y, p.along.x);
                float d = CityRail.TrackToRect(c, across, p.along, p.halfWidth, Mathf.Min(0.7f, p.halfWidth), p.top.y - 1.2f, out float tor);
                float gMap = CityElevation.GroundY(map, c.x, c.y), gSh = CityMeshes.SharedGroundAt(map, trims, bld, c.x, c.y), es = CityRail.EarthShift(c);
                float show = p.top.y - gSh - Mathf.Max(0f, es);
                bool n = d < 12f, lw = show < 1.5f;
                if (n) near++; if (d < CityRail.PierBoxM) box++; if (d < bal) ballast++; if (lw) low++;
                if (n || lw)
                {
                    var e = map.edges[p.edge];
                    list.Append(string.Format(inv, "  {0}{1} e{2} '{3}' s {4:0.0} (asked {5:0.0}) ({6:0.0}, {7:0.0}) half {8:0.00} | track {9} m from its face{10} | top {11:0.00}, ground map {12:0.00} mesh {13:0.00} earth {14:+0.00;-0.00}, shows {15:0.0} m\n",
                        d < bal ? "BALLAST " : d < CityRail.PierBoxM ? "BOX " : "", lw ? "LOW" : "", p.edge, string.IsNullOrEmpty(e.name) ? (e.link ? "(ramp)" : "(unnamed)") : e.name, p.s, p.sAsked, c.x, c.y, p.halfWidth,
                        d < 99f ? d.ToString("0.00", inv) : "-", float.IsNaN(tor) ? "" : string.Format(inv, " (rail {0:0.00})", tor), p.top.y, gMap, gSh, es, show));
                }
            }
        }
    }
}
