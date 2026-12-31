using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// Lays the cuts' scanned rocks into the face they stand on (<see cref="StageRockFit"/>). For each piece: the drawn face behind it is felt
    /// with rays, the piece is turned so that its open rim lies along that face, then set in until the rim is under the surface and its low
    /// front stands no further toward the road than it did (the cars meet the cut's own solid). Where a whole piece will not go in - it
    /// reached over the crest - it is slid down or made smaller; the place that shows the most stone with its rim hidden wins.
    /// Batch entry Build: PSX_MTN_STAGES; report rockfit152.txt in PSX_MTN_WORK.
    /// </summary>
    public static class StageRockFitBaker
    {
        const string Dir = "Assets/PSXRacing/Resources/StageRockFit";
        public const string All = "BlueRidge,LittleSwitzerland,SwissNC226A,GillespieGap,BlowingRock,ChimneyRock,LakeLure,BeechGap,MtMitchell";
        public static void Build()
        {
            var sb = new StringBuilder(); int code = 0;
            foreach (var id in (System.Environment.GetEnvironmentVariable("PSX_MTN_STAGES") ?? All).Split(','))
                try { EditorSceneManager.OpenScene("Assets/PSXRacing/Scenes/" + id + ".unity", OpenSceneMode.Single); One(id, sb); }
                catch (System.Exception e) { sb.AppendLine(id + " THREW " + e); code = 2; }
            Debug.Log("[RockFit] " + sb); string w = System.Environment.GetEnvironmentVariable("PSX_MTN_WORK"); if (!string.IsNullOrEmpty(w)) File.WriteAllText(w + "/rockfit152.txt", sb.ToString());
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>A kind of rock in its own frame: samples of its rim and of its front, which way the whole of it looks.</summary>
        sealed class Kind { public Vector3[] rim, front; public Vector3 look; }
        static Kind Read(Mesh m)
        {
            var tr = new List<int>(); Vector3[] v, nn;
            using (var d = Mesh.AcquireReadOnlyMeshData(m))
            {
                var vs = new Unity.Collections.NativeArray<Vector3>(d[0].vertexCount, Unity.Collections.Allocator.Temp); d[0].GetVertices(vs); v = vs.ToArray(); d[0].GetNormals(vs); nn = vs.ToArray(); vs.Dispose();
                for (int s = 0; s < d[0].subMeshCount; s++) { var ix = new Unity.Collections.NativeArray<int>(d[0].GetSubMesh(s).indexCount, Unity.Collections.Allocator.Temp); d[0].GetIndices(ix, s); tr.AddRange(ix); ix.Dispose(); }
            }
            float g = m.bounds.size.magnitude * 1e-4f; var at = new Dictionary<Vector3Int, int>(); var id = new int[v.Length];
            for (int i = 0; i < v.Length; i++) { var k = Vector3Int.RoundToInt(v[i] / g); if (!at.TryGetValue(k, out int q)) at[k] = q = i; id[i] = q; }
            var edge = new HashSet<(int, int)>(); Vector3 look = Vector3.zero, by = Vector3.zero; var mids = new List<(Vector3 p, float a)>(); float area = 0f;
            for (int q = 0; q + 2 < tr.Count; q += 3)
            {
                int a = id[tr[q]], b = id[tr[q + 1]], c = id[tr[q + 2]]; if (a == b || b == c || c == a) continue; var n = Vector3.Cross(v[b] - v[a], v[c] - v[a]); look += n; by += (nn[tr[q]] + nn[tr[q + 1]] + nn[tr[q + 2]]).normalized * n.magnitude;
                mids.Add(((v[a] + v[b] + v[c]) / 3f, n.magnitude)); area += n.magnitude; edge.Add((a, b)); edge.Add((b, c)); edge.Add((c, a));
            }
            if (Vector3.Dot(look, by) < 0f) look = -look;
            var rim = new List<Vector3>(); float len = 0f; foreach (var (a, b) in edge) if (!edge.Contains((b, a))) len += (v[a] - v[b]).magnitude; float step = len / 140f, run = step * 0.5f; if (step <= 0f) return null;
            foreach (var (a, b) in edge) if (!edge.Contains((b, a))) { run += (v[a] - v[b]).magnitude; while (run >= step) { rim.Add((v[a] + v[b]) * 0.5f); run -= step; } }
            var front = new List<Vector3>(); step = area / 260f; run = step * 0.5f; foreach (var (p, a) in mids) { run += a; while (run >= step) { front.Add(p); run -= step; } }
            return new Kind { rim = rim.ToArray(), front = front.ToArray(), look = look.normalized };
        }

        internal static void One(string id, StringBuilder sb)
        {
            var root = new GameObject("rockfit"); bool back = Physics.queriesHitBackfaces; Physics.queriesHitBackfaces = true; var clock = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                foreach (var c in Object.FindObjectsByType<Collider>(FindObjectsSortMode.None)) c.enabled = false;
                var rocks = new List<(MeshForest f, int i, Mesh m, Matrix4x4 at)>(); var local = typeof(MeshForest).GetMethod("LocalOf", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic); var near = new HashSet<Vector2Int>();
                foreach (var f in Object.FindObjectsByType<MeshForest>(FindObjectsSortMode.None))
                {
                    if (f.inst == null || f.pooled) continue;
                    for (int i = 0; i < f.inst.Length; i++)
                    {
                        var v = f.variants[(int)f.instScaleVar[i].y]; if (v == null || v.lods[0] == null || !v.lods[0].name.StartsWith("cliff_")) continue; var at = f.transform.localToWorldMatrix * (Matrix4x4)local.Invoke(f, new object[] { i }); rocks.Add((f, i, v.lods[0], at));
                        Vector3 p = at.GetColumn(3); for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++) near.Add(new Vector2Int(Mathf.FloorToInt(p.x / 20f) + x, Mathf.FloorToInt(p.z / 20f) + z));
                    }
                }
                if (rocks.Count == 0) { sb.AppendLine(id + ": no rocks"); return; }
                int faces = 0; foreach (var mr in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                {
                    if (!mr.enabled || !mr.gameObject.activeInHierarchy) continue; string n = mr.name; var m = mr.GetComponent<MeshFilter>()?.sharedMesh; if (m == null || m.vertexCount < 3) continue;
                    if (!(n.StartsWith("Ground") || n.StartsWith("Bank") || n.StartsWith("RoadEdge") || n.StartsWith("TunnelHill") || n.StartsWith("Relief") || n.StartsWith("Cut") || n.StartsWith("Rock") || n.StartsWith("SideRoad"))) continue;
                    var b = mr.bounds; bool any = false; for (int x = Mathf.FloorToInt(b.min.x / 20f); x <= Mathf.FloorToInt(b.max.x / 20f) && !any; x++) for (int z = Mathf.FloorToInt(b.min.z / 20f); z <= Mathf.FloorToInt(b.max.z / 20f); z++) if (near.Contains(new Vector2Int(x, z))) { any = true; break; } if (!any) continue;
                    var g = new GameObject(n); g.transform.SetParent(root.transform); g.transform.SetPositionAndRotation(mr.transform.position, mr.transform.rotation); g.transform.localScale = mr.transform.lossyScale; g.AddComponent<MeshCollider>().sharedMesh = m; faces++;
                }
                Physics.SyncTransforms(); var kinds = new Dictionary<Mesh, Kind>(); var was = new List<Vector4>(); var now = new List<Vector4>(); var sc = new List<float>(); var ti = new List<Vector2>(); int noFace = 0, slid = 0, small = 0; float rim0 = 0f, rim1 = 0f, vis0 = 0f, vis1 = 0f; var hist = new float[2, 3];
                foreach (var (f, i, mesh, at) in rocks)
                {
                    if (!kinds.TryGetValue(mesh, out var K)) kinds[mesh] = K = Read(mesh); if (K == null || K.rim.Length < 20) continue;
                    Vector3 look = at.MultiplyVector(K.look).normalized, flat = new Vector3(look.x, 0f, look.z).normalized; var rim = System.Array.ConvertAll(K.rim, p => at.MultiplyPoint3x4(p)); var front = System.Array.ConvertAll(K.front, p => at.MultiplyPoint3x4(p));
                    Vector3 mid = Vector3.zero; foreach (var p in rim) mid += p; mid /= rim.Length; float size = 0f; foreach (var p in rim) size = Mathf.Max(size, (p - mid).magnitude);
                    // the face behind it: which way it looks, where the piece stands
                    Vector3 fn = Vector3.zero; int hits = 0; float yLow = float.MaxValue; foreach (var p in rim) yLow = Mathf.Min(yLow, p.y);
                    void Feel(Vector3 p) { if (Physics.Raycast(p + flat * 4f, -flat, out var h, 10f)) { var n = h.normal; if (Vector3.Dot(n, flat) < 0f) n = -n; if (n.y > 0.8f || n.y < -0.3f) return; fn += n; hits++; } }
                    foreach (var p in rim) Feel(p); foreach (var p in front) Feel(p); if (hits < 40) { noFace++; continue; } fn.Normalize();
                    float Out(Vector3 p) => Physics.Raycast(p + fn * 5f, -fn, out var h, 11f) ? h.distance - 5f : 1.5f;      // (metres in front of the surface; under 0: in the stone; nothing there: in the air)
                    float lowest = yLow + 0.4f + 2.2f, reach = float.MinValue; foreach (var p in front) if (p.y < lowest) reach = Mathf.Max(reach, Vector3.Dot(p, flat));
                    float[] r2 = System.Array.ConvertAll(rim, Out), q2 = System.Array.ConvertAll(front, Out);
                    (float rimOut, float seen) Judge(float sink) { float a = 0f; foreach (var g in r2) a += Mathf.Max(0f, g - sink - 0.1f); int c = 0; foreach (var g in q2) if (g - sink > 0.04f) c++; return (a / r2.Length, c / (float)q2.Length); }      // (a hand of closed edge is a stone's own edge)
                    var (o0, s0) = Judge(0f); rim0 += o0; vis0 += s0; hist[0, o0 < 0.03f ? 0 : o0 < 0.15f ? 1 : 2]++;
                    // turned to the face, then slid down it or made smaller where the rim will not go in
                    var turn = Quaternion.FromToRotation(look, fn); Vector3 down = Vector3.ProjectOnPlane(Vector3.down, fn).normalized; float best = float.MinValue, bs = 1f, bd = 0f, bk = 0f, bo = 0f, bv = 0f; bool found = false;
                    foreach (float k in new[] { 1f, 0.85f, 0.7f, 0.55f }) foreach (float d in new[] { 0f, 0.4f, 0.9f, 1.5f })
                    {
                        Vector3 P(Vector3 p) => mid + turn * ((p - mid) * k) + down * d; r2 = System.Array.ConvertAll(rim, p => Out(P(p))); q2 = System.Array.ConvertAll(front, p => Out(P(p)));
                        var sorted = (float[])r2.Clone(); System.Array.Sort(sorted); float need = sorted[(int)(sorted.Length * 0.9f)] + 0.04f; float ahead = float.MinValue; for (int z = 0; z < front.Length; z++) { var p = P(front[z]); if (p.y < lowest) ahead = Mathf.Max(ahead, Vector3.Dot(p, flat)); }
                        float cos = Mathf.Max(0.3f, Vector3.Dot(fn, flat)); need = Mathf.Max(need, (ahead - reach - 0.1f) / cos);
                        foreach (float ease in new[] { 0f, 0.1f, 0.2f, 0.35f })
                        {
                            float sink = Mathf.Max(need - ease, (ahead - reach - 0.1f) / cos); sink = Mathf.Clamp(sink, -1.5f, 3f); var (o, s) = Judge(sink); float score = s * k * k - 5f * o - 0.04f * d; if (score > best) { best = score; bs = k; bd = d; bk = sink; bo = o; bv = s; found = true; }
                        }
                    }
                    if (!found) continue; rim1 += bo; vis1 += bv * bs * bs; hist[1, bo < 0.03f ? 0 : bo < 0.15f ? 1 : 2]++; if (bd > 0f) slid++; if (bs < 1f) small++;
                    // as the forest keeps a plant: place, yaw, lean, size
                    var tl = f.instTilt != null && i < f.instTilt.Length ? f.instTilt[i] : Vector2.zero; var P0 = f.inst[i]; var rt = f.transform; Quaternion R0 = rt.rotation * Quaternion.Euler(tl.x, 0f, tl.y) * Quaternion.Euler(0f, P0.w, 0f); Vector3 w0 = rt.TransformPoint(P0);
                    Vector3 w1 = mid + turn * ((w0 - mid) * bs) + down * bd - fn * bk; var R1 = Quaternion.Inverse(rt.rotation) * (turn * R0); Vector3 up = R1 * Vector3.up; float bz = -Mathf.Asin(Mathf.Clamp(up.x, -1f, 1f)), ax = Mathf.Atan2(up.z, up.y); var lean = Quaternion.Euler(ax * Mathf.Rad2Deg, 0f, bz * Mathf.Rad2Deg); var fw = Quaternion.Inverse(lean) * R1 * Vector3.forward;
                    var lp = rt.InverseTransformPoint(w1); float yaw = Mathf.Atan2(fw.x, fw.z) * Mathf.Rad2Deg; if (Quaternion.Angle(lean * Quaternion.Euler(0f, yaw, 0f), R1) > 0.2f) { sb.AppendLine($"  {id} rock {i}: the turn does not come out"); continue; }
                    was.Add(P0); now.Add(new Vector4(lp.x, lp.y, lp.z, yaw)); sc.Add(f.instScaleVar[i].x * bs); ti.Add(new Vector2(ax * Mathf.Rad2Deg, bz * Mathf.Rad2Deg));
                }
                if (!AssetDatabase.IsValidFolder(Dir)) AssetDatabase.CreateFolder("Assets/PSXRacing/Resources", "StageRockFit"); string file = Dir + "/" + id + ".asset"; var a = AssetDatabase.LoadAssetAtPath<StageRockFit>(file); bool fresh = a == null; if (fresh) a = ScriptableObject.CreateInstance<StageRockFit>();
                a.was = was.ToArray(); a.now = now.ToArray(); a.scale = sc.ToArray(); a.tilt = ti.ToArray(); if (fresh) AssetDatabase.CreateAsset(a, file); EditorUtility.SetDirty(a); AssetDatabase.SaveAssets(); int N = Mathf.Max(1, was.Count);
                sb.AppendLine($"{id}: {was.Count} of {rocks.Count} rocks laid in ({noFace} have no face behind them), {slid} slid down, {small} smaller; rim more than 10 cm out, mean of the excess {rim0 / N * 100f:0} -> {rim1 / N * 100f:0} cm; under 3 cm / to 15 / over: {hist[0, 0]}/{hist[0, 1]}/{hist[0, 2]} -> {hist[1, 0]}/{hist[1, 1]}/{hist[1, 2]}; front to be seen {vis0 / N * 100f:0} -> {vis1 / N * 100f:0} %; {faces} faces, {clock.Elapsed.TotalSeconds:0} s");
            }
            finally { Object.DestroyImmediate(root); Physics.queriesHitBackfaces = back; }
        }
    }
}
