using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using PSXRacing;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// Renders verification screenshots of the built scenes from a few angles
    /// without entering play mode. Triggered by "psx_screenshot.flag" at the
    /// project root, or via menu PSX Racing > Capture Screenshots.
    ///
    /// It now sweeps every circuit and, on one of them, every hour. Both of
    /// those additions fail SILENTLY when they fail — a barrier textured with
    /// the wrong JPEG, a circuit whose ground plane does not reach its own back
    /// straight, a sky gradient that turns the horizon to mud at dusk — and
    /// none of them throw. A contact sheet is the only test that catches them.
    /// </summary>
    [InitializeOnLoad]
    public static class PSXScreenshotTool
    {
        static string RootDir => Directory.GetParent(Application.dataPath).FullName;
        static string FlagPath => Path.Combine(RootDir, "psx_screenshot.flag");
        static string OutDir => Path.Combine(RootDir, "Screenshots");

        static PSXScreenshotTool()
        {
            if (File.Exists(FlagPath))
                EditorApplication.delayCall += TryCapture;
        }

        static void TryCapture()
        {
            if (!File.Exists(FlagPath)) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += TryCapture;
                return;
            }
            File.Delete(FlagPath);
            Capture();
        }

        /// <summary>
        /// PSX_SHOT_ONLY="GillespieGap,UptownLoop" in the environment restricts
        /// the per-venue pass to those ids (the hour/sky/camera/forecourt
        /// sweeps on the city circuit and the garage/neighbourhood rooms are
        /// skipped too). A headless verification that has just fixed ONE
        /// venue's kerb should not re-open thirteen scenes to look at it.
        /// Unset, or set to an empty string, means everything, as before.
        /// </summary>
        static System.Collections.Generic.HashSet<string> OnlyVenues()
        {
            string only = System.Environment.GetEnvironmentVariable("PSX_SHOT_ONLY");
            if (string.IsNullOrWhiteSpace(only)) return null;
            var set = new System.Collections.Generic.HashSet<string>();
            foreach (var s in only.Split(',', ';', ' '))
                if (!string.IsNullOrWhiteSpace(s)) set.Add(s.Trim());
            return set.Count > 0 ? set : null;
        }

        [MenuItem("PSX Racing/Capture Screenshots")]
        public static void Capture()
        {
            Directory.CreateDirectory(OutDir);
            var only = OnlyVenues();
            if (only != null)
            {
                foreach (var def in TrackCatalog.ScenedFor(EditionTarget.Current))
                    if (only.Contains(def.id)) CaptureTrack(def);
                Debug.Log("[PSXShot] Screenshots (PSX_SHOT_ONLY) written to " + OutDir);
                return;
            }
            foreach (var def in TrackCatalog.ScenedFor(EditionTarget.Current)) CaptureTrack(def);
            // The hour sweep and the camera sweep both go on the city circuit:
            // it is the one with buildings, trees, parked cars and a forecourt
            // all in shot, so it shows what an hour does to every kind of
            // surface at once.
            CaptureHours(TrackCatalog.At(TrackCatalog.CheckVenue));
            CaptureSky(TrackCatalog.At(TrackCatalog.CheckVenue));
            CaptureCameras(TrackCatalog.At(TrackCatalog.CheckVenue));
            CaptureHoodCams(TrackCatalog.At(TrackCatalog.CheckVenue));
            // The forecourt is a PLACE now — a hole in the barrier, an apron on
            // the road layer and four pump volumes — and every one of those
            // fails silently. A car that cannot get in, an apron floating over a
            // hillside, a station facing its own back wall at the road: all of
            // them build without a word and all of them are obvious in a
            // picture.
            CaptureFuelStop(TrackCatalog.At(TrackCatalog.CheckVenue));
            CaptureGarage();
            CaptureNeighborhood();
            Debug.Log("[PSXShot] Screenshots written to " + OutDir);
        }

        /// <summary>
        /// THE ROAD'S EDGE AS A CAR THAT LEFT IT SEES IT, at fixed places so a
        /// before and an after can be laid side by side (2026-09-13, "difficult
        /// to drive back onto tracks, especially mountain tracks because of
        /// their walls ... all sections of bridges should have walls").
        ///
        /// Per venue in PSX_SHOT_ONLY (all Scened venues otherwise):
        ///   edge_back_&lt;wp&gt;_&lt;side&gt; — from 3 m outside the tarmac edge at a
        ///       low eye, looking back up at the road at thirty degrees: is there
        ///       a slab face, a lip, a wall between the car and the lane?
        ///   pocket_&lt;wp&gt;_&lt;side&gt; — from 3 m BEHIND where the measured pocket
        ///       walls stood (PSX_EDGE_WP="wp:side,wp:side" adds places);
        ///   deckend_&lt;span&gt;_&lt;end&gt;_&lt;side&gt; — from the shoulder 20 m before each
        ///       deck end, looking along the edge onto the deck: does the
        ///       parapet start before the drop does?
        /// Menu: PSX Racing/Capture Road Edges.
        /// </summary>
        [MenuItem("PSX Racing/Capture Road Edges")]
        public static void CaptureEdges()
        {
            Directory.CreateDirectory(OutDir);
            string only = System.Environment.GetEnvironmentVariable("PSX_SHOT_ONLY");
            var want = string.IsNullOrEmpty(only) ? null : new HashSet<string>(only.Split(','));
            foreach (var def in TrackCatalog.ScenedFor(EditionTarget.Current))
            {
                if (want != null && !want.Contains(def.id)) continue;
                if (!File.Exists("Assets/PSXRacing/Scenes/" + def.id + ".unity")) continue;
                if (!Open(def, out var cam, out _)) continue;
                var path = Object.FindFirstObjectByType<TrackPath>();
                if (path == null || path.Count < 12) continue;
                string tag = "edge_" + def.id;
                float roadHalf = path.roadWidth * 0.5f;

                var places = new List<(int wp, float side, string kind)>();
                foreach (float f in new[] { 0.2f, 0.45f, 0.7f })
                {
                    int i = Mathf.Clamp(Mathf.RoundToInt(path.Count * f), 2, path.Count - 3);
                    places.Add((i, -1f, "back")); places.Add((i, 1f, "back"));
                }
                if (EdgePockets.TryGetValue(def.id, out var pockets))
                    foreach (var (wp, side) in pockets) places.Add((wp, side, "pocket"));
                string extra = System.Environment.GetEnvironmentVariable("PSX_EDGE_WP");
                if (!string.IsNullOrEmpty(extra))
                    foreach (var part in extra.Split(','))
                    {
                        var ws = part.Split(':');
                        if (ws.Length == 3 && ws[0] == def.id && int.TryParse(ws[1], out int w))
                            places.Add((w, ws[2] == "L" ? -1f : 1f, "pocket"));
                    }

                foreach (var (wp, side, kind) in places)
                {
                    int i = path.Wrap(wp);
                    Vector3 here = path.GetPoint(i);
                    Vector3 fwd = path.GetTangent(i);
                    Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized * side;
                    // outside the edge: 3 m past the tarmac for "back", 3 m past the
                    // barrier line for "pocket"; seated on whatever surface is there
                    float d = kind == "back" ? roadHalf + 3f : PSXRacingBuilder.WallOffsetFor(def) + 3f;
                    Vector3 foot = here + right * d;
                    float y = here.y;
                    foreach (var h in Physics.RaycastAll(foot + Vector3.up * 8f, Vector3.down, 40f))
                        if (h.normal.y > 0.5f && (y == here.y || h.point.y > y)) y = h.point.y;
                    Vector3 eye = new Vector3(foot.x, y + 0.9f, foot.z) - fwd * 2f;
                    Vector3 aim = here + fwd * 6f + Vector3.up * 0.3f;
                    Shot(cam, tag + "_" + kind + "_" + wp + "_" + (side < 0 ? "L" : "R"), eye, Quaternion.LookRotation(aim - eye));
                }

                if (def.bridges != null)
                {
                    float lap = Mathf.Max(def.LengthM, 1f);
                    for (int b = 0; b < def.bridges.Length; b++)
                    {
                        var span = def.bridges[b];
                        foreach (var (s, dir, end) in new[] { (span.x, 1f, "in"), (span.y, -1f, "out") })
                        {
                            int i = path.Wrap(Mathf.RoundToInt(Mathf.Repeat(s, lap) / path.spacing));
                            Vector3 at = path.GetPoint(i);
                            Vector3 fwd = path.GetTangent(i) * dir;
                            foreach (float side in new[] { -1f, 1f })
                            {
                                Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized * side;
                                Vector3 eye = at - fwd * 20f + right * (roadHalf - 0.5f) + Vector3.up * 1.2f;
                                Vector3 aim = at + fwd * 8f + right * (roadHalf + 1.5f) - Vector3.up * 0.6f;
                                Shot(cam, tag + "_deckend_" + b + "_" + end + "_" + (side < 0 ? "L" : "R"),
                                     eye, Quaternion.LookRotation(aim - eye));
                            }
                        }
                    }
                }
            }
            Debug.Log("[PSXShot] edge shots written to " + OutDir);
        }

        /// <summary>The longest pocket runs EdgeProbe found behind stage walls
        /// on 2026-09-13, before the DOT pass: the same places, shot again after
        /// it, are the comparison.</summary>
        static readonly Dictionary<string, (int wp, float side)[]> EdgePockets = new Dictionary<string, (int, float)[]>
        {
            { "BlueRidge", new[] { (1060, 1f), (60, 1f), (620, 1f) } },
            { "MtMitchell", new[] { (820, -1f), (1080, 1f) } },
            { "BeechGap", new[] { (150, 1f), (1190, -1f) } },
            { "BlowingRock", new[] { (720, 1f), (1940, 1f) } },
            { "LittleSwitzerland", new[] { (2140, -1f), (1380, -1f) } },
        };

        /// <summary>
        /// The garage on its own. The full pass opens six circuits, sweeps
        /// seven hours and six cameras across one of them, and takes minutes;
        /// iterating on a fixture that lives in one room should not have to pay
        /// for any of that.
        /// </summary>
        [MenuItem("PSX Racing/Capture Garage")]
        public static void CaptureGarageOnly()
        {
            Directory.CreateDirectory(OutDir);
            CaptureGarage();
            Debug.Log("[PSXShot] Garage shots written to " + OutDir);
        }

        /// <summary>The car close up, every view and every hour, on the
        /// first circuit: the paint pass's reference shots, without the
        /// eighteen-venue sweep. ~2 minutes. (This carried the "Capture Camera
        /// Views" menu item until 2026-09-28; that item is CaptureCamerasOnly
        /// now, which is what its name says.)</summary>
        [MenuItem("PSX Racing/Capture Paint Shots")]
        public static void CapturePaintOnly()
        {
            Directory.CreateDirectory(OutDir);
            var def = TrackCatalog.At(TrackCatalog.CheckVenue);
            CaptureCameras(def);
            CaptureHours(def);
            // PSX_PAINT_DEBUG=1 in the environment adds the shader's debug
            // views (see _PSXPaintDebug in PSXCarPaint.shader): when the
            // picture and the arithmetic disagree, one of them is lying and
            // these say which.
            if (!string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("PSX_PAINT_DEBUG")))
                CapturePaintDebug(def);
            Debug.Log("[PSXShot] Paint shots written to " + OutDir);
        }

        static void CapturePaintDebug(TrackCatalog.TrackDef def)
        {
            if (!Open(def, out var cam, out var player)) return;
            var t = player.transform;
            Vector3 grid = t.TransformPoint(new Vector3(3.6f, 1.6f, 6.0f));
            var rot = Quaternion.LookRotation(t.position + Vector3.up * 0.6f - grid);
            string[] names = { "ndl", "normal", "light", "reflect", "sheet" };
            for (int m = 1; m <= names.Length; m++)
            {
                Shader.SetGlobalFloat("_PSXPaintDebug", m);
                Shot(cam, "debug_" + m + "_" + names[m - 1], grid, rot);
            }
            Shader.SetGlobalFloat("_PSXPaintDebug", 0f);
        }

        /// <summary>
        /// The seven driving views on one circuit, and nothing else
        /// (tools\camera-shots.ps1).
        ///
        /// The same argument as the garage pass: the cabin overlay is a dozen
        /// fractions of the frame that can ONLY be judged by looking at the
        /// picture, and iterating on them should not cost six circuits and a
        /// seven-hour sweep per attempt. PSX_SHOT_VENUE picks another venue
        /// by id.
        /// </summary>
        [MenuItem("PSX Racing/Capture Camera Views")]
        public static void CaptureCamerasOnly()
        {
            Directory.CreateDirectory(OutDir);
            var def = TrackCatalog.At(TrackCatalog.CheckVenue);
            string only = System.Environment.GetEnvironmentVariable("PSX_SHOT_VENUE");
            if (!string.IsNullOrEmpty(only))
                foreach (var d in TrackCatalog.All) if (d.id == only) { def = d; break; }
            CaptureCameras(def);
            Debug.Log("[PSXShot] Camera-view shots of " + def.id + " written to " + OutDir);
        }

        /// <summary>
        /// A venue's named PLACES with the player's car standing on them
        /// (tools\spot-shots.ps1): PSX_SHOT_VENUE, and PSX_SHOT_SPOTS as
        /// "wp:name,wp:name" ("0:start,715:hairpin,1049:hairpin,1081:finish").
        /// At each, the car is set down on the road at that station facing the
        /// way the race runs, and shot the way CaptureCameras shoots it: the
        /// game's own chase pose at rest (ChaseCamera.SteadyPose), and from
        /// above the inside of the road there, where a hairpin's apex is - the
        /// one view that shows the shoulder, the apex pad and the walls round
        /// a switchback together. psx_spot_&lt;venue&gt;_&lt;wp&gt;_&lt;name&gt;_{chase,above}.png.
        /// </summary>
        [MenuItem("PSX Racing/Capture Spot Views")]
        public static void CaptureSpotsOnly()
        {
            Directory.CreateDirectory(OutDir);
            string venue = System.Environment.GetEnvironmentVariable("PSX_SHOT_VENUE");
            TrackCatalog.TrackDef def = null;
            foreach (var d in TrackCatalog.Scened) if (d.id == venue) { def = d; break; }
            // A held-back venue too, on the scene the stage lab last built.
            if (def == null) foreach (var d in TrackCatalog.HeldBack) if (d.id == venue) { def = d; break; }
            if (def == null) { Debug.LogError("[PSXShot] no scened or held-back venue " + venue); return; }
            if (!Open(def, out var cam, out var player)) return;
            var path = Object.FindFirstObjectByType<TrackPath>();
            if (path == null || path.Count < 4) return;
            var t = player.transform;
            // PSX_SHOT_NOON=1: the game's noon (TrackMapShots' light), for sheets against midday photographs
            if (System.Environment.GetEnvironmentVariable("PSX_SHOT_NOON") == "1")
            {
                Light sunL = null;
                foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) { sunL = l; break; }
                if (sunL != null) TimeOfDay.Apply(TimeOfDay.Noon, sunL);
                var pg = Object.FindFirstObjectByType<PSXGlobals>();
                if (pg != null) pg.Apply();
            }
            // The car's height over its own road point, kept wherever it is put.
            int home = path.NearestIndex(t.position);
            float lift = t.position.y - path.GetPoint(home).y;
            var frame = ChaseCamera.FrameOf(player);
            float keepFov = cam.fieldOfView;
            string spots = System.Environment.GetEnvironmentVariable("PSX_SHOT_SPOTS") ?? "0:start";
            foreach (var part in spots.Split(','))
            {
                // "wp:name", or "wp:name:R:12" to look from above over the
                // RIGHT (or L) side, 12 m out from the centreline - a roadside
                // that is not the inside of the bend (a fill, a fan).
                var kv = part.Split(':');
                if (!int.TryParse(kv[0].Trim(), out int wp)) continue;
                string name = kv.Length > 1 ? kv[1].Trim() : "spot";
                string sideArg = kv.Length > 2 ? kv[2].Trim().ToUpperInvariant() : "";
                float outM = kv.Length > 3 && float.TryParse(kv[3].Trim(), System.Globalization.NumberStyles.Float,
                                                              System.Globalization.CultureInfo.InvariantCulture, out float om)
                    ? om : 6f;
                int i = Mathf.Clamp(wp, 0, path.Count - 2);
                Vector3 at = path.GetPoint(i);
                Vector3 fwd = path.GetPoint(i + 1) - path.GetPoint(Mathf.Max(0, i - 1));
                fwd.y = 0f;
                fwd.Normalize();
                Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
                // In the right-hand lane, as a car on the road would be.
                Vector3 seat = at + right * (path.roadWidth * 0.25f) + Vector3.up * lift;
                t.SetPositionAndRotation(seat, Quaternion.LookRotation(fwd, Vector3.up));
                Physics.SyncTransforms();
                string tag = "spot_" + def.id + "_" + wp + "_" + name;

                ChaseCamera.SteadyPose(ChaseCamera.View.Chase, 16f / 9f, 0f, ChaseCamera.DefaultSpeedFullMps, t,
                                       frame, default, out Vector3 eye, out Quaternion eyeRot, out float eyeFov, out _);
                cam.fieldOfView = eyeFov;
                Shot(cam, tag + "_chase", eye, eyeRot);
                cam.fieldOfView = keepFov;
                // PSX_SHOT_DRIVER=1: and from the driver's eye, the way a dash camera
                // films the road (real-against-game sheets: lakelure, 2026-11-16)
                if (System.Environment.GetEnvironmentVariable("PSX_SHOT_DRIVER") == "1")
                {
                    cam.fieldOfView = 50f;
                    Shot(cam, tag + "_driver", seat + Vector3.up * 1.25f - right * 0.35f, Quaternion.LookRotation(fwd + Vector3.down * 0.03f, Vector3.up));
                    cam.fieldOfView = keepFov;
                }

                // From above and behind, over the side the road turns to: the
                // inside of the bend (the side the next stations lie on).
                Vector3 ahead = path.GetPoint(Mathf.Min(path.Count - 1, i + 3)) - at;
                float turn = Mathf.Sign(Vector3.Dot(ahead, right));
                if (Mathf.Abs(Vector3.Dot(ahead, right)) < 0.5f) turn = 1f;
                if (sideArg == "R") turn = 1f;
                else if (sideArg == "L") turn = -1f;
                Vector3 focus = at + right * (turn * outM);
                Vector3 up = at - fwd * 16f - right * (turn * 6f) + Vector3.up * (13f + Mathf.Max(0f, outM - 6f) * 0.5f);
                Shot(cam, tag + "_above", up, Quaternion.LookRotation(focus - up));

                // With a side named, the same roadside once more with the forest
                // taken away, from higher and nearer overhead: the landform
                // itself (a fill, a fan, a crest) that the trees stand on.
                if (sideArg == "R" || sideArg == "L")
                {
                    var forest = GameObject.Find("Track/Forest");
                    bool had = forest != null && forest.activeSelf;
                    if (had) forest.SetActive(false);
                    Vector3 over = at + right * (turn * (outM * 0.5f)) - fwd * 12f + Vector3.up * 18f;
                    Vector3 look = focus + fwd * 2f;
                    Shot(cam, tag + "_bare", over, Quaternion.LookRotation(look - over));
                    // And once more with the built-up surfaces tinted - a fill
                    // tail and the apex pads - which wear the ground's own
                    // texture and vanish into it otherwise.
                    var marked = new List<(MeshRenderer r, Material m)>();
                    foreach (var nm in new[] { "Track/FillTail", "Track/ApexPad" })
                    {
                        var go = GameObject.Find(nm);
                        var mr = go != null ? go.GetComponent<MeshRenderer>() : null;
                        if (mr == null || mr.sharedMaterial == null) continue;
                        var tinted = new Material(mr.sharedMaterial)
                        {
                            color = nm.EndsWith("FillTail") ? new Color(0.45f, 1f, 0.55f) : new Color(0.5f, 0.7f, 1f),
                        };
                        marked.Add((mr, mr.sharedMaterial));
                        mr.sharedMaterial = tinted;
                    }
                    Shot(cam, tag + "_marked", over, Quaternion.LookRotation(look - over));
                    foreach (var (mr, m) in marked)
                    {
                        var tmp = mr.sharedMaterial;
                        mr.sharedMaterial = m;
                        Object.DestroyImmediate(tmp);
                    }
                    if (had) forest.SetActive(true);
                }
            }
            Debug.Log("[PSXShot] Spot shots of " + def.id + " written to " + OutDir);
        }

        // ------------------------------------------------------------------
        //  One pass per circuit
        // ------------------------------------------------------------------
        static void CaptureTrack(TrackCatalog.TrackDef def)
        {
            if (!Open(def, out var cam, out var player)) return;
            string tag = def.id;
            var t = player.transform;

            // The game's own chase pose for this car at rest (ChaseCamera.Fit),
            // not a copy of numbers that drift the moment the rig is retuned.
            ChaseCamera.SteadyPose(ChaseCamera.View.Chase, 16f / 9f, 0f, ChaseCamera.DefaultSpeedFullMps, t,
                                   ChaseCamera.FrameOf(player), default,
                                   out Vector3 eye, out Quaternion eyeRot, out float eyeFov, out _);
            float keepChaseFov = cam.fieldOfView;
            cam.fieldOfView = eyeFov;
            Shot(cam, tag + "_1_chase", eye, eyeRot);
            cam.fieldOfView = keepChaseFov;

            Vector3 grid = t.TransformPoint(new Vector3(3.6f, 2.0f, 5.5f));
            Shot(cam, tag + "_2_grid34", grid,
                Quaternion.LookRotation(t.position + Vector3.up * 0.6f - grid));

            // Overview framed off the circuit's own bounds rather than a literal
            // — a fixed (40, 150, 60) was the city's middle and is 300 m off the
            // road on the airfield.
            var b = TrackCatalog.BoundsOf(def);
            float span = Mathf.Max(b.size.x, b.size.z);
            Vector3 high = b.center + new Vector3(0f, span * 0.55f, -span * 0.55f);
            // The far plane is 500 m and the fog closes just inside it, so an
            // overhead shot of a 660 m circuit is a photograph of fog — which
            // is what the first one came back as. Push both out for this
            // frame only; the
            // point of the overview is the SHAPE, and the shape is the one thing
            // the in-car views can never show.
            float keepFar = cam.farClipPlane;
            float keepNear = Shader.GetGlobalFloat("_PSXFogNear");
            float keepFogFar = Shader.GetGlobalFloat("_PSXFogFar");
            cam.farClipPlane = span * 3f;
            Shader.SetGlobalFloat("_PSXFogNear", span * 2f);
            Shader.SetGlobalFloat("_PSXFogFar", span * 3f);
            Shot(cam, tag + "_3_overview", high, Quaternion.LookRotation(b.center - high));
            cam.farClipPlane = keepFar;
            Shader.SetGlobalFloat("_PSXFogNear", keepNear);
            Shader.SetGlobalFloat("_PSXFogFar", keepFogFar);

            // Kerbside: framed off an actual piece of scenery rather than a
            // literal, because the scenery pass places them from the waypoint
            // list and a hard-coded position goes stale the next time the track
            // changes shape.
            var scenery = GameObject.Find("Track/Scenery")?.transform;
            Transform prop = null;
            if (scenery != null)
                foreach (Transform child in scenery)
                    if (child.name.StartsWith("Parked_") || child.name == "Building") { prop = child; break; }
            if (prop != null)
            {
                Vector3 kerb = prop.position + prop.right * 9f + Vector3.up * 3.2f;
                Shot(cam, tag + "_4_kerbside", kerb,
                    Quaternion.LookRotation(prop.position + Vector3.up * 0.7f - kerb));
            }

            CaptureShoulder(def, cam, tag);
            CaptureBridge(def, cam, tag);
        }

        /// <summary>
        /// The SHOULDER, from a driver's eye, a third and two thirds of the way
        /// along.
        ///
        /// Every other frame here is taken at the start line, which on a stage
        /// is a graded pad with a start apron — the one place the shoulder is
        /// supposed to be wide. "Most of the blue ridge does not have big runoff
        /// areas to drive onto" was reported against a road every existing shot
        /// photographed at its widest point. Two frames out on the route, aimed
        /// slightly down and to the side, are what shows whether the guard wall,
        /// the cut bank and the falling verge are where they should be.
        ///
        /// Every venue, not only the stages it was written for: the same two
        /// frames are the driver's-eye view of a circuit's kerb, and the
        /// street curb (a 15 cm concrete section with 2 px joints) is judged
        /// at ship resolution from exactly here — no other frame puts the
        /// edge of the road this close to the lens.
        /// </summary>
        static void CaptureShoulder(TrackCatalog.TrackDef def, Camera cam, string tag)
        {
            var path = Object.FindFirstObjectByType<TrackPath>();
            if (path == null || path.Count < 12) return;

            foreach (float f in new[] { 0.34f, 0.68f })
            {
                int i = Mathf.Clamp(Mathf.RoundToInt(path.Count * f), 1, path.Count - 3);
                Vector3 here = path.GetPoint(i);
                Vector3 fwd = (path.GetPoint(i + 2) - path.GetPoint(i)).normalized;
                Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
                // Off the centreline and a driver's height up, looking down the
                // road and 22 degrees off it: a shoulder photographed head-on is
                // a stripe two pixels tall.
                Vector3 eye = here + Vector3.up * 1.35f - right * 2.2f;
                Vector3 aim = here + fwd * 26f + right * 9f - Vector3.up * 1.2f;
                Shot(cam, tag + "_9_shoulder_" + Mathf.RoundToInt(f * 100f),
                     eye, Quaternion.LookRotation(aim - eye));
            }
        }

        /// <summary>
        /// A bridge from BESIDE and BELOW, which is the only place any of it is
        /// visible. Everything a deck can get wrong — a soffit facing the wrong
        /// way, piers standing on the wrong ground, a span that stops short of
        /// its own abutment — looks completely correct from the driving line,
        /// because from there a bridge is just road.
        /// </summary>
        static void CaptureBridge(TrackCatalog.TrackDef def, Camera cam, string tag)
        {
            if (def.bridges == null || def.bridges.Length == 0) return;
            var path = Object.FindFirstObjectByType<TrackPath>();
            if (path == null || path.Count == 0) return;

            var span = def.bridges[0];
            float lap = Mathf.Max(def.LengthM, 1f);
            float mid = Mathf.Repeat(span.x + Mathf.Repeat(span.y - span.x, lap) * 0.5f, lap);
            int i = path.Wrap(Mathf.RoundToInt(mid / path.spacing));
            Vector3 deck = path.GetPoint(i);
            Vector3 right = Vector3.Cross(Vector3.up, path.GetTangent(i)).normalized;

            // INSIDE the gorge, not out on the hillside beyond it. The floor is
            // flat for CorridorR either side of the centreline and climbs back
            // to field height over the next fifty; standing off by half the span
            // put the lens inside the hill, looking up at the underside of a
            // terrain mesh — a picture of an orange sky with a bridge in it.
            float len = Mathf.Repeat(span.y - span.x, lap);
            Vector3 eye = deck + right * 26f
                        - Vector3.up * (def.bridgeDepth * 0.55f)
                        - path.GetTangent(i) * (len * 0.32f);
            Shot(cam, tag + "_5_bridge", eye,
                 Quaternion.LookRotation(deck - Vector3.up * (def.bridgeDepth * 0.25f) - eye));
        }

        // ------------------------------------------------------------------
        //  The fuel stop
        // ------------------------------------------------------------------
        /// <summary>
        /// The forecourt from the three places that can prove it works: the
        /// approach down the road (is there a way IN?), a car's eye view at the
        /// pumps (is the tarmac under the wheels and the station facing the
        /// right way?), and from above (does the apron meet the road, or is it
        /// a slab hanging off a hillside?).
        /// </summary>
        static void CaptureFuelStop(TrackCatalog.TrackDef def)
        {
            if (!Open(def, out var cam, out _)) return;

            var scenery = GameObject.Find("Track/Scenery")?.transform;
            if (scenery == null) { Debug.LogWarning("[PSXShot] no scenery root"); return; }

            Transform station = scenery.Find("GasStation");
            Transform pump = null, apron = scenery.Find("Forecourt");
            foreach (Transform child in scenery)
                if (child.name == "Pump") { pump = child; break; }
            if (station == null || apron == null)
            {
                Debug.LogWarning("[PSXShot] no forecourt on " + def.id);
                return;
            }

            Vector3 target = pump != null ? pump.position : station.position;
            var path = Object.FindFirstObjectByType<TrackPath>();
            if (path == null) return;

            int i = path.NearestIndex(target);
            Vector3 road = path.GetPoint(i);
            Vector3 tangent = path.GetTangent(i);

            // Coming up on it, from the racing line. High enough to see over
            // the barrier: at driver height the approach is a photograph of a
            // wall, which says nothing about whether there is a way through it.
            Vector3 eye = road - tangent * 30f + Vector3.up * 5f;
            Shot(cam, def.id + "_6_pumps_approach", eye,
                 Quaternion.LookRotation(target + Vector3.up * 1.2f - eye));

            // Parked at the nozzle, at driver height.
            Vector3 bay = target + (road - target).normalized * 7f + Vector3.up * 1.5f;
            Shot(cam, def.id + "_7_pumps_bay", bay,
                 Quaternion.LookRotation(target + Vector3.up * 0.8f - bay));

            // The whole stop from above: apron, opening, station, road.
            Vector3 high = Vector3.Lerp(road, target, 0.5f) + Vector3.up * 42f - tangent * 26f;
            Shot(cam, def.id + "_8_pumps_plan", high,
                 Quaternion.LookRotation(Vector3.Lerp(road, target, 0.55f) - high));
        }

        // ------------------------------------------------------------------
        //  The walk-in garage
        // ------------------------------------------------------------------
        /// <summary>
        /// Five shots of a room whose contents do not exist until something
        /// calls Start. GarageWorld.PreviewBuild is what makes this possible at
        /// all — without it every one of these would be a photograph of an
        /// empty concrete box, which is exactly what "the garage looks fine"
        /// would then mean.
        /// </summary>
        /// <summary>
        /// YOUR STREET, from the drive and from the road.
        ///
        /// A new map, and the only two things that can be wrong with it are
        /// both pictures: whether the house you spawn on the drive of is the
        /// one you walk around in the front end, and whether the street reads
        /// as a street — houses facing it, drives meeting the kerb, cars parked
        /// where cars park. Neither is answerable from a log line.
        /// </summary>
        [MenuItem("PSX Racing/Capture Neighborhood")]
        public static void CaptureNeighborhood()
        {
            Directory.CreateDirectory(OutDir);
            const string path = "Assets/PSXRacing/Scenes/Neighborhood.unity";
            if (!File.Exists(path)) { Debug.LogWarning("[PSXShot] no neighbourhood scene"); return; }
            EditorSceneManager.OpenScene(path, OpenSceneMode.Single);

            var cam = GameObject.Find("PSXCamera")?.GetComponent<Camera>();
            var car = Object.FindFirstObjectByType<CarController>();
            if (cam == null || car == null)
            {
                Debug.LogError("[PSXShot] neighbourhood scene is missing its camera or its car");
                return;
            }
            var globals = Object.FindFirstObjectByType<PSXGlobals>();
            if (globals != null) globals.SendMessage("Apply", SendMessageOptions.DontRequireReceiver);

            var t = car.transform;
            // Beside the car on the drive rather than behind it. The car is
            // parked three metres out of its own garage facing down the drive,
            // so a chase-style eye seven metres BEHIND it is seven metres
            // inside the house — which is what the first version of this shot
            // photographed: a ceiling, and the roof of the car through a
            // doorway.
            Vector3 eye = t.position + t.right * 11f - t.forward * 4f + Vector3.up * 3.4f;
            Shot(cam, "nb_1_drive", eye,
                 Quaternion.LookRotation(t.position + Vector3.up * 0.6f - eye));

            // A NEIGHBOUR'S DRIVE, STRAIGHT UP IT, ONE PER SIDE.
            //
            // Every other frame here photographs the PLAYER'S drive, and the
            // player's house is the one the builder measures its garage door
            // on at runtime — so it was right while all fourteen neighbours
            // were wrong, and four screenshots said nothing about it. "Drive-
            // ways go to the wrong side of house" was reported by a player,
            // not caught by this tool, because this tool never looked.
            //
            // ONE PER SIDE because the two rows are turned opposite ways and
            // the bug was a SIGN: a shot of one row would have been half a
            // test. Standing at the kerb end on the drive's own centreline and
            // looking up it at door height is the whole assertion — the garage
            // door fills the middle of the frame, or it does not.
            //
            // Framed off the slab's own bounds rather than off the plot
            // arithmetic, deliberately. A camera placed by NbDriveZ would
            // follow the drive wherever the drive went, including into the
            // garden, and photograph a perfectly centred patch of lawn.
            float streetX = FindBounds("NbStreet", out var sb) ? sb.center.x : t.position.x;
            for (int want = -1; want <= 1; want += 2)
            {
                for (int p = 0; p < 40; p++)
                {
                    if (!FindBounds("NbDrive" + p, out var db)) continue;
                    int side = db.center.x >= streetX ? 1 : -1;
                    if (side != want) continue;
                    float kerbX = side > 0 ? db.min.x : db.max.x;
                    float houseX = side > 0 ? db.max.x : db.min.x;

                    Vector3 up = new Vector3(kerbX + side * 1.5f, db.max.y + 2.0f, db.center.z);
                    Shot(cam, "nb_5_garage" + (side > 0 ? "E" : "W"), up,
                         Quaternion.LookRotation(
                             new Vector3(houseX, db.max.y + 1.4f, db.center.z) - up));

                    // AND A GRAZING FRAME, for the thickness. No other shot in
                    // this pass can show it: three of them are at or above
                    // 3.2 m and the fourth is straight down, and a slab's edge
                    // is a few inches. An eye 35 cm over the lawn, off the
                    // drive's long side, looking along it, is the only camera
                    // from which "a stripe painted on the grass" and "a slab of
                    // concrete" look different.
                    // The SAME edge on both rows — the min-z one — rather than
                    // whichever the arithmetic happened to land on. The first
                    // version framed off db.max.z for both, which put the
                    // camera along the near edge on one row and across the
                    // whole drive on the other, so half the pair photographed
                    // the thing and half of it photographed a lawn.
                    Vector3 lawn = new Vector3(kerbX + side * 4f, db.max.y + 0.35f,
                                               db.min.z - 2.2f);
                    Shot(cam, "nb_6_edge" + (side > 0 ? "E" : "W"), lawn,
                         Quaternion.LookRotation(
                             new Vector3(houseX - side * 2f, db.max.y, db.min.z) - lawn));
                    break;
                }
            }

            // Down the street from head height, which is the shot that says
            // whether the neighbours read as neighbours.
            Vector3 mid = t.position + t.forward * 60f + Vector3.up * 3.4f;
            Shot(cam, "nb_2_street", mid, Quaternion.LookRotation(t.forward + Vector3.up * 0.06f));

            // And back UP it toward the house, from near the junction.
            Vector3 far = t.position + t.forward * 150f + Vector3.up * 3.2f;
            Shot(cam, "nb_3_lookback", far, Quaternion.LookRotation(-t.forward + Vector3.up * 0.05f));

            // The whole plan, from above, with the fog pushed back: the one
            // frame that shows the street IS a street rather than a row of
            // houses in a field.
            float keepFar = cam.farClipPlane;
            float keepNear = Shader.GetGlobalFloat("_PSXFogNear");
            float keepFogFar = Shader.GetGlobalFloat("_PSXFogFar");
            cam.farClipPlane = 900f;
            Shader.SetGlobalFloat("_PSXFogNear", 600f);
            Shader.SetGlobalFloat("_PSXFogFar", 900f);
            Vector3 high = t.position + t.forward * 80f + Vector3.up * 150f;
            Shot(cam, "nb_4_plan", high, Quaternion.LookRotation(Vector3.down, t.forward));
            cam.farClipPlane = keepFar;
            Shader.SetGlobalFloat("_PSXFogNear", keepNear);
            Shader.SetGlobalFloat("_PSXFogFar", keepFogFar);

            Debug.Log("[PSXShot] neighbourhood shots written to " + OutDir);
        }

        /// <summary>
        /// World bounds of a named object's renderers, or false if the scene
        /// has no such object.
        ///
        /// Renderers rather than the transform, because everything this tool
        /// wants to frame is a generated mesh whose GameObject sits at the
        /// centre of a slab it says nothing about the size of.
        /// </summary>
        static bool FindBounds(string name, out Bounds bounds)
        {
            bounds = new Bounds();
            var go = GameObject.Find(name);
            if (go == null) return false;
            bool any = false;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                if (any) bounds.Encapsulate(r.bounds);
                else { bounds = r.bounds; any = true; }
            }
            return any;
        }

        static void CaptureGarage()
        {
            const string path = "Assets/PSXRacing/Scenes/Garage.unity";
            if (!File.Exists(path)) { Debug.LogWarning("[PSXShot] no garage scene"); return; }
            EditorSceneManager.OpenScene(path, OpenSceneMode.Single);

            var cam = GameObject.Find("PSXCamera")?.GetComponent<Camera>();
            var world = Object.FindFirstObjectByType<PSXRacing.OnFoot.GarageWorld>();
            if (cam == null || world == null)
            {
                Debug.LogError("[PSXShot] garage scene is missing its camera or its world");
                return;
            }

            SeedDemoCareer();

            var globals = Object.FindFirstObjectByType<PSXGlobals>();
            if (globals != null) globals.SendMessage("Apply", SendMessageOptions.DontRequireReceiver);
            world.PreviewBuild();

            // Standing inside the door, which is where a player arrives.
            Shot(cam, "garage_1_entry", new Vector3(0f, 1.62f, -6.4f), Quaternion.Euler(3f, 0f, 0f));
            // OUT ON THE DRIVE, LOOKING BACK AT THE HOUSE — the walk up your
            // own driveway, and the only view in this pass that is outdoors at
            // all. Every other frame here is inside the room, so the drive,
            // the yard and the street had no picture between them: "driveways
            // do not have any depth/thickness" was reported about a slab this
            // tool had never photographed. Eye deliberately low and off the
            // drive's centreline, because a few inches of concrete edge is
            // only visible at a grazing angle.
            //
            // FRAMED OFF THE SLAB, not off the builder's constants. Those are
            // FALLBACKS — GarageSceneBuilder measures the garage door on the
            // instantiated model and the whole lot keys off the result, which
            // this build logs as x = -3.56 against a fallback of +4.45. A
            // camera aimed at the literal would photograph the far side of the
            // garden and call it a driveway.
            if (FindBounds("Driveway", out var gd))
            {
                Vector3 onDrive = new Vector3(gd.center.x - 3.2f, gd.max.y + 1.5f, gd.min.z - 1.5f);
                Shot(cam, "garage_0_drive", onDrive,
                     Quaternion.LookRotation(
                         new Vector3(gd.center.x, gd.max.y + 1.3f, gd.max.z) - onDrive));
            }
            // THE YARD, from the kerb: the cars that are not in the garage or
            // on the drive stand on the front lawn now (CarWhere's GARAGE /
            // DRIVEWAY / YARD, in bay order), and nothing else here looks at
            // the lawn at all. Framed off the slab for the reason above — the
            // lot is laid out from a MEASURED garage door.
            if (FindBounds("Driveway", out var yd))
            {
                Vector3 kerb = new Vector3(yd.center.x + 2f, 3.4f, yd.min.z - 7f);
                Shot(cam, "garage_9_yard", kerb,
                     Quaternion.LookRotation(new Vector3(yd.center.x, 0.6f, yd.max.z - 4f) - kerb));
            }
            // Down the row of bays from the corner.
            Shot(cam, "garage_2_bays", new Vector3(-9.4f, 1.62f, -1.2f), Quaternion.Euler(3f, 38f, 0f));
            // The parts rack, from where you would stand to read it.
            Shot(cam, "garage_3_rack", new Vector3(-7.2f, 1.62f, 0f), Quaternion.Euler(6f, -90f, 0f));
            // Tool board and bench on the opposite wall.
            Shot(cam, "garage_4_bench", new Vector3(7.4f, 1.62f, 0f), Quaternion.Euler(4f, 90f, 0f));
            // Under the strip lights looking down the room, so the plan reads.
            Shot(cam, "garage_5_wide", new Vector3(0f, 4.1f, -7.4f), Quaternion.Euler(26f, 0f, 0f));

            // The two shots the raise gear exists to be checked by. Bays run
            // along X at 4.2 m spacing from -8.4, so the second car is at -4.2
            // and the third at 0 — the demo career leaves those two up.
            //
            // Standing beside a car on stands, and then UNDER the one on the
            // lift. Every way this feature fails is visible only from here: a
            // car floating over stands that are too short, a lift arm through a
            // sill, or a raise so low that the head-height camera is inside the
            // floorpan.
            Vector3 standsEye = new Vector3(-6.5f, 1.62f, 1.9f);
            Shot(cam, "garage_6_stands", standsEye,
                 Quaternion.LookRotation(new Vector3(-4.2f, 0.7f, 4.4f) - standsEye));
            Vector3 underEye = new Vector3(0f, 1.55f, 6.6f);
            Shot(cam, "garage_7_underlift", underEye,
                 Quaternion.LookRotation(new Vector3(0f, 2.0f, 3.4f) - underEye));

            // UPSTAIRS, AT THE BED — the one interaction in this house that is
            // on the other storey, and the one nothing here had ever
            // photographed. Sleeping is offered by looking at a bed, so whether
            // it works is a question about a picture: the aim point sits in the
            // air over the pillows to clear the mattress collider, and too high
            // reads as a prompt hanging off the ceiling.
            //
            // FRAMED OFF THE ANCHOR the builder measured, never off a typed
            // coordinate: the house is scaled by its own door heights and seated
            // by its own garage door, so no number about a bedroom is known
            // until both have run. Which SIDE of the bed is the open side of its
            // room is not known even then, so the eight approaches are tried and
            // the first one that can see the bed is the one photographed —
            // the same question FootInteractor asks, asked with a camera.
            if (world.beds != null && world.beds.Length > 0 && world.beds[0] != null)
            {
                Vector3 aim = world.beds[0].position;
                for (int a = 0; a < 8; a++)
                {
                    float rad = a * Mathf.PI * 0.25f;
                    Vector3 eye = aim + new Vector3(Mathf.Cos(rad), 0.15f, Mathf.Sin(rad)) * 1.9f;
                    if (Physics.Linecast(eye, aim)) continue;
                    Shot(cam, "garage_8_bed", eye, Quaternion.LookRotation(aim - eye));
                    break;
                }
            }

            LifeSimManager.DeleteSave();
        }

        /// <summary>
        /// A career with enough in it that the garage has something to show:
        /// three cars, a stocked tool board and parts bought. A new save has one
        /// car, a floor jack and nothing on the rack, which photographs as a
        /// room with a bug in it rather than as an empty one.
        /// </summary>
        static void SeedDemoCareer()
        {
            LifeSimManager.DeleteSave();
            LifeSimManager.StartNewGame("TEST", 27, 3);
            LifeRules.SeedFallbackCar(LifeSimManager.State);
            var s = LifeSimManager.State;
            s.money = 9400;
            s.garageSlots = 4;

            if (CarCatalog.Ready && CarCatalog.All.Count > 3)
            {
                CarMarket.MakeOwnedCar(s, CarCatalog.All[1], 84, 62000f, 7800);
                CarMarket.MakeOwnedCar(s, CarCatalog.All[2], 61, 118000f, 3200);
            }
            // Enough cars that the YARD has some in it: the garage takes one,
            // the drive one, and the lawn the rest.
            if (CarCatalog.Ready && CarCatalog.All.Count > 40)
            {
                s.garageSlots = 8;
                foreach (int pick in new[] { 9, 17, 25, 33 })
                    CarMarket.MakeOwnedCar(s, CarCatalog.All[pick], 70, 40000f,
                                           CarCatalog.All[pick].price);
            }

            var car = s.ActiveCar;
            if (car != null)
            {
                car.engine = 74f; car.tires = 52f; car.carHP = 66f; car.fuel = 38f;
                car.upPower = 2; car.upTires = 1; car.upSuspension = 1;
            }

            Toolbox.Buy(s, Toolbox.Lamp);
            Toolbox.Buy(s, Toolbox.Impact);
            Toolbox.Buy(s, Toolbox.Scope);

            // A lift, and two of the three cars up in the air — one on stands
            // and one on the lift. The raise gear is spawned from the SAVE at
            // PreviewBuild time, so a demo career with every car sat on the
            // floor photographs a room where none of it exists, which is
            // indistinguishable from a room where it is broken.
            s.tools.Add(Toolbox.Lift);
            s.tools.Add(Toolbox.Jack);
            if (s.cars.Count > 1) Toolbox.SetRaise(s, s.cars[1], Toolbox.Raise.Stands);
            if (s.cars.Count > 2) Toolbox.SetRaise(s, s.cars[2], Toolbox.Raise.Lift);
            LifeSimManager.Save();
        }

        // ------------------------------------------------------------------
        //  Every hour, on one circuit
        // ------------------------------------------------------------------

        /// <summary>
        /// The SKY, at every hour, framed on the sky.
        ///
        /// The hour sweep next door frames the car, so the sky is a strip along
        /// the top of it — enough to see the colour, nowhere near enough to see
        /// whether it is any good. And the one thing that has to be checked
        /// cannot be checked from an arbitrary heading at all: the panorama is
        /// spun so its baked sun lands where the directional light actually is,
        /// and a sign error there is invisible unless you are LOOKING AT THE
        /// SUN. So each hour is shot twice, once down the sun's own azimuth and
        /// once with it behind the camera. The sun has to be in the middle of
        /// the first frame and absent from the second.
        /// </summary>
        static void CaptureSky(TrackCatalog.TrackDef def)
        {
            if (!Open(def, out var cam, out var player)) return;
            var sun = GameObject.Find("Sun")?.GetComponent<Light>();
            var t = player.transform;
            // Up off the deck and tilted 12 degrees above level: high enough
            // that the bonnet and the barrier are out of it, low enough that
            // the horizon stays in — the horizon is where the sky has to agree
            // with the fog, which is half of what these frames are for.
            Vector3 eye = t.position + Vector3.up * 3.2f;

            for (int h = 0; h < TimeOfDay.Count; h++)
            {
                var hour = TimeOfDay.At(h);
                TimeOfDay.Apply(h, sun);
                var globals = Object.FindFirstObjectByType<PSXGlobals>();
                if (globals != null) globals.SendMessage("Apply", SendMessageOptions.DontRequireReceiver);

                Vector3 toSun = sun != null ? -sun.transform.forward
                                            : -(Quaternion.Euler(hour.sunEuler) * Vector3.forward);
                Vector3 flat = new Vector3(toSun.x, 0f, toSun.z);
                if (flat.sqrMagnitude < 1e-6f) flat = Vector3.forward;
                flat.Normalize();

                string tag = "sky_" + h + "_" + hour.name.ToLower();
                Shot(cam, tag + "_sunward", eye,
                     Quaternion.LookRotation(flat + Vector3.up * 0.21f));
                Shot(cam, tag + "_away", eye,
                     Quaternion.LookRotation(-flat + Vector3.up * 0.21f));
            }
        }
        static void CaptureHours(TrackCatalog.TrackDef def)
        {
            if (!Open(def, out var cam, out var player)) return;
            var sun = GameObject.Find("Sun")?.GetComponent<Light>();
            var t = player.transform;

            // Nothing on a car is built until Start runs, so outside play mode
            // the grid has no lamps at all. Build them here or the whole point
            // of a night shot is missing from it.
            foreach (var lights in Object.FindObjectsByType<CarLights>(FindObjectsSortMode.None))
                lights.PreviewBuild(false);

            for (int h = 0; h < TimeOfDay.Count; h++)
            {
                var hour = TimeOfDay.At(h);
                TimeOfDay.Apply(h, sun);
                // PSXGlobals pushes to the shaders from Update, which does not
                // run outside play mode — so push it by hand.
                var globals = Object.FindFirstObjectByType<PSXGlobals>();
                if (globals != null) globals.SendMessage("Apply", SendMessageOptions.DontRequireReceiver);
                // Same story for the toggles the hour drives: their components
                // are asleep in edit mode, so drive the renderers directly.
                SetNightGlow(hour.lightsOn);
                foreach (var lights in Object.FindObjectsByType<CarLights>(FindObjectsSortMode.None))
                    lights.PreviewBuild(hour.lightsOn);
                // The cluster is one of the things the hour drives: white
                // printed dials by day, the chosen bulb once the street lights
                // are on. In play it rebuilds itself the frame the hour turns
                // over; here nothing calls Update, so every hour in the sweep
                // came back wearing the palette of whatever hour the scene was
                // baked at.
                foreach (var c in Object.FindObjectsByType<GaugeCluster>(FindObjectsSortMode.None))
                    c.Build();
                foreach (var hud in Object.FindObjectsByType<RaceHUD>(FindObjectsSortMode.None))
                    HudOnTop.Apply(hud.gameObject);

                Vector3 eye = t.position - t.forward * 8f + Vector3.up * 2.6f;
                var chaseRot = Quaternion.LookRotation(t.position + Vector3.up * 0.8f + t.forward * 20f - eye);
                Shot(cam, "hour_" + h + "_" + hour.name.ToLower(), eye, chaseRot);

                // Three-quarter front, every hour: the one view that shows a
                // lit side AND a shadow side of the same car at once, which
                // is the whole question the paint has to answer.
                Vector3 grid = t.TransformPoint(new Vector3(3.6f, 1.6f, 6.0f));
                Shot(cam, "hour_" + h + "_" + hour.name.ToLower() + "_34", grid,
                    Quaternion.LookRotation(t.position + Vector3.up * 0.6f - grid));

                // The brake lights, on a picture. PreviewBuild's brake flag
                // holds the pedal down; one daylight hour and one dark one,
                // because the lamps are the same either way and the
                // question is only whether they are visible.
                if (h == TimeOfDay.Noon || h == TimeOfDay.Dusk)
                {
                    foreach (var lights in Object.FindObjectsByType<CarLights>(FindObjectsSortMode.None))
                        lights.PreviewBuild(hour.lightsOn, brake: true);
                    Shot(cam, "hour_" + h + "_" + hour.name.ToLower() + "_brake", eye, chaseRot);
                    foreach (var lights in Object.FindObjectsByType<CarLights>(FindObjectsSortMode.None))
                        lights.PreviewBuild(hour.lightsOn, brake: false);
                }

                // From in front, once the lamps are lit. Whether a headlight
                // quad ends up buried in the bodywork, or its beam lands under
                // the car instead of down the road, is only visible from here.
                if (!hour.lightsOn) continue;
                Vector3 front = t.position + t.forward * 11f + Vector3.up * 1.7f;
                Shot(cam, "hour_" + h + "_" + hour.name.ToLower() + "_front", front,
                    Quaternion.LookRotation(t.position + Vector3.up * 0.7f - front));
            }
        }

        // ------------------------------------------------------------------
        //  Every camera view
        // ------------------------------------------------------------------
        /// <summary>
        /// One frame from each of the six driving views, framed through
        /// ChaseCamera's own offset and FOV tables rather than through a copy
        /// of them. A mounted camera can only be wrong visually — a lens inside
        /// the windscreen, a bumper cam clipping through its own nose, a bonnet
        /// that fills two thirds of the frame — and none of it throws.
        ///
        /// The chase views are reconstructed geometrically instead of by
        /// running the follow code: that code lerps by Time.deltaTime, which is
        /// zero outside play mode, so the rig would never leave the car. They
        /// go through ChaseCamera.SteadyPose — the pose Follow converges on —
        /// so a retune of the rig moves these shots with it. (They used to be a
        /// literal copy of the old 5.4 / 1.8 / 0.9 rig.) At rest and 16:9: the
        /// framing at speed and on a phone is PSX Racing/Camera Framing Probe.
        /// </summary>
        static void CaptureCameras(TrackCatalog.TrackDef def)
        {
            if (!Open(def, out var cam, out var player)) return;
            var box = player.GetComponent<BoxCollider>();
            Vector3 c = box != null ? box.center : new Vector3(0f, 0.72f, 0.05f);
            Vector3 s = box != null ? box.size : new Vector3(1.72f, 1.0f, 4.1f);
            var t = player.transform;
            float keepFov = cam.fieldOfView;
            float keepNear = cam.nearClipPlane;
            const float baseFOV = 58f;

            Vector3 fwd = t.forward; fwd.y = 0f;
            fwd = fwd.sqrMagnitude > 0.01f ? fwd.normalized : Vector3.forward;
            float fit = Mathf.Clamp(s.z / 4.1f, 0.9f, 1.3f);
            var frame = ChaseCamera.FrameOf(player);

            var keepView = ChaseCamera.Current;
            foreach (ChaseCamera.View v in System.Enum.GetValues(typeof(ChaseCamera.View)))
            {
                // Two things now decide what to draw from which view is
                // CURRENT rather than from being handed one: the cabin overlay,
                // which only exists in the cockpit, and the binnacle, which is
                // one big rev counter there and two dials everywhere else.
                // Neither runs its own Update in edit mode, so both are driven
                // by hand here — otherwise the cockpit shot is the only one of
                // the seven that does not show what the game shows.
                ChaseCamera.PreviewView(v);
                foreach (var gc in Object.FindObjectsByType<GaugeCluster>(FindObjectsSortMode.None))
                    gc.Build();
                foreach (var cv in Object.FindObjectsByType<CockpitView>(FindObjectsSortMode.None))
                    cv.PreviewShow(v == ChaseCamera.View.Cockpit);
                foreach (var h in Object.FindObjectsByType<RaceHUD>(FindObjectsSortMode.None))
                    HudOnTop.Apply(h.gameObject);
                Canvas.ForceUpdateCanvases();

                cam.fieldOfView = ChaseCamera.ViewFOV(v, baseFOV);
                // The mounted views tighten the near plane in the game, so they
                // have to tighten it here. A reference shot taken through a
                // different near plane than the build uses is the one shot that
                // cannot show the failure it exists to catch.
                cam.nearClipPlane = ChaseCamera.ViewNearClip(v, keepNear);
                Vector3 pos;
                Quaternion rot;
                switch (v)
                {
                    case ChaseCamera.View.Chase:
                    case ChaseCamera.View.Close:
                        ChaseCamera.SteadyPose(v, 16f / 9f, 0f, ChaseCamera.DefaultSpeedFullMps, t, frame, default,
                                               out pos, out rot, out float chaseFov, out _);
                        cam.fieldOfView = chaseFov;
                        break;
                    case ChaseCamera.View.TopDown:
                        float h = 14f * fit;
                        pos = t.position + Vector3.up * h + fwd * (h * 0.16f);
                        rot = Quaternion.LookRotation(Vector3.down, fwd);
                        break;
                    default:
                        var shell = player.GetComponent<CarBody>();
                        pos = t.TransformPoint(ChaseCamera.MountOffset(
                            v, c, s, shell != null ? shell.Def : null));
                        rot = t.rotation * Quaternion.Euler(ChaseCamera.MountPitch(v), 0f, 0f);
                        break;
                }
                Shot(cam, "cam_" + (int)v + "_" + v.ToString().ToLower(), pos, rot);
            }
            ChaseCamera.PreviewView(keepView);
            cam.fieldOfView = keepFov;
            cam.nearClipPlane = keepNear;
        }

        /// <summary>
        /// The bonnet camera on four deliberately different shells.
        ///
        /// Where the cowl sits is MEASURED off each body mesh, and every way
        /// that measurement can be wrong produces a picture rather than an
        /// error: a lens inside the cabin, or one hanging out over the front
        /// bumper with no bonnet in shot at all. Two versions of the scan
        /// shipped past a numeric check and were only obviously wrong here.
        ///
        /// The five are chosen as the extremes the scan has to survive: the
        /// longest bonnet in the pack, the shortest, a cab-over with no bonnet,
        /// the reference FD, and the GTO — which is the car that was reported
        /// with the lens inside its own engine bay, so it stays in the set.
        /// </summary>
        static void CaptureHoodCams(TrackCatalog.TrackDef def)
        {
            if (!Open(def, out var cam, out var player)) return;
            var body = player.GetComponent<CarBody>();
            var box = player.GetComponent<BoxCollider>();
            if (body == null || box == null) return;

            float keepFov = cam.fieldOfView;
            float keepNear = cam.nearClipPlane;
            cam.fieldOfView = ChaseCamera.ViewFOV(ChaseCamera.View.Hood, 58f);
            cam.nearClipPlane = ChaseCamera.ViewNearClip(ChaseCamera.View.Hood, keepNear);

            foreach (string key in new[] { "daytona_69", "euro_hatch", "classic_van", "rx7_fd", "gto_66" })
            {
                var shell = CarModelLibrary.Load(key);
                if (shell == null) continue;
                body.Apply(shell, 0);

                var t = player.transform;
                Vector3 pos = t.TransformPoint(ChaseCamera.MountOffset(
                    ChaseCamera.View.Hood, box.center, box.size, shell));
                Shot(cam, "hood_" + key, pos,
                     t.rotation * Quaternion.Euler(ChaseCamera.HoodFor(box.center, box.size, shell).pitch, 0f, 0f));
            }
            cam.fieldOfView = keepFov;
            cam.nearClipPlane = keepNear;
        }

        /// <summary>
        /// The street lamps for an edit-mode frame, lit the way the GAME
        /// lights them (2026-09-21, the NFS night pass).
        ///
        /// This used to switch on every renderer under every NightGlow, which
        /// was the whole lamp: a glow quad at the head and a 16 m additive
        /// "Pool" disc on the road. Both are retired now — the pool is a real
        /// per-pixel light in the StreetLights table and the head is a
        /// camera-facing halo — and NightGlow makes that conversion in its
        /// Awake, which never runs outside play mode (it is not
        /// ExecuteAlways). Enabling the renderers here therefore brought the
        /// RETIRED look straight back into every night reference shot, with
        /// no pool light and no halo: psx_hour_6_night, FogShots, and the
        /// night-look instruments themselves would all have measured the
        /// picture the pass exists to replace.
        ///
        /// PreviewAll runs the same conversion by hand for every NightGlow in
        /// the loaded scenes — idempotent, because CaptureHours calls this
        /// once per hour and a second registration of the same heads would
        /// stack two lamps on every post — and then SetAll(lit), which is
        /// also what switches the STREET kind of the lamp table on.
        /// </summary>
        internal static void SetNightGlow(bool lit) => NightGlow.PreviewAll(lit);

        // ------------------------------------------------------------------
        internal static bool Open(TrackCatalog.TrackDef def, out Camera cam, out GameObject player)
        {
            cam = null; player = null;
            string path = "Assets/PSXRacing/Scenes/" + def.id + ".unity";
            if (!File.Exists(path)) { Debug.LogError("[PSXShot] missing scene " + path); return false; }
            // Always reopen, even if it is already the active scene: the hour
            // sweep and the CarLights preview both leave the scene dirty, and a
            // second pass over a scene already carrying lamps would double them.
            EditorSceneManager.OpenScene(path, OpenSceneMode.Single);

            player = GameObject.Find("RX-7 Player");
            cam = GameObject.Find("PSXCamera")?.GetComponent<Camera>();
            if (cam == null || player == null)
            {
                Debug.LogError("[PSXShot] scene objects missing in " + def.id);
                return false;
            }
            var globals = Object.FindFirstObjectByType<PSXGlobals>();
            // (bldg144-1225) A box fed from the repository opens the scene as committed in August: its corners snap to whole pixels (sky
            // through every joint of a wall, black dashes along every trim: no player has seen that since) and its fog is 1.4 times nearer.
            // The scenes in the shipped programs say 0 and, in the city, 1.4 (read from PC142's level files).
            if (globals != null && globals.vertexSnap)
            {
                Debug.LogWarning("[PSXShot] " + def.id + ": the OLD scene of the repository, not a built one; corner snapping off" + (def.stage ? "" : ", fog as in the game"));
                globals.vertexSnap = false; if (!def.stage) globals.fogScale = PSXRacingBuilder.CircuitFogScale;
            }
            if (globals != null) globals.SendMessage("Apply", SendMessageOptions.DontRequireReceiver);
            // The instrument cluster builds itself in Start, and Start does not
            // run outside play mode — so without this every reference shot of
            // this game comes back with the bottom third of the HUD empty, which
            // is the one part of it that is new.
            foreach (var c in Object.FindObjectsByType<GaugeCluster>(FindObjectsSortMode.None))
                c.Build();
            // The race map builds itself on the first Update, which never
            // comes here; a reference shot without it would be a shot of
            // the HUD the game does not show.
            foreach (var h in Object.FindObjectsByType<RaceHUD>(FindObjectsSortMode.None))
            {
                h.PreviewMap();
                HudOnTop.Apply(h.gameObject);
            }
            // And the cabin, which is the same story with the opposite default:
            // it builds itself visible and only Update hides it, so every shot
            // in every sweep would be taken through a dashboard.
            foreach (var cv in Object.FindObjectsByType<CockpitView>(FindObjectsSortMode.None))
                cv.PreviewShow(false);

            // A ScreenSpaceOverlay canvas is composited onto the DISPLAY, not
            // rendered by any camera, so it does not exist as far as a
            // RenderTexture capture is concerned. The cluster moved onto one of
            // those when it left the framebuffer, and every reference shot of
            // this game would otherwise come back with no instruments in it —
            // the exact fault the Build() call above was added to fix, returning
            // by a different door. Point them at the shot camera for the
            // duration; the scene is reopened per circuit and never saved.
            //
            // CAVEAT for anyone reading the output: a cluster captured this way
            // is rasterised at the SHOT's line count, not at the device
            // resolution it actually ships at, so it will look coarser here than
            // it does on a phone. Judge the instruments from
            // `PSX Racing/Preview Touch Control Panel`, which renders them on
            // their own canvas at the reference resolution. These shots are for
            // "are they there and in the right place".
            //
            // EXCEPT the display canvas. That one exists to show the
            // framebuffer, and outside play mode PSXCameraOutput.OnEnable never
            // ran — so its RawImage has no texture and draws as flat white.
            // Pulled in front of the shot camera it painted a white rectangle
            // over two thirds of EVERY reference shot in this project, which is
            // what the pass had been quietly producing since the cluster moved
            // onto an overlay: a set of pictures of a white box.
            var output = Object.FindFirstObjectByType<PSXCameraOutput>();
            var displayCanvas = output != null && output.display != null
                ? output.display.canvas : null;
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (c.renderMode != RenderMode.ScreenSpaceOverlay) continue;
                if (c == displayCanvas) continue;
                c.renderMode = RenderMode.ScreenSpaceCamera;
                c.worldCamera = cam;
                c.planeDistance = 1f;
            }
            Canvas.ForceUpdateCanvases();
            return true;
        }

        /// <summary>
        /// The framebuffer the GAME renders into: 240 lines, width from the
        /// display. See PSXCameraOutput — the line count is the era, and the
        /// HUD canvas is ConstantPixelSize on that same camera, so HUD elements
        /// are sized in these pixels and nothing else.
        ///
        /// This used to shoot 640x480, and that is not a smaller version of the
        /// game, it is a DIFFERENT one: at 480 lines the instrument cluster
        /// covered a fifth of the frame and at the real 240 it covers two
        /// fifths. Every reference shot of the HUD was half the size it ships
        /// at, which is exactly the sort of thing reference shots exist to
        /// prevent.
        /// </summary>
        /// <summary>Read off the scene's own PSXCameraOutput, so a change to
        /// the shipped resolution moves the reference shots with it instead of
        /// leaving them a record of a version nobody plays.</summary>
        static int ShotHeight
        {
            get
            {
                if (HeightOverride > 0) return HeightOverride;
                var o = Object.FindFirstObjectByType<PSXCameraOutput>();
                return o != null ? Mathf.Clamp(o.height, 120, 720) : 240;
            }
        }
        static int ShotWidth => Mathf.RoundToInt(ShotHeight * (AspectOverride > 0f ? AspectOverride : 16f / 9f)) & ~1;
        /// <summary>A tool shooting another screen shape (CockpitInteriorShots'
        /// phone frame) sets this for the duration; 0 = 16:9.</summary>
        internal static float AspectOverride;
        /// <summary>A review tool's frame height for the duration (c7roads: 1080 to judge edges); 0 = the game's.</summary>
        internal static int HeightOverride;
        /// <summary>Nearest-neighbour blow-up for the PNG only, and only while
        /// the framebuffer is small enough to need it. The picture is the
        /// game's either way; point-doubling adds no information and hides
        /// none.</summary>
        static int ShotScale => ShotHeight >= 400 ? 1 : 2;

        internal static void Shot(Camera cam, string name, Vector3 pos, Quaternion rot) =>
            ShotAs(cam, "psx_" + name, pos, rot);

        /// <summary>
        /// <see cref="Shot"/>, written to Screenshots\&lt;fileName&gt;.png with no
        /// "psx_" in front: the night-look instruments name their frames
        /// nl_&lt;venue&gt;_&lt;spot&gt;_&lt;hour&gt; so one glob hands exactly that set to
        /// the stats script, and nothing else in the folder matches it.
        /// </summary>
        internal static void ShotAs(Camera cam, string fileName, Vector3 pos, Quaternion rot)
        {
            var oldPos = cam.transform.position;
            var oldRot = cam.transform.rotation;
            cam.transform.SetPositionAndRotation(pos, rot);

            var rt = new RenderTexture(ShotWidth, ShotHeight, PlatformProfile.PC ? 32 : 24, RenderTextureFormat.ARGB32)
            {
                filterMode = FilterMode.Point,
            };
            rt.Create();
            var request = new RenderPipeline.StandardRequest();
            bool lensSet = false;
            if (RenderPipeline.SupportsRenderRequest(cam, request))
            {
                // THE LAMPS FOR THIS EYE. The street-lamp table holds the
                // twelve lamps that matter to ONE camera, and every caller of
                // this has just moved the camera — the table was last filled
                // for wherever it stood before, which on a sweep is the
                // previous shot, a hundred metres away. StreetLights also
                // fills it from beginCameraRendering for whichever camera is
                // drawing, which covers this render request too; this is the
                // belt to those braces, and it is also the only push a tool
                // gets on an editor whose hook has not been installed yet.
                StreetLights.Push(pos, rot * Vector3.forward);
                // THE 16-BIT TEXELS DECODED (the colour pass, C1b). Edit mode
                // has no sceneLoaded, so nothing else has told the materials
                // of the scene this tool just opened (or the car it just
                // dressed) that their textures arrive undecoded; the editor
                // hook does it before every edit-mode camera render too, and
                // this is the belt to it. The count goes in the sidecar.
                PSXTexDecode.StampAll();
                ShotSidecar.Pending["texDecode"] = PSXTexDecode.CountDecoding();
                // THE LENS, when the environment asks for it. The lens is a
                // URP pass on the base camera (SpeedBlurFeature's LensPass),
                // not a Blit property, so a shot that wants droplets has to
                // say so to LensFx with THIS camera before the render. A
                // caller that already did (NightLookShots) is left alone;
                // PSX_LENS_RAIN / PSX_LENS_DIRT / PSX_LENS_TIME let any other
                // sweep (paint-shots, fog-shots) be taken through a wet lens
                // without a line of code.
                lensSet = LensFromEnvironment(cam);
                request.destination = rt;
                RenderPipeline.SubmitRenderRequest(cam, request);
                if (lensSet) LensFx.PreviewSet(null, 0f, 0f, 0f, 0f);

                // THE EMITTER MASK (the colour pass, C4): the camera's own
                // frame carries it in its alpha, and PSX/Blit's halation glows
                // by it. How much of the frame claims to be a light source
                // goes in the sidecar, so a play-check can compare it as well
                // as the colour; PSX_SHOT_ALPHA=1 also writes it as a picture.
                EmitterStats(rt, fileName);

                // THROUGH THE DITHER. The game shows this buffer through
                // PSX/Blit (5-bit quantize, Bayer dither); a shot that skips
                // that pass is a picture of a renderer the player does not
                // have — and the pass is exactly where the darks are decided.
                var shown = Dithered(rt);
                var prev = RenderTexture.active;
                RenderTexture.active = shown;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                if (shown != rt) { shown.Release(); Object.DestroyImmediate(shown); }

                var big = PointDouble(tex);
                // The eye, for the sidecar: two frames are one shot only if
                // this matches too.
                ShotSidecar.Pending["camera"] = new Dictionary<string, object>
                {
                    ["pos"] = pos, ["euler"] = rot.eulerAngles, ["fov"] = cam.fieldOfView,
                    ["width"] = big.width, ["height"] = big.height, ["framebuffer"] = new Vector2(rt.width, rt.height),
                };
                ShotSidecar.WritePng(Path.Combine(OutDir, fileName + ".png"), big.EncodeToPNG());
                if (big != tex) Object.DestroyImmediate(big);
                Object.DestroyImmediate(tex);
            }
            else Debug.LogWarning("[PSXShot] RenderRequest unsupported");

            rt.Release();
            Object.DestroyImmediate(rt);
            cam.transform.SetPositionAndRotation(oldPos, oldRot);
        }

        /// <summary>
        /// The render's ALPHA - the emitter mask (Shaders/PSXTone.cginc) - in
        /// numbers for the sidecar ("emitAlpha": the share of the frame over
        /// 0.02 and over 0.5, and the mean), and with PSX_SHOT_ALPHA=1 as a
        /// grey picture beside the frame (&lt;name&gt;_alpha.png, no sidecar,
        /// so no measuring tool mistakes it for a frame).
        /// </summary>
        static void EmitterStats(RenderTexture rt, string fileName)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var t = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            t.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            t.Apply();
            RenderTexture.active = prev;
            var px = t.GetPixels32();
            int over2 = 0, over50 = 0; double sum = 0;
            foreach (var c in px) { if (c.a > 5) over2++; if (c.a > 127) over50++; sum += c.a; }
            float n = Mathf.Max(1, px.Length);
            ShotSidecar.Pending["emitAlpha"] = new Dictionary<string, object>
            {
                ["share02"] = over2 / n, ["share50"] = over50 / n, ["mean"] = (float)(sum / n / 255.0),
                ["writes"] = Shader.GetGlobalFloat("_PSXEmitWrite"), ["key"] = Shader.GetGlobalFloat("_PSXEmitKey"),
            };
            if (System.Environment.GetEnvironmentVariable("PSX_SHOT_ALPHA") == "1")
            {
                var g = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                var o = new Color32[px.Length];
                for (int i = 0; i < px.Length; i++) { byte a = px[i].a; o[i] = new Color32(a, a, a, 255); }
                g.SetPixels32(o);
                g.Apply();
                File.WriteAllBytes(Path.Combine(OutDir, fileName + "_alpha.png"), g.EncodeToPNG());
                Object.DestroyImmediate(g);
            }
            Object.DestroyImmediate(t);
        }

        /// <summary>
        /// Put the lens preview on <paramref name="cam"/> from the environment
        /// (PSX_LENS_RAIN and PSX_LENS_DIRT, 0..1; PSX_LENS_TIME, seconds, so
        /// the droplets are the same droplets from one run to the next), and
        /// say whether it did — the caller clears it after the render, so a
        /// lens asked for one sweep never leaks into the next tool's frames.
        ///
        /// Nothing is touched when neither amount is set, or when a caller has
        /// already pointed a lens preview at this very camera: that caller
        /// owns the state and clears it itself.
        /// </summary>
        static bool LensFromEnvironment(Camera cam)
        {
            float rain = EnvFloat("PSX_LENS_RAIN"), dirt = EnvFloat("PSX_LENS_DIRT");
            if (rain <= 0f && dirt <= 0f) return false;
            if (LensFx.Active && LensFx.Camera == cam) return false;
            LensFx.PreviewSet(cam, Mathf.Clamp01(rain), Mathf.Clamp01(dirt), 0f, EnvFloat("PSX_LENS_TIME"));
            return true;
        }

        static float EnvFloat(string name)
        {
            string s = System.Environment.GetEnvironmentVariable(name);
            return !string.IsNullOrWhiteSpace(s) &&
                   float.TryParse(s.Trim(), System.Globalization.NumberStyles.Float,
                                  System.Globalization.CultureInfo.InvariantCulture, out float v)
                ? v : 0f;
        }

        /// <summary>
        /// The framebuffer as the player sees it: through the scene's own
        /// PSX/Blit material at the quality setting's depth and dither. The
        /// source comes back untouched when the scene has no display material
        /// to borrow (the caller then reads the raw render, as before).
        /// </summary>
        internal static RenderTexture Dithered(RenderTexture src)
        {
            var output = Object.FindFirstObjectByType<PSXCameraOutput>();
            var mat = output != null && output.display != null ? output.display.material : null;
            if (mat == null || !mat.HasProperty("_ColorDepth")) return src;
            var tmp = new Material(mat) { hideFlags = HideFlags.HideAndDontSave };
            tmp.SetFloat("_ColorDepth", PSXQuality.ColorDepth);
            tmp.SetFloat("_DitherStrength", PSXQuality.Dither);
            // The film grade is part of the picture the player gets, so it is
            // part of every reference shot: PSX_GRADE=0 in the environment is
            // how to see a frame without it.
            if (tmp.HasProperty("_Grade"))
                tmp.SetFloat("_Grade", System.Environment.GetEnvironmentVariable("PSX_GRADE") == "0" ? 0f : 1f);
            // The grade without its halation (the colour protocol's bloom
            // on/off frames): PSX_HALATION=0.
            if (tmp.HasProperty("_GlowOff"))
                tmp.SetFloat("_GlowOff", System.Environment.GetEnvironmentVariable("PSX_HALATION") == "0" ? 1f : 0f);
            var dst = new RenderTexture(src.width, src.height, 0, RenderTextureFormat.ARGB32)
            {
                filterMode = FilterMode.Point,
            };
            dst.Create();
            // The halation's glow, built from THIS render (Halation.cs) - the
            // game builds it from its own framebuffer every frame; a material
            // copied out of a running scene would point at that one.
            var glow = Halation.Wanted(tmp) ? Halation.BuildNow(src) : null;
            Halation.Apply(tmp, glow);
            Graphics.Blit(src, dst, tmp);
            Halation.Release(ref glow);
            Object.DestroyImmediate(tmp);
            return dst;
        }

        static Texture2D PointDouble(Texture2D src)
        {
            if (ShotScale <= 1) return src;
            int w = src.width * ShotScale, h = src.height * ShotScale;
            var big = new Texture2D(w, h, TextureFormat.RGB24, false);
            var srcPx = src.GetPixels32();
            var dst = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                int sy = y / ShotScale;
                for (int x = 0; x < w; x++)
                    dst[y * w + x] = srcPx[sy * src.width + x / ShotScale];
            }
            big.SetPixels32(dst);
            big.Apply();
            return big;
        }
    }
}
