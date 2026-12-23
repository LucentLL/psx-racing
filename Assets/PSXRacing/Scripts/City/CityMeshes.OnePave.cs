using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// ROADS-1220, stage 1 of the junction overhaul: ONE PAVEMENT (baked into the tiles; default ON since 12-20 19:00,
    /// PSX_CITY_ONEPAVE=0 = the roads of PC133, mesh for mesh; the fault census, Editor/CityRefSpots.FaultCensus.cs, is its proof).
    ///
    /// THE SEAM WELD. Every driving sheet of a tile (ribbon columns, junction fans and fills, gores, decks, lots in the
    /// fans' slot) is laid by its own emitter with its own vertices; where two of them meet, one side's edge usually runs
    /// past vertices only the other side has (a ribbon's end row of paint columns against a fan's mouth chord; a dash's
    /// ends against the plain column beside it; a span's end against a longer span). Those T-vertices are the hairlines:
    /// the two edges are not the same line to the rasteriser. After every emitter has run and before the closing pass,
    /// the sheets are taken as ONE surface:
    ///   1. vertices within 0.5 mm in plan and 5 mm in height become one position (the first laid);
    ///   2. every edge only one triangle uses is walked: a vertex of another open edge lying on it (3 mm in plan, 6 mm in
    ///      height, not at its ends) splits its triangle there, the new vertex AT that position, its UV the edge's own;
    ///   3. again until nothing splits (a triangle takes one edge a pass), three passes at most.
    /// No sheet is moved more than the tolerance, no texture mapping changes, no height changes; the collider is the same
    /// surface in more triangles. What it cannot close: two sheets that lap or stand apart by more than 3 mm, and a seam
    /// on a tile border (the other tile's vertices are not in this build).
    /// </summary>
    public static partial class CityMeshes
    {
        public static bool OnePaveOn = System.Environment.GetEnvironmentVariable("PSX_CITY_ONEPAVE") == "1";   // default OFF since 2026-12-20 23:40: ROADS-1C verdict "safe to bake: NO" (paint kept exactly = seams back, +87 % triangles)
        /// <summary>After flipping <see cref="OnePaveOn"/> in an editor tool: forget what was solved with the other value.</summary>
        public static void OnePaveReset()
        {
            JunctionSurfaces.Reset(); surfFrom = null; surfTrims = null; rsFresh = null;
        }


        // ------------------------------------------------------------------
        //  ONE SURFACE (the same switch). Asphalt was drawn from each road's own profile texture: 256 texels across that
        //  road's width and 64 along 12.19 m, so a grain 4.7 cm wide and 19 cm long lying along THAT road, with the paint
        //  columns in the same texture (a pavement strip's edge sampled the paint texel beside it: the hairline beside and
        //  between dashes), and junction fans from a third texture on the world plane at 19 cm a texel. Every join of two
        //  roads, of a road and a fan, of a strip and a full-width quad showed as a change of grain. With the switch on an
        //  asphalt span's plain pavement goes into the plain slab's slot of its own surface (new / old asphalt) on the
        //  world plane, as the fans, gores and lots already are; only the painted lines stay strips of the profile's
        //  texture; and that slot's UVs are scaled so its texels are 4.7 cm square (OpGrainScale: 3.05 m a repeat; the
        //  texture is white noise, no joint to repeat). Concrete (decks, structure) keeps its own mapping: its joints run
        //  across each road.
        // ------------------------------------------------------------------
        /// <summary>The plain slab's bucket the span under way lays its pavement in (null: the old way, the profile's own texels).</summary>
        static Bucket opPlain;
        static bool opStripPlain, opLapA = true, opLapB = true;
        public const float OpGrainScale = 4f;
        /// <summary>Spans of a clipped branch laid in their host's surface since the editor started.</summary>
        public static int OpBranchSpans, OpBranchNoLines;
        /// <summary>(ROADS-1B) Triangles of the junction-slab slots a rail yard's cut would have taken inside the roads' plan, put back, since the editor started.</summary>
        public static long OpYardKeptTris;
        /// <summary>(ROADS-1B, tools) yards whose slab cut ran with ONEPAVE (x, z of the first yard band, triangles kept) and
        /// level crossings (x, z, 0), at most 64 each, since the editor started.</summary>
        public static readonly List<Vector3> OpYardSpots = new List<Vector3>(), OpCrossSpots = new List<Vector3>();
        static void OpYardNote(List<CityRail.Band> bands, long kept)
        {
            if (OpYardSpots.Count >= 64) return;
            foreach (var b in bands) if (b.yard)
            {
                var c = (b.a + b.b + b.c + b.d) * 0.25f;
                foreach (var s in OpYardSpots) if ((new Vector2(s.x, s.y) - c).sqrMagnitude < 2500f) { if (kept > s.z) OpYardSpots[OpYardSpots.IndexOf(s)] = new Vector3(s.x, s.y, kept); return; }
                OpYardSpots.Add(new Vector3(c.x, c.y, kept)); return;
            }
        }
        static void OpCrossNote(List<CityRail.Band> bands)
        {
            if (OpCrossSpots.Count >= 64 || bands == null) return;
            foreach (var b in bands)
            {
                var c = (b.a + b.b + b.c + b.d) * 0.25f; bool near = false;
                foreach (var s in OpCrossSpots) if ((new Vector2(s.x, s.y) - c).sqrMagnitude < 10000f) { near = true; break; }
                if (!near) OpCrossSpots.Add(new Vector3(c.x, c.y, 0f));
                if (OpCrossSpots.Count >= 64) return;
            }
        }
        /// <summary>PSX_CITY_ONEPAVE_BRANCH=1 (default OFF, NOT part of the first cut): two rules for a branch clipped onto its
        /// host - it wears the host's surface while it lies against it, and a two-way one paints no line there. Tried on
        /// 12-20 and taken out of the default: at a roundabout the host's dark asphalt then reaches out along every arm
        /// in a wedge, and a long shallow branch loses its lines for 30 m. They need the junction's outline (stage 2).</summary>
        public static bool OpBranchOn = System.Environment.GetEnvironmentVariable("PSX_CITY_ONEPAVE_BRANCH") == "1";
        /// <summary>A column span's 2 mm reach past its section (ColumnOverlapM): with the switch on only at an end whose next
        /// span is another tile's (no weld across a tile border); inside a tile the spans end ON the section and the weld
        /// gives the two rows one set of vertices.</summary>
        /// (ROADS-1B) NO LAP AT A TILE BORDER EITHER: both tiles lay their span's end row from the SAME section (the same
        /// world point, lateral cuts and height, computed from the same edge), so the two rows are one row of vertices; the
        /// 2 mm reach made every marked road's border joint a 4 mm lap of the same texels (census b and h at 81 % of border
        /// places). PSX_CITY_ONEPAVE_BORDERLAP=1: the stage-1 lap (A/B only).
        static readonly bool OpBorderLap = System.Environment.GetEnvironmentVariable("PSX_CITY_ONEPAVE_BORDERLAP") == "1";
        static Vector2 OpAlong(bool atA, Vector2 along) =>
            !OnePaveOn ? (atA ? -along : along) : !OpBorderLap ? Vector2.zero : atA ? (opLapA ? -along : Vector2.zero) : (opLapB ? along : Vector2.zero);
        static bool OpMine(CityMap.Edge e, float s0, float s1, Vector2 min, Vector2 max)
        {
            var mid = e.PointAt((s0 + s1) * 0.5f);
            return mid.x >= min.x && mid.x < max.x && mid.y >= min.y && mid.y < max.y;
        }
        /// <summary>A quad of plain pavement on the world plane (the fans' mapping: 12 m a repeat before OnePaveGrain).</summary>
        static void OpPlainQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            Vector2 U(Vector3 p) => new Vector2((p.x + tileOrigin.x) / 12f, (p.z + tileOrigin.z) / 12f);
            opPlain.Quad(a, b, c, d, U(a), U(b), U(c), U(d));
        }
        // ------------------------------------------------------------------
        //  (ROADS-1C) PAINT INVARIANCE. The switch changes the plain asphalt and NOTHING painted: where PC133 drew a span as
        //  one full-width quad (OpFullColumns) or a run of the texture at its own U (OpIdentRegion), the same quad / strip is
        //  cut at the texture's paint columns: each column is drawn as PC133 drew it (the same corners on the quad's edges, the
        //  same U, V and texels, a broken line's dashes on the texture's own rows), the paint-free columns between go to the
        //  plain slab (the one surface). The census tool RunPaintInvariance compares the two at 1 cm.
        // ------------------------------------------------------------------
        static LineModel.Layout opTexNow;
        /// <summary>(ROADS-1C) The span under way's profile has a freeway's milled shoulder rumble strips in its texture (the
        /// texture builder: Motorway, shoulder 0.8 m or more): its two bands in U, kept as texture columns (they are not plain
        /// pavement; the one surface had dropped them: I-277's shoulders lost their rumble strips).</summary>
        static bool opRumbleNow; static float opRu0, opRu1, opRu2, opRu3;
        static void OpRumbleOf(Bucket bk)
        {
            opRumbleNow = false;
            int slot = System.Array.IndexOf(buckets, bk);
            if (!BridgeDetailOn || slot < 0 || !RoadSlot(slot, out int prof, out _) || prof < 0 || prof >= RoadProfiles.Count) return;
            var pr = RoadProfiles.All[prof]; if (pr.kind != RoadProfiles.Kind.Motorway || pr.shl < 0.8f) return;
            float t = pr.Width; opRumbleNow = true;
            opRu0 = (pr.shl - 0.55f) / t; opRu1 = (pr.shl - 0.15f) / t; opRu2 = (t - pr.shr + 0.15f) / t; opRu3 = (t - pr.shr + 0.55f) / t;
        }
        static readonly List<(float lo, float hi, bool dash)> opCols = new List<(float, float, bool)>(16);

        /// <summary>The texture's paint columns in U (lo, hi), low U first; dash = a broken line's column.</summary>
        static void OpColumns(LineModel.Layout tex)
        {
            opCols.Clear(); float tw = tex.texW;
            for (int j = 0; j < tex.m.Length; j++)
                opCols.Add((tex.x0[j] / tw, (tex.x1[j] + 1) / tw, tex.kind[j] == LineModel.KWhiteDash || tex.kind[j] == LineModel.KYellowDash));
            if (opRumbleNow) { opCols.Add((opRu0, opRu1, false)); opCols.Add((opRu2, opRu3, false)); }
            opCols.Sort((a, b) => a.lo.CompareTo(b.lo));
        }

        /// <summary>The broken line's pieces between v0 and v1: paint on the first quarter of each repeat (the texture's rows).</summary>
        static void OpDashBreaks(float v0, float v1)
        {
            float vLo = Mathf.Min(v0, v1), vHi = Mathf.Max(v0, v1);
            breaks.Clear(); breaks.Add(0f);
            if (vHi - vLo > 1e-5f)
                for (float k = Mathf.Floor(vLo); k <= vHi; k += 1f)
                    for (int q = 0; q < 2; q++)
                    {
                        float vb = k + (q == 0 ? 0f : 0.25f);
                        if (vb > vLo + 1e-5f && vb < vHi - 1e-5f) breaks.Add((vb - v0) / (v1 - v0));
                    }
            breaks.Add(1f); breaks.Sort();
        }

        /// <summary>PC133's full-width quad (A.L, B.L, B.R, A.R; U 1 at L, 0 at R) cut at its paint columns.</summary>
        static bool opFullLast;
        static int OpFullColumns(Bucket bk, in Section A, in Section B, LineModel.Layout tex, float v0, float v1)
        {
            opFullLast = true;
            OpColumns(tex);
            Vector3 AL = A.L, AR = A.R, BL = B.L, BR = B.R;
            Vector3 QA(float u) => Vector3.Lerp(AR, AL, u);
            Vector3 QB(float u) => Vector3.Lerp(BR, BL, u);
            int quads = 0; float uPrev = 0f;
            void Plain(float u0, float u1) { if (u1 - u0 > 1e-6f) { OpPlainQuad(QA(u1), QB(u1), QB(u0), QA(u0)); quads++; } }
            foreach (var c in opCols)
            {
                float lo = Mathf.Max(c.lo, uPrev), hi = Mathf.Min(c.hi, 1f); if (hi <= lo) continue;
                Plain(uPrev, lo);
                if (!c.dash) { bk.Quad(QA(hi), QB(hi), QB(lo), QA(lo), new Vector2(hi, v0), new Vector2(hi, v1), new Vector2(lo, v1), new Vector2(lo, v0)); quads++; }
                else
                {
                    OpDashBreaks(v0, v1);
                    for (int i = 0; i + 1 < breaks.Count; i++)
                    {
                        float ta = breaks[i], tb = breaks[i + 1]; if (tb - ta < 1e-5f) continue;
                        float va = Mathf.Lerp(v0, v1, ta), vb = Mathf.Lerp(v0, v1, tb), vm = 0.5f * (va + vb);
                        Vector3 a = Vector3.Lerp(QA(hi), QB(hi), ta), b = Vector3.Lerp(QA(hi), QB(hi), tb), cc = Vector3.Lerp(QA(lo), QB(lo), tb), d = Vector3.Lerp(QA(lo), QB(lo), ta);
                        if (vm - Mathf.Floor(vm) < 0.25f) bk.Quad(a, b, cc, d, new Vector2(hi, va), new Vector2(hi, vb), new Vector2(lo, vb), new Vector2(lo, va));
                        else OpPlainQuad(a, b, cc, d);
                        quads++;
                    }
                }
                uPrev = hi;
            }
            Plain(uPrev, 1f);
            return quads;
        }

        /// <summary>PC133's identity strip (from..to, U = (plus - lat) / W, a strip of Strip's own corners) cut at the paint columns.</summary>
        static int OpIdentRegion(Bucket bk, in Section A, in Section B, float lLA, float lRA, float lLB, float lRB,
                                 float fromA, float fromB, float toA, float toB, float plus, float W, float v0, float v1)
        {
            OpColumns(opTexNow);
            // boundaries in lat (a column [lo, hi] in U is [plus - hi W, plus - lo W] in lat)
            var bs = new List<(float lat, int col)>(opCols.Count * 2 + 2);
            float lo0 = Mathf.Min(fromA, fromB), hi0 = Mathf.Max(toA, toB);
            bs.Add((lo0, -1)); bs.Add((hi0, -1));
            for (int j = 0; j < opCols.Count; j++)
            {
                float a = plus - opCols[j].hi * W, b = plus - opCols[j].lo * W;
                if (a > lo0 && a < hi0) bs.Add((a, -1));
                if (b > lo0 && b < hi0) bs.Add((b, -1));
            }
            bs.Sort((x, y) => x.lat.CompareTo(y.lat));
            int n = 0;
            for (int k = 0; k + 1 < bs.Count; k++)
            {
                float l0 = bs[k].lat, l1 = bs[k + 1].lat; if (l1 - l0 < 1e-5f) continue;
                float aL = Mathf.Clamp(l0, fromA, toA), aR = Mathf.Clamp(l1, fromA, toA), bL = Mathf.Clamp(l0, fromB, toB), bR = Mathf.Clamp(l1, fromB, toB);
                if (aR - aL < 1e-5f && bR - bL < 1e-5f) continue;
                float um = (plus - 0.5f * (l0 + l1)) / W; int col = -1;
                for (int j = 0; j < opCols.Count; j++) if (um > opCols[j].lo && um < opCols[j].hi) { col = j; break; }
                float uL = (plus - aL) / W, uR = (plus - aR) / W;
                if (col < 0) { opStripPlain = true; Strip(bk, A, B, lLA, lRA, lLB, lRB, aL, bL, aR, bR, uL, uR, v0, v1); opStripPlain = false; }
                else if (!opCols[col].dash) Strip(bk, A, B, lLA, lRA, lLB, lRB, aL, bL, aR, bR, uL, uR, v0, v1);
                else StripDashed(bk, A, B, lLA, lRA, lLB, lRB, aL, bL, aR, bR, uL, uR, uL, uR, v0, v1, false);
                n++;
            }
            return n;
        }

        /// <summary>Before the roads mesh is made: the asphalt slab slots' texels square at the ribbons' old across-road size.</summary>
        static void OnePaveGrain()
        {
            for (int sf = (int)Surface.AsphaltNew; sf <= (int)Surface.AsphaltOld; sf++)
            {
                var bk = buckets[(int)SlotOf(JunctionProfile, (Surface)sf)];
                for (int i = 0; i < bk.uv.Count; i++) bk.uv[i] *= OpGrainScale;
            }
        }

        const float OpSameM = 0.0005f, OpSameYM = 0.005f, OpOnEdgeM = 0.003f, OpOnEdgeYM = 0.006f, OpGridM = 0.5f;
        /// <summary>The last tile's weld: vertices moved onto another, triangles split, vertices added, passes, ms; and since the editor started.</summary>
        public static int OpSnapped, OpSplitTris, OpNewVerts, OpPasses; public static double OpMs;
        public static long OpTotalSplits, OpTotalNewVerts, OpTotalSnapped; public static double OpTotalMs; public static int OpTiles;

        static readonly List<Bucket> opSheets = new List<Bucket>(96);
        static readonly Dictionary<long, int> opCell = new Dictionary<long, int>(1 << 15);
        static readonly List<Vector3> opPos = new List<Vector3>(1 << 15);
        static readonly List<int> opNext = new List<int>(1 << 15);
        static readonly Dictionary<long, long> opEdge = new Dictionary<long, long>(1 << 16);
        static readonly Dictionary<long, List<int>> opGrid = new Dictionary<long, List<int>>(1 << 12);
        static readonly Stack<List<int>> opPool = new Stack<List<int>>();
        static readonly List<(float t, int id)> opCuts = new List<(float, int)>(16);
        static readonly HashSet<long> opDone = new HashSet<long>();
        static int[] opId = new int[1 << 15]; static int[] opStamp = new int[1 << 15]; static int opStampNow;
        static bool[] opInGrid = new bool[1 << 15];

        /// <summary>(LINEFIX-4) How near two corners are one point, and the search cell (twice that).</summary>
        static float opSame = OpSameM, opCellM = 2f * OpSameM;
        static int OpCanon(Vector3 p)
        {
            double fx = p.x / opCellM, fz = p.z / opCellM;
            int cx0 = (int)System.Math.Floor(fx - 0.5), cz0 = (int)System.Math.Floor(fz - 0.5);
            for (int dx = 0; dx <= 1; dx++)
                for (int dz = 0; dz <= 1; dz++)
                {
                    long key = ((long)(cx0 + dx + (1 << 20)) << 22) | (uint)(cz0 + dz + (1 << 20));
                    if (!opCell.TryGetValue(key, out int id)) continue;
                    for (; id >= 0; id = opNext[id])
                    {
                        var q = opPos[id];
                        if (Mathf.Abs(q.x - p.x) <= opSame && Mathf.Abs(q.z - p.z) <= opSame && Mathf.Abs(q.y - p.y) <= OpSameYM) return id;
                    }
                }
            long k0 = ((long)((int)System.Math.Floor(fx) + (1 << 20)) << 22) | (uint)((int)System.Math.Floor(fz) + (1 << 20));
            int nid = opPos.Count; opPos.Add(p); opNext.Add(opCell.TryGetValue(k0, out int old) ? old : -1); opCell[k0] = nid;
            return nid;
        }

        /// <summary>The tile's driving sheets welded into one surface (see the class summary). Before the closing pass.</summary>
        static void OnePaveWeld()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            OpSnapped = OpSplitTris = OpNewVerts = OpPasses = 0;
            opSheets.Clear();
            for (int s = 0; s < (int)Slot.COUNT; s++) if (RoadSlot(s, out _, out _) && buckets[s].t.Count > 0) opSheets.Add(buckets[s]);
            if (LineFix4On && !OnePaveOn) LfLotFlags();
            if (opSheets.Count > 0)
            {
                // (LINEFIX-4) until nothing is left to cut (a triangle takes one side a pass: three were not enough beside a slab cut
                // by painted lines), and only then the edges still open that stand a crack apart from one facing them
                bool lf4 = LineFix4On && !OnePaveOn; lfZipNow = false;
                for (int pass = 0; pass < (lf4 ? 8 : 3); pass++) { OpPasses++; if (OnePaveWeldPass(pass == 0) == 0) break; }
                if (lf4) { lfZipNow = true; for (int pass = 0; pass < 5; pass++) { OpPasses++; if (OnePaveWeldPass(pass == 0) == 0) break; } lfZipNow = false;
                    if (LfFillGaps() > 0) for (int pass = 0; pass < 6; pass++) { OpPasses++; if (OnePaveWeldPass(pass == 0) == 0) break; } }
            }
            OpMs = sw.Elapsed.TotalMilliseconds;
            OpTotalSplits += OpSplitTris; OpTotalNewVerts += OpNewVerts; OpTotalSnapped += OpSnapped; OpTotalMs += OpMs; OpTiles++;
        }

        /// <summary>(ROADSALL-14) PSX_CITY_RA_NEEDLE=0: triangles nobody sees count as neighbours again (a comparison); acts only with LINEFIX4.</summary>
        static readonly bool RaNeedleOn = System.Environment.GetEnvironmentVariable("PSX_CITY_RA_NEEDLE") != "0";
        /// <summary>Such triangles the weld met, counted every pass, since the editor started (tools).</summary>
        public static long RaNeedles;
        static bool RaUnseen(Vector3 a, Vector3 b, Vector3 c) { var n = Vector3.Cross(b - a, c - a); return n.y <= 0f || n.y * n.y < 0.25f * n.sqrMagnitude; }
        /// <summary>(ROADSALL-14) scanOnly: the points and the open edges (opId, opPos, opEdge) as the sheets stand now, nothing cut.</summary>
        static int OnePaveWeldPass(bool snap, bool scanOnly = false)
        {
            opCell.Clear(); opPos.Clear(); opNext.Clear(); opEdge.Clear(); opDone.Clear();
            bool lf4 = LineFix4On && !OnePaveOn;
            opSame = lf4 ? Lf4SameM : OpSameM; opCellM = 2f * opSame;
            foreach (var l in opGrid.Values) { l.Clear(); opPool.Push(l); }
            opGrid.Clear();
            int total = 0; foreach (var b in opSheets) total += b.v.Count;
            if (opId.Length < total) opId = new int[total + total / 2];
            // 1. one position for vertices that are one point
            int off = 0;
            for (int bi = 0; bi < opSheets.Count; bi++)
            {
                var bk = opSheets[bi];
                for (int i = 0; i < bk.v.Count; i++) opId[off + i] = -1;
                for (int i = 0; i + 2 < bk.t.Count; i += 3)
                {
                    Vector3 a = bk.v[bk.t[i]], b = bk.v[bk.t[i + 1]], c = bk.v[bk.t[i + 2]];
                    var n = Vector3.Cross(b - a, c - a);
                    if (n.y * n.y < 0.25f * n.sqrMagnitude) continue;   // a lying sheet only
                    for (int k = 0; k < 3; k++)
                    {
                        int vi = bk.t[i + k]; if (opId[off + vi] >= 0) continue;
                        int id = OpCanon(bk.v[vi]); opId[off + vi] = id;
                        if (snap && bk.v[vi] != opPos[id]) { bk.v[vi] = opPos[id]; OpSnapped++; }
                    }
                }
                off += bk.v.Count;
            }
            // 2. the edges one triangle uses
            off = 0;
            for (int bi = 0; bi < opSheets.Count; bi++)
            {
                var bk = opSheets[bi];
                for (int i = 0; i + 2 < bk.t.Count; i += 3)
                {
                    int ia = opId[off + bk.t[i]], ib = opId[off + bk.t[i + 1]], ic = opId[off + bk.t[i + 2]];
                    if (ia < 0 || ib < 0 || ic < 0 || ia == ib || ib == ic || ia == ic) continue;
                    // (ROADSALL-14) with LINEFIX4 a triangle nobody sees (face down, or three corners on one line) is no neighbour: it closed the
                    // edge it shares, and the sheet that is seen there was never cut at its real neighbour's corner; the passes cut the needle
                    // itself instead, again and again. (A thin one that lies face up does close its edges: leaving those out opened more)
                    if (lf4 && RaNeedleOn && RaUnseen(bk.v[bk.t[i]], bk.v[bk.t[i + 1]], bk.v[bk.t[i + 2]])) { RaNeedles++; continue; }
                    for (int e = 0; e < 3; e++)
                    {
                        int u = e == 0 ? ia : e == 1 ? ib : ic, v = e == 0 ? ib : e == 1 ? ic : ia;
                        long key = ((long)Mathf.Min(u, v) << 32) | (uint)Mathf.Max(u, v);
                        opEdge[key] = opEdge.ContainsKey(key) ? -1L : ((long)bi << 40) | ((long)i << 2) | (uint)e;
                    }
                }
                off += bk.v.Count;
            }
            if (scanOnly) return 0;
            // (LINEFIX-4) the vertices the NEXT TILE has on the rows the two share: an open edge here is split at them too
            int nReal = opPos.Count;
            if (LineFix4On && !OnePaveOn) foreach (var gp in lfGhost) OpCanon(gp);
            int np = opPos.Count;
            if (opStamp.Length < np) { opStamp = new int[np + np / 2]; opInGrid = new bool[np + np / 2]; opStampNow = 0; }
            else System.Array.Clear(opInGrid, 0, np);
            // the open edges' end vertices, by half-metre cell
            if (lf4) { if (lfN1.Length < np) { lfN1 = new Vector2[np + np / 2]; lfN2 = new Vector2[np + np / 2]; } System.Array.Clear(lfN1, 0, np); System.Array.Clear(lfN2, 0, np); }
            foreach (var kv in opEdge)
            {
                if (kv.Value < 0) continue;
                if (lf4)
                {
                    // (LINEFIX-4) which way each open edge faces, kept at both its ends (at most two edges a vertex)
                    int zb = (int)(kv.Value >> 40), zt = (int)((kv.Value >> 2) & 0x3fffffffffL), ze = (int)(kv.Value & 3); var zk = opSheets[zb];
                    var zn = LfOut(zk.v[zk.t[zt + ze]], zk.v[zk.t[zt + (ze + 1) % 3]], zk.v[zk.t[zt + (ze + 2) % 3]]);
                    for (int end = 0; end < 2; end++) { int id = end == 0 ? (int)(kv.Key >> 32) : (int)(kv.Key & 0xffffffff); if (lfN1[id] == Vector2.zero) lfN1[id] = zn; else lfN2[id] = zn; }
                }
                for (int end = 0; end < 2; end++)
                {
                    int id = end == 0 ? (int)(kv.Key >> 32) : (int)(kv.Key & 0xffffffff);
                    if (opInGrid[id]) continue;
                    opInGrid[id] = true;
                    var p = opPos[id];
                    long gk = ((long)(Mathf.FloorToInt(p.x / OpGridM) + (1 << 20)) << 22) | (uint)(Mathf.FloorToInt(p.z / OpGridM) + (1 << 20));
                    if (!opGrid.TryGetValue(gk, out var l)) opGrid[gk] = l = opPool.Count > 0 ? opPool.Pop() : new List<int>(8);
                    l.Add(id);
                }
            }
            for (int id = nReal; id < np; id++)
            {
                opInGrid[id] = true; var p = opPos[id];
                long gk = ((long)(Mathf.FloorToInt(p.x / OpGridM) + (1 << 20)) << 22) | (uint)(Mathf.FloorToInt(p.z / OpGridM) + (1 << 20));
                if (!opGrid.TryGetValue(gk, out var l)) opGrid[gk] = l = opPool.Count > 0 ? opPool.Pop() : new List<int>(8);
                l.Add(id);
            }
            // 3. an open edge that runs past another open edge's vertex is split there
            int splits = 0;
            foreach (var kv in opEdge)
            {
                if (kv.Value < 0) continue;
                int bi = (int)(kv.Value >> 40), ti = (int)((kv.Value >> 2) & 0x3fffffffffL), e = (int)(kv.Value & 3);
                long triKey = ((long)bi << 40) | (uint)ti;
                if (opDone.Contains(triKey)) continue;
                var bk = opSheets[bi];
                int i0 = bk.t[ti + e], i1 = bk.t[ti + (e + 1) % 3], i2 = bk.t[ti + (e + 2) % 3];
                Vector3 A = bk.v[i0], B = bk.v[i1];
                float dx = B.x - A.x, dz = B.z - A.z, len2 = dx * dx + dz * dz; if (len2 < 0.004f * 0.004f) continue;
                float len = Mathf.Sqrt(len2);
                int idA = (int)(kv.Key >> 32), idB = (int)(kv.Key & 0xffffffff);
                opCuts.Clear(); var lfN = lf4 ? LfOut(A, B, bk.v[i2]) : Vector2.zero;
                if (++opStampNow > 2000000000) { System.Array.Clear(opStamp, 0, opStamp.Length); opStampNow = 1; }
                int steps = Mathf.Max(1, Mathf.CeilToInt(len / OpGridM));
                for (int s = 0; s <= steps; s++)
                {
                    float f = (float)s / steps; float px = A.x + dx * f, pz = A.z + dz * f;
                    int gx = Mathf.FloorToInt(px / OpGridM), gz = Mathf.FloorToInt(pz / OpGridM);
                    for (int ox = -1; ox <= 1; ox++)
                        for (int oz = -1; oz <= 1; oz++)
                        {
                            long gk = ((long)(gx + ox + (1 << 20)) << 22) | (uint)(gz + oz + (1 << 20));
                            if (!opGrid.TryGetValue(gk, out var l)) continue;
                            for (int q = 0; q < l.Count; q++)
                            {
                                int id = l[q]; if (id == idA || id == idB || opStamp[id] == opStampNow) continue;
                                opStamp[id] = opStampNow;
                                var P = opPos[id];
                                float t = ((P.x - A.x) * dx + (P.z - A.z) * dz) / len2;
                                if (t * len < 0.002f || (1f - t) * len < 0.002f) continue;
                                float ex = A.x + dx * t - P.x, ez = A.z + dz * t - P.z;
                                // (LINEFIX-4) up to 3 cm off, where the vertex is the end of an open edge that FACES this one: the crack
                                // (or the thumb-wide lap) between two sheets laid along each other is closed on one line
                                bool apart = ex * ex + ez * ez > OpOnEdgeM * OpOnEdgeM, high = Mathf.Abs(A.y + (B.y - A.y) * t - P.y) > OpOnEdgeYM;
                                if ((apart || high) && !(lfZipNow && LfZips(id, nReal, lfN, ex, ez, A.y + (B.y - A.y) * t - P.y, t * len, (1f - t) * len, A, B, bk.v[i2], P))) continue;
                                opCuts.Add((t, id));
                            }
                        }
                }
                if (opCuts.Count == 0) continue;
                opCuts.Sort((p, q) => p.t.CompareTo(q.t));
                opDone.Add(triKey);
                Vector2 uA = bk.uv[i0], uB = bk.uv[i1];
                int prev = i0;
                for (int c = 0; c < opCuts.Count; c++)
                {
                    int ni = bk.v.Count; float t = opCuts[c].t;
                    var cutP = opPos[opCuts[c].id];
                    // (LINEFIX-3) on today's roads (laps kept) a vertex standing OFF the edge - a lapped piece's corner 2 mm past
                    // its section - is not pulled into it: the edge is split ON itself, so it never bends away from its neighbour
                    if (LineFixOn && !OnePaveOn && !LineFixLapsOff) { var onE = Vector3.LerpUnclamped(A, B, t); if ((new Vector2(onE.x - cutP.x, onE.z - cutP.z)).sqrMagnitude > OpSameM * OpSameM) cutP = onE; }
                    bk.v.Add(cutP); bk.uv.Add(Vector2.LerpUnclamped(uA, uB, t)); if (lf4) lfLot[bi].Add(lfLot[bi][i0] || lfLot[bi][i1] || lfLot[bi][i2]);
                    if (bk.col != null) bk.col.Add(bk.col[i0]);
                    if (bk.fac != null) bk.fac.Add(Vector4.LerpUnclamped(bk.fac[i0], bk.fac[i1], t));
                    if (c == 0) { bk.t[ti + e] = i0; bk.t[ti + (e + 1) % 3] = ni; bk.t[ti + (e + 2) % 3] = i2; }
                    else { bk.t.Add(prev); bk.t.Add(ni); bk.t.Add(i2); }
                    prev = ni; OpNewVerts++;
                }
                bk.t.Add(prev); bk.t.Add(i1); bk.t.Add(i2);
                splits++; OpSplitTris++;
            }
            return splits;
        }
    }
}
