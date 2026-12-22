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
    /// DO THE BAKED TRAFFIC LIGHTS SHOW WHAT THE TRAFFIC OBEYS (REVIEW136, 2026-12-22)? Reads every baked tile that holds a
    /// signal (PSX_SN_TILES: the bake's folder, e.g. a player's StreamingAssets/CityTiles; only read), works the game's own
    /// signal table out and compares, head by head, the number baked into the lenses with the number the same head gets from
    /// the game's table: first as baked, then after SignalNumbers.Renumber. The truth is CitySignals.Build run here on that
    /// table: the head it hangs at the same place, facing the same way.
    /// Counts: heads with another number; heads whose light is ever another one than their traffic obeys, and for how much of the
    /// time; junctions where one head shows green while a head of a crossing phase does. A bake that is right has none.
    /// No play mode: it runs in the console city too. Writes signal_numbers.txt to PSX_SN_OUT. PSX_SN_N: at most so many tiles.
    /// </summary>
    public static class SignalNumbersCheck
    {
        static readonly CultureInfo CI = CultureInfo.InvariantCulture;
        static string Env(string k, string d) { var e = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(e) ? d : e; }

        sealed class Tally
        {
            public int heads, noTruth, number, light, greenOnRed;
            public double wrongShare, greenShare;
            /// <summary>Junctions where heads of two phases are green at once, whatever their numbers (a head read as its neighbour junction's
            /// counts too: the row after the correction is that floor).</summary>
            public int crossing;
            public readonly Dictionary<int, (int heads, float wrong, Vector2 at, bool both)> junctions = new Dictionary<int, (int, float, Vector2, bool)>();
        }

        public static void Run()
        {
            string dir = Env("PSX_SN_TILES", CityTileCache.DefaultDir()), outDir = Env("PSX_SN_OUT", Path.GetDirectoryName(Application.dataPath));
            int most = int.Parse(Env("PSX_SN_N", "100000"), CI);
            Directory.CreateDirectory(outDir);
            var map = CityMap.Get();
            if (map == null) { Debug.LogError("[SignalNumbersCheck] no city data"); return; }
            var trims = CityWorld.TrimsFor(map);
            var bld = CityBuildings.Precompute(map);
            var all = CitySignals.All(map, trims);
            int channels = CitySignals.Counts.channels, plans = CitySignals.Counts.plans, rows = Mathf.NextPowerOfTwo(Mathf.Max(2, channels));
            var tiles = CitySignals.Tiles(map, trims);
            var sb = new StringBuilder();
            sb.AppendLine("The traffic lights of the baked city against the game's own signal table");
            sb.AppendLine("bake: " + dir);
            sb.AppendLine("the game's table: " + plans + " plans, " + channels + " channels, " + rows + " rows; " + all.Count(j => j.signal) + " signal junctions; " + tiles.Count + " tiles with junctions");
            Tally asBaked = new Tally(), now = new Tally();
            int read = 0, unread = 0, renumbered = 0, lost = 0, maxCode = 0;
            double ms = 0, worst = 0;
            foreach (var t in tiles)
            {
                if (read >= most) break;
                if (!File.Exists(CityTileCache.PathOf(dir, t.x, t.y))) { unread++; continue; }
                var d = CityTileCache.Read(dir, t.x, t.y);
                if (d.error != null || d.trees == null) { unread++; if (unread < 5) Debug.LogWarning("[SignalNumbersCheck] tile " + t.x + "," + t.y + ": " + (d.error ?? "no tree frame")); continue; }
                var tt = CityTileCache.MakeTrees(d.trees);
                var st = tt != null ? tt.signals : null;
                if (st == null || st.lamps == null) continue;
                read++;
                var origin = new Vector3(t.x * CityMeshes.TileSize, 0f, t.y * CityMeshes.TileSize);
                var truth = CitySignals.Build(map, trims, bld, null, null, t.x, t.y).heads;
                if (st.haloLens != null) foreach (var c in st.haloLens) maxCode = Mathf.Max(maxCode, c >> 2);
                Judge(st, origin, truth, all, asBaked);
                var clock = System.Diagnostics.Stopwatch.StartNew();
                renumbered += SignalNumbers.Renumber(st, origin, map, trims, rows, out _, out int l);
                double took = clock.Elapsed.TotalMilliseconds; if (read > 1) { ms += took; worst = System.Math.Max(worst, took); }
                lost += l;
                Judge(st, origin, truth, all, now);
            }
            if (!ReferenceEquals(all, CitySignals.All(map, trims))) sb.AppendLine("CAUTION: the table was worked out again during the check");
            sb.AppendLine("tiles read " + read + " (not there or unreadable " + unread + "); the highest channel number in the bake " + maxCode);
            Print(sb, "AS BAKED", asBaked);
            Print(sb, "AFTER SignalNumbers", now);
            sb.AppendLine("renumbered " + renumbered + " heads, approach not found " + lost + "; " + (ms / Mathf.Max(1, read - 1)).ToString("0.000", CI) + " ms a tile, worst " + worst.ToString("0.00", CI) + " ms");
            sb.AppendLine();
            sb.AppendLine("the junctions as baked, worst first (share of the time a head of it shows another light; x, z)");
            foreach (var kv in asBaked.junctions.OrderByDescending(k => k.Value.both).ThenByDescending(k => k.Value.wrong).ThenBy(k => k.Key).Take(60))
                sb.AppendLine("  j" + kv.Key + "  " + (kv.Value.wrong * 100f).ToString("0", CI) + " %  " + kv.Value.heads + " heads  (" + kv.Value.at.x.ToString("0", CI) + ", " + kv.Value.at.y.ToString("0", CI) + ")" + (kv.Value.both ? "  crossing ways green together" : ""));
            File.WriteAllText(Path.Combine(outDir, "signal_numbers.txt"), sb.ToString());
            Debug.Log("[SignalNumbersCheck]\n" + sb);
        }

        static void Print(StringBuilder sb, string name, Tally t)
        {
            double n = System.Math.Max(1, t.heads);
            sb.AppendLine(name + ": " + t.heads + " heads (" + t.noTruth + " more have no counterpart here)");
            sb.AppendLine("  another number " + t.number + " (" + (100.0 * t.number / n).ToString("0.0", CI) + " %); a light that differs at some time " + t.light + " (" + (100.0 * t.light / n).ToString("0.0", CI) + " %), on average " +
                          (100.0 * t.wrongShare / System.Math.Max(1, t.light)).ToString("0", CI) + " % of the time; green while its traffic has red " + t.greenOnRed + " heads, " + (100.0 * t.greenShare / System.Math.Max(1, t.greenOnRed)).ToString("0", CI) + " % of the time");
            sb.AppendLine("  junctions with such a head " + t.junctions.Count + "; with crossing ways green together " + t.junctions.Values.Count(j => j.both) + " (over all junctions " + t.crossing + ")");
        }

        static readonly List<Vector3> v = new List<Vector3>(), nrm = new List<Vector3>();
        const double StepS = 0.5, SpanS = 600;

        static void Judge(CitySignals.SignalTile st, Vector3 origin, List<CitySignals.Head> truth, IReadOnlyList<CitySignals.Junction> all, Tally t)
        {
            st.lamps.GetVertices(v); st.lamps.GetNormals(nrm);
            int heads = v.Count / 12;
            if (st.haloLens == null || st.haloLens.Length != heads * 3) { t.noTruth += heads; return; }
            var shown = new List<(int junction, byte group, int channel, Vector2 at)>();
            for (int h = 0; h < heads; h++)
            {
                var p = origin + (v[h * 12 + 4] + v[h * 12 + 6]) * 0.5f; var f = new Vector2(nrm[h * 12].x, nrm[h * 12].z);
                // the same head built here: the nearest facing the same way (a pole may stand a step aside: its lamps' and trees' cells differ)
                int best = -1; float bd = 6f * 6f;
                for (int i = 0; i < truth.Count; i++)
                {
                    if ((truth[i].face - f).sqrMagnitude > 0.02f * 0.02f) continue;
                    float d2 = (truth[i].pos.x - p.x) * (truth[i].pos.x - p.x) + (truth[i].pos.z - p.z) * (truth[i].pos.z - p.z);
                    if (d2 < bd) { bd = d2; best = i; }
                }
                if (best < 0) { t.noTruth++; continue; }
                int baked = st.haloLens[h * 3] >> 2, right = truth[best].channel;
                t.heads++;
                int j = JunctionOf(all, new Vector2(p.x, p.z));
                shown.Add((j, truth[best].group, baked, new Vector2(p.x, p.z)));
                if (baked == right) continue;
                t.number++;
                int n = 0, wrong = 0, green = 0;
                for (double s = 0; s < SpanS; s += StepS)
                {
                    n++;
                    var a = CitySignals.AspectOf(baked, s); var b = CitySignals.AspectOf(right, s);
                    if (a != b) wrong++;
                    if (a == CitySignals.Aspect.Green && b == CitySignals.Aspect.Red) green++;
                }
                if (wrong == 0) continue;
                t.light++; t.wrongShare += wrong / (double)n;
                if (green > 0) { t.greenOnRed++; t.greenShare += green / (double)n; }
                t.junctions.TryGetValue(j, out var row);
                t.junctions[j] = (row.heads + 1, Mathf.Max(row.wrong, wrong / (float)n), j >= 0 ? all[j].centre : new Vector2(p.x, p.z), row.both);
            }
            // crossing ways green together, by what the heads show
            foreach (var g in shown.GroupBy(s => s.junction))
            {
                var ways = g.Select(s => (s.group, s.channel)).Distinct().ToList();
                bool both = false;
                for (int a = 0; a < ways.Count && !both; a++)
                    for (int b = a + 1; b < ways.Count && !both; b++)
                    {
                        if (ways[a].group == ways[b].group) continue;
                        for (double s = 0; s < SpanS && !both; s += StepS)
                            both = CitySignals.AspectOf(ways[a].channel, s) == CitySignals.Aspect.Green && CitySignals.AspectOf(ways[b].channel, s) == CitySignals.Aspect.Green;
                    }
                if (!both) continue;
                t.crossing++;
                if (t.junctions.TryGetValue(g.Key, out var row)) t.junctions[g.Key] = (row.heads, row.wrong, row.at, true);
            }
        }

        static int JunctionOf(IReadOnlyList<CitySignals.Junction> all, Vector2 p)
        {
            int best = -1; float bd = 90f * 90f;
            for (int i = 0; i < all.Count; i++)
            {
                if (!all[i].signal) continue;
                float d = (all[i].centre - p).sqrMagnitude;
                if (d < bd) { bd = d; best = i; }
            }
            return best;
        }
    }
}
