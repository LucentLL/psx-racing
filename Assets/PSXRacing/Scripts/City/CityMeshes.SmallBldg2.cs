using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// SMALL BUILDINGS 2 (agent BLDGCLT, 2026-12-21; PSX_CITY_SMALLBLDG2, ON unless "0" since INTEG-4).
    /// The owner, 12-21: "Many buildings still need an overhaul. Mostly smaller one in
    /// Charlotte ... They look like N64 buildings." What made a house read as N64 (the
    /// BEFORE frames, SP\fleet1221\bldgclt\WHY_N64.md):
    ///   - its siding was a 64 px code-drawn repeat over 6 m x 3.1 m (11 texels a metre;
    ///     Enhanced 21) - laps a hand wide, blurred, the same on every house;
    ///   - every window was that texture's own window cell PAINTED FLAT on the wall
    ///     (24 x 32 texels for a whole window): no recess, no casing, no sill;
    ///   - the roof was a sheet with no edge: no fascia, no gutter, no downspout, no
    ///     corner boards, no door surround.
    /// This draws, on one new kit slot (<see cref="Slot.HouseDetail"/>, one material,
    /// Art/City/city_house_detail.png, tools/city/house_detail_atlas.py):
    ///   - lap siding at 0.10 m exposure, 320 texels a metre, in pieces of 1.6 m at most
    ///     from the house's floor (the laps run on round the walls and up the gables);
    ///   - every house window as GEOMETRY: the wall cut round it, the sash 0.10 m back in
    ///     the wall (two or three sashes and a mullion in a wide opening), jambs, head and
    ///     sill reveal, a casing 2.5 cm proud and a projecting sill (siding houses); on a
    ///     brick or stone house the reveals in the masonry (the rowlock sill and soldier
    ///     lintel as before); the sash by era (6-over-6, 1-over-1, craftsman 3-over-1);
    ///   - the front door as a panelled or half-glass door in a proud surround with a head;
    ///   - corner boards on siding walls; fascia boards and K gutters on every eave line,
    ///     rake boards up the gables, a downspout at a gutter's end.
    /// Lit windows at night: the slot carries its own night mask (glass only), keyed by the
    /// shader's world cell, so the era rule (yellow homes) holds. Near houses only (the
    /// 45 m street rule the parts use); far proxies and the skyline build as before.
    /// OFF: not one vertex changes (the slot stays empty; tiles identical).
    /// </summary>
    public static partial class CityMeshes
    {
        public static bool SmallBldg2On = System.Environment.GetEnvironmentVariable("PSX_CITY_SMALLBLDG2") != "0";   // (INTEG-4, PC136) ON for the bake and the player; PSX_CITY_SMALLBLDG2=0: the old houses
        /// <summary>The churches' nave and the small brick buildings in the owner's PBR brick (with SmallBldg2On):
        /// OFF unless "1" - the frames of 12-21 showed them mixed (cleaner windows, flatter brick at range, the
        /// church's tall windows less ornate), so the houses can ship without them.</summary>
        public static bool SmallBldg2BrickOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SB2BRICK") == "1";
        static bool Sb2BrickHere => Sb2Here && SmallBldg2BrickOn;
        /// <summary>Counters for the hand-back (reset by nobody: per process).</summary>
        public static int Sb2Windows, Sb2Doors, Sb2Gutters, Sb2CornerCount;

        /// <summary>Is the wall being emitted drawn with the detail slot (a tile build, not a far proxy)?</summary>
        static bool Sb2Here => SmallBldg2On && !skylineBuild && !proxyBuild;

        // ---- the atlas (tools/city/house_detail_atlas.py) ----
        const float Sb2SidU = 3.2f, Sb2SidV = 1.6f;          // one repeat of the siding (m)
        const float Sb2SidV0 = 0.5f, Sb2SidV1 = 1.0f;
        const float Sb2TrimV0 = 0.462f, Sb2TrimV1 = 0.478f;  // inside the trim strip (0.455 .. 0.485)
        const float Sb2CellV0 = 5f / 1024f, Sb2CellV1 = 425f / 1024f;
        const int Sb2Sash66 = 0, Sb2Sash11 = 1, Sb2Sash31 = 2, Sb2Door6 = 3, Sb2DoorGlass = 4;
        static float Sb2CellU0(int k) => (k * 204 + 6) / 1024f;
        static float Sb2CellU1(int k) => ((k + 1) * 204 - 6) / 1024f;

        // ---- sizes (m) ----
        const float Sb2Recess = 0.10f, Sb2CasingW = 0.10f, Sb2CasingOut = 0.025f, Sb2HeadH = 0.14f;
        const float Sb2CornerW = 0.12f, Sb2CornerOut = 0.022f;

        static Bucket Sb2B => buckets[(int)Slot.HouseDetail];
        /// <summary>A house roof's bucket: the shingles (switch on, a tile build) or the old roof tiles.</summary>
        static Bucket Sb2Roof => buckets[(int)(Sb2Here ? Slot.HouseShingle : Slot.RoofTiles)];
        /// <summary>White paint (BLDGCLT-3: x1.16 - the trim read grey in shade at x1.0).</summary>
        static readonly Color32 Sb2White = new Color32(148, 148, 146, 0);
        static readonly Color32 Sb2Sash = new Color32(136, 136, 134, 0);

        /// <summary>A quad a b c d (in order round its edge) that faces <paramref name="n"/>.</summary>
        static void Sb2Face(Bucket bk, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n,
                            Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
        {
            // (Bucket.Quad(a, b, c, d) shows the side where Cross(b - a, c - a) points away)
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), n) > 0f) bk.Quad(a, d, c, b, ua, ud, uc, ub);
            else bk.Quad(a, b, c, d, ua, ub, uc, ud);
        }

        /// <summary>A trim board's face (white paint, the trim strip).</summary>
        static void Sb2Trim(TileMeshes tm, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n)
        {
            float len = Mathf.Max(Vector3.Distance(a, b), Vector3.Distance(b, c)) / Sb2SidU;
            Sb2Face(Sb2B, a, b, c, d, n, new Vector2(0f, Sb2TrimV0), new Vector2(len, Sb2TrimV0), new Vector2(len, Sb2TrimV1), new Vector2(0f, Sb2TrimV1));
        }

        /// <summary>A box of trim, plan corners p (from) .. q (to) on the wall, standing
        /// <paramref name="out_"/> proud of it, from ya to yb: its front, its two ends, its top.</summary>
        static void Sb2Board(TileMeshes tm, Vector2 p, Vector2 q, float ya, float yb, Vector2 n, float out_, bool top, bool bottom, bool ends = false)
        {
            Vector2 po = p + n * out_, qo = q + n * out_;
            Vector3 N = new Vector3(n.x, 0f, n.y);
            Vector2 dir = (q - p).normalized; Vector3 D = new Vector3(dir.x, 0f, dir.y);
            Sb2Trim(tm, L(po, ya, tm), L(qo, ya, tm), L(qo, yb, tm), L(po, yb, tm), N);
            // (BLDGCLT-3, the cost cut: a board under 5 cm thick has no end faces - a casing's or a
            // fascia's 2.5 cm edge is a pixel or less from the street)
            if (ends || out_ >= 0.09f)
            {
                Sb2Trim(tm, L(p, ya, tm), L(po, ya, tm), L(po, yb, tm), L(p, yb, tm), -D);
                Sb2Trim(tm, L(q, ya, tm), L(qo, ya, tm), L(qo, yb, tm), L(q, yb, tm), D);
            }
            if (top) Sb2Trim(tm, L(p, yb, tm), L(q, yb, tm), L(qo, yb, tm), L(po, yb, tm), Vector3.up);
            if (bottom) Sb2Trim(tm, L(p, ya, tm), L(q, ya, tm), L(qo, ya, tm), L(po, ya, tm), Vector3.down);
        }

        // =====================================================================
        //  SIDING
        // =====================================================================
        /// <summary>Lap siding on the wall a..c from ya to yb, u by the plan position (so the
        /// laps' grain runs on round a corner), v from <paramref name="yRef"/> (the floor), cut at
        /// every 1.6 m so no piece crosses the atlas's edge.</summary>
        static void Sb2Siding(TileMeshes tm, Vector2 a, Vector2 c, float ya, float yb, Vector2 outward, float yRef)
        {
            if (yb <= ya + 0.002f || (c - a).sqrMagnitude < 1e-6f) return;
            Vector2 dir = (c - a).normalized;
            float ua = Vector2.Dot(a, dir) / Sb2SidU, uc = Vector2.Dot(c, dir) / Sb2SidU;
            float o = Mathf.Floor(Mathf.Min(ua, uc)); ua -= o; uc -= o;
            float y = ya;
            int guard = 0;
            while (y < yb - 0.001f && guard++ < 64)
            {
                float k = Mathf.Floor((y - yRef) / Sb2SidV + 1e-4f);
                float top = Mathf.Min(yb, yRef + (k + 1f) * Sb2SidV);
                float v0 = Sb2SidV0 + ((y - yRef) / Sb2SidV - k) * (Sb2SidV1 - Sb2SidV0);
                float v1 = Sb2SidV0 + ((top - yRef) / Sb2SidV - k) * (Sb2SidV1 - Sb2SidV0);
                Sb2B.Wall(L(a, 0f, tm), L(c, 0f, tm), y, top, outward, ua, uc, Mathf.Clamp(v0, Sb2SidV0, Sb2SidV1), Mathf.Clamp(v1, Sb2SidV0, Sb2SidV1));
                y = top;
            }
        }

        /// <summary>The siding's gable triangle (a, apex, c; a and c at the eave), in bands at the
        /// siding's 1.6 m cuts measured from <paramref name="yRef"/>.</summary>
        static void Sb2GableTri(TileMeshes tm, Vector2 a, Vector2 apex, Vector2 c, float eave, float ridge, float yRef)
        {
            float rise = ridge - eave;
            if (rise < 0.01f) return;
            Vector2 dir = (c - a).normalized;
            float uO = Mathf.Floor(Vector2.Dot(a, dir) / Sb2SidU);
            float U(Vector2 p) => Vector2.Dot(p, dir) / Sb2SidU - uO;
            float y = eave; int guard = 0;
            while (y < ridge - 0.004f && guard++ < 32)
            {
                float k = Mathf.Floor((y - yRef) / Sb2SidV + 1e-4f);
                float t = Mathf.Min(ridge, yRef + (k + 1f) * Sb2SidV);
                float f0 = (y - eave) / rise, f1 = (t - eave) / rise;
                Vector2 la = Vector2.Lerp(a, apex, f0), ra = Vector2.Lerp(c, apex, f0);
                Vector2 lb = Vector2.Lerp(a, apex, f1), rb = Vector2.Lerp(c, apex, f1);
                float v0 = Sb2SidV0 + ((y - yRef) / Sb2SidV - k) * 0.5f, v1 = Sb2SidV0 + ((t - yRef) / Sb2SidV - k) * 0.5f;
                v0 = Mathf.Clamp(v0, Sb2SidV0, Sb2SidV1); v1 = Mathf.Clamp(v1, Sb2SidV0, Sb2SidV1);
                if (f1 >= 0.9999f)
                    Sb2B.Tri(L(la, y, tm), L(apex, ridge, tm), L(ra, y, tm), new Vector2(U(la), v0), new Vector2(U(apex), v1), new Vector2(U(ra), v0));
                else
                {
                    Sb2B.Tri(L(la, y, tm), L(lb, t, tm), L(ra, y, tm), new Vector2(U(la), v0), new Vector2(U(lb), v1), new Vector2(U(ra), v0));
                    Sb2B.Tri(L(lb, t, tm), L(rb, t, tm), L(ra, y, tm), new Vector2(U(lb), v1), new Vector2(U(rb), v1), new Vector2(U(ra), v0));
                }
                y = t;
            }
        }

        /// <summary>The floor the siding's laps count from (the house being emitted).</summary>
        static float Sb2Ref() => float.IsNaN(houseFloorY) ? 0f : houseFloorY;

        // =====================================================================
        //  WINDOWS
        // =====================================================================
        /// <summary>The sash a house wears, by its era and a hash: pre-war and mill houses
        /// 6-over-6 or craftsman 3-over-1; ranches 1-over-1; newer houses 1-over-1 or 6-over-6.</summary>
        static int Sb2SashOf(Vector2 c)
        {
            uint h = HouseHash(Mathf.RoundToInt(c.x * 2f), Mathf.RoundToInt(c.y * 2f), 211u);
            int era = hmActive ? hm.era : (houseEra == EraPrewar ? HmPrewar : houseEra == EraRanch ? HmRanch : Hm1990);
            if (era <= HmMill) return (h & 1u) == 0u ? Sb2Sash66 : Sb2Sash31;
            if (era == HmRanch || era == Hm1970) return (h & 3u) == 0u ? Sb2Sash66 : Sb2Sash11;
            return (h & 1u) == 0u ? Sb2Sash66 : Sb2Sash11;
        }

        /// <summary>One window band ws..we of a siding wall a..c: the siding between the
        /// openings, and a recessed window in each of <paramref name="bays"/> bays (the same
        /// openings the painted cells had: the shutters and porches still fit).</summary>
        static void Sb2Band(TileMeshes tm, Vector2 a, Vector2 c, float ws, float we, Vector2 outward, int bays, float yRef)
        {
            float W = Vector2.Distance(a, c);
            Vector2 dir = (c - a) / W;
            float bw = W / bays, half = bw * (HouseWinU1 - HouseWinU0) * 0.5f, x = 0f;
            var tint = Bucket.Tint;
            if (!Sb2SeenFromStreet(outward))
            {
                // BLDGCLT-3 (the cost cut): a wall that faces away from every street - its windows are the sash on
                // the wall with a casing frame round it, no cut and no reveals (four quads, not fourteen)
                Sb2Siding(tm, a, c, ws, we, outward, yRef);
                for (int i = 0; i < bays; i++)
                {
                    float xm = bw * (i + 0.5f);
                    if (HouseGarHits(a + dir * (xm - half), a + dir * (xm + half), ws, outward, Sb2CasingW)) { HouseWinLaid--; continue; }
                    Sb2FlatWindow(tm, a + dir * (xm - half), a + dir * (xm + half), ws, we, outward);
                }
                Bucket.Tint = tint;
                return;
            }
            for (int i = 0; i < bays; i++)
            {
                float xm = bw * (i + 0.5f), x0 = xm - half, x1 = xm + half;
                if (HouseGarHits(a + dir * x0, a + dir * x1, ws, outward, Sb2CasingW)) { HouseWinLaid--; continue; }   // (the siding runs on)
                Bucket.Tint = tint;
                Sb2Siding(tm, a + dir * x, a + dir * x0, ws, we, outward, yRef);
                Sb2Window(tm, a + dir * x0, a + dir * x1, ws, we, outward, -1, yRef, true);
                x = x1;
            }
            Bucket.Tint = tint;
            Sb2Siding(tm, a + dir * x, c, ws, we, outward, yRef);
            Bucket.Tint = tint;
        }

        public static int Sb2FlatWindows;
        /// <summary>Does a wall facing <paramref name="outward"/> look toward the nearest street within 60 m of the
        /// house being emitted (or along it: side walls are seen from the street)? No street: no.</summary>
        static bool Sb2SeenFromStreet(Vector2 outward)
        {
            if (hwMap == null) return true;
            if (houseBrickAt != sb2StreetAt) { sb2StreetAt = houseBrickAt; Sb2StreetsNear(houseBrickAt); }
            // the front (and a wall that turns toward the street) always; a side wall only on a house near its street
            // (within 22 m of the street's centre: seen square-ish from the car); back walls never
            for (int i = 0; i < sb2Streets.Count; i++)
            {
                float k = Vector2.Dot(outward, sb2Streets[i].dir);
                if (k > 0.35f || (k > -0.35f && sb2Streets[i].m < 22f)) return true;
            }
            return false;
        }
        /// <summary>(REVIEW136 12-21) The streets this house is seen from: the nearest within 60 m, and every other that PASSES it (its nearest
        /// point is not one of its ends: the next block of the same street is no second front) within 45 m. With the nearest alone a corner
        /// house, or one that backs on a street, showed that street its cheap back windows.</summary>
        static void Sb2StreetsNear(Vector2 p)
        {
            const float R = 60f, Other = 45f;
            sb2Streets.Clear(); sb2Segs.Clear(); sb2Edges.Clear();
            hwMap.EdgeSegsInRect(p - Vector2.one * R, p + Vector2.one * R, sb2Segs);
            int first = -1; float best = R;
            foreach (int packed in sb2Segs)
            {
                int ei = packed >> 12, si = packed & 0xFFF; var e = hwMap.edges[ei];
                if (e.link) continue;
                Vector2 a = e.pts[si], ab = e.pts[si + 1] - a; float L2 = ab.sqrMagnitude;
                float t = L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / L2) : 0f, at = e.s[si] + Mathf.Sqrt(L2) * t;
                Vector2 d = a + ab * t - p; float m = d.magnitude;
                if (m > R || (sb2Edges.TryGetValue(ei, out var had) && had.m <= m)) continue;
                sb2Edges[ei] = (d, m, at > 0.5f && at < e.length - 0.5f && !e.tunnel);
                if (m < best || first < 0) { best = m; first = ei; }
            }
            foreach (var kv in sb2Edges)
                if (kv.Value.m > 0.1f && (kv.Key == first || (kv.Value.passes && kv.Value.m <= Other))) sb2Streets.Add((kv.Value.d / kv.Value.m, kv.Value.m));
        }
        static Vector2 sb2StreetAt = new Vector2(float.NaN, 0f);
        static readonly System.Collections.Generic.List<(Vector2 dir, float m)> sb2Streets = new System.Collections.Generic.List<(Vector2, float)>(8);
        static readonly System.Collections.Generic.HashSet<int> sb2Segs = new System.Collections.Generic.HashSet<int>();
        static readonly System.Collections.Generic.Dictionary<int, (Vector2 d, float m, bool passes)> sb2Edges = new System.Collections.Generic.Dictionary<int, (Vector2, float, bool)>();

        // ---- (REVIEW136 12-21) the garage door's place, known before the walls are laid ----
        static bool houseGar; static Vector2 houseGarA, houseGarC, houseGarN; static float houseGarTop;
        /// <summary>Set (or clear) the garage door's place for the house about to be emitted: a window, its shutters or the front door
        /// under it were drawn all the same, their casings and sills standing out through the garage door.</summary>
        static void HouseGarageMark(Vector2 centre, Vector2 u, float hu, float hv, float floor)
        {
            houseGar = false;
            if (!Sb2Here || !HouseGarageAt(centre, u, hu, hv, floor, out Vector2 m, out Vector2 n, out float gw, out float end)) return;
            HouseGarageEnds(m, n, u, hu, floor, gw, end, out houseGarA, out houseGarC, out float foot);
            houseGarN = n; houseGarTop = foot + 2.2f + 0.12f; houseGar = true;
        }
        /// <summary>Does an opening p0..p1 on a wall facing <paramref name="outward"/>, <paramref name="pad"/> wider each side, its foot at
        /// <paramref name="ws"/>, meet the garage door?</summary>
        static bool HouseGarHits(Vector2 p0, Vector2 p1, float ws, Vector2 outward, float pad)
        {
            if (!houseGar || ws - 0.17f >= houseGarTop || Vector2.Dot(outward, houseGarN) < 0.9f) return false;
            Vector2 d = houseGarC - houseGarA; float w = d.magnitude; d /= w;
            float a = Vector2.Dot(p0 - houseGarA, d), b = Vector2.Dot(p1 - houseGarA, d);
            return Mathf.Max(a, b) + pad > -0.1f && Mathf.Min(a, b) - pad < w + 0.1f && Mathf.Abs(Vector2.Dot(p0 - houseGarA, houseGarN)) < 0.6f;
        }

        /// <summary>The underside of an eave, a rake or a porch roof, a b c d in order round its edge: painted boards (REVIEW136 12-21) - it was a
        /// tenth of the shingle sheet stretched over the whole face, grey with black bars. With the switch off, as before.</summary>
        static void HouseSoffit(TileMeshes tm, Bucket roof, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            if (!Sb2Here) { roof.Down(a, b, c, d, new Vector2(0f, 0f), new Vector2(0.1f, 0f), new Vector2(0.1f, 0.1f), new Vector2(0f, 0.1f)); return; }
            var keep = Bucket.Tint; Bucket.Tint = Sb2White;
            if (Vector3.Distance(a, b) >= Vector3.Distance(b, c)) Sb2Trim(tm, a, b, c, d, Vector3.down);
            else Sb2Trim(tm, b, c, d, a, Vector3.down);   // (the board's grain along the longer side)
            Bucket.Tint = keep;
        }

        /// <summary>(REVIEW136 12-21) A whole number for this window's U. The sheet repeats, so the picture is the same; PSX/Lit takes the
        /// repeat's number into the key of a lit window, and with every sash in repeat 0 a house's windows were all lit or all dark. One
        /// number an opening: the sashes of one window are one room.</summary>
        static float Sb2Room(Vector2 p0, Vector2 p1, float ws)
        {
            Vector2 m = (p0 + p1) * 0.5f;
            return HouseHash(Mathf.RoundToInt(m.x * 4f), Mathf.RoundToInt(m.y * 4f), 223u + (uint)Mathf.Max(0, Mathf.RoundToInt((ws + 500f) * 4f))) % 16u;
        }

        /// <summary>A back wall's window: the sash 1.5 cm out from the siding, a casing frame (4 quads) round it.</summary>
        static void Sb2FlatWindow(TileMeshes tm, Vector2 p0, Vector2 p1, float ws, float we, Vector2 n)
        {
            float W = Vector2.Distance(p0, p1);
            if (W < 0.3f) return;
            Vector2 dir = (p1 - p0) / W;
            Vector3 N = new Vector3(n.x, 0f, n.y);
            int cell = Sb2SashOf(houseBrickAt);
            float room = Sb2Room(p0, p1, ws), cu0 = room + Sb2CellU0(cell), cu1 = room + Sb2CellU1(cell);
            Vector2 o = n * 0.025f;
            // (REVIEW136 12-21: a sash a 0.8 m with a post between, as Sb2Window has them - one sash was stretched over 2 m)
            int k = Mathf.Clamp(Mathf.RoundToInt(W / 0.8f), 1, 3);
            const float mul = 0.09f;
            float sw = (W - mul * (k - 1)) / k;
            for (int s = 0; s < k; s++)
            {
                float xa = s * (sw + mul), xb = xa + sw;
                Vector2 a = p0 + dir * xa + n * 0.015f, b = p0 + dir * xb + n * 0.015f;
                Bucket.Tint = Sb2Sash;
                Sb2Face(Sb2B, L(a, ws, tm), L(b, ws, tm), L(b, we, tm), L(a, we, tm), N,
                        new Vector2(cu0, Sb2CellV0), new Vector2(cu1, Sb2CellV0), new Vector2(cu1, Sb2CellV1), new Vector2(cu0, Sb2CellV1));
                Bucket.Tint = Sb2White;
                if (s + 1 < k) Sb2Trim(tm, L(p0 + dir * xb + o, ws, tm), L(p0 + dir * (xb + mul) + o, ws, tm), L(p0 + dir * (xb + mul) + o, we, tm), L(p0 + dir * xb + o, we, tm), N);
            }
            Bucket.Tint = Sb2White;
            Sb2Trim(tm, L(p0 - dir * Sb2CasingW + o, ws - 0.05f, tm), L(p0 + o, ws - 0.05f, tm), L(p0 + o, we + 0.1f, tm), L(p0 - dir * Sb2CasingW + o, we + 0.1f, tm), N);
            Sb2Trim(tm, L(p1 + o, ws - 0.05f, tm), L(p1 + dir * Sb2CasingW + o, ws - 0.05f, tm), L(p1 + dir * Sb2CasingW + o, we + 0.1f, tm), L(p1 + o, we + 0.1f, tm), N);
            Sb2Trim(tm, L(p0 + o, we, tm), L(p1 + o, we, tm), L(p1 + o, we + 0.1f, tm), L(p0 + o, we + 0.1f, tm), N);
            Sb2Trim(tm, L(p0 + o, ws - 0.05f, tm), L(p1 + o, ws - 0.05f, tm), L(p1 + o, ws, tm), L(p0 + o, ws, tm), N);
            Sb2FlatWindows++;
        }

        /// <summary>A window in the opening p0..p1 (plan, on the wall line), ws..we, the wall
        /// facing <paramref name="n"/>: the sash(es) back in the wall, the reveals, and on a
        /// siding wall (<paramref name="masonry"/> -1) the casing and the sill; on masonry the
        /// reveals in that masonry.</summary>
        static void Sb2Window(TileMeshes tm, Vector2 p0, Vector2 p1, float ws, float we, Vector2 n, int masonry, float floor, bool casing)
        {
            float W = Vector2.Distance(p0, p1);
            if (W < 0.3f || we <= ws + 0.3f) return;
            Vector2 dir = (p1 - p0) / W;
            Vector3 N = new Vector3(n.x, 0f, n.y), D = new Vector3(dir.x, 0f, dir.y);
            var keep = Bucket.Tint;
            Vector2 i0 = p0 - n * Sb2Recess, i1 = p1 - n * Sb2Recess;
            // ---- the reveals ----
            if (masonry >= 0)
            {
                var mt = keep; Bucket.Tint = mt;   // (the caller's tint: the masonry's colour)
                HmPlain(tm, masonry, i0, p0, ws, we, dir, floor, 0f);     // left jamb faces along +dir
                HmPlain(tm, masonry, p1, i1, ws, we, -dir, floor, 0f);    // right jamb faces -dir
                Bucket.Tint = mt;
                var mb = buckets[(int)HmSlot[masonry]];
                Vector2 rp = HmRep[masonry];
                mb.Down(L(p0, we, tm), L(p1, we, tm), L(i1, we, tm), L(i0, we, tm),
                        new Vector2(0f, 0f), new Vector2(W / rp.x, 0f), new Vector2(W / rp.x, Sb2Recess / rp.y), new Vector2(0f, Sb2Recess / rp.y));
                var st = buckets[(int)Slot.RoofFlat];
                Bucket.Tint = Sb2White;
                st.Up(L(p0, ws, tm), L(p1, ws, tm), L(i1, ws, tm), L(i0, ws, tm),
                      new Vector2(0f, 0f), new Vector2(W / RoofFlatM, 0f), new Vector2(W / RoofFlatM, 0.02f), new Vector2(0f, 0.02f));
            }
            else
            {
                Bucket.Tint = Sb2White;
                Sb2Trim(tm, L(p0, ws, tm), L(i0, ws, tm), L(i0, we, tm), L(p0, we, tm), D);
                Sb2Trim(tm, L(p1, ws, tm), L(i1, ws, tm), L(i1, we, tm), L(p1, we, tm), -D);
                Sb2Trim(tm, L(p0, we, tm), L(p1, we, tm), L(i1, we, tm), L(i0, we, tm), Vector3.down);
                Sb2Trim(tm, L(p0, ws, tm), L(p1, ws, tm), L(i1, ws, tm), L(i0, ws, tm), Vector3.up);
            }
            // ---- the sashes: one a 0.8 m, a mullion between ----
            int k = Mathf.Clamp(Mathf.RoundToInt(W / 0.8f), 1, 3);
            const float mul = 0.09f;
            float sw = (W - mul * (k - 1)) / k;
            int cell = Sb2SashOf(houseBrickAt);
            float room = Sb2Room(p0, p1, ws), cu0 = room + Sb2CellU0(cell), cu1 = room + Sb2CellU1(cell);
            for (int s = 0; s < k; s++)
            {
                float xa = s * (sw + mul), xb = xa + sw;
                Vector2 qa = i0 + dir * xa, qb = i0 + dir * xb;
                Bucket.Tint = Sb2Sash;
                Sb2Face(Sb2B, L(qa, ws, tm), L(qb, ws, tm), L(qb, we, tm), L(qa, we, tm), N,
                        new Vector2(cu0, Sb2CellV0), new Vector2(cu1, Sb2CellV0), new Vector2(cu1, Sb2CellV1), new Vector2(cu0, Sb2CellV1));
                Bucket.Tint = Sb2White;
                if (s + 1 < k)
                {
                    Vector2 ma = i0 + dir * xb + n * 0.03f, mb2 = i0 + dir * (xb + mul) + n * 0.03f;
                    // (REVIEW136 12-21: with its sides - from an angle one saw past its edge, through the house)
                    Sb2Board(tm, ma - n * 0.03f, mb2 - n * 0.03f, ws, we, n, 0.03f, false, false, true);
                }
            }
            Sb2Windows++;
            // ---- casing + sill (siding walls) ----
            if (masonry < 0 && casing)
            {
                Bucket.Tint = Sb2White;
                Sb2Board(tm, p0 - dir * Sb2CasingW, p0, ws, we, n, Sb2CasingOut, false, false);
                Sb2Board(tm, p1, p1 + dir * Sb2CasingW, ws, we, n, Sb2CasingOut, false, false);
                Sb2Board(tm, p0 - dir * (Sb2CasingW + 0.02f), p1 + dir * (Sb2CasingW + 0.02f), we, we + Sb2HeadH, n, Sb2CasingOut + 0.01f, true, false);
                // the sill: 4 cm thick, out 6 cm past the casing, its ends past the casing; the apron under it
                Sb2Board(tm, p0 - dir * (Sb2CasingW + 0.04f), p1 + dir * (Sb2CasingW + 0.04f), ws - 0.045f, ws, n, Sb2CasingOut + 0.06f, true, false);
                Sb2Board(tm, p0, p1, ws - 0.16f, ws - 0.045f, n, Sb2CasingOut, false, false);
            }
            Bucket.Tint = keep;
        }

        /// <summary>A front door: a slab (six-panel or half-glass by era) in a surround 6 cm
        /// proud of the wall (casings, a head with a cap), the slab 4 cm behind the surround's
        /// face. <paramref name="mid"/> on the wall line, facing <paramref name="n"/>.</summary>
        static void Sb2Door(TileMeshes tm, Vector2 mid, Vector2 n, Vector2 along, float foot, Color32 doorTint)
        {
            const float hw = 0.475f, H = 2.05f, cw = 0.12f, prd = 0.09f;
            Vector3 N = new Vector3(n.x, 0f, n.y);
            var keep = Bucket.Tint;
            int era = hmActive ? hm.era : (houseEra == EraPrewar ? HmPrewar : HmRanch);
            int cell = era <= HmMill ? Sb2DoorGlass : Sb2Door6;
            float cu0 = Sb2CellU0(cell), cu1 = Sb2CellU1(cell);
            Vector2 a = mid - along * hw + n * 0.02f, c = mid + along * hw + n * 0.02f;
            Bucket.Tint = doorTint;
            Sb2Face(Sb2B, L(a, foot, tm), L(c, foot, tm), L(c, foot + H, tm), L(a, foot + H, tm), N,
                    new Vector2(cu0, Sb2CellV0), new Vector2(cu1, Sb2CellV0), new Vector2(cu1, Sb2CellV1), new Vector2(cu0, Sb2CellV1));
            Bucket.Tint = Sb2White;
            Sb2Board(tm, mid - along * (hw + cw), mid - along * hw, foot, foot + H, n, prd, false, false);
            Sb2Board(tm, mid + along * hw, mid + along * (hw + cw), foot, foot + H, n, prd, false, false);
            // the reveals between the surround and the slab
            Vector3 A = new Vector3(along.x, 0f, along.y);
            Sb2Trim(tm, L(mid - along * hw + n * 0.02f, foot, tm), L(mid - along * hw + n * prd, foot, tm), L(mid - along * hw + n * prd, foot + H, tm), L(mid - along * hw + n * 0.02f, foot + H, tm), A);
            Sb2Trim(tm, L(mid + along * hw + n * 0.02f, foot, tm), L(mid + along * hw + n * prd, foot, tm), L(mid + along * hw + n * prd, foot + H, tm), L(mid + along * hw + n * 0.02f, foot + H, tm), -A);
            Sb2Trim(tm, L(mid - along * hw + n * 0.02f, foot + H, tm), L(mid + along * hw + n * 0.02f, foot + H, tm), L(mid + along * hw + n * prd, foot + H, tm), L(mid - along * hw + n * prd, foot + H, tm), Vector3.down);
            // the head: a frieze board and a cap
            Sb2Board(tm, mid - along * (hw + cw), mid + along * (hw + cw), foot + H, foot + H + 0.2f, n, prd, false, true);
            Sb2Board(tm, mid - along * (hw + cw + 0.04f), mid + along * (hw + cw + 0.04f), foot + H + 0.2f, foot + H + 0.25f, n, prd + 0.04f, true, true);
            Sb2Doors++;
            Bucket.Tint = keep;
        }

        // =====================================================================
        //  CORNER BOARDS, FASCIA, GUTTERS, DOWNSPOUTS
        // =====================================================================
        /// <summary>A corner board at each end of the siding wall a..c (ya to yb).</summary>
        static void Sb2Corners(TileMeshes tm, Vector2 a, Vector2 c, float ya, float yb, Vector2 outward)
        {
            float W = Vector2.Distance(a, c);
            if (W < 2f * Sb2CornerW + 0.4f || yb <= ya + 0.3f) return;
            Vector2 dir = (c - a) / W;
            yb -= 0.025f;   // (REVIEW136 12-21: the roof comes down over a board this proud of the wall; its top stood 1-2 cm through it)
            var keep = Bucket.Tint; Bucket.Tint = Sb2White;
            // (each wall draws its own board: at an outside corner the two meet as one L)
            Sb2Board(tm, a, a + dir * Sb2CornerW, ya, yb, outward, Sb2CornerOut, false, false);
            Sb2Board(tm, c - dir * Sb2CornerW, c, ya, yb, outward, Sb2CornerOut, false, false);
            Bucket.Tint = keep;
            Sb2CornerCount++;
        }

        /// <summary>The eave line e0..e1 at <paramref name="yE"/> (the roof's lower edge), the
        /// roof running down toward <paramref name="n"/>: a fascia board under the roof's edge
        /// and a K gutter on it; <paramref name="spout"/>: a downspout at e0's end, down the
        /// wall <paramref name="wallBack"/> m behind the edge to the drawn ground.</summary>
        static void Sb2Eave(TileMeshes tm, Vector2 e0, Vector2 e1, float yE, Vector2 n, bool spout, float wallBack, float spoutAt = 0.15f)
        {
            float L0 = Vector2.Distance(e0, e1);
            if (L0 < 0.5f) return;
            Vector2 dir = (e1 - e0) / L0;
            var keep = Bucket.Tint;
            // the fascia: 0.19 m deep, its face at the roof's edge (a board 2.5 cm thick)
            Bucket.Tint = Sb2White;
            Sb2Board(tm, e0, e1, yE - 0.19f, yE + 0.01f, n, 0.025f, false, false);
            // the gutter: 0.13 out, 0.12 deep, its lip a little under the roof's edge, aluminium white
            Bucket.Tint = new Color32(TintByte(1.12f), TintByte(1.12f), TintByte(1.10f), 0);
            Vector2 g0 = e0 + n * 0.025f, g1 = e1 + n * 0.025f;
            Sb2Board(tm, g0, g1, yE - 0.14f, yE - 0.03f, n, 0.12f, true, true);
            Sb2Gutters++;
            if (spout && hwMap != null)
            {
                Vector2 s = e0 + dir * spoutAt - n * (wallBack - 0.01f);
                float gy = LatticeY(hwMap, s.x, s.y);
                float top = yE - 0.12f;
                if (top > gy + 0.6f)
                {
                    // the leader from the gutter back to the wall, then the pipe down the wall
                    Vector2 sa = s - dir * 0.035f, sb = s + dir * 0.035f;
                    Sb2Board(tm, sa, sb, gy, top, n, 0.07f, false, false);
                    Sb2Board(tm, sa + n * 0.07f, sb + n * 0.07f, top - 0.08f, top, n, wallBack - 0.05f, true, true);
                }
            }
            Bucket.Tint = keep;
        }

        /// <summary>A rake board up a gable's edge, from the eave corner e (at yE) to the apex
        /// (at R), facing <paramref name="n"/> (the gable's outward): 0.18 m deep under the
        /// roof's edge, 2.5 cm thick.</summary>
        static void Sb2Rake(TileMeshes tm, Vector2 e, float yE, Vector2 apex, float R, Vector2 n)
        {
            var keep = Bucket.Tint; Bucket.Tint = Sb2White;
            Vector3 N = new Vector3(n.x, 0f, n.y);
            Vector2 eo = e + n * 0.025f, ao = apex + n * 0.025f;
            Sb2Trim(tm, L(eo, yE - 0.18f, tm), L(ao, R - 0.18f, tm), L(ao, R + 0.01f, tm), L(eo, yE + 0.01f, tm), N);
            Sb2Trim(tm, L(e, yE - 0.18f, tm), L(apex, R - 0.18f, tm), L(ao, R - 0.18f, tm), L(eo, yE - 0.18f, tm), Vector3.down);
            Bucket.Tint = keep;
        }
    
        // =====================================================================
        //  CHURCHES (CityMeshes.LowRise.cs LowRiseChurch): the nave's walls
        // =====================================================================
        /// <summary>A church nave's wall a..c in the house red brick (the owner's PBR Bricks), y0
        /// to the eave: on a long side, tall windows set back in the brick every ~3.6 m (a
        /// stone sill, a soldier lintel); a gable end plain (its door is the church's own).</summary>
        static void Sb2ChurchWall(TileMeshes tm, Vector2 a, Vector2 c, float y0, float eave, Vector2 n, float floor, bool windows, Color32 tint)
        {
            float W = Vector2.Distance(a, c);
            Bucket.Tint = tint;
            float ws = floor + 0.9f, we = Mathf.Min(eave - 0.5f, ws + 4.2f);   // a church's tall windows
            int bays = Mathf.FloorToInt(W / 3.6f);
            if (!windows || bays < 1 || we < ws + 1.5f || W < 5f) { HmPlain(tm, HmNew, a, c, y0, eave, n, floor, 0f); return; }
            Vector2 dir = (c - a) / W;
            float bw = W / bays, hw = Mathf.Min(0.6f, bw * 0.2f), x = 0f;
            HmPlain(tm, HmNew, a, c, y0, ws, n, floor, 0f);
            HmPlain(tm, HmNew, a, c, we, eave, n, floor, 0f);
            for (int i = 0; i < bays; i++)
            {
                float xm = bw * (i + 0.5f), x0 = xm - hw, x1 = xm + hw;
                Bucket.Tint = tint;
                HmPlain(tm, HmNew, a + dir * x, a + dir * x0, ws, we, n, floor, x);
                Sb2Window(tm, a + dir * x0, a + dir * x1, ws, we, n, HmNew, floor, false);
                // a stone sill 5 cm out, a soldier course over the head
                var st = buckets[(int)Slot.RoofFlat];
                Bucket.Tint = Sb2White;
                Vector2 s0 = a + dir * (x0 - 0.08f) + n * 0.05f, s1 = a + dir * (x1 + 0.08f) + n * 0.05f;
                st.Wall(L(s0, 0f, tm), L(s1, 0f, tm), ws - 0.1f, ws, n, 0f, (x1 - x0) / RoofFlatM, 0f, 0.02f);
                st.Up(L(a + dir * (x0 - 0.08f), ws, tm), L(a + dir * (x1 + 0.08f), ws, tm), L(s1, ws, tm), L(s0, ws, tm),
                      new Vector2(0f, 0f), new Vector2(0.1f, 0f), new Vector2(0.1f, 0.01f), new Vector2(0f, 0.01f));
                x = x1;
            }
            Bucket.Tint = tint;
            HmPlain(tm, HmNew, a + dir * x, c, ws, we, n, floor, x);
        }
    
        /// <summary>The pictures' helper: the church footprint (LowRise class) nearest
        /// <paramref name="p"/> within <paramref name="r"/> m (after CityBuildings.Precompute).</summary>
        public static bool Sb2ChurchNear(CityMap map, Vector2 p, float r, out CityMap.Footprint fp)
        {
            fp = null; float best = r * r;
            for (int i = 0; i < map.footprints.Length; i++)
            {
                var f = map.footprints[i];
                if (f == null) continue;
                float d = (f.centre - p).sqrMagnitude;
                if (d >= best || !LrInfoOf(i, out var info) || info.cls != LcChurch) continue;
                best = d; fp = f;
            }
            return fp != null;
        }
    
        // =====================================================================
        //  SMALL BRICK BUILDINGS (the facade atlas's big-city photo brick)
        // =====================================================================
        public static int Sb2BrickWalls;
        // (round 3: only the tenement-photo columns - fire escapes, window units; the mill lofts, deco brick and the
        // tan school brick keep the atlas: their big windows are right for what they are)
        static bool Sb2PhotoBrick(int look) => look == LookBrick || look == LookRedSash || look == LookMottled || look == LookTenement;

        /// <summary>A wall of a building of three storeys or fewer that the atlas would dress in one of its
        /// photographed brick columns (fire escapes, window units: a big city's walls): drawn instead in the
        /// owner's PBR brick - old brick for the pre-war looks, the red brick (tan for the tan look) for the
        /// rest - with a window set back in it per ~3.2 m bay and storey, a stone sill under each. False:
        /// not such a wall (the atlas draws it).</summary>
        static bool Sb2SmallBrick(TileMeshes tm, Vector2 a, Vector2 c, float y0, float y1, Vector2 n)
        {
            if (!Sb2BrickHere || !Sb2PhotoBrick(facLook) || !HmReady()) return false;
            float top = Mathf.Max(y1, float.IsNegativeInfinity(facWallTop) ? y1 : facWallTop);
            if (top - facBase > 13f) return false;
            float W = Vector2.Distance(a, c);
            if (W < 0.05f || y1 <= y0 + 0.02f) return true;
            bool old = facLook == LookTenement || facLook == LookRedSash;
            int kind = old ? HmOld : HmNew;
            uint h = FacadeHash((a + c) * 0.5f);
            var pal = old ? HmOldTints : HmNewTints;
            Vector3 k = pal[(int)((FacadeHash(a) >> 4) % (uint)pal.Length)];
            if (facLook == LookTanBrick) k = new Vector3(k.x * 1.18f, k.y * 1.08f, k.z * 0.92f);
            var keep = Bucket.Tint; bool keepOn = Bucket.FacOn;
            Bucket.FacOn = false;
            var tint = HmTint(k);
            Bucket.Tint = tint;
            float pitch = Mathf.Clamp(facFloorH, 3.0f, 4.6f);
            int bays = Mathf.FloorToInt(W / 3.2f);
            Vector2 dir = (c - a) / W;
            float y = y0;
            for (int s = 0; bays > 0 && s < 4; s++)
            {
                float f0 = facBase + s * pitch;
                float ws = f0 + 0.85f, we = Mathf.Min(f0 + pitch - 0.45f, ws + 2.0f);
                if (we > y1 - 0.4f) break;
                if (ws < y0 + 0.3f) continue;   // the ground band / shopfront below took this storey
                if (ws > y + 0.005f) HmPlain(tm, kind, a, c, y, ws, n, facBase, 0f);
                float bw = W / bays, hw = Mathf.Min(0.75f, bw * 0.25f), x = 0f;
                for (int i = 0; i < bays; i++)
                {
                    float xm = bw * (i + 0.5f), x0 = xm - hw, x1 = xm + hw;
                    Bucket.Tint = tint;
                    HmPlain(tm, kind, a + dir * x, a + dir * x0, ws, we, n, facBase, x);
                    Sb2Window(tm, a + dir * x0, a + dir * x1, ws, we, n, kind, facBase, false);
                    var st = buckets[(int)Slot.RoofFlat];
                    Bucket.Tint = Sb2White;
                    Vector2 s0 = a + dir * (x0 - 0.08f) + n * 0.05f, s1 = a + dir * (x1 + 0.08f) + n * 0.05f;
                    st.Wall(L(s0, 0f, tm), L(s1, 0f, tm), ws - 0.1f, ws, n, 0f, (x1 - x0) / RoofFlatM, 0f, 0.02f);
                    st.Up(L(a + dir * (x0 - 0.08f), ws, tm), L(a + dir * (x1 + 0.08f), ws, tm), L(s1, ws, tm), L(s0, ws, tm),
                          new Vector2(0f, 0f), new Vector2(0.1f, 0f), new Vector2(0.1f, 0.01f), new Vector2(0f, 0.01f));
                    x = x1;
                }
                Bucket.Tint = tint;
                HmPlain(tm, kind, a + dir * x, c, ws, we, n, facBase, x);
                y = we;
            }
            Bucket.Tint = tint;
            if (y1 > y + 0.005f) HmPlain(tm, kind, a, c, y, y1, n, facBase, 0f);
            Bucket.Tint = keep; Bucket.FacOn = keepOn;
            Sb2BrickWalls++;
            return true;
        }
    
        // =====================================================================
        //  GARAGE DOOR, RIDGE CAP (BLDGCLT-3)
        // =====================================================================
        /// <summary>A sectional garage door a..c (on the wall line, facing <paramref name="n"/>), foot to 2.2 m:
        /// four white sections 2 cm proud with dark joints between, a row of short raised panels on each
        /// (darker borders), a jamb and a header in trim.</summary>
        static void Sb2GarageDoor(TileMeshes tm, Vector2 a, Vector2 c, float foot, Vector2 n, Vector2 along)
        {
            const float H = 2.2f; float W = Vector2.Distance(a, c);
            Vector3 N = new Vector3(n.x, 0f, n.y);
            Vector2 o = n * 0.02f;
            var shade = new Color32(TintByte(0.62f), TintByte(0.62f), TintByte(0.62f), 0);
            int panels = Mathf.Max(2, Mathf.RoundToInt(W / 0.55f));
            for (int k = 0; k < 4; k++)
            {
                float y0 = foot + k * H / 4f, y1 = y0 + H / 4f - 0.02f;
                Bucket.Tint = Sb2White;
                Sb2Trim(tm, L(a + o, y0, tm), L(c + o, y0, tm), L(c + o, y1, tm), L(a + o, y1, tm), N);
                Bucket.Tint = shade;   // the joint
                Sb2Trim(tm, L(a + o * 0.5f, y1, tm), L(c + o * 0.5f, y1, tm), L(c + o * 0.5f, y1 + 0.02f, tm), L(a + o * 0.5f, y1 + 0.02f, tm), N);
                // the raised panels' shadow lines (a line under each panel row, and between panels)
                float py = y0 + 0.08f;
                Sb2Trim(tm, L(a + o * 1.2f, py, tm), L(c + o * 1.2f, py, tm), L(c + o * 1.2f, py + 0.015f, tm), L(a + o * 1.2f, py + 0.015f, tm), N);
                for (int i = 1; i < panels; i++)
                {
                    Vector2 m = a + along * (W * i / panels) * Mathf.Sign(Vector2.Dot(c - a, along)) + o * 1.2f;
                    Sb2Trim(tm, L(m - along * 0.008f, y0 + 0.08f, tm), L(m + along * 0.008f, y0 + 0.08f, tm), L(m + along * 0.008f, y1 - 0.08f, tm), L(m - along * 0.008f, y1 - 0.08f, tm), N);
                }
            }
            Bucket.Tint = Sb2White;
            Vector2 dir = (c - a) / W;
            Sb2Board(tm, a - dir * 0.1f, a, foot, foot + H + 0.12f, n, 0.04f, false, false);
            Sb2Board(tm, c, c + dir * 0.1f, foot, foot + H + 0.12f, n, 0.04f, false, false);
            Sb2Board(tm, a, c, foot + H, foot + H + 0.12f, n, 0.04f, true, false);
        }

        /// <summary>A ridge cap along q0..q1 at <paramref name="R"/>: two strips 0.17 m down each slope, 3 cm over the
        /// roof, in the shingles - the roof's top edge reads as a capped ridge, not a fold in a sheet.</summary>
        static void Sb2RidgeCap(TileMeshes tm, Vector2 q0, Vector2 q1, float R, Vector2 v, float slope)
        {
            var roof = buckets[(int)Slot.HouseShingle];
            float L0 = Vector2.Distance(q0, q1);
            const float w = 0.17f, lift = 0.03f;
            float drop = w * slope;
            for (int side = -1; side <= 1; side += 2)
            {
                Vector2 e0 = q0 + v * (w * side), e1 = q1 + v * (w * side);
                roof.Up(L(q0, R + lift, tm), L(q1, R + lift, tm), L(e1, R + lift - drop, tm), L(e0, R + lift - drop, tm),
                        new Vector2(0f, 0.02f), new Vector2(L0 / RoofTileM, 0.02f), new Vector2(L0 / RoofTileM, 0.07f), new Vector2(0f, 0.07f));
                // its edge (the cap's thickness)
                Vector2 eo0 = e0, eo1 = e1;
                Vector3 Nn = new Vector3(v.x * side, 0f, v.y * side);
                Sb2Face(roof, L(eo0, R - drop, tm), L(eo1, R - drop, tm), L(eo1, R + lift - drop, tm), L(eo0, R + lift - drop, tm), Nn,
                        new Vector2(0f, 0.9f), new Vector2(L0 / RoofTileM, 0.9f), new Vector2(L0 / RoofTileM, 0.93f), new Vector2(0f, 0.93f));
            }
        }
    }
}
