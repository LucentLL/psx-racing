using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    public static partial class CityMeshes
    {
        /// <summary>(LANES 12-25) A road's lines run on over a surveyed junction to its stop line. They ended where the old corner rule had the road's end; where the photograph has the stop line nearer to the crossing, up to 60 ft before it lay without a line (West Tyvola Road at n818). "0": as PC143.</summary>
        public static readonly bool LineToBarOn = System.Environment.GetEnvironmentVariable("PSX_CITY_LINETOBAR") != "0";
        public static int LbArms; public static float LbMetres;
        static float LbEnd(float old, float bar) { if (!LineToBarOn || bar <= 0f || bar >= old) return old; LbArms++; LbMetres += old - bar; return bar; }

        /// <summary>(tools) The crosswalks as PAINTED, not as planned: of every crosswalk's bars, how many lie on the road's own ribbon, how many are cut into the junction's own triangles, how many are laid on top of an unsurveyed junction.</summary>
        public static string WalkPaintList(CityMap map, Trims world)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture; var sb = new System.Text.StringBuilder("edge\tnode\tjunction\troad\tx\tz\tbars\tpainted\ton_road\tin_junction\ton_top\ttwin\tlength\n"); var t = SurfaceTrims(map, world); EnsureMarks(map, world);
            var cut = new Dictionary<int, List<Vector2>>(); var lies = CitySignals.WalkBarsOnTop(map, world); int thrown = 0, off = 0; string first = null;
            foreach (var js in JunctionSurfaces.All)
            {
                if (!js.Solved || !js.survey) continue; ReleaseStrips(); spWalksOnly = true; try { SpGlyphs(map, t, js, Vector3.zero); } catch (System.Exception x) { thrown++; first ??= x.ToString(); } finally { spWalksOnly = false; }
                var fv = js.res.fillVerts; var tr = js.res.tris;
                foreach (var st in throughStrips)
                {
                    if (st.c.Count < 2) continue; var c = 0.5f * (st.c[0] + st.c[st.c.Count - 1]); var q = c - js.origin; bool on = false;
                    for (int i = 0; i + 2 < tr.Count && !on; i += 3) { Vector2 A = fv[tr[i]], B = fv[tr[i + 1]], C = fv[tr[i + 2]]; float X(Vector2 u, Vector2 v) => (v.x - u.x) * (q.y - u.y) - (v.y - u.y) * (q.x - u.x); float d0 = X(A, B), d1 = X(B, C), d2 = X(C, A); on = (d0 >= -1e-3f && d1 >= -1e-3f && d2 >= -1e-3f) || (d0 <= 1e-3f && d1 <= 1e-3f && d2 <= 1e-3f); }
                    if (!on) { off++; continue; } if (!cut.TryGetValue(st.armA, out var l)) cut[st.armA] = l = new List<Vector2>(); l.Add(c);
                }
            }
            ReleaseStrips();
            foreach (var cw in CitySignals.Crosswalks(map, world))
            {
                var e = map.edges[cw.edge]; float sa = Mathf.Min(cw.sNear, cw.sFar) - 0.3f, sb0 = Mathf.Max(cw.sNear, cw.sFar) + 0.3f; bool top = cw.twin == -2 || CitySignals.CpOnFan(map, world, cw); int plan = 0, road = 0, inJ = 0; float mx = 0f, mz = 0f, lo = float.MaxValue, hi = float.MinValue;
                float ta = t.TrimAt(e, e.a), tb = e.length - t.TrimAt(e, e.b); bool gone = t.Internal(e.index); cut.TryGetValue(cw.edge, out var cs); var ms = MarksOf(e.index);
                if (ms != null) foreach (var mk in ms)
                {
                    if (mk.style != MkGlyph || mk.pieces == null || mk.what != "crosswalk" || mk.s1 < sa || mk.s0 > sb0) continue;
                    foreach (var pc in mk.pieces)
                    {
                        float s = 0f, lat = 0f; foreach (var v in pc) { s += v.y / pc.Length; lat += v.x / pc.Length; } plan++; lo = Mathf.Min(lo, lat); hi = Mathf.Max(hi, lat); var tg = e.TangentAt(Mathf.Clamp(s, 0f, e.length)); var p = e.PointAt(Mathf.Clamp(s, 0f, e.length)) + new Vector2(-tg.y, tg.x) * lat; mx += p.x; mz += p.y;
                        if (!gone && s > ta && s < tb) { road++; continue; } bool hit = false; if (cs != null) foreach (var c in cs) if ((c - p).sqrMagnitude < 1f) { hit = true; break; } if (hit) inJ++;
                    }
                }
                if (plan > 0) { mx /= plan; mz /= plan; } else { var p = e.PointAt(0.5f * (cw.sNear + cw.sFar)); mx = p.x; mz = p.y; LineModel.Extents(e, 0.5f * (cw.sNear + cw.sFar), out float eM, out float eP); lo = -eM; hi = eP; }
                sb.Append(string.Format(inv, "{0}\t{1}\t{2}\t{3}\t{4:0.0}\t{5:0.0}\t{6}\t{7}\t{8}\t{9}\t{10}\t{11}\t{12:0.0}\n", cw.edge, cw.node, cw.junction, e.name, mx, mz, plan, (lies.TryGetValue(((long)cw.edge << 1) | (e.a == cw.node ? 0L : 1L), out int ly) ? ly : 0) + road + inJ, road, inJ, top ? 1 : 0, cw.twin, hi - lo));
            }
            UnityEngine.Debug.Log($"[WalkPaint] junctions that threw {thrown}, bars outside the junction's triangles {off}, laid on top {lies.Count} {first}"); return sb.ToString();
        }

        /// <summary>(tools) Where the pavements of two roads touch or lie over each other: the height between them, one row a metre of a road's side.</summary>
        public static string RibbonSteps(CityMap map, Trims world)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture; var t = SurfaceTrims(map, world); EnsureMarks(map, world); var sb = new System.Text.StringBuilder("a\tb\troadA\troadB\tside\ts\tx\tz\tdy\tin\n"); const float G = 64f;
            var grid = new Dictionary<(int, int), List<int>>(); var O = new Outline[map.edges.Length];
            for (int i = 0; i < map.edges.Length; i++)
            {
                try { O[i] = OutlineOf(map, t, i); } catch (System.Exception) { } var o = O[i]; if (o == null || o.L == null) continue;
                for (int x = Mathf.FloorToInt((o.minX - 1f) / G); x <= Mathf.FloorToInt((o.maxX + 1f) / G); x++) for (int z = Mathf.FloorToInt((o.minZ - 1f) / G); z <= Mathf.FloorToInt((o.maxZ + 1f) / G); z++) { if (!grid.TryGetValue((x, z), out var l)) grid[(x, z)] = l = new List<int>(); l.Add(i); }
            }
            for (int i = 0; i < map.edges.Length; i++)
            {
                var o = O[i]; if (o == null || o.L == null) continue; var e = map.edges[i];
                for (int sd = 0; sd < 2; sd++)
                {
                    var P = sd == 0 ? o.L : o.R; var Q = sd == 0 ? o.R : o.L; float run = 0f, next = 0f;
                    for (int k = 1; k < P.Length; k++)
                    {
                        float len = new Vector2(P[k].x - P[k - 1].x, P[k].z - P[k - 1].z).magnitude; if (len < 1e-4f) continue;
                        while (next <= run + len)
                        {
                            float u = (next - run) / len; next += 1f; var p = Vector3.Lerp(P[k - 1], P[k], u); var q = Vector3.Lerp(Q[k - 1], Q[k], u); var w = new Vector2(p.x - q.x, p.z - q.z); if (w.sqrMagnitude < 0.25f) continue; w.Normalize();
                            if (!grid.TryGetValue((Mathf.FloorToInt(p.x / G), Mathf.FloorToInt(p.z / G)), out var L)) continue;
                            foreach (int j in L)
                            {
                                if (j == i || O[j] == null) continue; float h = OutlineHeightAt(O[j], new Vector2(p.x, p.z)); int inside = 1; if (float.IsNaN(h)) { h = OutlineHeightAt(O[j], new Vector2(p.x, p.z) + w * 0.3f); inside = 0; } if (float.IsNaN(h) || Mathf.Abs(p.y - h) > 0.8f || Mathf.Abs(p.y - h) < 0.02f) continue;
                                sb.Append(string.Format(inv, "{0}\t{1}\t{2}\t{3}\t{4}\t{5:0.0}\t{6:0.0}\t{7:0.0}\t{8:0.000}\t{9}\n", i, j, e.name, map.edges[j].name, sd == 0 ? "L" : "R", next - 1f, p.x, p.z, p.y - h, inside));
                            }
                        }
                        run += len;
                    }
                }
            }
            return sb.ToString();
        }

        /// <summary>(tools) Where every median island's nose stands and how far the asphalt before it reaches, at both ends of every road.</summary>
        public static string NoseTable(CityMap map, Trims world)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture; var t = SurfaceTrims(map, world); EnsureMarks(map, world); var sb = new System.Text.StringBuilder("edge\tnode\troad\tnose\tmouth\tx\tz\tslabnose\tpave\n"); var A = Vector2.zero;
            foreach (var e in map.edges)
            {
                if (e.a == e.b || !e.oneway || e.link) continue;
                foreach (int n in new[] { e.a, e.b })
                {
                    float back = MsNoseBack(map, t, e, n), m = t.TrimAt(e, n), d = m + back, nw = 0f; if (NwNose(map, t, e, n, out float q)) nw = q; float pv = CitySignals.CpNoseEnd(map, t, e, n, out float c) ? c : 0f;
                    var p = e.PointAt(Mathf.Clamp(e.a == n ? d : e.length - d, 0f, e.length)); sb.Append(string.Format(inv, "{0}\t{1}\t{2}\t{3:0.00}\t{4:0.00}\t{5:0.0}\t{6:0.0}\t{7:0.00}\t{8:0.00}\n", e.index, n, e.name, d, m, p.x, p.y, nw, pv));
                }
            }
            return sb.ToString();
        }

        /// <summary>(tools) For every approach with a stop line: how far before it the painted lines end. The worst of the lines between the road's edges, and the yellow one; -1: no line there.</summary>
        public static string LineEndList(CityMap map, Trims world)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture; var sb = new System.Text.StringBuilder("edge\tnode\tjunction\tsignal\troad\tx\tz\tbar_m\tmouth_m\tlines\tgap_worst\tgap_yellow\tpatch\tbar\twalk\n"); var t = SurfaceTrims(map, world); EnsureMarks(map, world);
            var of = new Dictionary<int, JunctionSurfaces.Built>(); foreach (var js in JunctionSurfaces.All) if (js.Solved) foreach (int m in js.nodes) of[m] = js; var at = new List<LineModel.LineAt>(16);
            foreach (var j in CitySignals.All(map, world)) foreach (var a in j.approaches)
            {
                if (!j.signal && a.ctl != 2) continue; var e = map.edges[a.edge]; int n = a.node; bool fromA = e.a == n; float bar = (fromA ? a.sStop : e.length - a.sStop) + 0.2f, mouth = t.TrimAt(e, n); float S(float d) => fromA ? d : e.length - d; if (e.length < 12f) continue;
                of.TryGetValue(n, out var js); int m0 = int.MaxValue; string kind = js == null ? "old" : js.survey ? "survey" : js.rule ? "rule" : "outline"; ReleaseStrips();
                try { if (js != null && js.survey) { SpThroughLines(map, t, js, Vector3.zero); SpCarryLines(map, t, js, Vector3.zero); SbBare(map, t, js, Vector3.zero); SpStopBars(map, t, js, Vector3.zero); m0 = throughStrips.Count; SpMarkLines(map, t, js, Vector3.zero); } else { m0 = 0; ThroughLines(map, t, js != null ? js.ownerNode : FanKey(t, n), Vector3.zero, false); } } catch (System.Exception) { kind += "!"; }
                // the painted points of the junction's strips in this road's own frame
                var pts = new List<Vector2>(); float reach = Mathf.Min(e.length * 0.9f, Mathf.Max(mouth, bar) + 12f); var P = new List<Vector2>(); var N = new List<Vector2>(); for (float d = 0f; d <= reach; d += 0.5f) { P.Add(e.PointAt(S(d))); N.Add(LineModel.LineNormal(e, S(d))); }
                for (int si = 0; si < throughStrips.Count; si++)
                {
                    var st = throughStrips[si]; if (st.half > 0.2f || (si < m0 && st.armA < 0 && st.armB < 0)) continue;
                    for (int q = 0; q + 1 < st.c.Count && q < st.paint.Count; q++)
                    {
                        if (!st.paint[q]) continue; int cuts = Mathf.Max(1, Mathf.CeilToInt((st.c[q + 1] - st.c[q]).magnitude / 0.5f));
                        for (int c = 0; c <= cuts; c++) { var p = Vector2.Lerp(st.c[q], st.c[q + 1], (float)c / cuts); int b = -1; float bd = 400f; for (int i = 0; i < P.Count; i++) { float dd = (P[i] - p).sqrMagnitude; if (dd < bd) { bd = dd; b = i; } } if (b >= 0) { float lat = Vector2.Dot(p - P[b], N[b]); if (Mathf.Abs(bd - lat * lat) < 1f) pts.Add(new Vector2(b * 0.5f, lat)); } }
                    }
                }
                var lay = LineModel.LayoutOf(e); var ms = MarksOf(e.index); int lines = 0, off = 0; float worst = -99f, yel = -99f; LineModel.LinesAt(e, S(Mathf.Min(e.length - 0.3f, bar + 0.6f)), at); var own = new List<int>(8); foreach (var ln in at) own.Add(ln.k);
                foreach (int k0 in own)
                {
                    // from the stop line outward: the metres on which this line should be painted and is not, up to its first paint
                    byte k = lay.kind[k0]; if (k == LineModel.KEdgeP || k == LineModel.KEdgeM) continue; bool On(float d) { if (ms != null) foreach (var m in ms) if (m.k == k0 && (m.style <= MkDW || m.style == MkYS) && S(d) >= m.s0 && S(d) <= m.s1) return m.style != MkOff; return true; }
                    float miss = 0f, bare = 0f; bool found = false;
                    for (float d = bar + 0.3f; d < Mathf.Min(e.length - 0.3f, mouth + 8f); d += 0.5f)
                    {
                        float lat = float.NaN; LineModel.LinesAt(e, S(d), at); foreach (var l in at) if (l.k == k0) lat = l.lat; if (float.IsNaN(lat) || !On(d)) { bare += 0.5f; if (bare > 8f) break; continue; }
                        if (d > mouth + 0.2f) { found = true; break; } foreach (var p in pts) if (Mathf.Abs(p.x - d) < 0.6f && Mathf.Abs(p.y - lat) < 0.4f) { found = true; break; } if (found) break; miss += 0.5f;
                    }
                    if (!found && bare > 8f && miss < 0.6f) { off++; continue; } lines++; worst = Mathf.Max(worst, miss); if (k == LineModel.KYellow || k == LineModel.KYellowDash) yel = Mathf.Max(yel, miss);
                }
                ReleaseStrips(); sb.Append(string.Format(inv, "{0}\t{1}\t{2}\t{3}\t{4}\t{5:0.0}\t{6:0.0}\t{7:0.0}\t{8:0.0}\t{9}\t{10:0.0}\t{11:0.0}\t{12}\t{13}\t{14}\n", a.edge, n, j.id, j.signal ? 1 : 0, e.name, a.at.x, a.at.y, bar, mouth, lines, worst, yel, lines == 0 && off > 0 ? kind + " bare" : kind, SpPaintsBar(map, n, a.edge, a.sStop) && !(js != null && js.survey && spBarOf.ContainsKey(a.edge)) ? "lost" : "yes", CitySignals.CpHasWalk(e, n) ? 1 : 0));
            }
            return sb.ToString();
        }
    }
}
