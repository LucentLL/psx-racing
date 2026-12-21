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
        public static bool LineFixOn = System.Environment.GetEnvironmentVariable("PSX_CITY_LINEFIX") == "1";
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
            for (int i = 0; i < ne; i++) if (map.edges[i].hasAgeSeed) len[Find(i)] += map.edges[i].length;
            for (int n = 0; n < map.nodeEdges.Length; n++)
            {
                var l = map.nodeEdges[n];
                if (l == null || l.Count != 2 || l[0] == l[1]) continue;
                var ea = map.edges[l[0]]; var eb = map.edges[l[1]];
                if (!ea.hasAgeSeed || !eb.hasAgeSeed || ea.a == ea.b || eb.a == eb.b) continue;
                int ra = Find(l[0]), rb = Find(l[1]);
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
        }
    }
}
