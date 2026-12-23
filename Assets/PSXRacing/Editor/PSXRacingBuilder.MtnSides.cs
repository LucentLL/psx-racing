using System;
using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE SIDES OF THE MOUNTAIN TOWN'S SHOPS (bldgmtn, 2026-12-21 night; the coordinator on the first picture pair: "the big end wall ...
    /// is still one flat brown sheet with a grid of trim and small windows: break it up"). TOWN 3 only.
    ///
    ///   * A side wall's windows are no longer one size on one grid: single and paired sashes, small high ones on the shop floor, bays with none,
    ///     laid out from the wall's own number; the board at every floor line and the pilasters are gone (a band on one lap wall in three).
    ///   * A shop's free side takes one piece of real building, what fits its length and its ground first: a shop window turned to the corner
    ///     under a canvas awning, a brick or fieldstone chimney up the outside, a lean-to, or timber stairs to a door on the upper floor; and
    ///     a side door under a small hood.
    ///   * Where the ground falls a storey away behind a shop, a walk-out basement (the wall carried down, windows and a door) in place of a
    ///     blank stone wall or posts.
    /// </summary>
    public static partial class PSXRacingBuilder
    {
        static Vector3 msWallA, msWallDir, msWallOut;
        static int msChimneyOf = -1, msCorner, msChimney, msShed, msStairs, msDoors, msBasement, msMixed;
        /// <summary>Every footprint of the stage (map index, corners): no lean-to or stair grows into a neighbour.</summary>
        static List<(int, Vector3[])> msRings;

        static void MsReset()
        {
            msChimneyOf = -1; msCorner = msChimney = msShed = msStairs = msDoors = msBasement = msMixed = 0;
            msRings = new List<(int, Vector3[])>();
            if (world != null && world.buildings != null)
                for (int i = 0; i < world.buildings.Length; i++) { var b = world.buildings[i]; if (b.xz != null && b.xz.Length >= 6) msRings.Add((i, WorldPts(b.xz))); }
        }
        static string MsSummary() => $"SIDES: {msMixed} side and back walls with mixed windows, {msCorner} corner shop windows, {msChimney} outside chimneys, {msShed} lean-tos, {msStairs} outside stairs, {msDoors} side doors, {msBasement} walk-out basement walls.";

        /// <summary>Does the greater part of the wall a-c look into another building? Two mapped footprints that overlap hid a whole kit front in the neighbour,
        /// and its last post and board stood out of the neighbour's shop window (6450 m right).</summary>
        static bool MsBuried(int own, Vector3 a, Vector3 c)
        {
            if (msRings == null) return false; Vector3 e = new Vector3(c.x - a.x, 0, c.z - a.z); float len = e.magnitude; if (len < 0.5f) return false; Vector3 o = new Vector3(-e.z, 0, e.x) / len; int n = 0;
            for (int k = 0; k < 9; k++) { Vector3 p = a + e * ((k + 0.5f) / 9f) + o * 0.45f; foreach (var (j, r) in msRings) if (j != own && world.buildings[j].kind != "roof" && Mathf.Abs(r[0].x - p.x) < 120f && Mathf.Abs(r[0].z - p.z) < 120f && MsInRing(r, p.x, p.z)) { n++; break; } }
            return n >= 4;
        }
        /// <summary><see cref="PorchFront"/>, but no wall that stands inside the neighbour.</summary>
        static int MsPorchFront(List<Vector3> ring, Vector3 toRoad, out int last, int own)
        {
            int f = PorchFront(ring, toRoad, out last); if (f >= 0 && MsBuried(own, ring[f], ring[(last + 1) % ring.Count])) { f = -1; msHidden++; } return f;
        }
        static int msHidden;
        static bool MsInRing(Vector3[] r, float x, float z)
        {
            bool inside = false;
            for (int i = 0, j = r.Length - 1; i < r.Length; j = i++)
                if ((r[i].z > z) != (r[j].z > z) && x < r[j].x + (z - r[j].z) / (r[i].z - r[j].z) * (r[i].x - r[j].x)) inside = !inside;
            return inside;
        }

        /// <summary>Is the strip along a wall from s0 to s1, <paramref name="o"/> m out, clear of the road, side roads, water and other buildings?</summary>
        static bool MsClear(int bi, Vector3 a, Vector3 dir, Vector3 outN, float s0, float s1, float o, float halfW)
        {
            for (int i = 0; i <= 4; i++)
                foreach (float q in new[] { 0.5f, 1f })
                {
                    Vector3 p = a + dir * Mathf.Lerp(s0, s1, i / 4f) + outN * (o * q);
                    if (StageCorridor(p.x, p.z, halfW + 2.2f, out _)) return false;
                    if ((WorldKeepBits(p.x, p.z) & 1) != 0) return false;
                    if (OnWorldRoad(p.x, p.z, 0.6f)) return false;
                    foreach (var (k, r) in msRings) if (k != bi && MsInRing(r, p.x, p.z)) return false;
                }
            return true;
        }

        /// <summary>On service drives and lots alone, near an edge, with <paramref name="free"/> m of the drive left beside it.</summary>
        static bool WorldDriveEdge(float x, float z, float free)
        {
            bool Bad(string cls, float w, float d) => d < w * 0.5f + 0.7f && (cls != "service" && cls != "driveway" && cls != "parking_aisle" || d + w * 0.5f < free);
            if (sideHash != null && SideNear(x, z, 14f, out SideRoad sr, out _, out float lat, out _) && Bad(sr.r.cls, sr.r.w, Mathf.Abs(lat))) return false;
            foreach (var rs in new[] { world?.roads, world?.streets })
            {
                if (rs == null) continue;
                foreach (var r in rs)
                {
                    if (r.xz == null || r.xz.Length < 4) continue; float best = 1e9f;
                    for (int i = 0; i + 3 < r.xz.Length; i += 2)
                    {
                        float ax = r.xz[i], az = r.xz[i + 1], dx = r.xz[i + 2] - ax, dz = r.xz[i + 3] - az, L2 = dx * dx + dz * dz, t = L2 > 1e-6f ? Mathf.Clamp01(((x - ax) * dx + (z - az) * dz) / L2) : 0f, ex = ax + dx * t - x, ez = az + dz * t - z; best = Mathf.Min(best, ex * ex + ez * ez);
                    }
                    if (Bad(r.cls, r.w, Mathf.Sqrt(best))) return false;
                }
            }
            return true;
        }

        /// <summary>On a mapped side road or street of the town (within <paramref name="margin"/> of its edge)?</summary>
        static bool OnWorldRoad(float x, float z, float margin, bool pavedOnly = false)
        {
            // the roads laid whole from the side file (they are taken out of the world file's list); pavedOnly = their pavement and the margin,
            // not their verges and sight corners (2.6 to 5 m)
            if (!pavedOnly) { if (SideRoadKeepOut(x, z)) return true; }
            else if (sideHash != null && SideNear(x, z, 14f, out SideRoad sr, out _, out float lat, out _) && Mathf.Abs(lat) < sr.r.w * 0.5f + margin) return true;
            bool On(WorldRoad[] rs)
            {
                if (rs == null) return false;
                foreach (var r in rs)
                {
                    if (r.xz == null || r.xz.Length < 4) continue;
                    float lim = r.w * 0.5f + margin; lim *= lim;
                    for (int i = 0; i + 3 < r.xz.Length; i += 2)
                    {
                        float ax = r.xz[i], az = r.xz[i + 1], dx = r.xz[i + 2] - ax, dz = r.xz[i + 3] - az, L2 = dx * dx + dz * dz;
                        float t = L2 > 1e-6f ? Mathf.Clamp01(((x - ax) * dx + (z - az) * dz) / L2) : 0f;
                        float ex = ax + dx * t - x, ez = az + dz * t - z;
                        if (ex * ex + ez * ez < lim) return true;
                    }
                }
                return false;
            }
            return On(world.roads) || On(world.streets);
        }

        /// <summary>A door in a feature's wall: the kit's, or without the kit the old sheet's.</summary>
        static void MsDoor(TownBuf buf, Vector3 a, Vector3 a1, Vector3 b1, Vector3 b, float w, float h, int cell)
        {
            if (mkWalls) { MkOpening(buf, 'd', a, a1, b1, b, w, h, cell); return; }
            var r = Town2Cell('d', cell); buf.Quad("open", a, a1, b1, b, new Vector2(r.x, r.y), new Vector2(r.x, r.w), new Vector2(r.z, r.w), new Vector2(r.z, r.y));
        }

        /// <summary>Outside boards: the kit's deck, or without the kit the old planks.</summary>
        static string MsWood => mkWalls ? "mkm:Deck" : "planks";
        static bool MsMasonry(string wall) => wall.IndexOf("rick", StringComparison.Ordinal) >= 0 || wall.IndexOf("tone", StringComparison.Ordinal) >= 0 || wall.IndexOf("tucco", StringComparison.Ordinal) >= 0 || wall.IndexOf("Whitewash", StringComparison.Ordinal) >= 0;
        static bool MsLap(string wall) => wall.IndexOf("iding", StringComparison.Ordinal) >= 0 || wall.IndexOf("Clapboard", StringComparison.Ordinal) >= 0;

        /// <summary>One storey's openings on a side wall: what the wall's features asked for, then windows of mixed sizes in what is left.</summary>
        static void Town3MixHoles(List<Town2Hole> holes, Town2Style st, float len, int f, float y0, float y1)
        {
            if (st.extra != null)
                foreach (var (ef, h) in st.extra)
                    if (ef == f) { var g = h; g.y0 += y0; g.y1 += y0; if (g.y1 < y1 - 0.12f) holes.Add(g); }
            bool Clear(float a, float b)
            {
                if (a < st.inA + 0.3f || b > len - st.inC - 0.3f) return false;
                foreach (var h in holes) if (b > h.s0 - 0.28f && a < h.s1 + 0.28f) return false;
                if (st.avoid != null) foreach (var (v, m) in st.avoid) if ((m & (1 << f)) != 0 && b > v.x && a < v.y) return false;
                return true;
            }
            float use = len - st.inA - st.inC;
            int nb = Mathf.Max(use > 2.3f ? 1 : 0, Mathf.FloorToInt((use - 0.6f) / 2.9f));
            float step = nb > 0 ? (use - 0.6f) / nb : 0f; int n0 = holes.Count;
            for (int k = 0; k < nb; k++)
            {
                int r = Hash(k * 1.37f + 2.1f, st.seed % 9973 + 0.5f), kind = (r / 7) % 9;
                float cx = st.inA + 0.3f + step * (k + 0.5f) + ((r / 63) % 9 - 4) * 0.055f, w = 0.95f, h = 1.45f, sill = 0.85f;
                bool none = false;
                if (kind == 3 || kind == 4) w = 1.86f;
                else if (kind == 5 && f == 0) { w = 0.62f; h = 0.8f; sill = 1.5f; }
                else if (kind == 6 && f == 0) none = true;
                else if (kind == 7 && f > 0) w = 1.86f;
                else if (kind == 8) { if (f == 0) none = true; else { w = 0.66f; h = 0.95f; sill = 1.15f; } }
                // never a floor without a window
                if (none && !(k == nb - 1 && holes.Count == n0)) continue;
                h = Mathf.Min(h, y1 - y0 - sill - 0.35f); if (h < 0.5f) continue;
                Vector3 gp = msWallA + msWallDir * cx + msWallOut * 0.6f; if (WorldGroundY(gp.x, gp.z) > y0 + sill - 0.15f) continue;   // the hill stands before it
                if (!Clear(cx - w * 0.5f - 0.1f, cx + w * 0.5f + 0.1f)) { if (w > 1.2f && Clear(cx - 0.6f, cx + 0.6f)) w = 0.95f; else continue; }
                holes.Add(new Town2Hole { s0 = cx - w * 0.5f, s1 = cx + w * 0.5f, y0 = y0 + sill, y1 = y0 + sill + h, depth = 0.12f, kind = 'w', cell = st.win, casing = true, sill = true });
            }
        }

        /// <summary>
        /// A side or back wall of a TOWN 3 building from a to c: mixed windows, and on a shop's free side (<paramref name="shopSide"/>) its
        /// features. <paramref name="cutA"/> / <paramref name="cutC"/>: the kit's front stands behind that corner, 1.7 m deep (nothing is cut there).
        /// </summary>
        static int Town3SideWall(TownBuf buf, List<Vector3> cv, List<int> ct, int bi, Vector3 a, Vector3 c, Vector3 dir, Vector3 outN, float len, float floorY, float top, float eave,
                                 float stackTop, int floors, float storey, Town2Style st, bool shopSide, bool cutA, bool cutC, float v0, string roofMat, Vector3 toRoad, float halfW, bool faceRoad)
        {
            msWallA = a; msWallDir = dir; msWallOut = outN;
            st.mixed = true; st.seed = Hash(a.x * 0.71f + 3f, a.z * 0.37f + c.x * 0.19f); st.extra = null; st.avoid = null;
            bool masonry = MsMasonry(st.wall); int hs = st.seed;
            st.band = floors > 1 && MsLap(st.wall) && (hs / 3) % 3 == 0; st.frieze = !masonry; st.v0 = v0;
            // the wall runs the whole length, 3 cm outside the fronts' own returns; its openings and features keep off the first 1.7 m
            float ca = cutA ? MkBackWall + 0.03f : 0f, cc = cutC ? MkBackWall + 0.03f : 0f, L = len - ca - cc; st.inA = ca; st.inC = cc;
            msMixed++;
            if (shopSide && L >= 5.5f)
            {
                MsFeatures(buf, cv, ct, bi, a + dir * ca, dir, outN, L, floorY, eave, stackTop, floors, storey, st, hs, Vector3.Dot(dir, toRoad) <= 0f, roofMat, halfW);
                for (int k = 0; k < st.extra.Count; k++) { var (ef, h) = st.extra[k]; h.s0 += ca; h.s1 += ca; st.extra[k] = (ef, h); }
                for (int k = 0; k < st.avoid.Count; k++) { var (v, m) = st.avoid[k]; st.avoid[k] = (v + Vector2.one * ca, m); }
            }
            int n = Town2Wall(buf, a, c, dir, outN, len, floorY, top, floors, storey, st, false, false, faceRoad);
            st.inA = st.inC = 0f;
            st.mixed = false; st.extra = null; st.avoid = null; st.v0 = 0f;
            return n;
        }

        /// <summary>The pieces of real building on a shop's free side; distances t run from its street end back.</summary>
        static void MsFeatures(TownBuf buf, List<Vector3> cv, List<int> ct, int bi, Vector3 a, Vector3 dir, Vector3 outN, float L, float floorY, float eave, float stackTop,
                               int floors, float storey, Town2Style st, int hs, bool frontAtA, string roofMat, float halfW)
        {
            st.extra = new List<(int, Town2Hole)>(); st.avoid = new List<(Vector2, int)>();
            float S(float t) => frontAtA ? t : L - t;
            Vector2 R(float t0, float t1) { float p = S(t0), q = S(t1); return p < q ? new Vector2(p, q) : new Vector2(q, p); }
            Vector3 P(float s, float o, float y) => new Vector3(a.x + dir.x * s + outN.x * o, y, a.z + dir.z * s + outN.z * o);
            float G(float s, float o) { var p = P(s, o, 0f); return WorldGroundY(p.x, p.z); }
            bool Free(Vector2 r)
            {
                foreach (var (v, _) in st.avoid) if (r.y > v.x && r.x < v.y) return false;
                foreach (var (_, h) in st.extra) if (r.y > h.s0 - 0.2f && r.x < h.s1 + 0.2f) return false;
                return true;
            }
            bool Corner()
            {
                float w = Mathf.Min(3.1f, L - 2.2f); if (w < 2.0f) return false;
                var r = R(0.55f, 0.55f + w); float mid = (r.x + r.y) * 0.5f, up = floorY - G(mid, 0.7f);
                if (up > 1.15f || up < -0.1f || !MsClear(bi, a, dir, outN, r.x, r.y, 1.3f, halfW)) return false;
                st.extra.Add((0, new Town2Hole { s0 = r.x, s1 = r.y, y0 = 0.02f, y1 = 2.72f, depth = 0.22f, kind = 's', cell = st.shopV }));
                TrimBox(buf, st.trim, P(r.x - 0.15f, 0f, floorY + 2.76f), P(r.y + 0.15f, 0f, floorY + 2.76f), outN, 0.34f, 0.06f);
                MsAwning(buf, a, dir, outN, r.x - 0.1f, r.y + 0.1f, floorY + 2.75f, st.awning ?? new[] { "awn_green", "awn_red", "awn_blue" }[(hs / 59) % 3]);
                msCorner++; return true;
            }
            bool Chimney()
            {
                if (msChimneyOf == bi) return false;   // one a building
                foreach (float t in new[] { 0.62f, 0.42f, 0.8f, 0.28f })
                {
                    float s = S(L * t); var r = new Vector2(s - 1.0f, s + 1.0f); if (r.x < 0.25f || r.y > L - 0.25f || !Free(r)) continue;
                    if (!MsClear(bi, a, dir, outN, r.x, r.y, 0.9f, halfW)) continue;
                    bool stone = (hs / 5) % 2 == 0; string k = stone ? "stone" : "t3chimney"; float uv = stone ? 0.5f : 1f;
                    float foot = Mathf.Min(G(s, 0.4f), floorY) - 0.5f, sh = Mathf.Min(floorY + 2.6f, eave - 0.5f);
                    void Stack(float y0, float y1, float hx, float hz) => buf.Box(k, P(s, hz - 0.02f, (y0 + y1) * 0.5f), dir, Vector3.up, outN, hx, (y1 - y0) * 0.5f, hz, uv);
                    Stack(foot, sh, 0.78f, 0.36f); Stack(sh, sh + 0.22f, 0.66f, 0.33f); Stack(sh + 0.22f, stackTop, 0.46f, 0.29f);
                    buf.Box("stone", P(s, 0.27f, stackTop + 0.05f), dir, Vector3.up, outN, 0.54f, 0.06f, 0.37f, 0.5f);
                    MsBoxCollide(cv, ct, P(s, 0.34f, (foot + sh) * 0.5f), dir, outN, 0.78f, (sh - foot) * 0.5f, 0.36f);
                    st.avoid.Add((r, 3)); msChimney++; msChimneyOf = bi; return true;
                }
                return false;
            }
            bool Shed()
            {
                if (L < 7f) return false;
                float w = Mathf.Clamp(L * 0.42f, 3.2f, 5.6f); const float D = 2.4f;
                var r = R(L - w - 0.25f, L - 0.25f); if (!Free(r) || !MsClear(bi, a, dir, outN, r.x - 0.4f, r.y + 0.4f, D + 0.7f, halfW)) return false;
                float lo = Mathf.Min(G(r.x, D), G(r.y, D)), hi = Mathf.Max(G(r.x, D), G(r.y, D)); if (floorY - lo > 1.9f || hi - floorY > 0.25f) return false;
                MsShed(buf, cv, ct, a, dir, outN, r.x, r.y, D, floorY, Mathf.Min(lo, Mathf.Min(G(r.x, 0f), G(r.y, 0f))) - 0.5f, Mathf.Min(floorY + 2.95f, eave - 0.12f), st, roofMat, frontAtA);
                st.avoid.Add((new Vector2(r.x - 0.2f, r.y + 0.2f), 1)); msShed++; return true;
            }
            bool Stairs()
            {
                if (floors < 2 || L < 7.6f) return false;
                float yL = floorY + storey + 0.02f, tL = L - 1.75f;                       // the landing: t from tL to L - 0.4
                float g0 = G(S(Mathf.Max(0.3f, tL - 4.6f)), 0.7f), rise = yL - g0; int n = Mathf.CeilToInt(rise / 0.2f); float run = 0.25f, flight = run * (n - 1);
                if (flight > tL - 0.3f || rise < 2.6f) return false;
                g0 = G(S(tL - flight), 0.7f); rise = yL - g0; n = Mathf.CeilToInt(rise / 0.2f); flight = run * (n - 1); if (flight > tL - 0.2f) return false;
                var r = R(tL - flight - 0.5f, L - 0.3f); if (!Free(r) || !MsClear(bi, a, dir, outN, r.x, r.y, 1.35f, halfW)) return false;
                const float o0 = 0.1f, o1 = 1.12f; string wood = MsWood, post = st.trim; float st1 = rise / n;
                for (int k = 1; k < n; k++)
                    buf.Box(wood, P(S(tL - run * (k - 0.5f)), (o0 + o1) * 0.5f, yL - st1 * k - 0.02f), dir, Vector3.up, outN, 0.15f, 0.02f, (o1 - o0) * 0.5f);
                float sT = S(tL), sB = S(tL - flight - 0.1f);
                foreach (float o in new[] { o0, o1 }) MkBeam(buf, wood, P(sT, o, yL - 0.16f), P(sB, o, g0 + 0.02f), 0.028f, 0.13f);
                { Vector3 along = sB > sT ? dir : -dir; MkWedge(cv, ct, P(sT, (o0 + o1) * 0.5f, 0f), outN, along, (o1 - o0) * 0.5f, yL - 0.1f, g0 + 0.05f, Mathf.Abs(sB - sT), g0 - 0.3f); }
                // the landing: its boards, a beam under them, two posts to the ground, the rails
                float sE = S(L - 0.4f), sm = (sT + sE) * 0.5f, hl = Mathf.Abs(sE - sT) * 0.5f;
                buf.Box(wood, P(sm, 0.6f, yL - 0.03f), dir, Vector3.up, outN, hl, 0.03f, 0.6f, 1f);
                buf.Box(wood, P(sm, 1.12f, yL - 0.16f), dir, Vector3.up, outN, hl, 0.1f, 0.04f, 1f);
                foreach (float s in new[] { sT, sE })
                {
                    float g = G(s, 1.12f) - 0.3f; buf.Box(post, P(s, 1.12f, (g + yL + 0.95f) * 0.5f), dir, Vector3.up, outN, 0.05f, (yL + 0.95f - g) * 0.5f, 0.05f);
                    MsBoxCollide(cv, ct, P(s, 1.12f, g + 1.2f), dir, outN, 0.08f, 1.2f, 0.08f);
                }
                buf.Box(post, P(sE, 0.6f, yL + 0.92f), dir, Vector3.up, outN, 0.03f, 0.035f, 0.55f); buf.Box(post, P(sm, 1.12f, yL + 0.92f), dir, Vector3.up, outN, hl, 0.035f, 0.03f);
                for (int k = 1; k < 6; k++) buf.Box(post, P(Mathf.Lerp(sT, sE, k / 6f), 1.12f, yL + 0.46f), dir, Vector3.up, outN, 0.018f, 0.44f, 0.018f);
                for (int k = 1; k < 5; k++) buf.Box(post, P(sE, Mathf.Lerp(0.05f, 1.12f, k / 5f), yL + 0.46f), dir, Vector3.up, outN, 0.018f, 0.44f, 0.018f);
                Vector3 r0 = P(sT, 1.12f, yL + 0.92f), r1 = P(sB, 1.12f, g0 + 0.92f); MkBeam(buf, post, r0, r1, 0.03f, 0.04f);
                int np = Mathf.Max(3, Mathf.RoundToInt(flight / 1.0f));
                for (int k = 1; k <= np; k++) { Vector3 q = Vector3.Lerp(r0, r1, k / (float)np); buf.Box(post, new Vector3(q.x, q.y - 0.5f, q.z), dir, Vector3.up, outN, 0.03f, 0.5f, 0.03f); }
                var d = R(L - 1.55f, L - 0.6f);
                st.extra.Add((1, new Town2Hole { s0 = d.x, s1 = d.y, y0 = 0.04f, y1 = 2.12f, depth = 0.10f, kind = 'd', cell = st.door, casing = true }));
                st.avoid.Add((r, 1)); msStairs++; return true;
            }
            void Door()
            {
                foreach (float t in new[] { 0.5f, 0.36f, 0.64f, 0.8f })
                {
                    float s = S(L * t), up = floorY - G(s, 0.7f); var r = new Vector2(s - 0.75f, s + 0.75f);
                    if (r.x < 0.3f || r.y > L - 0.3f || !Free(r) || up > 1.5f || up < -0.05f || !MsClear(bi, a, dir, outN, r.x, r.y, 1.2f, halfW)) continue;
                    if (!MkSteps(buf, P(s, 0f, floorY), dir, outN, floorY, 1.2f, halfW, MsWood, st.trim, mkWalls)) continue;
                    st.extra.Add((0, new Town2Hole { s0 = s - 0.47f, s1 = s + 0.47f, y0 = 0.02f, y1 = 2.1f, depth = 0.10f, kind = 'd', cell = st.door, casing = true }));
                    // a small hood on two brackets
                    float y1 = floorY + 2.75f, y2 = floorY + 2.42f; const float hw = 0.85f, o = 0.85f; float sl = Mathf.Sqrt(o * o + (y1 - y2) * (y1 - y2));
                    MkQuad(buf, roofMat, P(s - hw, 0f, y1), P(s - hw, o, y2), P(s + hw, o, y2), P(s + hw, 0f, y1), new Vector2(0, sl / 2.5f), Vector2.zero, new Vector2(2 * hw / 2.5f, 0), new Vector2(2 * hw / 2.5f, sl / 2.5f), Vector3.up);
                    MkQuad(buf, st.trim, P(s - hw, 0f, y1 - 0.03f), P(s - hw, o, y2 - 0.03f), P(s + hw, o, y2 - 0.03f), P(s + hw, 0f, y1 - 0.03f), Vector2.zero, new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0), Vector3.down);
                    buf.Box(st.trim, P(s, o, y2 - 0.03f), dir, Vector3.up, outN, hw, 0.05f, 0.015f);
                    foreach (float e in new[] { -hw + 0.08f, hw - 0.08f }) { MkBeam(buf, st.trim, P(s + e, 0.03f, floorY + 2.02f), P(s + e, o - 0.06f, y2 - 0.06f), 0.03f, 0.03f); }
                    msDoors++; return;
                }
            }
            // what stands where a driver sees it first: the street end; a chimney on one side in five, or where nothing else fits
            bool any = false; int pick = (hs / 7) % 5;
            for (int k = 0; k < 4 && !any; k++) switch ((pick + k) % 5) { case 0: any = Corner(); break; case 1: any = Stairs(); break; case 2: any = Corner(); break; case 3: any = Shed(); break; default: any = Chimney(); break; }
            // a long side takes a second one, and a door
            if (L >= 10f) { if (pick == 1 || pick == 4) Corner(); else if ((hs / 11) % 2 == 0) { if (!Shed()) Stairs(); } else if ((hs / 17) % 2 == 0) Chimney(); }
            if (L >= 7f && (hs / 13) % 4 != 0) Door();
        }

        /// <summary>A striped canvas awning from s0 to s1 with its top edge at y: 1.1 m out, 0.55 m down, a valance, two iron arms.</summary>
        static void MsAwning(TownBuf buf, Vector3 a, Vector3 dir, Vector3 outN, float s0, float s1, float y, string key)
        {
            const float drop = 0.55f, outM = 1.1f, val = 0.22f; float L = s1 - s0, slope = Mathf.Sqrt(drop * drop + outM * outM);
            Vector3 P(float s, float yy, float o) => new Vector3(a.x + dir.x * s + outN.x * o, yy, a.z + dir.z * s + outN.z * o);
            Vector3 a0 = P(s0, y, 0.02f), a1 = P(s1, y, 0.02f), o0 = P(s0, y - drop, outM), o1 = P(s1, y - drop, outM), dn = Vector3.up * val;
            buf.Quad(key, a0, o0, o1, a1, new Vector2(0, slope / 2f), Vector2.zero, new Vector2(L / 2f, 0), new Vector2(L / 2f, slope / 2f));
            buf.Quad(key, o0 - dn, o0, o1, o1 - dn, Vector2.zero, new Vector2(0, val / 2f), new Vector2(L / 2f, val / 2f), new Vector2(L / 2f, 0));
            BeamBetween(buf, "awnarm", P(s0 + 0.06f, y - 0.9f, 0f), P(s0 + 0.06f, y - drop - 0.03f, outM - 0.05f), 0.014f);
            BeamBetween(buf, "awnarm", P(s1 - 0.06f, y - 0.9f, 0f), P(s1 - 0.06f, y - drop - 0.03f, outM - 0.05f), 0.014f);
        }

        static void MsBoxCollide(List<Vector3> cv, List<int> ct, Vector3 c, Vector3 dir, Vector3 outN, float hx, float hy, float hz)
        {
            if (Vector3.Dot(Vector3.Cross(dir, Vector3.up), outN) < 0f) dir = -dir;   // (a collider has one side: its faces look out whichever way round the caller's axes are)
            int i = cv.Count;
            for (int k = 0; k < 8; k++) cv.Add(c + dir * ((k & 1) != 0 ? hx : -hx) + Vector3.up * ((k & 2) != 0 ? hy : -hy) + outN * ((k & 4) != 0 ? hz : -hz));
            foreach (int k in new[] { 0, 2, 3, 0, 3, 1, 4, 5, 7, 4, 7, 6, 0, 4, 6, 0, 6, 2, 1, 3, 7, 1, 7, 5, 2, 6, 7, 2, 7, 3 }) ct.Add(i + k);
        }

        /// <summary>A lean-to against a wall from s0 to s1, D deep: its three walls (a window or a door in the long one), a stone foot, a shed
        /// roof under <paramref name="yH"/> with its edge boards, and its walls in the collider.</summary>
        static void MsShed(TownBuf buf, List<Vector3> cv, List<int> ct, Vector3 a, Vector3 dir, Vector3 outN, float s0, float s1, float D, float floorY, float foot, float yH, Town2Style st, string roofMat, bool frontAtA)
        {
            Vector3 P(float s, float o, float y) => new Vector3(a.x + dir.x * s + outN.x * o, y, a.z + dir.z * s + outN.z * o);
            const float gt = 4f; float L = s1 - s0, k = Mathf.Clamp((yH - floorY - 2.1f) / D, 0.08f, 0.3f), yO = yH - D * k;
            if (foot > floorY - 0.05f) foot = floorY - 0.3f;
            // (its own openings: the caller's lists belong to the wall behind it)
            var ex = st.extra; var av = st.avoid; bool band = st.band, fr = st.frieze; int seed = st.seed; st.extra = null; st.avoid = null; st.band = false; st.frieze = false; st.seed = seed / 3 + 11;
            Vector3 A = P(s0, D, 0f), C = P(s1, D, 0f);
            Town2Wall(buf, A, C, dir, outN, L, floorY, yO, 1, yO - floorY, st, false, false, false);
            st.extra = ex; st.avoid = av; st.band = band; st.frieze = fr; st.seed = seed;
            float V(float y) => (y - st.v0) / gt;
            foreach (float s in new[] { s0, s1 })
            {
                Vector3 a0 = P(s, 0f, floorY), a1 = P(s, 0f, yH), b1 = P(s, D, yO), b0 = P(s, D, floorY), f0 = P(s, 0f, foot), f1 = P(s, D, foot); Vector3 want = s == s0 ? -dir : dir;
                MkQuad(buf, st.wall, a0, a1, b1, b0, new Vector2(0, V(floorY)), new Vector2(0, V(yH)), new Vector2(D / gt, V(yO)), new Vector2(D / gt, V(floorY)), want);
                MkQuad(buf, "stone", f0, a0, b0, f1, Vector2.zero, new Vector2(0, (floorY - foot) / 2f), new Vector2(D / 2f, (floorY - foot) / 2f), new Vector2(D / 2f, 0), want);
                buf.Box(st.trim, P(s, D, (floorY + yO) * 0.5f), dir, Vector3.up, outN, 0.06f, (yO - floorY) * 0.5f, 0.06f);
                int ci = cv.Count; cv.Add(f0); cv.Add(a1); cv.Add(b1); cv.Add(f1); ct.Add(ci); ct.Add(ci + 2); ct.Add(ci + 1); ct.Add(ci); ct.Add(ci + 3); ct.Add(ci + 2);
            }
            // a door in the end that looks to the street
            {
                float s = frontAtA ? s0 : s1, e = frontAtA ? -1f : 1f, o0 = D * 0.5f - 0.45f, o1 = D * 0.5f + 0.45f; Vector3 off = dir * (e * 0.02f);
                Vector3 p00 = P(s, frontAtA ? o0 : o1, floorY + 0.02f) + off, p10 = P(s, frontAtA ? o1 : o0, floorY + 0.02f) + off, up = Vector3.up * 2.0f;
                if (Vector3.Dot(Vector3.Cross(up, p10 - p00), dir * e) > 0f) { var t = p00; p00 = p10; p10 = t; }
                if (yO - floorY > 2.05f) { if (mkWalls) MkStoneSteps(buf, cv, ct, (p00 + p10) * 0.5f, outN, dir * e, floorY, 1.3f, 5f); MsDoor(buf, p00, p00 + up, p10 + up, p10, 0.9f, 2.0f, st.door); Vector3 od = dir * e; CasingBoard(buf, st.trim, p00 + (p00 - p10).normalized * 0.09f - off, p00 - off, 2.05f, od, 0.03f); CasingBoard(buf, st.trim, p10 - off, p10 + (p10 - p00).normalized * 0.09f - off, 2.05f, od, 0.03f); }
            }
            {
                Vector3 f0 = P(s0, D + 0.05f, foot), f1 = P(s1, D + 0.05f, foot);
                buf.Quad("stone", f0, P(s0, D + 0.05f, floorY), P(s1, D + 0.05f, floorY), f1, Vector2.zero, new Vector2(0, (floorY - foot) / 2f), new Vector2(L / 2f, (floorY - foot) / 2f), new Vector2(L / 2f, 0));
                int ci = cv.Count; cv.Add(P(s0, D, foot)); cv.Add(P(s0, D, yO)); cv.Add(P(s1, D, yO)); cv.Add(P(s1, D, foot)); ct.Add(ci); ct.Add(ci + 2); ct.Add(ci + 1); ct.Add(ci); ct.Add(ci + 3); ct.Add(ci + 2);
            }
            const float ov = 0.32f, oe = 0.25f; float yOv = yO - ov * k + 0.05f, tile = 2.5f, run = Mathf.Sqrt((D + ov) * (D + ov) * (1f + k * k)) / tile, ru = (L + 2f * oe) / tile;
            Vector3 r0 = P(s0 - oe, 0f, yH + 0.05f), r1 = P(s1 + oe, 0f, yH + 0.05f), r2 = P(s1 + oe, D + ov, yOv), r3 = P(s0 - oe, D + ov, yOv);
            MkQuad(buf, roofMat, r3, r0, r1, r2, Vector2.zero, new Vector2(0, run), new Vector2(ru, run), new Vector2(ru, 0), Vector3.up);
            Vector3 dn = Vector3.up * 0.04f; MkQuad(buf, st.trim, r3 - dn, r0 - dn, r1 - dn, r2 - dn, Vector2.zero, new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0), Vector3.down);
            Town3EdgeBoard(buf, st.trim, r3, r2, outN, 0.16f, 0.03f); Town3EdgeBoard(buf, st.trim, r0, r3, -dir, 0.14f, 0.03f); Town3EdgeBoard(buf, st.trim, r1, r2, dir, 0.14f, 0.03f);
        }

        /// <summary>
        /// A WALK-OUT BASEMENT: a kit shop's side or back wall where the ground lies more than 2.6 m under the street floor. The building's own
        /// wall goes down one more storey (2.75 m), stone only from there into the ground; windows, and one door, where the ground stands low
        /// enough. (It was posts, or up to six metres of blank stone.)
        /// </summary>
        static void MsBasement(TownBuf buf, Vector3 a, Vector3 dir, Vector3 outN, float len, float floorY, float foot, Town2Style st)
        {
            Vector3 P(float s, float y, float o) => new Vector3(a.x + dir.x * s + outN.x * o, y, a.z + dir.z * s + outN.z * o);
            float yB = Mathf.Max(floorY - 2.75f, foot + 0.2f), V0 = (yB - st.v0) / 4f, V1 = (floorY - st.v0) / 4f;
            buf.Quad(st.wall, P(0f, yB, 0f), P(0f, floorY, 0f), P(len, floorY, 0f), P(len, yB, 0f), new Vector2(0, V0), new Vector2(0, V1), new Vector2(len / 4f, V1), new Vector2(len / 4f, V0));
            const float o = 0.06f;
            // the stone climbs in steps with the ground: boards never go down into the grass on the slope's upper part
            float G(float s) => Mathf.Max(WorldGroundY(P(s, 0f, 0.15f).x, P(s, 0f, 0.15f).z), WorldGroundY(P(s, 0f, 0.8f).x, P(s, 0f, 0.8f).z));
            float Top(float s0, float s1) { float t = Mathf.Max(G(s0), Mathf.Max(G((s0 + s1) * 0.5f), G(s1))) + 0.25f; return t <= yB ? yB : Mathf.Min(floorY - 0.42f, yB + Mathf.Ceil((t - yB) / 0.3f) * 0.3f); }
            float dA = -1f, dB = -1f;   // the door's opening in it
            void Stones()
            {
                var cut = new List<float> { 0f, len }; int ns = Mathf.Max(1, Mathf.RoundToInt(len / 1.5f)); for (int k = 1; k < ns; k++) cut.Add(len * k / ns);
                if (dA > 0f) { cut.RemoveAll(x => x > dA && x < dB); cut.Add(dA); cut.Add(dB); }
                cut.Sort(); float last = -1f;
                for (int k = 0; k + 1 < cut.Count; k++)
                {
                    float s0 = cut[k], s1 = cut[k + 1]; if (s1 - s0 < 0.02f) continue; bool dr = dA > 0f && s0 > dA - 0.01f && s1 < dB + 0.01f; float t = dr ? yB : Mathf.Max(yB, Top(s0, s1));
                    float e0 = k == 0 ? -o : s0, e1 = k + 2 == cut.Count ? len + o : s1;
                    buf.Quad("stone", P(e0, foot, o), P(e0, t, o), P(e1, t, o), P(e1, foot, o), new Vector2(e0 / 2f, foot / 2f), new Vector2(e0 / 2f, t / 2f), new Vector2(e1 / 2f, t / 2f), new Vector2(e1 / 2f, foot / 2f));
                    buf.Quad("stone", P(e0, t, 0f), P(e1, t, 0f), P(e1, t, o), P(e0, t, o), new Vector2(e0 / 2f, 0), new Vector2(e1 / 2f, 0), new Vector2(e1 / 2f, 0.03f), new Vector2(e0 / 2f, 0.03f));
                    if (last >= 0f && Mathf.Abs(last - t) > 0.01f)
                    {
                        float lo = Mathf.Min(last, t), hi = Mathf.Max(last, t); Vector2 u0 = new Vector2(0f, lo / 2f), u1 = new Vector2(0f, hi / 2f), u2 = new Vector2(0.03f, hi / 2f), u3 = new Vector2(0.03f, lo / 2f);
                        if (t > last) buf.Quad("stone", P(s0, lo, 0f), P(s0, hi, 0f), P(s0, hi, o), P(s0, lo, o), u0, u1, u2, u3); else buf.Quad("stone", P(s0, lo, o), P(s0, hi, o), P(s0, hi, 0f), P(s0, lo, 0f), u3, u2, u1, u0);
                    }
                    last = t;
                }
            }
            TrimBox(buf, st.trim, P(0f, floorY - 0.2f, 0f), P(len, floorY - 0.2f, 0f), outN, 0.2f, 0.035f);
            int nb = Mathf.FloorToInt((len - 0.6f) / 2.9f); if (nb < 1) { Stones(); return; } float step = (len - 0.6f) / nb; bool door = false;
            for (int k = 0; k < nb; k++)
            {
                float cx = 0.3f + step * (k + 0.5f), g = Mathf.Max(WorldGroundY(P(cx, 0f, 0.4f).x, P(cx, 0f, 0.4f).z), WorldGroundY(P(cx, 0f, 1.2f).x, P(cx, 0f, 1.2f).z)); int r = Hash(k * 2.3f + 1.1f, st.seed % 7919 + a.x);
                if (!door && g - yB < 0.12f && g - yB > -0.45f && (r / 7) % 2 == 0)
                {
                    Vector3 p0 = P(cx - 0.47f, yB + 0.02f, 0.02f), p1 = P(cx + 0.47f, yB + 0.02f, 0.02f), up = Vector3.up * 2.05f;
                    MsDoor(buf, p0, p0 + up, p1 + up, p1, 0.94f, 2.05f, 2); CasingBoard(buf, st.trim, P(cx - 0.56f, yB, 0f), P(cx - 0.47f, yB, 0f), 2.1f, outN, 0.03f); CasingBoard(buf, st.trim, P(cx + 0.47f, yB, 0f), P(cx + 0.56f, yB, 0f), 2.1f, outN, 0.03f);
                    TrimBox(buf, st.trim, P(cx - 0.6f, yB + 2.08f, 0f), P(cx + 0.6f, yB + 2.08f, 0f), outN, 0.12f, 0.045f); door = true; dA = cx - 0.56f; dB = cx + 0.56f; continue;
                }
                float ww = (r / 13) % 3 == 0 ? 1.7f : 0.9f, sill = Mathf.Max(yB + 0.95f, Mathf.Max(Top(cx - ww * 0.5f - 0.8f, cx), Top(cx, cx + ww * 0.5f + 0.8f)) + 0.14f), wh = Mathf.Min(1.25f, floorY - 0.5f - sill);
                if (wh < 0.6f || (r / 11) % 5 == 0) continue;   // (a low sash over high stone is what a cellar has)
                Town3FlushWindow(buf, P(cx, sill, 0f), outN, ww, wh, st.trim, st.win);
            }
            Stones();
            msBasement++;
        }
    }
}
