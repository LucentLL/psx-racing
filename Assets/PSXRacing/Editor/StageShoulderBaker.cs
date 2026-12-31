using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// Makes a stage's shoulders (<see cref="StageShoulders"/>) out of the scene's own strips (KerbL / KerbR: two corners a ring, u the
    /// metres along, v 0 at the asphalt, 1 at 0.9 m) and verges (RoadEdge): cut fine beside the road, sunk under the asphalt's edge,
    /// the gravel's outer line drawn by noise, the asphalt's side closed. Where anything else lies on the strip (a side road, a
    /// walk, a deck, a tunnel) both stay as they are. Batch entry Build: PSX_MTN_STAGES, report shoulders152.txt in PSX_MTN_WORK.
    /// </summary>
    public static class StageShoulderBaker
    {
        const string Dir = "Assets/PSXRacing/Resources/StageShoulders";
        const float Strip = 0.9f, Reach = 2.7f, Fine = 0.9f, Tile = 128f, MaxB = 1.75f;

        public static void Build()
        {
            var sb = new StringBuilder(); int code = 0;
            foreach (var id in (System.Environment.GetEnvironmentVariable("PSX_MTN_STAGES") ?? "BlueRidge,LittleSwitzerland,SwissNC226A,GillespieGap,BlowingRock,ChimneyRock,LakeLure,BeechGap,MtMitchell").Split(','))
                try { EditorSceneManager.OpenScene("Assets/PSXRacing/Scenes/" + id + ".unity", OpenSceneMode.Single); One(id, sb); }
                catch (System.Exception e) { sb.AppendLine(id + " THREW " + e); code = 2; }
            Debug.Log("[Shoulders] " + sb); string w = System.Environment.GetEnvironmentVariable("PSX_MTN_WORK"); if (!string.IsNullOrEmpty(w)) File.WriteAllText(w + "/shoulders152.txt", sb.ToString());
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>A side's rail: the strip's outer line and the metres along it.</summary>
        sealed class Rail
        {
            public readonly List<Vector3> inn = new List<Vector3>(), outp = new List<Vector3>(); public readonly List<float> s = new List<float>(); public readonly List<bool> joined = new List<bool>();
            readonly Dictionary<long, List<int>> grid = new Dictionary<long, List<int>>(); const float C = 8f; public float[] mask, bend, wide; public float kTile, seed; public bool left;
            static long K(int a, int b) => ((long)a << 32) ^ (uint)b;
            public void Index() { for (int i = 0; i + 1 < outp.Count; i++) if (joined[i]) { var a = outp[i]; var b = outp[i + 1]; for (int x = Mathf.FloorToInt(Mathf.Min(a.x, b.x) / C) ; x <= Mathf.FloorToInt(Mathf.Max(a.x, b.x) / C); x++) for (int z = Mathf.FloorToInt(Mathf.Min(a.z, b.z) / C); z <= Mathf.FloorToInt(Mathf.Max(a.z, b.z) / C); z++) { long k = K(x, z); if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<int>(); l.Add(i); } } }
            /// <summary>Metres past the asphalt and along it of a place on the verge (false: not within reach).</summary>
            public bool At(Vector3 p, out float e, out float al)
            {
                int cx = Mathf.FloorToInt(p.x / C), cz = Mathf.FloorToInt(p.z / C); float best = 9f; e = al = 0f; bool ok = false;
                for (int x = cx - 1; x <= cx + 1; x++) for (int z = cz - 1; z <= cz + 1; z++) if (grid.TryGetValue(K(x, z), out var l)) foreach (int i in l)
                {
                    Vector2 a = new Vector2(outp[i].x, outp[i].z), d = new Vector2(outp[i + 1].x, outp[i + 1].z) - a, q = new Vector2(p.x, p.z) - a; float t = Mathf.Clamp01(Vector2.Dot(q, d) / Mathf.Max(d.sqrMagnitude, 1e-9f)); float m = (q - d * t).sqrMagnitude;
                    if (m >= best || Mathf.Abs(p.y - Mathf.Lerp(outp[i].y, outp[i + 1].y, t)) > 2.5f) continue; best = m; ok = true; al = Mathf.Lerp(s[i], s[i + 1], t);
                    var inward = new Vector2(inn[i].x - outp[i].x, inn[i].z - outp[i].z); e = Strip + Mathf.Sqrt(m) * (Vector2.Dot(q - d * t, inward) > 1e-5f ? -1f : 1f);
                }
                return ok;
            }
            float Look(float[] a, float al) { int lo = 0, hi = s.Count - 1; while (hi - lo > 1) { int m = (lo + hi) / 2; if (s[m] <= al) lo = m; else hi = m; } return Mathf.Lerp(a[lo], a[hi], Mathf.InverseLerp(s[lo], s[hi], al)); }
            public float M(float al) => Look(mask, al);
            public float Bend(float al) => Look(bend, al);
            /// <summary>How far out the ground beside the road can be lowered, metres past the asphalt.</summary>
            public float Wide(float al) => Look(wide, al);
            float N(float x, float k) => Mathf.PerlinNoise(x + seed, k) * 2f - 1f;
            /// <summary>The gravel's outer line, metres past the asphalt.</summary>
            public float Border(float al)
            {
                float b = 0.80f + 0.80f * N(al / 41f, 3.1f) + 0.60f * N(al / 11f, 9.7f) + 0.17f * N(al / 2.9f, 21.3f) + 0.08f * N(al / 1.1f, 33.7f) + 0.55f * Bend(al);
                return Mathf.Lerp(Strip, Mathf.Clamp(b, 0.24f, Mathf.Clamp(Wide(al) - 0.2f, Strip * 0.98f, MaxB)), M(al));
            }
            /// <summary>How far the broken edge of the asphalt runs out under its own height, metres.</summary>
            public float Ragged(float al) => 0.018f + 0.19f * Mathf.Clamp01(0.30f + 0.42f * N(al / 5.2f, 91.7f) + 0.34f * N(al / 1.6f, 95.3f) + 0.22f * N(al / 0.6f, 99.1f));
            /// <summary>How far a place lies under the level it had.</summary>
            public float Sink(float e, float al)
            {
                float m = M(al), w = Wide(al); if (m <= 0f || e >= w) return 0f; float b = Border(al);
                float h = Mathf.Clamp(0.070f + 0.065f * N(al / 27f, 41.1f) + 0.030f * N(al / 6.3f, 57.9f) + 0.025f * Bend(al), 0.018f, 0.14f);
                float rough = 0.020f * N(al / 1.7f, 63.1f + e * 1.3f) + 0.011f * N(al / 0.8f, 71.7f + e * 2.1f), rut = 0.018f * Mathf.Exp(-(e - 0.35f) * (e - 0.35f) / 0.05f) * Mathf.Clamp01(N(al / 15f, 83.3f) + 0.35f);
                float outw = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(Mathf.Min(Mathf.Min(b, 1.5f), w * 0.4f), Mathf.Min(b + 1.1f, w), e));
                float sod = w - b > 0.6f && e > b ? 0.13f * Mathf.Clamp01(N(al / 23f, 117.3f) * 1.1f + 0.35f) * Mathf.Sin(Mathf.PI * Mathf.Clamp01(Mathf.InverseLerp(b, w, e))) : 0f;      // (and where the sod has built up it stands higher than the road)
                return m * Mathf.Max(0.006f, h + rough + rut) * outw * Mathf.Lerp(0.8f, 1f, Mathf.InverseLerp(0.9f, 1.6f, w)) - m * sod;
            }
        }

        static float P(string k, float d) => float.TryParse(System.Environment.GetEnvironmentVariable(k), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float f) ? f : d;

        internal static void One(string id, StringBuilder sb)
        {
            var all = new List<MeshRenderer>(Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)); var from = new List<string>(); var to = new List<Mesh>();
            var rails = new Rail[2]; var strips = new MeshFilter[2]; var verges = new List<MeshFilter>(); MeshFilter road = null;
            foreach (var r in all) { var f = r.GetComponent<MeshFilter>(); if (f == null || f.sharedMesh == null) continue; if (r.name == "KerbL") strips[0] = f; else if (r.name == "KerbR") strips[1] = f; else if (r.name == "RoadEdge") verges.Add(f); else if (r.name == "Road" && road == null) road = f; }
            if (strips[0] == null || strips[1] == null || verges.Count == 0) { sb.AppendLine(id + ": no strips or no verges"); return; }
            // what else lies on the strip
            var root = new GameObject("shoulders_solids"); const int L = 30; int Solid(MeshRenderer r, int layer) { var g = new GameObject(r.name); g.transform.SetParent(root.transform); g.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation); g.transform.localScale = r.transform.lossyScale; g.layer = layer; g.AddComponent<MeshCollider>().sharedMesh = r.GetComponent<MeshFilter>().sharedMesh; return 1; }
            foreach (var c in Object.FindObjectsByType<Collider>(FindObjectsSortMode.None)) c.enabled = false;
            int others = 0; foreach (var r in all)
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue; var f = r.GetComponent<MeshFilter>(); if (f == null || f.sharedMesh == null || f.sharedMesh.vertexCount < 3) continue; string n = r.name;
                if (n == "RoadEdge") { Solid(r, L); continue; }
                if (n == "KerbL" || n == "KerbR" || n == "Road" || n.StartsWith("Ground") || n.StartsWith("BankTop") || n.StartsWith("Bank") || n.StartsWith("Forest") || n.StartsWith("Far") || n.StartsWith("StagePosts") || n.StartsWith("Fringe")) continue;
                if (r.sharedMaterial == null || r.sharedMaterial.shader == null || r.sharedMaterial.shader.name != "PSX/Lit" || r.bounds.size.y > 400f) continue; others += Solid(r, L + 1);
            }
            Physics.SyncTransforms(); float held = 0f, len = 0f; var blocks = new Dictionary<string, int>();
            for (int k = 0; k < 2; k++)
            {
                var m = strips[k].sharedMesh; var v = m.vertices; var uv = m.uv; var xf = strips[k].transform.localToWorldMatrix; var R = rails[k] = new Rail { left = k == 0, seed = 100f + 57.3f * k + id.Length * 13.7f };
                var tri = m.triangles; var has = new HashSet<long>(); for (int q = 0; q < tri.Length; q++) { int a = tri[q] / 2, b = tri[q - q % 3 + (q + 1) % 3] / 2; if (b == a + 1) has.Add(a); if (a == b + 1) has.Add(b); }
                float per = 0f; int np = 0; for (int i = 0; i + 1 < v.Length / 2 && np < 400; i++) { float du = uv[2 * i + 2].x - uv[2 * i].x; if (has.Contains(i) && du > 0.01f) { per += (v[2 * i + 2] - v[2 * i]).magnitude / du; np++; } } R.kTile = per / Mathf.Max(1, np);
                for (int i = 0; i < v.Length / 2; i++) { R.inn.Add(xf.MultiplyPoint3x4(v[2 * i])); R.outp.Add(xf.MultiplyPoint3x4(v[2 * i + 1])); R.s.Add(uv[2 * i].x * R.kTile); R.joined.Add(has.Contains(i)); }
                R.Index(); int nr = R.s.Count; var free = new float[nr]; string why = ""; R.bend = new float[nr]; R.wide = new float[nr];
                for (int i = 0; i < nr; i++)
                {
                    Vector3 o = (R.outp[i] - R.inn[i]).normalized, at = R.inn[i]; bool ok = true;
                    R.wide[i] = Strip; foreach (float e in new[] { 1.05f, 1.35f, 1.65f, 2f, 2.35f, 2.7f }) { if (!Physics.Raycast(at + o * e + Vector3.up * 2.2f, Vector3.down, out var h, 4.4f, 1 << L) || Mathf.Abs(h.point.y - at.y) > 1.35f) break; if (e > 1.2f) R.wide[i] = e - 0.05f; }
                    foreach (float e in new[] { 0.15f, 0.5f, 0.85f, 1.3f, 1.9f }) foreach (var h in Physics.RaycastAll(at + o * e + Vector3.up * 1.2f, Vector3.down, 1.5f, 1 << (L + 1))) if (Mathf.Abs(h.point.y - at.y) < 0.35f && h.normal.y > 0.3f) { ok = false; why = h.collider.name; }
                    if (Physics.Raycast(at + o * 0.5f + Vector3.up * 1f, Vector3.up, out var over, 12f, 1 << (L + 1))) { ok = false; why = "under " + over.collider.name; } if (!ok) { blocks.TryGetValue(why, out int bn); blocks[why] = bn + 1; }      // (a tunnel, a deck over the road)
                    free[i] = ok ? 1f : 0f; int p = Mathf.Max(0, i - 2), q = Mathf.Min(nr - 1, i + 2); Vector3 d0 = R.inn[i] - R.inn[p], d1 = R.inn[q] - R.inn[i]; d0.y = d1.y = 0f; float turn = d0.sqrMagnitude > 0.01f && d1.sqrMagnitude > 0.01f ? Vector3.SignedAngle(d0, d1, Vector3.up) * Mathf.Deg2Rad / Mathf.Max(1f, 0.5f * (d0.magnitude + d1.magnitude)) : 0f;
                    R.bend[i] = Mathf.Clamp((k == 0 ? 1f : -1f) * turn * 40f, -0.6f, 1f);       // (outside of a bend: thrown gravel, wider; inside: tight)
                }
                for (int turn = 0; turn < 2; turn++) for (int i = 1; i < nr; i++) { int a = turn == 0 ? i : nr - 1 - i, b = turn == 0 ? i - 1 : nr - i; R.wide[a] = Mathf.Min(R.wide[a], R.wide[b] + 0.12f * Mathf.Abs(R.s[a] - R.s[b])); }
                // 6 m clear of anything, then 7 m to come in
                R.mask = new float[nr]; for (int i = 0; i < nr; i++) { float d = 99f; for (int j = i; j >= 0 && R.s[i] - R.s[j] < 14f; j--) if (free[j] < 0.5f || !R.joined[j]) { d = Mathf.Min(d, R.s[i] - R.s[j]); break; } for (int j = i; j < nr && R.s[j] - R.s[i] < 14f; j++) if (free[j] < 0.5f || !R.joined[j]) { d = Mathf.Min(d, R.s[j] - R.s[i]); break; } R.mask[i] = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(4f, 11f, Mathf.Min(d, Mathf.Min(R.s[i] - R.s[0] , R.s[nr - 1] - R.s[i])))); if (i > 0) { len += R.s[i] - R.s[i - 1]; held += (R.s[i] - R.s[i - 1]) * R.mask[i]; } }
            }
            // the verge's own ground: its picture by the metre
            float tile = 13f, ux = 0f, uz = 0f; { var m = verges[0].sharedMesh; var v = m.vertices; var uv = m.uv; int a = 0, b = 0; float far = 0f; for (int i = 1; i < v.Length; i++) if (Mathf.Abs(v[i].x - v[0].x) > far) { far = Mathf.Abs(v[i].x - v[0].x); b = i; } tile = (v[b].x - v[a].x) / (uv[b].x - uv[a].x); ux = v[a].x - uv[a].x * tile; uz = v[a].z - uv[a].y * tile; }
            if (!AssetDatabase.IsValidFolder("Assets/PSXRacing/Resources/StageShoulders")) AssetDatabase.CreateFolder("Assets/PSXRacing/Resources", "StageShoulders");
            string file = Dir + "/" + id + ".asset"; var asset = ScriptableObject.CreateInstance<StageShoulders>(); AssetDatabase.CreateAsset(asset, file); int tb = 0, ta = 0, got = 0; float low = 0f; string warn = "";
            for (int k = 0; k < 2; k++) Do(strips[k], rails[k], null, true);
            foreach (var f in verges) Do(f, rails[0], rails[1], false);
            void Do(MeshFilter f, Rail A, Rail B, bool strip)
            {
                var src = f.sharedMesh; var cut = Cut(src, f.transform.localToWorldMatrix, A, B, strip, tile, ux, uz, ref low, ref warn); tb += src.triangles.Length / 3; if (cut == null) return; got++;
                foreach (var made in cut) { for (int q = 0; q < made.subMeshCount; q++) ta += (int)made.GetIndexCount(q) / 3; made.name = "SH_" + src.name; AssetDatabase.AddObjectToAsset(made, asset); from.Add(src.name); to.Add(made); }
            }
            asset.from = from.ToArray(); asset.to = to.ToArray(); EditorUtility.SetDirty(asset); AssetDatabase.SaveAssets(); Object.DestroyImmediate(root);
            sb.AppendLine($"{id}: {got} of {verges.Count + 2} meshes in {to.Count} pieces, free shoulder {held:0} of {len:0} m, deepest {low * 100f:0} cm, {tb} -> {ta} triangles, ground tile {tile:0.00} m, gravel tile {rails[0].kTile:0.00} m, {others} other parts beside the road, file {new FileInfo(file).Length / 1048576f:0.0} MB{warn}; held level by " + string.Join(", ", System.Linq.Enumerable.Select(System.Linq.Enumerable.Take(System.Linq.Enumerable.OrderByDescending(blocks, x => x.Value), 7), x => x.Key + " " + x.Value)));
        }

        struct V { public Vector3 p, n; public Color c; public Vector2 uv; public float e, s; public sbyte rail; }

        static List<Mesh> Cut(Mesh src, Matrix4x4 xf, Rail A, Rail B, bool strip, float tile, float ux, float uz, ref float low, ref string warn)
        {
            var p = src.vertices; var n = src.normals; var uv = src.uv; var col = src.colors; bool hasN = n.Length == p.Length, hasC = col.Length == p.Length; var tri0 = src.triangles; if (!xf.isIdentity) { warn += "; " + src.name + " is not at the origin"; return null; }
            var v = new List<V>(p.Length * 2);
            V Place(V q) { if (strip) return q; q.rail = -1; q.e = 99f; if (A.At(q.p, out float e, out float s)) { q.rail = 0; q.e = e; q.s = s; } if (B.At(q.p, out e, out s) && Mathf.Abs(e) < Mathf.Abs(q.e)) { q.rail = 1; q.e = e; q.s = s; } return q; }
            for (int i = 0; i < p.Length; i++) v.Add(Place(new V { p = p[i], n = hasN ? n[i] : Vector3.up, c = hasC ? col[i] : Color.white, uv = uv[i], e = strip ? uv[i].y * Strip : 99f, s = strip ? uv[i].x * A.kTile : 0f, rail = (sbyte)(strip ? 0 : -1) }));
            Rail Ra(int k) => k == 0 ? A : B; var tri = new List<int>(tri0);
            // same place = same corner for the cuts (the rows' corners repeat at the chunk's own seams only)
            V Mix(V a, V b, float t) { var q = new V { p = Vector3.Lerp(a.p, b.p, t), n = Vector3.Lerp(a.n, b.n, t).normalized, c = Color.Lerp(a.c, b.c, t), uv = Vector2.Lerp(a.uv, b.uv, t), e = Mathf.Lerp(a.e, b.e, t), s = Mathf.Lerp(a.s, b.s, t), rail = a.rail }; return Place(q); }
            bool Near(int a, int b) { for (int k = 0; k <= 4; k++) { float e, s; var q = Vector3.Lerp(v[a].p, v[b].p, k * 0.25f); if (strip) return true; if (A.At(q, out e, out s) && e < Reach && e > -0.5f && A.M(s) > 0f) return true; if (B.At(q, out e, out s) && e < Reach && e > -0.5f && B.M(s) > 0f) return true; } return false; }
            bool Live(int a, int b) => !strip || A.M(v[a].s) > 0f || A.M(v[b].s) > 0f || A.M((v[a].s + v[b].s) * 0.5f) > 0f;
            for (int pass = 0; pass < 7; pass++)
            {
                var mid = new Dictionary<long, int>(); var next = new List<int>(tri.Count * 2); bool any = false;
                int Mid(int a, int b) { long k = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a; if (mid.TryGetValue(k, out int m)) return m; m = -1; float fine = strip && v[a].e < 0.01f && v[b].e < 0.01f ? 0.45f : Fine; if ((v[a].p - v[b].p).sqrMagnitude > fine * fine && Live(a, b) && Near(a, b)) { m = v.Count; v.Add(a < b ? Mix(v[a], v[b], 0.5f) : Mix(v[b], v[a], 0.5f)); any = true; } mid[k] = m; return m; }
                for (int q = 0; q < tri.Count; q += 3)
                {
                    int a = tri[q], b = tri[q + 1], c = tri[q + 2], x = Mid(a, b), y = Mid(b, c), z = Mid(c, a); int cnt = (x >= 0 ? 1 : 0) + (y >= 0 ? 1 : 0) + (z >= 0 ? 1 : 0);
                    if (cnt == 0) { next.Add(a); next.Add(b); next.Add(c); continue; }
                    if (cnt == 3) { next.AddRange(new[] { a, x, z, x, b, y, z, y, c, x, y, z }); continue; }
                    while (cnt == 1 ? x < 0 : z >= 0) { int t = a; a = b; b = c; c = t; t = x; x = y; y = z; z = t; }      // (turned: one cut lies on ab, two on ab and bc)
                    if (cnt == 1) next.AddRange(new[] { a, x, c, x, b, c });
                    else if ((v[a].p - v[y].p).sqrMagnitude < (v[x].p - v[c].p).sqrMagnitude) next.AddRange(new[] { x, b, y, a, x, y, a, y, c }); else next.AddRange(new[] { x, b, y, a, x, c, x, y, c });
                }
                tri = next; if (!any) break;
            }
            // the gravel's outer line: every triangle it crosses is cut on it
            var f = new List<float>(v.Count); float F(V q) { if (q.rail < 0 || q.e > Reach) return 1f; float g = q.e - Ra(q.rail).Border(q.s); return Mathf.Abs(g) < 0.04f ? 0f : g; }
            for (int i = 0; i < v.Count; i++) f.Add(F(v[i]));
            var cut = new Dictionary<long, int>(); int On(int a, int b) { long k = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a; if (cut.TryGetValue(k, out int m)) return m; int lo = a < b ? a : b, hi = a < b ? b : a; m = v.Count; v.Add(Mix(v[lo], v[hi], f[lo] / (f[lo] - f[hi]))); f.Add(0f); cut[k] = m; return m; }
            var gravel = new List<int>(); var ground = new List<int>();
            void Out(int a, int b, int c) { float g = f[a] + f[b] + f[c]; if (g == 0f) { var o = new V { p = (v[a].p + v[b].p + v[c].p) / 3f, e = (v[a].e + v[b].e + v[c].e) / 3f, s = (v[a].s + v[b].s + v[c].s) / 3f, rail = v[a].rail }; g = o.rail >= 0 && o.e < Ra(o.rail).Border(o.s) ? -1f : 1f; } var l = g < 0f ? gravel : ground; l.Add(a); l.Add(b); l.Add(c); }
            for (int q = 0; q < tri.Count; q += 3)
            {
                int a = tri[q], b = tri[q + 1], c = tri[q + 2]; for (int k = 0; k < 3 && !(f[a] * f[b] < 0f && f[a] * f[c] <= 0f && (f[a] * f[c] < 0f || f[c] == 0f)); k++) { int t = a; a = b; b = c; c = t; }
                bool ab = f[a] * f[b] < 0f, ac = f[a] * f[c] < 0f, bc = f[b] * f[c] < 0f; if (!ab && !ac && !bc) { Out(a, b, c); continue; }
                if (ab && ac) { int x = On(a, b), y = On(a, c); Out(a, x, y); Out(x, b, c); Out(x, c, y); }
                else { while (!(f[a] * f[b] < 0f)) { int t = a; a = b; b = c; c = t; } int x = On(a, b); if (f[c] == 0f) { Out(a, x, c); Out(x, b, c); } else { Out(a, b, c); } }
            }
            if (gravel.Count == 0) return null; if (strip == false) { bool touch = false; foreach (var q in v) if (q.rail >= 0 && q.e < Reach && Ra(q.rail).Sink(q.e, q.s) != 0f) { touch = true; break; } if (!touch) return null; }
            // down with it; the light's normals turned by as much as the faces turned
            var np = new Vector3[v.Count]; for (int i = 0; i < np.Length; i++) { var q = v[i]; float d = q.rail >= 0 && q.e > -0.5f ? Ra(q.rail).Sink(Mathf.Max(0f, q.e), q.s) : 0f; if (d > low) low = d; np[i] = q.p + Vector3.down * d; if (strip && q.e < 0.01f && d > 0f) { int near = 0; np[i] += Outw(A, q.s, ref near) * A.Ragged(q.s); } }
            var place = new Dictionary<Vector3, int>(); var id = new int[v.Count]; for (int i = 0; i < id.Length; i++) { if (!place.TryGetValue(v[i].p, out int k)) place[v[i].p] = k = i; id[i] = k; } var n0 = new Vector3[v.Count]; var n1 = new Vector3[v.Count];
            foreach (var l in new[] { gravel, ground }) for (int q = 0; q < l.Count; q += 3) { int a = l[q], b = l[q + 1], c = l[q + 2]; Vector3 w0 = Vector3.Cross(v[b].p - v[a].p, v[c].p - v[a].p), w1 = Vector3.Cross(np[b] - np[a], np[c] - np[a]); foreach (int i in new[] { a, b, c }) { n0[id[i]] += w0; n1[id[i]] += w1; } }
            var op = new List<Vector3>(); var on = new List<Vector3>(); var oc = new List<Color>(); var ou = new List<Vector2>(); var parts = new[] { new List<int>(), new List<int>(), new List<int>() };
            int Put(Vector3 at, Vector3 nn, Color c, Vector2 u) { op.Add(at); on.Add(nn); oc.Add(c); ou.Add(u); return op.Count - 1; }
            for (int k = 0; k < 2; k++)
            {
                var map = new Dictionary<int, int>(); var l = k == 0 ? gravel : ground;
                foreach (int i in l)
                {
                    if (!map.TryGetValue(i, out int o)) { var q = v[i]; var nn = (q.n + (n1[id[i]].normalized - n0[id[i]].normalized)).normalized; var kt = q.rail >= 0 ? Ra(q.rail).kTile : 1f; var u = k == 0 && q.rail >= 0 ? new Vector2(q.s / kt, 1f - (Ra(q.rail).Border(q.s) - q.e) / Strip) : !strip ? q.uv : new Vector2((q.p.x - ux) / tile, (q.p.z - uz) / tile);      // (v 1 = the gravel's outer line: the shader's grass creeps in from there)
                        var col1 = q.c; if (k == 0 && q.rail >= 0) col1.r *= Mathf.Lerp(1f, Mathf.Lerp(0.45f, 1f, Mathf.InverseLerp(0f, 0.45f, q.e)), Ra(q.rail).M(q.s)); map[i] = o = Put(np[i], nn, col1, u); }      // (r: the sky it sees; less of it under the asphalt's edge)
                    parts[k].Add(o);
                }
            }
            if (strip)
            {   // the asphalt's side: from its edge down past the gravel
                var rim = new List<int>(); for (int i = 0; i < v.Count; i++) if (v[i].e < 0.001f) rim.Add(i); rim.Sort((a, b) => v[a].s.CompareTo(v[b].s)); bool left = A.left; int prevT = -1, prevB = -1; float ps = 0f; int hint = 0;
                foreach (int i in rim)
                {
                    float d = A.Sink(0f, v[i].s); var o = Outw(A, v[i].s, ref hint); if (A.M(v[i].s) <= 0f) { prevT = -1; continue; }
                    var c = v[i].c * 0.72f; c.a = v[i].c.a; float along = v[i].s / 12.192f; var nn = (o + Vector3.up * 0.45f).normalized; int t = Put(v[i].p, nn, v[i].c, new Vector2(left ? 0.004f : 0.996f, along)), b = Put(np[i] + Vector3.down * 0.03f + o * 0.012f, nn, c, new Vector2(left ? 0.012f : 0.988f, along));
                    if (prevT >= 0 && v[i].s - ps < 6f) { if (Vector3.Dot(Vector3.Cross(op[prevB] - op[prevT], op[t] - op[prevT]), o) > 0f) parts[2].AddRange(new[] { prevT, prevB, t, t, prevB, b }); else parts[2].AddRange(new[] { prevT, t, prevB, t, b, prevB }); }
                    prevT = t; prevB = b; ps = v[i].s;
                }
            }
            // in pieces of 128 m: what is behind the car is not drawn
            var cells = new Dictionary<Vector2Int, List<int>[]>(); for (int k = 0; k < 3; k++) for (int q = 0; q < parts[k].Count; q += 3)
            {
                var c = (op[parts[k][q]] + op[parts[k][q + 1]] + op[parts[k][q + 2]]) / (3f * Tile); var at = new Vector2Int(Mathf.FloorToInt(c.x), Mathf.FloorToInt(c.z)); if (!cells.TryGetValue(at, out var l)) cells[at] = l = new[] { new List<int>(), new List<int>(), new List<int>() };
                l[k].Add(parts[k][q]); l[k].Add(parts[k][q + 1]); l[k].Add(parts[k][q + 2]);
            }
            var all = new List<Mesh>(); foreach (var l in cells.Values)
            {
                var map = new Dictionary<int, int>(); var vp = new List<Vector3>(); var vn = new List<Vector3>(); var vc = new List<Color32>(); var vu = new List<Vector2>(); int My(int i) { if (map.TryGetValue(i, out int o)) return o; map[i] = o = vp.Count; vp.Add(op[i]); vn.Add(on[i]); vc.Add(oc[i]); vu.Add(ou[i]); return o; }
                for (int k = 0; k < 3; k++) for (int i = 0; i < l[k].Count; i++) l[k][i] = My(l[k][i]);
                var m = new Mesh { indexFormat = vp.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 }; m.SetVertices(vp); m.SetNormals(vn); if (hasC) m.SetColors(vc); m.SetUVs(0, vu); m.subMeshCount = strip ? 3 : 2; for (int k = 0; k < m.subMeshCount; k++) m.SetTriangles(l[k], k, false); m.RecalculateBounds(); all.Add(m);
            }
            return all;
        }
        static Vector3 Outw(Rail R, float s, ref int hint) { int lo = 0, hi = R.s.Count - 1; while (hi - lo > 1) { int m = (lo + hi) / 2; if (R.s[m] <= s) lo = m; else hi = m; } var o = Vector3.Lerp(R.outp[lo] - R.inn[lo], R.outp[hi] - R.inn[hi], Mathf.InverseLerp(R.s[lo], R.s[hi], s)); o.y = 0f; return o.normalized; }
    }
}
