using System.Collections.Generic;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing
{
    // ======================================================================
    //  THE SIGN ON THE BOULEVARD (dragstrip145, 2026-12-26). What a driver sees of a drag strip first, by day and at night, is its tall sign at
    //  the entrance: a cabinet on two posts, the name on a plastic face lit from behind, a board of bulbs under it (tools/dragstrip/sign.py
    //  draws both in one picture; DragRun.Place is the name). It comes and goes with the tile it stands on, like every piece of the strip.
    // ======================================================================
    public sealed partial class DragStrip
    {
        /// <summary>Beside the service drive's mouth, behind the pole line (its wires run at s -575): s, t of its middle, metres.</summary>
        const float SignS = -565.6f, SignT = -132.5f, SignWide = 8f, SignHigh = 4f, SignClear = 6.2f, SignDeep = 0.62f;
        static GameObject gate; static int gateUnder;
        /// <summary>A tree that stands between the boulevard's lanes and the big sign's faces: nobody plants there, and nobody lets one grow.</summary>
        internal static bool HidesSign(Vector2 st) => st.x < SignS + 5.5f && Mathf.Abs(st.y - SignT) < 42f;

        static void StandGate()
        {
            gate = null; gateUnder = 0; var tex = Resources.Load<Texture2D>("DragStrip/drag_sign"); if (tex == null) { Debug.LogWarning("[DragStrip] no picture for the sign on the boulevard"); return; }
            float foot = site.Lawn(SignS, SignT) - 0.25f; var o = site.World(SignS, SignT, foot); var across = site.Down; var n = site.Right; var up = Vector3.up;   // (its faces look up and down the boulevard)
            gate = new GameObject("Drag sign"); gate.transform.SetParent(root.transform, false); gate.transform.position = o;
            float y0 = SignClear + 0.25f, mid = y0 + 0.5f * SignHigh, x = 0.5f * SignWide, z = 0.5f * SignDeep; const float post = 0.23f, at = 2.45f;
            var steel = new Form(); for (int i = -1; i <= 1; i += 2) steel.Block(across * (at * i) + up * (0.5f * y0), across * post, up * (0.5f * y0), n * post);
            Part("posts", steel, mats[(int)DragSite.Mat.Metal]);
            var box = new Form(); box.Block(up * mid, across * (x + 0.07f), up * (0.5f * SignHigh + 0.07f), n * z); Part("cabinet", box, mats[(int)DragSite.Mat.Black]);
            var feet = new Form(); for (int i = -1; i <= 1; i += 2) feet.Block(across * (at * i) + up * 0.18f, across * 0.48f, up * 0.30f, n * 0.48f); Part("footings", feet, mats[(int)DragSite.Mat.Cast]);
            var face = new Form();
            for (int i = -1; i <= 1; i += 2)
            {
                Vector3 f = n * i, r = Vector3.Cross(up, -f), c = up * mid + f * (z + 0.02f); int k = face.v.Count;
                face.v.Add(c - r * x - up * (0.5f * SignHigh)); face.v.Add(c - r * x + up * (0.5f * SignHigh)); face.v.Add(c + r * x + up * (0.5f * SignHigh)); face.v.Add(c + r * x - up * (0.5f * SignHigh));
                face.uv.Add(new Vector2(0f, 0f)); face.uv.Add(new Vector2(0f, 1f)); face.uv.Add(new Vector2(1f, 1f)); face.uv.Add(new Vector2(1f, 0f)); for (int q = 0; q < 4; q++) face.n.Add(f); face.t.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 3 });
            }
            var mat = new Material(mats[(int)DragSite.Mat.Lens]) { name = "DragStrip sign", hideFlags = HideFlags.DontSave, mainTexture = tex }; mat.SetColor("_Color", Color.white); mat.SetFloat("_Emission", 1f);   // (lit by the hour, like every lens here)
            Part("faces", face, mat);
            for (int i = -1; i <= 1; i += 2)
            {
                var c = new GameObject("post") { layer = CityWorld.SolidLayer }; c.transform.SetParent(gate.transform, false); c.transform.SetPositionAndRotation(o + across * (at * i), Quaternion.LookRotation(site.Down));
                var b = c.AddComponent<BoxCollider>(); b.center = up * (0.5f * y0); b.size = new Vector3(0.96f, y0, 0.96f);
            }
            gateUnder = TilesUnder(o, new Bounds(up * mid, new Vector3(1f, 1f, 1f)));
        }
        static void Part(string name, Form f, Material mat)
        {
            var go = new GameObject("Drag sign " + name); go.transform.SetParent(gate.transform, false); go.AddComponent<MeshFilter>().sharedMesh = f.Mesh("Drag sign " + name); var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat;
        }

        sealed class Form
        {
            public readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>(); public readonly List<Vector2> uv = new List<Vector2>(); public readonly List<int> t = new List<int>();
            /// <summary>A box about <paramref name="at"/>: three half edges.</summary>
            public void Block(Vector3 at, Vector3 x, Vector3 y, Vector3 z) { Face(at, z, x, y); Face(at, -z, x, y); Face(at, x, z, y); Face(at, -x, z, y); Face(at, y, x, z); Face(at, -y, x, z); }
            void Face(Vector3 at, Vector3 m, Vector3 a, Vector3 b)
            {
                int i = v.Count; v.Add(at + m - a - b); v.Add(at + m - a + b); v.Add(at + m + a + b); v.Add(at + m + a - b); for (int k = 0; k < 4; k++) n.Add(m.normalized);
                float w = 2f * a.magnitude, h = 2f * b.magnitude; uv.Add(new Vector2(0f, 0f)); uv.Add(new Vector2(0f, h)); uv.Add(new Vector2(w, h)); uv.Add(new Vector2(w, 0f));   // (metres, like the site's own meshes)
                bool flip = Vector3.Dot(Vector3.Cross(b, a + b), m) < 0f; t.AddRange(flip ? new[] { i, i + 2, i + 1, i, i + 3, i + 2 } : new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }
            /// <summary>A round pole from a to b, six sides.</summary>
            public void Pole(Vector3 a, Vector3 b, float r)
            {
                var d = b - a; float len = d.magnitude; d /= len; var x = Vector3.Cross(d, Mathf.Abs(d.y) > 0.9f ? Vector3.forward : Vector3.up).normalized; var y = Vector3.Cross(d, x); int i = v.Count; const int N = 6;
                for (int k = 0; k <= N; k++) { float w = k * 2f * Mathf.PI / N; var o = x * Mathf.Cos(w) + y * Mathf.Sin(w); v.Add(a + o * r); v.Add(b + o * r); n.Add(o); n.Add(o); uv.Add(new Vector2(k * r, 0f)); uv.Add(new Vector2(k * r, len)); }
                for (int k = 0; k < N; k++) { int q = i + 2 * k; t.AddRange(new[] { q, q + 2, q + 3, q, q + 3, q + 1 }); }
                int c = v.Count; for (int k = 0; k < N; k++) { float w = k * 2f * Mathf.PI / N; v.Add(b + (x * Mathf.Cos(w) + y * Mathf.Sin(w)) * r); n.Add(d); uv.Add(Vector2.zero); }
                for (int k = 1; k + 1 < N; k++) t.AddRange(new[] { c, c + k, c + k + 1 });
            }
            public Mesh Mesh(string name, bool white = false) { var m = new Mesh { name = name, hideFlags = HideFlags.DontSave }; m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); if (white) { var w = new Color32[v.Count]; for (int i = 0; i < w.Length; i++) w[i] = new Color32(255, 255, 255, 255); m.colors32 = w; } m.SetTriangles(t, 0); m.RecalculateBounds(); m.UploadMeshData(true); return m; }
        }
    }
}
