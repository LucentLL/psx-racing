using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  NO POLE IN FRONT OF A MEDIAN'S END (MEDIANS-1225). The test a signal pole's foot passes knows the roads' own pavement and the junction's
    //  slab. It does not know the asphalt the medians' pass lays between the two halves of a divided road, from the junction to the island's
    //  nose: that was free land to it, and seven signal poles of the city stood there, solid, up to 39 ft from the nearest curb (East W.T.
    //  Harris Boulevard at Idlewild Road, PC142 and PC143).
    //  THE RULE    between the two halves a foot stands on the ISLAND, 2 ft inside its curb on every side, or not there. The walk that looks for
    //              the corner then goes on to the first clear spot, which is the median behind its nose or the curb.
    //  HOW         the strip is read as the bake reads it (MsSolve) in a small window round the foot, with the tile's own reading put aside.
    //  PSX_CITY_POLEFOOT: on, 0 = off (nothing is read, the tiles as before). Baked tiles only, like the signals.
    // ======================================================================
    public static partial class CityMeshes
    {
        public static readonly bool PoleFootOn = System.Environment.GetEnvironmentVariable("PSX_CITY_POLEFOOT") != "0";
        public static int PfAsked, PfRefused; const float PfKeepM = 0.61f;

        sealed class PfState
        {
            public List<MsPiece> pieces = new List<MsPiece>(512); public Dictionary<long, List<int>> grid = new Dictionary<long, List<int>>(), stripGrid = new Dictionary<long, List<int>>(); public HashSet<int> haveE = new HashSet<int>(), haveN = new HashSet<int>();
            public List<MsRun> runs = new List<MsRun>(); public Dictionary<int, List<Vector2>> mine = new Dictionary<int, List<Vector2>>(), left = new Dictionary<int, List<Vector2>>(); public List<(Vector2 a, Vector2 b)> tracks = new List<(Vector2, Vector2)>(), rails = new List<(Vector2, Vector2)>();
            public List<Vector3[]> strips = new List<Vector3[]>(64); public List<CiIsland> ci = new List<CiIsland>(); public List<IpPiece> ip = new List<IpPiece>(); public bool solved; public System.Action<string> trace;
        }
        static PfState pfSpare; static readonly Dictionary<long, bool> pfDone = new Dictionary<long, bool>(); static object pfFor; static readonly HashSet<int> pfSegs = new HashSet<int>();
        /// <summary>The tile's own reading of its medians aside, the spare one in its place (and back).</summary>
        static void PfSwap()
        {
            var q = pfSpare ??= new PfState(); (msPieces, q.pieces) = (q.pieces, msPieces); (msGrid, q.grid) = (q.grid, msGrid); (msStripGrid, q.stripGrid) = (q.stripGrid, msStripGrid); (msHaveE, q.haveE) = (q.haveE, msHaveE); (msHaveN, q.haveN) = (q.haveN, msHaveN);
            (msRuns, q.runs) = (q.runs, msRuns); (msMine, q.mine) = (q.mine, msMine); (msLeft, q.left) = (q.left, msLeft); (msTracks, q.tracks) = (q.tracks, msTracks); (msRails, q.rails) = (q.rails, msRails); (msStrips, q.strips) = (q.strips, msStrips); (ciNow, q.ci) = (q.ci, ciNow); (ipNow, q.ip) = (q.ip, ipNow); (msSolved, q.solved) = (q.solved, msSolved); (MsTrace, q.trace) = (q.trace, MsTrace);
        }

        /// <summary>Would a pole of radius r at f stand on asphalt between the two halves of a divided road, or less than 2 ft inside the island's curb?</summary>
        public static bool FootOnRoad(CityMap map, Trims trims, Vector2 f, float r)
        {
            if (!MedianSolidOn || !CurbMedianOn || map == null || trims == null) return false; MsChains(map); pfSegs.Clear(); map.EdgeSegsInRect(f - Vector2.one * MsMaxM, f + Vector2.one * MsMaxM, pfSegs); bool split = false; foreach (int pk in pfSegs) if (msOf[pk >> 12] != null) { split = true; break; } if (!split) return false;
            if (!ReferenceEquals(pfFor, trims)) { pfFor = trims; pfDone.Clear(); } long key = ((long)Mathf.RoundToInt(f.x * 20f) << 34) ^ ((long)(uint)Mathf.RoundToInt(f.y * 20f) << 4) ^ Mathf.RoundToInt(r * 20f); if (pfDone.TryGetValue(key, out bool was)) return was;
            PfAsked++; bool bad = PfWhy(map, trims, f, r) != 0;
            if (bad) PfRefused++; if (pfDone.Count > 60000) pfDone.Clear(); pfDone[key] = bad; return bad;
        }
        /// <summary>Why not: 0 it may stand there; the foot itself on G a gore, O an opening, S the strip where the halves meet, K the curb or the gutter; g o s k the same less than 2 ft beside it; P p a road's own pavement.</summary>
        internal static char PfWhy(CityMap map, Trims trims, Vector2 f, float r)
        {
            PfRead(map, trims, f); byte at = PfAt(f, out _); if (at == 2) return pfWhat; if (at == 0 && !float.IsNaN(PfPaveY(map, trims, f))) return 'P';
            // (beside the foot: asphalt or the curb; where the island runs over into open land there is nothing to keep off)
            for (int k = 0; k < 8; k++) { float w = k * Mathf.PI / 4f; if (PfAt(f + new Vector2(Mathf.Cos(w), Mathf.Sin(w)) * (PfKeepM + r), out _) == 2) return char.ToLowerInvariant(pfWhat); }
            return (char)0;
        }
        static char pfWhat;
        /// <summary>The asphalt the medians' pass lays in an opening between two halves, under a point: its height. For the crosswalk's bars, which know only the junction's own slab (LANES-144).</summary>
        internal static bool PfOpenY(CityMap map, Trims trims, Vector2 q, out float y) { y = 0f; if (!MedianSolidOn || !CurbMedianOn) return false; MsChains(map); PfRead(map, trims, q); return PfAt(q, out y) == 2 && !float.IsNaN(y); }

        const float PfCell = 8f; static (int x, int z) pfCell = (int.MinValue, 0); static object pfCellFor;
        /// <summary>The strips round a point into the spare state (kept: the next point is most often in the same cell).</summary>
        static void PfRead(CityMap map, Trims trims, Vector2 p)
        {
            var c = (Mathf.FloorToInt(p.x / PfCell), Mathf.FloorToInt(p.y / PfCell)); if (pfCell == c && ReferenceEquals(pfCellFor, trims)) return; pfCell = (int.MinValue, 0); var lo = new Vector2(c.Item1, c.Item2) * PfCell; var tr = SurfaceTrims(map, trims); PfSwap();
            try { MsSolve(map, tr, lo, lo + Vector2.one * PfCell, false); } finally { PfSwap(); }
            pfCell = c; pfCellFor = trims;
        }
        /// <summary>A road's own pavement (or a slab's) under a point: its height, NaN without.</summary>
        static float PfPaveY(CityMap map, Trims trims, Vector2 f) { var tr = SurfaceTrims(map, trims); PfSwap(); try { MsGather(map, tr, f - Vector2.one * 3f, f + Vector2.one * 3f); return CiRoadY(f); } finally { PfSwap(); } }
        /// <summary>The strips read: 0 none here, 1 an island inside its curb line (or a wide median's level lawn, without a curb), 2 asphalt.</summary>
        static byte PfAt(Vector2 p, out float y)
        {
            byte best = 0; y = float.NaN; if (pfSpare == null) return 0; if (pfSpare.ip.Count > 0) { byte on = IpAt(p, pfSpare.ip); if (on == 1) return 1; if (on == 2) { pfWhat = 'K'; return 2; } }
            foreach (var R in pfSpare.runs)
            {
                if (R.caps != null) foreach (var q in R.caps)
                {
                    if (q.gore != null) foreach (var g in q.gore) if (InTri2(p, g[0], g[1], g[2]) || InTri2(p, g[0], g[2], g[3])) { y = PfY(p, g[0], g[1], g[2], g[3]); pfWhat = 'G'; return 2; }
                    for (int k = 0; k < q.p.Length; k++) if (InTri2(p, q.mid, q.p[k], q.p[(k + 1) % q.p.Length])) best = 1;
                }
                if (R.gores != null) foreach (var g in R.gores) if (InTri2(p, g[0], g[1], g[2]) || InTri2(p, g[0], g[2], g[3])) { y = PfY(p, g[0], g[1], g[2], g[3]); pfWhat = 'G'; return 2; }
                for (int i = 0; i + 1 < R.n; i++)
                {
                    if (NotchOn && CityParts.Here(R.P[i]) && PfGap(R, i) && InTri2(p, R.V(i, 0f, 0f), R.V(i, R.D[i], 0f), R.V(i + 1, R.D[i + 1], 0f)) | InTri2(p, R.V(i, 0f, 0f), R.V(i + 1, R.D[i + 1], 0f), R.V(i + 1, 0f, 0f))) { y = float.NaN; pfWhat = 'O'; return 2; }
                    if (R.st[i] == MsNone || R.st[i + 1] == MsNone || (R.st[i] == MsShut && R.st[i + 1] == MsShut)) continue; Vector3 a = R.V(i, R.ra[i], 0f), b = R.V(i, R.rb[i], 0f), c = R.V(i + 1, R.rb[i + 1], 0f), d = R.V(i + 1, R.ra[i + 1], 0f); if (!InTri2(p, a, b, c) && !InTri2(p, a, c, d)) continue;
                    bool isle = R.st[i] == MsIsland && R.st[i + 1] == MsIsland && ((R.k[i] > 0.9f && R.k[i + 1] > 0.9f) || (R.k[i] <= 0f && R.k[i + 1] <= 0f)); if (isle) { a = R.V(i, R.eA[i], 0f); b = R.V(i, R.eB[i], 0f); c = R.V(i + 1, R.eB[i + 1], 0f); d = R.V(i + 1, R.eA[i + 1], 0f); isle = InTri2(p, a, b, c) || InTri2(p, a, c, d); }
                    if (!isle && !R.sub && !(R.track != null && R.track[i] != 0)) { y = PfY(p, R.V(i, R.ra[i], -MsDrop), R.V(i, R.rb[i], -MsDrop), R.V(i + 1, R.rb[i + 1], -MsDrop), R.V(i + 1, R.ra[i + 1], -MsDrop)); pfWhat = R.st[i] == MsIsland && R.st[i + 1] == MsIsland ? 'K' : R.st[i] == MsShut || R.st[i + 1] == MsShut ? 'S' : 'O'; return 2; } if (isle) best = 1;
                }
            }
            return best;
        }
        /// <summary>(MEDIANS-145) A metre or two that counts as open land between two stretches of an opening is the middle of the crossing all the same: a pole with a mast arm stood there in the way of the left turns
        /// (West Arrowood Road at the I-77 ramps, in PC143 and PC144).</summary>
        static bool PfGap(MsRun R, int i)
        {
            if (R.st[i] != MsNone && R.st[i + 1] != MsNone || R.tw[i] < 0 || R.tw[i + 1] < 0) return false; int a = i, b = i + 1; while (a >= 0 && R.st[a] == MsNone && i - a < 5) a--; while (b < R.n && R.st[b] == MsNone && b - i < 6) b++; return a >= 0 && b < R.n && b - a <= 5 && R.st[a] == MsOpen && R.st[b] == MsOpen;
        }
        /// <summary>The height of a four-cornered piece at a point (its two triangles).</summary>
        static float PfY(Vector2 p, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            if (!InTri2(p, a, b, c)) b = d; float det = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z); if (Mathf.Abs(det) < 1e-6f) return 0.5f * (a.y + c.y);
            float u = ((p.x - a.x) * (c.z - a.z) - (c.x - a.x) * (p.y - a.z)) / det, v = ((b.x - a.x) * (p.y - a.z) - (p.x - a.x) * (b.z - a.z)) / det; return a.y + u * (b.y - a.y) + v * (c.y - a.y);
        }
        /// <summary>Tools: the main streets' benches, bins and planters (EmitStreetFurniture's own walk), each with what the foot rule says of its place (0: free).</summary>
        public static void FurnitureFeet(CityMap map, Trims trims, System.Action<Vector2, int, int, char> each)
        {
            foreach (var e in map.edges)
            {
                if (StreetDressOf(map, e) != DressMain || !StreetTreePlan(map, trims, e, out float lo, out float step, out int n) || n < 2) continue;
                for (int k = 0; k < n; k++) for (int side = -1; side <= 1; side += 2)
                {
                    int what = (k + (side > 0 ? 2 : 0)) & 3; if (what != 1 && what != 3) continue; float s = lo + (k + 0.75f) * step; if (s > e.length - 2f) continue;
                    RoadsideOccupancy.RoadEdgeAt(e, trims, s, out var c, out var right, out float hl, out float hr); var p = c + right * side * ((side > 0 ? hr : hl) + TreeOutM + 0.15f);
                    if (FurnitureFits(map, trims, e, s, p, e.TangentAt(s), 1.3f)) each(p, e.index, what, PfWhyAt(map, trims, p, 0.35f));
                }
            }
        }
        /// <summary>Tools: a car park's own asphalt.</summary>
        public static bool LotAt(CityMap map, Vector2 q) => LotsOn && LotPavementAt(map, q) >= 0;
        public static char PfWhyAt(CityMap map, Trims trims, Vector2 f, float r) { MsChains(map); return PfWhy(map, trims, f, r); }
        /// <summary>Tools: what is read at a place.</summary>
        public static string PfSay(CityMap map, Trims trims, Vector2 f, float r)
        {
            MsChains(map); var sb = new System.Text.StringBuilder(); pfCell = (int.MinValue, 0); (pfSpare ??= new PfState()).trace = MsTrace; PfRead(map, trims, f); pfSpare.trace = null; byte at = PfAt(f, out float oy); float py = PfPaveY(map, trims, f);
            {
                sb.Append(string.Format(System.Globalization.CultureInfo.InvariantCulture, "strip {0} {3:0.00}, a road's own pavement {1:0.00}, {2} runs;", at == 0 ? "none" : at == 1 ? "island" : "asphalt", py, pfSpare.runs.Count, oy));
                foreach (var R in pfSpare.runs)
                {
                    int bi = -1; float bd = 1e9f; for (int i = 0; i < R.n; i++) { if (R.tw[i] < 0) continue; float g = Vector2.Dot(f - R.P[i], R.N[i]), d = Mathf.Abs(Vector2.Dot(f - R.P[i], new Vector2(R.N[i].y, -R.N[i].x))); if (g < -1f || g > R.D[i] + 1f) continue; if (d < bd) { bd = d; bi = i; } } if (bi < 0 || bd > 3f) continue;
                    sb.Append(string.Format(System.Globalization.CultureInfo.InvariantCulture, " e{0}/e{1}{2} across {3:0.0} of {4:0.0} m:", R.e[bi], R.tw[bi], R.sub ? " (beside a track)" : "", Vector2.Dot(f - R.P[bi], R.N[bi]), R.D[bi])); for (int i = Mathf.Max(0, bi - 30); i < Mathf.Min(R.n, bi + 31); i += 3) sb.Append(i <= bi && i + 3 > bi ? " [" : " ").Append(R.st[i] == MsNone ? (R.wide[i] ? "w" : "-") : R.st[i] == MsIsland ? "I" + (R.rb[i] - R.ra[i]).ToString("0", System.Globalization.CultureInfo.InvariantCulture) : R.st[i] == MsOpen ? "o" + (R.rb[i] - R.ra[i]).ToString("0", System.Globalization.CultureInfo.InvariantCulture) : "s").Append(i <= bi && i + 3 > bi ? "]" : "");
                }
            }
            return sb.ToString();
        }
    }
}
