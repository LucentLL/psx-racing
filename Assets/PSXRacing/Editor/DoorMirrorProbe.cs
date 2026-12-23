using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE DOOR MIRRORS, MEASURED (owner, 2026-10-19: "I should see the
    /// mirrors of cars from cockpit windows", "door mirrors should be
    /// functional like rear-view mirror"). Every shell's mirrors are small
    /// separate pieces of its body mesh - a housing, often an arm, sometimes
    /// the glass as its own quad - just behind the windscreen's base, out at
    /// the sides near the belt line. Per shell:
    ///   the islands of the welded mesh (1 mm) small enough to be a mirror
    ///   (under 45 cm every way), out at the side (|x| over 0.45 m), between
    ///   the cowl's height less 40 cm and the roof, and from a metre behind
    ///   the cowl to 20 cm ahead of it;
    ///   per side the biggest of them, with every other within 8 cm of it
    ///   (the arm, the glass), out at the car's side (its outer edge at 85%
    ///   of the body's half-width or more: a police car's light bar is not a
    ///   mirror);
    ///   the GLASS: the rearward faces (normal z under -0.4) within 50
    ///   degrees of their own mean normal, the biggest patch of them that
    ///   hangs together (<see cref="GlassPatches"/>) - the shell's OWN
    ///   triangles, so the picture lies on a flat glass, an angled one and
    ///   the '69 Charger's domed bullet alike - each vertex stood 5 mm out
    ///   along their normal;
    ///   its frame (centre on the rearmost point, half-vectors across and up
    ///   the plane) maps the picture onto them.
    /// Logged to Screenshots/DoorMirrors/probe.txt in the car's frame (z from
    /// the cowl); with PSX_DOORMIRROR_EMIT=1 written, in the MESH's frame, to
    /// Scripts/DoorMirrors.Table.cs (a build cannot read the meshes).
    /// </summary>
    public static class DoorMirrorProbe
    {
        const float MaxPiece = 0.45f, MinOut = 0.45f, Merge = 0.08f, OutAtSide = 0.85f;
        const float RearNz = -0.4f, GlassCone = 50f, Proud = 0.005f;

        struct Island { public List<int> tris; public Vector3 min, max; public float area; }

        public struct Found
        {
            public Vector3 centre, across, up, normal, min, max;   // mesh frame
            public Vector3[] tris;                                   // mesh frame, stood out
            public Vector3 rigCentre, rigMin, rigMax;                // car frame
            public float w, h;
            public int pieces, faceTris;
        }

        [MenuItem("PSX Racing/Door Mirror Probe")]
        public static void Run()
        {
            var log = new StringBuilder();
            var rows = new StringBuilder();
            var defs = new List<CarModelDef>();
            foreach (var go in Resources.LoadAll<GameObject>("CarModels"))
            {
                var d = go != null ? go.GetComponent<CarModelDef>() : null;
                if (d != null && d.bodyMesh != null) defs.Add(d);
            }
            defs.Sort((a, b) => string.CompareOrdinal(a.key, b.key));
            int two = 0, one = 0, none = 0;
            foreach (var d in defs)
            {
                var found = Measure(d, log);
                if (found.Count == 2) two++; else if (found.Count == 1) one++; else none++;
                if (found.Count == 0) continue;
                rows.Append("            new Entry(\"").Append(d.key).Append('"');
                foreach (var f in found)
                {
                    Floats(rows, new[] { f.centre, f.across, f.up, f.normal, f.min, f.max });
                    Floats(rows, f.tris);
                }
                rows.Append("),\n");
            }
            log.Insert(0, $"[DoorMirror] {defs.Count} shells: {two} with two mirrors, {one} with one, {none} with none\n");
            string root = Path.GetDirectoryName(Application.dataPath);
            string dir = Path.Combine(root, "Screenshots", "DoorMirrors");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "probe.txt"), log.ToString());
            Debug.Log(log.ToString());
            if (System.Environment.GetEnvironmentVariable("PSX_DOORMIRROR_EMIT") == "1")
            {
                string path = Path.Combine(Application.dataPath, "PSXRacing", "Scripts", "DoorMirrors.Table.cs");
                File.WriteAllText(path, Header + rows + Footer);
                Debug.Log("[DoorMirror] table written to " + path);
            }
        }

        static void Floats(StringBuilder sb, Vector3[] vs)
        {
            sb.Append(",\n                new[] { ");
            for (int i = 0; i < vs.Length; i++)
                foreach (float x in new[] { vs[i].x, vs[i].y, vs[i].z })
                    sb.Append(x.ToString("0.0000", CultureInfo.InvariantCulture)).Append("f, ");
            sb.Length -= 2;
            sb.Append(" }");
        }

        const string Header =
