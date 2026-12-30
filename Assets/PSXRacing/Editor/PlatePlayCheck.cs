using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using PSXRacing.LifeSim;
using PSXRacing.OnFoot;
using PSXRacing.Town;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ONE CAR, ONE NUMBER (owner, 2026-12-30, slide 10: "It seems like every time I drive my car it randomly has a new license plate
    /// number"). Played: his AE86 in the garage, on the street, on the street again after another load, in a race, in that race's
    /// replay, and on the tape of it after he has taken another car. Everywhere the number of its record, and a picture of each.
    /// PSXRacing.EditorTools.PlatePlayCheck.Run -> PSXRacing_plate_check.txt, Screenshots/plate151. Needs a device that draws and
    /// the Town and one stage in the list of scenes (PSX_PLATE_STAGE: which one).
    /// PSX_PLATE_ONLY: some of garage, town, race, delivery, meet, strip, comma between; without it the first three.
    /// The strip is in the city: PSX_WLSHOTS_TILES = a bake of its tiles that is there already.
    /// </summary>
    public static class PlatePlayCheck
    {
        internal static StringBuilder log;
        internal static int failures;
        internal static string Root => Path.GetDirectoryName(Application.dataPath);
        /// <summary>The parts of the check that run.</summary>
        internal static bool Wants(string part) => System.Array.IndexOf((System.Environment.GetEnvironmentVariable("PSX_PLATE_ONLY") ?? "garage,town,race").Split(','), part) >= 0;
        internal static string Shots => Path.Combine(Root, "Screenshots", "plate151");

        public static void Run()
        {
            log = new StringBuilder();
            failures = 0;
            Directory.CreateDirectory(Shots);
            var scenes = EditorBuildSettings.scenes;
            if (TownLayout.HomeSceneIndex <= 0 || Stage() < 0) { Check(false, "the Town and a stage are in the list"); Finish(); EditorApplication.Exit(1); return; }
            LifeSimManager.UseScratchSave("PlatePlayCheck");
            LifeSimManager.StartNewGame("Plate Check", 24, LifeRules.DefaultJobIndex);
            var S = LifeSimManager.State;
            S.day = 160; S.slotIndex = 2; S.money = 9000; S.health = 100f; S.jobFrom = Duty.Ord(400, 0);
            S.cars.Clear();
            foreach (var spec in new[] { CarCatalog.All.First(c => c.name.Contains("SPRINTER TRUENO") && c.name.Contains("AE86")), CarCatalog.All.First(c => c.name.Contains("SILVIA") && !c.IsRaceCar && CarShell.DefFor(c) != null) })
            {
                var car = CarMarket.MakeOwnedCar(S, spec, 90, 60000f, spec.price);
                if (!S.cars.Contains(car)) S.cars.Add(car);
                car.id = "plate_check_" + S.cars.IndexOf(car);   // (a career's ids are random, and the number comes from the id: the same car in every run of this check)
                car.plate = "";
                car.faults.Clear();
                car.fuel = 95f; car.tires = car.engine = car.coolant = 90f;
            }
            S.activeCar = S.cars[0].id;
            Duty.lastNotice = null;
            LifeSimManager.Save();
            RaceHandoff.ClearAll();
            string bake = System.Environment.GetEnvironmentVariable("PSX_WLSHOTS_TILES");
            if (Wants("strip") && !string.IsNullOrEmpty(bake) && City.CityTileCache.Manifest.Load(bake) is City.CityTileCache.Manifest m)
            {
                System.Environment.SetEnvironmentVariable("PSX_TILECACHE_DIR", bake);   // (as PhoneFootPlayCheck's visit: building the tiles here takes minutes)
                City.CityTileCache.EditorFingerprint = () => m.fingerprint;
                log.AppendLine("  note the city's tiles from " + bake + ": " + m.tiles.Count);
            }
            LifeHomeScreen.PendingTab = "garagewalk";
            EditorSceneManager.OpenScene(scenes[0].path);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }

        /// <summary>A small stage that is in the list, in the catalog.</summary>
        internal static int Venue() => TrackCatalog.TryIndexOf(System.Environment.GetEnvironmentVariable("PSX_PLATE_STAGE") ?? "", out int i) ? i : TrackCatalog.CheckVenue;
        internal static int Stage() => TrackCatalog.SceneIndex(Venue());

        static void OnState(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            var go = new GameObject("PlateCheckRunner");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<PlateCheckRunner>();
        }

        internal static void Check(bool ok, string what, object got = null)
        {
            if (!ok) failures++;
            string line = "  " + (ok ? "ok   " : "FAIL ") + what + (got != null ? "  [" + got + "]" : "");
            log.AppendLine(line);
            Debug.Log("[plate]" + line);
        }

        internal static void Finish()
        {
            log.AppendLine(failures == 0 ? "ONE CAR, ONE NUMBER." : failures + " FAILURE(S).");
            File.WriteAllText(Path.Combine(Root, "PSXRacing_plate_check.txt"), log.ToString());
            Debug.Log(log.ToString());
        }
    }

    public class PlateCheckRunner : MonoBehaviour
    {
        const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;
        static void Check(bool ok, string what, object got = null) => PlatePlayCheck.Check(ok, what, got);
        static LifeState S => LifeSimManager.State;
        OwnedCar ae86;
        string own;
        float stopAt;

        static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }
        static IEnumerator Until(System.Func<bool> ok, float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!ok() && Time.realtimeSinceStartup < end) yield return null;
            yield return Frames(3);
        }

        void Update() { if (stopAt > 0f && Time.realtimeSinceStartup > stopAt) { Check(false, "finished in time"); Done(); } }

        void Done()
        {
            stopAt = 0f;
            Tapes.DirOverride = null;
            RaceHandoff.ClearAll();
            PlatePlayCheck.Finish();
            LifeSimManager.UseCareerSave();
            EditorApplication.Exit(PlatePlayCheck.failures == 0 ? 0 : 1);
        }

        /// <summary>The plate his car wears here (its lights', or a parked shell's), read off the car.</summary>
        static string Worn(out Renderer face)
        {
            face = null;
            foreach (var p in FindObjectsByType<ParkedPlate>()) if (p.Shown != "") { face = p.Face; if (Car(p) == S.cars[0]) return p.Shown; }
            foreach (var l in FindObjectsByType<CarLights>())
            {
                if (!(bool)typeof(CarLights).GetMethod("IsPlayerCar", Any).Invoke(l, null)) continue;
                var r = (Renderer)typeof(CarLights).GetField("plateFace", Any).GetValue(l);
                if (r == null || !r.enabled) continue;
                face = r;
                return (string)typeof(CarLights).GetField("plateShownText", Any).GetValue(l);
            }
            return "none";
        }
        static OwnedCar Car(ParkedPlate p) => (OwnedCar)typeof(ParkedPlate).GetField("car", Any).GetValue(p);

        IEnumerator Look(string where, string picture)
        {
            yield return Frames(10);
            string worn = Worn(out var face);
            Check(worn == own, where + ": the number of its record", worn + ", the record's " + own);
            if (face == null) yield break;
            var eye = new GameObject("PlateEye").AddComponent<Camera>();
            var main = Camera.main;
            if (main != null) eye.CopyFrom(main);
            eye.enabled = false; eye.targetTexture = null; eye.rect = new Rect(0f, 0f, 1f, 1f); eye.nearClipPlane = 0.05f; eye.fieldOfView = 40f;
            if (eye.cullingMask == 0) eye.cullingMask = ~0;
            var t = face.transform;
            // (from behind him, where nothing stands between)
            Vector3 back = -t.forward, at = Vector3.zero;
            foreach (var (far, side) in new[] { (3.1f, 0.9f), (3.1f, -0.9f), (2.3f, 0.7f), (2.3f, -0.7f), (1.6f, 0.3f) })
            {
                at = t.position + back * far + Vector3.up * 0.55f + t.right * side;
                if (!Physics.CheckSphere(at, 0.3f, ~0, QueryTriggerInteraction.Ignore) && !Physics.Linecast(at, t.position + back * 0.35f, ~0, QueryTriggerInteraction.Ignore)) break;
            }
            eye.transform.SetPositionAndRotation(at, Quaternion.LookRotation(t.position + Vector3.up * 0.12f - at, Vector3.up));
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
            eye.targetTexture = rt;
            eye.Render(); eye.Render();
            var was = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
            RenderTexture.active = was;
            File.WriteAllBytes(Path.Combine(PlatePlayCheck.Shots, picture + ".png"), tex.EncodeToPNG());
            Destroy(tex); Destroy(eye.gameObject); rt.Release(); Destroy(rt);
        }

        /// <summary>A drive as the menu asks for it, in the AE86.</summary>
        void Ask(int hour)
        {
            RaceHandoff.ClearAll();
            LifeHomeScreen.FillCarRequestFor(S);
            RaceHandoff.FromLifeSim = true; RaceHandoff.CarId = ae86.id; RaceHandoff.CarSpecId = ae86.specId;
            RaceHandoff.TimeOfDayIndex = hour; RaceHandoff.StartFuelPct = 90f;
        }

        static IEnumerator InTown()
        {
            yield return Frames(3);
            yield return Until(() => FindFirstObjectByType<TownWorld>() != null && FindFirstObjectByType<TownWorld>().player != null && HomeArrival.Settled, 240f);
            yield return Frames(30);
        }

        static IEnumerator IntoTheCar()
        {
            if (!ForecourtMode.OnFoot) yield break;
            var mode = ForecourtMode.Instance;
            mode.StartCoroutine((IEnumerator)typeof(ForecourtMode).GetMethod("GetIn", Any).Invoke(mode, null));
            yield return Until(() => !ForecourtMode.OnFoot, 40f);
            yield return Frames(20);
        }

        static bool PressButton(string name)
        {
            var b = FindObjectsByType<UnityEngine.UI.Button>().FirstOrDefault(x => x.name == name && x.interactable);
            if (b == null) return false;
            b.onClick.Invoke();
            return true;
        }

        /// <summary>A shift: the first order off the computer, onto the seat, down the street.</summary>
        IEnumerator Delivery()
        {
            S.jobFrom = 0;
            for (int d = S.day; d < S.day + 9 && !WorkSchedule.CanClockOn(S); d++) { S.day = d; for (S.slotIndex = 0; S.slotIndex < LifeRules.SlotCount - 1 && !WorkSchedule.CanClockOn(S);) S.slotIndex++; }
            Ask(TimeOfDay.Noon);
            PizzaRun.GoingToWork = PizzaRun.SpawnAtShop = true;
            RaceHandoff.FreeRoam = true;
            SceneManager.LoadScene(TrackCatalog.TownSceneIndex);
            yield return InTown();
            yield return Until(() => PizzaRun.Waiting != null && FindObjectsByType<UnityEngine.UI.Button>().Any(b => b.name == "Btn_shop_take"), 60f);
            Check(PressButton("Btn_shop_take") && PizzaRun.Carrying, "the first order is his", PizzaRun.DropName);
            yield return Frames(6);
            PressButton("Btn_shop_go");
            yield return Until(() => ShopScreen.Up == null, 20f);
            yield return IntoTheCar();
            yield return new WaitForSeconds(1.5f);
            Check(PizzaRun.Carrying && !ForecourtMode.OnFoot, "he is out with the boxes on the seat");
            yield return Look("on a delivery", "7_delivery");
            PizzaRun.ClearAll(); PizzaRun.EndShift(); PizzaRun.GoingToWork = PizzaRun.SpawnAtShop = false;
        }

        /// <summary>The lot on a meet night: parked in a free place among them.</summary>
        IEnumerator Meet()
        {
            S.day = CarMeets.NextMeetDay(S.day); S.slotIndex = CarMeets.MeetSlot;
            Ask(TimeOfDay.Night);
            RaceHandoff.FreeRoam = true;
            SceneManager.LoadScene(TownLayout.HomeSceneIndex);
            yield return InTown();
            yield return IntoTheCar();
            var town = FindFirstObjectByType<TownWorld>();
            Transform free = null;
            for (int pass = 0; pass < 2 && free == null; pass++)   // (a full night: any free place, then)
            foreach (var t in town.meetSpots)
            {
                if (t == null || Physics.CheckBox(t.position + Vector3.up * 0.9f, new Vector3(0.8f, 0.3f, 1.8f), t.rotation, ~0, QueryTriggerInteraction.Ignore)) continue;
                if (pass == 0 && Physics.CheckBox(t.position - t.forward * 4.2f + Vector3.up * 0.9f, new Vector3(1.4f, 0.3f, 1.8f), t.rotation, ~0, QueryTriggerInteraction.Ignore)) continue;   // (nobody right behind)
                // (beside somebody, so the picture shows where he is)
                if (free == null || Physics.OverlapSphere(t.position + Vector3.up * 0.9f, 4f, ~0, QueryTriggerInteraction.Ignore).Length > Physics.OverlapSphere(free.position + Vector3.up * 0.9f, 4f, ~0, QueryTriggerInteraction.Ignore).Length) free = t;
            }
            Check(free != null, "a free place in the lot", town.meetSpots.Length + " places");
            if (free == null) yield break;
            // (in past the sign, as he comes: that is where the lot takes note of him)
            town.player.TeleportTo(town.meetSign.position + town.meetSign.forward * 6f + Vector3.up * 0.3f, free.rotation);
            yield return Until(() => CarMeets.ArrivedTonight(S), 6f);
            town.player.TeleportTo(free.position + Vector3.up * 0.3f, free.rotation);
            yield return new WaitForSeconds(2.5f);
            Check(CarMeets.OnNow(S) && CarMeets.ArrivedTonight(S), "he is at the meet", LifeRules.LogDate(S.day));
            yield return Look("at a meet", "8_meet");
        }

        /// <summary>The drag strip from the menu, in a lane at the tree.</summary>
        IEnumerator Strip()
        {
            Check(DragVisit.InMenu, "the strip is in the menu");
            if (!TrackCatalog.TryIndexOfShipped("Charlotte", out int roam)) { Check(false, "the city is in the list"); yield break; }
            S.slotIndex = 2;
            Ask(TimeOfDay.Noon);
            RaceHandoff.FreeRoam = true; RaceHandoff.TrackIndex = roam;
            DragVisit.Ask(DragVisit.AtTree, false);
            SceneManager.LoadScene(TrackCatalog.SceneIndex(roam));
            yield return Frames(3);
            CarController car = null;
            yield return Until(() => DragStrip.Open && (car = FindObjectsByType<CarLights>().Where(l => (bool)typeof(CarLights).GetMethod("IsPlayerCar", Any).Invoke(l, null)).Select(l => l.GetComponentInParent<CarController>()).FirstOrDefault(c => c != null)) != null && DragStrip.NameAt(car) != null, 900f);
            Check(car != null && DragStrip.Open && DragStrip.NameAt(car) != null, "his car stands at the strip", car != null ? DragStrip.NameAt(car) : "no car");
            yield return new WaitForSeconds(6f);
            yield return Look("at the drag strip", "9_strip");
        }

        IEnumerator Start()
        {
            stopAt = Time.realtimeSinceStartup + 2400f;
            ae86 = S.cars[0];
            own = PlateLamps.PlateOf(ae86);
            PlatePlayCheck.log.AppendLine("  " + ae86.displayName + ", its record says " + own);

            // ---- the garage ----
            yield return Until(() => ForecourtMode.OnFoot && HomeArrival.Settled, 240f);
            yield return Frames(30);
            if (PlatePlayCheck.Wants("garage"))
            {
                yield return Look("in the garage, on foot", "1_garage");
                var parked = FindObjectsByType<ParkedPlate>();
                Check(parked.Length == S.cars.Count - 1 && parked.All(p => p.Shown == PlateLamps.PlateOf(Car(p))), "every parked car of his has its own number", string.Join(", ", parked.Select(p => Car(p).displayName + " " + p.Shown)));
            }
            if (PlatePlayCheck.Wants("delivery")) yield return Delivery();
            if (PlatePlayCheck.Wants("meet")) yield return Meet();
            if (PlatePlayCheck.Wants("strip")) yield return Strip();

            // ---- the street, twice ----
            for (int i = 0; i < 2 && PlatePlayCheck.Wants("town"); i++)
            {
                Ask(TimeOfDay.Noon);
                SceneManager.LoadScene(TownLayout.HomeSceneIndex);
                yield return InTown();
                yield return IntoTheCar();
                yield return Look(i == 0 ? "on the street, in the car" : "on the street, the next time", i == 0 ? "2_town" : "3_town_again");
            }

            // ---- a race ----
            if (!PlatePlayCheck.Wants("race")) { Done(); yield break; }
            Ask(TimeOfDay.Noon);
            RaceHandoff.TrackIndex = PlatePlayCheck.Venue(); RaceHandoff.TrafficLevel = 0;
            SceneManager.LoadScene(PlatePlayCheck.Stage());
            yield return Frames(3);
            yield return Until(() => RaceManager.Instance != null && RaceManager.Instance.playerCar != null && RaceManager.Instance.State == RaceManager.RaceState.Racing, 400f);
            var rm = RaceManager.Instance; var rp = RaceReplay.Instance;
            Check(rm != null && rp != null && rm.State == RaceManager.RaceState.Racing, "a race runs", rm != null ? rm.State : (object)"none");
            if (rm == null || rp == null) { Done(); yield break; }
            yield return Look("in a race", "4_race");
            var others = rm.allCars.Where(c => c != null && c != rm.playerCar).Select(c => (string)typeof(CarLights).GetField("plateShownText", Any).GetValue(c.GetComponentInChildren<CarLights>(true))).ToList();
            Check(others.Count > 0 && !others.Contains(own), "no other car in the race has it", string.Join(", ", others));
            for (int i = 0; i < 260; i++) yield return new WaitForFixedUpdate();

            // ---- its replay, and its tape with another car in the garage's place ----
            rp.Begin();
            Check(RaceReplay.Playing, "the replay runs", rp.Duration.ToString("0.0") + " s");
            yield return Look("in the replay", "5_replay");
            string folder = Path.Combine(PlatePlayCheck.Root, "TapeCheck", "PlateTapes");
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);
            Tapes.DirOverride = folder;
            var h = Tapes.SaveFromReplay(rp, rm, out string why);
            Check(h != null && h.plate == own, "the tape knows its number", h != null ? h.plate : why);
            rp.End();
            yield return Frames(10);
            if (h == null) { Done(); yield break; }
            S.activeCar = S.cars[1].id;
            Check(TapePlayback.Play(h, out why), "the tape goes in, he drives another car now", why);
            yield return Until(() => TapePlayback.Active && RaceReplay.Playing, 400f);
            yield return Look("on the tape", "6_tape");
            Done();
        }
    }
}
