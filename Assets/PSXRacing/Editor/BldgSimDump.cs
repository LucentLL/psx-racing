using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// The generator's buildings written out for an offline picture (BLDGCLT, 2026-12-21): runs in Unity or in CITYSIM
    /// (tools/citysim: no editor, no slot). PSX_SIM_SPOTS = "id|lat|lon;...", PSX_SIM_OUT = a folder, PSX_SIM_STATES = "off,old,new":
    /// off = every small-building switch off, old = SMALLBLDG2 (tonight's build), new = + SMALLBLDG3 (+ SB2BRICK with PSX_SB2_JOB_BRICK=1).
    /// Per spot and state, the 3 x 3 tiles round it: &lt;id&gt;_&lt;state&gt;.bin (each mesh: name, slots, world-space vertices, uv, colour,
    /// triangles) and the building pieces' placements; dump.txt holds the triangle counts, the tile hashes and the counters.
    ///   -executeMethod PSXRacing.EditorTools.BldgSimDump.Run
    /// </summary>
    public static class BldgSimDump
    {
        static Vector2 LL(double lat, double lon) =>
            new Vector2((float)((lon + 80.81770185962013) * 111320.0 * System.Math.Cos(35.18456 * System.Math.PI / 180.0)),
                        (float)((lat - 35.18456015184093) * 111132.0));

        public static void Run()
        {
            var I = CultureInfo.InvariantCulture;
            string dir = System.Environment.GetEnvironmentVariable("PSX_SIM_OUT") ?? "simdump";
            Directory.CreateDirectory(dir);
            var log = new StringBuilder("BLDG SIM DUMP " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\n");
            CityPropKit.BldgAssume = true;   // (no prefab in CITYSIM: the pieces' placements are what is wanted)
            var map = CityMap.Get();
            CityMeshes.HouseMixPrime(map);
            var trims = CityMeshes.NodeTrims(map);
            var proc = CityBuildings.Precompute(map);
            var fields = typeof(CityMeshes.TileMeshes).GetFields().Where(f => f.FieldType == typeof(Mesh)).ToArray();
            var spots = (System.Environment.GetEnvironmentVariable("PSX_SIM_SPOTS") ?? "dilworth|35.205589|-80.858297").Split(';');
            foreach (var st in (System.Environment.GetEnvironmentVariable("PSX_SIM_STATES") ?? "off,old,new").Split(','))
            {
                CityMeshes.SmallBldg2On = st != "off"; CityMeshes.SmallBldg3On = CityMeshes.SmallBldg3StripOn = st == "new"; CityMeshes.Sb3StripHeights(map);
                CityMeshes.SmallBldg2BrickOn = st == "new" && System.Environment.GetEnvironmentVariable("PSX_SB2_JOB_BRICK") == "1";
                foreach (var item in spots)
                {
                    var p = item.Split('|'); if (p.Length < 3) continue;
                    Vector2 at = LL(double.Parse(p[1], I), double.Parse(p[2], I));
                    int cx = Mathf.FloorToInt(at.x / CityMeshes.TileSize), cz = Mathf.FloorToInt(at.y / CityMeshes.TileSize);
                    long all = 0, bld = 0, pieces = 0; var hashes = new StringBuilder();
                    using (var w = new BinaryWriter(File.Create(Path.Combine(dir, $"{p[0]}_{st}.bin"))))
                    {
                        w.Write(at.x); w.Write(at.y);
                        int reach = p.Length > 3 ? int.Parse(p[3], I) : 1;
                        for (int dz = -reach; dz <= reach; dz++)
                            for (int dx = -reach; dx <= reach; dx++)
                            {
                                var tm = CityMeshes.Build(map, trims, proc, cx + dx, cz + dz);
                                ulong h = 1469598103934665603UL;
                                foreach (var f in fields)
                                {
                                    var m = f.GetValue(tm) as Mesh; if (m == null) continue;
                                    var v = m.vertices; var uv = m.uv; var col = m.colors32; long t = 0;
                                    w.Write(f.Name); w.Write(v.Length); w.Write(m.subMeshCount);
                                    foreach (var q in v) { w.Write(q.x + tm.origin.x); w.Write(q.y + tm.origin.y); w.Write(q.z + tm.origin.z); Mix(ref h, q.x); Mix(ref h, q.y); Mix(ref h, q.z); }
                                    for (int i = 0; i < v.Length; i++) { var u = i < uv.Length ? uv[i] : Vector2.zero; w.Write(u.x); w.Write(u.y); Mix(ref h, u.x); Mix(ref h, u.y); }
                                    for (int i = 0; i < v.Length; i++) { var c = i < col.Length ? col[i] : new Color32(128, 128, 128, 0); w.Write(c.r); w.Write(c.g); w.Write(c.b); w.Write(c.a); Mix(ref h, c.r | c.g << 8 | c.b << 16 | c.a << 24); }
                                    for (int s = 0; s < m.subMeshCount; s++)
                                    {
                                        string slot = f.Name == "buildings" && tm.buildingSlots != null && s < tm.buildingSlots.Length ? tm.buildingSlots[s].ToString() : f.Name + s;
                                        var ix = m.GetTriangles(s); w.Write(slot); w.Write(ix.Length);
                                        foreach (int i in ix) { w.Write(i); Mix(ref h, (float)i); }
                                        t += ix.Length / 3;
                                    }
                                    all += t; if (f.Name == "buildings") bld += t;
                                    Object.DestroyImmediate(m);
                                }
                                w.Write("PROPS"); w.Write(tm.props.Count);
                                foreach (var q in tm.props)
                                {
                                    w.Write(q.kind); w.Write(q.pos.x + tm.origin.x); w.Write(q.pos.y + tm.origin.y); w.Write(q.pos.z + tm.origin.z); w.Write(q.yaw); w.Write(q.length); w.Write(q.flags);
                                    if (q.kind >= CityPropKit.BldgFirst) pieces++;
                                    Mix(ref h, q.pos.x); Mix(ref h, q.pos.z); Mix(ref h, q.kind);
                                }
                                hashes.Append($" {cx + dx},{cz + dz}:{h:x16}");
                            }
                        w.Write("END");
                    }
                    int n = 0; foreach (var c in hashes.ToString()) if (c == ':') n++;
                    log.AppendLine(string.Format(I, "{0} {1}: {2} tiles, {3:0} triangles a tile ({4:0} buildings), {5} pieces;{6}", p[0], st, n, all / (double)n, bld / (double)n, pieces, hashes));
                }
                log.AppendLine($"  {st}: SB3 pack-house lots {CityMeshes.Sb3PropHouses}, wings {CityMeshes.Sb3Wings}, storefronts {CityMeshes.Sb3Storefronts}; {CityMeshes.Sb4Counts}");
            }
            File.WriteAllText(Path.Combine(dir, "dump.txt"), log.ToString());
            Debug.Log(log.ToString()); System.Console.WriteLine(log.ToString());
        }

        static void Mix(ref ulong h, float f) { uint v = (uint)System.BitConverter.SingleToInt32Bits(f); for (int b = 0; b < 4; b++) { h ^= (v >> (8 * b)) & 0xFF; h *= 1099511628211UL; } }
        static void Mix(ref ulong h, int v) { for (int b = 0; b < 4; b++) { h ^= (ulong)((v >> (8 * b)) & 0xFF); h *= 1099511628211UL; } }
    }
}
