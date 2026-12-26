using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    public partial class CityTraffic
    {
        /// <summary>(tools, LANES 12-25) Do the cars use the lanes that are painted? Per road piece: the lanes the traffic drives each way, how many lanes the paint
        /// shows each way in the middle of the piece, and how near a car's own line comes to a painted line (half a lane is right, 0 is a car astride a line).</summary>
        public IEnumerable<string> LanesForAudit(ICollection<int> edges)
        {
            var c = System.Globalization.CultureInfo.InvariantCulture; var ls = new List<LineModel.LineAt>(12); yield return "edge\tname\toneway\tlength\tcarsF\tcarsB\tpaintF\tpaintB\tnearest_line_m\tat_s\tlane";
            foreach (int ei in edges)
            {
                var e = map.edges[ei]; if (e.a == e.b || e.length < 1f) continue; var lay = LineModel.LayoutOf(e); float near = float.MaxValue, atS = 0f; string who = "-"; int pF = -1, pB = -1;
                for (int k = 1; k <= 5; k++)
                {
                    float s = e.length * k / 6f; ls.Clear(); LineModel.LinesAt(e, s, ls); if (ls.Count == 0) continue; ls.Sort((x, y) => x.lat.CompareTo(y.lat));
                    // the outer edges stand for an edge line where none is painted
                    LineModel.Extents(e, s, out float eM, out float eP); var at = new List<(float lat, bool yellow)>(); foreach (var l in ls) { byte kd = lay.kind[l.k]; at.Add((l.lat, kd == LineModel.KYellow || kd == LineModel.KYellowDash)); }
                    if (k == 3)
                    {
                        // a lane: 2.4 m and more between two lines. From the right-hand edge to the first yellow one: forward; from the left-hand edge: back
                        var x = new List<(float lat, bool yellow)>(at); if (x[0].lat > -eM + 1.5f) x.Insert(0, (-eM, false)); if (x[x.Count - 1].lat < eP - 1.5f) x.Add((eP, false)); pF = pB = 0;
                        for (int i = 0; i + 1 < x.Count; i++) { if (x[i + 1].lat - x[i].lat >= 2.4f) pF++; if (!e.oneway && x[i + 1].yellow) break; }
                        if (!e.oneway) for (int i = x.Count - 1; i > 0; i--) { if (x[i].lat - x[i - 1].lat >= 2.4f) pB++; if (x[i - 1].yellow) break; }
                    }
                    for (int d = 1; d >= -1; d -= 2) for (int n = 0, m = Lanes(ei, d); n < m; n++)
                        {
                            if (LaneWidth(e, d, n, s) < 2.4f) continue; float q = LaneLat(e, d, n, s); foreach (var l in at) { float w = Mathf.Abs(l.lat - q); if (w < near) { near = w; atS = s; who = (d > 0 ? "F" : "B") + n; } }
                        }
                }
                yield return string.Format(c, "{0}\t{1}\t{2}\t{3:0}\t{4}\t{5}\t{6}\t{7}\t{8:0.00}\t{9:0}\t{10}", ei, e.name, e.oneway ? 1 : 0, e.length, Lanes(ei, 1), e.oneway ? 0 : Lanes(ei, -1), pF, pB, near == float.MaxValue ? 0f : near, atS, who);
            }
        }
    }
}
