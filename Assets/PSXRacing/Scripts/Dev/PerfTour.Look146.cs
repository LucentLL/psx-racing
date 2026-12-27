using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using PSXRacing.LifeSim;

namespace PSXRacing
{
    /// <summary>
    /// WHAT PC146 IS LOOKED AT WITH, in the finished game (REVIEW 12-26). Test words only; the game itself calls none of it.
    ///
    /// home=dyno          the dyno from the call to the printout, with the tour's car (PSX_TOUR_CAR): folder, call, rollers, the operator's pull, paid, the sheet
    /// home=garage&amp;yaws=150,210[&amp;paint=A41107]   the car's page turned to these angles, the car painted in a mixed colour before
    /// PSX_TOUR_SAVE=file his save read from a COPY into the tour's own scratch career (PerfTour.cs, TourSave); PSX_TOUR_SHOW=car id: this car is the one he drives there
    /// still= behind:MPH:KG  the car stands, a loose block of a car's size runs into its tail
    /// still= curb:MPH:DEG:CM  a stone edge of CM across the way at DEG (0 = square on)
    ///           both say how high the car came off the ground
    /// stage=...&amp;trafcount=60  every so many seconds of the race: traffic cars within 900 m, with the player and against him
    /// </summary>
    public partial class PerfTour
    {
        // ---------------- turned, and painted ----------------
        void LookPaint()
        {
            string hex = ShotLink.Query(Request() ?? "", "paint");
            if (string.IsNullOrEmpty(hex) || S.ActiveCar == null || !PaintMix.TryParse("#" + hex, out int skin)) return;
            Say("PAINT " + S.ActiveCar.displayName + ": " + S.ActiveCar.paintSkin + " to " + PaintMix.SaveName(skin));
            S.ActiveCar.paintSkin = PaintMix.SaveName(skin);
        }

        IEnumerator LookYaws(string id, CarViewer v)
        {
            foreach (var a in (ShotLink.Query(Request() ?? "", "yaws") ?? "").Split(','))
            {
                if (!float.TryParse(a, System.Globalization.NumberStyles.Float, SCI, out float want)) continue;
                for (int i = 0; i < 6 && Mathf.Abs(Mathf.DeltaAngle(v.Yaw, want)) > 0.5f; i++) { v.TurnBy(Mathf.DeltaAngle(v.Yaw, want)); yield return null; yield return null; }
                for (int i = 0; i < 30; i++) yield return null;
                yield return new WaitForEndOfFrame();
                var rt = v.Studio && v.StudioTexture != null ? v.StudioTexture : v.Picture;
                StillPng(id + "_yaw" + a, StillRead(rt), rt.width, rt.height, false);
                Say("HOME " + id + " turned to " + v.Yaw.ToString("0", SCI) + " (asked " + a + ")");
            }
        }

        // ---------------- hit from behind, and a curb ----------------
        /// <summary>The car's middle over the ground under it, for a while; the most of it, in feet more than it stood at.</summary>
        IEnumerator LookHigh(float seconds, Action<float, float, float> told)
        {
            float rest = LookOver(), high = 0f, slow = 0f, tilt = 0f; var step = new WaitForFixedUpdate();
            for (float t0 = Time.time; Time.time - t0 < seconds;)
            {
                yield return step;
                high = Mathf.Max(high, LookOver() - rest); tilt = Mathf.Max(tilt, Vector3.Angle(car.transform.up, Vector3.up)); slow = car.GetComponent<Rigidbody>().linearVelocity.magnitude;
            }
            told(high * 3.281f, tilt, slow / 0.44704f);
        }
        static float LookGround(Vector3 at) => Physics.Raycast(at + Vector3.up, Vector3.down, out var under, 12f, ~((1 << 2) | (1 << 10)), QueryTriggerInteraction.Ignore) ? under.point.y : at.y;
        float LookOver() => Physics.Raycast(car.transform.position + Vector3.up, Vector3.down, out var under, 90f, ~((1 << 2) | (1 << 9) | (1 << 10)), QueryTriggerInteraction.Ignore) ? car.transform.position.y - under.point.y : 0f;

