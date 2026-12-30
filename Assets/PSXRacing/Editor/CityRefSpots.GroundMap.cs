using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using PSXRacing.City;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// GROUND (12-24, slide 6: "sharp angles and random patches (often with concrete, too)"): WHAT LIES ON THE GROUND, read from
    /// the meshes CityMeshes.Build makes, seen straight from above, one byte a cell of half a metre. Needs no graphics card (runs
    /// in tools\citysim.ps1 too).
    ///   -executeMethod PSXRacing.EditorTools.CityRefSpots.RunGroundMap
    ///   PSX_GM_DIR, PSX_GM_TAG
    ///   PSX_GM_TILES  a file of "tx tz" lines; or PSX_GM_NEAR "uptown,tryon,i485west,h6;ring" = the tiles along those routes
    ///   PSX_GM_PART   "k/n"
    /// Written: gm_TAG_k.bin: "GMP2", int cells a side, int cells past each edge, float cell, then per tile int tx, int tz, the classes (a
    /// byte a cell, from the south-west) and the heights (ushort, 2 cm steps from -0.02, 0 nothing; the highest of two tiles counts): 0 nothing, 1 lawn, 2 ground concrete, 3 lot, yard or junction asphalt, 4 road, 5 walk or kerb, 6 mulch bed, 7 water,
    /// 8 a building's footprint, 9 a driveway, 10 another ground slot, 11 paver walk. tools/city/ground_map.py counts and draws.
    /// </summary>
    public static partial class CityRefSpots
    {
        /// <summary>The junction furniture the game stands up itself (signals, stop lines, crosswalks), as triangles beside the tile file: the pictures
        /// drawn without Unity need them. PSX_GM_SIGNALS=1 (12-25).</summary>
        static void GmSignals(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> bld, CityMeshes.TileMeshes tm, int tx, int tz, string path, StringBuilder log)
        {
            var occ = RoadsideOccupancy.Build(map, trims, bld, tm, tx, tz); var st = CitySignals.Build(map, trims, bld, tm, occ, tx, tz); var o = tm.origin;
            log.AppendLine($"signals {tx},{tz}: {st.junctions} junctions, {st.signalJunctions} with signals, {st.stopBars} stop lines, {st.heads.Count} heads, {st.poles.Count} poles, {st.stops.Count} stop signs");
            foreach (var j in CitySignals.All(map, trims)) if (Mathf.FloorToInt(j.centre.x / CityMeshes.TileSize) == tx && Mathf.FloorToInt(j.centre.y / CityMeshes.TileSize) == tz && j.approaches.Count > 0)
                log.AppendLine($"  junction n{string.Join("/", j.nodes)} at ({j.centre.x:0.0},{j.centre.y:0.0}) signal {j.signal}: " + string.Join("; ", j.approaches.Select(a => $"e{a.edge} {map.edges[a.edge].name} stop at ({a.at.x:0.0},{a.at.y:0.0})")));
            var ms = new List<Mesh> { st.mesh, st.lamps };
            if (RaEnv("PSX_GM_SIGNS") == "1")   // (GROUND 145) and the signs the game puts up: the structures and boards, the freeway guide signs
            {
                var gs = CitySigns.Build(map, trims, bld, tm, occ, tx, tz); ms.Add(gs.mesh); ms.Add(gs.guideMesh); log.AppendLine($"signs {tx},{tz}: {gs.signs.Count}, {gs.gantries} over the road, {gs.guides} beside it, {gs.refusedGantries} refused");
                foreach (var q in gs.signs) log.AppendLine($"  sign {q.kind} at ({q.pos.x:0.0},{q.pos.y:0.0}) legs ({q.legA.x:0.0},{q.legA.y:0.0}) ({q.legB.x:0.0},{q.legB.y:0.0})");
            }
            using (var w = new BinaryWriter(File.Create(path)))
                foreach (var m in ms)
                {
                    if (m == null) { w.Write(0); w.Write(0); continue; }
                    var v = m.vertices; var uv = m.uv; var t = m.triangles; w.Write(v.Length); w.Write(t.Length);
                    foreach (var q in v) { var r = Mathf.Abs(q.x) + Mathf.Abs(q.z) < 1200f && o.sqrMagnitude > 1e6f ? q + o : q; w.Write(r.x); w.Write(r.y); w.Write(r.z); }
                    for (int i = 0; i < v.Length; i++) { var q = i < uv.Length ? uv[i] : Vector2.zero; w.Write(q.x); w.Write(q.y); } foreach (int q in t) w.Write(q);
                }
        }

        /// <summary>PSX_GM_TREES=1 (GROUND 145): the foot of everything the game plants or stands up on the tile (trees, utility poles, sign posts, signal poles, lamps): kind, x, z, y, radius.</summary>
        static void GmFeet(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> bld, CityMeshes.TileMeshes tm, int tx, int tz, string path, StringBuilder log)
        {
            var inv = CultureInfo.InvariantCulture; var sb = new StringBuilder("kind\tx\tz\ty\tr\n"); var o = tm.origin; int n = 0;
            void Row(string kind, Vector3 f, float r) { if (Mathf.Abs(f.x) + Mathf.Abs(f.z) < 1200f && o.sqrMagnitude > 1e6f) f += o; n++; sb.AppendFormat(inv, "{0}\t{1:0.00}\t{2:0.00}\t{3:0.00}\t{4:0.00}\n", kind, f.x, f.z, f.y, r); }
            try
            {
                foreach (var l in tm.lamps) Row("lamp", l.foot, 0.13f); var tt = CityTrees.Build(map, trims, bld, tm, tx, tz);
                foreach (var t in tt.trees) Row("tree", t.foot, t.r); if (tt.signals != null) foreach (var p in tt.signals.poles) Row("signal pole", p.foot, 0.18f);
                if (tt.poles != null) foreach (var p in tt.poles.poles) Row("utility pole", p.foot, 0.16f); if (tt.signs != null) { foreach (var p in tt.signs.posts) Row("sign post", p.centre, 0.1f); foreach (var p in tt.signs.signs) if (p.legA == p.legB) Row("sign", new Vector3(p.pos.x, p.ground, p.pos.y), 0.1f); }
                if (tt.signals != null) foreach (var p in tt.signals.stops) Row("stop sign", p.foot, 0.05f); foreach (var p in tm.props) if (p.kind == CityPropKit.Mailbox || p.kind < CityPropKit.BldgFirst) Row(p.kind == CityPropKit.Mailbox ? "mailbox" : "prop " + p.kind, p.pos, 0.2f);
                if (tt.under != null && tt.under.mesh != null)
                {   // every plant: the triangles that hang together, its lowest point
                    var V = tt.under.mesh.vertices; var T = tt.under.mesh.triangles; var up = new int[V.Length]; for (int i = 0; i < up.Length; i++) up[i] = i; int Of(int i) { while (up[i] != i) i = up[i] = up[up[i]]; return i; }
                    for (int i = 0; i + 2 < T.Length; i += 3) { up[Of(T[i + 1])] = Of(T[i]); up[Of(T[i + 2])] = Of(T[i]); }
                    foreach (var g in Enumerable.Range(0, V.Length).GroupBy(Of)) { Vector3 lo = V[g.Key], hi = lo; foreach (int i in g) { lo = Vector3.Min(lo, V[i]); hi = Vector3.Max(hi, V[i]); } if (hi.y - lo.y < 0.02f) continue; Row("plant", new Vector3(0.5f * (lo.x + hi.x), lo.y, 0.5f * (lo.z + hi.z)), 0.5f * Mathf.Max(hi.x - lo.x, hi.z - lo.z)); }
                }
            }
            catch (Exception ex) { log.AppendLine($"feet {tx},{tz} FAILED {ex.GetType().Name} {ex.Message} " + (ex.StackTrace ?? "").Split((char)10)[0]); }
            File.WriteAllText(path, sb.ToString()); log.AppendLine($"feet {tx},{tz}: {n}");
        }

        /// <summary>PSX_GM_WHO "x,z;x,z": who lays each triangle over the point, by the names of the methods (12-25).</summary>
        static void GmWho(string ask, int tx, int tz, StringBuilder log)
        {
            CityMeshes.ProvHook = null; if (ask == null) return; var inv = CultureInfo.InvariantCulture; float T = CityMeshes.TileSize;
            var pts = ask.Split(';').Select(l => l.Split(',')).Select(q => new Vector2(float.Parse(q[0], inv) - tx * T, float.Parse(q[1], inv) - tz * T)).ToArray(); System.Reflection.FieldInfo vf = null;
            CityMeshes.ProvHook = (bk, t, from) =>
            {
                vf ??= bk.GetType().GetField("v"); var v = (List<Vector3>)vf.GetValue(bk);
                for (int i = from; i + 2 < t.Count; i += 3)
                {
                    Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]]; float d = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z); if (Mathf.Abs(d) < 1e-7f) continue;
                    foreach (var p in pts)
                    {
                        float x = ((p.x - a.x) * (c.z - a.z) - (c.x - a.x) * (p.y - a.z)) / d, y = ((b.x - a.x) * (p.y - a.z) - (p.x - a.x) * (b.z - a.z)) / d; if (x < -1e-4f || y < -1e-4f || x + y > 1.0001f) continue;
                        var by = new System.Diagnostics.StackTrace(false).GetFrames().Select(f => f.GetMethod()?.Name).Where(m => m != null && m != "Quad" && m != "Tri" && m != "Up" && !m.Contains("GmWho")).Take(5);
                        log.AppendLine($"who {p.x + tx * T:0.0},{p.y + tz * T:0.0} tile {tx},{tz}: y {a.y + x * (b.y - a.y) + y * (c.y - a.y):0.000} by {string.Join(" < ", by)} | ({a.x + tx * T:0.0},{a.z + tz * T:0.0}) ({b.x + tx * T:0.0},{b.z + tz * T:0.0}) ({c.x + tx * T:0.0},{c.z + tz * T:0.0})");
                    }
                }
            };
        }

        public static void RunGroundMap()
        {
            int code = 0; var log = new StringBuilder("GROUND MAP " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\n"); var inv = CultureInfo.InvariantCulture;
            string dir = RaEnv("PSX_GM_DIR", "gm"), tag = RaEnv("PSX_GM_TAG", "run"), part = RaEnv("PSX_GM_PART", "0/1"); Directory.CreateDirectory(dir);
            int k = int.Parse(part.Split('/')[0], inv), n = int.Parse(part.Split('/')[1], inv);
            try
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var map = CityMap.Get(); if (map == null) throw new Exception("no city data");
                var trims = CityWorld.TrimsFor(map); var bld = CityBuildings.Precompute(map);   // (as CityWorld.EnsureInit; no world, no scene)
                string bins = RaEnv("PSX_GM_BINS"); if (bins != null) Directory.CreateDirectory(bins);   // also as tile files, to look at (no trees in them: the game plants them)
                var noBld = bins != null ? bld : new Dictionary<long, List<CityBuildings.B>>();
                CityMeshes.DeadEndLog = new List<string>();
                float T = CityMeshes.TileSize; const int N = 512, Out = 96, W = N + 2 * Out; float c = T / N;   // (a road belongs to one tile and runs on into the next: 48 m past the edge too)
                var tiles = new List<(int x, int z)>();
                string list = RaEnv("PSX_GM_TILES"), near = RaEnv("PSX_GM_NEAR");
                if (list != null) foreach (var l in File.ReadAllLines(list)) { var q = l.Split(new[] { ' ', '\t', ',', '_' }, StringSplitOptions.RemoveEmptyEntries); if (q.Length >= 2 && int.TryParse(q[0], out int a) && int.TryParse(q[1], out int b)) tiles.Add((a, b)); }
                else
                {
                    var set = new HashSet<(int, int)>(); var want = (near ?? "uptown").Split(',');
                    void Add(IEnumerable<int> edges) { foreach (int ei in edges) { var e = map.edges[ei]; for (float s = 0f; s <= e.length; s += 60f) { var p = e.PointAt(s); int cx = Mathf.FloorToInt(p.x / T), cz = Mathf.FloorToInt(p.y / T); for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++) set.Add((cx + dx, cz + dz)); } } }
                    foreach (var r in map.routes) if (want.Contains(r.id)) Add(r.edges);
                    foreach (var f in CityTracks.Files) if (want.Contains(f.route.id)) Add(f.route.edges);
                    tiles.AddRange(set.OrderBy(t => t.Item2).ThenBy(t => t.Item1));
                }
                log.AppendLine($"{tiles.Count} tiles, part {k}/{n}; ready after {clock.Elapsed.TotalSeconds:0} s; survey lots {CityMeshes.SurveyLotsOn}, graph {map.graphHash:x8}");
                { string f = RaEnv("PSX_GM_MOUTHSEAT"); if (f != null) File.WriteAllLines(f, CityMeshes.MtTell(map, CityMeshes.SurfaceTrims(map, trims))); }   // (GROUND 145) every mouth on a greater road's edge: moved, or why not
                var cls = new byte[W * W]; var top = new float[W * W]; var cm = new byte[W * W * 2]; int done = 0;
                using (var w = new BinaryWriter(File.Create(Path.Combine(dir, $"gm_{tag}_{k}.bin"))))
                {
                    w.Write(Encoding.ASCII.GetBytes("GMP2")); w.Write(N); w.Write(Out); w.Write(c);
                    for (int i = tiles.Count * k / n; i < tiles.Count * (k + 1) / n; i++)
                    {
                        var (tx, tz) = tiles[i]; CityMeshes.TileMeshes tm = null;
                        CityMeshes.MouthLog = RaEnv("PSX_GM_MOUTHS") != null ? log : null;
                        GmWho(RaEnv("PSX_GM_WHO"), tx, tz, log); if (RaEnv("PSX_GM_PANTELL") == "1") CityMeshes.PanTell = t => log.AppendLine(t);
                        if (RaEnv("PSX_GM_MAIL") == "1") CityPropKit.BldgAssume = true;   // (no prefab here: the mailboxes' places are wanted)
                        CityMeshes.KrTrace = RaEnv("PSX_GM_KR") != "1" && RaEnv("PSX_GM_KR") != "2" ? null : k => { if (RaEnv("PSX_GM_KR") == "2" || CityMeshes.PvPatched(k.node)) log.AppendLine(string.Format(inv, "corner n{0} e{1}/{2} to e{3}/{4} kind {5} why {6}: {7} | {8}", k.node, k.e0, k.s0, k.e1, k.s1, k.kind, k.why, k.note, string.Join(" ", k.pts.Select(p => string.Format(inv, "{0:0.0},{1:0.0}", p.x, p.z))))); };
                        try { tm = CityMeshes.Build(map, trims, noBld, tx, tz); } catch (Exception ex) { log.AppendLine($"tile {tx},{tz} FAILED {ex.Message} " + (ex.StackTrace ?? "").Split((char)10)[0]); }
                        if (tm == null) continue;
                        if (bins != null && RaEnv("PSX_GM_TREES") == "1") GmFeet(map, trims, bld, tm, tx, tz, Path.Combine(bins, $"f{tx}_{tz}.tsv"), log);
                        if (bins != null) CityTileCache.Write(CityTileCache.PathOf(bins, tx, tz), tx, tz, CityTileCache.Encode(tm), CityMeshes.TakeLattice(), null);
                        if (bins != null && RaEnv("PSX_GM_SIGNALS") == "1") GmSignals(map, trims, bld, tm, tx, tz, Path.Combine(bins, $"s{tx}_{tz}.bin"), log);
                        string ask = RaEnv("PSX_GM_ASK");   // "x,z;x,z": why the cell there is what it is
                        if (ask != null) foreach (var l in ask.Split(';')) { var q = l.Split(','); var p = new Vector2(float.Parse(q[0], inv), float.Parse(q[1], inv)); if (Mathf.FloorToInt(p.x / T) == tx && Mathf.FloorToInt(p.y / T) == tz) log.AppendLine("ask " + CityMeshes.G3Ask(map, p) + CityMeshes.G4Why(map, p)); }
                        Array.Clear(cls, 0, cls.Length); for (int q = 0; q < top.Length; q++) top[q] = float.NegativeInfinity;
                        GmMesh(tm.ground, tm.groundSlots, false, cls, top, W, c, Out * c); GmMesh(tm.roads, tm.roadSlots, true, cls, top, W, c, Out * c); GmMesh(tm.water, null, false, cls, top, W, c, Out * c);
                        for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++)
                        {
                            var fl = map.FootprintsInTile(tx + dx, tz + dz); if (fl == null) continue;
                            foreach (int fi in fl) { var f = map.footprints[fi]; if (f.pts != null && f.pts.Length >= 3 && !f.replaced) GmPoly(f.pts, tx * T - Out * c, tz * T - Out * c, cls, W, c); }
                        }
                        for (int q = 0; q < top.Length; q++) { int h = float.IsNegativeInfinity(top[q]) ? 0 : Mathf.Clamp(Mathf.RoundToInt((top[q] + tm.origin.y) * 50f) + 1, 1, 65535); cm[2 * q] = (byte)h; cm[2 * q + 1] = (byte)(h >> 8); }
                        if (RaEnv("PSX_GM_LIFT") == "1") GmLift(map, tm, tx, tz, cls, top, W, Out, c, ask, log);
                        w.Write(tx); w.Write(tz); w.Write(cls); w.Write(cm); done++;
                        foreach (var m in new[] { tm.ground, tm.roads, tm.barriers, tm.kerbs, tm.water, tm.banks, tm.buildings, tm.buildingCollider, tm.lampPosts }) if (m != null) UnityEngine.Object.DestroyImmediate(m);
                        if (done % 50 == 0) File.WriteAllText(Path.Combine(dir, $"gm_{tag}_{k}.txt"), log + $"{done} tiles after {clock.Elapsed.TotalSeconds:0} s\n");
                    }
                }
                log.AppendLine(CityMeshes.G3Stats.Line()); log.AppendLine(CityMeshes.G4Stats.Line()); log.AppendLine($"seal {(CityMeshes.SealOn ? "ON" : "off")}: {CityMeshes.sealCorners} corners on {CityMeshes.sealSides} sides; lawn off walks {(CityMeshes.LawnWalkOn ? "ON" : "off")}: {CityMeshes.lawnWalkCut} lawn faces cut, {CityMeshes.lawnWalkM2:0} m2"); { double tk = 1.0 / System.Diagnostics.Stopwatch.Frequency; log.AppendLine($"time: scraps {CityMeshes.G4Stats.ticks * tk:0.0} s, lawn off walks {CityMeshes.lawnWalkTicks * tk:0.0} s, seal {CityMeshes.sealTicks * tk:0.0} s"); }
                log.AppendLine($"street ends run out on to a car park: {CityMeshes.DeadEndsPaved}; last feet before the next street: {CityMeshes.StreetMouthsLaid}"); File.WriteAllLines(Path.Combine(dir, $"ends_{tag}_{k}.tsv"), CityMeshes.DeadEndLog);
                log.AppendLine($"third road of a split: {LineModel.BeTurned} ends turned, {LineModel.BeShort} too short, {LineModel.BeWidened} widened, {LineModel.BeNoRoom} no room"); if (LineModel.BeTell != null && k == 0) File.WriteAllLines(Path.Combine(dir, $"splits_{tag}.tsv"), LineModel.BeTell);
                if (CityMeshes.ClLifted.Count > 0) { var cl = new List<int>(CityMeshes.ClLifted.Keys); cl.Sort((p, q) => Mathf.Abs(CityMeshes.ClLifted[q]).CompareTo(Mathf.Abs(CityMeshes.ClLifted[p]))); var sb = new StringBuilder($"corners on another road's edge: {cl.Count} junctions;"); foreach (int cn in cl) sb.Append($" n{cn} {CityMeshes.ClLifted[cn]:0.000}"); log.AppendLine(sb.ToString()); }
                if (CityMeshes.GmTaken.Count > 0) { var gl = new List<string>(); foreach (var gv in CityMeshes.GmTaken) gl.Add(FormattableString.Invariant($"{gv.x:0.0}\t{gv.z:0.0}\t{gv.y:0.00}")); File.WriteAllLines(Path.Combine(dir, "goremed_" + tag + "_" + k + ".tsv"), gl); log.AppendLine($"ramp strips in a paved median: {gl.Count} pieces taken out"); }
                { var sl = new List<int>(CityMeshes.ClSided.Keys); sl.Sort((p, q) => CityMeshes.ClSided[q].CompareTo(CityMeshes.ClSided[p])); var sb = new StringBuilder($"stored surfaces beside another road: {sl.Count}, {CityMeshes.ClSideRefused} refused, {CityMeshes.ClSideMs:0} ms;"); foreach (int cn in sl) sb.Append($" n{cn} {CityMeshes.ClSided[cn]:0.000}"); log.AppendLine(sb.ToString()); }
                log.AppendLine($"repair pieces: {CityMeshes.MendPlugs} asphalt laid, {CityMeshes.MendSeated} of them seated on the road as it is now, {CityMeshes.MendGone} not laid (their hole is gone), {CityMeshes.MendSlopes} slopes; sides of taken strips out: {CityMeshes.GmSidesGone}");
                log.AppendLine($"DONE {done} tiles after {clock.Elapsed.TotalSeconds:0} s");
            }
            catch (Exception ex) { log.AppendLine("FAILED " + ex); Debug.LogException(ex); code = 1; }
            File.WriteAllText(Path.Combine(dir, $"gm_{tag}_{k}.txt"), log.ToString()); Debug.Log(log.ToString());
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }

        /// <summary>Every patch of open ground in the yard parcels the survey reaches, whole city: PSX_GM_DIR\patches_TAG.tsv.</summary>
        public static void RunYardPatches()
        {
            int code = 0; var inv = CultureInfo.InvariantCulture; var clock = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                var map = CityMap.Get(); CityWorld.TrimsFor(map); CityBuildings.Precompute(map);
                var l = CityMeshes.G3Patches(map); var sb = new StringBuilder("x\tz\tm2\tparcel\tkind\tyard\n");
                foreach (var p in l) sb.AppendLine(string.Format(inv, "{0:0}\t{1:0}\t{2:0}\t{3}\t{4}\t{5}", p.at.x, p.at.y, p.m2, p.parcel, p.kind, p.yard ? 1 : 0));
                File.WriteAllText(Path.Combine(RaEnv("PSX_GM_DIR", "gm"), "patches_" + RaEnv("PSX_GM_TAG", "run") + ".tsv"), sb.ToString());
                Debug.Log($"{l.Count} patches after {clock.Elapsed.TotalSeconds:0} s");
            }
            catch (Exception ex) { Debug.LogException(ex); code = 1; }
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }

        /// <summary>How far the lawn that is drawn stands over the lattice a thing on it is laid on (CityMeshes.LatticeAt): the wood floor's question.</summary>
        static void GmLift(CityMap map, CityMeshes.TileMeshes tm, int tx, int tz, byte[] cls, float[] top, int W, int Out, float c, string ask, StringBuilder log)
        {
            var bins = new int[12]; int all = 0; float T = CityMeshes.TileSize;   // under -2 cm, then 0, 2, 3, 4, 5, 6, 8, 10, 15, 25 cm, more
            float[] up = { -0.02f, 0f, 0.02f, 0.03f, 0.04f, 0.05f, 0.06f, 0.08f, 0.10f, 0.15f, 0.25f };
            float D(int q) => top[q] + tm.origin.y - CityMeshes.LatticeAt(map, tx * T + (q % W - Out + 0.5f) * c, tz * T + (q / W - Out + 0.5f) * c);
            for (int z = Out; z < W - Out; z++) for (int x = Out; x < W - Out; x++) { int q = z * W + x; if (cls[q] != 1 || float.IsNegativeInfinity(top[q])) continue; float d = D(q); int b = 0; while (b < up.Length && d > up[b]) b++; bins[b]++; all++; }
            log.AppendLine($"lift {tx},{tz}: lawn over the lattice, cells to " + string.Join(" ", up.Select((u, i) => $"{u * 100f:0}cm:{100f * bins[i] / Math.Max(1, all):0.0}%")) + $" more:{100f * bins[11] / Math.Max(1, all):0.0}% of {all}");
            if (ask == null) return;
            foreach (var l in ask.Split(';')) { var g = l.Split(','); float x = float.Parse(g[0], CultureInfo.InvariantCulture), z = float.Parse(g[1], CultureInfo.InvariantCulture); if (Mathf.FloorToInt(x / T) != tx || Mathf.FloorToInt(z / T) != tz) continue; int q = (Mathf.FloorToInt((z - tz * T) / c) + Out) * W + Mathf.FloorToInt((x - tx * T) / c) + Out; log.AppendLine($"  at ({x:0.0},{z:0.0}) class {cls[q]}, {D(q) * 100f:0.0} cm over the lattice"); }
        }

        static byte GmClass(CityMeshes.Slot s)
        {
            if (CityMeshes.RoadSlot((int)s, out int prof, out _)) return (byte)(prof == CityMeshes.JunctionProfile ? 3 : 4);   // (a junction's slab and a lot wear the same slot)
            switch (s)
            {
                case CityMeshes.Slot.Ground: return 1;
                case CityMeshes.Slot.Concrete: case CityMeshes.Slot.Pavement: return 2;
                case CityMeshes.Slot.Water: return 7;
                case CityMeshes.Slot.Sidewalk: return 5;
                case CityMeshes.Slot.WalkPaver: return 11;
                case CityMeshes.Slot.MedianBed: return 6;
                default: return 10;
            }
        }

        static void GmMesh(Mesh m, CityMeshes.Slot[] slots, bool roads, byte[] cls, float[] top, int N, float c, float off)
        {
            if (m == null) return;
            var v = m.vertices; for (int i = 0; i < v.Length; i++) { v[i].x += off; v[i].z += off; }
            for (int s = 0; s < m.subMeshCount; s++)
            {
                byte k = slots == null ? (byte)7 : GmClass(slots[s]); var t = m.GetTriangles(s);
                for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    Vector3 a = v[t[i]], b = v[t[i + 1]], d = v[t[i + 2]];
                    float den = (b.x - a.x) * (d.z - a.z) - (d.x - a.x) * (b.z - a.z); if (Mathf.Abs(den) < 1e-7f) continue;
                    var nn = Vector3.Cross(b - a, d - a); if (nn.y <= 0.2f * nn.magnitude) continue;   // (a wall or an underside)
                    int x0 = Mathf.Max(0, Mathf.CeilToInt(Mathf.Min(a.x, Mathf.Min(b.x, d.x)) / c - 0.5f)), x1 = Mathf.Min(N - 1, Mathf.FloorToInt(Mathf.Max(a.x, Mathf.Max(b.x, d.x)) / c - 0.5f));
                    int z0 = Mathf.Max(0, Mathf.CeilToInt(Mathf.Min(a.z, Mathf.Min(b.z, d.z)) / c - 0.5f)), z1 = Mathf.Min(N - 1, Mathf.FloorToInt(Mathf.Max(a.z, Mathf.Max(b.z, d.z)) / c - 0.5f));
                    for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++)
                    {
                        float px = (x + 0.5f) * c - a.x, pz = (z + 0.5f) * c - a.z;
                        float u = (px * (d.z - a.z) - (d.x - a.x) * pz) / den, w = ((b.x - a.x) * pz - px * (b.z - a.z)) / den;
                        if (u < -1e-4f || w < -1e-4f || u + w > 1.0001f) continue;
                        float y = a.y + u * (b.y - a.y) + w * (d.y - a.y); int q = z * N + x;
                        if (y > top[q]) { top[q] = y; cls[q] = k; }
                    }
                }
            }
        }

        static void GmPoly(Vector2[] p, float ox, float oz, byte[] cls, int N, float c)
        {
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
            foreach (var q in p) { x0 = Mathf.Min(x0, q.x); z0 = Mathf.Min(z0, q.y); x1 = Mathf.Max(x1, q.x); z1 = Mathf.Max(z1, q.y); }
            int i0 = Mathf.Max(0, Mathf.FloorToInt((x0 - ox) / c)), i1 = Mathf.Min(N - 1, Mathf.CeilToInt((x1 - ox) / c)), j0 = Mathf.Max(0, Mathf.FloorToInt((z0 - oz) / c)), j1 = Mathf.Min(N - 1, Mathf.CeilToInt((z1 - oz) / c));
            for (int j = j0; j <= j1; j++) for (int i = i0; i <= i1; i++)
            {
                float x = ox + (i + 0.5f) * c, z = oz + (j + 0.5f) * c; bool inside = false;
                for (int a = 0, b = p.Length - 1; a < p.Length; b = a++) if ((p[a].y > z) != (p[b].y > z) && x < (p[b].x - p[a].x) * (z - p[a].y) / (p[b].y - p[a].y) + p[a].x) inside = !inside;
                if (inside) cls[j * N + i] = 8;
            }
        }
    }
}
