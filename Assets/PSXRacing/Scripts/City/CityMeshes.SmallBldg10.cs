using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>LONG ROWS, the walk-ups (SMALL BUILDINGS 13, letter l; see CityMeshes.SmallBldg9.cs): in each 22 m of a block of flats an open
    /// stair a metre out under its own gable, and stacks of balconies on posts either side of it.</summary>
    public static partial class CityMeshes
    {
        const float LgWalkMinM = 17f, LgWalkPartM = 22f, LgStairHalf = 2.4f, LgStairOut = 1.0f;

        /// <summary>A block of flats' long wall (HouseWall): in each part an open stair and two stacks of balconies, the units' walls between
        /// them. False: too short, one storey, or not a block of flats.</summary>
        static bool LgFlatWall(TileMeshes tm, Vector2 a, Vector2 c, float y0, float y1, Vector2 n)
        {
            if (!(SmallBldg3Long || SmallBldg3Flats) || !Sb2Here || flatNow == null || houseUnitInner || !houseUnitRow || float.IsNaN(houseFloorY) || hwMap == null) return false;
            float W = Vector2.Distance(a, c), F = houseFloorY;
            int st = FlatsStoreys(flatNow.h); float pitch = (y1 - F) / Mathf.Max(1, st);
            if (W < LgWalkMinM || st < 2 || pitch < 2.35f) return false;
            if (!Sb2SeenFromStreet(n) && !Sb5StreetBefore((a + c) * 0.5f, n)) return false;   // (a back wall, a block no road of ours passes: its windows only)
            Vector2 dir = (c - a) / W;
            int np = Mathf.Max(1, Mathf.RoundToInt(W / LgWalkPartM)); float wp = W / np;
            uint h = LrHash(flatNow.flatsAt, 59);
            houseUnitInner = true;
            var tint = Bucket.Tint;
            try
            {
                for (int k = 0; k < np; k++)
                {
                    float m = (k + 0.5f) * wp; Vector2 mid = a + dir * m;
                    bool bay = HouseStepOffRoad(mid, n, dir, LgStairOut + 1.6f, LgStairHalf + 0.3f) && hwMap.FootprintClear(mid + n * (LgStairOut + 1.2f), 1f);
                    float sw = bay ? LgStairHalf : 0f;
                    // the flats' walls either side, a unit of two windows each 6 to 7 m
                    for (int side = 0; side < 2; side++)
                    {
                        float s0 = side == 0 ? k * wp : m + sw, s1 = side == 0 ? m - sw : (k + 1) * wp;
                        int nu = Mathf.Max(1, Mathf.RoundToInt((s1 - s0) / UnitM));
                        for (int q = 0; q < nu; q++) { Bucket.Tint = tint; HouseWall(tm, a + dir * Mathf.Lerp(s0, s1, q / (float)nu), a + dir * Mathf.Lerp(s0, s1, (q + 1f) / nu), y0, y1, n); HouseUnitsLaid++; }
                        // (the balcony between the two windows of the unit in the middle)
                        Vector2 at = a + dir * Mathf.Lerp(s0, s1, (nu / 2 + 0.5f) / nu);
                        if (SmallBldg3Patio) PtStack(tm, at, n, dir, F, Mathf.Min(pitch, 3.4f), st, (s1 - s0) / nu);   // (letter p: the glass door, its slab on the slope, never on a walk)
                        else if (hwMap.FootprintClear(at + n * 2.2f, 1f) && HouseStepOffRoad(at, n, dir, 1.6f, 1.6f)) LgWalkBalcony(tm, at, n, dir, F, pitch, st);
                    }
                    if (bay) LgStairBay(tm, mid, n, dir, y0, F, pitch, st, y1, tint, h);
                    if (k > 0) { Bucket.Tint = Sb2White; Vector2 p = a + dir * (k * wp); Sb2Board(tm, p - dir * 0.05f, p + dir * 0.05f, y0 + 0.4f, y1 - 0.1f, n, 0.10f, false, false); Bucket.Tint = tint; }
                }
            }
            finally { houseUnitInner = false; Bucket.Tint = tint; }
            return true;
        }

        static Color32 LgShade(Color32 t, float k) => new Color32((byte)Mathf.Min(255, Mathf.RoundToInt(t.r * k)), (byte)Mathf.Min(255, Mathf.RoundToInt(t.g * k)), (byte)Mathf.Min(255, Mathf.RoundToInt(t.b * k)), t.a);

        /// <summary>The open stair: a 4.8 m bay a metre out under a gable, open at each storey, with the landings, the flights and the flats'
        /// doors in its shade, a small canopy and the steps at its foot.</summary>
        static void LgStairBay(TileMeshes tm, Vector2 mid, Vector2 n, Vector2 dir, float y0, float F, float pitch, int st, float y1, Color32 tint, uint h)
        {
            const float ho = 1.45f;
            // its siding: the complex's second colour
            Vector3 k = SidingCols[FlatsPaints[(int)(((h >> 5) + 2u) % (uint)FlatsPaints.Length)]];
            var wall = new Color32(TintByte(k.x), TintByte(k.y), TintByte(k.z), 0);
            Vector2 o = n * LgStairOut, l = mid - dir * LgStairHalf, r = mid + dir * LgStairHalf, ol = mid - dir * ho, rh = mid + dir * ho;
            Vector3 N = new Vector3(n.x, 0f, n.y);
            Bucket.Tint = wall;
            HousePlain(tm, l, l + o, y0, y1, -dir, 1f, true); HousePlain(tm, r + o, r, y0, y1, dir, 1f, true);
            HousePlain(tm, l + o, ol + o, y0, y1, n, 1f, true); HousePlain(tm, rh + o, r + o, y0, y1, n, 1f, true);
            for (int j = 0; j < st; j++)
            {
                float f = F + j * pitch, head = f + Mathf.Min(2.25f, pitch - 0.3f), next = j == st - 1 ? y1 : f + pitch - 0.22f;
                Bucket.Tint = wall;
                if (next > head + 0.02f) HousePlain(tm, ol + o, rh + o, head, next, n, 1f, true);
                // in the shade: the back wall and its cheeks, the floor (a landing), a flat's door
                Bucket.Tint = LgShade(tint, 0.62f);
                HousePlain(tm, ol, rh, f, head, n, 1f, true);
                Bucket.Tint = LgShade(wall, 0.70f);
                HousePlain(tm, ol + o, ol, f, head, dir, 1f, true); HousePlain(tm, rh, rh + o, f, head, -dir, 1f, true);
                Bucket.Tint = new Color32(120, 118, 114, 0);
                Sb2Trim(tm, L(ol, f, tm), L(rh, f, tm), L(rh + o, f, tm), L(ol + o, f, tm), Vector3.up);
                Bucket.Tint = new Color32(90, 89, 87, 0);
                Sb2Trim(tm, L(ol, head, tm), L(rh, head, tm), L(rh + o, head, tm), L(ol + o, head, tm), Vector3.down);
                Sb2Door(tm, mid + dir * (((j & 1) == 0 ? -1f : 1f) * 0.78f), n, dir, f + 0.01f, HouseDoorTint(flatNow.flatsAt));
                if (j > 0)
                {
                    Bucket.Tint = Sb2White;
                    Sb2Board(tm, ol + o * 0.94f, rh + o * 0.94f, f - 0.20f, f + 0.02f, n, 0.07f, false, true);
                    if (Sb4Has(CityPropKit.PorchRail)) { CityPropKit.Piece(tm.props, CityPropKit.PorchRail, L(mid + o * 0.94f, f, tm), n, 2f * ho, 0, true); Sb4Rails++; }
                    else Sb2Board(tm, ol + o * 0.94f, rh + o * 0.94f, f + 0.92f, f + 1.0f, n, 0.05f, true, false);
                }
                if (j < st - 1)
                {
                    // the flight up to the next landing: its stringer across the opening, its treads
                    float d0 = (j & 1) == 0 ? -1f : 1f, up = Mathf.Min(pitch - 0.05f, head - f);
                    Vector2 q0 = mid + dir * (ho * 0.80f * -d0) + n * 0.55f, q1 = mid + dir * (ho * 0.95f * d0) + n * 0.55f, cut = (q1 - q0) * 0.12f;
                    Bucket.Tint = new Color32(112, 110, 106, 0);
                    Sb2Trim(tm, L(q0, f, tm), L(q0 + cut, f, tm), L(q1, f + up, tm), L(q1 - cut, f + up, tm), N);
                    Sb2Trim(tm, L(q0, f + 0.02f, tm), L(q0 - n * 0.5f, f + 0.02f, tm), L(q1 - n * 0.5f - cut, f + up, tm), L(q1 - cut, f + up, tm), Vector3.up);
                }
            }
            // white boards round the openings' edges
            Bucket.Tint = Sb2White;
            Sb2Board(tm, ol + o - dir * 0.12f, ol + o, F, y1 - 0.05f, n, 0.03f, false, false); Sb2Board(tm, rh + o, rh + o + dir * 0.12f, F, y1 - 0.05f, n, 0.03f, false, false);
            // the entrance's canopy
            float cy = F + Mathf.Min(2.30f, pitch - 0.25f);
            Sb2Board(tm, ol + o - dir * 0.25f, rh + o + dir * 0.25f, cy, cy + 0.16f, n, 0.85f, true, true);
            Bucket.Tint = wall;
            HouseCrossGable(tm, l + o, r + o, n, y1);
            HouseStoop(tm, mid + o, n, dir, F - 0.01f, y0);
            var hd = L(mid + o + n * 0.45f, cy - 0.04f, tm);
            tm.lamps.Add(new Lamp { foot = new Vector3(hd.x, F, hd.z), head = hd, height = cy - 0.04f - F, kind = LampDeck, breakaway = true });
            Bucket.Tint = tint; LgStairBays++;
        }

        /// <summary>A stack of balconies on the wall: a slab on the ground, a deck on each floor over it, two posts through them, rails, a door.</summary>
        static void LgWalkBalcony(TileMeshes tm, Vector2 m, Vector2 n, Vector2 dir, float F, float pitch, int st)
        {
            const float hw = 1.45f, D = 1.45f;
            var keep = Bucket.Tint; var white = Sb2White;
            Vector2 q = m + n * D; float g = Mathf.Min(LatticeY(hwMap, q.x, q.y), F);
            for (int j = 0; j < st; j++)
            {
                float f = F + j * pitch;
                Sb2Door(tm, m, n, dir, f + 0.02f, white);
                if (j == 0) { Bucket.Tint = new Color32(134, 131, 124, 0); Sb2Board(tm, m - dir * hw, m + dir * hw, g - 0.25f, f, n, D, true, false); continue; }
                Bucket.Tint = white;
                Sb2Board(tm, m - dir * hw, m + dir * hw, f - 0.24f, f, n, D, true, true);
                if (Sb4Has(CityPropKit.PorchRail))
                {
                    CityPropKit.Piece(tm.props, CityPropKit.PorchRail, L(m + n * (D - 0.07f), f, tm), n, 2f * hw - 0.2f, 0, true);
                    for (int s = -1; s <= 1; s += 2) CityPropKit.Piece(tm.props, CityPropKit.PorchRail, L(m + dir * (s * (hw - 0.06f)) + n * (D * 0.5f - 0.05f), f, tm), dir * s, D - 0.2f, 0, true);
                    Sb4Rails += 3;
                }
                else Sb2Board(tm, m - dir * hw + n * (D - 0.09f), m + dir * hw + n * (D - 0.09f), f + 0.90f, f + 0.98f, n, 0.07f, true, false);
                LgBalconies++;
            }
            Bucket.Tint = white;
            float pt = F + (st - 1) * pitch + 0.98f;
            for (int s = -1; s <= 1; s += 2) { Vector2 p = m + dir * (s * (hw - 0.07f)) + n * (D - 0.14f); Sb2Board(tm, p - dir * 0.07f, p + dir * 0.07f, g - 0.2f, pt, n, 0.14f, true, false); }
            Bucket.Tint = keep;
        }
    }
}
