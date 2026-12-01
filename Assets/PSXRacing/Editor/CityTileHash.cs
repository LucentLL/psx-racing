using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// roads 12-01: A TILE'S FINGERPRINT. Builds the tile each point lies in (CityMeshes.Build, live, cache off) and
    /// prints, per mesh the game draws, its vertex and triangle counts and a 64-bit hash of every vertex position, UV and
    /// index. Two runs' files are equal line for line exactly when the tiles are (the proof that a tile no judged node of
    /// the shallow-fork list reaches builds as OLD).
    ///   -executeMethod PSXRacing.EditorTools.CityTileHash.Run
    ///   PSX_TH_AT="x,z;x,z;..."   PSX_TH_TAG=name -> city_tilehash_name.txt in the project folder
    /// </summary>
    public static class CityTileHash
    {
        static ulong h;
        static void Mix(uint v) { h ^= v; h *= 1099511628211UL; }
        static uint Bits(float f) => (uint)System.BitConverter.SingleToInt32Bits(f);

        static string Of(Mesh m)
        {
            if (m == null) return "-";
            h = 14695981039346656037UL;
            var v = m.vertices; var uv = m.uv;
            foreach (var p in v) { Mix(Bits(p.x)); Mix(Bits(p.y)); Mix(Bits(p.z)); }
            if (uv != null) foreach (var p in uv) { Mix(Bits(p.x)); Mix(Bits(p.y)); }
            int tris = 0;
            for (int s = 0; s < m.subMeshCount; s++)
            {
                var t = m.GetTriangles(s); tris += t.Length / 3;
                Mix((uint)t.Length);
                foreach (int i in t) Mix((uint)i);
            }
            return string.Format(CultureInfo.InvariantCulture, "{0}v {1}t {2}s {3:x16}", v.Length, tris, m.subMeshCount, h);
        }

        public static void Run()
        {
            var inv = CultureInfo.InvariantCulture;
            string tag = System.Environment.GetEnvironmentVariable("PSX_TH_TAG") ?? "run";
            string root = Directory.GetParent(Application.dataPath).FullName;
            var sb = new StringBuilder();
            var head = new StringBuilder();
            int code = 0;
            try
            {
                var map = CityMap.Get();
                var trims = CityMeshes.NodeTrims(map);
                var buildings = CityBuildings.Precompute(map);
                head.Append($"TILE HASH tag {tag}; shallow-fork {CityMeshes.SfListReport()}\n");
                foreach (var item in (System.Environment.GetEnvironmentVariable("PSX_TH_AT") ?? "").Split(';'))
                {
                    var c = item.Split(','); if (c.Length < 2) continue;
                    float x = float.Parse(c[0], inv), z = float.Parse(c[1], inv);
                    int tx = Mathf.FloorToInt(x / CityMeshes.TileSize), tz = Mathf.FloorToInt(z / CityMeshes.TileSize);
                    var tm = CityMeshes.Build(map, trims, buildings, tx, tz);
                    sb.Append($"tile {tx},{tz} | roads {Of(tm.roads)} | ground {Of(tm.ground)} | kerbs {Of(tm.kerbs)} | barriers {Of(tm.barriers)} | structure {Of(tm.structure)} | guardrails {Of(tm.guardrails)} | banks {Of(tm.banks)} | buildings {Of(tm.buildings)}\n");
                }
            }
            catch (System.Exception ex) { sb.Append("FAILED: " + ex + "\n"); code = 1; }
            // the header in its own file: the two runs' bodies are compared whole
            File.WriteAllText(Path.Combine(root, $"city_tilehash_{tag}.txt"), sb.ToString());
            File.WriteAllText(Path.Combine(root, $"city_tilehash_{tag}_head.txt"), head.ToString());
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }
    }
}
