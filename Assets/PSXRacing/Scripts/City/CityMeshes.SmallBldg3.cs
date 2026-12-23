using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// SMALL BUILDINGS 3 (agent BLDGCLT, 2026-12-21 round 4; PSX_CITY_SMALLBLDG3, on since 2026-12-23: Sb3Default below; meant with
    /// PSX_CITY_SMALLBLDG2=1). On top of the houses of round 2:
    ///   - THE PACK HOUSE'S LOTS (CityBuildings.PickProp: 62 % of the suburban frontage got the store pack's one
    ///     house model, house_simple - the same house, wide flat boards and a black slab garage door, street after
    ///     street; round 2's code never reached it because it is a prefab, not a generated house): drawn instead by
    ///     the generator as a front-gable house on the same lot (11.7 x 16.4 m, 1.5-2 storeys), so it gets the
    ///     windows, trim, roof and variety of the rest; CityWorld no longer stands the prefab there.
    ///   - WINGS: a one-storey ell on the back of about two houses in five (a side of the back wall, 3.5-5 m out,
    ///     its own gable roof running into the house's), so neighbours stop being the same box; trees keep off it.
    /// OFF: not one vertex or prefab changes.
    /// </summary>
    public static partial class CityMeshes
    {
        /// <summary>PSX_CITY_SMALLBLDG3, by letter: h the houses and churches, s the strip centres (fronts, walls, canopies, signs,
        /// restaurants, their lots with stalls and parked cars, the pole signs by lot, the made-up shop boxes by the survey), g the filling
        /// stations' places (CityStations.CanopyOn), f the heights that are feet (CityMeshes.Feet.cs), a the missing flats and the flats and town
        /// houses the map took for shops (SmallBldg7, 11), l the long fronts in parts (SmallBldg9), k what the other "shops" are (SmallBldg13), p patios and balconies on the
        /// flats' street walls (SmallBldg14); "1" all, "0" or nothing none. Each may ship
        /// without the others.</summary>
        const string Sb3Default = "hsgfalk";   // (12-23: every letter on for the city bake of PC139; PSX_CITY_SMALLBLDG3=0 is PC138's city. A player with this line needs tiles baked with it)
        static bool Sb3Letter(char c)
        {
            string v = System.Environment.GetEnvironmentVariable("PSX_CITY_SMALLBLDG3");
            if (string.IsNullOrEmpty(v)) v = Sb3Default;
            return v == "1" || v.IndexOf(c) >= 0;
        }
        public static bool SmallBldg3On = Sb3Letter('h');
        public static bool SmallBldg3StripOn = Sb3Letter('s');
        public static bool SmallBldg3Gas => Sb3Letter('g');
        /// <summary>The strip centres' half of the switch, in a tile build.</summary>
        static bool Sb3Strips => SmallBldg3StripOn && Sb2Here;
        static bool Sb4HasStrip(byte kind) => Sb3Strips && CityPropKit.Has(kind);
        static bool Sb3Here => SmallBldg3On && Sb2Here;
        public static int Sb3Wings, Sb3PropHouses;
        /// <summary>PSX/Lit keeps a wall's paint under the street lamps and the headlights while either letter is on (it was dropped
        /// there: every painted house, black iron and bronze frames went cream at night).</summary>
        public static void Sb3PaintLamp() => Shader.SetGlobalFloat("_PSXPaintLamp", SmallBldg3On || SmallBldg3StripOn ? 1f : 0f);

        /// <summary>Is a frontage lot of this kind the pack house the generator now draws?</summary>
        static bool Sb3PropHouse(byte kind)
        {
            if (!SmallBldg3On || kind != CityProps.House) return false;
            Sb3PropHouses++;
            return true;
        }

        /// <summary>A one-storey ell behind the house (the side away from its street), at one end of the back wall.</summary>
        static void Sb3Wing(TileMeshes tm, Vector2 centre, Vector2 u, float hu, float hv, float y0, float eave, float floor)
        {
            uint h = HouseHash(Mathf.RoundToInt(centre.x * 2f), Mathf.RoundToInt(centre.y * 2f), 301u);
            if ((h & 0xFF) >= 102u || hu < 3.5f) return;   // two in five
            Vector2 v = new Vector2(-u.y, u.x);
            if (!hwMap.NearestRoadPoint(centre, 80f, true, out int ei, out float s, out _)) return;
            Vector2 toRoad = Sb9To(centre, hwMap.edges[ei].PointAt(s)) - centre;
            // the back: the long side away from the street (a house whose end faces the street: no wing)
            float dv = Vector2.Dot(toRoad, v), du = Vector2.Dot(toRoad, u);
            if (Mathf.Abs(du) > Mathf.Abs(dv)) return;
            Vector2 back = v * (dv > 0f ? -1f : 1f);
            float ww = Mathf.Clamp(hu * 0.38f, 1.9f, 3.0f);                    // half its width
            float wd = 3.5f + ((h >> 8) & 3u) * 0.5f;                            // its depth
            float end = (((h >> 10) & 1u) == 0u ? 1f : -1f) * (hu - ww - 0.4f);
            Vector2 a0 = centre + u * end + back * hv;                           // the middle of its root on the back wall
            Vector2 wc = a0 + back * (wd * 0.5f);
            // stay off every street, driveway and the lot's neighbours' boxes
            for (int i = -1; i <= 1; i += 2)
                for (int j = 0; j <= 1; j++)
                {
                    Vector2 p = a0 + u * (ww * i) + back * (wd * j + 0.5f * j);
                    if (hwMap.NearestRoadPoint(p, 30f, false, out int e2, out _, out float d2) && d2 < hwMap.edges[e2].width * 0.5f + 3f) return;
                    if (OnDriveway(p, 1.0f)) return;
                    foreach (var bx in tm.houseBoxes)
                    {
                        Vector2 q = p - bx.c; Vector2 bv = new Vector2(-bx.u.y, bx.u.x);
                        if (Mathf.Abs(Vector2.Dot(q, bx.u)) < bx.hu + 0.5f && Mathf.Abs(Vector2.Dot(q, bv)) < bx.hv + 0.5f) return;
                    }
                }
            float e2v = Mathf.Min(eave, floor + 2.9f);
            if (e2v < floor + 2.3f) return;
            // its ridge no higher than the house's eave + 0.3 (it runs into the back wall under the main roof)
            float slope = Mathf.Clamp((eave + 0.3f - e2v) / ww, 0.25f, 0.55f);
            var keep = Bucket.Tint;
            Bucket.Tint = HouseTintOf(centre);
            houseFloorY = floor; houseBrickAt = centre;
            // its three walls (the root is the house's back wall)
            Vector2 c0 = a0 - u * ww, c1 = a0 + u * ww, c2 = c1 + back * wd, c3 = c0 + back * wd;
            Vector2 side = u;   // c1..c2 faces +u, c3..c0 faces -u, c2..c3 faces back
            HouseWall(tm, c1, c2, y0, e2v, side);
            HouseWall(tm, c2, c3, y0, e2v, back);
            HouseWall(tm, c3, c0, y0, e2v, -side);
            houseFloorY = float.NaN;
            // its roof: the ridge along its depth, buried in the house at the root, a gable at its end
            HouseRoofRect(tm, wc, back, wd * 0.5f, ww, e2v, slope, 0.3f, EndBuried, EndGable, 0.6f, 0f);
            Bucket.Tint = keep;
            tm.houseBoxes.Add((wc, back, wd * 0.5f + 0.3f, ww + 0.3f));
            Sb3Wings++;
        }
    
        // =====================================================================
        //  STRIP-CENTRE STOREFRONTS (round 4)
        // =====================================================================
        /// <summary>The house atlas's plain glass (the 1-over-1 sash cell's LOWER pane: the upper has a blind), inside its frame.</summary>
        const float Sb3GlassU0 = 0.232f, Sb3GlassU1 = 0.368f, Sb3GlassV0 = 0.036f, Sb3GlassV1 = 0.198f;
        public static int Sb3Storefronts;

        /// <summary>A strip centre's shopfront a..c, y0 (the walk) to y1 (the sign band's foot), in place of the shops
        /// atlas's photographed New York fronts: a concrete kickplate, aluminium storefront in 1.5 m lites set 0.15 m
        /// back with dark-bronze mullions, a transom bar, a glass door with a push bar in one bay in three; the canopy
        /// and the sign band stay the building pass's (EmitStorefront).</summary>
        static void Sb3Storefront(TileMeshes tm, Vector2 a, Vector2 c, float y0, float y1, Vector2 n, int seed)
        {
            float W = Vector2.Distance(a, c);
            if (W < 1f || y1 < y0 + 2.2f) return;
            Vector2 dir = (c - a) / W;
            Vector3 N = new Vector3(n.x, 0f, n.y);
            var keep = Bucket.Tint; bool keepNc = Bucket.NoCollide;
            Bucket.NoCollide = false;
            var bronze = new Color32(TintByte(0.34f), TintByte(0.31f), TintByte(0.28f), 0);
            const float back = 0.15f;
            float kick = y0 + 0.45f, transom = Mathf.Min(y1 - 0.25f, y0 + 3.0f);
            int bays = Mathf.Max(1, Mathf.RoundToInt(W / CovBayM));
            float bw = W / bays;
            Vector2 ab = a - n * back, cb = c - n * back;
            // (round 6: the bulkhead under the glass in brick, or in painted panel; the header a painted band - both were the
            // roof concrete, dark pebbles from the car)
            // (round 7: one brick and one paint a building, by its number)
            Sb3Look(seed, out var panel, out _, out var brickT, out bool brick);
            bool views = Sb4HasStrip(CityPropKit.StripShop0) && transom - y0 > 1.8f;
            const float proud = 0.04f;   // the bulkhead stands this far before the pane, which runs behind it to the floor
            for (int i = 0; i < bays; i++)
            {
                uint h = (uint)(seed * 73856093) ^ (uint)(i * 19349663); h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
                bool door = (h % 3u) == 0u || bays == 1;
                float x0 = bw * i, x1 = bw * (i + 1);
                int lites = Mathf.Max(1, Mathf.RoundToInt((x1 - x0) / 1.5f));
                float lw = (x1 - x0) / lites;
                int doorAt = door ? lites / 2 : -1;
                bool open = (h >> 20) % 10u < 7u;   // (round 6: seven shops in ten leave their lights on: a shop is lit or dark as one)
                // (round 7) the bulkhead under the glass, open at the door
                void Bulk(float from, float to)
                {
                    if (to - from < 0.02f) return;
                    Vector2 p = ab + dir * from + n * proud, q = ab + dir * to + n * proud;
                    if (brick) { Bucket.Tint = brickT; HmPlain(tm, HmNew, p, q, y0, kick, n, y0, from); }
                    else { Bucket.Tint = panel; Sb2Trim(tm, L(p, y0, tm), L(q, y0, tm), L(q, kick, tm), L(p, kick, tm), N); }
                }
                if (doorAt < 0) Bulk(x0, x1); else { Bulk(x0, x0 + lw * doorAt); Bulk(x0 + lw * (doorAt + 1), x1); }
                // (round 7) what is behind the glass: the room its sign promises, to scale, lit after dark; one shop in ten to let,
                // one in six shut with its blinds down
                if (views)
                {
                    int word = Sb4Word(a, dir, bw, i); uint sh = Sb4Hash(a + dir * (bw * i), 383u);
                    int view = word < 0 ? 9 : (sh >> 6) % 6u == 0u ? 10 : Sb3ViewOf[word];
                    if (view == 4 && ((sh >> 12) & 1u) != 0u) view = 11;
                    // (a dark wall 10 cm behind the pane: what a car meets, and what stands there past the pane's range)
                    Bucket.Tint = new Color32(60, 62, 64, 0); Vector2 bk = n * 0.10f;
                    Sb2Face(Sb2B, L(ab + dir * x0 - bk, y0, tm), L(ab + dir * x1 - bk, y0, tm), L(ab + dir * x1 - bk, transom, tm), L(ab + dir * x0 - bk, transom, tm), N,
                            new Vector2(Sb3GlassU0, Sb3GlassV0), new Vector2(Sb3GlassU1, Sb3GlassV0), new Vector2(Sb3GlassU1, Sb3GlassV1), new Vector2(Sb3GlassU0, Sb3GlassV1));
                    CityPropKit.Piece(tm.props, (byte)(CityPropKit.StripShop0 + view), L(ab + dir * ((x0 + x1) * 0.5f), y0, tm), n, x1 - x0, CityPropKit.HeightCode((transom - y0) / 3f), true);
                }
                for (int k = 0; k < lites; k++)
                {
                    float l0 = x0 + lw * k, l1 = l0 + lw;
                    float g0 = k == doorAt ? y0 : kick;
                    Bucket.Tint = new Color32(122, 126, 130, 0);
                    // (half the lites the other way round: the same reflection in every pane reads as wallpaper)
                    bool flip = ((h >> (4 + k)) & 1u) != 0u;
                    if (!views)
                    {
                    float key = Sb3LiteKey(ab + dir * l0, dir, lw, flip, open);
                    float gu0 = key + (flip ? Sb3GlassU1 : Sb3GlassU0), gu1 = key + (flip ? Sb3GlassU0 : Sb3GlassU1);
                    Sb2Face(Sb2B, L(ab + dir * l0, g0, tm), L(ab + dir * l1, g0, tm), L(ab + dir * l1, transom, tm), L(ab + dir * l0, transom, tm), N,
                            new Vector2(gu0, Sb3GlassV0), new Vector2(gu1, Sb3GlassV0), new Vector2(gu1, Sb3GlassV1), new Vector2(gu0, Sb3GlassV1));
                    }
                    Bucket.Tint = bronze;
                    Sb2Board(tm, ab + dir * (l0 - 0.025f), ab + dir * (l0 + 0.025f), y0, transom, n, 0.06f, false, false);
                    if (k == doorAt)
                    {
                        // (round 7: the door's stiles and its bottom rail)
                        Sb2Board(tm, ab + dir * (l0 + 0.025f), ab + dir * (l0 + 0.11f), y0, y0 + 2.1f, n, 0.05f, false, false);
                        Sb2Board(tm, ab + dir * (l1 - 0.11f), ab + dir * (l1 - 0.025f), y0, y0 + 2.1f, n, 0.05f, false, false);
                        Sb2Board(tm, ab + dir * l0, ab + dir * l1, y0, y0 + 0.22f, n, 0.05f, true, false);
                        Sb2Board(tm, ab + dir * l0, ab + dir * l1, y0 + 2.1f, y0 + 2.16f, n, 0.05f, true, true);
                        Sb2Board(tm, ab + dir * (l0 + 0.1f), ab + dir * (l1 - 0.1f), y0 + 1.0f, y0 + 1.05f, n, 0.08f, true, true);
                    }
                    else Sb2Board(tm, ab + dir * l0, ab + dir * l1, kick, kick + 0.06f, n, 0.04f, true, false);
                }
                Bucket.Tint = bronze;
                Sb2Board(tm, ab + dir * x0, ab + dir * x1, transom, transom + 0.1f, n, 0.07f, false, true);
            }
            Bucket.Tint = bronze;
            Sb2Board(tm, cb - dir * 0.025f, cb + dir * 0.025f, y0, transom, n, 0.06f, false, false);
            Vector3 D = new Vector3(dir.x, 0f, dir.y); float hd = transom + 0.1f;
            Bucket.Tint = panel;
            Sb2Trim(tm, L(a, y0, tm), L(ab, y0, tm), L(ab, y1, tm), L(a, y1, tm), D);
            Sb2Trim(tm, L(cb, y0, tm), L(c, y0, tm), L(c, y1, tm), L(cb, y1, tm), -D);
            Sb2Trim(tm, L(a, hd, tm), L(c, hd, tm), L(cb, hd, tm), L(ab, hd, tm), Vector3.down);
            if (y1 > hd + 0.01f) Sb2Trim(tm, L(a, hd, tm), L(c, hd, tm), L(c, y1, tm), L(a, y1, tm), N);
            Bucket.Tint = keep; Bucket.NoCollide = keepNc;
            Sb3Storefronts++;
        }

        /// <summary>The room behind the glass for each sign's word (tools/city/strip_signs.py's order; the views' in shop_views.py:
        /// 0 general store, 1 hardware, 2 laundry, 3 salon, 4 and 11 a place to eat, 5 beds, 6 second-hand clothes, 7 furniture, 8 office,
        /// 9 to let, 10 shut).</summary>
        static readonly byte[] Sb3ViewOf = { 3, 3, 8, 2, 4, 4, 0, 0, 8, 6, 1, 1, 4, 4, 8, 3, 4, 7, 1, 7, 5, 6, 0, 0 };

        /// <summary>A strip centre's own colours, by its number: the painted panel (stucco), the accent (its coping, its stripe), the
        /// brick, and whether its piers and bulkheads are brick.</summary>
        static void Sb3Look(int seed, out Color32 panel, out Color32 accent, out Color32 brickT, out bool brick)
        {
            uint fh = (uint)seed * 2654435761u; fh ^= fh >> 15;
            panel = SbPanels[(fh >> 4) % 3u];
            accent = SbAccents[(fh >> 12) % (uint)SbAccents.Length];
            brickT = HmTint(SbBricks[(int)((fh >> 8) % (uint)SbBricks.Length)]);
            brick = HmReady() && (fh % 5u) < 4u;
        }
        /// <summary>A strip centre's bricks (round 9: browner than the houses', whose red over a whole centre was a poster).</summary>
        static readonly Vector3[] SbBricks = { new Vector3(0.82f, 0.82f, 0.82f), new Vector3(0.70f, 0.76f, 0.80f), new Vector3(0.90f, 0.98f, 0.98f), new Vector3(0.96f, 0.90f, 0.86f) };
        static readonly Color32[] SbAccents = { new Color32(46, 68, 54, 0), new Color32(86, 48, 44, 0), new Color32(48, 58, 84, 0), new Color32(66, 56, 48, 0), new Color32(58, 82, 84, 0) };

        // =====================================================================
        //  THE ONE-STOREY STRIP CENTRE (round 7)
        // =====================================================================
        /// <summary>The strip centre being drawn is one storey (sb3Low): it gets the covered walk, the tall sign band and plain masonry
        /// walls. A shop building with offices over it keeps its storeys, with a plain shopfront.</summary>
        static bool sb3One;
        /// <summary>The shop buildings of one storey, and the height each has with the strips' switch on and off. Of Charlotte's 5,900 shops
        /// outside the loop about 160 say they have two storeys or more; some 3,600 have no height in the data at all and stood at the
        /// importer's guess of 8.5 m, one row of office windows over every strip centre. With no tag a shop is one storey and as
        /// tall as such a building is: 5.9 m small, 7.7 m a supermarket.</summary>
        static System.Collections.Generic.Dictionary<int, (float on, float off)> sb3Low;
        static CityMap sb3LowMap;

        /// <summary>Set the one-storey shops' heights for the switch as it stands (after LowRiseApply, before anything reads a height;
        /// a picture job calls it again when it turns the switch). Never on: nothing is touched.</summary>
        public static void Sb3StripHeights(CityMap map)
        {
            if (!SmallBldg3StripOn && (sb3Low == null || sb3LowMap != map)) return;
            Sb3LowTable(map);
            foreach (var kv in sb3Low) map.footprints[kv.Key].h = SmallBldg3StripOn ? kv.Value.on : kv.Value.off;
        }

        static void Sb3LowTable(CityMap map)
        {
            if (sb3Low == null || sb3LowMap != map)
            {
                var fs = map.footprints;
                var low = new System.Collections.Generic.Dictionary<int, (float, float)>();
                int cut = 0;
                for (int i = 0; i < fs.Length; i++)
                {
                    var f = fs[i];
                    if (f == null || f.pts == null || f.pts.Length < 3 || f.style != 4 || f.hidden || f.part || f.replaced || f.gable || f.roof != 0 || f.landmark != 0 || f.noSwap || f.minH > 0.05f) continue;
                    if (f.h <= ShopFloorH + 1.5f || f.h > 9.1f) continue;
                    bool data = LrInfoOf(i, out var info);
                    if (map.footprintBounds.Contains(f.centre) && !(data && info.cls == LcStrip)) continue;   // (the loop's own shops)
                    bool tagH = data && (info.flags & LrFHeight) != 0, tagL = data && (info.flags & LrFLevels) != 0;
                    if (tagL && info.levels >= 2) continue;
                    if (tagH && f.h > 7.6f && !(tagL && info.levels == 1)) continue;
                    float h = f.h;
                    if (!tagH && h > 7.0f)
                    {
                        float a = LrArea(f.pts), j = (LrHash(f.centre, 389u) & 0xFF) / 255f;
                        h = (a < 600f ? 5.9f : a < 3000f ? 6.1f : a < 8000f ? 6.7f : 7.7f) + 0.4f * j;
                        cut++;
                    }
                    low[i] = (h, f.h);
                }
                sb3Low = low; sb3LowMap = map;
                Debug.Log($"[City] SMALL BUILDINGS 3: {low.Count} one-storey shop buildings, {cut} of them lowered from the importer's guess");
            }
        }
        /// <summary>Its parapet: less than the office block's 1.1 m, the band is tall as it is.</summary>
        const float Sb3ParapetM = 0.6f;
        public static int Sb3StripWalls, Sb3Fascias;

        /// <summary>Are its side and back walls brick (five in eight), or painted block?</summary>
        static bool Sb9SideBrick(int seed) => ((((uint)seed * 40503u) >> 9) & 7u) < 5u;
        /// <summary>The paint of a block wall: buff, putty, grey, tan. (It wore the front's white panel: in the sun a 45 m end wall was a
        /// blank white box, brighter than the sky behind it.)</summary>
        static Color32 Sb9BlockPaint(int seed) => HmTint(SbBlocks[(((uint)seed * 40503u) >> 17) % (uint)SbBlocks.Length]);
        static readonly Vector3[] SbBlocks = { new Vector3(0.76f, 0.68f, 0.54f), new Vector3(0.66f, 0.63f, 0.56f), new Vector3(0.58f, 0.60f, 0.61f), new Vector3(0.70f, 0.58f, 0.46f) };

        /// <summary>A side or a back of a one-storey strip: brick, or painted block, from the foot to a coping. No windows.</summary>
        static void Sb3StripWall(TileMeshes tm, Vector2 a, Vector2 c, float ya, float y1, Vector2 n, int seed, float floor)
        {
            Sb3Look(seed, out var panel, out var accent, out var brickT, out _);
            var keep = Bucket.Tint; Vector3 N = new Vector3(n.x, 0f, n.y);
            uint fh = (uint)seed * 40503u;
            bool brick = Sb9SideBrick(seed); int kind = brick ? HmNew : HmPaint;
            Color32 wall = brick ? brickT : Sb9BlockPaint(seed);
            float W = Vector2.Distance(a, c);
            Vector2 dir = (c - a).normalized;
            Color32 Shade(Color32 k, float g) => new Color32((byte)Mathf.Clamp(k.r * g, 0f, 255f), (byte)Mathf.Clamp(k.g * g, 0f, 255f), (byte)Mathf.Clamp(k.b * g, 0f, 255f), k.a);
            // (round 9: r8's 55 m of one brick on N Tryon Street was a flat red slab whose courses beat against the screen. In bays, as
            // such walls are laid: a pier every 7.6 m, each bay a little of its own shade and with its courses' joints elsewhere, a dark
            // foot, a painted band under the coping, downspouts, a steel service door)
            int bays = y1 - ya > 3f && W >= 9f && Bucket.NoCollide == false ? Mathf.Max(1, Mathf.RoundToInt(W / 7.6f)) : 1;
            for (int k = 0; k < bays; k++)
            {
                uint bh = Sb4Hash(a + dir * (k * 7.6f), 397u);
                Bucket.Tint = bays == 1 ? wall : Shade(wall, 1f + ((bh & 15u) - 7.5f) * 0.006f);
                HmPlain(tm, kind, a + dir * (W * k / bays), a + dir * (W * (k + 1) / bays), ya, y1, n, floor, bays == 1 ? 0f : ((bh >> 4) & 31u) * 0.11f);
            }
            if (bays > 1)
            {
                bool nc = Bucket.NoCollide; Bucket.NoCollide = true;
                Vector2 o = n * 0.025f;
                Bucket.Tint = Shade(wall, 0.72f);
                HmPlain(tm, kind, a + o, c + o, ya, Mathf.Max(floor, ya) + 0.75f, n, floor, 0f);
                Bucket.Tint = brick ? panel : accent;
                Sb2Trim(tm, L(a + o, y1 - 0.86f, tm), L(c + o, y1 - 0.86f, tm), L(c + o, y1 - 0.58f, tm), L(a + o, y1 - 0.58f, tm), N);
                for (int k = 0; k <= bays; k++)
                {
                    const float hw = 0.22f, pr = 0.11f;
                    float x = Mathf.Clamp(W * k / bays, hw, W - hw);
                    Vector2 p0 = a + dir * (x - hw), p1 = a + dir * (x + hw), q0 = p0 + n * pr, q1 = p1 + n * pr;
                    Bucket.Tint = Shade(wall, 0.93f);
                    HmPlain(tm, kind, q0, q1, ya, y1 - 0.18f, n, floor, x);
                    HmPlain(tm, kind, p0, q0, ya, y1 - 0.18f, -dir, floor, x);
                    HmPlain(tm, kind, q1, p1, ya, y1 - 0.18f, dir, floor, x);
                    if ((k & 1) == 1 && x + 0.5f < W)
                    {
                        Bucket.Tint = accent;
                        Sb2Board(tm, a + dir * (x + hw + 0.05f), a + dir * (x + hw + 0.15f), ya, y1 - 0.18f, n, 0.09f, false, false);
                    }
                }
                Vector2 dm = a + dir * (W * ((fh >> 12) % (uint)bays + 0.5f) / bays);
                float gy = fixMap != null ? LatticeY(fixMap, dm.x + n.x * 0.3f, dm.y + n.y * 0.3f) : float.NaN;
                if (Mathf.Abs(gy - floor) < 0.3f)
                {
                    float dy = Mathf.Max(gy, floor);
                    void Leaf(float hw, float top, float pr, Color32 t)
                    {
                        Bucket.Tint = t; Vector2 p = dm - dir * hw + n * pr, q = dm + dir * hw + n * pr;
                        Sb2Trim(tm, L(p, dy, tm), L(q, dy, tm), L(q, dy + top, tm), L(p, dy + top, tm), N);
                    }
                    Leaf(0.56f, 2.18f, 0.035f, new Color32(52, 52, 52, 0));
                    Leaf(0.48f, 2.10f, 0.045f, new Color32(92, 94, 96, 0));
                }
                Bucket.NoCollide = nc;
            }
            Bucket.Tint = accent;
            Sb2Board(tm, a - dir * 0.05f, c + dir * 0.05f, y1 - 0.18f, y1 + 0.03f, n, 0.06f, true, true);
            Bucket.Tint = keep;
            Sb3StripWalls++;
        }

        /// <summary>A one-storey strip's copy past the far plane (CityMeshes.Proxies.cs) in the near walls' own brick and paint: it wore the
        /// office block's rows of windows, lit at night, and changed class when its tile came up.</summary>
        static bool Sb3FarHere => proxyBuild && SmallBldg3StripOn && SmallBldg2On && FloorFixOn;
        internal static bool Sb3IsLow(int fi) => sb3Low != null && sb3Low.ContainsKey(fi) && HmReady();

        /// <summary>One wall of that copy: a side or a back plain from its foot to the coping; the front one pane a shop
        /// (lit at night) under the sign band.</summary>
        static void Sb3FarWall(TileMeshes tm, Vector2 a, Vector2 c, float y0, float y1, Vector2 n, int seed, float floor, bool front)
        {
            if (y1 <= y0 + 0.05f) return;
            float yg = front ? Mathf.Clamp(floor + ShopFloorH, y0, y1) : y0;
            var keep = Bucket.Tint; bool keepOn = Bucket.FacOn;
            // (round 9: the row of the atlas' office windows was dark at night where the tile's shops are lit, so a centre's lights came
            // on as its tile did. One pane a shop, lit where that shop is: its name's draw, its shutters', as the tile's)
            if (front && yg > floor + 1.5f)
            {
                float W = Vector2.Distance(a, c); int nf = ShopFrontCount(W, true); float bw = W / nf; Vector2 dir = (c - a) / Mathf.Max(W, 0.01f);
                Sb3Look(seed, out var pn, out _, out var bt, out bool bulk);
                sb9Bay0 = 0; sb3Seed = seed; Bucket.FacOn = false;
                float kick = Mathf.Max(floor + 0.45f, y0 + 0.02f);
                yg = Mathf.Min(yg, floor + 3.1f);
                Bucket.Tint = bulk ? bt : HmTint(new Vector3(pn.r, pn.g, pn.b) / 118f);
                HmPlain(tm, bulk ? HmNew : HmPaint, a, c, y0, kick, n, floor, 0f);
                Bucket.Tint = new Color32(122, 126, 130, 0);
                for (int i = 0; i < nf && yg > kick + 0.5f; i++)
                {
                    Vector2 p = a + dir * (bw * i), q = a + dir * (bw * (i + 1));
                    bool lit = Sb4Word(a, dir, bw, i) >= 0 && (Sb4Hash(p, 383u) >> 6) % 6u != 0u;
                    float key = Sb3LiteKey(p, dir, bw, false, lit);
                    Sb2Face(Sb2B, L(p, kick, tm), L(q, kick, tm), L(q, yg, tm), L(p, yg, tm), new Vector3(n.x, 0f, n.y),
                            new Vector2(key + Sb3GlassU0, Sb3GlassV0), new Vector2(key + Sb3GlassU1, Sb3GlassV0), new Vector2(key + Sb3GlassU1, Sb3GlassV1), new Vector2(key + Sb3GlassU0, Sb3GlassV1));
                }
                Bucket.Tint = keep; Bucket.FacOn = keepOn;
            }
            else if (yg > y0 + 0.05f) EmitFacadeQuad(tm, Slot.FacadeGlass, a, c, y0, yg, n);
            if (y1 > yg + 0.05f)
            {
                Sb3Look(seed, out var panel, out _, out var brickT, out _);
                bool brick = !front && Sb9SideBrick(seed);   // (Sb3StripWall's own draw)
                Bucket.FacOn = false;
                Bucket.Tint = brick ? brickT : front ? HmTint(new Vector3(panel.r, panel.g, panel.b) / 118f) : Sb9BlockPaint(seed);
                HmPlain(tm, brick ? HmNew : HmPaint, a, c, yg, y1, n, floor, 0f);
                Sb3FarWalls++;
            }
            Bucket.Tint = keep; Bucket.FacOn = keepOn;
        }
        public static int Sb3FarWalls;

        /// <summary>The front over the shops: a tall band of stucco for the signs between brick (or painted) piers, an accent stripe
        /// under it, a coping. From just under the shops' top line, 1 cm before the wall line, so no seam opens to the sky.</summary>
        static void Sb3Fascia(TileMeshes tm, Vector2 a, Vector2 c, float ya, float y1, Vector2 n, int seed, float floor)
        {
            float W = Vector2.Distance(a, c);
            if (W < 0.3f || y1 < ya + 0.4f) return;
            Sb3Look(seed, out var panel, out var accent, out var brickT, out bool brick);
            var keep = Bucket.Tint; Vector3 N = new Vector3(n.x, 0f, n.y); Vector2 dir = (c - a) / W, o = n * 0.01f;
            float y0 = ya - 0.05f;
            // the wall itself
            if (brick) { Bucket.Tint = brickT; HmPlain(tm, HmNew, a + o, c + o, y0, y1, n, floor, 0f); }
            else { Bucket.Tint = panel; Sb2Trim(tm, L(a + o, y0, tm), L(c + o, y0, tm), L(c + o, y1, tm), L(a + o, y1, tm), N); }
            // the sign band, 7 cm proud, its joints every two shops
            float s0 = ya + 0.10f, s1 = Mathf.Min(y1 - 0.30f, s0 + 2.1f);
            float m = brick ? Mathf.Min(0.9f, W * 0.04f) : 0f;
            Bucket.Tint = panel;
            if (s1 > s0 + 0.8f) Sb2Board(tm, a + dir * m, c - dir * m, s0, s1, n, 0.10f, true, true);
            Bucket.Tint = accent;
            if (s1 > s0 + 0.8f)
            {
                Sb2Board(tm, a + dir * m, c - dir * m, s0 - 0.02f, s0 + 0.16f, n, 0.13f, true, true);
                int joints = Mathf.FloorToInt((W - 2f * m) / 15f);
                Bucket.Tint = new Color32((byte)(panel.r * 0.62f), (byte)(panel.g * 0.62f), (byte)(panel.b * 0.62f), 0);
                for (int j = 1; j <= joints; j++)
                {
                    Vector2 p = a + dir * (m + (W - 2f * m) * j / (joints + 1f));
                    Sb2Board(tm, p - dir * 0.012f, p + dir * 0.012f, s0 + 0.16f, s1, n, 0.104f, false, false);
                }
                Bucket.Tint = accent;
            }
            Sb2Board(tm, a - dir * 0.05f, c + dir * 0.05f, y1 - 0.20f, y1 + 0.03f, n, 0.08f, true, true);
            Sb10Parapets(tm, a, dir, W, y1, n, seed, floor, panel, accent, brickT, brick);
            Bucket.Tint = keep;
            Sb3Fascias++;
        }

        /// <summary>A boxed column of the covered walk: a square brick pier to knee height under a square painted shaft.</summary>
        static void Sb3BoxPost(TileMeshes tm, Vector2 p, Vector2 n, float foot, float top)
        {
            var keep = Bucket.Tint; Vector2 t = new Vector2(-n.y, n.x);
            void Box(float half, float ya, float yb, bool masonry)
            {
                for (int s = 0; s < 4; s++)
                {
                    Vector2 f = s == 0 ? n : s == 1 ? t : s == 2 ? -n : -t, r = new Vector2(-f.y, f.x);
                    Vector2 q0 = p + f * half - r * half, q1 = p + f * half + r * half;
                    if (masonry) HmPlain(tm, HmNew, q0, q1, ya, yb, f, foot, s * 2f * half);
                    else Sb2Trim(tm, L(q0, ya, tm), L(q1, ya, tm), L(q1, yb, tm), L(q0, yb, tm), new Vector3(f.x, 0f, f.y));
                }
                if (masonry) { Vector2 a = p - t * half - n * half, b = p + t * half - n * half, c = p + t * half + n * half, d = p - t * half + n * half; Sb2Trim(tm, L(a, yb, tm), L(b, yb, tm), L(c, yb, tm), L(d, yb, tm), Vector3.up); }
            }
            Sb3Look(sb3Seed, out var panel, out _, out var brickT, out bool brick);
            float knee = foot + 0.95f;
            if (brick && top - foot > 2f) { Bucket.Tint = brickT; Box(0.28f, foot, knee, true); Bucket.Tint = panel; Box(0.20f, knee, top, false); }
            else { Bucket.Tint = panel; Box(0.21f, foot, top, false); }
            Bucket.Tint = keep;
            Sb4Posts++;
        }
        static int sb3Seed;
        static float sb3BandY;   // the foot of the front's sign band (every run's signs hang on the one line)
    
        /// <summary>A storefront's painted panel (bulkhead, reveals, header): stucco cream, tan, warm grey, bronze brown.</summary>
        static readonly Color32[] SbPanels = { new Color32(134, 128, 112, 0), new Color32(118, 104, 82, 0), new Color32(112, 110, 104, 0), new Color32(70, 60, 50, 0) };

        /// <summary>The U key (whole repeats) that makes one lite of shop glass lit, or dark, after dark: PSX/Lit draws a window's
        /// coin from its texture repeat, the mask's id and the 23 m world cell its repeat starts in, so the same sum is done here
        /// and the first repeat whose coin falls well inside the wanted side is taken - in every cell its start is within half a
        /// metre of. <paramref name="p0"/> the lite's end the wall starts from, <paramref name="flip"/> its picture turned round.</summary>
        static float Sb3LiteKey(Vector2 p0, Vector2 dir, float lw, bool flip, bool lit)
        {
            float perU = lw / (Sb3GlassU1 - Sb3GlassU0);
            Vector2 at = flip ? p0 + dir * (lw + Sb3GlassU0 * perU) : p0 - dir * (Sb3GlassU0 * perU);
            int best = 0; float bestV = lit ? 2f : -1f;
            for (int k = 0; k < 48; k++)
            {
                float lo = 2f, hi = -1f;
                for (int q = 0; q < 4; q++)
                {
                    float cx = Mathf.Floor((at.x + ((q & 1) == 0 ? -0.5f : 0.5f)) / 23f), cy = Mathf.Floor((at.y + (q < 2 ? -0.5f : 0.5f)) / 23f);
                    float h = Sb3Frac(134f / 255f * 7.13f + Sb3Hash12(cx + k * 131f, cy));   // (134: the sheet's own id for this pane)
                    lo = Mathf.Min(lo, h); hi = Mathf.Max(hi, h);
                }
                if (lit ? hi < bestV : lo > bestV) { bestV = lit ? hi : lo; best = k; }
                if (lit ? hi < 0.10f : lo > 0.65f) break;
            }
            return best;
        }
        static float Sb3Frac(float x) => x - Mathf.Floor(x);
        /// <summary>PSXWet.cginc's PSXLitHash.</summary>
        static float Sb3Hash12(float x, float y)
        {
            float a = Sb3Frac(x * 0.1031f), b = Sb3Frac(y * 0.1031f), c = a;
            float d = a * (b + 33.33f) + b * (c + 33.33f) + c * (a + 33.33f);
            a += d; b += d; c += d;
            return Sb3Frac((a + b) * c);
        }

        /// <summary>The pack house's lot (w along the street, d deep; <paramref name="fwd"/> toward the street) as a
        /// generated house the size of the model's (its bounding box holds the porch): the body 0.9 w x 0.72 d, set back
        /// so its porch's front stands where the model's did, one storey or a storey and a half by a hash, a front porch
        /// across most of it, then the parts and wing every house gets.</summary>
        static void Sb3LotHouse(TileMeshes tm, Vector2 pos, Vector2 rgt, Vector2 fwd, float w, float d, float y0, float floor)
        {
            uint h = HouseHash(Mathf.RoundToInt(pos.x * 2f), Mathf.RoundToInt(pos.y * 2f), 307u);
            float hu = w * 0.45f, hv = d * 0.36f;
            Vector2 c = pos - fwd * (d * 0.5f - hv - 2.4f);                       // 2.4 m of porch in front of the body
            float storey = ((h & 3u) == 0u) ? 4.6f : 2.9f;                        // one in four a storey and a half
            float eave = floor + storey, ridge = eave + hv * (storey > 4f ? 0.75f : 0.55f);
            // the long side to the street: u along the street, v (its normal) toward it
            sb10Later = true;
            EmitGableHouse(tm, c, rgt, hu, hv, y0, eave, ridge, Slot.FacadeHouse, floor);
            sb10Later = false;
            if (Sb2Here && hwMap != null)
            {
                var keep = Bucket.Tint; Bucket.Tint = HouseTintOf(c);
                houseEra = EraPrewar;   // (HousePorch's shapes: deck, posts, shed roof)
                // (round 5: where the house has a garage door, the porch stands beside it, over the entrance)
                Vector2 pm = c + fwd * hv; float pW = 2f * hu;
                if (sb5LastGar)
                {
                    float left = sb5GarA + hu, right = hu - sb5GarB;
                    pm += rgt * (right > left ? (sb5GarB + hu) * 0.5f : (sb5GarA - hu) * 0.5f);
                    pW = Mathf.Max(left, right);
                }
                HousePorch(tm, pm, fwd, rgt, pW, eave, floor, true);
                sb5Gar = sb5LastGar; if (Sb3Here) Sb10BoxShrubs(tm, c, rgt, new Vector2(-rgt.y, rgt.x), hu, hv); sb5Gar = false;   // SMALL BUILDINGS 10
                Bucket.Tint = keep;
            }
            tm.houseSeats.Add(new HouseSeat { kind = 3, c = c, u = rgt, hu = hu, hv = hv, y0 = y0, floor = floor });
        }

        /// <summary>The pictures' helper: the strip centre (EmitFootprint's covShop: a shop outside the core, its plain
        /// shopfront on one wall) with the longest front within <paramref name="r"/> m of <paramref name="p"/>, not
        /// one of <paramref name="used"/>: that front's ends (left to right seen from outside) and its normal. <paramref name="one"/>:
        /// 1 a one-storey one, 2 a taller one, 0 either.</summary>
        public static bool Sb3StripNear(CityMap map, Vector2 p, float r, System.Collections.Generic.HashSet<int> used, out int best, out Vector2 fa, out Vector2 fc, out Vector2 fn, int one = 0)
        {
            best = -1; fa = fc = fn = Vector2.zero; float bestL = 15f;
            if (one != 0) Sb3LowTable(map);   // (the heights stay as they are)
            for (int i = 0; i < map.footprints.Length; i++)
            {
                var f = map.footprints[i];
                if (f == null || f.style != 4 || f.hidden || f.part || f.replaced || f.pts == null || f.pts.Length < 3 || used.Contains(i)) continue;
                if ((f.centre - p).sqrMagnitude > r * r || f.h <= ShopFloorH + 1.5f) continue;
                if (one != 0 && (one == 1) != sb3Low.ContainsKey(i)) continue;
                if (map.footprintBounds.Contains(f.centre) && !LrIs(i, LcStrip)) continue;
                int rei = -1; float rs = 0f;
                bool byLot = NearestLotPoint(map, f.centre, 90f, out Vector2 lotQ);
                if (!byLot && !map.NearestRoadPoint(f.centre, 70f, true, out rei, out rs, out _)) continue;
                Vector2 toRoad = ((byLot ? lotQ : map.edges[rei].PointAt(rs)) - f.centre).normalized;
                float bestDot = 0.5f; int wall = -1; int n0 = f.pts.Length;
                for (int k = 0; k < n0; k++)
                {
                    Vector2 d = f.pts[(k + 1) % n0] - f.pts[k];
                    if (d.sqrMagnitude < 4f) continue;
                    float dt = Vector2.Dot(new Vector2(d.y, -d.x).normalized, toRoad);
                    if (dt > bestDot) { bestDot = dt; wall = k; }
                }
                if (wall < 0) continue;
                Vector2 a = f.pts[wall], c = f.pts[(wall + 1) % n0];
                float len = Vector2.Distance(a, c);
                if (len <= bestL) continue;
                bestL = len; best = i; fa = a; fc = c; fn = new Vector2(c.y - a.y, a.x - c.x) / len;
            }
            return best >= 0;
        }
    }
}
