using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using PSXRacing.LifeSim;
using PSXRacing.Town;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// The pages of GO AND SEE IT as a phone, a 4:3 and a 16:9 screen lay them out: the paper, the advert at every address, the talk in each of its
    /// states, under the car. Sums, not play mode and no picture: the same judge as PSX_VISIT_TOUCH=1 has (big enough for a finger, on the screen,
    /// nothing over anything, no word cut, no scrolling). What is drawn over the street (GET OUT, on foot, the test drive) only play mode has.
    /// -executeMethod PSXRacing.EditorTools.VisitPageSizes.Run -quit; writes PSXRacing_visit_page_sizes.txt (PSX_VISIT_OUT: there).
    /// </summary>
    public static class VisitPageSizes
    {
        const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
        static readonly StringBuilder log = new StringBuilder(); static int fails;
        static void Line(string s) { log.AppendLine(s); Debug.Log("[VisitSizes] " + s); }

        sealed class Nobody : ISpotHost
        {
            public string closed;
            public void Close(string to) => closed = to;
            public void TestDrive(Viewing v) { }
            public void Say(string line) { }
        }

        static void Set(LifeHomeScreen m, string name, object to) => typeof(LifeHomeScreen).GetField(name, Any).SetValue(m, to);
        static void Call(LifeHomeScreen m, string name) => typeof(LifeHomeScreen).GetMethod(name, Any, null, Type.EmptyTypes, null).Invoke(m, null);

        /// <summary>One page on the three screens. <paramref name="at"/> null: the house's menu; else the page over the street, for this car.</summary>
        static void Page(string name, string tab, Viewing at, string press = null, params (string field, object to)[] set)
        {
            foreach (var (w, h) in new[] { (2400, 1080), (1440, 1080), (1920, 1080) })
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                MenuKit.ScreenSizeOverride = new Vector2(w, h);
                var eye = new GameObject("MeasureCamera"); eye.transform.position = new Vector3(0f, -3000f, 0f);
                var own = eye.AddComponent<Camera>(); own.enabled = false; own.nearClipPlane = 0.1f; own.farClipPlane = 5f; own.fieldOfView = 60f;
                var glass = new RenderTexture(w, h, 24); own.targetTexture = glass; own.aspect = w / (float)h;
                try
                {
                    var host = new Nobody(); LifeHomeScreen m;
                    if (at != null)
                    {
                        LifeSimManager.State.activeViewing = at.key;
                        m = LifeHomeScreen.AtSpot(host, null, 500, tab, at.car.id, null);
                        foreach (var f in set) Set(m, f.field, f.to);
                        if (set.Length > 0) Call(m, "Rebuild");
                    }
                    else
                    {
                        m = new GameObject("LifeHome").AddComponent<LifeHomeScreen>(); Set(m, "tab", tab);
                        foreach (var f in set) Set(m, f.field, f.to);
                        Call(m, "Start");
                    }
                    var on = UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).Where(c => c.isRootCanvas && c.enabled && c.GetComponent<CanvasScaler>() != null).ToList();
                    void Lay()
                    {
                        foreach (var c in on)
                        {
                            var s = c.GetComponent<CanvasScaler>(); float k = PhoneFootCheckRunner.ScaleOf(s, w, h);
                            c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = own; c.planeDistance = 1f;
                            s.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize; if (!Mathf.Approximately(s.scaleFactor, k)) s.scaleFactor = k;
                        }
                        Canvas.ForceUpdateCanvases();
                        foreach (var c in on) MenuKit.Resharpen(c);
                        Canvas.ForceUpdateCanvases();
                    }
                    Lay();
                    string no = "";
                    if (press != null)
                    {
                        var b = m.GetComponentsInChildren<Button>().FirstOrDefault(x => x.name == press);
                        if (b == null) no = "no " + press + " on the page";
                        else { b.onClick.Invoke(); Call(m, "Rebuild"); Lay(); }   // (laid out for this scale, as the game does it)
                    }
                    var bad = PhoneFootCheckRunner.Judge(on, own, w, h, true, out string say);
                    if (host.closed != null) no = "the page went away, to " + host.closed;
                    string here = (string)typeof(LifeHomeScreen).GetField("tab", Any).GetValue(m); if (press == null && here != tab) no = "another page came up: " + here;
                    bool ok = bad.Count == 0 && no == ""; if (!ok) fails++;
                    Line((ok ? "  ok    " : "  FAIL  ") + name + " at " + w + "x" + h + "  [" + (no != "" ? no + "; " : "") + say + "]");
                }
                catch (Exception e) { fails++; Line("  FAIL  " + name + " at " + w + "x" + h + "  [" + (e.InnerException ?? e) + "]"); }
                finally { MenuKit.ScreenSizeOverride = Vector2.zero; own.targetTexture = null; glass.Release(); UnityEngine.Object.DestroyImmediate(glass); }
            }
        }

        public static void Run()
        {
            log.Clear(); fails = 0;
            var editionWas = Edition.Simulated; bool menuWas = HomeMenu.On, visitWas = CityVisit.On;
            Edition.Simulate(EditionKind.All); HomeMenu.On = true; CityVisit.On = true;
            LifeSimManager.UseScratchSave("VisitPageSizes");   // (a new game is started and saved: under its own key)
            try { Pages(); }
            catch (Exception e) { fails++; Line("FAIL " + e); }
            finally { LifeSimManager.UseCareerSave(); CityVisit.On = visitWas; HomeMenu.On = menuWas; Edition.Simulate(editionWas); MenuKit.ScreenSizeOverride = Vector2.zero; }
            Line(fails == 0 ? "ALL PAGES FIT" : fails + " FAIL");
            string to = Environment.GetEnvironmentVariable("PSX_VISIT_OUT"); if (string.IsNullOrEmpty(to)) to = Path.GetDirectoryName(Application.dataPath);
            Directory.CreateDirectory(to);
            File.WriteAllText(Path.Combine(to, "PSXRacing_visit_page_sizes.txt"), log.ToString());
        }

        static void Pages()
        {
            LifeSimManager.StartNewGame("Page Check", 24, LifeRules.DefaultJobIndex);
            var s = LifeSimManager.State; s.day = 40; s.slotIndex = 2; s.money = 90000; s.health = 100f; s.jobFrom = Duty.Ord(400, 0);
            var mine = CarCatalog.All.First(c => !c.IsRaceCar && !c.IsRallyCar && c.origin == "jpn" && PSXRacing.OnFoot.CarShell.DefFor(c) != null && c.price < 25000);
            s.cars.Clear(); var own = CarMarket.MakeOwnedCar(s, mine, 85, 60000f, mine.price); if (!s.cars.Contains(own)) s.cars.Add(own);
            own.faults.Clear(); own.fuel = 95f; s.activeCar = own.id;
            CarMarket.RefreshListings(s); Duty.lastNotice = null; Places.lastHeard = null; LifeSimManager.Save();

            Page("the paper", "market", null, null, ("phoneDoor", "market"));
            // the longest name in the paper, at every address
            var ad = s.newspaper.OrderByDescending(l => (l.displayName ?? "").Length).First();
            for (int no = 1; no <= CitySpots.All.Length; no++) { ad.citySpot = no; Page("the advert, " + CitySpots.At(no).Address, "buy", null, null, ("buyTarget", ad)); }

            foreach (bool lot in new[] { false, true })
            {
                ad.citySpot = 1 + Array.FindIndex(CitySpots.All, p => p.IsLot == lot);
                string at = lot ? " (car park)" : " (house)";
                s.viewings.Clear();
                var v = Viewings.Open(s, ad, "paper"); v.inCity = true;
                v.car.faults.RemoveAll(f => f.id == "trans_slip" || f.id == FaultIds.UsedEngineWorn); if (v.car.fuel < 20f) v.car.fuel = 40f;
                Page("the talk, just arrived" + at, "viewing", v);
                Page("WALK AWAY, are you sure" + at, "viewing", v, "Btn_WALK_AWAY");
                Page("under the car" + at, "viewing", v, "Btn_VIEW_UNDER");
                var his = v.car.faults;
                v.car.faults = new List<CarFault> { new CarFault { id = "trans_slip", label = "Trans Slipping", hidden = true }, new CarFault { id = FaultIds.UsedEngineWorn, label = "Engine Replacement", hidden = true } };
                Page("the talk, the clutch is gone" + at, "viewing", v);
                v.car.faults = his;
                // looked over, driven, four things found and a price that came down
                foreach (var k in new[] { "valve_cover_gasket", "oil_leak", "timing_belt", "alignment" }) { var f = FaultCatalog.MakeById(k, "jpn"); if (f == null) continue; f.hidden = false; v.car.faults.Add(f); }
                Viewings.LookOver(s, v); v.driveAsked = true; v.driveRefused = false; v.testDrove = true; v.driveDay = s.day; v.leverage = 1; v.offerPrice = Mathf.RoundToInt(v.askPrice * 0.88f);
                Page("the talk after the drive" + at, "viewing", v);
                Page("WHAT DID YOU FEEL" + at, "viewing", v, null, ("viewFelt", v.key));
                Page("under the car, driven and found" + at, "viewing", v, "Btn_VIEW_UNDER");
            }
        }
    }
}
