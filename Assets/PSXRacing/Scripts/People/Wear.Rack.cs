using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.People
{
    // A garment by itself, as it hangs in a shop (ShopRoom.cs, the clothing shop): the wardrobe's shape on a middle body standing easy, its own three pictures.
    public static partial class Wear
    {
        /// <summary>The shop is open: every garment's pictures stay in memory until he has left.</summary>
        public static bool Shop;

        public sealed class Hung { public Piece piece; public Mesh mesh; public Vector3 size; public Texture2D color, mask, soft; }

        static Vector3[] hangFrom, hangTo; static Quaternion[] hangTurn; static readonly Look hangLook = new Look();

        /// <summary>One frame of its coming (<paramref name="now"/>: all of it). True: it is here, or this build has no such piece (<paramref name="h"/> is null then).
        /// Its mesh hangs from (0, 0, 0): the middle of its highest edge; it is the caller's to destroy.</summary>
        public static bool Hang(string id, bool now, out Hung h)
        {
            h = null; if (!Ready) return true; if (!Open(now)) return false; var p = Find(id); if (p == null) return true; if (!Fetch(id, now)) return false; Unpack(p); var l = hangLook; float wide = Wide(l);
            if (hangTo == null)
            {
                hangFrom = new Vector3[bones]; for (int i = 0; i < bones; i++) hangFrom[i] = Place(boneAt[i], boneGrow, i * 6, l, wide, 0f);
                var f = new PeopleKit.Figure { bones = bones, loops = Blend(l) }; var to = new Vector3[bones]; hangTurn = new Quaternion[bones]; f.Pose(Mathf.Max(0, f.LoopOf(PeopleKit.Stand)), 0f, to, hangTurn); hangTo = to;
            }
            int n = p.corners; var v = new Vector3[n]; var nn = new Vector3[n]; Vector3 lo = Vector3.one * 99f, hi = -lo;
            for (int i = 0; i < n; i++)
            {
                var q = Place(p.v[i], p.grow, i * 6, l, wide, 0f); var m = new Vector3(-p.n[i].x, p.n[i].z, -p.n[i].y); var w = p.w[i]; Vector3 a = default, b = default; float all = 0f;
                void Add(int bone, float share) { if (share <= 0f) return; all += share; a += share * (hangTo[bone] + hangTurn[bone] * (q - hangFrom[bone])); b += share * (hangTurn[bone] * m); }
                Add(w.boneIndex0, w.weight0); Add(w.boneIndex1, w.weight1); Add(w.boneIndex2, w.weight2); Add(w.boneIndex3, w.weight3); v[i] = all > 0f ? a / all : q; nn[i] = all > 0f ? b.normalized : m;
            }
            var c = cloths[id]; var idx = System.Array.ConvertAll(p.idx, x => (int)x); if (p.slot == Top || p.slot == Bottom) idx = OnHanger(v, p.uv, idx, c.m); foreach (int i in idx) { lo = Vector3.Min(lo, v[i]); hi = Vector3.Max(hi, v[i]); }
            var peg = new Vector3((lo.x + hi.x) * 0.5f, hi.y, (lo.z + hi.z) * 0.5f); for (int i = 0; i < n; i++) v[i] -= peg;
            var mesh = new Mesh { name = "Rack " + id, hideFlags = HideFlags.DontSave, vertices = v, normals = nn, uv = p.uv }; mesh.SetTriangles(idx, 0); mesh.RecalculateBounds();
            h = new Hung { piece = p, mesh = mesh, size = hi - lo, color = c.c, mask = c.m, soft = c.s }; return true;
        }

        /// <summary>What is on the hanger: no skin, and nothing that only an arm or a leg would hold up (gloves, a watch, wristbands, socks).</summary>
        static int[] OnHanger(Vector3[] v, Vector2[] uv, int[] idx, Texture2D mask)
        {
            if (mask == null || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return idx;
            const int N = 256; var rt = RenderTexture.GetTemporary(N, N, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear); Graphics.Blit(mask, rt); var was = RenderTexture.active; RenderTexture.active = rt;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false, true); t.ReadPixels(new Rect(0, 0, N, N), 0, 0); RenderTexture.active = was; RenderTexture.ReleaseTemporary(rt); var px = t.GetPixels32(); if (Application.isPlaying) Object.Destroy(t); else Object.DestroyImmediate(t);
            bool Skin(Vector2 q) => px[Mathf.Clamp((int)((q.y - Mathf.Floor(q.y)) * N), 0, N - 1) * N + Mathf.Clamp((int)((q.x - Mathf.Floor(q.x)) * N), 0, N - 1)].r > 107;
            // corners at one place are one point; what hangs together by its cloth is one part
            var at = new Dictionary<Vector3Int, int>(); var point = new int[v.Length]; for (int i = 0; i < v.Length; i++) { var k = Vector3Int.RoundToInt(v[i] * 5000f); if (!at.TryGetValue(k, out int o)) at[k] = o = i; point[i] = o; }
            var up = new int[v.Length]; for (int i = 0; i < up.Length; i++) up[i] = i; int Root(int i) { while (up[i] != i) { up[i] = up[up[i]]; i = up[i]; } return i; }
            var cloth = new List<int>(idx.Length); for (int k = 0; k + 2 < idx.Length; k += 3) { int a = idx[k], b = idx[k + 1], c = idx[k + 2]; if (Skin((uv[a] + uv[b] + uv[c]) / 3f) && Skin(uv[a]) && Skin(uv[b]) && Skin(uv[c])) continue; cloth.Add(a); cloth.Add(b); cloth.Add(c); up[Root(point[a])] = Root(point[b]); up[Root(point[b])] = Root(point[c]); }
            var area = new Dictionary<int, float>(); int main = -1; for (int k = 0; k < cloth.Count; k += 3) { int r = Root(point[cloth[k]]); area.TryGetValue(r, out float s); area[r] = s + Vector3.Cross(v[cloth[k + 1]] - v[cloth[k]], v[cloth[k + 2]] - v[cloth[k]]).magnitude; } foreach (var a in area) if (main < 0 || a.Value > area[main]) main = a.Key; if (main < 0) return idx;
            var of = new Dictionary<int, List<Vector3>>(); for (int i = 0; i < v.Length; i++) if (point[i] == i) { int r = Root(i); if (!area.ContainsKey(r)) continue; if (!of.TryGetValue(r, out var l)) of[r] = l = new List<Vector3>(); l.Add(v[i]); }
            float high = -99f; foreach (var q in of[main]) high = Mathf.Max(high, q.y); var gone = new HashSet<int>();
            foreach (var a in area)
            {
                if (a.Key == main || a.Value > 0.15f * area[main]) continue; var l = of[a.Key]; float near = 99f; var lo = Vector3.one * 99f; var hi = -lo; foreach (var q in l) { lo = Vector3.Min(lo, q); hi = Vector3.Max(hi, q); }
                for (int i = 0; i < l.Count && near > 0.0004f; i += Mathf.Max(1, l.Count / 40)) foreach (var q in of[main]) near = Mathf.Min(near, (q - l[i]).sqrMagnitude);
                if (near > 0.0004f || hi.y - lo.y > 0.12f && Mathf.Abs(lo.x + hi.x) > 0.38f && (lo.y + hi.y) * 0.5f < high - 0.38f) gone.Add(a.Key);
            }
            var keep = new List<int>(cloth.Count); for (int k = 0; k < cloth.Count; k++) if (!gone.Contains(Root(point[cloth[k]]))) keep.Add(cloth[k]); return keep.ToArray();
        }

        /// <summary>He has left the shop.</summary>
        public static void ShopShut() { Shop = false; hangTo = null; if (Users == 0) Close(); }
    }
}
