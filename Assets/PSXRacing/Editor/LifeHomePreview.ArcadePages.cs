using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    public static partial class LifeHomePreview
    {
        /// <summary>Faults of the walk through the arcade's lists since the last start of it.</summary>
        internal static int pageFaults;
        static string pagesTo;

        /// <summary>
        /// THE ARCADE'S LISTS, PAGE BY PAGE (coordinator, 2026-12-29; the owner since 12-13: the frame never moves, options come in one
        /// pager): NEXT pressed until there is none, by the pad's submit and by a click in turn, and PREVIOUS back to the first. On
        /// each page: the view does not scroll, every control is whole inside it and on no other, no words are cut, a pad reaches all;
        /// over the pages: every course (every car) once, the drag strip first. A picture of the first three pages and the last.
        /// </summary>
        static void WalkArcade(LifeHomeScreen screen, string where)
        {
            var fe = screen.GetComponent<ArcadeFrontEnd>();
            var cam = GameObject.Find("PreviewCam").GetComponent<Camera>();
            int w = cam.targetTexture.width, h = cam.targetTexture.height;
            const BindingFlags F = BindingFlags.NonPublic | BindingFlags.Instance;
            void Fault(string s) { pageFaults++; Debug.LogError("[HomePreview] " + where + " PAGES FAULT: " + s); }
            int Pages() => (int)typeof(ArcadeFrontEnd).GetField("listPages", F).GetValue(fe);
            int At() => (int)typeof(ArcadeFrontEnd).GetField("listPage", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
            Selectable Named(string n) { foreach (var s in Object.FindObjectsByType<Selectable>(FindObjectsSortMode.None)) if (s.isActiveAndEnabled && s.name == n) return s; return null; }
            Rect Box(RectTransform t) { var c = new Vector3[4]; t.GetWorldCorners(c); Vector2 a = RectTransformUtility.WorldToScreenPoint(cam, c[0]), b = RectTransformUtility.WorldToScreenPoint(cam, c[2]); return Rect.MinMaxRect(a.x, a.y, b.x, b.y); }
            void Press(string n, bool click)
            {
                var s = Named(n);
                if (s == null) { Fault("no " + n); return; }
                if (click) ExecuteEvents.Execute(s.gameObject, new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left }, ExecuteEvents.pointerClickHandler);
                else ExecuteEvents.Execute(s.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
                Canvas.ForceUpdateCanvases();
                foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)) MenuKit.Resharpen(c);
                Canvas.ForceUpdateCanvases();
            }
            // from the first page, wherever it opened
            for (int i = 0; i < 200 && At() > 0; i++) Press("Btn_pager_prev", false);
            int pages = Pages(), items = ArcadeFrontEnd.ListItems, clips = clipCount;
            var seen = new List<string>(); var first = "";
            string perPage = "";
            for (int p = 0; p < pages; p++)
            {
                if (At() != p) { Fault("page " + (p + 1) + " asked, " + (At() + 1) + " shown"); break; }
                var sr = Object.FindFirstObjectByType<ScrollRect>();
                if (sr == null || sr.enabled && sr.vertical || sr.content.sizeDelta.y > sr.viewport.rect.height + 1f || Mathf.Abs(sr.content.anchoredPosition.y) > 0.5f)
                    Fault("page " + (p + 1) + " can scroll");
                var view = Box(sr.viewport); view.xMin = Mathf.Max(view.xMin, 0f); view.yMin = Mathf.Max(view.yMin, 0f); view.xMax = Mathf.Min(view.xMax, w); view.yMax = Mathf.Min(view.yMax, h);
                var boxes = new List<(Rect r, string n)>(); int rows = 0;
                foreach (var s in sr.content.GetComponentsInChildren<Selectable>())
                {
                    var b = Box((RectTransform)s.transform);
                    if (b.xMin < view.xMin - 1f || b.xMax > view.xMax + 1f || b.yMin < view.yMin - 1f || b.yMax > view.yMax + 1f) Fault("page " + (p + 1) + ": " + s.name + " is not whole on the screen, " + b + " in " + view);
                    foreach (var o in boxes) if (Mathf.Min(b.xMax, o.r.xMax) - Mathf.Max(b.xMin, o.r.xMin) > 1f && Mathf.Min(b.yMax, o.r.yMax) - Mathf.Max(b.yMin, o.r.yMin) > 1f) Fault("page " + (p + 1) + ": " + s.name + " lies on " + o.n);
                    boxes.Add((b, s.name));
                    if (!s.name.StartsWith("Btn_course_") && !s.name.StartsWith("Btn_model_")) continue;
                    if (seen.Contains(s.name)) Fault(s.name + " is there twice");
                    if (first == "") first = s.name;
                    seen.Add(s.name); rows++;
                }
                perPage += (p > 0 ? " " : "") + rows;
                if (rows == 0) Fault("page " + (p + 1) + " is empty");
                ReportClippedText(cam, where + " page " + (p + 1), w, h);
                if (p < 3 || p == pages - 1) CheckNavReach(fe, where + " page " + (p + 1));
                if (p < 3 || p == pages - 1)
                {
                    cam.Render();
                    var was = RenderTexture.active; RenderTexture.active = cam.targetTexture;
                    var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                    tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply(); RenderTexture.active = was;
                    ShotSidecar.WritePng(Path.Combine(pagesTo, "menu_" + where.Replace('/', '_') + "_page" + (p + 1) + ".png"), tex.EncodeToPNG());
                    Object.DestroyImmediate(tex);
                }
                if (p < pages - 1) Press("Btn_pager_next", (p & 1) == 1);
            }
            if (seen.Count != items) Fault(seen.Count + " rows seen, " + items + " in the list");
            if (where.Contains("courses") && DragVisit.InMenu && first != "Btn_course_" + TrackCatalog.StripId) Fault("the drag strip is not first: " + first);
            if (clipCount != clips) Fault(clipCount - clips + " words cut");
            // and back
            for (int p = pages - 1; p > 0; p--) { Press("Btn_pager_prev", (p & 1) == 1); if (At() != p - 1) { Fault("PREVIOUS on page " + (p + 1) + " leads to " + (At() + 1)); break; } }
            if (pages > 1 && (Named(first) == null || At() != 0)) Fault("back on the first page " + first + " is not there");
            // every course's own page as well: nothing on it is past the screen, no words cut
            if (where.Contains("courses_race"))
            {
                var courseF = typeof(ArcadeFrontEnd).GetField("course", BindingFlags.NonPublic | BindingFlags.Static);
                var rebuild = typeof(ArcadeFrontEnd).GetMethod("Go", F);
                int cards = 0; clips = clipCount;
                foreach (var n in seen)
                {
                    string id = n.Substring("Btn_course_".Length);
                    courseF.SetValue(null, id == TrackCatalog.StripId ? TrackCatalog.StripIndex : TrackCatalog.IndexOf(id));
                    rebuild.Invoke(fe, new object[] { "card" });
                    Canvas.ForceUpdateCanvases();
                    var sr = Object.FindFirstObjectByType<ScrollRect>();
                    if (sr == null || sr.enabled && sr.vertical || sr.content.sizeDelta.y > sr.viewport.rect.height + 1f) Fault("the page of " + id + " scrolls");
                    ReportClippedText(cam, where + " card " + id, w, h);
                    cards++;
                }
                if (clipCount != clips) Fault(clipCount - clips + " words cut on the courses' pages");
                courseF.SetValue(null, -1);
                rebuild.Invoke(fe, new object[] { "courses" });
                Canvas.ForceUpdateCanvases();
                Debug.Log("[HomePreview] " + where + " CARDS: " + cards);
            }
            Debug.Log("[HomePreview] " + where + " PAGES: " + pages + " (" + perPage + "), " + seen.Count + " of " + items + " rows, first " + first);
        }

        /// <summary>The lists alone, at the four screens (LIFE, 12-29): the courses of a race and of a time trial, the cars.</summary>
        public static void ArcadePages()
        {
            pagesTo = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots");
            Directory.CreateDirectory(pagesTo);
            clipCount = 0; pageFaults = 0;
            string only = System.Environment.GetEnvironmentVariable("PSX_ARCADE_SIZE");   // (one size alone: tablet_4x3)
            ShootArcade(pagesTo, string.IsNullOrEmpty(only) ? EditionSizes : System.Array.FindAll(EditionSizes, s => s.name == only));
            Debug.Log("[HomePreview] CLIP TOTAL " + clipCount + "  ARCADE PAGES " + (pageFaults == 0 ? "ALL OK" : pageFaults + " FAULTS"));
        }
    }
}
