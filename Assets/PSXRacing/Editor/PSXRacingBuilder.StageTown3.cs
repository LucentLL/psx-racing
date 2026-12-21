using System;
using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE TOWN, ROUND 3 (bldgmtn, 2026-12-21; owner: "Many buildings still need an overhaul ... all in Lake Lure/Bat
    /// Cave. They look like N64 buildings."). PSX_STAGETOWN3 (1 = NEW, 0 = OLD; unset = <see cref="Town3Default"/>),
    /// LAB row stagetown3 (a scene build). It builds on TOWN 2 (the facades, PSX_STAGETOWN2) and changes the FORMS:
    ///
    ///   * ROWS SPLIT INTO SHOPS: the map draws a row of village or downtown shops as one long footprint, and the
    ///     game built it as one long box under one roof (the 40-60 m slabs at 7,400-7,900 m). A shop row (a plain
    ///     rectangle, 15 m or more along its street) is split into bays of 6-11 m, each its own building: its own
    ///     storeys, wall, colour, trim, roof and sign. A bay deeper than it is wide turns its gable to the street,
    ///     as the village's shops do; one in two of those carries a square false front. The walls between bays are
    ///     plain (no windows), and no eave or gutter runs into the next bay.
    ///   * ROOFS WITH EDGES: a fascia board along every eave and up every rake, a gutter under each eave, a ridge
    ///     cap, a window or vent in the gable; hipped roofs get fascia and gutters round their whole edge; flat
    ///     roofs a parapet coping and a cornice; chimneys a cap.
    ///   * PORCHES: a railing with balusters and a top and bottom rail where the floor stands above the ground (a
    ///     gap for the steps), timber steps down to the ground, a fascia on the porch roof. Lake cabins and gorge
    ///     houses up to 160 m from the road take a porch two times in three (was one in three, none past 70 m).
    ///   * LONG WALLS: a pilaster board every third window bay on a wall over 12 m that is not a shop front.
    /// </summary>
    public static partial class PSXRacingBuilder
    {
        /// <summary>The switch's default when PSX_STAGETOWN3 is unset (decided by the round's pictures).</summary>
        internal const bool Town3Default = true;
        internal static bool Town3On
        {
            get
            {
                if (!Town2On) return false;
                if (town3Force >= 0) return town3Force == 1;
                string e = Environment.GetEnvironmentVariable("PSX_STAGETOWN3");
                if (e == "1") return true;
                if (e == "0") return false;
                return Town3Default;
            }
        }
        /// <summary>(proof only) PSX_STAGETOWN3=both: the round-2 town (TownOLD) and this one (TownNEW) in one scene.</summary>
        internal static bool Town3Both => Environment.GetEnvironmentVariable("PSX_STAGETOWN3") == "both";
        static int town3Force = -1;

        /// <summary>A bay cut from a shop row: the row's frame and the cut lines either side of it.</summary>
        class Town3Bay
        {
            public Vector3 cen, splitAx;
            public float u0, u1;
            public bool cutLo, cutHi;
            public int index, count;
        }

        static int t3Split, t3Bays, t3FalseFronts, t3GableWins, t3Rails, t3Steps, t3Pilasters, t3Party;

        /// <summary>Every building as the loop builds it: (its map index, the footprint, the bay it is or null).
        /// With TOWN 3 off: the map's buildings one for one.</summary>
        static List<(int, WorldBuilding, Town3Bay)> Town3Expand(WorldBuilding[] bs, bool on)
        {
            var o = new List<(int, WorldBuilding, Town3Bay)>();
            t3Split = 0; t3Bays = 0; t3FalseFronts = 0; t3GableWins = 0; t3Rails = 0; t3Steps = 0; t3Pilasters = 0; t3Party = 0;
            for (int i = 0; i < bs.Length; i++)
            {
                var b = bs[i];
                if (!on || !Town3Splits(i, b, o)) o.Add((i, b, null));
            }
            return o;
        }

        static bool Town3Splits(int i, WorldBuilding b, List<(int, WorldBuilding, Town3Bay)> o)
        {
            if (b.xz == null || b.xz.Length < 8 || b.area < 60f || b.area > 4000f) return false;
            string kind = b.kind ?? "yes", zone = b.zone ?? "lake", role = b.role ?? "";
            bool shopZone = zone == "village" || zone == "downtown" || zone == "inlet" || (zone == "batcave" && b.dist < 40f);
            if (!shopZone || role.Length > 0) return false;
            if (kind == "house" || kind == "shed" || kind == "garage" || kind == "garages" || kind == "hotel" || kind == "roof" || kind == "church" || kind == "static_caravan") return false;
            // a building the owner's video shows with its own walls or roof stays whole (it matches the video)
            var look = world.stage == StagePrefix ? VideoLook(i) : null;
            if (look != null && (look.wall != null || look.roof != null || look.pitch >= 0f)) return false;
            var ring = WorldPts(b.xz);
            Vector3 cen = Vector3.zero; foreach (var p in ring) cen += p; cen /= ring.Length;
            float sxx = 0, szz = 0, sxz = 0; foreach (var p in ring) { float dx = p.x - cen.x, dz = p.z - cen.z; sxx += dx * dx; szz += dz * dz; sxz += dx * dz; }
            float ang = 0.5f * Mathf.Atan2(2f * sxz, sxx - szz);
            Vector3 ax = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang)), az = new Vector3(-ax.z, 0, ax.x);
            float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
            foreach (var p in ring) { float u = Vector3.Dot(p - cen, ax), w = Vector3.Dot(p - cen, az); x0 = Mathf.Min(x0, u); x1 = Mathf.Max(x1, u); z0 = Mathf.Min(z0, w); z1 = Mathf.Max(z1, w); }
            if (b.area / Mathf.Max(1f, (x1 - x0) * (z1 - z0)) < 0.85f) return false;
            // the frontage: the axis that runs along the street (square to the way to the road)
            Vector3 toRoad = (b.fx * b.fx + b.fz * b.fz) > 0.25f ? new Vector3(b.fx, 0, b.fz).normalized : Vector3.zero;
            bool alongX = toRoad == Vector3.zero ? (x1 - x0) >= (z1 - z0) : Mathf.Abs(Vector3.Dot(toRoad, ax)) < Mathf.Abs(Vector3.Dot(toRoad, az));
            Vector3 sAx = alongX ? ax : az, dAx = alongX ? az : ax;
            float s0 = alongX ? x0 : z0, s1 = alongX ? x1 : z1, d0 = alongX ? z0 : x0, d1 = alongX ? z1 : x1;
            float F = s1 - s0;
            if (F < 15f) return false;
            int h = Hash(b.xz[0], b.xz[1]);
            float target = 6.5f + (h % 5) * 0.9f;   // 6.5 - 10.1 m a shop
            int n = Mathf.Clamp(Mathf.RoundToInt(F / target), 2, 9);
            var wts = new float[n]; float sum = 0f;
            for (int k = 0; k < n; k++) { int hk = Hash(k * 3.1f + 0.5f, (h % 1000) + 0.25f); wts[k] = 0.78f + 0.44f * ((hk / 7) % 97) / 96f; sum += wts[k]; }
            float s = s0;
            for (int k = 0; k < n; k++)
            {
                float w = F * wts[k] / sum, sb = k == n - 1 ? s1 : s + w;
                Vector3 P(float su, float dv) => cen + sAx * su + dAx * dv;
                var c = new[] { P(s, d0), P(sb, d0), P(sb, d1), P(s, d1) };
                var nb = new WorldBuilding
                {
                    xz = new[] { c[0].x, c[0].z, c[1].x, c[1].z, c[2].x, c[2].z, c[3].x, c[3].z },
                    kind = b.kind, levels = b.levels, roof = b.roof, height = b.height, st = b.st, side = b.side, dist = b.dist,
                    area = (sb - s) * (d1 - d0), zone = b.zone, role = b.role, fx = b.fx, fz = b.fz,
                };
                // the bay's own ground (the row's lowest and highest would sink or lift every bay on a slope)
                float gl = float.MaxValue, gh = float.MinValue;
                foreach (var q in c) { float g = WorldGroundY(q.x, q.z); gl = Mathf.Min(gl, g); gh = Mathf.Max(gh, g); }
                { var m = P((s + sb) * 0.5f, (d0 + d1) * 0.5f); float g = WorldGroundY(m.x, m.z); gl = Mathf.Min(gl, g); gh = Mathf.Max(gh, g); }
                nb.g0 = Mathf.Max(b.g0, gl); nb.g1 = Mathf.Min(b.g1, gh); if (nb.g1 < nb.g0) nb.g1 = nb.g0;
                o.Add((i, nb, new Town3Bay { cen = cen, splitAx = sAx, u0 = s, u1 = sb, cutLo = k > 0, cutHi = k < n - 1, index = k, count = n }));
                s = sb;
            }
            t3Split++; t3Bays += n;
            return true;
        }

        /// <summary>Is p on (or within <paramref name="tol"/> of) a cut line between this bay and its neighbour?</summary>
        static bool Town3PartyAt(Town3Bay bay, Vector3 p, float tol = 0.6f)
        {
            if (bay == null) return false;
            float u = Vector3.Dot(new Vector3(p.x - bay.cen.x, 0, p.z - bay.cen.z), bay.splitAx);
            return (bay.cutLo && Mathf.Abs(u - bay.u0) < tol) || (bay.cutHi && Mathf.Abs(u - bay.u1) < tol);
        }

        static bool Town3PartyEdge(Town3Bay bay, Vector3 a, Vector3 c) => bay != null && Town3PartyAt(bay, a, 0.05f) && Town3PartyAt(bay, c, 0.05f)
            && Mathf.Abs(Vector3.Dot(new Vector3(a.x - c.x, 0, a.z - c.z), bay.splitAx)) < 0.05f;

        /// <summary>A wall between two bays: the wall art only, floor to top (no openings, no trim).</summary>
        static void Town3PartyWall(TownBuf buf, string wallKey, Vector3 a, Vector3 c, float floorY, float top)
        {
            const float tile = 4f;
            float len = Vector3.Distance(new Vector3(a.x, 0, a.z), new Vector3(c.x, 0, c.z));
            buf.Quad(wallKey, new Vector3(a.x, floorY, a.z), new Vector3(a.x, top, a.z), new Vector3(c.x, top, c.z), new Vector3(c.x, floorY, c.z),
                     new Vector2(0, floorY / tile), new Vector2(0, top / tile), new Vector2(len / tile, top / tile), new Vector2(len / tile, floorY / tile));
            t3Party++;
        }

        /// <summary>A board along a straight edge a-b, hanging down from it: <paramref name="h"/> deep, <paramref name="t"/>
        /// thick, its face toward <paramref name="outward"/> (horizontal).</summary>
        static void Town3EdgeBoard(TownBuf buf, string k, Vector3 a, Vector3 b, Vector3 outward, float h, float t, float drop = 0f)
        {
            Vector3 d = b - a; float L = d.magnitude; if (L < 0.05f) return; d /= L;
            Vector3 o = new Vector3(outward.x, 0, outward.z).normalized;
            Vector3 up = Vector3.Cross(d, o).normalized; if (up.y < 0) up = -up;
            Vector3 c = (a + b) * 0.5f - up * (h * 0.5f + drop) + o * (t * 0.5f);
            buf.Box(k, c, d, up, Vector3.Cross(d, up).normalized, L * 0.5f, h * 0.5f, t * 0.5f);
        }

        /// <summary>A window set flush in a gable or false front (no reveal can be cut in a single face): the glass
        /// cell a hair proud of the face, its casing and sill boards round it. p = the bottom centre on the face.</summary>
        static void Town3FlushWindow(TownBuf buf, Vector3 p, Vector3 outN, float w, float h, string trimKey, int winCell)
        {
            Vector3 o = new Vector3(outN.x, 0, outN.z).normalized;
            Vector3 dir = new Vector3(o.z, 0, -o.x);   // so that outN = (-dir.z, 0, dir.x)
            Vector3 A = p - dir * (w * 0.5f) + o * 0.02f, B = p + dir * (w * 0.5f) + o * 0.02f, up = Vector3.up * h;
            var r = Town2Cell('w', winCell);
            buf.Quad("open", A, A + up, B + up, B, new Vector2(r.x, r.y), new Vector2(r.x, r.w), new Vector2(r.z, r.w), new Vector2(r.z, r.y));
            const float cw = 0.09f, cp = 0.03f;
            CasingBoard(buf, trimKey, p - dir * (w * 0.5f + cw), p - dir * (w * 0.5f), h + cw, o, cp);
            CasingBoard(buf, trimKey, p + dir * (w * 0.5f), p + dir * (w * 0.5f + cw), h + cw, o, cp);
            TrimBox(buf, trimKey, p - dir * (w * 0.5f + cw + 0.03f) + Vector3.up * h, p + dir * (w * 0.5f + cw + 0.03f) + Vector3.up * h, o, cw + 0.03f, cp + 0.012f);
            TrimBox(buf, trimKey, p - dir * (w * 0.5f + 0.12f) - Vector3.up * 0.06f, p + dir * (w * 0.5f + 0.12f) - Vector3.up * 0.06f, o, 0.06f, 0.07f);
            t3GableWins++;
        }

        /// <summary>
        /// A GABLE ROOF over the oriented box (x along <paramref name="ax"/>, the ridge along x): its overhang held to 0
        /// where it meets the next bay, fascia boards along the eaves and up the rakes, gutters, a ridge cap, the gable
        /// triangles in the wall art with a window where there is height for one, a false front on a shop bay's street
        /// gable (one in two), and a capped chimney on a house. Returns how many chimneys.
        /// </summary>
        static int Town3GableRoof(TownBuf buf, Vector3 cen, Vector3 ax, Vector3 az, float x0, float x1, float z0, float z1,
                                  float eave, float pitchDeg, string roofMat, string gableWall, string trimKey, int winCell,
                                  Town3Bay bay, int h, bool shop, bool chimneyOk, Vector3 toRoad)
        {
            const float ov = 0.4f;
            Vector3 Pt(float u, float w, float y) => cen + ax * u + az * w + Vector3.up * y;
            float zm = (z0 + z1) * 0.5f, half = (z1 - z0) * 0.5f;
            float rise = Mathf.Tan(pitchDeg * Mathf.Deg2Rad) * half, ridge = eave + rise;
            // which ends front the street, which meet a neighbour
            bool partyX0 = Town3PartyAt(bay, Pt(x0, zm, 0)), partyX1 = Town3PartyAt(bay, Pt(x1, zm, 0));
            bool partyZ0 = Town3PartyAt(bay, Pt((x0 + x1) * 0.5f, z0, 0)), partyZ1 = Town3PartyAt(bay, Pt((x0 + x1) * 0.5f, z1, 0));
            int ffEnd = 0;   // -1 = a false front at x0, +1 at x1
            if (shop && bay != null && ((h / 61) % 2 == 0))
            {
                if (!partyX0 && Vector3.Dot(-ax, toRoad) > 0.6f) ffEnd = -1;
                else if (!partyX1 && Vector3.Dot(ax, toRoad) > 0.6f) ffEnd = 1;
            }
            float ox0 = partyX0 || ffEnd == -1 ? 0f : ov, ox1 = partyX1 || ffEnd == 1 ? 0f : ov;
            float oz0 = partyZ0 ? 0f : ov, oz1 = partyZ1 ? 0f : ov;
            float slope = rise / Mathf.Max(0.5f, half);
            float yE0 = eave - oz0 * slope, yE1 = eave - oz1 * slope;
            var e0 = Pt(x0 - ox0, z0 - oz0, yE0); var e1 = Pt(x1 + ox1, z0 - oz0, yE0);
            var e2 = Pt(x1 + ox1, z1 + oz1, yE1); var e3 = Pt(x0 - ox0, z1 + oz1, yE1);
            var r0 = Pt(x0 - ox0, zm, ridge); var r1 = Pt(x1 + ox1, zm, ridge);
            float tile = roofMat == "shingle" || roofMat == "tilered" ? 3f : 2.5f;
            float ru = x1 - x0 + ox0 + ox1;
            float rw0 = Vector3.Distance(e0, r0), rw1 = Vector3.Distance(e3, r0);
            buf.QuadR(roofMat, e0, r0, r1, e1, Vector2.zero, new Vector2(0, rw0 / tile), new Vector2(ru / tile, rw0 / tile), new Vector2(ru / tile, 0));
            buf.QuadR(roofMat, e2, r1, r0, e3, Vector2.zero, new Vector2(0, rw1 / tile), new Vector2(ru / tile, rw1 / tile), new Vector2(ru / tile, 0));
            buf.QuadR("trim", e1, r1, r0, e0, Vector2.zero, new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0));
            buf.QuadR("trim", e3, r0, r1, e2, Vector2.zero, new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0));
            // the roof's edges: fascia along the eaves (and a gutter under it), boards up the rakes, a ridge cap
            if (oz0 > 0f) { Town3EdgeBoard(buf, trimKey, e0, e1, -az, 0.20f, 0.03f); Town3EdgeBoard(buf, "downspout", e0 + ax * 0.02f, e1 - ax * 0.02f, -az, 0.10f, 0.11f, 0.08f); }
            if (oz1 > 0f) { Town3EdgeBoard(buf, trimKey, e3, e2, az, 0.20f, 0.03f); Town3EdgeBoard(buf, "downspout", e3 + ax * 0.02f, e2 - ax * 0.02f, az, 0.10f, 0.11f, 0.08f); }
            if (ox0 > 0f) { Town3EdgeBoard(buf, trimKey, e0, r0, -ax, 0.18f, 0.035f); Town3EdgeBoard(buf, trimKey, r0, e3, -ax, 0.18f, 0.035f); }
            if (ox1 > 0f) { Town3EdgeBoard(buf, trimKey, e1, r1, ax, 0.18f, 0.035f); Town3EdgeBoard(buf, trimKey, r1, e2, ax, 0.18f, 0.035f); }
            buf.Box(roofMat, Pt((x0 - ox0 + x1 + ox1) * 0.5f, zm, ridge + 0.03f), ax, Vector3.up, az, ru * 0.5f, 0.045f, 0.14f, 0.4f);
            // the gable triangles in the wall art (a 4 m tile on the wall's own world height, as TOWN 2's walls)
            const float gt = 4f;
            float gv0 = eave / gt;
            foreach (int end in new[] { -1, 1 })
            {
                float u = end < 0 ? x0 : x1;
                var g0 = Pt(u, z0, eave); var g1 = Pt(u, z1, eave); var g2 = Pt(u, zm, ridge);
                if (end < 0) buf.Tri(gableWall, g1, g0, g2, new Vector2(0, gv0), new Vector2((z1 - z0) / gt, gv0), new Vector2((z1 - z0) / (2f * gt), gv0 + rise / gt));
                else buf.Tri(gableWall, g0, g1, g2, new Vector2(0, gv0), new Vector2((z1 - z0) / gt, gv0), new Vector2((z1 - z0) / (2f * gt), gv0 + rise / gt));
                bool party = end < 0 ? partyX0 : partyX1;
                if (party) continue;
                Vector3 outN = ax * end;
                if (ffEnd == end)
                {
                    // the false front: the street wall carried up square past the ridge, a cornice and a coping on top
                    float top = Mathf.Max(ridge + 0.55f, eave + 1.3f);
                    float wA = z0 - 0.06f, wB = z1 + 0.06f;
                    Vector3 F(float w, float y, float off) => Pt(u, w, y) + outN * off;
                    // front (its face out), back (seen from behind, over the roof), the two ends and the top
                    // (a wall runs with its outside on the left of travel: at x0 (out = -ax) from z0 to z1, at x1 the other way)
                    float ws = end < 0 ? wA : wB, we = end < 0 ? wB : wA;
                    buf.Quad(gableWall, F(ws, eave, 0.012f), F(ws, top, 0.012f), F(we, top, 0.012f), F(we, eave, 0.012f),
                             new Vector2(0, eave / gt), new Vector2(0, top / gt), new Vector2((wB - wA) / gt, top / gt), new Vector2((wB - wA) / gt, eave / gt));
                    buf.QuadR(gableWall, F(ws, eave, -0.14f), F(ws, top, -0.14f), F(we, top, -0.14f), F(we, eave, -0.14f),
                              new Vector2(0, eave / gt), new Vector2(0, top / gt), new Vector2((wB - wA) / gt, top / gt), new Vector2((wB - wA) / gt, eave / gt));
                    foreach (float w in new[] { wA, wB })
                        buf.Box(trimKey, Pt(u, w, (eave + top) * 0.5f) - outN * 0.064f, az, Vector3.up, ax, 0.03f, (top - eave) * 0.5f, 0.08f);
                    buf.Box(trimKey, Pt(u, zm, top + 0.05f) - outN * 0.064f, az, Vector3.up, ax, (wB - wA) * 0.5f + 0.1f, 0.05f, 0.14f);
                    // the cornice: a board proud of the face under the coping
                    Vector3 c0 = F(ws, top - 0.34f, 0.012f), c1 = F(we, top - 0.34f, 0.012f);
                    TrimBox(buf, trimKey, c0, c1, outN, 0.3f, 0.09f);
                    if (top - eave > 1.6f) Town3FlushWindow(buf, Pt(u, zm, eave + 0.3f) + outN * 0.012f, outN, 1.1f, Mathf.Min(1.1f, top - eave - 1.0f), trimKey, winCell);
                    t3FalseFronts++;
                    continue;
                }
                if (rise >= 1.6f)
                {
                    float wh = Mathf.Min(1.15f, rise * 0.48f), ww = Mathf.Min(0.85f, wh * 0.75f);
                    Town3FlushWindow(buf, Pt(u, zm, eave + 0.3f), outN, ww, wh, trimKey, winCell);
                }
            }
            int chim = 0;
            if (chimneyOk && x1 - x0 > 6f)
            {
                float cy0 = eave - 0.4f, cy1 = ridge + 0.9f;
                Vector3 cc = Pt(x0 + 1.1f, zm + (z1 - z0) * 0.12f, (cy0 + cy1) * 0.5f);
                buf.Box("t3chimney", cc, ax, Vector3.up, az, 0.42f, (cy1 - cy0) * 0.5f, 0.42f);
                buf.Box("stone", Pt(x0 + 1.1f, zm + (z1 - z0) * 0.12f, cy1 + 0.05f), ax, Vector3.up, az, 0.5f, 0.06f, 0.5f, 0.5f);
                chim = 1;
            }
            return chim;
        }

        /// <summary>A hipped roof's edge (after <see cref="HipRoof"/>): fascia and a gutter round the whole eave.</summary>
        static void Town3HipEdges(TownBuf buf, List<Vector3> ring, float eave, float pitchDeg, string trimKey)
        {
            const float ov = 0.45f;   // HipRoof's own overhang
            float yOut = eave - ov * Mathf.Tan(pitchDeg * Mathf.Deg2Rad);
            var outer = RingOffset(ring, ov);
            int n = ring.Count;
            for (int i = 0; i < n; i++)
            {
                Vector3 a = outer[i] + Vector3.up * yOut, c = outer[(i + 1) % n] + Vector3.up * yOut;
                Vector3 e = c - a; e.y = 0; if (e.sqrMagnitude < 0.04f) continue;
                Vector3 outN = new Vector3(-e.z, 0, e.x).normalized;
                Town3EdgeBoard(buf, trimKey, a, c, outN, 0.20f, 0.03f);
                Vector3 inset = e.normalized * 0.03f;
                Town3EdgeBoard(buf, "downspout", a + inset, c - inset, outN, 0.10f, 0.11f, 0.08f);
            }
        }

        /// <summary>A flat roof's edge: a coping on the parapet, proud both sides, and a cornice board under it.</summary>
        static void Town3FlatEdges(TownBuf buf, List<Vector3> ring, float parapetTop, string trimKey)
        {
            int n = ring.Count;
            for (int i = 0; i < n; i++)
            {
                Vector3 a = ring[i], c = ring[(i + 1) % n];
                Vector3 e = new Vector3(c.x - a.x, 0, c.z - a.z); float L = e.magnitude; if (L < 0.3f) continue;
                Vector3 d = e / L, outN = new Vector3(-d.z, 0, d.x);
                Vector3 mid = new Vector3((a.x + c.x) * 0.5f, parapetTop + 0.05f, (a.z + c.z) * 0.5f);
                buf.Box("concrete", mid, d, Vector3.up, outN, L * 0.5f + 0.1f, 0.06f, 0.16f, 0.5f);
                TrimBox(buf, trimKey, new Vector3(a.x, parapetTop - 0.36f, a.z), new Vector3(c.x, parapetTop - 0.36f, c.z), outN, 0.3f, 0.1f);
            }
        }

        /// <summary>A porch's extras: a railing (top and bottom rails, balusters at 0.3 m) along its front and ends where
        /// the floor stands 0.35 m or more over the ground, with a gap for the steps; timber steps down to the
        /// ground at the gap (none that would reach the shoulder); a fascia on the porch roof's front edge.</summary>
        static void Town3PorchExtras(TownBuf buf, Vector3 pa, Vector3 pc, Vector3 fa, Vector3 fc, Vector3 dir, Vector3 outN,
                                     float floorY, float py, string trimKey, bool veranda, float halfW)
        {
            float len = Vector3.Distance(new Vector3(fa.x, 0, fa.z), new Vector3(fc.x, 0, fc.z));
            // the porch roof's front edge
            Town3EdgeBoard(buf, trimKey, new Vector3(fa.x, py + 0.02f, fa.z) + outN * 0.02f, new Vector3(fc.x, py + 0.02f, fc.z) + outN * 0.02f, outN, 0.2f, 0.03f);
            // the skirt: boards from the porch floor down into the ground along its front and ends (the floor stood on
            // posts alone, a sheet in the air seen from the road)
            float SkirtFoot(Vector3 p) => Mathf.Min(floorY - 0.05f, WorldGroundY(p.x, p.z) - 0.25f);
            void Skirt(Vector3 s0, Vector3 s1)
            {
                float top = floorY - 0.03f, b0 = SkirtFoot(s0), b1 = SkirtFoot(s1);
                if (top - Mathf.Min(b0, b1) < 0.12f) return;
                float L = Vector3.Distance(new Vector3(s0.x, 0, s0.z), new Vector3(s1.x, 0, s1.z));
                buf.Quad("planks", new Vector3(s0.x, b0, s0.z), new Vector3(s0.x, top, s0.z), new Vector3(s1.x, top, s1.z), new Vector3(s1.x, b1, s1.z),
                         new Vector2(0, b0 / 2f), new Vector2(0, top / 2f), new Vector2(L / 2f, top / 2f), new Vector2(L / 2f, b1 / 2f));
            }
            if (!veranda) { Skirt(fa, fc); Skirt(pa, fa); Skirt(fc, pc); }
            Vector3 mid = Vector3.Lerp(fa, fc, 0.5f);
            float gMid = WorldGroundY(mid.x + outN.x * 0.6f, mid.z + outN.z * 0.6f);
            float lift = floorY - gMid;
            const float gap = 1.3f;
            if (lift >= 0.35f && len >= 2.4f)
            {
                // the railing along the front, either side of the steps' gap, and the two ends back to the wall
                void Rail(Vector3 r0, Vector3 r1)
                {
                    Vector3 d = r1 - r0; d.y = 0; float L = d.magnitude; if (L < 0.3f) return; d /= L;
                    Vector3 o = new Vector3(-d.z, 0, d.x);
                    Vector3 m = (r0 + r1) * 0.5f;
                    buf.Box(trimKey, new Vector3(m.x, floorY + 0.92f, m.z), d, Vector3.up, o, L * 0.5f, 0.035f, 0.05f);
                    buf.Box(trimKey, new Vector3(m.x, floorY + 0.10f, m.z), d, Vector3.up, o, L * 0.5f, 0.03f, 0.04f);
                    int nbal = Mathf.Max(1, Mathf.FloorToInt(L / 0.3f));
                    for (int k = 1; k < nbal; k++)
                    {
                        Vector3 q = Vector3.Lerp(r0, r1, k / (float)nbal);
                        buf.Box(trimKey, new Vector3(q.x, floorY + 0.51f, q.z), d, Vector3.up, o, 0.02f, 0.38f, 0.02f);
                    }
                }
                Vector3 f0 = fa - outN * 0.15f, f1 = fc - outN * 0.15f;
                Vector3 g0 = mid - dir * (gap * 0.5f) - outN * 0.15f, g1 = mid + dir * (gap * 0.5f) - outN * 0.15f;
                Rail(f0, g0); Rail(g1, f1);
                Rail(pa - outN * 0.0f + outN * 0.05f, f0); Rail(f1, pc + outN * 0.05f);
                t3Rails++;
                // the steps: risers of at most 0.19 m, treads 0.28 m, out from the porch's front at the gap
                int nSteps = Mathf.Clamp(Mathf.CeilToInt(lift / 0.19f) - 1, 1, 8);
                float rise = lift / (nSteps + 1);
                Vector3 far = mid + outN * (0.28f * nSteps + 0.1f);
                if (!StageCorridor(far.x, far.z, halfW + 1.0f, out _))
                {
                    for (int k = 0; k < nSteps; k++)
                    {
                        float top = floorY - rise * (k + 1);
                        Vector3 c = mid + outN * (0.14f + 0.28f * k + 0.05f);
                        float bottom = WorldGroundY(c.x, c.z) - 0.3f;
                        if (top - bottom < 0.05f) break;
                        buf.Box("planks", new Vector3(c.x, (top + bottom) * 0.5f, c.z), dir, Vector3.up, outN, gap * 0.5f - 0.05f, (top - bottom) * 0.5f, 0.15f, 0.5f);
                    }
                    t3Steps++;
                }
            }
        }

        /// <summary>Pilaster boards on a long wall that is not a shop front: one at every third window bay's edge (the
        /// same bay grid TOWN 2's windows stand on, so a board never crosses a window).</summary>
        static void Town3Pilasters(TownBuf buf, Vector3 a, Vector3 dir, Vector3 outN, float len, float floorY, float top, float bay, string trimKey)
        {
            if (len < 12f) return;
            int nb = Mathf.FloorToInt((len - 0.7f) / bay);
            float start = (len - nb * bay) * 0.5f;
            for (int k = 3; k < nb; k += 3)
            {
                float s = start + bay * k;
                Vector3 p = a + dir * s;
                buf.Box(trimKey, new Vector3(p.x, (floorY + top) * 0.5f, p.z) + outN * 0.04f, dir, Vector3.up, outN, 0.13f, (top - floorY) * 0.5f, 0.04f);
                t3Pilasters++;
            }
        }

        static string Town3Summary() =>
            $"TOWN 3 (PSX_STAGETOWN3): {t3Split} shop rows split into {t3Bays} bays ({t3Party} walls between bays), {t3FalseFronts} false fronts, " +
            $"{t3GableWins} gable / front windows, {t3Rails} porch railings, {t3Steps} porch steps, {t3Pilasters} pilasters.";
    }
}
