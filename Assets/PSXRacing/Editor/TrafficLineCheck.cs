using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE TRAFFIC'S LINE ON EVERY CITY RACE (HISROWS 12-21): one car per lane driven round every corner and past every
    /// sideways step of every route's race line, with the speed rule and the lane line of three versions:
    ///   off    the row off (the race line; the sharpest turn of the next 40 m)
    ///   first  the row's first version, as shipped to PC135 (the turn over 24 m; steps averaged over 24 m)
    ///   new    TrafficLine
    /// Per place and lane: the slowest it goes, the greatest sideways pull, how fast its nose swings, how far its nose is off the
    /// way it moves, and its nearest approach to a drawn kerb (or a kerb crossed). No play mode, no physics: it reads the map only, so
    /// it runs in the console city (tools\citysim.ps1 -Method PSXRacing.EditorTools.TrafficLineCheck.Run) and in the editor alike.
    /// Writes traffic_line.csv, traffic_line.txt and traffic_line_plan.txt (the plans' lines) to PSX_TLC_OUT.
    /// </summary>
    public static class TrafficLineCheck
    {
        static readonly CultureInfo CI = CultureInfo.InvariantCulture;
        static string F(float v, string f = "0.00") => v.ToString(f, CI);
        const float Cruise = 15.6f, Dt = 0.02f, H2 = 24f;   // a 35 mph street

        sealed class Old
        {
            public TrackPath path; public float width; public Vector3[] jogP, jogT;
            Vector3 P(int i, bool first) { i = path.Wrap(i); return first && jogP != null ? jogP[i] : path.GetPoint(i); }
            Vector3 T(int i, bool first) { i = path.Wrap(i); return first && jogT != null ? jogT[i] : path.GetTangent(i); }
            void Sample(float s, bool first, out Vector3 pos, out Vector3 tan)
            {
                float f = s / path.spacing; int i = Mathf.FloorToInt(f); float t = f - i;
                pos = Vector3.Lerp(P(i, first), P(i + 1, first), t); tan = Vector3.Slerp(T(i, first), T(i + 1, first), t).normalized;
            }
            public void Lane(float s, float lat, bool first, out Vector2 at, out Vector2 head)
            {
                Sample(s, first, out Vector3 p, out Vector3 tan);
                if (Mathf.Abs(lat) > 0.5f)
                {
                    Vector3 ta = T(Mathf.FloorToInt((s - 12f) / path.spacing), first), tb = T(Mathf.FloorToInt((s + 12f) / path.spacing), first);
                    ta.y = 0f; tb.y = 0f; float th = Vector3.Angle(ta, tb) * Mathf.Deg2Rad;
                    if (th >= 0.25f)
                    {
                        float w = Mathf.Clamp(th * (width * 0.5f + 3f) * 0.5f, path.spacing, 24f); Vector3 sum = Vector3.zero;
                        for (float o = -w; o <= w + 1e-3f; o += 2f) { Sample(s + o, first, out _, out Vector3 t); sum += t; }
                        sum.y = tan.y; if (sum.sqrMagnitude > 1e-6f) tan = sum.normalized;
                    }
                }
                var r = Vector3.Cross(Vector3.up, tan).normalized; var q = p + r * lat; at = new Vector2(q.x, q.z); head = new Vector2(tan.x, tan.z).normalized;
            }
            public float Speed(float s, int dir, bool first)
            {
                int i = Mathf.FloorToInt(s / path.spacing); float k = 0f;
                if (first)
                {
                    int h = Mathf.Max(1, Mathf.RoundToInt(H2 * 0.5f / path.spacing));
                    for (int j = 0; j <= 10; j++)
                    {
                        int w = i + j * dir; if (path.HasEnds && (w - h < 0 || w + h >= path.Count)) break;
                        Vector3 a = T(w - h, true), b = T(w + h, true); a.y = 0f; b.y = 0f;
                        k = Mathf.Max(k, Vector3.Angle(a, b) * Mathf.Deg2Rad / (2f * h * path.spacing));
                    }
                }
                else for (int j = 0; j <= 10; j++) { int w = i + j * dir; if (path.HasEnds && (w < 0 || w >= path.Count)) break; k = Mathf.Max(k, Mathf.Abs(path.curvatures[path.Wrap(w)])); }
                return k > 1e-4f ? Mathf.Sqrt(TrafficSystem.CornerAccel / k) : 99f;
            }
            public void Jogs()
            {
                int n = path.Count; const int h = 3, zone = 6; var centre = new bool[n];
                for (int i = 0; i < n; i++)
                {
                    if (path.HasEnds && (i - h < 0 || i + h >= n)) continue; float most = 0f;
                    for (int j = -h; j < h; j++) { Vector3 a = path.GetTangent(path.Wrap(i + j)), b = path.GetTangent(path.Wrap(i + j + 1)); a.y = 0f; b.y = 0f; most = Mathf.Max(most, Vector3.Angle(a, b)); }
                    Vector3 a0 = path.GetTangent(path.Wrap(i - h)), b0 = path.GetTangent(path.Wrap(i + h)); a0.y = 0f; b0.y = 0f;
                    if (most >= 12f && Vector3.Angle(a0, b0) < most * 0.5f) centre[i] = true;
                }
                var on = new bool[n]; bool any = false;
                for (int i = 0; i < n; i++) if (centre[i]) for (int j = -zone; j <= zone; j++) { on[path.Wrap(i + j)] = true; any = true; }
                if (!any) return;
                var P2 = new Vector3[n]; var T2 = new Vector3[n];
                for (int i = 0; i < n; i++)
                {
                    if (!on[i]) { P2[i] = path.GetPoint(i); continue; } Vector3 sum = Vector3.zero; int m = 0;
                    for (int j = -h; j <= h; j++) { int k = i + j; if (path.HasEnds && (k < 0 || k >= n)) continue; sum += path.GetPoint(path.Wrap(k)); m++; }
                    P2[i] = sum / m;
                }
                for (int i = 0; i < n; i++)
                {
                    if (!on[i]) { T2[i] = path.GetTangent(i); continue; }
                    int a = path.HasEnds ? Mathf.Max(0, i - 1) : path.Wrap(i - 1), b = path.HasEnds ? Mathf.Min(n - 1, i + 1) : path.Wrap(i + 1); Vector3 d = P2[b] - P2[a];
                    T2[i] = d.sqrMagnitude > 1e-6f ? d.normalized : path.GetTangent(i);
                }
                jogP = P2; jogT = T2;
            }
        }

        struct Pass { public float vMin, vAt, pull, swing, skid, kerb, jump; public bool cut; public List<Vector2> track; }

        static Pass DriveBy(int mode, Old o, TrafficLine tl, float s0, float s1, float lat, int dir, List<Vector2> kerbs)
        {
            var r = new Pass { vMin = 99f, kerb = 99f, track = new List<Vector2>() };
            float v = Cruise, s = dir > 0 ? s0 : s1; int lane = tl.LaneOf(lat, dir);
            var at = new List<Vector2>(); var hd = new List<Vector2>(); var sp = new List<float>();
            for (int step = 0; step < 6000; step++)
            {
                float want = Mathf.Min(Cruise, mode == 2 ? tl.Speed(lane, s) : o.Speed(s, dir, mode == 1));
                v = Mathf.MoveTowards(v, want, (want > v ? 2.5f : 6f) * Dt);
                s += v * Dt * dir / (mode == 2 ? tl.Rate(s, lat) : 1f);
                if (dir > 0 ? s > s1 : s < s0) break;
                Vector2 q, h;
                if (mode == 2) { tl.Sample(s, out Vector3 p, out Vector3 t); var R = Vector3.Cross(Vector3.up, t).normalized; var c = p + R * lat; q = new Vector2(c.x, c.z); h = new Vector2(t.x, t.z).normalized; }
                else o.Lane(s, lat, mode == 1, out q, out h);
                at.Add(q); hd.Add(h * dir); sp.Add(v); r.vMin = Mathf.Min(r.vMin, v);
            }
            for (int i = 0; i < at.Count; i += 5) r.track.Add(at[i]);
            // over a fifth of a second, as an eye does (one step of a chord line is a spike no one sees)
            const int W = 10;
            for (int i = W; i + W < at.Count; i++)
            {
                Vector2 v0 = (at[i] - at[i - W]) / (W * Dt), v1 = (at[i + W] - at[i]) / (W * Dt);
                r.pull = Mathf.Max(r.pull, (v1 - v0).magnitude / (W * Dt));
                r.swing = Mathf.Max(r.swing, Vector2.Angle(hd[i - W], hd[i + W]) / (2f * W * Dt));
                Vector2 mv = at[i + 2] - at[i - 2]; if (mv.magnitude > 0.05f) r.skid = Mathf.Max(r.skid, Vector2.Angle(mv, hd[i]));
                r.jump = Mathf.Max(r.jump, Mathf.Abs((at[i + 1] - at[i - 1]).magnitude / (2f * Dt) - sp[i]));
            }
            for (int i = 0; i < at.Count; i++)
                for (int k = 0; k + 1 < kerbs.Count; k += 2)
                {
                    Vector2 a = kerbs[k], ab = kerbs[k + 1] - a; float L2 = ab.sqrMagnitude, t = L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(at[i] - a, ab) / L2) : 0f;
                    r.kerb = Mathf.Min(r.kerb, (at[i] - (a + ab * t)).magnitude);
                    if (i > 0 && Crosses(at[i - 1], at[i], a, kerbs[k + 1])) r.cut = true;
                }
            return r;
        }
        static float Cr(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
        static bool Crosses(Vector2 a, Vector2 b, Vector2 c, Vector2 d) => (Cr(b - a, c - a) > 0f) != (Cr(b - a, d - a) > 0f) && (Cr(d - c, a - c) > 0f) != (Cr(d - c, b - c) > 0f);

        public static void Run()
        {
            string dir = System.Environment.GetEnvironmentVariable("PSX_TLC_OUT"); if (string.IsNullOrEmpty(dir)) dir = Path.Combine(Path.GetTempPath(), "traffic_line");
            Directory.CreateDirectory(dir);
            string only = System.Environment.GetEnvironmentVariable("PSX_TLC_ROUTES") ?? "";
            var map = CityMap.Get(); if (map == null) { Debug.LogError("no city data"); return; }
            CityTracks.Register(map);
            var tr = CityWorld.TrimsFor(map);
            var csv = new StringBuilder("route,s,x,z,net,kind,L,off,lane,dir,mode,vmin,pull_g,swing_deg_s,skid_deg,kerb,cut,jump\n");
            var txt = new StringBuilder(); var plan = new StringBuilder();
            var all = new List<(bool corner, int mode, Pass r)>();
            float msAll = 0f; int routes = 0, planN = 0; var worst = new List<(float score, string text)>();
            foreach (var route in map.routes)
            {
                if (route.edges == null || route.edges.Length == 0 || (only.Length > 0 && ("," + only + ",").IndexOf("," + route.id + ",") < 0)) continue;
                var go = new GameObject("~tl"); var path = go.AddComponent<TrackPath>();
                CityMode.BuildPath(map, route, path);
                var fwd = new List<float>(); var back = new List<float>();
                TrafficSystem.LaneCentres(path.roadWidth, route.oneway, fwd, back);
                var pr = new float[path.Count]; var pl = new float[path.Count];
                TrafficSystem.Pavement(path, map, route, path.GetPoint, path.GetTangent, null, pr, pl);
                var tl = TrafficLine.Build(path, map, fwd, back, pr, pl, TrafficSystem.CornerAccel);
                if (tl == null) { Object.DestroyImmediate(go); continue; }
                routes++; msAll += tl.BuildMs;
                txt.Append(route.id).Append(": ").Append(F(path.TotalLength, "0")).Append(" m, ").Append(fwd.Count).Append('+').Append(back.Count).Append(" lanes; ").Append(tl.Describe()).Append('\n');
                var o = new Old { path = path, width = path.roadWidth }; o.Jogs();
                foreach (var q in tl.spots)
                {
                    float s0 = (q.a - 14) * path.spacing, s1 = ((q.b < q.a ? q.b + path.Count : q.b) + 14) * path.spacing;
                    if (path.HasEnds) { s0 = Mathf.Max(8f, s0); s1 = Mathf.Min(path.TotalLength - 12f, s1); if (s1 - s0 < 30f) continue; }
                    var kerbs = Kerbs(map, tr, path, q);
                    int before = path.Wrap(q.a - 3), after = path.Wrap(q.b + 3);
                    float worstNew = 0f; string note = "";
                    var tracks = new List<(int mode, float lat, List<Vector2> t)>();
                    for (int l = 0; l < tl.lanes.Length; l++)
                    {
                        float lat = tl.lanes[l];
                        if (lat + 0.95f > Mathf.Min(pr[before], pr[after]) || -lat + 0.95f > Mathf.Min(pl[before], pl[after])) continue;
                        for (int m = 0; m < 3; m++)
                        {
                            var r = DriveBy(m, o, tl, s0, s1, lat, tl.dirs[l], kerbs);
                            all.Add((q.corner, m, r)); tracks.Add((m, lat, r.track));
                            csv.Append(route.id).Append(',').Append(F(q.a * path.spacing, "0")).Append(',').Append(F(q.at.x, "0.0")).Append(',').Append(F(q.at.y, "0.0")).Append(',').Append(F(q.net, "0")).Append(',').Append(q.corner ? "corner" : "step").Append(',')
                               .Append(F(q.L, "0.0")).Append(',').Append(F(q.off)).Append(',').Append(F(lat)).Append(',').Append(tl.dirs[l]).Append(',').Append(m == 0 ? "off" : m == 1 ? "first" : "new").Append(',').Append(F(r.vMin)).Append(',').Append(F(r.pull / 9.81f)).Append(',')
                               .Append(F(r.swing, "0")).Append(',').Append(F(r.skid, "0")).Append(',').Append(F(r.kerb)).Append(',').Append(r.cut ? 1 : 0).Append(',').Append(F(r.jump)).Append('\n');
                            if (m == 2) { float sc = r.pull / 9.81f + (r.cut ? 1f : 0f) + r.swing / 90f; if (sc > worstNew) { worstNew = sc; note = $"lane {F(lat)} pull {F(r.pull / 9.81f)} g swing {F(r.swing, "0")} deg/s vmin {F(r.vMin)} kerb {F(r.kerb)}{(r.cut ? " CROSSES A KERB" : "")}"; } }
                        }
                    }
                    worst.Add((worstNew, $"{route.id} s {F(q.a * path.spacing, "0")} ({F(q.at.x, "0")},{F(q.at.y, "0")}) net {F(q.net, "0")} L {F(q.L, "0.0")} r {F(q.minR0, "0.0")} -> {F(q.minR, "0.0")} m, off {F(q.off)} m, miss {F(q.miss0)} -> {F(q.miss)}: {note}"));
                    // the plans: every line of this place, for a picture
                    if (planN < 400)
                    {
                        planN++;
                        plan.Append("PLACE ").Append(route.id).Append(' ').Append(F(q.a * path.spacing, "0")).Append(' ').Append(F(q.at.x, "0.0")).Append(' ').Append(F(q.at.y, "0.0")).Append(' ').Append(F(q.net, "0")).Append(' ').Append(q.corner ? "corner" : "step").Append(' ').Append(F(q.L, "0.0")).Append('\n');
                        for (int k = 0; k + 1 < kerbs.Count; k += 2) plan.Append("K ").Append(P(kerbs[k])).Append(' ').Append(P(kerbs[k + 1])).Append('\n');
                        foreach (var e in Around(map, q.at)) { plan.Append("E "); for (int side = -1; side <= 1; side += 2) { for (int i = 0; i < e.pts.Length; i++) { var tn = e.TangentAt(e.s[i]); var rt = new Vector2(tn.y, -tn.x); plan.Append(P(e.pts[i] + rt * side * e.PaveEdgeM(e.s[i], side))).Append(' '); } plan.Append("| "); } plan.Append('\n'); }
                        foreach (var t in tracks) { plan.Append("T ").Append(t.mode).Append(' '); foreach (var v in t.t) plan.Append(P(v)).Append(' '); plan.Append('\n'); }
                    }
                }
                Object.DestroyImmediate(go);
            }
            txt.Append('\n').Append(routes).Append(" routes, ").Append(F(msAll, "0")).Append(" ms in all to lay the lines\n");
            foreach (bool corner in new[] { true, false })
                for (int m = 0; m < 3; m++)
                {
                    var v = new List<float>(); var pull = new List<float>(); var sw = new List<float>(); var sk = new List<float>(); int cut = 0, close = 0, n = 0;
                    foreach (var a in all) { if (a.corner != corner || a.mode != m) continue; n++; v.Add(a.r.vMin); pull.Add(a.r.pull / 9.81f); sw.Add(a.r.swing); sk.Add(a.r.skid); if (a.r.cut) cut++; else if (a.r.kerb < 1.0f) close++; }
                    txt.Append(corner ? "corners " : "steps   ").Append(m == 0 ? "off  " : m == 1 ? "first" : "new  ").Append($" n {n}: slowest m/s median {Q(v, .5f)} (10 % {Q(v, .1f)}); sideways pull g median {Q(pull, .5f)} 90 % {Q(pull, .9f)} most {Q(pull, 1f)}; nose swings deg/s median {Q(sw, .5f)} 90 % {Q(sw, .9f)} most {Q(sw, 1f)}; nose off its way deg median {Q(sk, .5f)} 90 % {Q(sk, .9f)}; crosses a kerb {cut}, within 1.0 m of one {close}\n");
                }
            worst.Sort((a, b) => b.score.CompareTo(a.score));
            txt.Append("\nworst with the new line:\n"); for (int i = 0; i < Mathf.Min(40, worst.Count); i++) txt.Append("  ").Append(worst[i].text).Append('\n');
            File.WriteAllText(Path.Combine(dir, "traffic_line.csv"), csv.ToString()); File.WriteAllText(Path.Combine(dir, "traffic_line.txt"), txt.ToString()); File.WriteAllText(Path.Combine(dir, "traffic_line_plan.txt"), plan.ToString());
            Debug.Log("[TrafficLineCheck] " + txt); System.Console.WriteLine(txt.ToString());
        }
        static string P(Vector2 q) => F(q.x) + "," + F(q.y);
        static string Q(List<float> l, float q) { if (l.Count == 0) return "-"; l.Sort(); return F(l[Mathf.Clamp(Mathf.RoundToInt(q * (l.Count - 1)), 0, l.Count - 1)]); }

        static List<CityMap.Edge> Around(CityMap map, Vector2 at)
        {
            var set = new HashSet<int>(); var ed = new List<CityMap.Edge>(); var seen = new HashSet<int>();
            map.EdgeSegsNear(at - Vector2.one * 45f, at + Vector2.one * 45f, set); foreach (int p in set) if (seen.Add(p >> 12)) ed.Add(map.edges[p >> 12]); return ed;
        }
        static List<Vector2> Kerbs(CityMap map, CityMeshes.Trims tr, TrackPath path, TrafficLine.Spot q)
        {
            var res = new List<Vector2>(); var fan = new List<Vector2>(); var nodes = new HashSet<int>(); float y = path.GetPoint(q.a).y;
            foreach (var e in Around(map, q.at))
                for (int side = 0; side < 2; side++)
                {
                    int nd = side == 0 ? e.a : e.b; if (!nodes.Add(nd)) continue; if ((map.nodes[nd] - q.at).magnitude > 60f || Mathf.Abs(e.YAt(side == 0 ? 0f : e.length) - y) > 3.5f) continue;
                    CityMeshes.FanKerbs(map, tr, nd, fan); res.AddRange(fan);
                }
            return res;
        }
    }
}
