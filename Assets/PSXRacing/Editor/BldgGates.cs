using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// Two rules of the small buildings, counted over the whole city (BLDGCLT, 2026-12-23), in CITYSIM: no mailbox on a sidewalk or on the pavement
    /// (asked of the MESH: is there a triangle of the roads or the kerbs over or under its foot?), and every house by a street has its front door.
    /// And letter p: no corner of a patio on a street or a walk, and the patios that stand highest over a slope.
    ///   BldgGates.Run, with BldgIdent's PSX_SIM_TILES_FILE, PSX_SIM_PART, PSX_SIM_OUT, PSX_SIM_TAG. Writes gates_tag_part.txt.
    /// </summary>
    public static class BldgGates
    {
        static string Env(string k, string d) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }

        static int overSub;
        static bool Over(Mesh m, Vector3 q)
        {
            overSub = -1; if (m == null) return false;
            var v = m.vertices;
            for (int s = 0; s < m.subMeshCount; s++)
            {
                var ix = m.GetTriangles(s);
                for (int i = 0; i + 2 < ix.Length; i += 3)
                {
                    Vector3 a = v[ix[i]], b = v[ix[i + 1]], c = v[ix[i + 2]];
                    if (Mathf.Min(a.x, Mathf.Min(b.x, c.x)) > q.x || Mathf.Max(a.x, Mathf.Max(b.x, c.x)) < q.x || Mathf.Min(a.z, Mathf.Min(b.z, c.z)) > q.z || Mathf.Max(a.z, Mathf.Max(b.z, c.z)) < q.z) continue;
                    float w0 = (b.x - a.x) * (q.z - a.z) - (b.z - a.z) * (q.x - a.x), w1 = (c.x - b.x) * (q.z - b.z) - (c.z - b.z) * (q.x - b.x), w2 = (a.x - c.x) * (q.z - c.z) - (a.z - c.z) * (q.x - c.x);
                    if (Mathf.Abs(w0 + w1 + w2) > 1e-5f && ((w0 >= 0f && w1 >= 0f && w2 >= 0f) || (w0 <= 0f && w1 <= 0f && w2 <= 0f))) { overSub = s; return true; }
                }
            }
            return false;
        }

        /// <summary>What the point stands on (the road mesh's material there) and how far it is from the edge of the nearest pavement.</summary>
        static string What(CityMap map, CityMeshes.TileMeshes tm, bool road, float x, float z)
        {
            string s = road && tm.roadSlots != null && overSub >= 0 && overSub < tm.roadSlots.Length ? tm.roadSlots[overSub].ToString() : "-";
            s += " paving " + CityMeshes.Sb4AsphaltAt(map, new Vector2(x, z));
            if (!map.NearestRoadPoint(new Vector2(x, z), 40f, false, out int ei, out _, out float d)) return s + " no road";
            var e = map.edges[ei]; return $"{s} {d - e.width * 0.5f:0.00} m from edge {ei} class {e.cls}{(e.link ? " link" : "")} width {e.width:0.0}";
        }

        public static void Run()
        {
            string dir = Env("PSX_SIM_OUT", "simdump"), tag = Env("PSX_SIM_TAG", "x"); var part = Env("PSX_SIM_PART", "0/1").Split('/'); int pk = int.Parse(part[0]), pn = int.Parse(part[1]);
            CityPropKit.BldgAssume = true;
            var map = CityMap.Get(); CityMeshes.HouseMixPrime(map); var trims = CityMeshes.NodeTrims(map); var proc = CityBuildings.Precompute(map);
            var tiles = File.ReadAllLines(Env("PSX_SIM_TILES_FILE", "")).Where((s, i) => i % pn == pk && s.Length > 2).Select(s => s.Split(' ')).Select(s => (x: int.Parse(s[0]), z: int.Parse(s[1]))).ToList();
            int mail = 0, onRoad = 0, onWalk = 0, ptRoad = 0, ptWalk = 0; var steep = new List<Vector4>(); CityMeshes.PtKeep = new List<Vector4>();
            using (var w = new StreamWriter(Path.Combine(dir, $"gates_{tag}_{pk}.txt")))
            {
                foreach (var t in tiles)
                {
                    CityMeshes.PtKeep.Clear();
                    var tm = CityMeshes.Build(map, trims, proc, t.x, t.z);
                    foreach (var c in CityMeshes.PtKeep)   // (a patio's outer corners; a street of the next tile is not asked)
                    {
                        var q = new Vector3(c.x - tm.origin.x, c.y, c.z - tm.origin.z); bool r = Over(tm.roads, q), k = !r && Over(tm.kerbs, q);
                        if (r) ptRoad++; if (k) ptWalk++; if (r || k) w.WriteLine($"patio {(r ? "roads" : "kerbs")} {c.x:0.0},{c.z:0.0} tile {t.x},{t.z} {(r ? What(map, tm, true, c.x, c.z) : "")}");
                        if (c.w > 0.5f) steep.Add(c);
                    }
                    foreach (var q in tm.props)
                    {
                        if (q.kind != CityPropKit.Mailbox) continue;
                        mail++; bool r = Over(tm.roads, q.pos), k = !r && Over(tm.kerbs, q.pos);
                        if (r) onRoad++; if (k) onWalk++;
                        if (r || k) w.WriteLine($"mailbox {(r ? "roads" : "kerbs")} {q.pos.x + tm.origin.x:0.0},{q.pos.z + tm.origin.z:0.0} tile {t.x},{t.z} {(r ? What(map, tm, true, q.pos.x + tm.origin.x, q.pos.z + tm.origin.z) : "")}");
                    }
                    foreach (var f in typeof(CityMeshes.TileMeshes).GetFields()) if (f.FieldType == typeof(Mesh) && f.GetValue(tm) is Mesh m && m != null) Object.DestroyImmediate(m);
                }
                w.WriteLine($"TOTAL tiles {tiles.Count} mailboxes {mail} over the roads' mesh {onRoad} over the kerbs' and walks' {onWalk} houses without a front door {CityMeshes.Sb9NoDoor}:{CityMeshes.Sb9NoDoorAt}");
                w.WriteLine("TOTAL " + CityMeshes.Sb4Counts);
                w.WriteLine($"TOTAL {CityMeshes.PtCounts}; corners over the roads' mesh {ptRoad}, over the kerbs' and walks' {ptWalk}, over 0.5 m high {steep.Count}");
                // (the highest slabs one can see from a car: within 25 m of a street's edge)
                float Far(Vector4 c) => map.NearestRoadPoint(new Vector2(c.x, c.z), 60f, true, out int ei, out _, out float d) ? d - map.edges[ei].width * 0.5f : 99f;
                foreach (var c in steep.Where(c => Far(c) < 25f).OrderByDescending(c => c.w).Take(12)) w.WriteLine($"high {c.w:0.00} m x:{c.x:0}|z:{c.z:0} {Far(c):0} m from the street");
            }
            System.Console.WriteLine($"{pk}: {tiles.Count} tiles, mailboxes {mail}, on the road {onRoad}, on a walk {onWalk}, no front door {CityMeshes.Sb9NoDoor}");
        }
    }
}