        IEnumerator StillBehind(float mph, float kg)
        {
            var ai = car.GetComponent<AIDriver>(); if (ai != null) Destroy(ai);
            if (!wallHome) { wallHome = true; wallAt = car.transform.position; wallTurn = car.transform.rotation; }
            if (wallBlock != null) Destroy(wallBlock);
            var ahead = wallTurn * Vector3.forward; ahead.y = 0f; ahead.Normalize(); Vector3 stand = wallAt + ahead * 16f;   // (at home the garage is right behind him: out on the drive first)
            if (Physics.Raycast(stand + Vector3.up * 3f, Vector3.down, out var floor, 12f, ~((1 << 2) | (1 << 10)), QueryTriggerInteraction.Ignore)) stand.y = floor.point.y + wallAt.y - LookGround(wallAt);
            car.TeleportTo(stand + Vector3.up * 0.05f, wallTurn);
            for (float t0 = Time.time; Time.time - t0 < 1.5f;) { car.throttleInput = 0f; car.brakeInput = 1f; car.steerInput = 0f; yield return null; }
            var f = car.transform.forward; f.y = 0f; f.Normalize();
            Vector3 at = car.transform.position - f * 12f;
            if (Physics.Raycast(at + Vector3.up * 3f, Vector3.down, out var hit, 12f, ~((1 << 2) | (1 << 10)), QueryTriggerInteraction.Ignore)) at = hit.point;
            wallBlock = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wallBlock.name = "RunsIntoHim"; wallBlock.transform.localScale = new Vector3(1.75f, 1.3f, 4.4f);
            wallBlock.transform.SetPositionAndRotation(at + Vector3.up * 0.75f, Quaternion.LookRotation(f, Vector3.up));
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>()) if (m != null && m.name.ToLowerInvariant().Contains("concrete")) { wallBlock.GetComponent<MeshRenderer>().sharedMaterial = m; break; }
            var loose = wallBlock.AddComponent<Rigidbody>();
            loose.mass = kg; loose.collisionDetectionMode = CarController.TrafficSweep; loose.linearVelocity = f * (mph * 0.44704f);
            var body = car.GetComponent<Rigidbody>(); var step = new WaitForFixedUpdate(); bool met = false;
            car.brakeInput = 0f;
            for (int i = 0; i < 200 && !met; i++) { loose.linearVelocity = f * (mph * 0.44704f) + Vector3.up * Mathf.Min(0f, loose.linearVelocity.y); yield return step; met = body.linearVelocity.magnitude > 0.8f; }   // (it keeps its speed until it is there)
            float high = 0f, tilt = 0f, left = 0f;
            yield return LookHigh(4f, (a, b, c) => { high = a; tilt = b; left = c; });
            var cr = car.GetComponent<CollisionResponder>(); var led = cr != null ? cr.Damage : null; string s = "";
            if (led != null) foreach (var i in led.incidents) if (i.zone != 6) s += "; zone " + i.zone + " dv " + i.dv.ToString("0.0", SCI) + " dents " + (i.dents == null ? 0 : i.dents.Count);
            StillSay("CAR HIT FROM BEHIND at " + mph.ToString("0", SCI) + " mph by " + kg.ToString("0", SCI) + " kg, " + (met ? "met" : "NEVER MET") + ": highest " + high.ToString("0.0", SCI) + " ft over where it stood, tilted " + tilt.ToString("0", SCI) + " deg at most, " +
                left.ToString("0", SCI) + " mph after 4 s, " + (high > 2f ? "FAIL, ABOVE 2 FT" : "under 2 ft") + s);
            Destroy(wallBlock);
        }

