using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Text;
using PSXRacing.City;
using PSXRacing.LifeSim;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE DRAG STRIP, SEEN AND DRIVEN IN ONE RUN (dragstrip-1225; DragStrip.cs). A measuring run only:
    /// <c>-perftour "drag=pics,cost,drive,race&amp;offscreen=1920x1080&amp;traffic=0&amp;tag=x"</c> with PSX_DRAGSTRIP=1 (or 0: the same
    /// places in the city without it). In the order they are named:
    ///   check  first of all: does it work (PerfTour.DragCheck.cs); PASS or FAIL in 90 s, no card needed, a FAIL stops the rest
    ///   off    PSX_DRAGSTRIP=0: nothing of it is there, and its tiles are the file's
    ///   pics   every stop from the seat (the player's own car standing there, his view, the HUD), at noon and at night, and two from
    ///          the air; a second pit picture in the city's asphalt
    ///   first  the four first pictures, by day and night, in the chase view and the cockpit: the gate, the waiting line, the tree with two
    ///          cars staged (a real run), the pits
    ///   cost   6 s at the start line and on the boulevard outside, in each hour: frame, render call, wait for the graphics card; the strip's own pieces shown and not
    ///   drive  a car driven by a plain point-chasing driver over both entrances, through the line, down both lanes on full throttle and
    ///          home by the return road: what its wheels stood on, every contact, the worst jolt, the quarter mile's time
    ///   race   six whole runs against the other lane (PSX_DRAGTREE=1): the slips, the tree, the board, a red light, the other car's way home
    ///   line   the waiting line (PSX_DRAGLINE=1 too): joins it, moves up, is called and drives in, by day and night; pictures of a pair at the
    ///          tires, the tree and the start; a push into the last car; frame cost with the line and without
    /// </summary>
    public partial class PerfTour
    {
        static readonly CultureInfo DragCI = CultureInfo.InvariantCulture;
        DragSite dragSite; StringBuilder dragLog; string dragHits; int dragHitN;
        static string DN(float v, string f = "0.0") => v.ToString(f, DragCI);
        void DragSay(string s) { dragLog.AppendLine(s); Say("drag: " + s); Post("drag.txt", dragLog.ToString()); }   // (the file is there after every line: a run that hangs has told what it knew)

        struct DragStop { public string name; public float s, t, yaw; public DragStop(string n, float a, float b, float y) { name = n; s = a; t = b; yaw = y; } }
        // yaw: degrees to the right of down the track. The boulevard's lane beside the site runs toward -t, its far lane toward +t
        static readonly DragStop[] DragStops =
        {
            new DragStop("1_boulevard_to_main", -586.5f, 42f, -90f), new DragStop("2_boulevard_to_service", -586.5f, -104f, -90f),
            new DragStop("3_main_drive_mouth", -583f, -4f, 0f), new DragStop("4_service_mouth", -583f, -147f, 0f),
            new DragStop("5_in_line", -51.4f, -168f, 90f), new DragStop("6_front_of_the_line", -53f, -72f, 90f),
            new DragStop("7_burnout_box", -14f, -4.68f, 0f), new DragStop("8_tree_left", -2.5f, -4.68f, 0f), new DragStop("9_tree_right", -2.5f, 4.68f, 0f),
            new DragStop("10_half_track", 200f, -4.68f, 0f), new DragStop("11_finish", 385f, -4.68f, 0f), new DragStop("12_shutdown_exit", 790f, -7f, 8f),
            new DragStop("13_return_road", 560f, -38f, 180f), new DragStop("14_pits", 150f, -158f, 150f),
        };

        IEnumerator DragTour(CityMode mode, string what)
        {
            dragLog = new StringBuilder();
            car = mode.player;
            var world = mode.world; var cam = Camera.main;
            var input = car.GetComponent<PlayerCarInput>(); if (input != null) { input.inputEnabled = false; input.enabled = false; }
            var ai = car.GetComponent<AIDriver>(); if (ai != null) Destroy(ai);
            car.allowReverse = false;
            var file = Resources.Load<TextAsset>(DragSite.ResourcePath);
            if (file == null || cam == null) { DragSay("FAIL no site file or no camera"); yield break; }
            dragSite = DragSite.Read(file.bytes); dragSite.ReadPieces();
            bool blind = NoCard; dragT0 = Time.realtimeSinceStartup; dragHome = car.transform.position; dragHomeTurn = car.transform.rotation; dragGo = true; dragThrown = 0; dragThrew = ""; if (!float.TryParse(ShotLink.Query(Request() ?? "", "dragmax") ?? "", NumberStyles.Float, DragCI, out dragMax)) dragMax = blind ? 240f : 0f;
            Application.logMessageReceived -= DragThrew; Application.logMessageReceived += DragThrew;
            DragSay($"strip {(DragStrip.Open ? "OPEN" : "closed: " + DragStrip.Why)}; tiles: {CityTileCache.Why}; HD sets {TextureHD.SetCount}, live on {TextureHD.Applied} materials; rows: tree {DragRun.Active != null}, line {DragLine.Active != null}, by hand {DragRun.ByHand}{(blind ? "; NO GRAPHICS CARD: no pictures, no frame times" : "")}");
            int w = 1920, h = 1080; var wh = (offscreenArg ?? "").ToLowerInvariant().Split('x');
            if (wh.Length == 2 && int.TryParse(wh[0], out int ow) && int.TryParse(wh[1], out int oh) && ow >= 16 && oh >= 16) { w = ow; h = oh; }
            RenderTexture rt = null; GameObject holder = null; OffscreenView off = null; PopRig rig = null; QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            void View()   // (made for the first part that takes a picture or a time)
            {
                if (blind || off != null) return;
                rt = new RenderTexture(w, h, 32, RenderTextureFormat.Default) { antiAliasing = 1, name = "PerfTourDrag" }; rt.Create();
                holder = new GameObject("PerfTourDrag"); holder.SetActive(false);
                off = holder.AddComponent<OffscreenView>(); off.cam = cam; off.rt = rt; off.mirrors = true; dragView = off;
                rig = holder.AddComponent<PopRig>(); rig.cam = cam; rig.on = false;
                holder.SetActive(true);
            }
            foreach (var one in what.Split(','))
            {
                string part = one.Trim(); bool look = part == "pics" || part == "cost" || part == "draws" || part == "first" || part == "set" || part == "yard" || part == "pop" || part == "plate" || part == "slip" || part == "his" || part == "decks" || part == "parkcost" || part == "ahead" || part == "see" || part == "mergepics"; if (!dragGo) { DragSay("STOP: " + part + " not run"); continue; }
                if (blind && look) { DragSay(part + " left out: no graphics card"); continue; }
                if (part != "check" && DragLate(part)) continue;
                // (without a card, and in the check always, game time goes on one physics step a frame, as fast as frames come)
                bool plain = part == "check" || part == "drive" || part == "off"; float frame = Time.fixedDeltaTime; while (frame < 0.0125f) frame *= 2f; dragStills = !blind && (part == "beside" || part == "rain" || part == "event" || part == "slab" || part == "mergepics") && SystemInfo.graphicsDeviceName.Contains("Basic Render");   // (Windows' own renderer draws a frame in seconds: such a part runs unseen and draws only its pictures)
                Time.captureDeltaTime = blind || dragStills || part == "check" ? frame : 0f; if (!plain) View(); if (off != null) off.enabled = !plain && !dragStills;
                IEnumerator it = part == "queue" ? DragQueue(world) : part == "beside" ? DragBeside(world, off) : part == "rain" ? DragRain(world, off) : part == "event" ? DragEventPart(world, off) : part == "check" ? DragCheck(world) : part == "pics" ? DragPics(world, off, rig) : part == "first" ? DragFirst(world, off, rig) : part == "draws" ? DragDraws(world, off) : part == "cost" ? DragCost(world, off) : part == "parkcost" ? DragParkCost(world) : part == "ahead" ? DragAhead(world, off) : part == "race" ? DragRace(world, off, off != null) : part == "whole" ? DragWhole(world, off) : part == "shade" ? DragShade(world, off) : part == "ten" ? DragRace(world, off, false, ten: true) : part == "line" ? DragLines(world, off, rig) : part == "drive" ? DragDrives(world) : part == "off" ? DragOff() : part == "set" || part == "yard" ? DragSet(world, off, rig, part == "yard") : part == "pop" ? DragPop(world, off, rig) : part == "wheels" ? DragWheels() : part == "menu" ? DragMenu() : part == "there" ? DragMenu(false) : part == "feet" ? DragFeet(world) : part == "people" ? DragPeople(world) : part == "see" ? DragSee(world, off) : part == "light" ? DragLight(world) : part == "gear" ? DragGear(world) : part == "leave" ? DragLeaves() : part == "load" || part == "near" ? DragLoads(part == "load") : part == "plate" ? DragPlate(world, off) : part == "his" ? DragHis(world, off) : part == "decks" ? DeckLook(world, off, rig) : part == "slip" ? DragSlips(world, off, rig) : part == "still" ? DragStill(world, off) : part == "slab" ? DragSlab(world, off) : part == "merge" ? DragMerge(world) : part == "crowd" ? DragCrowd(world, off, rig) : part == "mergepics" ? DragMergePics(world, off) : null;
                CrashStopGap.StartClean(car);   // (a car that hit something in one part must not limp through the next)
                if (it == null) DragSay("no such part: " + part); else yield return DragSafe(part, it);
                Time.captureDeltaTime = 0f;
            }
            dragWatching = false; Application.logMessageReceived -= DragThrew; if (dragThrown > 0) DragSay(dragThrown + " errors in this run" + dragThrew);
            if (holder != null) { Destroy(holder); yield return null; rt.Release(); }
            DragSay($"END after {DN(DragSecs, "0")} s");
        }

        /// <summary>The car set down on whatever is there, facing yaw degrees right of down the track, once the city round it stands.</summary>
        IEnumerator DragStand(CityWorld world, float s, float t, float yaw, float settle)
        {
            DragHud(dragView);
            var at = dragSite.World(s, t, 0f); var f = Quaternion.Euler(0f, yaw, 0f) * dragSite.Down;
            float y = dragSite.Lawn(s, t);
            at.y = y; world.EnsureRing(at, 1);
            bool Down(out RaycastHit hit) => Physics.Raycast(new Vector3(at.x, y + 25f, at.z), Vector3.down, out hit, 60f, (1 << CityWorld.RoadLayer) | 1, QueryTriggerInteraction.Ignore);
            void Put() { Vector3 p = at, up = Vector3.up; if (Down(out var hit)) { p = hit.point; up = hit.normal; } car.TeleportTo(p + up * 0.12f, Quaternion.LookRotation(Vector3.ProjectOnPlane(f, up).normalized, up)); }
            // (never set down on a car of the line that is just passing there)
            bool Taken() { foreach (var c in Physics.OverlapSphere(new Vector3(at.x, y + 1f, at.z), 4.5f, ~0, QueryTriggerInteraction.Ignore)) if (c.attachedRigidbody != null && c.attachedRigidbody != car.Body) return true; return false; }
            yield return null; for (float w0 = Time.time; Taken() && Time.time - w0 < 20f;) { car.throttleInput = 0f; car.brakeInput = 1f; yield return null; }
            Put();
            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < (dragView == null ? 9f : 90f) && !(CityUp(world, at) && Time.realtimeSinceStartup - t0 > 2f)) { car.throttleInput = 0f; car.brakeInput = 1f; car.steerInput = 0f; car.handbrakeInput = true; yield return null; }
            Put();
            for (t0 = Time.time; Time.time - t0 < settle;) { car.throttleInput = 0f; car.brakeInput = 1f; car.steerInput = 0f; car.handbrakeInput = true; yield return null; }
            // (the cars of the line are made when he comes near: a run that jumps here waits for them)
            if (Mathf.Abs(t) < 700f && s > -900f && s < 1400f) for (t0 = Time.realtimeSinceStartup; !DragLine.Settled && Time.realtimeSinceStartup - t0 < 60f;) { car.throttleInput = 0f; car.brakeInput = 1f; car.steerInput = 0f; car.handbrakeInput = true; yield return null; }
        }

        /// <summary>A picture as his screen has it: through the game's last pass (edges, film grade, glow), which a view with no window leaves out.</summary>
        void DragShot(OffscreenView off, string name)
        {
            if (off == null) return; var outp = off.cam != null ? off.cam.GetComponent<PSXCameraOutput>() : null; var last = outp != null && outp.display != null ? outp.display.material : null; byte[] png;
            if (last == null) { if (!dragRaw) { dragRaw = true; DragSay("PICTURES: no last pass found, they are raw"); } png = off.Snap(true); }
            else
            {
                var keep = off.rt.filterMode; off.rt.filterMode = FilterMode.Bilinear; var m = new Material(last); if (m.HasProperty("_Fxaa")) m.SetFloat("_Fxaa", 1f); if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", off.rt);
                var tmp = RenderTexture.GetTemporary(off.rt.width, off.rt.height, 0, off.rt.format); Graphics.Blit(off.rt, tmp, m); var was = RenderTexture.active; RenderTexture.active = tmp; var tex = new Texture2D(tmp.width, tmp.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, tmp.width, tmp.height), 0, 0); tex.Apply(); RenderTexture.active = was; RenderTexture.ReleaseTemporary(tmp); off.rt.filterMode = keep; png = tex.EncodeToPNG(); Destroy(tex); Destroy(m);
            }
            PSXPerfTour_Post(tag + "_" + name + ".png", png, png.Length); dragShotAt = Time.realtimeSinceStartup;
        }
        /// <summary>A picture of a part that runs unseen on Windows' own renderer: six frames drawn, the last one kept.</summary>
        void DragLook(OffscreenView off, string name) { if (off == null) return; if (dragStills) StartCoroutine(DragStill(off, name)); else DragShot(off, name); }
        /// <summary>On Windows' own renderer a frame of the city takes seconds, and a drive has thousands of them: until a picture is wanted every camera
        /// draws an empty world. The mask is put back as soon as the frame is recorded, so nothing in the game ever sees it.</summary>
        static bool dragBlank; static readonly System.Collections.Generic.Dictionary<Camera, int> dragBlanked = new System.Collections.Generic.Dictionary<Camera, int>();
        static void DragBlanks()
        {
            if (dragBlank || !SystemInfo.graphicsDeviceName.Contains("Basic Render")) return; string parts = ShotLink.Query(Request() ?? "", "drag") ?? ""; if (parts.Length == 0) return;
            foreach (var p in parts.Split(',')) if (p.Trim() != "beside" && p.Trim() != "rain" && p.Trim() != "event" && p.Trim() != "slab") return;
            dragBlank = true;
            UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += (c, cam) => { if (dragBlank && cam.cullingMask != 0) { dragBlanked[cam] = cam.cullingMask; cam.cullingMask = 0; } };
            UnityEngine.Rendering.RenderPipelineManager.endCameraRendering += (c, cam) => { if (dragBlanked.TryGetValue(cam, out int m)) { cam.cullingMask = m; dragBlanked.Remove(cam); } };
        }
        /// <summary>eye, look (x down the track, y right of it, z over the car's ground): not the player's camera but a man who stands there; without them the picture is the player's.</summary>
        IEnumerator DragStill(OffscreenView off, string name, Vector3? eye = null, Vector3 look = default)
        {
            while (dragDrawing) yield return null; dragDrawing = true; bool blank = dragBlank; dragBlank = false; var chase = eye != null ? off.cam.GetComponent<ChaseCamera>() ?? FindAnyObjectByType<ChaseCamera>() : null; if (chase != null) chase.enabled = false;
            void Stand() { if (eye is Vector3 e) { float y = car.transform.position.y; var p = dragSite.World(e.x, e.y, y + e.z); off.cam.transform.SetPositionAndRotation(p, Quaternion.LookRotation(dragSite.World(look.x, look.y, y + look.z) - p)); } }
            Stand(); off.enabled = true; DragHud(off); for (int i = 0; i < 6; i++) { yield return null; Stand(); } DragShot(off, name); off.enabled = false; if (chase != null) chase.enabled = true; dragDrawing = false; dragBlank = blank;
        }
        bool dragStills, dragDrawing;
        float dragShotAt; bool dragRaw; OffscreenView dragView;
        /// <summary>The HUD in the size it has on a screen as high as the picture (it is laid out for the window, and this run's is 480 lines).</summary>
        /// <summary>A page that lies over the whole screen (the time slip) is drawn by no camera, so a picture of the camera's lacks it: for the
        /// picture it goes through the camera: far off, where 20 km from the middle of the world its letters keep their shape, and drawn over
        /// everything. The page, its place and its size are the player's.</summary>
        void DragPage(OffscreenView off, string name)
        {
            if (off == null) return; Canvas page = null;
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) if (c.name == name) page = c;
            if (page == null) { DragSay("PAGE " + name + " is not up"); return; }
            page.renderMode = RenderMode.ScreenSpaceCamera; page.worldCamera = off.cam; page.planeDistance = 300f; int n = 0; foreach (var g in page.GetComponentsInChildren<UnityEngine.UI.Graphic>(true)) { g.material = new Material(g.material); g.material.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always); n++; }
            DragSay($"PAGE {name}: up, order {page.sortingOrder}, {n} pieces, view {ChaseCamera.Current}");
        }
        void DragHud(OffscreenView off)
        {
            if (off == null) return; float k = PSXQuality.HudScaleFor(off.rt.height);
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (c == null || !c.isRootCanvas || c.renderMode != RenderMode.ScreenSpaceCamera || c.worldCamera == null || c.worldCamera != off.cam && c.worldCamera.targetTexture != off.rt) continue;
                var sc = c.GetComponent<UnityEngine.UI.CanvasScaler>(); if (sc != null && sc.uiScaleMode == UnityEngine.UI.CanvasScaler.ScaleMode.ConstantPixelSize && sc.scaleFactor != k) sc.scaleFactor = k;
            }
        }

        IEnumerator DragPics(CityWorld world, OffscreenView off, PopRig rig)
        {
            var hours = new[] { ("noon", 2), ("night", 6) }; var was = ChaseCamera.Current;
            foreach (var (hn, hi) in hours)
            {
                DebugWorldOps.SetHour(hi);
                for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < 4f;) yield return null;
                ChaseCamera.PreviewView(ChaseCamera.View.Cockpit);
                foreach (var stop in DragStops)
                {
                    yield return DragStand(world, stop.s, stop.t, stop.yaw, 4f);
                    DragShot(off, "drag_" + hn + "_" + stop.name);
                    if (stop.name.StartsWith("14") && hn == "noon" && DragStrip.Open)
                    {
                        DragStrip.KitPits = !DragStrip.KitPits; DragStrip.Redress(); for (int i = 0; i < 5; i++) yield return null;
                        DragShot(off, "drag_noon_14b_pits_" + (DragStrip.KitPits ? "kit" : "city_asphalt"));
                        DragStrip.KitPits = !DragStrip.KitPits; DragStrip.Redress(); yield return null;
                    }
                }
                ChaseCamera.PreviewView(was);
                yield return DragStand(world, 60f, -4.68f, 0f, 1f);
                var chase = rig.cam.GetComponent<ChaseCamera>() ?? FindAnyObjectByType<ChaseCamera>(); bool on = chase != null && chase.enabled; if (on) chase.enabled = false;
                float fov = rig.cam.fieldOfView; rig.on = true;
                void Eye(Vector3 p, Vector3 look, Vector3 up, float f) { rig.pos = p; rig.rot = Quaternion.LookRotation(look - p, up); rig.cam.fieldOfView = f; }
                foreach (var (name, p, look, up, f) in new[]
                {
                    ("15_above_start", dragSite.World(60f, -60f, 520f), dragSite.World(60f, -60f, 90f), -dragSite.Right, 42f),
                    ("16_above_line", dragSite.World(-140f, 95f, 150f), dragSite.World(-10f, -30f, 94f), Vector3.up, 50f),
                    ("17_above_downtrack", dragSite.World(-120f, 0f, 135f), dragSite.World(160f, 0f, 92f), Vector3.up, 50f),
                })
                {
                    Eye(p, look, up, f); for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < 3f;) yield return null;
                    DragShot(off, "drag_" + hn + "_" + name);
                }
                rig.on = false; rig.cam.fieldOfView = fov; if (on) chase.enabled = true; yield return null;
            }
        }

        /// <summary>The four first pictures. Each place in the chase view and from the seat, at noon and at night; the line with its cars, the
        /// tree in a real run against the other lane.</summary>
        /// <summary>The sun's shadows give up for good after a scene ran under 20 fps for a while. A picture run at his size on a hidden editor does, his
        /// game does not: the shadows back, and the watch over them from now on.</summary>
        static void DragShadows()
        {
            var F = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public; var S = typeof(SunShadows);
            var l = S.GetProperty("Level", F); if (l != null && (int)l.GetValue(null) != 0) l.SetValue(null, 0);
            S.GetField("govSince", F)?.SetValue(null, Time.unscaledTime); S.GetField("govFrames", F)?.SetValue(null, 0); S.GetField("govSlow", F)?.SetValue(null, 0); S.GetField("govSeconds", F)?.SetValue(null, 0f);
        }
        /// <summary>That every frame, for as long as the job runs.</summary>
        sealed class DragShadowKeeper : MonoBehaviour { void Update() => DragShadows(); }

        IEnumerator DragFirst(CityWorld world, OffscreenView off, PopRig rig)
        {
            if (GetComponent<DragShadowKeeper>() == null) gameObject.AddComponent<DragShadowKeeper>();
            var was = ChaseCamera.Current; var line = DragLine.Active;
            foreach (var (hn, hi) in new[] { ("noon", 2), ("night", 6) })
            {
                DebugWorldOps.SetHour(hi); for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < 4f;) yield return null;
                foreach (var (name, s, t, yaw) in new[] { ("2_line", -53.25f, -97f, 90f), ("1_gate_from_boulevard", -586.5f, -84f, -84f), ("1_gate", -562f, -148.5f, 0f), ("1_gate_inside", -330f, -137f, 4f), ("4_pits", 150f, -158f, 150f), ("4_pits_aisle", 28f, -147f, 0f) })
                {
                    ChaseCamera.PreviewView(ChaseCamera.View.Chase); yield return DragStand(world, s, t, yaw, 2.5f);
                    if (name == "2_line" && line != null) for (float w0 = Time.time; Time.time - w0 < 60f && (line.Cars.Count < DragLine.Pairs || line.Ahead < 1);) { car.throttleInput = 0f; car.brakeInput = 1f; yield return null; }
                    DragSay($"FIRST {hn} {name}: line {(line == null ? "none" : line.Cars.Count + " pairs, " + line.Ahead + " ahead of him")}; HUD \"{(DragRun.Prompt ?? "").Replace("\n", " / ")}\"");
                    foreach (var (vn, view) in new[] { ("chase", ChaseCamera.View.Chase), ("seat", ChaseCamera.View.Cockpit) })
                    {
                        ChaseCamera.PreviewView(view); for (float w0 = Time.time; Time.time - w0 < 1.2f;) { car.throttleInput = 0f; car.brakeInput = 1f; yield return null; }
                        DragShot(off, "first_" + hn + "_" + name + "_" + vn);
                    }
                }
            }
            yield return DragRace(world, off, true, true, 1, rig); yield return DragRace(world, off, true, true, 2, rig); yield return DragRace(world, off, true, true, 3, rig);
            ChaseCamera.PreviewView(was); DebugWorldOps.SetHour(2);
        }

        /// <summary>Who shades what at noon: for the edge of each big thing the place its shadow must fall on, what the sun's map holds there, and what of the
        /// scene stands between that place and the sun.</summary>
        IEnumerator DragShade(CityWorld world, OffscreenView off)
        {
            if (GetComponent<DragShadowKeeper>() == null) gameObject.AddComponent<DragShadowKeeper>();
            const System.Reflection.BindingFlags F = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance;
            var T = typeof(SunShadows); object Get(string n) => T.GetField(n, F)?.GetValue(null) ?? T.GetProperty(n, F)?.GetValue(null);
            ChaseCamera.PreviewView(ChaseCamera.View.Chase); DebugWorldOps.SetHour(2); for (float w0 = Time.time; Time.time - w0 < 4f;) yield return null;
            foreach (var (name, s, t, yaw) in new[] { ("line", -53.25f, -96f, 90f), ("pits", 150f, -158f, 150f), ("gate", -562f, -149f, 0f), ("track", -40f, -4.68f, 0f) })
            {
                yield return DragStand(world, s, t, yaw, 2.5f); for (int i = 0; i < 30; i++) { car.throttleInput = 0f; car.brakeInput = 1f; yield return null; }
                var sun = (Vector3)(Get("dirToSun") ?? Vector3.up); var sd = new Vector2(Vector3.Dot(sun, dragSite.Down), Vector3.Dot(sun, dragSite.Right));
                DragSay($"SHADE {name}: sun {DN(Mathf.Asin(sun.y) * Mathf.Rad2Deg)} deg up, toward s {DN(sd.x, "0.00")} t {DN(sd.y, "0.00")}; strength {SunShadows.Strength}, level {Get("Level")}");
                if (name == "line" && DragStrip.Root != null)
                {
                    var no = Get("notCasters") as HashSet<MeshRenderer>; var ex = Get("excluded"); int would = 0, all = 0, on = 0, never = 0, kept = 0; var why = new HashSet<string>();
                    foreach (var r in DragStrip.Root.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        if (!r.name.StartsWith("Drag Thing")) continue; all++; if (r.gameObject.activeInHierarchy && r.enabled) on++; if (SunShadows.WouldCast(r)) would++; if (no != null && no.Contains(r)) never++; if (ex is HashSet<Renderer> e && e.Contains(r)) kept++;
                        foreach (var x in r.sharedMaterials) why.Add(x == null ? "none" : x.shader.name + " cutoff " + (x.HasProperty("_Cutoff") ? x.GetFloat("_Cutoff").ToString("0.00") : "-") + " " + x.name);
                    }
                    DragSay($"SHADE my things: {all}, on {on}, would cast {would}, counted as never casting {never}, excluded {kept}; {string.Join("; ", why)}");
                }
                var list = Get("casters") as IList; var map = Get("map") as RenderTexture; var m = (Matrix4x4)(Get("WorldToMap") ?? Matrix4x4.identity); Texture2D back = null;
                if (off != null && map != null)
                {
                    var tmp = RenderTexture.GetTemporary(map.width, map.height, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear); Graphics.Blit(map, tmp); var was = RenderTexture.active; RenderTexture.active = tmp;
                    back = new Texture2D(map.width, map.height, TextureFormat.RGBAFloat, false, true); back.ReadPixels(new Rect(0, 0, map.width, map.height), 0, 0); back.Apply(); RenderTexture.active = was; RenderTexture.ReleaseTemporary(tmp); DragSay($"   the map {map.width} x {map.height} {map.format}, casters known {(list == null ? -1 : list.Count)}");
                }
                foreach (var (what, es, et, eh) in new[] { ("suites, west edge", 41f, -92f, 22f), ("suites, track side", 41f, -75f, 22f), ("tower, line side", -80f, -24f, 15f), ("tower, top", -80f, -10f, 15f), ("west stand, top", 150f, -77f, 14f), ("east stand, top", 150f, 66f, 9f), ("center wall", 100f, 0f, 1f), ("patch at the gate", -540f, -125f, 0f), ("parked car", 40f, -133.2f, 1.1f), ("dead", s + 6f, t, 0f) })
                {
                    float g0 = DragTree.Foot(dragSite, es, et); var from = dragSite.World(es, et, g0 + eh); var p = from - sun * (eh / Mathf.Max(sun.y, 0.05f)); var ps = dragSite.Strip(p.x, p.z); p.y = DragTree.Foot(dragSite, ps.x, ps.y);
                    string over = ""; int n = 0; if (list != null) foreach (var c in list)
                    {
                        var r = c.GetType().GetField("r", F).GetValue(c) as MeshRenderer; if (r == null || !r.gameObject.activeInHierarchy) continue;
                        if (!r.bounds.IntersectRay(new Ray(p + Vector3.up * 0.3f, sun), out float dist) || dist > 300f) continue;
                        n++; if (n <= 7) over += $"{r.name}{(r.enabled ? "" : " (hidden)")} {DN(r.bounds.size.x, "0")}x{DN(r.bounds.size.y, "0")}x{DN(r.bounds.size.z, "0")} drawn {DN(Time.unscaledTime - (float)c.GetType().GetField("drawnAt", F).GetValue(c), "0.0")} s ago; ";
                    }
                    string held = ""; if (back != null) { var q = m.MultiplyPoint3x4(p); int x = (int)(q.x * back.width), y = (int)(q.y * back.height); if (x >= 0 && y >= 0 && x < back.width && y < back.height) { var c = back.GetPixel(x, y); float solid = c.r + c.g / 255f, leaf = c.b + c.a / 255f; held = $"map: here {DN(q.z, "0.0000")}, solid {DN(solid, "0.0000")}, leaf {DN(leaf, "0.0000")} -> {(solid < q.z - 0.0003f ? "SHADE" : leaf < q.z - 0.0003f ? "LEAF SHADE" : "SUN")}"; } else held = "outside the map"; }
                    DragSay($"   {what}: its shadow falls on s {DN(ps.x)} t {DN(ps.y)}; {held}; between it and the sun ({n}): {over}");
                }
                if (back != null) { { var png = back.EncodeToPNG(); PSXPerfTour_Post(tag + "_shade_map_" + name + ".png", png, png.Length); } Destroy(back); DragShot(off, "shade_" + name + "_a"); SunShadows.ForceOff = true; for (int i = 0; i < 5; i++) yield return null; DragShot(off, "shade_" + name + "_b_no_shadows"); SunShadows.ForceOff = false; for (int i = 0; i < 5; i++) yield return null; }
            }
            if (off == null) yield break;
            // the floodlights at three strengths
            DebugWorldOps.SetHour(6); float asIs = DragStrip.FloodGain; for (float w0 = Time.time; Time.time - w0 < 4f;) yield return null;
            foreach (var (name, s, t, yaw) in new[] { ("track", -30f, -4.68f, 0f), ("stands", 60f, 0f, -60f), ("pits", 150f, -158f, 150f) })
            {
                yield return DragStand(world, s, t, yaw, 2.5f);
                foreach (float k in new[] { 0.45f, 0.3f, 0.2f })
                {
                    DragStrip.FloodGain = k; foreach (var l in UnityEngine.Object.FindObjectsByType<DragFlood>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) l.Again();
                    for (float w0 = Time.time; Time.time - w0 < 2f;) { car.throttleInput = 0f; car.brakeInput = 1f; yield return null; }
                    DragShot(off, "light_" + name + "_" + Mathf.RoundToInt(k * 100f));
                }
            }
            DragStrip.FloodGain = asIs;
        }

        Vector3 dragHome; Quaternion dragHomeTurn;
        /// <summary>What the frames of a few seconds took (PerfClock's own marks): the whole, the render call, the wait for the card after it, and the rest, medians.
        /// In the editor the rest is large and restless: a cost is read from the call and the card.</summary>
        sealed class CostTake
        {
            readonly List<float>[] l = { new List<float>(), new List<float>(), new List<float>(), new List<float>() }; double[] sys;
            public void Take(double whole, double outside)
            {
                float c = (float)PerfClock.Slots[(int)PerfClock.Slot.OffscreenCpu], g = (float)PerfClock.Slots[(int)PerfClock.Slot.OffscreenGpu]; l[0].Add((float)whole); l[1].Add(c); l[2].Add(g); l[3].Add((float)whole - c - g);
                if (sys == null || sys.Length != PerfClock.SystemMs.Length) sys = new double[PerfClock.SystemMs.Length]; for (int i = 0; i < sys.Length; i++) sys[i] += PerfClock.SystemMs[i];
            }
            public float this[int k] { get { if (l[k].Count == 0) return float.NaN; var s = new List<float>(l[k]); s.Sort(); return s[s.Count / 2]; } }
            public override string ToString() { var s = new List<float>(l[0]); s.Sort(); return $"{s.Count} frames, {DN(this[0], "0.00")} ms, worst {DN(s.Count > 0 ? s[s.Count - 1] : float.NaN, "0.0")}: call {DN(this[1], "0.00")}, card {DN(this[2], "0.00")}, rest {DN(this[3], "0.00")}"; }
            public string Top() => sys == null ? "" : string.Join(", ", Enumerable.Range(0, sys.Length).OrderByDescending(i => sys[i]).Take(5).Select(i => $"{PerfClock.SystemNames[i]} {DN((float)(sys[i] / l[0].Count), "0.0")}"));
            static float Mean(CostTake[] t, int k, int[] of) { var s = new List<float>(); foreach (int i in of) s.Add(t[i][k]); s.Sort(); int n = s.Count; return n % 2 == 1 ? s[n / 2] : 0.5f * (s[n / 2 - 1] + s[n / 2]); }   // (the middle one: one pass that something hit does not count)
            static float Wide(CostTake[] t, int k, int[] of) { float a = float.MaxValue, b = float.MinValue; foreach (int i in of) { a = Mathf.Min(a, t[i][k]); b = Mathf.Max(b, t[i][k]); } return b - a; }
            public static string Of(CostTake[] t, params int[] of) => $"call {DN(Mean(t, 1, of), "0.00")} (+-{DN(Wide(t, 1, of) * 0.5f, "0.00")}), card {DN(Mean(t, 2, of), "0.00")} (+-{DN(Wide(t, 2, of) * 0.5f, "0.00")}), rest {DN(Mean(t, 3, of), "0.00")} (+-{DN(Wide(t, 3, of) * 0.5f, "0.00")})";
            /// <summary>One part (1 the call, 2 the card) of every pass.</summary>
            public static string Each(CostTake[] t, int k, params int[] of) => string.Join(" ", of.Select(i => DN(t[i][k], "0.00")));
            public static string Diff(CostTake[] t) { var a = new[] { 0, 3, 4, 7 }; var b = new[] { 1, 2, 5, 6 }; string D(int k) => (Mean(t, k, a) - Mean(t, k, b)).ToString("+0.00;-0.00", DragCI); return $"call {D(1)}, card {D(2)}, rest {D(3)} ms"; }
        }
        IEnumerator CostFor(float secs, CostTake take)
        {
            PerfClock.FrameDone += take.Take; for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < secs;) { car.throttleInput = 0f; car.brakeInput = 1f; yield return null; } PerfClock.FrameDone -= take.Take;
        }

        /// <summary>PSX_DRAG_WHERE: the wanted places of the parts draws and cost ("boulevard,street"); empty: all.</summary>
        static bool DragWanted(string place) { string few = System.Environment.GetEnvironmentVariable("PSX_DRAG_WHERE"); return string.IsNullOrEmpty(few) || few.Split(',').Any(q => place.Contains(q)); }

        /// <summary>Part <c>draws</c>: what of the strip is before the eye on the boulevard, at the line and in the pits, kind by kind: things, draws (a material each), triangles; once
        /// as it stands (the wholes) and once in its pieces, a picture of each, and what the render call takes with the one and the other (PSX_DRAG_DRAWTIME=0: not timed).</summary>
        IEnumerator DragDraws(CityWorld world, OffscreenView off)
        {
            DebugWorldOps.SetHour(2); var was = ChaseCamera.Current; ChaseCamera.PreviewView(ChaseCamera.View.Cockpit); bool timed = System.Environment.GetEnvironmentVariable("PSX_DRAG_DRAWTIME") != "0";
            foreach (var (where, name, cs, ct, cy) in new[] { ("the boulevard, looking in", "boulevard", -586.5f, 42f, -50f), ("the start line", "line", -2.5f, -4.68f, 0f), ("the pits, down the aisle", "pits", 24f, -147f, 0f) })
            {
                if (!DragWanted(name)) continue; yield return DragStand(world, cs, ct, cy, 4f); if (DragStrip.Root == null || off == null) yield break; var free = car.Body.constraints; car.Body.constraints = RigidbodyConstraints.FreezeAll;
                int laid = -1, calm = 0; for (float t0 = Time.realtimeSinceStartup, still = t0; Time.realtimeSinceStartup - t0 < 240f && (Time.realtimeSinceStartup - still < 6f || calm < 90);) { calm++; if (laid != DragStrip.Laid) { laid = DragStrip.Laid; still = Time.realtimeSinceStartup; calm = 0; } yield return null; }   // (every tile there)
                bool why = System.Environment.GetEnvironmentVariable("PSX_DRAG_DRAWTIME") == "2";   // (only what the parts of the strip take at night)
                for (int k = 0; k < 3 && !why; k++)   // (whole, pieces, whole: what differs in the first pair and not in the second came in between)
                {
                    DragStrip.PiecesOnly = k == 1; for (int i = 0; i < 4; i++) yield return null; var cam = Camera.main; var planes = GeometryUtility.CalculateFrustumPlanes(cam); var kinds = new SortedDictionary<string, (int seen, int of, int draws, long tris)>(); int all = 0; long allT = 0;
                    foreach (Transform kid in DragStrip.Root.transform) foreach (var r in kid.GetComponentsInChildren<MeshRenderer>(false))
                    {
                        if (!r.enabled || r.forceRenderingOff) continue; string n = System.Text.RegularExpressions.Regex.Replace(kid.name, "[ _]?[0-9]+$", ""); kinds.TryGetValue(n, out var l); l.of++;
                        if (GeometryUtility.TestPlanesAABB(planes, r.bounds))
                        {
                            l.seen++; int d = r.sharedMaterials.Length; l.draws += d; all += d; var m = r.GetComponent<MeshFilter>()?.sharedMesh; if (m != null) for (int s = 0; s < m.subMeshCount; s++) { long t = m.GetIndexCount(s) / 3; l.tris += t; allT += t; }
                        }
                        kinds[n] = l;
                    }
                    string how = k != 1 ? $"as it stands ({DragStrip.Wholes} wholes, laid {DragStrip.Laid} times, {DragStrip.LaidMs / System.Math.Max(1, DragStrip.Laid):0.00} ms each, {DragStrip.LaidWorstMs:0.00} at most)" : "in pieces"; DragSay($"DRAWS {where}: {DragStrip.Truth()}"); DragSay($"DRAWS {where}, {how}: {all} draws, {allT} triangles in view: " + string.Join("; ", kinds.Where(q => q.Value.seen > 0).Select(q => $"{q.Key} {q.Value.seen} of {q.Value.of} = {q.Value.draws} draws, {q.Value.tris} tri")));
                    if (k == 0) DragSay($"DRAWS {where}, the line's: " + string.Join(", ", DragStrip.Root.GetComponentsInChildren<MeshRenderer>(false).Where(r => r.enabled && !r.forceRenderingOff && r.GetComponentInParent<DragLine>() != null && GeometryUtility.TestPlanesAABB(planes, r.bounds)).GroupBy(r => r.name + " x" + r.sharedMaterials.Length).Select(g => g.Count() + " " + g.Key)));
                    for (int h = 0; h < 2; h++) { DebugWorldOps.SetHour(h == 0 ? 6 : 2); for (float t0 = Time.time; Time.time - t0 < 1.5f;) yield return null; yield return DragCalm(1f); DragShot(off, "draws_" + name + (h == 0 ? "_night" : "_noon") + new[] { "_whole", "_pieces", "_whole2" }[k]); }
                }
                if (timed && !why)
                {
                    var takes = new CostTake[8]; for (int k = 0; k < 8; k++) { DragStrip.PiecesOnly = !(k % 4 == 0 || k % 4 == 3); for (int i = 0; i < 8; i++) yield return null; yield return CostFor(2f, takes[k] = new CostTake()); DragSay($"DRAWS {where}, {(DragStrip.PiecesOnly ? "pieces" : "wholes")}: {takes[k]}"); }
                    DragSay($"DRAWS {where}: the wholes against the pieces: {CostTake.Diff(takes)}");
                }
                DragStrip.PiecesOnly = false; DebugWorldOps.SetHour(6); for (float t0 = Time.time; Time.time - t0 < 2f;) yield return null; yield return DragWhy(where + ", night", timed); DebugWorldOps.SetHour(2); car.Body.constraints = free;
            }
            DebugWorldOps.SetHour(2); ChaseCamera.PreviewView(was);
        }

        /// <summary>Which part of the strip the time goes to: every renderer in view by its name, and each group of the strip away and back in turn.</summary>
        IEnumerator DragWhy(string where, bool timed)
        {
            var root = DragStrip.Root; var planes = GeometryUtility.CalculateFrustumPlanes(Camera.main); string Group(Transform k) => k.name.StartsWith("DragStrip whole") ? "the wholes" : k.name == "Drag line" || k.name == "Drag lamps" || k.name == "Drag light" || k.name == "Drag run" ? k.name : "the rest";
            var seen = root.GetComponentsInChildren<Renderer>(false).Where(r => r.enabled && !r.forceRenderingOff && GeometryUtility.TestPlanesAABB(planes, r.bounds)).ToList();
            DragSay($"WHY {where}: {seen.Sum(r => r.sharedMaterials.Length)} draws in view: " + string.Join(", ", seen.GroupBy(r => System.Text.RegularExpressions.Regex.Replace(r.name, "[0-9]+$", "")).OrderByDescending(g => g.Count()).Select(g => g.Sum(r => r.sharedMaterials.Length) + " " + g.Key)));
            if (!timed) yield break;
            foreach (var g in root.transform.Cast<Transform>().Where(k => k.gameObject.activeSelf).GroupBy(Group).OrderBy(g => g.Key).ToList())
            {
                var kids = g.Select(k => k.gameObject).ToList(); var takes = new CostTake[8];
                for (int k = 0; k < 8; k++) { bool show = k % 4 == 0 || k % 4 == 3; foreach (var o in kids) if (o != null) o.SetActive(show); for (int i = 0; i < 6; i++) yield return null; yield return CostFor(1.3f, takes[k] = new CostTake()); }
                foreach (var o in kids) if (o != null) o.SetActive(true); DragSay($"WHY {where}: {g.Key} ({kids.Count} things): {CostTake.Diff(takes)}; card with {CostTake.Each(takes, 2, 0, 3, 4, 7)}, without {CostTake.Each(takes, 2, 1, 2, 5, 6)}; call with {CostTake.Each(takes, 1, 0, 3, 4, 7)}, without {CostTake.Each(takes, 1, 1, 2, 5, 6)}");
            }
        }

        IEnumerator DragCost(CityWorld world, OffscreenView off)
        {
            var was = ChaseCamera.Current;
            // (PSX_DRAG_AT=22:15: loaded and ready, it waits for the hour in which nobody else computes)
            if (System.DateTime.TryParse(System.Environment.GetEnvironmentVariable("PSX_DRAG_AT"), DragCI, System.Globalization.DateTimeStyles.None, out var when))
            {
                DragSay($"COST ready at {System.DateTime.Now:HH:mm:ss}, waits for {when:HH:mm:ss}"); while (System.DateTime.Now < when) { car.throttleInput = 0f; car.brakeInput = 1f; yield return null; }
            }
            foreach (var (hn, hi) in new[] { ("noon", 2), ("night", 6) })
            {
                DebugWorldOps.SetHour(hi); ChaseCamera.PreviewView(ChaseCamera.View.Cockpit);
                // an ordinary street to hold it against, where the free drive begins; the boulevard outside the entrance, where free roam passes; the start line; the pits
                foreach (var (where, cs, ct, cy) in new[] { ("an ordinary street", float.NaN, 0f, 0f), ("the boulevard, looking in", -586.5f, 42f, -50f), ("the start line", -2.5f, -4.68f, 0f), ("the pits, down the aisle", 24f, -147f, 0f) })
                {
                    if (!DragWanted(where)) continue;
                    if (float.IsNaN(cs))
                    {
                        world.EnsureRing(dragHome, 2); for (int i = 0; i < 5; i++) yield return null; car.TeleportTo(dragHome + Vector3.up * 0.1f, dragHomeTurn);
                        for (float w0 = Time.time; Time.time - w0 < 8f;) { car.throttleInput = 0f; car.brakeInput = 1f; yield return null; }
                    }
                    else yield return DragStand(world, cs, ct, cy, 6f);
                    // on, off, off, on, twice: a slow drift of the machine falls on both alike; the row off has nothing to hide, three passes
                    var takes = new CostTake[8]; var free = car.Body.constraints; car.Body.constraints = RigidbodyConstraints.FreezeAll;   // (hidden, the strip carries nobody)
                    for (int k = 0; k < 8; k++)
                    {
                        bool show = k % 4 == 0 || k % 4 == 3; if (DragStrip.Root != null) DragStrip.Root.SetActive(show); else if (k > 2) break;
                        for (int i = 0; i < 12; i++) yield return null;
                        var x = takes[k] = new CostTake(); yield return CostFor(2.5f, x);
                        DragSay($"COST {System.DateTime.Now:HH:mm:ss} {hn} {where}, strip {(DragStrip.Root == null ? "not in the city" : show ? "SHOWN" : "hidden")}: {x}{(k == 0 ? "; most of it: " + x.Top() : "")}");
                    }
                    if (DragStrip.Root != null) DragStrip.Root.SetActive(true); car.Body.constraints = free;
                    if (takes[7] == null) DragSay($"COST {hn} {where}: ROW OFF {CostTake.Of(takes, 0, 1, 2)}");
                    else DragSay($"COST {hn} {where}: SHOWN {CostTake.Of(takes, 0, 3, 4, 7)} | hidden {CostTake.Of(takes, 1, 2, 5, 6)} | difference {CostTake.Diff(takes)}");
                }
            }
            DebugWorldOps.SetHour(2); ChaseCamera.PreviewView(was);
        }

        /// <summary>The parked cars of the pits: the view down the aisle between their rows with them and without them, twice. They come with a tile as
        /// it is read, so the tiles are read again in between.</summary>
        IEnumerator DragParkCost(CityWorld world)
        {
            ChaseCamera.PreviewView(ChaseCamera.View.Cockpit);
            for (int k = 0; k < 4; k++)
            {
                DragCut.Parked = k % 2 == 0; world.DropAll(); yield return DragStand(world, 24f, -147f, 0f, 8f);
                var ms = new List<float>(); double call = 0, wait = 0; float t1 = Time.realtimeSinceStartup;
                for (float t0 = t1; t1 - t0 < 6f;)
                {
                    PerfClock.Slots[(int)PerfClock.Slot.OffscreenCpu] = 0; PerfClock.Slots[(int)PerfClock.Slot.OffscreenGpu] = 0; yield return null;
                    float n = Time.realtimeSinceStartup; ms.Add((n - t1) * 1000f); t1 = n; call += PerfClock.Slots[(int)PerfClock.Slot.OffscreenCpu]; wait += PerfClock.Slots[(int)PerfClock.Slot.OffscreenGpu];
                }
                ms.Sort(); int c = Mathf.Max(1, ms.Count);
                DragSay($"COST noon down the aisle of the pits, parked cars {(DragCut.Parked ? "THERE" : "away")}: {CityPropKit.ParkedCars} drawn, {CityPropKit.ParkedDraws} draws, {CityPropKit.ParkedTris / 1000}k triangles; {c} frames, median {DN(ms[c / 2], "0.00")} ms, p95 {DN(ms[(int)(c * 0.95f)], "0.00")}, worst {DN(ms[c - 1], "0.0")}; render call {DN((float)(call / c), "0.00")}, card {DN((float)(wait / c), "0.00")}");
            }
            DragCut.Parked = true; world.DropAll(); yield return DragStand(world, 24f, -147f, 0f, 3f);
        }

        // ---- the drives ------------------------------------------------------------------------------------------------
        static List<Vector2> DragWay(params float[] st) { var l = new List<Vector2>(); for (int i = 0; i + 1 < st.Length; i += 2) l.Add(new Vector2(st[i], st[i + 1])); return l; }
        /// <summary>A way with a point every two meters: who steers by the nearest point never has it far behind him.</summary>
        static List<Vector2> DragFine(IList<Vector2> w) { var l = new List<Vector2>(); for (int i = 0; i + 1 < w.Count; i++) { int n = Mathf.Max(1, Mathf.CeilToInt((w[i + 1] - w[i]).magnitude / 2f)); for (int k = 0; k < n; k++) l.Add(Vector2.Lerp(w[i], w[i + 1], k / (float)n)); } if (w.Count > 0) l.Add(w[w.Count - 1]); return l; }
        List<Vector2> DragPath(string name) { var l = new List<Vector2>(); foreach (var p in dragSite.Paths) if (p.name == name) foreach (var q in p.stY) l.Add(new Vector2(q.x, q.y)); return l; }

        IEnumerator DragDrives(CityWorld world)
        {
            DebugWorldOps.SetHour(2);
            CollisionResponder.HitDetail -= DragHit; CollisionResponder.HitDetail += DragHit;
            var service = DragWay(-586.5f, -90f, -586.5f, -128f, -584f, -140f, -577f, -147f, -560f, -148.5f); foreach (var q in DragPath("enter")) if (q.x > -500f) service.Add(q + new Vector2(0f, 3f));
            var runs = new List<(string name, List<Vector2> way, float top, bool race)> { ("left lane, full throttle", DragPath("run"), 0f, true) };
            var right = new List<Vector2>(); foreach (var q in DragPath("run")) right.Add(new Vector2(q.x, Mathf.Abs(q.y))); runs.Add(("right lane, full throttle", right, 0f, true));
            runs.Add(("boulevard, service drive, to the line", service, 13f, false)); runs.Add(("return road, pits, back to the line", DragPath("back"), 13f, false)); runs.Add(("from the line to the start", DragPath("stage"), 7f, false));
            runs.Add(("boulevard, main drive, roundabout", DragWay(-586.5f, 60f, -586.5f, 22f, -585f, 8f, -579f, -1f, -568f, -4.5f, -400f, -4.5f, -230f, -4.5f, -207f, -1f, -194f, 5f, -178f, 8f, -164f, 3f, -157f, -6f, -140f, -8f, -114f, -7f), 13f, false));
            foreach (var (name, way, top, race) in runs) { if (DragLate("drive " + name)) break; yield return DragDrive(world, name, way, top, race); }
            CollisionResponder.HitDetail -= DragHit;
        }

        /// <summary>The whole evening in one go, as he would drive it: from the boulevard down the drive in, into the line, called, tires warmed, staged, the
        /// tree, the run, the return road with the booth, and into the pits. Every line the HUD shows is written down with its second.</summary>
        IEnumerator DragWhole(CityWorld world, OffscreenView off)
        {
            var line = DragLine.Active; var run = DragRun.Active; if (line == null || run == null) { DragSay("WHOLE none: the row dragline or dragtree is off"); yield break; }
            CollisionResponder.HitDetail -= DragHit; CollisionResponder.HitDetail += DragHit; bool old = car.manualMode; car.manualMode = false; { var hand = car.GetComponent<PlayerCarInput>(); if (hand != null) hand.inputEnabled = true; }   // (the component itself is off: nothing is read, but the strip offers what it offers him)
            float gas = 0f, brk = 1f, wheel = 0f; bool lever = false; run.Tool = () => { car.throttleInput = gas; car.brakeInput = brk; car.steerInput = wheel; car.handbrakeInput = lever; };
            void Go(Vector2 aim, float want)
            {
                var q0 = dragSite.Strip(car.Body.position.x, car.Body.position.z); var f = car.transform.forward; var h = new Vector2(Vector3.Dot(f, dragSite.Down), Vector3.Dot(f, dragSite.Right)); var d = aim - q0; float v0 = car.forwardSpeed; lever = false;
                float turn = Mathf.Atan2(h.x * d.y - h.y * d.x, Vector2.Dot(h, d)); wheel = Mathf.Clamp(Mathf.Atan(2f * car.wheelbase * Mathf.Sin(turn) / Mathf.Max(3f, d.magnitude)) * Mathf.Rad2Deg / 26f, -1f, 1f);
                if (want < 0.05f) { gas = 0f; brk = 0.7f; } else if (v0 > want + 0.2f) { gas = 0f; brk = Mathf.Clamp01((v0 - want) * 0.25f); } else { brk = 0f; gas = Mathf.Clamp01((want - v0) * 0.3f + 0.06f); }
            }
            // along a way: the point a second ahead, slower where it bends and toward its end
            int near = 0; bool Along(IList<Vector2> way, Vector2 q0, float top, bool stop)
            {
                float best = 1e9f; int k = near; for (int i = near; i < Mathf.Min(way.Count, near + 40); i++) { float e = (way[i] - q0).sqrMagnitude; if (e < best) { best = e; k = i; } } near = k; float v0 = Mathf.Abs(car.forwardSpeed), reach = Mathf.Clamp(v0 * 0.85f, 5f, 30f), left = 0f, want = top; Vector2 aim = way[k]; bool found = false;
                for (int i = k; i + 1 < way.Count; i++) { float l = (way[i + 1] - way[i]).magnitude; if (!found && left + l >= reach) { aim = Vector2.Lerp(way[i], way[i + 1], (reach - left) / Mathf.Max(l, 0.01f)); found = true; } left += l; if (i > k && left < 70f) { float bend = Vector2.Angle(way[i] - way[i - 1], way[i + 1] - way[i]); want = Mathf.Min(want, Mathf.Sqrt(Mathf.Pow(Mathf.Clamp(13f - bend * 0.16f, 5f, 13f), 2f) + 5f * Mathf.Max(0f, left - 8f))); } }
                if (!found) aim = way[way.Count - 1]; if (stop) want = Mathf.Min(want, Mathf.Sqrt(3.4f * Mathf.Max(0f, left - 1f))); Go(aim, want); return left < 3.5f || k >= way.Count - 1;
            }
            foreach (var (hn, hi) in new[] { ("noon", 2), ("night", 6) })
            {
                if (off == null && hi != 2) break;
                DebugWorldOps.SetHour(hi); ChaseCamera.PreviewView(ChaseCamera.View.Chase); gas = 0f; brk = 1f; wheel = 0f; lever = false; yield return DragStand(world, -586.5f, -90f, -90f, 3f); dragHits = ""; dragHitN = 0;
                float t0 = Time.time, tm = Time.realtimeSinceStartup, worst = 0f, burn = 0f, stepT = Time.time; string worstAt = "", said = null; int shot = 0, slow = 0, frames = 0, into = -1; string step = "drive in"; bool warm = false; double go = double.NaN; var slips = run.Last;
                var way = DragWay(-586.5f, -90f, -586.5f, -128f, -585.4f, -138f, -581f, -146f, -573f, -149.8f, -560f, -150.7f); foreach (var p in DragPath("enter")) if (p.x > -500f && p.x < -110f) way.Add(p + new Vector2(0f, 1.9f)); way.AddRange(new[] { new Vector2(-104f, -123f), new Vector2(-84f, -119f), new Vector2(-66f, -115f), new Vector2(-57f, -109f), new Vector2(-53.6f, -101f), new Vector2(-53.25f, -92f) }); way = DragFine(way); near = 0;
                void Shot(string n) { if (off != null) { DragShot(off, $"whole_{hn}_{++shot:00}_{n}"); tm = Time.realtimeSinceStartup; } }
                void Next(string n) { DragSay($"WHOLE {hn} {DN(Time.time - t0)} s: {step} done in {DN(Time.time - stepT)} s; {dragHitN} contacts so far"); step = n; stepT = Time.time; near = 0; }
                float lastShot = Time.time; Vector2[] track = null; List<Vector2> home = null; string end = "TIME OUT";
                while (Time.time - t0 < 420f)
                {
                    yield return null; float now = Time.realtimeSinceStartup, ms = (now - tm) * 1000f; tm = now; frames++; if (ms > 33f) slow++; var q = dragSite.Strip(car.Body.position.x, car.Body.position.z); if (ms > worst) { worst = ms; worstAt = $"{step}, s {DN(q.x, "0")} t {DN(q.y, "0")}"; }
                    string hud = ((DragRun.Prompt ?? "") + " | " + (DragRun.Info ?? "")).Replace("\n", " / "); if (hud != said) { said = hud; DragSay($"      {DN(Time.time - t0)} s, s {DN(q.x, "0")} t {DN(q.y, "0")}: \"{hud}\""); }
                    float x = (float)DragRival.FrontAxle(dragSite, car), v = car.forwardSpeed; if (Time.time - stepT > 150f) { end = "STUCK in " + step + $" at s {DN(q.x)} t {DN(q.y)}"; break; }
                    if (step == "drive in")
                    {
                        if (Along(way, q, 13f, false) || q.x > -64f && q.y > -104f) { Next("in line"); continue; } if (off != null && Time.time - lastShot > 7f) { lastShot = Time.time; Shot("drive_in"); }
                    }
                    else if (step == "in line")
                    {
                        float goal = -62f - 7f * Mathf.Max(0, line.Ahead); Go(new Vector2(-53.25f, q.y + 7f), Mathf.Min(4f, DragRival.Creep(goal - q.y))); string words = DragRun.Prompt ?? ""; if (off != null && Time.time - lastShot > 25f) { lastShot = Time.time; Shot("in_line"); }
                        if (words.StartsWith("YOUR TURN") && goal - q.y < 1.5f) { into = words.Contains("LANE 1") ? 1 : 3; track = DragFine(DragLine.WayIn(into)).ToArray(); Shot("called"); Next("to the lane"); }
                    }
                    else if (step == "to the lane")
                    {
                        if (Along(track, q, 6f, false) || run.lane >= 0 && x > -14f) { if (run.lane >= 0) into = run.lane; Next("tires and staging"); }
                    }
                    else if (step == "tires and staging" || step == "the tree")
                    {
                        float aim = Mathf.Clamp(0.55f * Mathf.Abs(v), 5f, 30f); var f = car.transform.forward; wheel = Mathf.Clamp((Mathf.Atan2(DragSite.Lanes[into] - q.y, aim) - Mathf.Atan2(Vector3.Dot(f, dragSite.Right), Vector3.Dot(f, dragSite.Down))) * 1.6f, -1f, 1f); lever = false;
                        bool fd = car.frontDriveShare > 0.999f;
                        if (x < -13f) { gas = v < 3f ? 0.3f : 0f; brk = v > 4f ? 0.4f : 0f; }
                        else if (x < -5f && burn < 3f) { gas = Mathf.Abs(v) < 0.6f || car.GridBurning ? 1f : 0f; brk = fd && gas > 0f ? 0f : 1f; lever = fd; if (car.GridBurning) burn += Time.deltaTime; if (burn > 2f && !warm) { warm = true; Shot("tires"); } }
                        else if (car.OnMark && car.GridNoBurn) { brk = 1f; gas = car.currentRPM < Mathf.Lerp(car.LaunchLo, car.LaunchHi, 0.5f) ? 0.7f : 0.15f; if (run.phase == DragRun.Phase.Tree && step != "the tree") { Next("the tree"); } if (run.clock.Running && Time.timeAsDouble > run.clock.FirstAmber + 0.8 && said != null && go != -1.0) { go = -1.0; Shot("ambers"); } if (run.clock.Running && Time.timeAsDouble > run.clock.Green + 0.15) { brk = 0f; gas = 1f; Next("the run"); Shot("green"); } }
                        else if (car.OnMark) { gas = 0f; brk = 0f; }
                        else { gas = 0.35f; brk = 0f; }
                    }
                    else if (step == "the run")
                    {
                        float aim = Mathf.Clamp(0.55f * v, 6f, 40f); var f = car.transform.forward; wheel = Mathf.Clamp((Mathf.Atan2(DragSite.Lanes[into] - q.y, aim) - Mathf.Atan2(Vector3.Dot(f, dragSite.Right), Vector3.Dot(f, dragSite.Down))) * 1.6f, -1f, 1f); gas = 1f; brk = 0f;
                        if (q.x > 405f) { Shot("finish"); Next("home"); home = new List<Vector2>(); foreach (var p in DragRival.WayHome(into)) if (p.x > 420f || home.Count > 0) home.Add(p); home = DragFine(home); }
                    }
                    else if (step == "home")
                    {
                        bool west = into < 2; if (west && q.y < -30f && q.x < 640f || !west && q.y > 40f && q.x < 600f) { gas = 0f; brk = 0.7f; if (Mathf.Abs(v) > 0.3f || !DragRun.AtSlip) continue; var s = run.Last; run.OpenSlip(); for (int i = 0; i < 12; i++) yield return null; Shot("slip"); var page = run.GetComponent<DragSlip>(); bool open = page != null && page.IsOpen; if (open) page.ToolClose(); for (int i = 0; i < 5; i++) yield return null; tm = Time.realtimeSinceStartup; car.handbrakeInput = false; DragSay($"      slip {(open ? "shown" : "NOT SHOWN")}: {(s != null ? s.OneLine : "-")}"); int at = home.Count - 1; float b = 1e9f; for (int i = 0; i < home.Count; i++) { float e = (home[i] - q).sqrMagnitude; if (e < b) { b = e; at = i; } } home.RemoveRange(0, at); if (west) { home.RemoveAll(p => p.x < 262f); home.AddRange(new[] { new Vector2(268.5f, -120f), new Vector2(266f, -136f), new Vector2(256f, -145f), new Vector2(240f, -147f), new Vector2(170f, -147.5f), new Vector2(156f, -151f) }); } else { home.RemoveAll(p => p.x > -100f && p.y < -100f); home.AddRange(new[] { new Vector2(-107f, -112f), new Vector2(-100f, -124f), new Vector2(-84f, -138f), new Vector2(-50f, -146f), new Vector2(0f, -147f), new Vector2(130f, -147f), new Vector2(146f, -151f) }); } home = DragFine(home); Next("to the pits"); continue; }
                        Along(home, q, 24f, false);
                    }
                    else if (step == "to the pits") { if (Along(home, q, 13f, true) && Mathf.Abs(v) < 1.2f) { gas = 0f; brk = 1f; for (float w0 = Time.time; Time.time - w0 < 1f;) yield return null; Shot("pits"); Next("done"); end = "BACK IN THE PITS"; break; } }
                }
                DragSay($"WHOLE {hn}: {end} after {DN(Time.time - t0, "0")} s; {dragHitN} contacts{dragHits}; {frames} frames, {slow} over 33 ms, longest {DN(worst)} ms ({worstAt}) -> {(end == "BACK IN THE PITS" && dragHitN == 0 && run.Last != slips ? "PASS" : "FAIL")}");
            }
            CollisionResponder.HitDetail -= DragHit; run.Tool = null; car.manualMode = old; DebugWorldOps.SetHour(2);
        }

        /// <summary>The line must always come to his turn: both rows, his other car far away, a pair already called home that comes after him, and
        /// a driver who does not go when it is his turn. Each from the tail of the rows to YOUR TURN, with the second and what the HUD said.</summary>
        IEnumerator DragQueue(CityWorld world)
        {
            var line = DragLine.Active; var run = DragRun.Active; if (line == null || run == null) { DragSay("QUEUE none: the row dragline or dragtree is off"); yield break; }
            CollisionResponder.HitDetail -= DragHit; CollisionResponder.HitDetail += DragHit; car.manualMode = false; DebugWorldOps.SetHour(2); { var hand = car.GetComponent<PlayerCarInput>(); if (hand != null) hand.inputEnabled = true; }
            float gas = 0f, brk = 1f, wheel = 0f; run.Tool = () => { car.throttleInput = gas; car.brakeInput = brk; car.steerInput = wheel; car.handbrakeInput = false; }; int good = 0;
            var plan = new (string name, float row, float left, float sleep, float start)[] { ("other car 900 m away, row 4", -53.25f, 900f, 0f, -98f), ("other car 900 m away, row 3", -50.15f, 900f, 0f, -98f), ("other car near, between the rows", -51.7f, 200f, 0f, -98f), ("he sleeps for 45 s", -53.25f, 200f, 45f, -98f), ("other car from the right side", -50.15f, 500f, 0f, -98f), ("in between the two of a pair from the left", -51.7f, 200f, 0f, -98f), ("in between the two of a pair from the right", -51.7f, 200f, 0f, -98f), ("the same from the left, with the old look", -51.7f, 200f, 0f, -98f), ("the same from the right, with the old look", -51.7f, 200f, 0f, -98f) };   // (the last two show what was, and do not count)
            string only = System.Environment.GetEnvironmentVariable("PSX_QUEUE"); int tried = 0;   // ("1,3": these only)
            for (int k = 0; k < plan.Length; k++)
            {
                if (!string.IsNullOrEmpty(only) && System.Array.IndexOf(only.Split(','), (k + 1).ToString()) < 0) continue; if (k < 7) tried++;
                var p = plan[k]; if (DragLate("queue " + p.name)) break; gas = 0f; brk = 1f; wheel = 0f; run.rival.ToolHome(k == 4 ? 2 : 0, p.left); yield return DragStand(world, p.row, p.start, 90f, 0.5f); DragLine.ToolOldOrder = k > 6; if (k == 5 || k == 7) line.ToolTwoHome(30f, 900f); else if (k == 6 || k == 8) line.ToolTwoHome(900f, 30f); dragHits = ""; dragHitN = 0;
                float t0 = Time.time, turn = -1f, slept = 0f; string said = null, end = "NEVER HIS TURN"; int runs0 = line.Runs; var log = new StringBuilder(); float tellAt = 25f;
                while (Time.time - t0 < 260f)
                {
                    yield return null; var q = dragSite.Strip(car.Body.position.x, car.Body.position.z); string words = DragRun.Prompt ?? ""; int cut = words.IndexOf('\n'); if (cut >= 0) words = words.Substring(0, cut);
                    if (words != said) { said = words; log.Append($"\n      {DN(Time.time - t0)} s, t {DN(q.y, "0")}, {line.Ahead} ahead, other car {run.rival.job}: \"{words}\""); }
                    float goal = -62f - 7f * Mathf.Max(0, line.Ahead), v = car.forwardSpeed, want = Mathf.Min(4f, DragRival.Creep(goal - q.y)); var f = car.transform.forward; float dev = Mathf.Atan2(p.row - q.x, 7f) - Mathf.Atan2(Vector3.Dot(f, dragSite.Down), Vector3.Dot(f, dragSite.Right)); wheel = Mathf.Clamp(-dev * 1.6f, -1f, 1f);
                    // (he looks where he drives: two metres behind whoever is in front of him he stops)
                    { var h = new Vector2(Vector3.Dot(f, dragSite.Down), Vector3.Dot(f, dragSite.Right)).normalized; foreach (var d in line.Cars) foreach (var c in d.car) { var x = c.Here - q; float to = Vector2.Dot(x, h); if (to > 1f && to < 30f && Mathf.Abs(h.x * x.y - h.y * x.x) < 1.9f) want = Mathf.Min(want, DragRival.Creep(to - 6.4f)); } }
                    if (want < 0.05f) { gas = 0f; brk = 0.7f; } else if (v > want + 0.2f) { gas = 0f; brk = Mathf.Clamp01((v - want) * 0.25f); } else { brk = 0f; gas = Mathf.Clamp01((want - v) * 0.3f + 0.06f); }
                    if (Time.time - t0 > tellAt && line.Runs == runs0) { tellAt += 60f; log.Append($"\n      {DN(Time.time - t0)} s: {DragLine.Tell()}"); }
                    if (!words.StartsWith("YOUR TURN")) continue; if (turn < 0f) turn = Time.time - t0; slept += Time.deltaTime; if (slept < Mathf.Max(1f, p.sleep)) continue; end = "HIS TURN"; break;
                }
                bool ok = end == "HIS TURN" && turn < 200f && dragHitN == 0; if (ok && k < 7) good++;
                DragSay($"QUEUE {k + 1}, {p.name}: {end} after {DN(turn)} s, {line.Runs - runs0} pairs ran meanwhile, {dragHitN} contacts{dragHits} -> {(k > 6 ? "as it was before" : ok ? "PASS" : "FAIL")}{log}"); DragLine.ToolOldOrder = false;
                // out of the rows again, the line gets going without him
                gas = 0f; brk = 1f; wheel = 0f; yield return DragStand(world, 150f, -158f, 150f, 0.2f); for (float w = Time.time; Time.time - w < 45f;) yield return null;
            }
            DragSay($"QUEUE: {good} of {tried} -> {(good == tried ? "PASS" : "FAIL")}"); CollisionResponder.HitDetail -= DragHit; run.Tool = null;
        }

        // ---- two pairs home at once: do both get to the front? ----------------------------------------------------------------
        IEnumerator DragMerge(CityWorld world)
        {
            var line = DragLine.Active; if (line == null) { DragSay("MERGE none: the row dragline is off"); yield break; } yield return DragStand(world, 150f, -158f, 150f, 0.2f); for (float w0 = Time.realtimeSinceStartup; !DragLine.Settled && Time.realtimeSinceStartup - w0 < 60f;) yield return null;
            foreach (bool old in System.Environment.GetEnvironmentVariable("PSX_MERGE_OLD") == "1" ? new[] { false, true } : new[] { false })   // (1: the old rule as well, to see what it did)
            {
                int stuck = 0, n = 0; foreach (float by in old ? new[] { -3f, 0f, 3f } : new[] { -20f, -9f, -3f, 0f, 3f, 9f, 20f })
                {
                    if (DragLate("merge")) break; DragLine.ToolOldOrder = old; var two = line.ToolTwoHome(120f, 120f + by); float t0 = Time.time; var at = new[] { -1f, -1f }; n++; float close = 99f; bool thrown = false;
                    void Space() { close = Mathf.Min(close, DragRoom(two)); foreach (var d in two) foreach (var c in d.car) thrown |= c.loose; }
                    while (Time.time - t0 < 100f && (at[0] < 0f || at[1] < 0f)) { yield return null; Space(); for (int k = 0; k < 2; k++) if (at[k] < 0f && two[k].step != DragLine.Step.Home && two[k].step != DragLine.Step.Line) at[k] = Time.time - t0; }
                    bool ok = at[0] >= 0f && at[1] >= 0f && !thrown && close > 0.2f; if (!ok) stuck++; DragSay($"MERGE {(old ? "OLD" : "new")}, the right pair {DN(by)} m behind the left one: called at {DN(at[0])} s and {DN(at[1])} s, nearest {DN(close, "0.0")} m{(thrown ? ", THEY TOUCHED" : "")} -> {(ok ? "PASS" : at[0] < 0f || at[1] < 0f ? "STUCK" : "TOO CLOSE")}{(ok ? "" : "\n      " + DragLine.Tell())}");
                }
                DragSay($"MERGE {(old ? "OLD" : "new")}: {stuck} of {n} stuck or too close{(old ? "" : stuck == 0 ? " -> PASS" : " -> FAIL")}");
            }
            DragLine.ToolOldOrder = false;
            // (and the player's other car comes home at the same time: by the left side across the way of a pair from the right, or by one road with a pair)
            var run = DragRun.Active; int bad = 0, tries = 0; if (run == null || run.rival == null) yield break;
            foreach (var (lane, left, side) in new[] { (1, 80f, 1), (1, 100f, 1), (1, 120f, 1), (1, 140f, 1), (1, 160f, 1), (2, 70f, 1), (2, 112f, 1), (1, 85f, 0), (1, 128f, 0) })
            {
                if (DragLate("merge")) break; var two = line.ToolTwoHome(side == 0 ? 120f : 900f, side == 1 ? 120f : 900f); run.rival.ToolHome(lane, left); float t0 = Time.time, called = -1f, home = -1f, close = 99f; bool thrown = false; tries++;
                while (Time.time - t0 < 90f && (called < 0f || home < 0f))
                {
                    yield return null; var r = run.rival.car; var q = dragSite.Strip(r.transform.position.x, r.transform.position.z); var h = new Vector2(Vector3.Dot(r.transform.forward, dragSite.Down), Vector3.Dot(r.transform.forward, dragSite.Right)).normalized;
                    foreach (var c in two[side].car) { thrown |= c.loose; for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) close = Mathf.Min(close, (c.Here + c.Heading * (1.3f * i) - q - h * (1.3f * j)).magnitude - 1.8f); }
                    if (called < 0f && two[side].step != DragLine.Step.Home && two[side].step != DragLine.Step.Line) called = Time.time - t0; if (home < 0f && run.rival.job != DragRival.Job.Home) home = Time.time - t0;
                }
                bool ok = called >= 0f && home >= 0f && !thrown && close > 0.2f; if (!ok) bad++;
                DragSay($"MERGE with the other car, home by the {(lane < 2 ? "left" : "right")} side {DN(left, "0")} m before its place, the pair by the {(side == 0 ? "left" : "right")}: pair called at {DN(called)} s, the other car home at {DN(home)} s, nearest {DN(close)} m{(thrown ? ", THEY TOUCHED" : "")} -> {(ok ? "PASS" : called < 0f || home < 0f ? "STUCK" : "TOO CLOSE")}{(ok ? "" : "\n      " + DragLine.Tell())}");
            }
            DragSay($"MERGE with the other car: {bad} of {tries} stuck or too close -> {(bad == 0 ? "PASS" : "FAIL")}");
        }

        /// <summary>The free space between a car of the one pair and a car of the other, m: three rounds of 1.8 m on each.</summary>
        static float DragRoom(DragLine.Duo[] two)
        {
            float close = 99f; foreach (var a in two[0].car) foreach (var b in two[1].car) for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) close = Mathf.Min(close, (a.Here + a.Heading * (1.3f * i) - b.Here - b.Heading * (1.3f * j)).magnitude - 1.8f); return close;
        }
        /// <summary>The same from his seat, behind the rows on his way into the line: PSX_MERGE_BY = how far the right pair is behind the left one, m.</summary>
        IEnumerator DragMergePics(CityWorld world, OffscreenView off)
        {
            var line = DragLine.Active; if (off == null || line == null) { DragSay("MERGEPICS none"); yield break; } DebugWorldOps.SetHour(2); if (!float.TryParse(System.Environment.GetEnvironmentVariable("PSX_MERGE_BY"), NumberStyles.Float, DragCI, out float by)) by = 3f;
            foreach (var view in new[] { ChaseCamera.View.Chase, ChaseCamera.View.Cockpit })
            {
                ChaseCamera.PreviewView(view); yield return DragStand(world, -62f, -124f, 62f, 1f); for (float w0 = Time.realtimeSinceStartup; !DragLine.Settled && Time.realtimeSinceStartup - w0 < 60f;) yield return null;
                var run = DragRun.Active; if (run != null) run.Tool = () => { car.throttleInput = 0f; car.brakeInput = 1f; car.steerInput = 0f; };
                var two = line.ToolTwoHome(120f, 120f + by); float t0 = Time.time, next = 0f; int n = 0;
                while (Time.time - t0 < 100f && n < 14 && (two[0].step == DragLine.Step.Home || two[1].step == DragLine.Step.Home))
                {
                    yield return null; car.throttleInput = 0f; car.brakeInput = 1f; float first = 999f; foreach (var d in two) foreach (var c in d.car) first = Mathf.Min(first, c.Left); if (first > 64f || Time.time < next) continue; next = Time.time + 1.4f;
                    string name = $"merge_{view}_{++n:00}"; DragSay($"MERGEPICS {name}: {DN(Time.time - t0)} s, to the front {DN(two[0].car[0].Left)}/{DN(two[0].car[1].Left)} and {DN(two[1].car[0].Left)}/{DN(two[1].car[1].Left)} m, nearest {DN(DragRoom(two))} m");
                    if (dragStills) yield return DragStill(off, name); else DragShot(off, name);
                }
                if (run != null) run.Tool = null;
            }
        }

        // ---- the waiting line (dragline) -----------------------------------------------------------------------------------
        IEnumerator DragLines(CityWorld world, OffscreenView off, PopRig rig)
        {
            var line = DragLine.Active; var run = DragRun.Active; if (line == null || run == null) { DragSay("LINE none: the row dragline or dragtree is off"); yield break; }
            var was = ChaseCamera.Current; CollisionResponder.HitDetail -= DragHit; CollisionResponder.HitDetail += DragHit;
            float gas = 0f, brk = 1f, wheel = 0f; run.Tool = () => { car.throttleInput = gas; car.brakeInput = brk; car.steerInput = wheel; car.handbrakeInput = false; };
            void Go(Vector2 aim, float want)
            {
                var q = dragSite.Strip(car.Body.position.x, car.Body.position.z); var f = car.transform.forward; var h = new Vector2(Vector3.Dot(f, dragSite.Down), Vector3.Dot(f, dragSite.Right)); var d = aim - q; float v = car.forwardSpeed;
                float turn = Mathf.Atan2(h.x * d.y - h.y * d.x, Vector2.Dot(h, d)); wheel = Mathf.Clamp(Mathf.Atan(2f * car.wheelbase * Mathf.Sin(turn) / Mathf.Max(3f, d.magnitude)) * Mathf.Rad2Deg / 26f, -1f, 1f);
                if (want < 0.05f) { gas = 0f; brk = 0.6f; } else if (v > want + 0.2f) { gas = 0f; brk = Mathf.Clamp01((v - want) * 0.25f); } else { brk = 0f; gas = Mathf.Clamp01((want - v) * 0.3f + 0.06f); }
            }
            foreach (var (hn, hi) in new[] { ("noon", 2), ("night", 6) })
            {
                if (off == null && hi != 2) continue;
                DebugWorldOps.SetHour(hi); ChaseCamera.PreviewView(ChaseCamera.View.Cockpit); gas = 0f; brk = 1f; wheel = 0f;
                yield return DragStand(world, -53.25f, -100f, 90f, 2f); for (float w0 = Time.time; Time.time - w0 < 30f && line.Cars.Count < DragLine.Pairs;) yield return null;
                dragHits = ""; dragHitN = 0; float t0 = Time.time, worst = 0f, tm = Time.realtimeSinceStartup; int seen = -2, runs = line.Runs; Vector2[] way = null; int into = -1; string end = "NEVER CALLED"; float called = -1f;
                while (Time.time - t0 < 240f)
                {
                    yield return null; float n = Time.realtimeSinceStartup; worst = Mathf.Max(worst, (n - tm) * 1000f); tm = n; var q = dragSite.Strip(car.Body.position.x, car.Body.position.z);
                    if (way == null)
                    {
                        if (line.Ahead != seen) { seen = line.Ahead; DragSay($"LINE {hn} {DN(Time.time - t0, "0")} s: {(seen < 0 ? "not in the line" : seen + " pairs ahead")}; HUD \"{(DragRun.Prompt ?? "").Replace("\n", " / ")}\"; last run {line.LastRun}"); if (seen >= 0 && line.Runs == runs) { DragShot(off, "drag_line_" + hn + "_a_waiting"); tm = Time.realtimeSinceStartup; } }
                        float goal = -62f - 7f * Mathf.Max(0, line.Ahead); Go(new Vector2(-53.25f, q.y + 7f), Mathf.Min(3f, DragRival.Creep(goal - q.y)));
                        string words = DragRun.Prompt ?? "";
                        if (words.StartsWith("YOUR TURN") && goal - q.y < 1.5f) { into = words.Contains("LANE 1") ? 1 : 3; called = Time.time - t0; DragShot(off, "drag_line_" + hn + "_b_called"); tm = Time.realtimeSinceStartup; way = DragLine.WayIn(into); }
                    }
                    else
                    {
                        int k = 0; float best = 1e9f; for (int i = 0; i < way.Length; i++) { float e = (way[i] - q).sqrMagnitude; if (e < best) { best = e; k = i; } }
                        Go(way[Mathf.Min(way.Length - 1, k + 6)], k > way.Length - 16 ? 0f : 6f); if (k > way.Length - 17 && car.forwardSpeed < 0.2f) { end = run.phase == DragRun.Phase.Called ? "in the lane, the other car called" : "in the lane, phase " + run.phase; break; }
                    }
                }
                DragSay($"LINE {hn}: called after {DN(called, "0")} s into lane {into}, {end}; {line.Runs - runs} runs of others meanwhile; {dragHitN} contacts; longest frame {DN(worst)} ms{dragHits}");
                if (hn == "noon") foreach (var d in line.Cars) DragSay($"      {d.step} side {d.side}: {d.car[0].spec.id} {DN(d.car[0].Left, "0")} m to go, {d.car[1].spec.id} {DN(d.car[1].Left, "0")} m to go");
                if (off == null) continue;   // (no card: nothing to photograph, no frame to time)
                // a pair at the tires, at the tree and leaving, seen from behind the box
                yield return DragStand(world, -53.25f, -100f, 90f, 1f); ChaseCamera.PreviewView(was); var chase = rig.cam.GetComponent<ChaseCamera>() ?? FindAnyObjectByType<ChaseCamera>(); bool on = chase != null && chase.enabled; if (on) chase.enabled = false; float fov = rig.cam.fieldOfView;
                int shot = 0; DragLine.Duo who = null; for (float w0 = Time.time; Time.time - w0 < 90f && shot < 3;)
                {
                    yield return null; if (who == null) { foreach (var d in line.Cars) if (d.step == DragLine.Step.Burn && d.t > 1f) who = d; if (who == null) continue; }
                    float mid = who.side == 0 ? -9.3f : 9.3f; bool burn = shot == 0; rig.pos = burn ? dragSite.World(-22f, mid - 1f, dragSite.Lawn(-22f, mid) + 1.5f) : dragSite.World(-9f, mid, dragSite.Lawn(-9f, mid) + 1.9f); rig.rot = Quaternion.LookRotation(dragSite.World(burn ? -12f : 12f, mid, dragSite.Lawn(12f, mid) + 1.1f) - rig.pos); rig.cam.fieldOfView = 62f; rig.on = true;
                    if (burn && who.step == DragLine.Step.Burn && who.t > 2f || shot == 1 && who.clock.Running && Time.timeAsDouble > who.clock.FirstAmber + 0.7 || shot == 2 && who.step == DragLine.Step.Race && who.t > 0.5f) { yield return null; DragShot(off, "drag_line_" + hn + "_" + new[] { "c_tires", "d_tree", "e_start" }[shot]); shot++; }
                }
                rig.on = false; rig.cam.fieldOfView = fov; if (on) chase.enabled = true; DragSay($"LINE {hn}: {shot} of 3 pictures of a pair; its clock {DN((float)(who != null ? who.clock.Reaction(0) : 0), "0.000")} / {DN((float)(who != null ? who.clock.Reaction(1) : 0), "0.000")}");
                // the cost, in the line and at the start
                ChaseCamera.PreviewView(ChaseCamera.View.Cockpit);
                foreach (var (where, cs, ct, cy) in new[] { ("in the line", -46.8f, -84f, 90f), ("at the start line", -2.5f, -4.68f, 0f) })
                {
                    yield return DragStand(world, cs, ct, cy, 3f);
                    for (int k = 0; k < 4; k++)
                    {
                        line.gameObject.SetActive(k % 2 == 0); for (int i = 0; i < 20; i++) yield return null; var ms = new List<float>(); float t1 = Time.realtimeSinceStartup;
                        for (float c0 = t1; t1 - c0 < 5f;) { yield return null; float n = Time.realtimeSinceStartup; ms.Add((n - t1) * 1000f); t1 = n; }
                        ms.Sort(); int c = Mathf.Max(1, ms.Count); DragSay($"LINE COST {hn} {where}, line {(k % 2 == 0 ? "THERE" : "away")}: {c} frames, median {DN(ms[c / 2], "0.00")} ms, p95 {DN(ms[(int)(c * 0.95f)], "0.00")}, worst {DN(ms[c - 1])}");
                    }
                    line.gameObject.SetActive(true);
                }
            }
            // a push into the last car of the line
            DebugWorldOps.SetHour(2); DragLine.Shown last = null; foreach (var d in line.Cars) if (d.step == DragLine.Step.Line && (last == null || d.car[1].Left > last.Left)) last = d.car[1];
            if (last == null) DragSay("LINE PUSH nobody stands in the line");
            else
            {
                var at = dragSite.Strip(last.go.transform.position.x, last.go.transform.position.z); yield return DragStand(world, at.x, at.y - 13f, 90f, 1f); dragHits = ""; dragHitN = 0; bool loose = false; float far = 0f, t0 = Time.time, back = -1f;
                while (Time.time - t0 < 25f)
                {
                    yield return null; if (Time.time - t0 < 2.2f && !loose) { gas = 0.7f; brk = 0f; } else { gas = 0f; brk = 1f; } wheel = 0f;
                    var q = dragSite.Strip(last.go.transform.position.x, last.go.transform.position.z); far = Mathf.Max(far, (q - last.At(last.m)).magnitude); if (last.loose) loose = true; else if (loose) { back = Time.time - t0; break; }
                }
                DragSay($"LINE PUSH: {(loose ? "knocked loose" : "NOT MOVED")}, {DN(far, "0.00")} m off its way, {(back > 0f ? "back in the row after " + DN(back) + " s" : "NOT BACK")}; {dragHitN} contacts{dragHits}");
            }
            CollisionResponder.HitDetail -= DragHit; run.Tool = null; ChaseCamera.PreviewView(was); DebugWorldOps.SetHour(2);
        }

        // ---- a whole run against the other lane (dragtree) ---------------------------------------------------------------
        /// <summary>A plain hand on the player's pedals: warms the tires, rolls in, holds the brake with the revs up, leaves a moment after
        /// green, brakes past the finish. Pictures of the tree, the start, the board and the slip; the run's figures; the other car's way home.</summary>
        IEnumerator DragRace(CityWorld world, OffscreenView off, bool pics, bool quick = false, int first = 0, PopRig rig = null, bool ten = false)
        {
            var run = DragRun.Active; if (run == null || run.tree == null) { DragSay("RACE no tree: the row dragtree is off, or the strip is closed"); yield break; }
            DebugWorldOps.SetHour(2); yield return DragStand(world, 150f, -158f, 150f, quick ? 0.2f : 3f);   // (in the pits: at the lanes he would call the other car before the run is asked for)
            if (run.rival == null) { DragSay("RACE no other car"); yield break; }
            CollisionResponder.HitDetail -= DragHit; CollisionResponder.HitDetail += DragHit;
            // (his hand goes in where the player's does, ahead of the staging aid: what the coroutine wrote straight to the car would pass it by)
            float gas = 0f, brk = 1f, wheel = 0f; bool lever = false; run.Tool = () => { car.throttleInput = gas; car.brakeInput = brk; car.steerInput = wheel; car.handbrakeInput = lever; };
            var was = ChaseCamera.Current; ChaseCamera.PreviewView(ChaseCamera.View.Cockpit); var step = new WaitForFixedUpdate();
            // the other lane from the slowest to the quickest car, then the strongest rear drive leaving from the red line, then a jump start of his
            var field = new List<CarSpec>(); foreach (var c in CarCatalog.All) if (c != null && c.hp > 0 && c.kg > 0 && c.price > 0 && c.raceSusp == 0) field.Add(c);
            field.Sort((a, b) => (a.hp / (float)a.kg).CompareTo(b.hp / (float)b.kg)); CarSpec rear = null; foreach (var c in field) if (c.drv == "FR") rear = c;
            bool byHand = DragRun.ByHand;
            // the ten: lane, when his foot comes off after green, s, staged by hand, shifted by hand
            var plan = new (int lane, float react, bool hand, bool mt)[] { (0, 0.10f, false, false), (1, 0.35f, false, false), (2, 0.28f, false, false), (3, 0.22f, false, false), (1, 0.30f, false, true), (2, 0.25f, false, true), (0, 0.40f, true, true), (3, 0.32f, true, false), (1, -0.70f, false, false), (2, 2.60f, false, true) };
            int slips = 0, sound = 0; string bad = "";
            for (int k = quick ? 1 : 0; k < (quick ? 2 : ten ? plan.Length : 6); k++)   // (quick: one plain run by day, the check's)
            {
                if (!quick && DragLate("race from run " + (k + 1) + " on")) break;
                bool night = first > 0 ? first < 3 : k == 1 && !quick; if (first > 0) ChaseCamera.PreviewView((first & 1) == 0 ? ChaseCamera.View.Cockpit : ChaseCamera.View.Chase); string shot = first > 0 ? "first_" + (night ? "night" : "noon") + "_3_tree_" + ((first & 1) == 0 ? "seat" : "chase") : "drag_race" + k; bool warm = false, both = false; int into = k == 2 ? 2 : k == 3 ? 0 : k == 5 ? 3 : 1; bool pic = pics && k < 2; DebugWorldOps.SetHour(night ? 6 : 2);
                bool hand = ten ? plan[k].hand : k == 2, mt = ten && plan[k].mt; float react = ten ? plan[k].react : k == 3 ? -0.7f : 0.1f; float shiftAt = 0f; int shifts = 0; if (ten) { into = plan[k].lane; night = false; }
                car.manualMode = mt; run.ToolSpec = ten ? field[(int)((0.05f + 0.09f * k) * (field.Count - 1))] : k == 4 && rear != null ? rear : field.Count > 0 ? field[(int)((k == 0 ? 0.04f : k == 1 ? 0.35f : k == 2 ? 0.65f : k == 3 ? 0.9f : 0.5f) * (field.Count - 1))] : null;
                run.rival.ToolRevs = !ten && k == 4 ? 99999f : 0f; run.rival.ToolReaction = quick ? 0.15f : !ten && k == 5 ? -0.08f : float.NaN; DragRun.ByHand = car.allowReverse = hand; bool past = false, backed = false;
                dragHits = ""; dragHitN = 0; dragShotAt = 0f; run.ToolRun(into); yield return null; while (run.Cutting) yield return null; if (run.lane >= 0) into = run.lane;   // (a pair on that side: he was set down on the other one)
                float t0 = Time.time, burn = 0f; double greenAt = double.NaN; bool ambers = false, lit = false, half = false, done = false; string end = "TIME OUT"; float hold = -1f; var last = run.Last;
                float worstMs = 0f, shotMs = 0f, tm = Time.realtimeSinceStartup; string worstAt = ""; string rolled = "never staged"; var found = new DragRan { end = "TIME OUT" };
                while (Time.time - t0 < 150f)
                {
                    yield return null; float n = Time.realtimeSinceStartup; if (dragShotAt > tm) { shotMs = Mathf.Max(shotMs, (n - tm) * 1000f); tm = n; dragShotAt = 0f; }   // (a frame in which a picture was read back and saved is no frame of the game)
                    if (run.phase != DragRun.Phase.Done && (n - tm) * 1000f > worstMs) { worstMs = (n - tm) * 1000f; worstAt = $"{run.phase} {DN(Time.time - t0)} s, line {(DragLine.Active == null ? "-" : DragLine.Active.Runs + " runs")}"; } tm = n;
                    var q = dragSite.Strip(car.Body.position.x, car.Body.position.z); float x = (float)DragRival.FrontAxle(dragSite, car), v = car.forwardSpeed; lever = false;
                    float aim = Mathf.Clamp(0.55f * v, 6f, 40f); var f = car.transform.forward; wheel = Mathf.Clamp((Mathf.Atan2(DragSite.Lanes[into] - q.y, aim) - Mathf.Atan2(Vector3.Dot(f, dragSite.Right), Vector3.Dot(f, dragSite.Down))) * 1.6f, -1f, 1f);
                    if (run.phase == DragRun.Phase.Called)
                    {
                        if (x < -4.2f && burn < 2.5f && x > -15f) { gas = 1f; bool fd = car.frontDriveShare > 0.999f; brk = fd ? 0f : 1f; lever = fd; if (Mathf.Abs(v) < 0.6f) burn += Time.deltaTime; if (!warm && pic && burn > 1.8f) { warm = true; DragShot(off, shot + "_a_burnout"); } }
                        else if (car.OnMark && car.GridNoBurn)
                        {
                            if (hold < 0f) { hold = Time.time; found.staged = true; found.inLamps = run.clock.lane[into & 1].Pre && run.clock.lane[into & 1].Staged; found.cm = x * 100f; found.after = Time.time - t0; rolled = $"{(hand ? $"by hand, {(backed ? "past the beam and back, " : "never went past, ")}lamps {run.clock.lane[into & 1].Pre}/{run.clock.lane[into & 1].Staged}, " : "")}staged {DN(Time.time - t0)} s after the cut, front axle {DN(x * 100f, "0")} cm from the beam"; if (pic) DragShot(off, "drag_race" + k + "_a_staged"); }
                            brk = 1f; Revs();
                        }
                        else if (hand && x > -6f)   // staged by hand: a light foot, two feet too far, back up, stop in the beam
                        {
                            if (!past) { gas = x < 0.45f && v < 0.9f ? 0.14f : 0f; brk = x > 0.45f ? 0.6f : 0f; if (x > 0.45f && v < 0.05f) past = true; }
                            else if (!backed) { gas = 0f; brk = v > -0.45f ? 0.35f : 0f; if (x < 0.1f) { backed = true; } }
                            else if (car.currentGear == -1 && v < -0.06f) { gas = 0.25f; brk = 0f; }   // (in reverse the gas is the brake)
                            else { gas = 0f; brk = 0.6f; }
                        }
                        else { gas = v < (x < -8f ? 4f : 9f) ? 0.5f : 0f; brk = 0f; }
                    }
                    else if (run.phase == DragRun.Phase.Tree || run.phase == DragRun.Phase.Run)
                    {
                        if (!ambers && pic && run.clock.Running && Time.timeAsDouble > run.clock.FirstAmber + 0.7) { ambers = true; DragShot(off, shot + "_b_ambers"); }
                        // (both cars from behind the box, as a man at the wall sees them)
                        if (!both && first > 0 && rig != null && ambers && !lit && Time.timeAsDouble > run.clock.FirstAmber + 0.85)
                        {
                            both = true; float mid = into < 2 ? -9.3f : 9.3f, fov = rig.cam.fieldOfView; var chase = rig.cam.GetComponent<ChaseCamera>() ?? FindAnyObjectByType<ChaseCamera>(); bool on = chase != null && chase.enabled; if (on) chase.enabled = false;
                            rig.pos = dragSite.World(-11f, mid, dragSite.Lawn(-11f, mid) + 1.75f); rig.rot = Quaternion.LookRotation(dragSite.World(14f, mid, dragSite.Lawn(14f, mid) + 1.6f) - rig.pos); rig.cam.fieldOfView = 62f; rig.on = true; yield return null; DragShot(off, shot + "_b2_both"); rig.on = false; rig.cam.fieldOfView = fov; if (on) chase.enabled = true; tm = Time.realtimeSinceStartup;
                        }
                        if (!lit && Time.timeAsDouble > run.clock.Green + 0.1) { lit = true; greenAt = run.clock.Green; if (pic || pics && k == 3) DragShot(off, shot + "_c_green"); }
                        if (mt && Time.time > shiftAt && car.currentRPM > 0.96f * car.redlineRPM && run.clock.lane[into & 1].Gone && car.currentGear < 6) { car.ShiftTo(car.currentGear + 1); shifts++; shiftAt = Time.time + 0.45f; }
                        if (x < 0.15f && Time.timeAsDouble < run.clock.Green + react) { brk = 1f; Revs(); }   // (the fourth run leaves early: a red light)
                        else { brk = 0f; gas = 1f; }
                        if (!half && pic && q.x > 150f) { half = true; DragShot(off, shot + "_d_run"); }
                    }
                    else { if (!done) { done = true; if (pic) DragShot(off, shot + "_e_finish"); } gas = 0f; brk = v > 12f ? 0.5f : 0.9f; if (v < 0.5f) { end = "stopped at s " + DN(q.x); break; } }
                }
                brk = 1f; gas = 0f;
                var sheet = run.Last; bool fresh = !ReferenceEquals(sheet, last);
                DragSay($"RACE {k + 1}, lane {into}{(night ? ", night" : "")}: {rolled}; {end}; {(fresh ? sheet.OneLine : "NO SLIP, phase " + run.phase)}; launched at {DN(car.LaunchedAtRPM, "0")} rpm, tires {DN(car.TireHeat, "0.00")}; off the middle of the lane {DN(run.Wander[into & 1])} m; {dragHitN} contacts; longest frame {DN(worstMs)} ms (at {worstAt}){(shotMs > 0f ? $", {DN(shotMs)} ms where a picture was saved" : "")}{dragHits}");
                var other = run.clock.lane[(into ^ 1) & 1]; var his = run.rival.spec; float lbHp = his != null ? his.kg * 2.2046f / Mathf.Max(1, his.hp) : 0f;
                DragSay($"      other lane: {(his != null ? $"{his.id} {his.hp} hp {his.kg} kg {his.drv}" : "?")}, reaction {DN((float)run.clock.Reaction((into ^ 1) & 1), "0.000")}, {(other.Red ? "RED, " : "")}{(other.Finished ? $"{DN((float)other.Et(DragClock.B1320), "0.000")} s at {DN((float)other.QuarterMph)} mph" : "no time: " + (other.Out ?? "not finished"))} (rule of thumb {DN(5.825f * Mathf.Pow(lbHp, 1f / 3f), "0.0")} s, {DN(lbHp > 0f ? 234f * Mathf.Pow(1f / lbHp, 1f / 3f) : 0f, "0")} mph); launched at {DN(run.rival.car.LaunchedAtRPM, "0")} rpm; off the middle of his lane {DN(run.Wander[(into ^ 1) & 1])} m{(run.Wander[0] > 3.7f || run.Wander[1] > 3.7f ? " A TIRE OVER THE LINE" : "")}");
                found.end = end; found.his = his != null ? his.id : "?"; found.et = other.Finished && !other.Red ? (float)other.Et(DragClock.B1320) : 0f; found.rule = lbHp > 0f ? 5.825f * Mathf.Pow(lbHp, 1f / 3f) : 0f; found.wander = run.Wander[(into ^ 1) & 1]; var my = run.clock.lane[into & 1]; found.mine = my.Finished ? (float)my.Et(DragClock.B1320) : 0f; found.mineWander = run.Wander[into & 1]; found.hits = dragHitN;
                if (quick) for (float h0 = Time.time; Time.time - h0 < 60f && !found.home;) { yield return null; var r = dragSite.Strip(run.rival.car.transform.position.x, run.rival.car.transform.position.z); found.home = run.rival.job == DragRival.Job.Home && Mathf.Abs(r.y) > 19.5f && r.x > 380f; }
                dragRan = found;
                if (ten)
                {
                    var mineL = run.clock.lane[into & 1]; bool red = react < 0f; run.OpenSlip(); for (int i = 0; i < 6; i++) yield return null; var page = run.GetComponent<DragSlip>(); bool open = page != null && page.IsOpen; if (open) page.ToolClose(); yield return null;
                    float got = fresh ? (float)sheet.reaction : float.NaN; bool ok = fresh && open && (red ? sheet.OneLine.Contains("RED") : sheet.et > 5.0 && sheet.et < 40.0 && Mathf.Abs(got - react) < 0.35f);
                    if (fresh && open) slips++; if (ok) sound++; else bad += " " + (k + 1);
                    DragSay($"TEN {k + 1}: lane {into + 1}, {(mt ? "manual, " + shifts + " shifts" : "automatic")}, staged {(hand ? "by hand" : "with the help")}, foot off {DN(react, "0.00")} s after green -> reaction {DN(got, "0.000")}, quarter {(fresh ? DN((float)sheet.et, "0.000") : "-")} s; time slip {(open ? "shown" : "NONE")} \"{(fresh ? sheet.Verdict.Replace("\n", " / ") : "")}\" {(ok ? "PASS" : "FAIL")}");
                }
                if (fresh && pic) { run.OpenSlip(); yield return null; DragPage(off, "DragSlipCanvas"); for (int i = 0; i < 12; i++) yield return null; DragShot(off, shot + "_f_slip"); run.GetComponent<DragSlip>()?.ToolClose(); yield return null; }
                // his way home, once on each side (the ground under him is there as long as the player stays near)
                if (!quick && !ten && (k == 0 || k == 2))
                {
                    gas = brk = 0f; lever = true;   // (he stands on the lever: by hand the held brake is reverse gear, and it drove him backwards into a wall)
                    float h0 = Time.time; float far = 0f, sLast = 0f; while (Time.time - h0 < 220f && !(run.rival.Waiting)) { yield return new WaitForSeconds(0.5f); var r = dragSite.Strip(run.rival.car.transform.position.x, run.rival.car.transform.position.z); if (dragSite.Dist(r.x, r.y) > far) { far = dragSite.Dist(r.x, r.y); sLast = r.x; } }
                    var e = dragSite.Strip(run.rival.car.transform.position.x, run.rival.car.transform.position.z);
                    DragSay($"      home: {(run.rival.Waiting ? "back at the line" : "STILL ON HIS WAY, " + run.rival.job)} after {DN(Time.time - h0, "0")} s at s {DN(e.x)} t {DN(e.y)}; farthest off the paving {DN(Mathf.Max(0f, far))} m at s {DN(sLast)}");
                }
            }
            if (ten) DragSay($"TEN RUNS: {slips} time slips, {sound} sound{(bad != "" ? ", NOT:" + bad : "")} -> {(slips == plan.Length && sound == plan.Length ? "PASS" : "FAIL")}"); car.manualMode = false;
            CollisionResponder.HitDetail -= DragHit; run.Tool = null; run.ToolSpec = null; run.rival.ToolRevs = 0f; run.rival.ToolReaction = float.NaN; DragRun.ByHand = byHand; car.allowReverse = false; ChaseCamera.PreviewView(was); DebugWorldOps.SetHour(2);
            void Revs() { float want = car.LaunchKnown ? car.LaunchBest : 0.55f * car.redlineRPM; gas = LaunchGrid.GasFor(want, car.currentRPM); }
        }

        void DragHit(CollisionResponder r, Collision c, float mps, bool hard, Vector3 n)
        {
            if (r == null || r.GetComponent<CarController>() != car) return;
            var q = dragSite.Strip(car.transform.position.x, car.transform.position.z); dragHitN++;
            if (dragHitN <= 12) dragHits += $"\n      hit {(c.collider != null ? (c.collider.transform.parent != null ? c.collider.transform.parent.name + "/" : "") + c.collider.name : "?")} at {DN(mps)} m/s, s {DN(q.x)} t {DN(q.y)}, normal {n.ToString("0.00", DragCI)}" + DragWho(q);
        }

        /// <summary>Who ran into whom: his speed, and the nearest car of the line, its speed and where it is as he sees it.</summary>
        string DragWho(Vector2 q)
        {
            var line = DragLine.Active; if (line == null) return ""; var f = car.transform.forward; var h = new Vector2(Vector3.Dot(f, dragSite.Down), Vector3.Dot(f, dragSite.Right)).normalized; float best = 8f; string who = "";
            foreach (var d in line.Cars) foreach (var c in d.car) { if (c == null) continue; var x = c.Here - q; if (x.magnitude >= best) continue; best = x.magnitude; who = $"; he {DN(car.forwardSpeed)} m/s, {c.spec.id} {DN(c.v)} m/s, {DN(Vector2.Dot(x, h))} m ahead, {DN(h.x * x.y - h.y * x.x)} m right, {d.step}"; }
            return who;
        }

        /// <summary>Chase points along the way (s, t). topMps 0: full throttle to a quarter mile, then the brakes.</summary>
        IEnumerator DragDrive(CityWorld world, string name, List<Vector2> way, float topMps, bool race)
        {
            if (way.Count < 2) { DragSay("DRIVE " + name + ": no way"); yield break; }
            var d0 = way[1] - way[0]; yield return DragStand(world, way[0].x, way[0].y, Mathf.Atan2(d0.y, d0.x) * Mathf.Rad2Deg, 1.5f);
            var cum = new float[way.Count]; for (int i = 1; i < way.Count; i++) cum[i] = cum[i - 1] + (way[i] - way[i - 1]).magnitude; float len = cum[way.Count - 1];
            Vector2 At(float m) { int i = 1; while (i < way.Count - 1 && cum[i] < m) i++; return Vector2.LerpUnclamped(way[i - 1], way[i], Mathf.Clamp01((m - cum[i - 1]) / Mathf.Max(0.01f, cum[i] - cum[i - 1]))); }
            dragHits = ""; dragHitN = 0; var stood = new Dictionary<string, int>(); int ticks = 0, air = 0, tick = 0; float vyWas = 0f, worst = 0f, worstS = 0f, worstT = 0f, off = 0f, offS = 0f, tilt = 0f; float m0 = 0f, waited = 0f, tGo = -1f, tEt = -1f, vEt = 0f, t60 = -1f, stuck = 0f;
            var jolts = new List<float>(); var step = new WaitForFixedUpdate(); var body = car.Body; car.handbrakeInput = false;
            string end = "arrived";
            for (float t0 = Time.fixedTime; ;)
            {
                yield return step;
                if (Time.fixedTime - t0 > 240f) { end = "TIME OUT"; break; }
                var p = car.transform.position; var q = dragSite.Strip(p.x, p.z); float v = Vector3.Dot(body.linearVelocity, car.transform.forward);
                // the nearest point of the way, never backward
                float best = float.MaxValue, bm = m0; for (float m = m0; m < Mathf.Min(len, m0 + 25f); m += 0.5f) { float e = (At(m) - q).sqrMagnitude; if (e < best) { best = e; bm = m; } }
                m0 = bm; if (Mathf.Sqrt(best) > off) { off = Mathf.Sqrt(best); offS = q.x; }
                if (m0 > len - 2.5f || race && tEt > 0f && v < 14f && q.x > 760f) break;
                var aim = At(Mathf.Min(len, m0 + Mathf.Clamp(0.55f * v, 4.5f, 40f))) - q;
                var f = car.transform.forward; var fs = new Vector2(Vector3.Dot(f, dragSite.Down), Vector3.Dot(f, dragSite.Right));
                float turn = Mathf.Atan2(fs.x * aim.y - fs.y * aim.x, Vector2.Dot(fs, aim));   // (to the right: +)
                float wheel = Mathf.Atan(2f * car.wheelbase * Mathf.Sin(turn) / Mathf.Max(3f, aim.magnitude)) * Mathf.Rad2Deg;
                car.steerInput = Mathf.Clamp(wheel / 26f, -1f, 1f);
                float want = topMps;
                if (race) want = tEt < 0f ? 999f : q.x < 640f ? 38f : 12f;
                else for (float a = 4f; a < 30f; a += 4f) { var u = At(m0 + a) - At(m0 + a - 3f); var u2 = At(m0 + a + 4f) - At(m0 + a + 1f); if (u.sqrMagnitude > 0.1f && u2.sqrMagnitude > 0.1f && Vector2.Angle(u, u2) > 14f) want = Mathf.Min(want, 5.5f); }
                // (a car of the line in front of him: he brakes and waits, as anybody would. One that runs into HIM still counts)
                float gap = race ? 1e9f : DragLine.InFront(q, fs.normalized, 2.2f); if (gap < 60f) want = Mathf.Min(want, gap < 2.5f ? 0f : Mathf.Sqrt(2f * 1.5f * (gap - 2.5f)));
                car.throttleInput = v < want ? race && tEt < 0f ? 1f : Mathf.Clamp01((want - v) * 0.25f + 0.1f) : 0f; car.brakeInput = want < 0.05f ? 0.7f : v > want + (gap < 60f ? 0.2f : 1f) ? Mathf.Clamp01((v - want) * (gap < 60f ? 0.3f : 0.12f)) : 0f; if (gap < 4f) waited += Time.fixedDeltaTime;
                ticks++; int g = 0; for (int i = 0; i < 4; i++) if (car.wheelContacts[i].grounded) g++; if (g < 3) air++;
                float vy = body.linearVelocity.y, j = Mathf.Abs(vy - vyWas) / Time.fixedDeltaTime; vyWas = vy; if (ticks > 20) { jolts.Add(j); if (j > worst) { worst = j; worstS = q.x; worstT = q.y; } }
                tilt = Mathf.Max(tilt, Vector3.Angle(car.transform.up, Vector3.up));
                if ((tick++ & 7) == 0)
                    for (int i = 0; i < 4; i++)
                        if (car.wheelContacts[i].grounded && Physics.Raycast(car.wheelContacts[i].point + Vector3.up * 0.3f, Vector3.down, out var hit, 0.6f, ~((1 << 2) | (1 << 10)), QueryTriggerInteraction.Ignore))
                        { string n = hit.collider.name; int k = n.IndexOf(' '); k = k > 0 ? n.IndexOf(' ', k + 1) : -1; if (k > 0) n = n.Substring(0, k); if (hit.collider.transform.parent != null && !n.StartsWith("Drag")) n = "city " + hit.collider.name; stood.TryGetValue(n, out int c); stood[n] = c + 1; }
                if (race) { if (tGo < 0f && q.x > 0.3f) tGo = Time.fixedTime; if (t60 < 0f && q.x > 18.288f) t60 = Time.fixedTime; if (tEt < 0f && q.x > DragSite.QuarterMile) { tEt = Time.fixedTime; vEt = v; } }
                stuck = v < 0.5f && gap > 4f ? stuck + Time.fixedDeltaTime : 0f; if (stuck > 8f) { end = "STUCK"; break; }
            }
            var at = dragSite.Strip(car.transform.position.x, car.transform.position.z);
            car.throttleInput = 0f; car.brakeInput = 1f; car.steerInput = 0f;
            dragDrove = new DragDrove { end = end, hits = dragHitN, air = air, ticks = ticks, jolt = worst, off = off, tilt = tilt }; jolts.Sort(); var where = new StringBuilder(); foreach (var kv in stood) where.Append(' ').Append(kv.Key).Append(' ').Append(kv.Value);
            DragSay($"DRIVE {name}: {end} at s {DN(at.x)} t {DN(at.y)}, {DN(m0, "0")} of {DN(len, "0")} m; {dragHitN} contacts; fewer than 3 wheels down {air} of {ticks} steps; up-and-down jolt p99 {DN(jolts.Count > 0 ? jolts[(int)(jolts.Count * 0.99f)] : 0f)}, worst {DN(worst)} m/s2 at s {DN(worstS)} t {DN(worstT)}; most tilt {DN(tilt)} deg; {DN(off)} m off its way at the most (s {DN(offS)})"
                    + (race ? $"; 60 ft {DN(t60 - tGo, "0.00")} s, quarter mile {DN(tEt - tGo, "0.00")} s at {DN(vEt * 2.23694f)} mph" : "") + (waited > 0.5f ? $"; waited {DN(waited, "0")} s behind a car of the line" : "") + "; wheels on:" + where + dragHits);
        }
    }
}
