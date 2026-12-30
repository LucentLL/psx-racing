// CITYSIM jobs: what the runner does with the generator beyond calling an editor job as it stands.
// (extern alias: Unity's own value types; the plain UnityEngine names are the stand-in's)
extern alias unity;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using PSXRacing.City;
using UnityEngine;
using Vector2 = unity::UnityEngine.Vector2;
using Vector3 = unity::UnityEngine.Vector3;
using Mathf = unity::UnityEngine.Mathf;

namespace CitySim
{
    static class Jobs
    {
        const ulong Fnv0 = 1469598103934665603UL, FnvP = 1099511628211UL;
        static void Mix(ref ulong h, long v) { for (int b = 0; b < 8; b++) { h ^= (ulong)((v >> (8 * b)) & 0xFF); h *= FnvP; } }
        static unsafe long F(float f) => *(int*)&f;

        /// <summary>The tiles CityTileIdentity picks (every 1/want-th node's tile) or TruthTileIdentity picks (every 85th edge's middle).</summary>
        static List<(int x, int z)> Pick(CityMap map, string file, int want, string style)
        {
            var l = new List<(int, int)>(); var seen = new HashSet<long>(); float T = CityMeshes.TileSize;
            if (file != null) { foreach (var ln in File.ReadAllLines(file)) { var q = ln.Split(new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries); if (q.Length >= 2 && int.TryParse(q[0], out int x) && int.TryParse(q[1], out int z) && seen.Add(((long)x << 32) ^ (uint)z)) l.Add((x, z)); } return l; }
            if (style == "truth")
            {
                for (int i = 0; i < map.edges.Length && l.Count < want; i += 85) { var e = map.edges[i]; if (e.length < 1f) continue; var p = e.PointAt(e.length * 0.5f); int tx = Mathf.FloorToInt(p.x / T), tz = Mathf.FloorToInt(p.y / T); if (seen.Add(((long)tx << 32) ^ (uint)tz)) l.Add((tx, tz)); }
                return l;
            }
            int stride = Mathf.Max(1, map.nodes.Length / want);
            for (int i = 0; i < map.nodes.Length && l.Count < want; i += stride) { var p = map.nodes[i]; int tx = Mathf.FloorToInt(p.x / T), tz = Mathf.FloorToInt(p.y / T); if (seen.Add(((long)tx << 32) ^ (uint)tz)) l.Add((tx, tz)); }
            return l;
        }

        /// <summary>CityTileIdentity's dump ("bits": every bit of every float) or TruthTileIdentity's ("truth": 0.1 mm), for a part of the tiles.</summary>
        public static int Identity(string outFile, string tilesFile, int want, string part, string style)
        {
            var w = Stopwatch.StartNew(); var map = CityMap.Get(); if (map == null) { Console.Error.WriteLine("no city data"); return 1; }
            Console.WriteLine($"  map: {map.nodes.Length} nodes, {map.edges.Length} edges, graph {map.graphHash:x8} ({w.Elapsed.TotalSeconds:0.0} s)");
            var tiles = Pick(map, tilesFile, want, style); int pk = 0, pn = 1; if (part != null) { var q = part.Split('/'); pk = int.Parse(q[0]); pn = int.Parse(q[1]); }
            var go = new GameObject("~tileIdentity"); var world = go.AddComponent<CityWorld>(); var sb = new StringBuilder(); int done = 0; double first = -1;
            if (style == "truth") { world.EnsureRing(Vector3.zero, 0); world.DropAll(); }
            for (int i = 0; i < tiles.Count; i++)
            {
                if (i % pn != pk) continue; var t = tiles[i];
                world.DropAll(); world.EnsureRing(new Vector3((t.x + 0.5f) * CityMeshes.TileSize, 0f, (t.z + 0.5f) * CityMeshes.TileSize), 0);
                if (first < 0) { first = w.Elapsed.TotalSeconds; Console.WriteLine($"  first tile stood at {first:0.0} s"); }
                if (VertsDir != null) Verts(go, t.x, t.z); var lines = style == "truth" ? Truth(go.transform.Find($"Tile_{t.x}_{t.z}")) : Bits(go); lines.Sort(StringComparer.Ordinal);
                sb.Append("#").Append(i).Append('\n').Append(style == "truth" ? $"T {t.x} {t.z} meshes {lines.Count}" : $"TILE {t.x},{t.z}\t{lines.Count} entries").Append("\r\n"); foreach (var l in lines) sb.Append(style == "truth" ? "  " : "").Append(l).Append("\r\n"); done++;
            }
            world.DropAll(); UnityEngine.Object.DestroyImmediate(go);
            File.WriteAllText(outFile, sb.ToString());
            Console.WriteLine($"  {done} of {tiles.Count} tiles in {w.Elapsed.TotalSeconds - Math.Max(0, first):0.0} s after the first");
            return 0;
        }

