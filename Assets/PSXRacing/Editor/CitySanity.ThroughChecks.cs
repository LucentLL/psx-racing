using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ROUND J2 FIX (12-08, review D10): the other SANITY classes where the through alignment can change them - every
    /// tile a shifted edge touches (city_sanity_through_tiles.txt, written by PartThrough of the NEW run; the OLD run
    /// reads the NEW run's list from PSX_SANITY_THRU_TILES so both measure the same tiles):
    ///   ThroughB1  round B's B1 (CitySanity.Buildings.cs, unchanged) on a box round each cluster of those tiles,
    ///              summed: storefront floors sunk / floating against the drawn surface in front (walks and curbs move
    ///              with a shifted arm, the buildings do not)
    ///   ThroughG   round L's per-tile ground raster (LtMeasure, unchanged) on exactly those tiles: G1 ground under
    ///              another surface, G2 holes + lattice seen in gaps under 1 m, and the lattice LEFT IN VIEW (drawn
    ///              and not covered: a grass strip opened between a moved walk and a fixed frontage, review D6, adds
    ///              to it whatever its width)
    ///   PSX_SANITY_ONLY=Junctions,Through,ThroughB1,ThroughG
    /// </summary>
    public static partial class CitySanity
    {
        static List<Vector2Int> ThruTiles()
        {
            string f = System.Environment.GetEnvironmentVariable("PSX_SANITY_THRU_TILES");
            if (string.IsNullOrEmpty(f) || !File.Exists(f)) f = Path.Combine(Root, "city_sanity_through_tiles.txt");
            var r = new List<Vector2Int>();
            if (!File.Exists(f)) return r;
            foreach (var ln in File.ReadAllLines(f))
            {
                var q = ln.Split(new[] { ' ', '\t', ',' }, System.StringSplitOptions.RemoveEmptyEntries);
                if (q.Length >= 2 && int.TryParse(q[0], out int x) && int.TryParse(q[1], out int z)) r.Add(new Vector2Int(x, z));
            }
            return r;
        }

        public static void PartThroughB1()
        {
            var tiles = ThruTiles();
            if (tiles.Count == 0) { Line("SANITY B1t 0 (no changed tiles listed: nothing to measure)"); return; }
            // clusters of 8-connected tiles, each one box
            var set = new HashSet<Vector2Int>(tiles); var seen = new HashSet<Vector2Int>();
            var boxes = new List<RectInt>();
            foreach (var t0 in tiles)
            {
                if (!seen.Add(t0)) continue;
                int x0 = t0.x, x1 = t0.x, z0 = t0.y, z1 = t0.y;
                var st = new Stack<Vector2Int>(); st.Push(t0);
                while (st.Count > 0)
                {
                    var c = st.Pop();
                    x0 = Mathf.Min(x0, c.x); x1 = Mathf.Max(x1, c.x); z0 = Mathf.Min(z0, c.y); z1 = Mathf.Max(z1, c.y);
                    for (int dx = -3; dx <= 3; dx++) for (int dz = -3; dz <= 3; dz++)
                    {
                        var nb = new Vector2Int(c.x + dx, c.y + dz);
                        if (set.Contains(nb) && seen.Add(nb)) st.Push(nb);
                    }
                }
                boxes.Add(new RectInt(x0, z0, x1 - x0 + 1, z1 - z0 + 1));
            }
            // every B1 call re-solves the city's trims (~4 s): at most 16 boxes, the two whose union adds the fewest
            // tiles merged first (the extra tiles are measured too: more buildings, never fewer)
            while (boxes.Count > 16)
            {
                int bi = 0, bk = 1; long best = long.MaxValue;
                for (int i = 0; i < boxes.Count; i++)
                    for (int k = i + 1; k < boxes.Count; k++)
                    {
                        var a = boxes[i]; var q = boxes[k];
                        int ux0 = Mathf.Min(a.xMin, q.xMin), uz0 = Mathf.Min(a.yMin, q.yMin), ux1 = Mathf.Max(a.xMax, q.xMax), uz1 = Mathf.Max(a.yMax, q.yMax);
                        long add = (long)(ux1 - ux0) * (uz1 - uz0) - (long)a.width * a.height - (long)q.width * q.height;
                        if (add < best) { best = add; bi = i; bk = k; }
                    }
                var A = boxes[bi]; var B = boxes[bk];
                int x0m = Mathf.Min(A.xMin, B.xMin), z0m = Mathf.Min(A.yMin, B.yMin), x1m = Mathf.Max(A.xMax, B.xMax), z1m = Mathf.Max(A.yMax, B.yMax);
                boxes[bi] = new RectInt(x0m, z0m, x1m - x0m, z1m - z0m);
                boxes.RemoveAt(bk);
            }
            float T = CityMeshes.TileSize;
            string was = System.Environment.GetEnvironmentVariable("PSX_SANITY_B1_BOX");
            int fails = 0, sunk = 0, flo = 0, sunk5 = 0, flo5 = 0, bld = 0, calls = 0, bad = 0;
            var rxN = new Regex(@"SANITY B1 (\d+) .*?of (\d+) non-house buildings.*?sunk > 0\.15 OLD \d+ \| NEW (\d+), > 0\.5 \d+ \| (\d+).*?floating > 0\.15 OLD \d+ \| NEW (\d+), > 0\.5 \d+ \| (\d+)");
            var clock = System.Diagnostics.Stopwatch.StartNew();
            foreach (var b in boxes)
            {
                if (clock.Elapsed.TotalSeconds > 300) { bad++; continue; }      // a time guard: counted unread
                System.Environment.SetEnvironmentVariable("PSX_SANITY_B1_BOX", string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3}",
                    b.xMin * T, b.yMin * T, b.xMax * T - 0.01f, b.yMax * T - 0.01f));
                int len = log.Length;
                try { PartB1(); } catch (System.Exception ex) { Debug.LogException(ex); }
                string got = log.ToString(len, log.Length - len);
                log.Length = len;          // the per-box report stays in the editor log, the sum goes here
                calls++;
                var m = rxN.Match(got);
                if (!m.Success) { bad++; continue; }
                fails += int.Parse(m.Groups[1].Value); bld += int.Parse(m.Groups[2].Value);
                sunk += int.Parse(m.Groups[3].Value); sunk5 += int.Parse(m.Groups[4].Value);
                flo += int.Parse(m.Groups[5].Value); flo5 += int.Parse(m.Groups[6].Value);
            }
            System.Environment.SetEnvironmentVariable("PSX_SANITY_B1_BOX", was);
            Report("B1t", fails, string.Format(CultureInfo.InvariantCulture,
                "round B's B1 (FLOORFIX as shipped) on {0} boxes round the {1} tiles the through shifts touch ({2} unread): {3} non-house buildings with an entrance wall; sunk > 0.15 m {4} (> 0.5 m {5}), floating > 0.15 m {6} (> 0.5 m {7}); {8:0} s",
                boxes.Count, tiles.Count, bad, bld, sunk, sunk5, flo, flo5, clock.Elapsed.TotalSeconds));
        }

        public static void PartThroughG()
        {
            var tiles = ThruTiles();
            if (tiles.Count == 0) { Line("SANITY G2t 0 (no changed tiles listed: nothing to measure)"); return; }
            var map = CityMap.Get();
            var trims = CityMeshes.NodeTrims(map);
            var proc = CityBuildings.Precompute(map);
            bool gWas = CityMeshes.GroundFixOn;
            CityMeshes.GroundFixOn = false;    // as shipped (PSX_CITY_GROUNDFIX unset)
            double lat = 0, g1 = 0, hole = 0, sliver = 0; long tris = 0, subs = 0;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var csv = new System.Text.StringBuilder("tx,tz,lattice_m2,g1_m2,in_view_m2,hole_m2,sliver_m2,all_tris\n");
            double buildMs = 0; long ribbon0 = CityMeshes.RibbonQuads, strips0 = CityMeshes.RibbonStrips;
            { var w = CityMeshes.Build(map, trims, proc, tiles[0].x, tiles[0].y); LtDestroy(w); }   // warm
            foreach (var t in tiles)
            {
                var bc = System.Diagnostics.Stopwatch.StartNew();
                var tm = CityMeshes.Build(map, trims, proc, t.x, t.y);
                buildMs += bc.Elapsed.TotalMilliseconds;
                if (tm == null) continue;
                var r = LtMeasure(tm);
                LtDestroy(tm);
                lat += r.latM2; g1 += r.g1M2; hole += r.holeM2; sliver += r.sliverM2; tris += r.allTris; subs += r.subMeshes;
                csv.Append(t.x).Append(',').Append(t.y).Append(',').Append(r.latM2.ToString("0.0", CultureInfo.InvariantCulture)).Append(',')
                   .Append(r.g1M2.ToString("0.0", CultureInfo.InvariantCulture)).Append(',').Append((r.latM2 - r.g1M2).ToString("0.0", CultureInfo.InvariantCulture)).Append(',')
                   .Append(r.holeM2.ToString("0.00", CultureInfo.InvariantCulture)).Append(',').Append(r.sliverM2.ToString("0.00", CultureInfo.InvariantCulture)).Append(',').Append(r.allTris).Append('\n');
            }
            CityMeshes.GroundFixOn = gWas;
            File.WriteAllText(JCsvPath("through_g"), csv.ToString());
            Report("G1t", (int)System.Math.Round(g1), string.Format(CultureInfo.InvariantCulture, "m2 of ground drawn under another surface on exactly the {0} tiles the through shifts touch (ground fix off, as shipped)", tiles.Count));
            Report("G2t", (int)System.Math.Round(hole + sliver), string.Format(CultureInfo.InvariantCulture, "m2 of holes on those tiles: nothing drawn {0:0.0} + lattice seen in a gap under 1 m {1:0.0}", hole, sliver));
            Report("G3t", (int)System.Math.Round(lat - g1), string.Format(CultureInfo.InvariantCulture,
                "m2 of ground lattice LEFT IN VIEW on those tiles (drawn {0:0}, under another surface {1:0}): a strip opened between a moved walk and a fixed frontage adds to it at any width; all triangles {2}, submeshes {3}; {4:0} s",
                lat, g1, tris, subs, clock.Elapsed.TotalSeconds));
            Line(string.Format(CultureInfo.InvariantCulture, "  COST on those tiles: build {0:0} ms in all ({1:0.0} ms a tile, warm), ribbon spans drawn as one quad {2}, ribbon strips {3}; the through pass {4:0.0} ms a trims solve",
                buildMs, buildMs / Mathf.Max(1, tiles.Count), CityMeshes.RibbonQuads - ribbon0, CityMeshes.RibbonStrips - strips0, LineModel.ThruMs));
        }
    }
}
