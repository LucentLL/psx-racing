using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>THE CLOSED BACKS of the cuts' scanned rocks (see <see cref="StageRockBacks"/>): the asset and how a shell is closed.</summary>
    public static partial class PSXRacingBuilder
    {
        const string RockBacksPath = Root + "/Resources/" + StageRockBacks.ResourcePath + ".asset";

        /// <summary>Batch entry (PSX_PC_CONTENT=1), exit 0 when written. No scene is opened or built.</summary>
        public static void BuildStageRockBacks()
        {
            int code = 1;
            try { var a = EnsureStageRockBacks(true); if (a != null && a.closed.Length >= CliffNames.Length) code = 0; else Debug.LogError("[StageRockBacks] not written (PSX_PC_CONTENT=1? store files?)"); }
            catch (System.Exception e) { Debug.LogException(e); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>Batch entry (PSX_PC_CONTENT=1), once after the stages are built and before the player: everything the mountain stages take
        /// from Resources of the 12-31 round - the rocks' backs, the rocks laid in, the shoulders. Opens each stage, changes none. PSX_STAGE_EXTRAS=rocks leaves the shoulders out (LAB row OFF, 10 of the 13 minutes, 200 MB). Exit 0 when all is written.</summary>
        public static void BuildStageExtras()
        {
            int code = 0; var sb = new System.Text.StringBuilder();
            try
            {
                var a = EnsureStageRockBacks(true); if (a == null || a.closed.Length < CliffNames.Length) { code = 1; Debug.LogError("[StageExtras] no rock backs (PSX_PC_CONTENT=1? store files?)"); }
                foreach (var id in (System.Environment.GetEnvironmentVariable("PSX_MTN_STAGES") ?? StageRockFitBaker.All).Split(','))
                {
                    UnityEditor.SceneManagement.EditorSceneManager.OpenScene(Root + "/Scenes/" + id + ".unity"); StageRockFitBaker.One(id, sb);
                    UnityEditor.SceneManagement.EditorSceneManager.OpenScene(Root + "/Scenes/" + id + ".unity"); StageMendBaker.One(id, sb);
                    if (System.Environment.GetEnvironmentVariable("PSX_STAGE_EXTRAS") == "rocks") continue;
                    UnityEditor.SceneManagement.EditorSceneManager.OpenScene(Root + "/Scenes/" + id + ".unity"); StageShoulderBaker.One(id, sb);
                }
            }
            catch (System.Exception e) { Debug.LogException(e); code = 2; }
            Debug.Log("[StageExtras]\n" + sb); if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        internal static StageRockBacks EnsureStageRockBacks(bool force = false)
        {
            var have = AssetDatabase.LoadAssetAtPath<StageRockBacks>(RockBacksPath);
            if (!PCContent || AssetDatabase.LoadAssetAtPath<GameObject>(MeadowCliffDir + "/" + CliffNames[0] + ".FBX") == null)
            {
                if (have != null) { AssetDatabase.DeleteAsset(RockBacksPath); Log("Stage rock backs: removed (not a PC content pass, or no store files)"); }
                return null;
            }
            if (!force && have != null && have.closed.Length > 0 && System.Array.TrueForAll(have.closed, m => m != null)) return have;
            EnsureFolders();
            if (!AssetDatabase.IsValidFolder(Root + "/Resources")) AssetDatabase.CreateFolder(Root, "Resources");
            string prefix = WorldKit.MeshPrefix; WorldKit.MeshPrefix = "";
            var open = new List<Mesh>(); var closed = new List<Mesh>();
            try
            {
                foreach (var name in CliffNames)      // (the woods' stones, beech_forest_stones, are closed as they come)
                {
                    var v = LoadVariant(MeadowCliffDir, name, null); if (v == null) continue;
                    for (int l = 0; l < 3; l++)
                    {
                        var src = v.lods[l]; if (src == null || open.Contains(src)) continue;
                        var m = CloseBehind(src, v.pre, "RB_" + name + "_LOD" + l, out var said);
                        Log("Rock backs: " + said);
                        if (m != null) { open.Add(src); closed.Add(WorldKit.SaveMesh(m, m.name)); }
                    }
                }
            }
            finally { WorldKit.MeshPrefix = prefix; }
            var a = have != null ? have : ScriptableObject.CreateInstance<StageRockBacks>();
            a.open = open.ToArray(); a.closed = closed.ToArray();
            if (have == null) AssetDatabase.CreateAsset(a, RockBacksPath);
            EditorUtility.SetDirty(a); AssetDatabase.SaveAssets();
            return a;
        }

        /// <summary>
        /// The shell with its open rims closed. Every rim goes on over its own edge and back into the hill, away from the side the shell
        /// faces, a little down, and meets behind. The new stone wears the scan itself: each strip takes the picture of the shell just
        /// inside its edge, turned over at the edge like a page - the same size, so nothing is drawn out, and no seam at the rim - and
        /// folds to and fro where it is long, so it stays on that part of the sheet. Same slot, same material, no further draw.
        /// </summary>
        static Mesh CloseBehind(Mesh src, Matrix4x4 pre, string name, out string said)
        {
            var nrm = ReadNormals(src); var uv = ReadUV(src); int subs = src.subMeshCount; said = name + ": could not be read";
            Vector3[] vv = null; var idx = new List<int>[subs]; var all = new List<int>();
            for (int s = 0; s < subs; s++) { if (!TreeKit.Read(src, s, out var w, out var t)) return null; vv = w; idx[s] = new List<int>(t); all.AddRange(t); }
            if (vv == null || uv == null || uv.Length != vv.Length) return null;
            var P = new Vector3[vv.Length]; var used = new HashSet<int>(all); float yMin = 1e9f, yMax = -1e9f; foreach (int i in used) { P[i] = pre.MultiplyPoint3x4(vv[i]); yMin = Mathf.Min(yMin, P[i].y); yMax = Mathf.Max(yMax, P[i].y); }
            float tall = yMax - yMin, grid = tall * 2e-4f;
            // one number for all corners at one place (the sheet's islands split them)
            var at = new Dictionary<Vector3Int, int>(); var id = new int[vv.Length];
            foreach (int i in used) { var k = new Vector3Int(Mathf.RoundToInt(P[i].x / grid), Mathf.RoundToInt(P[i].y / grid), Mathf.RoundToInt(P[i].z / grid)); if (!at.TryGetValue(k, out int q)) at[k] = q = i; id[i] = q; }
            var edge = new Dictionary<(int, int), int>(); Vector3 front = Vector3.zero; float area = 0f, uvArea = 0f;
            for (int q = 0; q + 2 < all.Count; q += 3)
            {
                int a = all[q], b = all[q + 1], c = all[q + 2]; if (id[a] == id[b] || id[b] == id[c] || id[c] == id[a]) continue;
                var n = Vector3.Cross(P[b] - P[a], P[c] - P[a]); front += n; area += n.magnitude * 0.5f; uvArea += Mathf.Abs((uv[b].x - uv[a].x) * (uv[c].y - uv[a].y) - (uv[c].x - uv[a].x) * (uv[b].y - uv[a].y)) * 0.5f;
                for (int e = 0; e < 3; e++) edge[(id[all[q + e]], id[all[q + (e + 1) % 3]])] = q + e;
            }
            // (which way the shell faces: by its corners' normals, so a mirrored node matrix does not turn it round)
            Vector3 face = Vector3.zero; if (nrm != null) foreach (int i in used) face += pre.MultiplyVector(nrm[i]); if (face.sqrMagnitude < 1e-6f) face = front; face.y = 0f; face.Normalize();
            float turn = nrm != null && Vector3.Dot(front, Sum(nrm, used, pre)) < 0f ? -1f : 1f;      // (the winding against the normals: only for the new corners' normals)
            Vector3 back = (-face + Vector3.down * 0.22f).normalized; float deep = tall * 0.75f, rho = Mathf.Sqrt(uvArea / Mathf.Max(area, 1e-6f));
            var next = new Dictionary<int, List<(int to, int corner)>>(); int rims = 0; float rimM = 0f;
            foreach (var e in edge) if (!edge.ContainsKey((e.Key.Item2, e.Key.Item1))) { if (!next.TryGetValue(e.Key.Item1, out var l)) next[e.Key.Item1] = l = new List<(int, int)>(); l.Add((e.Key.Item2, e.Value)); }
            var pv = new List<Vector3>(vv); var pn = new List<Vector3>(nrm ?? new Vector3[vv.Length]); var pu = new List<Vector2>(uv); var add = new List<int>();
            var cols = src.isReadable && src.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Color) ? new List<Color>(src.colors) : null; var inv = pre.inverse; int loops = 0, before = all.Count / 3;
            float[] ringT = { 0f, 0.08f, 0.30f, 0.60f, 1f }, ringUv = { 0f, 0.08f, 0.30f, 0f, 0.30f };      // (the way back, and where on the sheet: to and fro)
            while (next.Count > 0)
            {
                int start = -1; foreach (var k in next.Keys) { start = k; break; }
                var loop = new List<(int a, int b, int corner)>(); int now = start;
                while (next.TryGetValue(now, out var outs)) { var o = outs[outs.Count - 1]; outs.RemoveAt(outs.Count - 1); if (outs.Count == 0) next.Remove(now); loop.Add((now, o.to, o.corner)); now = o.to; if (now == start) break; }
                if (now != start || loop.Count < 3) continue;      // (a stray seam, not a rim)
                int L = loop.Count; float round = 0f; Vector3 mid = Vector3.zero; foreach (var e in loop) { round += (P[e.b] - P[e.a]).magnitude; mid += P[e.a]; } mid /= L;
                bool hole = round < tall * 0.35f; loops++; if (!hole) { rims++; rimM += round; }
                // over the edge: which way the surface runs on past each corner
                var over = new Vector3[L];
                for (int i = 0; i < L; i++) { var e = loop[i]; int q = e.corner - e.corner % 3; var c = P[all[q + (e.corner - q + 2) % 3]]; var d = (P[e.b] - P[e.a]).normalized; var o = -((c - P[e.a]) - d * Vector3.Dot(c - P[e.a], d)).normalized; over[i] += o; over[(i + 1) % L] += o; }
                int R = hole ? 1 : ringT.Length; var ring = new Vector3[R, L];
                for (int r = 0; r < R; r++) for (int i = 0; i < L; i++)
                {
                    float t = hole ? 0f : ringT[r]; var o = over[i].normalized; o -= back * Mathf.Min(0f, Vector3.Dot(o, back));
                    var p = P[loop[i].a] + back * (deep * t) + o * (deep * 0.09f * (1f - Mathf.Exp(-t / 0.08f)));
                    ring[r, i] = t > 0.5f ? Vector3.Lerp(p, mid + back * (deep * t), 0.35f * (t - 0.5f) * 2f) : p;
                }
                Vector3 end = Vector3.zero; for (int i = 0; i < L; i++) end += ring[R - 1, i]; end /= L;
                // the new corners' normals: the strips' own, soft from strip to strip
                var soft = new Vector3[R, L]; void N(int r, int i, Vector3 n) => soft[r, i % L] += n;
                for (int i = 0; i < L; i++)
                {
                    int j = (i + 1) % L;
                    for (int r = 0; r + 1 < R; r++) { var n = Vector3.Cross(ring[r, i] - ring[r, j], ring[r + 1, i] - ring[r, j]) + Vector3.Cross(ring[r + 1, i] - ring[r, j], ring[r + 1, j] - ring[r, j]); N(r, i, n); N(r, j, n); N(r + 1, i, n); N(r + 1, j, n); }
                    var m = Vector3.Cross(ring[R - 1, i] - ring[R - 1, j], end - ring[R - 1, j]); N(R - 1, i, m); N(R - 1, j, m);
                }
                int Corner(Vector3 p, Vector3 n, Vector2 u, int like) { pv.Add(inv.MultiplyPoint3x4(p)); pn.Add(inv.MultiplyVector(n * turn).normalized); pu.Add(u); cols?.Add(cols[like]); return pv.Count - 1; }
                for (int i = 0; i < L; i++)
                {
                    int j = (i + 1) % L; var e = loop[i]; int q = e.corner - e.corner % 3, ca = all[e.corner], cb = all[q + (e.corner - q + 1) % 3], cc = all[q + (e.corner - q + 2) % 3];
                    Vector3 A = P[ca], B = P[cb], C = P[cc], d = B - A; float ab = d.magnitude; d /= Mathf.Max(ab, 1e-6f); float ce = Vector3.Dot(C - A, d), ct = ((C - A) - d * ce).magnitude;
                    // the sheet a metre along the edge, and a metre inwards from it (at the scan's own size, square to each other)
                    Vector2 Ue = (uv[cb] - uv[ca]) / Mathf.Max(ab, 1e-6f), Ut = ct > 1e-5f ? (uv[cc] - uv[ca] - Ue * ce) / ct : new Vector2(-Ue.y, Ue.x);
                    Ue = Ue.normalized * Mathf.Clamp(Ue.magnitude, rho * 0.75f, rho * 1.35f); var sq = new Vector2(-Ue.y, Ue.x); Ut = sq * (Vector2.Dot(sq, Ut) < 0f ? -1f : 1f);
                    Vector2 Uv(Vector3 p, Vector3 from, Vector2 u0, float down) => u0 + Ue * Vector3.Dot(p - from, d) + Ut * down;
                    if (hole) { var n = Vector3.Cross(A - B, mid - B); int x = Corner(A, n, uv[ca], ca), y = Corner(B, n, uv[cb], cb), z = Corner(mid, n, Uv(mid, A, uv[ca], ((mid - A) - d * Vector3.Dot(mid - A, d)).magnitude), ca); add.AddRange(new[] { y, x, z }); continue; }
                    float sa = 0f, sb = 0f; int pa = Corner(A, soft[0, i], uv[ca], ca), pb = Corner(B, soft[0, j], uv[cb], cb); float su = 0f;
                    for (int r = 1; r < R; r++)
                    {
                        Vector3 a1 = ring[r, i], b1 = ring[r, j], ga = a1 - ring[r - 1, i], gb = b1 - ring[r - 1, j];
                        float la = (ga - d * Vector3.Dot(ga, d)).magnitude, lb = (gb - d * Vector3.Dot(gb, d)).magnitude, way = ringUv[r] >= ringUv[r - 1] ? 1f : -1f; sa += la * way; sb += lb * way; su += 0f;
                        int na = Corner(a1, soft[r, i], Uv(a1, A, uv[ca], sa), ca), nb = Corner(b1, soft[r, j], Uv(b1, A, uv[ca], sb), cb);
                        add.AddRange(new[] { pb, pa, na, pb, na, nb }); pa = na; pb = nb;
                    }
                    int ec = Corner(end, back, Uv(end, A, uv[ca], sa - ((end - ring[R - 1, i]) - d * Vector3.Dot(end - ring[R - 1, i], d)).magnitude), ca); add.AddRange(new[] { pb, pa, ec });
                }
            }
            if (add.Count == 0) { said = name + ": already closed"; return null; }
            idx[0].AddRange(add);
            var o2 = new Mesh { name = name, indexFormat = pv.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            o2.SetVertices(pv); o2.SetNormals(pn); o2.SetUVs(0, pu); if (cols != null) o2.SetColors(cols); o2.subMeshCount = subs; for (int s = 0; s < subs; s++) o2.SetTriangles(idx[s], s, false); o2.RecalculateBounds();
            said = $"{name}: {rims} open rims, {rimM:0.0} m, {loops - rims} small holes; {before} -> {before + add.Count / 3} triangles, {tall:0.0} m tall, back {deep:0.0} m";
            return o2;
        }
        static Vector3 Sum(Vector3[] n, HashSet<int> used, Matrix4x4 pre) { var s = Vector3.zero; foreach (int i in used) s += pre.MultiplyVector(n[i]); return s; }
    }
}
