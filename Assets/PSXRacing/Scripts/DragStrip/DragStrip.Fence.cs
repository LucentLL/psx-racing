using System.Collections.Generic;
using PSXRacing.City;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing
{
    // ======================================================================
    //  THE DRIVE IN (dragstrip145, 2026-12-26). What says "this way" and "you are inside": a low sign with an arrow at the drive's mouth, one
    //  face for each way along the boulevard (tools/dragstrip/turn.py draws both), and six feet of chain link on steel posts down either side.
    //  The mesh is one picture of four diamonds, 2 inches each, blended and not cut out: close it is wire, far off a thin veil, never sparkle.
    //  It is drawn by the smoke's shader (lit by the hour, the lamps and the beams from both sides). All of it comes and goes with the tiles.
    // ======================================================================
    public sealed partial class DragStrip
    {
        /// <summary>The drive's middle at s, as the plan has it.</summary>
        internal static float DriveMid(float s) => -153f + (s + 566f) * 24f / 361f;
        const float TurnS = -574.5f, TurnT = -164f, TurnWide = 2.6f, TurnHigh = 1.3f, TurnClear = 1.15f;
        /// <summary>The runs of fence: from s to s, how far off the drive's middle.</summary>
        internal static readonly (float a, float b, float off)[] Runs = { (-547f, -471f, -8.2f), (-457f, -219f, -8.2f), (-547f, -217f, 9.0f) };
        const float Bay = 3.05f, Tall = 1.83f;
        /// <summary>No tree through the fence.</summary>
        internal static bool OnFence(Vector2 st)
        {
            foreach (var (a, b, off) in Runs) if (st.x > a - 1f && st.x < b + 1f && Mathf.Abs(st.y - DriveMid(st.x) - off) < 1.5f) return true;
            return Mathf.Abs(st.x - TurnS) < 2.5f && Mathf.Abs(st.y - TurnT) < 14f;   // (nor before the low sign)
        }
        static Material wire, turnFace; static Texture2D link;

        static void StandDrive()
        {
            StandTurn();
            if (wire == null) { var sh = Shader.Find("PSX/Decal"); if (sh != null) { wire = new Material(sh) { name = "DragStrip chain link", hideFlags = HideFlags.DontSave, mainTexture = Link(), renderQueue = 2990 }; wire.SetColor("_Tint", Color.white); wire.SetFloat("_Lit", 1f); } }
            foreach (var (a, b, off) in Runs)
            {
                // (in lengths of about sixty metres, so that a tile's coming and going takes no more than its own)
                int bays = Mathf.RoundToInt((b - a) / Bay); const int per = 20;
                for (int k = 0; k < bays; k += per) Length(a, off, (b - a) / bays, k, Mathf.Min(bays, k + per), k == 0, k + per >= bays);
            }
        }

        /// <summary>One length of fence: the posts, the rail along their tops, the wire below, the mesh; and one wall for the wheels a bay.</summary>
        static void Length(float s0, float off, float bay, int from, int to, bool first, bool last)
        {
            Vector3 P(int i) { float s = s0 + bay * i, t = DriveMid(s) + off; return site.World(s, t, DragTree.Foot(site, s, t)); }
            var at = P((from + to) / 2); var steel = new Form(); var mesh = new Form(); var up = Vector3.up; var solid = new GameObject("Drag fence solid") { layer = CityWorld.SolidLayer }; solid.transform.SetParent(root.transform, false); solid.transform.position = at;
            for (int i = from; i <= to; i++)
            {
                var p = P(i) - at; bool end = i == from && first || i == to && last;
                if (i < to || last) steel.Pole(p - up * 0.4f, p + up * (Tall + (end ? 0.09f : 0.02f)), end ? 0.044f : 0.030f);
                if (i == to) break;
                var q = P(i + 1) - at; steel.Pole(p + up * Tall, q + up * Tall, 0.021f); steel.Pole(p + up * 0.07f, q + up * 0.07f, 0.004f);
                // (the mesh hangs on the drive's side of the posts; its picture runs on from bay to bay, 14.4 cm a repeat)
                var side = Vector3.Cross(up, (q - p).normalized) * (off < 0f ? 0.036f : -0.036f); int n = mesh.v.Count; float u0 = i * Bay / Tile, u1 = (i + 1) * Bay / Tile, v1 = (Tall - 0.05f) / Tile;
                mesh.v.Add(p + side + up * 0.05f); mesh.v.Add(p + side + up * Tall); mesh.v.Add(q + side + up * Tall); mesh.v.Add(q + side + up * 0.05f);
                mesh.uv.Add(new Vector2(u0, 0f)); mesh.uv.Add(new Vector2(u0, v1)); mesh.uv.Add(new Vector2(u1, v1)); mesh.uv.Add(new Vector2(u1, 0f)); for (int k = 0; k < 4; k++) mesh.n.Add(side.normalized); mesh.t.AddRange(new[] { n, n + 1, n + 2, n, n + 2, n + 3 });
                var box = new GameObject("bay") { layer = CityWorld.SolidLayer }; box.transform.SetParent(solid.transform, false); box.transform.localPosition = (p + q) * 0.5f + up * (Tall * 0.5f); box.transform.localRotation = Quaternion.LookRotation(q - p, up);
                box.AddComponent<BoxCollider>().size = new Vector3(0.24f, Tall, (q - p).magnitude);
            }
            Take(solid, at, new Bounds(Vector3.zero, new Vector3(1f, 1f, 1f)));
            Thing("Drag fence posts", at, steel.Mesh("Drag fence posts"), mats[(int)DragSite.Mat.Metal], true); Loose("fence posts", at, steel.v, steel.n, steel.uv, steel.t, mats[(int)DragSite.Mat.Metal], true);
            if (wire != null) { var m = mesh.Mesh("Drag fence mesh", true); Thing("Drag fence mesh", at, m, wire, false); Loose("fence mesh", at, mesh.v, mesh.n, mesh.uv, mesh.t, wire, false); }
        }
        const float Tile = 0.1437f;   // (two diamonds of 2 inches, corner to corner)

        static void Thing(string name, Vector3 at, Mesh m, Material mat, bool shade)
        {
            var go = new GameObject(name); go.transform.SetParent(root.transform, false); go.transform.position = at; go.AddComponent<MeshFilter>().sharedMesh = m;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            if (!shade) { r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; SunShadows.Exclude(go); }
            Take(go, at, m.bounds);
        }
        /// <summary>It shows and goes with the tiles beneath it.</summary>
        static void Take(GameObject go, Vector3 at, Bounds b) { int n = stood.Length; System.Array.Resize(ref stood, n + 1); System.Array.Resize(ref under, n + 1); stood[n] = go; under[n] = TilesUnder(at, b); }

        static void StandTurn()
        {
            var tex = Resources.Load<Texture2D>("DragStrip/drag_turn"); if (tex == null) { Debug.LogWarning("[DragStrip] no picture for the sign at the drive"); return; }
            float foot = site.Lawn(TurnS, TurnT); var at = site.World(TurnS, TurnT, foot); var across = site.Down; var n = site.Right; var up = Vector3.up; float mid = TurnClear + 0.5f * TurnHigh, x = 0.5f * TurnWide, y = 0.5f * TurnHigh;
            var steel = new Form(); for (int i = -1; i <= 1; i += 2) steel.Pole(across * (0.95f * i) - up * 0.4f, across * (0.95f * i) + up * (TurnClear + TurnHigh - 0.06f), 0.038f); steel.Block(up * mid, across * x, up * y, n * 0.012f);
            Thing("Drag turn posts", at, steel.Mesh("Drag turn posts"), mats[(int)DragSite.Mat.Metal], true);
            var face = new Form();
            for (int i = -1; i <= 1; i += 2)
            {
                // (who reads the face that looks up t drives down it and has the strip on his right: the picture's upper half)
                Vector3 f = n * i, r = Vector3.Cross(up, -f), c = up * mid + f * 0.052f; int k = face.v.Count; float v = i > 0 ? 0.5f : 0f;
                face.v.Add(c - r * x - up * y); face.v.Add(c - r * x + up * y); face.v.Add(c + r * x + up * y); face.v.Add(c + r * x - up * y);
                face.uv.Add(new Vector2(0f, v)); face.uv.Add(new Vector2(0f, v + 0.5f)); face.uv.Add(new Vector2(1f, v + 0.5f)); face.uv.Add(new Vector2(1f, v)); for (int q = 0; q < 4; q++) face.n.Add(f); face.t.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 3 });
            }
            if (turnFace == null) turnFace = new Material(mats[(int)DragSite.Mat.Fascia]) { name = "DragStrip turn", hideFlags = HideFlags.DontSave, mainTexture = tex, mainTextureScale = Vector2.one };
            turnFace.SetColor("_Color", Color.white);
            Thing("Drag turn faces", at, face.Mesh("Drag turn faces"), turnFace, false);
            var box = new GameObject("Drag turn solid") { layer = CityWorld.SolidLayer }; box.transform.SetParent(root.transform, false); box.transform.SetPositionAndRotation(at, Quaternion.LookRotation(site.Down)); var bc = box.AddComponent<BoxCollider>(); bc.center = up * (0.5f * (TurnClear + TurnHigh)); bc.size = new Vector3(0.3f, TurnClear + TurnHigh, 2.1f);
            Take(box, at, new Bounds(Vector3.zero, Vector3.one));
        }

        /// <summary>Two by two diamonds of zinc wire on nothing; seamless both ways (every wire is a whole number of repeats long).</summary>
        static Texture2D Link()
        {
            if (link != null) return link; const int N = 128; var px = new Color[N * N]; const float half = 0.0019f / Tile;   // (9 gauge: 3.8 mm across)
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = (x + 0.5f) / N, v = (y + 0.5f) / N, a = 0f, lum = 0.5f;
                    for (int w = 0; w < 2; w++)
                    {
                        float k = (w == 0 ? u + v : u - v) * 2f, d = (k - Mathf.Round(k)) * 0.5f * 0.7071f;   // (metres of the picture from the nearest wire's middle)
                        float c = Mathf.Clamp01((half - Mathf.Abs(d)) * N + 0.5f); if (c <= 0f) continue;
                        // over and under in turn where two cross; the light from above on the round of the wire
                        float other = (w == 0 ? u - v : u + v) * 2f; bool over = ((Mathf.RoundToInt(k) + Mathf.RoundToInt(other)) & 1) == w; float round = Mathf.Sqrt(Mathf.Clamp01(1f - d * d / (half * half))), l = 0.50f + 0.34f * round * (0.7f + 0.3f * Mathf.Clamp(-d / half, -1f, 1f));
                        if (over || a <= 0f) { lum = Mathf.Lerp(lum, l, a <= 0f ? 1f : c); }
                        a = Mathf.Max(a, c);
                    }
                    px[y * N + x] = new Color(lum, lum, lum * 0.99f, a);
                }
            // (the holes take the wire's own gray, or the smaller pictures would mix in black)
            link = new Texture2D(N, N, TextureFormat.RGBA32, true) { name = "DragStrip chain link", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8, hideFlags = HideFlags.DontSave };
            for (int i = 0; i < px.Length; i++) if (px[i].a <= 0f) px[i] = new Color(0.68f, 0.68f, 0.67f, 0f);
            link.SetPixels(px); link.Apply(true, true); return link;
        }
    }
}
