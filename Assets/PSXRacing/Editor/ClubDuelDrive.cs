using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using PSXRacing.LifeSim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE BEST OF THREE, DRIVEN (clubs152): from the page before the race, by its own buttons, onto the road, to the flag, home, and through what the house
    /// says about it. Three careers with the same match, whose other two races stand one to one, so that his race decides it: PSX_DUEL=won,lost,quit
    /// (quit: out of the pause menu after 45 s). PSX_DUEL_ROAD (GillespieGap), PSX_DUEL_SCALE (3). In the lost and the quit race the car is thrown at the
    /// rail once, for what it brings home. PSX_DUEL_FROM=1: his race is the second or the third, picked by its button. PSX_DUEL_SHEET=file.png: the sheet at
    /// the finish as a picture, before black (the software renderer will do; nothing is drawn on the way).
    /// PSX_DUEL=ordinary: the same car on the same road in the day's own race, no club: what it wears there.
    ///   Unity -batchmode -nographics -projectPath P -executeMethod PSXRacing.EditorTools.ClubDuelDrive.Run   (no -quit)
    /// </summary>
    public static class ClubDuelDrive
    {
        internal static StringBuilder log; internal static int failures; static EditorBuildSettingsScene[] scenesWere;
        internal static string Env(string k, string d) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }
        internal static string Road => Env("PSX_DUEL_ROAD", "GillespieGap");
        static string Out => Env("PSX_DRAGPAGES_OUT", Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "clubduel"));

        public static void Run()
        {
            log = new StringBuilder(); failures = 0; LifeSimManager.UseScratchSave("clubduel"); LifeSimManager.StartNewGame("VINCE", 25, LifeRules.DefaultJobIndex); RaceHandoff.ClearAll();
            scenesWere = EditorBuildSettings.scenes; var all = new List<EditorBuildSettingsScene>(scenesWere); string road = "Assets/PSXRacing/Scenes/" + Road + ".unity";
            if (!all.Exists(s => s.path == road)) { all.Add(new EditorBuildSettingsScene(road, true)); EditorBuildSettings.scenes = all.ToArray(); }
            EditorSceneManager.OpenScene(all[0].path); EditorSettings.enterPlayModeOptionsEnabled = true; EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState; EditorApplication.EnterPlaymode();
        }
        static void OnState(PlayModeStateChange s) { if (s != PlayModeStateChange.EnteredPlayMode) return; EditorApplication.playModeStateChanged -= OnState; var go = new GameObject("ClubDuelRunner"); Object.DontDestroyOnLoad(go); go.AddComponent<ClubDuelRunner>(); }

        internal static void Say(string t) { log.AppendLine("  " + t); Debug.Log("[DUEL] " + t); Write(); }
        internal static void Check(bool ok, string what, object got = null) { if (!ok) failures++; Say((ok ? "ok   " : "FAIL ") + what + (got != null ? "  [" + got + "]" : "")); }
        static void Write() { Directory.CreateDirectory(Out); File.WriteAllText(Path.Combine(Out, "duel.txt"), log.ToString()); }
        internal static void Finish()
        {
            Say(failures == 0 ? "DUEL PASS" : "DUEL FAIL: " + failures); EditorBuildSettings.scenes = scenesWere; LifeSimManager.DeleteSave(); LifeSimManager.UseCareerSave(); EditorApplication.Exit(failures == 0 ? 0 : 1);
        }
    }

    public class ClubDuelRunner : MonoBehaviour
    {
        static void Say(string t) => ClubDuelDrive.Say(t);
        static void Check(bool ok, string what, object got = null) => ClubDuelDrive.Check(ok, what, got);
        const System.Reflection.BindingFlags Any = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static;
        int thrown; bool blind; Gamepad pad; ClubDef club; string other; int pick;

        void OnEnable() { Application.logMessageReceived += Heard; blind = SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null || ClubDuelDrive.Env("PSX_DUEL_SHEET", "").Length > 0; }
        void OnDisable() => Application.logMessageReceived -= Heard;
        void Heard(string what, string stack, LogType type) { if (type == LogType.Exception && thrown++ < 5) Say("thrown: " + what + " " + (stack ?? "").Split('\n')[0]); }
        void Update() => LateUpdate();
        void LateUpdate() { if (!blind) return; foreach (var c in Camera.allCameras) if (c != null) c.enabled = false; foreach (var r in FindObjectsByType<CarReflections>()) if (r != null) r.enabled = false; }

        IEnumerator Start()
        {
            if (blind) { QualitySettings.vSyncCount = 0; Application.targetFrameRate = 60; }
            pad = InputSystem.AddDevice<Gamepad>(); for (int i = 0; i < 10; i++) yield return null;
            foreach (var how in ClubDuelDrive.Env("PSX_DUEL", "won,lost,quit").Split(','))
            {
                IEnumerator body = how == "ordinary" ? Ordinary() : One(how); while (true) { object cur = null; bool more; try { more = body.MoveNext(); if (more) cur = body.Current; } catch (System.Exception e) { more = false; Check(false, "THREW: " + e.Message); Debug.LogException(e); } if (!more) break; yield return cur; }
                Time.timeScale = 1f;
            }
            Check(thrown == 0, "nothing thrown", thrown); InputSystem.RemoveDevice(pad); ClubDuelDrive.Finish();
        }

        // ---- the house ----
        static LifeHomeScreen Home => FindFirstObjectByType<LifeHomeScreen>();
        static T Field<T>(object o, string f) => (T)typeof(LifeHomeScreen).GetField(f, Any).GetValue(o);
        static string Words() => string.Join(" | ", FindObjectsByType<Text>(FindObjectsSortMode.None).Where(t => t.isActiveAndEnabled && t.text.Trim().Length > 0).OrderByDescending(t => Mathf.Round(t.transform.position.y / 6f)).ThenBy(t => t.transform.position.x).Select(t => t.text.Replace("\n", " / ")));
        static Button Find(string name, string label = null) => FindObjectsByType<Button>(FindObjectsSortMode.None).FirstOrDefault(b => b.isActiveAndEnabled && b.IsInteractable() && (name == null || b.name == name) && (label == null || b.GetComponentsInChildren<Text>().Any(t => t.text.Contains(label))));
        static bool Press(string name, string label = null)
        {
            var b = Find(name, label); Check(b != null, "the button is there: " + (name ?? label)); if (b == null) return false;
            ExecuteEvents.Execute(b.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler); return true;
        }
        IEnumerator AtHome() { float t = Time.realtimeSinceStartup; while (Time.realtimeSinceStartup - t < 240f && (SceneManager.GetActiveScene().name != "LifeHome" || Home == null)) yield return null; for (int i = 0; i < 25; i++) yield return null; Check(Home != null, "he is home", SceneManager.GetActiveScene().name); }

        ClubMatch Career(bool attack)
        {
            club = Clubs.ById("american"); LifeSimManager.UseScratchSave("clubduel"); LifeSimManager.StartNewGame("VINCE", 25, LifeRules.DefaultJobIndex); var s = LifeSimManager.State;
            CarSpec spec = null; foreach (var x in CarCatalog.All) if (spec == null && x != null && club.Fits(x) && !x.IsRaceCar && x.modelYear < 1999 && CarSpec.ToHp(x.hp) > 280) spec = x;
            s.cars.Clear(); var car = CarMarket.MakeOwnedCar(s, spec, 95, 1000f, spec.price); car.fuel = 95f; s.activeCar = car.id; s.money = 5000; s.playerJob = ""; s.clubs.Clear();
            s.clubs.Add(new ClubStanding { id = club.id, member = true }); var bo = Clubs.Board(s, club); var me = bo[bo.Count - 1]; bo.RemoveAt(bo.Count - 1); bo.Insert(5, me);
            s.day = 12; s.dutyFrom = Duty.Ord(12, 0); s.clubRoads.Clear(); s.clubMatches.Clear(); Clubs.EnsureRoads(s); var m = Clubs.MatchOf(s, club, 17);
            int track = TrackCatalog.TryIndexOf(ClubDuelDrive.Road, out int k) ? k : -1; var hold = Clubs.HoldOf(s, Clubs.RoadOf(TrackCatalog.At(track)));
            m.road = hold.road; m.form = Clubs.FormOn(track); m.rows.Clear();
            // the same match for all: the other club and the race of his in which the two others stand one to one
            if (other == null)
                foreach (var o in Clubs.All) for (int p = int.Parse(ClubDuelDrive.Env("PSX_DUEL_FROM", "0")); p < 3 && other == null; p++)
                    {
                        if (o == club || o.elite) continue; m.other = o.id; m.pick = p; var rows = Clubs.Outcome(s, m, 1, null); if (rows.Count != 3) continue;
                        if (rows.Where(r => r.a != Blacklist.PlayerKey).Sum(r => r.points) == 0) { other = o.id; pick = p; }
                    }
            Check(other != null, "a match whose two other races stand one to one"); m.other = other ?? "euro"; m.pick = 0;
            hold.club = m.holder = attack ? m.other : club.id; s.day = 17; s.slotIndex = club.raceSlot; s.dutyFrom = Duty.Ord(17, club.raceSlot); Duty.lastNotice = null; LifeSimManager.Save(); return m;
        }

        static void Sheet()
        {
            string f = ClubDuelDrive.Env("PSX_DUEL_SHEET", ""); if (f.Length == 0 || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            const int W = 1920, H = 1080; var cam = new GameObject("SheetEye").AddComponent<Camera>(); cam.transform.position = Vector3.down * 5000f; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.10f, 0.11f, 0.13f); cam.farClipPlane = 3f; var rt = new RenderTexture(W, H, 24); cam.targetTexture = rt;
            var moved = FindObjectsByType<Canvas>(FindObjectsSortMode.None).Where(c => c.isRootCanvas && c.isActiveAndEnabled && c.renderMode != RenderMode.WorldSpace).ToList(); var had = moved.ToDictionary(c => c, c => (c.renderMode, c.worldCamera, c.planeDistance)); Say("canvases: " + string.Join(", ", moved.Select(c => c.name + " " + c.sortingOrder)));
            // (the one that shows the game's own picture, black here, lies over the rest)
            var game = moved.Where(c => c.GetComponentsInChildren<RawImage>().Any(r => r.texture is RenderTexture && r.rectTransform.rect.width * r.canvas.scaleFactor > Screen.width * 0.6f)).ToList(); foreach (var c in game) { moved.Remove(c); c.enabled = false; }
            foreach (var c in moved) { c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = cam; c.planeDistance = 1f; }
            Canvas.ForceUpdateCanvases(); cam.Render(); var was = RenderTexture.active; RenderTexture.active = rt; var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply(); RenderTexture.active = was;
            foreach (var c in moved) { c.planeDistance = had[c].planeDistance; c.worldCamera = had[c].worldCamera; c.renderMode = had[c].renderMode; } foreach (var c in game) c.enabled = true; File.WriteAllBytes(f, tex.EncodeToPNG()); Destroy(tex); cam.targetTexture = null; Destroy(cam.gameObject); rt.Release(); Say("picture " + f);
        }

        static string Car(OwnedCar c) => string.Join(", ", typeof(OwnedCar).GetFields(Any).Where(f => !f.IsStatic && (f.FieldType == typeof(float) || f.FieldType == typeof(int) || f.FieldType == typeof(bool) || typeof(IList).IsAssignableFrom(f.FieldType)))
            .Select(f => f.Name + "=" + (f.GetValue(c) is IList l ? l.Count + " of them" : f.GetValue(c) is float v ? v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) : f.GetValue(c)))).Replace("True", "yes").Replace("False", "no");
        static string Changed(string a, string b) { var was = a.Split(new[] { ", " }, 0); return string.Join(", ", b.Split(new[] { ", " }, 0).Where((x, i) => i < was.Length && x != was[i]).Select(x => was.First(w => w.StartsWith(x.Split('=')[0] + "=")) + " -> " + x.Split('=')[1])); }

        IEnumerator Ordinary()
        {
            Say("==== ORDINARY ===="); Career(true); var s = LifeSimManager.State; s.clubs.Clear(); s.clubMatches.Clear(); TrackCatalog.TryIndexOf(ClubDuelDrive.Road, out int track); s.trackIndex = track; LifeSimManager.Save(); RaceHandoff.ClearAll(); SceneManager.LoadScene(0); yield return null; yield return AtHome();
            s = LifeSimManager.State; typeof(LifeHomeScreen).GetField("tab", Any).SetValue(Home, "prerace"); typeof(LifeHomeScreen).GetMethod("Rebuild", Any, null, System.Type.EmptyTypes, null).Invoke(Home, null); yield return null; yield return null; Say("the page before: " + Words());
            string car0 = Car(s.ActiveCar); Press(null, "GO TO RACE"); for (int i = 0; i < 5; i++) yield return null; if (Find(null, "RACE ANYWAY") != null) Press(null, "RACE ANYWAY");
            float t0 = Time.realtimeSinceStartup; while (Time.realtimeSinceStartup - t0 < 300f && (RaceManager.Instance == null || RaceManager.Instance.playerCar == null || SceneManager.GetActiveScene().name != ClubDuelDrive.Road)) yield return null;
            var rm = RaceManager.Instance; Check(rm != null && rm.playerCar != null && !RaceHandoff.ClubRace, "an ordinary race stands", SceneManager.GetActiveScene().name + ", debug " + s.debugMode); if (rm == null || rm.playerCar == null) yield break; yield return null; yield return null;
            var car = rm.playerCar; var input = car.GetComponent<PlayerCarInput>(); if (input != null) { input.inputEnabled = false; input.enabled = false; } var auto = car.gameObject.AddComponent<AIDriver>(); auto.path = rm.path; auto.skill = 1f; car.allowReverse = false;
            Time.timeScale = 3f; Time.maximumDeltaTime = 0.3f; if (blind) Application.targetFrameRate = 180; t0 = Time.realtimeSinceStartup; while (rm.State != RaceManager.RaceState.Racing && Time.realtimeSinceStartup - t0 < 90f) yield return null; float g0 = Time.time;
            while (rm.State == RaceManager.RaceState.Racing && Time.time - g0 < 900f && Time.realtimeSinceStartup - t0 < 900f) yield return new WaitForFixedUpdate(); Time.timeScale = 1f; if (blind) Application.targetFrameRate = 60;
            Check(rm.State == RaceManager.RaceState.Finished, "at the flag", $"place {RaceHandoff.FinishPos} of {rm.allCars.Count} after {Time.time - g0:0} s, {RaceHandoff.MetersDriven / 1609.34f:0.00} miles"); yield return new WaitForSecondsRealtime(1f); SceneManager.LoadScene(0); yield return null; yield return AtHome();
            s = LifeSimManager.State; Say("the car: " + Changed(car0, Car(s.ActiveCar)));
        }

        IEnumerator One(string how)
        {
            bool attack = how != "lost"; Say("==== " + how.ToUpperInvariant() + " ===="); var m = Career(attack); int day = m.day; RaceHandoff.ClearAll(); SceneManager.LoadScene(0); yield return null; yield return AtHome();
            var s = LifeSimManager.State; m = Clubs.MatchOf(s, club, 17); var home = Home; string road = Clubs.RoadShort(m.road), them = Clubs.ById(m.other).shortName, us = club.shortName; int money = s.money, rank = Clubs.PlayerRank(s, club), slot = s.slotIndex;
            // ---- the page before the race, by its buttons ----
            typeof(LifeHomeScreen).GetField("tab", Any).SetValue(home, "prerace"); typeof(LifeHomeScreen).GetMethod("Rebuild", Any, null, System.Type.EmptyTypes, null).Invoke(home, null); yield return null; yield return null;
            Say("the page before: " + Words());
            if (pick > 0) { Press("Btn_MATCH_RACE_" + (pick + 1)); yield return null; yield return null; }
            var rows = Clubs.Lineup(s, m); int his = rows.FindIndex(r => r.a == Blacklist.PlayerKey); string rival = rows[his].b; string page = Words();
            Check(his == pick && page.Contains("YOU DRIVE") && rows.Where(r => r.a != Blacklist.PlayerKey).All(r => page.Contains(r.a + " DRIVES")), "race " + (pick + 1) + " is his, the page names who drives the others", string.Join("; ", rows.Select(r => r.a + " vs " + r.b)));
            string car0 = Car(s.ActiveCar); Press(null, "GO TO RACE"); for (int i = 0; i < 5; i++) yield return null; if (Find(null, "RACE ANYWAY") != null) { Say("asked: " + Words()); Press(null, "RACE ANYWAY"); }
            // ---- the race ----
            float t0 = Time.realtimeSinceStartup; while (Time.realtimeSinceStartup - t0 < 300f && (RaceManager.Instance == null || RaceManager.Instance.playerCar == null || SceneManager.GetActiveScene().name != ClubDuelDrive.Road)) yield return null;
            var rm = RaceManager.Instance; Check(rm != null && rm.playerCar != null, "the race stands", SceneManager.GetActiveScene().name + " after " + (Time.realtimeSinceStartup - t0).ToString("0") + " s"); if (rm == null || rm.playerCar == null) yield break;
            yield return null; yield return null; var car = rm.playerCar; var input = car.GetComponent<PlayerCarInput>(); if (input != null) { input.inputEnabled = false; input.enabled = false; }
            var auto = car.gameObject.AddComponent<AIDriver>(); auto.path = rm.path; auto.skill = how == "won" ? 1f : 0.8f; car.allowReverse = false; var foe = rm.allCars.Find(c => c != null && c != car);
            Check(rm.allCars.Count(c => c != null && c.gameObject.activeInHierarchy) == 2 && foe != null, "one on one", foe != null ? CarCatalog.Get(RaceHandoff.OpponentSpecIds)?.name + " of " + rival : "nobody"); if (foe == null) yield break;
            Check(CarCatalog.Get(RaceHandoff.OpponentSpecIds) == Clubs.MemberCar(Clubs.ById(m.other), rival), "in " + rival + "'s own car");
            Check(m.taken && !m.done, "the match is his from the line on");
            float scale = Mathf.Clamp(float.Parse(ClubDuelDrive.Env("PSX_DUEL_SCALE", "3"), System.Globalization.CultureInfo.InvariantCulture), 1f, 6f); Time.timeScale = scale; Time.maximumDeltaTime = 0.1f * scale; if (blind) Application.targetFrameRate = Mathf.RoundToInt(60f * scale);
            t0 = Time.realtimeSinceStartup; while (rm.State != RaceManager.RaceState.Racing && Time.realtimeSinceStartup - t0 < 90f) yield return null; Check(rm.State == RaceManager.RaceState.Racing, "green");
            (how == "won" ? foe : car).faultAccelMult = 0.6f;   // (who is to win is set, not raced for)
            float g0 = Time.time, said = 0f; bool thrownAt = how == "won"; float fuel0 = s.ActiveCar.fuel;
            while (rm.State == RaceManager.RaceState.Racing && Time.time - g0 < 900f && Time.realtimeSinceStartup - t0 < 900f)
            {
                yield return new WaitForFixedUpdate(); float t = Time.time - g0;
                if (!thrownAt && t > 25f && car.forwardSpeed > 12f) { thrownAt = true; car.Body.linearVelocity += car.transform.right * 9f; Say($"{t:0} s: thrown 20 mph to the right, at {car.forwardSpeed * 2.237f:0} mph"); }
                if (t > said) { said += 30f; var a = rm.GetProgress(car); var b = rm.GetProgress(foe); Say($"{t:0} s: he {rm.GetPosition(car)}. at waypoint {a?.nearestIdx}, {rival} at {b?.nearestIdx}; {car.forwardSpeed * 2.237f:0} and {foe.forwardSpeed * 2.237f:0} mph"); }
                if (how == "quit" && t > 45f) break;
            }
            Time.timeScale = 1f; if (blind) Application.targetFrameRate = 60;
            if (how == "quit")
            {
                var pause = FindFirstObjectByType<PauseMenu>(FindObjectsInactive.Include); Check(pause != null && !CareerDrive.RestartOffered, "the pause menu, and no restart in a career"); typeof(PauseMenu).GetMethod("ExitToMenu", Any).Invoke(pause, null); yield return null;
            }
            else
            {
                Check(rm.State == RaceManager.RaceState.Finished && RaceHandoff.ResultReady, "he is home", $"place {RaceHandoff.FinishPos} after {Time.time - g0:0} s"); Check((RaceHandoff.FinishPos == 1) == (how == "won"), "his race: " + how, RaceHandoff.FinishPos);
                yield return new WaitForSecondsRealtime(2f); string sheet = FindObjectsByType<Text>(FindObjectsSortMode.None).Where(t => t.text.Contains("FINISH!")).Select(t => t.text).FirstOrDefault() ?? ""; Say("the sheet: " + sheet.Replace("\n", " / "));
                Check(sheet.Contains(us + (how == "won" ? " 2 - 1 " : " 1 - 2 ") + them) && sheet.Contains("YOU " + (how == "won" ? "WON" : "LOST") + " RACE " + (pick + 1)) && rows.Where(r => r.a != Blacklist.PlayerKey).All(r => sheet.Contains(r.a + " ")), "the sheet: two to one, his race and who drove the others");
                Sheet(); InputSystem.QueueStateEvent(pad, new GamepadState(GamepadButton.South)); float w = Time.realtimeSinceStartup; while (SceneManager.GetActiveScene().name != "LifeHome" && Time.realtimeSinceStartup - w < 5f) yield return null; InputSystem.QueueStateEvent(pad, new GamepadState());
                if (SceneManager.GetActiveScene().name != "LifeHome") { Say("(the pad's A did not reach the race in batch mode: the same scene by hand)"); SceneManager.LoadScene(0); }
            }
            yield return null; yield return AtHome();
            // ---- the house ----
            home = Home; s = LifeSimManager.State; m = Clubs.MatchOf(s, club, 17) ?? s.clubMatches.Find(x => x.day == day && x.club == club.id); page = Words(); bool win = how == "won"; Say("at home, " + LifeRules.DateLabel(s.day) + " " + LifeRules.SlotNames[s.slotIndex] + ": " + page);
            Check(m.done && (m.us, m.them) == (win ? (2, 1) : (1, 2)), "the match is over", m.us + " - " + m.them); Check(Field<string>(home, "tab") == "clubmatch" && page.Contains(us + "  " + m.us + "  -  " + m.them + "  " + them), "its result is the first thing he sees at home", Field<string>(home, "tab"));
            Check(page.Contains("You drove race " + (pick + 1) + ". " + string.Join(" and ", rows.Where(r => r.a != Blacklist.PlayerKey).Select(r => r.a)) + " drove the other two"), "it says who drove the others");
            Check(page.Contains(how == "quit" ? "YOU DID NOT FINISH" : win ? "YOU BEAT " + rival : "YOU LOST TO " + rival), "his own race in words"); var hold = Clubs.HoldOf(s, m.road);
            Check(hold.club == (win ? club.id : m.other) && page.Contains(road + (win ? " IS OURS NOW" : attack ? " STAYS WITH " + them : " GOES TO " + them)), "the road", hold.road + ": " + hold.club + ", " + Clubs.Since(hold));
            Check(s.money - money == (win ? Clubs.FixturePurse : 0), "the money", s.money - money); int now = Clubs.PlayerRank(s, club); Check(now == rank + (win ? -Clubs.PlacesPerMatch : Clubs.PlacesPerMatch), "his place", "#" + rank + " to #" + now);
            var board = Clubs.Board(s, club)[now - 1]; Check(board.wins == (win ? 1 : 0) && board.losses == (win ? 0 : 1), "his record on the board", board.wins + "-" + board.losses);
            Check(s.day > day || s.slotIndex == slot + 1, "one block of the day is used", LifeRules.SlotNames[s.slotIndex]); Check(!Clubs.RacesDueNow(s).Contains(club) && Clubs.MissesInWindow(s, club, s.day) == 0, "the race is not due again and is no miss");
            Say("the car: " + Changed(car0, Car(s.ActiveCar))); Check(s.ActiveCar.fuel < fuel0 && s.ActiveCar.odoMiles > 1000f, "the fuel and the miles are on it", $"{fuel0:0.0} -> {s.ActiveCar.fuel:0.0} %, {s.ActiveCar.odoMiles:0.0} miles");
            Say("news: " + string.Join("; ", s.clubNews.Skip(Mathf.Max(0, s.clubNews.Count - 3)))); Say("calendar: " + string.Join("; ", s.calendarLog.Skip(Mathf.Max(0, s.calendarLog.Count - 3)))); Check(s.clubNews.Any(n => n.ToString().Contains(us + " " + m.us + " - " + m.them)) || s.calendarLog.Any(l => l.Contains(m.us + " - " + m.them)), "it is in the news");
            Press("Btn_MATCH_CLUB"); yield return null; yield return null; page = Words(); Say("the club's page: " + page); Check(page.Contains("#" + now + " OF ") || page.Contains("#" + now + " YOU"), "the career page has his new place");
            // ---- and only once ----
            string file = JsonUtility.ToJson(s); SceneManager.LoadScene(0); yield return null; yield return AtHome(); Check(Field<string>(Home, "tab") != "clubmatch" && LifeSimManager.State.money == s.money && Clubs.PlayerRank(LifeSimManager.State, club) == now, "home again: not shown twice, not paid twice", Field<string>(Home, "tab"));
        }
    }
}
