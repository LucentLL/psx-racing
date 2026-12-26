using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>What gives way, and what it weighs, breaks with and costs the car (knock-1226).</summary>
    public enum KnockKind : byte { StopSign, RoadSign, Mailbox, Bin, StageSign, Drum }

    /// <summary>
    /// The numbers of each kind. Mass is the real one (sign and post about 40 lb, a mailbox on its post 30, a trash can 60, an
    /// empty drum 40). LOSS IS FELT, NOT HONEST: 18 kg against a 1,300 kg car is half a mile an hour at 40, and the owner asked for
    /// "it slowed you down" (coordinator, 12-26: 2 to 4 mph at 40; a mailbox 1 to 2, a sign on two posts more than one on one), so the car pays <see cref="lossMph"/> + <see cref="lossPer40"/> x (its mph / 40),
    /// scaled by its weight and never more than <see cref="MaxShare"/> of what it had.
    /// </summary>
    public struct KnockSpec
    {
        public float massKg, lossMph, lossPer40, area;
        /// <summary>The weight's height as a share of the whole.</summary>
        public float com;
        /// <summary>The sound: 0 steel post and sheet, 1 wood and tin, 2 a hollow drum.</summary>
        public int voice;

        public const float MaxShare = 0.16f;

        public static KnockSpec Of(KnockKind k)
        {
            switch (k)
            {
                case KnockKind.StopSign: return new KnockSpec { massKg = 18f, lossMph = 2.4f, lossPer40 = 1.6f, area = 0.48f, com = 0.60f, voice = 0 };
                case KnockKind.RoadSign: return new KnockSpec { massKg = 18f, lossMph = 2.0f, lossPer40 = 1.5f, area = 0.55f, com = 0.58f, voice = 0 };
                case KnockKind.StageSign: return new KnockSpec { massKg = 18f, lossMph = 2.4f, lossPer40 = 1.6f, area = 0.45f, com = 0.60f, voice = 0 };
                case KnockKind.Mailbox: return new KnockSpec { massKg = 14f, lossMph = 0.9f, lossPer40 = 0.6f, area = 0.12f, com = 0.62f, voice = 1 };
                case KnockKind.Bin: return new KnockSpec { massKg = 27f, lossMph = 2.0f, lossPer40 = 1.5f, area = 0.45f, com = 0.45f, voice = 2 };
                default: return new KnockSpec { massKg = 18f, lossMph = 1.6f, lossPer40 = 1.2f, area = 0.50f, com = 0.45f, voice = 2 };
            }
        }

        /// <summary>What a car of this weight loses at this speed (m/s).</summary>
        public float Loss(float mps, float carKg, bool twoPosts = false)
        {
            float mph = mps * 2.23694f;
            float l = (twoPosts ? 1.35f : 1f) * (lossMph + lossPer40 * mph / 40f) * Mathf.Clamp(1300f / Mathf.Max(carKg, 300f), 0.6f, 1.4f);
            return Mathf.Min(l, mph * MaxShare) / 2.23694f;
        }
    }

    /// <summary>One run of a mesh's index buffer (absolute start) and the submesh it is of.</summary>
    public struct KnockRun { public int start, count, sub; }

    /// <summary>One thing that stands and can be driven down.</summary>
    public sealed class KnockThing
    {
        public KnockKind kind;
        /// <summary>The tile it is of (city), or <see cref="NoTile"/> (a stage).</summary>
        public long tile = NoTile;
        public const long NoTile = long.MinValue;
        /// <summary>Its foot (one post) or both (two posts: a wide sign), on the ground, in the world; how high it is; how thick at the foot.</summary>
        public Vector3 foot, foot2;
        public bool two;
        public float height, radius = 0.05f;
        /// <summary>A piece of a bigger mesh: that mesh, where it is drawn, its triangles.</summary>
        public Mesh mesh;
        public Transform root;
        public Material[] mats;
        public KnockRun[] runs;
        /// <summary>What was in the index buffer there (kept while it is down).</summary>
        public int[][] kept;
        /// <summary>A piece of the kit (a mailbox, a bin): its own mesh and matrix.</summary>
        public Matrix4x4 at;
        public byte kitKind;
        public GameObject tileGo;
        /// <summary>An object of its own (a drum in the town).</summary>
        public Renderer own;
        /// <summary>Colliders it had, off while it is down.</summary>
        public Collider[] off;
        public bool down;

        public bool Drawn => mesh != null || kitKind != 0 || own != null;
    }

    /// <summary>
    /// FINDING THEM. The city's STOP signs and road signs are drawn into one mesh per tile: this says which triangles are whose,
    /// from plain arrays, so it can run where the tile is read (a worker thread) and no mesh is ever read back.
    /// </summary>
    public static class KnockFind
    {
        /// <summary>One sign in a tile's arrays: its foot in the tile's own frame.</summary>
        public struct Found { public KnockKind kind; public Vector3 foot, foot2; public bool two; public float height; public int start, count; }

        /// <summary>The octagon's cell on the signal sheet (CitySignals.CellStop) as the vertex colour carries it.</summary>
        static readonly Color32 StopCell = new Color32(0, 128, 127, 255);
        const int PostVerts = 20, FaceVerts = 9;

        /// <summary>
        /// The STOP signs of a tile's junction furniture (CitySignals.EmitStopSign: a post of 20 vertices, the face's 9, the back's 9,
        /// one after another; the face is the only thing on the sheet's STOP cell).
        /// </summary>
        public static void Stops(Vector3[] v, Color32[] c, int n, int[] idx, int idxN, List<Found> into)
        {
            if (v == null || c == null || idx == null) return;
            int first = into.Count;
            for (int i = PostVerts; i + 2 * FaceVerts <= n; i++)
            {
                if (!Same(c[i], StopCell) || !Same(c[i + FaceVerts - 1], StopCell)) continue;
                float lo = float.MaxValue; Vector3 mid = Vector3.zero;
                for (int k = i - PostVerts; k < i; k++) { lo = Mathf.Min(lo, v[k].y); mid += v[k]; }
                mid /= PostVerts;
                if ((new Vector2(mid.x, mid.z) - new Vector2(v[i].x, v[i].z)).sqrMagnitude > 0.35f * 0.35f) continue;
                into.Add(new Found { kind = KnockKind.StopSign, foot = new Vector3(mid.x, lo + 0.3f, mid.z), height = v[i].y + 0.38f - lo - 0.3f, start = i - PostVerts, count = PostVerts + 2 * FaceVerts });
                i += 2 * FaceVerts - 1;
            }
            Runs(idx, idxN, first, into);
        }

        static bool Same(Color32 a, Color32 b) => a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;

        /// <summary>start / count of the vertices become start / count of the triangles (each sign was written in one go); one whose
        /// triangles are not in one run is left standing.</summary>
        static void Runs(int[] idx, int idxN, int first, List<Found> into)
        {
            for (int f = first; f < into.Count; f++)
            {
                var q = into[f];
                int v0 = q.start, v1 = q.start + q.count, a = -1, b = -1, inside = 0;
                for (int i = 0; i + 2 < idxN; i += 3)
                {
                    if (idx[i] < v0 || idx[i] >= v1) continue;
                    if (a < 0) a = i;
                    b = i + 3; inside += 3;
                }
                if (a < 0 || b - a != inside) { into.RemoveAt(f--); continue; }
                q.start = a; q.count = inside;
                into[f] = q;
            }
        }

        /// <summary>The most a face may measure and still stand on posts that give way at once (m2): a chevron, an exit number, a curve
        /// speed; the wide destination boards on the ground stay.</summary>
        public const float MostFaceM2 = 4.5f;

        /// <summary>
        /// The small road signs of a tile (CitySigns, Kind.Guide: arrows in a bend, curve speeds, exit numbers in a gore): every
        /// triangle that lies wholly within the sign's own half width of its middle is its; they were written in one go.
        /// </summary>
        public static void Signs(Vector3[] v, int n, int[] idx, int idxN, City.CitySigns.SignTile st, Vector3 origin, List<Found> into)
        {
            if (v == null || idx == null || st == null) return;
            foreach (var s in st.signs)
            {
                if (s.kind != City.CitySigns.Kind.Guide) continue;
                float w = 0f, h = 0f;
                for (int k = s.firstFace; k < s.firstFace + s.faces && k >= 0 && k < st.faces.Count; k++) { w = Mathf.Max(w, st.faces[k].w); h += st.faces[k].h; }
                if (w <= 0f || w * h > MostFaceM2 || s.bottom - s.ground > 3.6f) continue;   // (nineteen of them hang high over their ground: solid posts, no matter for a bumper)
                float x = s.pos.x - origin.x, z = s.pos.y - origin.z, r = w * 0.5f + 0.35f, lo = s.ground - origin.y - 2.5f, hi = s.top - origin.y + 1.2f;
                int a = -1, b = -1, inside = 0;
                float r2 = r * r;
                for (int i = 0; i + 2 < idxN; i += 3)
                {
                    if (!In(v[idx[i]]) || !In(v[idx[i + 1]]) || !In(v[idx[i + 2]])) continue;
                    if (a < 0) a = i;
                    b = i + 3; inside += 3;
                }
                bool In(Vector3 p) => (p.x - x) * (p.x - x) + (p.z - z) * (p.z - z) <= r2 && p.y > lo && p.y < hi;
                if (a < 0 || b - a != inside) continue;
                var A = new Vector3(s.legA.x - origin.x, s.ground - origin.y, s.legA.y - origin.z);
                var B = new Vector3(s.legB.x - origin.x, s.ground - origin.y, s.legB.y - origin.z);
                into.Add(new Found { kind = KnockKind.RoadSign, foot = A, foot2 = B, two = (A - B).sqrMagnitude > 0.2f * 0.2f, height = Mathf.Max(1f, s.top - s.ground), start = a, count = inside });
            }
        }

        /// <summary>
        /// The signs of a stage's one sign mesh (PSXRacingBuilder.BuildSideSigns: posts and faces of four vertices each, in two
        /// submeshes): the quads that touch are one sign. Posts are its tall thin quads.
        /// </summary>
        public static void Quads(Mesh m, Transform root, Material[] mats, List<KnockThing> into)
        {
            if (m == null || !m.isReadable) return;
            var v = m.vertices;
            var box = new List<Bounds>(); var at = new List<KnockRun>(); var tall = new List<bool>();
            for (int s = 0; s < m.subMeshCount; s++)
            {
                var sm = m.GetSubMesh(s); var ix = m.GetIndices(s);
                for (int i = 0; i + 5 < ix.Length; i += 6)
                {
                    var b = new Bounds(v[ix[i]], Vector3.zero);
                    for (int k = 1; k < 6; k++) b.Encapsulate(v[ix[i + k]]);
                    box.Add(b); at.Add(new KnockRun { start = sm.indexStart + i, count = 6, sub = s });
                    tall.Add(b.size.y > 1.5f && b.size.x < 0.2f && b.size.z < 0.2f);
                }
            }
            int n = box.Count; var set = new int[n];
            for (int i = 0; i < n; i++) set[i] = i;
            int Find(int i) { while (set[i] != i) i = set[i] = set[set[i]]; return i; }
            for (int i = 0; i < n; i++)
                for (int j = i + 1; j < n; j++)
                {
                    var g = box[i]; g.Expand(0.16f);
                    if (g.Intersects(box[j])) set[Find(i)] = Find(j);
                }
            for (int i = 0; i < n; i++)
            {
                if (Find(i) != i) continue;
                var runs = new List<KnockRun>(); var feet = new List<Vector3>(); float lo = float.MaxValue, hi = float.MinValue;
                for (int j = 0; j < n; j++)
                {
                    if (Find(j) != i) continue;
                    lo = Mathf.Min(lo, box[j].min.y); hi = Mathf.Max(hi, box[j].max.y);
                    if (tall[j])
                    {
                        var f = new Vector3(box[j].center.x, 0f, box[j].center.z); bool had = false;
                        for (int k = 0; k < feet.Count; k++) if ((feet[k] - f).sqrMagnitude < 0.15f * 0.15f) { had = true; break; }
                        if (!had) feet.Add(f);
                    }
                    int l = runs.Count - 1;
                    if (l >= 0 && runs[l].sub == at[j].sub && runs[l].start + runs[l].count == at[j].start) runs[l] = new KnockRun { start = runs[l].start, count = runs[l].count + 6, sub = at[j].sub };
                    else runs.Add(at[j]);
                }
                if (feet.Count == 0 || hi - lo < 1.2f) continue;
                float gy = lo + 0.4f;   // (the post goes 0.4 m into the ground)
                Vector3 W(Vector3 p) => root.TransformPoint(new Vector3(p.x, gy, p.z));
                var t = new KnockThing { kind = KnockKind.StageSign, mesh = m, root = root, mats = mats, runs = runs.ToArray(), foot = W(feet[0]), height = hi - gy };
                float far = 0f;
                for (int k = 1; k < feet.Count; k++) if ((feet[k] - feet[0]).sqrMagnitude > far) { far = (feet[k] - feet[0]).sqrMagnitude; t.foot2 = W(feet[k]); t.two = true; }
                into.Add(t);
            }
        }
    }
}
