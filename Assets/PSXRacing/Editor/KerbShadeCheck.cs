using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// IS THE ROAD DARK WHERE NOTHING IS OVER IT? (12-23) Dark wedges lay along the kerb of the player's own turning head:
    /// the sky's shadow map (SunShadows) took the kerb for a roof. Here every 20 cm of road that has open sky over its
    /// colliders is looked up in that map as the shader does, with kerbs as roofs (before) and without (after), and what
    /// shades it from less than a metre above is named. In the town, its picture from the walker's own front door.
    ///
    ///   Unity.exe -batchmode -projectPath ... -executeMethod PSXRacing.EditorTools.KerbShadeCheck.Run
    ///   PSX_KERB_SCENES=Town;EmeraldIsle    -> PSXRacing_kerbshade.txt, Screenshots/kerbshade_*.png
    /// </summary>
    public static class KerbShadeCheck
    {
        const float StepM = 0.2f;

        [MenuItem("PSX Racing/Check Kerb Shade")]
        public static void Run()
        {
            var log = new StringBuilder();
            int bad = 0;
            try
            {
                PSXScreenshotTool.HeightOverride = 1080;
                foreach (var id in (System.Environment.GetEnvironmentVariable("PSX_KERB_SCENES") ?? "Town").Split(';'))
                {
                    string path = "Assets/PSXRacing/Scenes/" + id.Trim() + ".unity";
                    if (!File.Exists(path)) { log.AppendLine(id + ": not built here"); continue; }
                    EditorSceneManager.OpenScene(path);
                    bad += Scene(id.Trim(), log);
                }
            }
            catch (System.Exception e) { log.AppendLine("STOPPED " + e); Debug.LogException(e); bad++; }
            finally { SunShadows.KerbsAreRoofs = false; PSXScreenshotTool.HeightOverride = 0; }
            log.AppendLine(bad == 0 ? "KERB SHADE OK" : "KERB SHADE: " + bad + " FAILURE(S)");
            File.WriteAllText("PSXRacing_kerbshade.txt", log.ToString());
            Debug.Log("[KerbShade]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(bad == 0 ? 0 : 1);
        }

        static int Scene(string id, StringBuilder log)
        {
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude)) c.enabled = false;
            var cam = Camera.main != null ? Camera.main : Object.FindFirstObjectByType<Camera>();
            RaceHandoff.CalendarDay = 0;
            RaceHandoff.WeatherOverride = (int)Weather.Clear;
            TimeOfDay.Apply(TimeOfDay.Morning, NightLookShots.FindSun());
            var globals = Object.FindAnyObjectByType<PSXGlobals>();
            if (globals != null) globals.Apply();
            Physics.SyncTransforms();

            // where to stand: at the kerbs - the middle of each, once a map's width
            var stands = new List<Vector3>();
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Where(SunShadows.Kerbstone).OrderBy(r => r.bounds.center.x))
            {
                var at = r.bounds.center;
                if (id != "Town") { var path = Object.FindFirstObjectByType<TrackPath>(); if (path != null && path.Count > 40) at = path.waypoints[path.Count / 3]; }
                if (stands.All(s => (s - at).magnitude > 150f)) stands.Add(at);
            }
            int before = 0, after = 0, roofsBefore = 0, roofsAfter = 0, road = 0;
            var why = new Dictionary<string, int>();
            var left = new Dictionary<string, int>();
            foreach (var at in stands)
            {
                cam.transform.SetPositionAndRotation(at + Vector3.up * 2f - Vector3.forward * SunShadows.Ahead, Quaternion.identity);
                SunShadows.KerbsAreRoofs = true;
                SunShadows.RenderFor(cam);
                var was = Read(out var m);
                SunShadows.KerbsAreRoofs = false;
                SunShadows.RenderFor(cam);
                var now = Read(out _);
                float half = 75f;   // (the stands are 150 m apart; the map reaches further)
                for (float x = -half; x < half; x += StepM)
                    for (float z = -half; z < half; z += StepM)
                    {
                        if (!Physics.Raycast(new Vector3(at.x + x, at.y + 60f, at.z + z), Vector3.down, out var hit, 120f, ~0, QueryTriggerInteraction.Ignore)) continue;
                        if (hit.collider.gameObject.layer != City.CityWorld.RoadLayer || hit.normal.y < 0.9f || hit.collider.name.Contains("Kerb")) continue;
                        road++;
                        float a = Over(was, m, hit.point), b = Over(now, m, hit.point);
                        if (a >= 1f) roofsBefore++;
                        if (b >= 1f) roofsAfter++;
                        if (a > SunShadows.SkyDepthBiasM && a < 1f) { before++; Name(why, hit.point, was, m); }
                        if (b > SunShadows.SkyDepthBiasM && b < 1f) { after++; Name(left, hit.point, now, m); }
                    }
                Object.DestroyImmediate(was);
                Object.DestroyImmediate(now);
            }
            if (stands.Count == 0) { log.AppendLine(id + ": no kerb here"); return 0; }
            string Said(Dictionary<string, int> d) => d.Count == 0 ? "-" : string.Join(", ", d.OrderByDescending(k => k.Value).Take(8).Select(k => k.Key + " " + k.Value));
            log.AppendLine($"{id}: {stands.Count} stand(s), sky map {SunShadows.SkyMap.width} over {SunShadows.HalfExtent * 2f:0} m = {SunShadows.HalfExtent * 200f / SunShadows.SkyMap.width:0.0} cm a texel, strength {SunShadows.SkyStrength:0.00}, {road} points of road");
            log.AppendLine($"  dark under something lower than a metre: before {before}, after {after}   (each {StepM * StepM * 1e4f:0} cm2)");
            log.AppendLine("    before: " + Said(why));
            log.AppendLine("    after:  " + Said(left));
            log.AppendLine($"  under a real roof (a metre up and more): before {roofsBefore}, after {roofsAfter}");
            int bad = 0;
            if (left.Keys.Any(k => k.Contains("Kerb"))) { log.AppendLine("  FAIL a kerb still shades the road"); bad++; }
            if (roofsBefore != roofsAfter) { log.AppendLine("  FAIL a real roof went with it"); bad++; }

            var home = Object.FindFirstObjectByType<OnFoot.HomeArrival>();
            if (home != null && home.walkerStart != null)
            {
                float fov = cam.fieldOfView;
                cam.fieldOfView = 65f;
                var eye = home.walkerStart.position + Vector3.up * 1.62f;
                var look = home.walkerStart.rotation;
                foreach (bool roofs in new[] { true, false })
                {
                    SunShadows.KerbsAreRoofs = roofs;
                    string tag = roofs ? "before" : "after";
                    PSXScreenshotTool.ShotAs(cam, "kerbshade_door_" + tag, eye, look * Quaternion.Euler(18f, 40f, 0f));
                    PSXScreenshotTool.ShotAs(cam, "kerbshade_curve_" + tag, eye, look * Quaternion.Euler(0f, 90f, 0f) * Quaternion.Euler(12f, 0f, 0f));
                }
                cam.fieldOfView = fov;
            }
            return bad;
        }


        /// <summary>How far the first solid thing in the point's texel stands over it, metres (PSXSkyOpen's own reading).</summary>
        static float Over(Texture2D map, Matrix4x4 m, Vector3 p)
        {
            Vector3 s = m.MultiplyPoint3x4(p);
            if (s.x <= 0.04f || s.x >= 0.96f || s.y <= 0.04f || s.y >= 0.96f) return 0f;
            Color32 e = map.GetPixel(Mathf.FloorToInt(s.x * map.width), Mathf.FloorToInt(s.y * map.height));
            float top = e.r / 255f + e.g / 255f / 255f;
            return (s.z - top) * (SunShadows.SkyAboveM + SunShadows.SkyBelowM);
        }

        static MeshRenderer[] things;

        /// <summary>What stands in the middle of that texel, by its collider; for a thing without one (a parked car, a plant)
        /// the smallest drawn thing whose box holds the place and reaches over the road there.</summary>
        static void Name(Dictionary<string, int> into, Vector3 p, Texture2D map, Matrix4x4 m)
        {
            Vector3 s = m.MultiplyPoint3x4(p);
            float texel = SunShadows.HalfExtent * 2f / map.width;
            var mid = p + new Vector3((Mathf.Floor(s.x * map.width) + 0.5f) / map.width - s.x, 0f, (Mathf.Floor(s.y * map.height) + 0.5f) / map.height - s.y) * (texel * map.width);
            float top = p.y + Over(map, m, p);
            string n = "?";
            if (Physics.Raycast(mid + Vector3.up, Vector3.down, out var hit, 1.5f, ~0, QueryTriggerInteraction.Ignore) && Mathf.Abs(hit.point.y - top) < 0.05f) n = hit.collider.name;
            else
            {
                if (things == null || things.Length == 0 || things[0] == null) things = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                var over = things.Where(r => r.bounds.min.x <= mid.x && r.bounds.max.x >= mid.x && r.bounds.min.z <= mid.z && r.bounds.max.z >= mid.z && r.bounds.max.y >= top - 0.05f && r.bounds.min.y <= top + 0.05f)
                                 .OrderBy(r => r.bounds.size.x * r.bounds.size.z).FirstOrDefault();
                if (over != null) n = (over.transform.parent != null ? over.transform.parent.name + "/" : "") + over.name;
            }
            n = System.Text.RegularExpressions.Regex.Replace(n, "[0-9]+", "#");
            into[n] = into.TryGetValue(n, out int k) ? k + 1 : 1;
        }

        static Texture2D Read(out Matrix4x4 worldToMap)
        {
            var rt = SunShadows.SkyMap;
            worldToMap = SunShadows.WorldToSkyMap;
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var t = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false, true);
            t.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            t.Apply();
            RenderTexture.active = prev;
            return t;
        }
    }
}
