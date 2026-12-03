using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// NOISE WALLS (2026-12-01; owner: "I haven't noticed any highway sound
    /// barriers in the game. These photos were taken in 77"). Charlotte's
    /// mapped highway sound walls, drawn into the city tiles.
    ///
    /// WHERE: Resources/charlotte_noisewalls.txt (tools/city/noisewalls.mjs:
    /// every OSM way tagged barrier=wall + wall=noise_barrier, or "Noise wall",
    /// from the barrier layer fetched with the 2026-09-12 road snapshot; 44
    /// ways, 25.9 km). Nothing is invented: a wall stands only on a mapped line.
    ///
    /// WHAT (the owner's photos 9 and 10 of I-77):
    ///   * panels between posts at an even spacing near <see cref="PostM"/>
    ///     (4.5 m), each panel LEVEL with a cap, stepping at its posts as the
    ///     ground rises (no sheared panel: the texture is mapped in world metres,
    ///     v straight up);
    ///   * SHOULDER walls (the line within <see cref="ShoulderMaxM"/> of a
    ///     motorway's or trunk's drawn pavement edge): grey textured concrete
    ///     standing on a concrete safety barrier (photo 9), on the barriers' own
    ///     concrete material at the barriers' own texel density;
    ///   * SET-BACK walls (farther out): brick-red panels with a darker cap and
    ///     red posts standing on the ground behind the shoulder (photo 10), on the
    ///     house brick at a real brick's size, tinted by vertex colour.
    ///   The look is that RULE (the data says concrete for all but one tagless
    ///   group; his photo 10 shows the set-back walls red, photo 9 the shoulder
    ///   walls grey).
    ///   * heights: the tagged height, else 4.5 m of panel over the barrier
    ///     (about 5.3 m in all) or 5.0 m on the ground; the first and last panel
    ///     of a run step down to <see cref="EndStep"/> of it (a closed end: the
    ///     end post is a whole box, the barrier capped);
    ///   * BROKEN where the line comes within <see cref="ClearM"/> of any drawn
    ///     road (a street, a ramp's mouth) or within <see cref="DeckClearM"/> of a
    ///     deck (a bridge's joint): the run ends at the post before, returned.
    ///     Runs shorter than <see cref="MinRunPanels"/> panels are left out.
    ///   * a collider (CityWorld.Attach: the Solid layer, like the barriers);
    ///     the roadside mask keeps trees, poles and signs off its footprint
    ///     (<see cref="MarkOccupancy"/>), so nothing grows through it and the
    ///     trees behind stand.
    /// Each tile draws the panels whose first post stands in it, on the shared
    /// ground (CityMeshes.SharedGroundAt: the same number whichever tile asks),
    /// so neighbouring tiles meet post to post.
    /// PSX_CITY_NOISEWALLS=0: none (the OLD city). A city bake.
    /// </summary>
    public static class CityNoiseWalls
    {
        /// <summary>ON by default (coordinator 12-01, after the like-for-like light check).
        /// PSX_CITY_NOISEWALLS=0: none (the OLD city).</summary>
        public static bool On = System.Environment.GetEnvironmentVariable("PSX_CITY_NOISEWALLS") != "0";

        /// <summary>The submeshes' slots, in order (CityWorld.Attach).</summary>
        public static readonly CityMeshes.Slot[] Slots = { CityMeshes.Slot.Concrete, CityMeshes.Slot.FacadeBrick };
        public const int SubConcrete = 0, SubBrick = 1;
        public const int KindShoulder = 0, KindSetBack = 1;

        public const float PostM = 4.5f;
        /// <summary>A shoulder wall: its line's median distance past a
        /// motorway's or trunk's drawn pavement edge at most this.</summary>
        public const float ShoulderMaxM = 4.5f;
        /// <summary>Broken where any road's pavement comes within this of the
        /// line, or a deck within <see cref="DeckClearM"/>.</summary>
        public const float ClearM = 1.0f, DeckClearM = 6f;
        public const int MinRunPanels = 2;
        /// <summary>THE SEAT: a shoulder wall's line this far past the drawn pavement edge (the panel's
        /// half thickness and the barrier's foot: the barrier meets the shoulder), its break test then
        /// <see cref="SeatClearM"/> (its own road at SeatM must not break it). PSX_CITY_NOISEWALL_SEAT=0: the mapped line.</summary>
        public const float SeatM = 0.68f, SeatClearM = 0.4f;
        /// <summary>The grey walls lit from the lamp table, not the lamp field (CityWorld.NoiseWallMat).
        /// PSX_CITY_NOISEWALL_TABLELIGHT=0: the field as every other surface.</summary>
        public static bool TableLightOn = System.Environment.GetEnvironmentVariable("PSX_CITY_NOISEWALL_TABLELIGHT") != "0";
        public static bool SeatOn = System.Environment.GetEnvironmentVariable("PSX_CITY_NOISEWALL_SEAT") != "0";
        /// <summary>Panel heights (over the barrier / over the ground), the
        /// panel's thickness, the posts' half size along and their stand-out
        /// past each face, the cap's height and overhang.</summary>
        public const float ShoulderPanelH = 4.5f, SetBackPanelH = 5.0f, PanelT = 0.2f;
        public const float PostHalfAlong = 0.2f, PostProud = 0.08f, PostOverCap = 0.1f;
        public const float CapH = 0.14f, CapOver = 0.05f;
        /// <summary>The panels' tops step by this; the run's end panels stand at
        /// this share of the height; panels and posts reach this under the
        /// lowest ground beneath them.</summary>
        public const float StepM = 0.3f, EndStep = 0.6f, BuryM = 0.5f;
        /// <summary>The safety barrier under a shoulder wall (the city's
        /// barrier height), its foot and top widths out from the panel's face.</summary>
        public const float BarH = CityMeshes.BarrierH, BarFootW = 0.55f, BarTopW = 0.2f, BarBuryM = 0.3f;
        /// <summary>Texture repeats in metres (along, up): the barriers' concrete
        /// (CityMeshes.EmitBarrier: 12.19 m along, ~6 m up); the house brick drawn as
        /// the big form-lined blocks of a sound wall (1.4 x 0.5 m): at a real brick's
        /// size (CityMeshes.HmRep, 0.70 m a repeat) the city's unmipped textures
        /// shimmered into arcs at 20 m (frame w837691825, 12-01).</summary>
        static readonly Vector2 ConcreteRep = new Vector2(CityMeshes.RoadVTile, 6f), BrickRep = new Vector2(4.2f, 4.0f);
        /// <summary>RED PANELS (12-03, his photo 10: plain red-brown precast panels between posts). The red
        /// wall's UVs repeat every <see cref="PanelRep"/> metres (Resources/noisewall_panel_red.png, 2048 x 1024 =
        /// 9 x 4.5 m, 228 px/m, seamless both ways) and each panel starts at its own whole number of old brick
        /// repeats along (<see cref="PanelShift"/>): the posts hide every panel's ends, so no repeat runs along a
        /// kilometre. The OLD brick is the same mesh under _MainTex_ST (<see cref="BrickST"/>): exactly the old
        /// courses (live, CityWorld.SetNoiseWallLook).</summary>
        public static readonly Vector2 PanelRep = new Vector2(9.0f, 4.5f);
        public static readonly Vector4 BrickST = new Vector4(9.0f / 4.2f, 4.5f / 4.0f, 0f, 0f);
        /// <summary>The red wall's surface: true = the precast panels (default), false = the old brick courses.
        /// LIVE (LAB row noisewallpanels); PSX_CITY_NOISEWALL_PANELS=0 starts OLD.</summary>
        public static bool PanelLook = System.Environment.GetEnvironmentVariable("PSX_CITY_NOISEWALL_PANELS") != "0";
        static float PanelShift(Wall w, int k)
        {
            uint h = (uint)(w.id * 2654435761L) ^ (uint)(k * 40503);
            h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
            return (h % 15u) * BrickRep.x;
        }
        /// <summary>Vertex colours: white on the concrete (what the barriers' mesh,
        /// which has none, reads: PSX/Lit takes the red channel as the sun's share);
        /// x2 in PSX/Lit's _HouseTint on the brick: the house brick muted to the photo's brick red, the cap
        /// darker (photo 10).</summary>
        static readonly Color32 TintNeutral = new Color32(255, 255, 255, 255), TintBrick = new Color32(124, 92, 88, 0), TintCap = new Color32(84, 64, 62, 0);

        // ---- the data ----------------------------------------------------------------------------------
        public class Wall
        {
            public long id;
            public float tagH;
            public string material;
            public Vector2[] pts;
            public float[] s;
            public float length;
            public Vector2 min, max;
            // solved (Solve): posts, the panel between post k and k+1 clear or not, the kind, the front
            public bool solved;
            public int panels;
            public Vector2[] post;
            public bool[] clear;
            public int kind;
            public float side;   // +1: the front (the road's side) is LEFT of the line's direction
            public float medianPast;
            public string why;
            /// <summary>Posts moved onto the drawn shoulder edge (THE SEAT).</summary>
            public int seated;
        }

        static Wall[] walls;
        public static Wall[] Walls { get { Load(); return walls; } }

        static void Load()
        {
            if (walls != null) return;
            var list = new List<Wall>();
            var ta = Resources.Load<TextAsset>("charlotte_noisewalls");
            if (ta != null)
            {
                var inv = CultureInfo.InvariantCulture;
                foreach (var raw in ta.text.Split('\n'))
                {
                    var line = raw.Trim();
                    if (!line.StartsWith("W ")) continue;
                    var c = line.Split(' ');
                    if (c.Length < 6) continue;
                    var w = new Wall { id = long.Parse(c[1], inv), tagH = float.Parse(c[2], inv), material = c[3] };
                    var pts = new List<Vector2>();
                    for (int i = 4; i < c.Length; i++)
                    {
                        var xz = c[i].Split(',');
                        if (xz.Length != 2) continue;
                        var p = new Vector2(float.Parse(xz[0], inv), float.Parse(xz[1], inv));
                        if (pts.Count > 0 && (pts[pts.Count - 1] - p).sqrMagnitude < 0.01f) continue;
                        pts.Add(p);
                    }
                    if (pts.Count < 2) continue;
                    w.pts = pts.ToArray();
                    w.s = new float[w.pts.Length];
                    w.min = w.max = w.pts[0];
                    for (int i = 1; i < w.pts.Length; i++)
                    {
                        w.s[i] = w.s[i - 1] + Vector2.Distance(w.pts[i - 1], w.pts[i]);
                        w.min = Vector2.Min(w.min, w.pts[i]); w.max = Vector2.Max(w.max, w.pts[i]);
                    }
                    w.length = w.s[w.s.Length - 1];
                    if (w.length < PostM) continue;
                    list.Add(w);
                }
            }
            walls = list.ToArray();
        }

        static Vector2 PointAt(Wall w, float s)
        {
            int i = 0;
            while (i + 2 < w.s.Length && w.s[i + 1] < s) i++;
            float L = w.s[i + 1] - w.s[i];
            return Vector2.LerpUnclamped(w.pts[i], w.pts[i + 1], L > 1e-6f ? Mathf.Clamp01((s - w.s[i]) / L) : 0f);
        }

        // ---- the solve: posts, breaks, kind, front (the map only: the same in every tile) ---------------
        static readonly HashSet<int> segs = new HashSet<int>();

        /// <summary>Every road segment within reach of p: the least distance
        /// past any pavement edge (and whether that is a deck's within
        /// <see cref="DeckClearM"/>), and the nearest motorway's or trunk's
        /// (cls 4-5, links too): how far past its edge, and the foot on its line.</summary>
        static void Roads(CityMap map, Vector2 p, out float anyPast, out bool nearDeck, out float hwPast, out Vector2 hwFoot, out int hwEdge, out float hwS)
        {
            anyPast = float.MaxValue; nearDeck = false; hwPast = float.MaxValue; hwFoot = p; hwEdge = -1; hwS = 0f;
            const float R = 60f;
            segs.Clear();
            map.EdgeSegsInRect(p - Vector2.one * R, p + Vector2.one * R, segs);
            foreach (int packed in segs)
            {
                int ei = packed >> 12, si = packed & 0xFFF;
                var e = map.edges[ei];
                if (si + 1 >= e.pts.Length) continue;
                Vector2 a = e.pts[si], d = e.pts[si + 1] - a;
                float L2 = d.sqrMagnitude;
                float t = L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, d) / L2) : 0f;
                var foot = a + d * t;
                float past = Vector2.Distance(p, foot) - e.width * 0.5f;
                float s = e.s[si] + (e.s[si + 1] - e.s[si]) * t;
                if (past < anyPast) anyPast = past;
                if (past < DeckClearM && (e.bridge || e.ElevatedAt(s))) nearDeck = true;
                if (e.cls >= 4 && past < hwPast) { hwPast = past; hwFoot = foot; hwEdge = ei; hwS = s; }
            }
        }

        /// <summary>Tools: a deck's or bridge's pavement within <paramref name="m"/> of p (plan).</summary>
        public static bool DeckWithin(CityMap map, Vector2 p, float m)
        {
            segs.Clear();
            map.EdgeSegsInRect(p - Vector2.one * 40f, p + Vector2.one * 40f, segs);
            foreach (int packed in segs)
            {
                int ei = packed >> 12, si = packed & 0xFFF;
                var e = map.edges[ei];
                if (si + 1 >= e.pts.Length) continue;
                Vector2 a = e.pts[si], d = e.pts[si + 1] - a;
                float L2 = d.sqrMagnitude;
                float t = L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, d) / L2) : 0f;
                float past = Vector2.Distance(p, a + d * t) - e.width * 0.5f;
                if (past < m && (e.bridge || e.ElevatedAt(e.s[si] + (e.s[si + 1] - e.s[si]) * t))) return true;
            }
            return false;
        }

        static bool Blocked(CityMap map, Vector2 p, float clearM)
        {
            Roads(map, p, out float any, out bool deck, out _, out _, out _, out _);
            return any < clearM || deck;
        }

        public static void Solve(CityMap map, Wall w)
        {
            if (w.solved) return;
            w.solved = true;
            int n = Mathf.Max(1, Mathf.RoundToInt(w.length / PostM));
            w.panels = n;
            w.post = new Vector2[n + 1];
            for (int k = 0; k <= n; k++) w.post[k] = PointAt(w, w.length * k / n);
            // the kind and the front, from the nearest motorway / trunk at the posts
            var pasts = new List<float>();
            float sideVote = 0f, anyVote = 0f;
            for (int k = 0; k <= n; k++)
            {
                var p = w.post[k];
                var dir = w.post[Mathf.Min(k + 1, n)] - w.post[Mathf.Max(k - 1, 0)];
                var left = new Vector2(-dir.y, dir.x);
                Roads(map, p, out float any, out _, out float hp, out Vector2 hf, out int he, out _);
                if (he >= 0 && hp < 60f)
                {
                    pasts.Add(hp);
                    sideVote += Mathf.Sign(Vector2.Dot(hf - p, left));
                }
                else
                {
                    // no highway near: the front faces the nearest road of any class
                    if (map.NearestRoadPoint(p, 60f, false, out int ei, out float es, out _))
                        anyVote += Mathf.Sign(Vector2.Dot(map.edges[ei].PointAt(es) - p, left));
                }
            }
            pasts.Sort();
            w.medianPast = pasts.Count > 0 ? pasts[pasts.Count / 2] : float.MaxValue;
            w.kind = pasts.Count * 2 > n + 1 && w.medianPast <= ShoulderMaxM ? KindShoulder : KindSetBack;
            w.side = (sideVote != 0f ? sideVote : anyVote) >= 0f ? 1f : -1f;
            // THE SEAT (12-01 follow-up, his photo 9): a shoulder wall stands on its barrier AT the drawn
            // pavement's edge - every post moved square to the nearest highway line to SeatM past its edge
            // (the barrier's foot then meets the shoulder: no grass between). The OSM line keeps only where
            // the wall starts and ends (the posts' stations along it). A post with no highway edge within
            // reach keeps its mapped place.
            float clearM = ClearM;
            var seatJump = new bool[n];
            if (w.kind == KindShoulder && SeatOn)
            {
                clearM = SeatClearM;
                for (int k = 0; k <= n; k++)
                {
                    var p = w.post[k];
                    Roads(map, p, out _, out _, out float hp, out Vector2 hf, out int he, out _);
                    if (he < 0 || hp < -3f || hp > ShoulderMaxM + 3f) continue;
                    var o = p - hf;
                    if (o.sqrMagnitude < 1e-4f) continue;
                    w.post[k] = hf + o.normalized * (map.edges[he].width * 0.5f + SeatM);
                    w.seated++;
                }
                // a post that changed lines (a ramp beside the main line) leaves a panel far off the spacing: broken there
                for (int k = 0; k < n; k++)
                {
                    float L = Vector2.Distance(w.post[k], w.post[k + 1]);
                    seatJump[k] = L > PostM * 1.6f || L < PostM * 0.4f;
                }
            }
            // the breaks: a panel is clear when five points along it are
            w.clear = new bool[n];
            var postBlocked = new bool[n + 1];
            for (int k = 0; k <= n; k++) postBlocked[k] = Blocked(map, w.post[k], clearM);
            for (int k = 0; k < n; k++)
            {
                bool ok = !postBlocked[k] && !postBlocked[k + 1] && !seatJump[k];
                for (int q = 1; q <= 3 && ok; q++) ok = !Blocked(map, Vector2.Lerp(w.post[k], w.post[k + 1], q * 0.25f), clearM);
                w.clear[k] = ok;
            }
            // runs shorter than MinRunPanels are left out
            for (int k = 0; k < n;)
            {
                if (!w.clear[k]) { k++; continue; }
                int e = k;
                while (e < n && w.clear[e]) e++;
                if (e - k < MinRunPanels) for (int q = k; q < e; q++) w.clear[q] = false;
                k = e;
            }
        }

        // ---- JOINS (12-03): a run's end that meets another run (another mapped way, or the same way's run) ----
        /// <summary>A run end within this of another run's drawn post is a JOIN: no stepped-down end panel there
        /// (two 60 % end panels made a notch where two ways meet). PSX_CITY_NOISEWALL_JOINS=0: the old ends.</summary>
        public const float JoinM = 3f;
        public static bool JoinsOn = System.Environment.GetEnvironmentVariable("PSX_CITY_NOISEWALL_JOINS") != "0";
        static CityMap joinsMap;
        static readonly Dictionary<Wall, bool[]> joined = new Dictionary<Wall, bool[]>();

        /// <summary>Post k of w is a run end (a drawn panel on one side only, or the way's own end).</summary>
        public static bool RunEnd(Wall w, int k)
        {
            bool l = k > 0 && w.clear[k - 1], r = k < w.panels && w.clear[k];
            return l != r;
        }
        static bool Drawn(Wall w, int k) => (k > 0 && w.clear[k - 1]) || (k < w.panels && w.clear[k]);

        /// <summary>Every wall's run ends that meet another run (the map only: the same in every tile).</summary>
        public static bool Joined(CityMap map, Wall w, int k)
        {
            if (joinsMap != map)
            {
                joinsMap = map; joined.Clear();
                Load();
                foreach (var a in walls) Solve(map, a);
                foreach (var a in walls)
                {
                    var j = new bool[a.panels + 1];
                    for (int k2 = 0; k2 <= a.panels; k2++)
                    {
                        if (!RunEnd(a, k2)) continue;
                        var p = a.post[k2];
                        foreach (var b in walls)
                        {
                            if (b.max.x < p.x - JoinM - 1f || b.min.x > p.x + JoinM + 1f || b.max.y < p.y - JoinM - 1f || b.min.y > p.y + JoinM + 1f) continue;
                            for (int q = 0; q <= b.panels && !j[k2]; q++)
                            {
                                if (b == a && Mathf.Abs(q - k2) <= 1) continue;
                                if (!Drawn(b, q)) continue;
                                if ((b.post[q] - p).sqrMagnitude < JoinM * JoinM) j[k2] = true;
                            }
                            if (j[k2]) break;
                        }
                    }
                    joined[a] = j;
                }
            }
            return joined.TryGetValue(w, out var jj) && k >= 0 && k < jj.Length && jj[k];
        }

        // ---- LAMPS (12-03): a freeway lamp never stands behind a wall ------------------------------------
        /// <summary>PSX_CITY_NOISEWALL_LAMPS=0: the old lamp places (behind the shoulder walls).</summary>
        public static bool LampsOn = System.Environment.GetEnvironmentVariable("PSX_CITY_NOISEWALL_LAMPS") != "0";
        /// <summary>A lamp on a shoulder wall's barrier: its pole's centre this far in front of the panel's line
        /// (the barrier's top runs 0.10-0.30 m in front of it; the pole 0.2 m square).</summary>
        public const float LampOnBarrierM = 0.25f;

        /// <summary>Does a drawn wall panel stand across the line from the road's drawn edge out to
        /// <paramref name="off"/> (+1.2 m: a foot standing in or just behind it)? 0: no; 1: a SHOULDER wall,
        /// <paramref name="onBarrier"/> = the plan place on its barrier's top at the middle of that panel, and
        /// <paramref name="wallOff"/> its distance out from the edge; 2: a SET-BACK wall, wallOff = the panel's
        /// distance out from the edge along the line.</summary>
        public static int LampAcross(CityMap map, Vector2 edge, Vector2 outw, float off, out Vector2 onBarrier, out float wallOff)
        {
            onBarrier = edge; wallOff = float.MaxValue;
            if (!On || !LampsOn || map == null) return 0;
            Load();
            // from 2 m inside the drawn edge (a seated shoulder wall stands 0.68 m past the carriageway's
            // nominal half width, which can lie inside the ribbon's drawn edge) out to the foot + 1.2 m
            const float inside = 4f;
            float reach = off + 1.2f + inside;
            edge -= outw * inside;
            var end = edge + outw * reach;
            var lo = Vector2.Min(edge, end) - Vector2.one * 6f; var hi = Vector2.Max(edge, end) + Vector2.one * 6f;
            int kind = 0;
            float best = float.MaxValue;
            foreach (var w in walls)
            {
                if (w.max.x < lo.x || w.max.y < lo.y || w.min.x > hi.x || w.min.y > hi.y) continue;
                Solve(map, w);
                for (int k = 0; k < w.panels; k++)
                {
                    if (!w.clear[k]) continue;
                    Vector2 a = w.post[k], b = w.post[k + 1];
                    // segment edge->end against a->b (each widened by the post's half along at its ends)
                    var d1 = end - edge; var d2 = b - a;
                    float den = d1.x * d2.y - d1.y * d2.x;
                    if (Mathf.Abs(den) < 1e-6f) continue;
                    var e0 = a - edge;
                    float t = (e0.x * d2.y - e0.y * d2.x) / den;     // along the lamp's line, 0..1
                    float u = (e0.x * d1.y - e0.y * d1.x) / den;     // along the panel
                    float L = d2.magnitude;
                    // (a run's end: a foot a metre past the end post, behind the wall's line, still counts)
                    float pad = (PostHalfAlong + 1.0f) / Mathf.Max(L, 1e-3f);
                    if (t < 0f || t > 1f || u < -pad || u > 1f + pad) continue;
                    float dist = t * reach - inside;
                    if (dist >= best) continue;
                    best = dist;
                    kind = w.kind == KindShoulder ? 1 : 2;
                    var mid = (a + b) * 0.5f;
                    var front = new Vector2(-d2.y, d2.x) / Mathf.Max(L, 1e-3f) * w.side;
                    if (Vector2.Dot(edge - mid, front) < 0f) front = -front;   // toward this road
                    onBarrier = mid + front * LampOnBarrierM;
                    wallOff = dist;
                }
            }
            return kind;
        }

        // ---- statistics (the hand-back's numbers) ----------------------------------------------------------
        public static int StatTiles, StatPanels, StatTris;
        public static float StatMetres;
        public static double StatMs;
        public static readonly List<string> TileLog = new List<string>();

        /// <summary>Every wall's solve: metres drawn and left out (by why), by kind.</summary>
        public static string Census(CityMap map)
        {
            Load();
            var inv = CultureInfo.InvariantCulture;
            var sb = new System.Text.StringBuilder();
            float drawn = 0f, cut = 0f, shoulder = 0f, setback = 0f;
            var tiles = new HashSet<long>();
            foreach (var w in walls)
            {
                Solve(map, w);
                float d = 0f; int runs = 0;
                for (int k = 0; k < w.panels; k++)
                {
                    float L = Vector2.Distance(w.post[k], w.post[k + 1]);
                    if (w.clear[k])
                    {
                        d += L;
                        if (k == 0 || !w.clear[k - 1]) runs++;
                        tiles.Add(TileKey(w.post[k]));
                    }
                    else cut += L;
                }
                drawn += d;
                if (w.kind == KindShoulder) shoulder += d; else setback += d;
                sb.Append(string.Format(inv, "  wall w{0}: {1:0} m mapped, {2:0} m drawn in {3} run(s), {4} ({5}), median {6:0.0} m past a highway's edge, tag height {7}, first post ({8:0.0}, {9:0.0})\n",
                    w.id, w.length, d, runs, w.kind == KindShoulder ? "SHOULDER grey on barrier" : "SET-BACK brick red", w.side > 0 ? "front left" : "front right",
                    w.medianPast, w.tagH, w.post[0].x, w.post[0].y));
            }
            return string.Format(inv, "NOISE WALLS: {0} walls, {1:0} m drawn ({2:0} m shoulder grey, {3:0} m set-back red), {4:0} m left out at roads / ramps / decks / short runs, {5} tiles own panels\n",
                walls.Length, drawn, shoulder, setback, cut, tiles.Count) + sb;
        }

        static long TileKey(Vector2 p) => ((long)Mathf.FloorToInt(p.x / CityMeshes.TileSize) << 32) ^ (uint)Mathf.FloorToInt(p.y / CityMeshes.TileSize);

        // ---- the roadside mask ---------------------------------------------------------------------------------
        /// <summary>Keep trees, poles and signs off every drawn wall's
        /// footprint (the panel, its posts and, on the shoulder, its barrier)
        /// plus a metre: nothing grows through it; the trees behind stand.</summary>
        public static void MarkOccupancy(CityMap map, RoadsideOccupancy o, int tx, int tz)
        {
            if (!On || map == null) return;
            Load();
            var min = new Vector2(tx * CityMeshes.TileSize, tz * CityMeshes.TileSize) - Vector2.one * 20f;
            var max = min + Vector2.one * (CityMeshes.TileSize + 40f);
            foreach (var w in walls)
            {
                if (w.max.x < min.x || w.max.y < min.y || w.min.x > max.x || w.min.y > max.y) continue;
                Solve(map, w);
                float half = PanelT * 0.5f + PostProud + 1.0f;
                for (int k = 0; k < w.panels; k++)
                {
                    if (!w.clear[k]) continue;
                    var a = w.post[k]; var b = w.post[k + 1];
                    if (w.kind == KindShoulder)
                    {
                        // the barrier stands in front: the mask's centre moves out half its width
                        var d = (b - a).normalized; var front = new Vector2(-d.y, d.x) * w.side;
                        o.MarkCapsule(a + front * (BarFootW * 0.5f), b + front * (BarFootW * 0.5f), half + BarFootW * 0.5f, RoadsideOccupancy.Other);
                    }
                    else o.MarkCapsule(a, b, half, RoadsideOccupancy.Other);
                }
            }
        }

        // ---- the tile's mesh ---------------------------------------------------------------------------------
        static readonly List<Vector3> V = new List<Vector3>(2048);
        static readonly List<Vector2> UV = new List<Vector2>(2048);
        static readonly List<Color32> C = new List<Color32>(2048);
        static readonly List<int>[] T = { new List<int>(3072), new List<int>(3072) };
        static Vector3 org;

        static Vector3 P(Vector2 plan, float y) => new Vector3(plan.x - org.x, y, plan.y - org.z);

        /// <summary>A quad facing <paramref name="facing"/> (CityMeshes.Bucket.Face's rule).</summary>
        static void Quad(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 facing, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud, Color32 col)
        {
            if (Vector3.Dot(Vector3.Cross(c - a, b - a), facing) < 0f) { var t = b; b = d; d = t; var tu = ub; ub = ud; ud = tu; }
            int i = V.Count;
            V.Add(a); V.Add(b); V.Add(c); V.Add(d);
            UV.Add(ua); UV.Add(ub); UV.Add(uc); UV.Add(ud);
            C.Add(col); C.Add(col); C.Add(col); C.Add(col);
            var tl = T[sub];
            tl.Add(i); tl.Add(i + 2); tl.Add(i + 1);
            tl.Add(i); tl.Add(i + 3); tl.Add(i + 2);
        }

        /// <summary>A vertical face from plan a to plan b between y0 and y1 (each end
        /// its own), facing <paramref name="facing"/>, mapped in world metres:
        /// u from the along coordinates ua, ub, v straight up.</summary>
        static void Face(int sub, Vector2 a, Vector2 b, float ay0, float ay1, float by0, float by1, Vector2 facing, float ua, float ub, Vector2 rep, Color32 col)
        {
            Quad(sub, P(a, ay0), P(a, ay1), P(b, by1), P(b, by0), new Vector3(facing.x, 0f, facing.y),
                 new Vector2(ua / rep.x, ay0 / rep.y), new Vector2(ua / rep.x, ay1 / rep.y), new Vector2(ub / rep.x, by1 / rep.y), new Vector2(ub / rep.x, by0 / rep.y), col);
        }

        /// <summary>A level top from the four plan corners at y (a b along the front, c d the back).</summary>
        static void Top(int sub, Vector2 a, Vector2 b, Vector2 c, Vector2 d, float ya, float yb, float sa, float sb, Vector2 rep, Color32 col)
        {
            Quad(sub, P(a, ya), P(b, yb), P(c, yb), P(d, ya), Vector3.up,
                 new Vector2(sa / rep.x, 0f), new Vector2(sb / rep.x, 0f), new Vector2(sb / rep.x, 0.25f / rep.y), new Vector2(sa / rep.x, 0.25f / rep.y), col);
        }

        /// <summary>A closed box (four sides and a top) round plan centre c, axes u (along) and f (front).</summary>
        static void Box(int sub, Vector2 c, Vector2 u, Vector2 f, float hu, float hf, float y0, float y1, float sAlong, Vector2 rep, Color32 col)
        {
            Vector2 p00 = c - u * hu - f * hf, p10 = c + u * hu - f * hf, p11 = c + u * hu + f * hf, p01 = c - u * hu + f * hf;
            Face(sub, p01, p11, y0, y1, y0, y1, f, sAlong - hu, sAlong + hu, rep, col);    // front
            Face(sub, p00, p10, y0, y1, y0, y1, -f, sAlong - hu, sAlong + hu, rep, col);   // back
            Face(sub, p10, p11, y0, y1, y0, y1, u, sAlong, sAlong + 2f * hf, rep, col);    // the far side
            Face(sub, p00, p01, y0, y1, y0, y1, -u, sAlong, sAlong + 2f * hf, rep, col);   // the near side
            Quad(sub, P(p00, y1), P(p10, y1), P(p11, y1), P(p01, y1), Vector3.up,
                 new Vector2((sAlong - hu) / rep.x, 0f), new Vector2((sAlong + hu) / rep.x, 0f), new Vector2((sAlong + hu) / rep.x, 2f * hf / rep.y), new Vector2((sAlong - hu) / rep.x, 2f * hf / rep.y), col);
        }

        static CityMap gMap;
        static CityMeshes.Trims gTrims;
        static Dictionary<long, List<CityBuildings.B>> gBld;

        /// <summary>The ground a wall stands on: the shared lattice; on the
        /// shoulder, never under the highway's own surface beside it (a wall on
        /// the road's fill stands at the shoulder's height).</summary>
        static float G(Wall w, Vector2 p)
        {
            float g = CityMeshes.SharedGroundAt(gMap, gTrims, gBld, p.x, p.y);
            if (w.kind == KindShoulder)
            {
                Roads(gMap, p, out _, out _, out float hp, out _, out int he, out float hs);
                if (he >= 0 && hp < ShoulderMaxM + 2f && !gMap.edges[he].ElevatedAt(hs))
                    g = Mathf.Max(g, gMap.edges[he].YAt(hs) - 0.05f - 0.04f * Mathf.Max(0f, hp));
            }
            return g;
        }

        struct PanelY { public bool on; public float bot, top, gA, gB; }

        static PanelY Panel(Wall w, int k)
        {
            var r = new PanelY();
            if (k < 0 || k >= w.panels || !w.clear[k]) return r;
            r.on = true;
            Vector2 a = w.post[k], b = w.post[k + 1];
            r.gA = G(w, a); r.gB = G(w, b);
            float gM = G(w, (a + b) * 0.5f);
            float lo = Mathf.Min(r.gA, Mathf.Min(r.gB, gM)), hi = Mathf.Max(r.gA, Mathf.Max(r.gB, gM));
            if (JoinsOn)
            {
                // (12-03 ends) five stations, and the bare lattice too: a shoulder panel's bottom reaches under the
                // ground behind a fill as well as the shoulder's (no daylight under it from the back)
                for (int q = 0; q <= 4; q++)
                {
                    var p = Vector2.Lerp(a, b, q * 0.25f);
                    float g = q == 0 ? r.gA : q == 4 ? r.gB : q == 2 ? gM : G(w, p);
                    hi = Mathf.Max(hi, g);
                    lo = Mathf.Min(lo, Mathf.Min(g, CityMeshes.SharedGroundAt(gMap, gTrims, gBld, p.x, p.y)));
                }
            }
            float H = w.tagH > 0.5f ? w.tagH : w.kind == KindShoulder ? ShoulderPanelH : SetBackPanelH;
            bool startEnd = (k == 0 || !w.clear[k - 1]), finishEnd = (k + 1 >= w.panels || !w.clear[k + 1]);
            if (JoinsOn && gMap != null)
            {
                if (startEnd && Joined(gMap, w, k)) startEnd = false;
                if (finishEnd && Joined(gMap, w, k + 1)) finishEnd = false;
            }
            bool end = startEnd || finishEnd;
            int runLen = 0;
            for (int q = k; q >= 0 && w.clear[q]; q--) runLen++;
            for (int q = k + 1; q < w.panels && w.clear[q]; q++) runLen++;
            if (end && runLen >= 4) H *= EndStep;
            float bar = w.kind == KindShoulder ? BarH : 0f;
            r.top = Mathf.Ceil((hi + bar + H) / StepM) * StepM;
            r.bot = lo - BuryM;
            return r;
        }

        /// <summary>Tools (CityNoiseWallsProbe): panel k's bottom and top as BuildTile solves them, and the
        /// least bare lattice under nine stations along it (no daylight: lattice &gt;= bottom).</summary>
        public static bool ProbePanel(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> buildings, Wall w, int k,
                                      out float bot, out float top, out float latticeMin, out float groundMax)
        {
            gMap = map; gTrims = trims; gBld = buildings;
            var y = Panel(w, k);
            bot = y.bot; top = y.top; latticeMin = float.MaxValue; groundMax = float.MinValue;
            if (y.on)
                for (int q = 0; q <= 8; q++)
                {
                    var p = Vector2.Lerp(w.post[k], w.post[k + 1], q / 8f);
                    latticeMin = Mathf.Min(latticeMin, CityMeshes.SharedGroundAt(map, trims, buildings, p.x, p.y));
                    groundMax = Mathf.Max(groundMax, G(w, p));
                }
            gMap = null; gTrims = null; gBld = null;
            return y.on;
        }

        /// <summary>The tile's noise walls (null: none, or the switch off).
        /// Times itself into the statistics.</summary>
        public static Mesh BuildTile(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> buildings, CityMeshes.TileMeshes tm, Vector2 min, Vector2 max)
        {
            if (!On || map == null) return null;
            Load();
            if (walls.Length == 0) return null;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            gMap = map; gTrims = trims; gBld = buildings;
            org = tm.origin;
            V.Clear(); UV.Clear(); C.Clear(); T[0].Clear(); T[1].Clear();
            int panels = 0; float metres = 0f;
            foreach (var w in walls)
            {
                if (w.max.x < min.x - 8f || w.max.y < min.y - 8f || w.min.x > max.x + 8f || w.min.y > max.y + 8f) continue;
                Solve(map, w);
                for (int k = 0; k <= w.panels; k++)
                {
                    var pk = w.post[k];
                    if (pk.x < min.x || pk.x >= max.x || pk.y < min.y || pk.y >= max.y) continue;
                    var prev = Panel(w, k - 1);
                    var cur = Panel(w, k);
                    if (cur.on) { EmitPanel(w, k, cur, prev); panels++; metres += Vector2.Distance(w.post[k], w.post[k + 1]); }
                    if (cur.on || prev.on) EmitPost(w, k, prev, cur);
                }
            }
            gMap = null; gTrims = null; gBld = null;
            Mesh m = null;
            if (V.Count > 0)
            {
                m = new Mesh { name = "noiseWalls" };
                if (V.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                m.SetVertices(V);
                m.SetUVs(0, UV);
                m.SetColors(C);
                m.subMeshCount = 2;
                m.SetTriangles(T[0], 0);
                m.SetTriangles(T[1], 1);
                m.RecalculateNormals();
                m.RecalculateBounds();
                int tris = (T[0].Count + T[1].Count) / 3;
                StatTiles++; StatPanels += panels; StatMetres += metres; StatTris += tris;
                double ms = clock.Elapsed.TotalMilliseconds;
                StatMs += ms;
                TileLog.Add(string.Format(CultureInfo.InvariantCulture, "tile {0} {1}: {2} panels {3:0} m, {4} tris, {5} verts, {6:0.00} ms",
                    Mathf.FloorToInt(min.x / CityMeshes.TileSize), Mathf.FloorToInt(min.y / CityMeshes.TileSize), panels, metres, tris, V.Count, ms));
            }
            return m;
        }

        /// <summary>The panel from post k to k+1: both faces level from its bottom to its top, its cap,
        /// and on the shoulder the safety barrier in front (its top following the ground post to post,
        /// mitred at the posts so a bend leaves no gap, capped where the run ends).</summary>
        static void EmitPanel(Wall w, int k, PanelY y, PanelY prev)
        {
            Vector2 a = w.post[k], b = w.post[k + 1];
            var u = (b - a).normalized;
            var f = new Vector2(-u.y, u.x) * w.side;   // the front: toward the road
            float sa = w.length * k / w.panels, sb = w.length * (k + 1) / w.panels;
            bool red = w.kind == KindSetBack;
            int sub = red ? SubBrick : SubConcrete;
            var rep = red ? PanelRep : ConcreteRep;
            if (red) { float sh = PanelShift(w, k); sa += sh; sb += sh; }
            var tint = red ? TintBrick : TintNeutral;
            float ht = PanelT * 0.5f;
            Face(sub, a + f * ht, b + f * ht, y.bot, y.top, y.bot, y.top, f, sa, sb, rep, tint);
            Face(sub, a - f * ht, b - f * ht, y.bot, y.top, y.bot, y.top, -f, sa, sb, rep, tint);
            // the cap: a level box over the panel, its ends inside the posts
            float hc = ht + CapOver;
            Vector2 ca = a, cb = b;
            Face(sub, ca + f * hc, cb + f * hc, y.top, y.top + CapH, y.top, y.top + CapH, f, sa, sb, rep, red ? TintCap : TintNeutral);
            Face(sub, ca - f * hc, cb - f * hc, y.top, y.top + CapH, y.top, y.top + CapH, -f, sa, sb, rep, red ? TintCap : TintNeutral);
            Top(sub, ca + f * hc, cb + f * hc, cb - f * hc, ca - f * hc, y.top + CapH, y.top + CapH, sa, sb, rep, red ? TintCap : TintNeutral);
            // (the panel's own top lies under the cap; its ends inside the posts)
            if (w.kind == KindShoulder) EmitBarrier(w, k, y, prev, a, b, f, sa, sb);
        }

        static Vector2 Front(Wall w, int k)
        {
            var d = w.post[Mathf.Min(k + 1, w.panels)] - w.post[Mathf.Max(k - 1, 0)];
            var u = d.normalized;
            return new Vector2(-u.y, u.x) * w.side;
        }

        static void EmitBarrier(Wall w, int k, PanelY y, PanelY prev, Vector2 a, Vector2 b, Vector2 f, float sa, float sb)
        {
            // at a post inside a run the barrier's section stands square to the bend (mitred); at a run end square to the panel
            bool startEnd = !prev.on, endEnd = k + 1 >= w.panels || !w.clear[k + 1];
            Vector2 fa = startEnd ? f : Front(w, k), fb = endEnd ? f : Front(w, k + 1);
            float ht = PanelT * 0.5f;
            Vector2 aFoot = a + fa * (ht + BarFootW), aTop = a + fa * (ht + BarTopW), aBack = a + fa * ht;
            Vector2 bFoot = b + fb * (ht + BarFootW), bTop = b + fb * (ht + BarTopW), bBack = b + fb * ht;
            float aY0 = y.gA - BarBuryM, aY1 = y.gA + BarH, bY0 = y.gB - BarBuryM, bY1 = y.gB + BarH;
            const int sub = SubConcrete;
            var rep = ConcreteRep;
            // the sloped traffic face, foot to top
            var nrm = new Vector3(f.x, 0.35f, f.y);
            Quad(sub, P(aFoot, aY0), P(aTop, aY1), P(bTop, bY1), P(bFoot, bY0), nrm,
                 new Vector2(sa / rep.x, aY0 / rep.y), new Vector2(sa / rep.x, aY1 / rep.y), new Vector2(sb / rep.x, bY1 / rep.y), new Vector2(sb / rep.x, bY0 / rep.y), TintNeutral);
            // its top, from the traffic face back to the panel
            Quad(sub, P(aTop, aY1), P(bTop, bY1), P(bBack, bY1), P(aBack, aY1), Vector3.up,
                 new Vector2(sa / rep.x, 0f), new Vector2(sb / rep.x, 0f), new Vector2(sb / rep.x, BarTopW / rep.y), new Vector2(sa / rep.x, BarTopW / rep.y), TintNeutral);
            // closed where the run ends
            var ua = (b - a).normalized;
            if (startEnd)
                Quad(sub, P(aBack, aY0), P(aBack, aY1), P(aTop, aY1), P(aFoot, aY0), new Vector3(-ua.x, 0f, -ua.y),
                     new Vector2(0f, aY0 / rep.y), new Vector2(0f, aY1 / rep.y), new Vector2(BarTopW / rep.x, aY1 / rep.y), new Vector2(BarFootW / rep.x, aY0 / rep.y), TintNeutral);
            if (endEnd)
                Quad(sub, P(bBack, bY0), P(bBack, bY1), P(bTop, bY1), P(bFoot, bY0), new Vector3(ua.x, 0f, ua.y),
                     new Vector2(0f, bY0 / rep.y), new Vector2(0f, bY1 / rep.y), new Vector2(BarTopW / rep.x, bY1 / rep.y), new Vector2(BarFootW / rep.x, bY0 / rep.y), TintNeutral);
        }

        /// <summary>Post k: a closed box square to the line's mean direction there, standing
        /// out of both faces, from under the lower panel's bottom to over the higher cap.</summary>
        static void EmitPost(Wall w, int k, PanelY prev, PanelY cur)
        {
            var c = w.post[k];
            var d = w.post[Mathf.Min(k + 1, w.panels)] - w.post[Mathf.Max(k - 1, 0)];
            var u = d.normalized;
            var f = new Vector2(-u.y, u.x) * w.side;
            float y0 = Mathf.Min(prev.on ? prev.bot : float.MaxValue, cur.on ? cur.bot : float.MaxValue);
            float y1 = Mathf.Max(prev.on ? prev.top : float.MinValue, cur.on ? cur.top : float.MinValue) + CapH + PostOverCap;
            bool red = w.kind == KindSetBack;
            float s = w.length * k / w.panels;
            Box(red ? SubBrick : SubConcrete, c, u, f, PostHalfAlong, PanelT * 0.5f + PostProud, y0, y1, s, red ? PanelRep : ConcreteRep, red ? TintBrick : TintNeutral);
        }
    }
}
