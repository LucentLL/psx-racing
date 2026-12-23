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
