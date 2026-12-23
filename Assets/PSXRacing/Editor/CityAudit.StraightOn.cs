using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// STRAIGHT (LANES-15, 12-23), a class of the line gate: WHERE THE ROAD GOES STRAIGHT ON, ITS LANES AND ITS PAVEMENT GO ON.
    /// A plan passed every other class with the lanes of Pleasant Road standing 4 m beside its own bridge: the census looks at chosen
    /// places and the gate's other classes at the tiles it is given. This one always reads the WHOLE city (model sections, a second or
    /// two), whatever box or tiles the run has; rows outside the run's scope are in the total line and in city_straight.tsv.
    ///
    /// At every node each stream of traffic that arrives (one direction of one road) is paired with the stream that leaves straight ahead
    /// (within 20 degrees, each the other's best; the same name, or a joint of two pieces, or two freeway pieces). Both cross-sections are
    /// read where they are drawn last, and set against each other across the road:
    ///   lanes   every through lane that arrives must find a lane in front of it (every lane that leaves one behind it, where fewer leave),
    ///           at most LaneMax (0.3 m) aside. A turn-only lane at a junction needs none. A lane that opens or ends does so in its taper, so the lanes
    ///           beside it still have to meet.
    ///   edge    the pavement's outer edge (both edges of a one-way road), at most EdgeMax (0.5 m) aside; across a junction only where
    ///           the same number of lanes arrives and leaves.
    /// Not a failure, counted apart ("beside a turn lane"): a two-way road with a turn lane in its middle on one side of a junction only.
    /// Its two directions part by a lane there, so the lanes must stand up to half a lane aside; real junctions do.
    ///
    ///   -executeMethod PSXRacing.EditorTools.CityAudit.RunStraightOn      this class alone (no tiles built): city_straight.txt / .tsv
    ///   PSX_LG_STRAIGHT_OUT=folder   where the two files go (default: the project's root)
    /// </summary>
    public static partial class CityAudit
    {
        public const float StraightLaneMax = 0.3f, StraightEdgeMax = 0.5f;
        const float StraightDot = 0.94f;

        struct SoStream { public int edge; public bool fwd; }                        // fwd: travels a -> b
        sealed class SoSec { public readonly List<Vector2> lanes = new List<Vector2>(8); public int turn; public float right, left; public bool painted; public int all; public string text = ""; }   // lateral + = left of the way travelled

        public static void RunStraightOn()
        {
            outLog = new StringBuilder(); failures = 0; var map = CityMap.Get(); if (map == null) { Fail("charlotte_city.bytes missing"); FinishTo("city_straight.txt"); return; }
            string root = Environment.GetEnvironmentVariable("PSX_LG_STRAIGHT_OUT"); if (string.IsNullOrWhiteSpace(root)) root = Directory.GetParent(Application.dataPath).FullName;
            int code = 0;
            try { var t = CityMeshes.ComputeTrims(map); LgStraightOn(map, CityMeshes.SurveyPatchOn ? CityMeshes.SurfaceTrims(map, t) : t, root); }
            catch (Exception ex) { Line("FAILED " + ex); code = 1; }
            File.WriteAllText(Path.Combine(root, "city_straight.txt"), outLog.ToString()); Debug.Log("[Straight] " + outLog); if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }

        static readonly List<LineModel.LineAt> soAt = new List<LineModel.LineAt>(24);

        /// <summary>The section of one stream at arc position s, in the frame of its own travel.</summary>
        static SoSec SoRead(CityMap.Edge e, float s, bool fwd, bool arrives)
        {
            var r = new SoSec(); LineModel.LinesAt(e, s, soAt); LineModel.Extents(e, s, out float eM, out float eP); var lay = LineModel.LayoutOf(e);
            float g = fwd ? 1f : -1f; r.left = fwd ? eP : eM; r.right = -(fwd ? eM : eP); r.painted = !e.hasLset || (e.lsFlags & 1) != 0;
            var line = new List<(float lat, bool yellow)>(); foreach (var a in soAt) line.Add((g * a.lat, lay.kind[a.k] == LineModel.KYellow || lay.kind[a.k] == LineModel.KYellowDash));
            line.Sort((x, y) => x.lat.CompareTo(y.lat)); r.text = string.Join(" ", line.Select(q => q.lat.ToString("0.0", LgInv) + (q.yellow ? "y" : ""))) + $" [{r.right.ToString("0.0", LgInv)} {r.left.ToString("0.0", LgInv)}] t{(fwd ? e.lsTurnOnly & 0xFF : (e.lsTurnOnly >> 8) & 0xFF)}"; if (line.Count < 2) return r;
            float yR = float.MaxValue; foreach (var l in line) if (l.yellow && l.lat < yR) yR = l.lat;              // the rightmost yellow: this stream keeps right of it
            float all0 = 0f, all1 = 0f; for (int i = 1; i < line.Count; i++) { float w = line[i].lat - line[i - 1].lat; if (w > 2.3f) { all0 += Mathf.Max(1f, Mathf.Round(w / LineGateRules.LaneM)); all1 += w; } }
            r.all = (int)all0;
            for (int i = 1; i < line.Count; i++)
            {
                float u = line[i - 1].lat, v = line[i].lat, w = v - u; if (w < 2.3f) continue; if (!e.oneway && u > yR - 0.05f) break;
                int k = w > 6.5f ? Mathf.Max(2, Mathf.RoundToInt(w / LineGateRules.LaneM)) : 1; for (int j = 0; j < k; j++) r.lanes.Add(new Vector2(u + w * j / k, u + w * (j + 1f) / k));
            }
            if (!arrives || r.lanes.Count == 0) return r;
            // the turn-only lanes that arrive: bit 0 is the leftmost lane of the way travelled; a centre lane that has become this side's pocket is one more
            int n = fwd ? e.lsNF : e.lsNB, bits = fwd ? e.lsTurnOnly & 0xFF : (e.lsTurnOnly >> 8) & 0xFF, got = r.lanes.Count, extra = e.hasLset && got == n + 1 && !e.oneway ? 1 : 0;
            if (!e.hasLset || got != n + extra) return r;
            for (int i = got - 1; i >= 0; i--) { int fromLeft = got - 1 - i; if (extra == 1 && fromLeft == 0 || fromLeft - extra >= 0 && (bits & (1 << (fromLeft - extra))) != 0) { r.lanes.RemoveAt(i); r.turn++; } }
            return r;
        }

        /// <summary>How far the lanes that leave stand to the left of the lanes that arrive: the smallest move that sets every lane of the
        /// smaller number against one of the others (for the lane plan's builder, LP_STRAIGHT).</summary>
        static float SoAside(SoSec a, SoSec b)
        {
            bool aFew = a.lanes.Count <= b.lanes.Count; var few = aFew ? a.lanes : b.lanes; var more = aFew ? b.lanes : a.lanes; float best = float.MaxValue, near = float.MaxValue;
            foreach (var x in few) foreach (var y in more) for (int side = 0; side < 2; side++)
            {
                float d = side == 0 ? y.x - x.x : y.y - x.y; if (Mathf.Abs(d) < Mathf.Abs(near)) near = d; if (Mathf.Abs(d) >= Mathf.Abs(best)) continue;
                bool all = true; foreach (var u in few) { bool hit = false; foreach (var v in more) if (Mathf.Min(Mathf.Abs(u.x + d - v.x), Mathf.Abs(u.y + d - v.y)) <= StraightLaneMax) { hit = true; break; } if (!hit) { all = false; break; } }
                if (all) best = d;
            }
            if (best == float.MaxValue) best = near == float.MaxValue ? 0f : near;
            return aFew ? best : -best;
        }

        static void LgStraightOn(CityMap map, CityMeshes.Trims t, string root)
        {
            var race = RouteEdges(map); var rows = new StringBuilder("node\tx\tz\tarrives\tleaves\troad\tclass\tplace\twhat\tmeasure\tlimit\tlanes_in\tlanes_out\tturn\trace\tfail\tshift\tsection_in\tsection_out\n"); var every = Environment.GetEnvironmentVariable("PSX_LG_STRAIGHT_ALL") == "1" ? new StringBuilder("node\tarrives\tleaves\tplace\tshift\tlanes_in\tlanes_out\n") : null;
            var count = new SortedDictionary<string, (int all, int race)>(); int pairs = 0, atRace = 0, nodes = 0, bay = 0, bayRace = 0, own = 0, ownRace = 0; var failNodes = new HashSet<int>(); var failRace = new HashSet<int>();
            bool Run(CityMap.Edge e) => e.a != e.b && !e.roundabout && e.length > 0.8f;
            for (int n = 0; n < map.nodes.Length; n++)
            {
                var arms = map.nodeEdges[n]; if (arms.Count < 2) continue;
                var into = new List<SoStream>(8); var from = new List<SoStream>(8);
                foreach (int ei in arms)
                {
                    var e = map.edges[ei]; if (!Run(e)) continue;
                    if (e.b == n) into.Add(new SoStream { edge = ei, fwd = true }); else if (!e.oneway) into.Add(new SoStream { edge = ei, fwd = false });
                    if (e.a == n) from.Add(new SoStream { edge = ei, fwd = true }); else if (!e.oneway) from.Add(new SoStream { edge = ei, fwd = false });
                }
                Vector2 Way(SoStream q, bool arrives) { var e = map.edges[q.edge]; float s = arrives == q.fwd ? Mathf.Max(0f, e.length - 6f) : Mathf.Min(6f, e.length); return e.TangentAt(s) * (q.fwd ? 1f : -1f); }
                bool Goes(SoStream a, SoStream b)
                {
                    if (a.edge == b.edge) return false; var x = map.edges[a.edge]; var y = map.edges[b.edge];
                    return arms.Count == 2 || !string.IsNullOrEmpty(x.name) && x.name == y.name || x.cls >= 4 && y.cls >= 4 && !x.link && !y.link;
                }
                int Best(SoStream q, List<SoStream> of, bool qIn) { int b = -1; float bd = StraightDot; var d = Way(q, qIn); for (int i = 0; i < of.Count; i++) { if (!(qIn ? Goes(q, of[i]) : Goes(of[i], q))) continue; float v = Vector2.Dot(d, Way(of[i], !qIn)); if (v > bd) { bd = v; b = i; } } return b; }
                bool any = false;
                for (int i = 0; i < into.Count; i++)
                {
                    int j = Best(into[i], from, true); if (j < 0 || Best(from[j], into, false) != i) continue;
                    var A = into[i]; var B = from[j]; var ea = map.edges[A.edge]; var eb = map.edges[B.edge];
                    // where each is drawn last before the node: at a joint the node itself, at a junction the end of its ribbon
                    float ta = Mathf.Min(A.fwd ? t.atB[A.edge] : t.atA[A.edge], 0.5f * ea.length), tb = Mathf.Min(B.fwd ? t.atA[B.edge] : t.atB[B.edge], 0.5f * eb.length);
                    float sa = A.fwd ? ea.length - ta - 0.3f : ta + 0.3f, sb = B.fwd ? tb + 0.3f : eb.length - tb - 0.3f;
                    bool open = ta > 3f || tb > 3f, bridge = ea.bridge != eb.bridge; var a = SoRead(ea, sa, A.fwd, open); var b = SoRead(eb, sb, B.fwd, false); bool onRace = race.ContainsKey(A.edge) && race.ContainsKey(B.edge);
                    pairs++; if (onRace) atRace++; any = true; string place = open ? "junction" : bridge ? "bridge end" : arms.Count == 2 ? "joint" : "node without a junction";
                    float aside = SoAside(a, b); if (every != null && (a.painted || b.painted) && a.lanes.Count > 0 && b.lanes.Count > 0) every.Append(n).Append('\t').Append(A.edge).Append('\t').Append(B.edge).Append('\t').Append(place).Append('\t').Append(aside.ToString("0.000", LgInv)).Append('\t').Append(a.lanes.Count).Append('\t').Append(b.lanes.Count).Append('\n');
                    void Row(string what, float m, float lim, bool fail)
                    {
                        var at = map.nodes[n];
                        rows.Append(n).Append('\t').Append(at.x.ToString("0.0", LgInv)).Append('\t').Append(at.y.ToString("0.0", LgInv)).Append('\t').Append(A.edge).Append('\t').Append(B.edge).Append('\t').Append(LgRoad(ea)).Append('\t').Append(ea.cls).Append('\t').Append(place).Append('\t').Append(what).Append('\t')
                            .Append(m.ToString("0.00", LgInv)).Append('\t').Append(lim.ToString("0.0", LgInv)).Append('\t').Append(a.lanes.Count).Append('\t').Append(b.lanes.Count).Append('\t').Append(a.turn).Append('\t').Append(onRace ? 1 : 0).Append('\t').Append(fail ? 1 : 0).Append('\t').Append(aside.ToString("0.00", LgInv)).Append('\t').Append(a.text).Append('\t').Append(b.text).Append('\n');
                        if (!fail) return;
                        string k = what + ", " + place; count.TryGetValue(k, out var c); count[k] = (c.all + 1, c.race + (onRace ? 1 : 0)); failNodes.Add(n); if (onRace) failRace.Add(n);
                        if (lgFails != null) lgFails.Add(new LgFail { cls = "STRAIGHT", sub = k, edge = A.edge, node = n, s = sa, s1 = sa, x = at.x, z = at.y, measure = m, limit = lim, unit = "m",
                                                                      what = $"{LgRoad(ea)} goes straight on from e{A.edge} to e{B.edge} at n{n}, but its {what} {(what == "lanes" ? "stand" : "stands")} {m:0.00} m aside ({place}; {a.lanes.Count} lanes arrive, {b.lanes.Count} leave)" });
                    }
                    // ---- the lanes
                    if ((a.painted || b.painted) && a.lanes.Count > 0 && b.lanes.Count > 0)
                    {
                        var few = a.lanes.Count <= b.lanes.Count ? a.lanes : b.lanes; var more = few == a.lanes ? b.lanes : a.lanes; float worst = 0f;
                        // (a lane that is still opening is narrower than the one in front of it: one of its two lines going on is a lane going on)
                        foreach (var x in few) { float m = float.MaxValue; foreach (var y in more) m = Mathf.Min(m, Mathf.Min(Mathf.Abs(x.x - y.x), Mathf.Abs(x.y - y.y))); worst = Mathf.Max(worst, m); }
                        if (worst > StraightLaneMax)
                        {
                            bool turnLane = open && !ea.oneway && !eb.oneway && a.all != b.all && worst <= 0.5f * LineGateRules.LaneM + StraightLaneMax;
                            Row(turnLane ? "lanes beside a turn lane" : "lanes", worst, StraightLaneMax, !turnLane); if (turnLane) { bay++; if (onRace) bayRace++; }
                        }
                    }
                    // ---- the pavement's edges
                    if (!open || a.lanes.Count == b.lanes.Count && a.turn == 0 && a.all == b.all)
                    {
                        // (LANES-16) the surveyed kerb of a real road steps there too, a bicycle lane or a parking lane that ends at the lights: the plan
                        // names those places (its trailer KSTP). A step the same way and no larger than the surveyed one (within the limit) is the road's own; it is counted, on a line of its own.
                        float Over(float pa, float pb, bool right)
                        {
                            float d = pa - pb; if (Mathf.Abs(d) <= StraightEdgeMax) return Mathf.Abs(d);
                            int ka = 4 * A.edge + 2 * (A.fwd ? 1 : 0) + (A.fwd == right ? 1 : 0), kb = 4 * B.edge + 2 * (B.fwd ? 0 : 1) + (B.fwd == right ? 1 : 0);
                            if (CityMeshes.SurveyLanesOn && open && CityMeshes.SlKerbSteps.TryGetValue(ka, out float qa) && CityMeshes.SlKerbSteps.TryGetValue(kb, out float qb) && Mathf.Abs(qa - qb) > StraightEdgeMax && d * (qa - qb) > 0f && Mathf.Abs(d) <= Mathf.Abs(qa - qb) + StraightEdgeMax) return -Mathf.Abs(d);
                            return Mathf.Abs(d);
                        }
                        float m1 = Over(-a.right, -b.right, true), m2 = ea.oneway && eb.oneway ? Over(a.left, b.left, false) : 0f, m = Mathf.Max(m1, m2);
                        if (m > StraightEdgeMax) Row("pavement edge", m, StraightEdgeMax, true);
                        else if (Mathf.Min(m1, m2) < 0f) { Row("pavement edge, the surveyed kerb's own step", -Mathf.Min(m1, m2), StraightEdgeMax, false); own++; if (onRace) ownRace++; }
                    }
                }
                if (any) nodes++;
            }
            File.WriteAllText(Path.Combine(root, "city_straight.tsv"), rows.ToString()); if (every != null) File.WriteAllText(Path.Combine(root, "city_straight_all.tsv"), every.ToString());
            Line($"STRAIGHT ON (the whole city, whatever the run's scope): {nodes} places where a road goes straight on, {pairs} streams ({atRace} on race routes); lanes more than {StraightLaneMax:0.0} m or pavement edge more than {StraightEdgeMax:0.0} m aside: {failNodes.Count} places, race routes {failRace.Count}; beside a turn lane on one side of the junction only (not failed): {bay} streams, race routes {bayRace}; a step the surveyed kerb has itself (not failed): {own} streams, race routes {ownRace}");
            foreach (var kv in count) Line($"  STRAIGHT {kv.Key}: {kv.Value.all} streams, race routes {kv.Value.race}");
        }
    }
}
