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
    /// ROAD SURVEY STAGE 4: THE FORK CHECK (owner 11-27, Wendover: "overlapping and conflicting road lines"), CORRECTED
    /// IN ROADS 11-30. The island gate reads 0 at the Wendover split, so it cannot judge this class. Read from the tiles
    /// as the game builds them (CityMeshes.Build, live, cache off) around each spot, and from the line model. Every
    /// place names WHO (the road tap: a ribbon's edge, GoreBase + a gore's host, FanBase + a fan's node, -1 untapped).
    ///   (a) PAINT IN A LANE. A painted texel (a 0.25 m cell of the top sheet whose own U lies in a line column of its
    ///       profile; stage 4 asked for a whole TRIANGLE inside one column, so a full-width span drawn as one quad, its U
    ///       running 0..1, showed it no lines at all) inside a lane's interior (more than 0.45 m in from both of the lane's own LinesAt lines, laid
    ///       where the edge's ribbon is drawn: past its trims, not on a branch's clipped stretch, not over a merge zone's
    ///       cut), on the lane's own level (within 1.5 m):
    ///         FOREIGN   another road's ribbon painted it: the fault.
    ///         ownpaint  the lane's own edge painted it (its marks: an arrow, ONLY, an aux lane's dotted line, a
    ///                   crosswalk, a stop line): not a fault.
    ///         cutlane   it lies in the nominal lane of a ramp over its merge zone's cut (no ramp is drawn there: the
    ///                   host's aux lane and its paint own the place): not a fault.
    ///         overpass  the paint is on a sheet 1.5 m or more above or below the lane (a deck over a road): not a fault.
    ///       STAGE 4 COUNTED ALL FOUR AS FOREIGN: 1,349 of its 1,406 places were the roads' own marks and 54 were decks
    ///       over roads. The total line gives the stage 4 sum too.
    ///         ACROSS    (new) a SOLID line (an edge line, a solid yellow, a channelizing or solid lane line) of
    ///                   another road inside the nominal lane of a branch on its CLIPPED stretch (the branch's lane runs
    ///                   on there, into its host): a solid line across a mouth or along a cut lane. The Wendover
    ///                   fault as the owner saw it. Reported beside the five counts. A place needs 6 painted cells
    ///                   in its 4 m, so a dotted extension (MUTCD 3B.09) across a mouth is not counted.
    ///   (b) TWO SURFACES: a 0.25 m cell of a road's own pavement covered by two driving-surface sheets (every road
    ///       slot, decks included): COPLANAR (under 1 cm apart: they fight), LAYERED (6 cm - 2.5 m: one stands on the
    ///       other), MATERIAL (a concrete deck sheet and an asphalt sheet within 0.5 m). HIDDEN, not a fault: a sheet
    ///       1 - 6 cm under the top (the builders' seam floors), and (roads 11-30, class "underlay") a gore quad or an
    ///       untapped underlay 6 cm or more UNDER a ribbon or a fan (the gore's seam reach under a pavement's edge sinks
    ///       with the gore's slope; a seam strip runs 8 cm down by design): stage 4 counted 178 of those as LAYERED.
    ///   (c) DECK END IN A ROAD: a bridge edge's end section of which any point lies inside the drawn ribbon of another
    ///       non-bridge road that is not the deck's own through continuation (line model extents). City-wide, no tiles.
    /// A PLACE is a 4 m cell with 4 or more 0.25 m cells (1 m of line, 0.25 m2).
    ///   -executeMethod PSXRacing.EditorTools.CityForkCheck.Run
    ///   PSX_FC_SPOTS=file (the spot csv: id,x,z,heading,edges,nodes,kind,owner_date,owner_words,radius,must)
    ///   PSX_FC_TAG=name -> city_forkcheck_name.txt / .tsv in the project folder
    /// </summary>
    public static class CityForkCheck
    {
        const float Cell = 0.25f, PlaceM = 4f, LevelM = 1.5f;
        /// <summary>ACROSS: a place needs 6 painted cells in its 4 m. A 0.15 m line shows in about 0.6 of the 0.25 m cells it
        /// runs through: a solid line gives 8 to 10 a place, a dotted extension (0.9 m of paint in 3.66 m) 2 to 4.</summary>
        const int AcrossCells = 6;
        const int CFor = 0, CCop = 1, CLay = 2, CMat = 3, CHid = 4, COwn = 5, CCut = 6, COver = 7, CAcross = 8, CUnder = 9, CSeam = 10, CNonOwner = 11, NC = 12;
        static readonly string[] ClassNames = { "FOREIGN", "COPLANAR", "LAYERED", "MATERIAL", "hidden", "ownpaint", "cutlane", "overpass", "ACROSS", "underlay", "SEAM", "NONOWNER" };
        sealed class Hits
        {
            public readonly List<Vector2>[] p = new List<Vector2>[NC];
            /// <summary>WHO, in step with p: paint classes (painter, the lane's edge); two surfaces (top, second).</summary>
            public readonly List<(int, int)>[] w = new List<(int, int)>[NC];
            public int tris;
            public Hits() { for (int c = 0; c < NC; c++) { p[c] = new List<Vector2>(); w[c] = new List<(int, int)>(); } }
            public void Add(int c, Vector2 at, int a, int b) { p[c].Add(at); w[c].Add((a, b)); }
        }
        public const int GoreBase = 1000000, FanBase = 2000000;

        public static void Run()
        {
            string tag0 = System.Environment.GetEnvironmentVariable("PSX_FC_TAG") ?? "run";
            int code = 0;
            if (System.Environment.GetEnvironmentVariable("PSX_FC_BOTH") == "1")
            {
                // (road lines 12-04) both arms in one editor: the line union off, then on (live tiles each time)
                bool was = CityMeshes.LineUnionOn;
                CityMeshes.LineUnionOn = false; code |= RunOnce(tag0 + "_off");
                CityMeshes.LuTested = CityMeshes.LuCut = CityMeshes.LuForeign = CityMeshes.LuSeamLesser = CityMeshes.LuAcross = CityMeshes.LuDotMarks = CityMeshes.LuDotGaps = CityMeshes.LuTrisAdded = 0; CityMeshes.LuMs = 0;
                CityMeshes.LineUnionOn = true; code |= RunOnce(tag0 + "_on");
                CityMeshes.LineUnionOn = was;
            }
            else code = RunOnce(tag0);
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }

        public static int RunOnce(string tag)
        {
            var inv = CultureInfo.InvariantCulture;
            string spotsCsv = System.Environment.GetEnvironmentVariable("PSX_FC_SPOTS");
            string root = Directory.GetParent(Application.dataPath).FullName;
            var log = new StringBuilder($"FORK CHECK {System.DateTime.Now:yyyy-MM-dd HH:mm} tag {tag}; LINEUNION {(CityMeshes.LineUnionOn ? 1 : 0)}\n");
            var tsv = new StringBuilder("spot\tclass\tx\tz\tcells\ta\tb\n");
            int code = 0;
            try
            {
                var map = CityMap.Get();
                var trims = CityMeshes.NodeTrims(map);
                var buildings = CityBuildings.Precompute(map);
                CityMeshes.RecordTap = true;
                // (c) city-wide
                var deckEnds = DeckEnds(map, trims);
                log.Append($"(c) DECK END IN A ROAD, city-wide: {deckEnds.Count} deck ends\n");
                // (roads 11-30) (c) AS DRAWN: the line model's ribbon is not always drawn (a ramp over its zone's cut, a branch
                // collapsed onto its host): of each deck end, is the other road's ribbon DRAWN at that point (a tapped
                // triangle of it within 1.5 m of the deck), and is that road on the ground there (not carried on the
                // structure itself)? Only then asphalt lies at a deck's end inside another road's pavement.
                int drawnAsphalt = 0;
                for (int di = 0; di < deckEnds.Count; di++)
                {
                    var d = deckEnds[di];
                    var tmD = CityMeshes.Build(map, trims, buildings, Mathf.FloorToInt(d.p.x / CityMeshes.TileSize), Mathf.FloorToInt(d.p.y / CityMeshes.TileSize));
                    d.drawn = DrawnThere(tmD, d.road, d.p, d.y);
                    d.roadOnDeck = map.edges[d.road].ElevatedAt(d.rs);
                    deckEnds[di] = d;
                    if (d.drawn && !d.roadOnDeck) drawnAsphalt++;
                }
                log.Append($"(c) AS DRAWN: {drawnAsphalt} of them have the other road's ribbon drawn there on the ground (the rest: not drawn there, a zone's cut or a collapsed branch; or carried on the structure too)\n");
                foreach (var d in deckEnds) log.Append(string.Format(inv, "  deck e{0} end at node {1} ({2:0.0}, {3:0.0}) inside e{4} '{5}'{6}\n", d.deck, d.node, d.p.x, d.p.y, d.road, map.edges[d.road].name ?? "",
                    d.drawn && !d.roadOnDeck ? " DRAWN ON THE GROUND" : d.drawn ? " (drawn, on the structure too)" : " (not drawn there)"));
                if (string.IsNullOrEmpty(spotsCsv)) throw new System.Exception("PSX_FC_SPOTS not set");
                var spots = CityIslandGate.ReadSpots(spotsCsv);
                var cache = new Dictionary<long, Hits>();
                double ms = 0; int built = 0; long tris = 0; double worstMs = 0; int worstTris = 0; string worstMsAt = "", worstTrisAt = "";
                int[] tot = new int[NC]; int totC = 0;
                foreach (var sp in spots)
                {
                    var hits = new Hits();
                    int tx0 = Mathf.FloorToInt((sp.p.x - sp.r) / CityMeshes.TileSize), tx1 = Mathf.FloorToInt((sp.p.x + sp.r) / CityMeshes.TileSize);
                    int tz0 = Mathf.FloorToInt((sp.p.y - sp.r) / CityMeshes.TileSize), tz1 = Mathf.FloorToInt((sp.p.y + sp.r) / CityMeshes.TileSize);
                                        var cellsIn = new int[NC];
                    var placeCount = new Dictionary<(int, long), int>();
                    var placeWho = new Dictionary<(int, long), Dictionary<(int, int), int>>();
                    for (int tz = tz0; tz <= tz1; tz++)
                        for (int tx = tx0; tx <= tx1; tx++)
                        {
                            long k = ((long)tx << 32) ^ (uint)tz;
                            if (!cache.TryGetValue(k, out var th))
                            {
                                var sw = System.Diagnostics.Stopwatch.StartNew();
                                var tm = CityMeshes.Build(map, trims, buildings, tx, tz);
                                double one = sw.Elapsed.TotalMilliseconds;
                                ms += one; built++; if (one > worstMs) { worstMs = one; worstMsAt = tx + "," + tz; }
                                th = Analyse(map, trims, tm);
                                tris += th.tris; if (th.tris > worstTris) { worstTris = th.tris; worstTrisAt = tx + "," + tz; }
                                cache[k] = th;
                            }
                            var lists = th.p; var whos = th.w;
                            for (int c = 0; c < NC; c++)
                                for (int qi = 0; qi < lists[c].Count; qi++)
                                {
                                    var q = lists[c][qi];
                                    if ((q - sp.p).magnitude > sp.r) continue;
                                    cellsIn[c]++;
                                    long pk = ((long)Mathf.FloorToInt(q.x / PlaceM) << 32) ^ (uint)Mathf.FloorToInt(q.y / PlaceM);
                                    placeCount.TryGetValue((c, pk), out int n); placeCount[(c, pk)] = n + 1;
                                                                        if (!placeWho.TryGetValue((c, pk), out var wd)) placeWho[(c, pk)] = wd = new Dictionary<(int, int), int>();
                                    wd.TryGetValue(whos[c][qi], out int wn); wd[whos[c][qi]] = wn + 1;
                                }
                        }
                    var places = new int[NC];
                    foreach (var kv in placeCount)
                        if (kv.Value >= (kv.Key.Item1 == CAcross || kv.Key.Item1 == CSeam ? AcrossCells : kv.Key.Item1 == CNonOwner ? 2 : 4))
                        {
                            places[kv.Key.Item1]++;
                            long pk = kv.Key.Item2; float px = ((int)(pk >> 32) + 0.5f) * PlaceM, pz = ((int)(pk & 0xffffffff) + 0.5f) * PlaceM;
                            int wa = -1, wb = -1, wbest = 0;
                            if (placeWho.TryGetValue(kv.Key, out var wd2)) foreach (var w2 in wd2) if (w2.Value > wbest) { wbest = w2.Value; wa = w2.Key.Item1; wb = w2.Key.Item2; }
                            tsv.Append(string.Format(inv, "{0}\t{1}\t{2:0.0}\t{3:0.0}\t{4}\t{5}\t{6}\n", sp.id, ClassNames[kv.Key.Item1], px, pz, kv.Value, wa, wb));
                        }
                    int dk = deckEnds.Count(d => (d.p - sp.p).magnitude <= sp.r);
                    for (int c = 0; c < NC; c++) tot[c] += places[c];
                    totC += dk;
                    log.Append(string.Format(inv, "SPOT {0} [{1}]: FOREIGN {2} ({3:0.0} m) COPLANAR {4} LAYERED {5} MATERIAL {6} ({7:0.0} m2 in all) DECKEND {8} ACROSS {12} | hidden {9} | own paint {10} cut lane {11} overpass {13}\n",
                        sp.id, sp.kind, places[0], cellsIn[0] * Cell, places[1], places[2], places[3], (cellsIn[1] + cellsIn[2] + cellsIn[3]) * Cell * Cell, dk, places[4], places[5], places[6], places[8], places[7]));
                }
                log.Append(string.Format(inv, "TOTAL over {0} spots: FOREIGN {1} COPLANAR {2} LAYERED {3} MATERIAL {4} DECKEND {5} ACROSS {9} (places) | hidden {6} | own paint {7} cut lane {8} overpass {10} underlay {12} (not faults; stage 4's FOREIGN = FOREIGN + own paint + cut lane + overpass = {11}, its LAYERED = LAYERED + underlay = {13})\n", spots.Count, tot[0], tot[1], tot[2], tot[3], totC, tot[4], tot[5], tot[6], tot[8], tot[7], tot[0] + tot[5] + tot[6] + tot[7], tot[9], tot[2] + tot[9]));
                log.Append(string.Format(inv, "cost: {0} tiles, {1:0} triangles a tile, build {2:0} ms a tile; worst {3} triangles (tile {4}), worst {5:0} ms (tile {6})\n", built, built > 0 ? (double)tris / built : 0, built > 0 ? ms / built : 0, worstTris, worstTrisAt, worstMs, worstMsAt));
                log.Append(string.Format(inv, "TOTAL SEAM {0} (places: a solid line between two same-way one-way pavements at one level)\n", tot[CSeam]));
                log.Append(string.Format(inv, "TOTAL NONOWNER {0} (places: a visible paint cell of ANY line of a road inside the drawn pavement of the road that owns it there - same way, one level; 2 cells a place)\n", tot[CNonOwner]));
                log.Append(string.Format(inv, "owner pass: {0} non-owner triangles cut, {1} wholly dropped, {2:0} m2 dropped, {3} layered pieces kept; same-road duplicate broken-line pieces blanked {4}\n", CityMeshes.LuOwnTriCut, CityMeshes.LuOwnTriDropped, CityMeshes.LuOwnDropM2, CityMeshes.LuLayeredKept, CityMeshes.LuDupes));
                log.Append(string.Format(inv, "line union: {0} ribbon triangles near another road tested, {1} cut, {2} triangles added; pieces blanked FOREIGN {3}, SEAM lesser {4}, SEAM gaps {5}, ACROSS {6}; yellow marks to white {7}; {8:0.0} ms in all ({9:0.00} ms a tile); LANECLIP {10:0.0} ms in all\n",
                    CityMeshes.LuTested, CityMeshes.LuCut, CityMeshes.LuTrisAdded, CityMeshes.LuForeign, CityMeshes.LuSeamLesser, CityMeshes.LuDotGaps, CityMeshes.LuAcross, CityMeshes.LuDotMarks, CityMeshes.LuMs, built > 0 ? CityMeshes.LuMs / built : 0, CityMeshes.LaneClipMs));
            }
            catch (System.Exception ex) { log.Append("FAILED: " + ex + "\n"); code = 1; }
            File.WriteAllText(Path.Combine(root, $"city_forkcheck_{tag}.txt"), log.ToString());
            File.WriteAllText(Path.Combine(root, $"city_forkcheck_{tag}.tsv"), tsv.ToString());
            Debug.Log(log.ToString());
            return code;
        }

        /// <summary>The tap's owner of each vertex of the tile's road mesh (a ribbon's edge, GoreBase + host, FanBase + node, -1).</summary>
        public static int[] OwnersOf(CityMeshes.TileMeshes tm) => Owners(tm);
        static int[] Owners(CityMeshes.TileMeshes tm)
        {
            var own = new int[tm.roads.vertexCount]; for (int i = 0; i < own.Length; i++) own[i] = -1;
            if (tm.tap == null || tm.tap.slotBase == null) return own;
            int BaseOf(int slot) { for (int i = 0; i < tm.roadSlots.Length; i++) if ((int)tm.roadSlots[i] == slot) return tm.tap.slotBase[i]; return -1; }
            void Mark(int from, int count, int key) { for (int i = Mathf.Max(0, from); i < Mathf.Min(own.Length, from + count); i++) own[i] = key; }
            foreach (var sp in tm.tap.spans) { int b = BaseOf(sp.slot); if (b >= 0) Mark(b + sp.bucketV, 4 * Mathf.Max(1, sp.strips), sp.edge); }
            foreach (var sp in tm.tap.gores) { int b = BaseOf(sp.slot); if (b >= 0) Mark(b + sp.bucketV, 4, GoreBase + sp.edge); }
            foreach (var fa in tm.tap.fans) { int b = BaseOf(fa.slot); if (b >= 0) Mark(b + fa.bucketV, fa.count, FanBase + fa.node); }
            foreach (var pc in tm.tap.pieces) { int b = BaseOf(pc.slot); if (b >= 0) Mark(b + pc.bucketV, pc.count, pc.owner); }
            return own;
        }

        /// <summary>A triangle of that edge's ribbon is drawn over the plan point q within 1.5 m of height y.</summary>
        static bool DrawnThere(CityMeshes.TileMeshes tm, int edge, Vector2 q, float y)
        {
            if (tm.roads == null || tm.roadSlots == null) return false;
            var own = Owners(tm); var v = tm.roads.vertices; var o = tm.origin;
            float qx = q.x - o.x, qz = q.y - o.z;
            for (int sm = 0; sm < tm.roads.subMeshCount && sm < tm.roadSlots.Length; sm++)
            {
                var t = tm.roads.GetTriangles(sm);
                for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    if (own[t[i]] != edge) continue;
                    Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                    float den = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                    if (Mathf.Abs(den) < 1e-9f) continue;
                    float l1 = ((b.z - c.z) * (qx - c.x) + (c.x - b.x) * (qz - c.z)) / den;
                    float l2 = ((c.z - a.z) * (qx - c.x) + (a.x - c.x) * (qz - c.z)) / den;
                    float l3 = 1f - l1 - l2;
                    if (l1 < -1e-3f || l2 < -1e-3f || l3 < -1e-3f) continue;
                    if (Mathf.Abs(l1 * a.y + l2 * b.y + l3 * c.y - y) < 1.5f) return true;
                }
            }
            return false;
        }

        static readonly Dictionary<long, bool> sameWay = new Dictionary<long, bool>();
        static Hits Analyse(CityMap map, CityMeshes.Trims trims, CityMeshes.TileMeshes tm)
        {
            var h = new Hits();
            var o = tm.origin;
            float m0 = -8f;
            int N = Mathf.CeilToInt((CityMeshes.TileSize + 16f) / Cell);
            var top = new float[N * N]; var sec = new float[N * N]; var cnt = new byte[N * N];
            var topC = new bool[N * N]; var secC = new bool[N * N]; var topP = new bool[N * N]; var topS = new bool[N * N];
            var topW = new int[N * N]; var secW = new int[N * N];
            var covE = new int[N * N * 3]; var covY = new float[N * N * 3];
            for (int k = 0; k < covE.Length; k++) covE[k] = -1;
            for (int k = 0; k < top.Length; k++) { top[k] = float.NegativeInfinity; sec[k] = float.NegativeInfinity; topW[k] = secW[k] = -1; }
            if (tm.roads != null && tm.roadSlots != null)
            {
                var v = tm.roads.vertices; var uv = tm.roads.uv;
                var own = Owners(tm);
                for (int sm = 0; sm < tm.roads.subMeshCount && sm < tm.roadSlots.Length; sm++)
                {
                    if (!CityMeshes.RoadSlot((int)tm.roadSlots[sm], out int prof, out int surf)) continue;
                    bool concrete = surf >= 2;
                    LineModel.Layout lay = prof != CityMeshes.JunctionProfile && prof >= 0 && prof < RoadProfiles.ProfileCount ? LineModel.LayoutOf(prof) : null;
                    float[] colLo = null, colHi = null; bool[] colSolid = null;
                    if (lay != null && lay.x0 != null)
                    {
                        colLo = new float[lay.x0.Length]; colHi = new float[lay.x0.Length]; colSolid = new bool[lay.x0.Length];
                        for (int j = 0; j < lay.x0.Length; j++)
                        {
                            colLo[j] = lay.x0[j] / (float)lay.texW - 1e-4f; colHi[j] = (lay.x1[j] + 1) / (float)lay.texW + 1e-4f;
                            colSolid[j] = lay.kind[j] == LineModel.KEdgeP || lay.kind[j] == LineModel.KEdgeM || lay.kind[j] == LineModel.KYellow;
                        }
                    }
                    var t = tm.roads.GetTriangles(sm);
                    h.tris += t.Length / 3;
                    for (int i = 0; i + 2 < t.Length; i += 3)
                    {
                        Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                        float ua = 0f, ub = 0f, uc = 0f;
                        bool haveU = colLo != null && uv != null && uv.Length == v.Length;
                        if (haveU) { ua = uv[t[i]].x; ub = uv[t[i + 1]].x; uc = uv[t[i + 2]].x; }
                        int who = own[t[i]];
                        Raster(a, b, c, ua, ub, uc, N, m0, (k, y, u) =>
                        {
                            // (roads 11-30) the cell's own U against the profile's line columns: a full-width span is ONE quad
                            // whose U runs 0..1, and stage 4's test (a triangle wholly inside one column) never saw its lines
                            bool paint = false, solid = false;
                            if (haveU) for (int j = 0; j < colLo.Length; j++) if (u >= colLo[j] && u <= colHi[j]) { paint = true; solid = colSolid[j]; break; }
                            if (cnt[k] < 255) cnt[k]++;
                            if (who >= 0 && who < GoreBase)
                                for (int q3 = 0; q3 < 3; q3++) { int ck = k * 3 + q3; if (covE[ck] == who) break; if (covE[ck] < 0) { covE[ck] = who; covY[ck] = y; break; } }
                            if (y > top[k]) { sec[k] = top[k]; secC[k] = topC[k]; secW[k] = topW[k]; top[k] = y; topC[k] = concrete; topP[k] = paint; topS[k] = solid; topW[k] = who; }
                            else if (y > sec[k]) { sec[k] = y; secC[k] = concrete; secW[k] = who; }
                        });
                    }
                }
            }
            // the lane interiors of every drawn ribbon on the tile
            var lane = new bool[N * N]; var road = new bool[N * N]; var laneW = new int[N * N];
            var laneW2 = new int[N * N]; var cutL = new int[N * N]; var clipL = new int[N * N];
            var laneY = new float[N * N]; var laneY2 = new float[N * N]; var clipY = new float[N * N];
            for (int k = 0; k < laneW2.Length; k++) { laneW2[k] = -1; cutL[k] = -1; clipL[k] = -1; }
            var rOwn = new int[N * N]; var rOwn2 = new int[N * N]; var bOwn = new int[N * N];
            var rT = new Vector2[N * N]; var rT2 = new Vector2[N * N]; var bN = new Vector2[N * N]; var bT = new Vector2[N * N];
            var rY = new float[N * N]; var rY2 = new float[N * N];
            for (int k = 0; k < rOwn.Length; k++) { rOwn[k] = rOwn2[k] = bOwn[k] = -1; }
            var segs = new HashSet<int>();
            var min = new Vector2(o.x, o.z); var max = min + Vector2.one * CityMeshes.TileSize;
            map.EdgeSegsInRect(min - Vector2.one * 10f, max + Vector2.one * 10f, segs);
            var edges = new HashSet<int>(); foreach (int pk in segs) edges.Add(pk >> 12);
            var lines = new List<LineModel.LineAt>();
            foreach (int ei in edges)
            {
                var e = map.edges[ei];
                if (e.a == e.b || e.tunnel) continue;
                // (roads 11-30) A BRIDGE WAY ON THE GROUND IS A ROAD. The check left out every bridge-tagged edge whole; such an
                // edge is now read on its ground stretches (its approaches) and stays out on its structure (a twin deck's one
                // slab carries both roads' paint). NOT the reason the check reads 0 at Wendover in OLD (its two roads are not
                // bridge-tagged): there the owner's line is a SOLID EDGE LINE LYING ON THE BOUNDARY between the two roads' lanes
                // (the wrong kind of line at a lane boundary), which no class here counts. See HANDOFF, ROADS 11-30.
                bool bridgeWay = e.bridge;
                if (bridgeWay && (e.stS == null || e.stS.Length < 2)) continue;
                float s0 = trims.atA[ei], s1 = e.length - trims.atB[ei];
                for (float s = s0; s <= s1; s += 0.5f)
                {
                    if (bridgeWay && e.ElevatedAt(s)) continue;
                    {
                        // the ROAD mask: (b) counts only on a map road's own drawn pavement, not on a lot or a yard
                        LineModel.Extents(e, s, out float eM, out float eP);
                        var pp = e.PointAt(s); var tt = e.TangentAt(s); var ll = new Vector2(-tt.y, tt.x);
                        bool zc = CityMeshes.ZoneCutAt(e, s);
                        for (float l = -eM; l <= eP; l += Cell * 0.8f)
                        {
                            var w = pp + ll * l;
                            int i = Mathf.FloorToInt((w.x - o.x - m0) / Cell), j = Mathf.FloorToInt((w.y - o.z - m0) / Cell);
                            if (i >= 0 && j >= 0 && i < N && j < N)
                            {
                                int kk = j * N + i;
                                road[kk] = true;
                                if (!e.oneway || zc) continue;
                                // (road lines 12-04) SEAM: who paves the cell, and the edge's boundary bands (0.5 m in from each edge)
                                if (rOwn[kk] < 0) { rOwn[kk] = ei; rT[kk] = tt; rY[kk] = e.YAt(s); }
                                else if (rOwn[kk] != ei && rOwn2[kk] < 0) { rOwn2[kk] = ei; rT2[kk] = tt; rY2[kk] = e.YAt(s); }
                                if (l < -eM + 0.5f || l > eP - 0.5f) { bOwn[kk] = ei; bN[kk] = l < 0f ? -ll : ll; bT[kk] = tt; }
                            }
                        }
                    }
                    bool zoneCut = CityMeshes.ZoneCutAt(e, s);                // (roads 11-30) a merge zone's cut: no ramp is drawn, the host's aux lane owns it
                    bool clipped = !zoneCut && CityMeshes.AuditView.ClipAt(e, s, out _);   // a branch's clipped stretch: the host owns it (ACROSS reads it)
                    float yE = e.YAt(s);
                    LineModel.LinesAt(e, s, lines);
                    if (lines.Count < 2) continue;
                    var p = e.PointAt(s); var tg = e.TangentAt(s); var left = new Vector2(-tg.y, tg.x);
                    for (int q = 0; q + 1 < lines.Count; q++)
                    {
                        float l0 = lines[q].lat + 0.45f, l1 = lines[q + 1].lat - 0.45f;
                        if (lines[q + 1].lat - lines[q].lat < 2.4f || l1 <= l0) continue;
                        for (float l = l0; l <= l1; l += Cell * 0.8f)
                        {
                            var w = p + left * l;
                            int i = Mathf.FloorToInt((w.x - o.x - m0) / Cell), j = Mathf.FloorToInt((w.y - o.z - m0) / Cell);
                            if (i < 0 || j < 0 || i >= N || j >= N) continue;
                            int kk = j * N + i;
                            if (zoneCut) { cutL[kk] = ei; continue; }
                            if (clipped) { if (clipL[kk] < 0) { clipL[kk] = ei; clipY[kk] = yE; } continue; }
                            if (!lane[kk]) { laneW[kk] = ei; laneY[kk] = yE; } else if (laneW[kk] != ei && laneW2[kk] < 0) { laneW2[kk] = ei; laneY2[kk] = yE; }
                            lane[kk] = true;
                        }
                    }
                }
            }
            for (int j = 0; j < N; j++)
                for (int i = 0; i < N; i++)
                {
                    int k = j * N + i;
                    var w = new Vector2(o.x + m0 + (i + 0.5f) * Cell, o.z + m0 + (j + 0.5f) * Cell);
                    if (w.x < o.x || w.y < o.z || w.x >= o.x + CityMeshes.TileSize || w.y >= o.z + CityMeshes.TileSize) continue;
                    if (cnt[k] == 0) continue;
                    if (topP[k] && lane[k])
                    {
                        // FOREIGN: paint drawn by another road's ribbon than a lane's own, on the lane's level
                        bool l1 = Mathf.Abs(top[k] - laneY[k]) < LevelM, l2 = laneW2[k] >= 0 && Mathf.Abs(top[k] - laneY2[k]) < LevelM;
                        int other = l1 && laneW[k] != topW[k] ? laneW[k] : l2 && laneW2[k] != topW[k] ? laneW2[k] : -1;
                        if (other >= 0) h.Add(CFor, w, topW[k], other);
                        else if ((l1 && laneW[k] == topW[k]) || (l2 && laneW2[k] == topW[k])) h.Add(COwn, w, topW[k], topW[k]);
                        else h.Add(COver, w, topW[k], laneW[k]);
                    }
                    else if (topP[k] && cutL[k] >= 0) h.Add(CCut, w, topW[k], cutL[k]);
                    if (topP[k] && topS[k] && clipL[k] >= 0 && clipL[k] != topW[k] && Mathf.Abs(top[k] - clipY[k]) < LevelM) h.Add(CAcross, w, topW[k], clipL[k]);
                    if (topP[k] && topW[k] >= 0 && topW[k] < GoreBase)
                    {
                        // NONOWNER: the visible paint is a road's that does not own the shared pavement here
                        var W = map.edges[topW[k]];
                        for (int q3 = 0; q3 < 3; q3++)
                        {
                            int oe = covE[k * 3 + q3];
                            if (oe < 0 || oe == topW[k] || Mathf.Abs(covY[k * 3 + q3] - top[k]) > 0.3f) continue;
                            var O = map.edges[oe];
                            if (!CityMeshes.LuOwns(O, W)) continue;
                            long pk2 = oe < topW[k] ? ((long)oe << 32) ^ (uint)topW[k] : ((long)topW[k] << 32) ^ (uint)oe;
                            if (!sameWay.TryGetValue(pk2, out bool sw)) sameWay[pk2] = sw = CityMeshes.LuSameWayAt(O, W, w);
                            if (sw) { h.Add(CNonOwner, w, topW[k], oe); break; }
                        }
                    }
                    if (topP[k] && topS[k] && bOwn[k] >= 0)
                    {
                        // SEAM: 0.8 m beyond the boundary band lies another same-way one-way road's pavement at the line's level
                        var q = w + bN[k] * 0.8f;
                        int qi = Mathf.FloorToInt((q.x - o.x - m0) / Cell), qj = Mathf.FloorToInt((q.y - o.z - m0) / Cell);
                        if (qi >= 0 && qj >= 0 && qi < N && qj < N)
                        {
                            int qk = qj * N + qi;
                            int fo = -1;
                            if (rOwn[qk] >= 0 && rOwn[qk] != bOwn[k] && Vector2.Dot(rT[qk], bT[k]) > 0.85f && Mathf.Abs(rY[qk] - top[k]) < 0.3f) fo = rOwn[qk];
                            else if (rOwn2[qk] >= 0 && rOwn2[qk] != bOwn[k] && Vector2.Dot(rT2[qk], bT[k]) > 0.85f && Mathf.Abs(rY2[qk] - top[k]) < 0.3f) fo = rOwn2[qk];
                            if (fo >= 0) h.Add(CSeam, w, bOwn[k], fo);
                        }
                    }
                    if (road[k] && cnt[k] >= 2 && !float.IsNegativeInfinity(sec[k]))
                    {
                        float d = top[k] - sec[k];
                        // a filler under a pavement: a gore quad or an untapped underlay 1 cm or more under a ribbon or a fan
                        bool underlay = d >= 0.01f && (secW[k] < 0 || (secW[k] >= GoreBase && secW[k] < FanBase)) && (topW[k] >= FanBase || (topW[k] >= 0 && topW[k] < GoreBase));
                        if (d < 0.01f) h.Add(CCop, w, topW[k], secW[k]);
                        else if (d < 0.06f) h.Add(CHid, w, topW[k], secW[k]);
                        else if (underlay && d < 2.5f) h.Add(CUnder, w, topW[k], secW[k]);
                        else if (d < 2.5f) h.Add(CLay, w, topW[k], secW[k]);
                        if (topC[k] != secC[k] && d < 0.5f) h.Add(CMat, w, topW[k], secW[k]);
                    }
                }
            return h;
        }

        struct DeckEnd { public int deck, node, road; public Vector2 p; public float rs, y; public bool drawn, roadOnDeck; }
        static List<DeckEnd> DeckEnds(CityMap map, CityMeshes.Trims trims)
        {
            var o = new List<DeckEnd>();
            var segs = new HashSet<int>();
            for (int di = 0; di < map.edges.Length; di++)
            {
                var d = map.edges[di];
                if (!d.bridge || d.a == d.b) continue;
                for (int end = 0; end < 2; end++)
                {
                    int n = end == 0 ? d.a : d.b;
                    bool deckOn = false;
                    foreach (int x in map.nodeEdges[n]) if (x != di && map.edges[x].bridge) deckOn = true;
                    if (deckOn) continue;   // the deck goes on: not its end
                    float s = end == 0 ? trims.atA[di] : d.length - trims.atB[di];
                    LineModel.Extents(d, s, out float eM, out float eP);
                    var p = d.PointAt(s); var tg = d.TangentAt(s); var left = new Vector2(-tg.y, tg.x);
                    int thA = trims.throughA[n], thB = trims.throughB[n];
                    segs.Clear(); map.EdgeSegsInRect(p - Vector2.one * 40f, p + Vector2.one * 40f, segs);
                    var cand = new HashSet<int>(); foreach (int pk in segs) cand.Add(pk >> 12);
                    bool hit = false;
                    foreach (int ri in cand)
                    {
                        if (ri == di || hit) continue;
                        var r = map.edges[ri];
                        if (r.bridge || r.tunnel || r.a == r.b) continue;
                        if ((ri == thA && di == thB) || (ri == thB && di == thA)) continue;   // its own continuation
                        // a deck's own approach (the continuing edge at the node, one road): not another road
                        if ((r.a == n || r.b == n) && map.nodeEdges[n].Count == 2) continue;
                        float r0 = trims.atA[ri] + 0.5f, r1 = r.length - trims.atB[ri] - 0.5f;
                        for (float u = -eM + 0.3f; u <= eP - 0.3f && !hit; u += 0.5f)
                        {
                            var q = p + left * u;
                            // nearest station on r
                            float best = float.MaxValue, bs = -1f;
                            for (float rs = r0; rs <= r1; rs += 1f) { float dd = (r.PointAt(rs) - q).sqrMagnitude; if (dd < best) { best = dd; bs = rs; } }
                            if (bs < 0f || best > 900f) continue;
                            var rp = r.PointAt(bs); var rt = r.TangentAt(bs); var rl = new Vector2(-rt.y, rt.x);
                            float lat = Vector2.Dot(q - rp, rl), lon = Vector2.Dot(q - rp, rt);
                            if (Mathf.Abs(lon) > 0.7f) continue;
                            LineModel.Extents(r, bs, out float rM, out float rP);
                            if (lat < rP - 0.3f && lat > -rM + 0.3f && Mathf.Abs(r.YAt(bs) - d.YAt(s)) < 1.5f) { hit = true; o.Add(new DeckEnd { deck = di, node = n, road = ri, p = q, rs = bs, y = d.YAt(s) }); }
                        }
                    }
                }
            }
            return o;
        }

        static void Raster(Vector3 a, Vector3 b, Vector3 c, float ua, float ub, float uc, int N, float m0, System.Action<int, float, float> put)
        {
            float minx = Mathf.Min(a.x, Mathf.Min(b.x, c.x)), maxx = Mathf.Max(a.x, Mathf.Max(b.x, c.x));
            float minz = Mathf.Min(a.z, Mathf.Min(b.z, c.z)), maxz = Mathf.Max(a.z, Mathf.Max(b.z, c.z));
            int i0 = Mathf.Max(0, Mathf.CeilToInt((minx - m0) / Cell - 0.5f)), i1 = Mathf.Min(N - 1, Mathf.FloorToInt((maxx - m0) / Cell - 0.5f));
            int j0 = Mathf.Max(0, Mathf.CeilToInt((minz - m0) / Cell - 0.5f)), j1 = Mathf.Min(N - 1, Mathf.FloorToInt((maxz - m0) / Cell - 0.5f));
            if (i0 > i1 || j0 > j1) return;
            float den = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
            if (Mathf.Abs(den) < 1e-9f) return;
            for (int j = j0; j <= j1; j++)
            {
                float z = m0 + (j + 0.5f) * Cell;
                for (int i = i0; i <= i1; i++)
                {
                    float x = m0 + (i + 0.5f) * Cell;
                    float l1 = ((b.z - c.z) * (x - c.x) + (c.x - b.x) * (z - c.z)) / den;
                    float l2 = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / den;
                    float l3 = 1f - l1 - l2;
                    if (l1 < -1e-4f || l2 < -1e-4f || l3 < -1e-4f) continue;
                    put(j * N + i, l1 * a.y + l2 * b.y + l3 * c.y, l1 * ua + l2 * ub + l3 * uc);
                }
            }
        }
    }
}
