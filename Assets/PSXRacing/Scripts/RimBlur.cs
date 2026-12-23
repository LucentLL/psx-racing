using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace PSXRacing
{
    /// <summary>
    /// A ROLLING RIM BLURS (the owner 12-22: "the wheels/tires don't seem to
    /// rotate at the accurate speeds, matching their cars"). The turn was right;
    /// what a screen shows of it was not: at 60 pictures a second a five-spoke
    /// wheel turns half way to its next spoke between two of them at about 26
    /// mph, and from there the eye sees it slow down, stand still and run
    /// backwards. An eye, or a camera, sees such a rim as a blurred disc.
    ///
    /// So each rim gets its own picture averaged over the whole turn, made once
    /// from its mesh and its sheet (<see cref="Bake"/>, Resources/RimBlur), and
    /// the sharp face gives way to it by how far the wheel turns BETWEEN TWO
    /// PICTURES, counted in spokes: from a fifth of the way to the next spoke,
    /// all of it before half way, where the eye starts to see it run backwards.
    /// A closed, painted face takes the picture in its own draw. An open rim's
    /// spokes give way to a disc in front of them, see-through where the gaps
    /// are, so the brake and the arch stay visible behind. Every disc of every
    /// car is ONE instanced draw in a pass of its own, put in the frame by
    /// SpeedBlurFeature (12-23: a renderer each cost the processor 0.3 ms for
    /// eight cars even drawn together: culled, sorted and gathered one by one).
    /// Player, rivals, traffic and replay hand in each wheel's turning speed
    /// (<see cref="Rate"/>); a parked, slow or locked wheel stays sharp.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RimBlur : MonoBehaviour
    {
        /// <summary>LAB row ROLLING RIMS BLUR (PSX_RIMBLUR=0/1). OFF: every rim sharp at every speed, as before.</summary>
        public static bool On = Default;
        public static bool Default
        {
            get
            {
                string e = System.Environment.GetEnvironmentVariable("PSX_RIMBLUR");
                return e == "1";
            }
        }

        /// <summary>How much of a tyre's radius the picture covers: the rim and the foot of the sidewall (a 35-profile
        /// tyre's rim ends at 0.75).</summary>
        const float DrawnShare = 0.80f;
        /// <summary>The fade, in spokes turned between two pictures.</summary>
        const float FadeFrom = 0.20f, FadeTo = 0.42f;
        /// <summary>The eye's own exposure: more pictures a second than this do not make a rim sharper.</summary>
        const float EyeSeconds = 1f / 60f;
        const int Steps = 48;            // the fade's steps: a property block is written only when it moves by one
        const int LineTexels = 64, MaxRims = 96, SharpPx = 256;
        const int PaintedSpokes = 7;     // a painted face's spokes are not counted: five to ten, blurred a little early

        // ------------------------------------------------------------------
        //  One rim design
        // ------------------------------------------------------------------
        sealed class Shape
        {
            public bool ok, open;        // open: gaps, or spokes standing proud - it needs the disc
            public float radius;         // mesh units, the drawn part
            public float opening;        // where the gaps end, share of radius
            public int spokes;
            public Mesh face;            // the outer face, for the picture
            public Vector4 h0, h1, h2, h3;   // how far out the disc stands, ring by ring (14 / 15 the barrel band's ends)
            public float barrel;         // the barrel's radius behind the spokes, mesh units; 0 none found
            public float lip;            // the barrel's front stretch, between the spokes' feet: cut with them from this depth out
            public float xLo, xHi;
        }
        struct Key : System.IEquatable<Key>
        {
            public EntityId mesh, tex, orm; public bool hd;
            public bool Equals(Key o) => mesh == o.mesh && tex == o.tex && orm == o.orm && hd == o.hd;
            public override bool Equals(object o) => o is Key k && Equals(k);
            public override int GetHashCode() => (mesh.GetHashCode() * 397) ^ tex.GetHashCode();
        }
        static readonly Dictionary<EntityId, Shape> shapes = new Dictionary<EntityId, Shape>();
        static readonly Dictionary<Key, int> lines = new Dictionary<Key, int>();
        static Texture2D atlas;
        static Material bakeMat, discMat;
        static bool failed;
        static readonly int RimId = Shader.PropertyToID("_PSXRim"), RimOId = Shader.PropertyToID("_PSXRimO"),
                            TexId = Shader.PropertyToID("_PSXRimTex"), DullId = Shader.PropertyToID("_Dull"),
                            OrmId = Shader.PropertyToID("_CarHDORM"), MaskId = Shader.PropertyToID("_CarMatMask"),
                            MaskOnId = Shader.PropertyToID("_CarMatMaskOn"), RawId = Shader.PropertyToID("_MainTexRaw"),
                            BoxId = Shader.PropertyToID("_RimBox"), HdId = Shader.PropertyToID("_RimHD"),
                            SharpId = Shader.PropertyToID("_RimSharp"),
                            H0Id = Shader.PropertyToID("_PSXRimH0"), H1Id = Shader.PropertyToID("_PSXRimH1"),
                            H2Id = Shader.PropertyToID("_PSXRimH2"), H3Id = Shader.PropertyToID("_PSXRimH3");
        /// <summary>For the checks: rims baked, discs drawn this session.</summary>
        public static int Baked => lines.Count;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Fresh()
        {
            shapes.Clear(); lines.Clear(); cars.Clear(); discPass = null; discBlock = null; NoDiscs = false;
            atlas = null; bakeMat = null; discMat = null; discMesh = null; failed = false; dtShown = EyeSeconds; dtFrame = -1;
            On = Default;
        }

        static bool Ready()
        {
            if (failed) return false;
            if (atlas != null && bakeMat != null && discMat != null) return true;
            var bake = Shader.Find("Hidden/PSX/RimBake");
            if (bake == null) bake = Resources.Load<Shader>("RimBlur/PSXRimBake");
            var disc = Resources.Load<Material>("RimBlur/RollingRim");   // (PSX/CarPaint, instanced: a material of the build, or its variant is stripped)
            const CopyTextureSupport need = CopyTextureSupport.RTToTexture;
            if (bake == null || !bake.isSupported || disc == null || !SystemInfo.supportsInstancing || SystemInfo.supportedRenderTargetCount < 3 ||
                (SystemInfo.copyTextureSupport & need) == 0 || !SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf))
            {
                failed = true;
                Debug.Log("[RimBlur] off on this device: no way to make the rims' pictures");
                return false;
            }
            bakeMat = new Material(bake) { hideFlags = HideFlags.HideAndDontSave };
            atlas = new Texture2D(LineTexels, MaxRims * 3, TextureFormat.RGBAHalf, false, true)
            { name = "RimPictures", hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            atlas.Apply(false, true);
            lines.Clear();
            // ONE material and one mesh for every disc of every car, so that they go in one draw: which rim, how far and
            // what shape is each renderer's own block, and nothing but instanced values stands in it
            discMat = new Material(disc) { name = "RimDisc", hideFlags = HideFlags.HideAndDontSave, renderQueue = (int)RenderQueue.Transparent - 60, enableInstancing = true };
            discMat.SetShaderPassEnabled("PSXCarSeen", false);
            discMat.SetFloat("_PSXBlS", (float)BlendMode.SrcAlpha); discMat.SetFloat("_PSXBlD", (float)BlendMode.OneMinusSrcAlpha);
            discMat.SetFloat("_PSXBlSA", (float)BlendMode.Zero); discMat.SetFloat("_PSXBlDA", (float)BlendMode.One);
            discMat.SetFloat("_PSXZWrite", 0f);
            discMat.SetFloat(DullId, 1f);
            Shader.SetGlobalTexture(TexId, atlas);
            return true;
        }

        // ------------------------------------------------------------------
        //  The shape: where the face stands, where it is open
        // ------------------------------------------------------------------
        const int Px = 160, Bins = 40, Turns = 144;

        static Shape ShapeOf(Mesh m)
        {
            var id = m.GetEntityId();
            if (shapes.TryGetValue(id, out var s) && (!s.ok || s.face != null)) return s;
            s = new Shape();
            shapes[id] = s;
            if (!m.isReadable || m.vertexCount == 0) { Debug.Log("[RimBlur] " + m.name + " cannot be read: its rim stays sharp"); return s; }
            var v = m.vertices; var n = m.normals; var uv = m.uv; var tri = m.triangles;
            if (n.Length != v.Length || uv.Length != v.Length) return s;
            var b = m.bounds;
            float R = Mathf.Max(b.extents.y, b.extents.z) * DrawnShare;
            if (R < 0.01f) return s;
            s.radius = R; s.xLo = b.min.x; s.xHi = b.max.x;

            // the outer face (+x), square on, into a small depth grid
            var z = new float[Px * Px];
            for (int i = 0; i < z.Length; i++) z[i] = float.NegativeInfinity;
            var face = new List<int>(tri.Length);
            float k = Px * 0.5f / R;
            for (int t = 0; t < tri.Length; t += 3)
            {
                Vector3 a = v[tri[t]], c = v[tri[t + 1]], d = v[tri[t + 2]];
                if (Vector3.Cross(c - a, d - a).x <= 0f) continue;
                face.Add(tri[t]); face.Add(tri[t + 1]); face.Add(tri[t + 2]);
                float x0 = a.z * k + Px * 0.5f, y0 = a.y * k + Px * 0.5f, x1 = c.z * k + Px * 0.5f, y1 = c.y * k + Px * 0.5f,
                      x2 = d.z * k + Px * 0.5f, y2 = d.y * k + Px * 0.5f;
                float area = (x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0);
                if (Mathf.Abs(area) < 1e-6f) continue;
                int lx = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(x0, Mathf.Min(x1, x2)))), hx = Mathf.Min(Px - 1, Mathf.CeilToInt(Mathf.Max(x0, Mathf.Max(x1, x2)))),
                    ly = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(y0, Mathf.Min(y1, y2)))), hy = Mathf.Min(Px - 1, Mathf.CeilToInt(Mathf.Max(y0, Mathf.Max(y1, y2))));
                for (int y = ly; y <= hy; y++)
                    for (int x = lx; x <= hx; x++)
                    {
                        float px = x + 0.5f, py = y + 0.5f;
                        float w1 = ((px - x0) * (y2 - y0) - (x2 - x0) * (py - y0)) / area, w2 = ((x1 - x0) * (py - y0) - (px - x0) * (y1 - y0)) / area;
                        if (w1 < 0f || w2 < 0f || w1 + w2 > 1f) continue;
                        float h = a.x + (c.x - a.x) * w1 + (d.x - a.x) * w2;
                        if (h > z[y * Px + x]) z[y * Px + x] = h;
                    }
            }
            if (face.Count == 0) return s;

            // round each radius: how much is there, how far out it stands
            var top = new float[Bins]; var cover = new float[Bins]; var deep = new float[Bins];
            int ring = -1; float ringOff = 1f;
            for (int r = 0; r < Bins; r++)
            {
                float hi = float.NegativeInfinity, lo = float.PositiveInfinity; int hit = 0;
                for (int q = 0; q < Turns; q++)
                {
                    float h = At(z, (r + 0.5f) / Bins, q);
                    if (float.IsNegativeInfinity(h)) continue;
                    hit++; if (h > hi) hi = h; if (h < lo) lo = h;
                }
                top[r] = hi; cover[r] = hit / (float)Turns; deep[r] = hit > 0 ? hi - lo : 0f;
                float ru = (r + 0.5f) / Bins;
                if (ru > 0.92f) continue;
                if (cover[r] < 0.985f || deep[r] > 0.012f) { s.open = true; if (cover[r] < 0.985f) s.opening = (r + 1.5f) / Bins; }
                if (cover[r] > 0.1f && cover[r] < 0.95f && Mathf.Abs(cover[r] - 0.5f) < ringOff) { ringOff = Mathf.Abs(cover[r] - 0.5f); ring = r; }
            }
            s.spokes = ring >= 0 ? CountSpokes(z, ring) : PaintedSpokes;

            // the disc: a lathe over the outermost points
            for (int r = 0; r < Bins; r++)
                if (float.IsNegativeInfinity(top[r]))
                {
                    int u = r; while (u < Bins && float.IsNegativeInfinity(top[u])) u++;
                    top[r] = u < Bins ? top[u] : (r > 0 ? top[r - 1] : 0f);
                }
            s.face = new Mesh { name = m.name + " outer face", hideFlags = HideFlags.HideAndDontSave };
            s.face.vertices = v; s.face.normals = n; s.face.uv = uv; s.face.triangles = face.ToArray();
            s.face.UploadMeshData(true);
            if (s.open)
            {
                var h = new float[16];
                h[0] = top[0];
                for (int g = 1; g <= DiscRings; g++)
                {
                    int at = Mathf.Clamp(Mathf.RoundToInt(g / (float)DiscRings * Bins - 0.5f), 0, Bins - 1);
                    h[g] = Mathf.Max(top[at], Mathf.Max(top[Mathf.Max(0, at - 1)], top[Mathf.Min(Bins - 1, at + 1)]));
                }
                // the barrel: what faces the axle behind the spokes. Its feet leave holes in it when they go; a round
                // band just behind it closes them.
                float area = 0f, sum = 0f, back = float.PositiveInfinity, front = float.NegativeInfinity;
                for (int t = 0; t < tri.Length; t += 3)
                {
                    Vector3 a = v[tri[t]], c = v[tri[t + 1]], d = v[tri[t + 2]], nn = Vector3.Cross(c - a, d - a), mid = (a + c + d) / 3f;
                    float w = nn.magnitude, rm = Mathf.Sqrt(mid.y * mid.y + mid.z * mid.z);
                    if (w < 1e-9f || rm < 0.5f * R || rm > R || (nn.y * mid.y + nn.z * mid.z) > -0.7f * w * rm) continue;
                    float far = 0f;
                    foreach (var p in new[] { a, c, d }) { far = Mathf.Max(far, Mathf.Sqrt(p.y * p.y + p.z * p.z)); back = Mathf.Min(back, p.x); front = Mathf.Max(front, p.x); }
                    area += w; sum += w * far;
                }
                if (area > 0.02f * R * R && front - back > 0.02f * R) { s.barrel = sum / area * 1.004f; h[14] = Mathf.Min(front, h[DiscRings]); h[15] = back; s.lip = front - 0.4f * (front - back); }
                s.h0 = new Vector4(h[0], h[1], h[2], h[3]); s.h1 = new Vector4(h[4], h[5], h[6], h[7]);
                s.h2 = new Vector4(h[8], h[9], h[10], h[11]); s.h3 = new Vector4(h[12], h[13], h[14], h[15]);
            }
            s.ok = true;
            return s;
        }

        const int DiscRings = 13, DiscRound = 48;
        static Mesh discMesh;
        /// <summary>The one disc mesh: unit rings and the barrel's band, their depth (uv.x) and radius each wheel's own
        /// (PSXRimDiscVert).</summary>
        static Mesh DiscMesh()
        {
            if (discMesh != null) return discMesh;
            var v = new List<Vector3> { Vector3.zero }; var n = new List<Vector3> { Vector3.right }; var uv = new List<Vector2> { Vector2.zero };
            var tri = new List<int>();
            float flat = 1f / Mathf.Cos(Mathf.PI / DiscRound);   // (the flats, not the corners, reach the radius)
            void Ring(float r, float x, bool band, int k)
            {
                for (int q = 0; q < DiscRound; q++)
                {
                    float an = q * Mathf.PI * 2f / DiscRound; var o = new Vector3(0f, Mathf.Sin(an), Mathf.Cos(an));
                    v.Add(new Vector3(x, o.y * r * flat, o.z * r * flat)); n.Add(band ? -o : Vector3.right); uv.Add(new Vector2(k, band ? 1f : 0f));
                }
            }
            for (int g = 1; g <= DiscRings; g++) Ring(g / (float)DiscRings, 0f, false, g);
            int b0 = v.Count; Ring(1f, 0f, true, 14);
            int b1 = v.Count; Ring(1f, -1f, true, 15);
            void Tri(int a, int c, int d)
            {
                // (the side its normal is on is the side that is drawn)
                if (Vector3.Dot(Vector3.Cross(v[c] - v[a], v[d] - v[a]), n[a]) > 0f) { tri.Add(a); tri.Add(c); tri.Add(d); }
                else { tri.Add(a); tri.Add(d); tri.Add(c); }
            }
            for (int q = 0; q < DiscRound; q++)   // the band first: the disc lies over it
            {
                int q1 = (q + 1) % DiscRound;
                Tri(b0 + q, b1 + q, b1 + q1); Tri(b0 + q, b1 + q1, b0 + q1);
            }
            for (int q = 0; q < DiscRound; q++)
            {
                int q1 = (q + 1) % DiscRound;
                Tri(0, 1 + q, 1 + q1);
                for (int g = 0; g + 1 < DiscRings; g++)
                {
                    int i0 = 1 + g * DiscRound, i1 = i0 + DiscRound;
                    Tri(i0 + q, i1 + q, i1 + q1); Tri(i0 + q, i1 + q1, i0 + q1);
                }
            }
            for (int i = 0; i < v.Count; i++) v[i] = new Vector3(0f, v[i].y, v[i].z);
            discMesh = new Mesh { name = "Rolling rims", hideFlags = HideFlags.HideAndDontSave };
            discMesh.SetVertices(v); discMesh.SetNormals(n); discMesh.SetUVs(0, uv); discMesh.SetTriangles(tri, 0);
            discMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2f);
            discMesh.UploadMeshData(true);
            return discMesh;
        }

        /// <summary>For the checks: what this rim is taken for.</summary>
        public static bool Look(Mesh wheel, out bool open, out int spokes, out float opening)
        {
            open = false; spokes = 0; opening = 0f;
            if (wheel == null) return false;
            var s = ShapeOf(wheel);
            open = s.open; spokes = s.spokes; opening = s.opening;
            return s.ok;
        }

        static float At(float[] z, float ru, int turn)
        {
            float an = turn * Mathf.PI * 2f / Turns, r = ru * Px * 0.5f;
            int x = Mathf.Clamp((int)(Px * 0.5f + Mathf.Cos(an) * r), 0, Px - 1), y = Mathf.Clamp((int)(Px * 0.5f + Mathf.Sin(an) * r), 0, Px - 1);
            return z[y * Px + x];
        }

        /// <summary>The strongest beat round one ring of the openings: 3 to 24 spokes.</summary>
        static int CountSpokes(float[] z, int ring)
        {
            int best = PaintedSpokes; float most = 0f;
            for (int n = 3; n <= 24; n++)
            {
                float re = 0f, im = 0f;
                for (int q = 0; q < Turns; q++)
                {
                    if (float.IsNegativeInfinity(At(z, (ring + 0.5f) / Bins, q))) continue;
                    float an = q * Mathf.PI * 2f / Turns * n; re += Mathf.Cos(an); im += Mathf.Sin(an);
                }
                float e = re * re + im * im;
                if (e > most * 1.15f) { most = e; best = n; }   // (the lower beat of two alike: a twin spoke is one)
            }
            return best;
        }

        // ------------------------------------------------------------------
        //  The picture
        // ------------------------------------------------------------------
        /// <summary>This rim's first line in the atlas, drawn on first need; -1 without one.</summary>
        static int LineOf(Shape s, Mesh m, Material mat)
        {
            var tex = mat.mainTexture;
            bool hd = mat.IsKeywordEnabled("PSX_CAR_HD");
            var orm = hd && mat.HasProperty(OrmId) ? mat.GetTexture(OrmId) : null;
            var key = new Key { mesh = m.GetEntityId(), tex = tex != null ? tex.GetEntityId() : default, orm = orm != null ? orm.GetEntityId() : default, hd = hd };
            if (lines.TryGetValue(key, out int at)) return at;
            if (lines.Count >= MaxRims)
            {
                // A long session through many cars: start the sheet again. Every wheel on screen asks for its line
                // again at its next step (Version).
                lines.Clear(); version++;
            }
            at = lines.Count * 3;
            Bake(s, mat, tex, orm, hd, at);
            lines[key] = at;
            return at;
        }
        static int version;

        static void Bake(Shape s, Material mat, Texture tex, Texture orm, bool hd, int line)
        {
            bakeMat.SetTexture("_MainTex", tex != null ? tex : Texture2D.whiteTexture);
            bakeMat.SetTextureScale("_MainTex", mat.mainTextureScale); bakeMat.SetTextureOffset("_MainTex", mat.mainTextureOffset);
            bakeMat.SetFloat(RawId, mat.HasProperty(RawId) ? mat.GetFloat(RawId) : 0f);
            bakeMat.SetColor("_Color", mat.HasProperty("_Color") ? mat.GetColor("_Color") : Color.white);
            bakeMat.SetFloat(HdId, hd ? 1f : 0f);
            bakeMat.SetTexture(OrmId, orm != null ? orm : Texture2D.whiteTexture);
            var mask = mat.HasProperty(MaskId) ? mat.GetTexture(MaskId) : null;
            bakeMat.SetTexture(MaskId, mask != null ? mask : Texture2D.blackTexture);
            bakeMat.SetFloat(MaskOnId, mask != null && mat.GetFloat(MaskOnId) > 0.5f ? 1f : 0f);
            bakeMat.SetVector(BoxId, new Vector4(1f / s.radius, s.xLo, 1f / Mathf.Max(1e-4f, s.xHi - s.xLo), 0f));

            var was = RenderTexture.active;
            var a = RenderTexture.GetTemporary(SharpPx, SharpPx, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            var b = RenderTexture.GetTemporary(SharpPx, SharpPx, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            var c = RenderTexture.GetTemporary(SharpPx, SharpPx, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            var one = RenderTexture.GetTemporary(LineTexels, 1, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            a.filterMode = b.filterMode = c.filterMode = FilterMode.Bilinear;
            a.wrapMode = b.wrapMode = c.wrapMode = TextureWrapMode.Clamp;
            var cmd = new CommandBuffer { name = "Rim picture" };
            cmd.SetRenderTarget(new RenderTargetIdentifier[] { a, b, c }, a.depthBuffer);
            cmd.ClearRenderTarget(true, true, Color.clear);
            cmd.DrawMesh(s.face, Matrix4x4.identity, bakeMat, 0, 0);
            for (int k = 0; k < 3; k++)
            {
                cmd.SetGlobalTexture(SharpId, k == 0 ? a : k == 1 ? b : c);
                cmd.SetRenderTarget(one);
                cmd.DrawProcedural(Matrix4x4.identity, bakeMat, 1, MeshTopology.Triangles, 3);
                cmd.CopyTexture(one, 0, 0, 0, 0, LineTexels, 1, atlas, 0, 0, 0, line + k);
            }
            Graphics.ExecuteCommandBuffer(cmd);
            cmd.Release();
            RenderTexture.active = was;
            RenderTexture.ReleaseTemporary(a); RenderTexture.ReleaseTemporary(b); RenderTexture.ReleaseTemporary(c); RenderTexture.ReleaseTemporary(one);
        }

        // ------------------------------------------------------------------
        //  One car
        // ------------------------------------------------------------------
        sealed class Wheel
        {
            public Transform t; public MeshFilter f; public MeshRenderer r;
            public float rate;                       // degrees a second, either way
            public int shown;                        // the fade's step on the renderer now
            public Mesh mesh; public Texture tex;    // what it was asked for with
            public Shape shape; public int line = -1, version;
            public float toMetres;
            public float gloss = 1f;                 // of the paint, as it stood when the picture was put on
            public bool lod;                         // near level of a car that has a far one
        }
        Wheel[] wheels = System.Array.Empty<Wheel>();
        static MaterialPropertyBlock block;

        /// <summary>The car's wheels (their turning transforms). Safe to call
        /// again after a re-dress; nulls are skipped.</summary>
        public static RimBlur Attach(GameObject car, IList<Transform> turning)
        {
            if (car == null || turning == null || !Application.isPlaying) return null;
            if (!car.TryGetComponent<RimBlur>(out var me)) me = car.AddComponent<RimBlur>();
            me.Take(turning);
            return me;
        }

        void Take(IList<Transform> turning)
        {
            wheels = new Wheel[turning.Count];
            for (int i = 0; i < wheels.Length; i++)
            {
                var t = turning[i];
                if (t == null) continue;
                var w = new Wheel { t = t };
                t.TryGetComponent(out w.f); t.TryGetComponent(out w.r);
                if (w.f != null && w.r != null) wheels[i] = w;
            }
        }

        /// <summary>A traffic shell: its four wheels and any axles past them.</summary>
        public static RimBlur AttachTraffic(GameObject car, Transform[] turning)
        {
            if (car == null || turning == null || !Application.isPlaying) return null;
            var more = car.GetComponentInChildren<TrafficExtraWheels>(true);
            if (more == null || more.wheels == null) return Attach(car, turning);
            var all = new List<Transform>(turning); all.AddRange(more.wheels);
            return Attach(car, all);
        }

        /// <summary>How fast wheel <paramref name="i"/> is turning, degrees a second.</summary>
        public void Rate(int i, float degPerSecond)
        {
            if (i < wheels.Length && wheels[i] != null) wheels[i].rate = Mathf.Abs(degPerSecond);
        }
        /// <summary>All of them alike (traffic).</summary>
        public void Rate(float degPerSecond)
        {
            degPerSecond = Mathf.Abs(degPerSecond);
            for (int i = 0; i < wheels.Length; i++) if (wheels[i] != null) wheels[i].rate = degPerSecond;
        }
        /// <summary>For the checks: how far wheel i is blurred now, 0..1.</summary>
        public float Shown(int i) => i < wheels.Length && wheels[i] != null ? wheels[i].shown / (float)Steps : 0f;
        public int SpokesOf(int i) => i < wheels.Length && wheels[i]?.shape != null ? wheels[i].shape.spokes : 0;
        public bool OpenRim(int i) => i < wheels.Length && wheels[i]?.shape != null && wheels[i].shape.open;

        // the time between two pictures, evened out: a single long frame must not make a rim flash
        static float dtShown = EyeSeconds; static int dtFrame = -1;
        static float PictureSeconds()
        {
            if (dtFrame == Time.frameCount) return dtShown;
            dtFrame = Time.frameCount;
            float dt = Mathf.Clamp(Time.captureDeltaTime > 0f ? Time.captureDeltaTime : Time.unscaledDeltaTime, 0.002f, 0.1f);
            dtShown += (dt - dtShown) * (1f - Mathf.Exp(-dt / 0.35f));
            return dtShown;
        }

        /// <summary>How far a wheel turning this fast is blurred, 0..1.</summary>
        public static float FadeAt(float degPerSecond, int spokes, float pictureSeconds)
        {
            float turned = Mathf.Abs(degPerSecond) * Mathf.Max(pictureSeconds, EyeSeconds) * Mathf.Max(3, spokes) / 360f;
            float t = Mathf.Clamp01((turned - FadeFrom) / (FadeTo - FadeFrom));
            return t * t * (3f - 2f * t);
        }

        void LateUpdate()
        {
            // a stopped clock (photo, pause) keeps the picture it stopped in; slow motion turns less between pictures
            float seconds = PictureSeconds() * (Time.timeScale > 0.001f ? Mathf.Min(1f, Time.timeScale) : 1f);
            for (int i = 0; i < wheels.Length; i++)
            {
                var w = wheels[i];
                if (w == null || w.r == null) continue;
                int want = 0;
                if (On && w.rate > 60f)   // (under ten turns a minute no rim blurs: nothing else is asked)
                {
                    // (a rim not looked at yet is asked for as if it had the most spokes, then by its own)
                    want = Step(w, seconds);
                    if (want > 0) want = Bound(w) ? Step(w, seconds) : 0;
                }
                if (want != w.shown) Show(w, want);
            }
        }

        static int Step(Wheel w, float seconds) =>
            Mathf.RoundToInt(FadeAt(w.rate, w.shape != null ? w.shape.spokes : 24, seconds) * Steps);

        bool Bound(Wheel w)
        {
            var mat = w.r.sharedMaterial;
            var mesh = w.f.sharedMesh;
            if (mat == null || mesh == null) return false;
            var tex = mat.mainTexture;
            if (w.line != -1 && w.mesh == mesh && w.tex == tex && w.version == version) return w.line >= 0;
            if (!Ready()) return false;
            w.mesh = mesh; w.tex = tex; w.version = version;
            w.shape = ShapeOf(mesh);
            if (!w.shape.ok || !mat.HasProperty(RimId)) { w.shape = null; w.line = -2; return false; }   // (-2: looked at, stays sharp)
            w.line = LineOf(w.shape, mesh, mat);
            w.version = version;
            var up = w.t.TransformVector(Vector3.up);
            w.toMetres = up.magnitude;
            w.shown = -1;
            w.lod = w.t.GetComponentInParent<LODGroup>() != null;
            return true;
        }

        void Show(Wheel w, int step)
        {
            w.shown = step;
            if (block == null) block = new MaterialPropertyBlock();
            float t = step / (float)Steps;
            bool open = w.shape != null && w.shape.open;
            var rim = step <= 0 || w.shape == null ? Vector4.zero
                    : new Vector4(w.line, t, 1f / Mathf.Max(0.01f, w.shape.radius * w.toMetres), open ? 2f : 1f);
            var edge = new Vector4(w.shape != null ? w.shape.opening : 0f, open && w.shape.barrel > 0f ? w.shape.lip * w.t.TransformVector(Vector3.right).magnitude : 1e9f, 0f, 0f);
            w.r.GetPropertyBlock(block);
            block.SetVector(RimId, rim); block.SetVector(RimOId, edge);
            w.r.SetPropertyBlock(block);
            // (of what else the wheel carries only the paint's gloss shows on a dull rim)
            w.gloss = block.HasFloat(PaintGloss.GlossId) ? Mathf.Clamp01(block.GetFloat(PaintGloss.GlossId)) : 1f;
        }

        /// <summary>The wheels were dressed again (their property blocks are
        /// fresh): put the picture back at the next step.</summary>
        public void Redressed()
        {
            foreach (var w in wheels)
                if (w != null) { if (w.shown > 0) w.shown = -1; w.line = -1; }
        }

        // ------------------------------------------------------------------
        //  The discs: one draw a camera
        // ------------------------------------------------------------------
        static readonly List<RimBlur> cars = new List<RimBlur>();
        const int MaxDiscs = 256;
        static readonly Matrix4x4[] discAt = new Matrix4x4[MaxDiscs];
        static readonly Vector4[] discRim = new Vector4[MaxDiscs], discO = new Vector4[MaxDiscs], disc0 = new Vector4[MaxDiscs],
                                  disc1 = new Vector4[MaxDiscs], disc2 = new Vector4[MaxDiscs], disc3 = new Vector4[MaxDiscs];
        static MaterialPropertyBlock discBlock;
        static DiscPass discPass;
        /// <summary>For the checks: the wheels blurred, their discs left out (what the discs alone cost); how many the last camera got.</summary>
        public static bool NoDiscs;
        public static int LastDiscs;

        /// <summary>Every blurred open rim this camera may see. (No frustum: a disc out of the picture is a few triangles.)</summary>
        static int Gather(Camera cam)
        {
            int n = 0;
            if (cars.Count == 0 || discMat == null || NoDiscs) return 0;
            int mask = cam.cullingMask;
            var ct = cam.transform; Vector3 eye = ct.position, ahead = ct.forward;
            for (int i = 0; i < cars.Count; i++)
            {
                var ws = cars[i].wheels;
                for (int k = 0; k < ws.Length; k++)
                {
                    var w = ws[k];
                    if (w == null || w.shown <= 0 || w.shape == null || !w.shape.open || w.r == null) continue;
                    var go = w.r.gameObject;
                    if (!w.r.enabled || w.r.forceRenderingOff || !go.activeInHierarchy || (mask & (1 << go.layer)) == 0 || w.lod && !w.r.isVisible) continue;
                    var m = w.t.localToWorldMatrix;
                    if ((m.m03 - eye.x) * ahead.x + (m.m13 - eye.y) * ahead.y + (m.m23 - eye.z) * ahead.z < -1f) continue;
                    if (n >= MaxDiscs) return n;
                    var s = w.shape;
                    discAt[n] = m;
                    discRim[n] = new Vector4(w.line, w.shown / (float)Steps, 1f / Mathf.Max(0.01f, s.radius * w.toMetres), 3f + w.gloss);
                    discO[n] = new Vector4(s.opening, s.radius, s.barrel, 0f);
                    disc0[n] = s.h0; disc1[n] = s.h1; disc2[n] = s.h2; disc3[n] = s.h3;
                    n++;
                }
            }
            if (n == 0) return 0;
            if (discBlock == null) discBlock = new MaterialPropertyBlock();
            discBlock.SetVectorArray(RimId, discRim); discBlock.SetVectorArray(RimOId, discO);
            discBlock.SetVectorArray(H0Id, disc0); discBlock.SetVectorArray(H1Id, disc1); discBlock.SetVectorArray(H2Id, disc2); discBlock.SetVectorArray(H3Id, disc3);
            return n;
        }

        /// <summary>SpeedBlurFeature, once a camera: after the opaques and the sky, before anything see-through.</summary>
        public static void AddPass(ScriptableRenderer renderer, Camera cam)
        {
            int n = LastDiscs = cam.cameraType == CameraType.Preview ? 0 : Gather(cam);
            if (n == 0) return;
            discPass ??= new DiscPass { renderPassEvent = RenderPassEvent.BeforeRenderingTransparents + 2 };
            discPass.count = n;
            renderer.EnqueuePass(discPass);
        }

        /// <summary>The mirrors and the paint's reflection, which draw their views themselves (FaceDrawer).</summary>
        public static void Draw(CommandBuffer cmd, Camera cam)
        {
            int n = Gather(cam);
            if (n > 0) cmd.DrawMeshInstanced(DiscMesh(), 0, discMat, 0, discAt, n, discBlock);
        }

        sealed class DiscPass : ScriptableRenderPass
        {
            public int count;
            class Data { public int count; }
            public DiscPass() { profilingSampler = new ProfilingSampler("PSX Rolling Rims"); }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var resources = frameData.Get<UniversalResourceData>();
                var colour = resources.activeColorTexture; var depth = resources.activeDepthTexture;
                if (!colour.IsValid() || !depth.IsValid()) return;
                using (var builder = renderGraph.AddRasterRenderPass<Data>("PSX Rolling Rims", out var data, profilingSampler))
                {
                    data.count = count;
                    builder.SetRenderAttachment(colour, 0, AccessFlags.ReadWrite);
                    builder.SetRenderAttachmentDepth(depth, AccessFlags.ReadWrite);
                    // (the sun's shadow map and the lamp tables are the frame's globals)
                    builder.UseAllGlobalTextures(true);
                    builder.SetRenderFunc(static (Data d, RasterGraphContext ctx) => ctx.cmd.DrawMeshInstanced(DiscMesh(), 0, discMat, 0, discAt, d.count, discBlock));
                }
            }
        }

        void OnEnable() => cars.Add(this);

        void OnDisable()
        {
            cars.Remove(this);
            foreach (var w in wheels)
                if (w != null && w.r != null && w.shown > 0) Show(w, 0);
        }
    }
}
