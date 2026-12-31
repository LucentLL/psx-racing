using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    public static partial class CityMeshes
    {
        // ==================================================================
        //  NO PARAPET BESIDE A STREET FOR THE LAND ALONE (GROUND, 2026-12-29)
        //
        //  A concrete parapet stood beside 55 small streets that have no bridge: a cemetery's drive, a cul-de-sac, the arm of a
        //  roundabout. The land falls there more than a wheel can recover from, and that alone set it. On the photos of the ten
        //  longest, something real stands only where a freeway lies right beside the street (Scott Futrell Drive, Trailer Drive,
        //  Jeff Adams Drive); everywhere else there is grass, trees or a hedge.
        //  Now a small street (class 0 or 1, no ramp) keeps such a parapet only where a freeway, an expressway or a railroad lies
        //  within SrReach of its edge on the falling side, or where the bank ends in the air and a sheer face of more than
        //  SrLedge stays below it within WarrantReachM (5 m) of the edge. The solver's own word for land it cannot grade (DropUngraded) is
        //  no measure of that: it also names banks that end a hand above the ground. A bridge, its approach and a deck's rail are asked before and stay.
        //  Off unless PSX_CITY_STREETRAIL=1.
        // ==================================================================
        static readonly bool StreetRailOn = System.Environment.GetEnvironmentVariable("PSX_CITY_STREETRAIL") == "1";
        const float SrReach = 30f, SrLedge = 0.9f;
        static readonly Vector3[] srProf = new Vector3[4];
        /// <summary>For the check only: PSX_SR_DUMP=file writes a line a span (place, road, what was decided and why).</summary>
        static readonly string srDump = System.Environment.GetEnvironmentVariable("PSX_SR_DUMP");
        static void SrLog(CityMap.Edge e, Vector3 m, Vector3 origin, float len, string why)
        {
            if (string.IsNullOrEmpty(srDump)) return;
            lock (srSegs) System.IO.File.AppendAllText(srDump, System.FormattableString.Invariant($"{e.index}\t{e.name}\t{e.cls}\t{m.x + origin.x:0.0}\t{m.z + origin.z:0.0}\t{len:0.0}\t{why}\n"));
        }
        static readonly HashSet<int> srSegs = new HashSet<int>();
        internal static int srSpans, srKept, srLedges; internal static float srM, srKeptM, srLedgeM;

        /// <summary>The fall beside this edge point warrants a parapet only over traffic or a track: is there any on that side?</summary>
        static bool SrSomethingBelow(CityMap map, CityMap.Edge e, Vector2 p, Vector2 outw)
        {
            for (float d = 4f; d <= SrReach; d += 6f) if (CityRail.On && CityRail.NearLine(p + outw * d, 5f)) return true;
            srSegs.Clear(); map.EdgeSegsInRect(p - Vector2.one * SrReach, p + Vector2.one * SrReach, srSegs);
            foreach (int sg in srSegs)
            {
                var o = map.edges[sg >> 12]; if (o == e || o.cls < 4) continue;
                CityElevation.ProjectOn(o, p, out float at); var q = o.PointAt(at) - p; float run = Vector2.Dot(q, outw);
                if (run > 0f && run > q.magnitude * 0.6f && q.magnitude - o.HalfMax < SrReach) return true;
            }
            return false;
        }

        /// <summary>How far the bank laid at this edge point ends above the ground, or the road, just past its last point (m).</summary>
        static float SrFace(CityMap map, Trims trims, CityMap.Edge e, Vector2 pW, Vector2 outw, float y, int side)
        {
            GatherNear(map, pW, pW, VergeMaxRunM + RoadsideRules.ToeTuckRunM);
            var sh = new StripShape { shoulder = ShoulderOf(e, side), maxRun = VergeMaxRunM };
            if (!SolveStrip(map, trims, pW, y, outw, sh, srProf, out bool graded, out float stoppedBy)) return float.MaxValue;
            if (graded) return 0f;
            float run = Vector2.Distance(new Vector2(srProf[2].x, srProf[2].z), pW);
            if (run > RoadsideRules.WarrantReachM) return 0f;   // out of reach, as in DropFrom: a street needs no parapet for a ledge 20 ft from its curb
            return srProf[2].y - (float.IsNaN(stoppedBy) ? SurfaceOut(map, trims, pW, outw, y, run + 0.5f) : stoppedBy);
        }

        /// <summary>Does this span's parapet stand for the fall of the land alone, beside a small street with nothing below?</summary>
        static bool SrDrop(CityMap map, Trims trims, CityMap.Edge e, Section A, Section B, int side, Vector3 origin, string other)
        {
            if (e.link || e.cls > 1) return false;
            var m = (A.Edge(side) + B.Edge(side)) * 0.5f; var outw = A.Out(side) + B.Out(side); if (outw.sqrMagnitude < 1e-6f) return false;
            outw.Normalize(); float len = B.s - A.s;
            if (other != null) { SrLog(e, m, origin, len, other); return false; }   // it stands for another reason
            if (SrSomethingBelow(map, e, new Vector2(m.x + origin.x, m.z + origin.z), outw)) { srKept++; srKeptM += len; SrLog(e, m, origin, len, "freeway or railroad below"); return false; }
            for (int k = 0; k < 3; k++)
            {
                var p = k == 0 ? A.Edge(side) : k == 1 ? m : B.Edge(side); var o = k == 0 ? A.Out(side) : k == 1 ? outw : B.Out(side);
                if (o.sqrMagnitude < 1e-6f) continue;
                float face = SrFace(map, trims, e, new Vector2(p.x + origin.x, p.z + origin.z), o.normalized, p.y, side);
                if (face <= SrLedge) continue;
                srLedges++; srLedgeM += len; SrLog(e, m, origin, len, System.FormattableString.Invariant($"face {face:0.0}")); return false;
            }
            srSpans++; srM += len; SrLog(e, m, origin, len, "gone");
            return true;
        }
    }
}
