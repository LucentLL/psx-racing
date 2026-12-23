using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using PSXRacing.City;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// (MEDIANS-1222, junction mouths) THE SIGNAL VIEW CENSUS: what a driver at each signalised approach's stop bar has in front of him.
    ///   -executeMethod PSXRacing.EditorTools.CityRefSpots.RunSignalView
    ///     PSX_SV_OUT (the table), PSX_SV_NODES=1027,1220 (junctions holding these nodes; without it every signal), PSX_SV_PART=k/n
    /// Per approach: the heads that face it, their distance past the stop bar (MUTCD 4D: 40 to 180 ft, 12.2 to 54.9 m) and their place across
    /// the through lanes; per junction: poles standing on pavement or in a building.
    /// </summary>
    public static partial class CityRefSpots
    {
        public static void RunSignalView()
        {
            var inv = CultureInfo.InvariantCulture; string f = Environment.GetEnvironmentVariable("PSX_SV_OUT"); int code = 0;
            try
            {
                var map = CityMap.Get(); var go = new GameObject("~sigview"); var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll(); var trims = world.NodeTrims; var none = new Dictionary<long, List<CityBuildings.B>>(); float T = CityMeshes.TileSize;
                var want = new HashSet<int>(); foreach (var s in (Environment.GetEnvironmentVariable("PSX_SV_NODES") ?? "").Split(',')) if (int.TryParse(s, out int v)) want.Add(v);
                var kn = (Environment.GetEnvironmentVariable("PSX_SV_PART") ?? "0/1").Split('/'); int pk = int.Parse(kn[0], inv), pn = int.Parse(kn[1], inv);
                var js = CitySignals.All(map, trims).Where(j => j.signal && j.approaches.Count > 0 && (want.Count == 0 || j.nodes.Any(want.Contains))).ToList();
                var tiles = js.Select(j => (tx: Mathf.FloorToInt(j.centre.x / T), tz: Mathf.FloorToInt(j.centre.y / T))).Distinct().OrderBy(q => q.tz).ThenBy(q => q.tx).Where((q, i) => i % pn == pk).ToList();
                int nA = 0, n0 = 0, n1 = 0, nNear = 0, nFar = 0, nOff = 0, nP = 0, nRoad = 0; var sb = new StringBuilder("j\tnodes\tx\tz\tedge\tnode\tname\theads\tinview\tnearest\tbest\tlat_best\tlane_l\tlane_r\thow\tdist_list\n"); var pl = new StringBuilder();
                CitySignals.DiagNoHead = Environment.GetEnvironmentVariable("PSX_SV_DIAG") == "1";
                foreach (var (tx, tz) in tiles)
                {
                    var tm = CityMeshes.Build(map, trims, none, tx, tz); if (tm == null) continue; var st = CitySignals.Build(map, trims, none, tm, null, tx, tz); foreach (var l in st.diag) pl.AppendLine("WHY " + l); var o = tm.origin;
                    foreach (var j in js)
                    {
                        if (Mathf.FloorToInt(j.centre.x / T) != tx || Mathf.FloorToInt(j.centre.y / T) != tz) continue;
                        for (int i = 0; i < j.approaches.Count; i++)
                        {
                            var a = j.approaches[i]; var e = map.edges[a.edge]; nA++; int all = 0, ok = 0; float near = 999f, best = 999f, latB = 0f; var ds = new List<string>(); byte how = 0; foreach (var h in st.approachHeads) if (h.junction == j.id && h.approach == i) how = h.how;
                            float mid = 0.5f * (a.inL + a.inR);
                            foreach (var h in st.heads)
                            {
                                if (h.channel != a.channel || Vector2.Dot(h.face, a.u) > -0.7f) continue; var p = new Vector2(h.pos.x + (Mathf.Abs(h.pos.x - a.at.x) > 2000f ? o.x : 0f), h.pos.z + (Mathf.Abs(h.pos.z - a.at.y) > 2000f ? o.z : 0f)) - a.at;
                                float d = Vector2.Dot(p, a.u), lat = Vector2.Dot(p, a.Right); if (d < -4f || d > 90f || Mathf.Abs(lat - mid) > 25f) continue; all++; ds.Add(string.Format(inv, "{0:0}/{1:0.0}", d, lat));
                                // in view: 40 to 180 ft on, inside 20 degrees either side of the lanes' middle at the bar
                                bool v = d >= 12.2f && d <= 54.9f && Mathf.Abs(lat - mid) <= Mathf.Tan(20f * Mathf.Deg2Rad) * (d + 3f); if (v) ok++; if (d < near) near = d; if (v && Mathf.Abs(lat - mid) < Mathf.Abs(best)) { best = lat - mid; latB = lat; }
                            }
                            if (all == 0) n0++; else if (ok == 0) { n1++; if (near < 12.2f) nNear++; else if (near > 54.9f) nFar++; else nOff++; }
                            sb.AppendLine(string.Join("\t", j.id.ToString(inv), string.Join("/", j.nodes.Select(q => q.ToString(inv))), j.centre.x.ToString("0", inv), j.centre.y.ToString("0", inv), a.edge.ToString(inv), a.node.ToString(inv), e.name, all.ToString(inv), ok.ToString(inv), near.ToString("0.0", inv), best.ToString("0.0", inv), latB.ToString("0.0", inv), a.inL.ToString("0.0", inv), a.inR.ToString("0.0", inv), how.ToString(inv), string.Join(" ", ds)));
                        }
                    }
                    foreach (var (foot, top) in st.poles) { nP++; var q = new Vector2(foot.x, foot.z); if (CitySignals.OnPavement(map, q, foot.y + CitySignals.FootSinkM)) { nRoad++; pl.AppendLine(string.Format(inv, "POLE on or within 0.3 m of a pavement ({0:0.0},{1:0.0})", q.x, q.y)); } }
                }
                string sum = string.Format(inv, "[SignalView] {0} approaches of {1} signals: {2} with no head at all; {3} with none in view (40-180 ft, 20 degrees): {4} nearest under 40 ft, {5} over 180 ft, {6} to the side; {7} poles, {8} on a pavement or within 0.3 m of it", nA, js.Count, n0, n1, nNear, nFar, nOff, nP, nRoad);
                Debug.Log(sum); if (!string.IsNullOrEmpty(f)) File.WriteAllText(f, sb.ToString() + "# " + sum + "\n" + pl);
            }
            catch (Exception ex) { code = 1; Debug.LogException(ex); }
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }
    }
}
