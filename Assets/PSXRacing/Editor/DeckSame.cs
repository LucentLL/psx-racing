using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// Do two states of the code drive the same decks (decks3-1224)? Every drivable deck's lap point by point, and every triangle of its tile by its
    /// corners alone (millimetres, no colours, no texture places), written to PSX_SIM_OUT/same_tag.txt for tools/deck_same.py. It reads nothing an
    /// older branch lacks: copy it there for the other half. CITYSIM: -executeMethod PSXRacing.EditorTools.DeckSame.Run
    /// </summary>
    public static class DeckSame
    {
        static string Env(string k, string d) { var s = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(s) ? d : s; }
        static string P(Vector3 v) => Mathf.RoundToInt(v.x * 1000f) + "," + Mathf.RoundToInt(v.y * 1000f) + "," + Mathf.RoundToInt(v.z * 1000f);

        public static void Run()
        {
            var map = CityMap.Get(); CityMeshes.HouseMixPrime(map); var trims = CityMeshes.NodeTrims(map); var proc = CityBuildings.Precompute(map); var I = CultureInfo.InvariantCulture;
            string dir = Env("PSX_SIM_OUT", "simdump"); Directory.CreateDirectory(dir);
            using (var w = new StreamWriter(Path.Combine(dir, "same_" + Env("PSX_SIM_TAG", "new") + ".txt")))
                foreach (var d in CityDecks.All)
                {
                    if (!d.Listed || !CityDecks.Solve(map, d)) continue;
                    var c = map.footprints[d.bld].centre; int tx = Mathf.FloorToInt(c.x / CityMeshes.TileSize), tz = Mathf.FloorToInt(c.y / CityMeshes.TileSize);
                    var tm = CityMeshes.Build(map, trims, proc, tx, tz);
                    w.WriteLine("DECK " + d.way + " " + tx + " " + tz + " " + (d.built ? 1 : 0) + " " + d.lap.Length + " " + d.levels + " " + d.hu.ToString(I) + " " + d.hv.ToString(I) + " " + d.c.x.ToString(I) + " " + d.c.y.ToString(I));
                    foreach (var p in d.lap) w.WriteLine("L " + p.x.ToString("R", I) + " " + p.y.ToString("R", I) + " " + p.z.ToString("R", I));
                    foreach (var f in typeof(CityMeshes.TileMeshes).GetFields())
                    {
                        if (f.FieldType != typeof(Mesh) || !(f.GetValue(tm) is Mesh m) || m == null) continue;
                        var v = m.vertices;
                        for (int s = 0; s < m.subMeshCount; s++)
                        {
                            var ix = m.GetTriangles(s);
                            for (int i = 0; i + 2 < ix.Length; i += 3)
                            {
                                var q = (v[ix[i]] + v[ix[i + 1]] + v[ix[i + 2]]) / 3f; var at = new Vector2(q.x + tm.origin.x, q.z + tm.origin.z) - d.c;
                                if (at.sqrMagnitude > (d.hu + 50f) * (d.hu + 50f)) continue;      // (the deck, its driveway and the street before it)
                                var t = new List<string> { P(v[ix[i]]), P(v[ix[i + 1]]), P(v[ix[i + 2]]) }; t.Sort(System.StringComparer.Ordinal);
                                w.WriteLine("T " + f.Name + " " + string.Join(" ", t));
                            }
                        }
                    }
                }
            System.Console.WriteLine("SAME written");
        }
    }
}
