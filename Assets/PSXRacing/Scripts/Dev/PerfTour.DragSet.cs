using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using PSXRacing.City;
using PSXRacing.LifeSim;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// The strip's second set of measuring parts (dragstrip-1226; PerfTour.Drag.cs has the list and the way they are asked for):
    ///   set     the owner's pictures by day and night: the sign from the boulevard, the way in, the lanes, four runs
    ///   yard    the pits by day and night, and one parked car with and without the dull rubber
    ///   pop     drives down the way in, the track and the return road, keeps what the driver's eye saw, stands at the same places again and compares:
    ///           whatever is only there the second time came in late
    ///   plate   the back of his car at eleven places, once for every way of keeping the license plate off its panel (PlateLamps.SetPull, where
    ///           the code under test has it: PSX_PLATE_TELL=1 writes how far off it is)
    ///   slip    the time slip over the game from the seat and from outside, and a minute on brake and gas at the line
    ///   his     the owner's own picture of 2026-12-28 (grass between two long brick blocks), from where he stood, and the boulevard both ways: strip on or off
    ///   still   no card needed: brake and gas at the line and in the water box, a wait in the line, a stand in the pits; nobody calls him stuck
    ///   wheels  no card needed: every parked car and every car of the line has four wheels, and they stand on the ground
    /// </summary>
    public partial class PerfTour
    {
        /// <summary>The brake held until everything has settled and the view's name is off the screen.</summary>
        IEnumerator DragCalm(float s)
        {
            for (float w0 = Time.unscaledTime; Time.unscaledTime - w0 < s || Time.unscaledTime - ChaseCamera.ChangedAt < 2.7f;) { car.throttleInput = 0f; car.brakeInput = 1f; yield return null; }
        }
        IEnumerator DragEye(PopRig rig, OffscreenView off, string name, Vector3 from, Vector3 to, float fov, float wait = 1.2f)
        {
            var chase = rig.cam.GetComponent<ChaseCamera>() ?? FindAnyObjectByType<ChaseCamera>(); bool on = chase != null && chase.enabled; if (on) chase.enabled = false; float was = rig.cam.fieldOfView;
            rig.pos = from; rig.rot = Quaternion.LookRotation(to - from); rig.cam.fieldOfView = fov; rig.on = true; yield return DragCalm(wait);
            DragShot(off, name); rig.on = false; rig.cam.fieldOfView = was; if (on) chase.enabled = true; yield return null;
        }
        Vector3 DragAt(float s, float t, float up) => dragSite.World(s, t, dragSite.Lawn(s, t) + up);

        IEnumerator DragSet(CityWorld world, OffscreenView off, PopRig rig, bool yard)
        {
            if (GetComponent<DragShadowKeeper>() == null) gameObject.AddComponent<DragShadowKeeper>();
            var was = ChaseCamera.Current; var line = DragLine.Active; var stalls = DragStrip.PitStalls(dragSite);
            foreach (var (hn, hi) in new[] { ("noon", 2), ("night", 6) })
            {
                DebugWorldOps.SetHour(hi); for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < 4f;) yield return null;
                foreach (var (name, s, t, yaw, seat) in yard ? new[] { ("8_pits", 150f, -158f, 150f, true), ("8_pits_aisle", 96f, -147f, 0f, false) } : new[] { ("1_sign", -586.5f, -84f, -84f, true), ("2_turn_in", -586.5f, -124f, -90f, false), ("3_drive_in", -500f, DragStrip.DriveMid(-500f) + 1.8f, 3.8f, false), ("4_lanes", -53.25f, -97f, 90f, true) })
                {
                    ChaseCamera.PreviewView(ChaseCamera.View.Chase); yield return DragStand(world, s, t, yaw, 2f);
                    if (name == "4_lanes" && line != null) for (float w0 = Time.time; Time.time - w0 < 60f && (line.Cars.Count < DragLine.Pairs || line.Ahead < 1);) { car.throttleInput = 0f; car.brakeInput = 1f; yield return null; }
                    yield return DragCalm(1f); DragShot(off, "set_" + hn + "_" + name + "_chase"); DragSay($"SET {hn} {name}: HUD \"{(DragRun.Prompt ?? "").Replace("\n", " / ")}\"; {(line == null ? "no line" : line.Ahead + " pairs ahead of him")}");
                    if (seat) { ChaseCamera.PreviewView(ChaseCamera.View.Cockpit); yield return DragCalm(1f); DragShot(off, "set_" + hn + "_" + name + "_seat"); }
                    if (name == "4_lanes") { ChaseCamera.PreviewView(ChaseCamera.View.Chase); yield return DragEye(rig, off, "set_" + hn + "_4_lanes_a", DragAt(-33f, -50f, 3.2f), DragAt(-55f, -86f, 0.8f), 58f); yield return DragEye(rig, off, "set_" + hn + "_4_lanes_b", DragAt(-70f, -47f, 3.2f), DragAt(-50f, -82f, 0.8f), 58f); }
                    if (name == "2_turn_in") yield return DragEye(rig, off, "set_" + hn + "_2_fence", DragAt(-538f, DragStrip.DriveMid(-538f) + 3f, 1.7f), DragAt(-500f, DragStrip.DriveMid(-500f) - 7f, 1.2f), 58f);
                    if (name == "8_pits")
                        for (int i = 0; i < 2 && i < stalls.Count; i++) { var p = stalls[i * 3 < stalls.Count ? i * 3 : i]; float o = p.t < -147f ? 1f : -1f; yield return DragEye(rig, off, "set_" + hn + "_8_pit_things_" + (i + 1), DragAt(p.s - 1.5f * p.to, p.t + o * 7.5f, 1.75f), DragAt(p.s + 1.2f * p.to, p.t, 0.6f), 50f); }
                }
                if (yard) { if (hn == "noon") yield return DragRubber(world, off, rig); } else foreach (int k in hn == "noon" ? new[] { 4 } : new[] { 1, 2 }) yield return DragRace(world, off, true, true, k, rig);
            }
            if (yard) DragSay("SET pit places dressed: " + DragStrip.PitPlaces + " of " + stalls.Count); else yield return DragRace(world, off, true, true, 3, rig);
            ChaseCamera.PreviewView(was); DebugWorldOps.SetHour(2);
        }

        /// <summary>His picture 05 of 2026-12-28, "it is not fully loaded": he stood between the stands' places, looking down the track and a little
        /// left, at 8:30 in the morning. Then what a driver sees of the place from the boulevard, from either side.</summary>
        IEnumerator DragHis(CityWorld world, OffscreenView off)
        {
            var was = ChaseCamera.Current; ChaseCamera.PreviewView(ChaseCamera.View.Chase); DebugWorldOps.SetHour(1); for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < 4f;) yield return null;
            foreach (var (name, s, t, yaw) in new[] { ("picture05", -43f, 21f, -17f), ("boulevard_from_east", -586.5f, -40f, -86f), ("boulevard_from_west", -596f, -262f, 88f) })
            {
                yield return DragStand(world, s, t, yaw, 3f); yield return DragCalm(1f); DragShot(off, "his_" + (DragStrip.Open ? "on_" : "off_") + name);
                DragSay($"HIS {name}: strip {(DragStrip.Open ? "OPEN" : "closed")}, the car at s {DN(dragSite.Strip(car.transform.position.x, car.transform.position.z).x)} t {DN(dragSite.Strip(car.transform.position.x, car.transform.position.z).y)}");
            }
            ChaseCamera.PreviewView(was); DebugWorldOps.SetHour(2);
        }

        /// <summary>The two signs 600 ft before the drive as a driver meets them (330 and 150 ft before the sign, the round map in the picture), by day and by
        /// night; the round map where the free drive begins, 13 miles away.</summary>
        IEnumerator DragAhead(CityWorld world, OffscreenView off)
        {
            var was = ChaseCamera.Current; ChaseCamera.PreviewView(ChaseCamera.View.Chase); float gate = -153f;
            string few = System.Environment.GetEnvironmentVariable("PSX_DRAG_AHEAD");   // (the names of the wanted ones, without the card each takes minutes)
            foreach (var (hn, hi) in new[] { ("noon", 2), ("night", 6) })
            {
                DebugWorldOps.SetHour(hi); for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < 3f;) yield return null;
                foreach (var (name, t, way) in new[] { ("east_330ft", gate + DragStrip.AheadM + 100f, -1), ("east_150ft", gate + DragStrip.AheadM + 46f, -1), ("west_330ft", gate - DragStrip.AheadM - 100f, 1), ("west_150ft", gate - DragStrip.AheadM - 46f, 1) })
                {
                    if (!string.IsNullOrEmpty(few) && !few.Contains(hn + "_" + name)) continue;
                    // (in the right lane of the road as it runs there)
                    if (!DragStrip.Boulevard(CityMap.Get(), t, way, out var road, out var mid, out var dir)) continue; var lane = mid + new Vector2(dir.y, -dir.x) * (0.27f * road.width); var st = dragSite.Strip(lane.x, lane.y);
                    yield return DragStand(world, st.x, st.y, Vector3.SignedAngle(dragSite.Down, new Vector3(dir.x, 0f, dir.y), Vector3.up), 2f); yield return DragCalm(1f); DragShot(off, "ahead_" + hn + "_" + name);
                }
            }
            if (!string.IsNullOrEmpty(few)) { ChaseCamera.PreviewView(was); yield break; }
            DebugWorldOps.SetHour(2); world.EnsureRing(dragHome, 1); yield return null; car.TeleportTo(dragHome + Vector3.up * 0.1f, dragHomeTurn); for (float t0 = Time.time; Time.time - t0 < 5f;) { car.throttleInput = 0f; car.brakeInput = 1f; yield return null; } DragShot(off, "ahead_map_from_home");
            ChaseCamera.PreviewView(was);
        }

        IEnumerator DragSlips(CityWorld world, OffscreenView off, PopRig rig)
        {
            yield return DragRace(world, off, true, true, 4, rig); var run = DragRun.Active; if (run == null || run.Last == null) yield break;
            foreach (var view in new[] { ChaseCamera.View.Cockpit, ChaseCamera.View.Chase })
            {
                ChaseCamera.PreviewView(view); DebugWorldOps.SetHour(2); for (float t0 = Time.time; Time.time - t0 < 1.5f;) { car.throttleInput = 0f; car.brakeInput = 1f; yield return null; }
                run.OpenSlip(); yield return null; DragPage(off, "DragSlipCanvas"); for (int i = 0; i < 12; i++) yield return null; DragShot(off, "slip_" + (view == ChaseCamera.View.Chase ? "chase" : "seat")); run.GetComponent<DragSlip>()?.ToolClose(); yield return null;
            }
        }

        /// <summary>The light concrete beside the start (the coordinator, 12-30: stripes like a bar code near the camera). One place, one eye, and one after
        /// the other what could draw them left out.</summary>
        IEnumerator DragSlab(CityWorld world, OffscreenView off)
        {
            if (off == null) { DragSay("SLAB needs a picture"); yield break; }
            DebugWorldOps.SetHour(2); var keeper = new GameObject("shadow keeper").AddComponent<DragShadowKeeper>(); ChaseCamera.PreviewView(ChaseCamera.View.Chase);
            yield return DragStand(world, -1.6f, DragSite.Lanes[2], 0f, 1.5f); var run = DragRun.Active; if (run != null) run.Tool = () => { car.throttleInput = 0f; car.brakeInput = 1f; car.steerInput = 0f; };
            for (float w = Time.realtimeSinceStartup; Time.realtimeSinceStartup - w < 8f;) yield return null;
            string cut = null; int Id(string n) => Shader.PropertyToID(n); void Zero(string n) { var v = Shader.GetGlobalVector(Id(n)); v.x = 0f; Shader.SetGlobalVector(Id(n), v); }
            System.Action<UnityEngine.Rendering.ScriptableRenderContext, Camera> hook = (c, cam) => { if (cut == "sun") { Zero("_PSXShadowParams"); Zero("_PSXCarShadowParams"); } else if (cut == "sky") Zero("_PSXSkyParams"); else if (cut == "cars") Zero("_PSXCarShadowParams"); else if (cut == "all three") { Zero("_PSXShadowParams"); Zero("_PSXCarShadowParams"); Zero("_PSXSkyParams"); } };
            UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += hook;
            Material slab = null; var at = dragSite.World(0f, 9.3f, 0f); foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) if (r.bounds.Contains(new Vector3(at.x, r.bounds.center.y, at.z)) && r.name.StartsWith("Drag Paving")) foreach (var m in r.sharedMaterials) if (m != null && m == DragStrip.MaterialOf(DragSite.Mat.Launch)) slab = m;
            DragSay($"SLAB {SystemInfo.graphicsDeviceName}, sun map level {SunShadows.Level}, sun {SunShadows.Strength:0.00}, sky {SunShadows.SkyStrength:0.00}, drawn {SunShadows.DrawnLast}, sky drawn {SunShadows.SkyDrawnLast}, material {(slab != null ? slab.name + " " + string.Join(" ", slab.shaderKeywords) : "not found")}");
            // (what stands right over the slab for the sun, and for the sky)
            var over = new List<string>(); foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                bool stand = SunShadows.ShadowStandIns.Contains(r); if (!stand && !(r.enabled && r.gameObject.activeInHierarchy && SunShadows.WouldCast(r))) continue; var b = r.bounds; b.Expand(new Vector3(2f, 400f, 2f)); if (!b.Contains(new Vector3(at.x, b.center.y, at.z))) continue;
                over.Add($"{r.name}{(stand ? " (stand-in)" : "")} {r.bounds.min.y - car.transform.position.y:0.00} to {r.bounds.max.y - car.transform.position.y:0.00} m, {r.bounds.size.x:0} x {r.bounds.size.z:0}");
            }
            DragSay("SLAB over it: " + (over.Count == 0 ? "nothing" : string.Join("; ", over)));
            IEnumerator Two(string name)
            {
                if (dragStills) { yield return DragStill(off, "slab_" + name); yield return DragStill(off, "slab_" + name + "_near", new Vector3(-6f, 6.6f, 2.2f), new Vector3(0f, 9.6f, -0.3f)); }
                else { for (int i = 0; i < 8; i++) yield return null; DragShot(off, "slab_" + name); yield return DragStill(off, "slab_" + name + "_near", new Vector3(-6f, 6.6f, 2.2f), new Vector3(0f, 9.6f, -0.3f)); off.enabled = true; }
            }
            foreach (var (name, what) in new[] { ("as_it_is", (string)null), ("no_sun_map", "sun"), ("no_car_map", "cars"), ("no_sky_map", "sky"), ("no_maps", "all three") }) { cut = what; yield return Two(name); DragSay($"SLAB {name}: level {SunShadows.Level}"); }
            cut = null; bool rel = HDRelief.On; HDRelief.On = !rel; yield return Two("relief_other"); HDRelief.On = rel;
            // (what else takes the same share of every colour: the ambient occlusion, and his own car with its shadow and its lamps)
            bool ao = PerfSwitches.AOOff; PerfSwitches.AOOff = !ao; yield return Two("no_ao"); PerfSwitches.AOOff = ao; bool smooth = PerfSwitches.AOSmooth; PerfSwitches.AOSmooth = !smooth; yield return Two("ao_smooth_other"); PerfSwitches.AOSmooth = smooth;
            var parts = new List<Renderer>(); foreach (var r in car.GetComponentsInChildren<Renderer>()) if (r.enabled) { r.enabled = false; parts.Add(r); } var lamps = new List<Light>(); foreach (var l in car.GetComponentsInChildren<Light>()) if (l.enabled) { l.enabled = false; lamps.Add(l); }
            yield return Two("no_car"); foreach (var r in parts) if (r != null) r.enabled = true; foreach (var l in lamps) if (l != null) l.enabled = true;
            if (slab != null && slab.HasProperty("_HDNormal")) { var n = slab.GetTexture("_HDNormal"); slab.SetTexture("_HDNormal", Texture2D.normalTexture); yield return Two("flat_normal"); slab.SetTexture("_HDNormal", n); }
            if (slab != null && slab.IsKeywordEnabled("PSX_HD")) { slab.DisableKeyword("PSX_HD"); yield return Two("no_hd"); slab.EnableKeyword("PSX_HD"); }
            UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering -= hook; if (run != null) run.Tool = null; Destroy(keeper.gameObject);
        }
        IEnumerator DragStill(CityWorld world, OffscreenView off)
        {
            var run = DragRun.Active; var watch = car.GetComponent<StuckRecovery>(); if (run == null || watch == null) { DragSay("STILL no tree or no watch on the car"); yield break; }
            bool rev = car.allowReverse; float gas = 0f, brk = 0f; bool lever = false; int right = 0, wrong = 0; void Foot() { car.throttleInput = gas; car.brakeInput = brk; car.steerInput = 0f; car.handbrakeInput = lever; } void Feet() { if (run.Tool == null) Foot(); }   // (on the track the run asks for his foot itself, ahead of the staging aid)
            // (ten seconds each: the watch speaks after four. The brake does not turn into reverse here, so he really stands on it)
            IEnumerator Hold(string name, float g, float b, bool l, bool called, float secs = 10f, string shot = null)
            {
                gas = g; brk = b; lever = l; car.allowReverse = false; string seen = null; float w0 = Time.time; var hands = car.GetComponent<PlayerCarInput>(); while (!Awake() && Time.time - w0 < 5f) { Feet(); yield return null; }
                var from = car.Body.position; float t0 = Time.time, far = 0f, top = 0f; int frames = 0, awake = 0; bool Awake() => DriveSession.Live && (hands == null || hands.inputEnabled) && !PauseMenu.IsOpen;   // (the watch's own condition: while it sleeps its silence proves nothing)
                while (Time.time - t0 < secs) { Feet(); yield return null; frames++; if (Awake()) awake++; far = Mathf.Max(far, (car.Body.position - from).magnitude); top = Mathf.Max(top, Mathf.Abs(car.speedKmh)); if (seen == null && watch.Prompt != null) seen = watch.Prompt.Replace("\n", " / ") + " after " + DN(Time.time - t0) + " s"; }
                if (shot != null && off != null) DragShot(off, shot);
                bool ok = seen != null == called && awake == frames && frames > 0; if (ok) right++; else wrong++;
                DragSay($"STILL {(ok ? "ok   " : "FAULT")} {name}, {DN(secs, "0")} s: {(seen ?? "nothing said")}; the watch awake in {awake} of {frames} frames; moved {DN(far, "0.00")} m, {DN(top)} km/h at most, line {DragLine.InLine}, phase {run.phase}, on the mark {car.OnMark}, the strip says \"{(DragRun.Prompt ?? "").Replace("\n", " / ")}\"");
                gas = 0f; brk = 1f; lever = false; for (t0 = Time.time; Time.time - t0 < 0.5f;) { Feet(); yield return null; }
            }
            { var h = car.GetComponent<PlayerCarInput>(); if (h != null) { h.enabled = false; h.inputEnabled = true; } }   // (the tour takes the wheel from him at the start, and the watch sleeps while he has none)
            ChaseCamera.PreviewView(ChaseCamera.View.Chase);
            yield return DragStand(world, -586.5f, -84f, -84f, 2f); yield return Hold("the boulevard, brake and gas (here it must speak)", 0.6f, 1f, false, true);
            yield return DragStand(world, -53.25f, -97f, 90f, 2f); yield return Hold("in the line, brake", 0f, 1f, false, false); yield return Hold("in the line, no pedal", 0f, 0f, false, false); yield return Hold("in the line, brake and gas", 0.6f, 1f, false, false);
            yield return DragStand(world, 150f, -158f, 150f, 2f); yield return Hold("the pits, no pedal", 0f, 0f, false, false); yield return Hold("the pits, brake", 0f, 1f, false, false); yield return Hold("the pits, brake and gas", 0.6f, 1f, false, false); yield return Hold("the pits, parking brake", 0f, 0f, true, false);
            run.Tool = Foot; gas = 0f; brk = 1f; run.ToolRun(1); yield return null; while (run.Cutting) yield return null; yield return Hold("the water box, brake and gas", 1f, 1f, false, false);
            brk = 0f; for (float t0 = Time.time; Time.time - t0 < 40f && !(car.OnMark && car.GridNoBurn);) { gas = car.forwardSpeed < 4f ? 0.5f : 0f; yield return null; }
            { var l = run.clock.lane[run.lane & 1]; bool on = run.lane >= 0 && car.OnMark && l.Staged; if (on) right++; else wrong++; DragSay($"STILL {(on ? "ok   " : "FAULT")} he stands in the beams: lane {run.lane}, phase {run.phase}, on the mark {car.OnMark}, staged {l.Staged}, front axle {DN((float)DragRival.FrontAxle(dragSite, car), "0.00")} m"); }
            yield return Hold("the line, brake and gas, the tree comes and he stays", 0.7f, 1f, false, false, 60f, "line_60s"); yield return Hold("the line, brake only, after the green", 0f, 1f, false, false);
            run.Tool = null; yield return DragStand(world, -586.5f, -84f, -84f, 2f); yield return Hold("the boulevard again (it must speak)", 0.6f, 1f, false, true);
            car.allowReverse = rev; yield return DragStand(world, 150f, -158f, 150f, 0.5f); DragSay($"STILL {(wrong == 0 ? "PASS" : "FAIL")}, {right} right, {wrong} wrong");
        }

        IEnumerator DragPlate(CityWorld world, OffscreenView off)
        {
            var pull = typeof(PerfTour).Assembly.GetType("PSXRacing.PlateLamps")?.GetMethod("SetPull", BindingFlags.Public | BindingFlags.Static); if (pull == null) { DragSay("PLATE this code has no such switch"); yield break; }
            var was = ChaseCamera.Current; ChaseCamera.PreviewView(ChaseCamera.View.Chase); int n = 0;
            foreach (var (name, s, t, yaw, night) in new[] { ("pits", 150f, -158f, 150f, false), ("aisle", 96f, -147f, 0f, false), ("drive", -500f, DragStrip.DriveMid(-500f) + 1.8f, 3.8f, false), ("boulevard", -586.5f, -84f, -84f, false), ("line", -53.25f, -97f, 90f, false),
                ("box", -28f, -4.68f, 0f, false), ("track", 60f, -4.68f, 0f, false), ("half", 200f, -4.68f, 0f, false), ("finish", 385f, -4.68f, 0f, false), ("night_line", -53.25f, -97f, 90f, true), ("night_track", 60f, -4.68f, 0f, true) })
            {
                DebugWorldOps.SetHour(night ? 6 : 2); yield return DragStand(world, s, t, yaw, 2f); yield return DragCalm(1f);
                for (int v = 0; v < 4; v++) { pull.Invoke(null, new object[] { v }); yield return DragCalm(2.4f); DragShot(off, "plate_" + name + "_" + v); n++; }
                DragSay("PLATE " + name + " taken at " + System.DateTime.Now.ToString("HH:mm:ss")); pull.Invoke(null, new object[] { 0 });
            }
            ChaseCamera.PreviewView(was); DebugWorldOps.SetHour(2); DragSay("PLATE " + n + " pictures");
        }

        /// <summary>One parked car close by, with the wheels as they were (their clear coat mirrors the ground) and as they are.</summary>
        IEnumerator DragRubber(CityWorld world, OffscreenView off, PopRig rig)
        {
            var def = CarModelLibrary.Load("jdm_pickup"); if (def == null) { DragSay("SET rubber: no such car"); yield break; }
            yield return DragStand(world, 60f, -147f, 0f, 1f); var root = new GameObject("DragRubber"); root.transform.SetPositionAndRotation(DragAt(40f, -147f, 0f), Quaternion.LookRotation(dragSite.Down));
            if (Physics.Raycast(root.transform.position + Vector3.up * 3f, Vector3.down, out var hit, 8f, 1 << CityWorld.RoadLayer)) root.transform.position = hit.point;
            var shell = OnFoot.CarShell.Spawn(root.transform, def, 0, out _, solid: false); yield return null;
            var from = root.transform.position + root.transform.right * 3.6f + root.transform.forward * 2.2f + Vector3.up * 1.1f; var to = root.transform.position + root.transform.forward * 0.5f + Vector3.up * 0.55f;
            yield return DragCalm(2f); yield return DragEye(rig, off, "set_rubber_after", from, to, 48f);   // (its shadow comes a second or two after the car)
            var blocks = new List<(MeshRenderer r, MaterialPropertyBlock b)>(); if (shell != null) foreach (var r in shell.GetComponentsInChildren<MeshRenderer>(true)) if (r.name.StartsWith("Wheel")) { var b = new MaterialPropertyBlock(); r.GetPropertyBlock(b); blocks.Add((r, b)); r.SetPropertyBlock(null); }
            yield return DragEye(rig, off, "set_rubber_before", from, to, 48f); DragSay($"SET rubber: {blocks.Count} wheels, before and after"); Destroy(root);
        }

        // ---- what comes in late ----------------------------------------------------------------------------------------------------------
        sealed class DragSeen { public Vector3 eye, at; public Quaternion look, turn; public Color32[] px; public float mph; public Vector2 st; public string way; }
        const int PopW = 384, PopH = 216, PopB = 8;
        RenderTexture popSmall; Texture2D popTex;
        Color32[] PopGrab(OffscreenView off)
        {
            if (popSmall == null) { popSmall = new RenderTexture(PopW, PopH, 0, RenderTextureFormat.Default); popTex = new Texture2D(PopW, PopH, TextureFormat.RGB24, false); }
            var half = RenderTexture.GetTemporary(PopW * 2, PopH * 2, 0, off.rt.format); Graphics.Blit(off.rt, half); Graphics.Blit(half, popSmall); RenderTexture.ReleaseTemporary(half);
            var was = RenderTexture.active; RenderTexture.active = popSmall; popTex.ReadPixels(new Rect(0, 0, PopW, PopH), 0, 0); popTex.Apply(false); RenderTexture.active = was; return popTex.GetPixels32();
        }
        IEnumerator DragPop(CityWorld world, OffscreenView off, PopRig rig)
        {
            DebugWorldOps.SetHour(2); var line = DragLine.Active; if (line != null) line.gameObject.SetActive(false);   // (its cars move: they would all be differences)
            var run = DragRun.Active; if (run != null && run.rival != null) run.rival.gameObject.SetActive(false);
            var chase = rig.cam.GetComponent<ChaseCamera>() ?? FindAnyObjectByType<ChaseCamera>(); bool on = chase != null && chase.enabled; if (on) chase.enabled = false; float fov = rig.cam.fieldOfView; rig.cam.fieldOfView = 60f;
            var seen = new List<DragSeen>(); string now = ""; bool go = true; float every = 45f;
            IEnumerator Watch()
            {
                Vector3 last = Vector3.one * 1e9f; int still = 0;
                while (go)
                {
                    // (the picture is the last frame's, and so is the eye: kept before it moves on)
                    still = (car.transform.position - last).sqrMagnitude > 1e6f ? 0 : still + 1;
                    if (now != "" && still > 5 && car.forwardSpeed > 3f && (car.transform.position - last).sqrMagnitude > every * every) { last = car.transform.position; seen.Add(new DragSeen { eye = rig.pos, look = rig.rot, at = car.transform.position, turn = car.transform.rotation, px = PopGrab(off), mph = car.forwardSpeed * 2.23694f, st = dragSite.Strip(last.x, last.z), way = now }); }
                    else if (still == 0) last = car.transform.position;
                    var f = car.transform.forward; rig.pos = car.transform.position + f * 2.6f + Vector3.up * 1.5f; rig.rot = Quaternion.LookRotation(f, Vector3.up); yield return null;
                }
            }
            rig.on = true; StartCoroutine(Watch());
            var service = DragWay(-586.5f, 40f, -586.5f, -90f, -586.5f, -128f, -584f, -140f, -577f, -147f, -560f, -148.5f); foreach (var q in DragPath("enter")) if (q.x > -500f) service.Add(q + new Vector2(0f, 3f));
            foreach (var (name, way, top, race) in new[] { ("boulevard and way in", service, 15f, false), ("the run", DragPath("run"), 0f, true), ("return road", DragPath("back"), 15f, false) }) { now = name; yield return DragDrive(world, "for late things: " + name, way, top, race); now = ""; }
            go = false; yield return null; yield return null;
            // the same places again, standing, with everything there
            var found = new List<(float worst, int blocks, DragSeen s, Color32[] px, int bx, int by)>(); int many = 0;
            foreach (var s in seen)
            {
                car.TeleportTo(s.at, s.turn); world.EnsureRing(s.at, 1); rig.pos = s.eye; rig.rot = s.look;
                for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < 2.2f;) { car.throttleInput = 0f; car.brakeInput = 1f; car.handbrakeInput = true; yield return null; }
                var px = PopGrab(off); float worst = 0f; int n = 0, wx = 0, wy = 0;
                for (int by = 0; by < PopH / PopB; by++)
                    for (int bx = 0; bx < PopW / PopB; bx++)
                    {
                        float a = 0f, b = 0f; for (int y = 0; y < PopB; y++) for (int x = 0; x < PopB; x++) { int i = (by * PopB + y) * PopW + bx * PopB + x; a += s.px[i].r + s.px[i].g + s.px[i].b; b += px[i].r + px[i].g + px[i].b; }
                        float d = Mathf.Abs(a - b) / (3f * PopB * PopB); if (d > 14f) n++; if (d > worst) { worst = d; wx = bx; wy = by; }
                    }
                if (n > 6) many++; found.Add((worst, n, s, px, wx, wy));
            }
            found.Sort((x, y) => y.blocks.CompareTo(x.blocks)); int all = (PopW / PopB) * (PopH / PopB);
            DragSay($"POP {seen.Count} places compared, moving and then standing 2.2 s: {many} differ in more than 6 of {all} blocks");
            for (int i = 0; i < found.Count && i < 10; i++)
            {
                var f = found[i]; DragSay($"POP {i + 1}: {f.s.way}, s {DN(f.s.st.x, "0")} t {DN(f.s.st.y, "0")} at {DN(f.s.mph, "0")} mph: {f.blocks} blocks, the strongest {DN(f.worst, "0")} of 255 at column {f.bx * PopB} row {PopH - f.by * PopB}");
                var two = new Texture2D(PopW * 2 + 4, PopH, TextureFormat.RGB24, false); two.SetPixels32(0, 0, PopW, PopH, f.s.px); two.SetPixels32(PopW + 4, 0, PopW, PopH, f.px); two.Apply(); var png = two.EncodeToPNG(); Destroy(two); PSXPerfTour_Post(tag + "_pop_" + (i + 1).ToString("00") + ".png", png, png.Length);
            }
            rig.on = false; rig.cam.fieldOfView = fov; if (on) chase.enabled = true; if (line != null) line.gameObject.SetActive(true); if (run != null && run.rival != null) run.rival.gameObject.SetActive(true);
        }

        // ---- four wheels each -----------------------------------------------------------------------------------------------------------------
        IEnumerator DragWheels()
        {
            var F = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public; var model = typeof(CityPropKit).GetMethod("ParkedModel", F); var keys = CityPropKit.ParkedNow; int bad = 0, looked = 0; string said = "";
            for (int c = 0; model != null && c < keys.Length; c++)
                for (int p = 0; p < 4; p++)
                {
                    if (!(model.Invoke(null, new object[] { c, p }) is IEnumerable parts)) { bad++; said += $"\n      {keys[c]} paint {p}: no model"; continue; }
                    int wheels = 0; float low = 1e9f, high = -1e9f; bool far = false;
                    foreach (var part in parts)
                    {
                        var T = part.GetType(); if ((bool)T.GetField("far").GetValue(part)) { far = true; continue; } if (!(bool)T.GetField("wheel").GetValue(part)) continue;
                        var mesh = (Mesh)T.GetField("mesh").GetValue(part); var m = (Matrix4x4)T.GetField("m").GetValue(part); wheels++; var b = mesh.bounds; float y = 1e9f;
                        for (int k = 0; k < 8; k++) y = Mathf.Min(y, m.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, new Vector3((k & 1) * 2 - 1, (k >> 1 & 1) * 2 - 1, (k >> 2 & 1) * 2 - 1))).y); low = Mathf.Min(low, y); high = Mathf.Max(high, y);
                    }
                    looked++; if (wheels != 4 || low < -0.05f || high > 0.05f) { bad++; said += $"\n      {keys[c]} paint {p}: {wheels} wheels, lowest points {DN(low, "0.000")} to {DN(high, "0.000")} m{(far ? ", has a far level" : "")}"; }
                }
            DragSay($"WHEELS parked: {looked} cars looked at, {bad} not right{said}"); bad = looked = 0; said = ""; var line = DragLine.Active;
            if (line != null)
                foreach (var d in line.Cars) foreach (var c in d.car)
                {
                    if (c == null) continue; int n = 0; float low = 1e9f, high = -1e9f; looked++;
                    foreach (var r in c.go.GetComponentsInChildren<MeshRenderer>(true)) if (r.name.StartsWith("Wheel") && r.transform.parent != null && !r.transform.parent.name.StartsWith("Wheel")) { n++; var b = r.localBounds; float y = r.transform.TransformPoint(b.center).y - Mathf.Max(b.extents.y, b.extents.z) * r.transform.lossyScale.y - c.go.transform.position.y; low = Mathf.Min(low, y); high = Mathf.Max(high, y); }
                    if (n != 4 || low < -0.06f || high > 0.06f) { bad++; said += $"\n      {c.spec.id}: {n} wheels, lowest points {DN(low, "0.000")} to {DN(high, "0.000")} m"; }
                }
            DragSay($"WHEELS line: {looked} cars looked at, {bad} not right{said}"); yield return null;
        }
    }
}