        IEnumerator StillCurb(float mph, float deg, float cm)
        {
            var ai = car.GetComponent<AIDriver>(); if (ai != null) Destroy(ai);
            if (!wallHome) { wallHome = true; wallAt = car.transform.position; wallTurn = car.transform.rotation; }
            if (wallBlock != null) Destroy(wallBlock);
            car.TeleportTo(wallAt + Vector3.up * 0.05f, wallTurn);
            for (float t0 = Time.time; Time.time - t0 < 1.5f;) { car.throttleInput = 0f; car.brakeInput = 1f; car.steerInput = 0f; yield return null; }
            var f = car.transform.forward; f.y = 0f; f.Normalize();
            Vector3 at = car.transform.position + f * 9f;
            if (Physics.Raycast(at + Vector3.up * 3f, Vector3.down, out var hit, 12f, ~((1 << 2) | (1 << 10)), QueryTriggerInteraction.Ignore)) at = hit.point;
            wallBlock = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wallBlock.name = "CurbStone"; wallBlock.transform.localScale = new Vector3(14f, 0.6f, 0.45f);
            wallBlock.transform.SetPositionAndRotation(at + Vector3.up * (cm * 0.01f - 0.3f), Quaternion.LookRotation(Quaternion.Euler(0f, deg, 0f) * f, Vector3.up));
            var body = car.GetComponent<Rigidbody>(); var step = new WaitForFixedUpdate(); float v = mph * 0.44704f;
            for (int i = 0; i < 120 && Vector3.Dot(at - car.transform.position, f) > 2.6f; i++) { car.brakeInput = 0f; car.throttleInput = 0f; body.linearVelocity = f * v + Vector3.up * Mathf.Min(0f, body.linearVelocity.y); yield return step; }
            float high = 0f, tilt = 0f, left = 0f;
            yield return LookHigh(3f, (a, b, c) => { high = a; tilt = b; left = c; });
            StillSay("CURB of " + cm.ToString("0", SCI) + " cm at " + mph.ToString("0", SCI) + " mph, turned " + deg.ToString("0", SCI) + " deg (rows: no catapult " + CarController.NoCatapultOn + "): highest " + high.ToString("0.0", SCI) +
                " ft over where it stood, tilted " + tilt.ToString("0", SCI) + " deg at most, " + left.ToString("0", SCI) + " mph after 3 s, " + (high > 2f ? "FAIL, ABOVE 2 FT" : "under 2 ft"));
            Destroy(wallBlock);
        }