"// <auto-generated>\n" +
"// Written by PSX Racing/Door Mirror Probe (PSX_DOORMIRROR_EMIT=1) from the\n" +
"// body meshes. Do not edit by hand: re-run the probe after a shell is\n" +
"// re-baked or added. See DoorMirrors.cs.\n" +
"// </auto-generated>\n" +
"namespace PSXRacing\n" +
"{\n" +
"    public static partial class DoorMirrors\n" +
"    {\n" +
"        // key; per mirror two arrays in the body mesh's frame: the glass's\n" +
"        // frame (centre, half-vector across, half-vector up, normal toward\n" +
"        // the driver, then the min and max corners of every piece of the\n" +
"        // mirror), and the glass's triangles (9 floats each, stood out).\n" +
"        static readonly Entry[] Table =\n" +
"        {\n";
        const string Footer =
"        };\n" +
"    }\n" +
"}\n";

        /// <summary>The shell's mirrors, left (car -x) first.</summary>
        public static List<Found> Measure(CarModelDef d, StringBuilder log)
        {
            var result = new List<Found>();
            var mesh = d.bodyMesh;
            var mv = mesh.vertices;
            var tris = mesh.triangles;
            var rot = Quaternion.Euler(0f, d.bodyYaw, 0f);
            var off = new Vector3(0f, d.bodyYOffset, d.bodyZOffset);
            var inv = Quaternion.Inverse(rot);
            var P = new Vector3[mv.Length];
            for (int i = 0; i < mv.Length; i++) P[i] = rot * mv[i] + off;

            // Weld (1 mm) and join by triangles.
            var weld = new int[P.Length];
            var key = new Dictionary<Vector3Int, int>();
            for (int i = 0; i < P.Length; i++)
            {
                var k = Vector3Int.RoundToInt(P[i] * 1000f);
                if (!key.TryGetValue(k, out int id)) { id = key.Count; key[k] = id; }
                weld[i] = id;
            }
            var parent = new int[key.Count];
            for (int i = 0; i < parent.Length; i++) parent[i] = i;
            int Find(int a) { while (parent[a] != a) { parent[a] = parent[parent[a]]; a = parent[a]; } return a; }
            for (int t = 0; t < tris.Length; t += 3)
            {
                int a = Find(weld[tris[t]]), b = Find(weld[tris[t + 1]]), c = Find(weld[tris[t + 2]]);
                parent[b] = a; parent[Find(c)] = a;
            }
            var islands = new Dictionary<int, Island>();
            for (int t = 0; t < tris.Length; t += 3)
            {
                int r = Find(weld[tris[t]]);
                if (!islands.TryGetValue(r, out var isl))
                    isl = new Island { tris = new List<int>(), min = Vector3.positiveInfinity, max = Vector3.negativeInfinity };
                isl.tris.Add(t);
                for (int k = 0; k < 3; k++) { isl.min = Vector3.Min(isl.min, P[tris[t + k]]); isl.max = Vector3.Max(isl.max, P[tris[t + k]]); }
                isl.area += Vector3.Cross(P[tris[t + 1]] - P[tris[t]], P[tris[t + 2]] - P[tris[t]]).magnitude * 0.5f;
                islands[r] = isl;
            }

            var cand = new List<Island>();
            foreach (var isl in islands.Values)
            {
                Vector3 size = isl.max - isl.min, ctr = (isl.max + isl.min) * 0.5f;
                if (Mathf.Max(size.x, Mathf.Max(size.y, size.z)) > MaxPiece) continue;
                if (Mathf.Abs(ctr.x) < MinOut) continue;
                if (ctr.y < d.cowlY - 0.40f || ctr.y > d.roofY - 0.05f) continue;
                if (ctr.z < d.cowlZ - 1.0f || ctr.z > d.cowlZ + 0.2f) continue;
                cand.Add(isl);
            }

            float halfW = 0f;
            foreach (var p in P) halfW = Mathf.Max(halfW, Mathf.Abs(p.x));
            log.Append($"{d.key,-18} cowl z {d.cowlZ:0.00} y {d.cowlY:0.00} roof {d.roofY:0.00} half-width {halfW:0.00} islands {islands.Count} candidates {cand.Count}\n");
            foreach (float side in new[] { -1f, 1f })
            {
                Island main = default; bool have = false;
                foreach (var isl in cand)
                    if (Mathf.Sign((isl.min.x + isl.max.x) * 0.5f) == side && (!have || isl.area > main.area)) { main = isl; have = true; }
                bool merged = false;
                if (!have && MergedRule && Merged(d, P, tris, weld, side, halfW, out main))
                {
                    have = merged = true;
                    log.Append($"   {(side < 0 ? "L" : "R")}: no separate housing - the glass found in the body ({main.tris.Count} rearward tris)\n");
                }
                if (!have) { log.Append($"   {(side < 0 ? "L" : "R")}: none\n"); continue; }
                var parts = new List<Island> { main };
                foreach (var isl in cand)
                {
                    if (merged) break;
                    if (ReferenceEquals(isl.tris, main.tris) || Mathf.Sign((isl.min.x + isl.max.x) * 0.5f) != side) continue;
                    Vector3 gap = Vector3.Max(Vector3.Max(main.min - isl.max, isl.min - main.max), Vector3.zero);
                    if (gap.x <= Merge && gap.y <= Merge && gap.z <= Merge) parts.Add(isl);
                }
                Vector3 amin = Vector3.positiveInfinity, amax = Vector3.negativeInfinity;
                foreach (var isl in parts) { amin = Vector3.Min(amin, isl.min); amax = Vector3.Max(amax, isl.max); }
                float outer = Mathf.Max(Mathf.Abs(amin.x), Mathf.Abs(amax.x));
                if (outer < OutAtSide * halfW) { log.Append($"   {(side < 0 ? "L" : "R")}: not out at the side ({outer:0.00} of {halfW:0.00})\n"); continue; }
                var rear = new List<int>();
                foreach (var isl in parts)
                {
                    foreach (int t in isl.tris)
                    {
                        var n = Vector3.Cross(P[tris[t + 1]] - P[tris[t]], P[tris[t + 2]] - P[tris[t]]);
                        if (n.sqrMagnitude < 1e-12f) continue;
                        if (n.normalized.z < RearNz) rear.Add(t);
                    }
                }
                if (rear.Count == 0) { log.Append($"   {(side < 0 ? "L" : "R")}: no rearward face ({parts.Count} pieces)\n"); continue; }

                Vector3 N = Normal(rear, P, tris, out _);
                float cone = Mathf.Cos(GlassCone * Mathf.Deg2Rad);
                var near = new List<int>();
                foreach (int t in rear)
                {
                    var n = Vector3.Cross(P[tris[t + 1]] - P[tris[t]], P[tris[t + 2]] - P[tris[t]]).normalized;
                    if (Vector3.Dot(n, N) >= cone) near.Add(t);
                }
                var face = GlassPatches(near, weld, P, tris, N);
                if (GlassPartRule) face = FlatPiece(GlassPart(face, P, tris, log, side), weld, P, tris, log, side);
                N = Normal(face, P, tris, out Vector3 C);
                Vector3 A = Vector3.Cross(Vector3.up, N);
                if (A.sqrMagnitude < 1e-6f) { log.Append($"   {(side < 0 ? "L" : "R")}: glass faces up/down\n"); continue; }
                A.Normalize();
                Vector3 B = Vector3.Cross(N, A).normalized;
                if (B.y < 0f) B = -B;
                float a0 = float.MaxValue, a1 = float.MinValue, b0 = float.MaxValue, b1 = float.MinValue, n1 = float.MinValue;
                foreach (int t in face)
                    for (int k = 0; k < 3; k++)
                    {
                        Vector3 r = P[tris[t + k]] - C;
                        float a = Vector3.Dot(r, A), b = Vector3.Dot(r, B);
                        a0 = Mathf.Min(a0, a); a1 = Mathf.Max(a1, a); b0 = Mathf.Min(b0, b); b1 = Mathf.Max(b1, b);
                        n1 = Mathf.Max(n1, Vector3.Dot(r, N));
                    }
                float ha = (a1 - a0) * 0.5f, hb = (b1 - b0) * 0.5f;
                if (ha < 0.025f || hb < 0.015f) { log.Append($"   {(side < 0 ? "L" : "R")}: glass too small {ha * 200f:0.0}x{hb * 200f:0.0} cm\n"); continue; }
                // The frame's centre on the rearmost point's plane; the
                // picture maps across and up it, whatever the glass's depth.
                Vector3 mid = C + A * ((a0 + a1) * 0.5f) + B * ((b0 + b1) * 0.5f);
                float proud = Proud + PaneBefore(near, face, P, tris, N, A, B, mid, ha, hb, n1);
                if (proud > Proud) log.Append($"   {(side < 0 ? "L" : "R")}: a second pane {(proud - Proud) * 1000f:0.0} mm before the glass - the picture stands off that one\n");
                Vector3 F = mid + N * (n1 + proud);
                var glass = new Vector3[face.Count * 3];
                for (int i = 0; i < face.Count; i++)
                    for (int k = 0; k < 3; k++)
                        glass[i * 3 + k] = inv * (P[tris[face[i] + k]] + N * proud - off);

                var f = new Found
                {
                    rigCentre = F, rigMin = amin, rigMax = amax, w = ha * 2f, h = hb * 2f,
                    pieces = parts.Count, faceTris = face.Count,
                    centre = inv * (F - off), across = inv * (A * ha), up = inv * (B * hb), normal = inv * N,
                    tris = glass,
                };
                Vector3 m0 = inv * (amin - off), m1 = inv * (amax - off);
                f.min = Vector3.Min(m0, m1); f.max = Vector3.Max(m0, m1);
                result.Add(f);
                log.Append($"   {(side < 0 ? "L" : "R")}: glass dz {F.z - d.cowlZ:+0.00;-0.00} x {F.x:+0.000;-0.000} y {F.y:0.000} " +
                           $"{f.w * 100f:0.0}x{f.h * 100f:0.0} cm n ({N.x:+0.00;-0.00},{N.y:+0.00;-0.00},{N.z:+0.00;-0.00}) " +
                           $"pieces {parts.Count} faceTris {face.Count} box x {amin.x:+0.00;-0.00}..{amax.x:+0.00;-0.00} " +
                           $"y {amin.y:0.00}..{amax.y:0.00} dz {amin.z - d.cowlZ:+0.00;-0.00}..{amax.z - d.cowlZ:+0.00;-0.00}\n");
            }
            // TWO MIRRORS, ONE GLASS (2026-11-11 round 2: the 180SX's left glass
            // measured 9.5 cm against its right's 17.8). A car's mirrors are
            // each other's mirror image: the bigger glass, reflected across,
            // serves both, when it sits inside the other housing's box (+1 cm).
            if (result.Count == 2 && Mathf.Abs(result[0].w - result[1].w) > 0.01f)
            {
                int big = result[0].w * result[0].h >= result[1].w * result[1].h ? 0 : 1, small = 1 - big;
                var b = result[big]; var s = result[small];
                Vector3 X(Vector3 v) => new Vector3(-v.x, v.y, v.z);
                var mt = new Vector3[b.tris.Length];
                for (int i = 0; i < mt.Length; i += 3) { mt[i] = X(b.tris[i]); mt[i + 1] = X(b.tris[i + 2]); mt[i + 2] = X(b.tris[i + 1]); }
                Vector3 gmin = Vector3.positiveInfinity, gmax = Vector3.negativeInfinity;
                foreach (var v in mt) { gmin = Vector3.Min(gmin, v); gmax = Vector3.Max(gmax, v); }
                bool fits = gmin.x >= s.min.x - 0.01f && gmin.y >= s.min.y - 0.01f && gmin.z >= s.min.z - 0.01f &&
                            gmax.x <= s.max.x + 0.01f && gmax.y <= s.max.y + 0.01f && gmax.z <= s.max.z + 0.01f;
                if (fits)
                {
                    s.tris = mt; s.centre = X(b.centre);
                    s.across = X(b.across); s.up = X(b.up); s.normal = X(b.normal); s.w = b.w; s.h = b.h; s.faceTris = b.faceTris;
                    result[small] = s;
                    log.Append($"   {(small == 0 ? "L" : "R")}: the other side's glass reflected across (it was the smaller)\n");
                }
                else log.Append($"   the two glasses differ ({result[0].w * 100f:0.0} / {result[1].w * 100f:0.0} cm) and the bigger does not fit the other housing\n");
            }
            return result;
        }

        /// <summary>(cars2-1222) A SECOND PANE BEFORE THE GLASS, metres. The '97 lux coupe's mirrors carry two parallel
        /// faces 5 mm apart: the picture, stood 5 mm off the inner one, lay in the outer one and was hidden by it (blank
        /// grey glass from the seat). A pane counts when it is parallel to the glass, inside its oval, at most 2 cm
        /// before it and covers at least half of it; else 0, so every other shell's row stays as it was.</summary>
        static float PaneBefore(List<int> near, List<int> face, Vector3[] P, int[] tris, Vector3 N, Vector3 A, Vector3 B, Vector3 mid, float ha, float hb, float n1)
        {
            var own = new HashSet<int>(face);
            float glass = 0f, pane = 0f, far = 0f;
            foreach (int t in face) glass += Vector3.Cross(P[tris[t + 1]] - P[tris[t]], P[tris[t + 2]] - P[tris[t]]).magnitude * 0.5f;
            foreach (int t in near)
            {
                if (own.Contains(t)) continue;
                Vector3 p = P[tris[t]], x = Vector3.Cross(P[tris[t + 1]] - p, P[tris[t + 2]] - p);
                if (Vector3.Dot(x.normalized, N) < 0.98f) continue;
                Vector3 r = (p + P[tris[t + 1]] + P[tris[t + 2]]) / 3f - mid;
                float ea = Vector3.Dot(r, A) / ha, eb = Vector3.Dot(r, B) / hb;
                if (ea * ea + eb * eb > 0.95f) continue;   // the glass's oval: its box's corners hold the housing's lip
                float before = Vector3.Dot(r, N) - n1;
                if (before < 0.0005f || before > 0.02f) continue;
                pane += x.magnitude * 0.5f; far = Mathf.Max(far, before);
            }
            return pane >= glass * 0.5f ? far : 0f;
        }

        /// <summary>The glass among the mirror's rearward faces: they join
        /// into patches (sharing a welded corner); the biggest patch is the
        /// glass, with any other of 20 cm2 or more standing level with it or
        /// proud of it (a separate glass quad on its housing's back). A
        /// stalk's tapered faces 12 cm further forward (the Civic's) and a
        /// mount's square centimetre further back (the Charger's) are not.</summary>
        static List<int> GlassPatches(List<int> near, int[] weld, Vector3[] P, int[] tris, Vector3 N)
        {
            var comp = new int[near.Count];
            for (int i = 0; i < comp.Length; i++) comp[i] = -1;
            int nc = 0;
            for (int s = 0; s < near.Count; s++)
            {
                if (comp[s] >= 0) continue;
                comp[s] = nc;
                var open = new Stack<int>();
                open.Push(s);
                while (open.Count > 0)
                {
                    int i = open.Pop(), ti = near[i];
                    for (int j = 0; j < near.Count; j++)
                    {
                        if (comp[j] >= 0) continue;
                        int tj = near[j];
                        bool shares = false;
                        for (int a = 0; a < 3 && !shares; a++)
                            for (int b = 0; b < 3; b++)
                                if (weld[tris[ti + a]] == weld[tris[tj + b]]) { shares = true; break; }
                        if (shares) { comp[j] = nc; open.Push(j); }
                    }
                }
                nc++;
            }
            var area = new float[nc];
            var rearmost = new float[nc];
            for (int c = 0; c < nc; c++) rearmost[c] = float.MinValue;
            for (int i = 0; i < near.Count; i++)
            {
                int t = near[i];
                area[comp[i]] += Vector3.Cross(P[tris[t + 1]] - P[tris[t]], P[tris[t + 2]] - P[tris[t]]).magnitude * 0.5f;
                for (int k = 0; k < 3; k++) rearmost[comp[i]] = Mathf.Max(rearmost[comp[i]], Vector3.Dot(P[tris[t + k]], N));
            }
            int prim = 0;
            for (int c = 1; c < nc; c++) if (area[c] > area[prim]) prim = c;
            var face = new List<int>();
            for (int i = 0; i < near.Count; i++)
            {
                int c = comp[i];
                if (c == prim || (area[c] >= 0.002f && rearmost[c] >= rearmost[prim] - 0.01f)) face.Add(near[i]);
            }
            return face;
        }

        /// <summary>PSX_DOORMIRROR_MERGED=0: a shell whose mirrors are part of
        /// the body keeps them dead (no live glass), as before 2026-11-11 round 2.</summary>
        public static bool MergedRule => System.Environment.GetEnvironmentVariable("PSX_DOORMIRROR_MERGED") != "0";

        /// <summary>
        /// A MIRROR MERGED INTO THE BODY (2026-11-11 round 2: eight shells had a
        /// housing on screen and no live glass - camry_2001, classic_roadster,
        /// coupe_99, flatsix_turbo_96, the three fullsize cars, gt_hardtop_73).
        /// No island is small enough to be a mirror, so: the body's own
        /// rearward faces (normal z under -0.4) in the mirror's place - out at
        /// 80% of the half-width or more, from 15 cm under the cowl to 30 cm
        /// over it, from 90 cm behind it to 10 cm ahead - joined by welded
        /// corners; the biggest patch of mirror size (5 x 3 to 35 cm) is the
        /// housing's back, and the glass is found in it as on any other.
        /// </summary>
        static bool Merged(CarModelDef d, Vector3[] P, int[] tris, int[] weld, float side, float halfW, out Island main)
        {
            main = default;
            var sel = new List<int>();
            for (int t = 0; t < tris.Length; t += 3)
            {
                Vector3 a = P[tris[t]], b = P[tris[t + 1]], c = P[tris[t + 2]];
                var n = Vector3.Cross(b - a, c - a);
                if (n.sqrMagnitude < 1e-12f || n.normalized.z >= RearNz) continue;
                var m = (a + b + c) / 3f;
                if (Mathf.Sign(m.x) != side || Mathf.Abs(m.x) < 0.8f * halfW) continue;
                if (m.y < d.cowlY - 0.15f || m.y > d.cowlY + 0.30f) continue;
                if (m.z < d.cowlZ - 0.9f || m.z > d.cowlZ + 0.1f) continue;
                sel.Add(t);
            }
            if (sel.Count == 0) return false;
            var comp = new int[sel.Count];
            for (int i = 0; i < comp.Length; i++) comp[i] = -1;
            int nc = 0;
            for (int s0 = 0; s0 < sel.Count; s0++)
            {
                if (comp[s0] >= 0) continue;
                comp[s0] = nc;
                var open = new Stack<int>(); open.Push(s0);
                while (open.Count > 0)
                {
                    int i = open.Pop(), ti = sel[i];
                    for (int j = 0; j < sel.Count; j++)
                    {
                        if (comp[j] >= 0) continue;
                        int tj = sel[j]; bool shares = false;
                        for (int a = 0; a < 3 && !shares; a++) for (int b = 0; b < 3; b++) if (weld[tris[ti + a]] == weld[tris[tj + b]]) { shares = true; break; }
                        if (shares) { comp[j] = nc; open.Push(j); }
                    }
                }
                nc++;
            }
            float bestA = 0f;
            for (int c = 0; c < nc; c++)
            {
                var isl = new Island { tris = new List<int>(), min = Vector3.positiveInfinity, max = Vector3.negativeInfinity };
                for (int i = 0; i < sel.Count; i++)
                {
                    if (comp[i] != c) continue;
                    int t = sel[i];
                    isl.tris.Add(t);
                    for (int k = 0; k < 3; k++) { isl.min = Vector3.Min(isl.min, P[tris[t + k]]); isl.max = Vector3.Max(isl.max, P[tris[t + k]]); }
                    isl.area += Vector3.Cross(P[tris[t + 1]] - P[tris[t]], P[tris[t + 2]] - P[tris[t]]).magnitude * 0.5f;
                }
                var sz = isl.max - isl.min;
                float w = Mathf.Max(sz.x, sz.z), h = sz.y;
                if (w < 0.05f || h < 0.03f || w > 0.35f || h > 0.35f) continue;
                if (isl.area > bestA) { bestA = isl.area; main = isl; }
            }
            return bestA > 0f;
        }

        /// <summary>PSX_DOORMIRROR_GLASSPART=0: the glass as it was measured
        /// before 2026-11-11 (the whole welded rearward patch).</summary>
        public static bool GlassPartRule => System.Environment.GetEnvironmentVariable("PSX_DOORMIRROR_GLASSPART") != "0";

        /// <summary>
        /// THE MODEL'S OWN GLASS PART (2026-11-11, owner: "mirrors don't match
        /// the updated mirrors of the new car models"). The welded patch takes
        /// in everything rearward that touches the glass: on the HD shells
        /// (each mirror a housing, a black bezel ring, the glass and a backing
        /// copy, all flush at the rim) it grew to the bezel's outer edge and
        /// over the housing's back - the FD's 13.8 x 7.2 cm glass measured
        /// 18.0 x 9.4, the Viper's 18 x 12 measured 27 x 18 - and the live
        /// picture painted over the bezel and housing as one big generic oval.
        /// The modeller's glass is its own piece: it shares no vertex with
        /// the bezel (its own UVs). So, within the patch, the pieces joined by
        /// the mesh's own shared vertices (no welding); the biggest FLAT one
        /// (90% of its area within 15 degrees of its mean normal; a tie, the
        /// rearmost, the glass over its backing) is the glass, when it is a
        /// real part of the patch (half its width and height or more). A
        /// shell whose glass and housing are one piece keeps the patch.
        /// </summary>
        static List<int> GlassPart(List<int> face, Vector3[] P, int[] tris, StringBuilder log, float side)
        {
            if (face.Count < 2) return face;
            var parent = new Dictionary<int, int>();
            int Find(int a)
            {
                if (!parent.ContainsKey(a)) { parent[a] = a; return a; }
                while (parent[a] != a) { parent[a] = parent[parent[a]]; a = parent[a]; }
                return a;
            }
            foreach (int t in face)
            {
                int a = Find(tris[t]), b = Find(tris[t + 1]), c = Find(tris[t + 2]);
                parent[b] = a; parent[Find(c)] = a;
            }
            var groups = new Dictionary<int, List<int>>();
            foreach (int t in face)
            {
                int r = Find(tris[t]);
                if (!groups.TryGetValue(r, out var g)) groups[r] = g = new List<int>();
                g.Add(t);
            }
            if (groups.Count < 2) return face;
            Vector3 Nall = Normal(face, P, tris, out _);
            Extents(face, P, tris, Nall, out float wAll, out float hAll);
            List<int> best = null; float bestA = 0f, bestRear = float.MinValue;
            float cos15 = Mathf.Cos(15f * Mathf.Deg2Rad);
            foreach (var g in groups.Values)
            {
                Vector3 n = Normal(g, P, tris, out _);
                float area = 0f, flat = 0f, rear = float.MinValue;
                foreach (int t in g)
                {
                    var cr = Vector3.Cross(P[tris[t + 1]] - P[tris[t]], P[tris[t + 2]] - P[tris[t]]);
                    float a = cr.magnitude * 0.5f;
                    area += a;
                    if (a > 0f && Vector3.Dot(cr.normalized, n) >= cos15) flat += a;
                    for (int k = 0; k < 3; k++) rear = Mathf.Max(rear, Vector3.Dot(P[tris[t + k]], Nall));
                }
                if (area <= 0f || flat < 0.9f * area) continue;
                bool tie = best != null && Mathf.Abs(area - bestA) <= 0.02f * Mathf.Max(area, bestA);
                if (best == null || (tie ? rear > bestRear : area > bestA)) { best = g; bestA = area; bestRear = rear; }
            }
            if (best == null || best.Count == face.Count) return face;
            Extents(best, P, tris, Normal(best, P, tris, out _), out float w, out float h);
            if (w < 0.5f * wAll || h < 0.5f * hAll || w < 0.05f || h < 0.03f)
            {
                log.Append($"   {(side < 0 ? "L" : "R")}: glass part {w * 100f:0.0}x{h * 100f:0.0} cm too small in the patch {wAll * 100f:0.0}x{hAll * 100f:0.0}, patch kept\n");
                return face;
            }
            log.Append($"   {(side < 0 ? "L" : "R")}: glass part {best.Count} of {face.Count} tris, {w * 100f:0.0}x{h * 100f:0.0} cm in the patch {wAll * 100f:0.0}x{hAll * 100f:0.0}\n");
            return best;
        }

        /// <summary>
        /// (cars3-1222) THE GLASS IS ONE FLAT PIECE. On the Viper GTS the patch is the glass, the housing's rear rim and the face of the
        /// stalk; the stalk makes the patch so tall that the glass part looked "too small in it", the whole patch was kept and the live
        /// picture was painted on rim and stalk. So: pieces joined by welded corners with less than 8 degrees between their faces; when the
        /// patch leaves the plane of its biggest piece (by 6 mm or 20 degrees) and that piece holds half of the area or more, it is the
        /// glass. Tested on every row of the table: only the Viper's changes.
        /// </summary>
        static List<int> FlatPiece(List<int> face, int[] weld, Vector3[] P, int[] tris, StringBuilder log, float side)
        {
            int n = face.Count;
            if (n < 2) return face;
            var nn = new Vector3[n]; var ar = new float[n]; var comp = new int[n]; float all = 0f;
            for (int i = 0; i < n; i++)
            {
                int t = face[i];
                var x = Vector3.Cross(P[tris[t + 1]] - P[tris[t]], P[tris[t + 2]] - P[tris[t]]);
                ar[i] = x.magnitude * 0.5f; nn[i] = x.normalized; all += ar[i]; comp[i] = i;
            }
            int Find(int a) { while (comp[a] != a) a = comp[a]; return a; }
            float cos8 = Mathf.Cos(8f * Mathf.Deg2Rad);
            for (int i = 0; i < n; i++)
                for (int j = i + 1; j < n; j++)
                {
                    if (Vector3.Dot(nn[i], nn[j]) <= cos8) continue;
                    bool shares = false;
                    for (int a = 0; a < 3 && !shares; a++)
                        for (int b = 0; b < 3; b++)
                            if (weld[tris[face[i] + a]] == weld[tris[face[j] + b]]) { shares = true; break; }
                    if (shares) comp[Find(i)] = Find(j);
                }
            var area = new Dictionary<int, float>();
            int big = Find(0);
            for (int i = 0; i < n; i++) { int r = Find(i); area.TryGetValue(r, out float v); area[r] = v + ar[i]; }
            foreach (var kv in area) if (kv.Value > area[big]) big = kv.Key;
            if (area[big] < 0.5f * all) return face;
            var piece = new List<int>();
            for (int i = 0; i < n; i++) if (Find(i) == big) piece.Add(face[i]);
            Vector3 N = Normal(piece, P, tris, out Vector3 C);
            bool leaves = false;
            for (int i = 0; i < n && !leaves; i++)
            {
                if (Vector3.Dot(nn[i], N) < 0.94f) leaves = true;
                for (int k = 0; k < 3; k++) if (Mathf.Abs(Vector3.Dot(P[tris[face[i] + k]] - C, N)) > 0.006f) leaves = true;
            }
            if (!leaves) return face;
            log.Append($"   {(side < 0 ? "L" : "R")}: the glass is the flat piece of {area[big] * 1e4f:0} cm2; {(all - area[big]) * 1e4f:0} cm2 of rim or stalk left out\n");
            return piece;
        }

        static void Extents(List<int> sel, Vector3[] P, int[] tris, Vector3 N, out float w, out float h)
        {
            Vector3 A = Vector3.Cross(Vector3.up, N);
            if (A.sqrMagnitude < 1e-6f) A = Vector3.right;
            A.Normalize();
            Vector3 B = Vector3.Cross(N, A).normalized;
            float a0 = float.MaxValue, a1 = float.MinValue, b0 = float.MaxValue, b1 = float.MinValue;
            foreach (int t in sel)
                for (int k = 0; k < 3; k++)
                {
                    float a = Vector3.Dot(P[tris[t + k]], A), b = Vector3.Dot(P[tris[t + k]], B);
                    a0 = Mathf.Min(a0, a); a1 = Mathf.Max(a1, a); b0 = Mathf.Min(b0, b); b1 = Mathf.Max(b1, b);
                }
            w = a1 - a0; h = b1 - b0;
        }

        static Vector3 Normal(List<int> sel, Vector3[] P, int[] tris, out Vector3 centroid)
        {
            Vector3 n = Vector3.zero, c = Vector3.zero;
            float area = 0f;
            foreach (int t in sel)
            {
                var cr = Vector3.Cross(P[tris[t + 1]] - P[tris[t]], P[tris[t + 2]] - P[tris[t]]);
                float a = cr.magnitude * 0.5f;
                n += cr * 0.5f;
                c += (P[tris[t]] + P[tris[t + 1]] + P[tris[t + 2]]) / 3f * a;
                area += a;
            }
            centroid = area > 0f ? c / area : Vector3.zero;
            return n.sqrMagnitude > 1e-12f ? n.normalized : Vector3.back;
        }
    }
}
