using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>THE DECKS AS HE SEES THEM (deckcars148; his slide 1 of 2026-12-28): PSX_DK_SPOTS=street. All decks of Uptown with a long wall on a street are listed by their
    /// distance from where his free drive begins; the views: behind his car on the walk ("his"), the driver's eye in the lane ("lane"), and the same eye rolling by, 1.8 m a
    /// picture, which is an eighth of a second at 30 mph ("pass"). PSX_DK_ROWS = the decks' rows, else the PSX_DK_NEAR nearest (2). PSX_DK_PASS = pictures of the roll-by.</summary>
    public static partial class CityRefSpots
    {
        static string DeckStreet(CityMap map, StringBuilder log)
        {
            var I = CultureInfo.InvariantCulture; var home = map.edges[6258].pts[map.edges[6258].pts.Length / 2]; var all = PerfTour.DeckSpots(map).OrderBy(d => (d.at - home).sqrMagnitude).ToList();
            foreach (var d in all) log.Append(string.Format(I, "DECK {0}: {1:0} m from the start, {2}, wall {3:0} m, the car at {4:0.0} {5:0.0}\n", d.row, (d.at - home).magnitude, d.street, d.len, d.at.x, d.at.y));
            string rows = System.Environment.GetEnvironmentVariable("PSX_DK_ROWS"); int near = int.TryParse(System.Environment.GetEnvironmentVariable("PSX_DK_NEAR"), out int n) ? n : 2, pass = int.TryParse(System.Environment.GetEnvironmentVariable("PSX_DK_PASS"), out int p) ? p : 0;
            var pick = string.IsNullOrEmpty(rows) ? all.Take(near).ToList() : all.Where(d => rows.Split(',').Contains(d.row.ToString())).ToList(); var l = new List<string>();
            void Add(string id, Vector2 eye, float h, Vector2 f, float down, float fov) { var t = eye + f * 20f; l.Add(string.Format(I, "{0} {1:0.00} {2:0.00} {3:0.00} {4:0.00} {5:0.00} {6:0.00} {7:0}", id, eye.x, eye.y, h, t.x, t.y, h - down, fov)); }
            if (pass < 0) return string.Join(";", pick.Select(d => { var e = d.at + d.n * 0.8f - PerfTour.DeckTurn(d.way, 38f) * 6f; var t = e + PerfTour.DeckTurn(d.way, 38f) * 20f; return string.Format(I, "d{0}look {1:0.00} {2:0.00} 1.75 {3:0.00} {4:0.00} 1.55 50", d.row, e.x, e.y, t.x, t.y); }));   // (every deck once, to find his)
            foreach (var d in pick)
            {
                var f = PerfTour.DeckTurn(d.way, 38f); Add("d" + d.row + "his", d.at + d.n * 0.8f - f * 6f, 1.75f, f, 0.2f, 50f);
                var g = PerfTour.DeckTurn(d.way, 48f); var lane = d.at + d.n * 6f; Add("d" + d.row + "lane", lane, 1.15f, g, -0.4f, 55f);
                for (int i = 0; i < pass; i++) Add("d" + d.row + "pass" + i.ToString("00", I), lane + d.way * (1.8f * (i + 1)), 1.15f, g, -0.4f, 55f);
            }
            return string.Join(";", l);
        }
    }
}
