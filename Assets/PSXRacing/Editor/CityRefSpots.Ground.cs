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
                    if (System.Environment.GetEnvironmentVariable("PSX_YARD_DRIVEPROBE") == "1") YardProbe(map, v[0], at, log);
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

        /// <summary>
        /// (city-ground round 3) THE YARD PROBE, edit mode, on the tiles just built round a place: rays down every
        /// metre over each yard lot within 150 m (not its islands) and every half metre along each entrance's way
        /// within 150 m (three lines, mouth to 5 m past the lot): HOLES (no hit), WALLS (a face steeper than 45
        /// degrees), STEPS (over 0.12 m between neighbouring samples on a lot, 0.17 m on a way), SOLIDS (a hit 0.5 m
        /// over the lattice). And by plan: islands on a road's pavement or walk, islands and stall rows inside an
        /// entrance's way or its sight line (the way widened 1.5 m and 6 m on into the lot).
        /// </summary>
        static void YardProbe(CityMap map, string id, Vector2 at, StringBuilder log)
        {
            Physics.SyncTransforms();
            int samples = 0, holes = 0, walls = 0, steps = 0, solids = 0, lots = 0, ways = 0, islOnRoad = 0, islInWay = 0, stallInWay = 0;
            var where = new StringBuilder();
            bool Ray(Vector2 p, out float y, out float ny)
            {
                y = 0f; ny = 1f; samples++;
                if (!Physics.Raycast(new Vector3(p.x, 2000f, p.y), Vector3.down, out var hit, 4000f)) { holes++; if (where.Length < 600) where.Append($" hole({p.x:0.0},{p.y:0.0})"); return false; }
                y = hit.point.y; ny = hit.normal.y;
                if (ny < 0.707f) { walls++; if (where.Length < 600) where.Append($" wall({p.x:0.0},{p.y:0.0} {hit.collider.name})"); }
                if (y > CityMeshes.LatticeAt(map, p.x, p.y) + 0.5f) { solids++; if (where.Length < 600) where.Append($" solid({p.x:0.0},{p.y:0.0} {hit.collider.name})"); }
                return true;
            }
            for (int li = 0; li < map.lots.Length; li++)
            {
                var L = map.lots[li];
                if (!L.yard) continue;
                var c = 0.5f * (L.ring[0] + L.ring[2]);
                if ((c - at).magnitude > 150f) continue;
                lots++;
                // the lot's own frame: two sides from ring[0]
                Vector2 o = L.ring[0], ea = L.ring[1] - L.ring[0], eb = L.ring[3] - L.ring[0];
                int na = Mathf.Max(1, Mathf.FloorToInt(ea.magnitude)), nb = Mathf.Max(1, Mathf.FloorToInt(eb.magnitude));
                var prev = new float[nb + 1];
                for (int i = 0; i <= na && samples < 200000; i++)
                    for (int j = 0; j <= nb; j++)
                    {
                        var p = o + ea * ((i + 0.5f) / (na + 1)) + eb * ((j + 0.5f) / (nb + 1));
                        bool isl = CityMeshes.LotIslandForTools(map, p);
                        if (!Ray(p, out float y, out _)) { prev[j] = float.NaN; continue; }
                        if (isl) { prev[j] = float.NaN; continue; }
                        if (!float.IsNaN(prev[j]) && i > 0 && Mathf.Abs(y - prev[j]) > 0.12f) { steps++; if (where.Length < 600) where.Append($" step({p.x:0.0},{p.y:0.0} {y - prev[j]:0.00})"); }
                        prev[j] = y;
                    }
                // islands: on a road, in a way
                for (int h = 0; h < L.holes.Length; h++)
                {
                    var hc = Vector2.zero; foreach (var q in L.holes[h]) hc += q; hc /= L.holes[h].Length;
                    if (map.NearestRoadPoint(hc, 40f, false, out int ei, out _, out float d) && ei >= 0 && d < map.edges[ei].width * 0.5f + CityMeshes.WalkW) islOnRoad++;
                }
            }
            int ne = map.lotEntrances != null ? map.lotEntrances.Length : 0;
            for (int k = 0; k < ne; k++)
            {
                CityMeshes.LotEntranceFrame(map, k, out var mouth, out var n, out var t);
                if ((mouth - at).magnitude > 150f) continue;
                int li = CityMeshes.LotOfEntrance(map, k, out float gap);
                if (li < 0 || li >= map.lots.Length || !map.lots[li].yard) continue;
                ways++;
                float half = map.lotEntrances[k].half;
                for (int lane = -1; lane <= 1; lane++)
                {
                    float last = float.NaN;
                    for (float d = -2f; d <= gap + 5f; d += 0.5f)
                    {
                        var p = mouth + n * d + t * (lane * 1.5f);
                        if (!Ray(p, out float y, out _)) { last = float.NaN; continue; }
                        if (!float.IsNaN(last) && Mathf.Abs(y - last) > 0.17f) { steps++; if (where.Length < 600) where.Append($" waystep({p.x:0.0},{p.y:0.0} {y - last:0.00})"); }
                        last = y;
                    }
                }
                // islands and stall rows in the way and its sight line
                for (float d = 0f; d <= gap + 6f; d += 0.5f)
                    for (float o2 = -(half + 1.5f); o2 <= half + 1.5f; o2 += 0.5f)
                    {
                        var p = mouth + n * d + t * o2;
                        if (CityMeshes.LotIslandForTools(map, p)) { islInWay++; if (where.Length < 600) where.Append($" islandInWay({p.x:0.0},{p.y:0.0})"); }
                        else if (d > gap - 0.5f && Mathf.Abs(o2) <= half && CityMeshes.LotStallBandForTools(map, p)) stallInWay++;
                    }
            }
            log.AppendLine($"PROBE {id}: {lots} yard lots, {ways} yard entrances within 150 m; {samples} rays: {holes} holes, {walls} walls, {steps} steps, {solids} solids; islands on a road {islOnRoad}; island samples in a way or its sight line {islInWay}; stall-row samples in a way's throat {stallInWay};{where}");
        }
    }
}
