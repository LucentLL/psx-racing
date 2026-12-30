using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using PSXRacing.LifeSim;

namespace PSXRacing
{
    /// <summary>
    /// WHAT PC149 SHOWS FOR THE FIRST TIME, IN THE BUILT GAME (BUILDER, 12-30).
    ///
    /// home=race:COURSE   a race of the career on COURSE (GillespieGap) with the career's own car, alone, under way and recorded; then the words of still=
    ///                    (PerfTour.Still.cs): wall:35 and back:25 are its two hits, book:NAME the finish, replay:1 and rto:MARK:NAME the moments again.
    ///                    visual=1 / 0 first sets SETTINGS > DAMAGE in the tour's own career
    /// book:NAME          a word of still=: the drive's hits are entered in the car's own list, as at the finish line
    /// home=pages         pages about his car and presses on them, PSX_TOUR_PAGES="inspect>Btn_A>Btn_B|enginepaths>Btn_C": a picture after each, a question is
    ///                    answered with yes, the buttons there are written to the log (with PSX_TOUR_SAVE and PSX_TOUR_SHOW: his own car, from a copy of his save)
    /// home=inspect       INSPECT's picture, PSX_TOUR_INSPECT="spec,spec": three visits a car; per press the time until the picture stands and the longest frame,
    ///                    the picture large, turned, zoomed and BACK, and the moments at which the card's memory is read from outside (GPUMARK); then a race and back
    /// </summary>
    public partial class PerfTour
    {
        IEnumerator HomeRace(string what, int hour, int weather)
        {
            var q = what.Split(':'); string course = q.Length > 1 && q[1].Length > 0 ? q[1] : "GillespieGap";
            if (!TrackCatalog.TryIndexOfShipped(course, out int venue) || S.ActiveCar == null) { Say("FAIL home race: no such course in this build, or no car"); yield break; }
            string only = ShotLink.Query(Request() ?? "", "visual");
            if (!string.IsNullOrEmpty(only) && VisualOnly.In(S) != (only == "1")) VisualOnly.Toggle();
            ArcadeMode.Simulate(false); var mine = S.ActiveCar; string owned = mine.id;
            mine.faults.Clear(); mine.history.Clear(); mine.carHP = mine.paint = mine.radiator = 100f; mine.wreckHit = 0;
            RaceHandoff.ClearAll(); RaceHandoff.FromLifeSim = true; RaceHandoff.TrackIndex = venue; RaceHandoff.TimeOfDayIndex = hour >= 0 ? hour : TimeOfDay.Noon;
            if (weather >= 0) RaceHandoff.WeatherOverride = weather;
            RaceHandoff.StartFuelPct = 100f; RaceHandoff.TrafficLevel = TrafficLevels.None; RaceHandoff.Solo = true;
            LifeHomeScreen.FillCarRequestFor(S, mine); RaceHandoff.CarId = owned; RaceHandoff.CarSpecId = mine.specId; LifeSimManager.Save(); Time.timeScale = 1f;
            int scene = TrackCatalog.SceneIndex(venue); SceneGate.Load(scene); car = null;
            for (float waited = 0f; waited < 240f; waited += Mathf.Min(Time.unscaledDeltaTime, 1f))
            {
                yield return null;
                if (SceneManager.GetActiveScene().buildIndex != scene) continue;
                var rm = RaceManager.Instance; var pin = FindFirstObjectByType<PlayerCarInput>();
                if (rm == null || pin == null || rm.State != RaceManager.RaceState.Racing) continue;
                car = pin.GetComponent<CarController>(); if (car != null) break;
            }
            if (car == null || Camera.main == null) { Say("FAIL home race: it never began"); yield break; }
            var input = car.GetComponent<PlayerCarInput>(); input.inputEnabled = false; input.enabled = false; car.allowReverse = false;
            Say("RACE on " + course + ", car " + owned + ", damage in the settings: " + VisualOnly.Label);
            int w = 1920, h = 1080; var wh = (offscreenArg ?? "").ToLowerInvariant().Split('x');
            if (wh.Length == 2 && int.TryParse(wh[0], out int ow) && int.TryParse(wh[1], out int oh) && ow >= 16 && oh >= 16) { w = ow; h = oh; }
            var rt = new RenderTexture(w, h, 32, RenderTextureFormat.Default) { antiAliasing = 1, name = "PerfTourRace" }; rt.Create();
            var holder = new GameObject("PerfTourRace"); holder.SetActive(false);
            var off = holder.AddComponent<OffscreenView>(); off.cam = Camera.main; off.rt = rt; off.mirrors = true; holder.SetActive(true);
            var was = InjuryFx.EndDriveOverride; InjuryFx.EndDriveOverride = o => Say("RACE the driver is hurt (" + o + "): the drive would end here");
            wallHome = false;
            yield return StillCheck("race", off);
            InjuryFx.EndDriveOverride = was; if (wallBlock != null) Destroy(wallBlock);
            if (RaceReplay.Playing) RaceReplay.Instance.End();
            Destroy(holder); yield return null;
            var pm = FindFirstObjectByType<PauseMenu>(FindObjectsInactive.Include);
            if (pm != null) { pm.ToolOpen(true); yield return DeskFrames(10); pm.ToolLeave(); }
            for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < 60f && SceneManager.GetActiveScene().buildIndex != 0;) yield return null;
            Time.timeScale = 1f; AudioListener.pause = false; yield return DeskSecs(2f); rt.Release();
        }

