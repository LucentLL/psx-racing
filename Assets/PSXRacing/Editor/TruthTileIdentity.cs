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
    /// TRUTH-1220 round 3: the identity gate. Builds the same 300 city tiles (spread over the city by the map's own
    /// edges, every 85th edge's middle, distinct tiles) one at a time and writes, per tile, every mesh under it (render
    /// meshes and colliders): path, vertex and triangle counts per submesh, the material per slot, and an FNV hash of
    /// positions (0.1 mm), UV0 (1e-5) and triangles. Standalone on purpose (it runs on another branch's code too).
    ///   Unity -batchmode -executeMethod PSXRacing.EditorTools.TruthTileIdentity.Run   (PSX_TI_OUT = output file)
    /// </summary>
    public static class TruthTileIdentity
    {
        /// <summary>DOT-3: a combined run keeps the editor open after this phase.</summary>
        public static bool NoExit;
        public static void Run()
        {
            int code = 0; var inv = CultureInfo.InvariantCulture; var sb = new StringBuilder();
            string outPath = Environment.GetEnvironmentVariable("PSX_TI_OUT") ?? "tile_identity.txt";
            var go = new GameObject("~cityTI");
            try
            {
                var map = CityMap.Get(); PSXRacingBuilder.EnsureCityTextures();
                var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll();
                float T = CityMeshes.TileSize;
                var tiles = new List<(int, int)>(); var seen = new HashSet<long>();
                for (int i = 0; i < map.edges.Length && tiles.Count < 300; i += 85)
                {
                    var e = map.edges[i]; if (e.length < 1f) continue;
                    var p = e.PointAt(e.length * 0.5f);
                    int tx = Mathf.FloorToInt(p.x / T), tz = Mathf.FloorToInt(p.y / T);
                    if (seen.Add(((long)tx << 32) ^ (uint)tz)) tiles.Add((tx, tz));
                }
                var clock = System.Diagnostics.Stopwatch.StartNew();
                foreach (var (tx, tz) in tiles)
                {
                    world.EnsureRing(new Vector3((tx + 0.5f) * T, 0f, (tz + 0.5f) * T), 0);
                    var root = go.transform.Find($"Tile_{tx}_{tz}");
                    if (root == null) { sb.AppendLine($"T {tx} {tz} MISSING"); world.DropAll(); continue; }
                    var lines = new List<string>();
                    foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
                        if (mf.sharedMesh != null) lines.Add("R " + PathOf(mf.transform, root) + " " + Describe(mf.sharedMesh, mf.GetComponent<Renderer>()));
                    foreach (var mc in root.GetComponentsInChildren<MeshCollider>(true))
                        if (mc.sharedMesh != null) lines.Add("C " + PathOf(mc.transform, root) + " " + Describe(mc.sharedMesh, null));
                    lines.Sort(StringComparer.Ordinal);
                    sb.AppendLine($"T {tx} {tz} meshes {lines.Count}");
                    foreach (var l in lines) sb.AppendLine("  " + l);
                    world.DropAll();
                }
                sb.AppendLine(string.Format(inv, "# {0} tiles in {1:0} s", tiles.Count, clock.Elapsed.TotalSeconds));
            }
            catch (Exception ex) { sb.AppendLine("# FAILED " + ex); code = 1; }
            finally { UnityEngine.Object.DestroyImmediate(go); }
            File.WriteAllText(outPath, sb.ToString());
            if (Application.isBatchMode && !NoExit) EditorApplication.Exit(code);
        }

        static string PathOf(Transform t, Transform root)
        {
            var parts = new List<string>();
            while (t != null && t != root) { parts.Add(t.name.Replace(' ', '_')); t = t.parent; }
            parts.Reverse();
            return string.Join("/", parts);
        }

        static string Describe(Mesh m, Renderer r)
        {
            ulong h = 1469598103934665603UL;
            void Mix(long v) { unchecked { h ^= (ulong)v; h *= 1099511628211UL; } }
            var v3 = m.vertices; foreach (var v in v3) { Mix((long)Math.Round(v.x * 10000)); Mix((long)Math.Round(v.y * 10000)); Mix((long)Math.Round(v.z * 10000)); }
            var uv = m.uv; foreach (var u in uv) { Mix((long)Math.Round(u.x * 100000)); Mix((long)Math.Round(u.y * 100000)); }
            var sbm = new StringBuilder();
            for (int s = 0; s < m.subMeshCount; s++)
            {
                var tri = m.GetTriangles(s); Mix(-1 - s); foreach (int t in tri) Mix(t);
                string mat = r != null && r.sharedMaterials != null && s < r.sharedMaterials.Length && r.sharedMaterials[s] != null ? r.sharedMaterials[s].name.Replace(' ', '_') : "-";
                sbm.Append(" s").Append(s).Append(':').Append(tri.Length / 3).Append(':').Append(mat);
            }
            return "v" + m.vertexCount + sbm + " h" + h.ToString("x16");
        }
    }
}
