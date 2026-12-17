using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ALIGN-1217 job: for each venue in PSX_ALIGN_IDS, the frames of the scene as it stands (OLD, when
    /// PSX_ALIGN_OLD=1), then the stage built again (unless PSX_ALIGN_BUILD=0), the stage lab's own audits on it, and the
    /// same frames (NEW). The eyes are in the file PSX_ALIGN_SPOTS (tools/roads/align_spots.mjs):
    ///   "drive"  a station of the scene's own TrackPath, a direction and a side: the driver's eye in his lane there, so OLD
    ///            and NEW stand at the same place on each one's own road;
    ///   "world"  a fixed eye and target.
    /// Needs PSX_PC_CONTENT=1 for the mesh forest. Writes PSXRacing_align1217.txt and Screenshots\psx_al_(venue)_(name)_(OLD|NEW).png.
    ///   -executeMethod PSXRacing.EditorTools.Align1217Shots.Run
    /// </summary>
    public static class Align1217Shots
    {
        [Serializable] class Eye { public string name, mode; public int wp, dir; public float back, ahead, fov; public float[] eye, look; }
        [Serializable] class Venue { public string id; public Eye[] eyes; }
        [Serializable] class Spots { public Venue[] venues; }

        public static void Run()
        {
            string root = Path.GetDirectoryName(Application.dataPath), rep = Path.Combine(root, "PSXRacing_align1217.txt");
            var sb = new StringBuilder();
            void Say(string s) { sb.AppendLine(s); Debug.Log("[Align1217] " + s); File.WriteAllText(rep, sb.ToString()); }
            string Env(string k) => Environment.GetEnvironmentVariable(k) ?? "";
            try
            {
                var spots = JsonUtility.FromJson<Spots>(File.ReadAllText(Env("PSX_ALIGN_SPOTS")));
                foreach (var raw in Env("PSX_ALIGN_IDS").Split(','))
                {
                    string id = raw.Trim();
                    TrackCatalog.TrackDef def = null;
                    foreach (var d in TrackCatalog.Scened) if (d.id == id) def = d;
                    Venue v = null;
                    foreach (var q in spots.venues) if (q.id == id) v = q;
                    if (v == null) v = new Venue { id = id, eyes = new Eye[0] };
                    string auto = Path.Combine(root, "PSXRacing_autospots_" + id + ".txt");
                    if (def == null) { Say("no venue " + id); continue; }
                    Say($"=== {id} {DateTime.Now:HH:mm:ss}");
                    if (Env("PSX_ALIGN_OLD") == "1" && v != null) Frames(def, v, "OLD", Say);
                    string path = "Assets/PSXRacing/Scenes/" + id + ".unity";
                    if (Env("PSX_ALIGN_BUILD") != "0")
                    {
                        typeof(PSXRacingBuilder).GetMethod("ConfigureTextureImporters", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)?.Invoke(null, null);
                        PSXRacingBuilder.LabBundleReset();
                        path = PSXRacingBuilder.BuildOneForLab(def);
                        UnityEditor.AssetDatabase.SaveAssets();
                        string blog = Path.Combine(root, "PSXRacing_lab_build_log.txt");
                        if (File.Exists(blog))
                        {
                            File.Copy(blog, Path.Combine(root, "PSXRacing_lab_build_log_" + id + ".txt"), true);
                            foreach (var l in File.ReadAllLines(blog)) if (l.Contains("ide road") || l.Contains("roadside plan")) Say("  " + l.Trim());
                        }
                        Say($"built {DateTime.Now:HH:mm:ss}");
                        // the OLD build names the places the stage-1217 rules change; both builds are then shot there
                        if (Env("PSX_ALIGN_TAG") == "OLD") { File.WriteAllLines(auto, PSXRacingBuilder.PlaceSpots1217()); foreach (var l in File.ReadAllLines(auto)) Say("  place " + l); }
                    }
                    if (v != null) Frames(def, v, Env("PSX_ALIGN_TAG") == "" ? "NEW" : Env("PSX_ALIGN_TAG"), Say);
                    // cross-sections at waypoints (StageLab's own): PSX_ALIGN_WP=BlowingRock:604L;1999R
                    foreach (var grp in Env("PSX_ALIGN_WP").Split(','))
                        if (grp.StartsWith(id + ":"))
                            foreach (var w in grp.Substring(id.Length + 1).Split(';'))
                                Say((string)typeof(StageLab).GetMethod("Section", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static).Invoke(null, new object[] { path, w }));
                    if (Env("PSX_ALIGN_AUDIT") == "0") continue;
                    Say(LifeSimSelfTest.LabRoadside(def, path));
                    Say(TrackObstacleAudit.AuditForLab(def, path));
                    var t = new StringBuilder(); TerrainAudit.AuditOne(def, t); Say(t.ToString());
                    Say(LaneAudit.AuditForLab(def, path));
                    Say(PlantSolidAudit.AuditForLab(def, path));
                    Say($"audited {DateTime.Now:HH:mm:ss}");
                }
            }
            catch (Exception e) { Say("THREW " + e); }
            Say("DONE " + DateTime.Now.ToString("HH:mm:ss"));
        }

        static void Frames(TrackCatalog.TrackDef def, Venue v, string tag, Action<string> say)
        {
            if (!PSXScreenshotTool.Open(def, out var cam, out _)) { say("no scene " + def.id); return; }
            var sun = GameObject.Find("Sun")?.GetComponent<Light>();
            int noon = 0;
            for (int h = 0; h < TimeOfDay.Count; h++) if (TimeOfDay.At(h).name.ToLower() == "noon") noon = h;
            if (sun != null) TimeOfDay.Apply(noon, sun);
            var tp = UnityEngine.Object.FindFirstObjectByType<TrackPath>();
            var mf = UnityEngine.Object.FindFirstObjectByType<MeshForest>();
            float keep = cam.fieldOfView; int n = 0;
            var eyes = new List<Eye>(v.eyes);
            string auto = Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_autospots_" + def.id + ".txt");
            if (File.Exists(auto))
                foreach (var l in File.ReadAllLines(auto))
                {
                    var q = l.Split(' '); if (q.Length < 4) continue;
                    eyes.Add(new Eye { name = q[0], mode = "side", wp = int.Parse(q[1]), dir = int.Parse(q[2]), back = float.Parse(q[3], System.Globalization.CultureInfo.InvariantCulture), fov = 58f });
                }
            foreach (var e in eyes)
            {
                Vector3 at, look;
                if (e.mode == "drive")
                {
                    int dir = e.dir == 0 ? 1 : e.dir, i = Wrap(tp, e.wp - dir * Mathf.RoundToInt(e.back / tp.spacing)), j = Wrap(tp, i + dir * Mathf.Max(2, Mathf.RoundToInt(e.ahead / tp.spacing)));
                    Vector3 a = tp.GetPoint(i), b = tp.GetPoint(Wrap(tp, i + dir * 2)), fwd = b - a; fwd.y = 0f; fwd.Normalize();
                    Vector3 right = Vector3.Cross(Vector3.up, fwd);
                    at = a + right * (tp.roadWidth * 0.25f) + Vector3.up * 1.45f;
                    look = tp.GetPoint(j) + right * (tp.roadWidth * 0.25f) + Vector3.up * 0.7f;
                }
                else if (e.mode == "side")
                {
                    // the driver's eye in his lane, looking at the roadside at wp on side dir
                    int i = Wrap(tp, e.wp - Mathf.RoundToInt(e.back / tp.spacing)), j = Wrap(tp, e.wp);
                    Vector3 f0 = tp.GetPoint(Wrap(tp, i + 2)) - tp.GetPoint(i), f1 = tp.GetPoint(Wrap(tp, j + 1)) - tp.GetPoint(Wrap(tp, j - 1)); f0.y = f1.y = 0f;
                    Vector3 r0 = Vector3.Cross(Vector3.up, f0.normalized), r1 = Vector3.Cross(Vector3.up, f1.normalized);
                    at = tp.GetPoint(i) + r0 * (tp.roadWidth * 0.25f) + Vector3.up * 1.45f;
                    look = tp.GetPoint(j) + r1 * (e.dir * (tp.roadWidth * 0.5f + 1.5f)) + Vector3.up * 0.9f;
                }
                else { at = new Vector3(e.eye[0], e.eye[1], e.eye[2]); look = new Vector3(e.look[0], e.look[1], e.look[2]); }
                cam.fieldOfView = e.fov > 1f ? e.fov : 55f;
                var rot = Quaternion.LookRotation(look - at);
                cam.transform.SetPositionAndRotation(at, rot);
                // the views from above are of the junction itself: without the forest
                bool bare = e.name.StartsWith("up_");
                var forest = bare ? GameObject.Find("Track/Forest") : null;
                if (forest != null) forest.SetActive(false);
                if (mf != null && !bare) mf.DrawNow(cam);
                PSXScreenshotTool.Shot(cam, "al_" + def.id + "_" + e.name + "_" + tag, at, rot);
                if (forest != null) forest.SetActive(true);
                n++;
            }
            cam.fieldOfView = keep;
            say($"{tag} {n} frames of {def.id} {DateTime.Now:HH:mm:ss}");
        }

        static int Wrap(TrackPath tp, int i) => tp.pointToPoint ? Mathf.Clamp(i, 0, tp.Count - 1) : ((i % tp.Count) + tp.Count) % tp.Count;
    }
}