        void StillBook(string name)
        {
            var cr = car != null ? car.GetComponent<CollisionResponder>() : null; var mine = S.FindCar(RaceHandoff.CarId);
            if (cr == null || cr.Damage == null) { StillSay("BOOK " + name + ": no damage book on this car"); return; }
            int n = DamageLedger.FoldNow(cr.Damage);
            StillSay("BOOK " + name + ": " + n + " booked; the car's own list: " + (mine == null ? "NO SUCH CAR" : mine.faults.Count + " fault(s), " + mine.history.Count + " hit(s)"));
        }

        IEnumerator GpuMark(string at)
        {
            yield return DeskSecs(1.5f); Say("GPUMARK " + at + " from " + DateTime.Now.ToString("HH:mm:ss")); yield return DeskSecs(4f); Say("GPUMARK " + at + " to " + DateTime.Now.ToString("HH:mm:ss"));
        }

        /// <summary>From the press until the picture stands: what he waits, and the longest frame in it.</summary>
        IEnumerator InspectPress(string what, Action press)
        {
            float before = 0f; for (int i = 0; i < 30; i++) { yield return null; before = Mathf.Max(before, Time.unscaledDeltaTime); }
            float t0 = Time.realtimeSinceStartup, top = 0f, up = -1f, last = t0; int at = 0, n = 0; press(); float own = Time.realtimeSinceStartup - t0;
            while (n < 60 || up < 0f && Time.realtimeSinceStartup - t0 < 20f)
            {
                yield return null; n++; float now = Time.realtimeSinceStartup; if (now - last > top) { top = now - last; at = n; } last = now;
                if (up < 0f && deskMenu.TourPicture(out bool stands) != null && stands) up = now - t0;
            }
            var v = deskMenu.TourPicture(out _);
            Say("INSPECT " + what + ": " + (v == null ? "NO PICTURE" : v.Inspecting + ", " + v.LitCount + " lit") + "; picture after " + (up < 0f ? "MORE THAN 20 s" : (up * 1000f).ToString("0", SCI) + " ms") +
                "; longest frame " + (top * 1000f).ToString("0", SCI) + " ms (frame " + at + "), the press itself " + (own * 1000f).ToString("0", SCI) + " ms, before it " + (before * 1000f).ToString("0", SCI) + " ms");
        }

