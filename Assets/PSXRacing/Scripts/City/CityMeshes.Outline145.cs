using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  THE JUNCTION OUTLINES OF PC145 (the owner, 12-26: "many of these NEW roads look nothing like the aerial images").
    //
    //  THE CAUSE. A stored junction (PATCH-1, CityPlan/charlotte_patchplan.bytes) was solved on the roads the game drew: its rows stood on the
    //  ribbons' corners, and over the last 40 ft its edge bent from the surveyed curb back to them. 41 % of the stored junctions have an arm over
    //  6 ft off the survey for this, and 4,511 junctions were refused altogether, most of them because no such row was clear of the other arms.
    //  THE RULE HERE. The outline comes from the county survey first: every row stands on the surveyed curbs behind the corner's curve, both
    //  halves of a divided street and the slip lanes of a crossing are one junction with one row across both halves, islands stand on the sheet
    //  (the island plan lays them, else a hole of the outline), and a mouth without a street in the map is cut straight from curb end to curb
    //  end, 15 ft behind the curb line, with no curb across it. The STREET comes to the row (the lane plan pins its curbs there), not the
    //  junction to the street; what is left between the two is taken out over a few feet inside the junction.
    //  THE PLAN  <project>/CityPlan/charlotte_outlines.bytes ("JOUT" v2; junction outlines cut from the survey by GROUND's solve.py). Baking only,
    //  never committed, never in a player. A junction of it takes the place of every stored junction that shares a node with it; one that does not
    //  fit the roads leaves its nodes to the stored junction or the old builder, counted and named.
    //  PSX_CITY_OUTLINE145=1 (anything else: OFF, nothing here runs, the tiles as before).
    // ======================================================================
    public static partial class CityMeshes
    {
        public static bool Outline145On = System.Environment.GetEnvironmentVariable("PSX_CITY_OUTLINE145") == "1";
        /// <summary>PSX_CITY_OUTLINEPROFILE=1 (12-26, 23:3x; MEDIANS at University City): the pavement inside a surveyed outline keeps the height every street of it has along its own line. Off: only the rows' heights count, and where
        /// a row lies far out (180 ft on the south leg of North Tryon Street) the pavement sank up to 17 in below the street and the lawns beside it stood over the curb.</summary>
        public static bool OutlineProfileOn = System.Environment.GetEnvironmentVariable("PSX_CITY_OUTLINEPROFILE") == "1";
        public static readonly List<string> OlProfiled = new List<string>();
        const string OlFile = "charlotte_outlines.bytes"; const float OlMostM = 6f, OlOverM = 1f;
        sealed class OlRec { public JunctionSurfaces.Built b; public Vector2[] R, L; public List<Vector2> ring; public List<List<Vector2>> holes; public List<int> kind; public long[] open; public List<Vector2> line; public List<(Vector2 a, Vector2 b)> mouths = new List<(Vector2, Vector2)>(); }
        static List<OlRec> olAll; static bool olTried; static readonly Dictionary<int, OlRec> olOf = new Dictionary<int, OlRec>(); static readonly List<JunctionSurfaces.Built> olGone = new List<JunctionSurfaces.Built>(); static readonly List<int> olPut = new List<int>();
        /// <summary>Since the junctions were solved: taken, refused; every row's corners against the road's own edge there (tools: PSX_OL_ROWS=file).</summary>
        public static int OlTaken, OlRefused; public static readonly List<string> OlRows = new List<string>(), OlWhy = new List<string>();

        static List<OlRec> OlLoad(CityMap map)
        {
            if (olTried) return olAll; olTried = true; if (!Outline145On) return null;
            var by = CityPlanBytes(OlFile); if (by == null) { Debug.LogWarning("[Outline145] CityPlan/" + OlFile + " missing: the stored junctions stay"); return null; }
            try
            {
                var l = new List<OlRec>();
                using (var r = new System.IO.BinaryReader(new System.IO.MemoryStream(by)))
                {
                    if (new string(r.ReadChars(4)) != "JOUT" || r.ReadInt32() != 3) throw new System.Exception("not JOUT v3"); int ne = r.ReadInt32(), nn = r.ReadInt32(), count = r.ReadInt32();
                    if (ne != map.edges.Length || nn != map.nodes.Length) throw new System.Exception($"made for another map ({ne} edges, {nn} nodes; the map {map.edges.Length}, {map.nodes.Length})");
                    for (int j = 0; j < count; j++)
                    {
                        int own = r.ReadInt32(); var org = R2(r); var res = new JunctionOutline.Result { arms = new List<JunctionOutline.Arm>(), provider = "survey plan" };
                        var b = new JunctionSurfaces.Built { name = "outline n" + own, rule = true, survey = true, ownerNode = own, origin = org, res = res };
                        int m = r.ReadInt32(); for (int q = 0; q < m; q++) b.nodes.Add(r.ReadInt32()); m = r.ReadInt32(); for (int q = 0; q < m; q++) b.inside.Add(r.ReadInt32());
                        int na = r.ReadInt32(); res.rowR = new Vector2[na]; res.rowL = new Vector2[na]; res.sR = new float[na]; res.sL = new float[na]; res.yR = new float[na]; res.yL = new float[na]; res.grade = new float[na]; res.cut = new float[na]; var half = new bool[na]; var onLine = new List<Vector2>(na); float widest = 0f;
                        for (int i = 0; i < na; i++)
                        {
                            int id = r.ReadInt32(); bool fromA = r.ReadInt32() != 0; float row = r.ReadSingle(); res.arms.Add(new JunctionOutline.Arm { id = id, fromA = fromA, edgeLength = map.edges[id].length, name = map.edges[id].name ?? "", oneway = map.edges[id].oneway });
                            b.rowOf[id] = row; res.sR[i] = res.sL[i] = res.cut[i] = row; res.rowR[i] = R2(r); res.rowL[i] = R2(r); half[i] = r.ReadInt32() != 0; onLine.Add(R2(r)); float w = (res.rowL[i] - res.rowR[i]).magnitude; if (w > widest) { widest = w; b.mainEdge = id; }
                        }
                        var o = new List<long>(); for (int i = 0; i < na; i++) if (half[i]) o.Add(((long)res.arms[i].id << 32) | (uint)res.arms[(i + 1) % na].id);
                        res.outline = RL(r); var rec = new OlRec { b = b, open = o.ToArray(), line = onLine }; int no = res.outline.Count;
                        for (int q = 0; q < no; q++) if (r.ReadInt32() != 0) rec.mouths.Add((res.outline[q] + org, res.outline[(q + 1) % no] + org));
                        int nh = r.ReadInt32(); for (int h = 0; h < nh; h++) { res.holeKind.Add(r.ReadInt32()); res.holeKerb.Add(0.15f); res.holes.Add(RL(r)); }
                        // what kind of place it is: a street that splits in its two halves, a T, a crossing; the main node is the one with the most streets
                        int most = -1; foreach (int n in b.nodes) { int d = map.nodeEdges[n].Count; if (d > most || (d == most && n < b.mainNode)) { most = d; b.mainNode = n; } }
                        bool split = na == 3 && b.nodes.Count == 1; if (split) { int ow = 0; string nm = null; bool one = true; foreach (var a in res.arms) { if (a.oneway) ow++; if (nm == null) nm = a.name; else one &= nm == a.name; } split = ow == 2 && one && nm.Length > 0; }
                        b.surveyKind = split ? 4 : na == 3 ? 0 : 2; b.slip = b.nodes.Count > 1; rec.R = res.rowR; rec.L = res.rowL; rec.ring = res.outline; rec.holes = res.holes; rec.kind = res.holeKind; l.Add(rec);
                    }
                    // the curb beside every row, 16 m out, as surveyed: per street piece knots of s, left, right, weight left, weight right
                    olCurb.Clear();
                    if (r.BaseStream.Position + 8 <= r.BaseStream.Length && new string(r.ReadChars(4)) == "CURB")
                        for (int k = r.ReadInt32(); k > 0; k--) { int e = r.ReadInt32(); var v = new float[5 * r.ReadInt32()]; for (int q = 0; q < v.Length; q++) v[q] = r.ReadSingle(); if (v.Length > 0) olCurb[e] = v; }
                    olTr.Clear(); if (r.BaseStream.Position + 8 <= r.BaseStream.Length && new string(r.ReadChars(4)) == "TRCD") for (int k = r.ReadInt32(); k > 0; k--) olTr.Add(r.ReadInt32());   // (GROUND 12-31) which outlines are a whole road laid as the survey drew it (by their owner node)
                }
                olAll = l; Debug.Log($"[Outline145] {l.Count} junction outlines from the survey loaded (CityPlan/{OlFile})");
            }
            catch (System.Exception ex) { olAll = null; Debug.LogWarning("[Outline145] " + OlFile + " unreadable (" + ex.Message + "): the stored junctions stay"); }
            return olAll;
        }

        static readonly Dictionary<int, float[]> olCurb = new Dictionary<int, float[]>();
        /// <summary>Near an outline's row the road's curb is the surveyed one (the lane plan's own measure may hold a corner's curve in its widths, or stop short of it: the road met the corner with a step). False: this side has none here.</summary>
        /// <param name="w">(12-29) How much it counts, 0 to 1: at the row the surveyed curb alone decides, also where the plan's lanes would need more (13th Street under the railroad bridge stood 11 ft out: a third lane that is not there).</param>
        static bool OlCurbAt(CityMap map, int ei, float s, bool plus, ref float t, out float w)
        {
            w = 0f; if (!Outline145On || OlLoad(map) == null || !olCurb.TryGetValue(ei, out var v)) return false;
            int n = v.Length / 5, k = 0, o = plus ? 1 : 2; while (k < n && v[5 * k] < s) k++;
            int a = Mathf.Clamp(k - 1, 0, n - 1), b = Mathf.Min(k, n - 1); float d = v[5 * b] - v[5 * a], u = d > 1e-4f ? Mathf.Clamp01((s - v[5 * a]) / d) : 0f; w = Mathf.Lerp(v[5 * a + o + 2], v[5 * b + o + 2], u) * Mathf.Clamp01(1f - (Mathf.Max(v[0] - s, s - v[5 * (n - 1)]) - 1.1f) / 4f); if (w < 0.01f)
            {
                // (GROUND 12-29) inside the crossing, behind the row, the plan may know nothing at all: the row's own width goes on to the node. Left unknown, that gap was eased back along the street, over the surveyed curb (Brevard at 6th: 3 ft too wide)
                w = 0f; if (!float.IsNaN(t)) return false; int z = 5 * (n - 1); if (s < v[0] && v[o + 2] >= 0.99f) { t = v[o]; return true; } if (s > v[z] && v[z + o + 2] >= 0.99f) { t = v[z + o]; return true; } return false;
            }   // (behind the row the plan's own value comes back: what stands at the node is the joint with the next piece, and a difference there is eased back along the road)
            float x = v[5 * a + o + 2] <= 0f ? v[5 * b + o] : v[5 * b + o + 2] <= 0f ? v[5 * a + o] : Mathf.Lerp(v[5 * a + o], v[5 * b + o], u); t = float.IsNaN(t) ? x : Mathf.Lerp(t, x, w); return true;
        }

        /// <summary>(GROUND 12-29, PSX_CITY_OUTLINEPROFILE=1) 0 where an outline's own curb holds this side of the street, 1 elsewhere: an exit or turn lane may not push the road out over a surveyed curb (North Tryon at 13th, 16 ft
        /// too wide at the row). Behind the row, inside the crossing, the row's word goes on to the node.</summary>
        static float OlFree(int ei, float s, bool plus)
        {
            if (!OutlineProfileOn || olAll == null || !olCurb.TryGetValue(ei, out var v)) return 1f;
            int z = v.Length - 5, o = plus ? 3 : 4; if (s <= v[0]) return v[o] >= 0.99f ? 0f : 1f; if (s >= v[z]) return v[z + o] >= 0.99f ? 0f : 1f;
            int k = 5; while (k < z && v[k] < s) k += 5; float d = v[k] - v[k - 5]; return 1f - Mathf.Clamp01(Mathf.Lerp(v[k - 5 + o], v[k + o], d > 1e-4f ? (s - v[k - 5]) / d : 0f));
        }

        /// <summary>(GROUND 12-29, PSX_CITY_OUTLINEPROFILE=1) A planned street piece whose curb is traced, or surveyed at an outline's row. The merge zones took back the narrowing its surveyed width had been measured with, and the street stood a lane too wide
        /// (North Tryon Street north of 13th: 11 ft at the crossing).</summary>
        internal static bool OlKeepsWidth(CityMap map, int ei)
        {
            if (!OutlineProfileOn || !Outline145On || map.edges[ei].plan == null || OlLoad(map) == null || !(olCurb.ContainsKey(ei) || CtHas(ei))) return false;
            Debug.Log($"[OlKeepsWidth] piece {ei} {map.edges[ei].name}: a merge leaves its surveyed width alone"); return true;
        }

        /// <summary>A street without a lane plan of its own (a ramp) whose curb at an outline's row is surveyed: its pavement goes to that row's width too.</summary>
        static bool OlRowHas(CityMap map, int ei) => RoundaboutOn && Outline145On && OlLoad(map) != null && olCurb.ContainsKey(ei);
        /// <summary>Before the stored junctions: every outline of the plan that fits the roads is that junction.</summary>
        static void OlSolve(CityMap map, List<JunctionSurfaces.Built> got, Dictionary<int, JunctionSurfaces.Built> at)
        {
            var l = OlLoad(map); if (l == null) return; olOf.Clear(); OlTaken = OlRefused = 0; SpPlanEnsure(map); if (spPlan != null) { foreach (int n in olPut) spPlan.Remove(n); foreach (var b in olGone) spPlan[b.ownerNode] = b; } olPut.Clear(); olGone.Clear(); OlRows.Clear(); OlWhy.Clear(); var sw = System.Diagnostics.Stopwatch.StartNew();
            foreach (var x in l)
            {
                var b = x.b; string why = null; foreach (int n in b.nodes) if (JunctionSurfaces.AtNode(n) != null) why = "measured by hand"; else if (at.ContainsKey(n)) why = "a node of it is taken";
                if (why == null && !OlFit(map, x, out why)) { }
                if (why != null) { OlRefused++; OlWhy.Add($"n{b.ownerNode}: {why}"); continue; }
                if (CornerLevelOn) ClSides(map, b);
                // it stands in the plan in the place of the stored junctions that share a node with it: signals, crosswalks and traffic read the plan
                if (spPlan != null) { foreach (var o in new List<JunctionSurfaces.Built>(spPlan.Values)) foreach (int n in o.nodes) if (b.nodes.Contains(n)) { spPlan.Remove(o.ownerNode); olGone.Add(o); break; } spPlan[b.ownerNode] = b; olPut.Add(b.ownerNode); }
                SpTaken[SpK(b.surveyKind)]++; foreach (long k in x.open) SpOpenPairs.Add(k); SpInfo[b.ownerNode] = $"[OUTLINE 145] {b.nodes.Count} nodes, {b.res.arms.Count} arms, {b.res.holes.Count} islands";
                got.Add(b); foreach (int n in b.nodes) { at[n] = b; olOf[n] = x; } OlTaken++;
            }
            cpPatchedOf = null; if (RoundaboutOn) RbReady();   // (the rings' splitter islands stand in the island plan before a tile asks it)
            Debug.Log($"[Outline145] {OlTaken} junctions on their surveyed outline, {OlRefused} refused{(OlWhy.Count > 0 ? ": " + string.Join("; ", OlWhy) : "")}, {sw.Elapsed.TotalMilliseconds:0} ms");
            if (OutlineProfileOn) Debug.Log("[Outline145] streets' own heights kept, largest difference from the rows' surface: " + string.Join("; ", OlProfiled) + (ThruPlaneOn ? $" [ThruPlane] {ThPlanes} junctions on their through road's plane ({ThCross} shared with a street that crosses), none through at " + string.Join(" ", ThNone) : ""));
            string f = System.Environment.GetEnvironmentVariable("PSX_OL_ROWS"); if (!string.IsNullOrEmpty(f)) System.IO.File.WriteAllText(f, "junction\tpiece\tend\ts\tleft_off_ft\tright_off_ft\twidth_ft\tshared\n" + string.Join("\n", OlRows) + "\n");
            // (tools) every street's pavement edges as built, every 4 m, for the comparison of the whole city with the survey without a tile: piece, metres, left (towards SectionLeft), right
            f = System.Environment.GetEnvironmentVariable("PSX_EXT_DUMP"); if (!string.IsNullOrEmpty(f)) using (var w = new System.IO.BinaryWriter(System.IO.File.Create(f))) foreach (var e in map.edges) { if (e.a == e.b || e.length < 4f) continue; int n = Mathf.CeilToInt(e.length / 4f); for (int i = 0; i <= n; i++) { float t = e.length * i / n; LineModel.Extents(e, t, out float eM, out float eP); w.Write(e.index); w.Write(t); w.Write(eP); w.Write(eM); } }
            // (tools) and the outer edges of the lanes themselves, without shoulder, merge lane or what the survey adds: PSX_LANE_DUMP, the same layout
            f = System.Environment.GetEnvironmentVariable("PSX_LANE_DUMP"); if (!string.IsNullOrEmpty(f)) using (var w = new System.IO.BinaryWriter(System.IO.File.Create(f))) foreach (var e in map.edges) { if (e.a == e.b || e.length < 4f) continue; int n = Mathf.CeilToInt(e.length / 4f); for (int i = 0; i <= n; i++) { float t = e.length * i / n; LineModel.ExtentsNoAux(e, t, out float eM, out float eP); w.Write(e.index); w.Write(t); w.Write(eP - e.shl); w.Write(eM - e.shr); } }
        }

        /// <summary>The street pieces that are an arm of a surveyed outline.</summary>
        static HashSet<int> OlArms(CityMap map) { var h = new HashSet<int>(); if (Outline145On && OlLoad(map) is List<OlRec> l) foreach (var x in l) foreach (var a in x.b.res.arms) h.Add(a.id); return h; }

        /// <summary>The rows on the road's own corners (what is left between road and survey is taken out over a few feet), the heights from the road, the sheet filled.</summary>
        static bool OlFit(CityMap map, OlRec x, out string why)
        {
            why = null; var b = x.b; var r = b.res; r.rowR = x.R; r.rowL = x.L; r.outline = x.ring; r.holes = x.holes; r.holeKind = x.kind; r.refused = null; int na = r.arms.Count; var nR = new Vector2[na]; var nL = new Vector2[na]; var ic = System.Globalization.CultureInfo.InvariantCulture;
            for (int i = 0; i < na; i++)
            {
                var a = r.arms[i]; var e = map.edges[a.id]; float row = b.rowOf[a.id], s = Mathf.Clamp(a.fromA ? row : e.length - row, 0f, e.length); var left = LineModel.SectionLeft(e, s); if (!a.fromA) left = -left;   // (the ribbon's own cross section: a split's branch end is turned on to the road's end line)
                LineModel.Extents(e, s, out float eM, out float eP); var p = e.PointAt(s) - b.origin;
                if ((p - x.line[i]).sqrMagnitude > 0.01f) { why = $"solved on another map: street e{a.id} runs {(p - x.line[i]).magnitude:0.00} m from where it ran"; return false; }
                nL[i] = p + left * (a.fromA ? eP : eM); nR[i] = p - left * (a.fromA ? eM : eP); float s2 = Mathf.Clamp(a.fromA ? s + 2f : s - 2f, 0f, e.length), run = Mathf.Abs(s2 - s); r.yR[i] = r.yL[i] = e.YAt(s); r.grade[i] = run > 0.5f ? (e.YAt(s2) - r.yR[i]) / run : 0f;
                var u = (r.rowL[i] - r.rowR[i]).normalized; float dl = Vector2.Dot(nL[i] - r.rowL[i], u), dr = Vector2.Dot(r.rowR[i] - nR[i], u);
                bool inL = System.Array.IndexOf(x.open, ((long)a.id << 32) | (uint)r.arms[(i + 1) % na].id) >= 0, inR = System.Array.IndexOf(x.open, ((long)r.arms[(i + na - 1) % na].id << 32) | (uint)a.id) >= 0;
                OlRows.Add(string.Format(ic, "{0}\t{1}\t{2}\t{3:0.00}\t{4:0.0}\t{5:0.0}\t{6:0.0}\t{7}", b.ownerNode, a.id, a.fromA ? "a" : "b", s, dl / 0.3048f, dr / 0.3048f, (r.rowL[i] - r.rowR[i]).magnitude / 0.3048f, (inL ? "L" : "") + (inR ? "R" : "")));   // (shared: no curb on that side, the next street begins there)
                if ((!inL && Mathf.Abs(dl) > OlMostM) || (!inR && Mathf.Abs(dr) > OlMostM)) { why = $"the street e{a.id} lies {Mathf.Max(Mathf.Abs(dl), Mathf.Abs(dr)):0.0} m off the survey at its row"; return false; }
            }
            // two halves of a street with no median between them at the row: each road measures itself across to the far curb, and the two rows would lie over each other (node 9143, Eastway Drive: the outline crossed itself and was refused). They meet where the survey has them meet
            for (int i = 0; i < na; i++)
            {
                int j = (i + 1) % na; if (System.Array.IndexOf(x.open, ((long)r.arms[i].id << 32) | (uint)r.arms[j].id) < 0) continue;
                var u = (r.rowL[i] - r.rowR[i]).normalized; if (Vector2.Dot(nL[i] - nR[j], u) > OlOverM) { nL[i] = r.rowL[i]; nR[j] = r.rowR[j]; }
            }
            var o = r.outline; int mo = o.Count; int At(Vector2 q) { for (int k = 0; k < mo; k++) if ((o[k] - q).sqrMagnitude < 1e-4f) return k; return -1; }
            var ring = new List<Vector2>(mo + 8);
            for (int i = 0; i < na; i++)
            {
                int j = (i + 1) % na, iL = At(r.rowL[i]), iR = At(r.rowR[j]); if (iL < 0 || iR < 0) { why = "a row's corner is not on its outline"; return false; } ring.Add(nR[i]); ring.Add(nL[i]); int cnt = (iR - iL + mo) % mo; if (cnt <= 1) continue;
                var S = new List<Vector2>(cnt + 1); for (int q = 0; q <= cnt; q++) S.Add(o[(iL + q) % mo]); var arc = new float[cnt + 1]; for (int q = 1; q <= cnt; q++) arc[q] = arc[q - 1] + (S[q] - S[q - 1]).magnitude;
                Vector2 di = nL[i] - S[0], dj = nR[j] - S[cnt]; float Li = Mathf.Min(Mathf.Clamp(8f * di.magnitude, 1f, 9f), 0.45f * arc[cnt]), Lj = Mathf.Min(Mathf.Clamp(8f * dj.magnitude, 1f, 9f), 0.45f * arc[cnt]);
                // a long straight stretch beside a row is cut where the shift ends, so the rest of it stays on the surveyed curb
                void Cut(float w) { for (int q = 1; q < S.Count; q++) { float a0 = 0f; for (int z = 1; z < q; z++) a0 += (S[z] - S[z - 1]).magnitude; float l0 = (S[q] - S[q - 1]).magnitude; if (w > a0 + 0.4f && w < a0 + l0 - 0.4f) { S.Insert(q, Vector2.Lerp(S[q - 1], S[q], (w - a0) / l0)); return; } } }
                if (di.magnitude > 0.02f) { Cut(0.5f * Li); Cut(Li); } if (dj.magnitude > 0.02f) { float tot = arc[cnt]; Cut(tot - Lj); Cut(tot - 0.5f * Lj); }
                float at0 = 0f, all = arc[cnt]; for (int q = 1; q + 1 < S.Count; q++) { at0 += (S[q] - S[q - 1]).magnitude; ring.Add(S[q] + di * (1f - SpSm(at0 / Li)) + dj * (1f - SpSm((all - at0) / Lj))); }
            }
            r.rowR = nR; r.rowL = nL; r.far = null; string fit = JunctionOutline.FitRows(r); if (TracedOn && OlTrc(b)) { OlFar(map, b); fit = null; } if (fit != null) { why = fit; return false; } r.prof = null; if (OutlineProfileOn && r.far == null) { OlProfile(map, b); if (ThruPlaneOn) OlThru(map, b); }
            var holes = new List<List<Vector2>>(r.holes); int nh = holes.Count; var hk = new List<int>(r.holeKind); bool ok, lean = JunctionOutline.Lean; float floor = JunctionOutline.LeanFloorM; JunctionOutline.Lean = true; JunctionOutline.LeanFloorM = 2.5f;
            try { ok = JunctionOutline.Refill(r, ring, holes); } finally { JunctionOutline.Lean = lean; JunctionOutline.LeanFloorM = floor; }
            if (!ok) { why = "the outline crosses itself or does not fill (" + (JunctionOutline.SelfCross(ring) ?? "fill") + ")"; return false; } if (r.holes.Count != nh) { why = "an island the fill does not hold"; return false; } for (int h = 0; h < nh; h++) r.holeKind[h] = hk[h];
            b.min = b.max = r.outline[0]; foreach (var q in r.outline) { b.min = Vector2.Min(b.min, q); b.max = Vector2.Max(b.max, q); } return true;
        }

        /// <summary>The band of concrete under a street's edge and walk, a segment of the map's line: never wider than the planned pavement anywhere along it, and none inside a junction on its surveyed outline.
        /// (It was as wide as the segment's wider end all along, and ran on to the node: where the surveyed corner stands nearer, it lay behind the walk as a pale wedge.)</summary>
        static void OlBand(CityMap.Edge e, int seg, Vector2 lf)
        {
            float s0 = e.s[seg], s1 = e.s[seg + 1], lo = 0f, hi = e.length; if (hi < 1f) return;
            if (olOf.TryGetValue(e.a, out var x)) { if (x.b.inside.Contains(e.index)) return; if (x.b.rowOf.TryGetValue(e.index, out float r) && ArmAt(x, e.index, true)) lo = r; }
            if (olOf.TryGetValue(e.b, out x)) { if (x.b.inside.Contains(e.index)) return; if (x.b.rowOf.TryGetValue(e.index, out float r) && ArmAt(x, e.index, false)) hi = e.length - r; }
            float a = Mathf.Max(s0, lo), b = Mathf.Min(s1, hi); if (b - a < 0.2f) return; int n = Mathf.Max(1, Mathf.CeilToInt((b - a) / 8f));
            for (int i = 0; i < n; i++)
            {
                float u = Mathf.Lerp(a, b, i / (float)n), v = Mathf.Lerp(a, b, (i + 1) / (float)n), l = float.MinValue, h = float.MaxValue;   // (the strip every station of the piece has paved)
                for (int k = 0; k <= 4; k++) { float s = Mathf.Lerp(u, v, k / 4f); h = Mathf.Min(h, e.plan.P(s)); l = Mathf.Max(l, -e.plan.M(s)); }
                if (h - l < 1.2f) continue; Vector2 A = Vector2.Lerp(e.pts[seg], e.pts[seg + 1], (u - s0) / Mathf.Max(1e-3f, s1 - s0)), B = Vector2.Lerp(e.pts[seg], e.pts[seg + 1], (v - s0) / Mathf.Max(1e-3f, s1 - s0)); var m = lf * (0.5f * (h + l)); G2Add(A + m, B + m, 0.5f * (h - l) - 0.3f, 0f, 0f, 2);
            }
        }
        /// <summary>(GROUND 12-31, Albemarle Road) A ROAD AS ONE SURFACE. The county's survey has a road's pavement as one drawn shape from block to block; such a shape is cut in the middle of a block, not at every crossing, and laid as
        /// one sheet with the medians standing on it. It is longer than a junction (over 500 ft), so it takes its heights from its streets' own lines and not from a plane through its ends.
        /// PSX_CITY_TRACED=1 (anything else: OFF, a shape that long is refused as before when its rows lie off one plane).</summary>
        public static readonly bool TracedOn = System.Environment.GetEnvironmentVariable("PSX_CITY_TRACED") == "1";
        static readonly HashSet<int> olTr = new HashSet<int>(); static bool OlTrc(JunctionSurfaces.Built b) => olTr.Contains(b.ownerNode);
        // ---- (GROUND 12-31) A ROAD LAID AS ONE SURFACE: the pavement edge of every street in it is the surface's own edge. The halves of a divided road without a lane plan kept today's width (Albemarle Road: 9 ft too wide):
        // lots were cut off 9 ft from the curb, the walks found no street beside them, and past the last row the road stood 9 ft out. Per street and side the distance to the surveyed edge every 2 m (NaN: nothing beside it, as
        // across the median); past the row it goes over into today's width in 100 ft.
        static volatile Dictionary<int, float[][]> olOwn; static readonly object olOwnLock = new object(); const float OlOwnStep = 2f, OlOwnOut = 30f;
        internal static void OlOwnExt(CityMap.Edge e, float s, ref float eMinus, ref float ePlus)
        {
            var all = olOwn; if (all == null || !all.TryGetValue(e.index, out var v)) return;
            for (int side = 0; side < 2; side++)
            {
                var d = v[side]; if (d == null) continue; float u = Mathf.Clamp(s, 0f, e.length) / OlOwnStep; int i = Mathf.Min((int)u, d.Length - 2), n = d.Length; float own = side == 0 ? ePlus : eMinus, a = d[i], b = d[i + 1], w = 1f, x;
                if (!float.IsNaN(a) && !float.IsNaN(b)) x = Mathf.Lerp(a, b, u - i);
                else if (!float.IsNaN(a) || !float.IsNaN(b)) { bool first = !float.IsNaN(a); x = first ? a : b; w = 1f - Mathf.Clamp01((first ? u - i : i + 1 - u) * OlOwnStep / OlOwnOut); }
                else { int lo = i, hi = i + 1; while (lo >= 0 && float.IsNaN(d[lo])) lo--; while (hi < n && float.IsNaN(d[hi])) hi++; float dl = lo >= 0 ? (u - lo) * OlOwnStep : 1e9f, dh = hi < n ? (hi - u) * OlOwnStep : 1e9f; if (Mathf.Min(dl, dh) >= OlOwnOut) continue; x = dl <= dh ? d[lo] : d[hi]; w = 1f - Mathf.Min(dl, dh) / OlOwnOut; }
                w = w * w * (3f - 2f * w); own = Mathf.Lerp(own, x, w); if (side == 0) ePlus = own; else eMinus = own;
            }
        }
        /// <summary>Once, when the streets have their planned widths: the edges of all streets in the long surfaces that have no plan of their own.</summary>
        internal static void OlOwnBuild(CityMap map)
        {
            if (!TracedOn || olOwn != null) return; lock (olOwnLock)
            {
                if (olOwn != null) return; var all = new Dictionary<int, float[][]>(); var l = OlLoad(map);
                if (l != null) foreach (var x in l)
                {
                    var o = x.b.res.outline; if (!OlTrc(x.b)) continue; var org = x.b.origin;
                    void One(int ei, float from, float to)
                    {
                        if (slN != null && slN[ei] > 0 || to - from < 6f) return; var e = map.edges[ei]; int n = Mathf.CeilToInt(e.length / OlOwnStep) + 1; if (!all.TryGetValue(ei, out var v)) all[ei] = v = new float[2][];
                        for (int side = 0; side < 2; side++)
                        {
                            var d = v[side]; if (d == null) { d = new float[n + 1]; for (int i = 0; i <= n; i++) d[i] = float.NaN; } int got = 0;
                            for (int i = 0; i < n; i++)
                            {
                                float s = i * OlOwnStep; if (s < from - 0.01f || s > to + 0.01f) continue; var p = e.PointAt(s) - org; var t = e.TangentAt(s); var m = LineModel.SectionLeft(e, s) * (side == 0 ? 1f : -1f); float best = 12f;
                                for (int k = 0; k < o.Count; k++)
                                {
                                    Vector2 a = o[k] - p, ab = o[(k + 1) % o.Count] - o[k]; float den = m.x * ab.y - m.y * ab.x; if (Mathf.Abs(den) < 1e-6f || Mathf.Abs(Vector2.Dot(ab.normalized, t)) < 0.94f) continue;
                                    float r = (a.x * ab.y - a.y * ab.x) / den, q = (a.x * m.y - a.y * m.x) / den; if (q < -1e-3f || q > 1.001f || r < 1.5f || r >= best) continue; best = r;
                                }
                                if (best < 12f) { d[i] = best; got++; }
                            }
                            if (got < 3) continue;
                            // over driveway mouths and side streets: from the curb before to the curb behind
                            int last = -1; for (int i = 0; i < n; i++) { if (float.IsNaN(d[i])) continue; if (last >= 0) for (int k = last + 1; k < i; k++) d[k] = Mathf.Lerp(d[last], d[i], (float)(k - last) / (i - last)); last = i; }
                            v[side] = d;
                        }
                        if (v[0] == null && v[1] == null) all.Remove(ei);
                        else Debug.Log(System.FormattableString.Invariant($"[OlOwn] piece {ei} {e.name}: the surface's own edge from {from:0} to {to:0} m, left {(v[0] == null ? "-" : v[0][Mathf.Clamp((int)(0.5f * (from + to) / OlOwnStep), 0, n - 1)].ToString("0.0"))} right {(v[1] == null ? "-" : v[1][Mathf.Clamp((int)(0.5f * (from + to) / OlOwnStep), 0, n - 1)].ToString("0.0"))}"));
                    }
                    foreach (int ei in x.b.inside) One(ei, 0f, map.edges[ei].length);
                    foreach (var a in x.b.res.arms) if (x.b.rowOf.TryGetValue(a.id, out float r)) One(a.id, a.fromA ? 0f : r, a.fromA ? r : map.edges[a.id].length);
                }
                olOwn = all;
            }
        }
        /// <summary>The driveway mouths of a road laid as the survey drew it, for the mouth grade: the lot behind meets the end of the mouth at its height (three lots east of Central Avenue lay 7 in under it, behind a green bank).
        /// The same mouth from the driveway lists, read at the street's edge, goes.</summary>
        static void OlTracedMouths(CityMap map, Vector2 min, Vector2 max)
        {
            var l = OlLoad(map); if (l == null) return;
            foreach (var x in l)
            {
                if (!OlTrc(x.b)) continue; var o = x.b.res.outline; float turn = 0f; for (int i = 0; i < o.Count; i++) { Vector2 a = o[i], b = o[(i + 1) % o.Count]; turn += a.x * b.y - a.y * b.x; }
                foreach (var (a, b) in x.mouths)
                {
                    var d = b - a; float len = d.magnitude; if (len < 2.2f) continue; d /= len; var F = 0.5f * (a + b); if (F.x < min.x - 30f || F.x > max.x + 30f || F.y < min.y - 30f || F.y > max.y + 30f) continue;
                    var n = turn > 0f ? new Vector2(d.y, -d.x) : new Vector2(-d.y, d.x); var t = new Vector2(-n.y, n.x); int ne = Mathf.Max(3, Mathf.CeilToInt(len / 0.5f) + 1); var m = new MouthRec { F = F, n = n, t = t, hw = Mathf.Max(0.6f, 0.5f * len - 1f), lot = false, side = 1, edge = -1, ea = new float[ne], ev = new float[ne], ey = new float[ne] };
                    bool ok = true; for (int i = 0; i < ne && ok; i++) { m.ea[i] = Mathf.Lerp(-0.5f * len, 0.5f * len, i / (ne - 1f)); ok = SpFillY(x.b.res, F + t * Mathf.Clamp(m.ea[i], 0.05f - 0.5f * len, 0.5f * len - 0.05f) - n * 0.05f - x.b.origin, out m.ey[i]); }
                    if (!ok) { Debug.LogWarning(System.FormattableString.Invariant($"[OlTracedMouths] mouth at ({F.x:0.0}, {F.y:0.0}): no height of its own, left as it is")); continue; }
                    float best = 60f; void Near(int ei) { var e = map.edges[ei]; for (int k = 0; k + 1 < e.pts.Length; k++) { Vector2 p = e.pts[k], ab = e.pts[k + 1] - p; float l2 = ab.sqrMagnitude; if (l2 < 1e-6f) continue; float f = Mathf.Clamp01(Vector2.Dot(F - p, ab) / l2), dd = (F - p - ab * f).magnitude; if (dd >= best) continue; best = dd; m.edge = ei; m.s = e.s[k] + f * Mathf.Sqrt(l2); } }
                    foreach (int ei in x.b.inside) Near(ei); foreach (var q in x.b.res.arms) Near(q.id); if (m.edge < 0) continue;
                    mouthRecs.RemoveAll(z => z.ea == null && Vector2.Dot(z.n, n) > 0.5f && Mathf.Abs(Vector2.Dot(z.F - F, t)) < z.hw + 0.5f * len && Mathf.Abs(Vector2.Dot(z.F - F, n)) < 12f); mouthRecs.Add(m);
                }
            }
        }
        /// <summary>(GROUND 12-31) A DRIVEWAY ON A ROAD LAID AS ONE SURFACE. The surface's edge runs straight past it (a street has round corners and an open end in the outline, a driveway has neither): the curb only drops over
        /// its width, the sidewalk goes through on its own line and the apron is concrete, as at every driveway of the game. Here it stands at the surface's own edge and square to it. False: the place is not on such a road.</summary>
        static bool OlTracedDrive(CityMap map, in SurveyMouth m, CityMap.Edge e, float s, float hw, int i, out CityHouses.Driveway d)
        {
            d = null; var l = OlLoad(map); if (l == null) return false; var Q = e.PointAt(s); var dir = LineModel.SectionLeft(e, s) * (m.side > 0 ? 1f : -1f);
            foreach (var x in l)
            {
                if (!OlTrc(x.b)) continue; var o = x.b.res.outline; var p = Q - x.b.origin; if (!JunctionOutline.InPoly(o, p)) continue; float best = 1e9f; Vector2 t = default;
                for (int k = 0; k < o.Count; k++)
                {
                    Vector2 a = o[k] - p, ab = o[(k + 1) % o.Count] - o[k]; float den = dir.x * ab.y - dir.y * ab.x; if (Mathf.Abs(den) < 1e-6f) continue;
                    float r = (a.x * ab.y - a.y * ab.x) / den, q = (a.x * dir.y - a.y * dir.x) / den; if (q < 0f || q > 1f || r <= 0f || r >= best) continue; best = r; t = ab.normalized;
                }
                if (best > 40f) return true; var n = new Vector2(-t.y, t.x); if (Vector2.Dot(n, dir) < 0f) n = -n; t = new Vector2(n.y, -n.x); var F = Q + dir * best; if (OlMouth(x.b.ownerNode, F)) return true;
                float len = Mathf.Max(0.6f, m.reach + 0.35f - best);   // (the lot begins at the apron's back: ten feet of slab on the lot's asphalt at the same height came through it in splinters, Albemarle Road, 12-31)
                if (len > SurveyMouthMaxM) { SurveyLotStats.mouthsFar++; return true; }
                var T = F + n * len; d = new CityHouses.Driveway { foot = F, target = T, nrm = n, along = t, edge = e.index, s = s, len = len, owner = -1 - i }; float fw = hw + CityHouses.FlareM, fr = Mathf.Min(CityHouses.FlareRunM, len);
                d.quad[0] = F - t * hw; d.quad[1] = F + t * hw; d.quad[2] = T + t * hw; d.quad[3] = T - t * hw; d.flare[0] = F - t * fw; d.flare[1] = F + t * fw; d.flare[2] = F + n * fr + t * hw; d.flare[3] = F + n * fr - t * hw;
                d.min = d.max = F; foreach (var v in d.quad) { d.min = Vector2.Min(d.min, v); d.max = Vector2.Max(d.max, v); } foreach (var v in d.flare) { d.min = Vector2.Min(d.min, v); d.max = Vector2.Max(d.max, v); }
                SurveyLotStats.mouthsBuilt++; return true;
            }
            return false;
        }
        /// <summary>The tile that draws such a road draws its curbs and walks far out of its own square: it must know every driveway along them.</summary>
        static void OlTracedDrives(CityMap map, Vector2 min, Vector2 max, List<CityHouses.Driveway> into)
        {
            var l = OlLoad(map); if (l == null) return;
            foreach (var x in l)
            {
                if (!OlTrc(x.b)) continue; var c = map.nodes[x.b.ownerNode]; if (c.x < min.x || c.x >= max.x || c.y < min.y || c.y >= max.y) continue; var all = new List<CityHouses.Driveway>(32); var g = Vector2.one * 4f;
                CityHouses.DrivewaysNearBound(map, x.b.origin + x.b.min - g, x.b.origin + x.b.max + g, all); foreach (var d in all) if (!into.Contains(d)) into.Add(d);
            }
        }
        /// <summary>The grade behind a driveway that crosses such a road's sidewalk: from the surface's own edge and height, the walk's back where the survey has it.</summary>
        static void OlTracedDriveMouth(CityMap map, CityHouses.Driveway d)
        {
            var l = OlLoad(map); float hw = 0.5f * (d.quad[1] - d.quad[0]).magnitude; var e = map.edges[d.edge]; int ne = Mathf.CeilToInt((2f * hw + 2f) / 0.5f) + 1;
            foreach (var x in l)
            {
                if (!OlTrc(x.b) || !JunctionOutline.InPoly(x.b.res.outline, d.foot - d.nrm * 0.3f - x.b.origin)) continue;
                var m = new MouthRec { F = d.foot, n = d.nrm, t = d.along, hw = hw, lot = false, side = Vector2.Dot(d.nrm, LineModel.SectionLeft(e, d.s)) > 0f ? 1 : -1, edge = d.edge, s = d.s, ea = new float[ne], ev = new float[ne], ey = new float[ne] };
                for (int i = 0; i < ne; i++) { float a = m.ea[i] = Mathf.Lerp(-hw - 1f, hw + 1f, i / (ne - 1f)); if (!SpFillY(x.b.res, d.foot + d.along * a - d.nrm * 0.1f - x.b.origin, out m.ey[i])) { Debug.LogWarning(System.FormattableString.Invariant($"[OlTracedMouths] driveway at ({d.foot.x:0.0}, {d.foot.y:0.0}): no height of its own, left as it is")); return; } }
                var w = SurveyWalkScope(() => { float sx = 0f, sy = 0f; return WsLoaded(map) && WsRead(e, m.side, d.s, out sx, out sy) ? new Vector2(sx, sy) : Vector2.zero; }); m.wb = Mathf.Max(CurbOnlyW, w.y < WalkMinM ? 0f : w.x + w.y); mouthRecs.Add(m); return;
            }
        }
        /// <summary>The streets inside the surfaces traced from the survey, and those that meet them (there the rules' crosswalk stood 60 ft behind the traced one, at the surface's end).</summary>
        static HashSet<int> OlTracedArms(CityMap map)
        {
            if (olTrStreets == null) { var h = new HashSet<int>(); var l = OlLoad(map); if (l != null) foreach (var x in l) if (OlTrc(x.b)) { h.UnionWith(x.b.inside); foreach (var a in x.b.res.arms) h.Add(a.id); } olTrStreets = h; }
            return olTrStreets;
        }
        /// <summary>A street with lanes of its own (class 1 and up) that a surface traced from the survey covers or meets, and whose sides the walk plan gives a curb (tools/city/uc_owwalk.py, "curb"): Albemarle Road had walk and curb only near its lights.</summary>
        static HashSet<int> olTrStreets;
        static bool OlTracedStreet(CityMap map, CityMap.Edge e)
        {
            if (e.cls < 1 || e.link || e.bridge || e.tunnel || !SurveyLoaded(map) || swSide[e.index, 0] != 1 && swSide[e.index, 1] != 1) return false;
            return OlTracedArms(map).Contains(e.index);
        }
        /// <summary>Does the point lie on a driveway mouth's end of a road laid as the survey drew it?</summary>
        /// <summary>On a road laid as one surface the paint is the plan's alone. The old lanes' lines were still laid across it as strips and then recolored with the asphalt beside the line: from far off the line bled back in, faint second dashes and a thin
        /// reddish yellow line between the traced lanes (Albemarle Road, 12-31, seen by the coordinator from above). Where the plan has the word no such strip is laid, and the surface is not cut for it.</summary>
        static void OlPlanStrips(int node, Vector2 o)
        {
            if (!olTr.Contains(node)) return;
            foreach (var st in throughStrips) for (int q = 0; q + 1 < st.c.Count && q < st.paint.Count; q++) if (st.paint[q] && PpZoneAt(0.5f * (st.c[q] + st.c[q + 1]) + o) && PpZoneAt(st.c[q] + o) && PpZoneAt(st.c[q + 1] + o)) st.paint[q] = false;
        }
        static bool OlTracedMouthAt(CityMap map, Vector2 p) { var l = OlLoad(map); if (l != null) foreach (var x in l) if (OlTrc(x.b) && OlMouth(x.b.ownerNode, p)) return true; return false; }
        /// <summary>A way to a parking lot that the game had made up from an old road's edge, beside a road that now lies as the survey drew it: the survey's own mouths lead in there.</summary>
        static bool OlOldWay(CityMap map, CityMap.Lot L)
        {
            if (L.survey != 0 || !L.aisleOnly || L.filler || L.ring == null || L.ring.Length > 12 || SvRingArea(L.ring) > 400f) return false; foreach (var q in L.ring) if (OlTraced(map, q)) { Debug.Log(System.FormattableString.Invariant($"[OlOldWay] way at ({q.x:0.0}, {q.y:0.0}) left out")); return true; } return false;
        }
        /// <summary>Does the point lie on a road drawn as one surface, or within 10 ft of it?</summary>
        static bool OlTraced(CityMap map, Vector2 p)
        {
            var l = OlLoad(map); if (l == null) return false;
            foreach (var x in l)
            {
                var o = x.b.res.outline; if (!OlTrc(x.b)) continue; var q = p - x.b.origin; if (JunctionOutline.InPoly(o, q)) return true; for (int i = 0; i < o.Count; i++) if (PvSeg(q, o[i], o[(i + 1) % o.Count]) < 3f) return true;
            }
            return false;
        }
        /// <summary>(GROUND 12-31) A road laid as one surface is drawn whole, with its curbs, walks and lawns, by one tile, hundreds of feet past that tile's own square. What else that tile must know there (the railroad
        /// that crosses it: the curb and the lawn stood on the track, North Tryon Street at Atando Avenue): its square grown by the surfaces it draws.</summary>
        static bool OlGrown(CityMap map, ref Vector2 lo, ref Vector2 hi)
        {
            if (!TracedOn) return false; var l = OlLoad(map); if (l == null) return false; Vector2 a = lo, b = hi; bool any = false;
            foreach (var x in l)
            {
                if (!OlTrc(x.b) || x.ring == null || x.ring.Count < 3) continue; var p = map.nodes[x.b.ownerNode]; if (p.x < a.x || p.y < a.y || p.x >= b.x || p.y >= b.y) continue; any = true;
                foreach (var q in x.ring) { lo = Vector2.Min(lo, q + x.b.origin); hi = Vector2.Max(hi, q + x.b.origin); }
            }
            return any;
        }
        /// <summary>(GROUND 12-31) Where two roads laid as one surface meet, 8 ft of the street lie between them, and the three pieces of gutter can belong to three tiles: each ran out to nothing there, a notch in the
        /// gutter on both sides of the road (North Tryon Street at 4,965 m). Is this the end of such a surface with the next one behind it? Then the gutter goes on.</summary>
        static bool OlSeamAt(CityMap map, Vector2 p)
        {
            if (!TracedOn || !(OlLoad(map) is List<OlRec> l)) return false;
            if (olSeamFor != l)
            {
                var A = new List<(Vector2 p, OlRec r)>(); foreach (var x in l) if (OlTrc(x.b)) { if (x.R != null) foreach (var q in x.R) A.Add((q + x.b.origin, x)); if (x.L != null) foreach (var q in x.L) A.Add((q + x.b.origin, x)); }
                var S = new List<Vector2>(); foreach (var a in A) foreach (var b in A) if (a.r != b.r && (a.p - b.p).sqrMagnitude < 25f) { S.Add(a.p); break; } olSeams = S; olSeamFor = l; Debug.Log($"[Traced] {S.Count} gutter ends where two traced surfaces meet");
            }
            foreach (var q in olSeams) if ((q - p).sqrMagnitude < 0.8f) return true; return false;
        }
        static List<Vector2> olSeams; static List<OlRec> olSeamFor;
        static void OlFar(CityMap map, JunctionSurfaces.Built b)
        {
            var L = new List<(Vector2[], float[])>();
            void Line(int ei, float s0, float s1)
            {
                var e = map.edges[ei]; if (s1 - s0 < 0.5f || e.tunnel) return; int n = Mathf.Max(1, Mathf.CeilToInt((s1 - s0) / 3f)); var q = new Vector2[n + 1]; var y = new float[n + 1]; for (int i = 0; i <= n; i++) { float s = Mathf.Lerp(s0, s1, i / (float)n); q[i] = e.PointAt(s) - b.origin; y[i] = e.YAt(s); } L.Add((q, y));
            }
            foreach (int ei in b.inside) Line(ei, 0f, map.edges[ei].length);
            foreach (var a in b.res.arms) { if (b.inside.Contains(a.id) || !b.rowOf.TryGetValue(a.id, out float row)) continue; var e = map.edges[a.id]; if (a.fromA) Line(a.id, 0f, Mathf.Min(row, e.length)); else Line(a.id, Mathf.Max(0f, e.length - row), e.length); }
            if (L.Count > 0) b.res.far = L;
        }
        /// <summary>The streets inside the outline and the arms up to their rows, a point every 10 ft, and how much higher each runs there than the surface through the rows alone.</summary>
        static void OlProfile(CityMap map, JunctionSurfaces.Built b)
        {
            var r = b.res; var L = new List<(Vector2[], float[])>(); float most = 0f; Vector2 at = default; int by = -1;
            void Line(int ei, float s0, float s1)
            {
                var e = map.edges[ei]; if (s1 - s0 < 0.5f || e.tunnel) return; int n = Mathf.Max(1, Mathf.CeilToInt((s1 - s0) / 3f)); var q = new Vector2[n + 1]; var dy = new float[n + 1];
                for (int i = 0; i <= n; i++) { float s = Mathf.Lerp(s0, s1, i / (float)n); q[i] = e.PointAt(s) - b.origin; dy[i] = e.YAt(s) - r.HeightRows(q[i]); if (Mathf.Abs(dy[i]) > Mathf.Abs(most)) { most = dy[i]; at = q[i] + b.origin; by = ei; } }
                L.Add((q, dy));
            }
            foreach (int ei in b.inside) Line(ei, 0f, map.edges[ei].length);
            foreach (var a in r.arms) { if (b.inside.Contains(a.id) || !b.rowOf.TryGetValue(a.id, out float row)) continue; var e = map.edges[a.id]; if (a.fromA) Line(a.id, 0f, Mathf.Min(row, e.length)); else Line(a.id, Mathf.Max(0f, e.length - row), e.length); }
            if (L.Count > 0) r.prof = L; OlProfiled.Add(System.FormattableString.Invariant($"{b.ownerNode} {most / 0.0254f:0} in at {at.x:0.0},{at.y:0.0} (piece {by})"));
        }
        static bool ArmAt(OlRec x, int e, bool atA) { foreach (var a in x.b.res.arms) if (a.id == e && a.fromA == atA) return true; return false; }

        /// <summary>A piece of the mending plan at a junction that has its surveyed outline now: it closed a gap of the old one (at North Church Street it lay as a strip of asphalt over the grass of the new corner).</summary>
        public static int OlMendsLeft;
        static bool OlStale(MendItem it, int tx, int tz)
        {
            if (olAll == null || it.p.Length == 0) return false; var c = Vector3.zero; foreach (var q in it.p) c += q; c /= it.p.Length; var p = new Vector2((float)(c.x + tx * (double)TileSize), (float)(c.z + tz * (double)TileSize));
            foreach (var x in olAll)
            {
                if (!olOf.TryGetValue(x.b.ownerNode, out var y) || y != x) continue; var q = p - x.b.origin; if (q.x < x.b.min.x - 12f || q.y < x.b.min.y - 12f || q.x > x.b.max.x + 12f || q.y > x.b.max.y + 12f) continue; var o = x.b.res.outline; if (JunctionOutline.InPoly(o, q)) return true;
                for (int i = 0; i < o.Count; i++) if (PvSeg(q, o[i], o[(i + 1) % o.Count]) < 12f) return true;
            }
            return false;
        }

        /// <summary>Beside a junction the survey's walk was not trusted and the walk had the city's width there (2.4 m); beside a junction on its surveyed outline the street's own surveyed width goes on to the corner
        /// (Little Rock Road east: 1.5 m along the street and 2.4 m over the last few steps to the junction). Only a width: where the survey has no walk beyond, as before.</summary>
        static bool OlWalkOn(CityMap map, CityMap.Edge e, int side, float s, out float w)
        {
            w = 0f; bool a = olOf.ContainsKey(e.a), b = olOf.ContainsKey(e.b); if (!a && !b) return false; bool toA = a && (!b || s < e.length - s);
            for (float d = 1f; d <= 30f; d += 1f)
            {
                float t = toA ? s + d : s - d; if (t < 0f || t > e.length) return false; if (SurveyNearJunction(map, e, side, t)) continue;
                w = SurveyWalkAt(map, e, side, t); if (w < WalkMinM) return false; w = Mathf.Min(w, 4f); return true;
            }
            return false;
        }

        /// <summary>Is the point on the pavement of a junction of the outline plan (mouths included)?</summary>
        internal static bool OlPaved(Vector2 p)
        {
            if (olAll == null) return false;
            foreach (var x in olAll)
            {
                if (!olOf.TryGetValue(x.b.ownerNode, out var y) || y != x) continue; var q = p - x.b.origin; if (q.x < x.b.min.x || q.y < x.b.min.y || q.x > x.b.max.x || q.y > x.b.max.y) continue; if (JunctionOutline.InPoly(x.b.res.outline, q)) return true;
            }
            return false;
        }

        /// <summary>A mouth whose far end is the asphalt of a lot (Little Rock Road at -10926,6502: the rest of that side street is a strip of lot in the survey): the lot's edge dips to the land under the walk that is no
        /// longer there, up to 14 cm. Ten feet of asphalt from the mouth's end up on to the lot, as wide as the mouth.</summary>
        public static int OlJoined; const float OlJoinM = 3f;
        static void OlJoinLots(TileMeshes tm, Vector2 min, Vector2 max)
        {
            if (olAll == null) return; var o = tm.origin; int slot = (int)SlotOf(JunctionProfile, Surface.AsphaltOld); var piece = new List<Vector3>(3);
            float Top(Vector2 w, float y)
            {
                float best = float.NaN; float x = w.x - o.x, z = w.y - o.z;
                for (int s = 0; s < buckets.Length; s++)
                {
                    var bk = buckets[s]; if (bk == null || bk.t.Count == 0 || !RoadSlot(s, out _, out _)) continue;
                    for (int k = 0; k + 2 < bk.t.Count; k += 3)
                    {
                        Vector3 a = bk.v[bk.t[k]], b = bk.v[bk.t[k + 1]], c = bk.v[bk.t[k + 2]]; if ((a.x < x && b.x < x && c.x < x) || (a.x > x && b.x > x && c.x > x) || (a.z < z && b.z < z && c.z < z) || (a.z > z && b.z > z && c.z > z)) continue;
                        float d = (b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x); if (Mathf.Abs(d) < 1e-7f) continue; float w1 = ((x - a.x) * (c.z - a.z) - (z - a.z) * (c.x - a.x)) / d, w2 = ((b.x - a.x) * (z - a.z) - (b.z - a.z) * (x - a.x)) / d; if (w1 < -1e-4f || w2 < -1e-4f || w1 + w2 > 1.0001f) continue;
                        float h = a.y + (b.y - a.y) * w1 + (c.y - a.y) * w2; if (!float.IsNaN(y) && Mathf.Abs(h - y) > 0.8f) continue; if (float.IsNaN(best) || h > best) best = h;
                    }
                }
                return best;
            }
            foreach (var x in olAll)
            {
                if (!olOf.TryGetValue(x.b.ownerNode, out var y) || y != x) continue;
                foreach (var (a, b) in x.mouths)
                {
                    var d = b - a; float l = d.magnitude; if (l < 1.5f) continue; d /= l; var m = 0.5f * (a + b); if (m.x < min.x || m.y < min.y || m.x >= max.x || m.y >= max.y) continue; var n = new Vector2(d.y, -d.x);   // (the outline runs counterclockwise: outward)
                    int cols = Mathf.Max(2, Mathf.CeilToInt(l / 1.2f)), have = 0; var P = new Vector3[cols + 1, 4]; bool ok = true;
                    for (int i = 0; i <= cols && ok; i++)
                    {
                        var p = a + d * Mathf.Clamp(l * i / cols, 0.05f, l - 0.05f); float y0 = Top(p - n * 0.12f, float.NaN); if (float.IsNaN(y0)) { ok = false; break; } float y3 = Top(p + n * OlJoinM, y0); if (!float.IsNaN(y3)) have++;
                        for (int k = 0; k < 4; k++)
                        {
                            float u = k / 3f; var q = a + d * (l * i / cols) + n * (k == 0 ? -0.02f : OlJoinM * u); float h = float.IsNaN(y3) ? y0 : Mathf.Lerp(y0, y3, u * u * (3f - 2f * u)); if (k > 0) { float t = Top(p + n * (OlJoinM * u), y0); if (!float.IsNaN(t)) h = Mathf.Max(h, t + (k < 3 ? 0.008f : 0.002f)); }
                            P[i, k] = new Vector3(q.x - o.x, h, q.y - o.z);
                        }
                    }
                    if (!ok || have < (cols + 1) * 0.7f) continue; OlJoined++;
                    for (int i = 0; i < cols; i++) for (int k = 0; k < 3; k++)
                        {
                            piece.Clear(); piece.Add(P[i, k]); piece.Add(P[i, k + 1]); piece.Add(P[i + 1, k + 1]); OlFlat(slot, piece, o); piece.Clear(); piece.Add(P[i, k]); piece.Add(P[i + 1, k + 1]); piece.Add(P[i + 1, k]); OlFlat(slot, piece, o);
                        }
                }
            }
        }
        // (EmitFlat wants its piece anticlockwise in plan)
        static void OlFlat(int slot, List<Vector3> t, Vector3 o) { if (Vector3.Cross(t[1] - t[0], t[2] - t[0]).y > 0f) (t[1], t[2]) = (t[2], t[1]); EmitFlat(buckets[slot], t, o, false); }

        /// <summary>Is the point on a mouth of the junction's outline that no street of the map uses (no curb across it)?</summary>
        static bool OlMouth(int node, Vector2 p)
        {
            if (!Outline145On || !olOf.TryGetValue(node, out var x)) return false;
            foreach (var (a, b) in x.mouths) { var d = b - a; float l = d.magnitude; if (l < 1f) continue; d /= l; float t = Vector2.Dot(p - a, d); if (t > 0.3f && t < l - 0.3f && Mathf.Abs((p.x - a.x) * d.y - (p.y - a.y) * d.x) < 0.5f) return true; }
            return false;
        }
    }
}
