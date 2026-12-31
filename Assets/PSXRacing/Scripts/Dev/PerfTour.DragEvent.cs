using System.Collections;
using System.Collections.Generic;
using System.Text;
using PSXRacing.City;
using PSXRacing.LifeSim;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// Part <c>event</c> (dragevent-1230; needs no card): a drag event at the strip from the ladder's first look to the prize: into the line, beside his man, down the track, the ladder again, the next
    /// round. A career of its own (never the owner's), read back from the disk after every round. The other car is held back so that he wins; PSX_EVENT_LOSE=1 to 3: he sleeps at the green of that round.
    /// PSX_EVENT=drag_jpcup: that event; with a card: pictures.
    /// </summary>
    public partial class PerfTour
    {
        IEnumerator DragEventPart(CityWorld world, OffscreenView off)
        {
            var line = DragLine.Active; var run = DragRun.Active; if (line == null || run == null) { DragSay("EVENT none: the row dragline or dragtree is off"); yield break; }
            var keep = (RaceHandoff.FromLifeSim, RaceHandoff.FreeRoam, RaceHandoff.CarId, RaceHandoff.DragEvent, RaceHandoff.DragSeat); int.TryParse(System.Environment.GetEnvironmentVariable("PSX_EVENT_LOSE") ?? "", out int lose);
            LifeSimManager.UseScratchSave("tour.dragevent"); var s = LifeSimManager.State; var spec = car.activeSpec; s.racingRep = 60; s.money = 9000; var own = CarMarket.MakeOwnedCar(s, spec, 90, 3000f, spec.price); own.fuel = 90f; s.activeCar = own.id;
            string want = System.Environment.GetEnvironmentVariable("PSX_EVENT"); EventDef ev = null; foreach (var e0 in Events.OfKind(false, true)) if (ev == null && (string.IsNullOrEmpty(want) || e0.id == want) && Events.CarRefusal(e0, own, null) == null) ev = e0;
            if (ev == null) { DragSay($"EVENT none: no drag event takes {spec?.id}, {spec?.hp} hp"); LifeSimManager.UseCareerSave(); yield break; }
            bool ok = Events.SignUp(s, ev, out string said0); var entry = Events.ActiveEntry(s, ev); if (!ok || entry == null) { DragSay("EVENT not signed up: " + said0); LifeSimManager.UseCareerSave(); yield break; }
            s.day = Events.RaceDay(ev, entry.edition, 0); s.slotIndex = Events.RaceSlot(ev, 0); int money = s.money; Events.Begin(s, Events.DueNow(s)); LifeSimManager.Save();
            RaceHandoff.FromLifeSim = RaceHandoff.FreeRoam = true; RaceHandoff.CarId = own.id; RaceHandoff.DragEvent = entry.Key; RaceHandoff.DragSeat = DragVisit.InLine; Seasons.Forced = Seasons.BenchWeather(Weather.Clear, Seasons.Now);
            CollisionResponder.HitDetail -= DragHit; CollisionResponder.HitDetail += DragHit; dragHits = ""; dragHitN = 0; car.manualMode = false; DebugWorldOps.SetHour(2); { var hand = car.GetComponent<PlayerCarInput>(); if (hand != null) hand.inputEnabled = true; }
            float gas = 0f, brk = 1f, wheel = 0f; run.Tool = () => { car.Converter = true; car.throttleInput = gas; car.brakeInput = brk; car.steerInput = wheel; car.handbrakeInput = false; }; if (off != null) ChaseCamera.PreviewView(ChaseCamera.View.Chase);
            yield return DragStand(world, 150f, -158f, 150f, 0.5f); for (float w0 = Time.time; !run.rival.Waiting && Time.time - w0 < 120f;) yield return null;
            var m = run.ToolMeet(); if (m == null) { DragSay("EVENT: the strip does not know of it"); yield break; }
            DragSay($"EVENT {ev.name}: he drives {spec.id}, number {m.entry.dragSeed} of 8; first against {m.Next.name}, {m.Next.spec.id} ({m.Next.dial:0.00} s promised)");
            int rounds = 0, faults = 0; var met = new List<string>(); int shots = 0; void Shot(string n) { if (off != null) DragLook(off, $"event_{++shots:00}_{n}"); }
            while (m.Live && rounds < 3)
            {
                rounds++; int round = m.Round; var man = m.Next; var log = new StringBuilder(); string said = null; float t0 = Time.time; void Bad(string w) { faults++; log.Append("\n      WRONG: " + w); }
                if (man == null) { Bad("nobody to run against"); DragSay("EVENT round " + (round + 1) + log); break; } if (met.Contains(man.name)) Bad(man.name + " again"); met.Add(man.name);
                run.OpenLadder(); yield return null; yield return null; if (run.LadderPage == null || !run.LadderPage.IsOpen) { Bad("the ladder does not open"); DragSay("EVENT round " + (round + 1) + log); break; } Shot("ladder_" + (round + 1)); for (float w0 = Time.time; Time.time - w0 < 1f;) yield return null;
                // (pressed as keys and pad press it: the cursor stands on it, and it gets their event)
                var es = UnityEngine.EventSystems.EventSystem.current; var sel = es != null ? es.currentSelectedGameObject : null; if (sel == null || !sel.name.StartsWith("Btn_RUN") && sel.name != "Btn_OK") { Bad("the cursor is not on RUN but on " + (sel != null ? sel.name : "nothing")); run.LadderPage.ToolNext(); }
                else UnityEngine.EventSystems.ExecuteEvents.Execute(sel, new UnityEngine.EventSystems.BaseEventData(es), UnityEngine.EventSystems.ExecuteEvents.submitHandler); yield return null; if (run.LadderPage.IsOpen) { Bad("RUN did not close the ladder"); run.LadderPage.ToolNext(); }
                while (run.Cutting) yield return null; if (!DragLine.InLine) { run.ToolLine(); yield return null; while (run.Cutting) yield return null; }
                if (run.rival.car.activeSpec != man.spec) Bad($"the other car is {run.rival.car.activeSpec?.id}, not {man.spec.id}"); if (run.rival.who != man.name) Bad("the other driver is " + run.rival.who);
                string step = "row"; Vector2[] way = null; float turnAt = float.NaN, onLine = float.NaN, itsLine = float.NaN, stopAt = float.NaN; int lane = -1; bool asked = false; string info = null; run.rival.skill = man.skill; bool sleeps = lose == round + 1;
                while (Time.time - t0 < 260f)
                {
                    yield return null; if (!sleeps) run.rival.car.faultAccelMult = Mathf.Min(run.rival.car.faultAccelMult, 0.6f);
                    var q = dragSite.Strip(car.Body.position.x, car.Body.position.z); float v = car.forwardSpeed, x = (float)DragRival.FrontAxle(dragSite, car), now = Time.time - t0; var f = car.transform.forward; var h = new Vector2(Vector3.Dot(f, dragSite.Down), Vector3.Dot(f, dragSite.Right));
                    string words = (DragRun.Prompt ?? "").Replace("\n", " / "); if (words != said) { said = words; log.Append($"\n      {DN(now)} s, s {DN(q.x)} t {DN(q.y)}: \"{words}\""); } info = info ?? DragRun.Info;
                    void Lane(float to) => wheel = Mathf.Clamp((Mathf.Atan2(to - q.y, Mathf.Clamp(0.55f * v, 5f, 30f)) - Mathf.Atan2(h.y, h.x)) * 1.6f, -1f, 1f);
                    if (step == "row")
                    {
                        float goal = -62f - 7f * Mathf.Max(0, line.Ahead), go = Mathf.Min(4f, DragRival.Creep(Mathf.Min(goal, -62f) - q.y)); wheel = Mathf.Clamp(-(Mathf.Atan2(-50.15f - q.x, 7f) - Mathf.Atan2(h.x, h.y)) * 1.6f, -1f, 1f);
                        if (go < 0.05f) { gas = 0f; brk = 0.7f; } else if (v > go + 0.2f) { gas = 0f; brk = Mathf.Clamp01((v - go) * 0.25f); } else { brk = 0f; gas = Mathf.Clamp01((go - v) * 0.3f + 0.06f); }
                        if (!words.StartsWith("YOUR TURN") || goal - q.y > 1.5f) { turnAt = float.NaN; continue; } if (float.IsNaN(turnAt)) turnAt = now; if (now < turnAt + 1.2f || !run.rival.IsLevel && now < turnAt + 25f) continue;
                        Shot("pair_" + (round + 1)); way = DragLine.WayIn((words.Contains("LANE 1") ? 0 : 1) * 2); step = "in";
                    }
                    else if (step == "in")
                    {
                        int n = 0; float best = 1e9f; for (int i = 0; i < way.Length; i++) { float e = (way[i] - q).sqrMagnitude; if (e < best) { best = e; n = i; } } var aim = way[Mathf.Min(way.Length - 1, n + 6)] - q; float turn = Mathf.Atan2(h.x * aim.y - h.y * aim.x, Vector2.Dot(h, aim));
                        wheel = Mathf.Clamp(Mathf.Atan(2f * car.wheelbase * Mathf.Sin(turn) / Mathf.Max(3f, aim.magnitude)) * Mathf.Rad2Deg / 26f, -1f, 1f); gas = v < 5f ? 0.6f : 0f; brk = v > 6f ? 0.3f : 0f; if (run.lane >= 0) { lane = run.lane; step = "stage"; }
                    }
                    else if (step == "stage")
                    {
                        if (run.lane < 0) { Bad("lost the lane"); break; } Lane(DragSite.Lanes[lane]); if (run.rival.InBeams && float.IsNaN(itsLine)) itsLine = now;
                        if (car.OnMark && car.GridNoBurn) { if (float.IsNaN(onLine)) onLine = now; brk = 1f; gas = car.currentRPM < 0.5f * (car.LaunchLo + car.LaunchHi) ? 0.7f : 0f; } else if (x < -4f) { gas = v < 5f ? 0.55f : 0f; brk = v > 6f ? 0.2f : 0f; } else { gas = 0.3f; brk = 0f; }
                        if (run.clock.Running && !entry.dragOn) Bad("the tree runs and the career does not know"); if (run.clock.Running && Time.timeAsDouble > run.clock.Green + (sleeps ? 4.0 : 0.35)) { brk = 0f; gas = 1f; step = "run"; }
                    }
                    else if (step == "run") { Lane(DragSite.Lanes[lane]); gas = 1f; brk = 0f; if (q.x > DragSite.QuarterMile + 15f) step = "stop"; }
                    else
                    {
                        Lane(DragSite.Lanes[lane]); gas = 0f; brk = v > 0.3f ? 0.6f : 1f; if (Mathf.Abs(v) < 0.3f && float.IsNaN(stopAt)) stopAt = now; if (words.Contains("LADDER") && !float.IsNaN(stopAt)) { asked = true; break; } if (!float.IsNaN(stopAt) && now > stopAt + 25f) break;
                    }
                }
                gas = 0f; brk = 1f; wheel = 0f; if (step != "stop") Bad("never came past the line (" + step + ")"); if (!asked) Bad("not asked to the ladder where he stands"); bool won = m.entry.dragWon > round;
                if (won == sleeps) Bad(sleeps ? "he slept and won" : "he should have won"); if (info == null || !info.Contains(DragLadder.RoundWord(round))) Bad("the corner says " + info);
                var disk = JsonUtility.FromJson<LifeState>(PlayerPrefs.GetString(LifeSimManager.SaveKey)); var de = disk?.evEntries.Find(z => z.Key == entry.Key); if (de == null || de.dragWon != m.entry.dragWon || de.dragOn) Bad($"the disk has {de?.dragWon} rounds won, a run open {de?.dragOn}");
                DragSay($"EVENT {DragLadder.RoundWord(round)} against {man.name} ({man.spec.id}): {(won ? "WON" : "LOST")}; {(run.Last != null ? run.Last.OneLine : "no slip")}; he stood on the line at {DN(onLine)} s, the other car at {DN(itsLine)} s, he stopped at {DN(stopAt)} s{log}");
            }
            run.OpenLadder(); yield return null; yield return null; Shot("ladder_end"); for (float w0 = Time.time; Time.time - w0 < 1f;) yield return null; if (run.LadderPage != null && run.LadderPage.IsOpen) run.LadderPage.ToolClose();
            int place = Events.PlaceOf(m.entry, 0), hope = DragLadder.PlaceAfter(lose > 0 ? lose - 1 : 3), prize = hope <= ev.prizes.Length ? ev.prizes[hope - 1] : 0; ok = faults == 0 && !m.Live && place == hope && s.money == money + prize && dragHitN == 0;
            DragSay($"EVENT: {(ok ? "PASS" : "FAIL")}: {ev.name}, {m.PlaceName ?? "not over"}, place {place} (expected {hope}), {s.money - money} of {prize} dollars, {faults} faults, {dragHitN} contacts; {m.result}");
            CollisionResponder.HitDetail -= DragHit; run.Tool = null; Seasons.Forced = null; (RaceHandoff.FromLifeSim, RaceHandoff.FreeRoam, RaceHandoff.CarId, RaceHandoff.DragEvent, RaceHandoff.DragSeat) = keep; run.ToolMeet(); LifeSimManager.UseCareerSave(); CrashStopGap.StartClean(car);
        }
    }
}
