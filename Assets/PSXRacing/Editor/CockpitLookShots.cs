using System.Collections.Generic;
using System.IO;
using UnityEngine;
using PSXRacing;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE DRIVER'S HEAD, looked through (2026-12-31): the eye as the drive has it (ChaseCamera's mount, the cabin's shift
    /// and ride, CockpitInterior.LeanAt) straight ahead, out of both side windows, down at the boxes without and with the
    /// hand on them, up, and back over both shoulders. And a sweep without a picture: at every pose the head can take, is
    /// any piece of the cabin cut by the near plane, and how near is the nearest.
    ///   PSX_LOOK_CARS=shell:L,shell:R:back,...   PSX_LOOK_SET=all|front|back|hold   PSX_LOOK_SWEEP=1 (only the sweep, no card needed)
    ///   Screenshots\CockpitLook\&lt;shell&gt;_&lt;L|R&gt;_&lt;pose&gt;.png
    /// </summary>
    public static class CockpitLookShots
    {
        static string Env(string n, string d) { var v = System.Environment.GetEnvironmentVariable(n); return string.IsNullOrEmpty(v) ? d : v; }

        /// <summary>Everything of this round that needs no picture, in one editor: the hand's table, the LAB and settings pages, the sweep.</summary>
        public static void Checks()
        {
            PizzaCargoSim.HoldTable();
            LifeSimSelfTest.RunLab();
            LifeSimSelfTest.RunSettingsPages();
            System.Environment.SetEnvironmentVariable("PSX_LOOK_SWEEP", "1");
            Capture();
        }

        /// <summary>Its pictures: the driver's eye, and OPTIONS > CONTROLS with the BUTTONS pages.</summary>
        public static void Pictures()
        {
            Capture();
            System.Environment.SetEnvironmentVariable("PSX_CONTROLS_ONLY", "buttons");
            DebugBenchPreview.CaptureControls();
            TouchControlsPreview.DumpPanel();
        }

        public static void Capture()
        {
            var def = TrackCatalog.At(TrackCatalog.CheckVenue);
            string only = Env("PSX_SHOT_VENUE", "");
            foreach (var d in TrackCatalog.All) if (d.id == only) { def = d; break; }
            if (!PSXScreenshotTool.Open(def, out var cam, out var player)) return;
            Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "CockpitLook"));
            var t = player.transform;
            var car = player.GetComponent<CarController>();
            var box = player.GetComponent<BoxCollider>();
            var body = player.GetComponent<CarBody>();
            var cv = Object.FindFirstObjectByType<CockpitView>();
            var globals = Object.FindFirstObjectByType<PSXGlobals>();
            if (globals != null && globals.sun != null) { TimeOfDay.Apply(TimeOfDay.Noon, globals.sun); globals.Apply(); }
            ChaseCamera.PreviewView(ChaseCamera.View.Cockpit);
            PSXScreenshotTool.AspectOverride = 16f / 9f;
            PSXScreenshotTool.HeightOverride = 720;
            car.currentRPM = 2600f; car.speedKmh = 50f;
            string set = Env("PSX_LOOK_SET", "all");
            bool sweep = Env("PSX_LOOK_SWEEP", "0") == "1";
            CockpitInterior ci = null;
            foreach (var one in Env("PSX_LOOK_CARS", "viper_gts:L,civic_eg:R").Split(','))
            {
                var two = one.Trim().Split(':');
                string key = two[0];
                bool rhd = two.Length > 1 && two[1] == "R";
                var shell = CarModelLibrary.Load(key);
                if (shell == null || shell.key != key) { Debug.LogError("[CockpitLook] no shell " + key); continue; }
                DriveSide.Override = rhd;
                body.Apply(shell, 0);
                Physics.SyncTransforms();
                if (cv != null) cv.PreviewShow(true);
                if (ci == null) ci = player.GetComponentInChildren<CockpitInterior>(true);
                if (ci == null) { Debug.LogError("[CockpitLook] no cabin"); return; }
                ci.Refit(); ci.Show(true, true); ci.HideShell(true); ci.SetSteer(0f, 34f);
                PizzaCargo cargo = null;
                if (!sweep) cargo = CockpitInteriorShots.SettledCargo(car);
                CockpitLook.Pose(0f, 0f);
                ci.Tick(0f, cargo);
                foreach (var gc in Object.FindObjectsByType<GaugeCluster>(FindObjectsSortMode.None)) gc.Build();
                Canvas.ForceUpdateCanvases();
                float sign = CockpitLook.PassengerSign;
                Vector3 eye0 = ChaseCamera.MountOffset(ChaseCamera.View.Cockpit, box.center, box.size, shell, body.LengthScale, body.BodyLift, rhd) + ci.EyeShift;
                float fov = ChaseCamera.FOVFor(ChaseCamera.View.Cockpit, 58f, 0f, 1f, 16f / 9f);

                if (sweep) { Sweep(ci, t, eye0, fov, key + (rhd ? " RHD" : " LHD")); continue; }

                float back = CockpitLook.BackPassenger * sign, door = -CockpitLook.BackDoor * sign;
                var poses = new List<(string name, float yaw, float tilt, bool hand)>();
                if (two.Length > 2) set = two[2];
                if (set == "all" || set == "front")
                {
                    poses.Add(("1_straight", 0f, 0f, false));
                    poses.Add(("2_window_door", -80f * sign, 0f, false));
                    poses.Add(("3_boxes", 80f * sign, 0f, false));
                    poses.Add(("5_up", 0f, -90f, false));
                    poses.Add(("6_lap", 0f, 90f, false));
                }
                if (set != "front")
                {
                    if (set == "light")
                    {
                        // the boxes as they glowed, then in the cabin's light
                        foreach (bool now in new[] { false, true })
                        {
                            CockpitCargoMirror.CabinLight = now; ci.Tick(0f, cargo); CockpitLook.Pose(80f * sign, 0f); cam.fieldOfView = fov; cam.nearClipPlane = ci.NearClipAt(80f * sign, CockpitLook.Strayed);
                            PSXScreenshotTool.ShotAs(cam, $"CockpitLook/{key}_{(rhd ? "R" : "L")}_light_{(now ? "new" : "old")}", t.TransformPoint(eye0 + ci.LeanAt(80f * sign)), t.rotation * Quaternion.Euler(ChaseCamera.MountPitch(ChaseCamera.View.Cockpit) + CockpitLook.Pitch, 80f * sign, 0f));
                        }
                        Object.DestroyImmediate(cargo.gameObject); continue;
                    }
                    if (set != "hold") poses.Add(("7_back_passenger", back, 0f, false));
                    if (set != "hold") poses.Add(("8_back_door", door, 0f, false));
                    if (set == "all") { poses.Add(("9_half_passenger", 115f * sign, 0f, false)); poses.Add(("9_half_door", -108f * sign, 0f, false)); }
                    if (set != "back") { poses.Add(("4_hand_on_boxes", 80f * sign, 0f, true)); poses.Add(("4_hand_half", 48f * sign, 14f, true)); poses.Add(("4_hand_straight", 0f, 0f, true)); }
                }
                bool on = false;
                // (all these pictures are one frame to the editor, and a skinned body is bent once a frame)
                foreach (var s in ci.GetComponentsInChildren<SkinnedMeshRenderer>(true)) s.forceMatrixRecalculationPerRender = true;
                foreach (var p in poses)
                {
                    if (p.hand && !on) { ci.PreviewHold(cargo); on = true; }
                    CockpitLook.Pose(p.yaw, p.tilt);
                    cam.fieldOfView = fov;
                    cam.nearClipPlane = ci.NearClipAt(p.yaw, CockpitLook.Strayed);
                    var rot = t.rotation * Quaternion.Euler(ChaseCamera.MountPitch(ChaseCamera.View.Cockpit) + CockpitLook.Pitch, p.yaw, 0f);
                    PSXScreenshotTool.ShotAs(cam, $"CockpitLook/{key}_{(rhd ? "R" : "L")}_{p.name}", t.TransformPoint(eye0 + ci.LeanAt(p.yaw)), rot);
                }
                if (on) ci.PreviewHold(null);
                if (cargo != null) Object.DestroyImmediate(cargo.gameObject);
                Debug.Log($"[CockpitLook] {key} {(rhd ? "RHD" : "LHD")} shot");
            }
            CockpitLook.Reset();
            DriveSide.Override = null;
            PSXScreenshotTool.AspectOverride = 0f;
            PSXScreenshotTool.HeightOverride = 0;
            Debug.Log("[CockpitLook] done");
        }

        // ------------------------------------------------------------------
        static void Sweep(CockpitInterior ci, Transform car, Vector3 eye0, float fov, string who)
        {
            // every drawn triangle of the cabin within reach of the eye, car frame
            var tris = new List<(Vector3 a, Vector3 b, Vector3 c, string of)>();
            foreach (var mf in ci.Model.GetComponentsInChildren<MeshFilter>())
            {
                var r = mf.GetComponent<MeshRenderer>();
                if (mf.sharedMesh == null || r == null || !r.enabled || !mf.sharedMesh.isReadable) continue;
                var m = car.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                var v = mf.sharedMesh.vertices;
                for (int s = 0; s < mf.sharedMesh.subMeshCount; s++)
                {
                    var ix = mf.sharedMesh.GetTriangles(s);
                    for (int i = 0; i + 2 < ix.Length; i += 3)
                    {
                        Vector3 a = m.MultiplyPoint3x4(v[ix[i]]), b = m.MultiplyPoint3x4(v[ix[i + 1]]), c = m.MultiplyPoint3x4(v[ix[i + 2]]);
                        if (Mathf.Min((a - eye0).magnitude, (b - eye0).magnitude, (c - eye0).magnitude) < 0.75f) tris.Add((a, b, c, mf.name));
                    }
                }
            }
            float th = Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad), tw = th * 16f / 9f;
            var cuts = new SortedDictionary<string, (int n, string first)>();
            string nearest = ""; int poses = 0, bad = 0;
            foreach (float side in new[] { 1f, -1f })
            {
                float least = 9f, at = 0f; string of = "";
                for (float a = 0f; a <= CockpitLook.LimitFor(side) + 0.01f; a += 5f)
                    foreach (float tilt in new[] { -90f, -20f, 0f, 20f, 90f })
                    {
                        float yaw = a * side;
                        CockpitLook.Pose(yaw, tilt);
                        Vector3 eye = eye0 + ci.LeanAt(yaw);
                        var q = Quaternion.Inverse(Quaternion.Euler(ChaseCamera.MountPitch(ChaseCamera.View.Cockpit) + CockpitLook.Pitch, yaw, 0f));
                        float near = ci.NearClipAt(yaw, CockpitLook.Strayed);
                        poses++;
                        bool cut = false;
                        foreach (var tr in tris)
                        {
                            if (tilt == 0f && a >= 75f)
                            {
                                float d = Distance(eye, tr.a, tr.b, tr.c);
                                if (d < least) { least = d; at = yaw; of = tr.of; }
                            }
                            if (!Cut(q * (tr.a - eye), q * (tr.b - eye), q * (tr.c - eye), near, tw, th)) continue;
                            cut = true;
                            cuts.TryGetValue(tr.of, out var c0);
                            if (c0.n == 0) c0.first = $"yaw {yaw:0} tilt {CockpitLook.Tilt:0} near {near * 1000f:0} mm";
                            c0.n++; cuts[tr.of] = c0;
                        }
                        if (cut) bad++;
                    }
                nearest += $"  {(side * CockpitLook.PassengerSign > 0f ? "inboard" : "door")}: nearest {least * 100f:0.0} cm ({of}, yaw {at:0})";
            }
            string list = "";
            foreach (var kv in cuts) list += $"\n      cut: {kv.Key} x{kv.Value.n}, first at {kv.Value.first}";
            Debug.Log($"[CockpitSweep] {who}: {bad} of {poses} poses cut something; scale {ci.Current.scale:0.000} width {ci.Current.widthFit:0.000};{nearest}{list}");
        }

        static float Distance(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            var n = Vector3.Cross(b - a, c - a);
            float len = n.magnitude;
            if (len > 1e-9f)
            {
                n /= len;
                float h = Vector3.Dot(p - a, n);
                var f = p - n * h;
                if (Vector3.Dot(Vector3.Cross(b - a, f - a), n) >= 0f && Vector3.Dot(Vector3.Cross(c - b, f - b), n) >= 0f &&
                    Vector3.Dot(Vector3.Cross(a - c, f - c), n) >= 0f) return Mathf.Abs(h);
            }
            return Mathf.Min(Edge(p, a, b), Edge(p, b, c), Edge(p, c, a));
        }

        static float Edge(Vector3 p, Vector3 a, Vector3 b)
        {
            var d = b - a; float l = d.sqrMagnitude;
            float t = l > 1e-12f ? Mathf.Clamp01(Vector3.Dot(p - a, d) / l) : 0f;
            return (p - a - d * t).magnitude;
        }

        static readonly List<Vector3> poly = new List<Vector3>(), next = new List<Vector3>();
        /// <summary>Is a piece of this triangle in the picture and nearer than the near plane?</summary>
        static bool Cut(Vector3 a, Vector3 b, Vector3 c, float near, float tw, float th)
        {
            if (Mathf.Min(a.z, b.z, c.z) >= near || Mathf.Max(a.z, b.z, c.z) <= 0.002f) return false;
            poly.Clear(); poly.Add(a); poly.Add(b); poly.Add(c);
            Clip(new Vector4(0f, 0f, 1f, -0.002f)); Clip(new Vector4(0f, 0f, -1f, near));
            Clip(new Vector4(-1f, 0f, tw, 0f)); Clip(new Vector4(1f, 0f, tw, 0f));
            Clip(new Vector4(0f, -1f, th, 0f)); Clip(new Vector4(0f, 1f, th, 0f));
            return poly.Count >= 3;
        }

        static void Clip(Vector4 p)
        {
            if (poly.Count == 0) return;
            next.Clear();
            float D(Vector3 v) => v.x * p.x + v.y * p.y + v.z * p.z + p.w;
            for (int i = 0; i < poly.Count; i++)
            {
                Vector3 u = poly[i], w = poly[(i + 1) % poly.Count];
                float du = D(u), dw = D(w);
                if (du >= 0f) next.Add(u);
                if (du * dw < 0f) next.Add(Vector3.Lerp(u, w, du / (du - dw)));
            }
            poly.Clear(); poly.AddRange(next);
        }
    }
}
