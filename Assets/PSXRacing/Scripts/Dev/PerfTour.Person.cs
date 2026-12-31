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
    /// NEW GAME's WHO ARE YOU? in the built game: how long a step takes there (people151-1230).
    ///
    ///   -perftour "home=person&amp;tag=NAME"
    ///
    /// A career of its own without a save, so the wizard is up; every figure once as somebody who looks at each, then 36 steps as fast as three frames
    /// each, then ten in two seconds. PERSONPAGE lines in the log and in tag_person.txt; "FAIL" in one when a press takes 100 ms, a frame after it
    /// takes 100 ms, or the figure is not the number's. The LAB row is on for the run only.
    /// </summary>
    public partial class PerfTour
    {
        IEnumerator HomePerson()
        {
            var lines = new List<string>(); void Tell(string s) { lines.Add(s); Say("PERSONPAGE " + s); }
            bool was = PersonLook.On; PersonLook.On = true; LifeSimManager.UseScratchSave("perftour_person"); SceneManager.LoadScene(0); Transform page = null; PersonStage stage = null;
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
                foreach (string way in new[] { ">", "<" })
                {
                    float t = Time.realtimeSinceStartup; for (int k = 0; k < 10; k++) { PersonButton(page, way).onClick.Invoke(); while (Time.realtimeSinceStartup - t < (k + 1) * 0.2f) yield return null; }
                    while (!stage.Settled && Time.realtimeSinceStartup - t < 12f) yield return null; bool right = false; foreach (var x in page.GetComponentsInChildren<Text>()) if (stage.Who != null && x.text == stage.Who.fig.id.ToString("000")) right = true;
                    Tell((right ? "ok" : "FAIL") + ": ten steps in two seconds (" + way + "), the figure " + (stage.Who != null ? stage.Who.fig.id : 0) + " is the number's");
                }
            }
            Post("person.txt", string.Join("\n", lines) + "\n");
            PersonLook.On = was; LifeSimManager.UseScratchSave("perftour"); SeedCareer(); SceneManager.LoadScene(0); yield return null; yield return null;
        }

        static Button PersonButton(Transform under, string caption) { foreach (var b in under.GetComponentsInChildren<Button>()) if (b.name == "Btn_" + caption) return b; return null; }
    }
}
