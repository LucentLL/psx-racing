using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using PSXRacing.LifeSim;

namespace PSXRacing
{
    /// <summary>
    /// THE CAR IN THE MENUS AND IN THE DRIVEWAY, in the built game, hidden (dots-1225). The owner sees his dots "when selecting a car
    /// to start the game. In menus. When parked in house driveway", and no tool could stand there in an exe.
    ///
    ///   -perftour "home=pick,garage,driveway&amp;pv=off=OP,OP;on=OP[&amp;hour=Noon][&amp;weather=Clear][&amp;offscreen=3832x2054][&amp;pcfg=..]"
    ///
    /// pick      a new career without a car: the page where the first car is chosen
    /// garage    MY CARS with the tour's car
    ///           (both: the car viewer's own picture, turned by nobody, once per variant: tag_NAME_VARIANT.png)
    /// tab-NAME  any other page of the home screen with a car on the stage: tab-service (the shop), tab-dealer (the showroom)
    ///           (all of them: how long a frame of that page takes, the card waited for: a HOMECOST line)
    /// driveway  the street scene as DRIVE opens it, the car where it is parked, through the frame probe with the clock stopped
    ///           (tag_driveway_probe_base.png and one picture and the cost per variant)
    /// crash     the street again, but the car is driven into a wall there, towed home: PerfTour.Crash.cs
    /// tape      a saved recording (a copy, tape=FILE) on its own road: PerfTour.Look.cs
    /// pv takes the frame probe's switches (PerfTour.Probe.cs); the menus take only those that need no view (set:, g:, fs:).
    /// The career is the tour's own (UseScratchSave).
    /// </summary>
    public partial class PerfTour
    {
        IEnumerator HomeTour(string places, int hour, int weather)
        {
            float t0 = Time.realtimeSinceStartup;
            while (!CarCatalog.Ready && Time.realtimeSinceStartup - t0 < 60f) yield return null;
            foreach (var raw in places.Split(','))
            {
                string id = raw.Trim();
                if (id == "driveway") yield return HomeDrive(hour, weather);
                else if (id == "crash") yield return HomeCrash(hour, weather);   // (PerfTour.Crash.cs)
                else if (id == "make") yield return HomeMake();   // CREATE YOUR OWN (PerfTour.Make153.cs)
                else if (id == "person") yield return HomePerson();   // NEW GAME, WHO ARE YOU? (PerfTour.Person.cs)
                else if (id == "foot") yield return HomeFoot(hour, weather);   // on foot in the garage, the lift (PerfTour.Parts.cs)
                else if (id == "tape") yield return HomeTape(hour);   // (PerfTour.Look.cs)
                else if (IsDeskPlace(id)) yield return HomeDesk(id, hour, weather);   // desk, ring, footphone, footage (PerfTour.Desk.cs)
                else if (id == "pick" || id == "garage" || id.StartsWith("tab-")) yield return HomeViewer(id.StartsWith("tab-") ? id.Substring(4) : id);
                else if (id == "quit" || id.StartsWith("quit:")) yield return HomeQuit(id, hour, weather);   // (PerfTour.Crash.cs)
                else if (id == "race" || id.StartsWith("race:")) yield return HomeRace(id, hour, weather);   // (PerfTour.Look149.cs)
                else if (id.Length > 0) Say("SKIP home " + id + ": no such place");
            }
        }

