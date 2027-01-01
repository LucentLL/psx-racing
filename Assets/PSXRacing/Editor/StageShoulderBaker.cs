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
        const float Strip = 0.9f, Reach = 2.7f, Fine = 1.1f, Tile = 128f, MaxB = 1.75f;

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
            readonly Dictionary<long, List<int>> grid = new Dictionary<long, List<int>>(); const float C = 8f; public float[] mask, bend, wide; public float kTile, seed, across = 7f; public bool left; public readonly List<(float s, Color c)> verge = new List<(float s, Color c)>();
            public Color Verge(float al, Color d) { if (verge.Count == 0) return d; int lo = 0, hi = verge.Count - 1; while (hi - lo > 1) { int m = (lo + hi) / 2; if (verge[m].s <= al) lo = m; else hi = m; } return Mathf.Abs(verge[lo].s - al) < Mathf.Abs(verge[hi].s - al) ? verge[lo].c : verge[hi].c; }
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
            // (every line that depends on the metres along only: once every 5 cm, then read)
            const float Step = 0.05f; float[] tM, tBend, tWide, tRim, tEven, tLoose, tBorder, tH; float t0;
            float Read(float[] a, float al) { float u = Mathf.Max(0f, (al - t0) / Step); int i = (int)u; if (i > a.Length - 2) return a[a.Length - 1]; return a[i] + (a[i + 1] - a[i]) * (u - i); }
            public void Tables()
            {
                t0 = s[0]; int n = Mathf.CeilToInt((s[s.Count - 1] - t0) / Step) + 3; float[] Of(System.Func<float, float> F) { var a = new float[n]; for (int i = 0; i < n; i++) a[i] = F(t0 + i * Step); return a; }
                var m = Of(q => Look(mask, q)); var b = Of(q => Look(bend, q)); var w = Of(q => Look(wide, q)); tM = m; tBend = b; tWide = w; tRim = Of(Rim0); { int k = Mathf.RoundToInt(2.5f / Step), cnt = tRim.Length; tEven = new float[cnt]; double sum = 0; for (int i = 0; i < Mathf.Min(k, cnt); i++) sum += tRim[i]; int inside = Mathf.Min(k, cnt); for (int i = 0; i < cnt; i++) { if (i + k < cnt) { sum += tRim[i + k]; inside++; } if (i - k - 1 >= 0) { sum -= tRim[i - k - 1]; inside--; } tEven[i] = (float)(sum / Mathf.Max(1, inside)); } } tLoose = Of(Loose0); tBorder = Of(Border0); tH = Of(H0);
            }
            public float M(float al) => Read(tM, al);
            public float Bend(float al) => Read(tBend, al);
            public float Rim(float al) => Read(tRim, al);
            public float Loose(float al) => Read(tLoose, al);
            public float Border(float al) => Read(tBorder, al);
            /// <summary>How far out the ground beside the road can be lowered, metres past the asphalt.</summary>
            public float Wide(float al) => Read(tWide, al);
            float N(float x, float k) => Mathf.PerlinNoise(x + seed, k) * 2f - 1f;
            /// <summary>Where the asphalt breaks off, metres past the painted line: 4 to 18 inches, with bites out of it.</summary>
            float Rim0(float al)
            {
                float m = M(al); if (m <= 0f) return 0f;
                float w = 0.27f + 0.20f * N(al / 7.3f, 91.7f) + 0.22f * N(al / 1.9f, 95.3f) + 0.20f * N(al / 0.8f, 99.1f) - 0.22f * Mathf.Clamp01(N(al / 2.7f, 103.9f) * 4f - 1.2f);
                return m * Mathf.Clamp(w, 0.09f, 0.46f);
            }
            /// <summary>How much gravel lies at a place, 0 (grass or leaves up to the asphalt) to 1: in stretches, outside of bends (thrown there) and inside (tires cut the corner).</summary>
            float Patch(float al) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.02f, 0.38f, N(al / 47f, 3.1f) + 0.45f * N(al / 17f, 9.7f) + 0.8f * Mathf.Abs(Bend(al)) + 0.10f));
            /// <summary>How far the dirt is worn into the grass from the asphalt on, metres: uneven, in places nothing.</summary>
            public float Dirt(float al) => Mathf.Clamp(0.40f + 0.6f * Mathf.Max(0f, -Bend(al)) + 0.46f * N(al / 11f, 131.3f) + 0.36f * N(al / 3.7f, 137.9f) + 0.22f * N(al / 1.2f, 141.1f), 0.01f, 0.75f);
            /// <summary>The gravel's outer line before it is held to the asphalt and to the verge (its picture runs in from here).</summary>
            float Loose0(float al)
            {
                float b = Mathf.Lerp(0.46f + 0.50f * N(al / 5.3f, 15.7f) + 0.12f * N(al / 0.9f, 35.1f) + 0.5f * Mathf.Max(0f, -Bend(al)), 0.95f + 0.60f * N(al / 23f, 27.9f) + 0.30f * Bend(al), Patch(al)) + 0.12f * N(al / 2.9f, 21.3f) + 0.05f * N(al / 1.1f, 33.7f);
                return Mathf.Lerp(Strip, b, M(al));
            }
            float Border0(float al) => Mathf.Lerp(Strip, Mathf.Clamp(Loose(al), Rim(al) + 0.012f, Mathf.Max(Strip * 0.98f, Mathf.Min(Wide(al) - 0.2f, MaxB))), M(al));
            /// <summary>How far the ground beside the asphalt lies under the level it had: 2 to 5 inches, changing slowly along the road, a little rough, gone where the verge ends.</summary>
            public float Low(float e, float al, float bumps = 1f)
            {
                float m = M(al), w = Wide(al); if (m <= 0f || e >= w) return 0f; float b = Border(al), x = Mathf.Max(0f, e - Rim(al));
                float h = Read(tH, al);
                float rough = 0.018f * N(al / 1.7f, 63.1f + e * 1.3f) + 0.010f * N(al / 0.8f, 71.7f + e * 2.1f), rut = 0.020f * Mathf.Exp(-(x - 0.22f) * (x - 0.22f) / 0.03f) * Mathf.Clamp01(N(al / 15f, 83.3f) + 0.35f); rough *= bumps; rut *= bumps;
                float outw = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(Mathf.Min(Mathf.Clamp(b, 0.55f, 1.5f), w * 0.5f), w, e));
                float sod = w - b > 0.6f && e > b + 0.3f ? 0.05f * Mathf.Clamp01(N(al / 23f, 117.3f) * 1.1f + 0.35f) * Mathf.Sin(Mathf.PI * Mathf.Clamp01(Mathf.InverseLerp(b + 0.3f, w, e))) : 0f;
                return m * Mathf.Clamp(h + rough + rut, 0.050f, 0.127f) * outw - m * sod;
            }
            float H0(float al) => Mathf.Clamp(0.092f + 0.075f * N(al / 61f, 41.1f) + 0.050f * N(al / 17f, 57.9f) + 0.015f * Bend(al), 0.050f, 0.132f);
            /// <summary>The drawn ground: under the asphalt's broken edge at once.</summary>
            public float Sink(float e, float al) => e < Rim(al) - 0.001f ? 0f : Low(e, al);
            /// <summary>What the wheels stand on: the same, over a foot instead of a face (a wheel's ray would strike an upright one).</summary>
            /// <summary>Its line is the broken edge evened out over 5 m, and its roughness a third as far as the strip goes: the drawn bites, a hand deep along
            /// the road within a foot or two, were kerbs across the wheel's way (Little Switzerland 6,137 m, 60 mph: thrown up at 1.7 m/s).</summary>
            public float Solid(float e, float al) { float q = Read(tEven, al); return Low(Mathf.Max(e, q), al, Mathf.Lerp(0.3f, 1f, Mathf.InverseLerp(0.6f, 0.9f, e))) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(q - 0.05f, q + 0.27f, e)); }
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
            foreach (var R in rails) R.Tables(); var clock = System.Diagnostics.Stopwatch.StartNew(); void Tick(string w) => Debug.Log("[Shoulders] " + id + " " + w + " after " + (clock.ElapsedMilliseconds / 1000f).ToString("0.0") + " s");
            // the verge's own ground: its picture by the metre
            float tile = 13f, ux = 0f, uz = 0f; { var m = verges[0].sharedMesh; var v = m.vertices; var uv = m.uv; int a = 0, b = 0; float far = 0f; for (int i = 1; i < v.Length; i++) if (Mathf.Abs(v[i].x - v[0].x) > far) { far = Mathf.Abs(v[i].x - v[0].x); b = i; } tile = (v[b].x - v[a].x) / (uv[b].x - uv[a].x); ux = v[a].x - uv[a].x * tile; uz = v[a].z - uv[a].y * tile; }
            foreach (var f in verges) { var m = f.sharedMesh; var v = m.vertices; var c = m.colors; if (c.Length != v.Length) continue; for (int i = 0; i < v.Length; i++) for (int k = 0; k < 2; k++) if (rails[k].At(v[i], out float e, out float al) && Mathf.Abs(e - Strip) < 0.08f) rails[k].verge.Add((al, c[i])); }
            foreach (var R in rails) R.verge.Sort((a, b) => a.s.CompareTo(b.s));
            if (rails[0].inn.Count == rails[1].inn.Count) { float w = 0f; for (int i = 0; i < rails[0].inn.Count; i++) w += (rails[0].inn[i] - rails[1].inn[i]).magnitude; w /= rails[0].inn.Count; if (w > 4f && w < 14f) rails[0].across = rails[1].across = w; }
            var dips = new SortedDictionary<int, byte>(); foreach (var R in rails) for (int i = 0; i + 1 < R.s.Count; i++) { if (!R.joined[i]) continue; Vector3 o = (R.outp[i] - R.inn[i]); o.y = 0f; o.Normalize(); float L1 = R.s[i + 1] - R.s[i]; for (float t = 0f; t < L1; t += 0.24f) for (float e = 0.06f; e < Reach; e += 0.24f) { float d = R.Low(e, R.s[i] + t); if (d < 0.004f) continue; var p = Vector3.Lerp(R.inn[i], R.inn[i + 1], t / L1) + o * e; int key = StageShoulders.Cell(p.x, p.z); byte b = (byte)Mathf.Clamp(Mathf.RoundToInt(d * 1000f), 0, 255); if (!dips.TryGetValue(key, out byte was) || was < b) dips[key] = b; } }
            if (!AssetDatabase.IsValidFolder("Assets/PSXRacing/Resources/StageShoulders")) AssetDatabase.CreateFolder("Assets/PSXRacing/Resources", "StageShoulders");
            string file = Dir + "/" + id + ".asset"; var asset = ScriptableObject.CreateInstance<StageShoulders>(); AssetDatabase.CreateAsset(asset, file); int tb = 0, ta = 0, got = 0; float low = 0f; string warn = "";
            var kinds = new SortedDictionary<string, (long t, long v)>(); Tick("ready"); for (int k = 0; k < 2; k++) { Do(strips[k], rails[k], null, true); Tick("strip " + k); }
            foreach (var f in verges) Do(f, rails[0], rails[1], false); Tick("verges");
            void Do(MeshFilter f, Rail A, Rail B, bool strip)
            {
                var src = f.sharedMesh; var cut = Cut(src, f.transform.localToWorldMatrix, A, B, strip, tile, ux, uz, ref low, ref warn); if (strip) Tick("cut " + cut?.Count); tb += src.triangles.Length / 3; if (cut == null) return; got++;
                foreach (var made in cut) { string kd = made.name; kinds.TryGetValue(kd, out var kc); long ti = 0; for (int q = 0; q < made.subMeshCount; q++) ti += made.GetIndexCount(q) / 3; kinds[kd] = (kc.t + ti, kc.v + made.vertexCount); if (!made.name.StartsWith("SC")) for (int q = 0; q < made.subMeshCount; q++) ta += (int)made.GetIndexCount(q) / 3; made.name = made.name + "_" + src.name; AssetDatabase.AddObjectToAsset(made, asset); from.Add(src.name); to.Add(made); }
            }
            asset.from = from.ToArray(); asset.to = to.ToArray(); asset.dipAt = System.Linq.Enumerable.ToArray(dips.Keys); asset.dip = System.Linq.Enumerable.ToArray(dips.Values); EditorUtility.SetDirty(asset); AssetDatabase.SaveAssets(); Object.DestroyImmediate(root);
            var high = new List<float>(); foreach (var R in rails) for (float a = R.s[0]; a < R.s[R.s.Count - 1]; a += 0.5f) if (R.M(a) > 0.99f) high.Add(R.Low(R.Rim(a) + 0.001f, a) / 0.0254f); high.Sort(); string Hq(float q) => high.Count > 0 ? high[Mathf.Min(high.Count - 1, (int)(q * high.Count))].ToString("0.0") : "-";
            sb.AppendLine($"{id}: the asphalt's edge stands {Hq(0f)} to {Hq(1f)} in over the ground (one in twenty under {Hq(0.05f)}, half under {Hq(0.5f)}, one in twenty over {Hq(0.95f)}); "); sb.AppendLine($"{id}: {got} of {verges.Count + 2} meshes in {to.Count} pieces, free shoulder {held:0} of {len:0} m, deepest {low * 100f:0} cm, {tb} -> {ta} triangles, ground tile {tile:0.00} m, gravel tile {rails[0].kTile:0.00} m, {others} other parts beside the road, file {new FileInfo(file).Length / 1048576f:0.0} MB{warn}; " + string.Join(", ", System.Linq.Enumerable.Select(kinds, x => $"{x.Key} {x.Value.t / 1000} k triangles {x.Value.v / 1000} k corners")) + "; held level by " + string.Join(", ", System.Linq.Enumerable.Select(System.Linq.Enumerable.Take(System.Linq.Enumerable.OrderByDescending(blocks, x => x.Value), 7), x => x.Key + " " + x.Value)));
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
            bool Near(int a, int b) { for (int k = 0; k <= 4; k++) { float e, s; var q = Vector3.Lerp(v[a].p, v[b].p, k * 0.25f); if (strip) return true; if (A.At(q, out e, out s) && e < A.Wide(s) + 0.05f && e > -0.5f && A.M(s) > 0f) return true; if (B.At(q, out e, out s) && e < B.Wide(s) + 0.05f && e > -0.5f && B.M(s) > 0f) return true; } return false; }
            bool Live(int a, int b) => !strip || A.M(v[a].s) > 0f || A.M(v[b].s) > 0f || A.M((v[a].s + v[b].s) * 0.5f) > 0f;
            for (int pass = 0; pass < 7; pass++)
            {
                var mid = new Dictionary<long, int>(); var next = new List<int>(tri.Count * 2); bool any = false;
                int Mid(int a, int b) { long k = Pair(a, b); if (mid.TryGetValue(k, out int m)) return m; m = -1; float fine = strip && Mathf.Min(v[a].e, v[b].e) < 0.48f ? 0.30f : Fine; if ((v[a].p - v[b].p).sqrMagnitude > fine * fine && Live(a, b) && Near(a, b)) { m = v.Count; v.Add(a < b ? Mix(v[a], v[b], 0.5f) : Mix(v[b], v[a], 0.5f)); any = true; } mid[k] = m; return m; }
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
            var solid = strip ? new List<int>(tri) : null; int before = v.Count;
            // the gravel's outer line: every triangle it crosses is cut on it; then the asphalt's broken edge the same way
            void Split(List<int> src3, System.Func<V, float> F, List<int> under, List<int> over)
            {
                var f = new List<float>(v.Count); for (int i = 0; i < v.Count; i++) f.Add(F(v[i]));
                var cut = new Dictionary<long, int>(); int On(int a, int b) { long k = Pair(a, b); if (cut.TryGetValue(k, out int m)) return m; int lo = a < b ? a : b, hi = a < b ? b : a; m = v.Count; v.Add(Mix(v[lo], v[hi], f[lo] / (f[lo] - f[hi]))); f.Add(0f); cut[k] = m; return m; }
                void Out(int a, int b, int c) { float g = f[a] + f[b] + f[c]; if (g == 0f) g = F(new V { p = (v[a].p + v[b].p + v[c].p) / 3f, e = (v[a].e + v[b].e + v[c].e) / 3f, s = (v[a].s + v[b].s + v[c].s) / 3f, rail = v[a].rail }); var l = g < 0f ? under : over; l.Add(a); l.Add(b); l.Add(c); }
                for (int q = 0; q < src3.Count; q += 3)
                {
                    int a = src3[q], b = src3[q + 1], c = src3[q + 2]; bool ab = f[a] * f[b] < 0f, bc = f[b] * f[c] < 0f, ca = f[c] * f[a] < 0f; int cnt = (ab ? 1 : 0) + (bc ? 1 : 0) + (ca ? 1 : 0); if (cnt == 0) { Out(a, b, c); continue; }
                    // turned: one cut lies on ab (c is on the line), two on ab and ca (a is alone on its side)
                    while (cnt == 1 ? !ab : bc) { int t = a; a = b; b = c; c = t; bool u = ab; ab = bc; bc = ca; ca = u; }
                    int x = On(a, b); if (cnt == 1) { Out(a, x, c); Out(x, b, c); continue; }
                    int y = On(a, c); Out(a, x, y); Out(x, b, c); Out(x, c, y);
                }
            }
            var gravel = new List<int>(); var ground = new List<int>(); var tar = new List<int>();
            Split(tri, q => { if (q.rail < 0 || q.e > Reach) return 1f; float g = q.e - Ra(q.rail).Border(q.s); return Mathf.Abs(g) < 0.03f ? 0f : g; }, gravel, ground);
            float Tar(V q) { float g = q.e - A.Rim(q.s); return Mathf.Abs(g) < 0.02f ? 0f : g; }
            if (strip) { var g2 = new List<int>(); var g3 = new List<int>(); Split(gravel, Tar, tar, g2); Split(ground, Tar, tar, g3); gravel = g2; ground = g3; }
            float Edge(V q) => strip && A.M(q.s) > 0f && Tar(q) == 0f ? Mathf.Max(q.e, A.Rim(q.s)) : q.e;
            if (gravel.Count == 0 && !strip) return null; if (strip == false) { bool touch = false; foreach (var q in v) if (q.rail >= 0 && q.e < Reach && Ra(q.rail).Sink(q.e, q.s) != 0f) { touch = true; break; } if (!touch) return null; }
            // down with it; the light's normals turned by as much as the faces turned
            var np = new Vector3[v.Count]; for (int i = 0; i < np.Length; i++) { var q = v[i]; float d = q.rail >= 0 && q.e > -0.5f ? Ra(q.rail).Sink(Mathf.Max(0f, Edge(q)), q.s) : 0f; if (d > low) low = d; np[i] = q.p + Vector3.down * d; }
            var place = new Dictionary<Vector3, int>(); var id = new int[v.Count]; for (int i = 0; i < id.Length; i++) { if (!place.TryGetValue(v[i].p, out int k)) place[v[i].p] = k = i; id[i] = k; } var n0 = new Vector3[v.Count]; var n1 = new Vector3[v.Count];
            foreach (var l in new[] { gravel, ground }) for (int q = 0; q < l.Count; q += 3) { int a = l[q], b = l[q + 1], c = l[q + 2]; Vector3 w0 = Vector3.Cross(v[b].p - v[a].p, v[c].p - v[a].p), w1 = Vector3.Cross(np[b] - np[a], np[c] - np[a]); foreach (int i in new[] { a, b, c }) { n0[id[i]] += w0; n1[id[i]] += w1; } }
            var op = new List<Vector3>(); var on = new List<Vector3>(); var oc = new List<Color>(); var ou = new List<Vector2>(); var parts = new[] { new List<int>(), new List<int>(), new List<int>() };      // 0 gravel, 1 ground, 2 asphalt
            int Put(Vector3 at, Vector3 nn, Color c, Vector2 u) { op.Add(at); on.Add(nn); oc.Add(c); ou.Add(u); return op.Count - 1; }
            for (int k = 0; k < 2; k++)
            {
                var map = new Dictionary<int, int>(); var l = k == 0 ? gravel : ground;
                foreach (int i in l)
                {
                    if (!map.TryGetValue(i, out int o)) { var q = v[i]; var nn = (q.n + (n1[id[i]].normalized - n0[id[i]].normalized)).normalized; var kt = q.rail >= 0 ? Ra(q.rail).kTile : 1f; var u = k == 0 && q.rail >= 0 ? new Vector2(q.s / kt, 1f - (Ra(q.rail).Loose(q.s) - q.e) / Strip) : !strip ? q.uv : new Vector2((q.p.x - ux) / tile, (q.p.z - uz) / tile);      // (v 1 = the gravel's outer line: the shader's grass creeps in from there)
                        var col1 = q.c; if (q.rail >= 0) { var R = Ra(q.rail); if (strip && k == 1) col1 = Color.Lerp(col1, R.Verge(q.s, col1), 1f); float past = Mathf.Max(0f, Edge(q) - R.Rim(q.s)), mk = R.M(q.s); col1.r *= Mathf.Lerp(1f, Mathf.Lerp(0.50f, 1f, Mathf.InverseLerp(0f, 0.34f, past)), mk);
                            if (strip || k == 0) { col1.b = Mathf.Lerp(1f, Mathf.Lerp(0.42f, 1f, Mathf.SmoothStep(0f, 1f, past / 0.26f)), mk); col1.g = k == 0 ? 1f : Mathf.Lerp(1f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 1.15f, past / R.Dirt(q.s))), mk); } } map[i] = o = Put(np[i], nn, col1, u); }      // (r: the sky it sees; less of it under the asphalt's edge)
                    parts[k].Add(o);
                }
            }
            if (strip)
            {   // the asphalt past the painted line, and its side where it breaks off (its picture from the middle of the lane: no line there)
                float su = A.left ? -1f : 1f; Vector2 U(float e, float al) => new Vector2(0.25f + su * e / A.across, al / 12.192f); var map = new Dictionary<int, int>(); var upper = new Dictionary<int, int>(); var lower = new Dictionary<int, int>(); int hint = 0;
                foreach (int i in tar) { if (!map.TryGetValue(i, out int o)) map[i] = o = Put(v[i].p + (Tar(v[i]) == 0f ? Vector3.down * 0.006f : Vector3.zero), v[i].n, v[i].c, U(v[i].e, v[i].s)); parts[2].Add(o); }
                for (int q = 0; q < tar.Count; q += 3) for (int k = 0; k < 3; k++)
                {
                    int a = tar[q + k], b = tar[q + (k + 1) % 3]; if (Tar(v[a]) != 0f || Tar(v[b]) != 0f || Tar(v[tar[q + (k + 2) % 3]]) >= 0f) continue; var o = Outw(A, v[a].s, ref hint); var nn = (o * 0.5f + Vector3.up * 0.87f).normalized;      // (broken asphalt: the road's own gray and stones, a little darker; standing upright it was plain black)
                    int T(int i) { if (!upper.TryGetValue(i, out int m)) upper[i] = m = Put(v[i].p + Vector3.down * 0.006f, nn, v[i].c, U(v[i].e, v[i].s)); return m; } int B1(int i) { if (lower.TryGetValue(i, out int m)) return m; var c = v[i].c; c.r *= 0.85f; float d = A.Sink(Edge(v[i]), v[i].s) + 0.03f; return lower[i] = Put(v[i].p + Vector3.down * d + o * 0.012f, nn, c, U(v[i].e + d, v[i].s)); }
                    int ta = T(a), tb1 = T(b), ba = B1(a), bb = B1(b); if (Vector3.Dot(Vector3.Cross(op[tb1] - op[ta], op[ba] - op[ta]), o) > 0f) parts[2].AddRange(new[] { ta, tb1, ba, tb1, bb, ba }); else parts[2].AddRange(new[] { ta, ba, tb1, tb1, ba, bb });
                }
            }
            // the strip in pieces of 256 m, the verges in the pieces they had (128 m of everything was 600 draws where the old scene had 52: +4 ms, measured in play 12-31)
            float piece = strip ? Tile * 2f : 1e6f;
            var cells = new Dictionary<Vector2Int, List<int>[]>(); for (int k = 0; k < 3; k++) if (!strip || k != 1) for (int q = 0; q < parts[k].Count; q += 3)
            {
                var c = (op[parts[k][q]] + op[parts[k][q + 1]] + op[parts[k][q + 2]]) / (3f * piece); var at = new Vector2Int(Mathf.FloorToInt(c.x), Mathf.FloorToInt(c.z)); if (!strip) at = Vector2Int.zero; if (!cells.TryGetValue(at, out var l)) cells[at] = l = new[] { new List<int>(), new List<int>(), new List<int>() };
                l[k].Add(parts[k][q]); l[k].Add(parts[k][q + 1]); l[k].Add(parts[k][q + 2]);
            }
            var all = new List<Mesh>(); foreach (var l in cells.Values)
            {
                var map = new Dictionary<int, int>(); var vp = new List<Vector3>(); var vn = new List<Vector3>(); var vc = new List<Color32>(); var vu = new List<Vector2>(); int My(int i) { if (map.TryGetValue(i, out int o)) return o; map[i] = o = vp.Count; vp.Add(op[i]); vn.Add(on[i]); vc.Add(oc[i]); vu.Add(ou[i]); return o; }
                for (int k = 0; k < 3; k++) for (int i = 0; i < l[k].Count; i++) l[k][i] = My(l[k][i]);
                var m = new Mesh { indexFormat = vp.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 }; Fill(m, vp, vn, vc, vu); m.subMeshCount = 2; m.SetTriangles(l[0], 0, false); m.SetTriangles(l[strip ? 2 : 1], 1, false); m.RecalculateBounds(); m.name = strip ? "SK" : "SH"; all.Add(m);
            }
            if (strip)
            {   // the ground on the strip as pieces of their own (the live grass stands on what is called RoadEdge), and the solid under all of it
                void Piece(string name, List<int> t3, System.Func<int, Vector3> P1, bool bare)
                {
                    var by = new Dictionary<Vector2Int, List<int>>(); for (int q = 0; q < t3.Count; q += 3) { var c = (P1(t3[q]) + P1(t3[q + 1]) + P1(t3[q + 2])) / (3f * (bare ? Tile : piece)); var at = new Vector2Int(Mathf.FloorToInt(c.x), Mathf.FloorToInt(c.z)); if (!by.TryGetValue(at, out var l)) by[at] = l = new List<int>(); l.Add(t3[q]); l.Add(t3[q + 1]); l.Add(t3[q + 2]); }
                    foreach (var l in by.Values)
                    {
                        var map = new Dictionary<int, int>(); var vp = new List<Vector3>(); var vn = new List<Vector3>(); var vc = new List<Color32>(); var vu = new List<Vector2>(); var ix = new List<int>(l.Count); foreach (int i in l) { if (!map.TryGetValue(i, out int o)) { map[i] = o = vp.Count; vp.Add(P1(i)); if (!bare) { vn.Add(on[i]); vc.Add(oc[i]); vu.Add(ou[i]); } } ix.Add(o); }
                        var m = new Mesh { name = name, indexFormat = vp.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 }; if (bare) m.SetVertices(vp); else Fill(m, vp, vn, vc, vu); m.SetTriangles(ix, 0, false); m.RecalculateBounds(); all.Add(m);
                    }
                }
                Piece("SG", parts[1], i => op[i], false); Piece("SC", solid, i => v[i].p + Vector3.down * A.Solid(v[i].e, v[i].s), true);
            }
            return all;
        }
        // (28 bytes a corner: the light's normal in four)
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct Raw { public Vector3 p; public sbyte x, y, z, w; public Color32 c; public Vector2 uv; }
        static void Fill(Mesh m, List<Vector3> p, List<Vector3> n, List<Color32> c, List<Vector2> uv)
        {
            var a = new Raw[p.Count]; for (int i = 0; i < a.Length; i++) { var d = n[i].normalized * 127f; a[i] = new Raw { p = p[i], x = (sbyte)Mathf.RoundToInt(d.x), y = (sbyte)Mathf.RoundToInt(d.y), z = (sbyte)Mathf.RoundToInt(d.z), c = c[i], uv = uv[i] }; }
            m.SetVertexBufferParams(a.Length, new UnityEngine.Rendering.VertexAttributeDescriptor(UnityEngine.Rendering.VertexAttribute.Position, UnityEngine.Rendering.VertexAttributeFormat.Float32, 3), new UnityEngine.Rendering.VertexAttributeDescriptor(UnityEngine.Rendering.VertexAttribute.Normal, UnityEngine.Rendering.VertexAttributeFormat.SNorm8, 4),
                new UnityEngine.Rendering.VertexAttributeDescriptor(UnityEngine.Rendering.VertexAttribute.Color, UnityEngine.Rendering.VertexAttributeFormat.UNorm8, 4), new UnityEngine.Rendering.VertexAttributeDescriptor(UnityEngine.Rendering.VertexAttribute.TexCoord0, UnityEngine.Rendering.VertexAttributeFormat.Float32, 2)); m.SetVertexBufferData(a, 0, 0, a.Length);
        }
        /// <summary>An edge's key, well stirred: a long's own hash is low ^ high, and neighbours along a strip would all fall into a few heaps.</summary>
        static long Pair(int a, int b) => unchecked((((long)Mathf.Min(a, b) << 32) | (uint)Mathf.Max(a, b)) * -7046029254386353131L);
        static Vector3 Outw(Rail R, float s, ref int hint) { int lo = 0, hi = R.s.Count - 1; while (hi - lo > 1) { int m = (lo + hi) / 2; if (R.s[m] <= s) lo = m; else hi = m; } var o = Vector3.Lerp(R.outp[lo] - R.inn[lo], R.outp[hi] - R.inn[hi], Mathf.InverseLerp(R.s[lo], R.s[hi], s)); o.y = 0f; return o.normalized; }
    }
}
