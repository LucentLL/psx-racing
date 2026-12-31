using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using PSXRacing.LifeSim;
using PSXRacing.OnFoot;
using PSXRacing.People;

namespace PSXRacing
{
    /// <summary>
    /// NEW GAME's WHO ARE YOU? in the built game: how long a step takes there (people151-1230).
    ///
    ///   -perftour "home=person&amp;tag=NAME"
    ///
    /// A career of its own without a save, so the wizard is up; every figure once as somebody who looks at each, then 36 steps as fast as three frames
    /// each, then ten in two seconds. PERSONPAGE lines in the log and in tag_person.txt; "FAIL" in one when a press takes 100 ms, a frame after it
    /// takes 100 ms, or the figure is not the number's. Pictures: two figures of the stage, the page, the license question after it, the night meet, inside Tony's.
    /// </summary>
    public partial class PerfTour
    {
        IEnumerator HomePerson()
        {
            var lines = new List<string>(); void Tell(string s) { lines.Add(s); Say("PERSONPAGE " + s); }
            string OnOff(bool b) => b ? "on" : "off"; Tell("as started: page " + OnOff(PersonLook.On) + ", people " + OnOff(PeopleLife.On) + ", look " + OnOff(PeopleLife.Look) + (PersonLook.On && PeopleLife.On ? "" : "  FAIL"));   // (nothing is switched on here)
            LifeSimManager.UseScratchSave("perftour_person"); SceneManager.LoadScene(0); Transform page = null; PersonStage stage = null;
            for (float t0 = Time.realtimeSinceStartup; stage == null && Time.realtimeSinceStartup - t0 < 60f;)
            {
                yield return null; var root = GameObject.Find("Wizard"); if (root == null) continue;
                page = root.transform.Find("Person"); if (page == null) { var name = PersonButton(root.transform, "NEXT: PICK A CAR"); if (name != null) name.onClick.Invoke(); continue; }
                stage = page.GetComponentInChildren<PersonStage>();
            }
            if (stage == null) Tell("FAIL: the page did not come up (kit in the build: " + PeopleKit.Ready + ")");
            else
            {
                float open = Time.realtimeSinceStartup; while (!stage.Settled && Time.realtimeSinceStartup - open < 20f) yield return null;
                Tell("open: he and his neighbors are there after " + ((Time.realtimeSinceStartup - open) * 1000f).ToString("F0") + " ms"); for (int i = 0; i < 60; i++) yield return null;
                PersonPicture(stage, Tell);
                double rest = 0; for (int i = 0; i < 60; i++) { yield return null; rest += Time.unscaledDeltaTime * 1000.0 / 60; }
                int n = PeopleCast.Select.Length; double press = 0, pressMost = 0, stands = 0, standsMost = 0, after = 0; int long50 = 0;
                for (int i = 0; i < n; i++)
                {
                    float t = Time.realtimeSinceStartup; PersonButton(page, ">").onClick.Invoke(); yield return null; double ms = Time.unscaledDeltaTime * 1000.0; press += ms; pressMost = Math.Max(pressMost, ms);
                    while ((stage.Who == null || stage.Who.fig.id != stage.Asked) && Time.realtimeSinceStartup - t < 10f) yield return null; ms = (Time.realtimeSinceStartup - t) * 1000.0; stands += ms; standsMost = Math.Max(standsMost, ms);
                    while (!stage.Settled && Time.realtimeSinceStartup - t < 10f) { yield return null; ms = Time.unscaledDeltaTime * 1000.0; after = Math.Max(after, ms); if (ms > 50) long50++; }
                }
                Tell("a frame at rest " + rest.ToString("F1") + " ms; the frame of a press " + (press / n).ToString("F1") + " ms, at worst " + pressMost.ToString("F1") + "; he stands after " + (stands / n).ToString("F0") + " ms, at worst " + standsMost.ToString("F0"));
                Tell((after < 100 && pressMost < 100 ? "ok" : "FAIL") + ": the longest frame while the next one is fetched " + after.ToString("F1") + " ms, " + long50 + " over 50 ms");
                double all = 0, most = 0; int f = 0; for (int i = 0; i < n; i++) { PersonButton(page, ">").onClick.Invoke(); for (int k = 0; k < 3; k++) { yield return null; double ms = Time.unscaledDeltaTime * 1000.0; all += ms; most = Math.Max(most, ms); f++; } }
                Tell(n + " steps, one every three frames: a frame " + (all / f).ToString("F1") + " ms, at worst " + most.ToString("F1"));
                while (!stage.Settled && Time.realtimeSinceStartup - open < 120f) yield return null; for (int k = 0; k < n && (k == 0 || stage.Who == null || stage.Who.fig.id != 25); k++) { PersonButton(page, ">").onClick.Invoke(); while (!stage.Settled && Time.realtimeSinceStartup - open < 120f) yield return null; } for (int i = 0; i < 5; i++) yield return null;
                PersonPicture(stage, Tell);
                foreach (string way in new[] { ">", "<" })
                {
                    float t = Time.realtimeSinceStartup; for (int k = 0; k < 10; k++) { PersonButton(page, way).onClick.Invoke(); while (Time.realtimeSinceStartup - t < (k + 1) * 0.2f) yield return null; }
                    while (!stage.Settled && Time.realtimeSinceStartup - t < 12f) yield return null; bool right = false; foreach (var x in page.GetComponentsInChildren<Text>()) if (stage.Who != null && x.text == stage.Who.fig.id.ToString("000")) right = true;
                    Tell((right ? "ok" : "FAIL") + ": ten steps in two seconds (" + way + "), the figure " + (stage.Who != null ? stage.Who.fig.id : 0) + " is the number's");
                }
                for (int i = 0; i < 10; i++) yield return null; yield return PersonScreen("page", Tell);
                var up = page.parent; PersonButton(page, "NEXT").onClick.Invoke(); for (int i = 0; i < 10; i++) yield return null; Tell((up.Find("License") != null ? "ok" : "FAIL") + ": NEXT leads to the license question"); yield return PersonScreen("license", Tell);
            }
            yield return PersonPlace(true, Tell); yield return PersonPlace(false, Tell);
            Post("person.txt", string.Join("\n", lines) + "\n");
            LifeSimManager.UseScratchSave("perftour"); SeedCareer(); SceneManager.LoadScene(0); yield return null; yield return null;
        }

