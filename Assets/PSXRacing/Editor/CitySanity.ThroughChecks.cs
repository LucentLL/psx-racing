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
            // every B1 call re-solves the city's trims (~4 s): the boxes smallest first, within a time budget (the
            // tiles measured are counted against the tiles listed)
            boxes.Sort((p, q) => (p.width * p.height).CompareTo(q.width * q.height));
            float T = CityMeshes.TileSize;
            string was = System.Environment.GetEnvironmentVariable("PSX_SANITY_B1_BOX");
            int fails = 0, sunk = 0, flo = 0, sunk5 = 0, flo5 = 0, bld = 0, calls = 0, bad = 0, tilesRead = 0;
            var rxN = new Regex(@"SANITY B1 (\d+) .*?of (\d+) non-house buildings.*?sunk > 0\.15 OLD \d+ \| NEW (\d+), > 0\.5 \d+ \| (\d+).*?floating > 0\.15 OLD \d+ \| NEW (\d+), > 0\.5 \d+ \| (\d+)");
            var clock = System.Diagnostics.Stopwatch.StartNew();
            foreach (var b in boxes)
            {
                if (clock.Elapsed.TotalSeconds > 420) { bad++; continue; }      // a time guard: counted unread
                System.Environment.SetEnvironmentVariable("PSX_SANITY_B1_BOX", string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3}",
                    b.xMin * T, b.yMin * T, b.xMax * T - 0.01f, b.yMax * T - 0.01f));
                int len = log.Length;
                try { PartB1(); } catch (System.Exception ex) { Debug.LogException(ex); }
                string got = log.ToString(len, log.Length - len);
                log.Length = len;          // the per-box report stays in the editor log, the sum goes here
                calls++; tilesRead += b.width * b.height;
                var m = rxN.Match(got);
                if (!m.Success) { bad++; continue; }
                fails += int.Parse(m.Groups[1].Value); bld += int.Parse(m.Groups[2].Value);
                sunk += int.Parse(m.Groups[3].Value); sunk5 += int.Parse(m.Groups[4].Value);
                flo += int.Parse(m.Groups[5].Value); flo5 += int.Parse(m.Groups[6].Value);
            }
            System.Environment.SetEnvironmentVariable("PSX_SANITY_B1_BOX", was);
            Report("B1t", fails, string.Format(CultureInfo.InvariantCulture,
                "round B's B1 (FLOORFIX as shipped) on {0} boxes round the {1} tiles the through shifts touch ({2} boxes unread in the time budget; {9} box tiles read): {3} non-house buildings with an entrance wall; sunk > 0.15 m {4} (> 0.5 m {5}), floating > 0.15 m {6} (> 0.5 m {7}); {8:0} s",
                boxes.Count, tiles.Count, bad, bld, sunk, sunk5, flo, flo5, clock.Elapsed.TotalSeconds, tilesRead));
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
            double lat = 0, g1 = 0, hole = 0, sliver = 0, fgM2 = 0; long tris = 0, subs = 0; int fgRuns = 0, fgErr = 0;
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
                try { var fg = FrontGap(tm); fgM2 += fg.m2; fgRuns += fg.runs; } catch (System.Exception ex) { fgErr++; if (fgErr == 1) Debug.LogException(ex); }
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
            Report("FGt", (int)System.Math.Round(fgM2), string.Format(CultureInfo.InvariantCulture,
                "m2 of GRASS GROUND IN VIEW in a strip 1-4 m wide between a paved surface (road, walk, lot, paved ground) and a building, on those tiles, at 0.5 m along x and z (review D6: the strip a shifted walk opens in front of a fixed frontage; G2 counts only gaps under 1 m): {0} strips{1}",
                fgRuns, fgErr > 0 ? $"; {fgErr} tiles failed" : ""));
            Line(string.Format(CultureInfo.InvariantCulture, "  COST on those tiles: build {0:0} ms in all ({1:0.0} ms a tile, warm), ribbon spans drawn as one quad {2}, ribbon strips {3}; the through pass {4:0.0} ms a trims solve",
                buildMs, buildMs / Mathf.Max(1, tiles.Count), CityMeshes.RibbonQuads - ribbon0, CityMeshes.RibbonStrips - strips0, LineModel.ThruMs));
        }

        // ------------------------------------------------------------------------------------------------
        //  RESUMED FIX ROUND (12-08 evening, review D6): GRASS SEEN BETWEEN A WALK AND A BUILDING, as built. One
        //  built tile at 0.5 m in plan: the ground mesh's Ground submesh (the grass lattice) is G; the paved ground
        //  (its Pavement submesh), the walks, beds and pavers (its other submeshes), the roads and the kerbs are P;
        //  a building's roof or floor is B. A G cell is IN VIEW when no P lies on it (from 5 cm under to 4 m over it)
        //  and no B. A run of in-view G cells along x or z with a P cell at one end and a B cell at the other, 1-4 m
        //  long, is a strip of grass between the street side and the building: counted (each cell once).
        // ------------------------------------------------------------------------------------------------
        const int FgN = 512;
        const float FgStep = CityMeshes.TileSize / FgN;
        static float[] fgG; static byte[] fgF;   // fgF bits: 1 P anywhere, 2 P over the grass, 4 B, 8 counted
        struct FgTile { public double m2; public int runs; }

        static FgTile FrontGap(CityMeshes.TileMeshes tm)
        {
            var r = new FgTile();
            if (fgG == null) { fgG = new float[FgN * FgN]; fgF = new byte[FgN * FgN]; }
            for (int i = 0; i < fgG.Length; i++) fgG[i] = float.NaN;
            System.Array.Clear(fgF, 0, fgF.Length);
            if (tm.ground == null) return r;
            var gv = tm.ground.vertices;
            // pass 1: the grass lattice's top
            for (int sm = 0; sm < tm.ground.subMeshCount; sm++)
            {
                var s = tm.groundSlots != null && sm < tm.groundSlots.Length ? tm.groundSlots[sm] : CityMeshes.Slot.Ground;
                if (s != CityMeshes.Slot.Ground) continue;
                var tr = tm.ground.GetTriangles(sm);
                for (int q = 0; q + 2 < tr.Length; q += 3) FgTri(gv[tr[q]], gv[tr[q + 1]], gv[tr[q + 2]], 0);
            }
            // pass 2: the paved surfaces and the buildings
            for (int sm = 0; sm < tm.ground.subMeshCount; sm++)
            {
                var s = tm.groundSlots != null && sm < tm.groundSlots.Length ? tm.groundSlots[sm] : CityMeshes.Slot.Ground;
                if (s == CityMeshes.Slot.Ground) continue;
                var tr = tm.ground.GetTriangles(sm);
                for (int q = 0; q + 2 < tr.Length; q += 3) FgTri(gv[tr[q]], gv[tr[q + 1]], gv[tr[q + 2]], 1);
            }
            foreach (var m in new[] { tm.roads, tm.kerbs })
            {
                if (m == null) continue;
                var v = m.vertices;
                for (int sm = 0; sm < m.subMeshCount; sm++) { var tr = m.GetTriangles(sm); for (int q = 0; q + 2 < tr.Length; q += 3) FgTri(v[tr[q]], v[tr[q + 1]], v[tr[q + 2]], 1); }
            }
            if (tm.buildings != null)
            {
                var v = tm.buildings.vertices;
                for (int sm = 0; sm < tm.buildings.subMeshCount; sm++) { var tr = tm.buildings.GetTriangles(sm); for (int q = 0; q + 2 < tr.Length; q += 3) FgTri(v[tr[q]], v[tr[q + 1]], v[tr[q + 2]], 2); }
            }
            // the runs, along x (rows) then z (columns)
            const int minRun = 2, maxRun = 8;     // 1 m .. 4 m
            for (int axis = 0; axis < 2; axis++)
                for (int a = 0; a < FgN; a++)
                {
                    int b = 0;
                    while (b < FgN)
                    {
                        int k0 = axis == 0 ? a * FgN + b : b * FgN + a;
                        if (!FgView(k0)) { b++; continue; }
                        int e = b;
                        while (e + 1 < FgN && FgView(axis == 0 ? a * FgN + e + 1 : (e + 1) * FgN + a)) e++;
                        int len = e - b + 1;
                        if (len >= minRun && len <= maxRun && b > 0 && e + 1 < FgN)
                        {
                            byte lo = fgF[axis == 0 ? a * FgN + b - 1 : (b - 1) * FgN + a], hi = fgF[axis == 0 ? a * FgN + e + 1 : (e + 1) * FgN + a];
                            bool pb = (lo & 1) != 0 && (lo & 4) == 0 && (hi & 4) != 0, bp = (lo & 4) != 0 && (hi & 1) != 0 && (hi & 4) == 0;
                            if (pb || bp)
                            {
                                r.runs++;
                                for (int c = b; c <= e; c++)
                                {
                                    int k = axis == 0 ? a * FgN + c : c * FgN + a;
                                    if ((fgF[k] & 8) == 0) { fgF[k] |= 8; r.m2 += FgStep * FgStep; }
                                }
                            }
                        }
                        b = e + 1;
                    }
                }
            return r;
        }

        static bool FgView(int k) => !float.IsNaN(fgG[k]) && (fgF[k] & (2 | 4)) == 0;

        /// <summary>mode 0 the grass (its top), 1 a paved surface, 2 a building.</summary>
        static void FgTri(Vector3 a, Vector3 b, Vector3 c, int mode)
        {
            float minx = Mathf.Min(a.x, Mathf.Min(b.x, c.x)), maxx = Mathf.Max(a.x, Mathf.Max(b.x, c.x));
            float minz = Mathf.Min(a.z, Mathf.Min(b.z, c.z)), maxz = Mathf.Max(a.z, Mathf.Max(b.z, c.z));
            int i0 = Mathf.Max(0, Mathf.CeilToInt(minx / FgStep - 0.5f)), i1 = Mathf.Min(FgN - 1, Mathf.FloorToInt(maxx / FgStep - 0.5f));
            int j0 = Mathf.Max(0, Mathf.CeilToInt(minz / FgStep - 0.5f)), j1 = Mathf.Min(FgN - 1, Mathf.FloorToInt(maxz / FgStep - 0.5f));
            if (i0 > i1 || j0 > j1) return;
            float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
            if (Mathf.Abs(d) < 1e-7f) return;
            float inv = 1f / d;
            for (int j = j0; j <= j1; j++)
            {
                float pz = (j + 0.5f) * FgStep;
                for (int i = i0; i <= i1; i++)
                {
                    float px = (i + 0.5f) * FgStep;
                    float w0 = ((b.z - c.z) * (px - c.x) + (c.x - b.x) * (pz - c.z)) * inv;
                    if (w0 < -1e-4f) continue;
                    float w1 = ((c.z - a.z) * (px - c.x) + (a.x - c.x) * (pz - c.z)) * inv;
                    if (w1 < -1e-4f) continue;
                    float w2 = 1f - w0 - w1;
                    if (w2 < -1e-4f) continue;
                    float y = w0 * a.y + w1 * b.y + w2 * c.y;
                    int k = j * FgN + i;
                    if (mode == 0) { if (float.IsNaN(fgG[k]) || y > fgG[k]) fgG[k] = y; continue; }
                    if (mode == 2) { fgF[k] |= 4; continue; }
                    fgF[k] |= 1;
                    float g = fgG[k];
                    if (!float.IsNaN(g) && y >= g - 0.05f && y <= g + 4f) fgF[k] |= 2;
                }
            }
        }
    }
}