        static readonly string VertsDir = Environment.GetEnvironmentVariable("CITYSIM_VERTS");
        /// <summary>One file a tile: per mesh its path, then its corners in city meters (x, height, z).</summary>
        static void Verts(GameObject go, int tx, int tz)
        {
            Directory.CreateDirectory(VertsDir);
            using (var w = new BinaryWriter(File.Create(Path.Combine(VertsDir, tx + "_" + tz + ".vts"))))
                foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf == null || mf.sharedMesh == null) continue; var v = mf.sharedMesh.vertices; var o = mf.transform.position;
                    w.Write(TPath(mf.transform, go.transform)); w.Write(v.Length); foreach (var q in v) { w.Write(q.x + o.x); w.Write(q.y + o.y); w.Write(q.z + o.z); }
                }
        }

        static List<string> Bits(GameObject go)
        {
            var lines = new List<string>();
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf == null || mf.sharedMesh == null) continue;
                var m = mf.sharedMesh; ulong h = Fnv0; var tp = mf.transform.position; Mix(ref h, F(tp.x)); Mix(ref h, F(tp.y)); Mix(ref h, F(tp.z));
                foreach (var q in m.vertices) { Mix(ref h, (F(q.x) << 32) ^ (uint)F(q.z)); Mix(ref h, F(q.y)); }
                ulong hu = Fnv0; foreach (var uv in m.uv) Mix(ref hu, (F(uv.x) << 32) ^ (uint)F(uv.y));
                foreach (var col in m.colors32) Mix(ref hu, (col.r << 24) | (col.g << 16) | (col.b << 8) | col.a);
                var tri = new StringBuilder(); ulong ht = Fnv0;
                for (int s = 0; s < m.subMeshCount; s++) { var ix = m.GetTriangles(s); tri.Append(ix.Length / 3).Append(','); foreach (int v in ix) Mix(ref ht, v); }
                var mr = mf.GetComponent<MeshRenderer>(); var mats = new StringBuilder();
                if (mr != null) foreach (var mat in mr.sharedMaterials) mats.Append(mat != null ? mat.name : "-").Append('|');
                lines.Add($"M {TPath(mf.transform, go.transform)}\tv {m.vertexCount}\tt {tri}\tpos {h:x16}\tuv {hu:x16}\ttri {ht:x16}\tmat {mats}\tgeom {Geom(m):x16}");
            }
            foreach (var mc in go.GetComponentsInChildren<MeshCollider>(true))
            {
                if (mc == null || mc.sharedMesh == null) continue;
                var m = mc.sharedMesh; ulong h = Fnv0;
                foreach (var q in m.vertices) { Mix(ref h, (F(q.x) << 32) ^ (uint)F(q.z)); Mix(ref h, F(q.y)); }
                foreach (int v in m.triangles) Mix(ref h, v);
                lines.Add($"C {TPath(mc.transform, go.transform)}\tv {m.vertexCount}\tcol {h:x16}\tgeom {Geom(m):x16}");
            }
            return lines;
        }
        static ulong Geom(Mesh m)
        {
            var v = m.vertices; var t = m.triangles; var hs = new List<ulong>(t.Length / 3); var k = new long[3];
            for (int i = 0; i + 2 < t.Length; i += 3)
            {
                for (int j = 0; j < 3; j++) { var q = v[t[i + j]]; k[j] = (long)Mathf.Round(q.x * 1000f) * 73856093L ^ (long)Mathf.Round(q.y * 1000f) * 19349663L ^ (long)Mathf.Round(q.z * 1000f) * 83492791L; }
                Array.Sort(k); ulong h = Fnv0; Mix(ref h, k[0]); Mix(ref h, k[1]); Mix(ref h, k[2]); hs.Add(h);
            }
            hs.Sort(); ulong all = Fnv0; foreach (var h in hs) Mix(ref all, (long)h); return all;
        }
        static string TPath(Transform t, Transform root) { var parts = new List<string>(); for (var x = t; x != null && x != root; x = x.parent) parts.Add(x.name); parts.Reverse(); return string.Join("/", parts); }

        static List<string> Truth(Transform root)
        {
            var lines = new List<string>(); if (root == null) return lines;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true)) if (mf.sharedMesh != null) lines.Add("R " + TPath(mf.transform, root).Replace(' ', '_') + " " + Describe(mf.sharedMesh, mf.GetComponent<Renderer>()));
            foreach (var mc in root.GetComponentsInChildren<MeshCollider>(true)) if (mc.sharedMesh != null) lines.Add("C " + TPath(mc.transform, root).Replace(' ', '_') + " " + Describe(mc.sharedMesh, null));
            return lines;
        }
        static string Describe(Mesh m, Renderer r)
        {
            ulong h = Fnv0; void M(long v) { unchecked { h ^= (ulong)v; h *= FnvP; } }
            foreach (var v in m.vertices) { M((long)Math.Round(v.x * 10000)); M((long)Math.Round(v.y * 10000)); M((long)Math.Round(v.z * 10000)); }
            foreach (var u in m.uv) { M((long)Math.Round(u.x * 100000)); M((long)Math.Round(u.y * 100000)); }
            var sbm = new StringBuilder();
            for (int s = 0; s < m.subMeshCount; s++) { var tri = m.GetTriangles(s); M(-1 - s); foreach (int t in tri) M(t); string mat = r != null && r.sharedMaterials != null && s < r.sharedMaterials.Length && r.sharedMaterials[s] != null ? r.sharedMaterials[s].name.Replace(' ', '_') : "-"; sbm.Append(" s").Append(s).Append(':').Append(tri.Length / 3).Append(':').Append(mat); }
            return "v" + m.vertexCount + sbm + " h" + h.ToString("x16");
        }
    }
}
