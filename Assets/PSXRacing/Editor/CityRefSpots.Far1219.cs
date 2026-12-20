using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// FAR-1219 round 2: the owner's slide-4 tree (12-19, Charlotte, by the Brookshire Freeway's Beatties Ford Road exit
    /// sign). Finds where Beatties Ford Road meets the Brookshire Freeway, lists the city kit's forms planted round it, and
    /// photographs from a walker's eye the nearest tall poplar form and the nearest beech form (the kit as it stands).
    ///   -executeMethod PSXRacing.EditorTools.CityRefSpots.RunFar1219     Output: Screenshots/far1219/*.png, log.txt
    /// </summary>
    public static partial class CityRefSpots
    {
        public static void RunFar1219()
        {
            var log = new StringBuilder("FAR-1219 r2 " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\n");
            string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "far1219");
            Directory.CreateDirectory(dir);
            try
            {
                System.Environment.SetEnvironmentVariable("PSX_PC_CONTENT", "1");
                var def = TrackCatalog.At(TrackCatalog.IndexOf("Charlotte"));
                if (!PSXScreenshotTool.Open(def, out var cam, out var player)) throw new System.Exception("Charlotte did not open");
                var output = Object.FindAnyObjectByType<PSXCameraOutput>();
                if (output != null) output.height = TexShotHeight;
                TexturePrefs.Enhanced = true;
                var world = Object.FindAnyObjectByType<CityWorld>();
                var map = CityMap.Get();
                var sun = NightLookShots.FindSun();
                var dressing = Object.FindAnyObjectByType<SeasonDress>();
                CityMeshTrees.ModelsForCards = true;
                var mt = CityMeshTrees.EnsureFor(world);
                if (world == null || map == null || mt == null) throw new System.Exception("no city / mesh trees");
                // where Beatties Ford Road and the Brookshire Freeway cross
                var a = new List<Vector3>(); var b = new List<Vector3>();
                foreach (var e in map.edges)
                {
                    if (e.name == null) continue;
                    bool bf = e.name.IndexOf("Beatties Ford", System.StringComparison.OrdinalIgnoreCase) >= 0;
                    bool br = e.name.IndexOf("Brookshire", System.StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!bf && !br) continue;
                    for (float s = 0f; s <= e.length; s += 15f) { var q = e.PointAt(s); (bf ? a : b).Add(new Vector3(q.x, e.YAt(s), q.y)); }
                }
                Vector3 X = Vector3.zero; float best = 1e12f;
                foreach (var p in a) foreach (var q in b) { var d = p - q; d.y = 0f; if (d.sqrMagnitude < best) { best = d.sqrMagnitude; X = p; } }
                log.Append($"Beatties Ford x Brookshire: {a.Count} / {b.Count} samples, closest {Mathf.Sqrt(best):0} m apart at ({X.x:0}, {X.y:0}, {X.z:0}) {CityAudit.LatLon(X.x, X.z)}\n");
                world.EnsureRing(X, 3); mt.Flush();
                // the forms planted within 300 m
                var count = new SortedDictionary<string, int>();
                MeshForest.PoolPlant pop = default, bee = default; float dp = 1e12f, db = 1e12f;
                foreach (long key in mt.FittedKeys)
                {
                    var pl = mt.PlantsOf(key); if (pl == null) continue;
                    foreach (var p in pl)
                    {
                        var d = p.pos - X; d.y = 0f; float dd = d.sqrMagnitude;
                        if (dd > 300f * 300f) continue;
                        string n = mt.Kit.names[p.variant];
                        float h = p.scale * mt.Kit.variants[p.variant].height;
                        count[n] = count.TryGetValue(n, out int c) ? c + 1 : 1;
                        if (h > 10f && n.Contains("Poplar_skan") && !n.Contains("pine") && dd < dp) { dp = dd; pop = p; }
                        if (h > 8f && n.StartsWith("beech_tree") && dd < db) { db = dd; bee = p; }
                    }
                }
                log.Append("forms within 300 m:");
                foreach (var kv in count) log.Append($" {kv.Key} x{kv.Value};");
                log.Append("\n");
                void Shoot(string tag, MeshForest.PoolPlant p, float far)
                {
                    float h = p.scale * mt.Kit.variants[p.variant].height;
                    var away = X - p.pos; away.y = 0f; away = away.sqrMagnitude > 1f ? away.normalized : Vector3.forward;
                    var e2 = p.pos + away * far; e2.y = p.pos.y + 1.7f;
                    if (Physics.Raycast(e2 + Vector3.up * 300f, Vector3.down, out var gh, 600f)) e2.y = Mathf.Max(e2.y, gh.point.y + 1.7f);
                    var rot = Quaternion.LookRotation(p.pos + Vector3.up * h * 0.5f - e2);
                    RaceHandoff.CalendarDay = 0;
                    TimeOfDay.Apply(TimeOfDay.Noon, sun);
                    var globals = Object.FindAnyObjectByType<PSXGlobals>(); if (globals != null) globals.Apply();
                    SetDress(dressing, world, (int)Season.Summer);
                    mt.Flush();
                    cam.fieldOfView = 60f;
                    cam.transform.SetPositionAndRotation(e2, rot);
                    SunShadows.RenderFor(cam);
                    MeshForest.MeshTreesOn = true; mt.Forest.DrawNow(cam);
                    PSXScreenshotTool.ShotAs(cam, "far1219/" + tag, e2, rot);
                    log.Append($"{tag}: {mt.Kit.names[p.variant]} {h:0.0} m at ({p.pos.x:0}, {p.pos.z:0}), {Vector3.Distance(p.pos, X):0} m from the crossing; eye {far} m off\n");
                }
                if (dp < 1e12f) Shoot("poplar", pop, 9f); else log.Append("no poplar form within 300 m\n");
                if (db < 1e12f) Shoot("beech", bee, 9f); else log.Append("no beech form within 300 m\n");
            }
            catch (System.Exception ex) { log.Append("EXCEPTION " + ex + "\n"); }
            File.WriteAllText(Path.Combine(dir, "log.txt"), log.ToString());
        }
    }
}
