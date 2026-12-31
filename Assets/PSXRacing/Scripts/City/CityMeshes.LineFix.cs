using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// LINEFIX-1221 (owner, PC133 slide 4: "I still see MANY areas that have overlapping lines, dashes, or slight gaps in
    /// roads or road material types"). Baked into the tiles: PSX_CITY_LINEFIX=1 turns it on (default OFF: tiles identical).
    ///
    /// 1. GHOST LINES (census class i). A pavement strip of a ribbon is given a paint-free band of its profile texture
    ///    [lo..hi] (texels) and mapped from lo + 0.25 to hi + 0.75. The PC build reads the paint from a MASK of that
    ///    texture (TextureHDTool.MaskImport: 256 x 64, trilinear, mipped), so the strip's edge blends a quarter of the
    ///    painted texel beside the band, lifted 1.5x by the shader (PSXLit, THE ROAD BASE): a pale hairline 37 % paint
    ///    along every strip whose neighbouring column is NOT painted there - both curbs of an unmarked street (its one
    ///    quad takes a lane's band), the gaps between cut dashes, a collapsed or junction-complex span, a curbed side.
    ///    With the switch the band is mapped from texel centre to texel centre, held a further half texel in where the
    ///    band has room (mip 1): no painted texel is ever in a pavement strip's filter footprint at mip 0. Only U of
    ///    paint-free strips changes (a band 2 texels narrower at most: 1-2 % on a lane); no vertex moves; no line's own
    ///    strip changes.
    /// </summary>
    public static partial class CityMeshes
    {
        public static bool LineFixOn = System.Environment.GetEnvironmentVariable("PSX_CITY_LINEFIX") != "0";   // (INTEG-4, PC136) ON for the bake and the player; PSX_CITY_LINEFIX=0: off
        /// <summary>2. SLIGHT GAPS (census class h, seams): every driving sheet of a tile is laid by its own emitter with its
        /// own vertices; where one sheet's edge runs past a vertex only its neighbour has (a dash's ends against the plain
        /// strip beside it, a strip's end row against a quad's, a ribbon's end against a fan's chord) the rasteriser leaves
        /// a hairline of whatever lies under the road: the sparkling "slight gaps". With the switch the tile's driving
        /// sheets go through ROADS-1220's seam weld (CityMeshes.OnePave.cs OnePaveWeld: vertices within 0.5 mm become one,
        /// an open edge is split at a vertex lying on it within 3 mm) WITHOUT the one-surface texture change: no mapping,
        /// no paint, no height moves (beyond the weld's 0.5 mm / 5 mm tolerance). PSX_CITY_LINEFIX_WELD=0: not this part.</summary>
        public static bool LineFixWeldOn => LineFixOn && lineFixWeldEnv;
        public static bool lineFixWeldEnv = System.Environment.GetEnvironmentVariable("PSX_CITY_LINEFIX_WELD") != "0";
        /// <summary>3. OVERLAPS (census class b): every column span reached 2 mm past both of its sections and every cut dash
        /// 2 mm under the strips beside it (ColumnOverlapM), so a T-vertex could not open a crack: two sheets lying over each
        /// other in a 4 mm band at every span end of a marked road, both tiles' at a tile border (the census read b at 42 %
        /// of tile borders, 63 % of joints). With the weld closing the T-vertices the laps go: every piece ends ON its
        /// section and its neighbour's edge. Paint moves 2 mm at most, along the road. PSX_CITY_LINEFIX_LAPS=1 keeps them.</summary>
        public static bool LineFixLapsOff => LineFixWeldOn && lineFixLapsEnv;
        public static bool lineFixLapsEnv = System.Environment.GetEnvironmentVariable("PSX_CITY_LINEFIX_LAPS") != "1";
        /// <summary>Pavement bands re-mapped clear of paint since the editor started (tools).</summary>
        public static long LineFixBands;

        /// <summary>The U range (uHi at the strip's L column, uLo at its R column) of the paint-free texel run
        /// [lo..hi] of a texture <paramref name="tw"/> texels wide, clear of the painted texels on either side under
        /// bilinear filtering. Leaves the old mapping when the switch is off.</summary>
        static void LfBand(float lo, float hi, float tw, ref float uHi, ref float uLo)
        {
            if (!LineFixOn || tw <= 0f) return;
            if (hi < lo) hi = lo;
            float n = hi - lo + 1f;
            float m = Mathf.Clamp((n - 1f) * 0.25f, 0f, 1f);
            uLo = (lo + 0.5f + m) / tw;
            uHi = (hi + 0.5f - m) / tw;
            if (uHi < uLo) uHi = uLo = (lo + hi + 1f) * 0.5f / tw;
            LineFixBands++;
        }

        /// <summary>An IDENTITY RUN (a stretch drawn at the texture's own U, u = m / W) ends where the line model and
        /// the texture part; a paint column of the texture just outside the run (a line the run does not draw: a curbed
        /// side's edge line, a relayed line's old place) had its first or last texel inside the run's filter footprint
        /// (the column's texels reach up to a texel past its m +- half): a pale line on the run's edge. Each end is held
        /// clear of such a column's texels (at most a texel and a half: a run tens of texels wide stretches by a few
        /// per cent); no vertex moves.</summary>
        static void LfIdentU(LineModel.Layout tex, ref float uHi, ref float uLo)
        {
            if (!LineFixOn || tex == null || tex.m == null || tex.texW <= 0 || tex.W <= 1e-3f) return;
            bool flip = uHi < uLo; float a = flip ? uHi : uLo, b = flip ? uLo : uHi;   // a < b
            float tw = tex.texW, xLo = a * tw, xHi = b * tw, mLo = a * tex.W, mHi = b * tex.W;
            float nLo = xLo, nHi = xHi;
            // a run that draws a line of its texture keeps its exact mapping: a stretch would move that line sideways
            for (int j = 0; j < tex.m.Length; j++) if (tex.m[j] + tex.half > mLo + 1e-3f && tex.m[j] - tex.half < mHi - 1e-3f) return;
            for (int j = 0; j < tex.m.Length; j++)
            {
                if (tex.m[j] + tex.half <= mLo + 1e-3f) nLo = Mathf.Max(nLo, tex.x1[j] + 1.5f);       // outside, below the run
                else if (tex.m[j] - tex.half >= mHi - 1e-3f) nHi = Mathf.Min(nHi, tex.x0[j] - 0.5f);  // outside, above it
            }
            if (nLo == xLo && nHi == xHi) return;
            if (nHi - nLo < 0.5f || nHi - nLo < 0.5f * (xHi - xLo)) return;   // no room: as it was
            a = nLo / tw; b = nHi / tw;
            if (flip) { uHi = a; uLo = b; } else { uHi = b; uLo = a; }
            LineFixIdent++;
        }
        /// <summary>Identity runs held clear of a paint column beside them since the editor started (tools).</summary>
        public static long LineFixIdent;

        /// <summary>An identity run that DRAWS a line keeps its mapping (LfIdentU leaves it); where one of its ends lies
        /// within a filter's reach of a paint column it does not draw (the curbed side's dropped edge line, a relayed
        /// line's old place), that end - a texel and a half at most - is cut off as a strip of its own at the last clean
        /// texel's U (no paint in its footprint): the run's lines stay exactly where they were. Returns the strips drawn,
        /// 0 when nothing was cut (the caller draws the run as before).</summary>
        static int LfIdentEnds(Bucket bk, in Section A, in Section B, float lLA, float lRA, float lLB, float lRB,
                               float fromA, float fromB, float toA, float toB, float plus, float W, float v0, float v1, float iuL, float iuR)
        {
            var tex = opTexNow;
            if (tex == null || tex.m == null || tex.texW <= 0 || W <= 1e-3f || !(iuL > iuR)) return 0;
            float tw = tex.texW, xHi = iuL * tw, xLo = iuR * tw, mLo = iuR * tex.W, mHi = iuL * tex.W;
            float nLo = xLo, nHi = xHi;
            for (int j = 0; j < tex.m.Length; j++)
            {
                if (tex.m[j] + tex.half <= mLo + 1e-3f) nLo = Mathf.Max(nLo, tex.x1[j] + 1.5f);
                else if (tex.m[j] - tex.half >= mHi - 1e-3f) nHi = Mathf.Min(nHi, tex.x0[j] - 0.5f);
            }
            if (nLo - xLo < 0.02f && xHi - nHi < 0.02f) return 0;
            if (nLo - xLo > 2f || xHi - nHi > 2f || nHi - nLo < 1f) return 0;
            // u = (plus - lat) / W: the high-u end is the run's FROM side, the low-u end its TO side
            float cutFrom = xHi - nHi >= 0.02f ? plus - nHi / tw * W : float.NaN;
            float cutTo = nLo - xLo >= 0.02f ? plus - nLo / tw * W : float.NaN;
            bool okF = !float.IsNaN(cutFrom) && cutFrom > fromA + 1e-3f && cutFrom > fromB + 1e-3f && cutFrom < toA - 1e-3f && cutFrom < toB - 1e-3f;
            bool okT = !float.IsNaN(cutTo) && cutTo > fromA + 1e-3f && cutTo > fromB + 1e-3f && cutTo < toA - 1e-3f && cutTo < toB - 1e-3f;
            if (okF && okT && cutTo <= cutFrom + 1e-3f) return 0;
            if (!okF && !okT) return 0;
            int n = 0;
            float iA = okF ? cutFrom : fromA, iB = okF ? cutFrom : fromB, jA = okT ? cutTo : toA, jB = okT ? cutTo : toB;
            if (okF) { float u = nHi / tw; Strip(bk, A, B, lLA, lRA, lLB, lRB, fromA, fromB, iA, iB, u, u, v0, v1); n++; }
            Strip(bk, A, B, lLA, lRA, lLB, lRB, iA, iB, jA, jB, (plus - iA) / W, (plus - jA) / W, v0, v1); n++;
            if (okT) { float u = nLo / tw; Strip(bk, A, B, lLA, lRA, lLB, lRB, jA, jB, toA, toB, u, u, v0, v1); n++; }
            LineFixIdentEnds++;
            return n;
        }
        /// <summary>Identity-run ends cut off a paint column since the editor started (tools).</summary>
        public static long LineFixIdentEnds;
        /// <summary>PSX_CITY_LINEFIX_ENDS=0: identity-run ends not cut (the sliver of a dropped line stays, as OFF).</summary>
        public static bool lineFixEndsEnv = System.Environment.GetEnvironmentVariable("PSX_CITY_LINEFIX_ENDS") != "0";

        /// <summary>4. THE ASPHALT CHANGING AT A JOINT (census class f1; the owner's "road material types"). The surface
        /// age (new black / old grey asphalt) is chosen once per CHAIN, and a chain only runs on through a MITRED joint;
        /// where two map edges of one road meet at a node no third road touches and the joint is not mitred (a sharp
        /// bend, a change of profile or class), the next edge started a chain of its own and the asphalt changed colour
        /// mid-block along the slanting joint. With the switch two roads meeting alone at a node are one resurfacing
        /// (their groups joined, within FanJoinMaxM of road like the junction joins): the age changes only where roads
        /// meet. PSX_CITY_LINEFIX_AGE=0: not this part.</summary>
        public static bool LineFixAgeOn => LineFixOn && lineFixAgeEnv;
        public static bool lineFixAgeEnv = System.Environment.GetEnvironmentVariable("PSX_CITY_LINEFIX_AGE") != "0";
        static Vector2[] lfSeed;
        /// <summary>Edges whose age seed the joint rule changed (the last map load).</summary>
        public static int LineFixAgeEdges { get; private set; }

        /// <summary>5. LINES THAT STOP MID-BLOCK (census class d at joints). Whether an edge is painted at all comes from
        /// the map per way (owner Q1: a local street is not marked), and OSM changes a road's class - so its marking - at
        /// any node, often mid-block: every line of a marked four-lane road then stopped dead at a joint and the same road
        /// ran on unmarked to the next junction (n12594: ten line ends at one joint). A real road's markings begin and end
        /// at junctions. With the switch every RUN of edges between junctions (edges joined at nodes of exactly two roads,
        /// both of the same direction kind) is painted one way, as the most of its length is. PSX_CITY_LINEFIX_MARK=0: not
        /// this part.</summary>
        public static bool LineFixMarkOn => LineFixOn && lineFixMarkEnv;
        public static bool lineFixMarkEnv = System.Environment.GetEnvironmentVariable("PSX_CITY_LINEFIX_MARK") != "0";
        static sbyte[] lfMark;
        /// <summary>Edges whose marking the run rule changes (the last map load): to marked, to unmarked.</summary>
        public static int LineFixMarkOn1 { get; private set; }
        public static int LineFixMarkOff1 { get; private set; }

        /// <summary>7. EDGE LINES BY THE CURB THAT IS BUILT. A curbed side paints no edge line (Curbs2 CurbNoEdgeLines), and
        /// that side is read from today's walk rule; with PSX_CITY_SURVEYWALKS a collector or bigger with no surveyed walk
        /// on either side (SurveyRural: the country section, n1403) is built with NO curb - grass to the pavement's edge -
        /// yet painted as if curbed: no edge line at all (n9017; before LINEFIX only a sliver of one showed). With the
        /// switch such a road keeps its white edge lines for its whole length. A local street (class 0) is never a country
        /// section: it keeps its curbs and no edge line, and an unmarked street paints no lines anyway.</summary>
        static int LfNoEdge(CityMap map, CityMap.Edge e, int noEdge)
        {
            if (!LineFixOn || !lineFixEdgeEnv || noEdge == 0 || map == null) return noEdge;
            if (SurveyRuralForTools(map, e)) { LineFixRuralEdges++; return 0; }
            return noEdge;
        }
        /// <summary>Tools: every road at a node, as the paint reads it.</summary>
        public static string LfDescribeNode(CityMap map, int n)
        {
            var sb = new System.Text.StringBuilder();
            if (map == null || n < 0 || n >= map.nodeEdges.Length) return "no node";
            sb.Append($"node {n} at {map.nodes[n].x:0.0},{map.nodes[n].y:0.0}: {map.nodeEdges[n].Count} edges\n");
            foreach (int ei in map.nodeEdges[n])
            {
                var e = map.edges[ei]; var lay = LineModel.LayoutOf(e);
                sb.Append($"  e{ei} '{e.name}' cls {e.cls} link {e.link} oneway {e.oneway} profile {e.profile} lanes {e.lanes} width {e.width:0.00} len {e.length:0.0} a {e.a} b {e.b} | lset {e.hasLset} flags {e.lsFlags} nF {e.lsNF} nB {e.lsNB} c {e.lsCentre} | marked now {LfMarked(e, (e.lsFlags & 1) != 0)} lines {lay.m.Length} jcl {IsJcl(e)} noEdge {CurbNoEdgeLines(e)} rural {SurveyRuralForTools(map, e)}\n");
            }
            return sb.ToString();
        }
        /// <summary>8. AN EDGE LINE RUNS ON TO WHERE THE CURB IS BUILT. The curbed-side rule drops an edge's edge line for its
        /// whole length, but its curb (the walk builder's, PrepareWalks: walkL / walkR per section) often begins metres in -
        /// after a driveway's apron, a corner's keep - so the line coming in from the uncurbed road before it stopped at the
        /// joint with bare pavement ahead (n17229; before LINEFIX a sliver of the dropped line filled the gap). With the
        /// switch, where the road before the node paints that edge line, the spans up to the first curbed section (and from
        /// the last one to the far node, likewise) keep it. Mid-edge gaps in a curb take no line.</summary>
        static int lfSpan = -1;
        /// <summary>PSX_CITY_LINEFIX_EDGE=0: parts 7 and 8 (edge lines by the built curb) out.</summary>
        public static bool lineFixEdgeEnv = System.Environment.GetEnvironmentVariable("PSX_CITY_LINEFIX_EDGE") != "0";
        static int LfCurbStart(CityMap.Edge e, int noEdge)
        {
            if (!lineFixEdgeEnv || walkEdgeNow != e.index || lfSpan < 1 || lfSpan >= sections.Count) return noEdge;
            var map = CityMap.Get(); if (map == null) return noEdge;
            int n = sections.Count;
            for (int bit = 1; bit <= 2; bit <<= 1)
            {
                if ((noEdge & bit) == 0) continue;
                int side = bit == 1 ? 1 : -1; var arr = WalkArr(side);
                int first = -1, last = -1;
                for (int k = 0; k < n; k++) if (arr[k] > 0f) { if (first < 0) first = k; last = k; }
                bool keep;
                if (first < 0) keep = LfLineComes(map, e, e.a, side) || LfLineComes(map, e, e.b, side);
                else keep = (lfSpan <= first && LfLineComes(map, e, e.a, side)) || (lfSpan - 1 >= last && LfLineComes(map, e, e.b, side));
                // (LANES-13) a street that is a country road on this stretch and has a kerb farther on (the stretch rule, SurveyRuralAt):
                // no kerb stands here, so its edge line is painted here
                if (!keep && SurveyLanesOn && arr[lfSpan] <= 0f && arr[lfSpan - 1] <= 0f && SurveyRuralAt(map, e, 0.5f * (sections[lfSpan].s + sections[lfSpan - 1].s))) keep = true;
                if (keep) { noEdge &= ~bit; LineFixCurbStart++; }
            }
            return noEdge;
        }
        /// <summary>Does the road on the other side of a two-road node paint its edge line on this side?</summary>
        static bool LfLineComes(CityMap map, CityMap.Edge e, int node, int side)
        {
            if (!LfTwoRoads(map, node, out int i0, out int i1)) return false;
            int oi = i0 == e.index ? i1 : i1 == e.index ? i0 : -1; if (oi < 0) return false;
            var o = map.edges[oi];
            bool same = (e.a == node) == (o.b == node);   // e leaves where o arrives (or the reverse): one direction of travel
            int oside = same ? side : -side, obit = oside == 1 ? 1 : 2;
            return LineModel.LayoutOf(o).m.Length > 0 && (CurbNoEdgeLines(o) & obit) == 0;
        }
        /// <summary>Spans whose edge line the curb-start rule kept (tools).</summary>
        public static long LineFixCurbStart;

        /// <summary>Calls that gave a curbless country section its edge lines back (tools).</summary>
        public static long LineFixRuralEdges;

        /// <summary>A node where exactly two roads meet (the census's own reading: an edge of a loop or under a metre is not
        /// a road there).</summary>
        static bool LfTwoRoads(CityMap map, int n, out int e0, out int e1)
        {
            e0 = e1 = -1; var l = map.nodeEdges[n]; if (l == null) return false;
            int k = 0;
            foreach (int ei in l)
            {
                var e = map.edges[ei]; if (e.a == e.b || e.length < 1f) continue;
                if (k == 0) e0 = ei; else if (k == 1) { if (ei == e0) continue; e1 = ei; }
                k++;
            }
            return k == 2 && e0 >= 0 && e1 >= 0;
        }

        /// <summary>The edge's marked flag as painted (the map's own, or its run's with the switch).</summary>
        public static bool LfMarked(CityMap.Edge e, bool own)
        {
            if (!LineFixMarkOn || lfMark == null || e == null || e.index < 0 || e.index >= lfMark.Length) return own;
            sbyte m = lfMark[e.index];
            return m < 0 ? own : m == 1;
        }

        static void LfMarkRuns(CityMap map)
        {
            int ne = map.edges.Length;
            lfMark = new sbyte[ne]; LineFixMarkOn1 = LineFixMarkOff1 = 0;
            for (int i = 0; i < ne; i++) lfMark[i] = -1;
            if (map.nodeEdges == null) return;
            bool Own(CityMap.Edge e) => !e.hasLset || (e.lsFlags & 1) != 0;
            var parent = new int[ne];
            for (int i = 0; i < ne; i++) parent[i] = i;
            int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            for (int n = 0; n < map.nodeEdges.Length; n++)
            {
                if (!LfTwoRoads(map, n, out int i0, out int i1)) continue;
                var ea = map.edges[i0]; var eb = map.edges[i1];
                if (ea.oneway != eb.oneway || ea.link != eb.link) continue;
                int ra = Find(i0), rb = Find(i1);
                if (ra != rb) parent[System.Math.Max(ra, rb)] = System.Math.Min(ra, rb);
            }
            var mk = new Dictionary<int, Vector2>();   // root -> (marked metres, unmarked metres)
            for (int i = 0; i < ne; i++)
            {
                var e = map.edges[i]; if (e.a == e.b) continue;
                int r = Find(i); mk.TryGetValue(r, out var v);
                if (Own(e)) v.x += e.length; else v.y += e.length;
                mk[r] = v;
            }
            for (int i = 0; i < ne; i++)
            {
                var e = map.edges[i]; if (e.a == e.b) continue;
                var v = mk[Find(i)]; if (v.x <= 0f || v.y <= 0f) continue;   // the run is painted one way already
                bool want = v.x >= v.y, own = Own(e);
                if (want == own) continue;
                lfMark[i] = (sbyte)(want ? 1 : 0);
                if (want) LineFixMarkOn1++; else LineFixMarkOff1++;
            }
        }

        /// <summary>6. THE SMEARED STRIP WIDER THAN ITS BAND (census f2, the owner's "road material types"). A pavement
        /// strip takes the paint-free texels between its two lines in the texture; where the model's lines stand further
        /// apart than the texture's (a double yellow opening into a median or turn lane, a line relayed), the strip
        /// stretched the narrow gap of a double yellow - two or three texels - across metres: a smear of streaks, and on
        /// the PC the HD asphalt stretched with it. With the switch a strip more than a quarter wider than its band takes
        /// the texture's widest paint-free band instead, at its own scale (round D's TrueBand then fits it).</summary>
        static void LfWideBand(LineModel.Layout tex, float w, ref float uL, ref float uR)
        {
            if (!LineFixOn || tex == null || tex.texW <= 0 || tex.W <= 1e-3f) return;
            float band = Mathf.Abs(uL - uR) * tex.W;
            if (!(w > band * 1.25f) || w < 0.2f) return;
            float hi = 0f, lo = 0f; float tw = tex.texW;
            hi = (tex.bandHi + 0.75f) / tw; lo = (tex.bandLo + 0.25f) / tw;
            LfBand(tex.bandLo, tex.bandHi, tw, ref hi, ref lo);
            float wide = (hi - lo) * tex.W; if (wide <= band) return;
            float du = Mathf.Min(w, wide) / tex.W, mid = 0.5f * (hi + lo);
            uL = mid + 0.5f * du; uR = mid - 0.5f * du;
            LineFixWide++;
        }
        /// <summary>Pavement strips given the widest band since the editor started (tools).</summary>
        public static long LineFixWide;

        // ------------------------------------------------------------------
        //  LINEFIX-4 (12-21, fleet 5.6): PSX_CITY_LINEFIX4, with LINEFIX only.
        // ------------------------------------------------------------------
        public static bool lineFix4Env = System.Environment.GetEnvironmentVariable("PSX_CITY_LINEFIX4") != "0";
        public static bool LineFix4On => LineFixOn && lineFix4Env;
        /// <summary>9. THE SEAM ON A TILE BORDER. A tile is welded alone: where a road's painted strips end on the border and the
        /// next tile goes on with other strips (a dash that starts there, a taper, one plain quad), each tile's row had vertices
        /// the other had not - the hairline the weld closes everywhere else. Each tile now also sets out the ONE span the next
        /// tile draws against its own last one (and the last span of an arm whose junction slab is this tile's): not drawn, only
        /// its vertices, and the weld splits its own rows at them. Both tiles do the same, so both rows are the same row.</summary>
        static readonly List<Vector3> lfGhost = new List<Vector3>(256);
        static readonly Bucket lfGhostBucket = new Bucket();
        /// <summary>Spans of a neighbouring tile set out for their vertices since the editor started (tools).</summary>
        public static long LineFixGhosts;
        static void LfGhostSpan(CityMap map, Trims trims, TileMeshes tm, CityMap.Edge e, int i, int n, Vector2 min, Vector2 max)
        {
            bool Mine(int j)
            {
                if (j < 1 || j >= n || spanFlags[j].skip) return false;
                var m = e.PointAt((sections[j - 1].s + sections[j].s) * 0.5f);
                return m.x >= min.x && m.x < max.x && m.y >= min.y && m.y < max.y;
            }
            bool FanHere(int node)
            {
                if (node < 0 || !trims.patch[node]) return false;
                var p = map.nodes[FanKey(trims, node)];
                return p.x >= min.x && p.x < max.x && p.y >= min.y && p.y < max.y;
            }
            // two edges meeting at a joint on or near the border: the other edge's end row lies on this one's
            bool NodeNear(int node) { if (node < 0) return false; var p = map.nodes[node]; return p.x >= min.x - 8f && p.x < max.x + 8f && p.y >= min.y - 8f && p.y < max.y + 8f; }
            if (!(Mine(i - 1) || Mine(i + 1) || (i == 1 && (NodeNear(e.a) || FanHere(e.a))) || (i == n - 1 && (NodeNear(e.b) || FanHere(e.b))))) return;
            var A = sections[i - 1]; var B = sections[i];
            lfGhostBucket.Clear(); lfSpan = i;
            EmitRibbon(lfGhostBucket, tm, e, A, B, (e.vOff + e.vDir * A.s) / RoadVTile, (e.vOff + e.vDir * B.s) / RoadVTile);
            lfSpan = -1;
            lfGhost.AddRange(lfGhostBucket.v); LineFixGhosts++;
        }

        /// <summary>The other way round: this tile draws a road's last span, the junction slab it meets belongs to the next tile,
        /// and that slab is cut at the lines painted across it (ThroughLines): their ends on this road's mouth, for the weld.</summary>
        static void LfGhostFan(CityMap map, Trims trims, TileMeshes tm, CityMap.Edge e, int i, int n, Vector2 min, Vector2 max)
        {
            for (int end = 0; end < 2; end++)
            {
                if (end == 0 ? i != 1 : i != n - 1) continue;
                int node = end == 0 ? e.a : e.b; if (node < 0 || !trims.patch[node]) continue;
                int key = FanKey(trims, node); var kp = map.nodes[key];
                if (kp.x >= min.x && kp.x < max.x && kp.y >= min.y && kp.y < max.y) continue;   // this tile's own slab: the weld sees it
                var S = sections[end == 0 ? 0 : n - 1]; var d = new Vector2(S.R.x - S.L.x, S.R.z - S.L.z); float l2 = d.sqrMagnitude; if (l2 < 0.01f) continue;
                bool pw = ThroughLines(map, trims, key, tm.origin, false); if (PwFan(map, trims, key, tm.origin) || pw)
                    foreach (var s in throughStrips)
                        for (int q = 0; q < 2; q++)
                        {
                            int j = q == 0 ? 0 : s.c.Count - 1; if (j < 0) continue;
                            for (int sg = -1; sg <= 1; sg += 2)
                            {
                                var p = s.c[j] + s.n[j] * (s.half * sg); var r = new Vector2(p.x - S.L.x, p.y - S.L.z); float t = Vector2.Dot(r, d) / l2;
                                if (t <= 0f || t >= 1f || (r - d * t).sqrMagnitude > OpOnEdgeM * OpOnEdgeM) continue;
                                lfGhost.Add(new Vector3(p.x, Mathf.Lerp(S.L.y, S.R.y, t), p.y)); LineFixGhosts++;
                            }
                        }
                ReleaseStrips();
            }
        }

        /// <summary>10. THE CRACKS THE WELD LEFT. Two corners up to 2.5 mm apart are one point (it was 0.5 mm; a strip under a
        /// millimetre is not laid, an edge line's inner side stands 2 mm off its neighbour's: corners 1 to 2 mm apart were
        /// neither one point nor far enough apart to cut the other edge). And two sheets laid ALONG each other from their own
        /// samples (a branch against its host's edge, a road's end against a junction slab) part by millimetres to a thumb's
        /// width between their corners: an open edge is cut at a corner of an open edge facing it up to 3 cm off and drawn to
        /// it, so both sheets end on one line. No corner a painted line is laid from moves by more than 2.5 mm.</summary>
        const float Lf4SameM = 0.0025f, Lf4ZipM = 0.03f, Lf4ZipYM = 0.015f;
        static bool lfZipNow;
        static Vector2[] lfN1 = new Vector2[1 << 15], lfN2 = new Vector2[1 << 15];
        /// <summary>Open edges drawn to a corner more than 3 mm off since the editor started (tools).</summary>
        public static long LineFixZips;
        /// <summary>The plan direction out of a triangle across its side a-b (c: its third corner).</summary>
        static Vector2 LfOut(Vector3 a, Vector3 b, Vector3 c)
        {
            float dx = b.x - a.x, dz = b.z - a.z, l = Mathf.Sqrt(dx * dx + dz * dz); if (l < 1e-6f) return Vector2.zero;
            var n = new Vector2(dz / l, -dx / l);
            return n.x * (c.x - a.x) + n.y * (c.z - a.z) > 0f ? -n : n;
        }
        static bool LfZips(int id, int nReal, Vector2 n, float ex, float ez, float dy, float dA, float dB, Vector3 A, Vector3 B, Vector3 C, Vector3 P)
        {
            if (ex * ex + ez * ez > Lf4ZipM * Lf4ZipM || Mathf.Abs(dy) > Lf4ZipYM || dA < 0.01f || dB < 0.01f) return false;
            // a corner of the next tile's row has no edges here: near enough is enough
            if (id < nReal && !(Vector2.Dot(lfN1[id], n) < -0.85f || Vector2.Dot(lfN2[id], n) < -0.85f)) return false;
            // the cut triangle must not turn over (a sliver thinner than the move)
            float s0 = (B.x - A.x) * (C.z - A.z) - (C.x - A.x) * (B.z - A.z), s1 = (P.x - A.x) * (C.z - A.z) - (C.x - A.x) * (P.z - A.z), s2 = (B.x - P.x) * (C.z - P.z) - (C.x - P.x) * (B.z - P.z);
            if (s1 * s0 <= 0f || s2 * s0 <= 0f) return false;
            LineFixZips++; return true;
        }

        /// <summary>12. THE SLOT BETWEEN TWO SHEETS (census class a, "slight gaps in roads"). Where two sheets of road run along
        /// each other a hand to a foot apart at one level - a branch's edge beside its host's past the painted gore, a slab's
        /// chord beside a bend's outside - the ground showed through as a dark sliver. After the weld every pair of open edges
        /// that face each other 5 mm to 35 cm apart, within 3 cm of level and with no pavement between them, is joined by a
        /// piece of the plain slab of the first one's own surface; the weld then runs again over the new corners.</summary>
        const float Lf4GapMin = 0.005f, Lf4GapM = 0.35f, Lf4GapYM = 0.03f;
        struct LfE { public Vector3 A, B; public Vector2 n; public float len; public int bi; }
        /// <summary>Corners of parking lots and drives (laid with the ground, before any road, in the junction slabs' slots): a slot
        /// beside one is a curb or a verge, not a gap in the road.</summary>
        static readonly int[] lfLotV0 = new int[(int)Slot.COUNT];
        static readonly List<List<bool>> lfLot = new List<List<bool>>();
        static CityMap lfMap; static Trims lfTrims;
        static void LfLotMark() { if (LineFix4On) for (int s = 0; s < (int)Slot.COUNT; s++) lfLotV0[s] = buckets[s].v.Count; }
        static void LfLotFlags()
        {
            for (int k = 0; k < opSheets.Count; k++) LfLotFlagsOf(k);
        }
        static void LfLotFlagsOf(int k)
        {
            while (lfLot.Count <= k) lfLot.Add(new List<bool>(4096));
            var l = lfLot[k]; l.Clear(); int n = opSheets[k].v.Count, v0 = lfLotV0[System.Array.IndexOf(buckets, opSheets[k])];
            for (int i = 0; i < n; i++) l.Add(i < v0);
        }
        static readonly List<LfE> lfEs = new List<LfE>(1024);
        static readonly Dictionary<long, List<int>> lfEGrid = new Dictionary<long, List<int>>(1024);
        static readonly List<(Vector3 a, Vector3 b, Vector3 c)> lfNew = new List<(Vector3, Vector3, Vector3)>(64);
        /// <summary>Pieces laid between two facing road edges, and their area in m2, since the editor started (tools).</summary>
        public static long LineFixFills; public static double LineFixFillM2;
        static bool LfOnTri(Vector3 a, Vector3 b, Vector3 c, float x, float z, float y)
        {
            if ((a.x < x && b.x < x && c.x < x) || (a.x > x && b.x > x && c.x > x) || (a.z < z && b.z < z && c.z < z) || (a.z > z && b.z > z && c.z > z)) return false;
            float det = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z); if (Mathf.Abs(det) < 1e-9f) return false;
            float u = ((x - a.x) * (c.z - a.z) - (c.x - a.x) * (z - a.z)) / det, v = ((b.x - a.x) * (z - a.z) - (x - a.x) * (b.z - a.z)) / det;
            return u >= 0f && v >= 0f && u + v <= 1f && Mathf.Abs(a.y + (b.y - a.y) * u + (c.y - a.y) * v - y) < 0.06f;
        }
        static bool LfPavedAt(Vector3 p)
        {
            foreach (var t in lfNew) if (LfOnTri(t.a, t.b, t.c, p.x, p.z, p.y)) return true;
            foreach (var bk in opSheets) for (int i = 0; i + 2 < bk.t.Count; i += 3) if (LfOnTri(bk.v[bk.t[i]], bk.v[bk.t[i + 1]], bk.v[bk.t[i + 2]], p.x, p.z, p.y)) return true;
            return false;
        }
        static int LfFillGaps()
        {
            lfEs.Clear(); lfNew.Clear(); foreach (var l in lfEGrid.Values) l.Clear();
            foreach (var kv in opEdge)
            {
                if (kv.Value < 0) continue;
                int bi = (int)(kv.Value >> 40), ti = (int)((kv.Value >> 2) & 0x3fffffffffL), e = (int)(kv.Value & 3); var bk = opSheets[bi];
                Vector3 A = bk.v[bk.t[ti + e]], B = bk.v[bk.t[ti + (e + 1) % 3]], C = bk.v[bk.t[ti + (e + 2) % 3]];
                float len = new Vector2(B.x - A.x, B.z - A.z).magnitude; if (len < 0.05f) continue;
                var lot = lfLot[bi]; if (lot[bk.t[ti]] || lot[bk.t[ti + 1]] || lot[bk.t[ti + 2]]) continue;
                int id = lfEs.Count; lfEs.Add(new LfE { A = A, B = B, n = LfOut(A, B, C), len = len, bi = bi });
                int st = Mathf.Max(1, Mathf.CeilToInt(len)); long last = long.MinValue;
                for (int s = 0; s <= st; s++)
                {
                    var p = Vector3.Lerp(A, B, (float)s / st); long gk = ((long)(Mathf.FloorToInt(p.x) + (1 << 20)) << 22) | (uint)(Mathf.FloorToInt(p.z) + (1 << 20)); if (gk == last) continue; last = gk;
                    if (!lfEGrid.TryGetValue(gk, out var l)) lfEGrid[gk] = l = new List<int>(4); l.Add(id);
                }
            }
            int fills = 0; var seen = new HashSet<long>();
            for (int i = 0; i < lfEs.Count; i++)
            {
                var E = lfEs[i]; var d = new Vector2(E.B.x - E.A.x, E.B.z - E.A.z) / E.len; int st = Mathf.Max(1, Mathf.CeilToInt(E.len));
                for (int s = 0; s <= st; s++)
                {
                    var p = Vector3.Lerp(E.A, E.B, (float)s / st);
                    for (int ox = -1; ox <= 1; ox++) for (int oz = -1; oz <= 1; oz++)
                    {
                        long gk = ((long)(Mathf.FloorToInt(p.x) + ox + (1 << 20)) << 22) | (uint)(Mathf.FloorToInt(p.z) + oz + (1 << 20));
                        if (!lfEGrid.TryGetValue(gk, out var l)) continue;
                        for (int q = 0; q < l.Count; q++)
                        {
                            int j = l[q]; if (j <= i) continue; var F = lfEs[j]; if (Vector2.Dot(E.n, F.n) > -0.85f || !seen.Add(((long)i << 32) | (uint)j)) continue;
                            // F in E's frame: along (t) and outward (h)
                            Vector2 fa = new Vector2(F.A.x - E.A.x, F.A.z - E.A.z), fb = new Vector2(F.B.x - E.A.x, F.B.z - E.A.z);
                            float ta = Vector2.Dot(fa, d), tb = Vector2.Dot(fb, d), ha = Vector2.Dot(fa, E.n), hb = Vector2.Dot(fb, E.n); if (Mathf.Abs(tb - ta) < 0.02f) continue;
                            float lo = Mathf.Max(0f, Mathf.Min(ta, tb)), hi = Mathf.Min(E.len, Mathf.Max(ta, tb)); if (hi - lo < 0.03f) continue;
                            float H(float t) => ha + (hb - ha) * (t - ta) / (tb - ta);
                            // the stretch where they stand 5 mm to 35 cm apart
                            float h0 = H(lo), h1 = H(hi);
                            if (h0 > Lf4GapM && h1 > Lf4GapM) continue; if (h0 < Lf4GapMin && h1 < Lf4GapMin) continue;
                            if (Mathf.Abs(h1 - h0) > 1e-5f)
                            {
                                float At(float h) => lo + (hi - lo) * (h - h0) / (h1 - h0);
                                if (h0 > Lf4GapM) lo = At(Lf4GapM); else if (h0 < 0f) lo = At(0f);
                                if (h1 > Lf4GapM) hi = At(Lf4GapM); else if (h1 < 0f) hi = At(0f);
                            }
                            if (hi - lo < 0.03f) continue;
                            Vector3 P0 = Vector3.Lerp(E.A, E.B, lo / E.len), P1 = Vector3.Lerp(E.A, E.B, hi / E.len), Q0 = Vector3.Lerp(F.A, F.B, (lo - ta) / (tb - ta)), Q1 = Vector3.Lerp(F.A, F.B, (hi - ta) / (tb - ta));
                            if (Mathf.Abs(P0.y - Q0.y) > Lf4GapYM || Mathf.Abs(P1.y - Q1.y) > Lf4GapYM) continue;
                            // nothing laid between them already, all along
                            bool laid = false; for (int w = 0; w < 7 && !laid; w++) { float f = (w + 0.5f) / 7f; laid = LfPavedAt((Vector3.Lerp(P0, P1, f) + Vector3.Lerp(Q0, Q1, f)) * 0.5f); } if (laid) continue;
                            // near the tile's border the next tile's roads and slabs reach in unseen: there the map's own pavement is asked
                            var m = (P0 + P1 + Q0 + Q1) * 0.25f;
                            if ((m.x < 30f || m.z < 30f || m.x > TileSize - 30f || m.z > TileSize - 30f) && lfMap != null)
                            { var mw = new Vector2(m.x + tileOrigin.x, m.z + tileOrigin.z); GatherNear(lfMap, mw, mw, 1f); if (PavementAt(lfMap, lfTrims, mw, m.y, -1)) continue; }
                            RoadSlot(System.Array.IndexOf(buckets, opSheets[E.bi]), out _, out int surf);
                            var bk = buckets[(int)SlotOf(JunctionProfile, (Surface)surf)]; if (!opSheets.Contains(bk)) { opSheets.Add(bk); LfLotFlagsOf(opSheets.Count - 1); }
                            Vector2 U(Vector3 w) => new Vector2((w.x + tileOrigin.x) / 12f, (w.z + tileOrigin.z) / 12f);
                            bk.Up(P0, P1, Q1, Q0, U(P0), U(P1), U(Q1), U(Q0));
                            { var fl = lfLot[opSheets.IndexOf(bk)]; while (fl.Count < bk.v.Count) fl.Add(false); }
                            lfNew.Add((P0, P1, Q1)); lfNew.Add((P0, Q1, Q0)); fills++; LineFixFills++; LineFixFillM2 += (hi - lo) * 0.5f * (Mathf.Abs(H(lo)) + Mathf.Abs(H(hi)));
                        }
                    }
                }
            }
            return fills;
        }

        /// <summary>13. A WHITE LINE WITH A YELLOW EDGE (census class c2). On a span with lane-use paint the pavement beside a line
        /// is drawn from the texture's own texels where they are paint-free there; where the texture has a line of its own that
        /// ends just at that strip's edge (a turn lane's white line on a road whose texture has a yellow one there), that
        /// line's last texel reached into the strip: a hair of yellow along the white line, both its lengths. The strip's texels
        /// are held clear of it, a texel and a half at most, as an identity run's are (part 1). No paint moves.</summary>
        public static long LineFixPaveClean;
        static void LfPaveClean(LineModel.Layout tex, float mLo, float mHi, ref float u0, ref float u1)
        {
            if (!LineFix4On || tex == null || tex.m == null || tex.texW <= 0) return;
            float tw = tex.texW, a = float.NegativeInfinity, b = float.PositiveInfinity;
            for (int j = 0; j < tex.m.Length; j++)
            {
                if (tex.m[j] + tex.half <= mLo + 1e-3f) a = Mathf.Max(a, (tex.x1[j] + 1.5f) / tw);
                else if (tex.m[j] - tex.half >= mHi - 1e-3f) b = Mathf.Min(b, (tex.x0[j] - 0.5f) / tw);
            }
            float x0 = mLo / tex.W, x1 = mHi / tex.W; if (a <= x0 && b >= x1) return;
            if (a > x0 + 2.5f / tw || b < x1 - 2.5f / tw || Mathf.Min(b, x1) - Mathf.Max(a, x0) < 1f / tw) return;   // no room: as it was
            u0 = a; u1 = b; LineFixPaveClean++;
        }

        /// <summary>11. PAVEMENT LAID TWICE. The gap between a divided road's carriageways before a stop bar (DOT-3, DotPaveSection)
        /// was laid by every tile within 30 m of it, and from each carriageway's edge to the other's: 2,300 m2 of sheet on sheet
        /// in a sixteenth of the city. A piece is laid by the tile its middle is in, and not where pieces already lie under its
        /// middle and corners.</summary>
        static readonly List<(Vector3 a, Vector3 b, Vector3 c)> lfDot = new List<(Vector3, Vector3, Vector3)>(64);
        public static long LineFixDotTwice;
        static bool LfDotLaid(Vector3 a, Vector3 b, Vector3 c)
        {
            bool On(Vector3 p)
            {
                foreach (var t in lfDot)
                {
                    float det = (t.b.x - t.a.x) * (t.c.z - t.a.z) - (t.c.x - t.a.x) * (t.b.z - t.a.z); if (Mathf.Abs(det) < 1e-6f) continue;
                    float u = ((p.x - t.a.x) * (t.c.z - t.a.z) - (t.c.x - t.a.x) * (p.z - t.a.z)) / det, v = ((t.b.x - t.a.x) * (p.z - t.a.z) - (p.x - t.a.x) * (t.b.z - t.a.z)) / det;
                    if (u < -0.002f || v < -0.002f || u + v > 1.002f) continue;
                    if (Mathf.Abs(t.a.y + (t.b.y - t.a.y) * u + (t.c.y - t.a.y) * v - p.y) < 0.05f) return true;
                }
                return false;
            }
            var m = (a + b + c) * (1f / 3f); const float k = 0.94f;
            if (lfDot.Count > 0 && On(m) && On(Vector3.Lerp(m, a, k)) && On(Vector3.Lerp(m, b, k)) && On(Vector3.Lerp(m, c, k))) { LineFixDotTwice++; return true; }
            lfDot.Add((a, b, c)); return false;
        }

        /// <summary>The seed an edge's surface age is hashed from.</summary>
        static Vector2 AgeSeedOf(CityMap.Edge e)
        {
            if (LineFixAgeOn && lfSeed != null && e.index >= 0 && e.index < lfSeed.Length && e.hasAgeSeed) return lfSeed[e.index];
            return e.hasAgeSeed ? e.ageSeed : e.pts[0];
        }

        /// <summary>After ShareSurfaceAges: the groups joined through every node of exactly two roads.</summary>
        static void LfJointAges(CityMap map)
        {
            int ne = map.edges.Length;
            lfSeed = new Vector2[ne]; LineFixAgeEdges = 0;
            if (map.nodeEdges == null) { for (int i = 0; i < ne; i++) lfSeed[i] = map.edges[i].ageSeed; return; }
            var parent = new int[ne];
            for (int i = 0; i < ne; i++) parent[i] = i;
            int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            var len = new float[ne];
            var bySeed = new Dictionary<Vector2, int>(ne);
            for (int i = 0; i < ne; i++)
            {
                var e = map.edges[i];
                if (!e.hasAgeSeed) continue;
                if (bySeed.TryGetValue(e.ageSeed, out int f)) { int a = Find(f), b = Find(i); if (a != b) parent[System.Math.Max(a, b)] = System.Math.Min(a, b); }
                else bySeed[e.ageSeed] = i;
            }
            // (ROADSALL) ONE ROAD, ONE AGE: with the survey patches the groups begin with the road's name (its pieces that meet at a node, a divided road's two
            // halves), however long the road is; the joints of two names follow as before, up to their length. The old chains crossed from name to
            // name first and ran out of length in the middle of a road: old asphalt met new 25 m from the junction (n2717, Wilkinson Boulevard)
            bool named = SpGen8On && SurveyPatchOn && SurveyLanesOn;
            if (named)
            {
                for (int i = 0; i < ne; i++) parent[i] = i;
                void Join(int a, int b) { a = Find(a); b = Find(b); if (a != b) parent[System.Math.Max(a, b)] = System.Math.Min(a, b); }
                for (int n = 0; n < map.nodeEdges.Length; n++)
                {
                    var l = map.nodeEdges[n]; for (int i = 0; i < l.Count; i++) for (int j = i + 1; j < l.Count; j++) { var p = map.edges[l[i]]; var q = map.edges[l[j]]; if (p.link || q.link || !p.hasAgeSeed || !q.hasAgeSeed || string.IsNullOrEmpty(p.name) || RoadKey(p.name) != RoadKey(q.name)) continue; Join(p.index, q.index); }
                }
                if (map.deckPairs != null) foreach (var pr in map.deckPairs) if (pr.union) Join(pr.a, pr.b);
                // (CROSSING 144, PSX_CITY_SPLITAGE; US 74 n3583) where one road becomes two and no junction is drawn, both begin in the middle of its lanes: a half with another name (Albemarle Road) began as a dark
                // slab square across them. The three roads of a split have one asphalt; ramps keep their own
                if (LineModel.SplitAgeOn)
                {
                    LineModel.SplitAges = 0;
                    for (int n = 0; n < map.nodeEdges.Length; n++)
                    {
                        var l = map.nodeEdges[n]; if (l == null || l.Count != 3 || !LineModel.BeDone(n)) continue; bool ok = true; foreach (int i in l) ok &= !map.edges[i].link && map.edges[i].hasAgeSeed; if (!ok) continue;
                        if (Find(l[0]) != Find(l[1]) || Find(l[0]) != Find(l[2])) LineModel.SplitAges++; Join(l[0], l[1]); Join(l[0], l[2]);
                    }
                    if (LineModel.SplitAges > 0) Debug.Log($"[City] CROSSING 144, one asphalt at a split: {LineModel.SplitAges} splits whose roads had two names");
                }
                // (a divided road's halves that never meet at a node: the older pass paired them by distance)
                var pairs = new Dictionary<(Vector2, string), int>(); for (int i = 0; i < ne; i++) { var e = map.edges[i]; if (!e.hasAgeSeed || e.link || string.IsNullOrEmpty(e.name)) continue; var key = (e.ageSeed, RoadKey(e.name)); if (pairs.TryGetValue(key, out int f)) Join(f, i); else pairs[key] = i; }
            }
            for (int i = 0; i < ne; i++) if (map.edges[i].hasAgeSeed) len[Find(i)] += map.edges[i].length;
            if (named)
                foreach (var (ja, jb, main) in FanJoins)
                {
                    int ra = Find(ja), rb = Find(jb); if (ra == rb || !map.edges[ja].hasAgeSeed || !map.edges[jb].hasAgeSeed || len[ra] + len[rb] > FanJoinMaxM) continue; float sum = len[ra] + len[rb]; int r = System.Math.Min(ra, rb); parent[System.Math.Max(ra, rb)] = r; len[r] = sum;
                }
            for (int n = 0; n < map.nodeEdges.Length; n++)
            {
                if (!LfTwoRoads(map, n, out int i0, out int i1)) continue;
                var ea = map.edges[i0]; var eb = map.edges[i1];
                if (!ea.hasAgeSeed || !eb.hasAgeSeed) continue;
                int ra = Find(i0), rb = Find(i1);
                if (ra == rb || len[ra] + len[rb] > FanJoinMaxM) continue;
                float sum = len[ra] + len[rb];
                int r = System.Math.Min(ra, rb); parent[System.Math.Max(ra, rb)] = r; len[r] = sum;
            }
            var seedOf = new Dictionary<int, Vector2>();
            for (int i = 0; i < ne; i++)
            {
                var e = map.edges[i];
                if (!e.hasAgeSeed) continue;
                int r = Find(i);
                if (!seedOf.TryGetValue(r, out var sd) || e.ageSeed.x < sd.x || (e.ageSeed.x == sd.x && e.ageSeed.y < sd.y)) seedOf[r] = e.ageSeed;
            }
            for (int i = 0; i < ne; i++)
            {
                var e = map.edges[i];
                lfSeed[i] = e.hasAgeSeed ? seedOf[Find(i)] : e.ageSeed;
                if (e.hasAgeSeed && lfSeed[i] != e.ageSeed) LineFixAgeEdges++;
            }
            RtApply(map, lfSeed);   // (GROUND 12-29) today's age by name and place, the freeways by the photos (PSX_CITY_ROADTONE)
            if (named)
            {
                double all = 0, was = 0, now = 0; int sw = 0, sn = 0;
                for (int i = 0; i < ne; i++) { var e = map.edges[i]; if (!e.hasAgeSeed) continue; all += e.length; if (IsFresh(e.ageSeed)) was += e.length; if (IsFresh(lfSeed[i])) now += e.length; }
                for (int n = 0; n < map.nodeEdges.Length; n++) { var l = map.nodeEdges[n]; bool a = false, b = false; for (int i = 0; i < l.Count; i++) for (int j = i + 1; j < l.Count; j++) { var p = map.edges[l[i]]; var q = map.edges[l[j]]; if (p.link || q.link || string.IsNullOrEmpty(p.name) || RoadKey(p.name) != RoadKey(q.name)) continue; a |= IsFresh(p.ageSeed) != IsFresh(q.ageSeed); b |= IsFresh(lfSeed[p.index]) != IsFresh(lfSeed[q.index]); } if (a) sw++; if (b) sn++; }
                Debug.Log($"[city] one road, one age: new asphalt on {100 * now / System.Math.Max(1, all):0} % of the road length ({100 * was / System.Math.Max(1, all):0} % before); nodes where one road changes its asphalt {sn} ({sw} before)");
            }
        }
    }
}
