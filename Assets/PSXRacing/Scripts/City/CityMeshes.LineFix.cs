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
        static readonly bool lineFixWeldEnv = System.Environment.GetEnvironmentVariable("PSX_CITY_LINEFIX_WELD") != "0";
        /// <summary>3. OVERLAPS (census class b): every column span reached 2 mm past both of its sections and every cut dash
        /// 2 mm under the strips beside it (ColumnOverlapM), so a T-vertex could not open a crack: two sheets lying over each
        /// other in a 4 mm band at every span end of a marked road, both tiles' at a tile border (the census read b at 42 %
        /// of tile borders, 63 % of joints). With the weld closing the T-vertices the laps go: every piece ends ON its
        /// section and its neighbour's edge. Paint moves 2 mm at most, along the road. PSX_CITY_LINEFIX_LAPS=1 keeps them.</summary>
        public static bool LineFixLapsOff => LineFixWeldOn && lineFixLapsEnv;
        static readonly bool lineFixLapsEnv = System.Environment.GetEnvironmentVariable("PSX_CITY_LINEFIX_LAPS") != "1";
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
    }
}
