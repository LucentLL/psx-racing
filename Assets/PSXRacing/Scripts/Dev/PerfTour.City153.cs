using System.Collections;
using System.Globalization;
using System.Text;
using UnityEngine;
using PSXRacing.City;
using PSXRacing.LifeSim;

namespace PSXRacing
{
    /// <summary>
    /// &amp;city153=1 (or a list: night,sixth,deck,day): PC153's one test drive in Charlotte (the owner's yes of 2026-12-31), in one run: by night among
    /// lamps and other cars' headlights, West 6th Street's shut deck entrance, the university's open deck in and out, day traffic. The spots are LIGHT's
    /// (pc153\light\CHARLOTTE_SPOTS.txt). Pictures come out of a texture; a line every 5 s says where he is and the longest frame since.
    /// </summary>
    public partial class PerfTour
    {
        float c153Worst, c153Said; int c153Over50, c153Frames;

        void City153Beat(string where)
        {
            float ms = Time.unscaledDeltaTime * 1000f; c153Frames++; if (ms > c153Worst) c153Worst = ms; if (ms > 50f) c153Over50++;
            if (Time.realtimeSinceStartup - c153Said < 5f) return;
            var p = car.transform.position; var ci = CultureInfo.InvariantCulture;
            Say("C153 " + where + " at " + p.x.ToString("0.0", ci) + " " + p.y.ToString("0.0", ci) + " " + p.z.ToString("0.0", ci) + ", " + (car.forwardSpeed * 2.23694f).ToString("0", ci) + " mph, " + (c153Frames / Mathf.Max(0.1f, Time.realtimeSinceStartup - c153Said)).ToString("0", ci)
                + " fps, longest " + c153Worst.ToString("0", ci) + " ms, over 50 ms " + c153Over50 + ", heap " + (System.GC.GetTotalMemory(false) / 1048576L) + " MB");
            c153Said = Time.realtimeSinceStartup; c153Worst = 0f; c153Over50 = 0; c153Frames = 0;
        }

        IEnumerator City153Hold(string where, float secs)
        {
            for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < secs;) { car.throttleInput = 0f; car.brakeInput = 1f; car.steerInput = 0f; City153Beat(where); yield return null; }
        }

