using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// One line a city tile (BLDGCLT, 2026-12-23): the triangles and draws of its meshes, then a hash for every mesh and for its placements,
    /// lamps and house boxes. Two runs with other letters, or of two branches (it reads nothing a base branch lacks), are compared line by line:
    /// what a switch leaves alone, what it costs. Runs in CITYSIM.
    /// PSX_SIM_TILES_FILE = "x z" a line, PSX_SIM_EVERY = every n-th of them, PSX_SIM_PART = k/n, PSX_SIM_OUT, PSX_SIM_TAG.
    ///   -executeMethod PSXRacing.EditorTools.BldgIdent.Run
    /// PSX_SIM_TRI=1 also writes tri_tag_part.bin: every triangle of the ground's and roads' meshes (tile, mesh, hash of its corners, middle), so
    /// that two states can be compared triangle by triangle. BldgIdent.Where then says for a list of points ("x z" a line, PSX_SIM_POINTS) how far
    /// each is from the edge of the nearest pavement (minus: on it).
    /// </summary>
    public static class BldgIdent
    {
        static readonly string[] TriMeshes = { "ground", "roads", "kerbs", "banks", "barriers", "structure", "rail", "noiseWalls", "guardrails", "water" };
        static void Tris(BinaryWriter w, int x, int z, int mesh, Mesh m, Vector3 org)
        {
            var v = m.vertices; var uv = m.uv; bool hasUv = uv != null && uv.Length == v.Length;
            for (int s = 0; s < m.subMeshCount; s++)
            {
                var ix = m.GetTriangles(s);
                for (int i = 0; i + 2 < ix.Length; i += 3)
                {
                    ulong sum = 0;   // (whatever corner comes first)
                    for (int k = 0; k < 3; k++)
                    {
                        ulong h = 1469598103934665603UL; var q = v[ix[i + k]]; Mix(ref h, Mathf.RoundToInt(q.x * 1000f)); Mix(ref h, Mathf.RoundToInt(q.y * 1000f)); Mix(ref h, Mathf.RoundToInt(q.z * 1000f));
                        if (hasUv) { Mix(ref h, Mathf.RoundToInt(uv[ix[i + k]].x * 500f)); Mix(ref h, Mathf.RoundToInt(uv[ix[i + k]].y * 500f)); }
                        sum += h;
                    }
                    var c = (v[ix[i]] + v[ix[i + 1]] + v[ix[i + 2]]) / 3f + org;
                    w.Write((short)x); w.Write((short)z); w.Write((byte)mesh); w.Write((byte)s); w.Write((short)0); w.Write(sum); w.Write(c.x); w.Write(c.y); w.Write(c.z); w.Write(0f);
                }
            }
        }

        /// <summary>Everything that cuts a kerb or shapes the ground beside a street, as points in the plan: E a car park's entrance, L a car park (its
        /// outline), S a station, F a footprint (its outline), D a home's driveway (its foot and its end). Two states' lists say what MOVED.</summary>
        public static void Cuts()
        {
            string dir = Env("PSX_SIM_OUT", "simdump"), tag = Env("PSX_SIM_TAG", "x"); var part = Env("PSX_SIM_PART", "0/1").Split('/'); int pk = int.Parse(part[0]), pn = int.Parse(part[1]);
            var I = System.Globalization.CultureInfo.InvariantCulture; const System.Reflection.BindingFlags BF = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static;
            typeof(CityPropKit).GetField("BldgAssume")?.SetValue(null, true);
            var map = CityMap.Get(); CityMeshes.HouseMixPrime(map); var trims = CityMeshes.NodeTrims(map); var proc = CityBuildings.Precompute(map);
            var tiles = File.ReadAllLines(Env("PSX_SIM_TILES_FILE", Path.Combine(dir, "tiles.txt"))).Where(s => s.Length > 2).Select(s => s.Split(' ')).Select(s => (x: int.Parse(s[0]), z: int.Parse(s[1]))).ToList();
            var drives = (List<CityHouses.Driveway>)typeof(CityMeshes).GetField("tileDrives", BF).GetValue(null); var frame = typeof(CityMeshes).GetMethod("LotEntFrame", BF);
            using (var w = new StreamWriter(Path.Combine(dir, $"cuts_{tag}_{pk}.txt")))
            {
                if (Env("PSX_SIM_KEEP", "") is string kf && kf.Length > 0) CityHouses.KeepBytes = kf == "none" ? new byte[0] : File.ReadAllBytes(kf);
                void P(char c, Vector2 p, string more) => w.WriteLine(string.Format(I, "{0} {1:0.00} {2:0.00} {3}", c, p.x, p.y, more));
                void Ring(char c, Vector2[] r) { for (int i = 0; i < r.Length; i++) { Vector2 a = r[i], b = r[(i + 1) % r.Length]; int n = Mathf.Max(1, Mathf.CeilToInt((b - a).magnitude / 3f)); for (int k = 0; k < n; k++) P(c, Vector2.Lerp(a, b, k / (float)n), "0"); } }
                for (int i = pk; i < tiles.Count; i += pn)
                {
                    var tm = CityMeshes.Build(map, trims, proc, tiles[i].x, tiles[i].z);
                    foreach (var d in drives) { P('D', d.foot, d.toLot ? "1" : "0"); P('D', d.target, d.toLot ? "1" : "0"); }
                    foreach (var f in typeof(CityMeshes.TileMeshes).GetFields()) if (f.FieldType == typeof(Mesh) && f.GetValue(tm) is Mesh m && m != null) Object.DestroyImmediate(m);
                }
                if (pk == 0)
                {
                    foreach (var e in map.lotEntrances) { var a = new object[] { map.edges[e.edge], e.s, (int)e.side, null, null, null }; frame.Invoke(null, a); P('E', (Vector2)a[3], e.half.ToString("0.00", I)); }
                    foreach (var l in map.lots) Ring('L', l.ring);
                    foreach (var f in map.footprints) if (f.pts != null) Ring('F', f.pts);
                }
            }
            System.Console.WriteLine($"{pk}: {map.lotEntrances.Length} entrances, {map.lots.Length} lots, {map.stations.Length} stations, {map.footprints.Length} footprints");
        }

        /// <summary>THE STREET'S SURFACE as heights: on a 2 m grid, every upward face of the roads, the ground's paved submeshes (walks, median beds,
        /// pavers) and the kerbs within 3.5 m of a pavement's edge -> tops_tag_part.bin, a record a hit: tile x, z; grid x, z; the material (200 kerbs,
        /// 201 any other ground); the distance from the pavement's edge in decimetres; the height in mm. And everything of the rail, the noise walls, the
        /// barriers, the bridges' structure, the kerbs (upright faces: no ray from above meets them), guard rails and banks as corners (mesh 210 to 216) in solid_tag_part.bin. Two states are compared by tops.py.</summary>
        /// <summary>The rail's solve: every station's ground, bounds and height (rail_TAG.txt).</summary>
        public static void RailY()
        {
            string dir = Env("PSX_SIM_OUT", "."), tag = Env("PSX_IDENT_TAG", "x"); const System.Reflection.BindingFlags BF = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance; var I = System.Globalization.CultureInfo.InvariantCulture;
            typeof(CityPropKit).GetField("BldgAssume")?.SetValue(null, true);
            if (Env("PSX_SIM_KEEP", "") is string kf && kf.Length > 0) CityHouses.KeepBytes = kf == "none" ? new byte[0] : File.ReadAllBytes(kf);
            var map = CityMap.Get(); CityMeshes.HouseMixPrime(map); var trims = CityMeshes.NodeTrims(map); var proc = CityBuildings.Precompute(map);
            CityMeshes.Build(map, trims, proc, -1, 25);
            var T = typeof(CityRail); var ways = (System.Array)T.GetField("ways", BF).GetValue(null);
            using (var w = new StreamWriter(Path.Combine(dir, $"rail_{tag}.txt")))
                foreach (var q in ways)
                {
                    object F(string n) => q.GetType().GetField(n, BF).GetValue(q); int nb = (int)F("nb"), n = (int)F("n"); if (nb < 0) continue; var p = (Vector2[])F("p"); var tor = (float[])F("tor"); var gg = (float[])F("g"); var gl = (float[])F("gl"); var gr = (float[])F("gr"); var st = (System.Array)F("st"); if (p == null || tor == null) continue;
                    for (int i = 0; i <= n; i++) w.WriteLine(string.Format(I, "{0} {1} {2:0.000} {3:0.000} {4:0.0000} {5:0.0000} {6:0.0000} {7} {8:0.0000}", nb, i, p[i].x, p[i].y, gg == null ? 0f : gg[i], gl == null ? 0f : gl[i], gr == null ? 0f : gr[i], st == null ? "-" : System.Convert.ToInt32(st.GetValue(i)).ToString(), tor[i]));
                }
        }

        /// <summary>The bake's gate (CityHouses.KeepCheck): the right file passes; none, a cut one, a wider street and a higher street do not.</summary>
        public static void Gate()
        {
            const System.Reflection.BindingFlags BF = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static; var file = File.ReadAllBytes(Env("PSX_SIM_KEEP", ""));
            typeof(CityPropKit).GetField("BldgAssume")?.SetValue(null, true);
            var map = CityMap.Get(); CityMeshes.HouseMixPrime(map); var trims = CityMeshes.NodeTrims(map); var proc = CityBuildings.Precompute(map);
            void Say(string what, bool want, byte[] b, System.Action change = null, System.Action back = null)
            {
                CityHouses.KeepBytes = b; typeof(CityHouses).GetField("keepRead", BF).SetValue(null, false); change?.Invoke();
                var sw = System.Diagnostics.Stopwatch.StartNew(); bool ok; string why; try { ok = CityHouses.KeepCheck(map, trims, proc, out why); } catch (System.Exception ex) { ok = false; why = "threw " + ex.Message; }
                System.Console.WriteLine($"[Gate] {(ok == want ? "as it must" : "WRONG")}: {what}: {(ok ? "passes" : "stops")} ({sw.ElapsedMilliseconds} ms) {why}"); back?.Invoke();
            }
            var e = map.edges[1234]; float w0 = e.width; var y0 = e.stY == null ? null : (float[])e.stY.Clone();
            Say("the file", true, file);
            Say("no file", false, new byte[0]);
            Say("a file cut short", false, file.Take(file.Length / 2).ToArray());
            var other = (byte[])file.Clone(); other[5] ^= 1; Say("another graph", false, other);
            Say("one street 0.5 m wider", false, file, () => e.width = w0 + 0.5f, () => e.width = w0);
            Say("one street 0.1 m higher", false, file, () => { for (int i = 0; i < e.stY.Length; i++) e.stY[i] += 0.1f; }, () => e.stY = y0);
            Say("the file again", true, file);
        }

        /// <summary>The race routes as points every 8 m (routes.txt: id x z).</summary>
        public static void Routes()
        {
            var map = CityMap.Get(); var I = System.Globalization.CultureInfo.InvariantCulture; int n = 0;
            using (var w = new StreamWriter(Path.Combine(Env("PSX_SIM_OUT", "."), "routes.txt")))
                foreach (var r in map.routes) foreach (int ei in r.edges) { var e = map.edges[ei]; for (float s = 0f; s <= e.length; s += 8f) { var p = e.PointAt(s); w.WriteLine(string.Format(I, "{0} {1:0.0} {2:0.0}", r.id.Replace(' ', '_'), p.x, p.y)); n++; } }
            System.Console.WriteLine($"[Routes] {map.routes.Length} routes, {n} points");
        }

        public static void Tops()
        {
            string dir = Env("PSX_SIM_OUT", "simdump"), tag = Env("PSX_SIM_TAG", "x"); var part = Env("PSX_SIM_PART", "0/1").Split('/'); int pk = int.Parse(part[0]), pn = int.Parse(part[1]);
            typeof(CityPropKit).GetField("BldgAssume")?.SetValue(null, true);
            if (Env("PSX_SIM_KEEP", "") is string kf && kf.Length > 0) CityHouses.KeepBytes = kf == "none" ? new byte[0] : File.ReadAllBytes(kf);
            var map = CityMap.Get(); CityMeshes.HouseMixPrime(map); var trims = CityMeshes.NodeTrims(map); var proc = CityBuildings.Precompute(map);
            const System.Reflection.BindingFlags BF = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static; var I = System.Globalization.CultureInfo.InvariantCulture;
            var drives = (List<CityHouses.Driveway>)typeof(CityMeshes).GetField("tileDrives", BF).GetValue(null);
            var tiles = File.ReadAllLines(Env("PSX_SIM_TILES_FILE", Path.Combine(dir, "tiles.txt"))).Where(s => s.Length > 2).Select(s => s.Split(' ')).Select(s => (x: int.Parse(s[0]), z: int.Parse(s[1]))).ToList();
            const int N = 128; const float G = 2f, O = 0.37f; var far = new sbyte[N * N]; var known = new bool[N * N]; long hits = 0;
            using (var w = new BinaryWriter(new BufferedStream(File.Create(Path.Combine(dir, $"tops_{tag}_{pk}.bin")), 1 << 20)))
            using (var u = new BinaryWriter(new BufferedStream(File.Create(Path.Combine(dir, $"solid_{tag}_{pk}.bin")), 1 << 20)))
            using (var cw = new StreamWriter(Path.Combine(dir, $"cuts_{tag}_{pk}.txt")))
            using (var mw = new StreamWriter(Path.Combine(dir, $"mouths_{tag}_{pk}.txt")))
            {
                // the entrances' and the home driveways' slopes: the drawn surface from 1 m inside the street's edge to 12 m past it, every half metre, on three lines
                const int MV = 27; var mouths = new List<(char k, Vector2 m, Vector2 n, Vector2 t, float half)>(); var top = new List<float>(); var topS = new List<int>(); var mCell = new Dictionary<int, List<int>>(); var mP = new List<Vector2>();
                var eFrame = typeof(CityMeshes).GetMethod("LotEntFrame", BF); var eMouth = map.lotEntrances.Select(e => { var a = new object[] { map.edges[e.edge], e.s, (int)e.side, null, null, null }; eFrame.Invoke(null, a); return ('E', (Vector2)a[3], (Vector2)a[4], (Vector2)a[5], e.half); }).ToList();
                for (int i = pk; i < tiles.Count; i += pn)
                {
                    var tm = CityMeshes.Build(map, trims, proc, tiles[i].x, tiles[i].z); System.Array.Clear(known, 0, known.Length);
                    mouths.Clear(); top.Clear(); topS.Clear(); mCell.Clear(); mP.Clear(); var o2 = new Vector2(tm.origin.x, tm.origin.z);
                    foreach (var e in eMouth) if (e.Item2.x >= o2.x && e.Item2.y >= o2.y && e.Item2.x < o2.x + 256f && e.Item2.y < o2.y + 256f) mouths.Add(e);
                    foreach (var d in drives) if (d.foot.x >= o2.x && d.foot.y >= o2.y && d.foot.x < o2.x + 256f && d.foot.y < o2.y + 256f) mouths.Add(('D', d.foot, (d.target - d.foot).normalized, d.along, 1.6f));
                    // (PC139: with the county survey the mouths are the grade pass's own list, CityMeshes.MouthGrade.cs: S a home's, L a lot's)
                    if (typeof(CityMeshes).GetField("mouthRecs", BF)?.GetValue(null) is System.Collections.IList recs && recs.Count > 0)
                    {
                        mouths.Clear(); var rt = recs[0].GetType(); System.Reflection.FieldInfo RF(string n) => rt.GetField(n, BF | System.Reflection.BindingFlags.Instance);
                        var fF = RF("F"); var fn = RF("n"); var ft = RF("t"); var fh = RF("hw"); var fl = RF("lot");
                        foreach (var r in recs) { var F = (Vector2)fF.GetValue(r); if (F.x >= o2.x && F.y >= o2.y && F.x < o2.x + 256f && F.y < o2.y + 256f) mouths.Add(((bool)fl.GetValue(r) ? 'L' : 'S', F, (Vector2)fn.GetValue(r), (Vector2)ft.GetValue(r), (float)fh.GetValue(r))); }
                    }
                    foreach (var q in mouths) for (int l = -1; l <= 1; l++) for (int k = 0; k < MV; k++) { var p = q.m + q.n * (k * 0.5f - 1f) + q.t * (0.6f * l * q.half) - o2; int cell = Mathf.FloorToInt(p.x / 4f) * 1000 + Mathf.FloorToInt(p.y / 4f); if (!mCell.TryGetValue(cell, out var cl)) mCell[cell] = cl = new List<int>(8); cl.Add(mP.Count); mP.Add(p); top.Add(float.NaN); topS.Add(0); }
                    void Drape(Mesh m, System.Func<int, int> slotOf)
                    {
                        if (m == null || mP.Count == 0) return; var v = m.vertices;
                        for (int s = 0; s < m.subMeshCount; s++)
                        {
                            var ix = m.GetTriangles(s); int slot = slotOf(s);
                            for (int k = 0; k + 2 < ix.Length; k += 3)
                            {
                                Vector3 a = v[ix[k]], b = v[ix[k + 1]], c = v[ix[k + 2]]; float D = (b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x); if (Mathf.Abs(D) < 1e-5f) continue;
                                int x0 = Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)) / 4f), x1 = Mathf.FloorToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x)) / 4f), z0 = Mathf.FloorToInt(Mathf.Min(a.z, Mathf.Min(b.z, c.z)) / 4f), z1 = Mathf.FloorToInt(Mathf.Max(a.z, Mathf.Max(b.z, c.z)) / 4f);
                                for (int cx = x0; cx <= x1; cx++) for (int cz = z0; cz <= z1; cz++) if (mCell.TryGetValue(cx * 1000 + cz, out var cl)) foreach (int q in cl)
                                {
                                    var p = mP[q]; float wb = ((p.x - a.x) * (c.z - a.z) - (p.y - a.z) * (c.x - a.x)) / D, wc = ((b.x - a.x) * (p.y - a.z) - (b.z - a.z) * (p.x - a.x)) / D; if (wb < 0f || wc < 0f || wb + wc > 1f) continue;
                                    float y = a.y + wb * (b.y - a.y) + wc * (c.y - a.y) + tm.origin.y; if (!(y <= top[q])) { top[q] = y; topS[q] = slot; }
                                }
                            }
                        }
                    }
                    Drape(tm.roads, s => (int)tm.roadSlots[s]); Drape(tm.ground, s => (int)tm.groundSlots[s]); Drape(tm.structure, s => 213);
                    for (int q = 0; q < mouths.Count; q++) { var g = mouths[q]; var sb = new StringBuilder(string.Format(I, "{0} {1:0.00} {2:0.00} {3:0.00}", g.k, g.m.x, g.m.y, g.half)); for (int k = 0; k < 3 * MV; k++) { float y = top[q * 3 * MV + k]; sb.Append(' ').Append(float.IsNaN(y) ? "-" : Mathf.RoundToInt(y * 1000f) + "/" + topS[q * 3 * MV + k]); } mw.WriteLine(sb.ToString()); }
                    foreach (var d in drives) cw.WriteLine(string.Format(I, "D {0:0.00} {1:0.00} {2}", d.foot.x, d.foot.y, d.toLot ? 1 : 0));
                    void Raster(Mesh m, System.Func<int, int> slotOf)
                    {
                        if (m == null) return; var v = m.vertices;
                        for (int s = 0; s < m.subMeshCount; s++)
                        {
                            int slot = slotOf(s); var ix = m.GetTriangles(s);
                            for (int k = 0; k + 2 < ix.Length; k += 3)
                            {
                                Vector3 a = v[ix[k]], b = v[ix[k + 1]], c = v[ix[k + 2]]; float D = (b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x);
                                if (Mathf.Abs(D) < 1e-5f) continue;
                                int x0 = Mathf.Max(0, Mathf.CeilToInt((Mathf.Min(a.x, Mathf.Min(b.x, c.x)) - O) / G)), x1 = Mathf.Min(N - 1, Mathf.FloorToInt((Mathf.Max(a.x, Mathf.Max(b.x, c.x)) - O) / G));
                                int z0 = Mathf.Max(0, Mathf.CeilToInt((Mathf.Min(a.z, Mathf.Min(b.z, c.z)) - O) / G)), z1 = Mathf.Min(N - 1, Mathf.FloorToInt((Mathf.Max(a.z, Mathf.Max(b.z, c.z)) - O) / G));
                                for (int gz = z0; gz <= z1; gz++)
                                    for (int gx = x0; gx <= x1; gx++)
                                    {
                                        float px = gx * G + O, pz = gz * G + O, wb = ((px - a.x) * (c.z - a.z) - (pz - a.z) * (c.x - a.x)) / D, wc = ((b.x - a.x) * (pz - a.z) - (b.z - a.z) * (px - a.x)) / D;
                                        if (wb < 0f || wc < 0f || wb + wc > 1f) continue;
                                        int q = gz * N + gx;
                                        if (!known[q]) { known[q] = true; far[q] = 127; if (map.NearestRoadPoint(new Vector2(px + tm.origin.x, pz + tm.origin.z), 30f, false, out int e, out _, out float d)) far[q] = (sbyte)Mathf.Clamp(Mathf.RoundToInt((d - map.edges[e].width * 0.5f) * 10f), -127, 127); }
                                        if (far[q] > 35) continue;
                                        w.Write((short)tiles[i].x); w.Write((short)tiles[i].z); w.Write((byte)gx); w.Write((byte)gz); w.Write((byte)slot); w.Write(far[q]); w.Write(Mathf.RoundToInt((a.y + wb * (b.y - a.y) + wc * (c.y - a.y) + tm.origin.y) * 1000f)); hits++;
                                    }
                            }
                        }
                    }
                    Raster(tm.roads, s => (int)tm.roadSlots[s]); Raster(tm.kerbs, s => 200);
                    Raster(tm.ground, s => tm.groundSlots[s] == CityMeshes.Slot.Sidewalk || tm.groundSlots[s] == CityMeshes.Slot.MedianBed || tm.groundSlots[s] == CityMeshes.Slot.WalkPaver ? (int)tm.groundSlots[s] : 201);
                    void Solid(Mesh m, byte id) { if (m == null) return; var v = m.vertices; for (int s = 0; s < m.subMeshCount; s++) foreach (int k in m.GetTriangles(s)) { u.Write((short)tiles[i].x); u.Write((short)tiles[i].z); u.Write(id); u.Write((byte)s); u.Write((short)0); u.Write(v[k].x + tm.origin.x); u.Write(v[k].y + tm.origin.y); u.Write(v[k].z + tm.origin.z); } }
                    // the kerb mesh holds two things: the road edges' own faces and raised kerbs (214), and the faces from a sheet's open edge down to the lawn
                    // (Skirts: upright, their texture counted in metres of height; 217), which follow the lawn by design
                    void Kerbs(Mesh m)
                    {
                        if (m == null) return; var v = m.vertices; var uv = m.uv; var ix = m.triangles;
                        for (int k = 0; k + 2 < ix.Length; k += 3)
                        {
                            var n3 = Vector3.Cross(v[ix[k + 1]] - v[ix[k]], v[ix[k + 2]] - v[ix[k]]); bool skirt = uv != null && uv.Length == v.Length && Mathf.Abs(n3.y) < 0.02f * n3.magnitude && Mathf.Max(uv[ix[k]].y, Mathf.Max(uv[ix[k + 1]].y, uv[ix[k + 2]].y)) > 0.0502f;
                            for (int c = 0; c < 3; c++) { u.Write((short)tiles[i].x); u.Write((short)tiles[i].z); u.Write((byte)(skirt ? 217 : 214)); u.Write((byte)0); u.Write((short)0); var q3 = v[ix[k + c]] + tm.origin; u.Write(q3.x); u.Write(q3.y); u.Write(q3.z); }
                        }
                    }
                    Solid(tm.rail, 210); Solid(tm.noiseWalls, 211); Solid(tm.barriers, 212); Solid(tm.structure, 213); Kerbs(tm.kerbs); Solid(tm.guardrails, 215); Solid(tm.banks, 216);
                    foreach (var f in typeof(CityMeshes.TileMeshes).GetFields()) if (f.FieldType == typeof(Mesh) && f.GetValue(tm) is Mesh m && m != null) Object.DestroyImmediate(m);
                }
                if (pk == 0)
                {
                    var frame = typeof(CityMeshes).GetMethod("LotEntFrame", BF);
                    foreach (var e in map.lotEntrances) { var a = new object[] { map.edges[e.edge], e.s, (int)e.side, null, null, null }; frame.Invoke(null, a); var q = (Vector2)a[3]; cw.WriteLine(string.Format(I, "E {0:0.00} {1:0.00} {2:0.00}", q.x, q.y, e.half)); }
                    foreach (var l in map.lots) for (int c = 0; c < l.ring.Length; c++) { Vector2 a = l.ring[c], b = l.ring[(c + 1) % l.ring.Length]; int n = Mathf.Max(1, Mathf.CeilToInt((b - a).magnitude / 3f)); for (int k = 0; k < n; k++) { var q = Vector2.Lerp(a, b, k / (float)n); cw.WriteLine(string.Format(I, "L {0:0.00} {1:0.00} 0", q.x, q.y)); } }
                }
            }
            System.Console.WriteLine($"{pk}: {hits} hits; kept ground: {CityHouses.KeepReport}");
        }

        public static void Where()
        {
            string dir = Env("PSX_SIM_OUT", "simdump"), tag = Env("PSX_SIM_TAG", "x"); var part = Env("PSX_SIM_PART", "0/1").Split('/'); int pk = int.Parse(part[0]), pn = int.Parse(part[1]);
            var map = CityMap.Get(); var I = System.Globalization.CultureInfo.InvariantCulture; int n = 0;
            using (var w = new StreamWriter(Path.Combine(dir, $"where_{tag}_{pk}.txt")))
                foreach (string l in File.ReadLines(Env("PSX_SIM_POINTS", "")))
                {
                    if (n++ % pn != pk) continue;
                    var s = l.Split(' '); var p = new Vector2(float.Parse(s[0], I), float.Parse(s[1], I));
                    float best = 99f; if (map.NearestRoadPoint(p, 30f, false, out int e, out _, out float d)) best = d - map.edges[e].width * 0.5f;
                    w.WriteLine(l + " " + best.ToString("0.00", I));
                }
            System.Console.WriteLine($"{pk}: {n} points");
        }

        static string Env(string k, string d) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }

        public static void Run()
        {
            string dir = Env("PSX_SIM_OUT", "simdump"), tag = Env("PSX_SIM_TAG", "x"); Directory.CreateDirectory(dir);
            var part = Env("PSX_SIM_PART", "0/1").Split('/'); int pk = int.Parse(part[0]), pn = int.Parse(part[1]), every = int.Parse(Env("PSX_SIM_EVERY", "1"));
            typeof(CityPropKit).GetField("BldgAssume")?.SetValue(null, true);   // (no prefab in CITYSIM; a branch without the pieces has no such switch)
            var map = CityMap.Get(); CityMeshes.HouseMixPrime(map); var trims = CityMeshes.NodeTrims(map); var proc = CityBuildings.Precompute(map);
            var tiles = File.ReadAllLines(Env("PSX_SIM_TILES_FILE", Path.Combine(dir, "tiles.txt"))).Where((s, i) => i % every == 0 && s.Length > 2)
                            .Select(s => s.Split(' ')).Select(s => (x: int.Parse(s[0]), z: int.Parse(s[1]))).ToList();
            var fields = typeof(CityMeshes.TileMeshes).GetFields();
            var sw = System.Diagnostics.Stopwatch.StartNew(); int done = 0;
            using (var tri = Env("PSX_SIM_TRI", "0") == "1" ? new BinaryWriter(new BufferedStream(File.Create(Path.Combine(dir, $"tri_{tag}_{pk}.bin")), 1 << 20)) : null)
            using (var w = new StreamWriter(Path.Combine(dir, $"ident_{tag}_{pk}.txt")))
                for (int i = pk; i < tiles.Count; i += pn)
                {
                    double t0 = sw.Elapsed.TotalMilliseconds;
                    var tm = CityMeshes.Build(map, trims, proc, tiles[i].x, tiles[i].z); double ms = sw.Elapsed.TotalMilliseconds - t0;
                    var sb = new StringBuilder(); long all = 0, bld = 0; int draws = 0;
                    foreach (var f in fields)
                    {
                        if (f.FieldType == typeof(Mesh))
                        {
                            var m = f.GetValue(tm) as Mesh; if (m == null) { sb.Append(' ').Append(f.Name).Append(":-"); continue; }
                            if (f.Name == "buildings" && Env("PSX_SIM_VERTS", "0") == "1")   // (one tile's building corners as text, to see WHAT differs)
                            {
                                var P = m.vertices; var U = m.uv; var C = m.colors32; var I = System.Globalization.CultureInfo.InvariantCulture;
                                using (var q = new StreamWriter(Path.Combine(dir, $"verts_{tag}_{tiles[i].x}_{tiles[i].z}.txt")))
                                    for (int k = 0; k < P.Length; k++) q.WriteLine(string.Format(I, "{0:R} {1:R} {2:R} {3:R} {4:R} {5},{6},{7},{8}", P[k].x, P[k].y, P[k].z, U.Length > k ? U[k].x : 0f, U.Length > k ? U[k].y : 0f, C.Length > k ? C[k].r : 0, C.Length > k ? C[k].g : 0, C.Length > k ? C[k].b : 0, C.Length > k ? C[k].a : 0));
                            }
                            int tk = System.Array.IndexOf(TriMeshes, f.Name); if (tri != null && tk >= 0) Tris(tri, tiles[i].x, tiles[i].z, tk, m, tm.origin);
                            ulong h = 1469598103934665603UL; long t = 0;
                            foreach (var q in m.vertices) { Mix(ref h, q.x); Mix(ref h, q.y); Mix(ref h, q.z); }
                            foreach (var q in m.uv) { Mix(ref h, q.x); Mix(ref h, q.y); }
                            if (Env("PSX_SIM_UV1", "0") == "1") { var u1 = new List<Vector4>(); m.GetUVs(1, u1); foreach (var q in u1) { Mix(ref h, q.x); Mix(ref h, q.y); Mix(ref h, q.z); Mix(ref h, q.w); } }   // (a wall's own numbers)
                            foreach (var c in m.colors32) Mix(ref h, c.r | c.g << 8 | c.b << 16 | c.a << 24);
                            for (int s = 0; s < m.subMeshCount; s++) { var ix = m.GetTriangles(s); foreach (int k in ix) Mix(ref h, k); t += ix.Length / 3; if (ix.Length > 0 && f.Name != "buildingCollider") draws++; }
                            if (f.Name != "buildingCollider") { all += t; if (f.Name == "buildings") bld += t; }
                            sb.Append(' ').Append(f.Name).Append(':').Append(h.ToString("x16")); Object.DestroyImmediate(m);
                        }
                        else if (f.Name == "props" || f.Name == "lamps" || f.Name == "houseBoxes" || f.Name == "streetTrees" || f.Name == "solids")
                        {
                            ulong h = 1469598103934665603UL; int n = 0;
                            if (f.GetValue(tm) is IEnumerable l) foreach (var o in l) { n++; foreach (var g in o.GetType().GetFields().Where(g => !g.IsStatic)) MixAny(ref h, g.GetValue(o)); }
                            sb.Append(' ').Append(f.Name).Append(':').Append(n).Append('/').Append(h.ToString("x16"));
                        }
                    }
                    w.WriteLine($"{tiles[i].x},{tiles[i].z} T{all} B{bld} D{draws} M{ms:0}{sb}"); done++;
                    if (done % 50 == 0) { w.Flush(); System.Console.WriteLine($"{pk}: {done} tiles, {sw.Elapsed.TotalSeconds / done:0.00} s each"); }
                }
            System.Console.WriteLine($"{pk}: {done} tiles in {sw.Elapsed.TotalSeconds:0} s");
        }

        static void MixAny(ref ulong h, object o)
        {
            if (o is float f) Mix(ref h, f);
            else if (o is int i) Mix(ref h, i);
            else if (o is byte b) Mix(ref h, b);
            else if (o is bool t) Mix(ref h, t ? 1 : 0);
            else if (o is Vector2 v) { Mix(ref h, v.x); Mix(ref h, v.y); }
            else if (o is Vector3 q) { Mix(ref h, q.x); Mix(ref h, q.y); Mix(ref h, q.z); }
            else if (o is Color32 c) Mix(ref h, c.r | c.g << 8 | c.b << 16 | c.a << 24);
            else if (o is Quaternion r) { Mix(ref h, r.x); Mix(ref h, r.y); Mix(ref h, r.z); Mix(ref h, r.w); }
            else if (o != null) foreach (char k in o.ToString()) Mix(ref h, k);
        }
        static void Mix(ref ulong h, float f) => Mix(ref h, System.BitConverter.SingleToInt32Bits(f));
        static void Mix(ref ulong h, int v) { for (int b = 0; b < 4; b++) { h ^= (ulong)((v >> (8 * b)) & 0xFF); h *= 1099511628211UL; } }
    }
}
