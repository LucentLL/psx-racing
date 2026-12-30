using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  GROUND-143 (PSX_CITY_GROUND4 = 1 / 0; the default: Ground4On, below. It shapes baked tiles). What was left of the owner's slide 6 of 12-24
    //  after GROUND3 (tools/city/ground_map.py over the tiles of his race routes):
    //    1. SCRAPS OF A CAR PARK. A surveyed lot keeps off the street by the walk and 1.2 m (SurveyRoadStrips), a corner by 4.5 m. Where the
    //       county's outline and the game's street run side by side, what is left past that strip is no car park: it is a row of asphalt
    //       crumbs and slivers in the grass, metres from the lot they belong to. A piece of a lot that is cut off from the rest of it, and is
    //       small or thinner than a car, is not laid, unless a way in or another lot leads on to it.
    //    2. LOOSE WALKS. The paved Uptown disc's private walks and pads (survey 3): a small one that meets no walk, wall, lot or
    //       driveway is a grey triangle in the middle of the lawn. It is not laid. A walk that does lead to the street is no longer cut off 1.2 m
    //       before the street's walk (that strip is for a car park's planted edge), and it bridges up to 3.2 m of lawn to it.
    //    3. RULED LINES. A guessed yard ended along the 8 m lattice where the tree cover changes slowly (G4Canopy).
    // ======================================================================
    public static partial class CityMeshes
    {
        public static bool Ground4On = System.Environment.GetEnvironmentVariable("PSX_CITY_GROUND4") != "0";
        /// <summary>PSX_CITY_YARDLINE = 1: the three photo-confirmed yards follow the wandering line, not the survey's cells. Not good yet: the yard by I-77 spills
        /// down its bank and shows from the road (-2937,6290).</summary>
        public static bool G4YardLineOn = System.Environment.GetEnvironmentVariable("PSX_CITY_YARDLINE") == "1";

        /// <summary>PSX_CITY_SOFTEDGE = 1 / 0: the straight cuts that are left. The first two of the photo-confirmed yards end on the wandering line (they
        /// ended as if ruled, 31 and 28 m, on the survey's 64 m cells); the ground a surveyed lot leaves beside a road narrows away from a junction
        /// over 12 m instead of in one step.</summary>
        public static bool SoftEdgeOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SOFTEDGE") != "0";
        static bool G4YardLine(int k) => G4YardLineOn || SoftEdgeOn && k < 2;
        static float SoftStripW(CityMap map, CityMap.Edge e, int side, float s, bool ja, bool jb)
        {
            float w = Mathf.Max(StripMinM, PlannedWalkW(map, e, side, s) + StripPast(map, e, side, s)), d = Mathf.Min(ja ? s : 999f, jb ? e.length - s : 999f);
            return Mathf.Lerp(w, Mathf.Max(w, StripCornerM), Mathf.Clamp01((24f - d) / 12f));
        }
        /// <summary>What a lot of this tile lays at a plan point: 0 nothing, 1 asphalt, 2 concrete (a driveway, a private walk).</summary>
        static int StripLotAt(CityMap map, Vector2 q)
        {
            if (OnRoadStrip(q)) return 0;   // the grass along the walk stays, whichever lot runs up to it
            foreach (int li in tileLots) { var L = map.lots[li]; if (!L.filler && q.x >= L.box.x && q.x <= L.box.z && q.y >= L.box.y && q.y <= L.box.w && LotClass(map, li, q, true) == 1) return L.survey >= 2 || LotCorridorConcrete(map, L) ? 2 : 1; }
            return 0;
        }

        /// <summary>One band of the slope behind a walk (LayStripQuad), over a lot's paving: laid in the paving's own material. Beside an entrance the slope
        /// leads from the ramp's depth back to the walk's in one long quad, and in grass that was a spike of lawn on the asphalt, up to 40 cm over it.</summary>
        static bool StripBandOnLot(CityMap map, Vector3 o, Vector3[] prof, int q, bool noFins)
        {
            Vector3 a = profPrev[q], b = profPrev[q + 1], c = prof[q + 1], d = prof[q]; var m = (a + b + c + d) * 0.25f;
            // (only that quad: a planted slope along the walk, as deep at both its ends, stays the lawn it is)
            float r0 = new Vector2(profPrev[2].x - profPrev[0].x, profPrev[2].z - profPrev[0].z).magnitude, r1 = new Vector2(prof[2].x - prof[0].x, prof[2].z - prof[0].z).magnitude; if (Mathf.Abs(r0 - r1) < 1f || (SlopeEntOn && !NearLotEntrance(map, m.x, m.z))) return false;
            int k = StripLotAt(map, new Vector2(m.x, m.z)); if (k == 0) return false;
            var bk = k == 1 ? buckets[(int)SlotOf(JunctionProfile, Surface.AsphaltOld)] : GroundBucket(true); int at = bk.v.Count;
            foreach (var p in new[] { a, b, c, d }) { bk.v.Add(p - o); bk.uv.Add(k == 1 ? new Vector2(p.x / 12f, p.z / 12f) : GroundUV(true, p.x, p.z)); }
            StripTris(bk, at, at + 1, at + 2, at + 3, noFins); return true;
        }

        /// <summary>(GROUND 12-29, with PSX_CITY_OUTLINEPROFILE=1) A plaza that runs up to the walk (Winona and Carson at South Tryon): no strip of lawn between the two.</summary>
        static bool PlazaAt(CityMap map, Vector3 p)
        {
            if (!OutlineProfileOn || !SurveyLotsOn) return false; var q = new Vector2(p.x, p.z); if (!CityParts.Here(q)) return false;
            foreach (int li in tileLots)
            {
                var L = map.lots[li]; if (L.survey != 3 || q.x < L.box.x || q.x > L.box.z || q.y < L.box.y || q.y > L.box.w || !InRing(L.ring, q)) continue; bool hole = false;
                if (L.holes != null) foreach (var h in L.holes) if (InRing(h, q)) { hole = true; break; }
                if (!hole) return true;
            }
            return false;
        }

        /// <summary>(GROUND 12-29) A concrete throat (LotEntConcrete) ends where its lot begins: the bands of it that lie over the lot's asphalt are asphalt. As concrete they stood on the lot as a star.</summary>
        static readonly bool throatTell = System.Environment.GetEnvironmentVariable("PSX_CITY_THROAT_TELL") == "1";
        static bool ThroatBandOnLot(CityMap map, Vector3 o, Vector3[] prof, int q, bool noFins)
        {
            Vector3 a = profPrev[q], b = profPrev[q + 1], c = prof[q + 1], d = prof[q]; var m = (a + b + c + d) * 0.25f; if (StripLotAt(map, new Vector2(m.x, m.z)) != 1) return false;
            // the lot's own asphalt lies under it: no band at all. It kept the height of the full curb, and the lot was raised to it: 2.7 in over the lowered walk (3rd Street at -2355,4227; today's game is level there)
            int on = 0; for (int i = 0; i < 3; i++) for (int k = 0; k < 3; k++) { var v = Vector3.Lerp(Vector3.Lerp(a, d, 0.2f + 0.3f * i), Vector3.Lerp(b, c, 0.2f + 0.3f * i), 0.2f + 0.3f * k); if (StripLotAt(map, new Vector2(v.x, v.z)) == 1) on++; }
            if (throatTell) Debug.Log($"[ThroatBand] {on} of 9 at ({m.x:0.0},{m.z:0.0}) y {m.y:0.000} band {q}"); if (on >= 6) return true;
            var bk = buckets[(int)SlotOf(JunctionProfile, Surface.AsphaltOld)]; int at = bk.v.Count; foreach (var p in new[] { a, b, c, d }) { bk.v.Add(p - o); bk.uv.Add(new Vector2(p.x / 12f, p.z / 12f)); }
            StripTris(bk, at, at + 1, at + 2, at + 3, noFins); return true;
        }

        /// <summary>The side of an entrance's ramp stands over the lot beside it by up to 40 cm: a brown face, a wedge from the driver's seat. Over a lot's
        /// asphalt it runs out as asphalt, one in four and two metres at most, on to the lot; the face stays behind it and closes its ends.</summary>
        static bool SkirtLotSlope(CityMap map, Vector3 o, Vector3 P, Vector3 Q, Vector2 nrm, float hP, float hQ)
        {
            if (Mathf.Max(hP, hQ) > 0.8f) return false; var m = 0.5f * (P + Q) + o; if (SlopeEntOn && !NearLotEntrance(map, m.x, m.z)) return false; if (StripLotAt(map, new Vector2(m.x + nrm.x * 0.4f, m.z + nrm.y * 0.4f)) != 1) return false;
            Vector3 Foot(Vector3 p, float h) { float run = Mathf.Clamp(4f * h, 0.05f, 2f); float x = p.x + nrm.x * run, z = p.z + nrm.y * run; return new Vector3(x, Mathf.Min(p.y, LatticeY(map, x + o.x, z + o.z) - 0.01f), z); }
            Vector3 P2 = Foot(P, hP), Q2 = Foot(Q, hQ); Vector2 U(Vector3 p) => new Vector2((p.x + o.x) / 12f, (p.z + o.z) / 12f);
            buckets[(int)SlotOf(JunctionProfile, Surface.AsphaltOld)].Up(P, Q, Q2, P2, U(P), U(Q), U(Q2), U(P2)); return true;
        }

        /// <summary>(CROSSING 144; PSX_CITY_SLOPEENT=0: as before) Both slopes above belong to an entrance. At a corner far from any (Thrift Road at -4825,5242) one section in three was longer than its neighbor
        /// and turned to asphalt: black spikes in the lawn.</summary>
        public static readonly bool SlopeEntOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SLOPEENT") != "0";
        const float SlopeEntSideM = 3.5f, SlopeEntDeepM = 17f;
        static bool NearLotEntrance(CityMap map, float x, float z)
        {
            if (!LotEntOn || !LotsOn || map.lotEntrances == null || map.lotEntrances.Length == 0) return false; EnsureLotEntRamps(map);
            if (!lotEntRampByTile.TryGetValue(LotTileKey(Mathf.FloorToInt(x / TileSize), Mathf.FloorToInt(z / TileSize)), out var l)) return false;
            foreach (int i in l)
            {
                var a = lotEntRampA[i]; var b = lotEntRampB[i]; float dx = x - a.x, dz = z - a.y, dep = dx * b.x + dz * b.y; if (dep > -1f && dep < SlopeEntDeepM && Mathf.Abs(dx * a.z + dz * a.w) <= b.z + SlopeEntSideM) return true;
            }
            return false;
        }

        /// <summary>Does a filler lie along this piece of a lot's edge, on its land side?</summary>
        static bool FillerAlong(CityMap map, Vector2 a, Vector2 b, Vector2 outw)
        {
            float x0 = Mathf.Min(a.x, b.x) - 1f, x1 = Mathf.Max(a.x, b.x) + 1f, z0 = Mathf.Min(a.y, b.y) - 1f, z1 = Mathf.Max(a.y, b.y) + 1f;   // (an older outline overlaps the surveyed lot by a foot or two)
            foreach (int li in tileLots) { var L = map.lots[li]; if (L.filler && L.box.z >= x0 && L.box.x <= x1 && L.box.w >= z0 && L.box.y <= z1) return true; }
            return false;
        }
        /// <summary>Is the ground a curb would stand on, or just behind it, paved by a filler or by another lot? Beside a filler only: a curb there stood in the
        /// open lot like a dropped stone (104 of them on 137 tiles of Uptown, seen in the pictures).</summary>
        static bool LandPaved(CityMap map, int li, Vector2 m, Vector2 outw)
        {
            Vector2 q0 = m + outw * 0.15f, q1 = m + outw * 0.4f;
            foreach (int lj in tileLots)
            {
                if (lj == li) continue; var L = map.lots[lj]; if (L.aisleOnly || L.ring == null) continue;
                if (q0.x >= L.box.x && q0.x <= L.box.z && q0.y >= L.box.y && q0.y <= L.box.w && LotClass(map, lj, q0, true) == 1) return true;
                if (q1.x >= L.box.x && q1.x <= L.box.z && q1.y >= L.box.y && q1.y <= L.box.w && LotClass(map, lj, q1, true) == 1) return true;
            }
            return false;
        }

        static readonly Dictionary<int, bool> g4Hang = new Dictionary<int, bool>(); static CityMap g4HangFor;
        /// <summary>A filler joins two pieces of paving. Where one of them is not laid after all (a scrap, a loose driveway, the grass along the street) it would lead from
        /// the lot into the lawn, a nick with broken curbs (-3224,5521): such a one is not laid. Asked of the map and the rules' trims only: every tile gets the same answer.</summary>
        static bool G4Hangs(CityMap map, int li)
        {
            if (g4HangFor != map) { g4HangFor = map; g4Hang.Clear(); }
            if (g4Hang.TryGetValue(li, out bool was)) return was;
            G3Bind(map); var trims = fanFloorTrims != null && fanFloorTrims.control != null ? fanFloorTrims.control : fanFloorTrims;
            var R = map.lots[li].ring; int n = R.Length; float area = 0f; for (int i = 0, j = n - 1; i < n; j = i++) area += R[j].x * R[i].y - R[i].x * R[j].y; float turn = area > 0f ? 1f : -1f, all = 0f, laid = 0f, lost = 0f;
            for (int i = 0; i < n; i++)
            {
                Vector2 a = R[i], d = R[(i + 1) % n] - a; float len = d.magnitude; if (len < 1e-4f) continue; var o = new Vector2(d.y, -d.x) / len * (turn * 0.75f); int k = Mathf.Max(1, Mathf.CeilToInt(len / 0.4f)); float st = len / k; all += len;
                for (int q = 0; q < k; q++)
                {
                    var p = a + d * ((q + 0.5f) / k) + o; bool gone = false, there = false; var l = LotsInTile(map, Mathf.FloorToInt(p.x / TileSize), Mathf.FloorToInt(p.y / TileSize)); if (l == null) continue;
                    foreach (int lj in l)
                    {
                        var L = map.lots[lj]; if (L.filler || L.ring == null || p.x < L.box.x || p.x > L.box.z || p.y < L.box.y || p.y > L.box.w || !InRing(L.ring, p)) continue;
                        bool hole = false; foreach (var h in L.holes) if (InRing(h, p)) { hole = true; break; } if (hole) continue;
                        if (L.survey == 2 && Ground3On && G3LooseDrive(map, trims, lj) || Ground4On && G4Scrap(map, lj, p) || (L.survey & 1) != 0 && G4OnStrip(map, p)) { gone = true; continue; }
                        there = true; break;
                    }
                    if (there) laid += st; else if (gone) lost += st;
                }
            }
            return g4Hang[li] = lost >= 1.2f && laid < 0.5f * all;
        }
        /// <summary>The ground along a street that no surveyed lot takes (SurveyRoadStrips' width away from a corner).</summary>
        static bool G4OnStrip(CityMap map, Vector2 q)
        {
            if (!map.NearestRoadPoint(q, 30f, false, out int ei, out float s, out float d) || ei < 0) return false; var e = map.edges[ei]; if (e.ElevatedAt(s)) return false;
            LineModel.Extents(e, s, out float eM, out float eP); int side = Vector2.Dot(q - e.PointAt(s), LineModel.SectionLeft(e, s)) > 0f ? 1 : -1;
            return d <= (side > 0 ? eP : eM) + Mathf.Max(StripMinM, PlannedWalkW(map, e, side, s) + StripPast(map, e, side, s));
        }

        /// <summary>(tools) Why a plan point of the tile just built is no lot, or which lot it is.</summary>
        public static string G4Why(CityMap map, Vector2 p)
        {
            var sb = new System.Text.StringBuilder();
            foreach (int li in tileLots)
            {
                var L = map.lots[li]; if (p.x < L.box.x - 1f || p.x > L.box.z + 1f || p.y < L.box.y - 1f || p.y > L.box.w + 1f || !InRing(L.ring, p)) continue;
                sb.Append($" lot {li} (survey {L.survey}): ").Append(LotClass(map, li, p, true) == 1 ? "laid" : "not laid"); for (int h = 0; h < L.holes.Length; h++) if (InRing(L.holes[h], p)) sb.Append($" hole {h}");
            }
            if (OnFan(p)) sb.Append(" junction fan"); if (OnBand(p)) sb.Append(" road band"); if (OnRoadStrip(p)) sb.Append(" road strip");
            if (map.NearestRoadPoint(p, 30f, false, out int ei, out float s, out float d) && ei >= 0) { LineModel.Extents(map.edges[ei], s, out float m, out float q); sb.Append($" nearest road {ei} at {s:0.0} of {map.edges[ei].length:0.0}, {d:0.0} m off, half widths {m:0.0} {q:0.0}, ends {map.nodeEdges[map.edges[ei].a].Count} {map.nodeEdges[map.edges[ei].b].Count}"); }
            return sb.ToString();
        }

        public static class G4Stats
        {
            public static int scraps, pads, led; public static float scrapM2, padM2; public static long ticks;
            public static void Reset() { scraps = pads = led = 0; scrapM2 = padM2 = 0f; }
            public static string Line() => $"ground4 {(Ground4On ? "ON" : "off")}: {scraps} scraps of lots not laid ({scrapM2:0} m2), {pads} loose walks and pads not laid ({padM2:0} m2), {led} private walks led on to the street's walk";
        }

        /// <summary>The tree cover that decides where a guessed yard ends. The cover's own grid changes by a hundredth in 8 m in places, so the line ran
        /// along the lattice, and the cut's test (5 cm either side) did not see that it parted two classes: 48 m of asphalt ended as if ruled beside
        /// Matheson Avenue. The line now wanders by a few metres, as a wood's edge does.</summary>
        static float G4Canopy(float x, float z) => !Ground4On ? CityCanopy.Fraction(x, z) : CityCanopy.Fraction(x, z) + 0.05f * G3Noise(x / 31f + 3f, z / 31f) + 0.025f * G3Noise(x / 11f, z / 11f + 9f);
        static bool G4Parts(Vector2 a, Vector2 b)
        {
            var d = b - a; float len = d.magnitude; if (len < 0.05f) return false; var n = new Vector2(-d.y, d.x) / len * 0.8f;
            for (int k = 0; k < 5; k++) { var p = a + d * ((k + 0.5f) / 5f); if (G2ClassAt(p + n) != G2ClassAt(p - n)) return true; }
            return false;
        }

        // ---- 2. a private walk goes on to the street's walk ----------------------
        static CityMap g4WalkFor; static HashSet<int> g4Walked; const float G4WalkGapM = 3.2f;
        /// <summary>Every private walk in or beside the tile, before its lots are gathered: one led on may reach over the tile's edge.</summary>
        static void G4LeadIn(CityMap map, int tx, int tz)
        {
            if (map.surveyLotsFrom < 0 || surveyMapFor != map) return;
            if (g4WalkFor != map) { g4WalkFor = map; g4Walked = new HashSet<int>(); }
            for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++)
            {
                var l = LotsInTile(map, tx + dx, tz + dz); if (l == null) continue;
                foreach (int li in l.ToArray()) if (map.lots[li].survey == 3 && !map.lots[li].filler && g4Walked.Add(li)) G4LeadWalk(map, li);
            }
        }

        /// <summary>PSX_CITY_WALKLEAD = 1: private walks (survey 3) are led on to the street's walk and laid over the slope behind it. OFF: the land behind a walk lies up to a
        /// foot lower or higher than the walk's back, the slope takes that up, and a slab laid through it at the land's own level left a step with a brown face beside the
        /// walk (-3565,3117). It needs a ramp first.</summary>
        public static bool G4WalkLeadOn = System.Environment.GetEnvironmentVariable("PSX_CITY_WALKLEAD") == "1";

        /// <summary>The county's outline of a private walk ends at the county's street walk; the game's lies up to a few metres off, and a ribbon of
        /// lawn was left between the two. The sides that look at a street's walk from no further than G4WalkGapM go on to its back.</summary>
        static void G4LeadWalk(CityMap map, int li)
        {
            var L = map.lots[li]; int n0 = L.ring.Length; if (n0 < 3) return;
            float area = 0f; for (int i = 0, j = n0 - 1; i < n0; j = i++) area += L.ring[j].x * L.ring[i].y - L.ring[i].x * L.ring[j].y; float turn = area > 0f ? 1f : -1f;
            var P = new List<Vector2>(n0 * 2); for (int i = 0; i < n0; i++) { Vector2 a = L.ring[i], b = L.ring[(i + 1) % n0]; int k = Mathf.Clamp(Mathf.CeilToInt((b - a).magnitude / 2f), 1, 60); for (int q = 0; q < k; q++) P.Add(Vector2.Lerp(a, b, (float)q / k)); }
            int n = P.Count; var to = new Vector2[n]; var on = new bool[n]; bool any = false;
            for (int i = 0; i < n; i++)
            {
                if (!map.NearestRoadPoint(P[i], 30f, false, out int ei, out float s, out float d) || ei < 0) continue; var e = map.edges[ei]; if (e.tunnel || e.ElevatedAt(s) || d < 0.1f) continue;
                LineModel.Extents(e, s, out float eM, out float eP); var c = e.PointAt(s); int side = Vector2.Dot(P[i] - c, LineModel.SectionLeft(e, s)) > 0f ? 1 : -1; float w = PlannedWalkW(map, e, side, s); if (w < 0.6f) continue;
                float gap = d - (side > 0 ? eP : eM) - w; if (gap > G4WalkGapM || gap < -0.2f) continue;
                on[i] = true; to[i] = P[i] + (c - P[i]) / d * (gap + 0.25f);
            }
            var front = new bool[n];
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n; if (!on[i] || !on[j]) continue; var d = P[j] - P[i]; float len = d.magnitude; if (len < 0.02f) continue;
                var outw = new Vector2(d.y, -d.x) / len * turn; var way = to[i] + to[j] - P[i] - P[j]; if (way.magnitude < 0.5f) continue;
                if (Vector2.Dot(outw, way.normalized) < 0.6f || G3Footprint(map, 0.25f * (to[i] + to[j] + P[i] + P[j]), 0f)) continue;
                front[i] = true; any = true;
            }
            if (!any) return;
            // the town's own sidewalk is in the survey too: long, along the street, no deeper than a walk, behind a planted strip. That strip is real and stays
            // (looked at over the county's photos: 15 of 36 walks led on are right, 5 wrong, 3 of those this case)
            for (int i = 0; i < n; i++)
            {
                if (!front[i] || front[(i + n - 1) % n]) continue; float run = 0f; int c = 0, thin = 0, j = i;
                for (; c < n && front[j]; j = (j + 1) % n) { run += (P[(j + 1) % n] - P[j]).magnitude; var w = to[j] - P[j]; if (w.magnitude > 0.01f && !InRing(L.ring, P[j] - w.normalized * 3.6f)) thin++; c++; }
                if (run > 10f && thin > 0.6f * c) for (int k = 0, q = i; k < c; k++, q = (q + 1) % n) front[q] = false;
            }
            any = false; foreach (var f in front) any |= f; if (!any) return;
            var R = new List<Vector2>(n + 8);
            for (int i = 0; i < n; i++) { bool was = front[(i + n - 1) % n], now = front[i]; if (was && now) R.Add(to[i]); else if (now) { R.Add(P[i]); R.Add(to[i]); } else if (was) { R.Add(to[i]); R.Add(P[i]); } else R.Add(P[i]); }
            float x0 = L.box.x, z0 = L.box.y, x1 = L.box.z, z1 = L.box.w; foreach (var p in R) { x0 = Mathf.Min(x0, p.x); z0 = Mathf.Min(z0, p.y); x1 = Mathf.Max(x1, p.x); z1 = Mathf.Max(z1, p.y); }
            G4Stats.led++; L.ring = R.ToArray(); L.box = new Vector4(x0, z0, x1, z1);
            for (int tx = Mathf.FloorToInt(x0 / TileSize); tx <= Mathf.FloorToInt(x1 / TileSize); tx++) for (int tz = Mathf.FloorToInt(z0 / TileSize); tz <= Mathf.FloorToInt(z1 / TileSize); tz++)
            {
                long key = LotTileKey(tx, tz); if (!lotsByTile.TryGetValue(key, out var l)) lotsByTile[key] = l = new List<int>(2); if (!l.Contains(li)) l.Add(li);
            }
        }

        /// <summary>One lot in half-metre cells: 0 not laid anyhow, 1 stays, 2 a scrap.</summary>
        sealed class G4Lot { public int x0, z0, w, h; public byte[] c; }
        static readonly Dictionary<int, G4Lot> g4 = new Dictionary<int, G4Lot>(); static CityMap g4For;
        const float G4C = 0.5f, G4ThinM = 2.6f, G4ScrapM2 = 60f, G4PadM2 = 60f, G4JoinM = 0.9f;

        /// <summary>Is this plan point of lot <paramref name="li"/> on a scrap that is not laid?</summary>
        static bool G4Scrap(CityMap map, int li, Vector2 q)
        {
            var r = G4Of(map, li); if (r == null) return false;
            int x = Mathf.FloorToInt(q.x / G4C) - r.x0, z = Mathf.FloorToInt(q.y / G4C) - r.z0; byte got = 0;
            // (a sliver's middle may stand in a cell whose own middle is just outside: the nearest cell of the lot answers)
            for (int k = 0; k < 9 && got == 0; k++) { int xx = x + g4Dx[k], zz = z + g4Dz[k]; if (xx >= 0 && zz >= 0 && xx < r.w && zz < r.h) got = r.c[zz * r.w + xx]; }
            return got == 2;
        }
        static readonly int[] g4Dx = { 0, 1, -1, 0, 0, 1, 1, -1, -1 }, g4Dz = { 0, 0, 0, 1, -1, 1, -1, 1, -1 };

        /// <summary>The lot's scraps (null: none). Asked of the map and the rules' trims only, so every tile that meets the lot gets the same answer.</summary>
        static G4Lot G4Of(CityMap map, int li)
        {
            if (g4For != map) { g4.Clear(); g4For = map; }
            if (g4.TryGetValue(li, out var r)) return r;
            r = null; var L = map.lots[li];
            // (the driveways are GROUND3's; the fuel stations' forecourts are drawn by hand)
            bool station = map.stationLotsFrom >= 0 && li >= map.stationLotsFrom && (map.surveyLotsFrom < 0 || li < map.surveyLotsFrom);
            long c0 = System.Diagnostics.Stopwatch.GetTimestamp(); if (L.survey != 2 && !station && !L.filler && L.ring != null && L.ring.Length >= 3) r = G4Find(map, li, L); G4Stats.ticks += System.Diagnostics.Stopwatch.GetTimestamp() - c0;
            g4[li] = r; return r;
        }

        static G4Lot G4Find(CityMap map, int li, CityMap.Lot L)
        {
            int x0 = Mathf.FloorToInt(L.box.x / G4C) - 1, z0 = Mathf.FloorToInt(L.box.y / G4C) - 1, w = Mathf.CeilToInt(L.box.z / G4C) + 2 - x0, h = Mathf.CeilToInt(L.box.w / G4C) + 2 - z0;
            if ((long)w * h > 6000000L) return null;
            var c = new byte[w * h]; G4Fill(c, x0, z0, w, h, L.ring, 1); int all = 0;
            for (int k = 0; k < L.holes.Length; k++) G4Fill(c, x0, z0, w, h, L.holes[k], 0);
            // what the streets take: their drawn pavement, and for a surveyed lot the roadside strip too (SurveyRoadStrips' own widths)
            var segs = new HashSet<int>(); map.EdgeSegsInRect(new Vector2(L.box.x, L.box.y) - Vector2.one * 24f, new Vector2(L.box.z, L.box.w) + Vector2.one * 24f, segs);
            foreach (int packed in segs)
            {
                int ei = packed >> 12, si = packed & 0xFFF; var e = map.edges[ei]; if (e.tunnel || si + 1 >= e.pts.Length) continue;
                bool ja = map.nodeEdges[e.a].Count >= 3, jb = map.nodeEdges[e.b].Count >= 3; float r0 = e.s[si], r1 = e.s[si + 1]; int n = Mathf.Max(1, Mathf.CeilToInt((r1 - r0) / 6f));
                for (int k = 0; k < n; k++)
                {
                    float s0 = Mathf.Lerp(r0, r1, (float)k / n), s1 = Mathf.Lerp(r0, r1, (float)(k + 1) / n), sm = 0.5f * (s0 + s1); if (e.ElevatedAt(sm)) continue;
                    float wP = BandPadM, wM = BandPadM;
                    if (L.survey == 1)
                    {
                        float corner = (ja && sm < StripCornerRunM) || (jb && e.length - sm < StripCornerRunM) ? StripCornerM : 0f;
                        wP = Mathf.Max(corner, Mathf.Max(StripMinM, PlannedWalkW(map, e, 1, sm) + StripPast(map, e, 1, sm))); wM = Mathf.Max(corner, Mathf.Max(StripMinM, PlannedWalkW(map, e, -1, sm) + StripPast(map, e, -1, sm))); if (SoftEdgeOn) { wP = SoftStripW(map, e, 1, sm, ja, jb); wM = SoftStripW(map, e, -1, sm, ja, jb); }
                    }
                    Vector2 p0 = e.PointAt(s0), p1 = e.PointAt(s1), l0 = LineModel.SectionLeft(e, s0), l1 = LineModel.SectionLeft(e, s1);
                    LineModel.Extents(e, s0, out float m0, out float q0); LineModel.Extents(e, s1, out float m1, out float q1);
                    G4Fill(c, x0, z0, w, h, new[] { p0 - l0 * (m0 + wM), p1 - l1 * (m1 + wM), p1 + l1 * (q1 + wP), p0 + l0 * (q0 + wP) }, 0);
                }
            }
            foreach (var v in c) all += v; if (all == 0) return null;
            // the distance to the piece's edge (3-4 chamfer), then the pieces
            var d = new int[w * h];
            for (int z = 1; z < h - 1; z++) for (int x = 1; x < w - 1; x++) { int i = z * w + x; if (c[i] != 0) d[i] = Mathf.Min(Mathf.Min(d[i - 1] + 3, d[i - w] + 3), Mathf.Min(d[i - w - 1] + 4, d[i - w + 1] + 4)); }
            for (int z = h - 2; z > 0; z--) for (int x = w - 2; x > 0; x--) { int i = z * w + x; if (c[i] != 0) d[i] = Mathf.Min(d[i], Mathf.Min(Mathf.Min(d[i + 1] + 3, d[i + w] + 3), Mathf.Min(d[i + w + 1] + 4, d[i + w - 1] + 4))); }
            var seen = new bool[w * h]; var q = new List<int>(256); bool any = false;
            for (int i0 = 0; i0 < c.Length; i0++)
            {
                if (c[i0] == 0 || seen[i0]) continue;
                q.Clear(); q.Add(i0); seen[i0] = true; int deep = 0;
                for (int k = 0; k < q.Count; k++)
                {
                    int i = q[k]; deep = Mathf.Max(deep, d[i]);
                    for (int a = 1; a < 9; a++) { int j = i + g4Dx[a] + g4Dz[a] * w; if (c[j] != 0 && !seen[j]) { seen[j] = true; q.Add(j); } }
                }
                float m2 = q.Count * G4C * G4C, thick = 2f * deep / 3f * G4C; bool thin = thick < G4ThinM;
                bool drop;
                if (L.survey == 3) drop = m2 < 2.5f && q.Count < all || m2 < G4PadM2 && !G4Meets(map, li, q, x0, z0, w, true);
                else drop = (thin || m2 < G4ScrapM2) && (q.Count < all || m2 < G4ScrapM2) && !G4Meets(map, li, q, x0, z0, w, !thin && m2 > 30f);
                if (!drop) continue;
                any = true; foreach (int i in q) c[i] = 2;
                if (L.survey == 3) { G4Stats.pads++; G4Stats.padM2 += m2; } else { G4Stats.scraps++; G4Stats.scrapM2 += m2; }
            }
            return any ? new G4Lot { x0 = x0, z0 = z0, w = w, h = h, c = c } : null;
        }

        /// <summary>Does anything lead on to the piece: a way in, another lot or driveway that is laid, (<paramref name="wall"/>) a wall, for a walk a street's walk?</summary>
        static bool G4Meets(CityMap map, int li, List<int> cells, int x0, int z0, int w, bool wall)
        {
            var L = map.lots[li]; G3Bind(map); var trims = fanFloorTrims != null && fanFloorTrims.control != null ? fanFloorTrims.control : fanFloorTrims;
            float bx0 = float.MaxValue, bz0 = float.MaxValue, bx1 = float.MinValue, bz1 = float.MinValue; var set = new HashSet<int>(cells); var rim = new List<Vector2>();
            foreach (int i in cells)
            {
                var p = new Vector2((x0 + i % w + 0.5f) * G4C, (z0 + i / w + 0.5f) * G4C); bx0 = Mathf.Min(bx0, p.x); bx1 = Mathf.Max(bx1, p.x); bz0 = Mathf.Min(bz0, p.y); bz1 = Mathf.Max(bz1, p.y);
                if (!set.Contains(i - 1) || !set.Contains(i + 1) || !set.Contains(i - w) || !set.Contains(i + w)) rim.Add(p);
            }
            // a way in
            if (L.survey == 1 && trims != null && g3MouthsOf.TryGetValue(li, out var ms)) foreach (int m in ms)
            {
                var dr = SurveyDrive(map, trims, m); if (dr == null) continue;
                foreach (var p in rim) if (p.x > dr.min.x - 1f && p.x < dr.max.x + 1f && p.y > dr.min.y - 1f && p.y < dr.max.y + 1f) return true;
            }
            // other paving
            for (int tx = Mathf.FloorToInt((bx0 - 2f) / TileSize); tx <= Mathf.FloorToInt((bx1 + 2f) / TileSize); tx++) for (int tz = Mathf.FloorToInt((bz0 - 2f) / TileSize); tz <= Mathf.FloorToInt((bz1 + 2f) / TileSize); tz++)
            {
                var l = LotsInTile(map, tx, tz); if (l == null) continue;
                foreach (int o in l)
                {
                    if (o == li) continue; var B = map.lots[o]; if (B.filler || B.box.z < bx0 - 1.5f || B.box.x > bx1 + 1.5f || B.box.w < bz0 - 1.5f || B.box.y > bz1 + 1.5f) continue;
                    if (B.survey == 2 && Ground3On && G3LooseDrive(map, trims, o)) continue;
                    foreach (var p in rim) for (int a = 1; a < 9; a++)
                    {
                        var t = p + new Vector2(g4Dx[a], g4Dz[a]) * ((a < 5 ? 1f : 0.707f) * (0.5f * G4C + G4JoinM)); if (!G4Laid(map, o, t)) continue;
                        return true;
                    }
                }
            }
            if (wall) foreach (var p in rim) if (G3Footprint(map, p, 1.2f)) return true;
            if (L.survey == 3) foreach (var p in rim)
            {
                if (!map.NearestRoadPoint(p, 30f, false, out int ei, out float s, out float d) || ei < 0) continue; var e = map.edges[ei]; if (e.ElevatedAt(s)) continue;
                LineModel.Extents(e, s, out float eM, out float eP); int side = Vector2.Dot(p - e.PointAt(s), LineModel.SectionLeft(e, s)) > 0f ? 1 : -1;
                if (d <= (side > 0 ? eP : eM) + Mathf.Max(0f, PlannedWalkW(map, e, side, s)) + (G4WalkLeadOn ? G4JoinM : G4WalkGapM)) return true;   // (not led on: one that ends a strip of lawn before the walk stays as it was)
            }
            return false;
        }

        /// <summary>Is the plan point on lot <paramref name="o"/>'s own paving, off the roadside strip?</summary>
        static bool G4Laid(CityMap map, int o, Vector2 q)
        {
            var B = map.lots[o]; if (q.x < B.box.x || q.x > B.box.z || q.y < B.box.y || q.y > B.box.w || !InRing(B.ring, q)) return false;
            foreach (var hl in B.holes) if (InRing(hl, q)) return false;
            if (B.survey != 1 || !map.NearestRoadPoint(q, 30f, false, out int ei, out float s, out float d) || ei < 0) return true;
            var e = map.edges[ei]; if (e.ElevatedAt(s)) return true; LineModel.Extents(e, s, out float eM, out float eP); int side = Vector2.Dot(q - e.PointAt(s), LineModel.SectionLeft(e, s)) > 0f ? 1 : -1;
            return d > (side > 0 ? eP : eM) + Mathf.Max(StripMinM, PlannedWalkW(map, e, side, s) + StripPast(map, e, side, s));
        }

        /// <summary>The cells whose middle is in the ring := <paramref name="v"/> (the outermost row and column stay clear).</summary>
        static void G4Fill(byte[] c, int x0, int z0, int w, int h, Vector2[] ring, byte v)
        {
            float lo = float.MaxValue, hi = float.MinValue; foreach (var p in ring) { lo = Mathf.Min(lo, p.y); hi = Mathf.Max(hi, p.y); }
            int za = Mathf.Max(1, Mathf.CeilToInt(lo / G4C - 0.5f) - z0), zb = Mathf.Min(h - 2, Mathf.FloorToInt(hi / G4C - 0.5f) - z0); var xs = g4Xs;
            for (int z = za; z <= zb; z++)
            {
                float y = (z0 + z + 0.5f) * G4C; xs.Clear();
                for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++) { var a = ring[j]; var b = ring[i]; if ((a.y > y) != (b.y > y)) xs.Add(a.x + (b.x - a.x) * (y - a.y) / (b.y - a.y)); }
                xs.Sort();
                for (int k = 0; k + 1 < xs.Count; k += 2)
                {
                    int xa = Mathf.Max(1, Mathf.CeilToInt(xs[k] / G4C - 0.5f) - x0), xb = Mathf.Min(w - 2, Mathf.FloorToInt(xs[k + 1] / G4C - 0.5f) - x0);
                    for (int x = xa; x <= xb; x++) c[z * w + x] = v;
                }
            }
        }
        static readonly List<float> g4Xs = new List<float>(32);
    }
}