        IEnumerator HomeViewer(string id)
        {
            // (the pick page is what a career without a car opens on; the car is given back afterwards)
            var cars = new List<OwnedCar>(S.cars); string active = S.activeCar;
            if (id == "pick") { S.cars.Clear(); S.activeCar = ""; } else { LifeHomeScreen.PendingTab = id; LookPaint(); }
            LifeSimManager.Save();
            SceneManager.LoadScene(0);
            yield return null; yield return null;
            CarViewer v = null;
            for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < 60f;)
            {
                yield return null;
                v = FindAnyObjectByType<CarViewer>();
                if (v != null && v.Visible && v.Shown != null) break;
                v = null;
            }
            if (v == null) Say("FAIL home " + id + ": no car viewer came up (scene " + SceneManager.GetActiveScene().name + ")");
            else
            {
                if (v.Studio) v.BeginTurn();   // (a finger on the car: the turntable waits)
                for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < 3f;) yield return null;
                foreach (var pv in HomeVariants())
                {
                    foreach (var op in pv.ops) op.on();
                    for (int i = 0; i < 30; i++) yield return null;
                    yield return new WaitForEndOfFrame();
                    var rt = v.Studio && v.StudioTexture != null ? v.StudioTexture : v.Picture;
                    var px = StillRead(rt);
                    StillPng(id + "_" + pv.name, px, rt.width, rt.height, false);
                    for (int i = pv.ops.Count - 1; i >= 0; i--) pv.ops[i].off();
                    Say("HOME " + id + " " + pv.name + " " + rt.width + "x" + rt.height + ", " + v.Shown.name + (v.Studio ? ", showroom" : ", turntable"));
                }
                yield return LookYaws(id, v);   // (PerfTour.Look146.cs)
                yield return PartsPage(id, v);   // (PerfTour.Parts.cs)
                yield return HomeCost(id, v);
                if (v.Studio) v.EndTurn();
            }
            if (id == "pick") { S.cars.Clear(); S.cars.AddRange(cars); S.activeCar = active; LifeSimManager.Save(); }
        }

        /// <summary>What a frame of this page costs (REVIEW 12-25: nobody had measured the rooms): six seconds without a cap, one pixel
        /// of the car's picture read back each frame, so the card's work is in it.</summary>
        IEnumerator HomeCost(string id, CarViewer v)
        {
            int cap = Application.targetFrameRate, vs = QualitySettings.vSyncCount;
            var ms = new List<float>();
            for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < 7f;)
            {
                QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
                yield return new WaitForEndOfFrame();
                var rt = v.Studio && v.StudioTexture != null ? v.StudioTexture : v.Picture;
                if (rt == null) break;
                if (stillTex == null) stillTex = new Texture2D(4, 4, TextureFormat.RGB24, false);
                var was = RenderTexture.active; RenderTexture.active = rt;
                stillTex.ReadPixels(new Rect(rt.width / 2, rt.height / 2, 1, 1), 0, 0, false);
                RenderTexture.active = was;
                if (Time.realtimeSinceStartup - t0 > 1f) ms.Add(Time.unscaledDeltaTime * 1000f);
            }
            Application.targetFrameRate = cap; QualitySettings.vSyncCount = vs;
            ms.Sort();
            if (ms.Count < 10) { Say("HOMECOST " + id + ": too few frames (" + ms.Count + ")"); yield break; }
            var pic = v.Studio && v.StudioTexture != null ? v.StudioTexture : v.Picture;
            Say("HOMECOST " + id + ", room " + (v.Room != null ? v.Room.name : "none") + ": middle " + ms[ms.Count / 2].ToString("0.00", SCI) + " ms, slowest twentieth " +
                ms[ms.Count * 19 / 20].ToString("0.00", SCI) + " ms, quickest " + ms[0].ToString("0.00", SCI) + " ms, " + ms.Count + " frames, picture " + pic.width + "x" + pic.height +
                ", screen " + Screen.width + "x" + Screen.height);
        }

        List<ProbeVariant> HomeVariants()
        {
            var l = new List<ProbeVariant>();
            foreach (var raw in (pvArg ?? "").Split(';'))
            {
                string s = raw.Trim(); int eq = s.IndexOf('=');
                if (eq <= 0) continue;
                var pv = new ProbeVariant { name = s.Substring(0, eq) };
                foreach (var os in s.Substring(eq + 1).Split(','))
                {
                    string o = os.Trim();
                    if (!(o.StartsWith("set:") || o.StartsWith("g:") || o.StartsWith("fs:"))) continue;
                    var op = MakeOp(o, null, null);
                    if (op != null) pv.ops.Add(op);
                }
                l.Add(pv);
            }
            if (l.Count == 0) l.Add(new ProbeVariant { name = "cur" });
            return l;
        }

        IEnumerator HomeDrive(int hour, int weather, bool probe = true)
        {
            LifeHomeScreen.PendingTab = "drivehome";
            LifeSimManager.Save();
            SceneManager.LoadScene(0);
            yield return null;
            int scene = Town.TownLayout.HomeSceneIndex;
            car = null;
            for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < 180f;)
            {
                yield return null;
                // (the hop fills the hand-off with the career's own hour; the scene reads it as it starts)
                if (RaceHandoff.FreeRoam && SceneManager.GetActiveScene().buildIndex != scene)
                {
                    if (hour >= 0) RaceHandoff.TimeOfDayIndex = hour;
                    if (weather >= 0) RaceHandoff.WeatherOverride = weather;
                }
                if (SceneManager.GetActiveScene().buildIndex != scene) continue;
                var pin = FindFirstObjectByType<PlayerCarInput>();
                car = pin != null ? pin.GetComponent<CarController>() : null;
                if (car != null && Camera.main != null) break;
            }
            if (car == null) { Say("FAIL home driveway: the street never came up (scene " + SceneManager.GetActiveScene().name + ")"); yield break; }
            var input = car.GetComponent<PlayerCarInput>();
            if (input != null) { input.inputEnabled = false; input.enabled = false; }
            car.allowReverse = false;
            if (!string.IsNullOrEmpty(viewArg) && System.Enum.TryParse(viewArg, true, out ChaseCamera.View v)) ChaseCamera.PreviewView(v);
            for (float w0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - w0 < 5f;) { car.brakeInput = 1f; car.throttleInput = 0f; yield return null; }
            Say("HOME driveway: the car stands at " + car.transform.position.ToString("0.0") + ", hour " + RaceHandoff.TimeOfDayIndex);
            if (probe) yield return Probe("driveway");
        }
    }
}
