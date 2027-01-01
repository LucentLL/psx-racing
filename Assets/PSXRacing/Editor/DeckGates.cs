using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// EVERY PARKING DECK'S ENTRANCE (light-1231, the owner's slide 3 of 12-31): which one can drive into and which are shut.
    ///   List   every baked tile read through CityTileCache with CityTileFixes on: an entrance a line (deck_gates.tsv: place, way out, street,
    ///          shut or not), then the decks one can drive into (deck_open.tsv: the door, the street, the way in). No scene, no card.
    ///          Of every shut entrance: does a ray through the opening meet the shutter, and nothing before it but the side posts?
    /// PSX_TILECACHE_DIR = the shipped tiles; LP_OUT = the folder.
    /// </summary>
    public static class DeckGates
    {
        public static void List()
        {
            string dir = LightPackShots.dir = LightPackShots.Env("LP_OUT", "."); LightPackShots.tag = LightPackShots.Env("LP_TAG", "gates"); Directory.CreateDirectory(dir);
            System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(CityTileBake).TypeHandle);
            string folder = LightPackShots.Env("PSX_TILECACHE_DIR", ""); var m = CityTileCache.Manifest.Load(folder); if (m == null) { LightPackShots.Line("NO TILES"); EditorApplication.Exit(1); return; }
            string own = CityTileCache.EditorFingerprint != null ? CityTileCache.EditorFingerprint() : null;
            CityTileCache.EditorFingerprint = () => m.fingerprint; CityTileCache.Reset();
            LightPackShots.Line($"{(CityTileCache.On ? "tiles" : "NO TILES")}: {CityTileCache.Why}; the city's number in this code is {(own == m.fingerprint ? "the bake's" : "NOT the bake's: " + own)}");
            var map = CityMap.Get(); var rows = new List<string>(); int n = 0, bad = 0, hit = 0, miss = 0;
            CityTileFixes.On = true; CityTileFixes.Arm();
            CityTileFixes.SeenGate = (tx, tz, p, outw, high, deep, what) => { lock (rows) rows.Add(FormattableString.Invariant($"{tx},{tz}\t{p.x:0.00}\t{p.y:0.00}\t{p.z:0.00}\t{outw.x:0.000}\t{outw.z:0.000}\t{high:0.00}\t{deep:0.0}\t{what}")); };
            var files = Directory.GetFiles(folder, "t*.bin"); var t0 = DateTime.Now;
            Parallel.ForEach(files, new ParallelOptions { MaxDegreeOfParallelism = 8 }, f =>
            {
                var q = Path.GetFileNameWithoutExtension(f).Substring(1).Split('_'); if (q.Length != 2 || !int.TryParse(q[0], out int tx) || !int.TryParse(q[1], out int tz)) return;
                var d = CityTileCache.Read(folder, tx, tz, false); System.Threading.Interlocked.Increment(ref n);
                if (d.error != null) System.Threading.Interlocked.Increment(ref bad); d.Release();
            });
            string Street(Vector2 p) => map.NearestRoadPoint(p, 60f, true, out int e, out _, out _) ? map.edges[e].name ?? "-" : "-";
            Around(folder, rows, dir);
            File.WriteAllLines(Path.Combine(dir, "deck_gates.tsv"), new[] { "tile\tx\ty\tz\toutX\toutZ\thigh\tdeep\twhat\tstreet" }.Concat(rows.OrderBy(r => r).Select(r => { var c = r.Split('\t'); return r + "\t" + Street(new Vector2(float.Parse(c[1], System.Globalization.CultureInfo.InvariantCulture), float.Parse(c[3], System.Globalization.CultureInfo.InvariantCulture))); })));
            LightPackShots.Line($"{n} tiles read ({(DateTime.Now - t0).TotalSeconds:0} s), {bad} not readable; entrances {rows.Count}: {string.Join(", ", rows.GroupBy(r => r.Split('\t')[8]).Select(g => g.Count() + " " + g.Key))}; slabs {CityTileFixes.Aprons}, shut {CityTileFixes.Shut}, not shut {CityTileFixes.NotShut}; longest tile {CityTileFixes.WorstMs:0.0} ms");
            var open = new StringBuilder("row\tbld\tlevels\tx\ty\tz\tstreet\tdrive m\tway\tthe lap begins at x,z\theading\n"); int k = 0, fronts = 0;
            foreach (var r in CityMeshes.DeckRows(map))
            {
                if (r.bld >= 0 && r.front && !r.drivable) fronts++;
                if (!r.drivable) continue; var d = CityDecks.ForFootprint(r.bld); var w = d.W(d.EntryP.x, d.EntryP.y); k++;
                open.Append(FormattableString.Invariant($"{r.row}\t{r.bld}\t{d.levels}\t{w.x:0.0}\t{d.y0:0.0}\t{w.y:0.0}\t{Street(w)}\t{d.driveLen:0.0}\t{d.way}\t{(d.lap != null && d.lap.Length > 6 ? FormattableString.Invariant($"{d.lap[0].x:0.0},{d.lap[0].z:0.0}\t{Mathf.Repeat(Mathf.Atan2(d.lap[6].x - d.lap[0].x, d.lap[6].z - d.lap[0].z) * Mathf.Rad2Deg, 360f):0}") : "-")}\n"));
            }
            File.WriteAllText(Path.Combine(dir, "deck_open.tsv"), open.ToString());
            LightPackShots.Line($"decks one can drive into: {k}; other decks with their own front: {fronts}{(hit + miss > 0 ? $"; {hit} {miss}" : "")}");
            EditorApplication.Exit(0);
        }
    
        /// <summary>What lies before the entrances of DG_TILES ("tx,tz;tx,tz"): for every mesh the highest triangle at each half metre, along the wall and out of it, against the sill.</summary>
        static void Around(string folder, List<string> rows, string dir)
        {
            var o = new StringBuilder();
            foreach (var t in LightPackShots.Env("DG_TILES", "-11,21").Split(';'))
                foreach (var r in rows.Where(x => x.StartsWith(t + "\t")).OrderBy(x => x))
                {
                    var c = r.Split('\t'); float P(int i) => float.Parse(c[i], System.Globalization.CultureInfo.InvariantCulture); var q = t.Split(',');
                    var d = CityTileCache.Read(folder, int.Parse(q[0]), int.Parse(q[1]), false); if (d.error != null) continue;
                    var at = new Vector3(P(1), P(2), P(3)) - d.tm.origin; var outw = new Vector3(P(4), 0f, P(5)).normalized; var along = Vector3.Cross(outw, Vector3.up);
                    o.AppendLine("== " + r);
                    for (int m = 0; m < 8; m++)
                    {
                        bool any = false; var text = new StringBuilder();
                        for (float y = 7f; y >= -1f; y -= 0.5f)
                        {
                            text.Append(y.ToString("0.0").PadLeft(5));
                            for (float s = -6f; s <= 6f; s += 0.75f)
                            {
                                var p = at + outw * y + along * s; float h = CityTileFixes.Top(d, m, p.x, p.z, at.y + 1f);
                                if (h > float.MinValue && h > at.y - 3f) { any = true; text.Append((h - at.y).ToString("0.00").PadLeft(6)); } else text.Append("     .");
                            }
                            text.Append('\n');
                        }
                        if (any) o.Append("mesh " + m + "\n" + text);
                    }
                    d.Release();
                }
            File.WriteAllText(Path.Combine(dir, "deck_around.txt"), o.ToString());
        }
    }
}
