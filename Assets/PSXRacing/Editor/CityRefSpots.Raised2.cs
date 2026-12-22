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
    /// <summary>
    /// RAISED (2026-12-21): medians, curbs, barriers and walls that keep one height (PSX_CITY_RAISED2), OFF | ON in one run.
    /// Both sides are built live by this code (run with PSX_TILECACHE=0); the switch alone differs.
    ///   PSX_R2_PHASES   "audit,shots" (default both)
    ///   PSX_R2_DIR      the output folder
    ///   PSX_R2_PLACES   "id,x,z,edge,metres;..." instead of the twelve
    /// audit: CityAudit.RunDrive over the places' own edges (BLUNT, rail ends, steps, holes, invisible colliders):
    ///        city_drive_OFF.txt / city_drive_ON.txt. shots: the twelve places from the driver's seat, the PC picture
    ///        (PCLook: needs PSX_PROFILE=PC PSX_HD=1 PSX_CAR_HD=1 PSX_TEX=enhanced PSX_PC_CONTENT=1, no -nographics),
    ///        1916 x 1027, and what each side costs (triangles, colliders, build time).
    ///   -executeMethod PSXRacing.EditorTools.CityRefSpots.RunRaised2
    /// </summary>
    public static partial class CityRefSpots
    {
        /// <summary>A place: where the raised thing stands, on whose edge, how many metres before it the driver sits, and what it is.</summary>
        internal struct R2Place { public string id; public Vector2 at; public int edge; public float before; public string what; }

        /// <summary>The steepest slopes of the census along the Uptown loop, one or two of each kind.</summary>
        internal static readonly R2Place[] R2Twelve =
        {
            new R2Place { id = "01_NDavidson",   at = new Vector2(-1150.8f, 4884.6f), edge = 14135, before = 22f, what = "parapet past its bridge" },
            new R2Place { id = "02_SCollege",    at = new Vector2(-2927.3f, 4046.4f), edge = 16821, before = 22f, what = "parapet past its bridge" },
            new R2Place { id = "03_NCaldwell",   at = new Vector2(-1165.9f, 5017.4f), edge = 2374,  before = 22f, what = "parapet past its bridge" },
            new R2Place { id = "04_SouthBlvd",   at = new Vector2(-2581.9f, 3870.6f), edge = 13510, before = 22f, what = "parapet past its bridge" },
            new R2Place { id = "05_EMorehead",   at = new Vector2(-2900.5f, 3868.1f), edge = 2961,  before = 22f, what = "parapet past its bridge" },
            new R2Place { id = "06_I277_US74",   at = new Vector2(-1338.1f, 3963.5f), edge = 2377,  before = 26f, what = "parapet past its bridge, freeway" },
            new R2Place { id = "07_STryon",      at = new Vector2(-2918.3f, 4206.5f), edge = 2225,  before = 22f, what = "parapet past its bridge" },
            new R2Place { id = "08_I277_gore",   at = new Vector2(-1573.8f, 5371.2f), edge = 2321,  before = 20f, what = "gore nose on a deck" },
            new R2Place { id = "09_Davidson_nose", at = new Vector2(-1125.7f, 4895.4f), edge = 14131, before = 16f, what = "gore nose on a deck" },
            new R2Place { id = "10_I277_median", at = new Vector2(-1048.0f, 4340.5f), edge = 2154,  before = 22f, what = "median barrier's end facing traffic" },
            new R2Place { id = "11_W12th",       at = new Vector2(-1899.8f, 5764.3f), edge = 333,   before = 14f, what = "curbed median's end" },
            new R2Place { id = "12_I277_cutwall", at = new Vector2(-1147.6f, 4086.7f), edge = 2154, before = 14f, what = "cut's retaining wall end" },
        };

        internal static R2Place[] R2PlacesWanted()
        {
            string s = System.Environment.GetEnvironmentVariable("PSX_R2_PLACES");
            if (string.IsNullOrEmpty(s)) return R2Twelve;
            var inv = CultureInfo.InvariantCulture; var l = new List<R2Place>();
            foreach (var p in s.Split(';'))
            {
                var q = p.Split(',');
                if (q.Length < 4) continue;
                l.Add(new R2Place { id = q[0].Trim(), at = new Vector2(float.Parse(q[1], inv), float.Parse(q[2], inv)), edge = int.Parse(q[3].Trim().TrimStart('e')),
                                    before = q.Length > 4 ? float.Parse(q[4], inv) : 22f, what = "" });
            }
            return l.ToArray();
        }

        /// <summary>A point of the road a driver meets: where, which way, on whose edge.</summary>
        internal struct R2Way { public Vector2 p, t; public float y; public int edge; public float s; public int dir; }

        /// <summary>The road from <paramref name="back"/> metres before a place to <paramref name="ahead"/> metres past it, a point a
        /// metre, in the direction the traffic beside the raised thing runs (one-way: the road's; two-way: the lane on its side),
        /// over the nodes by the straightest road on.</summary>
        internal static List<R2Way> R2Road(CityMap map, R2Place pl, float back, float ahead)
        {
            var e0 = map.edges[pl.edge]; float bs = 0f, bd = 1e9f;
            for (float s = 0f; s <= e0.length; s += 0.5f) { float d = Vector2.Distance(e0.PointAt(s), pl.at); if (d < bd) { bd = d; bs = s; } }
            var tt = e0.TangentAt(bs).normalized;
            float lat = Vector2.Dot(pl.at - e0.PointAt(bs), new Vector2(tt.y, -tt.x));
            int dr = e0.oneway || lat >= 0f ? 1 : -1;
            var before = R2Walk(map, e0, bs, dr, back, true); var after = R2Walk(map, e0, bs, dr, ahead, false);
            before.Reverse();
            before.AddRange(after.Skip(1));
            return before;
        }

        static List<R2Way> R2Walk(CityMap map, CityMap.Edge e, float s, int dir, float metres, bool backward)
        {
            var l = new List<R2Way>(); int step = backward ? -1 : 1;
            for (float m = 0f; ; m += 1f)
            {
                var t = e.TangentAt(Mathf.Clamp(s, 0f, e.length)).normalized * dir;
                l.Add(new R2Way { p = e.PointAt(s), t = t, y = e.YAt(s), edge = e.index, s = s, dir = dir });
                if (m >= metres) return l;
                s += dir * step;
                if (s >= 0f && s <= e.length) continue;
                float over = s < 0f ? -s : s - e.length;
                bool atA = s < 0f; int node = atA ? e.a : e.b;
                CityMap.Edge best = null; int bdir = 1; float bdot = 0.5f;
                foreach (int oi in map.nodeEdges[node])
                {
                    var o = map.edges[oi]; if (o == e) continue;
                    // the road that carries the same travel through the node
                    for (int end = 0; end < 2; end++)
                    {
                        if ((end == 0 ? o.a : o.b) != node) continue;
                        int od = (end == 0) == !backward ? 1 : -1;
                        if (o.oneway && od < 0) continue;
                        float dt = Vector2.Dot(o.TangentAt(end == 0 ? 0f : o.length).normalized * od, t);
                        if (dt > bdot) { bdot = dt; best = o; bdir = od; }
                    }
                }
                if (best == null) return l;
                bool enterAtA = best.a == node && (bdir > 0) == !backward;
                e = best; dir = bdir; s = enterAtA ? Mathf.Min(over, e.length) : Mathf.Max(0f, e.length - over);
            }
        }

        /// <summary>The driver's lane beside the place: metres right of the road's line.</summary>
        internal static float R2Lane(CityMap.Edge e) => e.oneway ? 0f : 0.25f * e.width;

        public static void RunRaised2()
        {
            var log = new StringBuilder("RAISED2 " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\n"); int code = 0;
            string dir = System.Environment.GetEnvironmentVariable("PSX_R2_DIR"); if (string.IsNullOrEmpty(dir)) dir = "raised2";
            Directory.CreateDirectory(dir);
            string phases = System.Environment.GetEnvironmentVariable("PSX_R2_PHASES"); if (string.IsNullOrEmpty(phases)) phases = "audit,shots";
            bool was = CityMeshes.Raised2On;
            void Save() => File.WriteAllText(Path.Combine(dir, "raised2.txt"), log.ToString());
            try
            {
                if (phases.Contains("audit")) { R2Audit(dir, log); Save(); }
            }
            catch (System.Exception ex) { log.AppendLine("AUDIT EXCEPTION " + ex); Debug.LogException(ex); code = 1; }
            try
            {
                if (phases.Contains("shots")) R2Shots(dir, log, Save);
            }
            catch (System.Exception ex) { log.AppendLine("SHOTS EXCEPTION " + ex); Debug.LogException(ex); code = 1; }
            CityMeshes.Raised2On = was;
            Save(); Debug.Log("[RAISED2]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static void R2Audit(string dir, StringBuilder log)
        {
            var map = CityMap.Get();
            var edges = new HashSet<int>();
            foreach (var pl in R2PlacesWanted()) foreach (var w in R2Road(map, pl, 60f, 60f)) edges.Add(w.edge);
            System.Environment.SetEnvironmentVariable("PSX_DRIVE_EDGES", string.Join(",", edges));
            foreach (var (k, v) in new[] { ("PSX_DRIVE_RAILBOX", "0"), ("PSX_DRIVE_BARRIERS", "0") })
                if (string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable(k))) System.Environment.SetEnvironmentVariable(k, v);
            if (string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("PSX_DRIVE_BOX"))) System.Environment.SetEnvironmentVariable("PSX_DRIVE_INVIS", "0");
            string root = Directory.GetParent(Application.dataPath).FullName;
            foreach (bool on in new[] { false, true })
            {
                CityMeshes.Raised2On = on;
                var t0 = System.DateTime.Now;
                CityAudit.RunDrive();
                string to = Path.Combine(dir, on ? "city_drive_ON.txt" : "city_drive_OFF.txt");
                File.Copy(Path.Combine(root, "city_drive.txt"), to, true);
                log.AppendLine($"drive audit {(on ? "ON " : "OFF")} over {edges.Count} edges, {(System.DateTime.Now - t0).TotalSeconds:0} s:");
                foreach (var l in File.ReadAllLines(to))
                    if (l.Contains("FAIL") || l.Contains("RAIL ENDS") || l.Contains("BLUNT") || l.StartsWith("CITY AUDIT")) log.AppendLine("  " + (l.Length > 260 ? l.Substring(0, 260) : l));
            }
        }

        static void R2Shots(string dir, StringBuilder log, System.Action save)
        {
            var def = TrackCatalog.At(TrackCatalog.IndexOf("Charlotte"));
            if (!PSXScreenshotTool.Open(def, out var cam, out var player)) throw new System.Exception("Charlotte did not open");
            int pc = System.Array.IndexOf(QualitySettings.names, "PC"); if (pc >= 0) QualitySettings.SetQualityLevel(pc, true);
            var world = Object.FindAnyObjectByType<CityWorld>(); var map = CityMap.Get();
            var sun = NightLookShots.FindSun();
            var dressing = Object.FindAnyObjectByType<SeasonDress>();
            var globals = Object.FindAnyObjectByType<PSXGlobals>();
            var places = R2PlacesWanted(); bool tier = false;
            if (player != null) player.gameObject.SetActive(false);   // no car in the frame
            foreach (var pl in places)
            {
                var road = R2Road(map, pl, pl.before, 40f);
                var w = road[0]; var e = map.edges[w.edge];
                var right = new Vector2(w.t.y, -w.t.x); var p = w.p + right * R2Lane(e);
                int k25 = Mathf.Min(25, road.Count - 1);
                var ahead = road[k25].p + new Vector2(road[k25].t.y, -road[k25].t.x) * R2Lane(map.edges[road[k25].edge]);
                foreach (bool on in new[] { false, true })
                {
                    CityMeshes.Raised2On = on;
                    world.DropAll();
                    var at = new Vector3(p.x, w.y, p.y);
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    world.EnsureRing(at, 1); double ms = sw.Elapsed.TotalMilliseconds;
                    long tris = 0, colTris = 0;
                    foreach (var mf in world.GetComponentsInChildren<MeshFilter>(true)) if (mf.sharedMesh != null) for (int q = 0; q < mf.sharedMesh.subMeshCount; q++) tris += mf.sharedMesh.GetIndexCount(q) / 3;
                    foreach (var mc in world.GetComponentsInChildren<MeshCollider>(true)) if (mc.sharedMesh != null) for (int q = 0; q < mc.sharedMesh.subMeshCount; q++) colTris += mc.sharedMesh.GetIndexCount(q) / 3;
                    world.EnsureRing(at, 2);
                    if (!tier) { tier = true; PCLook.On(log); }
                    RaceHandoff.CalendarDay = 0; TimeOfDay.Apply(TimeOfDay.Noon, sun);
                    if (globals != null) globals.Apply();
                    NightGlow.PreviewAll(false);
                    SetDress(dressing, world, (int)Season.Summer);
                    float y = w.y;
                    if (Physics.Raycast(new Vector3(p.x, w.y + 2.5f, p.y), Vector3.down, out var hit, 6f, 1 << CityWorld.RoadLayer, QueryTriggerInteraction.Ignore)) y = hit.point.y;
                    var eye = new Vector3(p.x, y + 1.15f, p.y);
                    var look = new Vector3(ahead.x, road[k25].y + 0.9f, ahead.y);
                    cam.fieldOfView = 62f; cam.farClipPlane = Mathf.Max(cam.farClipPlane, 1500f);
                    cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye));
                    PCLook.Trees(cam, world, at);
                    SunShadows.RenderFor(cam);
                    var tex = PCLook.Shot(cam, 1916, 1027);
                    File.WriteAllBytes(Path.Combine(dir, pl.id + (on ? "_NEW" : "_OLD") + ".jpg"), tex.EncodeToJPG(92));
                    Object.DestroyImmediate(tex);
                    log.AppendLine($"  {pl.id} {(on ? "NEW" : "OLD")} ({pl.what}) e{w.edge} '{e.name}' s {w.s:0} eye {eye}: nine tiles {ms:0} ms, {tris} triangles drawn, {colTris} in colliders, HD live on {TextureHD.Applied} materials");
                }
                save();
            }
        }
    }
}