        /// <summary>The whole screen, in tag_person_WHAT.png.</summary>
        IEnumerator PersonScreen(string what, Action<string> tell)
        {
            // (a hidden run has no window to photograph: the scene's camera and every overlay go into pictures of our own, as the desk looks do it: PerfTour.Desk.cs)
            deskW = 2572; deskH = 1447; deskRt = new RenderTexture(deskW, deskH, 32, RenderTextureFormat.Default) { antiAliasing = 1, name = "PersonScreen" }; deskUi = new RenderTexture(deskW, deskH, 32, RenderTextureFormat.Default) { antiAliasing = 1, name = "PersonScreenUi" }; deskRt.Create(); deskUi.Create();
            var sizeWas = MenuKit.ScreenSizeOverride; MenuKit.ScreenSizeOverride = new Vector2(deskW, deskH); if (SceneManager.GetActiveScene().buildIndex != 0 && Camera.main != null) DeskViewOn();
            for (int i = 0; i < 8; i++) yield return null;
            string how; try { DeskShot("person_" + what); foreach (var p in deskPics) StillPng(p.name, p.px, deskW, deskH, false); how = "picture " + what + ", " + deskW + " x " + deskH; } catch (Exception e) { how = "FAIL: no picture of " + what + ": " + e.Message; }
            deskPics.Clear(); DeskViewOff(); MenuKit.ScreenSizeOverride = sizeWas; deskRt.Release(); deskUi.Release(); Destroy(deskRt); Destroy(deskUi); tell(how); yield return null;
        }

