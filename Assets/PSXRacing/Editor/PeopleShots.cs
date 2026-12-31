using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using PSXRacing.LifeSim;
using PSXRacing.OnFoot;
using PSXRacing.People;
using PSXRacing.Town;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE PEOPLE, IN PLAY, through the game's own eye (the walker's camera; from the driver's seat the cars' own): Tony's by day and at night, the meet.
    /// And what can be counted there: does anybody stand in the air, in a wall, in another; do they move, and stop moving out of sight.
    ///   Unity.exe -batchmode -psx-mute -projectPath &lt;box&gt; -executeMethod PSXRacing.EditorTools.PeopleShots.Run     (no -quit; it ends itself)
    ///   PSX_PEOPLE_OUT = the folder; PSX_PEOPLE_SETS = "tonys,tonysnight,meet,meetday" (default all)
    ///   PSX_PEOPLE_COST=1: after the pictures of a set, what the people cost at its fullest view (nobody / as painted / the new look)
    /// </summary>
    public static class PeopleShots
    {
        internal const string Town = "Assets/PSXRacing/Scenes/Town.unity";   // (by its path: a box with a short build list does as well)
        internal static StringBuilder log; internal static int failures; internal static string Out; internal static string[] sets;

        public static void Run()
        {
            log = new StringBuilder(); failures = 0;
            Out = Environment.GetEnvironmentVariable("PSX_PEOPLE_OUT"); if (string.IsNullOrEmpty(Out)) Out = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "people151"); Directory.CreateDirectory(Out); File.Delete(Path.Combine(Out, "people_shots.txt"));
            sets = (Environment.GetEnvironmentVariable("PSX_PEOPLE_SETS") ?? "tonys,tonysnight,meet").Split(',');
            LifeSimManager.UseScratchSave("PeopleShots"); LifeSimManager.StartNewGame("People Check", 24, LifeRules.DefaultJobIndex);
            var S = LifeSimManager.State; S.money = 9000; S.health = 100f; RaceHandoff.ClearAll(); ShopScreen.On = false; ShopTalk.On = false; PhoneLine.On = false;   // (nobody calls into a picture)
            Ready(sets[0]);
            if (!File.Exists(Town)) { Say(false, "the town scene is built"); End(); return; }
            EditorSceneManager.OpenScene(Town);
            EditorSettings.enterPlayModeOptionsEnabled = true; EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState; EditorApplication.EnterPlaymode();
        }

        static void OnState(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            var go = new GameObject("PeopleShotsRunner"); UnityEngine.Object.DontDestroyOnLoad(go); go.AddComponent<PeopleShotsRunner>();
        }

        /// <summary>The day, the hour and the sky of a set: a clear one, so that the light of the pictures is the same on every run.</summary>
        internal static void Ready(string set)
        {
            // (meet: the regular one on its night; meetday: a club's own, the first one by daylight)
            var S = LifeSimManager.State; bool meet = set.StartsWith("meet"), club = set == "meetday"; int slot = meet ? CarMeets.MeetSlot : set.EndsWith("night") ? 5 : 2; int day = 100; bool found = false;
            for (int d = 100; d < 460 && !found; d++)
            {
                // (meetturn: the night of the owner's picture of 12-31, slide 1)
                if (set == "meetturn") { if (LifeRules.LogDate(d).ToUpperInvariant() == "JUN 12") { day = d; found = true; } continue; }
                if (meet && !club && !CarMeets.MeetOn(d)) continue;
                if (club) { slot = -1; for (int k = 1; k <= 3 && slot < 0; k++) if (Clubs.MeetingAt(d, k).Count > 0) slot = k; if (slot < 0) continue; }
                S.day = d; S.slotIndex = slot; if (Seasons.WeatherFor(d) == Weather.Clear) { day = d; found = true; }
            }
            // the hour the game itself gives this block (every way into the town sets it before it loads the scene)
            S.day = day; S.slotIndex = slot; LifeSimManager.Save(); PizzaRun.GoingToWork = !meet; RaceHandoff.TimeOfDayIndex = TimeOfDay.ForSlot(slot, day);
            if (!found) Say(false, "a clear day for " + set);
            log.AppendLine("set " + set + ": " + LifeRules.LogDate(day) + " " + LifeRules.SlotNames[slot] + " " + TimeOfDay.Label(TimeOfDay.ForSlot(slot, day)) + ", " + Seasons.WeatherFor(day));
        }

        internal static void Say(bool ok, string what, object got = null) { if (!ok) failures++; string l = "  " + (ok ? "ok   " : "FAIL ") + what + (got != null ? "  [" + got + "]" : ""); log.AppendLine(l); Debug.Log("[people]" + l); }

        internal static void End()
        {
            log.AppendLine(failures == 0 ? "PEOPLE: ALL GOOD." : failures + " FAILURE(S)."); File.WriteAllText(Path.Combine(Out, "people_shots.txt"), log.ToString()); Debug.Log(log.ToString()); EditorApplication.Exit(failures == 0 ? 0 : 1);
        }
    }

    public sealed class PeopleShotsRunner : MonoBehaviour
    {
        static void Say(bool ok, string what, object got = null) => PeopleShots.Say(ok, what, got);
        static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }
        float stopAt;
        void Update() { if (stopAt > 0f && Time.realtimeSinceStartup > stopAt) { stopAt = -1f; Say(false, "finished in time"); PeopleShots.End(); } }
        IEnumerator Until(Func<bool> ok, float seconds) { float end = Time.realtimeSinceStartup + seconds; while (!ok() && Time.realtimeSinceStartup < end) yield return null; yield return Frames(3); }

        IEnumerator Start()
        {
            stopAt = Time.realtimeSinceStartup + 1500f; PeopleLife.On = true;
            Say(PeopleKit.Ready, "the kit is staged");
            for (int k = 0; k < PeopleShots.sets.Length; k++)
            {
                string set = PeopleShots.sets[k];
                if (k > 0) { PeopleShots.Ready(set); EditorSceneManager.LoadSceneInPlayMode(PeopleShots.Town, new LoadSceneParameters(LoadSceneMode.Single)); yield return Frames(2); }
                yield return Until(() => FindFirstObjectByType<TownWorld>() != null && ForecourtMode.Instance != null, 120f); yield return Frames(30);
                if (set.StartsWith("made")) yield return Made(set); else if (set.StartsWith("tonys")) yield return Tonys(set); else yield return Meet(set);
                if (Environment.GetEnvironmentVariable("PSX_PEOPLE_COST") == "1" && Person.All.Count > 0) yield return Cost(set);
            }
            stopAt = -1f; PeopleShots.End();
        }

        static void Stand(Vector3 at, Vector3 look)
        {
            var w = FindFirstObjectByType<FirstPersonWalk>(FindObjectsInactive.Include); w.enabled = true; var cc = w.GetComponent<CharacterController>(); cc.enabled = false; var to = look - at; to.y = 0f;
            if (Physics.Raycast(at + Vector3.up * 1.2f, Vector3.down, out var hit, 4f, ~(1 << 2), QueryTriggerInteraction.Ignore)) at.y = hit.point.y + 0.08f;
            w.transform.SetPositionAndRotation(at, Quaternion.LookRotation(to, Vector3.up)); w.SnapYawToTransform(); cc.enabled = true;
        }

        IEnumerator Tonys(string set)
        {
            yield return Until(() => ForecourtMode.OnFoot, 60f); Say(ForecourtMode.OnFoot, "he stands inside Tony's");
            if (!ForecourtMode.OnFoot) yield break;
            var shop = GameObject.Find("Pizzeria").transform; Vector3 o = shop.position; yield return Until(() => Person.All.Count > 0, 10f); Audit("Tony's");
            Vector3 P(float x, float z) => o + new Vector3(x, 0f, z);
            Stand(P(2.15f, 8.0f), P(3.05f, 0f)); yield return new WaitForSecondsRealtime(1.5f); yield return Shot(set + "_door", 1920, 1080);   // (as he comes in: the cook is seen in full)
            Stand(P(2.85f, 5.2f), P(2.75f, 0f)); yield return new WaitForSecondsRealtime(1.5f); yield return Shot(set + "_in", 1920, 1080);
            Stand(P(3.05f, 3.1f), P(2.95f, 0.9f)); yield return new WaitForSecondsRealtime(1.5f); yield return Shot(set + "_counter", 1920, 1080);
            Stand(P(1.75f, 1.9f), P(3.4f, -1.0f)); yield return new WaitForSecondsRealtime(1.5f); yield return Shot(set + "_side", 1920, 1080);
            yield return Beside(set);
        }

        // ---- a person close beside a shiny car, in the same light ------------------------------------------------------------------------
        sealed class Parked { public Transform body; public Bounds box; public string name; public Vector3 Mid => body.TransformPoint(box.center); }

        /// <summary>The clean HD bodies that stand here.</summary>
        static List<Parked> Bodies()
        {
            var l = new List<Parked>();
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (r.name != "Body" || !r.enabled || r.sharedMaterial == null || !r.sharedMaterial.IsKeywordEnabled(CarHD.Keyword)) continue;
                var m = r.GetComponent<MeshFilter>().sharedMesh; if (m != null) l.Add(new Parked { body = r.transform, box = m.bounds, name = m.name });
            }
            return l;
        }
        static float Gap(Parked c, Vector3 p) { var q = c.body.InverseTransformPoint(p); return (q - c.box.ClosestPoint(q)).magnitude; }
        static bool Hidden(Parked c, Vector3 eye, Vector3 to) { Vector3 a = c.body.InverseTransformPoint(eye), b = c.body.InverseTransformPoint(to), d = b - a; var box = c.box; box.Expand(-0.15f); return box.IntersectRay(new Ray(a, d.normalized), out float at) && at < d.magnitude - 0.02f; }

        /// <summary>
        /// From 13 and from 26 feet, at a walker's eye height: somebody who stands within a yard of a clean HD car and is seen from the front, the car beside
        /// him and nothing before them. The meet has them as the game puts them; at Tony's nobody stands outside, so one is put beside a car where his own is parked.
        /// </summary>
        IEnumerator Pair(string set)
        {
            var cars = Bodies(); Person who = null; Parked car = null; Vector3 way = Vector3.zero; float best = -9f; var sun = PeopleLifeSun(); sun.y = 0f; sun.Normalize();
            foreach (var p in Person.All)
                foreach (var c in cars)
                {
                    var foot = p.transform.position; if (Gap(c, foot + Vector3.up * 0.6f) > 1.1f) continue;
                    for (int a = 0; a < 36; a++)
                    {
                        var dir = Quaternion.Euler(0f, a * 10f, 0f) * Vector3.forward; float face = Vector3.Dot(p.transform.forward, dir); if (face < 0.3f) continue; bool ok = true;
                        foreach (float far in new[] { 4f, 8f })
                        {
                            var eye = foot + dir * far + Vector3.up * 1.62f; var see = new[] { foot + Vector3.up * 1.55f, foot + Vector3.up * 0.9f, foot + Vector3.up * 0.12f };
                            if (Physics.CheckSphere(eye, 0.3f, ~(1 << 2), QueryTriggerInteraction.Ignore) || !Physics.Raycast(eye, Vector3.down, 3f, ~(1 << 2), QueryTriggerInteraction.Ignore)) { ok = false; break; }
                            foreach (var s in see) { if (Physics.Linecast(eye, s, ~(1 << 2), QueryTriggerInteraction.Ignore)) ok = false; foreach (var o in cars) if (Hidden(o, eye, s)) ok = false; }
                            foreach (var o in cars) if (o != c && (Hidden(o, eye, c.Mid) || Gap(o, eye) < 0.5f)) ok = false;
                            foreach (var q in Person.All) if (q != p) { var d = q.transform.position - eye; float along = Vector3.Dot(d, -dir); if (along > 0.3f && along < far + 0.6f && (d + dir * along - Vector3.up * d.y).magnitude < 0.55f) ok = false; }
                            float turn = Vector3.Angle(Vector3.ProjectOnPlane(foot - eye, Vector3.up), Vector3.ProjectOnPlane(c.Mid - eye, Vector3.up)); if (turn < 8f || turn > (far < 5f ? 38f : 25f)) ok = false; if (!ok) break;
                        }
                        if (!ok) continue; float nose = Vector3.Dot(c.body.forward, dir), score = face + 0.4f * Vector3.Dot(sun, dir) + 0.5f * (1f - Mathf.Abs(0.6f - nose)); if (score > best) { best = score; who = p; car = c; way = dir; }
                    }
                }
            Say(who != null, set + ": somebody close beside a clean HD car, free to be seen", who != null ? who.name + ", " + car.name + ", " + Gap(car, who.transform.position + Vector3.up * 0.6f).ToString("F2") + " m from it" : cars.Count + " HD bodies"); if (who == null) yield break;
            foreach (float far in new[] { 4f, 8f })
            {
                var foot = who.transform.position; var eye = foot + way * far + Vector3.up * 1.62f; var to = Vector3.Lerp(foot, new Vector3(car.Mid.x, foot.y, car.Mid.z), 0.42f) + Vector3.up * 0.95f;
                Stand(eye - Vector3.up * 1.62f, to); yield return new WaitForSecondsRealtime(1.5f); feet = new Pose(eye, Quaternion.LookRotation(to - eye, Vector3.up)); yield return Shot(set + (far < 5f ? "_pair13" : "_pair26"), 1920, 1080); feet = null;
            }
        }
        static Vector3 PeopleLifeSun() { Vector3 d = Shader.GetGlobalVector("_PSXLightDir"); return d.sqrMagnitude > 0.01f ? d.normalized : Vector3.up; }

        /// <summary>Outside at Tony's: a clean HD car where the player's own stands (that one hidden), and somebody of the cast at its front wheel. STAGED: the game puts nobody there.</summary>
        IEnumerator Beside(string set)
        {
            var town = FindFirstObjectByType<TownWorld>(); var apron = GameObject.Find("PizzaApronEdge"); if (apron == null) { Say(false, "the apron before the shop"); yield break; }
            // (nose out to the street, before the shop's window, a yard off the walk)
            var go = new GameObject("StagedPair"); var at = GameObject.Find("PizzaFrontAnchor").transform.position + new Vector3(-1.6f, 0f, 2.9f); at.y = Physics.Raycast(at + Vector3.up, Vector3.down, out var ground, 5f, ~(1 << 2), QueryTriggerInteraction.Ignore) ? ground.point.y : 0f; go.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, 24f, 0f));
            var def = CarModelLibrary.Load("rx7_fd_93"); CarShell.Spawn(go.transform, def, 0, out _); yield return Frames(5); var shade = PeopleLife.Shade(); var mine = Bodies().Find(b => b.body.IsChildOf(go.transform)); Say(mine != null, "a clean HD car outside Tony's"); if (mine == null) yield break;
            foreach (float side in new[] { 1f, -1f })
            {
                var foot = go.transform.TransformPoint(new Vector3(side * (mine.box.extents.x + 0.55f), 0f, 1.25f)); if (Physics.CheckCapsule(foot + Vector3.up * 0.5f, foot + Vector3.up * 1.5f, 0.24f, ~(1 << 2), QueryTriggerInteraction.Ignore)) continue;
                if (Physics.Raycast(foot + Vector3.up, Vector3.down, out var f, 2f, ~(1 << 2), QueryTriggerInteraction.Ignore)) foot = f.point;
                Person.Put(go.transform, PeopleKit.Load(side > 0f ? 8 : 2), PeopleKit.Stand, foot, go.transform.rotation * Quaternion.Euler(0f, side * 55f, 0f), town.blockMaterial, shade, 7, "staged");
            }
            yield return Frames(10); yield return Pair(set);
        }

        /// <summary>
        /// CREATE YOUR OWN (12-31): three made people and one of the ready ones beside a clean HD car outside Tony's, in one light. STAGED: the game puts nobody there.
        /// PSX_PEOPLE_MADE = four looks or ready figures, in the order from the car's nose: a name of Wear.ReadyLooks or a figure's number.
        /// </summary>
        IEnumerator Made(string set)
        {
            Say(Wear.Ready, "the wardrobe is in the kit"); if (!Wear.Ready) yield break; yield return Until(() => ForecourtMode.OnFoot, 60f);
            var town = FindFirstObjectByType<TownWorld>(); var go = new GameObject("StagedMade"); var at = GameObject.Find("PizzaFrontAnchor").transform.position + new Vector3(-1.6f, 0f, 2.9f); at.y = Physics.Raycast(at + Vector3.up, Vector3.down, out var ground, 5f, ~(1 << 2), QueryTriggerInteraction.Ignore) ? ground.point.y : 0f; go.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, 24f, 0f));
            CarShell.Spawn(go.transform, CarModelLibrary.Load(Environment.GetEnvironmentVariable("PSX_PEOPLE_CAR") ?? "rx7_fd_99"), 0, out _); PSXTexDecode.StampTree(go); foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) foreach (var m in r.sharedMaterials) CarHD.Apply(m); yield return Until(() => Bodies().Exists(b => b.body.IsChildOf(go.transform)), 30f); var shade = PeopleLife.Shade(); var mine = Bodies().Find(b => b.body.IsChildOf(go.transform)); Say(mine != null, "a clean HD car outside Tony's"); if (mine == null) foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) { PeopleShots.log.AppendLine("    " + r.name + ", " + (r.sharedMaterial != null ? r.sharedMaterial.name + " " + string.Join(" ", r.sharedMaterial.shaderKeywords) : "no material")); if (mine == null || r.bounds.size.sqrMagnitude > 9f) mine = new Parked { body = r.transform, box = r.GetComponent<MeshFilter>().sharedMesh.bounds, name = r.name }; } if (mine == null) yield break;   // (its paint comes in the background)
            var who = (Environment.GetEnvironmentVariable("PSX_PEOPLE_MADE") ?? "GARAGE,8,CLUB,STREET").Split(','); var put = new List<Person>();
            foreach (float side in new[] { 1f, -1f })
            {
                // (the side of the car where there is room to stand and to look from)
                Vector3 In(float x, float z) => go.transform.TransformPoint(new Vector3(side * x, 0f, z)); float x0 = mine.box.extents.x + 0.55f; bool free = true; for (int i = 0; i < 4; i++) free &= !Physics.CheckCapsule(In(x0, 0.9f - i * 0.82f) + Vector3.up * 0.5f, In(x0, 0.9f - i * 0.82f) + Vector3.up * 1.6f, 0.24f, ~(1 << 2), QueryTriggerInteraction.Ignore);
                var eye = In(x0 + 3.9f, 1.9f) + Vector3.up * 1.62f; free &= !Physics.CheckSphere(eye, 0.3f, ~(1 << 2), QueryTriggerInteraction.Ignore); PeopleShots.log.AppendLine("    side " + side + (free ? " free" : " not free")); if (!free && side > 0f) continue;
                for (int i = 0; i < who.Length; i++)
                {
                    PeopleKit.Figure f = null; float t0 = Time.realtimeSinceStartup; if (int.TryParse(who[i], out int id)) f = PeopleKit.Load(id); else { int k = Array.FindIndex(Wear.ReadyLooks, q => q.name == who[i].Trim()); f = Wear.Aside(Wear.Start(Mathf.Max(0, k)), Wear.Id + 1 + i); PeopleShots.log.AppendLine("    " + who[i] + " put together in " + ((Time.realtimeSinceStartup - t0) * 1000f).ToString("F0") + " ms, " + f.mesh.GetIndexCount(0) / 3 + " triangles, crown " + f.crown.ToString("F2") + " m"); }
                    var foot = In(x0, 0.9f - i * 0.82f); if (Physics.Raycast(foot + Vector3.up, Vector3.down, out var fl, 2f, ~(1 << 2), QueryTriggerInteraction.Ignore)) foot = fl.point; var to = eye - foot; to.y = 0f;
                    put.Add(Person.Put(go.transform, f, PeopleKit.Stand, foot, Quaternion.LookRotation(to) * Quaternion.Euler(0f, 6f * (i - 1), 0f), town.blockMaterial, shade, 7 + i * 5, "staged"));
                }
                Wear.Close(); yield return new WaitForSecondsRealtime(1.5f);
                IEnumerator From(string name, Vector3 e, Vector3 to) { Stand(e - Vector3.up * 1.62f, to); yield return new WaitForSecondsRealtime(1.2f); feet = new Pose(e, Quaternion.LookRotation(to - e, Vector3.up)); yield return One(set + "_" + name, 1920, 1080); feet = null; }
                yield return From("row", eye, In(x0 - 0.4f, 0.1f) + Vector3.up * 0.95f);
                for (int i = 0; i < put.Count; i++) { var f = put[i].transform; var e = f.position + f.forward * 1.15f + Vector3.up * (put[i].fig.crown - 0.12f); yield return From("head" + i, e, f.position + Vector3.up * (put[i].fig.crown - 0.17f)); }
                break;
            }
        }

        IEnumerator Meet(string set)
        {
            var town = FindFirstObjectByType<TownWorld>(); yield return Until(() => Person.All.Count > 0, 10f); Audit("the meet");
            Say(Person.All.Count > 0, "somebody is there", Person.All.Count); if (Person.All.Count == 0) yield break;
            if (set == "meetturn") { yield return Turned(); yield break; }
            var spot = town.meetSpots[0]; Vector3 In(float x, float z) => spot.TransformPoint(new Vector3(x, 0f, z));
            var car = town.player; if (car != null) { car.ResetTo(In(-0.5f, 8.2f) + Vector3.up * 0.3f, spot.rotation * Quaternion.Euler(0f, 62f, 0f)); }
            yield return new WaitForSecondsRealtime(2.5f); yield return Shot(set + "_drive", 1920, 1080);
            ForecourtMode.Instance.BeginAfoot(In(0.4f, 5.6f), spot.rotation * Quaternion.Euler(0f, 180f, 0f)); yield return Frames(5);
            Stand(In(0.5f, 6.2f), In(0.3f, 1.4f)); yield return new WaitForSecondsRealtime(1.5f); yield return Shot(set + "_group", 1920, 1080);
            Stand(In(3.0f, 4.6f), In(1.2f, 1.8f)); yield return new WaitForSecondsRealtime(1.5f); yield return Shot(set + "_near", 1920, 1080);
            Stand(In(-6.5f, 5.0f), In(4f, 1.8f)); yield return new WaitForSecondsRealtime(1.5f); yield return Shot(set + "_row", 1920, 1080);
            // back from a race he won against somebody from here: they cheer, once, and stand as before afterward
            if (PeopleLife.AtRaces)
            {
                Stand(In(0.5f, 6.2f), In(0.3f, 1.4f)); int before = Person.All.FindAll(q => q != null && q.Doing == PeopleKit.Cheer).Count; PeopleLife.WonTonight(LifeSimManager.State.day); yield return new WaitForSecondsRealtime(3f);
                int joy = Person.All.FindAll(q => q != null && (q.Doing == PeopleKit.Cheer || q.Doing == PeopleKit.Clap)).Count; Say(PeopleLife.Greeting && before == 0 && joy == Person.All.Count, "back at the meet after a race won they cheer", joy + " of " + Person.All.Count); yield return Shot(set + "_cheer", 1920, 1080);
                yield return new WaitForSecondsRealtime(10f); Say(!PeopleLife.Greeting && Person.All.FindAll(q => q != null && (q.Doing == PeopleKit.Cheer || q.Doing == PeopleKit.Clap)).Count == 0, "and it is over after ten seconds");
            }
            yield return Pair(set);
            // the shoes of two of them, where the shadow begins
            var here = new List<Person>(Person.All); here.RemoveAll(q => (q.transform.position - Camera.main.transform.position).sqrMagnitude > 900f); for (int i = 0; i < Mathf.Min(2, here.Count); i++) { var t = here[i].transform; Vector3 eye = t.position + t.forward * 1.25f + t.right * 0.45f + Vector3.up * 0.75f; feet = new Pose(eye, Quaternion.LookRotation(t.position + Vector3.up * 0.06f - eye, Vector3.up)); yield return Shot(set + "_feet" + i, 1280, 720); }
            feet = null;
        }

        /// <summary>The owner's picture of 12-31: he stands an arm's length and a half before somebody and well to one side, so that the head is turned as far as it goes.</summary>
        IEnumerator Turned()
        {
            var town = FindFirstObjectByType<TownWorld>(); var spot = town.meetSpots[0]; ForecourtMode.Instance.BeginAfoot(spot.TransformPoint(new Vector3(0.4f, 0f, 5.6f)), spot.rotation * Quaternion.Euler(0f, 180f, 0f)); yield return Frames(5);
            var want = (Environment.GetEnvironmentVariable("PSX_PEOPLE_TURN") ?? "5,17,19,13,21,81").Split(','); int shot = 0;
            foreach (var id in want)
            {
                var p = Person.All.Find(q => q.fig.id.ToString() == id); if (p == null) continue;
                foreach (float side in new[] { 58f, -58f, 30f, -30f })
                {
                    var dir = p.transform.rotation * Quaternion.Euler(0f, side, 0f) * Vector3.forward; var at = p.transform.position + dir * 1.25f;
                    if (Physics.CheckCapsule(at + Vector3.up * 0.6f, at + Vector3.up * 1.5f, 0.3f, ~(1 << 2), QueryTriggerInteraction.Ignore)) continue;
                    Stand(at, p.transform.position); yield return new WaitForSecondsRealtime(2.5f); var eye = at + Vector3.up * 1.68f; var to = p.transform.position + Vector3.up * (p.fig.crown - 0.22f);
                    feet = new Pose(eye, Quaternion.LookRotation(to - eye, Vector3.up)); yield return One("turn_" + p.fig.id.ToString("000"), 1920, 1080); feet = null; shot++; PeopleShots.log.AppendLine("    head turned " + p.HeadYaw.ToString("F0") + " degrees"); break;
                }
            }
            Say(shot > 0, "somebody looks at him from the side", shot);
        }

        /// <summary>What a picture may hide: floors, walls, neighbours, loops.</summary>
        void Audit(string where)
        {
            var all = Person.All; Say(all.Count > 0, where + ": people", all.Count); var seen = new HashSet<int>();
            for (int i = 0; i < all.Count; i++)
            {
                var p = all[i]; var at = p.transform.position; string who = p.name;
                bool floor = Physics.Raycast(at + Vector3.up * 0.4f, Vector3.down, out var hit, 0.8f, ~(1 << 2), QueryTriggerInteraction.Ignore); if (!floor || Mathf.Abs(hit.point.y - at.y) > 0.01f) Say(false, who + " stands on the floor", floor ? hit.point.y - at.y : (object)"nothing under him");
                var box = Physics.OverlapCapsule(at + Vector3.up * 0.35f, at + Vector3.up * (p.fig.top - 0.2f), 0.2f, ~(1 << 2), QueryTriggerInteraction.Ignore); foreach (var c in box) Say(false, who + " stands free", c.name);
                if (!seen.Add(p.fig.id)) Say(false, "nobody twice", who);
                for (int j = 0; j < i; j++) { float d = (all[j].transform.position - at).magnitude; if (d < 0.69f) Say(false, who + " keeps off " + all[j].name, d); }
                PeopleShots.log.AppendLine("    " + who + " at " + at.ToString("F2") + ", loop " + p.fig.loops[p.loop].kind + ", " + p.fig.crown.ToString("F2") + " m, " + p.Skin.sharedMaterial.name);
            }
        }

        /// <summary>The picture of the camera the game looks through now, with its own effects.</summary>
        IEnumerator Shot(string name, int w, int h)
        {
            if (!looks) { yield return One(name, w, h); yield break; }
            for (int k = 0; k < 2; k++) { PeopleLife.Look = k == 1; yield return null; yield return One(name + (k == 1 ? "_new" : "_today"), w, h); }
            PeopleLife.Look = false;
        }
        static readonly bool looks = Environment.GetEnvironmentVariable("PSX_PEOPLE_LOOKS") == "1";

        /// <summary>One whole frame of the game and its picture at 1080 lines, waited for: nobody there, everybody as painted, everybody in the new look; in the order A,B,C,C,B,A.</summary>
        IEnumerator Cost(string set)
        {
            var who = new List<Person>(Person.All); bool look = PeopleLife.Look; var ms = new[] { new List<double>(), new List<double>(), new List<double>() }; string[] names = { "nobody", "as painted", "new look" }; var cam = Camera.main; var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32); var dot = new Texture2D(1, 1, TextureFormat.RGB24, false); int posed = 0;
            for (int round = 0; round < 6; round++)
                for (int s = 0; s < 3; s++)
                {
                    int way = round % 2 == 0 ? s : 2 - s; foreach (var p in who) p.gameObject.SetActive(way > 0); PeopleLife.Look = way == 2; yield return Frames(8);
                    for (int k = 0; k < 60; k++)
                    {
                        var sw = System.Diagnostics.Stopwatch.StartNew(); yield return null; var was = cam.targetTexture; cam.targetTexture = rt; cam.Render(); var on = RenderTexture.active; RenderTexture.active = rt; dot.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); RenderTexture.active = on; cam.targetTexture = was; ms[way].Add(sw.Elapsed.TotalMilliseconds); posed = Mathf.Max(posed, way > 0 ? Person.PosedLast : 0);
                    }
                }
            foreach (var p in who) p.gameObject.SetActive(true); PeopleLife.Look = look; rt.Release(); Destroy(rt); Destroy(dot); foreach (var l in ms) l.Sort(); double At(int w, double q) => ms[w][(int)((ms[w].Count - 1) * q)];
            PeopleShots.log.AppendLine("  COST at " + set + ", " + who.Count + " people, " + posed + " posed in a frame at most, editor, 1920x1080, a whole frame waited for:"); for (int w = 0; w < 3; w++) PeopleShots.log.AppendLine("    " + names[w].PadRight(11) + " fast tenth " + At(w, .1).ToString("F2") + " ms, middle " + At(w, .5).ToString("F2") + ", slow tenth " + At(w, .9).ToString("F2") + (w > 0 ? "   against nobody: fast " + (At(w, .1) - At(0, .1)).ToString("+0.00;-0.00") + ", middle " + (At(w, .5) - At(0, .5)).ToString("+0.00;-0.00") : ""));
        }

        Pose? feet;
        IEnumerator One(string name, int w, int h)
        {
            var cam = Camera.main; if (cam == null) { Say(false, name + ": a camera"); yield break; }
            yield return null;   // (WaitForEndOfFrame never comes in -batchmode)
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 }; var was = cam.targetTexture; float aspect = cam.aspect;
            cam.targetTexture = rt; cam.aspect = w / (float)h; if (feet.HasValue) cam.transform.SetPositionAndRotation(feet.Value.position, feet.Value.rotation); cam.Render(); cam.Render();
            var on = RenderTexture.active; RenderTexture.active = rt; var t = new Texture2D(w, h, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, w, h), 0, 0); t.Apply(); RenderTexture.active = on;
            cam.targetTexture = was; cam.ResetAspect(); File.WriteAllBytes(Path.Combine(PeopleShots.Out, name + ".png"), t.EncodeToPNG()); Destroy(t); rt.Release();
            PeopleShots.log.AppendLine("  picture " + name + ".png  eye " + cam.transform.position.ToString("F2") + " fov " + cam.fieldOfView.ToString("F0") + ", posed " + Person.PosedLast + " of " + Person.All.Count); File.WriteAllText(Path.Combine(PeopleShots.Out, "people_shots.txt"), PeopleShots.log.ToString());
        }
    }
}
