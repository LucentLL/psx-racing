using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using PSXRacing.City;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// DRIVES-1221 round 2: everything in ONE Unity run (the D: sandboxes give one run in ~40 min). Start the process with
    /// the switch OFF (PSX_CITY_SURVEYLOTS unset) and the plan staged; the suite flips it in-process
    /// (CityMeshes.SetSurveyLotsForTools).
    ///   -executeMethod PSXRacing.EditorTools.SurveyLotSuite.Run
    ///   PSX_SL_DIR (out), PSX_SL_PLACES (places.tsv), PSX_SLS_STEPS (letters: i identity, t timing + census, s shots, d drive)
    /// i: CityTileIdentity with the switch off (PSX_TI_TAG=off, PSX_TI_N=30) - compare with a run of the base code.
    /// t: the same 30 tiles built OFF then ON, ms each (warm), and ON: every single-object collider (post, pole, sign,
    ///    tree trunk, hydrant, box) standing inside surveyed paving, listed.
    /// s: per place, poses chosen ON (turning into the place's mouth from the lane 14 m back; the paving's edge from
    ///    0.5 m, 4 m outside it; top view), shot ON then OFF from the same poses.
    /// d: play mode: per place, the drive into the survey mouth (ON) and into the game's own nearest driveway or lot
    ///    entrance (OFF control), entering at 20 km/h and leaving; per physics step each wheel's contact, collider and
    ///    compression, printed round the hardest kick. Report sls_report.txt in PSX_SL_DIR.
    /// </summary>
    public static class SurveyLotSuite
    {
        internal static StringBuilder log = new StringBuilder();
        internal static string dir;
        static readonly CultureInfo inv = CultureInfo.InvariantCulture;
        internal struct Place { public string id, kind; public Vector2 c, eye, look; public float r; public int edge; public float s; }
        internal static List<Place> places = new List<Place>();

        public static void Run()
        {
            log.Clear();
            dir = Environment.GetEnvironmentVariable("PSX_SL_DIR") ?? "sls";
            Directory.CreateDirectory(dir);
            string steps = Environment.GetEnvironmentVariable("PSX_SLS_STEPS") ?? "itsd";
            places.Clear();
            foreach (var ln in File.ReadAllLines(Environment.GetEnvironmentVariable("PSX_SL_PLACES")))
            {
                var q = ln.Split('\t'); if (q.Length < 11 || q[0] == "id") continue;
                places.Add(new Place { id = q[0], kind = q[1], c = new Vector2(F(q[2]), F(q[3])), r = F(q[4]), eye = new Vector2(F(q[5]), F(q[6])),
                                       look = new Vector2(F(q[7]), F(q[8])), edge = int.Parse(q[9], inv), s = F(q[10]) });
            }
            int code = 0;
            try
            {
                if (CityMeshes.SurveyLotsOn) { log.AppendLine("FAIL start the suite with PSX_CITY_SURVEYLOTS unset"); throw new Exception("switch on at start"); }
                var map = CityMap.Get(); PSXRacingBuilder.EnsureCityTextures();
                if (steps.Contains("i"))
                {
                    Environment.SetEnvironmentVariable("PSX_TI_TAG", "off"); Environment.SetEnvironmentVariable("PSX_TI_N", "30"); Environment.SetEnvironmentVariable("PSX_TI_NOEXIT", "1");
                    CityTileIdentity.Run();
                    log.AppendLine("IDENTITY (switch off, plan staged): PSXRacing_tile_identity_off.txt written");
                }
                if (steps.Contains("g")) GeometryDump(map);
                if (steps.Contains("t")) Timing(map);
                if (steps.Contains("s")) Shots(map);
                if (steps.Contains("m")) MaskCheck(map);
                CityMeshes.SetSurveyLotsForTools(map, false);
            }
            catch (Exception ex) { log.AppendLine("SUITE FAILED " + ex); Debug.LogException(ex); code = 1; }
            Write();
            if (code == 0 && steps.Contains("d")) { SurveyLotSuitePlay.Start(); return; }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static float F(string s) => float.Parse(s, inv);
        internal static void Write() { File.WriteAllText(Path.Combine(dir, "sls_report.txt"), log.ToString()); Debug.Log("[SLS]\n" + log); }

        static List<Vector2Int> SampleTiles(CityMap map, int want)
        {
            var tiles = new List<Vector2Int>(); var seen = new HashSet<long>();
            int stride = Mathf.Max(1, map.nodes.Length / want);
            for (int i = 0; i < map.nodes.Length && tiles.Count < want; i += stride)
            {
                var p = map.nodes[i]; int tx = Mathf.FloorToInt(p.x / CityMeshes.TileSize), tz = Mathf.FloorToInt(p.y / CityMeshes.TileSize);
                if (seen.Add(((long)tx << 32) ^ (uint)tz)) tiles.Add(new Vector2Int(tx, tz));
            }
            return tiles;
        }

        static bool InSurveyPaving(CityMap map, Vector2 p, out int li)
        {
            li = -1;
            if (map.surveyLotsFrom < 0) return false;
            var ll = CityMeshes.LotsInTile(map, Mathf.FloorToInt(p.x / CityMeshes.TileSize), Mathf.FloorToInt(p.y / CityMeshes.TileSize));
            if (ll == null) return false;
            foreach (int i in ll)
            {
                var L = map.lots[i];
                if (L.survey == 0) continue;
                var b = L.box; if (p.x < b.x || p.x > b.z || p.y < b.y || p.y > b.w || !InRing(L.ring, p)) continue;
                bool hole = false; foreach (var h in L.holes) if (InRing(h, p)) { hole = true; break; }
                if (!hole) { li = i; return true; }
            }
            return false;
        }

        internal static bool InRing(Vector2[] ring, Vector2 q)
        {
            bool c = false;
            for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++)
            {
                Vector2 a = ring[i], b = ring[j];
                if ((a.y > q.y) != (b.y > q.y) && q.x < (b.x - a.x) * (q.y - a.y) / (b.y - a.y) + a.x) c = !c;
            }
            return c;
        }

        /// <summary>(fleet 5.6) Every mouth of the places' tiles and of random tiles, with the triangles round it before
        /// the mouth grade, to mouths_on.bin / mouths_off.bin (CityMeshes.MouthDump): the offline harness's input.</summary>
        static void GeometryDump(CityMap map)
        {
            foreach (bool on in new[] { true, false })
            {
                CityMeshes.SetSurveyLotsForTools(map, on);
                var trims = CityMeshes.ComputeTrims(map);
                var tiles = new List<Vector2Int>(); var seen = new HashSet<long>();
                void Add(Vector2 p) { int tx = Mathf.FloorToInt(p.x / CityMeshes.TileSize), tz = Mathf.FloorToInt(p.y / CityMeshes.TileSize); if (seen.Add(((long)tx << 32) ^ (uint)tz)) tiles.Add(new Vector2Int(tx, tz)); }
                foreach (var pl in places) { Add(pl.look); Add(pl.c); }
                if (on)
                {
                    var rnd = new System.Random(1221);
                    for (int k = 0; k < 40 && CityMeshes.SurveyMouthCount > 0; k++) { var m = CityMeshes.SurveyMouthForTools(rnd.Next(CityMeshes.SurveyMouthCount)); var e = map.edges[m.edge]; Add(e.PointAt(Mathf.Clamp(m.s, 0f, e.length))); }
                    var xs = SurveyLotSuiteRunner.ExtraPlaces(map, trims); foreach (var x in xs) { Add(x.at); log.AppendLine(string.Format(inv, "extra place {0} at ({1:0.0}, {2:0.0})", x.id, x.at.x, x.at.y)); }
                }
                string file = Path.Combine(dir, on ? "mouths_on.bin" : "mouths_off.bin");
                var go = new GameObject("~slsDump"); var world = go.AddComponent<CityWorld>();
                try
                {
                    using (var w = new BinaryWriter(File.Create(file)))
                    {
                        CityMeshes.MouthDumpN = 0; CityMeshes.MouthDumpMax = on ? 900 : 200;
                        foreach (var t in tiles)
                        {
                            CityMeshes.MouthDumpTo = w;
                            world.EnsureRing(new Vector3((t.x + 0.5f) * CityMeshes.TileSize, 0f, (t.y + 0.5f) * CityMeshes.TileSize), 0);
                            CityMeshes.MouthDumpTo = null; world.DropAll();
                        }
                    }
                }
                finally { CityMeshes.MouthDumpTo = null; UnityEngine.Object.DestroyImmediate(go); }
                log.AppendLine(string.Format(inv, "DUMP {0}: {1} mouths of {2} tiles -> {3} ({4:0} MB)", on ? "ON" : "OFF", CityMeshes.MouthDumpN, tiles.Count, file, new FileInfo(file).Length / 1e6)); Write();
            }
        }

        static void Timing(CityMap map)
        {
            var tiles = SampleTiles(map, 30);
            var ms = new double[2]; var census = new List<string>(); int inPave = 0, objs = 0;
            for (int st = 0; st < 2; st++)
            {
                CityMeshes.SetSurveyLotsForTools(map, st == 1);
                var go = new GameObject("~slsTiming"); var world = go.AddComponent<CityWorld>();
                try
                {
                    // warm: one tile not timed
                    world.EnsureRing(new Vector3((tiles[0].x + 0.5f) * CityMeshes.TileSize, 0f, (tiles[0].y + 0.5f) * CityMeshes.TileSize), 0); world.DropAll();
                    foreach (var t in tiles)
                    {
                        var c = new Vector3((t.x + 0.5f) * CityMeshes.TileSize, 0f, (t.y + 0.5f) * CityMeshes.TileSize);
                        var clk = System.Diagnostics.Stopwatch.StartNew();
                        world.EnsureRing(c, 0);
                        ms[st] += clk.Elapsed.TotalMilliseconds;
                        if (st == 1) CensusIn(map, go, census, ref inPave, ref objs);
                        world.DropAll();
                    }
                }
                finally { UnityEngine.Object.DestroyImmediate(go); }
            }
            log.AppendLine(string.Format(inv, "TIMING 30 tiles (the identity's sample), warm, tiles built live: OFF {0:0} ms, ON {1:0} ms ({2:+0;-0} %); 39,140 tiles at that rate: OFF {3:0.0} h, ON {4:0.0} h",
                ms[0], ms[1], 100.0 * (ms[1] - ms[0]) / Math.Max(1.0, ms[0]), ms[0] / 30.0 * 39140 / 3.6e6, ms[1] / 30.0 * 39140 / 3.6e6));
            log.AppendLine(string.Format(inv, "CENSUS (the 30 tiles, ON): single-object colliders {0}, inside surveyed paving {1}", objs, inPave));
            foreach (var l in census) log.AppendLine("  IN PAVING " + l);
            Write();
        }

        /// <summary>(round 3) A player's view: the switch on, the lot plan NOT loaded, the shipped paved mask read. The 30
        /// sample tiles built OFF and so; single-object colliders (trees' trunks, posts) standing on a paved mask cell.</summary>
        static void MaskCheck(CityMap map)
        {
            var tiles = SampleTiles(map, 30);
            var n = new int[2]; var tot = new int[2]; var names = new SortedDictionary<string, int>();
            for (int st = 0; st < 2; st++)
            {
                CityMeshes.SetSurveyLotsForTools(map, false);
                if (st == 1) { CityMeshes.SurveyLotsOn = true; CityMeshes.SurveyMaskModeForTools = true; CityHouses.ResetForTools(); }
                var go = new GameObject("~slsMask"); var world = go.AddComponent<CityWorld>();
                try
                {
                    foreach (var t in tiles)
                    {
                        world.EnsureRing(new Vector3((t.x + 0.5f) * CityMeshes.TileSize, 0f, (t.y + 0.5f) * CityMeshes.TileSize), 0);
                        foreach (var col in go.GetComponentsInChildren<Collider>(true))
                        {
                            if (col is MeshCollider || col.gameObject.layer == CityWorld.RoadLayer) continue;
                            tot[st]++;
                            var b = col.bounds; if (!CityMeshes.SurveyMaskAt(new Vector2(b.center.x, b.center.z))) continue;
                            n[st]++; if (st == 1) { names.TryGetValue(col.name, out int c); names[col.name] = c + 1; }
                        }
                        world.DropAll();
                    }
                }
                finally { UnityEngine.Object.DestroyImmediate(go); CityMeshes.SurveyMaskModeForTools = false; }
            }
            CityMeshes.SetSurveyLotsForTools(map, false);
            log.AppendLine(string.Format(inv, "MASK (a player: switch on, no lot plan, the shipped paved mask): 30 tiles, single-object colliders on a paved mask cell: OFF {0} of {1}, player view {2} of {3}", n[0], tot[0], n[1], tot[1]));
            foreach (var kv in names) log.AppendLine("  on the mask (player view): " + kv.Key + " x" + kv.Value);
            Write();
        }

        /// <summary>Every single-object collider (box, capsule, sphere: posts, poles, signs, trunks, hydrants) whose foot
        /// stands inside surveyed paving.</summary>
        internal static void CensusIn(CityMap map, GameObject root, List<string> into, ref int inPave, ref int objs)
        {
            foreach (var col in root.GetComponentsInChildren<Collider>(true))
            {
                if (col is MeshCollider || col is TerrainCollider) continue;
                if (col.gameObject.layer == CityWorld.RoadLayer) continue;
                objs++;
                var b = col.bounds; var p = new Vector2(b.center.x, b.center.z);
                if (!InSurveyPaving(map, p, out int li)) continue;
                inPave++;
                if (into.Count < 200) into.Add(string.Format(inv, "{0}/{1} at ({2:0.0}, {3:0.0}) in lot {4} ({5})", LayerMask.LayerToName(col.gameObject.layer), col.name, p.x, p.y, li, map.lots[li].survey == 2 ? "driveway" : "commercial"));
            }
        }

        static void Shots(CityMap map)
        {
            CityMeshes.SetSurveyLotsForTools(map, true);
            var trims = CityMeshes.ComputeTrims(map);
            var poses = new List<(string name, Vector3 pos, Quaternion rot, float ortho)>();
            var census = new List<string>(); int inPave = 0, objs = 0;
            var go = new GameObject("~slsShots"); var world = go.AddComponent<CityWorld>();
            try
            {
                CityRefSpotsBridge.Noon();
                foreach (var pl in places)
                {
                    world.EnsureRing(new Vector3(pl.c.x, 0f, pl.c.y), 1);
                    Physics.SyncTransforms();
                    CensusIn(map, go, census, ref inPave, ref objs);
                    // the place's mouth: the survey mouth nearest the place's own
                    var d = NearestMouth(map, trims, pl.look, 60f, out int mi);
                    var em = map.edges[pl.edge]; float yM = Ground(pl.look, em.YAt(Mathf.Clamp(pl.s, 0f, em.length)));
                    if (d != null)
                    {
                        var e = map.edges[d.edge];
                        var travel = new Vector2(-d.nrm.y, d.nrm.x);
                        var lane = d.foot - d.nrm * Mathf.Min(1.8f, e.HalfMax * 0.5f);
                        var eyeP = lane - travel * 14f; float yE = Ground(eyeP, yM);
                        var into = d.target + d.nrm * 6f; float yI = Ground(into, yM);
                        var eye = new Vector3(eyeP.x, yE + 1.15f, eyeP.y);
                        poses.Add((pl.id + "_turnin", eye, Quaternion.LookRotation(new Vector3(into.x, yI + 0.4f, into.y) - eye), 0f));
                        var near = d.foot - d.nrm * 1.0f; var nearE = new Vector3(near.x, Ground(near, yM) + 1.15f, near.y);
                        poses.Add((pl.id + "_mouth", nearE, Quaternion.LookRotation(new Vector3(into.x, yI + 0.3f, into.y) - nearE), 0f));
                    }
                    // the paving's edge from 0.5 m: the survey lot under the place's look point, its ring point nearest the place
                    // that is 12 m or more from every road centreline, seen from 4 m outside
                    if (InSurveyPaving(map, pl.look, out int li) || InSurveyPaving(map, pl.c, out li))
                    {
                        var ring = map.lots[li].ring; float best = float.MaxValue; Vector2 bp = default, bo = default;
                        for (int i = 0; i < ring.Length; i++)
                        {
                            var a = ring[i]; var b = ring[(i + 1) % ring.Length]; var m = 0.5f * (a + b); var dd = b - a; if (dd.magnitude < 3f) continue;
                            var outw = new Vector2(dd.y, -dd.x).normalized;   // anticlockwise ring: the land is on the right
                            if (InRing(ring, m + outw * 1f)) outw = -outw;
                            if (map.NearestRoadPoint(m, 12f, false, out _, out _, out _)) continue;
                            float dist = (m - pl.c).sqrMagnitude; if (dist < best) { best = dist; bp = m; bo = outw; }
                        }
                        if (best < float.MaxValue)
                        {
                            var cam = bp + bo * 4f + new Vector2(-bo.y, bo.x) * 3f; var camP = new Vector3(cam.x, Ground(cam, yM) + 0.5f, cam.y);
                            poses.Add((pl.id + "_edge05", camP, Quaternion.LookRotation(new Vector3(bp.x, Ground(bp, yM) + 0.05f, bp.y) - camP), 0f));
                        }
                    }
                    poses.Add((pl.id + "_top", new Vector3(pl.c.x, Ground(pl.c, yM) + 150f, pl.c.y), Quaternion.Euler(90f, 0f, 0f), pl.r * 1.05f));
                    foreach (var ps in poses) if (ps.name.StartsWith(pl.id + "_")) CityRefSpotsBridge.Shoot(dir, ps.name + "_on", ps.pos, ps.rot, ps.ortho);
                    world.DropAll();
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
            log.AppendLine(string.Format(inv, "SHOTS ON: {0} pictures; census round the six places (9 tiles each): single-object colliders {1}, inside surveyed paving {2}", poses.Count, objs, inPave));
            foreach (var l in census) log.AppendLine("  IN PAVING " + l);
            log.AppendLine("  plan: " + CityMeshes.SurveyLotStats.report + "; " + CityMeshes.MouthStats.Line());
            CityMeshes.SetSurveyLotsForTools(map, false);
            go = new GameObject("~slsShotsOff"); world = go.AddComponent<CityWorld>();
            try
            {
                foreach (var pl in places)
                {
                    world.EnsureRing(new Vector3(pl.c.x, 0f, pl.c.y), 1);
                    foreach (var ps in poses) if (ps.name.StartsWith(pl.id + "_")) CityRefSpotsBridge.Shoot(dir, ps.name + "_off", ps.pos, ps.rot, ps.ortho);
                    world.DropAll();
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
            Write();
        }

        internal static float Ground(Vector2 p, float yGuess)
        {
            Physics.SyncTransforms();
            return Physics.Raycast(new Vector3(p.x, yGuess + 60f, p.y), Vector3.down, out var h, 140f, ~0, QueryTriggerInteraction.Ignore) ? h.point.y : yGuess;
        }

        internal static CityHouses.Driveway NearestMouth(CityMap map, CityMeshes.Trims trims, Vector2 at, float reach, out int mi)
        {
            CityHouses.Driveway best = null; float bd = reach; mi = -1;
            for (int i = 0; i < CityMeshes.SurveyMouthCount; i++)
            {
                var m = CityMeshes.SurveyMouthForTools(i);
                var e0 = map.edges[m.edge]; var mp = e0.PointAt(Mathf.Clamp(m.s, 0f, e0.length));
                if ((mp - at).sqrMagnitude > (reach + 20f) * (reach + 20f)) continue;
                var d = CityMeshes.SurveyDriveForTools(map, trims, i);
                if (d == null) continue;
                float dd = Vector2.Distance(d.foot, at); if (dd < bd) { bd = dd; best = d; mi = i; }
            }
            return best;
        }
    }

    /// <summary>CityRefSpots' private shot helpers, reached from the suite.</summary>
    public static partial class CityRefSpots
    {
        internal static void NoonForSuite() => Noon();
        internal static void ShootForSuite(string dir, string name, Vector3 pos, Quaternion rot, float ortho) => Shoot(dir, name, pos, rot, ortho, 1280, 720);
    }
    internal static class CityRefSpotsBridge
    {
        internal static void Noon() => CityRefSpots.NoonForSuite();
        internal static void Shoot(string dir, string name, Vector3 pos, Quaternion rot, float ortho) => CityRefSpots.ShootForSuite(dir, name, pos, rot, ortho);
    }

    public static class SurveyLotSuitePlay
    {
        public static void Start()
        {
            CityPlayCheck.log = new StringBuilder(); CityPlayCheck.failures = 0;
            CityPlayCheck.roamIdx = TrackCatalog.IndexOf("Charlotte");
            var scenes = EditorBuildSettings.scenes;
            int si = CityPlayCheck.roamIdx >= 0 ? TrackCatalog.SceneIndex(CityPlayCheck.roamIdx) : -1;
            if (si < 0 || si >= scenes.Length || !File.Exists(scenes[si].path)) { SurveyLotSuite.log.AppendLine("FAIL Charlotte scene not built"); Finish(1); return; }
            EditorSceneManager.OpenScene(scenes[si].path);
            CityPlayCheck.PrimeRoam();
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }
        static void OnState(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            new GameObject("SurveyLotSuiteRunner").AddComponent<SurveyLotSuiteRunner>();
        }
        internal static void Finish(int code)
        {
            SurveyLotSuite.Write();
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }

    public class SurveyLotSuiteRunner : MonoBehaviour
    {
        float bornAt; bool done;
        static readonly CultureInfo inv = CultureInfo.InvariantCulture;
        static StringBuilder L => SurveyLotSuite.log;

        void Awake() { bornAt = Time.realtimeSinceStartup; DontDestroyOnLoad(gameObject); }
        void Update()
        {
            if (done || Time.realtimeSinceStartup - bornAt < 2400f) return;
            done = true; L.AppendLine("FAIL HUNG after 2400 s"); SurveyLotSuitePlay.Finish(1);
        }

        struct Mouth { public Vector2 foot, nrm; public float len, half; public int edge; public string what; }

        /// <summary>(round 3) Extra places chosen from the plan: two lots entered from a kerbed street (class 1-2, a
        /// walk on the mouth's side) and the two steepest surveyed driveways (land 8 m in against the road's edge).</summary>
        internal static List<(string id, Vector2 at)> ExtraPlaces(CityMap map, CityMeshes.Trims trims)
        {
            var outp = new List<(string, Vector2)>();
            int kerbed = 0; var hill = new List<(float slope, Vector2 at)>();
            int n = CityMeshes.SurveyMouthCount;
            for (int i = 0; i < n; i += 7)
            {
                var m = CityMeshes.SurveyMouthForTools(i);
                var d = CityMeshes.SurveyDriveForTools(map, trims, i); if (d == null) continue;
                var e = map.edges[m.edge]; bool lot = map.lots[m.poly].survey == 1;
                if (lot && kerbed < 2 && (e.cls == 1 || e.cls == 2) && m.half >= 3f && (m.flags & 1) == 0 && CityMeshes.PlannedWalkW(map, e, m.side, m.s) >= 1f && i % 3 == 0)
                { outp.Add(("kerbedLot" + (++kerbed), d.foot + d.nrm * 3f)); continue; }
                if (!lot && i % 5 == 0)
                {
                    var far = d.foot + d.nrm * 8f;
                    float dy = CityMeshes.LatticeAt(map, far.x, far.y) - CityMeshes.LatticeAt(map, d.foot.x, d.foot.y);
                    float sl = Mathf.Abs(dy) / 8f; if (sl >= 0.06f && sl <= 0.25f) hill.Add((sl, d.foot + d.nrm * 3f));
                }
            }
            hill.Sort((x, y) => y.slope.CompareTo(x.slope));
            for (int k = 0; k < Mathf.Min(2, hill.Count); k++) outp.Add(("hillHouse" + (k + 1) + string.Format(inv, "_{0:0}pct", hill[k].slope * 100f), hill[k].at));
            return outp;
        }

        IEnumerator Start()
        {
            yield return null; yield return new WaitForFixedUpdate(); yield return null;
            var mode = CityMode.Instance;
            if (mode == null || mode.player == null || mode.world == null || mode.world.Map == null) { L.AppendLine("FAIL no free-roam session"); done = true; SurveyLotSuitePlay.Finish(1); yield break; }
            var map = mode.world.Map;
            var trims = CityMeshes.ComputeTrims(map);
            var car = mode.player;
            // THE CAR UNDER ITS OWN CONTROLS (round 3): the player's input path - throttle, brake, steering - written each
            // physics step by a path follower; the player's own input and the stuck recovery off; nothing else touched
            foreach (var mb in car.GetComponents<MonoBehaviour>()) if (mb is PlayerCarInput || mb is StuckRecovery) mb.enabled = false;
            // (a held brake at a standstill selects reverse after 0.4 s: the first real drive went off backwards)
            car.allowReverse = false; car.currentGear = 1;
            // no traffic: run 6's drive into mallA was struck by a passing car and pushed 100 m off its line
            CityTraffic.Suspended = true; CityTraffic.Enabled = false;
            var hits = car.gameObject.GetComponent<SurveyLotPlayHits>() ?? car.gameObject.AddComponent<SurveyLotPlayHits>();
            var compF = typeof(CarController).GetField("suspensionCompression", BindingFlags.NonPublic | BindingFlags.Instance);
            L.AppendLine("\nREAL DRIVES " + DateTime.Now.ToString("HH:mm") + " (the car under its own controls: steering, throttle, brake; 18 km/h), tiles built live " + !CityTileCache.On + ", muted " + Environment.CommandLine.Contains("-psx-mute"));
            int fails = 0;
            bool control = Environment.GetEnvironmentVariable("PSX_SLS_CONTROL") != "0";
            foreach (bool on in control ? new[] { true, false } : new[] { true })
            {
                CityMeshes.SetSurveyLotsForTools(map, on);
                mode.world.DropAll();
                var plist = new List<(string id, Vector2 at)>();
                foreach (var pl in SurveyLotSuite.places) plist.Add((pl.id, pl.look));
                if (on) plist.AddRange(ExtraPlaces(map, trims));
                L.AppendLine(on ? "== ON: into the survey's mouth and out" : "== OFF (control): into the game's own nearest driveway or lot entrance and out");
                foreach (var pl in plist)
                {
                    Mouth m; bool found;
                    if (on)
                    {
                        var d = SurveyLotSuite.NearestMouth(map, trims, pl.at, 60f, out int mi);
                        found = d != null;
                        m = found ? new Mouth { foot = d.foot, nrm = d.nrm, len = d.len, half = Vector2.Distance(d.quad[0], d.quad[1]) * 0.5f, edge = d.edge,
                                                what = map.lots[CityMeshes.SurveyMouthForTools(mi).poly].survey == 2 ? "survey driveway" : "survey lot" } : default;
                    }
                    else found = OwnMouth(map, pl.at, out m);
                    if (!found) { L.AppendLine("  " + pl.id + ": none within 60 m"); continue; }
                    var e = map.edges[m.edge];
                    var travel = new Vector2(-m.nrm.y, m.nrm.x);
                    var lane = m.foot - m.nrm * Mathf.Min(1.8f, e.HalfMax * 0.5f);
                    var path = new List<Vector2>();
                    for (float k = -40f; k <= -7f; k += 1f) path.Add(lane + travel * k);
                    var c0 = lane - travel * 7f + m.nrm * 7f;
                    for (int k = 1; k <= 12; k++) { float a = k / 12f * Mathf.PI * 0.5f; path.Add(c0 - m.nrm * 7f * Mathf.Cos(a) + travel * 7f * Mathf.Sin(a)); }
                    var turnEnd = path[path.Count - 1];
                    float into = m.what.Contains("driveway") ? 3f : 10f;
                    for (float k = 1f; k <= into; k += 1f) path.Add(turnEnd + m.nrm * k);
                    for (int leg = 0; leg < 2; leg++)
                    {
                        // leg 0: in from the lane; leg 1: out, FORWARDS, from where leg 0 stopped turned round (the same
                        // line the other way: out of the mouth and back along the street)
                        var P = new List<Vector2>(path); if (leg == 1) P.Reverse();
                        var fwd0 = P[1] - P[0];
                        float y0 = SurveyLotSuite.Ground(P[0], e.YAt(Mathf.Clamp(0f, 0f, e.length)));
                        if (map.NearestRoadPoint(P[0], 15f, false, out int pe, out float ps, out _)) y0 = map.edges[pe].YAt(ps);
                        float t0 = Time.realtimeSinceStartup; bool ready = false;
                        while (Time.realtimeSinceStartup - t0 < 90f)
                        {
                            car.TeleportTo(new Vector3(P[0].x, y0 + 0.8f, P[0].y), Quaternion.LookRotation(new Vector3(fwd0.x, 0f, fwd0.y)));
                            bool all = true;
                            foreach (int k in new[] { 0, P.Count / 2, P.Count - 1 })
                                if (!Physics.Raycast(new Vector3(P[k].x, y0 + 40f, P[k].y), Vector3.down, 80f, ~0, QueryTriggerInteraction.Ignore)) all = false;
                            if (all) { ready = true; break; }
                            yield return null;
                        }
                        if (!ready) { L.AppendLine("  " + pl.id + ": FAIL no ground after 90 s"); fails++; break; }
                        if (leg == 1)
                        {
                            float yi = SurveyLotSuite.Ground(P[0], y0);
                            car.TeleportTo(new Vector3(P[0].x, yi + 0.8f, P[0].y), Quaternion.LookRotation(new Vector3(fwd0.x, 0f, fwd0.y)));
                        }
                        car.throttleInput = 0f; car.brakeInput = 1f; car.steerInput = 0f; car.handbrakeInput = false; car.currentGear = 1;
                        float tw = Time.time; while (Time.time - tw < 1.5f) yield return new WaitForFixedUpdate();
                        hits.hits.Clear();
                        var rb = car.Body;
                        var rec = new List<string>();
                        float prevVy = rb.linearVelocity.y, maxKick = 0f, maxLat = 0f, tStart = Time.time; int steps = 0, air = 0, worstStep = -1, idx = 0; bool arrived = false;
                        // measured from 6 m before the mouth (the turn's start) to the end
                        int measureFrom = leg == 0 ? Mathf.Max(0, P.Count - (12 + (int)into) - 6) : 0;
                        while (Time.time - tStart < 40f)
                        {
                            yield return new WaitForFixedUpdate();
                            float dt = Time.fixedDeltaTime;
                            var pos = new Vector2(rb.position.x, rb.position.z);
                            // nearest path point ahead of the last
                            float best = float.MaxValue; int bi = idx;
                            for (int k = idx; k < Mathf.Min(P.Count, idx + 12); k++) { float dd = (P[k] - pos).sqrMagnitude; if (dd < best) { best = dd; bi = k; } }
                            idx = bi; if (idx >= measureFrom) maxLat = Mathf.Max(maxLat, Mathf.Sqrt(best));
                            if (idx >= P.Count - 1 || (idx >= P.Count - 2 && Mathf.Sqrt(best) < 1f)) { arrived = true; break; }
                            int ti = Mathf.Min(P.Count - 1, idx + 3);
                            var to = P[ti] - pos; var f3 = car.transform.forward; var f2 = new Vector2(f3.x, f3.z).normalized;
                            float alpha = Vector2.SignedAngle(to.normalized, f2);   // + : target to the right
                            car.steerInput = Mathf.Clamp(alpha / 28f, -1f, 1f);
                            float left = (P.Count - 1 - idx);
                            float vt = left < 4f ? 6f : 18f, v = car.forwardSpeed * 3.6f;
                            car.throttleInput = Mathf.Clamp((vt - v) / 6f, 0f, 1f);
                            car.brakeInput = v > vt + 3f ? Mathf.Clamp((v - vt) / 10f, 0f, 1f) : 0f;
                            float vy = rb.linearVelocity.y; float kick = Mathf.Abs(vy - prevVy) / dt / 9.81f; prevVy = vy;
                            if (idx < measureFrom) continue;
                            int down = 0; var sb = new StringBuilder();
                            sb.AppendFormat(inv, "    step {0} path {1}/{2} v {3:0.0} km/h vy {4:+0.00;-0.00} kick {5:0.00} g |", steps, idx, P.Count, v, vy, kick);
                            var comp = compF != null ? (float[])compF.GetValue(car) : null;
                            for (int w = 0; w < 4; w++)
                            {
                                var wc = car.wheelContacts[w]; if (wc.grounded) down++;
                                string col = "-";
                                if (wc.grounded && Physics.Raycast(wc.point + Vector3.up * 0.6f, Vector3.down, out var h, 1.5f, ~0, QueryTriggerInteraction.Ignore))
                                    col = LayerMask.LayerToName(h.collider.gameObject.layer) + "/" + h.collider.name;
                                sb.AppendFormat(inv, " w{0} {1} y {2:0.000} {3} c {4:0.000} |", w, wc.grounded ? "on" : "AIR", wc.grounded ? wc.point.y : float.NaN, col, comp != null ? comp[w] : float.NaN);
                            }
                            if (down < 4) air++;
                            rec.Add(sb.ToString());
                            if (steps > 8 && kick > maxKick) { maxKick = kick; worstStep = rec.Count - 1; }
                            steps++;
                        }
                        car.throttleInput = 0f; car.brakeInput = 1f; car.steerInput = 0f;
                        bool ok = arrived && hits.hits.Count == 0 && maxKick < 0.5f && air == 0;
                        if (!ok && on) fails++;
                        L.AppendLine(string.Format(inv, "  {0} {1} {2} [{3}]: mouth e{4} '{5}', {6:0.0} m wide; {7} at 18 km/h on its own controls; {8} measured steps, a wheel in the air on {9}; hardest kick {10:0.00} g; furthest off the line {11:0.0} m; {12}; struck: {13}",
                            ok ? "ok  " : "FAIL", pl.id, leg == 0 ? "IN " : "OUT", m.what, m.edge, e.name, 2f * m.half, leg == 0 ? "in from the lane" : "out forwards", steps, air, maxKick, maxLat,
                            arrived ? "arrived" : "DID NOT ARRIVE in 40 s", hits.hits.Count == 0 ? "nothing" : string.Join(", ", hits.hits)));
                        if (worstStep >= 0 && maxKick >= 0.3f)
                            for (int k = Mathf.Max(0, worstStep - 5); k <= Mathf.Min(rec.Count - 1, worstStep + 3); k++) L.AppendLine(rec[k]);
                        int fa = rec.FindIndex(x => x.Contains("AIR"));
                        if (fa >= 0 && Mathf.Abs(fa - worstStep) > 5) for (int k = Mathf.Max(0, fa - 2); k <= Mathf.Min(rec.Count - 1, fa + 1); k++) L.AppendLine(rec[k]);
                        SurveyLotSuite.Write();
                        float ts = Time.time; while (Time.time - ts < 1f) yield return new WaitForFixedUpdate();
                    }
                }
            }
            L.AppendLine(fails == 0 ? "\nREAL DRIVES ON OK" : "\n" + fails + " ON DRIVE FAILURE(S)");
            done = true;
            SurveyLotSuitePlay.Finish(0);
        }

        /// <summary>The game's own way in nearest the point (switch off): a house's driveway, else a lot entrance of the map.</summary>
        static bool OwnMouth(CityMap map, Vector2 at, out Mouth m)
        {
            m = default; float bd = 60f; bool found = false;
            var list = new List<CityHouses.Driveway>();
            CityHouses.DrivewaysNearBound(map, at - Vector2.one * 70f, at + Vector2.one * 70f, list);
            foreach (var d in list)
            {
                if (d.toLot || d.owner < 0) continue;
                float dd = Vector2.Distance(d.foot, at); if (dd >= bd) continue;
                bd = dd; found = true; m = new Mouth { foot = d.foot, nrm = d.nrm, len = d.len, half = CityHouses.DriveW * 0.5f, edge = d.edge, what = "game driveway" };
            }
            if (map.lotEntrances != null)
                foreach (var en in map.lotEntrances)
                {
                    var e = map.edges[en.edge]; float s = Mathf.Clamp(en.s, 0f, e.length);
                    var p = e.PointAt(s); if ((p - at).sqrMagnitude > bd * bd) continue;
                    var left = LineModel.SectionLeft(e, s); LineModel.Extents(e, s, out float eM, out float eP);
                    var nrm = left * en.side; var foot = p + nrm * (en.side > 0 ? eP : eM);
                    float dd = Vector2.Distance(foot, at); if (dd >= bd) continue;
                    bd = dd; found = true; m = new Mouth { foot = foot, nrm = nrm, len = 6f, half = en.half, edge = en.edge, what = "map lot entrance" };
                }
            return found;
        }
    }
}