        // ---------------- a road sign: standing, hit, lying, driven over ----------------
        /// <summary>sign:MPH - the sign of this stage with the freest way to it, met from the road's own direction; then it is looked at where it lies and driven over at a walk.</summary>
        IEnumerator StillSign(OffscreenView off, float mph)
        {
            var path = FindFirstObjectByType<TrackPath>(); var world = KnockWorld.Instance;
            if (path == null || world == null) { StillSay("SIGN: FAIL, no path or nothing to knock down here"); yield break; }
            var ai = car.GetComponent<AIDriver>(); if (ai != null) Destroy(ai);
            int solid = ~((1 << 2) | (1 << 9) | (1 << 10)); KnockThing best = null; Vector3 way = Vector3.forward; float score = float.MaxValue; int seen = 0;
            foreach (var s in world.All())
            {
                if (s.kind != KnockKind.StageSign || s.down) continue;
                seen++; float near = float.MaxValue; Vector3 dir = Vector3.forward;
                for (float m = 0f; m < path.TotalLength; m += 4f) { var a = PathAt(path, m); float q = (new Vector2(a.x, a.z) - new Vector2(s.foot.x, s.foot.z)).magnitude; if (q < near) { near = q; dir = PathAt(path, m + 2f) - a; } }
                if (near > 14f) continue;
                dir.y = 0f; dir.Normalize();
                foreach (var h in Physics.SphereCastAll(s.foot + Vector3.up * 1.5f - dir * 18f, 1f, dir, 42f, solid, QueryTriggerInteraction.Ignore)) if (h.distance > 0f && new Vector2(h.point.x - s.foot.x, h.point.z - s.foot.z).magnitude > 1.2f) near += 20f;
                for (int i = -16; i <= 20; i += 4) if (Mathf.Abs(LookGround(s.foot + Vector3.up * 2f + dir * i) - s.foot.y) > 0.6f + Mathf.Abs(i) * 0.08f) near += 10f;
                if (near < score) { score = near; best = s; way = dir; }
            }
            if (best == null) { StillSay("SIGN: FAIL, none of " + seen + " stands near the road"); yield break; }
            KnockPiece fell = null; float left = 0f; System.Action<KnockCar, KnockThing, KnockPiece, float, float> met = (k, what, piece, a, b) => { if (what == best) fell = piece; };
            var body = car.GetComponent<Rigidbody>(); var step = new WaitForFixedUpdate(); var side = Vector3.Cross(Vector3.up, way);
            StillSay("SIGN " + seen + " here; this one at " + best.foot.ToString("0.0", SCI) + ", " + best.height.ToString("0.0", SCI) + " m high, way score " + score.ToString("0", SCI));
            void Eye(Vector3 from, Vector3 to) { if (stillEye == null) { stillEye = new GameObject("StillEye"); stillEye.AddComponent<PopRig>().cam = off.cam; } var r = stillEye.GetComponent<PopRig>(); r.pos = from; r.rot = Quaternion.LookRotation(to - from, Vector3.up); r.on = true; }
            IEnumerator Put(Vector3 aim, float back)
            {
                var at = aim - way * back; at.y = LookGround(at + Vector3.up * 2f);
                car.TeleportTo(at + Vector3.up * 0.25f, Quaternion.LookRotation(way, Vector3.up));
                for (float t0 = Time.time; Time.time - t0 < 1.5f;) { car.throttleInput = 0f; car.brakeInput = 1f; car.steerInput = 0f; yield return null; }
            }
            IEnumerator Snap(string name) { for (int i = 0; i < 4; i++) yield return null; var px = StillRead(off.rt); StillPng(name, px, off.rt.width, off.rt.height, true); }
            IEnumerator Roll(float v, float metres, Vector3 from)
            {
                car.brakeInput = 0f;
                for (int i = 0; i < 600 && Vector3.Dot(car.transform.position - from, way) < metres; i++) { body.linearVelocity = way * v + Vector3.up * Mathf.Min(0f, body.linearVelocity.y); yield return step; }
            }
            KnockWorld.Knocked += met;
            yield return Put(best.foot, 15f);
            var face = best.foot + Vector3.up * best.height * 0.75f;
            Eye(face - way * 5f + side * 1.2f, face); yield return Snap("sign1_front"); Eye(face + way * 5f - side * 1.2f, face); yield return Snap("sign2_back");
            Eye(best.foot + side * 6.5f - way * 5f + Vector3.up * 1.9f, best.foot + Vector3.up * 1f); yield return Snap("sign3_before");
            yield return Roll(mph * 0.44704f, 0f, best.foot - way * 1.9f); yield return Snap("sign4_hit");
            for (float t0 = Time.time; Time.time - t0 < 3.5f;) { car.throttleInput = 0f; car.brakeInput = 1f; yield return null; }
            left = car.transform.position.y - LookGround(car.transform.position + Vector3.up);
            if (fell == null) { StillSay("SIGN: FAIL, it was not knocked down"); KnockWorld.Knocked -= met; yield break; }
            yield return Put(best.foot, 15f);
            for (int n = 0; n < 2; n++)
            {
                var lies = fell.p; float ground = LookGround(lies + Vector3.up * 2f);
                StillSay("SIGN LIES " + (lies - best.foot).magnitude.ToString("0.0", SCI) + " m from its foot, " + (lies.y - ground).ToString("0.00", SCI) + " m over the ground, moving " + fell.moving);
                Eye(lies - way * 2.2f + side * 0.8f + Vector3.up * 2.4f, lies); yield return Snap("sign5_lying_" + n);
                if (n == 1) break;
                yield return Put(lies, 8f);
                Eye(lies + side * 5.5f - way * 1.5f + Vector3.up * 1.5f, lies + Vector3.up * 0.4f); float top = 0f, was = car.transform.position.y - LookGround(car.transform.position + Vector3.up);
                yield return Roll(4.5f, 0f, lies); yield return Snap("sign6_over"); top = Mathf.Max(top, car.transform.position.y - LookGround(car.transform.position + Vector3.up) - was);
                yield return Roll(4.5f, 6f, lies); yield return Snap("sign7_past");
                StillSay("SIGN driven over at 10 mph: the car " + top.ToString("0.00", SCI) + " m higher than before over it; the sign now " + (fell.p - lies).magnitude.ToString("0.0", SCI) + " m further, " + (fell.p.y - car.transform.position.y > 0.5f ? "FAIL, IT IS OVER THE CAR" : "not over the car"));
                for (float t0 = Time.time; Time.time - t0 < 2.5f;) { car.throttleInput = 0f; car.brakeInput = 1f; yield return null; }
            }
            KnockWorld.Knocked -= met; StillEye(off, true, 0f, 0f, 0f, 0f);
        }

