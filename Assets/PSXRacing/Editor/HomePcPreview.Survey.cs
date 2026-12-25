using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using PSXRacing.Devices;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// EVERY PAGE OF THE HOUSE'S MENUS AT EVERY SHAPE OF SCREEN (desktop2-1224), in one start of the editor: the pages of
    /// CaptureNoScroll3 (house, garage, computer, phone, new game), of CaptureMenus1222 (bills, job, races, events, viewing) and
    /// of CapturePhone (the calls), each held to: no text cut, shortened or over another, no control off the screen or over
    /// another, nothing that scrolls, no empty page. Every line of text goes into survey_texts.txt for a look at the words.
    ///   PSX_SURVEY_OUT = folder   PSX_SURVEY_PARTS = sweep,pages,phone (these) or selftest,spares,desk,room   PSX_SURVEY_SIZES = 720,tablet,wide,phone (these) or his,4k
    ///   -executeMethod PSXRacing.EditorTools.HomePcPreview.CaptureSurvey   (a save key of its own)
    /// </summary>
    public static partial class HomePcPreview
    {
        /// <summary>Where a survey's pictures go; null: Screenshots in the project, as ever.</summary>
        static string shotsRoot;
        static string ShotsRoot => shotsRoot ?? Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots");
        static (string name, int w, int h)[] surveySizes;

        static readonly (string name, int w, int h)[] SurveyShapes =
        {
            ("720", 1280, 720), ("tablet", 1440, 1080), ("wide", 2580, 1080), ("phone", 2400, 1080), ("his", 2572, 1447), ("4k", 3840, 2160),
        };

        /// <summary>The groups the words, dates and units of the menus go through (LifeSimSelfTest), on a save key of their own.</summary>
        static void SurveySelfTest(System.Action<string> say)
        {
            LifeSimManager.UseScratchSave("menusurvey.selftest");
            if (string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("PSX_SELFTEST_FIRST")))
                System.Environment.SetEnvironmentVariable("PSX_SELFTEST_FIRST", "TestCalendar,TestShiftRoster,TestWorkSchedule,TestCarClubs,TestMeetOrders,TestPlaces,TestShops,TestRelations,TestMenuOpen,TestPhoneTalk,TestPartsShelf,TestJunkyard,TestAdvancedTuning,TestViewings,TestMarket,TestInspection,TestToolbox,TestHousingAndJobs,TestCarWhere,TestCarMeets,TestBlacklist,TestTimeOfDay,TestSixBlocks,TestDiary,TestDayRecord,TestTapes,TestMenuNavigation,TestSettingsPages,TestArcade,TestPcModel");
            System.Environment.SetEnvironmentVariable("PSX_SELFTEST_REST", "0");
            LifeSimSelfTest.RunLab();
            foreach (var l in File.ReadAllLines(Path.Combine(Application.dataPath, "../PSXRacing_selftest_lab.txt"))) if (l.Contains("FAIL") || l.Contains("SELF-TEST")) say("    " + l.Trim());
            LifeSimSelfTest.scratchEvery = "menusurvey.selftest";
            try { LifeSimSelfTest.Run(); }
            finally { LifeSimSelfTest.scratchEvery = null; }
            string path = Path.Combine(Application.dataPath, "../PSXRacing_selftest_log.txt");
            foreach (var l in File.ReadAllLines(path)) if (l.Contains("FAIL") || l.Contains("SELF-TEST")) say("    " + l.Trim());
            File.Copy(path, Path.Combine(shotsRoot, "selftest.txt"), true);
        }

        /// <summary>A sandbox whose Library lost the link between a script file and its class shows empty rooms and no cars (sbA,
        /// 12-25): files that are a script, and how many of them have their class, the room's and the car's by name.</summary>
        static bool ScriptsLinked(System.Action<string> say)
        {
            int files = 0, classes = 0;
            foreach (var g in AssetDatabase.FindAssets("t:MonoScript", new[] { "Assets/PSXRacing/Scripts" }))
            {
                var ms = AssetDatabase.LoadAssetAtPath<MonoScript>(AssetDatabase.GUIDToAssetPath(g));
                files++;
                if (ms != null && ms.GetClass() != null) classes++;
            }
            bool Has<T>() where T : MonoBehaviour
            {
                var go = new GameObject("link");
                go.SetActive(false);
                try { var ms = MonoScript.FromMonoBehaviour(go.AddComponent<T>()); return ms != null && !string.IsNullOrEmpty(AssetDatabase.GetAssetPath(ms)); }
                finally { Object.DestroyImmediate(go); }
            }
            bool room = Has<EnvRoom>(), car = Has<CarModelDef>(), ok = room && car && classes * 2 > files;
            say("SCRIPTS " + files + " files, " + classes + " with their class; room " + room + ", car " + car + (ok ? "" : "  ! NOT LINKED: rooms and cars would be empty, no pictures"));
            return ok;
        }

        public static void CaptureSurvey()
        {
            string Env(string k, string d) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }
            shotsRoot = Env("PSX_SURVEY_OUT", ShotsRoot);
            Directory.CreateDirectory(shotsRoot);
            var want = Env("PSX_SURVEY_SIZES", "720,tablet,wide,phone").Split(',');
            surveySizes = SurveyShapes.Where(x => want.Contains(x.name)).ToArray();
            string parts = Env("PSX_SURVEY_PARTS", "sweep,pages,phone");
            var heard = new StringBuilder();
            var texts = new Dictionary<string, SortedSet<string>>();
            int complaints = 0, pages = 0;
            string file = Path.Combine(shotsRoot, "survey.txt");
            void Say(string s) { heard.AppendLine(s); File.WriteAllText(file, heard.ToString()); }
            void Hear(string msg, string stack, LogType type)
            {
                if (msg.Contains("] CLIP ") || msg.Contains("UNREACHABLE") || msg.Contains("FAIL") || msg.Contains("SCROLLS") || msg.Contains("THREW") || msg.Contains("OVER") ||
                    type == LogType.Exception || type == LogType.Error)
                { complaints++; Say("  ! " + msg.Split('\n')[0]); }
            }
            void Look(Camera cam, string where)
            {
                pages++;
                int n = 0;
                foreach (var t in Object.FindObjectsByType<Text>(FindObjectsSortMode.None))
                {
                    if (!t.isActiveAndEnabled || string.IsNullOrWhiteSpace(t.text) || t.color.a < 0.05f) continue;
                    n++;
                    string s = t.text.Replace("\r", "").Replace("\n", " / ");
                    if (!texts.TryGetValue(s, out var at)) texts[s] = at = new SortedSet<string>();
                    if (at.Count < 3) at.Add(where);
                }
                if (n < 3) Say("  ! EMPTY " + where + ": " + n + " texts");
                foreach (var sr in Object.FindObjectsByType<ScrollRect>(FindObjectsSortMode.None))
                {
                    if (!sr.isActiveAndEnabled || (!sr.vertical && !sr.horizontal) || sr.content == null) continue;
                    var view = sr.viewport != null ? sr.viewport : (RectTransform)sr.transform;
                    float over = sr.content.rect.height - view.rect.height;
                    if (sr.vertical && over > 2f) Say("  ! SCROLL " + where + ": " + sr.name + " runs " + over.ToString("0") + " units past its view");
                }
            }
            LifeSimManager.UseScratchSave("menusurvey");
            Application.logMessageReceived += Hear;
            LifeHomePreview.afterLayout = Look;
            try
            {
                if (!ScriptsLinked(Say)) { EditorApplication.Exit(3); return; }
                Say("SURVEY " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + SystemInfo.graphicsDeviceName + "  " + string.Join(" ", surveySizes.Select(x => x.name + " " + x.w + "x" + x.h)));
                foreach (var part in parts.Split(','))
                {
                    int was = complaints, had = pages;
                    try
                    {
                        if (part == "sweep") { sweepSizes = surveySizes; CaptureNoScroll3(); }
                        else if (part == "pages") M1222Changed(Path.Combine(shotsRoot, "pages"));
                        else if (part == "phone") CapturePhone();
                        else if (part == "selftest") SurveySelfTest(Say);
                        else if (part == "spares") { System.Environment.SetEnvironmentVariable("PSX_SPARES_OUT", Path.Combine(shotsRoot, "spares")); SparesPreview.Capture(); }
                        else if (part == "desk" || part == "room")   // (the home PC on its desk: "room" with the wall, the desk top and the notes of LAB pcroom)
                        {
                            bool was0 = PcRoom.On;
                            System.Environment.SetEnvironmentVariable("PSX_DESKSHOTS_OUT", Path.Combine(shotsRoot, part));
                            System.Environment.SetEnvironmentVariable("PSX_DESKSHOTS_ONLY", Env(part == "room" ? "PSX_SURVEY_ROOM" : "PSX_SURVEY_DESK", part == "room" ? "=desk,=two,=mine_dark" : ""));
                            PcRoom.On = part == "room";
                            DeskShots.stay = true;
                            try { DeskShots.Run(); }
                            finally { DeskShots.stay = false; PcRoom.On = was0; }
                        }
                    }
                    catch (System.Exception e) { Say("  ! THREW " + part + " " + e); }
                    finally { sweepSizes = null; LifeSimManager.UseScratchSave("menusurvey"); }
                    Say("PART " + part + ": " + (pages - had) + " pictures, " + (complaints - was) + " complaints  " + System.DateTime.Now.ToString("HH:mm:ss"));
                }
            }
            finally
            {
                LifeHomePreview.afterLayout = null;
                Application.logMessageReceived -= Hear;
                File.WriteAllLines(Path.Combine(shotsRoot, "survey_texts.txt"), texts.Select(kv => kv.Key + "\t" + string.Join(" ", kv.Value)).OrderBy(x => x));
                Say("DONE " + System.DateTime.Now.ToString("HH:mm:ss") + "  " + pages + " pictures, " + complaints + " complaints");
                shotsRoot = null; surveySizes = null;
                MenuKit.ScreenSizeOverride = Vector2.zero;
                LifeSimManager.UseScratchSave("menusurvey");
            }
            EditorApplication.Exit(0);
        }
    }
}
