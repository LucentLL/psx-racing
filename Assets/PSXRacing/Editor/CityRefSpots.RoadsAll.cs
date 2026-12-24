using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using PSXRacing.City;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ROADSALL (12-21): five road rounds on one branch, judged together in ONE launch per switch state (the lane plan, the lot
    /// plan and the patch plan are read while the map loads: a state is a process). The environment sets the switches; this only
    /// reads them. PSX_RA_PHASES, any of (in this order):
    ///   stats     what the state did: arrows, signals, lane plan, patches and their rows, driveway mouths (ra_stats_TAG.txt)
    ///   identity  CityTileIdentity (PSX_TI_TAG, PSX_TI_N)
    ///   linegate  CityAudit.RunLineGate on PSX_RA_LGTILES (a tile list) and on each box of PSX_RA_LGBOXES ("x0,z0,x1,z1|...")
    ///   census    the fault census of PSX_FC_ONLY (fc_TAG.tsv)
    ///   shots     PSX_RA_PLACES (tsv: id, mode, x, z, r[, ex, ez, lx, lz]): from above and from the driver's seat at the SAME
    ///             spots in every state (they come from the map's own line, not from the lanes). mode node:N = every arm's
    ///             inbound lane 28 m back; road = both ways along the nearest road, 25 m back; eye = the given eye and look.
    ///             PSX_HD=1: the PC tier (HD sets imported, road base and paint mask), 1920 x 1080.
    /// PSX_RA_DIR, PSX_RA_TAG. -executeMethod PSXRacing.EditorTools.CityRefSpots.RunRoadsAll
    /// </summary>
    public static partial class CityRefSpots
    {
        static string RaEnv(string k, string d = null) { var v = Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }

        public static void RunRoadsAll()
        {
            string dir = RaEnv("PSX_RA_DIR", "ra"), tag = RaEnv("PSX_RA_TAG", "RUN"), phases = RaEnv("PSX_RA_PHASES", "stats,identity,linegate,census,shots");
            Directory.CreateDirectory(dir); int code = 0; var clock = System.Diagnostics.Stopwatch.StartNew();
            string root = Directory.GetParent(Application.dataPath).FullName;
            Debug.Log($"[ROADSALL] {tag}: LINEFIX {CityMeshes.LineFixOn}, SURVEYLANES {CityMeshes.SurveyLanesOn}, SURVEYPATCH {CityMeshes.SurveyPatchOn}, SURVEYLOTS {CityMeshes.SurveyLotsOn}, SURVEYWALKS {CityMeshes.SurveyWalksOn}; phases {phases}");
            void Phase(string name, Action a)
            {
                if (!phases.Split(',').Contains(name)) return;
                var c = System.Diagnostics.Stopwatch.StartNew();
                try { a(); } catch (Exception ex) { code = 1; Debug.LogException(ex); File.WriteAllText(Path.Combine(dir, $"ra_FAILED_{name}_{tag}.txt"), ex.ToString()); }
                Debug.Log($"[ROADSALL] {tag}: {name} {c.Elapsed.TotalSeconds:0} s (since start {clock.Elapsed.TotalSeconds:0} s)");
            }
            Phase("stats", () => RaStats(dir, tag));
            Phase("identity", () => { Environment.SetEnvironmentVariable("PSX_TI_NOEXIT", "1"); CityTileIdentity.Run(); });
            Phase("linegate", () =>
            {
                void Gate(string what, string box, string tiles)
                {
                    Environment.SetEnvironmentVariable("PSX_LG_BOX", box); Environment.SetEnvironmentVariable("PSX_LG_TILES", tiles); Environment.SetEnvironmentVariable("PSX_LG_TAG", $"ra_{tag}_{what}");
                    CityAudit.RunLineGate();
                    foreach (var x in new[] { "txt", "csv" }) { var f = Path.Combine(root, "city_linegate." + x); if (File.Exists(f)) File.Copy(f, Path.Combine(dir, $"lg_{tag}_{what}.{x}"), true); }
                }
                var t = RaEnv("PSX_RA_LGTILES"); if (t != null) Gate("tiles", null, t);
                int bi = 0; foreach (var b in (RaEnv("PSX_RA_LGBOXES", "")).Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries)) Gate("box" + bi++, b, null);
            });
            Phase("census", () => { Environment.SetEnvironmentVariable("PSX_FC_DIR", dir); code |= FcCensusOnce(tag); });
            Phase("patchnodes", () => RaPatchNodes(dir, tag));
            Phase("playerview", () => RaPlayerView(dir, tag));
            Phase("cwdump", () => RaCrosswalks(dir, tag));
            Phase("voids", () => RaVoids(dir, tag));
            Phase("cutglyphs", () => { var w8 = new GameObject("~cg").AddComponent<CityWorld>(); w8.EnsureRing(Vector3.zero, 0); w8.DropAll(); var l8 = CityMeshes.SpCutGlyphs(CityMap.Get(), w8.NodeTrims); File.WriteAllLines(Path.Combine(dir, $"cutglyphs_{tag}.tsv"), l8); Debug.Log($"[ROADSALL] junctions with a cut crosswalk bar or arrow: {l8.Count}"); });
            Phase("lotways", () => RaLotWays(dir));
            Phase("shots", () => RaShots(dir, tag));
            Debug.Log($"[ROADSALL] {tag}: done, code {code}, {clock.Elapsed.TotalSeconds:0} s");
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static void RaStats(string dir, string tag)
        {
            var inv = CultureInfo.InvariantCulture; var s = new StringBuilder($"ROADSALL {tag}\n");
            var map = CityMap.Get(); PSXRacingBuilder.EnsureCityTextures();
            var go = new GameObject("~raStats");
            try
            {
                var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll();
                var rule = world.NodeTrims; var surf = CityMeshes.SurfaceTrims(map, rule);
                CityMeshes.EnsureMarks(map, rule);
                var m = CityMeshes.MarkStats;
                s.AppendLine($"arrow groups {m.groups} (left {m.arrowsL}, right {m.arrowsR}; refused {m.groupsSkipped}); turn-only lines solid {m.lsLines}; crosswalks {m.crosswalks}; yield lines {m.yields}");
                s.AppendLine(CityMeshes.TurnLanesReport());
                int sig = 0, stop = 0, app = 0, lanes = 0; float bar = 0f;
                foreach (var j in CitySignals.All(map, rule)) { if (j.signal) sig++; else stop++; if (j.approaches != null) foreach (var a in j.approaches) { app++; lanes += a.lanesIn; bar += a.inR - a.inL; } }
                s.AppendLine(string.Format(inv, "junctions controlled {0} (signals {1}, signs {2}); approaches {3}, lanes in {4}, mean width a lane {5:0.00} m", sig + stop, sig, stop, app, lanes, lanes > 0 ? bar / lanes : 0f));
                CitySignals.TurnGuideCount(map, rule); s.AppendLine(CitySignals.TurnGuideReport());
                s.AppendLine($"lane plan: {CityMeshes.SlDropped} edges changed lanes ({CityMeshes.SlGained} gained), {CityMeshes.SlShifted} shifted, {CityMeshes.SlSides} sides' kerb line moved");
                int pt = 0; var byKind = new SortedDictionary<string, int>(); foreach (var b in JunctionSurfaces.All) if (b.survey && b.Solved) { pt++; string k = CityMeshes.SpKindOf(b.surveyKind); byKind.TryGetValue(k, out int c); byKind[k] = c + 1; }
                s.AppendLine($"survey patches {pt}: " + string.Join(", ", byKind.Select(k => k.Key + " " + k.Value)));
                s.AppendLine(CityMeshes.RaRefitReport());
                foreach (var kv in CityMeshes.SpFallback) if (kv.Key.Contains("ROADSALL")) s.AppendLine($"  left on the old builder [{kv.Key}] {kv.Value}");
                if (CityMeshes.SurveyLotsOn)
                {
                    int built = 0, n = CityMeshes.SurveyMouthCount; for (int i = 0; i < n; i++) if (CityMeshes.SurveyDriveForTools(map, surf, i) != null) built++;
                    s.AppendLine($"surveyed mouths {n}: built {built}; at a junction {CityMeshes.SurveyLotStats.mouthsJunction}, too far {CityMeshes.SurveyLotStats.mouthsFar}, elevated {CityMeshes.SurveyLotStats.mouthsElevated}, served by an entrance {CityMeshes.SurveyLotStats.mouthsFrontageServed}; {CityMeshes.SurveyLotStats.report}");
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
            File.WriteAllText(Path.Combine(dir, $"ra_stats_{tag}.txt"), s.ToString()); Debug.Log("[ROADSALL] stats\n" + s);
        }

        static void RaShots(string dir, string tag)
        {
            var inv = CultureInfo.InvariantCulture; var log = new StringBuilder($"ROADSALL shots {tag}\n"); string places = RaEnv("PSX_RA_PLACES"); if (places == null) return;
            var map = CityMap.Get(); PSXRacingBuilder.EnsureCityTextures(); bool hd = RaEnv("PSX_HD") == "1";
            if (hd) { TexturePrefs.Enhanced = true; string herr = TextureHDTool.Import(out int hsets); TextureHD.ResetMap(); log.AppendLine("HD import: " + (herr ?? hsets + " sets")); }
            var go = new GameObject("~raShots");
            try
            {
                var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll(); Noon();
                foreach (var ln in File.ReadAllLines(places))
                {
                    var q = ln.Split('\t'); if (q.Length < 5 || q[0] == "id") continue;
                    var p = new Vector2(float.Parse(q[2], inv), float.Parse(q[3], inv)); float r = float.Parse(q[4], inv);
                    float y = map.NearestRoadPoint(p, 80f, false, out int e0, out float s0, out _) ? map.edges[e0].YAt(s0) : 0f;
                    world.EnsureRing(new Vector3(p.x, y, p.y), 1);
                    if (hd) log.AppendLine($"  {q[0]}: HD stamped {PSXTexDecode.StampAll()} materials, live {TextureHD.Applied}");
                    var eyes = RaEyes(map, q, p, e0, s0, y);
                    Shoot(dir, $"{q[0]}_{tag}_top", new Vector3(p.x, y + 150f, p.y), Quaternion.Euler(90f, 0f, 0f), r * 1.05f, 1920, 1080);
                    foreach (var c in eyes) Shoot(dir, $"{q[0]}_{tag}_{c.name}", c.eye, Quaternion.LookRotation(c.look - c.eye), 0f, 1920, 1080);
                    log.AppendLine(string.Format(inv, "{0}\t{1:0.0}\t{2:0.0}\ty {3:0.00}\tnearest e{4} s {5:0.0}\teyes {6}", q[0], p.x, p.y, y, e0, s0, eyes.Count));
                    world.DropAll();
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(go); File.WriteAllText(Path.Combine(dir, $"ra_shots_{tag}.txt"), log.ToString()); }
        }

        /// <summary>The driver's eyes of one line of the places file, off the map's own lines: the same spots in every switch state.</summary>
        static CityMeshes.Trims raTrims;
        static List<(string name, Vector3 eye, Vector3 look)> RaEyes(CityMap map, string[] q, Vector2 p, int e0, float s0, float y)
        {
            var inv = CultureInfo.InvariantCulture; var eyes = new List<(string name, Vector3 eye, Vector3 look)>();
            void Along(string name, CityMap.Edge e, float sAt, float dirS, float ahead)
            {
                sAt = Mathf.Clamp(sAt, 0.5f, e.length - 0.5f); var t = e.TangentAt(sAt) * dirS; var right = new Vector2(t.y, -t.x);
                var ep = e.PointAt(sAt) + right * (e.oneway ? 0f : 1.9f);
                float sL = Mathf.Clamp(sAt + dirS * ahead, 0f, e.length); var lp = e.PointAt(sL);
                eyes.Add((name, new Vector3(ep.x, e.YAt(sAt) + 1.15f, ep.y), new Vector3(lp.x, e.YAt(sL) + 0.4f, lp.y)));
            }
            if (q[1].StartsWith("node:"))
            {
                // (ROADSALL-37) 35 m and 12 m before the stop line, in the right-hand lane, 1.2 m up, looking down the road (the old eyes stood 28 m from the
                // node: inside the crossing at a wide one)
                int n = int.Parse(q[1].Substring(5), inv); int k = 0; if (raTrims != null) eyes.AddRange(CityMeshes.SpDriverEyes(map, raTrims, n, new[] { 35f, 12f }, 4)); if (eyes.Count > 0) return eyes;
                foreach (int ei in map.nodeEdges[n])
                {
                    var e = map.edges[ei]; if (e.a == e.b || e.length < 8f || k >= 4) continue; bool fromA = e.a == n; float back = Mathf.Min(28f, e.length - 1f);
                    Along("eye" + k++, e, fromA ? back : e.length - back, fromA ? -1f : 1f, back);
                }
            }
            else if (q[1] == "road" && e0 >= 0) { var e = map.edges[e0]; Along("eye0", e, s0 - 25f, 1f, 60f); Along("eye1", e, s0 + 25f, -1f, 60f); }
            else if (q[1] == "eye" && q.Length >= 9)
            {
                var ep = new Vector2(float.Parse(q[5], inv), float.Parse(q[6], inv)); var lp = new Vector2(float.Parse(q[7], inv), float.Parse(q[8], inv));
                float ye = map.NearestRoadPoint(ep, 40f, false, out int e1, out float s1, out _) ? map.edges[e1].YAt(s1) : y;
                eyes.Add(("eye0", new Vector3(ep.x, ye + 1.15f, ep.y), new Vector3(lp.x, ye + 0.3f, lp.y)));
            }
            return eyes;
        }

        /// <summary>
        /// THE PLACES AS THE PC PLAYER SEES THEM (PCLook: HD tier, mesh trees, occlusion, film grade), Charlotte.unity open, noon, no car, no HUD.
        /// One switch state a run, the same eyes in every state. -executeMethod PSXRacing.EditorTools.CityRefSpots.RunRoadsLook
        ///   PSX_PROFILE=PC PSX_HD=1 PSX_CAR_HD=1 PSX_TEX=enhanced; PSX_RA_DIR, PSX_RA_TAG, PSX_RA_PLACES (as the shots phase); PSX_RA_RING tiles round the eye (2)
        /// </summary>
        public static void RunRoadsLook()
        {
            int code = 0; var inv = CultureInfo.InvariantCulture; var log = new StringBuilder(); string dir = RaEnv("PSX_RA_DIR", "ra"), tag = RaEnv("PSX_RA_TAG", "RUN"); Directory.CreateDirectory(dir);
            try
            {
                var def = TrackCatalog.At(TrackCatalog.IndexOf("Charlotte"));
                if (def.id != "Charlotte" || !PSXScreenshotTool.Open(def, out var cam, out var player)) throw new Exception("Charlotte.unity did not open");
                var world = UnityEngine.Object.FindAnyObjectByType<CityWorld>(); var map = CityMap.Get(); if (world == null || map == null) throw new Exception("no CityWorld / city data"); raTrims = world.NodeTrims ?? CityMeshes.NodeTrims(map);
                FiveLaneHook(); TimeOfDay.Apply(TimeOfDay.Noon, NightLookShots.FindSun()); player.SetActive(false);
                foreach (var c in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)) if (c.renderMode != RenderMode.WorldSpace) c.enabled = false;
                float near = Mathf.Min(cam.nearClipPlane, 0.2f); cam.nearClipPlane = near; bool first = true; if (!int.TryParse(RaEnv("PSX_RA_RING"), out int ring)) ring = 2;
                log.AppendLine($"ROADS LOOK {tag}: SURVEYLANES {CityMeshes.SurveyLanesOn}, SURVEYLOTS {CityMeshes.SurveyLotsOn}, SURVEYPATCH {CityMeshes.SurveyPatchOn}, LINEFIX4 {CityMeshes.LineFix4On}");
                foreach (var ln in File.ReadAllLines(RaEnv("PSX_RA_PLACES")))
                {
                    var q = ln.Split('\t'); if (q.Length < 5 || q[0] == "id") continue;
                    var p = new Vector2(float.Parse(q[2], inv), float.Parse(q[3], inv)); float r = float.Parse(q[4], inv);
                    float y = map.NearestRoadPoint(p, 80f, false, out int e0, out float s0, out _) ? map.edges[e0].YAt(s0) : 0f; var eyes = RaEyes(map, q, p, e0, s0, y);
                    var hdLive = new StringBuilder();   // (materials the HD tier wears at each picture: 0 = the picture shows the PSX tier)
                    void Take(string name, Vector3 at, Quaternion rot, float fov, float nearM)
                    {
                        cam.transform.SetPositionAndRotation(at, rot); cam.fieldOfView = fov; cam.nearClipPlane = nearM;
                        // (the tree host before the first tile: tiles built before it keep their crossed cards, n1403 on 12-23)
                        if (first) { if (!PCLook.On(log)) log.AppendLine("  NOT THE PC PICTURE: read the line above"); PCLook.Trees(cam, world); first = false; }
                        world.EnsureRing(new Vector3(at.x, y, at.z), ring);
                        PCLook.Trees(cam, world, new Vector3(at.x, y, at.z), ring); var tex = PCLook.Shot(cam, 1916, 1027);
                        File.WriteAllBytes(Path.Combine(dir, $"{q[0]}_{tag}_{name}.png"), tex.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(tex); hdLive.Append(' ').Append(name).Append(' ').Append(TextureHD.Applied);
                    }
                    foreach (var c in eyes) Take(c.name, c.eye, Quaternion.LookRotation(c.look - c.eye), 60f, near);
                    // (an enlargement of what lies left of the lane: the island's nose)
                    if (RaEnv("PSX_RA_ZOOM") == "1") foreach (var c in eyes) if (c.name.EndsWith("35")) Take(c.name + "z", c.eye, Quaternion.LookRotation(c.look - c.eye) * Quaternion.Euler(0f, -7f, 0f), 22f, near);
                    Take("top", new Vector3(p.x, y + r / Mathf.Tan(15f * Mathf.Deg2Rad), p.y), Quaternion.Euler(90f, 0f, 0f), 30f, 1f);
                    log.AppendLine(string.Format(inv, "{0}\t{1:0.0}\t{2:0.0}\teyes {3}\tHD materials live:{4}", q[0], p.x, p.y, eyes.Count, hdLive)); File.WriteAllText(Path.Combine(dir, $"ra_look_{tag}.txt"), log.ToString());
                }
            }
            catch (Exception ex) { log.AppendLine("FAILED " + ex); code = 1; }
            File.WriteAllText(Path.Combine(dir, $"ra_look_{tag}.txt"), log.ToString()); Debug.Log("[RoadsLook]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}
