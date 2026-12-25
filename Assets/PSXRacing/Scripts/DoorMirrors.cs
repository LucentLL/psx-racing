using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace PSXRacing
{
    /// <summary>
    /// THE CAR'S OWN DOOR MIRRORS, SEEN FROM THE SEAT AND WORKING (owner,
    /// 2026-10-19: "I should see the mirrors of cars from cockpit windows",
    /// then "door mirrors should be functional like rear-view mirror").
    ///
    /// The mirrors are the shell's own: on 41 of the 46 shells a small
    /// separate piece just behind the windscreen's base, one each side (the
    /// '70 Charger has only the driver's). The cut that used to hide them
    /// (and every panel beside the cabin) is now the cabin's own size, and
    /// keeps each mirror whole (<see cref="CockpitInterior"/>,
    /// <see cref="CabinClip"/>). This puts a live picture on each mirror's
    /// glass: a small camera at the glass looking back along its side of the
    /// car, its render on a quad laid a few millimetres proud of the glass.
    ///
    /// The glass is MEASURED off the meshes by the Door Mirror Probe
    /// (Editor/DoorMirrorProbe.cs) into DoorMirrors.Table.cs: the mirror's
    /// own rear-facing triangles, stood 5 mm out, and a frame to map the
    /// picture onto them (flat, angled or domed, they all take it). A WebGL
    /// build cannot read the shells (Read/Write off), hence a table, as for
    /// <see cref="ChaseSilhouettes"/>. It is in MESH space, so the glass
    /// rides the body's fit and lean exactly as the housing does. The glass
    /// is drawn camera-relative (PSX/CabinGauge): 5 km from the origin a
    /// world-space vertex rounds to 0.49 mm, a tenth of the stand-off. A
    /// shell with no row keeps its mirrors on view, painted, with no picture
    /// in them.
    /// </summary>
    public static partial class DoorMirrors
    {
        /// <summary>One mirror: its glass's frame (centre on its rearmost
        /// point, the half-vectors across and up it, the normal out of it
        /// toward the driver), the box of every piece of it (housing, arm,
        /// glass) and the glass's triangles, all in the body MESH's frame.</summary>
        public readonly struct Glass
        {
            public readonly Vector3 centre, across, up, normal, min, max;
            public readonly Vector3[] tris;
            public Glass(Vector3 centre, Vector3 across, Vector3 up, Vector3 normal, Vector3 min, Vector3 max, Vector3[] tris)
            { this.centre = centre; this.across = across; this.up = up; this.normal = normal; this.min = min; this.max = max; this.tris = tris; }
        }

        public readonly struct Entry
        {
            public readonly string key;
            public readonly Glass[] glass;
            /// <summary>Two arrays a mirror: its frame (18 floats: centre,
            /// across, up, normal, min, max) and its triangles (9 floats each).</summary>
            public Entry(string key, params float[][] parts)
            {
                this.key = key;
                int n = parts != null ? parts.Length / 2 : 0;
                glass = new Glass[n];
                for (int i = 0; i < n; i++)
                {
                    float[] f = parts[i * 2], t = parts[i * 2 + 1];
                    Vector3 V(float[] a, int k) => new Vector3(a[k], a[k + 1], a[k + 2]);
                    var tris = new Vector3[t.Length / 3];
                    for (int k = 0; k < tris.Length; k++) tris[k] = V(t, k * 3);
                    glass[i] = new Glass(V(f, 0), V(f, 3), V(f, 6), V(f, 9), V(f, 12), V(f, 15), tris);
                }
            }
        }

        static System.Collections.Generic.Dictionary<string, Entry> byKey;

        public static bool TryGet(string key, out Entry e)
        {
            if (byKey == null)
            {
                byKey = new System.Collections.Generic.Dictionary<string, Entry>();
                foreach (var t in Table) byKey[t.key] = t;
            }
            e = default;
            return key != null && byKey.TryGetValue(key, out e) && e.glass != null && e.glass.Length > 0;
        }

        /// <summary>The picture's horizontal field, degrees. A flat door
        /// mirror at arm's length spans ~12; this is the slightly convex one
        /// a game needs (the lane beside and the car behind in one look).</summary>
        public const float HFov = 30f;
        /// <summary>How much of the field the car's own flank keeps along the
        /// inner edge, degrees (a driver sets the mirror to just see it).</summary>
        public const float FlankDeg = 5f;
        /// <summary>The picture dips this far below level, degrees.</summary>
        public const float DipDeg = 3f;
        /// <summary>The camera stands this far outside the car's widest
        /// point and this far over the glass's middle, metres: the flank is a
        /// sliver at the inner edge and the door top under the glass (a '69
        /// Charger's bullet sits 3 cm over it) stays out of the picture.</summary>
        public const float Clear = 0.03f, Lift = 0.06f;
        /// <summary>Pixels across the picture: desktop, phone.</summary>
        public const int WidthDesktop = 192, WidthPhone = 128;
        /// <summary>
        /// (eyes 12-21, LAB "mirrorsharp") A MIRROR'S PICTURE AS BIG AS THE MIRROR ON HIS SCREEN. The owner's cockpit
        /// picture of 12-19 (slide 15, a 3840 wide window): the rear-view's glass is about 730 pixels wide and its picture
        /// 256, a door mirror's about 600 and 192 - every leaf in them a square block three pixels across. Sharp: 768 x 192
        /// and 512 wide on a PC. The same cameras on the same frames draw the same things: only pixels are added (0.15 of a
        /// megapixel a mirror, against 7.9 in his window). A phone keeps 128. PSX_MIRRORSHARP=1 / 0.
        /// </summary>
        public static bool Sharp = System.Environment.GetEnvironmentVariable("PSX_MIRRORSHARP") == "1";
        /// <summary>The rear-view's picture, times this each way.</summary>
        public const int SharpTimes = 3;
        public const int WidthSharp = 512;
        public static bool SharpNow => Sharp && !Application.isMobilePlatform;
        /// <summary>A door mirror's picture, across.</summary>
        public static int Width => Application.isMobilePlatform ? WidthPhone : Sharp ? WidthSharp : WidthDesktop;
        /// <summary>Phones draw each mirror at most every Nth frame.</summary>
        public const int EveryPhone = 4;
        /// <summary>A mirror's box, padded for the body's lean, is never cut.</summary>
        public const float KeepPad = 0.03f;
        /// <summary>
        /// (owner 12-22: "mirrors keep being placed outside of side mirror recesses") THE PICTURE LIES IN THE RECESS. The table's
        /// triangles stand 5 mm off the shell's own glass; most housings' lips stand only 2 to 4 mm proud of that glass, so on 32
        /// shells the live glass hung outside its housing. It is drawn this much nearer the shell's glass: 2 mm off it, at every
        /// place on the map. The shell's own vertices round to 0.5 mm at 5 km from the map's middle and 1 mm at 12 km, which
        /// leaves little of the 2 mm: so, to be safe, the shell's glass is NOT DRAWN under a live picture (<see cref="HideOwnGlass"/>),
        /// and the picture's edge is turned back to where that glass was (DoorMirrorRig.GlassMesh), so no slit opens beside it.
        /// (Measured 12-23, DoorMirrorShots.FarGlass, five shells, twelve frames each, the car standing: at 12 km the glass did
        /// not show through even when it was drawn; the picture's rim trembles there by up to 50 px either way.)
        /// tools/mirror-fit-check.py measures every shell before a build.
        /// </summary>
        public const float Inset = 0.003f;
        /// <summary>The table's triangles stand this far off the shell's own glass.</summary>
        public const float TableStand = 0.005f;
        /// <summary>
        /// (owner 12-22: "I need this to not happen again") NO CRACK AT THE PICTURE'S EDGE. A row of bright dots along a door
        /// mirror's rim was the lit wall behind the car, seen through a slit between the picture and the housing (12-23, 32 of
        /// the 34 of his cars that have live mirrors, up to 1.2 cm2). Two causes: the outline that cuts the shell's own glass away (<see cref="HideOwnGlass"/>)
        /// is a grid of 0.7 mm cells and reached up to half a cell past the glass, into the housing's lip; and it cuts 10 mm
        /// deep while the picture's edge was turned back only 2.5 mm. So the outline is taken one cell IN, and the edge goes
        /// back <see cref="EdgeBack"/> and <see cref="EdgeOut"/> outward: over the thin rim of its own glass the shell keeps, and
        /// over the slits some shells have of their own. tools/mirror-fit-check.py, gate 3, looks for a crack on every shell from the driver's
        /// eye. PSX_MIRRORCRACK=1 brings the old edge back (a car built after that has it), for a picture beside the new one.
        /// </summary>
        public static bool OldEdge = System.Environment.GetEnvironmentVariable("PSX_MIRRORCRACK") == "1";
        /// <summary>The picture's edge is turned back this deep behind the picture, metres.</summary>
        public const float EdgeBack = 0.005f;
        /// <summary>... and leans this far outward on the way.</summary>
        public const float EdgeOut = 0.0012f;
        /// <summary>The cut through the shell's own glass stays this many cells of the outline inside the glass's edge.</summary>
        public const int CutCellsIn = 1;
        /// <summary>The shell's own glass goes where a live picture lies on it (12-22; Editor/DoorMirrorShots.cs flips it for its
        /// flicker test 12 km out). Off = both are drawn, as before.</summary>
        public static bool HideOwnGlass = System.Environment.GetEnvironmentVariable("PSX_MIRROROWNGLASS") != "1";
    }

    /// <summary>One car's live door mirrors: the quads on the glass and the
    /// cameras behind them. <see cref="CockpitInterior"/> owns it; it lives
    /// under the cabin, so it is drawn for the driver alone and only while
    /// the cockpit view is on.</summary>
    public sealed class DoorMirrorRig
    {
        sealed class Side
        {
            public DoorMirrors.Glass g;
            public float sign;                  // -1 the car's left, +1 its right
            public MeshRenderer rend;
            public Mesh mesh;
            public Material mat;
            public Camera cam;
            public RenderTexture rt;
            public float aspect;                // the glass's, across over up
            public bool seen;
            public bool due;                    // (perf-1221) to be drawn in the driver's own render
        }

        readonly Transform root, owner, car, body;
        MeshFilter shell;                       // DAMAGE-1224: the body the glass sits in (a bent mirror takes its glass along)
        int bentSeen;
        readonly float halfW;
        readonly Side[] sides;
        readonly Plane[] planes = new Plane[6];
        bool active = true;
        // The shell's own glass under the pictures (PSXMirrorGlassClip): the outlines, and each mirror's frame as three rows.
        Texture2D outlines;
        readonly Vector4[] rowA = new Vector4[2], rowU = new Vector4[2], rowN = new Vector4[2];

        public int Count => sides.Length;
        /// <summary>Mirrors drawn this frame (for the shot tool's log).</summary>
        public int Drawing { get; private set; }
        /// <summary>A mirror's glass was in the driver's view at the last Tick.</summary>
        public bool SeenAny { get; private set; }

        DoorMirrorRig(Transform owner, Transform car, Transform body, Side[] sides, Transform root, float halfW)
        { this.owner = owner; this.car = car; this.body = body; this.sides = sides; this.root = root; this.halfW = halfW; }

        /// <summary>The rig for this shell, or null (no row, no body).
        /// `halfWidth`: the car's widest point off its centreline, metres.</summary>
        public static DoorMirrorRig Build(Transform owner, Transform car, CarBody carBody, CarModelDef def, int layer, float halfWidth)
        {
            if (owner == null || car == null || carBody == null || carBody.bodyFilter == null || def == null) return null;
            if (!DoorMirrors.TryGet(def.key, out var e)) return null;
            var shader = Shader.Find("PSX/CabinGauge");
            if (shader == null) return null;
            var body = carBody.bodyFilter.transform;
            var root = new GameObject("DoorMirrors").transform;
            root.gameObject.layer = layer;
            root.SetParent(owner, false);
            // Mesh x to the car's x: the shell is turned 180 when its nose
            // was at -Z in the file.
            float xSign = Mathf.Abs(Mathf.DeltaAngle(def.bodyYaw, 180f)) < 90f ? -1f : 1f;
            var list = new System.Collections.Generic.List<Side>();
            foreach (var g in e.glass)
            {
                var s = new Side { g = g, sign = Mathf.Sign(g.centre.x * xSign) };
                var go = new GameObject(s.sign < 0f ? "Glass_L" : "Glass_R");
                go.layer = layer;
                go.transform.SetParent(root, false);
                s.mesh = GlassMesh(g, xSign);
                go.AddComponent<MeshFilter>().sharedMesh = s.mesh;
                s.rend = go.AddComponent<MeshRenderer>();
                s.mat = new Material(shader) { name = "DoorMirror_" + go.name, hideFlags = HideFlags.HideAndDontSave };
                CarDots.CabinMark(s.mat);
                s.mat.SetFloat("_Mode", 1f);
                s.mat.SetFloat("_FlipU", 0f);
                // RAIN 2: the glass's size, for its beads (PSX/CabinGauge; the
                // uv spans the glass's full width and height, GlassMesh)
                s.mat.SetVector("_MirrorMetres", new Vector4(2f * g.across.magnitude, 2f * g.up.magnitude, 0f, 0f));
                s.rend.sharedMaterial = s.mat;
                list.Add(s);
            }
            var rig = new DoorMirrorRig(owner, car, body, list.ToArray(), root, halfWidth) { shell = carBody.bodyFilter };
            rig.Outlines();
            rig.Pose();
            return rig;
        }

        /// <summary>The glass in mesh space: the shell's own triangles (their
        /// winding faces the driver), the picture projected across and up its
        /// frame. U runs from the car's right (0) to its left (1): the camera
        /// looking back has the car's left on ITS right, and a mirror shows
        /// the scene the other way round. Its open edge is turned back to
        /// where the shell's own glass was (12-22): that glass is not drawn
        /// under it, and from the seat one would look past the near edge
        /// into the housing.</summary>
        static Mesh GlassMesh(DoorMirrors.Glass g, float xSign)
        {
            Vector3 a = g.across, u = g.up;
            if (u.y < 0f) u = -u;
            if (a.x * xSign < 0f) a = -a;
            float aa = Mathf.Max(1e-8f, a.sqrMagnitude), uu = Mathf.Max(1e-8f, u.sqrMagnitude);
            var edge = OpenEdges(g.tris);
            int face = g.tris.Length;
            var v = new Vector3[face + edge.Count * 3];
            var on = new Vector3[v.Length];      // the point of the face whose picture it shows
            Vector3 n = g.normal.normalized, sink = n * DoorMirrors.Inset, back = n * (DoorMirrors.OldEdge ? DoorMirrors.TableStand - DoorMirrors.Inset + 0.0005f : DoorMirrors.EdgeBack);
            Vector3 mid = Vector3.zero;
            foreach (var p in g.tris) mid += p / Mathf.Max(1, face);
            // a rim corner's way back: into the housing, and outward from both edges that meet there
            Vector3 Back(Vector3 at)
            {
                if (DoorMirrors.OldEdge) return back;
                Vector3 o = Vector3.zero;
                for (int i = 0; i < edge.Count; i += 2)
                {
                    if ((edge[i] - at).sqrMagnitude > 1e-8f && (edge[i + 1] - at).sqrMagnitude > 1e-8f) continue;
                    Vector3 d = Vector3.Cross(edge[i + 1] - edge[i], n).normalized;
                    o += Vector3.Dot(d, (edge[i] + edge[i + 1]) * 0.5f - mid) < 0f ? -d : d;
                }
                return back - o.normalized * DoorMirrors.EdgeOut;
            }
            for (int i = 0; i < face; i++) v[i] = on[i] = g.tris[i] - sink;
            for (int i = 0; i < edge.Count; i += 2)
            {
                // the face has the edge as p to q; the strip beside it runs q to p, so it faces outward
                Vector3 p = edge[i] - sink, q = edge[i + 1] - sink;
                Vector3 pb = Back(edge[i]), qb = Back(edge[i + 1]);
                int k = face + i * 3;
                on[k] = on[k + 3] = v[k] = v[k + 3] = q;
                on[k + 1] = v[k + 1] = p;
                on[k + 2] = on[k + 4] = p; v[k + 2] = v[k + 4] = p - pb;
                on[k + 5] = q; v[k + 5] = q - qb;
            }
            var uv = new Vector2[v.Length];
            var tri = new int[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                Vector3 r = on[i] - g.centre;
                uv[i] = new Vector2(Mathf.Clamp01(0.5f - 0.5f * Vector3.Dot(r, a) / aa), Mathf.Clamp01(0.5f + 0.5f * Vector3.Dot(r, u) / uu));
                tri[i] = i;
            }
            var m = new Mesh { name = "DoorMirrorGlass", hideFlags = HideFlags.DontSave };
            m.vertices = v;
            m.uv = uv;
            m.triangles = tri;
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        /// <summary>The edges only one triangle has, as that triangle runs them (two points each).</summary>
        static System.Collections.Generic.List<Vector3> OpenEdges(Vector3[] tris)
        {
            var list = new System.Collections.Generic.List<Vector3>();
            const float Same = 1e-8f;   // 0.1 mm, the table's own rounding
            for (int i = 0; i < tris.Length; i++)
            {
                Vector3 p = tris[i], q = tris[i % 3 == 2 ? i - 2 : i + 1];
                if ((p - q).sqrMagnitude < Same) continue;
                bool shared = false;
                for (int j = 0; j < tris.Length && !shared; j++)
                {
                    if (j / 3 == i / 3) continue;
                    Vector3 a = tris[j], b = tris[j % 3 == 2 ? j - 2 : j + 1];
                    shared = (a - q).sqrMagnitude < Same && (b - p).sqrMagnitude < Same;
                }
                if (!shared) { list.Add(p); list.Add(q); }
            }
            return list;
        }

        /// <summary>
        /// THE SHELL'S OWN GLASS, SO THAT IT CAN BE LEFT OUT (12-22). The two sat 2 mm apart, one drawn camera-relative, one
        /// through world space, which rounds to 1 mm at the edge of the map: a precaution, no flicker was ever measured. No shell here can be read or cut at
        /// run time, so its glass is known by its place: each mirror's outline and height, painted once into a small picture
        /// (left half the first mirror, right half the second), asked by every pixel of the player's shell near a mirror.
        /// </summary>
        void Outlines()
        {
            const int W = 256, H = 128;
            var h = new ushort[W * 2 * H];
            ushort none = Mathf.FloatToHalf(-1f);
            for (int i = 0; i < h.Length; i++) h[i] = none;
            for (int m = 0; m < 2; m++)
            {
                if (m >= sides.Length) { rowA[m] = rowU[m] = new Vector4(0f, 0f, 0f, 9f); rowN[m] = new Vector4(0f, 0f, 0f, 9f); continue; }
                var g = sides[m].g;
                Vector3 a = g.across / Mathf.Max(1e-8f, g.across.sqrMagnitude), u = g.up / Mathf.Max(1e-8f, g.up.sqrMagnitude), n = g.normal.normalized;
                rowA[m] = new Vector4(a.x, a.y, a.z, -Vector3.Dot(a, g.centre));
                rowU[m] = new Vector4(u.x, u.y, u.z, -Vector3.Dot(u, g.centre));
                rowN[m] = new Vector4(n.x, n.y, n.z, -Vector3.Dot(n, g.centre));
                Vector3 At(Vector3 p) { p -= g.centre; return new Vector3((Vector3.Dot(p, a) * 0.5f + 0.5f) * W - 0.5f, (Vector3.Dot(p, u) * 0.5f + 0.5f) * H - 0.5f, Vector3.Dot(p, n)); }
                for (int t = 0; t + 2 < g.tris.Length; t += 3)
                {
                    Vector3 p = At(g.tris[t]), q = At(g.tris[t + 1]), r = At(g.tris[t + 2]);
                    float det = (q.x - p.x) * (r.y - p.y) - (r.x - p.x) * (q.y - p.y);
                    if (Mathf.Abs(det) < 1e-6f) continue;
                    int x0 = Mathf.Max(0, Mathf.CeilToInt(Mathf.Min(p.x, Mathf.Min(q.x, r.x)))), x1 = Mathf.Min(W - 1, Mathf.FloorToInt(Mathf.Max(p.x, Mathf.Max(q.x, r.x))));
                    int y0 = Mathf.Max(0, Mathf.CeilToInt(Mathf.Min(p.y, Mathf.Min(q.y, r.y)))), y1 = Mathf.Min(H - 1, Mathf.FloorToInt(Mathf.Max(p.y, Mathf.Max(q.y, r.y))));
                    for (int y = y0; y <= y1; y++)
                        for (int x = x0; x <= x1; x++)
                        {
                            float s = ((x - p.x) * (r.y - p.y) - (r.x - p.x) * (y - p.y)) / det, w = ((q.x - p.x) * (y - p.y) - (x - p.x) * (q.y - p.y)) / det;
                            if (s < -1e-4f || w < -1e-4f || s + w > 1.0001f) continue;
                            h[y * W * 2 + m * W + x] = Mathf.FloatToHalf(p.z + s * (q.z - p.z) + w * (r.z - p.z));
                        }
                }
            }
            for (int c = DoorMirrors.OldEdge ? 0 : DoorMirrors.CutCellsIn; c > 0; c--)
            {
                // a cell beside an empty one goes: what is left never touches the glass's own edge
                var was = (ushort[])h.Clone();
                bool In(int m, int x, int y) => x >= 0 && x < W && y >= 0 && y < H && was[y * W * 2 + m * W + x] != none;
                for (int m = 0; m < 2; m++)
                    for (int y = 0; y < H; y++)
                        for (int x = 0; x < W; x++)
                        {
                            if (!In(m, x, y)) continue;
                            bool whole = true;
                            for (int dy = -1; dy <= 1 && whole; dy++)
                                for (int dx = -1; dx <= 1 && whole; dx++) whole = In(m, x + dx, y + dy);
                            if (!whole) h[y * W * 2 + m * W + x] = none;
                        }
            }
            outlines = new Texture2D(W * 2, H, TextureFormat.RHalf, false, true) { name = "DoorMirrorOutlines", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            outlines.SetPixelData(h, 0);
            outlines.Apply(false, true);
        }

        /// <summary>The quads onto the body as it stands now (its fit and its
        /// lean): the root copies the body's transform.</summary>
        public void Pose()
        {
            if (root == null || body == null) return;
            root.SetPositionAndRotation(body.position, body.rotation);
            Vector3 ps = owner.lossyScale, bs = body.lossyScale;
            root.localScale = new Vector3(bs.x / Mathf.Max(1e-4f, ps.x), bs.y / Mathf.Max(1e-4f, ps.y), bs.z / Mathf.Max(1e-4f, ps.z));
            int bent = CrashBody.VersionOf(shell);
            if (bent == bentSeen) return;
            bentSeen = bent;
            foreach (var s in sides) if (s.rend != null) s.rend.transform.localPosition = CrashBody.MoveAt(shell, s.g.centre);
        }

        /// <summary>Each mirror's box in the CUT's frame as the body stands
        /// now (CabinClip.W2L: the cut rides the body with the cabin),
        /// padded: the cut keeps it whole. And the shell's own glass is
        /// left out where a picture lies on it.</summary>
        public void Keep()
        {
            bool shown = outlines != null && DoorMirrors.HideOwnGlass;
            foreach (var s in sides) shown &= s.rend != null && s.rend.enabled;
            if (shown)
                // down to 10.5 mm: six deliveries carry a second pane 2 to 5 mm behind the glass (Codex review, 12-23)
                CabinClip.OwnGlass(outlines, rowA, rowU, rowN,
                    new Vector4(1f, -(DoorMirrors.TableStand + 0.0055f), -(DoorMirrors.Inset + 0.0002f), 0f));
            for (int i = 0; i < 2; i++)
            {
                if (i >= sides.Length || body == null || car == null) { CabinClip.Keep(i, default, false); continue; }
                var g = sides[i].g;
                Vector3 mn = Vector3.positiveInfinity, mx = Vector3.negativeInfinity;
                for (int k = 0; k < 8; k++)
                {
                    var p = new Vector3((k & 1) == 0 ? g.min.x : g.max.x, (k & 2) == 0 ? g.min.y : g.max.y, (k & 4) == 0 ? g.min.z : g.max.z);
                    p = CabinClip.W2L.MultiplyPoint3x4(body.TransformPoint(p));
                    mn = Vector3.Min(mn, p);
                    mx = Vector3.Max(mx, p);
                }
                var b = new Bounds();
                b.SetMinMax(mn - Vector3.one * DoorMirrors.KeepPad, mx + Vector3.one * DoorMirrors.KeepPad);
                CabinClip.Keep(i, b, true);
            }
        }

        public bool Owns(Camera cam)
        {
            if (cam == null) return false;
            foreach (var s in sides) if (s.cam == cam) return true;
            return false;
        }

        /// <summary>Cameras off with the cabin (the quads go with it).</summary>
        public void SetActive(bool on)
        {
            active = on;
            foreach (var s in sides)
                if (s.cam != null && s.cam.gameObject.activeSelf != on) s.cam.gameObject.SetActive(on);
        }

        /// <summary>The quads on or off (the shot tool's BEFORE frame).</summary>
        public void ShowGlass(bool on)
        {
            foreach (var s in sides) if (s.rend != null) s.rend.enabled = on;
        }

        /// <summary>Which mirror draws this frame. Only a mirror the driver
        /// can see draws at all: in a left-hand drive car the left one sits
        /// at the edge of the view ahead, the right one shows only when he
        /// looks over. Never on the rear-view's frames (it draws on even
        /// ones), and only on the door mirrors' share of the odd ones
        /// (<see cref="ExtraViews"/>: every fourth frame); two in view take
        /// turns (each every eighth, at most every
        /// <see cref="DoorMirrors.EveryPhone"/>th on a phone as before).</summary>
        public void Tick(Camera driver)
        {
            Drawing = 0;
            if (!active || driver == null) { SeenAny = false; foreach (var s in sides) { s.due = false; if (s.cam != null) s.cam.enabled = false; } return; }
            Pose();
            GeometryUtility.CalculateFrustumPlanes(driver, planes);
            int inView = 0;
            foreach (var s in sides)
            {
                s.seen = s.rend != null && GeometryUtility.TestPlanesAABB(planes, s.rend.bounds);
                if (s.seen) inView++;
            }
            SeenAny = inView > 0;
            // One frame in four (ExtraViews: the frames between the
            // rear-view's are shared with the reflection probe); two in view
            // take turns, each every eighth frame.
            int f = Time.frameCount;
            bool slot = ExtraViews.DoorSlot(f, out bool second);
            bool turns = inView > 1 || (!ExtraViews.Enabled && Application.isMobilePlatform);
            // The player's rates (ViewRatePrefs), each mirror its own, when
            // either is set; AUTO for both keeps the shared schedule above.
            bool own = !ViewRatePrefs.Auto(ViewRatePrefs.View.DriverMirror) ||
                       !ViewRatePrefs.Auto(ViewRatePrefs.View.PassengerMirror);
            foreach (var s in sides)
            {
                bool driverSide = s.sign * CockpitLook.PassengerSign < 0f;
                var which = driverSide ? ViewRatePrefs.View.DriverMirror : ViewRatePrefs.View.PassengerMirror;
                bool draw = own
                    ? s.seen && (ViewRatePrefs.Auto(which) ? slot : ViewRatePrefs.Due(which))
                    : s.seen && slot && (!turns || second == (s.sign >= 0f));
                if (draw && s.cam == null) Ensure(s, driver);
                if (s.cam == null) continue;
                if (draw && s.rt != null && s.rt.width != DoorMirrors.Width) Picture(s);   // (mirrorsharp, flipped live)
                if (draw) Aim(s);
                s.due = draw && CockpitInterior.MirrorsDirect;     // (perf-1221: drawn in the driver's own render)
                s.cam.enabled = draw && !s.due;
                if (draw) Drawing++;
            }
        }

        /// <summary>(perf-1221, CockpitInterior.Mirrors.cs) A mirror waits to be drawn in the driver's render.</summary>
        public bool AnyDue { get { foreach (var s in sides) if (s.due && s.cam != null) return true; return false; } }

        /// <summary>(perf-1221) Each mirror due this frame, once.</summary>
        public void DrawDue(System.Action<Camera, RenderTexture> draw)
        {
            foreach (var s in sides)
            {
                if (!s.due) continue;
                s.due = false;
                if (s.cam != null && s.rt != null) draw(s.cam, s.rt);
            }
        }

        /// <summary>For the shot tool (edit mode): every mirror rendered once
        /// from `src`'s world. The caller hides the cabin around it.</summary>
        public void Preview(Camera src)
        {
            Pose();
            foreach (var s in sides)
            {
                if (s.cam == null) Ensure(s, src);
                if (s.cam == null) continue;
                Aim(s);
                s.cam.gameObject.SetActive(true);
                s.cam.enabled = false;
                s.cam.Render();
            }
        }

        /// <summary>For the shot tool: one mirror rendered `n` times, ms each
        /// (the CPU's share; the caller syncs the GPU around it).</summary>
        public Camera CameraOf(int i) => i >= 0 && i < sides.Length ? sides[i].cam : null;
        public float SignOf(int i) => i >= 0 && i < sides.Length ? sides[i].sign : 0f;
        public Bounds GlassBounds(int i) => i >= 0 && i < sides.Length && sides[i].rend != null ? sides[i].rend.bounds : default;

        /// <summary>The camera, as the rear-view's: at the glass, looking
        /// back along the car - stood just outside the car's widest point and
        /// a little over the glass (<see cref="DoorMirrors.Clear"/>,
        /// <see cref="DoorMirrors.Lift"/>), turned out so the flank keeps
        /// <see cref="DoorMirrors.FlankDeg"/> of the inner edge, dipped
        /// <see cref="DoorMirrors.DipDeg"/>: a mirror set as a driver sets it,
        /// a sliver of the car and the lane beside. (The driver's eye
        /// reflected in the glass stands INSIDE the car's width, and a wide
        /// car's own door then filled half of the picture.)</summary>
        void Aim(Side s)
        {
            if (s.cam == null || s.rend == null) return;
            Vector3 m = car.InverseTransformPoint(s.rend.transform.TransformPoint(s.g.centre));
            var p = new Vector3(s.sign * Mathf.Max(Mathf.Abs(m.x), halfW + DoorMirrors.Clear), m.y + DoorMirrors.Lift, m.z);
            float yaw = (DoorMirrors.HFov * 0.5f - DoorMirrors.FlankDeg) * Mathf.Deg2Rad;
            float dip = DoorMirrors.DipDeg * Mathf.Deg2Rad;
            Vector3 dir = -car.forward * Mathf.Cos(yaw) + car.right * (s.sign * Mathf.Sin(yaw));
            dir = dir * Mathf.Cos(dip) - car.up * Mathf.Sin(dip);
            s.cam.transform.SetPositionAndRotation(car.TransformPoint(p), Quaternion.LookRotation(dir, car.up));
        }

        /// <summary>A small camera into the glass's texture, set up as the
        /// rear-view's is (CockpitInterior.EnsureMirrorCamera): the driver's
        /// world and far plane, no post, no shadows.</summary>
        void Ensure(Side s, Camera src)
        {
            if (src == null || s.mat == null) return;
            float across = (s.g.across.magnitude) * 2f, up = (s.g.up.magnitude) * 2f;
            s.aspect = Mathf.Clamp(across / Mathf.Max(0.01f, up), 0.8f, 3f);
            var go = new GameObject(s.sign < 0f ? "DoorMirrorCamera_L" : "DoorMirrorCamera_R");
            if (!Application.isPlaying) go.hideFlags = HideFlags.DontSave;
            go.transform.SetParent(owner, false);
            s.cam = go.AddComponent<Camera>();
            s.cam.CopyFrom(src);
            go.tag = "Untagged";
            Picture(s);
            s.cam.nearClipPlane = 0.05f;
            // The driver's far plane, as the rear-view's (the skyline is
            // squeezed for it and culled by its bounds).
            s.cam.farClipPlane = src.farClipPlane;
            if (StageCulling.LayerDistances != null) s.cam.layerCullDistances = StageCulling.LayerDistances;
            s.cam.depth = src.depth - 1f;
            s.cam.useOcclusionCulling = false;
            s.cam.allowHDR = false;
            s.cam.allowMSAA = false;
            var data = go.GetComponent<UniversalAdditionalCameraData>();
            if (data == null) data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = false;
            data.renderShadows = false;
            data.antialiasing = AntialiasingMode.None;
            s.cam.enabled = false;
            go.SetActive(active);
        }

        /// <summary>The glass's texture at the size asked for now (<see cref="DoorMirrors.Width"/>), in place of the one it had.</summary>
        static void Picture(Side s)
        {
            int w = DoorMirrors.Width;
            int h = Mathf.Clamp(Mathf.RoundToInt(w / s.aspect), 48, Mathf.Max(192, w));
            var old = s.rt;
            s.rt = new RenderTexture(w, h, 24) { name = "DoorMirror", filterMode = FilterMode.Bilinear, antiAliasing = 1 };
            s.cam.targetTexture = s.rt;
            s.cam.aspect = w / (float)h;
            s.cam.fieldOfView = 2f * Mathf.Atan(Mathf.Tan(DoorMirrors.HFov * 0.5f * Mathf.Deg2Rad) / s.cam.aspect) * Mathf.Rad2Deg;
            s.mat.SetTexture("_FaceTex", s.rt);
            if (old != null) { old.Release(); if (Application.isPlaying) Object.Destroy(old); else Object.DestroyImmediate(old); }
        }

        public void Destroy()
        {
            foreach (var s in sides)
            {
                if (s.cam != null) Object.DestroyImmediate(s.cam.gameObject);
                if (s.rt != null) { s.rt.Release(); Object.DestroyImmediate(s.rt); }
                if (s.mat != null) Object.DestroyImmediate(s.mat);
                if (s.mesh != null) Object.DestroyImmediate(s.mesh);
            }
            if (outlines != null) Object.DestroyImmediate(outlines);
            if (root != null) Object.DestroyImmediate(root.gameObject);
            for (int i = 0; i < 2; i++) CabinClip.Keep(i, default, false);
        }
    }
}