        // ---------------- the traffic, minute by minute ----------------
        IEnumerator TrafficCount(string id, float every)
        {
            var cars = new List<TrafficSystem.DebugCar>(); float t0 = Time.time, next = 0f; var sb = new System.Text.StringBuilder();
            while (this != null && car != null)
            {
                if (Time.time - t0 >= next && TrafficSystem.Instance != null)
                {
                    TrafficSystem.Instance.DebugCars(cars);
                    int with = 0, against = 0, all = cars.Count;
                    foreach (var c in cars) if (c.rb != null && !c.wrecked && (c.rb.position - car.transform.position).sqrMagnitude < 900f * 900f) { if (c.dir >= 0) with++; else against++; }
                    Say("FIELD TRAFFIC " + id + " after " + ((Time.time - t0) / 60f).ToString("0.0", SCI) + " min, level " + TrafficSystem.Instance.Level + ": within 900 m " + with + " his way, " + against + " against him; " + all + " on the road in all; he drives " + (car.GetComponent<Rigidbody>().linearVelocity.magnitude / 0.44704f).ToString("0", SCI) + " mph");
                    next += every;
                }
                yield return null;
            }
        }

        // ---------------- the dyno ----------------
        static string DeskAnswer(string words)
        {
            foreach (var b in FindObjectsByType<Button>())
                if (b.isActiveAndEnabled && b.name.StartsWith("Btn_talk_") && b.GetComponentsInChildren<Text>().Any(t => t.text.IndexOf(words, StringComparison.OrdinalIgnoreCase) >= 0)) return b.name;
            return "";
        }

