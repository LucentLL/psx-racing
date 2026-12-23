using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ROADS-2D: MESH IDENTITY for a bake gate. 300 city tiles spread over the map (every 1/300th of the nodes, by
    /// index; their tiles, deduplicated, in order) are built one at a time (CityWorld.EnsureRing(tile centre, 0), as
    /// play builds them) and EVERY mesh under the world is written: its path, vertex count, each submesh's triangle
    /// count, a hash of positions / UVs / triangles / colours, its renderer's material names (the slots); every
    /// MeshCollider likewise (its mesh's positions and triangles). Run it with one code base, then the other, in one
    /// sandbox (the same data): equal lines = equal meshes. Uses only APIs old code also has.
    ///   PSX_TI_TAG (name), PSX_TI_N (tiles, default 300) -> &lt;project&gt;/PSXRacing_tile_identity_&lt;tag&gt;.txt
    ///   -executeMethod PSXRacing.EditorTools.CityTileIdentity.Run
    /// </summary>
    public static class CityTileIdentity
    {
        const ulong Fnv0 = 1469598103934665603UL, FnvP = 1099511628211UL;
        static void Mix(ref ulong h, long v) { for (int b = 0; b < 8; b++) { h ^= (ulong)((v >> (8 * b)) & 0xFF); h *= FnvP; } }
        static long F(float f) => System.BitConverter.SingleToInt32Bits(f);

        public static void Run()
        {
            string tag = System.Environment.GetEnvironmentVariable("PSX_TI_TAG") ?? "RUN";
            int want = int.TryParse(System.Environment.GetEnvironmentVariable("PSX_TI_N"), out int wn) ? wn : 300;
            var sb = new StringBuilder();
            string file = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "PSXRacing_tile_identity_" + tag + ".txt");
            int code = 0;
            try
            {
                var map = CityMap.Get();
                PSXRacingBuilder.EnsureCityTextures();
                var tiles = new List<Vector2Int>(); var seen = new HashSet<long>();
                int stride = Mathf.Max(1, map.nodes.Length / want);
                for (int i = 0; i < map.nodes.Length && tiles.Count < want; i += stride)
                {
                    var p = map.nodes[i]; int tx = Mathf.FloorToInt(p.x / CityMeshes.TileSize), tz = Mathf.FloorToInt(p.y / CityMeshes.TileSize);
                    long k = ((long)tx << 32) ^ (uint)tz; if (!seen.Add(k)) continue;
                    tiles.Add(new Vector2Int(tx, tz));
                }
                var go = new GameObject("~tileIdentity");
                var world = go.AddComponent<CityWorld>();
                try
                {
                    foreach (var t in tiles)
                    {
                        world.DropAll();
                        var c = new Vector3((t.x + 0.5f) * CityMeshes.TileSize, 0f, (t.y + 0.5f) * CityMeshes.TileSize);
                        world.EnsureRing(c, 0);
                        var lines = new List<string>();
                        foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
                        {
                            if (mf == null || mf.sharedMesh == null) continue;
                            var m = mf.sharedMesh; ulong h = Fnv0;
                            var tp = mf.transform.position; Mix(ref h, F(tp.x)); Mix(ref h, F(tp.y)); Mix(ref h, F(tp.z));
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
                        lines.Sort(System.StringComparer.Ordinal);
                        sb.AppendLine($"TILE {t.x},{t.y}\t{lines.Count} entries");
                        foreach (var l in lines) sb.AppendLine(l);
                    }
                }
                finally { world.DropAll(); Object.DestroyImmediate(go); }
                sb.AppendLine($"DONE {tiles.Count} tiles");
            }
            catch (System.Exception e) { sb.AppendLine("RUN FAILED: " + e); Debug.LogException(e); code = 1; }
            finally
            {
                File.WriteAllText(file, sb.ToString());
                Debug.Log("[TileIdentity] wrote " + file);
                // (DRIVES-1221) PSX_TI_NOEXIT=1: a suite calls this and goes on
                if (Application.isBatchMode && System.Environment.GetEnvironmentVariable("PSX_TI_NOEXIT") != "1") UnityEditor.EditorApplication.Exit(code);
            }
        }
        /// <summary>The triangles as a SET (order of vertices, triangles and submeshes left out): each triangle its three
        /// positions sorted, hashed; the hashes sorted and hashed. Equal geom = the same surfaces, whatever slot or order.</summary>
        static ulong Geom(Mesh m)
        {
            var v = m.vertices; var t = m.triangles; var hs = new List<ulong>(t.Length / 3);
            var k = new long[3];
            for (int i = 0; i + 2 < t.Length; i += 3)
            {
                for (int j = 0; j < 3; j++) { var q = v[t[i + j]]; k[j] = (long)Mathf.Round(q.x * 1000f) * 73856093L ^ (long)Mathf.Round(q.y * 1000f) * 19349663L ^ (long)Mathf.Round(q.z * 1000f) * 83492791L; }
                System.Array.Sort(k); ulong h = Fnv0; Mix(ref h, k[0]); Mix(ref h, k[1]); Mix(ref h, k[2]); hs.Add(h);
            }
            hs.Sort(); ulong all = Fnv0; foreach (var h in hs) Mix(ref all, (long)h); return all;
        }
        static string TPath(Transform t, Transform root)
        {
            var parts = new List<string>();
            for (var x = t; x != null && x != root; x = x.parent) parts.Add(x.name);
            parts.Reverse();
            return string.Join("/", parts);
        }
    }
}
