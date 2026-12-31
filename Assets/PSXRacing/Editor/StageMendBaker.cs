using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>Finds and closes what <see cref="StageMends"/> puts right, stage by stage. Batch entry Run: PSX_MTN_STAGES, report mends.txt in PSX_MTN_WORK.</summary>
    public static class StageMendBaker
    {
        const string Dir = "Assets/PSXRacing/Resources/StageMends";
        const float Along = 0.2f, LiftM = 0.008f;

        public static void Run()
        {
            var sb = new StringBuilder(); int code = 0;
            foreach (var id in (System.Environment.GetEnvironmentVariable("PSX_MTN_STAGES") ?? StageRockFitBaker.All).Split(','))
                try { EditorSceneManager.OpenScene("Assets/PSXRacing/Scenes/" + id + ".unity", OpenSceneMode.Single); One(id, sb); }
                catch (System.Exception e) { sb.AppendLine(id + " THREW " + e); code = 2; }
            Debug.Log("[StageMends] " + sb); string w = System.Environment.GetEnvironmentVariable("PSX_MTN_WORK"); if (!string.IsNullOrEmpty(w)) System.IO.File.WriteAllText(w + "/mends.txt", sb.ToString());
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>The scene's own lanes in one word: a stage built anew with others takes no old ones.</summary>
        static string LaneSum(TrackPath p)
        {
            if (!p.HasWide) return ""; double a = 0; for (int i = 0; i < p.Count; i++) a += (i % 97 + 1) * (p.wideL[i] + 2.0 * p.wideR[i] + 3.0 * p.laneF[i] + 5.0 * p.laneB[i] + 7.0 * p.ownMid[i]);
            return p.Count + ":" + a.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);
        }
        static readonly RaycastHit[] hits = new RaycastHit[32];
        static bool Top(Vector3 p, out RaycastHit best)
        {
            int n = Physics.RaycastNonAlloc(p + Vector3.up * 3f, Vector3.down, hits, 7f); best = default; float y = -1e9f;
            for (int i = 0; i < n; i++) if (hits[i].point.y > y) { y = hits[i].point.y; best = hits[i]; }
            return n > 0;
        }
        static bool Paved(string n) => n.StartsWith("SideRoad_") && !n.EndsWith("_Edge") && !n.EndsWith("_Floor") && !n.EndsWith("_Bed") && !n.Contains("Land");

        internal static void One(string id, StringBuilder sb)
        {
            var path = Object.FindFirstObjectByType<TrackPath>(); if (path == null) { sb.AppendLine(id + ": no path"); return; }
            // first the lines (the meshes themselves: islands, pits and joints are then measured on the road as it now lies). Run again on a stage already done it
            // finds no corner; the lanes it gave then are kept as long as the scene's own are the same
            var eased = StageLineEase.Run(id, path, sb); string of0 = LaneSum(path); var had = AssetDatabase.LoadAssetAtPath<StageMends>(Dir + "/" + id + ".asset"); var laneAt = eased.ConvertAll(l => l.at).ToArray(); var lanes = eased.ConvertAll(l => l.w).ToArray(); var laneOwn = eased.ConvertAll(l => l.own).ToArray();
            if (laneAt.Length == 0 && had != null && had.laneAt != null && had.laneAt.Length > 0 && had.laneOf == of0) { laneAt = had.laneAt; lanes = had.lanes; laneOwn = had.laneOwn; sb.AppendLine($"{id}: the lanes of {laneAt.Length} waypoints as before"); }
            Vector3[] sAt = StageLineEase.shiftAt.ToArray(), sRight = StageLineEase.shiftRight.ToArray(), sLine = StageLineEase.shiftLine.ToArray(), sBy = StageLineEase.shiftBy.ToArray(), things = StageLineEase.thingAt.ToArray(); int[] sSpan = StageLineEase.shiftSpan.ToArray();
            if (sAt.Length == 0 && had != null && had.shiftAt.Length > 0) { sAt = had.shiftAt; sRight = had.shiftRight; sLine = had.shiftLine; sBy = had.shiftBy; things = had.thingAt; sSpan = had.shiftSpan; }      // (the meshes lie moved already)
            foreach (var c in Object.FindObjectsByType<Collider>(FindObjectsSortMode.None)) c.enabled = false;
            var root = new GameObject("mends"); MeshFilter jf = null; var meshOf = new Dictionary<string, Mesh>();
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                var m = r.GetComponent<MeshFilter>()?.sharedMesh; if (m == null || !r.enabled) continue; string n = r.name; if (n == "BridgeJoints") jf = r.GetComponent<MeshFilter>();
                if (n != "Road" && n != "KerbL" && n != "KerbR" && n != "RoadEdge" && !n.StartsWith("SideRoad_") && !n.StartsWith("Ground") && !n.StartsWith("Bank")) continue;
                var g = new GameObject(n); g.transform.SetParent(root.transform); g.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation); g.transform.localScale = r.transform.lossyScale; g.AddComponent<MeshCollider>().sharedMesh = m; meshOf[n] = m;
            }
            Physics.SyncTransforms();
            float half = path.roadWidth * 0.5f, len = path.Count * path.spacing; int cnt = Mathf.FloorToInt(len / Along);
            Vector3 At(float s, float lat, out Vector3 right, out Vector3 fwd)
            {
                float u = s / path.spacing; int i = Mathf.FloorToInt(u); float k = u - i; var t = Vector3.Slerp(path.GetTangent(i), path.GetTangent(i + 1), k); t.y = 0f; fwd = t.normalized; right = Vector3.Cross(Vector3.up, fwd).normalized;
                return Vector3.Lerp(path.GetPoint(i), path.GetPoint(i + 1), k) + right * lat;
            }
            // an island: ground, gravel or edge line that the pavement closes round, within 5 m of the race road's edge and under 6 m2. Whatever is
            // joined to the verge is the verge; a curbed island of a wide road is not touched.
            var patch = new List<Mesh>(); var of = new List<string>(); var solid = new List<bool>(); int seen = 0, pits = 0; const float E0 = -0.4f; const int NE = 28; const float MostM2 = 6f;
            foreach (int side in new[] { -1, 1 })
            {
                var bare = new bool[cnt, NE]; var keep = new bool[cnt, NE]; var got = new bool[cnt, NE]; var wide = new bool[cnt, NE]; var pt = new Vector3[cnt, NE];
                for (int q = 0; q < cnt; q++) for (int j = 0; j < NE; j++)
                {
                    float e = E0 + j * Along; if (!Top(At(q * Along, side * (half + e), out _, out _), out var h)) { bare[q, j] = keep[q, j] = true; continue; }
                    got[q, j] = true; pt[q, j] = h.point; string n = h.collider.name; bare[q, j] = e > -0.35f && !Paved(n); keep[q, j] = bare[q, j] && n.StartsWith("SideRoad_W"); wide[q, j] = keep[q, j];
                }
                var been = new bool[cnt, NE]; var todo = new Queue<(int, int)>(); var isle = new List<(int q, int j)>();
                for (int q0 = 1; q0 < cnt - 1; q0++) for (int j0 = 0; j0 < NE; j0++)
                {
                    if (!bare[q0, j0] || been[q0, j0]) continue; isle.Clear(); bool verge = false; been[q0, j0] = true; todo.Enqueue((q0, j0));
                    while (todo.Count > 0)
                    {
                        var (q, j) = todo.Dequeue(); isle.Add((q, j)); if (j == NE - 1 || q == 0 || q == cnt - 1 || keep[q, j]) verge = true;
                        void Go(int a, int b) { if (a < 0 || a >= cnt || b < 0 || b >= NE || been[a, b] || !bare[a, b]) return; been[a, b] = true; todo.Enqueue((a, b)); }
                        Go(q + 1, j); Go(q - 1, j); Go(q, j + 1); Go(q, j - 1);
                    }
                    float area = isle.Count * Along * Along; if (verge) continue; seen++; float sm = 0f, em = 0f; foreach (var (q, j) in isle) { sm += q * Along; em += E0 + j * Along; } sm /= isle.Count; em /= isle.Count;
                    if (area > MostM2) { sb.AppendLine($"{id} {sm:0} m {(side > 0 ? "right" : "left")}: {area:0.0} m2 in the middle of the pavement, left alone"); continue; }
                    // the pavement beside it: its mapping carried on, its light and wear
                    RaycastHit ho = default; bool found = false; foreach (var (q, j) in isle) { for (int k = 0; k < 4 && !found; k++) { int a = q + (k == 0 ? 2 : k == 1 ? -2 : 0), b = j + (k == 2 ? 2 : k == 3 ? -2 : 0); if (a < 0 || a >= cnt || b < 0 || b >= NE || bare[a, b]) continue; found = Top(At(a * Along, side * (half + E0 + b * Along), out _, out _), out ho) && Paved(ho.collider.name); } if (found) break; }
                    if (!found) { sb.AppendLine($"{id} {sm:0} m {(side > 0 ? "right" : "left")}: no pavement beside it"); continue; }
                    string on = ho.collider.name; var src = meshOf[on]; var T = src.triangles; var V = src.vertices; var U = src.uv; var tf = ho.collider.transform;
                    int t0 = ho.triangleIndex * 3; int A = T[t0], B = T[t0 + 1], C = T[t0 + 2]; Vector3 ta = tf.TransformPoint(V[A]), tb = tf.TransformPoint(V[B]), tc = tf.TransformPoint(V[C]);
                    Vector2 Map(Vector3 p) { float d = (tb.z - tc.z) * (ta.x - tc.x) + (tc.x - tb.x) * (ta.z - tc.z); if (Mathf.Abs(d) < 1e-9f) return U[A]; float w0 = ((tb.z - tc.z) * (p.x - tc.x) + (tc.x - tb.x) * (p.z - tc.z)) / d, w1 = ((tc.z - ta.z) * (p.x - tc.x) + (ta.x - tc.x) * (p.z - tc.z)) / d; return U[A] * w0 + U[B] * w1 + U[C] * (1f - w0 - w1); }
                    var v = new List<Vector3>(); var uv = new List<Vector2>(); var tr = new List<int>(); var no = new Dictionary<(int, int), int>(); var cells = new HashSet<(int, int)>();
                    int P(int a, int b) { if (no.TryGetValue((a, b), out int k)) return k; no[(a, b)] = k = v.Count; v.Add(pt[a, b] + Vector3.up * LiftM); uv.Add(Map(pt[a, b])); return k; }
                    foreach (var (q, j) in isle) for (int a = q - 1; a <= q; a++) for (int b = j - 1; b <= j; b++)
                    {
                        if (a < 0 || b < 0 || a + 1 >= cnt || b + 1 >= NE || !cells.Add((a, b)) || !(got[a, b] && got[a + 1, b] && got[a, b + 1] && got[a + 1, b + 1])) continue;
                        int k0 = P(a, b), k1 = P(a + 1, b), k2 = P(a, b + 1), k3 = P(a + 1, b + 1); if (side > 0) tr.AddRange(new[] { k0, k1, k3, k0, k3, k2 }); else tr.AddRange(new[] { k0, k3, k1, k0, k2, k3 });
                    }
                    if (tr.Count == 0) continue;
                    var mesh = new Mesh { name = $"{id}_mend_{patch.Count}" }; mesh.SetVertices(v); mesh.SetUVs(0, uv);
                    for (int ch = 1; ch < 8; ch++) { var l4 = new List<Vector4>(); src.GetUVs(ch, l4); if (l4.Count != src.vertexCount) continue; var s4 = new List<Vector4>(); for (int k = 0; k < v.Count; k++) s4.Add(l4[A]); mesh.SetUVs(ch, s4); }
                    var col = src.colors; if (col != null && col.Length == src.vertexCount) { var cc = new Color[v.Count]; for (int k = 0; k < cc.Length; k++) cc[k] = col[A]; mesh.colors = cc; }
                    mesh.SetTriangles(tr, 0); mesh.RecalculateNormals(); float upY = 0f; foreach (var nn in mesh.normals) upY += nn.y; if (upY < 0f) { tr.Reverse(); mesh.SetTriangles(tr, 0); mesh.RecalculateNormals(); } mesh.RecalculateTangents(); mesh.RecalculateBounds(); patch.Add(mesh); of.Add(on); solid.Add(false);
                    sb.AppendLine($"{id} {sm:0} m {(side > 0 ? "right" : "left")}, {em:0.0} m past the edge: {area:0.0} m2 of the old edge paved over ({on})");
                }
                // a pit: within 1.6 m of the edge the ground drops away for a few metres and is back again (where a wide road's own bank meets the
                // verge, SideRoad_W only: elsewhere the wheels' probe, MtnEdgeProbe, finds none): filled from rim to rim, running out to the ground 4 m from the edge, solid
                const int J0 = 2, J1 = 10, J2 = 22, Reach = 20; var down = new bool[cnt]; float Up(int q) => At(q * Along, 0f, out _, out _).y;
                var mid = new float[cnt]; for (int q = 0; q < cnt; q++) mid[q] = Up(q);
                bool Hard(int q, int j) => !bare[q, j];
                float Flat(int q, int j) { float y = pt[q, j].y - mid[q], rim = got[q, J0 - 1] ? pt[q, J0 - 1].y - mid[q] : 0f; return Mathf.Abs(y - rim) < 0.3f ? y : -99f; }      // (a rim is ground at the road's own height, not a bank)
                for (int j = J0; j <= J1; j++) for (int q = Reach; q < cnt - Reach; q++)
                {
                    if (!wide[q, j]) continue; float me = pt[q, j].y - mid[q], b0 = -99f, b1 = -99f;
                    for (int k = 1; k <= Reach; k++) { if (got[q - k, j]) b0 = Mathf.Max(b0, Flat(q - k, j)); if (got[q + k, j]) b1 = Mathf.Max(b1, Flat(q + k, j)); }
                    if (me < Mathf.Min(b0, b1) - 0.15f) down[q] = true;
                }
                for (int q = Reach; q < cnt - Reach; q++)
                {
                    if (!down[q]) continue; int z = q; while (z + 1 < cnt - Reach && (down[z + 1] || down[z + 2] || down[z + 3])) z++; int a0 = q - 2, a1 = z + 2; float lm = (a1 - a0) * Along, sm = (q + z) * 0.5f * Along; q = z + 3; pits++;
                    float deep = 0f; for (int i = a0; i <= a1; i++) for (int j = J0; j <= J1; j++) if (got[i, j] && !Hard(i, j) && got[a0, j] && got[a1, j]) deep = Mathf.Max(deep, Mathf.Lerp(pt[a0, j].y, pt[a1, j].y, (i - a0) / (float)(a1 - a0)) - pt[i, j].y);
                    RaycastHit ho = default; bool found = false; for (int k = 2; k < 60 && !found; k++) foreach (int i in new[] { a0 - k, a1 + k }) if (i > 0 && i < cnt && Top(At(i * Along, side * (half + 1.2f), out _, out _), out ho) && ho.collider.name == "RoadEdge") { found = true; break; }
                    if (lm > 9f || !found || deep < 0.12f) { sb.AppendLine($"{id} {sm:0} m {(side > 0 ? "right" : "left")}: the ground {deep * 100f:0} cm lower for {lm:0.0} m beside the edge, left alone"); continue; }
                    // both ends out to the true rim: while the ground beyond still rises faster than a verge does (3 cm and 8 in 100), the end lies in the pit yet
                    bool Low(int a, int dir) { for (int j = J0; j <= J1; j++) { if (!got[a, j]) continue; float me = pt[a, j].y - mid[a]; for (int k = 1; k <= 6; k++) if (got[a + dir * k, j] && Flat(a + dir * k, j) - me > 0.03f + 0.08f * k * Along) return true; } return false; }
                    int w0 = 0, w1 = 0; while (w0 < 12 && a0 > Reach && Low(a0, -1)) { a0--; w0++; } while (w1 < 12 && a1 < cnt - Reach && Low(a1, 1)) { a1++; w1++; } if (w0 + w1 > 0) { lm = (a1 - a0) * Along; sb.AppendLine($"{id} {sm:0} m {(side > 0 ? "right" : "left")}: the pit's ends moved out to the rim, {w0 * Along:0.0} and {w1 * Along:0.0} m"); }
                    var src = ho.collider.GetComponent<MeshCollider>().sharedMesh; var T = src.triangles; var V = src.vertices; var U = src.uv; var tf = ho.collider.transform; int t0 = ho.triangleIndex * 3; int A = T[t0], B = T[t0 + 1], C = T[t0 + 2]; Vector3 ta = tf.TransformPoint(V[A]), tb = tf.TransformPoint(V[B]), tc = tf.TransformPoint(V[C]);
                    Vector2 Map(Vector3 p) { float d = (tb.z - tc.z) * (ta.x - tc.x) + (tc.x - tb.x) * (ta.z - tc.z); if (Mathf.Abs(d) < 1e-9f) return U[A]; float w0 = ((tb.z - tc.z) * (p.x - tc.x) + (tc.x - tb.x) * (p.z - tc.z)) / d, w1 = ((tc.z - ta.z) * (p.x - tc.x) + (ta.x - tc.x) * (p.z - tc.z)) / d; return U[A] * w0 + U[B] * w1 + U[C] * (1f - w0 - w1); }
                    var v = new List<Vector3>(); var uv = new List<Vector2>(); var tr = new List<int>(); int n1 = a1 - a0 + 1, n2 = J2 - J0 + 1; var over = new bool[n1, n2]; bool all = true;
                    for (int i = 0; i < n1; i++) for (int j = 0; j < n2; j++)
                    {
                        int q1 = a0 + i, j1 = J0 + j; var flat = At(q1 * Along, side * (half + E0 + j1 * Along), out _, out _); float h0 = got[a0, j1] ? pt[a0, j1].y : pt[a0, J0].y, h1 = got[a1, j1] ? pt[a1, j1].y : pt[a1, J0].y, own = got[q1, j1] ? pt[q1, j1].y : Mathf.Min(h0, h1) - 0.5f;
                        float w = j1 <= J1 ? 1f : 1f - (j1 - J1) / (float)(J2 - J1), y = Mathf.Lerp(own - 0.05f, Mathf.Lerp(h0, h1, i / (float)(n1 - 1)), Mathf.SmoothStep(0f, 1f, w)); if (got[q1, j1] && Hard(q1, j1)) y = own - 0.05f;
                        over[i, j] = y > own + 0.005f; if (i == 0 || i == n1 - 1) y = Mathf.Min(y, own - 0.01f); v.Add(new Vector3(flat.x, y, flat.z)); uv.Add(Map(v[v.Count - 1]));
                    }
                    for (int i = 0; i + 1 < n1; i++) for (int j = 0; j + 1 < n2; j++)
                    {
                        if (!(over[i, j] || over[i + 1, j] || over[i, j + 1] || over[i + 1, j + 1])) continue; int k0 = i * n2 + j, k1 = k0 + n2, k2 = k0 + 1, k3 = k1 + 1;
                        if (side > 0) tr.AddRange(new[] { k0, k1, k3, k0, k3, k2 }); else tr.AddRange(new[] { k0, k3, k1, k0, k2, k3 });
                    }
                    if (tr.Count == 0 || !all) continue;
                    var mesh = new Mesh { name = $"{id}_mend_{patch.Count}" }; mesh.SetVertices(v); mesh.SetUVs(0, uv);
                    for (int ch = 1; ch < 8; ch++) { var l4 = new List<Vector4>(); src.GetUVs(ch, l4); if (l4.Count != src.vertexCount) continue; var s4 = new List<Vector4>(); for (int k = 0; k < v.Count; k++) s4.Add(l4[A]); mesh.SetUVs(ch, s4); }
                    var col = src.colors; if (col != null && col.Length == src.vertexCount) { var cc = new Color[v.Count]; for (int k = 0; k < cc.Length; k++) cc[k] = col[A]; mesh.colors = cc; }
                    mesh.SetTriangles(tr, 0); mesh.RecalculateNormals(); float upY = 0f; foreach (var nn in mesh.normals) upY += nn.y; if (upY < 0f) { tr.Reverse(); mesh.SetTriangles(tr, 0); mesh.RecalculateNormals(); } mesh.RecalculateTangents(); mesh.RecalculateBounds(); patch.Add(mesh); of.Add("RoadEdge"); solid.Add(true);
                    sb.AppendLine($"{id} {sm:0} m {(side > 0 ? "right" : "left")}: a pit {deep * 100f:0} cm deep and {lm:0.0} m long beside the edge filled");
                }
            }
            // the joints: no further out than the guardrail, 1.35 m inside the deck's rim (PSXRacingBuilder.BuildJointBands)
            Mesh joints = null; float cut = 0f;
            if (jf != null)
            {
                var m = jf.sharedMesh; var V = m.vertices; var U = m.uv; var tf = jf.transform; int quads = V.Length / 4; float rim = PSXRacingBuilder.JointReach(half);
                for (int k = 0; k < quads; k++)
                {
                    Vector3 l0 = tf.TransformPoint(V[k * 4]), r0 = tf.TransformPoint(V[k * 4 + 1]), r1 = tf.TransformPoint(V[k * 4 + 2]), l1 = tf.TransformPoint(V[k * 4 + 3]); Vector3 mid = (l0 + r0 + r1 + l1) * 0.25f; int near = 0; float bd = float.MaxValue;
                    for (int i = 0; i < path.Count; i++) { float d = (path.GetPoint(i) - mid).sqrMagnitude; if (d < bd) { bd = d; near = i; } }
                    Vector3 c = path.GetPoint(near), rt = (r0 - l0); rt.y = 0f; rt.Normalize(); float x0 = Vector3.Dot(l0 - c, rt), x1 = Vector3.Dot(r0 - c, rt), n0 = Mathf.Clamp(x0, -rim, rim), n1 = Mathf.Clamp(x1, -rim, rim), w = x1 - x0; if (w < 1e-3f) continue; cut = Mathf.Max(cut, Mathf.Max(n0 - x0, x1 - n1));
                    float a = (n0 - x0) / w, b = (n1 - x0) / w; Vector2 u0 = U[k * 4], u1 = U[k * 4 + 1], u2 = U[k * 4 + 2], u3 = U[k * 4 + 3];
                    V[k * 4] = tf.InverseTransformPoint(Vector3.Lerp(l0, r0, a)); V[k * 4 + 1] = tf.InverseTransformPoint(Vector3.Lerp(l0, r0, b)); V[k * 4 + 2] = tf.InverseTransformPoint(Vector3.Lerp(l1, r1, b)); V[k * 4 + 3] = tf.InverseTransformPoint(Vector3.Lerp(l1, r1, a));
                    U[k * 4] = Vector2.Lerp(u0, u1, a); U[k * 4 + 1] = Vector2.Lerp(u0, u1, b); U[k * 4 + 2] = Vector2.Lerp(u3, u2, b); U[k * 4 + 3] = Vector2.Lerp(u3, u2, a);
                }
                if (cut > 0.05f) { joints = new Mesh { name = id + "_joints", vertices = V, uv = U, triangles = m.triangles }; joints.RecalculateNormals(); joints.RecalculateBounds(); }
                sb.AppendLine($"{id}: {quads} joint pieces, {(cut > 0.05f ? $"{cut:0.00} m cut off beyond the rail" : "none reaches past the rail")}");
            }
            string file = Dir + "/" + id + ".asset"; AssetDatabase.DeleteAsset(file); Object.DestroyImmediate(root); if (patch.Count == 0 && joints == null && laneAt.Length == 0 && sAt.Length == 0) { sb.AppendLine(id + ": nothing to mend"); return; }
            if (!AssetDatabase.IsValidFolder(Dir)) AssetDatabase.CreateFolder("Assets/PSXRacing/Resources", "StageMends");
            var asset = ScriptableObject.CreateInstance<StageMends>(); AssetDatabase.CreateAsset(asset, file); foreach (var m in patch) AssetDatabase.AddObjectToAsset(m, asset); if (joints != null) AssetDatabase.AddObjectToAsset(joints, asset);
            asset.patch = patch.ToArray(); asset.of = of.ToArray(); asset.solid = solid.ToArray(); asset.joints = joints; asset.laneAt = laneAt; asset.lanes = lanes; asset.laneOwn = laneOwn; asset.laneOf = laneAt.Length > 0 ? of0 : ""; asset.shiftAt = sAt; asset.shiftRight = sRight; asset.shiftLine = sLine; asset.shiftBy = sBy; asset.shiftSpan = sSpan; asset.thingAt = things; EditorUtility.SetDirty(asset); AssetDatabase.SaveAssets(); sb.AppendLine($"{id}: {patch.Count} pieces: islands {seen}, pits {pits}");
        }
    }
}
