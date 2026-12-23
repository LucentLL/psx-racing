using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// WHICH SIDE OF THE ROAD EVERY CITY RACE STARTS AND RUNS ON (STARTSIDE 12-22; owner, slide 19). Batch:
    ///   Unity -batchmode -nographics -executeMethod PSXRacing.EditorTools.RaceSideCheck.Run
    /// Report: &lt;project&gt;/PSXRacing_race_side.txt (exit 1 on any FAIL). For every city race of the catalog, the
    /// reverse twins included: the metres its road runs against a one-way, the road under the start and the finish, and
    /// each of the eight grid places: on its own half of the road, on the pavement, facing along it. The poses are the
    /// game's (CityMode.BuildPath, the reversal's own index, RoadSide.GridPose). PSX_REV_ROAD=0 PSX_ROAD_SIDE=0: the
    /// table as it was before.
    /// </summary>
    public static class RaceSideCheck
    {
        public static void Run()
        {
            string report = Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_race_side.txt");
            var sb = new StringBuilder();
            int fails = 0;
            try { fails = Table(sb); }
            catch (System.Exception e) { sb.AppendLine("FAIL exception " + e); fails++; }
            sb.AppendLine(fails == 0 ? "ALL PASS" : fails + " FAIL(s)");
            File.WriteAllText(report, sb.ToString());
            Debug.Log("[RaceSideCheck] " + (fails == 0 ? "ALL PASS" : fails + " FAILS") + " -> " + report + "\n" + sb);
            if (Application.isBatchMode) EditorApplication.Exit(fails == 0 ? 0 : 1);
        }

        public static int Table(StringBuilder sb)
        {
            int fails = 0;
            var map = CityMap.Get();
            if (map == null) { sb.AppendLine("FAIL no city map"); return 1; }
            CityTracks.Register(map);
            CityWorld.TrimsFor(map);   // the lane model's tapers
            foreach (var t in TrackCatalog.All)
            {
                if (!t.IsCityRace || t.IsDeckRun) continue;
                var route = map.RouteById(t.cityRoute);
                if (route == null) { sb.AppendLine("FAIL " + t.id + ": no route " + t.cityRoute); fails++; continue; }
                bool turned = t.TurnedRound;
                float against = 0f, len = 0f;
                for (int i = 0; i < route.edges.Length; i++)
                {
                    var e = map.edges[route.edges[i]];
                    len += e.length;
                    if (e.oneway && (route.dirs[i] >= 0) == turned) against += e.length;
                }
                string start = Road(map, route, turned, true), finish = route.loop ? "the start" : Road(map, route, turned, false);
                var go = new GameObject("~raceSide");
                var tp = go.AddComponent<TrackPath>();
                CityMode.BuildPath(map, route, tp);
                int datum = route.loop ? 0 : TrackCatalog.RouteIndex(route.startM);
                if (turned) { tp.ReverseInPlace(); datum = RaceHandoffApplier.ReversedStartIndex(tp); }
                int own = 0, lane = 0, wrong = 0, off = 0;
                var plan = RoadSide.PlanGrid(map, route, turned, RaceField.MaxCars);
                int onWalk = RoadSide.On ? plan.blocked : 0;
                var each = new StringBuilder();
                for (int slot = 0; slot < RaceField.MaxCars; slot++)
                {
                    bool staged = RoadSide.On && RoadSide.GridPose(map, route, turned, slot, plan, out var pos, out var rot);
                    if (!staged) Laid(tp, datum, slot, out pos, out rot);
                    else RoadSide.GridPose(map, route, turned, slot, plan, out pos, out rot);
                    Judge(map, route, turned, pos, rot, out string where, out bool onRoad, out int side);
                    if (side < 0) wrong++; else if (side == 0) lane++; else own++;
                    if (!onRoad) off++;
                    each.Append((slot > 0 ? ", " : "") + where + (onRoad ? "" : " OFF THE PAVEMENT"));
                }
                Object.DestroyImmediate(go);
                bool ok = against < 1f && wrong == 0 && off == 0 && onWalk == 0;
                if (!ok) fails++;
                sb.AppendLine($"{(ok ? "ok  " : "FAIL")} {t.id,-20} {len,5:0} m  against one-way {against,4:0} m | start {start} | finish {finish} | grid: {own} in their own lanes, {lane} in the centre turn lane, {wrong} ONCOMING, {off} off the pavement, {onWalk} on a junction or crosswalk (grid {plan.ahead:0} m further on, rows {plan.row:0.0} m)");
                sb.AppendLine("       places, front left first (m right of the double yellow, or of a one-way's middle): " + each);
            }
            return fails;
        }

        /// <summary>The grid as CityMode.SetupRace and StageReversedGrid lay it: two abreast about the path.</summary>
        static void Laid(TrackPath path, int datum, int slot, out Vector3 pos, out Quaternion rot)
        {
            float f = datum - (9f + RaceField.Row(slot) * 6.5f) / path.spacing;
            if (path.HasEnds) f = Mathf.Clamp(f, 0f, path.Count - 1.001f);
            int i0 = Mathf.FloorToInt(f);
            var c = Vector3.Lerp(path.GetPoint(path.Wrap(i0)), path.GetPoint(path.Wrap(i0 + 1)), f - i0);
            var fwd = path.GetTangent(path.Wrap(i0)); fwd.y = 0f; fwd.Normalize();
            pos = c + Vector3.Cross(Vector3.up, fwd) * (RaceField.Side(slot) * Mathf.Min(2.6f, path.roadWidth * 0.25f));
            rot = Quaternion.LookRotation(fwd, Vector3.up);
        }

        static string Road(CityMap map, CityMap.Route route, bool turned, bool start)
        {
            float m = start != turned || route.loop ? route.startM : route.finishM;
            if (!RoadSide.RoadAt(map, route, m, out var e, out _, out bool along)) return "nowhere";
            if (turned) along = !along;
            return e.name + (e.oneway ? along ? " (one-way, with it)" : " (ONE-WAY, AGAINST IT)" : " (two-way)") + " " + e.lanes + " lanes " + e.width.ToString("0.0") + " m";
        }

        /// <summary>side: +1 its own half (or a one-way driven its way), 0 the centre turn lane, -1 the oncoming half (or
        /// against a one-way).</summary>
        internal static void Judge(CityMap map, CityMap.Route route, bool turned, Vector3 pos, Quaternion rot, out string where, out bool onRoad, out int side)
        {
            var p = new Vector2(pos.x, pos.z);
            // the route's own road under the place
            CityMap.Edge e = null; float s = 0f, best = float.MaxValue;
            foreach (int ei in route.edges)
            {
                var c = map.edges[ei];
                for (int i = 0; i + 1 < c.pts.Length; i++)
                {
                    Vector2 a = c.pts[i], d = c.pts[i + 1] - a;
                    float t = d.sqrMagnitude > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, d) / d.sqrMagnitude) : 0f;
                    float q = (p - (a + d * t)).magnitude;
                    if (q < best) { best = q; e = c; s = c.s[i] + d.magnitude * t; }
                }
            }
            var f3 = rot * Vector3.forward; var f = new Vector2(f3.x, f3.z).normalized;
            var tan = e.TangentAt(s);
            bool along = Vector2.Dot(f, tan) >= 0f;
            var tr = along ? tan : -tan;
            float right = Vector2.Dot(p - e.PointAt(s), new Vector2(tr.y, -tr.x));
            onRoad = right + 0.95f <= e.PaveEdgeM(s, along ? 1 : -1) + 0.02f && right - 0.95f >= -e.PaveEdgeM(s, along ? -1 : 1) - 0.02f
                     && Mathf.Abs(Vector2.Dot(f, tan)) > 0.99f;
            if (e.oneway)
            {
                side = along ? 1 : -1;
                float mid = LineModel.LaneCentre(e, s) * (along ? -1f : 1f);
                where = (right - mid).ToString("+0.0;-0.0") + (along ? "" : " AGAINST");
                return;
            }
            float div = (LineModel.DividerLat(e) + LineModel.ShiftAt(e, s)) * (along ? -1f : 1f);
            float off = right - div;
            bool turn = e.hasLset ? e.lsCentre == 2 : e.turnLane;
            side = turn && Mathf.Abs(off) < 0.9f ? 0 : off >= (turn ? RoadProfiles.LaneM * 0.5f : 0f) + 0.9f ? 1 : -1;
            where = off.ToString("+0.0;-0.0") + (side < 0 ? " ONCOMING" : side == 0 ? " turn lane" : "");
        }
    }
}
