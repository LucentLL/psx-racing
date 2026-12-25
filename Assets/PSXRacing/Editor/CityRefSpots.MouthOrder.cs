using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    public static partial class CityRefSpots
    {
        /// <summary>(MEDIANS-1224, TODO 171) The surveyed mouths a junction refuses by one set of trims and not by the other (the
        /// rules' trims, the drawn junctions' trims): CityMeshes.SurveyDrive decided a mouth once with the trims of whoever asked
        /// first, so these are the driveways that hung on the order the tiles were built in. PSX_MO_OUT: the file.</summary>
        public static void MouthOrder()
        {
            int code = 0;
            try
            {
                var map = CityMap.Get(); var rule = CityWorld.TrimsFor(map); rule = rule.control ?? rule; var surf = CityMeshes.SurfaceTrims(map, rule);
                bool Refused(CityMeshes.Trims t, CityMap.Edge e, float s, float hw)
                {
                    for (int k = 0; k < 2; k++)
                    {
                        int nd = k == 0 ? e.a : e.b;
                        if (!t.patch[nd] || map.nodeEdges[nd].Count < 3) continue;
                        if ((k == 0 ? s : e.length - s) < t.TrimAt(e, nd) + hw + CityHouses.FlareM + 1f) return true;
                    }
                    return false;
                }
                int n = CityMeshes.SurveyMouthCount, onlySurf = 0, onlyRule = 0, both = 0; var sb = new StringBuilder(); var tiles = new HashSet<(int, int)>(); var near = new HashSet<(int, int)>();
                for (int i = 0; i < n; i++)
                {
                    var m = CityMeshes.SurveyMouthForTools(i); var e = map.edges[m.edge]; float s = Mathf.Clamp(m.s, 0f, e.length), hw = Mathf.Max(1.2f, m.half);
                    if (e.ElevatedAt(s)) continue;
                    if ((m.flags & 1) != 0 && map.lotEntrances != null && map.lotEntrances.Any(en => en.edge == m.edge && en.side == m.side && en.s >= m.s0 - 5f && en.s <= m.s1 + 5f)) continue;
                    bool a = Refused(rule, e, s, hw), b = Refused(surf, e, s, hw);
                    if (a && b) { both++; continue; }
                    if (a == b) continue;
                    if (b) onlySurf++; else onlyRule++;
                    var p = e.PointAt(s); int tx = Mathf.FloorToInt(p.x / CityMeshes.TileSize), tz = Mathf.FloorToInt(p.y / CityMeshes.TileSize); tiles.Add((tx, tz));
                    float bx = Mathf.Min(p.x - tx * CityMeshes.TileSize, (tx + 1) * CityMeshes.TileSize - p.x), bz = Mathf.Min(p.y - tz * CityMeshes.TileSize, (tz + 1) * CityMeshes.TileSize - p.y);
                    if (Mathf.Min(bx, bz) < 24f) near.Add((tx, tz));
                    sb.Append(string.Format(CultureInfo.InvariantCulture, "{0}\te{1}\t{2:0.0}\t{3:0.0}\t{4:0.0}\t{5},{6}\t{7}\t{8:0.0}\n", i, m.edge, s, p.x, p.y, tx, tz, b ? "drawn junction refuses" : "rule refuses", Mathf.Min(bx, bz)));
                }
                string head = $"{n} mouths; {both} refused by both; {onlySurf} refused by the drawn junction only, {onlyRule} by the rule only; in {tiles.Count} tiles ({near.Count} with one within 24 m of their edge)\n";
                File.WriteAllText(FcEnv("PSX_MO_OUT"), head + sb); Debug.Log("[MO] " + head);
            }
            catch (Exception ex) { Debug.LogError("[MO] FAILED " + ex); code = 1; }
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }
    }
}
