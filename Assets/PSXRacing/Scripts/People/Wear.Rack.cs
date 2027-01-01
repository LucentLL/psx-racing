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
                lo = Vector3.Min(lo, v[i]); hi = Vector3.Max(hi, v[i]);
            }
            var peg = new Vector3((lo.x + hi.x) * 0.5f, hi.y, (lo.z + hi.z) * 0.5f); for (int i = 0; i < n; i++) v[i] -= peg;
            var mesh = new Mesh { name = "Rack " + id, hideFlags = HideFlags.DontSave, vertices = v, normals = nn, uv = p.uv }; mesh.SetTriangles(p.idx, 0); mesh.RecalculateBounds();
            var c = cloths[id]; h = new Hung { piece = p, mesh = mesh, size = hi - lo, color = c.c, mask = c.m, soft = c.s }; return true;
        }

        /// <summary>He has left the shop.</summary>
        public static void ShopShut() { Shop = false; hangTo = null; if (Users == 0) Close(); }
    }
}
