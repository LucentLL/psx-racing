using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.People
{
    /// <summary>
    /// SOMEBODY WITH A CAMCORDER at every place a replay is filmed from (FilmSpots; owner, 2026-12-31, slide 23). He is there during the race, follows
    /// the player's car with the lens (else the nearest one), and while the picture is taken from his own eye he is not in it.
    /// </summary>
    public sealed partial class PeopleLife
    {
        /// <summary>He comes when the eye is this near and goes when it is that far (a person is 5 pixels high there).</summary>
        const float FilmInM = 280f, FilmOutM = 340f, FilmCarM = 190f;
        public sealed class Filming { public Guest g; public Vector3 eye; public Vector3 waits, carAt; public GameObject car; public Quaternion carTurn; public float lean; public int look = 99; }
        readonly Dictionary<FilmSpots.Spot, Filming> film = new Dictionary<FilmSpots.Spot, Filming>(); readonly List<FilmSpots.Spot> filmGone = new List<FilmSpots.Spot>();
        public static Dictionary<FilmSpots.Spot, Filming> TheFilmers => me?.film;

        void FilmTick(RaceManager rm, Vector3 eye, float dt)
        {
            bool race = FilmSpots.On && !RaceHandoff.FreeRoam && !RaceHandoff.Delivery && !RaceHandoff.TestDrive;
            var plan = !race ? null : TapePlayback.Active && Camcorder.TapeCourse != null ? RacePlan.ForTape(Camcorder.TapeCourse, rm) : PlanOf(rm); var all = FilmSpots.For(plan);
            if (all == null) { if (film.Count > 0) { foreach (var f in film.Values) { if (f.g.p != null) Destroy(f.g.p.gameObject); if (f.car != null) Destroy(f.car); } film.Clear(); filmCars = 0; } return; }
            int turn = Time.frameCount % Mathf.Max(1, all.spots.Count);
            for (int i = 0; i < all.spots.Count; i++)
            {
                var s = all.spots[i]; bool here = film.TryGetValue(s, out var f);
                if (!here)
                {
                    if (i != turn || !s.Stands || (s.lens[0].pos - eye).sqrMagnitude > FilmInM * FilmInM) continue; int id = PeopleCast.Filming[(i + raceSeed) % PeopleCast.Filming.Length]; if (id == PersonLook.Mine) id = PeopleCast.Filming[(i + raceSeed + 1) % PeopleCast.Filming.Length];
                    if (fetching != null && fetching.id != id || !Fetch(id)) { if (fetching != null && fetching.id != id) Fetch(fetching.id); continue; }
                    if (!Made(id, PeopleKit.Film, PeopleKit.Cheer)) continue; var fig = PeopleKit.Load(id); var lens = s.lens[0].pos; Vector3 at = lens - Vector3.up * RacePlan.EyeM; Vector3 waits = s.p.pos - s.p.heading * 60f;
                    var g = Come(id, PeopleKit.Film, at, Quaternion.LookRotation(Flat(waits - at)), "camera"); if (g == null) { film[s] = new Filming { g = new Guest(), eye = lens }; continue; }
                    g.holds = Props.Camcorder(g.p, raceLike); film[s] = f = new Filming { g = g, eye = lens, waits = waits }; ParkBy(f, s, plan, i); continue;
                }
                if (f.g.p == null) continue; LookOn(f, plan, i); if ((f.eye - eye).sqrMagnitude > FilmOutM * FilmOutM) { Destroy(f.g.p.gameObject); if (f.car != null) { Destroy(f.car); filmCars--; } filmGone.Add(s); continue; }
                bool his = Flat2(eye, f.eye) < 0.8f && Mathf.Abs(eye.y - f.eye.y) < 0.8f; f.g.p.Unseen(his); if (f.g.holds != null && f.g.holds.activeSelf == his) f.g.holds.SetActive(!his); if (f.car != null && f.car.activeSelf == his) f.car.SetActive(!his);   // (his car stands beside him and would fill half his picture)
                if (f.g.Mind(cars, dt)) { if (f.g.holds != null) f.g.holds.SetActive(!his); continue; }
                // the player's car while it is near, else the nearest that moves, else he waits for them
                Vector3? what = null; float least = FilmCarM * FilmCarM; Vector3 mine = rm.playerCar != null ? rm.playerCar.transform.position : Vector3.positiveInfinity; if (rm.playerCar != null && (mine - f.eye).sqrMagnitude < least) what = mine;
                else foreach (var c in cars) { float d = (c.at - f.eye).sqrMagnitude; if (d < least) { least = d; what = c.at; } }
                f.g.p.Act(PeopleKit.Film); f.g.p.Follow(what ?? f.waits);
            }
            foreach (var s in filmGone) film.Remove(s); filmGone.Clear();
        }
        static float Flat2(Vector3 a, Vector3 b) { a.y = b.y = 0f; return (a - b).magnitude; }
    }

    /// <summary>What a race's people hold, made here in code: no maker's name on anything.</summary>
    static class Props
    {
        static Mesh camcorder, cloth, pole; static Material black, checks, green;

        static Material Paint(Material like, ref Material keep, string name, System.Func<Texture2D> art)
        {
            if (keep != null) return keep; keep = new Material(like) { name = name, hideFlags = HideFlags.DontSave }; keep.DisableKeyword("PSX_HD"); keep.SetFloat("_MainTexRaw", 0f); keep.SetFloat("_Affine", 0f); keep.SetFloat("_Cutoff", 0f); keep.SetFloat("_Emission", 0f); keep.SetColor("_Color", Color.white);
            keep.mainTexture = art(); keep.mainTextureScale = Vector2.one; keep.mainTextureOffset = Vector2.zero; return keep;
        }
        static Texture2D Art(int w, int h, System.Func<int, int, Color32> at)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true) { hideFlags = HideFlags.DontSave, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp }; for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) t.SetPixel(x, y, at(x, y)); t.Apply(true, true); return t;
        }

        static GameObject Hold(Person p, int kind, Vector3 at, Quaternion turn, Mesh m, Material mat, string name)
        {
            // (put into the hand as it lies in the loop's first picture; from there it goes with the hand)
            var pos = new Vector3[25]; var rot = new Quaternion[25]; p.fig.Pose(p.fig.LoopOf(kind), 0f, pos, rot); var hand = p.Bone(RightHand); if (hand == null) return null;
            var go = new GameObject(name); go.transform.SetParent(hand, false); var back = Quaternion.Inverse(rot[RightHand]); go.transform.localPosition = back * (at - pos[RightHand]); go.transform.localRotation = back * turn;
            go.AddComponent<MeshFilter>().sharedMesh = m; var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off; return go;
        }
        const int RightHand = 14;

        /// <summary>A small 90s camcorder: a flat body as long as a hand, the lens tube in front, the finder at the eye, a tape door and a strap at the side, a red lamp.</summary>
        public static GameObject Camcorder(Person p, Material like)
        {
            if (p.fig.LoopOf(PeopleKit.Film) < 0) return null;
            Paint(like, ref black, "Camcorder", () => Art(32, 32, (x, y) => x < 8 ? new Color32(38, 38, 41, 255) : x < 16 ? new Color32(98, 99, 104, 255) : x < 24 ? new Color32(14, 15, 20, 255) : new Color32(190, 26, 20, 255)));
            if (camcorder == null) camcorder = Build();
            var pos = new Vector3[25]; var rot = new Quaternion[25]; p.fig.Pose(p.fig.LoopOf(PeopleKit.Film), 0f, pos, rot); Vector3 w = pos[RightHand];
            return Hold(p, PeopleKit.Film, w + new Vector3(-Mathf.Sign(w.x) * 0.060f, 0.072f, 0.055f), Quaternion.identity, camcorder, black, "Camcorder");
        }

        static Mesh Build()
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float u) { var nn = Vector3.Cross(b - a, c - a).normalized; int k = v.Count; v.Add(a); v.Add(b); v.Add(c); v.Add(d); for (int i = 0; i < 4; i++) { n.Add(nn); uv.Add(new Vector2(u, 0.5f)); } tri.Add(k); tri.Add(k + 1); tri.Add(k + 2); tri.Add(k); tri.Add(k + 2); tri.Add(k + 3); }
            // a box with its long edges broken, so that it takes light on them
            void Box(Vector3 mid, Vector3 half, float u, float cut)
            {
                float x = half.x, y = half.y, z = half.z; var ring = new[] { new Vector2(-x + cut, -y), new Vector2(x - cut, -y), new Vector2(x, -y + cut), new Vector2(x, y - cut), new Vector2(x - cut, y), new Vector2(-x + cut, y), new Vector2(-x, y - cut), new Vector2(-x, -y + cut) };
                for (int i = 0; i < 8; i++) { var a = ring[i]; var b = ring[(i + 1) % 8]; Quad(mid + new Vector3(a.x, a.y, -z), mid + new Vector3(a.x, a.y, z), mid + new Vector3(b.x, b.y, z), mid + new Vector3(b.x, b.y, -z), u); }
                for (int i = 1; i < 7; i++) { Vector3 A = ring[0], B = ring[i], C = ring[i + 1]; Tri(mid + new Vector3(A.x, A.y, z), mid + new Vector3(B.x, B.y, z), mid + new Vector3(C.x, C.y, z), Vector3.forward, u); Tri(mid + new Vector3(A.x, A.y, -z), mid + new Vector3(C.x, C.y, -z), mid + new Vector3(B.x, B.y, -z), Vector3.back, u); }
            }
            void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 nn, float u) { int k = v.Count; v.Add(a); v.Add(b); v.Add(c); for (int i = 0; i < 3; i++) { n.Add(nn); uv.Add(new Vector2(u, 0.5f)); } if (Vector3.Dot(Vector3.Cross(b - a, c - a), nn) >= 0f) { tri.Add(k); tri.Add(k + 1); tri.Add(k + 2); } else { tri.Add(k); tri.Add(k + 2); tri.Add(k + 1); } }
            void Tube(Vector3 from, float r0, float r1, float len, float u, bool cap)
            {
                for (int i = 0; i < 12; i++) { float a = i * Mathf.PI / 6f, b = (i + 1) * Mathf.PI / 6f; Vector3 A = new Vector3(Mathf.Cos(a), Mathf.Sin(a)), B = new Vector3(Mathf.Cos(b), Mathf.Sin(b)); Quad(from + A * r0, from + B * r0, from + B * r1 + Vector3.forward * len, from + A * r1 + Vector3.forward * len, u); if (cap) Tri(from + Vector3.forward * (len - 0.004f), from + A * r1 + Vector3.forward * (len - 0.004f), from + B * r1 + Vector3.forward * (len - 0.004f), Vector3.forward, 0.62f); }
            }
            const float Dark = 0.12f, Grey = 0.38f, Glass = 0.62f, Red = 0.88f;
            Box(new Vector3(0f, 0f, 0.005f), new Vector3(0.034f, 0.050f, 0.092f), Dark, 0.010f);              // the body
            Box(new Vector3(0.036f, -0.006f, -0.010f), new Vector3(0.004f, 0.036f, 0.056f), Grey, 0.003f);     // the tape's door, the side away from the hand
            Tube(new Vector3(0f, 0.008f, 0.094f), 0.031f, 0.031f, 0.036f, Grey, false); Tube(new Vector3(0f, 0.008f, 0.128f), 0.036f, 0.034f, 0.026f, Dark, true);
            Box(new Vector3(0f, 0.064f, -0.052f), new Vector3(0.017f, 0.015f, 0.052f), Dark, 0.006f); Tube(new Vector3(0f, 0.064f, -0.106f), 0.021f, 0.016f, 0.012f, Glass, false);   // the finder and its cup
            Box(new Vector3(0f, 0.058f, 0.062f), new Vector3(0.014f, 0.007f, 0.030f), Grey, 0.004f);           // the microphone over the lens
            Box(new Vector3(-0.036f, -0.004f, 0.005f), new Vector3(0.004f, 0.020f, 0.060f), Glass, 0.002f);    // the hand's strap
            Box(new Vector3(0.022f, 0.036f, 0.0975f), new Vector3(0.004f, 0.004f, 0.002f), Red, 0.001f);       // the lamp: it records
            var m = new Mesh { name = "Camcorder", hideFlags = HideFlags.DontSave }; m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(tri, 0); m.SetColors(White(v.Count)); m.RecalculateBounds(); return m;
        }
        static List<Color32> White(int n) { var c = new List<Color32>(n); for (int i = 0; i < n; i++) c.Add(new Color32(255, 255, 255, 255)); return c; }

        /// <summary>A race flag on a short pole: checkered for the finish, green for the start (FlagKind).</summary>
        public static GameObject Flag(Person p, Material like)
        {
            if (p.fig.LoopOf(PeopleKit.Wave) < 0) return null;
            Paint(like, ref checks, "Checkered flag", () => Art(64, 48, (x, y) => y < 2 || x < 2 ? new Color32(120, 92, 58, 255) : ((x / 8 + y / 8) & 1) == 0 ? new Color32(226, 224, 216, 255) : new Color32(20, 20, 22, 255)));
            Paint(like, ref green, "Green flag", () => Art(64, 48, (x, y) => y < 2 || x < 2 ? new Color32(120, 92, 58, 255) : new Color32(16, 120, 52, 255)));
            if (cloth == null)
            {
                var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>(); const int W = 8;
                for (int s = 0; s < 2; s++) for (int i = 0; i <= W; i++) for (int j = 0; j < 2; j++)
                {
                    float x = i / (float)W, bend = 0.055f * Mathf.Sin(x * 6.5f) * (0.3f + 0.7f * x), slope = 0.055f * 6.5f * Mathf.Cos(x * 6.5f) / 0.62f; v.Add(new Vector3(x * 0.62f, 0.26f + j * 0.46f - 0.10f * x * x, bend + (s == 0 ? 0.002f : -0.002f)));
                    var nn = new Vector3(-slope, 0f, 1f).normalized; n.Add(s == 0 ? nn : -nn); uv.Add(new Vector2(0.05f + x * 0.93f, 0.06f + j * 0.92f));
                }
                for (int s = 0; s < 2; s++) for (int i = 0; i < W; i++) { int k = s * (W + 1) * 2 + i * 2; if (s == 0) { tri.AddRange(new[] { k, k + 2, k + 1, k + 1, k + 2, k + 3 }); } else tri.AddRange(new[] { k, k + 1, k + 2, k + 1, k + 3, k + 2 }); }
                for (int i = 0; i < 6; i++) { float a = i * Mathf.PI / 3f, b = (i + 1) * Mathf.PI / 3f; int k = v.Count; Vector3 A = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)), B = new Vector3(Mathf.Cos(b), 0f, Mathf.Sin(b)); v.Add(A * 0.011f + Vector3.up * -0.10f); v.Add(B * 0.011f + Vector3.up * -0.10f); v.Add(B * 0.011f + Vector3.up * 0.75f); v.Add(A * 0.011f + Vector3.up * 0.75f); for (int q = 0; q < 4; q++) { n.Add(((A + B) * 0.5f).normalized); uv.Add(new Vector2(0.01f, 0.01f)); } tri.AddRange(new[] { k, k + 2, k + 1, k, k + 3, k + 2 }); }
                cloth = new Mesh { name = "Race flag", hideFlags = HideFlags.DontSave }; cloth.SetVertices(v); cloth.SetNormals(n); cloth.SetUVs(0, uv); cloth.SetTriangles(tri, 0); cloth.SetColors(White(v.Count)); cloth.RecalculateBounds();
            }
            var pos = new Vector3[25]; var rot = new Quaternion[25]; p.fig.Pose(p.fig.LoopOf(PeopleKit.Wave), 0f, pos, rot); Vector3 w = pos[RightHand]; float side = Mathf.Sign(w.x);
            var go = Hold(p, PeopleKit.Wave, w + new Vector3(0f, 0.07f, 0.02f), Quaternion.Euler(0f, 0f, -side * 38f) * (side > 0f ? Quaternion.identity : Quaternion.Euler(0f, 180f, 0f)), cloth, checks, "Flag"); if (go != null) go.AddComponent<FlagCloth>().Take(cloth); return go;
        }
        public static void FlagKind(GameObject flag, int kind) { if (flag == null) return; var r = flag.GetComponent<MeshRenderer>(); var m = kind == 0 ? green : checks; if (m != null && r.sharedMaterial != m) r.sharedMaterial = m; }
    }
}
