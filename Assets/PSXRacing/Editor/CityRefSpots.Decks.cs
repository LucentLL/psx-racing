using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ROAD DECKS (12-05): the round's edit-mode tools - a scout of a box (deck facts, deck-under-deck
    /// crossings, junctions on structure, every standing piece with the rule that asked for it, frames),
    /// and the before | after frames of a place list.
    /// </summary>
    public static partial class CityRefSpots
    {
        static readonly System.Globalization.CultureInfo DkInv = System.Globalization.CultureInfo.InvariantCulture;

        static void DeckLight()
        {
            PSXRacingBuilder.EnsureCityTextures();
            Shader.SetGlobalFloat("_PSXFogNear", 300f);
            Shader.SetGlobalFloat("_PSXFogFar", FarM);
            Shader.SetGlobalColor("_PSXFogColor", new Color(0.72f, 0.78f, 0.86f));
            Shader.SetGlobalFloat("_PSXSnap", 0f);
            Shader.SetGlobalColor("_PSXAmbient", new Color(0.55f, 0.55f, 0.6f));
            Shader.SetGlobalVector("_PSXLightDir", new Vector4(-0.2f, 0.95f, -0.15f, 0f).normalized);
            Shader.SetGlobalColor("_PSXLightColor", new Color(0.9f, 0.87f, 0.8f));
        }

        /// <summary>A driver's-seat pose on an edge at arc s, looking along travel (dir +1: a to b).</summary>
        static void DeckPose(CityMap.Edge e, float s, int dir, out Vector3 eye, out Quaternion rot)
        {
            s = Mathf.Clamp(s, 0f, e.length);
            var p = e.PointAt(s); var t = e.TangentAt(s) * dir;
            // a two-way road: the right-hand lane's middle
            if (!e.oneway) p += new Vector2(t.y, -t.x) * (e.width * 0.25f);
            float s1 = Mathf.Clamp(s + 12f * dir, 0f, e.length);
            float dy = Mathf.Abs(s1 - s) > 1f ? (e.YAt(s1) - e.YAt(s)) / Mathf.Abs(s1 - s) : 0f;
            eye = new Vector3(p.x, e.YAt(s) + EyeM, p.y);
            rot = Quaternion.LookRotation(new Vector3(t.x, dy, t.y).normalized);
        }

        static string DeckElevString(CityMap.Edge e)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < e.stS.Length; i++)
            {
                var p = e.PointAt(e.stS[i]);
                float up = e.stY[i] - CityElevation.RoadBaseY(p.x, p.y);
                sb.Append(e.stElev[i] ? 'E' : (up > 1.5f ? 'h' : '.'));
            }
            return sb.ToString();
        }

        /// <summary>
        /// -executeMethod PSXRacing.EditorTools.CityRefSpots.RunDeckScout with PSX_DECK_BOX=x0,z0,x1,z1,
        /// PSX_DECK_DIR (output folder), PSX_DECK_SHOTS=0 for the text only.
        /// </summary>
        public static void RunDeckScout()
        {
            int code = 0;
            string dir = System.Environment.GetEnvironmentVariable("PSX_DECK_DIR") ?? "deck_scout";
            Directory.CreateDirectory(dir);
            var sb = new StringBuilder();
            var go = new GameObject("~deckScout");
            try
            {
                var map = CityMap.Get();
                var f = (System.Environment.GetEnvironmentVariable("PSX_DECK_BOX") ?? "-9700,-7300,-8300,-5900").Split(',');
                float x0 = float.Parse(f[0], DkInv), z0 = float.Parse(f[1], DkInv), x1 = float.Parse(f[2], DkInv), z1 = float.Parse(f[3], DkInv);
                bool In(Vector2 p) => p.x >= x0 && p.x <= x1 && p.y >= z0 && p.y <= z1;
                bool shots = System.Environment.GetEnvironmentVariable("PSX_DECK_SHOTS") != "0";

                // 1. the edges with structure in the box
                var poses = new List<(string id, int e, float s, int dir, float top)>();
                foreach (var e in map.edges)
                {
                    if (e.stS == null) continue;
                    bool any = false, el = false;
                    foreach (var p in e.pts) if (In(p)) { any = true; break; }
                    foreach (var b in e.stElev) el |= b;
                    if (!any || !el) continue;
                    sb.AppendLine(string.Format(DkInv, "EDGE e{0} '{1}' c{2}{3}{4}{5} ln{6} L{7} w{8:0.0} len{9:0} a{10} b{11} surf {12}/{13} seed({14:0},{15:0}) |{16}",
                        e.index, e.name, e.cls, e.link ? " link" : "", e.bridge ? " BRIDGE" : "", e.oneway ? " 1w" : " 2w", e.lanes, e.layer, e.width, e.length, e.a, e.b,
                        CityMeshes.SurfaceOf(e, true), CityMeshes.SurfaceOf(e, false), e.hasAgeSeed ? e.ageSeed.x : -1f, e.hasAgeSeed ? e.ageSeed.y : -1f, DeckElevString(e)));
                    // deck starts along travel: a frame 45 m short of each
                    for (int i = 0; i < e.stS.Length; i++)
                    {
                        if (!e.stElev[i] || (i > 0 && e.stElev[i - 1])) continue;
                        if (!In(e.PointAt(e.stS[i]))) continue;
                        if (e.stS[i] > 45f) poses.Add(($"start_e{e.index}_s{e.stS[i]:0}", e.index, e.stS[i] - 45f, 1, 0f));
                    }
                }
                // 2. deck under deck
                for (int ci = 0; ci < map.crossings.Length; ci++)
                {
                    var c = map.crossings[ci];
                    if (!In(c.at)) continue;
                    var u = map.edges[c.under]; var o = map.edges[c.over];
                    if (u.stS == null) continue;
                    CityElevation.ProjectOn(u, c.at, out float su);
                    bool uel = u.ElevatedAt(su);
                    sb.AppendLine(string.Format(DkInv, "X{0} over e{1} under e{2} at ({3:0},{4:0}) su {5:0}/{6:0} underElev {7}", ci, c.over, c.under, c.at.x, c.at.y, su, u.length, uel));
                    if (uel) poses.Add(($"under_e{u.index}_s{su:0}_x{ci}", u.index, su - 30f, 1, 0f));
                }
                // 3. nodes with structure
                for (int n = 0; n < map.nodes.Length; n++)
                {
                    if (!In(map.nodes[n])) continue;
                    var es = map.nodeEdges[n];
                    int el = 0;
                    var d = new StringBuilder();
                    foreach (int ei in es)
                    {
                        var e = map.edges[ei];
                        if (e.stS == null) continue;
                        bool on = e.ElevatedAt(e.a == n ? 0f : e.length);
                        if (on) el++;
                        d.Append(string.Format(DkInv, " e{0}{1} w{2:0.0} {3}", ei, on ? "E" : "g", e.width, CityMeshes.SurfaceOf(e, on)));
                    }
                    if (el == 0) continue;
                    sb.AppendLine(string.Format(DkInv, "NODE n{0} deg{1} elev{2} at ({3:0},{4:0}) |{5}", n, es.Count, el, map.nodes[n].x, map.nodes[n].y, d));
                    if (es.Count >= 3) poses.Add(($"node_n{n}", es[0], map.edges[es[0]].a == n ? 0f : map.edges[es[0]].length, 0, 70f));
                }
                File.WriteAllText(Path.Combine(dir, "scout.txt"), sb.ToString());

                if (shots)
                {
                    DeckLight();
                    CityMeshes.concreteLog = new List<CityMeshes.ConcretePiece>();
                    var world = go.AddComponent<CityWorld>();
                    var fl = new StringBuilder();
                    foreach (var ps in poses)
                    {
                        var e = map.edges[ps.e];
                        if (ps.top > 0f)
                        {
                            var p = e.PointAt(ps.s);
                            float y = e.YAt(ps.s);
                            world.EnsureRing(new Vector3(p.x, 0f, p.y), 1);
                            Shoot(dir, ps.id + "_top", new Vector3(p.x, y + 150f, p.y), Quaternion.Euler(90f, 0f, 0f), ps.top * 0.5625f, 960, 540);
                            fl.AppendLine(string.Format(DkInv, "{0}\ttop\t{1:0.0},{2:0.0}", ps.id, p.x, p.y));
                        }
                        else
                        {
                            DeckPose(e, ps.s, ps.dir, out var eye, out var rot);
                            world.EnsureRing(eye, 1);
                            Shoot(dir, ps.id, eye, rot, 0f, 960, 540);
                            fl.AppendLine(string.Format(DkInv, "{0}\tdriver\t{1:0.0},{2:0.0},{3:0.0}\te{4} s{5:0}", ps.id, eye.x, eye.y, eye.z, ps.e, ps.s));
                        }
                    }
                    File.WriteAllText(Path.Combine(dir, "frames.txt"), fl.ToString());
                    world.DropAll();
                    DeckDumpConcrete(Path.Combine(dir, "concrete.tsv"), x0, z0, x1, z1);
                    CityMeshes.concreteLog = null;
                }
            }
            catch (System.Exception ex) { sb.AppendLine("FAILED " + ex); Debug.LogException(ex); code = 1; File.WriteAllText(Path.Combine(dir, "scout_failed.txt"), ex.ToString()); }
            finally { Object.DestroyImmediate(go); }
            Debug.Log("[DeckScout] done " + code);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>
        /// THE FRAMES: -executeMethod PSXRacing.EditorTools.CityRefSpots.RunDeckFrames.
        /// PSX_DECK_FRAMES = items separated by ';':
        ///   id,e,s,dir          a driver's-seat frame on edge e at arc s looking along dir (+1 a to b, -1)
        ///   id,T,x,z,width      a top-down frame, north up, width metres across
        ///   id,P,x,y,z,yaw,pitch  a free pose (degrees)
        ///   route,e1+e2+..,step a driver's frame every step metres along the chain (ids r_e_s)
        /// PSX_DECK_SIZE = WxH (1920x1080), PSX_DECK_DIR, PSX_DECK_AB=1: every frame twice, the switch
        /// off (tag off) then on (tag on) in the same process; else PSX_DECK_TAG names the one pass.
        /// PSX_DECK_CONCRETE=x0,z0,x1,z1 also writes the standing pieces of that box per pass.
        /// </summary>
        public static void RunDeckFrames()
        {
            int code = 0;
            string dir = System.Environment.GetEnvironmentVariable("PSX_DECK_DIR") ?? "deck_frames";
            Directory.CreateDirectory(dir);
            var go = new GameObject("~deckFrames");
            bool was = CityMeshes.DecksOn;
            try
            {
                var map = CityMap.Get();
                var sz = (System.Environment.GetEnvironmentVariable("PSX_DECK_SIZE") ?? "1920x1080").Split('x');
                int fw = int.Parse(sz[0]), fh = int.Parse(sz[1]);
                bool ab = System.Environment.GetEnvironmentVariable("PSX_DECK_AB") == "1";
                string conBox = System.Environment.GetEnvironmentVariable("PSX_DECK_CONCRETE");
                var items = new List<string[]>();
                foreach (var item in (System.Environment.GetEnvironmentVariable("PSX_DECK_FRAMES") ?? "").Split(';', '|'))
                {
                    var v = item.Trim().Split(',');
                    if (v.Length < 3) continue;
                    if (v[0] == "route")
                    {
                        float step = float.Parse(v[2], DkInv);
                        foreach (var es in v[1].Split('+'))
                        {
                            int ei = int.Parse(es);
                            var e = map.edges[ei];
                            for (float s = 0f; s < e.length; s += step)
                                items.Add(new[] { $"r_e{ei}_s{s:000}", es, s.ToString("0.0", DkInv), "1" });
                        }
                    }
                    else items.Add(v);
                }
                DeckLight();
                for (int pass = ab ? 0 : 1; pass < 2; pass++)
                {
                    string tag = ab ? (pass == 0 ? "off" : "on") : (System.Environment.GetEnvironmentVariable("PSX_DECK_TAG") ?? (CityMeshes.DecksOn ? "on" : "off"));
                    if (ab) CityMeshes.DecksOn = pass == 1;
                    if (conBox != null) CityMeshes.concreteLog = new List<CityMeshes.ConcretePiece>();
                    var world = go.AddComponent<CityWorld>();
                    var fl = new StringBuilder();
                    var lastEye = new Vector3(1e9f, 0f, 1e9f);
                    foreach (var v in items)
                    {
                        Vector3 eye; Quaternion rot; float ortho = 0f;
                        if (v[1] == "T")
                        {
                            float x = float.Parse(v[2], DkInv), z = float.Parse(v[3], DkInv), wid = float.Parse(v[4], DkInv);
                            float y = CityElevation.RoadBaseY(x, z);
                            if (map.NearestRoadPoint(new Vector2(x, z), 60f, false, out int ne, out float nsArc, out _)) y = Mathf.Max(y, map.edges[ne].YAt(nsArc));
                            eye = new Vector3(x, y + 120f, z); rot = Quaternion.Euler(90f, 0f, 0f); ortho = wid * 0.5f * fh / fw;
                        }
                        else if (v[1] == "A")
                        {
                            // the nearest road to a point, the driver's seat `back` metres short of it along travel
                            var at = new Vector2(float.Parse(v[2], DkInv), float.Parse(v[3], DkInv));
                            float back = v.Length > 4 ? float.Parse(v[4], DkInv) : 25f;
                            if (!map.NearestRoadPoint(at, 60f, false, out int ae, out float asArc, out _)) { fl.AppendLine(v[0] + "\tno road"); continue; }
                            var e = map.edges[ae];
                            if (asArc - back >= 0f || !e.oneway) DeckPose(e, Mathf.Max(0f, asArc - back), 1, out eye, out rot);
                            else
                            {
                                // short of the edge's start: on the road it continues from, when there is one
                                CityMap.Edge prev = null;
                                foreach (int oi in map.nodeEdges[e.a]) { var o = map.edges[oi]; if (o != e && o.b == e.a && o.oneway) { prev = o; break; } }
                                if (prev != null) DeckPose(prev, Mathf.Max(0f, prev.length - (back - asArc)), 1, out eye, out rot);
                                else DeckPose(e, 0f, 1, out eye, out rot);
                            }
                        }
                        else if (v[1] == "P")
                        {
                            eye = new Vector3(float.Parse(v[2], DkInv), float.Parse(v[3], DkInv), float.Parse(v[4], DkInv));
                            rot = Quaternion.Euler(float.Parse(v[6], DkInv), float.Parse(v[5], DkInv), 0f);
                        }
                        else
                        {
                            var e = map.edges[int.Parse(v[1])];
                            DeckPose(e, float.Parse(v[2], DkInv), v.Length > 3 && v[3].Trim() == "-1" ? -1 : 1, out eye, out rot);
                        }
                        // a new place: the last place's tiles go (the proof's forty places are all over the city)
                        if ((eye - lastEye).sqrMagnitude > 400f * 400f) world.DropAll();
                        lastEye = eye;
                        world.EnsureRing(eye, 1);
                        Shoot(dir, v[0] + "_" + tag, eye, rot, ortho, fw, fh);
                        fl.AppendLine(string.Format(DkInv, "{0}\t{1}\t{2:0.0},{3:0.0},{4:0.0}\t{5}", v[0], tag, eye.x, eye.y, eye.z, string.Join(",", v)));
                    }
                    File.WriteAllText(Path.Combine(dir, "frames_" + tag + ".txt"), fl.ToString());
                    world.DropAll();
                    Object.DestroyImmediate(world);
                    if (conBox != null)
                    {
                        var b = conBox.Split(',');
                        DeckDumpConcrete(Path.Combine(dir, "concrete_" + tag + ".tsv"), float.Parse(b[0], DkInv), float.Parse(b[1], DkInv), float.Parse(b[2], DkInv), float.Parse(b[3], DkInv));
                        CityMeshes.concreteLog = null;
                    }
                }
            }
            catch (System.Exception ex) { Debug.LogException(ex); code = 1; File.WriteAllText(Path.Combine(dir, "frames_failed.txt"), ex.ToString()); }
            finally { CityMeshes.DecksOn = was; Object.DestroyImmediate(go); }
            Debug.Log("[DeckFrames] done " + code);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>
        /// WHY: -executeMethod PSXRacing.EditorTools.CityRefSpots.RunDeckExplain, PSX_DECK_EXPLAIN = "edge,step|edge,step":
        /// every span of the edge's two sides as the tile holding it decides it (CityMeshes.DescribeSideAt), into
        /// PSX_DECK_DIR\explain_{tag}.txt (PSX_DECK_TAG).
        /// </summary>
        public static void RunDeckExplain()
        {
            int code = 0;
            string dir = System.Environment.GetEnvironmentVariable("PSX_DECK_DIR") ?? "deck_frames";
            Directory.CreateDirectory(dir);
            var go = new GameObject("~deckExplain");
            var sb = new StringBuilder();
            try
            {
                var map = CityMap.Get();
                var trims = CityMeshes.NodeTrims(map);
                var world = go.AddComponent<CityWorld>();
                foreach (var item in (System.Environment.GetEnvironmentVariable("PSX_DECK_EXPLAIN") ?? "").Split(';', '|'))
                {
                    var v = item.Split(',');
                    if (v.Length < 2) continue;
                    var e = map.edges[int.Parse(v[0])];
                    float step = float.Parse(v[1], DkInv);
                    sb.AppendLine($"== e{e.index} len {e.length:0.0} w {e.width:0.0} a{e.a} b{e.b} (side -1 = right of travel, +1 = left)");
                    long lastTile = long.MinValue;
                    for (float s = 0.5f * step; s < e.length; s += step)
                    {
                        var p = e.PointAt(s);
                        int tx = Mathf.FloorToInt(p.x / CityMeshes.TileSize), tz = Mathf.FloorToInt(p.y / CityMeshes.TileSize);
                        long key = ((long)tx << 32) ^ (uint)tz;
                        if (key != lastTile) { world.DropAll(); world.EnsureTile(tx, tz); lastTile = key; }
                        for (int side = -1; side <= 1; side += 2)
                            sb.AppendLine(string.Format(DkInv, "s {0,5:0.0} side {1,2} ({2:0},{3:0}){4}", s, side, p.x, p.y, CityMeshes.DescribeSideAt(map, trims, e, s, side)));
                    }
                }
                world.DropAll();
            }
            catch (System.Exception ex) { sb.AppendLine("FAILED " + ex); Debug.LogException(ex); code = 1; }
            finally { Object.DestroyImmediate(go); }
            File.WriteAllText(Path.Combine(dir, "explain_" + (System.Environment.GetEnvironmentVariable("PSX_DECK_TAG") ?? (CityMeshes.DecksOn ? "on" : "off")) + ".txt"), sb.ToString());
            Debug.Log("[DeckExplain] done " + code);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>
        /// THE RAYS: -executeMethod PSXRacing.EditorTools.CityRefSpots.RunDeckRays, PSX_DECK_RAYS = "id,edge,s0,s1|...".
        /// Each place twice (the switch off, then on), the tiles built live with their colliders:
        ///  DOWN rays every metre of the arc range on five lines across the pavement (1.6 m in from each
        ///  edge, half way, the centre): misses (holes), steps over 3 cm between neighbours along a line,
        ///  and how far the driven surface moved between the two passes;
        ///  SIDE walks on structure: from the centre line outward each way, half a metre at a time up to 30 m, a
        ///  bumper-height ray for a wall and a down ray for the floor - a floor that ends or falls more than
        ///  0.6 m before any wall is an OPEN EDGE (a car can leave the deck there).
        /// Writes rays.txt in PSX_DECK_DIR.
        /// </summary>
        public static void RunDeckRays()
        {
            int code = 0;
            string dir = System.Environment.GetEnvironmentVariable("PSX_DECK_DIR") ?? "deck_rays";
            Directory.CreateDirectory(dir);
            var sb = new StringBuilder("id\tedge\ts0\ts1\tpass\tdown\tholes\tsteps>3cm\tmaxStep_cm\tsideWalks\topenEdges\tfirstOpen\tsurfaceMoved_mm\n");
            string rayDetail = "";
            var go = new GameObject("~deckRays");
            bool was = CityMeshes.DecksOn;
            try
            {
                var map = CityMap.Get();
                var places = new List<(string id, CityMap.Edge e, float s0, float s1)>();
                foreach (var item in (System.Environment.GetEnvironmentVariable("PSX_DECK_RAYS") ?? "").Split(';', '|'))
                {
                    var v = item.Trim().Split(',');
                    if (v.Length < 4) continue;
                    var e = map.edges[int.Parse(v[1])];
                    places.Add((v[0], e, Mathf.Clamp(float.Parse(v[2], DkInv), 0f, e.length), Mathf.Clamp(float.Parse(v[3], DkInv), 0f, e.length)));
                }
                var offY = new Dictionary<(int, int, int), float>();
                var offWhat = new Dictionary<(int, int, int), string>();
                var detail = new StringBuilder("id\tedge\ts\toffset\troadY\tbefore\tafter\thitBefore\thitAfter\n");
                for (int pass = 0; pass < 2; pass++)
                {
                    CityMeshes.DecksOn = pass == 1;
                    var world = go.AddComponent<CityWorld>();
                    for (int pi = 0; pi < places.Count; pi++)
                    {
                        var (id, e, s0, s1) = places[pi];
                        var pm = e.PointAt(0.5f * (s0 + s1));
                        world.EnsureRing(new Vector3(pm.x, 0f, pm.y), 1);
                        Physics.SyncTransforms();
                        float hw = e.width * 0.5f;
                        // the lines a wheel runs on: 1.6 m in from the nominal edge (a parapet's body and its shy
                        // distance stand inside that edge; the first run's 0.6 m lines ran along the walls' tops)
                        float o1 = Mathf.Max(0.5f, hw - 1.6f);
                        float[] offs = { -o1, -o1 * 0.5f, 0f, o1 * 0.5f, o1 };
                        var last = new float[offs.Length]; for (int k = 0; k < last.Length; k++) last[k] = float.NaN;
                        int down = 0, holes = 0, steps = 0, walks = 0, open = 0; float maxStep = 0f, moved = 0f; string firstOpen = "-";
                        int si = 0;
                        for (float s = s0; s <= s1 + 1e-3f; s += 1f, si++)
                        {
                            var p = e.PointAt(s); var t = e.TangentAt(s); var right = new Vector2(t.y, -t.x);
                            float y = e.YAt(s);
                            for (int k = 0; k < offs.Length; k++)
                            {
                                var q = p + right * offs[k];
                                down++;
                                if (Physics.Raycast(new Vector3(q.x, y + 2.5f, q.y), Vector3.down, out var hit, 6f, ~0, QueryTriggerInteraction.Ignore))
                                {
                                    if (!float.IsNaN(last[k]))
                                    {
                                        // the step beyond what the grade explains (the road's own height change over the metre)
                                        float st = Mathf.Abs((hit.point.y - last[k]) - (y - e.YAt(Mathf.Max(s0, s - 1f))));
                                        if (st > 0.03f) steps++;
                                        maxStep = Mathf.Max(maxStep, st);
                                    }
                                    last[k] = hit.point.y;
                                    if (pass == 0) { offY[(pi, si, k)] = hit.point.y; offWhat[(pi, si, k)] = hit.collider.transform.parent != null ? hit.collider.transform.parent.name + "/" + hit.collider.name : hit.collider.name; }
                                    else if (offY.TryGetValue((pi, si, k), out float y0))
                                    {
                                        moved = Mathf.Max(moved, Mathf.Abs(hit.point.y - y0));
                                        // every sample whose surface is not where it was: what was hit before, what now
                                        if (Mathf.Abs(hit.point.y - y0) > 0.03f)
                                            detail.AppendLine(string.Format(DkInv, "{0}\te{1}\ts{2:0}\toff{3:0.00}\troad{4:0.00}\tbefore{5:0.00}\tafter{6:0.00}\t{7}\t{8}", id, e.index, s, offs[k], y, y0, hit.point.y,
                                                offWhat.TryGetValue((pi, si, k), out var w0) ? w0 : "?", hit.collider.transform.parent != null ? hit.collider.transform.parent.name + "/" + hit.collider.name : hit.collider.name));
                                    }
                                }
                                else
                                {
                                    holes++; last[k] = float.NaN;
                                    if (pass == 1 && offY.TryGetValue((pi, si, k), out float yh))
                                        detail.AppendLine(string.Format(DkInv, "{0}\te{1}\ts{2:0}\toff{3:0.00}\troad{4:0.00}\tbefore{5:0.00}\tafter HOLE\t{6}\t-", id, e.index, s, offs[k], y, yh, offWhat.TryGetValue((pi, si, k), out var wh) ? wh : "?"));
                                }
                            }
                            if (!e.ElevatedAt(s)) continue;
                            for (int side = -1; side <= 1; side += 2)
                            {
                                walks++;
                                float ly = y; var prev = p;
                                for (float u = 0.5f; u <= 30f; u += 0.5f)
                                {
                                    var q = p + right * (side * u);
                                    var from = new Vector3(prev.x, ly + 0.45f, prev.y);
                                    var to = new Vector3(q.x, ly + 0.45f, q.y);
                                    if (Physics.Raycast(from, (to - from).normalized, 0.5f, ~0, QueryTriggerInteraction.Ignore)) break;   // a wall
                                    if (!Physics.Raycast(new Vector3(q.x, ly + 1.5f, q.y), Vector3.down, out var fh, 4f, ~0, QueryTriggerInteraction.Ignore) || fh.point.y < ly - 0.6f)
                                    {
                                        open++;
                                        if (firstOpen == "-") firstOpen = string.Format(DkInv, "s{0:0} side{1} {2:0.0}m ({3:0.0},{4:0.0})", s, side, u, q.x, q.y);
                                        break;
                                    }
                                    ly = fh.point.y; prev = q;
                                }
                            }
                        }
                        sb.AppendLine(string.Format(DkInv, "{0}\te{1}\t{2:0}\t{3:0}\t{4}\t{5}\t{6}\t{7}\t{8:0.0}\t{9}\t{10}\t{11}\t{12:0.0}", id, e.index, s0, s1, pass == 0 ? "off" : "on",
                            down, holes, steps, maxStep * 100f, walks, open, firstOpen, pass == 0 ? 0f : moved * 1000f));
                        world.DropAll();
                    }
                    Object.DestroyImmediate(world);
                }
                rayDetail = detail.ToString();
            }
            catch (System.Exception ex) { sb.AppendLine("FAILED " + ex); Debug.LogException(ex); code = 1; }
            finally { CityMeshes.DecksOn = was; Object.DestroyImmediate(go); }
            File.WriteAllText(Path.Combine(dir, "rays_detail.txt"), rayDetail);
            File.WriteAllText(Path.Combine(dir, System.Environment.GetEnvironmentVariable("PSX_DECK_RAYSOUT") ?? "rays.txt"), sb.ToString());
            Debug.Log("[DeckRays] done " + code + "\n" + sb);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static int DeckTris(GameObject root)
        {
            long n = 0;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                // a tile's own meshes (Tile_x_z and what hangs under it), not the world's shared kit
                bool tile = false;
                for (var t = mf.transform; t != null && t != root.transform; t = t.parent) if (t.name.StartsWith("Tile_")) { tile = true; break; }
                if (!tile) continue;
                var m = mf.sharedMesh;
                if (m == null) continue;
                for (int sm = 0; sm < m.subMeshCount; sm++) n += m.GetIndexCount(sm) / 3;
            }
            return (int)n;
        }

        /// <summary>
        /// THE CENSUS: -executeMethod PSXRacing.EditorTools.CityRefSpots.RunDeckCensus, PSX_DECK_DIR.
        /// Map-wide (no tile built): the decks, the ground stretches between two structures that close
        /// (cause 1), the junctions on structure. Then the tiles of every such stretch and junction
        /// (every PSX_DECK_EVERY-th when there are more than PSX_DECK_MAXTILES, default 260), each built
        /// with the switch off and on: the standing pieces by rule, the short W-beam runs, the capped
        /// parapet ends on structure, the deck noses; and the build time and triangles of 12 deck tiles.
        /// Writes census.txt, cause1.tsv (join stretches), cause2.tsv (W-beam runs under 20 m, before),
        /// cause3.tsv (deck noses, before), pieces_off.tsv / pieces_on.tsv.
        /// </summary>
        public static void RunDeckCensus()
        {
            int code = 0;
            string dir = System.Environment.GetEnvironmentVariable("PSX_DECK_DIR") ?? "deck_census";
            Directory.CreateDirectory(dir);
            var sb = new StringBuilder();
            var go = new GameObject("~deckCensus");
            bool was = CityMeshes.DecksOn;
            try
            {
                var map = CityMap.Get();
                int maxTiles = int.TryParse(System.Environment.GetEnvironmentVariable("PSX_DECK_MAXTILES"), out int mt) ? mt : 260;
                float T = CityMeshes.TileSize;
                long Key(Vector2 p) => ((long)Mathf.FloorToInt(p.x / T) << 32) ^ (uint)Mathf.FloorToInt(p.y / T);
                // ---- map-wide ----
                int deckEdges = 0, structures = 0; float deckM = 0f;
                var deckTiles = new HashSet<long>(); var deckTileList = new List<long>();
                foreach (var e in map.edges)
                {
                    if (e.stS == null || e.stS.Length < 2) continue;
                    bool any = false;
                    for (int i = 0; i < e.stS.Length; i++)
                    {
                        if (!e.stElev[i]) continue;
                        any = true;
                        if (i == 0 || !e.stElev[i - 1]) structures++;
                        if (i > 0 && e.stElev[i - 1]) deckM += e.stS[i] - e.stS[i - 1];
                        long k = Key(e.PointAt(e.stS[i]));
                        if (deckTiles.Add(k)) deckTileList.Add(k);
                    }
                    if (any) deckEdges++;
                }
                var joins = new List<(int edge, float s0, float s1, float gap)>();
                CityMeshes.DeckJoinCensus(map, joins);
                float joinM = 0f;
                var c1 = new StringBuilder("edge\ts0\ts1\tgap\tx\tz\tname\tcls\tlink\n");
                var placeTiles = new List<long>(); var placeSet = new HashSet<long>();
                foreach (var (ei, s0, s1, gap) in joins)
                {
                    var e = map.edges[ei]; var p = e.PointAt(0.5f * (s0 + s1));
                    joinM += s1 - s0;
                    c1.AppendLine(string.Format(DkInv, "{0}\t{1:0.0}\t{2:0.0}\t{3:0.0}\t{4:0.0}\t{5:0.0}\t{6}\t{7}\t{8}", ei, s0, s1, gap, p.x, p.y, e.name, e.cls, e.link ? 1 : 0));
                    long k = Key(p); if (placeSet.Add(k)) placeTiles.Add(k);
                }
                File.WriteAllText(Path.Combine(dir, "cause1.tsv"), c1.ToString());
                int deckJunctions = 0;
                var cj = new StringBuilder("node\tdeg\televArms\tx\tz\n");
                for (int n = 0; n < map.nodes.Length; n++)
                {
                    var es = map.nodeEdges[n];
                    if (es.Count < 3) continue;
                    int el = 0;
                    foreach (int ei in es) { var e = map.edges[ei]; if (e.stS != null && e.stS.Length >= 2 && e.ElevatedAt(e.a == n ? 0f : e.length)) el++; }
                    if (el < 2) continue;
                    deckJunctions++;
                    cj.AppendLine(string.Format(DkInv, "{0}\t{1}\t{2}\t{3:0.0}\t{4:0.0}", n, es.Count, el, map.nodes[n].x, map.nodes[n].y));
                    long k = Key(map.nodes[n]); if (placeSet.Add(k)) placeTiles.Add(k);
                }
                File.WriteAllText(Path.Combine(dir, "deck_junctions.tsv"), cj.ToString());
                // two edges meeting in mid-structure (a node both stand on structure at): a surface change, a width change
                CityMeshes.DecksOn = true;
                int midNodes = 0, midSurface = 0, midWidth = 0, midSurfaceOff = 0;
                var cm = new StringBuilder("node\tdeg\tx\tz\twhat\tedges\n");
                var c5 = new StringBuilder("node\tdeg\tx\tz\tedges\n");
                for (int n = 0; n < map.nodes.Length; n++)
                {
                    var es = map.nodeEdges[n];
                    CityMap.Edge first = null; bool surf = false, wid = false, surfOff = false; int el = 0; string list = "";
                    foreach (int ei in es)
                    {
                        var e = map.edges[ei];
                        if (e.stS == null || e.stS.Length < 2 || !e.ElevatedAt(e.a == n ? 0f : e.length)) continue;
                        el++; list += " e" + ei;
                        if (first == null) { first = e; continue; }
                        if (CityMeshes.SurfaceOf(e, true) != CityMeshes.SurfaceOf(first, true)) surf = true;
                        CityMeshes.DecksOn = false;
                        if (CityMeshes.SurfaceOf(e, true) != CityMeshes.SurfaceOf(first, true)) surfOff = true;
                        CityMeshes.DecksOn = true;
                        if (es.Count == 2 && Mathf.Abs(e.width - first.width) > 0.5f) wid = true;
                    }
                    if (el < 2) continue;
                    midNodes++;
                    if (surf) midSurface++;
                    if (surfOff) { midSurfaceOff++; c5.AppendLine(string.Format(DkInv, "{0}\t{1}\t{2:0.0}\t{3:0.0}\t{4}", n, es.Count, map.nodes[n].x, map.nodes[n].y, list)); }
                    if (wid) midWidth++;
                    if (surf || wid) cm.AppendLine(string.Format(DkInv, "{0}\t{1}\t{2:0.0}\t{3:0.0}\t{4}\t{5}", n, es.Count, map.nodes[n].x, map.nodes[n].y, (surf ? "surface " : "") + (wid ? "width" : ""), list));
                }
                File.WriteAllText(Path.Combine(dir, "mid_structure.tsv"), cm.ToString());
                File.WriteAllText(Path.Combine(dir, "cause5.tsv"), c5.ToString());
                sb.AppendLine($"MID-STRUCTURE NODES (two or more edges on structure at the node): {midNodes}; the deck surface differs across the node (new / old concrete), off | on: {midSurfaceOff} | {midSurface}; a two-arm node where the road's width changes by more than 0.5 m (the parapets jog): {midWidth}");
                sb.AppendLine(string.Format(DkInv, "MAP: edges with structure {0}, structures (elevated runs) {1}, deck metres {2:0}, deck tiles {3}", deckEdges, structures, deckM, deckTileList.Count));
                int j80 = 0; foreach (var jn in joins) if (jn.gap < CityMeshes.DeckJoinM) j80++;
                sb.AppendLine(string.Format(DkInv, "CAUSE 1 (ground between two structures): {0} stretches under {1:0} m apart (the wall), {2} more between {5:0} and {3:0} m on ramps and freeways (the guardrail); {4:0} m in all",
                    j80, CityMeshes.DeckJoinM, joins.Count - j80, CityMeshes.DeckRailJoinM, joinM, CityMeshes.DeckRailFromM));
                sb.AppendLine(string.Format(DkInv, "JUNCTIONS ON STRUCTURE (degree 3+, two or more arms on structure at the node): {0}", deckJunctions));
                int every = Mathf.Max(1, Mathf.CeilToInt(placeTiles.Count / (float)maxTiles));
                var tiles = new List<long>();
                for (int i = 0; i < placeTiles.Count; i += every) tiles.Add(placeTiles[i]);
                // ...and every Nth deck tile in stored order (the guardrail runs: PSX_DECK_EVERYDECK, default 4)
                int everyDeck = int.TryParse(System.Environment.GetEnvironmentVariable("PSX_DECK_EVERYDECK"), out int ed) ? Mathf.Max(1, ed) : 4;
                int extra = 0;
                for (int i = 0; i < deckTileList.Count; i += everyDeck) if (placeSet.Add(deckTileList[i])) { tiles.Add(deckTileList[i]); extra++; }
                sb.AppendLine($"TILES: {placeTiles.Count} tiles hold a cause-1 stretch or a junction on structure (built every {every}th), plus every {everyDeck}th of the {deckTileList.Count} deck tiles ({extra} more) = {tiles.Count} tiles, each built off and on");
                // 12 deck tiles for the cost, every Nth of the deck tile list in stored order
                var costTiles = new List<long>();
                int ce = Mathf.Max(1, deckTileList.Count / 12);
                for (int i = 0; i < deckTileList.Count && costTiles.Count < 12; i += ce) costTiles.Add(deckTileList[i]);

                DeckLight();
                var res = new Dictionary<string, int[]>();   // rule -> pieces [off, on]
                var resM = new Dictionary<string, float[]>();
                int[] wbShort = new int[2], wbRuns = new int[2], capsDeck = new int[2], noses = new int[2];
                var noseTied = new int[2, 3];
                var c3alone0 = new StringBuilder("edge\tx\tz\ttiedEnds\n"); var c3alone1 = new StringBuilder("edge\tx\tz\ttiedEnds\n");
                float[] wbShortM = new float[2];
                var costMs = new double[2, 12]; var costTri = new int[2, 12];
                var c2 = new StringBuilder("edge\tside\tlen\tx\tz\n"); var c3 = new StringBuilder("edge\tx\tz\n"); var c2on = new StringBuilder("edge\tside\tlen\tx\tz\n");
                for (int pass = 0; pass < 2; pass++)
                {
                    CityMeshes.DecksOn = pass == 1;
                    CityMeshes.deckJoinedSpans = 0; CityMeshes.deckJoinedM = 0f; CityMeshes.deckUnionStubSpans = 0;
                    CityMeshes.deckRailSpans = 0; CityMeshes.deckRailM = 0f; CityMeshes.deckShortBeams = 0; CityMeshes.deckShortBeamM = 0f;
                    var world = go.AddComponent<CityWorld>();
                    CityMeshes.concreteLog = new List<CityMeshes.ConcretePiece>();
                    foreach (long k in tiles)
                    {
                        world.EnsureTile((int)(k >> 32), (int)(uint)(k & 0xffffffff));
                        world.DropAll();
                    }
                    var log = CityMeshes.concreteLog; CityMeshes.concreteLog = null;
                    // pieces by rule (built ones: stage 1 or 2)
                    var runs = new Dictionary<(int, int), List<(Vector3 a, Vector3 b)>>();
                    var runEdge = new List<(int e, int side)>();
                    foreach (var c in log)
                    {
                        if (c.stage == 0) continue;
                        float len = Vector3.Distance(c.a, c.b);
                        if (!res.TryGetValue(c.rule, out var r)) { res[c.rule] = r = new int[2]; resM[c.rule] = new float[2]; }
                        r[pass]++; resM[c.rule][pass] += len;
                        if (c.rule == "w-beam-run")
                        {
                            // one list for the city: a run is chained end to end across the edges it crosses
                            if (!runs.TryGetValue((0, 0), out var l)) runs[(0, 0)] = l = new List<(Vector3, Vector3)>();
                            l.Add((c.a, c.b)); runEdge.Add((c.edge, c.side));
                        }
                        if (c.kind == CityMeshes.ConKind.Rail && c.elev && c.rule.StartsWith("side-rail")) capsDeck[pass] += (c.capA ? 1 : 0) + (c.capB ? 1 : 0);
                        if (c.rule == "nose-block-deck") { noses[pass]++; if (pass == 0) c3.AppendLine(string.Format(DkInv, "{0}\t{1:0.0}\t{2:0.0}", c.edge, 0.5f * (c.a.x + c.b.x), 0.5f * (c.a.z + c.b.z))); }
                    }
                    // the deck noses: does a parapet arrive at each end of the block (within 3.5 m)?
                    foreach (var c in log)
                    {
                        if (c.stage == 0 || c.rule != "nose-block-deck") continue;
                        int tied = 0;
                        for (int end = 0; end < 2; end++)
                        {
                            var q = end == 0 ? c.a : c.b;
                            bool hit = false;
                            foreach (var o in log)
                            {
                                if (o.stage == 0 || o.kind != CityMeshes.ConKind.Rail || !o.rule.StartsWith("side-rail")) continue;
                                if ((o.a - q).sqrMagnitude < 3.5f * 3.5f || (o.b - q).sqrMagnitude < 3.5f * 3.5f) { hit = true; break; }
                            }
                            if (hit) tied++;
                        }
                        noseTied[pass, tied]++;
                        if (tied < 2) (pass == 0 ? c3alone0 : c3alone1).AppendLine(string.Format(DkInv, "{0}\t{1:0.0}\t{2:0.0}\t{3}", c.edge, 0.5f * (c.a.x + c.b.x), 0.5f * (c.a.z + c.b.z), tied));
                    }
                    // W-beam runs: pieces of one edge side chained end to end
                    foreach (var kv in runs)
                    {
                        var l = kv.Value;
                        var used = new bool[l.Count];
                        for (int i = 0; i < l.Count; i++)
                        {
                            if (used[i]) continue;
                            used[i] = true;
                            var who = runEdge[i];
                            float len = Vector3.Distance(l[i].a, l[i].b);
                            Vector3 head = l[i].a, tail = l[i].b;
                            bool grew = true;
                            while (grew)
                            {
                                grew = false;
                                for (int j = 0; j < l.Count; j++)
                                {
                                    if (used[j]) continue;
                                    if ((l[j].a - tail).sqrMagnitude < 0.36f) { tail = l[j].b; }
                                    else if ((l[j].b - head).sqrMagnitude < 0.36f) { head = l[j].a; }
                                    else if ((l[j].a - head).sqrMagnitude < 0.36f) { head = l[j].b; }
                                    else if ((l[j].b - tail).sqrMagnitude < 0.36f) { tail = l[j].a; }
                                    else continue;
                                    used[j] = true; len += Vector3.Distance(l[j].a, l[j].b); grew = true;
                                }
                            }
                            wbRuns[pass]++;
                            if (len < 20f)
                            {
                                wbShort[pass]++; wbShortM[pass] += len;
                                (pass == 0 ? c2 : c2on).AppendLine(string.Format(DkInv, "{0}\t{1}\t{2:0.0}\t{3:0.0}\t{4:0.0}", who.e, who.side, len, 0.5f * (head.x + tail.x), 0.5f * (head.z + tail.z)));
                            }
                        }
                    }
                    sb.AppendLine(string.Format(DkInv, "PASS {0}: rule 1 wall spans {1} ({2:0} m), rule 1b guardrail spans {3} ({4:0} m), rule 3 union-stub spans {5}, rule 4 short beams made wall {6} ({7:0} m)", pass == 0 ? "off" : "on",
                        CityMeshes.deckJoinedSpans, CityMeshes.deckJoinedM, CityMeshes.deckRailSpans, CityMeshes.deckRailM, CityMeshes.deckUnionStubSpans, CityMeshes.deckShortBeams, CityMeshes.deckShortBeamM));
                    // the cost: 12 deck tiles, each built alone, three times (the least time)
                    for (int i = 0; i < costTiles.Count; i++)
                    {
                        long k = costTiles[i];
                        double best = double.MaxValue;
                        for (int rep = 0; rep < 3; rep++)
                        {
                            var sw = System.Diagnostics.Stopwatch.StartNew();
                            world.EnsureTile((int)(k >> 32), (int)(uint)(k & 0xffffffff));
                            sw.Stop();
                            best = System.Math.Min(best, sw.Elapsed.TotalMilliseconds);
                            if (rep == 2) costTri[pass, i] = DeckTris(go);
                            world.DropAll();
                        }
                        costMs[pass, i] = best;
                    }
                    Object.DestroyImmediate(world);
                }
                File.WriteAllText(Path.Combine(dir, "cause2.tsv"), c2.ToString());
                File.WriteAllText(Path.Combine(dir, "cause2_after.tsv"), c2on.ToString());
                File.WriteAllText(Path.Combine(dir, "cause3.tsv"), c3.ToString());
                sb.AppendLine("PIECES in the built tiles (rule: pieces off | on, metres off | on):");
                var keys = new List<string>(res.Keys); keys.Sort(System.StringComparer.Ordinal);
                foreach (var k in keys) sb.AppendLine(string.Format(DkInv, "  {0,-22} {1,6} | {2,6}   {3,8:0} | {4,8:0} m", k, res[k][0], res[k][1], resM[k][0], resM[k][1]));
                sb.AppendLine(string.Format(DkInv, "W-BEAM RUNS: {0} | {1}; under 20 m: {2} ({3:0} m) | {4} ({5:0} m)", wbRuns[0], wbRuns[1], wbShort[0], wbShortM[0], wbShort[1], wbShortM[1]));
                sb.AppendLine($"CAPPED PARAPET ENDS ON STRUCTURE: {capsDeck[0]} | {capsDeck[1]}");
                sb.AppendLine($"DECK NOSE BLOCKS: {noses[0]} | {noses[1]}; a parapet arrives at both ends {noseTied[0, 2]} | {noseTied[1, 2]}, at one end {noseTied[0, 1]} | {noseTied[1, 1]}, at neither (stands alone) {noseTied[0, 0]} | {noseTied[1, 0]}");
                File.WriteAllText(Path.Combine(dir, "noses_alone_off.tsv"), c3alone0.ToString());
                File.WriteAllText(Path.Combine(dir, "noses_alone_on.tsv"), c3alone1.ToString());
                double m0 = 0, m1 = 0, w0 = 0, w1 = 0; long t0 = 0, t1 = 0; int tw0 = 0, tw1 = 0;
                sb.AppendLine("COST, 12 deck tiles (every Nth of the deck tile list): tile, ms off | on, triangles off | on");
                for (int i = 0; i < costTiles.Count; i++)
                {
                    long k = costTiles[i];
                    sb.AppendLine(string.Format(DkInv, "  {0},{1}  {2,7:0.0} | {3,7:0.0} ms   {4,8} | {5,8}", (int)(k >> 32), (int)(uint)(k & 0xffffffff), costMs[0, i], costMs[1, i], costTri[0, i], costTri[1, i]));
                    m0 += costMs[0, i]; m1 += costMs[1, i]; w0 = System.Math.Max(w0, costMs[0, i]); w1 = System.Math.Max(w1, costMs[1, i]);
                    t0 += costTri[0, i]; t1 += costTri[1, i]; tw0 = Mathf.Max(tw0, costTri[0, i]); tw1 = Mathf.Max(tw1, costTri[1, i]);
                }
                int nc = Mathf.Max(1, costTiles.Count);
                sb.AppendLine(string.Format(DkInv, "COST mean {0:0.0} | {1:0.0} ms, worst {2:0.0} | {3:0.0} ms; triangles mean {4} | {5}, worst {6} | {7}", m0 / nc, m1 / nc, w0, w1, t0 / nc, t1 / nc, tw0, tw1));
            }
            catch (System.Exception ex) { sb.AppendLine("FAILED " + ex); Debug.LogException(ex); code = 1; }
            finally { CityMeshes.DecksOn = was; CityMeshes.concreteLog = null; Object.DestroyImmediate(go); }
            File.WriteAllText(Path.Combine(dir, "census.txt"), sb.ToString());
            Debug.Log("[DeckCensus] done " + code + "\n" + sb);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static void DeckDumpConcrete(string path, float x0, float z0, float x1, float z1)
        {
            var log = CityMeshes.concreteLog;
            var sb = new StringBuilder("kind\trule\tedge\tside\tnode\ttile\tax\tay\taz\tbx\tby\tbz\tlen\thA\thB\tcapA\tcapB\telev\thold\tstage\tcutA\tcutB\n");
            if (log != null)
                foreach (var c in log)
                {
                    var m = (c.a + c.b) * 0.5f;
                    if (m.x < x0 || m.x > x1 || m.z < z0 || m.z > z1) continue;
                    sb.AppendLine(string.Format(DkInv, "{0}\t{1}\t{2}\t{3}\t{4}\t{5}_{6}\t{7:0.0}\t{8:0.00}\t{9:0.0}\t{10:0.0}\t{11:0.00}\t{12:0.0}\t{13:0.0}\t{14:0.00}\t{15:0.00}\t{16}\t{17}\t{18}\t{19}\t{20}\t{21}\t{22}",
                        c.kind, c.rule, c.edge, c.side, c.node, c.tx, c.tz, c.a.x, c.a.y, c.a.z, c.b.x, c.b.y, c.b.z, Vector3.Distance(c.a, c.b), c.hA, c.hB,
                        c.capA ? 1 : 0, c.capB ? 1 : 0, c.elev ? 1 : 0, c.hold ? 1 : 0, c.stage, c.cutA ? 1 : 0, c.cutB ? 1 : 0));
                }
            File.WriteAllText(path, sb.ToString());
        }
    }
}
