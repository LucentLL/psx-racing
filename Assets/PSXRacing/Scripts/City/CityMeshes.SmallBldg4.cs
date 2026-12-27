using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// SMALL BUILDINGS 4 (agent BLDGCLT, 2026-12-21): the owner's hand-made building pieces (CityPropKit.Bldg.cs, Codex's
    /// Carolina_Fidelity_R2) stood on the houses, strip centres and churches the generator makes. Behind the same switch as
    /// the wings and storefronts, PSX_CITY_SMALLBLDG3 (OFF unless "1"): off, not one vertex and not one placement changes.
    /// With the switch on but no models staged, each part falls back to the shape the generator drew before.
    ///   HOUSES (a street within 45 m)
    ///     porch     square or turned posts (mill houses turned), brick piers under the square ones, a boxed beam, rails
    ///               between the posts and back to the wall, the steps' bay left open;
    ///     steps     brick or concrete by the house's own masonry, three or five risers scaled to the drop, a handrail
    ///               where it is over 0.6 m or by hash; the door's own steps go when a porch takes the door;
    ///     yard      a condenser at a side wall, a mailbox at the street end of a driveway, two roof vents, a dish on one
    ///               later house in seven, a window unit on one old rental in four.
    ///   STRIP CENTRES   the covered walk in 6 m canopy bays on square columns, roof units in place of the boxes.
    ///   CHURCHES        a white steeple (on the ridge, over a columned portico at the street gable; or on the brick
    ///                   tower), in place of the belfry box and the four-triangle spire.
    /// The pieces are placements of the tile (instanced, three levels), so this needs a CITY BAKE.
    /// </summary>
    public static partial class CityMeshes
    {
        public static int Sb4Posts, Sb4Rails, Sb4StepSets, Sb4Acs, Sb4Mail, Sb4Vents, Sb4Dishes, Sb4WinAcs, Sb4Porticos, Sb4Steeples, Sb4Canopies, Sb4Rtus, Sb4Food;
        public static string Sb4Counts => $"posts {Sb4Posts} rails {Sb4Rails} steps {Sb4StepSets} condensers {Sb4Acs} window units {Sb4WinAcs} mailboxes {Sb4Mail} vents {Sb4Vents} dishes {Sb4Dishes} porticos {Sb4Porticos} steeples {Sb4Steeples} canopy bays {Sb4Canopies} roof units {Sb4Rtus} restaurants {Sb4Food} shop signs {Sb4Signs} doors on gable ends {Sb5GableDoors} low garages {Sb5OutDoors} flat-roofed porches {Sb5LowPorches}, one-storey strip fronts {Sb3Fascias} walls {Sb3StripWalls}; fronts by their driveway {Sb9Drives}, narrow ends with a door {Sb9Ends}, own-plan houses with a door {Sb9PolyDoors} (none fits {Sb9PolyNone}), covered walks {Sb9WalkLen:0} m; houses near a street with no front door {Sb9NoDoor}:{Sb9NoDoorAt}";

        static bool Sb4Has(byte kind) => Sb3Here && CityPropKit.Has(kind);
        static uint Sb4Hash(Vector2 c, uint salt) => HouseHash(Mathf.RoundToInt(c.x * 2f), Mathf.RoundToInt(c.y * 2f), salt);

        // =====================================================================
        //  STEPS
        // =====================================================================
        /// <summary>The placement of the front door's own steps (HouseDoor): a porch over that door takes them away.</summary>
        static int sb4DoorSteps = -1;
        /// <summary>How many pieces that flight is, and the last flight drawn.</summary>
        static int sb4DoorPieces = 1, sb4FlightPieces = 1;

        /// <summary>A flight of steps from <paramref name="top"/> down to the drawn ground, its back on the wall (or the deck's
        /// edge) at <paramref name="mid"/>, facing <paramref name="n"/>. False: too low for a flight, or no model (the caller
        /// draws its slab).</summary>
        static bool Sb4Flight(TileMeshes tm, Vector2 mid, Vector2 n, Vector2 along, float top)
        {
            if (!Sb4Has(CityPropKit.StepsConcrete) || hwMap == null) return false;
            Vector2 q = mid + n * 1.2f, q2 = mid + n * 0.6f;
            float g = Mathf.Min(LatticeY(hwMap, q.x, q.y), LatticeY(hwMap, q2.x, q2.y));
            float rise = top - g;
            sb4FlightPieces = 1;
            if (rise > 0.95f && Sb10TwoFlights(tm, mid, n, along, top)) return true;   // SMALL BUILDINGS 10: up to 1.95 m, with a landing
            if (rise < 0.24f || rise > 1.45f || !HouseStepOffRoad(mid, n, along, 1.25f, 0.8f)) return false;
            return Sb4FlightPiece(tm, mid, n, top, rise, false);
        }

        /// <summary>One piece of steps, its back at <paramref name="mid"/>, from <paramref name="top"/> down by <paramref name="rise"/>.</summary>
        static bool Sb4FlightPiece(TileMeshes tm, Vector2 mid, Vector2 n, float top, float rise, bool needRail)
        {
            uint h = Sb4Hash(houseBrickAt, 313u);
            bool brick = false;
            if (HmReady())
            {
                var m = HouseMixOf(houseBrickAt);
                brick = m.cls == HmBrick || m.cls == HmBrickFront || ((m.found == HmNew || m.found == HmOld) && (h & 1u) == 0u);
            }
            bool five = rise > 0.78f, rail = needRail || rise > 0.62f || ((h >> 2) & 3u) == 0u;
            byte kind = (byte)((brick ? CityPropKit.StepsBrick : CityPropKit.StepsConcrete) + (five ? 2 : 0) + (rail ? 1 : 0));
            if (!Sb4Has(kind)) return false;
            float nominal = five ? 0.9f : 0.6f;
            byte code = CityPropKit.HeightCode(rise / nominal);
            CityPropKit.Piece(tm.props, kind, L(mid + n * 0.6f, top - nominal * Sb4Scale(code), tm), n, 0f, code);
            Sb4StepSets++;
            return true;
        }
        static float Sb4Scale(byte code) => (code >> 2) == 0 ? 1f : 0.40f + 0.025f * (code >> 2);

        // =====================================================================
        //  THE PORCH'S FRONT
        // =====================================================================
        /// <summary>A porch's posts, beam and rails (HousePorch: the deck and the shed roof stay its own). False: no models.</summary>
        static bool Sb4PorchFront(TileMeshes tm, Vector2 m, Vector2 n, Vector2 along, float pw, float depth, float yDeck, float hW, float pSlope)
        {
            if (!Sb4Has(CityPropKit.PostSquare)) return false;
            uint h = Sb4Hash(houseBrickAt, 311u);
            int era = HmReady() ? HouseMixOf(houseBrickAt).era : HmPrewar;
            bool turned = Sb4Has(CityPropKit.PostTurned) && (era == HmMill ? (h & 3u) != 0u : (h & 7u) == 0u);
            bool pier = !turned && Sb4Has(CityPropKit.PorchPier) && ((h >> 3) & 3u) != 0u;
            float off = depth - 0.22f, half = pw * 0.5f - 0.24f;
            float yb = hW - pSlope * off, beamLo = yb - 0.24f;
            float baseY = yDeck + (pier ? 0.9f : 0f), hp = beamLo + 0.02f - baseY;
            if (pier && hp < 1.05f) { pier = false; baseY = yDeck; hp = beamLo + 0.02f - baseY; }
            if (hp < 1.0f) return false;
            // the beam: a white box over the posts, front, back, ends and underside
            var keep = Bucket.Tint; Bucket.Tint = Sb2White;
            {
                Vector2 b0 = m - along * (pw * 0.5f) + n * (off - 0.08f), b1 = m + along * (pw * 0.5f) + n * (off - 0.08f);
                Sb2Board(tm, b0, b1, beamLo, yb, n, 0.16f, false, true);
                Sb2Trim(tm, L(b0, beamLo, tm), L(b1, beamLo, tm), L(b1, yb, tm), L(b0, yb, tm), new Vector3(-n.x, 0f, -n.y));
            }
            Bucket.Tint = keep;
            byte code = CityPropKit.HeightCode(hp / 2.6f), kind = turned ? CityPropKit.PostTurned : CityPropKit.PostSquare;
            // corner posts, and a pair either side of the steps where the porch is wide enough
            float mid = Mathf.Clamp(half * 0.36f, 0.98f, 1.6f), ox = sb15PorchX;
            // (round 15: the opening and the steps stand before the DOOR, wherever on the front it is: a rail ran across the way of every
            // door that is not in the middle)
            float gL = ox - mid + half, gR = half - ox - mid;
            bool four = gL > 0.75f || gR > 0.75f;
            int More(float len) => sb12Mill ? Mathf.Max(0, Mathf.CeilToInt(len / 3.1f) - 1) : 0;   // (SMALL BUILDINGS 12: a porch across the whole front has a post every 3 m)
            void Post(float x)
            {
                Vector2 p = m + along * x + n * off;
                if (pier) CityPropKit.Piece(tm.props, CityPropKit.PorchPier, L(p, yDeck - 0.01f, tm), n, 0f, 0, true);
                CityPropKit.Piece(tm.props, kind, L(p, baseY - 0.01f, tm), n, 0f, code, true);
                Sb4Posts++;
            }
            Post(-half); Post(half);
            if (gL > 0.75f) for (int k = 0, K = More(gL); k <= K; k++) Post(Mathf.Lerp(ox - mid, -half, k / (K + 1f)));
            if (gR > 0.75f) for (int k = 0, K = More(gR); k <= K; k++) Post(Mathf.Lerp(ox + mid, half, k / (K + 1f)));
            if (Sb4Has(CityPropKit.PorchRail) && ((h >> 6) & 7u) != 0u)
            {
                float w = pier ? 0.215f : 0.09f;
                void Rail(Vector2 p, Vector2 face, float len)
                {
                    if (len < 0.55f) return;
                    CityPropKit.Piece(tm.props, CityPropKit.PorchRail, L(p, yDeck, tm), face, len, 0, true);
                    Sb4Rails++;
                }
                if (four)
                    for (int s = -1; s <= 1; s += 2)
                    {
                        float len = s < 0 ? gL : gR, in0 = ox + s * mid; if (len <= 0.75f) continue;
                        for (int k = 0, K = More(len); k <= K; k++) { float x0 = Mathf.Lerp(in0, s * half, k / (K + 1f)), x1 = Mathf.Lerp(in0, s * half, (k + 1f) / (K + 1f)); Rail(m + along * ((x0 + x1) * 0.5f) + n * off, n, Mathf.Abs(x1 - x0) - 2f * w); }
                    }
                for (int s = -1; s <= 1; s += 2) Rail(m + along * (s * half) + n * ((off - w) * 0.5f), along * s, off - w);
            }
            return true;
        }

        /// <summary>A porch takes the front door's steps (they would stand inside its deck).</summary>
        static void Sb4PorchTakesDoor(TileMeshes tm)
        {
            if (sb4DoorSteps >= 0 && sb4DoorSteps < tm.props.Count) { int k = Mathf.Clamp(sb4DoorPieces, 1, sb4DoorSteps + 1); tm.props.RemoveRange(sb4DoorSteps - k + 1, k); }
            sb4DoorSteps = -1;
        }

        // =====================================================================
        //  THE YARD AND THE ROOF
        // =====================================================================
        /// <summary>A house's condenser, roof vents and dish (HouseBoxParts, a street within 45 m).</summary>
        static void Sb4HouseExtras(TileMeshes tm, Vector2 c, Vector2 u, Vector2 v, float hu, float hv, float eave, float slope, bool hip, bool longFront, float dU, float dV)
        {
            if (!Sb3Here) return;
            uint h = Sb4Hash(c, 331u);
            bool old = houseEra == EraPrewar;
            // ---- the condenser: at a side wall, toward the back, on the ground
            if (Sb4Has(CityPropKit.HvacCondenser) && (h & 15u) < (old ? 8u : 14u))
            {
                Vector2 front = longFront ? v * Mathf.Sign(dV) : u * Mathf.Sign(dU), side = longFront ? u : v;
                float hs = longFront ? hu : hv, hf = longFront ? hv : hu;
                float s0 = ((h >> 4) & 1u) == 0u ? 1f : -1f;
                for (int t = 0; t < 3; t++)   // (SMALL BUILDINGS 12: a side, the other side, the back - never one that looks at a street)
                {
                    Vector2 nS = t == 2 ? -front : side * (t == 0 ? s0 : -s0), p = t == 2 ? c - front * (hf + 0.62f) + side * (s0 * hs * 0.45f) : c + nS * (hs + 0.62f) - front * (hf * 0.3f);
                    if (Sb12SideOnStreet(p, nS)) continue;
                    if ((p - sb5DoorAt).sqrMagnitude < 2.2f * 2.2f) p -= front * 2.4f;   // (round 6: never before a door)
                    if (OnDriveway(p, 0.7f)) continue;
                    if (hwMap.NearestRoadPoint(p, 30f, false, out int e2, out _, out float d2) && d2 < hwMap.edges[e2].width * 0.5f + 2.5f) continue;
                    bool hit = false;
                    foreach (var bx in tm.houseBoxes)
                    {
                        Vector2 q = p - bx.c, bv = new Vector2(-bx.u.y, bx.u.x);
                        if (Mathf.Abs(Vector2.Dot(q, bx.u)) < bx.hu + 0.5f && Mathf.Abs(Vector2.Dot(q, bv)) < bx.hv + 0.5f) { hit = true; break; }
                    }
                    if (hit) continue;
                    float g = LatticeY(hwMap, p.x, p.y);
                    CityPropKit.Piece(tm.props, CityPropKit.HvacCondenser, L(p, g - 0.03f, tm), nS, 0f, 0, true);
                    tm.houseBoxes.Add((p, nS, 0.5f, 0.5f));
                    Sb4Acs++;
                    break;
                }
            }
            // ---- two box vents near the ridge, and on one later house in seven a dish
            float R = eave + slope * hv, ridge = hip ? hu - hv : hu;
            if (ridge > 1.2f && hv > 2.4f)
            {
                float sv = ((h >> 6) & 1u) == 0u ? 1f : -1f, d = 0.95f;
                byte pitch = CityPropKit.PitchCode(Mathf.Atan(slope) * Mathf.Rad2Deg);
                if (Sb4Has(CityPropKit.RoofVent) && ((h >> 7) & 3u) != 0u)
                    for (int k = -1; k <= 1; k += 2)
                    {
                        Vector2 p = c + u * (ridge * 0.45f * k) + v * (sv * d);
                        CityPropKit.Piece(tm.props, CityPropKit.RoofVent, L(p, R - slope * d + 0.01f, tm), v * sv, 0f, pitch, true);
                        Sb4Vents++;
                    }
                if (Sb4Has(CityPropKit.SatDish) && !old && ((h >> 9) & 7u) == 0u)
                {
                    float dv2 = hv * 0.55f, su = ((h >> 12) & 1u) == 0u ? 1f : -1f;
                    // (a dish looks south-west and up at its satellite, whichever way the house faces)
                    Vector2 sw = new Vector2(-0.6f, -0.8f); float sg = Vector2.Dot(sw, v) >= 0f ? 1f : -1f;
                    Vector2 p = c + u * (ridge * 0.8f * su) + v * (sg * dv2);
                    CityPropKit.Piece(tm.props, CityPropKit.SatDish, L(p, R - slope * dv2 - 0.02f, tm), sw, 0f, 0, true);
                    Sb4Dishes++;
                }
            }
        }

        /// <summary>A window unit in the lower sash of one ground-floor window (Sb2Band, a side or front wall): mill houses and old
        /// rentals, one in four. <paramref name="p0"/>..<paramref name="p1"/> the opening, <paramref name="ws"/> its sill.</summary>
        static void Sb4WindowUnit(TileMeshes tm, Vector2 p0, Vector2 p1, float ws, float yRef, Vector2 n)
        {
            if (!Sb4Has(CityPropKit.WindowAC) || hwMap == null || ws > yRef + 1.6f) return;
            if (HouseEraOf(houseBrickAt) != EraPrewar) return;
            uint h = Sb4Hash(houseBrickAt, 337u);
            if ((h & 3u) != 0u || sb4WinAt == houseBrickAt) return;
            if (Vector2.Distance(p0, p1) < 0.72f || !HouseNearStreet(houseBrickAt)) return;
            sb4WinAt = houseBrickAt;   // one a house
            CityPropKit.Piece(tm.props, CityPropKit.WindowAC, L((p0 + p1) * 0.5f, ws + 0.02f, tm), n, 0f, 0, true);
            Sb4WinAcs++;
        }
        static Vector2 sb4WinAt = new Vector2(float.NaN, 0f);

        static readonly HashSet<int> sb4Segs = new HashSet<int>();
        /// <summary>Is this point on the pavement or the sidewalk of ANY street, or within <paramref name="gap"/> m behind it? (Until 12-23 only the
        /// driveway's own street was asked for its walk: at a corner a box could stand on the side street's.)</summary>
        static bool Sb4OnStreet(CityMap map, Vector2 p, float gap, bool walks = true)
        {
            sb4Segs.Clear(); map.EdgeSegsInRect(p - Vector2.one * 24f, p + Vector2.one * 24f, sb4Segs);
            foreach (int packed in sb4Segs)
            {
                var e = map.edges[packed >> 12]; int si = packed & 0xFFF; Vector2 a = e.pts[si], d = e.pts[si + 1] - a; float l2 = d.sqrMagnitude;
                if (l2 < 1e-6f) continue;
                Vector2 r = p - (a + d * Mathf.Clamp01(Vector2.Dot(p - a, d) / l2)); float half = e.width * 0.5f + gap + (e.link || e.cls >= 4 ? 3f : 0f), m = r.magnitude;   // (a ramp's or a freeway's shoulder)
                if (m < half || (walks && m < half + 4f && m < half + WalkWidthForTools(map, e, d.x * r.y - d.y * r.x > 0f ? 1 : -1))) return true;
            }
            return false;
        }

        /// <summary>What paving off the streets a plan point of the tile being built lies on: 1 a car park's slab, 2 a yard's asphalt, 3 the strip
        /// between two lots, 4 a lot entrance's way, 5 its throat; 0 none (12-23: the count over the road mesh found 127 mailboxes on the lots' asphalt).</summary>
        public static int Sb4AsphaltAt(CityMap map, Vector2 p) =>
            RailOnLotSlab(map, p) ? 1 : G2ClassAt(p) == 2 ? 2 : LotGapPaveAt(map, p.x, p.y) ? 3 : LotEntWideAt(map, p.x, p.y) ? 4 : Sb4InThroat(map, p) ? 5 : 0;
        static bool Sb4InThroat(CityMap map, Vector2 p) { Bucket none = null; return LotEntThroatBucket(map, new Vector3(p.x, 0f, p.y), ref none); }
        /// <summary>The same for a thing <paramref name="r"/> m wide each way.</summary>
        static bool Sb4OnAsphalt(CityMap map, Vector2 p, float r) =>
            Sb4AsphaltAt(map, p) != 0 || Sb4AsphaltAt(map, p + new Vector2(r, 0f)) != 0 || Sb4AsphaltAt(map, p - new Vector2(r, 0f)) != 0
            || Sb4AsphaltAt(map, p + new Vector2(0f, r)) != 0 || Sb4AsphaltAt(map, p - new Vector2(0f, r)) != 0;

        /// <summary>The mailboxes of a tile: one at the street end of a home's driveway, a step to the side of it, 0.5 m behind the
        /// edge, its door to the street (the old streets have theirs at the door: one in four there).</summary>
        static readonly bool MailTell = System.Environment.GetEnvironmentVariable("PSX_GM_MAIL") == "1";   // (tools)
        static void Sb4Mailboxes(CityMap map, TileMeshes tm, Vector2 min, Vector2 max)
        {
            if (MailTell) Debug.Log($"[MailTell] at ({min.x:0},{min.y:0}): kit {Sb4Has(CityPropKit.Mailbox)}, map {hwMap != null}, drives {tileDrives.Count}");
            sb4WinAt = new Vector2(float.NaN, 0f);   // (the tile's houses are done: the next build of any tile starts clean)
            if (!Sb4Has(CityPropKit.Mailbox) || hwMap == null) return;
            foreach (var d in tileDrives)
            {
                if (d.toLot || d.foot.x < min.x || d.foot.x >= max.x || d.foot.y < min.y || d.foot.y >= max.y) continue;
                var e = map.edges[d.edge];
                if (e.cls > 2) continue;                     // no box on an arterial's kerb
                uint h = Sb4Hash(d.foot, 347u);
                int era = HouseEraOf(d.target);
                if (MailTell) Debug.Log($"[MailTell] drive ({d.foot.x:0.0},{d.foot.y:0.0}) e{d.edge} era {era} walk {WalkWidthForTools(map, e, 1):0.0}/{WalkWidthForTools(map, e, -1):0.0}");
                if (era == EraPrewar && (h & 3u) != 0u) continue;
                Vector2 to = (d.target - d.foot).normalized, nr = d.nrm.normalized;
                if (Vector2.Dot(nr, to) < 0f) nr = -nr;       // away from the street
                float s0 = ((h >> 2) & 1u) == 0u ? 1f : -1f;
                // (round 9: where a sidewalk lies along the kerb the post stood in the middle of it. An old street has its boxes at the
                // doors; a newer one has them at the back of the walk)
                float back = 0.5f; bool atCurb = false;
                Vector2 t1 = e.PointAt(d.s + 1f) - e.PointAt(d.s - 1f);
                float wk = WalkWidthForTools(map, e, t1.x * nr.y - t1.y * nr.x > 0f ? 1 : -1);
                if (wk > 0.3f) { if (era != EraModern) continue; back = wk + 0.3f; if (WalkBandNear(map, e, t1.x * nr.y - t1.y * nr.x > 0f ? 1 : -1, d.s, out float inS, out _, out float inB)) back = (atCurb = inS >= 0.9f) ? Mathf.Min(0.5f, inS - 0.35f) : inB + 0.3f; }   // (12-26: at the curb, in the planting strip, where there is one)
                for (int t = 0; t < (atCurb ? 10 : 2); t++)   // (at the curb a wide driveway's mouth is wider than the usual one: a little farther each time)
                {
                    Vector2 p = d.foot + d.along.normalized * (((t & 1) == 0 ? s0 : -s0) * (CityHouses.DriveW * 0.5f + CityHouses.FlareM + 0.55f + 0.7f * (t >> 1))) + nr * back;
                    if (MailTell) Debug.Log($"[MailTell]   ({p.x:0.0},{p.y:0.0}) back {back:0.0} at the curb {atCurb}: driveway {OnDriveway(p, 0.3f)}, street {Sb4OnStreet(map, p, 0.3f, !atCurb)}, asphalt {Sb4OnAsphalt(map, p, 0.25f)}");
                    if (OnDriveway(p, atCurb ? 0.6f : 0.3f) || atCurb && WsOnWalk(map, p, 0.1f, true)) continue;
                    if (Sb4OnStreet(map, p, 0.3f, !atCurb) || Sb4OnAsphalt(map, p, 0.25f)) continue;
                    CityPropKit.Piece(tm.props, CityPropKit.Mailbox, L(p, PlinthGround(map, p) - 0.02f, tm), -nr, 0f, 0, true);
                    Sb4Mail++;
                    break;
                }
            }
        }

        // =====================================================================
        //  THE CHURCH: steeple and portico (LowRiseChurch)
        // =====================================================================
        /// <summary>Does this church stand its steeple on the ridge over a portico (the classic Carolina front), not on a brick
        /// tower? Six in ten of those whose gable has room for the portico.</summary>
        static bool Sb4RidgeSteeple(uint h, float hv) =>
            Sb4Has(CityPropKit.SteepleSmall) && Sb4Has(CityPropKit.ChurchPortico) && hv >= 3.6f && ((h >> 13) % 10u) < 6u;

        /// <summary>The steeple on a square of half width <paramref name="w"/> at <paramref name="at"/>, its foot at y.</summary>
        static void Sb4Steeple(TileMeshes tm, Vector2 at, Vector2 front, float w, float y, float area)
        {
            byte kind = w >= 2.0f && Sb4Has(CityPropKit.SteepleMedium) ? CityPropKit.SteepleMedium : CityPropKit.SteepleSmall;
            // (the medium steeple is 22 m by itself: a small nave carries it shorter)
            float sy = kind == CityPropKit.SteepleMedium ? (area < 700f ? 0.70f : 0.85f) : area < 350f ? 0.85f : 1f;
            CityPropKit.Piece(tm.props, kind, L(at, y, tm), front, 2f * w, CityPropKit.HeightCode(sy), true);
            Sb4Steeples++;
        }

        /// <summary>The portico on the street gable: four columns, a pediment and the doors, on a stone platform.</summary>
        static void Sb4Portico(TileMeshes tm, CityMap map, Vector2 mid, Vector2 n, float floor, float foot, float eave, float wall)
        {
            // (round 9: to the front's size, up to 1.6 times: on a 28 m gable r8's stood as a garden porch)
            float k = Mathf.Clamp(Mathf.Min((eave - floor + 0.9f) / 5.99f, wall * 0.36f / 5.06f), 1f, 1.6f);
            var keep = Bucket.Tint; Bucket.Tint = Sb2White;
            var st = buckets[(int)Slot.RoofFlat];
            Vector2 al = new Vector2(-n.y, n.x);
            float hw = 2.75f * k, dp = 2.75f * k;
            Vector2 a0 = mid - al * hw, a1 = mid + al * hw, f0 = a0 + n * dp, f1 = a1 + n * dp;
            float y = floor + 0.03f, hS = (y - foot) / RoofFlatM;
            st.Up(L(a0, y, tm), L(a1, y, tm), L(f1, y, tm), L(f0, y, tm), new Vector2(0f, 0f), new Vector2(2f * hw / RoofFlatM, 0f), new Vector2(2f * hw / RoofFlatM, dp / RoofFlatM), new Vector2(0f, dp / RoofFlatM));
            st.Wall(L(f0, 0f, tm), L(f1, 0f, tm), foot, y, n, 0f, 2f * hw / RoofFlatM, 0f, hS);
            st.Wall(L(a0, 0f, tm), L(f0, 0f, tm), foot, y, -al, 0f, dp / RoofFlatM, 0f, hS);
            st.Wall(L(f1, 0f, tm), L(a1, 0f, tm), foot, y, al, 0f, dp / RoofFlatM, 0f, hS);
            Bucket.Tint = keep;
            CityPropKit.Piece(tm.props, CityPropKit.ChurchPortico, L(mid + n * (1.3f * k), y - 0.01f, tm), n, 5.055f * k, CityPropKit.HeightCode(k));
            hwMap = map; houseBrickAt = mid;
            Sb4Flight(tm, mid + n * dp, n, al, y);
            Sb4Porticos++;
        }

        // =====================================================================
        //  THE STRIP CENTRE: canopy bays, roof units
        // =====================================================================
        /// <summary>The next EmitStorefront is a strip centre's (EmitBays has just drawn its storefront).</summary>
        static bool sb4Strip;

        /// <summary>The covered walk along a strip centre's front a..c: whole canopy bays of about 6 m, square columns at their
        /// joints. False: no model (EmitStorefront's flat canopy).</summary>
        static bool Sb4CanopyRow(TileMeshes tm, Vector2 a, Vector2 c, float yFloor, float split, Vector2 n)
        {
            if (!Sb4HasStrip(CityPropKit.StripCanopy)) return false;
            float len = Vector2.Distance(a, c);
            if (len < 2.5f || split < yFloor + 3.2f) return false;
            int bays = Mathf.Max(1, Mathf.RoundToInt(len / 6f)), run = sb5RunAt;
            bool known = run >= 0 && run < sb5CanY.Count;
            float bw = len / bays, y = known ? sb5CanY[run] : Mathf.Min(yFloor + 3.05f, split - 0.95f);
            Vector2 dir = (c - a) / len;
            for (int i = 0; i < bays; i++)
            {
                CityPropKit.Piece(tm.props, CityPropKit.StripCanopy, L(a + dir * (bw * (i + 0.5f)) + n * 1.2f, y, tm), n, bw, 0, true);
                Sb4Canopies++;
            }
            {
                for (int i = 0; i <= bays; i++)
                {
                    // (round 6: a joint of two floors under one canopy has one column, the run before it draws it, down to the lower)
                    if (i == 0 && known && run > 0 && Mathf.Abs(sb5CanY[run - 1] - y) < 0.01f) continue;
                    bool joint = i == bays && known && run + 1 < sb5CanY.Count && Mathf.Abs(sb5CanY[run + 1] - y) < 0.01f;
                    float x = joint ? len : Mathf.Clamp(bw * i, 0.2f, len - 0.2f);
                    Vector2 p = a + dir * x + n * 2.15f;
                    float foot = joint ? Mathf.Min(yFloor, stepRuns[run + 1].rf) : yFloor;
                    if (fixMap != null) { float g = LatticeY(fixMap, p.x, p.y); if (g > foot - 0.6f) foot = Mathf.Min(foot, g); }   // on the lot, where it falls away from the walk
                    Sb3BoxPost(tm, p, n, foot - 0.03f, y + 0.08f);   // (round 7: a boxed post, as the 1980s built them - the porch post was a classical column)
                }
            }
            // (round 7) the walk is lit: a fluorescent fixture in the canopy's ceiling every two bays
            for (int i = 0; i < bays; i += 2)
            {
                Vector2 q = a + dir * (bw * (i + (i + 1 < bays ? 1f : 0.5f))) + n * 1.3f;
                Vector3 hd = L(q, y - 0.05f, tm);
                tm.lamps.Add(new Lamp { foot = new Vector3(hd.x, yFloor, hd.z), head = hd, height = y - 0.05f - yFloor, kind = LampDeck, breakaway = true, mercury = true });
            }
            sb5CanopyY = y;
            Sb9QueueWalk(a, c, n, yFloor);
            return true;
        }

        /// <summary>The shops' signs over the walk, one a shop (a bay of the storefront, about 7.5 m), on the wall over the canopy:
        /// nine shops in ten have one, no word twice in a row.</summary>
        static bool Sb4SignRow(TileMeshes tm, Vector2 a, Vector2 c, float split, float y1, Vector2 n)
        {
            float face = sb5CanopyY; sb5CanopyY = float.NaN;
            if (!Sb4HasStrip(CityPropKit.StripSign0)) return false;
            if (sb3One) face = float.NaN;   // (round 7: a one-storey strip has its band for them, over the canopy)
            float len = Vector2.Distance(a, c), room = y1 - 0.1f - (split + 0.05f);
            bool onFace = !float.IsNaN(face);   // (round 6: on the canopy's face, as they hang - over the canopy they covered the storey's windows)
            if (len < 4.5f) return onFace;
            if (!onFace && room < 0.75f) return false;
            int shops = Mathf.Max(1, Mathf.RoundToInt(len / CovBayM));
            float bw = len / shops, sy = Mathf.Min(1f, room / 1.1f), y = split + 0.05f + Mathf.Max(0f, (room - 1.1f) * 0.35f);
            if (onFace) { sy = 0.72f; y = face + 0.17f; }
            else if (sb3One)
            {
                // the middle of the band Sb3Fascia draws, over its stripe
                float b0 = sb3BandY + 0.26f, b1 = Mathf.Min(y1 - 0.30f, sb3BandY + 2.2f), hs = Mathf.Min(1f, (bw - 1.0f) / 4.4f) * 1.1f;
                sy = Mathf.Min(1f, (b1 - b0 - 0.1f) / Mathf.Max(0.1f, hs));
                if (sy < 0.5f) return true;
                y = b0 + (b1 - b0 - hs * sy) * 0.5f;
            }
            Vector2 dir = (c - a) / len;
            for (int i = 0; i < shops; i++)
            {
                int k = Sb4Word(a, dir, bw, i);
                if (k < 0) continue;   // to let
                float w = Mathf.Min(onFace ? 3.4f : 4.4f, bw - 1.0f);
                CityPropKit.Piece(tm.props, (byte)(CityPropKit.StripSign0 + k), L(a + dir * (bw * (i + 0.5f)) + n * (onFace ? 2.39f : sb3One ? 0.10f : 0.02f), y, tm), n, w, CityPropKit.HeightCode(onFace ? sy : sy * w / 4.4f), true);
                Sb4Signs++;
            }
            return true;
        }
        public static int Sb4Signs;

        /// <summary>Shop <paramref name="i"/>'s word on the run that starts at <paramref name="a"/> (never the same twice in a row), -1 to
        /// let: the sign over the walk and the room behind the glass are the same shop's.</summary>
        static int Sb4Word(Vector2 a, Vector2 dir, float bw, int i)
        {
            // (round 9: counted along the whole front, not from each step of its floor: r8 had one hair salon beside the next at a
            // step. Seven on in a list of 24 each time: no name twice within 24 shops)
            int g = sb9Bay0 + i;
            // (round 15: dealt by PLACE, not by building: a store of two walls had its donuts twice, and so had two neighbours. The number
            // goes up with every 6 m along the wall's own line, counted from the middle of its 512 m square: no trade twice on one side of a
            // street within 140 m)
            Vector2 w0 = a - dir * (bw * sb9Bay0), o0 = new Vector2(Mathf.Round(w0.x / 512f), Mathf.Round(w0.y / 512f)) * 512f;
            int b = Mathf.RoundToInt(Vector2.Dot(w0 - o0, dir) / 6f);
            uint h = HouseHash(sb3Seed, g + (dir.x > 0f ? 97 : 0) + (dir.y > 0f ? 193 : 0), 359u);
            if ((h >> 8) % 10u == 0u) return -1;
            int k = ((b + g) * 7 + (dir.x > 0f ? 5 : 0) + (dir.y > 0f ? 11 : 0)) % CityPropKit.StripSigns;
            return k < 0 ? k + CityPropKit.StripSigns : k;
        }

        /// <summary>A roof unit in place of GearBox's plain box (the box's own place and clearances).</summary>
        static bool Sb4RoofUnit(TileMeshes tm, Vector2 at, Vector2 u, float y)
        {
            if (!Sb4HasStrip(CityPropKit.StripRtu)) return false;
            CityPropKit.Piece(tm.props, CityPropKit.StripRtu, L(at, y - 0.02f, tm), new Vector2(-u.y, u.x), 0f, 0, true);
            Sb4Rtus++;
            return true;
        }

        // =====================================================================
        //  THE DRIVE-THROUGH RESTAURANT
        // =====================================================================
        /// <summary>Is this mapped shop the restaurant's size and place, and one of the four in ten; the way it faces.</summary>
        public static bool Sb4FoodSpot(CityMap map, CityMap.Footprint f, out Vector2 n)
        {
            n = Vector2.zero;
            if (f == null || f.pts == null || f.style != 4 || f.hidden || f.part || f.roof != 0 || f.minH > 0.05f || f.landmark != 0) return false;
            if (map.footprintBounds.Contains(f.centre)) return false;
            float w = 2f * f.hu, d = 2f * f.hv;
            if (w < 14f || w > 25f || d < 8.5f || d > 16f || LrArea(f.pts) < 0.8f * w * d) return false;
            if (((LrHash(f.centre, 71) >> 4) % 10u) >= 4u) return false;
            if (!map.NearestRoadPoint(f.centre, 90f, true, out int ei, out float s, out _)) return false;
            Vector2 to = (map.edges[ei].PointAt(s) - f.centre).normalized, v = new Vector2(-f.u.y, f.u.x);
            n = Vector2.Dot(to, v) >= 0f ? v : -v;
            return true;
        }

        /// <summary>The pictures' helper: the churches within <paramref name="r"/> m, nearest first.</summary>
        public static List<CityMap.Footprint> Sb4Churches(CityMap map, Vector2 p, float r)
        {
            var l = new List<CityMap.Footprint>();
            for (int i = 0; i < map.footprints.Length; i++)
            {
                var f = map.footprints[i];
                if (f != null && (f.centre - p).sqrMagnitude < r * r && LrInfoOf(i, out var info) && info.cls == LcChurch) l.Add(f);
            }
            l.Sort((a, b) => (a.centre - p).sqrMagnitude.CompareTo((b.centre - p).sqrMagnitude));
            return l;
        }

        static readonly byte[] Sb4FoodWords = { 4, 5, 12, 13, 16 };   // (strip_signs.py: pizza, wings, donuts, tacos, Chinese food)

        /// <summary>A small shop building by a road or lot, outside the core, the size of the restaurant's shell (about 18 x 11 m),
        /// drawn as it: four in ten of them. The shell faces the road (its colliders are the model's).</summary>
        static bool Sb4Restaurant(CityMap map, TileMeshes tm, int fi, CityMap.Footprint f, float floor, float y0)
        {
            if (!Sb4HasStrip(CityPropKit.FastFoodShell) || skylineBuild || !Sb4FoodSpot(map, f, out Vector2 n)) return false;
            float w = 2f * f.hu;
            // the platform under it, down to the building's foot
            var keep = Bucket.Tint; Bucket.Tint = Sb2White;
            var st = buckets[(int)Slot.RoofFlat];
            float sx = Mathf.Clamp(w, 16f, 21.5f), hx = sx * 0.5f + 0.4f, hz = 6.5f;
            Vector2 al = new Vector2(-n.y, n.x), p0 = f.centre + al * hx + n * hz, p1 = f.centre - al * hx + n * hz, p2 = f.centre - al * hx - n * hz, p3 = f.centre + al * hx - n * hz;
            float y = floor + 0.02f;
            st.Up(L(p0, y, tm), L(p1, y, tm), L(p2, y, tm), L(p3, y, tm), p0 / RoofFlatM, p1 / RoofFlatM, p2 / RoofFlatM, p3 / RoofFlatM);
            st.Wall(L(p1, 0f, tm), L(p0, 0f, tm), y0, y, n, 0f, 2f * hx / RoofFlatM, 0f, (y - y0) / RoofFlatM);
            st.Wall(L(p3, 0f, tm), L(p2, 0f, tm), y0, y, -n, 0f, 2f * hx / RoofFlatM, 0f, (y - y0) / RoofFlatM);
            st.Wall(L(p2, 0f, tm), L(p1, 0f, tm), y0, y, -al, 0f, 2f * hz / RoofFlatM, 0f, (y - y0) / RoofFlatM);
            st.Wall(L(p0, 0f, tm), L(p3, 0f, tm), y0, y, al, 0f, 2f * hz / RoofFlatM, 0f, (y - y0) / RoofFlatM);
            Bucket.Tint = keep;
            CityPropKit.Piece(tm.props, CityPropKit.FastFoodShell, L(f.centre, y - 0.01f, tm), n, sx);
            // (round 9) its sign: r8's board was blank. One of the strip centres' own food words over the board on the mansard
            if (Sb4HasStrip(CityPropKit.StripSign0))
            {
                float bw = Mathf.Min(4.8f, 4.82f * sx / 18f), bh = bw * 0.25f;
                CityPropKit.Piece(tm.props, (byte)(CityPropKit.StripSign0 + Sb4FoodWords[(LrHash(f.centre, 71) >> 12) % (uint)Sb4FoodWords.Length]),
                                  L(f.centre + n * 6.0f, y - 0.01f + 4.69f - bh * 0.5f, tm), n, bw, CityPropKit.HeightCode(bh / 1.1f), true);
            }
            Sb4Food++;
            return true;
        }
    }
}
