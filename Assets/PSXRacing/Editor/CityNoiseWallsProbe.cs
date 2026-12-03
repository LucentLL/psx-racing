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
    /// NOISE WALLS (2026-12-01): the proof of CityNoiseWalls in edit mode.
    ///   -executeMethod PSXRacing.EditorTools.CityNoiseWallsProbe.Run   (no -nographics)
    ///   PSX_NW_WALLS=id,id,...   the OSM walls to stand beside (default: the I-77 walls); each gets a pose on the
    ///                            nearest motorway carriageway at its middle drawn post, heading with the traffic
    ///   PSX_NW_POSES=file        extra rows "id x z heading" (tab separated)
    /// Writes (sandbox root): nw_probe.txt (the census of every wall, the poses, the tile identity check: five
    /// tiles with no wall built OLD and NEW, every mesh's vertex and triangle count and a position hash; the
    /// brightness of the wall against the city's concrete barrier in the same frame), and
    /// Screenshots/nw/&lt;id&gt;_&lt;view&gt;_&lt;OLD|NEW&gt;.png: cockpit at noon, dusk and night (headlamps), chase at noon, a plan.
    /// </summary>
    public static class CityNoiseWallsProbe
    {
        static readonly CultureInfo inv = CultureInfo.InvariantCulture;

        static void Dress()
        {
            var sd = Object.FindAnyObjectByType<SeasonDress>();
            if (sd == null) return;
            var reg = typeof(SeasonDress).GetMethod("Register", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            reg?.Invoke(sd, null);
            sd.Apply(Seasons.CurrentDress);
        }

        static string MeshSig(Mesh m)
        {
            if (m == null) return "null";
            var v = m.vertices;
            long h = 17;
            foreach (var p in v) h = h * 31 + Mathf.RoundToInt(p.x * 1000f) * 7 + Mathf.RoundToInt(p.y * 1000f) * 13 + Mathf.RoundToInt(p.z * 1000f);
            int tris = 0;
            for (int s = 0; s < m.subMeshCount; s++) tris += (int)m.GetIndexCount(s) / 3;
            return $"{v.Length}v {tris}t #{h & 0xFFFFFFFF:X8}";
        }

        static readonly string[] MeshNames = { "ground", "roads", "barriers", "kerbs", "water", "banks", "buildings", "buildingCollider", "lampPosts", "guardrails", "structure", "medianPlants", "noiseWalls" };
        static Mesh M(CityMeshes.TileMeshes tm, int i)
        {
            switch (i)
            {
                case 0: return tm.ground; case 1: return tm.roads; case 2: return tm.barriers; case 3: return tm.kerbs;
                case 4: return tm.water; case 5: return tm.banks; case 6: return tm.buildings; case 7: return tm.buildingCollider;
                case 8: return tm.lampPosts; case 9: return tm.guardrails; case 10: return tm.structure; case 11: return tm.medianPlants;
                default: return tm.noiseWalls;
            }
        }

        public static void Run()
        {
            string root = Directory.GetParent(Application.dataPath).FullName;
            string dir = Path.Combine(root, "Screenshots", "nw");
            Directory.CreateDirectory(dir);
            var log = new StringBuilder($"NOISE WALLS PROBE {System.DateTime.Now:yyyy-MM-dd HH:mm}\n");
            PSXScreenshotTool.HeightOverride = 1080;
            int code = 0;
            try
            {
                var def = TrackCatalog.At(TrackCatalog.IndexOf("Charlotte"));
                if (def.id != "Charlotte" || !PSXScreenshotTool.Open(def, out var cam, out var player)) throw new System.Exception("Charlotte did not open");
                var world = Object.FindAnyObjectByType<CityWorld>();
                var map = CityMap.Get();
                if (world == null || map == null) throw new System.Exception("no CityWorld / city data");
                log.Append($"tile cache {(CityTileCache.Enabled ? "ON" : "off")}\n");
                log.Append(CityNoiseWalls.Census(map));

                // ---- the tile identity check: OLD and NEW builds of tiles with no wall, and of wall tiles
                var wallTiles = new HashSet<(int, int)>();
                foreach (var w in CityNoiseWalls.Walls)
                    for (int k = 0; k < w.panels; k++)
                        if (w.clear[k]) wallTiles.Add((Mathf.FloorToInt(w.post[k].x / CityMeshes.TileSize), Mathf.FloorToInt(w.post[k].y / CityMeshes.TileSize)));
                // (the world's trims and building table are made on its first tile)
                {
                    var f = wallTiles.First();
                    world.EnsureRing(new Vector3((f.Item1 + 0.5f) * CityMeshes.TileSize, 0f, (f.Item2 + 0.5f) * CityMeshes.TileSize), 0);
                    world.DropAll();
                    if (world.NodeTrims == null) throw new System.Exception("no trims after a tile");
                }
                var plain = new List<(int, int)>();
                foreach (var t in wallTiles.OrderBy(t => t.Item1 * 1000 + t.Item2))
                    foreach (var n in new[] { (t.Item1 + 1, t.Item2), (t.Item1 - 1, t.Item2), (t.Item1, t.Item2 + 1), (t.Item1, t.Item2 - 1) })
                        if (!wallTiles.Contains(n) && !plain.Contains(n) && plain.Count < 5) plain.Add(n);
                var withWall = wallTiles.OrderBy(t => t.Item1 * 1000 + t.Item2).Take(2).ToList();
                log.Append("TILE IDENTITY (OLD = PSX_CITY_NOISEWALLS=0, NEW = on; every mesh: vertices, triangles, position hash)\n");
                int same = 0, diff = 0;
                foreach (var (tx, tz) in plain.Concat(withWall))
                {
                    bool hasWall = wallTiles.Contains((tx, tz));
                    CityNoiseWalls.On = false;
                    var a = CityMeshes.Build(map, world.NodeTrims, world.Buildings, tx, tz);
                    var sa = Enumerable.Range(0, MeshNames.Length).Select(i => MeshSig(M(a, i))).ToArray();
                    CityNoiseWalls.On = true;
                    int statTris0 = CityNoiseWalls.StatTris; double ms0 = CityNoiseWalls.StatMs;
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    var b = CityMeshes.Build(map, world.NodeTrims, world.Buildings, tx, tz);
                    double buildMs = clock.Elapsed.TotalMilliseconds;
                    var sb2 = Enumerable.Range(0, MeshNames.Length).Select(i => MeshSig(M(b, i))).ToArray();
                    log.Append($"  tile {tx} {tz} ({(hasWall ? "HAS WALL" : "no wall")}), whole build {buildMs:0} ms, walls {CityNoiseWalls.StatMs - ms0:0.00} ms {CityNoiseWalls.StatTris - statTris0} tris\n");
                    for (int i = 0; i < MeshNames.Length; i++)
                    {
                        bool eq = sa[i] == sb2[i];
                        if (i < MeshNames.Length - 1) { if (eq) same++; else diff++; }
                        log.Append($"    {MeshNames[i],-16} OLD {sa[i],-28} NEW {sb2[i],-28} {(eq ? "same" : "DIFFERENT")}\n");
                    }
                }
                log.Append($"  existing meshes identical OLD | NEW: {same}, different: {diff}\n");

                // (12-03) THE CITY-WIDE COUNTS over all 44 ways, OLD (the 12-01 walls) | NEW (this round)
                if (System.Environment.GetEnvironmentVariable("PSX_NW_LAMPS") != "0")
                {
                    CityNoiseWalls.On = true;
                    foreach (bool nw in new[] { false, true })
                    {
                        string tag = nw ? "NEW" : "OLD";
                        CityNoiseWalls.LampsOn = nw; CityNoiseWalls.JoinsOn = nw; CityNoiseWalls.PanelLook = nw;
                        CityMeshes.NoiseWallLampsOnBarrier = 0; CityMeshes.NoiseWallLampsInFront = 0;
                        int behindSh = 0, behindSb = 0, inWall = 0, lampsNear = 0, lampsAll = 0, onBarrier = 0, servesBehind = 0, looseBehind = 0;
                        var behindList = new StringBuilder();
                        var clock = System.Diagnostics.Stopwatch.StartNew();
                        foreach (var (tx, tz) in wallTiles)
                        {
                            var tm = CityMeshes.Build(map, world.NodeTrims, world.Buildings, tx, tz);
                            foreach (var l in tm.lamps)
                            {
                                var f = new Vector2(l.foot.x + tm.origin.x, l.foot.z + tm.origin.z);
                                if (Mathf.FloorToInt(f.x / CityMeshes.TileSize) != tx || Mathf.FloorToInt(f.y / CityMeshes.TileSize) != tz) continue;
                                lampsAll++;
                                bool isBehind = false, isNear = false, isIn = false, isOn = false, isBack = false, isLoose = false; int kindB = -1;
                                foreach (var w in CityNoiseWalls.Walls)
                                {
                                    if (f.x < w.min.x - 20f || f.x > w.max.x + 20f || f.y < w.min.y - 20f || f.y > w.max.y + 20f) continue;
                                    for (int k = 0; k < w.panels; k++)
                                    {
                                        if (!w.clear[k]) continue;
                                        Vector2 a = w.post[k], d = w.post[k + 1] - a;
                                        float t = Vector2.Dot(f - a, d) / Mathf.Max(d.sqrMagnitude, 1e-6f);
                                        if (t < -0.05f || t > 1.05f) continue;
                                        var q = a + d * Mathf.Clamp01(t);
                                        float dist = (f - q).magnitude;
                                        if (dist > 6f) continue;
                                        isNear = true;
                                        var front = new Vector2(-d.y, d.x).normalized * w.side;
                                        float sd = Vector2.Dot(f - q, front);
                                        // the pole is 0.2 m square: in the wall when its centre is within 0.2 m of the panel's middle line
                                        // behind = on the wall's back AND its arm reaching toward the wall (a lamp of the
                                        // walled road); a lamp behind whose arm reaches away serves a road behind the wall
                                        var armDir = new Vector2(l.head.x - l.foot.x, l.head.z - l.foot.z);
                                        // (and its head out over the wall's front: a head still behind the wall lights the back)
                                        var headP = new Vector2(l.head.x + tm.origin.x, l.head.z + tm.origin.z);
                                        bool servesFront = (armDir.sqrMagnitude < 0.01f || Vector2.Dot(armDir, front) > 0f) && Vector2.Dot(headP - q, front) > 0f;
                                        if (Mathf.Abs(sd) < CityNoiseWalls.PanelT * 0.5f + 0.1f) isIn = true;
                                        else if (sd < 0f && servesFront) { isBehind = true; kindB = w.kind; if (nw && behindList.Length < 3500) behindList.Append(string.Format(inv, "      (w{0} panel {1}/{2} t {3:0.00}: foot {4:0.00} m behind, head {5:0.00} m in front, arm {6:0.0} m)\n", w.id, k, w.panels, t, -sd, Vector2.Dot(headP - q, front), armDir.magnitude)); }
                                        else if (sd < 0f) { isBack = true; if (armDir.sqrMagnitude < 0.01f || Vector2.Dot(armDir, front) > 0f) { isLoose = true; kindB = w.kind; } }
                                        else if (w.kind == CityNoiseWalls.KindShoulder && sd < 0.45f) isOn = true;
                                    }
                                }
                                if (isNear) lampsNear++;
                                if (isBack && !isBehind && !isIn) servesBehind++;
                                if (isLoose && !isBehind && !isIn) { looseBehind++; if (behindList.Length < 3500) behindList.Append(string.Format(inv, "    arm-toward-wall but head behind it {0} ({1:0.0}, {2:0.0}) arm {3:0.0} m {4}\n", tag, f.x, f.y, new Vector2(l.head.x - l.foot.x, l.head.z - l.foot.z).magnitude, kindB == CityNoiseWalls.KindShoulder ? "shoulder" : "set-back")); }
                                if (isIn) inWall++;
                                else if (isBehind) { if (kindB == CityNoiseWalls.KindShoulder) behindSh++; else behindSb++; if (behindList.Length < 2500) behindList.Append(string.Format(inv, "    behind {0} ({1:0.0}, {2:0.0}) height {3:0.0} {4}\n", tag, f.x, f.y, l.height, kindB == CityNoiseWalls.KindShoulder ? "shoulder" : "set-back")); }
                                if (isOn) onBarrier++;
                            }
                        }
                        log.Append($"COUNT LAMPS {tag}: {lampsAll} lamp posts in the {wallTiles.Count} wall tiles, {lampsNear} within 6 m of a drawn wall; BEHIND a shoulder wall {behindSh}, BEHIND a set-back wall {behindSb}, THROUGH a wall {inWall}; on a shoulder wall's barrier {onBarrier} (moved onto a barrier {CityMeshes.NoiseWallLampsOnBarrier}, moved in front of a set-back wall {CityMeshes.NoiseWallLampsInFront}); behind a wall but lighting a road behind it (arm away, or head still behind the wall; not counted) {servesBehind}, of them arm toward the wall {looseBehind};{clock.Elapsed.TotalSeconds:0} s\n");
                        log.Append(behindList);
                    }
                    // THE ENDS AND JOINS, and walls through a solid
                    foreach (bool nw in new[] { false, true })
                    {
                        string tag = nw ? "NEW" : "OLD";
                        CityNoiseWalls.JoinsOn = nw;
                        int runEnds = 0, joins = 0, joinSteps = 0, notch = 0, daylight = 0, panelsAll = 0, inBuilding = 0, nearDeck = 0, crossWall = 0;
                        var stepList = new StringBuilder();
                        foreach (var w in CityNoiseWalls.Walls)
                        {
                            for (int k = 0; k < w.panels; k++)
                            {
                                if (!w.clear[k]) continue;
                                panelsAll++;
                                CityNoiseWalls.ProbePanel(map, world.NodeTrims, world.Buildings, w, k, out float bot, out float top, out float latMin, out _);
                                if (latMin < bot - 0.01f) daylight++;
                                for (int q = 0; q <= 4; q++)
                                {
                                    var p = Vector2.Lerp(w.post[k], w.post[k + 1], q * 0.25f);
                                    if (!map.FootprintClear(p, 0.15f)) { inBuilding++; break; }
                                }
                                for (int q = 0; q <= 4; q++)
                                    if (CityNoiseWalls.DeckWithin(map, Vector2.Lerp(w.post[k], w.post[k + 1], q * 0.25f), 1.5f)) { nearDeck++; break; }
                                // another wall's drawn panel crossing this one (each pair once)
                                foreach (var v in CityNoiseWalls.Walls)
                                {
                                    if (v.id <= w.id || v.max.x < w.min.x || v.min.x > w.max.x || v.max.y < w.min.y || v.min.y > w.max.y) continue;
                                    for (int j = 0; j < v.panels; j++)
                                        if (v.clear[j] && Cross(w.post[k], w.post[k + 1], v.post[j], v.post[j + 1])) crossWall++;
                                }
                            }
                            for (int k = 0; k <= w.panels; k++)
                            {
                                if (!CityNoiseWalls.RunEnd(w, k)) continue;
                                runEnds++;
                                if (!CityNoiseWalls.Joined(map, w, k)) continue;
                                joins++;
                                int mine = k < w.panels && w.clear[k] ? k : k - 1;
                                CityNoiseWalls.ProbePanel(map, world.NodeTrims, world.Buildings, w, mine, out _, out float topA, out _, out float gA);
                                // the other run's nearest drawn post and its panel
                                float best = 1e9f; CityNoiseWalls.Wall ob = null; int oq = -1;
                                foreach (var v in CityNoiseWalls.Walls)
                                    for (int q = 0; q <= v.panels; q++)
                                    {
                                        if (v == w && Mathf.Abs(q - k) <= 1) continue;
                                        bool drawn = (q > 0 && v.clear[q - 1]) || (q < v.panels && v.clear[q]);
                                        if (!drawn) continue;
                                        float dd = (v.post[q] - w.post[k]).sqrMagnitude;
                                        if (dd < best) { best = dd; ob = v; oq = q; }
                                    }
                                if (ob == null) continue;
                                int theirs = oq < ob.panels && ob.clear[oq] ? oq : oq - 1;
                                CityNoiseWalls.ProbePanel(map, world.NodeTrims, world.Buildings, ob, theirs, out _, out float topB, out _, out _);
                                float hA = topA - gA;
                                bool stepped = Mathf.Abs(topA - topB) > CityNoiseWalls.StepM + 0.05f;
                                if (stepped) { joinSteps++; if (stepList.Length < 1500) stepList.Append(string.Format(inv, "    step w{0} post {1} ({2:0.0}, {3:0.0}) {4:0.00} m vs w{5}\n", w.id, k, w.post[k].x, w.post[k].y, topA - topB, ob.id)); }
                                float fullH = (w.tagH > 0.5f ? w.tagH : w.kind == CityNoiseWalls.KindShoulder ? CityNoiseWalls.ShoulderPanelH : CityNoiseWalls.SetBackPanelH)
                                              + (w.kind == CityNoiseWalls.KindShoulder ? CityNoiseWalls.BarH : 0f);
                                if (hA < 0.8f * fullH) notch++;   // the end panel stepped down where it meets another run
                            }
                        }
                        log.Append($"COUNT ENDS {tag}: {runEnds} run ends, every one a closed end post (box with a top) and on the shoulder a capped barrier (by construction: EmitPost at every drawn post, EmitBarrier's end caps); JOINS (a run end within {CityNoiseWalls.JoinM} m of another run) {joins}: notched (60 % end panels meeting) {notch}, top step > {CityNoiseWalls.StepM + 0.05f:0.00} m {joinSteps}; DAYLIGHT (bare lattice under a panel's bottom at 9 stations) {daylight} of {panelsAll} panels\n");
                        log.Append(stepList);
                        log.Append($"COUNT SOLIDS {tag}: panels with a building footprint within 0.15 m {inBuilding}; within 1.5 m (plan) of a deck or bridge {nearDeck}; crossing another wall {crossWall}\n");
                    }
                    CityNoiseWalls.LampsOn = true; CityNoiseWalls.JoinsOn = true; CityNoiseWalls.PanelLook = true;
                }

                // ---- the poses
                var poses = new List<(string id, Vector2 p, float hdg)>();
                var ends = new Dictionary<string, (Vector2 at, Vector2 u, Vector2 front)>();
                wallAt.Clear();
                string ids = System.Environment.GetEnvironmentVariable("PSX_NW_WALLS");
                if (string.IsNullOrWhiteSpace(ids)) ids = "839701960,1486202849,837691866,1313073752";
                foreach (var tok in ids.Split(','))
                {
                    if (!long.TryParse(tok.Trim(), out long id)) continue;
                    var w = CityNoiseWalls.Walls.FirstOrDefault(q => q.id == id);
                    if (w == null) { log.Append($"  wall {id}: not in the data\n"); continue; }
                    var drawn = Enumerable.Range(0, w.panels).Where(k => w.clear[k]).ToList();
                    if (drawn.Count == 0) { log.Append($"  wall {id}: nothing drawn\n"); continue; }
                    int kk = drawn[drawn.Count / 2];
                    var at = w.post[kk];
                    // the nearest motorway carriageway (not a ramp), with the traffic, standing back so the wall runs ahead
                    int best = -1; float bd = 1e9f, bs = 0f;
                    for (int e = 0; e < map.edges.Length; e++)
                    {
                        var E = map.edges[e];
                        if (E.cls < 5 || E.link) continue;
                        for (int s = 0; s + 1 < E.pts.Length; s++)
                        {
                            Vector2 a0 = E.pts[s], d = E.pts[s + 1] - a0;
                            float t = Mathf.Clamp01(Vector2.Dot(at - a0, d) / Mathf.Max(d.sqrMagnitude, 1e-6f));
                            float dd = (a0 + d * t - at).magnitude;
                            if (dd < bd) { bd = dd; best = e; bs = E.s[s] + t * d.magnitude; }
                        }
                    }
                    if (best < 0 || bd > 80f) { log.Append($"  wall {id}: no motorway within 80 m\n"); continue; }
                    var Ed = map.edges[best];
                    float s0 = Mathf.Max(0f, bs - 60f);
                    var tan = Ed.TangentAt(s0);
                    var p0 = Ed.PointAt(s0);
                    // the right-hand lane: the outer lane, toward the wall's side
                    var right = new Vector2(tan.y, -tan.x);
                    float side = Mathf.Sign(Vector2.Dot(at - Ed.PointAt(bs), right));
                    p0 += right * side * Mathf.Max(0f, Ed.width * 0.5f - 5f);
                    float hdg = Mathf.Atan2(tan.x, tan.y) * Mathf.Rad2Deg;
                    poses.Add(("w" + id, p0, hdg));
                    {
                        var uu = (w.post[kk + 1] - w.post[kk]).normalized;
                        wallAt["w" + id] = (at, uu, new Vector2(-uu.y, uu.x) * w.side);
                    }
                    log.Append(string.Format(inv, "  pose w{0}: car ({1:0.0}, {2:0.0}) heading {3:0} on e{4} '{5}' ({6} lanes, {7:0.0} m), the wall's post {8} at ({9:0.0}, {10:0.0}) {11:0.0} m off its line, {12}\n",
                        id, p0.x, p0.y, hdg, best, Ed.name, Ed.lanes, Ed.width, kk, at.x, at.y, bd, w.kind == CityNoiseWalls.KindShoulder ? "SHOULDER" : "SET-BACK"));
                }
                // THE RUN ENDS: where a wall breaks (a road, a ramp, a deck), each seen from the front
                string endIds = System.Environment.GetEnvironmentVariable("PSX_NW_ENDS") ?? "837691867,836960250,836960218,1486202849";
                foreach (var tok in endIds.Split(','))
                {
                    if (!long.TryParse(tok.Trim(), out long id)) continue;
                    var w = CityNoiseWalls.Walls.FirstOrDefault(q => q.id == id);
                    if (w == null) continue;
                    int got = 0;
                    for (int k = 0; k < w.panels && got < 2; k++)
                    {
                        bool endHere = w.clear[k] && (k + 1 >= w.panels || !w.clear[k + 1]);
                        bool startHere = w.clear[k] && (k == 0 || !w.clear[k - 1]);
                        if (!endHere && !startHere) continue;
                        if (k == 0 || k + 1 >= w.panels) continue;   // only the breaks the generator made, not the mapped ends
                        var at = endHere ? w.post[k + 1] : w.post[k];
                        var u = (w.post[k + 1] - w.post[k]).normalized * (endHere ? 1f : -1f);   // out of the run
                        var front = new Vector2(-(w.post[k + 1] - w.post[k]).normalized.y, (w.post[k + 1] - w.post[k]).normalized.x) * w.side;
                        string pid = $"w{id}_end{got}";
                        poses.Add((pid, at + front * 14f - u * 25f, Mathf.Atan2(u.x, u.y) * Mathf.Rad2Deg));
                        ends[pid] = (at, u, front);
                        log.Append(string.Format(inv, "  end pose {0}: the run {1} at post ({2:0.0}, {3:0.0})\n", pid, endHere ? "ends" : "starts", at.x, at.y));
                        got++;
                    }
                }
                string pf = System.Environment.GetEnvironmentVariable("PSX_NW_POSES");
                if (!string.IsNullOrWhiteSpace(pf) && File.Exists(pf))
                    foreach (var r in File.ReadAllLines(pf).Where(r => r.Length > 0 && !r.StartsWith("#")).Select(r => r.Split('\t')).Where(c => c.Length >= 4))
                        poses.Add((r[0], new Vector2(float.Parse(r[1], inv), float.Parse(r[2], inv)), float.Parse(r[3], inv)));

                var sun = NightLookShots.FindSun();
                var car = player.GetComponent<CarController>();
                var globals = Object.FindAnyObjectByType<PSXGlobals>();
                var path = Object.FindAnyObjectByType<TrackPath>();
                string[] views = { "driver_noon", "driver_dusk", "driver_night", "close_noon", "close_dusk", "plan" };
                string[] endViews = { "end_noon", "plan" };
                foreach (var (id, p2, hdg) in poses)
                {
                    float y = 0f;
                    if (map.NearestRoadPoint(p2, 40f, false, out int ei0, out float es0, out _)) y = map.edges[ei0].YAt(es0);
                    var fwd = new Vector3(Mathf.Sin(hdg * Mathf.Deg2Rad), 0f, Mathf.Cos(hdg * Mathf.Deg2Rad));
                    var rot = Quaternion.LookRotation(fwd, Vector3.up);
                    var pos = new Vector3(p2.x, y + 0.35f, p2.y);
                    foreach (bool on in new[] { false, true })
                    {
                        string tag = on ? "NEW" : "OLD";
                        // (12-03) OLD = the 12-01 walls (brick, lamps behind, notched joins); NEW = this round
                        CityNoiseWalls.On = true;
                        CityNoiseWalls.PanelLook = on; CityNoiseWalls.LampsOn = on; CityNoiseWalls.JoinsOn = on;
                        RaceHandoff.CalendarDay = ColourSpots.DayIn(Season.Fall);
                        RaceHandoff.WeatherOverride = (int)Weather.Clear;
                        Dress();
                        if (car != null) car.TeleportTo(pos, rot); else player.transform.SetPositionAndRotation(pos, rot);
                        world.DropAll();
                        world.EnsureRing(pos, 1);
                        world.EnsureRing(pos + fwd * 120f, 1);
                        CityWorld.SetNoiseWallLook(on);
                        Dress();
                        foreach (var view in ends.ContainsKey(id) ? endViews : views)
                        {
                            if (ends.TryGetValue(id, out var en)) { endAt = en.at; endU = en.u; endFront = en.front; }
                            else if (wallAt.TryGetValue(id, out var wa)) { endAt = wa.at; endU = wa.u; endFront = wa.front; }
                            int hour = view.EndsWith("_night") ? TimeOfDay.Night : view.EndsWith("_dusk") ? TimeOfDay.Dusk : TimeOfDay.Noon;
                            Shoot(cam, player, sun, globals, path, def, id, view, tag, hour, p2, y, fwd, dir, on, log);
                        }
                    }
                }
                log.Append("NOISE WALLS PROBE OK\n");
            }
            catch (System.Exception ex) { log.Append("NOISE WALLS PROBE FAILED: " + ex + "\n"); Debug.LogException(ex); code = 1; }
            finally
            {
                RaceHandoff.WeatherOverride = -1;
                log.Append("tiles built with walls this run:\n  " + string.Join("\n  ", CityNoiseWalls.TileLog) + "\n");
                File.WriteAllText(Path.Combine(root, "nw_probe.txt"), log.ToString());
            }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static Vector2 endAt, endU, endFront;
        static readonly Dictionary<string, (Vector2 at, Vector2 u, Vector2 front)> wallAt = new Dictionary<string, (Vector2 at, Vector2 u, Vector2 front)>();

        static bool Cross(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            float D(Vector2 p, Vector2 q, Vector2 r) => (q.x - p.x) * (r.y - p.y) - (q.y - p.y) * (r.x - p.x);
            float d1 = D(c, d, a), d2 = D(c, d, b), d3 = D(a, b, c), d4 = D(a, b, d);
            return ((d1 > 0f && d2 < 0f) || (d1 < 0f && d2 > 0f)) && ((d3 > 0f && d4 < 0f) || (d3 < 0f && d4 > 0f));
        }

        static void Shoot(Camera cam, GameObject player, Light sun, PSXGlobals globals, TrackPath path, TrackCatalog.TrackDef def,
                          string id, string view, string tag, int hour, Vector2 p2, float y, Vector3 fwd, string dir, bool on, StringBuilder log)
        {
            TimeOfDay.Apply(hour, sun);
            if (globals != null) globals.Apply();
            var hd = TimeOfDay.At(hour);
            NightGlow.PreviewAll(hd.lightsOn);
            foreach (var l in Object.FindObjectsByType<CarLights>(FindObjectsInactive.Exclude)) l.PreviewBuild(hd.lightsOn, false);
            PSXTexDecode.StampAll();
            float nearWas = cam.nearClipPlane;
            cam.ResetProjectionMatrix();
            cam.orthographic = false;
            Vector3 eye; Quaternion look; float shift = 0f;
            if (view == "plan")
            {
                eye = new Vector3(p2.x, y + 45f, p2.y) + fwd * 60f;
                look = Quaternion.LookRotation(Vector3.down, fwd);
                cam.orthographic = true;
                cam.orthographicSize = 50f;
                cam.nearClipPlane = 30f;
            }
            else if (view.StartsWith("end") || view.StartsWith("close"))
            {
                // from the traffic side, 9 m out and 7 m back along the run, at 2 m: the end post, the barrier's cap, the return
                float gy = CityMeshes.LatticeAt(CityMap.Get(), endAt.x, endAt.y);
                var e2 = endAt + endFront * 9f - endU * 7f;
                eye = new Vector3(e2.x, Mathf.Max(gy, y) + 2f, e2.y);
                look = Quaternion.LookRotation(new Vector3(endAt.x, Mathf.Max(gy, y) + 1.8f, endAt.y) - eye, Vector3.up);
                cam.fieldOfView = 60f;
            }
            else if (view.StartsWith("driver"))
            {
                // the driver's eye: 1.15 m up, 0.37 m left of the car's middle, the photos' 60 degrees
                var right = Vector3.Cross(Vector3.up, fwd).normalized;
                eye = player.transform.position + Vector3.up * 1.15f - right * 0.37f + fwd * 0.3f;
                look = Quaternion.LookRotation(fwd + Vector3.down * 0.03f, Vector3.up);
                cam.fieldOfView = 60f;
            }
            else
            {
                var v = view.StartsWith("cockpit") ? ChaseCamera.View.Cockpit : ChaseCamera.View.Chase;
                ChaseCamera.SteadyPose(v, 16f / 9f, 0f, ChaseCamera.DefaultSpeedFullMps, player.transform,
                                       ChaseCamera.FrameOf(player), default, out eye, out look, out float fov, out shift);
                cam.fieldOfView = fov;
            }
            cam.transform.SetPositionAndRotation(eye, look);
            if (globals != null && view != "plan")
            {
                globals.adapt = ExposureAdapt.SteadyFor(eye, player.transform, sun != null ? -sun.transform.forward : Vector3.up,
                                                        globals.night, path, def, globals.dayFill);
                globals.Apply();
            }
            CarLights.PushGlobals();
            StreetLights.Push(eye, look * Vector3.forward);
            var shadowsWas = sun != null ? sun.shadows : LightShadows.None;
            if (view == "plan" && sun != null) sun.shadows = LightShadows.None;
            SunShadows.RenderFor(cam);
            cam.aspect = 16f / 9f;
            if (Mathf.Abs(shift) > 1e-5f) cam.projectionMatrix = ChaseCamera.ShiftedProjection(cam.fieldOfView, cam.aspect, cam.nearClipPlane, cam.farClipPlane, shift);
            string name = $"nw/{id}_{view}_{tag}";
            // the driver's and the end views: no car body in the way (its cabin is not drawn from inside)
            var carR = view.StartsWith("driver") || view.StartsWith("end") || view.StartsWith("close") ? player.GetComponentsInChildren<Renderer>().Where(r => r.enabled).ToList() : new List<Renderer>();
            foreach (var r in carR) r.enabled = false;
            PSXScreenshotTool.ShotAs(cam, name, eye, look);
            if (view == "driver_noon" || view == "close_noon")
            {
                // COST: wall-clock of the camera's render, 3 blocks of 12 (median block), edit mode
                var rt = RenderTexture.GetTemporary(1920, 1080, 24);
                var was = cam.targetTexture; cam.targetTexture = rt;
                var blocks = new List<double>();
                for (int b = 0; b < 3; b++)
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    for (int r = 0; r < 12; r++) cam.Render();
                    GL.Flush();
                    blocks.Add(sw.Elapsed.TotalMilliseconds / 12.0);
                }
                cam.targetTexture = was; RenderTexture.ReleaseTemporary(rt);
                blocks.Sort();
                int wtris = 0, wmats = 0;
                foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude).Where(r => r.name == "NoiseWalls" && r.enabled))
                {
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf != null && mf.sharedMesh != null) for (int s = 0; s < mf.sharedMesh.subMeshCount; s++) wtris += (int)mf.sharedMesh.GetIndexCount(s) / 3;
                    wmats += r.sharedMaterials.Length;
                }
                log.Append(string.Format(inv, "  COST {0} {1} {2}: render {3:0.00} ms (median of 3 x 12), noise wall meshes standing {4} tris, {5} submesh draws\n", id, view, tag, blocks[1], wtris, wmats));
            }
            // THE LIGHT: in the NEW frames, the wall's pixels (the frame minus the frame without the walls)
            // against the city barrier's pixels (the frame minus the frame without the barriers)
            if (view != "plan")
            {
                var walls = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude).Where(r => r.name == "NoiseWalls").ToList();
                var bars = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude).Where(r => r.name == "Barriers").ToList();
                foreach (var r in walls) r.enabled = false;
                PSXScreenshotTool.ShotAs(cam, name + "_nowall", eye, look);
                foreach (var r in walls) r.enabled = true;
                foreach (var r in bars) r.enabled = false;
                PSXScreenshotTool.ShotAs(cam, name + "_nobar", eye, look);
                foreach (var r in bars) r.enabled = true;
                Measure(Path.Combine(dir, $"{id}_{view}_{tag}"), log, $"{id} {view} {tag}");
            }
            foreach (var r in carR) r.enabled = true;
            cam.ResetProjectionMatrix(); cam.ResetAspect(); cam.orthographic = false;
            if (sun != null) sun.shadows = shadowsWas;
            cam.nearClipPlane = nearWas;
        }

        static Color32[] Load(string f, out int w, out int h)
        {
            var t = new Texture2D(2, 2);
            t.LoadImage(File.ReadAllBytes(f));
            w = t.width; h = t.height;
            var px = t.GetPixels32();
            Object.DestroyImmediate(t);
            return px;
        }

        static float Lum(Color32 c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;

        /// <summary>Mean luminance (0-255, sRGB as written) of the wall's and of the barrier's pixels, by
        /// difference masks; the mask files are deleted after.</summary>
        static void Measure(string stem, StringBuilder log, string label)
        {
            string fN = stem + ".png", fW = stem + "_nowall.png", fB = stem + "_nobar.png";
            if (!File.Exists(fN) || !File.Exists(fW) || !File.Exists(fB)) { log.Append($"  LIGHT {label}: frames missing\n"); return; }
            var n = Load(fN, out int w, out int h); var nw = Load(fW, out _, out _); var nb = Load(fB, out _, out _);
            double sw = 0, sb = 0, swr = 0, swg = 0, swb = 0, sbr = 0, sbg = 0, sbb = 0; int cw = 0, cb = 0;
            var bandS = new double[3]; var bandC = new int[3];
            for (int i = 0; i < n.Length && i < nw.Length && i < nb.Length; i++)
            {
                bool isWall = Mathf.Abs(Lum(n[i]) - Lum(nw[i])) > 6f || Mathf.Abs(n[i].r - nw[i].r) + Mathf.Abs(n[i].g - nw[i].g) + Mathf.Abs(n[i].b - nw[i].b) > 24;
                bool isBar = !isWall && (Mathf.Abs(n[i].r - nb[i].r) + Mathf.Abs(n[i].g - nb[i].g) + Mathf.Abs(n[i].b - nb[i].b) > 24);
                if (isWall)
                {
                    // distance layers by the column's distance from the frame's middle (the driver looks along the road):
                    // far < 10 % of the width, middle 10-30 %, near past 30 %
                    float dx = Mathf.Abs((i % w) - w * 0.5f) / w;
                    int band = dx < 0.10f ? 2 : dx < 0.30f ? 1 : 0;
                    bandS[band] += Lum(n[i]); bandC[band]++;
                }
                if (isWall) { sw += Lum(n[i]); swr += n[i].r; swg += n[i].g; swb += n[i].b; cw++; }
                else if (isBar) { sb += Lum(n[i]); sbr += n[i].r; sbg += n[i].g; sbb += n[i].b; cb++; }
            }
            string W = cw > 0 ? string.Format(inv, "{0:0.0} (rgb {1:0} {2:0} {3:0}, {4} px)", sw / cw, swr / cw, swg / cw, swb / cw, cw) : "none";
            string B = cb > 0 ? string.Format(inv, "{0:0.0} (rgb {1:0} {2:0} {3:0}, {4} px)", sb / cb, sbr / cb, sbg / cb, sbb / cb, cb) : "none";
            string ratio = cw > 0 && cb > 0 && sb > 0 ? string.Format(inv, "{0:0.00}", (sw / cw) / (sb / cb)) : "-";
            string bands = string.Join(" ", Enumerable.Range(0, 3).Select(b => (b == 0 ? "near " : b == 1 ? "mid " : "far ") + (bandC[b] > 200 ? (bandS[b] / bandC[b]).ToString("0.0", inv) + "/" + bandC[b] : "-")));
            log.Append($"  LIGHT {label}: wall {W}; city barrier {B}; wall / barrier {ratio}; wall by layer {bands}\n");
            try { File.Delete(fW); File.Delete(fB); } catch { }
        }
    }
}
