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
        /// THE GROUND FRAMES (city-ground 12-03): driver's-seat frames, edit
        /// mode, 1920x1080, the preview's noon light, at PSX_GROUND_FRAMES =
        /// "id,x,z;..." (or |-separated) (a place's middle): the eye 1.2 m over the nearest
        /// street 25 m short of the place along it, looking at the place. Run
        /// once with PSX_CITY_GROUND=0 (old) and once without (new; the bake signature
        /// keeps the two apart), PSX_GROUND_TAG naming the files.
        ///   -executeMethod PSXRacing.EditorTools.CityRefSpots.RunGroundFrames
        /// </summary>
        public static void RunGroundFrames()
        {
            int code = 0;
            var log = new StringBuilder();
            string dir = System.Environment.GetEnvironmentVariable("PSX_GROUND_FRAMEDIR") ?? Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "City", "ground");
            string tag = System.Environment.GetEnvironmentVariable("PSX_GROUND_TAG") ?? (CityMeshes.Ground2On ? "new" : "old");
            Directory.CreateDirectory(dir);
            var go = new GameObject("~cityGroundFrames");
            try
            {
                var map = CityMap.Get();
                PSXRacingBuilder.EnsureCityTextures();
                Shader.SetGlobalFloat("_PSXFogNear", 300f);
                Shader.SetGlobalFloat("_PSXFogFar", FarM);
                Shader.SetGlobalColor("_PSXFogColor", new Color(0.72f, 0.78f, 0.86f));
                Shader.SetGlobalFloat("_PSXSnap", 0f);
                Shader.SetGlobalColor("_PSXAmbient", new Color(0.55f, 0.55f, 0.6f));
                Shader.SetGlobalVector("_PSXLightDir", new Vector4(-0.2f, 0.95f, -0.15f, 0f).normalized);
                Shader.SetGlobalColor("_PSXLightColor", new Color(0.9f, 0.87f, 0.8f));
                var world = go.AddComponent<CityWorld>();
                foreach (var item in (System.Environment.GetEnvironmentVariable("PSX_GROUND_FRAMES") ?? "").Split(';', '|'))
                {
                    var v = item.Split(',');
                    if (v.Length < 3) continue;
                    var at = new Vector2(float.Parse(v[1], System.Globalization.CultureInfo.InvariantCulture), float.Parse(v[2], System.Globalization.CultureInfo.InvariantCulture));
                    if (!map.NearestRoadPoint(at, 200f, true, out int ei, out float s, out _)) { log.AppendLine(v[0] + ": no street"); continue; }
                    var e = map.edges[ei];
                    // 25 m short of the place along the street, on the place's side of the centre line
                    float s0 = Mathf.Clamp(s - 25f, 0f, e.length);
                    if (s - 25f < 0f) s0 = Mathf.Clamp(s + 25f, 0f, e.length);
                    var p = e.PointAt(s0); var t = e.TangentAt(s0); var left = new Vector2(-t.y, t.x);
                    float side = Vector2.Dot(at - p, left) >= 0f ? 1f : -1f;
                    p += left * side * Mathf.Min(e.width * 0.25f, 3f);
                    var eye = new Vector3(p.x, e.YAt(s0) + EyeM, p.y);
                    world.EnsureRing(eye, 1);
                    world.EnsureRing(new Vector3(at.x, 0f, at.y), 1);
                    var look = new Vector3(at.x, e.YAt(s) + 0.5f, at.y);
                    Shoot(dir, v[0] + "_" + tag, eye, Quaternion.LookRotation(look - eye), 0f, 1920, 1080);
                    log.AppendLine($"{v[0]}\t{tag}\teye {eye.x:0.0},{eye.y:0.0},{eye.z:0.0}\tlook {look.x:0.0},{look.z:0.0}\te{e.index} '{e.name}'");
                    world.DropAll();
                }
                world.DropAll();
            }
            catch (System.Exception ex) { log.AppendLine("FAILED " + ex); Debug.LogException(ex); code = 1; }
            finally { Object.DestroyImmediate(go); }
            File.WriteAllText(Path.Combine(dir, "frames_" + tag + ".txt"), log.ToString());
            Debug.Log("[GroundFrames]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}