        /// <summary>The regular meet on its night, or Tony's at noon, on a clear day, by the row as the build has it: how many stand there, and a picture as he sees them on foot.</summary>
        IEnumerator PersonPlace(bool meet, Action<string> tell)
        {
            string what = meet ? "meet" : "tonys"; if (TrackCatalog.TownSceneIndex <= 0) { tell("FAIL: no town in this build"); yield break; }
            bool talk = ShopTalk.On, line = PhoneLine.On, shop = Town.ShopScreen.On; ShopTalk.On = PhoneLine.On = Town.ShopScreen.On = false;   // (nobody calls into the picture)
            LifeSimManager.UseScratchSave("perftour_people"); SeedCareer(); RaceHandoff.ClearAll(); Town.TownReturn.Clear();
            // (PSX_TOUR_SAVE = a copy of a real career, read into this scratch one, as TourSave does)
            string file = Environment.GetEnvironmentVariable("PSX_TOUR_SAVE"); bool his = !string.IsNullOrEmpty(file) && LifeSimManager.SaveKey.EndsWith(".perftour_people");
            if (his) { PlayerPrefs.SetString(LifeSimManager.SaveKey, System.IO.File.ReadAllText(file)); LifeSimManager.Reload(); RaceHandoff.ClearAll(); Town.TownReturn.Clear(); }
            var S = LifeSimManager.State; int from = Mathf.Max(100, S.day); S.money = 9000; S.health = 100f; string when = Environment.GetEnvironmentVariable("PSX_TOUR_TONYSNIGHT"); int slot = meet || when == "1" ? CarMeets.MeetSlot : int.TryParse(when, out int block) ? block : 2; S.slotIndex = slot;
            for (int d = from; d < from + 360; d++) { if (meet && !CarMeets.MeetOn(d)) continue; S.day = d; if (Seasons.WeatherFor(d) == Weather.Clear) break; }
            LifeSimManager.Save(); PizzaRun.GoingToWork = !meet; RaceHandoff.TimeOfDayIndex = TimeOfDay.ForSlot(slot, S.day); SceneManager.LoadScene(TrackCatalog.TownSceneIndex); yield return null; yield return null;
            float t0 = Time.realtimeSinceStartup; Town.TownWorld town = null; while ((town = FindFirstObjectByType<Town.TownWorld>()) == null || ForecourtMode.Instance == null || Person.All.Count == 0) { if (Time.realtimeSinceStartup - t0 > 60f) break; yield return null; }
            for (int i = 0; i < 30; i++) yield return null; tell((Person.All.Count > 0 ? "ok" : "FAIL") + ": " + what + ", " + Person.All.Count + " people in the town, " + TimeOfDay.Label(TimeOfDay.ForSlot(slot, S.day)));
            { int me = S.person != null ? S.person.Figure : 0, twin = 0; string all = ""; foreach (var q in Person.All) { if (q.fig.id == me) twin++; all += (all == "" ? "" : ", ") + q.fig.id.ToString("000") + " " + q.role; } tell((his ? "his career" : "a new career") + ": figure " + me + ", chosen " + (S.person != null && S.person.Chosen ? "yes" : "no") + ", standing here too: " + twin + (twin > 0 ? "  FAIL" : "") + "  [" + all + "]"); }
            Vector3 eye = Vector3.zero, to = Vector3.zero; bool there = false;
            if (meet && town != null && town.meetSpots != null && town.meetSpots.Length > 0) { var spot = town.meetSpots[0]; eye = spot.TransformPoint(new Vector3(0.5f, 0f, 6.2f)); to = spot.TransformPoint(new Vector3(0.3f, 0f, 1.4f)); ForecourtMode.Instance.BeginAfoot(eye, spot.rotation * Quaternion.Euler(0f, 180f, 0f)); there = true; }
            else if (!meet) { for (float t1 = Time.realtimeSinceStartup; !ForecourtMode.OnFoot && Time.realtimeSinceStartup - t1 < 8f;) yield return null; var house = GameObject.Find("Pizzeria"); if (house != null && ForecourtMode.Instance != null) { eye = house.transform.position + new Vector3(2.15f, 0f, 8.0f); to = house.transform.position + new Vector3(3.05f, 0f, 0f); if (!ForecourtMode.OnFoot) ForecourtMode.Instance.BeginAfoot(eye, Quaternion.Euler(0f, 180f, 0f)); there = true; } }
            for (int i = 0; i < 5; i++) yield return null; var w = FindFirstObjectByType<FirstPersonWalk>(FindObjectsInactive.Include);
            if (there && w != null)
            {
                w.enabled = true; var cc = w.GetComponent<CharacterController>(); cc.enabled = false; var ahead = to - eye; ahead.y = 0f; if (Physics.Raycast(eye + Vector3.up * 1.2f, Vector3.down, out var hit, 4f, ~(1 << 2), QueryTriggerInteraction.Ignore)) eye.y = hit.point.y + 0.08f;
                w.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(ahead, Vector3.up)); w.SnapYawToTransform(); cc.enabled = true;
            }
            else tell("FAIL: he does not stand at " + what);
            yield return new WaitForSecondsRealtime(2f); yield return PersonScreen(what, tell); ShopTalk.On = talk; PhoneLine.On = line; Town.ShopScreen.On = shop;
        }

        /// <summary>The figure as this build draws him, in tag_person_NNN.png; a pink, black or empty one is a fault (a shader variant, a mesh or a map that is not in the build).</summary>
        void PersonPicture(PersonStage stage, Action<string> tell)
        {
            var from = stage.Picture; if (from == null || stage.Who == null) { tell("FAIL: no picture of the stage"); return; }
            var had = RenderTexture.active; RenderTexture.active = from; var t = new Texture2D(from.width, from.height, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, from.width, from.height), 0, 0); t.Apply(); RenderTexture.active = had;
            int w = t.width, h = t.height, seen = 0, pink = 0, body = 0; for (int y = h / 6; y < h * 5 / 6; y += 2) for (int x = w * 45 / 100; x < w * 55 / 100; x += 2) { var c = t.GetPixel(x, y); body++; if (c.maxColorComponent > 0.16f) seen++; if (c.r > 0.8f && c.b > 0.8f && c.g < 0.2f) pink++; }
            string three = stage.Who.fig.id.ToString("000"); var png = t.EncodeToPNG(); Destroy(t); PSXPerfTour_Post(tag + "_person_" + three + ".png", png, png.Length);
            tell((seen > body / 5 && pink < body / 50 ? "ok" : "FAIL") + ": figure " + three + " as drawn here, " + (100 * seen / Mathf.Max(1, body)) + " % of the middle lit, " + pink + " pink, " + w + " x " + h);
        }

        static Button PersonButton(Transform under, string caption) { foreach (var b in under.GetComponentsInChildren<Button>()) if (b.name == "Btn_" + caption) return b; return null; }
    }
}
