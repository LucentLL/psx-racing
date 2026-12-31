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
        const float Along = 0.2f, LongestM = 9f, LiftM = 0.008f;

        public static void Run()
        {
            var sb = new StringBuilder(); int code = 0;
            foreach (var id in (System.Environment.GetEnvironmentVariable("PSX_MTN_STAGES") ?? StageRockFitBaker.All).Split(','))
                try { EditorSceneManager.OpenScene("Assets/PSXRacing/Scenes/" + id + ".unity", OpenSceneMode.Single); One(id, sb); }
                catch (System.Exception e) { sb.AppendLine(id + " THREW " + e); code = 2; }
            Debug.Log("[StageMends] " + sb); string w = System.Environment.GetEnvironmentVariable("PSX_MTN_WORK"); if (!string.IsNullOrEmpty(w)) System.IO.File.WriteAllText(w + "/mends.txt", sb.ToString());
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static readonly RaycastHit[] hits = new RaycastHit[32];
        static bool Top(Vector3 p, out RaycastHit best)
        {
            int n = Physics.RaycastNonAlloc(p + Vector3.up * 1.2f, Vector3.down, hits, 4f); best = default; float y = -1e9f;
            for (int i = 0; i < n; i++) if (hits[i].point.y > y) { y = hits[i].point.y; best = hits[i]; }
            return n > 0;
        }
        static bool Paved(string n) => n.StartsWith("SideRoad_") && !n.EndsWith("_Edge") && !n.EndsWith("_Floor") && !n.EndsWith("_Bed") && !n.Contains("Land");

        internal static void One(string id, StringBuilder sb)
        {
            var path = Object.FindFirstObjectByType<TrackPath>(); if (path == null) { sb.AppendLine(id + ": no path"); return; }
            foreach (var c in Object.FindObjectsByType<Collider>(FindObjectsSortMode.None)) c.enabled = false;
            var root = new GameObject("mends"); MeshFilter jf = null; var meshOf = new Dictionary<string, Mesh>();
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                var m = r.GetComponent<MeshFilter>()?.sharedMesh; if (m == null || !r.enabled) continue; string n = r.name; if (n == "BridgeJoints") jf = r.GetComponent<MeshFilter>();
                if (n != "Road" && n != "KerbL" && n != "KerbR" && n != "RoadEdge" && !n.StartsWith("SideRoad_")) continue;
                var g = new GameObject(n); g.transform.SetParent(root.transform); g.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation); g.transform.localScale = r.transform.lossyScale; g.AddComponent<MeshCollider>().sharedMesh = m; meshOf[n] = m;
            }
            Physics.SyncTransforms();
            float half = path.roadWidth * 0.5f, len = path.Count * path.spacing; int cnt = Mathf.FloorToInt(len / Along);
            Vector3 At(float s, float lat, out Vector3 right, out Vector3 fwd)
            {
                float u = s / path.spacing; int i = Mathf.FloorToInt(u); float k = u - i; var t = Vector3.Slerp(path.GetTangent(i), path.GetTangent(i + 1), k); t.y = 0f; fwd = t.normalized; right = Vector3.Cross(Vector3.up, fwd).normalized;
                return Vector3.Lerp(path.GetPoint(i), path.GetPoint(i + 1), k) + right * lat;
            }
            var patch = new List<Mesh>(); var of = new List<string>(); int seen = 0;
            foreach (int side in new[] { -1, 1 })
            {
                // open: the race road's own line or strip is on top; a sliver: open for a few metres between two paved pieces, and paved further out too
                var open = new bool[cnt]; for (int q = 0; q < cnt; q++) foreach (float e in new[] { -0.2f, 0.15f, 0.5f }) if (!Top(At(q * Along, side * (half + e), out _, out _), out var h) || !Paved(h.collider.name)) { open[q] = true; break; }
                for (int q = 1; q < cnt; q++)
                {
                    if (!open[q] || open[q - 1]) continue; int z = q; while (z + 1 < cnt && open[z + 1]) z++; float l = (z - q + 1) * Along; if (z + 1 >= cnt || l > LongestM) { q = z; continue; }
                    float sm = (q + z) * 0.5f * Along; bool outer = false; RaycastHit ho = default; foreach (float e in new[] { 1.4f, 1.8f, 2.4f }) if (Top(At(sm, side * (half + e), out _, out _), out ho) && Paved(ho.collider.name)) { outer = true; break; }
                    seen++; if (!outer) { sb.AppendLine($"{id} {sm:0} m {(side > 0 ? "right" : "left")}: {l:0.0} m open between two mouths, the verge behind it (left alone)"); q = z; continue; }
                    // the pavement carried on over it: the neighbouring triangle's own mapping, a lattice of 20 cm, only where something else shows
                    string on = ho.collider.name; var src = meshOf[on]; var T = src.triangles; var V = src.vertices; var U = src.uv; var say = new List<Vector4>(); src.GetUVs(2, say); var col = src.colors32; var tf = ho.collider.transform;
                    int t0 = ho.triangleIndex * 3; int A = T[t0], B = T[t0 + 1], C = T[t0 + 2]; Vector3 a = tf.TransformPoint(V[A]), b = tf.TransformPoint(V[B]), c = tf.TransformPoint(V[C]);
                    Vector2 Map(Vector3 p) { float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z); if (Mathf.Abs(d) < 1e-9f) return U[A]; float w0 = ((b.z - c.z) * (p.x - c.x) + (c.x - b.x) * (p.z - c.z)) / d, w1 = ((c.z - a.z) * (p.x - c.x) + (a.x - c.x) * (p.z - c.z)) / d; return U[A] * w0 + U[B] * w1 + U[C] * (1f - w0 - w1); }
                    const float E0 = -0.6f, E1 = 1.4f; int na = z - q + 7, ne = Mathf.RoundToInt((E1 - E0) / Along) + 1; var pt = new Vector3[na, ne]; var bare = new bool[na, ne]; var got = new bool[na, ne];
                    for (int i = 0; i < na; i++) for (int j = 0; j < ne; j++) { var p = At((q - 3 + i) * Along, side * (half + E0 + j * Along), out _, out _); if (!Top(p, out var h)) continue; got[i, j] = true; bare[i, j] = !Paved(h.collider.name); pt[i, j] = h.point; }
                    var v = new List<Vector3>(); var uv = new List<Vector2>(); var tr = new List<int>(); var id4 = new Dictionary<(int, int), int>(); float area = 0f; var back = src == null ? null : tf;
                    int P(int i, int j) { if (id4.TryGetValue((i, j), out int k)) return k; id4[(i, j)] = k = v.Count; v.Add(back.InverseTransformPoint(pt[i, j] + Vector3.up * LiftM)); uv.Add(Map(pt[i, j])); return k; }
                    for (int i = 0; i + 1 < na; i++) for (int j = 0; j + 1 < ne; j++)
                    {
                        if (!(got[i, j] && got[i + 1, j] && got[i, j + 1] && got[i + 1, j + 1])) continue; if (!(bare[i, j] || bare[i + 1, j] || bare[i, j + 1] || bare[i + 1, j + 1])) continue;
                        // on the race road's own lane side it stays off: only as far in as the side road's pavement goes beside the gap
                        if (E0 + j * Along < -0.55f + 1e-3f && bare[i, j] && bare[i + 1, j]) continue;
                        int k0 = P(i, j), k1 = P(i + 1, j), k2 = P(i, j + 1), k3 = P(i + 1, j + 1); if (side > 0) tr.AddRange(new[] { k0, k1, k3, k0, k3, k2 }); else tr.AddRange(new[] { k0, k3, k1, k0, k2, k3 }); area += Along * Along;
                    }
                    if (tr.Count == 0) { q = z; continue; }
                    var mesh = new Mesh { name = $"{id}_mend_{patch.Count}" }; mesh.SetVertices(v); mesh.SetUVs(0, uv); if (say.Count == src.vertexCount) { var s4 = new List<Vector4>(); for (int i = 0; i < v.Count; i++) s4.Add(say[A]); mesh.SetUVs(2, s4); }
                    if (col != null && col.Length == src.vertexCount) { var cc = new Color32[v.Count]; for (int i = 0; i < cc.Length; i++) cc[i] = col[A]; mesh.colors32 = cc; }
                    mesh.SetTriangles(tr, 0); mesh.RecalculateNormals(); if (mesh.normals.Length > 0 && mesh.normals[0].y < 0f) { tr.Reverse(); mesh.SetTriangles(tr, 0); mesh.RecalculateNormals(); } mesh.RecalculateTangents(); mesh.RecalculateBounds(); patch.Add(mesh); of.Add(on);
                    sb.AppendLine($"{id} {sm:0} m {(side > 0 ? "right" : "left")}: a sliver of the race road's edge, {l:0.0} m long, paved over ({area:0.0} m2, {on})"); q = z;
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
            string file = Dir + "/" + id + ".asset"; AssetDatabase.DeleteAsset(file); Object.DestroyImmediate(root); if (patch.Count == 0 && joints == null) { sb.AppendLine(id + ": nothing to mend"); return; }
            if (!AssetDatabase.IsValidFolder(Dir)) AssetDatabase.CreateFolder("Assets/PSXRacing/Resources", "StageMends");
            var asset = ScriptableObject.CreateInstance<StageMends>(); AssetDatabase.CreateAsset(asset, file); foreach (var m in patch) AssetDatabase.AddObjectToAsset(m, asset); if (joints != null) AssetDatabase.AddObjectToAsset(joints, asset);
            asset.patch = patch.ToArray(); asset.of = of.ToArray(); asset.joints = joints; EditorUtility.SetDirty(asset); AssetDatabase.SaveAssets(); sb.AppendLine($"{id}: {patch.Count} slivers paved of {seen} short openings");
        }
    }
}
