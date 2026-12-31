using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// A STRETCH OF THE RACE ROAD WITH ITS REAL CROSS-SECTION (mtnroads145-1226).
    ///
    /// A stage has ONE road width for its whole lap. Where the lap runs along a boulevard (Blowing Rock: Valley Boulevard and
    /// US 321, 7,748 to 9,424 m: two lanes open to four with a median, two signalled junctions, a divided highway) that drew
    /// a two-lane strip, and the boulevard's other half as a second road that "merged" into it.
    ///
    /// The stretch is traced by hand off the overhead photo and laid by tools/roads/mtnroad (Python) as one welded piece:
    /// pavement, gutters, curbs, islands, walks, the strip of land beside them, every line, bar and arrow, on lidar heights
    /// tied to the lap's own. This file reads that piece (Art/&lt;stage&gt;/&lt;pre&gt;_wide.json) and
    ///   * leaves the stage's own ring, verge strip and shoulder out between its ends;
    ///   * tells every question "how far from the road" (Refine) the distance to the piece's outline;
    ///   * grades the ground under and beside it, and keeps plants and houses off it;
    ///   * exchanges the side roads that were drawn over it for the ones that leave from its arms;
    ///   * hands the race its room, its lanes and its oncoming side per waypoint (TrackPath.wideL ...).
    /// Build-time switch PSX_MTNROAD=1; OFF by default, and then nothing here runs and no height, mesh or table changes.
    /// </summary>
    public static partial class PSXRacingBuilder
    {
        [Serializable] class WidePart { public int k; public string m; public float[] v, u, w; public int[] t; }
        [Serializable] class WideFence { public string kind; public float[] p; }
        [Serializable] class WideMast { public float[] foot, end, at; }
        [Serializable] class WideLine { public float[] p; }
        [Serializable]
        class WideFile   // wild 1: a mountain road without curbs, its verge is the stage's own
        {
            public float from, to, cl, band, half0; public float[] rest, bridges; public int wild, pastEnd; public WidePart[] parts;
            public int[] gx, gz; public float[] sd, ry, gy;
            public float lowTo;   // metres from the pavement at which the hand the ground lies under the laid land has run out (0 = it goes on to where the ground is itself again)
            public int i0; public float[] wl, wr, lf, lb, own, noBack, divided, drop;
            public SideRoadRec[] roads; public WideFence[] fences; public WideMast[] masts; public WideLine[] map, pave, clear; public WideOver[] overs;
        }
        static WideFile wide; static Dictionary<long, int> wideAt; static int wideI0, wideI1;
        static bool MtnRoadOn => Environment.GetEnvironmentVariable("PSX_MTNROAD") == "1";

        /// <summary>From StageLoadDem, before the side roads: the stage's wide stretch, if it has one.</summary>
        static void WideLoad()
        {
            wide = null; wideAt = null; wideI0 = wideI1 = -1; wideTop = null; wideRise = 0;
            if (!MtnRoadOn || track == null || !track.stage) return;
            string path = ProjectRootPath(StageArtDir + "/" + StagePrefix + "_wide.json");
            if (!File.Exists(path)) return;
            var f = JsonUtility.FromJson<WideFile>(File.ReadAllText(path));
            wideMouthRows.Clear(); wideHard = null; wideAt = new Dictionary<long, int>(f.gx.Length);
            for (int i = 0; i < f.gx.Length; i++) wideAt[SideKey(f.gx[i], f.gz[i])] = i;
            wideI0 = Mathf.RoundToInt(f.from / Spacing); wideI1 = Mathf.RoundToInt(f.to / Spacing);
            wide = f;
            // the photo may show a bridge's ends elsewhere than the stage's file (Blue Ridge Parkway over US 221: 48 m of bank read as bridge)
            if (f.bridges != null && f.bridges.Length > 1)
            {
                track.bridges = new Vector2[f.bridges.Length / 2];
                for (int i = 0; i < track.bridges.Length; i++) track.bridges[i] = new Vector2(f.bridges[i * 2], f.bridges[i * 2 + 1]);
            }
            Log($"Wide road: {f.from:0} to {f.to:0} m of the lap laid from the photo (PSX_MTNROAD), {f.parts.Length} parts, {f.gx.Length} field nodes.");
        }

        /// <summary>Is this station between the ends of the wide stretch (the ends themselves are the lap's own rings)? A stretch that
        /// begins before the lap does (from under 0: Gillespie Gap starts inside a junction) has the lap's first ring in it.</summary>
        static bool WideStation(int i) => wide != null && i > wideI0 && i < wideI1 && !WideRest(i, 0, 0);

        /// <summary>A stage may have two laid stretches with the plain lap between them (the file's "rest": from, to in lap metres, in pairs):
        /// is waypoint i in such a rest? The rest's own ends belong to it, or not (in0, in1: how many steps they are drawn in).</summary>
        static bool WideRest(int i, int in0, int in1)
        {
            if (wide.rest == null) return false;
            for (int k = 0; k + 1 < wide.rest.Length; k += 2)
                if (i >= Mathf.RoundToInt(wide.rest[k] / Spacing) + in0 && i <= Mathf.RoundToInt(wide.rest[k + 1] / Spacing) - in1) return true;
            return false;
        }
        /// <summary>Is the gap after this station laid by the wide stretch?</summary>
        static bool WideGap(int gap) => wide != null && gap >= wideI0 && gap < wideI1 && !WideRest(gap, 0, 1);

        /// <summary>At a point: metres to the outline of the pavement, its islands and its walks (negative inside), the road's
        /// height there (waypoint height, without RoadLift) and the ground's. False further than 46 m off.</summary>
        static bool WideAt(float x, float z, out float sd, out float ry, out float gy)
        {
            sd = ry = gy = 0f; if (wide == null) return false;
            float fx = x * 0.5f, fz = z * 0.5f; int cx = Mathf.FloorToInt(fx), cz = Mathf.FloorToInt(fz); float u = fx - cx, w = fz - cz;
            for (int k = 0; k < 4; k++)
            {
                if (!wideAt.TryGetValue(SideKey(cx + (k & 1), cz + (k >> 1)), out int i)) return false;
                float q = ((k & 1) == 0 ? 1f - u : u) * ((k >> 1) == 0 ? 1f - w : w);
                sd += wide.sd[i] * q; ry += wide.ry[i] * q; gy += wide.gy[i] * q;
            }
            return true;
        }

        /// <summary>From Refine: the distance to the road is the distance to the real road's edge.</summary>
        static void WideFoot(float x, float z, ref RoadFoot foot)
        {
            if (wide == null || !WideAt(x, z, out float sd, out float ry, out _)) return;
            float w = 1f - Mathf.InverseLerp(26f, 44f, sd), d = RoadWidth * 0.5f + sd;
            if (w <= 0f) return;
            if (WideStation(foot.s0) || WideStation(foot.s1)) { foot.d = Mathf.Lerp(foot.d, d, w); foot.roadY = Mathf.Lerp(foot.roadY, ry, w); }
            else if (d < foot.d) { foot.d = d; foot.roadY = ry; }
            if (foot.d < 0f) foot.d = 0f;
        }

        /// <summary>The land beside the wide stretch as it is drawn: the laid land, and past its outer rim the stage's own ground.</summary>
        static float WideLandY(float x, float z)
        {
            float g = DrapeY(x, z); if (!WideAt(x, z, out float sd, out _, out float gy) || sd > 14f) return g;
            return Mathf.Lerp(gy, g, Mathf.Clamp01((sd - 9.8f) / 4f));
        }

        /// <summary>From SideSurfaceY: a side road that leaves the wide stretch begins as wide as its mouth, and the stretch climbs
        /// along it (13 % on the Gillespie Gap road: 10 in from corner to corner): at the mouth every row takes the stretch's own
        /// height and slope, 10 m out it is the side road's own cross-section.</summary>
        static float WideMouthY(SideRoad sr, Vector3 p, float s, float lat, float own)
        {
            if (wide.wild == 0)
            {
                // a town's arms end level across, whatever the highway's grade is, and the pavement's edge often crosses the mouth at a slant: under the
                // laid pavement the road lies 2 cm below it, at its edge it begins flush with it, row by row, and 10 m on it is the road's own again
                if (s > 26f) return own;
                float laid = WideHard().At(p.x, p.z, out _); if (laid > own - 1.5f && laid < own + 1.5f) return laid - 0.02f;
                var (e, m) = WideMouthRows(sr); float f = Mathf.Clamp01(lat / Mathf.Max(sr.r.w0, 0.1f) + 0.5f) * (m.Length - 1); int i = Mathf.Min((int)f, m.Length - 2);
                return own + Mathf.Lerp(m[i], m[i + 1], f - i) * (1f - Mathf.SmoothStep(0f, 1f, (s - Mathf.Lerp(e[i], e[i + 1], f - i)) / 10f));
            }
            if (!WideAt(p.x, p.z, out float sd, out float ry, out _) || sd > 10f || !WideAt(sr.c[0].x, sr.c[0].z, out _, out float ry0, out _)) return own;
            // ... and 10 m along it at the latest: a drive that leaves at a flat angle stays beside the race road for long, and leaned 26 % on its slope (Four Wheel Drive).
            // Counted from where this row leaves the pavement, not from the road's first point: that may lie 7 m in under the pavement, and the ease was over before
            // the edge came (Gillespie Gap's gravel track at 5,324 m: a step of 10.7 in; the one at 4,460 m 3 in too low, the land stood over its edge)
            var (off, _) = WideMouthRows(sr); float across = Mathf.Clamp01(lat / Mathf.Max(sr.r.w0, 0.1f) + 0.5f) * (off.Length - 1); int row = Mathf.Min((int)across, off.Length - 2);
            float w = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.4f, 10f, Mathf.Max(sd, s - Mathf.Lerp(off[row], off[row + 1], across - row))));
            // a drive that leaves at a flat angle reaches a corner far in over the edge line: inside the outline it goes under, the pavement's edge stays the line one sees
            return Mathf.Lerp(ry + (sr.c[0].y - ry0) + RoadLift + 0.015f - 0.04f * Mathf.InverseLerp(0f, -0.25f, sd), own, w);
        }

        static readonly Dictionary<SideRoadRec, (float[] e, float[] m)> wideMouthRows = new Dictionary<SideRoadRec, (float[], float[])>();
        static TopGrid wideHard; static WideFile wideHardOf;
        static TopGrid wideLaid; static WideFile wideLaidOf;
        /// <summary>Everything laid but the paint, to be asked for its height.</summary>
        static TopGrid WideLaid()
        {
            if (wideLaid != null && wideLaidOf == wide) return wideLaid;
            wideLaid = new TopGrid(); wideLaidOf = wide;
            foreach (var p in wide.parts)
            {
                if (p.m == "white" || p.m == "yellow" || p.m == "curbface") continue;
                Vector3 V(int i) => new Vector3(p.v[3 * i], p.v[3 * i + 1], p.v[3 * i + 2]);
                for (int t = 0; t + 2 < p.t.Length; t += 3) wideLaid.Add(V(p.t[t]), V(p.t[t + 1]), V(p.t[t + 2]), false);
            }
            return wideLaid;
        }

        static TopGrid wideWalk; static WideFile wideWalkOf;
        /// <summary>On the street's own walk, curb or gutter (not a lot's): no porch, no front's plinth and no steps of a house stand there.</summary>
        static bool WideWalkAt(float x, float z)
        {
            if (wide == null) return false;
            if (wideWalk == null || wideWalkOf != wide)
            {
                wideWalk = new TopGrid(); wideWalkOf = wide;
                foreach (var p in wide.parts)
                {
                    if (p.k >= 29 || p.m != "walk" && p.m != "curb" && p.m != "gutter" && p.m != "ramp") continue;
                    Vector3 V(int i) => new Vector3(p.v[3 * i], p.v[3 * i + 1], p.v[3 * i + 2]);
                    for (int t = 0; t + 2 < p.t.Length; t += 3) wideWalk.Add(V(p.t[t]), V(p.t[t + 1]), V(p.t[t + 2]), false);
                }
            }
            return wideWalk.At(x, z, out _) > -1e8f;
        }

        /// <summary>The laid pavement a wheel rolls on (no walks, no curbs), to be asked for its height.</summary>
        static TopGrid WideHard()
        {
            if (wideHard != null && wideHardOf == wide) return wideHard;
            wideHard = new TopGrid(); wideHardOf = wide; wideMouthRows.Clear();
            foreach (var p in wide.parts)
            {
                if (p.m != "asphalt" && p.m != "gutter" && p.m != "gravel" && p.m != "sand") continue;
                Vector3 V(int i) => new Vector3(p.v[3 * i], p.v[3 * i + 1], p.v[3 * i + 2]);
                for (int t = 0; t + 2 < p.t.Length; t += 3) wideHard.Add(V(p.t[t]), V(p.t[t + 1]), V(p.t[t + 2]), true);
            }
            return wideHard;
        }

        /// <summary>Across a mouth in nine rows: how far out the laid pavement still lies under the road (e), and how much higher or lower than the
        /// road's own surface it is there (m).</summary>
        static (float[] e, float[] m) WideMouthRows(SideRoad sr)
        {
            var hard = WideHard(); if (wideMouthRows.TryGetValue(sr.r, out var was)) return was;
            var e = new float[9]; var m = new float[9]; var hit = new bool[9];
            for (int k = 0; k < 9; k++)
            {
                float lat = sr.r.w0 * (k / 8f - 0.5f); int none = 0;
                for (float s = -0.5f; s <= 16f && s <= sr.len && none < 4; s += 0.125f)
                {
                    float at = Mathf.Max(s, 0f) / SideStepM; Vector3 q = SideC(sr, at), n = SideN(sr, at); if (s < 0f) q += new Vector3(n.z, 0f, -n.x) * -s; q += n * lat;
                    float own = q.y + RoadLift + 0.012f - 0.015f * Mathf.Min(Mathf.Abs(lat), sr.r.w * 0.5f), y = hard.At(q.x, q.z, out _);
                    if (y > own - 1.5f && y < own + 1.5f) { e[k] = Mathf.Max(s, 0f); m[k] = y - own; hit[k] = true; none = 0; } else if (hit[k]) none++;
                }
            }
            for (int k = 0; k < 9; k++)      // past the mouth's corner: as the nearest place that has pavement
                if (!hit[k]) for (int o = 1; o < 9; o++) { int j = k - o >= 0 && hit[k - o] ? k - o : k + o < 9 && hit[k + o] ? k + o : -1; if (j >= 0) { m[k] = m[j]; e[k] = e[j]; break; } }
            return wideMouthRows[sr.r] = (e, m);
        }

        /// <summary>From StageGroundHeightAt: the ground lies a hand under the laid land, and is itself again 20 m out (in the mountains
        /// 44 m: the stage's own ground is dug out beside the road, up to 15 m under the hill of the survey, and the laid slope ended in
        /// a crest with a trench behind it).</summary>
        static float WideGround(float x, float z, float g)
        {
            if (!WideAt(x, z, out float sd, out _, out float gy)) return g;
            float low = wide.lowTo > 14f ? 0.30f * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(14f, wide.lowTo, sd))) : 0.30f;   // no laid land out there: a side road stood a foot over the ground beside it (12-29)
            return Mathf.Lerp(g, gy - low, 1f - Mathf.SmoothStep(0f, 1f, wide.wild != 0 ? Mathf.InverseLerp(15f, 44f, sd) : Mathf.InverseLerp(12f, 40f, sd)));
        }

        /// <summary>From ForEachStageLatticeSample: the lattice stays under all of it.</summary>
        static void WideLatticeSamples(Action<float, float, float> visit)
        {
            if (wide == null) return;
            for (int i = 0; i < wide.gx.Length; i++)
                if (wide.sd[i] < 8f) visit(wide.gx[i] * 2f, wide.gz[i] * 2f, wide.gy[i] - 0.12f);
        }

        /// <summary>From BuildPiers: how far along the deck a pair of piers must stand from its place on the deck's own grid so that it
        /// stands in open ground (the middle of the median) and not in the lanes, on an island or on a walk below. 0: it stands well.</summary>
        static float WidePier(Vector3 foot, Vector3 fwd)
        {
            if (wide == null || wide.pave == null || !WideAt(foot.x, foot.z, out _, out _, out _)) return 0f;
            float Sd(float a) => WidePaveSd(foot.x + fwd.x * a, foot.z + fwd.z * a);
            const float clear = PierHalf + 2.5f;
            if (Sd(0f) >= clear) return 0f;
            for (float a = 0.5f; a <= 20f; a += 0.5f)
                foreach (float s in new[] { 1f, -1f })
                    if (Sd(a * s) >= clear)
                    {
                        float b = a * s; while (Mathf.Abs(b) < 20f && Sd(b + 0.5f * s) > Sd(b)) b += 0.5f * s;
                        Log($"Wide road: two bridge piers at {foot.x:0},{foot.z:0} would stand in the lanes below, set {Mathf.Abs(b):0.0} m along the deck, {Sd(b):0.0} m from the pavement."); return b;
                    }
            return 0f;
        }

        /// <summary>Metres to the edge of the paved ground (lanes, walks; not the medians and islands inside them), negative on it.</summary>
        static float WidePaveSd(float x, float z)
        {
            float best = float.MaxValue; bool inside = false;
            foreach (var ring in wide.pave)
            {
                int n = ring.p.Length / 2;
                for (int i = 0, j = n - 1; i < n; j = i++)
                {
                    float ax = ring.p[2 * j] - x, az = ring.p[2 * j + 1] - z, bx = ring.p[2 * i] - x, bz = ring.p[2 * i + 1] - z, dx = bx - ax, dz = bz - az, l = dx * dx + dz * dz;
                    float t = l > 1e-8f ? Mathf.Clamp01(-(ax * dx + az * dz) / l) : 0f, qx = ax + dx * t, qz = az + dz * t; best = Mathf.Min(best, qx * qx + qz * qz);
                    if ((az > 0f) != (bz > 0f) && ax - az * dx / dz > 0f) inside = !inside;
                }
            }
            return inside ? -Mathf.Sqrt(best) : Mathf.Sqrt(best);
        }

        /// <summary>The top of the laid pavement at a place, or minus infinity. For a handful of asks (every triangle is looked at).</summary>
        static float WideRoadY(float x, float z)
        {
            float best = float.NegativeInfinity;
            foreach (var p in wide.parts)
            {
                if (p.m != "asphalt" && p.m != "gutter") continue;
                for (int k = 0; k + 2 < p.t.Length; k += 3)
                {
                    int a = p.t[k] * 3, b = p.t[k + 1] * 3, c = p.t[k + 2] * 3; float ax = p.v[a] - x, az = p.v[a + 2] - z, bx = p.v[b] - x, bz = p.v[b + 2] - z, cx = p.v[c] - x, cz = p.v[c + 2] - z;
                    float u = bx * cz - cx * bz, v = cx * az - ax * cz, w = ax * bz - bx * az, sum = u + v + w;
                    if (Mathf.Abs(sum) < 1e-6f || u / sum < -1e-3f || v / sum < -1e-3f || w / sum < -1e-3f) continue;
                    best = Mathf.Max(best, (u * p.v[a + 1] + v * p.v[b + 1] + w * p.v[c + 1]) / sum);
                }
            }
            return best;
        }

        /// <summary>The start or finish band of a lap whose line lies on a laid stretch: the same squares, 3 cm over the pavement that is really there.</summary>
        static void WideBand(string name, int idx, List<Vector3> pts, Vector3 fwd, Transform parent, Material mat)
        {
            Vector3 f = new Vector3(fwd.x, 0f, fwd.z).normalized, r = new Vector3(f.z, 0f, -f.x), o = pts[idx]; const int nx = 12, nz = 6; float w = RoadWidth;
            var v = new Vector3[(nx + 1) * (nz + 1)]; var u = new Vector2[v.Length]; var t = new List<int>();
            for (int j = 0; j <= nz; j++) for (int i = 0; i <= nx; i++)
            {
                Vector3 q = r * ((i / (float)nx - 0.5f) * w) + f * ((j / (float)nz - 0.5f) * 3f); float y = WideRoadY(o.x + q.x, o.z + q.z); q.y = (float.IsInfinity(y) ? o.y + RoadLift : y) + 0.03f - o.y;
                v[j * (nx + 1) + i] = q; u[j * (nx + 1) + i] = new Vector2(i / (float)nx, j / (float)nz);
                if (i < nx && j < nz) { int a = j * (nx + 1) + i, b = a + nx + 1; t.AddRange(new[] { a, b, b + 1, a, b + 1, a + 1 }); }
            }
            var m = new Mesh { vertices = v, uv = u, triangles = t.ToArray() }; m.RecalculateNormals(); m.RecalculateBounds(); SaveMesh(m, name + "Band");
            var go = new GameObject(name); go.transform.SetParent(parent, false); go.transform.position = o; go.AddComponent<MeshFilter>().sharedMesh = m; go.AddComponent<MeshRenderer>().sharedMaterial = mat; go.isStatic = true;
        }

        /// <summary>Pale dirt, pale gravel and ridged sand, made from the stage's own gravel picture (tools/roads/mtnroad).</summary>
        static string WideLooseDir => Root + "/Art/Gillespie/";

        static Dictionary<long, List<Vector3[]>> wideTop; static int wideRise;
        const float WideTopCell = 4f;

        /// <summary>
        /// From StageFillY: the top of the laid land (mown strip, bank, hillside; not the rock, nothing grows on it), or minus infinity.
        /// THE PLANTS ASK THE STAGE'S LATTICE FOR THEIR HEIGHT, and the lattice lies under all of this: half of the tufts, ferns and
        /// seedlings of the first two wide stretches stood 0.7 to 0.95 m below the ground one sees, and the roadside read as swept.
        /// </summary>
        static float WidePlantY(float x, float z)
        {
            if (wideTop == null)
            {
                wideTop = new Dictionary<long, List<Vector3[]>>(); var rimLow = WideRimLow();
                foreach (var p in wide.parts)
                {
                    if (p.m != "verge" && p.m != "floor") continue;
                    for (int k = 0; k + 2 < p.t.Length; k += 3)
                    {
                        Vector3 a = WideCorner(p, p.t[k], rimLow), b = WideCorner(p, p.t[k + 1], rimLow), c = WideCorner(p, p.t[k + 2], rimLow);
                        if (WideSteep(a, b, c)) continue;
                        var tri = new[] { a, b, c };
                        int x0 = Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)) / WideTopCell), x1 = Mathf.FloorToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x)) / WideTopCell);
                        int z0 = Mathf.FloorToInt(Mathf.Min(a.z, Mathf.Min(b.z, c.z)) / WideTopCell), z1 = Mathf.FloorToInt(Mathf.Max(a.z, Mathf.Max(b.z, c.z)) / WideTopCell);
                        for (int i = x0; i <= x1; i++) for (int j = z0; j <= z1; j++)
                            { long key = ((long)i << 32) ^ (uint)j; if (!wideTop.TryGetValue(key, out var l)) wideTop[key] = l = new List<Vector3[]>(); l.Add(tri); }
                    }
                }
            }
            float best = float.NegativeInfinity;
            if (!wideTop.TryGetValue(((long)Mathf.FloorToInt(x / WideTopCell) << 32) ^ (uint)Mathf.FloorToInt(z / WideTopCell), out var near)) return best;
            foreach (var t in near)
            {
                float ax = t[0].x - x, az = t[0].z - z, bx = t[1].x - x, bz = t[1].z - z, dx = t[2].x - x, dz = t[2].z - z;
                float u = bx * dz - dx * bz, v = dx * az - ax * dz, w = ax * bz - bx * az, sum = u + v + w;
                if (Mathf.Abs(sum) < 1e-6f || u / sum < -1e-3f || v / sum < -1e-3f || w / sum < -1e-3f) continue;
                best = Mathf.Max(best, (u * t[0].y + v * t[1].y + w * t[2].y) / sum);
            }
            if (best > float.NegativeInfinity) wideRise++;
            return best;
        }

        /// <summary>From BuildWorldKeepOut, a town beside the laid street: no lawn over its pavement, curbs, walks and side streets.</summary>
        static void WideTownKeep(byte[] mask)
        {
            foreach (var p in wide.parts)
            {
                if (p.m != "asphalt" && p.m != "gutter" && p.m != "curb" && p.m != "walk" && p.m != "ramp" && p.m != "concrete" && p.m != "gravel") continue;
                Vector3 V(int i) => new Vector3(p.v[3 * i], 0f, p.v[3 * i + 2]);
                for (int t = 0; t + 2 < p.t.Length; t += 3)
                {
                    Vector3 a = V(p.t[t]), b = V(p.t[t + 1]), c = V(p.t[t + 2]); int n = Mathf.Max(1, Mathf.CeilToInt(Mathf.Sqrt(Mathf.Max((b - a).sqrMagnitude, Mathf.Max((c - b).sqrMagnitude, (a - c).sqrMagnitude))) / 1.2f));
                    for (int i = 0; i <= n; i++) for (int j = 0; j <= n - i; j++)
                    {
                        Vector3 q = a + (b - a) * (i / (float)n) + (c - a) * (j / (float)n);
                        int cx = Mathf.FloorToInt((q.x - worldKeepX0) / WorldKeepCell), cz = Mathf.FloorToInt((q.z - worldKeepZ0) / WorldKeepCell);
                        if (cx >= 0 && cz >= 0 && cx < worldKeepCols && cz < worldKeepRows) mask[cz * worldKeepCols + cx] |= 4;
                    }
                }
            }
            if (wide.roads != null) foreach (var r in wide.roads) WorldBand(mask, WorldPts(r.xz), r.w * 0.5f + 0.6f, 4);
        }

        /// <summary>From StageKeepOut: nothing stands on it.</summary>
        static bool WideKeepOut(float x, float z) => (WideAt(x, z, out float sd, out _, out _) && sd < 1.6f) || WideClear(x, z);

        /// <summary>Open ground on the photo along the stretch (meadow, lawn, parking, buildings; the file's outlines): nothing is planted there.</summary>
        static bool WideClear(float x, float z)
        {
            if (wide.clear == null) return false;
            foreach (var ring in wide.clear)
            {
                int n = ring.p.Length / 2; bool inside = false;
                for (int i = 0, j = n - 1; i < n; j = i++)
                    if ((ring.p[2 * i + 1] > z) != (ring.p[2 * j + 1] > z) && x < (ring.p[2 * j] - ring.p[2 * i]) * (z - ring.p[2 * i + 1]) / (ring.p[2 * j + 1] - ring.p[2 * i + 1]) + ring.p[2 * i]) inside = !inside;
                if (inside) return true;
            }
            return false;
        }

        /// <summary>From StageSideRoadsLoad: the file's side roads without the ones the wide stretch replaces, and with its own.</summary>
        static SideRoadRec[] WideSideRoads(SideRoadRec[] roads)
        {
            if (wide == null) return roads;
            var o = new List<SideRoadRec>();
            foreach (var r in roads) if (Array.FindIndex(wide.drop, d => Mathf.Abs(d - r.st) < 1f) < 0) o.Add(r);
            int kept = o.Count; if (wide.roads != null) o.AddRange(wide.roads);
            Log($"Wide road: {roads.Length - kept} side roads of the file replaced, {o.Count - kept} leave from its arms.");
            return o.ToArray();
        }

        /// <summary>From StageSideRoadsLoad: no cut face, no rail and no fall warrant along the stretch.</summary>
        static void WideMouths(bool[][] mouth, bool[][] gap)
        {
            if (wide == null) return;
            for (int s = 0; s < 2; s++) for (int i = Mathf.Max(0, wideI0); i <= wideI1 && i < mouth[s].Length; i++) if (!WideRest(i, 1, 1)) mouth[s][i] = gap[s][i] = true;
        }

        /// <summary>
        /// From StageSideRoadsLoad: a drive that leaves a laid stretch near its end and runs on beside the PLAIN lap. Only the stations inside the
        /// stretch were opened (WideMouths), so the lap's own cut slope and earth fill lay over the drive as if it were not there (Gillespie Gap's
        /// lower road at 2,728, 2,916, 3,136 and 6,344 m: 693 of 693 covered points at stations that were not opened, up to 11 ft of earth).
        /// The roadside opens wherever the survey's hill stands higher than the drive, as far out as a slope of the lap was found to reach (27.5 m
        /// from its middle); the rail goes only where the drive passes within 3 m of the pavement, as at every other side road.
        /// </summary>
        static void WideDriveOpens(SideRoad sr, bool[][] mouth, bool[][] gap)
        {
            const float reach = 28f; float half = RoadWidth * 0.5f, steepest = 0f; int opened = 0, first = -1, last = -1;
            void Open(bool[][] t, int s, int i) { if (ReferenceEquals(t, mouth) && !t[s][i]) { opened++; if (first < 0) first = i; last = i; } t[s][i] = true; }
            for (int i = 0; i < sr.Count; i++)
            {
                float hw = SideHalfAt(sr, i, 1f) + 1.6f;
                for (float u = -1f; u <= 1.01f; u += 0.25f)
                {
                    Vector3 p = SideC(sr, i) + SideN(sr, i) * (hw * u);
                    if (!StageCorridor(p.x, p.z, reach, out RoadFoot ft) || ft.d < half - 0.5f || SideFarSide(sr, ft)) continue;
                    bool close = ft.d < half + 3f;
                    if (!close && StageDemY(p.x, p.z) < p.y + RoadLift) continue;      // the hill lies lower than the drive: no slope of the lap comes over it
                    int s = SideIx(ft.side); Open(mouth, s, ft.s0); Open(mouth, s, ft.s1);
                    if (close) { Open(gap, s, ft.s0); Open(gap, s, ft.s1); }
                    else steepest = Mathf.Max(steepest, (p.y - ft.roadY) / Mathf.Max(ft.d - half - 1.5f, 1f));
                }
            }
            if (opened > 0) Log($"Wide road: {(string.IsNullOrEmpty(sr.Name) ? sr.r.cls : sr.Name)} at {sr.r.st:0} m runs on beside the plain lap: {opened} station-sides opened for it, {first * Spacing:0} to {last * Spacing:0} m, the land between them rises {steepest * 100f:0} % at most.");
        }

        /// <summary>From FillGridFor: an earth fill stays under a drive of the laid stretch, and off it no steeper than 1 in 2.5 (it lay 8 ft over the
        /// one at 2,911 m of Gillespie Gap). Other side roads: as they were.</summary>
        static float WideFillCap(float x, float z, float y)
        {
            if (wide == null || !SideNear(x, z, 12f, out SideRoad sr, out _, out float lat, out float ry) || sr.r.cont != 3) return y;
            return Mathf.Min(y, ry + RoadLift - SideLandUnderM + 0.4f * Mathf.Max(0f, Mathf.Abs(lat) - sr.r.w * 0.5f - 1f));
        }

        /// <summary>Is a place (lap metres) in one of a table's stretches (from, to in pairs)?</summary>
        static bool WideIn(float[] t, float s) { if (t != null) for (int k = 0; k + 1 < t.Length; k += 2) if (s >= t[k] && s <= t[k + 1]) return true; return false; }

        /// <summary>From BuildTrack: the race's room, lanes and oncoming side, one value a waypoint.</summary>
        static void WideBakeInto(TrackPath path)
        {
            if (wide == null) return;
            int n = path.waypoints.Length; path.wideL = new float[n]; path.wideR = new float[n]; path.laneF = new float[n]; path.laneB = new float[n]; path.ownMid = new float[n]; path.wideFlag = new byte[n];
            for (int k = 0; k < wide.wl.Length; k++)
            {
                int i = wide.i0 + k; if (i < 0 || i >= n || WideRest(i, 1, 1)) continue;
                path.wideL[i] = wide.wl[k]; path.wideR[i] = wide.wr[k]; path.laneF[i] = wide.lf[k]; path.laneB[i] = wide.lb[k]; path.ownMid[i] = wide.own[k];
                float s = i * Spacing; byte f = 1;
                if (WideIn(wide.noBack, s)) f |= 2;
                if (WideIn(wide.divided, s)) f |= 4;
                path.wideFlag[i] = f;
            }
        }

        /// <summary>
        /// From SaveMesh. THE PLAYER KEEPS TEXTURE COORDINATES IN HALF PRECISION (Player settings, vertex compression; read back
        /// out of PC146's scene file): 150 tiles from the origin one step is an eighth of a tile, 1.6 m of ground, and the verge
        /// beside Cone Road came out as stripes. The land's coordinates are the world's (x / 13 m), so every mesh of it takes its own
        /// whole number of tiles off; in fours, because the grass lies 3.25 times to a tile: no seam moves.
        /// </summary>
        static void UvNearZero(Mesh m, string name)
        {
            if (!MtnRoadOn || track == null || !track.stage) return;
            if (!name.Contains("SideRoad") && !name.Contains("RoadEdge") && !name.Contains("StageGroundN")) return;
            if (name.Contains("SideRoad_W") && !name.Contains("KerbLand") && !name.Contains("_Floor") && !name.Contains("_Bed")) return;     // pavement and curbs: BuildWideRoad
            var uv = m.uv; if (uv == null || uv.Length == 0) return;
            Vector2 a = uv[0], b = uv[0]; foreach (var q in uv) { a = Vector2.Min(a, q); b = Vector2.Max(b, q); }
            var off = new Vector2(Mathf.Round((a.x + b.x) * 0.125f) * 4f, Mathf.Round((a.y + b.y) * 0.125f) * 4f);
            if (off == Vector2.zero) return;
            for (int i = 0; i < uv.Length; i++) uv[i] -= off;
            m.uv = uv;
        }

        static float WideMapY(float x, float z) => WideAt(x, z, out _, out _, out float gy) ? gy : DrapeY(x, z);

        /// <summary>The land past the mown strip and the steep faces, kept until the stage's own floor and rock are made.</summary>
        static readonly List<(int k, bool rock, SideBuf b)> wideLater = new List<(int, bool, SideBuf)>();
        static SideBuf Pick(SideBuf from, List<int> tri)
        {
            var to = new SideBuf(); var map = new Dictionary<int, int>();
            foreach (int i in tri) { if (!map.TryGetValue(i, out int j)) map[i] = j = to.Add(from.v[i], from.uv[i].x, from.uv[i].y); to.t.Add(j); }
            return to;
        }

        /// <summary>From BuildStageSideRoads, once the hillside's floor and the cuts' rock are loaded.</summary>
        static void WideLandLater(Material floor, Material rock)
        {
            if (wide == null || wideLater.Count == 0) return;
            var root = GameObject.Find("WideRoad"); if (root == null) return;
            var by = new SortedDictionary<int, (SideBuf floor, SideBuf rock)>(); float m2 = 0f;
            foreach (var (k, isRock, b) in wideLater)
            {
                if (!by.TryGetValue(k, out var q)) by[k] = q = (new SideBuf(), new SideBuf());
                Join(isRock ? q.rock : q.floor, b);
                if (isRock) for (int i = 0; i + 2 < b.t.Count; i += 3) m2 += Vector3.Cross(b.v[b.t[i + 1]] - b.v[b.t[i]], b.v[b.t[i + 2]] - b.v[b.t[i]]).magnitude * 0.5f;
            }
            var cut = WideRockOn ? WideRockRelief(by) : null;
            foreach (var kv in by)
            {
                string id = "SideRoad_W" + kv.Key + "_Floor"; SideBuf face = null, fringe = null;
                if (cut != null && cut.TryGetValue(kv.Key, out var c)) (face, fringe) = c;
                if (face == null)
                {
                    var go = SideGO(root.transform, id, 0, (kv.Value.floor, floor), (kv.Value.rock, rock));
                    if (go == null) continue;
                    var mc = go.AddComponent<MeshCollider>(); mc.sharedMesh = go.GetComponent<MeshFilter>().sharedMesh; mc.sharedMaterial = SlidePhys();
                    continue;
                }
                // what a car meets stays the laid land itself; what is seen is the floor with its ragged edge, and the broken rock by itself
                // ("StageBank" and a number: the light bake gives such a mesh the cuts' second light)
                var solid = new SideBuf(); Join(solid, kv.Value.floor); Join(solid, kv.Value.rock); Join(kv.Value.floor, fringe);
                var land = SideGO(root.transform, id, 0, (kv.Value.floor, floor));
                var lc = land.AddComponent<MeshCollider>(); lc.sharedMesh = SideMesh(id + "Coll", solid); lc.sharedMaterial = SlidePhys();
                if (face.t.Count > 0) SideGO(root.transform, "StageBank" + (7000 + kv.Key), 0, (face, rock));
            }
            Log($"Wide road land: {by.Count} pieces of hillside floor, {m2:0} m2 steeper than soil lies, as rock.");
            wideLater.Clear();
        }

        // ---- (mtnroads 12-29, coordinator: the rock at 3,520 and 4,804 m of Gillespie Gap "looks like flat slabs with a hard edge against the leaf
        // slope") THE ROCK IN THE LAID LAND, broken as the stage's own cuts are (ReliefDepth): its triangles, up to 4 m long, split to two feet and
        // set back into the hill by the blocks' field, nothing at the edge, all of it five feet in. And the edge itself is no longer the coarse
        // triangles' own: earth and leaves reach up to three feet over the rock, and as raggedly.
        static readonly bool WideRockOn = System.Environment.GetEnvironmentVariable("PSX_WIDEROCK") != "0";
        const float WideRockEdge = 0.65f, WideRockIn = 1.5f, WideRockMost = 1f;
        static Dictionary<int, (SideBuf rock, SideBuf fringe)> WideRockRelief(SortedDictionary<int, (SideBuf floor, SideBuf rock)> by)
        {
            // one skin of all pieces, corners at the same place (5 mm) being one
            var pos = new List<Vector3>(); var uv = new List<Vector2>(); var nrm = new List<Vector3>(); var at = new Dictionary<Vector3Int, int>(); var tri = new List<(int a, int b, int c, int k)>();
            int Id(Vector3 p, Vector2 u)
            {
                var key = new Vector3Int(Mathf.RoundToInt(p.x * 200f), Mathf.RoundToInt(p.y * 200f), Mathf.RoundToInt(p.z * 200f));
                if (!at.TryGetValue(key, out int i)) { at[key] = i = pos.Count; pos.Add(p); uv.Add(u); nrm.Add(Vector3.zero); }
                return i;
            }
            foreach (var kv in by)
            {
                var r = kv.Value.rock;
                for (int i = 0; i + 2 < r.t.Count; i += 3)
                {
                    int a = Id(r.v[r.t[i]], r.uv[r.t[i]]), b = Id(r.v[r.t[i + 1]], r.uv[r.t[i + 1]]), c = Id(r.v[r.t[i + 2]], r.uv[r.t[i + 2]]);
                    if (a == b || b == c || a == c) continue;
                    tri.Add((a, b, c, kv.Key)); Vector3 n = Vector3.Cross(pos[b] - pos[a], pos[c] - pos[a]); nrm[a] += n; nrm[b] += n; nrm[c] += n;
                }
            }
            if (tri.Count == 0) return null;
            long E(int a, int b) => a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
            var use = new Dictionary<long, int>(); var up = new List<int>(); for (int i = 0; i < pos.Count; i++) up.Add(i);
            int Top(int x) { while (up[x] != x) x = up[x] = up[up[x]]; return x; }
            foreach (var t in tri)
            {
                foreach (long e in new[] { E(t.a, t.b), E(t.b, t.c), E(t.c, t.a) }) { use.TryGetValue(e, out int n); use[e] = n + 1; }
                up[Top(t.b)] = Top(t.a); up[Top(t.c)] = Top(t.a);
            }
            // its edge: the sides only one triangle has. They are never split, so nothing opens toward the ground beside it
            var rim = new HashSet<long>(); var near = new Dictionary<Vector2Int, List<(Vector3 a, Vector3 b)>>();
            foreach (var kv in use)
            {
                if (kv.Value != 1) continue;
                rim.Add(kv.Key); Vector3 a = pos[(int)(kv.Key >> 32)], b = pos[(int)(kv.Key & 0xFFFFFFFFL)];
                for (int x = Mathf.FloorToInt((Mathf.Min(a.x, b.x) - 2f) * 0.5f); x <= Mathf.FloorToInt((Mathf.Max(a.x, b.x) + 2f) * 0.5f); x++)
                    for (int z = Mathf.FloorToInt((Mathf.Min(a.z, b.z) - 2f) * 0.5f); z <= Mathf.FloorToInt((Mathf.Max(a.z, b.z) + 2f) * 0.5f); z++)
                    { var c = new Vector2Int(x, z); if (!near.TryGetValue(c, out var l)) near[c] = l = new List<(Vector3, Vector3)>(); l.Add((a, b)); }
            }
            float ToRim(Vector3 p)
            {
                float best = 2f; if (!near.TryGetValue(new Vector2Int(Mathf.FloorToInt(p.x * 0.5f), Mathf.FloorToInt(p.z * 0.5f)), out var l)) return best;
                foreach (var (a, b) in l) { Vector3 d = b - a; float u = Mathf.Clamp01(Vector3.Dot(p - a, d) / Mathf.Max(d.sqrMagnitude, 1e-6f)); best = Mathf.Min(best, (a + d * u - p).magnitude); }
                return best;
            }
            // each outcrop its own beds, measured along its own face
            var way = new Dictionary<int, Vector3>(); foreach (var t in tri) { int g = Top(t.a); way.TryGetValue(g, out var h); way[g] = h + Vector3.Cross(pos[t.b] - pos[t.a], pos[t.c] - pos[t.a]); }
            var along = new Dictionary<int, (Vector3 t, int seed)>();
            foreach (var kv in way) { Vector3 h = new Vector3(kv.Value.x, 0f, kv.Value.z); if (h.sqrMagnitude < 1e-6f) h = Vector3.forward; along[kv.Key] = (Vector3.Cross(Vector3.up, h).normalized, Mathf.Abs(Mathf.RoundToInt(pos[kv.Key].x * 3f) * 31 + Mathf.RoundToInt(pos[kv.Key].z * 3f)) % 9973); }
            for (int turn = 0; turn < 7; turn++)
            {
                var mid = new Dictionary<long, int>(); var next = new List<(int a, int b, int c, int k)>(tri.Count * 2); bool any = false;
                int Mid(int a, int b)
                {
                    long e = E(a, b); if (rim.Contains(e) || (pos[a] - pos[b]).sqrMagnitude <= WideRockEdge * WideRockEdge) return -1;
                    if (!mid.TryGetValue(e, out int m)) { mid[e] = m = pos.Count; pos.Add((pos[a] + pos[b]) * 0.5f); uv.Add((uv[a] + uv[b]) * 0.5f); nrm.Add(nrm[a].normalized + nrm[b].normalized); up.Add(Top(a)); }
                    return m;
                }
                foreach (var t in tri)
                {
                    int a = t.a, b = t.b, c = t.c, x = Mid(a, b), y = Mid(b, c), z = Mid(c, a); int n = (x >= 0 ? 1 : 0) + (y >= 0 ? 1 : 0) + (z >= 0 ? 1 : 0);
                    if (n == 0) { next.Add(t); continue; }
                    any = true;
                    if (n == 3) { next.Add((a, x, z, t.k)); next.Add((x, b, y, t.k)); next.Add((z, y, c, t.k)); next.Add((x, y, z, t.k)); continue; }
                    // turned until the whole side is c-a (two split) or the split one is a-b (one split)
                    while (n == 2 ? z >= 0 : x < 0) { (a, b, c) = (b, c, a); (x, y, z) = (y, z, x); }
                    if (n == 2) { next.Add((x, b, y, t.k)); next.Add((a, x, y, t.k)); next.Add((a, y, c, t.k)); }
                    else { next.Add((a, x, c, t.k)); next.Add((x, b, c, t.k)); }
                }
                tri = next; if (!any) break;
            }
            var to = new Vector3[pos.Count]; var far = new float[pos.Count]; float deep = 0f;
            for (int i = 0; i < to.Length; i++)
            {
                Vector3 p = pos[i], n = nrm[i]; var (t, seed) = along[Top(i)]; far[i] = ToRim(p); n.y *= 0.3f;
                float k = Mathf.Clamp01(far[i] / WideRockIn); k = k * k * (3f - 2f * k);
                float d = k * Mathf.Clamp(ReliefDepth(Vector3.Dot(p, t), p.y, seed) - 0.55f, -ReliefProud, WideRockMost); deep = Mathf.Max(deep, d); to[i] = p - n.normalized * d;
            }
            var res = new Dictionary<int, (SideBuf rock, SideBuf fringe)>(); var maps = new Dictionary<(int, bool), Dictionary<int, int>>(); int fine = 0, soil = 0;
            foreach (var t in tri)
            {
                if (!res.TryGetValue(t.k, out var q)) res[t.k] = q = (new SideBuf(), new SideBuf());
                Vector3 m = (pos[t.a] + pos[t.b] + pos[t.c]) / 3f; int seed = along[Top(t.a)].seed; float a = Vector3.Dot(m, along[Top(t.a)].t);
                bool earth = ToRim(m) < RNoise(a / 1.1f, m.y / 0.9f, seed + 71) * 1.3f - 0.3f; var b = earth ? q.fringe : q.rock; if (earth) soil++; else fine++;
                if (!maps.TryGetValue((t.k, earth), out var map)) maps[(t.k, earth)] = map = new Dictionary<int, int>();
                foreach (int i in new[] { t.a, t.b, t.c }) { if (!map.TryGetValue(i, out int j)) map[i] = j = b.Add(to[i], uv[i].x, uv[i].y); b.t.Add(j); }
            }
            Log($"Wide rock: {way.Count} outcrops, {fine} triangles of broken rock, {soil} of earth over its edge, set back {deep:0.00} m at most.");
            return res;
        }

        // ---- (mtnroads 12-29) THE CLOSING OF THE LAND, IN THE BUILD ITSELF. Worked out beforehand on a printed stage it was stale as soon as
        // the ground beside it changed (Valley Boulevard: 24 m of open edges, 190 m after the ground's new blend). Now every outer edge of the laid
        // land that stands over what is really built beside it gets a slope down into it, 1 up for 1.5 out; at a road a face straight down.
        class TopGrid
        {
            const float C = 4f; readonly Dictionary<long, List<int>> cells = new Dictionary<long, List<int>>(); readonly List<Vector3> v = new List<Vector3>(); readonly List<bool> road = new List<bool>();
            static long Key(int a, int b) => ((long)a << 32) ^ (uint)b;
            public int Count => road.Count;
            public void Add(Vector3 a, Vector3 b, Vector3 c, bool isRoad)
            {
                if ((b.z - a.z) * (c.x - a.x) - (b.x - a.x) * (c.z - a.z) < 1e-7f) return;   // looks down, or stands
                int id = road.Count; road.Add(isRoad); v.Add(a); v.Add(b); v.Add(c);
                int x0 = Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)) / C), x1 = Mathf.FloorToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x)) / C), z0 = Mathf.FloorToInt(Mathf.Min(a.z, Mathf.Min(b.z, c.z)) / C), z1 = Mathf.FloorToInt(Mathf.Max(a.z, Mathf.Max(b.z, c.z)) / C);
                for (int i = x0; i <= x1; i++) for (int j = z0; j <= z1; j++) { long k = Key(i, j); if (!cells.TryGetValue(k, out var l)) cells[k] = l = new List<int>(); l.Add(id); }
            }
            /// <summary>The uppermost face over a place, or minus infinity.</summary>
            public float At(float x, float z, out bool isRoad)
            {
                isRoad = false; float best = float.NegativeInfinity; if (!cells.TryGetValue(Key(Mathf.FloorToInt(x / C), Mathf.FloorToInt(z / C)), out var l)) return best;
                foreach (int id in l)
                {
                    Vector3 a = v[3 * id], b = v[3 * id + 1], c = v[3 * id + 2]; float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z); if (Mathf.Abs(d) < 1e-9f) continue;
                    float u = ((b.z - c.z) * (x - c.x) + (c.x - b.x) * (z - c.z)) / d, w = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / d, t = 1f - u - w; if (u < -1e-4f || w < -1e-4f || t < -1e-4f) continue;
                    float y = u * a.y + w * b.y + t * c.y; if (y > best) { best = y; isRoad = road[id]; }
                }
                return best;
            }
        }
        static readonly System.Text.RegularExpressions.Regex wideBeside = new System.Text.RegularExpressions.Regex("^(GroundN|GroundF|SideRoad_[0-9]|RoadEdge|Road|Kerb|Shoulder|Bank|Cut|Verge|Terrain|EndPad)");
        static readonly System.Text.RegularExpressions.Regex wideBesideRoad = new System.Text.RegularExpressions.Regex("^(SideRoad_[0-9]+$|SideRoad_[0-9]+_(?!Edge)|Road$|Road_|Road[0-9]|Kerb)");

        static void WideSkirts(List<Vector3> pts, Transform parent)
        {
            if (wide == null) return;
            var root = GameObject.Find("WideRoad"); if (root == null) return;
            var rimLow = WideRimLow(); var own = new TopGrid(); var cnt = new Dictionary<(long, long), int>(); var rim = new List<(WidePart p, Vector3 a, Vector3 b, Vector3 c, (long, long) key)>(); var box = new Dictionary<long, bool>();
            foreach (var p in wide.parts)
            {
                if (p.m == "white" || p.m == "yellow" || p.m == "curbface" || p.m == "ramp") continue; bool land = p.m == "verge" || p.m == "floor" || p.m == "walk";   // a walk that ends in the open (6,036 m) stands on a bank too
                for (int k = 0; k + 2 < p.t.Length; k += 3)
                {
                    Vector3 a = WideCorner(p, p.t[k], rimLow), b = WideCorner(p, p.t[k + 1], rimLow), c = WideCorner(p, p.t[k + 2], rimLow); own.Add(a, b, c, false);
                    for (int e = 0; e < 3; e++)
                    {
                        Vector3 q = e == 0 ? a : e == 1 ? b : c, r = e == 0 ? b : e == 1 ? c : a, o = e == 0 ? c : e == 1 ? a : b; long kq = RimKey(q.x, q.z), kr = RimKey(r.x, r.z); if (kq == kr) continue;
                        var key = kq < kr ? (kq, kr) : (kr, kq); cnt.TryGetValue(key, out int n); cnt[key] = n + 1; if (land) rim.Add((p, q, r, o, key));
                    }
                }
            }
            rim.RemoveAll(x => cnt[x.key] != 1);
            foreach (var x in rim) for (int i = -3; i <= 3; i++) for (int j = -3; j <= 3; j++) box[((long)(Mathf.FloorToInt(x.a.x / 4f) + i) << 32) ^ (uint)(Mathf.FloorToInt(x.a.z / 4f) + j)] = true;
            var beside = new TopGrid();
            foreach (var mf in parent.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null || !wideBeside.IsMatch(mf.name) || mf.name.Contains("Coll")) continue; var vs = mf.sharedMesh.vertices; var M = mf.transform.localToWorldMatrix; for (int i = 0; i < vs.Length; i++) vs[i] = M.MultiplyPoint3x4(vs[i]);
                bool isRoad = wideBesideRoad.IsMatch(mf.name);
                for (int s = 0; s < mf.sharedMesh.subMeshCount; s++)
                {
                    var t = mf.sharedMesh.GetTriangles(s);
                    for (int k = 0; k + 2 < t.Length; k += 3)
                    {
                        Vector3 a = vs[t[k]], b = vs[t[k + 1]], c = vs[t[k + 2]]; bool near = false; int x0 = Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)) / 4f), x1 = Mathf.FloorToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x)) / 4f), z0 = Mathf.FloorToInt(Mathf.Min(a.z, Mathf.Min(b.z, c.z)) / 4f), z1 = Mathf.FloorToInt(Mathf.Max(a.z, Mathf.Max(b.z, c.z)) / 4f);
                        if (x1 - x0 > 60 || z1 - z0 > 60) continue;
                        for (int i = x0; i <= x1 && !near; i++) for (int j = z0; j <= z1 && !near; j++) near = box.ContainsKey(((long)i << 32) ^ (uint)j);
                        if (near) beside.Add(a, b, c, isRoad);
                    }
                }
            }
            // outward at a corner: between the edges that meet there
            var outAt = new Dictionary<long, Vector2>(); Vector2 Out(Vector3 a, Vector3 b, Vector3 c) { var n = new Vector2(b.z - a.z, a.x - b.x).normalized; return Vector2.Dot(n, new Vector2(c.x - a.x, c.z - a.z)) > 0f ? -n : n; }
            foreach (var x in rim) { var n = Out(x.a, x.b, x.c); foreach (var q in new[] { x.a, x.b }) { long k = RimKey(q.x, q.z); outAt.TryGetValue(k, out var was); outAt[k] = was + n; } }
            // the foot under a point of the edge: down the slope until it is under what lies there; a road beside it: straight down
            Vector3 Foot(Vector3 q, Vector2 n)
            {
                float yn = beside.At(q.x + n.x * 0.04f, q.z + n.y * 0.04f, out bool rd); if (float.IsNegativeInfinity(yn)) yn = beside.At(q.x + n.x * 0.25f, q.z + n.y * 0.25f, out rd); if (float.IsNegativeInfinity(yn)) return new Vector3(q.x, q.y - 0.5f, q.z);
                if (yn > q.y - 0.02f) return new Vector3(q.x + n.x * 0.03f, q.y - 0.08f, q.z + n.y * 0.03f);
                Vector3 straight = new Vector3(q.x + n.x * 0.04f, yn - 0.10f, q.z + n.y * 0.04f); if (rd) return straight;
                for (float t = 0.15f; t < 7f; t += 0.15f)
                {
                    float x = q.x + n.x * t, z = q.z + n.y * t, y = q.y - t / 1.5f, g = beside.At(x, z, out bool r2); if (r2 || float.IsNegativeInfinity(g) || own.At(x, z, out _) > y + 0.02f && t > 0.3f) return straight;
                    if (y <= g - 0.04f) return new Vector3(x, y, z);
                }
                return straight;
            }
            GroundUvOrigin(pts, out float uox, out float uoz); float tile = Mathf.Max(theme.groundTile, 0.01f); var by = new SortedDictionary<int, (SideBuf lawn, SideBuf floor)>(); float len = 0f, most = 0f; int faces = 0;
            foreach (var x in rim)
            {
                float L = (new Vector2(x.b.x - x.a.x, x.b.z - x.a.z)).magnitude; if (L < 0.02f) continue; Vector2 n = Out(x.a, x.b, x.c); int m = Mathf.Max(1, Mathf.CeilToInt(L / 0.8f)); bool open = false; float gapMost = 0f;
                for (int s = 0; s <= 2 * m; s++)
                {
                    Vector3 q = Vector3.Lerp(x.a, x.b, Mathf.Clamp(s / (2f * m), 0.02f, 0.98f)); if (own.At(q.x + n.x * 0.03f, q.z + n.y * 0.03f, out _) > q.y - 0.02f) continue;
                    float yo = beside.At(q.x + n.x * 0.03f, q.z + n.y * 0.03f, out _), yi = beside.At(q.x - n.x * 0.02f, q.z - n.y * 0.02f, out _); float gap = float.IsNegativeInfinity(yo) ? 0.5f : q.y - yo; if (gap > 0.02f && q.y > yi) { open = true; gapMost = Mathf.Max(gapMost, gap); }
                }
                if (!open) continue; len += L; most = Mathf.Max(most, gapMost);
                if (!by.TryGetValue(x.p.k, out var pair)) by[x.p.k] = pair = (new SideBuf(), new SideBuf()); var buf = x.p.m == "floor" ? pair.floor : pair.lawn;
                Vector2 na = outAt[RimKey(x.a.x, x.a.z)].normalized, nb = outAt[RimKey(x.b.x, x.b.z)].normalized; if (na == Vector2.zero || Vector2.Dot(na, n) < 0.3f) na = n; if (nb == Vector2.zero || Vector2.Dot(nb, n) < 0.3f) nb = n;
                int pt = -1, pf = -1;
                for (int s = 0; s <= m; s++)
                {
                    float f = s / (float)m; Vector3 q = Vector3.Lerp(x.a, x.b, f); Vector2 nn = s == 0 ? na : s == m ? nb : n; Vector3 ft = Foot(q, nn);
                    int a = buf.Add(q, (q.x - uox) / tile, (q.z - uoz) / tile), b = buf.Add(ft, (ft.x - uox + nn.x * (q.y - ft.y) * 0.5f) / tile, (ft.z - uoz + nn.y * (q.y - ft.y) * 0.5f) / tile);
                    if (s > 0)
                    {
                        // seen from outside and above
                        Vector3 A = buf.v[pt], B = buf.v[a], F = buf.v[pf]; bool fwd = Vector3.Dot(Vector3.Cross(B - A, F - A), new Vector3(n.x, 0.2f, n.y)) > 0f;
                        if (fwd) buf.t.AddRange(new[] { pt, a, pf, a, b, pf }); else buf.t.AddRange(new[] { pt, pf, a, a, pf, b }); faces += 2;
                    }
                    pt = a; pf = b;
                }
            }
            foreach (var kv in by)
            {
                var land = root.transform.Find("SideRoad_W" + kv.Key + "_KerbLand"); var fl = root.transform.Find("SideRoad_W" + kv.Key + "_Floor"); if (fl == null) fl = land; if (land == null) land = fl; if (land == null) continue;
                var go = SideGO(root.transform, "SideRoad_W" + kv.Key + "_Skirt", 0, (kv.Value.lawn, land.GetComponent<MeshRenderer>().sharedMaterials[0]), (kv.Value.floor, fl.GetComponent<MeshRenderer>().sharedMaterials[0])); if (go == null) continue;
                var mc = go.AddComponent<MeshCollider>(); mc.sharedMesh = go.GetComponent<MeshFilter>().sharedMesh; mc.sharedMaterial = SlidePhys();
            }
            Log($"Wide road skirts: {len:0} m of the land's {rim.Count} outer edges stood over what lies beside them (most {most:0.00} m), closed with {faces} faces against {beside.Count} built ones.");
        }

        static long RimKey(float x, float z) => ((long)Mathf.RoundToInt(x * 50f) << 32) ^ (uint)Mathf.RoundToInt(z * 50f);

        /// <summary>The rim's points lie a hand under the ground, but the ground may sink between two of them (they stand 3.5 m apart):
        /// how much lower each must go for the whole edge to stay under. Asked every 40 cm; a point shared by two pieces gets one answer.</summary>
        static Dictionary<long, float> WideRimLow()
        {
            var low = new Dictionary<long, float>(); var cnt = new Dictionary<(long, long), int>(); var ends = new List<((long, long) key, Vector2 a, Vector2 b)>();
            foreach (var p in wide.parts)
            {
                if (p.m != "verge" && p.m != "floor") continue;
                for (int k = 0; k < p.t.Length; k++)
                {
                    int i = p.t[k], j = p.t[k % 3 == 2 ? k - 2 : k + 1];
                    if (p.w[i] < 0.999f || p.w[j] < 0.999f) continue;
                    Vector2 a = new Vector2(p.v[3 * i], p.v[3 * i + 2]), b = new Vector2(p.v[3 * j], p.v[3 * j + 2]);
                    long ka = RimKey(a.x, a.y), kb = RimKey(b.x, b.y); var key = ka < kb ? (ka, kb) : (kb, ka);
                    cnt.TryGetValue(key, out int n); cnt[key] = n + 1; if (n == 0) ends.Add((key, a, b));
                }
            }
            foreach (var (key, a, b) in ends)
            {
                if (cnt[key] != 1) continue;
                float ya = StageLatticeY(a.x, a.y), yb = StageLatticeY(b.x, b.y), need = 0f; int m = Mathf.Max(2, Mathf.CeilToInt((b - a).magnitude / 0.4f));
                for (int s = 1; s < m; s++) { var q = Vector2.Lerp(a, b, s / (float)m); need = Mathf.Max(need, Mathf.Lerp(ya, yb, s / (float)m) - StageLatticeY(q.x, q.y)); }
                if (need < 0.01f) continue;
                foreach (long e in new[] { key.Item1, key.Item2 }) { low.TryGetValue(e, out float was); low[e] = Mathf.Max(was, need); }
            }
            return low;
        }

        /// <summary>A corner of the laid land as it is built: its outer rim goes down under (or up to) the stage's own ground, the two
        /// cross, no edge stands open.</summary>
        static Vector3 WideCorner(WidePart p, int i, Dictionary<long, float> rimLow)
        {
            var q = new Vector3(p.v[3 * i], p.v[3 * i + 1], p.v[3 * i + 2]);
            if ((p.m == "verge" || p.m == "floor") && p.w[i] > 0f)
                q.y = Mathf.Lerp(q.y, StageLatticeY(q.x, q.z) - 0.07f - (rimLow.TryGetValue(RimKey(q.x, q.z), out float low) ? low : 0f), p.w[i]);
            return q;
        }

        /// <summary>Soil lies to 45 degrees or so; what stands steeper is rock.</summary>
        static bool WideSteep(Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 nn = Vector3.Cross(b - a, c - a);
            return nn.sqrMagnitude > 1e-10f && Mathf.Abs(nn.normalized.y) < 0.66f;
        }

        /// <summary>Steep faces that stand alone, under 15 m2 together: a rough spot in the grass, no outcrop (owner's road: "rock patch"
        /// at 7,760 m of Blowing Rock, 17 such beside the Gillespie Gap climb). They stay soil. Counted over all pieces.</summary>
        static HashSet<(WidePart, int)> WideLoneRock(Dictionary<long, float> rimLow)
        {
            var up = new Dictionary<long, long>(); var tri = new List<(WidePart p, int k, long key, float m2, float deg)>();
            long Top(long x) { while (up[x] != x) { up[x] = up[up[x]]; x = up[x]; } return x; }
            foreach (var p in wide.parts)
            {
                if (p.m != "verge" && p.m != "floor") continue;
                for (int k = 0; k + 2 < p.t.Length; k += 3)
                {
                    Vector3 a = WideCorner(p, p.t[k], rimLow), b = WideCorner(p, p.t[k + 1], rimLow), c = WideCorner(p, p.t[k + 2], rimLow);
                    if (!WideSteep(a, b, c)) continue;
                    long ka = RimKey(a.x, a.z), kb = RimKey(b.x, b.z), kc = RimKey(c.x, c.z);
                    foreach (long q in new[] { ka, kb, kc }) if (!up.ContainsKey(q)) up[q] = q;
                    up[Top(kb)] = Top(ka); up[Top(kc)] = Top(ka);
                    Vector3 cr = Vector3.Cross(b - a, c - a); tri.Add((p, k, ka, cr.magnitude * 0.5f, Mathf.Acos(Mathf.Clamp01(Mathf.Abs(cr.normalized.y))) * Mathf.Rad2Deg));
                }
            }
            var sum = new Dictionary<long, float>(); foreach (var t in tri) { long r = Top(t.key); sum.TryGetValue(r, out float s); sum[r] = s + t.m2; }
            // up the mountain the survey's banks lie at 49 to 56 degrees for long stretches and the photo shows earth and leaves on them; what
            // no earth holds (57 degrees over the whole face, 62 somewhere in it, and no small one) is the cut in the rock
            var mean = new Dictionary<long, float>(); var most = new Dictionary<long, float>();
            foreach (var t in tri) { long r = Top(t.key); mean.TryGetValue(r, out float s); mean[r] = s + t.m2 * t.deg; most.TryGetValue(r, out float d); most[r] = Mathf.Max(d, t.deg); }
            bool Earth(long r) => sum[r] < 15f || (wide.wild != 0 && (sum[r] < 250f || mean[r] / Mathf.Max(sum[r], 0.01f) < 57f || most[r] < 62f));
            var lone = new HashSet<(WidePart, int)>(); foreach (var t in tri) if (Earth(Top(t.key))) lone.Add((t.p, t.k));
            return lone;
        }

        /// <summary>After the verge strips: the piece itself.</summary>
        static void BuildWideRoad(List<Vector3> pts, Transform parent)
        {
            if (wide == null) return;
            var root = new GameObject("WideRoad"); root.transform.SetParent(parent, false);
            bool fresh = pts.Count > 0 && StageFresh(pts);
            string road = LurePaleRoad(EnsureTrackRoadTex(RoadWidth, false, fresh ? CityMeshes.Surface.AsphaltNew : CityMeshes.Surface.AsphaltOld, true));
            var asphalt = MakeMat(MeshPrefix + "SideAsphalt", SidePlainTex(road, out sideYellowU, out sideWhiteU), affine: 0f, wet: WetAsphalt);
            var paint = MakeMat(MeshPrefix + "SidePaint", road, affine: 0f, wet: WetAsphalt);
            string bare = Root + "/Art/Buildings/Textures/ConcreteBare.png";
            var curb = MakeMat("WideCurb", bare, affine: 0f, tint: new Color(0.86f, 0.84f, 0.79f), wet: WetAsphalt);
            var gutter = MakeMat("WideGutter", bare, affine: 0f, tint: new Color(0.74f, 0.72f, 0.67f), wet: WetAsphalt);
            var walk = MakeMat("WideWalk", bare, affine: 0f, tint: new Color(0.80f, 0.79f, 0.75f), wet: WetAsphalt);
            var grass = MakeMat(MeshPrefix + "RoadEdge", theme.ground, affine: 0f, tint: theme.groundTint ?? Color.white);
            NMGroundRetexture(grass, verge: true);
            GroundUvOrigin(pts, out float uox, out float uoz); float tile = Mathf.Max(theme.groundTile, 0.01f);
            // the photo shows mown grass on the medians, the islands and the strip beside the curb: the towns' lawn, not the forest's floor
            var lawn = LwOn && wide.wild == 0 ? LwGrass("WideLawn", tile, false) : grass;
            // lay-bys and aprons of gravel as the stage's own gravel roads, the runaway truck's bed in pale sand
            // (on the photo the lay-bys are a third brighter than the pavement: the stage's gravel, paler; the sand has a ridge across every 1.77 m: two to a tile)
            var gravel = wide.wild != 0 ? MakeMat("WideGravel", WideLooseDir + "WideGravel.png", affine: 0f) : MakeMat(MeshPrefix + "SideGravel", StageGravelTexPath, affine: 0f);
            var sand = MakeMat("WideSand", WideLooseDir + "WideSand.png", affine: 0f);
            var byK = new SortedDictionary<int, List<WidePart>>();
            foreach (var p in wide.parts) { if (!byK.TryGetValue(p.k, out var l)) byK[p.k] = l = new List<WidePart>(); l.Add(p); }
            int tris = 0, tucked = 0; float worstTuck = 0f; wideLater.Clear();
            var rimLow = WideRimLow(); var lone = WideLoneRock(rimLow);
            float asphLo = float.MaxValue, asphHi = float.MinValue;
            foreach (var p in wide.parts) if (p.m == "asphalt") for (int i = 1; i < p.u.Length; i += 2) { asphLo = Mathf.Min(asphLo, p.u[i]); asphHi = Mathf.Max(asphHi, p.u[i]); }
            float asphMid = asphHi > asphLo ? (asphLo + asphHi) * 0.5f : 0f;
            foreach (var kv in byK)
            {
                var hard = new List<(SideBuf, Material)>(); var kerbs = new List<(SideBuf, Material)>(); var soft = new List<(SideBuf, Material)>(); var bed = new List<(SideBuf, Material)>(); var hardCol = new SideBuf();
                foreach (var p in kv.Value)
                {
                    var b = new SideBuf(); int n = p.v.Length / 3; bool land = p.m == "verge" || p.m == "median" || p.m == "floor";
                    float su = p.m == "asphalt" ? SidePlainW : p.m == "sand" ? 3.54f : 2.4f, sv = p.m == "asphalt" ? TrackRoadVTile : p.m == "sand" ? 3.54f : 2.4f;
                    float paintU = p.m == "yellow" ? sideYellowU : sideWhiteU;
                    // whole tiles off, as UvNearZero: every curb, walk and bed its own; pavement and paint all the same, their wear runs on from piece to piece
                    bool line = p.m == "white" || p.m == "yellow"; float v0 = 0f, vt = line ? TrackRoadVTile : sv;
                    if (!land && n > 0)
                    {
                        if (line || p.m == "asphalt") v0 = asphMid; else { float lo = float.MaxValue, hi = float.MinValue; for (int i = 0; i < n; i++) { lo = Mathf.Min(lo, p.u[2 * i + 1]); hi = Mathf.Max(hi, p.u[2 * i + 1]); } v0 = (lo + hi) * 0.5f; }
                        v0 = Mathf.Round(v0 / vt / 4f) * 4f;
                    }
                    for (int i = 0; i < n; i++)
                    {
                        var q = WideCorner(p, i, rimLow);
                        if (land && p.m != "median" && p.w[i] > 0f) { worstTuck = Mathf.Max(worstTuck, Mathf.Abs(q.y - p.v[3 * i + 1])); tucked++; }
                        if (land) b.Add(q, (q.x - uox) / tile, (q.z - uoz) / tile);
                        else if (p.m == "white" || p.m == "yellow") b.Add(q, paintU + (p.u[2 * i] - 0.5f) * 0.004f, p.u[2 * i + 1] / TrackRoadVTile - v0);
                        else b.Add(q, p.u[2 * i] / su, p.u[2 * i + 1] / sv - v0);
                    }
                    b.t.AddRange(p.t); tris += p.t.Length / 3;
                    if (land)
                    {
                        // what stands steep is rock (WideSteep, but for lone faces), and past the mown strip the hillside's own floor
                        // goes on (both materials are made after this: WideLandLater)
                        var soil = new List<int>(p.t.Length); var steep = new List<int>();
                        for (int k = 0; k + 2 < p.t.Length; k += 3)
                        {
                            (p.m != "median" && WideSteep(b.v[p.t[k]], b.v[p.t[k + 1]], b.v[p.t[k + 2]]) && !lone.Contains((p, k)) ? steep : soil).AddRange(new[] { p.t[k], p.t[k + 1], p.t[k + 2] });
                        }
                        b.t.Clear();
                        if (steep.Count > 0) wideLater.Add((kv.Key, true, Pick(b, steep)));
                        b = Pick(b, soil);
                        if (p.m == "floor") wideLater.Add((kv.Key, false, b)); else if (b.t.Count > 0) Gather(soft, b, lawn);
                        continue;
                    }
                    if (p.m == "gravel" || p.m == "sand") { Gather(bed, b, p.m == "sand" ? sand : gravel); continue; }
                    if (p.m == "ramp") { Join(hardCol, b); tris -= p.t.Length / 3; continue; }
                    Gather(p.m == "curb" || p.m == "curbface" ? kerbs : hard, b, p.m == "asphalt" ? asphalt : p.m == "gutter" ? gutter : p.m == "curb" || p.m == "curbface" ? curb : p.m == "white" || p.m == "yellow" ? paint : walk);
                    if (p.m == "asphalt" || p.m == "gutter" || p.m == "walk" || p.m == "concrete") Join(hardCol, b);
                }
                string id = "SideRoad_W" + kv.Key;   // (the light bake and the plants know a side road by its name)
                if (hard.Count > 0)
                {
                    var go = SideGO(root.transform, id, RoadLayer, hard.ToArray());
                    go.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;   // pavement, walks and paint lie flat: nothing to throw one
                    go.AddComponent<MeshCollider>().sharedMesh = SideMesh(id + "Coll", hardCol);
                }
                if (bed.Count > 0)
                {
                    var go = SideGO(root.transform, id + "_Bed", 0, bed.ToArray());   // loose ground: no road layer, as the stage's gravel roads
                    go.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    var mc = go.AddComponent<MeshCollider>(); mc.sharedMesh = go.GetComponent<MeshFilter>().sharedMesh; mc.sharedMaterial = SlidePhys();
                }
                if (kerbs.Count > 0) SideGO(root.transform, id + "_Kerbs", RoadLayer, kerbs.ToArray());   // these throw theirs, and so do the medians and banks below; "Kerb" in both names: a curb or a lawn 14 cm over the gutter is no roof (SunShadows.Kerbstone), it left dark wedges at the curb's foot
                if (soft.Count > 0)
                {
                    var go = SideGO(root.transform, id + "_KerbLand", 0, soft.ToArray());
                    var mc = go.AddComponent<MeshCollider>(); mc.sharedMesh = go.GetComponent<MeshFilter>().sharedMesh; mc.sharedMaterial = SlidePhys();
                }
            }
            BuildWideFences(root.transform); BuildWideSignals(root.transform, pts); BuildWideOvers(root.transform, asphalt, paint);
            Log($"Wide road built: {byK.Count} pieces, {tris} triangles, {tucked} rim points of its land tucked into the ground (the largest move {worstTuck:0.00} m).");
        }

        /// <summary>One submesh a material: every one is a draw in each pass.</summary>
        static void Gather(List<(SideBuf b, Material m)> to, SideBuf b, Material m)
        {
            int k = to.FindIndex(x => x.m == m);
            if (k < 0) to.Add((b, m)); else Join(to[k].b, b);
        }
        static void Join(SideBuf a, SideBuf b) { int o = a.v.Count; a.v.AddRange(b.v); a.uv.AddRange(b.uv); foreach (int i in b.t) a.t.Add(i + o); }

        static void WideBox(SideBuf b, Vector3 c, Vector3 x, Vector3 y, Vector3 z, float tileM)
        {
            // a box round c with half axes x, y, z: every face its own four corners
            void F(Vector3 n, Vector3 a, Vector3 u)
            {
                float w = a.magnitude * 2f / tileM, h = u.magnitude * 2f / tileM;
                int i = b.Add(c + n - a - u, 0f, 0f); b.Add(c + n + a - u, w, 0f); b.Add(c + n - a + u, 0f, h); b.Add(c + n + a + u, w, h);
                bool flip = Vector3.Dot(Vector3.Cross(u, a), n) < 0f;
                if (flip) b.t.AddRange(new[] { i, i + 1, i + 2, i + 1, i + 3, i + 2 }); else b.t.AddRange(new[] { i, i + 2, i + 1, i + 1, i + 2, i + 3 });
            }
            F(x, z, y); F(-x, z, y); F(z, x, y); F(-z, x, y); F(y, x, z); F(-y, x, z);
        }

        /// <summary>The rail along the drop and the railings of the walks, where the photo has them.</summary>
        static void BuildWideFences(Transform root)
        {
            if (wide.fences == null || wide.fences.Length == 0) return;
            var railMat = MakeMat(MeshPrefix + "WideRail", GuardrailTexPath, tint: new Color(1.1f, 1.08f, 1.05f), affine: 0f, twoSided: true);
            var postMat = MakeMat("RailPost", GuardrailPostTexPath, affine: 0f);
            var iron = MakeMat("WideIron", Root + "/Art/Buildings/Textures/ConcreteBare.png", tint: new Color(0.16f, 0.16f, 0.17f), affine: 0f);
            var beam = new SideBuf(); var post = new SideBuf(); var bar = new SideBuf(); var col = new SideBuf(); float m = 0f;
            foreach (var f in wide.fences)
            {
                int n = f.p.Length / 2; bool rail = f.kind == "rail"; float step = rail ? 1.905f : 2.4f; var at = new List<Vector3>();
                float carry = 0f;
                for (int i = 0; i + 1 < n; i++)
                {
                    Vector3 a = new Vector3(f.p[2 * i], 0f, f.p[2 * i + 1]), b = new Vector3(f.p[2 * i + 2], 0f, f.p[2 * i + 3]); float L = (b - a).magnitude, s = carry;
                    for (; s < L; s += step) at.Add(Vector3.Lerp(a, b, s / L));
                    carry = s - L;
                }
                for (int i = 0; i < at.Count; i++) { var p = at[i]; p.y = WideMapY(p.x, p.z); if (rail) { float y = WideLaid().At(p.x, p.z, out _); if (y > p.y - 3f && y < p.y + 3f) p.y = y; } at[i] = p; }      // on a steep bank the 2 m field is up to 3 ft off its own faces
                // a rail is set to a string along the road, not to every hollow in the bank under it
                var foot = new float[at.Count]; for (int i = 0; i < at.Count; i++) foot[i] = at[i].y;
                if (rail) for (int i = 1; i + 1 < at.Count; i++) { float a = foot[i - 1], b = foot[i], c = foot[i + 1]; var p = at[i]; p.y = Mathf.Max(Mathf.Min(a, b), Mathf.Min(Mathf.Max(a, b), c)); at[i] = p; }
                for (int turn = 0; rail && turn < 16; turn++)
                    for (int i = 1, odd = turn & 1; i + 1 < at.Count; i++) if ((i & 1) == odd) { var p = at[i]; p.y = p.y * 0.4f + (at[i - 1].y + at[i + 1].y) * 0.3f; at[i] = p; }
                for (int i = 0; i < at.Count; i++)
                {
                    Vector3 t = at[Mathf.Min(i + 1, at.Count - 1)] - at[Mathf.Max(i - 1, 0)]; t.y = 0f; t.Normalize(); Vector3 r = new Vector3(t.z, 0f, -t.x), p = at[i];
                    if (rail) { float hi = p.y + 0.75f, lo = Mathf.Min(p.y - 0.65f, foot[i] - 0.3f); WideBox(post, new Vector3(p.x, (hi + lo) * 0.5f, p.z), r * 0.08f, Vector3.up * ((hi - lo) * 0.5f), t * 0.075f, 0.6f); }
                    else WideBox(bar, p + Vector3.up * 0.35f, r * 0.03f, Vector3.up * 0.75f, t * 0.03f, 1f);
                    if (i + 1 >= at.Count) continue;
                    Vector3 q = at[i + 1], d = q - p; m += d.magnitude; Vector3 mid = (p + q) * 0.5f, half = d * 0.5f, up = Vector3.up;
                    if (rail)
                    {
                        // the W of the beam, on the road's side of the posts (the road is to the right of the way the line runs on the left side)
                        float[] h = { 0.43f, 0.50f, 0.57f, 0.60f, 0.67f, 0.74f }, o = { 0.16f, 0.23f, 0.16f, 0.16f, 0.23f, 0.16f };
                        int v0 = beam.v.Count;
                        for (int k = 0; k < 6; k++) { beam.Add(p + up * h[k] + r * o[k], i * step / 2f, k / 5f); beam.Add(q + up * h[k] + r * o[k], (i + 1) * step / 2f, k / 5f); }
                        for (int k = 0; k < 5; k++) beam.Quad(v0 + 2 * k, v0 + 2 * k + 1, v0 + 2 * k + 2, v0 + 2 * k + 3);
                        WideBox(col, mid + up * 0.45f, r * 0.12f, up * 0.35f, half, 1f);
                    }
                    else
                    {
                        foreach (float hh in new[] { 0.18f, 0.62f, 1.06f }) WideBox(bar, mid + up * hh, r * 0.02f, up * 0.022f, half, 1f);
                        int pick = Mathf.Max(1, Mathf.RoundToInt(d.magnitude / 0.4f));
                        for (int k = 1; k < pick; k++) WideBox(bar, Vector3.Lerp(p, q, k / (float)pick) + up * 0.62f, r * 0.009f, up * 0.44f, d.normalized * 0.009f, 1f);
                        WideBox(col, mid + up * 0.55f, r * 0.05f, up * 0.55f, half, 1f);
                    }
                }
            }
            var go = SideGO(root, "WideFences", 0, (beam, railMat), (post, postMat), (bar, iron));
            var mc = go.AddComponent<MeshCollider>(); mc.sharedMesh = SideMesh("WideFencesColl", col); mc.sharedMaterial = SlidePhys();
            Log($"Wide road: {m:0} m of rail and railing.");
        }

        /// <summary>The signals: mast arms as in the photo, three lamps a head (lamps, no LEDs). They hang; they are not wired.</summary>
        static void BuildWideSignals(Transform root, List<Vector3> pts)
        {
            if (wide.masts == null || wide.masts.Length == 0) return;
            var steel = MakeMat("WideMast", Root + "/Art/Buildings/Textures/ConcreteBare.png", tint: new Color(0.20f, 0.19f, 0.18f), affine: 0f);
            var box = MakeMat("WideSignalBox", Root + "/Art/Buildings/Textures/ConcreteBare.png", tint: new Color(0.10f, 0.10f, 0.09f), affine: 0f);
            // one lens of a head is lit: green for the way the lap comes in, red for the road it crosses; the others are dark glass
            var onR = WideLamp("WideLampRed", new Color(1f, 0.16f, 0.07f), 1.7f); var onG = WideLamp("WideLampGreen", new Color(0.25f, 0.95f, 0.55f), 1.5f);
            var offR = WideLamp("WideLampRedOff", new Color(0.20f, 0.03f, 0.02f), 0f); var offY = WideLamp("WideLampYellowOff", new Color(0.20f, 0.12f, 0.02f), 0f); var offG = WideLamp("WideLampGreenOff", new Color(0.03f, 0.14f, 0.09f), 0f);
            var st = new SideBuf(); var bx = new SideBuf(); var litR = new SideBuf(); var litG = new SideBuf(); var r_ = new SideBuf(); var y_ = new SideBuf(); var g_ = new SideBuf(); var col = new SideBuf(); int heads = 0;
            foreach (var m in wide.masts)
            {
                Vector3 a = new Vector3(m.foot[0], 0f, m.foot[1]), b = new Vector3(m.end[0], 0f, m.end[1]); a.y = WideMapY(a.x, a.z); float over = WideMapY(b.x, b.z); b.y = a.y;
                Vector3 d = b - a; float L = d.magnitude; d /= L; Vector3 n = new Vector3(d.z, 0f, -d.x); float H = Mathf.Clamp(over + 6.3f - a.y, 5f, 16f);   // the arm hangs 6.3 m over the road under its end, wherever the foot stands
                WideBox(st, a + Vector3.up * (H * 0.5f), d * 0.13f, Vector3.up * (H * 0.5f + 0.1f), n * 0.13f, 1f); WideBox(col, a + Vector3.up * 1.5f, d * 0.13f, Vector3.up * 1.6f, n * 0.13f, 1f);
                if (L > 1.5f) WideBox(st, a + Vector3.up * (H - 0.1f) + d * (L * 0.5f), d * (L * 0.5f), Vector3.up * 0.08f, n * 0.08f, 1f);
                if (m.at == null) continue;
                int near = Mathf.Max(0, wideI0); float best = float.MaxValue; Vector3 mid = (a + b) * 0.5f;
                for (int i = Mathf.Max(0, wideI0); i <= wideI1 && i < pts.Count; i++) { float q = (pts[i].x - mid.x) * (pts[i].x - mid.x) + (pts[i].z - mid.z) * (pts[i].z - mid.z); if (q < best) { best = q; near = i; } }
                int back = Mathf.Max(Mathf.Max(wideI0, 0) + 1, near - 15); Vector3 way = pts[back + 1] - pts[back - 1]; way.y = 0f; way.Normalize(); bool green = Mathf.Abs(Vector3.Dot(n, way)) > 0.6f;
                // a mast stands beyond the junction and faces the drivers coming at it: the side away from the arm's own corner
                foreach (float s in m.at)
                {
                    if (s < 0.5f || s > L + 0.3f) continue; heads++;
                    Vector3 c = a + d * s + Vector3.up * (H - 0.75f);
                    WideBox(bx, c, d * 0.17f, Vector3.up * 0.53f, n * 0.10f, 1f); WideBox(bx, c, d * 0.29f, Vector3.up * 0.66f, n * 0.012f, 1f);
                    for (int side = -1; side <= 1; side += 2)
                        for (int k = 0; k < 3; k++)
                        {
                            var buf = k == 0 ? (green ? r_ : litR) : k == 1 ? y_ : green ? litG : g_; Vector3 o = c + Vector3.up * (0.34f - 0.34f * k) + n * (side * 0.113f); int i0 = buf.Add(o, 0.5f, 0.5f);
                            for (int q = 0; q <= 12; q++) { float w = q * Mathf.PI / 6f; buf.Add(o + (d * Mathf.Cos(w) + Vector3.up * Mathf.Sin(w)) * 0.145f, 0.5f, 0.5f); }
                            for (int q = 0; q < 12; q++) if (side < 0) buf.t.AddRange(new[] { i0, i0 + 1 + q, i0 + 2 + q }); else buf.t.AddRange(new[] { i0, i0 + 2 + q, i0 + 1 + q });
                        }
                }
            }
            var go = SideGO(root, "WideSignals", 0, (st, steel), (bx, box));
            var lamps = SideGO(root, "WideLamps", 0, (litR, onR), (litG, onG), (r_, offR), (y_, offY), (g_, offG)); lamps.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var mc = go.AddComponent<MeshCollider>(); mc.sharedMesh = SideMesh("WideSignalsColl", col); mc.sharedMaterial = SlidePhys();
            Log($"Wide road: {wide.masts.Length} signal masts, {heads} heads.");
        }

        static Material WideLamp(string name, Color c, float glow)
        {
            var m = MakeMat(name, null, affine: 0f, tint: glow > 0f ? c * Mathf.Min(1f, glow + 0.2f) : c);
            if (glow > 0f && m.HasProperty("_EmissionColor")) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", c * glow); }
            return m;
        }

        /// <summary>From BuildStageSideRoads: the stretch's other carriageways on the minimap.</summary>
        static void WideMinimap(List<Vector2> pts, List<int> runs)
        {
            if (wide == null || wide.map == null) return;
            foreach (var l in wide.map) { for (int i = 0; i + 1 < l.p.Length; i += 2) pts.Add(new Vector2(l.p[i], l.p[i + 1])); runs.Add(l.p.Length / 2); }
        }
    }
}
