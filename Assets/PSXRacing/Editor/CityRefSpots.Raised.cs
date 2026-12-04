using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    public static partial class CityRefSpots
    {
        /// <summary>
        /// THE RAISED FRAMES (road kerbs 12-04): at PSX_RAISED_FRAMES = "id,x,z;..." a driver's-seat frame (edit
        /// mode, 1920x1080, noon; the eye 1.2 m over the nearest street 20 m short of the place, looking at it)
        /// and a top-down frame (40 m square, 1080x1080). Run once with PSX_CITY_RAISED=0 (tag before) and once
        /// without (after); PSX_RAISED_TAG names the files, PSX_RAISED_FRAMEDIR the folder.
        ///   -executeMethod PSXRacing.EditorTools.CityRefSpots.RunRaisedFrames
        /// </summary>
        public static void RunRaisedFrames()
        {
            int code = 0;
            var log = new StringBuilder();
            string dir = System.Environment.GetEnvironmentVariable("PSX_RAISED_FRAMEDIR") ?? Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "City", "raised");
            string tagEnv = System.Environment.GetEnvironmentVariable("PSX_RAISED_TAG");
            string tag = tagEnv ?? "both";
            bool keepOn = CityMeshes.RaisedOn;
            Directory.CreateDirectory(dir);
            var go = new GameObject("~cityRaisedFrames");
            try
            {
                var map = CityMap.Get();
                PSXRacingBuilder.EnsureCityTextures();
                Shader.SetGlobalFloat("_PSXFogNear", 300f);
                Shader.SetGlobalFloat("_PSXFogFar", FarM);
                Shader.SetGlobalColor("_PSXFogColor", new Color(0.72f, 0.78f, 0.86f));
                Shader.SetGlobalFloat("_PSXSnap", 0f);
                Shader.SetGlobalColor("_PSXAmbient", new Color(0.55f, 0.55f, 0.6f));
                Shader.SetGlobalVector("_PSXLightDir", new Vector4(-0.35f, 0.85f, -0.25f, 0f).normalized);
                Shader.SetGlobalColor("_PSXLightColor", new Color(0.9f, 0.87f, 0.8f));
                var world = go.AddComponent<CityWorld>();
                foreach (var item in (System.Environment.GetEnvironmentVariable("PSX_RAISED_FRAMES") ?? "").Split(';', '|'))
                {
                    var v = item.Split(',');
                    if (v.Length < 2) continue;
                    var ci = System.Globalization.CultureInfo.InvariantCulture;
                    Vector2 at;
                    if (v[1].StartsWith("e") && int.TryParse(v[1].Substring(1), out int eIdx))
                    {
                        // an edge's middle (or s metres along: e123,40)
                        var ee = map.edges[eIdx];
                        at = ee.PointAt(v.Length > 2 ? Mathf.Clamp(float.Parse(v[2], ci), 0f, ee.length) : 0.5f * ee.length);
                    }
                    else if (v[1].StartsWith("r:"))
                    {
                        // a race route's point d metres past its start: r:uptown:200
                        var rr = v[1].Split(':');
                        var route = System.Array.Find(map.routes ?? new CityMap.Route[0], q => q.id == rr[1]);
                        if (route == null) { log.AppendLine(v[0] + ": no route " + rr[1]); continue; }
                        float total = 0f; foreach (int ei0 in route.edges) total += map.edges[ei0].length;
                        float want = route.startM + float.Parse(rr[2], ci), acc = 0f;
                        if (total > 0f) want %= total;   // a loop: past its end is its start
                        log.AppendLine($"{v[0]}: route {rr[1]} {route.edges.Length} edges {total:0} m, start {route.startM:0}, want {want:0}");
                        at = new Vector2(float.NaN, 0f);
                        for (int k = 0; k < route.edges.Length; k++)
                        {
                            var ee = map.edges[route.edges[k]];
                            if (acc + ee.length >= want) { float sl = want - acc; at = ee.PointAt(route.dirs[k] >= 0 ? sl : ee.length - sl); break; }
                            acc += ee.length;
                        }
                        if (float.IsNaN(at.x)) { log.AppendLine(v[0] + ": route too short"); continue; }
                    }
                    else if (v[1].StartsWith("@"))
                    {
                        // a node two names meet at: @Name A+Name B
                        var names = v[1].Substring(1).Split('+');
                        at = new Vector2(float.NaN, 0f);
                        var hitA = new System.Collections.Generic.HashSet<int>();
                        foreach (var ee in map.edges) if (ee.name != null && ee.name.Contains(names[0])) { hitA.Add(ee.a); hitA.Add(ee.b); }
                        foreach (var ee in map.edges)
                            if (ee.name != null && names.Length > 1 && ee.name.Contains(names[1]))
                            {
                                if (hitA.Contains(ee.a)) { at = map.nodes[ee.a]; break; }
                                if (hitA.Contains(ee.b)) { at = map.nodes[ee.b]; break; }
                            }
                        if (float.IsNaN(at.x)) { log.AppendLine(v[0] + ": no node " + v[1]); continue; }
                    }
                    else
                    {
                        if (v.Length < 3) continue;
                        double a0 = double.Parse(v[1], ci), a1 = double.Parse(v[2], ci);
                        at = (System.Math.Abs(a0) < 90.0 && System.Math.Abs(a1) > 70.0 && System.Math.Abs(a1) < 90.0) ? LL(a0, a1) : new Vector2((float)a0, (float)a1);
                    }
                    if (!map.NearestRoadPoint(at, 200f, false, out int ei, out float s, out _)) { log.AppendLine(v[0] + ": no street"); continue; }
                    var e = map.edges[ei];
                    // 20 m short of the place along the street, in the direction of travel when one-way
                    float back = e.oneway ? -20f : (s - 20f >= 0f ? -20f : 20f);
                    float s0 = Mathf.Clamp(s + back, 0f, e.length);
                    var p = e.PointAt(s0); var t = e.TangentAt(s0); var left = new Vector2(-t.y, t.x);
                    float side = Vector2.Dot(at - p, left) >= 0f ? 1f : -1f;
                    p += left * side * Mathf.Min(e.width * 0.25f, 3f);
                    if ((at - p).magnitude < 6f) p -= t * 12f;
                    var eye = new Vector3(p.x, e.YAt(s0) + EyeM, p.y);
                    // a pose set by hand: "id,x,z,eyeX,eyeZ" (the eye 1.2 m over the road nearest that point)
                    if (v.Length >= 5 && float.TryParse(v[3], System.Globalization.NumberStyles.Float, ci, out float ex) && float.TryParse(v[4], System.Globalization.NumberStyles.Float, ci, out float ez)
                        && map.NearestRoadPoint(new Vector2(ex, ez), 60f, false, out int eei, out float es, out _))
                        eye = new Vector3(ex, map.edges[eei].YAt(es) + EyeM, ez);
                    var look = new Vector3(at.x, e.YAt(s) + 0.3f, at.y);
                    // both ways in one process (fresh tiles each: DropAll), unless PSX_RAISED_TAG names one
                    foreach (bool on in tagEnv == null ? new[] { false, true } : new[] { CityMeshes.RaisedOn })
                    {
                        CityMeshes.RaisedOn = on;
                        string tg = tagEnv ?? (on ? "after" : "before");
                        world.DropAll();
                        world.EnsureRing(eye, 1);
                        world.EnsureRing(new Vector3(at.x, 0f, at.y), 1);
                        Shoot(dir, v[0] + "_" + tg, eye, Quaternion.LookRotation(look - eye), 0f, 1920, 1080);
                        if (System.Environment.GetEnvironmentVariable("PSX_RAISED_PLAN") != "0")
                        {
                            var top = new Vector3(at.x, e.YAt(s) + 120f, at.y);
                            Shoot(dir, v[0] + "_plan_" + tg, top, Quaternion.LookRotation(Vector3.down, Vector3.forward), 20f, 1080, 1080);
                        }
                    }
                    CityMeshes.RaisedOn = keepOn;
                    log.AppendLine($"{v[0]}\teye {eye.x:0.0},{eye.y:0.0},{eye.z:0.0}\tlook {look.x:0.0},{look.z:0.0}\te{e.index} '{e.name}'\t{CityAudit.LatLon(at.x, at.y)}");
                    world.DropAll();
                }
                world.DropAll();
            }
            catch (System.Exception ex) { log.AppendLine("FAILED " + ex); Debug.LogException(ex); code = 1; }
            finally { Object.DestroyImmediate(go); }
            File.WriteAllText(Path.Combine(dir, "frames_" + tag + ".txt"), log.ToString());
            Debug.Log("[RaisedFrames]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}
