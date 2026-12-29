using System.Collections.Generic;
using PSXRacing.City;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing
{
    // ======================================================================
    //  THE STRIP IN A FEW DRAWS (strip148, 2026-12-28): its paving, its paint and its stands come in 77 pieces over the city's tiles, 209 draws when
    //  one sees them all, and from the boulevard one does: 3.3 ms of the render call in the editor for a place in the grass. Here the pieces of a
    //  kind are one mesh for the near half (to 300 m down the track) and one for the far half, a draw a material. While a tile under a half is not
    //  there yet, its pieces are drawn as before; colliders and shadows stay with the pieces either way. The same corners, the same materials: nothing
    //  looks different. PSX_DRAGWHOLE=0: pieces only.
    // ======================================================================
    public sealed partial class DragStrip
    {
        sealed class Whole { public MeshRenderer r; public DragSite.Mat[] mats; public int[] of; public int over; public bool on, cast; }
        /// <summary>What stands in many like pieces beside the site's own (fence, the drivers' things): the corners, noted as they are made.</summary>
        static readonly List<(int at, Vector3 pos, List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> t, string kind, Material mat, bool cast)> loose = new List<(int, Vector3, List<Vector3>, List<Vector3>, List<Vector2>, List<int>, string, Material, bool)>();
        static void Loose(string kind, Vector3 pos, List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> t, Material mat, bool cast) { if (InOne) loose.Add((stood.Length - 1, pos, v, n, uv, t, kind, mat, cast)); }
        static readonly List<Whole> wholes = new List<Whole>();
        static readonly List<(int[] of, Mesh mesh, DragSite.Mat[] mats, Vector3 at)> inOne = new List<(int[], Mesh, DragSite.Mat[], Vector3)>();
        static readonly bool InOne = System.Environment.GetEnvironmentVariable("PSX_DRAGWHOLE") != "0"; const float HalfS = 300f;
        static readonly (DragSite.Kind kind, int half)[] Halves = { (DragSite.Kind.Paving, 0), (DragSite.Kind.Paving, 1), (DragSite.Kind.Paint, 0), (DragSite.Kind.Paint, 1), (DragSite.Kind.Thing, 0), (DragSite.Kind.Thing, 1) };
        /// <summary>How many of the wholes are drawn now, of how many (the tools).</summary>
        public static (int on, int of) WholesNow { get { int n = 0; foreach (var w in wholes) if (w.on) n++; return (n, wholes.Count); } }

        /// <summary>One mesh out of the pieces of a kind and a half: made ahead with the others, kept like them.</summary>
        static void MakeWhole(int which)
        {
            var (kind, half) = Halves[which]; var P = site.Pieces; var of = new List<int>(); int nv = 0;
            for (int i = 0; i < P.Length; i++)
            {
                if (P[i].kind != kind) continue; var mid = P[i].at + meshes[i].bounds.center; if ((site.Strip(mid.x, mid.z).x < HalfS ? 0 : 1) != half) continue;
                of.Add(i); nv += P[i].v.Length;
            }
            if (of.Count < 2) return;
            // (paving and paint from one corner: the paint lies on its paving to the last bit)
            var at = site.World(half == 0 ? -150f : 750f, 0f, 0f); at = new Vector3(Mathf.Round(at.x), 0f, Mathf.Round(at.z));
            var v = new List<Vector3>(nv); var n = new List<Vector3>(nv); var uv = new List<Vector2>(nv); var mats2 = new List<DragSite.Mat>(); var idx = new List<List<int>>();
            foreach (int i in of)
            {
                var p = P[i]; int o = v.Count; var by = p.at - at; foreach (var a in p.v) v.Add(a + by); n.AddRange(p.n); uv.AddRange(p.uv);
                foreach (var (mat, start, count) in p.subs)
                {
                    int k = mats2.IndexOf(mat); if (k < 0) { k = mats2.Count; mats2.Add(mat); idx.Add(new List<int>()); }
                    var to = idx[k]; for (int q = 0; q < count; q++) to.Add(o + p.idx[start + q]);
                }
            }
            var m = new Mesh { name = "DragStrip whole " + kind + " " + half, hideFlags = HideFlags.DontSave }; if (nv > 65000) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.subMeshCount = idx.Count; for (int k = 0; k < idx.Count; k++) m.SetIndices(idx[k], MeshTopology.Triangles, k, false); m.RecalculateBounds();
            if (kind == DragSite.Kind.Paint) { var white = new Color32[nv]; for (int i = 0; i < nv; i++) white[i] = new Color32(255, 255, 255, 255); m.colors32 = white; }
            m.UploadMeshData(true); inOne.Add((of.ToArray(), m, mats2.ToArray(), at));
        }

        static void StandWhole()
        {
            wholes.Clear(); loose.Clear(); SunShadows.ShadowStandIns.RemoveWhere(r => r == null); if (!InOne) return;
            foreach (var (of, mesh, m, at) in inOne)
            {
                var go = new GameObject(mesh.name) { layer = site.Pieces[of[0]].kind == DragSite.Kind.Thing ? 0 : CityWorld.RoadLayer }; go.transform.SetParent(root.transform, false); go.transform.position = at;
                go.AddComponent<MeshFilter>().sharedMesh = mesh; var r = go.AddComponent<MeshRenderer>(); r.sharedMaterials = Worn(m); r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off; r.enabled = false; SunShadows.Exclude(go);   // (the pieces cast)
                int over = 0; foreach (int i in of) over |= under[i]; wholes.Add(new Whole { r = r, mats = m, of = of, over = over, cast = site.Pieces[of[0]].kind == DragSite.Kind.Thing });
            }
        }
        /// <summary>Last of all: the noted things, one mesh a kind. It lives and dies with the strip.</summary>
        static void StandLoose()
        {
            while (loose.Count > 0)
            {
                var a = loose[0]; var mine = loose.FindAll(q => q.kind == a.kind); loose.RemoveAll(q => q.kind == a.kind); if (mine.Count < 2 || a.mat == null) continue;
                var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>(); int over = 0; var of = new int[mine.Count];
                for (int i = 0; i < of.Length; i++) { var q = mine[i]; int o = v.Count; var by = q.pos - a.pos; foreach (var p in q.v) v.Add(p + by); n.AddRange(q.n); uv.AddRange(q.uv); foreach (int k in q.t) t.Add(o + k); of[i] = q.at; over |= under[q.at]; }
                var m = new Mesh { name = "DragStrip whole " + a.kind, hideFlags = HideFlags.DontSave }; if (v.Count > 65000) m.indexFormat = IndexFormat.UInt32;
                var white = new Color32[v.Count]; for (int i = 0; i < white.Length; i++) white[i] = new Color32(255, 255, 255, 255); m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.colors32 = white; m.SetTriangles(t, 0); m.RecalculateBounds(); m.UploadMeshData(true);
                var go = new GameObject(m.name); go.transform.SetParent(root.transform, false); go.transform.position = a.pos; go.AddComponent<MeshFilter>().sharedMesh = m; go.AddComponent<DragShade>().mesh = m; var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = a.mat;
                r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off; if (!a.cast) { r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; } r.enabled = false; SunShadows.Exclude(go); wholes.Add(new Whole { r = r, of = of, over = over, cast = a.cast });
            }
        }
        static Material[] Worn(DragSite.Mat[] m) { var a = new Material[m.Length]; for (int i = 0; i < a.Length; i++) a[i] = mats[(int)m[i]]; return a; }

        /// <summary>For the tools: the pieces drawn one by one, as before.</summary>
        public static bool PiecesOnly { get => piecesOnly; set { if (piecesOnly == value) return; piecesOnly = value; if (root != null) PickWholes(shown); } }
        static bool piecesOnly;

        /// <summary>The whole where every tile under it stands, else the pieces (now: the tiles that stand).</summary>
        static void PickWholes(int now)
        {
            foreach (var w in wholes)
            {
                bool all = (w.over & ~now) == 0 && !piecesOnly; if (all == w.on || w.r == null) continue; w.on = all; w.r.enabled = all;
                foreach (int i in w.of)
                {
                    var r = stood[i].GetComponent<MeshRenderer>(); if (r == null) continue; r.enabled = !all;
                    if (w.cast) { if (all) SunShadows.ShadowStandIns.Add(r); else SunShadows.ShadowStandIns.Remove(r); }
                }
            }
        }
        static void DressWholes() { foreach (var w in wholes) if (w.r != null && w.mats != null) w.r.sharedMaterials = Worn(w.mats); }
    }
}
