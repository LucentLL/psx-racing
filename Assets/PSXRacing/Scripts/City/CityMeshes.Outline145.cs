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
        const string OlFile = "charlotte_outlines.bytes"; const float OlMostM = 6f;
        sealed class OlRec { public JunctionSurfaces.Built b; public Vector2[] R, L; public List<Vector2> ring; public List<List<Vector2>> holes; public List<int> kind; public long[] open; public List<(Vector2 a, Vector2 b)> mouths = new List<(Vector2, Vector2)>(); }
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
                    if (new string(r.ReadChars(4)) != "JOUT" || r.ReadInt32() != 2) throw new System.Exception("not JOUT v2"); int ne = r.ReadInt32(), nn = r.ReadInt32(), count = r.ReadInt32();
                    if (ne != map.edges.Length || nn != map.nodes.Length) throw new System.Exception($"made for another map ({ne} edges, {nn} nodes; the map {map.edges.Length}, {map.nodes.Length})");
                    for (int j = 0; j < count; j++)
                    {
                        int own = r.ReadInt32(); var org = R2(r); var res = new JunctionOutline.Result { arms = new List<JunctionOutline.Arm>(), provider = "survey plan" };
                        var b = new JunctionSurfaces.Built { name = "outline n" + own, rule = true, survey = true, ownerNode = own, origin = org, res = res };
                        int m = r.ReadInt32(); for (int q = 0; q < m; q++) b.nodes.Add(r.ReadInt32()); m = r.ReadInt32(); for (int q = 0; q < m; q++) b.inside.Add(r.ReadInt32());
                        int na = r.ReadInt32(); res.rowR = new Vector2[na]; res.rowL = new Vector2[na]; res.sR = new float[na]; res.sL = new float[na]; res.yR = new float[na]; res.yL = new float[na]; res.grade = new float[na]; res.cut = new float[na]; var half = new bool[na]; float widest = 0f;
                        for (int i = 0; i < na; i++)
                        {
                            int id = r.ReadInt32(); bool fromA = r.ReadInt32() != 0; float row = r.ReadSingle(); res.arms.Add(new JunctionOutline.Arm { id = id, fromA = fromA, edgeLength = map.edges[id].length, name = map.edges[id].name ?? "", oneway = map.edges[id].oneway });
                            b.rowOf[id] = row; res.sR[i] = res.sL[i] = res.cut[i] = row; res.rowR[i] = R2(r); res.rowL[i] = R2(r); half[i] = r.ReadInt32() != 0; float w = (res.rowL[i] - res.rowR[i]).magnitude; if (w > widest) { widest = w; b.mainEdge = id; }
                        }
                        var o = new List<long>(); for (int i = 0; i < na; i++) if (half[i]) o.Add(((long)res.arms[i].id << 32) | (uint)res.arms[(i + 1) % na].id);
                        res.outline = RL(r); var rec = new OlRec { b = b, open = o.ToArray() }; int no = res.outline.Count;
                        for (int q = 0; q < no; q++) if (r.ReadInt32() != 0) rec.mouths.Add((res.outline[q] + org, res.outline[(q + 1) % no] + org));
                        int nh = r.ReadInt32(); for (int h = 0; h < nh; h++) { res.holeKind.Add(r.ReadInt32()); res.holeKerb.Add(0.15f); res.holes.Add(RL(r)); }
                        // what kind of place it is: a street that splits in its two halves, a T, a crossing; the main node is the one with the most streets
                        int most = -1; foreach (int n in b.nodes) { int d = map.nodeEdges[n].Count; if (d > most || (d == most && n < b.mainNode)) { most = d; b.mainNode = n; } }
                        bool split = na == 3 && b.nodes.Count == 1; if (split) { int ow = 0; string nm = null; bool one = true; foreach (var a in res.arms) { if (a.oneway) ow++; if (nm == null) nm = a.name; else one &= nm == a.name; } split = ow == 2 && one && nm.Length > 0; }
                        b.surveyKind = split ? 4 : na == 3 ? 0 : 2; b.slip = b.nodes.Count > 1; rec.R = res.rowR; rec.L = res.rowL; rec.ring = res.outline; rec.holes = res.holes; rec.kind = res.holeKind; l.Add(rec);
                    }
                }
                olAll = l; Debug.Log($"[Outline145] {l.Count} junction outlines from the survey loaded (CityPlan/{OlFile})");
            }
            catch (System.Exception ex) { olAll = null; Debug.LogWarning("[Outline145] " + OlFile + " unreadable (" + ex.Message + "): the stored junctions stay"); }
            return olAll;
        }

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
            cpPatchedOf = null;
            Debug.Log($"[Outline145] {OlTaken} junctions on their surveyed outline, {OlRefused} refused{(OlWhy.Count > 0 ? ": " + string.Join("; ", OlWhy) : "")}, {sw.Elapsed.TotalMilliseconds:0} ms");
            string f = System.Environment.GetEnvironmentVariable("PSX_OL_ROWS"); if (!string.IsNullOrEmpty(f)) System.IO.File.WriteAllText(f, "junction\tpiece\tend\ts\tleft_off_ft\tright_off_ft\twidth_ft\n" + string.Join("\n", OlRows) + "\n");
        }

        /// <summary>The rows on the road's own corners (what is left between road and survey is taken out over a few feet), the heights from the road, the sheet filled.</summary>
        static bool OlFit(CityMap map, OlRec x, out string why)
        {
            why = null; var b = x.b; var r = b.res; r.rowR = x.R; r.rowL = x.L; r.outline = x.ring; r.holes = x.holes; r.holeKind = x.kind; r.refused = null; int na = r.arms.Count; var nR = new Vector2[na]; var nL = new Vector2[na]; var ic = System.Globalization.CultureInfo.InvariantCulture;
            for (int i = 0; i < na; i++)
            {
                var a = r.arms[i]; var e = map.edges[a.id]; float row = b.rowOf[a.id], s = Mathf.Clamp(a.fromA ? row : e.length - row, 0f, e.length); var t = e.TangentAt(s); if (!a.fromA) t = -t; var left = new Vector2(-t.y, t.x); LineModel.Extents(e, s, out float eM, out float eP); var p = e.PointAt(s) - b.origin;
                nL[i] = p + left * (a.fromA ? eP : eM); nR[i] = p - left * (a.fromA ? eM : eP); float s2 = Mathf.Clamp(a.fromA ? s + 2f : s - 2f, 0f, e.length), run = Mathf.Abs(s2 - s); r.yR[i] = r.yL[i] = e.YAt(s); r.grade[i] = run > 0.5f ? (e.YAt(s2) - r.yR[i]) / run : 0f;
                var u = (r.rowL[i] - r.rowR[i]).normalized; float dl = Vector2.Dot(nL[i] - r.rowL[i], u), dr = Vector2.Dot(r.rowR[i] - nR[i], u); OlRows.Add(string.Format(ic, "{0}\t{1}\t{2}\t{3:0.00}\t{4:0.0}\t{5:0.0}\t{6:0.0}", b.ownerNode, a.id, a.fromA ? "a" : "b", s, dl / 0.3048f, dr / 0.3048f, (r.rowL[i] - r.rowR[i]).magnitude / 0.3048f));
                bool inL = System.Array.IndexOf(x.open, ((long)a.id << 32) | (uint)r.arms[(i + 1) % na].id) >= 0, inR = System.Array.IndexOf(x.open, ((long)r.arms[(i + na - 1) % na].id << 32) | (uint)a.id) >= 0;
                if ((!inL && Mathf.Abs(dl) > OlMostM) || (!inR && Mathf.Abs(dr) > OlMostM)) { why = $"the street e{a.id} lies {Mathf.Max(Mathf.Abs(dl), Mathf.Abs(dr)):0.0} m off the survey at its row"; return false; }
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
            r.rowR = nR; r.rowL = nL; string fit = JunctionOutline.FitRows(r); if (fit != null) { why = fit; return false; }
            var holes = new List<List<Vector2>>(r.holes); int nh = holes.Count; var hk = new List<int>(r.holeKind); bool ok, lean = JunctionOutline.Lean; float floor = JunctionOutline.LeanFloorM; JunctionOutline.Lean = true; JunctionOutline.LeanFloorM = 2.5f;
            try { ok = JunctionOutline.Refill(r, ring, holes); } finally { JunctionOutline.Lean = lean; JunctionOutline.LeanFloorM = floor; }
            if (!ok) { why = "the outline crosses itself or does not fill (" + (JunctionOutline.SelfCross(ring) ?? "fill") + ")"; return false; } if (r.holes.Count != nh) { why = "an island the fill does not hold"; return false; } for (int h = 0; h < nh; h++) r.holeKind[h] = hk[h];
            b.min = b.max = r.outline[0]; foreach (var q in r.outline) { b.min = Vector2.Min(b.min, q); b.max = Vector2.Max(b.max, q); } return true;
        }

        /// <summary>Is the point on a mouth of the junction's outline that no street of the map uses (no curb across it)?</summary>
        static bool OlMouth(int node, Vector2 p)
        {
            if (!Outline145On || !olOf.TryGetValue(node, out var x)) return false;
            foreach (var (a, b) in x.mouths) { var d = b - a; float l = d.magnitude; if (l < 1f) continue; d /= l; float t = Vector2.Dot(p - a, d); if (t > 0.3f && t < l - 0.3f && Mathf.Abs((p.x - a.x) * d.y - (p.y - a.y) * d.x) < 0.5f) return true; }
            return false;
        }
    }
}
