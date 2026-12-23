using System.Collections.Generic;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing
{
    /// <summary>
    /// WHICH SIDE OF THE ROAD (STARTSIDE 12-22; owner, slide 19: "Races often start with cars on the wrong side of the
    /// road, then they drive over medians to correct"). The city's road line is the middle of ALL a road's lanes
    /// (LineModel.LanePoint): right for a one-way carriageway, but on a two-way street it is the double yellow line. The
    /// race grid stood two abreast about it (four of eight cars in the oncoming half), and a spawn, a respawn and the
    /// map's jump put the player on it. Here a two-way street's own half is read off the same lane layout its paint is
    /// (LineModel.DividerLat, the lanes each way, the centre turn lane):
    /// - <see cref="StageGrid"/>: the race grid, in the two lanes of its own direction (one lane and a centre turn lane:
    ///   those two; one lane alone: single file). A one-way carriageway's grid stays as laid.
    /// - <see cref="LanePoint"/> / <see cref="KeepRight"/>: a car put down on a street, in its right-hand lane.
    /// The other half of the fault, a reverse twin on the wrong carriageway of a divided road, is the road it is laid on:
    /// CheckpointFile.RevRoad. PSX_ROAD_SIDE=0: the middle of the road, as before.
    /// </summary>
    public static class RoadSide
    {
        public static bool On => System.Environment.GetEnvironmentVariable("PSX_ROAD_SIDE") != "0";

        const float GridFrontM = 9f, GridRowM = 6.5f, GridLiftM = 0.35f;   // the grid's own (CityMode, RaceHandoffApplier)
        const float CarHalfM = 0.95f;

        static readonly List<float> lanes = new List<float>(8);

        /// <summary>The lane centres of one direction of a two-way road at <paramref name="s"/>, inner lane first, metres
        /// right of the road's OSM line as that direction drives it; <paramref name="turn"/> the centre turn lane's (NaN:
        /// none). Lanes whose car would not stand on the pavement (a taper) are left out.</summary>
        public static void OwnLanes(CityMap.Edge e, float s, bool along, List<float> into, out float turn)
        {
            into.Clear(); turn = float.NaN;
            int nF, nB, centre;
            if (e.hasLset) { nF = e.lsNF; nB = e.lsNB; centre = e.lsCentre; }
            else RoadProfiles.DefaultSplit(RoadProfiles.All[e.profile], out nF, out nB, out centre);
            // DividerLat and the shift are + left of a->b
            float div = LineModel.DividerLat(e) + LineModel.ShiftAt(e, s);
            if (along) div = -div;
            float edge = e.PaveEdgeM(s, along ? 1 : -1);
            if (centre == 2) turn = div;
            float at = div + (centre == 2 ? RoadProfiles.LaneM * 0.5f : 0f);
            for (int k = 0; k < (along ? nF : nB); k++)
            {
                float c = at + (k + 0.5f) * RoadProfiles.LaneM;
                if (c + CarHalfM > edge) break;
                into.Add(c);
            }
        }

        static Vector2 At(CityMap.Edge e, float s, bool along, float right)
        {
            var t = e.TangentAt(s); if (!along) t = -t;
            return e.PointAt(s) + new Vector2(t.y, -t.x) * right;
        }

        /// <summary>Where a car driving this way is put down: the lanes' centre of a one-way (as before), the right-hand
        /// lane of its own direction on a two-way road.</summary>
        public static Vector2 LanePoint(CityMap.Edge e, float s, bool along)
        {
            if (!On || e.oneway) return LineModel.LanePoint(e, s);
            OwnLanes(e, s, along, lanes, out _);
            return lanes.Count == 0 ? LineModel.LanePoint(e, s) : At(e, s, along, lanes[lanes.Count - 1]);
        }

        /// <summary>A car just put down on the middle of a two-way street: across into its own right-hand lane, where
        /// there is room for it. Anywhere else it is left alone.</summary>
        public static bool KeepRight(CityMap map, CarController car)
        {
            if (!On || map == null || car == null) return false;
            var p = car.transform.position;
            var plan = new Vector2(p.x, p.z);
            if (!map.NearestRoadPoint(plan, 12f, true, out int ei, out float s, out _) &&
                !map.NearestRoadPoint(plan, 12f, false, out ei, out s, out _)) return false;
            var e = map.edges[ei];
            if (e.oneway || Mathf.Abs(e.YAt(s) - p.y) > 3f) return false;
            // just put on a street's middle; beside a junction the nearest street can be the next one, its middle 1.8 m to the side
            if (Vector2.Distance(plan, LineModel.LanePoint(e, s)) > 2.5f) return false;
            var tan = e.TangentAt(s);
            var f = car.transform.forward;
            if (Mathf.Abs(f.x * tan.x + f.z * tan.y) < 0.7f) return false;   // the street that crosses its own
            bool along = f.x * tan.x + f.z * tan.y >= 0f;
            var q = LanePoint(e, s, along);
            return DriveSession.TryPlace(car, new Vector3(q.x, e.YAt(s), q.y), car.transform.rotation);
        }

        /// <summary>Centre of the car behind the end of the road's own pavement (the junction's patch): crosswalk, stop
        /// line and a car's length. And ahead of the junction it has just left.</summary>
        const float BehindPatchM = 12f, PastPatchM = 8f;
        /// <summary>How far off the lanes' middle a car just seated on a street may be found.</summary>
        const float SeatedWithinM = 6f;

        /// <summary>FREE ROAM: CityMode seats the player on the MIDDLE of the nearest street, wherever that is: uptown it
        /// was the middle of the Trade and Tryon junction, ten metres past its crosswalk. Into the right-hand lane of the
        /// way it faces, and out of a junction: behind the stop line of the one ahead, or clear of the one behind.
        /// Returns what was done, for the log; the car is left alone where it does not stand on a street's middle.</summary>
        public static string SeatSpawn(CityWorld world, CarController car)
        {
            if (!On || world == null || world.Map == null || car == null) return "off, or no city";
            var map = world.Map;
            var p = car.transform.position;
            var plan = new Vector2(p.x, p.z);
            // the street CityMode seated it on: the same two questions, in its order
            if (!map.NearestRoadPoint(plan, 120f, true, out int ei, out float s, out _) &&
                !map.NearestRoadPoint(plan, 600f, false, out ei, out s, out _)) return "no street near";
            var e = map.edges[ei];
            float off = Vector2.Distance(plan, LineModel.LanePoint(e, s));
            // Free roam always seats it on a street's middle, so near enough is that street: at Trade and Tryon it was seated on one
            // edge and the nearest was the next one, whose middle lies 1.8 m to the side ("left where it is", seen in the exe)
            if (off > SeatedWithinM || Mathf.Abs(e.YAt(s) - p.y) > 3f) return "left where it is (" + off.ToString("0.0") + " m off the middle of " + e.name + ", " + (p.y - e.YAt(s)).ToString("0.0") + " m above it)";
            var tan = e.TangentAt(s);
            var f = car.transform.forward;
            bool along = e.oneway || f.x * tan.x + f.z * tan.y >= 0f;
            // the ribbon's ends: the junctions' patches (the CONTROL trims: what the stop lines are laid on)
            var tr = world.NodeTrims; if (tr != null && tr.control != null) tr = tr.control;
            float a = tr != null && ei < tr.atA.Length ? tr.atA[ei] : 0f, b = tr != null && ei < tr.atB.Length ? tr.atB[ei] : 0f;
            float gone = along ? s : e.length - s;
            float from = (along ? a : b) + (Junction(map, along ? e.a : e.b) ? PastPatchM : 0f);
            float to = e.length - (along ? b : a) - (Junction(map, along ? e.b : e.a) ? BehindPatchM : 0f);
            float at = from <= to ? Mathf.Clamp(gone, from, to) : Mathf.Clamp((from + to) * 0.5f, 0f, e.length);
            s = along ? at : e.length - at;
            var q = LanePoint(e, s, along);
            if (e.oneway && e.lanes >= 2 && e.lanes % 2 == 0)
            {
                // the lanes' middle of an even number is a lane line
                var t1 = e.TangentAt(s); q += new Vector2(t1.y, -t1.x) * (0.5f * RoadProfiles.LaneM);
            }
            var t2 = e.TangentAt(s); if (!along) t2 = -t2;
            var pos = new Vector3(q.x, e.YAt(s) + GridLiftM, q.y);
            world.EnsureRing(pos, 1);
            car.TeleportTo(pos, Quaternion.LookRotation(new Vector3(t2.x, 0f, t2.y), Vector3.up));
            return "the player starts in the right-hand lane of " + e.name + ", moved " + Vector2.Distance(plan, q).ToString("0.0") + " m; it stood " + gone.ToString("0.0") + " m on from the junction behind, now " +
                   at.ToString("0.0") + " of " + e.length.ToString("0.0") + " m (plain road " + from.ToString("0.0") + " to " + to.ToString("0.0") + ")";
        }

        static bool Junction(CityMap map, int node) =>
            node >= 0 && node < map.nodeEdges.Length && map.nodeEdges[node] != null && map.nodeEdges[node].Count >= 3;

        // ------------------------------------------------------------------ the race grid
        /// <summary>The road under metre <paramref name="m"/> of a route: its edge, the arc on it and whether the route
        /// drives it a to b.</summary>
        public static bool RoadAt(CityMap map, CityMap.Route route, float m, out CityMap.Edge e, out float s, out bool along)
        {
            e = null; s = 0f; along = true;
            float total = 0f;
            foreach (int ei in route.edges) total += map.edges[ei].length;
            if (route.loop) m = Mathf.Repeat(m, total);
            if (m < 0f || m > total) return false;
            float at = 0f;
            for (int i = 0; i < route.edges.Length; i++)
            {
                e = map.edges[route.edges[i]];
                if (m <= at + e.length || i == route.edges.Length - 1)
                {
                    along = route.dirs[i] >= 0;
                    float t = Mathf.Clamp(m - at, 0f, e.length);
                    s = along ? t : e.length - t;
                    return true;
                }
                at += e.length;
            }
            return false;
        }

        /// <summary>A place on a one-way road: IN a lane, not on the line between two (the grid as laid stood 2.6 m either
        /// side of the lanes' middle: every car over a lane line). The two lanes about the middle; of an odd number, the
        /// middle one and the one right of it.</summary>
        static bool OneWayPose(CityMap.Edge e, float s, int slot, out Vector3 pos, out Quaternion rot)
        {
            pos = default; rot = default;
            if (e.lanes < 2) return false;
            var t = e.TangentAt(s); var right = new Vector2(t.y, -t.x);
            var mid = LineModel.LanePoint(e, s);
            bool left = RaceField.Side(slot) < 0f;
            float off = (e.lanes % 2 == 0 ? (left ? -0.5f : 0.5f) : (left ? 0f : 1f)) * RoadProfiles.LaneM;
            float at = Vector2.Dot(mid - e.PointAt(s), right) + off;
            if (at + CarHalfM > e.PaveEdgeM(s, 1) || -at + CarHalfM > e.PaveEdgeM(s, -1)) return false;
            var q = mid + right * off;
            pos = new Vector3(q.x, e.YAt(s) + GridLiftM, q.y);
            rot = Quaternion.LookRotation(new Vector3(t.x, 0f, t.y), Vector3.up);
            return true;
        }

        /// <summary>PlanGrid moves a grid off crosswalks and junctions. PSX_GRID_MOVE=0 (or 1): the grid where it was laid.</summary>
        const bool DefaultGridMove = true;
        static bool GridMove { get { string v = System.Environment.GetEnvironmentVariable("PSX_GRID_MOVE"); return string.IsNullOrEmpty(v) ? DefaultGridMove : v != "0"; } }

        /// <summary>Where the grid stands on its road: metres further on than laid, and the metres from row to row.</summary>
        public struct GridPlan { public float ahead, row; public int blocked; }

        /// <summary>
        /// NO CAR ON A CROSSWALK OR IN A JUNCTION. A single file is twice as long as two abreast: the last three cars of the
        /// Tryon Street Sprint stood on the crosswalk and in the junction behind it (seen in its picture, 12-22). The grid
        /// moves up, and closes up if it must, until every car stands on plain road. On a road with ends the line is only
        /// where the grid was measured from (the race is timed from the green), so it may stand past it; on a circuit the
        /// front row stays behind it. Where nothing clears them all, the plan with the fewest in the way.
        /// </summary>
        public static GridPlan PlanGrid(CityMap map, CityMap.Route route, bool turnedRound, int cars)
        {
            var best = new GridPlan { ahead = 0f, row = GridRowM, blocked = int.MaxValue };
            var tr = CityWorld.TrimsFor(map); if (tr != null && tr.control != null) tr = tr.control;
            float most = route.loop ? 5f : 24f;
            foreach (float row in new[] { GridRowM, 6f, 5.6f })
                for (float ahead = 0f; ahead <= most; ahead += 1f)
                {
                    var p = new GridPlan { ahead = ahead, row = row };
                    for (int slot = 0; slot < cars; slot++)
                    {
                        if (!GridPose(map, route, turnedRound, slot, p, out _, out _, out var e, out float s)) { p.blocked = int.MaxValue; break; }
                        if (InJunction(map, tr, e, s)) p.blocked++;
                    }
                    if (p.blocked < best.blocked) best = p;
                    if (best.blocked == 0 || !GridMove) return best;
                }
            return best;
        }

        /// <summary>For the harness: where a car stands on its street: the edge, metres on from the junction behind it (the way
        /// it faces), metres right of the centre of the nearest lane of its own direction, and right of the line that parts
        /// the two directions (two-way) or of the lanes' middle (one-way).</summary>
        public static string Stands(CityMap map, Vector3 p, Vector3 fwd)
        {
            var plan = new Vector2(p.x, p.z);
            CityMap.Edge e = null; float s = 0f, best = float.MaxValue;
            foreach (bool skip in new[] { true, false })
                if (map.NearestRoadPoint(plan, 60f, skip, out int ei, out float si, out _))
                {
                    // the street it is on rather than the one it crosses
                    var c = map.edges[ei]; var ct = c.TangentAt(si);
                    float score = Vector2.Distance(plan, c.PointAt(si)) + (Mathf.Abs(fwd.x * ct.x + fwd.z * ct.y) < 0.7f ? 20f : 0f);
                    if (score < best) { best = score; e = c; s = si; }
                }
            if (e == null) return "no street near";
            var t = e.TangentAt(s); bool along = fwd.x * t.x + fwd.z * t.y >= 0f;
            var right = along ? new Vector2(t.y, -t.x) : new Vector2(-t.y, t.x);
            float lat = Vector2.Dot(plan - e.PointAt(s), right);
            float mid = e.oneway ? Vector2.Dot(LineModel.LanePoint(e, s) - e.PointAt(s), right)
                                 : (along ? -1f : 1f) * (LineModel.DividerLat(e) + LineModel.ShiftAt(e, s));
            float lane = float.NaN;
            if (!e.oneway)
            {
                OwnLanes(e, s, along, lanes, out _);
                foreach (float c in lanes) if (float.IsNaN(lane) || Mathf.Abs(lat - c) < Mathf.Abs(lane)) lane = lat - c;
            }
            bool walk = OnJunction(map, e, s, out _, out _);
            return (along ? s : e.length - s).ToString("0.0") + " of " + e.length.ToString("0.0") + " m of " + e.name + " (edge " + e.index + "), " +
                   (float.IsNaN(lane) ? "" : lane.ToString("+0.0;-0.0") + " m from its lane's centre, ") + (lat - mid).ToString("+0.0;-0.0") +
                   (e.oneway ? " m from the lanes' middle" : " m right of the double yellow") + (walk ? ", ON A JUNCTION OR CROSSWALK" : "");
        }

        /// <summary>For the harness: is a car centred at <paramref name="s"/> on a junction or a crosswalk, and the plain road
        /// from its ends to the nearest patch behind and ahead (along the edge, a to b).</summary>
        public static bool OnJunction(CityMap map, CityMap.Edge e, float s, out float toA, out float toB)
        {
            var tr = CityWorld.TrimsFor(map); if (tr != null && tr.control != null) tr = tr.control;
            toA = s - CarHalfLenM - (tr != null ? tr.atA[e.index] : 0f); toB = e.length - s - CarHalfLenM - (tr != null ? tr.atB[e.index] : 0f);
            return InJunction(map, tr, e, s);
        }

        /// <summary>Does a car centred at <paramref name="s"/> reach onto a junction's patch or the crosswalk beside it?</summary>
        static bool InJunction(CityMap map, CityMeshes.Trims tr, CityMap.Edge e, float s)
        {
            int ei = e.index;
            if (tr == null || ei < 0 || ei >= tr.atA.Length) return false;
            const float Walk = CitySignals.CrossInsetM + CitySignals.CrossWideM + 0.3f + CarHalfLenM;
            return (Patch(map, tr, e.a) && s < tr.atA[ei] + Walk) || (Patch(map, tr, e.b) && e.length - s < tr.atB[ei] + Walk);
        }
        const float CarHalfLenM = 2.4f;

        static bool Patch(CityMap map, CityMeshes.Trims tr, int node) =>
            Junction(map, node) && (tr.patch == null || node >= tr.patch.Length || tr.patch[node]);

        /// <summary>One place of the grid: false where the lanes give no room for it (the grid stays as laid).</summary>
        public static bool GridPose(CityMap map, CityMap.Route route, bool turnedRound, int slot, GridPlan plan, out Vector3 pos, out Quaternion rot)
            => GridPose(map, route, turnedRound, slot, plan, out pos, out rot, out _, out _);

        static bool GridPose(CityMap map, CityMap.Route route, bool turnedRound, int slot, GridPlan plan, out Vector3 pos, out Quaternion rot,
                             out CityMap.Edge e, out float s)
        {
            pos = default; rot = default;
            float front = GridFrontM - plan.ahead;
            float back = front + RaceField.Row(slot) * plan.row;
            float Station(float b) => !turnedRound ? route.startM - b : (route.loop ? route.startM : route.finishM) + b;
            if (!RoadAt(map, route, Station(back), out e, out s, out bool along)) return false;
            if (turnedRound) along = !along;
            if (e.oneway) return along && OneWayPose(e, s, slot, out pos, out rot);
            OwnLanes(e, s, along, lanes, out float turn);
            float lat;
            bool left = RaceField.Side(slot) < 0f;
            if (lanes.Count >= 2) lat = lanes[left ? 0 : 1];
            else if (lanes.Count == 1 && !float.IsNaN(turn)) lat = left ? turn : lanes[0];
            else if (lanes.Count == 1)
            {
                // one lane and nothing beside it: single file
                if (!RoadAt(map, route, Station(front + slot * plan.row), out e, out s, out along)) return false;
                if (turnedRound) along = !along;
                if (e.oneway) return along && OneWayPose(e, s, slot, out pos, out rot);
                OwnLanes(e, s, along, lanes, out _);
                if (lanes.Count == 0) return false;
                lat = lanes[0];
            }
            else return false;
            var q = At(e, s, along, lat);
            var t = e.TangentAt(s); if (!along) t = -t;
            pos = new Vector3(q.x, e.YAt(s) + GridLiftM, q.y);
            rot = Quaternion.LookRotation(new Vector3(t.x, 0f, t.y), Vector3.up);
            return true;
        }

        /// <summary>
        /// A city race's field into its own half of a two-way street. After the grid is laid (CityMode.SetupRace, or
        /// StageReversedGrid for a road turned round), before a short field closes up on it. All of the grid or none: a
        /// field half moved would be two grids. Returns the cars moved.
        /// </summary>
        public static int StageGrid(TrackCatalog.TrackDef venue, List<CarController> ai, CarController player)
        {
            if (!On || venue == null || !venue.IsCityRace || venue.IsDeckRun) return 0;
            var mode = Object.FindAnyObjectByType<CityMode>(FindObjectsInactive.Include);
            var map = CityMap.Get();
            var route = mode != null && map != null ? map.RouteById(mode.routeId) : null;
            if (route == null || route.edges == null || route.edges.Length == 0) return 0;
            bool turned = venue.TurnedRound && RaceHandoff.FromLifeSim;
            var field = new List<CarController>(ai ?? new List<CarController>());
            if (player != null) field.Add(player);
            var poses = new List<(Vector3 p, Quaternion r)>(field.Count);
            var plan = PlanGrid(map, route, turned, field.Count);
            for (int slot = 0; slot < field.Count; slot++)
            {
                if (!GridPose(map, route, turned, slot, plan, out var p, out var r)) return 0;
                poses.Add((p, r));
            }
            for (int slot = 0; slot < field.Count; slot++)
            {
                if (field[slot] == null) continue;
                field[slot].TeleportTo(poses[slot].p, poses[slot].r);
                field[slot].GetComponent<AIDriver>()?.ReseedPath();
            }
            Debug.Log("[RoadSide] " + venue.id + ": the grid stands in its own lanes (" + field.Count + " places, " + plan.ahead.ToString("0") + " m further on, rows " +
                      plan.row.ToString("0.0") + " m, on a junction or crosswalk " + plan.blocked + ")");
            return field.Count;
        }
    }

    /// <summary>Free roam: the player's spawn (CityMode.Start seats it on the middle of the street) into its right-hand
    /// lane and out of the junction, once, after every other Start. Added by CityTracksRegistrar.</summary>
    [DefaultExecutionOrder(9000)]
    public class RoadSideSpawn : MonoBehaviour
    {
        // A frame later, not in Start: this component is added while the scene wakes, its order (9000) then says nothing about
        // whose Start comes first, and CityMode.Start came second: it took the car from its lane back to the street's middle
        // (the log of the PC137 test, 12-22 22:55: placed in the lane, CityTraffic attached by CityMode.Start, car on the yellow).
        System.Collections.IEnumerator Start()
        {
            yield return null;
            var mode = CityMode.Instance;
            if (mode == null) mode = Object.FindAnyObjectByType<CityMode>();
            Debug.Log("[RoadSide] free roam: " + (mode != null ? RoadSide.SeatSpawn(mode.world, mode.player) : "no city mode"));
        }
    }
}
