using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  RAMPS 12-21, from the unmerged round ROADS 11-30 (road-survey 8944757f): ONE SHEET (the shallow forks, owner 11-27: "overlapping and conflicting road lines"; ROAD_RULES
    //  section 2, "one owner per surface").
    //
    //  The branch clip (EmitBranch / CutAgainstHost) cuts a branch at its host's edge as the tables place that edge.
    //  Where the tables and the drawn ribbons disagree - the host's chain ran out, the branch stopped counting as
    //  attached, the host is wider there than its lane extents say, two branches of one host lie over each other, a
    //  gore quad's chord runs over a ribbon's bend - two driving sheets stayed on one place (the fork check's
    //  COPLANAR and LAYERED: 464 ribbon-on-ribbon and 104 gore-on-ribbon places at the 649 shallow pairs).
    //
    //  This pass runs once at the end of a tile's build, over the driving-surface buckets, beside LaneClip and by its
    //  method (polygon subtraction in plan, the UVs carried by the triangle's own barycentrics: no texel stretches):
    //    - every ribbon span drawn on or near the tile is a BAND (its own section quad, so the cut runs on the
    //      ribbon's drawn edge exactly),
    //    - a GUEST triangle is cut away where an OWNER's band covers it and the two are one level:
    //        a branch piece under its host piece (the trims' branch table, and the pairs EmitBranch walks: branch
    //        chain x host chain) or under the arm its host carries on as through their node, within AttachDy (the
    //        clip's own "beside the host" test: a ramp that has climbed away is a ramp over a road);
    //        of two branches of one host on one side of it, leaving (or meeting) one node the same way, the outer
    //        one under the inner one; of two ribbons that share a node and are no branch and host (two arms of a
    //        junction fan side by side), the lesser under the greater;
    //        a gore quad under any ribbon, unless all of the covered part lies OsGoreUnderM or more below it (the
    //        gore's seam floor under a pavement's edge stays: it closes the crack between a chord and a mitred edge).
    //  Nothing else is touched (fans, slabs, decks' boxes, a ribbon on itself). PSX_CITY_RAMPSTRIP=1 only.
    // ======================================================================
    public static partial class CityMeshes
    {
        /// <summary>(RAMPS) the pass runs with PSX_CITY_RAMPSTRIP=1 (its own sub-switch: PSX_CITY_RAMPSTRIP_SHEET=0).</summary>
        static bool RpSheetNow => RampStripOn && RpSheetOn;
        public const int OsGoreBase = 1000000;
        public const float OsGoreUnderM = 0.01f;
        /// <summary>A gore's LAND (ground between the two pavements beyond the nose): owner = OsLandBase + its index in osLandRoads.</summary>
        public const int OsLandBase = 3000000;
        static readonly List<int[]> osLandRoads = new List<int[]>(16);
        static int osLandId = -1;
        static bool osActive;
        static readonly HashSet<int> osCutBy = new HashSet<int>();
        public static long OneSheetCurtains;
        /// <summary>What stands at a ribbon span's sides (its lips, its verge shelf: EmitSide's pieces in the driving
        /// and ground buckets): owner = OsSideBase + the edge. Guests like the ribbon itself, by the same relations.</summary>
        public const int OsSideBase = 5000000;
        static int[] osSideCount = new int[0];
        /// <summary>Totals since load: guest triangles tested, dropped whole, cut; the time.</summary>
        public static long OneSheetTested, OneSheetDropped, OneSheetCut; public static double OneSheetMs;

        struct OsRange { public Bucket bk; public int v0, v1, owner, slot; }
        struct OsBand { public Vector2 p0, p1, p2, p3; public float y0, y1, y2, y3, x0, z0, x1, z1; public int edge; }
        static readonly List<OsRange> osRanges = new List<OsRange>(256);
        static readonly List<OsBand> osBands = new List<OsBand>(512);
        static readonly Dictionary<long, List<int>> osGrid = new Dictionary<long, List<int>>();
        /// <summary>(guest edge &lt;&lt; 32 | owner edge): a branch chain's piece and its host chain's piece (this tile's EmitBranch walks).</summary>
        static readonly HashSet<long> osGuestOf = new HashSet<long>();
        /// <summary>Every branch end EmitBranch walked on this tile: its node, host, side of the host and chain pieces.</summary>
        static readonly List<(int node, int host, int side, bool leaves, float dot, int[] pieces)> osBranches = new List<(int, int, int, bool, float, int[])>(16);
        static int[] osStamp = new int[512]; static int osStampN;
        static readonly List<int> osCand = new List<int>(16);
        static readonly List<List<Vector3>> osPieces = new List<List<Vector3>>(8), osNext = new List<List<Vector3>>(8);
        static readonly List<int> osNewT = new List<int>(2048);
        static readonly Dictionary<Bucket, List<OsRange>> osByBucket = new Dictionary<Bucket, List<OsRange>>();
        const float OsCell = 8f;
        static long OsKey(int cx, int cz) => ((long)cx << 32) ^ (uint)cz;
        static long OsPair(int guest, int owner) => ((long)guest << 32) | (uint)owner;

        static void OsBegin()
        {
            osRanges.Clear(); osBands.Clear(); osGuestOf.Clear(); osBranches.Clear(); osLandRoads.Clear(); osLandId = -1;
            osActive = RpSheetNow;
            foreach (var l in osGrid.Values) l.Clear();
        }

        /// <summary>BuildGores, for every branch end of the trims' table near the tile - also the ones no gore is walked
        /// for (a refuge's or a shaped split nose's two carriageways): the branch is its host's guest, and the guest of
        /// the host's through partner at that node (a branch's first metres are square to its own line and lie over the
        /// arm the host carries on as: n6180, a slip's end over the road beyond the node).</summary>
        static void OsNodeGuests(Trims t, int branch, int host, int node)
        {
            if (!RpSheetNow) return;
            osActive = true;
            osGuestOf.Add(OsPair(branch, host));
            int other = t.throughA[node] == host ? t.throughB[node] : t.throughB[node] == host ? t.throughA[node] : -1;
            if (other >= 0 && other != branch) osGuestOf.Add(OsPair(branch, other));
        }

        /// <summary>EmitBranch, as it starts: this branch chain's pieces are guests of the host chain's pieces - whether
        /// or not the walk then finds the branch attached (a branch the clip does not reach is the one that overlaps).</summary>
        static void OsGuests(Chain host, Chain br)
        {
            if (!RpSheetNow) return;
            osActive = true;
            foreach (var h in host.edges) foreach (var b in br.edges) if (b != h) osGuestOf.Add(OsPair(b.index, h.index));
        }

        /// <summary>EmitBranch, once the side is known: the record two branches of one host are ordered by.</summary>
        static void OsBranch(CityMap map, Chain host, Chain br, CityMap.Edge L, CityMap.Edge M, int node, int side)
        {
            if (!RpSheetNow || side == 0) return;
            var pcs = new int[br.edges.Count];
            for (int i = 0; i < pcs.Length; i++) pcs[i] = br.edges[i].index;
            osBranches.Add((node, M.index, side, L.a == node, Vector2.Dot(OutDir(L, node), OutDir(M, node)), pcs));
        }

        /// <summary>A drawn ribbon span: its band (every span of an edge near the tile) and, where this tile drew
        /// it, its vertices in its bucket.</summary>
        static void OsRibbon(Bucket bk, int slot, int v0, int v1, CityMap.Edge e, in Section A, in Section B, bool mine)
        {
            if (!RpSheetNow || !osActive) return;
            if (mine && v1 > v0) osRanges.Add(new OsRange { bk = bk, v0 = v0, v1 = v1, owner = e.index, slot = slot });
            Vector2 a = new Vector2(A.L.x, A.L.z), b = new Vector2(B.L.x, B.L.z), c = new Vector2(B.R.x, B.R.z), d = new Vector2(A.R.x, A.R.z);
            float area = (b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y) + (c.x - a.x) * (d.y - a.y) - (d.x - a.x) * (c.y - a.y);
            if (Mathf.Abs(area) < 0.02f) return;   // collapsed: no surface of its own
            var q = new OsBand { p0 = a, p1 = b, p2 = c, p3 = d, y0 = A.L.y, y1 = B.L.y, y2 = B.R.y, y3 = A.R.y, edge = e.index };
            if (area < 0f) { q.p1 = d; q.p3 = b; q.y1 = A.R.y; q.y3 = B.L.y; }   // anticlockwise in plan
            q.x0 = Mathf.Min(Mathf.Min(a.x, b.x), Mathf.Min(c.x, d.x)); q.x1 = Mathf.Max(Mathf.Max(a.x, b.x), Mathf.Max(c.x, d.x));
            q.z0 = Mathf.Min(Mathf.Min(a.y, b.y), Mathf.Min(c.y, d.y)); q.z1 = Mathf.Max(Mathf.Max(a.y, b.y), Mathf.Max(c.y, d.y));
            int idx = osBands.Count; osBands.Add(q);
            for (int cx = Mathf.FloorToInt(q.x0 / OsCell); cx <= Mathf.FloorToInt(q.x1 / OsCell); cx++)
                for (int cz = Mathf.FloorToInt(q.z0 / OsCell); cz <= Mathf.FloorToInt(q.z1 / OsCell); cz++)
                {
                    long k = OsKey(cx, cz);
                    if (!osGrid.TryGetValue(k, out var l)) osGrid[k] = l = new List<int>(8);
                    l.Add(idx);
                }
            if (osStamp.Length < osBands.Count) System.Array.Resize(ref osStamp, osBands.Count * 2);
        }

        /// <summary>A gore quad (or any piece of a gore) this tile drew: vertices v0..v1 of its bucket.</summary>
        static void OsGore(Bucket bk, int slot, int v0, int v1, int hostEdge)
        {
            if (!RpSheetNow || v1 <= v0) return;
            osActive = true;
            osRanges.Add(new OsRange { bk = bk, v0 = v0, v1 = v1, owner = OsGoreBase + hostEdge, slot = slot });
        }

        /// <summary>EmitBranch, as it starts: the two roads this branch's gore lies between (its land reaches a seam's
        /// width under their edges and stays there; under any OTHER ribbon it is cut away).</summary>
        static void OsLandOf(Chain host, Chain br)
        {
            osLandId = -1;
            if (!RpSheetNow) return;
            var own = new int[host.edges.Count + br.edges.Count];
            for (int i = 0; i < host.edges.Count; i++) own[i] = host.edges[i].index;
            for (int i = 0; i < br.edges.Count; i++) own[host.edges.Count + i] = br.edges[i].index;
            osLandId = osLandRoads.Count; osLandRoads.Add(own);
        }

        /// <summary>A piece of a gore's land this tile drew: vertices v0..v1 of the ground bucket.</summary>
        static void OsLand(Bucket bk, int v0, int v1)
        {
            if (!RpSheetNow || v1 <= v0 || osLandId < 0) return;
            osRanges.Add(new OsRange { bk = bk, v0 = v0, v1 = v1, owner = OsLandBase + osLandId, slot = -1 });
        }

        static bool OsSideSlot(int s) => s == (int)Slot.Ground || s == (int)Slot.Pavement || RoadSlot(s, out _, out _);

        /// <summary>Before a span's sides are laid: where each bucket stands.</summary>
        static void OsSideBegin()
        {
            if (!osActive) return;
            if (osSideCount.Length != buckets.Length) osSideCount = new int[buckets.Length];
            for (int s = 0; s < buckets.Length; s++) osSideCount[s] = buckets[s] != null ? buckets[s].Count : 0;
        }

        /// <summary>After them: what they laid in the driving and ground buckets is the edge's, for ONE SHEET (a branch's
        /// lips and verge shelf stood on inside its host's pavement once its own sheet was cut away from under them).</summary>
        static void OsSideEnd(CityMap.Edge e)
        {
            if (!osActive) return;
            for (int s = 0; s < buckets.Length && s < osSideCount.Length; s++)
            {
                var bk = buckets[s];
                if (bk == null || bk.Count <= osSideCount[s] || !OsSideSlot(s)) continue;
                osRanges.Add(new OsRange { bk = bk, v0 = osSideCount[s], v1 = bk.Count, owner = OsSideBase + e.index, slot = -1 });
            }
        }

        static Vector2 OsCorner(in OsBand q, int i) => i == 0 ? q.p0 : i == 1 ? q.p1 : i == 2 ? q.p2 : q.p3;

        /// <summary>The band's height over a plan point inside it (its two triangles' planes).</summary>
        static float OsBandY(in OsBand q, Vector2 p)
        {
            float Bary(Vector2 a, Vector2 b, Vector2 c, float ya, float yb, float yc, out bool inside)
            {
                float den = (b.y - c.y) * (a.x - c.x) + (c.x - b.x) * (a.y - c.y);
                if (Mathf.Abs(den) < 1e-9f) { inside = false; return ya; }
                float w0 = ((b.y - c.y) * (p.x - c.x) + (c.x - b.x) * (p.y - c.y)) / den;
                float w1 = ((c.y - a.y) * (p.x - c.x) + (a.x - c.x) * (p.y - c.y)) / den;
                float w2 = 1f - w0 - w1;
                inside = w0 >= -0.02f && w1 >= -0.02f && w2 >= -0.02f;
                return w0 * ya + w1 * yb + w2 * yc;
            }
            float y = Bary(q.p0, q.p1, q.p2, q.y0, q.y1, q.y2, out bool in0);
            if (in0) return y;
            float y2 = Bary(q.p0, q.p2, q.p3, q.y0, q.y2, q.y3, out bool in1);
            return in1 ? y2 : 0.5f * (y + y2);
        }

        static bool OsInBand(in OsBand q, Vector2 p)
        {
            for (int j = 0; j < 4; j++)
            {
                var u = OsCorner(q, j); var w = OsCorner(q, (j + 1) & 3);
                if ((w.x - u.x) * (p.y - u.y) - (w.y - u.y) * (p.x - u.x) < 0f) return false;
            }
            return true;
        }

        static void OneSheet(CityMap map, Trims trims, TileMeshes tm)
        {
            if (!RpSheetNow || !osActive || osRanges.Count == 0 || osBands.Count == 0) return;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            // two branches of one host, on one side of it, at one node, the same way: the outer one is the inner one's guest
            for (int i = 0; i < osBranches.Count; i++)
                for (int j = 0; j < osBranches.Count; j++)
                {
                    if (i == j) continue;
                    var bi = osBranches[i]; var bj = osBranches[j];
                    if (bi.node != bj.node || bi.host != bj.host || bi.side != bj.side || bi.leaves != bj.leaves) continue;
                    if (!(bi.dot > bj.dot || (bi.dot == bj.dot && i < j))) continue;   // i is the inner one (nearer the host's line)
                    foreach (int g in bj.pieces) foreach (int o in bi.pieces) if (g != o && !osGuestOf.Contains(OsPair(o, g))) osGuestOf.Add(OsPair(g, o));
                }
            osByBucket.Clear();
            foreach (var r in osRanges)
            {
                if (!osByBucket.TryGetValue(r.bk, out var l)) osByBucket[r.bk] = l = new List<OsRange>(32);
                l.Add(r);
            }
            osAdded.Clear(); osCutBy.Clear();
            foreach (var kv in osByBucket) OsClipBucket(map, kv.Key, kv.Value, tm);
            OsChevrons(map, tm);
            OneSheetMs += clock.Elapsed.TotalMilliseconds;
        }

        static int[] osOwner = new int[4096];
        /// <summary>(RAMPS) The seam weld splits a ribbon's triangle at its neighbour's vertices before this pass, and the vertices it
        /// adds lie in no recorded range: such a triangle kept its paint uncut (a chevron stopped at the first weld). A vertex
        /// with no owner takes the one of the triangle it was split from.</summary>
        static void OsSpread(List<int> tl, int nV)
        {
            for (int pass = 0; pass < 2; pass++)
                for (int k = 0; k + 2 < tl.Count; k += 3)
                {
                    int i0 = tl[k], i1 = tl[k + 1], i2 = tl[k + 2]; if (i0 >= nV || i1 >= nV || i2 >= nV) continue;
                    int o = Mathf.Max(osOwner[i0], Mathf.Max(osOwner[i1], osOwner[i2])); if (o < 0) continue;
                    if (osOwner[i0] < 0) osOwner[i0] = o; if (osOwner[i1] < 0) osOwner[i1] = o; if (osOwner[i2] < 0) osOwner[i2] = o;
                }
        }
        /// <summary>Ribbon pieces ONE SHEET laid anew this tile (bucket, first vertex, count, the ribbon's edge).</summary>
        static readonly List<(Bucket bk, int v0, int n, int owner)> osAdded = new List<(Bucket, int, int, int)>(64);
        static readonly List<(Vector2[] q, float x0, float z0, float x1, float z1, HashSet<int> on)> osChev = new List<(Vector2[], float, float, float, float, HashSet<int>)>(32);
        static readonly List<List<Vector3>> osWhite = new List<List<Vector3>>(8);
        public static int OsChevronCuts;

        /// <summary>
        /// (roads 12-01) THE CHEVRONS, ONE FRAME FOR A BAR. Every bar of a judged zone's gore is one world polygon
        /// (ForkChevrons); the fill is cut by it as it is laid (ForkFill), and here the host's and the branch's ribbon
        /// triangles are cut by the same polygon in plan: the part inside takes the white texels of its own ribbon.
        /// </summary>
        static void OsChevrons(CityMap map, TileMeshes tm)
        {
            osChev.Clear();
            var o = new Vector2(tm.origin.x, tm.origin.z);
            foreach (var rc in rpChev.Values)
            {
                foreach (var wq in rc.polys)
                {
                    float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
                    foreach (var p in wq) { x0 = Mathf.Min(x0, p.x - o.x); x1 = Mathf.Max(x1, p.x - o.x); z0 = Mathf.Min(z0, p.y - o.y); z1 = Mathf.Max(z1, p.y - o.y); }
                    if (x1 < -2f || z1 < -2f || x0 > TileSize + 2f || z0 > TileSize + 2f) continue;
                    var q = new Vector2[wq.Length];
                    for (int i = 0; i < wq.Length; i++) q[i] = wq[i] - o;
                    float area = 0f;
                    for (int i = 0; i < q.Length; i++) { var u = q[i]; var v = q[(i + 1) % q.Length]; area += u.x * v.y - v.x * u.y; }
                    if (area < 0f) System.Array.Reverse(q);   // anticlockwise: HalfPlane's inside is the left
                    osChev.Add((q, x0, z0, x1, z1, rc.on));
                }
            }
            if (osChev.Count == 0) return;
            foreach (var kv in osByBucket)
            {
                var bk = kv.Key; var ranges = kv.Value;
                int nV = bk.v.Count;
                if (osOwner.Length < nV) osOwner = new int[Mathf.NextPowerOfTwo(nV)];
                for (int i = 0; i < nV; i++) osOwner[i] = -1;
                int bkSlot = -1;
                foreach (var r in ranges) { if (r.slot >= 0 && bkSlot < 0) bkSlot = r.slot; if (r.owner >= 0 && r.owner < OsGoreBase) for (int i = r.v0; i < r.v1 && i < nV; i++) osOwner[i] = r.owner; }
                foreach (var ad in osAdded) if (ad.bk == bk) for (int i = ad.v0; i < ad.v0 + ad.n && i < nV; i++) osOwner[i] = ad.owner;
                var tl = bk.t;
                OsSpread(tl, nV);
                osNewT.Clear();
                bool changed = false;
                int nT = tl.Count;
                int wOwner = -1; float wU = 0f;
                for (int k = 0; k + 2 < nT; k += 3)
                {
                    int i0 = tl[k], i1 = tl[k + 1], i2 = tl[k + 2];
                    int own = i0 < nV ? osOwner[i0] : -1;
                    if (own < 0) { osNewT.Add(i0); osNewT.Add(i1); osNewT.Add(i2); continue; }
                    Vector3 a = bk.v[i0], b = bk.v[i1], c = bk.v[i2];
                    float x0 = Mathf.Min(a.x, Mathf.Min(b.x, c.x)), x1 = Mathf.Max(a.x, Mathf.Max(b.x, c.x));
                    float z0 = Mathf.Min(a.z, Mathf.Min(b.z, c.z)), z1 = Mathf.Max(a.z, Mathf.Max(b.z, c.z));
                    float den = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                    osPieces.Clear(); osWhite.Clear();
                    if (Mathf.Abs(den) > 1e-7f)
                        foreach (var ch in osChev)
                        {
                            if (ch.x1 < x0 || ch.x0 > x1 || ch.z1 < z0 || ch.z0 > z1 || !ch.on.Contains(own)) continue;
                            if (osPieces.Count == 0 && osWhite.Count == 0) osPieces.Add(new List<Vector3>(3) { a, b, c });
                            osNext.Clear();
                            foreach (var pc in osPieces)
                            {
                                var inside = pc;
                                for (int j = 0; j < ch.q.Length && inside.Count >= 3; j++) inside = HalfPlane(inside, ch.q[j], ch.q[(j + 1) % ch.q.Length], true);
                                if (inside.Count < 3 || LcArea(inside) < 1e-4f) { osNext.Add(pc); continue; }
                                osWhite.Add(inside);
                                var rest = pc;
                                for (int j = 0; j < ch.q.Length && rest.Count >= 3; j++)
                                {
                                    var outPart = HalfPlane(rest, ch.q[j], ch.q[(j + 1) % ch.q.Length], false);
                                    if (outPart.Count >= 3 && LcArea(outPart) > 1e-4f) osNext.Add(outPart);
                                    rest = HalfPlane(rest, ch.q[j], ch.q[(j + 1) % ch.q.Length], true);
                                }
                            }
                            osPieces.Clear(); osPieces.AddRange(osNext);
                        }
                    if (osWhite.Count == 0) { osNewT.Add(i0); osNewT.Add(i1); osNewT.Add(i2); continue; }
                    changed = true; OsChevronCuts++;
                    if (own != wOwner)
                    {
                        var lay = LineModel.LayoutOf(map.edges[own]); var tex = lay.tex ?? lay;
                        int jw = LineOfKind(tex, LineModel.KEdgeM); if (jw < 0) jw = 0;
                        wU = (tex.x0[jw] + tex.x1[jw] + 1f) * 0.5f / tex.texW; wOwner = own;
                    }
                    Vector2 ua = bk.uv[i0], ub = bk.uv[i1], uc = bk.uv[i2];
                    float area0 = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z);
                    for (int pass = 0; pass < 2; pass++)
                        foreach (var pc in pass == 0 ? osPieces : osWhite)
                        {
                            int baseV = bk.v.Count;
                            foreach (var v in pc)
                            {
                                float w0 = ((b.z - c.z) * (v.x - c.x) + (c.x - b.x) * (v.z - c.z)) / den;
                                float w1 = ((c.z - a.z) * (v.x - c.x) + (a.x - c.x) * (v.z - c.z)) / den;
                                var uvp = ua * w0 + ub * w1 + uc * (1f - w0 - w1);
                                if (pass == 1) uvp.x = wU;
                                bk.v.Add(v); bk.uv.Add(uvp);
                                if (bk.col != null) bk.col.Add(bk.col[i0]);
                                if (bk.fac != null) bk.fac.Add(bk.fac[i0]);
                            }
                            float areaP = 0f;
                            for (int m2 = 0; m2 < pc.Count; m2++) { var u = pc[m2]; var w = pc[(m2 + 1) % pc.Count]; areaP += u.x * w.z - w.x * u.z; }
                            bool flip = (areaP > 0f) != (area0 > 0f);
                            for (int m2 = 1; m2 + 1 < pc.Count; m2++)
                            {
                                osNewT.Add(baseV);
                                if (flip) { osNewT.Add(baseV + m2 + 1); osNewT.Add(baseV + m2); }
                                else { osNewT.Add(baseV + m2); osNewT.Add(baseV + m2 + 1); }
                            }
                        }
                }
                if (changed) { tl.Clear(); tl.AddRange(osNewT); }
            }
        }

        /// <summary>Two ribbons that share a node and are no branch and host (two arms of a junction fan leaving it side
        /// by side: n470's two ramps, 15 m trims and then 30 m of one over the other, only squeezed at a section or two):
        /// the lesser is the greater's guest - a link under a road, then the lower class, the fewer lanes, the narrower.</summary>
        static bool OsLesser(CityMap map, int g, int o)
        {
            var eg = map.edges[g]; var eo = map.edges[o];
            if (eg.a != eo.a && eg.a != eo.b && eg.b != eo.a && eg.b != eo.b) return false;
            int nShared = (eg.a == eo.a || eg.a == eo.b) ? eg.a : eg.b;
            if (!RampStripOn) return false;   // (roads 12-01) the judged nodes only
            // a divided road's two carriageways (opposite senses, side by side from the node): not this rule's. A link that
            // ARRIVES where a road LEAVES lies on the far side of the node from it: that pair is this rule's (the link's last
            // metres over the road beyond the node)
            if (RpOpposed(eg, eo, nShared) && Vector2.Dot(OutDir(eg, nShared), OutDir(eo, nShared)) > 0f) return false;
            if (eg.link != eo.link) return eg.link;
            if (eg.cls != eo.cls) return eg.cls < eo.cls;
            if (eg.lanes != eo.lanes) return eg.lanes < eo.lanes;
            if (Mathf.Abs(eg.width - eo.width) > 0.05f) return eg.width < eo.width;
            return g > o;
        }

        static void OsClipBucket(CityMap map, Bucket bk, List<OsRange> ranges, TileMeshes tm)
        {
            int nV = bk.v.Count;
            if (osOwner.Length < nV) osOwner = new int[Mathf.NextPowerOfTwo(nV)];
            for (int i = 0; i < nV; i++) osOwner[i] = -1;
            foreach (var r in ranges) for (int i = r.v0; i < r.v1 && i < nV; i++) osOwner[i] = r.owner;
            var tl = bk.t;
            OsSpread(tl, nV);
            int bkSlot = -1;
            foreach (var r in ranges) if (r.slot >= 0) { bkSlot = r.slot; break; }
            osNewT.Clear();
            bool changed = false;
            int nT = tl.Count;
            for (int k = 0; k + 2 < nT; k += 3)
            {
                int i0 = tl[k], i1 = tl[k + 1], i2 = tl[k + 2];
                int guest = i0 < nV ? osOwner[i0] : -1;
                if (guest < 0) { osNewT.Add(i0); osNewT.Add(i1); osNewT.Add(i2); continue; }
                Vector3 a = bk.v[i0], b = bk.v[i1], c = bk.v[i2];
                float x0 = Mathf.Min(a.x, Mathf.Min(b.x, c.x)), x1 = Mathf.Max(a.x, Mathf.Max(b.x, c.x));
                float z0 = Mathf.Min(a.z, Mathf.Min(b.z, c.z)), z1 = Mathf.Max(a.z, Mathf.Max(b.z, c.z));
                bool side = guest >= OsSideBase;
                int ge = side ? guest - OsSideBase : guest;   // a side piece answers as its edge
                bool gore = !side && guest >= OsGoreBase;
                bool land = !side && guest >= OsLandBase;
                int[] landOwn = land ? osLandRoads[guest - OsLandBase] : null;
                osCand.Clear(); osStampN++;
                for (int cx = Mathf.FloorToInt(x0 / OsCell); cx <= Mathf.FloorToInt(x1 / OsCell); cx++)
                    for (int cz = Mathf.FloorToInt(z0 / OsCell); cz <= Mathf.FloorToInt(z1 / OsCell); cz++)
                    {
                        if (!osGrid.TryGetValue(OsKey(cx, cz), out var l)) continue;
                        foreach (int bi in l)
                        {
                            if (osStamp[bi] == osStampN) continue;
                            osStamp[bi] = osStampN;
                            var q = osBands[bi];
                            if (q.x1 < x0 || q.x0 > x1 || q.z1 < z0 || q.z0 > z1) continue;
                            if (land) { if (System.Array.IndexOf(landOwn, q.edge) >= 0) continue; }   // its own two roads: the seam stays
                            else if (!gore)
                            {
                                if (q.edge == ge) continue;
                                bool rel = osGuestOf.Contains(OsPair(ge, q.edge)), rev = osGuestOf.Contains(OsPair(q.edge, ge));
                                if (rel && rev) continue;                                   // each the other's guest: neither
                                if (rev) continue;                                          // the band is this one's guest
                                if (!rel && !OsLesser(map, ge, q.edge)) continue;        // no branch between them: arms of one node
                            }
                            osCand.Add(bi);
                        }
                    }
                if (osCand.Count == 0) { osNewT.Add(i0); osNewT.Add(i1); osNewT.Add(i2); continue; }
                float den = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                if (Mathf.Abs(den) < 1e-7f)
                {
                    // a sliver or a WALL (a span's curtain, a lip, a verge's face): it goes with the sheet it hangs from
                    // where an owner's band covers its middle on one level; a filler has none
                    bool gone = false;
                    if (!gore && !land)
                    {
                        var mw = (a + b + c) / 3f; var mp = new Vector2(mw.x, mw.z);
                        foreach (int bi in osCand)
                        {
                            var q = osBands[bi];
                            if (OsInBand(q, mp) && Mathf.Abs(OsBandY(q, mp) - mw.y) <= AttachDy) { gone = true; break; }
                        }
                    }
                    if (gone) { changed = true; OneSheetDropped++; continue; }
                    osNewT.Add(i0); osNewT.Add(i1); osNewT.Add(i2); continue;
                }
                OneSheetTested++;
                osPieces.Clear(); osPieces.Add(new List<Vector3>(3) { a, b, c });
                bool cut = false;
                foreach (int bi in osCand)
                {
                    var q = osBands[bi];
                    osNext.Clear();
                    foreach (var pc in osPieces)
                    {
                        var inside = pc;
                        for (int j = 0; j < 4 && inside.Count >= 3; j++) inside = HalfPlane(inside, OsCorner(q, j), OsCorner(q, (j + 1) & 3), true);
                        if (inside.Count < 3 || LcArea(inside) < 1e-4f) { osNext.Add(pc); continue; }
                        // one level? at the covered part's middle
                        Vector3 m = Vector3.zero; foreach (var v in inside) m += v; m /= inside.Count;
                        float yb = OsBandY(q, new Vector2(m.x, m.z));
                        bool one;
                        if (land)
                        {
                            // ground on (or under) another road's pavement: cut wherever the two are one level
                            one = false;
                            foreach (var v in inside) if (Mathf.Abs(OsBandY(q, new Vector2(v.x, v.z)) - v.y) < AttachDy) { one = true; break; }
                        }
                        else if (gore)
                        {
                            // a filler: cut where ANY of the covered part comes within OsGoreUnderM of the ribbon's surface
                            // (or stands on it); a seam floor that stays that far under it all the way is left
                            float minGap = float.MaxValue;
                            foreach (var v in inside) minGap = Mathf.Min(minGap, OsBandY(q, new Vector2(v.x, v.z)) - v.y);
                            one = minGap < OsGoreUnderM && minGap > -AttachDy;
                        }
                        else one = Mathf.Abs(m.y - yb) <= AttachDy;
                        if (!one) { osNext.Add(pc); continue; }
                        cut = true; osCutBy.Add(q.edge);
                        var rest = pc;
                        for (int j = 0; j < 4 && rest.Count >= 3; j++)
                        {
                            var outPart = HalfPlane(rest, OsCorner(q, j), OsCorner(q, (j + 1) & 3), false);
                            if (outPart.Count >= 3 && LcArea(outPart) > 1e-4f) osNext.Add(outPart);
                            rest = HalfPlane(rest, OsCorner(q, j), OsCorner(q, (j + 1) & 3), true);
                        }
                    }
                    osPieces.Clear(); osPieces.AddRange(osNext);
                    if (osPieces.Count == 0) break;
                }
                if (!cut) { osNewT.Add(i0); osNewT.Add(i1); osNewT.Add(i2); continue; }
                changed = true;
                if (osPieces.Count == 0) { OneSheetDropped++; continue; }
                OneSheetCut++;
                Vector2 ua = bk.uv[i0], ub = bk.uv[i1], uc = bk.uv[i2];
                float area0 = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z);
                foreach (var pc in osPieces)
                {
                    int baseV = bk.v.Count;
                    foreach (var v in pc)
                    {
                        float w0 = ((b.z - c.z) * (v.x - c.x) + (c.x - b.x) * (v.z - c.z)) / den;
                        float w1 = ((c.z - a.z) * (v.x - c.x) + (a.x - c.x) * (v.z - c.z)) / den;
                        float w2 = 1f - w0 - w1;
                        bk.v.Add(v);
                        bk.uv.Add(ua * w0 + ub * w1 + uc * w2);
                        if (bk.col != null) bk.col.Add(bk.col[i0]);
                        if (bk.fac != null) bk.fac.Add(bk.fac[i0]);
                    }
                    // the pieces keep the triangle's own winding (HalfPlane keeps the polygon's order)
                    float areaP = 0f;
                    for (int m2 = 0; m2 < pc.Count; m2++) { var u = pc[m2]; var w = pc[(m2 + 1) % pc.Count]; areaP += u.x * w.z - w.x * u.z; }
                    bool flip = (areaP > 0f) != (area0 > 0f);
                    for (int m2 = 1; m2 + 1 < pc.Count; m2++)
                    {
                        osNewT.Add(baseV);
                        if (flip) { osNewT.Add(baseV + m2 + 1); osNewT.Add(baseV + m2); }
                        else { osNewT.Add(baseV + m2); osNewT.Add(baseV + m2 + 1); }
                    }
                    if (!land && !side && !gore) osAdded.Add((bk, baseV, pc.Count, guest));
                }
            }
            // (roads 12-01) THE CUT GUEST'S CURTAINS. Under every section line a ribbon hangs a curtain 3 cm deep, drawn
            // both ways, in a later pass (no range of ONE SHEET's). Where a guest's sheet was cut away from over its host
            // and stood 3 to 7 cm proud of it, its curtains were left standing across the host's lane: thin risers seen
            // from both sides (the island gate's SEETHRU at the gores). A curtain no range owns, standing out of the
            // surface of a ribbon that cut a guest here, goes with the sheet it hung from.
            if (osCutBy.Count > 0)
            {
                int w = 0; bool dropped = false;
                for (int k = 0; k + 2 < osNewT.Count; k += 3)
                {
                    int i0 = osNewT[k], i1 = osNewT[k + 1], i2 = osNewT[k + 2];
                    bool drop = false;
                    if (i0 < nV && i1 < nV && i2 < nV && osOwner[i0] < 0)
                    {
                        Vector3 a = bk.v[i0], b = bk.v[i1], c = bk.v[i2];
                        float den = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                        if (Mathf.Abs(den) < 1e-7f)
                        {
                            var m = (a + b + c) / 3f; float top = Mathf.Max(a.y, Mathf.Max(b.y, c.y));
                            var mp = new Vector2(m.x, m.z);
                            if (osGrid.TryGetValue(OsKey(Mathf.FloorToInt(m.x / OsCell), Mathf.FloorToInt(m.z / OsCell)), out var l))
                                foreach (int bi in l)
                                {
                                    var q = osBands[bi];
                                    if (!osCutBy.Contains(q.edge) || !OsInBand(q, mp)) continue;
                                    float over = top - OsBandY(q, mp);
                                    if (over > 0.004f && over < AttachDy) { drop = true; break; }
                                }
                        }
                    }
                    if (drop) { dropped = true; OneSheetCurtains++; continue; }
                    osNewT[w++] = i0; osNewT[w++] = i1; osNewT[w++] = i2;
                }
                if (dropped) { osNewT.RemoveRange(w, osNewT.Count - w); changed = true; }
            }
            if (changed) { tl.Clear(); tl.AddRange(osNewT); }
        }
    }
}
