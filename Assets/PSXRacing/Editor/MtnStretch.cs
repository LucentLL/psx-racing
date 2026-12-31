using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// TWO CHECKS OVER THE BUILT MOUNTAIN STAGES (owner 12-31, "texture stretching should never happen, but I still see it regularly";
    /// "I often see invisible sides of rocks sticking out from the cliff face"). No card needed. PSX_MTN_STAGES = ids (default all nine),
    /// PSX_MTN_WORK = the folder the lists go to.
    ///   Run    every drawn triangle of road, shoulder, ground, rock and town within sight of the road: how much longer than wide a texel
    ///          of it is, twice: "player" with the texture coordinate as the player stores it (half precision once the scene's static
    ///          meshes are combined, Player settings "Vertex Compression") and "full" with all of it. stretch152_(stage).tsv holds every 20 m
    ///          of road, side and kind over 2 : 1, stretch152.txt the sums.
    ///   Rocks  every scanned rock of the cuts: from the driver's eye along the road, how much of its open back is seen and nothing
    ///          before it. rocks152_(stage).tsv, rocks152.txt.
    /// </summary>
    public static class MtnStretch
    {
        static readonly string[] All = { "BlowingRock", "LittleSwitzerland", "SwissNC226A", "GillespieGap", "ChimneyRock", "LakeLure", "BlueRidge", "BeechGap", "MtMitchell" };
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static string Env(string n, string d) { var v = System.Environment.GetEnvironmentVariable(n); return string.IsNullOrEmpty(v) ? d : v; }
        static string Out(string f) => Path.Combine(Env("PSX_MTN_WORK", Path.GetDirectoryName(Application.dataPath)), f);
        static string N(float v, string f = "0.0") => v.ToString(f, Inv);

        public static void Run() => Each("stretch152.txt", Stretch);
        public static void Rocks() => Each("rocks152.txt", (d, p, sb) => { RockBacks(d, p, sb, 0); RockBacks(d, p, sb, 1); RockBacks(d, p, sb, 2); });
        /// <summary>The rocks' closed backs made anew (PSX_PC_CONTENT=1), then both checks.</summary>
        public static void BacksThenBoth() { PSXRacingBuilder.EnsureStageRockBacks(true); Both(); }
        public static void Both() => Each("both152.txt", (d, p, sb) => { Stretch(d, p, sb); RockBacks(d, p, sb, 0); RockBacks(d, p, sb, 1); RockBacks(d, p, sb, 2); });

        static void Each(string file, System.Action<TrackCatalog.TrackDef, Vector3[], StringBuilder> f)
        {
            var sb = new StringBuilder(); int code = 0;
            foreach (var id in Env("PSX_MTN_STAGES", string.Join(",", All)).Split(','))
            {
                try
                {
                    TrackCatalog.TryIndexOf(id, out int v); var def = TrackCatalog.At(v);
                    EditorSceneManager.OpenScene("Assets/PSXRacing/Scenes/" + id + ".unity", OpenSceneMode.Single);
                    TrackCatalog.EnsureStage(def);
                    f(def, def.stagePts, sb);
                }
                catch (System.Exception e) { sb.AppendLine(id + " THREW " + e); code = 2; }
                File.WriteAllText(Out(file), sb.ToString()); Debug.Log("[MtnStretch] " + id + " done");
            }
            EditorApplication.Exit(code);
        }

        /// <summary>The nearest point of the road by a grid of its stations.</summary>
        sealed class Near
        {
            readonly Dictionary<long, List<int>> g = new Dictionary<long, List<int>>(); readonly Vector3[] p; const float C = 50f;
            static long K(int a, int b) => ((long)a << 32) ^ (uint)b;
            public Near(Vector3[] pts) { p = pts; for (int i = 0; i < p.Length; i++) { long k = K(Mathf.FloorToInt(p[i].x / C), Mathf.FloorToInt(p[i].z / C)); if (!g.TryGetValue(k, out var l)) g[k] = l = new List<int>(); l.Add(i); } }
            public int At(Vector3 q, float reach, out float d)
            {
                int cx = Mathf.FloorToInt(q.x / C), cz = Mathf.FloorToInt(q.z / C), R = Mathf.CeilToInt(reach / C), best = -1; float bd = reach * reach;
                for (int a = cx - R; a <= cx + R; a++) for (int b = cz - R; b <= cz + R; b++)
                    if (g.TryGetValue(K(a, b), out var l)) foreach (int i in l) { float e = (p[i].x - q.x) * (p[i].x - q.x) + (p[i].z - q.z) * (p[i].z - q.z); if (e < bd) { bd = e; best = i; } }
                d = Mathf.Sqrt(bd); return best;
            }
        }

        static float H(float x) => Mathf.HalfToFloat(Mathf.FloatToHalf(x));
        static Vector2 H(Vector2 u) => new Vector2(H(u.x), H(u.y));

        /// <summary>Longest over shortest step of the texture (in its own texels) along the triangle's surface; 99 = one row smeared out.</summary>
        static float Aniso(Vector3 a, Vector3 b, Vector3 c, Vector2 ua, Vector2 ub, Vector2 uc, Vector3 n)
        {
            Vector3 e1 = b - a, e2 = c - a, t1 = e1.normalized, t2 = Vector3.Cross(n, t1);
            float p1 = e1.magnitude, qx = Vector3.Dot(e2, t1), qy = Vector3.Dot(e2, t2); if (Mathf.Abs(p1 * qy) < 1e-8f) return 1f;
            Vector2 d1 = ub - ua, d2 = uc - ua; float inv = 1f / (p1 * qy);
            float m00 = d1.x * qy * inv, m01 = (d2.x * p1 - d1.x * qx) * inv, m10 = d1.y * qy * inv, m11 = (d2.y * p1 - d1.y * qx) * inv;
            float aa = m00 * m00 + m10 * m10, bb = m01 * m01 + m11 * m11, ab = m00 * m01 + m10 * m11, tr = aa + bb, det = Mathf.Sqrt(Mathf.Max(0f, (aa - bb) * (aa - bb) + 4f * ab * ab));
            float s1 = Mathf.Sqrt(Mathf.Max(0f, (tr + det) * 0.5f)), s2 = Mathf.Sqrt(Mathf.Max(0f, (tr - det) * 0.5f));
            return s1 < 1e-7f ? 1f : s2 < s1 / 99f ? 99f : s1 / s2;     // (no texture at all: one colour, nothing to stretch)
        }

        sealed class Cell { public float area, bad, badFull, worst, worstFull, bad0, bad35, worst0; public Vector3 at; }

        static void Stretch(TrackCatalog.TrackDef def, Vector3[] pts, StringBuilder sb)
        {
            float sp = TrackCatalog.Spacing, sight = float.Parse(Env("PSX_MTN_SIGHT", "250"), Inv); var near = new Near(pts);
            var cells = new Dictionary<(int, char, string), Cell>(); var kinds = new SortedDictionary<string, Cell>();
            var norms = new List<Vector3>(); var was = new Dictionary<Material, float>(); foreach (var m in Resources.FindObjectsOfTypeAll<Material>()) if (m != null && m.HasProperty("_GroundTri")) was[m] = m.GetFloat("_GroundTri");
            LeafSize.StageStretch();      // (what the game sets when a stage loads)
            var skips = new SortedDictionary<string, (int n, string first)>(); void Skip(string why, MeshRenderer m) { skips.TryGetValue(why, out var h); skips[why] = (h.n + 1, h.first ?? m.name); }
            foreach (var mr in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (!mr.enabled || !mr.gameObject.activeInHierarchy) { Skip("off", mr); continue; }
                var mf = mr.GetComponent<MeshFilter>(); var mesh = mf != null ? mf.sharedMesh : null; if (mesh == null) { Skip("no mesh", mr); continue; }
                if (!mesh.isReadable) { Skip("not readable", mr); continue; }
                var bc = mr.bounds.ClosestPoint(pts[Mathf.Max(0, near.At(mr.bounds.center, 4000f, out _))]);
                if (near.At(bc, sight + 60f, out _) < 0) { Skip("far", mr); continue; }
                var mats = mr.sharedMaterials; Vector3[] w = null; Vector2[] uv = null; var xf = mr.transform.localToWorldMatrix;
                bool half = (GameObjectUtility.GetStaticEditorFlags(mr.gameObject) & StaticEditorFlags.BatchingStatic) != 0;
                for (int s = 0; s < mesh.subMeshCount && s < mats.Length; s++)
                {
                    var mat = mats[s]; if (mat == null || mat.shader == null || mat.shader.name != "PSX/Lit") { Skip(mat == null ? "no material" : mat.shader == null ? "no shader" : "shader " + mat.shader.name, mr); continue; }
                    string mn = mat.name; if (mn.Contains("Forest") || mn.Contains("Crown") || mn.Contains("Tree") || mn.Contains("Leaf") || mn.Contains("Fern") || mn.Contains("Plant") || mn.Contains("Sign")) continue;
                    if (mr.gameObject.layer == LayerMask.NameToLayer("TransparentFX") || mat.HasProperty("_Cutoff") && mat.renderQueue >= 2450) continue;
                    bool rock = mat.IsKeywordEnabled("PSX_ROCKFACE"); var tx = rock ? mat.GetTexture("_RockTex") : mat.mainTexture; if (tx == null) continue;
                    if (!rock) { uv ??= mesh.uv; if (uv == null || uv.Length == 0) continue; }
                    float triNew = !rock && mat.HasProperty("_GroundTri") ? mat.GetFloat("_GroundTri") : 0f, triWas = !rock && was.TryGetValue(mat, out float tw) ? tw : triNew; bool blend = mat.IsKeywordEnabled("PSX_GROUNDBLEND");
                    bool road = tx.name.StartsWith("city_road_"); int rowOf = road ? RoadRow(tx) : -1;
                    Vector2 k = Vector2.Scale(mat.mainTextureScale, rowOf >= 0 ? TexHDMap.roads[rowOf].repeat : new Vector2(tx.width, tx.height));
                    if (w == null)
                    {
                        var vs = mesh.vertices; w = new Vector3[vs.Length]; for (int i = 0; i < vs.Length; i++) w[i] = xf.MultiplyPoint3x4(vs[i]); mesh.GetNormals(norms);
                    }
                    string kind = System.Text.RegularExpressions.Regex.Replace(mr.gameObject.name, @"[_\-]?\d+", "") + " [" + mn.Replace(def.id + "_", "") + "]";
                    var tri = mesh.GetTriangles(s);
                    for (int q = 0; q + 2 < tri.Length; q += 3)
                    {
                        Vector3 a = w[tri[q]], b = w[tri[q + 1]], c = w[tri[q + 2]], nr = Vector3.Cross(b - a, c - a); float area = nr.magnitude * 0.5f; if (area < 2e-3f) continue;
                        nr /= area * 2f; Vector3 mid = (a + b + c) / 3f; int st = near.At(mid, sight, out float dist); if (st < 0) continue;
                        // seen from the road at all: turned towards an eye 1.2 m over one of the stations about it
                        bool seen = false; for (int z = -15; z <= 15 && !seen; z += 3) { int i = Mathf.Clamp(st + z, 0, pts.Length - 1); seen = Vector3.Dot(nr, pts[i] + Vector3.up * 1.2f - mid) > 0.01f * dist; }
                        if (!seen) continue;
                        float An(bool asHalf, float mix)
                        {
                            float top = 1f, tri3 = mix >= 0f ? triNew : triWas; bool byMetre = rock || tri3 < 0f;
                            if (!byMetre)
                            {
                                Vector2 A = uv[tri[q]], B = uv[tri[q + 1]], C = uv[tri[q + 2]]; if (asHalf) { A = H(A); B = H(B); C = H(C); }
                                top = Aniso(a, b, c, Vector2.Scale(A, k), Vector2.Scale(B, k), Vector2.Scale(C, k), nr);
                                if (tri3 <= 0f) return blend ? Mathf.Max(top, 1f / Mathf.Max(0.01f, Mathf.Abs(nr.y))) : top;
                            }
                            // the shader's planes, weighed by the LIGHT's normal (rock: the facet's), each drawn out by the facet's own lean
                            Vector3 l = rock || norms.Count != w.Length ? nr : xf.MultiplyVector(norms[tri[q]] + norms[tri[q + 1]] + norms[tri[q + 2]]).normalized;
                            if (mix >= 0f) l = (nr * (Vector3.Dot(nr, l) < 0f ? -1f : 1f) + l * mix).normalized;
                            float P = rock ? 10f : 8f, wx = Mathf.Pow(Mathf.Abs(l.x) + 1e-3f, P), wy = Mathf.Pow(Mathf.Abs(l.y) + 1e-3f, P), wz = Mathf.Pow(Mathf.Abs(l.z) + 1e-3f, P), ws = wx + wy + wz;
                            if (byMetre) top = 1f / Mathf.Max(0.01f, Mathf.Abs(nr.y));
                            float o = 1f; if (wx / ws > 0.3f) o = Mathf.Max(o, 1f / Mathf.Max(0.01f, Mathf.Abs(nr.x))); if (wz / ws > 0.3f) o = Mathf.Max(o, 1f / Mathf.Max(0.01f, Mathf.Abs(nr.z))); if (wy / ws > 0.3f) o = Mathf.Max(o, top);
                            return o;
                        }
                        float full = An(false, -1f), now = half && !rock ? An(true, -1f) : full, m0 = An(false, 0f), m35 = An(false, 0.35f);
                        Vector3 f = pts[Mathf.Min(st + 1, pts.Length - 1)] - pts[Mathf.Max(st - 1, 0)]; char side = dist < def.roadWidth * 0.5f ? 'o' : Vector3.Dot(mid - pts[st], new Vector3(f.z, 0f, -f.x)) > 0f ? 'r' : 'l';
                        void Put(Cell e) { e.area += area; if (now > 2f) e.bad += area; if (full > 2f) e.badFull += area; if (m0 > 2f) e.bad0 += area; if (m35 > 2f) e.bad35 += area; e.worst0 = Mathf.Max(e.worst0, m0); if (now > e.worst) { e.worst = now; e.at = mid; } e.worstFull = Mathf.Max(e.worstFull, full); }
                        if (!kinds.TryGetValue(kind, out var kc)) kinds[kind] = kc = new Cell(); Put(kc);
                        var key = (Mathf.FloorToInt(st * sp / 20f) * 20, side, kind); if (!cells.TryGetValue(key, out var ce)) cells[key] = ce = new Cell(); Put(ce);
                    }
                }
            }
            foreach (var k in skips) sb.AppendLine($"  (not looked at: {k.Value.n} {k.Key}, first {k.Value.first})");
            float bad = 0f, badF = 0f, all = 0f, bad0 = 0f, bad35 = 0f; foreach (var c in kinds.Values) { bad += c.bad; badF += c.badFull; all += c.area; bad0 += c.bad0; bad35 += c.bad35; }
            var at20 = new HashSet<int>(); var at20F = new HashSet<int>(); foreach (var c in cells) { if (c.Value.bad > 1f) at20.Add(c.Key.Item1); if (c.Value.badFull > 1f) at20F.Add(c.Key.Item1); }
            int of20 = Mathf.CeilToInt(pts.Length * sp / 20f);
            sb.AppendLine($"=== {def.id}: over 2 : 1 within {sight:0} m of the road, player {bad:0} m2 on {at20.Count} of {of20} stretches of 20 m; full precision {badF:0} m2 on {at20F.Count}, planes by the facet {bad0:0} m2 (facet + 0.35 of the light's normal {bad35:0}); looked at {all:0} m2");
            var list = new List<KeyValuePair<string, Cell>>(kinds); list.Sort((x, y) => (y.Value.bad + y.Value.badFull).CompareTo(x.Value.bad + x.Value.badFull));
            foreach (var e in list) if (e.Value.bad > 1f || e.Value.badFull > 1f) sb.AppendLine($"  {e.Key}: player {e.Value.bad:0} m2 (worst {N(e.Value.worst)}), full {e.Value.badFull:0} m2 (worst {N(e.Value.worstFull)}), by the facet {e.Value.bad0:0} m2 (worst {N(e.Value.worst0)}), facet + 0.35 {e.Value.bad35:0} m2, of {e.Value.area:0}");
            using (var o = new StreamWriter(Out("stretch152_" + def.id + ".tsv")))
            {
                o.WriteLine("metre\tside\tkind\tm2\tplayer_over2\tplayer_worst\tfull_over2\tfull_worst\tfacet_over2\tfacet_worst\tx\ty\tz");
                var keys = new List<(int, char, string)>(cells.Keys); keys.Sort();
                foreach (var ky in keys) { var c = cells[ky]; if (c.bad > 0.05f || c.badFull > 0.05f) o.WriteLine(string.Join("\t", ky.Item1, ky.Item2, ky.Item3, N(c.area), N(c.bad), N(c.worst), N(c.badFull), N(c.worstFull), N(c.bad0), N(c.worst0), N(c.at.x), N(c.at.y), N(c.at.z))); }
            }
        }

        static TextureHDMap hdMap; static TextureHDMap TexHDMap => hdMap != null ? hdMap : hdMap = AssetDatabase.LoadAssetAtPath<TextureHDMap>(TextureHDTool.MapAsset);
        /// <summary>The HD surface a road texture is drawn with (its repeats), -1 none.</summary>
        static int RoadRow(Texture t) { if (TexHDMap == null || TexHDMap.roads == null) return -1; for (int i = 0; i < TexHDMap.roads.Length; i++) if (TexHDMap.roads[i].original == t) return i; return -1; }

        // ------------------------------------------------------------------
        /// <summary>From every second station within 45 m, an eye on each lane: rays at the triangles of the rock whose BACK is turned to it.
        /// The first thing met is a rock's back = the player looks through an open side (backs are not drawn).</summary>
        static void RockBacks(TrackCatalog.TrackDef def, Vector3[] pts, StringBuilder sb, int mode)
        {   // 0 as today, 1 closed behind, 2 closed and laid in
            bool closed = mode > 0; string said = mode == 0 ? "as today" : mode == 1 ? "CLOSED BEHIND" : "CLOSED AND LAID IN";
            float sp = TrackCatalog.Spacing; var near = new Near(pts); var root = new GameObject("rockbacks"); var temp = new List<Object>();
            bool was = Physics.queriesHitBackfaces; Physics.queriesHitBackfaces = true;
            // the drawn ground, cuts and walls: their own faces, not the solids the cars meet
            foreach (var c in Object.FindObjectsByType<Collider>(FindObjectsSortMode.None)) c.enabled = false;
            foreach (var mr in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (!mr.enabled || !mr.gameObject.activeInHierarchy) continue; string n = mr.gameObject.name; var m = mr.GetComponent<MeshFilter>()?.sharedMesh; if (m == null || m.vertexCount < 3) continue;
                bool ok = false; foreach (var mt in mr.sharedMaterials) if (mt != null && mt.shader != null && mt.shader.name == "PSX/Lit" && mt.renderQueue < 2450) ok = true; if (!ok) continue;
                if (near.At(mr.bounds.ClosestPoint(pts[Mathf.Max(0, near.At(mr.bounds.center, 4000f, out _))]), 60f, out _) < 0) continue;
                var g = new GameObject("scene:" + n); g.transform.SetParent(root.transform); g.transform.SetPositionAndRotation(mr.transform.position, mr.transform.rotation); g.transform.localScale = mr.transform.lossyScale;
                g.AddComponent<MeshCollider>().sharedMesh = m;
            }
            var local = typeof(MeshForest).GetMethod("LocalOf", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var rocks = new List<(string name, Matrix4x4 at, Mesh mesh, MeshCollider mc, int b0, int b1, int i)>(); var open = new Dictionary<Mesh, float>();
            foreach (var f in Object.FindObjectsByType<MeshForest>(FindObjectsSortMode.None))
            {
                if (f.inst == null) continue; var (i0, s0, t0) = (f.inst, f.instScaleVar, f.instTilt); StageRockFit.On = mode == 2; if (mode == 2) StageRockFit.Apply(f); var kindsOf = closed ? StageRockBacks.Swap(f.variants) : f.variants;
                for (int i = 0; i < f.inst.Length; i++)
                {
                    var v = kindsOf[(int)f.instScaleVar[i].y]; if (v == null || v.lods[0] == null || !(v.lods[0].name.StartsWith("cliff_") || v.lods[0].name.StartsWith("RB_") || IsRock(v)) || v.lods[0].name.StartsWith("beech_forest_stones")) continue;      // (the woods' stones are closed as they come)
                    var at = f.transform.localToWorldMatrix * (Matrix4x4)local.Invoke(f, new object[] { i }); if (near.At(at.GetColumn(3), 45f, out _) < 0) continue;
                    var g = new GameObject("rock:" + rocks.Count); g.transform.SetParent(root.transform);
                    // (a baked copy: the matrix may turn and scale unevenly)
                    var src = v.lods[0]; var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; temp.Add(m); using (var d = Mesh.AcquireReadOnlyMeshData(src))
                    { var vs = new Unity.Collections.NativeArray<Vector3>(d[0].vertexCount, Unity.Collections.Allocator.Temp); d[0].GetVertices(vs); var o = new Vector3[vs.Length]; for (int q = 0; q < o.Length; q++) o[q] = at.MultiplyPoint3x4(vs[q]); m.vertices = o; vs.Dispose(); m.triangles = Tris(d[0]); }
                    var mc = g.AddComponent<MeshCollider>(); mc.sharedMesh = m; int bk = 0, b1 = 0; if (closed && StageRockBacks.OpenOf(src) is Mesh om) { bk = (int)(om.GetIndexCount(0) / 3); b1 = (int)(src.GetIndexCount(0) / 3); }
                    rocks.Add((src.name, at, m, mc, bk, b1, i));
                }
                (f.inst, f.instScaleVar, f.instTilt) = (i0, s0, t0);
            }
            Physics.SyncTransforms();
            var by = new Dictionary<Collider, int>(); for (int r = 0; r < rocks.Count; r++) by[rocks[r].mc] = r;
            var seenM2 = new float[rocks.Count]; var worst = new float[rocks.Count]; var slab = new float[rocks.Count]; var from = new int[rocks.Count];
            for (int r = 0; r < rocks.Count; r++)
            {
                var m = rocks[r].mesh; var vs = m.vertices; var tr = m.triangles; var c0 = m.bounds.center; int st = near.At(c0, 80f, out _); if (st < 0) continue;
                int step = Mathf.Max(1, tr.Length / 3 / 220);
                for (int z = -12; z <= 12; z += 2)
                {
                    int i = st + z; if (i < 0 || i >= pts.Length) continue; Vector3 fw = pts[Mathf.Min(i + 1, pts.Length - 1)] - pts[Mathf.Max(i - 1, 0)]; fw.y = 0f; fw.Normalize(); var rt = new Vector3(fw.z, 0f, -fw.x);
                    foreach (float lane in new[] { -1.6f, 1.6f })
                    {
                        Vector3 eye = pts[i] + rt * lane + Vector3.up * 1.25f; float px = 0f, bx = 0f;
                        for (int q = 0; q < tr.Length / 3; q += step)
                        {
                            Vector3 a = vs[tr[q * 3]], b = vs[tr[q * 3 + 1]], c = vs[tr[q * 3 + 2]], n = Vector3.Cross(b - a, c - a), mid = (a + b + c) / 3f, d = mid - eye; float dl = d.magnitude; if (dl < 1f || dl > 60f) continue;
                            float faceOn = Vector3.Dot(n, d) / dl * 0.5f; bool made = q >= rocks[r].b0 && q < rocks[r].b1; if (faceOn <= 0f && !made) continue;         // (turned to the eye: drawn; of the new backs: how much of them is to be seen)
                            if (!Physics.Raycast(eye, d / dl, out var h, dl + 0.02f)) continue; if (h.collider != rocks[r].mc || h.distance < dl - 0.01f) continue;
                            if (faceOn > 0f) px += faceOn * step / (dl * dl); else bx -= faceOn * step / (dl * dl);     // (solid angle)
                        }
                        if (bx > slab[r]) slab[r] = bx; if (px > worst[r]) { worst[r] = px; from[r] = i; }
                    }
                }
            }
            // a picture of 1916 x 1027 at 60 degrees: 889 pixels a unit of slope
            int bad = 0; var kinds = new SortedDictionary<string, (int n, int bad, float worst)>(); var rows = new List<(float px, string s)>();
            for (int r = 0; r < rocks.Count; r++)
            {
                float px = worst[r] * 889f * 889f; kinds.TryGetValue(rocks[r].name, out var k); bool b = px > 200f; if (b) bad++; kinds[rocks[r].name] = (k.n + 1, k.bad + (b ? 1 : 0), Mathf.Max(k.worst, px));
                var p = rocks[r].mesh.bounds.center; int st = near.At(p, 80f, out float ds); if (st < 0) continue; Vector3 f = pts[Mathf.Min(st + 1, pts.Length - 1)] - pts[Mathf.Max(st - 1, 0)];
                if (px > 50f || slab[r] * 889f * 889f > 1000f) rows.Add((px, string.Join("\t", N(st * sp), Vector3.Dot(p - pts[st], new Vector3(f.z, 0f, -f.x)) > 0f ? "r" : "l", rocks[r].name, N(px, "0"), N(slab[r] * 889f * 889f, "0"), N(from[r] * sp), N(p.x), N(p.y), N(p.z), rocks[r].i)));
            }
            rows.Sort((x, y) => y.px.CompareTo(x.px));
            sb.AppendLine($"=== {def.id}: {said}, {rocks.Count} rocks within 45 m, {bad} show more than 200 pixels of open back to a driver; of the made backs {slab.Count(x => x * 889f * 889f > 2000f)} show more than 2000 pixels, {slab.Count(x => x * 889f * 889f > 10000f)} more than 10000"); foreach (var k in kinds) if (k.Value.bad > 0) sb.AppendLine($"  {k.Key}: {k.Value.bad} of {k.Value.n}, worst {k.Value.worst:0} px");
            using (var o = new StreamWriter(Out("rocks152_" + def.id + (mode == 0 ? "" : mode == 1 ? "_closed" : "_laid") + ".tsv"))) { o.WriteLine("metre\tside\trock\tpixels\tback_pixels\tseen_from\tx\ty\tz\tplant"); foreach (var q in rows) o.WriteLine(q.s); }
            Physics.queriesHitBackfaces = was; Object.DestroyImmediate(root); foreach (var t in temp) Object.DestroyImmediate(t);
        }
        static bool IsRock(MeshForest.Variant v) { if (v.mats == null) return false; foreach (var m in v.mats) if (m != null && (m.name.Contains("cliff") || m.name.Contains("rock") || m.name.Contains("Rock") || m.name.Contains("stone") || m.name.Contains("boulder"))) return true; return false; }
        static int[] Tris(Mesh.MeshData d)
        {
            var o = new List<int>(); for (int s = 0; s < d.subMeshCount; s++) { var sm = d.GetSubMesh(s); if (sm.topology != MeshTopology.Triangles) continue; var ix = new Unity.Collections.NativeArray<int>(sm.indexCount, Unity.Collections.Allocator.Temp); d.GetIndices(ix, s); o.AddRange(ix); ix.Dispose(); }
            return o.ToArray();
        }
    }
}
