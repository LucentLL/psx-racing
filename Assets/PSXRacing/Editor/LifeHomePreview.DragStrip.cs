using System.IO;
using PSXRacing.LifeSim;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE DRAG STRIP'S PAGES (dragvisit-1226), measured and, with a card, pictured: its slip in the career's TRACK FILES (free, booked, with a
    /// best time, at night), its page on the web and its mark on the city map (DeskShots); the arcade's list, card and result; the time slip. Every
    /// text whole and over no other, every control inside and on the way of keys and pad, at 16:9, 4:3 and two phones.
    /// PSX_DRAGSTRIP=1. -executeMethod PSXRacing.EditorTools.LifeHomePreview.CaptureDragStrip (no -quit); PSX_DRAGPAGES_OUT = folder.
    /// </summary>
    public static partial class LifeHomePreview
    {
        public static void CaptureDragStrip()
        {
            string outDir = DeskShots.Env("PSX_DRAGPAGES_OUT", Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "dragpages"));
            Directory.CreateDirectory(outDir); int errors = 0; void Count(string s, string t, LogType k) { if (k != LogType.Log && k != LogType.Warning && s.StartsWith("[")) errors++; }
            System.Environment.SetEnvironmentVariable("PSX_DESKSHOTS_OUT", Path.Combine(outDir, "desk")); System.Environment.SetEnvironmentVariable("PSX_DESKSHOTS_ONLY", "strip,=map"); System.Environment.SetEnvironmentVariable("PSX_DESKSHOTS_SIZES", "crt2572,crttablet,crtphone,wide1080,phone,tablet");
            System.Environment.SetEnvironmentVariable("PSX_DESKSHOTS_MOST", "crt2572"); DeskShots.stay = true; DeskShots.Run(); int desk = DeskShots.faults;
            var was = Edition.Simulated; Edition.Simulate(EditionKind.All); clipCount = 0; Application.logMessageReceived += Count; string key = "psx.arcade.best." + TrackCatalog.StripId, keyCar = "psx.arcade.bestcar." + TrackCatalog.StripId;
            bool had = PlayerPrefs.HasKey(key); float best = PlayerPrefs.GetFloat(key, 0f); string bestCar = PlayerPrefs.GetString(keyCar, "");
            try
            {
                bool on = DragVisit.InMenu; if (!on) { errors++; Debug.LogError("[DragPages] the strip is not on offer: is PSX_DRAGSTRIP=1 set and Charlotte in the build's scenes?"); }
                Shoot(outDir, "arcade_courses", arcadePage: "courses:race", sizes: EditionSizes);
                // (the page asked for is the page shown: its two ways in are there)
                void Ways(LifeHomeScreen s, string where) { foreach (string n in new[] { "Btn_start", "Btn_start_tree", "Btn_car", "Btn_options" }) if (GameObject.Find(n) == null) Debug.LogError("[DragPages] " + where + ": no " + n); }
                PlayerPrefs.DeleteKey(key); Shoot(outDir, "arcade_card_new", arcadePage: "course:" + TrackCatalog.StripId + ":race", mustFit: true, sizes: EditionSizes, probe: Ways);
                ArcadeMode.OfferBest(TrackCatalog.StripId, 14.862f, CarCatalog.Get(CityFrontEnd.DefaultCarId())?.name);
                Shoot(outDir, "arcade_card_best", arcadePage: "course:" + TrackCatalog.StripId + ":trial", mustFit: true, sizes: EditionSizes, probe: Ways);
                // (dragrain-1230) in the rain: no way in, and the door to the conditions
                var kept = new ConditionsPage.Kept("psx.arcade"); bool hadPicks = PlayerPrefs.HasKey("psx.arcade.conditions"); var picks = kept.Picks;
                kept.Picks = WeatherLayers.FromWord((int)Weather.Rain); Shoot(outDir, "arcade_card_rain", arcadePage: "course:" + TrackCatalog.StripId + ":race", mustFit: true, sizes: EditionSizes, probe: (s, where) => { if (GameObject.Find("Btn_start_closed") == null || GameObject.Find("Btn_start") != null || GameObject.Find("Btn_start_tree") != null) Debug.LogError("[DragPages] " + where + ": the strip is not shut in the rain"); });
                kept.Picks = picks; if (!hadPicks) PlayerPrefs.DeleteKey("psx.arcade.conditions");
                Shoot(outDir, "arcade_card_uptown", arcadePage: "course:UptownLoop:race", sizes: EditionSizes);   // (an ordinary city course beside it)
                foreach (bool timed in new[] { true, false })
                    Shoot(outDir, timed ? "arcade_result" : "arcade_result_none", arcadePage: "result", sizes: EditionSizes, before: () =>
                    {
                        RaceHandoff.ClearAll(); RaceHandoff.FromLifeSim = true; RaceHandoff.FreeRoam = true; RaceHandoff.TrackIndex = TrackCatalog.IndexOf("Charlotte"); RaceHandoff.DragSeat = DragVisit.InLine;
                        RaceHandoff.ResultReady = true; RaceHandoff.MetersDriven = 2600f; RaceHandoff.RaceTimeSeconds = 300f; if (timed) { RaceHandoff.DragBestEt = 14.862f; RaceHandoff.DragBest = "14.862 AT 93.3 MPH"; }
                    });
                foreach (bool visit in new[] { true, false }) DebugBenchPreview.ShootSlip(outDir, visit ? "slip_visit" : "slip_roam", visit, EditionSizes);
            }
            catch (System.Exception e) { errors++; Debug.LogError("[DragPages] threw " + e); }
            finally
            {
                if (had) { PlayerPrefs.SetFloat(key, best); PlayerPrefs.SetString(keyCar, bestCar); } else { PlayerPrefs.DeleteKey(key); PlayerPrefs.DeleteKey(keyCar); }
                Application.logMessageReceived -= Count; ArcadeMode.Simulate(false); ArcadeFrontEnd.PendingPage = null; Edition.Simulate(was); RaceHandoff.ClearAll(); MenuKit.ScreenSizeOverride = Vector2.zero;
            }
            string end = "[DragPages] " + (desk + errors + clipCount == 0 ? "PASS" : "FAIL") + ": the computer's pages " + desk + " faults, arcade and slip " + errors + " errors, " + clipCount + " cut or covered texts";
            Debug.Log(end); File.WriteAllText(Path.Combine(outDir, "pages.txt"), end + "\n"); EditorApplication.Exit(desk + errors + clipCount == 0 ? 0 : 1);
        }
    }
}
