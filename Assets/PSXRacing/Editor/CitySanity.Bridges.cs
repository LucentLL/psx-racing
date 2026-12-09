using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Unity.Collections;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// CITY SANITY, BRIDGES (round C, 12-08; the owner on PC108's Uptown Loop: "seeing through gaps in
    /// bridges while driving under them"). AS BUILT - the meshes the tile builder draws (CityMeshes.Build),
    /// read triangle by triangle with the renderer's own rule (a face is seen from its front only):
    ///
    ///   S1 - bridge stretches SEEN THROUGH. For every stretch of road on structure (a RUN: an edge's arc the
    ///        solve stood on a deck) a cross-section is taken every metre from the DRAWN deck (rays down find
    ///        its surface and its two drawn edges; nothing is read from the builder's own section list), and
    ///        from it PROBES are placed where a bridge is solid whatever rule drew it:
    ///          edge   2 cm inside each drawn edge, through the slab's thickness (as drawn: the soffit found
    ///                 from below; every centimetre over its lower third, where a low eye looks in under the
    ///                 parapet's outer face);
    ///          rail   inside the parapet, where one stands on that edge (found from above);
    ///          under  0.25 m under the drawn surface, every metre across (inside the slab);
    ///          below  the line under each edge down past the girders (no probe: these rays only ask what the
    ///                 first thing they meet is);
    ///          fill   under the approach's surface for 10 m past each end of the run on the ground (inside
    ///                 the fill an abutment and its wing walls hold).
    ///        EYES stand where a player's are: on every road within 130 m of the run (the roads below, beside
    ///        and beyond it; every 20 m; the driver's eye 1.15 m and the chase camera 2.3 m over the drawn
    ///        surface; a one-way road looks ahead only), and BESIDE the bridge (25 and 60 m out from each side,
    ///        1.6 m over whatever is drawn there). A sight line from an eye to a probe is SEEN THROUGH when
    ///          (a) nothing drawn faces the eye before the probe (the eye looks INTO the solid), or
    ///          (b) the first face it meets at the bridge is a BACK face (the renderer culls it) and the line
    ///              then runs on more than 3 m before a face that faces the eye, or meets none: the eye
    ///              looks through the piece at what lies behind - the sky, the far rail, a building. (A back
    ///              face with a drawn face a hand behind it - a one-sided face standing in the ground - hides
    ///              nothing: (a) is then judged on the first face that faces the eye.) Only the back of the
    ///              road on top, of a barrier or of the structure counts; a one-sided concrete closing face or
    ///              a ground sheet met from behind is tallied apart.
    ///        Cases = stretches of one side of one run (sections no more than 2 m apart), each with its
    ///        length, the widest opening at the worst eye (metres, and pixels at 3832 x 2054: 0.52 mrad a
    ///        pixel, the chase camera's 56 deg vertical field) and its kind. A case needs two sight lines.
    ///        INDEPENDENT OF THE FIX: the probes come from the drawn surface and the solve's run ends (data the
    ///        fix does not change); what closes a sight line is any drawn triangle, whichever rule laid it.
    ///   S2 - road surface under drawn ground: m2 of ROAD RIBBON with the ground mesh's top 3 cm to 3 m over it
    ///        (0.25 m raster of each tile built here); junction fans and lots (one slot) are counted apart.
    ///   S3 - road showing through a verge: m2 of driving surface on top in a strip under 1 m wide with ground
    ///        on top on both sides of it at its own level (a sliver no pavement is).
    ///   S2 and S3 are measured on the tiles this part builds: every tile within reach of a structure (the
    ///   freeway and creek corridors), not the whole city.
    ///
    ///   -executeMethod PSXRacing.EditorTools.CitySanity.Run   with PSX_SANITY_ONLY=Bridges
    ///   PSX_SANITY_BR_NEAR  = "x,z,r"   only runs with a point within r of (x, z)
    ///   PSX_SANITY_BR_PART  = "k/n"     the k-th of n parts of the city's chunks (0-based; "k-m/n": parts k to m; the CSVs take _pK)
    ///   PSX_SANITY_BR_DUMP  = "x,z,r,y0" the drawn triangles within r of (x, z) above y0, to city_sanity_bridges_dump.tsv
    ///   PSX_SANITY_BR_GROUND = 0        skip S2 / S3
    ///   PSX_SANITY_BR_TAG   = suffix of the CSVs (after _pK)
    /// Writes city_sanity_bridges*.csv (S1 cases), city_sanity_bridges_ground*.csv (S2 / S3 by tile) and
    /// city_sanity_bridges_cost*.csv (triangles of each tile built: the cost A/B).
    /// </summary>
    public static partial class CitySanity
    {
        static readonly CultureInfo BsI = CultureInfo.InvariantCulture;

        const float BsAlongM = 1f;          // a cross-section every metre of a run
        const float BsChunkM = 150f;        // a run is taken in chunks this long
        const float BsEyeEveryM = 20f;      // an eye station every 20 m of a road
        const float BsEyeReachM = 130f;     // roads within this of the chunk (plan)
        const float BsSeeMaxM = 115f, BsSeeMinM = 4f;
        static readonly float[] BsEyeHeights = { 1.15f, 2.3f };
        const float BsPastM = 25f;          // a sight line runs on this far past its probe
        const float BsMradPerPx = 0.52f;   // the chase camera: 56 deg up and down over 2054 px
        const int BsTileCap = 80;
        const int BsEyesCross = 160, BsEyesBeside = 48;
        const int BsBatch = 400000;

        // kinds (bits)
        const int BkEdge = 1, BkRail = 2, BkUnder = 4, BkFill = 8, BkBackRoad = 16, BkBackBarrier = 32, BkBackStructure = 64, BkBackOther = 128;
        static string BsKinds(int k)
        {
            var sb = new StringBuilder();
            void A(int bit, string s) { if ((k & bit) != 0) { if (sb.Length > 0) sb.Append('+'); sb.Append(s); } }
            A(BkEdge, "slab edge open"); A(BkRail, "parapet open"); A(BkUnder, "no soffit under the deck"); A(BkFill, "under the approach");
            A(BkBackRoad, "through the deck (the road on top, from below)"); A(BkBackBarrier, "through a parapet or wall (its back)");
            A(BkBackStructure, "through a girder or pier (its back)"); A(BkBackOther, "through another piece (its back)");
            return sb.ToString();
        }

        sealed class BsRun
        {
            public int id; public CityMap.Edge e; public float s0, s1;
            public bool fillA, fillB;          // that end meets the ground (no deck carries on)
            public CityMap.Edge apA, apB;      // the road past a node end
        }

        sealed class BsSec
        {
            public BsRun run; public float s; public int index;   // index: metres from the run's start (approach: negative / past the end)
            public bool approach; public int end;                  // approach section past end 0 / 1
            public Vector3 c;                                      // a point of the drawn surface near the middle
        }

        struct BsTarget { public Vector3 p; public byte type; public int sec; public sbyte col; public float w; }
        // type: 0 edge, 1 rail, 2 below (no probe), 3 under, 4 fill.  col: -1 / +1 the edge columns, 0 across, 2 the approach.  w: metres this sample stands for
        struct BsEye { public Vector3 p; public int edge; public Vector2 fwd; public bool oneway; public byte kind; }
        struct BsRay { public int eye, target; public float dT; }

        sealed class BsTile { public CityMeshes.TileMeshes tm; public GameObject go; public int stamp; public List<EntityId> ids = new List<EntityId>(); }
        sealed class BsMesh { public Vector3[] v; public int[] t; public byte kind; public Vector3 origin; public int drivingFrom = int.MaxValue, drivingTo = -1; public int[] subStart; public bool[] subDriving; }
        const byte BmRoads = 0, BmBarriers = 1, BmStructure = 2, BmGround = 3, BmOther = 4, BmConcrete = 5;
        static readonly Dictionary<long, BsTile> bsTiles = new Dictionary<long, BsTile>();
        static readonly Dictionary<EntityId, BsMesh> bsMeshes = new Dictionary<EntityId, BsMesh>();
        static int bsStamp, bsTilesBuilt; static double bsBuildMs, bsCastMs, bsSecMs, bsRasterMs;
        static readonly RaycastHit[] bsBuf = new RaycastHit[48];
        static readonly HashSet<int> bsSegs = new HashSet<int>();
        static bool bsGroundOn;
        static readonly HashSet<long> bsMeasured = new HashSet<long>();
        static StringBuilder bsGroundCsv, bsCostCsv;
        static double bsS2M2, bsS2FanM2, bsS2DeepM2, bsS3M2; static int bsS2Tiles, bsS3Tiles;
        static long bsTrisRoads, bsTrisBarriers, bsTrisStructure, bsTrisGround, bsTrisAll;
        static string bsDump; static StringBuilder bsDumpOut;

        sealed class BsFind { public float gapM, mrad; public int kinds, rays; public Vector3 eye, at; public int eyeEdge; public byte eyeKind; public bool lane; public float laneMrad; }
        sealed class BsCase
        {
            public BsRun run; public int col; public int i0, i1; public float gapM, mrad, laneMrad; public int kinds, rays, secs;
            public Vector3 eye, at; public int eyeEdge; public byte eyeKind; public bool lane;
        }

        static long BsKey(int tx, int tz) => ((long)tx << 32) | (uint)tz;

        public static void PartBridges()
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var map = CityMap.Get();
            if (map == null) throw new Exception("charlotte_city.bytes missing");
            var trims = CityMeshes.NodeTrims(map);
            var bld = CityBuildings.Precompute(map);
            string near = Environment.GetEnvironmentVariable("PSX_SANITY_BR_NEAR");
            string part = Environment.GetEnvironmentVariable("PSX_SANITY_BR_PART");
            string tag = Environment.GetEnvironmentVariable("PSX_SANITY_BR_TAG") ?? "";
            bsDump = Environment.GetEnvironmentVariable("PSX_SANITY_BR_DUMP");
            bsGroundOn = Environment.GetEnvironmentVariable("PSX_SANITY_BR_GROUND") != "0";
            int partK = 0, partN = 1, partK1 = 0;
            if (!string.IsNullOrEmpty(part))
            {
                // "k/n", or a run of parts "k-m/n"
                var pf = part.Split('/'); var kr = pf[0].Split('-');
                partK = int.Parse(kr[0], BsI); partK1 = kr.Length > 1 ? int.Parse(kr[1], BsI) : partK; partN = Mathf.Max(1, int.Parse(pf[1], BsI));
            }
            string suffix = (partN > 1 ? "_p" + partK : "") + tag;
            bool hasNear = false; Vector2 nearC = default; float nearR = 0f;
            if (!string.IsNullOrEmpty(near)) { var nf = near.Split(','); nearC = new Vector2(float.Parse(nf[0], BsI), float.Parse(nf[1], BsI)); nearR = float.Parse(nf[2], BsI); hasNear = true; }
            string fixEnv = Environment.GetEnvironmentVariable("PSX_CITY_BRIDGEFIX");
            Line($"BRIDGES (S1-S3): PSX_CITY_BRIDGEFIX={fixEnv ?? "(unset)"} (BridgeFixOn {BsFixOn()}); graph hash {map.graphHash:x8}; map + trims + buildings {clock.ElapsedMilliseconds} ms" +
                 (hasNear ? $"; NEAR {near}" : "") + (partN > 1 ? $"; PART {part}" : ""));

            bsTiles.Clear(); bsMeshes.Clear(); bsMeasured.Clear(); bsStamp = 0; bsTilesBuilt = 0; bsBuildMs = 0; bsCastMs = bsSecMs = bsRasterMs = 0;
            bsS2M2 = bsS2FanM2 = bsS2DeepM2 = bsS3M2 = 0; bsS2Tiles = bsS3Tiles = 0;
            bsTrisRoads = bsTrisBarriers = bsTrisStructure = bsTrisGround = bsTrisAll = 0;
            bsGroundCsv = new StringBuilder("tx,tz,s2_m2,s2_deep_m2,s3_m2,s2_x,s2_z,s2_depth_m,s3_x,s3_z,s2_fan_lot_m2\n");
            bsCostCsv = new StringBuilder("tx,tz,build_ms,roads_tris,barriers_tris,structure_tris,ground_tris,all_tris\n");
            bsDumpOut = string.IsNullOrEmpty(bsDump) ? null : new StringBuilder("mesh\tsub\tax\tay\taz\tbx\tby\tbz\tcx\tcy\tcz\n");
            bool backWas = Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces = false;
            try
            {
                // ---- the runs ----
                var runs = new List<BsRun>();
                double runM = 0;
                foreach (var e in map.edges)
                {
                    if (e.stS == null || e.stS.Length < 2 || e.stElev == null || e.tunnel || e.length < 1f) continue;
                    bool any = false; foreach (bool b in e.stElev) if (b) { any = true; break; }
                    if (!any) continue;
                    float from = -1f, last = 0f;
                    for (float s = 0f; ; s += 0.5f)
                    {
                        float ss = Mathf.Min(s, e.length);
                        bool el = e.ElevatedAt(ss);
                        if (el) { if (from < 0f) from = ss; last = ss; }
                        if ((!el || ss >= e.length) && from >= 0f)
                        {
                            if (last - from >= 2f)
                            {
                                var r = new BsRun { id = runs.Count, e = e, s0 = from, s1 = last, fillA = true, fillB = true };
                                for (int end = 0; end < 2; end++)
                                {
                                    bool atNode = end == 0 ? from <= 0.6f : last >= e.length - 0.6f;
                                    if (!atNode) continue;
                                    int node = end == 0 ? e.a : e.b;
                                    Vector2 dirE = end == 0 ? e.TangentAt(0f) : -e.TangentAt(e.length);
                                    CityMap.Edge best = null; float bestDot = -0.5f; bool cont = false;
                                    foreach (int oi in map.nodeEdges[node])
                                    {
                                        if (oi == e.index) continue;
                                        var o = map.edges[oi];
                                        if (o.stS != null && o.stS.Length >= 2 && o.ElevatedAt(o.a == node ? 0f : o.length)) cont = true;
                                        Vector2 dirO = o.a == node ? o.TangentAt(0f) : -o.TangentAt(o.length);
                                        float dot = Vector2.Dot(dirE, dirO);
                                        if (dot < bestDot) { bestDot = dot; best = o; }
                                    }
                                    if (end == 0) { r.apA = cont ? null : best; r.fillA = !cont; } else { r.apB = cont ? null : best; r.fillB = !cont; }
                                }
                                bool keep = !hasNear;
                                if (hasNear) for (float q = from; q <= last + 0.01f; q += 4f) if (Vector2.Distance(e.PointAt(q), nearC) <= nearR) { keep = true; break; }
                                if (keep) { runs.Add(r); runM += last - from; }
                            }
                            from = -1f;
                        }
                        if (ss >= e.length) break;
                    }
                }
                // ---- the chunks, in tile order ----
                var chunks = new List<(BsRun r, float c0, float c1, long order)>();
                foreach (var r in runs)
                {
                    int n = Mathf.Max(1, Mathf.CeilToInt((r.s1 - r.s0) / BsChunkM));
                    for (int k = 0; k < n; k++)
                    {
                        float c0 = Mathf.Lerp(r.s0, r.s1, (float)k / n), c1 = Mathf.Lerp(r.s0, r.s1, (float)(k + 1) / n);
                        var mid = r.e.PointAt(0.5f * (c0 + c1));
                        int tx = Mathf.FloorToInt(mid.x / (2f * CityMeshes.TileSize)), tz = Mathf.FloorToInt(mid.y / (2f * CityMeshes.TileSize));
                        chunks.Add((r, c0, c1, ((long)(tz + 100000) << 24) | (uint)(tx + 100000)));
                    }
                }
                chunks.Sort((a, b) => a.order != b.order ? a.order.CompareTo(b.order) : a.r.id != b.r.id ? a.r.id.CompareTo(b.r.id) : a.c0.CompareTo(b.c0));
                Line($"  runs on structure {runs.Count} ({runM / 1000.0:0.0} km), chunks {chunks.Count}");

                var finds = new Dictionary<long, BsFind>();   // (run, col, section index) -> the widest opening
                long rays = 0, seeRays = 0, backElsewhere = 0, eyesAll = 0, secsAll = 0, noSurface = 0;
                bsFacingBad = bsFacingChecked = 0; bsOneSided = 0;
                var eyes = new List<BsEye>(256); var targets = new List<BsTarget>(16384); var secs = new List<BsSec>(256);
                var rayList = new List<BsRay>(BsBatch + 4096);
                int done = 0;
                for (int ci = 0; ci < chunks.Count; ci++)
                {
                    if (partN > 1) { int pk = (int)((long)ci * partN / chunks.Count); if (pk < partK || pk > partK1) continue; }
                    var (r, c0, c1, _) = chunks[ci];
                    var e = r.e;
                    // the tiles: the chunk's box and the eyes' reach
                    Vector2 mn = e.PointAt(c0), mx = mn;
                    for (float q = c0; q <= c1 + 0.01f; q += 5f) { var p = e.PointAt(Mathf.Min(q, c1)); mn = Vector2.Min(mn, p); mx = Vector2.Max(mx, p); }
                    { var p = e.PointAt(c1); mn = Vector2.Min(mn, p); mx = Vector2.Max(mx, p); }
                    float pad = BsEyeReachM + 30f;
                    BsEnsure(map, trims, bld, mn - Vector2.one * pad, mx + Vector2.one * pad);
                    // ---- the cross-sections as drawn, and their probes ----
                    var swSec = System.Diagnostics.Stopwatch.StartNew();
                    secs.Clear(); targets.Clear();
                    for (float s = Mathf.Ceil(c0 - 1e-3f); s <= c1 + 1e-3f; s += BsAlongM)
                    {
                        if (s < r.s0 + 0.2f || s > r.s1 - 0.2f) continue;
                        if (!BsSection(map, r, e, s, false, 0, Mathf.RoundToInt(s - r.s0), secs, targets)) noSurface++;
                    }
                    // the approaches (past an end on the ground), with the chunk that holds that end
                    for (int end = 0; end < 2; end++)
                    {
                        if (end == 0 ? !(r.fillA && c0 <= r.s0 + 1e-3f) : !(r.fillB && c1 >= r.s1 - 1e-3f)) continue;
                        foreach (float u in new[] { 0.4f, 1f, 2f, 3f, 4.5f, 6f, 8f, 10f })
                        {
                            CityMap.Edge ae = e; float sa = end == 0 ? r.s0 - u : r.s1 + u;
                            if (sa < 0f || sa > e.length)
                            {
                                var o = end == 0 ? r.apA : r.apB;
                                if (o == null) break;
                                float d = sa < 0f ? -sa : sa - e.length;
                                if (d > o.length - 0.5f) break;
                                int node = end == 0 ? e.a : e.b;
                                ae = o; sa = o.a == node ? d : o.length - d;
                            }
                            if (ae.tunnel || ae.ElevatedAt(sa)) break;
                            BsSection(map, r, ae, sa, true, end, end == 0 ? -Mathf.RoundToInt(u + 0.6f) : Mathf.RoundToInt(r.s1 - r.s0) + Mathf.RoundToInt(u + 0.6f), secs, targets);
                        }
                    }
                    if (targets.Count == 0) { done++; continue; }
                    secsAll += secs.Count;
                    // ---- the eyes ----
                    BsEyes(map, r, c0, c1, eyes);
                    eyesAll += eyes.Count;
                    bsSecMs += swSec.Elapsed.TotalMilliseconds;
                    // ---- the sight lines ----
                    rayList.Clear();
                    for (int ei = 0; ei < eyes.Count; ei++)
                    {
                        var eye = eyes[ei];
                        for (int ti = 0; ti < targets.Count; ti++)
                        {
                            var tg = targets[ti];
                            var d3 = tg.p - eye.p;
                            float plan = Mathf.Sqrt(d3.x * d3.x + d3.z * d3.z);
                            if (plan < BsSeeMinM || plan > BsSeeMaxM) continue;
                            if (eye.oneway && d3.x * eye.fwd.x + d3.z * eye.fwd.y <= 0f) continue;
                            // further off, every 2nd then 3rd section
                            int si = secs[tg.sec].index;
                            if (plan > 80f ? (si % 3 != 0) : plan > 45f && (si & 1) != 0) continue;
                            rayList.Add(new BsRay { eye = ei, target = ti, dT = d3.magnitude });
                            if (rayList.Count >= BsBatch) { BsCast(rayList, eyes, targets, secs, finds, ref rays, ref seeRays, ref backElsewhere); rayList.Clear(); }
                        }
                    }
                    if (rayList.Count > 0) BsCast(rayList, eyes, targets, secs, finds, ref rays, ref seeRays, ref backElsewhere);
                    done++;
                    if (done % 50 == 0) Debug.Log($"[CitySanity] bridges: {done} chunks, {rays / 1e6:0.0} M rays, {bsTilesBuilt} tiles built, {clock.Elapsed.TotalSeconds:0} s");
                }

                // ---- the cases ----
                var bySide = new Dictionary<long, List<(int idx, BsFind f)>>();
                foreach (var kv in finds)
                {
                    if (kv.Value.rays < 1) continue;
                    long rk = kv.Key >> 20;   // run + col
                    int idx = (int)(kv.Key & 0xFFFFF) - 100000;
                    if (!bySide.TryGetValue(rk, out var l)) bySide[rk] = l = new List<(int, BsFind)>();
                    l.Add((idx, kv.Value));
                }
                var cases = new List<BsCase>();
                foreach (var kv in bySide)
                {
                    var l = kv.Value; l.Sort((a, b) => a.idx.CompareTo(b.idx));
                    var run = runs[(int)(kv.Key >> 3)]; int col = (int)(kv.Key & 7) - 2;
                    BsCase cur = null;
                    foreach (var (idx, f) in l)
                    {
                        if (cur == null || idx - cur.i1 > 2) { cur = new BsCase { run = run, col = col, i0 = idx, i1 = idx }; cases.Add(cur); }
                        cur.i1 = idx; cur.kinds |= f.kinds; cur.rays += f.rays; cur.secs++;
                        if (f.lane && f.laneMrad > cur.laneMrad) cur.laneMrad = f.laneMrad;
                        if (f.lane) cur.lane = true;
                        if (f.mrad > cur.mrad) { cur.mrad = f.mrad; cur.gapM = f.gapM; cur.eye = f.eye; cur.at = f.at; cur.eyeEdge = f.eyeEdge; cur.eyeKind = f.eyeKind; }
                    }
                }
                cases.RemoveAll(c => c.rays < 2);
                cases.Sort((a, b) => b.mrad.CompareTo(a.mrad));
                var csv = new StringBuilder("class,kind,x,z,y,edge,name,run_s0,run_s1,m_from,m_to,len_m,side,gap_m,gap_mrad,gap_px,lane_px,from,eye_x,eye_y,eye_z,eye_edge,rays\n");
                int n1 = 0, n3 = 0, n10 = 0, nLane = 0, nLane1 = 0, nLane3 = 0, nLane10 = 0; double lenAll = 0, lenLane = 0;
                var byKind = new SortedDictionary<string, int>();
                foreach (var c in cases)
                {
                    float px = c.mrad / BsMradPerPx, lpx = c.laneMrad / BsMradPerPx;
                    float len = (c.i1 - c.i0 + 1) * BsAlongM;
                    if (px >= 1f) n1++; if (px >= 3f) n3++; if (px >= 10f) n10++;
                    lenAll += len;
                    if (c.lane) { nLane++; lenLane += len; if (lpx >= 1f) nLane1++; if (lpx >= 3f) nLane3++; if (lpx >= 10f) nLane10++; }
                    string kinds = BsKinds(c.kinds);
                    byKind[kinds] = (byKind.TryGetValue(kinds, out int kc) ? kc : 0) + 1;
                    string side = c.col == -1 ? "right edge" : c.col == 1 ? "left edge" : c.col == 0 ? "across" : "approach";
                    csv.AppendLine(string.Format(BsI, "S1,{0},{1:0.0},{2:0.0},{3:0.0},{4},{5},{6:0},{7:0},{8},{9},{10:0},{11},{12:0.000},{13:0.00},{14:0.0},{15:0.0},{16},{17:0.0},{18:0.0},{19:0.0},{20},{21}",
                        kinds, c.at.x, c.at.z, c.at.y, c.run.e.index, (c.run.e.name ?? "").Replace(',', ' '), c.run.s0, c.run.s1, c.i0, c.i1, len, side, c.gapM, c.mrad, px, lpx,
                        c.eyeKind == 0 ? "lane" : "beside", c.eye.x, c.eye.y, c.eye.z, c.eyeEdge, c.rays));
                }
                File.WriteAllText(CsvPath("bridges" + suffix), csv.ToString());
                var ks = new StringBuilder();
                foreach (var kv in byKind) ks.Append($"; {kv.Value} {kv.Key}");
                Report("S1", cases.Count, $"bridge stretches seen through, as built, of {runs.Count} runs on structure ({runM / 1000.0:0.0} km){(partN > 1 ? $", PART {part}" : "")}: " +
                    $"the opening at the worst eye >= 1 px {n1}, >= 3 px {n3}, >= 10 px {n10} (0.52 mrad a pixel at 3832 x 2054); {lenAll:0} m of deck edge / end in all; " +
                    $"FROM A ROAD'S LANES {nLane} (>= 1 px {nLane1}, >= 3 px {nLane3}, >= 10 px {nLane10}; {lenLane:0} m), the rest only from beside the bridge{ks}");
                Line($"  S1 measure: {secsAll} cross-sections ({noSurface} with no drawn surface), {eyesAll} eye stations, {rays / 1e6:0.0} M sight lines, {seeRays} seen through; " +
                     $"{backElsewhere} looked through a piece before the bridge and {bsOneSided} through a one-sided concrete face or ground sheet from behind (neither counted); facing self-check {bsFacingBad} bad of {bsFacingChecked}; tiles built {bsTilesBuilt} in {bsBuildMs / 1000.0:0} s (S2 / S3 raster {bsRasterMs / 1000.0:0} s); sections + eyes {bsSecMs / 1000.0:0} s, sight lines {bsCastMs / 1000.0:0} s; {clock.Elapsed.TotalSeconds:0} s");
                for (int i = 0; i < Mathf.Min(12, cases.Count); i++)
                {
                    var c = cases[i];
                    Line(string.Format(BsI, "  S1 #{0}: e{1} '{2}' ({3:0}, {4:0}) m {5}..{6} {7}: {8:0.00} m = {9:0.0} px from ({10:0}, {11:0.0}, {12:0}) [{13}]",
                        i + 1, c.run.e.index, c.run.e.name, c.at.x, c.at.z, c.i0, c.i1, c.col == -1 ? "right edge" : c.col == 1 ? "left edge" : c.col == 0 ? "across" : "approach",
                        c.gapM, c.mrad / BsMradPerPx, c.eye.x, c.eye.y, c.eye.z, BsKinds(c.kinds)));
                }
                if (bsGroundOn)
                {
                    Report("S2", (int)Math.Round(bsS2M2), $"m2 of ROAD RIBBON under drawn ground (3 cm to 3 m over it), on the {bsMeasured.Count} tiles within reach of a structure{(partN > 1 ? $", PART {part}" : "")}: {bsS2Tiles} tiles with any; counted apart: junction fans and lots under ground {bsS2FanM2:0} m2 (one slot: the lots are round L2's ground), any driving surface deeper than 3 m {bsS2DeepM2:0} m2");
                    Report("S3", (int)Math.Round(bsS3M2), $"m2 of driving surface showing in a strip under 1 m wide with ground on top both sides of it, same tiles: {bsS3Tiles} tiles with any");
                    File.WriteAllText(CsvPath("bridges_ground" + suffix), bsGroundCsv.ToString());
                }
                Line($"  COST (the {bsMeasured.Count} tiles built): triangles roads {bsTrisRoads}, barriers {bsTrisBarriers}, structure {bsTrisStructure}, ground {bsTrisGround}, all meshes {bsTrisAll}; build {bsBuildMs / Mathf.Max(1, bsTilesBuilt):0.0} ms a tile");
                File.WriteAllText(CsvPath("bridges_cost" + suffix), bsCostCsv.ToString());
                if (bsDumpOut != null) File.WriteAllText(Path.Combine(Root, "city_sanity_bridges_dump" + suffix + ".tsv"), bsDumpOut.ToString());
            }
            finally
            {
                Physics.queriesHitBackfaces = backWas;
                BsDropAll();
            }
        }

        static bool BsFixOn()
        {
            // read by name: the check compiles against a base without the fix too
            var t = typeof(CityMeshes).GetField("BridgeFixOn", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            return t != null && t.GetValue(null) is bool b && b;
        }

        // ------------------------------------------------------------------ the tiles
        static void BsDropTile(BsTile t)
        {
            foreach (var id in t.ids) bsMeshes.Remove(id);
            if (t.go != null) UnityEngine.Object.DestroyImmediate(t.go);
            var tm = t.tm;
            if (tm == null) return;
            foreach (var m in new[] { tm.ground, tm.roads, tm.barriers, tm.guardrails, tm.kerbs, tm.lampPosts, tm.banks, tm.water, tm.buildings, tm.buildingCollider, tm.structure, tm.medianPlants, tm.noiseWalls, tm.rail })
                if (m != null) UnityEngine.Object.DestroyImmediate(m);
        }

        static void BsDropAll()
        {
            foreach (var kv in bsTiles) BsDropTile(kv.Value);
            bsTiles.Clear(); bsMeshes.Clear();
        }

        static void BsAddMesh(BsTile t, Mesh m, byte kind, string name)
        {
            if (m == null || m.vertexCount == 0) return;
            var tris = m.triangles;
            if (tris.Length < 3) return;
            var g = new GameObject(name);
            g.hideFlags = HideFlags.HideAndDontSave;
            g.transform.SetParent(t.go.transform, false);
            var mc = g.AddComponent<MeshCollider>();
            mc.sharedMesh = m;
            var id = mc.GetEntityId();
            t.ids.Add(id);
            var bm = new BsMesh { v = m.vertices, t = tris, kind = kind, origin = t.tm.origin };
            if (kind == BmRoads && t.tm.roadSlots != null)
            {
                // which of its triangles are a driving surface (a ribbon, a fan, a lot) and which the structure's concrete
                int n = m.subMeshCount;
                bm.subStart = new int[n + 1]; bm.subDriving = new bool[n];
                for (int sm = 0; sm < n; sm++)
                {
                    var d = m.GetSubMesh(sm);
                    bm.subStart[sm] = d.indexStart;
                    var sl = sm < t.tm.roadSlots.Length ? t.tm.roadSlots[sm] : CityMeshes.Slot.Concrete;
                    bm.subDriving[sm] = sl >= CityMeshes.Slot.RoadFirst && sl < CityMeshes.Slot.Sidewalk;
                    bm.subStart[sm + 1] = d.indexStart + d.indexCount;
                }
            }
            bsMeshes[id] = bm;
        }

        /// <summary>Is triangle index <paramref name="ti"/> (x 3) of the roads mesh a driving surface's?</summary>
        static bool BsDriving(BsMesh m, int ti)
        {
            if (m.subStart == null) return true;
            for (int sm = 0; sm + 1 < m.subStart.Length; sm++)
                if (ti >= m.subStart[sm] && ti < m.subStart[sm + 1]) return m.subDriving[sm];
            return true;
        }

        static void BsEnsure(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> bld, Vector2 mn, Vector2 mx)
        {
            float T = CityMeshes.TileSize;
            int tx0 = Mathf.FloorToInt(mn.x / T), tx1 = Mathf.FloorToInt(mx.x / T), tz0 = Mathf.FloorToInt(mn.y / T), tz1 = Mathf.FloorToInt(mx.y / T);
            bsStamp++;
            int need = 0;
            for (int tz = tz0; tz <= tz1; tz++) for (int tx = tx0; tx <= tx1; tx++) { if (bsTiles.TryGetValue(BsKey(tx, tz), out var have)) have.stamp = bsStamp; else need++; }
            if (need == 0) return;
            if (bsTiles.Count + need > BsTileCap)
            {
                var old = new List<long>();
                foreach (var kv in bsTiles) if (kv.Value.stamp != bsStamp) old.Add(kv.Key);
                old.Sort((a, b) => bsTiles[a].stamp.CompareTo(bsTiles[b].stamp));
                int drop = Mathf.Min(old.Count, bsTiles.Count + need - BsTileCap * 2 / 3);
                for (int i = 0; i < drop; i++) { BsDropTile(bsTiles[old[i]]); bsTiles.Remove(old[i]); }
            }
            for (int tz = tz0; tz <= tz1; tz++)
                for (int tx = tx0; tx <= tx1; tx++)
                {
                    long key = BsKey(tx, tz);
                    if (bsTiles.ContainsKey(key)) continue;
                    var c = System.Diagnostics.Stopwatch.StartNew();
                    var tm = CityMeshes.Build(map, trims, bld, tx, tz);
                    double ms = c.Elapsed.TotalMilliseconds;
                    bsBuildMs += ms; bsTilesBuilt++;
                    var t = new BsTile { tm = tm, stamp = bsStamp };
                    if (tm != null)
                    {
                        t.go = new GameObject($"~bs_{tx}_{tz}") { hideFlags = HideFlags.HideAndDontSave };
                        t.go.transform.position = tm.origin;
                        BsAddMesh(t, tm.roads, BmRoads, "roads");
                        BsAddMesh(t, tm.barriers, BmBarriers, "barriers");
                        BsAddMesh(t, tm.structure, BmStructure, "structure");
                        BsAddMesh(t, tm.ground, BmGround, "ground");
                        BsAddMesh(t, tm.kerbs, BmOther, "kerbs");
                        BsAddMesh(t, tm.banks, BmOther, "banks");
                        BsAddMesh(t, tm.water, BmOther, "water");
                        BsAddMesh(t, tm.buildings, BmOther, "buildings");
                        BsAddMesh(t, tm.noiseWalls, BmOther, "noisewalls");
                        BsAddMesh(t, tm.rail, BmOther, "rail");
                        if (bsMeasured.Add(key))
                        {
                            long tr = BsTris(tm.roads), tb = BsTris(tm.barriers), ts = BsTris(tm.structure), tg = BsTris(tm.ground), ta = 0;
                            foreach (var m in new[] { tm.ground, tm.roads, tm.barriers, tm.guardrails, tm.kerbs, tm.lampPosts, tm.banks, tm.water, tm.buildings, tm.structure, tm.medianPlants, tm.noiseWalls, tm.rail }) ta += BsTris(m);
                            bsTrisRoads += tr; bsTrisBarriers += tb; bsTrisStructure += ts; bsTrisGround += tg; bsTrisAll += ta;
                            bsCostCsv.AppendLine(string.Format(BsI, "{0},{1},{2:0.0},{3},{4},{5},{6},{7}", tx, tz, ms, tr, tb, ts, tg, ta));
                            if (bsGroundOn) { var swR = System.Diagnostics.Stopwatch.StartNew(); BsGroundOrder(tm, tx, tz); bsRasterMs += swR.Elapsed.TotalMilliseconds; }
                            if (bsDumpOut != null) BsDumpTile(tm);
                        }
                    }
                    bsTiles[key] = t;
                }
            Physics.SyncTransforms();
        }

        static long BsTris(Mesh m)
        {
            if (m == null) return 0;
            long n = 0; for (int sm = 0; sm < m.subMeshCount; sm++) n += (long)m.GetIndexCount(sm) / 3;
            return n;
        }

        static void BsDumpTile(CityMeshes.TileMeshes tm)
        {
            var f = bsDump.Split(',');
            var c = new Vector2(float.Parse(f[0], BsI), float.Parse(f[1], BsI)); float r = float.Parse(f[2], BsI);
            float y0 = f.Length > 3 ? float.Parse(f[3], BsI) : float.NegativeInfinity;
            var o = tm.origin;
            void One(Mesh m, string name)
            {
                if (m == null) return;
                var v = m.vertices;
                for (int sm = 0; sm < m.subMeshCount; sm++)
                {
                    var t = m.GetTriangles(sm);
                    for (int i = 0; i + 2 < t.Length; i += 3)
                    {
                        Vector3 a = v[t[i]] + o, b = v[t[i + 1]] + o, d = v[t[i + 2]] + o;
                        var mid = (a + b + d) / 3f;
                        if (Vector2.Distance(new Vector2(mid.x, mid.z), c) > r || Mathf.Max(a.y, Mathf.Max(b.y, d.y)) < y0) continue;
                        bsDumpOut.Append(name).Append('\t').Append(sm);
                        foreach (var p in new[] { a, b, d }) bsDumpOut.Append(string.Format(BsI, "\t{0:0.000}\t{1:0.000}\t{2:0.000}", p.x, p.y, p.z));
                        bsDumpOut.Append('\n');
                    }
                }
            }
            One(tm.roads, "roads"); One(tm.barriers, "barriers"); One(tm.structure, "structure"); One(tm.ground, "ground"); One(tm.kerbs, "kerbs");
        }

        // ------------------------------------------------------------------ the drawn cross-section
        /// <summary>The drawn road surface (the roads mesh, a face seen from above) nearest
        /// <paramref name="yRef"/> at a plan point, within <paramref name="tol"/>.</summary>
        static bool BsTop(Vector2 p, float yRef, float tol, out float y)
        {
            y = 0f;
            float up = tol + 0.4f;
            int n = Physics.RaycastNonAlloc(new Vector3(p.x, yRef + up, p.y), Vector3.down, bsBuf, up + tol, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                if (!bsMeshes.TryGetValue(bsBuf[i].colliderEntityId, out var m) || m.kind != BmRoads) continue;
                if (bsBuf[i].normal.y < 0.5f) continue;   // a lying face
                float d = Mathf.Abs(bsBuf[i].point.y - yRef);
                if (d < best) { best = d; y = bsBuf[i].point.y; }
            }
            return best <= tol;
        }

        /// <summary>One cross-section of the drawn road at arc <paramref name="s"/> of <paramref name="e"/>,
        /// and its probes. False: no drawn surface there.</summary>
        static bool BsSection(CityMap map, BsRun r, CityMap.Edge e, float s, bool approach, int end, int index, List<BsSec> secs, List<BsTarget> targets)
        {
            var c2 = e.PointAt(s); var t = e.TangentAt(s);
            var plus = new Vector2(-t.y, t.x);   // the line model's + side (left of a -> b)
            float yRef = e.YAt(s);
            LineModel.Extents(e, s, out float eM, out float eP);
            const float tol = 0.9f, step = 0.25f;
            // a drawn point near the middle
            float lat0 = float.NaN, y0 = 0f;
            foreach (float f in new[] { 0.5f, 0.35f, 0.65f, 0.2f, 0.8f })
            {
                float lat = Mathf.Lerp(-eM, eP, f);
                if (BsTop(c2 + plus * lat, yRef, tol, out float y)) { lat0 = lat; y0 = y; break; }
            }
            if (float.IsNaN(lat0)) return false;
            // each way to the drawn edge (or on past the model's extent: no edge on that side)
            float[] edgeLat = new float[2], edgeY = new float[2]; bool[] hasEdge = new bool[2];
            for (int k = 0; k < 2; k++)
            {
                int dir = k == 0 ? -1 : 1;
                float limit = (k == 0 ? eM : eP) + 2.5f;
                float lastIn = lat0, lastY = y0; bool found = false; float firstOut = 0f;
                for (float lat = lat0 + dir * step; Mathf.Abs(lat) <= limit; lat += dir * step)
                {
                    if (BsTop(c2 + plus * lat, lastY, 0.35f, out float y)) { lastIn = lat; lastY = y; }
                    else { found = true; firstOut = lat; break; }
                }
                if (found)
                {
                    float a = lastIn, b = firstOut;
                    for (int it = 0; it < 6; it++)
                    {
                        float mdl = 0.5f * (a + b);
                        if (BsTop(c2 + plus * mdl, lastY, 0.35f, out float y)) { a = mdl; lastY = y; } else b = mdl;
                    }
                    edgeLat[k] = a; edgeY[k] = lastY; hasEdge[k] = true;
                }
                else { edgeLat[k] = lastIn; edgeY[k] = lastY; }
            }
            int si = secs.Count;
            secs.Add(new BsSec { run = r, s = s, index = index, approach = approach, end = end, c = new Vector3(c2.x + plus.x * lat0, y0, c2.y + plus.y * lat0) });
            Vector3 P(float lat, float y) => new Vector3(c2.x + plus.x * lat, y, c2.y + plus.y * lat);
            if (approach)
            {
                // inside the fill: under the drawn surface, near each drawn edge and across
                var lats = new List<float>(5);
                if (hasEdge[0]) lats.Add(edgeLat[0] + 0.1f);
                if (hasEdge[1]) lats.Add(edgeLat[1] - 0.1f);
                lats.Add(Mathf.Lerp(edgeLat[0], edgeLat[1], 0.25f)); lats.Add(Mathf.Lerp(edgeLat[0], edgeLat[1], 0.5f)); lats.Add(Mathf.Lerp(edgeLat[0], edgeLat[1], 0.75f));
                foreach (float lat in lats)
                {
                    if (!BsTop(c2 + plus * lat, y0, tol, out float y)) continue;
                    foreach (float dep in new[] { 0.3f, 0.7f, 1.2f, 1.8f })
                        targets.Add(new BsTarget { p = P(lat, y - dep), type = 4, sec = si, col = 2, w = 0.5f });
                }
                return true;
            }
            // the slab as drawn: the soffit from below, a metre in from the first edge found (else the model's 0.55)
            float thick = CityElevation.DeckThick;
            {
                float lat = Mathf.Lerp(edgeLat[0], edgeLat[1], 0.5f);
                if (BsTop(c2 + plus * lat, y0, tol, out float yt))
                {
                    var from = P(lat, yt - 2.2f);
                    int n = Physics.RaycastNonAlloc(from, Vector3.up, bsBuf, 2.19f, ~0, QueryTriggerInteraction.Ignore);
                    float best = float.MaxValue;
                    for (int i = 0; i < n; i++)
                    {
                        if (!bsMeshes.TryGetValue(bsBuf[i].colliderEntityId, out var m) || m.kind != BmRoads) continue;
                        float d = yt - bsBuf[i].point.y;
                        if (d > 0.15f && d < best) best = d;
                    }
                    if (best < 1.5f) thick = best;
                }
            }
            // under: 0.25 m under the drawn surface (never deeper than half the slab), every metre across
            float underDep = Mathf.Min(0.25f, 0.5f * thick);
            for (float lat = edgeLat[0] + 0.5f; lat < edgeLat[1] - 0.25f; lat += 1f)
                if (BsTop(c2 + plus * lat, y0, tol, out float y))
                    targets.Add(new BsTarget { p = P(lat, y - underDep), type = 3, sec = si, col = 0, w = 1f });
            float girder = CityMeshes.GirderDepthOf(map, e);
            for (int k = 0; k < 2; k++)
            {
                if (!hasEdge[k]) continue;
                int dir = k == 0 ? -1 : 1;
                sbyte col = (sbyte)dir;
                float latIn = edgeLat[k] - dir * 0.02f, y = edgeY[k];
                // edge: through the slab's thickness, every centimetre over its lower third
                float fine = Mathf.Min(0.19f, 0.35f * thick);
                for (float dep = thick - 0.02f; dep > thick - 0.02f - fine + 1e-4f; dep -= 0.01f)
                    targets.Add(new BsTarget { p = P(latIn, y - dep), type = 0, sec = si, col = col, w = 0.01f });
                for (float dep = thick - 0.02f - fine - 0.04f; dep > 0.05f; dep -= 0.08f)
                    targets.Add(new BsTarget { p = P(latIn, y - dep), type = 0, sec = si, col = col, w = 0.08f });
                // below: the line under the edge, down past the girders
                for (float dep = thick + 0.03f; dep < thick + girder + 0.4f; dep += 0.12f)
                    targets.Add(new BsTarget { p = P(edgeLat[k], y - dep), type = 2, sec = si, col = col, w = 0.12f });
                // rail: inside the parapet standing on this edge, if one is drawn (its top found from above)
                foreach (float off in new[] { -0.15f, 0.05f, 0.25f })
                {
                    float lat = edgeLat[k] + dir * off;
                    var from = P(lat, y + 2.0f);
                    if (!Physics.Raycast(from, Vector3.down, out var hit, 1.9f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    if (!bsMeshes.TryGetValue(hit.colliderEntityId, out var m) || m.kind != BmBarriers) continue;
                    float top = hit.point.y - y;
                    if (top < 0.45f || top > 1.4f) continue;
                    for (float h = 0.1f; h < top - 0.06f; h += 0.1f)
                        targets.Add(new BsTarget { p = P(lat, y + h), type = 1, sec = si, col = col, w = 0.1f });
                    break;
                }
            }
            return true;
        }

        // ------------------------------------------------------------------ the eyes
        static int bsFacingBad, bsFacingChecked;
        /// <summary>The facing rule's self-check: the face a ray straight down meets first (front faces only)
        /// must read as a FRONT face by the rule the sight lines use (the triangle's own winding).</summary>
        static void BsFacingCheck(Vector3 from)
        {
            if (bsFacingChecked >= 400) return;
            if (!Physics.Raycast(from, Vector3.down, out var hit, 6f, ~0, QueryTriggerInteraction.Ignore)) return;
            if (!bsMeshes.TryGetValue(hit.colliderEntityId, out var m)) return;
            int ti = hit.triangleIndex * 3;
            if (ti < 0 || ti + 2 >= m.t.Length) return;
            Vector3 a = m.v[m.t[ti]], b = m.v[m.t[ti + 1]], c = m.v[m.t[ti + 2]];
            bsFacingChecked++;
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), Vector3.down) > 0f) bsFacingBad++;
        }

        static void BsEyes(CityMap map, BsRun r, float c0, float c1, List<BsEye> eyes)
        {
            eyes.Clear();
            var e = r.e;
            var pts = new List<Vector2>();
            for (float q = c0; q < c1; q += 5f) pts.Add(e.PointAt(q));
            pts.Add(e.PointAt(c1));
            Vector2 mn = pts[0], mx = pts[0];
            foreach (var p in pts) { mn = Vector2.Min(mn, p); mx = Vector2.Max(mx, p); }
            float Dist(Vector2 p)
            {
                float best = float.MaxValue;
                if (pts.Count == 1) return Vector2.Distance(p, pts[0]);
                for (int i = 0; i + 1 < pts.Count; i++) best = Mathf.Min(best, RoadsideOccupancy.DistToSeg(p, pts[i], pts[i + 1]));
                return best;
            }
            bsSegs.Clear();
            map.EdgeSegsInRect(mn - Vector2.one * BsEyeReachM, mx + Vector2.one * BsEyeReachM, bsSegs);
            var seen = new HashSet<int>();
            var order = new List<int>();
            foreach (int packed in bsSegs) if (seen.Add(packed >> 12)) order.Add(packed >> 12);
            order.Sort();
            // a road that passes under, over or into the chunk (its line within 12 m of the chunk's) gives every
            // station; the others (streets beside it) are thinned to BsEyesBeside eyes
            var cross = new List<BsEye>(256); var other = new List<BsEye>(256);
            foreach (int oi in order)
            {
                var o = map.edges[oi];
                if (o.tunnel || o.length < 2f) continue;
                float nearest = float.MaxValue;
                for (int i = 0; i < o.pts.Length; i++) nearest = Mathf.Min(nearest, Dist(o.pts[i]));
                for (float so = 5f; so < o.length && nearest > 12f; so += 10f) nearest = Mathf.Min(nearest, Dist(o.PointAt(so)));
                var into = nearest <= 12f ? cross : other;
                for (float so = Mathf.Min(0.5f * BsEyeEveryM, 0.5f * o.length); so < o.length; so += BsEyeEveryM)
                {
                    var p = o.PointAt(so);
                    if (Dist(p) > BsEyeReachM) continue;
                    if (oi == e.index && so > r.s0 - 2f && so < r.s1 + 2f) continue;   // on the run itself
                    var t = o.TangentAt(so); var plus = new Vector2(-t.y, t.x);
                    LineModel.Extents(o, so, out float eM, out float eP);
                    float yRef = o.YAt(so);
                    float w = eM + eP;
                    for (int k = 0; k < (w > 9f ? 2 : 1); k++)
                    {
                        float lat = w > 9f ? (k == 0 ? -eM + 2.2f : eP - 2.2f) : 0.5f * (eP - eM);
                        var q = p + plus * lat;
                        float y = BsTop(q, yRef, 1.0f, out float yy) ? yy : yRef;
                        BsFacingCheck(new Vector3(q.x, y + 1f, q.y));
                        foreach (float h in BsEyeHeights)
                            into.Add(new BsEye { p = new Vector3(q.x, y + h, q.y), edge = oi, fwd = t, oneway = o.oneway, kind = 0 });
                    }
                }
            }
            void Thin(List<BsEye> from, int cap)
            {
                if (from.Count <= cap) { eyes.AddRange(from); return; }
                for (int k = 0; k < cap; k++) eyes.Add(from[(int)((long)k * from.Count / cap)]);
            }
            Thin(cross, BsEyesCross); Thin(other, BsEyesBeside);
            // beside the bridge: 25 and 60 m out from each side at three places of the chunk
            foreach (float f in new[] { 0.2f, 0.5f, 0.8f })
            {
                float s = Mathf.Lerp(c0, c1, f);
                var p = e.PointAt(s); var t = e.TangentAt(s); var plus = new Vector2(-t.y, t.x);
                float yDeck = e.YAt(s);
                foreach (float outM in new[] { -60f, -25f, 25f, 60f })
                {
                    var q = p + plus * outM;
                    if (!Physics.Raycast(new Vector3(q.x, yDeck + 4f, q.y), Vector3.down, out var hit, 80f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    eyes.Add(new BsEye { p = hit.point + Vector3.up * 1.6f, edge = -1, fwd = default, oneway = false, kind = 1 });
                }
            }
        }

        // ------------------------------------------------------------------ the sight lines
        /// <summary>A sight line that meets a BACK face first has looked through that piece only if it then runs on
        /// more than this before a face that faces the eye (or meets none): a one-sided face standing in the
        /// ground, or flat against another piece, is culled and what stands just behind it is drawn - nothing
        /// is seen through. And only the back of a deck's driving surface (the road on top, from below), of a
        /// barrier (the inside of a parapet) or of the structure (the inside of a girder or pier) counts: a
        /// one-sided concrete face (a closing face under a deck's edge, seen from under the deck) or a ground
        /// sheet met from behind is tallied apart (<see cref="bsOneSided"/>), not a bridge seen through.</summary>
        const float BsThroughM = 3f;
        static long bsOneSided;
        static int[] bsKind = new int[0]; static float[] bsBackAt = new float[0]; static byte[] bsBackMesh = new byte[0];
        static readonly List<int> bsPending = new List<int>(4096);

        static void BsCast(List<BsRay> rayList, List<BsEye> eyes, List<BsTarget> targets, List<BsSec> secs, Dictionary<long, BsFind> finds,
                           ref long rays, ref long seeRays, ref long backElsewhere)
        {
            int n = rayList.Count;
            var swCast = System.Diagnostics.Stopwatch.StartNew();
            if (bsKind.Length < n) { bsKind = new int[n + n / 4]; bsBackAt = new float[n + n / 4]; bsBackMesh = new byte[n + n / 4]; }
            var cmds = new NativeArray<RaycastCommand>(n, Allocator.TempJob);
            var hits = new NativeArray<RaycastHit>(n, Allocator.TempJob);
            try
            {
                // 1. the first face of either side
                var qp = new QueryParameters(~0, false, QueryTriggerInteraction.Ignore, true);
                for (int i = 0; i < n; i++)
                {
                    var ry = rayList[i];
                    var from = eyes[ry.eye].p;
                    cmds[i] = new RaycastCommand(from, (targets[ry.target].p - from) / ry.dT, qp, ry.dT + BsPastM);
                }
                RaycastCommand.ScheduleBatch(cmds, hits, 256).Complete();
                rays += n;
                bsPending.Clear();
                for (int i = 0; i < n; i++)
                {
                    var ry = rayList[i]; var tg = targets[ry.target];
                    int probeKind = tg.type == 2 ? 0 : tg.type == 0 ? BkEdge : tg.type == 1 ? BkRail : tg.type == 3 ? BkUnder : BkFill;
                    var hit = hits[i];
                    bsKind[i] = 0;
                    if (hit.normal == Vector3.zero) { bsKind[i] = probeKind; continue; }   // nothing at all: the probe is reached
                    bool back = false; byte mk = BmOther;
                    if (bsMeshes.TryGetValue(hit.colliderEntityId, out var m))
                    {
                        mk = m.kind;
                        int ti = hit.triangleIndex * 3;
                        if (ti >= 0 && ti + 2 < m.t.Length)
                        {
                            Vector3 a = m.v[m.t[ti]], b = m.v[m.t[ti + 1]], c = m.v[m.t[ti + 2]];
                            var dir = (tg.p - eyes[ry.eye].p) / ry.dT;
                            back = Vector3.Dot(Vector3.Cross(b - a, c - a), dir) > 0f;
                            if (back && mk == BmRoads && !BsDriving(m, ti)) mk = BmConcrete;
                        }
                    }
                    if (!back) { if (hit.distance >= ry.dT - 0.004f) bsKind[i] = probeKind; continue; }   // a face toward the eye: before the probe, or not
                    // a back face first: the renderer culls it - what does the eye see behind it? (2)
                    bsBackAt[i] = hit.distance; bsBackMesh[i] = mk;
                    bsPending.Add(i);
                }
                // 2. behind a back face: the first face TOWARD the eye on the same line
                if (bsPending.Count > 0)
                {
                    int m2 = bsPending.Count;
                    var cmds2 = new NativeArray<RaycastCommand>(m2, Allocator.TempJob);
                    var hits2 = new NativeArray<RaycastHit>(m2, Allocator.TempJob);
                    try
                    {
                        var qf = new QueryParameters(~0, false, QueryTriggerInteraction.Ignore, false);
                        for (int j = 0; j < m2; j++)
                        {
                            var ry = rayList[bsPending[j]];
                            var from = eyes[ry.eye].p;
                            cmds2[j] = new RaycastCommand(from, (targets[ry.target].p - from) / ry.dT, qf, ry.dT + BsPastM);
                        }
                        RaycastCommand.ScheduleBatch(cmds2, hits2, 256).Complete();
                        rays += m2;
                        for (int j = 0; j < m2; j++)
                        {
                            int i = bsPending[j];
                            var ry = rayList[i]; var tg = targets[ry.target];
                            int probeKind = tg.type == 2 ? 0 : tg.type == 0 ? BkEdge : tg.type == 1 ? BkRail : tg.type == 3 ? BkUnder : BkFill;
                            bool none = hits2[j].normal == Vector3.zero;
                            float dF = none ? float.MaxValue : hits2[j].distance;
                            bool through = none || dF - bsBackAt[i] > BsThroughM;
                            byte mk = bsBackMesh[i];
                            bool piece = mk == BmRoads || mk == BmBarriers || mk == BmStructure;
                            if (through && piece && bsBackAt[i] >= ry.dT - 3f)
                                bsKind[i] = mk == BmRoads ? BkBackRoad : mk == BmBarriers ? BkBackBarrier : BkBackStructure;
                            else
                            {
                                if (through) { if (piece) backElsewhere++; else bsOneSided++; }
                                if (none || dF >= ry.dT - 0.004f) bsKind[i] = probeKind;   // no face toward the eye before the probe
                            }
                        }
                    }
                    finally { cmds2.Dispose(); hits2.Dispose(); }
                }
                // 3. per (eye, section, column): the metres seen through
                int gEye = -1, gSec = -1, gCol = -99; float gM = 0f; int gKinds = 0, gRays = 0; Vector3 gAt = default; float gD = 0f, gElev = 0f; bool gAcross = false;
                void Commit()
                {
                    if (gRays == 0) return;
                    var sec = secs[gSec]; var eye = eyes[gEye];
                    // the opening as the eye sees it: an edge column's metres stand upright, a row across the deck lies flat
                    float seenM = gAcross ? gM * Mathf.Abs(Mathf.Sin(gElev)) : gM * Mathf.Abs(Mathf.Cos(gElev));
                    float mrad = 1000f * seenM / Mathf.Max(1f, gD);
                    long key = ((((long)sec.run.id << 3) | (uint)(gCol + 2)) << 20) | (uint)(sec.index + 100000);
                    if (!finds.TryGetValue(key, out var f)) finds[key] = f = new BsFind();
                    f.kinds |= gKinds; f.rays += gRays;
                    if (eye.kind == 0) { f.lane = true; if (mrad > f.laneMrad) f.laneMrad = mrad; }
                    if (mrad > f.mrad) { f.mrad = mrad; f.gapM = gM; f.eye = eye.p; f.at = gAt; f.eyeEdge = eye.edge; f.eyeKind = eye.kind; }
                }
                for (int i = 0; i < n; i++)
                {
                    var ry = rayList[i]; var tg = targets[ry.target];
                    if (ry.eye != gEye || tg.sec != gSec || tg.col != gCol)
                    {
                        Commit();
                        gEye = ry.eye; gSec = tg.sec; gCol = tg.col; gM = 0f; gKinds = 0; gRays = 0;
                    }
                    int kind = bsKind[i];
                    if (kind == 0) continue;
                    seeRays++;
                    gKinds |= kind; gRays++; gM += tg.w; gAt = tg.p; gD = ry.dT; gAcross = tg.type == 3;
                    gElev = Mathf.Asin(Mathf.Clamp((tg.p.y - eyes[ry.eye].p.y) / ry.dT, -1f, 1f));
                }
                Commit();
            }
            finally { cmds.Dispose(); hits.Dispose(); bsCastMs += swCast.Elapsed.TotalMilliseconds; }
        }

        // ------------------------------------------------------------------ S2 / S3: the ground and the roads, by height
        const int BgN = 1024;
        const float BgStep = CityMeshes.TileSize / BgN;
        static float[] bgGround, bgRoad; static byte[] bgFlag;

        static void BgTri(Vector3 a, Vector3 b, Vector3 c, bool ground, bool fan = false)
        {
            float minx = Mathf.Min(a.x, Mathf.Min(b.x, c.x)), maxx = Mathf.Max(a.x, Mathf.Max(b.x, c.x));
            float minz = Mathf.Min(a.z, Mathf.Min(b.z, c.z)), maxz = Mathf.Max(a.z, Mathf.Max(b.z, c.z));
            int i0 = Mathf.Max(0, Mathf.CeilToInt(minx / BgStep - 0.5f)), i1 = Mathf.Min(BgN - 1, Mathf.FloorToInt(maxx / BgStep - 0.5f));
            int j0 = Mathf.Max(0, Mathf.CeilToInt(minz / BgStep - 0.5f)), j1 = Mathf.Min(BgN - 1, Mathf.FloorToInt(maxz / BgStep - 0.5f));
            if (i0 > i1 || j0 > j1) return;
            float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
            if (Mathf.Abs(d) < 1e-7f) return;
            // a face seen from above only (Unity: clockwise from its front)
            if (Vector3.Cross(b - a, c - a).y <= 0f) return;
            float inv = 1f / d;
            for (int j = j0; j <= j1; j++)
            {
                float pz = (j + 0.5f) * BgStep;
                for (int i = i0; i <= i1; i++)
                {
                    float px = (i + 0.5f) * BgStep;
                    float w0 = ((b.z - c.z) * (px - c.x) + (c.x - b.x) * (pz - c.z)) * inv;
                    if (w0 < -1e-4f) continue;
                    float w1 = ((c.z - a.z) * (px - c.x) + (a.x - c.x) * (pz - c.z)) * inv;
                    if (w1 < -1e-4f) continue;
                    float w2 = 1f - w0 - w1;
                    if (w2 < -1e-4f) continue;
                    float y = w0 * a.y + w1 * b.y + w2 * c.y;
                    int k = j * BgN + i;
                    if (ground) { if (float.IsNaN(bgGround[k]) || y > bgGround[k]) bgGround[k] = y; }
                    else
                    {
                        // the road under drawn ground: judged surface by surface (a deck over a road is two)
                        float g = bgGround[k];
                        if (!float.IsNaN(g) && g > y + 0.03f) bgFlag[k] |= (byte)(g <= y + 3f ? (fan ? 4 : 1) : 2);
                        if (float.IsNaN(bgRoad[k]) || y > bgRoad[k]) bgRoad[k] = y;
                    }
                }
            }
        }

        static void BsGroundOrder(CityMeshes.TileMeshes tm, int tx, int tz)
        {
            if (bgGround == null) { bgGround = new float[BgN * BgN]; bgRoad = new float[BgN * BgN]; bgFlag = new byte[BgN * BgN]; }
            for (int i = 0; i < bgGround.Length; i++) { bgGround[i] = float.NaN; bgRoad[i] = float.NaN; }
            Array.Clear(bgFlag, 0, bgFlag.Length);
            if (tm.ground == null || tm.roads == null) return;
            {
                var v = tm.ground.vertices;
                for (int sm = 0; sm < tm.ground.subMeshCount; sm++)
                {
                    var s = tm.groundSlots != null && sm < tm.groundSlots.Length ? tm.groundSlots[sm] : CityMeshes.Slot.Ground;
                    if (s != CityMeshes.Slot.Ground && s != CityMeshes.Slot.Pavement && s != CityMeshes.Slot.MedianBed) continue;
                    var tr = tm.ground.GetTriangles(sm);
                    for (int q = 0; q + 2 < tr.Length; q += 3) BgTri(v[tr[q]], v[tr[q + 1]], v[tr[q + 2]], true);
                }
            }
            {
                var v = tm.roads.vertices;
                for (int sm = 0; sm < tm.roads.subMeshCount; sm++)
                {
                    var s = tm.roadSlots != null && sm < tm.roadSlots.Length ? tm.roadSlots[sm] : CityMeshes.Slot.Concrete;
                    if (s < CityMeshes.Slot.RoadFirst || s >= CityMeshes.Slot.Sidewalk) continue;   // the driving surfaces
                    bool fan = CityMeshes.RoadSlot((int)s, out int prof, out _) && prof == CityMeshes.JunctionProfile;   // a junction's fan, or a lot (one slot)
                    var tr = tm.roads.GetTriangles(sm);
                    for (int q = 0; q + 2 < tr.Length; q += 3) BgTri(v[tr[q]], v[tr[q + 1]], v[tr[q + 2]], false, fan);
                }
            }
            const float cellA = BgStep * BgStep;
            double s2 = 0, s2fan = 0, s2deep = 0, s3 = 0; float s2x = float.NaN, s2z = 0f, s2d = 0f, s3x = float.NaN, s3z = 0f;
            // road on top here? ground on top here (at the road's own level beside it)?
            bool In(int i, int j) => i >= 0 && j >= 0 && i < BgN && j < BgN;
            bool RoadTop(int i, int j) { int k = j * BgN + i; return !float.IsNaN(bgRoad[k]) && (float.IsNaN(bgGround[k]) || bgRoad[k] >= bgGround[k] - 0.03f); }
            bool GroundTop(int i, int j, float y)
            {
                if (i < 0 || j < 0 || i >= BgN || j >= BgN) return false;
                int k = j * BgN + i;
                if (float.IsNaN(bgGround[k]) || Mathf.Abs(bgGround[k] - y) > 0.5f) return false;
                return float.IsNaN(bgRoad[k]) || bgGround[k] > bgRoad[k] + 0.03f;
            }
            for (int j = 0; j < BgN; j++)
                for (int i = 0; i < BgN; i++)
                {
                    int k = j * BgN + i;
                    if ((bgFlag[k] & 1) != 0)
                    {
                        s2 += cellA;
                        float dep = bgGround[k] - (float.IsNaN(bgRoad[k]) ? bgGround[k] : bgRoad[k]);
                        if (float.IsNaN(s2x) || dep > s2d) { s2x = (i + 0.5f) * BgStep; s2z = (j + 0.5f) * BgStep; s2d = dep; }
                    }
                    else if ((bgFlag[k] & 4) != 0) s2fan += cellA;
                    else if ((bgFlag[k] & 2) != 0) s2deep += cellA;
                    if (!RoadTop(i, j)) continue;
                    float y = bgRoad[k];
                    // a strip under 1 m wide (up to 3 cells) between ground on top, along x or along z
                    bool sliver = false;
                    for (int axis = 0; axis < 2 && !sliver; axis++)
                    {
                        int di = axis == 0 ? 1 : 0, dj = 1 - di;
                        int lo = 0, hi = 0;
                        while (lo < 3 && In(i - di * (lo + 1), j - dj * (lo + 1)) && RoadTop(i - di * (lo + 1), j - dj * (lo + 1))) lo++;
                        while (hi < 3 && In(i + di * (hi + 1), j + dj * (hi + 1)) && RoadTop(i + di * (hi + 1), j + dj * (hi + 1))) hi++;
                        if (lo + hi + 1 > 3) continue;
                        sliver = GroundTop(i - di * (lo + 1), j - dj * (lo + 1), y) && GroundTop(i + di * (hi + 1), j + dj * (hi + 1), y);
                    }
                    if (sliver) { s3 += cellA; if (float.IsNaN(s3x)) { s3x = (i + 0.5f) * BgStep; s3z = (j + 0.5f) * BgStep; } }
                }
            bsS2M2 += s2; bsS2FanM2 += s2fan; bsS2DeepM2 += s2deep; bsS3M2 += s3;
            if (s2 > 0) bsS2Tiles++;
            if (s3 > 0) bsS3Tiles++;
            var o = tm.origin;
            if (s2 > 0 || s3 > 0 || s2deep > 0 || s2fan > 0)
                bsGroundCsv.AppendLine(string.Format(BsI, "{0},{1},{2:0.00},{3:0.00},{4:0.00},{5},{6},{7:0.00},{8},{9},{10:0.00}", tx, tz, s2, s2deep, s3,
                    float.IsNaN(s2x) ? "" : (o.x + s2x).ToString("0.0", BsI), float.IsNaN(s2x) ? "" : (o.z + s2z).ToString("0.0", BsI), s2d,
                    float.IsNaN(s3x) ? "" : (o.x + s3x).ToString("0.0", BsI), float.IsNaN(s3x) ? "" : (o.z + s3z).ToString("0.0", BsI), s2fan));
        }
    }
}
