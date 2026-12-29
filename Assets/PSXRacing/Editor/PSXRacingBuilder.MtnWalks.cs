using System;
using System.Collections.Generic;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE MOUNTAIN TOWN'S SIDEWALKS AND LAWN EDGES (bldgmtn, 2026-12-21 night). TOWN 3 only (PSX_STAGETOWN3=0: as before).
    ///
    /// THE FAULT: the sidewalk was laid panel by panel wherever the 3 m keep-out mask was free, and that mask holds 6 m round every building:
    /// so the walk stopped before each row of shops and went on in the empty stretch between two rows - short loose slabs leading nowhere.
    /// Now a sidewalk runs along the street from door to door or is not there: past every shop front (narrowed where a shop's own board
    /// walk comes to the kerb: that is the walk there), open only for side roads and lots, begun and ended at a shop; a stretch that does
    /// not join two fronts is not laid, unless it runs on for 100 m or more (the beach and the lake front). Between the walk and a shop's step the forecourt is paved, or, where it is
    /// deep, crossed by a path to the door.
    ///
    /// The mown grass: a patch under 0.05 ha is left to the ground, and a lawn's edge is an uneven line and not the 3 m cells' straight cuts.
    /// </summary>
    public static partial class PSXRacingBuilder
    {
        class T3Front { public Vector3 a, c, outN; public float deck, st; public int side; public Vector3[] ring; }
        static readonly List<T3Front> t3wFronts = new List<T3Front>();
        /// <summary>Everything a walk may not run into: footprints, and the board walks and porches before them.</summary>
        static readonly List<Vector3[]> t3wSolid = new List<Vector3[]>();
        /// <summary>Forecourts laid (no lawn over them).</summary>
        static readonly List<Vector3[]> t3wPaved = new List<Vector3[]>();

        static readonly System.Text.StringBuilder t3wDebug = new System.Text.StringBuilder();
        /// <summary>Where cast steps come down: nothing stands before them.</summary>
        static readonly List<Vector3> t3wSteps = new List<Vector3>();
        /// <summary>The foot of every flight of steps: where, along the wall, the way out, how wide.</summary>
        static readonly List<(Vector3 p, Vector3 dir, Vector3 outN, float w)> t3wDoors = new List<(Vector3, Vector3, Vector3, float)>();
        /// <summary>Every piece of sidewalk laid (its four corners).</summary>
        static readonly List<Vector3[]> t3wWalk = new List<Vector3[]>();
        /// <summary>
        /// A concrete path from the foot of a door's steps to the sidewalk (it ends at the walk's edge, at the walk's height) or, where none runs, to the
        /// road's gravel edge (21 m at most, on ground one can walk on, never over water or a road). It lies on the ground: a little of the ground's own
        /// cross slope in it, its sides down into the soil wherever that falls away, a face at its end.
        /// (12-23: it was laid level at its higher side with sides 22 cm deep and no end: on a slope a ramp that ended in the air, 6440 m right.)
        /// </summary>
        static int T3DoorPaths(TownBuf buf)
        {
            float halfW = RoadWidth * 0.5f; int made = 0, steep = 0, lost = 0, flights = 0; const float Lift = 0.05f, Slab = 4.5f;
            // (a path ends at the edge of the gravel shoulder; one that would be too steep so runs on over the gravel to a metre from the pavement)
            foreach (var d in t3wDoors) for (int go = 0; go < 2; go++)
            {
                float foot = go == 0 ? 1.8f : 1.0f;
                Vector3 o = Flat3(d.outN).normalized, a = Flat3(d.dir).normalized, p0 = Flat3(d.p); float hw = Mathf.Clamp(d.w * 0.5f + 0.1f, 0.6f, 1.0f); if (!StageCorridor(d.p.x, d.p.z, halfW + 18f, out RoadFoot f0)) continue;
                Vector3 c0 = Vector3.Lerp(stageWp[f0.s0], stageWp[f0.s1], f0.t), to = Flat3(c0 - d.p); if (Vector3.Dot(to.normalized, o) < 0.55f) continue;   // a side door has its yard
                var near = new List<Vector3[]>(); foreach (var l in new[] { t3wWalk, t3wPaved }) foreach (var r in l) foreach (var v in r) if ((Flat3(v) - p0).sqrMagnitude < 22f * 22f) { near.Add(r); break; }
                // where its two sides and its middle end
                var end = new float[3]; var walk = new bool[3]; bool ok = true; int nw = 0; float tw = 0f; string stop = "";
                for (int c = 0; c < 3 && ok; c++)
                {
                    ok = false;
                    stop = "none in 21 m"; for (float t = 0.05f; t < 21f; t += 0.08f)
                    {
                        Vector3 m = p0 + a * ((c - 1) * hw) + o * t; if (!StageCorridor(m.x, m.z, halfW + 24f, out RoadFoot f)) break;
                        if (T3wIn(near, m.x, m.z)) { ok = walk[c] = true; end[c] = t; nw++; tw += t; break; }
                        if (f.d < halfW + foot) { ok = true; end[c] = t; break; }   // (the edge of the gravel shoulder)
                        if (OnWorldRoad(m.x, m.z, 0.06f, true)) { ok = true; end[c] = t; break; }   // (a side road or a lot is a way out too)
                        if ((WorldKeepBits(m.x, m.z) & 1) != 0) { stop = $"water {t:0.0} m out"; break; }
                    }
                }
                if (!ok) { if (go == 0) continue; lost++; t3wDebug.Append($"\n[path {f0.station * Spacing:0} {(f0.side < 0 ? "L" : "R")}: no way out, {stop}]"); continue; }
                if (nw > 0) for (int c = 0; c < 3; c++) if (!walk[c]) end[c] = tw / nw;   // (beside the walk's own end: straight across)
                float far = Mathf.Max(end[0], Mathf.Max(end[1], end[2])); if (Mathf.Min(end[0], Mathf.Min(end[1], end[2])) < 0.5f) continue;   // (the steps stand on pavement)
                float mn = Mathf.Min(end[0], Mathf.Min(end[1], end[2])); bool skew = far - mn > 0.2f;   // (its rows are square to it; only the last one follows the street's edge)
                int N = Mathf.Max(2, Mathf.CeilToInt((skew ? mn : far) / 0.6f)) + (skew ? 1 : 0); var g = new Vector3[N + 1, 3]; var u = new float[N + 1, 3]; var soil = new float[N + 1, 3];
                for (int k = 0; k <= N; k++)
                {
                    bool last = k == N; float s = k / (float)N; var h = new float[3];
                    for (int c = 0; c < 3; c++)
                    {
                        float t = !skew ? Mathf.Lerp(0.05f, end[c] + (last && nw > 0 ? 0.05f : 0f), s) : last ? end[c] + (nw > 0 ? 0.05f : 0f) : Mathf.Lerp(0.05f, mn, k / (float)(N - 1)); Vector3 v = p0 + a * ((c - 1) * hw) + o * t; h[c] = v.y = DrapeY(v.x, v.z); g[k, c] = v; u[k, c] = t / Slab; soil[k, c] = v.y;
                        // (over what stands between two rows)
                        if (!last) { Vector3 b = v + o * 0.3f; h[c] = Mathf.Max(h[c], (h[c] + DrapeY(b.x, b.z)) * 0.5f); }
                    }
                    float tilt = Mathf.Clamp((h[2] - h[0]) / (2f * hw), -0.07f, 0.07f), y = Mathf.Max(h[1], Mathf.Max(h[0] + tilt * hw, h[2] - tilt * hw)) + Lift;
                    for (int c = 0; c < 3; c++) g[k, c].y = !last ? y + tilt * (c - 1) * hw : nw > 0 ? h[c] + Lift - 0.004f : h[c] + 0.02f;
                }
                // over the crest of a bank between two rows
                for (int pass = 0; pass < 2; pass++) for (int k = 0; k < N; k++) for (int c = 0; c < 3; c++) for (int q = 1; q < 4; q++)
                        {
                            Vector3 v = Vector3.Lerp(g[k, c], g[k + 1, c], q * 0.25f); float up = Mathf.Min(0.5f, DrapeY(v.x, v.z) + 0.03f - v.y); if (up <= 0f) continue;
                            if (k > 0) g[k, c].y += up; if (k + 1 < N) g[k + 1, c].y += up;
                        }
                // on its way down to the road it never climbs again: level to the crest of the bank, and then down
                for (int c = 0; c < 3; c++) if (g[0, c].y > g[N, c].y) for (int k = N - 1; k > 0; k--) if (g[k + 1, c].y <= g[0, c].y + 0.03f) g[k, c].y = Mathf.Max(g[k, c].y, g[k + 1, c].y);
                // no steeper than a flight of steps (0.62): where the ground falls faster the flight stands over it
                float dt = Mathf.Max(0.05f, skew ? mn / (N - 1) : end[1] / N); bool stairs = false; for (int k = 1; k <= N; k++) stairs |= Mathf.Abs(g[k, 1].y - g[k - 1, 1].y) > 0.24f * dt;
                if (stairs) for (int k = 0; k < N; k++) { float y = Mathf.Max(g[k, 0].y, Mathf.Max(g[k, 1].y, g[k, 2].y)); g[k, 0].y = g[k, 1].y = g[k, 2].y = y; }
                for (int c = 0; c < 3 && ok; c++)
                {
                    float y0 = g[0, c].y, yN = g[N, c].y; for (int k = 1; k <= N; k++) g[k, c].y = Mathf.Max(g[k, c].y, g[k - 1, c].y - 0.62f * dt); for (int k = N - 1; k >= 0; k--) g[k, c].y = Mathf.Max(g[k, c].y, g[k + 1, c].y - 0.62f * dt);
                    if (g[N, c].y > yN + 0.03f || g[0, c].y > y0 + 0.12f) ok = false; for (int k = 0; k <= N; k++) if (g[k, c].y - soil[k, c] > 1.1f) ok = false;
                }
                if (!ok) { if (go == 0) continue; steep++; t3wDebug.Append($"\n[path {f0.station * Spacing:0} {(f0.side < 0 ? "L" : "R")}: too steep, {far:0.0} m,"); for (int k = 0; k <= N; k++) t3wDebug.Append($" {g[k, 1].y:0.00}"); t3wDebug.Append("]"); continue; }
                for (int k = 1; k < N; k++) if (Mathf.Abs(g[k + 1, 1].y - g[k - 1, 1].y) < 0.24f * dt) for (int c = 0; c < 3; c++) g[k, c].y = Mathf.Max(g[k, c].y, (g[k - 1, c].y + g[k + 1, c].y) * 0.5f - 0.02f);   // (no hollows a hand deep)
                Vector2 T(int k, int c) => new Vector2(u[k, c], c * hw / Slab);
                for (int k = 0; k < N; k++)
                {
                    float fall = g[k, 1].y - g[k + 1, 1].y; if (Mathf.Abs(fall) > 0.24f * dt)
                    {
                        // steps: level treads, their risers, their two sides
                        // (12-23: solid, a slope for the wheels)
                        { Vector3 m0 = g[k, 1], d3 = Flat3(g[k + 1, 1] - g[k, 1]); float r3 = d3.magnitude; if (r3 > 0.05f) MkWedge(t3wHitV, t3wHitT, m0, Vector3.Cross(Vector3.up, d3 / r3), d3 / r3, hw, g[k, 1].y - 0.02f, g[k + 1, 1].y - 0.02f, r3, Mathf.Min(soil[k, 1], soil[k + 1, 1]) - 0.4f); }
                        int nr = Mathf.Max(1, Mathf.CeilToInt(Mathf.Abs(fall) / 0.175f)); flights++; Vector2 U0(float x, float y) => new Vector2(0.05f + x / Slab, 0.05f + y / Slab);
                        for (int q = 0; q < nr; q++)
                        {
                            float s0 = q / (float)nr, s1 = (q + 1) / (float)nr; Vector3 P(int c, float x, float at) { Vector3 v = Vector3.Lerp(g[k, c], g[k + 1, c], x); v.y = Mathf.Lerp(g[k, c].y, g[k + 1, c].y, at); return v; }
                            float hi = fall > 0f ? s0 : s1, lo = fall > 0f ? s1 : s0, edge = fall > 0f ? s1 : s0; Vector3 a0 = P(0, s0, hi), a1 = P(2, s0, hi), b0 = P(0, s1, hi), b1 = P(2, s1, hi), e0 = P(0, edge, hi), e1 = P(2, edge, hi), f0a = P(0, edge, lo), f1a = P(2, edge, lo); float run = Vector3.Distance(Flat3(g[k, 1]), Flat3(g[k + 1, 1])) / nr;
                            MkQuad(buf, "concrete", a0, a1, b1, b0, U0(0, 0), U0(0, 2f * hw), U0(run, 2f * hw), U0(run, 0), Vector3.up);
                            MkQuad(buf, "concrete", f0a, e0, e1, f1a, U0(0, 0), U0(0.17f, 0), U0(0.17f, 2f * hw), U0(0, 2f * hw), fall > 0f ? o : -o);
                            foreach (int c in new[] { 0, 2 })
                            {
                                Vector3 A = c == 0 ? a0 : a1, B = c == 0 ? b0 : b1; float gA = Mathf.Lerp(soil[k, c], soil[k + 1, c], s0) - 0.12f, gB = Mathf.Lerp(soil[k, c], soil[k + 1, c], s1) - 0.12f;
                                MkQuad(buf, "concrete", new Vector3(A.x, Mathf.Min(A.y - 0.1f, gA), A.z), A, B, new Vector3(B.x, Mathf.Min(B.y - 0.1f, gB), B.z), U0(0, Mathf.Max(0.1f, A.y - gA)), U0(0, 0), U0(run, 0), U0(run, Mathf.Max(0.1f, B.y - gB)), c == 0 ? -a : a);
                            }
                        }
                        continue;
                    }
                    for (int c = 0; c < 2; c++) MkQuad(buf, "concrete", g[k, c], g[k, c + 1], g[k + 1, c + 1], g[k + 1, c], T(k, c), T(k, c + 1), T(k + 1, c + 1), T(k + 1, c), Vector3.up);   // (the joints run across the path: U along it)
                    foreach (int c in new[] { 0, 2 })
                    {
                        Vector3 A = g[k, c], B = g[k + 1, c], A1 = new Vector3(A.x, Mathf.Min(A.y - 0.12f, soil[k, c] - 0.1f), A.z), B1 = new Vector3(B.x, Mathf.Min(B.y - 0.12f, soil[k + 1, c] - 0.1f), B.z);
                        MkQuad(buf, "concrete", A1, A, B, B1, new Vector2(u[k, c], 0.5f + (A.y - A1.y) / Slab), new Vector2(u[k, c], 0.5f), new Vector2(u[k + 1, c], 0.5f), new Vector2(u[k + 1, c], 0.5f + (B.y - B1.y) / Slab), c == 0 ? -a : a);
                    }
                }
                if (nw == 0) for (int c = 0; c < 2; c++) { Vector3 A = g[N, c], B = g[N, c + 1], dn = Vector3.up * 0.2f; MkQuad(buf, "concrete", A - dn, A, B, B - dn, new Vector2(0.05f, 0.55f), new Vector2(0.05f, 0.5f), new Vector2(0.05f + hw / Slab, 0.5f), new Vector2(0.05f + hw / Slab, 0.55f), o); }
                t3wPaved.Add(new[] { g[0, 0], g[N, 0], g[N, 2], g[0, 2] }); made++; break;
            }
            t3wPathNote = $" ({flights} pieces of steps in them, {steep} too steep, {lost} with no way out)"; return made;
        }
        static string t3wPathNote = "";
        /// <summary>The benches, boards and bins, a mesh each 300 m or so, in the blocks' own materials.</summary>
        static readonly Dictionary<int, TownBuf> t3wThings = new Dictionary<int, TownBuf>();
        static readonly List<Vector3> t3wHitV = new List<Vector3>(); static readonly List<int> t3wHitT = new List<int>();
        static void T3wEmitThings(Transform parent)
        {
            if (t3wThings.Count == 0) return;
            if (mkModels != null && mkModels.Count > 0) MkMerge(t3wThings, new Dictionary<int, TownBuf>());
            foreach (var kv in t3wThings) { if (TnOn) { TnSplit(kv.Value); if (mkModels != null && mkModels.Count > 0) MkOneColour(kv.Value); } TownEmit(kv.Value, "StreetThings_" + kv.Key, parent); }
            t3wThings.Clear();
            // (12-23) and what a car meets of them (it drove through a bench)
            TownCollider(t3wHitV, t3wHitT, "StreetThings", parent, SolidLayer); t3wHitV.Clear(); t3wHitT.Clear();
        }
        static void T3wReset() { t3wGrid = null; TnReset(); t3wThingAt.Clear(); t3wDoors.Clear(); t3lawnY.Clear(); t3wThings.Clear(); t3wSteps.Clear(); t3wFronts.Clear(); t3wSolid.Clear(); t3wPaved.Clear(); t3wWalk.Clear(); }
        static void T3wSolid(List<Vector3> ring) => t3wSolid.Add(ring.ToArray());
        /// <summary>A shop's street front: its wall from a to c, and how far its board walk or porch comes out of it.</summary>
        static void T3wFront(List<Vector3> ring, Vector3 a, Vector3 c, Vector3 outN, float deck, float st, int side, bool shop)
        {
            if (deck > 0.05f) t3wSolid.Add(new[] { a, a + outN * deck, c + outN * deck, c });
            if (shop) t3wFronts.Add(new T3Front { a = a, c = c, outN = outN, deck = deck, st = st, side = side, ring = ring.ToArray() });
        }
        // ---- NOTHING GROWS THROUGH THE CONCRETE (12-23: a fern and branches through a flight of steps at 11450 m right, a boulder half on the
        // sidewalk at 7250 m right: the forest's 3 m keep-out cells know the houses, not the walks). Built when the town and the side roads stand,
        // before the stones are seated and the forest is planted.
        static Dictionary<long, List<Vector3[]>> t3wGrid; static int t3wPlantsOut;
        static long T3wKey(int x, int z) => ((long)x << 32) ^ (uint)z;
        static void T3wPlantsBuild()
        {
            t3wGrid = null; t3wPlantsOut = 0; if (t3wWalk.Count + t3wPaved.Count == 0) return;
            t3wGrid = new Dictionary<long, List<Vector3[]>>(); int stones = 0;
            foreach (var l in new[] { t3wWalk, t3wPaved }) foreach (var r in l)
            {
                float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue; foreach (var v in r) { x0 = Mathf.Min(x0, v.x); x1 = Mathf.Max(x1, v.x); z0 = Mathf.Min(z0, v.z); z1 = Mathf.Max(z1, v.z); }
                for (int x = Mathf.FloorToInt((x0 - 2f) / 6f); x <= Mathf.FloorToInt((x1 + 2f) / 6f); x++) for (int z = Mathf.FloorToInt((z0 - 2f) / 6f); z <= Mathf.FloorToInt((z1 + 2f) / 6f); z++)
                { long k = T3wKey(x, z); if (!t3wGrid.TryGetValue(k, out var q)) t3wGrid[k] = q = new List<Vector3[]>(); q.Add(r); }
            }
            for (int i = cliffPlaces.Count - 1; i >= 0; i--)
            {
                var c = cliffPlaces[i]; if (c.r <= 0f || !T3wOnWalk(c.pos.x, c.pos.z, Mathf.Min(2f, c.r * 0.8f))) continue;
                if (c.solid != null) UnityEngine.Object.DestroyImmediate(c.solid); cliffPlaces.RemoveAt(i); stones++;
            }
            Log($"Stage world walks (TOWN 3), kept clear: {t3wWalk.Count + t3wPaved.Count} pieces of concrete, {stones} stones that lay on them left out.");
        }
        /// <summary>Is there concrete of the town's within <paramref name="m"/> metres (2 at most) of a point?</summary>
        static bool T3wOnWalk(float x, float z, float m)
        {
            if (t3wGrid == null || !t3wGrid.TryGetValue(T3wKey(Mathf.FloorToInt(x / 6f), Mathf.FloorToInt(z / 6f)), out var l)) return false;
            foreach (var r in l)
            {
                if (MsInRing(r, x, z)) return true;
                for (int i = 0, j = r.Length - 1; i < r.Length; j = i++)
                {
                    float ex = r[i].x - r[j].x, ez = r[i].z - r[j].z, t = Mathf.Clamp01(((x - r[j].x) * ex + (z - r[j].z) * ez) / Mathf.Max(1e-6f, ex * ex + ez * ez)), dx = r[j].x + ex * t - x, dz = r[j].z + ez * t - z;
                    if (dx * dx + dz * dz < m * m) return true;
                }
            }
            return false;
        }

        static bool T3wIn(List<Vector3[]> l, float x, float z) { foreach (var r in l) if (MsInRing(r, x, z)) return true; return false; }

        /// <summary>The sidewalks of the town's street fronts (metres from-to along the route), and the forecourts.</summary>
        static string Town3Walks(List<Vector3> pts, TownBuf buf, (float, float)[] zones)
        {
            float halfW = RoadWidth * 0.5f, e0 = halfW + 0.95f, e1 = halfW + 2.75f;
            // (12-22) one repeat of the slab texture is three slabs of 1.5 m with their joints across U: U runs along the walk (it ran across it:
            // two joints the whole length of a street, like boards)
            const float Lift = 0.05f, Slab = 4.5f; const int Sub = 2;
            int runs = 0, panels = 0, dropped = 0, courts = 0, things = 0; float metres = 0f;
            foreach (float side in new[] { -1f, 1f })
            {
                int n = pts.Count; var walkOut = new float[n]; var walkAl = new float[n];
                foreach (var (from, to) in zones)
                {
                    int a = StationAt(from), z = StationAt(to), m = z - a; if (m < 3) continue;
                    // each panel: 0 no walk here, 1 a walk (its outer edge), 2 a shop's own board walk is the walk, 3 a side road or a lot's mouth
                    var state = new int[m]; var wide = new float[m]; var door = new int[m];
                    Vector3 At(float s, float e) { int i = Mathf.Clamp(Mathf.FloorToInt(s), 0, n - 2); float t = Mathf.Clamp01(s - i); return Vector3.Lerp(pts[i] + RightAt(pts, i) * (side * e), pts[i + 1] + RightAt(pts, i + 1) * (side * e), t); }
                    for (int k = 0; k < m; k++)
                    {
                        int i = a + k; wide[k] = e1;
                        if (WideStation(i) || WideStation(i + 1)) continue;   // (mtnroads) the laid road brings its own walks
                        if (WalledNear(i, side, 1) || BridgeAt(i * Spacing) > 0f || BridgeAt((i + 1) * Spacing) > 0f) continue;
                        bool road = false, solid = false; float reach = e1;
                        for (int q = 0; q <= 4 && !road; q++)
                        {
                            Vector3 p = At(i + q * 0.25f, (e0 + e1) * 0.5f); if (OnWorldRoad(p.x, p.z, 0.4f) || (WorldKeepBits(p.x, p.z) & 1) != 0) road = true;
                            for (float e = e0; e <= e1 + 0.11f; e += 0.15f) { Vector3 r = At(i + q * 0.25f, e); if (T3wIn(t3wSolid, r.x, r.z)) { reach = Mathf.Min(reach, e - 0.12f); solid = true; break; } }
                        }
                        if (road) { state[k] = 3; continue; }
                        if (solid && reach - e0 < 0.85f) { state[k] = 2; continue; }
                        // the shoulder falls away: no walk
                        Vector3 h0 = At(i + 0.5f, e0), h1 = At(i + 0.5f, reach); if (Mathf.Abs(DrapeY(h0.x, h0.z) - DrapeY(h1.x, h1.z)) > 0.5f) continue;
                        state[k] = 1; wide[k] = reach;
                    }
                    for (int k = 0; k < m; k++) { if (k % 50 == 0) t3wDebug.Append($"\n{(side < 0 ? "L" : "R")} {(a + k) * Spacing:0} "); t3wDebug.Append(state[k]); }
                    // the doors: every shop front within 15 m of the road's edge on this side
                    int id = 0;
                    foreach (var f in t3wFronts)
                    {
                        id++; float lo = float.MaxValue, hi = float.MinValue; bool near = false;
                        for (int q = 0; q <= 4; q++)
                        {
                            Vector3 p = Vector3.Lerp(f.a, f.c, q / 4f) + f.outN * f.deck; if (!StageCorridor(p.x, p.z, halfW + 15f, out RoadFoot rf)) continue;
                            Vector3 r = At(rf.station, halfW + 1f), l = At(rf.station, -halfW - 1f); if ((r - p).sqrMagnitude > (l - p).sqrMagnitude) continue;   // the other side of the street
                            near = true; lo = Mathf.Min(lo, rf.station); hi = Mathf.Max(hi, rf.station);
                        }
                        if (!near) continue;
                        for (int k = Mathf.Max(0, Mathf.FloorToInt(lo) - a); k <= Mathf.Min(m - 1, Mathf.FloorToInt(hi) - a); k++) if (door[k] == 0) door[k] = id;
                    }
                    // stretches: walk or board walk, over side roads and lots (their corners with them) up to 28 m wide
                    int gapMax = Mathf.CeilToInt(28f / Spacing);
                    for (int k = 0; k < m;)
                    {
                        if (state[k] != 1 && state[k] != 2) { k++; continue; }
                        int k0 = k, last = k, gap = 0;
                        for (; k < m; k++) { if (state[k] == 1 || state[k] == 2) { last = k; gap = 0; } else if (state[k] == 3 && ++gap <= gapMax) { } else break; }
                        // from the first door to the last, and two fronts at least
                        int d0 = -1, d1 = -1; var seen = new HashSet<int>();
                        for (int q = k0; q <= last; q++) if (door[q] != 0) { if (d0 < 0) d0 = q; d1 = q; seen.Add(door[q]); }
                        // (the walk along the beach and the lake: no doors, but 100 m and more without a break - it runs its whole length)
                        if (seen.Count < 2) { if ((last - k0 + 1) * Spacing < 100f) { dropped++; continue; } d0 = k0; d1 = last; }
                        d0 = Mathf.Max(k0, d0 - 1); d1 = Mathf.Min(last, d1 + 1);
                        // a piece between two openings shorter than two panels, with no door on it, is one of the loose slabs again
                        for (int q = d0; q <= d1;)
                        {
                            if (state[q] != 1) { q++; continue; }
                            int s0 = q; while (q <= d1 && state[q] == 1) q++;
                            bool hasDoor = false; for (int r = s0; r < q; r++) hasDoor |= door[r] != 0;
                            if (q - s0 < 3 && !hasDoor) for (int r = s0; r < q; r++) state[r] = 3;
                        }
                        runs++;
                        void Stub(int i, float ta, float tb, float wd, float v, float PL, bool capA, bool capB)
                        {
                            Vector3 Pt(float t, float e) { Vector3 p = At(i + t, e); p.y = DrapeY(p.x, p.z) + Lift; return p; }
                            Vector3 A = Pt(ta, e0), B = Pt(tb, e0), C = Pt(tb, wd), D = Pt(ta, wd), outW = D - A, fw = B - A; t3wWalk.Add(new[] { A, B, C, D }); outW.y = fw.y = 0f; outW.Normalize(); fw.Normalize(); float vA = v + PL * ta / Slab, vB = v + PL * tb / Slab, wu = (wd - e0) / Slab;
                            MkQuad(buf, "concrete", A, B, C, D, new Vector2(vA, 0), new Vector2(vB, 0), new Vector2(vB, wu), new Vector2(vA, wu), Vector3.up);
                            void Rim(Vector3 p, Vector3 r, Vector3 want, float u0 = 0.02f) { Vector3 dn = Vector3.up * 0.22f; float l = Vector3.Distance(p, r) / Slab; MkQuad(buf, "concrete", p - dn, p, r, r - dn, new Vector2(u0, 0.55f), new Vector2(u0, 0.5f), new Vector2(u0 + l, 0.5f), new Vector2(u0 + l, 0.55f), want); }
                            Rim(A, B, -outW, vA); Rim(D, C, outW, vA); if (capA) Rim(A, D, -fw); if (capB) Rim(B, C, fw); metres += PL * (tb - ta);
                        }
                        float along = 0f;
                        { float al = 0f; for (int i = a + d0; i <= Mathf.Min(n - 2, a + d1 + 5); i++) { walkAl[i] = al; al += Vector3.Distance(pts[i], pts[i + 1]); } al = 0f; for (int i = a + d0 - 1; i >= Mathf.Max(0, a + d0 - 5); i--) { al -= Vector3.Distance(pts[i], pts[i + 1]); walkAl[i] = al; } }
                        for (int q = d0; q <= d1; q++)
                        {
                            int i = a + q; along += Vector3.Distance(pts[i], pts[i + 1]);
                            // a side road's mouth: the walk beside it runs on to 0.4 m from the road's own edge (the 4 m panels left gaps of up to 16 m)
                            if (state[q] == 3)
                            {
                                bool Free(float t) { for (float e = e0; e <= e1 + 0.05f; e += 0.45f) { Vector3 r = At(i + t, e); if (OnWorldRoad(r.x, r.z, 0.4f) || (WorldKeepBits(r.x, r.z) & 1) != 0 || T3wIn(t3wSolid, r.x, r.z)) return false; } return true; }
                                float PL = Vector3.Distance(pts[i], pts[i + 1]);
                                if (q > d0 && state[q - 1] == 1) { float t = 0f; while (t < 0.96f && Free(t + 0.125f)) t += 0.125f; if (t > 0.1f) Stub(i, 0f, t, wide[q - 1], (along - PL) / Slab, PL, false, true); }
                                if (q < d1 && state[q + 1] == 1) { float t = 1f; while (t > 0.04f && Free(t - 0.125f)) t -= 0.125f; if (t < 0.9f) Stub(i, t, 1f, wide[q + 1], (along - PL) / Slab, PL, true, false); }
                                continue;
                            }
                            if (state[q] != 1) continue;
                            // its outer edge at each end: no further out than either neighbour's, so a narrowing is a taper
                            float wA = q > d0 && state[q - 1] == 1 ? Mathf.Min(wide[q], wide[q - 1]) : wide[q], wB = q < d1 && state[q + 1] == 1 ? Mathf.Min(wide[q], wide[q + 1]) : wide[q];
                            walkOut[i] = Mathf.Min(wA, wB); float L = Vector3.Distance(pts[i], pts[i + 1]); metres += L; panels++;
                            for (int u = 0; u < Sub; u++)
                            {
                                float t0 = u / (float)Sub, t1 = (u + 1) / (float)Sub, x0 = Mathf.Lerp(wA, wB, t0), x1 = Mathf.Lerp(wA, wB, t1), v0 = (along - L + L * t0) / Slab, v1 = (along - L + L * t1) / Slab;
                                Vector3 Pt(float t, float e) { Vector3 p = At(i + t, e); p.y = DrapeY(p.x, p.z) + Lift; return p; }
                                Vector3 A = Pt(t0, e0), B = Pt(t1, e0), C = Pt(t1, x1), D = Pt(t0, x0); t3wWalk.Add(new[] { A, B, C, D }); Vector3 outW = D - A; outW.y = 0f; outW.Normalize(); Vector3 fw = B - A; fw.y = 0f; fw.Normalize();
                                MkQuad(buf, "concrete", A, B, C, D, new Vector2(v0, 0), new Vector2(v1, 0), new Vector2(v1, (x1 - e0) / Slab), new Vector2(v0, (x0 - e0) / Slab), Vector3.up);
                                // it has a thickness: the kerb face, the back edge, the ends
                                Vector3 dn = Vector3.up * 0.22f;
                                void Edge(Vector3 p, Vector3 r, float l, Vector3 want, float w0 = 0.02f) => MkQuad(buf, "concrete", p - dn, p, r, r - dn, new Vector2(w0, 0.55f), new Vector2(w0, 0.5f), new Vector2(w0 + l / Slab, 0.5f), new Vector2(w0 + l / Slab, 0.55f), want);
                                Edge(A, B, L * 0.5f, -outW, v0); Edge(D, C, L * 0.5f, outW, v0);
                                if (u == 0 && (q == d0 || state[q - 1] != 1)) Edge(A, D, x0 - e0, -fw);
                                if (u == Sub - 1 && (q == d1 || state[q + 1] != 1)) Edge(B, C, x1 - e0, fw);
                            }
                        }
                    }
                }
                // the forecourts: from each shop's step to the walk, one shop's into the next one's; a deep one is a path to the door
                var row = new List<(float st, Vector3 p, Vector3 q, Vector3 o)>();   // the step's edge from p to q along the route, the way out o
                foreach (var f in t3wFronts)
                {
                    Vector3 mid = (f.a + f.c) * 0.5f + f.outN * f.deck; if (!StageCorridor(mid.x, mid.z, halfW + 14f, out RoadFoot mf)) continue;
                    int ms = Mathf.Clamp(Mathf.FloorToInt(mf.station), 0, n - 1); Vector3 rm = RightAt(pts, ms) * side; if (Vector3.Dot(mid - pts[ms], rm) < 0f || walkOut[ms] <= 0f) continue;
                    Vector3 fw = Vector3.Cross(rm, Vector3.up) * side, p = f.a + f.outN * (f.deck - 0.05f), q = f.c + f.outN * (f.deck - 0.05f); if (Vector3.Dot(q - p, fw) < 0f) { var t = p; p = q; q = t; }
                    row.Add((mf.station, p, q, f.outN));
                }
                row.Sort((x, y) => x.st.CompareTo(y.st));
                for (int k = 0; k < row.Count; k++)
                {
                    if (Court(row[k].p, row[k].q, row[k].o, false)) { courts++; things += T3StreetThings(t3wThings, row[k].p, row[k].q, row[k].o); }
                    if (k + 1 < row.Count) { float gap = Vector3.Distance(Flat(row[k].q), Flat(row[k + 1].p)); if (gap > 0.15f && gap < 6.5f) Court(row[k].q, row[k + 1].p, (row[k].o + row[k + 1].o).normalized, true); }
                }
                Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
                // the place along the street abreast of a point, on the same lines the walk's own joints lie on
                float Abreast(Vector3 x)
                {
                    if (!StageCorridor(x.x, x.z, halfW + 20f, out RoadFoot w)) return 0f; float lo = w.station - 1.2f, hi = w.station + 1.2f;
                    float G(float s) { int i = Mathf.Clamp(Mathf.FloorToInt(s), 0, n - 2); float t = s - i; Vector3 c = Vector3.LerpUnclamped(pts[i], pts[i + 1], t), r = Vector3.LerpUnclamped(RightAt(pts, i), RightAt(pts, i + 1), t), f = pts[i + 1] - pts[i], e = x - c; float g = e.x * r.z - e.z * r.x; return g * (f.x * r.z - f.z * r.x) >= 0f ? Mathf.Abs(g) : -Mathf.Abs(g); }
                    for (int k = 0; k < 14; k++) { float m = (lo + hi) * 0.5f; if (G(m) > 0f) lo = m; else hi = m; } return (lo + hi) * 0.5f;
                }
                // the concrete from the line p-q out to the walk's back edge; true when something was laid
                bool Court(Vector3 p, Vector3 q, Vector3 o, bool filler)
                {
                    float len = Vector3.Distance(Flat(p), Flat(q)); if (!filler && len < 3f) return false; Vector3 dir = (Flat(q) - Flat(p)) / Mathf.Max(0.01f, len);
                    float Reach(Vector3 at) { for (float t = 0f; t <= 11f; t += 0.2f) { Vector3 x = at + o * t; if (StageCorridor(x.x, x.z, halfW + 16f, out RoadFoot w)) { float wo = walkOut[Mathf.Clamp(Mathf.FloorToInt(w.station), 0, n - 1)]; if (wo > 0f && w.d <= wo + 0.02f) return t; } } return -1f; }
                    float deep = Reach((p + q) * 0.5f); if (deep < 0.25f || deep > 9f) return false;
                    if (deep > 4.8f)
                    {
                        if (filler) return false; bool any = false;
                        int np = Mathf.Max(1, Mathf.RoundToInt(len / 8.5f)); for (int k = 0; k < np; k++) { Vector3 m = p + dir * (len * (k + 0.5f) / np); any |= Slab2(m - dir * 1.1f, m + dir * 1.1f, dir, o, true); }
                        return any;
                    }
                    if (Slab2(p, q, dir, o)) return true; if (filler) return false;
                    // one bad corner does not leave a whole row of doors in the leaves: the parts that can be paved are
                    bool some = false; int parts = Mathf.Max(2, Mathf.RoundToInt(len / 2.4f)); for (int k = 0; k < parts; k++) some |= Slab2(p + dir * (len * k / parts), p + dir * (len * (k + 1) / parts), dir, o);
                    return some;

                    bool Slab2(Vector3 s0, Vector3 s1, Vector3 dr, Vector3 od, bool path = false)
                    {
                        float L = Vector3.Distance(Flat(s0), Flat(s1)); int nc = Mathf.Max(1, Mathf.RoundToInt(L / 1.9f)), nr = Mathf.Max(1, Mathf.RoundToInt(deep / 1.6f)); var g = new Vector3[nc + 1, nr + 1]; var al = new float[nc + 1, nr + 1]; var rc = new float[nc + 1];
                        for (int cc = 0; cc <= nc; cc++)
                        {
                            Vector3 p0 = Vector3.Lerp(s0, s1, cc / (float)nc); float reach = Reach(p0); if (reach < 0f) { t3wDebug.Append($" [court {p0.x:0},{p0.z:0}: no walk]"); return false; }
                            rc[cc] = reach / Slab;
                            for (int rr = 0; rr <= nr; rr++)
                            {
                                Vector3 x = p0 + od * (reach * rr / nr); if (OnWorldRoad(x.x, x.z, 0.2f) || (WorldKeepBits(x.x, x.z) & 1) != 0) { t3wDebug.Append($" [court {x.x:0},{x.z:0}: road {OnWorldRoad(x.x, x.z, 0.2f)}]"); return false; }
                                // (12-23: the joints of the sidewalk run on through the forecourt, square to the street: U is the walk's own length abreast of here)
                                { float ws = Abreast(x), w0 = Mathf.Floor(ws); int wi = Mathf.Clamp((int)w0, 0, n - 2); al[cc, rr] = (walkAl[wi] + (ws - wi) * Vector3.Distance(pts[wi], pts[wi + 1])) / Slab; }
                                x.y = DrapeY(x.x, x.z) + 0.045f; g[cc, rr] = x; if (rr > 0 && Mathf.Abs(x.y - g[cc, rr - 1].y) > 0.5f * Mathf.Max(0.5f, reach / nr)) { t3wDebug.Append($" [court {x.x:0},{x.z:0}: step {x.y - g[cc, rr - 1].y:0.00} in {reach / nr:0.00}]"); return false; }
                            }
                        }
                        for (int cc = 0; cc < nc; cc++)
                            for (int rr = 0; rr < nr; rr++)
                            {
                                Vector2 U(int x, int y) => path ? new Vector2(rc[x] * (1f - y / (float)nr), L * x / nc / Slab) : new Vector2(al[x, y], rc[x] * y / nr);
                                MkQuad(buf, "concrete", g[cc, rr], g[cc + 1, rr], g[cc + 1, rr + 1], g[cc, rr + 1], U(cc, rr), U(cc + 1, rr), U(cc + 1, rr + 1), U(cc, rr + 1), Vector3.up);
                            }
                        Vector3 dn2 = Vector3.up * 0.2f; float l1 = deep / nr / Slab;
                        foreach (int cc in new[] { 0, nc }) for (int rr = 0; rr < nr; rr++) MkQuad(buf, "concrete", g[cc, rr] - dn2, g[cc, rr], g[cc, rr + 1], g[cc, rr + 1] - dn2, new Vector2(0.05f + rr * l1, 0.55f), new Vector2(0.05f + rr * l1, 0.5f), new Vector2(0.05f + (rr + 1) * l1, 0.5f), new Vector2(0.05f + (rr + 1) * l1, 0.55f), cc == 0 ? -dr : dr);
                        t3wPaved.Add(new[] { g[0, 0], g[0, nr], g[nc, nr], g[nc, 0] }); return true;
                    }
                }
            }
            int paths = T3DoorPaths(buf);
            if (Environment.GetEnvironmentVariable("T3W_DEBUG") == "1") Log(t3wDebug.ToString());
            return $"{paths} paths from steps to the walk or the shoulder{t3wPathNote}, {panels} sidewalk panels, {metres:0} m in {runs} stretches from door to door ({dropped} stretches without two shop fronts not laid), {courts} forecourts before {t3wFronts.Count} shop fronts, {things} benches, boards and bins on them";
        }

        // ------------------------------------------------------------ lawns
        /// <summary>Patches of mown grass smaller than <paramref name="minCells"/> 3 m cells taken out of the lawn mask, and cells under a forecourt.</summary>
        static int T3LawnPatches(byte[] lawn, int minCells)
        {
            int gone = 0, cols = worldKeepCols, rows = worldKeepRows;
            if (!LwOn) foreach (var p in t3wPaved)   // (12-23: the lawn's own 1 m corners know the paths now)
            {
                float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue; foreach (var q in p) { x0 = Mathf.Min(x0, q.x); x1 = Mathf.Max(x1, q.x); z0 = Mathf.Min(z0, q.z); z1 = Mathf.Max(z1, q.z); }
                for (int r = Mathf.Max(0, (int)((z0 - worldKeepZ0) / WorldKeepCell) - 1); r <= Mathf.Min(rows - 1, (int)((z1 - worldKeepZ0) / WorldKeepCell) + 1); r++)
                    for (int c = Mathf.Max(0, (int)((x0 - worldKeepX0) / WorldKeepCell) - 1); c <= Mathf.Min(cols - 1, (int)((x1 - worldKeepX0) / WorldKeepCell) + 1); c++)
                    {
                        if (lawn[r * cols + c] == 0) continue; bool hit = false;
                        for (int k = 0; k < 9 && !hit; k++) hit = MsInRing(p, worldKeepX0 + (c + (k % 3) * 0.5f) * WorldKeepCell, worldKeepZ0 + (r + (k / 3) * 0.5f) * WorldKeepCell);
                        if (hit) { lawn[r * cols + c] = 0; gone++; }
                    }
            }
            var seen = new bool[lawn.Length]; var q2 = new Queue<int>(); var part = new List<int>();
            for (int i = 0; i < lawn.Length; i++)
            {
                if (lawn[i] != 1 || seen[i]) continue;
                part.Clear(); q2.Enqueue(i); seen[i] = true;
                while (q2.Count > 0)
                {
                    int k = q2.Dequeue(), c = k % cols, r = k / cols; part.Add(k);
                    for (int d = 0; d < 4; d++)
                    {
                        int c2 = c + (d == 0 ? 1 : d == 1 ? -1 : 0), r2 = r + (d == 2 ? 1 : d == 3 ? -1 : 0); if (c2 < 0 || r2 < 0 || c2 >= cols || r2 >= rows) continue;
                        int j = r2 * cols + c2; if (lawn[j] != 1 || seen[j]) continue; seen[j] = true; q2.Enqueue(j);
                    }
                }
                if (part.Count < minCells) { foreach (int k in part) lawn[k] = 0; gone += part.Count; }
            }
            return gone;
        }

        /// <summary>
        /// The uneven edge of a lawn cell's open side p-q (outward <paramref name="o"/>): grass out to 0.1 - 0.95 m past the straight cut by a
        /// world noise, running to nothing where the side ends (<paramref name="endP"/>, <paramref name="endQ"/>).
        /// </summary>
        static bool T3LawnSteep(float x0, float z0)
        {
            var y = new float[16]; float lo = float.MaxValue, hi = float.MinValue;
            for (int i = 0; i < 16; i++) { y[i] = DrapeY(x0 + i % 4 * WorldKeepCell / 3f, z0 + i / 4 * WorldKeepCell / 3f); lo = Mathf.Min(lo, y[i]); hi = Mathf.Max(hi, y[i]); }
            if (hi - lo > 1.3f) return true;   // (12-22) steeper than one in three nobody mows it: the leaf ground stays (a flat green slab on the bank at 7235 m)
            for (int i = 0; i < 16; i++) if (i % 4 < 3 && Mathf.Abs(y[i + 1] - y[i]) > 0.95f || i < 12 && Mathf.Abs(y[i + 4] - y[i]) > 0.95f) return true;
            return false;
        }

        static readonly Dictionary<long, float> t3lawnY = new Dictionary<long, float>();
        /// <summary>The ground's height at a half-step corner of the lawns' 1 m lattice.</summary>
        static float T3LawnG(int hx, int hz)
        {
            long k = ((long)hx << 32) ^ (uint)hz; if (t3lawnY.TryGetValue(k, out float y)) return y;
            return t3lawnY[k] = DrapeY(worldKeepX0 + hx * LawnStep * 0.5f, worldKeepZ0 + hz * LawnStep * 0.5f);
        }
        /// <summary>A lattice corner of the lawn: over the ground there and over every ridge half way to its neighbours.</summary>
        static Vector3 T3LawnV(int gx, int gz, float lift)
        {
            int hx = gx * 2, hz = gz * 2; float y = T3LawnG(hx, hz), up = 0f;
            for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++) if (dx != 0 || dz != 0) up = Mathf.Max(up, T3LawnG(hx + dx, hz + dz) - (y + T3LawnG(hx + 2 * dx, hz + 2 * dz)) * 0.5f);
            return new Vector3(worldKeepX0 + gx * LawnStep, y + lift + Mathf.Min(up, 0.35f), worldKeepZ0 + gz * LawnStep);
        }
        /// <summary>One 3 m cell of a mown lawn in 1 m pieces; <paramref name="cut"/>: 0 whole, 1 to 4 the north-east, north-west, south-east, south-west corner cut off.</summary>
        static void T3LawnCell(TownBuf buf, string key, int c, int r, int cut, float lift)
        {
            Vector2 U(Vector3 p) => new Vector2(p.x / 4f, p.z / 4f);
            for (int j = 0; j < LawnSub; j++)
                for (int i = 0; i < LawnSub; i++)
                {
                    int n = cut == 0 ? -1 : (cut == 1 || cut == 3 ? i : LawnSub - 1 - i) + (cut == 1 || cut == 2 ? j : LawnSub - 1 - j); if (n > LawnSub - 1) continue;
                    int gx = c * LawnSub + i, gz = r * LawnSub + j;
                    Vector3 sw = T3LawnV(gx, gz, lift), se = T3LawnV(gx + 1, gz, lift), ne = T3LawnV(gx + 1, gz + 1, lift), nw = T3LawnV(gx, gz + 1, lift);
                    if (n < LawnSub - 1) buf.Quad(key, sw, se, ne, nw, U(sw), U(se), U(ne), U(nw));
                    else if (cut == 1) buf.Tri(key, sw, se, nw, U(sw), U(se), U(nw));
                    else if (cut == 2) buf.Tri(key, sw, se, ne, U(sw), U(se), U(ne));
                    else if (cut == 3) buf.Tri(key, sw, ne, nw, U(sw), U(ne), U(nw));
                    else buf.Tri(key, se, ne, nw, U(se), U(ne), U(nw));
                }
        }

        /// <summary>A cell of the beach: the sand lies over the lawn beside it with an uneven edge, its corners cut on the diagonal (it was a 3 m staircase
        /// of white against the green). <paramref name="at"/>: 0 nothing, 1 lawn, 2 sand.</summary>
        static void T3BeachCell(TownBuf buf, int c, int r, float lift, Func<int, int, int> at)
        {
            bool S(int a, int b) => at(a, b) == 2; bool n = !S(c, r + 1), s = !S(c, r - 1), e = !S(c + 1, r), w = !S(c - 1, r); int open = (n ? 1 : 0) + (s ? 1 : 0) + (e ? 1 : 0) + (w ? 1 : 0); bool dg = open == 2 && n != s && e != w;
            float x0 = worldKeepX0 + c * WorldKeepCell, z0 = worldKeepZ0 + r * WorldKeepCell, x1 = x0 + WorldKeepCell, z1 = z0 + WorldKeepCell; const float d7 = 0.70711f, up = 0.03f;
            Vector3 sw = new Vector3(x0, 0, z0), se = new Vector3(x1, 0, z0), ne = new Vector3(x1, 0, z1), nw = new Vector3(x0, 0, z1);
            T3LawnCell(buf, "sand", c, r, !dg ? 0 : n && e ? 1 : n && w ? 2 : s && e ? 3 : 4, lift + up); if (open == 0) return;
            if (!LwOn && dg && (at(c, r + 1) == 1 || at(c, r - 1) == 1 || at(c + 1, r) == 1 || at(c - 1, r) == 1)) T3LawnCell(buf, "grass", c, r, 0, lift);
            if (dg) { bool ne1 = n == e; T3LawnEdge(buf, "sand", ne1 ? se : sw, ne1 ? nw : ne, new Vector3(e ? d7 : -d7, 0, n ? d7 : -d7), false, false, up); return; }
            bool Go(int a, int b, int oa, int ob) => S(a, b) && !S(a + oa, b + ob);
            if (n) T3LawnEdge(buf, "sand", nw, ne, Vector3.forward, !Go(c - 1, r, 0, 1), !Go(c + 1, r, 0, 1), up); if (s) T3LawnEdge(buf, "sand", sw, se, Vector3.back, !Go(c - 1, r, 0, -1), !Go(c + 1, r, 0, -1), up);
            if (e) T3LawnEdge(buf, "sand", se, ne, Vector3.right, !Go(c, r - 1, 1, 0), !Go(c, r + 1, 1, 0), up); if (w) T3LawnEdge(buf, "sand", sw, nw, Vector3.left, !Go(c, r - 1, -1, 0), !Go(c, r + 1, -1, 0), up);
        }

        static readonly Dictionary<string, string> t3SidePlain = new Dictionary<string, string>();
        /// <summary>The side roads' blacktop (the race road's grain without its lines), or their paint: the same two materials BuildStageSideRoads makes.</summary>
        static Material T3SideMat(bool paint)
        {
            string road = LurePaleRoad(EnsureTrackRoadTex(RoadWidth, false, StageFresh(stageWp) ? CityMeshes.Surface.AsphaltNew : CityMeshes.Surface.AsphaltOld, true));
            if (!t3SidePlain.TryGetValue(road, out string plain)) t3SidePlain[road] = plain = SidePlainTex(road, out sideYellowU, out sideWhiteU);
            return paint ? MakeMat(MeshPrefix + "SidePaint", road, affine: 0f, wet: WetAsphalt) : MakeMat(MeshPrefix + "SideAsphalt", plain, affine: 0f, wet: WetAsphalt);
        }

        /// <summary>
        /// (12-22) THE PARK ROAD'S AND THE DRIVES' MOUTHS. They were rows 4 to 6 m apart with one flared end: a corner of it lay in the race road's lane,
        /// the soil stood through between the rows, and the blacktop was another picture than the road's. Now rows a quarter metre apart where the
        /// corners open, round corners of <paramref name="R"/> m, no point past the race road's edge line, every point over the highest ground within
        /// 0.4 m of it, and the pavement has a side. False when a bank runs across it (<paramref name="fade"/>: a drive that narrows and sinks at its end).
        /// </summary>
        static bool T3Pavement(TownBuf surf, List<Vector3> colV, List<int> colT, List<Vector3> line, float w, float R, float upTo, bool fade, Func<float, bool> deck, bool paint)
        {
            float half = RoadWidth * 0.5f, edge = half - 0.45f; const int across = 10;
            var S = new List<float> { 0f }; for (int i = 1; i < line.Count; i++) S.Add(S[i - 1] + new Vector2(line[i].x - line[i - 1].x, line[i].z - line[i - 1].z).magnitude);
            void At(float s, out Vector3 c, out Vector3 n)
            {
                int k = 1; while (k < S.Count - 1 && S[k] < s) k++; float t = Mathf.Clamp01(Mathf.InverseLerp(S[k - 1], S[k], s)); c = Vector3.Lerp(line[k - 1], line[k], t);
                Vector3 T(int i) { Vector3 v = line[Mathf.Min(line.Count - 1, i + 1)] - line[Mathf.Max(0, i - 1)]; v.y = 0f; return v.normalized; }
                Vector3 g = Vector3.Lerp(T(k - 1), T(k), t).normalized; n = new Vector3(-g.z, 0, g.x);
            }
            // the side it is on, and where it leaves the lanes
            float s0 = -1f; for (float s = 0f; s < upTo; s += 0.1f) { At(s, out var c, out _); if (!StageCorridor(c.x, c.z, 80f, out RoadFoot f) || f.d >= edge) { s0 = s; break; } }
            if (s0 < 0f) return false; At(Mathf.Min(upTo, s0 + 6f), out var cs, out _); StageCorridor(cs.x, cs.z, 80f, out RoadFoot fs); float side = fs.side; int st0 = fs.s0;
            var rows = new List<(float s, float dm, float hw, Vector3[] p, bool[] on, bool deck)>();
            for (float s = Mathf.Max(0f, s0 - R - w); s <= upTo + 0.01f;)
            {
                At(s, out var c, out var n); float dm = StageCorridor(c.x, c.z, 80f, out RoadFoot fc) ? (fc.side == side ? fc.d : -fc.d) - half : 40f; if (s > s0 + 40f) dm = 40f;
                float q = Mathf.Clamp(dm, 0f, R), flare = dm < R ? R - Mathf.Sqrt(Mathf.Max(0f, R * R - (R - q) * (R - q))) : 0f, hw = w * 0.5f + flare, end = fade ? Mathf.Clamp01((s - (upTo - MouthFadeM)) / MouthFadeM) : 0f; hw *= Mathf.Lerp(1f, MouthFadeWidth, end);
                bool dk = deck != null && deck(s), any = false; var p = new Vector3[across + 1]; var on = new bool[across + 1];
                for (int k = 0; k <= across; k++)
                {
                    Vector3 x = c + n * (hw * (2f * k / across - 1f)); float d = 99f;
                    if (s < s0 + 40f && StageCorridor(x.x, x.z, 80f, out RoadFoot f) && Mathf.Abs(f.s0 - st0) < 14)
                    {
                        d = f.side == side ? f.d : -f.d;
                        if (d < edge) { Vector3 fp = Vector3.Lerp(stageWp[f.s0], stageWp[f.s1], f.t), rt = Vector3.Lerp(RightAt(stageWp, f.s0), RightAt(stageWp, f.s1), f.t).normalized; x = new Vector3(fp.x, 0f, fp.z) + rt * (side * edge); d = edge; on[k] = true; } else any = true;
                    }
                    else any = true;
                    float y = DrapeY(x.x, x.z);
                    if (dk) y = c.y + 0.02f;
                    else if (d < half) y += 0.012f;
                    else { foreach (var (ox, oz) in new[] { (0.4f, 0f), (-0.4f, 0f), (0f, 0.4f), (0f, -0.4f) }) { float g = DrapeY(x.x + ox, x.z + oz); if (g < y + 0.35f) y = Mathf.Max(y, g); } y += 0.02f; if (colV != null && s > s0 + 17f) y = Mathf.Max(y, c.y); }
                    x.y = y - end * MouthFadeSinkM; p[k] = x;
                }
                if (any) rows.Add((s, dm, hw, p, on, dk));
                s += dm < 1.6f ? 0.25f : dm < R + 1f ? 0.5f : s < s0 + 30f ? 1f : 2.5f;
            }
            if (rows.Count < 6) return false;
            // a bank across it (a drive only: the park road's own ground is built for it)
            if (fade) for (int i = 1, j = 0; i < rows.Count; i++)
                {
                    while (j < i - 1 && rows[i].s - rows[j + 1].s >= 0.95f) j++;
                    for (int k = 1; k < across; k++) if (Mathf.Abs(rows[i].p[k].y - rows[j].p[k].y) > 0.5f || Mathf.Abs(rows[i].p[k].y - rows[i].p[k - 1].y) > 0.5f) return false;
                }
            // the roadside's own lip (its shoulder stands a hand over the verge) is graded out under it: no point more than 1 in 4 under one within 2.5 m
            var up = new float[rows.Count][];
            for (int i = 0; i < rows.Count; i++)
            {
                up[i] = new float[across + 1];
                for (int k = 0; k <= across; k++)
                {
                    Vector3 p = rows[i].p[k]; up[i][k] = p.y; if (rows[i].deck || rows[i].on[k] || StageCorridor(p.x, p.z, half + 0.05f, out _)) continue;
                    for (int j = i; j >= 0 && rows[i].s - rows[j].s < 6f; j--) Over(j); for (int j = i + 1; j < rows.Count && rows[j].s - rows[i].s < 6f; j++) Over(j);
                    void Over(int j) { if (!rows[j].deck) foreach (var o in rows[j].p) { float d2 = (o.x - p.x) * (o.x - p.x) + (o.z - p.z) * (o.z - p.z); if (d2 < 6.25f) up[i][k] = Mathf.Max(up[i][k], o.y - 0.25f * Mathf.Sqrt(d2)); } }
                }
            }
            for (int i = 0; i < rows.Count; i++) for (int k = 0; k <= across; k++) rows[i].p[k].y = up[i][k];
            int v0 = surf.Count, c0 = colV != null ? colV.Count : 0; var tris = surf.Sub("sideasphalt");
            for (int i = 0; i < rows.Count; i++)
            {
                At(rows[i].s, out var c, out var n); Vector3 g = Vector3.Cross(n, Vector3.up);
                for (int k = 0; k <= across; k++)
                {
                    Vector3 p = rows[i].p[k], dd = p - c; dd.y = 0f; surf.v.Add(p); surf.uv.Add(new Vector2(Vector3.Dot(dd, n) / SidePlainW, (rows[i].s + Vector3.Dot(dd, g)) / TrackRoadVTile)); if (colV != null) colV.Add(p);
                    if (i == 0 || k == across) continue;
                    int a = (i - 1) * (across + 1) + k, b = a + 1, cc = a + across + 1, e = cc + 1;
                    tris.Add(v0 + a); tris.Add(v0 + e); tris.Add(v0 + cc); tris.Add(v0 + a); tris.Add(v0 + b); tris.Add(v0 + e);
                    if (colT != null) { colT.Add(c0 + a); colT.Add(c0 + e); colT.Add(c0 + cc); colT.Add(c0 + a); colT.Add(c0 + b); colT.Add(c0 + e); }
                }
            }
            // its two sides, down into the ground
            for (int i = 1; i < rows.Count; i++)
                foreach (int k in new[] { 0, across })
                {
                    if (rows[i].on[k] || rows[i - 1].on[k] || rows[i].deck) continue; Vector3 a = rows[i - 1].p[k], b = rows[i].p[k], dn = Vector3.up * 0.3f, o = a - rows[i - 1].p[across / 2]; o.y = 0f; if ((b - a).sqrMagnitude < 0.0004f) continue;
                    float v1 = rows[i - 1].s / TrackRoadVTile, v2 = rows[i].s / TrackRoadVTile; MkQuad(surf, "sideasphalt", a - dn, a, b, b - dn, new Vector2(0.1f, v1), new Vector2(0f, v1), new Vector2(0f, v2), new Vector2(0.1f, v2), o);
                }
            if (!paint) return true;
            // the stop line, the double yellow and the edge lines, as on the other side roads
            T3SideMat(true); int stop = 0; while (stop < rows.Count - 1 && rows[stop].dm < 2.6f) stop++; int from = stop; while (from < rows.Count - 1 && rows[from].dm < R * 0.8f) from++;
            Vector3 On(int i, float lat) { float u = Mathf.Clamp((lat / rows[i].hw + 1f) * 0.5f * across, 0f, across - 0.001f); int k = (int)u; Vector3 p = Vector3.Lerp(rows[i].p[k], rows[i].p[k + 1], u - k); p.y += 0.012f; return p; }
            void Strip(float u, float lat, float wide, int a, int b) { for (int i = a; i < b; i++) { float v1 = rows[i].s / TrackRoadVTile, v2 = rows[i + 1].s / TrackRoadVTile; MkQuad(surf, "sidepaint", On(i, lat - wide * 0.5f), On(i, lat + wide * 0.5f), On(i + 1, lat + wide * 0.5f), On(i + 1, lat - wide * 0.5f), new Vector2(u - 0.002f, v1), new Vector2(u + 0.002f, v1), new Vector2(u + 0.002f, v2), new Vector2(u - 0.002f, v2), Vector3.up); } }
            Strip(sideYellowU, -0.10f, 0.10f, stop + 1, rows.Count - 1); Strip(sideYellowU, 0.10f, 0.10f, stop + 1, rows.Count - 1);
            Strip(sideWhiteU, -(w * 0.5f - 0.22f), 0.10f, from, rows.Count - 1); Strip(sideWhiteU, w * 0.5f - 0.22f, 0.10f, from, rows.Count - 1);
            for (int k = 0; k < 6; k++)   // a driver coming down to the race road keeps right: the left half looking out
            {
                float l0 = Mathf.Lerp(0.25f, w * 0.5f - 0.3f, k / 6f), l1 = Mathf.Lerp(0.25f, w * 0.5f - 0.3f, (k + 1) / 6f); int i1 = stop; while (i1 < rows.Count - 1 && rows[i1].s < rows[stop].s + 0.4f) i1++;
                MkQuad(surf, "sidepaint", On(stop, l0), On(stop, l1), On(i1, l1), On(i1, l0), new Vector2(sideWhiteU - 0.002f, k * 0.1f), new Vector2(sideWhiteU + 0.002f, k * 0.1f), new Vector2(sideWhiteU + 0.002f, k * 0.1f + 0.04f), new Vector2(sideWhiteU - 0.002f, k * 0.1f + 0.04f), Vector3.up);
            }
            return true;
        }
        /// <summary>What stands before a mountain town's shops: a slatted bench under the window, a board out by the walk, a bin. On the forecourt only, clear of
        /// every step.</summary>
        static int T3StreetThings(Dictionary<int, TownBuf> bufs, Vector3 p, Vector3 q, Vector3 o)
        {
            int ck = (StageCorridor(p.x, p.z, 60f, out RoadFoot pf) ? pf.s0 : 0) / 75; if (!bufs.TryGetValue(ck, out var buf)) bufs[ck] = buf = new TownBuf();
            bool kit = mkModels != null && mkModels.Count > 0; string wood = kit ? "mkm:Wood" : "darkwood", iron = kit ? "mkm:Charcoal" : "black"; int n = 0, h = Hash(p.x * 1.7f + q.z, p.z - q.x);
            Vector3 d = q - p; d.y = 0f; float L = d.magnitude; if (L < 4.5f) return 0; d /= L; o.y = 0f; o.Normalize(); Vector3 up = Vector3.up;
            Vector3 On(float s, float a) { Vector3 x = Flat3(p) + d * s + o * a; x.y = DrapeY(x.x, x.z) + 0.045f; return x; }
            bool Free(Vector3 x, float r) { foreach (var s in t3wSteps) { Vector3 e = s - x; e.y = 0f; if (e.sqrMagnitude < (r + 1.15f) * (r + 1.15f)) return false; } return WorldKeepBits(x.x, x.z) >= 0 && !OnWorldRoad(x.x, x.z, 1f); }
            float Deep(float s) { for (float a = 0.4f; a < 5f; a += 0.2f) { Vector3 x = Flat3(p) + d * s + o * a; bool on = false; foreach (var r in t3wPaved) if (MsInRing(r, x.x, x.z)) { on = true; break; } if (!on) return a; } return 5f; }
            float sb = h % 2 == 0 ? L * 0.24f : L * 0.76f, sc = L - sb;
            if (h % 4 != 0 && Deep(sb) > 1.1f && Free(On(sb, 0.4f), 0.8f))
            {
                Vector3 c = On(sb, 0.36f); t3wThingAt.Add(c); MsBoxCollide(t3wHitV, t3wHitT, c + up * 0.38f, d, o, 0.76f, 0.44f, 0.22f); void B(string k, float u, float y, float a, float hx, float hy, float hz) => buf.Box(k, c + d * u + up * y + o * a, d, up, o, hx, hy, hz);
                foreach (float a in new[] { -0.13f, 0.0f, 0.13f }) B(wood, 0f, 0.44f, a, 0.76f, 0.018f, 0.055f);
                foreach (float y in new[] { 0.62f, 0.76f }) B(wood, 0f, y, -0.21f, 0.76f, 0.05f, 0.016f);
                foreach (float u in new[] { -0.62f, 0.62f }) { B(iron, u, 0.21f, -0.17f, 0.022f, 0.21f, 0.022f); B(iron, u, 0.21f, 0.16f, 0.022f, 0.21f, 0.022f); B(iron, u, 0.62f, -0.235f, 0.022f, 0.21f, 0.014f); B(iron, u, 0.415f, 0f, 0.022f, 0.015f, 0.19f); B(iron, u, 0.62f, 0f, 0.022f, 0.015f, 0.2f); B(iron, u, 0.52f, 0.17f, 0.015f, 0.1f, 0.015f); }
                n++;
            }
            float deep = Deep(sc);
            if (h % 3 == 1 && deep > 1.7f && signUv.Count > 0 && Free(On(sc, deep - 0.55f), 0.35f))
            {
                // the board stands across the walk's flow: it is read by who comes along it
                Vector3 c = On(sc, deep - 0.55f); t3wThingAt.Add(c); MsBoxCollide(t3wHitV, t3wHitT, c + up * 0.45f, d, o, 0.1f, 0.5f, 0.33f); buf.Box(wood, c + up * 0.5f, o, up, d, 0.33f, 0.46f, 0.03f); foreach (float u in new[] { -0.3f, 0.3f }) buf.Box(wood, c + o * u + up * 0.05f, o, up, d, 0.03f, 0.05f, 0.16f);
                // (it says what the shop behind it says)
                string w = MkWordNear(c, 14f), face = w != null ? MkFace(w) : null;
                if (face != null) foreach (float s in new[] { -1f, 1f }) SignFace(buf, face, c + up * 0.62f + d * (s * 0.032f), d * s, 0.6f, 0.2f, back: false);
                n++;
            }
            if (h % 5 == 2 && Deep(L * 0.5f + 1.7f) > 1f && L > 6f)
            {
                Vector3 c = On(L * 0.5f + (h % 2 == 0 ? 1.9f : -1.9f), 0.34f); if (Free(c, 0.1f))
                {
                    t3wThingAt.Add(c); MsBoxCollide(t3wHitV, t3wHitT, c + up * 0.4f, d, o, 0.22f, 0.46f, 0.22f);
                    const int N = 10; Vector3 R(int k, float r, float y) { float a = k * Mathf.PI * 2f / N; return c + new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r); }
                    for (int k = 0; k < N; k++)
                    {
                        Vector3 mid = (R(k, 1f, 0f) + R(k + 1, 1f, 0f)) * 0.5f - c; mid.y = 0f; Vector2 a0 = new Vector2(k * 0.16f, 0f), a1 = new Vector2(k * 0.16f + 0.16f, 0f), b0 = a0 + Vector2.up * 0.8f, b1 = a1 + Vector2.up * 0.8f;
                        MkQuad(buf, iron, R(k, 0.21f, 0f), R(k, 0.25f, 0.8f), R(k + 1, 0.25f, 0.8f), R(k + 1, 0.21f, 0f), a0, b0, b1, a1, mid); MkQuad(buf, iron, R(k, 0.27f, 0.78f), R(k, 0.17f, 0.88f), R(k + 1, 0.17f, 0.88f), R(k + 1, 0.27f, 0.78f), a0, b0, b1, a1, mid + up);
                    }
                    n++;
                }
            }
            return n;
        }
        static Vector3 Flat3(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>At the foot of a cut bank beside the road: within <paramref name="reach"/> of it, and the ground 2 to 7 m further out stands
        /// 1.1 m or more higher.</summary>
        static bool T3LawnFoot(float x, float z, float reach)
        {
            if (!StageCorridor(x, z, reach, out RoadFoot f)) return false;
            Vector3 o = new Vector3(x, 0, z) - Vector3.Lerp(stageWp[f.s0], stageWp[f.s1], f.t); o.y = 0f; if (o.sqrMagnitude < 0.01f) return true; o.Normalize();
            float y = DrapeY(x, z); for (float t = 2f; t <= 7f; t += 1f) if (DrapeY(x + o.x * t, z + o.z * t) - y > 0.8f + 0.12f * t) return true;
            return false;
        }

        static void T3LawnEdge(TownBuf buf, string key, Vector3 p, Vector3 q, Vector3 o, bool endP, bool endQ, float over = 0f)
        {
            const int N = 7; Vector3 pi = Vector3.zero, po = Vector3.zero;
            for (int k = 0; k <= N; k++)
            {
                float t = k / (float)N; Vector3 b = Vector3.Lerp(p, q, t);
                float nz = Mathf.PerlinNoise(b.x * 0.55f + 137.3f, b.z * 0.55f + 41.7f) * 0.65f + Mathf.PerlinNoise(b.x * 2.1f + 11.9f, b.z * 2.1f + 73.1f) * 0.45f;
                float w = Mathf.Lerp(0.08f, 1.0f, Mathf.Clamp01(nz)); if (endP) w *= Mathf.Clamp01(t * 2.4f); if (endQ) w *= Mathf.Clamp01((1f - t) * 2.4f);
                Vector3 i1 = b - o * 0.12f, o1 = b + o * Mathf.Max(0.01f, w); i1.y = DrapeY(i1.x, i1.z) + 0.05f + over; o1.y = DrapeY(o1.x, o1.z) + 0.025f + over * 1.8f;
                // up or down a bank it does not go: the edge ends at the cell there
                if (Mathf.Abs(o1.y - i1.y) > 0.6f * (w + 0.12f) + 0.08f) { o1 = b + o * 0.01f; o1.y = i1.y - 0.025f; }
                if (k > 0 && Mathf.Abs(o1.y - po.y) < 0.5f && Mathf.Abs(i1.y - pi.y) < 0.5f) MkQuad(buf, key, pi, po, o1, i1, new Vector2(pi.x / 4f, pi.z / 4f), new Vector2(po.x / 4f, po.z / 4f), new Vector2(o1.x / 4f, o1.z / 4f), new Vector2(i1.x / 4f, i1.z / 4f), Vector3.up);
                pi = i1; po = o1;
            }
        }
    }
}
