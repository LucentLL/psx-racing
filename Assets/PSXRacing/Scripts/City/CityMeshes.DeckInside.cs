using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  THE DRIVABLE DECKS' INSIDE (decks2-1224, 2026-12-24; PSX_CITY_DECKKIT=1)
    //
    //  CityMeshes.Decks.cs lays a listed deck's floors, ramps, walls and
    //  columns; not one of them moves. With the kit on:
    //   * every face inside - floors, soffits, the parapets' backs, the spine,
    //     the columns - goes into the slot DeckFloor instead of the bridges'
    //     concrete: the same place in the roads' mesh, so the same collider,
    //     drawn by PSX/DeckRoom with the owner's garage surfaces, the worn
    //     yellow band round a column's foot, the day through the openings and
    //     the tubes' light worked out storey by storey (the flat lamp field
    //     lays every storey's lamps on one another);
    //   * a tube a bay over the aisle where that shader lights from, in place
    //     of three pale panels; beams under the slabs at the column lines;
    //   * a stair core in the turning bay's free corner, with a door, a red
    //     EXIT sign and a hose cabinet on every storey, never within
    //     StairClearM of the lap;
    //   * wheel stops at the stalls' heads, drain risers at the spine, the
    //     clearance bar of a concrete deck.
    //  The pieces are placements of the street-prop kit (kinds DeckLight on):
    //  without the kit staged in the player none is drawn.
    // ======================================================================
    public static partial class CityMeshes
    {
        const byte DkFloor = 4, DkCeil = 5, DkColumn = 6, DkWall = 7, DkTube = 8, DkMetal = 9, DkHazard = 10, DkSign = 11, DkSlab = 12;
        const float StairClearM = 3.4f;

        /// <summary>The kit's pieces go into the tiles whether the kit is staged in this project or not (tools/deck-kit.ps1 may run after the bake: a
        /// placement without its model is not drawn). "0": the tubes as plain boxes of the tile, no other piece.</summary>
        static readonly bool DkPieces = DfEnv("PSX_CITY_DECKPIECES", true);
        /// <summary>The slot DeckFloor's bucket while a drivable deck is drawn with the kit, else null.</summary>
        static Bucket dkBk;
        /// <summary>The run being laid: 0 the low turning bay, 1 bay A, 2 bay B, 3 the high turning bay; and its storey.</summary>
        static int dkRun, dkK;
        static CityDecks.Deck dkD;

        static void DkBegin(CityDecks.Deck d, TileMeshes tm)
        {
            dkBk = DeckKitOn ? buckets[(int)Slot.DeckFloor] : null; dkD = d;
            if (dkBk == null) return;
            gfTm = tm; dfHash = FacadeHash(d.c + new Vector2(-4.4f, 9.1f));
        }
        static void DkAt(int run, int k) { dkRun = run; dkK = k; }
        static float DkBase(int run, float x) => run == 0 ? 0f : run == 1 ? CityDecks.BayA(dkD, 0, x) : run == 2 ? CityDecks.BayB(dkD, 0, x) : CityDecks.TurnHi(0);

        /// <summary>The quads of the deck's inside added since <paramref name="v0"/>: their place in the plan and which storey they belong to.</summary>
        static void DkStamp(int v0, byte kind, float lo = float.NegativeInfinity, float hi = float.PositiveInfinity)
        {
            var bk = dkBk; var d = dkD;
            while (bk.fac.Count < bk.v.Count) bk.fac.Add(default);
            while (bk.col.Count < bk.v.Count) bk.col.Add(default);
            for (int i = v0; i < bk.v.Count; i++) DkStampOne(i, kind, lo, hi);
        }
        static void DkStampOne(int i, byte kind, float lo, float hi)
        {
            var bk = dkBk; var d = dkD;
            // (the open floor is the last storey: a bay's and the high turn's stand one lower than the low turn's)
            int levels = dkRun == 0 ? d.levels : d.levels - 1;
            var p = bk.v[i];
            var rel = new Vector2(p.x + gfTm.origin.x, p.z + gfTm.origin.z) - d.c;
            float x = Vector2.Dot(rel, d.U), z = Vector2.Dot(rel, d.V);
            float st = kind == DkFloor || kind == DkSlab ? dkK + 0.004f : (p.y - d.y0 - DkBase(dkRun, x)) / CityDecks.FloorM;
            bk.uv[i] = new Vector2(x, z);
            bk.fac[i] = new Vector4(Mathf.Clamp(st, lo, hi), d.hu, d.hv, Mathf.Atan2(d.U.y, d.U.x));
            bk.col[i] = new Color32((byte)Mathf.RoundToInt((CityDecks.FloorM - 2.5f) / 1.5f * 255f), (byte)levels, (byte)(dfHash >> 9 & 255u), kind);
        }

        /// <summary>The faces the road slab's pass hung under the decks' floors after they were laid (CityMeshes.RoadSlab.cs), told where they are.</summary>
        static void DkFinish(TileMeshes tm)
        {
            var bk = buckets[(int)Slot.DeckFloor];
            if (bk.v.Count == 0) return;
            gfTm = tm; dkBk = bk;
            while (bk.fac.Count < bk.v.Count) bk.fac.Add(default);
            while (bk.col.Count < bk.v.Count) bk.col.Add(default);
            CityDecks.Deck last = null;
            for (int i = 0; i < bk.v.Count; i++)
            {
                if (bk.fac[i].y > 0f) continue;
                var p = new Vector2(bk.v[i].x + tm.origin.x, bk.v[i].z + tm.origin.z);
                bool In(CityDecks.Deck d) { var r = p - d.c; return Mathf.Abs(Vector2.Dot(r, d.U)) < d.hu + 1f && Mathf.Abs(Vector2.Dot(r, d.V)) < d.hv + 1f; }
                if (last == null || !In(last)) { last = null; foreach (var d in CityDecks.All) if (d.ok && In(d)) { last = d; break; } }
                if (last == null) continue;
                dkD = last; dfHash = FacadeHash(last.c + new Vector2(-4.4f, 9.1f));
                float x = Vector2.Dot(p - last.c, last.U), z = Vector2.Dot(p - last.c, last.V);
                int run = x < last.x0 ? 0 : x > last.x1 ? 3 : z < 0f ? 1 : 2;
                DkAt(run, 0); DkAt(run, Mathf.Clamp(Mathf.FloorToInt((bk.v[i].y - last.y0 - DkBase(run, x)) / CityDecks.FloorM + 0.25f), 0, last.levels - 1));
                DkStampOne(i, DkFloor, float.NegativeInfinity, float.PositiveInfinity);
            }
            dkBk = null;
        }

        static void DkBox(TileMeshes tm, float xa, float xb, float za, float zb, float y0a, float y1a, float y0b, float y1b, byte kind, int faces, float lo = float.NegativeInfinity, float hi = float.PositiveInfinity)
        {
            // faces 1 -z, 2 +z, 4 -x, 8 +x, 16 top, 32 underside; heights at xa and at xb (a sloped bay)
            var d = dkD; int v0 = dkBk.v.Count; var z = Vector2.zero;
            Vector3 N(float lx, float lz) { var w = DirW(d, lx, lz); return new Vector3(w.x, 0f, w.y); }
            if ((faces & 1) != 0) dkBk.Face(DP(d, xa, y0a, za, tm), DP(d, xb, y0b, za, tm), DP(d, xb, y1b, za, tm), DP(d, xa, y1a, za, tm), N(0f, -1f), z, z, z, z);
            if ((faces & 2) != 0) dkBk.Face(DP(d, xa, y0a, zb, tm), DP(d, xb, y0b, zb, tm), DP(d, xb, y1b, zb, tm), DP(d, xa, y1a, zb, tm), N(0f, 1f), z, z, z, z);
            if ((faces & 4) != 0) dkBk.Face(DP(d, xa, y0a, za, tm), DP(d, xa, y0a, zb, tm), DP(d, xa, y1a, zb, tm), DP(d, xa, y1a, za, tm), N(-1f, 0f), z, z, z, z);
            if ((faces & 8) != 0) dkBk.Face(DP(d, xb, y0b, za, tm), DP(d, xb, y0b, zb, tm), DP(d, xb, y1b, zb, tm), DP(d, xb, y1b, za, tm), N(1f, 0f), z, z, z, z);
            if ((faces & 16) != 0) dkBk.Up(DP(d, xa, y1a, za, tm), DP(d, xb, y1b, za, tm), DP(d, xb, y1b, zb, tm), DP(d, xa, y1a, zb, tm), z, z, z, z);
            if ((faces & 32) != 0) dkBk.Down(DP(d, xa, y0a, za, tm), DP(d, xb, y0b, za, tm), DP(d, xb, y0b, zb, tm), DP(d, xa, y0a, zb, tm), z, z, z, z);
            DkStamp(v0, kind, lo, hi);
        }

        /// <summary>A light over the aisle at (x, z) under the ceiling at local height <paramref name="ceil"/>: the pack's fixture, else a housing and two tubes.</summary>
        static void DkLight(TileMeshes tm, float x, float z, float ceil, float slope, int storey)
        {
            var d = dkD;
            // (the shader's own draw of which tubes are dead: DrTubeOn)
            float bay = 2f * d.hu / Mathf.Max(1f, Mathf.Floor(2f * d.hu / DrBayM + 0.5f)), nm = Mathf.Max(1f, Mathf.Floor(2f * d.hv / DrModuleM + 0.5f)), mod = 2f * d.hv / nm;
            float b = Mathf.Floor((x + d.hu) / bay), m = Mathf.Clamp(Mathf.Floor((z + d.hv) / mod), 0f, nm - 1f), seed = (dfHash >> 9 & 255u) / 255f;
            float h = DrHash(b * 1.7f + m * 31f, storey * 13f + seed * 911f);
            const float L = 0.61f, W = 0.09f, D = 0.10f;
            byte kind = h < 0.09f ? CityPropKit.DeckLightDead : CityPropKit.DeckLight;
            if (DkPieces) { DkPiece(tm, kind, x, ceil, z, d.V, new Vector3(0f, -1f, 0f), CityDecks.FloorM - CityDecks.SlabM - 0.08f, 0.5f); return; }
            bool nc = Bucket.NoCollide; Bucket.NoCollide = true;
            float ya = ceil - slope * L, yb = ceil + slope * L;
            DkBox(tm, x - L, x + L, z - W, z + W, ya - D, ya, yb - D, yb, DkMetal, 1 | 2 | 4 | 8 | 32);
            foreach (float s in new[] { -0.045f, 0.045f }) DkBox(tm, x - L + 0.03f, x + L - 0.03f, z + s - 0.019f, z + s + 0.019f, ya - D - 0.045f, ya - D - 0.004f, yb - D - 0.045f, yb - D - 0.004f, DkTube, 1 | 2 | 4 | 8 | 32);
            Bucket.NoCollide = nc;
        }

        /// <summary>The tubes over the aisles and the turning bays, where PSX/DeckRoom lights from; each is a lamp of the tile too (the cars
        /// take their light from the field, at the deck's low gain).</summary>
        static void DkLights(CityDecks.Deck d, TileMeshes tm, int top, List<Lamp> lamps)
        {
            float bay = 2f * d.hu / Mathf.Max(1f, Mathf.Floor(2f * d.hu / DrBayM + 0.5f)), nm = Mathf.Max(1f, Mathf.Floor(2f * d.hv / DrModuleM + 0.5f)), mod = 2f * d.hv / nm;
            for (int k = 0; k < top; k++)
                for (int m = 0; m < nm; m++)
                    for (float x = -d.hu + bay * 0.5f; x < d.hu - 1f; x += bay)
                    {
                        float z = -d.hv + (m + 0.5f) * mod; int run = x < d.x0 ? 0 : x > d.x1 ? 3 : z < 0f ? 1 : 2;
                        if (run != 0 && k >= top - 1) continue;
                        DkAt(run, k);
                        // (one that would hang where a bay meets its turn, over the bend of the floor, belongs to neither)
                        float f = run == 0 ? CityDecks.TurnLo(k) : run == 3 ? CityDecks.TurnHi(k) : run == 1 ? CityDecks.BayA(d, k, x) : CityDecks.BayB(d, k, x);
                        float slope = run == 0 || run == 3 ? 0f : (run == 1 ? CityDecks.BayA(d, k, x + 0.5f) - CityDecks.BayA(d, k, x - 0.5f) : CityDecks.BayB(d, k, x + 0.5f) - CityDecks.BayB(d, k, x - 0.5f));
                        float c = f + CityDecks.FloorM - CityDecks.SlabM;
                        DkLight(tm, x, z, c, slope, k);
                        lamps.Add(new Lamp { foot = DP(d, x, f, z, tm), head = DP(d, x, c - 0.2f, z, tm), height = c - 0.2f - f, kind = LampDeck, breakaway = true });
                    }
        }

        /// <summary>PSXDeckRoom.cginc's DrHash.</summary>
        static float DrHash(float x, float y)
        {
            float a = Fr(x * 0.1031f), b = Fr(y * 0.1031f), c = a;
            float t = a * (b + 33.33f) + b * (c + 33.33f) + c * (a + 33.33f);
            a += t; b += t; c += t;
            return Fr((a + b) * c);
        }
        static float Fr(float v) => v - Mathf.Floor(v);

        /// <summary>A piece of the kit at (x, y, z) of the deck, with the light that reaches its face <paramref name="n"/> (deck frame) there:
        /// PSXDeckRoom.cginc's DrTubeLight and DrOpen for the storey dkRun and dkK say, <paramref name="over"/> metres over its floor. It rides in
        /// the placement's tint (CityPropKit.BldgMatrix hands it to PSX/DeckPiece). place: 0, or 0.5 a tube's own housing; the open top is seen here.</summary>
        static void DkPiece(TileMeshes tm, byte kind, float x, float y, float z, Vector2 front, Vector3 n, float over, float place = 0f)
        {
            var d = dkD;
            float bay = 2f * d.hu / Mathf.Max(1f, Mathf.Floor(2f * d.hu / DrBayM + 0.5f)), nm = Mathf.Max(1f, Mathf.Floor(2f * d.hv / DrModuleM + 0.5f)), mod = 2f * d.hv / nm, seed = (dfHash >> 9 & 255u) / 255f;
            float m = Mathf.Clamp(Mathf.Floor((z + d.hv) / mod), 0f, nm - 1f), zc = -d.hv + (m + 0.5f) * mod, b0 = Mathf.Floor((x + d.hu) / bay - 0.5f), yt = CityDecks.FloorM - 0.28f - 0.45f, e = 0f;
            for (int i = -1; i < 3; i++)
            {
                float b = b0 + i, h = DrHash(b * 1.7f + m * 31f, dkK * 13f + seed * 911f), on = h < 0.09f ? 0f : h < 0.16f ? 0.35f : 1f;
                var v = new Vector3(-d.hu + (b + 0.5f) * bay - x, yt - over, zc - z); float r2 = v.sqrMagnitude + 0.35f;
                e += on * (Mathf.Max(Vector3.Dot(v, n) / Mathf.Sqrt(r2), 0f) * 0.92f + 0.10f) / (1f + r2 * 0.16f);
            }
            e = e * 0.95f + 0.120f;
            if (place == 0f && n.y < 0.5f) e /= 0.72f;      // (the shader's share for an upright face)
            float W(float s) { s = Mathf.Max(s, 0f) / 3.4f; return 1f / (1f + s * s); }
            float open = Mathf.Min(0.30f * (W(d.hu - x) + W(d.hu + x)) + 0.42f * (W(d.hv - z) + W(d.hv + z)), 0.62f) + 0.012f;
            if (dkK >= d.levels - (dkRun == 0 ? 1 : 2)) place = 1f;
            byte B(float v) => (byte)Mathf.RoundToInt(Mathf.Clamp01(v) * 255f);
            CityPropKit.Piece(tm.props, kind, DP(d, x, y, z, tm), front, 0f, 0, true, new Color32(B(e / 1.5f), B(open / 0.65f), B(place), 255));
        }

        /// <summary>What the kit adds to a drivable deck, after its floors, walls and columns stand.</summary>
        static void DkDress(CityMap map, CityDecks.Deck d, TileMeshes tm)
        {
            int top = d.levels - 1;
            float hu = d.hu, hv = d.hv, W = CityDecks.WallM, S = CityDecks.SpineM * 0.5f, H = CityDecks.FloorM, slab = CityDecks.SlabM, x0 = d.x0, x1 = d.x1;
            bool nc = Bucket.NoCollide;
            // ---- beams under the slabs, a third of a metre deep, on the column lines
            Bucket.NoCollide = true;
            for (int k = 0; k < top - 1; k++)
                for (int s = -1; s <= 1; s += 2)
                    for (float x = -hu + 0.8f; x <= hu - 0.8f; x += CityDecks.ColumnPitchM)
                    {
                        if (x < x0 + 0.4f || x > x1 - 0.4f) continue;
                        DkAt(s < 0 ? 1 : 2, k);
                        float c = (s < 0 ? CityDecks.BayA(d, k, x) : CityDecks.BayB(d, k, x)) + H - slab;
                        float za = s < 0 ? -(hv - W) : S, zb = s < 0 ? -S : hv - W;
                        DkBox(tm, x - 0.2f, x + 0.2f, za, zb, c - 0.33f, c + 0.02f, c - 0.33f, c + 0.02f, DkCeil, 4 | 8 | 32, k + 0.01f, k + 0.99f);
                    }
            Bucket.NoCollide = nc;
            // ---- wheel stops at the stalls' heads
            if (DkPieces)
                for (int k = 0; k < top; k++)
                    for (int s = -1; s <= 1; s += 2)
                        for (float x = StallStart(-hu + 0.8f, x0 + 1.5f) + StallW * 0.5f; x <= x1 - 1.5f; x += StallW)
                        {
                            float y = s < 0 ? CityDecks.BayA(d, k, x) : CityDecks.BayB(d, k, x);
                            foreach (float z in new[] { s * (hv - W - 0.78f), s * (S + 0.78f) })
                            {
                                uint h = Sb4Hash(d.W(x, z) + new Vector2(k * 7.1f, 0f), 977u);
                                if ((h & 15u) == 0u) continue;        // (one in sixteen is gone)
                                DkAt(s < 0 ? 1 : 2, k); DkPiece(tm, CityPropKit.DeckStop, x, y - 0.004f, z, d.V * (z < 0f ? 1f : -1f), Vector3.up, 0.1f);
                            }
                        }
            // ---- a drain riser at every second pilaster of the spine
            if (DkPieces)
                for (int k = 0; k < top - 1; k++)
                    for (int s = -1; s <= 1; s += 2)
                    {
                        int n = 0;
                        for (float x = -hu + 0.8f; x <= hu - 0.8f; x += CityDecks.ColumnPitchM)
                        {
                            if (x < x0 + 0.5f || x > x1 - 0.5f || (n++ & 1) != 0) continue;
                            float f = s < 0 ? CityDecks.BayA(d, k, x) : CityDecks.BayB(d, k, x), xr = x + CityDecks.ColumnM * 0.5f + 0.12f;
                            DkAt(s < 0 ? 1 : 2, k); DkPiece(tm, CityPropKit.DeckRiser, xr, f - 0.02f, s * (S + 0.10f), d.V * s, new Vector3(0f, 0f, s), 1.4f);
                        }
                    }
            DkStair(d, tm, top);
            if (deckBrick == null) DkBar(d, tm);
        }

        /// <summary>The stair core: a concrete box in the low turning bay's corner away from the opening, a door on every storey.</summary>
        static void DkStair(CityDecks.Deck d, TileMeshes tm, int top)
        {
            const float A = 3.0f, B = 5.4f;                     // along x, along z
            float sz = d.entrySide == 1 ? -1f : d.entryAt > 0f ? -1f : 1f, W = CityDecks.WallM, H = CityDecks.FloorM, slab = CityDecks.SlabM;
            float xa = -d.hu + W, xb = xa + A, zo = sz * (d.hv - W), zi = zo - sz * B, za = Mathf.Min(zo, zi), zb = Mathf.Max(zo, zi);
            if (d.lap == null) return;
            foreach (var p in d.lap)
            {
                var r = new Vector2(p.x, p.z) - d.c; float x = Vector2.Dot(r, d.U), z = Vector2.Dot(r, d.V);
                float dx = Mathf.Max(xa - x, x - xb, 0f), dz = Mathf.Max(za - z, z - zb, 0f);
                if (dx * dx + dz * dz < StairClearM * StairClearM) { d.stairWhy = "no room for a stair core clear of the lap"; return; }
            }
            // (never on the entry ramp's fan)
            for (float z = za; z <= zb; z += 0.9f) for (float x = xa; x <= xb; x += 0.75f) if (CityDecks.Depth(d, x, z) < d.lin * 0.55f) { d.stairWhy = "the entry ramp reaches the corner"; return; }
            d.stair = true;
            for (int k = 0; k <= top; k++)
            {
                DkAt(0, k);
                float f = CityDecks.TurnLo(k), c = k == top ? f + 3.0f : f + H - slab, foot = k == 0 ? Mathf.Min(CityDecks.GroundBayLocal(d, xb, zi), CityDecks.GroundBayLocal(d, xb, zo)) - 0.4f : f - 0.02f;
                int faces = 8 | (sz < 0f ? 2 : 1) | (k == top ? (4 | (sz < 0f ? 1 : 2) | 16) : 0);
                // on the top storey the two outer walls stand on the parapet's line, inside it
                DkBox(tm, xa + (k == top ? 0.02f : 0f), xb, za + (k == top && sz < 0f ? 0.02f : 0f), zb - (k == top && sz > 0f ? 0.02f : 0f), foot, c, foot, c, DkWall, faces, k + 0.01f, k + 0.99f);
                // its door in the wall towards the aisle, the sign over it, the cabinet beside it
                float zd = zi + sz * 1.6f, fy = k == 0 ? CityDecks.GroundBayLocal(d, xb + 0.3f, zd) : f;
                if (DkPieces) DkPiece(tm, CityPropKit.DeckDoor, xb + 0.01f, fy, zd, d.U, Vector3.right, 1.1f);
                else { bool nc = Bucket.NoCollide; Bucket.NoCollide = true; DkBox(tm, xb, xb + 0.02f, zd - 0.48f, zd + 0.48f, fy + 0.02f, fy + 2.12f, fy + 0.02f, fy + 2.12f, DkMetal, 8, k + 0.01f, k + 0.99f); Bucket.NoCollide = nc; }
                if (DkPieces) DkPiece(tm, CityPropKit.DeckExit, xb + 0.01f, fy + 2.24f, zd, d.U, Vector3.right, 2.3f);
                if (DkPieces) DkPiece(tm, CityPropKit.DeckCabinet, xb + 0.01f, fy + 0.95f, zd + sz * 1.45f, d.U, Vector3.right, 1.3f);
            }
        }

        /// <summary>A concrete deck's clearance bar: yellow and black, half the wall's depth in, over both lanes; the brick decks have theirs.</summary>
        static void DkBar(CityDecks.Deck d, TileMeshes tm)
        {
            float half = CityDecks.OpeningM * 0.5f - 0.3f, y = CityDecks.GroundBayLocal(d, d.EntryP.x - d.EntryN.x * 0.2f, d.EntryP.y - d.EntryN.y * 0.2f) + ClearM;
            y = Mathf.Min(y, CityDecks.FloorM - CityDecks.SlabM - 0.2f);
            bool nc = Bucket.NoCollide; Bucket.NoCollide = true; DkAt(0, 0);
            if (d.entrySide == 0) DkBox(tm, -d.hu + 0.11f, -d.hu + 0.23f, d.entryAt - half, d.entryAt + half, y, y + 0.15f, y, y + 0.15f, DkHazard, 63, 0.01f, 0.99f);
            else DkBox(tm, d.entryAt - half, d.entryAt + half, d.hv - 0.23f, d.hv - 0.11f, y, y + 0.15f, y, y + 0.15f, DkHazard, 63, 0.01f, 0.99f);
            Bucket.NoCollide = nc;
        }
    }
}
