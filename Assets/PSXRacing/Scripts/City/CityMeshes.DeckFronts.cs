using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  EVERY PARKING DECK OF THE CITY (decks2-1224, 2026-12-24; PSX_CITY_DECKKIT=1)
    //
    //  The owner: "the underground parking deck assets can be used for the
    //  above ground parking decks in the game too". The ground floors' table
    //  (CityGroundFloors.Data.cs) knows the decks within 1.9 km of the Square,
    //  and GfBegin dresses only what stands inside the freeway loop: there a
    //  deck was columns and parapets before flat dark grey, and everywhere
    //  else - 254 of 296 - a brick block or a row of shops.
    //  CityDeckFronts.Data.cs lists them all, each looked at on the overhead
    //  photo first (tools/city/deck_photo.tsv).
    //
    //  WHAT STANDS HERE NOW. The parapets, columns and spandrels are real
    //  geometry at the wall, as before. The quad behind an opening is in the
    //  slot DeckRoom: PSX/DeckRoom traces what the eye sees inside, in the
    //  deck's own plan (PSXDeckRoom.cginc), so two walls look into one room.
    //  The top is an open parking floor with its stalls (the same shader),
    //  a parapet, poles, a stair tower and a few of the lots' parked cars.
    //
    //  OFF: no footprint is touched and nothing is drawn into the slot.
    // ======================================================================
    public static partial class CityMeshes
    {
        /// <summary>PSX_CITY_DECKKIT: "1" on, "0" off, unset <see cref="DeckKitDefault"/>. The bake and the player must agree
        /// (CityTileCache.Settings), so the build that ships it turns the default on.</summary>
        const bool DeckKitDefault = true;
        static bool DfEnv(string k, bool def) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? def : v == "1"; }
        public static bool DeckKitOn = DfEnv("PSX_CITY_DECKKIT", DeckKitDefault);
        /// <summary>For comparing only: "0" leaves the decks outside the freeway loop as they were.</summary>
        public static bool DeckKitOutside = DfEnv("PSX_CITY_DECKKIT_OUT", true);

        static CityMap dfMap, dfApplied;
        static Dictionary<int, int> dfRowOf;             // building -> its row in DfDecks
        static Dictionary<int, List<Vector2>> dfDoorsOf;
        const int DfRow = 4;                             // x, z, covered storeys, 1 a deck / 0 left as it was

        static void DfData(CityMap map)
        {
            if (dfMap == map && dfRowOf != null) return;
            var rows = new Dictionary<int, int>(); var doors = new Dictionary<int, List<Vector2>>();
            for (int i = 0; i + DfRow - 1 < DfDecks.Length; i += DfRow)
            {
                int b = GfBuildingAt(map, new Vector2(DfDecks[i], DfDecks[i + 1]), 0f);
                if (b >= 0 && !rows.ContainsKey(b)) rows[b] = i / DfRow;
            }
            for (int i = 0; i + 1 < DfDoors.Length; i += 2)
            {
                var p = new Vector2(DfDoors[i], DfDoors[i + 1]);
                int b = GfBuildingAt(map, p, 3f);
                if (b < 0 || !rows.ContainsKey(b)) continue;
                if (!doors.TryGetValue(b, out var l)) doors[b] = l = new List<Vector2>(2);
                l.Add(p);
            }
            dfRowOf = rows; dfDoorsOf = doors; dfMap = map;
        }

        /// <summary>What the last DfApply did (the census, the bake's log).</summary>
        public static string DeckFrontReport = "";

        /// <summary>The last junction trims (NodeTrims): made before the buildings, which ask them here.</summary>
        static Trims dfTrims; static CityMap dfTrimsFor;

        /// <summary>Once a map, after the corrected heights and before anything reads a class (CityBuildings.Precompute): a listed deck
        /// stops being a shop or an office - its height from its storeys, no pack tower on its lot. The ground round it (walks, kerbs, lots)
        /// goes on reading the building as it was: a class never moves a road.</summary>
        public static void DfApply(CityMap map)
        {
            if (!DeckKitOn || dfApplied == map) return;
            GfData(map); DfData(map);
            dfApplied = map;
            var fs = map.footprints;
            int loop = 0, outside = 0, drive = 0, no = 0, set = 0;
            foreach (var kv in dfRowOf)
            {
                int b = kv.Key, r = kv.Value * DfRow;
                var f = fs[b];
                if (DfDecks[r + 3] < 0.5f) { no++; continue; }
                var d = CityDecks.ForFootprint(b);
                // (decks3-1224) a solved deck that EmitDeck then refuses, its rectangle on the drawn pavement, is a deck seen from the street like any other:
                // counted as drivable it kept the brick block it was
                if (d != null && CityDecks.Solve(map, d) && DeckOffPavement(map, dfTrimsFor == map ? dfTrims : NodeTrims(map), d)) { drive++; continue; }
                bool inLoop = CityPoles.Uptown(map, f.centre);
                if (!inLoop && !DeckKitOutside) continue;
                if (f.landmark != 0 || f.replaced) { no++; continue; }
                f.deck = (byte)Mathf.Clamp((int)DfDecks[r + 2], 1, 14);
                if (inLoop) { loop++; continue; }          // (inside the loop its height is the map's own, and it is a deck already)
                outside++;
                f.noSwap = true;
                if (f.hidden) continue;                    // (drawn by its parts, each its own height)
                if (f.wasStyle == 255) f.wasStyle = f.style;
                float h = f.deck * DeckLevelM + DeckParapetM;
                if (Mathf.Abs(h - f.h) > 0.05f) { f.h = h; set++; }
                f.style = 2; f.roof = 0; f.roofH = 0f; f.gable = false;
            }
            DeckFrontReport = $"parking decks: {loop} fronts inside the loop, {outside} outside it ({set} heights set), {drive} drivable, {no} left as they were";
            Debug.Log("[City] " + DeckFrontReport);
        }

        /// <summary>The census of the city's decks (Editor/DeckKitSim.cs): a line a mapped deck.</summary>
        public static IEnumerable<(int row, Vector2 at, int levels, int bld, bool loop, bool front, bool drivable, string why)> DeckRows(CityMap map)
        {
            GfData(map); DfData(map);
            for (int i = 0; i + DfRow - 1 < DfDecks.Length; i += DfRow)
            {
                var p = new Vector2(DfDecks[i], DfDecks[i + 1]);
                int b = GfBuildingAt(map, p, 0f);
                if (b < 0) { yield return (i / DfRow, p, (int)DfDecks[i + 2], -1, false, false, false, "no building stands here in the game"); continue; }
                var d = CityDecks.ForFootprint(b);
                bool drive = d != null && CityDecks.Solve(map, d) && DeckOffPavement(map, dfTrimsFor == map ? dfTrims : NodeTrims(map), d);
                bool loop = CityPoles.Uptown(map, map.footprints[b].centre);
                bool front = map.footprints[b].deck > 0 || (loop && gfKindOf.TryGetValue(b, out byte k) && k == GfDeck);
                yield return (i / DfRow, p, (int)DfDecks[i + 2], b, loop, front, drive, d != null ? d.why : DfDecks[i + 3] < 0.5f ? "not a deck on the photo" : "");
            }
        }

        // ------------------------------------------------------------------
        //  THE DECK'S FRAME (PSXDeckRoom.cginc's DrMake: the same rules)
        // ------------------------------------------------------------------
        const float DrModuleM = 18f, DrBayM = 8.5f, DrStallM = 2.74f, DfVoidIn = 0.30f, DfProud = 0.12f, DfWallT = 0.20f;
        const byte DrRoom = 0, DrTop = 1, DrInside = 2, DrLens = 3;
        static Vector2 dfC, dfU, dfV;
        static float dfHu, dfHv, dfLh, dfFloor, dfBay, dfMod, dfRoofY, dfAng;
        static int dfNm, dfLevels;
        static uint dfHash;
        /// <summary>What became of a deck where its tile was built: its storeys, or why its building is drawn as before (the checks read it).</summary>
        public static readonly Dictionary<int, string> DfDrawn = new Dictionary<int, string>();
        static Bucket DfBk => buckets[(int)Slot.DeckRoom];

        /// <summary>How the counts of a tile's decks came out (the build's log, the cost check).</summary>
        public static class DeckKitStats { public static int decks, walls, plain, mouths, cars, poles, far; public static void Reset() { decks = walls = plain = mouths = cars = poles = far = 0; } }

        /// <summary>Hand the quads added since <paramref name="v0"/> their place in the deck's plan (PSX/DeckRoom's vertex data).</summary>
        static void DfStamp(int v0, byte kind)
        {
            var bk = DfBk;
            while (bk.fac.Count < bk.v.Count) bk.fac.Add(default);
            while (bk.col.Count < bk.v.Count) bk.col.Add(default);
            var tint = new Color32((byte)Mathf.Clamp(Mathf.RoundToInt((dfLh - 2.5f) / 1.5f * 255f), 0, 255), (byte)dfLevels, (byte)(dfHash >> 9 & 255u), kind);
            for (int i = v0; i < bk.v.Count; i++)
            {
                var p = bk.v[i];
                var rel = new Vector2(p.x + gfTm.origin.x, p.z + gfTm.origin.z) - dfC;
                bk.uv[i] = new Vector2(Vector2.Dot(rel, dfU), Vector2.Dot(rel, dfV));
                bk.fac[i] = new Vector4((p.y - dfFloor) / dfLh, dfHu, dfHv, dfAng);
                bk.col[i] = tint;
            }
        }

        static void DfFront(float s0, float s1, float o, float y0, float y1, byte kind, bool back = false)
        {
            if (s1 - s0 < 0.02f || y1 - y0 < 0.02f) return;
            int v0 = DfBk.v.Count;
            DfBk.Wall(GP(s0, o, 0f), GP(s1, o, 0f), y0, y1, back ? -gfN : gfN, 0f, 1f, 0f, 1f);
            DfStamp(v0, kind);
        }
        static void DfSide(float s, float o0, float o1, float y0, float y1, int facing, byte kind)
        {
            if (Mathf.Abs(o1 - o0) < 0.02f || y1 - y0 < 0.02f) return;
            int v0 = DfBk.v.Count;
            DfBk.Wall(GP(s, o0, 0f), GP(s, o1, 0f), y0, y1, gfD * facing, 0f, 1f, 0f, 1f);
            DfStamp(v0, kind);
        }
        static void DfFlat(float s0, float s1, float o0, float o1, float y, bool up, byte kind)
        {
            if (s1 - s0 < 0.02f || Mathf.Abs(o1 - o0) < 0.02f) return;
            int v0 = DfBk.v.Count; var z = Vector2.zero;
            Vector3 a = GP(s0, o0, y), b = GP(s1, o0, y), c = GP(s1, o1, y), d = GP(s0, o1, y);
            if (up) DfBk.Up(a, b, c, d, z, z, z, z); else DfBk.Down(a, b, c, d, z, z, z, z);
            DfStamp(v0, kind);
        }

        // the fronts' three families (the photographs of Charlotte's decks): precast panels, poured concrete, brick with precast bands
        const int DfPrecast = 0, DfPoured = 1, DfBrick = 2;
        static int dfType; static bool dfPiers, dfCornerA;
        static Vector3 dfStone; static Color32 dfBrickTint; static int dfBrickKind;
        static float DfDrop => dfType == DfPoured ? DeckSlabM : 0.50f;       // how far a spandrel hangs under its floor

        static void DfLook()
        {
            uint h = dfHash;
            int q = (int)(h % 20u);
            dfType = q < 9 ? DfPrecast : q < 13 ? DfPoured : DfBrick;
            dfPiers = (h >> 5 & 3u) == 0u && dfType != DfPoured;
            int p = (int)(h >> 7 & 3u);
            dfStone = dfType == DfPoured ? (p < 2 ? new Vector3(0.95f, 0.95f, 0.96f) : new Vector3(0.84f, 0.83f, 0.80f))
                    : p == 0 ? new Vector3(1.30f, 1.27f, 1.20f) : p == 1 ? new Vector3(1.12f, 1.03f, 0.89f) : p == 2 ? new Vector3(1.42f, 1.41f, 1.37f) : new Vector3(1.20f, 1.13f, 1.03f);
            dfBrickKind = (h >> 11 & 3u) == 0u ? HmOld : HmNew;
            var pal = dfBrickKind == HmOld ? HmOldTints : HmNewTints;
            dfBrickTint = HmTint(pal[(int)((h >> 13) % (uint)pal.Length)] * 1.2f);
        }
        static readonly Vector3 DfBrickStone = new Vector3(0.84f, 0.47f, 0.38f);   // the brick's tone on the plain stone (a far copy, or no brick pack)

        /// <summary>
        /// One deck into the buckets (EmitFootprint). False: not a deck, or one this cannot draw (the caller draws its building).
        /// <paramref name="poly"/> its walls as fitted, <paramref name="y0"/> their sunk foot, <paramref name="floor"/> its lowest floor,
        /// <paramref name="top"/> its parapet's top.
        /// </summary>
        static bool DfEmit(CityMap map, Trims trims, TileMeshes tm, int fi, CityMap.Footprint f, List<Vector2> poly, float y0, float floor, float top)
        {
            int b = GfBuilding(map, fi);
            var bf = map.footprints[b];
            if (!DeckKitOn || bf.deck == 0) return false;
            if (poly.Count < 3 || top - floor < 3.4f) { DfDrawn[b] = $"left as it was: {top - floor:0.0} m high"; return false; }
            // the frame: the footprint's own box, whole storeys to the open top
            dfC = f.centre; dfU = f.u.sqrMagnitude > 0.5f ? f.u : Vector2.right; dfV = new Vector2(-dfU.y, dfU.x);
            dfHu = Mathf.Max(2f, f.hu); dfHv = Mathf.Max(2f, f.hv); dfAng = Mathf.Atan2(dfU.y, dfU.x);
            float rise = top - floor - DeckParapetM;
            dfLevels = f.part || bf.deck * 3.9f < rise || bf.deck * 2.75f > rise ? Mathf.Max(1, Mathf.RoundToInt(rise / DeckLevelM)) : bf.deck;
            dfLh = rise / dfLevels;
            if (dfLh < 2.55f || dfLh > 3.95f) { DfDrawn[b] = $"left as it was: {dfLevels} storeys of {dfLh:0.00} m"; return false; }
            if (!skylineBuild) DfDrawn[b] = $"{dfLevels} storeys of {dfLh:0.00} m";
            dfFloor = floor; dfRoofY = floor + rise;
            dfBay = 2f * dfHu / Mathf.Max(1f, Mathf.Floor(2f * dfHu / DrBayM + 0.5f));
            dfNm = Mathf.Max(1, Mathf.FloorToInt(2f * dfHv / DrModuleM + 0.5f)); dfMod = 2f * dfHv / dfNm;
            dfHash = FacadeHash(bf.centre + new Vector2(-4.4f, 9.1f));
            DfLook();
            // the ground floors' own state: their quads, their entrance and their street are used here too
            gfMap = map; gfTrims = trims; gfTm = tm; gfBid = b; gfKind = GfDeck; gfPlace = -1; gfHash = dfHash;
            gfFloor = floor; gfY0 = y0; gfTop = top; gfSplit = gfSplitOld = floor + Mathf.Max(dfLh, 3.6f); gfTall = false; gfActive = false;
            gfPoly.Clear(); gfPoly.AddRange(poly);
            var keep = Bucket.Tint; bool keepOn = Bucket.FacOn, keepNc = Bucket.NoCollide; int keepLook = facLook; float keepV0 = gfV0;
            gfV0 = floor; gfGrain = 1f; gfPartsBits = 0; gfDarkUv = false;
            try
            {
                Bucket.FacOn = false; Bucket.NoCollide = false;
                if (skylineBuild) { DfFar(poly, y0, top); DeckKitStats.far++; return true; }
                GfData(map); DfData(map);
                int n0 = poly.Count, doorWall = DfDoorWall(poly, b, out float doorAt);
                // (the entrance's wall first: where the ground there stands too high for one, the next wall round may have it)
                dfDoorMade = false;
                for (int j = 0; j < n0; j++)
                {
                    int i = (Mathf.Max(0, doorWall) + j) % n0;
                    Vector2 a = poly[i], c = poly[(i + 1) % n0];
                    float len = Vector2.Distance(a, c);
                    if (len < 0.05f) continue;
                    gfA = a; gfD = (c - a) / len; gfN = new Vector2(gfD.y, -gfD.x); gfLen = len;
                    bool convexB = CornerKind(a, c, poly[(i + 2) % n0]) == 1;
                    // (the wall before this one lays the corner's sill, soffit and cap)
                    dfCornerA = CornerKind(poly[(i + n0 - 1) % n0], a, c) == 1 && Vector2.Distance(poly[(i + n0 - 1) % n0], a) >= 1.6f;
                    bool want = i == doorWall || (!dfDoorMade && len >= DeckDoorW + 1.6f && gfMap.FootprintClear((a + c) * 0.5f + gfN * 4f, 3f));
                    DfWall(y0, top, convexB, want, i == doorWall ? doorAt : len * 0.5f);
                }
                DfRoof(poly, b);
                DeckKitStats.decks++;
                return true;
            }
            finally
            {
                Bucket.Tint = keep; Bucket.FacOn = keepOn; Bucket.NoCollide = keepNc; facLook = keepLook; gfDarkUv = false; gfV0 = keepV0;
            }
        }

        static bool dfDoorMade;

        /// <summary>The wall with the entrance and where on it: a mapped driveway's, else the longest wall on a street, else on open ground.</summary>
        static int DfDoorWall(List<Vector2> poly, int b, out float at)
        {
            at = 0f; int best = -1; float bd = 4f; int n0 = poly.Count;
            if (dfDoorsOf.TryGetValue(b, out var doors))
                foreach (var q in doors)
                    for (int i = 0; i < n0; i++)
                    {
                        Vector2 a = poly[i], c = poly[(i + 1) % n0]; float len = Vector2.Distance(a, c);
                        if (len < DeckDoorW + 1.6f) continue;
                        float dd = RoadsideOccupancy.DistToSeg(q, a, c);
                        if (dd < bd) { bd = dd; best = i; at = Vector2.Dot(q - a, (c - a) / len); }
                    }
            if (best >= 0) return best;
            float score = 0f;
            for (int i = 0; i < n0; i++)
            {
                Vector2 a = poly[i], c = poly[(i + 1) % n0]; float len = Vector2.Distance(a, c);
                if (len < DeckDoorW + 1.6f) continue;
                var n = new Vector2(c.y - a.y, a.x - c.x) / len;
                bool street = GfStreet(a, c, n, out _, out _, out _, out _);
                if (!street && !gfMap.FootprintClear((a + c) * 0.5f + n * 4f, 3f)) continue;
                float s = len * (street ? 4f : 1f);
                if (s > score) { score = s; best = i; at = len * 0.5f; }
            }
            return best;
        }

        /// <summary>Does another building as tall as this deck stand against the whole of this wall (the flats wrapped round it)?</summary>
        static bool DfCovered()
        {
            for (int q = 0; q < 3; q++)
            {
                var p = GW(gfLen * (q == 0 ? 0.12f : q == 1 ? 0.5f : 0.88f), 0.9f);
                if (gfMap.FootprintClear(p, 0.05f)) return false;
                int o = GfBuildingAt(gfMap, p, 0f);
                if (o < 0 || o == gfBid || gfMap.footprints[o].h < gfTop - gfFloor - 0.6f) return false;
            }
            return true;
        }

        /// <summary>A band of the front - a floor's spandrel, the parapet - over [s0, s1], proud of the columns.</summary>
        static void DfSpandrel(float s0, float s1, float ya, float yb, bool endB, bool under, bool sill)
        {
            const float cap = 0.14f;
            bool brick = dfType == DfBrick;
            float e1 = endB ? s1 + DfProud : s1;
            if (brick && HmReady())
            {
                Bucket.Tint = dfBrickTint;
                HmPlain(gfTm, dfBrickKind, GW(s0, DfProud), GW(e1, DfProud), ya, yb - cap, gfN, dfFloor, s0);
                if (endB) HmPlain(gfTm, dfBrickKind, GW(e1, DfProud), GW(e1, 0f), ya, yb - cap, gfD, dfFloor, e1);
            }
            else
            {
                GfStone(brick ? DfBrickStone : dfStone);
                GfFront(s0, e1, DfProud, ya, brick ? yb - cap : yb);
                if (endB) GfSide(e1, DfProud, 0f, ya, brick ? yb - cap : yb, 1);
            }
            GfStone(dfStone);
            if (brick)
            {
                // the precast cap: 3 cm proud of the brick, so its edge draws a line at every floor
                GfFront(s0, e1, DfProud + 0.03f, yb - cap, yb);
                GfFlat(s0, e1, DfProud, DfProud + 0.03f, yb - cap, false);
                if (endB) GfSide(e1, DfProud + 0.03f, 0f, yb - cap, yb, 1);
            }
            float a1 = dfCornerA && s0 < 0.01f ? DfVoidIn : s0;
            if (sill) GfFlat(a1, e1, brick ? DfProud + 0.03f : DfProud, -DfVoidIn, yb, true);
            if (under) { Bucket.NoCollide = true; GfFlat(a1, e1, DfProud, -DfVoidIn, ya, false); Bucket.NoCollide = false; }
        }

        static void DfWall(float y0, float top, bool convexB, bool wantDoor, float doorAt)
        {
            float len = gfLen;
            gfDarkUv = false;
            if (len < 1.6f || DfCovered())
            {
                GfStone(dfType == DfBrick ? DfBrickStone : dfStone);
                GfFront(0f, len, 0f, y0, top);
                GfFront(0f, len, -DfWallT, dfRoofY, top, true);
                GfFlat(0f, len, 0f, -DfWallT, top, true);
                DeckKitStats.plain++;
                return;
            }
            DeckKitStats.walls++;
            // the entrance: high enough over the ground in front of it
            bool door = false; float dm = 0f;
            float head = dfFloor + dfLh - DfDrop;
            if (wantDoor && len >= DeckDoorW + 1.6f)
            {
                bool street = GfStreet(gfA, gfA + gfD * len, gfN, out int ei, out float arc, out gfOff, out gfDress);
                if (!street) { gfOff = 6f; gfDress = DressNone; }
                float mid = street ? gfMap.edges[ei].YAt(arc) : 0f;
                // (where the driveway or the wall's middle has no room for a car, another place along the wall)
                for (int q = 0; q < 6 && !door; q++)
                {
                    dm = Mathf.Clamp(q == 0 ? doorAt : len * (q == 1 ? 0.5f : q == 2 ? 0.32f : q == 3 ? 0.68f : q == 4 ? 0.14f : 0.86f), DeckDoorW * 0.5f + 0.7f, len - DeckDoorW * 0.5f - 0.7f);
                    // the street's height AT the entrance: on a sloping street the wall's middle may lie metres higher or lower
                    var p = GW(dm, 1.5f); float g = CityElevation.GroundY(gfMap, p.x, p.y);
                    gfRoadYm = street ? GfRoadY(GW(dm, 2f), mid) : g - 0.30f;
                    if (gfRoadYm > g + 0.6f) gfRoadYm = g - 0.10f;
                    gfRoadY0 = gfRoadY1 = gfRoadYm;
                    door = head - GfFloorAt(dm, 1f) > 2.25f && GfInside(dm, -3.3f);
                }
            }
            float d0 = dm - DeckDoorW * 0.5f, d1 = dm + DeckDoorW * 0.5f;
            // (where the street lies a storey under the deck's floor the ground band runs on over the entrance: a way in under it, no hole two storeys high)
            float band0 = Mathf.Min(GfDeckSill(len) + DeckParapetM, dfFloor + dfLh - DfDrop - 0.5f); bool lintel = false;
            if (door)
            {
                float gd = GfFloorAt(dm, 1f);
                if (band0 - 0.35f > gd + 2.5f) { lintel = true; head = Mathf.Min(band0 - 0.35f, gd + 3.2f); }
            }
            // the rooms behind the openings
            bool deep = GfInside(len * 0.5f, -DfVoidIn - 0.3f);
            float vin = deep ? DfVoidIn : 0.05f;
            if (door) { DfFront(0f, d0, -vin, y0, dfRoofY, DrRoom); DfFront(d1, len, -vin, y0, dfRoofY, DrRoom); DfFront(d0, d1, -vin, head, dfRoofY, DrRoom); }
            else DfFront(0f, len, -vin, y0, dfRoofY, DrRoom);
            // the columns, and on some decks piers standing before the bands
            int nc = Mathf.Max(1, Mathf.RoundToInt(len / DeckColPitchM));
            float cw = len / nc;
            for (int k = 0; k <= nc + 2; k++)
            {
                if (k > nc && !door) break;
                float cs = k == nc + 1 ? d0 - DeckColW * 0.5f : k == nc + 2 ? d1 + DeckColW * 0.5f : k * cw;     // (the last two: the entrance's own)
                float s0 = Mathf.Max(0f, cs - DeckColW * 0.5f), s1 = Mathf.Min(len, cs + DeckColW * 0.5f);
                if (door && k <= nc && s1 > d0 - DeckColW - 0.3f && s0 < d1 + DeckColW + 0.3f) continue;
                bool first = s0 < 0.01f, last = s1 > len - 0.01f;
                GfStone(dfStone * 0.92f);
                GfFront(s0, s1, 0f, y0, dfRoofY);
                if (!first) GfSide(s0, 0f, -vin, y0, dfRoofY, -1);
                if (!last) GfSide(s1, 0f, -vin, y0, dfRoofY, 1);
                if (dfPiers && !first && !last) { GfStone(dfStone); GfBox(s0, s1, DfProud, DfProud + 0.22f, y0, top + 0.10f, 1 | 4 | 8 | 16); }
            }
            // the bands
            for (int k = 0; k <= dfLevels; k++)
            {
                float fy = dfFloor + k * dfLh;
                float ya = k == 0 ? y0 : fy - DfDrop, yb = k == dfLevels ? top : (k == 0 ? GfDeckSill(len) : fy) + DeckParapetM;
                if (k == 0) yb = Mathf.Min(yb, dfFloor + dfLh - DfDrop - 0.5f);
                bool sill = k < dfLevels;
                if (door && k == 0)
                {
                    DfSpandrel(0f, d0, ya, yb, false, false, sill); DfSpandrel(d1, len, ya, yb, convexB, false, sill);
                    if (lintel) DfSpandrel(d0, d1, head, yb, false, true, sill);
                }
                else DfSpandrel(0f, len, ya, yb, convexB, k > 0, sill);
            }
            // the top's parapet: its back and its cap
            GfStone(dfStone * 0.95f);
            GfFront(0f, len, -DfWallT, dfRoofY, top, true);
            GfFlat(dfCornerA ? DfWallT : 0f, convexB ? len + DfProud : len, dfType == DfBrick ? DfProud + 0.03f : DfProud, -DfWallT, top, true);
            if (door)
            {
                // the ground band's ends at the entrance
                float yb = lintel ? head : band0;
                GfStone(dfType == DfBrick ? DfBrickStone : dfStone);
                GfSide(d0, DfProud, 0f, y0, yb, 1); GfSide(d1, DfProud, 0f, y0, yb, -1);
                DfMouth(d0, d1, dm, head);
            }
        }

        /// <summary>The entrance: two lanes into the room behind them, bollards at the jambs, the clearance bar, a tube's light, the blade sign.</summary>
        static void DfMouth(float d0, float d1, float dm, float yHead)
        {
            float gy = GfFloorAt(dm, 1.0f) - 0.02f;
            float deep = 6.0f;
            while (deep > 1.0f && !(GfInside(dm, -deep - 0.3f) && GfInside(d0 + 0.3f, -deep - 0.3f) && GfInside(d1 - 0.3f, -deep - 0.3f))) deep -= 1.0f;
            // (its floor rises with the ground under the deck, or the lawn comes up through it)
            float yb = gy;
            for (float o = 0.5f; o <= deep; o += 0.5f)
                for (int q = 0; q < 3; q++) { var p = GW(q == 0 ? d0 : q == 1 ? dm : d1, -o); yb = Mathf.Max(yb, gy + (CityElevation.GroundY(gfMap, p.x, p.y) + 0.07f - gy) * deep / o); }
            // (and where the street lies lower than the deck's own floor it is the ramp up to it)
            yb = Mathf.Min(Mathf.Max(yb, dfFloor), gy + 0.16f * deep, yHead - 2.1f); yb = Mathf.Max(yb, gy);
            {
                var pf = GW(dm, 1.5f); float gf = CityElevation.GroundY(gfMap, pf.x, pf.y);
                if (DfDrawn.TryGetValue(gfBid, out var said) && said.IndexOf("entrance", System.StringComparison.Ordinal) < 0)
                    DfDrawn[gfBid] = said + $", entrance {gy - Mathf.Max(gf, gfRoadYm + 0.13f):+0.00;-0.00} m over the ground, {yHead - gy:0.0} m high, room {dfFloor - yb:+0.00;-0.00}";
            }
            {
                int v0 = DfBk.v.Count; var z = Vector2.zero;
                DfBk.Up(GP(d0, 0f, gy), GP(d1, 0f, gy), GP(d1, -deep, yb), GP(d0, -deep, yb), z, z, z, z);
                DfStamp(v0, DrInside);
            }
            DfApron(d0, d1, gy);
            // (its sides and its back are the deck itself: the eye goes on through them)
            DfSide(d0, -DfVoidIn, -deep, gfY0, yHead, 1, DrRoom);
            DfSide(d1, -DfVoidIn, -deep, gfY0, yHead, -1, DrRoom);
            DfFront(d0, d1, -deep, gfY0, yHead, DrRoom);
            Bucket.NoCollide = true;
            DfFlat(d0, d1, -DfVoidIn, -deep, yHead, false, DrInside);
            Bucket.NoCollide = false;
            gfDarkUv = false; GfStone(dfStone * 0.8f);
            GfFront(d0, d1, 0f, gfY0, gy);
            gfDarkUv = true; GfDark(new Vector3(1.90f, 1.62f, 0.30f));   // (yellow posts: the red ones belong to one store chain)
            Bucket.NoCollide = RaceRunOff.Inside(gfMap, gfTrims, GW(dm, 0.4f));
            foreach (float s in new[] { d0 + 0.25f, dm, d1 - 0.25f }) GfBox(s - 0.09f, s + 0.09f, 0.25f, 0.43f, gy - 0.3f, gy + 1.05f, 1 | 2 | 4 | 8 | 16);
            Bucket.NoCollide = true;
            gfDarkUv = false; GfMetal(new Vector3(1.90f, 1.55f, 0.40f));
            float by = Mathf.Min(gy + 2.15f, yHead - 0.25f);
            GfBox(d0 + 0.5f, d1 - 0.5f, 0.10f, 0.22f, by, by + 0.14f, 1 | 2 | 16 | 32);
            Bucket.NoCollide = false;
            var lampAt = GP(dm, -0.8f, yHead - 0.08f);
            gfTm.lamps.Add(new Lamp { foot = new Vector3(lampAt.x, gy, lampAt.z), head = lampAt, height = yHead - 0.08f - gy, kind = LampDeck, breakaway = true });
            GfBlade(d1 + DeckColW * 0.5f + 0.2f, gy + 3.4f, "PARK", DarkRed, true);
            DeckKitStats.mouths++; dfDoorMade = true;
        }

        /// <summary>A lawn before the entrance: a concrete drive over it to the first pavement straight ahead (a walk, a lot, the street), if there is one near.</summary>
        static void DfApron(float d0, float d1, float gy)
        {
            const float Far = 21f, Step = 1f;
            float to = -1f, dm = (d0 + d1) * 0.5f, lim = gfOff > 0f ? Mathf.Min(gfOff, Far) : Far;
            for (float o = 0.4f; o <= lim; o += 0.4f)
            {
                int n = 0; bool clear = true;
                for (int q = 0; q < 3; q++)
                {
                    var p = GW(q == 0 ? d0 + 1f : q == 1 ? dm : d1 - 1f, o);
                    if (PavedAt(gfMap, p.x, p.y) || SurveyPavedAt(gfMap, p, 0f)) n++;
                    clear &= gfMap.FootprintClear(p, 0.05f);
                }
                if (!clear) return;
                if (n >= 2) { to = o; break; }
            }
            if (to < 0f && lim < Far) to = lim;
            if (to < 1f) return;
            float Y(float o) { float y = -1e9f; for (int q = 0; q < 3; q++) { var p = GW(q == 0 ? d0 : q == 1 ? dm : d1, o); y = Mathf.Max(y, CityElevation.GroundY(gfMap, p.x, p.y)); } return y + 0.05f; }
            gfDarkUv = false; GfStone(new Vector3(0.62f, 0.61f, 0.58f));
            int k = Mathf.Max(1, Mathf.CeilToInt(to / Step)); float ya = Mathf.Max(gy, Y(0f)), oa = 0f;
            for (int i = 1; i <= k; i++)
            {
                float o = to * i / k, y = Y(o);
                // (never a kink a car would jump at)
                y = Mathf.Clamp(y, ya - 0.18f * (o - oa), ya + 0.18f * (o - oa)); y = Mathf.Max(y, Y(o));
                Vector3 a = GP(d0, oa, ya), b = GP(d1, oa, ya), c = GP(d1, o, y), d = GP(d0, o, y);
                GfUv(d0, d1, oa, o, out float u0, out float u1, out float w0, out float w1);
                GfBk.Up(a, b, c, d, new Vector2(u0, w0), new Vector2(u1, w0), new Vector2(u1, w1), new Vector2(u0, w1));
                oa = o; ya = y;
            }
        }

        /// <summary>The open top: the floor with its stalls, the ramp's wall, the poles (where PSX/DeckRoom lights them), a stair tower, parked cars.</summary>
        static void DfRoof(List<Vector2> poly, int b)
        {
            int v0 = DfBk.v.Count;
            EarcutInto(DfBk, poly, dfRoofY, gfTm.origin, 1f);
            DfStamp(v0, DrTop);
            // the deck's own axes as a wall frame: s along it, o across it (o = -z of the plan)
            gfA = dfC; gfD = dfU; gfN = -dfV; gfLen = 2f * dfHu;
            var inPoly = gfPoly;
            bool In(float x, float z, float m) => PolyContains(inPoly, GW(x - m, -z - m)) && PolyContains(inPoly, GW(x + m, -z - m)) && PolyContains(inPoly, GW(x - m, -z + m)) && PolyContains(inPoly, GW(x + m, -z + m));
            // the ramp down: a wall along the middle line
            float zl = (Mathf.Floor(dfNm * 0.5f + 0.01f) - dfNm * 0.5f) * dfMod;
            if (dfNm > 1 && dfHu > 18f)
            {
                float a = -0.55f * dfHu, c = 0.30f * dfHu;
                if (In(a, zl, 0.4f) && In(c, zl, 0.4f) && In(0f, zl, 0.4f)) { GfStone(dfStone * 0.9f); GfBox(a, c, -zl - 0.10f, -zl + 0.10f, dfRoofY, dfRoofY + 1.0f, 1 | 2 | 4 | 8 | 16); }
            }
            // the poles: every third bay
            float xb = 3f * dfBay, zp = dfNm == 1 ? zl + 0.6f : zl, dir = dfNm == 1 ? 1f : 0f;
            for (int j = Mathf.CeilToInt(-dfHu / xb - 0.5f); (j + 0.5f) * xb < dfHu - 3f; j++)
            {
                float x = (j + 0.5f) * xb;
                if (x < -dfHu + 3f || !In(x, zp, 0.5f)) continue;
                DfPole(x, zp, dir); DeckKitStats.poles++;
            }
            // the stair and lift tower: at the corner that stands inside the plan
            if (dfHu > 14f && dfHv > 9f)
                for (int q = 0; q < 4; q++)
                {
                    int qq = (int)((q + (dfHash >> 17)) & 3u);
                    float sx = (qq & 1) == 0 ? 1f : -1f, sz = (qq & 2) == 0 ? 1f : -1f, cx = sx * (dfHu - 3.6f), cz = sz * (dfHv - 2.4f);
                    if (!(In(cx - 3.0f, cz, 1.9f) && In(cx + 1.2f, cz, 1.9f))) continue;
                    float s0 = cx - 3.2f, s1 = cx + 3.2f, o0 = -cz - 2.0f, o1 = -cz + 2.0f, yt = dfRoofY + 3.3f;
                    GfStone(dfType == DfBrick ? DfBrickStone : dfStone); GfBox(s0, s1, o0, o1, dfRoofY, yt, 1 | 2 | 4 | 8);
                    GfStone(dfStone * 0.8f); GfBox(s0 - 0.12f, s1 + 0.12f, o0 - 0.12f, o1 + 0.12f, yt, yt + 0.22f, 1 | 2 | 4 | 8 | 16 | 32);
                    // its door, on the side of the stalls
                    gfDarkUv = true; GfDark(DarkDoor);
                    bool front = sz > 0f;   // (o = -z: the open floor lies towards +o when the tower is at +z)
                    GfFront(cx - sx * 1.6f - 0.5f, cx - sx * 1.6f + 0.5f, front ? o1 + 0.02f : o0 - 0.02f, dfRoofY + 0.02f, dfRoofY + 2.12f, !front);
                    gfDarkUv = false;
                    break;
                }
            // a few cars left on the top
            int want = 2 + (int)(dfHash >> 21 & 7u); if (dfHu * dfHv < 500f) want /= 2;
            int slots = Mathf.FloorToInt((dfHu - 7.5f) / DrStallM);
            for (int k = 0; k < want * 3 && want > 0 && slots > 1; k++)
            {
                uint h = Sb4Hash(dfC + new Vector2(k * 3.7f, k * 1.9f), 4243u);
                int m = (int)(h % (uint)dfNm), side = (int)(h >> 5 & 1u), n = (int)(h >> 8 & 0xFFFu) % (2 * slots + 1) - slots;
                float x = n * DrStallM, z = -dfHv + (m + side) * dfMod + (side == 0 ? 2.85f : -2.85f);
                if (!In(x, z, 2.2f)) continue;
                bool taken = false;
                for (int q = 0; q < dfCars.Count; q++) taken |= Mathf.Abs(dfCars[q].x - x) < 1f && Mathf.Abs(dfCars[q].y - z) < 3f;
                // (never in the stair tower's corner)
                if (taken || (Mathf.Abs(x) > dfHu - 12f && Mathf.Abs(z) > dfHv - 6f)) continue;
                dfCars.Add(new Vector2(x, z)); want--;
                Vector2 nose = (side == 0 ? -1f : 1f) * dfV; if ((h >> 25 & 7u) == 0u) nose = -nose;
                CityPropKit.ParkCar(gfTm.props, (int)(h >> 16 & 255u), GP(x, -z, dfRoofY + 0.01f), CityPropKit.YawOf(nose) + ((h >> 28) / 15f - 0.5f) * 3f, 0f, 0f);
                DeckKitStats.cars++;
            }
            dfCars.Clear();
        }
        static readonly List<Vector2> dfCars = new List<Vector2>(16);

        /// <summary>One light pole of the top: a concrete foot, a square pole, a lamp to each side (or over the floor at a parapet).</summary>
        static void DfPole(float x, float z, float dir)
        {
            float o = -z, y = dfRoofY, hp = 5.6f;
            GfStone(dfStone * 0.85f); GfBox(x - 0.22f, x + 0.22f, o - 0.22f, o + 0.22f, y, y + 0.75f, 1 | 2 | 4 | 8 | 16);
            bool nc = Bucket.NoCollide; Bucket.NoCollide = true;
            gfDarkUv = true; GfDark(DarkBronze);
            GfBox(x - 0.06f, x + 0.06f, o - 0.06f, o + 0.06f, y + 0.75f, y + hp, 1 | 2 | 4 | 8);
            for (int k = 0; k < 2; k++)
            {
                float d = k == 0 ? 1f : -1f;
                if (dir != 0f && d != -dir) continue;
                float o0 = o + d * 0.06f, o1 = o + d * 1.05f, m0 = Mathf.Min(o0, o1), m1 = Mathf.Max(o0, o1);
                GfDark(DarkBronze);
                GfBox(x - 0.17f, x + 0.17f, m0, m1, y + hp - 0.16f, y + hp, 1 | 2 | 4 | 8 | 16);
                float l0 = Mathf.Min(o + d * 0.40f, o1), l1 = Mathf.Max(o + d * 0.40f, o1);
                GfFlat(x - 0.17f, x + 0.17f, m0, m1, y + hp - 0.16f, false);
                DfFlat(x - 0.14f, x + 0.14f, l0 + 0.02f, l1 - 0.02f, y + hp - 0.175f, false, DrLens);
            }
            gfDarkUv = false; Bucket.NoCollide = nc;
        }

        /// <summary>The far copy (the skyline and the far proxies draw no DeckRoom): the same bands, dark between them, one flat top.</summary>
        static void DfFar(List<Vector2> poly, float y0, float top)
        {
            var stone = dfType == DfBrick ? DfBrickStone : dfStone;
            int n0 = poly.Count;
            for (int i = 0; i < n0; i++)
            {
                Vector2 a = poly[i], c = poly[(i + 1) % n0];
                float len = Vector2.Distance(a, c);
                if (len < 0.2f) continue;
                gfA = a; gfD = (c - a) / len; gfN = new Vector2(gfD.y, -gfD.x); gfLen = len;
                float y = y0;
                for (int k = 0; k <= dfLevels; k++)
                {
                    float fy = dfFloor + k * dfLh, ya = k == 0 ? y0 : fy - DfDrop, yb = k == dfLevels ? top : fy + DeckParapetM;
                    if (ya > y + 0.01f) { gfDarkUv = true; GfDark(DarkGrey); GfFront(0f, len, 0f, y, ya); }
                    gfDarkUv = false; GfStone(stone); GfFront(0f, len, 0f, ya, yb);
                    y = yb;
                }
            }
            roofScratch.Clear(); roofScratch.AddRange(poly);
            EarcutInto(buckets[(int)Slot.RoofFlat], roofScratch, top, gfTm.origin, RoofFlatM);
        }
    }
}
