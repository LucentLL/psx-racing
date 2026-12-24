using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using PSXRacing.City;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// DRIVES-1221 round 4, THE PICTURES: a car turning INTO a driveway or a lot, from the chase camera and the driver's eye,
    /// and a lot's edge from half a metre ("Razor thin asphalt that you can see under"), OLD (switch off: today's game) and
    /// NEW (on) from the same camera, in the real Charlotte scene with the PC's HD tier (PCLook; SP/fleet56/PC_LOOK.md).
    ///   -executeMethod PSXRacing.EditorTools.SurveyLotPics.Run   -buildTarget StandaloneWindows64, no -nographics
    ///   PSX_PROFILE=PC PSX_HD=1 PSX_CAR_HD=1 PSX_TEX=enhanced PSX_PC_CONTENT=1 PSX_TILECACHE=0
    ///   PSX_SL_DIR (out), PSX_SL_PLACES (places.tsv)
    /// Writes &lt;place&gt;_&lt;turnin|driver|mouth|edge05|top&gt;_&lt;old|new&gt;.png and pics_report.txt (the tier line first: a run
    /// whose line says NOT THE PC PICTURE is not evidence).
    /// </summary>
    public static class SurveyLotPics
    {
        static readonly CultureInfo inv = CultureInfo.InvariantCulture;
        const int W = 1920, H = 1080;
        static StringBuilder log; static string dir;
        struct Pose { public string name; public Vector3 eye; public Quaternion rot; public float fov; public bool car; public Vector3 carAt; public Quaternion carRot; }

        public static void Run()
        {
            log = new StringBuilder("SURVEY LOT PICTURES " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\n"); int code = 0;
            dir = Environment.GetEnvironmentVariable("PSX_SL_DIR") ?? "slp"; Directory.CreateDirectory(dir);
            try
            {
                if (CityMeshes.SurveyLotsOn) CityMeshes.SurveyLotsOn = false;
                var def = TrackCatalog.At(TrackCatalog.IndexOf("Charlotte"));
                if (def.id != "Charlotte" || !PSXScreenshotTool.Open(def, out Camera cam, out GameObject player)) throw new Exception("Charlotte did not open");
                foreach (var cv in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude)) cv.enabled = false;
                var world = UnityEngine.Object.FindAnyObjectByType<CityWorld>(); var map = CityMap.Get();
                typeof(CityWorld).GetMethod("OnEnable", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?.Invoke(world, null);
                var car = player.GetComponent<CarController>(); var chase = cam.GetComponent<ChaseCamera>() ?? UnityEngine.Object.FindAnyObjectByType<ChaseCamera>();
                CarLights.OccAsync = false; CarLights.ToolOccSnap = true; cam.farClipPlane = Mathf.Max(cam.farClipPlane, 1500f);
                RaceHandoff.CalendarDay = 200; RaceHandoff.WeatherOverride = (int)Weather.Clear; TimeOfDay.Apply(TimeOfDay.Noon, NightLookShots.FindSun());
                CityMeshes.SetSurveyLotsForTools(map, true); var trims = CityMeshes.ComputeTrims(map);
                var poses = new List<(string id, Vector3 c, List<Pose> p)>(); bool look = false;
                foreach (bool on in new[] { true, false })
                {
                    CityMeshes.SetSurveyLotsForTools(map, on); world.DropAll();
                    int n = 0;
                    foreach (var ln in File.ReadAllLines(Environment.GetEnvironmentVariable("PSX_SL_PLACES")))
                    {
                        var q = ln.Split('\t'); if (q.Length < 11 || q[0] == "id") continue;
                        var lk = new Vector2(float.Parse(q[7], inv), float.Parse(q[8], inv));
                        if (on)
                        {
                            var d = SurveyLotSuite.NearestMouth(map, trims, lk, 60f, out int mi); if (d == null) { log.AppendLine(q[0] + ": no survey mouth within 60 m"); poses.Add((q[0], default, new List<Pose>())); continue; }
                            world.EnsureRing(new Vector3(d.foot.x, 0f, d.foot.y), 2); Physics.SyncTransforms();
                            poses.Add((q[0], new Vector3(d.foot.x, 0f, d.foot.y), PosesOf(map, d, mi, player, chase)));
                        }
                        var pl = poses[n++]; if (pl.p.Count == 0) continue;
                        world.EnsureRing(pl.c, 2); Physics.SyncTransforms();
                        if (!look) { look = true; if (!PCLook.On(log)) log.AppendLine("*** NOT THE PC PICTURE: these frames are not evidence"); }
                        foreach (var p in pl.p)
                        {
                            foreach (var r in player.GetComponentsInChildren<Renderer>(true)) r.enabled = p.car;
                            // the car stands on what each state's ground is there
                            var at = p.carAt; if (Physics.Raycast(at + Vector3.up * 6f, Vector3.down, out var hit, 14f)) at.y = hit.point.y; car.TeleportTo(at + Vector3.up * 0.40f, p.carRot);
                            cam.fieldOfView = p.fov; cam.transform.SetPositionAndRotation(p.eye, p.rot);
                            var gl = UnityEngine.Object.FindAnyObjectByType<PSXGlobals>(); if (gl != null) gl.Apply();
                            PCLook.Trees(cam, world, pl.c, 2);
                            var tex = PCLook.Shot(cam, W, H); File.WriteAllBytes(Path.Combine(dir, pl.id + "_" + p.name + "_" + (on ? "new" : "old") + ".png"), tex.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(tex);
                        }
                        log.AppendLine(string.Format(inv, "{0} {1}: {2} pictures, HD live on {3} materials", pl.id, on ? "NEW" : "OLD", pl.p.Count, TextureHD.Applied));
                        world.DropAll(); File.WriteAllText(Path.Combine(dir, "pics_report.txt"), log.ToString());
                    }
                }
                log.AppendLine("PICTURES OK");
            }
            catch (Exception ex) { log.AppendLine("PICTURES FAILED " + ex); Debug.LogException(ex); code = 1; }
            File.WriteAllText(Path.Combine(dir, "pics_report.txt"), log.ToString()); Debug.Log("[SLPICS]\n" + log);
            // one Unity run for the machine: PSX_SLP_THEN names the suite's steps that follow in the same session ("id": identity, drive)
            string then = Environment.GetEnvironmentVariable("PSX_SLP_THEN"); if (!string.IsNullOrEmpty(then)) { Environment.SetEnvironmentVariable("PSX_SLS_STEPS", then); CityMeshes.SurveyLotsOn = false; SurveyLotSuite.Run(); return; }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static List<Pose> PosesOf(CityMap map, CityHouses.Driveway d, int mi, GameObject player, ChaseCamera chase)
        {
            var e = map.edges[d.edge]; var L = new List<Pose>(); float yR = e.YAt(d.s); var tr = new Vector2(-d.nrm.y, d.nrm.x); float inLane = Mathf.Min(1.8f, e.HalfMax * 0.5f);
            Vector3 G(Vector2 p, float up) => new Vector3(p.x, SurveyLotSuite.Ground(p, yR) + up, p.y);
            Vector3 D3(Vector2 v) => new Vector3(v.x, 0f, v.y).normalized;
            // half way round the turn: the front wheels on the mouth's edge
            var c0 = d.foot - d.nrm * inLane - tr * 7f + d.nrm * 7f; float a = 48f * Mathf.Deg2Rad; var at = c0 - d.nrm * 7f * Mathf.Cos(a) + tr * 7f * Mathf.Sin(a); var hd = tr * Mathf.Cos(a) + d.nrm * Mathf.Sin(a);
            var carP = G(at, 0f); var carR = Quaternion.LookRotation(D3(hd));
            player.transform.SetPositionAndRotation(carP + Vector3.up * 0.4f, carR); Vector3 ce; Quaternion cr; float cf;
            try { Enum.TryParse("Chase", true, out ChaseCamera.View view); ChaseCamera.SteadyPose(view, W / (float)H, 0f, chase != null ? chase.speedFullMps : 50f, player.transform, ChaseCamera.FrameOf(player), ChaseCamera.LiveDials(), out ce, out cr, out cf, out _); }
            catch (Exception) { ce = carP - D3(hd) * 6.5f + Vector3.up * 2.3f; cr = Quaternion.LookRotation(carP + D3(hd) * 12f + Vector3.up * 0.8f - ce); cf = 60f; }
            L.Add(new Pose { name = "turnin", eye = ce, rot = cr, fov = cf, car = true, carAt = carP, carRot = carR });
            // the driver's eye at the same moment, looking into the mouth
            var eye = G(at - new Vector2(-hd.y, hd.x) * -0.35f, 1.15f); var into = G(d.foot + d.nrm * 9f, 0.5f);
            L.Add(new Pose { name = "driver", eye = eye, rot = Quaternion.LookRotation(into - eye), fov = 62f, carAt = carP, carRot = carR });
            // across the mouth from the gutter, half a metre up: the step, the lip, the edges
            var side = G(d.foot - d.nrm * 0.6f - tr * (0.5f * Vector2.Distance(d.quad[0], d.quad[1]) + 3.2f), 0.5f); var over = G(d.foot + d.nrm * 2.2f + tr * 1f, 0f);
            L.Add(new Pose { name = "mouth", eye = side, rot = Quaternion.LookRotation(over - side), fov = 55f, carAt = carP, carRot = carR });
            // the paving's edge from half a metre, standing on the land 2.5 m outside it, the longest side clear of every street
            var ring = map.lots[CityMeshes.SurveyMouthForTools(mi).poly].ring; float best = 0f; Vector2 bp = default, bo = default, bd = default;
            for (int i = 0; i < ring.Length; i++)
            {
                var p0 = ring[i]; var p1 = ring[(i + 1) % ring.Length]; var dd = p1 - p0; var m = 0.5f * (p0 + p1); if (dd.magnitude <= best || map.NearestRoadPoint(m, 9f, false, out _, out _, out _)) continue;
                var o = new Vector2(dd.y, -dd.x).normalized; if (SurveyLotSuite.InRing(ring, m + o)) o = -o; if (!map.FootprintClear(m + o * 2.5f, 1.5f)) continue; best = dd.magnitude; bp = m; bo = o; bd = dd.normalized;
            }
            if (best > 2f) { var ep = G(bp + bo * 2.5f - bd * 2f, 0.5f); var tg = G(bp + bd * 1.5f, 0.05f); L.Add(new Pose { name = "edge05", eye = ep, rot = Quaternion.LookRotation(tg - ep), fov = 55f, carAt = carP, carRot = carR }); }
            // from above and behind: the lot against the map's own paving (one tone)
            var hi = G(d.foot - d.nrm * 16f, 13f); L.Add(new Pose { name = "over", eye = hi, rot = Quaternion.LookRotation(G(d.foot + d.nrm * 14f, 0f) - hi), fov = 60f, carAt = carP, carRot = carR });
            return L;
        }
    }
}
