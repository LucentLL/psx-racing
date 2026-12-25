using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// WHAT THE "SHOPS" REALLY ARE (SMALL BUILDINGS 17, agent BLDGCLT, 2026-12-23, letter k). The map's export made a shop of every building that
    /// says nothing but building=yes, so banks, clinics, storage yards, churches, day care, duplexes and motels all stood with a shop front and a
    /// row of trade signs. charlotte_kinds.bytes (tools/city/kinds.py) has a place and ONE BYTE for each of them: what kind it is, never whose it is.
    /// Each takes a look the city has already:
    ///   1 works, storage, builders' yards   the shed (CityMeshes.LowRise.cs)
    ///   3 church                            the brick nave with its gable, or a hall
    ///   4 school, day care                  low brick
    ///   5 flats, care homes                 the walk-ups (CityMeshes.Flats.cs), or a block of flats
    ///   8 offices, clinics, halls           low brick with windows and one entrance on the street
    ///   9 houses, duplexes, town houses     a house
    ///  10 small public buildings            low brick, no shop front
    ///  11 motels, hotels                    a block of flats' walls, one entrance
    /// </summary>
    public static partial class CityMeshes
    {
        public const string KindsResName = "charlotte_kinds";
        public static bool SmallBldg3Kinds = Sb3Letter('k');
        const byte KdOffice = 8, KdHouse = 9, KdSmall = 10, KdInn = 11;
        static CityMap kindsMap;
        static readonly Dictionary<int, byte> kindsOf = new Dictionary<int, byte>();
        public static string KindsReport = "";
        public static int KdDoors;
        /// <summary>What letter k makes of a footprint (0: nothing).</summary>
        public static byte KindOf(int fi) => kindsOf.TryGetValue(fi, out byte k) ? k : (byte)0;

        // ---- a works shed (kind 1): its loading doors only where a yard is paved before them, and a door in every front
        static bool lrWorks;
        static bool KdWorks(int fi) => SmallBldg3Kinds && KindOf(fi) == 1;
        static bool KdYardBefore(CityMap map, Vector2 a, Vector2 c, Vector2 n)
        {
            for (int k = 1; k <= 3; k++) { var p = Vector2.Lerp(a, c, k * 0.25f) + n * 7f; if (LotsOn && map.lots != null && LotPavementAt(map, p) >= 0) return true; }
            return false;
        }
        /// <summary>A shed's front too short for the office corner (12 m) stood as a bare sheet of metal: a door for people under its small roof and lamp, a window,
        /// and where it fits one drive-in door.</summary>
        static void KdSmallFront(float len, float F, float coping)
        {
            if (len < 3.2f || coping - F < 2.9f) return;
            bool gate = len >= 7.6f && coping - F >= 3.4f, left = lrOfficeEnd == 0;
            float dm = gate ? (left ? 1.45f : len - 1.45f) : len * 0.5f + (len > 5f ? (left ? -1.1f : 1.1f) : 0f);
            Bucket.NoCollide = true;
            GfMetal(new Vector3(1.12f, 1.12f, 1.08f)); GfBox(dm - 0.62f, dm + 0.62f, 0f, 0.08f, F, F + 2.30f, 1 | 4 | 8 | 16);
            gfDarkUv = true; GfDark(KdDoorCols[(lrHash >> 15) % (uint)KdDoorCols.Length]); GfFront(dm - 0.49f, dm + 0.49f, 0.09f, F + 0.02f, F + 2.16f); gfDarkUv = false;   // (round 21) its own colour: a door, not a grey smudge, at 25 m
            GfMetal(lrTrimK); GfBox(dm - 0.95f, dm + 0.95f, 0f, 0.95f, F + 2.55f, F + 2.68f, 1 | 4 | 8 | 16 | 32);
            GfStone(new Vector3(1.10f, 1.08f, 1.02f)); GfBox(dm - 0.9f, dm + 0.9f, 0f, 1.1f, F - 0.30f, F + 0.01f, 1 | 4 | 8 | 16);
            var at = GP(dm, 0.6f, F + 2.5f); gfTm.lamps.Add(new Lamp { foot = new Vector3(at.x, F, at.z), head = at, height = 2.5f, kind = LampWall, breakaway = true });
            if (!gate && len > 5f)
            {
                float wm = len * 0.5f + (left ? 1.2f : -1.2f);
                GfMetal(new Vector3(0.55f, 0.57f, 0.60f)); GfBox(wm - 0.72f, wm + 0.72f, 0f, 0.06f, F + 0.95f, F + 2.20f, 1 | 4 | 8 | 16);
                GfGlass(wm - 0.64f, wm + 0.64f, 0.07f, F + 1.03f, F + 2.12f, LookBlue, new Vector3(1.20f, 1.32f, 1.50f), 1f, 1.28f);
            }
            Bucket.NoCollide = false;
            KdFronts++;
            if (gate) LrDriveIn(left ? len - 2.65f : 2.65f, F, coping);
        }
        public static int KdFronts;
        static readonly Vector3[] KdDoorCols = { new Vector3(0.50f, 1.25f, 0.62f), new Vector3(1.30f, 0.86f, 0.52f), DarkRed };   // green, brown, dark red

        // ---- (round 21) a works' walls: brick, painted block over a brick base or tan block, never the wall of the works next to it; a long wall toward a
        //      street in bays of 6 to 8 m between pilasters, a high window in each
        static int kdMat, kdBays;
        static readonly Dictionary<int, byte> kdWall = new Dictionary<int, byte>();
        static int KdWallOf(int fi) => kdWall.TryGetValue(fi, out byte m) ? m : 1;
        static readonly Vector3[] KdPaint = { new Vector3(1.32f, 1.32f, 1.28f), new Vector3(1.02f, 1.12f, 0.96f), new Vector3(0.94f, 1.03f, 1.14f) };
        static readonly Vector3[] KdTan = { new Vector3(1.42f, 1.17f, 0.82f), new Vector3(1.26f, 1.02f, 0.74f) };
        static void KdWallsPick(CityMap map)
        {
            kdWall.Clear(); var works = new List<int>();
            foreach (var kv in kindsOf) if (kv.Value == LrWork) works.Add(kv.Key);
            works.Sort();
            foreach (int fi in works)
            {
                var c = map.footprints[fi].centre; int m = (int)((LrHash(c, 83) >> 6) % 3u);
                var gap = new float[3]; for (int k = 0; k < 3; k++) gap[k] = 90f;   // to the nearest works that has this wall already (90 m: none that shows beside it)
                foreach (var kv in kdWall)
                {
                    var g = map.footprints[kv.Key]; var f = map.footprints[fi];
                    gap[kv.Value] = Mathf.Min(gap[kv.Value], Mathf.Max(0f, Vector2.Distance(g.centre, c) - 0.5f * (g.hv + f.hv)));
                }
                for (int k = 0; k < 3; k++) if (gap[k] > gap[m] + 0.5f) m = k;
                kdWall[fi] = (byte)m;
            }
        }
        /// <summary>A brick wall's mean colour on its copy for far away (farBrick in HouseWalls.cs): the old brick is browner than the new.</summary>
        static Vector3 KdFarBrick(int kind, Vector3 bk) => Vector3.Scale(bk, kind == HmOld ? new Vector3(0.72f, 0.56f, 0.53f) : new Vector3(0.78f, 0.40f, 0.32f));
        static void KdWorksBody(TileMeshes tm, CityMap map, Vector2 a, Vector2 c, Vector2 n, float len, float y0, float F, float coping, int wi)
        {
            bool real = !proxyBuild && HmReady(); const int kind = HmOld;   // (the new red brick shone orange under its own wall lamp)
            var pal = HmOldTints; Vector3 bk = pal[(int)((lrHash >> 9) % (uint)pal.Length)] * 1.12f;
            Vector3 body = kdMat == 2 ? KdTan[(lrHash >> 13) % (uint)KdTan.Length] : KdPaint[(lrHash >> 13) % (uint)KdPaint.Length];
            void Brick(Vector2 p, Vector2 q, float ya, float yb, Vector2 o, float u)
            {
                Bucket.FacOn = false; Bucket.Tint = HmTint(bk); HmPlain(tm, kind, p, q, ya, yb, o, F, u);
            }
            void Face(float s0, float s1, float ya, float yb) { if (real) Brick(GW(s0, 0f), GW(s1, 0f), ya, yb, n, s0); else { GfStone(KdFarBrick(kind, bk)); GfFront(s0, s1, 0f, ya, yb); } }
            float foot = kdMat == 0 ? coping : Mathf.Min(F + 1.05f, coping - 1.5f);
            Face(0f, len, y0, foot);
            if (kdMat != 0)
            {
                gfGrain = 2f;
                GfStone(body); GfFront(0f, len, 0f, foot, coping - 1.05f);
                GfStone(kdMat == 2 ? new Vector3(0.62f, 0.44f, 0.34f) : lrTrimK * 1.25f); GfFront(0f, len, 0f, coping - 1.05f, coping - 0.55f);
                GfStone(body); GfFront(0f, len, 0f, coping - 0.55f, coping);
                gfGrain = 1f;
            }
            kdBays = 0;
            if (proxyBuild || len <= 20f || wi == lrDock || !LgOnStreet(map, a, c, n)) return;
            kdBays = Mathf.Max(3, Mathf.RoundToInt(len / 7f)); float bw = len / kdBays, pt = coping - 0.30f;
            bool nc = Bucket.NoCollide; Bucket.NoCollide = true;
            bool office = wi == lrFront && OfficeSpan(len, out _, out _); OfficeSpan(len, out float o0, out float o1);
            float dr = wi == lrFront && lrDock < 0 ? len * (lrOfficeEnd == 0 ? 0.72f : 0.28f) : -99f;
            for (int i = 0; i <= kdBays; i++)
            {
                float s0 = Mathf.Clamp(i * bw - 0.28f, 0f, len - 0.56f), sm = s0 + 0.28f;
                if (office && sm > o0 - 0.6f && sm < o1 + 0.6f || Mathf.Abs(sm - dr) < 2.9f) continue;   // (not before the office's glass or a drive-in door)
                if (kdMat == 0 && real)
                {
                    Vector2 p0 = GW(s0, 0f), p1 = GW(s0 + 0.56f, 0f), q0 = GW(s0, 0.20f), q1 = GW(s0 + 0.56f, 0.20f);
                    Brick(q0, q1, y0, pt, n, s0); Brick(p0, q0, y0, pt, -gfD, 0f); Brick(q1, p1, y0, pt, gfD, 0f);
                }
                else { gfGrain = 2f; GfStone(body * 0.90f); GfBox(s0, s0 + 0.56f, 0f, 0.20f, y0, pt, 1 | 4 | 8); gfGrain = 1f; }
                GfStone(new Vector3(0.94f, 0.91f, 0.86f)); GfBox(s0 - 0.03f, s0 + 0.59f, 0f, 0.24f, pt, pt + 0.12f, 1 | 4 | 8 | 16 | 32);
            }
            Bucket.NoCollide = nc;
        }

        /// <summary>Once a map, after FlatUseApply and before FlatsApply (CityBuildings.Precompute).</summary>
        public static void KindsApply(CityMap map)
        {
            if (!SmallBldg3Kinds || kindsMap == map || lrOf == null) return;
            kindsMap = map; kindsOf.Clear();
            var ta = Resources.Load<TextAsset>(KindsResName);
            if (ta == null) { Debug.LogError("[City] letter k: " + KindsResName + ".bytes is not in Resources (tools/city/kinds.py)"); return; }
            var b = ta.bytes; Resources.UnloadAsset(ta);
            if (b.Length < 8 || b[0] != 'K' || b[1] != 'I' || b[2] != 'N' || b[3] != '1') { Debug.LogError("[City] " + KindsResName + ".bytes: bad header"); return; }
            int rows = System.BitConverter.ToInt32(b, 4), none = 0, other = 0; var n = new int[16];
            var fs = map.footprints;
            for (int r = 0, o = 8; r < rows; r++, o += 9)
            {
                var p = new Vector2(System.BitConverter.ToInt32(b, o) * 0.1f, System.BitConverter.ToInt32(b, o + 4) * 0.1f) * CityMap.LayoutScale;
                byte kind = b[o + 8]; int best = -1; float bestA = float.MaxValue;
                int tx = Mathf.FloorToInt(p.x / CityMap.FootCell), tz = Mathf.FloorToInt(p.y / CityMap.FootCell);
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        var list = map.FootprintsInTile(tx + dx, tz + dz);
                        if (list == null) continue;
                        foreach (int fi in list)
                        {
                            var g = fs[fi];
                            if (g.pts == null || g.pts.Length < 3 || g.part || g.hidden || g.replaced || g.landmark != 0) continue;
                            float reach = g.hu + g.hv;
                            if ((g.centre - p).sqrMagnitude > reach * reach || !InPoly(g.pts, p)) continue;
                            float a = 4f * g.hu * g.hv;
                            if (a < bestA) { bestA = a; best = fi; }
                        }
                    }
                if (best < 0) { none++; continue; }
                var f = fs[best];
                if (f.style != 4 || f.gable || f.flats != 0 || f.roof != 0 || CityPoles.Uptown(map, f.centre)) { other++; continue; }
                float area = LrArea(f.pts), j = ((LrHash(f.centre, 7) >> 8) & 0xFF) / 255f;
                if (f.wasStyle == 255) f.wasStyle = f.style;   // (the streets' kerbs and walks stay)
                f.feetUse = false; f.noSwap = true; f.style = 2; kindsOf[best] = kind; n[kind & 15]++;
                var info = new LrInfo { kind = LrPlain, flags = LrFHeight | LrFOfficeZone, h0 = f.h, area = area, cls = LcNone };
                switch (kind)
                {
                    case LrWork:
                        info.kind = LrWork; info.flags = LrFHeight; info.cls = LcShed;
                        if (f.h > 12.5f || f.h < 5f) f.h = (area < 3000f ? 6.5f : area < 8000f ? 7.5f : 8.5f) + 0.5f * j;
                        break;
                    case LrWorship:
                        info.kind = LrWorship;
                        if (area < 1600f && area / Mathf.Max(1f, 4f * f.hu * f.hv) >= 0.60f && f.hv >= 3.5f)
                        {
                            info.cls = LcChurch;
                            info.wallH = Mathf.Clamp(5.5f + area / 400f, 6f, 8.5f);
                            info.rise = Mathf.Clamp(f.hv * 0.80f, 2.5f, 8f);
                            f.h = info.wallH + info.rise;
                        }
                        else { info.cls = LcHall; if (f.h > 10f) f.h = 8.5f + j; }
                        break;
                    case LrSchool:
                        info.kind = LrSchool; info.cls = LcSchool;
                        if (f.h > 13f || f.h < 5f) f.h = (area < 1200f ? 1 : 2) * 4.2f + 0.9f;
                        break;
                    case LrHomes:
                        info.kind = LrHomes; info.cls = LcApart;
                        if (f.h <= 9f && area <= 3500f) { f.h = 2 * 3.1f + 1.1f; lrOf[best] = info; FlatsMark(f); continue; }
                        break;
                    case KdInn:
                        info.kind = LrHomes; info.cls = LcApart;
                        if (f.h < 6.5f) f.h = 6.9f;
                        break;
                    case KdHouse:
                        // (a plan of 220 m2 and more is a ranch or two storeys, by its place; a smaller one two)
                        lrOf.Remove(best); f.style = 3; f.noSwap = false;
                        f.h = area >= 220f && (LrHash(f.centre, 71) & 3u) != 0u ? 5.2f : 7.8f;
                        continue;
                    case KdOffice: case KdSmall:
                        // one storey with a parapet unless the map says it is taller than two
                        if (f.h < 7.6f) f.h = kind == KdSmall ? 4.1f : area < 1100f ? 4.9f : 8.0f;
                        break;
                    default: other++; continue;
                }
                lrOf[best] = info;
            }
            KdWallsPick(map);
            KindsReport = $"what the shops are: {rows} rows; works {n[1]}, churches {n[3]}, schools {n[4]}, flats {n[5]}, offices {n[8]}, houses {n[9]}, small {n[10]}, inns {n[11]}; {other} not a shop any more, {none} without a building of ours";
            Debug.Log("[City] SMALL BUILDINGS 17 " + KindsReport);
        }

        /// <summary>The one entrance of an office, a school or an inn of letter k: glazed doors under a flat canopy with its lamp, on the longest wall
        /// that looks at a street or a lot (EmitFootprint, its walls laid; tiles only).</summary>
        static void KdEntrance(TileMeshes tm, CityMap map, int fi, List<Vector2> poly, float floor, float top)
        {
            if (!SmallBldg3Kinds || proxyBuild || skylineBuild || !SmallBldg2On) return;
            byte k = KindOf(fi);
            if (k != KdOffice && k != LrSchool && k != KdInn && k != KdSmall && k != LrWorship) return;
            int best = -1; float bl = 5f;
            for (int i = 0; i < poly.Count; i++)
            {
                Vector2 a = poly[i], c = poly[(i + 1) % poly.Count], d = c - a; float L = d.magnitude;
                if (L <= bl) continue;
                if (LgOnStreet(map, a, c, new Vector2(d.y, -d.x) / L)) { bl = L; best = i; }
            }
            if (best < 0) return;
            {
                Vector2 a = poly[best], c = poly[(best + 1) % poly.Count], d = c - a; float L = d.magnitude;
                var keep = Bucket.Tint; bool keepOn = Bucket.FacOn, keepNc = Bucket.NoCollide; int keepLook = facLook;
                try { gfUvFoot = floor; lgTopNow = top; lgEntr = 0; Bucket.NoCollide = true; LgFrame(tm, map, a, c, new Vector2(d.y, -d.x) / L); LgEntrance(map, L * 0.5f, floor, 0f); KdDoors++; }
                finally { Bucket.Tint = keep; Bucket.FacOn = keepOn; Bucket.NoCollide = keepNc; facLook = keepLook; gfDarkUv = false; gfUvFoot = float.NaN; }
            }
        }
    }
}
