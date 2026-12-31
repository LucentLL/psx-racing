using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing.City
{
    public static partial class CityMeshes
    {
        // ==================================================================
        //  THE ROAD'S PAINT AS THE OVERHEAD PHOTO SHOWS IT (2026-12-26, PSX_CITY_PAINTPLAN=1; off: the tiles as before)
        //
        //  Resources/charlotte_paintplan.bytes ("PPLN" v1, tools/city/roadpaint; read off photos, staged like the lane plan):
        //  zones (convex polygons, map meters) and in them the paint, each shape a convex polygon with its color and direction.
        //  In a zone the generator's own paint goes (its line columns become the asphalt beside them, the signals' bars and guide
        //  lines are left out: PpSignals) and the plan's shapes are CUT INTO the finished road: same plane, same texture, nothing
        //  lies on top. A cut leaves corners on the edges of its neighbors; the old triangle stays 3 cm below, so no crack shows.
        //  What a car drives on is the road as it was before the cuts (TileMeshes.roadsCollider).
        // ==================================================================
        public static bool PaintPlanOn = System.Environment.GetEnvironmentVariable("PSX_CITY_PAINTPLAN") == "1";
        public static int PpZones, PpShapes, PpTrisBefore, PpTrisAfter, PpCutTris, PpPaintTris, PpErased, PpSignalTris, PpRows;

        sealed class PpShape { public Vector2[] p; public bool yellow; public Vector2 at, dir; public float half, v0, x0, x1, z0, z1, y; public bool leveled, stroke; }
        static List<PpShape> ppZones, ppShapes; static List<Vector2[]> ppLines, ppLanes, ppBars, ppCurbs = new List<Vector2[]>();   // the lines between lanes; the middle of every traffic lane in driving direction; the stop bars
        static readonly List<PpShape> ppZ = new List<PpShape>(), ppS = new List<PpShape>();
        struct PpNew { public int a, b, c; public float wa, wb, wc; }
        static readonly Dictionary<int, (int n0, List<PpNew> add)> ppNew = new Dictionary<int, (int, List<PpNew>)>();
        const float PpUnderM = 0.03f, PpMinArea = 2e-5f;

        static bool PpLoad()
        {
            if (ppZones != null) return ppZones.Count > 0;
            ppZones = new List<PpShape>(); ppShapes = new List<PpShape>(); opStrokes.Clear();
            var ta = Resources.Load<TextAsset>("charlotte_paintplan"); if (ta == null) return false;
            try
            {
                using (var r = new System.IO.BinaryReader(new System.IO.MemoryStream(ta.bytes)))
                {
                    if (r.ReadUInt32() != 0x4E4C5050u || r.ReadInt32() != 1) throw new System.Exception("not a PPLN v1 file");
                    for (int pass = 0; pass < 2; pass++)
                        for (int n = r.ReadInt32(); n > 0; n--)
                        {
                            var s = new PpShape { p = new Vector2[r.ReadByte()] }; int how = r.ReadByte(); s.yellow = (how & 1) != 0; s.stroke = (how & 2) != 0;   // (MEDIANS 145) 2: a stroke of a chevron or of hatching, painted without a zone (CityMeshes.OnePaint.cs)
                            Vector2 V() => new Vector2(r.ReadSingle(), r.ReadSingle()) * CityMap.LayoutScale;
                            for (int k = 0; k < s.p.Length; k++) s.p[k] = V();
                            float a = 0f; for (int k = 1; k + 1 < s.p.Length; k++) { var u = s.p[k] - s.p[0]; var w = s.p[k + 1] - s.p[0]; a += u.x * w.y - w.x * u.y; }   // from a corner: at 11 km the products of two places are off by more than a shape's area
                            if (a < 0f) System.Array.Reverse(s.p);   // anticlockwise: inside lies to the left
                            s.at = V(); s.dir = new Vector2(r.ReadSingle(), r.ReadSingle()); s.half = r.ReadSingle(); s.v0 = r.ReadSingle();
                            s.x0 = s.z0 = float.MaxValue; s.x1 = s.z1 = float.MinValue;
                            foreach (var q in s.p) { s.x0 = Mathf.Min(s.x0, q.x); s.x1 = Mathf.Max(s.x1, q.x); s.z0 = Mathf.Min(s.z0, q.y); s.z1 = Mathf.Max(s.z1, q.y); }
                            if (s.stroke) { if (OnePaintOn) opStrokes.Add(s); continue; }
                            (pass == 0 ? ppZones : ppShapes).Add(s);
                        }
                    List<Vector2[]> Curves()
                    {
                        var o = new List<Vector2[]>(); if (r.BaseStream.Position >= r.BaseStream.Length) return o;
                        for (int n = r.ReadInt32(); n > 0; n--) { var l = new Vector2[r.ReadInt32()]; for (int k = 0; k < l.Length; k++) l[k] = new Vector2(r.ReadSingle(), r.ReadSingle()) * CityMap.LayoutScale; o.Add(l); }
                        return o;
                    }
                    ppLines = Curves(); ppLanes = Curves(); ppBars = Curves(); ppCurbs = Curves();
                }
            }
            catch (System.Exception ex) { Debug.LogWarning("[City] charlotte_paintplan.bytes not used: " + ex.Message); ppZones.Clear(); ppShapes.Clear(); return false; }
            PpZones = ppZones.Count; PpShapes = ppShapes.Count;
            Debug.Log($"[City] paint plan: {PpZones} zones, {PpShapes} shapes");
            return PpZones > 0;
        }

        /// <summary>Is a place (map meters) in a zone whose paint is the plan's?</summary>
        public static bool PpZoneAt(Vector2 p)
        {
            if (!PaintPlanOn || !PpLoad()) return false;
            foreach (var z in ppZones)
            {
                if (p.x < z.x0 || p.x > z.x1 || p.y < z.z0 || p.y > z.z1) continue;
                bool inside = true;
                for (int k = 0; k < z.p.Length && inside; k++) { var a = z.p[k]; var b = z.p[(k + 1) % z.p.Length]; inside = (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x) >= 0f; }
                if (inside) return true;
            }
            return false;
        }

        // ---- the cars' lanes ------------------------------------------------
        /// <summary>Does this road run through a zone?</summary>
        public static bool PpRoad(CityMap.Edge e)
        {
            if (!PaintPlanOn || !PpLoad() || ppLanes.Count == 0) return false;
            int m = Mathf.Max(2, Mathf.CeilToInt(e.length / 6f) + 1); for (int q = 0; q < m; q++) if (PpZoneAt(e.PointAt(e.length * q / (m - 1)))) return true; return false;
        }
        /// <summary>The middles of a road's n lanes of one direction (mid: m rows of n, places beside the road's line, lane 0 at the curb), moved
        /// onto the traced lanes where the road runs through a zone. At each station the lanes take traced lanes in the same order; over the whole
        /// road the choice with the least distance and the fewest changes wins. Beyond the zone the move fades out over 25 m. False: none.</summary>
        public static bool PpLaneMiddles(CityMap.Edge e, float[] mid, float[] half, int m, int n, int dir)
        {
            const float None = 6f; float step = e.length / (m - 1), sg = dir > 0 ? 1f : -1f; var at = new List<(float lat, int id)>[m]; bool any = false;
            for (int q = 0; q < m; q++)
            {
                float s = e.length * q / (m - 1); Vector2 p = e.PointAt(s); if (!PpZoneAt(p)) continue; Vector2 t = e.TangentAt(s), l = new Vector2(-t.y, t.x); var L = at[q] = new List<(float, int)>(8);
                for (int i = 0; i < ppLanes.Count; i++)
                    for (int k = 0; k + 1 < ppLanes[i].Length; k++)
                    {
                        Vector2 u = ppLanes[i][k], w = ppLanes[i][k + 1]; float a = Vector2.Dot(u - p, t), b = Vector2.Dot(w - p, t); if ((a <= 0f) == (b <= 0f) || (b - a) * sg < 0.7f * (w - u).magnitude) continue;   // (0.7: 45 degrees; the turn lane of a side street that swings in is not this road's lane yet)
                        float lat = Mathf.Lerp(Vector2.Dot(u - p, l), Vector2.Dot(w - p, l), a / (a - b)); if (Mathf.Abs(lat) < 25f) L.Add((lat, i));
                    }
                L.Sort((x, y) => (x.lat * sg).CompareTo(y.lat * sg)); if (L.Count > 7) L.RemoveRange(7, L.Count - 7); any |= L.Count > 0;
            }
            if (!any) return false;
            if (n == 1 && e.link)   // a link of one lane keeps to one traced lane from end to end: the one that fits best over its whole length
            {
                var sum = new float[ppLanes.Count]; int here = 0; for (int q = 0; q < m; q++) if (at[q] != null && at[q].Count > 0) { here++; foreach (var c in at[q]) sum[c.id] += Mathf.Min(5f, Mathf.Abs(c.lat - mid[q])) - None; }
                int one = -1; for (int i = 0; i < sum.Length; i++) if (sum[i] < 0f && (one < 0 || sum[i] < sum[one])) one = i;
                for (int q = 0; q < m; q++) at[q]?.RemoveAll(c => c.id != one);
            }
            // every way n lanes can take traced lanes in order (-1: none)
            var ways = new Dictionary<int, List<int[]>>();
            List<int[]> Ways(int c)
            {
                if (ways.TryGetValue(c, out var o)) return o; o = new List<int[]>(); var w = new int[n];
                void Go(int j, int from) { if (j == n) { o.Add((int[])w.Clone()); return; } w[j] = -1; Go(j + 1, from); for (int k = from; k < c; k++) { w[j] = k; Go(j + 1, k + 1); } }
                Go(0, 0); return ways[c] = o;
            }
            var cost = new float[m][]; var back = new int[m][]; var pick = new float[m, n]; var got = new bool[m, n]; var idOf = new int[m, n];
            for (int q = 0; q < m; q++)
            {
                if (at[q] == null) continue; var W = Ways(at[q].Count); cost[q] = new float[W.Count]; back[q] = new int[W.Count]; var P = q > 0 && cost[q - 1] != null ? Ways(at[q - 1].Count) : null;
                for (int w = 0; w < W.Count; w++)
                {
                    float own = 0f; for (int j = 0; j < n; j++) own += W[w][j] < 0 ? None : Mathf.Min(5f, Mathf.Abs(at[q][W[w][j]].lat - mid[q * n + j])); back[q][w] = -1;
                    if (P != null)
                    {
                        float best = float.MaxValue;
                        for (int v = 0; v < P.Count; v++)
                        {
                            float c = cost[q - 1][v]; for (int j = 0; j < n && c < best; j++) { int x = P[v][j], y = W[w][j]; if ((x < 0) != (y < 0)) c += 2f; else if (x >= 0 && at[q - 1][x].id != at[q][y].id) c += 0.5f + 3f * Mathf.Abs(at[q - 1][x].lat - at[q][y].lat); }
                            if (c < best) { best = c; back[q][w] = v; }
                        }
                        own += best;
                    }
                    cost[q][w] = own;
                }
            }
            for (int q = m - 1, w = -1; q >= 0; q--)
            {
                if (at[q] == null) { w = -1; continue; } if (w < 0) { w = 0; for (int k = 1; k < cost[q].Length; k++) if (cost[q][k] < cost[q][w]) w = k; }
                var W = Ways(at[q].Count)[w]; for (int j = 0; j < n; j++) if (W[j] >= 0) { pick[q, j] = at[q][W[j]].lat - mid[q * n + j]; got[q, j] = true; idOf[q, j] = at[q][W[j]].id; } w = back[q][w];
            }
            float reach = 25f / step; string none = "";
            for (int j = 0; j < n; j++)
            {
                int seen = 0, zone = 0; for (int q = 0; q < m; q++) { if (at[q] != null && at[q].Count > 0) zone++; if (got[q, j]) seen++; } if (seen < zone) none += $" lane {j}: {seen} of {zone}"; if (seen == 0) continue; var w = new float[m];
                for (int q = 0; q < m; q++)
                {
                    int a = q, b = q; while (a >= 0 && !got[a, j]) a--; while (b < m && !got[b, j]) b++;
                    w[q] = a == b ? pick[q, j] : a >= 0 && b < m ? Mathf.Lerp(pick[a, j], pick[b, j], (float)(q - a) / (b - a)) : pick[a >= 0 ? a : b, j] * Mathf.Clamp01(1f - (a >= 0 ? q - a : b - q) / reach);
                }
                // from one traced lane over to another: in a curve over eight stations
                for (int q = 1; q < m; q++)
                {
                    if (!got[q, j] || !got[q - 1, j] || idOf[q, j] == idOf[q - 1, j]) continue; int a = Mathf.Max(0, q - 4), b = Mathf.Min(m - 1, q + 3);
                    for (int turn = 0; turn < 12; turn++) { var v = (float[])w.Clone(); for (int k = a + 1; k < b; k++) v[k] = 0.25f * w[k - 1] + 0.5f * w[k] + 0.25f * w[k + 1]; w = v; }
                }
                for (int q = 0; q < m; q++) mid[q * n + j] += w[q];
            }
            // a lane the plan names as missing at an end (SlNarrowOwn) and the photo does not show there is no lane: it has no width and takes none from the lane beside it (Caldwell Street north of 4th Street, 12-29: the open lane was 6 ft wide for 130 ft)
            bool ownA = SlNarrowOwn.Contains(e.index * 2), ownB = SlNarrowOwn.Contains(e.index * 2 + 1); var gone = new bool[m, n];
            if (ownA || ownB) for (int j = 0; j < n; j++)
                {
                    int f = 0, l = m - 1; while (f < m && !got[f, j]) f++; if (f == m) continue; while (!got[l, j]) l--;
                    for (int q = 0; q < m; q++) gone[q, j] = at[q] != null && at[q].Count > 0 && ((ownA && q < f) || (ownB && q > l));
                }
            for (int q = 0; q < m; q++) for (int j = 0; j < n; j++)
                {
                    if (gone[q, j]) { half[q * n + j] = 0f; continue; } int u = j - 1, o = j + 1; while (u >= 0 && gone[q, u]) u--; while (o < n && gone[q, o]) o++;
                    float h = 1.75f; if (u >= 0) h = Mathf.Min(h, 0.5f * (mid[q * n + j] - mid[q * n + u]) * sg); if (o < n) h = Mathf.Min(h, 0.5f * (mid[q * n + o] - mid[q * n + j]) * sg); half[q * n + j] = Mathf.Max(0.3f, h);
                }
            if (none != "") Debug.Log($"[City] paint plan: road {e.index} {(dir > 0 ? "a-b" : "b-a")}, places without a traced lane:{none}");
            return true;
        }

        /// <summary>Where the traffic of an approach stops: at the traced bar across its lanes, if there is one within 35 m of the model's place.</summary>
        public static float PpStopS(CityMap.Edge e, bool atB, float s0)
        {
            if (!PaintPlanOn || !PpLoad() || ppBars.Count == 0) return s0; float best = 35f, at = s0;
            foreach (var bar in ppBars)
            {
                Vector2 c = 0.5f * (bar[0] + bar[bar.Length - 1]), d = (bar[bar.Length - 1] - bar[0]).normalized; float near = 15f * 15f, s = -1f;
                for (float x = Mathf.Max(1f, s0 - 35f); x <= Mathf.Min(e.length - 1f, s0 + 35f); x += 0.5f) { float r = (e.PointAt(x) - c).sqrMagnitude; if (r < near) { near = r; s = x; } }
                if (s < 0f || Mathf.Abs(s - s0) >= best) continue; Vector2 t = e.TangentAt(s), g = c - e.PointAt(s); if (Mathf.Abs(Vector2.Dot(d, t)) > 0.5f || Mathf.Abs(Vector2.Dot(g, t)) > 1f) continue;
                float left = -t.y * g.x + t.x * g.y; if (!e.oneway && (atB ? -left : left) < 0.5f) continue; best = Mathf.Abs(s - s0); at = s;
            }
            return at;
        }

        /// <summary>The signals' own painted bars and guide lines in a zone, out of their mesh (called before it is made; world places).</summary>
        internal static void PpSignals(List<Vector3> v, List<Color32> col, List<int> tris)
        {
            if (!PaintPlanOn || !PpLoad()) return;
            int w = 0;
            for (int i = 0; i + 2 < tris.Count; i += 3)
            {
                int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                if (CitySignals.IsPaint(col[a]) && CitySignals.IsPaint(col[b]) && CitySignals.IsPaint(col[c]))
                { var m = (v[a] + v[b] + v[c]) / 3f; if (PpZoneAt(new Vector2(m.x, m.z))) { PpSignalTris++; continue; } }
                tris[w] = a; tris[w + 1] = b; tris[w + 2] = c; w += 3;
            }
            tris.RemoveRange(w, tris.Count - w);
        }

        /// <summary>The U range of a color's solid column in a profile's texture; false: it has none.</summary>
        static bool PpColumn(int profile, bool yellow, out float uR, out float uL)
        {
            uR = uL = 0f; if (profile == JunctionProfile) return false;
            var tex = LineModel.LayoutOf(profile); if (tex.kind.Length == 0) return false;
            int j = yellow ? LineOfKind(tex, LineModel.KYellow) : LineOfKind(tex, LineModel.KEdgeM);
            if (j < 0 && yellow && !tex.twoWay) j = LineOfKind(tex, LineModel.KEdgeP);
            if (j < 0) return false;
            uR = (tex.srcM[j] - tex.half * 0.6f) / tex.W; uL = (tex.srcM[j] + tex.half * 0.6f) / tex.W; return true;
        }
        static int ppDonorW = -1, ppDonorY = -1;
        static int PpDonor(bool yellow)
        {
            ref int d = ref (yellow ? ref ppDonorY : ref ppDonorW);
            if (d < 0) for (int p = 0; p < RoadProfiles.ProfileCount; p++) if (p != JunctionProfile && LineModel.LayoutOf(p).twoWay && PpColumn(p, true, out _, out _) && PpColumn(p, false, out _, out _)) { d = p; break; }
            return d;
        }

        /// <summary>The plan's paint into this tile's finished road sheets. Returns true when the tile has any of it; the road as it was
        /// is then in <see cref="TileMeshes.roadsCollider"/>.</summary>
        static bool PaintPlanTile(TileMeshes tm, Vector2 min, Vector2 max)
        {
            ppNew.Clear(); psUnder.Clear(); psUnderTri.Clear(); if (!PaintPlanOn || !PpLoad()) return false;
            ppZ.Clear(); ppS.Clear(); lsNow.Clear(); bool ls = LineSheetsOn && lsAll.Count > 0;
            // a tile's streets run on past its edge, some by more than 40 m: as far as its road really reaches (University City Boulevard lost a dash 41 m out)
            bool close = false; foreach (var z in ppZones) if (z.x1 > min.x - TileSize && z.x0 < max.x + TileSize && z.z1 > min.y - TileSize && z.z0 < max.y + TileSize) { close = true; break; }
            if (!close && !ls) return false; float rx0 = float.MaxValue, rx1 = float.MinValue, rz0 = float.MaxValue, rz1 = float.MinValue;
            foreach (var sl in RoadAndStructureSlots) foreach (var q in buckets[(int)sl].v) { if (q.x < rx0) rx0 = q.x; if (q.x > rx1) rx1 = q.x; if (q.z < rz0) rz0 = q.z; if (q.z > rz1) rz1 = q.z; }
            if (rx0 > rx1) return false; rx0 += tm.origin.x; rx1 += tm.origin.x; rz0 += tm.origin.z; rz1 += tm.origin.z;
            foreach (var z in ppZones) if (z.x1 > rx0 && z.x0 < rx1 && z.z1 > rz0 && z.z0 < rz1) ppZ.Add(z);
            if (ppZ.Count == 0 && !ls) return false;
            foreach (var s in ppShapes) if (s.x1 > rx0 && s.x0 < rx1 && s.z1 > rz0 && s.z0 < rz1) ppS.Add(s);
            ThinRoadsFirst(); if (ls) { LsPick(new Vector2(tm.origin.x, tm.origin.z)); if (ppZ.Count == 0 && lsNow.Count == 0) return false; }   // (MEDIANS 145) CityMeshes.LineOnSheets.cs
            var before = MeshFrom("roads", RoadAndStructureSlots, out _, false); if (before == null) return false; if (PaintSeamOn) PsRowsOf(new Vector2(tm.origin.x, tm.origin.z), rx0, rx1, rz0, rz1);
            var o = new Vector2(tm.origin.x, tm.origin.z); int nb = 0, na = 0; bool any = false;
            var add = new List<(int slot, List<Vector3> p, List<Vector2> uv, int src, int a, int b, int c)>();
            var pieces = new List<(List<Vector3> p, float du)>(); var next = new List<(List<Vector3> p, float du)>();
            ppBase.Clear(); int at0 = 0;
            foreach (var sl in RoadAndStructureSlots) { var bk = buckets[(int)sl]; nb += bk.t.Count / 3; if (bk.Count > 0) { ppNew[(int)sl] = (bk.Count, new List<PpNew>()); ppBase[(int)sl] = at0; at0 += bk.Count; } }
            foreach (var sl in RoadAndStructureSlots)
            {
                if (sl == Slot.Concrete || sl == Slot.DeckFloor || !RoadSlot((int)sl, out int prof, out int surf)) continue;
                var bk = buckets[(int)sl]; if (bk.t.Count == 0 || bk.col != null) continue;
                var lay = prof == JunctionProfile ? null : LineModel.LayoutOf(prof); int w = 0, tn = bk.t.Count;
                for (int ti = 0; ti + 2 < tn; ti += 3)
                {
                    int ia = bk.t[ti], ib = bk.t[ti + 1], ic = bk.t[ti + 2]; Vector3 A = bk.v[ia], B = bk.v[ib], C = bk.v[ic]; bool keep = true;
                    float x0 = Mathf.Min(A.x, Mathf.Min(B.x, C.x)) + o.x, x1 = Mathf.Max(A.x, Mathf.Max(B.x, C.x)) + o.x, z0 = Mathf.Min(A.z, Mathf.Min(B.z, C.z)) + o.y, z1 = Mathf.Max(A.z, Mathf.Max(B.z, C.z)) + o.y;
                    bool near = false; foreach (var z in ppZ) if (z.x1 > x0 && z.x0 < x1 && z.z1 > z0 && z.z0 < z1) { near = true; break; }
                    bool zone = near; if (!near && (lay == null || opStrokes.Count > 0)) foreach (var s in lsNow) if ((lay == null || s.stroke) && s.x1 > x0 && s.x0 < x1 && s.z1 > z0 && s.z0 < z1 && LsLevel(s, A, B, C, o)) { near = true; break; }
                    if (near && !RaUnseen(A, B, C) && Mathf.Abs((B.x - A.x) * (C.z - A.z) - (C.x - A.x) * (B.z - A.z)) > 1e-4f)
                    {
                        foreach (var q in pieces) FreePoly(q.p); pieces.Clear();
                        var f = NewPoly(); f.Add(A); f.Add(B); f.Add(C); if (PpArea(f) < 0f) f.Reverse(); pieces.Add((f, 0f));
                        Vector2 ua = bk.uv[ia], ub = bk.uv[ib], uc = bk.uv[ic]; bool changed = false, cut = false, between = PaintSeamOn && zone && lay != null && PsBetween(A, B, C);
                        // the generator's own paint out: each line column the triangle's U range meets becomes the asphalt beside it
                        if (between) changed = true;   // (the few feet of road between two surfaces: plain pavement like both of them)
                        else if (lay != null)
                        {
                            float u0 = Mathf.Min(ua.x, Mathf.Min(ub.x, uc.x)), u1 = Mathf.Max(ua.x, Mathf.Max(ub.x, uc.x));
                            for (int k = 0; k < lay.x0.Length; k++)
                            {
                                float c0 = (lay.x0[k] - 0.5f) / lay.texW, c1 = (lay.x1[k] + 1.5f) / lay.texW; if (u1 <= c0 || u0 >= c1) continue;
                                // the wider gap beside the column takes it
                                float gR = k > 0 ? lay.x0[k] - lay.x1[k - 1] : lay.x0[k], gL = k + 1 < lay.x0.Length ? lay.x0[k + 1] - lay.x1[k] : lay.texW - lay.x1[k];
                                float du = gL >= gR ? c1 - c0 : c0 - c1;
                                next.Clear();
                                foreach (var pc in pieces)
                                {
                                    if (pc.du != 0f) { next.Add(pc); continue; }
                                    PpBand(pc.p, A, B, C, ua.x, ub.x, uc.x, c0, c1, out var inBand, out var out0, out var out1);
                                    if (inBand == null) { next.Add((pc.p, 0f)); continue; }
                                    if (out0 != null) next.Add((out0, 0f)); if (out1 != null) next.Add((out1, 0f));
                                    // of the band, what lies in a zone
                                    var rest = new List<List<Vector3>> { inBand };
                                    foreach (var z in ppZ)
                                    {
                                        if (z.x1 <= x0 || z.x0 >= x1 || z.z1 <= z0 || z.z0 >= z1) continue;
                                        for (int q = rest.Count - 1; q >= 0; q--)
                                        { var g = rest[q]; rest.RemoveAt(q); PpCut(g, z.p, o, out var inP, rest); if (inP != null) { next.Add((inP, du)); changed = true; PpErased++; } }
                                    }
                                    foreach (var g in rest) next.Add((g, 0f));
                                }
                                pieces.Clear(); pieces.AddRange(next);
                            }
                            if (!changed) { foreach (var q in pieces) FreePoly(q.p); pieces.Clear(); f = NewPoly(); f.Add(A); f.Add(B); f.Add(C); if (PpArea(f) < 0f) f.Reverse(); pieces.Add((f, 0f)); }
                        }
                        for (int si = zone ? 0 : ppS.Count; si < ppS.Count + (lay == null || opStrokes.Count > 0 ? lsNow.Count : 0); si++)
                        {
                            var s = si < ppS.Count ? ppS[si] : lsNow[si - ppS.Count]; if (si >= ppS.Count && (lay != null && !s.stroke || !LsLevel(s, A, B, C, o))) continue;
                            if (s.x1 <= x0 || s.x0 >= x1 || s.z1 <= z0 || s.z0 >= z1) continue;
                            next.Clear();
                            foreach (var pc in pieces)
                            {
                                var rest = new List<List<Vector3>>(); PpCut(pc.p, s.p, o, out var inP, rest);
                                foreach (var g in rest) next.Add((g, pc.du));
                                if (inP == null) continue;
                                int pr = prof; if (!PpColumn(pr, s.yellow, out float uR, out float uL)) { pr = PpDonor(s.yellow); PpColumn(pr, s.yellow, out uR, out uL); }
                                var uvs = new List<Vector2>(inP.Count);
                                foreach (var q in inP) { var d = new Vector2(q.x + o.x, q.z + o.y) - s.at; float lat = d.y * s.dir.x - d.x * s.dir.y; uvs.Add(new Vector2(Mathf.Lerp(uR, uL, 0.5f + 0.5f * Mathf.Clamp(lat / s.half, -1f, 1f)), s.v0 + Vector2.Dot(d, s.dir) / RoadVTile)); }
                                add.Add(((int)SlotOf(pr, (Surface)surf), inP, uvs, (int)sl, ia, ib, ic)); PpPaintTris += inP.Count - 2; cut = changed = true;
                            }
                            pieces.Clear(); pieces.AddRange(next);
                        }
                        if (changed)
                        {
                            keep = false; any = true; PpCutTris++; if (PaintSeamOn) PsJoin(pieces);
                            // the generator's solid line inside a junction is a strip of its own with ONE row of the picture on it: erased, that row stood as a plain dark stripe across the lane
                            // (University City Boulevard, 12-28). Such a piece takes the junction's asphalt in the ground's own coordinates, like the pavement round it.
                            bool row = lay != null && Mathf.Max(ua.y, Mathf.Max(ub.y, uc.y)) - Mathf.Min(ua.y, Mathf.Min(ub.y, uc.y)) < 1e-3f; int plain = (int)SlotOf(JunctionProfile, (Surface)surf);
                            foreach (var pc in pieces)
                            {
                                if (between || row && pc.du != 0f) { if (!between) PpRows++; add.Add((plain, pc.p, pc.p.ConvertAll(q => new Vector2((q.x + o.x) / 12f, (q.z + o.y) / 12f)), (int)sl, ia, ib, ic)); }
                                else add.Add(((int)sl, pc.p, PpUv(pc.p, A, B, C, ua, ub, uc, pc.du), (int)sl, ia, ib, ic));
                            }
                            pieces.Clear();
                            if (cut)
                            {
                                var un = NewPoly(); un.Add(A); un.Add(B); un.Add(C); if (PpArea(un) < 0f) un.Reverse(); for (int k = 0; k < 3; k++) un[k] += Vector3.down * PpUnderM;
                                float ug = ua.x; if (lay != null) { GapOf(lay, lay.x0.Length > 1 ? 0 : -1, lay.x0.Length > 1 ? 1 : 0, out float gl, out float gr); ug = 0.5f * (gl + gr); }
                                var uu = PpUv(un, A, B, C, ua, ub, uc, 0f); if (lay != null) for (int k = 0; k < 3; k++) uu[k] = new Vector2(ug, uu[k].y);
                                psUnder.Add(un); add.Add(((int)sl, un, uu, (int)sl, ia, ib, ic));
                            }
                        }
                    }
                    if (keep) { bk.t[w] = ia; bk.t[w + 1] = ib; bk.t[w + 2] = ic; w += 3; }
                }
                bk.t.RemoveRange(w, tn - w);
            }
            if (!any) { DestroyMesh(before); ppNew.Clear(); return false; }
            FinishMesh(before); ppBeforeN = before.normals; before.normals = null; before.uv = null; before.uv2 = null; before.colors32 = null; before.name = "roadsCollider"; tm.roadsCollider = before;
            foreach (var (slot, p, uv, src, a, b, c) in add)
            {
                var bk = buckets[slot]; if (!ppNew.TryGetValue(slot, out var rec)) ppNew[slot] = rec = (bk.Count, new List<PpNew>());
                var sb = buckets[src]; Vector3 A = sb.v[a], B = sb.v[b], C = sb.v[c]; int v0 = bk.v.Count;
                int bs = ppBase[src];
                for (int k = 0; k < p.Count; k++) { PpBary(p[k], A, B, C, out float wa, out float wb, out float wc); bk.v.Add(p[k]); bk.uv.Add(uv[k]); rec.add.Add(new PpNew { a = bs + a, b = bs + b, c = bs + c, wa = wa, wb = wb, wc = wc }); }
                bool low = psUnder.Contains(p); for (int k = 1; k + 1 < p.Count; k++) { if (low) psUnderTri.Add(((long)slot << 40) | (long)bk.t.Count); bk.t.Add(v0); bk.t.Add(v0 + k + 1); bk.t.Add(v0 + k); }   // facing up
                FreePoly(p);
            }
            int nc = 0; foreach (var sl in RoadAndStructureSlots) nc += buckets[(int)sl].t.Count / 3; if (PaintSeamOn) { PsShare(); Debug.Log($"[PaintSeams] tile {Mathf.RoundToInt(min.x / TileSize)} {Mathf.RoundToInt(min.y / TileSize)}: {psUnderTri.Count} copies below, pieces joined {PsJoined} and corners shared {PsAdded} so far, {PsGone} splinters gone; rounds{PsRounds}"); } psUnder.Clear(); psUnderTri.Clear();
            foreach (var sl in RoadAndStructureSlots) na += buckets[(int)sl].t.Count / 3;
            PpTrisBefore += nb; PpTrisAfter += na;
            Debug.Log($"[City] paint plan, tile {Mathf.RoundToInt(min.x / TileSize)} {Mathf.RoundToInt(min.y / TileSize)}: road triangles {nb} before, {nc} cut, {na} after; the collision mesh {PpTris(before)}");
            return true;
        }
        static Vector3[] ppBeforeN; static readonly Dictionary<int, int> ppBase = new Dictionary<int, int>();

        static int PpTris(Mesh m) { int n = 0; for (int s = 0; s < m.subMeshCount; s++) n += (int)m.GetIndexCount(s) / 3; return n; }
        static void DestroyMesh(Mesh m) { if (Application.isPlaying) Object.Destroy(m); else Object.DestroyImmediate(m); }

        /// <summary>The painted road shades as the road before the cuts: every old corner keeps its normal, a new one takes its triangle's.</summary>
        static void PpNormals(TileMeshes tm, Slot[] slots)
        {
            if (ppNew.Count == 0 || ppBeforeN == null || tm.roads == null) return;
            var n = tm.roads.normals; int at = 0;
            foreach (var s in slots)
            {
                var bk = buckets[(int)s]; if (!ppNew.TryGetValue((int)s, out var rec)) { at += bk.Count; continue; }
                if (ppBase.TryGetValue((int)s, out int b0)) for (int k = 0; k < rec.n0; k++) n[at + k] = ppBeforeN[b0 + k];
                for (int k = 0; k < rec.add.Count; k++) { var q = rec.add[k]; n[at + rec.n0 + k] = (ppBeforeN[q.a] * q.wa + ppBeforeN[q.b] * q.wb + ppBeforeN[q.c] * q.wc).normalized; }
                at += bk.Count;
            }
            tm.roads.normals = n; ppBeforeN = null; ppNew.Clear();
        }

        static void PpBary(Vector3 p, Vector3 A, Vector3 B, Vector3 C, out float wa, out float wb, out float wc)
        {
            float d = (B.x - A.x) * (C.z - A.z) - (C.x - A.x) * (B.z - A.z);
            wb = ((p.x - A.x) * (C.z - A.z) - (C.x - A.x) * (p.z - A.z)) / d; wc = ((B.x - A.x) * (p.z - A.z) - (p.x - A.x) * (B.z - A.z)) / d; wa = 1f - wb - wc;
        }
        static List<Vector2> PpUv(List<Vector3> p, Vector3 A, Vector3 B, Vector3 C, Vector2 ua, Vector2 ub, Vector2 uc, float du)
        {
            var r = new List<Vector2>(p.Count); foreach (var q in p) { PpBary(q, A, B, C, out float wa, out float wb, out float wc); r.Add(new Vector2(ua.x * wa + ub.x * wb + uc.x * wc + du, ua.y * wa + ub.y * wb + uc.y * wc)); } return r;
        }

        /// <summary>A piece's area, measured from its own first corner. (PolyArea multiplies the tile's coordinates: 200 m from the corner of the tile its rounding is 20 cm2 and more, so thin pieces were
        /// taken for nothing at random and kept the generator's paint: white hairlines in a cleared crossing.)</summary>
        static float PpArea(List<Vector3> p)
        {
            float a = 0f, x0 = p.Count > 0 ? p[0].x : 0f, z0 = p.Count > 0 ? p[0].z : 0f;
            for (int i = 1; i + 1 < p.Count; i++) a += (p[i].x - x0) * (p[i + 1].z - z0) - (p[i + 1].x - x0) * (p[i].z - z0);
            return 0.5f * a;
        }

        /// <summary>A piece of the triangle ABC split at the places where U is c0 and c1.</summary>
        static void PpBand(List<Vector3> p, Vector3 A, Vector3 B, Vector3 C, float ua, float ub, float uc, float c0, float c1, out List<Vector3> inBand, out List<Vector3> out0, out List<Vector3> out1)
        {
            inBand = out0 = out1 = null; float U(Vector3 q) { PpBary(q, A, B, C, out float wa, out float wb, out float wc); return ua * wa + ub * wb + uc * wc; }
            var m = PpHalf(p, q => U(q) - c0, out var low); if (low.Count >= 3 && PpArea(low) > PpMinArea) out0 = low; else FreePoly(low);
            if (m.Count < 3) { FreePoly(m); if (out0 != null) FreePoly(out0); out0 = null; return; }
            var mid = PpHalf(m, q => c1 - U(q), out var high); FreePoly(m); if (high.Count >= 3 && PpArea(high) > PpMinArea) out1 = high; else FreePoly(high);
            if (mid.Count < 3 || PpArea(mid) <= PpMinArea) { FreePoly(mid); if (out0 != null) FreePoly(out0); if (out1 != null) FreePoly(out1); out0 = out1 = null; return; }
            inBand = mid;
        }
        static List<Vector3> PpHalf(List<Vector3> p, System.Func<Vector3, float> side, out List<Vector3> other)
        {
            var i = NewPoly(); other = NewPoly();
            for (int k = 0; k < p.Count; k++)
            {
                var a = p[k]; var b = p[(k + 1) % p.Count]; float sa = side(a), sb = side(b); if (sa >= 0f) i.Add(a); if (sa <= 0f) other.Add(a);
                if ((sa > 0f && sb < 0f) || (sa < 0f && sb > 0f)) { var c = Vector3.Lerp(a, b, sa / (sa - sb)); i.Add(c); other.Add(c); }
            }
            return i;
        }
        /// <summary>A convex piece cut by a convex shape (map meters): the part inside, and the parts outside added to <paramref name="rest"/>.
        /// A shape that only touches it leaves it whole.</summary>
        static void PpCut(List<Vector3> piece, Vector2[] s, Vector2 o, out List<Vector3> inside, List<List<Vector3>> rest)
        {
            inside = null; var rem = NewPoly(); rem.AddRange(piece); int r0 = rest.Count;
            for (int k = 0; k < s.Length; k++)
            {
                Vector2 a = s[k] - o, d = s[(k + 1) % s.Length] - s[k]; d.Normalize();
                var i = PpHalf(rem, q => d.x * (q.z - a.y) - d.y * (q.x - a.x), out var beyond); FreePoly(rem); rem = i;
                if (beyond.Count >= 3 && PpArea(beyond) > PpMinArea) rest.Add(beyond); else FreePoly(beyond);
                if (rem.Count < 3) break;
            }
            if (rem.Count < 3 || PpArea(rem) <= PpMinArea) { FreePoly(rem); for (int q = rest.Count - 1; q >= r0; q--) FreePoly(rest[q]); rest.RemoveRange(r0, rest.Count - r0); rest.Add(piece); return; }
            FreePoly(piece); inside = rem;
        }
    }
}
