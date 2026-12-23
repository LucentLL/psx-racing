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
    /// IS THE TURNING HEAD ROUND, AND DOES ITS KERB SIT ON IT? (12-23) The player's own turning head was a polygon of 2 m
    /// pieces: its kerb showed corners. Measured here off the BUILT scene, in the head's own frame: how far the asphalt's
    /// rim leaves the true circle, how far the kerb's foot leaves the asphalt's rim (in plan and in height), how far the
    /// grass leaves the back of the stone, the steepest ramp triangle, the biggest step a wheel meets on the way out, the
    /// kerb's ends at the drive, and the triangles. Then the pictures: from the walker's own front door, and at the kerb's
    /// end by the drive.
    ///
    ///   Unity.exe -batchmode -projectPath ... -executeMethod PSXRacing.EditorTools.KerbRoundCheck.Run
    ///   PSX_KERBROUND_BUILD=1 builds the Town scene first (and says how long it took)
    ///   PSX_KERBROUND_SCENES=before=Assets/.../TownWas.unity;after=Assets/.../Town.unity (the last one has to pass)
    ///   -> PSXRacing_kerbround.txt, Screenshots/kerbround_*_[before / after].png
    /// </summary>
    public static class KerbRoundCheck
    {
        /// <summary>The most the drawn edge may leave the true arc.</summary>
        const float OffArcM = 0.005f;

        [MenuItem("PSX Racing/Check Round Kerb")]
        public static void Run()
        {
            var log = new StringBuilder();
            int bad = 0;
            try
            {
                if (System.Environment.GetEnvironmentVariable("PSX_KERBROUND_BUILD") == "1")
                {
                    // the scene as it lies here first, so the town's own lip scan has something to be compared with
                    if (File.Exists(PSXRacingBuilder.TownScenePath))
                    {
                        EditorSceneManager.OpenScene(PSXRacingBuilder.TownScenePath);
                        Physics.SyncTransforms();
                        log.AppendLine("--- every road edge of the town (TownProbe), as it was ---");
                        TownProbe.ProbeEdgeLips(log);
                    }
                    var began = System.DateTime.Now;
                    PSXRacingBuilder.BuildTownMenu();
                    AssetDatabase.SaveAssets();
                    log.AppendLine($"--- Town built in {(System.DateTime.Now - began).TotalMinutes:0.0} min ---");
                }
                PSXScreenshotTool.HeightOverride = 1080;
                foreach (var pair in (System.Environment.GetEnvironmentVariable("PSX_KERBROUND_SCENES") ?? "after=" + PSXRacingBuilder.TownScenePath).Split(';'))
                {
                    var f = pair.Split('=');
                    log.AppendLine("=== " + f[0] + ": " + f[1] + " ===");
                    EditorSceneManager.OpenScene(f[1]);
                    bad = Measure(log);
                    log.AppendLine("--- every road edge of the town (TownProbe) ---");
                    TownProbe.ProbeEdgeLips(log);
                    Shots(f[0]);
                }
            }
            catch (System.Exception e) { log.AppendLine("STOPPED " + e); Debug.LogException(e); bad++; }
            finally { PSXScreenshotTool.HeightOverride = 0; }
            log.AppendLine(bad == 0 ? "KERB ROUND OK" : "KERB ROUND: " + bad + " FAILURE(S)");
            File.WriteAllText("PSXRacing_kerbround.txt", log.ToString());
            Debug.Log("[KerbRound]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(bad == 0 ? 0 : 1);
        }

        static float Flat(Vector3 v) => Mathf.Sqrt(v.x * v.x + v.z * v.z);

        static int Measure(StringBuilder log)
        {
            Physics.SyncTransforms();
            var all = Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            var head = all.FirstOrDefault(t => t.name == "NbBulb");
            if (head == null) { log.AppendLine("FAIL no turning head here"); return 1; }
            Vector3 In(Transform t, Vector3 v) => head.InverseTransformPoint(t.TransformPoint(v));
            int Tris(Transform t) { var f = t.GetComponent<MeshFilter>(); return f != null && f.sharedMesh != null ? f.sharedMesh.triangles.Length / 3 : 0; }

            // the asphalt's rim, in order round it
            var hv = head.GetComponent<MeshFilter>().sharedMesh.vertices;
            float R = hv.Max(Flat);
            var rim = hv.Where(v => Flat(v) > R - 0.01f).OrderBy(v => Mathf.Atan2(v.z, v.x)).ToList();
            float off = 0f, piece = 0f;
            for (int i = 0; i < rim.Count; i++)
            {
                Vector3 a = rim[i], b = rim[(i + 1) % rim.Count];
                off = Mathf.Max(off, R - Flat((a + b) * 0.5f));
                piece = Mathf.Max(piece, Flat(b - a));
            }
            log.AppendLine($"asphalt: radius {R:0.000} m, {rim.Count} pieces, longest {piece:0.000} m, its edge leaves the true arc by {off * 1000f:0.0} mm");
            int bad = 0;
            if (off > OffArcM) { log.AppendLine("  FAIL over " + OffArcM * 1000f + " mm"); bad++; }

            // the edge the kerb stands on: the rim, and the round corners where the street meets it (a scene built before
            // 12-23 06:00 has none)
            var edges = new List<(Vector3 a, Vector3 b)>();
            for (int i = 0; i < rim.Count; i++) edges.Add((rim[i], rim[(i + 1) % rim.Count]));
            var corners = new List<List<Vector3>>();
            foreach (var t in all.Where(t => t.name == "NbReturnW" || t.name == "NbReturnE"))
            {
                // read off the built mesh (WorldKit.Between): its inner line, then its outer one, which begins at its own zero
                var pv = t.GetComponent<MeshFilter>().sharedMesh.vertices.ToList();
                var arc = pv.Skip(pv.FindIndex(v => v.sqrMagnitude < 1e-8f)).Select(v => In(t, v)).ToList();
                corners.Add(arc);
                for (int i = 1; i < arc.Count; i++) edges.Add((arc[i - 1], arc[i]));
            }
            // the nearest point of it: how far in plan, and how much higher
            void ToRim(Vector3 p, out float away, out float up)
            {
                away = float.MaxValue; up = 0f;
                foreach (var (a, b) in edges)
                {
                    Vector3 ab = b - a, ap = p - a;
                    ab.y = 0f; ap.y = 0f;
                    float t = Mathf.Clamp01(Vector3.Dot(ap, ab) / ab.sqrMagnitude);
                    var on = Vector3.Lerp(a, b, t);
                    float d = Flat(p - on);
                    if (d < away) { away = d; up = p.y - on.y; }
                }
            }

            int kerbs = 0, kerbTris = 0, rampTris = 0, vergeTris = 0, townTris = 0, townRuns = 0;
            float foot = 0f, footUp = 0f, footDown = 0f, back = 0f, grass = 0f, steep = 1f;
            var ends = new List<string>();
            var drive = all.FirstOrDefault(t => t.name == "HomeDrive");
            foreach (var t in all.Where(t => t.name.StartsWith("NbKerb") || t.name.StartsWith("TownKerb")).OrderBy(t => t.name))
            {
                bool ramp = t.name.EndsWith("Ramp");
                if (!ramp)
                {
                    if (t.GetComponent<MeshFilter>() == null) continue;   // the folder
                    if (t.name.StartsWith("Town")) { townRuns++; townTris += Tris(t); } else { kerbs++; kerbTris += Tris(t); }
                    continue;
                }
                var mesh = t.GetComponent<MeshCollider>().sharedMesh;
                var rv = mesh.vertices;
                var rt = mesh.triangles;
                rampTris += rt.Length / 3;
                for (int i = 0; i < rt.Length; i += 3)
                {
                    var n = Vector3.Cross(t.TransformPoint(rv[rt[i + 1]]) - t.TransformPoint(rv[rt[i]]), t.TransformPoint(rv[rt[i + 2]]) - t.TransformPoint(rv[rt[i]])).normalized;
                    steep = Mathf.Min(steep, n.y);
                }
                if (t.name.StartsWith("Town")) continue;
                // a ramp is foot, back, foot, back ...
                var verge = all.FirstOrDefault(v => v.name == t.name.Replace("NbKerb", "NbVerge").Replace("Ramp", ""));
                var vv = verge != null ? verge.GetComponent<MeshFilter>().sharedMesh.vertices : null;
                int per = vv != null ? vv.Length / (rv.Length / 2) : 0;
                if (verge != null) vergeTris += Tris(verge);
                for (int i = 0; i + 1 < rv.Length; i += 2)
                {
                    Vector3 f = In(t, rv[i]), b = In(t, rv[i + 1]);
                    if (vv != null) grass = Mathf.Max(grass, Flat(In(verge, vv[i / 2 * per]) - b));
                    if (corners.Count > 0 ? f.z < corners[0][0].z - 1e-3f : Mathf.Abs(Flat(f) - R) > 0.3f) continue;          // the street's straight kerb
                    ToRim(f, out float away, out float up);
                    foot = Mathf.Max(foot, away); footUp = Mathf.Max(footUp, up); footDown = Mathf.Max(footDown, -up);
                    if (i + 3 < rv.Length)
                    {
                        Vector3 b2 = In(t, rv[i + 3]);
                        if (Mathf.Abs(Flat(b) - R - WorldKit.KerbWidthM) < 0.02f && Mathf.Abs(Flat(b2) - R - WorldKit.KerbWidthM) < 0.02f)
                            back = Mathf.Max(back, (Flat(b) + Flat(b2)) * 0.5f - Flat((b + b2) * 0.5f));
                    }
                }
                Vector3 lf = In(t, rv[rv.Length - 2]), lb = In(t, rv[rv.Length - 1]);
                if (drive != null && Mathf.Abs(Flat(lf) - R) < 0.3f)
                {
                    // the drive's own long side nearest to this end
                    var ds = drive.GetComponent<MeshFilter>().sharedMesh.vertices.Select(v => In(drive, v)).ToList();
                    float side = lf.x > 0f ? ds.Max(v => v.x) : ds.Min(v => v.x);
                    float top = ds.OrderBy(v => Flat(v - lb)).First().y;
                    ends.Add($"{t.name.Replace("Ramp", "")}: the stone ends {Mathf.Abs(lf.x - side) * 100f:0.0} cm (foot) and {Mathf.Abs(lb.x - side) * 100f:0.0} cm (back) from the drive's side, {(lb.y - top) * 100f:0.0} cm over it");
                }
            }
            log.AppendLine($"kerb foot off the asphalt's rim: {foot * 1000f:0.0} mm in plan, up to {footUp * 1000f:0.0} mm over and {footDown * 1000f:0.0} mm under it; back of the stone off its arc {back * 1000f:0.0} mm; grass off the back of the stone {grass * 1000f:0.0} mm");
            foreach (var e in ends) log.AppendLine("  " + e);
            if (foot > 0.002f || footUp > 0.002f || footDown > 0.002f || grass > 0.002f) { log.AppendLine("  FAIL asphalt, stone and grass do not share their points"); bad++; }
            if (back > OffArcM) { log.AppendLine("  FAIL the back of the stone is not round"); bad++; }
            log.AppendLine($"ramps: flattest normal {steep:0.000} (a landing is 0.7 and more)");
            if (steep < 0.7f) { log.AppendLine("  FAIL a ramp triangle a car meets as a wall"); bad++; }

            // out of the head, every 10 cm round it: where is there no road, and what is the biggest step
            int rays = 0, none = 0; float upStep = 0f, downStep = 0f; string where = "-";
            float cx = 0f;
            for (float a = 0f; a < 2f * Mathf.PI; a += 0.1f / R)
            {
                float was = float.NaN;
                for (float r = R - 0.4f; r < R + 1.4f; r += 0.02f)
                {
                    var from = head.TransformPoint(new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r)) + Vector3.up * 3f;
                    if (!Physics.Raycast(from, Vector3.down, out var hit, 8f, ~(1 << 2), QueryTriggerInteraction.Ignore)) { was = float.NaN; continue; }
                    rays++;
                    if (r < R - 0.005f && hit.collider.gameObject.layer != WorldKit.RoadLayer && hit.normal.y > 0.7f && !hit.collider.name.Contains("Car")) none++;
                    if (!float.IsNaN(was) && hit.normal.y > 0.7f)
                    {
                        float d = hit.point.y - was;
                        if (Mathf.Abs(d) < 0.4f)      // a parked car is not a step
                        {
                            if (d > upStep) { upStep = d; cx = a * Mathf.Rad2Deg; where = $"at {cx:0} deg, {r - R:0.00} m out, {hit.collider.name}"; }
                            downStep = Mathf.Max(downStep, -d);
                        }
                    }
                    was = hit.point.y;
                }
            }
            log.AppendLine($"driving out over the kerb, {rays} rays 2 cm apart: {none} inside the rim that are not road; biggest step up {upStep * 100f:0.0} cm ({where}), down {downStep * 100f:0.0} cm");
            if (none > 0) { log.AppendLine("  FAIL a hole in the asphalt"); bad++; }

            // where the street meets the head: a quarter of a metre inside each of its edges, 10 cm short of its end to 40 past it
            var street = all.FirstOrDefault(t => t.name == "NbStreet");
            if (street != null)
            {
                var sv = street.GetComponent<MeshFilter>().sharedMesh.vertices.Select(v => In(street, v)).ToList();
                float half = sv.Max(v => v.x), end = sv.Max(v => v.z);
                int holes = 0, asked = 0;
                for (int s = -1; s <= 1; s += 2)
                    for (int i = 1; i <= 50; i++)
                        for (int j = -20; j < 80; j++)
                        {
                            asked++;
                            var from = head.TransformPoint(new Vector3(s * (half - i * 0.005f), 0f, end + (j + 0.5f) * 0.005f)) + Vector3.up * 3f;
                            if (!Physics.Raycast(from, Vector3.down, out var hit, 8f, ~(1 << 2), QueryTriggerInteraction.Ignore) || hit.collider.gameObject.layer != WorldKit.RoadLayer) holes++;
                        }
                log.AppendLine($"where the street meets the head: {holes} of {asked} points off the tarmac");
                if (holes > 0) { log.AppendLine("  FAIL a hole at a throat"); bad++; }
            }

            // the round corners: 5 mm to 10 cm inside the arc, is it road all along, and how far does the arc's own line leave a true one
            if (corners.Count > 0)
            {
                int holes = 0, asked = 0; float step = 0f;
                foreach (var arc in corners)
                    for (int i = 1; i < arc.Count; i++)
                    {
                        Vector3 along = arc[i] - arc[i - 1], into = new Vector3(-along.z, 0f, along.x).normalized;
                        if (Vector3.Dot(into, -arc[i]) < 0f) into = -into;       // toward the head's middle
                        for (int k = 0; k < 4; k++)
                        {
                            float was = float.NaN;
                            for (int j = 1; j <= 20; j++)
                            {
                                asked++;
                                var from = head.TransformPoint(Vector3.Lerp(arc[i - 1], arc[i], (k + 0.5f) / 4f) + into * (j * 0.005f)) + Vector3.up * 3f;
                                if (!Physics.Raycast(from, Vector3.down, out var hit, 8f, ~(1 << 2), QueryTriggerInteraction.Ignore) || hit.collider.gameObject.layer != WorldKit.RoadLayer) { holes++; continue; }
                                if (!float.IsNaN(was)) step = Mathf.Max(step, Mathf.Abs(hit.point.y - was));
                                was = hit.point.y;
                            }
                        }
                    }
                log.AppendLine($"round corners where the street meets the head: {corners.Count}, {corners[0].Count - 1} pieces each, {holes} of {asked} points off the tarmac, biggest step on it {step * 1000f:0.0} mm");
                if (holes > 0 || step > 0.02f) { log.AppendLine("  FAIL a hole or a step at a round corner"); bad++; }
            }

            int plates = all.Where(t => t.name.StartsWith("NbReturn") || t.name.StartsWith("NbStreetThroat")).Sum(Tris);
            log.AppendLine($"triangles: head {Tris(head)}, throat plates {plates}, street and head kerbs {kerbTris} in {kerbs} runs, their grass {vergeTris}, main street kerbs {townTris} in {townRuns} runs, ramps (never drawn) {rampTris}");
            return bad;
        }

        static void Shots(string tag)
        {
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude)) c.enabled = false;
            var cam = Camera.main != null ? Camera.main : Object.FindFirstObjectByType<Camera>();
            RaceHandoff.CalendarDay = 0;
            RaceHandoff.WeatherOverride = (int)Weather.Clear;
            TimeOfDay.Apply(TimeOfDay.Morning, NightLookShots.FindSun());
            var globals = Object.FindAnyObjectByType<PSXGlobals>();
            if (globals != null) globals.Apply();
            // the car a career puts on the drive (the scene is built with the old plain shell, which no player sees), and
            // the PC's own tier: a player puts it on as a scene loads, an edit-mode picture has to ask for it
            var car = Object.FindObjectsByType<CarController>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Select(c => c.GetComponent<CarBody>()).FirstOrDefault(b => b != null);
            var shell = CarModelLibrary.Load("rx7_fd_99");
            if (car != null && shell != null) car.Apply(shell, 0);
            AsphaltLook.Push();   // (a player does it as it starts)
            TextureTier.ApplyAll();
            Physics.SyncTransforms();
            var home = Object.FindFirstObjectByType<OnFoot.HomeArrival>();
            if (home == null || home.walkerStart == null) return;
            cam.fieldOfView = 65f;
            var eye = home.walkerStart.position + Vector3.up * 1.62f;
            var look = home.walkerStart.rotation;
            PSXScreenshotTool.ShotAs(cam, "kerbround_door_" + tag, eye, look * Quaternion.Euler(18f, 40f, 0f));
            PSXScreenshotTool.ShotAs(cam, "kerbround_curve_" + tag, eye, look * Quaternion.Euler(0f, 90f, 0f) * Quaternion.Euler(12f, 0f, 0f));
            var head = GameObject.Find("NbBulb");
            if (head == null) return;
            // standing on the asphalt, looking at the kerb's end by the drive; and from its middle to the two throats
            Vector3 At(float x, float z, float h) => head.transform.TransformPoint(new Vector3(x, 0f, z)) + Vector3.up * h;
            void Look(string name, Vector3 from, Vector3 to) => PSXScreenshotTool.ShotAs(cam, "kerbround_" + name + "_" + tag, from, Quaternion.LookRotation(to - from));
            Look("end", At(1.0f, 7.2f, 1.62f), At(2.4f, 10f, 0f));
            Look("round", At(-3f, -2f, 1.62f), At(9f, 6f, 0f));
            Look("throat", At(0f, -5f, 1.62f), At(6f, -9f, 0f));
            Look("corner", At(2.6f, -8.2f, 1.62f), At(4.9f, -9.1f, 0f));
            var says = new StringBuilder();
            HomeAsphaltShots.Corners(cam, car != null ? car.GetComponent<CarController>() : null, tag, says);
            Debug.Log("[KerbRound] " + says);
        }
    }
}
