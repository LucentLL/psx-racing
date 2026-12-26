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
        public static int PpZones, PpShapes, PpTrisBefore, PpTrisAfter, PpCutTris, PpPaintTris, PpErased, PpSignalTris;

        sealed class PpShape { public Vector2[] p; public bool yellow; public Vector2 at, dir; public float half, v0, x0, x1, z0, z1; }
        static List<PpShape> ppZones, ppShapes; static List<Vector2[]> ppLines;   // ppLines: the lines between lanes, for the cars
        static readonly List<PpShape> ppZ = new List<PpShape>(), ppS = new List<PpShape>();
        struct PpNew { public int a, b, c; public float wa, wb, wc; }
        static readonly Dictionary<int, (int n0, List<PpNew> add)> ppNew = new Dictionary<int, (int, List<PpNew>)>();
        const float PpUnderM = 0.03f, PpMinArea = 2e-5f;

        static bool PpLoad()
        {
            if (ppZones != null) return ppZones.Count > 0;
            ppZones = new List<PpShape>(); ppShapes = new List<PpShape>();
            var ta = Resources.Load<TextAsset>("charlotte_paintplan"); if (ta == null) return false;
            try
            {
                using (var r = new System.IO.BinaryReader(new System.IO.MemoryStream(ta.bytes)))
                {
                    if (r.ReadUInt32() != 0x4E4C5050u || r.ReadInt32() != 1) throw new System.Exception("not a PPLN v1 file");
                    for (int pass = 0; pass < 2; pass++)
                        for (int n = r.ReadInt32(); n > 0; n--)
                        {
                            var s = new PpShape { p = new Vector2[r.ReadByte()], yellow = r.ReadByte() != 0 };
                            Vector2 V() => new Vector2(r.ReadSingle(), r.ReadSingle()) * CityMap.LayoutScale;
                            for (int k = 0; k < s.p.Length; k++) s.p[k] = V();
                            float a = 0f; for (int k = 0; k < s.p.Length; k++) { var u = s.p[k]; var w = s.p[(k + 1) % s.p.Length]; a += u.x * w.y - w.x * u.y; }
                            if (a < 0f) System.Array.Reverse(s.p);   // anticlockwise: inside lies to the left
                            s.at = V(); s.dir = new Vector2(r.ReadSingle(), r.ReadSingle()); s.half = r.ReadSingle(); s.v0 = r.ReadSingle();
                            s.x0 = s.z0 = float.MaxValue; s.x1 = s.z1 = float.MinValue;
                            foreach (var q in s.p) { s.x0 = Mathf.Min(s.x0, q.x); s.x1 = Mathf.Max(s.x1, q.x); s.z0 = Mathf.Min(s.z0, q.y); s.z1 = Mathf.Max(s.z1, q.y); }
                            (pass == 0 ? ppZones : ppShapes).Add(s);
                        }
                    ppLines = new List<Vector2[]>();
                    if (r.BaseStream.Position < r.BaseStream.Length) for (int n = r.ReadInt32(); n > 0; n--) { var l = new Vector2[r.ReadInt32()]; for (int k = 0; k < l.Length; k++) l[k] = new Vector2(r.ReadSingle(), r.ReadSingle()) * CityMap.LayoutScale; ppLines.Add(l); }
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
            if (!PaintPlanOn || !PpLoad() || ppLines.Count == 0) return false;
            int m = Mathf.Max(2, Mathf.CeilToInt(e.length / 6f) + 1); for (int q = 0; q < m; q++) if (PpZoneAt(e.PointAt(e.length * q / (m - 1)))) return true; return false;
        }
        static readonly List<float> ppAt = new List<float>(16);
        /// <summary>The photo's lines at a station of a road, their places beside its line (+ left of a->b), rising.</summary>
        static void PpLinesAt(CityMap.Edge e, float s, float lo, float hi, List<float> into)
        {
            into.Clear(); Vector2 p = e.PointAt(s), t = e.TangentAt(s), l = new Vector2(-t.y, t.x);
            foreach (var L in ppLines)
                for (int k = 0; k + 1 < L.Length; k++)
                {
                    float a = Vector2.Dot(L[k] - p, t), b = Vector2.Dot(L[k + 1] - p, t); if ((a <= 0f) == (b <= 0f)) continue;
                    float lat = Mathf.Lerp(Vector2.Dot(L[k] - p, l), Vector2.Dot(L[k + 1] - p, l), a / (a - b)); if (lat > lo && lat < hi) into.Add(lat);
                }
            into.Sort(); for (int k = into.Count - 1; k > 0; k--) if (into[k] - into[k - 1] < 0.5f) { into[k - 1] = 0.5f * (into[k] + into[k - 1]); into.RemoveAt(k); }
        }
        /// <summary>The lines a road's lanes lie between, moved onto the photo's lines where the road runs through a zone. T: m rows of
        /// n values (first the lines of one direction from its curb in, n = its lanes + 1), at o; sg +1: they rise. Beyond the zone
        /// the move fades out over 25 m. The outermost line stays (the curb).</summary>
        public static void PpLaneLines(CityMap.Edge e, float[] T, int m, int row, int o, int n, float sg)
        {
            var mv = new float[m, n]; var has = new bool[m, n]; float step = e.length / (m - 1); var best = new float[n + 1, 24]; var from = new int[n + 1, 24];
            for (int q = 0; q < m; q++)
            {
                float s = e.length * q / (m - 1); if (!PpZoneAt(e.PointAt(s))) continue;
                PpLinesAt(e, s, -30f, 30f, ppAt); int c = Mathf.Min(ppAt.Count, 23); if (c == 0) continue; if (sg < 0f) ppAt.Reverse();
                // the same order on both sides, the nearest pairs: a line without a partner costs 1.6 m
                const float Alone = 1.6f; for (int i = 0; i <= c; i++) best[0, i] = 0f;
                for (int j = 1; j < n; j++) for (int i = 0; i <= c; i++)
                    {
                        float no = best[j - 1, i] + Alone; best[j, i] = no; from[j, i] = 0;
                        if (i > 0) { float w = best[j - 1, i - 1] + Mathf.Abs(ppAt[i - 1] - T[q * row + o + j]); if (w < best[j, i]) { best[j, i] = w; from[j, i] = 1; } if (best[j, i - 1] < best[j, i]) { best[j, i] = best[j, i - 1]; from[j, i] = 2; } }
                    }
                for (int j = n - 1, i = c; j > 0;) { int f = from[j, i]; if (f == 2) { i--; continue; } if (f == 1) { mv[q, j] = ppAt[i - 1] - T[q * row + o + j]; has[q, j] = true; i--; } j--; }
            }
            // a line without a partner at a station goes with its neighbors along the road, then with the line beside it
            int reach = Mathf.CeilToInt(25f / step);
            for (int j = 1; j < n; j++)
            {
                var w = new float[m];
                for (int q = 0; q < m; q++)
                {
                    int a = q, b = q; while (a >= 0 && !has[a, j]) a--; while (b < m && !has[b, j]) b++;
                    if (a < 0 && b >= m) { w[q] = 0f; continue; }
                    if (a >= 0 && b < m) w[q] = a == b ? mv[q, j] : Mathf.Lerp(mv[a, j], mv[b, j], (float)(q - a) / (b - a));
                    else { int d = a >= 0 ? q - a : b - q; w[q] = mv[a >= 0 ? a : b, j] * Mathf.Clamp01(1f - (float)d / Mathf.Max(1, reach)); }
                }
                for (int q = 0; q < m; q++) { float x = 0f, y = 0f; for (int k = Mathf.Max(0, q - 2); k <= Mathf.Min(m - 1, q + 2); k++) { x += w[k]; y++; } mv[q, j] = x / y; }
            }
            for (int q = 0; q < m; q++)
            {
                var R = new float[n]; bool ok = true; for (int j = 0; j < n; j++) R[j] = T[q * row + o + j] + (j > 0 ? mv[q, j] : 0f);
                for (int j = 1; j < n && ok; j++) ok = (R[j] - R[j - 1]) * sg > Mathf.Min(2.3f, (T[q * row + o + j] - T[q * row + o + j - 1]) * sg - 0.01f);
                if (ok) for (int j = 0; j < n; j++) T[q * row + o + j] = R[j];
            }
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
            ppNew.Clear(); if (!PaintPlanOn || !PpLoad()) return false;
            ppZ.Clear(); ppS.Clear();
            foreach (var z in ppZones) if (z.x1 > min.x - 40f && z.x0 < max.x + 40f && z.z1 > min.y - 40f && z.z0 < max.y + 40f) ppZ.Add(z);
            if (ppZ.Count == 0) return false;
            foreach (var s in ppShapes) if (s.x1 > min.x - 40f && s.x0 < max.x + 40f && s.z1 > min.y - 40f && s.z0 < max.y + 40f) ppS.Add(s);
            var before = MeshFrom("roads", RoadAndStructureSlots, out _, false); if (before == null) return false;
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
                    if (near && !RaUnseen(A, B, C) && Mathf.Abs((B.x - A.x) * (C.z - A.z) - (C.x - A.x) * (B.z - A.z)) > 1e-4f)
                    {
                        foreach (var q in pieces) FreePoly(q.p); pieces.Clear();
                        var f = NewPoly(); f.Add(A); f.Add(B); f.Add(C); if (PolyArea(f) < 0f) f.Reverse(); pieces.Add((f, 0f));
                        Vector2 ua = bk.uv[ia], ub = bk.uv[ib], uc = bk.uv[ic]; bool changed = false, cut = false;
                        // the generator's own paint out: each line column the triangle's U range meets becomes the asphalt beside it
                        if (lay != null)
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
                            if (!changed) { foreach (var q in pieces) FreePoly(q.p); pieces.Clear(); f = NewPoly(); f.Add(A); f.Add(B); f.Add(C); if (PolyArea(f) < 0f) f.Reverse(); pieces.Add((f, 0f)); }
                        }
                        foreach (var s in ppS)
                        {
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
                            keep = false; any = true; PpCutTris++;
                            foreach (var pc in pieces) { add.Add(((int)sl, pc.p, PpUv(pc.p, A, B, C, ua, ub, uc, pc.du), (int)sl, ia, ib, ic)); }
                            pieces.Clear();
                            if (cut)
                            {
                                var un = NewPoly(); un.Add(A); un.Add(B); un.Add(C); if (PolyArea(un) < 0f) un.Reverse(); for (int k = 0; k < 3; k++) un[k] += Vector3.down * PpUnderM;
                                float ug = ua.x; if (lay != null) { GapOf(lay, lay.x0.Length > 1 ? 0 : -1, lay.x0.Length > 1 ? 1 : 0, out float gl, out float gr); ug = 0.5f * (gl + gr); }
                                var uu = PpUv(un, A, B, C, ua, ub, uc, 0f); if (lay != null) for (int k = 0; k < 3; k++) uu[k] = new Vector2(ug, uu[k].y);
                                add.Add(((int)sl, un, uu, (int)sl, ia, ib, ic));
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
                for (int k = 1; k + 1 < p.Count; k++) { bk.t.Add(v0); bk.t.Add(v0 + k + 1); bk.t.Add(v0 + k); }   // facing up
                FreePoly(p);
            }
            foreach (var sl in RoadAndStructureSlots) na += buckets[(int)sl].t.Count / 3;
            PpTrisBefore += nb; PpTrisAfter += na;
            Debug.Log($"[City] paint plan, tile {Mathf.RoundToInt(min.x / TileSize)} {Mathf.RoundToInt(min.y / TileSize)}: road triangles {nb} before, {na} after; the collision mesh {PpTris(before)}");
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

        /// <summary>A piece of the triangle ABC split at the places where U is c0 and c1.</summary>
        static void PpBand(List<Vector3> p, Vector3 A, Vector3 B, Vector3 C, float ua, float ub, float uc, float c0, float c1, out List<Vector3> inBand, out List<Vector3> out0, out List<Vector3> out1)
        {
            inBand = out0 = out1 = null; float U(Vector3 q) { PpBary(q, A, B, C, out float wa, out float wb, out float wc); return ua * wa + ub * wb + uc * wc; }
            var m = PpHalf(p, q => U(q) - c0, out var low); if (low.Count >= 3 && PolyArea(low) > PpMinArea) out0 = low; else FreePoly(low);
            if (m.Count < 3) { FreePoly(m); if (out0 != null) FreePoly(out0); out0 = null; return; }
            var mid = PpHalf(m, q => c1 - U(q), out var high); FreePoly(m); if (high.Count >= 3 && PolyArea(high) > PpMinArea) out1 = high; else FreePoly(high);
            if (mid.Count < 3 || PolyArea(mid) <= PpMinArea) { FreePoly(mid); if (out0 != null) FreePoly(out0); if (out1 != null) FreePoly(out1); out0 = out1 = null; return; }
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
                if (beyond.Count >= 3 && PolyArea(beyond) > PpMinArea) rest.Add(beyond); else FreePoly(beyond);
                if (rem.Count < 3) break;
            }
            if (rem.Count < 3 || PolyArea(rem) <= PpMinArea) { FreePoly(rem); for (int q = rest.Count - 1; q >= r0; q--) FreePoly(rest[q]); rest.RemoveRange(r0, rest.Count - r0); rest.Add(piece); return; }
            FreePoly(piece); inside = rem;
        }
    }
}
