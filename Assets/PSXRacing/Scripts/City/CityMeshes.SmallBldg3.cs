using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// SMALL BUILDINGS 3 (agent BLDGCLT, 2026-12-21 round 4; PSX_CITY_SMALLBLDG3=1, OFF unless "1"; meant with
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
        public static bool SmallBldg3On = System.Environment.GetEnvironmentVariable("PSX_CITY_SMALLBLDG3") == "1";
        static bool Sb3Here => SmallBldg3On && Sb2Here;
        public static int Sb3Wings, Sb3PropHouses;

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
            Vector2 toRoad = hwMap.edges[ei].PointAt(s) - centre;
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
            var keep = Bucket.Tint;
            var bronze = new Color32(TintByte(0.34f), TintByte(0.31f), TintByte(0.28f), 0);
            const float back = 0.15f;
            float kick = y0 + 0.45f, transom = Mathf.Min(y1 - 0.25f, y0 + 3.0f);
            int bays = Mathf.Max(1, Mathf.RoundToInt(W / CovBayM));
            float bw = W / bays;
            Vector2 ab = a - n * back, cb = c - n * back;
            // (round 6: the bulkhead under the glass in brick, or in painted panel; the header a painted band - both were the
            // roof concrete, dark pebbles from the car)
            uint fh = Sb4Hash(a, 373u);
            var panel = SbPanels[(fh >> 4) % (uint)SbPanels.Length];
            bool brick = HmReady() && (fh % 5u) < 3u;
            var brickT = HmTint(HmNewTints[(int)((fh >> 8) % (uint)HmNewTints.Length)]);
            for (int i = 0; i < bays; i++)
            {
                uint h = (uint)(seed * 73856093) ^ (uint)(i * 19349663); h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
                bool door = (h % 3u) == 0u || bays == 1;
                float x0 = bw * i, x1 = bw * (i + 1);
                if (brick) { Bucket.Tint = brickT; HmPlain(tm, HmNew, ab + dir * x0, ab + dir * x1, y0, kick, n, y0, x0); }
                else { Bucket.Tint = panel; Sb2Trim(tm, L(ab + dir * x0, y0, tm), L(ab + dir * x1, y0, tm), L(ab + dir * x1, kick, tm), L(ab + dir * x0, kick, tm), N); }
                int lites = Mathf.Max(1, Mathf.RoundToInt((x1 - x0) / 1.5f));
                float lw = (x1 - x0) / lites;
                int doorAt = door ? lites / 2 : -1;
                bool open = (h >> 20) % 10u < 7u;   // (round 6: seven shops in ten leave their lights on: a shop is lit or dark as one)
                for (int k = 0; k < lites; k++)
                {
                    float l0 = x0 + lw * k, l1 = l0 + lw;
                    float g0 = k == doorAt ? y0 : kick;
                    Bucket.Tint = new Color32(122, 126, 130, 0);
                    // (half the lites the other way round: the same reflection in every pane reads as wallpaper)
                    bool flip = ((h >> (4 + k)) & 1u) != 0u;
                    float key = Sb3LiteKey(ab + dir * l0, dir, lw, flip, open);
                    float gu0 = key + (flip ? Sb3GlassU1 : Sb3GlassU0), gu1 = key + (flip ? Sb3GlassU0 : Sb3GlassU1);
                    Sb2Face(Sb2B, L(ab + dir * l0, g0, tm), L(ab + dir * l1, g0, tm), L(ab + dir * l1, transom, tm), L(ab + dir * l0, transom, tm), N,
                            new Vector2(gu0, Sb3GlassV0), new Vector2(gu1, Sb3GlassV0), new Vector2(gu1, Sb3GlassV1), new Vector2(gu0, Sb3GlassV1));
                    Bucket.Tint = bronze;
                    Sb2Board(tm, ab + dir * (l0 - 0.025f), ab + dir * (l0 + 0.025f), y0, transom, n, 0.06f, false, false);
                    if (k == doorAt)
                    {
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
            Bucket.Tint = keep;
            Sb3Storefronts++;
        }
    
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
            EmitGableHouse(tm, c, rgt, hu, hv, y0, eave, ridge, Slot.FacadeHouse, floor);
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
                Bucket.Tint = keep;
            }
            tm.houseSeats.Add(new HouseSeat { kind = 3, c = c, u = rgt, hu = hu, hv = hv, y0 = y0, floor = floor });
        }

        /// <summary>The pictures' helper: the strip centre (EmitFootprint's covShop: a shop outside the core, its plain
        /// shopfront on one wall) with the longest front within <paramref name="r"/> m of <paramref name="p"/>, not
        /// one of <paramref name="used"/>: that front's ends (left to right seen from outside) and its normal.</summary>
        public static bool Sb3StripNear(CityMap map, Vector2 p, float r, System.Collections.Generic.HashSet<int> used, out int best, out Vector2 fa, out Vector2 fc, out Vector2 fn)
        {
            best = -1; fa = fc = fn = Vector2.zero; float bestL = 15f;
            for (int i = 0; i < map.footprints.Length; i++)
            {
                var f = map.footprints[i];
                if (f == null || f.style != 4 || f.hidden || f.part || f.replaced || f.pts == null || f.pts.Length < 3 || used.Contains(i)) continue;
                if ((f.centre - p).sqrMagnitude > r * r || f.h <= ShopFloorH + 1.5f) continue;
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
