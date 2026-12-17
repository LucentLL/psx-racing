using System;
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
            foreach (var e in v.eyes)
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
