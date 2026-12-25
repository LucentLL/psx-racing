using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// THE RACE LINE WITHOUT ITS JOGS (airace2, 2026-12-25; the owner: "drivers slow", and on 2 November "slow down for no
    /// apparent reason"). A city race line is the middle of the drawn lanes, road piece after road piece. Where two pieces of
    /// different lane counts meet, the middle steps 1 to 4 m sideways from one waypoint to the next, and OSM's vertices put
    /// kinks of 3 to 10 degrees in roads that are straight. The plan reads every one as a bend: Tryon slowed its rivals at
    /// 13 places to 45-90 km/h with nothing there, I-485 to 64, and worked out offline over the thirteen race lines the jogs
    /// cost a rival 14 % of the run (Tryon 18-24 %, Independence 8 %). Traffic brakes for them as well: it reads the same
    /// curvature.
    ///
    /// The line of least bending that stays within <c>most</c> metres of the drawn one: the bending energy walked down, each
    /// waypoint held on a leash. The ends are not moved (the grid, the flag, the car a leg starts at), nor a racing turn's
    /// arc (laid on the pavement there is), and at a corner over 30 degrees the leash is short.
    /// Read when a race's line is built: a change of the switch counts from the next race.
    /// </summary>
    public static class LineEase
    {
        /// <summary>PSX_LINE_EASE=1/0 in a dev run; the LAB row "STRAIGHT RACE LINES" in the game.</summary>
        public static bool On = AIRoadGrip.Switch("PSX_LINE_EASE", false);
        /// <summary>How far the line may move (m): on a road with oncoming traffic, and on a one-way.</summary>
        public const float TwoWayM = 0.6f, OneWayM = 1f, CornerM = 0.3f;
        const float CornerDeg = 30f;
        const int Passes = 24;
        /// <summary>The last line eased (for the logs): waypoints moved over 10 cm, and the furthest.</summary>
        public static int LastMoved; public static float LastMost;

        /// <param name="most">metres the line may move</param>
        /// <param name="hold">waypoints at either end that stay where they are (then a dozen that ease in); a ring has
        /// its line at 0: the same there</param>
        /// <param name="onArc">1/r on a racing turn's arc: those stay (null: none)</param>
        public static void Apply(Vector3[] wps, bool loop, float most, int hold, float[] onArc = null)
        {
            LastMoved = 0; LastMost = 0f;
            int n = wps != null ? wps.Length : 0;
            if (!On || n < 24 || most <= 0f) return;
            int At(int i) => loop ? ((i % n) + n) % n : Mathf.Clamp(i, 0, n - 1);
            var x = new float[n]; var z = new float[n]; var x0 = new float[n]; var z0 = new float[n]; var dx = new float[n]; var dz = new float[n];
            for (int i = 0; i < n; i++) { x[i] = x0[i] = wps[i].x; z[i] = z0[i] = wps[i].z; }
            var leash = new float[n];
            for (int i = 0; i < n; i++)
            {
                leash[i] = most * Mathf.Clamp01((Mathf.Min(i, n - 1 - i) - hold) / 12f);
                int a = At(i - 4), a1 = At(i - 3), b = At(i + 4), b0 = At(i + 3);
                var u = new Vector2(x0[a1] - x0[a], z0[a1] - z0[a]); var v = new Vector2(x0[b] - x0[b0], z0[b] - z0[b0]);
                if (u.sqrMagnitude > 1e-6f && v.sqrMagnitude > 1e-6f && Vector2.Angle(u, v) > CornerDeg) leash[i] = Mathf.Min(leash[i], CornerM);
                if (onArc != null && (onArc[i] > 0f || onArc[At(i - 1)] > 0f || onArc[At(i + 1)] > 0f)) leash[i] = 0f;
            }
            for (int pass = 0; pass < Passes; pass++)
                for (int m = pass < Passes / 2 ? 4 : 2; m >= 1; m >>= 1)
                {
                    int lo = loop ? 0 : 2 * m, hi = loop ? n : n - 2 * m;
                    for (int i = lo; i < hi; i++)
                    {
                        if (leash[i] <= 0f) { dx[i] = dz[i] = 0f; continue; }
                        int a = At(i - 2 * m), b = At(i - m), c = At(i + m), d = At(i + 2 * m);
                        dx[i] = x[a] - 4f * x[b] + 6f * x[i] - 4f * x[c] + x[d];
                        dz[i] = z[a] - 4f * z[b] + 6f * z[i] - 4f * z[c] + z[d];
                    }
                    for (int i = lo; i < hi; i++)
                    {
                        if (leash[i] <= 0f) continue;
                        float ox = x[i] - 0.06f * dx[i] - x0[i], oz = z[i] - 0.06f * dz[i] - z0[i];
                        float o = Mathf.Sqrt(ox * ox + oz * oz), f = o > leash[i] ? leash[i] / o : 1f;
                        x[i] = x0[i] + ox * f; z[i] = z0[i] + oz * f;
                    }
                }
            for (int i = 0; i < n; i++)
            {
                float o = Mathf.Sqrt((x[i] - x0[i]) * (x[i] - x0[i]) + (z[i] - z0[i]) * (z[i] - z0[i]));
                if (o > 0.1f) LastMoved++;
                LastMost = Mathf.Max(LastMost, o);
                wps[i].x = x[i]; wps[i].z = z[i];
            }
        }
    }
}
