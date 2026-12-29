using System.Collections.Generic;
using PSXRacing.City;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing
{
    // ======================================================================
    //  THE STRIP IN A FEW DRAWS (strip148, 2026-12-28): its paving, its paint and its stands come in 77 pieces over the city's tiles, 209 draws when
    //  one sees them all, and from the boulevard one sees most: 3.3 ms of the render call in the editor for a place in the grass. Here all pieces of
    //  a kind are one mesh, a draw a material; the fence and the drivers' things the same way. Which pieces are in it follows the tiles that stand, in
    //  the very frame, as it did with single pieces: the corners stay on the card, only the list of triangles is laid anew (a few times on the way
    //  in). Colliders and shadows stay with the pieces. The same corners, the same materials: nothing looks different. PSX_DRAGWHOLE=0: pieces.
    // ======================================================================
    public sealed partial class DragStrip
    {
        sealed class Whole
        {
            public Mesh mesh; public MeshRenderer r; public Vector3 at; public DragSite.Mat[] mats; public int subs; public bool cast, pieces = true;
            public int[] of; public int[][][] tri;   // (a piece's place in stood; its triangles, a list a material, null where it has none of it)
            public bool[] seen; public int laidFor = -1;   // (the tiles its list of triangles is for)
        }
        static readonly List<Whole> wholes = new List<Whole>(), kept = new List<Whole>();   // (kept: the site's own, made once)
        static readonly bool InOne = System.Environment.GetEnvironmentVariable("PSX_DRAGWHOLE") != "0";
        static readonly DragSite.Kind[] Kinds = { DragSite.Kind.Paving, DragSite.Kind.Paint, DragSite.Kind.Thing };
        const MeshUpdateFlags Quiet = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds;
        /// <summary>For the tools: how many wholes there are, how often a list of triangles was laid, the longest time that took.</summary>
        public static int Wholes => wholes.Count;
        public static int Laid { get; private set; }
        public static double LaidWorstMs { get; private set; }
        public static double LaidMs { get; private set; }

        static Whole Sew(string name, List<Vector3> v, List<Vector3> n, List<Vector2> uv, int subs, int[] of, int[][][] tri, Vector3 at, bool cast)
        {
            var m = new Mesh { name = "DragStrip whole " + name, hideFlags = HideFlags.DontSave }; m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv);
            var white = new Color32[v.Count]; for (int i = 0; i < white.Length; i++) white[i] = new Color32(255, 255, 255, 255); m.colors32 = white;   // (the rubber's and the wire's shader reads it)
            int all = 0; foreach (var p in tri) foreach (var t in p) if (t != null) all += t.Length;
            // (bounds from the corners: the list of triangles is empty until the first tile stands)
            Vector3 lo = v[0], hi = v[0]; foreach (var p in v) { lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p); } var b = new Bounds(); b.SetMinMax(lo, hi);
            m.SetIndexBufferParams(all, IndexFormat.UInt32); m.subMeshCount = subs; m.bounds = b;
            return new Whole { mesh = m, at = at, subs = subs, of = of, tri = tri, cast = cast };
        }

        /// <summary>One mesh out of the pieces of a kind: made ahead with the others, kept like them.</summary>
        static void MakeWhole(int which)
        {
            var kind = Kinds[which]; var P = site.Pieces; var of = new List<int>(); int nv = 0; for (int i = 0; i < P.Length; i++) if (P[i].kind == kind) { of.Add(i); nv += P[i].v.Length; }
            if (of.Count < 2) return;
            // (paving and paint from one corner: the paint lies on its paving to the last bit)
            var at = site.World(300f, 0f, 0f); at = new Vector3(Mathf.Round(at.x), 0f, Mathf.Round(at.z));
            var v = new List<Vector3>(nv); var n = new List<Vector3>(nv); var uv = new List<Vector2>(nv); var m = new List<DragSite.Mat>(); var tri = new int[of.Count][][];
            foreach (int i in of) foreach (var sub in P[i].subs) if (!m.Contains(sub.mat)) m.Add(sub.mat);
            for (int j = 0; j < tri.Length; j++)
            {
                var p = P[of[j]]; int o = v.Count; var by = p.at - at; foreach (var a in p.v) v.Add(a + by); n.AddRange(p.n); uv.AddRange(p.uv); tri[j] = new int[m.Count][];
                foreach (var (mat, start, count) in p.subs)
                {
                    int k = m.IndexOf(mat), was = tri[j][k]?.Length ?? 0; var t = tri[j][k]; System.Array.Resize(ref t, was + count); for (int q = 0; q < count; q++) t[was + q] = o + p.idx[start + q]; tri[j][k] = t;
                }
            }
            var w = Sew(kind.ToString(), v, n, uv, m.Count, of.ToArray(), tri, at, kind == DragSite.Kind.Thing); w.mats = m.ToArray(); kept.Add(w);
        }

        static void StandWhole()
        {
            wholes.Clear(); loose.Clear(); SunShadows.ShadowStandIns.RemoveWhere(r => r == null); if (!InOne) return;
            foreach (var w in kept) { StandOne(w, site.Pieces[w.of[0]].kind == DragSite.Kind.Thing ? 0 : CityWorld.RoadLayer); w.r.sharedMaterials = Worn(w.mats); }
        }
        static GameObject StandOne(Whole w, int layer)
        {
            var go = new GameObject(w.mesh.name) { layer = layer }; go.transform.SetParent(root.transform, false); go.transform.position = w.at; go.AddComponent<MeshFilter>().sharedMesh = w.mesh; w.r = go.AddComponent<MeshRenderer>();
            w.r.lightProbeUsage = LightProbeUsage.Off; w.r.reflectionProbeUsage = ReflectionProbeUsage.Off; w.r.enabled = false; w.seen = null; w.pieces = true; SunShadows.Exclude(go); wholes.Add(w); return go;   // (the pieces cast)
        }
        static Material[] Worn(DragSite.Mat[] m) { var a = new Material[m.Length]; for (int i = 0; i < a.Length; i++) a[i] = mats[(int)m[i]]; return a; }

        /// <summary>What stands in many like pieces beside the site's own (fence, the drivers' things): the corners, noted as they are made.</summary>
        static readonly List<(int at, Vector3 pos, List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> t, string kind, Material mat, bool cast)> loose = new List<(int, Vector3, List<Vector3>, List<Vector3>, List<Vector2>, List<int>, string, Material, bool)>();
        static void Loose(string kind, Vector3 pos, List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> t, Material mat, bool cast) { if (InOne) loose.Add((stood.Length - 1, pos, v, n, uv, t, kind, mat, cast)); }
        /// <summary>Last of all: the noted things, one mesh a kind. It lives and dies with the strip.</summary>
        static void StandLoose()
        {
            while (loose.Count > 0)
            {
                var a = loose[0]; var mine = loose.FindAll(q => q.kind == a.kind); loose.RemoveAll(q => q.kind == a.kind); if (mine.Count < 2 || a.mat == null) continue;
                var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new int[mine.Count][][]; var of = new int[mine.Count];
                for (int i = 0; i < of.Length; i++) { var q = mine[i]; int o = v.Count; var by = q.pos - a.pos; foreach (var p in q.v) v.Add(p + by); n.AddRange(q.n); uv.AddRange(q.uv); var t = q.t.ToArray(); for (int k = 0; k < t.Length; k++) t[k] += o; tri[i] = new[] { t }; of[i] = q.at; }
                var w = Sew(a.kind, v, n, uv, 1, of, tri, a.pos, a.cast); StandOne(w, 0).AddComponent<DragShade>().mesh = w.mesh; w.r.sharedMaterial = a.mat; if (!a.cast) { w.r.shadowCastingMode = ShadowCastingMode.Off; w.r.receiveShadows = false; }
            }
        }

        /// <summary>For the tools: does each whole hold the triangles of its standing pieces, no more and no fewer?</summary>
        public static string Truth()
        {
            string bad = ""; long sum = 0; foreach (var w in wholes)
            {
                long want = 0, has = 0; int up = 0; foreach (int i in w.of) if (stood[i].activeSelf) { up++; var m = stood[i].GetComponent<MeshFilter>().sharedMesh; for (int k = 0; k < m.subMeshCount; k++) want += m.GetIndexCount(k); }
                if (up > 0) for (int k = 0; k < w.mesh.subMeshCount; k++) has += w.mesh.GetIndexCount(k); sum += has; if (has != want) bad += $" {w.mesh.name}: {has / 3} of {want / 3} triangles, {up} of {w.of.Length} pieces;";
            }
            return (bad == "" ? $"every whole holds its standing pieces ({sum / 3} triangles)" : "WRONG:" + bad) + $", tiles {shown:X}";
        }
        /// <summary>For the tools: the pieces drawn one by one, as before.</summary>
        public static bool PiecesOnly { get => piecesOnly; set { if (piecesOnly == value) return; piecesOnly = value; if (root != null) PickWholes(shown, true); } }
        static bool piecesOnly;

        /// <summary>Each whole draws the pieces over the tiles that stand (now), and they themselves no more. On the road one whole a frame: a tile comes and
        /// goes at the edge of what the city draws, a thousand yards off.</summary>
        static void PickWholes(int now, bool all)
        {
            foreach (var w in wholes)
            {
                if (w.r == null || w.laidFor == now && w.pieces == piecesOnly) continue;
                w.laidFor = now; var clock = System.Diagnostics.Stopwatch.StartNew();
                if (w.pieces != piecesOnly)
                {
                    w.pieces = piecesOnly; foreach (int i in w.of) { var r = stood[i].GetComponent<MeshRenderer>(); if (r == null) continue; r.enabled = piecesOnly; if (w.cast) { if (piecesOnly) SunShadows.ShadowStandIns.Remove(r); else SunShadows.ShadowStandIns.Add(r); } }
                }
                Lay(w, now); if (piecesOnly) w.r.enabled = false; DragPace.Note("a list of triangles laid anew", clock.Elapsed.TotalMilliseconds); if (!all) return;
            }
        }
        static void Lay(Whole w, int now)
        {
            bool same = w.seen != null, any = false; if (!same) w.seen = new bool[w.of.Length];
            for (int j = 0; j < w.of.Length; j++) { bool up = (under[w.of[j]] & now) != 0; any |= up; if (w.seen[j] != up) { w.seen[j] = up; same = false; } }
            w.r.enabled = any; if (same || !any) return;
            var clock = System.Diagnostics.Stopwatch.StartNew(); int all = 0; for (int j = 0; j < w.of.Length; j++) if (w.seen[j]) foreach (var t in w.tri[j]) if (t != null) all += t.Length;
            var a = new NativeArray<int>(all, Allocator.Temp, NativeArrayOptions.UninitializedMemory); var from = new int[w.subs + 1]; int n = 0;
            for (int k = 0; k < w.subs; k++) { from[k] = n; for (int j = 0; j < w.of.Length; j++) { var t = w.seen[j] ? w.tri[j][k] : null; if (t == null) continue; NativeArray<int>.Copy(t, 0, a, n, t.Length); n += t.Length; } }
            from[w.subs] = n; w.mesh.SetIndexBufferData(a, 0, 0, n, Quiet); a.Dispose(); var b = w.mesh.bounds; int nv = w.mesh.vertexCount;
            for (int k = 0; k < w.subs; k++) w.mesh.SetSubMesh(k, new SubMeshDescriptor(from[k], from[k + 1] - from[k]) { bounds = b, firstVertex = 0, vertexCount = nv }, Quiet);
            Laid++; LaidMs += clock.Elapsed.TotalMilliseconds; LaidWorstMs = System.Math.Max(LaidWorstMs, clock.Elapsed.TotalMilliseconds);
        }
        static void DressWholes() { foreach (var w in wholes) if (w.r != null && w.mats != null) w.r.sharedMaterials = Worn(w.mats); }
    }
}