        IEnumerator LookInspect()
        {
            LookFree(); S.money = Mathf.Max(20000, S.money);
            yield return DeskHome(); yield return DeskSecs(3f);
            string back = S.activeCar; int car = 0;
            foreach (string id in (Environment.GetEnvironmentVariable("PSX_TOUR_INSPECT") ?? "nissan_240sx__96,nissan_skyline_gt_r_v_spec__r34___99").Split(','))
            {
                var spec = CarCatalog.Get(id); DeskCheck(spec != null, "a car " + id); if (spec == null) continue; car++;
                var mine = S.cars.FirstOrDefault(c => c.specId == id);
                if (mine == null) { mine = new OwnedCar { id = "tour_" + car, specId = id, displayName = spec.name, catalogPrice = spec.price, paidPrice = spec.price, odoMiles = 88000f }; S.cars.Add(mine); Say("INSPECT " + id + ": not his, one of the tour's"); }
                S.activeCar = mine.id; string n = "inspect" + car;
                deskMenu.TourCar("main", mine.id); yield return GpuMark(n + " home, before");
                for (int visit = 1; visit <= 3; visit++)
                {
                    string w = spec.name + ", visit " + visit + ", ";
                    yield return InspectPress(w + "the page (COOLING)", () => deskMenu.TourInspect(mine.id, Inspection.Comp.Cooling, "", false));
                    foreach (var c in new[] { Inspection.Comp.Suspension, Inspection.Comp.Engine, Inspection.Comp.Wheels })
                    {
                        yield return InspectPress(w + c, () => deskMenu.TourInspect(mine.id, c, "", false));
                        if (visit == 1) { DeskShot(n + "_" + c); if (c == Inspection.Comp.Suspension) yield return GpuMark(n + " picture up"); }
                    }
                    if (visit == 2)
                    {
                        foreach (var c in new[] { Inspection.Comp.Engine, Inspection.Comp.Suspension })
                        {
                            deskMenu.TourInspect(mine.id, c, "", false); yield return DeskSecs(1.5f, 30); string p = n + "_" + c;
                            DeskPress("Btn_LARGER"); yield return DeskSecs(1.5f, 30); DeskShot(p + "_large");
                            var v = deskMenu.TourPicture(out _); if (v == null) { DeskCheck(false, p + ": the large picture"); continue; }
                            v.InspectTurn(45f, c == Inspection.Comp.Engine ? 14f : -12f); yield return DeskSecs(1.5f, 30); DeskShot(p + "_turned");
                            v.InspectZoom(0.6f); yield return DeskSecs(1.5f, 30); DeskShot(p + "_zoomed");
                            deskMenu.TourBack(); yield return DeskSecs(1.5f, 30); DeskShot(p + "_back");
                            DeskCheck(DeskFind("Btn_LARGER") != null && DeskFind("Btn_SMALLER") == null, p + ": BACK is the page again");
                        }
                    }
                    deskMenu.TourCar("main", mine.id); yield return DeskSecs(5f);
                    if (visit != 2) yield return GpuMark(n + " home, after visit " + visit);
                }
            }
            S.activeCar = back;
            yield return HomeRace("race:GillespieGap", -1, -1);
            yield return DeskUntil(() => SceneManager.GetActiveScene().buildIndex == 0 && (deskMenu = FindFirstObjectByType<LifeHomeScreen>()) != null, 60f, "home after the race");
            yield return DeskSecs(5f); yield return GpuMark("inspect home, after the race");
            deskBad.RemoveAll(x => x.EndsWith("no camera to picture"));
        }

        IEnumerator LookPages()
        {
            LookFree(); S.money = Mathf.Max(20000, S.money);
            var mine = S.ActiveCar; if (mine == null) throw new DeskStop("no car in this career");
            yield return DeskHome(); int n = 0;
            foreach (string page in (Environment.GetEnvironmentVariable("PSX_TOUR_PAGES") ?? "inspect|enginepaths").Split('|'))
            {
                var q = page.Split('>'); string name = "page_" + (++n) + "_" + q[0];
                deskMenu.TourCar(q[0], mine.id); yield return DeskSecs(1.5f, 30); DeskShot(name); PagesSay(name, mine);
                for (int i = 1; i < q.Length; i++)
                {
                    var b = DeskFind(q[i]); DeskCheck(b != null && b.IsInteractable(), q[0] + ": " + q[i]); if (b == null || !b.IsInteractable()) continue;
                    DeskPress(q[i]); yield return DeskSecs(0.8f, 20);
                    if (SkipPrompt.Up != null) { DeskShot(name + "_" + i + "_asked"); SkipPrompt.Up.Answer(true); yield return DeskSecs(0.8f, 20); }
                    DeskShot(name + "_" + i); PagesSay(name + "_" + i, mine);
                }
            }
            deskBad.RemoveAll(x => x.EndsWith("no camera to picture"));
        }

        void PagesSay(string at, OwnedCar mine) =>
            Say("PAGE " + at + ", " + mine.displayName + ": " + string.Join(" ", FindObjectsByType<UnityEngine.UI.Button>().Where(b => b.isActiveAndEnabled && b.IsInteractable()).Select(b => b.name).Distinct().OrderBy(x => x, StringComparer.Ordinal)));
    }
}

namespace PSXRacing.LifeSim
{
    public partial class LifeHomeScreen
    {
        /// <summary>The measuring run: INSPECT at a system of a car, as a press on it does it.</summary>
        internal void TourInspect(string carId, Inspection.Comp comp, string part, bool big)
        {
            tab = "inspect"; inspectCarId = benchCarId = carId; inspectComp = comp; benchSubKey = part; benchFaultId = ""; benchRoll = null; inspectWheelsOff = false; benchPicBig = big; Rebuild();
        }
        internal void TourBack() => GoBack();

        /// <summary>INSPECT's picture, if one is up; <paramref name="stands"/>: everything it was asked for is in it.</summary>
        internal CarViewer TourPicture(out bool stands)
        {
            stands = false; if (tab != "inspect" || viewer == null || viewer.Inspecting == CarViewer.InspectView.None) return null;
            var v = viewer.Inspecting;
            stands = viewer.LitSettled && ((v != CarViewer.InspectView.Bay && v != CarViewer.InspectView.Engine) || viewer.EngineUp) && (v != CarViewer.InspectView.Under || FindFirstObjectByType<InspectionKit>() != null);
            return viewer;
        }
    }
}
