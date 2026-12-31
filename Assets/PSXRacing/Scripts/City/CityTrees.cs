using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// CHARLOTTE'S TREES (plan WP-08, release R3). The owner, after driving
    /// it: "its all so barren and flat". Charlotte is one of the most wooded
    /// big cities in the country, and the city had not one tree.
    ///
    /// WHERE AND HOW MANY come from the present-day canopy map
    /// (<see cref="CityCanopy"/>, USDA Forest Service NLCD Tree Canopy Cover
    /// 2024), at REAL density (the owner, Q2): each 16 m square of a tile
    /// plants canopy x area / <see cref="CrownM2"/> trees - a crown of about
    /// 95 m2, so a fully wooded 60 m cell holds about 38 and a typical
    /// Charlotte tile 150-300. Phones plant <see cref="PhoneDensity"/> of
    /// that (Q2's lower tier). A tree only stands where the tile's
    /// <see cref="RoadsideOccupancy"/> mask is empty: never on pavement, in a
    /// clear zone, a sight triangle or a reserved corner, in a building or
    /// water, or under a deck. What the squares cannot plant (they are road)
    /// is planted in a second pass on free ground within
    /// <see cref="BesideRoadM"/> of a carriageway: the canopy the map shows
    /// over a street is the crowns of the trees beside it.
    ///
    /// Deterministic from the graph and the tile alone: every choice is a
    /// hash of the square's global index, and a square belongs to exactly
    /// one tile, so the same trees stand on every build and none is planted
    /// twice across a seam. Placed at runtime from the live graph, so when
    /// the lines release moves a road's edges the trees move with them.
    ///
    /// WHAT from the context: willow-oak rows in the old city (inside 4.5 km
    /// of uptown), 45% pine in the suburbs past it, crape myrtles along the
    /// commercial arterials, sycamores by the creeks. They wear the stage
    /// forest's sixteen-cell billboard atlas (the owner's CC0 retro tree
    /// pack, already shipped: 0 MB), and the dress - winter, spring, summer,
    /// fall, snow - is the atlas the city kit hands out for the calendar day.
    ///
    /// DRAWN as two crossed cards a tree (8 vertices), one merged mesh a tile
    /// on the Foliage layer: one draw, and one sun-map caster. A crown may
    /// overhang a road (Myers Park's arches), but nothing a card paints below
    /// <see cref="OverhangClearM"/> over that road may reach over its
    /// pavement: measured per billboard off the atlases (the city kit's
    /// low-reach table), the cards turned to 45 degrees to the road, the tree
    /// grown, shrunk, given another billboard or stood back until it fits. A
    /// third of the billboards paint leaves to the ground.
    ///
    /// Along every grounded freeway, where the map has woods, two rows of
    /// hardwoods just past the clear zone: the tree walls.
    ///
    /// SOLID within <see cref="TrunkReachM"/> of a carriageway, and only a
    /// trunk of <see cref="SolidTrunkM"/> or more (the owner kept the plan's
    /// Q15 default: trunks of 30 cm and up are solid, small trees break away).
    /// A crape myrtle, a dead snag or a young understory tree is BREAKAWAY: no
    /// collider, the car goes through it. The solid ones are handed to the
    /// city's <see cref="TreeTrunks"/> table (CityWorld), which stands a
    /// capsule only round the cars, on objects named <see cref="TrunkName"/>.
    /// Past TrunkReachM no car can reach one.
    ///
    /// NOT IN RACE RUN-OFF: the mask keeps the city routes' run-off clear
    /// (<see cref="RaceRunOff"/>).
    /// </summary>
    public static class CityTrees
    {
        /// <summary>Tools switch the trees off for an A/B (the budget probe).</summary>
        public static bool Enabled = true;
        /// <summary>Tools set a density tier (1 desktop, <see cref="PhoneDensity"/>
        /// phone); null takes the device's.</summary>
        public static float? DensityOverride;
        public const float PhoneDensity = 0.6f;
        public static float Density => DensityOverride ?? (Application.isMobilePlatform ? PhoneDensity : 1f);

        /// <summary>The mean crown a tree stands for, m2 (the plan's 80-110).</summary>
        public const float CrownM2 = 95f;
        /// <summary>At most this many trees a tile (times the density).</summary>
        public const int MaxPerTile = 400;
        public const float SquareM = 16f;
        const int Squares = 16;   // TileSize / SquareM
        /// <summary>The second pass plants what road squares could not this
        /// close to a carriageway's edge.</summary>
        public const float BesideRoadM = 14f;
        /// <summary>Set while a freeway wall tree is being planted.</summary>
        static bool wallNow;
        /// <summary>Freeway tree walls: a tree every this many metres, the
        /// first row this far past the clear zone (plus up to the jitter), a
        /// second row this far behind it where the canopy is twice the least
        /// a wall needs.</summary>
        const float LineStepM = 7f, LineFirstM = 1.6f, LineRowM = 5.5f, LineJitterM = 2f, LineCanopyMin = 0.2f;
        /// <summary>No two trunks of a tile closer than this: about a crown's
        /// radius, so crowns overlap as little as the canopy lets them (random
        /// points piled half the crowns of a 30% canopy onto each other).</summary>
        public const float MinSpacingM = 6f;
        /// <summary>How far off a road's drawn edge a card's leaves below
        /// OverhangClearM stay when it is planted (the audit holds them to
        /// 0.4 m: this is that plus the difference between the piece a tree
        /// is fitted against and the exact line the audit reads).</summary>
        const float LeafMarginM = 0.65f;
        /// <summary>A trunk this close to a grounded carriageway's edge gets a
        /// collider.</summary>
        public const float TrunkReachM = 25f;
        /// <summary>Q15 (plan default, kept by the owner): a trunk this thick
        /// at chest height or more is solid; a smaller tree breaks away.</summary>
        public const float SolidTrunkM = 0.30f;
        public const string TrunkName = "TreeTrunk";
        /// <summary>Solid up to here (a car's roof and then some; TreeTrunks').</summary>
        public const float TrunkHeightM = 4f;
        /// <summary>The base sits this far into the ground, so a sloped
        /// lattice never shows daylight under a card.</summary>
        public const float SinkM = 0.3f;
        /// <summary>What a card paints below this height over a road must not
        /// reach over its pavement.</summary>
        public const float OverhangClearM = 4.2f;
        public const int FoliageLayer = 10;

        // ------------------------------------------------------------------
        //  THE WOODS (trees-1214, 2026-12-14). The owner, with two road-level
        //  photos of I-485's west side: "the very low density of trees versus
        //  real images of the area". His photos: the shoulder, a mown verge,
        //  then an unbroken wall of mixed pine and hardwood several trees
        //  deep on both sides; the grass median has none.
        //
        //  MEASURED (CityRefSpots.RunWoods): the woods ARE in the canopy map
        //  (39 % of the ground within 20 km of Uptown), and were PLACED TOO
        //  THIN: one tree per CrownM2 (95 m2) of canopy - the count that
        //  makes the map's cover seen from above - which stands a closed
        //  wood's trunks 10 m apart (the map never reads over 88 %), where a
        //  wood seen from the road is a stem every 4-6 m; a freeway's wall
        //  was two rows taken OUT OF that count and only where the 60 m cell
        //  the row stands in read 20 / 40 % (a cell at a freeway's edge is
        //  half pavement and verge); and a tile stopped at MaxPerTile (400).
        //
        //  WITH THE WOODS ON:
        //    * a freeway's wall is a SKIRT of young trees (leaves to the
        //      ground, two a station) and WoodsWallRows rows behind it, a
        //      stem every WoodsStepM, the rows WoodsRowM apart and staggered,
        //      on every free cell of the mask behind the clear zone (unbuilt,
        //      unpaved, not water, no sign, lamp, noise wall or deck) -
        //      whatever the cell's canopy reads and over the square's count.
        //      Never on the MEDIAN side (another carriageway within
        //      WoodsMedianM that way) nor in a ramp's gore (a ramp within
        //      WoodsGoreM): those stay grass. A freeway's RAMP takes the
        //      wall the same way on its side away from the freeway, but not
        //      within WoodsRampEndM of a foot that meets a street;
        //    * LEVEL 2 only: a square of woods (canopy WoodsCanopyMin or
        //      more) plants a stem per WoodsM2 of canopy, WoodsSpacingM apart
        //      at least; any other square (street and yard trees) one per
        //      WoodsYardM2; a tile holds WoodsMaxPerTile from the canopy;
        //    * a tile holds WoodsHardCap in all (CityMeshTrees' slot is sized
        //      to it).
        //  PSX_CITY_WOODS=0 / 1 / 2 (WoodsLevel). Built into the city tiles:
        //  a city bake.
        // ------------------------------------------------------------------
        /// <summary>THE LEVEL (PSX_CITY_WOODS): 0 the old planting; 1 THE EDGES (rounds 2 and 3, below: a wood's edge behind
        /// every freeway's and ramp's verge, the trees deep in a wood as cards; every other tree as the old planting);
        /// 2 THE EDGES ON EVERY ROAD (the same edge where forest stands behind any road, and street rows). The default
        /// is <see cref="WoodsDefaultLevel"/>, set by the rounds' measures (HANDOFF, TREES-1214 rounds 2 and 3). Round 2's look
        /// is PSX_CITY_WOODS_STYLE=2 (WoodsRound3Default). Round 1's wall
        /// (a skirt of two and two rows of models) is still PSX_CITY_WOODS_STYLE=1.</summary>
        public static int WoodsLevel { get; private set; }
        public const int WoodsDefaultLevel = 1;
        public static bool WoodsOn;
        public static int WoodsWallRows, WoodsMaxPerTile;
        public static float WoodsM2, WoodsYardM2;
        /// <summary>No tile plants more than this with the woods on (CityMeshTrees.PerSlot holds it).</summary>
        public static int WoodsHardCap;

        // ------------------------------------------------------------------
        //  ROUND 2 (12-14, the coordinator's read of round 1's sheet: "it is
        //  not his photo ... the crowns start 4 to 6 m up, bare trunks stand
        //  on mown lawn, and sky shows between stems"). THE EDGE, judged from
        //  the driver's seat (CityRefSpots.RunWoods' band measure):
        //    * WoodsStyle 2: a wood's face is a SKIRT two lines deep (five
        //      young trees a station, leaves to the ground, 3.5 to 8 m),
        //      WoodsWallRows rows of tall forest trees behind it, and
        //      WoodsBackRows rows of BACKDROP trees behind those;
        //    * a BACKDROP tree is drawn as its two crossed cards at every
        //      distance (CityMeshTrees draws them in one mesh a tile; the
        //      tile's own card mesh holds the same cards): it never changes
        //      form, so it cannot pop, and it costs eight vertices;
        //    * WoodsDeepCards: a tree DEEP in a wood (its square and the eight
        //      round it read WoodsDeepCanopy or more, the land cover calls it
        //      forest, no road within
        //      NearReachM) is a backdrop tree too - no road sees it but
        //      through the wood's own edge. That pays for the skirt;
        //    * WoodsAllRoads: the same edge where the land cover has FOREST
        //      behind any road's clear zone (CityCanopy.ForestClass), and a
        //      STREET ROW (a tree every other station, each side) along
        //      streets and arterials the survey has under canopy;
        //    * the pine share of a wall or edge follows the forest class.
        //  A tree's part is carried in Tree.stem, below zero (a street tree's
        //  clear stem is above it; every reader asks stem > 0 or <= 0), so
        //  the tile file's format does not change.
        // ------------------------------------------------------------------
        // ------------------------------------------------------------------
        //  ROUND 3 (trees-1214, 2026-12-14; the coordinator on round 2's sheet:
        //  the edge is closed from the grass up, but his wall is PINE - dark, one
        //  colour, even-topped - ours mottled broadleaf with bright young trees
        //  in the skirt, open in winter, and the hidden-sign count rose).
        //  WoodsStyle 3 is round 2's planting with
        //    * NOTHING HIDDEN: in a tile that holds an edge no tree at all stands
        //      within reach of a guide, exit or bridge sign's line from its
        //      driver - the tile's own signs' and the next tiles' (a face is read
        //      from 150 m up the road: CitySigns.GuideSightLines); an edge's skirt
        //      keeps 9 m off, its tall and backdrop trees 11 m, any other tree 12;
        //    * THE WALL IS PINE: the edge's own rows take more than half pine by
        //      the land cover's class (WoodsWallPine), the near backdrop row all
        //      pine, the far one a pine and a low hardwood filler;
        //    * THE EVEN TOP: tall row 20 to 22.5 m, pine backdrop 21.5 to 24 m;
        //    * the skirt's models are the kit's dark evergreen saplings and the
        //      edge stands on a forest floor (both CityMeshTrees: no bake data).
        //  The same sign rule runs in WoodsStyle 2 (a fault, not a look).
        //  ROUND 4 (WoodsStyle 4; NOT the default - WoodsRound4Default): round 3
        //  with the land cover's share of the tall row's pines (evergreen forest
        //  75 %, mixed 40 %, else 10 %) planted as cards that CityMeshTrees draws
        //  with the owned pine's own lit picture. It stays off until that card's
        //  light match holds at noon AND at night (CityMeshTrees, THE WALL'S PINES).
        // ------------------------------------------------------------------
        /// <summary>1 round 1's wall, 2 round 2's edge, 3 round 3's (round 2's planting; the look: WoodsR3), 4 round 4's (WoodsR4).</summary>
        public static int WoodsStyle;
        public static int WoodsBackRows;
        public static bool WoodsAllRoads, WoodsDeepCards;
        /// <summary>Round 2 is level 1 (the default level); round 1's wall is then gone from the levels.</summary>
        public const bool WoodsRound2Default = true;
        /// <summary>Round 3's look is the default edge (set by the round's own checks; false: round 2's look stays).</summary>
        public const bool WoodsRound3Default = true;
        /// <summary>Round 3's look is on (the pines, the dark skirt, the even top, the forest floor).</summary>
        public static bool WoodsR3 => WoodsOn && WoodsStyle >= 3;
        /// <summary>(round 4) THE PINE: the owned pine's own lit card in an edge's backdrop (CityMeshTrees), the near backdrop row at the
        /// pine's own height (25 to 28 m) so its crown tops the wall and its bole stands behind the tall row. The default edge only
        /// if the round's light match passed (WoodsRound4Default); PSX_CITY_WOODS_STYLE=4 / 3.</summary>
        public static bool WoodsR4 => WoodsOn && WoodsStyle >= 4;
        public const bool WoodsRound4Default = false;
        /// <summary>An edge keeps off the sight lines of the NEXT tiles' guide signs too (round 3; tools switch it off to show round 2 as it shipped).</summary>
        public static bool WoodsSignNeighbours = true;
        /// <summary>Level 1 plants the edges on every road and the street rows too (set by the round's cost measure).</summary>
        public const bool WoodsAllRoadsAtOne = false;
        /// <summary>A tree's part, carried in Tree.stem: the skirt, the tall row, a backdrop tree deep in a wood, a backdrop row behind an edge
        /// (IsCard: the last two are drawn as cards at every distance).</summary>
        public const float StemSkirt = -1f, StemWallRow = -2f, StemCard = -3f, StemBackRow = -4f;
        public static bool IsCard(in Tree t) => t.stem <= StemCard;
        const float WoodsDeepCanopy = 0.6f, WoodsStreetMin = 0.30f, WoodsForestEdgeMin = 0.5f;
        /// <summary>Model trees (not backdrop cards) a tile may hold with the woods on: what CityMeshTrees' slot holds.</summary>
        public const int WoodsModelCap = 640;

        static float skirtH, tallK = 1f, fixH;
        /// <summary>(round 3) The pine share of an edge's own rows by land cover: deciduous or none, mixed, evergreen (PSX_CITY_WOODS_WALLPINE="a,b,c").</summary>
        public static readonly float[] WoodsWallPine = EnvF3("PSX_CITY_WOODS_WALLPINE", 0.55f, 0.75f, 0.90f);
        /// <summary>(round 3) How an edge's tall-row PINE is drawn: 0 the kit's model through the forest's levels (round 2; THE DEFAULT: by
        /// picture a card 20 m from the lane is coarse beside the models, and the owned pine's picture failed its light match), 1 a card at every
        /// distance (one form; CityMeshTrees gives it the owned pine's picture when the kit has it). PSX_CITY_WOODS_PINEFORM.</summary>
        public static int WoodsPineForm = EnvI("PSX_CITY_WOODS_PINEFORM", 0);
        /// <summary>(round 4) THE OWNED PINE'S LIT CARD IN THE TALL ROW: of an edge's tall-row pines, the land cover's share (evergreen
        /// forest 75 %, mixed 40 %, deciduous or none 10 %) are cards wearing the owned pine's own picture (StemPineRow; CityMeshTrees
        /// lights them as the trees beside them), the rest the kit's dark models as in round 3. The skirt's taller line and the laurel
        /// stand in front of their boles. PSX_CITY_WOODS_PINEROW=0 / 1; PSX_CITY_WOODS_PINESHARE=0..1 one share everywhere (tools).</summary>
        public static bool WoodsPineRow = EnvI("PSX_CITY_WOODS_PINEROW", 1) != 0;
        public static float WoodsPineShareAll = EnvF("PSX_CITY_WOODS_PINESHARE", -1f);
        /// <summary>(round 4, tools) the backdrop's near row at the owned pine's own height (25 to 28 m) and its pines the owned pine's
        /// card by the same share: by picture nothing of it shows behind the tall row from the near lane. PSX_CITY_WOODS_PINEBACK=1; default off.</summary>
        public static bool WoodsPineBack = EnvI("PSX_CITY_WOODS_PINEBACK", 0) != 0;
        /// <summary>The share of an edge's pines at a place that wear the owned pine's card: by the land cover's forest class.</summary>
        public static float WoodsPineShareAt(float x, float z)
        {
            if (WoodsPineShareAll >= 0f) return WoodsPineShareAll;
            int c = CityCanopy.ForestClass(x, z);
            return c == CityCanopy.ClassEvergreen ? 0.75f : c == CityCanopy.ClassMixed ? 0.40f : 0.10f;
        }
        /// <summary>Whether the pine card at a foot is one of that share (the same answer at planting and at drawing).</summary>
        public static bool WoodsPineShareHas(Vector3 foot) => Hash01(Mathf.RoundToInt(foot.x * 4f), Mathf.RoundToInt(foot.z * 4f), 91) < WoodsPineShareAt(foot.x, foot.z);
        /// <summary>A tall-row pine drawn as a card (IsCard).</summary>
        public const float StemPineRow = -5f;
        static int classNow;
        /// <summary>What the edges planted since a tool last cleared it: skirt, tall row, backdrop row, street row, deep trees made backdrop.</summary>
        public static readonly int[] EdgeCount = new int[5];

        static CityTrees()
        {
            string s = System.Environment.GetEnvironmentVariable("PSX_CITY_WOODS");
            SetWoods(s == "0" ? 0 : s == "1" ? 1 : s == "2" ? 2 : WoodsDefaultLevel);
        }
        /// <summary>Set the level (the game: once, from PSX_CITY_WOODS; tools flip it and build the tiles again).
        /// 0 OLD. With <see cref="WoodsRound2Default"/>: 1 THE EDGES (round 2), 2 the edges on every road and the street rows.
        /// Without it: 1 round 1's walls, 2 round 2's edges.</summary>
        public static void SetWoods(int level)
        {
            WoodsLevel = Mathf.Clamp(level, 0, 2);
            WoodsOn = WoodsLevel > 0;
            bool r2 = WoodsLevel == 2 || (WoodsLevel == 1 && WoodsRound2Default);
            bool dense = WoodsLevel == 2 && WoodsRound2Default;
            // (round 3 is round 2's edge with the look of THE DARK EVEN MASS below; PSX_CITY_WOODS_STYLE=2 is round 2's look, 1 round 1's wall)
            WoodsStyle = EnvI("PSX_CITY_WOODS_STYLE", r2 ? (WoodsRound4Default ? 4 : WoodsRound3Default ? 3 : 2) : 1);
            // (level 2 is level 1's edge on every road and the street rows: what the round measured as "r2all")
            WoodsWallRows = EnvI("PSX_CITY_WOODS_ROWS", WoodsStyle >= 2 ? 1 : 2);
            WoodsBackRows = EnvI("PSX_CITY_WOODS_BACKROWS", WoodsStyle >= 2 ? 2 : 0);
            // (the coordinator, 12-14 10:35: the freeway wall first; the other roads once it passes. Level 2 has them; level 1
            // only with WoodsAllRoadsAtOne. PSX_CITY_WOODS_ALLROADS=0 / 1 overrides.)
            string ar = System.Environment.GetEnvironmentVariable("PSX_CITY_WOODS_ALLROADS");
            WoodsAllRoads = WoodsStyle >= 2 && (ar == "1" || (ar != "0" && (dense || WoodsAllRoadsAtOne)));
            WoodsDeepCards = WoodsStyle >= 2 && System.Environment.GetEnvironmentVariable("PSX_CITY_WOODS_DEEPCARDS") != "0";
            WoodsM2 = EnvF("PSX_CITY_WOODS_M2", CrownM2);
            WoodsYardM2 = EnvF("PSX_CITY_WOODS_YARD_M2", CrownM2);
            WoodsMaxPerTile = EnvI("PSX_CITY_WOODS_CAP", MaxPerTile);
            WoodsHardCap = EnvI("PSX_CITY_WOODS_HARDCAP", WoodsStyle >= 2 ? 1600 : 640);
        }
        /// <summary>THE SKIRT: in front of the wall's first row a row of young trees, leaves to the ground, two a
        /// station (the owner's photos: the wood's edge is low and leafy, the tall stems stand behind it; a wall of
        /// forest-grown trees alone is bare trunks with the ground seen between them). They break away (Q15).</summary>
        public static bool WoodsSkirt = System.Environment.GetEnvironmentVariable("PSX_CITY_WOODS_SKIRT") != "0";
        const float WoodsSkirtDeepM = 3.5f, WoodsSkirtSpacingM = 2.6f;
        /// <summary>The wall stands only where the canopy survey reads this much in the point's cell or in the
        /// cell <see cref="WoodsEdgeOutM"/> farther out (PSX_CITY_WOODS_EDGE; 0: on every free cell).</summary>
        public static float WoodsEdgeMin = EnvF("PSX_CITY_WOODS_EDGE", 0.30f);
        const float WoodsEdgeOutM = 45f;
        static bool skirtNow;
        public const float WoodsCanopyMin = 0.5f;
        const float WoodsStepM = 6.5f, WoodsRowM = 5.5f, WoodsJitterM = 1.5f, WoodsSpacingM = 4.5f;
        const float WoodsMedianM = 150f, WoodsGoreM = 40f, WoodsRampEndM = 60f;   // (150: a wide median or an interchange's infield between two carriageways stays grass too; 70 planted the Uptown Loop's)
        /// <summary>A road that is not a freeway or one of its ramps meets this node (a ramp's foot at a street).</summary>
        static bool NodeMeetsStreet(CityMap map, int node)
        {
            foreach (int oi in map.nodeEdges[node]) if (map.edges[oi].cls < 5) return true;
            return false;
        }
        /// <summary>A tile's trees from the canopy at most (times the density).</summary>
        public static int TileCap => WoodsOn ? Mathf.Min(WoodsMaxPerTile, WoodsHardCap) : MaxPerTile;
        /// <summary>The ground a tree stands for in a square of this canopy, m2.</summary>
        static float M2For(float canopy) => !WoodsOn ? CrownM2 : canopy >= WoodsCanopyMin ? WoodsM2 : WoodsYardM2;
        static int EnvI(string k, int d) { var s = System.Environment.GetEnvironmentVariable(k); return s != null && int.TryParse(s, out int v) ? v : d; }
        static float EnvF(string k, float d)
        {
            var s = System.Environment.GetEnvironmentVariable(k);
            return s != null && float.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : d;
        }
        static float[] EnvF3(string k, float a, float b, float c)
        {
            var r = new[] { a, b, c };
            var s = System.Environment.GetEnvironmentVariable(k);
            if (string.IsNullOrEmpty(s)) return r;
            var p = s.Split(',');
            for (int i = 0; i < 3 && i < p.Length; i++)
                if (float.TryParse(p[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v)) r[i] = v;
            return r;
        }
        /// <summary>The spacing the next tree planted keeps (<see cref="Take"/>).</summary>
        static float spacingNow = MinSpacingM;
        /// <summary>The row of the freeway wall being planted (species: more pines behind the front).</summary>
        static int wallRow;
        /// <summary>What became of every freeway wall point inside its tile since a tool last cleared it:
        /// 0 planted, 1 the cell's canopy under the row's least (OLD), 2 the square's count full (OLD),
        /// 3 refused by the mask, spacing or the low leaves, 4 the median side or a ramp's gore (NEW), 5 the tile full.</summary>
        public static readonly int[] WallWhy = new int[6];
        public static readonly string[] WallWhyNames = { "planted", "canopy cell under the least", "square's count full", "mask / spacing / low leaves", "median side or gore", "tile full" };
        static readonly HashSet<int> wallSegs = new HashSet<int>();

        /// <summary>(round 2) The side of a DIVIDED road's carriageway that is its median: another one-way
        /// carriageway of class 2 or more within 60 m that way. It stays as it is.</summary>
        static bool DividedSideShut(CityMap map, int ownEdge, Vector2 c, Vector2 outward)
        {
            var far = c + outward * 60f;
            wallSegs.Clear();
            map.EdgeSegsInRect(Vector2.Min(c, far) - Vector2.one, Vector2.Max(c, far) + Vector2.one, wallSegs);
            foreach (int packed in wallSegs)
            {
                int ei = packed >> 12, si = packed & 0xFFF;
                if (ei == ownEdge) continue;
                var e = map.edges[ei];
                if (e.tunnel || e.link || !e.oneway || e.cls < 2 || si + 1 >= e.pts.Length) continue;
                if (RoadsideOccupancy.SegSegDistance(c, far, e.pts[si], e.pts[si + 1]) < 0.05f) return true;
            }
            return false;
        }

        /// <summary>(round 2) The last tree planted takes a part (<see cref="StemSkirt"/>, <see cref="StemWallRow"/>, <see cref="StemCard"/>).</summary>
        static void MarkLast(TreeTile tt, float part)
        {
            int n = tt.trees.Count - 1;
            if (n < 0) return;
            var t = tt.trees[n];
            if (t.stem > 0f) return;   // (a street tree in its grate keeps its clear stem)
            t.stem = part;
            tt.trees[n] = t;
        }

        /// <summary>
        /// (round 2) ONE STATION OF AN EDGE, one side of a road piece. kind 0: a freeway's wall (a skirt two lines
        /// deep, the tall rows, the backdrop rows); 1: a wood's edge on any other road (one skirt line, one tall
        /// row, two backdrop rows at most); 2: a street row (one tree, every other station). Every point is asked
        /// of the mask like any other tree; the skirt and the rows are models up to <paramref name="edgeModels"/>'
        /// cap a tile, the backdrop rows cards.
        /// </summary>
        static void PlantEdge(CityMap map, RoadsideOccupancy occ, TreeTile tt, Vector2 min, float density, float distUp,
                              RoadsideOccupancy.Piece pc, int st, Vector2 c, Vector2 d, Vector2 nrm, int side, int kind, ref int edgeModels)
        {
            float off0 = pc.hw + pc.clear + LineFirstM;
            float size = CityMeshes.TileSize;
            bool Try(float off, float along, int salt, float part, float h, float tall, int row, float spacing)
            {
                var p = c + nrm * (side * off) + d * (along * WoodsStepM);
                if (p.x < min.x || p.y < min.y || p.x >= min.x + size || p.y >= min.y + size) return false;
                if (density < 1f && Hash01(pc.edge, st, 2900 + side * 3 + salt) > density) return false;
                if (tt.trees.Count >= WoodsHardCap) { WallWhy[5]++; return false; }
                // (nothing hidden that must be seen: no edge tree's crown on a guide sign's line from its driver - a skirt tree
                // keeps WoodsSignClearM off it, a tall or backdrop tree, whose crown is 5 to 8 m out, WoodsSignClearTallM)
                // (round 3: the skirt is 7 to 9 m young pine, wider than round 2's young beech: 9 m - I-85's ramp sign #5 stood a third covered)
                if (NearSignLine(p, part == StemSkirt ? (WoodsR3 ? WoodsSignClearSkirt3M : WoodsSignClearM) : WoodsSignClearTallM)) { WallWhy[3]++; return false; }
                wallNow = part != 0f; wallRow = row; skirtNow = part == StemSkirt; skirtH = h; tallK = tall; spacingNow = spacing;
                fixH = part != StemSkirt && part != 0f ? h : 0f;
                bool ok = TryPlant(map, occ, tt, p, pc.edge, st, 2800 + side * 3 + salt, 0f, distUp, -1f);
                wallNow = false; wallRow = 0; skirtNow = false; skirtH = 0f; tallK = 1f; fixH = 0f; spacingNow = MinSpacingM;
                if (ok)
                {
                    if (part != 0f) MarkLast(tt, part);
                    int x = Mathf.FloorToInt((p.x - min.x) / SquareM), z = Mathf.FloorToInt((p.y - min.y) / SquareM);
                    squarePlaced[z * Squares + x]++;
                    tt.lined++;
                }
                WallWhy[ok ? 0 : 3]++;
                return ok;
            }
            float J(int salt) => Hash01(pc.edge, st, 2700 + side * 3 + salt);
            if (kind == 2)
            {
                // a street row: a grown tree every other station, just behind the clear zone
                if ((st & 1) == 0 && Try(off0 - 0.4f + J(1), (J(2) - 0.5f) * 0.6f, 1, 0f, 0f, 1f, 0, MinSpacingM)) EdgeCount[3]++;
                return;
            }
            // THE SKIRT: young trees, leaves to the ground - a low line in front, a taller one behind it
            for (int k = 0; k < 3; k++)
                if (edgeModels < WoodsEdgeModelCap && Try(off0 + J(10 + k) * 1.0f, (k + 0.5f) / 3f - 0.5f + (J(20 + k) - 0.5f) * 0.12f, 10 + k, StemSkirt, Mathf.Lerp(4.4f, 7f, J(30 + k)), 1f, 0, 1.9f))
                { edgeModels++; EdgeCount[0]++; }
            if (kind == 0)
                for (int k = 0; k < 2; k++)
                    if (edgeModels < WoodsEdgeModelCap && Try(off0 + 2.4f + J(40 + k) * 0.8f, (k + 0.25f) / 2f - 0.5f + (J(50 + k) - 0.5f) * 0.15f, 40 + k, StemSkirt, Mathf.Lerp(8f, 10.5f, J(60 + k)), 1f, 0, 2.4f))
                    { edgeModels++; EdgeCount[0]++; }
            // THE TALL ROWS: forest trees, models
            float offR = off0 + (kind == 0 ? 5.2f : 3.6f);
            int rows = kind == 0 ? WoodsWallRows : 1;
            // (round 3) THE EVEN TOP: the tall row 20 to 22.5 m, the backdrop rows behind it 21.5 to 24 m (his wall's top is nearly level)
            bool r3 = WoodsR3 && kind == 0;
            for (int r = 0; r < rows; r++)
                if (edgeModels < WoodsEdgeModelCap && Try(offR + r * WoodsRowM + J(70 + r) * WoodsJitterM, (r & 1) * 0.5f - 0.25f + (J(80 + r) - 0.5f) * 0.4f, 70 + r, StemWallRow, r3 ? Mathf.Lerp(20f, 22.5f, J(75 + r)) : 0f, 1f, r, WoodsSpacingM))
                {
                    EdgeCount[1]++;
                    // (round 3) a tall-row PINE is a card at every distance: one form, nothing to pop (CityMeshTrees draws it with
                    // the owned pine's picture when the kit has it); a hardwood is a model, as before
                    int last = tt.trees.Count - 1;
                    // (round 4: the land cover's share of them, the owned pine's lit card - WoodsPineRow; the rest stay the kit's dark models)
                    if (r3 && tt.trees[last].species == Species.Pine && tt.trees[last].stem == StemWallRow
                        && (WoodsPineForm == 1 || (WoodsR4 && WoodsPineRow && WoodsPineShareHas(tt.trees[last].foot))))
                    { var pt = tt.trees[last]; pt.stem = StemPineRow; tt.trees[last] = pt; }
                    else edgeModels++;
                }
            // THE BACKDROP ROWS: cards at every distance, two a station, taller than the game's own cards
            int back = kind == 0 ? WoodsBackRows : Mathf.Min(WoodsBackRows, 2);
            float offB = offR + rows * WoodsRowM - 1f;
            for (int b = 0; b < back; b++)
                for (int k = 0; k < 2; k++)
                {
                    // (round 3) THE TOP LINE IS PINE: the near backdrop row all pine, 21.5 to 24 m; the far row a pine and a
                    // HARDWOOD FILLER of 15.5 to 18.5 m - a full round crown below the top line, which closes what the pines'
                    // open crowns leave (by picture: with pines alone the sky showed through beside the seat; the hardwood
                    // cards at the top line stood out bright and coarse over the tall row)
                    bool filler = r3 && b == 1 && k == 0;
                    forceSpecies = r3 ? (int)(filler ? Species.Hardwood : Species.Pine) : -1;
                    // (round 4: the near row's pines at the owned pine's own height - the crowns over the tall row, the boles behind it)
                    float bh = !r3 ? 0f : filler ? Mathf.Lerp(15.5f, 18.5f, J(120 + b * 2 + k)) : WoodsR4 && WoodsPineBack && b == 0 ? Mathf.Lerp(25f, 28f, J(120 + b * 2 + k)) : Mathf.Lerp(21.5f, 24f, J(120 + b * 2 + k));
                    if (Try(offB + b * 4.6f + J(90 + b * 2 + k) * 1.5f, (k + ((b & 1) * 0.5f)) / 2f - 0.5f + (J(110 + b * 2 + k) - 0.5f) * 0.3f, 90 + b * 2 + k, StemBackRow, bh, r3 ? 1f : 1.4f, 1 + b, 3.6f))
                        EdgeCount[2]++;
                    forceSpecies = -1;
                }
        }
        static readonly List<(Vector2 a, Vector2 b)> signLines = new List<(Vector2, Vector2)>(16);
        // (the lines are the TILE'S OWN signs': a sign read from the next tile is not known when this one is planted)
        const float WoodsSignClearM = 6f, WoodsSignClearSkirt3M = 9f, WoodsSignClearTallM = 11f, WoodsSignClearAllM = 12f;
        static bool NearSignLine(Vector2 p, float clear)
        {
            foreach (var (a, b) in signLines) if (RoadsideOccupancy.DistToSeg(p, a, b) < clear) return true;
            return false;
        }
        /// <summary>The skirt and tall rows of the edges a tile may hold as models (a freeway through a tile with
        /// woods on both sides: 39 stations x 2 sides x 6).</summary>
        const int WoodsEdgeModelCap = 480;

        /// <summary>(round 2) What does not fit CityMeshTrees' slot is drawn as its card: the last model trees
        /// planted past <see cref="WoodsModelCap"/> take the backdrop's part (a street tree never does).</summary>
        static void CapModels(TreeTile tt)
        {
            int models = 0;
            for (int i = 0; i < tt.trees.Count; i++)
            {
                var t = tt.trees[i];
                if (IsCard(t)) continue;
                if (++models <= WoodsModelCap || t.stem > 0f) continue;
                t.stem = StemCard;
                tt.trees[i] = t;
                EdgeCount[4]++;
            }
        }

        /// <summary>The side of a freeway piece is its MEDIAN (another freeway carriageway within
        /// WoodsMedianM that way) or a ramp's GORE (a ramp within WoodsGoreM): it stays grass.</summary>
        static bool WallSideShut(CityMap map, int ownEdge, Vector2 c, Vector2 outward)
        {
            var far = c + outward * WoodsMedianM;
            wallSegs.Clear();
            map.EdgeSegsInRect(Vector2.Min(c, far) - Vector2.one, Vector2.Max(c, far) + Vector2.one, wallSegs);
            var gore = c + outward * WoodsGoreM;
            foreach (int packed in wallSegs)
            {
                int ei = packed >> 12, si = packed & 0xFFF;
                if (ei == ownEdge) continue;
                var e = map.edges[ei];
                if (e.tunnel || (!e.link && e.cls < 5) || si + 1 >= e.pts.Length) continue;
                if (RoadsideOccupancy.SegSegDistance(c, e.link ? gore : far, e.pts[si], e.pts[si + 1]) < 0.05f) return true;
            }
            return false;
        }

        public enum Species : byte { Oak, Hardwood, Pine, Myrtle, Sycamore, Bare }
        static readonly byte[][] Cells =
        {
            new byte[] { 8, 9, 10, 11 },                 // willow oak: the atlas's oaks and greens
            new byte[] { 0, 1, 2, 4, 6, 8, 9, 10, 11 },  // mixed hardwood woods
            new byte[] { 12, 13, 14 },                   // pine (the atlas's conifers)
            new byte[] { 3, 5, 7 },                      // crape myrtle: the small reds
            new byte[] { 0, 4, 6 },                      // sycamore: the big golds
            new byte[] { 15 },                           // a dead or bare one
        };
        static readonly Vector2[] Heights =
        {
            // broadleaf cards are square and paint a crown 0.9 of their width:
            // 11.5-16 m is a crown of about 118 m2. The count is the plan's
            // (canopy x area / CrownM2, 95 m2); crowns planted at random overlap,
            // and at 95 m2 the canopy they drew within 25 m of the roads came
            // out 5-7 points under the map (tree audit). Charlotte's willow
            // oaks are 15-20 m trees.
            new Vector2(11.5f, 16f), new Vector2(11f, 16.5f), new Vector2(15f, 22f),
            new Vector2(5f, 7.5f), new Vector2(13f, 17.5f), new Vector2(9f, 12f),
        };
        static bool Conifer(Species s) => s == Species.Pine;
        static float CardWidth(Species s, float h) => h * (Conifer(s) ? 0.62f : 1f);

        /// <summary>
        /// The trunk's diameter at chest height, metres, from the tree's height
        /// (Q15 decides solid or breakaway on it). An open-grown street or yard
        /// hardwood thickens about 4 cm a metre of height (a 12 m willow oak
        /// is about 33 cm, a 16 m one 49 cm); a pine grown in a stand about
        /// 2.5 cm (15 m: 26 cm, 20 m: 38 cm). A crape myrtle is a clump of
        /// stems a hand or two thick, a young understory tree a sapling, and a
        /// dead snag's wood is rotten: all three break away, whatever their
        /// height.
        /// </summary>
        public static float TrunkDiameterM(Species s, float h, bool young)
        {
            if (young || s == Species.Myrtle) return 0.12f;
            if (s == Species.Bare) return 0f;
            return Mathf.Max(0.05f, Conifer(s) ? 0.025f * h - 0.12f : 0.04f * h - 0.15f);
        }

        /// <summary>Levels of the kit's low-reach table (twentieths, and 0).</summary>
        public const int ReachLevels = 21;
        /// <summary>Heights a tree too close to a road is tried at, as
        /// multiples of the one it drew: taller first (its foliage then starts
        /// higher), then shorter (a narrower card).</summary>
        static readonly float[] FitScales = { 1f, 1.15f, 1.3f, 0.85f, 0.7f };

        /// <summary>How far, as a fraction of the card's width, the tree a
        /// cell paints reaches out from its trunk below <paramref name="frac"/>
        /// of its height, in the widest of the five dresses (the city kit
        /// measured it off the atlases). Half the card without a kit.</summary>
        public static float LowReach(int cell, float frac)
        {
            if (frac <= 0f) return 0f;
            var kit = CityKit.Get();
            return LowReach(kit != null ? kit.treeLowReach : null, cell, frac);
        }

        /// <summary>As above off a table in hand (the planting reads the kit's
        /// once a tile, not once a road a billboard a size).</summary>
        static float LowReach(float[] t, int cell, float frac)
        {
            if (frac <= 0f) return 0f;
            if (t == null || t.Length < 16 * ReachLevels) return 0.5f;
            int L = Mathf.Clamp(Mathf.CeilToInt(frac * (ReachLevels - 1)), 0, ReachLevels - 1);
            return t[cell * ReachLevels + L];
        }
        static float[] reachTable;

        /// <summary>The crown a tree draws, as a radius in plan: 0.45 of a
        /// broadleaf card's width (the atlas paints its crown 0.9 of the cell
        /// at the widest), 0.275 of a conifer's (0.55). The audit measures the
        /// canopy the trees make with this.</summary>
        public static float CrownRadius(Tree t) => t.w * (Conifer(t.species) ? 0.275f : 0.45f);

        public struct Tree
        {
            public Vector3 foot;      // world, the base (sunk)
            public float h, w;        // card height and width
            public float r;           // trunk radius
            public float yawDeg;
            public byte cell;
            public Species species;
            /// <summary>Metres to the nearest grounded carriageway's edge.</summary>
            public float road;
            /// <summary>Trunk diameter at chest height (<see cref="TrunkDiameterM"/>).</summary>
            public float dbh;
            /// <summary>Stands a collider: within reach of a road, and a trunk
            /// of <see cref="SolidTrunkM"/> or more (Q15).</summary>
            public bool solid;
            /// <summary>An Uptown STREET TREE (the street dress, 2026-11-09):
            /// it stands in a grate on the sidewalk a metre behind the curb,
            /// where its walk put it (CityMeshes.DressSpan) - not on free
            /// ground of the mask - and breaks away in a race route's run-off.</summary>
            public bool street;
            /// <summary>A street tree's CLEAR STEM, metres above its foot
            /// (0: an ordinary tree, its billboard from the ground up): the
            /// billboard's trunk drawn this high, its crown above it
            /// (<see cref="LowReachM"/>, BuildMesh).</summary>
            public float stem;
        }

        /// <summary>A street tree's billboard, cut in two: the trunk is the
        /// cell's rows from <see cref="StreetTrunkV0"/> to <see cref="StreetCrownV0"/>
        /// of its height (bare trunk in every dress of the cells street trees
        /// wear), this share of the card's width either side of its middle;
        /// the crown is everything above.</summary>
        public const float StreetTrunkV0 = 0.01f, StreetCrownV0 = 0.05f, StreetTrunkHalf = 0.05f;
        /// <summary>The oak cells whose lowest twentieth is a bare brown trunk in every dress (the kit's
        /// low-reach table; cell 11's is a thin green stem, cell 10's carries leaves to the ground).</summary>
        static readonly byte[] StreetCells = { 8, 9 };
        /// <summary>The cell every street tree's trunk rows are read from.</summary>
        const int StreetTrunkCell = 8;

        /// <summary>How far from its trunk a tree paints anything at or below
        /// <paramref name="aboveFoot"/> metres over its foot, in metres along
        /// a card: the atlas's low reach - and for a street tree the trunk
        /// alone up to its clear stem, the crown's own reach above it.</summary>
        public static float LowReachM(in Tree t, float aboveFoot)
        {
            if (t.stem <= 0f) return LowReach(t.cell, aboveFoot / t.h) * t.w;
            if (aboveFoot <= t.stem) return StreetTrunkHalf * t.w;
            float frac = StreetCrownV0 + (aboveFoot - t.stem) / Mathf.Max(t.h - t.stem, 0.1f) * (1f - StreetCrownV0);
            return Mathf.Max(StreetTrunkHalf, LowReach(t.cell, frac)) * t.w;
        }

        public const int RejectOverhang = 8, RejectSpacing = 9, RejectCount = 10;
        public static readonly string[] RejectNames =
        {
            "pavement", "clear zone", "sight triangle", "corner spot", "building", "water", "under a deck", "lot, lamp or sign",
            "card over the road too low", "too close to another tree",
        };

        public class TreeTile
        {
            public int tx, tz;
            /// <summary>Trees the lots planted (PlantLots, the skyline pass).</summary>
            public int lotPlanted;
            public readonly List<Tree> trees = new List<Tree>();
            public Mesh mesh;
            public RoadsideOccupancy occ;
            /// <summary>The tile's signs (WP-23), placed on the mask before the
            /// trees; null when the signs are off or have no data.</summary>
            public CitySigns.SignTile signs;
            /// <summary>The tile's utility poles and wires, and its furniture
            /// mesh (the poles, wires and the tile's street lamps: WP-15),
            /// placed on the mask before the signs; null when there are none.</summary>
            public CityPoles.PoleTile poles;
            /// <summary>The tile's junction furniture (STOP signs, signals and
            /// their stop bars), placed on the mask FIRST (the plan's priority:
            /// junction furniture, poles, lamps, signs, trees); null when there
            /// is none.</summary>
            public CitySignals.SignalTile signals;
            /// <summary>The tile's roadside understory (CityUnderstory, planted
            /// on the mask after everything else); null when none stands.</summary>
            public CityUnderstory.UnderTile under;
            /// <summary>What the canopy asks this tile for (density applied,
            /// before the per-tile cap), and what was planted.</summary>
            public float wanted;
            public int solids, grown, shrunk, lined;
            /// <summary>The street dress: street trees planted, and grates left
            /// empty because no size of the tree keeps its low leaves off the lane.</summary>
            public int streetPlanted, streetNoFit;
            /// <summary>Trees within reach of a road that break away (Q15).</summary>
            public int breakaway;
            /// <summary>The solid trunks as the city's TreeTrunks table wants
            /// them: base (x, y, z) and radius.</summary>
            public List<Vector4> Trunks()
            {
                var l = new List<Vector4>(solids);
                foreach (var t in trees) if (t.solid) l.Add(new Vector4(t.foot.x, t.foot.y, t.foot.z, t.r));
                return l;
            }
            public readonly int[] rejects = new int[RejectCount];
            /// <summary>Milliseconds: the whole plant, and the mask's share of it.</summary>
            public float ms, occMs;
        }

        // ------------------------------------------------------------------

        static readonly List<Vector3> vScratch = new List<Vector3>(4096), nScratch = new List<Vector3>(4096);
        static readonly List<Vector2> uvScratch = new List<Vector2>(4096);
        static readonly List<int> tScratch = new List<int>(6144);
        static readonly float[] squareCanopy = new float[Squares * Squares];
        static readonly int[] squareQuota = new int[Squares * Squares], squarePlaced = new int[Squares * Squares];
        static readonly bool[] taken = new bool[RoadsideOccupancy.Res * RoadsideOccupancy.Res];

        /// <summary>Plant one tile. <paramref name="tm"/> is the tile's own
        /// CityMeshes build (its fill houses and lamps; the ground lattice it
        /// cached is what the trees stand on).</summary>
        public static TreeTile Build(CityMap map, CityMeshes.Trims trims,
            Dictionary<long, List<CityBuildings.B>> buildings, CityMeshes.TileMeshes tm, int tx, int tz)
        {
            var tt = new TreeTile { tx = tx, tz = tz };
            foreach (var _ in BuildSteps(map, trims, buildings, tm, tx, tz, tt)) { }
            return tt;
        }

        /// <summary>
        /// <see cref="Build"/> as resumable steps (city-build-hitches,
        /// 2026-10-29: a tile's tree frame was one frame, up to 63 ms in the
        /// editor): the occupancy mask, the junction furniture, the poles, the
        /// signs, the freeway tree walls a few pieces at a time, the planting
        /// passes a few rows of squares at a time, the lots, the mesh. The same
        /// code in the same order: a tile planted in steps is the tile planted
        /// in one go, provided nothing else touches the planting's scratch or
        /// the builder's lattice between the steps (CityWorld runs no tile job
        /// and no other tree frame while one is open). tt.ms is the work only.
        /// </summary>
        public static IEnumerable<int> BuildSteps(CityMap map, CityMeshes.Trims trims,
            Dictionary<long, List<CityBuildings.B>> buildings, CityMeshes.TileMeshes tm, int tx, int tz, TreeTile tt)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var min = new Vector2(tx * CityMeshes.TileSize, tz * CityMeshes.TileSize);
            float density = Density;
            bool signs = CitySigns.Enabled && CitySignData.Loaded;
            bool trees = Enabled && CityCanopy.Loaded;
            StepNow = "mask";

            // what the canopy asks for, square by square, and the tile's cap
            signLines.Clear();   // (the edges' sign lines are this tile's own: none of the last tile's)
            float wanted = 0f;
            if (trees)
                for (int z = 0; z < Squares; z++)
                    for (int x = 0; x < Squares; x++)
                    {
                        float c = CityCanopy.CellFraction(min.x + (x + 0.5f) * SquareM, min.y + (z + 0.5f) * SquareM);
                        squareCanopy[z * Squares + x] = c;
                        wanted += c * SquareM * SquareM / M2For(c) * density;
                    }
            tt.wanted = wanted;
            trees &= wanted >= 0.5f;
            // the furniture (WP-15): the poles, and the tile's lamps drawn with them
            bool furniture = CityPoles.Enabled || (tm != null && tm.lamps.Count > 0);
            bool junctions = CitySignals.Enabled && CitySignals.AnyIn(map, trims, tx, tz);
            bool under = CityUnderstory.Enabled;
            // the street dress: the trees this tile's walks stood grates for
            bool street = Enabled && CityMeshes.StreetDressOn && tm != null && tm.streetTrees.Count > 0;
            if (!trees && !signs && !furniture && !junctions && !under && !street) { tt.ms = (float)clock.Elapsed.TotalMilliseconds; yield break; }
            float cap = TileCap * density;
            float scale = wanted > cap ? cap / wanted : 1f;

            var kit = CityKit.Get();
            reachTable = kit != null ? kit.treeLowReach : null;
            var occ = RoadsideOccupancy.Build(map, trims, buildings, tm, tx, tz);
            tt.occ = occ;
            tt.occMs = (float)clock.Elapsed.TotalMilliseconds;
            clock.Stop(); yield return 0; clock.Start();
            // THE JUNCTION FURNITURE FIRST (the plan's priority: junction
            // furniture, poles, lamps, signs, trees): STOP signs and signal
            // poles take their ground on the mask before anything else
            if (junctions) { tt.signals = CitySignals.Build(map, trims, buildings, tm, occ, tx, tz); StepNow = "junctions"; }
            if (junctions) { clock.Stop(); yield return 0; clock.Start(); }
            // THE POLES NEXT (WP-15): their feet taken on the mask before the
            // signs and trees
            if (furniture) { tt.poles = CityPoles.Build(map, trims, buildings, tm, occ, tx, tz); StepNow = "poles"; }
            if (furniture) { clock.Stop(); yield return 0; clock.Start(); }
            // THE SIGNS (WP-23; the plan's priority: signs before trees):
            // they take their ground on the mask, and the trees keep off it
            if (signs) { tt.signs = CitySigns.Build(map, trims, buildings, tm, occ, tx, tz); StepNow = "signs"; }
            if (!trees)
            {
                // the street trees stand whatever the canopy map says of the tile
                if (street)
                {
                    System.Array.Clear(taken, 0, taken.Length);
                    PlantStreet(map, trims, occ, tt, tm);
                    BuildMesh(tt);
                }
                // the understory still grows on a treeless tile (a freeway's verges)
                if (under) { clock.Stop(); yield return 0; clock.Start(); tt.under = CityUnderstory.Build(map, occ, tx, tz); StepNow = "under"; }
                tt.ms = (float)clock.Elapsed.TotalMilliseconds;
                yield break;
            }
            if (signs) { clock.Stop(); yield return 0; clock.Start(); }
            StepNow = "walls";
            System.Array.Clear(taken, 0, taken.Length);
            float distUp = Vector2.Distance(min + Vector2.one * (CityMeshes.TileSize * 0.5f), map.uptown);
            // THE STREET TREES FIRST (the street dress): the canopy's own trees then keep their spacing from them
            if (street) PlantStreet(map, trims, occ, tt, tm);

            // every square's share
            for (int z = 0; z < Squares; z++)
                for (int x = 0; x < Squares; x++)
                {
                    int gx = tx * Squares + x, gz = tz * Squares + z;
                    float want = squareCanopy[z * Squares + x] * SquareM * SquareM / M2For(squareCanopy[z * Squares + x]) * density * scale;
                    int n = Mathf.FloorToInt(want);
                    if (Hash01(gx, gz, 1) < want - n) n++;
                    squareQuota[z * Squares + x] = n;
                    squarePlaced[z * Squares + x] = 0;
                }

            // THE FREEWAY TREE WALLS (plan: tree lines 15-25 m off freeways,
            // where the canopy map has woods): rows along every grounded
            // motorway carriageway just past its clear zone, a tree every
            // LineStepM, planted out of the share of the square each stands in
            // - so they decide where a wooded square's trees stand, never how
            // many.
            int wallPieces = 0;
            if (!WoodsOn)
            foreach (var pc in occ.pieces)
            {
                if ((++wallPieces & 7) == 0) { clock.Stop(); yield return 0; clock.Start(); }
                if (pc.deck) continue;
                var e = map.edges[pc.edge];
                if (e.link || e.cls < 5) continue;
                var d = pc.b - pc.a;
                float L = d.magnitude;
                if (L < 0.1f) continue;
                d /= L;
                var nrm = new Vector2(-d.y, d.x);
                for (float s = Mathf.Ceil(pc.sa / LineStepM) * LineStepM; s < pc.sb; s += LineStepM)
                {
                    int st = Mathf.RoundToInt(s / LineStepM);
                    var c = pc.a + d * (s - pc.sa);
                    for (int side = -1; side <= 1; side += 2)
                        for (int row = 0; row < 2; row++)
                        {
                            float off = pc.hw + pc.clear + LineFirstM + row * LineRowM + Hash01(pc.edge, st, 700 + side * 3 + row) * LineJitterM;
                            var p = c + nrm * (side * off) + d * ((Hash01(pc.edge, st, 710 + side * 3 + row) - 0.5f) * LineStepM * 0.6f);
                            if (p.x < min.x || p.y < min.y || p.x >= min.x + CityMeshes.TileSize || p.y >= min.y + CityMeshes.TileSize) continue;
                            int x = Mathf.FloorToInt((p.x - min.x) / SquareM), z = Mathf.FloorToInt((p.y - min.y) / SquareM);
                            int i = z * Squares + x;
                            float canopy = squareCanopy[i];
                            if (canopy < (row == 0 ? LineCanopyMin : LineCanopyMin * 2f)) { WallWhy[1]++; continue; }
                            if (squarePlaced[i] >= squareQuota[i]) { WallWhy[2]++; continue; }
                            wallNow = true;
                            bool ok = TryPlant(map, occ, tt, p, pc.edge, st, 800 + side * 3 + row, canopy, distUp, -1f);
                            wallNow = false;
                            if (ok) { squarePlaced[i]++; tt.lined++; }
                            WallWhy[ok ? 0 : 3]++;
                        }
                }
            }
            // THE WOODS (trees-1214): the wall several rows deep on every free cell behind the clear zone,
            // whatever the cell's canopy reads and over the square's count; the median side and the gores stay grass
            else if (WoodsStyle >= 2)
            {
                // ROUND 2, THE EDGES: a freeway's wall, a wood's edge on any other road, a street row (PlantEdge)
                // the lines the tile's guide, exit and bridge signs are read along (CitySigns.Face.viewer): the edges keep off them
                signLines.Clear();
                if (tt.signs != null)
                    foreach (var sf in tt.signs.faces)
                        if (sf.kind == CitySigns.Kind.Gantry || sf.kind == CitySigns.Kind.Guide || sf.kind == CitySigns.Kind.Bridge)
                            signLines.Add((new Vector2(sf.viewer.x, sf.viewer.z), new Vector2(sf.centre.x, sf.centre.z)));
                // (round 3) and the lines of the signs that stand in the next tiles: a face is read from 150 m up the road
                if (WoodsSignNeighbours && tt.signs != null) CitySigns.GuideSightLines(map, trims, min, min + Vector2.one * CityMeshes.TileSize, signLines);
                int edgeModels = 0;
                foreach (var pc in occ.pieces)
                {
                    if ((++wallPieces & 7) == 0) { clock.Stop(); yield return 0; clock.Start(); }
                    if (pc.deck) continue;
                    var e = map.edges[pc.edge];
                    bool freeway = e.cls >= 5;
                    if (!freeway && (!WoodsAllRoads || e.link)) continue;
                    bool rampA = freeway && e.link && NodeMeetsStreet(map, e.a), rampB = freeway && e.link && NodeMeetsStreet(map, e.b);
                    var d = pc.b - pc.a;
                    float L = d.magnitude;
                    if (L < 0.1f) continue;
                    d /= L;
                    var nrm = new Vector2(-d.y, d.x);
                    // (a piece wholly more than the edge's depth outside the tile plants nothing in it)
                    var mid = (pc.a + pc.b) * 0.5f;
                    float reach = pc.hw + pc.clear + 50f;
                    if (mid.x < min.x - reach || mid.y < min.y - reach || mid.x > min.x + CityMeshes.TileSize + reach || mid.y > min.y + CityMeshes.TileSize + reach) continue;
                    int shutL = -1, shutR = -1;
                    for (float s = Mathf.Ceil(pc.sa / WoodsStepM) * WoodsStepM; s < pc.sb; s += WoodsStepM)
                    {
                        if ((rampA && s < WoodsRampEndM) || (rampB && s > e.length - WoodsRampEndM)) continue;
                        int st = Mathf.RoundToInt(s / WoodsStepM);
                        var c = pc.a + d * (s - pc.sa);
                        for (int side = -1; side <= 1; side += 2)
                        {
                            int shut = side < 0 ? shutL : shutR;
                            if (shut < 0)
                            {
                                shut = (freeway ? WallSideShut(map, pc.edge, mid, nrm * side) : e.oneway && DividedSideShut(map, pc.edge, mid, nrm * side)) ? 1 : 0;
                                if (side < 0) shutL = shut; else shutR = shut;
                            }
                            if (shut == 1) { WallWhy[4]++; continue; }
                            // what the survey has behind this road's edge here: the cell just behind the clear zone, the cell
                            // WoodsEdgeOutM farther out (a 60 m cell at a road's edge is half pavement), the land cover's class
                            var p0 = c + nrm * (side * (pc.hw + pc.clear + LineFirstM + 1f));
                            var p1 = p0 + nrm * (side * WoodsEdgeOutM);
                            var pq = p0 + nrm * (side * 14f);
                            float can0 = CityCanopy.CellFraction(p0.x, p0.y), can = Mathf.Max(can0, CityCanopy.CellFraction(p1.x, p1.y));
                            classNow = CityCanopy.ForestClass(pq.x, pq.y);
                            int kind;
                            if (freeway) { if (can < WoodsEdgeMin) { WallWhy[1]++; continue; } kind = 0; }
                            else if (classNow != CityCanopy.ClassNone && can >= WoodsForestEdgeMin) kind = 1;
                            else if (e.cls <= 3 && can0 >= WoodsStreetMin) kind = 2;
                            else continue;
                            PlantEdge(map, occ, tt, min, density, distUp, pc, st, c, d, nrm, side, kind, ref edgeModels);
                            classNow = 0;
                        }
                    }
                }
            }
            else
            foreach (var pc in occ.pieces)
            {
                if ((++wallPieces & 7) == 0) { clock.Stop(); yield return 0; clock.Start(); }
                if (pc.deck) continue;
                var e = map.edges[pc.edge];
                if (e.cls < 5) continue;
                // (a freeway's RAMP takes the wall too, on the side that is not its gore; not within WoodsRampEndM of an end that meets a street: a driver at the ramp's foot sees the cross traffic)
                bool rampA = e.link && NodeMeetsStreet(map, e.a), rampB = e.link && NodeMeetsStreet(map, e.b);
                var d = pc.b - pc.a;
                float L = d.magnitude;
                if (L < 0.1f) continue;
                d /= L;
                var nrm = new Vector2(-d.y, d.x);
                // (a side is asked once a piece, at its middle, and only when a point of it falls in this tile)
                int shutL = -1, shutR = -1;
                for (float s = Mathf.Ceil(pc.sa / WoodsStepM) * WoodsStepM; s < pc.sb; s += WoodsStepM)
                {
                    if ((rampA && s < WoodsRampEndM) || (rampB && s > e.length - WoodsRampEndM)) continue;
                    int st = Mathf.RoundToInt(s / WoodsStepM);
                    var c = pc.a + d * (s - pc.sa);
                    for (int side = -1; side <= 1; side += 2)
                        // (rows -2 and -1 are the skirt's two young trees of this station; 0 and up the wall's rows behind them)
                        for (int row = WoodsSkirt ? -2 : 0; row < WoodsWallRows; row++)
                        {
                            bool skirt = row < 0;
                            float off = pc.hw + pc.clear + LineFirstM + (skirt ? Hash01(pc.edge, st, 1600 + side * 3 + row * 11) * 1.2f
                                        : (WoodsSkirt ? WoodsSkirtDeepM : 0f) + row * WoodsRowM + Hash01(pc.edge, st, 1700 + side * 3 + row * 11) * WoodsJitterM);
                            float along = skirt ? ((row + 2) * 0.5f + (Hash01(pc.edge, st, 1650 + side * 3 + row * 11) - 0.5f) * 0.3f) * WoodsStepM
                                        : ((row & 1) * 0.5f + (Hash01(pc.edge, st, 1750 + side * 3 + row * 11) - 0.5f) * 0.5f) * WoodsStepM;
                            var p = c + nrm * (side * off) + d * along;
                            if (p.x < min.x || p.y < min.y || p.x >= min.x + CityMeshes.TileSize || p.y >= min.y + CityMeshes.TileSize) continue;
                            int shut = side < 0 ? shutL : shutR;
                            if (shut < 0)
                            {
                                shut = WallSideShut(map, pc.edge, (pc.a + pc.b) * 0.5f, nrm * side) ? 1 : 0;
                                if (side < 0) shutL = shut; else shutR = shut;
                            }
                            if (shut == 1) { WallWhy[4]++; continue; }
                            // (a phone's lower tier thins the wall as it thins every other tree; the desktop's density is 1)
                            if (density < 1f && Hash01(pc.edge, st, 1900 + side * 3 + row * 11) > density) continue;
                            if (tt.trees.Count >= WoodsHardCap) { WallWhy[5]++; continue; }
                            int x = Mathf.FloorToInt((p.x - min.x) / SquareM), z = Mathf.FloorToInt((p.y - min.y) / SquareM);
                            int i = z * Squares + x;
                            // THE SURVEY IS THE TARGET (owner 12-14: "Yes download tree map data"): a wall only where the canopy
                            // survey has trees behind the verge - this cell or the one WoodsEdgeOutM farther from the road reads
                            // WoodsEdgeMin (a 60 m cell at a freeway's edge is half pavement: the 27 m survey reads 0 % on I-485's
                            // carriageway and 75 % forty metres out, this grid 4 % and 44 %). Open land keeps no wall.
                            if (WoodsEdgeMin > 0f)
                            {
                                var q = p + nrm * (side * WoodsEdgeOutM);
                                if (Mathf.Max(squareCanopy[i], CityCanopy.CellFraction(q.x, q.y)) < WoodsEdgeMin) { WallWhy[1]++; continue; }
                            }
                            wallNow = true; wallRow = Mathf.Max(row, 0); skirtNow = skirt; spacingNow = skirt ? WoodsSkirtSpacingM : WoodsSpacingM;
                            // (the two front rows are grown trees; behind them a wood's young ones stand in the gaps)
                            bool ok = TryPlant(map, occ, tt, p, pc.edge, st, 1800 + side * 3 + row * 11, row < 2 ? 0f : 0.7f, distUp, -1f);
                            wallNow = false; wallRow = 0; skirtNow = false; spacingNow = MinSpacingM;
                            if (ok) { squarePlaced[i]++; tt.lined++; }
                            WallWhy[ok ? 0 : 3]++;
                        }
                }
            }

            // PASS 1: every square plants the rest of its share on its free ground
            float pool = 0f;
            clock.Stop(); yield return 0; clock.Start();
            StepNow = "pass1";
            for (int z = 0; z < Squares; z++)
            {
                if (z > 0 && (z & 3) == 0) { clock.Stop(); yield return 0; clock.Start(); }
                for (int x = 0; x < Squares; x++)
                {
                    int gx = tx * Squares + x, gz = tz * Squares + z;
                    float canopy = squareCanopy[z * Squares + x];
                    int n = squareQuota[z * Squares + x] - squarePlaced[z * Squares + x];
                    if (n <= 0) continue;
                    int placed = 0;
                    var sq = min + new Vector2(x * SquareM, z * SquareM);
                    int tries = CityMeshes.Ground2On ? n * 24 + 24 : n * 6 + 6;   // (city-ground: the paving refuses points; the square tries on)
                    // (the woods: a wood's stems stand closer than street and yard trees)
                    // (only where the woods plant more than the old count: at the old count a tile with no freeway is the old tile)
                    spacingNow = WoodsOn && WoodsM2 < CrownM2 - 0.5f && canopy >= WoodsCanopyMin ? WoodsSpacingM : MinSpacingM;
                    // (round 2) DEEP IN A WOOD: this square and the eight round it read WoodsDeepCanopy or more
                    // (and the land cover calls it FOREST: a back yard under old oaks is seen between the houses and keeps its models)
                    bool deep = WoodsOn && WoodsDeepCards && canopy >= WoodsDeepCanopy && CityCanopy.ForestClass(sq.x + SquareM * 0.5f, sq.y + SquareM * 0.5f) != CityCanopy.ClassNone;
                    for (int dz = -1; dz <= 1 && deep; dz++)
                        for (int dx = -1; dx <= 1 && deep; dx++)
                        {
                            int nx2 = x + dx, nz2 = z + dz;
                            float cn = nx2 >= 0 && nz2 >= 0 && nx2 < Squares && nz2 < Squares ? squareCanopy[nz2 * Squares + nx2]
                                     : CityCanopy.CellFraction(sq.x + (dx + 0.5f) * SquareM, sq.y + (dz + 0.5f) * SquareM);
                            if (cn < WoodsDeepCanopy) deep = false;
                        }
                    for (int k = 0; k < tries && placed < n; k++)
                    {
                        var p = sq + new Vector2(Hash01(gx, gz, 10 + 2 * k), Hash01(gx, gz, 11 + 2 * k)) * SquareM;
                        if (!TryPlant(map, occ, tt, p, gx, gz, k, canopy, distUp, -1f)) continue;
                        placed++;
                        // no road within NearReachM sees it but through the wood's own edge: a backdrop tree (its card at every distance)
                        if (deep && tt.trees[tt.trees.Count - 1].road > RoadsideOccupancy.NearReachM) { MarkLast(tt, StemCard); EdgeCount[4]++; }
                    }
                    spacingNow = MinSpacingM;
                    pool += n - placed;
                }
            }

            // PASS 2: what the road squares could not plant stands beside the
            // roads, square by square in a scrambled order (97 is prime to 256)
            clock.Stop(); yield return 0; clock.Start();
            StepNow = "pass2";
            for (int visit = 0; visit < Squares * Squares * (CityMeshes.Ground2On ? 6 : 2) && pool >= 1f; visit++)   // (city-ground: more rounds while the paving refuses points)
            {
                if (visit > 0 && (visit & 63) == 0) { clock.Stop(); yield return 0; clock.Start(); }
                int i = (visit * 97 + 13) % (Squares * Squares), x = i % Squares, z = i / Squares;
                int gx = tx * Squares + x, gz = tz * Squares + z;
                float canopy = squareCanopy[i];
                var sq = min + new Vector2(x * SquareM, z * SquareM);
                int salt = 1000 * (1 + visit / (Squares * Squares));   // 1000, 2000 as before; later rounds (city-ground) 3000...
                for (int k = 0; k < (CityMeshes.Ground2On ? 8 : 3) && pool >= 1f; k++)
                {
                    var p = sq + new Vector2(Hash01(gx, gz, salt + 2 * k), Hash01(gx, gz, salt + 1 + 2 * k)) * SquareM;
                    // (city-ground: past the two roadside rounds, what the paving turned away stands on any free ground of the square)
                    float near = visit >= Squares * Squares * 2 ? -1f : BesideRoadM;
                    if (TryPlant(map, occ, tt, p, gx, gz, salt + k, Mathf.Max(canopy, 0.3f), distUp, near)) pool -= 1f;
                }
            }

            // PASS 3 (the skyline pass): the lots' planted rows
            if (LotTreesOn) { clock.Stop(); yield return 0; clock.Start(); PlantLots(map, occ, tt, tx, tz, min, density, distUp); StepNow = "lots"; }

            // CITY RAIL (12-04 follow-up): the trees planted as if no track were there; those standing on a drawn bed leave,
            // every other tree keeps its place, species and size; then the bed joins the mask for the understory
            if (CityRail.On) { CityRail.DropTrees(map, trims, buildings, tt.trees, tx, tz); CityRail.MarkOccupancy(map, trims, buildings, occ, tx, tz); }
            CityMeshes.DropAtDeckEntrances(map, tt.trees);   // (PC143)
            if (WoodsOn && WoodsStyle >= 2) CapModels(tt);
            clock.Stop(); yield return 0; clock.Start();
            BuildMesh(tt);
            StepNow = "mesh";
            // THE UNDERSTORY (2026-11-02) last: the low grass and shrubs on what is left
            if (under) { clock.Stop(); yield return 0; clock.Start(); tt.under = CityUnderstory.Build(map, occ, tx, tz); StepNow = "under"; }
            CityMeshes.LawnPlantsSay(tx, tz);
            tt.ms = (float)clock.Elapsed.TotalMilliseconds;
        }

        /// <summary>
        /// What the step of <see cref="BuildSteps"/> that last ran did (city-tree-bake,
        /// 2026-11-03: the tree frames' hitches measured by step): mask, junctions,
        /// poles, signs, walls, pass1, pass2, lots, mesh, under. Read after a
        /// MoveNext (CityWorld.RunTreeJob names a slice's longest step with it).
        /// </summary>
        public static string StepNow = "-";

        // ------------------------------------------------------------------
        //  THE LOTS' TREES (the skyline pass, 2026-10-29). The owner's aerial
        //  from the stadium side has a WOOD between the camera and the
        //  stadium where we drew a bare parking lot: the stadium's lots are
        //  planted, rows of willow oaks between the stall rows (its canopy,
        //  NLCD 2024, reads 55-80% over them). Nothing was ever planted in a
        //  lot - the mask's "lot" bit refused every tree - so a lot's share of
        //  its canopy went to the roadsides, or nowhere. Now a lot plants its
        //  own: where the canopy map has trees over a stall run, one at the
        //  head of every few stalls (where back-to-back stalls meet, a tree
        //  island), as many stalls apart as the canopy is thin. Everything
        //  else on the mask still refuses them; the lot's paint is untouched.
        //  PSX_CITY_LOTTREES=0 is the lots as they were.
        // ------------------------------------------------------------------
        public static bool LotTreesOn = System.Environment.GetEnvironmentVariable("PSX_CITY_LOTTREES") != "0";
        /// <summary>A stall run under less canopy than this plants none.</summary>
        const float LotTreeCanopyMin = 0.30f;
        /// <summary>The tree stands this far past the stall heads.</summary>
        const float LotTreeBackM = 0.3f;
        /// <summary>Set while a lot's tree is being planted: the mask's lot
        /// bit is no refusal then.</summary>
        static bool lotNow;
        /// <summary>Every lot tree planted since a tool last reset it.</summary>
        public static int LotPlantedTotal;

        static void PlantLots(CityMap map, RoadsideOccupancy occ, TreeTile tt, int tx, int tz, Vector2 min, float density, float distUp)
        {
            var ll = CityMeshes.LotsInTile(map, tx, tz);
            if (ll == null) return;
            float size = CityMeshes.TileSize;
            int cap = Mathf.RoundToInt(TileCap * density);   // the tile's cap holds (the draw and the build budget)
            foreach (int li in ll)
            {
                if (tt.trees.Count >= cap) return;
                var L = map.lots[li];
                if (L.aisleOnly || L.runFoot == null || L.ring == null) continue;
                for (int r = 0; r < L.runFoot.Length; r++)
                {
                    var u = L.runU != null ? L.runU[r] : L.u;
                    var v = new Vector2(-u.y, u.x);
                    int n = L.runN[r];
                    var mid = L.runFoot[r] + u * (n * 0.5f * CityMeshes.StallW) + v * (CityMeshes.StallD * 0.5f);
                    float canopy = CityCanopy.CellFraction(mid.x, mid.y);
                    if (canopy < LotTreeCanopyMin) continue;
                    int every = canopy >= 0.6f ? 2 : canopy >= 0.45f ? 3 : 5;
                    for (int k = (r % 2) * (every / 2); k <= n; k += every)
                    {
                        var p = L.runFoot[r] + u * (k * CityMeshes.StallW) + v * (CityMeshes.StallD + LotTreeBackM);
                        if (p.x < min.x || p.y < min.y || p.x >= min.x + size || p.y >= min.y + size) continue;
                        if (!InRing(L.ring, p)) continue;
                        if (density < 1f && Hash01(li, r * 512 + k, 950) > density) continue;
                        lotNow = true;
                        bool ok = TryPlant(map, occ, tt, p, li, r * 512 + k, 900, canopy, distUp, -1f);
                        lotNow = false;
                        if (ok) { tt.lotPlanted++; LotPlantedTotal++; }
                    }
                }
            }
        }

        // ------------------------------------------------------------------
        //  THE STREET TREES (the Uptown street dress, 2026-11-09). The
        //  road-level photos of every Uptown block have a row of trees in
        //  grates a metre behind the curb - the game had none: a sidewalk is
        //  pavement on the mask, and the canopy map reads near zero between
        //  towers. The walk decides where (CityMeshes.DressSpan: the block's
        //  even stations, clear of corners, driveways, walls and other
        //  roads, a grate laid at each); here each gets its tree.
        //
        //  A STREET TREE IS PRUNED UP. Every billboard of the atlas is an
        //  open-grown tree whose crown starts at a tenth of its height (the
        //  kit's low-reach table: leaves 0.3-0.5 of the card out by 15%), so
        //  none can stand a metre from a lane with its leaves 4.2 m over it -
        //  which is why Uptown's kerbs had no trees. A street tree wears the
        //  same billboard cut in two (BuildMesh): the trunk rows drawn up a
        //  clear stem (StreetStemM: the crown's foot 4.3 m over the walk), the
        //  crown above it at its own proportions - a willow oak with a clear
        //  bole and a crown 7-8.5 m across on Tryon and Trade (10.8-12.2 m
        //  tall, the photos' size), 6-7.5 m on the side streets. The cards
        //  stand at 45 degrees to the road like every tree beside one, and
        //  the low-leaf rule is the city's own (nothing painted under 4.2 m
        //  within 0.65 m of the pavement), measured with the stem. Solid by
        //  Q15 like any city trunk a car can reach; in a race route's
        //  run-off it BREAKS AWAY, as the lamp posts there do
        //  (CityMeshes.Lamp.breakaway). A grate whose tree cannot be fitted
        //  stays empty (counted).
        // ------------------------------------------------------------------
        /// <summary>The clear stem over the tree's (sunk) foot: the crown starts 4.3 m over the walk.</summary>
        public const float StreetStemM = 4.3f + SinkM;
        /// <summary>Every street tree planted / left out since a tool last reset them.</summary>
        public static int StreetPlantedTotal, StreetNoFitTotal;
        /// <summary>The first few grates left empty: where, the edge and by how much the fit failed (tools print it).</summary>
        public static string StreetNoFitWhy = "";

        static void PlantStreet(CityMap map, CityMeshes.Trims trims, RoadsideOccupancy occ, TreeTile tt, CityMeshes.TileMeshes tm)
        {
            foreach (var st in tm.streetTrees)
            {
                var w3 = tm.origin + st.foot;
                var p = new Vector2(w3.x, w3.z);
                bool main = st.dress == CityMeshes.DressMain;
                int salt = st.side > 0 ? 31 : 37;
                bool listed = st.dress == CityMeshes.DressPoint; if (listed) salt += Mathf.RoundToInt(p.x + 3f * p.y) & 1023;   // (GROUND 12-31) a tree read off the photo: its own crown, and no rule moves it
                float w = listed ? st.station * 0.1f : Mathf.Lerp(main ? 7f : 6f, main ? 8.5f : 7.5f, Hash01(st.edge, st.station, 300 + salt));
                float ground = w3.y - SinkM;
                float road = occ.RoadEdgeDistance(p, RoadsideOccupancy.NearReachM, out _, out _, out var roadDir);
                if (roadDir.sqrMagnitude < 1e-6f) roadDir = map.edges[st.edge].TangentAt(0f);
                float yaw = Mathf.Atan2(roadDir.y, roadDir.x) * Mathf.Rad2Deg + 45f;
                nearRoads.Clear();
                occ.NearRoads(p, w * 0.5f + 1f, nearRoads);
                int first = Mathf.Min(StreetCells.Length - 1, (int)(Hash01(st.edge, st.station, 200 + salt) * StreetCells.Length));
                var t = new Tree
                {
                    foot = new Vector3(p.x, ground, p.y), w = w, yawDeg = yaw, cell = StreetCells[first],
                    species = listed && st.side == 2 ? Species.Pine : Species.Oak, road = road, street = true,
                };
                // a road standing higher than the walk (a crossfall, a ramp beside it) takes a longer stem
                bool fit = false; if (listed) { fit = true; t.stem = StreetStemM; t.h = t.stem + (1f - StreetCrownV0) * w; }
                for (int a = 0; a < 3 && !fit; a++)
                {
                    t.stem = StreetStemM + 0.5f * a;
                    t.h = t.stem + (1f - StreetCrownV0) * w;
                    fit = StreetOverhang(p, t, st.edge) <= 0f;
                }
                if (!fit) { tt.streetNoFit++; StreetNoFitTotal++; if (StreetNoFitWhy.Length < 600) StreetNoFitWhy += $" ({p.x:0},{p.y:0}) e{st.edge} over {StreetOverhang(p, t, st.edge):0.00} roads {nearRoads.Count};"; continue; }
                t.dbh = TrunkDiameterM(Species.Oak, t.h, false);
                t.r = Mathf.Clamp(t.dbh * 0.5f, TreeTrunks.MinRadius, 0.5f);
                bool runOff = RaceRunOff.Inside(map, trims, p);
                t.solid = road <= TrunkReachM && t.dbh >= SolidTrunkM && !runOff;
                if (t.solid) tt.solids++;
                else if (road <= TrunkReachM) tt.breakaway++;
                tt.trees.Add(t);
                Take(occ, p);
                tt.streetPlanted++; StreetPlantedTotal++;
            }
        }

        /// <summary><see cref="Overhang"/> for a street tree (its stem and
        /// crown: <see cref="LowReachM"/>): how far past the 0.65 m margin
        /// the worst road in <see cref="nearRoads"/> has it paint anything
        /// below 4.2 m (0 or less: it fits).</summary>
        /// <remarks>Its OWN street is not asked through the mask (whose pieces carry the wider of
        /// the road's two half widths): the walk stood the trunk TreeOutM behind the drawn edge
        /// and TreeLaneClearM off the model on its side (CityMeshes.DressSpan), so only the stem
        /// is checked against it - the crown must start above the lane's clearance.</remarks>
        static float StreetOverhang(Vector2 p, in Tree t, int ownEdge)
        {
            float worst = float.MinValue;
            var u0 = new Vector2(Mathf.Cos(t.yawDeg * Mathf.Deg2Rad), Mathf.Sin(t.yawDeg * Mathf.Deg2Rad));
            var u1 = new Vector2(-u0.y, u0.x);
            foreach (var r in nearRoads)
            {
                if (r.edge == ownEdge)
                {
                    worst = Mathf.Max(worst, r.y + OverhangClearM - t.foot.y > t.stem ? 0.01f : -0.01f);
                    continue;
                }
                float reach = LowReachM(t, r.y + OverhangClearM - t.foot.y);
                if (reach + LeafMarginM < r.off) { worst = Mathf.Max(worst, reach + LeafMarginM - r.off); continue; }
                float d = Mathf.Min(RoadsideOccupancy.SegSegDistance(p - u0 * reach, p + u0 * reach, r.a, r.b),
                                    RoadsideOccupancy.SegSegDistance(p - u1 * reach, p + u1 * reach, r.a, r.b));
                worst = Mathf.Max(worst, r.hw + LeafMarginM - d);
            }
            return worst;
        }

        static bool InRing(Vector2[] ring, Vector2 p)
        {
            bool inside = false;
            for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++)
            {
                Vector2 a = ring[i], b = ring[j];
                if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
            }
            return inside;
        }

        /// <summary>A candidate point: free on the mask, clear of the tile's
        /// other trunks, (for the second pass) within <paramref name="nearRoad"/>
        /// of a carriageway, and a card that fits. Counts why it was refused.</summary>
        /// <summary>Points the new ground's paving refused (city-ground 12-03; the audit reads it).</summary>
        public static int PavedRefusals;

        static bool TryPlant(CityMap map, RoadsideOccupancy occ, TreeTile tt, Vector2 p, int gx, int gz, int k,
                             float canopy, float distUp, float nearRoad)
        {
            if (WoodsOn && tt.trees.Count >= WoodsHardCap) return false;   // (the woods: what a tile's slot holds)
            // (round 3) NOTHING HIDDEN: in a tile that holds an edge, no tree at all on a guide sign's line from its driver. The
            // edge changes which of the tile's other trees are planted, and one of those stood on a line the old planting
            // had left clear (I-85's loop ramp chevrons, I-485's ground signs: CityRefSpots SIGN LOOK). An edge tree has
            // its own distances (PlantEdge).
            if (WoodsOn && WoodsStyle >= 2 && WoodsSignNeighbours && !wallNow && tt.lined > 0 && signLines.Count > 0 && NearSignLine(p, WoodsSignClearAllM)) { WallWhy[3]++; return false; }
            for (int attempt = 0; attempt < 2; attempt++)
            {
                byte b = occ.At(p);
                if (lotNow) b &= unchecked((byte)~RoadsideOccupancy.Other);   // (a lot's own tree: PlantLots)
                if (b != 0) { tt.rejects[FirstBit(b)]++; return false; }
                if (Taken(occ, p)) { tt.rejects[RejectSpacing]++; return false; }
                // city-ground 12-03: never on the new ground's paving (a yard, an apron, an Uptown frontage):
                // the square tries its next point, and what it cannot place goes to the roadside pool
                if (!lotNow && CityMeshes.G2PavedForTrees(map, p)) { PavedRefusals++; return false; }
                // (the second pass needs only "within nearRoad": it looks no farther)
                float road = occ.RoadEdgeDistance(p, nearRoad > 0f ? nearRoad : RoadsideOccupancy.NearReachM, out _, out int edge, out var roadDir);
                if (nearRoad > 0f && road > nearRoad) return false;
                if (Plant(map, occ, tt, p, gx, gz, k, canopy, distUp, road, edge, roadDir, out var push))
                {
                    Take(occ, p);
                    return true;
                }
                // its low leaves would hang over a road: once, stand it back
                // from that road by as much as they would (the canopy over a
                // street is the trees beside it, so keep the tree)
                if (push.sqrMagnitude < 1e-6f || push.sqrMagnitude > 16f) break;
                p += push;
            }
            tt.rejects[RejectOverhang]++;
            return false;
        }

        static readonly List<RoadsideOccupancy.NearRoad> nearRoads = new List<RoadsideOccupancy.NearRoad>(16);

        /// <summary>Choose, size and seat one tree at a free point; false when
        /// no size or billboard of its species keeps its low leaves off every
        /// road beside it, with <paramref name="push"/> the step back from the
        /// worst road that would.</summary>
        static bool Plant(CityMap map, RoadsideOccupancy occ, TreeTile tt, Vector2 p, int gx, int gz, int k,
                          float canopy, float distUp, float road, int edge, Vector2 roadDir, out Vector2 push)
        {
            push = Vector2.zero;
            if (CityStations.CanopyOn && !lotNow && CityStations.Near(map, p, 6f)) return false;   // (SMALL BUILDINGS 19: a bare trunk stood in front of a station's price sign)
            var sp = SpeciesAt(map, occ, p, road, edge, distUp, Hash01(gx, gz, 100 + k), wallNow);
            // (SMALL BUILDINGS 20, letter s) a dead tree stands in the woods: by a street, before a shop or a house, somebody has felled it long ago
            if (sp == Species.Bare && CityMeshes.SmallBldg3StripOn && !wallNow && (road < 30f || map.AnyFootprintNear(p, 14f))) sp = Species.Hardwood;
            var cells = Cells[(int)sp];
            byte cell = cells[Mathf.Min(cells.Length - 1, (int)(Hash01(gx, gz, 200 + k) * cells.Length))];
            // (round 2) a BACKDROP ROW tree wears a billboard whose leaves come low (the kit's low-reach table): a painted
            // bare trunk behind the wall is a trunk seen from the seat. One of the species' cells that paint leaves a
            // quarter of the card out by 15 % of its height, if it has any.
            if ((tallK != 1f || fixH > 0f) && reachTable != null)
            {
                int nLow = 0;
                for (int c = 0; c < cells.Length; c++) if (LowReach(reachTable, cells[c], 0.15f) >= 0.25f) nLow++;
                if (nLow > 0)
                {
                    int want = Mathf.Min(nLow - 1, (int)(Hash01(gx, gz, 250 + k) * nLow));
                    for (int c = 0; c < cells.Length; c++)
                        if (LowReach(reachTable, cells[c], 0.15f) >= 0.25f && want-- == 0) { cell = cells[c]; break; }
                }
            }
            var hr = Heights[(int)sp];
            float h = Mathf.Lerp(hr.x, hr.y, Hash01(gx, gz, 300 + k));
            // an understory under a thick canopy: young trees in the gaps a
            // driver's eye actually looks through
            bool young = skirtNow || (canopy >= 0.6f && sp != Species.Myrtle && Hash01(gx, gz, 400 + k) < 0.22f);
            if (young) h *= 0.55f + 0.2f * Hash01(gx, gz, 500 + k);
            // (round 2) a skirt tree's own height; a backdrop tree taller than the game's cards (the wall's back rows: 16 to 24 m)
            if (skirtNow && skirtH > 0f) h = skirtH;
            // (round 3) THE EVEN TOP: a tall-row or backdrop tree of an edge stands as tall as the edge asks (his wall's top is nearly level)
            else if (fixH > 0f) h = fixH;
            else if (!young && tallK != 1f) h *= Conifer(sp) ? 1f + (tallK - 1f) * 0.4f : tallK;
            float ground = CityMeshes.OnLawn(p.x, p.y, CityMeshes.LatticeAt(map, p.x, p.y)) - SinkM;

            // A CARD OVER THE TARMAC ONLY HIGH UP. A card is a flat plane as
            // wide as the tree, and a third of the billboards paint leaves
            // down to the bumper. Against EVERY road it could reach, what it
            // paints below OverhangClearM over that road must stay 0.4 m off
            // the pavement: the cards are turned to 45 degrees to the nearest
            // road (each then reaches 0.71 of its half-span toward it), and
            // the tree grown, shrunk or given another billboard of its species
            // until it fits; failing that, stood back (TryPlant).
            float yaw = Hash01(gx, gz, 600 + k) * 360f;
            nearRoads.Clear();
            occ.NearRoads(p, CardWidth(sp, hr.y * 1.3f) * 0.5f + 1f, nearRoads);
            if (nearRoads.Count > 0)
            {
                yaw = Mathf.Atan2(roadDir.y, roadDir.x) * Mathf.Rad2Deg + 45f;
                bool fit = false;
                float h0 = h, worst = 0f;
                Vector2 worstAway = Vector2.zero;
                for (int c = 0; c < cells.Length && !fit; c++)
                {
                    byte tryCell = cells[(System.Array.IndexOf(cells, cell) + c) % cells.Length];
                    foreach (float f in FitScales)
                    {
                        float hh = Mathf.Clamp(h0 * f, hr.x * 0.6f, hr.y * 1.3f);
                        // the first try measures the worst road (the push back
                        // needs it); the rest only ask whether it fits
                        float over = Overhang(p, tryCell, hh, CardWidth(sp, hh), yaw, ground, out var away, !(c == 0 && f == 1f));
                        if (c == 0 && f == 1f) { worst = over; worstAway = away; }
                        if (over > 0f) continue;
                        h = hh; cell = tryCell; fit = true;
                        break;
                    }
                }
                if (!fit) { push = worstAway * (worst + 0.1f); return false; }
                if (h > h0 + 0.01f) tt.grown++; else if (h < h0 - 0.01f) tt.shrunk++;
            }
            float w = CardWidth(sp, h);
            var t = new Tree
            {
                foot = new Vector3(p.x, ground, p.y), h = h, w = w,
                r = Mathf.Clamp(0.025f * w, TreeTrunks.MinRadius, 0.5f),
                yawDeg = yaw, cell = cell, species = sp, road = road,
                dbh = TrunkDiameterM(sp, h, young),
            };
            // Q15: a trunk a car can reach is solid if it is 30 cm or more;
            // a smaller tree breaks away (no collider)
            t.solid = road <= TrunkReachM && t.dbh >= SolidTrunkM;
            if (t.solid) tt.solids++;
            else if (road <= TrunkReachM) tt.breakaway++;
            tt.trees.Add(t);
            return true;
        }

        /// <summary>The species a spot calls for (the plan's WP-08 list).</summary>
        /// <summary>(round 3) The species the next tree planted is, whatever its place says (an edge's backdrop rows); -1: none.</summary>
        static int forceSpecies = -1;
        static Species SpeciesAt(CityMap map, RoadsideOccupancy occ, Vector2 p, float road, int edge, float distUp, float roll, bool wall)
        {
            if (forceSpecies >= 0) return (Species)forceSpecies;
            // a freeway's tree wall: the broad hardwoods mostly (a pine's crown
            // is a third of one, and a wall of them is a picket fence)
            // (the woods: behind the front row the owner's photos' mix, pines among the hardwoods)
            // (round 2) the pine share the land cover's forest class gives: evergreen forest mostly pine, mixed four in ten,
            // deciduous one in ten; no forest class (developed land with trees): the wall's own mix
            // (round 3) THE WALL IS PINE (his photo 1; a real hardwood edge opens in winter, a pine wall does not): the edge's own
            // rows take a higher pine share than the wood behind them - evergreen forest nine in ten, mixed three in four,
            // deciduous and unclassed ground with trees a little over half (WoodsWallPine; the land cover still orders them)
            if (wall && WoodsR3)
            {
                float pine3 = classNow == CityCanopy.ClassEvergreen ? WoodsWallPine[2] : classNow == CityCanopy.ClassMixed ? WoodsWallPine[1] : WoodsWallPine[0];
                return roll < 0.01f ? Species.Bare : roll < 0.01f + pine3 ? Species.Pine : Species.Hardwood;
            }
            if (wall && WoodsOn && WoodsStyle >= 2 && classNow != CityCanopy.ClassNone)
            {
                float pine = classNow == CityCanopy.ClassEvergreen ? 0.75f : classNow == CityCanopy.ClassMixed ? 0.40f : 0.10f;
                return roll < 0.02f ? Species.Bare : roll < 0.02f + pine ? Species.Pine : Species.Hardwood;
            }
            if (wall && WoodsOn && wallRow > 0) return roll < 0.02f ? Species.Bare : roll < 0.40f ? Species.Pine : Species.Hardwood;
            if (wall) return roll < 0.02f ? Species.Bare : roll < 0.25f ? Species.Pine : Species.Hardwood;
            if (roll < 0.02f) return Species.Bare;
            if (occ.NearCreek(p, 40f) && roll < 0.55f) return Species.Sycamore;
            var e = edge >= 0 ? map.edges[edge] : null;
            bool strip = e != null && !e.link && e.cls >= 2 && e.cls <= 4 && road < 18f;
            if (distUp < 1000f) return roll < 0.7f ? Species.Oak : Species.Myrtle;          // uptown street trees
            if (strip && roll < 0.55f) return Species.Myrtle;                                 // commercial strip
            if (distUp < 4500f) return roll < 0.75f ? Species.Oak : roll < 0.88f ? Species.Hardwood : Species.Pine;   // the old city
            return roll < 0.45f ? Species.Pine : Species.Hardwood;                           // suburbs and woods
        }

        static void BuildMesh(TreeTile tt)
        {
            if (tt.trees.Count == 0) return;
            CardData(tt.trees, tt.tx, tt.tz, vScratch, nScratch, uvScratch, tScratch);
            var m = new Mesh { name = MeshName };
            if (vScratch.Count > MaxU16Vertices) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(vScratch);
            m.SetNormals(nScratch);
            m.SetUVs(0, uvScratch);
            m.SetTriangles(tScratch, 0, false);
            m.RecalculateBounds();
            tt.mesh = m;
        }

        /// <summary>The trees' mesh name, and the vertex count past which it
        /// takes 32-bit indices (BuildMesh's; the baked city rebuilds the mesh
        /// the same way: CityTileCache).</summary>
        public const string MeshName = "trees";
        public const int MaxU16Vertices = 65000;

        /// <summary>
        /// The trees' two crossed cards each, as the vertex, normal, UV and
        /// index lists <see cref="BuildMesh"/> makes the tile's tree mesh of.
        /// Pure arithmetic on the list (any thread): the baked city
        /// (CityTileCache, city-tree-bake) carries a tile's trees, not their
        /// mesh, and rebuilds the mesh with this on a worker, so the baked
        /// tile's cards are its planting's cards bit for bit.
        /// </summary>
        public static void CardData(List<Tree> trees, int tx, int tz, List<Vector3> vs, List<Vector3> ns, List<Vector2> uvs, List<int> ts)
        {
            vs.Clear(); uvs.Clear(); ts.Clear(); ns.Clear();
            var origin = new Vector3(tx * CityMeshes.TileSize, 0f, tz * CityMeshes.TileSize);
            const float pad = 1.5f / 512f;
            foreach (var t in trees)
            {
                int col = t.cell % 4, row = t.cell / 4;
                float u0 = col * 0.25f + pad, u1 = (col + 1) * 0.25f - pad;
                float v0 = row * 0.25f + pad, v1 = (row + 1) * 0.25f - pad;
                var b = t.foot - origin;
                if (t.stem > 0f)
                {
                    // a street tree: the cell's trunk rows up the clear stem, its crown above
                    float ch = v1 - v0, uh = (u1 - u0) * StreetTrunkHalf;
                    // the trunk is always StreetTrunkCell's (a brown bole in every dress), whatever crown the tree wears
                    float um = (StreetTrunkCell % 4 + 0.5f) * 0.25f, tv0 = (StreetTrunkCell / 4) * 0.25f + pad;
                    for (int q = 0; q < 2; q++)
                    {
                        float a = (t.yawDeg + q * 90f) * Mathf.Deg2Rad;
                        float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                        var dir = new Vector3(ca, 0f, sa);
                        var nrm = new Vector3(sa, 0f, -ca);
                        for (int part = 0; part < 2; part++)
                        {
                            var half = dir * (part == 0 ? t.w * StreetTrunkHalf : t.w * 0.5f);
                            float y0 = part == 0 ? 0f : t.stem, y1 = part == 0 ? t.stem : t.h;
                            float pu0 = part == 0 ? um - uh : u0, pu1 = part == 0 ? um + uh : u1;
                            float pv0 = part == 0 ? tv0 + ch * StreetTrunkV0 : v0 + ch * StreetCrownV0, pv1 = part == 0 ? tv0 + ch * StreetCrownV0 : v1;
                            int v = vScratch.Count;
                            vScratch.Add(b - half + Vector3.up * y0); vScratch.Add(b - half + Vector3.up * y1);
                            vScratch.Add(b + half + Vector3.up * y1); vScratch.Add(b + half + Vector3.up * y0);
                            nScratch.Add(nrm); nScratch.Add(nrm); nScratch.Add(nrm); nScratch.Add(nrm);
                            uvScratch.Add(new Vector2(pu0, pv0)); uvScratch.Add(new Vector2(pu0, pv1));
                            uvScratch.Add(new Vector2(pu1, pv1)); uvScratch.Add(new Vector2(pu1, pv0));
                            tScratch.Add(v); tScratch.Add(v + 1); tScratch.Add(v + 2);
                            tScratch.Add(v); tScratch.Add(v + 2); tScratch.Add(v + 3);
                        }
                    }
                    continue;
                }
                for (int q = 0; q < 2; q++)
                {
                    float a = (t.yawDeg + q * 90f) * Mathf.Deg2Rad;
                    float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                    var half = new Vector3(ca, 0f, sa) * (t.w * 0.5f);
                    int v = vs.Count;
                    vs.Add(b - half); vs.Add(b - half + Vector3.up * t.h);
                    vs.Add(b + half + Vector3.up * t.h); vs.Add(b + half);
                    // the card's face normal, as RecalculateNormals made it
                    // (up x half), handed over rather than worked out (WP-09)
                    var nrm = new Vector3(sa, 0f, -ca);
                    ns.Add(nrm); ns.Add(nrm); ns.Add(nrm); ns.Add(nrm);
                    uvs.Add(new Vector2(u0, v0)); uvs.Add(new Vector2(u0, v1));
                    uvs.Add(new Vector2(u1, v1)); uvs.Add(new Vector2(u1, v0));
                    ts.Add(v); ts.Add(v + 1); ts.Add(v + 2);
                    ts.Add(v); ts.Add(v + 2); ts.Add(v + 3);
                }
            }
        }

        /// <summary>The dress to plant in: the calendar's (what the scene's
        /// SeasonDress puts on the ground, whichever of the two wakes first);
        /// in an edit-mode tool, where no dress is applied and the ground
        /// wears its baked fall material, the one it has on.</summary>
        public static int DressNow() =>
            Application.isPlaying ? Seasons.CurrentDress
            : SeasonDress.AppliedDress >= 0 ? SeasonDress.AppliedDress : (int)Season.Fall;

        /// <summary>How far past the 0.4 m margin the worst road in
        /// <see cref="nearRoads"/> would have this tree's low leaves hang
        /// (0 or less: it fits), and the way away from that road. With
        /// <paramref name="anyOnly"/> it stops at the first road hung over
        /// (the answer is then only "does not fit").</summary>
        static float Overhang(Vector2 p, byte cell, float h, float w, float yaw, float ground, out Vector2 away, bool anyOnly = false)
        {
            float worst = float.MinValue;
            away = Vector2.zero;
            var u0 = new Vector2(Mathf.Cos(yaw * Mathf.Deg2Rad), Mathf.Sin(yaw * Mathf.Deg2Rad));
            var u1 = new Vector2(-u0.y, u0.x);
            foreach (var r in nearRoads)
            {
                // each card's low foliage is a line through the trunk, reach
                // either way; it must stay LeafMarginM off this road's pavement
                float reach = LowReach(reachTable, cell, (r.y + OverhangClearM - ground) / h) * w;
                // a road farther off than the leaves reach cannot be hung
                // over (and this bound is all a fit needs of it)
                if (reach + LeafMarginM < r.off)
                {
                    float bound = reach + LeafMarginM - r.off;
                    if (bound > worst) { worst = bound; away = r.away; }
                    continue;
                }
                float d = Mathf.Min(RoadsideOccupancy.SegSegDistance(p - u0 * reach, p + u0 * reach, r.a, r.b),
                                    RoadsideOccupancy.SegSegDistance(p - u1 * reach, p + u1 * reach, r.a, r.b));
                float over = r.hw + LeafMarginM - d;
                if (over > worst) { worst = over; away = r.away; }
                if (anyOnly && over > 0f) return over;
            }
            return worst;
        }

        /// <summary>The dress the city wears today: the kit's tree material
        /// for the calendar's season and weather; null without a kit (the
        /// trees then stand with their renderer off, not pink).</summary>
        public static Material MaterialFor(int dress)
        {
            var kit = CityKit.Get();
            if (kit == null || kit.trees == null || kit.trees.Length == 0) return null;
            dress = Mathf.Clamp(dress, 0, kit.trees.Length - 1);
            return kit.trees[dress] != null ? kit.trees[dress] : null;
        }

        // ---- the spacing grid (2 m cells, the mask's) ----
        static int CellIndex(RoadsideOccupancy occ, Vector2 p)
        {
            int cx = Mathf.FloorToInt((p.x - occ.min.x) / RoadsideOccupancy.CellM);
            int cz = Mathf.FloorToInt((p.y - occ.min.y) / RoadsideOccupancy.CellM);
            if (cx < 0 || cz < 0 || cx >= RoadsideOccupancy.Res || cz >= RoadsideOccupancy.Res) return -1;
            return cz * RoadsideOccupancy.Res + cx;
        }
        static bool Taken(RoadsideOccupancy occ, Vector2 p) { int i = CellIndex(occ, p); return i < 0 || taken[i]; }
        static void Take(RoadsideOccupancy occ, Vector2 p)
        {
            float sp = spacingNow;   // (MinSpacingM but in a wood: trees-1214)
            int r = Mathf.CeilToInt(sp / RoadsideOccupancy.CellM);
            int cx = Mathf.FloorToInt((p.x - occ.min.x) / RoadsideOccupancy.CellM);
            int cz = Mathf.FloorToInt((p.y - occ.min.y) / RoadsideOccupancy.CellM);
            for (int z = cz - r; z <= cz + r; z++)
                for (int x = cx - r; x <= cx + r; x++)
                {
                    if (x < 0 || z < 0 || x >= RoadsideOccupancy.Res || z >= RoadsideOccupancy.Res) continue;
                    var c = new Vector2(occ.min.x + (x + 0.5f) * RoadsideOccupancy.CellM, occ.min.y + (z + 0.5f) * RoadsideOccupancy.CellM);
                    if ((c - p).sqrMagnitude < sp * sp) taken[z * RoadsideOccupancy.Res + x] = true;
                }
        }

        static int FirstBit(byte b)
        {
            for (int i = 0; i < 8; i++) if ((b & (1 << i)) != 0) return i;
            return 7;
        }

        public static float Hash01(int x, int y, int salt)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + salt * 2246822519) + 2654435761u;
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777216f;
            }
        }
    }
}
