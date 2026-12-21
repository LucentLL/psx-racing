using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEditor;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// LINEFIX-1221: what PSX_CITY_LINEFIX and each of its parts does to a tile's ROADS mesh (render + collider): the
    /// same tiles built in one editor with the switch off, on, and on less one part (weld, laps, age), and each build's
    /// triangles and vertices per submesh slot and build time.
    ///   -executeMethod PSXRacing.EditorTools.CityLineFixProbe.Run   PSX_LFP_N (tiles, default 40), PSX_LFP_OUT (file)
    /// </summary>
    public static class CityLineFixProbe
    {
        public static void Run()
        {
            int code = 0; var inv = System.Globalization.CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            string outFile = System.Environment.GetEnvironmentVariable("PSX_LFP_OUT") ?? "lfprobe.txt";
            int want = int.TryParse(System.Environment.GetEnvironmentVariable("PSX_LFP_N"), out int wn) ? wn : 40;
            var go = new GameObject("~lfprobe");
            bool on0 = CityMeshes.LineFixOn, w0 = CityMeshes.lineFixWeldEnv, l0 = CityMeshes.lineFixLapsEnv, a0 = CityMeshes.lineFixAgeEnv;
            try
            {
                var map = CityMap.Get(); PSXRacingBuilder.EnsureCityTextures();
                var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll();
                var trims = world.NodeTrims; var noBld = new Dictionary<long, List<CityBuildings.B>>();
                var tiles = new List<Vector2Int>(); var seen = new HashSet<long>();
                int stride = Mathf.Max(1, map.nodes.Length / want);
                for (int i = 0; i < map.nodes.Length && tiles.Count < want; i += stride)
                {
                    var p = map.nodes[i]; int tx = Mathf.FloorToInt(p.x / CityMeshes.TileSize), tz = Mathf.FloorToInt(p.y / CityMeshes.TileSize);
                    if (seen.Add(((long)tx << 32) ^ (uint)tz)) tiles.Add(new Vector2Int(tx, tz));
                }
                var variants = new (string name, bool on, bool weld, bool laps, bool age)[]
                {
                    ("off", false, true, true, true), ("on", true, true, true, true), ("on-noweld", true, false, true, true),
                    ("on-laps", true, true, false, true), ("on-noage", true, true, true, false),
                };
                sb.AppendLine($"LINEFIX PROBE {System.DateTime.Now:yyyy-MM-dd HH:mm}: {tiles.Count} tiles");
                var tot = new Dictionary<string, long[]>();
                foreach (var t in tiles)
                {
                    var line = new StringBuilder($"tile {t.x},{t.y}");
                    foreach (var v in variants)
                    {
                        CityMeshes.LineFixOn = v.on; CityMeshes.lineFixWeldEnv = v.weld; CityMeshes.lineFixLapsEnv = v.laps; CityMeshes.lineFixAgeEnv = v.age;
                        CityMeshes.OnePaveReset();
                        var sw = System.Diagnostics.Stopwatch.StartNew();
                        var tm = CityMeshes.Build(map, trims, noBld, t.x, t.y);
                        double ms = sw.Elapsed.TotalMilliseconds;
                        long tri = 0, vtx = 0, lying = 0; var per = new StringBuilder();
                        int skN = CityMeshes.skirtCount; float skM = CityMeshes.skirtMetres, faM = CityMeshes.fasciaMetres;
                        if (tm != null && tm.roads != null)
                        {
                            vtx = tm.roads.vertexCount;
                            var vv = tm.roads.vertices; var tt = tm.roads.triangles;
                            for (int q = 0; q + 2 < tt.Length; q += 3) { var n = Vector3.Cross(vv[tt[q + 1]] - vv[tt[q]], vv[tt[q + 2]] - vv[tt[q]]); if (n.y * n.y >= 0.25f * n.sqrMagnitude) lying++; }
                            for (int s = 0; s < tm.roads.subMeshCount; s++) { long c = tm.roads.GetIndexCount(s) / 3; tri += c; if (c > 0) per.Append(s).Append(':').Append(c).Append(' '); }
                        }
                        if (!tot.TryGetValue(v.name, out var a)) tot[v.name] = a = new long[6];
                        a[0] += tri; a[1] += vtx; a[2] += (long)ms; a[3] += lying; a[4] += skN; a[5] += (long)(skM + faM);
                        line.Append(string.Format(inv, " | {0} tri {1} (lying {4}) vtx {2} {3:0} ms skirts {5} {6:0} m fascia {7:0} m", v.name, tri, vtx, ms, lying, skN, skM, faM));
                        if (t == tiles[0] || v.name == "off" || v.name == "on") line.Append(" [").Append(per.ToString().Trim()).Append(']');
                        if (tm != null) foreach (var m in new[] { tm.ground, tm.roads, tm.barriers, tm.kerbs, tm.water, tm.banks, tm.buildings, tm.buildingCollider, tm.lampPosts }) if (m != null) Object.DestroyImmediate(m);
                    }
                    sb.AppendLine(line.ToString());
                }
                sb.AppendLine("TOTALS");
                foreach (var kv in tot) sb.AppendLine(string.Format(inv, "  {0,-10} triangles {1} (lying {4})  vertices {2}  build {3} ms  skirts {5}, skirt + fascia {6} m", kv.Key, kv.Value[0], kv.Value[1], kv.Value[2], kv.Value[3], kv.Value[4], kv.Value[5]));
                sb.AppendLine(string.Format(inv, "  edges whose asphalt age the joint rule changes: {0}", CityMeshes.LineFixAgeEdges));
                sb.AppendLine("LFP OK");
            }
            catch (System.Exception ex) { sb.AppendLine("LFP FAILED " + ex); Debug.LogException(ex); code = 1; }
            finally
            {
                CityMeshes.LineFixOn = on0; CityMeshes.lineFixWeldEnv = w0; CityMeshes.lineFixLapsEnv = l0; CityMeshes.lineFixAgeEnv = a0; CityMeshes.OnePaveReset();
                Object.DestroyImmediate(go);
            }
            File.WriteAllText(outFile, sb.ToString());
            Debug.Log("[LFP]\n" + sb);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}