        /// <summary>Along the road he stands on, with the traffic: the race AI at the wheel, never faster than cap. A picture every so many metres.</summary>
        IEnumerator City153Roll(CityWorld world, OffscreenView off, string name, Vector2 at, float yaw, float metres, float cap, float every)
        {
            var map = world.Map; var face = new Vector2(Mathf.Sin(yaw * Mathf.Deg2Rad), Mathf.Cos(yaw * Mathf.Deg2Rad));
            string road = map.NearestRoadPoint(at, 40f, true, out int ei, out _, out _) ? map.edges[ei].name : null;
            var route = FollowRoad(map, "c153_" + name, at - face * 20f, at + face * 2000f, string.IsNullOrEmpty(road) ? "*" : road, metres + 400f);
            if (route == null) { Say("C153 " + name + ": FAIL no road here"); yield break; }
            var pgo = new GameObject("C153Path"); var path = pgo.AddComponent<TrackPath>(); CityMode.BuildPath(map, route, path);
            if (path.Count < 12) { Say("C153 " + name + ": FAIL the way is too short (" + road + ")"); Destroy(pgo); yield break; }
            int i0 = 2; float best = float.MaxValue; for (int i = 2; i < path.Count - 8; i++) { var q = path.GetPoint(i); float d = (new Vector2(q.x, q.z) - at).sqrMagnitude; if (d < best) { best = d; i0 = i; } }
            var pos = path.GetPoint(i0) + Vector3.up * 0.45f; var rot = Quaternion.LookRotation(Flat(path.GetTangent(i0)), Vector3.up); world.EnsureRing(pos, 1);
            for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < 60f;)
            {
                car.ResetTo(pos, rot, seated: true); City153Beat(name + " loads"); yield return null; if (CityUp(world, pos) && Time.realtimeSinceStartup - t0 > 4f) break;
            }
            yield return City153Hold(name + " stands", 4f); DragShot(off, name + "_start"); yield return null;
            foreach (var col in car.GetComponentsInChildren<Collider>(true)) if (col.gameObject.layer != 2) Physics.IgnoreLayerCollision(col.gameObject.layer, 2, true);   // (as every city tour: a wreck would end the drive)
            car.brakeInput = 0f; car.handbrakeInput = false; var ai = car.gameObject.AddComponent<AIDriver>(); ai.path = path; ai.skill = 0.9f; ai.speedCapMps = cap; ai.ReseedPath();
            float went = 0f, still = 0f, next = every; int shot = 0; var was = car.transform.position;
            for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < 150f && went < metres && still < 25f;)
            {
                yield return null; City153Beat(name); var p = car.transform.position; went += Vector3.Distance(p, was); was = p; still = Mathf.Abs(car.forwardSpeed) < 0.5f ? still + Time.unscaledDeltaTime : 0f;
                if (went >= next) { DragShot(off, name + "_" + (++shot).ToString("00")); next += every; }
            }
            Destroy(ai); Say("C153 " + name + ": " + went.ToString("0", CultureInfo.InvariantCulture) + " m of " + metres.ToString("0", CultureInfo.InvariantCulture) + " along " + road + (still >= 25f ? ", STOOD STILL 25 s" : ""));
            yield return City153Hold(name + " stopped", 9f); DragShot(off, name + "_stopped"); yield return null; Destroy(pgo);
        }

        IEnumerator City153(CityMode mode, string what)
        {
            car = mode.player; var world = mode.world; var cam = Camera.main; dragLog = new StringBuilder(); c153Said = Time.realtimeSinceStartup;
            var input = car.GetComponent<PlayerCarInput>(); if (input != null) { input.inputEnabled = false; input.enabled = false; }
            var old = car.GetComponent<AIDriver>(); if (old != null) Destroy(old); car.allowReverse = false; yield return null;
            if (cam == null) { Say("C153 FAIL no camera"); yield break; }
            int w = 2572, h = 1447; var wh = (offscreenArg ?? "").ToLowerInvariant().Split('x'); if (wh.Length == 2 && int.TryParse(wh[0], out int ow) && int.TryParse(wh[1], out int oh) && ow >= 16 && oh >= 16) { w = ow; h = oh; }
            var rt = new RenderTexture(w, h, 32, RenderTextureFormat.Default) { antiAliasing = 1, name = "PerfTourC153" }; rt.Create();
            var holder = new GameObject("PerfTourC153"); holder.SetActive(false); var off = holder.AddComponent<OffscreenView>(); off.cam = cam; off.rt = rt; off.mirrors = true; var rig = holder.AddComponent<PopRig>(); rig.cam = cam; rig.on = false; holder.SetActive(true);
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = 60; bool Part(string p) => what == "1" || System.Array.IndexOf(what.Split(','), p) >= 0;
            var fuel = car.GetComponent<FuelTank>(); if (fuel != null) fuel.percent = 100f; DebugWorldOps.SetWeather((int)Weather.Clear); var ci = CultureInfo.InvariantCulture;

            if (Part("night"))
            {
                DebugWorldOps.SetHour(TimeOfDay.Night); ChaseCamera.PreviewView(ChaseCamera.View.Chase); yield return City153Hold("night falls", 4f);
                yield return City153Roll(world, off, "night", new Vector2(-2234.0f, 5052.9f), 320f, 300f, 13f, 60f);
                // what stands behind him now: seen from in front of his own car, looking back
                var f = car.transform.forward; var eye = car.transform.position + f * 7f + Vector3.up * 1.7f - car.transform.right * 2.2f; var chase = cam.GetComponent<ChaseCamera>() ?? FindAnyObjectByType<ChaseCamera>(); if (chase != null) chase.enabled = false;
                rig.pos = eye; rig.rot = Quaternion.LookRotation(car.transform.position + Vector3.up * 0.6f - eye); rig.on = true; yield return City153Hold("night, looking back", 1.5f); DragShot(off, "night_back"); rig.on = false; if (chase != null) chase.enabled = true; yield return null;
                ChaseCamera.PreviewView(ChaseCamera.View.Cockpit); yield return City153Hold("night, seat", 3f); DragShot(off, "night_seat"); ChaseCamera.PreviewView(ChaseCamera.View.Chase);
            }
            if (Part("sixth"))
            {
                DebugWorldOps.SetHour(TimeOfDay.Sunset); var at = new Vector2(-2234.0f, 5052.9f); var face = new Vector2(Mathf.Sin(50f * Mathf.Deg2Rad), Mathf.Cos(50f * Mathf.Deg2Rad));
                ChaseCamera.PreviewView(ChaseCamera.View.Hood); yield return DeckStand(world, at, face, 1.5f); yield return City153Hold("6th Street", 4f); DragShot(off, "sixth_hood"); ChaseCamera.PreviewView(ChaseCamera.View.Chase); yield return City153Hold("6th Street", 3f); DragShot(off, "sixth_chase");
                // slowly against the shutter: it has to hold him
                var from = car.transform.position; car.handbrakeInput = false; float stood = 0f, most = 0f;
                for (float t0 = Time.time; Time.time - t0 < 14f && stood < 2f;) { car.brakeInput = 0f; car.steerInput = 0f; car.throttleInput = car.forwardSpeed < 3f ? 0.35f : 0f; City153Beat("against the shutter"); yield return null; most = Mathf.Max(most, Vector3.Distance(from, car.transform.position)); stood = Time.time - t0 > 3f && Mathf.Abs(car.forwardSpeed) < 0.3f ? stood + Time.deltaTime : 0f; }
                Say("C153 sixth: rolled " + most.ToString("0.0", ci) + " m, the entrance is 11 m ahead: " + (stood >= 2f && most < 13f ? "OK, the shutter holds him" : "LOOK, he was not stopped there")); yield return City153Hold("at the shutter", 2f); DragShot(off, "sixth_held");
            }
            if (Part("deck"))
            {
                // the university's six levels from where the race "6 LEVELS, UNIVERSITY" stands its field (CityMode.SetupDeckRun): first the front place and the last one, a start of 12 m each, then the whole lap, up and out again
                DebugWorldOps.SetHour(TimeOfDay.Noon); ChaseCamera.PreviewView(ChaseCamera.View.Chase); var pgo = new GameObject("C153Deck"); var path = pgo.AddComponent<TrackPath>();
                if (!DeckRun.BuildPath(world.Map, DeckRun.Find(1053094969u), path, out int line, DeckRun.Full)) Say("C153 deck: FAIL the deck is not drivable in this build");
                else
                {
                    for (int place = 3; place >= 0; place -= 3)
                    {
                        string nm = "deck_place" + (place + 1); float idx = Mathf.Clamp(line - (9f + place * 6.5f) / path.spacing, 0f, path.Count - 1.001f); int i0 = Mathf.FloorToInt(idx);
                        var pos = Vector3.Lerp(path.GetPoint(i0), path.GetPoint(i0 + 1), idx - i0) + Vector3.up * 0.35f; var rot = Quaternion.LookRotation(Flat(path.GetTangent(i0)), Vector3.up); world.EnsureRing(pos, 1);
                        for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < 60f;) { car.ResetTo(pos, rot, seated: true); City153Beat(nm + " loads"); yield return null; if (CityUp(world, pos) && Time.realtimeSinceStartup - t0 > 4f) break; }
                        car.TeleportTo(pos, rot); yield return City153Hold(nm + " stands", 3f); int g = 0; for (int i = 0; i < 4; i++) if (car.wheelContacts[i].grounded) g++;
                        float sank = pos.y - 0.35f - car.transform.position.y; DragShot(off, nm); yield return null; var from = car.transform.position; float went = 0f; car.handbrakeInput = false;
                        for (float t0 = Time.time; Time.time - t0 < 10f && went < 12f;) { car.brakeInput = 0f; car.steerInput = 0f; car.throttleInput = car.forwardSpeed < 5f ? 0.5f : 0f; City153Beat(nm); yield return null; went = Vector3.Distance(from, car.transform.position); }
                        Say("C153 " + nm + ": at " + from.x.ToString("0.0", ci) + " " + from.y.ToString("0.00", ci) + " " + from.z.ToString("0.0", ci) + ", the way at " + (pos.y - 0.35f).ToString("0.00", ci) + ", " + g + " wheels down, drove " + went.ToString("0.0", ci) + " of 12 m"
                            + (went < 12f || Mathf.Abs(sank) > 1f ? ": LOOK, he does not get away from the start" : ": OK")); if (went < 12f) { DragShot(off, nm + "_stuck"); yield return null; }
                    }
                    car.brakeInput = 0f; var ai = car.gameObject.AddComponent<AIDriver>(); ai.path = path; ai.skill = 0.9f; ai.speedCapMps = 8f; ai.ReseedPath(); float way = 0f, still = 0f, next = 100f, air = 0f, top = car.transform.position.y, y0 = top, want = path.spacing * (path.Count - line) - 110f; int k = 0; var was = car.transform.position;
                    for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < 300f && way < want && still < 15f;)
                    {
                        yield return null; City153Beat("deck lap"); var q = car.transform.position; way += Vector3.Distance(q, was); was = q; top = Mathf.Max(top, q.y); int g = 0; for (int i = 0; i < 4; i++) if (car.wheelContacts[i].grounded) g++; if (g < 2) air += Time.deltaTime;
                        still = Mathf.Abs(car.forwardSpeed) < 0.5f ? still + Time.unscaledDeltaTime : 0f; if (way >= next) { DragShot(off, "deck_lap_" + (++k).ToString("00")); next += 200f; }
                    }
                    Destroy(ai); DragShot(off, "deck_lap_end"); Say("C153 deck lap: " + way.ToString("0", ci) + " of " + want.ToString("0", ci) + " m, up " + (top - y0).ToString("0.0", ci) + " m and back to " + (car.transform.position.y - y0).ToString("0.0", ci) + " m, in the air " + air.ToString("0.0", ci) + " s" + (way < want ? ": LOOK, something stopped him" : ": OK")); yield return City153Hold("deck", 1.5f);
                }
                Destroy(pgo);
            }
            if (Part("day"))
            {
                DebugWorldOps.SetHour(TimeOfDay.Noon); ChaseCamera.PreviewView(ChaseCamera.View.Chase); yield return City153Roll(world, off, "day", new Vector2(-2234.0f, 5052.9f), 320f, 400f, 15f, 80f);
            }
            holder.SetActive(false); Destroy(holder); Say("C153 END");
        }
    }
}