        IEnumerator DeskDyno()
        {
            DeskSeed();
            var mine = S.ActiveCar; string who = mine.specId;
            S.dynoRuns.Clear(); S.dynoDiscs.Clear(); S.dynoSheets = 0; S.money = 900; DynoShop.Forget(S);
            mine.fuel = 95f; mine.tires = mine.engine = mine.coolant = 95f; mine.faults.Clear();
            string no = DynoShop.No(S, mine); DeskCheck(no == null, "the car can go", mine.displayName + (no != null ? ": " + no : "")); if (no != null) yield break;
            yield return DeskHome(); yield return DeskSit(); yield return DeskSecs(0.6f);
            DeskPress("Btn_icon_dyno");
            yield return DeskUntil(() => DeskFind("Btn_dyno_callthem") != null, 10f, "the empty folder with the shop's number");
            yield return DeskSecs(0.5f); DeskShot(who + "_1folder");
            DeskPress("Btn_dyno_callthem");
            yield return DeskUntil(() => DeskAnswer("at the wheels") != "", 30f, "they pick up");
            yield return DeskSecs(0.5f); DeskShot(who + "_2call");
            DeskPress(DeskAnswer("at the wheels"));
            yield return DeskUntil(() => DeskAnswer("READY TO GO") != "" || DeskAnswer("right now") != "", 15f, "which car, or when");
            if (DeskAnswer("right now") == "") { string own = DeskAnswer(PhoneTalk.CarTold(S.cars, mine)); DeskPress(own != "" ? own : DeskAnswer("READY TO GO")); yield return DeskUntil(() => DeskAnswer("right now") != "", 15f, "right now is offered"); }
            DeskPress(DeskAnswer("right now"));
            yield return DeskUntil(() => DeskFind("Btn_dyno_hold") != null, 30f, "the car on the rollers");
            DeskCheck(DynoShop.CarOf(S) == mine, "his own car is on the rollers", DynoShop.CarOf(S) != null ? DynoShop.CarOf(S).displayName : "none");
            yield return DeskSecs(1f, 40); DeskShot(who + "_3rollers");
            for (int n = 1; n <= 2; n++)
            {
                DeskPress("Btn_dyno_auto");
                yield return DeskUntil(() => deskMenu.TourDynoPhase == 2, 15f, "pull " + n + " begins");
                yield return DeskSecs(3f, 60);
                var d = deskMenu.TourDyno; var v = deskMenu.TourViewer;
                DeskCheck(d != null && d.car.currentRPM > 2000f, "pull " + n + ": the engine pulls", d != null ? Mathf.RoundToInt(d.car.currentRPM) + " rpm" : "no engine");
                DeskCheck(v != null && v.Rolling && v.RollSpeed > 3f, "the wheels turn on the rollers", v != null ? (v.RollSpeed * 2.237f).ToString("0", SCI) + " mph" : "no car");
                if (d != null) Say("DESK dyno " + who + " sound: " + string.Join(", ", d.GetComponentsInChildren<AudioSource>().Where(a => a.isPlaying && a.volume > 0.01f).Select(a => (a.clip != null ? a.clip.name : "stream") + " volume " + a.volume.ToString("0.00", SCI) + " pitch " + a.pitch.ToString("0.00", SCI) + (a.outputAudioMixerGroup != null ? " (" + a.outputAudioMixerGroup.name + ")" : " (NO MIXER)"))));
                if (n == 1) DeskShot(who + "_4pull");
                int want = n; yield return DeskUntil(() => DynoShop.Of(S).pulls.Count >= want && deskMenu.TourDynoPhase == 0, 60f, "pull " + n + " is written down and coasted out");
            }
            yield return DeskSecs(0.5f); DeskShot(who + "_5two");
            var p = DynoShop.Of(S).pulls[0]; string found = (p.hp10 * 0.1f).ToString("0.0", SCI) + " hp, " + (p.tq10 * 0.1f).ToString("0.0", SCI) + " lb-ft at the wheels";
            DeskPress("Btn_dyno_third");
            yield return DeskUntil(() => S.prints.Count > 0 && S.prints[S.prints.Count - 1].kind == "dyno" && DeskFind("Btn_dyno_hold") == null, 10f, "paid, the sheet in his hand");
            yield return DeskSecs(0.6f); DeskShot(who + "_6sheet");
            DeskCheck(S.money == 900 - DynoShop.Price, "paid", "$" + S.money); DeskCheck(S.dynoRuns.Count > 0, "the file is on his computer", found);
            deskBad.RemoveAll(x => x.EndsWith("no camera to picture"));   // (the shop's pages have no desk behind them)
            Say("DESK dyno " + mine.displayName + ": " + found);
        }
    }
}

namespace PSXRacing.LifeSim
{
    /// <summary>What the measuring run (PerfTour.Look146.cs) reads on the dyno's page; nothing else calls this.</summary>
    public partial class LifeHomeScreen
    {
        internal int TourDynoPhase => dynoPhase;
        internal DynoCar TourDyno => dynoCar3;
        internal CarViewer TourViewer => viewer;
    }
}
