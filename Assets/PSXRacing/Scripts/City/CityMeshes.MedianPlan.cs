using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  THE MEDIAN PLAN (MEDIANS-1222). The builder knew a median only as the strip its own two carriageways leave between them; the street's
    //  real island is often much narrower and stands at one side of it, with a turning lane beside it, or it is planted where the builder's
    //  rule laid concrete. Resources/charlotte_medianplan.bytes ("PMPL" v1; tools/city/median_plan.py and median_islands.py; gitignored and
    //  staged like the lane plan) says per carriageway, every few metres along it: planted, concrete or paved through, and the island's two
    //  edges from the edge's own map line towards the twin. A stretch the plan does not know keeps the builder's own rule.
    //  Read only with PSX_CITY_MEDIANSOLID=1; PSX_CITY_MEDIANPLAN=0 leaves it out.
    // ======================================================================
    public static partial class CityMeshes
    {
        public static bool MedianPlanOn = System.Environment.GetEnvironmentVariable("PSX_CITY_MEDIANPLAN") != "0";
        const byte MpUnknown = 0, MpPlanted = 1, MpConcrete = 2, MpPaved = 3, MpGrass = 4, MpBed = 5, MpLawn = 6, MpPaint = 7;   // (7: no island at all, a yellow line on the pavement; planted: grass or a bed of mulch where a photo shows which; 6: island not known, but the road has no mulch)
        /// <summary>The narrowest island the plan may ask for (a kerbed concrete strip), and how far a reading holds past the last one.</summary>
        const float MpMinM = 0.6f, MpHoldM = 3f;
        struct MpKnot { public float s, a, b; public byte kind; }
        static MpKnot[] mpK; static int[] mpAt; static bool mpTried; static CityMap mpMap;
        static bool MedianPlanLoaded(CityMap map)
        {
            if (!MedianPlanOn || !MedianSolidOn) return false; if (mpTried && ReferenceEquals(mpMap, map)) return mpK != null; mpTried = true; mpMap = map; mpK = null;
            var ta = Resources.Load<TextAsset>("charlotte_medianplan"); if (ta == null) { Debug.LogWarning("[Medians] Resources/charlotte_medianplan.bytes missing (tools/county-pavement.ps1 -MedianPlan): the builder's own rule everywhere"); return false; }
            try
            {
                using (var r = new System.IO.BinaryReader(new System.IO.MemoryStream(ta.bytes)))
                {
                    if (new string(r.ReadChars(4)) != "PMPL" || r.ReadInt32() != 1) throw new System.Exception("not PMPL v1"); int ne = r.ReadInt32(), used = r.ReadInt32(); if (ne != map.edges.Length) throw new System.Exception($"{ne} edges, the map has {map.edges.Length}");
                    var at = new int[ne + 1]; var l = new List<MpKnot>(1 << 17); int next = 0;
                    for (int u = 0; u < used; u++)
                    {
                        int e = r.ReadInt32(), n = r.ReadUInt16(); while (next <= e) at[next++] = l.Count;
                        for (int k = 0; k < n; k++) l.Add(new MpKnot { s = r.ReadUInt16() * 0.1f, kind = r.ReadByte(), a = r.ReadInt16() * 0.01f, b = r.ReadInt16() * 0.01f });
                    }
                    while (next <= ne) at[next++] = l.Count; mpAt = at; mpK = l.ToArray();
                }
                Debug.Log($"[Medians] median plan loaded: {mpK.Length} knots");
            }
            catch (System.Exception ex) { Debug.LogWarning("[Medians] charlotte_medianplan.bytes not used: " + ex.Message); mpK = null; }
            return mpK != null;
        }
        /// <summary>The plan at an edge's arc: its kind, the island's edges from the edge's map line.</summary>
        static byte MedianPlanAt(int e, float s, out float a, out float b)
        {
            a = b = 0f; int lo = mpAt[e], hi = mpAt[e + 1]; if (lo >= hi) return MpUnknown; int i = lo; while (i + 1 < hi && mpK[i + 1].s <= s) i++;
            var p = mpK[i]; if (s < p.s) { if (p.s - s > MpHoldM) return MpUnknown; a = p.a; b = p.b; return p.kind; }
            if (i + 1 >= hi) { if (s - p.s > MpHoldM) return MpUnknown; a = p.a; b = p.b; return p.kind; }
            var q = mpK[i + 1]; if (p.kind == q.kind) { float t = (s - p.s) / Mathf.Max(0.01f, q.s - p.s); a = Mathf.Lerp(p.a, q.a, t); b = Mathf.Lerp(p.b, q.b, t); return p.kind; }
            if (q.s - s < s - p.s) p = q; a = p.a; b = p.b; return p.kind;
        }
        /// <summary>A bridge's approach carries its parapet on for 20 m on both sides of each road. Where the photo shows a painted line or plain paving between the two
        /// directions (the plan's kinds 7 and 3), nothing stands there: not on the road's own left side, and not on a turn lane's that runs between it and the twin
        /// (North Davidson Street at East Trade: a V of two walls in the asphalt).</summary>
        static bool RailInPaintedMedian(CityMap map, CityMap.Edge e, in Section A, in Section B, int side, Vector3 origin)
        {
            if (side <= 0 || !MedianPlanLoaded(map)) return false; float s = 0.5f * (A.s + B.s); bool Flat(int ei, float at) { byte k = MedianPlanAt(ei, at, out _, out _); return k == MpPaint || k == MpPaved; }
            if (Flat(e.index, s)) return true; if (mpAt[e.index] < mpAt[e.index + 1]) return false;
            var ea = A.Edge(side); var eb = B.Edge(side); var P = new Vector2(0.5f * (ea.x + eb.x) + origin.x, 0.5f * (ea.z + eb.z) + origin.z); Vector2 T = e.TangentAt(s), N = new Vector2(-T.y, T.x), Q = P + N * 9f; msSegs2.Clear(); map.EdgeSegsInRect(Vector2.Min(P, Q) - Vector2.one, Vector2.Max(P, Q) + Vector2.one, msSegs2);
            foreach (int pk in msSegs2)
            {
                var o = map.edges[pk >> 12]; if (o.index == e.index || !o.oneway) continue; int k = pk & 0xFFF; if (k + 1 >= o.pts.Length) continue; Vector2 a = o.pts[k], d = o.pts[k + 1] - a; float den = N.x * d.y - N.y * d.x; if (Mathf.Abs(den) < 1e-6f || Vector2.Dot(d.normalized, T) > -0.6f) continue;
                var ap = a - P; float r = (ap.x * d.y - ap.y * d.x) / den, u = (ap.x * N.y - ap.y * N.x) / den; if (r < 0.3f || r > 9f || u < -1e-3f || u > 1.001f) continue; if (Flat(o.index, o.s[k] + (o.s[k + 1] - o.s[k]) * Mathf.Clamp01(u))) return true;
            }
            return false;
        }
        /// <summary>A strip's plan, station by station: its kind and the island's edges inside the strip the pavements leave (ra..rb). part: the strip is
        /// one of several beside a lane that runs along in the median.</summary>
        static void MsPlan(CityMap map, MsRun R, bool part)
        {
            if (R.sub || !MedianPlanLoaded(map)) return; int n = R.n; R.pk = new byte[n]; R.pd = new byte[n]; R.pa = new float[n]; R.pb = new float[n];
            for (int i = 0; i < n; i++)
            {
                if (R.st[i] != MsIsland || (R.track != null && R.track[i] != 0)) continue; if (R.seam != null && R.seam[i]) { R.pk[i] = MpConcrete; R.pa[i] = R.ra[i]; R.pb[i] = R.rb[i]; continue; } byte kind = MedianPlanAt(R.e[i], R.s[i], out float a, out float b); byte dress = 0; if (kind == MpGrass || kind == MpBed) { dress = kind; kind = MpPlanted; } if (kind == MpLawn) { R.pd[i] = MpLawn; continue; } if (kind == MpPaint && DjPaintSlip(map, R, i, out a, out b)) { R.pk[i] = MpConcrete; R.pa[i] = a; R.pb[i] = b; continue; } if (kind == MpPaint) { if (R.rb[i] - R.ra[i] < MsWideM) R.st[i] = MsOpen; continue; }   // (ROADSALL, 12-23: no painted median is eight metres wide; a green that wide stays land)
                if (kind == MpUnknown || (part && kind != MpConcrete)) continue;
                float ra = R.ra[i], rb = R.rb[i];
                if (kind == MpPlanted) { float w = Mathf.Min(b - a, rb - ra); if (w < MpMinM) continue; a = Mathf.Clamp(a, ra, rb - w); b = a + w; }   // (it keeps its width: where the lanes stand off their place it slides with the strip, it is not cut)
                else if (kind == MpPaved) { a = ra; b = rb; }
                else
                {
                    float w = Mathf.Min(b - a, rb - ra); if (w < MpMinM) continue;
                    // (beside a lane in the median: the island lies in the one part it touches, the other parts are pavement)
                    if (part && Mathf.Min(b, rb) - Mathf.Max(a, ra) < 0.3f) { R.st[i] = MsOpen; continue; }
                    a = Mathf.Clamp(a, ra, rb - w); b = a + w;
                }
                R.pk[i] = kind; R.pd[i] = dress; R.pa[i] = a; R.pb[i] = b;
            }
            // the strip's own edges step where a carriageway is a little off its place: an island kept inside them is eased over four metres either way
            var ua = (float[])R.pa.Clone(); var ub = (float[])R.pb.Clone();
            for (int i = 0; i < n; i++)
            {
                byte pk = R.pk[i]; if (pk != MpConcrete && pk != MpPlanted) continue; int r = 0; while (r < 4 && i - r - 1 >= 0 && i + r + 1 < n && R.pk[i - r - 1] == pk && R.pk[i + r + 1] == pk) r++;
                float sa = 0f, sb = 0f; for (int j = i - r; j <= i + r; j++) { sa += ua[j]; sb += ub[j]; } R.pa[i] = Mathf.Max(R.ra[i], sa / (2 * r + 1)); R.pb[i] = Mathf.Min(R.rb[i], sb / (2 * r + 1));
            }
            DjWiden(R);
            // (where the halves part and the strip goes on as wide land, the island opens out to it: a 2 m island stood in front of a 14 m block of grass with a square end)
            if (MouthPlanOn) for (int i = 0; i < n; i++)
            {
                if (R.st[i] != MsNone || R.tw[i] < 0) continue;
                for (int dir = -1; dir <= 1; dir += 2)
                {
                    int f = i + dir; if (f < 0 || f >= n || R.st[f] != MsIsland || (R.pk[f] != MpConcrete && R.pk[f] != MpPlanted)) continue; float slope = Mathf.Max(0.2f, Mathf.Max(R.pa[f] - R.ra[f], R.rb[f] - R.pb[f]) / 20f);
                    for (int j = f; j >= 0 && j < n && R.st[j] == MsIsland && (R.pk[j] == MpConcrete || R.pk[j] == MpPlanted); j += dir) { float d = Mathf.Abs(R.S[j] - R.S[f]), a = Mathf.Min(R.pa[j], R.ra[j] + slope * d), b = Mathf.Max(R.pb[j], R.rb[j] - slope * d); if (a >= R.pa[j] - 1e-3f && b <= R.pb[j] + 1e-3f) break; if (b - a > R.pb[j] - R.pa[j] + 0.6f) { R.pk[j] = MpPlanted; R.pd[j] = MpGrass; } R.pa[j] = a; R.pb[j] = b; }
                }
            }
        }
        /// <summary>The island's top where the plan knows it: concrete, or one planting from end to end of each planted stretch (bark mulch when it is
        /// narrow and the road is no trunk, mown grass otherwise), and a concrete nose where a planted island ends at an opening.</summary>
        static void MsPlanTop(CityMap map, MsRun R, int a, int b, bool openA, bool openB)
        {
            for (int j = a; j <= b;)
            {
                int q = j; while (q <= b && R.pk[q] == R.pk[j]) q++; byte kind = R.pk[j]; if (kind == MpUnknown) for (int m = j; m < q; m++) if (R.pd[m] == MpLawn && R.top[m] == MedianTopBed) R.top[m] = MedianTopGrass;
                if (kind == MpConcrete || kind == MpPaved) { for (int m = j; m < q; m++) R.top[m] = MedianTopConcrete; }
                else if (kind == MpPlanted)
                {
                    float w = 0f; bool grass = false; int bed = 0, lawn = 0; for (int m = j; m < q; m++) { w += (R.eB[m] - R.eA[m]) / (q - j); if (R.pd[m] == MpBed) bed++; else if (R.pd[m] == MpGrass) lawn++; var e = map.edges[R.e[m]]; grass |= R.k[m] <= 0f || (R.pd[m] == 0 && MedianFast(map, e)); }
                    byte t = (byte)(grass || lawn > bed || (bed == 0 && w >= MedianBedMaxW) ? MedianTopGrass : MedianTopBed);   // (one answer for the whole stretch)
                    for (int m = j; m < q; m++) R.top[m] = R.k[m] > 0f && ((openA && R.S[m] - R.S[a] < MpNoseM) || (openB && R.S[b] - R.S[m] < MpNoseM)) ? (byte)MedianTopConcrete : t;
                }
                j = q;
            }
        }
        const float MpNoseM = 2.5f;
        /// <summary>How far behind the mouth the island's nose stands: behind the crosswalk (its far line and 0.6 m), the farther one of the two
        /// carriageways'. A stop bar lies only across the lanes that arrive, never across the island, so it does not hold the nose back.</summary>
        static float MsNoseBack(CityMap map, Trims trims, CityMap.Edge e, int n)
        {
            if (!MedianPlanLoaded(map)) return DotIslandBack(map, trims, e, n); if (!DotNoseOn || e.a == e.b || map.nodeEdges[n].Count < 3) return 0f;
            if (NwNose(map, trims, e, n, out float nw)) return Mathf.Clamp(nw - SpMedianTrim(trims, e, e.a == n), 0f, 24f);
            float best = CrossPlanOn ? Mathf.Max(0f, CitySignals.CpFar(e, n) - SpMedianTrim(trims, e, e.a == n)) : CitySignals.DotCrosswalkReach(e, n); if (string.IsNullOrEmpty(e.name)) return best; var c = map.nodes[n]; dotNear.Clear(); map.EdgeSegsInRect(c - new Vector2(30f, 30f), c + new Vector2(30f, 30f), dotNear); var P = e.PointAt(e.a == n ? 0f : e.length); var T = e.TangentAt(e.a == n ? 0f : e.length); if (e.b == n) T = -T;
            foreach (int pk in dotNear)
            {
                var f = map.edges[pk >> 12]; if (f.index == e.index || f.name != e.name || !f.oneway) continue;
                foreach (int m in new[] { f.a, f.b })
                {
                    if (f.a == f.b || map.nodeEdges[m].Count < 3) continue; var F = f.TangentAt(f.a == m ? 0f : f.length); if (f.b == m) F = -F; var d = map.nodes[m] - P; if (Vector2.Dot(F, T) < 0.8f || Mathf.Abs(Vector2.Dot(d, T)) > 14f || d.magnitude > 34f) continue;
                    // (measured from this carriageway's own mouth: the twin's node lies a little farther along or back)
                    if (CrossPlanOn) { float fr = CitySignals.CpFar(f, m); if (fr > 0f) best = Mathf.Max(best, fr + Vector2.Dot(d, T) - SpMedianTrim(trims, e, e.a == n)); continue; }
                    float to = CitySignals.DotCrosswalkReach(f, m); if (to > 0f) best = Mathf.Max(best, to + Vector2.Dot(d, T) + SpMedianTrim(trims, f, f.a == m) - SpMedianTrim(trims, e, e.a == n));
                }
            }
            return Mathf.Min(best, CrossPlanOn ? 24f : DotNoseMaxM);
        }
    }
}
