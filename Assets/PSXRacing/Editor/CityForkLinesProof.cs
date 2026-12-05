using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ROAD FORKS 12-05: THE PROOF DRIVER of the lines where roads merge and split (PSX_CITY_FORKLINES).
    ///   -executeMethod PSXRacing.EditorTools.CityForkLinesProof.RunProbe
    ///       PSX_FL_NODES = "n,n,..." (a fork: the eye on the stem; a merge: on the branch): writes the places list
    ///       forklines_probe.tsv, the line model at each node (forklines_probe.txt: zone, arms, layout, eases, marks,
    ///       the lines at stations away from the node) and the line gate's plan + driver's-seat frames
    ///       (Screenshots\City\linegate, tagged PSX_FL_TAG).
    ///   -executeMethod PSXRacing.EditorTools.CityForkLinesProof.RunPlaces   (-nographics is fine)
    ///       the proof's places by rule (forklines_places.tsv): the owner's fork, the three places of 12-04, every
    ///       30th merge zone in its stored order, ten surface-street forks / lane drops picked the same way.
    ///   -executeMethod PSXRacing.EditorTools.CityForkLinesProof.RunShots
    ///       plan + driver's-seat frames of PSX_FL_PLACES (default forklines_places.tsv) with the switch as the
    ///       environment has it; files &lt;id&gt;_{plan,drive}_&lt;PSX_FL_TAG&gt;.png in Screenshots\City\forklines.
    /// Every tile is built live from this code (no tile cache is read).
    /// </summary>
    public static class CityForkLinesProof
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static string Root => Directory.GetParent(Application.dataPath).FullName;
        static string Tag => Environment.GetEnvironmentVariable("PSX_FL_TAG") ?? (LineModel.ForkLinesOn ? "on" : "off");

        /// <summary>One place row for the shots: the eye rides <paramref name="eyeEdge"/> into the node.</summary>
        static string Row(CityMap map, string id, int node, int eyeEdge, string kind, float half = 36f)
        {
            var e = map.edges[eyeEdge]; var p = map.nodes[node];
            float s = e.b == node ? e.length : 0f; int dir = e.b == node ? 1 : -1;
            return string.Format(Inv, "{0}\t{1:0.00}\t{2:0.00}\t{3}\t{4:0.0}\t{5}\t{6:0}\t\t{7}\n", id, p.x, p.y, eyeEdge, s, dir, half, kind);
        }

        /// <summary>The edge a driver comes along into a node's fork or merge: the one-way arm that ARRIVES (a
        /// merge: the arriving link / the narrower one); -1 when the node has no arriving one-way arm.</summary>
        static int EyeEdge(CityMap map, int node)
        {
            int best = -1; float bestKey = float.MaxValue;
            foreach (int ei in map.nodeEdges[node])
            {
                var e = map.edges[ei];
                bool arrives = e.oneway ? e.b == node : true;
                if (!arrives || e.a == e.b) continue;
                float key = (e.oneway ? 0f : 1000f) + (e.link ? 0f : 100f) + e.width;
                // a fork has one arriving arm; a merge two: the link, then the narrower
                if (key < bestKey) { bestKey = key; best = ei; }
            }
            return best;
        }

        public static void RunProbe()
        {
            int code = 0;
            var sb = new StringBuilder();
            try
            {
                var map = CityMap.Get();
                var trims = CityMeshes.NodeTrims(map);
                var tsv = new StringBuilder("id\tx\tz\tedge\ts\tdir\thalf\tviews\tkind\n");
                var la = new List<LineModel.LineAt>();
                foreach (var tok in (Environment.GetEnvironmentVariable("PSX_FL_NODES") ?? "").Split(','))
                {
                    if (!int.TryParse(tok.Trim(), out int n) || n < 0 || n >= map.nodes.Length) continue;
                    int eye = EyeEdge(map, n);
                    if (eye >= 0) tsv.Append(Row(map, "n" + n, n, eye, "probe"));
                    Dump(map, trims, n, sb, la);
                }
                string list = Path.Combine(Root, "forklines_probe.tsv");
                File.WriteAllText(list, tsv.ToString());
                File.WriteAllText(Path.Combine(Root, "forklines_probe.txt"), sb.ToString());
                Shoot(list);
            }
            catch (Exception ex) { sb.Append("FAILED: " + ex + "\n"); code = 1; Debug.LogError("[ForkLines] " + ex); }
            File.WriteAllText(Path.Combine(Root, "forklines_probe.txt"), sb.ToString());
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }

        static string KindName(byte k) => k == LineModel.KEdgeP ? "EDGE+" : k == LineModel.KEdgeM ? "EDGE-" : k == LineModel.KYellow ? "YEL" : k == LineModel.KYellowDash ? "YELdash" : k == LineModel.KWhiteDash ? "WHTdash" : "k" + k;

        /// <summary>What the model paints round one node: zone, arms, each arm's layout, eases, marks and its lines
        /// every 6 m for 96 m away from the node (lateral + = left of a->b).</summary>
        static void Dump(CityMap map, CityMeshes.Trims trims, int n, StringBuilder sb, List<LineModel.LineAt> la)
        {
            var np = map.nodes[n];
            sb.AppendLine($"=== node {n} ({np.x:0.0}, {np.y:0.0}) deg {map.nodeEdges[n].Count} patch {trims.patch[n]} mitre {trims.mitre[n]} through e{trims.throughA[n]}/e{trims.throughB[n]} forklines {LineModel.ForkLinesOn}");
            foreach (var z in CityMeshes.Zones)
                if (z.node == n)
                    sb.AppendLine($"  ZONE {(z.merge ? "merge" : "diverge")} style {z.style} k {z.k} branch e{z.branch} host e{z.host} other e{z.other} side {z.side}/{z.sideOther} D(nose) {z.D:0.0} wN {z.wN:0.00} target {z.target:0.0} lReq {z.lReq:0.0} lt {z.lt:0.0} xf {z.xf:0.0} avail {z.avail:0.0} bay {z.bay} loop {z.loop} clamp {z.clamp} cut e{z.cutEdge}@{z.sCut:0.0}");
            foreach (int ei in map.nodeEdges[n])
            {
                var e = map.edges[ei];
                bool fromA = e.a == n;
                var lay = LineModel.LayoutOf(e);
                sb.Append($"  e{ei} '{e.name}' {RoadProfiles.All[e.profile].key} {(e.oneway ? (fromA ? "LEAVES" : "ARRIVES") : "two-way")} link {e.link} lanes {e.lanes} len {e.length:0.0} trim {trims.TrimAt(e, n):0.0} off {e.lmOff:+0.00;-0.00} plus {e.lmPlus:0.00} minus {e.lmMinus:0.00} layout:");
                for (int k = 0; k < lay.m.Length; k++) sb.Append($" [{k}]{KindName(lay.kind[k])}@{e.lmPlus - lay.m[k]:+0.00;-0.00}");
                sb.AppendLine();
                if (e.lmEase != null)
                    foreach (var z in e.lmEase)
                        sb.AppendLine($"    ease side {z.side} from {(z.fromA ? "a" : "b")} dw {z.dw:0.00} len {z.len:0.0} d0 {z.d0:0.0}{(z.shift ? " SHIFT" : "")}{(z.relay ? " RELAY" : "")}{(z.aux ? $" AUX arm {z.auxArm} D {z.auxD:0.0} wN {z.auxWN:0.00} w {z.auxW:0.00} ls {z.auxLs:0.0} xf {z.auxXF:0.0} lt {z.auxLt:0.0} zone {z.auxZone}" : "")}{(z.centreOnly ? " CENTREONLY" : "")}{(z.widen ? " WIDEN" : "")}{(z.coin ? " COIN" : "")}{(z.twoRole != 0 ? " TWO" + z.twoRole : "")} partner {(z.partner == null ? "-" : string.Join(",", z.partner.Select(v => float.IsNaN(v) ? "x" : v.ToString("+0.00;-0.00", Inv))))}");
                var marks = CityMeshes.MarksOf(ei);
                if (marks != null)
                    foreach (var m in marks)
                        sb.AppendLine($"    mark {CityMeshes.MarkNames[Mathf.Min(m.style, CityMeshes.MarkNames.Length - 1)]}({m.style}) s {m.s0:0.0}-{m.s1:0.0} k {m.k} side {m.side} sideH {m.sideH} zone {m.zone} '{m.what}'");
                for (float d = 0f; d <= Mathf.Min(96f, e.length) + 0.01f; d += 6f)
                {
                    float s = fromA ? Mathf.Min(d, e.length) : Mathf.Max(0f, e.length - d);
                    LineModel.Extents(e, s, out float eM, out float eP);
                    LineModel.LinesAt(e, s, la);
                    sb.Append($"    d {d,4:0} s {s,6:0.0} ext -{eM:0.00}/+{eP:0.00} |");
                    foreach (var l in la) sb.Append($" [{l.k}]{KindName(lay.kind[l.k])}@{l.lat:+0.00;-0.00}");
                    sb.AppendLine();
                }
            }
        }

        static void Shoot(string list)
        {
            string lgDir = Path.Combine(Root, "Screenshots", "City", "linegate");
            string outDir = Path.Combine(Root, "Screenshots", "City", "forklines");
            Directory.CreateDirectory(outDir);
            if (Directory.Exists(lgDir)) foreach (var f in Directory.GetFiles(lgDir, "*.png")) File.Delete(f);
            Environment.SetEnvironmentVariable("PSX_LG_SHOTS", list);
            Environment.SetEnvironmentVariable("PSX_LG_NOBLD", "1");
            Environment.SetEnvironmentVariable("PSX_LG_DRIVE1080", "1");
            Environment.SetEnvironmentVariable("PSX_LG_BACK", "60");
            CityAudit.RunLineGateShots();
            int n = 0;
            foreach (var f in Directory.GetFiles(lgDir, "*.png"))
            {
                string to = Path.Combine(outDir, Path.GetFileNameWithoutExtension(f) + "_" + Tag + ".png");
                if (File.Exists(to)) File.Delete(to);
                File.Move(f, to); n++;
            }
            Debug.Log($"[ForkLines] {n} frames ({Tag}) in {outDir}; forklines {LineModel.ForkLinesOn}");
        }

        public static void RunShots()
        {
            int code = 0;
            try
            {
                string places = Environment.GetEnvironmentVariable("PSX_FL_PLACES") ?? Path.Combine(Root, "forklines_places.tsv");
                Shoot(places);
            }
            catch (Exception ex) { code = 1; Debug.LogError("[ForkLines] " + ex); }
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }
    }
}
