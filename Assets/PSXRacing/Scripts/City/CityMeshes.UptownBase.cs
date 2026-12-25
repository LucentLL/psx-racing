using UnityEngine;

namespace PSXRacing.City
{
    public static partial class CityMeshes
    {
        // UPTOWN'S BLANK GROUND FLOORS (uptown-1224). GfBlank's plain stone street walls (side streets, halls, service sides) were one
        // flat sheet a block long, and at night a black one. Here they have a plinth, piers about every six metres and a wall lamp on
        // every other pier; between the piers high windows, louvres or stone panels, a service door here and there. A hall, a civic
        // building or a place seen in a photograph keeps its closed wall: panels and louvres only. A church keeps the plain stone.
        const float UbBayM = 5.8f, UbPierM = 0.84f, UbPlinthM = 0.80f;
        /// <summary>The pane drawn is a shop's (GfShops): it goes dark when the shop shuts.</summary>
        static bool gfShopPane;
        /// <summary>Runs of blank wall drawn this way, and their wall lamps (the checks print it).</summary>
        public static int UptownBases, UptownBaseLamps;

        /// <summary>One run of a blank street wall between docks, s0..s1; false: not Uptown (or too short), the plain stone draws.</summary>
        static bool UptownBase(float s0, float s1, float y0, Vector3 stone, uint h)
        {
            if (Bucket.UptownWall == 0 || s1 - s0 < 3.4f || gfKind == GfWorship) return false;
            int nb = Mathf.Max(1, Mathf.RoundToInt((s1 - s0) / UbBayM));
            float bw = (s1 - s0) / nb, yt = gfSplit - 0.55f, pw = Mathf.Min(UbPierM, bw * 0.22f);
            if (yt - gfFloor < 2.2f) return false;
            bool closed = gfPlace >= 0 || gfKind == GfCivic || ((h >> 20) & 3u) == 0u;
            bool low = ((h >> 22) & 1u) == 0u;                  // the windows' sill at the hip or over the head, one choice a wall
            uint salt = h ^ 0x5F356495u;
            bool nc = Bucket.NoCollide;
            int glass = facLook <= LookTeal ? facLook : LookBlue;
            UptownBases++;
            for (int b = 0; b < nb; b++)
            {
                float b0 = s0 + b * bw, b1 = b0 + bw, p0 = b0 + pw * 0.5f, p1 = b1 - pw * 0.5f, m = (b0 + b1) * 0.5f;
                float gy = GfFloorAt(m, 0.3f), yp = Mathf.Min(gy + UbPlinthM, yt - 1f);
                uint hb = salt ^ (uint)(b + 1) * 0x9E3779B1u; hb ^= hb >> 15; hb *= 0x85EBCA6Bu; hb ^= hb >> 13;
                int pick = (int)(hb % 100u);
                float ys = Mathf.Max(yp + 0.1f, Mathf.Min(gy + (low ? 1.05f : 2.35f), yt - 1.3f));
                bool window = !closed && pick < 72, louvre = !window && pick % 3 == 0;
                if (window)
                {
                    const float r = 0.28f;
                    GfStone(stone);
                    GfFront(b0, b1, 0f, y0, ys);
                    GfFront(b0, b1, 0f, yt, gfSplit);
                    GfFront(b0, p0, 0f, ys, yt);
                    GfFront(p1, b1, 0f, ys, yt);
                    GfSide(p0, 0f, -r, ys, yt, 1);
                    GfSide(p1, 0f, -r, ys, yt, -1);
                    GfFlat(p0, p1, 0f, -r, ys, true);
                    GfGlass(p0, p1, -r, ys, yt, glass, new Vector3(1.20f, 1.28f, 1.36f), 1f, 1.5f);
                    Bucket.NoCollide = true;
                    GfFlat(p0, p1, 0f, -r, yt, false);
                    GfStone(stone * 1.10f);
                    GfBox(p0, p1, 0f, 0.09f, ys - 0.14f, ys, 1 | 16 | 32);        // the sill
                }
                else
                {
                    GfStone(stone);
                    GfFront(b0, b1, 0f, y0, gfSplit);
                    Bucket.NoCollide = true;
                    bool door = !louvre && bw > 4f && pick % 5 == 1;
                    float q0 = p0 + 0.30f, q1 = p1 - 0.30f, qy = louvre ? Mathf.Max(ys, yp + 0.25f) : yp + 0.30f;
                    if (louvre)
                    {
                        gfDarkUv = true; GfDark(DarkBlack);
                        GfFront(q0, q1, 0.04f, qy, yt - 0.10f);
                        GfDark(DarkGrey);
                        int slats = Mathf.Clamp(Mathf.FloorToInt((yt - 0.10f - qy) / 0.30f), 2, 12);
                        float pitch = (yt - 0.10f - qy) / slats;
                        for (int k = 0; k < slats; k++) GfBox(q0, q1, 0.04f, 0.13f, qy + (k + 0.30f) * pitch, qy + (k + 0.62f) * pitch, 1 | 32);
                        gfDarkUv = false;
                    }
                    else if (!door)
                    {
                        GfStone(stone * 1.13f);
                        GfBox(q0, q1, 0f, 0.07f, qy, yt - 0.10f, 1 | 4 | 8 | 16);
                    }
                    else
                    {
                        // a service door in a stone frame
                        GfStone(stone * 1.13f);
                        GfBox(m - 0.95f, m + 0.95f, 0f, 0.17f, y0, gy + 2.55f, 1 | 4 | 8 | 16);
                        gfDarkUv = true; GfDark(DarkDoor);
                        GfFront(m - 0.62f, m + 0.62f, 0.20f, gy, gy + 2.20f);
                        gfDarkUv = false;
                    }
                }
                // the plinth, and the pier at the bay's start (the last bay: at its end too)
                Bucket.NoCollide = true;
                GfStone(stone * 0.66f);
                GfBox(b0, b1, 0f, 0.15f, y0, yp, 1 | 16 | (b == 0 ? 4 : 0) | (b == nb - 1 ? 8 : 0));
                for (int e = 0; e <= (b == nb - 1 ? 1 : 0); e++)
                {
                    int k = b + e;
                    float c = Mathf.Clamp(s0 + k * bw, s0 + pw * 0.5f, s1 - pw * 0.5f);
                    GfStone(stone * 1.05f);
                    GfBox(c - pw * 0.5f, c + pw * 0.5f, 0f, 0.23f, y0, gfSplit - 0.30f, 1 | 4 | 8 | 16);
                    if (((k + (int)(h >> 14 & 1u)) & 1) == 0) UbLamp(c, gy, Mathf.Min(gy + 3.0f, yt - 0.35f));
                }
                Bucket.NoCollide = nc;
            }
            return true;
        }

        /// <summary>A bronze wall lamp on a pier: a warm lens over and under it, its light the lamp field's.</summary>
        static void UbLamp(float s, float ground, float y)
        {
            if (y - ground < 2.2f) return;
            const float o = 0.23f;
            gfDarkUv = true; GfDark(DarkBronze);
            GfBox(s - 0.12f, s + 0.12f, o, o + 0.17f, y - 0.16f, y + 0.16f, 1 | 4 | 8 | 16 | 32);
            gfDarkUv = false;
            GfStone(new Vector3(1.35f, 1.25f, 1.00f));
            GfBox(s - 0.09f, s + 0.09f, o, o + 0.13f, y + 0.16f, y + 0.27f, 1 | 4 | 8 | 16);
            GfBox(s - 0.09f, s + 0.09f, o, o + 0.13f, y - 0.27f, y - 0.16f, 1 | 4 | 8 | 32);
            var at = GP(s, o + 0.45f, y);
            gfTm.lamps.Add(new Lamp { foot = new Vector3(at.x, ground, at.z), head = at, height = y - ground, kind = LampWall, breakaway = true });
            UptownBaseLamps++;
        }
    }
}
