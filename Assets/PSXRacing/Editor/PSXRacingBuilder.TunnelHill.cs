using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>(mouths-1223) The engine's side of TunnelMouthHill.cs: the hill over a tunnel, and the seat of every boulder.</summary>
    public static partial class PSXRacingBuilder
    {
        /// <summary>BUILD TIME: the hill as one surface tied to the ground that is drawn. PSX_TUNNEL4=0 = round 2b's (BuildHill3).</summary>
        static bool Tunnel4 => System.Environment.GetEnvironmentVariable("PSX_TUNNEL4") != "0";
        /// <summary>BUILD TIME: the boulders' seating pass. PSX_BOULDERSEAT=0 = where they were placed.</summary>
        static bool BoulderSeatOn => System.Environment.GetEnvironmentVariable("PSX_BOULDERSEAT") != "0";

        /// <summary>The meshes a stage's ground is drawn with.</summary>
        static readonly Regex DrawnGroundMesh = new Regex(@"_(StageGroundN_|KerbMesh|RoadEdgeMesh|BankTopMesh|StageBank\d+$|StageBankLip|FillTail|ApexPad|TunnelHill\d|SideRoad)");

        /// <summary>The ground as it is drawn now, where <paramref name="want"/> (by 4 m cells) asks for it.</summary>
        static DrawnGround ReadDrawnGround(Transform any, System.Func<int, int, bool> want)
        {
            var g = new DrawnGround();
            foreach (var mf in any.root.GetComponentsInChildren<MeshFilter>(true))
            {
                var m = mf.sharedMesh; if (m == null || !DrawnGroundMesh.IsMatch(m.name)) continue;
                var mr = mf.GetComponent<MeshRenderer>(); if (mr == null || !mr.enabled) continue;
                if (!m.isReadable) { Log("WARN: drawn ground " + m.name + " cannot be read."); continue; }
                var v = m.vertices; var t = m.triangles; var x = mf.transform.localToWorldMatrix;
                for (int i = 0; i < v.Length; i++) v[i] = x.MultiplyPoint3x4(v[i]);
                for (int k = 0; k + 2 < t.Length; k += 3)
                {
                    Vector3 a = v[t[k]], b = v[t[k + 1]], c = v[t[k + 2]]; bool near = false;
                    int x0 = Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)) / 4f), x1 = Mathf.FloorToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x)) / 4f);
                    int z0 = Mathf.FloorToInt(Mathf.Min(a.z, Mathf.Min(b.z, c.z)) / 4f), z1 = Mathf.FloorToInt(Mathf.Max(a.z, Mathf.Max(b.z, c.z)) / 4f);
                    for (int cx = x0; cx <= x1 && !near; cx++) for (int cz = z0; cz <= z1 && !near; cz++) near = want(cx, cz);
                    if (near) g.Add(a, b, c);
                }
            }
            return g;
        }

        static void BuildHill4(List<Vector3> pts, int from, int stations, Transform parent, int no, float halfW, Material groundMat, Material rockMat, Material boulderMat)
        {
            int n = pts.Count; float total = (stations - 1) * Spacing, roadHalf = RoadWidth * 0.5f, wallX = T3WallX(halfW);
            (Vector3 c, Vector3 r) Frame(float d)
            {
                float fs = Mathf.Clamp(d / Spacing, 0f, stations - 1 - 1e-4f); int s = Mathf.Min((int)fs, stations - 2); float tt = fs - s;
                int i0 = WrapIdx(from + s, n), i1 = WrapIdx(from + s + 1, n);
                Vector3 r = Vector3.Lerp(RightAt(pts, i0), RightAt(pts, i1), tt).normalized, c = Vector3.Lerp(pts[i0], pts[i1], tt);
                if (d < 0f || d > total)
                {
                    // past a mouth: on along the end's own heading, at the road's own height there
                    float beyond = d < 0f ? d : d - total; int k = from + (d < 0f ? 0 : stations - 1) + Mathf.RoundToInt(beyond / Spacing);
                    c += Vector3.Cross(r, Vector3.up).normalized * beyond; c.y = pts[track != null && track.loop ? WrapIdx(k, n) : Mathf.Clamp(k, 0, n - 1)].y;
                }
                return (c, r);
            }
            (Vector3 c, Vector3 r, Vector3 outward) Mouth(bool atA) { var (c, r) = Frame(atA ? 0f : total); Vector3 f = Vector3.Cross(r, Vector3.up).normalized; return (c, r, atA ? -f : f); }
            var mouths = new[] { Mouth(true), Mouth(false) };

            var cells = new HashSet<long>();
            for (float d = -36f; d <= total + 36f; d += 3f) { var c = Frame(d).c; for (int x = -11; x <= 11; x++) for (int z = -11; z <= 11; z++) cells.Add(((long)(Mathf.FloorToInt(c.x / 4f) + x) << 32) ^ (uint)(Mathf.FloorToInt(c.z / 4f) + z)); }
            var h = new TunnelMouthHill
            {
                frame = Frame, land = StageLatticeY, total = total, roadHalf = roadHalf, halfW = halfW, wallX = wallX, stepX = T3StepX(halfW), top = T3Top(halfW), stepTop = T3StepTop(halfW),
                crown = T2CrownY(halfW) + 1.2f, tile = Mathf.Max(theme.groundTile, 0.01f), drawn = ReadDrawnGround(parent, (x, z) => cells.Contains(((long)x << 32) ^ (uint)z)),
            };
            // a guard rail up to the portal: its solid is taller than the rail, so the hill behind it stays low
            Physics.SyncTransforms();
            for (int m = 0; m < 2; m++)
                for (int s = 0; s < 2; s++)
                    foreach (var hit in Physics.RaycastAll(mouths[m].c + mouths[m].r * ((s == 0 ? -1f : 1f) * (roadHalf + 1.6f)) + mouths[m].outward * 3f + Vector3.up * 30f, Vector3.down, 60f, ~0, QueryTriggerInteraction.Ignore))
                        if (hit.collider.name.StartsWith("WallColl")) h.rail[m, s] = true;
            h.Build();

            var verts = new List<Vector3>(h.verts); var norms = new List<Vector3>(h.norms); var uvs = new List<Vector2>(h.uvs); var leaves = new List<int>(h.leaves);
            // a floor a quarter of a metre under the verge at each mouth, so no slit between verge, wall and tube looks through the world
            foreach (var (c, r, outward) in mouths)
                foreach (float sd in new[] { -1f, 1f })
                {
                    int b = verts.Count;
                    foreach (float u in new[] { -0.6f, 1.5f }) foreach (float x in new[] { roadHalf + 0.05f, wallX + 0.6f }) { var q = c + r * (sd * x) + outward * u; q.y = c.y - 0.25f; verts.Add(q); norms.Add(Vector3.up); uvs.Add(new Vector2(q.x, q.z) / h.tile); }
                    bool up = Vector3.Cross(verts[b + 1] - verts[b], verts[b + 3] - verts[b]).y > 0f;
                    leaves.AddRange(up ? new[] { b, b + 1, b + 3, b, b + 3, b + 2 } : new[] { b, b + 3, b + 1, b, b + 2, b + 3 });
                }
            var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(verts); mesh.SetNormals(norms); mesh.SetUVs(0, uvs); mesh.subMeshCount = 2; mesh.SetTriangles(leaves, 0); mesh.SetTriangles(h.rock, 1); mesh.RecalculateBounds();
            SaveMesh(mesh, "TunnelHill" + no);
            var go = new GameObject("TunnelHill" + no); go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh; go.AddComponent<MeshRenderer>().sharedMaterials = new[] { groundMat, rockMat }; go.isStatic = true;
            t2Tris += (leaves.Count + h.rock.Count) / 3; t3HillTris += leaves.Count / 3; t3RockTris += h.rock.Count / 3;
            Log($"Tunnel hill {no} (TUNNEL4): {h.R} x {h.C} points, {leaves.Count / 3} leaf + {h.rock.Count / 3} rock tris, {h.rockParts} rock part(s), {h.steps} points lifted to a sheet's edge, steepest {h.steepest:F0} deg, " +
                $"rails A {h.rail[0, 0]}/{h.rail[0, 1]} B {h.rail[1, 0]}/{h.rail[1, 1]}, drawn ground {h.drawn.Triangles} tris.");

            var seen = new List<(Vector3 a, Vector3 b, Vector3 c, bool rock)>(); h.Seen((a, b, c, rock) => seen.Add((a, b, c, rock)));
            var fill = T3HandOver(seen, true, mouths, wallX);

            // ---- a few mossy stones on the slopes, each a quarter in the ground ----
            for (int k = 0; k + 2 < leaves.Count; k += 3) h.drawn.Add(verts[leaves[k]], verts[leaves[k + 1]], verts[leaves[k + 2]]);
            for (int k = 0; k + 2 < h.rock.Count; k += 3) h.drawn.Add(verts[h.rock[k]], verts[h.rock[k + 1]], verts[h.rock[k + 2]]);
            var rnd = new System.Random(733 + no * 17); float Rnd() => (float)rnd.NextDouble();
            var bv = new List<Vector3>(); var buv = new List<Vector2>(); var bc = new List<Color>(); var bt = new List<int>();
            foreach (var (c, r, outward) in mouths)
                for (int tries = 0, placed = 0; tries < 80 && placed < 5; tries++)
                {
                    bool above = tries % 3 == 0; float size = 0.6f + Rnd() * 0.8f, reach = size * 2f;
                    float x = above ? (Rnd() * 2f - 1f) * wallX : (Rnd() < 0.5f ? -1f : 1f) * (wallX + reach + Rnd() * 7f), u = above ? -1.3f - reach - Rnd() * 7f : -7f + Rnd() * 9f;
                    Vector3 q = c + r * x + outward * u; float y = StageFillYAt(fill, q.x, q.z);
                    if (float.IsNaN(y) || y < c.y + 1.4f || T3KeepOut(q.x, q.z)) continue;
                    if (t3Boulders.Exists(o => new Vector2(o.x - q.x, o.z - q.z).magnitude < o.w + size + 1.5f)) continue;
                    int v0 = bv.Count, t0 = bt.Count; q.y = 0f; T3Boulder(bv, buv, bc, bt, q, size, r, outward, rnd);
                    var own = new List<Vector3>(); for (int i = v0; i < bv.Count; i++) own.Add(bv[i] - q);
                    if (!BoulderSeat.Fit(own, q.x, q.z, (gx, gz) => h.drawn.Top(gx, gz), out float at))
                    {
                        bv.RemoveRange(v0, bv.Count - v0); buv.RemoveRange(v0, buv.Count - v0); bc.RemoveRange(v0, bc.Count - v0); bt.RemoveRange(t0, bt.Count - t0); continue;
                    }
                    for (int i = v0; i < bv.Count; i++) bv[i] += Vector3.up * at;
                    BoulderSeat.Measure(own, new Vector3(q.x, at, q.z), (gx, gz) => h.drawn.Top(gx, gz), out float air, out float sunk);
                    if (air > BoulderSeat.Air) Log($"WARN: tunnel boulder with {air:F2} m of air at ({q.x:0.0}, {q.z:0.0}).");
                    t3Boulders.Add(new Vector4(q.x, y, q.z, size)); placed++; t3Boulder++;
                }
            if (bt.Count > 0) T2Mesh("TunnelBoulders" + no, bv, buv, bc, bt, boulderMat, parent, null);
        }

        // ------------------------------------------------------------------
        //  Every boulder in the ground
        // ------------------------------------------------------------------
        /// <summary>
        /// (mouths-1223, owner: boulders hanging in the air) EVERY STONE beside the road let down on the ground that is DRAWN (the
        /// placing asks the height field, which a cut, a lip or a fill can lie under): its lowest side a quarter of its height in the
        /// ground, no side with air under it. What sits already is not touched. What does not has to show about what it showed before (the
        /// owner: fix the fault, never remove objects): turned, leaned with the slope, bigger, or a step to the side (BoulderSeat.Seat).
        /// Then counted again on its own; the build log's line is
        /// BOULDER CHECK (stage): OK | FAILED.
        /// </summary>
        static void SeatBoulders(Transform root)
        {
            if (!BoulderSeatOn || cliffPlaces.Count == 0 || boulderVars.Count == 0) return;
            var kit = LoadMeshTreeKit(); if (kit == null) return;
            var stoneV = new HashSet<int>(boulderVars); var list = new List<int>(); var cells = new HashSet<long>();
            for (int i = 0; i < cliffPlaces.Count; i++)
            {
                var c = cliffPlaces[i]; if (c.r <= 0f || !stoneV.Contains(c.v)) continue; list.Add(i);
                int s = Mathf.CeilToInt((c.r + 4f) / 4f), cx = Mathf.FloorToInt(c.pos.x / 4f), cz = Mathf.FloorToInt(c.pos.z / 4f);
                for (int x = -s; x <= s; x++) for (int z = -s; z <= s; z++) cells.Add(((long)(cx + x) << 32) ^ (uint)(cz + z));
            }
            if (list.Count == 0) return;
            var ground = ReadDrawnGround(root, (x, z) => cells.Contains(((long)x << 32) ^ (uint)z)); float Top(float x, float z) => ground.Top(x, z);
            var shapes = new Dictionary<int, Vector3[]>();
            Vector3[] Shape(int v)
            {
                if (shapes.TryGetValue(v, out var q)) return q;
                var vr = kit.variants[v];
                using (var data = Mesh.AcquireReadOnlyMeshData(vr.lods[0]))
                {
                    var na = new Unity.Collections.NativeArray<Vector3>(data[0].vertexCount, Unity.Collections.Allocator.Temp); data[0].GetVertices(na); q = na.ToArray(); na.Dispose();
                }
                for (int i = 0; i < q.Length; i++) q[i] = vr.pre.MultiplyPoint3x4(q[i]);
                return shapes[v] = q;
            }
            BoulderSeat.Stand Of(CliffPlace c) => new BoulderSeat.Stand { pos = c.pos, yaw = c.yaw, scale = c.scale, lean = c.lean };
            Vector3[] Stands(CliffPlace c) => BoulderSeat.Points(Shape(c.v), Of(c));
            void Count(out int hang, out int loose, out int none, out float worst)
            {
                hang = loose = none = 0; worst = 0f;
                foreach (int i in list) { var c = cliffPlaces[i]; if (c.r <= 0f) continue; BoulderSeat.Measure(Stands(c), c.pos, Top, out float air, out float sunk); if (air >= BoulderSeat.NoGround) none++; else { worst = Mathf.Max(worst, air); if (air > BoulderSeat.Air) hang++; } if (sunk < BoulderSeat.Least) loose++; }
            }
            Count(out int hang0, out int loose0, out int none0, out float worst0);
            Physics.SyncTransforms(); var how = new int[4]; int left = 0, let = 0, leaned = 0, less = 0, nearer = 0, seen0 = 0, seen1 = 0; const float Seen = 0.1f; float biggest = 1f, nearest = 0f; var high0 = new List<float>(); var high1 = new List<float>(); float half = RoadWidth * 0.5f;
            float coarsest = 0f; foreach (int i in list) coarsest = Mathf.Max(coarsest, cliffPlaces[i].scale);
            // how near a stone comes to the road, by its outline from above: the farthest point in each of 48 directions
            var rim = new Vector3[48];
            float Edge(Vector3[] q, Vector3 at) { float e = 1e6f; System.Array.Clear(rim, 0, 48); foreach (var o in q) { int i = Mathf.Min(47, (int)((Mathf.Atan2(o.z, o.x) / (2f * Mathf.PI) + 0.5f) * 48f)); if (o.x * o.x + o.z * o.z > rim[i].x * rim[i].x + rim[i].z * rim[i].z) rim[i] = o; } foreach (var o in rim) if (StageCorridor(at.x + o.x, at.z + o.z, half + 40f, out RoadFoot f)) e = Mathf.Min(e, f.d); return e; }
            foreach (int i in list)
            {
                var c = cliffPlaces[i]; float r0 = c.r, s0 = c.scale;
                bool Free(float x, float z, float r)
                {
                    // never into a wall, a rail or another stone (how near the road: BoulderSeat, by the stone's own outline)
                    if (StageKeepOut(x, z) || !RockClearOfSolids(new Vector3(x, c.pos.y + c.lift, z), r, rockOk: true)) return false;
                    foreach (int j in list) if (j != i && cliffPlaces[j].r > 0f) { var o = cliffPlaces[j]; float dx = o.pos.x - x, dz = o.pos.z - z; if (dx * dx + dz * dz < (o.r + r) * (o.r + r) * 0.6f) return false; }
                    return true;
                }
                var st = Of(c); int k = BoulderSeat.Seat(Shape(c.v), ref st, Top, Free, (x, z) => StageCorridor(x, z, half + 40f, out RoadFoot f) ? f.d : float.MaxValue, coarsest, out var was, out var now);
                if (was.high >= Seen) seen0++;
                high0.Add(was.high);
                if (k < 0) { if (c.solid != null) Object.DestroyImmediate(c.solid); c.solid = null; c.r = -1f; cliffPlaces[i] = c; left++; continue; }
                if (now.high >= Seen) seen1++;
                high1.Add(now.high);
                if (k == 0 && st.pos == c.pos) { how[0]++; continue; }      // as it was
                if (k == 0) let++; else how[k]++;
                if (st.lean != c.lean) leaned++;
                float gone = Edge(Stands(c), c.pos) - Edge(BoulderSeat.Points(Shape(c.v), st), st.pos); if (gone > 0.05f) { nearer++; nearest = Mathf.Max(nearest, gone); }
                float big = st.scale / s0; biggest = Mathf.Max(biggest, big); if (now.high < 0.7f * was.high) less++;
                c.pos = st.pos; c.yaw = st.yaw; c.scale = st.scale; c.lean = st.lean; c.r = r0 * big; c.lift *= big;
                if (c.solid != null) { var t = c.solid.transform; t.localPosition = c.pos; t.localRotation = Quaternion.Euler(c.lean.x, 0f, c.lean.y) * Quaternion.Euler(0f, c.yaw, 0f); t.localScale = Vector3.one * c.scale; }
                cliffPlaces[i] = c;
            }
            Count(out int hang1, out int loose1, out int none1, out float worst1);
            cliffPlaces.RemoveAll(c => c.r < 0f);
            Physics.SyncTransforms(); rockSynced = false;
            float Sum(List<float> l) { float q = 0f; foreach (float v in l) q += v; return q; }
            bool ok = hang1 == 0 && none1 == 0;
            string line = $"BOULDER CHECK {track.id}: {(ok ? "OK" : "FAILED")} - {list.Count - left} stones, with more than 5 cm of air {hang1} (before {hang0}, widest {worst0:F2} m, now {worst1:F2} m), over the edge of the drawn ground {none1} (before {none0}), " +
                          $"less than a quarter sunk {loose1} (before {loose0}); as they were {how[0]}, let down {let}, turned or leaned {how[1]}, bigger {how[2]} (at most x{biggest:F2}), moved {how[3]}, left out {left}; {leaned} lie with the slope. " +
                          $"In sight (0.1 m or more out of the ground): {seen0} before, {seen1} now; height out of the ground, sum {Sum(high0):F0} m before, {Sum(high1):F0} m now; {less} show less than 70 % of what they did; {nearer} came more than 5 cm nearer the road (most {nearest:F2} m).";
            Log(line); if (!ok) Debug.LogError(line);
        }
    }
}
