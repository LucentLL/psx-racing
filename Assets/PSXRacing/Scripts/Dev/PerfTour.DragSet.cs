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
    ///   set     the owner's pictures by day and night: the sign from the boulevard, the way in, the lanes, the pits, then four runs; and one parked car
    ///           with and without the dull rubber
    ///   pop     drives down the way in, the track and the return road, keeps what the driver's eye saw, stands at the same places again and compares:
    ///           whatever is only there the second time came in late
    ///   plate   the back of his car at eleven places, once for every way of keeping the license plate off its panel (PlateLamps.SetPull, where
    ///           the code under test has it: PSX_PLATE_TELL=1 writes how far off it is)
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

        IEnumerator DragSet(CityWorld world, OffscreenView off, PopRig rig)
        {
            if (GetComponent<DragShadowKeeper>() == null) gameObject.AddComponent<DragShadowKeeper>();
            var was = ChaseCamera.Current; var line = DragLine.Active; var stalls = DragStrip.PitStalls(dragSite);
            foreach (var (hn, hi) in new[] { ("noon", 2), ("night", 6) })
            {
                DebugWorldOps.SetHour(hi); for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < 4f;) yield return null;
                foreach (var (name, s, t, yaw, seat) in new[] { ("1_sign", -586.5f, -84f, -84f, true), ("2_turn_in", -586.5f, -124f, -90f, false), ("3_drive_in", -500f, DragStrip.DriveMid(-500f) + 1.8f, 3.8f, false), ("4_lanes", -53.25f, -97f, 90f, true), ("8_pits", 150f, -158f, 150f, true), ("8_pits_aisle", 96f, -147f, 0f, false) })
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
                if (hn == "noon") yield return DragRubber(world, off, rig);
            }
            DragSay("SET pit places dressed: " + DragStrip.PitPlaces + " of " + stalls.Count);
            for (int k = 1; k <= 4; k++) yield return DragRace(world, off, true, true, k, rig);
            ChaseCamera.PreviewView(was); DebugWorldOps.SetHour(2);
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
            yield return DragEye(rig, off, "set_rubber_after", from, to, 48f);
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