namespace PSXRacing.EditorTools
{
    public static partial class PSXRacingBuilder
    {
        /// <summary>Places the stage-1217 roadside rules change, out of the plan just built with those rules OFF, as lines
        /// "name waypoint side(-1/+1) metres-back": a grass-faced cut (Lake Lure: by the owner's slide 13, 2.0 km, and the
        /// tallest past 10.4 km), the hole between two rail runs on the straightest road, a fence inside a bend.</summary>
        internal static string[] PlaceSpots1217()
        {
            var o = new List<string>(); int n = stageWp.Count;
            float Bend(int i) { var a = stageWp[WrapIdx(i - 5, n)]; var b = stageWp[i]; var c = stageWp[WrapIdx(i + 5, n)]; return Mathf.Abs(Vector3.SignedAngle(new Vector3(b.x - a.x, 0, b.z - a.z), new Vector3(c.x - b.x, 0, c.z - b.z), Vector3.up)); }
            foreach (var (name, m0, m1) in new[] { ("grass13", 1600f, 2500f), ("grassBC", 10400f, 11600f) })
            {
                float best = 0f; int bi = -1; float bs = 0f;
                if (rsBankRuns != null)
                    foreach (var (run, side) in rsBankRuns)
                        if (LureGrassBank(run, side))
                            foreach (int i in run)
                                if (i * Spacing >= m0 && i * Spacing <= m1 && rsFaceH[SideIx(side)][i] > best) { best = rsFaceH[SideIx(side)][i]; bi = i; bs = side; }
                if (bi >= 0) o.Add($"{name} {bi} {(int)bs} 14");
            }
            if (rsWallRuns != null)
            {
                // the five straightest holes of 20-50 m between two runs on one side (a side road may now stand in one)
                var holes = new List<(float sc, int mid, float side)>();
                foreach (var a in rsWallRuns)
                    foreach (var b in rsWallRuns)
                    {
                        if (a.side != b.side || a.from == b.from) continue;
                        int gap = b.from - (a.from + a.len); if (gap < 5 || gap > 12) continue;
                        int mid = a.from + a.len + gap / 2; if (mid < 60 || mid > n - 40) continue;
                        holes.Add((Bend(mid) + Bend(WrapIdx(mid - 6, n)), mid, a.side));
                    }
                holes.Sort((x, y) => x.sc.CompareTo(y.sc));
                for (int k = 0; k < Mathf.Min(5, holes.Count); k++) o.Add($"rail{k + 1} {holes[k].mid} {(int)holes[k].side} 34");
            }
            float far = 0f; int fi = -1; float fs = 0f;
            foreach (var f in fencePlaces)
            {
                if (!StageCorridor(f.pos.x, f.pos.z, 30f, out RoadFoot ft) || ft.s0 < 60 || ft.s0 > n - 40) continue;
                float turn = Bend(ft.s0); if (!TightInside(stageWp, ft.s0, ft.side, out _)) turn *= 0.3f;
                if (turn > far && turn < 60f) { far = turn; fi = ft.s0; fs = ft.side; }
            }
            if (fi >= 0) o.Add($"fence {fi} {(int)fs} 18");
            return o.ToArray();
        }
    }
}
