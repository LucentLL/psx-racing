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
    /// KERBS ACROSS THE WHEEL'S WAY on the mountain stages: at a fixed distance from the asphalt's edge the ground is read every 20 cm along
    /// the road; where it jumps by more than 4 cm against the road's own rise a wheel that runs there is kicked up. As the scene has it, and
    /// with the shoulders (StageShoulders.Swap). Batch entry Run: PSX_MTN_STAGES, report edgesteps.txt in PSX_MTN_WORK; PSX_MTN_SPOT
    /// "stage,from,to,side" (more with a / between) prints those stretches' profiles too.
    /// </summary>
    public static class MtnEdgeProbe
    {
        const float Along = 0.2f, Jump = 0.04f;
        // metres past the asphalt's edge (under 0: on the road: the wheels' tracks in the lane, and beside the line)
        static readonly float[] Out = { -2.4f, -0.85f, -0.3f, -0.1f, 0.1f, 0.25f, 0.4f, 0.6f, 0.8f, 1.0f, 1.2f };

        public static void Run()
        {
            var sb = new StringBuilder(); int code = 0;
            foreach (var id in (System.Environment.GetEnvironmentVariable("PSX_MTN_STAGES") ?? StageRockFitBaker.All).Split(','))
                try { EditorSceneManager.OpenScene("Assets/PSXRacing/Scenes/" + id + ".unity", OpenSceneMode.Single); One(id, sb); }
                catch (System.Exception e) { sb.AppendLine(id + " THREW " + e); code = 2; }
            Debug.Log("[EdgeProbe] " + sb); string w = System.Environment.GetEnvironmentVariable("PSX_MTN_WORK"); if (!string.IsNullOrEmpty(w)) File.WriteAllText(w + "/edgesteps.txt", sb.ToString());
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static readonly RaycastHit[] hits = new RaycastHit[32];
        static bool Top(Vector3 p, int mask, out RaycastHit best)
        {
            int n = Physics.RaycastNonAlloc(p + Vector3.up * 0.9f, Vector3.down, hits, 3.5f, mask, QueryTriggerInteraction.Ignore); best = default; float y = -1e9f; bool ok = false;
            for (int i = 0; i < n; i++) if (hits[i].rigidbody == null && hits[i].point.y > y) { y = hits[i].point.y; best = hits[i]; ok = true; }
            return ok;
        }

        static void One(string id, StringBuilder sb)
        {
            var path = Object.FindFirstObjectByType<TrackPath>(); if (path == null) { sb.AppendLine(id + ": no path"); return; }
            var cars = Object.FindObjectsByType<CarController>(FindObjectsInactive.Include, FindObjectsSortMode.None); int mask = ~((1 << 2) | (1 << (cars.Length > 0 ? cars[0].solidLayer : 9)));      // (the wheels' own, CarController.Awake) foreach (var c in cars) c.gameObject.SetActive(false);
            Physics.SyncTransforms(); var before = Read(id, path, mask, sb, "as it is"); int n = StageShoulders.Swap(UnityEngine.SceneManagement.SceneManager.GetActiveScene()); if (n == 0) { sb.AppendLine(id + ": no shoulders baked"); return; }
            Physics.SyncTransforms(); var after = Read(id, path, mask, sb, "with the shoulders"); int fresh = 0; float worst = 0f; string at = "";
            foreach (var a in after) { bool had = false; foreach (var b in before) if (b.side == a.side && Mathf.Abs(b.s - a.s) < 4f && b.h > a.h - 0.02f) { had = true; break; } if (had) continue; fresh++; if (a.h > worst) { worst = a.h; at = $"{a.s:0} m {(a.side > 0 ? "right" : "left")}, {a.e:0.0} m out, {a.who}"; } }
            sb.AppendLine($"{id}: {fresh} places the shoulders make or make worse{(fresh > 0 ? $", the worst {worst * 100f:0} cm at {at}" : "")}");
        }

        struct Step { public float s, e, h; public int side; public string who; }
        static List<Step> Read(string id, TrackPath path, int mask, StringBuilder sb, string what)
        {
            float half = path.roadWidth * 0.5f, len = path.Count * path.spacing; int n = Mathf.FloorToInt(len / Along); var raw = new List<Step>();
            void At(float s, out Vector3 p, out Vector3 right) { float u = s / path.spacing; int i = Mathf.FloorToInt(u); float k = u - i; p = Vector3.Lerp(path.GetPoint(i), path.GetPoint(i + 1), k); var t = Vector3.Slerp(path.GetTangent(i), path.GetTangent(i + 1), k); t.y = 0f; right = Vector3.Cross(Vector3.up, t.normalized).normalized; }
            var spots = new List<(float a, float b, int side)>(); foreach (var t in (System.Environment.GetEnvironmentVariable("PSX_MTN_SPOT") ?? "").Split('/')) { var q = t.Split(','); if (q.Length == 4 && q[0] == id) spots.Add((float.Parse(q[1]), float.Parse(q[2]), int.Parse(q[3]))); }
            foreach (int side in new[] { -1, 1 }) foreach (float e in Out)
            {
                float hy = float.NaN; string hw = ""; var lines = new StringBuilder[spots.Count]; for (int k = 0; k < lines.Length; k++) lines[k] = new StringBuilder(); var said = new string[spots.Count];
                for (int q = 0; q < n; q++)
                {
                    float s = q * Along; At(s, out var p, out var right); var g = p + right * (side * (half + e)); float y = float.NaN; string w = ""; if (Top(g, mask, out var h)) { y = h.point.y - p.y; w = h.collider.name; }
                    if (!float.IsNaN(y) && !float.IsNaN(hy) && q > 0) { float d = Mathf.Abs(y - hy); if (d > Jump) raw.Add(new Step { s = s, e = e, h = d, side = side, who = hw == w ? w : hw + " to " + w }); }
                    for (int k = 0; k < spots.Count; k++) if (side == spots[k].side && s >= spots[k].a && s <= spots[k].b && q % 5 == 0) { if (w != said[k]) { lines[k].Append(" [" + w + "]"); said[k] = w; } lines[k].Append(float.IsNaN(y) ? " -" : " " + (y * 100f).ToString("0")); } hy = y; hw = w;
                }
                for (int k = 0; k < spots.Count; k++) if (lines[k].Length > 0) sb.AppendLine($"{id} {what}, {spots[k].a:0} to {spots[k].b:0} m, {e:0.00} m past the edge, cm against the road's middle, every metre:{lines[k]}");
            }
            raw.Sort((a, b) => a.side != b.side ? a.side.CompareTo(b.side) : a.s.CompareTo(b.s)); var places = new List<Step>(); foreach (var r in raw) { int k = places.Count - 1; if (k >= 0 && places[k].side == r.side && r.s - places[k].s < 3f) { var o = places[k]; if (r.h > o.h) { o.h = r.h; o.e = r.e; o.who = r.who; } o.s = r.s; places[k] = o; } else places.Add(r); }
            int road = places.Count(x => x.e < 0f), high = places.Count(x => x.h > 0.10f); sb.AppendLine($"{id} {what}: {places.Count} places where a wheel meets a step of more than 4 cm ({road} on the asphalt, {high} over 10 cm) on {len * 2f:0} m of edge");
            foreach (var x in places.OrderByDescending(x => x.e < 0f ? x.h + 1f : x.h).Take(12)) sb.AppendLine($"  {x.s:0} m {(x.side > 0 ? "right" : "left")}, {x.e:0.0} m past the edge: {x.h * 100f:0} cm, {x.who}");
            return places;
        }
    }
}
