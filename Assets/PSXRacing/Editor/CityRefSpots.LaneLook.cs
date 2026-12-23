using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using PSXRacing.City;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// LANES-4 (12-21): the driver's seat as the PC shows it, one switch state a run (PSX_CITY_SURVEYLANES is read at parse).
    /// Charlotte.unity open, noon, the HD tier, mesh trees, occlusion, the film grade (PCLook), no car, no HUD. The eye stands
    /// 1.15 m over the road in the RIGHT-HAND lane of the road as it is drawn in that run, "back" metres before the place.
    ///   -executeMethod PSXRacing.EditorTools.CityRefSpots.RunLaneLook  (no -nographics, -buildTarget StandaloneWindows64)
    ///   PSX_PROFILE=PC PSX_HD=1 PSX_TEX=enhanced; PSX_LN_DIR, PSX_LN_TAG, PSX_LN_PLACES (id x z r back) as RunSurveyLaneShots
    /// </summary>
    public static partial class CityRefSpots
    {
        public static void RunLaneLook()
        {
            int code = 0; var inv = CultureInfo.InvariantCulture; var log = new StringBuilder();
            string dir = Environment.GetEnvironmentVariable("PSX_LN_DIR") ?? "ln", tag = Environment.GetEnvironmentVariable("PSX_LN_TAG") ?? "run";
            string places = Environment.GetEnvironmentVariable("PSX_LN_PLACES");
            Directory.CreateDirectory(dir);
            try
            {
                var def = TrackCatalog.At(TrackCatalog.IndexOf("Charlotte"));
                if (def.id != "Charlotte" || !PSXScreenshotTool.Open(def, out var cam, out var player)) throw new Exception("Charlotte.unity did not open");
                var world = UnityEngine.Object.FindAnyObjectByType<CityWorld>(); var map = CityMap.Get();
                if (world == null || map == null) throw new Exception("no CityWorld / city data");
                TimeOfDay.Apply(TimeOfDay.Noon, NightLookShots.FindSun());
                player.SetActive(false);
                foreach (var c in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)) if (c.renderMode != RenderMode.WorldSpace) c.enabled = false;
                cam.fieldOfView = 60f; cam.nearClipPlane = Mathf.Min(cam.nearClipPlane, 0.2f);
                log.AppendLine($"LANE LOOK tag {tag}: SURVEYLANES {(CityMeshes.SurveyLanesOn ? "ON" : "OFF")}, planned {CityMeshes.SlPlanned} edges, sides {CityMeshes.SlSides}");
                bool first = true;
                foreach (var ln in File.ReadAllLines(places))
                {
                    var q = ln.Split('\t'); if (q.Length < 4 || q[0] == "id") continue;
                    var p = new Vector2(float.Parse(q[1], inv), float.Parse(q[2], inv)); float backM = q.Length > 4 ? float.Parse(q[4], inv) : 25f;
                    if (!LaneLookEye(map, p, backM, out var eye, out var look, out string note)) { log.AppendLine(q[0] + ": no road"); continue; }
                    cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye));
                    world.EnsureRing(eye, 2);
                    if (first) { if (!PCLook.On(log)) log.AppendLine("  NOT THE PC PICTURE: read the line above"); first = false; }
                    PCLook.Trees(cam, world, eye, 2);
                    var tex = PCLook.Shot(cam, 1916, 1027);
                    File.WriteAllBytes(Path.Combine(dir, q[0] + "_" + tag + "_hd.png"), tex.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(tex);
                    // from above, north up, half height r * 1.05 (the frame the aerial crops were cut to): the trees left out, they hide the road
                    float rTop = float.Parse(q[3], inv); int mask = cam.cullingMask; float fov = cam.fieldOfView;
                    cam.orthographic = true; cam.orthographicSize = rTop * 1.05f; cam.cullingMask = mask & ~(1 << CityTrees.FoliageLayer);
                    cam.transform.SetPositionAndRotation(new Vector3(p.x, look.y + 120f, p.y), Quaternion.Euler(90f, 0f, 0f));
                    world.EnsureRing(new Vector3(p.x, 0f, p.y), 1);
                    tex = PCLook.Shot(cam, 1916, 1078);
                    File.WriteAllBytes(Path.Combine(dir, q[0] + "_" + tag + "_hdtop.png"), tex.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(tex);
                    cam.orthographic = false; cam.fieldOfView = fov; cam.cullingMask = mask;
                    log.AppendLine(q[0] + "\t" + note);
                    File.WriteAllText(Path.Combine(dir, "look_report_" + tag + ".txt"), log.ToString());
                }
            }
            catch (Exception ex) { log.AppendLine("FAILED " + ex); code = 1; }
            File.WriteAllText(Path.Combine(dir, "look_report_" + tag + ".txt"), log.ToString());
            Debug.Log("[LaneLook]\n" + log);
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }

        /// <summary>The driver's eye <paramref name="backM"/> before the road point nearest <paramref name="p"/> (negative: driving
        /// the other way), back through plain joints, in the right-hand lane as this run draws it.</summary>
        public static bool LaneLookEye(CityMap map, Vector2 p, float backM, out Vector3 eye, out Vector3 look, out string note)
        {
            eye = look = default; note = null;
            if (!map.NearestRoadPoint(p, 60f, true, out int ei, out float s, out _)) return false;
            var e = map.edges[ei]; float dirS = backM >= 0f || e.oneway ? 1f : -1f;
            float left = Mathf.Abs(backM); var ce = e; float cs = s, cd = dirS;
            for (int guard = 0; guard < 12; guard++)
            {
                float room = cd > 0f ? cs : ce.length - cs;
                if (room >= left) { cs -= cd * left; break; }
                int nd = cd > 0f ? ce.a : ce.b; int pick = -1; float best = 0.7f; var tIn = ce.TangentAt(cd > 0f ? 0f : ce.length) * cd;
                foreach (int oi in map.nodeEdges[nd])
                {
                    var o = map.edges[oi]; if (oi == ce.index || o.a == o.b || o.link != ce.link || (o.oneway && o.b != nd)) continue;
                    var tO = o.b == nd ? o.TangentAt(o.length) : -o.TangentAt(0f); float d = Vector2.Dot(tO, tIn); if (d > best) { best = d; pick = oi; }
                }
                if (pick < 0) { cs = cd > 0f ? 0.5f : ce.length - 0.5f; break; }
                left -= room; ce = map.edges[pick]; cd = ce.b == nd ? 1f : -1f; cs = cd > 0f ? ce.length : 0f;
            }
            var tan = ce.TangentAt(cs) * cd; var right = new Vector2(tan.y, -tan.x);
            float outer = 0.5f * (Mathf.Max(1, ce.lanes) - 1) * RoadProfiles.LaneM, outerE = 0.5f * (Mathf.Max(1, e.lanes) - 1) * RoadProfiles.LaneM;   // the right-hand lane's middle
            var lp = LineModel.LanePoint(ce, cs) + right * outer;
            eye = new Vector3(lp.x, ce.YAt(cs) + 1.15f, lp.y);
            var tE = e.TangentAt(s) * dirS; var ahead = LineModel.LanePoint(e, s) + new Vector2(tE.y, -tE.x) * Mathf.Min(outer, outerE);
            look = new Vector3(ahead.x, e.YAt(s) + 0.75f, ahead.y);
            if ((look - eye).sqrMagnitude < 16f) look = eye + new Vector3(tan.x, -0.02f, tan.y) * 20f;
            LineModel.Extents(ce, cs, out float eM, out float eP); float lc = LineModel.LaneCentre(ce, cs);
            note = string.Format(CultureInfo.InvariantCulture, "e{0} '{1}' {2} lanes {3} at s {4:0.0}: pavement {5:0.00} m, the right edge {6:0.00} m right of the eye",
                ce.index, ce.name, RoadProfiles.All[ce.profile].key, ce.lanes, cs, eP + eM, (cd > 0f ? eM + lc : eP - lc) - outer);
            return true;
        }
    }
}
