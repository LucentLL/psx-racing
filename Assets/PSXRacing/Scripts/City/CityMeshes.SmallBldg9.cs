using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// LONG ROWS (SMALL BUILDINGS 13, agent BLDGCLT, 2026-12-23; PSX_CITY_SMALLBLDG3 letter l). A building with 45 m and more of wall on a
    /// street stood as one plane of the same window (the owner's slides 19 and 21 of 12-22, N Davidson Street, Farm Pond Lane). Such a front is
    /// now broken into parts of 16 to 30 m:
    ///   - a flat-roofed one (apartment wraps, offices, factories): every other part steps back 0.7 to 1.4 m, its parapet stands higher or
    ///     lower than the next, two or three walls that belong together, a downspout in each break, an entrance with a canopy and steps in
    ///     each part. Flats of three storeys and more: stair towers of glass and stacks of balconies. A low plant or an old factory: one tall
    ///     storey, brick piers, steel windows, a loading door here and there;
    ///   - a walk-up (a block of flats under a pitched roof): in each 22 m an open stair standing 1 m out under its own gable, its flights and
    ///     landings, and balconies on posts either side.
    /// Parts only ever step BACK from the plan the map gives (its clearances stand), and no mesh but the buildings' changes. The far copy has the
    /// same parts, parapets and walls; the small pieces are the tile's.
    /// </summary>
    public static partial class CityMeshes
    {
        public static bool SmallBldg3Long = Sb3Letter('l');
        const float LgMinM = 45f, LgPartM = 24f;
        const byte LgNone = 0, LgApart = 1, LgPlant = 2, LgPlain = 3;
        /// <summary>A wall of the plan being drawn: 0 as it was, 1 a part's front, 2 the return between two parts, 3 (flats) a street wall of the
        /// plan too short to break. <c>door</c>: an entrance stands in it.</summary>
        struct LgEdge { public byte role; public sbyte part; public float off, up; public bool down, door; }
        static readonly List<LgEdge> lgE = new List<LgEdge>(128);
        static readonly List<Vector2> lgSrc = new List<Vector2>(48);
        static byte lgKind;
        static uint lgH;
        static int lgEntr, lgBaseLook;
        static Color32 lgBaseTint;
        public static int LgBuildings, LgFronts, LgPartsN, LgEntrances, LgTowers, LgBalconies, LgPiers, LgLoading, LgStairBays;
        public static string LgCounts => $"long rows: {LgBuildings} buildings, {LgFronts} street fronts in {LgPartsN} parts, {LgEntrances} entrances, {LgTowers} stair towers, {LgBalconies} balconies, {LgPiers} piers, {LgLoading} loading doors, {LgStairBays} open stairs";

        /// <summary>What a footprint is to this class (the long list's log, Editor/BldgSimDump.cs).</summary>
        public static string LongDescribe(CityMap map, int fi)
        {
            var f = map.footprints[fi]; LrInfo i = default; bool has = lrOf != null && lrOf.TryGetValue(fi, out i);
            return $"style {f.style} use {f.use} mat {f.mat} roof {f.roof} h {f.h:0.0} was {f.wasStyle} flats {f.flats} gable {(f.gable ? 1 : 0)} block {(HouseBlock(f) ? 1 : 0)} lr {(has ? $"kind {i.kind} cls {LcNames[i.cls]} flags {i.flags} lev {i.levels} h0 {i.h0:0.0}" : "-")} parcel {ParcelKindForTools(map, f.centre, out _)} m2 {LrArea(f.pts):0} long {LgKindOf(map, fi, f)}";
        }

        /// <summary>Each wall of a building as letter l reads it: its length, its front's, does it see a street, is the plan deep behind it.</summary>
        public static string LongWalls(CityMap map, int fi)
        {
            var p = map.footprints[fi].pts; lgSrc.Clear(); lgSrc.AddRange(p); LgRuns(p.Length); var sb = new System.Text.StringBuilder($"{fi} kind {LgKindOf(map, fi, map.footprints[fi])}\n");
            for (int i = 0; i < p.Length; i++)
            {
                Vector2 a = p[i], c = p[(i + 1) % p.Length], d = c - a; float L = d.magnitude; if (L < 0.05f) continue;
                Vector2 u = d / L, n = new Vector2(u.y, -u.x); string deep = "";
                for (int k = 1; k <= 5; k++) deep += PolyContains(lgSrc, a + u * (L * k / 6f) - n * (L < 30f ? 4f : 6.5f)) ? "1" : "0";
                sb.Append($"{i}: L {L:0.0} run {lgRun[i]:0} street {LgOnStreet(map, a, c, n)} deep {deep} mid {(a.x + c.x) * 0.5f:0},{(a.y + c.y) * 0.5f:0}\n");
            }
            return sb.ToString();
        }

        /// <summary>A long low building of the old mill districts (NoDa, Belmont, Optimist Park, Hoskins): a brick factory whatever the map calls it,
        /// never the metal shed of the interstate's parks (the owner's slide 21: both halves of it are converted factories).</summary>
        static bool LgMill(CityMap.Footprint f)
        {
            if (!SmallBldg3Long || !SmallBldg2On || (skylineBuild && !proxyBuild) || f.part || f.landmark != 0 || f.roof != 0 || f.gable || f.minH > 0.05f || f.h < 4.5f || f.h > 10.5f || f.use == 2 || f.use == 3 || f.style == 3 || f.style == 4 || f.pts == null) return false;
            if (!Sb12MillPlace(f.centre)) return false;
            for (int i = 0; i < f.pts.Length; i++) if ((f.pts[(i + 1) % f.pts.Length] - f.pts[i]).sqrMagnitude >= LgMinM * LgMinM) return true;
            return false;
        }

        /// <summary>Heights the map has wrong for long buildings seen from the air (storeys counted; no name): the block of flats round a deck in
        /// NoDa (the owner's slide 19) has five storeys, the map says four.</summary>
        static readonly (Vector2 at, float h)[] LgKnown = { (new Vector2(554.5f, 7549.1f), 16.2f) };
        static CityMap lgKnownMap;
        public static void LgKnownApply(CityMap map)
        {
            if (!SmallBldg3Long || !SmallBldg2On || lgKnownMap == map) return;
            lgKnownMap = map;
            foreach (var k in LgKnown)
                foreach (int fi in map.FootprintsInTile(Mathf.FloorToInt(k.at.x / CityMap.FootCell), Mathf.FloorToInt(k.at.y / CityMap.FootCell)) ?? new List<int>())
                { var f = map.footprints[fi]; if ((f.centre - k.at).sqrMagnitude < 9f) f.h = k.h; }
        }

        /// <summary>Apartments, a plant, or another long building; none for what has a front of its own already.</summary>
        static byte LgKindOf(CityMap map, int fi, CityMap.Footprint f)
        {
            if (f.part || f.landmark != 0 || f.roof != 0 || f.style == 3 || f.style == 4 || f.gable || f.minH > 0.05f || f.h > 32f || CityPoles.Uptown(map, f.centre)) return LgNone;
            if (LgMill(f)) return LgPlant;
            LrInfo i = default; bool has = lrOf != null && lrOf.TryGetValue(fi, out i);
            if (has && (i.cls == LcShed || i.cls == LcChurch || i.cls == LcStrip)) return LgNone;
            if (f.use == 2 || (has && (i.cls == LcApart || i.kind == LrHomes))) return f.h >= 8f ? LgApart : LgPlain;
            if (f.h <= 10.5f && ((has && (i.kind == LrMill || i.kind == LrWork || i.cls == LcMill)) || ParcelKindOnly(map, f.centre) == 3)) return LgPlant;
            return LgPlain;
        }

        /// <summary>Does this wall look at a street (or a lot) within 85 m, nothing standing right before it?</summary>
        static bool LgOnStreet(CityMap map, Vector2 a, Vector2 c, Vector2 n)
        {
            int clear = 0;
            for (int k = 1; k <= 3; k++)
            {
                Vector2 m = Vector2.Lerp(a, c, k * 0.25f);
                if (!map.FootprintClear(m + n * 5f, 0.5f)) continue;
                clear++;
                for (int d = 0; d < 3; d++)
                {
                    float o = d == 0 ? 10f : d == 1 ? 32f : 62f;
                    if (!map.NearestRoadPoint(m + n * o, 16f + o * 0.15f, false, out int ei, out float s, out _)) continue;
                    var e = map.edges[ei]; if (e.tunnel) continue;
                    Vector2 q = e.PointAt(s) - m; float L = q.magnitude;
                    if (L > 1f && Vector2.Dot(q, n) > 0.55f * L) return true;
                }
            }
            return clear >= 2 && LotsOn && map.lots != null && LotPavementAt(map, (a + c) * 0.5f + n * 12f) >= 0;
        }

        /// <summary>Break the plan's long street walls into parts (EmitFootprint, the walls about to be laid). The plan is changed in place, its
        /// new corners all inside the old ones; <see cref="lgE"/> says what each wall is. False: nothing to break.</summary>
        static bool LongBegin(CityMap map, int fi, CityMap.Footprint f, List<Vector2> poly)
        {
            lgKind = LgNone; lgEntr = 0;
            if (!SmallBldg3Long || !SmallBldg2On || (skylineBuild && !proxyBuild && !CitySkyline.SameFlats) || poly.Count < 3 || poly.Count > 160) return false;
            byte kind = LgKindOf(map, fi, f);
            if (kind == LgNone || OutlineHasParts(map, fi)) return false;
            bool any = false;
            lgE.Clear(); lgSrc.Clear(); lgSrc.AddRange(poly);
            int n0 = lgSrc.Count;
            LgRuns(n0);
            for (int i = 0; i < n0 && !any; i++) any = lgRun[i] >= LgMinM;
            if (!any) return false;
            any = kind == LgPlant && LgMill(f);
            int part0 = 0;   // the parts are counted round the building: the colours go on from one wall of a front to the next
            lgH = LrHash(f.centre, 53);
            // (round 17, the owner's slide 19: its near half is ten walls of 2 to 13 m, none of them a front of its own - one brick, no door, no
            // balcony) flats: EVERY wall belongs to a part. A part ends at an inner corner once it is 14 m long, so a colour runs round the outer
            // corners; every street wall has balconies on a bay in three, and there is a door each 30 to 40 m of street
            bool ring = kind == LgApart; float acc = 0f, since = 1e6f; lgBayRun = (int)(lgH >> 26 & 3u);
            float Up(int part) { int pat = (part + (int)(lgH >> 5 & 7u)) % (kind == LgPlant ? 2 : 3); return kind == LgPlant ? (pat == 0 ? 0.35f : 1.0f) : pat == 0 ? 0.35f : pat == 1 ? 1.15f : 0.75f; }
            bool Door(float l, bool street) { bool dr = street && l >= 4.4f && since + l * 0.5f >= 30f; since = dr ? l * 0.5f : since + l; return dr; }
            poly.Clear();
            for (int i = 0; i < n0; i++)
            {
                Vector2 a = lgSrc[i], c = lgSrc[(i + 1) % n0], d = c - a; float L = d.magnitude;
                Vector2 u = L > 0.01f ? d / L : Vector2.right, n = new Vector2(u.y, -u.x);
                bool street = (lgRun[i] >= LgMinM || (ring && L >= 3.2f)) && LgOnStreet(map, a, c, n), brk = lgRun[i] >= LgMinM && street;
                if (ring && acc >= 14f) { var pd = a - lgSrc[(i + n0 - 1) % n0]; if (pd.x * d.y - pd.y * d.x < 0f) { part0++; acc = 0f; } }
                // the plan is deep enough behind it for a part to step back
                for (int k = 1; k <= 5 && brk; k++) brk = PolyContains(lgSrc, a + u * (L * k / 6f) - n * (L < 30f ? 4f : 6.5f));
                if (!brk)
                {
                    poly.Add(a); acc += L;
                    lgE.Add(ring ? new LgEdge { role = (byte)(street ? 3 : 0), part = (sbyte)(part0 & 63), up = Up(part0), door = Door(L, street) } : new LgEdge { role = 0, part = -1 });
                    continue;
                }
                any = true; LgFronts++;
                uint h = Sb4Hash((a + c) * 0.5f, 1301u);
                // (round 15) a wall of a front that jogs already is one part, or two of one plane; a straight one three and more
                int np = L >= LgMinM ? Mathf.Max(3, Mathf.RoundToInt(L / LgPartM)) : L >= 34f ? 2 : 1;
                float back = kind == LgPlant ? 0.7f : 0.9f + 0.25f * ((h >> 3) & 1u);
                float s0 = 0f, off = 0f;
                for (int k = 0; k < np; k++)
                {
                    // widths a little uneven, whole in sum; the ends at the plan's corners
                    float s1 = k == np - 1 ? L : L * (k + 1) / np + ((Sb4Hash((a + c) * 0.5f, 1303u + (uint)k) & 255u) / 255f - 0.5f) * Mathf.Min(5f, L / np * 0.22f);
                    float o = k == 0 || k == np - 1 ? 0f : (k & 1) == 1 ? -back : (np & 1) == 0 && k == np - 2 ? -back * 0.45f : 0f;
                    if (k > 0 && Mathf.Abs(o - off) > 0.02f)
                    {
                        poly.Add(a + u * s0 + n * off);
                        int pr = part0 + (o > off ? k : k - 1);
                        lgE.Add(new LgEdge { role = 2, part = (sbyte)(pr & 63), up = ring ? Up(pr) : 0f });
                    }
                    poly.Add(a + u * s0 + n * o);
                    // the parapets: never two alike side by side
                    lgE.Add(new LgEdge { role = 1, part = (sbyte)((part0 + k) & 63), off = o, up = Up(part0 + k), down = k > 0, door = !ring || Door(s1 - s0, true) });
                    LgPartsN++; acc = k == 0 ? acc + s1 - s0 : s1 - s0; s0 = s1; off = o;
                }
                part0 += ring ? np - 1 : np;
            }
            if (!any) { poly.Clear(); poly.AddRange(lgSrc); return false; }
            lgKind = kind; LgBuildings++;
            lgBaseLook = facLook; lgBaseTint = Bucket.Tint;
            // flats: brick below, never glass from the ground up, nor (round 15) the old tenement and shingle of a northern street: Charlotte's
            // blocks of flats are red and tan brick with render over it. (round 17: the two walls with curtains in their windows; the pack's dark red
            // brick is an office, its ceiling lights on by day, and at night it swallowed the street lamps)
            if (kind == LgApart)
            {
                int bl = ((lgH >> 21) & 3u) < 3u ? LookRedSash : LookTanBrick;
                lgBaseLook = bl; lgBaseTint = LgTint(bl, LookPalette[bl][(int)((lgH >> 4) & 1u)] * 1.06f, true);
            }
            if (kind == LgApart) lgBaseTint.a |= FacadeHomeBit;   // (lit as homes, not as an office floor)
            return true;
        }

        static float[] lgRun = new float[64];
        /// <summary>(round 15) How long the FRONT is that each wall of the plan belongs to: the walls that look the same way (15 degrees) and
        /// stand within 9 m of its line, one after another round the plan with nothing but jogs (3 m and less, or walls across) between
        /// them. A block of 150 m whose plan steps every 25 m is as long a front as a straight one (the owner's slide 19: ten walls of 9 to
        /// 37 m). A wall under 8 m counts and stays as it is: 0.</summary>
        static void LgRuns(int n)
        {
            if (lgRun.Length < n) lgRun = new float[n + 32];
            for (int i = 0; i < n; i++)
            {
                lgRun[i] = 0f;
                Vector2 a = lgSrc[i], d = lgSrc[(i + 1) % n] - a; float L = d.magnitude;
                if (L < 8f) continue;
                d /= L; var nn = new Vector2(d.y, -d.x); float sum = L;
                for (int dir = -1; dir <= 1; dir += 2)
                {
                    float gap = 0f;
                    for (int k = 1; k < n; k++)
                    {
                        int j = ((i + dir * k) % n + n) % n; Vector2 p = lgSrc[j], e = lgSrc[(j + 1) % n] - p; float l = e.magnitude;
                        if (l < 0.01f) continue;
                        if (Mathf.Abs(Vector2.Dot(p + e * 0.5f - a, nn)) > 9f) break;
                        if (Vector2.Dot(e / l, d) > 0.966f) { sum += l; gap = 0f; }
                        else { gap += l; if (gap > 14f) break; }
                    }
                }
                lgRun[i] = sum;
            }
        }

        /// <summary>(round 15) The window bays in one repeat of each facade look (13, the loft, is one window with its piers).</summary>
        static readonly byte[] LookBaysOf = { 8, 8, 8, 3, 3, 8, 8, 1, 3, 3, 4, 6, 4, 1, 4, 4 };
        /// <summary>How often a facade look repeats along a wall. As before: whole repeats, at least one, so a return of 3 m had the six windows of
        /// 13 m squeezed into it (slivers 0.3 m wide all over the steps of slide 19). With letter l a wall under two and a half repeats takes
        /// whole BAYS: each window its own width, within a fifth or so.</summary>
        static float FacadeReps(float wallM, int look)
        {
            if (lgReps > 0f) return lgReps;
            float uM = FacadeLooks[look].uM; int b = LookBaysOf[look & 15];
            if (!SmallBldg3Long || !SmallBldg2On || b < 2 || wallM > uM * 2.5f) return Mathf.Max(1f, Mathf.Round(wallM / uM));
            return Mathf.Max(1f, Mathf.Round(wallM * b / uM)) / b;
        }

        // (round 17) A WALL IN ITS OWN WINDOWS: as many whole bays as it holds, each at its own width, and plain brick of the same picture left over at
        // the two ends; a wall with no room for a window is plain brick all over, so a corner's brick runs round it.
        static float lgReps, lgU0, lgM, lgBw;
        static int lgN, lgBayRun;
        /// <summary>A strip of each look with nothing in it but wall, over the full height (U0, U1 of a repeat; read off the atlas's night mask).</summary>
        static readonly Vector2[] LookPier =
        {
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0.632f, 0.688f), new Vector2(0.290f, 0.390f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(0.268f, 0.412f), new Vector2(0.258f, 0.398f), new Vector2(0.190f, 0.272f), new Vector2(0.142f, 0.218f), new Vector2(0.182f, 0.326f), new Vector2(0.945f, 1.055f), new Vector2(0.713f, 0.795f), new Vector2(0.220f, 0.288f),
        };
        static void LgWall(TileMeshes tm, Vector2 a, Vector2 c, float y0, float y1, Vector2 n)
        {
            float L = Vector2.Distance(a, c); var lk = FacadeLooks[facLook]; int b = LookBaysOf[facLook & 15];
            if (y1 - y0 < 0.02f) return;
            if (facLook <= LookTeal || b < 2) { EmitFacadeQuad(tm, Slot.FacadeGlass, a, c, y0, y1, n); lgM = 0f; lgN = Mathf.Max(1, Mathf.RoundToInt(L / 3f)); lgBw = L / lgN; return; }
            float bay = lk.uM / b; int N = Mathf.FloorToInt(L / bay + 0.18f);
            float w = Mathf.Min(N * bay, L), m = (L - w) * 0.5f; if (m < 0.06f || (proxyBuild && N > 0)) { m = 0f; w = L; }
            lgM = m; lgN = N; lgBw = N > 0 ? w / N : 0f;
            if (N > 0)
            {
                Vector2 u = (c - a) / L;
                // (its place in the row of repeats is the wall's own: every short wall of a front had the same windows lit)
                lgReps = N / (float)b; lgU0 = (Sb4Hash((a + c) * 0.5f, 1307u) >> 5) & 31u;
                try { EmitFacadeQuad(tm, Slot.FacadeGlass, a + u * m, c - u * m, y0, y1, n); } finally { lgReps = 0f; lgU0 = 0f; }
                if (m > 0f) { LgStrip(0f, m, y0, y1); LgStrip(L - m, L, y0, y1); }
            }
            else LgStrip(0f, L, y0, y1);
        }
        /// <summary>Plain wall of the look being drawn, in the frame of <see cref="LgFrame"/>. In a tall block's far copy one pier is drawn out over it
        /// (951 m and more away, a pier is a pixel there).</summary>
        static void LgStrip(float s0, float s1, float y0, float y1)
        {
            var lk = FacadeLooks[facLook]; var p = LookPier[facLook & 15]; float rep = facFloorH * lk.floors, pw = (p.y - p.x) * lk.uM;
            int k = skylineBuild && !proxyBuild ? 1 : Mathf.Max(1, Mathf.CeilToInt((s1 - s0) / pw - 0.03f)), ny = PanelCount(y1 - y0); float st = (s1 - s0) / k; bool on = Bucket.FacOn; Bucket.FacOn = false;
            for (int i = 0; i < k; i++)
            {
                float ua = p.x, ub = Mathf.Min(p.y, p.x + st / lk.uM); if ((i & 1) == 1) { float t = ua; ua = ub; ub = t; }
                for (int j = 0; j < ny; j++)
                {
                    float ya = Mathf.Lerp(y0, y1, (float)j / ny), yb = Mathf.Lerp(y0, y1, (float)(j + 1) / ny);
                    GfBk.Wall(GP(s0 + i * st, 0f, 0f), GP(s0 + (i + 1) * st, 0f, 0f), ya, yb, gfN, ua, ub, (ya - facBase) / rep, (yb - facBase) / rep);
                }
            }
            Bucket.FacOn = on;
        }

        static Color32 LgTint(int look, Vector3 k, bool home) => new Color32(TintR(k.x, look), TintByte(k.y), TintByte(k.z), (byte)((look & 7) * 32 + (home ? FacadeHomeBit : 0)));

        static readonly Vector3[] LgLight = { new Vector3(1.55f, 1.55f, 1.52f), new Vector3(1.42f, 1.32f, 1.12f), new Vector3(1.20f, 1.24f, 1.28f), new Vector3(1.48f, 1.44f, 1.30f) };
        static readonly Vector3[] LgDeep = { new Vector3(0.52f, 0.55f, 0.60f), new Vector3(0.50f, 0.62f, 0.82f), new Vector3(0.62f, 0.70f, 0.52f), new Vector3(1.05f, 0.62f, 0.40f), new Vector3(0.70f, 0.52f, 0.46f) };
        static readonly int[] LgBricks = { LookBrick, LookRedSash, LookMottled, LookTanBrick, LookDecoBrick };

        /// <summary>The walls of part <paramref name="k"/>: the building's own on every other one, a second and a third between.</summary>
        static void LgLook(int k)
        {
            int q = k < 0 ? 0 : (k + (int)((lgH >> 9) & 1u)) & 3, look = lgBaseLook; var t = lgBaseTint;
            if (k >= 0 && lgKind == LgApart)
            {
                if (q == 1) { look = LookApartment; t = LgTint(look, LgLight[(int)((lgH >> 11) % 4u)], true); }
                else if (q == 3) { look = LookApartment; t = LgTint(look, LgDeep[(int)((lgH >> 14) % 5u)], true); }
            }
            else if (q == 3 && IsPlainLook(look) && look != LookStone && look != LookApartment)
            {
                look = LgBricks[(int)((lgH >> 16) % 5u)];
                t = LgTint(look, LookPalette[look][0], (lgBaseTint.a & FacadeHomeBit) != 0);
            }
            else if (q == 1 || q == 3)
            {
                // the same walls a shade darker or lighter
                float m = q == 1 ? 0.80f : 1.16f;
                t = new Color32((byte)((Mathf.Min(254, Mathf.RoundToInt((t.r & 0xFE) * m)) & 0xFE) | (t.r & 1)), (byte)Mathf.Min(255, Mathf.RoundToInt(t.g * m)), (byte)Mathf.Min(255, Mathf.RoundToInt(t.b * m)), t.a);
            }
            facLook = look; Bucket.Tint = t;
            FacadeStructure(look, 0, lgH, 12f);
        }

        static void LgFrame(TileMeshes tm, CityMap map, Vector2 a, Vector2 c, Vector2 n) { gfTm = tm; gfMap = map; gfA = a; gfLen = Vector2.Distance(a, c); gfD = (c - a) / gfLen; gfN = n; gfDarkUv = false; }

        static readonly Vector3 LgIron = new Vector3(0.42f, 0.43f, 0.46f), LgStoneK = new Vector3(1.02f, 0.99f, 0.93f), LgStepK = new Vector3(1.10f, 1.08f, 1.02f);

        /// <summary>One wall of a long building: its body, its parapet and coping, and (a part's front, in a tile) its entrance and what hangs on it.</summary>
        static void LongWall(TileMeshes tm, CityMap map, int i, Vector2 a, Vector2 c, float y0, float top, Vector2 n, float floor)
        {
            float L = Vector2.Distance(a, c); lgTopNow = top;
            if (L < 0.05f || i >= lgE.Count) return;
            var e = lgE[i]; bool far = proxyBuild || skylineBuild;
            var keep = Bucket.Tint; bool keepOn = Bucket.FacOn, keepNc = Bucket.NoCollide; int keepLook = facLook, keepScheme = facScheme;
            try
            {
                gfUvFoot = facBase;
                if (lgKind == LgPlant) { LgPlantWall(tm, map, e, a, c, y0, top, n, floor); return; }
                bool flats = lgKind == LgApart, street = e.role == 1 || e.role == 3;
                if (flats) { gfPartsBits = FacadeHomeBit; gfV0 = facBase; }   // (its stone and metal take the night's wash with the brick they sit on)
                if (FloorFixOn) { LgLook(-1); y0 = PlinthBelowFloor(map, tm, a, c, n, y0, floor); }
                // the ground storey of a flats' rendered part in the building's own brick
                float y = y0, g1 = floor + facFloorH;
                LgFrame(tm, map, a, c, n);
                LgLook(flats || e.role != 0 ? e.part : -1);
                bool own = flats && facLook != lgBaseLook && top > g1 + 2f; float s = float.NaN;
                if (own) { LgLook(-1); if (g1 > y + 0.05f) { LgWall(tm, a, c, y, g1, n); if (lgN > 0) s = lgM + (lgN / 2 + 0.5f) * lgBw; y = g1; } LgLook(e.part); }
                LgWall(tm, a, c, y, top, n);
                int nb = lgN; float bm = lgM, bw = lgBw;
                if (float.IsNaN(s)) s = nb > 0 ? bm + (nb / 2 + 0.5f) * bw : L * 0.5f;
                LgParapet(e, L, top, flats, far);
                bool tower = flats && e.door && e.role == 1 && ((e.part + (int)((lgH >> 6) & 1u)) & 1) == 0 && L > 15f;
                if (far) { if (tower && skylineBuild && !proxyBuild) LgTower(s, floor, top, e.up); return; }   // (its stair tower stands over the roof: seen from afar)
                Bucket.NoCollide = true;
                if (own) { GfStone(LgStoneK); GfBox(0f, L, 0f, 0.07f, g1 - 0.12f, g1 + 0.12f, 1 | 16 | 32); }
                if (flats) LgBase(map, L, floor);
                if (!street) return;
                if (e.role == 1) { LgFoot(map, L, e.off); if (e.down) LgSpout(0.10f, floor, top); }
                if (tower) { LgTower(s, floor, top, e.up); LgTowers++; }
                if (e.door)
                {
                    if (flats && !tower) LgPortal(map, s, floor);
                    LgEntrance(map, s, floor, tower ? LgTowerOut : 0f);
                }
                LgLook(e.part);
                if (flats) { LgBalconyStacks(L, nb, bm, bw, e.door ? s : float.NaN, floor, top, tower); lgBayRun += nb; }
            }
            finally { Bucket.Tint = keep; Bucket.FacOn = keepOn; Bucket.NoCollide = keepNc; facLook = keepLook; facScheme = keepScheme; gfDarkUv = false; gfPartsBits = 0; gfV0 = 0f; gfUvFoot = float.NaN; }
        }

        /// <summary>The wall colour being drawn, as column 7's stone.</summary>
        static Vector3 LgStoneOfWall()
        {
            var t = Bucket.Tint; var k = Vector3.Scale(new Vector3(t.r & 0xFE, t.g, t.b) / 127.5f, FacadeLooks[facLook].meanLin) * 2f;
            float m = Mathf.Max(k.x, Mathf.Max(k.y, k.z)); return m > 1.9f ? k * (1.9f / m) : k;
        }

        /// <summary>A part's own parapet over the roof (its face, its ends and back) and the coping along it.</summary>
        static void LgParapet(LgEdge e, float L, float top, bool metal, bool far)
        {
            float T = top + e.up; bool own = e.up > 0.05f;
            if (own)
            {
                if (facLook > LookTeal && LookBaysOf[facLook & 15] > 1) LgStrip(0f, L, top, T); else { GfStone(LgStoneOfWall()); GfFront(0f, L, 0f, top, T); }
                GfStone(LgStoneOfWall());
                GfBox(0f, L, -0.32f, 0f, top - 0.02f, T, far ? 2 : 2 | 4 | 8);
            }
            bool nc = Bucket.NoCollide; Bucket.NoCollide = true;
            if (metal) GfMetal(new Vector3(0.50f, 0.52f, 0.55f)); else GfStone(LgStoneK);
            float tall = metal ? 0.22f : 0.38f, deep = metal ? 0.07f : 0.13f;
            GfBox(e.role == 2 ? 0f : -deep, e.role == 2 ? L : L + deep, own ? -0.32f : -0.05f, deep, T - tall, T + 0.05f, own && !far ? 1 | 2 | 4 | 8 | 16 | 32 : 1 | 16);
            Bucket.NoCollide = nc;
        }

        /// <summary>(round 17) The flats' base course: stone or dark brick from the ground to the sill of the lowest windows, 6 cm out.</summary>
        static Vector3 LgBaseK => ((lgH >> 19) & 1u) == 0u ? new Vector3(0.80f, 0.77f, 0.70f) : new Vector3(0.46f, 0.40f, 0.37f);
        static void LgBase(CityMap map, float L, float floor)
        {
            if (L < 0.3f) return;
            float lo = float.PositiveInfinity, hi = float.NegativeInfinity; int k = Mathf.Max(2, Mathf.CeilToInt(L / 3f));
            for (int j = 0; j <= k; j++) { var p = GW(L * j / k, 0.4f); float g = LatticeY(map, p.x, p.y); lo = Mathf.Min(lo, g); hi = Mathf.Max(hi, g); }
            float fh = Mathf.Max(facFloorH, 2.6f), T = floor + Mathf.Floor((hi + 0.35f - floor) / fh) * fh + 0.145f * fh;
            if (T < lo + 0.15f) return;   // (the ground stands over the sills all along)
            GfStone(LgBaseK);
            GfBox(-0.06f, L + 0.06f, 0f, 0.06f, lo - 0.35f, T, 1 | 4 | 8 | 16);
        }

        /// <summary>(round 17) The stone frame round a flats' entrance: it covers the window bay the doors take.</summary>
        static void LgPortal(CityMap map, float s, float floor)
        {
            var p = GW(s, 0.8f); float g = LatticeY(map, p.x, p.y), F = Mathf.Max(floor, g + 0.03f); if (F - g > 1.25f) F = g + 0.03f;
            float fh = Mathf.Max(facFloorH, 2.6f), T = F + 3.35f, w0 = floor + Mathf.Floor((T - floor) / fh) * fh;
            if (T > w0 + 0.12f * fh && T < w0 + 0.86f * fh) T = w0 + 0.86f * fh;   // (never through the middle of a window)
            if (T > lgTopNow - 0.3f) return;
            GfStone(LgBaseK);
            GfBox(s - 1.62f, s + 1.62f, 0f, 0.085f, g - 0.35f, T, 1 | 4 | 8 | 16);
        }

        /// <summary>The ground a part that steps back leaves before it: a strip of paving on the drawn ground, to the line the others stand on.</summary>
        static void LgFoot(CityMap map, float L, float off)
        {
            if (off > -0.05f) return;
            GfStone(new Vector3(0.95f, 0.93f, 0.88f));
            int n = Mathf.Max(1, Mathf.CeilToInt(L / 3f)); float d = -off + 0.12f;
            float Y(float s, float o) { var p = GW(s, o); return LatticeY(map, p.x, p.y) + 0.035f; }
            for (int k = 0; k < n; k++)
            {
                float s0 = L * k / n, s1 = L * (k + 1) / n;
                GfUv(s0, s1, 0f, d, out float u0, out float u1, out float v0, out float v1);
                GfBk.Up(GP(s0, 0f, Y(s0, 0f)), GP(s1, 0f, Y(s1, 0f)), GP(s1, d, Y(s1, d)), GP(s0, d, Y(s0, d)), new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, v1), new Vector2(u0, v1));
            }
        }

        /// <summary>A downspout in the break: its box head under the coping, its pipe to the ground.</summary>
        static void LgSpout(float s, float floor, float top)
        {
            GfMetal(LgIron);
            GfBox(s, s + 0.11f, 0f, 0.11f, floor - 0.2f, top - 0.55f, 1 | 4 | 8);
            GfBox(s - 0.08f, s + 0.19f, 0f, 0.20f, top - 0.55f, top - 0.22f, 1 | 4 | 8 | 32);
        }

        /// <summary>Is the ground before the door free for <paramref name="reach"/> m (no street, no walk, no other building)?</summary>
        static bool LgFree(CityMap map, float s, float half, float o0, float reach)
        {
            for (int k = -1; k <= 1; k++)
            {
                Vector2 p = GW(s + half * k, o0 + reach);
                if (map.NearestRoadPoint(p, 30f, false, out int ei, out _, out float d) && d < map.edges[ei].width * 0.5f + 1.9f) return false;
                if (!map.FootprintClear(p + gfN * 0.4f, 0.3f)) return false;
            }
            return true;
        }

        /// <summary>An entrance: a glazed pair of doors in a frame, a flat canopy on it with its lamp, and as many steps as the floor stands over
        /// the drawn ground. <paramref name="o"/>: how far out its wall stands.</summary>
        static void LgEntrance(CityMap map, float s, float floor, float o)
        {
            var p = GW(s, o + 0.8f); float g = LatticeY(map, p.x, p.y);
            float F = Mathf.Max(floor, g + 0.03f);
            // (round 15: a block of 130 m on a slope has its lowest flats a storey under the floor its plan is laid from: no door on the whole
            // of N Tryon Street. There the lobby is at the walk)
            if (F - g > 1.25f) F = g + 0.03f;
            if (F + 3.3f > lgTopNow) return;
            GfMetal(LgIron);
            GfBox(s - 1.25f, s + 1.25f, o, o + 0.10f, F, F + 2.75f, 1 | 4 | 8 | 16);
            var gk = new Vector3(1.20f, 1.32f, 1.50f);
            GfGlass(s - 1.13f, s - 0.03f, o + 0.115f, F + 0.08f, F + 2.62f, LookBlue, gk, 1f, 1.1f);
            GfGlass(s + 0.03f, s + 1.13f, o + 0.115f, F + 0.08f, F + 2.62f, LookBlue, gk, 1f, 1.1f);
            GfMetal(new Vector3(0.95f, 0.96f, 0.98f));
            GfBox(s - 0.16f, s - 0.12f, o + 0.115f, o + 0.18f, F + 0.85f, F + 1.45f, 1 | 4 | 8);
            GfBox(s + 0.12f, s + 0.16f, o + 0.115f, o + 0.18f, F + 0.85f, F + 1.45f, 1 | 4 | 8);
            LgEntrances++;
            if (!LgFree(map, s, 1.6f, o, 0.9f)) return;
            float reach = LgFree(map, s, 1.9f, o, 1.7f) ? 1.6f : 0.9f;
            GfMetal(new Vector3(0.50f, 0.52f, 0.55f));
            GfBox(s - 1.9f, s + 1.9f, o, o + reach, F + 2.95f, F + 3.17f, 1 | 4 | 8 | 16 | 32);
            if (lgEntr++ < 6)
            {
                var at = GP(s, o + reach * 0.55f, F + 2.90f);
                gfTm.lamps.Add(new Lamp { foot = new Vector3(at.x, F, at.z), head = at, height = 2.90f, kind = LampDeck, breakaway = true });
            }
            // the landing and its steps
            float rise = F - g, land = Mathf.Min(1.5f, reach + 0.3f);
            GfStone(LgStepK);
            GfBox(s - 1.5f, s + 1.5f, o + 0.02f, o + land, g - 0.35f, F - 0.005f, 1 | 4 | 8 | 16);
            int ns = rise > 0.20f ? Mathf.Clamp(Mathf.CeilToInt(rise / 0.17f) - 1, 1, 7) : 0;
            if (ns > 0 && LgFree(map, s, 1.5f, o, land + ns * 0.30f))
                for (int k = 1; k <= ns; k++) GfBox(s - 1.5f, s + 1.5f, o + land + (k - 1) * 0.30f, o + land + k * 0.30f, g - 0.35f, F - rise * k / (ns + 1f), 1 | 4 | 8 | 16);
        }

        static float lgTopNow;
        const float LgTowerOut = 0.62f;
        /// <summary>A stair tower: a 5 m bay standing 0.6 m out and over the roof, a strip of glass up it over the entrance.</summary>
        static void LgTower(float s, float floor, float top, float up)
        {
            const float hw = 2.5f, D = LgTowerOut;
            float T = top + Mathf.Max(up, 0.4f) + 1.3f;
            bool nc = Bucket.NoCollide; Bucket.NoCollide = false;
            GfStone(((lgH >> 18) & 1u) == 0u ? LgDeep[(int)((lgH >> 14) % 5u)] * 0.9f : new Vector3(1.10f, 1.08f, 1.02f));
            GfBox(s - hw, s + hw, 0f, D, floor - 1.2f, T, 1 | 4 | 8);
            GfBox(s - hw, s + hw, -2.6f, D, top - 0.02f, T, 2 | 16);
            GfSide(s - hw, -2.6f, 0f, top - 0.02f, T, -1); GfSide(s + hw, -2.6f, 0f, top - 0.02f, T, 1);
            Bucket.NoCollide = nc;
            GfMetal(new Vector3(0.50f, 0.52f, 0.55f));
            GfBox(s - hw - 0.06f, s + hw + 0.06f, -2.66f, D + 0.06f, T - 0.20f, T + 0.05f, 1 | 2 | 4 | 8 | 16 | 32);
            float g0 = floor + 3.5f, g1 = T - 0.75f;
            if (g1 - g0 < 1.5f) return;
            GfMetal(LgIron);
            GfBox(s - 1.32f, s + 1.32f, D, D + 0.07f, g0 - 0.1f, g1 + 0.1f, 1 | 4 | 8 | 16 | 32);
            GfGlass(s - 1.22f, s + 1.22f, D + 0.085f, g0, g1, LookSilver, new Vector3(0.80f, 0.86f, 0.92f), Mathf.Max(1f, Mathf.Round((g1 - g0) / 1.6f)), 1.2f);
        }

        /// <summary>A stack of balconies on every third window bay of the front (counted on from wall to wall), clear of its door.</summary>
        static void LgBalconyStacks(float L, int bays, float bm, float bw, float mid, float floor, float top, bool tower)
        {
            float fh = facFloorH; int n = Mathf.RoundToInt((top - floor) / Mathf.Max(fh, 2.6f));
            if (n < 2 || bays < 1) return;
            float W = Mathf.Clamp(bw - 0.2f, 2.2f, 3.4f), clear = tower ? 2.9f : 1.5f;
            bool solid = ((lgH >> 23) & 1u) == 0u;
            for (int b = 0; b < bays; b++)
            {
                if ((lgBayRun + b) % 3 != 1) continue;
                float s = bm + (b + 0.5f) * bw;
                if (Mathf.Abs(s - mid) < clear + W * 0.5f || s - W * 0.5f < 0.12f || s + W * 0.5f > L - 0.12f) continue;
                for (int j = 1; j < n; j++)
                {
                    float y = floor + j * fh;
                    if (y + 2.4f > top) break;
                    // the door behind it, lit as a home's
                    GfMetal(new Vector3(1.05f, 1.05f, 1.04f)); GfFront(s - 1.02f, s + 1.02f, 0.03f, y + 0.02f, y + 2.22f);
                    LgHomeGlass(s - 0.94f, s + 0.94f, 0.045f, y + 0.08f, y + 2.14f);
                    GfStone(LgStoneK);
                    GfBox(s - W * 0.5f, s + W * 0.5f, 0f, 1.35f, y - 0.17f, y, 1 | 4 | 8 | 16 | 32);
                    GfMetal(solid ? new Vector3(0.62f, 0.64f, 0.68f) : LgIron);
                    float r0 = y + 0.10f, r1 = y + 1.02f, x0 = s - W * 0.5f + 0.03f, x1 = s + W * 0.5f - 0.03f;
                    if (solid)
                    {
                        GfFront(x0, x1, 1.32f, r0, r1); GfFront(x0, x1, 1.30f, r0, r1, true);
                        GfSide(x0, 0f, 1.32f, r0, r1, -1); GfSide(x1, 0f, 1.32f, r0, r1, 1);
                    }
                    else
                    {
                        GfBox(x0, x1, 1.28f, 1.33f, r1 - 0.06f, r1, 1 | 2 | 16); GfBox(x0, x1, 1.28f, 1.33f, r0, r0 + 0.05f, 1);
                        GfSide(x0, 0f, 1.33f, r1 - 0.06f, r1, -1); GfSide(x1, 0f, 1.33f, r1 - 0.06f, r1, 1);
                        int np = Mathf.RoundToInt((x1 - x0) / 0.32f);
                        for (int k = 0; k <= np; k++) { float x = Mathf.Lerp(x0, x1 - 0.045f, k / (float)np); GfFront(x, x + 0.045f, 1.305f, r0, r1); }
                    }
                    LgBalconies++;
                }
            }
        }

        static void LgHomeGlass(float s0, float s1, float o, float y0, float y1)
        {
            var keep = Bucket.Tint; var k = new Vector3(1.15f, 1.25f, 1.40f); var lk = FacadeLooks[LookBlue];
            Bucket.Tint = new Color32(TintR(k.x, LookBlue), TintByte(k.y), TintByte(k.z), (byte)((LookBlue & 7) * 32 + FacadeHomeBit)); Bucket.FacOn = false;
            float ub = 2f / 8f, fl = 1f / lk.floors;
            GfBk.Wall(GP(s0, o, 0f), GP(s1, o, 0f), y0, y1, gfN, 0f, ub, fl, fl * 2f);
            Bucket.Tint = keep;
        }

        // =====================================================================
        //  A PLANT: one tall storey, brick piers, steel windows
        // =====================================================================
        const float LgBayM = 5.4f;
        static void LgPlantWall(TileMeshes tm, CityMap map, LgEdge e, Vector2 a, Vector2 c, float y0, float top, Vector2 n, float floor)
        {
            float L = Vector2.Distance(a, c); bool far = proxyBuild, brick = !far && HmReady();
            int kind = ((lgH >> 7) & 3u) == 0u ? HmNew : HmOld;
            var pal = kind == HmOld ? HmOldTints : HmNewTints; Vector3 bk = pal[(int)((lgH >> 9) % (uint)pal.Length)] * 1.25f;
            if (e.role != 0 && (e.part & 1) == 1) bk *= 0.86f;   // the parts: two shades of one brick
            void Brick() { Bucket.FacOn = false; if (brick) Bucket.Tint = HmTint(bk); else GfStone(KdFarBrick(kind, bk)); }
            LgFrame(tm, map, a, c, n);
            float T = top + (e.role == 1 ? e.up : 0.35f);
            Brick();
            if (brick) HmPlain(tm, kind, a, c, y0, T, n, floor, 0f); else GfFront(0f, L, 0f, y0, T);
            if (!far) { if (brick) HmPlain(tm, kind, c - n * 0.32f, a - n * 0.32f, top - 0.02f, T, -n, floor, 0f); else GfFront(0f, L, -0.32f, top - 0.02f, T, true); }
            bool nc = Bucket.NoCollide; Bucket.NoCollide = true;
            GfStone(LgStoneK * 0.92f);
            GfBox(e.role == 2 ? 0f : -0.04f, e.role == 2 ? L : L + 0.04f, -0.34f, 0.07f, T - 0.16f, T + 0.04f, e.role == 1 && !far ? 1 | 2 | 4 | 8 | 16 | 32 : 1 | 16);
            int nb = Mathf.Max(1, Mathf.RoundToInt(L / LgBayM)); float bw = L / nb;
            float sill = floor + 1.15f, head = Mathf.Min(sill + 3.7f, top - 0.95f);
            if (e.role == 2 || L < 3.6f || head - sill < 1.2f) { Bucket.NoCollide = nc; return; }
            int door = e.role == 1 ? nb / 2 : -1, load = e.role == 1 && nb >= 4 && ((lgH >> (12 + (e.part & 7))) & 1u) == 0u ? (((lgH >> 20) & 1u) == 0u ? 0 : nb - 1) : -1;
            var frame = ((lgH >> 24) & 1u) == 0u ? new Vector3(0.36f, 0.40f, 0.42f) : new Vector3(0.95f, 0.96f, 0.95f);
            for (int i = 0; i < nb; i++)
            {
                float m = (i + 0.5f) * bw, hw = Mathf.Min(bw * 0.5f - 0.75f, 1.9f);
                if (hw < 0.5f) continue;
                if (i == door && !far) { LgEntrance(map, m, floor, 0f); if (floor + 3.6f < head - 0.8f) LgSteel(m, hw, floor + 3.6f, head, frame, far); continue; }
                if (i == load && !far)
                {
                    var p = GW(m, 1f); float F = Mathf.Max(floor, LatticeY(map, p.x, p.y) + 0.02f), H = Mathf.Min(F + 3.6f, top - 0.8f);
                    if (H - F > 2.4f)
                    {
                        GfMetal(LgIron); GfBox(m - 1.8f, m + 1.8f, 0f, 0.09f, F - 0.1f, H + 0.18f, 1 | 4 | 8 | 16);
                        GfMetal(new Vector3(0.80f, 0.82f, 0.86f)); GfFront(m - 1.62f, m + 1.62f, 0.10f, F, H);
                        LgLoading++; Sb15VanAt(GW(m, 0f), n); continue;
                    }
                }
                LgSteel(m, hw, sill, head, frame, far);
                if (!far && e.role == 1 && Mathf.Abs(i - door) >= 1 && i != load) Sb15CarAlong(GW(m, 0f), n);   // (round 15) the staff's cars along the wall
            }
            if (!far)
            {
                Brick();
                float pt = T - 0.55f;
                for (int i = 0; i <= nb; i++)
                {
                    float s0 = Mathf.Clamp(i * bw - 0.32f, 0f, L - 0.64f);
                    if (brick)
                    {
                        Vector2 p0 = GW(s0, 0f), p1 = GW(s0 + 0.64f, 0f), q0 = GW(s0, 0.30f), q1 = GW(s0 + 0.64f, 0.30f);
                        HmPlain(tm, kind, q0, q1, y0, pt, n, floor, s0); HmPlain(tm, kind, p0, q0, y0, pt, -gfD, floor, 0f); HmPlain(tm, kind, q1, p1, y0, pt, gfD, floor, 0f);
                    }
                    else GfBox(s0, s0 + 0.64f, 0f, 0.30f, y0, pt, 1 | 4 | 8);
                    LgPiers++;
                }
                GfStone(LgStoneK * 0.92f);
                for (int i = 0; i <= nb; i++) { float s0 = Mathf.Clamp(i * bw - 0.32f, 0f, L - 0.64f); GfBox(s0 - 0.03f, s0 + 0.67f, 0f, 0.34f, pt, pt + 0.13f, 1 | 4 | 8 | 16 | 32); }
                if (e.role == 1)
                {
                    LgFoot(map, L, e.off); if (e.down) LgSpout(0.72f, floor, top);
                    for (int i = 0; i <= nb; i++) if (i == door || (load == 0 && i == 1) || (load > 0 && i == load)) LgWallPack(map, Mathf.Clamp(i * bw, 0.3f, L - 0.3f), 0.30f, floor, pt - 0.45f);   // on the pier beside each door
                }
            }
            Bucket.NoCollide = nc;
        }

        /// <summary>(round 18) A wall lamp of a plant or a gate: a sodium wall pack, its light and its halo the lamp's own (nothing stands under it).</summary>
        public const byte LampWall = 6;
        public static int LgWallLamps;
        static void LgWallPack(CityMap map, float s, float o, float floor, float cap)
        {
            var p = GW(s, o + 0.8f); float g = LatticeY(map, p.x, p.y), y = Mathf.Min(Mathf.Max(floor, g) + 4.2f, cap);
            if (y - g < 2.6f) return;
            GfMetal(LgIron); GfBox(s - 0.19f, s + 0.19f, o, o + 0.24f, y, y + 0.26f, 1 | 4 | 8 | 16 | 32);
            GfStone(new Vector3(1.35f, 1.28f, 1.05f)); GfFront(s - 0.15f, s + 0.15f, o + 0.245f, y + 0.03f, y + 0.19f);
            var h = GP(s, o + 0.55f, y);
            gfTm.lamps.Add(new Lamp { foot = new Vector3(h.x, g, h.z), head = h, height = y - g, kind = LampWall, breakaway = true });
            LgWallLamps++;
        }

        /// <summary>A steel factory window: its frame, small panes, a stone sill and lintel.</summary>
        static void LgSteel(float m, float hw, float y0, float y1, Vector3 frame, bool far)
        {
            if (!far)
            {
                GfMetal(frame); GfFront(m - hw - 0.07f, m + hw + 0.07f, 0.02f, y0 - 0.05f, y1 + 0.07f);
                GfStone(LgStoneK); GfBox(m - hw - 0.15f, m + hw + 0.15f, 0f, 0.11f, y0 - 0.20f, y0 - 0.05f, 1 | 4 | 8 | 16);
                GfBox(m - hw - 0.18f, m + hw + 0.18f, 0f, 0.05f, y1 + 0.07f, y1 + 0.30f, 1 | 32);
            }
            // (round 18) the night shift: one window in eight dimly lit, whole (the shader's draw is by the tint, so each window has a shade of its own)
            uint wh = Sb4Hash(GW(m, 0f), 1709u); float w1 = 0.985f + 0.03f * ((wh >> 3 & 7u) / 7f), w2 = 0.985f + 0.03f * ((wh >> 9 & 7u) / 7f), w3 = 0.985f + 0.03f * ((wh >> 15 & 7u) / 7f);
            gfGlassBits = FacadeMetalBit | FacadeHomeBit | FacadeFloodMask;   // (the three together stand for nothing else)
            try { GfGlass(m - hw, m + hw, 0.035f, y0, y1, LookSilver, new Vector3(0.62f * w1, 0.72f * w2, 0.74f * w3), Mathf.Max(2f, Mathf.Round((y1 - y0) / 0.75f)), 0.75f); } finally { gfGlassBits = 0; }
        }
        static byte gfGlassBits, gfPartsBits; static float gfV0;
    }
}
