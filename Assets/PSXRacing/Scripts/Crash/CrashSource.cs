using System;
using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// ONE MODEL'S BODY, MADE READY TO BEND (DAMAGE-1224). Built once per body mesh, the first time a car of that model
    /// is hit, off the main thread, and shared by every car of the model:
    ///   * the points that lie on each other (UV seams, hard edges) know it, so a bent seam stays closed;
    ///   * long triangles are halved until no edge is over <see cref="EdgeM"/>: a door drawn with four triangles has
    ///     nothing to fold. An edge is halved by its own length, so both of its triangles agree and no gap opens;
    ///   * small loose shells (mirrors, exhaust tips, a wing, a lamp) are marked: each moves as one stiff piece.
    /// The rest shape is the authored one to the last vertex: halving a flat triangle changes nothing one can see.
    /// </summary>
    public sealed class CrashSource
    {
        public static float EdgeM = 0.075f;
        /// <summary>The floor pan: nobody sees it fold.</summary>
        const float EdgeFloorM = 0.22f;

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        public struct Vert
        {
            public Vector3 p, n;
            public Vector4 t;
            public Vector2 uv;
            /// <summary>xyz the point's rest place (glass, lamps, snow and drops keep to it), w how scraped it is.</summary>
            public Vector4 rest;
            /// <summary>How hard the metal is folded here, 0..1: a fold is drawn by its facets, not smoothed over.</summary>
            public float crease;
        }

        public string name;
        public Vector3[] pos, nrm;
        public Vector4[] tan;
        public Vector2[] uv;
        public int[] weld, smooth;       // vertex -> its place; vertex -> its place and shading group
        public int[] tris;
        public ushort[] tris16;          // the same as the index buffer wants them (null: over 65,535 points)
        public int[] subStart, subCount;
        public Vector3[] wpos, wnrm, n0; // per place; the resting face normal per shading group
        /// <summary>The edges of the skin a fold can run over, as pairs of places; whether one is the rim of its sheet, and each place's own.</summary>
        public int[] foldA, foldB; public bool[] foldRim; public bool[] rim;
        public float[] even;             // ...and how far its faces agree at rest (1 = flat)
        public int[] wcomp;
        /// <summary>The way the SKIN faces round each place, not the place's own face: the walls of a grille slot or a panel
        /// gap fold with the panel they are cut into, never out through it.</summary>
        public Vector3[] wskin;
        // ---- THE BONNET IS A SHEET OF ITS OWN (coordinator, 12-25: "a real hood rises BETWEEN the fenders")
        /// <summary>Where this car's bonnet is cut, for a body that is one skin; null: <see cref="hoodPos"/>, or not known.</summary>
        public HoodLine hoodLine;
        /// <summary>The trunk's lid (or the hatch) and its own line; whether it is a sheet of its own here; per place: 1 on it, 2 a thing
        /// that sits on it; per loose shell: it sits on it.</summary>
        public TrunkLine trunkLine;
        public bool trunkCut;
        /// <summary>...and the tail's skin along its own seam: places with <see cref="trunk"/> 3, and the loose pieces that sit on it.</summary>
        public bool coverCut; public bool[] onCover;
        /// <summary>...and that of the nose, off the wings (<see cref="HoodLine.seam"/>).</summary>
        public bool noseCut; public bool[] onNose; internal bool noseTear;
        public byte[] trunk;
        public bool[] onTrunk;
        /// <summary>The hood's places that share a face with something that is no hood.</summary>
        public bool[] Seam()
        {
            if (seamAt != null) return seamAt;
            var o = new bool[wpos.Length];
            for (int k = 0; k + 2 < tris.Length; k += 3)
            {
                int a = weld[tris[k]], b = weld[tris[k + 1]], c = weld[tris[k + 2]]; int h = (part[a] & 1) + (part[b] & 1) + (part[c] & 1);
                if (h == 0 || h == 3) continue;
                if ((part[a] & 1) != 0) o[a] = true; if ((part[b] & 1) != 0) o[b] = true; if ((part[c] & 1) != 0) o[c] = true;
            }
            return seamAt = o;
        }
        bool[] seamAt;
        /// <summary>...it is part of a pop-up lamp: its lid or its box.</summary>
        public bool[] pop;
        /// <summary>The lids over pop-up lamps: all places of each, and the places of its rear and its front edge with the place of the body beside each (pairs).</summary>
        public int[][] lidAll, lidRear, lidNose;
        /// <summary>...and which of them is the lid of each: the highest one at that place (its own number: it is the lid).</summary>
        public int[] lidTop;
        void Lids(List<int> of, List<Vector3> lo, List<Vector3> hi, int most)
        {
            lidAll = new int[of.Count][]; lidRear = new int[of.Count][]; lidNose = new int[of.Count][]; var all = new List<int>(); var pair = new List<int>(); var ahead = new List<int>();
            for (int j = 0; j < of.Count; j++)
            {
                int c = of[j]; all.Clear(); pair.Clear(); ahead.Clear();
                for (int i = 0; i < wpos.Length; i++)
                {
                    if (wcomp[i] != c) continue;
                    all.Add(i); Vector3 p = wpos[i];
                    bool nose = p.z < lo[c].z + 0.05f;
                    if (!nose && (p.z < hi[c].z - 0.05f || p.y < hi[c].y - 0.05f) || parentOf[i] != -1) continue;
                    int near = -1; float best = 0.04f * 0.04f;
                    for (int k = 0; k < wpos.Length; k++)
                    {
                        if (wcomp[k] != most || parentOf[k] != -1 || wnrm[k].y < (nose ? 0.2f : 0.4f) || Mathf.Abs(wpos[k].z - p.z) > 0.04f) continue;
                        float d = (wpos[k] - p).sqrMagnitude; if (d < best) { best = d; near = k; }
                    }
                    if (near >= 0) { var to = nose ? ahead : pair; to.Add(i); to.Add(near); }
                }
                lidAll[j] = all.ToArray(); lidRear[j] = pair.ToArray(); lidNose[j] = ahead.ToArray();
            }
            lidTop = new int[of.Count];
            for (int j = 0; j < of.Count; j++)
            {
                int c = of[j]; lidTop[j] = j;
                for (int k = 0; k < of.Count; k++) { int b = of[k], u = of[lidTop[j]]; if (Mathf.Abs(lo[b].x + hi[b].x - lo[c].x - hi[c].x) < 0.16f && Mathf.Abs(lo[b].z + hi[b].z - lo[c].z - hi[c].z) < 0.3f && hi[b].y > hi[u].y + 0.001f) lidTop[j] = k; }
            }
        }
        /// <summary>...it is the frame round a lamp's glass (the white rings of the AE86's indicators): the glass breaks, the frame does not.</summary>
        public bool[] frame;
        /// <summary>...it is a second hull inside the first (the late Mustang's: nose to tail, 3 to 12 cm behind the skin): it stays behind it (null: none).</summary>
        public bool[] hull;
        /// <summary>...it is a bumper of its own in front of the nose, a thin bar from side to side (null: none; <see cref="CrashWork"/>, Bars).</summary>
        public bool[] bar;
        /// <summary>The places on the walls of a pop-up lamp's well, under its lid (null: no such well). They belong to the body's own shell; the
        /// skin in front of them goes in further than they do, and after 45 mph into the corner the FD's side wall stood in its nose
        /// as a grey plate beside the bumper's lamp (12-25). They go back until the skin covers them (<see cref="WellOf"/>).</summary>
        public bool[] well;
        /// <summary>The well's dark edge under the wing's skin: these places go where the skin straight above them goes (the first index of its
        /// triangle in <see cref="tris"/>, and where in it). On its own way the edge came up through the paint as a black hook.</summary>
        public int[] tucked, tuckTri; public Vector2[] tuckAt;
        /// <summary>A lamp's glass laid on a panel that goes on behind it: it has no housing to be driven into (the panel came out through
        /// it in strips), so it goes with the panel, as a fog lamp does.</summary>
        public bool[] laid;
        /// <summary>An opened body: its insides and the whole car's <see cref="hull"/> shells (<see cref="SkinOf"/>). What stays behind the skin.</summary>
        public bool[] hid;
        /// <summary>A pop-up lamp in ONE box with its lid, in a bucket of the body's own a finger behind the bumper's skin (the mid-engined
        /// coupe). Between the bumper and the wheel there is that much more tin: its nose goes in no further than <see cref="CrashWork.BoxIn"/> of
        /// the way to the tyre (12-25: at 45 mph lamp and bucket came out through the skin).</summary>
        public bool lampBox;
        /// <summary>The car's own opening bonnet (its points and triangles): what of the body is bonnet.</summary>
        public Vector3[] hoodPos; public int[] hoodTris;
        /// <summary>This whole mesh is 1 the bonnet, 2 none of it; 0: ask the two above.</summary>
        public int role;
        /// <summary>A dark bay under it (the closed body has none: through the gap one would look through the car).</summary>
        public bool liner = true;
        /// <summary>Per place: 1 the bonnet (3: on its front edge), 2 what stands round it, 0 not known (the old rule, by the way the skin faces).</summary>
        public byte[] part;
        /// <summary>Per vertex: 1 the bonnet's dark underside, from 2 on the bay under it: how much light falls in there, in hundredths over 2.</summary>
        public byte[] dark;
        /// <summary>The dark walls inside the tail (the trunk's box, the flange behind the bumper's cover): they stay behind the skin.</summary>
        public int[] flanges;
        void FlangesOf()
        {
            var lit = new bool[wpos.Length]; var black = new bool[wpos.Length]; var l = new List<int>(); float from = bounds.max.z - 0.80f;
            for (int i = 0; i < weld.Length; i++) if (dark[i] >= 2 && dark[i] != Back) black[weld[i]] = true; else lit[weld[i]] = true;
            for (int i = 0; i < wpos.Length; i++) if (black[i] && !lit[i] && wpos[i].z > from) l.Add(i);
            flanges = l.Count > 0 ? l.ToArray() : null;
            // (the strip behind the trunk's floor up to the body's rim: which of its points stand up, and the floor's beside each)
            sillTop = sillFloor = null; if (trunkLine == null || !trunkLine.tear) return;
            var floor = new HashSet<int>(); var strip = new HashSet<int>();
            for (int i = 0; i < weld.Length; i++) if (dark[i] == 97) strip.Add(weld[i]); else if (dark[i] >= 88 && dark[i] != Back) floor.Add(weld[i]);
            var top = new List<int>(); var low = new List<int>();
            foreach (int w in strip)
            {
                if (floor.Contains(w)) continue;
                int near = -1; float best = float.MaxValue; foreach (int o in strip) if (floor.Contains(o)) { float d = (wpos[o] - wpos[w]).sqrMagnitude; if (d < best) { best = d; near = o; } }
                if (near >= 0) { top.Add(w); low.Add(near); }
            }
            if (top.Count > 0) { sillTop = top.ToArray(); sillFloor = low.ToArray(); }
        }
        internal int[] sillTop, sillFloor;
        /// <summary>...or the back of the skin, painted like its face.</summary>
        /// <summary>How much light the trunk's own walls give back: its floor most, the wall to the cabin and the lid's lining less. All at 9 it was one
        /// black hole under the open lid (coordinator, 12-29). From 88 to 100 only: there PSXCarPaint gives a gray of its own, below that it is times the
        /// paint's picture, black on a dark green car whatever stands here.</summary>
        static byte Trunk(int r) => (byte)(r == 0 ? 89 : r == 7 ? 91 : r == 8 ? 92 : 93);
        /// <summary>...and its floor, row by row: carpet, lightest at the tail, almost black at the front (97 is the strip's own).</summary>
        static byte Carpet(int row) => (byte)(row <= 1 ? 89 : row == 2 ? 91 : row == 3 ? 93 : row == 4 ? 96 : 99);
        public const byte Back = 255;
        /// <summary>A place that goes exactly where another goes (the bonnet's folded edge); -1: its own.</summary>
        public int[] parentOf;
        /// <summary>Per vertex of the bonnet's skin: the first index of its own triangle, which shares no vertex: the two sides of a fold keep
        /// their own normals. -1: shared.</summary>
        public int[] ownTri;
        /// <summary>Per loose shell: only the open car has it (the crash bar, the radiator); null: this is the whole car.</summary>
        public bool[] inner;
        Vector3[] grid; float[] gridArea; Vector3Int gridN; Vector3 gridAt;
        const float GridM = 0.09f;
        public float[] calm;             // per place: 1 = in the windows' band, where nothing folds
        /// <summary>What of its sheet is lamp, trim and glass (null: not known), and what holds its skin together (<see cref="CrashTaut"/>).</summary>
        public CrashHard sheet; public CrashTaut taut;
        public bool[] stiff;             // per loose shell
        /// <summary>
        /// Per stiff shell on the tail (a plate, a lamp, a badge): the places of the skin round it. It goes where THEY went and
        /// tilts with them; pushed by its own middle it sank into the panel between two corners of the mesh (the Viper's plate with
        /// a bite out of it, 12-25). null: by its own middle.
        /// </summary>
        public int[][] ride;
        /// <summary>...and how far back the piece's own outer face is over each of those places (its middle, where it does not cover the place).</summary>
        public float[][] rideFace;
        /// <summary>The point of a triangle nearest to p, as the weights of its corners.</summary>
        internal static Vector3 OnTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 ab = b - a, ac = c - a, ap = p - a; float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
            if (d1 <= 0f && d2 <= 0f) return new Vector3(1f, 0f, 0f);
            Vector3 bp = p - b; float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
            if (d3 >= 0f && d4 <= d3) return new Vector3(0f, 1f, 0f);
            float vc = d1 * d4 - d3 * d2;
            if (vc <= 0f && d1 >= 0f && d3 <= 0f) { float v = d1 / Mathf.Max(d1 - d3, 1e-12f); return new Vector3(1f - v, v, 0f); }
            Vector3 cp = p - c; float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
            if (d6 >= 0f && d5 <= d6) return new Vector3(0f, 0f, 1f);
            float vb = d5 * d2 - d1 * d6;
            if (vb <= 0f && d2 >= 0f && d6 <= 0f) { float v = d2 / Mathf.Max(d2 - d6, 1e-12f); return new Vector3(1f - v, 0f, v); }
            float va = d3 * d6 - d5 * d4;
            if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f) { float v = (d4 - d3) / Mathf.Max(d4 - d3 + d5 - d6, 1e-12f); return new Vector3(0f, 1f - v, v); }
            float q = 1f / Mathf.Max(va + vb + vc, 1e-18f); return new Vector3(1f - (vb + vc) * q, vb * q, vc * q);
        }
        /// <summary>A small lamp on the SIDE of a bumper (a marker): the skin's triangle it sits on (three places) and where on it.</summary>
        public int[][] flank; public Vector3[] flankAt;
        /// <summary>...and the same for its end at the wheel: the metal between is pressed narrower than the marker is long.</summary>
        public int[][] flankEnd; public Vector3[] flankEndAt;
        /// <summary>A chrome bumper of its own across the tail (it goes in as a whole).</summary>
        public bool tailBar;
        public Vector3[] anchor;
        /// <summary>...a lamp's own unit.</summary>
        public bool[] lens, corner;
        /// <summary>...the exhaust's tip that sits in this muffler and stands out behind it: the two move as one (-1: none).</summary>
        public int[] sits;
        /// <summary>...and how far back a wide one runs per metre across.</summary>
        public float[] slope;
        /// <summary>...a lamp under a lid (it folds away): it must not come out through it.</summary>
        public bool[] under;
        /// <summary>Per place: the lamp it lies round (it goes in with the lamp); -1: none.</summary>
        public int[] housing;
        /// <summary>The corner lamp whose housing a place belongs to (-1: none): dark once the lamp is gone.</summary>
        public int[] cornerAt;
        /// <summary>The bonnet's front edge at this place's distance from the middle, beyond a notch in it (z, mesh frame; NaN: anywhere else).</summary>
        public float[] tipZ;
        /// <summary>Where the bonnet ends behind the pop-up lamps (mesh z; NaN: a whole front edge).</summary>
        public float notchZ = float.NaN;
        /// <summary>...and how much of the lamp's way it goes.</summary>
        public float[] housed;
        /// <summary>Half the width of a loose shell as wide as the car's glass (wipers, a wing): its two ends go where the body
        /// under each goes, so a squeezed car's wipers do not stand out past its sides. 0: one piece.</summary>
        public float[] wide;
        public Bounds bounds;
        public int VertexCount => pos.Length;
        public int TriangleCount => tris.Length / 3;
        /// <summary>What the preparation took (ms, worker) and what the main thread paid to read the mesh.</summary>
        public double prepMs, readMs;
        public int authoredTris, authoredVerts;
        public volatile bool ready;
        public volatile string failed;
        // the lamp covers' points -> the body place each sits on (worker)
        public Mesh coverRest;
        public Vector3[] coverPos, coverNrm;
        public int[] coverNear;
        /// <summary>...and which pane of clear glass each belongs to (<see cref="Panes"/>).</summary>
        public int[] coverTris, paneOf; public int panes;

        /// <summary>
        /// THE CARS WHOSE BENT BODY HAS BEEN SEEN AND JUDGED (coordinator, 12-25: "a mixed state is fine, a bad looking car is not").
        /// A name here: the new shape. Any other: the dents of before, whatever its mesh allows. PSX_CRASH_FITS=all: every readable
        /// one (a bench).
        /// </summary>
        static readonly HashSet<string> fits = new HashSet<string>
        {
            "gtr_97", "sedan_98", "coupe_88", "fastback_96", "viper_gts",
            "charger_70", "gt_liftback_97", "rx7_fd_93", "rx7_fd_99", "rx7_fd_nowing", "civic_eg", "gtr_89", "gtr_99",
            "rally_coupe_98", "rally_sedan_99", "liftback_95", "flatsix_coupe", "flatsix_coupe_87",
            "fixed_roof_99", "pony_fastback_69", "gt_hardtop_73",
            "lux_coupe_97", "pony_coupe_67", "coupe_99", "longnose_71", "hatch_76",
            // (12-26, for PC145: seen in the engine at 30 and 45 mph, square and on the corner)
            "coupe_97", "roadster_99", "gt_liftback_88", "coupe_03", "rotary_coupe_87", "gt_coupe_92", "hatch_83_popup",
            "midship_coupe", "pony_coupe_96", "roadster_na_popup",
            "test5a_popup", "test5b_nose",      // (the converter's own test bodies, in no catalog)
        };
        static readonly bool allFit = Environment.GetEnvironmentVariable("PSX_CRASH_FITS") == "all";
        public static bool Fits(string key) => key == null || allFit || fits.Contains(key);

        /// <summary>By how the body is cut: 1 its tail (LAB "tailtear"), 2 its nose (LAB "frontpush").</summary>
        static readonly Dictionary<Mesh, CrashSource>[] cuts = { new Dictionary<Mesh, CrashSource>(), new Dictionary<Mesh, CrashSource>(), new Dictionary<Mesh, CrashSource>(), new Dictionary<Mesh, CrashSource>() };

        /// <summary>The source of a body mesh; null when the mesh cannot be read (its importer's Read/Write flag:
        /// the model is not in the prototype). Not <see cref="ready"/> until its worker is done, unless
        /// <paramref name="now"/>.</summary>
        /// <paramref name="whole"/>: the closed body this mesh is a piece of (a panel of its own, the open body): what is
        /// a small loose shell and where the windows are is asked of the whole car.
        public static CrashSource Of(Mesh m, Mesh covers, bool now, Mesh whole = null, CarModelDef def = null)
        {
            CrashFast.Ready();      // (main thread: the compiled loops, once)
            if (m == null || !m.isReadable || def != null && !Fits(def.key)) return null;
            if (Application.isMobilePlatform) EdgeM = 0.14f;
            var made = cuts[(CrashShape.Tear && def != null && TrunkLine.Tears(def.key) ? 1 : 0) + (CrashShape.Front && def != null && HoodLine.Tears(def.key) ? 2 : 0)];
            if (made.TryGetValue(m, out var s))
            {
                if (!now && !s.ready && s.failed == null) s.Sooner(Asking);
                if (now && !s.ready && s.failed == null)
                {
                    var wait = System.Diagnostics.Stopwatch.StartNew();
                    s.build?.Invoke();      // (still in the line: made here and now; begun: this returns at once and it is waited for)
                    CrashWorker.Hurry(true);
                    while (!s.ready && s.failed == null) System.Threading.Thread.Sleep(0);
                    CrashWorker.Hurry(false);
                    CrashCost.Wait(wait.Elapsed.TotalMilliseconds);
                }
                return s.failed == null ? s : null;
            }
            var sw = System.Diagnostics.Stopwatch.StartNew();
            s = new CrashSource { name = m.name, pos = m.vertices, nrm = m.normals, tan = m.tangents, uv = m.uv, bounds = whole != null ? whole.bounds : m.bounds };
            s.HoodOf(m, whole, def);
            int subs = m.subMeshCount;
            var sub = new int[subs][];
            for (int i = 0; i < subs; i++) sub[i] = m.GetTriangles(i);
            if (covers != null && covers.isReadable) { s.coverRest = covers; s.coverPos = covers.vertices; s.coverNrm = covers.normals; s.coverTris = covers.triangles; }
            s.readMs = sw.Elapsed.TotalMilliseconds;
            made[m] = s;
            if (now) s.Build(sub);
            else { s.build = () => s.Build(sub); s.askedAt = System.Diagnostics.Stopwatch.GetTimestamp(); s.rank = CrashWorker.Traffic + 1; s.Sooner(Asking); }
            return s.failed == null ? s : null;
        }

        /// <summary>For whom shapes are asked for now (main thread; <see cref="CrashBody.Warm"/> says it, a car that was hit asks first of all).</summary>
        internal static int Asking = CrashWorker.Hit;
        Action build; int rank; long askedAt; int begun;
        /// <summary>From being asked for to being begun, ms.</summary>
        public double waitedMs;
        /// <summary>Main thread: once in the line, and again further up when somebody more pressing wants the same shell. It is made once.</summary>
        void Sooner(int r)
        {
            if (build == null || r >= rank) return;
            rank = r; CrashWorker.Do(build, r);
        }

        /// <summary>This mesh is about to go (CrashWarm's box).</summary>
        internal static void Forget(Mesh m) { if (m is object) foreach (var c in cuts) c.Remove(m); }

        bool cornerGoes = true;
        /// <summary>Main thread: what this mesh knows of the car's bonnet.</summary>
        void HoodOf(Mesh m, Mesh whole, CarModelDef def)
        {
            if (def == null) return;
            sheet = CrashHard.For(def.key);
            cornerGoes = def.key == "gtr_97" || def.key == "sedan_98" || def.key != null && def.key.StartsWith("test5");
            var pd = CarParts.PartsDef(def) ?? def;
            Mesh hood = null;
            bool lid = false;      // a trunk lid or hatch of its own: nothing is cut out of the body for it (12-31, the Type X: its old line no longer fits)
            if (pd.openingParts != null && !CarPartsStandIn.IsStandIn(pd)) foreach (var p in pd.openingParts) { if (p.name == "Hood") hood = p.mesh; if (p.name == "Trunk" || p.name == "Hatch") lid = true; }
            if (!lid && (whole == null || m == pd.bodyOpenMesh || m == pd.bodyOpenUpMesh)) trunkLine = TrunkLine.For(def.key);
            if (hood != null && hood.isReadable)
            {
                if (m == hood) role = 1;
                else if (whole != null) role = 2;
                else { hoodPos = hood.vertices; hoodTris = hood.triangles; }
            }
            else if (whole == null) hoodLine = HoodLine.For(def.key);
            noseTear = CrashShape.Front && hoodLine != null && hoodLine.seam != null;
        }

        /// <summary>The skin as it was made, seen from ahead and from behind: how far away it is, square by square, and the triangles it is made of.</summary>
        internal sealed class SkinMap { public bool[] hid; public float[] was; public int[] tri; public byte[] cut; }
        internal readonly SkinMap[] maps = new SkinMap[2];

        /// <summary>The faces round each smoothing group as the car was made: their sum and their area (worker, once).</summary>
        internal Vector3[] restN; internal float[] restA;
        internal void Rests()
        {
            var n = new Vector3[n0.Length]; var area = new float[n0.Length];
            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                int a = tris[i], b = tris[i + 1], c = tris[i + 2]; Vector3 pa = wpos[weld[a]];
                Vector3 f = Vector3.Cross(wpos[weld[b]] - pa, wpos[weld[c]] - pa); float l = f.magnitude;
                n[smooth[a]] += f; n[smooth[b]] += f; n[smooth[c]] += f; area[smooth[a]] += l; area[smooth[b]] += l; area[smooth[c]] += l;
            }
            restA = area; System.Threading.Thread.MemoryBarrier(); restN = n;
        }

        void Build(int[][] sub)
        {
            if (System.Threading.Interlocked.Exchange(ref begun, 1) != 0) return;
            if (askedAt != 0) waitedMs = (System.Diagnostics.Stopwatch.GetTimestamp() - askedAt) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                Make(sub);
                prepMs = sw.Elapsed.TotalMilliseconds;
                System.Threading.Thread.MemoryBarrier();
                ready = true;
            }
            catch (Exception e)
            {
                failed = e.ToString();
                Debug.LogWarning("[CrashBody] " + name + " cannot bend: " + e.Message);
            }
        }

        /// <summary>Of the triangles taken for the bonnet only the largest patch that hangs together by its edges.</summary>
        static void OneSheet(List<int>[] subs, List<byte>[] tags, List<int> W, byte tag = 1)
        {
            var at = new Dictionary<long, long>(); var up = new Dictionary<long, long>(); var many = new Dictionary<long, int>();
            long Root(long q) { while (up[q] != q) { up[q] = up[up[q]]; q = up[q]; } return q; }
            for (int si = 0; si < subs.Length; si++)
                for (int i = 0; i + 2 < subs[si].Count; i += 3)
                {
                    if (tags[si][i / 3] != tag) continue;
                    long me = ((long)si << 32) | (uint)i; up[me] = me;
                    for (int e = 0; e < 3; e++)
                    {
                        long k = Key(W[subs[si][i + e]], W[subs[si][i + (e + 1) % 3]]);
                        if (at.TryGetValue(k, out long o)) up[Root(o)] = Root(me); else at[k] = me;
                    }
                }
            long best = -1; int most = 0;
            foreach (var q in new List<long>(up.Keys)) { long r = Root(q); many.TryGetValue(r, out int n); many[r] = ++n; if (n > most) { most = n; best = r; } }
            foreach (var q in new List<long>(up.Keys)) if (Root(q) != best) tags[(int)(q >> 32)][(int)(q & 0xffffffff) / 3] = 0;
        }

        /// <summary>What the bonnet's sheet closes in on every side goes with it: the steep walls of a vent or a scoop.</summary>
        static void Islands(List<int>[] subs, List<byte>[] tags, List<int> W, List<int> WC, List<Vector3> WP, int body, HoodLine line)
        {
            int places = WP.Count;
            var up = new int[places]; for (int i = 0; i < places; i++) up[i] = i;
            int Root(int q) { while (up[q] != q) { up[q] = up[up[q]]; q = up[q]; } return q; }
            var lid = new bool[places];
            for (int si = 0; si < subs.Length; si++)
                for (int i = 0; i < subs[si].Count; i++) if (tags[si][i / 3] == 1) lid[W[subs[si][i]]] = true;
            // (joined through places that are not the bonnet's: two walls that only meet at its rim are two)
            for (int si = 0; si < subs.Length; si++)
                for (int i = 0; i + 2 < subs[si].Count; i += 3)
                {
                    if (tags[si][i / 3] == 1) continue;
                    int a = -1;
                    for (int e = 0; e < 3; e++) { int w = W[subs[si][i + e]]; if (lid[w]) continue; if (a < 0) a = Root(w); else up[Root(w)] = a; }
                }
            var many = new Dictionary<int, int>(); int best = -1, most = 0;
            for (int w = 0; w < places; w++) if (!lid[w] && WC[w] == body) { int r = Root(w); many.TryGetValue(r, out int n); many[r] = ++n; if (n > most) { most = n; best = r; } }
            // (a patch counts only if all of it lies inside the bonnet's lines)
            var not = new HashSet<int> { best }; var take = new List<long>(); var of = new List<int>();
            for (int si = 0; si < subs.Length; si++)
                for (int i = 0; i + 2 < subs[si].Count; i += 3)
                {
                    if (tags[si][i / 3] == 1 || WC[W[subs[si][i]]] != body) continue;
                    int w0 = W[subs[si][i]], w1 = W[subs[si][i + 1]], w2 = W[subs[si][i + 2]], r = !lid[w0] ? Root(w0) : !lid[w1] ? Root(w1) : !lid[w2] ? Root(w2) : -1 - take.Count;
                    Vector3 m = (WP[w0] + WP[w1] + WP[w2]) / 3f;
                    if (line.Out(m, 0) > -0.004f || line.Out(m, 1) > -0.004f || !line.Ahead(m)) not.Add(r);
                    take.Add(((long)si << 32) | (uint)i); of.Add(r);
                }
            for (int i = 0; i < take.Count; i++) if (!not.Contains(of[i])) tags[(int)(take[i] >> 32)][(int)(take[i] & 0xffffffff) / 3] = 1;
        }

        static long Key(int a, int b) => a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;

        void Make(int[][] sub)
        {
            int n = pos.Length;
            authoredVerts = n;
            if (nrm == null || nrm.Length != n) nrm = new Vector3[n];
            if (tan == null || tan.Length != n) { tan = new Vector4[n]; for (int i = 0; i < n; i++) tan[i] = new Vector4(1, 0, 0, 1); }
            if (uv == null || uv.Length != n) uv = new Vector2[n];
            // ---- the points that lie on each other
            var P = new List<Vector3>(pos); var N = new List<Vector3>(nrm); var T = new List<Vector4>(tan); var U = new List<Vector2>(uv);
            var W = new List<int>(n); var WP = new List<Vector3>();
            var at = new Dictionary<Vector3Int, int>();
            for (int i = 0; i < n; i++)
            {
                var k = new Vector3Int(Mathf.RoundToInt(pos[i].x * 20000f), Mathf.RoundToInt(pos[i].y * 20000f), Mathf.RoundToInt(pos[i].z * 20000f));
                if (!at.TryGetValue(k, out int w)) { w = WP.Count; at[k] = w; WP.Add(pos[i]); }
                W.Add(w);
            }
            // ---- the loose shells
            var parent = new int[WP.Count];
            for (int i = 0; i < parent.Length; i++) parent[i] = i;
            int Root(int i) { while (parent[i] != i) { parent[i] = parent[parent[i]]; i = parent[i]; } return i; }
            foreach (var s in sub)
                for (int i = 0; i + 2 < s.Length; i += 3)
                {
                    int a = Root(W[s[i]]), b = Root(W[s[i + 1]]), c = Root(W[s[i + 2]]);
                    if (b != a) parent[b] = a;
                    c = Root(c);
                    if (c != a) parent[c] = a;
                }
            var compOf = new Dictionary<int, int>();
            var lo = new List<Vector3>(); var hi = new List<Vector3>(); var mid = new List<Vector3>(); var cnt = new List<int>();
            var WC = new List<int>(WP.Count);
            for (int i = 0; i < WP.Count; i++)
            {
                int r = Root(i);
                if (!compOf.TryGetValue(r, out int c)) { c = lo.Count; compOf[r] = c; lo.Add(WP[i]); hi.Add(WP[i]); mid.Add(Vector3.zero); cnt.Add(0); }
                lo[c] = Vector3.Min(lo[c], WP[i]); hi[c] = Vector3.Max(hi[c], WP[i]); mid[c] += WP[i]; cnt[c]++;
                WC.Add(c);
            }
            // how much of a shell is one sheet that looks up (a pop-up lamp's lid, a hood vent): the sum of its faces against their area
            var looks = new Vector3[lo.Count]; var area = new float[lo.Count]; var lidUp = new float[lo.Count];
            foreach (var s in sub)
                for (int i = 0; i + 2 < s.Length; i += 3)
                {
                    int a = W[s[i]];
                    Vector3 f = Vector3.Cross(WP[W[s[i + 1]]] - WP[a], WP[W[s[i + 2]]] - WP[a]) * 0.5f;
                    looks[WC[a]] += f; area[WC[a]] += f.magnitude; if (f.y > 0f) lidUp[WC[a]] += f.y;
                }
            var beam = new bool[lo.Count]; var lamp = new bool[lo.Count];
            lens = new bool[lo.Count]; slope = new float[lo.Count]; corner = new bool[lo.Count];
            stiff = new bool[lo.Count]; anchor = new Vector3[lo.Count]; wide = new float[lo.Count];
            Vector3 whole = bounds.size;
            // (how far a shell stands off the best flat through it)
            float Thick(int c)
            {
                double xx = 0, xy = 0, yy = 0, xz = 0, yz = 0, a = float.MaxValue, b = float.MinValue; Vector3 m = mid[c] / Mathf.Max(1, cnt[c]);
                for (int i = 0; i < WP.Count; i++) if (WC[i] == c) { Vector3 p = WP[i] - m; xx += p.x * p.x; xy += p.x * p.y; yy += p.y * p.y; xz += p.x * p.z; yz += p.y * p.z; }
                double det = xx * yy - xy * xy; if (det < 1e-12) return float.MaxValue;
                double kx = (xz * yy - yz * xy) / det, ky = (yz * xx - xz * xy) / det;
                for (int i = 0; i < WP.Count; i++) if (WC[i] == c) { Vector3 p = WP[i] - m; double t = p.z - kx * p.x - ky * p.y; a = System.Math.Min(a, t); b = System.Math.Max(b, t); }
                return (float)(b - a);
            }
            for (int c = 0; c < lo.Count; c++)
            {
                Vector3 e = hi[c] - lo[c];
                anchor[c] = mid[c] / Mathf.Max(1, cnt[c]);
                // a mirror, a tip, a lamp; a wing is wide but thin and short; the body itself and a floor pan are neither
                stiff[c] = Mathf.Max(e.y, e.z) < 0.45f && cnt[c] < 3000;
                // a lid lies IN the skin: it bends with the metal round it (as one stiff piece it stood in the air over a sunk nose, 12-25)
                if (stiff[c] && e.x * e.z > 0.03f && e.y < 0.16f && looks[c].y > 0.7f * area[c]) stiff[c] = false;
                // ...and so does a whole pop-up lamp with its lid on top (the bonnet folded and left a black hole over it, 12-25)
                float high = anchor[c].y / Mathf.Max(0.8f, bounds.max.y);
                if (stiff[c] && e.x * e.z > 0.05f && e.y < 0.32f && Mathf.Abs(anchor[c].x) < 0.75f && high > 0.38f && high < 0.66f && lidUp[c] > 0.6f * e.x * e.z) stiff[c] = false;
                // a bumper's bar and the radiator's frame reach across the nose: they bow where they were struck, without a fold
                if (stiff[c] && e.x > 0.5f && high < 0.5f) { stiff[c] = false; beam[c] = true; }
                // a lamp unit as deep as this is shortened with the nose it sits in (in one piece it stood out in front of its own lid)
                // (a flat glass swept back round the corner is no deep unit: the '87 RX-7's driving lamps bent like sheet metal. They
                // have no housing to break into either: they go with the bumper's skin, as a fog lamp does)
                bool swept = false;
                if (stiff[c] && e.x > 0.2f && e.z > 0.12f && high < 0.6f && !(swept = Thick(c) < 0.035f)) { stiff[c] = false; beam[c] = lamp[c] = true; }
                // (a lamp in the nose or the tail: a hard hit drives it some inches into its housing)
                lens[c] = stiff[c] && !swept && high > 0.38f && high < 0.62f && Mathf.Max(e.x, e.y) < 0.35f && e.z < 0.15f && Mathf.Abs(anchor[c].x) > 0.25f
                          && Mathf.Min(anchor[c].z - bounds.min.z, bounds.max.z - anchor[c].z) < 0.50f;
                // (the lamp at the corner, round into the wing: it breaks out where its housing was drawn for that. On the FD the
                // empty place was two dark splinters across the wing, 12-25)
                corner[c] = cornerGoes && stiff[c] && !swept && !lens[c] && high > 0.38f && high < 0.62f && Mathf.Abs(anchor[c].x) > 0.55f && e.z > 0.12f && e.z < 0.40f && e.y < 0.22f
                            && Mathf.Min(anchor[c].z - bounds.min.z, bounds.max.z - anchor[c].z) < 0.60f;
                // (a muffler is no lamp that runs round the corner: moved by its two ends it was drawn out into a saucer, 12-26)
                bool pipe = high < 0.32f && anchor[c].z > bounds.center.z && e.z > 0.9f * e.x && e.y > 0.5f * e.x;
                if (stiff[c] && !pipe && (e.x > 0.45f || e.x > 0.14f && high > 0.16f && high < 0.62f && Mathf.Min(anchor[c].z - bounds.min.z, bounds.max.z - anchor[c].z) < 0.60f)) 
                {
                    wide[c] = e.x * 0.5f; anchor[c].x = (lo[c].x + hi[c].x) * 0.5f;
                    // (a corner lamp runs back round the corner: its inner end is the front one)
                    if (e.x <= 0.45f) { anchor[c].z = (lo[c].z + hi[c].z) * 0.5f; slope[c] = (anchor[c].z < bounds.center.z ? 1f : -1f) * Mathf.Sign(anchor[c].x) * e.z / e.x; }
                }
            }
            var subs = new List<int>[sub.Length]; var tags = new List<byte>[sub.Length];      // (tags: 1 = a triangle of the bonnet)
            float floorY = bounds.min.y + 0.10f * whole.y;
            for (int si = 0; si < sub.Length; si++)
            {
                authoredTris += sub[si].Length / 3;
                subs[si] = new List<int>(sub[si]);
                tags[si] = new List<byte>(new byte[sub[si].Length / 3]);
                if (role == 1) for (int i = 0; i < tags[si].Count; i++) tags[si][i] = 1;
            }
            var midV = new Dictionary<long, int>(); var midW = new Dictionary<long, int>();
            bool Long(int va, int vb)
            {
                int wa = W[va], wb = W[vb];
                if (wa == wb || stiff[WC[wa]]) return false;
                Vector3 a = WP[wa], b = WP[wb];
                float lim = (a.y + b.y) * 0.5f < floorY ? EdgeFloorM : beam[WC[wa]] ? 0.17f : EdgeM;
                return (a - b).sqrMagnitude > lim * lim;
            }
            var cutAt = new Dictionary<long, float>();      // (an edge that crosses the bonnet's cut -> where, from its lower place to its higher)
            int Mid(int va, int vb)
            {
                long k = Key(va, vb);
                if (midV.TryGetValue(k, out int v)) return v;
                int wa = W[va], wb = W[vb];
                long kw = Key(wa, wb);
                float f = cutAt.TryGetValue(kw, out float at2) ? wa < wb ? at2 : 1f - at2 : 0.5f;
                if (!midW.TryGetValue(kw, out int w)) { w = WP.Count; midW[kw] = w; WP.Add(WP[wa] * (1f - f) + WP[wb] * f); WC.Add(WC[wa]); }
                v = P.Count;
                midV[k] = v;
                P.Add(WP[w]);
                Vector3 nn = N[va] * (1f - f) + N[vb] * f;
                N.Add(nn.sqrMagnitude > 1e-10f ? nn.normalized : N[va]);
                Vector4 ta = T[va], tb = T[vb];
                Vector3 tt = (Vector3)ta * (1f - f) + (Vector3)tb * f;
                tt = tt.sqrMagnitude > 1e-10f ? tt.normalized : (Vector3)ta;
                T.Add(new Vector4(tt.x, tt.y, tt.z, ta.w));
                U.Add(U[va] * (1f - f) + U[vb] * f);
                W.Add(w);
                return v;
            }
            bool Halve(Func<int, int, bool> At)
            {
                bool any = false;
                midV.Clear(); midW.Clear();
                for (int si = 0; si < subs.Length; si++)
                {
                    var src = subs[si]; var was = tags[si];
                    var dst = new List<int>(src.Count + src.Count / 2); var tg = new List<byte>(was.Count + was.Count / 2);
                    byte tag = 0;
                    void Tri(int a, int b, int c) { dst.Add(a); dst.Add(b); dst.Add(c); tg.Add(tag); }
                    for (int i = 0; i + 2 < src.Count; i += 3)
                    {
                        int a = src[i], b = src[i + 1], c = src[i + 2];
                        tag = was[i / 3];
                        bool ab = At(a, b), bc = At(b, c), ca = At(c, a);
                        int k = (ab ? 1 : 0) + (bc ? 1 : 0) + (ca ? 1 : 0);
                        if (k == 0) { Tri(a, b, c); continue; }
                        any = true;
                        if (k == 3)
                        {
                            int m0 = Mid(a, b), m1 = Mid(b, c), m2 = Mid(c, a);
                            Tri(a, m0, m2); Tri(m0, b, m1); Tri(m2, m1, c); Tri(m0, m1, m2);
                        }
                        else if (k == 1)
                        {
                            if (bc) { int t = a; a = b; b = c; c = t; }
                            else if (ca) { int t = c; c = b; b = a; a = t; }
                            int m = Mid(a, b);
                            Tri(a, m, c); Tri(m, b, c);
                        }
                        else
                        {
                            // turned until a-b is the edge that stays whole
                            if (!bc) { int t = a; a = b; b = c; c = t; }
                            else if (!ca) { int t = c; c = b; b = a; a = t; }
                            int m1 = Mid(b, c), m2 = Mid(c, a);
                            Tri(m1, c, m2);
                            if ((P[a] - P[m1]).sqrMagnitude < (P[b] - P[m2]).sqrMagnitude) { Tri(a, b, m1); Tri(a, m1, m2); }
                            else { Tri(a, b, m2); Tri(b, m1, m2); }
                        }
                    }
                    subs[si] = dst; tags[si] = tg;
                }
                return any;
            }
            // ---- the bonnet cut out along its own line
            Vector3 Face(List<int> l, int i) => Vector3.Cross(WP[W[l[i + 1]]] - WP[W[l[i]]], WP[W[l[i + 2]]] - WP[W[l[i]]]);
            bool cut = hoodLine != null || hoodPos != null;
            int most = 0;
            for (int c = 1; c < cnt.Count; c++) if (cnt[c] > cnt[most]) most = c;
            // (the line bends, a long edge does not: both its ends before the bonnet's front edge and its middle behind it, and it was
            // not cut at all - a step of 3 cm in the S2000's front edge)
            // (and again after the cut: between two points on the line the new edge itself runs beside it)
            bool Bends()
            {
                bool any = false;
                for (int pass = 0; pass < 4; pass++)
                {
                    cutAt.Clear();
                    for (int si = 0; si < subs.Length; si++)
                        for (int i = 0; i + 2 < subs[si].Count; i += 3)
                        {
                            var l = subs[si];
                            Vector3 f = Face(l, i);
                            if (WC[W[l[i]]] != most || f.y < 0.25f * f.magnitude) continue;
                            for (int e = 0; e < 3; e++)
                            {
                                int wa = W[l[i + e]], wb = W[l[i + (e + 1) % 3]];
                                if ((WP[wa] - WP[wb]).sqrMagnitude < 0.05f * 0.05f || cutAt.ContainsKey(Key(wa, wb))) continue;
                                for (int g = 0; g < 2; g++)
                                {
                                    if (!hoodLine.Near(WP[wa], g) && !hoodLine.Near(WP[wb], g)) continue;
                                    float ga = hoodLine.Out(WP[wa], g), gb = hoodLine.Out(WP[wb], g), worst = 0.003f;
                                    for (int q = 1; q < 4; q++)
                                    {
                                        float t = 0.25f * q, gm = hoodLine.Out(Vector3.Lerp(WP[wa], WP[wb], t), g);
                                        if (Mathf.Abs(gm) <= worst || ga * gm > 0f && Mathf.Abs(ga) >= 0.002f || gb * gm > 0f && Mathf.Abs(gb) >= 0.002f) continue;
                                        worst = Mathf.Abs(gm); cutAt[Key(wa, wb)] = wa < wb ? t : 1f - t;
                                    }
                                }
                            }
                        }
                    if (cutAt.Count == 0) break;
                    any = true;
                    Halve((a, b) => cutAt.ContainsKey(Key(W[a], W[b])));
                }
                return any;
            }
            for (int round = 0; hoodLine != null && round < 3; round++)
            {
                if (!Bends() && round > 0) break;
                for (int g = 0; g < 3; g++)      // (its sides, its front edge; at the cowl it stays sewn on, but along a straight line)
                {
                    cutAt.Clear();
                    for (int si = 0; si < subs.Length; si++)
                        for (int i = 0; i + 2 < subs[si].Count; i += 3)
                        {
                            var l = subs[si];
                            Vector3 f = Face(l, i);
                            if (WC[W[l[i]]] != most || f.y < 0.25f * f.magnitude) continue;
                            for (int e = 0; e < 3; e++)
                            {
                                int wa = W[l[i + e]], wb = W[l[i + (e + 1) % 3]];
                                if (!hoodLine.Near(WP[wa], g) && !hoodLine.Near(WP[wb], g)) continue;
                                float ga = hoodLine.Out(WP[wa], g), gb = hoodLine.Out(WP[wb], g);
                                if (Mathf.Abs(ga) < 0.002f || Mathf.Abs(gb) < 0.002f || ga * gb > 0f) continue;
                                // (the line has corners: across one the place is not where the two ends say, and a cut beside the
                                // line stayed sewn to the body - spikes between lid and lamp, 12-25)
                                int w0 = Mathf.Min(wa, wb), w1 = Mathf.Max(wa, wb);
                                float g0 = wa < wb ? ga : gb, t0 = 0f, t1 = 1f, t = g0 / (g0 - (wa < wb ? gb : ga));
                                for (int it = 0; it < 14; it++)
                                {
                                    float gm = hoodLine.Out(Vector3.Lerp(WP[w0], WP[w1], t), g);
                                    if (Mathf.Abs(gm) < 0.0003f) break;
                                    if (gm * g0 > 0f) t0 = t; else t1 = t;
                                    t = 0.5f * (t0 + t1);
                                }
                                cutAt[Key(wa, wb)] = t;
                            }
                        }
                    Halve((a, b) => cutAt.ContainsKey(Key(W[a], W[b])));
                }
            }
            // the bumper's own lines are known before any hit: the mesh gets its edges there (moved onto them afterwards, corners
            // 7 cm apart ran up and down between two lines 5 cm apart, and the light on them in teeth)
            if (hoodLine != null && hoodLine.foldY > 0f)
                for (int g = 0; g < 3; g++)
                {
                    cutAt.Clear();
                    float here = g == 0 ? 0f : g == 1 ? DentField.BrowM : -DentField.ChinM;
                    for (int si = 0; si < subs.Length; si++)
                        for (int i = 0; i + 2 < subs[si].Count; i += 3)
                        {
                            var l = subs[si];
                            if (WC[W[l[i]]] != most || !(hoodLine.Fore(WP[W[l[i]]]) || hoodLine.Fore(WP[W[l[i + 1]]]) || hoodLine.Fore(WP[W[l[i + 2]]]))) continue;
                            for (int e = 0; e < 3; e++)
                            {
                                int wa = W[l[i + e]], wb = W[l[i + (e + 1) % 3]];
                                float ga = hoodLine.Fold(WP[wa]) - here, gb = hoodLine.Fold(WP[wb]) - here;
                                if (Mathf.Abs(ga) < 0.008f || Mathf.Abs(gb) < 0.008f || ga * gb > 0f) continue;
                                cutAt[Key(wa, wb)] = wa < wb ? ga / (ga - gb) : gb / (gb - ga);
                            }
                        }
                    Halve((a, b) => cutAt.ContainsKey(Key(W[a], W[b])));
                }
            // (a second hull inside the first has a lid of its own under the bonnet: a grey plate with a torn edge over the engine bay)
            void NoLid()
            {
                var lo2 = new Vector3[cnt.Count]; var hi2 = new Vector3[cnt.Count]; Vector3 all0 = Vector3.one * 1e6f, all1 = -all0;
                for (int c = 0; c < cnt.Count; c++) { lo2[c] = Vector3.one * 1e6f; hi2[c] = -lo2[c]; }
                for (int w = 0; w < WP.Count; w++) { int c = WC[w]; lo2[c] = Vector3.Min(lo2[c], WP[w]); hi2[c] = Vector3.Max(hi2[c], WP[w]); }
                for (int c = 0; c < cnt.Count; c++) if (c == most) { all0 = lo2[c]; all1 = hi2[c]; }
                for (int si = 0; si < subs.Length; si++)
                {
                    int n1 = 0; var l = subs[si];
                    for (int i = 0; i + 2 < l.Count; i += 3)
                    {
                        int c = WC[W[l[i]]]; Vector3 e = hi2[c] - lo2[c], f = Face(l, i), m = (WP[W[l[i]]] + WP[W[l[i + 1]]] + WP[W[l[i + 2]]]) / 3f;
                        if (c != most && e.z > 0.7f * (all1.z - all0.z) && e.x > 0.7f * (all1.x - all0.x) && Mathf.Abs(f.y) > 0.25f * f.magnitude && m.y > all0.y + 0.35f * (all1.y - all0.y)
                            && hoodLine.Out(m, 0) < 0f && hoodLine.Out(m, 1) < 0f && hoodLine.Ahead(m)) continue;
                        for (int q = 0; q < 3; q++) l[3 * n1 + q] = l[i + q];
                        tags[si][n1++] = tags[si][i / 3];
                    }
                    l.RemoveRange(3 * n1, l.Count - 3 * n1); tags[si].RemoveRange(n1, tags[si].Count - n1);
                }
            }
            cutAt.Clear();
            var twin = new Dictionary<int, int>();      // the bonnet's place at a cut -> the one that stays with the body
            if (cut)
            {
                var own = new HashSet<Vector3Int>();
                Vector3Int Mark(Vector3 a, Vector3 b, Vector3 c) { Vector3 m = (a + b + c) * 1000f; return new Vector3Int(Mathf.FloorToInt(m.x + 0.137f), Mathf.FloorToInt(m.y + 0.291f), Mathf.FloorToInt(m.z + 0.413f)); }
                if (hoodPos != null) for (int i = 0; i + 2 < hoodTris.Length; i += 3) own.Add(Mark(hoodPos[hoodTris[i]], hoodPos[hoodTris[i + 1]], hoodPos[hoodTris[i + 2]]));
                var rest = new bool[WP.Count];
                for (int si = 0; si < subs.Length; si++)
                    for (int i = 0; i + 2 < subs[si].Count; i += 3)
                    {
                        var l = subs[si];
                        Vector3 a = WP[W[l[i]]], b = WP[W[l[i + 1]]], c = WP[W[l[i + 2]]];
                        bool is1;
                        if (hoodPos != null) is1 = own.Contains(Mark(a, b, c));
                        else { Vector3 f = Face(l, i), m = (a + b + c) / 3f; is1 = WC[W[l[i]]] == most && f.y > 0.25f * f.magnitude && hoodLine.Out(m, 0) < 0f && hoodLine.Out(m, 1) < 0f && hoodLine.Ahead(m); }
                        if (is1) tags[si][i / 3] = 1;
                    }
                // (one sheet only: the roof of a lamp's housing looks up under the same line, and hung on the lid as a strip over the lamp)
                if (hoodLine != null) { NoLid(); OneSheet(subs, tags, W); Islands(subs, tags, W, WC, WP, most, hoodLine); }
                for (int si = 0; si < subs.Length; si++)
                    for (int i = 0; i < subs[si].Count; i++) if (tags[si][i / 3] != 1) rest[W[subs[si][i]]] = true;
                // both sides of a cut have places of their own, at rest one on the other
                var mine = new Dictionary<int, int>(); var vert = new Dictionary<int, int>();
                for (int si = 0; si < subs.Length; si++)
                    for (int i = 0; i < subs[si].Count; i++)
                    {
                        if (tags[si][i / 3] != 1) continue;
                        int v = subs[si][i], w = W[v];
                        // (it hangs on the car at its rear edge and nowhere else: a corner that lay 5 to 30 mm beside the line stayed sewn
                        // to the nose, and the lid drew the skin up after it as a web or a spike, on six cars)
                        if (!rest[w] || hoodLine != null && !(Mathf.Abs(hoodLine.Out(WP[w], 0)) < 0.004f || Mathf.Abs(hoodLine.Out(WP[w], 1)) < 0.004f || hoodLine.Out(WP[w], 2) < -0.10f)) continue;
                        if (!mine.TryGetValue(w, out int w2)) { w2 = WP.Count; mine[w] = w2; twin[w2] = w; WP.Add(WP[w]); WC.Add(WC[w]); }
                        if (!vert.TryGetValue(v, out int v2)) { v2 = P.Count; vert[v] = v2; P.Add(P[v]); N.Add(N[v]); T.Add(T[v]); U.Add(U[v]); W.Add(w2); }
                        subs[si][i] = v2;
                    }
            }
            // ---- the trunk's lid, or the hatch, cut out along its own line
            if (trunkLine != null)
            {
                var tl = trunkLine;
                bool Out(List<int> l, int i) { Vector3 f = Face(l, i); return WC[W[l[i]]] == most && (f.y > 0.15f * f.magnitude || f.z > 0.15f * f.magnitude); }
                for (int g = 0; g < 4; g++)
                {
                    cutAt.Clear();
                    for (int si = 0; si < subs.Length; si++)
                        for (int i = 0; i + 2 < subs[si].Count; i += 3)
                        {
                            var l = subs[si];
                            if (tags[si][i / 3] != 0 || !Out(l, i)) continue;
                            for (int e = 0; e < 3; e++)
                            {
                                int wa = W[l[i + e]], wb = W[l[i + (e + 1) % 3]];
                                if (!tl.Near(WP[wa], g) && !tl.Near(WP[wb], g)) continue;
                                float ga = tl.Out(WP[wa], g), gb = tl.Out(WP[wb], g);
                                if (Mathf.Abs(ga) < 0.002f || Mathf.Abs(gb) < 0.002f || ga * gb > 0f) continue;
                                cutAt[Key(wa, wb)] = wa < wb ? ga / (ga - gb) : gb / (gb - ga);
                            }
                        }
                    if (cutAt.Count > 0) Halve((a, b) => cutAt.ContainsKey(Key(W[a], W[b])));
                }
                cutAt.Clear();
                for (int si = 0; si < subs.Length; si++)
                    for (int i = 0; i + 2 < subs[si].Count; i += 3)
                    {
                        var l = subs[si];
                        Vector3 m = (WP[W[l[i]]] + WP[W[l[i + 1]]] + WP[W[l[i + 2]]]) / 3f;
                        // (at the back every face counts: the walls of a plate's recess look down and to the side)
                        if (tags[si][i / 3] == 0 && WC[W[l[i]]] == most && tl.In(m) && (tl.end == null && m.z > tl.bay + 0.25f || Out(l, i))) tags[si][i / 3] = 2;
                    }
                OneSheet(subs, tags, W, 2);
                // (the trim along a tailgate's edge has backs and sides of its own: left with the body they stood in the gap as hairs, 12-29)
                if (tl.hatch)
                    for (int si = 0; si < subs.Length; si++)
                        for (int i = 0; i + 2 < subs[si].Count; i += 3)
                            if (tags[si][i / 3] == 0 && WC[W[subs[si][i]]] == most && tl.In((WP[W[subs[si][i]]] + WP[W[subs[si][i + 1]]] + WP[W[subs[si][i + 2]]]) / 3f)
                                && (WP[W[subs[si][i]]].y + WP[W[subs[si][i + 1]]].y + WP[W[subs[si][i + 2]]].y) / 3f > tl.edge + 0.06f) tags[si][i / 3] = 2;
                var rest2 = new bool[WP.Count]; var mine2 = new Dictionary<int, int>(); var vert2 = new Dictionary<int, int>();
                for (int si = 0; si < subs.Length; si++)
                    for (int i = 0; i < subs[si].Count; i++) if (tags[si][i / 3] != 2) rest2[W[subs[si][i]]] = true;
                for (int si = 0; si < subs.Length; si++)
                    for (int i = 0; i < subs[si].Count; i++)
                    {
                        if (tags[si][i / 3] != 2) continue;
                        int v = subs[si][i], w = W[v];
                        // (a tailgate's black trim has backs of its own beside the line; sewn to them its edge stayed half behind and hung in shards, 12-29)
                        if (!rest2[w] || !(tl.On(WP[w]) || tl.hatch && WP[w].z > tl.hinge + 0.02f)) continue;
                        if (!mine2.TryGetValue(w, out int w2)) { w2 = WP.Count; mine2[w] = w2; twin[w2] = w; WP.Add(WP[w]); WC.Add(WC[w]); }
                        if (!vert2.TryGetValue(v, out int v2)) { v2 = P.Count; vert2[v] = v2; P.Add(P[v]); N.Add(N[v]); T.Add(T[v]); U.Add(U[v]); W.Add(w2); }
                        subs[si][i] = v2;
                    }
                trunkCut = mine2.Count > 8;
                // (cards and housings behind the lamps end over the shelf: with the gate up they stood in it as black teeth, 12-29. Only what lies
                // a hand before the gate's rear edge: nearer to it they are the lamps one sees. A loose card of a few faces is never one)
                if (trunkCut && tl.hatch)
                {
                    var lid2 = new bool[WP.Count];
                    for (int si = 0; si < subs.Length; si++) for (int i = 0; i < subs[si].Count; i++) if (tags[si][i / 3] == 2) lid2[W[subs[si][i]]] = true;
                    var faces = new Dictionary<int, int>(); for (int si = 0; si < subs.Length; si++) for (int i = 0; i + 2 < subs[si].Count; i += 3) { int c3 = WC[W[subs[si][i]]]; faces.TryGetValue(c3, out int n3); faces[c3] = n3 + 1; }
                    bool Card(int w) => faces.TryGetValue(WC[w], out int n3) && n3 <= 4;
                    var low3 = new List<Vector3>(); for (int w = 0; w < WP.Count; w++) if (lid2[w] && WP[w].z > tl.bay && WP[w].y < tl.edge + 0.05f) low3.Add(WP[w]);
                    float Rear(float x) { float z = 9f; foreach (var q in low3) if (Mathf.Abs(q.x - x) < 0.09f) z = Mathf.Min(z, q.z); return z; }
                    for (int w = 0; w < WP.Count; w++)
                        if (!lid2[w] && !twin.ContainsValue(w) && tl.Under(WP[w]) && (Card(w) || WP[w].z < Rear(WP[w].x) - 0.05f)) { var q = WP[w]; q.y = tl.edge - 0.012f; WP[w] = q; }
                    for (int si = 0; si < subs.Length; si++) for (int i = 0; i < subs[si].Count; i++) P[subs[si][i]] = WP[W[subs[si][i]]];
                }
                // ---- and the skin of the tail behind it, along its gap to the quarter panels
                if (trunkCut && tl.seam != null)
                {
                    cutAt.Clear();
                    for (int si = 0; si < subs.Length; si++)
                        for (int i = 0; i + 2 < subs[si].Count; i += 3)
                        {
                            var l = subs[si];
                            if (tags[si][i / 3] != 0 || WC[W[l[i]]] != most) continue;
                            for (int e = 0; e < 3; e++)
                            {
                                int wa = W[l[i + e]], wb = W[l[i + (e + 1) % 3]];
                                if (WP[wa].z < tl.bay || WP[wb].z < tl.bay) continue;
                                float ga = tl.Seam(WP[wa]), gb = tl.Seam(WP[wb]);
                                if (Mathf.Abs(ga) < 0.002f || Mathf.Abs(gb) < 0.002f || ga * gb > 0f) continue;
                                cutAt[Key(wa, wb)] = wa < wb ? ga / (ga - gb) : gb / (gb - ga);
                            }
                        }
                    if (cutAt.Count > 0) Halve((a, b) => cutAt.ContainsKey(Key(W[a], W[b])));
                    cutAt.Clear();
                    var stays = new bool[WP.Count]; var mine3 = new Dictionary<int, int>(); var vert3 = new Dictionary<int, int>();
                    for (int si = 0; si < subs.Length; si++)
                        for (int i = 0; i + 2 < subs[si].Count; i += 3)
                        {
                            var l = subs[si];
                            if (tags[si][i / 3] == 0 && WC[W[l[i]]] == most && tl.Behind((WP[W[l[i]]] + WP[W[l[i + 1]]] + WP[W[l[i + 2]]]) / 3f)) tags[si][i / 3] = 3;
                            else for (int e = 0; e < 3; e++) stays[W[l[i + e]]] = true;
                        }
                    for (int si = 0; si < subs.Length; si++)
                        for (int i = 0; i < subs[si].Count; i++)
                        {
                            if (tags[si][i / 3] != 3) continue;
                            int v = subs[si][i], w = W[v];
                            if (!stays[w]) continue;
                            if (!mine3.TryGetValue(w, out int w2)) { w2 = WP.Count; mine3[w] = w2; twin[w2] = w; WP.Add(WP[w]); WC.Add(WC[w]); }
                            if (!vert3.TryGetValue(v, out int v2)) { v2 = P.Count; vert3[v] = v2; P.Add(P[v]); N.Add(N[v]); T.Add(T[v]); U.Add(U[v]); W.Add(w2); }
                            subs[si][i] = v2;
                        }
                    coverCut = mine3.Count > 8;
                }
            }
            // ---- the bumper's skin at the front, along its gap to the wings (12-29): its struck end comes off as the tail's does
            if (noseTear)
            {
                var hl = hoodLine;
                for (int g = 0; g < 3; g++)      // (the gap twice: it bends)
                {
                    cutAt.Clear();
                    for (int si = 0; si < subs.Length; si++)
                        for (int i = 0; i + 2 < subs[si].Count; i += 3)
                        {
                            var l = subs[si];
                            if (tags[si][i / 3] != 0 || WC[W[l[i]]] != most) continue;
                            for (int e = 0; e < 3; e++)
                            {
                                int wa = W[l[i + e]], wb = W[l[i + (e + 1) % 3]]; Vector3 pa = WP[wa], pb = WP[wb];
                                if (g < 2 && (Mathf.Abs(pa.x) < hl.seam[0].x - 0.01f || Mathf.Abs(pb.x) < hl.seam[0].x - 0.01f || pa.z * hl.nose < hl.seamZ - 0.15f || pb.z * hl.nose < hl.seamZ - 0.15f)) continue;
                                float ga = g < 2 ? hl.Seam(pa) : pa.z * hl.nose - hl.seamZ, gb = g < 2 ? hl.Seam(pb) : pb.z * hl.nose - hl.seamZ;
                                if (g == 2 && (hl.Seam(pa) < -0.02f || hl.Seam(pb) < -0.02f)) continue;
                                if (Mathf.Abs(ga) < 0.002f || Mathf.Abs(gb) < 0.002f || ga * gb > 0f) continue;
                                cutAt[Key(wa, wb)] = wa < wb ? ga / (ga - gb) : gb / (gb - ga);
                            }
                        }
                    if (cutAt.Count > 0) Halve((a, b) => cutAt.ContainsKey(Key(W[a], W[b])));
                }
                cutAt.Clear();
                var stays = new bool[WP.Count]; var mine4 = new Dictionary<int, int>(); var vert4 = new Dictionary<int, int>();
                for (int si = 0; si < subs.Length; si++)
                    for (int i = 0; i + 2 < subs[si].Count; i += 3)
                    {
                        var l = subs[si]; Vector3 fn = Face(l, i), m = (WP[W[l[i]]] + WP[W[l[i + 1]]] + WP[W[l[i + 2]]]) / 3f; float ahead = fn.z * hl.nose / Mathf.Max(1e-12f, fn.magnitude);
                        if (tags[si][i / 3] == 0 && WC[W[l[i]]] == most && hl.WellFront(m, ahead)) { l[i + 1] = l[i + 2] = l[i]; continue; }      // (gone)
                        if (tags[si][i / 3] == 0 && WC[W[l[i]]] == most && hl.Skin(m, ahead)) tags[si][i / 3] = 4;
                        else for (int e = 0; e < 3; e++) stays[W[l[i + e]]] = true;
                    }
                for (int si = 0; si < subs.Length; si++)
                    for (int i = 0; i < subs[si].Count; i++)
                    {
                        if (tags[si][i / 3] != 4) continue;
                        int v = subs[si][i], w = W[v];
                        if (!stays[w]) continue;
                        if (!mine4.TryGetValue(w, out int w2)) { w2 = WP.Count; mine4[w] = w2; twin[w2] = w; WP.Add(WP[w]); WC.Add(WC[w]); }
                        if (!vert4.TryGetValue(v, out int v2)) { v2 = P.Count; vert4[v] = v2; P.Add(P[v]); N.Add(N[v]); T.Add(T[v]); U.Add(U[v]); W.Add(w2); }
                        subs[si][i] = v2;
                    }
                noseCut = mine4.Count > 8;
            }
            // ---- long triangles halved
            for (int pass = 0; pass < 7; pass++)
            {
                if (cut || trunkCut || noseCut)
                {
                    // (the middle of a cut edge belongs to one side as its ends do)
                    if (!Halve(Long)) break;
                    foreach (var e in midW)
                    {
                        int a = (int)(e.Key >> 32), b = (int)(e.Key & 0xffffffff);
                        if (twin.TryGetValue(a, out int ta2) && twin.TryGetValue(b, out int tb2) && midW.TryGetValue(Key(ta2, tb2), out int m)) twin[e.Value] = m;
                    }
                }
                else if (!Halve(Long)) break;
            }
            // ---- every place's side; the folded edge, the dark underside and the bay
            var par = new List<int>(); var dk = new List<byte>(new byte[P.Count]);
            part = new byte[WP.Count];
            if (role != 0) for (int i = 0; i < part.Length; i++) part[i] = (byte)role;
            else if (cut)
            {
                for (int i = 0; i < part.Length; i++) part[i] = 2;
                for (int si = 0; si < subs.Length; si++) for (int i = 0; i < subs[si].Count; i++) if (tags[si][i / 3] == 1) part[W[subs[si][i]]] = 1;
            }
            // (4: the bumper's skin about the line it breaks along)
            if (hoodLine != null && cut)
                for (int si = 0; si < subs.Length; si++)
                    for (int i = 0; i < subs[si].Count; i++)
                    {
                        int v = subs[si][i], w = W[v];
                        if (part[w] == 2 && WC[w] == most && hoodLine.Bumper(WP[w]) && N[v].z * hoodLine.nose > 0.30f) part[w] = 4;
                    }
            var own3 = new List<int>(P.Count);
            for (int i = 0; i < P.Count; i++) own3.Add(-1);
            if (cut || role == 1)
                for (int si = 0; si < subs.Length; si++)
                {
                    var l = subs[si]; int skin = l.Count;
                    int Add(Vector3 p, Vector3 face, int from, int place, byte d) { P.Add(p); N.Add(face); T.Add(T[from]); U.Add(U[from]); W.Add(place); dk.Add(d); own3.Add(-1); return P.Count - 1; }
                    if (cut && liner)
                    {
                        // (each side of an edge that belongs to one bonnet triangle only is the bonnet's rim)
                        var once = new Dictionary<long, int>();
                        for (int i = 0; i + 2 < skin; i += 3)
                            if (tags[si][i / 3] == 1)
                                for (int e = 0; e < 3; e++) { long k = Key(W[l[i + e]], W[l[i + (e + 1) % 3]]); once[k] = once.ContainsKey(k) ? -1 : 1; }
                        // (which way the rim runs: a place on the front edge must not be moved off it)
                        var across = new Dictionary<int, float>(); float ahead = -10f;
                        for (int i = 0; i + 2 < skin; i += 3)
                            if (tags[si][i / 3] == 1)
                                for (int e = 0; e < 3; e++)
                                {
                                    int wa = W[l[i + e]], wb = W[l[i + (e + 1) % 3]];
                                    ahead = Mathf.Max(ahead, -WP[wa].z);
                                    if (once[Key(wa, wb)] == -1 || WP[wa].z > 0f) continue;
                                    float o = Mathf.Abs(WP[wa].x - WP[wb].x) - Mathf.Abs(WP[wa].z - WP[wb].z);
                                    across.TryGetValue(wa, out float x0); across[wa] = x0 + o;
                                    across.TryGetValue(wb, out x0); across[wb] = x0 + o;
                                }
                        foreach (var e in across) if (e.Value > 0f && -WP[e.Key].z > ahead - 0.45f) part[e.Key] = 3;
                        // (the bay begins behind the lamps and the grille: they stand right under the front edge)
                        // (light falls in at the gap and is gone a foot further in: a hole with a floor, not a black stripe)
                        var rimAt = new List<Vector3>();
                        foreach (var e in once) if (e.Value == 1) { Vector3 p = WP[(int)(e.Key >> 32)]; if (p.z < 0f) rimAt.Add(p); }
                        byte Light(int w)
                        {
                            float q = 9f; Vector3 p = WP[w];
                            foreach (var r in rimAt) { float dx = r.x - p.x, dz = r.z - p.z; q = Mathf.Min(q, dx * dx + dz * dz); }
                            float t = Mathf.Clamp01(1f - Mathf.Sqrt(q) / 0.34f);
                            return (byte)(2 + (int)(8f + 44f * t * t));
                        }
                        // (its floor: close under the lid at the front, where the lamps stand before it, and falling away to the back)
                        // (the wall beside the lamps: no deeper than their lids; behind them down to where nothing shows through)
                        float Brow(int w) => hoodLine == null ? 0.028f : Mathf.Lerp(0.028f, 0.15f, (-hoodLine.Out(WP[w], 1) - 0.02f) / 0.06f);
                        float Floor(int w) { Vector3 p = WP[w]; float q = hoodLine != null ? hoodLine.Out(p, 1) : -p.z - ahead; return Mathf.Lerp(0.05f, 0.15f, (-q - 0.24f) / 0.35f); }
                        bool Under(Vector3 p) => hoodLine != null ? hoodLine.Out(p, 1) < -0.20f : -p.z < ahead - 0.30f;
                        var low = new Dictionary<int, int>(); var lip = new Dictionary<int, int>(); var deep = new Dictionary<int, int>(); var brow = new Dictionary<int, int>();
                        int Below(Dictionary<int, int> to, int w, float by, bool child)
                        {
                            if (to.TryGetValue(w, out int q)) return q;
                            q = WP.Count; to[w] = q; WP.Add(WP[w] - new Vector3(0f, by, 0f)); WC.Add(WC[w]);
                            while (par.Count < q) par.Add(-1);
                            par.Add(child ? w : -1);
                            return q;
                        }
                        for (int i = 0; i + 2 < skin; i += 3)
                        {
                            if (tags[si][i / 3] != 1) continue;
                            int a = l[i], b = l[i + 1], c = l[i + 2];
                            // its underside
                            l.Add(Add(P[c], -N[c], c, W[c], 1)); l.Add(Add(P[b], -N[b], b, W[b], 1)); l.Add(Add(P[a], -N[a], a, W[a], 1));
                            // the bay under it
                            int under = (Under(WP[W[a]]) ? 1 : 0) + (Under(WP[W[b]]) ? 1 : 0) + (Under(WP[W[c]]) ? 1 : 0);
                            int wa = Below(low, W[a], Floor(W[a]), false), wb = Below(low, W[b], Floor(W[b]), false), wc2 = Below(low, W[c], Floor(W[c]), false);
                            if (under == 3) { l.Add(Add(WP[wa], N[a], a, wa, Light(wa))); l.Add(Add(WP[wb], N[b], b, wb, Light(wb))); l.Add(Add(WP[wc2], N[c], c, wc2, Light(wc2))); }
                            for (int e = 0; e < 3; e++)
                            {
                                int va = l[i + e], vb = l[i + (e + 1) % 3];
                                bool ua = Under(WP[W[va]]), ub = Under(WP[W[vb]]);
                                if (once[Key(W[va], W[vb])] == -1)
                                {
                                    // its front wall, down behind the lamps
                                    if (under == 2 && ua && ub)
                                    {
                                        int da = Below(deep, low[W[va]], 0.24f, false), db = Below(deep, low[W[vb]], 0.24f, false);
                                        Vector3 way = WP[W[vb]] - WP[W[va]], to = Vector3.Cross(way, Vector3.up).normalized;
                                        if (Vector3.Dot(to, WP[W[l[i + (e + 2) % 3]]] - WP[W[va]]) < 0f) to = -to;      // (to the front of it, where the lamps are)
                                        Quad(va, low[W[va]], vb, low[W[vb]], db, da, to, 30, 12);
                                        bayWall.Add(low[W[va]]); bayWall.Add(low[W[vb]]); bayWall.Add(da); bayWall.Add(db);
                                        // (it runs in steps along the mesh: of a step along the car one sees either side, and saw the sky through it)
                                        if (Mathf.Abs(way.z) > 0.6f * Mathf.Abs(way.x)) Quad(va, low[W[va]], vb, low[W[vb]], db, da, -to, 30, 12);
                                    }
                                    continue;
                                }
                                Vector3 along = WP[W[vb]] - WP[W[va]], away = Vector3.Cross(along, Vector3.up).normalized;      // (away from the triangle)
                                Vector3 third = WP[W[l[i + (e + 2) % 3]]] - WP[W[va]];
                                if (Vector3.Dot(away, third) > 0f) away = -away;
                                if (!twin.ContainsKey(W[va]) || !twin.ContainsKey(W[vb]))
                                {
                                    // (where it is not cut, at the cowl: the bay ends in a wall)
                                    // (it runs in teeth along the mesh; lit as the one wall it stands for)
                                    if (ua && ub) Quad(va, W[va], vb, W[vb], low[W[vb]], low[W[va]], -away, 40, 30, new Vector3(0f, 0f, -1f));
                                    continue;
                                }
                                // the sheet's edge, turned down two centimetres
                                int la = Below(lip, W[va], 0.022f, true), lb = Below(lip, W[vb], 0.022f, true);
                                void Quad(int p0, int w0, int p1, int w1, int w2, int w3, Vector3 nn, byte d, byte dl, Vector3 lit = default)
                                {
                                    bool turn = Vector3.Dot(Vector3.Cross(WP[w1] - WP[w0], WP[w2] - WP[w0]), nn) < 0f;
                                    if (lit != default) nn = lit;
                                    int q0 = Add(WP[w0], nn, p0, w0, d), q1 = Add(WP[w1], nn, p1, w1, d), q2 = Add(WP[w2], nn, p1, w2, dl), q3 = Add(WP[w3], nn, p0, w3, dl);
                                    if (turn) { l.Add(q0); l.Add(q2); l.Add(q1); l.Add(q0); l.Add(q3); l.Add(q2); }
                                    else { l.Add(q0); l.Add(q1); l.Add(q2); l.Add(q0); l.Add(q2); l.Add(q3); }
                                }
                                Quad(va, W[va], vb, W[vb], lb, la, away, 0, 0);
                                // the wall of the bay under the fender's edge
                                // (beside the lamps no deeper than their lids: the corner lamp stands right under this edge)
                                if (!ua || !ub) { if (part[W[va]] != 3 || part[W[vb]] != 3) Quad(va, twin[W[va]], vb, twin[W[vb]], Below(brow, W[vb], Brow(W[vb]), false), Below(brow, W[va], Brow(W[va]), false), -away, 82, 62); }
                                else Quad(va, twin[W[va]], vb, twin[W[vb]], low[W[vb]], low[W[va]], -away, 82, 52);
                            }
                        }
                    }
                    // round the lamps the skin has a back: with the bonnet up one looks in there from above, and saw the sky through it
                    if (cut && liner)
                    {
                        int B(int v) => Add(P[v], -N[v], v, W[v], 1);
                        bool In(int v) { Vector3 p = WP[W[v]]; return p.z < 0f && p.y > 0.50f && Mathf.Abs(p.x) > 0.25f && (hoodLine == null || -p.z > hoodLine.front[hoodLine.front.Length - 1].y - 0.80f); }
                        // (not where the model has both sides of its own, the AE86's wings: the back of the inner side lay on the paint
                        // as a second skin in the same place, and the two showed through each other in dots)
                        long Tri(int a, int c, int d)
                        {
                            a = W[a]; c = W[c]; d = W[d];
                            while (a > c || a > d) { int q = a; a = c; c = d; d = q; }
                            return ((long)a << 42) | ((long)c << 21) | (uint)d;
                        }
                        var has = new HashSet<long>();
                        for (int i = 0; i + 2 < skin; i += 3) if (In(l[i])) has.Add(Tri(l[i], l[i + 1], l[i + 2]));
                        for (int i = 0; i + 2 < skin; i += 3)
                            if (tags[si][i / 3] != 1 && In(l[i]) && In(l[i + 1]) && In(l[i + 2]) && !has.Contains(Tri(l[i], l[i + 2], l[i + 1]))) { l.Add(B(l[i])); l.Add(B(l[i + 2])); l.Add(B(l[i + 1])); }
                    }
                    // the bonnet's own skin: no vertex in two triangles, so that a fold has two sides
                    for (int i = 0; i + 2 < skin; i += 3)
                        if (tags[si][i / 3] == 1 || part[W[l[i]]] == 4 && part[W[l[i + 1]]] == 4 && part[W[l[i + 2]]] == 4)
                            for (int e = 0; e < 3; e++)
                            {
                                int v = l[i + e];
                                P.Add(P[v]); N.Add(N[v]); T.Add(T[v]); U.Add(U[v]); W.Add(W[v]); dk.Add(0); own3.Add((si << 26) | i);
                                l[i + e] = P.Count - 1;
                            }
                }
            // A LAMP LOW IN THE BUMPER STANDS IN A HOLE of its own size, and many models have nothing behind it: the bumper bends, the
            // lamp does not, and beside it one saw the road (the '88 liftback's fog lamps, 12-25). It gets a dark back, a finger behind it and
            // two wider, that goes where it goes.
            for (int c = 0; c < lens.Length; c++)
            {
                Vector3 e = hi[c] - lo[c], m = (lo[c] + hi[c]) * 0.5f;
                if (!stiff[c] || lens[c] || corner[c] || lo[c].z > bounds.min.z + 0.45f || m.y > 0.40f * bounds.max.y || Mathf.Abs(m.x - bounds.center.x) < 0.25f
                    || e.x < 0.09f || e.x > 0.36f || e.y < 0.06f || e.y > 0.22f || e.z > 0.16f || e.x * e.y < 0.008f) continue;
                for (int si = 0; si < subs.Length; si++)
                {
                    var l = subs[si]; int from = -1;
                    for (int i = 0; i < tags[si].Count * 3 && from < 0; i++) if (WC[W[l[i]]] == c) from = l[i];
                    if (from < 0) continue;
                    var q = new int[4]; const float Wider = 0.032f; float back = 0f;
                    for (int i = 0; i < WP.Count; i++) if (WC[i] == c) back = Mathf.Max(back, WP[i].z - anchor[c].z - (WP[i].x - anchor[c].x) * slope[c]);      // (bowed, or leaning back)
                    back += 0.012f;
                    for (int k = 0; k < 4; k++)
                    {
                        float x = (k == 1 || k == 2 ? hi[c].x + Wider : lo[c].x - Wider), y = k > 1 ? hi[c].y + Wider : lo[c].y - Wider;
                        int place = WP.Count; WP.Add(new Vector3(x, y, anchor[c].z + (x - anchor[c].x) * slope[c] + back)); WC.Add(c);
                        P.Add(WP[place]); N.Add(Vector3.back); T.Add(T[from]); U.Add(U[from]); W.Add(place); dk.Add(1); own3.Add(-1); q[k] = P.Count - 1;
                    }
                    bool turn = Vector3.Cross(WP[W[q[1]]] - WP[W[q[0]]], WP[W[q[2]]] - WP[W[q[0]]]).z > 0f;
                    if (turn) { l.Add(q[0]); l.Add(q[2]); l.Add(q[1]); l.Add(q[0]); l.Add(q[3]); l.Add(q[2]); }
                    else { l.Add(q[0]); l.Add(q[1]); l.Add(q[2]); l.Add(q[0]); l.Add(q[2]); l.Add(q[3]); }
                    break;
                }
            }
            trunk = new byte[WP.Count];
            var rim2 = new HashSet<int>();      // (the dark wall that hangs from the body's own edge round the lid)
            if (trunkCut)
                for (int si = 0; si < subs.Length; si++)
                {
                    var l = subs[si]; int skin = tags[si].Count * 3;
                    int Add(Vector3 p, Vector3 face, int from, int place, byte d) { P.Add(p); N.Add(face); T.Add(T[from]); U.Add(U[from]); W.Add(place); dk.Add(d); own3.Add(-1); return P.Count - 1; }
                    var once = new Dictionary<long, int>();
                    for (int i = 0; i + 2 < skin; i += 3)
                    {
                        if (tags[si][i / 3] != 2) continue;
                        for (int e = 0; e < 3; e++)
                        {
                            int w = W[l[i + e]]; trunk[w] = 1;
                            long k = Key(w, W[l[i + (e + 1) % 3]]); once[k] = once.ContainsKey(k) ? -1 : 1;
                        }
                    }
                    if (once.Count == 0) continue;
                    var lip = new Dictionary<int, int>(); var wall = new Dictionary<int, int>(); var sides = new Dictionary<int, int>();
                    // (a tailgate, 12-29: the ledge over the lamps ends AT the shelf and goes where it goes; let down with the tail it left a hole there)
                    int Ledge(int w)
                    {
                        if (wall.TryGetValue(w, out int q)) return q;
                        Vector3 p = WP[w]; p.z -= 0.16f; p.y = trunkLine.edge - 0.017f; int near = w; float best = float.MaxValue;
                        for (int i = 0; i < trunk.Length; i++) if (trunk[i] == 1 && !trunkLine.Wing(WP[i])) { float m2 = (WP[i] - p).sqrMagnitude; if (m2 < best) { best = m2; near = i; } }
                        q = WP.Count; wall[w] = q; WP.Add(p); WC.Add(WC[w]); while (par.Count < q) par.Add(-1); par.Add(-2 - near);
                        return q;
                    }
                    int In(Dictionary<int, int> to, int w, float by, int rides, bool down = false)
                    {
                        if (to.TryGetValue(w, out int q)) return q;
                        q = WP.Count; to[w] = q; WP.Add(down ? new Vector3(WP[w].x * (WP[w].z > trunkLine.bay ? 0.98f : 0.95f), trunkLine.edge - (WP[w].z > trunkLine.bay ? 0.02f : 0.04f), WP[w].z) : WP[w] + trunkLine.Inward(WP[w]) * by); WC.Add(WC[w]);
                        while (par.Count < q) par.Add(-1);
                        par.Add(rides);      // (w: with the lid; -2 - w: with the body the lid lies on; its twin: with the very edge the lid was cut from)
                        if (rides >= 0 && rides != w) rim2.Add(q);
                        return q;
                    }
                    // (along: d at its first and its last corner, dl at the two between them)
                    void Quad(int p0, int w0, int p1, int w1, int w2, int w3, Vector3 nn, byte d, byte dl, bool along = false)
                    {
                        bool turn = Vector3.Dot(Vector3.Cross(WP[w1] - WP[w0], WP[w2] - WP[w0]), nn) < 0f;
                        int q0 = Add(WP[w0], nn, p0, w0, d), q1 = Add(WP[w1], nn, p1, w1, along ? dl : d), q2 = Add(WP[w2], nn, p1, w2, dl), q3 = Add(WP[w3], nn, p0, w3, along ? d : dl);
                        if (turn) { l.Add(q0); l.Add(q2); l.Add(q1); l.Add(q0); l.Add(q3); l.Add(q2); }
                        else { l.Add(q0); l.Add(q1); l.Add(q2); l.Add(q0); l.Add(q2); l.Add(q3); }
                    }
                    for (int i = 0; i + 2 < skin; i += 3)
                    {
                        if (tags[si][i / 3] != 2) continue;
                        int a = l[i], b = l[i + 1], c = l[i + 2];
                        Vector3 ma = (WP[W[a]] + WP[W[b]] + WP[W[c]]) / 3f;
                        if (ma.z > trunkLine.bay)      // (not under the glass: there is the cabin)
                        {
                            l.Add(Add(P[c], -N[c], c, W[c], 1)); l.Add(Add(P[b], -N[b], b, W[b], 1)); l.Add(Add(P[a], -N[a], a, W[a], 1));
                        }
                        for (int e = 0; e < 3; e++)
                        {
                            int va = l[i + e], vb = l[i + (e + 1) % 3], wa = W[va], wb = W[vb];
                            if (once[Key(wa, wb)] == -1 || !twin.TryGetValue(wa, out int ta2) || !twin.TryGetValue(wb, out int tb2)) continue;
                            if (trunkLine.hatch && !(trunkLine.On(WP[wa]) && trunkLine.On(WP[wb]))) continue;      // (cut loose beside the line: no edge of its own)
                            Vector3 along = WP[wb] - WP[wa], n3 = -(trunkLine.Inward(WP[wa]) + trunkLine.Inward(WP[wb])).normalized, away = Vector3.Cross(along, n3).normalized, third = WP[W[l[i + (e + 2) % 3]]] - WP[wa];
                            if (Vector3.Dot(away, third) > 0f) away = -away;
                            Quad(va, wa, vb, wb, In(lip, wb, 0.020f, wb), In(lip, wa, 0.020f, wa), away, 0, 0);       // the sheet's edge, turned in
                            bool own = trunkLine.end != null;      // (12-28: through the finger between this wall and the edge over it one saw the road)
                            float by = ma.z > trunkLine.bay ? 0.16f : own ? 0.09f : 0.05f;
                            // (a tailgate's sides: down to its shelf, or beside the sprung gate one looked through the whole car, 12-29)
                            bool Side(int w) => trunkLine.Near(WP[w], 0) && Mathf.Abs(trunkLine.Out(WP[w], 0)) < 0.004f;
                            if (trunkLine.hatch && Side(wa) && Side(wb)) Quad(va, ta2, vb, tb2, In(sides, wb, by, tb2, true), In(sides, wa, by, ta2, true), -away, 96, 90);      // (the shelf's gray, not the paint's)
                            else if (trunkLine.hatch && ma.z > trunkLine.bay) Quad(va, ta2, vb, tb2, Ledge(wb), Ledge(wa), -away, 96, 95);
                            else Quad(va, ta2, vb, tb2, In(wall, wb, by, own ? tb2 : -2 - wb), In(wall, wa, by, own ? ta2 : -2 - wa), -away, 60, 9);
                        }
                    }
                    // THE EMPTY TRUNK: one dark floor and one dark wall behind the lid (12-25: a layer under each of the lid's own
                    // triangles left holes where the car has no sheet, under the feet of a wing)
                    float flat = float.MaxValue, roof = 0f, half = 0f, low2 = trunkLine.edge - 0.05f; int any = -1;
                    const int cols = 10;
                    var behind = new float[cols + 1]; for (int q = 0; q <= cols; q++) behind[q] = float.MaxValue;
                    var lids = new HashSet<int>();
                    for (int i = 0; i < skin; i++)
                        if (tags[si][i / 3] == 2)
                        {
                            Vector3 p = WP[W[l[i]]]; any = l[i];
                            if (trunkLine.Wing(p) || !lids.Add(W[l[i]])) continue;      // (the box is as wide and as high as the lid, not as the wing on it)
                            half = Mathf.Max(half, Mathf.Abs(p.x));
                            if (p.z > trunkLine.bay && p.z < trunkLine.bay + 0.25f) { flat = Mathf.Min(flat, p.y); roof = Mathf.Max(roof, p.y); }
                        }
                    half += 0.015f;
                    if (flat < 9f)
                    {
                        foreach (int w in lids)
                            for (int q = 0; q <= cols; q++)
                                if (WP[w].y < (Mathf.Abs(WP[w].x) > trunkLine.Low(new Vector3(0f, trunkLine.step, WP[w].z)) - 0.02f ? trunkLine.step : trunkLine.edge) + 0.05f && Mathf.Abs(WP[w].x - Mathf.Lerp(-half, half, q / (float)cols)) < 0.09f && WP[w].z > trunkLine.bay) behind[q] = Mathf.Min(behind[q], WP[w].z);
                        for (int q = 0; q <= cols; q++) if (behind[q] > 9f) behind[q] = behind[cols - q] < 9f ? behind[cols - q] : float.MaxValue;
                        if (trunkLine.end != null) for (int q = 0; q <= cols; q++) behind[q] = trunkLine.End(Mathf.Lerp(-half, half, q / (float)cols));
                        flat = trunkLine.hatch ? trunkLine.edge : Mathf.Max(flat - 0.07f, low2 + 0.02f);
                        // (under a hatch it is the shelf over the luggage, as far as the seats)
                        float z0 = trunkLine.hatch ? trunkLine.hinge + 0.10f : trunkLine.bay - 0.02f, lowHalf = Mathf.Min(half, trunkLine.Low(new Vector3(0f, trunkLine.edge, trunkLine.bay + 0.4f)) + 0.06f);
                        // (rows 0..1 the wall in front, 1..5 the floor, 5..7 the wall behind; that one no wider than the lid is down there;
                        // 8, 9 a lining under the lid from its hinge on, it goes up with it)
                        const int rows = 9;
                        var grid = new int[(cols + 1) * (rows + 1)];
                        for (int r = 0; r <= rows; r++)
                            for (int q = 0; q <= cols; q++)
                            {
                                float x = Mathf.Lerp(-half, half, q / (float)cols), zb = Mathf.Max(z0 + 0.02f, (behind[q] < 9f ? behind[q] : trunkLine.bay + 0.25f) - (trunkLine.hatch ? 0.10f : 0.07f));
                                if (r > 5 && r < 8 && trunkLine.end == null) x = Mathf.Clamp(x, -lowHalf, lowHalf);
                                var p = new Vector3(x, r == 0 ? (trunkLine.hatch ? flat : roof - 0.02f) : r <= 5 ? flat : Mathf.Lerp(flat, low2, (r - 5) / 2f), r <= 1 ? z0 : r <= 5 ? Mathf.Lerp(z0, zb, (r - 1) / 4f) : zb);
                                if (trunkLine.hatch && r < 8) p.x *= Mathf.Min(1f, (trunkLine.Low(p) + 0.004f) / half);      // (wider than the gate its corner came through the quarter panel over the lamp)
                                if (r >= 8) p = new Vector3(Mathf.Clamp(x, 0.02f - half, half - 0.02f), roof, trunkLine.bay + (r == 8 ? 0.005f : 0.20f));
                                int near = 0; float best = float.MaxValue;
                                foreach (int w in lids) { float m2 = (WP[w] - p).sqrMagnitude; if (m2 < best) { best = m2; near = w; } }
                                if (r >= 8) p.y = WP[near].y - 0.022f;
                                if (r == 0 && trunkLine.hatch)      // (the seats' backs: past the shelf one looked through the floor, 12-29. Seen from behind only)
                                {
                                    best = float.MaxValue; p.z = trunkLine.hinge + 0.006f; p.x = Mathf.Lerp(-1f, 1f, q / (float)cols) * (trunkLine.Low(p) - 0.004f);      // (it leans: its top ends at the hinge)
                                    foreach (int w in lids) { float dx = WP[w].x - p.x, dz = WP[w].z - p.z, m2 = dx * dx + dz * dz; if (m2 < best) { best = m2; near = w; } }
                                    p.y = Mathf.Max(flat, WP[near].y - 0.007f);
                                }
                                // (the deck falls away to its sides: the wall's upper corners came through it beside the rear window)
                                if (r == 0 && !trunkLine.hatch) p.y = trunkLine.end != null ? WP[near].y - 0.006f : Mathf.Max(flat, Mathf.Min(p.y, WP[near].y - 0.022f));
                                grid[r * (cols + 1) + q] = WP.Count; WP.Add(p); WC.Add(WC[near]);
                                while (par.Count < WP.Count - 1) par.Add(-1);
                                par.Add(r >= 8 ? near : -2 - near);
                            }
                        for (int r = 0; r < (trunkLine.hatch ? 5 : rows); r++)      // (a hatch ends over its lamps: no wall below it)
                            for (int q = 0; q < cols; q++)
                            {
                                int from = r == 7 ? 0 : r;      // (7: from the wall in front up to the lining)
                                int g0 = grid[from * (cols + 1) + q], g1 = grid[from * (cols + 1) + q + 1], g2 = grid[(r + 1) * (cols + 1) + q + 1], g3 = grid[(r + 1) * (cols + 1) + q];
                                if ((WP[g0] - WP[g1]).sqrMagnitude < 1e-6f && (WP[g2] - WP[g3]).sqrMagnitude < 1e-6f) continue;
                                if (r == 8 && trunkLine.end != null) Quad(any, g0, any, g1, g2, g3, Vector3.up, 88, 88);      // (between the lid and its lining one saw the road, 12-28)
                                if (r == 7 && trunkLine.end != null) Quad(any, g0, any, g1, g2, g3, new Vector3(0f, 1f, -1f), 91, 91);      // (the lid slides over it: either side)
                                Quad(any, g0, any, g1, g2, g3, r == 8 ? Vector3.down : r == 7 ? new Vector3(0f, -1f, 1f) : r >= 1 && r < 5 ? Vector3.up : Vector3.forward, r >= 1 && r < 5 ? Carpet(r) : Trunk(r), r >= 1 && r < 5 ? Carpet(r + 1) : Trunk(r));      // (7 lies almost level until the lid goes up)
                            }
                        // (a lid cut all round on the deck: the box has sides of its own from the wall in front to the one behind)
                        if (trunkLine.end != null)
                            for (int q = 0; q <= cols; q += cols)
                            {
                                int was = -1;
                                for (int r = 1; r <= 5; r++)
                                {
                                    Vector3 p = WP[grid[r * (cols + 1) + q]]; int near = 0; float best = float.MaxValue;
                                    foreach (int w in lids) { float m2 = (WP[w] - p).sqrMagnitude; if (m2 < best) { best = m2; near = w; } }
                                    p.x = Mathf.Sign(p.x) * (half - 0.018f); p.y = WP[near].y - 0.006f;
                                    int hi1 = WP.Count; WP.Add(p); WC.Add(WC[near]); while (par.Count < WP.Count - 1) par.Add(-1); par.Add(-2 - near);
                                    if (was >= 0) Quad(any, was, any, hi1, grid[r * (cols + 1) + q], grid[(r - 1) * (cols + 1) + q], new Vector3(Mathf.Sign(p.x), 0f, 0f), Carpet(r - 1), Carpet(r), true);
                                    if (was >= 0) Quad(any, was, any, hi1, grid[r * (cols + 1) + q], grid[(r - 1) * (cols + 1) + q], new Vector3(-Mathf.Sign(p.x), 0f, 0f), Carpet(r - 1), Carpet(r), true);
                                    was = hi1;
                                }
                            }
                        // (over the lamps the floor ended a hand before the body's rim, and under the lifted lid one saw the road through the
                        // slit, 12-26: a strip from there up to the rim; where the lid runs down between the lamps the wall behind is there)
                        var sill = new int[cols + 1];
                        for (int q = 0; q <= cols; q++)
                        {
                            float x = Mathf.Lerp(-half, half, q / (float)cols), rim = behind[q];
                            // (at the car's corner the rim runs forward: the strip's ends stay well inside, or they stood out as black tips)
                            bool tip = q == 0 || q == cols; if (tip) rim = Mathf.Min(rim, behind[q == 0 ? 1 : cols - 1]);
                            var p = new Vector3(Mathf.Clamp(x, 0.06f - half, half - 0.06f), (trunkLine.hatch ? trunkLine.edge + 0.012f : trunkLine.step) - 0.015f, (rim < 9f ? rim : trunkLine.bay + 0.25f) - (tip ? 0.05f : 0.012f));
                            if (trunkLine.hatch) p.x = Mathf.Clamp(p.x, 0.006f - trunkLine.Low(p), trunkLine.Low(p) - 0.006f);
                            int near = 0; float best = float.MaxValue;
                            foreach (int w in lids) { float m2 = (WP[w] - p).sqrMagnitude; if (m2 < best) { best = m2; near = w; } }
                            if (trunkLine.end != null) p.y = WP[near].y - 0.015f;
                            sill[q] = WP.Count; WP.Add(p); WC.Add(WC[near]);
                            while (par.Count < WP.Count - 1) par.Add(-1);
                            par.Add(-2 - near);
                        }
                        for (int q = 0; q < cols; q++)
                            if (trunkLine.hatch || trunkLine.end != null || Mathf.Max(Mathf.Abs(WP[sill[q]].x), Mathf.Abs(WP[sill[q + 1]].x)) > lowHalf)
                                Quad(any, grid[5 * (cols + 1) + q], any, grid[5 * (cols + 1) + q + 1], sill[q + 1], sill[q], Vector3.up, 97, 97);
                        // (a tailgate: the shelf's edge follows eleven places of the rim, the ledge all of them, and after a hard hit a strip of sky
                        // stood between the two, 12-29: a wall down from the shelf, a hand inside the rim, seen from behind only)
                        if (trunkLine.hatch)
                        {
                            var drop = new int[cols + 1];
                            for (int q = 0; q <= cols; q++) { int g = grid[5 * (cols + 1) + q]; drop[q] = WP.Count; WP.Add(WP[g] + Vector3.down * 0.14f); WC.Add(WC[g]); while (par.Count < WP.Count - 1) par.Add(-1); par.Add(par[g]); }
                            for (int q = 0; q < cols; q++) Quad(any, grid[5 * (cols + 1) + q], any, grid[5 * (cols + 1) + q + 1], drop[q + 1], drop[q], Vector3.forward, 97, 97);
                        }
                    }
                    // (a fold has two sides: no vertex in two triangles)
                    for (int i = 0; i + 2 < skin; i += 3)
                        if (tags[si][i / 3] == 2)
                            for (int e = 0; e < 3; e++)
                            {
                                int v = l[i + e];
                                P.Add(P[v]); N.Add(N[v]); T.Add(T[v]); U.Add(U[v]); W.Add(W[v]); dk.Add(0); own3.Add((si << 26) | i);
                                l[i + e] = P.Count - 1;
                            }
                }
            // THE TAIL'S SKIN, a piece of its own: its edge is turned in, the last hand of it has a back, and under it the body goes on as a
            // dark flange, so that a gap shows what is behind it and not the road
            if (coverCut)
                for (int si = 0; si < subs.Length; si++)
                {
                    var l = subs[si]; int skin = tags[si].Count * 3;
                    int Add(Vector3 p, Vector3 face, int from, int place, byte d) { P.Add(p); N.Add(face); T.Add(T[from]); U.Add(U[from]); W.Add(place); dk.Add(d); own3.Add(-1); return P.Count - 1; }
                    var once = new Dictionary<long, int>();
                    for (int i = 0; i + 2 < skin; i += 3)
                        if (tags[si][i / 3] == 3)
                            for (int e = 0; e < 3; e++) { int w = W[l[i + e]]; trunk[w] = 3; long k = Key(w, W[l[i + (e + 1) % 3]]); once[k] = once.ContainsKey(k) ? -1 : 1; }
                    if (once.Count == 0) continue;
                    // (into the car from there: from its side, on top down)
                    Vector3 Into(Vector3 p) { float b = Mathf.Clamp01((p.y - 0.80f) / 0.10f); return new Vector3(-Mathf.Sign(p.x) * (1f - 0.7f * b), -b, 0f).normalized; }
                    var lip = new Dictionary<int, int>(); var under = new Dictionary<int, int>(); var deep = new Dictionary<int, int>();
                    int To(Dictionary<int, int> to, int w, Vector3 by, int rides)
                    {
                        if (to.TryGetValue(w, out int q)) return q;
                        q = WP.Count; to[w] = q; WP.Add(WP[w] + by); WC.Add(WC[w]);
                        while (par.Count < q) par.Add(-1);
                        par.Add(rides);
                        return q;
                    }
                    void Quad(int p0, int w0, int p1, int w1, int w2, int w3, Vector3 nn, byte d, byte dl)
                    {
                        bool turn = Vector3.Dot(Vector3.Cross(WP[w1] - WP[w0], WP[w2] - WP[w0]), nn) < 0f;
                        int q0 = Add(WP[w0], nn, p0, w0, d), q1 = Add(WP[w1], nn, p1, w1, d), q2 = Add(WP[w2], nn, p1, w2, dl), q3 = Add(WP[w3], nn, p0, w3, dl);
                        if (turn) { l.Add(q0); l.Add(q2); l.Add(q1); l.Add(q0); l.Add(q3); l.Add(q2); }
                        else { l.Add(q0); l.Add(q1); l.Add(q2); l.Add(q0); l.Add(q2); l.Add(q3); }
                    }
                    for (int i = 0; i + 2 < skin; i += 3)
                    {
                        if (tags[si][i / 3] != 3) continue;
                        int a = l[i], b = l[i + 1], c = l[i + 2];
                        Vector3 m = (WP[W[a]] + WP[W[b]] + WP[W[c]]) / 3f;
                        // (and the corner's own end, by the wheel: folded over it stood open like a crack beside the lamp, 12-29. That back is paint)
                        byte back = trunkLine.Seam(m) < 0.30f && Mathf.Abs(m.x) > 0.45f ? (byte)1 : Mathf.Abs(m.x) > 0.75f ? Back : (byte)0;
                        if (back != 0) { l.Add(Add(P[c], -N[c], c, W[c], back)); l.Add(Add(P[b], -N[b], b, W[b], back)); l.Add(Add(P[a], -N[a], a, W[a], back)); }
                        for (int e = 0; e < 3; e++)
                        {
                            int va = l[i + e], vb = l[i + (e + 1) % 3], wa = W[va], wb = W[vb];
                            if (once[Key(wa, wb)] == -1 || !twin.TryGetValue(wa, out int ta2) || !twin.TryGetValue(wb, out int tb2)) continue;
                            Vector3 ia = Into(WP[wa]), ib = Into(WP[wb]);
                            Quad(va, wa, vb, wb, To(lip, wb, ib * 0.022f, wb), To(lip, wa, ia * 0.022f, wa), Vector3.back, 0, 0);
                            Quad(va, wa, vb, wb, lip[wb], lip[wa], Vector3.forward, Back, Back);      // (torn off its line it is seen from behind as well)
                            Quad(va, ta2, vb, tb2, To(under, wb, ib * 0.09f + Vector3.forward * 0.11f, -1), To(under, wa, ia * 0.09f + Vector3.forward * 0.11f, -1), -(ia + ib), 26, 14);
                            Quad(va, ta2, vb, tb2, under[wb], under[wa], ia + ib, 14, 9);      // (seen from the other side of the car, past the lid)
                            // (and on from there into the car: a skin that hangs a hand away from its clips showed the road past the flange)
                            int da = To(deep, wa, ia * 0.30f + Vector3.forward * 0.09f, -1), db = To(deep, wb, ib * 0.30f + Vector3.forward * 0.09f, -1);
                            Quad(va, under[wa], vb, under[wb], db, da, Vector3.forward, 12, 9);
                            Quad(va, under[wa], vb, under[wb], db, da, Vector3.back, 12, 9);
                        }
                    }
                }
            // THE NOSE'S SKIN likewise: an edge turned in, a dark back near the gap, and the wing's own dark flange behind it
            if (noseCut)
                for (int si = 0; si < subs.Length; si++)
                {
                    var l = subs[si]; int skin = tags[si].Count * 3; float fore = hoodLine.nose;
                    int Add(Vector3 p, Vector3 face, int from, int place, byte d) { P.Add(p); N.Add(face); T.Add(T[from]); U.Add(U[from]); W.Add(place); dk.Add(d); own3.Add(-1); return P.Count - 1; }
                    var once = new Dictionary<long, int>();
                    for (int i = 0; i + 2 < skin; i += 3)
                        if (tags[si][i / 3] == 4)
                            for (int e = 0; e < 3; e++) { int w = W[l[i + e]]; trunk[w] = 5; long k = Key(w, W[l[i + (e + 1) % 3]]); once[k] = once.ContainsKey(k) ? -1 : 1; }
                    if (once.Count == 0) continue;
                    // (into the car: from its side, under a lamp's lid straight down)
                    Vector3 Into(Vector3 p) { float b = Mathf.Clamp01((0.83f - Mathf.Abs(p.x)) / 0.05f); return new Vector3(-Mathf.Sign(p.x) * (1f - b), -0.35f - 0.65f * b, 0f).normalized; }
                    // (there no deeper than two fingers: the skin before it is pushed in, and the flange came through it in dark tags)
                    float Lid(Vector3 p) => Mathf.Clamp01((0.83f - Mathf.Abs(p.x)) / 0.05f);
                    Vector3 Aft(Vector3 p) => Vector3.back * (fore * Mathf.Lerp(0.10f, 0.022f, Lid(p)));
                    var lip = new Dictionary<int, int>(); var under = new Dictionary<int, int>(); var deep = new Dictionary<int, int>();
                    int To(Dictionary<int, int> to, int w, Vector3 by, int rides)
                    {
                        if (to.TryGetValue(w, out int q)) return q;
                        q = WP.Count; to[w] = q; WP.Add(WP[w] + by); WC.Add(WC[w]);
                        while (par.Count < q) par.Add(-1);
                        par.Add(rides);
                        return q;
                    }
                    void Quad(int p0, int w0, int p1, int w1, int w2, int w3, Vector3 nn, byte d, byte dl)
                    {
                        bool turn = Vector3.Dot(Vector3.Cross(WP[w1] - WP[w0], WP[w2] - WP[w0]), nn) < 0f;
                        int q0 = Add(WP[w0], nn, p0, w0, d), q1 = Add(WP[w1], nn, p1, w1, d), q2 = Add(WP[w2], nn, p1, w2, dl), q3 = Add(WP[w3], nn, p0, w3, dl);
                        if (turn) { l.Add(q0); l.Add(q2); l.Add(q1); l.Add(q0); l.Add(q3); l.Add(q2); }
                        else { l.Add(q0); l.Add(q1); l.Add(q2); l.Add(q0); l.Add(q2); l.Add(q3); }
                    }
                    bool At(int w) => Mathf.Abs(WP[w].x) > hoodLine.seam[0].x - 0.005f && Mathf.Abs(hoodLine.Seam(WP[w])) < 0.008f;
                    for (int i = 0; i + 2 < skin; i += 3)
                    {
                        if (tags[si][i / 3] != 4) continue;
                        int a = l[i], b = l[i + 1], c = l[i + 2];
                        Vector3 m = (WP[W[a]] + WP[W[b]] + WP[W[c]]) / 3f;
                        // (over half a metre up it has one already: round the lamps)
                        if (Mathf.Abs(m.x) > 0.40f && hoodLine.Seam(m) < 0.30f && !(liner && WP[W[a]].y > 0.50f && WP[W[b]].y > 0.50f && WP[W[c]].y > 0.50f)) { l.Add(Add(P[c], -N[c], c, W[c], 1)); l.Add(Add(P[b], -N[b], b, W[b], 1)); l.Add(Add(P[a], -N[a], a, W[a], 1)); }
                        Vector3 fn = Face(l, i);
                        if (fn.z * fore < -0.3f * fn.magnitude) continue;      // (the wall of the wheel's well, not the skin)
                        for (int e = 0; e < 3; e++)
                        {
                            int va = l[i + e], vb = l[i + (e + 1) % 3], wa = W[va], wb = W[vb];
                            if (once[Key(wa, wb)] == -1 || !At(wa) || !At(wb) || !twin.TryGetValue(wa, out int ta2) || !twin.TryGetValue(wb, out int tb2)) continue;
                            Vector3 ia = Into(WP[wa]), ib = Into(WP[wb]), way = Vector3.forward * fore;
                            Quad(va, wa, vb, wb, To(lip, wb, ib * 0.020f, wb), To(lip, wa, ia * 0.020f, wa), -way, 0, 0);
                            Quad(va, wa, vb, wb, lip[wb], lip[wa], way, Back, Back);
                            Quad(va, ta2, vb, tb2, To(under, wb, ib * Mathf.Lerp(0.09f, 0.04f, Lid(WP[wb])) + Aft(WP[wb]), -1), To(under, wa, ia * Mathf.Lerp(0.09f, 0.04f, Lid(WP[wa])) + Aft(WP[wa]), -1), -(ia + ib) + way, 26, 14);
                            Quad(va, ta2, vb, tb2, under[wb], under[wa], ia + ib - way, 14, 9);
                            int da = To(deep, wa, ia * Mathf.Lerp(0.26f, 0.12f, Lid(WP[wa])) + 2f * Aft(WP[wa]), -1), db = To(deep, wb, ib * Mathf.Lerp(0.26f, 0.12f, Lid(WP[wb])) + 2f * Aft(WP[wb]), -1);
                            Quad(va, under[wa], vb, under[wb], db, da, way, 12, 9);
                            Quad(va, under[wa], vb, under[wb], db, da, -way, 12, 9);
                        }
                    }
                }
            // THE APRON of a hood that is a part of its own: a dark sheet hanging from its rear edge, seen from the seat only. Bent, that
            // edge stands higher than the dash, and under it one saw the road through the open bay (Sileighty, 12-25).
            if (role == 1 && subs.Length > 0)
            {
                const int C = 12; float x0 = 1e9f, x1 = -1e9f; int si = 0;
                for (int i = 1; i < subs.Length; i++) if (subs[i].Count > subs[si].Count) si = i;
                var vert = new Dictionary<int, int>();
                foreach (int v in subs[si]) { int w = W[v]; if (w >= par.Count || par[w] == -1) { vert[w] = v; x0 = Mathf.Min(x0, WP[w].x); x1 = Mathf.Max(x1, WP[w].x); } }
                var rim = new int[C + 1]; var low = new int[C + 1]; bool all = vert.Count > 0;
                for (int c = 0; c <= C && all; c++)
                {
                    float x = Mathf.Lerp(x0, x1, (float)c / C), wide = 0.75f * (x1 - x0) / C, best = -1e9f; rim[c] = -1;
                    foreach (var e in vert) { Vector3 p = WP[e.Key]; if (Mathf.Abs(p.x - x) > wide) continue; float how = p.z + 0.2f * p.y - 0.3f * Mathf.Abs(p.x - x); if (how > best) { best = how; rim[c] = e.Key; } }
                    if (rim[c] < 0) all = false;
                }
                if (all)
                {
                    for (int c = 0; c <= C; c++)
                    {
                        low[c] = WP.Count; WP.Add(WP[rim[c]] + new Vector3(0f, -0.30f, -0.03f)); WC.Add(WC[rim[c]]);
                        while (par.Count < low[c]) par.Add(-1);
                        par.Add(rim[c]);
                    }
                    int Hang(int w, int from) { P.Add(WP[w]); N.Add(Vector3.forward); T.Add(T[from]); U.Add(U[from]); W.Add(w); dk.Add(1); own3.Add(-1); return P.Count - 1; }
                    var l = subs[si];
                    for (int c = 0; c < C; c++)
                    {
                        if (rim[c] == rim[c + 1]) continue;
                        int va = vert[rim[c]], vb = vert[rim[c + 1]], a = Hang(rim[c], va), b = Hang(rim[c + 1], vb), d = Hang(low[c + 1], vb), e = Hang(low[c], va);
                        bool turn = Vector3.Cross(WP[rim[c + 1]] - WP[rim[c]], WP[low[c + 1]] - WP[rim[c]]).z < 0f;
                        if (turn) { l.Add(a); l.Add(d); l.Add(b); l.Add(a); l.Add(e); l.Add(d); } else { l.Add(a); l.Add(b); l.Add(d); l.Add(a); l.Add(d); l.Add(e); }
                    }
                }
            }
            while (par.Count < WP.Count) par.Add(-1);
            Array.Resize(ref trunk, WP.Count);
            if (part.Length < WP.Count)
            {
                int was = part.Length;
                Array.Resize(ref part, WP.Count);
                for (int i = was; i < part.Length; i++) part[i] = (byte)(par[i] >= 0 && !rim2.Contains(i) ? 1 : 2);
            }
            parentOf = par.ToArray(); dark = dk.ToArray();
            pos = P.ToArray(); nrm = N.ToArray(); tan = T.ToArray(); uv = U.ToArray(); weld = W.ToArray();
            wpos = WP.ToArray(); wcomp = WC.ToArray();
            subStart = new int[subs.Length]; subCount = new int[subs.Length];
            int total = 0;
            for (int i = 0; i < subs.Length; i++) { subStart[i] = total; subCount[i] = subs[i].Count; total += subs[i].Count; }
            tris = new int[total];
            for (int i = 0; i < subs.Length; i++) subs[i].CopyTo(tris, subStart[i]);
            ownTri = own3.ToArray();
            for (int i = 0; i < ownTri.Length; i++) if (ownTri[i] >= 0) ownTri[i] = subStart[ownTri[i] >> 26] + (ownTri[i] & 0x3ffffff);
            if (pos.Length <= 65535) { tris16 = new ushort[total]; for (int i = 0; i < total; i++) tris16[i] = (ushort)tris[i]; }
            // ---- the shading groups: one place, one authored normal
            smooth = new int[pos.Length];
            var first = new int[wpos.Length]; for (int i = 0; i < first.Length; i++) first[i] = -1;
            var next = new List<int>(); var gn = new List<Vector3>();
            for (int i = 0; i < pos.Length; i++)
            {
                int g = first[weld[i]];
                while (g >= 0 && Vector3.Dot(gn[g], nrm[i]) < 0.9985f) g = next[g];
                if (g < 0) { g = gn.Count; gn.Add(nrm[i]); next.Add(first[weld[i]]); first[weld[i]] = g; }
                smooth[i] = g;
            }
            n0 = new Vector3[gn.Count]; even = new float[gn.Count];
            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                Vector3 f = Vector3.Cross(pos[tris[i + 1]] - pos[tris[i]], pos[tris[i + 2]] - pos[tris[i]]);
                n0[smooth[tris[i]]] += f; n0[smooth[tris[i + 1]]] += f; n0[smooth[tris[i + 2]]] += f;
                float l = f.magnitude;
                even[smooth[tris[i]]] += l; even[smooth[tris[i + 1]]] += l; even[smooth[tris[i + 2]]] += l;
            }
            for (int i = 0; i < n0.Length; i++) { even[i] = even[i] > 1e-12f ? n0[i].magnitude / even[i] : 1f; n0[i] = n0[i].normalized; }
            // ---- outward, per place
            wnrm = new Vector3[wpos.Length];
            for (int i = 0; i < pos.Length; i++) if (dark[i] != 1 && dark[i] != Back) wnrm[weld[i]] += nrm[i];
            // (both sides of the trunk's cut look the same way: a blow from the side bends them alike)
            if (trunkCut || noseCut) foreach (var q in twin) if ((trunk[q.Key] == 1 || trunk[q.Key] == 3 || trunk[q.Key] == 5) && part[q.Key] != 1 && part[q.Key] != 3) wnrm[q.Key] = wnrm[q.Value] = wnrm[q.Key] + wnrm[q.Value];
            for (int i = 0; i < wnrm.Length; i++) wnrm[i] = stiff[wcomp[i]] || beam[wcomp[i]] ? Vector3.zero : wnrm[i].normalized;
            // ---- THE WINDOWS BREAK, THEY DO NOT FOLD LIKE CLOTH: the band from the belt line to the roof's edge (parts of the
            // car's height over the ground: 0.66 and 0.92 on both measured shells; a pillar in it stays straight too)
            calm = new float[wpos.Length];
            float top = Mathf.Max(0.8f, bounds.max.y);
            for (int i = 0; i < wpos.Length; i++)
            {
                float h = wpos[i].y / top;
                calm[i] = lamp[wcomp[i]] ? 1f : Mathf.Clamp01((h - 0.645f) / 0.03f) * Mathf.Clamp01((0.945f - h) / 0.03f);
            }
            Edges();
            // ---- how far forward the bonnet reaches at each place's own distance from the middle
            tipZ = new float[wpos.Length];
            {
                var far = new float[72]; for (int b = 0; b < far.Length; b++) far[b] = float.NaN;
                int Bin(int i) => Mathf.Clamp((int)((wpos[i].x + 1.08f) / 0.03f), 0, far.Length - 1);
                bool Lid(int i) => parentOf[i] < 0 && (part[i] == 1 || part[i] == 3) && wpos[i].z < 0f;
                for (int i = 0; i < tipZ.Length; i++) if (Lid(i)) { int b = Bin(i); if (!(far[b] <= wpos[i].z)) far[b] = wpos[i].z; }
                // (a corner every 7 cm: a strip of 3 cm may have none on the front edge)
                var raw = (float[])far.Clone();
                for (int b = 0; b < far.Length; b++)
                    for (int q = Mathf.Max(0, b - 2); q <= Mathf.Min(far.Length - 1, b + 2); q++) if (!(far[b] <= raw[q])) far[b] = float.IsNaN(raw[q]) ? far[b] : raw[q];
                // (only outside a real notch, a pop-up lamp's: most front edges run back to the wing in a curve, and there the sheet is whole)
                var notch = new bool[far.Length];
                // (and it goes on behind the lamp: a hood's outermost strip is its own side edge, no notch)
                bool Goes(int b, int side) { int to = b + 3 * side; return to >= 0 && to < far.Length && !float.IsNaN(far[to]) && far[to] - far[b] < 0.10f; }
                for (int side = -1; side <= 1; side += 2)
                {
                    bool past = false; float last = float.NaN;
                    for (int b = far.Length / 2; b >= 0 && b < far.Length; b += side)
                    {
                        if (float.IsNaN(far[b])) continue;
                        if (far[b] - last > 0.12f && !past && Goes(b, side)) { past = true; notch[b - side] = notch[b - 2 * side] = true; }      // (seen two strips late)
                        last = far[b]; notch[b] |= past;
                    }
                }
                float sum = 0f; int cuts = 0;
                for (int i = 0; i < tipZ.Length; i++) { tipZ[i] = Lid(i) && notch[Bin(i)] ? raw[Bin(i)] : float.NaN; if (!float.IsNaN(tipZ[i])) { sum += tipZ[i]; cuts++; } }
                // (one sheet: what the corner behind the lamp does, the tongue between the lamps does with it. Each by itself, they
                // stood open in a V at the lamp, 12-25)
                notchZ = cuts > 0 ? sum / cuts : float.NaN;
                if (cuts > 0) for (int i = 0; i < tipZ.Length; i++) tipZ[i] = Lid(i) ? notchZ : float.NaN;
            }
            onTrunk = new bool[lo.Count]; onCover = new bool[lo.Count]; onNose = new bool[lo.Count];
            // (the plate, a marker, a badge on it; and the tips of the exhaust, that the dropped skin presses down: they stood through it)
            if (coverCut)
                for (int c = 0; c < onCover.Length; c++) { Vector3 m = (lo[c] + hi[c]) * 0.5f; onCover[c] = c != most && trunkLine.Behind(m) && lo[c].z > trunkLine.bay + 0.25f && !trunkLine.Over(m); }
            if (trunkCut)
            {
                // a wing, its feet, the brake light, a wiper on a hatch: whatever stands on the lid goes up with it
                for (int c = 0; c < onTrunk.Length; c++)
                {
                    Vector3 m = (lo[c] + hi[c]) * 0.5f;
                    if (c == most || !trunkLine.Over(m)) continue;
                    float d = float.MaxValue, y = 0f;
                    for (int i = 0; i < trunk.Length; i++) if (trunk[i] == 1) { float q = (wpos[i].x - m.x) * (wpos[i].x - m.x) + (wpos[i].z - m.z) * (wpos[i].z - m.z); if (q < d) { d = q; y = wpos[i].y; } }
                    onTrunk[c] = lo[c].y > y - 0.05f || trunkLine.Wing(m);      // (the end plates hang from the blade)
                }
                for (int i = 0; i < trunk.Length; i++) if (trunk[i] == 0 && parentOf[i] == -1 && onTrunk[wcomp[i]]) trunk[i] = 2;
            }
            // (a chrome bar of its own across the tail: seen from its shape, the old Mustang, the Camaro and the Golf have one as well)
            for (int c = 0; c < lo.Count; c++)
                if (c != most && !stiff[c] && !lens[c] && hi[c].x - lo[c].x > 1.2f && hi[c].y - lo[c].y < 0.20f && hi[c].z - lo[c].z < 0.36f && hi[c].z > bounds.max.z - 0.15f && (lo[c].y + hi[c].y) * 0.5f < bounds.min.y + 0.50f * bounds.size.y) tailBar = true;
            laid = new bool[stiff.Length];
            for (int c = 0; c < laid.Length; c++) if (lens[c] && stiff[c] && lo[c].z < bounds.min.z + 0.45f && Laid(c)) { laid[c] = true; lens[c] = false; }
            bool Laid(int c)
            {
                for (int q = 0; q < 5; q++)
                {
                    float x = (lo[c].x + hi[c].x) * 0.5f + (q == 1 || q == 2 ? -0.3f : q == 0 ? 0f : 0.3f) * (hi[c].x - lo[c].x), y = (lo[c].y + hi[c].y) * 0.5f + (q == 1 || q == 3 ? -0.3f : q == 0 ? 0f : 0.3f) * (hi[c].y - lo[c].y);
                    float glass = float.MaxValue, skin = float.MaxValue;
                    for (int i = 0; i + 2 < tris.Length; i += 3)
                    {
                        int a = weld[tris[i]], b = weld[tris[i + 1]], d = weld[tris[i + 2]], o = wcomp[a]; if (o != c && (stiff[o] || lens[o] || parentOf[a] != -1)) continue;
                        Vector3 A = wpos[a], u = wpos[b] - A, v = wpos[d] - A; float px = x - A.x, py = y - A.y, det = u.x * v.y - u.y * v.x; if (Mathf.Abs(det) < 1e-9f) continue;
                        float fu = (px * v.y - py * v.x) / det, fv = (u.x * py - u.y * px) / det; if (fu < 0f || fv < 0f || fu + fv > 1f) continue;
                        float z = A.z + u.z * fu + v.z * fv; if (o == c) glass = Mathf.Min(glass, z); else skin = Mathf.Min(skin, z);
                    }
                    if (glass > 1e6f || skin < glass - 0.005f || skin > glass + 0.04f) return false;
                }
                return true;
            }
            ride = new int[stiff.Length][]; rideFace = new float[stiff.Length][]; flank = new int[stiff.Length][]; flankAt = new Vector3[stiff.Length]; flankEnd = new int[stiff.Length][]; flankEndAt = new Vector3[stiff.Length];
            {
                var near = new List<KeyValuePair<float, int>>();
                for (int c = 0; c < ride.Length; c++)
                {
                    float up01 = ((lo[c].y + hi[c].y) * 0.5f - bounds.min.y) / bounds.size.y;
                    // (the nose as well: a fog lamp, a marker, a badge; not a headlamp, which has a place of its own to go to)
                    // (but a thin glass laid on a panel of its own, the AE86's indicators on the plate in its bumper, goes where that goes)
                    int plate = -1;
                    if (stiff[c] && hi[c].z - lo[c].z < 0.03f && lo[c].z < bounds.min.z + 0.20f)
                        for (int l = 0; l < ride.Length && plate < 0; l++)
                            if (l != c && l != most && !stiff[l] && !lens[l] && hi[l].x - lo[l].x > 0.6f && hi[l].z - lo[l].z < 0.12f && lo[l].x < lo[c].x + 0.01f && hi[l].x > hi[c].x - 0.01f && lo[l].y < lo[c].y + 0.01f && hi[l].y > hi[c].y - 0.01f
                                && lo[l].z < hi[c].z + 0.02f && hi[l].z > lo[c].z) plate = l;
                    bool rear = hi[c].z > bounds.max.z - 0.45f, fore = plate >= 0 || lo[c].z < bounds.min.z + 0.45f && !lens[c] && !corner[c] && (inner == null || !inner[c]);
                    if (Flank(c, up01)) continue;
                    if (!stiff[c] || onTrunk[c] || !rear && !fore || up01 < 0.14f || up01 > 0.75f) continue;
                    near.Clear();
                    for (int i = 0; i < wpos.Length; i++)
                    {
                        if (stiff[wcomp[i]] || plate >= 0 && wcomp[i] != plate || parentOf[i] != -1 || (rear ? wnrm[i].z : -wnrm[i].z) < 0.25f) continue;
                        Vector3 p = wpos[i];
                        float dx = Mathf.Max(0f, Mathf.Max(lo[c].x - p.x, p.x - hi[c].x)), dy = Mathf.Max(0f, Mathf.Max(lo[c].y - p.y, p.y - hi[c].y));
                        if (dx > 0.16f || dy > 0.16f || p.z < lo[c].z - 0.12f || p.z > hi[c].z + 0.12f) continue;
                        near.Add(new KeyValuePair<float, int>(dx * dx + dy * dy, i));
                    }
                    if (near.Count < 6) continue;
                    near.Sort((p, q) => p.Key != q.Key ? p.Key.CompareTo(q.Key) : p.Value.CompareTo(q.Value));
                    ride[c] = new int[Mathf.Min(near.Count, plate >= 0 ? 160 : 48)];
                    for (int i = 0; i < ride[c].Length; i++) ride[c][i] = near[i].Value;
                    rideFace[c] = Faces(c, ride[c], rear ? 1f : -1f);
                }
                // (a tail lamp that runs round the corner has its flat half a hand behind its middle: measured from the middle, the metal
                // behind that half was no metal, and it came out through the '87 RX-7's lamps, 12-26)
                float[] Faces(int c, int[] at, float o)
                {
                    var f = new float[at.Length]; for (int k = 0; k < f.Length; k++) f[k] = float.MinValue;
                    for (int i = 0; i + 2 < tris.Length; i += 3)
                    {
                        int a = weld[tris[i]]; if (wcomp[a] != c) continue;
                        Vector3 A = wpos[a], u = wpos[weld[tris[i + 1]]] - A, v = wpos[weld[tris[i + 2]]] - A; float det = u.x * v.y - u.y * v.x; if (Mathf.Abs(det) < 1e-9f) continue;
                        for (int k = 0; k < f.Length; k++)
                        {
                            float px = wpos[at[k]].x - A.x, py = wpos[at[k]].y - A.y, fu = (px * v.y - py * v.x) / det, fv = (u.x * py - u.y * px) / det;
                            if (fu >= -0.001f && fv >= -0.001f && fu + fv <= 1.002f) f[k] = Mathf.Max(f[k], o * (A.z + u.z * fu + v.z * fv));
                        }
                    }
                    for (int k = 0; k < f.Length; k++) f[k] = f[k] == float.MinValue ? (lo[c].z + hi[c].z) * 0.5f : o * f[k];
                    return f;
                }
                bool Flank(int c, float up01)
                {
                    Vector3 e = hi[c] - lo[c], m = (hi[c] + lo[c]) * 0.5f; float o = m.x < bounds.center.x ? -1f : 1f;
                    if (!stiff[c] || onTrunk[c] || lens[c] || corner[c] || inner != null && inner[c] || up01 < 0.14f || up01 > 0.75f) return false;
                    if (e.x > 0.6f * e.z || e.x > 0.10f || e.y > 0.12f || e.z > 0.25f || Mathf.Abs(m.x - bounds.center.x) < 0.7f * bounds.extents.x) return false;
                    if (lo[c].z > bounds.min.z + 0.75f && hi[c].z < bounds.max.z - 0.75f) return false;
                    float best = 0.05f * 0.05f, bestEnd = best; Vector3 end = m; end.z = m.z < bounds.center.z ? hi[c].z : lo[c].z;
                    for (int i = 0; i < tris.Length; i += 3)
                    {
                        int wa = weld[tris[i]], wb = weld[tris[i + 1]], wd = weld[tris[i + 2]];
                        if (stiff[wcomp[wa]] || parentOf[wa] != -1 || parentOf[wb] != -1 || parentOf[wd] != -1) continue;
                        Vector3 pa = wpos[wa], pb = wpos[wb], pd = wpos[wd];
                        if (Mathf.Min(pa.x * o, Mathf.Min(pb.x * o, pd.x * o)) > m.x * o + 0.05f || Mathf.Max(pa.x * o, Mathf.Max(pb.x * o, pd.x * o)) < m.x * o - 0.10f
                            || Mathf.Min(pa.z, Mathf.Min(pb.z, pd.z)) > hi[c].z || Mathf.Max(pa.z, Mathf.Max(pb.z, pd.z)) < lo[c].z
                            || Mathf.Min(pa.y, Mathf.Min(pb.y, pd.y)) > hi[c].y || Mathf.Max(pa.y, Mathf.Max(pb.y, pd.y)) < lo[c].y) continue;
                        if (Vector3.Cross(pb - pa, pd - pa).normalized.x * o < 0.3f) continue;
                        Vector3 w = OnTriangle(m, pa, pb, pd); float d = (pa * w.x + pb * w.y + pd * w.z - m).sqrMagnitude;
                        if (d < best) { best = d; flank[c] = new[] { wa, wb, wd }; flankAt[c] = w; }
                        w = OnTriangle(end, pa, pb, pd); d = (pa * w.x + pb * w.y + pd * w.z - end).sqrMagnitude;
                        if (d < bestEnd) { bestEnd = d; flankEnd[c] = new[] { wa, wb, wd }; flankEndAt[c] = w; }
                    }
                    if (flank[c] == null) return false;
                    return true;
                }
            }
            housing = new int[wpos.Length]; housed = new float[wpos.Length];
            sits = new int[stiff.Length];
            for (int c = 0; c < sits.Length; c++)
            {
                sits[c] = -1;
                if (!stiff[c] || lens[c] || onTrunk[c] || hi[c].z < bounds.max.z - 0.60f || (lo[c].y + hi[c].y) * 0.5f > bounds.min.y + 0.32f * bounds.size.y) continue;
                for (int l = 0; l < sits.Length; l++)
                    if (l != c && stiff[l] && !lens[l] && !onTrunk[l] && hi[l].z > hi[c].z + 0.01f && lo[l].z < hi[c].z + 0.01f && lo[l].x < hi[c].x && hi[l].x > lo[c].x && lo[l].y < hi[c].y && hi[l].y > lo[c].y
                        && hi[l].x - lo[l].x < 0.25f && (sits[c] < 0 || hi[l].z > hi[sits[c]].z)) sits[c] = l;
            }
            lampLo = lo.ToArray(); lampHi = hi.ToArray(); under = new bool[lens.Length];
            for (int c = 0; c < lens.Length; c++)
                for (int l = 0; l < lens.Length && lens[c] && !under[c]; l++)
                    under[c] = l != c && l != most && !stiff[l] && hi[l].x - lo[l].x < 0.60f && lo[l].x < lo[c].x && hi[l].x > hi[c].x && lo[l].z < lo[c].z && hi[l].z > hi[c].z && hi[l].y > hi[c].y;
            frame = new bool[lens.Length];
            for (int c = 0; c < lens.Length; c++)
                for (int l = 0; l < lens.Length && (lens[c] || laid[c]) && !frame[c]; l++)
                    frame[c] = l != c && (lens[l] || laid[l]) && lo[c].z < bounds.center.z && lo[l].z < lo[c].z + 0.004f && lo[l].z > lo[c].z - 0.03f && hi[l].z - lo[l].z < 0.01f
                               && lo[l].x > lo[c].x - 0.002f && hi[l].x < hi[c].x + 0.002f && lo[l].y > lo[c].y - 0.002f && hi[l].y < hi[c].y + 0.002f
                               && (hi[l].x - lo[l].x) * (hi[l].y - lo[l].y) < 0.9f * (hi[c].x - lo[c].x) * (hi[c].y - lo[c].y);
            pop = new bool[lens.Length];
            for (int l = 0; l < lens.Length; l++)
                for (int c = 0; under[l] && c < lens.Length; c++)
                    if (c != most && !stiff[c] && hi[c].x - lo[c].x < 0.45f && lo[c].x < anchor[l].x && hi[c].x > anchor[l].x && lo[c].z < anchor[l].z && hi[c].z > anchor[l].z) pop[c] = true;
            // (a plate, a fog lamp, a grille in the bumper's skin goes where that goes)
            if (noseCut)
                for (int c = 0; c < onNose.Length; c++)
                {
                    Vector3 m = (lo[c] + hi[c]) * 0.5f;
                    onNose[c] = c != most && !pop[c] && (inner == null || !inner[c]) && hoodLine.Skin(m, 1f) && hi[c].y < m.y + hoodLine.Seam(m) + 0.02f && Mathf.Min(lo[c].z * hoodLine.nose, hi[c].z * hoodLine.nose) > hoodLine.seamZ;
                }
            List<int> lidded = null;
            for (int c = 0; c < lens.Length; c++) if (pop[c]) (lidded ??= new List<int>()).Add(c);
            for (int c = 0; c < lens.Length; c++)
            {
                Vector3 e = hi[c] - lo[c];
                if (c == most || pop[c] || stiff[c] || lens[c] || e.x < 0.18f || e.x > 0.45f || e.y < 0.10f || e.y > 0.35f || e.z < 0.20f || e.z > 0.60f || lo[c].z > bounds.min.z + 0.60f
                    || hi[c].y < bounds.min.y + 0.38f * bounds.size.y || lo[c].x * hi[c].x <= 0f) continue;
                bool two = false;
                for (int l = 0; l < lens.Length && !two; l++)
                    two = l != c && l != most && Mathf.Abs(lo[l].x + hi[c].x) < 0.03f && Mathf.Abs(hi[l].x + lo[c].x) < 0.03f && Mathf.Abs(lo[l].z - lo[c].z) < 0.02f && Mathf.Abs(hi[l].y - hi[c].y) < 0.02f;
                if (two) { lampBox = true; (lidded ??= new List<int>()).Add(c); }
            }
            if (lidded != null) Lids(lidded, lo, hi, most);
            for (int c = 0; c < lens.Length; c++)
            {
                Vector3 e = hi[c] - lo[c];
                if (c == most || stiff[c] || lens[c] || e.z < 0.7f * bounds.size.z || e.x < 0.7f * bounds.size.x) continue;
                if (hull == null) hull = new bool[lens.Length];
                hull[c] = true;
            }
            for (int c = 0; c < lens.Length; c++)
            {
                Vector3 e = hi[c] - lo[c];
                if (c == most || stiff[c] || lens[c] || inner != null && inner[c] || e.x < 0.75f * bounds.size.x || e.y > 0.17f || e.y < 0.03f || lo[c].z > bounds.min.z + 0.12f || e.z > 0.8f || lo[c].y < 0.22f * bounds.max.y) continue;
                if (bar == null) bar = new bool[lens.Length];
                bar[c] = true;
            }
            if (role == 0) { WellOf(most); CoversOf(most); InsideOf(most); }
            cornerAt = new int[wpos.Length];
            for (int i = 0; i < cornerAt.Length; i++)
            {
                cornerAt[i] = -1;
                if (wcomp[i] != most || (part[i] & 1) != 0) continue;
                for (int c = 0; c < corner.Length; c++)
                    if (corner[c] && wpos[i].x > lampLo[c].x - 0.01f && wpos[i].x < lampHi[c].x + 0.01f && wpos[i].y > lampLo[c].y - 0.01f && wpos[i].y < lampHi[c].y + 0.003f &&
                        wpos[i].z > lampLo[c].z - 0.03f && wpos[i].z < lampHi[c].z + 0.03f) cornerAt[i] = c;
            }
            // (the rim it shares with the paint stays as it is, or the dark ran out into the wing in teeth)
            var paint = new bool[wpos.Length];
            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                int a = weld[tris[i]], b = weld[tris[i + 1]], d = weld[tris[i + 2]];
                if (cornerAt[a] < 0 || cornerAt[b] < 0 || cornerAt[d] < 0) paint[a] = paint[b] = paint[d] = true;
            }
            for (int i = 0; i < paint.Length; i++) if (paint[i]) cornerAt[i] = -1;
            for (int i = 0; i < housing.Length; i++)
            {
                housing[i] = -1;
                if (wcomp[i] == most && (part[i] & 1) == 0) housed[i] = Round(wpos[i], out housing[i]);
            }
            Grid();
            taut = CrashTaut.Of(this, sheet);
            Neck();
            FlangesOf();
            // ---- the lamp covers ride on the glass under them
            if (coverPos != null)
            {
                coverNear = new int[coverPos.Length];
                // (never on the hood: its front edge lies closest to a lamp's upper rim, and as the hood rose it drew the clear glass
                // up to twice its height, 12-25; nor on the trunk's lid or gate: one corner of a tail lamp's glass went up with the
                // gate and drew a pale shard 25 cm long after it, 12-30)
                Panes();
                for (int i = 0; i < coverPos.Length; i++)
                {
                    int best = -1; float d = float.MaxValue;
                    for (int k = 0; k < wpos.Length; k++)
                    {
                        if ((part[k] & 1) != 0 || trunk[k] == 1 || parentOf[k] >= 0) continue;
                        float q = (wpos[k] - coverPos[i]).sqrMagnitude;
                        if (q < d) { d = q; best = k; }
                    }
                    coverNear[i] = best >= 0 ? best : Near(coverPos[i]);
                }
            }
        }

        /// <summary>A pane of clear glass over a lamp is one piece: it is there or it is gone. By places its middle went with the lamp in
        /// shards and its ends stayed, and hung on it by triangles up to half a metre long (12-30).</summary>
        void Panes()
        {
            int n = coverPos.Length; var first = new Dictionary<Vector3Int, int>(); var up = new int[n]; paneOf = new int[n]; panes = 0;
            int Top(int i) { while (up[i] != i) i = up[i] = up[up[i]]; return i; }
            for (int i = 0; i < n; i++)
            {
                var k = Vector3Int.RoundToInt(coverPos[i] * 5000f);
                if (!first.TryGetValue(k, out up[i])) first[k] = up[i] = i;
            }
            for (int i = 0; coverTris != null && i + 2 < coverTris.Length; i += 3) { up[Top(coverTris[i + 1])] = Top(coverTris[i]); up[Top(coverTris[i + 2])] = Top(coverTris[i]); }
            var name = new Dictionary<int, int>();
            for (int i = 0; i < n; i++) { int t = Top(i); if (!name.TryGetValue(t, out paneOf[i])) name[t] = paneOf[i] = panes++; }
        }

        void Edges()
        {
            var seen = new Dictionary<long, int>(); var ea = new List<int>(); var eb = new List<int>(); var er = new List<bool>();
            float roof = 0.86f * Mathf.Max(0.8f, bounds.max.y), end = 0.36f * bounds.size.z;
            bool Of(int v)
            {
                int w = weld[v]; Vector3 p = wpos[w];
                return dark[v] == 0 && parentOf[w] < 0 && !stiff[wcomp[w]] && wnrm[w] != Vector3.zero && (p.y > roof || Mathf.Abs(p.z - bounds.center.z) > bounds.extents.z - end) && (part[w] == 2 || part[w] == 4 || wnrm[w].y > 0.15f);
            }
            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                if (!Of(tris[i]) || !Of(tris[i + 1]) || !Of(tris[i + 2])) continue;
                for (int e = 0; e < 3; e++)
                {
                    int a = weld[tris[i + e]], b = weld[tris[i + (e + 1) % 3]];
                    long k = Key(a, b);
                    if (seen.TryGetValue(k, out int at)) { er[at] = false; continue; }
                    seen[k] = ea.Count; ea.Add(a); eb.Add(b); er.Add(true);
                }
            }
            foldA = ea.ToArray(); foldB = eb.ToArray(); foldRim = er.ToArray(); rim = new bool[wpos.Length];
            for (int i = 0; i < foldA.Length; i++) if (foldRim[i]) rim[foldA[i]] = rim[foldB[i]] = true;
        }

        public Vector3[] lampLo, lampHi;
        /// <summary>
        /// How much a point goes in with the lamp it lies round, 0..1, fading out over the bezel (a housing that went in by places,
        /// some and some not, was torn to shreds).
        /// </summary>
        public float Round(Vector3 p, out int lamp)
        {
            lamp = -1; float best = 0f;
            for (int c = 0; c < lens.Length; c++)
            {
                if (!lens[c] || p.x * anchor[c].x <= 0f) continue;
                float nose = anchor[c].z < bounds.center.z ? -1f : 1f, front = nose < 0f ? lampLo[c].z : -lampHi[c].z;
                if (-nose * p.z > front + lampHi[c].z - lampLo[c].z + 0.12f) continue;
                float ox = Mathf.Max(0f, Mathf.Abs(p.x - anchor[c].x) - (lampHi[c].x - lampLo[c].x) * 0.5f), oy = Mathf.Max(0f, Mathf.Abs(p.y - anchor[c].y) - (lampHi[c].y - lampLo[c].y) * 0.5f);
                if (p.y > anchor[c].y) oy *= 2f;
                float o = Mathf.Clamp01((Mathf.Sqrt(ox * ox + oy * oy) - 0.015f) / 0.085f), w = 1f - o * o * (3f - 2f * o);
                if (w > best) { best = w; lamp = c; }
            }
            return best;
        }

        void Grid()
        {
            gridAt = bounds.min - Vector3.one * GridM;
            Vector3 e = bounds.size / GridM;
            gridN = new Vector3Int(Mathf.CeilToInt(e.x) + 3, Mathf.CeilToInt(e.y) + 3, Mathf.CeilToInt(e.z) + 3);
            var g = new Vector3[gridN.x * gridN.y * gridN.z]; gridArea = new float[g.Length];
            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                if (dark[tris[i]] != 0) continue;
                Vector3 a = pos[tris[i]], b = pos[tris[i + 1]], c = pos[tris[i + 2]], f = Vector3.Cross(b - a, c - a);
                int k = Cell((a + b + c) / 3f, out _);
                if (k < 0) continue;
                g[k] += f; gridArea[k] += f.magnitude;
            }
            grid = g;
        }

        int Cell(Vector3 p, out Vector3 t)
        {
            Vector3 q = (p - gridAt) / GridM - Vector3.one * 0.5f;
            int x = Mathf.FloorToInt(q.x), y = Mathf.FloorToInt(q.y), z = Mathf.FloorToInt(q.z);
            t = new Vector3(q.x - x, q.y - y, q.z - z);
            if (x < 0 || y < 0 || z < 0 || x >= gridN.x - 1 || y >= gridN.y - 1 || z >= gridN.z - 1) return -1;
            return x + gridN.x * (y + gridN.y * z);
        }

        /// <summary><see cref="wskin"/> of a source, asked of the whole car (worker; twice gives the same).</summary>
        public void SkinOf(CrashSource s)
        {
            var o = new Vector3[s.wpos.Length];
            for (int i = 0; i < o.Length; i++)
            {
                Vector3 own = s.wnrm[i];
                if (own == Vector3.zero) continue;
                int k = Cell(s.wpos[i], out var t);
                if (k < 0) { o[i] = own; continue; }
                Vector3 a = Vector3.zero; float area = 1e-9f;
                for (int c = 0; c < 8; c++)
                {
                    int j = k + (c & 1) + gridN.x * (((c >> 1) & 1) + gridN.y * (c >> 2));
                    float w = ((c & 1) != 0 ? t.x : 1f - t.x) * ((c & 2) != 0 ? t.y : 1f - t.y) * ((c & 4) != 0 ? t.z : 1f - t.z);
                    a += grid[j] * w; area += gridArea[j] * w;
                }
                o[i] = (a / area + own * 0.22f).normalized;
            }
            if (s != this)
            {
                Vector3Int At(Vector3 p) => new Vector3Int(Mathf.RoundToInt(p.x * 1000f), Mathf.RoundToInt(p.y * 1000f), Mathf.RoundToInt(p.z * 1000f));
                var here = new HashSet<Vector3Int>();
                foreach (var p in wpos) here.Add(At(p));
                var ins = new bool[s.stiff.Length];
                for (int c = 0; c < ins.Length; c++) ins[c] = true;
                for (int i = 0; i < o.Length; i++) if (ins[s.wcomp[i]] && here.Contains(At(s.wpos[i]))) ins[s.wcomp[i]] = false;
                s.inner = ins;
                s.hid = ins;
                if (hull != null)
                {
                    var shut = new HashSet<Vector3Int>();
                    for (int i = 0; i < wpos.Length; i++) if (hull[wcomp[i]]) shut.Add(At(wpos[i]));
                    s.hid = (bool[])ins.Clone();
                    for (int i = 0; i < o.Length; i++) if (shut.Contains(At(s.wpos[i]))) s.hid[s.wcomp[i]] = true;
                }
            }
            s.wskin = o;
        }

        /// <summary>What stands inside the nose has to stay behind it too: the front wall of the bay we drew under the hood, a foot behind it,
        /// and the model's own arch lining. At 45 mph the bumper went further back than they did, and a black plate stood in the paint
        /// (the rally sedan, 12-26). Inside = covered from ahead, from above and from the side, by three coarse maps
        /// (from ahead by a good hand's breadth: the back of a grille is part of the face).</summary>
        void InsideOf(int body)
        {
            const float G = 0.03f, Cover = 0.05f, Deep = 0.18f; const int NX = 72, NY = 48, NZ = 34; float z0 = bounds.min.z - 0.02f, end = bounds.min.z + 0.80f;
            var ahead = new float[NX * NY]; var above = new float[NX * NZ]; var beside = new float[2 * NZ * NY];
            for (int i = 0; i < ahead.Length; i++) ahead[i] = float.MaxValue;
            for (int i = 0; i < above.Length; i++) above[i] = float.MinValue;
            int X(float x) => Mathf.Clamp(Mathf.FloorToInt(x / G + NX * 0.5f), 0, NX - 1);
            int Y(float y) => Mathf.Clamp(Mathf.FloorToInt(y / G), 0, NY - 1);
            int Z(float z) => Mathf.FloorToInt((z - z0) / G);
            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                if (dark[tris[i]] != 0) continue;
                bool own = wcomp[weld[tris[i]]] == body;
                Vector3 a = wpos[weld[tris[i]]], u = wpos[weld[tris[i + 1]]] - a, v = wpos[weld[tris[i + 2]]] - a;
                if (a.z > end && a.z + u.z > end && a.z + v.z > end) continue;
                int n = Mathf.Clamp(Mathf.CeilToInt(Mathf.Sqrt(Mathf.Max((u - v).sqrMagnitude, Mathf.Max(u.sqrMagnitude, v.sqrMagnitude))) / (0.8f * G)), 1, 24);
                for (int q = 0; q <= n; q++)
                    for (int r = 0; r <= n - q; r++)
                    {
                        Vector3 p = a + u * ((float)q / n) + v * ((float)r / n); int x = X(p.x), y = Y(p.y), z = Z(p.z);
                        if (own) ahead[x + NX * y] = Mathf.Min(ahead[x + NX * y], p.z);      // (a bumper's bar is no cover: the skin behind it is skin)
                        if (z < 0 || z >= NZ) continue;
                        above[x + NX * z] = Mathf.Max(above[x + NX * z], p.y);
                        int s = (p.x > 0f ? NZ * NY : 0) + z + NZ * y; beside[s] = Mathf.Max(beside[s], Mathf.Abs(p.x));
                    }
            }
            var near = new bool[wpos.Length]; var inBay = new bool[wpos.Length]; for (int i = 0; i < weld.Length; i++) if (dark[i] >= 2 && dark[i] != Back) inBay[weld[i]] = true;
            for (int i = 0; i < wpos.Length; i++)
            {
                Vector3 p = wpos[i]; int z = Z(p.z); if (p.z > end || z < 0 || z >= NZ || parentOf[i] != -1 || wcomp[i] != body || (part[i] & 1) != 0) continue;
                if (inBay[i] && !bayWall.Contains(i)) continue;
                int x = X(p.x), y = Y(p.y);
                // (all round it, or one looks at it through the grille's mouth or a lamp's)
                float cover = float.MinValue; for (int b = -2; b <= 2; b++) for (int a = -2; a <= 2; a++) cover = Mathf.Max(cover, ahead[Mathf.Clamp(x + a, 0, NX - 1) + NX * Mathf.Clamp(y + b, 0, NY - 1)]);
                float over = above[x + NX * z] - p.y, out1 = beside[(p.x > 0f ? NZ * NY : 0) + z + NZ * y] - Mathf.Abs(p.x);
                if (p.z < cover + Deep || over < Cover || out1 < Cover) { near[i] = p.z > cover + 0.07f && over > 0.10f && out1 > 0.10f; continue; }
                if (well == null) well = new bool[wpos.Length];
                well[i] = true;
            }
            // (what hangs on it and is well covered too belongs to it: a lamp's tub that reaches up to a hand behind the bumper went
            // back with its rear half only, and stood in the '96 fastback's white corner in rags)
            for (bool more = well != null; more;)
            {
                more = false;
                for (int i = 0; i + 2 < tris.Length; i += 3)
                {
                    int a = weld[tris[i]], b = weld[tris[i + 1]], d = weld[tris[i + 2]];
                    if (!near[a] && !near[b] && !near[d] || !well[a] && !well[b] && !well[d]) continue;
                    if (near[a]) { well[a] = more = true; near[a] = false; }
                    if (near[b]) { well[b] = more = true; near[b] = false; }
                    if (near[d]) { well[d] = more = true; near[d] = false; }
                }
            }
        }
        readonly HashSet<int> bayWall = new HashSet<int>();

        /// <summary>
        /// THE NECK OF A LAMP'S BOWL (12-29): on the car the bowl is a part of its own, screwed in under the paint's edge; in the model a ring of
        /// narrow triangles holds the two together, and when the bowl went back behind the crushed nose the ring was drawn out into bright
        /// ribbons of paint, up to fifteen inches of them. The ring is the dark wall one sees in such a gap. It takes corners of its own, so no
        /// paint beside it turns dark with it.
        /// </summary>
        void Neck()
        {
            if (well == null || taut == null || taut.bowl == null) return;
            bool In(int w) => taut.unitOf[w] >= 0 && taut.unitOf[w] < taut.bowl.Length && taut.bowl[taut.unitOf[w]] || well[w];
            int from = pos.Length; var made = new Dictionary<int, int>(); var of = new List<int>();
            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                bool a = In(weld[tris[i]]), b = In(weld[tris[i + 1]]), c = In(weld[tris[i + 2]]);
                if (a == b && b == c || dark[tris[i]] != 0 || dark[tris[i + 1]] != 0 || dark[tris[i + 2]] != 0) continue;
                for (int e = 0; e < 3; e++)
                {
                    int v = tris[i + e]; if (!made.TryGetValue(v, out int n)) { made[v] = n = from + of.Count; of.Add(v); }
                    tris[i + e] = n; if (tris16 != null && n <= 65535) tris16[i + e] = (ushort)n;
                }
            }
            if (of.Count == 0) return;
            T[] More<T>(T[] l) { var o = new T[from + of.Count]; System.Array.Copy(l, o, from); for (int k = 0; k < of.Count; k++) o[from + k] = l[of[k]]; return o; }
            pos = More(pos); nrm = More(nrm); tan = More(tan); uv = More(uv); weld = More(weld); smooth = More(smooth); dark = More(dark); ownTri = More(ownTri); taut.glassOf = More(taut.glassOf); taut.well = More(taut.well);
            for (int k = from; k < dark.Length; k++) { dark[k] = 2 + 3; ownTri[k] = -1; taut.glassOf[k] = taut.well[k] = -1; }
            if (pos.Length > 65535) tris16 = null;
        }

        /// <summary>Finds a pop-up lamp's <see cref="well"/>: the lamp is drawn in two boxes, the bowl straight under the one with the lid on
        /// it, and round them the walls are the faces of the body that look AT the bowl (its skin looks away from it).</summary>
        void WellOf(int body)
        {
            const float Same = 0.05f, Round = 0.14f;
            bool Box(int c)
            {
                Vector3 e = lampHi[c] - lampLo[c];
                return c != body && !stiff[c] && !lens[c] && lampHi[c].z < bounds.min.z + 0.80f && e.x > 0.15f && e.x < 0.45f && e.y > 0.06f && e.y < 0.32f && e.z > 0.12f && e.z < 0.45f
                       && lampLo[c].x * lampHi[c].x > 0f && lampLo[c].y > 0.30f * bounds.max.y;
            }
            for (int c = 0; c < stiff.Length; c++)
                for (int l = 0; l < stiff.Length && Box(c); l++)
                {
                    if (l == c || !Box(l) || lampHi[l].y < lampHi[c].y + 0.01f || lampLo[l].y < lampLo[c].y + 0.03f || Mathf.Abs(lampLo[l].x - lampLo[c].x) > Same || Mathf.Abs(lampHi[l].x - lampHi[c].x) > Same
                        || lampLo[l].z > lampLo[c].z + 0.01f || lampHi[l].z < lampHi[c].z - Same) continue;
                    if (well == null) well = new bool[wpos.Length];
                    Vector3 mid = (lampLo[c] + lampHi[c]) * 0.5f, lo = new Vector3(lampLo[c].x - Round, 0.27f * bounds.max.y, lampLo[c].z - Round), hi = new Vector3(lampHi[c].x + Round, lampHi[l].y, lampHi[c].z + Round);
                    var away = new bool[wpos.Length];
                    for (int i = 0; i + 2 < tris.Length; i += 3)
                    {
                        int a = weld[tris[i]], b = weld[tris[i + 1]], d = weld[tris[i + 2]]; if (wcomp[a] != body) continue;
                        if (Vector3.Dot(Vector3.Cross(wpos[b] - wpos[a], wpos[d] - wpos[a]), mid - wpos[a]) <= 0f) away[a] = away[b] = away[d] = true;
                    }
                    for (int i = 0; i < wpos.Length; i++)
                    {
                        Vector3 p = wpos[i];
                        if (wcomp[i] == body && (part[i] & 1) == 0 && !away[i] && p.x > lo.x && p.y > lo.y && p.z > lo.z && p.x < hi.x && p.y < hi.y && p.z < hi.z) well[i] = true;
                    }
                }
            if (well == null) return;
            const float Deep = 0.04f, Hung = 0.12f;      // (straight under the skin; and what hangs on that)
            var roof = new List<int>(); var who = new List<int>(); var tri = new List<int>(); var at = new List<Vector2>();
            Vector3 a0 = Vector3.one * 1e6f, a1 = -a0;
            for (int i = 0; i < wpos.Length; i++) if (well[i]) { a0 = Vector3.Min(a0, wpos[i]); a1 = Vector3.Max(a1, wpos[i]); }
            a0 -= new Vector3(0.05f, 0f, 0.05f); a1 += new Vector3(0.05f, 0.05f, 0.05f);
            bool In(Vector3 p) => p.x > a0.x && p.y > a0.y && p.z > a0.z && p.x < a1.x && p.y < a1.y && p.z < a1.z;
            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                int a = weld[tris[i]], b = weld[tris[i + 1]], d = weld[tris[i + 2]]; if (wcomp[a] != body || (part[a] & 1) != 0) continue;
                if (!In(wpos[a]) && !In(wpos[b]) && !In(wpos[d])) continue;
                Vector3 f = Vector3.Cross(wpos[b] - wpos[a], wpos[d] - wpos[a]);
                if (f.y > 0.3f * f.magnitude) roof.Add(i);
            }
            var on = new byte[wpos.Length];
            void Tuck(int i, float best)
            {
                Vector3 p = wpos[i]; if (on[i] != 0 || wcomp[i] != body || (part[i] & 1) != 0 || !In(p)) return;
                int which = -1; Vector2 uv0 = default;
                foreach (int r in roof)
                {
                    int a = weld[tris[r]], b = weld[tris[r + 1]], d = weld[tris[r + 2]]; if (a == i || b == i || d == i) continue;
                    Vector3 A = wpos[a], u = wpos[b] - A, v = wpos[d] - A; float x = p.x - A.x, z = p.z - A.z, det = u.x * v.z - u.z * v.x;
                    if (Mathf.Abs(det) < 1e-9f) continue;
                    float fu = (x * v.z - z * v.x) / det, fv = (u.x * z - u.z * x) / det;
                    if (fu < 0f || fv < 0f || fu + fv > 1f) continue;
                    float up = A.y + u.y * fu + v.y * fv - p.y;
                    if (up > 0.002f && up < best) { best = up; which = r; uv0 = new Vector2(fu, fv); }
                }
                if (which >= 0) { who.Add(i); tri.Add(which); at.Add(uv0); on[i] = 1; }
            }
            for (int i = 0; i < wpos.Length; i++) Tuck(i, Deep);
            for (int step = 0; step < 2; step++)
            {
                var near = new HashSet<int>();
                for (int i = 0; i + 2 < tris.Length; i += 3)
                {
                    int a = weld[tris[i]], b = weld[tris[i + 1]], d = weld[tris[i + 2]];
                    if (on[a] + on[b] + on[d] > 0) { near.Add(a); near.Add(b); near.Add(d); }
                }
                foreach (int i in near) Tuck(i, Hung);
            }
            tucked = who.ToArray(); tuckTri = tri.ToArray(); tuckAt = at.ToArray();
        }

        /// <summary>
        /// A TAIL LAMP LAID ON THE BODY (12-26): a glass too wide to be one stiff piece, with the body's own metal a finger behind it. Pressed
        /// flat each by itself, both ended in one plane and the paint came through the '87 RX-7's lamps in rags. Its places go where the metal
        /// behind them goes (the list of <see cref="tucked"/>), and so stay as far in front of it as they were.
        /// </summary>
        void CoversOf(int body)
        {
            const float Behind = 0.045f;
            List<int> who = null, tri = null, skin = null; List<Vector2> at = null;
            for (int c = 0; c < stiff.Length; c++)
            {
                Vector3 e = lampHi[c] - lampLo[c];
                if (c == body || stiff[c] || lens[c] || laid[c] || pop[c] || onTrunk[c] || inner != null && inner[c] || hull != null && hull[c] || bar != null && bar[c]) continue;
                if (lampHi[c].z < bounds.max.z - 0.45f || e.x < 0.10f || e.x > 0.80f || e.y < 0.06f || e.y > 0.40f || e.z > 0.45f) continue;
                if (skin == null)
                {
                    skin = new List<int>();
                    for (int i = 0; i + 2 < tris.Length; i += 3)
                    {
                        int a = weld[tris[i]]; if (wcomp[a] != body || parentOf[a] != -1 || wpos[a].z < bounds.max.z - 0.60f) continue;
                        Vector3 n = Vector3.Cross(wpos[weld[tris[i + 1]]] - wpos[a], wpos[weld[tris[i + 2]]] - wpos[a]);
                        if (n.z > 0.15f * n.magnitude) skin.Add(i);
                    }
                }
                var all = new List<int>(); var mine = new List<int>(); var t0 = new List<int>(); var b0 = new List<Vector2>();
                for (int i = 0; i < wpos.Length; i++)
                {
                    if (wcomp[i] != c) continue;
                    all.Add(i);
                    Vector3 p = wpos[i]; float best = Behind; int which = -1; Vector2 uv0 = default;
                    foreach (int r in skin)
                    {
                        Vector3 A = wpos[weld[tris[r]]], u = wpos[weld[tris[r + 1]]] - A, v = wpos[weld[tris[r + 2]]] - A; float x = p.x - A.x, y = p.y - A.y, det = u.x * v.y - u.y * v.x;
                        if (Mathf.Abs(det) < 1e-9f) continue;
                        float fu = (x * v.y - y * v.x) / det, fv = (u.x * y - u.y * x) / det;
                        if (fu < 0f || fv < 0f || fu + fv > 1f) continue;
                        float gap = p.z - (A.z + u.z * fu + v.z * fv);
                        if (gap > -0.012f && gap < best) { best = gap; which = r; uv0 = new Vector2(fu, fv); }
                    }
                    if (which >= 0) { mine.Add(i); t0.Add(which); b0.Add(uv0); }
                }
                if (all.Count < 8 || mine.Count < 0.7f * all.Count) continue;
                if (who == null) { who = new List<int>(tucked ?? new int[0]); tri = new List<int>(tuckTri ?? new int[0]); at = new List<Vector2>(tuckAt ?? new Vector2[0]); }
                // (round the corner there is no metal straight behind: those go with the nearest that has some)
                foreach (int i in all)
                {
                    int k = mine.IndexOf(i);
                    if (k < 0) { float d = float.MaxValue; for (int q = 0; q < mine.Count; q++) { float l = (wpos[mine[q]] - wpos[i]).sqrMagnitude; if (l < d) { d = l; k = q; } } }
                    who.Add(i); tri.Add(t0[k]); at.Add(b0[k]);
                }
                Covers++;
            }
            if (who != null) { tucked = who.ToArray(); tuckTri = tri.ToArray(); tuckAt = at.ToArray(); }
        }
        /// <summary>How many such lamps this car has (tests).</summary>
        public int Covers;

        /// <summary>The body place nearest a point (rest shape, mesh frame).</summary>
        public int Near(Vector3 p)
        {
            return CrashFast.Near(wpos, p);
        }
    }

    /// <summary>
    /// WHERE A BONNET IS CUT on a body that is one skin (a car whose bonnet opens needs none: its own mesh says it). Read off the
    /// gap the car's own sheet draws, metres in the car's frame: the sides from the lamps back to the window's foot, the front edge
    /// over the lamps and the grille.
    /// </summary>
    public sealed class HoodLine
    {
        /// <summary>x: how far ahead, y: half the bonnet's width there; from the back to the front.</summary>
        public Vector2[] side;
        /// <summary>x: across, y: how far ahead its front edge is there; from the middle out.</summary>
        public Vector2[] front;
        /// <summary>-1: the mesh has its nose at -z. Nothing under this height is bonnet.</summary>
        public float nose = -1f, floor = 0f;
        /// <summary>Where the painted skin of the bumper breaks in a hard hit: a line across it, its height in the middle and how
        /// much it climbs to one side, clear of the lamps, the grille and the ducts. 0: none.</summary>
        public float foldY, foldK;
        /// <summary>How much of the usual height it stands up after a hit (x: one fold, 30 mph; y: two, 45).</summary>
        public Vector2 lift = Vector2.one;
        /// <summary>A thin bar of its own before a flat nose: it goes in as a whole (dented by itself it let the panel behind it through).</summary>
        public bool bar;
        /// <summary>Under this it is bumper.</summary>
        public float BarY => foldY > 0f ? foldY : floor - 0.12f;
        /// <summary>On the bumper's skin, near that line.</summary>
        public bool Bumper(Vector3 p) => foldY > 0f && Fore(p) && Mathf.Abs(Fold(p)) < 0.17f;
        public bool Fore(Vector3 p) => p.z * nose > front[0].y - 0.45f;
        /// <summary>The gap between the bumper's skin and the wings (12-29). x: across, y: how high; the bonnet's front edge goes on where it begins.
        /// null: nobody has read it off this car, its nose stays one piece with the body.</summary>
        public Vector2[] seam;
        /// <summary>That skin ends at the wheels' openings: how far ahead; it stands no nearer to the middle there than <see cref="flank"/>.</summary>
        public float seamZ, flank;
        /// <summary>The well of a pop-up lamp between them is the body's: x: across, y: how far ahead its opening ends; its floor.</summary>
        public Vector2[] well; public float wellY;
        public float Seam(Vector3 p) => On(seam, Mathf.Abs(p.x)) - p.y;
        bool InWell(Vector3 p, float past = 0f) => well != null && Mathf.Abs(p.x) > well[0].x && Mathf.Abs(p.x) < well[well.Length - 1].x && p.y > wellY && p.z * nose < On(well, Mathf.Abs(p.x)) + past;
        /// <summary>Its front wall lies a finger behind the bumper's skin, and is as stiff as the lamp: pushed in, the skin let it through in dark tags.
        /// The cut nose has a flange of its own there instead.</summary>
        /// (and the front end of its inner side wall, which stood out of the gap beside the hood as a dark tag)
        public bool WellFront(Vector3 p, float ahead) { bool wall = ahead < 0.3f && Mathf.Abs(p.x) < (well != null ? well[0].x + 0.06f : 0f); return (ahead < -0.3f || wall) && InWell(p, 0.04f) && !InWell(p, wall ? -0.17f : -0.10f); }
        /// <summary>Is this face the bumper's skin? (<paramref name="ahead"/>: how much of its normal looks ahead)</summary>
        public bool Skin(Vector3 p, float ahead)
        {
            float x = Mathf.Abs(p.x), z = p.z * nose;
            if (z < seamZ || z < seamZ + 0.12f && (ahead < -0.3f || x < flank && x > seam[0].x && p.y > 0.20f)) return false;      // (the walls of the wheel's well stay)
            if (InWell(p) && !(ahead > 0.3f && !InWell(p, -0.05f)) || WellFront(p, ahead)) return false;      // (ahead: the skin's own rim before the opening)
            if (x < seam[0].x) return z > On(front, x) - 0.012f || p.y < foldY;
            return p.y < On(seam, x);
        }
        public float Fold(Vector3 p) => p.y - foldY - foldK * p.x;

        static readonly Dictionary<string, HoodLine> known = new Dictionary<string, HoodLine>
        {
            ["gtr_97"] = new HoodLine
            {
                floor = 0.68f, foldY = 0.548f, foldK = 0.012f,
                side = new[] { new Vector2(0.82f, 0.719f), new Vector2(1.02f, 0.717f), new Vector2(1.10f, 0.699f), new Vector2(1.74f, 0.699f), new Vector2(1.82f, 0.680f), new Vector2(2.07f, 0.680f) },
                front = new[] { new Vector2(0f, 2.256f), new Vector2(0.20f, 2.241f), new Vector2(0.25f, 2.234f), new Vector2(0.35f, 2.2075f), new Vector2(0.50f, 2.144f), new Vector2(0.60f, 2.10f), new Vector2(0.65f, 2.0775f), new Vector2(0.72f, 2.04f) },
            },
            ["sedan_98"] = new HoodLine
            {
                floor = 0.66f, foldY = 0.535f, foldK = 0.010f,
                side = new[] { new Vector2(1.08f, 0.714f), new Vector2(1.30f, 0.708f), new Vector2(1.40f, 0.697f), new Vector2(1.50f, 0.686f), new Vector2(1.60f, 0.680f), new Vector2(1.70f, 0.667f), new Vector2(1.90f, 0.663f), new Vector2(2.02f, 0.650f) },
                front = new[] { new Vector2(0f, 2.221f), new Vector2(0.19f, 2.214f), new Vector2(0.307f, 2.196f), new Vector2(0.404f, 2.146f), new Vector2(0.42f, 2.136f), new Vector2(0.557f, 2.043f), new Vector2(0.65f, 2.000f), new Vector2(0.72f, 1.965f) },
            },
            ["coupe_88"] = new HoodLine
            {
                floor = 0.6f, foldY = 0.475f, foldK = 0.008f,
                side = new[] { new Vector2(0.9f, 0.7f), new Vector2(1.6f, 0.7f), new Vector2(1.75f, 0.692f), new Vector2(1.9f, 0.68f), new Vector2(1.97f, 0.675f) },
                front = new[] { new Vector2(0f, 2.07f), new Vector2(0.1f, 2.068f), new Vector2(0.2f, 2.058f), new Vector2(0.3f, 2.044f), new Vector2(0.4f, 2.026f), new Vector2(0.5f, 1.996f), new Vector2(0.55f, 1.976f), new Vector2(0.62f, 1.946f), new Vector2(0.68f, 1.915f) },
            },
            ["fastback_96"] = new HoodLine
            {
                floor = 0.55f, foldY = 0.498f, foldK = 0.006f,
                side = new[] { new Vector2(0.89f, 0.695f), new Vector2(1.4f, 0.692f), new Vector2(1.818f, 0.69f) },
                front = new[] { new Vector2(0f, 2.035f), new Vector2(0.15f, 2.03f), new Vector2(0.3f, 2.02f), new Vector2(0.386f, 2.013f), new Vector2(0.392f, 1.818f), new Vector2(0.695f, 1.815f) },
            },
            ["viper_gts"] = new HoodLine
            {
                floor = 0.5f, foldY = 0.478f, foldK = 0.01f, lift = new Vector2(0.5f, 0.67f),
                side = new[] { new Vector2(0.5f, 0.8f), new Vector2(0.9f, 0.805f), new Vector2(1.3f, 0.83f), new Vector2(1.6f, 0.85f) },
                front = new[] { new Vector2(0f, 1.975f), new Vector2(0.1f, 1.968f), new Vector2(0.2f, 1.952f), new Vector2(0.3f, 1.93f), new Vector2(0.37f, 1.905f), new Vector2(0.4f, 1.87f), new Vector2(0.45f, 1.815f), new Vector2(0.5f, 1.772f), new Vector2(0.6f, 1.683f), new Vector2(0.7f, 1.618f), new Vector2(0.8f, 1.58f), new Vector2(0.86f, 1.572f) },
            },
            ["charger_70"] = new HoodLine
            {
                floor = 0.72f, foldY = 0f, foldK = 0f,
                side = new[] { new Vector2(0.87f, 0.65f), new Vector2(1.6f, 0.65f), new Vector2(2.36f, 0.645f) },
                front = new[] { new Vector2(0f, 2.418f), new Vector2(0.15f, 2.4f), new Vector2(0.3f, 2.383f), new Vector2(0.5f, 2.366f), new Vector2(0.66f, 2.358f) },
            },
            ["rx7_fd_93"] = new HoodLine
            {
                floor = 0.5f, foldY = 0.49f, foldK = 0.008f,
                side = new[] { new Vector2(0.7f, 0.681f), new Vector2(0.9f, 0.68f), new Vector2(1.1f, 0.67f), new Vector2(1.4f, 0.656f), new Vector2(1.54f, 0.664f) },
                front = new[] { new Vector2(0f, 1.835f), new Vector2(0.2f, 1.825f), new Vector2(0.3f, 1.808f), new Vector2(0.44f, 1.772f), new Vector2(0.452f, 1.765f), new Vector2(0.466f, 1.57f), new Vector2(0.5f, 1.548f), new Vector2(0.62f, 1.536f), new Vector2(0.7f, 1.533f) },
            },
            ["civic_eg"] = new HoodLine
            {
                floor = 0.55f, foldY = 0.46f, foldK = 0.008f,
                side = new[] { new Vector2(1.02f, 0.677f), new Vector2(1.2f, 0.686f), new Vector2(1.3f, 0.684f), new Vector2(1.5f, 0.67f), new Vector2(1.77f, 0.667f) },
                front = new[] { new Vector2(0f, 2.003f), new Vector2(0.2f, 1.988f), new Vector2(0.3f, 1.97f), new Vector2(0.4f, 1.935f), new Vector2(0.45f, 1.905f), new Vector2(0.5f, 1.872f), new Vector2(0.6f, 1.808f), new Vector2(0.665f, 1.762f), new Vector2(0.7f, 1.745f) },
            },
            ["gtr_89"] = new HoodLine
            {
                floor = 0.64f, foldY = 0.51f, foldK = 0.008f,
                side = new[] { new Vector2(0.97f, 0.692f), new Vector2(1.1f, 0.69f), new Vector2(1.4f, 0.675f), new Vector2(1.7f, 0.655f), new Vector2(2f, 0.635f) },
                front = new[] { new Vector2(0f, 2.16f), new Vector2(0.2f, 2.15f), new Vector2(0.28f, 2.135f), new Vector2(0.33f, 2.12f), new Vector2(0.4f, 2.092f), new Vector2(0.5f, 2.047f), new Vector2(0.6f, 2.003f), new Vector2(0.635f, 1.985f), new Vector2(0.66f, 1.975f) },
            },
            ["gtr_99"] = new HoodLine
            {
                floor = 0.64f, foldY = 0.506f, foldK = 0.008f,
                side = new[] { new Vector2(0.97f, 0.712f), new Vector2(1.2f, 0.71f), new Vector2(1.4f, 0.702f), new Vector2(1.6f, 0.692f), new Vector2(1.75f, 0.68f), new Vector2(1.95f, 0.68f) },
                front = new[] { new Vector2(0f, 2.21f), new Vector2(0.2f, 2.202f), new Vector2(0.3f, 2.19f), new Vector2(0.37f, 2.178f), new Vector2(0.42f, 2.145f), new Vector2(0.5f, 2.083f), new Vector2(0.6f, 2.003f), new Vector2(0.69f, 1.935f), new Vector2(0.72f, 1.92f) },
            },
            ["rx7_fd_99"] = new HoodLine
            {
                floor = 0.5f, foldY = 0.49f, foldK = 0.008f,
                side = new[] { new Vector2(0.7f, 0.681f), new Vector2(0.9f, 0.68f), new Vector2(1.1f, 0.67f), new Vector2(1.4f, 0.656f), new Vector2(1.54f, 0.664f) },
                front = new[] { new Vector2(0f, 1.835f), new Vector2(0.2f, 1.825f), new Vector2(0.3f, 1.808f), new Vector2(0.44f, 1.772f), new Vector2(0.452f, 1.765f), new Vector2(0.466f, 1.57f), new Vector2(0.5f, 1.548f), new Vector2(0.62f, 1.536f), new Vector2(0.7f, 1.533f) },
            },
            ["rx7_fd_nowing"] = new HoodLine
            {
                floor = 0.5f, foldY = 0.49f, foldK = 0.008f,
                side = new[] { new Vector2(0.7f, 0.681f), new Vector2(0.9f, 0.68f), new Vector2(1.1f, 0.67f), new Vector2(1.4f, 0.656f), new Vector2(1.54f, 0.664f) },
                front = new[] { new Vector2(0f, 1.835f), new Vector2(0.2f, 1.825f), new Vector2(0.3f, 1.808f), new Vector2(0.44f, 1.772f), new Vector2(0.452f, 1.765f), new Vector2(0.466f, 1.57f), new Vector2(0.5f, 1.548f), new Vector2(0.62f, 1.536f), new Vector2(0.7f, 1.533f) },
            },
            ["gt_liftback_97"] = new HoodLine
            {
                floor = 0.54f, foldY = 0.512f, foldK = 0.008f,
                side = new[] { new Vector2(0.84f, 0.635f), new Vector2(0.95f, 0.615f), new Vector2(1.05f, 0.602f), new Vector2(1.15f, 0.583f), new Vector2(1.3f, 0.556f), new Vector2(1.5f, 0.53f), new Vector2(1.65f, 0.508f), new Vector2(1.8f, 0.478f), new Vector2(1.93f, 0.455f) },
                front = new[] { new Vector2(0f, 2.08f), new Vector2(0.2f, 2.07f), new Vector2(0.3f, 2.055f), new Vector2(0.325f, 2.03f), new Vector2(0.345f, 1.985f), new Vector2(0.38f, 1.945f), new Vector2(0.43f, 1.91f), new Vector2(0.48f, 1.893f) },
            },
            ["coupe_97"] = new HoodLine
            {
                floor = 0.6f, foldY = 0.545f, foldK = 0.008f,
                side = new[] { new Vector2(0.89f, 0.708f), new Vector2(1.2f, 0.705f), new Vector2(1.5f, 0.697f), new Vector2(1.8f, 0.683f), new Vector2(1.97f, 0.668f) },
                front = new[] { new Vector2(0f, 2.13f), new Vector2(0.2f, 2.122f), new Vector2(0.3f, 2.104f), new Vector2(0.4f, 2.074f), new Vector2(0.5f, 2.043f), new Vector2(0.6f, 1.998f), new Vector2(0.66f, 1.965f), new Vector2(0.7f, 1.94f) },
            },
            ["fixed_roof_99"] = new HoodLine
            {
                floor = 0.53f, foldY = 0.49f, foldK = 0.008f, seamZ = 1.655f, flank = 0.83f, wellY = 0.41f,
                seam = new[] { new Vector2(0.474f, 0.613f), new Vector2(0.50f, 0.607f), new Vector2(0.52f, 0.598f), new Vector2(0.60f, 0.592f), new Vector2(0.783f, 0.594f), new Vector2(0.806f, 0.578f), new Vector2(0.823f, 0.570f), new Vector2(0.845f, 0.559f), new Vector2(0.868f, 0.540f), new Vector2(0.887f, 0.521f), new Vector2(0.902f, 0.506f), new Vector2(0.920f, 0.488f) },
                well = new[] { new Vector2(0.44f, 1.980f), new Vector2(0.474f, 1.980f), new Vector2(0.56f, 1.975f), new Vector2(0.65f, 1.958f), new Vector2(0.72f, 1.925f), new Vector2(0.77f, 1.895f), new Vector2(0.80f, 1.870f) },
                side = new[] { new Vector2(0.83f, 0.765f), new Vector2(1.2f, 0.765f), new Vector2(1.5f, 0.76f), new Vector2(1.66f, 0.755f) },
                front = new[] { new Vector2(0f, 2.045f), new Vector2(0.2f, 2.04f), new Vector2(0.3f, 2.022f), new Vector2(0.4f, 1.998f), new Vector2(0.472f, 1.972f), new Vector2(0.482f, 1.72f), new Vector2(0.51f, 1.697f), new Vector2(0.65f, 1.676f), new Vector2(0.79f, 1.655f) },
            },
            ["rally_coupe_98"] = new HoodLine
            {
                floor = 0.58f, foldY = 0.48f, foldK = 0.008f,
                side = new[] { new Vector2(0.97f, 0.685f), new Vector2(1.3f, 0.68f), new Vector2(1.6f, 0.668f), new Vector2(1.75f, 0.662f), new Vector2(1.9f, 0.655f) },
                front = new[] { new Vector2(0f, 2.036f), new Vector2(0.3f, 2.026f), new Vector2(0.4f, 2f), new Vector2(0.5f, 1.968f), new Vector2(0.6f, 1.932f), new Vector2(0.67f, 1.9f), new Vector2(0.7f, 1.88f) },
            },
            ["rally_sedan_99"] = new HoodLine
            {
                floor = 0.59f, foldY = 0.482f, foldK = 0.008f,
                side = new[] { new Vector2(1.09f, 0.668f), new Vector2(1.25f, 0.664f), new Vector2(1.4f, 0.65f), new Vector2(1.6f, 0.626f), new Vector2(1.77f, 0.6f), new Vector2(1.9f, 0.562f) },
                front = new[] { new Vector2(0f, 2.034f), new Vector2(0.2f, 2.022f), new Vector2(0.3f, 1.988f), new Vector2(0.4f, 1.952f), new Vector2(0.5f, 1.912f), new Vector2(0.555f, 1.888f), new Vector2(0.6f, 1.866f) },
            },
            ["liftback_95"] = new HoodLine
            {
                floor = 0.55f, foldY = 0.46f, foldK = 0.008f,
                side = new[] { new Vector2(1f, 0.682f), new Vector2(1.6f, 0.68f), new Vector2(1.75f, 0.668f), new Vector2(1.9f, 0.662f) },
                front = new[] { new Vector2(0f, 2.088f), new Vector2(0.2f, 2.074f), new Vector2(0.3f, 2.035f), new Vector2(0.4f, 2.005f), new Vector2(0.5f, 1.972f), new Vector2(0.6f, 1.925f), new Vector2(0.665f, 1.872f), new Vector2(0.7f, 1.845f) },
            },
            ["roadster_99"] = new HoodLine
            {
                floor = 0.57f, foldY = 0.5f, foldK = 0.008f,
                side = new[] { new Vector2(0.53f, 0.662f), new Vector2(0.6f, 0.657f), new Vector2(0.8f, 0.632f), new Vector2(1f, 0.597f), new Vector2(1.2f, 0.552f), new Vector2(1.42f, 0.5f), new Vector2(1.6f, 0.452f), new Vector2(1.8f, 0.392f) },
                front = new[] { new Vector2(0f, 1.862f), new Vector2(0.25f, 1.855f), new Vector2(0.33f, 1.835f), new Vector2(0.37f, 1.812f), new Vector2(0.41f, 1.78f) },
            },
            ["flatsix_coupe"] = new HoodLine
            {
                floor = 0.44f, foldY = 0.432f, foldK = 0.004f,
                side = new[] { new Vector2(0.65f, 0.535f), new Vector2(0.75f, 0.52f), new Vector2(0.85f, 0.5f), new Vector2(1f, 0.483f), new Vector2(1.2f, 0.468f), new Vector2(1.35f, 0.448f), new Vector2(1.5f, 0.43f), new Vector2(1.6f, 0.418f), new Vector2(1.72f, 0.4f) },
                front = new[] { new Vector2(0f, 1.815f), new Vector2(0.1f, 1.815f), new Vector2(0.2f, 1.8f), new Vector2(0.3f, 1.768f), new Vector2(0.36f, 1.738f), new Vector2(0.395f, 1.7f), new Vector2(0.42f, 1.66f) },
            },
            ["flatsix_coupe_87"] = new HoodLine
            {
                floor = 0.44f, foldY = 0.432f, foldK = 0.004f,
                side = new[] { new Vector2(0.65f, 0.535f), new Vector2(0.75f, 0.52f), new Vector2(0.85f, 0.5f), new Vector2(1f, 0.483f), new Vector2(1.2f, 0.468f), new Vector2(1.35f, 0.448f), new Vector2(1.5f, 0.43f), new Vector2(1.6f, 0.418f), new Vector2(1.72f, 0.4f) },
                front = new[] { new Vector2(0f, 1.815f), new Vector2(0.1f, 1.815f), new Vector2(0.2f, 1.8f), new Vector2(0.3f, 1.768f), new Vector2(0.36f, 1.738f), new Vector2(0.395f, 1.7f), new Vector2(0.42f, 1.66f) },
            },
            ["hatch_83_popup"] = new HoodLine
            {
                floor = 0.62f, foldY = 0.4f, foldK = 0.006f,
                side = new[] { new Vector2(0.86f, 0.664f), new Vector2(1f, 0.66f), new Vector2(1.3f, 0.652f), new Vector2(1.77f, 0.645f) },
                front = new[] { new Vector2(0f, 1.957f), new Vector2(0.345f, 1.950f), new Vector2(0.352f, 1.765f), new Vector2(0.62f, 1.762f), new Vector2(0.7f, 1.76f) },
            },
            ["rotary_coupe_87"] = new HoodLine
            {
                floor = 0.56f, foldY = 0.485f, foldK = 0.004f,
                side = new[] { new Vector2(0.79f, 0.71f), new Vector2(0.9f, 0.703f), new Vector2(1.1f, 0.69f), new Vector2(1.3f, 0.677f), new Vector2(1.57f, 0.668f) },
                front = new[] { new Vector2(0f, 1.942f), new Vector2(0.3f, 1.93f), new Vector2(0.368f, 1.925f), new Vector2(0.376f, 1.566f), new Vector2(0.5f, 1.562f), new Vector2(0.66f, 1.556f), new Vector2(0.72f, 1.555f) },
            },
            ["gt_liftback_88"] = new HoodLine
            {
                floor = 0.62f, foldY = 0.508f, foldK = 0.004f,
                side = new[] { new Vector2(0.74f, 0.68f), new Vector2(1.2f, 0.68f), new Vector2(1.74f, 0.68f) },
                front = new[] { new Vector2(0f, 2.022f), new Vector2(0.3f, 2.012f), new Vector2(0.385f, 2.003f), new Vector2(0.392f, 1.742f), new Vector2(0.55f, 1.738f), new Vector2(0.73f, 1.735f) },
            },
            ["coupe_03"] = new HoodLine
            {
                floor = 0.6f, foldY = 0.5f, foldK = 0.008f,
                side = new[] { new Vector2(1.12f, 0.705f), new Vector2(1.4f, 0.697f), new Vector2(1.6f, 0.688f), new Vector2(1.8f, 0.678f), new Vector2(1.9f, 0.672f) },
                front = new[] { new Vector2(0f, 2.14f), new Vector2(0.2f, 2.125f), new Vector2(0.35f, 2.11f), new Vector2(0.45f, 2.05f), new Vector2(0.55f, 1.995f), new Vector2(0.65f, 1.935f), new Vector2(0.7f, 1.89f) },
            },
            ["pony_fastback_69"] = new HoodLine
            {
                floor = 0.7f, foldY = 0f, foldK = 0f,
                side = new[] { new Vector2(0.72f, 0.605f), new Vector2(1f, 0.602f), new Vector2(1.4f, 0.58f), new Vector2(1.8f, 0.562f), new Vector2(2.1f, 0.55f) },
                front = new[] { new Vector2(0f, 2.3f), new Vector2(0.2f, 2.27f), new Vector2(0.4f, 2.232f), new Vector2(0.52f, 2.208f), new Vector2(0.58f, 2.19f) },
            },
            ["gt_hardtop_73"] = new HoodLine
            {
                floor = 0.7f, foldY = 0f, foldK = 0f,
                side = new[] { new Vector2(0.8f, 0.672f), new Vector2(1.2f, 0.672f), new Vector2(1.6f, 0.672f), new Vector2(1.95f, 0.672f) },
                front = new[] { new Vector2(0f, 2.04f), new Vector2(0.3f, 2.034f), new Vector2(0.6f, 2.012f), new Vector2(0.7f, 2.004f) },
            },
            ["lux_coupe_97"] = new HoodLine
            {
                floor = 0.66f, foldY = 0.49f, foldK = 0.008f,
                side = new[] { new Vector2(0.9f, 0.803f), new Vector2(1.1f, 0.797f), new Vector2(1.4f, 0.775f), new Vector2(1.6f, 0.752f), new Vector2(1.75f, 0.73f), new Vector2(1.9f, 0.7f) },
                front = new[] { new Vector2(0f, 2.155f), new Vector2(0.2f, 2.135f), new Vector2(0.4f, 2.095f), new Vector2(0.52f, 2.040f), new Vector2(0.62f, 1.975f), new Vector2(0.7f, 1.915f), new Vector2(0.76f, 1.88f) },
            },
            ["pony_coupe_67"] = new HoodLine
            {
                floor = 0.7f, foldY = 0f, foldK = 0f,
                side = new[] { new Vector2(0.78f, 0.622f), new Vector2(1.1f, 0.622f), new Vector2(1.36f, 0.62f), new Vector2(1.5f, 0.606f), new Vector2(1.8f, 0.595f), new Vector2(1.96f, 0.578f) },
                front = new[] { new Vector2(0f, 2.075f), new Vector2(0.2f, 2.05f), new Vector2(0.33f, 2.02f), new Vector2(0.5f, 1.985f), new Vector2(0.6f, 1.97f) },
            },
            ["pony_coupe_96"] = new HoodLine
            {
                floor = 0.62f, foldY = 0.5f, foldK = 0.008f,
                side = new[] { new Vector2(0.95f, 0.632f), new Vector2(1.2f, 0.628f), new Vector2(1.5f, 0.625f), new Vector2(1.8f, 0.62f), new Vector2(2.05f, 0.615f) },
                front = new[] { new Vector2(0f, 2.168f), new Vector2(0.2f, 2.158f), new Vector2(0.35f, 2.14f), new Vector2(0.45f, 2.095f), new Vector2(0.55f, 2.065f), new Vector2(0.65f, 2.04f) },
            },
            ["coupe_99"] = new HoodLine
            {
                floor = 0.61f, foldY = 0.49f, foldK = 0.008f,
                side = new[] { new Vector2(0.96f, 0.775f), new Vector2(1.2f, 0.765f), new Vector2(1.5f, 0.745f), new Vector2(1.7f, 0.727f), new Vector2(1.86f, 0.712f) },
                front = new[] { new Vector2(0f, 2.125f), new Vector2(0.2f, 2.115f), new Vector2(0.35f, 2.105f), new Vector2(0.46f, 2.085f), new Vector2(0.5f, 2.01f), new Vector2(0.545f, 1.915f), new Vector2(0.65f, 1.885f), new Vector2(0.72f, 1.862f) },
            },
            ["longnose_71"] = new HoodLine
            {
                floor = 0.6f, foldY = 0f, foldK = 0f,
                side = new[] { new Vector2(0.58f, 0.492f), new Vector2(1f, 0.492f), new Vector2(1.5f, 0.492f), new Vector2(1.88f, 0.492f) },
                front = new[] { new Vector2(0f, 1.98f), new Vector2(0.2f, 1.965f), new Vector2(0.35f, 1.935f), new Vector2(0.48f, 1.9f), new Vector2(0.52f, 1.89f) },
            },
            ["hatch_76"] = new HoodLine
            {
                bar = true, floor = 0.71f, foldY = 0f, foldK = 0f,
                side = new[] { new Vector2(0.92f, 0.63f), new Vector2(1.2f, 0.63f), new Vector2(1.5f, 0.628f), new Vector2(1.7f, 0.622f) },
                front = new[] { new Vector2(0f, 1.838f), new Vector2(0.3f, 1.836f), new Vector2(0.6f, 1.828f), new Vector2(0.68f, 1.82f) },
            },
            ["roadster_na_popup"] = new HoodLine
            {
                floor = 0.6f, foldY = 0.47f, foldK = 0.006f,
                side = new[] { new Vector2(0.48f, 0.66f), new Vector2(0.7f, 0.675f), new Vector2(1f, 0.667f), new Vector2(1.2f, 0.655f), new Vector2(1.42f, 0.645f) },
                front = new[] { new Vector2(0f, 1.77f), new Vector2(0.2f, 1.76f), new Vector2(0.3f, 1.745f), new Vector2(0.378f, 1.725f), new Vector2(0.386f, 1.49f), new Vector2(0.42f, 1.472f), new Vector2(0.645f, 1.42f) },
            },
            ["midship_coupe"] = new HoodLine
            {
                floor = 0.52f, foldY = 0.459f, foldK = 0f,      // (its foot falls into the mouth: over the mouth's edge it was a comb)
                side = new[] { new Vector2(0.78f, 0.74f), new Vector2(0.86f, 0.75f), new Vector2(0.95f, 0.756f), new Vector2(1.35f, 0.756f), new Vector2(1.53f, 0.746f) },
                front = new[] { new Vector2(0f, 1.92f), new Vector2(0.2f, 1.912f), new Vector2(0.3f, 1.9f), new Vector2(0.47f, 1.898f), new Vector2(0.482f, 1.537f), new Vector2(0.746f, 1.53f) },
            },
            ["gt_coupe_92"] = new HoodLine
            {
                floor = 0.6f, foldY = 0.455f, foldK = 0.006f,
                side = new[] { new Vector2(0.72f, 0.735f), new Vector2(1f, 0.75f), new Vector2(1.66f, 0.752f), new Vector2(1.745f, 0.75f) },
                front = new[] { new Vector2(0f, 2.07f), new Vector2(0.2f, 2.06f), new Vector2(0.35f, 2.04f), new Vector2(0.465f, 2.02f), new Vector2(0.476f, 1.8f), new Vector2(0.52f, 1.768f), new Vector2(0.75f, 1.745f) },
            },
        };
        public static bool Tears(string key) => key != null && known.TryGetValue(key, out var h) && h.seam != null;
        public static HoodLine For(string key) => key != null && known.TryGetValue(key, out var h) ? h : null;

        static float On(Vector2[] l, float x)
        {
            if (x <= l[0].x) return l[0].y;
            for (int i = 1; i < l.Length; i++) if (x <= l[i].x) return Mathf.Lerp(l[i - 1].y, l[i].y, (x - l[i - 1].x) / (l[i].x - l[i - 1].x));
            return l[l.Length - 1].y;
        }

        /// <summary>How far outside: of its sides (0), of its front edge (1), of its rear end (2).</summary>
        public float Out(Vector3 p, int which) => which == 2 ? side[0].x - p.z * nose : which == 0 ? Mathf.Abs(p.x) - On(side, p.z * nose) : p.z * nose - On(front, Mathf.Abs(p.x));
        public bool Ahead(Vector3 p) => p.z * nose > side[0].x && p.y > floor;
        /// <summary>Is this line's end anywhere near this point?</summary>
        public bool Near(Vector3 p, int which) => which == 2 ? Mathf.Abs(Out(p, 2)) < 0.25f && Mathf.Abs(p.x) < side[0].y + 0.02f && p.y > floor : which == 0 ? p.z * nose > side[0].x - 0.02f && p.z * nose < side[side.Length - 1].x + 0.03f
                                                             : Mathf.Abs(p.x) < front[front.Length - 1].x + 0.02f && p.z * nose > front[front.Length - 1].y - 0.05f;
    }

    /// <summary>
    /// WHERE A TRUNK'S LID IS CUT, read off the gap the car's own sheet draws: metres in the car's frame, its tail at +z. The lid
    /// is as wide as <see cref="side"/> on the deck; under <see cref="step"/> it runs down between the lamps (<see cref="low"/>) to
    /// its lower edge. It hangs at the window's foot, a hatch with its glass at the roof.
    /// </summary>
    public sealed class TrunkLine
    {
        /// <summary>x: how far back, y: half its width there. low: x: how high, y: half its width there.</summary>
        public Vector2[] side, low;
        public float step, edge, hinge, bay;
        /// <summary>From here up it is the wing on the lid, a part of the body's own shell and wider than the lid: all of it goes with the lid
        /// (the '99 GT-R's was cut through at the lid's two sides, and its ends stayed behind, 12-26).</summary>
        public float wing = 9f;
        /// <summary>...behind the rear window (at that height there is also the metal beside the glass).</summary>
        public bool Wing(Vector3 p) => p.y > wing && p.z > bay + 0.18f;
        /// <summary>bar: a chrome bumper of its own, on its horns.</summary>
        public bool hatch, bar;
        /// <summary>A lid that ends ON the deck, with a strip of the tail behind it (x: how far from the middle, y: how far back its rear
        /// edge lies there). null: it runs down between the lamps to <see cref="edge"/>.</summary>
        public Vector2[] end;
        /// <summary>The gap between the tail's own skin (a bumper cover up to the lid) and the quarter panels, x: how high, y: how far back.
        /// null: nobody has read it off this car, its tail stays one piece with the body.</summary>
        public Vector2[] seam;
        /// <summary>Cut only with the LAB row "tailtear" on (12-28).</summary>
        public bool tear;
        public static bool Tears(string key) => key != null && known.TryGetValue(key, out var t) && t.tear;
        public bool Behind(Vector3 p) => p.z > At(seam, p.y);
        public float Seam(Vector3 p) => p.z - At(seam, p.y);

        static readonly Dictionary<string, TrunkLine> known = new Dictionary<string, TrunkLine>
        {
            ["gtr_97"] = new TrunkLine
            {
                step = 0.935f, edge = 0.767f, hinge = 1.64f, bay = 1.66f,
                side = new[] { new Vector2(1.60f, 0.640f), new Vector2(1.65f, 0.655f), new Vector2(2.00f, 0.655f), new Vector2(2.10f, 0.645f), new Vector2(2.20f, 0.620f) },
                low = new[] { new Vector2(0.767f, 0.330f), new Vector2(0.80f, 0.340f), new Vector2(0.935f, 0.410f) },
            },
            ["coupe_88"] = new TrunkLine
            {
                step = 0.745f, edge = 0.745f, hinge = 1.6f, bay = 1.62f,
                side = new[] { new Vector2(1.55f, 0.635f), new Vector2(1.7f, 0.632f), new Vector2(1.85f, 0.622f), new Vector2(2.05f, 0.606f), new Vector2(2.2f, 0.598f) },
            },
            ["fastback_96"] = new TrunkLine
            {
                step = 0.772f, edge = 0.772f, hinge = 0.9f, bay = 1.89f, hatch = true,
                side = new[] { new Vector2(0.88f, 0.6f), new Vector2(1.45f, 0.64f), new Vector2(1.78f, 0.664f), new Vector2(1.88f, 0.595f), new Vector2(2.1f, 0.562f), new Vector2(2.2f, 0.555f) },
            },
            ["gt_liftback_97"] = new TrunkLine
            {
                step = 0.862f, edge = 0.862f, hinge = 0.92f, bay = 1.86f, hatch = true,
                side = new[] { new Vector2(0.88f, 0.515f), new Vector2(1f, 0.565f), new Vector2(1.2f, 0.6f), new Vector2(1.4f, 0.615f), new Vector2(1.6f, 0.628f), new Vector2(1.75f, 0.628f), new Vector2(1.9f, 0.618f), new Vector2(2.1f, 0.602f), new Vector2(2.25f, 0.6f) },
            },
            ["charger_70"] = new TrunkLine
            {
                step = 0.872f, edge = 0.872f, hinge = 1.9f, bay = 1.94f, bar = true,
                side = new[] { new Vector2(1.88f, 0.59f), new Vector2(2.2f, 0.628f), new Vector2(2.5f, 0.655f), new Vector2(2.8f, 0.672f) },
            },
            ["fixed_roof_99"] = new TrunkLine
            {
                step = 0.80f, edge = 0.80f, hinge = 1.485f, bay = 1.50f, tear = true,
                side = new[] { new Vector2(1.44f, 0.685f), new Vector2(1.60f, 0.688f), new Vector2(1.70f, 0.703f), new Vector2(2.06f, 0.708f) },
                end = new[] { new Vector2(0f, 2.052f), new Vector2(0.30f, 2.050f), new Vector2(0.45f, 2.036f), new Vector2(0.60f, 2.022f), new Vector2(0.72f, 2.008f) },
                seam = new[] { new Vector2(0.42f, 1.700f), new Vector2(0.445f, 1.800f), new Vector2(0.455f, 1.848f), new Vector2(0.535f, 1.853f), new Vector2(0.575f, 1.913f), new Vector2(0.68f, 1.940f), new Vector2(0.78f, 1.965f), new Vector2(0.88f, 1.995f), new Vector2(0.95f, 2.008f) },
            },
            ["gtr_89"] = new TrunkLine
            {
                step = 0.828f, edge = 0.745f, hinge = 1.68f, bay = 1.7f,
                side = new[] { new Vector2(1.6f, 0.664f), new Vector2(1.9f, 0.663f), new Vector2(2.1f, 0.652f), new Vector2(2.25f, 0.645f) },
                low = new[] { new Vector2(0.745f, 0.335f), new Vector2(0.8f, 0.345f), new Vector2(0.828f, 0.4f) },
            },
            ["gtr_99"] = new TrunkLine
            {
                step = 0.9f, edge = 0.712f, hinge = 1.63f, bay = 1.65f, wing = 1.04f,
                side = new[] { new Vector2(1.6f, 0.505f), new Vector2(1.75f, 0.52f), new Vector2(1.9f, 0.538f), new Vector2(2.1f, 0.55f), new Vector2(2.25f, 0.55f) },
                low = new[] { new Vector2(0.712f, 0.362f), new Vector2(0.8f, 0.372f), new Vector2(0.86f, 0.395f), new Vector2(0.9f, 0.44f) },
            },
            ["sedan_98"] = new TrunkLine
            {
                step = 0.617f, edge = 0.617f, hinge = 1.81f, bay = 1.83f,
                side = new[] { new Vector2(1.60f, 0.665f), new Vector2(1.90f, 0.646f), new Vector2(2.05f, 0.618f), new Vector2(2.25f, 0.598f) },
            },
            ["test5b_nose"] = new TrunkLine
            {
                step = 0.772f, edge = 0.772f, hinge = 0.90f, bay = 1.89f, hatch = true,
                side = new[] { new Vector2(0.88f, 0.600f), new Vector2(1.45f, 0.640f), new Vector2(1.78f, 0.664f), new Vector2(1.88f, 0.595f), new Vector2(2.15f, 0.590f) },
            },
        };
        public static TrunkLine For(string key) => key != null && known.TryGetValue(key, out var t) && (!t.tear || CrashShape.Tear) ? t : null;

        static float At(Vector2[] l, float x)
        {
            if (x <= l[0].x) return l[0].y;
            for (int i = 1; i < l.Length; i++) if (x <= l[i].x) return Mathf.Lerp(l[i - 1].y, l[i].y, (x - l[i - 1].x) / (l[i].x - l[i - 1].x));
            return l[l.Length - 1].y;
        }
        /// <summary>Where the rear edge of a lid that ends on the deck lies.</summary>
        public float End(float x) => At(end, Mathf.Abs(x));

        public float Low(Vector3 p) => low != null ? At(low, p.y) : At(side, p.z);
        /// <summary>How far outside its sides on the deck (0), its sides between the lamps (1), the step over the lamps (2), its lower edge (3).</summary>
        public float Out(Vector3 p, int g) => g == 0 ? Mathf.Abs(p.x) - At(side, p.z) : g == 1 ? Mathf.Abs(p.x) - Low(p) : g == 2 ? step - p.y : end != null ? p.z - At(end, Mathf.Abs(p.x)) : edge - p.y;
        /// <summary>Is that stretch of the line anywhere near this place?</summary>
        public bool Near(Vector3 p, int g)
        {
            bool back = p.z > bay + 0.12f;
            if (g == 0) return p.y > step - 0.01f && !Wing(p) && p.z > hinge - 0.02f;
            if (g == 1) return low != null && back && p.y > edge - 0.02f && p.y < step + 0.02f;
            if (g == 2) return low != null && back && Mathf.Abs(p.x) > Low(new Vector3(0f, step, p.z)) - 0.02f && Mathf.Abs(p.x) < At(side, p.z) + 0.02f;
            if (end != null) return back && p.y > edge && Mathf.Abs(p.x) < At(side, p.z) + 0.02f;
            return back && Mathf.Abs(p.x) < Low(new Vector3(0f, edge, p.z)) + 0.02f;
        }
        public bool In(Vector3 p) => p.z > hinge && p.y > edge && (end == null || p.z < At(end, Mathf.Abs(p.x))) && (Wing(p) || Mathf.Abs(p.x) < (p.y >= step ? At(side, p.z) : Low(p)));
        public bool On(Vector3 p) { if (p.z < hinge + 0.005f) return false; for (int g = 0; g < 4; g++) if (Near(p, g) && Mathf.Abs(Out(p, g)) < 0.004f) return true; return false; }
        /// <summary>Into the trunk from here: all of it toward one line across the car, so that what is set in keeps its order (each
        /// face's own way sent the recess of the brake light up through the deck).</summary>
        public Vector3 Inward(Vector3 p) { if (end != null) return new Vector3(-0.25f * p.x, -1f, 0.6f * (Mathf.Lerp(bay, At(end, 0f), 0.5f) - p.z)).normalized; float core = bay + 0.18f; return new Vector3(-0.12f * p.x, Mathf.Min(-0.01f, edge + 0.02f - p.y), p.z > core ? core - p.z : 0f).normalized; }
        /// <summary>Under a tailgate and over its shelf, clear of its edge.</summary>
        public bool Under(Vector3 p) => p.z > hinge + 0.12f && p.y > edge - 0.012f && p.y < edge + 0.06f && Mathf.Abs(p.x) < At(side, p.z) - 0.03f;
        /// <summary>Over it, seen from above.</summary>
        public bool Over(Vector3 p) => p.z > hinge && p.y > edge && (end == null || p.z < At(end, Mathf.Abs(p.x))) && (Wing(p) || Mathf.Abs(p.x) < At(side, p.z) + 0.06f);
    }

    /// <summary>One car's arithmetic: every blow on the rest shape, into a vertex buffer ready to send. Off the main
    /// thread; the arrays are kept for the car's next hit.</summary>
    public sealed class CrashWork
    {
        public CrashSource src;
        public CrashSource.Vert[] verts;
        public Vector3[] cover, coverN;
        Vector3[] wnew, n1, boxed, boxedSkin;      // (kept: a crash makes no garbage of these)
        float[] sAt, foldAt;             // where a place lies along the blow, and the fold line it was moved onto
        Vector3[] sideA, sideB;          // ...and that line's two sides, per shading group
        float[] wear, area1, line;      // (line: how much a place belongs to a fold line; -1: moved by a squeeze, -2: by a blow into the side)
        bool[] moved;
        Vector3[] bare;                  // how far the body went under the trunk's lid
        // the things that sit on the body (plates, lamp glows): rest points in, moves out
        public Vector3[] ridePoint = Array.Empty<Vector3>();
        public int[] rideNear = Array.Empty<int>();
        public Vector3[] rideMove = Array.Empty<Vector3>();
        public Quaternion[] rideTurn = Array.Empty<Quaternion>();
        /// <summary>Not a quad on the skin but a body behind it (the bay's radiator): it goes with one place, it is not laid on a flat.</summary>
        public bool[] rideBody = Array.Empty<bool>();
        /// <summary>Which of them is the number plate (-1: none), how it looks out and how big it is; <see cref="rideWith"/>: its frame and
        /// its lamp's light on the panel, that go with it as one piece.</summary>
        public int plate = -1;
        public Vector3 plateOut; public Vector2 plateSize;
        public bool[] rideWith = Array.Empty<bool>();
        public double ms;
        /// <summary>...of them for the sheet (<see cref="CrashPull"/>).</summary>
        public double tautMs;
        public readonly CrashPull pull = new CrashPull();
        /// <summary>PSX_CRASH_TAUT=0: the skin stretches as far as the blows ask, as it did until 12-28.</summary>
        public static bool TautOn = System.Environment.GetEnvironmentVariable("PSX_CRASH_TAUT") != "0";
        float[] heavy; Vector3[] raw, shift; Quaternion[] tilt; bool[] shifts;
        public int movedPlaces;
        public float deepest;

        /// <summary>How far a place of the source went in the last run.</summary>
        public Vector3 Move(int place) => wnew != null && src != null && place >= 0 && place < wnew.Length ? wnew[place] - src.wpos[place] : Vector3.zero;

        static Quaternion Turn(Vector3 a, Vector3 b)
        {
            Vector3 v = Vector3.Cross(a, b);
            float w = 1f + Vector3.Dot(a, b);
            if (w < 1e-4f) return Quaternion.identity;
            float l = 1f / Mathf.Sqrt(v.sqrMagnitude + w * w);
            return new Quaternion(v.x * l, v.y * l, v.z * l, w * l);
        }

        /// <summary>The way back (plain arithmetic: this runs off the main thread).</summary>
        static Matrix4x4 Back(Matrix4x4 m)
        {
            Vector3 x = m.GetColumn(0), y = m.GetColumn(1), z = m.GetColumn(2), o = m.GetColumn(3);
            Vector3 a = Vector3.Cross(y, z), b = Vector3.Cross(z, x), c = Vector3.Cross(x, y);
            float det = Vector3.Dot(x, a);
            a /= det; b /= det; c /= det;
            var r = Matrix4x4.identity;
            r.SetRow(0, new Vector4(a.x, a.y, a.z, -Vector3.Dot(a, o)));
            r.SetRow(1, new Vector4(b.x, b.y, b.z, -Vector3.Dot(b, o)));
            r.SetRow(2, new Vector4(c.x, c.y, c.z, -Vector3.Dot(c, o)));
            return r;
        }

        /// <summary>The blows as last worked out, each with the place where it met the skin (CarParts asks how far a mount moved).</summary>
        public DentField[] fields = Array.Empty<DentField>();

        // (0.64 until 12-26: that was read off pictures whose wheels stood up to 19 cm too far back, the RX-7 gave only 29 cm at 45 mph.
        // At 0.80 the first specks come through on the mid-engined coupe's wing.)
        public const float BoxIn = 0.72f;
        /// <summary>A wheel where the model has it, box frame: hub, tyre radius, half its width.</summary>
        public struct Wheel { public Vector3 c; public float r, half; }
        public Wheel[] wheels = Array.Empty<Wheel>();
        /// <summary>This car's drawn wheels can be moved (CrashWheels): without that the metal stops at them where they stand.</summary>
        public bool rolls;
        /// <summary>How far each wheel was driven, as last worked out: x and y metres in the box frame (across, along), z its turn about the upright, degrees; null: none.</summary>
        public Vector3[] shoved;
        Wheel[] now = Array.Empty<Wheel>();
        const float ShoveM = 0.12f, ShoveDeg = 11f, ShoveMore = 0.075f, ShoveMoreDeg = 6f;      // (more: from 45 to 55 mph)
        /// <summary>
        /// A HARD HIT INTO THE FRONT DRIVES THE WHEEL BACK (12-29: with the tires standing where they were, 35, 45 and 55 mph into a wall came
        /// to the same nose). From about 33 mph the arms give: up to a hand's breadth back at 45, the wheel behind the struck end more, and its
        /// front edge turns out. A look only: the car's own wheels, its grip and its steering know nothing of it.
        /// </summary>
        Wheel[] Shove(Dent[] dents)
        {
            shoved = null;
            if (!CrashShape.Front || !rolls || wheels.Length < 4) return wheels;
            Wheel[] w = null;
            for (int k = 0; k < dents.Length; k++)
            {
                var f = DentField.Of(dents[k]);
                if (!f.ends || f.tail || f.d <= 0.48f) continue;
                float t = Mathf.Clamp01((f.d - 0.48f) / 0.18f), u = Mathf.Clamp01((f.d - 0.66f) / 0.18f); t = t * t * (3f - 2f * t); u = u * u * (3f - 2f * u);
                for (int i = 0; i < 4; i++)
                {
                    var c = wheels[i].c;
                    if (c.z * f.D.z >= 0f) continue;
                    float on = t * f.Across(new Vector3(c.x, f.P.y, f.P.z));
                    if (on <= 0.02f) continue;
                    if (w == null) { w = (Wheel[])wheels.Clone(); shoved = new Vector3[4]; }
                    // (a blow in the middle: one side gives more all the same, no two arms are alike)
                    float side = Mathf.Abs(f.P.x) > 0.2f ? Mathf.Sign(f.P.x) : f.seed * 3.7f % 1f > 0.5f ? 1f : -1f, more = c.x * side > 0f ? 1f : 0.62f;
                    float go = (ShoveM + ShoveMore * u) * on * more;
                    if (go <= Mathf.Abs(shoved[i].y)) continue;
                    shoved[i] = new Vector3(0f, Mathf.Sign(f.D.z) * go, Mathf.Sign(c.x) * (ShoveDeg + ShoveMoreDeg * u) * on * more * more);
                    w[i].c = c + new Vector3(0f, 0f, shoved[i].y);
                }
            }
            return w ?? wheels;
        }

        /// <summary>THE DRIVEN BACK TIRE TAKES THE EDGE BEHIND IT ALONG (12-29: at 45 and 55 mph it stood inside the wing's rear foot and the sill,
        /// up to a quarter of its rim gone behind straight metal). What stands behind the tread is pressed together, its fold out: over a foot
        /// at most, three times what it is pressed, so that a door is left alone.</summary>
        Vector3 Yields(Wheel[] W, Vector3 x, float gone)
        {
            for (int i = 0; i < W.Length; i++)
            {
                var w = W[i]; float go = Mathf.Abs(shoved[i].y);
                if (go < 0.03f || x.x * w.c.x <= 0f) continue;
                float s = Mathf.Sign(x.x), way = Mathf.Sign(shoved[i].y), tread = 1.02f * w.r, up = Mathf.Abs(x.y - w.c.y) / tread;
                float on = Mathf.Clamp01((x.x * s - Mathf.Abs(w.c.x) + w.half - 0.02f) / 0.08f) * Mathf.Clamp01((1f - up) / 0.3f);
                if (on <= 0f) continue;
                on = on * on * (3f - 2f * on);
                float gap = way * (x.z - w.c.z) - tread * Mathf.Sqrt(1f - up * up), least = RoomAt(i, (x.y - w.c.y) / tread) - go - 0.01f, span = Mathf.Clamp(-3f * least, 0.10f, 0.30f);
                if (least >= 0f || gap < -go - 0.02f || gap >= span) continue;
                float to = span * (gap - least) / (span - least), t = Mathf.Clamp01(to / span);
                float push = to - gap, more = push - Mathf.Max(0f, way * gone);      // (what the crash itself moved it counts: no further than the tire asks)
                return more <= 0f ? Vector3.zero : new Vector3(s * on * 0.3f * -least * (more / push) * (t < 0.35f ? t / 0.35f : (1f - t) / 0.65f), 0f, way * on * more);
            }
            return Vector3.zero;
        }

        /// <summary>How far behind each driven back tire this car's own metal begins, as the car stood: in eight heights, the arch is no circle;
        /// its outer skin only, the dark well inside it stands nearer.</summary>
        void Room(Vector3[] X, int n)
        {
            for (int i = 0; i < wheels.Length && i < 4; i++)
            {
                for (int b = 0; b < RoomN; b++) { room[i * RoomN + b] = 9f; wide[b] = 0f; }
                if (Mathf.Abs(shoved[i].y) < 0.03f) continue;
                var w = wheels[i]; float s = Mathf.Sign(w.c.x), way = Mathf.Sign(shoved[i].y), tread = 1.02f * w.r, from = Mathf.Abs(w.c.x) + 0.5f * w.half;
                for (int turn = 0; turn < 2; turn++) for (int k = 0; k < n; k++)
                {
                    float dy = X[k].y - w.c.y, dz = way * (X[k].z - w.c.z);
                    if (X[k].x * s < from || dz <= 0f || dz > tread + 0.30f || Mathf.Abs(dy) >= tread) continue;
                    float gap = dz - Mathf.Sqrt(tread * tread - dy * dy); int b = Mathf.Clamp((int)((dy / tread + 1f) * 0.5f * RoomN), 0, RoomN - 1);
                    if (gap < -0.01f) continue;
                    if (turn == 0) wide[b] = Mathf.Max(wide[b], X[k].x * s);
                    else if (X[k].x * s > wide[b] - 0.035f && gap < room[i * RoomN + b]) room[i * RoomN + b] = gap;
                }
                for (int b = 1; b < RoomN; b++) if (room[i * RoomN + b] > 8f) room[i * RoomN + b] = room[i * RoomN + b - 1];
                for (int b = RoomN - 2; b >= 0; b--) if (room[i * RoomN + b] > 8f) room[i * RoomN + b] = room[i * RoomN + b + 1];
            }
        }
        const int RoomN = 8;
        readonly float[] room = new float[4 * RoomN], wide = new float[RoomN];
        float RoomAt(int i, float up)
        {
            float at = Mathf.Clamp((up + 1f) * 0.5f * RoomN - 0.5f, 0f, RoomN - 1.001f); int b = (int)at;
            return Mathf.Lerp(room[i * RoomN + b], room[i * RoomN + b + 1], at - b);
        }

        /// <summary>
        /// THE WHEELS STOP THE METAL (coordinator, 12-25: a car crushed from the side had its wheels standing out of the doors).
        /// Tyre, hub and suspension are the hardest thing in a car's side: the skin over a tyre goes in no further than the
        /// tyre's face, the arch round it a little, and a tyre's width and a bit away the door gives as before. What a nose's
        /// crush pushes back into a wheel piles up in front of its tread.
        /// </summary>
        static Vector3 Hold(Wheel[] W, Vector3 x, Vector3 m)
        {
            for (int i = 0; i < W.Length; i++)
            {
                var w = W[i];
                if (x.x * w.c.x <= 0f) continue;
                float s = Mathf.Sign(x.x), cx = Mathf.Abs(w.c.x), inner = cx - w.half, outer = cx + w.half, ax = x.x * s;
                float hold = Mathf.Clamp01((ax - inner + 0.03f) / 0.10f);
                if (hold <= 0f) continue;
                float r0 = Mathf.Sqrt((x.y - w.c.y) * (x.y - w.c.y) + (x.z - w.c.z) * (x.z - w.c.z));
                if (r0 > 2.6f * w.r) continue;
                Vector3 q = x + m;
                float far = Mathf.Clamp01((r0 / w.r - 1.05f) / 1.55f);
                float least = Mathf.Min(ax, outer + 0.012f) - 0.62f * far * far * (3f - 2f * far);
                // (metal draped over a tyre, no edge where it begins to hold)
                const float soft = 0.09f;
                float to = q.x * s, h = Mathf.Clamp01(0.5f + 0.5f * (to - least) / soft);
                float held = Mathf.Min(Mathf.Lerp(least, to, h) + soft * h * (1f - h), Mathf.Max(ax, to));
                q.x = s * Mathf.Lerp(to, held, hold * hold * (3f - 2f * hold));
                float tread = 1.05f * w.r, qy = q.y - w.c.y, qz = q.z - w.c.z, r1 = Mathf.Sqrt(qy * qy + qz * qz);
                // (and keeps a part of its own width there: all of it on the tread's own circle was a bundle of splinters)
                float stop = r0 < tread ? r0 : tread + 0.4f * Mathf.Min(r0 - tread, 0.25f);
                if (q.x * s < outer + 0.08f && r1 < stop && r1 > 1e-4f)
                {
                    // over the tyre it rides up on it, ahead of it it stays ahead (pushed out from the hub, a low bar bent into the road)
                    float k = Mathf.Clamp01(qy / (0.7f * tread)), uy = qy / r1 * k, uz = Mathf.Lerp(Mathf.Sign(x.z - w.c.z), qz / r1, k), uu = uy * uy + uz * uz, b = qy * uy + qz * uz;
                    float go = uu > 1e-3f ? (Mathf.Sqrt(Mathf.Max(0f, b * b - uu * (r1 * r1 - stop * stop))) - b) / uu : 0f;
                    go *= hold * hold * (3f - 2f * hold);
                    q.y += uy * go; q.z += uz * go;
                }
                m = q - x;
            }
            return m;
        }

        /// <summary>The stiff pieces of the tail go where the skin round them went (<see cref="CrashSource.ride"/>): the flat that lies
        /// best through it, a hair in front.</summary>
        Vector4[] rideQ;      // (a turn from one direction to another: their cross product, 1 / (1 + their dot product))
        void Ride(CrashSource s, Vector3[] stiffMove, Vector3[] stiffEnd, Matrix4x4 toBox)
        {
            if (rideA == null || rideA.Length < s.ride.Length) { rideA = new Vector3[s.ride.Length]; rideS = new Vector2[s.ride.Length]; rideQ = new Vector4[s.ride.Length]; rides = new bool[s.ride.Length]; }
            bool any = false;
            for (int c = 0; c < s.ride.Length; c++)
            {
                rides[c] = false;
                var l = s.ride[c]; if (l == null) continue;
                Vector3 at = (s.lampLo[c] + s.lampHi[c]) * 0.5f, sum = Vector3.zero; float W0 = 0f; int on = 0;
                double xx = 0, xy = 0, yy = 0, xz = 0, yz = 0, mx = 0, my = 0;
                foreach (int i in l)
                {
                    float dx = s.wpos[i].x - at.x, dy = s.wpos[i].y - at.y, w = 1f / (dx * dx + dy * dy + 0.004f); Vector3 u = wnew[i] - s.wpos[i];
                    if (moved[i]) on++;
                    W0 += w; sum += u * w; mx += w * dx; my += w * dy; xx += w * dx * dx; xy += w * dx * dy; yy += w * dy * dy; xz += w * dx * u.z; yz += w * dy * u.z;
                }
                if (on == 0) continue;
                sum /= W0; mx /= W0; my /= W0;
                xx = xx / W0 - mx * mx + 1e-4; yy = yy / W0 - my * my + 1e-4; xy = xy / W0 - mx * my; xz = xz / W0 - mx * sum.z; yz = yz / W0 - my * sum.z;
                double det = xx * yy - xy * xy; float bx = 0f, by = 0f;
                if (det > 1e-10) { bx = Mathf.Clamp((float)((xz * yy - yz * xy) / det), -0.6f, 0.6f); by = Mathf.Clamp((float)((yz * xx - xz * xy) / det), -0.6f, 0.6f); }
                sum.z += -bx * (float)mx - by * (float)my;
                // (where the panel under it is folded it stands off as far as the fold does, or the metal comes through the plate)
                float o = at.z > s.bounds.center.z ? 1f : -1f, off = 0f;
                for (int k = 0; k < l.Length; k++)
                {
                    int i = l[k]; float px = s.wpos[i].x, py = s.wpos[i].y;
                    if (px < s.lampLo[c].x - 0.05f || px > s.lampHi[c].x + 0.05f || py < s.lampLo[c].y - 0.05f || py > s.lampHi[c].y + 0.05f) continue;
                    // (only as far as that metal would come through it: the floor of the bumper's mouth, a hand behind the S14's
                    // vanes, went in less than the lips did, and they stood 6 cm out of it)
                    float free = o * (s.rideFace[c][k] - s.wpos[i].z); if (free < -0.005f) continue;
                    off = Mathf.Max(off, o * (wnew[i].z - s.wpos[i].z - sum.z - bx * (px - at.x) - by * (py - at.y)) - Mathf.Max(0f, free));
                }
                sum.z += o * (0.005f + Mathf.Min(off, s.lens[c] ? 0.12f : 0.06f));
                rideA[c] = sum; rideS[c] = new Vector2(bx, by); rides[c] = true; any = true;
                stiffMove[c] = stiffEnd[c] = toBox.MultiplyVector(sum);
            }
            // (a marker on the bumper's side: where its spot on the skin went, turned as the metal there turned, in one stiff piece)
            for (int c = 0; c < s.flank.Length; c++)
            {
                var l = s.flank[c]; if (l == null || !moved[l[0]] && !moved[l[1]] && !moved[l[2]]) continue;
                Vector3 a = wnew[l[0]], b = wnew[l[1]], d = wnew[l[2]], w = s.flankAt[c], a0 = s.wpos[l[0]], b0 = s.wpos[l[1]], d0 = s.wpos[l[2]];
                Vector3 n0 = Vector3.Cross(b0 - a0, d0 - a0).normalized, n1 = Vector3.Cross(b - a, d - a).normalized;
                rideA[c] = a * w.x + b * w.y + d * w.z - (a0 * w.x + b0 * w.y + d0 * w.z);
                if (n1 == Vector3.zero) n1 = n0;
                if (Vector3.Dot(n0, n1) < 0.64f) n1 = (n0 + n1).normalized;      // (crumpled metal: half the way)
                Vector3 k = Vector3.Cross(n0, n1); rideQ[c] = new Vector4(k.x, k.y, k.z, 1f / Mathf.Max(1f + Vector3.Dot(n0, n1), 0.2f));
                // (and not over the edge of the arch: its end goes no nearer to the wheel than the metal under that end did; it slides back along itself)
                l = s.flankEnd[c];
                if (l != null)
                {
                    w = s.flankEndAt[c]; float to = s.lampLo[c].z + s.lampHi[c].z < 2f * s.bounds.center.z ? 1f : -1f, half = (s.lampHi[c].z - s.lampLo[c].z) * 0.5f;
                    Vector3 v = new Vector3(0f, 0f, to * half), kv = Vector3.Cross(k, v), now = v + kv + Vector3.Cross(k, kv) * rideQ[c].w;
                    float metal = (wnew[l[0]].z - s.wpos[l[0]].z) * w.x + (wnew[l[1]].z - s.wpos[l[1]].z) * w.y + (wnew[l[2]].z - s.wpos[l[2]].z) * w.z;
                    float over = to * (rideA[c].z + now.z - v.z - metal);
                    if (over > 0f) rideA[c] -= now / half * Mathf.Min(over / Mathf.Max(Mathf.Abs(now.z) / half, 0.5f), 0.10f);
                }
                rides[c] = true; any = true;
                stiffMove[c] = stiffEnd[c] = toBox.MultiplyVector(rideA[c]);
            }
            if (!any) return;
            for (int i = 0; i < s.wpos.Length; i++)
            {
                int c = s.wcomp[i]; if (!rides[c]) continue;
                Vector3 at = (s.lampLo[c] + s.lampHi[c]) * 0.5f, m = rideA[c];
                if (s.flank[c] != null) { Vector3 v = s.wpos[i] - at, k = rideQ[c], kv = Vector3.Cross(k, v); wnew[i] = at + m + v + kv + Vector3.Cross(k, kv) * rideQ[c].w; moved[i] = true; continue; }
                if (TautOn)
                {
                    // (turned onto that flat; sheared onto it, a plate on a steep one grew by a sixth)
                    Vector3 v = s.wpos[i] - at, k = new Vector3(rideS[c].y, -rideS[c].x, 0f), kv; float w = Mathf.Sqrt(1f + k.sqrMagnitude); k /= w; kv = Vector3.Cross(k, v);
                    wnew[i] = at + m + v + kv + Vector3.Cross(k, kv) / (1f + 1f / w); moved[i] = true; continue;
                }
                m.z += rideS[c].x * (s.wpos[i].x - at.x) + rideS[c].y * (s.wpos[i].y - at.y);
                wnew[i] = s.wpos[i] + m; moved[i] = true;
            }
        }
        Vector3[] rideA; Vector2[] rideS; bool[] rides;

        /// <summary>
        /// A CHROME BUMPER STAYS IN FRONT OF THE NOSE (12-26, the long-nosed coupe of '71: bar and nose were both pressed flat before
        /// the tyre, a centimetre apart, and the paint came through the chrome in patches). It does not get thinner: where the skin
        /// behind it would come through, the bar's whole section there stands out as far as it takes, evened along the bar.
        /// </summary>
        void Bars(CrashSource s)
        {
            const float G = 0.025f, Clear = 0.03f, Most = 0.14f; const int NX = 84, NY = 52, Even = 5;
            if (skinWas == null) { skinWas = new float[NX * NY]; skinNow = new float[NX * NY]; }
            for (int i = 0; i < skinWas.Length; i++) skinWas[i] = skinNow[i] = float.MaxValue;
            float zEnd = s.bounds.min.z + 0.80f; var T = s.tris; var W = s.weld;
            int At(float x, float y) { int a = Mathf.FloorToInt(x / G + NX * 0.5f), b = Mathf.FloorToInt(y / G); return a < 1 || b < 1 || a >= NX - 1 || b >= NY - 1 ? -1 : a + NX * b; }
            for (int i = 0; i + 2 < T.Length; i += 3)
            {
                int a = W[T[i]], b = W[T[i + 1]], c = W[T[i + 2]], o = s.wcomp[a];
                if (s.bar[o] || s.lens[o] || s.stiff[o] || s.inner != null && s.inner[o] || s.well != null && s.well[a]) continue;
                Vector3 pa = s.wpos[a], pb = s.wpos[b], pc = s.wpos[c];
                if (Mathf.Min(pa.z, Mathf.Min(pb.z, pc.z)) > zEnd) continue;
                Vector3 qa = wnew[a], qb = wnew[b], qc = wnew[c];
                int n = Mathf.Clamp(Mathf.CeilToInt(Mathf.Sqrt(Mathf.Max((pa - pb).sqrMagnitude, Mathf.Max((pb - pc).sqrMagnitude, (pc - pa).sqrMagnitude))) / (0.8f * G)), 1, 16);
                for (int u = 0; u <= n; u++)
                    for (int v = 0; v <= n - u; v++)
                    {
                        float fu = (float)u / n, fv = (float)v / n;
                        Vector3 p = pa + (pb - pa) * fu + (pc - pa) * fv, q = qa + (qb - qa) * fu + (qc - qa) * fv;
                        int k = At(p.x, p.y); if (k >= 0 && p.z < skinWas[k]) skinWas[k] = p.z;
                        k = At(q.x, q.y); if (k >= 0 && q.z < skinNow[k]) skinNow[k] = q.z;
                    }
            }
            var face = new float[NX * NY]; for (int k = 0; k < face.Length; k++) face[k] = float.MaxValue;
            for (int i = 0; i < s.wpos.Length; i++) if (s.bar[s.wcomp[i]]) { int k = At(s.wpos[i].x, s.wpos[i].y); if (k >= 0) face[k] = Mathf.Min(face[k], s.wpos[i].z); }
            var ask = new float[NX]; bool any = false; int under = 0;
            // (a bar that the body's skin laps over between its ends is set INTO the nose, the '73 hardtop's with its turn signals: no bar of ours)
            for (int i = 0; i < s.wpos.Length; i++)
            {
                if (!s.bar[s.wcomp[i]]) continue;
                int k = At(s.wpos[i].x, s.wpos[i].y); if (k < 0 || s.wpos[i].z > face[k] + 0.004f || Mathf.Abs(s.wpos[i].x) > 0.40f * (s.lampHi[s.wcomp[i]].x - s.lampLo[s.wcomp[i]].x)) continue;
                if (skinWas[k] < s.wpos[i].z - 0.002f) under++;
            }
            if (under > 3) { s.bar = null; return; }
            for (int i = 0; i < s.wpos.Length; i++)
            {
                if (!s.bar[s.wcomp[i]] || !moved[i]) continue;
                Vector3 p = s.wpos[i], q = wnew[i]; int k = At(p.x, p.y), m = At(q.x, q.y); if (k < 0 || m < 0) continue;
                float was = float.MaxValue, now = float.MaxValue;
                for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++) { was = Mathf.Min(was, skinWas[k + x + NX * y]); now = Mathf.Min(now, skinNow[m + x + NX * y]); }
                if (was > 1e6f || now > 1e6f) continue;
                if (p.z > was + 0.02f) continue;
                float by = q.z + Mathf.Min(was - p.z, Clear) - now; int at = m % NX;
                if (by > ask[at]) { ask[at] = Mathf.Min(by, Most); any = true; }
            }
            if (!any) return;
            float Out(float at)
            {
                float x = at / G + NX * 0.5f - 0.5f, by = 0f; int m = Mathf.RoundToInt(x);
                for (int k = Mathf.Max(0, m - Even); k <= Mathf.Min(NX - 1, m + Even); k++) by = Mathf.Max(by, ask[k] * Mathf.Clamp01(1.2f - Mathf.Abs(k - x) / Even));
                return by;
            }
            // (and what is mounted on it goes with it, each piece as one: its lamps, its rubber horns)
            var goes = new float[s.stiff.Length]; var x0 = new float[goes.Length]; var many = new int[goes.Length];
            for (int c = 0; c < goes.Length; c++)
                for (int b = 0; b < goes.Length && !s.bar[c] && s.lampHi[c].x - s.lampLo[c].x < 0.5f; b++)
                    if (s.bar[b] && s.lampLo[c].x > s.lampLo[b].x - 0.02f && s.lampHi[c].x < s.lampHi[b].x + 0.02f && s.lampLo[c].y > s.lampLo[b].y - 0.04f && s.lampHi[c].y < s.lampHi[b].y + 0.04f
                        && s.lampLo[c].z > s.lampLo[b].z - 0.08f && s.lampHi[c].z < s.lampHi[b].z + 0.02f) { goes[c] = 1f; break; }
            for (int i = 0; i < s.wpos.Length; i++) { int c = s.wcomp[i]; if (goes[c] > 0f) { x0[c] += wnew[i].x; many[c]++; } }
            for (int c = 0; c < goes.Length; c++) if (many[c] > 0) goes[c] = Out(x0[c] / many[c]);
            for (int i = 0; i < s.wpos.Length; i++)
            {
                int c = s.wcomp[i]; float by = !s.bar[c] ? goes[c] : moved[i] ? Out(wnew[i].x) : 0f;
                if (by > 0f) { wnew[i].z -= by; moved[i] = true; }
            }
        }

        /// <summary>
        /// WHAT ONLY THE OPEN CAR HAS STAYS BEHIND ITS NOSE (12-25, the Sileighty: the side plates of the bumper's box and the lamp
        /// buckets went back by their own middle, the skin in front of them further, and they stood in the white nose as black
        /// blades). Two maps of the nose's skin seen from ahead, before and after; a shell that stood behind it goes back until it does.
        /// </summary>
        /// <param name="hid">The shells that must not show: the open body's insides, or a second hull inside the first.</param>
        void Behind(CrashSource s, bool[] hid, float S = 1f)
        {
            const float G = 0.025f, Air = 0.012f; const int NX = 84, NY = 52;
            if (S < 0f)     // (a tail that nothing touched costs no map)
            {
                bool touched = false; float zTail = s.bounds.max.z - 0.80f;
                for (int i = 0; i < s.wpos.Length && !touched; i++) touched = moved[i] && s.wpos[i].z > zTail;
                if (!touched) return;
            }
            if (skinNow == null) { skinNow = new float[NX * NY]; this.skinWas = new float[NX * NY]; }
            for (int i = 0; i < skinNow.Length; i++) skinNow[i] = float.MaxValue;
            float zEnd = (S > 0f ? s.bounds.min.z : -s.bounds.max.z) + 0.80f; var T = s.tris; var W = s.weld; bool any = false;
            bool Hid(int w) => hid != null && hid[s.wcomp[w]] || s.well != null && s.well[w];
            int At(float x, float y) { int a = Mathf.FloorToInt(x / G + NX * 0.5f), b = Mathf.FloorToInt(y / G); return a < 0 || b < 0 || a >= NX || b >= NY ? -1 : a + NX * b; }
            // (the car as it was made is the same at every hit: its map, and which triangles are in it, are kept with the shell, 12-29)
            var map = s.maps[S > 0f ? 0 : 1];
            if (map == null || map.hid != hid)
            {
                var was = new float[NX * NY]; for (int i = 0; i < was.Length; i++) was[i] = float.MaxValue;
                var list = new List<int>(); var cuts = new List<byte>();
                for (int i = 0; i + 2 < T.Length; i += 3)
                {
                    int a = W[T[i]], b = W[T[i + 1]], c = W[T[i + 2]], o = s.wcomp[a];
                    if (Hid(a) || Hid(b) || Hid(c) || s.lens[o] || s.stiff[o] || S < 0f && s.inner != null && s.inner[o]) continue;
                    Vector3 pa = s.wpos[a], pb = s.wpos[b], pc = s.wpos[c];
                    if (Mathf.Min(S * pa.z, Mathf.Min(S * pb.z, S * pc.z)) > zEnd) continue;
                    int n = Mathf.Clamp(Mathf.CeilToInt(Mathf.Sqrt(Mathf.Max((pa - pb).sqrMagnitude, Mathf.Max((pb - pc).sqrMagnitude, (pc - pa).sqrMagnitude))) / (0.8f * G)), 1, 16);
                    list.Add(i); cuts.Add((byte)n);
                    for (int u = 0; u <= n; u++)
                        for (int v = 0; v <= n - u; v++)
                        {
                            Vector3 p = pa + (pb - pa) * ((float)u / n) + (pc - pa) * ((float)v / n);
                            int k = At(p.x, p.y); if (k >= 0 && S * p.z < was[k]) was[k] = S * p.z;
                        }
                }
                map = new CrashSource.SkinMap { hid = hid, was = was, tri = list.ToArray(), cut = cuts.ToArray() };
                System.Threading.Thread.MemoryBarrier(); s.maps[S > 0f ? 0 : 1] = map;
            }
            // (a name of its own on purpose: Bars writes in the field of that name, and this map is the shell's)
            var skinWas = map.was;
            any = CrashFast.Skin(map.tri, map.cut, T, W, wnew, moved, skinNow, NX, NY, S, G);
            if (!any) return;
            float skinDeep = 0f; for (int k = 0; k < skinWas.Length; k++) if (skinWas[k] < 1e6f && skinNow[k] < 1e6f) skinDeep = Mathf.Max(skinDeep, skinNow[k] - skinWas[k]);
            // (how far back a point at this depth has to go so that it is covered as it was; under 0: nothing asks)
            // (12-28: a blow at a corner moves the skin sideways too, and what was behind it with it: what covers a point NOW is over where the
            // point is now, not over where it was: an inside wall was thrust in by ten inches at a spot the skin beside it had come to)
            float NeedsAt(int k, int j, float z) => k < 0 || j < 0 || skinWas[k] > 1e6f || skinNow[j] > 1e6f || z < skinWas[k] - 0.03f ? -1f : skinNow[j] + Air - Mathf.Max(z, skinWas[k] + Air);
            float Needs(float x, float y, float z, float dx, float dy) { int k = At(x, y); return NeedsAt(k, TautOn ? At(x + dx, y + dy) : k, z); }
            Before(s);
            int shells = s.stiff.Length;
            if (needs.Length < shells) { needs = new float[shells]; shellLo = new Vector3[shells]; shellHi = new Vector3[shells]; }
            for (int c = 0; c < shells; c++) { needs[c] = 0f; shellLo[c] = Vector3.one * 1e6f; shellHi[c] = -Vector3.one * 1e6f; }
            void Slope(Dictionary<int, float> asked)
            {
                // (what hangs on such a wall and is not covered itself stays: the wall goes in from there no steeper than sheet metal can run, or
                // the '97 liftback had a ribbon of paint twenty inches long under its spoiler, 12-29)
                if (asked != null)
                {
                    const float Steep = 0.6f; var near = new List<int>();
                    for (int i = 0; i + 2 < T.Length; i += 3) if (asked.ContainsKey(W[T[i]]) || asked.ContainsKey(W[T[i + 1]]) || asked.ContainsKey(W[T[i + 2]])) near.Add(i);
                    bool more = true;
                    for (int pass = 0; pass < 60 && more; pass++)
                    {
                        more = false;
                        foreach (int i in near)
                            for (int e = 0; e < 3; e++)
                            {
                                int a = W[T[i + e]], b = W[T[i + (e + 1) % 3]]; asked.TryGetValue(a, out float ga); asked.TryGetValue(b, out float gb); if (ga < gb) { int o = a; a = b; b = o; float g = ga; ga = gb; gb = g; }
                                float to = gb + Steep * (s.wpos[a] - s.wpos[b]).magnitude; if (ga > to + 0.001f) { asked[a] = to; more = true; }
                            }
                    }
                    foreach (var q in asked) { wnew[q.Key].z += S * q.Value; moved[q.Key] = true; }
                }
            }
            if (S < 0f)
            {
                Dictionary<int, float> asked = null;
                // (the tail, 12-26, the Miata: the body's own wall behind the bumper stood in the red skin as a black block, the bumper had
                // bowed in further than the wall. Whatever looks to the rear and was covered all round is covered again)
                for (int i = 0; i < s.wpos.Length; i++)
                {
                    int c = s.wcomp[i]; Vector3 p = s.wpos[i];
                    if (-p.z > zEnd || s.wnrm[i].z < 0.5f || s.stiff[c] || s.lens[c] || s.trunk[i] != 0 || s.parentOf[i] != -1 || s.inner != null && s.inner[c]) continue;
                    float ask = 0f; bool all = true;
                    for (int y = -1; y <= 1 && all; y++)
                        for (int x = -1; x <= 1 && all; x++)
                        {
                            int k = At(p.x + x * G, p.y + y * G);
                            all = k >= 0 && skinWas[k] < 1e6f && -p.z > skinWas[k] + 0.025f;
                            if (all) ask = Mathf.Max(ask, Needs(p.x + x * G, p.y + y * G, -p.z, wnew[i].x - p.x, wnew[i].y - p.y));
                        }
                    float by = Mathf.Min(ask, 0.75f) - (p.z - wnew[i].z);
                    if (all && by > 0f) { if (asked == null) asked = new Dictionary<int, float>(); asked[i] = by; }
                }
                // (the dark flange behind the cover's edge: at a deep corner it lay a millimetre behind the paint, and stood in it as black flecks)
                if (s.flanges != null)
                    foreach (int i in s.flanges)
                    {
                        float clear = 0.03f, ask = -1f; Vector3 p = wnew[i], r = s.wpos[i];
                        // (as far behind it as on the straight car, an inch at most; one that nothing covered there is left alone)
                        for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++) { int k = At(r.x + x * G, r.y + y * G); if (k >= 0 && skinWas[k] < 1e6f) clear = Mathf.Min(clear, -r.z - skinWas[k]); }
                        if (clear <= 0.004f) continue;
                        for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++) { int k = At(p.x + x * G, p.y + y * G); if (k >= 0 && skinNow[k] < 1e6f) ask = Mathf.Max(ask, skinNow[k] + clear + p.z); }
                        if (ask > 0f && ask < 0.5f) { wnew[i].z -= ask; moved[i] = true; }
                    }
                Slope(asked);
                Whole(s);
                return;
            }
            // (the front, 12-29: the wall round a pop-up lamp's opening stands an inch behind the bumper's skin, and at 45 mph it stood in the paint as
            // dark splinters. What the skin covered all round it covers again; not the bonnet, whose folds go over it, and nothing hidden, which is next)
            if (TautOn && skinDeep > 0.03f)
            {
                // (only what stands close behind it, and not far: a wing's own skin further back is seen from the side, and it was drawn out)
                const float Near = 0.16f, Far = 0.14f;
                Dictionary<int, float> asked = null;
                for (int i = 0; i < s.wpos.Length; i++)
                {
                    int c = s.wcomp[i]; Vector3 p = s.wpos[i];
                    if (p.z > zEnd || Hid(i) || s.stiff[c] || s.lens[c] || s.part[i] == 1 || s.part[i] == 3 || s.parentOf[i] != -1 || s.taut != null && s.taut.unitOf[i] >= 0) continue;
                    if (Needs(p.x, p.y, p.z, wnew[i].x - p.x, wnew[i].y - p.y) <= wnew[i].z - p.z) continue;
                    float ask = 0f; bool all = true;
                    for (int y = -1; y <= 1 && all; y++)
                        for (int x = -1; x <= 1 && all; x++)
                        {
                            int k = At(p.x + x * G, p.y + y * G);
                            all = k >= 0 && skinWas[k] < 1e6f && p.z > skinWas[k] + 0.02f && p.z < skinWas[k] + Near;
                            if (all) ask = Mathf.Max(ask, Needs(p.x + x * G, p.y + y * G, p.z, wnew[i].x - p.x, wnew[i].y - p.y));
                        }
                    float by = Mathf.Min(ask, 0.75f) - (wnew[i].z - p.z);
                    if (all && by > 0f) { if (asked == null) asked = new Dictionary<int, float>(); asked[i] = Mathf.Min(by, Far); }
                }
                Slope(asked);
            }
            for (int i = 0; i < s.wpos.Length; i++)
            {
                int c = s.wcomp[i]; if (!Hid(i)) continue;
                Vector3 p = s.wpos[i]; shellLo[c] = Vector3.Min(shellLo[c], p); shellHi[c] = Vector3.Max(shellHi[c], p);
                if (s.stiff[c] || p.z > zEnd || skinDeep <= 0f) continue;
                // (a hand round it: its triangles are long, and their middles cut the skin when only the corners were clear of it)
                float ask = 0f; for (int y = -4; y <= 4; y++) for (int x = -4; x <= 4; x++) ask = Mathf.Max(ask, Needs(p.x + x * G, p.y + y * G, p.z, wnew[i].x - p.x, wnew[i].y - p.y));
                if (ask <= 0f) continue;
                float by = Mathf.Min(ask, 0.75f) - (wnew[i].z - p.z);
                if (by > 0f) { wnew[i].z += by; moved[i] = true; }
            }
            for (int c = 0; c < shells; c++)
            {
                if (hid == null || !hid[c] || !s.stiff[c] || shellLo[c].z > zEnd) continue;
                int x0 = Mathf.FloorToInt(shellLo[c].x / G) - 1, x1 = Mathf.FloorToInt(shellHi[c].x / G) + 1, y0 = Mathf.FloorToInt(shellLo[c].y / G) - 1, y1 = Mathf.FloorToInt(shellHi[c].y / G) + 1;
                Vector3 go = shifts != null && shifts[c] ? Back(box).MultiplyVector(shift[c]) : Vector3.zero;
                for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) needs[c] = Mathf.Max(needs[c], Needs((x + 0.5f) * G, (y + 0.5f) * G, shellLo[c].z, go.x, go.y));
                needs[c] = Mathf.Min(needs[c], 0.75f);
            }
            for (int i = 0; i < s.wpos.Length; i++)
            {
                int c = s.wcomp[i]; if (hid == null || !hid[c] || !s.stiff[c] || needs[c] <= 0f) continue;
                float by = needs[c] - (wnew[i].z - s.wpos[i].z);
                if (by > 0f) { wnew[i].z += by; moved[i] = true; }
            }
            Whole(s);
        }
        float[] after; Matrix4x4 box;
        void Before(CrashSource s)
        {
            if (!TautOn) return;
            if (after == null || after.Length != s.wpos.Length) after = new float[s.wpos.Length];
            for (int i = 0; i < after.Length; i++) after[i] = wnew[i].z;
        }

        /// <summary>A hard piece of the skin that has to go further in to stay covered goes as a whole, by what the point that needs it most needs.</summary>
        void Whole(CrashSource s)
        {
            if (!TautOn || s.taut == null) return;
            var t = s.taut; float More(int i) => wnew[i].z - after[i];
            foreach (var l in t.unit)
            {
                float most = 0f; foreach (int i in l) { float d = More(i); if (Mathf.Abs(d) > Mathf.Abs(most)) most = d; }
                if (most != 0f) foreach (int i in l) { wnew[i].z = after[i] + most; moved[i] = true; }
            }
        }

        /// <summary>The same of a hood that is a part of its own: its ribs and its underside stay under its skin (they cut through at the
        /// folds, dark dashed lines on white paint).</summary>
        void Under(CrashSource s)
        {
            const float G = 0.025f; const int NX = 84, NZ = 72;
            if (lidWas == null) { lidWas = new float[NX * NZ]; lidNow = new float[NX * NZ]; }
            for (int i = 0; i < lidWas.Length; i++) lidWas[i] = lidNow[i] = float.MinValue;
            float z0 = s.bounds.min.z - 0.1f; var T = s.tris; var W = s.weld;
            int At(float x, float z) { int a = Mathf.FloorToInt(x / G + NX * 0.5f), b = Mathf.FloorToInt((z - z0) / G); return a < 0 || b < 0 || a >= NX || b >= NZ ? -1 : a + NX * b; }
            for (int i = 0; i + 2 < T.Length; i += 3)
            {
                int a = W[T[i]], b = W[T[i + 1]], c = W[T[i + 2]];
                if (s.inner[s.wcomp[a]]) continue;
                Vector3 pa = s.wpos[a], pb = s.wpos[b], pc = s.wpos[c], qa = wnew[a], qb = wnew[b], qc = wnew[c];
                int n = Mathf.Clamp(Mathf.CeilToInt(Mathf.Sqrt(Mathf.Max((pa - pb).sqrMagnitude, Mathf.Max((pb - pc).sqrMagnitude, (pc - pa).sqrMagnitude))) / (0.8f * G)), 1, 16);
                for (int u = 0; u <= n; u++)
                    for (int v = 0; v <= n - u; v++)
                    {
                        float fu = (float)u / n, fv = (float)v / n;
                        Vector3 p = pa + (pb - pa) * fu + (pc - pa) * fv, q = qa + (qb - qa) * fu + (qc - qa) * fv;
                        int k = At(p.x, p.z); if (k >= 0 && p.y > lidWas[k]) lidWas[k] = p.y;
                        k = At(q.x, q.z); if (k >= 0 && q.y > lidNow[k]) lidNow[k] = q.y;
                    }
            }
            for (int i = 0; i < s.wpos.Length; i++)
            {
                if (!s.inner[s.wcomp[i]]) continue;
                Vector3 p = s.wpos[i], q = wnew[i]; int k = At(p.x, p.z);
                if (k < 0 || lidWas[k] < -1e6f || p.y > lidWas[k] + 0.03f) continue;
                float gap = Mathf.Clamp(lidWas[k] - p.y, 0.014f, 0.04f), top = float.MaxValue;
                for (int z = -4; z <= 4; z++) for (int x = -3; x <= 3; x++) { k = At(q.x + x * G, q.z + z * G); if (k >= 0 && lidNow[k] > -1e6f) top = Mathf.Min(top, lidNow[k]); }
                if (top < 1e6f && q.y > top - gap) { wnew[i].y = top - gap; moved[i] = true; }
            }
        }
        float[] lidWas, lidNow;
        float[] skinWas, skinNow, needs = Array.Empty<float>(); Vector3[] shellLo = Array.Empty<Vector3>(), shellHi = Array.Empty<Vector3>();

        // ---- the number plate
        const int PX = 9, PY = 5; const float Fore = 0.12f;
        readonly List<int> plateTris = new List<int>();
        readonly float[] plateGap = new float[PX * PY];      // how far behind it the metal lay (9: none)
        readonly int[] plateTri = new int[PX * PY];
        readonly Vector2[] plateW = new Vector2[PX * PY];
        /// <summary>
        /// THE NUMBER PLATE GOES WITH THE METAL RIGHT BEHIND IT (12-26, the first engine pictures of a hit from behind: the R32's plate
        /// hung 6 cm in the air beside its recess). It was laid on the flat through all skin within 21 cm and held clear of all of that:
        /// the rim of the recess took it along and held it out. Now the metal behind the plate itself says where it lies, and it stands
        /// off no less than it did when the car was whole, and no more.
        /// </summary>
        bool Plate(CrashSource s, int i, bool first)
        {
            Vector3 c = ridePoint[i], n = plateOut, r = Vector3.Cross(Vector3.up, n).normalized, u = Vector3.Cross(n, r);
            if (first)
            {
                plateTris.Clear();
                int many = CrashFast.Round(s.tris, s.weld, s.wpos, c, r, u, n, plateSize.x + 0.12f, plateSize.y + 0.12f, Fore, 0.15f, ref this.near);
                for (int j = 0; j < many; j++) if (s.inner == null || !s.inner[s.wcomp[s.weld[s.tris[this.near[j]]]]]) plateTris.Add(this.near[j]);
                Behind(s, s.wpos, c, n, r, u, plateGap, plateTri, plateW);
            }
            // the flat through the moves of the metal behind it
            int on = 0; Vector3 m = Vector3.zero; double xx = 0, xy = 0, yy = 0, xg = 0, yg = 0, mx = 0, my = 0;
            for (int k = 0; k < plateGap.Length; k++)
            {
                if (plateGap[k] > 0.15f || plateGap[k] < -0.04f) continue;      // (a wing or a lip over it is not what it is screwed to)
                int t = plateTri[k]; int a = s.weld[s.tris[t]], b = s.weld[s.tris[t + 1]], d = s.weld[s.tris[t + 2]]; float w1 = plateW[k].x, w2 = plateW[k].y;
                Vector3 g = (wnew[a] - s.wpos[a]) * (1f - w1 - w2) + (wnew[b] - s.wpos[b]) * w1 + (wnew[d] - s.wpos[d]) * w2, e = At(k, r, u);
                float x = Vector3.Dot(e, r), y = Vector3.Dot(e, u), z = Vector3.Dot(g, n);
                on++; m += g; mx += x; my += y; xx += x * x; xy += x * y; yy += y * y; xg += x * z; yg += y * z;
            }
            if (on < 20) return false;
            m /= on; mx /= on; my /= on; float mn = Vector3.Dot(m, n);
            xx = xx / on - mx * mx + 1e-4; yy = yy / on - my * my + 1e-4; xy = xy / on - mx * my; xg = xg / on - mx * mn; yg = yg / on - my * mn;
            double det = xx * yy - xy * xy; float bx = 0f, by = 0f;
            if (det > 1e-10) { bx = Mathf.Clamp((float)((xg * yy - yg * xy) / det), -0.6f, 0.6f); by = Mathf.Clamp((float)((yg * xx - xg * xy) / det), -0.6f, 0.6f); }
            m -= n * (float)(bx * mx + by * my);
            Vector3 n1 = (n - r * bx - u * by).normalized; Quaternion turn = Turn(n, n1); Vector3 r1 = turn * r, u1 = turn * u;
            // as near to the metal as it was, nowhere nearer
            float to = -9f, near = 9f;
            foreach (float g in plateGap) near = Mathf.Min(near, g);
            near = Mathf.Max(near, 0.004f);
            if (plateNow == null) { plateNow = new float[plateGap.Length]; plateNowTri = new int[plateGap.Length]; plateNowW = new Vector2[plateGap.Length]; }
            Behind(s, wnew, c + m, n1, r1, u1, plateNow, plateNowTri, plateNowW);
            for (int k = 0; k < plateGap.Length; k++) if (plateNow[k] < 1f) to = Mathf.Max(to, Mathf.Min(plateGap[k], near) - plateNow[k]);
            if (to > -1f) m += n1 * to;
            rideMove[i] = m; rideTurn[i] = turn;
            for (int k = 0; k < rideWith.Length && k < rideMove.Length; k++)
                if (rideWith[k]) { rideMove[k] = c + m + turn * (ridePoint[k] - c) - ridePoint[k]; rideTurn[k] = turn; }
            return true;
        }

        Vector3 At(int k, Vector3 r, Vector3 u) => r * ((k % PX - (PX - 1) * 0.5f) / ((PX - 1) * 0.5f) * 0.97f * plateSize.x) + u * ((k / PX - (PY - 1) * 0.5f) / ((PY - 1) * 0.5f) * 0.97f * plateSize.y);

        float[] plateNow; int[] plateNowTri; Vector2[] plateNowW;
        /// <summary>The outermost metal on the lines along n through the plate's points (<see cref="At"/>) round o, up to a hand in front of them: how far
        /// behind them it lies. (Triangle by triangle: asked point by point it was half of all that rides on a shape, 27 ms in the exe, 12-29.)</summary>
        void Behind(CrashSource s, Vector3[] P, Vector3 o, Vector3 n, Vector3 r, Vector3 u, float[] gap, int[] tri, Vector2[] at)
        {
            for (int k = 0; k < gap.Length; k++) { gap[k] = 9f; tri[k] = 0; at[k] = Vector2.zero; }
            float sx = Mathf.Max(1e-4f, 0.97f * plateSize.x / ((PX - 1) * 0.5f)), sy = Mathf.Max(1e-4f, 0.97f * plateSize.y / ((PY - 1) * 0.5f)), hx = (PX - 1) * 0.5f, hy = (PY - 1) * 0.5f;
            foreach (int t in plateTris)
            {
                Vector3 A = P[s.weld[s.tris[t]]] - o, B = P[s.weld[s.tris[t + 1]]] - o, D = P[s.weld[s.tris[t + 2]]] - o;
                float ax = Vector3.Dot(A, r), ay = Vector3.Dot(A, u), bx = Vector3.Dot(B, r), by = Vector3.Dot(B, u), dx = Vector3.Dot(D, r), dy = Vector3.Dot(D, u);
                float ar = (bx - ax) * (dy - ay) - (dx - ax) * (by - ay);
                if (Mathf.Abs(ar) < 1e-9f) continue;
                int x0 = Mathf.Max(0, Mathf.CeilToInt(Mathf.Min(ax, Mathf.Min(bx, dx)) / sx + hx - 0.01f)), x1 = Mathf.Min(PX - 1, Mathf.FloorToInt(Mathf.Max(ax, Mathf.Max(bx, dx)) / sx + hx + 0.01f));
                int y0 = Mathf.Max(0, Mathf.CeilToInt(Mathf.Min(ay, Mathf.Min(by, dy)) / sy + hy - 0.01f)), y1 = Mathf.Min(PY - 1, Mathf.FloorToInt(Mathf.Max(ay, Mathf.Max(by, dy)) / sy + hy + 0.01f));
                if (x0 > x1 || y0 > y1) continue;
                float an = Vector3.Dot(A, n), bn = Vector3.Dot(B, n), dn = Vector3.Dot(D, n);
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float px = (x - hx) * sx - ax, py = (y - hy) * sy - ay, w1 = (px * (dy - ay) - (dx - ax) * py) / ar, w2 = ((bx - ax) * py - px * (by - ay)) / ar;
                        if (w1 < 0f || w2 < 0f || w1 + w2 > 1f) continue;
                        float h = -((1f - w1 - w2) * an + w1 * bn + w2 * dn); int k = y * PX + x;
                        if (h > -Fore && h < gap[k]) { gap[k] = h; tri[k] = t; at[k] = new Vector2(w1, w2); }
                    }
            }
        }

        /// <summary>A quad on the skin: the flat its stiff panel went to, or the best one through the skin under it, clear of all of it.</summary>
        bool Flat(CrashSource s, int i, int w, int c)
        {
            Vector3 p = ridePoint[i], m; float bx = 0f, by = 0f;
            if (!s.stiff[c]) 
            {
                if (Mathf.Abs(s.wnrm[w].z) < 0.6f) return false;      // (on a wing's side it goes with its place)
                float o = Mathf.Sign(s.wnrm[w].z), n = 0f; m = Vector3.zero;
                double xx = 0, xy = 0, yy = 0, xz = 0, yz = 0, mx = 0, my = 0;
                int got = CrashFast.Gather(s.wpos, p, new Vector3(0.21f, 0.12f, 0.10f), ref near);
                for (int j = 0; j < got; j++)
                {
                    int k = near[j];
                    float dx = s.wpos[k].x - p.x, dy = s.wpos[k].y - p.y;
                    if (Mathf.Abs(dx) > 0.21f || Mathf.Abs(dy) > 0.12f || Mathf.Abs(s.wpos[k].z - p.z) > 0.10f || s.wnrm[k].z * o < 0.4f || s.stiff[s.wcomp[k]]) continue;
                    Vector3 u = wnew[k] - s.wpos[k];
                    n += 1f; m += u; mx += dx; my += dy; xx += dx * dx; xy += dx * dy; yy += dy * dy; xz += dx * u.z; yz += dy * u.z;
                }
                if (n < 5f) return false;
                m /= n; mx /= n; my /= n;
                xx = xx / n - mx * mx + 1e-4; yy = yy / n - my * my + 1e-4; xy = xy / n - mx * my; xz = xz / n - mx * m.z; yz = yz / n - my * m.z;
                double det = xx * yy - xy * xy;
                if (det > 1e-10) { bx = Mathf.Clamp((float)((xz * yy - yz * xy) / det), -0.6f, 0.6f); by = Mathf.Clamp((float)((yz * xx - xz * xy) / det), -0.6f, 0.6f); }
                m.z += -bx * (float)mx - by * (float)my;
                float off = 0f;
                for (int j = 0; j < got; j++)
                {
                    int k = near[j];
                    float dx = s.wpos[k].x - p.x, dy = s.wpos[k].y - p.y;
                    if (Mathf.Abs(dx) > 0.21f || Mathf.Abs(dy) > 0.12f || Mathf.Abs(s.wpos[k].z - p.z) > 0.10f || s.wnrm[k].z * o < 0.4f || s.stiff[s.wcomp[k]]) continue;
                    off = Mathf.Max(off, o * (wnew[k].z - s.wpos[k].z - m.z - bx * dx - by * dy));
                }
                m.z += o * (0.003f + Mathf.Min(off, 0.06f));
            }
            else
            {
                Vector3 at = (s.lampLo[c] + s.lampHi[c]) * 0.5f;
                bx = rideS[c].x; by = rideS[c].y; m = rideA[c];
                m.z += bx * (p.x - at.x) + by * (p.y - at.y);
            }
            rideMove[i] = m;
            float side = Mathf.Sign(s.wnrm[w].z);
            rideTurn[i] = Turn(new Vector3(0f, 0f, side), new Vector3(-bx * side, -by * side, side).normalized);
            return true;
        }

        float[] lay, snapT, snapD; int[] snapTo;
        readonly float[] at4 = new float[4];
        /// <summary>
        /// The corners of the mesh nearest to a fold's line go onto it BEFORE it is folded: to where an edge of the sheet crosses it,
        /// so they stay on the sheet (moved straight back they left it, and a sloping bonnet's fold had steps).
        /// A corner on a sheet's rim only moves along the rim.
        /// </summary>
        void Snap(CrashSource s, ref DentField f, Vector3[] X)
        {
            int n = s.foldA.Length, wc = s.wpos.Length;
            if (n == 0) return;
            if (lay == null || lay.Length < wc) { lay = new float[wc]; snapT = new float[wc]; snapD = new float[wc]; snapTo = new int[wc]; }
            for (int i = 0; i < n; i++) { lay[s.foldA[i]] = float.NaN; lay[s.foldB[i]] = float.NaN; }
            crossing.Clear(); if (snapLine.Length < wc) { snapLine = new int[wc]; snapNeed = new int[wc]; }
            for (int kind = 0; kind < 5; kind++)
            {
                if (kind == 3) continue;
                int m = f.Lines(kind, at4);
                if (m == 0) continue;
                for (int i = 0; i < n; i++)
                {
                    int a = s.foldA[i], b = s.foldB[i], pa = f.Kind(s.part[a] == 3 ? 1 : s.part[a], X[a], s.trunk[a]);
                    if (pa != kind || (f.Kind(s.part[b], X[b], s.trunk[b]) == 4) != (kind == 4)) continue;
                    float la = lay[a], lb = lay[b];
                    if (float.IsNaN(la)) { la = lay[a] = f.Lay(X[a], kind); snapTo[a] = -1; snapT[a] = 1f; snapD[a] = 9f; }
                    if (float.IsNaN(lb)) { lb = lay[b] = f.Lay(X[b], kind); snapTo[b] = -1; snapT[b] = 1f; snapD[b] = 9f; }
                    for (int k = 0; k < m; k++)
                    {
                        if ((la - at4[k]) * (lb - at4[k]) >= 0f) continue;
                        float t = (at4[k] - la) / (lb - la); int L = kind * 8 + k; float len = (X[b] - X[a]).magnitude; crossing.Add(new Vector3Int(a, b, L));      // (by the shortest way: along an edge that runs beside the line it went an inch and a half sideways)
                        bool ma = !s.rim[a] || s.foldRim[i], mb = !s.rim[b] || s.foldRim[i];
                        if (ma && (t <= 0.5f || !mb && t < 0.8f)) { if (t * len < snapD[a]) { snapD[a] = t * len; snapT[a] = t; snapTo[a] = b; snapLine[a] = L; } }
                        else if (mb && (t >= 0.5f || !ma && t > 0.2f)) { if ((1f - t) * len < snapD[b]) { snapD[b] = (1f - t) * len; snapT[b] = 1f - t; snapTo[b] = a; snapLine[b] = L; } }
                    }
                }
            }
            Spare(X);
            // (from the rest places, all at once: a corner's neighbour may move as well)
            for (int i = 0; i < n; i++)
                for (int e = 0; e < 2; e++)
                {
                    int a = e == 0 ? s.foldA[i] : s.foldB[i];
                    if (float.IsNaN(lay[a]) || snapTo[a] < 0) continue;
                    rideOn.Add(new KeyValuePair<int, Vector3>(a, X[a] + (X[snapTo[a]] - X[a]) * snapT[a])); snapTo[a] = -1;
                }
            foreach (var q in rideOn) { X[q.Key] = q.Value; slidAt.Add(q.Key); }
            rideOn.Clear();
        }
        /// <summary>How far each corner was moved along its sheet onto a fold (mesh space): the place of the steel it now stands for, and of the paint on it.</summary>
        public Vector3[] slid = Array.Empty<Vector3>(); readonly List<int> slidAt = new List<int>();
        void Slid(CrashSource s, Vector3[] X, Matrix4x4 back)
        {
            // (a hard piece is laid down as it was made: nothing of it stands for another place)
            foreach (int i in slidAt) slid[i] = (s.part[i] & 1) != 0 && !s.stiff[s.wcomp[i]] && (s.taut == null || s.taut.unitOf[i] < 0) ? back.MultiplyPoint3x4(X[i]) - s.wpos[i] : Vector3.zero;
        }
        /// <summary>The picture at such a corner: read off the triangle it is part of.</summary>
        static Vector2 PaintAt(CrashSource s, int i, Vector3 d)
        {
            int t = s.ownTri[i]; if (t < 0) return s.uv[i];
            var T = s.tris; int a = T[t], b = T[t + 1], c = T[t + 2];
            Vector3 p = s.wpos[s.weld[a]], e = s.wpos[s.weld[b]] - p, f = s.wpos[s.weld[c]] - p;
            float ee = Vector3.Dot(e, e), ef = Vector3.Dot(e, f), ff = Vector3.Dot(f, f), de = Vector3.Dot(d, e), df = Vector3.Dot(d, f), det = ee * ff - ef * ef;
            if (det < 0.01f * ee * ff) return s.uv[i];
            return s.uv[i] + (s.uv[b] - s.uv[a]) * ((de * ff - df * ef) / det) + (s.uv[c] - s.uv[a]) * ((df * ee - de * ef) / det);
        }
        readonly List<Vector3Int> crossing = new List<Vector3Int>(); int[] snapLine = Array.Empty<int>(), snapNeed = Array.Empty<int>(); readonly List<KeyValuePair<float, int>> spare = new List<KeyValuePair<float, int>>();
        /// <summary>NO MORE CORNERS THAN THE LINE NEEDS (12-29: with all of them on it whole triangles lay in the line, flat as a hair, and what
        /// was painted on them was drawn out). One whose every way over the line ends in a corner that is on it already stays where it is,
        /// the farthest first.</summary>
        void Spare(Vector3[] X)
        {
            bool On(int i, int L) => snapTo[i] >= 0 && snapLine[i] == L;
            foreach (var e in crossing) snapNeed[e.x] = snapNeed[e.y] = -1;
            spare.Clear();
            foreach (var e in crossing)
            {
                for (int q = 0; q < 2; q++) { int i = q == 0 ? e.x : e.y; if (snapNeed[i] < 0) { snapNeed[i] = 0; if (snapTo[i] >= 0) spare.Add(new KeyValuePair<float, int>(-snapD[i], i)); } }
                bool a = On(e.x, e.z), b = On(e.y, e.z);
                if (a && !b) snapNeed[e.x]++; else if (b && !a) snapNeed[e.y]++;
            }
            spare.Sort((p, q) => { int c = p.Key.CompareTo(q.Key); return c != 0 ? c : p.Value.CompareTo(q.Value); });
            foreach (var p in spare)
            {
                int i = p.Value; if (snapNeed[i] > 0) continue;
                int L = snapLine[i]; snapTo[i] = -1;
                foreach (var e in crossing) if (e.z == L) { if (e.x == i && On(e.y, L)) snapNeed[e.y]++; else if (e.y == i && On(e.x, L)) snapNeed[e.x]++; }
            }
        }
        readonly List<KeyValuePair<int, Vector3>> rideOn = new List<KeyValuePair<int, Vector3>>();

        /// <param name="whole">The closed body, when <paramref name="s"/> is only a piece of it: a blow starts at the car's
        /// skin, not at the panel's, so both sides of a cut bend alike.</param>
        // How far each shading group of the bumper and the nose turned (axis x the tangent of half the angle), and out of how many.
        readonly List<int> along = new List<int>(); Vector3[] evenA = System.Array.Empty<Vector3>(), evenB = System.Array.Empty<Vector3>();
        Vector3[] turn = System.Array.Empty<Vector3>(), turnTo = System.Array.Empty<Vector3>(); int[] turnN = System.Array.Empty<int>(); bool[] dish = System.Array.Empty<bool>();

        /// <summary>A CORNER ALONE DOES NOT FACE ANOTHER WAY (owner's coupe, 12-28: a row of bright diamonds under its third brake light and
        /// rags beside it). Where the model has two rows of corners a centimetre apart the slivers between them swing with every
        /// millimetre, and one corner looked at the sky while all round it looked at the road. Where the places round a corner agree
        /// with each other and it does not agree with them, as it did when the car was new, it faces as they do.</summary>
        void Lone(CrashSource s, bool folds)
        {
            var T = s.tris; var W = s.weld; var S = s.smooth; int n = n1.Length;
            if (sumN.Length != n) { sumN = new Vector3[n]; sum0 = new Vector3[n]; one = new Vector3[n]; numN = new int[n]; may = new bool[n]; }
            Array.Clear(may, 0, n);
            for (int q = 0; q < hitVerts; q++) { int i = hitVert[q]; if (!(folds && !float.IsNaN(foldAt[W[i]])) && s.n0[S[i]] != Vector3.zero) may[S[i]] = true; }
            // (three corners that the pull moves as one block keep the direction the car had when it was new, whatever the panel does round them)
            CrashFast.Block(T, W, S, hitTri, hitTris, groupList, groups, s.taut.nodeOf, s.taut.unitOf, wnew, n1, s.n0, sumN, sum0, may, moved);
            CrashFast.Agree(T, S, hitTri, hitTris, groupList, groups, n1, s.n0, sumN, sum0, one, numN, may);
        }
        Vector3[] sumN = System.Array.Empty<Vector3>(), sum0 = System.Array.Empty<Vector3>(), one = System.Array.Empty<Vector3>(); int[] numN = System.Array.Empty<int>(); bool[] may = System.Array.Empty<bool>();

        /// <summary>
        /// PLASTIC BENDS ROUND. Where a bumper's top is squeezed to a quarter of its length the skin turns within one triangle, and
        /// what each corner made of its own few triangles was a row of teeth in the light, like the edge of a pie (12-25). There a
        /// corner shares how far it turned with its neighbors, twice over. Not the bonnet, and nothing along a fold: steel, hard lines.
        /// (But its front strip, pressed to a third of its length between the edge and the first line: there the Mustang had dark
        /// patches, 12-26.)
        /// </summary>
        /// <summary>A NOSE PUSHED FLAT HAS ONE FACE (12-26, the mid-engined coupe at 25 mph: dark teeth over the grille). Its places turned by
        /// very different amounts - the top edge by 40 degrees, the middle by 10 - and all stand upright now, where a mirror tips from
        /// sky to road within a few degrees. Averaging how far they TURNED mixed the two. Averaged is how they STAND, only among faces that
        /// nearly agree, so the rim of the grille and the lamps' edges stay sharp.</summary>
        void Flat(CrashSource s, bool folds)
        {
            if (!FlatOn) return;
            var T = s.tris; var W = s.weld; var S = s.smooth;
            if (stand.Length != n1.Length) { stand = new Vector3[n1.Length]; standTo = new Vector3[n1.Length]; far = new Vector2[n1.Length]; flat = new bool[n1.Length]; kSum = new float[n1.Length]; }
            Array.Clear(flat, 0, flat.Length);
            bool any = false;
            for (int j = 0; j < hitVerts; j++)
            {
                int i = hitVert[j], w = W[i], g = S[i];
                if (flat[g] || !moved[w] || s.part[w] != 2 && s.part[w] != 4 || line[w] < -1.5f || folds && !float.IsNaN(foldAt[w]) || n1[g].sqrMagnitude < 1e-24f) continue;
                flat[g] = any = true;
            }
            if (!any) return;
            // (far: how much of it a place takes, by how far it turned, 8 to 25 degrees; averaged with its neighbours as well: no step between them)
            for (int j = 0; j < groups; j++) { int g = groupList[j]; stand[g] = n1[g].normalized; far[g] = new Vector2(flat[g] ? Mathf.Clamp01((1f - Vector3.Dot(s.n0[g], stand[g]) - 0.010f) / 0.08f) : 0f, 0f); }
            // (not where a tail's own upper edge is round: lit as its few faces stand, that edge was a saw against the sky, 12-29, the owner's own crash)
            if (s.trunkCut) for (int j = 0, i; j < hitVerts; j++) if (flat[S[i = hitVert[j]]] && s.wpos[W[i]].z > s.trunkLine.bay + 0.20f) far[S[i]].x = Mathf.Min(far[S[i]].x, 1f - Mathf.Clamp01((s.n0[S[i]].y - 0.28f) / 0.22f));
            CrashFast.Stand(T, S, hitTri, hitTris, groupList, groups, stand, standTo, far, kSum, flat);
        }
        /// <summary>PSX_CRASH_FLAT=0: as it was.</summary>
        public static bool FlatOn = System.Environment.GetEnvironmentVariable("PSX_CRASH_FLAT") != "0";
        Vector3[] stand = System.Array.Empty<Vector3>(), standTo = System.Array.Empty<Vector3>(); Vector2[] far = System.Array.Empty<Vector2>(); float[] kSum = System.Array.Empty<float>(); bool[] flat = System.Array.Empty<bool>();

        /// <summary>WHAT THE HIT REACHED (12-29). A hit at 45 mph moves a tenth of the car's points, and its light was worked out for all of them, four
        /// tenths of the time it took. The triangles that touch something moved, the smoothing groups at their corners (inHit), and the triangles
        /// round those: nothing past them can come out other than it was made. PSX_CRASH_REACH=0: all of it, to compare.</summary>
        void Touched(CrashSource s)
        {
            var T = s.tris; var W = s.weld; var S = s.smooth; bool all = !ReachOn;
            if (inHit.Length != s.n0.Length) { inHit = new bool[s.n0.Length]; listed = new bool[s.n0.Length]; groupList = new int[s.n0.Length]; } else { Array.Clear(inHit, 0, inHit.Length); Array.Clear(listed, 0, listed.Length); }
            if (hitTri.Length * 3 < T.Length) hitTri = new int[T.Length / 3 + 1];
            if (hitVert.Length < W.Length) hitVert = new int[W.Length];
            CrashFast.Reach(T, W, S, moved, all, inHit, listed, hitTri, hitVert, groupList, out hitTris, out hitVerts, out groups);
        }
        public static bool ReachOn = System.Environment.GetEnvironmentVariable("PSX_CRASH_REACH") != "0";
        bool[] inHit = System.Array.Empty<bool>(), listed = System.Array.Empty<bool>(), dirty = System.Array.Empty<bool>(); int[] hitTri = System.Array.Empty<int>(), hitVert = System.Array.Empty<int>(), groupList = System.Array.Empty<int>(); int hitTris, hitVerts, groups;

        public static bool HoodEven = System.Environment.GetEnvironmentVariable("PSX_HOODEVEN") != "0";
        void Even(CrashSource s, bool folds)
        {
            var T = s.tris; var W = s.weld; var S = s.smooth;
            if (TautOn) Lone(s, folds);
            Flat(s, folds);
            if (turn.Length != n1.Length) { turn = new Vector3[n1.Length]; turnTo = new Vector3[n1.Length]; turnN = new int[n1.Length]; dish = new bool[n1.Length]; }
            Array.Clear(turnN, 0, turnN.Length); Array.Clear(dish, 0, dish.Length);
            // (and a tail that was struck: its panels stand upright and hold the horizon, a dent of half a degree drew it in rags)
            float strip = 0f; if (fields != null) foreach (var f in fields) strip = Mathf.Max(strip, f.Strip);
            bool back = false; if (s.trunkCut && fields != null) foreach (var f in fields) back |= f.cutLid;
            // (and the bonnet between its folds: the pull leaves a millimetre at every crossing of its lines, a grid of small bumps in the light, 12-29)
            bool lid = TautOn && folds && HoodEven;
            // (and the shallow dish in a door or a wing, line -2: upright as well, and a dark door showed the horizon in steps, 12-25)
            bool Round(int w) => (line[w] < -1.5f || (s.part[w] == 2 || s.part[w] == 4) || (s.part[w] & 1) != 0 && (sAt[w] < strip || lid) || back && s.wpos[w].z > s.trunkLine.bay + 0.20f) && (!folds || float.IsNaN(foldAt[w]));
            bool any = false, side = false;
            for (int j = 0; j < hitVerts; j++)
            {
                int i = hitVert[j], g = S[i];
                if (turnN[g] != 0 || !moved[W[i]] || !Round(W[i]) || s.n0[g] == Vector3.zero) continue;
                float l = n1[g].magnitude; if (l < 1e-12f) continue;
                float cs = Vector3.Dot(s.n0[g], n1[g]) / l;
                if (cs < -0.5f) continue;
                turn[g] = Vector3.Cross(s.n0[g], n1[g]) / (l * (1f + cs)); turnN[g] = 1; any = true;
                if (line[W[i]] < -1.5f || (s.part[W[i]] & 1) != 0 && (sAt[W[i]] < strip || lid)) dish[g] = side = true;
            }
            if (any) CrashFast.Share(T, S, hitTri, hitTris, groupList, groups, turn, turnTo, turnN, dish, back || side ? 5 : 2, back);
        }

        /// <summary>A POP-UP LAMP'S LID GOES UNDER THE EDGE BEHIND IT (12-29: pushed back, its front down, it came to stand 4 cm over the wing and a
        /// step of its corner was seen beside the hood). It keeps its tilt and goes down until its rear edge lies under the body's.</summary>
        void Shut(CrashSource s)
        {
            if (s.lidRear == null) return;
            for (int j = 0; j < s.lidRear.Length; j++)
            {
                var r = s.lidRear[j]; int m = r.Length / 2; if (m < 3 || s.lidTop[j] != j) continue;
                Vector3 Off(int[] p) { Vector3 q = Vector3.zero; for (int k = 0; k < p.Length; k += 2) q += (wnew[p[k]] - s.wpos[p[k]]) - (wnew[p[k + 1]] - s.wpos[p[k + 1]]); return p.Length > 0 ? q / (p.Length / 2) : q; }
                Vector3 d = Off(r); if (d.y < 0.004f || d.y > LidSprung || Mathf.Abs(d.x) > 0.5f * LidSprung || d.z < 0f) continue;
                float down = d.y + 0.005f * Mathf.Clamp01(d.y / 0.02f), side = d.x;
                // (its front a little more, and back as far as the edge before it went: or a corner of it came through the bumper's face there)
                float on = Mathf.Max(0f, -Off(s.lidNose[j]).z), front = 0f, long0 = 9f, rear = -9f; foreach (int i in s.lidAll[j]) { long0 = Mathf.Min(long0, s.wpos[i].z); rear = Mathf.Max(rear, s.wpos[i].z); }
                front = Mathf.Min(LidNose, 0.8f * d.y) / Mathf.Max(rear - long0, 0.1f);
                // (the lamp under it with it: the lid alone went down through the lamp; turned about its rear edge, not sheared)
                Vector3 hinge = Vector3.zero; for (int k = 0; k < r.Length; k += 2) hinge += wnew[r[k]]; hinge /= m;
                float sn = front / Mathf.Sqrt(1f + front * front), cs = Mathf.Sqrt(1f - sn * sn);
                for (int q = 0; q < s.lidAll.Length; q++)
                    if (s.lidTop[q] == j) foreach (int i in s.lidAll[q]) { Vector3 v = wnew[i] - hinge; wnew[i] = hinge + new Vector3(v.x - side, v.y * cs + v.z * sn - down, v.z * cs - v.y * sn + on); moved[i] = true; }
            }
        }

        /// <summary>How much lower its front goes; and from where on it has sprung open and stays so.</summary>
        const float LidNose = 0.03f, LidSprung = 0.05f;

        /// <summary>A FOLD STAYS A LINE (12-29, the hood at 45 mph: the light ended in a row of teeth along its fold). The corners had been
        /// put onto one line, and the pull, which knows them only an inch apart, moved each by a different way. All that lie on a line go the way
        /// of those a hand's breadth beside them.</summary>
        void Straight(CrashSource s, int n)
        {
            creased.Clear();
            for (int i = 0; i < n; i++) if (!float.IsNaN(foldAt[i]) && (s.part[i] & 1) != 0 && s.parentOf[i] == -1 && s.taut.unitOf[i] < 0 && !s.stiff[s.wcomp[i]]) creased.Add(i);
            if (creased.Count < 3) return;
            creased.Sort((a, b) => { int c = foldAt[a].CompareTo(foldAt[b]); if (c == 0) c = (s.part[a] & 1).CompareTo(s.part[b] & 1); if (c == 0) c = s.wpos[a].x.CompareTo(s.wpos[b].x); return c != 0 ? c : a.CompareTo(b); });
            if (even3.Length < creased.Count) even3 = new Vector3[creased.Count + 64];
            for (int from = 0; from < creased.Count;)
            {
                int to = from + 1; float at = foldAt[creased[from]]; int kind = s.part[creased[from]] & 1;
                while (to < creased.Count && foldAt[creased[to]] == at && (s.part[creased[to]] & 1) == kind) to++;
                for (int j = from, lo = from, hi = from; j < to; j++)
                {
                    float x = s.wpos[creased[j]].x, sum = 0f; Vector3 d = Vector3.zero;
                    while (s.wpos[creased[lo]].x < x - FoldHand) lo++;
                    while (hi < to && s.wpos[creased[hi]].x <= x + FoldHand) hi++;
                    for (int k = lo; k < hi; k++)
                    {
                        int i = creased[k]; float w = 1f - Mathf.Abs(s.wpos[i].x - x) / (FoldHand + 0.01f); w *= w;
                        d += (wnew[i] - raw[i]) * w; sum += w;
                    }
                    even3[j] = d / sum;
                }
                from = to;
            }
            var edge = s.Seam();
            for (int from = 0; from < creased.Count;)
            {
                int to = from + 1; float at = foldAt[creased[from]]; int kind = s.part[creased[from]] & 1;
                while (to < creased.Count && foldAt[creased[to]] == at && (s.part[creased[to]] & 1) == kind) to++;
                for (int j = from; j < to; j++)
                {
                    // (but not where the hood ends: what is beside it there goes its own way, and the hair between the two was drawn out)
                    int i = creased[j]; float x = s.wpos[i].x, off = FoldSeam;
                    for (int k = j; k >= from && x - s.wpos[creased[k]].x < off; k--) if (edge[creased[k]]) off = x - s.wpos[creased[k]].x;
                    for (int k = j; k < to && s.wpos[creased[k]].x - x < off; k++) if (edge[creased[k]]) off = s.wpos[creased[k]].x - x;
                    if (off <= 0f) continue;
                    wnew[i] = Vector3.Lerp(wnew[i], raw[i] + even3[j], off / FoldSeam); moved[i] = true;
                }
                from = to;
            }
        }
        const float FoldHand = 0.15f, FoldSeam = 0.08f;
        /// <summary>WHAT LIES A FINGER BESIDE A FOLD GOES WITH IT. The pull knows no two corners nearer to each other than an inch: a hair of paint beside
        /// the line, now that the line is straight, was drawn out to twice its width along the whole hood (12-29). No corner stands farther from
        /// the line than it did in the steel, and a tenth.</summary>
        void Along(CrashSource s)
        {
            for (int from = 0; from < creased.Count;)
            {
                int to = from + 1; float at = foldAt[creased[from]]; int kind = s.part[creased[from]] & 1;
                while (to < creased.Count && foldAt[creased[to]] == at && (s.part[creased[to]] & 1) == kind) to++;
                if (to - from > 1)
                    for (int e = 0; e < s.foldA.Length; e++)
                        for (int q = 0; q < 2; q++)
                        {
                            int i = q == 0 ? s.foldA[e] : s.foldB[e];
                            if (!float.IsNaN(foldAt[i]) || (s.part[i] & 1) != kind || s.parentOf[i] != -1 || s.taut.unitOf[i] >= 0 || s.stiff[s.wcomp[i]] || !moved[i]) continue;
                            Vector3 p = s.wpos[i]; int lo = from, hi = to - 1;
                            if (p.x < s.wpos[creased[lo]].x - FoldBeside || p.x > s.wpos[creased[hi]].x + FoldBeside) continue;
                            while (hi - lo > 1) { int m = (lo + hi) / 2; if (s.wpos[creased[m]].x <= p.x) lo = m; else hi = m; }
                            int a = creased[lo], b = creased[hi]; Vector3 A = s.wpos[a] + slid[a], B = s.wpos[b] + slid[b], d = B - A;
                            if (d.sqrMagnitude > 0.01f || d.sqrMagnitude < 1e-10f) continue;
                            float w = Mathf.Clamp01(Vector3.Dot(p - A, d) / d.sqrMagnitude), rest = (p - A - d * w).magnitude; if (rest > FoldBeside) continue;
                            Vector3 f = Vector3.LerpUnclamped(wnew[a], wnew[b], w), v = wnew[i] - f; float now = v.magnitude, most = 1.1f * rest;
                            if (now > most) wnew[i] = f + v * (most / Mathf.Max(now, 1e-6f));
                        }
                from = to;
            }
        }
        const float FoldBeside = 0.05f;
        /// <summary>A corner put onto a fold leaves long thin faces beside it: none of them gets wider than it is in the steel by more than a third.</summary>
        void Slim(CrashSource s)
        {
            thin.Clear(); var T = s.tris; var W = s.weld;
            for (int k = 0; k + 2 < T.Length; k += 3)
            {
                int a = W[T[k]], b = W[T[k + 1]], c = W[T[k + 2]];
                if ((s.part[a] & s.part[b] & s.part[c] & 1) == 0 || slid[a] == Vector3.zero && slid[b] == Vector3.zero && slid[c] == Vector3.zero) continue;
                thin.Add(new Vector3Int(a, b, c));
            }
            float Free(int i) => float.IsNaN(foldAt[i]) && moved[i] && s.parentOf[i] == -1 && s.taut.unitOf[i] < 0 && !s.stiff[s.wcomp[i]] ? 1f : 0f;
            for (int round = 0; round < 8; round++)
                foreach (var f in thin)
                    for (int q = 0; q < 3; q++)
                    {
                        int v = f[q], a = f[(q + 1) % 3], b = f[(q + 2) % 3]; float mv = Free(v), ma = Free(a), mb = Free(b); if (mv + ma + mb == 0f) continue;
                        Vector3 A = s.wpos[a] + slid[a], e = s.wpos[b] + slid[b] - A, p = s.wpos[v] + slid[v] - A; float l = e.sqrMagnitude; if (l < 1e-8f) continue;
                        float most = 1.33f * (p - e * (Vector3.Dot(p, e) / l)).magnitude + 0.0005f;
                        A = wnew[a]; e = wnew[b] - A; p = wnew[v] - A; l = e.sqrMagnitude; if (l < 1e-8f) continue;
                        float u = Vector3.Dot(p, e) / l; Vector3 d = p - e * u; float now = d.magnitude; if (now <= most) continue;
                        u = Mathf.Clamp01(u); float sum = mv + ma * (1f - u) * (1f - u) + mb * u * u; if (sum < 0.05f) continue;
                        d *= (now - most) / (now * sum); wnew[v] -= d * mv; wnew[a] += d * (ma * (1f - u)); wnew[b] += d * (mb * u);
                    }
        }
        readonly List<Vector3Int> thin = new List<Vector3Int>();
        readonly List<int> creased = new List<int>(); Vector3[] even3 = Array.Empty<Vector3>();

        /// <summary>The skin takes back what steel cannot do (<see cref="CrashTaut"/>), and what is fixed to it comes along.</summary>
        void Taut(CrashSource s, Vector3[] stiffMove, Vector3[] stiffEnd, Vector3[] X, DentField[] F, Matrix4x4 toBox)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            int n = s.wpos.Length;
            if (raw == null || raw.Length != n) { raw = new Vector3[n]; heavy = new float[n]; }
            Array.Copy(wnew, raw, n);
            // (glass and what lies flat against the thing it met give least; the panel between gives)
            for (int i = 0; i < n; i++)
            {
                float h = 0.8f * Mathf.Clamp01(s.calm[i]);
                if (moved[i])
                    for (int k = 0; k < F.Length; k++)
                    {
                        if (F[k].groove) continue;
                        float at = Vector3.Dot(X[i] - F[k].P, F[k].D) - F[k].s0;
                        if (at < 0.5f * F[k].d) h = Mathf.Max(h, 0.6f * F[k].Across(X[i]));
                    }
                heavy[i] = h;
            }
            pull.Slim = 9f;
            if (s.noseCut) for (int k = 0; k < F.Length; k++) if (F[k].ends && !F[k].tail) pull.Slim = Mathf.Min(pull.Slim, 0.02f + 0.3f * F[k].NoseOut);
            pull.Run(s, s.taut, wnew, moved, heavy);
            Straight(s, n);
            Shut(s);
            Matrix4x4 back = Back(toBox);
            for (int i = 0; i < n; i++)
            {
                int p = s.parentOf[i];
                if (p >= 0) { wnew[i] = s.wpos[i] + (wnew[p] - s.wpos[p]); moved[i] = moved[p]; }
                else if (p <= -2) { Vector3 d = wnew[-2 - p] - raw[-2 - p]; if (s.trunk[-2 - p] == 1) d.y = 0f;      // (a lid the pull lets down does not press the box under it down, 12-28: one saw the road through its corner)
                    if (d.sqrMagnitude > 1e-10f) { wnew[i] += d; moved[i] = true; } }
            }
            // a loose lamp, a mirror, a badge: one piece, where the skin that holds it went
            if (shift == null || shift.Length < s.stiff.Length) { shift = new Vector3[s.stiff.Length]; tilt = new Quaternion[s.stiff.Length]; shifts = new bool[s.stiff.Length]; }
            for (int c = 0; c < s.stiff.Length; c++)
            {
                shifts[c] = false; tilt[c] = Quaternion.identity; shift[c] = Vector3.zero;
                if (!s.stiff[c]) continue;
                var h = s.taut.held[c]; Vector3 d = Vector3.zero;
                if (h != null) { foreach (int i in h) d += wnew[i] - raw[i]; d /= h.Length; }
                if (s.wide[c] > 0f)
                {
                    // (moved by its two ends it was drawn out between them: the way from one to the other keeps its length and turns)
                    Vector3 r = toBox.MultiplyVector(new Vector3(2f * s.wide[c], 0f, 2f * s.wide[c] * s.slope[c])), q = r + stiffEnd[c] - stiffMove[c];
                    if (stiffEnd[c] != stiffMove[c] && q.sqrMagnitude > 1e-6f) { tilt[c] = Turn(r.normalized, q.normalized); shifts[c] = true; }
                }
                if (d.sqrMagnitude < 1e-8f && !shifts[c]) continue;
                shifts[c] = true;
                d = toBox.MultiplyVector(d); shift[c] = 0.5f * (stiffMove[c] + stiffEnd[c]) + d;
                stiffMove[c] += d; stiffEnd[c] += d;
            }
            for (int i = 0; i < n; i++)
            {
                int c = s.wcomp[i]; if (!shifts[c] || s.parentOf[i] != -1) continue;
                Vector3 at = toBox.MultiplyPoint3x4(s.anchor[c]);
                wnew[i] = back.MultiplyPoint3x4(at + shift[c] + tilt[c] * (X[i] - at)); moved[i] = true;
            }
            tautMs = sw.Elapsed.TotalMilliseconds;
        }

        /// <summary>For a bench: how long each part of the last shape took, ms (<see cref="PartNames"/>).</summary>
        bool fresh0; int[] todo = Array.Empty<int>(), undo = Array.Empty<int>(), near = Array.Empty<int>();
        public readonly double[] parts = new double[9];
        public static readonly string[] PartNames = { "fields", "places", "pull", "bars and what is behind", "last press", "faces", "even light", "points", "riders" };
        System.Diagnostics.Stopwatch clock; int partAt; double partFrom;
        void Part() { double t = clock.Elapsed.TotalMilliseconds; if (partAt < parts.Length) parts[partAt++] = t - partFrom; partFrom = t; }

        void SharePoints(CrashSource s, int n, bool[] gone, float[] torn, bool[] tipped, float[] split, bool sides) => CrashSplit.Run(n, 3000, (a, b) => Points(s, gone, torn, tipped, split, sides, a, b));
        /// <summary>What the light and the paint need of each point that is not as it was made.</summary>
        void Points(CrashSource s, bool[] gone, float[] torn, bool[] tipped, float[] split, bool sides, int from, int to)
        {
            var T = s.tris; var W = s.weld; var S = s.smooth; var V = verts;
            for (int j = from; j < to; j++)
            {
                int i = todo[j], w = W[i];
                V[i].p = wnew[w];
                V[i].uv = slid[w] == Vector3.zero ? s.uv[i] : PaintAt(s, i, slid[w]);
                V[i].rest = new Vector4(s.pos[i].x, s.pos[i].y, s.pos[i].z, wear[w]);
                Vector3 n = s.nrm[i]; Vector4 t = s.tan[i];
                Vector3 g0 = s.n0[S[i]], g1 = n1[S[i]];
                bool two = false;
                if (sides && s.ownTri[i] >= 0 && !float.IsNaN(foldAt[w]))
                {
                    int t0 = s.ownTri[i];
                    float mid = (sAt[W[T[t0]]] + sAt[W[T[t0 + 1]]] + sAt[W[T[t0 + 2]]]) / 3f;
                    Vector3 one = mid < foldAt[w] ? sideA[S[i]] : sideB[S[i]];
                    if (one.sqrMagnitude > 1e-14f) { g1 = one; two = true; }
                }
                float l = g1.magnitude, crease = 0f;
                if (l > 1e-12f && g0 != Vector3.zero)
                {
                    g1 /= l;
                    float cs = Vector3.Dot(g0, g1);
                    // (a panel that turned as a whole is flat and bright; hard is where its faces no longer agree: the fold)
                    crease = two ? 0f : line[w] >= 0f ? line[w] * Mathf.Clamp01((s.even[S[i]] - l / Mathf.Max(area1[S[i]], 1e-12f) - 0.004f) / 0.030f)
                                           : 0.33f * Mathf.Clamp01((1f - cs - 0.008f) / 0.10f);
                    // (A HOLLOW IN A SIDE SHINES SOFTLY, coordinator 12-25: the tree line of the sky stood in the door as jagged patches,
                    // blown up by the shallow dish. Under zero: no facets, a mirror that is blurred the deeper the dish.)
                    if (line[w] < -1.5f) crease = -Mathf.Max(0.24f * Mathf.Clamp01(((wnew[w] - s.wpos[w]).magnitude - 0.008f) / 0.022f), crease * 0.72f);
                    if (!two && turnN[S[i]] > 0)
                    {
                        Vector3 q = turn[S[i]]; float k = 2f / (1f + q.sqrMagnitude);
                        n = (n + Vector3.Cross(q, n + Vector3.Cross(q, n)) * k).normalized;
                        Vector3 t3 = t;
                        t3 = (t3 + Vector3.Cross(q, t3 + Vector3.Cross(q, t3)) * k).normalized;
                        t = new Vector4(t3.x, t3.y, t3.z, t.w);
                    }
                    else if (cs < 0.99999f && cs > -0.999f)
                    {
                        Vector3 ax = Vector3.Cross(g0, g1);
                        float k = 1f / (1f + cs);
                        n = (n * cs + Vector3.Cross(ax, n) + ax * (Vector3.Dot(ax, n) * k)).normalized;
                        Vector3 t3 = t;
                        t3 = (t3 * cs + Vector3.Cross(ax, t3) + ax * (Vector3.Dot(ax, t3) * k)).normalized;
                        t = new Vector4(t3.x, t3.y, t3.z, t.w);
                    }
                    // (the round the model's normals had over its few triangles went with the curve itself: a face that turned far is lit as it stands)
                    if (FlatOn && !two && S[i] < flat.Length && flat[S[i]]) n = Vector3.Lerp(n, stand[S[i]], far[S[i]].x).normalized;
                }
                V[i].n = n; V[i].t = t; V[i].crease = gone[s.wcomp[w]] || s.cornerAt[w] >= 0 && gone[s.cornerAt[w]] ? 2.15f : torn[s.wcomp[w]] > 0.05f ? 3f + 0.95f * torn[s.wcomp[w]] : split != null && s.taut.glassOf[i] >= 0 && split[s.taut.glassOf[i]] > 0.05f ? 3f + 0.95f * split[s.taut.glassOf[i]] : tipped != null && s.taut.well[i] >= 0 && tipped[s.taut.well[i]] ? 2.15f : s.dark[i] == 0 || s.dark[i] == CrashSource.Back || s.dark[i] == 1 && TautOn && w < pull.over.Length && pull.over[w] ? crease : s.dark[i] == 1 ? 2.2f : s.trunkLine != null && s.trunkLine.tear && s.dark[i] < 88 && s.wpos[w].z > s.trunkLine.bay && (wnew[w] - s.wpos[w]).sqrMagnitude > 0.0004f ? 2.92f /* (the inner edge of a torn quarter: the trunk's gray, it was a black wedge, 12-29) */ : 2f + (s.dark[i] - 2) * 0.01f;      // (from 2 on: no paint, no sky; how much light gets there)
            }
        }

        /// <summary>(hit twice, it hangs from the worse of the two)</summary>
        const float BulgeM = 0.025f;
        static Vector3 HungNose(DentField[] F, Vector3 at) { Vector3 most = Vector3.zero; for (int k = 0; k < F.Length; k++) if (F[k].ends && !F[k].tail) { Vector3 h = F[k].HangNose(at); if (h.sqrMagnitude > most.sqrMagnitude) most = h; } return most; }
        static Vector3 Hung(DentField[] F, Vector3 at) { Vector3 most = Vector3.zero; for (int k = 0; k < F.Length; k++) if (F[k].cutCover) { Vector3 h = F[k].Hang(at); if (h.sqrMagnitude > most.sqrMagnitude) most = h; } return most; }

        void SharePlaces(CrashSource s, Vector3[] X, DentField[] F, Wheel[] now, Matrix4x4 back, Matrix4x4 toBox, Vector3[] stiffMove, Vector3[] stiffEnd, Vector3[] lampIn, int wc, ref int places, ref float deep)
        {
            var sum = new object(); int many = 0; float most = 0f;
            CrashSplit.Run(wc, 2000, (a, b) =>
            {
                // (a field keeps notes about the point it was asked last: each hand has its own)
                Places(s, X, (DentField[])F.Clone(), now, back, toBox, stiffMove, stiffEnd, lampIn, a, b, out int p, out float d);
                lock (sum) { many += p; most = Mathf.Max(most, d); }
            });
            places = many; deep = most;
            for (int i = 0; i < wc; i++)
            {
                if (s.parentOf[i] == -1) continue;
                foldAt[i] = float.NaN; sAt[i] = 0f;
                if (s.parentOf[i] <= -2)
                {
                    // the trunk under the lid stays with the body
                    int over = -2 - s.parentOf[i];
                    moved[i] = bare[over] != Vector3.zero; line[i] = 0f; wear[i] = 0f;
                    wnew[i] = s.wpos[i] + back.MultiplyVector(bare[over]);
                    continue;
                }
                if (s.parentOf[i] >= 0)
                {
                    // the bonnet's folded edge goes with the bonnet
                    int up = s.parentOf[i];
                    moved[i] = moved[up]; line[i] = 0f; wear[i] = 0f;
                    wnew[i] = s.wpos[i] + (wnew[up] - s.wpos[up]);
                    continue;
                }
            }
        }
        /// <summary>How far along the blow the first metal lies: under its middle, and under its rim.</summary>
        static void First(CrashSource skin, Vector3[] XS, DentField f, int n, out float s0, out float wide)
        {
            var sum = new object(); float a0 = float.MaxValue, a1 = float.MaxValue;
            CrashSplit.Run(n, 4000, (from, to) =>
            {
                var g = f; float b0 = float.MaxValue, b1 = float.MaxValue;
                for (int i = from; i < to; i++)
                {
                    if (skin.stiff[skin.wcomp[i]]) continue;
                    float w = g.Across(XS[i]);
                    if (w <= 0f) continue;
                    float d = Vector3.Dot(XS[i] - g.P, g.D);
                    if (w > 0.75f) { if (d < b0) b0 = d; }
                    else if (d < b1) b1 = d;
                }
                lock (sum) { a0 = Mathf.Min(a0, b0); a1 = Mathf.Min(a1, b1); }
            });
            s0 = a0; wide = a1;
        }

        /// <summary>Where the blow puts each place of the skin.</summary>
        void Places(CrashSource s, Vector3[] X, DentField[] F, Wheel[] now, Matrix4x4 back, Matrix4x4 toBox, Vector3[] stiffMove, Vector3[] stiffEnd, Vector3[] lampIn, int from, int to, out int places, out float deep)
        {
            places = 0; deep = 0f;
            for (int i = from; i < to; i++)
            {
                Vector3 m = Vector3.zero; float w = 0f;
                float hard = 0f;
                int c = s.wcomp[i];
                foldAt[i] = float.NaN; sAt[i] = 0f;
                if (s.parentOf[i] != -1) continue;      // (goes with another: SharePlaces, after them all)
                if (s.stiff[c]) m = s.wide[c] > 0f ? Vector3.Lerp(stiffMove[c], stiffEnd[c], (s.wpos[i].x - s.anchor[c].x) / (2f * s.wide[c]) + 0.5f) : stiffMove[c];
                else
                {
                    Vector3 n = toBox.MultiplyVector(s.wskin[i]).normalized, own = toBox.MultiplyVector(s.wnrm[i]).normalized;
                    float still = s.inner != null && s.inner[c] && n == Vector3.zero ? -1f : s.calm[i];
                    float foldW = 0f; Vector3 off = Vector3.zero; int trunk = s.trunk[i];
                    for (int k = 0; k < F.Length; k++)
                    {
                        Vector3 was = m;
                        if (F[k].ends) F[k].tip = float.IsNaN(s.tipZ[i]) ? -10f : F[k].Lay(toBox.MultiplyPoint3x4(new Vector3(s.wpos[i].x, s.wpos[i].y, s.tipZ[i])));
                        F[k].Push(X[i], n, own, still, ref m, ref w, F[k].Kind(s.part[i], X[i], trunk));
                        if (F[k].cutLid && trunk != 0) { if (trunk == 2) { Vector3 l = F[k].Lift(X[i]); m += l; off += l; } else off += F[k].rose; }
                        if (F[k].ends || F[k].roof) { if (hard >= 0f && F[k].line > hard) { hard = F[k].line; } if (F[k].ends && F[k].line >= foldW) { foldW = F[k].line; bool on = F[k].line > 0.3f; sAt[i] = on ? F[k].lineS : F[k].sat; foldAt[i] = on ? F[k].lineS : float.NaN; } }
                        else if (m != was) hard = F[k].crush ? -1f : -2f;
                    }
                    if (s.housing[i] >= 0) m += lampIn[s.housing[i]] * s.housed[i];
                    if (s.pop[c])
                        for (int k = 0; k < F.Length; k++)
                            m += F[k].PopUp(X[i], Mathf.Abs(s.wpos[i].z - (s.wpos[i].z < s.bounds.center.z ? s.lampHi[c].z : s.lampLo[c].z)), Mathf.InverseLerp(s.lampLo[c].y, s.lampHi[c].y, s.wpos[i].y));
                    if (now.Length > 0 && m != Vector3.zero) m = Hold(now, X[i], m);
                    if (shoved != null) m += Yields(now, X[i], m.z);
                    if (trunk == 1) bare[i] = m - off;
                    if (trunk == 3 || s.coverCut && trunk == 0 && s.onCover[c]) m += Hung(F, X[i]);
                    else if (trunk == 5 || s.noseCut && trunk == 0 && s.onNose[c])
                    {
                        // (what is folded between the lamp and the tire bulges, it does not stand out in one point, 12-29)
                        float side = Mathf.Sign(X[i].x), wide = m.x * side - BulgeM;
                        if (wide > 0f) m.x -= side * 0.8f * wide;
                        m += HungNose(F, X[i]);
                    }
                }
                float len = m.sqrMagnitude;
                wear[i] = w;
                moved[i] = len > 1e-8f; line[i] = hard;
                if (!moved[i]) slid[i] = Vector3.zero;
                if (moved[i])
                {
                    wnew[i] = back.MultiplyPoint3x4(X[i] + m);
                    places++;
                    if (len > deep) deep = len;
                }
                else wnew[i] = s.wpos[i];
            }
        }

        public void Run(CrashSource s, Matrix4x4 toBox, Dent[] dents, CrashSource whole = null)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew(); clock = sw; partAt = 0; partFrom = 0;
            int wc = s.wpos.Length;
            if (src != s || wnew == null)
            {
                src = s;
                wnew = new Vector3[wc]; bare = new Vector3[wc]; wear = new float[wc]; moved = new bool[wc]; line = new float[wc]; sAt = new float[wc]; foldAt = new float[wc]; sideA = new Vector3[s.n0.Length]; sideB = new Vector3[s.n0.Length];
                n1 = new Vector3[s.n0.Length]; area1 = new float[s.n0.Length];
                verts = new CrashSource.Vert[s.pos.Length]; fresh0 = true;
                rideNear = Array.Empty<int>();
                // (a car without clear covers after one with: none, not the last car's)
                cover = s.coverPos != null ? new Vector3[s.coverPos.Length] : null; coverN = s.coverPos != null ? new Vector3[s.coverPos.Length] : null;
            }
            Matrix4x4 back = Back(toBox); box = toBox;
            var F = new DentField[dents.Length];
            if (TautOn)
            {
                Vector3 e = (whole ?? s).bounds.extents; e = toBox.MultiplyVector(e); e = new Vector3(Mathf.Abs(e.x), Mathf.Abs(e.y), Mathf.Abs(e.z));
                dents = DentRules.Inward(dents, e);
            }
            now = Shove(dents);
            for (int k = 0; k < F.Length; k++)
            {
                F[k] = DentField.Of(dents[k]);
                if (!(whole ?? s).lampBox || !F[k].ends || F[k].tail) continue;
                foreach (var q in now)
                    if (q.c.z * F[k].D.z < 0f)
                    {
                        float most = BoxIn * (Vector3.Dot(q.c - F[k].P, F[k].D) - 1.06f * q.r + 0.03f);
                        if (most > 0.2f && F[k].d > most) { var less = dents[k]; float more = F[k].d / most; less.depth /= more; F[k] = DentField.Of(less); F[k].more = more; }
                        break;
                    }
            }
            if (s.hoodLine != null)
                for (int k = 0; k < F.Length; k++) if (F[k].ends && s.hoodLine.nose * toBox.m22 * F[k].D.z < 0f) F[k].Nose(toBox.MultiplyPoint3x4(new Vector3(0f, s.hoodLine.BarY, 0f)).y, s.hoodLine.lift, s.hoodLine.bar);
            for (int k = 0; k < F.Length; k++) if (F[k].tail) F[k].Rear(toBox.MultiplyPoint3x4(new Vector3(0f, s.bounds.min.y + 0.40f * s.bounds.size.y, 0f)).y, s.tailBar || s.trunkLine != null && s.trunkLine.bar);
            if (s.hoodLine != null && s.hoodLine.foldY > 0f)
                for (int k = 0; k < F.Length; k++) if (F[k].ends && s.hoodLine.nose * toBox.m22 * F[k].D.z < 0f) F[k].Break(toBox.MultiplyPoint3x4(new Vector3(0f, s.hoodLine.foldY, 0f)).y, s.hoodLine.foldK * Mathf.Sign(toBox.m00));
            if (s.wskin == null) (whole ?? s).SkinOf(s);
            // in the box frame once
            if (boxed == null || boxed.Length < wc) boxed = new Vector3[wc];
            var X = boxed;
            for (int i = 0; i < wc; i++) X[i] = toBox.MultiplyPoint3x4(s.wpos[i]);
            if (shoved != null) Room(X, wc);
            // THE SKIN IS WHERE THE CONTACT STARTS: the collision box stands off a rounded nose, the metal does not
            var skin = whole ?? s;
            var XS = X; int xs = wc;
            if (skin != s)
            {
                xs = skin.wpos.Length;
                if (boxedSkin == null || boxedSkin.Length < xs) boxedSkin = new Vector3[xs];
                XS = boxedSkin;
                for (int i = 0; i < xs; i++) XS[i] = toBox.MultiplyPoint3x4(skin.wpos[i]);
            }
            for (int k = 0; k < F.Length; k++)
            {
                First(skin, XS, F[k], xs, out float s0, out float wide);
                F[k].s0 = s0 < 1e8f ? s0 : wide < 1e8f ? wide : 0f;
                if (F[k].ends || F[k].roof)
                {
                    // this car's own lid: from its first metal to the foot of the window over it
                    float foot = float.MaxValue, top = -10f, axle = 0f, deck = 0f; int decks = 0;
                    foreach (var q in now)
                        if (q.c.z * F[k].D.z < 0f)
                        {
                            axle = Vector3.Dot(q.c - F[k].P, F[k].D) - F[k].s0;
                            if (F[k].ends && !F[k].tail) F[k].Tread(axle - 1.06f * q.r, q.c.y + q.r);
                        }
                    for (int i = 0; i < xs; i++)
                    {
                        if (skin.stiff[skin.wcomp[i]] || Mathf.Abs(XS[i].x) > 0.40f) continue;
                        if (XS[i].y > top) top = XS[i].y;
                        if (F[k].roof || skin.calm[i] < 0.5f || XS[i].z * F[k].D.z > 0f || skin.wnrm[i].y > 0.93f || skin.wnrm[i].y < 0.2f) continue;
                        float d = Vector3.Dot(XS[i] - F[k].P, F[k].D) - F[k].s0;
                        if (F[k].tail && d < 0.35f) continue;      // (the tail lamps are glass as well)
                        if (d < foot) foot = d;
                    }
                    if (F[k].tail)
                    {
                        for (int i = 0; i < xs; i++)
                        {
                            if (skin.stiff[skin.wcomp[i]] || Mathf.Abs(XS[i].x) > 0.40f || skin.wnrm[i].y < 0.8f || skin.calm[i] >= 0.5f) continue;
                            float d = Vector3.Dot(XS[i] - F[k].P, F[k].D) - F[k].s0;
                            if (d > 0.05f && d < (foot < 3f ? foot : 0.75f) - 0.05f && XS[i].y > top - 0.50f) { deck += XS[i].y; decks++; }
                        }
                        F[k].deck = decks > 0 ? deck / decks : top - 0.35f;
                    }
                    if (F[k].tail && skin.trunkCut)
                    {
                        F[k].cutCover = skin.coverCut;
                        F[k].cutLid = true; F[k].hatch = skin.trunkLine.hatch;
                        foot = Vector3.Dot(toBox.MultiplyPoint3x4(new Vector3(0f, 0f, skin.trunkLine.hinge)) - F[k].P, F[k].D) - F[k].s0;
                    }
                    F[k].Fit(foot < 3f ? foot : F[k].D.z < 0f ? 1.2f : 0.75f, top, top - 0.335f * Mathf.Max(0.8f, skin.bounds.max.y), axle);
                }
            }
            fields = F;
            if (slid.Length != s.wpos.Length) slid = new Vector3[s.wpos.Length]; else foreach (int i in slidAt) slid[i] = Vector3.zero;
            slidAt.Clear();
            for (int k = 0; k < F.Length; k++) if (F[k].ends || F[k].roof) Snap(s, ref F[k], X);
            Slid(s, X, Back(toBox));
            int places = 0; float deep = 0f;
            var lampIn = new Vector3[s.stiff.Length]; var gone = new bool[s.stiff.Length];
            var stiffMove = new Vector3[s.stiff.Length]; var stiffEnd = new Vector3[s.stiff.Length];
            for (int c = 0; c < stiffMove.Length; c++)
            {
                if (!s.lens[c]) continue;
                Vector3 at = toBox.MultiplyPoint3x4(s.anchor[c]);
                for (int k = 0; k < F.Length; k++) if (F[k].ends && at.z * F[k].D.z < 0f) lampIn[c] += F[k].D * Mathf.Min(0.07f * Mathf.Clamp01((F[k].d - 0.28f) / 0.22f) * F[k].Across(at), F[k].Room(at, Mathf.Max(Mathf.Abs(s.lampLo[c].x), Mathf.Abs(s.lampHi[c].x))));
            }
            // HOW BROKEN A HEADLAMP IS: at 30 mph into a wall the one that got more of it has lost pieces, at 45 both are in shards
            // (12-25: the bumper was crushed round two lamps like new; the light's own mask knows only the bulb in the middle)
            var torn = new float[s.stiff.Length];
            for (int c = 0; c < torn.Length; c++)
            {
                if (!s.lens[c] && !s.corner[c] && !s.laid[c] || s.under[c] || s.frame[c]) continue;
                Vector3 at = toBox.MultiplyPoint3x4(s.anchor[c]);
                for (int k = 0; k < F.Length; k++) if (F[k].ends && !F[k].tail && at.z * F[k].D.z < 0f) torn[c] = Mathf.Max(torn[c], F[k].Shatter(at));
            }
            for (int c = 0; c < stiffMove.Length; c++)
                if (s.stiff[c])
                {
                    Vector3 Goes(float off)
                    {
                        Vector3 at = toBox.MultiplyPoint3x4(s.anchor[c] + new Vector3(off, 0f, off * s.slope[c])), m = Vector3.zero; float none = 0f;
                        // (what sits beside a lamp, the corner lamp, goes in with it at that end)
                        float round = s.Round(s.anchor[c] + new Vector3(off, 0f, off * s.slope[c]), out int lamp);
                        for (int k = 0; k < F.Length; k++) F[k].Push(at, Vector3.zero, Vector3.zero, s.inner != null && s.inner[c] ? -1f : 1f, ref m, ref none);
                        if (s.under[c]) for (int k = 0; k < F.Length; k++) if (F[k].ends && at.z * F[k].D.z < 0f) m += F[k].D * (0.06f * Mathf.Clamp01(F[k].d / 0.12f) * F[k].Across(at));
                        if (s.under[c]) for (int k = 0; k < F.Length; k++) m += F[k].PopUp(at, 0f, 0f);
                        if (lamp >= 0) m += lampIn[lamp] * round;
                        if (s.onTrunk[c]) for (int k = 0; k < F.Length; k++) if (F[k].cutLid) m += F[k].Lift(at);
                        if (s.onCover[c]) m += Hung(F, at);
                        if (s.onNose[c]) m += HungNose(F, at);
                        return now.Length > 0 && Mathf.Abs(at.x) > Mathf.Abs(now[0].c.x) && m != Vector3.zero ? Hold(now, at, m) : m;      // (a marker on the wing; not the bolts of a lamp)
                    }
                    // a corner lamp stands in front of everything: a hard hit leaves its empty housing
                    if (s.corner[c])
                    {
                        Vector3 at = toBox.MultiplyPoint3x4(s.anchor[c]), to = Goes(0f);
                        for (int k = 0; k < F.Length; k++) if (F[k].ends && at.z * F[k].D.z < 0f && Vector3.Dot(to, F[k].D) > 0.26f) { gone[c] = true; stiffMove[c] = stiffEnd[c] = to + F[k].D * 0.07f; }
                        if (gone[c]) continue;
                    }
                    stiffMove[c] = Goes(-s.wide[c]);
                    stiffEnd[c] = s.wide[c] > 0f ? Goes(s.wide[c]) : stiffMove[c];
                }
            for (int c = 0; c < stiffMove.Length; c++) if (s.sits[c] >= 0 && s.wide[c] == 0f) stiffMove[c] = stiffEnd[c] = stiffMove[s.sits[c]];
            Part();
            SharePlaces(s, X, F, now, back, toBox, stiffMove, stiffEnd, lampIn, wc, ref places, ref deep);
            if (s.tucked != null && places > 0)
                for (int k = 0; k < s.tucked.Length; k++)
                {
                    int i = s.tucked[k], a = s.weld[s.tris[s.tuckTri[k]]], b = s.weld[s.tris[s.tuckTri[k] + 1]], c = s.weld[s.tris[s.tuckTri[k] + 2]]; Vector2 t = s.tuckAt[k];
                    if (!moved[a] && !moved[b] && !moved[c] && !moved[i]) continue;
                    wnew[i] = s.wpos[i] + (wnew[a] - s.wpos[a]) * (1f - t.x - t.y) + (wnew[b] - s.wpos[b]) * t.x + (wnew[c] - s.wpos[c]) * t.y; moved[i] = true;
                }
            Part();
            if (TautOn && places > 0) Taut(s, stiffMove, stiffEnd, X, F, toBox);
            Part();
            // (the same of a lamp that is a part of the body's own skin: how far the blow would have bent it, and how deep it sits now)
            float[] split = TautOn && s.taut != null ? new float[s.taut.unit.Length] : null;
            for (int u = 0; split != null && u < split.Length; u++)
            {
                if (u < pull.strain.Length && places > 0) split[u] = Mathf.Clamp01((pull.strain[u] - 0.05f) / 0.20f);
                Vector3 at = toBox.MultiplyPoint3x4(s.taut.mid[u]);
                for (int k = 0; k < F.Length; k++) if (F[k].ends && at.z * F[k].D.z < 0f) split[u] = Mathf.Max(split[u], F[k].Shatter(at));
            }
            // (a lamp in the bar goes out with the bar, as a whole)
            if (s.bar != null && places > 0) { Before(s); Bars(s); Whole(s); }
            if (s.ride != null) Ride(s, stiffMove, stiffEnd, toBox);
            if (s.inner != null && places > 0) { if (s.role == 1) Under(s); else Behind(s, s.hid ?? s.inner); }
            else
            {
                if ((s.hull != null || s.well != null) && places > 0) Behind(s, s.hull);
            }
            if (places > 0) Behind(s, null, -1f);
            Part();
            if (TautOn && s.taut != null && places > 0) { pull.slid = slidAt.Count > 0 ? slid : null; pull.steel = s.wpos; pull.Finish(s, wnew, moved); Straight(s, wc); if (creased.Count > 2) { pull.Beside(s, wnew, moved, creased); Along(s); Slim(s); } }
            // (THE STRIP BEHIND THE TRUNK'S FLOOR LIES DOWN where the tail is torn, coordinator 12-29: it stood up to the body's rim, and where the rim
            // had gone its end was a dark block in the open trunk)
            if (s.sillTop != null && places > 0)
                for (int k = 0; k < s.sillTop.Length; k++)
                {
                    int i = s.sillTop[k], o = s.sillFloor[k]; if (!moved[i] && !moved[o]) continue;
                    float t = Mathf.Clamp01(((wnew[i] - s.wpos[i]).magnitude - 0.02f) / 0.04f), y = wnew[o].y - 0.006f;      // (a hair under the floor: where the two overlap the floor is what one sees)
                    if (t > 0f && wnew[i].y > y) { wnew[i].y = Mathf.Lerp(wnew[i].y, y, t); moved[i] = true; }
                }
            Part();
            movedPlaces = places;
            deepest = Mathf.Sqrt(deep);
            // ---- the faces round the moved places: how far has each shading group turned
            var T = s.tris; var W = s.weld; var S = s.smooth;
            Touched(s);
            if (s.restN == null) s.Rests();
            Array.Copy(s.restN, n1, n1.Length); Array.Copy(s.restA, area1, area1.Length);
            for (int q = 0; q < groups; q++) if (inHit[groupList[q]]) { n1[groupList[q]] = Vector3.zero; area1[groupList[q]] = 0f; }
            CrashFast.Faces(T, W, S, hitTri, hitTris, wnew, n1, area1, inHit);
            // ---- a fold has two sides: along its line the faces ahead of it and those behind it keep their own normals
            bool sides = false;
            for (int i = 0; i < wc && !sides; i++) sides = !float.IsNaN(foldAt[i]);
            if (sides)
            {
                Array.Clear(sideA, 0, sideA.Length); Array.Clear(sideB, 0, sideB.Length);
                for (int q = 0; q < hitTris; q++)
                {
                    int i = hitTri[q];
                    if (s.ownTri[T[i]] < 0) continue;
                    int wa = W[T[i]], wb = W[T[i + 1]], wd = W[T[i + 2]];
                    if (float.IsNaN(foldAt[wa]) && float.IsNaN(foldAt[wb]) && float.IsNaN(foldAt[wd])) continue;
                    Vector3 f = Vector3.Cross(wnew[wb] - wnew[wa], wnew[wd] - wnew[wa]);
                    float mid = (sAt[wa] + sAt[wb] + sAt[wd]) / 3f;
                    for (int e = 0; e < 3; e++)
                    {
                        int v = T[i + e]; float at = foldAt[W[v]];
                        if (float.IsNaN(at)) continue;
                        if (mid < at) sideA[S[v]] += f; else sideB[S[v]] += f;
                    }
                    if (foldAt[wa] == foldAt[wb]) { along.Add(S[T[i]]); along.Add(S[T[i + 1]]); }
                    if (foldAt[wb] == foldAt[wd]) { along.Add(S[T[i + 1]]); along.Add(S[T[i + 2]]); }
                    if (foldAt[wd] == foldAt[wa]) { along.Add(S[T[i + 2]]); along.Add(S[T[i]]); }
                }
                // (each side of a line has one light from end to end: what every corner made of its own few triangles was a comb of
                // teeth over the mid-engined coupe's grille and patches on the Mustang's lid, 12-26)
                if (evenA.Length != sideA.Length) { evenA = new Vector3[sideA.Length]; evenB = new Vector3[sideB.Length]; }
                for (int pass = 0; pass < 3; pass++)
                {
                    foreach (int g in along) evenA[g] = evenB[g] = Vector3.zero;
                    for (int i = 0; i < along.Count; i += 2) { int a = along[i], b = along[i + 1]; evenA[a] += sideA[b]; evenA[b] += sideA[a]; evenB[a] += sideB[b]; evenB[b] += sideB[a]; }
                    foreach (int g in along) { sideA[g] += evenA[g]; sideB[g] += evenB[g]; evenA[g] = evenB[g] = Vector3.zero; }
                }
                along.Clear();
            }
            Part();
            Even(s, sides);
            Part();
            // (a lamp knocked over in its hole: the ring round it lay open to the sky like a sliver of silver, 12-29. It is broken by then, and the hole is dark)
            bool[] tipped = null;
            if (TautOn && s.taut != null) for (int u = 0; u < s.taut.lamp.Length; u++) if (s.taut.lamp[u] && split != null && split[u] > 0.3f && pull.Tipped(u) > 0.15f) { if (tipped == null) tipped = new bool[s.taut.unit.Length]; tipped[u] = true; }
            var V = verts;
            if (dirty.Length != V.Length || fresh0) { dirty = new bool[V.Length]; for (int i = 0; i < dirty.Length; i++) dirty[i] = true; fresh0 = false; }
            var odd = new bool[s.stiff.Length]; for (int c = 0; c < odd.Length; c++) odd[c] = gone[c] || torn[c] > 0.05f;
            var oddU = new bool[split != null ? split.Length : 0]; for (int u = 0; u < oddU.Length; u++) oddU[u] = split[u] > 0.05f || tipped != null && tipped[u];
            if (todo.Length < V.Length) { todo = new int[V.Length]; undo = new int[V.Length]; }
            CrashFast.Changed(W, S, s.wcomp, s.cornerAt, s.taut != null ? s.taut.glassOf : null, s.taut != null ? s.taut.well : null, inHit, moved, wear, odd, gone, oddU, dirty, !ReachOn, todo, undo, out int nTodo, out int nUndo);
            for (int j = 0; j < nUndo; j++)
            {
                // (as it was made: an earlier hit had changed it, this one does not)
                int i = undo[j];
                V[i].p = wnew[W[i]]; V[i].uv = s.uv[i]; V[i].rest = new Vector4(s.pos[i].x, s.pos[i].y, s.pos[i].z, 0f); V[i].n = s.nrm[i]; V[i].t = s.tan[i];
                V[i].crease = s.dark[i] == 0 || s.dark[i] == CrashSource.Back ? 0f : s.dark[i] == 1 ? 2.2f : 2f + (s.dark[i] - 2) * 0.01f;
            }
            SharePoints(s, nTodo, gone, torn, tipped, split, sides);
            if (s.coverPos != null)
            {
                // (the clear glass over a lamp in shards is gone: no triangle of its pane is left)
                var gonePane = new bool[s.panes]; var goneTo = new Vector3[s.panes];
                for (int i = 0; i < cover.Length; i++)
                {
                    int w = s.coverNear[i], pane = s.paneOf[i];
                    cover[i] = s.coverPos[i] + (wnew[w] - s.wpos[w]);
                    coverN[i] = s.coverNrm != null && i < s.coverNrm.Length ? s.coverNrm[i] : Vector3.up;
                    if (gonePane[pane]) continue;
                    for (int c = 0; c < torn.Length; c++)
                        if (torn[c] > 0.3f && s.coverPos[i].x * s.anchor[c].x > 0f && Mathf.Abs(s.coverPos[i].z - s.anchor[c].z) < 0.40f) { gonePane[pane] = true; goneTo[pane] = s.anchor[c] + back.MultiplyVector(stiffMove[c]); break; }
                    // (...nor of the one over a lamp of the body's own skin)
                    for (int u = 0; split != null && u < split.Length; u++)
                        if (split[u] > 0.3f && s.taut.lamp[u] && s.coverPos[i].x * s.taut.mid[u].x > 0f && (s.coverPos[i] - s.taut.mid[u]).magnitude < 0.6f * s.taut.size[u] + 0.06f) { gonePane[pane] = true; goneTo[pane] = wnew[s.taut.unit[u][0]]; break; }
                }
                for (int i = 0; i < cover.Length; i++) if (gonePane[s.paneOf[i]]) cover[i] = goneTo[s.paneOf[i]];
            }
            Part();
            // ---- what rides on it
            bool fresh = rideNear.Length != ridePoint.Length;
            if (fresh)
            {
                rideNear = new int[ridePoint.Length]; rideMove = new Vector3[ridePoint.Length]; rideTurn = new Quaternion[ridePoint.Length];
                for (int i = 0; i < rideNear.Length; i++) rideNear[i] = s.Near(ridePoint[i]);
            }
            for (int i = 0; i < rideNear.Length; i++)
            {
                int w = rideNear[i];
                rideMove[i] = wnew[w] - s.wpos[w];
                rideTurn[i] = Quaternion.identity;
                if (i < rideBody.Length && rideBody[i])
                {
                    // (a thing in the bay stays behind everything that stood in front of it, and moves no more than that)
                    Vector3 p = ridePoint[i]; float o = Mathf.Sign(p.z - s.bounds.center.z), wall = float.MaxValue;
                    int got = CrashFast.Gather(s.wpos, p, new Vector3(0.16f, 0.13f, 100f), ref near);
                    for (int j = 0; j < got; j++)
                    {
                        int k = near[j];
                        if (!moved[k] || Mathf.Abs(s.wpos[k].x - p.x) > 0.16f || Mathf.Abs(s.wpos[k].y - p.y) > 0.13f || o * (s.wpos[k].z - p.z) < 0.005f) continue;
                        wall = Mathf.Min(wall, o * wnew[k].z);
                    }
                    rideMove[i] = new Vector3(0f, 0f, wall < float.MaxValue ? o * Mathf.Min(0f, wall - 0.015f - o * p.z) : 0f);
                    continue;
                }
                if (!moved[w]) continue;
                // (12-25, the Viper struck at 30 mph from behind: the lower half of its number was inside the panel. A quad 30 cm
                // wide went as far as ONE corner of the mesh did: it lies on the flat its panel lies on now, in front of every fold)
                int wc0 = s.wcomp[w];
                if (!(i < rideBody.Length && rideBody[i]) && (rides != null && s.ride != null && wc0 < s.ride.Length && s.ride[wc0] != null && rides[wc0] || !s.stiff[wc0]) && Flat(s, i, w, wc0)) continue;
                // the turn of the skin round it: the faces within a hand
                Vector3 a = Vector3.zero, b = Vector3.zero;
                int many = CrashFast.Gather(s.pos, ridePoint[i], new Vector3(0.1415f, 0.1415f, 0.1415f), ref near);
                for (int j = 0, k; j < many; j++)
                    if (((Vector3)V[k = near[j]].rest - ridePoint[i]).sqrMagnitude < 0.02f && Vector3.Dot(s.nrm[k], s.wnrm[w]) > 0.5f) { a += s.nrm[k]; b += V[k].n; }
                if (a.sqrMagnitude > 1e-6f && b.sqrMagnitude > 1e-6f) rideTurn[i] = Turn(a.normalized, b.normalized);
            }
            if (plate >= 0 && plate < rideNear.Length) Plate(s, plate, fresh);
            Part();
            ms = sw.Elapsed.TotalMilliseconds;
        }
    }
}
