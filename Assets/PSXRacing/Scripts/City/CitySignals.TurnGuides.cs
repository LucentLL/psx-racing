using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// DOT-3 item 4 (2026-12-21) LEFT-TURN GUIDE LINES ONLY WHERE TWO LANES TURN TOGETHER - PSX_CITY_TURNGUIDE=1 (baked;
    /// off: none, bit for bit). MUTCD 3B.08: where two (or more) lanes turn left side by side, dotted lines carried through
    /// the junction keep each car in its own lane round the turn. A signalised approach whose two leftmost lanes or more
    /// turn left (the map's turn:lanes where it tags the approach and its count is the game's, else LSET's turn-only bits
    /// on the left) gets the line between each pair of them, from its mouth round to the receiving arm's matching lane
    /// line: a curve through the two directions' meeting point, 0.6 m dashes, 1.2 m gaps, 0.15 m white (the extension
    /// lines' paint, CitySignals.DotDash). A single left-turn lane gets nothing. Laid only on the junction's pavement:
    /// a line that would leave it is not laid (counted). The furniture mesh: no new draw call.
    /// </summary>
    public static partial class CitySignals
    {
        public static bool TurnGuideOn = System.Environment.GetEnvironmentVariable("PSX_CITY_TURNGUIDE") == "1";
        public struct GuideTally { public int approachesDual, junctions, lines, dashes, noArm, offPave, narrowArm; public float metres; }
        public static GuideTally TG;
        public static readonly List<string> TurnGuideLog = new List<string>();

        /// <summary>How many lanes from the left of approach a turn left together (turn:lanes first, else the turn-only bits).</summary>
        static int DualLeftLanes(CityMap map, Approach a)
        {
            var e = map.edges[a.edge];
            bool fwd = e.b == a.node;
            var tl = CityMeshes.TurnLanesOn ? CityMeshes.TurnLanesOf(e, fwd) : null;
            int n = Mathf.Max(1, a.lanesIn), k = 0;
            if (tl != null && tl.Length == n)
            {
                while (k < n && (tl[k] & CityMeshes.TlLeft) != 0 && (tl[k] & CityMeshes.TlRight) == 0) k++;
                return k;
            }
            CityMeshes.TurnOnly(e, out int f, out int b, out int nF, out int nB, out _);
            int bits = fwd ? f : b, nn = fwd ? nF : nB;
            if (nn != n) return 0;
            // turn-only lanes on the left half only (the side decides the turn, as TurnMarks does)
            while (k < n && ((bits >> k) & 1) != 0 && k < n - 1 - k) k++;
            return k;
        }

        /// <summary>Item 4 for one signalised junction: emits (emit) or only counts its guide lines.</summary>
        static void DotTurnGuides(CityMap map, CityMeshes.Trims trims, Junction j, bool emit)
        {
            if (!TurnGuideOn || !j.signal || j.approaches.Count < 2) return;
            bool armsReady = false, any = false;
            foreach (var a in j.approaches)
            {
                int k = DualLeftLanes(map, a);
                if (k < 2) continue;
                TG.approachesDual++;
                if (!armsReady)
                {
                    DotArmsOut(map, trims, j);
                    CityMeshes.DotFans(map, trims, j.nodes, dotFans);
                    armsReady = true;
                }
                var e = map.edges[a.edge];
                bool atB = e.b == a.node;
                float sMouth = atB ? e.length - trims.TrimAt(e, a.node) : trims.TrimAt(e, a.node);
                var MA = e.PointAt(sMouth); var rA = a.Right; var left = -rA;
                // the receiving arm: the one most nearly to the left (at least 45 degrees round)
                int best = -1; float bestDot = 0.7071f;
                for (int i = 0; i < dotArms.Count; i++)
                {
                    if (dotArms[i].edge == a.edge) continue;
                    float d = Vector2.Dot(dotArms[i].d, left);
                    if (d > bestDot) { bestDot = d; best = i; }
                }
                if (best < 0) { TG.noArm++; if (TurnGuideLog.Count < 300) TurnGuideLog.Add($"guide no arm to the left: j{j.id} e{a.edge}"); continue; }
                var R = dotArms[best];
                var rR = new Vector2(R.d.y, -R.d.x);
                float laneW = (a.inR - a.inL) / Mathf.Max(1, a.lanesIn);
                float recvLeft = R.outR - R.outW;                     // the receiving lanes' left edge (travel-right metres)
                if (R.outW < k * RoadProfiles.LaneM - 0.5f) { TG.narrowArm++; if (TurnGuideLog.Count < 300) TurnGuideLog.Add($"guide arm too narrow: j{j.id} e{a.edge} -> e{R.edge} ({R.outW:0.0} m for {k} lanes)"); continue; }
                var segs = new List<(Vector2 p, Vector2 q, float y)>(64);
                bool ok = true; int dashes = 0; float metres = 0f;
                for (int b = 1; b < k && ok; b++)
                {
                    var S = MA + rA * (a.inL + b * laneW);
                    var T = R.P + rR * (recvLeft + b * RoadProfiles.LaneM);
                    // the control point: where S + u x meets T - d y
                    var d1 = a.u; var d2 = -R.d; float den = d1.x * d2.y - d1.y * d2.x;
                    Vector2 ctrl = 0.5f * (S + T);
                    if (Mathf.Abs(den) > 1e-3f)
                    {
                        var dp = T - S; float x = (dp.x * d2.y - dp.y * d2.x) / den;
                        if (x > 0f && x < 2f * Vector2.Distance(S, T)) ctrl = S + d1 * x;
                    }
                    float len = 0f; var prev = S;
                    for (int i = 1; i <= 64; i++) { float t = i / 64f; var p = Bez(S, ctrl, T, t); len += Vector2.Distance(prev, p); prev = p; }
                    float pos = ExtGap * 0.5f;
                    while (pos + ExtDash <= len - ExtGap * 0.5f)
                    {
                        var p0 = AtLen(S, ctrl, T, len, pos); var p1 = AtLen(S, ctrl, T, len, pos + ExtDash);
                        var pm = 0.5f * (p0 + p1);
                        float y = DotPaveY(map, pm, Mathf.Lerp(a.roadY, R.y, Mathf.Clamp01((pos + 0.5f * ExtDash) / len)));
                        if (!(DotOnPave(map, pm, y) || CityMeshes.DotInFans(dotFans, pm)) || !(DotOnPave(map, p0, y) || CityMeshes.DotInFans(dotFans, p0)) || !(DotOnPave(map, p1, y) || CityMeshes.DotInFans(dotFans, p1))) { ok = false; break; }
                        segs.Add((p0, p1, y)); dashes++; metres += ExtDash;
                        pos += ExtDash + ExtGap;
                    }
                }
                if (!ok) { TG.offPave++; if (TurnGuideLog.Count < 300) TurnGuideLog.Add($"guide off the pavement: j{j.id} e{a.edge} '{e.name}' -> e{R.edge}"); continue; }
                any = true; TG.lines += k - 1; TG.dashes += dashes; TG.metres += metres;
                if (TurnGuideLog.Count < 300) TurnGuideLog.Add($"guide: j{j.id} ({j.centre.x:0},{j.centre.y:0}) e{a.edge} '{e.name}' {k} left lanes -> e{R.edge} '{map.edges[R.edge].name}': {k - 1} lines, {dashes} dashes");
                if (emit) foreach (var sg in segs) DotDash(sg.p, sg.q, sg.y + 0.035f);
            }
            if (any) TG.junctions++;
        }

        /// <summary>The tools: the city's guide lines counted (no meshes).</summary>
        public static void TurnGuideCount(CityMap map, CityMeshes.Trims trims)
        {
            Ensure(map, trims);
            TG = default; TurnGuideLog.Clear();
            var keep = mapNow; mapNow = map;
            foreach (var j in junctions) DotTurnGuides(map, trims, j, false);
            mapNow = keep;
        }

        public static string TurnGuideReport() => !TurnGuideOn ? "turn guides OFF (PSX_CITY_TURNGUIDE)" :
            $"turn guides ON: {TG.approachesDual} signal approaches with two or more left lanes turning; {TG.lines} lines at {TG.junctions} junctions ({TG.dashes} dashes, {TG.metres:0} m); not laid: no arm to the left {TG.noArm}, receiving arm too narrow {TG.narrowArm}, would leave the pavement {TG.offPave}";
    }
}
