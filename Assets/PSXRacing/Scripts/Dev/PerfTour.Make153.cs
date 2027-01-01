using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using PSXRacing.LifeSim;
using PSXRacing.People;

namespace PSXRacing
{
    /// <summary>
    /// home=make: CREATE YOUR OWN in the built game (PC153): from WHO ARE YOU? into the page, five times SHUFFLE, a piece, a dye, DONE to the license question;
    /// then the same person in a career, saved and read again. The career stays as the tour's own, so that home=make,race:GillespieGap has him at the wheel.
    /// Lines MAKE in the log and in tag_make.txt, pictures tag_person_make_*.png.
    /// </summary>
    public partial class PerfTour
    {
        IEnumerator HomeMake()
        {
            var lines = new List<string>(); void Tell(string s) { lines.Add(s); Say("MAKE " + s); }
            LifeSimManager.UseScratchSave("perftour_person"); SceneManager.LoadScene(0); Transform page = null, root = null;
            for (float t0 = Time.realtimeSinceStartup; page == null && Time.realtimeSinceStartup - t0 < 60f;)
            {
                yield return null; var w = GameObject.Find("Wizard"); if (w == null) continue; root = w.transform; page = root.Find("Person");
                if (page == null) { var name = PersonButton(root, "NEXT: PICK A CAR"); if (name != null) name.onClick.Invoke(); }
            }
            string json = null;
            if (page == null) Tell("FAIL: WHO ARE YOU? did not come up");
            else
            {
                var stage = page.GetComponentInChildren<PersonStage>(); for (float t0 = Time.realtimeSinceStartup; stage != null && !stage.Settled && Time.realtimeSinceStartup - t0 < 20f;) yield return null;
                var own = PersonButton(page, "CREATE YOUR OWN"); Tell((own != null ? "ok" : "FAIL") + ": the button CREATE YOUR OWN"); PersonCreator c = null;
                if (own != null)
                {
                    float longest = 0f; float at = Time.realtimeSinceStartup; own.onClick.Invoke();
                    while (Time.realtimeSinceStartup - at < 30f) { yield return null; longest = Mathf.Max(longest, Time.unscaledDeltaTime * 1000f); if (c == null) c = FindFirstObjectByType<PersonCreator>(); if (c != null && c.Stage != null && !c.Stage.Dressing && c.Stage.Settled && Time.realtimeSinceStartup - at > 1f) break; }
                    Tell((c != null ? "ok" : "FAIL") + ": the page is there after " + (Time.realtimeSinceStartup - at).ToString("0.0") + " s, its longest frame " + longest.ToString("0") + " ms"); yield return PersonScreen("make_open", Tell);
                }
                if (c != null)
                {
                    var seen = new HashSet<string>(); float most = 0f;
                    for (int i = 1; i <= 5; i++)
                    {
                        var b = PersonButton(c.transform, "SHUFFLE"); if (b == null) { Tell("FAIL: no SHUFFLE"); break; } b.onClick.Invoke();
                        for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < 8f;) { yield return null; most = Mathf.Max(most, Time.unscaledDeltaTime * 1000f); if (Time.realtimeSinceStartup - t0 > 0.6f && !c.Stage.Dressing && c.Stage.Settled) break; }
                        seen.Add(c.Look.Json); if (i < 4) yield return PersonScreen("make_shuffle" + i, Tell);
                    }
                    Tell((seen.Count == 5 ? "ok" : "FAIL") + ": five times SHUFFLE, " + seen.Count + " different people, the longest frame " + most.ToString("0") + " ms");
                    foreach (int g in new[] { 2, 3, 6, 8 })
                    {
                        Button tab = null; foreach (var b in c.GetComponentsInChildren<Button>()) if (b.name == "Tab " + g) tab = b; if (tab == null) { Tell("FAIL: no tab " + g); continue; } tab.onClick.Invoke(); yield return new WaitForSecondsRealtime(0.5f);
                        string was = c.Look.Json; if (g != 8) { Button piece = null; foreach (var b in c.GetComponentsInChildren<Button>()) if (b.name.StartsWith("Piece ", StringComparison.Ordinal)) { piece = b; break; } if (piece != null) piece.onClick.Invoke(); yield return new WaitForSecondsRealtime(1f); Tell((c.Look.Json != was ? "ok" : "FAIL") + ": group " + g + ", another piece"); }
                        yield return PersonScreen("make_group" + g, Tell);
                    }
                    json = c.Look.Json; var fin = PersonButton(c.transform, "DONE"); if (fin != null) fin.onClick.Invoke(); for (int i = 0; i < 12; i++) yield return null;
                    Tell((fin != null && root != null && root.Find("License") != null ? "ok" : "FAIL") + ": DONE leads to the license question"); yield return PersonScreen("make_license", Tell);
                }
            }
            if (json != null)
            {
                LifeSimManager.UseScratchSave("perftour"); SeedCareer(); var s = LifeSimManager.State; s.person = PersonLook.Of(Wear.Read(json), s.person != null ? s.person.ReadyFigure : 0); string kept = s.person.wear; LifeSimManager.Save(); LifeSimManager.Reload(); s = LifeSimManager.State;
                Tell((s.person != null && s.person.Made && s.person.wear == kept ? "ok" : "FAIL") + ": saved and read again, the same person"); SceneManager.LoadScene(0); yield return null; yield return null;
                LifeHomeScreen home = null; for (float t0 = Time.realtimeSinceStartup; (home = FindFirstObjectByType<LifeHomeScreen>()) == null && Time.realtimeSinceStartup - t0 < 40f;) yield return null; yield return new WaitForSecondsRealtime(2f);
            }
            Post("make.txt", string.Join("\n", lines) + "\n");
        }
    }
}
