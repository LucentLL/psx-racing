using System;
using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// (STAGE-1217, owner slide 3: "Guardrails that start and stop, or are unrealistically short") THE RUN RULE a
    /// real DOT rail follows, on top of the plan's per-station warrant (critical fall, water, decks, portals, the
    /// surveyed rails):
    ///  * the outside of a sharp bend (radius under <see cref="RailBendR"/>) whose land falls
    ///    <see cref="RailBendFallM"/> or more within the warrant reach is warranted too;
    ///  * two runs on one side with a gap shorter than <see cref="RailGapCloseM"/> are one run (a real crew does
    ///    not leave 20-50 m of open shoulder between two rails), unless the gap holds a tube or a cut face;
    ///  * no run shorter than <see cref="RailRunMinM"/>: a short warrant is carried on both ways as lead-in and
    ///    run-out (not into a tube or a cut face) until it is that long.
    /// Before the plan's own steps (the mapped side-road mouths, the kerb band of a hairpin's other leg, the
    /// four-station floor), which still apply. PSX_RAILRUNS=0: the plan as before (no gap closed, short runs kept
    /// as they were). A scene-build switch (baked into the stage scene).
    /// </summary>
    public static partial class PSXRacingBuilder
    {
        internal static bool RailRuns1217 = Environment.GetEnvironmentVariable("PSX_RAILRUNS") != "0";
        const float RailGapCloseM = 60f, RailRunMinM = 30f, RailBendR = 50f, RailBendFallM = 1.0f;
        /// <summary>Stations the last laying added by each step (log + census).</summary>
        internal static int railBendAdded, railGapAdded, railLeadAdded;

        static void RailRunRule(List<Vector3> pts, float side, bool[] want, byte[] reason, bool[] tube, bool[] cutFace)
        {
            int n = want.Length;
            bool Free(int j) => !tube[j] && !cutFace[j];
            // 1. the outside of a sharp bend over a fall
            float reachE = ShoulderEndE + RoadsideRules.WarrantReachM;
            for (int i = 0; i < n; i++)
            {
                if (want[i] || !Free(i)) continue;
                if (!TightInside(pts, i, -side, out float r) || r >= RailBendR) continue;
                if (ShoulderEndDy - RoadsideLandDy(pts, i, side, reachE) < RailBendFallM) continue;
                want[i] = true; reason[i] = 2; railBendAdded++;
            }
            // 2. close the short gaps
            int gapSt = Mathf.CeilToInt(RailGapCloseM / Spacing) - 1;   // 14 stations = 56 m of open shoulder
            var runs = MaximalRuns(want, 1);
            for (int r = 0; r < runs.Count; r++)
            {
                if (!Loop && r == runs.Count - 1) break;
                var a = runs[r]; var b = runs[(r + 1) % runs.Count];
                if (runs.Count == 1) break;
                int from = a.from + a.len;
                int gap = ((b.from - from) % n + n) % n;
                if (gap <= 0 || gap > gapSt) continue;
                bool ok = true;
                for (int k = 0; k < gap && ok; k++) ok = Free(WrapIdx(from + k, n));
                if (!ok) continue;
                byte why = reason[WrapIdx(from - 1, n)];
                for (int k = 0; k < gap; k++) { int j = WrapIdx(from + k, n); want[j] = true; reason[j] = why; railGapAdded++; }
            }
            // 3. lead-in and run-out to the minimum length
            int minSt = Mathf.CeilToInt(RailRunMinM / Spacing) + 1;      // 9 stations = 32 m of rail
            foreach (var run in MaximalRuns(want, 1))
            {
                if (run.len >= minSt || run.len >= n) continue;
                int lo = run.from, hi = run.from + run.len - 1, len = run.len;
                byte why = reason[WrapIdx(lo, n)];
                bool canLo = true, canHi = true;
                while (len < minSt && (canLo || canHi))
                {
                    if (canLo)
                    {
                        int j = lo - 1;
                        if ((!Loop && j < 0) || !Free(WrapIdx(j, n))) canLo = false;
                        else { lo = j; j = WrapIdx(j, n); if (!want[j]) { want[j] = true; reason[j] = why; railLeadAdded++; } len++; }
                    }
                    if (len >= minSt) break;
                    if (canHi)
                    {
                        int j = hi + 1;
                        if ((!Loop && j >= n) || !Free(WrapIdx(j, n))) canHi = false;
                        else { hi = j; j = WrapIdx(j, n); if (!want[j]) { want[j] = true; reason[j] = why; railLeadAdded++; } len++; }
                    }
                }
            }
        }

        /// <summary>STAGE-1217 census line of a laid plan (PlanStageRoadside's end; StageLab.Plan prints it):
        /// rail runs under 30 m, gaps under 60 m between two runs on one side, grass cut faces steeper than 50
        /// degrees, and the fence-eligible metres
        /// on slopes, down banks, inside bends or beside rails.</summary>
        static void RoadsideCensus1217(List<Vector3> pts)
        {
            if (rsKind == null || rsWallRuns == null) return;
            int n = pts.Count;
            int shortRuns = 0, shortGaps = 0;
            for (int s = 0; s < 2; s++)
            {
                var mine = new List<(int from, int len)>();
                foreach (var r in rsWallRuns) if (SideIx(r.side) == s) mine.Add((r.from, r.len));
                mine.Sort((a, b) => a.from.CompareTo(b.from));
                for (int k = 0; k < mine.Count; k++)
                {
                    if ((mine[k].len - 1) * Spacing < RailRunMinM - 0.01f) shortRuns++;
                    if (k + 1 < mine.Count)
                    {
                        int gap = mine[k + 1].from - (mine[k].from + mine[k].len);
                        if (gap > 0 && (gap + 1) * Spacing < RailGapCloseM) shortGaps++;
                    }
                }
            }
            float grassSteepM = 0f, grassFacedM = 0f;
            if (rsBankRuns != null)
                foreach (var (run, side) in rsBankRuns)
                {
                    int s = SideIx(side);
                    bool grassy = LureGrassBank(run, side);
                    foreach (int i in run)
                    {
                        bool faced = rsCutFaced != null && rsCutFaced[s][i];
                        if (grassy && faced && rsFaceH[s][i] > 0.3f)
                        {
                            grassFacedM += Spacing;
                            float deg = CutPlinthAt(i) > 0f ? 90f : Mathf.Atan2(1f, GrassBankBatter) * Mathf.Rad2Deg;
                            if (deg > 50f) grassSteepM += Spacing;
                        }
                    }
                }
            float fenceOkM = 0f, fenceBadM = 0f;
            for (int s = 0; s < 2; s++)
                for (int i = 0; i < n; i++)
                {
                    if (!FenceStationOk(pts, s, i, rsCatchE[s][i] + FenceOutM, out var p)) continue;
                    fenceOkM += Spacing;
                    if (FenceBadAt(pts, s, i, p)) fenceBadM += Spacing;
                }
            Log($"CENSUS1217 {track?.id}: rails {rsWallRuns.Count} runs, {shortRuns} under {RailRunMinM:0} m, {shortGaps} gaps under {RailGapCloseM:0} m " +
                $"(PSX_RAILRUNS {(RailRuns1217 ? "on" : "off")}: +{railBendAdded} bend-outside, +{railGapAdded} gap, +{railLeadAdded} lead/run-out stations); " +
                $"grass cut faces {grassFacedM:0} m, {grassSteepM:0} m steeper than 50 deg (PSX_GRASSBANK2 {(GrassBank2 ? "on" : "off")}); " +
                $"fence-eligible roadside {fenceOkM:0} m, {fenceBadM:0} m of it on a slope / bank / bend inside / beside a rail (PSX_FENCE2 {(Fence2 ? "on" : "off")}).");
        }
    }
}
