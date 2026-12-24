using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE SAME DRIVE TWICE (srpbatch-1221, 12-23). The probe flips a switch where the car stands: a value that goes wrong
    /// while a tile LOADS would be wrong on both sides of the flip. Here each variant of &amp;pv= drives the route from
    /// scratch: the switch is set, the car goes &amp;far= metres away until the city it stood in has unloaded, comes back, and
    /// the camera runs down the road a step a frame, tiles loading ahead and unloading behind. It stops every few hundred
    /// metres until nothing is loading and takes a lossless picture, so the pictures of two variants compare to the pixel:
    /// the game's clock stands (wind, clouds), the traffic and the player's car are left out.
    ///
    ///   routes=at~...&amp;probe=walk&amp;walk=metres,step,stop&amp;pv=off=op;on=op;off2=op    (default 1800,3,150)
    ///
    /// Output: tag_id_walk_NAME_stopNN.png, and a table with the frame, the state changes and the tiles stood up on the move.
    /// </summary>
    public partial class PerfTour
    {
        /// <summary>Everything the city streams in round a place stands: the ring's tiles, their trees, and those trees in the
        /// forest. (12-23: the drive's first run asked for the trees alone and took its pictures with twelve tiles of
        /// twenty-five up.)</summary>
        static bool CityUp(City.CityWorld world, Vector3 p)
        {
            if (world.TreesPending != 0 || world.TreeJobOpen || world.BakedPending != 0 || world.StationsPending != 0) return false;
            float ts = City.CityMeshes.TileSize;
            int tx = Mathf.FloorToInt(p.x / ts), tz = Mathf.FloorToInt(p.z / ts), n = world.ring;
            for (int dz = -n; dz <= n; dz++)
                for (int dx = -n; dx <= n; dx++)
                    if (!world.TileLive(new Vector2((tx + dx + 0.5f) * ts, (tz + dz + 0.5f) * ts))) return false;
            var mt = City.CityMeshTrees.Instance;
            return mt == null || (mt.JobsPending == 0 && mt.FillsPending == 0);
        }

        IEnumerator Walk(string id, TrackPath path, int i0)
        {
            var world = City.CityWorld.Active;
            var cam = Camera.main;
            if (cam == null || world == null) { Say("WALK " + id + ": no camera or no city"); yield break; }
            string url = Request() ?? "";
            float len = 1800f, step = 3f, stop = 150f, far = 3000f;
            var ci = CultureInfo.InvariantCulture;
            {
                var f = (ShotLink.Query(url, "walk") ?? "").Split(',');
                if (f.Length > 0 && float.TryParse(f[0], NumberStyles.Float, ci, out float a) && a > 0f) len = a;
                if (f.Length > 1 && float.TryParse(f[1], NumberStyles.Float, ci, out float b) && b > 0f) step = b;
                if (f.Length > 2 && float.TryParse(f[2], NumberStyles.Float, ci, out float c) && c > 0f) stop = c;
                if (float.TryParse(ShotLink.Query(url, "far") ?? "", NumberStyles.Float, ci, out float d) && d > 0f) far = d;
            }
            float m0 = i0 * path.spacing + 40f;
            len = Mathf.Min(len, path.TotalLength - 60f - m0);
            int ow = 1916, oh = 1027;
            var wh = (offscreenArg ?? "").ToLowerInvariant().Split('x');
            if (wh.Length == 2) { int.TryParse(wh[0], out ow); int.TryParse(wh[1], out oh); }
            var made = new List<RenderTexture>();
            var full = new RenderTexture(Mathf.Clamp(ow, 64, 8192), Mathf.Clamp(oh, 64, 8192), PlatformProfile.PC ? 32 : 24, RenderTextureFormat.Default) { antiAliasing = 1, name = "PerfWalk" };
            full.Create(); made.Add(full);
            var holder = new GameObject("PerfTourWalk"); holder.SetActive(false);
            var view = holder.AddComponent<ProbeView>();
            view.cam = cam; view.rt = full; view.Hold();
            var rig = holder.AddComponent<PopRig>(); rig.cam = cam;
            holder.SetActive(true);
            // (the chase camera moves the same lens in the same phase: one hand on it, so that the forest's cull sees this eye)
            var chase = cam.GetComponent<ChaseCamera>() ?? FindAnyObjectByType<ChaseCamera>();
            bool chaseWas = chase != null && chase.enabled; if (chaseWas) chase.enabled = false;

            var vars = new List<ProbeVariant>();
            foreach (var raw in (pvArg ?? "").Split(';'))
            {
                string s = raw.Trim(); int eq = s.IndexOf('=');
                if (eq <= 0) continue;
                var pv = new ProbeVariant { name = s.Substring(0, eq) };
                foreach (var os in s.Substring(eq + 1).Split(','))
                {
                    if (os.Trim().Length == 0 || os.Trim() == "snap") continue;
                    var op = MakeOp(os.Trim(), view, made);
                    if (op != null) pv.ops.Add(op);
                }
                vars.Add(pv);
            }
            if (vars.Count == 0) vars.Add(new ProbeVariant { name = "cur" });

            var rb = car.GetComponent<Rigidbody>();
            if (rb != null) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; rb.isKinematic = true; rb.interpolation = RigidbodyInterpolation.None; }
            foreach (var r in car.GetComponentsInChildren<Renderer>()) r.enabled = false;
            void Car(Vector3 p, Quaternion q) { car.transform.SetPositionAndRotation(p, q); if (rb != null) { rb.position = p; rb.rotation = q; } }
            void Pose(float m)
            {
                Vector3 eye = PathAt(path, m) + Vector3.up * 1.9f, at = PathAt(path, m + 25f) + Vector3.up * 1.6f;
                rig.pos = eye; rig.rot = Quaternion.LookRotation(at - eye, Vector3.up); rig.on = true;
                cam.transform.SetPositionAndRotation(rig.pos, rig.rot);
                // (the car, hidden, under the eye: the city loads round it)
                Vector3 cp = PathAt(path, m - 8f), cf = PathAt(path, m - 6f) - cp; cf.y = 0f;
                Car(cp + Vector3.up * 0.4f, Quaternion.LookRotation(cf.sqrMagnitude > 1e-4f ? cf : Vector3.forward, Vector3.up));
            }
            bool Still() => CityUp(world, car.transform.position);
            var stood = new HashSet<Vector2Int>(); int built = 0;
            void OnBuilt(City.CityWorld.TileTiming t) { built++; stood.Add(new Vector2Int(t.tx, t.tz)); }
            City.CityWorld.TileBuilt += OnBuilt;

            Alloc();
            probeCounters.tris = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Triangles Count");
            probeCounters.setPass = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "SetPass Calls Count");
            probeCounters.srp = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "SRP Batcher Draw Calls Count");
            probeCounters.std = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Standard Draw Calls Count");
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            float wasScale = Time.timeScale; bool wasPaused = VolumetricClouds.Paused;
            Time.timeScale = 0f; VolumetricClouds.Paused = true;
            PerfClock.FrameDone = ProbeFrame;
            var table = new StringBuilder();
            table.AppendLine($"WALK {id}: {len:0} m from {m0:0} m, {step:0.0} m a frame, a picture every {stop:0} m, {full.width}x{full.height}; each variant from {far:0} m away and back");
            foreach (var pv in vars)
            {
                foreach (var op in pv.ops) { try { op.on(); } catch (System.Exception e) { Say("walk: " + pv.name + " on: " + e.Message); } }
                probeInto = null;
                // away: toward the city's middle, so that there is a city to stand in
                Vector3 home = PathAt(path, m0), away = new Vector3(-home.x, 0f, -home.z);
                away = home + (away.sqrMagnitude > 1f ? away.normalized : Vector3.right) * far;
                rig.pos = away + Vector3.up * 60f; rig.rot = Quaternion.Euler(20f, 0f, 0f); rig.on = true;
                cam.transform.SetPositionAndRotation(rig.pos, rig.rot);
                Car(away + Vector3.up * 30f, Quaternion.identity);
                world.EnsureRing(away, 1);
                for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < 60f;) { yield return null; if (Time.realtimeSinceStartup - t0 > 6f && world.LiveTiles > 0 && world.TreesPending == 0) break; }
                stood.Clear(); built = 0;
                Pose(m0); world.EnsureRing(home, 1);
                var block = NewBlock();
                int k = 0, stops = 0, late = 0; float worst = 0f;
                for (float m = 0f; m <= len + 0.01f; m += step, k++)
                {
                    Pose(m0 + m);
                    if (m < stops * stop) { probeInto = block; yield return null; continue; }
                    probeInto = null;
                    float w0 = Time.realtimeSinceStartup; int calm = 0;
                    float limit = stops == 0 ? 420f : 180f;
                    while (calm < 25 && Time.realtimeSinceStartup - w0 < limit) { yield return null; calm = Still() && Time.realtimeSinceStartup - w0 > (stops == 0 ? 8f : 2.5f) ? calm + 1 : 0; }
                    if (calm < 25) late++;
                    worst = Mathf.Max(worst, Time.realtimeSinceStartup - w0);
                    Say($"WALK {pv.name} stop {stops:00}: {(calm < 25 ? "STILL LOADING" : "all up")} after {Time.realtimeSinceStartup - w0:0.0} s, {world.LiveTiles} tiles, {(City.CityMeshTrees.Instance != null ? City.CityMeshTrees.Instance.LivePlants() : 0)} plants");
                    var png = view.Snap(8192, true);
                    PSXPerfTour_Post($"{tag}_{id}_walk_{pv.name}_stop{stops:00}.png", png, png.Length);
                    stops++;
                }
                probeInto = null;
                table.AppendLine($"{pv.name,-10} {k} frames, {stops} pictures ({late} taken with something still loading, longest wait {worst:0.0} s); {built} tiles stood up ({stood.Count} different); on the move: frame {Median(block[PM_FRAME]):0.00} ms, " +
                                 $"set-pass {Median(block[PM_SETPASS]):0}, draws batched {Median(block[PM_SRP]):0}, in full {Median(block[PM_STD]):0}, triangles {Median(block[PM_TRIS]):0.00} M");
                for (int j = pv.ops.Count - 1; j >= 0; j--) { try { pv.ops[j].off(); } catch (System.Exception e) { Say("walk: " + pv.name + " off: " + e.Message); } }
                table.AppendLine($"  TIMES {pv.name} (ms, median/worst tenth, on the move): {Times(block)}");
                Say("WALK " + pv.name + " done");
            }
            City.CityWorld.TileBuilt -= OnBuilt;
            PerfClock.FrameDone = null; probeInto = null;
            Time.timeScale = wasScale; VolumetricClouds.Paused = wasPaused;
            probeCounters.tris.Dispose(); probeCounters.setPass.Dispose(); probeCounters.srp.Dispose(); probeCounters.std.Dispose();
            Post(id + "_walk_probe.txt", table.ToString());
            Say("WALK DONE " + id);
            Destroy(holder);
            if (chaseWas) chase.enabled = true;
            yield return null;
            foreach (var t in made) if (t != null) { t.Release(); Destroy(t); }
            if (rb != null) rb.isKinematic = false;
        }
    }
}
