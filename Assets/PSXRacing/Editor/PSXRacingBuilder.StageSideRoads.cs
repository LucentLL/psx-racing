using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE ROADS THAT MEET A MOUNTAIN STAGE (ALIGN-1217; owner 2026-12-17: "Im also confused how they can be based on
    /// real roads, but they are loops with no roads connecting to them. I'd like this to be fixed").
    ///
    /// Art/&lt;stage&gt;/&lt;pre&gt;_side.json (tools/roads/bake_side.mjs) holds every public road, ramp, overlook loop and
    /// larger driveway of the stage's own map file that meets the route: its line, width, surface and lidar heights. Here:
    ///   * the LAND is graded to each of them (SideRoadGround, read by StageGroundHeightAt; SideRoadLatticeSamples holds
    ///     the 12 m lattice under their pavement, as PrepareStageLattice does for the race road);
    ///   * the ROADSIDE PLAN leaves their mouths open: no cut face, no guardrail, no fall warrant (SideMouthStations);
    ///   * the PAVEMENT is laid from the race road's own edge, corners flared, over its edge line and verge strip, with
    ///     shoulders down to the land, a centre line or edge lines where the real road has them, a stop line;
    ///   * STOP signs and street-name blades where public roads meet, and the large arrow (MUTCD W1-6) on the outside of
    ///     a corner where the race leaves the road that runs straight on;
    ///   * nothing is planted on them (SideRoadKeepOut, asked by StageKeepOut).
    /// Each one runs on until it is out of sight, then narrows into the ground among the trees. No barricades.
    /// Build-time switch: PSX_SIDEROADS=0 reads no file (the bare loops, as PC128).
    /// </summary>
    public static partial class PSXRacingBuilder
    {
        [Serializable]
        class SideRoadRec
        {
            public float st; public int side; public float angle; public string cls, name, @ref; public float w, w0;
            public int gravel, centre, edge, stop, oneway, through, cont, meet; public float st2; public int side2; public float lenM;
            public float[] bridges;                            // pairs of metres along it: from bank to bank
            public float[] xz, y;
            public SideMark[] marks;                           // its own paint, traced: in place of the centre, edge and lane lines
        }
        /// <summary>One traced line of paint on a side road: metres out, metres right of its middle, over and over.</summary>
        [Serializable] class SideMark { public int white, twin, dash; public float[] p; }
        [Serializable] class SideRoadFile { public int version; public string stage; public float baseM; public float[] gone; public SideRoadRec[] roads; }
        /// <summary>(sidegrade-1223) x, z of the mouths of streets the map has and the overhead photo has not (the side file's
        /// "gone"): no other pass lays anything there either.</summary>
        static float[] sideGone;

        /// <summary>One side road ready to build: its own line every SideStepM, outward from the race road.</summary>
        class SideRoad
        {
            public SideRoadRec r; public Vector3[] c, n; public float len, corner; public bool joined, solid;   // solid: it ends on a pavement (the route's, another side road's), not among the trees
            public int Count => c.Length;
            public readonly Corner[] corners = new Corner[4];      // [its start / its far end on the route][left / right of the way out]
            public bool Public => r.cls != "service" && r.cls != "track";
            public string Name => !string.IsNullOrEmpty(r.name) ? r.name : r.@ref;
        }

        /// <summary>One corner of a mouth: the circle that touches the side road's edge and the race road's.</summary>
        class Corner { public bool ok; public float s, R; public Vector3 q, foot, toMouth; }

        const float SideStepM = 2f;
        /// <summary>The middle and the right-hand normal at a fractional row, carried straight on past either end.</summary>
        static Vector3 SideC(SideRoad sr, float at) { int i = Mathf.Clamp(Mathf.FloorToInt(at), 0, sr.Count - 2); return Vector3.LerpUnclamped(sr.c[i], sr.c[i + 1], at - i); }
        static Vector3 SideN(SideRoad sr, float at) { int i = Mathf.Clamp(Mathf.FloorToInt(at), 0, sr.Count - 2); return Vector3.Lerp(sr.n[i], sr.n[i + 1], at - i).normalized; }
        /// <summary>How far inside one of its own bridges a side road is at s metres along (0: on the ground).</summary>
        static float SideOnBridge(SideRoad sr, float s)
        {
            var b = sr.r.bridges; float best = 0f;
            if (b != null) for (int k = 0; k + 1 < b.Length; k += 2) best = Mathf.Max(best, Mathf.Min(s - b[k], b[k + 1] - s));
            return best;
        }
        /// <summary>Grading beside a side road: full to SideGradeM past its edge, gone by SideGradeEndM.</summary>
        const float SideGradeM = 3f, SideGradeEndM = 15f;
        /// <summary>How far the graded land stays under the pavement, and the lattice at least.</summary>
        const float SideLandUnderM = 0.32f, SideHoldM = 0.10f;
        /// <summary>The hidden end: the last metres narrow and go under the ground.</summary>
        const float SideEndM = 14f;
        const float SideHashCell = 12f;
        static List<SideRoad> sideRoads;
        static Dictionary<long, List<(int r, int i)>> sideHash;
        /// <summary>Per side and station: a side road's pavement lies within 12 m of the tarmac's edge there (no cut face);
        /// within 3 m of it (no rail, no fall or water warrant). Between the two a rail the fall asks for stands between
        /// the roads, as it does on the real ones.</summary>
        static bool[][] sideMouth, sideGap;
        /// <summary>Where the pavement really lies across the line a rail stands on.</summary>
        static bool[][] sideCross;

        static bool SideRoadsOn => Environment.GetEnvironmentVariable("PSX_SIDEROADS") != "0";
        static long SideKey(int cx, int cz) => ((long)cx << 32) ^ (uint)cz;

        /// <summary>From StageLoadDem, after the world file: this stage's side roads (none for a stage without the file).</summary>
        static void StageSideRoadsLoad()
        {
            sideRoads = null; sideHash = null; sideMouth = null; sideGap = null; sideGone = null;
            StageMouths.Clear();
            if (!SideRoadsOn) return;
            string path = ProjectRootPath(StageArtDir + "/" + StagePrefix + "_side.json");
            if (!File.Exists(path)) return;
            var f = JsonUtility.FromJson<SideRoadFile>(File.ReadAllText(path));
            sideGone = f.gone;
            if (wide != null) f.roads = WideSideRoads(f.roads);
            if (f.roads == null || f.roads.Length == 0) return;
            var list = new List<SideRoad>();
            var hash = new Dictionary<long, List<(int, int)>>();
            foreach (var r in f.roads)
            {
                int m = r.xz.Length / 2;
                if (m < 4) continue;
                var p = new Vector3[m];
                for (int i = 0; i < m; i++) p[i] = new Vector3(r.xz[2 * i], r.y[i], r.xz[2 * i + 1]);
                var c = new List<Vector3>();
                for (int i = 0; i + 1 < m; i++)
                {
                    Vector3 a = p[Mathf.Max(0, i - 1)], b = p[i], d = p[i + 1], e = p[Mathf.Min(m - 1, i + 2)];
                    int k = Mathf.Max(1, Mathf.RoundToInt(PlanDist(b, d) / SideStepM));
                    for (int q = 0; q < k; q++)
                    {
                        float t = q / (float)k, t2 = t * t, t3 = t2 * t;
                        c.Add(0.5f * (2f * b + (d - a) * t + (2f * a - 5f * b + 4f * d - e) * t2 + (3f * b - a - 3f * d + e) * t3));
                    }
                }
                c.Add(p[m - 1]);
                var sr = new SideRoad { r = r, c = c.ToArray(), joined = r.st2 >= 0f, solid = r.st2 >= 0f || r.meet == 1 };
                sr.n = new Vector3[sr.Count];
                for (int i = 0; i < sr.Count; i++)
                {
                    Vector3 t = sr.c[Mathf.Min(sr.Count - 1, i + 1)] - sr.c[Mathf.Max(0, i - 1)]; t.y = 0f; t.Normalize();
                    sr.n[i] = new Vector3(t.z, 0f, -t.x);                                   // right of the way out
                    if (i > 0) sr.len += PlanDist(sr.c[i], sr.c[i - 1]);
                }
                // the road going on past the route's end starts square with the route's own last ring, whatever way it then
                // bends: no wedge open between the two
                if (r.cont != 0 && r.cont != 3 && stageRight != null && sr.Count > 4)
                {
                    Vector3 own = r.cont == 2 ? stageRight[stageRight.Length - 1] : -stageRight[0]; own.y = 0f; own.Normalize();
                    sr.n[0] = own; sr.n[1] = Vector3.Lerp(own, sr.n[1], 0.35f).normalized; sr.n[2] = Vector3.Lerp(own, sr.n[2], 0.75f).normalized;
                }
                bool wide = r.cls == "trunk" || r.cls == "primary" || r.cls == "secondary" || r.cls == "tertiary";
                float corner = r.cls == "track" ? 3f : r.cls == "service" ? (r.w < 4f ? 4f : 5.5f) : wide ? 9f : 7f;
                sr.corner = corner * Mathf.Clamp(r.angle / 70f, 0.35f, 1f);
                int ri = list.Count;
                list.Add(sr);
                for (int i = 0; i < sr.Count; i++)
                {
                    long k = SideKey(Mathf.FloorToInt(sr.c[i].x / SideHashCell), Mathf.FloorToInt(sr.c[i].z / SideHashCell));
                    if (!hash.TryGetValue(k, out var l)) hash[k] = l = new List<(int, int)>();
                    l.Add((ri, i));
                }
            }
            sideRoads = list; sideHash = hash;

            // the stations each mouth needs open: every one whose roadside (12 m out) the pavement and its corners cross
            int n = stageWp.Count, open = 0, named = 0; float half = RoadWidth * 0.5f, km = 0f;
            sideMouth = new[] { new bool[n], new bool[n] }; sideGap = new[] { new bool[n], new bool[n] };
            sideCross = new[] { new bool[n], new bool[n] };
            foreach (var sr in sideRoads)
            {
                km += sr.len / 1000f;
                if (!string.IsNullOrEmpty(sr.Name)) named++;
                if (sr.r.cont == 3) WideDriveOpens(sr, sideMouth, sideGap);      if (sr.r.cont != 0) continue;      // the road going on past the route's end takes no roadside; a laid stretch's drive does, beside the plain lap (PSXRacingBuilder.WideRoad.cs)
                for (int i = SideRow0(sr); i <= SideRow1(sr); i++)
                {
                    float hl = SideHalfAt(sr, i, -1f) + 1.6f, hr = SideHalfAt(sr, i, 1f) + 1.6f;
                    for (float u = 0f; u <= 1.01f; u += 0.125f)
                    {
                        Vector3 p = SideC(sr, i) + SideN(sr, i) * Mathf.Lerp(-hl, hr, u);
                        if (!StageCorridor(p.x, p.z, half + 12f, out RoadFoot ft) || ft.d < half - 0.5f) continue;
                        // a skewed mouth's first rows reach right across the race road: the far side is not its mouth
                        if (SideFarSide(sr, ft)) continue;
                        int s = SideIx(ft.side);
                        sideMouth[s][ft.s0] = true; sideMouth[s][ft.s1] = true;
                        if (ft.d < half + 3f) { sideGap[s][ft.s0] = true; sideGap[s][ft.s1] = true; }
                        if (ft.d < half + 1.8f + 1.6f * 0.5f) { sideCross[s][ft.s0] = true; sideCross[s][ft.s1] = true; }
                    }
                }
            }
            WideMouths(sideMouth, sideGap);
            for (int s = 0; s < 2; s++)
                for (int i = 0; i < n; i++)      // one station between two open ones is no roadside of its own
                {
                    if (!sideMouth[s][i] && sideMouth[s][WrapIdx(i - 1, n)] && sideMouth[s][WrapIdx(i + 1, n)]) sideMouth[s][i] = true;
                    if (!sideGap[s][i] && sideGap[s][WrapIdx(i - 1, n)] && sideGap[s][WrapIdx(i + 1, n)]) sideGap[s][i] = true;
                    if (sideGap[s][i]) open++;
                }
            // the same openings for the rail run rule and the fences (PSXRacingBuilder.RailRuns: StageMouths)
            for (int s = 0; s < 2; s++)
                for (int i = 0; i < n; i++)
                {
                    if (!sideGap[s][i]) continue;
                    int a = i; while (i + 1 < n && sideGap[s][i + 1]) i++;
                    StageMouths.Add(((a + i) * 0.5f * Spacing, s == 0 ? -1f : 1f, (i - a) * Spacing));
                }
            Log($"Stage side roads: {sideRoads.Count} roads meet the route ({named} named, {km:0.0} km), {open} station-sides of roadside left open for their mouths (PSX_SIDEROADS).");
        }

        /// <summary>How old a venue's blacktop is comes out of a hash of its first waypoint (CityMeshes.IsFresh), so a line
        /// laid a hand's breadth over would have repaved the mountain. The stages laid again (align.mjs) keep the first
        /// waypoint they were aged by.</summary>
        static readonly Dictionary<string, Vector2> StageAgeSeeds = new Dictionary<string, Vector2>
        {
            { "BlowingRock", new Vector2(1276.75f, 372.07f) }, { "LittleSwitzerland", new Vector2(1894.49f, 251.53f) },
            { "SwissNC226A", new Vector2(-238.75f, 2009.98f) }, { "GillespieGap", new Vector2(265.95f, -3022.23f) },
            { "MtMitchell", new Vector2(-343.66f, -3020.67f) }, { "BeechGap", new Vector2(114.16f, 3500.68f) },
            { "ChimneyRock", new Vector2(-378.36f, 730.27f) }, { "BlueRidge", new Vector2(2472.6f, 884.29f) },
            { "LakeLure", new Vector2(2999.06f, -1861.52f) },
        };
        static bool StageFresh(List<Vector3> pts) =>
            CityMeshes.IsFresh(track != null && StageAgeSeeds.TryGetValue(track.id, out Vector2 seed) ? seed : new Vector2(pts[0].x, pts[0].z));

        static float PlanDist(Vector3 a, Vector3 b) => Mathf.Sqrt((a.x - b.x) * (a.x - b.x) + (a.z - b.z) * (a.z - b.z));

        /// <summary>Half the pavement at row i, its corners at the race road included.</summary>
        static float SideHalf(SideRoad sr, int i) => Mathf.Max(SideHalfAt(sr, i, -1f), SideHalfAt(sr, i, 1f));

        /// <summary>The pavement's reach to one side (sg -1 left, +1 right of the way out) at a fractional row: half the
        /// road, and at its mouth the corner - a fillet of the corner's radius between this edge and the race road's own
        /// edge, found point by point, so a skewed mouth on a bend closes on the race road at both corners.</summary>
        static float SideHalfAt(SideRoad sr, float at, float sg)
        {
            float half = RoadWidth * 0.5f, hw = sr.r.w * 0.5f;
            if (sr.r.cont == 3) return Mathf.Lerp(sr.r.w0 * 0.5f, hw, Mathf.SmoothStep(0f, 1f, at * SideStepM / 16f));   // from an arm of the wide stretch
            if (sr.r.cont != 0) return Mathf.Lerp(half, hw, at * SideStepM / 20f);
            float along = at * SideStepM; int end = sr.joined && along > sr.len * 0.5f ? 1 : 0, want = end == 0 ? sr.r.side : sr.r.side2;
            var k = SideCorner(sr, end, sg); float R = k.R;
            if (!k.ok || (end == 0 ? along : sr.len - along) >= k.s) return hw;
            Vector3 c = SideC(sr, at), n = SideN(sr, at) * sg;
            // out along the row as long as it is pavement: on the race road, or between the two roads' edges and the circle
            int In(float l)                                       // 0 no, 1 beside the race road, 2 on it or past it
            {
                Vector3 p = c + n * (hw + l);
                if (!StageCorridor(p.x, p.z, half + R * 2f + 4f, out RoadFoot g)) return 0;
                if (g.side != want || g.d <= half) return 2;
                float dx = p.x - k.q.x, dz = p.z - k.q.z;
                return dx * dx + dz * dz < R * R || (p.x - k.foot.x) * k.toMouth.x + (p.z - k.foot.z) * k.toMouth.z < 0f ? 0 : 1;
            }
            int was = In(0f); if (was == 0) return hw;
            bool beside = was == 1; float reach = 0f;
            for (float l = 0.25f; l < half * 2f + R * 3f; l += 0.25f)
            {
                int now = In(l);
                if (now == 0) { if (!beside) break; for (float d = 0.125f; d > 0.006f; d *= 0.5f) if (In(reach + d) != 0) reach += d; break; }
                reach = l;
                if (now == 1) beside = true; else if (beside) { reach = l + 0.7f; break; }          // back onto the race road, over its edge line
            }
            return hw + (beside ? reach : 0.5f);
        }

        /// <summary>The corner's circle: its middle stands the corner's radius outside the race road's edge and outside the
        /// side road's. None where the two run side by side for too long to have one.</summary>
        static Corner SideCorner(SideRoad sr, int end, float sg)
        {
            int key = end * 2 + (sg < 0f ? 0 : 1);
            if (sr.corners[key] != null) return sr.corners[key];
            var k = sr.corners[key] = new Corner();
            float half = RoadWidth * 0.5f, hw = sr.r.w * 0.5f, R = sr.corner; int want = end == 0 ? sr.r.side : sr.r.side2, st = Mathf.RoundToInt((end == 0 ? sr.r.st : sr.r.st2) / Spacing);
            float Out(float s, out RoadFoot g, out Vector3 q)     // metres q stands outside the race road's edge (below 0: on it, past it)
            {
                float at = end == 0 ? s / SideStepM : sr.Count - 1 - s / SideStepM;
                q = SideC(sr, at) + SideN(sr, at) * (sg * (hw + R));
                if (!StageCorridor(q.x, q.z, half + R * 2f + 12f, out g) || StationSep(g.s0, st, stageWp.Count) > 12) return -1f;
                return g.side == want ? g.d - half : -g.d;
            }
            bool sized = false;
            while (true)
            {
                k.ok = false; k.R = R;
                float far = Mathf.Min(sr.len * (sr.joined ? 0.5f : 0.8f), (half + hw + R * 2f) / Mathf.Sin(Mathf.Max(14f, sr.r.angle) * Mathf.Deg2Rad) + R * 2f), last = -(half + hw + R * 2f);
                for (float s = last; s <= far; s += 0.5f)
                {
                    if (Out(s, out _, out _) < R) { last = s; continue; }
                    float lo = last, hi = s;
                    for (int it = 0; it < 6; it++) { float m = (lo + hi) * 0.5f; if (Out(m, out _, out _) < R) lo = m; else hi = m; }
                    Out(hi, out RoadFoot g, out k.q);
                    Vector3 w0 = stageWp[g.s0], w1 = stageWp[g.s1], mid = Vector3.Lerp(w0, w1, g.t), t = w1 - w0; t.y = 0f; t.Normalize();
                    Vector3 o = k.q - mid; o.y = 0f; o.Normalize();
                    k.foot = mid + o * half; k.s = hi;
                    Vector3 m0 = sr.c[end == 0 ? 0 : sr.Count - 1];
                    k.toMouth = Vector3.Dot(m0 - k.foot, t) >= 0f ? t : -t; k.ok = true;
                    break;
                }
                // the radius by the corner's own angle, once it is known: a sharp one (two roads side by side, one climbing) is
                // a small nose, not a sheet of blacktop laid up the slope between them
                if (sized || !k.ok) break;
                sized = true;
                Vector3 nn = SideN(sr, end == 0 ? k.s / SideStepM : sr.Count - 1 - k.s / SideStepM), dir = new Vector3(-nn.z, 0f, nn.x) * (end == 0 ? 1f : -1f);
                float R90 = sr.corner / Mathf.Clamp(sr.r.angle / 70f, 0.35f, 1f);
                R = Mathf.Max(0.8f, R90 * Mathf.Clamp(Mathf.Pow(Vector3.Angle(-k.toMouth, dir) / 80f, 1.5f), 0.1f, 1.15f));
            }
            return k;
        }

        /// <summary>How many metres before its own first point (end 0) or past its last (1) the mouth's corners reach back
        /// along the race road: the sharp side of a skewed mouth.</summary>
        static float SideBack(SideRoad sr, int end)
        {
            if (sr.r.cont != 0 || (end == 1 && !sr.joined)) return 0f;
            Vector3 m = sr.c[end == 0 ? 0 : sr.Count - 1], nn = SideN(sr, end == 0 ? 0f : sr.Count - 1f), dir = new Vector3(-nn.z, 0f, nn.x) * (end == 0 ? 1f : -1f);
            float back = 0f;
            foreach (float sg in new[] { -1f, 1f }) { var k = SideCorner(sr, end, sg); if (k.ok) back = Mathf.Max(back, -((k.foot.x - m.x) * dir.x + (k.foot.z - m.z) * dir.z)); }
            return Mathf.Min(back, 24f);
        }
        /// <summary>Is this the race road's far side, across from the mouth whose rows reach over it?</summary>
        static bool SideFarSide(SideRoad sr, in RoadFoot f)
        {
            int n = stageWp.Count;
            if (StationSep(f.s0, Mathf.RoundToInt(sr.r.st / Spacing), n) < 14) return f.side != sr.r.side;
            return sr.joined && StationSep(f.s0, Mathf.RoundToInt(sr.r.st2 / Spacing), n) < 14 && f.side != sr.r.side2;
        }
        static int SideRow0(SideRoad sr) => -Mathf.CeilToInt(SideBack(sr, 0) / SideStepM);
        static int SideRow1(SideRoad sr) => sr.Count - 1 + Mathf.CeilToInt(SideBack(sr, 1) / SideStepM);

        /// <summary>The nearest side road to a point, within reach of its middle: its row position, lateral (+ right of the
        /// way out) and height.</summary>
        static bool SideNear(float x, float z, float reach, out SideRoad sr, out float at, out float lat, out float y)
        {
            sr = null; at = lat = y = 0f;
            if (sideHash == null) return false;
            int cells = Mathf.CeilToInt(reach / SideHashCell), cx = Mathf.FloorToInt(x / SideHashCell), cz = Mathf.FloorToInt(z / SideHashCell);
            float best = reach * reach; int br = -1, bi = -1;
            for (int oz = -cells; oz <= cells; oz++)
                for (int ox = -cells; ox <= cells; ox++)
                {
                    if (!sideHash.TryGetValue(SideKey(cx + ox, cz + oz), out var l)) continue;
                    foreach (var (r, i) in l)
                    {
                        var p = sideRoads[r].c[i];
                        float d2 = (p.x - x) * (p.x - x) + (p.z - z) * (p.z - z);
                        if (d2 < best) { best = d2; br = r; bi = i; }
                    }
                }
            if (br < 0) return false;
            sr = sideRoads[br];
            float bd = float.MaxValue;
            for (int i = Mathf.Max(0, bi - 1); i < Mathf.Min(sr.Count - 1, bi + 1); i++)
            {
                Vector3 a = sr.c[i], b = sr.c[i + 1];
                float ex = b.x - a.x, ez = b.z - a.z, L2 = Mathf.Max(1e-6f, ex * ex + ez * ez);
                float t = Mathf.Clamp01(((x - a.x) * ex + (z - a.z) * ez) / L2), qx = x - a.x - ex * t, qz = z - a.z - ez * t, d2 = qx * qx + qz * qz;
                if (d2 >= bd) continue;
                bd = d2; at = i + t; y = Mathf.Lerp(a.y, b.y, t);
                lat = (qx * ez - qz * ex) >= 0f ? Mathf.Sqrt(d2) : -Mathf.Sqrt(d2);
            }
            return bd < float.MaxValue;
        }

        /// <summary>From StageGroundHeightAt: the land beside a side road is graded to it (both ways: its cut and its
        /// fill), outside the race road's own shoulder and not over its hidden end.</summary>
        static float SideRoadGround(float x, float z, float g)
        {
            if (sideHash == null || !SideNear(x, z, SideGradeEndM + 8f, out SideRoad sr, out float at, out float lat, out float y)) return g;
            float e = Mathf.Abs(lat) - sr.r.w * 0.5f;
            float w = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(SideGradeM, SideGradeEndM, e));
            if (w <= 0f) return g;
            if (!sr.solid) w *= 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(sr.len - SideEndM - 8f, sr.len - 4f, at * SideStepM));
            w *= 1f - Mathf.SmoothStep(0f, 1f, SideOnBridge(sr, at * SideStepM) / 4f);      // the river bed stays the river's
            if (sr.r.cont == 0 && StageCorridor(x, z, CorridorR + 8f, out RoadFoot f))
            {
                if (BridgeAt(f.station) > 0.01f || (hasTunnels && InTunnelZone(x, z))) return g;
                w *= Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2.5f, 10f, f.d - RoadWidth * 0.5f));
            }
            return Mathf.Lerp(g, y + RoadLift - SideLandUnderM, w);
        }

        /// <summary>From BankTopRing: a rock top behind a race road's cut comes down to a side road that passes through it
        /// (the tops followed the hill as it was, and the pavement was then held over them, 4 to 6 m up in one step at the
        /// mouth: NC 226A 7,643 and 7,887 m).</summary>
        static float SideRoadCap(float x, float z, float y) => sideHash == null ? y : Mathf.Min(y, SideRoadGround(x, z, y));

        /// <summary>The built surface of a side road at a point (row position at, lateral lat): the race road's own surface
        /// where it lies over its edge, carried on past the edge, then the side road's own grade (which
        /// bake_side.mjs starts at that edge, so the ease here is only across a skewed row).</summary>
        static float SideSurfaceY(SideRoad sr, Vector3 p, float at, float lat)
        {
            int i = Mathf.Clamp(Mathf.FloorToInt(at), 0, sr.Count - 2);
            float t = Mathf.Clamp01(at - i);
            float own = Mathf.Lerp(sr.c[i].y, sr.c[i + 1].y, t) + RoadLift + 0.012f - 0.015f * Mathf.Min(Mathf.Abs(lat), sr.r.w * 0.5f);
            if (sr.r.cont == 3) return WideMouthY(sr, p, at * SideStepM, lat, own);
            float half = RoadWidth * 0.5f;
            if (sr.r.cont != 0)
            {
                // the route's own last cross-section, carried on and eased onto the road's own over 16 m
                int end = sr.r.cont == 2 ? stageWp.Count - 1 : 0;
                float on = stageWp[end].y + RoadLift + 0.004f + BankAcross(end, sr.r.cont == 2 ? lat : -lat) + (sr.c[i].y + (sr.c[i + 1].y - sr.c[i].y) * t - sr.c[0].y);
                return Mathf.Lerp(on, own, Mathf.SmoothStep(0f, 1f, at * SideStepM / 16f));
            }
            if (!StageCorridor(p.x, p.z, half + 12f, out RoadFoot f)) return own;
            float dm = f.d - half, road = f.roadY + RoadLift + 0.012f;      // the foot's height carries the crown and bank already (Refine), its edge's past the edge
            if (dm <= 0f) return road;
            float edge = BankEdgeAt(f.s0, f.s1, f.t, f.side), slope = Mathf.Clamp(edge / half, -0.05f, 0.05f);
            // a corner reaches metres along the race road, whose own grade is not the side road's: out there it stays on
            // the race road's surface carried on, and only the side road's own width takes the side road's height
            float w = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.95f, 4.5f, dm)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 3f, Mathf.Abs(lat) - sr.r.w * 0.5f)));
            return Mathf.Lerp(road + slope * Mathf.Clamp(dm - 0.95f, 0f, 3f), own, w);      // the race road's paved strip runs level for its first 0.95 m
        }

        /// <summary>From ForEachStageLatticeSample: the near lattice stays under every side road's pavement and shoulder.</summary>
        static void SideRoadLatticeSamples(Action<float, float, float> visit)
        {
            if (sideRoads == null) return;
            float half = RoadWidth * 0.5f;
            foreach (var sr in sideRoads)
            {
                int last = sr.solid ? sr.Count - 1 : sr.Count - 1 - Mathf.RoundToInt(SideEndM * 0.6f / SideStepM);
                for (int i = SideRow0(sr); i <= (sr.joined ? SideRow1(sr) : last); i++)
                {
                    if (SideOnBridge(sr, i * SideStepM) > 0.5f) continue;
                    float hl = SideHalfAt(sr, i, -1f) + 0.8f, hr = SideHalfAt(sr, i, 1f) + 0.8f;
                    int k = Mathf.CeilToInt((hl + hr) / 1.2f);
                    for (int q = 0; q <= k; q++)
                    {
                        float lat = Mathf.Lerp(-hl, hr, q / (float)k);
                        Vector3 p = SideC(sr, i) + SideN(sr, i) * lat;
                        if (sr.r.cont == 0 && StageCorridor(p.x, p.z, half + 12f, out RoadFoot f) && (f.d < half || SideFarSide(sr, f))) continue;
                        visit(p.x, p.z, SideSurfaceY(sr, p, i, lat) - SideHoldM);
                    }
                }
            }
        }

        /// <summary>Is this station's side a side road's mouth (no rail, no fall warrant there)?</summary>
        internal static bool SideMouthAt(int s, int i) => sideGap != null && i >= 0 && i < sideGap[s].Length && sideGap[s][i];

        /// <summary>Does the road itself go on past this end of the route (no end pad there)?</summary>
        static bool SideRoadGoesOn(int end)
        {
            if (end == 0 && wide != null && wideI0 < 0) return true;     // laid from before the lap's start: the road behind it is an arm of that
            if (end == 1 && wide != null && wide.pastEnd == 1) return true;     // and past its end (Gillespie Gap: the lap ends in a junction)
            if (sideRoads != null) foreach (var sr in sideRoads) if (sr.r.cont == end + 1) return true;
            return false;
        }

        /// <summary>From PlanStageRoadside: what the terrain asked for at a mouth is taken back.</summary>
        static void SideMouthStations(bool[][] cut, bool[][] critical, bool[][] water)
        {
            if (sideMouth == null)
            {
                // mouths named by another filler of StageMouths: the cut opens there too
                if (StageMouths.Count > 0)
                    for (int s = 0; s < 2; s++)
                        for (int i = 0; i < cut[s].Length; i++) if (cut[s][i] && InMouth(i, s == 0 ? -1f : 1f)) cut[s][i] = false;
                return;
            }
            for (int s = 0; s < 2; s++)
                for (int i = 0; i < sideMouth[s].Length; i++)
                {
                    if (sideMouth[s][i] || InMouth(i, s == 0 ? -1f : 1f)) cut[s][i] = false;
                    if (sideGap[s][i]) { critical[s][i] = false; water[s][i] = false; }
                }
        }

        /// <summary>From the plan's laying: no rail across a mouth, whatever asked for it (a deck keeps its
        /// parapet, its approach rail and a tunnel mouth's: no side road joins within 20 m of either).</summary>
        static void SideMouthRails(int s, bool[] want, byte[] reason)
        {
            if (sideGap == null) return;
            for (int i = 0; i < want.Length; i++)
                if (want[i] && sideGap[s][i] && reason[i] != 1 && reason[i] != 4 && reason[i] != 5) { want[i] = false; reason[i] = 0; }
            // an approach rail that now ends at a mouth still needs its flared end past the bridge's last station
            int n = want.Length;
            for (int i = 0; i < n; i++)
            {
                if (reason[i] != 4) continue;
                for (int dir = -1; dir <= 1; dir += 2)
                    for (int o = 1; o <= RoadsideRules.EndFlareStations; o++)
                    {
                        int j = i + dir * o;
                        if (!Loop && (j < 0 || j >= n)) break;
                        j = WrapIdx(j, n);
                        if (want[j]) continue;
                        if (!sideGap[s][j] || sideCross[s][j] || (hasTunnels && tunnelIn[j])) break;
                        want[j] = true; reason[j] = 9;
                    }
            }
            for (int i = 0; i < n; i++) if (reason[i] == 9) reason[i] = 4;
        }

        /// <summary>Asked by StageKeepOut: nothing grows on a side road, its shoulders, or in the corners a driver looks
        /// across at its mouth.</summary>
        static bool SideRoadKeepOut(float x, float z)
        {
            if (sideHash == null || !SideNear(x, z, 26f, out SideRoad sr, out float at, out float lat, out _)) return false;
            float s = at * SideStepM;
            // the pavement of its corners, out along the race road
            if (sr.r.cont == 0 && Mathf.Abs(lat) < 26f && (s < 26f || sr.joined && sr.len - s < 26f))
            {
                int end = s < 26f ? 0 : 1; Vector3 m = sr.c[end == 0 ? 0 : sr.Count - 1], p = new Vector3(x, 0f, z);
                var k = SideCorner(sr, end, lat >= 0f ? 1f : -1f);
                if (k.ok && (x - k.foot.x) * k.toMouth.x + (z - k.foot.z) * k.toMouth.z > -0.6f && PlanDist(p, k.q) > k.R - 0.7f
                    && PlanDist(p, k.q) < k.R * 2.2f + 2f && PlanDist(p, m) < PlanDist(k.foot, m) + 0.6f && StageCorridor(x, z, RoadWidth * 0.5f + k.R, out _)) return true;
            }
            if (Mathf.Abs(lat) > 14f) return false;
            if (!sr.solid && s > sr.len - SideEndM * 0.55f) return false;
            float mouth = sr.joined ? Mathf.Min(s, sr.len - s) : s;
            return Mathf.Abs(lat) < sr.r.w * 0.5f + (mouth < RoadWidth * 0.5f + 14f ? 5f : 2.6f);
        }

        // ------------------------------------------------------------------ build
        class SideBuf
        {
            public readonly List<Vector3> v = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<int> t = new List<int>();
            /// <summary>What each vertex says of its road (PSX/Lit's uv2: SideAge), where the road has something to say.</summary>
            public List<Vector4> say;
            public int Add(Vector3 p, float u, float w) { v.Add(p); uv.Add(new Vector2(u, w)); return v.Count - 1; }
            Dictionary<Vector3, int> at;
            /// <summary>The vertex at this point, shared (a slope's light runs on over its quads).</summary>
            public int Share(Vector3 p, float u, float w)
            {
                at = at ?? new Dictionary<Vector3, int>();
                if (!at.TryGetValue(p, out int i)) at[p] = i = Add(p, u, w);
                return i;
            }
            /// <summary>a-b on one row, c-d on the next (b and d to the right): wound up.</summary>
            public void Quad(int a, int b, int c, int d) { t.Add(a); t.Add(c); t.Add(b); t.Add(b); t.Add(c); t.Add(d); }
        }

        /// <summary>After the ground and the race road, before the forest.</summary>
        static void BuildStageSideRoads(List<Vector3> pts, Transform parent)
        {
            if (sideRoads == null) return;
            Physics.SyncTransforms();
            var root = new GameObject("SideRoads");
            root.transform.SetParent(parent, false);
            bool fresh = pts.Count > 0 && StageFresh(pts);
            // the race road's own blacktop and paint: its grain without the lines, its yellow and its white
            string road = LurePaleRoad(EnsureTrackRoadTex(RoadWidth, false, fresh ? CityMeshes.Surface.AsphaltNew : CityMeshes.Surface.AsphaltOld, true));
            var asphalt = MakeMat(MeshPrefix + "SideAsphalt", SidePlainTex(road, out sideYellowU, out sideWhiteU), affine: 0f, wet: WetAsphalt);
            var gravel = MakeMat(MeshPrefix + "SideGravel", StageGravelTexPath, affine: 0f);
            var edge = MakeMat(MeshPrefix + "RoadEdge", theme.ground, affine: 0f, tint: theme.groundTint ?? Color.white);
            NMGroundRetexture(edge, verge: true);
            var paint = MakeMat(MeshPrefix + "SidePaint", road, affine: 0f, wet: WetAsphalt);
            // the hillside's own floor and the cuts' own rock, as the ground and the banks made them (loaded, not made again)
            sideFloor = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/" + MeshPrefix + "Ground.mat"); if (sideFloor == null) sideFloor = edge;
            sideRock = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/" + MeshPrefix + "Bank.mat"); if (sideRock == null) sideRock = edge;
            WideLandLater(sideFloor, sideRock);
            sideConcrete = MakeMat("StageSideConcrete", Root + "/Art/Buildings/Textures/ConcreteBare.png", affine: 0f, tint: new Color(0.80f, 0.79f, 0.76f));
            sideRockM = 0f; sideBridges = 0; sideFeather = 0; sideRunOuts = 0; sideAges.Clear();
            GroundUvOrigin(pts, out float uox, out float uoz);
            float tile = Mathf.Max(theme.groundTile, 0.01f);
            TrackLaneLadder(RoadWidth, false, out _, out float shoulderM, out _);
            int tris = 0, bars = 0; float deepest = 0f; string deepAt = "";
            SideRoadsOverRoadside();
            // the drives of a mountain's wide stretch are pale dirt on the photo
            var wideDirt = wide != null && wide.wild != 0 ? MakeMat("WideDirt", WideLooseDir + "WideDirt.png", affine: 0f) : null;
            for (int r = 0; r < sideRoads.Count; r++)
                SideRoadBuild(r, root.transform, shoulderM, asphalt, wideDirt != null && sideRoads[r].r.cont == 3 ? wideDirt : gravel, edge, paint, uox, uoz, tile, ref tris, ref bars, ref deepest, ref deepAt);
            Log(SideRoadsBuried()); Log(SideRoadsGrade());
            int signs = BuildSideSigns(pts, root.transform, RoadWidth * 0.5f);
            // the minimap's thin lines (HudMinimap.DrawRace): each road's own middle, a point every 16 m or so
            var tp = parent.GetComponentInParent<TrackPath>();
            if (tp != null)
            {
                var mp = new List<Vector2>(); var mr = new List<int>();
                foreach (var sr in sideRoads)
                {
                    int c0 = mp.Count;
                    for (int i = 0; i < sr.Count; i++) if (i == sr.Count - 1 || i % 8 == 0 && i < sr.Count - 4) mp.Add(new Vector2(sr.c[i].x, sr.c[i].z));
                    mr.Add(mp.Count - c0);
                }
                WideMinimap(mp, mr);
                tp.sideRoadPts = mp.ToArray(); tp.sideRoadRuns = mr.ToArray();
                EditorUtility.SetDirty(tp);
            }
            Log($"Stage side roads built: {sideRoads.Count} roads, {tris} triangles, {bars} stop lines, {signs} signs" +
                (deepest > 0.05f ? $"; the highest side slope stands {deepest:0.0} m ({deepAt})" : "") +
                $"; {sideFeather} edge points feathered onto the race road's roadside, {sideRunOuts} open ends of a slope run out into the verge, {sideRockM:0} m of slope too steep for soil as rock, {sideBridges} bridges.");
            // (asphalt2-1222) station, then L = resurfaced with the race road, or the metres along it to the joint(s) its corners end at
            Log($"Side road ages: {sideAges.Count} paved, {sideAges.FindAll(a => a.EndsWith("L")).Count} with the race road's own pavement: {string.Join(", ", sideAges)}.");
        }

        /// <summary>
        /// A road that drops away beside the race road (NC 226A, Wrenlock Drive) ran UNDER the race road's own shoulder and
        /// foreslope, which were built first: its pavement showed in pieces through the soil. Every row is held a hand over
        /// what already lies there, the grades either side of that no steeper than 20 % (15 % in the first 40 m from the
        /// race road, as bake_side.mjs lays it); where the foreslope has run out it comes down to its own height again.
        /// </summary>
        static void SideRoadsOverRoadside()
        {
            float half = RoadWidth * 0.5f; int raised = 0; float most = 0f; string at = "";
            foreach (var sr in sideRoads)
            {
                if (sr.r.cont != 0) continue;
                int n = sr.Count; var y = new float[n]; var need = new float[n]; var free = new bool[n]; bool any = false; int e0 = SideEdgeRow(sr, 0), e1 = sr.joined ? SideEdgeRow(sr, 1) : -1;
                for (int i = 0; i < n; i++)
                {
                    y[i] = need[i] = sr.c[i].y;
                    float dm = StageCorridor(sr.c[i].x, sr.c[i].z, half + 30f, out RoadFoot f) ? f.d - half : 30f;
                    free[i] = dm > 1.2f && SideOnBridge(sr, i * SideStepM) <= 0f && (sr.solid || i * SideStepM < sr.len - SideEndM);
                    if (!free[i] || dm > 26f) continue;
                    float hw = sr.r.w * 0.5f + 0.2f;
                    for (float u = -1f; u <= 1.01f; u += 0.25f)
                    {
                        Vector3 p = sr.c[i] + sr.n[i] * (u * hw); float over = float.NegativeInfinity;
                        foreach (var h in Physics.RaycastAll(new Vector3(p.x, y[i] + 4.5f, p.z), Vector3.down, 8f, ~0, QueryTriggerInteraction.Ignore))
                        {
                            string nm = h.collider.name;                 // soil only: a rail or a rock is no reason to climb
                            if (nm.StartsWith("RoadEdge") || nm.StartsWith("Ground") || nm.StartsWith("Fill") || nm.StartsWith("BankTop")) over = Mathf.Max(over, h.point.y);
                        }
                        need[i] = Mathf.Max(need[i], over - RoadLift + 0.05f + 0.015f * Mathf.Abs(u) * hw);
                    }
                    if (need[i] > y[i] + 0.01f) any = true;
                }
                if (!any) continue;
                // the lowest profile over all of it with no grade over that
                var v = (float[])need.Clone();
                float Step(int i) => PlanDist(sr.c[i], sr.c[i - 1]) * (i < e0 + SideNearM / SideStepM + 6 || e1 >= 0 && i > e1 - SideNearM / SideStepM - 6 ? SideNearG - 0.008f : 0.20f);
                var held = new float[n]; for (int i = 0; i < n; i++) held[i] = need[i] > y[i] + 0.01f ? need[i] : float.NegativeInfinity;
                for (int i = 1; i < n; i++) held[i] = Mathf.Max(held[i], held[i - 1] - Step(i));
                for (int i = n - 2; i >= 0; i--) held[i] = Mathf.Max(held[i], held[i + 1] - Step(i + 1));
                for (int i = 0; i < n; i++) v[i] = free[i] ? Mathf.Max(need[i], held[i]) : y[i];
                for (int pass = 0; pass < 6; pass++)
                    for (int i = 1; i + 1 < n; i++) if (free[i]) v[i] = Mathf.Max(need[i], (v[i - 1] + 2f * v[i] + v[i + 1]) * 0.25f);
                float up = 0f; for (int i = 0; i < n; i++) { up = Mathf.Max(up, v[i] - y[i]); sr.c[i].y = v[i]; }
                if (up > 0.03f) { raised++; if (up > most) { most = up; at = $"{sr.r.st:0} m {(string.IsNullOrEmpty(sr.Name) ? sr.r.cls : sr.Name)}"; } }
            }
            Log($"Stage side roads over the race road's roadside: {raised} held over its shoulder and foreslope, at most {most:0.0} m up ({at}).");
        }

        /// <summary>No side road steeper than this in its first metres from the race road's edge.</summary>
        const float SideNearM = 40f, SideNearG = 0.15f;
        /// <summary>The first (end 0) or last (end 1) row past the race road's edge.</summary>
        static int SideEdgeRow(SideRoad sr, int end)
        {
            int n = sr.Count, i = end == 0 ? 0 : n - 1, d = end == 0 ? 1 : -1;
            while (i + d >= 0 && i + d < n && StageCorridor(sr.c[i].x, sr.c[i].z, RoadWidth * 0.5f, out _)) i += d;
            return i;
        }

        /// <summary>After the build: how steep the laid pavement is beside the race road (over 4 m, its middle), and every
        /// road over SideNearG there. A gate: more than half a percent over it is a FAIL.</summary>
        static string SideRoadsGrade()
        {
            int asked = 0, over = 0; var worst = new List<(float g, string at)>(); var bad = new List<string>();
            foreach (var sr in sideRoads)
            {
                if (sr.r.cont != 0) continue;
                for (int end = 0; end < (sr.joined ? 2 : 1); end++)
                {
                    int d = end == 0 ? 1 : -1, i0 = SideEdgeRow(sr, end); float g = 0f, at = 0f; asked++;
                    float Y(int i) => SideSurfaceY(sr, sr.c[i], i, 0f);
                    for (int k = 0; k + 2 <= SideNearM / SideStepM; k++)
                    {
                        int a = i0 + d * k, b = a + 2 * d; if (b < 0 || b >= sr.Count || a < 0 || a >= sr.Count) break;
                        if (!sr.solid && b * SideStepM > sr.len - SideEndM || SideOnBridge(sr, a * SideStepM) > 0f) break;
                        float q = Mathf.Abs(Y(b) - Y(a)) / Mathf.Max(0.5f, PlanDist(sr.c[a], sr.c[b])); if (q > g) { g = q; at = k * SideStepM; }
                    }
                    string name = $"{(end == 0 ? sr.r.st : sr.r.st2):0} m {(string.IsNullOrEmpty(sr.Name) ? sr.r.cls : sr.Name)} {g * 100f:0.0} % at {at:0} m";
                    worst.Add((g, name)); if (g > SideNearG) over++; if (g > SideNearG + 0.005f) bad.Add(name);
                }
            }
            worst.Sort((a, b) => b.g.CompareTo(a.g));
            return (bad.Count > 0 ? "SIDE ROAD GRADE FAIL: " : "Stage side roads' grade: ") + $"{over} of {asked} mouths steeper than {SideNearG * 100f:0} % within {SideNearM:0} m of the race road; steepest: " +
                string.Join("; ", worst.GetRange(0, Mathf.Min(bad.Count > 3 ? Mathf.Min(bad.Count, 12) : 3, worst.Count)).ConvertAll(w => w.at)) + ".";
        }

        /// <summary>After the build: how much side-road pavement something lies over (a ray down on every second row's middle
        /// and both wheel tracks).</summary>
        static string SideRoadsBuried()
        {
            Physics.SyncTransforms();
            int asked = 0, under = 0; float worst = 0f; string where = "", what = "";
            foreach (var sr in sideRoads)
                for (int i = 0; i < sr.Count; i += 2)
                {
                    float s = i * SideStepM; if (SideOnBridge(sr, s) > 0f || (!sr.solid && s > sr.len - SideEndM - 2f)) continue;
                    if (StageCorridor(sr.c[i].x, sr.c[i].z, RoadWidth * 0.5f + 1.2f, out _)) continue;
                    foreach (float u in new[] { -0.3f, 0f, 0.3f })
                    {
                        Vector3 p = sr.c[i] + sr.n[i] * (u * sr.r.w); float y = SideSurfaceY(sr, p, i, u * sr.r.w); asked++;
                        if (!Physics.Raycast(new Vector3(p.x, y + 4.5f, p.z), Vector3.down, out var h, 6f, ~0, QueryTriggerInteraction.Ignore)) continue;
                        if (h.point.y < y + 0.04f || h.collider.name.StartsWith("SideRoad") && !h.collider.name.EndsWith("_Edge")) continue;
                        under++; if (h.point.y - y > worst) { worst = h.point.y - y; what = h.collider.name; where = $"{sr.r.st:0} m {(string.IsNullOrEmpty(sr.Name) ? sr.r.cls : sr.Name)}, {s:0} m in"; }
                    }
                }
            return $"Stage side roads buried: {under} of {asked} pavement points lie under something" + (under > 0 ? $" (worst {worst:0.00} m, {what}, {where})" : "") + ".";
        }

        static Material sideFloor, sideRock, sideConcrete;
        static float sideRockM; static int sideBridges, sideFeather, sideRunOuts; static readonly List<string> sideAges = new List<string>();

        /// <summary>The side of a side road at one point of its pavement's edge: (metres out, height) from the edge to where
        /// it meets what is there, then tucked under it.</summary>
        class SideSlope
        {
            public Vector3 e0, o; public readonly List<Vector2> poly = new List<Vector2>(); public float drop, meet, road; public bool rock;       // road: metres past the race road's edge
            public Vector3 At(float m)
            {
                int j = 1; while (j < poly.Count - 1 && m > poly[j].x) j++;
                float t = Mathf.InverseLerp(poly[j - 1].x, poly[j].x, m);
                return new Vector3(e0.x + o.x * m, Mathf.Lerp(poly[j - 1].y, poly[j].y, t), e0.z + o.z * m);
            }
        }

        /// <summary>
        /// Out from the pavement's edge: a shoulder, 1 in 4, then steeper, to the land. Beside the race road, where its own
        /// shoulder already lies a hand's breadth under the edge, 1 in 10 from the edge down onto it: no lip to run over.
        /// Where the race road's roadside begins first (a drive climbing along the hill above it) or the hillside falls
        /// faster, one slope from the shoulder to there: soil up to 45 degrees, a rock face where it is steeper.
        /// </summary>
        static SideSlope SideSlopeAt(Vector3 e0, Vector3 o, float half, int self, int row)
        {
            var q = new SideSlope { e0 = e0, o = o };
            bool wd = wide != null && WideAt(e0.x, e0.z, out float wdSd, out _, out _) && wdSd < 14f;      // beside the lap's wide stretch: down onto its own laid land, and steeper, or it lay over it as a slab
            float Land(float m) => wd ? WideLandY(e0.x + o.x * m, e0.z + o.z * m) : DrapeY(e0.x + o.x * m, e0.z + o.z * m);
            float d0 = StageCorridor(e0.x, e0.z, 40f, out RoadFoot f0) ? f0.d : 99f;
            q.road = d0 - half;
            bool close = !wd && d0 - half < 8f && e0.y - Land(0.1f) < 0.8f;
            float stop = close ? half + 0.02f : half + (e0.y - Land(1.5f) < 1.7f ? 0.95f : Mathf.Max(0.95f, Mathf.Min(4.5f, (d0 - half) * 0.45f)));
            float s1 = close ? 1.6f : 0.7f, g1 = close ? 0.10f : 0.043f;
            float Y(float m) => wd ? e0.y - (m <= s1 ? m * g1 : s1 * g1 + (m - s1) * 0.75f) : e0.y - (m <= s1 ? m * g1 : s1 * g1 + (m <= s1 + 4f ? (m - s1) * 0.25f : m <= s1 + 6f ? 1f + (m - s1 - 4f) * 0.42f : 1.84f + (m - s1 - 6f) * 0.9f));
            q.poly.Add(new Vector2(0f, e0.y));
            float end = 0f; bool met = false;
            for (float m = 0.125f; m <= 16.01f; m += m < 3f ? 0.125f : 0.25f)
            {
                if (d0 < 40f && StageCorridor(e0.x + o.x * m, e0.z + o.z * m, half + 14f, out RoadFoot fp) && fp.d < d0)
                {
                    // the race road's own cut stands there: the slope comes down behind its crest, never over its face
                    int cs = SideIx(fp.side), ci = fp.t < 0.5f ? fp.s0 : fp.s1;
                    bool cut = rsKind != null && rsKind[cs][ci] == Roadside.Cut && rsCutFaced != null && rsCutFaced[cs][ci] && rsFaceH[cs][ci] > 0.7f;
                    float crest = cut ? half + CutCrestE(cs, ci) + 0.5f : 0f;
                    if (fp.d < (d0 > crest + 2.5f && cut ? crest : stop)) break;
                }
                // another side road, or this one's own other leg, lies there: the slope ends at its edge, never over it
                if (m > 0.3f && SidePavedAt(e0.x + o.x * m, e0.z + o.z * m, self, row)) break;
                end = m;
                if (Y(m) <= Land(m) + 0.006f) { met = true; break; }
            }
            if (end <= 0f) { end = 0.125f; met = true; }
            float land = Land(end);
            if (met)
            {
                if (close) sideFeather++;
                for (float m = s1; m < end - 0.05f; m += 2f) q.poly.Add(new Vector2(m, Y(m)));
                q.poly.Add(new Vector2(end, Mathf.Min(Y(end), land + 0.006f)));
                q.drop = e0.y - land;
            }
            else
            {
                float H = e0.y - land, sh = Mathf.Min(0.7f, end * 0.3f), run = end - sh, D = H - sh * 0.043f;
                q.drop = H; q.rock = H > 1.2f && D / Mathf.Max(0.1f, run) > 1.08f;
                q.poly.Add(new Vector2(sh, e0.y - sh * 0.043f));
                // a rounded top, a straight middle, an eased foot; rock: a soil lip, then the face
                var us = q.rock ? new[] { (0.14f, 0.07f), (0.22f, 0.20f), (0.80f, 0.93f), (1f, 1f) } : H < 1.7f ? new[] { (0.10f, 0.07f), (0.90f, 0.95f), (1f, 1f) }
                       : new[] { (0.12f, 0.06f), (0.28f, 0.24f), (0.72f, 0.78f), (0.88f, 0.94f), (1f, 1f) };
                foreach (var (u, d) in us) q.poly.Add(new Vector2(sh + run * u, e0.y - sh * 0.043f - D * d));
            }
            q.meet = q.poly[q.poly.Count - 1].x;
            q.poly.Add(new Vector2(q.meet + 0.5f, Mathf.Min(q.poly[q.poly.Count - 1].y, Land(q.meet + 0.5f)) - 0.12f));
            return q;
        }

        /// <summary>Does a side road's pavement (and a hand's breadth) lie here - any but this one's own stretch within 14 m of
        /// the row asked from?</summary>
        static bool SidePavedAt(float x, float z, int self, int row)
        {
            int cx = Mathf.FloorToInt(x / SideHashCell), cz = Mathf.FloorToInt(z / SideHashCell);
            for (int oz = -1; oz <= 1; oz++)
                for (int ox = -1; ox <= 1; ox++)
                {
                    if (!sideHash.TryGetValue(SideKey(cx + ox, cz + oz), out var l)) continue;
                    foreach (var (r, i) in l)
                    {
                        if (r == self && Mathf.Abs(i - row) * SideStepM < 14f) continue;
                        var sr = sideRoads[r];
                        if (!sr.solid && i * SideStepM > sr.len - SideEndM * 0.6f) continue;
                        Vector3 d = new Vector3(x - sr.c[i].x, 0f, z - sr.c[i].z);
                        float lat = d.x * sr.n[i].x + d.z * sr.n[i].z, al2 = d.sqrMagnitude - lat * lat;
                        if (al2 < SideStepM * SideStepM * 0.36f && Mathf.Abs(lat) < sr.r.w * 0.5f + 0.35f) return true;
                    }
                }
            return false;
        }

        static bool SideBridgeAt(SideRoad sr, Vector3 p)
        {
            var b = sr.r.bridges; if (b == null || b.Length == 0) return false;
            int at = 0; float d = float.MaxValue;
            for (int i = 0; i < sr.Count; i++) { float q = PlanDist(sr.c[i], p); if (q < d) { d = q; at = i; } }
            return SideOnBridge(sr, at * SideStepM) > 0f;
        }

        /// <summary>A side road's own bridge: a concrete slab with parapets from bank to bank, its abutments and piers.</summary>
        static void SideBridgeBuild(SideRoad sr, string id, float b0, float b1, Transform root)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float u0, float u1, float w, Vector3 face)
            { int i = v.Count; v.Add(a); v.Add(b); v.Add(c); v.Add(d); uv.Add(new Vector2(u0, 0f)); uv.Add(new Vector2(u0, w)); uv.Add(new Vector2(u1, w)); uv.Add(new Vector2(u1, 0f)); QuadFacingSkipFlat(v, t, i, i + 1, i + 2, i + 3, face); }
            void Box(Vector3 c, Vector3 ax, Vector3 az, float hx, float hz, float y0, float y1)
            {
                if (y1 - y0 < 0.1f) return;
                foreach (var (n, w, hn, hw) in new[] { (ax, az, hx, hz), (-ax, az, hx, hz), (az, ax, hz, hx), (-az, ax, hz, hx) })
                {
                    Vector3 m = c + n * hn, l = m - w * hw, r = m + w * hw;
                    Quad(new Vector3(l.x, y0, l.z), new Vector3(l.x, y1, l.z), new Vector3(r.x, y1, r.z), new Vector3(r.x, y0, r.z), 0f, hw * 2f / 3f, (y1 - y0) / 3f, n);
                }
                Vector3 q = ax * hx, e = az * hz;
                Quad(new Vector3(c.x - q.x - e.x, y1, c.z - q.z - e.z), new Vector3(c.x - q.x + e.x, y1, c.z - q.z + e.z), new Vector3(c.x + q.x + e.x, y1, c.z + q.z + e.z), new Vector3(c.x + q.x - e.x, y1, c.z + q.z - e.z), 0f, hx * 2f / 3f, hz * 2f / 3f, Vector3.up);
            }
            float hwR = sr.r.w * 0.5f; int nn = Mathf.Max(2, Mathf.CeilToInt((b1 - b0) / 2f));
            (Vector3 c, Vector3 n) P(float s) { float at = Mathf.Clamp(s / SideStepM, 0f, sr.Count - 1.001f); int i = Mathf.FloorToInt(at); return (Vector3.Lerp(sr.c[i], sr.c[i + 1], at - i) + Vector3.up * RoadLift, Vector3.Lerp(sr.n[i], sr.n[i + 1], at - i).normalized); }
            for (int k = 0; k < nn; k++)
            {
                float s0 = Mathf.Lerp(b0, b1, k / (float)nn), s1 = Mathf.Lerp(b0, b1, (k + 1) / (float)nn);
                var (c0, n0) = P(s0); var (c1, n1) = P(s1); float u0 = s0 / 3f, u1 = s1 / 3f;
                foreach (float sg in new[] { -1f, 1f })
                {
                    Vector3 A(Vector3 c, Vector3 n, float w, float y) => c + n * (sg * w) + Vector3.up * y;
                    Vector3 ow = n0 * sg; float w0 = hwR - 0.02f, w1 = hwR + 0.30f;
                    Quad(A(c0, n0, w0, -0.06f), A(c0, n0, w0, 0.78f), A(c1, n1, w0, 0.78f), A(c1, n1, w0, -0.06f), u0, u1, 0.28f, -ow);
                    Quad(A(c0, n0, w0, 0.78f), A(c0, n0, w1, 0.78f), A(c1, n1, w1, 0.78f), A(c1, n1, w0, 0.78f), u0, u1, 0.11f, Vector3.up);
                    Quad(A(c0, n0, w1, 0.78f), A(c0, n0, w1, -0.75f), A(c1, n1, w1, -0.75f), A(c1, n1, w1, 0.78f), u0, u1, 0.51f, ow);
                }
                Quad(c0 - n0 * (hwR + 0.3f) + Vector3.down * 0.75f, c0 + n0 * (hwR + 0.3f) + Vector3.down * 0.75f, c1 + n1 * (hwR + 0.3f) + Vector3.down * 0.75f, c1 - n1 * (hwR + 0.3f) + Vector3.down * 0.75f, u0, u1, hwR * 0.7f, Vector3.down);
            }
            foreach (float s in new[] { b0, b1 })
            {
                var (c, n) = P(s); Vector3 f = new Vector3(-n.z, 0f, n.x);
                float lo = Mathf.Min(WorldGroundY(c.x, c.z), Mathf.Min(WorldGroundY(c.x + n.x * hwR, c.z + n.z * hwR), WorldGroundY(c.x - n.x * hwR, c.z - n.z * hwR))) - 1.5f;
                Box(c, n, f, hwR + 0.28f, 0.45f, lo, c.y - 0.05f);
                foreach (float sg in new[] { -1f, 1f }) Box(c + n * (sg * (hwR + 1.5f)), n, f, 1.25f, 0.30f, lo, c.y - 0.55f);
            }
            int piers = Mathf.FloorToInt((b1 - b0) / 17f);
            for (int k = 1; k <= piers; k++)
            {
                var (c, n) = P(Mathf.Lerp(b0, b1, k / (piers + 1f))); Vector3 f = new Vector3(-n.z, 0f, n.x);
                Box(c, n, f, hwR * 0.82f, 0.40f, WorldGroundY(c.x, c.z) - 1.5f, c.y - 0.7f);
            }
            var m2 = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m2.SetVertices(v); m2.SetUVs(0, uv); m2.SetTriangles(t, 0); m2.RecalculateNormals(); m2.RecalculateBounds();
            string nm = "SideRoadBridge" + id + "_" + Mathf.RoundToInt(b0);
            SaveMesh(m2, nm);
            var go = new GameObject(nm); go.transform.SetParent(root, false); go.layer = SolidLayer;
            go.AddComponent<MeshFilter>().sharedMesh = m2; go.AddComponent<MeshRenderer>().sharedMaterial = sideConcrete;
            var mc = go.AddComponent<MeshCollider>(); mc.sharedMesh = m2; mc.sharedMaterial = GetOrCreatePhysMat("WallPhys", 0.05f, 0.05f);
            go.isStatic = true; sideBridges++;
        }

        /// <summary>
        /// (asphalt2-1222; the coordinator on the final PC137, Blue Ridge at 1,276 m: "the overlook's lot is flat light grey
        /// without any texture beside the dark new asphalt, with a hard edge between them") HOW OLD A SIDE ROAD IS, for
        /// PSX/Lit's road surface (PSXAsphalt.cginc reads it as its uv2; a gravel road says nothing). x: where on the race road
        /// its nearer mouth is, in 4 m; y: how far along it the race road's own pavement ends (below 0: measured the same way,
        /// but the race road's lies PAST it, at a far mouth); z: its number; w: 256 = a lot (the race road's pavement all
        /// through: an overlook is resurfaced with its Parkway, and the race road's own run-on past its ends), 512 = a road;
        /// plus its width in decimetres. All of them survive a half float (the player's vertex compression).
        /// The joint falls where a crew stops: straight across, at the first row past the corners (<paramref name="s0"/> at its
        /// start, <paramref name="s1"/> at a far mouth; below 0: none found).
        /// </summary>
        static Vector4 SideAge(SideRoad sr, int r, float s, float s0, float s1)
        {
            var R = sr.r;
            bool lot = R.cont != 0 || s0 < 0f || sr.joined && (R.cls == "service" && Mathf.Abs(R.st2 - R.st) < 250f || s1 <= s0 + 6f);
            bool far = sr.joined && !lot && s > sr.len * 0.5f;
            float mouth = lot && sr.joined ? (R.st + R.st2) * 0.5f : far ? R.st2 : R.st;
            float w = Mathf.Clamp(Mathf.Round(R.w * 10f), 20f, 255f);
            return new Vector4(Mathf.Round(Mathf.Max(0f, mouth) / 4f), lot ? 0f : far ? -s1 : s0, r % 250 + 1, (lot ? 256f : 512f) + w);
        }

        static void SideRoadBuild(int r, Transform root, float shoulderM, Material asphalt, Material gravel, Material edge, Material paint,
                                  float uox, float uoz, float tile, ref int tris, ref int bars, ref float deepest, ref string deepAt)
        {
            var sr = sideRoads[r]; var R = sr.r;
            string id = "SideRoad_" + r.ToString("00");
            float half = RoadWidth * 0.5f;
            // over the race road's edge line; a gravel road stops at the tarmac and the line runs on past it
            float ov = R.gravel == 1 ? 0f : StageEdgeLinesAt(R.st) ? Mathf.Max(shoulderM, 0.1f) + 0.36f : 0.14f;
            var top = new SideBuf(); var skirt = new SideBuf(); var lines = new SideBuf();
            const int across = 6;
            float mouthM = half * 3.5f + sr.corner + 6f;
            float lastAt = sr.Count - 1;
            Vector3 Centre(float at) => SideC(sr, at);
            Vector3 Norm(float at) => SideN(sr, at);
            float DmAt(float at) { if (at < 0f || at > lastAt) return -1f; Vector3 c = Centre(at); return StageCorridor(c.x, c.z, half + 30f, out RoadFoot f) ? f.d - half : 30f; }
            // rows: a quarter metre apart where the corners open, a metre through the mouth, two beyond it
            var ats = new List<float>();
            for (float b0 = -Mathf.Ceil(SideBack(sr, 0) / 0.5f) * 0.5f; b0 < -0.01f; b0 += 0.5f) ats.Add(b0 / SideStepM);
            for (float at = 0f; at < lastAt - 1e-3f;)
            {
                ats.Add(at);
                float s = at * SideStepM, dm = R.cont != 0 ? 30f : DmAt(at);
                bool mouth = s < mouthM || (sr.joined && sr.len - s < mouthM), tail = !sr.solid && s > sr.len - SideEndM - 2f;
                at += (mouth && dm < 1.6f ? 0.25f : mouth && dm < sr.corner + 1f ? 0.5f : mouth || tail ? 1f : 2f) / SideStepM;
            }
            ats.Add(lastAt);
            for (float b1 = 0.5f; b1 < SideBack(sr, 1) + 0.5f; b1 += 0.5f) ats.Add(lastAt + b1 / SideStepM);
            int prev = -1, firstRow = -1, lastRow = -1;
            var rowS = new List<float>(); float joint0 = -1f, joint1 = -1f;      // (SideAge) each row of the pavement: how far along; and where its corners have closed at either mouth
            var rowDm = new float[ats.Count];
            var P = new Vector3[across + 1]; var onRow = new bool[across + 1]; Vector3[] endP = null; bool[] endOn = null;
            var rim = new[] { new List<(Vector3 p, bool on)>(), new List<(Vector3 p, bool on)>() };   // the pavement's two edges, and whether each point still lies on the race road
            for (int q = 0; q < ats.Count; q++)
            {
                float at = ats[q], s = at * SideStepM;
                Vector3 c = Centre(at), nn = Norm(at);
                if (R.cont != 0 && q == 0) c += new Vector3(nn.z, 0f, -nn.x) * 0.3f;     // lapped over the race road's last ring: no slit between them
                float hwL = SideHalfAt(sr, at, -1f), hwR = SideHalfAt(sr, at, 1f);
                float fade = sr.solid ? 0f : Mathf.Clamp01((s - (sr.len - SideEndM)) / (SideEndM - 2f));
                hwL *= Mathf.Lerp(1f, 0.45f, fade); hwR *= Mathf.Lerp(1f, 0.45f, fade);
                bool near1 = s < mouthM && R.cont == 0, near2 = sr.joined && sr.len - s < mouthM, any = false, edge0 = false, edge1 = false;
                // the row's points: never back over the lanes, always on the mouth's own side
                for (int k = 0; k <= across; k++)
                {
                    float lat = Mathf.Lerp(-hwL, hwR, k / (float)across); bool on = false;
                    Vector3 p = c + nn * lat;
                    // (a skewed row reaches right across the race road: what lands past its far side comes back too)
                    if ((near1 || near2) && StageCorridor(p.x, p.z, half + 34f, out RoadFoot f)
                        && StationSep(f.s0, Mathf.RoundToInt((near1 ? R.st : R.st2) / Spacing), stageWp.Count) < 14)
                    {
                        float want = near1 ? R.side : R.side2;
                        if (f.d < half - ov || f.side != want)
                        {
                            Vector3 fp = Vector3.Lerp(stageWp[f.s0], stageWp[f.s1], f.t), rt = Vector3.Lerp(stageRight[f.s0], stageRight[f.s1], f.t).normalized;
                            p = new Vector3(fp.x, 0f, fp.z) + rt * (want * (half - ov));
                            on = true;
                        }
                        else { any = true; on = f.d < half; }
                    }
                    else any = true;
                    p.y = SideSurfaceY(sr, p, at, lat);
                    if (fade > 0f) p.y = Mathf.Lerp(p.y, Mathf.Min(p.y, WorldGroundY(p.x, p.z) - 0.35f), Mathf.SmoothStep(0f, 1f, fade));
                    P[k] = p; onRow[k] = on;
                    if (k == 0) edge0 = on; if (k == across) edge1 = on;
                }
                if (!any) { if (firstRow >= 0 && near2) break; continue; }
                // a point of the row on the race road's very edge: across it the surface breaks (a bank, then a shoulder that
                // falls), and one straight span over the break let the edge line show through
                if (R.cont == 0)
                    for (int k = 0; k < across; k++)
                    {
                        if (onRow[k] == onRow[k + 1]) continue;
                        int kin = onRow[k] ? k : k + 1, more = onRow[k] ? k - 1 : k + 2;
                        if (more < 0 || more > across || !onRow[more]) continue;
                        float lIn = Mathf.Lerp(-hwL, hwR, kin / (float)across), lOut = Mathf.Lerp(-hwL, hwR, (onRow[k] ? k + 1 : k) / (float)across), want = near1 ? R.side : R.side2;
                        for (int it = 0; it < 8; it++)
                        {
                            float m = (lIn + lOut) * 0.5f; Vector3 q2 = c + nn * m;
                            if (StageCorridor(q2.x, q2.z, half + 34f, out RoadFoot fm) && (fm.side != want || fm.d < half)) lIn = m; else lOut = m;
                        }
                        Vector3 pe = c + nn * lIn; pe.y = SideSurfaceY(sr, pe, at, lIn) + 0.004f; P[kin] = pe;
                        // and one where the race road's paved strip ends, a metre out
                        int kout = onRow[k] ? k + 1 : k, beyond = onRow[k] ? k + 2 : k - 1;
                        float l2 = Mathf.Lerp(-hwL, hwR, kout / (float)across);
                        if (beyond >= 0 && beyond <= across && !onRow[beyond] && StageCorridor(P[kout].x, P[kout].z, half + 34f, out RoadFoot f2) && f2.d > half + 1.15f)
                        {
                            float lo2 = lIn, hi2 = l2;
                            for (int it = 0; it < 8; it++)
                            {
                                float m = (lo2 + hi2) * 0.5f; Vector3 q2 = c + nn * m;
                                if (StageCorridor(q2.x, q2.z, half + 34f, out RoadFoot fm) && fm.d < half + 1f) lo2 = m; else hi2 = m;
                            }
                            Vector3 po = c + nn * lo2; po.y = SideSurfaceY(sr, po, at, lo2) + 0.004f; P[kout] = po;
                        }
                        k++;
                    }
                if (firstRow < 0) firstRow = q;
                lastRow = q;
                rowDm[q] = R.cont != 0 ? 30f : DmAt(at);
                int a0 = top.v.Count;
                // (stage-1219, the owner's slide 3: "stretched asphalt") the blacktop laid ALONG the side road, as the race
                // road's is: across it in U, along it in V. Mapped on the map's x and z, its grain ran east-west on every road,
                // across the lanes of one running north-south (PSX_SIDEUV=0: as before).
                Vector3 alongT = Vector3.Cross(nn, Vector3.up);
                for (int k = 0; k <= across; k++)
                {
                    float uw = R.gravel == 1 ? 2.4f : SidePlainW, vl = R.gravel == 1 ? 2.4f : TrackRoadVTile;
                    if (SideUvAlong) { Vector3 dd = P[k] - c; dd.y = 0f; top.Add(P[k], Vector3.Dot(dd, nn) / uw, (s + Vector3.Dot(dd, alongT)) / vl); }
                    else top.Add(P[k], P[k].x / uw, P[k].z / vl);
                }
                if (prev >= 0) for (int k = 0; k < across; k++) top.Quad(prev + k, prev + k + 1, a0 + k, a0 + k + 1);
                prev = a0;
                rowS.Add(s);
                bool closed = s > 0f && !System.Array.Exists(onRow, b => b) && hwL + hwR < R.w + 0.1f && rowDm[q] > 0.5f;
                if (closed) { if (joint0 < 0f) joint0 = s + 0.5f; joint1 = s - 0.5f; }
                bool off = fade >= 0.99f || SideOnBridge(sr, s) > 0.2f;       // no slope beside its hidden end, nor on its bridge
                // the first row (and a joined road's last) is an edge of the pavement too, from where it leaves the race road
                // out to its end: a skewed mouth's sharp corner
                if (rim[0].Count == 0 && R.cont == 0)
                {
                    int l = System.Array.IndexOf(onRow, true), h = System.Array.LastIndexOf(onRow, true);
                    if (l > 0) for (int k = l; k > 0; k--) rim[0].Add((P[k], onRow[k]));
                    if (h >= 0) for (int k = h; k < across; k++) rim[1].Add((P[k], onRow[k]));
                }
                endP = (Vector3[])P.Clone(); endOn = (bool[])onRow.Clone();
                rim[0].Add((P[0], edge0 || off)); rim[1].Add((P[across], edge1 || off));
            }
            if (firstRow < 0 || lastRow - firstRow < 4) return;
            if (sr.joined && endP != null)
            {
                int l = System.Array.IndexOf(endOn, true), h = System.Array.LastIndexOf(endOn, true);
                for (int k = 1; k <= l; k++) rim[0].Add((endP[k], endOn[k]));
                if (h >= 0) for (int k = across - 1; k >= h; k--) rim[1].Add((endP[k], endOn[k]));
            }

            if (R.gravel == 0)
            {
                var say = new List<Vector4>(top.v.Count);
                foreach (float s in rowS) for (int k = 0; k <= across; k++) say.Add(SideAge(sr, r, s, joint0, sr.joined ? joint1 : -1f));
                top.say = say;
                Vector4 a0 = say[0], a1 = say[say.Count - 1];
                sideAges.Add($"{R.st:0} " + (a0.w < 511.5f ? "L" : $"{a0.y:0.0}" + (a1.y < 0f ? $"/{-a1.y:0.0}" : "") + $" of {sr.len:0}"));
            }

            // SHOULDER AND SLOPE, square off each edge of the pavement as it runs (round a corner its edge runs along the
            // race road, not along the side road): SideSlopeAt, the first two thirds of a metre in the verge's material, the
            // rest in the hillside's own floor, or its rock where it is too steep for soil
            var floor = new SideBuf(); var rock = new SideBuf();
            for (int sd = 0; sd < 2; sd++)
            {
                // between a row that still reaches back onto the race road and the next the pavement's corner is one straight
                // edge, metres long at a skewed mouth: points along it, or that corner has no slope and stands as a lip
                var e = new List<(Vector3 p, bool on)>(); float sg = sd == 0 ? -1f : 1f;
                for (int k = 0; k < rim[sd].Count; k++)
                {
                    var b = rim[sd][k];
                    if (k > 0 && rim[sd][k - 1].on != b.on && R.cont == 0)
                    {
                        var a = rim[sd][k - 1]; int cut = Mathf.Min(24, Mathf.CeilToInt(PlanDist(a.p, b.p) / 0.4f));
                        for (int q = 1; q < cut; q++)
                        {
                            Vector3 p = Vector3.Lerp(a.p, b.p, q / (float)cut);
                            e.Add((p, SideBridgeAt(sr, p) || StageCorridor(p.x, p.z, half + 0.04f, out _)));
                        }
                    }
                    e.Add(b);
                }
                // over the race road's own paved strip the pavement lies a finger's breadth up: no strip of soil along it (the
                // last point before the strip ends keeps its slope: the ditch may fall away right there)
                var strip = new bool[e.Count];
                for (int k = 0; k < e.Count; k++) strip[k] = e[k].on || StageCorridor(e[k].p.x, e[k].p.z, half + 0.95f, out _) && e[k].p.y - DrapeY(e[k].p.x, e[k].p.z) < 0.05f;
                for (int k = 0; k < e.Count; k++) if (strip[k] && !e[k].on && (k == 0 || strip[k - 1]) && (k == e.Count - 1 || strip[k + 1])) e[k] = (e[k].p, true);
                var sl = new SideSlope[e.Count]; float high = 0f;
                for (int k = 0, kept = -9; k < e.Count; k++)
                {
                    if (e[k].on) continue;
                    // a point every half metre is close enough for the tightest corner; the ends of a stretch always
                    if (kept >= 0 && k + 1 < e.Count && !e[k + 1].on && !e[k - 1].on && PlanDist(e[kept].p, e[k].p) < 0.42f) continue;
                    int ia = k, ib = k;                                                       // the edge's own direction over about a metre
                    while (ia > 0 && PlanDist(e[ia].p, e[k].p) < 0.6f) ia--;
                    while (ib < e.Count - 1 && PlanDist(e[ib].p, e[k].p) < 0.6f) ib++;
                    Vector3 t = e[ib].p - e[ia].p; t.y = 0f;
                    if (t.sqrMagnitude < 1e-4f) continue;
                    t.Normalize();
                    int row = 0; float rowD = float.MaxValue;
                    for (int i = 0; i < sr.Count; i++) { float q = PlanDist(sr.c[i], e[k].p); if (q < rowD) { rowD = q; row = i; } }
                    sl[k] = SideSlopeAt(e[k].p, new Vector3(t.z, 0f, -t.x) * sg, half, r, row); kept = k;
                    if (sl[k].drop > high) high = sl[k].drop;
                    if (sl[k].drop > deepest) { deepest = sl[k].drop; deepAt = $"{R.st:0} m {(string.IsNullOrEmpty(sr.Name) ? R.cls : sr.Name)}"; }
                }
                // rock for a stretch or not at all: the majority of the points within three each way
                var isRock = new bool[e.Count];
                for (int k = 0; k < e.Count; k++)
                {
                    int yes = 0, all = 0;
                    for (int o = -3; o <= 3; o++) if (k + o >= 0 && k + o < e.Count && sl[k + o] != null) { all++; if (sl[k + o].rock) yes++; }
                    isRock[k] = sl[k] != null && yes * 2 > all;
                }
                int rowsN = high > 2.2f ? 10 : 5;
                var grid = new List<Vector3>(); int prevK = -1;
                // where the slope ends at the race road its last cross-section stood open, up to a hand's breadth over the
                // verge: a black slit from the driver's seat (Lake Lure 4,137 m). It runs out down into the land there
                void RunOut(SideSlope q, float dir)
                {
                    int c0 = grid.Count - rowsN; float up = 0f;
                    for (int j = 1; j < rowsN; j++) up = Mathf.Max(up, grid[c0 + j].y - DrapeY(grid[c0 + j].x, grid[c0 + j].z));
                    if (q.road > 2f || up < 0.02f || up > 0.6f) return;
                    Vector3 t = new Vector3(-q.o.z, 0f, q.o.x) * (sg * dir * Mathf.Clamp(up * 4f, 0.3f, 0.9f));
                    var foot = new Vector3[rowsN];
                    for (int j = 0; j < rowsN; j++) { var f = grid[c0 + j] + t; f.y = Mathf.Min(f.y, DrapeY(f.x, f.z) - 0.03f); foot[j] = f; }
                    for (int j = 0; j + 1 < rowsN; j++)
                    {
                        var b = j == 0 ? skirt : floor;
                        int S(Vector3 p) => b.Share(p, (p.x - uox) / tile, (p.z - uoz) / tile);
                        Vector3 a0 = dir < 0f ? foot[j] : grid[c0 + j], a1 = dir < 0f ? foot[j + 1] : grid[c0 + j + 1], b0 = dir < 0f ? grid[c0 + j] : foot[j], b1 = dir < 0f ? grid[c0 + j + 1] : foot[j + 1];
                        if (sd == 0) b.Quad(S(a1), S(a0), S(b1), S(b0)); else b.Quad(S(a0), S(a1), S(b0), S(b1));
                    }
                    sideRunOuts++;
                }
                for (int k = 0; k < e.Count; k++)
                {
                    if (sl[k] == null) { if (e[k].on) { if (prevK >= 0) RunOut(sl[prevK], 1f); prevK = -1; } continue; }
                    var q = sl[k];
                    float m1 = Mathf.Min(0.7f, q.meet * 0.5f), amp = Mathf.Clamp01((q.drop - 0.9f) / 1.4f) * Mathf.Clamp01((q.road - 3f) / 5f);      // even where a wheel can reach it
                    for (int j = 0; j < rowsN; j++)
                    {
                        float u = (j - 1) / (float)(rowsN - 3), m = j == 0 ? 0f : j == rowsN - 1 ? q.meet + 0.5f : Mathf.Lerp(m1, q.meet, u);
                        Vector3 p = q.At(m);
                        if (j == 0) p -= q.o * 0.05f + Vector3.up * 0.006f;                  // a finger under the pavement's edge: no slit along it
                        if (j > 1 && j < rowsN - 2 && amp > 0f)
                        {
                            float nz = isRock[k] ? (RNoise(p.x * 0.45f + p.z * 0.31f, p.y * 0.55f, 641) - 0.35f) * 0.9f + (RNoise(p.x * 1.4f - p.z * 1.1f, p.y * 1.7f, 643) - 0.5f) * 0.35f : SlopeNoise(p);
                            p += (isRock[k] ? q.o * 0.8f + Vector3.up * 0.2f : q.o * 0.3f + Vector3.up * 0.8f) * (nz * amp * Mathf.Min(1f, 4f * u * (1f - u) + 0.15f));
                        }
                        grid.Add(p);
                    }
                    int c = grid.Count / rowsN - 1;
                    if (prevK < 0) RunOut(q, -1f);
                    if (prevK >= 0)
                    {
                        float along = PlanDist(e[prevK].p, e[k].p);
                        bool rk = isRock[k] && isRock[prevK];
                        if (rk) sideRockM += along;
                        for (int j = 0; j + 1 < rowsN; j++)
                        {
                            var b = j == 0 ? skirt : rk && j >= 2 ? rock : floor;
                            Vector3 a0 = grid[(c - 1) * rowsN + j], a1 = grid[(c - 1) * rowsN + j + 1], b0 = grid[c * rowsN + j], b1 = grid[c * rowsN + j + 1];
                            int S(Vector3 p) => b.Share(p, (p.x - uox) / tile, (p.z - uoz) / tile);
                            if (sd == 0) b.Quad(S(a1), S(a0), S(b1), S(b0)); else b.Quad(S(a0), S(a1), S(b0), S(b1));
                        }
                        if (!rk && Mathf.Min(q.drop, sl[prevK].drop) > 1.1f)
                            SlopeSpots(grid, rowsN, c - 1, 1, rowsN - 1, along, Vector3.Distance(q.At(m1), q.At(q.meet)), r * 4001 + k * 2 + sd);
                    }
                    prevK = k;
                }
                if (prevK >= 0) RunOut(sl[prevK], 1f);
            }
            if (R.bridges != null) for (int k = 0; k + 1 < R.bridges.Length; k += 2) SideBridgeBuild(sr, id, R.bridges[k], R.bridges[k + 1], root);

            // ---------------------------------------------------- paint
            void Strip(float u, float lat0, float wide, int from, int to, bool dash = false, float[] way = null)
            {
                var b = lines;
                int p0 = -1;
                for (int q = Mathf.Max(from, firstRow); q <= Mathf.Min(to, lastRow); q++)
                {
                    float at = ats[q];
                    if (dash && Mathf.Repeat(at * SideStepM, 12.2f) > 3.05f) { p0 = -1; continue; }
                    float lat = lat0;
                    if (way != null)
                    {
                        float m = at * SideStepM; int j = 0;
                        if (m < way[0] - 0.01f || m > way[way.Length - 2] + 0.01f) { p0 = -1; continue; }
                        while (j + 4 < way.Length && way[j + 2] < m) j += 2;
                        lat += way.Length < 4 ? way[1] : Mathf.Lerp(way[j + 1], way[j + 3], (m - way[j]) / Mathf.Max(0.01f, way[j + 2] - way[j]));
                    }
                    Vector3 c = Centre(at), nn = Norm(at), l = c + nn * (lat - wide * 0.5f), rr = c + nn * (lat + wide * 0.5f);
                    l.y = SideSurfaceY(sr, l, at, lat) + 0.012f; rr.y = SideSurfaceY(sr, rr, at, lat) + 0.012f;
                    int a = b.Add(l, u - 0.002f, at * SideStepM / TrackRoadVTile); b.Add(rr, u + 0.002f, at * SideStepM / TrackRoadVTile);
                    if (p0 >= 0) b.Quad(p0, p0 + 1, a, a + 1);
                    p0 = a;
                }
            }
            // the stop line stands where the corners have mostly closed, 1.6 m or more from the race road's edge
            int stopRow = firstRow;
            while (R.cont == 0 && stopRow < lastRow && rowDm[stopRow] < Mathf.Clamp(sr.corner * 0.45f, 1.6f, 3.5f)) stopRow++;
            int paintTo = lastRow;
            float paintEnd = sr.joined ? ats[stopRow] * SideStepM : R.meet == 1 ? 5f : SideEndM + 1f;
            while (paintTo > stopRow && sr.len - ats[paintTo] * SideStepM < paintEnd) paintTo--;
            int lineRow = stopRow;                              // where the corners have closed: edge and lane lines start
            while (lineRow < paintTo && R.cont == 0 && rowDm[lineRow] < sr.corner * 0.8f) lineRow++;
            bool traced = R.marks != null && R.marks.Length > 0;
            if (traced)
                foreach (var mk in R.marks)
                {
                    float u = mk.white == 1 ? sideWhiteU : sideYellowU;
                    if (mk.twin == 1) { Strip(u, -0.10f, 0.10f, firstRow, paintTo, mk.dash == 1, mk.p); Strip(u, 0.10f, 0.10f, firstRow, paintTo, mk.dash == 1, mk.p); }
                    else Strip(u, 0f, 0.10f, firstRow, paintTo, mk.dash == 1, mk.p);
                }
            if (!traced && R.gravel == 0 && R.centre == 1)
            {
                int from = R.cont != 0 ? firstRow : R.through == 1 ? lineRow : stopRow + 1;
                Strip(sideYellowU, -0.10f, 0.10f, from, paintTo); Strip(sideYellowU, 0.10f, 0.10f, from, paintTo);
            }
            // past a route's end the road keeps the race road's own paint
            if (!traced && (R.cont != 0 && R.cont != 3 ? StageEdgeLinesAt(R.cont == 2 ? (stageWp.Count - 2) * Spacing : 0f) : R.gravel == 0 && R.edge == 1))
            {
                int from = R.cont != 0 ? firstRow : lineRow;
                // one-way (a ramp, one side of a divided highway): yellow on its left, white on its right
                bool ow = R.oneway != 0; float yl = R.oneway > 0 ? -1f : 1f;
                Strip(ow && yl < 0f ? sideYellowU : sideWhiteU, -(R.w * 0.5f - 0.22f), 0.10f, from, paintTo); Strip(ow && yl > 0f ? sideYellowU : sideWhiteU, R.w * 0.5f - 0.22f, 0.10f, from, paintTo);
            }
            // lanes: a one-way road of two or more, a two-way one of four
            int lanes = Mathf.RoundToInt(R.w / 3.4f);
            if (!traced && R.gravel == 0 && lanes >= 2 && (R.oneway != 0 || lanes >= 4))
                for (int l = 1; l < lanes; l++)
                    if (R.oneway != 0 || l * 2 != lanes) Strip(sideWhiteU, -R.w * 0.5f + R.w * l / lanes, 0.10f, lineRow, paintTo, true);
            if (R.stop == 1 && R.gravel == 0 && sr.Public && R.w > 4.5f)
            {
                // a driver coming in keeps right: his lane is the LEFT half looking out
                float at = ats[stopRow];
                Vector3 c = Centre(at), nn = Norm(at), fw = new Vector3(-nn.z, 0f, nn.x);
                for (int k = 0; k < 6; k++)
                {
                    float l0 = Mathf.Lerp(-(R.w * 0.5f - 0.25f), -0.15f, k / 6f), l1 = Mathf.Lerp(-(R.w * 0.5f - 0.25f), -0.15f, (k + 1) / 6f);
                    Vector3 a = c + nn * l0, b = c + nn * l1, d = a + fw * 0.45f, e = b + fw * 0.45f;
                    a.y = SideSurfaceY(sr, a, at, l0) + 0.012f; b.y = SideSurfaceY(sr, b, at, l1) + 0.012f;
                    d.y = SideSurfaceY(sr, d, at + 0.22f, l0) + 0.012f; e.y = SideSurfaceY(sr, e, at + 0.22f, l1) + 0.012f;
                    float u0 = sideWhiteU - 0.002f, u1 = sideWhiteU + 0.002f;
                    int v0 = lines.Add(a, u0, k * 0.1f); lines.Add(b, u1, k * 0.1f); lines.Add(d, u0, k * 0.1f + 0.04f); lines.Add(e, u1, k * 0.1f + 0.04f);
                    lines.Quad(v0, v0 + 1, v0 + 2, v0 + 3);
                }
                bars++;
            }

            // ---------------------------------------------------- objects
            var go = SideGO(root, id, R.gravel == 1 ? 0 : RoadLayer, (top, R.gravel == 1 ? gravel : asphalt), (lines, paint));
            var mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = SideMesh(id + "Coll", top);
            if (R.gravel == 1) mc.sharedMaterial = SlidePhys();
            var sk = SideGO(root, id + "_Edge", 0, (skirt, edge), (floor, sideFloor), (rock, sideRock));
            SmoothSeams(sk.GetComponent<MeshFilter>().sharedMesh);
            var sc = sk.AddComponent<MeshCollider>();
            sc.sharedMesh = sk.GetComponent<MeshFilter>().sharedMesh; sc.sharedMaterial = SlidePhys();
            tris += (top.t.Count + lines.t.Count + skirt.t.Count + floor.t.Count + rock.t.Count) / 3;
        }

        /// <summary>The width, in metres, one repeat of the plain blacktop covers.</summary>
        const float SidePlainW = AsphaltLook.SideWidthM;
        /// <summary>(stage-1219) The side roads' blacktop along each road, not on the map's axes. PSX_SIDEUV=0: as before.</summary>
        static bool SideUvAlong => Environment.GetEnvironmentVariable("PSX_SIDEUV") != "0";
        static float sideYellowU, sideWhiteU;

        /// <summary>The race road's surface without its paint: a 1.6 m strip of the lane out of its own texture, laid beside
        /// its mirror image, so it repeats without a seam across (and along, as the road's own does). Written by the scene
        /// build next to the texture it comes from (city_road_track_side_*), with that one's import settings. Also where that
        /// texture's yellow and white lines lie across it.</summary>
        static string SidePlainTex(string roadTex, out float yellowU, out float whiteU)
        {
            yellowU = 0.48f; whiteU = 0.02f;
            var src = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!src.LoadImage(File.ReadAllBytes(ProjectRootPath(roadTex)))) { UnityEngine.Object.DestroyImmediate(src); return roadTex; }
            int w = src.width, h = src.height; var px = src.GetPixels32();
            UnityEngine.Object.DestroyImmediate(src);
            int y0 = -1, y1 = -1, w0 = -1, w1 = -1;
            for (int x = 0; x < w / 2; x++)
            {
                var c = px[(h / 3) * w + x];
                if (c.r > 140 && c.g > 110 && c.b < 110) { if (y0 < 0) y0 = x; if (y0 >= 0 && x - y0 < w / 40) y1 = x; }
                else if (c.r > 160 && c.b > 140) { if (w0 < 0) w0 = x; if (x - w0 < w / 40) w1 = x; }
            }
            if (y0 >= 0) yellowU = (y0 + y1 + 1) * 0.5f / w;
            if (w0 >= 0) whiteU = (w0 + w1 + 1) * 0.5f / w;
            int strip = Mathf.RoundToInt(w * SidePlainW * 0.5f / RoadWidth), from = Mathf.RoundToInt(w * 0.14f), n = Mathf.ClosestPowerOfTwo(strip);
            var o = new Color32[2 * n * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < n; x++)
                {
                    var c = px[y * w + from + x * strip / n]; c.a = 255;
                    o[y * 2 * n + x] = c; o[y * 2 * n + 2 * n - 1 - x] = c;
                }
            var tex = new Texture2D(2 * n, h, TextureFormat.RGBA32, false); tex.SetPixels32(o); tex.Apply();
            byte[] png = tex.EncodeToPNG(); UnityEngine.Object.DestroyImmediate(tex);
            string outPath = roadTex.Replace("/city_road_track_", "/city_road_track_side_"), dst = ProjectRootPath(outPath);
            if (!File.Exists(dst) || !System.Linq.Enumerable.SequenceEqual(File.ReadAllBytes(dst), png)) File.WriteAllBytes(dst, png);
            AssetDatabase.ImportAsset(outPath, ImportAssetOptions.ForceUpdate);
            var si = AssetImporter.GetAtPath(roadTex) as TextureImporter; var di = AssetImporter.GetAtPath(outPath) as TextureImporter;
            if (si != null && di != null)
            {
                var ts = new TextureImporterSettings(); si.ReadTextureSettings(ts); di.SetTextureSettings(ts);
                di.wrapMode = TextureWrapMode.Repeat; di.maxTextureSize = si.maxTextureSize; di.textureCompression = si.textureCompression;
                di.SaveAndReimport();
                // ...and its place in the 16-bit set: linear without the label reads as data that is no colour (TexDecodeAudit)
                bool in16 = ReleaseBudget.HasPsx16Label(AssetDatabase.AssetPathToGUID(roadTex));
                if (in16 != ReleaseBudget.HasPsx16Label(AssetDatabase.AssetPathToGUID(outPath))) ReleaseBudget.SetPsx16Label(outPath, in16);
            }
            return outPath;
        }

        /// <summary>One light over the parts of a slope: vertices at one point share the mean of their normals.</summary>
        static void SmoothSeams(Mesh m)
        {
            var v = m.vertices; var n = m.normals; var sum = new Dictionary<Vector3, Vector3>();
            for (int i = 0; i < v.Length; i++) { sum.TryGetValue(v[i], out var q); sum[v[i]] = q + n[i]; }
            for (int i = 0; i < v.Length; i++) { var q = sum[v[i]]; if (q.sqrMagnitude > 1e-6f) n[i] = q.normalized; }
            m.normals = n; EditorUtility.SetDirty(m);
        }

        static Mesh SideMesh(string name, SideBuf b)
        {
            var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.SetVertices(b.v); m.SetUVs(0, b.uv); m.SetTriangles(b.t, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            SaveMesh(m, name);
            return m;
        }

        static GameObject SideGO(Transform parent, string name, int layer, params (SideBuf b, Material m)[] parts)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var subs = new List<List<int>>(); var mats = new List<Material>();
            List<Vector4> say = null;
            foreach (var (b, m) in parts)
            {
                if (b.t.Count == 0) continue;
                int o = v.Count;
                v.AddRange(b.v); uv.AddRange(b.uv);
                if (b.say != null) { say = say ?? new List<Vector4>(); while (say.Count < o) say.Add(Vector4.zero); say.AddRange(b.say); }
                var t = new List<int>(b.t.Count);
                foreach (int i in b.t) t.Add(i + o);
                subs.Add(t); mats.Add(m);
            }
            var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            if (say != null) while (say.Count < v.Count) say.Add(Vector4.zero);
            mesh.SetVertices(v); mesh.SetUVs(0, uv); if (say != null) mesh.SetUVs(2, say); mesh.subMeshCount = subs.Count;
            for (int k = 0; k < subs.Count; k++) mesh.SetTriangles(subs[k], k);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            SaveMesh(mesh, name);
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.layer = layer;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = mats.ToArray();
            go.isStatic = true;
            return go;
        }

        // ------------------------------------------------------------------ signs
        const string SideSignPng = Root + "/Art/StageSigns/side_signs.png", SideSignJson = Root + "/Art/StageSigns/side_signs.json";
        [Serializable] class SideSignSheet { public string[] names; public float[] uv; public float[] aspect; }

        /// <summary>STOP signs, street-name blades and the race's own corner arrows, one mesh. The faces are drawn by
        /// tools/roads/side_signs.py from the names in every stage's side-road file.</summary>
        static int BuildSideSigns(List<Vector3> pts, Transform parent, float half)
        {
            string jp = ProjectRootPath(SideSignJson);
            if (!File.Exists(jp)) return 0;
            var sheet = JsonUtility.FromJson<SideSignSheet>(File.ReadAllText(jp));
            var uv = new Dictionary<string, (Rect r, float a)>();
            for (int i = 0; i < sheet.names.Length; i++)
                uv[sheet.names[i]] = (new Rect(sheet.uv[4 * i], sheet.uv[4 * i + 1], sheet.uv[4 * i + 2], sheet.uv[4 * i + 3]), sheet.aspect[i]);
            var face = new SideBuf(); var metal = new SideBuf();
            int count = 0;
            void Face(string key, Vector3 at, Vector3 facing, float h, bool back)
            {
                if (!uv.TryGetValue(key, out var q)) return;
                facing.y = 0f; facing.Normalize();
                float w = h * q.a;
                Vector3 right = Vector3.Cross(Vector3.up, facing), up = Vector3.up * h;
                // seen from the front, the viewer's left is the sign's own right
                Vector3 L = at + right * (w * 0.5f) + facing * 0.02f, Rr = at - right * (w * 0.5f) + facing * 0.02f;
                int a = face.Add(L, q.r.xMin, q.r.yMin); face.Add(Rr, q.r.xMax, q.r.yMin); face.Add(L + up, q.r.xMin, q.r.yMax); face.Add(Rr + up, q.r.xMax, q.r.yMax);
                face.t.AddRange(new[] { a, a + 2, a + 1, a + 1, a + 2, a + 3 });
                if (!back) return;
                Vector3 bk = facing * -0.03f;
                int b = metal.Add(L + bk, 0f, 0f); metal.Add(Rr + bk, 1f, 0f); metal.Add(L + up + bk, 0f, 1f); metal.Add(Rr + up + bk, 1f, 1f);
                metal.t.AddRange(new[] { b, b + 1, b + 2, b + 1, b + 3, b + 2 });
            }
            void Post(Vector3 foot, float h)
            {
                Vector3 x = Vector3.right * 0.035f, z = Vector3.forward * 0.035f, lo = Vector3.up * -0.4f, hi = Vector3.up * h;
                var c = new[] { -x - z, x - z, x + z, -x + z };
                for (int k = 0; k < 4; k++)
                {
                    Vector3 c0 = foot + c[k], c1 = foot + c[(k + 1) % 4];
                    int a = metal.Add(c0 + lo, 0f, 0f); metal.Add(c1 + lo, 0.1f, 0f); metal.Add(c0 + hi, 0f, h); metal.Add(c1 + hi, 0.1f, h);
                    metal.t.AddRange(new[] { a, a + 2, a + 1, a + 1, a + 2, a + 3 });
                }
            }
            foreach (var sr in sideRoads)
            {
                var R = sr.r; string nm = sr.Name;
                for (int end = 0; end < (R.cont != 0 ? 0 : sr.joined ? 2 : 1); end++)
                {
                    // the post: on the right of a driver coming in, 2.4 m or more from the race road's edge
                    int q = end == 0 ? 0 : sr.Count - 1, step = end == 0 ? 1 : -1;
                    Vector3 foot = Vector3.zero, outw = Vector3.zero; bool ok = false;
                    for (int tries = 0; tries < 24 && !ok; tries++, q += step)
                    {
                        if (q < 0 || q >= sr.Count) break;
                        outw = new Vector3(-sr.n[q].z, 0f, sr.n[q].x) * step;                       // the way out from the race road
                        foot = sr.c[q] - new Vector3(outw.z, 0f, -outw.x) * (SideHalf(sr, q) + 0.9f);
                        ok = !StageCorridor(foot.x, foot.z, half + 2.4f, out _)
                             && (!SideNear(foot.x, foot.z, 12f, out var on, out _, out float lat, out _) || Mathf.Abs(lat) > on.r.w * 0.5f + 0.5f);
                    }
                    if (!ok) continue;
                    bool stop = R.stop == 1 && sr.Public && R.through == 0;
                    if (!stop && (string.IsNullOrEmpty(nm) || !sr.Public)) continue;
                    foot.y = DrapeY(foot.x, foot.z);
                    Post(foot, stop ? 3.05f : 2.5f);
                    if (stop)
                    {
                        Face("#stop", foot + Vector3.up * 2.1f, outw, 0.76f, false);
                        Face("#stopback", foot + Vector3.up * 2.1f, -outw, 0.76f, false);
                        count++;
                    }
                    if (string.IsNullOrEmpty(nm)) continue;
                    Vector3 side = new Vector3(outw.z, 0f, -outw.x), at = foot + Vector3.up * (stop ? 2.9f : 2.3f);
                    Face(nm, at, side, 0.23f, false); Face(nm, at, -side, 0.23f, false);
                    count++;
                }
                // THE WAY THE RACE GOES: the road runs straight on where the race turns off it - the large arrow on the
                // outside of the corner, one for each way round
                if (R.through != 1) continue;
                for (int dir = -1; dir <= 1; dir += 2)
                {
                    int n = pts.Count, i0 = Mathf.RoundToInt(R.st / Spacing);
                    Vector3 inn = pts[WrapIdx(i0 - dir * 3, n)] - pts[WrapIdx(i0 - dir * 10, n)], outg = pts[WrapIdx(i0 + dir * 10, n)] - pts[WrapIdx(i0 + dir * 3, n)];
                    inn.y = outg.y = 0f; inn.Normalize(); outg.Normalize();
                    float turn = inn.z * outg.x - inn.x * outg.z;                              // + to the right
                    if (Mathf.Abs(turn) < 0.4f) continue;
                    for (int o = 0; o <= 8; o++)
                    {
                        int i = WrapIdx(i0 + dir * o, n);
                        Vector3 rt = RightAt(pts, i) * dir, foot = pts[i] - rt * (Mathf.Sign(turn) * (half + 3.0f));
                        if (SideRoadKeepOut(foot.x, foot.z) || StageCorridor(foot.x, foot.z, half + 1.5f, out RoadFoot _)
                            || StageRowWalled(SideIx(-Mathf.Sign(turn) * dir), i)) continue;
                        foot.y = DrapeY(foot.x, foot.z);
                        Vector3 ac = Vector3.Cross(Vector3.up, inn) * 0.45f;
                        Post(foot + ac, 2.1f); Post(foot - ac, 2.1f);
                        Face(turn > 0f ? "#arrowR" : "#arrowL", foot + Vector3.up * 1.5f, -inn, 0.61f, true);
                        count++;
                        break;
                    }
                }
            }
            if (face.t.Count == 0) return 0;
            var fm = MakeMat("StageSideSigns", SideSignPng, cutoff: 0.5f);
            var mm = MakeMat("StageSidePosts", Root + "/Art/Buildings/Textures/ConcreteBare.png", tint: new Color(0.62f, 0.64f, 0.66f));
            SideGO(parent, "SideSigns", 0, (face, fm), (metal, mm));
            return count;
        }
    }
}
