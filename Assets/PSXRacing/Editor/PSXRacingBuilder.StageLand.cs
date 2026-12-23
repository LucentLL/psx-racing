using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE LAND AROUND A STAGE'S TOWNS, from its world file (round 2 of Lake
    /// Lure, owner's 2022 video): what the forest must leave open and what
    /// stands there instead.
    ///
    ///   * OPEN GROUND (PSX_LURE_OPEN): parks, pitches, playgrounds, the beach,
    ///     the marina and the retail land of the 2024-09-20 map; yards round
    ///     every building; the lawn between each town building and its road;
    ///     a band either side of the two town streets. No tree is planted
    ///     there (keep-out bit 8), and the ground wears a mown lawn (the beach
    ///     its sand) instead of the bare forest floor. At 8:15 in the video
    ///     the Lake Lure Inn stands across an open lawn; round 1 hid it in
    ///     the forest.
    ///   * THE GRANITE (PSX_LURE_GRANITE): bare grey rock where the 2018 lidar
    ///     stands steeper than 52 degrees over 18 m of relief - Chimney
    ///     Rock's cliffs, Rumbling Bald, the gorge walls - in the Meadow
    ///     pack's photoscanned cliffs, faced down the fall line; no tree on
    ///     them. Never on a forested slope: the rule is the rock's own
    ///     steepness, read from the lidar by bake_world.mjs.
    ///   * THE MARINA (PSX_LURE_MARINA): the docks and finger piers of the
    ///     2024 map as plank walks on posts over the lake.
    ///   * GRASS BANKS (PSX_LURE_GRASSBANK): on the lake road and through the
    ///     towns the low cuts beside the road are grass, as in the video
    ///     (7:43, 10:05), not rock.
    /// </summary>
    public static partial class PSXRacingBuilder
    {
        [Serializable] class WorldOpen { public string kind; public float[] xz; }
        [Serializable] class WorldPier { public float[] xz; public int area; }

        const byte KeepOpen = 8, KeepPark = 32;
        /// <summary>PARKLAND (bit 32, the town streets' bands): lawn with the
        /// odd grove left standing - one 15 m block in five keeps its trees
        /// (the video's big street trees), the rest is open.</summary>
        static bool ParkGrove(float x, float z)
        {
            int bx = Mathf.FloorToInt(x / 15f), bz = Mathf.FloorToInt(z / 15f);
            return Hash(bx * 15.37f, bz * 15.73f) % 5 == 0;
        }
        /// <summary>The granite's 12 m cells (grown one cell), far terrain too:
        /// no tree stands on the rock.</summary>
        static HashSet<long> worldCliffKeep;
        const float CliffCell = 12f;
        static long CliffKey(int cx, int cz) => ((long)cx << 32) ^ (uint)cz;
        static bool CliffKeepAt(float x, float z) =>
            worldCliffKeep != null && worldCliffKeep.Contains(CliffKey(Mathf.FloorToInt(x / CliffCell), Mathf.FloorToInt(z / CliffCell)));

        /// <summary>
        /// A granite cell in play: the lidar's cliffs always (positive
        /// steepness: round 2's cells exactly), and - round 3, PSX_LURE_DOMES -
        /// the bare convex dome rock the bake grows round them (36-52 degrees,
        /// negative steepness), which the owner's video shows bare at 8:45 and
        /// 9:45.
        /// </summary>
        /// <summary>
        /// A round-3 switch that is OFF unless set to 1 (12-01 port: on the video-matched sheet these did not give a
        /// clearly better frame - PSX_LURE_DOMES doubles the granite, +809k triangles, for domes the frames barely show;
        /// PSX_LURE_VIDEOPOLES and PSX_LURE_VIDEOWALL do not show at the locked poses).
        /// </summary>
        static bool LureOptIn(string name) => Environment.GetEnvironmentVariable(name) == "1";

        static bool GraniteCellOn(float[] C, int k) => C[k + 5] > 0f || LureOptIn("PSX_LURE_DOMES");

        static byte WorldKeepBits(float x, float z)
        {
            if (worldKeep == null) return 0;
            int c = (int)((x - worldKeepX0) / WorldKeepCell), r = (int)((z - worldKeepZ0) / WorldKeepCell);
            if (c < 0 || r < 0 || c >= worldKeepCols || r >= worldKeepRows) return 0;
            return worldKeep[r * worldKeepCols + c];
        }

        // ---------------------------------------------------- mouth notches
        /// <summary>
        /// THE MOUTH NOTCH (PSX_LURE_MOUTHGAP), from StageWorldLoad before the
        /// roadside is planned: the stage builder plans its cuts without the
        /// side roads, so a cut bank ran straight across 25 of the mapped
        /// mouths and round 1 had to leave them out. Here the near grid is
        /// LOWERED (never raised) along each side road for its first 24 m past
        /// the tarmac, to the side road's own lidar profile eased in from the
        /// road's edge - the notch a real side road cuts through the bank -
        /// so the planner leaves the mouth open and the bank ends either side
        /// of it. Not on the town streets (their own bench), not on a bridge.
        /// </summary>
        static int WorldMouthBench()
        {
            var pts = track.stagePts;
            if (world.roads == null || pts == null || demNear == null || !WorldSwitch("PSX_LURE_MOUTHGAP")) return 0;
            var m = demNearMeta;
            float halfW = RoadWidth * 0.5f;
            int lowered = 0, mouths = 0;
            foreach (var r in world.roads)
            {
                if (r.xz == null || r.xz.Length < 6 || r.y == null || r.y.Length * 2 != r.xz.Length) continue;
                if (WorldOnStreet(r.st)) continue;
                if (world.parkRoad != null && Mathf.Abs(r.st - world.parkRoad.mouthSt) < 6f && r.cls == "service") continue;
                int st = Mathf.Clamp(Mathf.RoundToInt(r.st / Spacing), 0, pts.Length - 1);
                float roadY = pts[st].y - 0.12f;
                var line = WorldPts(r.xz);
                for (int i = 0; i < line.Length; i++) line[i].y = r.y[i];
                // its length along, from the first point (on or by the centreline)
                var acc = new float[line.Length];
                for (int i = 1; i < line.Length; i++) acc[i] = acc[i - 1] + Vector2.Distance(new Vector2(line[i].x, line[i].z), new Vector2(line[i - 1].x, line[i - 1].z));
                float reach = halfW + 24f, hw = Mathf.Max(r.w * 0.5f + 2f, 7f), ease = 6f;
                float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
                for (int i = 0; i < line.Length && acc[i] <= reach + 12f; i++) { x0 = Mathf.Min(x0, line[i].x); x1 = Mathf.Max(x1, line[i].x); z0 = Mathf.Min(z0, line[i].z); z1 = Mathf.Max(z1, line[i].z); }
                int c0 = Mathf.Max(0, (int)((x0 - hw - ease - m.originX) / m.cell)), c1 = Mathf.Min(m.cols - 1, (int)((x1 + hw + ease - m.originX) / m.cell) + 1);
                int r0 = Mathf.Max(0, (int)((z0 - hw - ease - m.originZ) / m.cell)), r1 = Mathf.Min(m.rows - 1, (int)((z1 + hw + ease - m.originZ) / m.cell) + 1);
                bool any = false;
                for (int rr = r0; rr <= r1; rr++)
                    for (int cc = c0; cc <= c1; cc++)
                    {
                        float x = m.originX + cc * m.cell, z = m.originZ + rr * m.cell;
                        // the road's own bed is the road's
                        if (StageCorridor(x, z, halfW + 2.5f, out RoadFoot rf) && rf.d < halfW + 2.5f) continue;
                        // nearest point on the side road's first stretch
                        float best = float.MaxValue, along = 0f, sideY = roadY;
                        for (int i = 0; i + 1 < line.Length && acc[i] <= reach + 12f; i++)
                        {
                            float dx = line[i + 1].x - line[i].x, dz = line[i + 1].z - line[i].z, L2 = dx * dx + dz * dz;
                            float t = L2 > 1e-6f ? Mathf.Clamp01(((x - line[i].x) * dx + (z - line[i].z) * dz) / L2) : 0f;
                            float ex = line[i].x + dx * t - x, ez = line[i].z + dz * t - z, d2 = ex * ex + ez * ez;
                            if (d2 < best) { best = d2; along = acc[i] + t * Mathf.Sqrt(L2); sideY = Mathf.Lerp(line[i].y, line[i + 1].y, t); }
                        }
                        float perp = Mathf.Sqrt(best);
                        if (perp > hw + ease || along > reach) continue;
                        // from the road's edge height onto the side road's own profile over the first 16 m
                        float target = Mathf.Lerp(roadY, sideY, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(halfW, halfW + 16f, along)));
                        int k = rr * m.cols + cc;
                        float have = demNear[k] * 0.1f;
                        if (have <= target + 0.05f) continue;
                        float keep = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(hw, hw + ease, perp));
                        // the notch eases out at its far end too
                        keep = Mathf.Max(keep, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(reach - 6f, reach, along)));
                        short want = (short)Mathf.RoundToInt((target + (have - target) * keep) * 10f);
                        if (want < demNear[k]) { demNear[k] = want; lowered++; any = true; }
                    }
                if (any) mouths++;
            }
            Log($"Stage world mouth notches: {mouths} side roads notched through the bank, {lowered} near cells lowered to their profile (PSX_LURE_MOUTHGAP).");
            return lowered;
        }

        /// <summary>
        /// A MOUTH IN A MAPPED RAIL (PSX_LURE_MOUTHGAP), from the roadside plan:
        /// the map's guardrail ways run unbroken past ten side roads, so the
        /// planner railed them shut and round 1 left those mouths out. A real
        /// rail stops before a side road. Where every station the mouth needs
        /// (its half width and one more each way, as the mouth builder asks)
        /// is warranted by the mapped rail alone (reason 8: no critical fall,
        /// no water, no deck, no approach), those stations are left unwalled.
        /// Lake Lure's own frame only.
        /// </summary>
        internal static void LureMouthGaps(int s, bool[] want, byte[] reason)
        {
            if (world == null || world.roads == null || world.stage != StagePrefix || !WorldSwitch("PSX_LURE_MOUTHGAP") || !WorldSwitch("PSX_LURE_MOUTHS")) return;
            int n = want.Length, cleared = 0, mouths = 0;
            foreach (var r in world.roads)
            {
                if (r.xz == null || r.xz.Length < 6) continue;
                if (world.parkRoad != null && Mathf.Abs(r.st - world.parkRoad.mouthSt) < 6f && r.cls == "service") continue;
                if (SideIx(-r.side) != s) continue;   // the bake's +1 is LEFT; the builder's +1 is the right-hand side
                int st = Mathf.RoundToInt(r.st / Spacing), reach = Mathf.CeilToInt(r.w * 0.5f / Spacing) + 1;
                bool any = false, railOnly = true;
                for (int k = st - reach; k <= st + reach; k++)
                    if (k >= 0 && k < n && want[k]) { any = true; if (reason[k] != 8) { railOnly = false; break; } }
                if (!any || !railOnly) continue;
                for (int k = st - reach; k <= st + reach; k++) if (k >= 0 && k < n && want[k]) { want[k] = false; cleared++; }
                mouths++;
            }
            if (mouths > 0) Log($"Stage world mouth gaps ({(s == 0 ? "left" : "right")}): {mouths} side roads through a mapped rail, {cleared} stations left unwalled for them (PSX_LURE_MOUTHGAP).");
        }

        // ------------------------------------------------------- keep-out
        /// <summary>From BuildWorldKeepOut: the open ground (bit 8) and the
        /// granite's cells.</summary>
        static void WorldLandKeepOut(byte[] mask)
        {
            worldCliffKeep = null;
            if (WorldSwitch("PSX_LURE_GRANITE") && world.cliffs != null && world.cliffs.Length >= 6)
            {
                worldCliffKeep = new HashSet<long>();
                for (int k = 0; k + 5 < world.cliffs.Length; k += 6)
                {
                    if (!GraniteCellOn(world.cliffs, k)) continue;
                    int cx = Mathf.FloorToInt(world.cliffs[k] / CliffCell), cz = Mathf.FloorToInt(world.cliffs[k + 1] / CliffCell);
                    for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++) worldCliffKeep.Add(CliffKey(cx + dx, cz + dz));
                }
            }
            if (!WorldSwitch("PSX_LURE_OPEN")) return;
            bool own = world.stage == StagePrefix;
            int areas = 0, yards = 0, lawnsBefore = 0;
            if (world.open != null)
                foreach (var o in world.open)
                    if (o.xz != null && o.xz.Length >= 6)
                    {
                        // the marina's land keeps its big shore trees (the video at 8:45): parkland, not a lawn
                        // (round 2 kept the marina's big shore trees as parkland; round 3, the video at 8:45: the docks and the
                        // covered slips show over the rail, so the marina's land is open - PSX_LURE_VIDEOLOOK=0: parkland)
                        WorldFill(mask, new List<Vector3[]> { WorldPts(o.xz) }, o.kind == "marina" && Environment.GetEnvironmentVariable("PSX_LURE_VIDEOVIEWS") == "0" ? KeepPark : KeepOpen, 0);
                        areas++;
                    }
            if (world.buildings != null)
                foreach (var b in world.buildings)
                {
                    if (b.xz == null || b.xz.Length < 6) continue;
                    string zone = b.zone ?? "lake";
                    bool town = zone == "downtown" || zone == "village" || zone == "inlet" || zone == "batcave";
                    // a yard round it: 12 m in a town, 6 m by the lake road and in the gorge
                    WorldFill(mask, new List<Vector3[]> { WorldPts(b.xz) }, KeepOpen, town ? 4 : 2);
                    yards++;
                    // the lawn between a town building and the road it fronts (the inn across its lawn)
                    if (!town || b.dist > 120f || (b.fx * b.fx + b.fz * b.fz) < 0.25f) continue;
                    var ring = WorldPts(b.xz);
                    Vector3 cen = Vector3.zero; foreach (var p in ring) cen += p; cen /= ring.Length;
                    Vector3 dir = new Vector3(b.fx, 0f, b.fz).normalized, across = new Vector3(-dir.z, 0f, dir.x);
                    float lo = float.MaxValue, hi = float.MinValue;
                    foreach (var p in ring) { float u = Vector3.Dot(p - cen, across); lo = Mathf.Min(lo, u); hi = Mathf.Max(hi, u); }
                    float half = Mathf.Clamp((hi - lo) * 0.5f + 4f, 6f, 34f);
                    Vector3 c0 = cen + across * ((lo + hi) * 0.5f);
                    WorldBand(mask, new[] { c0, c0 + dir * b.dist }, half, KeepOpen);
                    lawnsBefore++;
                }
            // the town streets themselves (parkland): 36 m either side downtown, 18 m in the villages - and only
            // where the town is, within 60 m along the road of a building that fronts it (the village's wooded
            // outskirts keep their trees, as at 10:05)
            if (own)
            {
                var pts = track.stagePts;
                var fronted = new bool[pts.Length];
                if (world.buildings != null)
                    foreach (var b in world.buildings)
                    {
                        if (b.dist > 80f) continue;
                        int c = Mathf.RoundToInt(b.st / Spacing), reach = Mathf.CeilToInt(60f / Spacing);
                        for (int i = Mathf.Max(0, c - reach); i <= Mathf.Min(pts.Length - 1, c + reach); i++) fronted[i] = true;
                    }
                foreach (var zr in WorldStreets)
                {
                    int i0 = Mathf.Max(0, (int)(zr.x / Spacing)), i1 = Mathf.Min(pts.Length - 1, (int)(zr.y / Spacing));
                    var line = new List<Vector3>();
                    for (int i = i0; i <= i1 + 1; i++)
                    {
                        if (i <= i1 && fronted[i]) { line.Add(pts[i]); continue; }
                        if (line.Count >= 2) WorldBand(mask, line.ToArray(), zr.x < 6000f ? 36f : 18f, KeepPark);
                        line.Clear();
                    }
                }
            }
            else if (world.streets != null)
                foreach (var r in world.streets) if (r.xz != null && r.xz.Length >= 4) WorldBand(mask, WorldPts(r.xz), 18f, KeepPark);
            // round 3 (owner's video 8:15, PSX_LURE_VIDEOLOOK): the inn's lawn open from the road, 5,240-5,470 m, out to 85 m on
            // the inn's side - the round-2 parkland groves stood between the camera and the inn
            if (own && WorldSwitch("PSX_LURE_VIDEOLOOK"))
            {
                var pts = track.stagePts;
                var line = new List<Vector3>();
                for (int i = Mathf.Max(0, (int)(5240f / Spacing)); i <= Mathf.Min(pts.Length - 1, (int)(5470f / Spacing)); i++)
                {
                    Vector3 a = pts[Mathf.Max(0, i - 1)], b2 = pts[Mathf.Min(pts.Length - 1, i + 1)];
                    Vector3 t = b2 - a; t.y = 0f; t.Normalize();
                    Vector3 left = new Vector3(-t.z, 0f, t.x);
                    line.Add(pts[i] + left * 44f);
                }
                if (line.Count >= 2) WorldBand(mask, line.ToArray(), 42f, KeepOpen);
                // 6:00 and 1:20: the lake shows through thin trees on the right (parkland, one grove in five), and at 1:20
                // a lawn lies behind the garden wall
                // (lure3c 12-03) DEFAULT ON (PSX_LURE_VIDEOVIEWS=0: round 2's woods): proven with 0 plants through solids;
                // and at 6:00 the strip between the road's right edge and the shore (6-22 m out) is open ground, as the
                // video shows the water under the canopy there
                if (Environment.GetEnvironmentVariable("PSX_LURE_VIDEOVIEWS") != "0")
                foreach (var (m0, m1, side) in new[] { (3560f, 3760f, 1f), (515f, 605f, 1f) })
                {
                    if (m0 == 3560f)
                    {
                        var strip = new List<Vector3>();
                        for (int i = Mathf.Max(0, (int)(3580f / Spacing)); i <= Mathf.Min(pts.Length - 1, (int)(3740f / Spacing)); i++)
                        {
                            Vector3 a = pts[Mathf.Max(0, i - 1)], b2 = pts[Mathf.Min(pts.Length - 1, i + 1)];
                            Vector3 t = b2 - a; t.y = 0f; t.Normalize();
                            strip.Add(pts[i] + new Vector3(t.z, 0f, -t.x) * 14f);
                        }
                        if (strip.Count >= 2) WorldBand(mask, strip.ToArray(), 8f, KeepOpen);
                    }
                    var band = new List<Vector3>();
                    for (int i = Mathf.Max(0, (int)(m0 / Spacing)); i <= Mathf.Min(pts.Length - 1, (int)(m1 / Spacing)); i++)
                    {
                        Vector3 a = pts[Mathf.Max(0, i - 1)], b2 = pts[Mathf.Min(pts.Length - 1, i + 1)];
                        Vector3 t = b2 - a; t.y = 0f; t.Normalize();
                        Vector3 right = new Vector3(t.z, 0f, -t.x);
                        band.Add(pts[i] + right * (side * 24f));
                    }
                    if (band.Count >= 2) WorldBand(mask, band.ToArray(), 19f, KeepPark);
                }
            }
            int n8 = 0; foreach (var v in mask) if ((v & (KeepOpen | KeepPark)) != 0) n8++;
            Log($"Stage world open ground: {areas} mapped areas, {yards} yards, {lawnsBefore} lawns before town buildings, the town streets' bands - " +
                $"{n8 * WorldKeepCell * WorldKeepCell / 1e6f:0.000} km2 the forest leaves open; granite keep-out {(worldCliffKeep?.Count ?? 0)} cells of 12 m.");
        }

        // ------------------------------------------------ round 3: the video
        /// <summary>A building matched to the owner's 2022 video at a locked pose
        /// (r3/poses_r3.json), and what the video shows of it.</summary>
        internal class LureLook { public string wall, roof; public float pitch = -1f; public int floors; public bool noPorch, street; }
        static readonly Dictionary<int, LureLook> VideoLooks = new Dictionary<int, LureLook>
        {
            // 9:45: the single-storey white shop with the flat roof and the gravel lot, under the granite dome - at the
            // lot's level (the lidar under its back rises 5.6 m into the dome's foot; round 2 stood it on posts above it)
            [43] = new LureLook { wall = "paint", pitch = 0f, floors = 1, noPorch = true, street = true },
            // 11:25, Chimney Rock's Main Street, the uphill (right-hand) fronts nearest the camera: the log-sided shop
            // with the red roof, then the green-gabled shops with their porches and balconies
            // (lure3c 12-03: at the sidewalk - the video's uphill fronts stand at street level, the game's stood up a bare
            // bank; their footprints sit within 0.6 m of the road's height, so the pad only cuts the bank back)
            [18] = new LureLook { wall = "cedar", roof = "metalred", pitch = 32f, floors = 2, street = true },   // (lure3c: mid-brown logs; dark wood read black)
            [6] = new LureLook { wall = "siding", roof = "metalgreen", pitch = 34f, floors = 2, street = true },
            [5] = new LureLook { wall = "siding", roof = "metalgreen", pitch = 34f, floors = 2, street = true },
            [4] = new LureLook { street = true },
            [19] = new LureLook { street = true },
            [21] = new LureLook { street = true },
        };
        /// <summary>The pole line's side where the owner's video shows it (+1 right, -1 left, 0: round 1's rule, the
        /// higher ground): right above the lake at 6:00 and into downtown at 7:43, left from the marina through
        /// the inlet and Chimney Rock village (8:45, 9:45, 10:05, 11:25). PSX_LURE_VIDEOPOLES=0: round 1.</summary>
        static float VideoPoleSide(float m)
        {
            if (world == null || world.stage != StagePrefix || !LureOptIn("PSX_LURE_VIDEOPOLES")) return 0f;
            if (m >= 3450f && m <= 3850f) return 1f;
            if (m >= 4780f && m <= 5020f) return 1f;
            if (m >= 5560f && m <= 7700f) return -1f;
            return 0f;
        }

        /// <summary>The pad a street-level building of the video stands on (round 3): the near grid under its footprint,
        /// grown 6 m, lowered (never raised) to its street's level, so the white shop at 9:45 sits on its lot with
        /// the slope cut behind it instead of floating over it.</summary>
        static void WorldVideoPads()
        {
            if (!WorldSwitch("PSX_LURE_VIDEOLOOK") || world.buildings == null || demNear == null) return;
            var m = demNearMeta; var pts = track.stagePts; int lowered = 0;
            foreach (var kv in VideoLooks)
            {
                if (!kv.Value.street || kv.Key >= world.buildings.Length) continue;
                var b = world.buildings[kv.Key];
                var ring = WorldPts(b.xz);
                float y = pts[Mathf.Clamp(Mathf.RoundToInt(b.st / Spacing), 0, pts.Length - 1)].y + 0.05f;
                float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
                foreach (var p in ring) { x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); z0 = Mathf.Min(z0, p.z); z1 = Mathf.Max(z1, p.z); }
                const float grow = 6f;
                for (int r = Mathf.Max(0, (int)((z0 - grow - m.originZ) / m.cell)); r <= Mathf.Min(m.rows - 1, (int)((z1 + grow - m.originZ) / m.cell) + 1); r++)
                    for (int c = Mathf.Max(0, (int)((x0 - grow - m.originX) / m.cell)); c <= Mathf.Min(m.cols - 1, (int)((x1 + grow - m.originX) / m.cell) + 1); c++)
                    {
                        float x = m.originX + c * m.cell, z = m.originZ + r * m.cell;
                        // inside the footprint or within the growth of it
                        bool inside = false;
                        for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++)
                            if ((ring[i].z > z) != (ring[j].z > z) && x < ring[j].x + (z - ring[j].z) / (ring[i].z - ring[j].z) * (ring[i].x - ring[j].x)) inside = !inside;
                        if (!inside)
                        {
                            float best = float.MaxValue;
                            for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++)
                            {
                                float dx = ring[i].x - ring[j].x, dz = ring[i].z - ring[j].z, L2 = dx * dx + dz * dz;
                                float t = L2 > 1e-6f ? Mathf.Clamp01(((x - ring[j].x) * dx + (z - ring[j].z) * dz) / L2) : 0f;
                                float ex = ring[j].x + dx * t - x, ez = ring[j].z + dz * t - z;
                                best = Mathf.Min(best, ex * ex + ez * ez);
                            }
                            if (best > grow * grow) continue;
                        }
                        int k = r * m.cols + c;
                        short want = (short)Mathf.RoundToInt(y * 10f);
                        if (want < demNear[k]) { demNear[k] = want; lowered++; }
                    }
            }
            Log($"Stage world video pads: {lowered} near cells lowered to the street under the video's street-level buildings (the white shop at 9:45).");
        }

        /// <summary>
        /// THE PALE ROAD (lure3c, 12-03; PSX_LURE_PALEROAD, default on, =0 = the city's old asphalt). In the owner's
        /// 2022 video US 64/74A is pale, sun-bleached grey: its lane reads 0.65-1.31x the frame's mean luma (mean
        /// 1.06) where the game's old asphalt read 0.29-0.57x (mean 0.50), and brown where the video's is neutral.
        /// The Lake Lure stage's tarmac takes a copy of its road texture with the bare asphalt (luma under 120 of
        /// 255) lifted 1.75x in sRGB and made neutral grey; the paint is left exactly as painted. A build-time
        /// switch (the scene build writes the copy, <c>city_road_track_lurepale_*</c>).
        /// </summary>
        internal static string LurePaleRoad(string texPath)
        {
            if (StagePrefix != "lure" || !WorldSwitch("PSX_LURE_PALEROAD") || texPath == null || !texPath.Contains("_asphalt_")) return texPath;
            // once a process: the copy depends only on its source, which the build paints the same every time
            if (lurePaleDone.TryGetValue(texPath, out string done) && AssetDatabase.LoadAssetAtPath<Texture2D>(done) != null) return done;
            string src = ProjectRootPath(texPath);
            if (!System.IO.File.Exists(src)) return texPath;
            // (the track's own texture, and the town streets' junction asphalt that meets it)
            string outPath = texPath.Contains("/city_road_track_") ? texPath.Replace("/city_road_track_", "/city_road_track_lurepale_")
                           : texPath.Replace("/city_road_", "/city_road_lurepale_");
            if (outPath == texPath) return texPath;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!tex.LoadImage(System.IO.File.ReadAllBytes(src))) { UnityEngine.Object.DestroyImmediate(tex); return texPath; }
            var px = tex.GetPixels32();
            int lifted = 0;
            for (int i = 0; i < px.Length; i++)
            {
                var p = px[i];
                float l = 0.2126f * p.r + 0.7152f * p.g + 0.0722f * p.b;
                if (l >= 120f) continue;   // the paint (white 196+, yellow 140+)
                float o = Mathf.Min(235f, l * 1.75f);
                px[i] = new Color32((byte)Mathf.RoundToInt(o * 0.99f), (byte)Mathf.RoundToInt(o), (byte)Mathf.Min(255, Mathf.RoundToInt(o * 1.02f)), p.a);
                lifted++;
            }
            tex.SetPixels32(px); tex.Apply();
            byte[] png = tex.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(tex);
            string dst = ProjectRootPath(outPath);
            bool same = System.IO.File.Exists(dst) && System.Linq.Enumerable.SequenceEqual(System.IO.File.ReadAllBytes(dst), png);
            if (!same) System.IO.File.WriteAllBytes(dst, png);
            AssetDatabase.ImportAsset(outPath, ImportAssetOptions.ForceUpdate);
            var si = AssetImporter.GetAtPath(texPath) as TextureImporter;
            var di = AssetImporter.GetAtPath(outPath) as TextureImporter;
            if (si != null && di != null)
            {
                var ts = new TextureImporterSettings();
                si.ReadTextureSettings(ts); di.SetTextureSettings(ts);
                di.maxTextureSize = si.maxTextureSize; di.textureCompression = si.textureCompression;
                di.SaveAndReimport();
            }
            Log($"Lake Lure pale road: {System.IO.Path.GetFileName(outPath)} ({lifted} of {px.Length} asphalt texels lifted 1.75x, neutral; paint kept).");
            lurePaleDone[texPath] = outPath;
            return outPath;
        }
        static readonly Dictionary<string, string> lurePaleDone = new Dictionary<string, string>();

        /// <summary>PSX_LURE_VIDEOLOOK=0: the building as round 2 built it.</summary>
        static LureLook VideoLook(int i) => WorldSwitch("PSX_LURE_VIDEOLOOK") && VideoLooks.TryGetValue(i, out var l) ? l : null;

        /// <summary>
        /// THE SIGNS IN THE VIDEO'S VIEW (PSX_LURE_VIDEOSIGNS): at 8:15 the
        /// in-street yield-to-pedestrians sign on the centre line at the inn's
        /// crosswalk; at 1:20 the two signs on one post and the single sign
        /// beyond it on the left of the bend, their grey backs to us (they face
        /// the traffic coming the other way).
        /// </summary>
        static void BuildVideoSigns(List<Vector3> pts, Transform parent)
        {
            if (!WorldSwitch("PSX_LURE_VIDEOSIGNS")) return;
            var buf = new TownBuf();
            float halfW = RoadWidth * 0.5f;
            int n = 0;
            // the in-street sign: on the centre line at the crosswalk nearest the inn's front
            if (world.crossings != null)
            {
                float best = -1f;
                foreach (float m in world.crossings) if (m > 5250f && m < 5450f && (best < 0f || Mathf.Abs(m - 5345f) < Mathf.Abs(best - 5345f))) best = m;
                if (best > 0f)
                {
                    int i = StationAt(best);
                    Vector3 c = pts[i], fw = pts[Mathf.Min(pts.Count - 1, i + 1)] - pts[Mathf.Max(0, i - 1)]; fw.y = 0f; fw.Normalize();
                    Vector3 rt = new Vector3(fw.z, 0f, -fw.x);
                    float y = DrapeY(c.x, c.z);
                    // the flexible post: white, with its yellow band and the sign panel on it
                    buf.Box("paint", new Vector3(c.x, y + 0.55f, c.z), rt, Vector3.up, fw, 0.05f, 0.55f, 0.05f);
                    buf.Box("paint", new Vector3(c.x, y + 0.75f, c.z), rt, Vector3.up, fw, 0.16f, 0.32f, 0.02f);
                    buf.Box("yellow", new Vector3(c.x, y + 0.98f, c.z), rt, Vector3.up, fw, 0.165f, 0.07f, 0.025f);
                    buf.Box("black", new Vector3(c.x, y + 0.62f, c.z), rt, Vector3.up, fw, 0.11f, 0.07f, 0.025f);
                    n++;
                }
            }
            // 1:20: sign backs on the left of the bend (the left is -1 here: RightAt points right)
            foreach (var (m, panels) in new[] { (545f, 2), (578f, 1) })
            {
                int i = StationAt(m);
                Vector3 rt = RightAt(pts, i), fw = pts[Mathf.Min(pts.Count - 1, i + 1)] - pts[Mathf.Max(0, i - 1)]; fw.y = 0f; fw.Normalize();
                Vector3 c = pts[i] - rt * (halfW + 3.2f);
                if (StageKeepOut(c.x, c.z) && (WorldKeepBits(c.x, c.z) & 6) != 0) continue;
                float y = DrapeY(c.x, c.z) - 0.3f, top = y + 0.3f + 2.4f + panels * 0.8f;
                buf.Box("galv", new Vector3(c.x, (y + top) * 0.5f, c.z), rt, Vector3.up, fw, 0.04f, (top - y) * 0.5f, 0.04f);
                for (int k = 0; k < panels; k++)
                    buf.Box("galv", new Vector3(c.x, top - 0.42f - k * 0.82f, c.z) + fw * 0.05f, rt, Vector3.up, fw, 0.3f, 0.38f, 0.015f);
                n++;
            }
            // 9:45: the gravel lot between the road and the white shop's front (the trucks park on it)
            if (WorldSwitch("PSX_LURE_VIDEOLOOK") && world.buildings != null && world.buildings.Length > 43)
            {
                var b = world.buildings[43];
                var ring = new List<Vector3>(WorldPts(b.xz));
                float sa = 0f; for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++) sa += (ring[j].x - ring[i].x) * (ring[j].z + ring[i].z);
                if (sa > 0f) ring.Reverse();
                Vector3 toRoad = new Vector3(b.fx, 0f, b.fz).normalized;
                int f0 = PorchFront(ring, toRoad, out int f1);
                if (f0 >= 0)
                {
                    Vector3 a = ring[f0], c = ring[(f1 + 1) % ring.Count];
                    Vector3 dir = (c - a); dir.y = 0f; float len = dir.magnitude; dir /= len;
                    Vector3 outN = new Vector3(-dir.z, 0f, dir.x);
                    int lots = 0;
                    for (float u = 0f; u < len - 0.01f; u += 2f)
                    {
                        float u1 = Mathf.Min(len, u + 2f);
                        Vector3 p0 = a + dir * u, p1 = a + dir * u1;
                        for (float e = 0.2f; e < 40f; e += 2f)
                        {
                            Vector3 q00 = p0 + outN * e, q10 = p1 + outN * e, q01 = p0 + outN * (e + 2f), q11 = p1 + outN * (e + 2f);
                            if (StageCorridor(q01.x, q01.z, halfW + 2.6f, out _) || StageCorridor(q11.x, q11.z, halfW + 2.6f, out _)) break;
                            Vector3 A = new Vector3(q00.x, DrapeY(q00.x, q00.z) + 0.045f, q00.z), B = new Vector3(q10.x, DrapeY(q10.x, q10.z) + 0.045f, q10.z);
                            Vector3 C2 = new Vector3(q11.x, DrapeY(q11.x, q11.z) + 0.045f, q11.z), D = new Vector3(q01.x, DrapeY(q01.x, q01.z) + 0.045f, q01.z);
                            // facing up: the ring is clockwise, so a -> along the wall -> outward runs counter-clockwise
                            buf.Quad("gravel", A, B, C2, D, new Vector2(A.x / 4f, A.z / 4f), new Vector2(B.x / 4f, B.z / 4f), new Vector2(C2.x / 4f, C2.z / 4f), new Vector2(D.x / 4f, D.z / 4f));
                            lots++;
                        }
                    }
                    if (lots > 0) n++;
                }
            }
            // 1:20: the low dry-stone garden wall on the right of the bend, a lawn behind it (visual: 6 m out, no collider)
            if (LureOptIn("PSX_LURE_VIDEOWALL"))
            {
                Vector3 prev = Vector3.zero; bool have = false;
                for (float m = 522f; m <= 600f; m += 2f)
                {
                    int i = StationAt(m);
                    Vector3 rt = RightAt(pts, i), p = pts[i] + rt * (halfW + 6.2f);
                    if ((WorldKeepBits(p.x, p.z) & 7) != 0) { have = false; continue; }
                    p.y = DrapeY(p.x, p.z);
                    if (have)
                    {
                        Vector3 d = p - prev; d.y = 0f; float L = d.magnitude;
                        if (L > 0.1f)
                        {
                            Vector3 mid = (p + prev) * 0.5f; d /= L;
                            buf.Box("stone", new Vector3(mid.x, mid.y + 0.25f, mid.z), d, Vector3.up, new Vector3(-d.z, 0f, d.x), L * 0.5f + 0.05f, 0.55f, 0.28f, 0.5f);
                        }
                    }
                    prev = p; have = true;
                }
                n++;
            }
            TownEmit(buf, "VideoSigns", parent);
            Log($"Stage world video details: {n} (8:15 the in-street pedestrian sign, 1:20 the sign backs and the stone garden wall, 9:45 the shop's gravel lot).");
        }

        // ----------------------------------------------------------- build
        /// <summary>From BuildStageWorld, after the town: lawns and the beach,
        /// the granite, the marina's piers.</summary>
        static void BuildWorldLand(List<Vector3> pts, Transform parent)
        {
            Physics.SyncTransforms();
            if (WorldSwitch("PSX_LURE_OPEN")) BuildWorldLawns(parent);
            if (WorldSwitch("PSX_LURE_GRANITE")) BuildWorldGranite(parent);
            if (WorldSwitch("PSX_LURE_MARINA") && world.stage == StagePrefix) BuildWorldPiers(parent);
            if (world.stage == StagePrefix) BuildVideoSigns(pts, parent);
        }

        // ------------------------------------------------------------ lawns
        /// <summary>(verge-1217 round 3) PSX_LAWN_FINE=0: the lawn draped at its 3 m cells' corners only, as before.</summary>
        static bool LawnFine => Environment.GetEnvironmentVariable("PSX_LAWN_FINE") != "0";
        const int LawnSub = 3; const float LawnStep = WorldKeepCell / LawnSub;
        static void BuildWorldLawns(Transform parent)
        {
            if (worldKeep == null) return;
            // the beach's cells (sand, not grass)
            var beach = new byte[worldKeep.Length];
            if (world.open != null)
                foreach (var o in world.open)
                    if (o.kind == "beach" && o.xz != null && o.xz.Length >= 6) WorldFill(beach, new List<Vector3[]> { WorldPts(o.xz) }, 1, 0);
            float halfW = RoadWidth * 0.5f;
            bool own = world.stage == StagePrefix;
            int cols1 = worldKeepCols + 1;
            var cornerY = new Dictionary<int, float>();
            float CornerY(int c, int r)
            {
                int key = r * cols1 + c;
                if (!cornerY.TryGetValue(key, out float y))
                {
                    float x = worldKeepX0 + c * WorldKeepCell, z = worldKeepZ0 + r * WorldKeepCell;
                    cornerY[key] = y = DrapeY(x, z);
                }
                return y;
            }
            const float Tile = 240f;
            // (verge-1217 round 3) the fine drape's heights, on a 1 m grid
            var fineY = new Dictionary<long, float>();
            float FineY(float x, float z)
            {
                long key = ((long)Mathf.RoundToInt(x * 4f) << 32) ^ (uint)Mathf.RoundToInt(z * 4f);
                if (!fineY.TryGetValue(key, out float y)) fineY[key] = y = DrapeY(x, z);
                return y;
            }
            var bufs = new Dictionary<long, TownBuf>();
            int grass = 0, sand = 0, steep = 0;
            var lawn = new byte[worldKeep.Length];
            for (int r = 0; r < worldKeepRows; r++)
                for (int c = 0; c < worldKeepCols; c++)
                {
                    int idx = r * worldKeepCols + c;
                    byte v = worldKeep[idx];
                    if ((v & (KeepOpen | KeepPark)) == 0 || (v & 3) != 0) continue;
                    float cxw = worldKeepX0 + (c + 0.5f) * WorldKeepCell, czw = worldKeepZ0 + (r + 0.5f) * WorldKeepCell;
                    if ((v & 4) != 0 && (own || !NearStreet(cxw, czw, 1.6f))) continue;
                    float x = worldKeepX0 + (c + 0.5f) * WorldKeepCell, z = worldKeepZ0 + (r + 0.5f) * WorldKeepCell;
                    if (CliffKeepAt(x, z)) continue;
                    // a cell clear of the water and of side roads and lots (their decals' edges); in another stage's
                    // frame Main Street's own band does not count - the lawn comes to 1.6 m off its asphalt, under
                    // the sidewalks (round 1 left 4.5 m of bare ground there: the coordinator's 'sandy ground')
                    bool edge = false;
                    for (int dr = -1; dr <= 1 && !edge; dr++)
                        for (int dc = -1; dc <= 1 && !edge; dc++)
                        {
                            int r2 = r + dr, c2 = c + dc;
                            if (r2 < 0 || c2 < 0 || r2 >= worldKeepRows || c2 >= worldKeepCols) continue;
                            byte nv = worldKeep[r2 * worldKeepCols + c2];
                            if ((nv & 1) != 0) { if (!Town3On || beach[idx] == 0) edge = true; }   // (bldgmtn: a beach goes down to its water)
                            else if ((nv & 4) != 0 && (own || !NearStreet(worldKeepX0 + (c2 + 0.5f) * WorldKeepCell, worldKeepZ0 + (r2 + 0.5f) * WorldKeepCell, 1.6f))) edge = true;
                        }
                    if (edge) continue;
                    if (!own && NearStreet(x, z, 3.1f)) continue;
                    // off the tarmac, its verge strip and the town's sidewalks
                    if (StageCorridor(x, z, halfW + 6f, out RoadFoot f))
                    {
                        float m = f.station * Spacing;
                        bool walk = own && ((m > 5080f && m < 6020f) || (m > 6930f && m < 8020f));
                        if (f.d < halfW + (walk ? 4.4f : 3.2f)) continue;
                        if (BridgeAt(f.station) > 0f) continue;
                    }
                    // (bldgmtn) TOWN 3: no lawn between the road and the foot of a bank: a yard ends at the top of its bank (scraps of it lay on the shoulder)
                    if (Town3On && own && T3LawnFoot(x, z, halfW + 11f)) { steep++; continue; }
                    float y00 = CornerY(c, r), y10 = CornerY(c + 1, r), y11 = CornerY(c + 1, r + 1), y01 = CornerY(c, r + 1);
                    float lo = Mathf.Min(Mathf.Min(y00, y10), Mathf.Min(y11, y01)), hi = Mathf.Max(Mathf.Max(y00, y10), Mathf.Max(y11, y01));
                    if (hi - lo > 2.2f) { steep++; continue; }   // a lawn on a 36-degree bank is not a lawn
                    // (bldgmtn) TOWN 3: nor one whose middle climbs a cut bank its four corners miss (green cones against the bank)
                    if (Town3On && T3LawnSteep(worldKeepX0 + c * WorldKeepCell, worldKeepZ0 + r * WorldKeepCell)) { steep++; continue; }
                    if (LwOn && own && beach[idx] == 0 && LwBank(worldKeepX0 + c * WorldKeepCell, worldKeepZ0 + r * WorldKeepCell, halfW)) { steep++; continue; }
                    lawn[idx] = (byte)(beach[idx] != 0 ? 2 : 1);
                }
            // (bldgmtn) TOWN 3: no scraps of lawn (the yards' rings left 3 to 20 cells of flat green in the leaves), none over a forecourt
            bool t3lawn = Town3On; int scraps = t3lawn ? T3LawnPatches(lawn, 56) : 0, edges = 0; bool lw = LwOn; int grown = lw ? LwBegin(lawn, beach, halfW, own) : 0;
            // the cells, the staircase's outer corners cut on the diagonal (a lawn's edge is not a 3 m staircase)
            bool Lawn(int c2, int r2) => c2 >= 0 && r2 >= 0 && c2 < worldKeepCols && r2 < worldKeepRows && lawn[r2 * worldKeepCols + c2] != 0;
            for (int r = 0; r < worldKeepRows; r++)
                for (int c = 0; c < worldKeepCols; c++)
                {
                    int idx = r * worldKeepCols + c;
                    // (12-23) TOWN 3: the lawn as one sheet that thins to nothing past its cells
                    bool sheet = false; if (lw) for (int dr = -1; dr <= 1 && !sheet; dr++) for (int dc = -1; dc <= 1 && !sheet; dc++) sheet = c + dc >= 0 && r + dr >= 0 && c + dc < worldKeepCols && r + dr < worldKeepRows && lawn[(r + dr) * worldKeepCols + c + dc] == 1;
                    if (lawn[idx] == 0 && !sheet) continue;
                    float x = worldKeepX0 + (c + 0.5f) * WorldKeepCell, z = worldKeepZ0 + (r + 0.5f) * WorldKeepCell;
                    float y00 = CornerY(c, r), y10 = CornerY(c + 1, r), y11 = CornerY(c + 1, r + 1), y01 = CornerY(c, r + 1);
                    long tk = ((long)Mathf.FloorToInt(x / Tile) << 32) ^ (uint)Mathf.FloorToInt(z / Tile);
                    if (!bufs.TryGetValue(tk, out var buf)) bufs[tk] = buf = new TownBuf();
                    float x0 = x - WorldKeepCell * 0.5f, z0 = z - WorldKeepCell * 0.5f, x1 = x0 + WorldKeepCell, z1 = z0 + WorldKeepCell;
                    const float lift = 0.05f;
                    var a = new Vector3(x0, y00 + lift, z0); var b2 = new Vector3(x0, y01 + lift, z1);
                    var cc = new Vector3(x1, y11 + lift, z1); var d = new Vector3(x1, y10 + lift, z0);
                    bool isSand = lawn[idx] == 2;
                    if (sheet) { LwCell(buf, c, r, halfW, own); if (lawn[idx] == 1) grass++; }
                    if (lw && !isSand) continue;
                    string k = isSand ? "sand" : "grass";
                    Vector2 ua = new Vector2(x0 / 4f, z0 / 4f), ub = new Vector2(x0 / 4f, z1 / 4f), uc = new Vector2(x1 / 4f, z1 / 4f), ud = new Vector2(x1 / 4f, z0 / 4f);
                    bool nN = !Lawn(c, r + 1), nS = !Lawn(c, r - 1), nE = !Lawn(c + 1, r), nW = !Lawn(c - 1, r);
                    int open = (nN ? 1 : 0) + (nS ? 1 : 0) + (nE ? 1 : 0) + (nW ? 1 : 0);
                    if (t3lawn && isSand && LawnFine) { T3BeachCell(buf, c, r, lift, (ca, ra) => ca >= 0 && ra >= 0 && ca < worldKeepCols && ra < worldKeepRows ? lawn[ra * worldKeepCols + ca] : 0); sand++; continue; }
                    if (t3lawn && !isSand && open > 0 && open < 4)
                    {
                        // an uneven edge past the straight cut of every open side (a diagonal corner has one, along its cut)
                        bool dg = open == 2 && ((nN && nE) || (nN && nW) || (nS && nE) || (nS && nW));
                        Vector3 sw = new Vector3(x0, 0, z0), se = new Vector3(x1, 0, z0), ne = new Vector3(x1, 0, z1), nw = new Vector3(x0, 0, z1); const float d7 = 0.70711f;
                        if (dg) { if (nN && nE) T3LawnEdge(buf, k, se, nw, new Vector3(d7, 0, d7), false, false); else if (nN && nW) T3LawnEdge(buf, k, sw, ne, new Vector3(-d7, 0, d7), false, false); else if (nS && nE) T3LawnEdge(buf, k, sw, ne, new Vector3(d7, 0, -d7), false, false); else T3LawnEdge(buf, k, se, nw, new Vector3(-d7, 0, -d7), false, false); }
                        else
                        {
                            bool Go(int c2, int r2, int oc, int or) => Lawn(c2, r2) && !Lawn(c2 + oc, r2 + or);   // the edge runs on in the next cell
                            if (nN) T3LawnEdge(buf, k, nw, ne, Vector3.forward, !Go(c - 1, r, 0, 1), !Go(c + 1, r, 0, 1));
                            if (nS) T3LawnEdge(buf, k, sw, se, Vector3.back, !Go(c - 1, r, 0, -1), !Go(c + 1, r, 0, -1));
                            if (nE) T3LawnEdge(buf, k, se, ne, Vector3.right, !Go(c, r - 1, 1, 0), !Go(c, r + 1, 1, 0));
                            if (nW) T3LawnEdge(buf, k, sw, nw, Vector3.left, !Go(c, r - 1, -1, 0), !Go(c, r + 1, -1, 0));
                        }
                        edges++;
                    }
                    bool diag = open == 2 && ((nN && nE) || (nN && nW) || (nS && nE) || (nS && nW));
                    if (t3lawn && !isSand && LawnFine)
                    {
                        // (bldgmtn 12-22) TOWN 3: one connected sheet over the ground's own ridges (pieces lifted one by one let the soil through in streaks)
                        T3LawnCell(buf, k, c, r, !diag ? 0 : nN && nE ? 1 : nN && nW ? 2 : nS && nE ? 3 : 4, lift); grass++; continue;
                    }
                    if (LawnFine && !diag)
                    {
                        // (verge-1217 round 3) THE LAWN FOLLOWS ITS GROUND: a 3 m cell draped at its four corners cut through a
                        // convex bank between them (Lake Lure's hillside at 5.6 km: the bank's grass and the lawn in jagged
                        // flat polygons). Now 1 m pieces, each lifted by what the ground at its centre stands over them
                        for (int sj = 0; sj < LawnSub; sj++)
                            for (int si = 0; si < LawnSub; si++)
                            {
                                float sx0 = x0 + si * LawnStep, sz0 = z0 + sj * LawnStep, sx1 = sx0 + LawnStep, sz1 = sz0 + LawnStep;
                                float q00 = FineY(sx0, sz0), q10 = FineY(sx1, sz0), q11 = FineY(sx1, sz1), q01 = FineY(sx0, sz1);
                                float mid = DrapeY((sx0 + sx1) * 0.5f, (sz0 + sz1) * 0.5f), avg = (q00 + q10 + q11 + q01) * 0.25f;
                                float up = lift + Mathf.Max(0f, mid - avg);
                                buf.Quad(k, new Vector3(sx0, q00 + up, sz0), new Vector3(sx1, q10 + up, sz0), new Vector3(sx1, q11 + up, sz1), new Vector3(sx0, q01 + up, sz1),
                                         new Vector2(sx0 / 4f, sz0 / 4f), new Vector2(sx1 / 4f, sz0 / 4f), new Vector2(sx1 / 4f, sz1 / 4f), new Vector2(sx0 / 4f, sz1 / 4f));
                            }
                        if (isSand) sand++; else grass++;
                        continue;
                    }
                    if (LawnFine)
                    {
                        // a diagonal edge cell: its corners lifted by what the ground at its centre stands over them
                        float mid = DrapeY(x, z), up = Mathf.Max(0f, mid - (y00 + y10 + y11 + y01) * 0.25f);
                        a.y += up; b2.y += up; cc.y += up; d.y += up;
                    }
                    // triangles counter-clockwise seen from above (facing up)
                    if (open == 2 && nN && nE) buf.Tri(k, a, d, b2, ua, ud, ub);          // keep the south-west half
                    else if (open == 2 && nN && nW) buf.Tri(k, a, d, cc, ua, ud, uc);     // south-east
                    else if (open == 2 && nS && nE) buf.Tri(k, a, cc, b2, ua, uc, ub);    // north-west
                    else if (open == 2 && nS && nW) buf.Tri(k, d, cc, b2, ud, uc, ub);    // north-east
                    // facing up: (x0,z0) -> (x1,z0) -> (x1,z1) -> (x0,z1) runs counter-clockwise seen from above
                    else buf.Quad(k, a, d, cc, b2, ua, ud, uc, ub);
                    if (isSand) sand++; else grass++;
                }
            int n = 0;
            lwFrom = lwTo = 0; foreach (var kv in bufs) { TownEmit(lw ? LwMerge(kv.Value) : kv.Value, "Lawn_" + n, parent); n++; }
            Log($"Stage world lawns: {grass * WorldKeepCell * WorldKeepCell / 1e4f:0.00} ha of mown grass and {sand * WorldKeepCell * WorldKeepCell / 1e4f:0.00} ha of beach sand " +
                $"on the open ground ({n} tiles); {steep} cells too steep for a lawn left to the ground" + (t3lawn ? $"; TOWN 3: {scraps} cells of scraps left out, {edges} uneven edges, {grown} cells grown up to walls and walks; {lwFrom} triangles of lawn are {lwTo}." : "."));
        }

        /// <summary>Within the given margin of a world street's edge (another stage's frame: Main Street).</summary>
        static bool NearStreet(float x, float z, float margin)
        {
            if (world.streets == null) return false;
            foreach (var st in world.streets)
            {
                if (st.xz == null) continue;
                float lim = st.w * 0.5f + margin;
                for (int i = 0; i + 3 < st.xz.Length; i += 2)
                {
                    float ax = st.xz[i], az = st.xz[i + 1], bx = st.xz[i + 2], bz = st.xz[i + 3];
                    float dx = bx - ax, dz = bz - az, L2 = dx * dx + dz * dz;
                    float t = L2 > 1e-6f ? Mathf.Clamp01(((x - ax) * dx + (z - az) * dz) / L2) : 0f;
                    float ex = ax + dx * t - x, ez = az + dz * t - z;
                    if (ex * ex + ez * ez < lim * lim) return true;
                }
            }
            return false;
        }

        // ------------------------------------------------------ Main Street
        /// <summary>
        /// MAIN STREET in another stage's frame (the Park Road stage starts
        /// from it): round 1 drew it as bare asphalt over sandy ground. Now
        /// it carries the route's own paint - a double yellow centre line and
        /// white edge lines - and concrete sidewalks before its buildings, as
        /// the village street of the Lake Lure stage (PSX_LURE_MAINST).
        /// </summary>
        static void StreetPaintAndWalks(WorldRoad st, Vector3[] line, List<Vector3> sv, Transform parent, int no)
        {
            int rows = line.Length;
            if (sv.Count < rows * 5) return;
            float hw = st.w * 0.5f;
            var paint = new TownBuf(); var walks = new TownBuf();
            var nrm = new Vector3[rows];
            for (int i = 0; i < rows; i++)
            {
                Vector3 a = line[Mathf.Max(0, i - 1)], b = line[Mathf.Min(rows - 1, i + 1)];
                Vector3 t = b - a; t.y = 0; t.Normalize(); nrm[i] = new Vector3(-t.z, 0, t.x);
            }
            // the surface's height at an offset across a row (its five vertices span -hw .. +hw)
            float Yat(int i, float o)
            {
                float f = Mathf.Clamp((o / hw + 1f) * 2f, 0f, 3.999f);
                int k = (int)f;
                return Mathf.Lerp(sv[i * 5 + k].y, sv[i * 5 + k + 1].y, f - k);
            }
            Vector3 At(int i, float o, float lift)
            {
                var p = line[i] + nrm[i] * o;
                p.y = Yat(i, Mathf.Clamp(o, -hw, hw)) + lift;
                return p;
            }
            void Strip(TownBuf b, string k, int i, float o0, float o1, float lift)
            {
                Vector3 A = At(i - 1, o0, lift), B = At(i - 1, o1, lift), C = At(i, o1, lift), D = At(i, o0, lift);
                float L = Vector3.Distance(A, D);
                b.QuadR(k, A, B, C, D, Vector2.zero, new Vector2(1, 0), new Vector2(1, L), new Vector2(0, L));
            }
            // where buildings front it
            var cents = new List<Vector2>();
            if (world.buildings != null)
                foreach (var bd in world.buildings)
                {
                    if (bd.xz == null || bd.xz.Length < 6) continue;
                    float cx = 0, cz = 0; int m = bd.xz.Length / 2;
                    for (int k = 0; k < m; k++) { cx += bd.xz[2 * k]; cz += bd.xz[2 * k + 1]; }
                    cents.Add(new Vector2(cx / m, cz / m));
                }
            bool Fronted(Vector3 p) { foreach (var c in cents) if ((c.x - p.x) * (c.x - p.x) + (c.y - p.z) * (c.y - p.z) < 900f) return true; return false; }
            int walked = 0;
            for (int i = 1; i < rows; i++)
            {
                Strip(paint, "yellow", i, -0.17f, -0.07f, 0.012f);
                Strip(paint, "yellow", i, 0.07f, 0.17f, 0.012f);
                Strip(paint, "paint", i, -hw + 0.25f, -hw + 0.37f, 0.012f);
                Strip(paint, "paint", i, hw - 0.37f, hw - 0.25f, 0.012f);
                foreach (float sgn in new[] { -1f, 1f })
                {
                    Vector3 q0 = line[i - 1] + nrm[i - 1] * (sgn * (hw + 2.6f)), q1 = line[i] + nrm[i] * (sgn * (hw + 2.6f));
                    if (!Fronted(q0) || (WorldKeepBits(q0.x, q0.z) & 5) != 0 || (WorldKeepBits(q1.x, q1.z) & 5) != 0) continue;
                    // the walk: from the street's edge out 1.8 m, draped on the ground, flush
                    Vector3 A = line[i - 1] + nrm[i - 1] * (sgn * hw), D = line[i] + nrm[i] * (sgn * hw);
                    Vector3 B = line[i - 1] + nrm[i - 1] * (sgn * (hw + 1.8f)), C = line[i] + nrm[i] * (sgn * (hw + 1.8f));
                    A.y = Yat(i - 1, sgn * hw) + 0.03f; D.y = Yat(i, sgn * hw) + 0.03f;
                    B.y = DrapeY(B.x, B.z) + 0.06f; C.y = DrapeY(C.x, C.z) + 0.06f;
                    if (Mathf.Abs(B.y - A.y) > 0.5f || Mathf.Abs(C.y - D.y) > 0.5f) continue;
                    B.y = Mathf.Max(B.y, A.y); C.y = Mathf.Max(C.y, D.y);
                    if (sgn > 0f) walks.QuadR("concrete", A, B, C, D, new Vector2(A.x / 2f, A.z / 2f), new Vector2(B.x / 2f, B.z / 2f), new Vector2(C.x / 2f, C.z / 2f), new Vector2(D.x / 2f, D.z / 2f));
                    else walks.Quad("concrete", A, B, C, D, new Vector2(A.x / 2f, A.z / 2f), new Vector2(B.x / 2f, B.z / 2f), new Vector2(C.x / 2f, C.z / 2f), new Vector2(D.x / 2f, D.z / 2f));
                    walked++;
                }
            }
            TownEmit(paint, "StreetPaint_" + no, parent);
            TownEmit(walks, "StreetWalks_" + no, parent);
            Log($"Stage world Main Street {no}: double yellow and edge lines over {rows} rows, {walked} sidewalk panels before its buildings.");
        }

        /// <summary>The porch's wall (FORMS): the straight run of walls (edges
        /// within 6 degrees of one another) that faces the road best, its
        /// length weighted by the cube of how squarely it faces - the inn's
        /// whole long front, a shop's gable end rather than its long side.
        /// Returns the run's first edge (-1: none faces the road).</summary>
        static int PorchFront(List<Vector3> ring, Vector3 toRoad, out int lastEdge)
        {
            int n = ring.Count, best = -1; lastEdge = -1;
            float bestScore = 0f;
            for (int i0 = 0; i0 < n; i0++)
            {
                Vector3 e0 = ring[(i0 + 1) % n] - ring[i0]; e0.y = 0f;
                if (e0.sqrMagnitude < 0.09f) continue;
                e0.Normalize();
                // only a run's first edge starts a run
                Vector3 ep = ring[i0] - ring[(i0 + n - 1) % n]; ep.y = 0f;
                if (ep.sqrMagnitude > 0.09f && Vector3.Dot(ep.normalized, e0) >= 0.995f) continue;
                int i1 = i0;
                for (int k = 1; k < n; k++)
                {
                    int ii = (i0 + k) % n;
                    Vector3 e = ring[(ii + 1) % n] - ring[ii]; e.y = 0f;
                    if (e.sqrMagnitude < 1e-4f) { i1 = ii; continue; }
                    if (Vector3.Dot(e.normalized, e0) < 0.995f) break;
                    i1 = ii;
                }
                Vector3 chord = ring[(i1 + 1) % n] - ring[i0]; chord.y = 0f;
                float cl = chord.magnitude;
                if (cl < 4f) continue;
                Vector3 dir = chord / cl, outN = new Vector3(-dir.z, 0f, dir.x);
                float dot = Vector3.Dot(outN, toRoad);
                if (dot <= 0.35f) continue;   // as round 1: a wall turned up to 69 degrees from the road still takes the porch
                float score = cl * dot * dot * dot;
                if (score > bestScore) { bestScore = score; best = i0; lastEdge = i1; }
            }
            return best;
        }

        // ------------------------------------------------------------- roofs
        /// <summary>
        /// A HIPPED ROOF over any footprint (FORMS): each wall's eave runs up
        /// and in at the pitch to a crown d metres inside, capped flat (out of
        /// sight from the street). For the L-shaped and ragged footprints a
        /// gable cannot cover - round 1 gave them a flat cap: boxes. Returns
        /// false (and builds nothing) when the footprint is too thin for one.
        /// ring: clockwise from above.
        /// </summary>
        static bool HipRoof(TownBuf buf, List<Vector3> ring, float eave, float pitchDeg, string roofMat, float minDim)
        {
            int n = ring.Count;
            if (n < 3) return false;
            float tan = Mathf.Tan(pitchDeg * Mathf.Deg2Rad);
            const float ov = 0.45f;
            float d = Mathf.Min(minDim * 0.42f, 7f);
            Vector3[] inner = null;
            for (int attempt = 0; attempt < 6; attempt++)
            {
                if (d < 0.9f) return false;
                var cand = RingOffset(ring, -d);
                if (InnerRingOk(ring, cand, d)) { inner = cand; break; }
                d *= 0.72f;
            }
            if (inner == null) return false;
            var outer = RingOffset(ring, ov);
            float yIn = eave + d * tan, yOut = eave - ov * tan;
            float tile = roofMat == "shingle" || roofMat == "tilered" ? 3f : 2.5f;
            float run = Mathf.Sqrt((d + ov) * (d + ov) + (yIn - yOut) * (yIn - yOut)) / tile;
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                Vector3 oa = new Vector3(outer[i].x, yOut, outer[i].z), oc = new Vector3(outer[j].x, yOut, outer[j].z);
                Vector3 ia = new Vector3(inner[i].x, yIn, inner[i].z), ic = new Vector3(inner[j].x, yIn, inner[j].z);
                Vector3 wa = new Vector3(ring[i].x, eave, ring[i].z), wc = new Vector3(ring[j].x, eave, ring[j].z);
                float len = Vector3.Distance(oa, oc) / tile;
                // the slope (faces up and out, as the wall below it faces out)
                buf.Quad(roofMat, oa, ia, ic, oc, Vector2.zero, new Vector2(0, run), new Vector2(len, run), new Vector2(len, 0));
                // the soffit under the overhang
                buf.QuadR("trim", oa, wa, wc, oc, Vector2.zero, new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0));
            }
            var ccw = new List<Vector3>(inner); ccw.Reverse();
            var tri = EarClip(ccw);
            for (int k = 0; k + 2 < tri.Count; k += 3)
            {
                Vector3 p0 = ccw[tri[k]], p1 = ccw[tri[k + 1]], p2 = ccw[tri[k + 2]];
                buf.Tri(roofMat, new Vector3(p0.x, yIn, p0.z), new Vector3(p1.x, yIn, p1.z), new Vector3(p2.x, yIn, p2.z),
                        new Vector2(p0.x / tile, p0.z / tile), new Vector2(p1.x / tile, p1.z / tile), new Vector2(p2.x / tile, p2.z / tile));
            }
            return true;
        }

        /// <summary>A clockwise ring moved out (off &gt; 0) or in (off &lt; 0) by
        /// its mitred corners (miters held to 3x).</summary>
        static Vector3[] RingOffset(List<Vector3> ring, float off)
        {
            int n = ring.Count;
            var o = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                Vector3 p = ring[(i + n - 1) % n], q = ring[i], r = ring[(i + 1) % n];
                Vector3 e1 = q - p, e2 = r - q; e1.y = 0; e2.y = 0;
                if (e1.sqrMagnitude < 1e-6f) e1 = e2;
                if (e2.sqrMagnitude < 1e-6f) e2 = e1;
                e1.Normalize(); e2.Normalize();
                Vector3 n1 = new Vector3(-e1.z, 0, e1.x), n2 = new Vector3(-e2.z, 0, e2.x);   // outward (left of travel)
                Vector3 m = n1 + n2;
                if (m.sqrMagnitude < 1e-4f) m = n2;
                m.Normalize();
                float len = Mathf.Min(Mathf.Abs(off) / Mathf.Max(0.33f, Vector3.Dot(m, n1)), 3f * Mathf.Abs(off));
                o[i] = q + m * (len * Mathf.Sign(off));
                o[i].y = 0f;
            }
            return o;
        }

        static bool InnerRingOk(List<Vector3> ring, Vector3[] inner, float d)
        {
            int n = ring.Count;
            // same winding, a real area, every point inside and clear of every wall by most of d
            float sa = 0f, sb = 0f;
            for (int i = 0, j = n - 1; i < n; j = i++) { sa += (ring[j].x - ring[i].x) * (ring[j].z + ring[i].z); sb += (inner[j].x - inner[i].x) * (inner[j].z + inner[i].z); }
            if (Mathf.Sign(sa) != Mathf.Sign(sb) || Mathf.Abs(sb) < 0.03f * Mathf.Abs(sa)) return false;
            foreach (var p in inner)
            {
                bool inside = false;
                for (int i = 0, j = n - 1; i < n; j = i++)
                    if ((ring[i].z > p.z) != (ring[j].z > p.z) && p.x < ring[j].x + (p.z - ring[j].z) / (ring[i].z - ring[j].z) * (ring[i].x - ring[j].x)) inside = !inside;
                if (!inside) return false;
                for (int i = 0, j = n - 1; i < n; j = i++)
                {
                    float dx = ring[i].x - ring[j].x, dz = ring[i].z - ring[j].z, L2 = dx * dx + dz * dz;
                    float t = L2 > 1e-6f ? Mathf.Clamp01(((p.x - ring[j].x) * dx + (p.z - ring[j].z) * dz) / L2) : 0f;
                    float ex = ring[j].x + dx * t - p.x, ez = ring[j].z + dz * t - p.z;
                    if (ex * ex + ez * ez < 0.81f * d * d) return false;
                }
            }
            // and the inner ring does not cross itself
            for (int i = 0; i < n; i++)
                for (int k = i + 2; k < n; k++)
                {
                    if (i == 0 && k == n - 1) continue;
                    if (SegCross(inner[i], inner[(i + 1) % n], inner[k], inner[(k + 1) % n])) return false;
                }
            return true;
        }

        static bool SegCross(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            float d1 = (b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x), d2 = (b.x - a.x) * (d.z - a.z) - (b.z - a.z) * (d.x - a.x);
            float d3 = (d.x - c.x) * (a.z - c.z) - (d.z - c.z) * (a.x - c.x), d4 = (d.x - c.x) * (b.z - c.z) - (d.z - c.z) * (b.x - c.x);
            return d1 * d2 < 0f && d3 * d4 < 0f;
        }

        // ---------------------------------------------------------- granite
        struct GraniteVar { public MeshForest.Variant v; public float frontAngle, length, height; public int[] tris; }

        static void BuildWorldGranite(Transform parent)
        {
            var C = world.cliffs;
            if (C == null || C.Length < 6) return;
            if (AssetDatabase.LoadAssetAtPath<GameObject>(MeadowCliffDir + "/" + CliffNames[0] + ".FBX") == null)
            {
                Log("WARN: Stage world granite: the Meadow pack's cliffs are not extracted (tools/store-assets.ps1) - no granite.");
                return;
            }
            // Hickory Nut Gorge granite: paler and greyer than the Parkway's dark gneiss
            var mat = NMLitMat("NM_meadow_granite", MeadowCliffDir, "T_Photoscanned_Cliff_01_BC", "T_Photoscanned_Cliff_01_Normal",
                               null, false, new Color(0.84f, 0.83f, 0.80f));
            var vars = new List<GraniteVar>();
            foreach (var name in CliffNames)
            {
                var v = LoadVariant(MeadowCliffDir, name, mat);
                if (v == null) continue;
                Vector3 acc = Vector3.zero;
                float minY = float.MaxValue, maxY = float.MinValue, rMin = float.MaxValue, rMax = float.MinValue;
                using (var data = Mesh.AcquireReadOnlyMeshData(v.lods[0]))
                {
                    var d = data[0];
                    var nrm = new NativeArray<Vector3>(d.vertexCount, Allocator.Temp);
                    var pos = new NativeArray<Vector3>(d.vertexCount, Allocator.Temp);
                    d.GetNormals(nrm); d.GetVertices(pos);
                    for (int i = 0; i < nrm.Length; i++) acc += v.pre.MultiplyVector(nrm[i]);
                    acc.y = 0f;
                    var front = acc.sqrMagnitude > 1e-6f ? acc.normalized : Vector3.forward;
                    var right = new Vector3(front.z, 0f, -front.x);
                    for (int i = 0; i < pos.Length; i++)
                    {
                        var p = v.pre.MultiplyPoint3x4(pos[i]);
                        minY = Mathf.Min(minY, p.y); maxY = Mathf.Max(maxY, p.y);
                        float rr = p.x * right.x + p.z * right.z; rMin = Mathf.Min(rMin, rr); rMax = Mathf.Max(rMax, rr);
                    }
                    nrm.Dispose(); pos.Dispose();
                    var tris = new int[3];
                    for (int l = 0; l < 3; l++) tris[l] = v.lods[l] != null ? (int)(v.lods[l].GetIndexCount(0) / 3) : 0;
                    vars.Add(new GraniteVar
                    {
                        v = v, frontAngle = Mathf.Atan2(front.x, front.z) * Mathf.Rad2Deg,
                        length = Mathf.Max(1f, rMax - rMin), height = Mathf.Max(1f, maxY - minY), tris = tris,
                    });
                }
            }
            // the rock's own skin over every cliff cell: the far land there is bare granite, not painted canopy
            BuildWorldGraniteSkin(parent, mat);
            if (vars.Count == 0) return;
            // the far grid this stage stands on (the Park Road stage's is smaller)
            var fm = demFarMeta;
            float fx0 = fm.originX + 2f * fm.cell, fz0 = fm.originZ + 2f * fm.cell, fx1 = fm.originX + (fm.cols - 3) * fm.cell, fz1 = fm.originZ + (fm.rows - 3) * fm.cell;
            // 24 m clusters of the 12 m cells
            const float Cl = 24f;
            var clusters = new Dictionary<long, Vector4>();     // sum x, sum z, count, sum steep
            var cdir = new Dictionary<long, Vector2>();
            for (int k = 0; k + 5 < C.Length; k += 6)
            {
                if (!GraniteCellOn(C, k)) continue;
                float x = C[k], z = C[k + 1];
                if (x < fx0 || x > fx1 || z < fz0 || z > fz1) continue;
                long key = ((long)Mathf.FloorToInt(x / Cl) << 32) ^ (uint)Mathf.FloorToInt(z / Cl);
                clusters.TryGetValue(key, out var s); clusters[key] = s + new Vector4(x, z, 1f, Mathf.Abs(C[k + 5]));
                cdir.TryGetValue(key, out var dd); cdir[key] = dd + new Vector2(C[k + 3], C[k + 4]);
            }
            float halfW = RoadWidth * 0.5f;
            var chunks = new Dictionary<long, List<CombineInstance>>();
            var cand = new List<(Vector3 pos, float yaw, float scale, int v, float dRoute, float weight)>();
            int placed = 0, nearRoad = 0, onTown = 0; long triTotal = 0;
            var rng = new System.Random(1999);
            foreach (var kv in clusters)
            {
                var s = kv.Value; float x = s.x / s.z, z = s.y / s.z;
                var dsum = cdir[kv.Key]; if (dsum.sqrMagnitude < 1e-4f) continue;
                var dir = dsum.normalized;
                int h = Hash(x, z);
                var gv = vars[h % vars.Count];
                // about 30 m of rock face per cluster, more where the cluster is full
                float want = Mathf.Lerp(20f, 32f, Mathf.Clamp01((s.z - 1f) / 3f)) * (0.85f + 0.3f * ((h / 7) % 100) / 100f);
                float scale = Mathf.Clamp(want / gv.length, 0.8f, 4.5f);
                if (gv.height * scale > 34f) scale = 34f / gv.height;
                float reach = gv.length * scale * 0.6f;
                // never by the road: its own cuts are the stage builder's
                if (StageCorridor(x, z, halfW + 16f + reach, out _)) { nearRoad++; continue; }
                // never on the town, the water or a lot
                bool blocked = false;
                for (int q = 0; q < 5 && !blocked; q++)
                {
                    float ox = q == 0 ? 0f : (q == 1 ? reach : q == 2 ? -reach : 0f), oz = q == 3 ? reach : q == 4 ? -reach : 0f;
                    if ((WorldKeepBits(x + ox, z + oz) & 7) != 0) blocked = true;
                }
                if (blocked) { onTown++; continue; }
                float gy = WorldGroundY(x, z);
                float yaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg - gv.frontAngle + (float)(rng.NextDouble() - 0.5) * 30f;
                var pos = new Vector3(x, gy - gv.height * scale * 0.28f, z);
                cand.Add((pos, yaw, scale, h % vars.Count, RouteDistanceCoarse(x, z), s.z * s.w));
            }
            // A TRIANGLE BUDGET (1.6 M on the whole stage on PC, 0.6 M on Android): the detailed LOD within 450 m of the road, the low one beyond;
            // over budget, the near ones go low too, then the thinnest clusters go (the fullest, steepest faces stay)
            long Budget = PCContent ? 1600000 : 600000;   // the Android build carries a lighter set
            long Sum(bool nearDetail) { long t = 0; foreach (var c in cand) t += vars[c.v].tris[nearDetail && c.dRoute < 450f ? 1 : 2]; return t; }
            bool detail = Sum(true) <= Budget;
            cand.Sort((a, b) => b.weight.CompareTo(a.weight));
            int thinned = 0;
            foreach (var c in cand)
            {
                var gv = vars[c.v];
                int lod = detail && c.dRoute < 450f ? 1 : 2;
                if (triTotal + gv.tris[lod] > Budget) { thinned++; continue; }
                var mesh = gv.v.lods[lod] ?? gv.v.lods[0];
                long ck = ((long)Mathf.FloorToInt(c.pos.x / 500f) << 32) ^ (uint)Mathf.FloorToInt(c.pos.z / 500f);
                if (!chunks.TryGetValue(ck, out var list)) chunks[ck] = list = new List<CombineInstance>();
                list.Add(new CombineInstance { mesh = mesh, subMeshIndex = 0, transform = Matrix4x4.TRS(c.pos, Quaternion.Euler(0f, c.yaw, 0f), Vector3.one * c.scale) * gv.v.pre });
                triTotal += gv.tris[lod];
                placed++;
            }
            int n = 0;
            foreach (var kv in chunks)
            {
                var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                m.CombineMeshes(kv.Value.ToArray(), true, true, false);
                SaveMesh(m, "LureGranite_" + n);
                var go = new GameObject("Granite_" + n);
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = m;
                go.AddComponent<MeshRenderer>().sharedMaterial = mat;
                go.isStatic = true;
                if (HorizonLayer >= 0) go.layer = HorizonLayer;   // drawn as far as the far ground is
                // no collider: high on the gorge's walls, never within the road's reach
                n++;
            }
            var sizes = new List<string>(); foreach (var gv in vars) sizes.Add($"{gv.length:0}x{gv.height:0} m {gv.tris[0]}/{gv.tris[1]}/{gv.tris[2]}");
            Log($"Stage world granite: {placed} photoscanned cliff faces on {clusters.Count} lidar clusters of 24 m ({nearRoad} by the road and {onTown} on the town left out, " +
                $"{thinned} thinned to the budget; near LOD {(detail ? "1" : "2")}), " +
                $"{n} chunks, {triTotal / 1000}k triangles. Cliffs (length x height, LOD0/1/2 triangles): {string.Join("; ", sizes)}.");
        }

        /// <summary>The drawn far ground's height: its 60 m cells, each split
        /// on the (x0,z0)-(x1,z1) diagonal, as GridChunkMesh draws them.</summary>
        static float FarSurfaceY(float x, float z)
        {
            float X0 = Mathf.Floor(x / FarCell) * FarCell, Z0 = Mathf.Floor(z / FarCell) * FarCell;
            float u = (x - X0) / FarCell, w = (z - Z0) / FarCell;
            float ha = StageGroundHeightAt(X0, Z0), hb = StageGroundHeightAt(X0, Z0 + FarCell);
            float hc = StageGroundHeightAt(X0 + FarCell, Z0 + FarCell), he = StageGroundHeightAt(X0 + FarCell, Z0);
            float h = w >= u ? ha + u * (hc - hb) + w * (hb - ha) : ha + u * (he - ha) + w * (hc - he);
            return h - FarSink;
        }

        /// <summary>
        /// THE GRANITE'S SKIN: each 12 m cliff cell of the lidar laid over the
        /// drawn ground in the same photoscanned granite, a hair above it (the
        /// far ground's own triangles; the near lattice by a ray). Seen from
        /// the road at a kilometre or two this is what reads as a bare rock
        /// face - the cliff pieces alone read as boulders on painted canopy.
        /// Mapped across the fall line, so the rock's grain stands upright.
        /// </summary>
        static void BuildWorldGraniteSkin(Transform parent, Material mat)
        {
            var C = world.cliffs;
            var fm = demFarMeta;
            float fx0 = fm.originX + 2f * fm.cell, fz0 = fm.originZ + 2f * fm.cell, fx1 = fm.originX + (fm.cols - 3) * fm.cell, fz1 = fm.originZ + (fm.rows - 3) * fm.cell;
            float halfW = RoadWidth * 0.5f;
            var bufs = new Dictionary<long, (List<Vector3> v, List<Vector2> uv, List<int> t)>();
            int cells = 0;
            const float H = CliffCell * 0.5f, Tex = 9f;
            for (int k = 0; k + 5 < C.Length; k += 6)
            {
                if (!GraniteCellOn(C, k)) continue;
                float x = C[k], z = C[k + 1], dx = C[k + 3], dz = C[k + 4];
                if (x < fx0 || x > fx1 || z < fz0 || z > fz1) continue;
                if (StageCorridor(x, z, halfW + 14f, out _)) continue;
                if ((WorldKeepBits(x, z) & 7) != 0) continue;
                bool near = RouteDistanceCoarse(x, z) < NearCoverage - NearCell;
                long ck = ((long)Mathf.FloorToInt(x / 500f) << 32) ^ (uint)Mathf.FloorToInt(z / 500f);
                if (!bufs.TryGetValue(ck, out var b)) bufs[ck] = b = (new List<Vector3>(), new List<Vector2>(), new List<int>());
                int v0 = b.v.Count;
                // across the fall line (u) and up it (v): the grain upright on the face
                Vector2 across = new Vector2(-dz, dx);
                for (int j = 0; j <= 2; j++)
                    for (int i = 0; i <= 2; i++)
                    {
                        float px = x - H + i * H, pz = z - H + j * H;
                        float py = near ? DrapeY(px, pz) + 0.4f : FarSurfaceY(px, pz) + 0.9f;   // clear of the ground's creases
                        b.v.Add(new Vector3(px, py, pz));
                        b.uv.Add(new Vector2((px * across.x + pz * across.y) / Tex, py / Tex));
                    }
                for (int j = 0; j < 2; j++)
                    for (int i = 0; i < 2; i++)
                    {
                        int a = v0 + j * 3 + i, bb = a + 3, c = a + 4, e = a + 1;
                        // facing up: (x0,z0) (x0,z1) (x1,z1) wound for Unity's front face from above
                        b.t.Add(a); b.t.Add(bb); b.t.Add(c);
                        b.t.Add(a); b.t.Add(c); b.t.Add(e);
                    }
                cells++;
            }
            int n = 0;
            foreach (var kv in bufs)
            {
                var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                m.SetVertices(kv.Value.v); m.SetUVs(0, kv.Value.uv); m.SetTriangles(kv.Value.t, 0);
                m.RecalculateNormals(); m.RecalculateBounds();
                SaveMesh(m, "LureGraniteSkin_" + n);
                var go = new GameObject("GraniteSkin_" + n);
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = m;
                go.AddComponent<MeshRenderer>().sharedMaterial = mat;
                go.isStatic = true;
                if (HorizonLayer >= 0) go.layer = HorizonLayer;   // drawn as far as the far ground is
                n++;
            }
            Log($"Stage world granite skin: {cells} lidar cliff cells of 12 m laid in bare granite over the drawn ground ({n} chunks).");
        }

        // ----------------------------------------------------------- marina
        static void BuildWorldPiers(Transform parent)
        {
            if (world.piers == null || world.piers.Length == 0 || world.lakeLevelY <= 0f) return;
            float halfW = RoadWidth * 0.5f;
            float deckY = world.lakeLevelY + 0.75f, bedY = world.lakeLevelY - 2.0f;
            var buf = new TownBuf();
            int piers = 0; float metres = 0f;
            foreach (var pr in world.piers)
            {
                if (pr.xz == null || pr.xz.Length < 4) continue;
                var line = WorldPts(pr.xz);
                bool inRoad = false;
                foreach (var p in line) if (StageCorridor(p.x, p.z, halfW + 3f, out _)) { inRoad = true; break; }
                if (inRoad) continue;
                // a main dock (several points) is 2.4 m wide, a finger pier 1.2 m
                float hw = line.Length > 2 ? 1.2f : 0.6f;
                for (int i = 0; i + 1 < line.Length; i++)
                {
                    Vector3 a = line[i], c = line[i + 1];
                    Vector3 e = c - a; e.y = 0f; float len = e.magnitude; if (len < 0.5f) continue;
                    Vector3 dir = e / len, side = new Vector3(-dir.z, 0f, dir.x);
                    // run each segment on past its joint by half the width, so a bend has no notch
                    Vector3 a0 = a - dir * (i > 0 ? hw : 0f), c0 = c + dir * (i + 2 < line.Length ? hw : 0f);
                    float L = (c0 - a0).magnitude;
                    Vector3 p0 = new Vector3(a0.x, deckY, a0.z), p1 = new Vector3(c0.x, deckY, c0.z);
                    // the deck, facing up (boards across the walk)
                    buf.QuadR("planks", p0 - side * hw, p0 + side * hw, p1 + side * hw, p1 - side * hw,
                             new Vector2(0, 0), new Vector2(0, hw * 2f / 2f), new Vector2(L / 2f, hw * 2f / 2f), new Vector2(L / 2f, 0));
                    // its edge boards and posts
                    foreach (float sgn in new[] { -1f, 1f })
                    {
                        Vector3 eb = (p0 + p1) * 0.5f + side * (hw * sgn) - Vector3.up * 0.14f;
                        buf.Box("darkwood", eb, dir, Vector3.up, side, L * 0.5f, 0.14f, 0.04f);
                        int np = Mathf.Max(1, Mathf.RoundToInt(L / 3f));
                        for (int k = 0; k <= np; k++)
                        {
                            Vector3 q = Vector3.Lerp(p0, p1, k / (float)np) + side * ((hw - 0.1f) * sgn);
                            buf.Box("darkwood", new Vector3(q.x, (deckY + bedY) * 0.5f, q.z), dir, Vector3.up, side, 0.1f, (deckY - bedY) * 0.5f, 0.1f);
                        }
                    }
                    metres += len;
                }
                piers++;
            }
            TownEmit(buf, "Piers", parent);
            Log($"Stage world marina: {piers} docks and finger piers of the 2024 map, {metres:0} m of plank walk on posts {deckY - world.lakeLevelY:0.00} m over the lake.");
        }

        // ------------------------------------------------------- grass banks
        /// <summary>
        /// GRASS BANKS (owner's video 7:43, 10:05, 16:50): on the lake road, through
        /// downtown and the village (to 8,100 m) and at Bat Cave (from 10,400 m) the cuts beside US 64/74A are
        /// low, mown grass banks - a cut there under 5 m high wears grass, with
        /// no rock dressed on its face. The gorge keeps its rock. Lake Lure
        /// only (PSX_LURE_GRASSBANK=0: rock as round 1).
        /// </summary>
        internal static bool LureGrassBank(int[] run, float side)
        {
            if (StagePrefix != "lure" || world == null || !WorldSwitch("PSX_LURE_GRASSBANK") || run == null || run.Length == 0) return false;
            // the lake road, downtown and the village (to 8.1 km), and Bat Cave (from 10.4 km: grass over a
            // low stone foot at 16:50); the gorge between keeps its rock
            float m0 = run[0] * Spacing, m1 = run[run.Length - 1] * Spacing;
            if (!(m1 <= 8100f || m0 >= 10400f)) return false;
            int s = SideIx(side);
            float top = 0f;
            foreach (int i in run) if (rsFaceH != null && i >= 0 && i < rsFaceH[s].Length) top = Mathf.Max(top, rsFaceH[s][i]);
            return top < (ForestBankOn ? 9f : 5f);      // (PSX_FORESTBANK) a forest slope with rocks in it up to 9 m, not a slab of rock laid back at 45 degrees
        }

        /// <summary>
        /// (STAGE-1217, owner slide 12-13, Lake Lure's Bat Cave: "walls of grass") A grass cut stood as the rock
        /// cut's section - a 1.4 m VERTICAL plinth, then a 2:1 batter - wearing grass: a green wall. A real low cut
        /// that wears grass is a sloped bank. In the grass zones (<see cref="LureGrassBank"/>'s stretches) every cut
        /// is laid at <see cref="GrassBankBatter"/> (1H:1V, 45 degrees) from its toe, no plinth; the plan, the face
        /// solve, the rock top, the plants and the drawn face all read it here. PSX_GRASSBANK2=0: the old section.
        /// A scene-build switch (baked into the stage scene).
        /// </summary>
        internal static bool GrassBank2 = Environment.GetEnvironmentVariable("PSX_GRASSBANK2") != "0";
        const float GrassBankBatter = 1f;
        internal static bool CutGrassAt(int i)
        {
            if (!GrassBank2 || StagePrefix != "lure" || world == null || !WorldSwitch("PSX_LURE_GRASSBANK")) return false;
            float m = i * Spacing;
            return m <= 8100f || m >= 10400f;
        }
        static float CutPlinthAt(int i) => CutGrassAt(i) ? 0f : BankPlinth;
        static float CutClimbAt(int i) => 1f / (CutGrassAt(i) ? GrassBankBatter : BankBatter);
        /// <summary>Metres past the toe a cut's face reaches at height h over the waypoint plane.</summary>
        static float CutFaceRun(int i, float h) =>
            CutGrassAt(i) ? Mathf.Max(0f, h) * GrassBankBatter : Mathf.Max(0f, h - BankPlinth) * BankBatter;

        /// <summary>The theme's timber rail stretches (PSX_LURE_TIMBER=0: the theme's rail everywhere).</summary>
        internal static bool InTimberSpan(float m)
        {
            if (theme == null || theme.timberSpans == null || !WorldSwitch("PSX_LURE_TIMBER")) return false;
            foreach (var sp in theme.timberSpans) if (m >= sp.x && m <= sp.y) return true;
            return false;
        }

        static Material lureGrassBankMat;
        internal static Material LureGrassBankMat()
        {
            if (LwOn) return LwGrass("BankLawn", 4.5f, false);
            if (lureGrassBankMat == null)
                lureGrassBankMat = MakeMat(MeshPrefix + "BankGrass", Root + "/Art/City/Pack/grass_7_city.png", affine: 0f, tint: new Color(0.92f, 0.95f, 0.88f));
            return lureGrassBankMat;
        }
    }
}
