using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using PSXRacing;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ROUND MENUS-1214 (owner, 2026-12-14, after PC119): "I'm still able to
    /// scroll down in many menus ... 23 pages of cars, but I can only view two
    /// of them ... The information should cycle without move the viewing area."
    /// Round COMPUTER 3's check measured only "no control off screen with the
    /// page at rest", on the FIRST screen of every page. This one walks every
    /// page's NEXT to its end, at four sizes, and measures the rule he wants:
    ///   (a) SCROLL RANGE: every ScrollRect that can move, content minus view. Above zero is a fault.
    ///   (b) THE FRAME: the header, the BACK strip, the pager's row, the page's title line (and a
    ///       page's named frame buttons) hold the same rectangles on every screen of the page.
    ///   (c) ONE PAGER: never two NEXT / MORE (n / m) controls on a screen.
    ///   (d) REACHABILITY: the rows met over the walk are as many as the data holds
    ///       (ADD ANY CAR: the catalog's cars for the origin; a cut page: every control it built).
    ///   HomePcPreview.CaptureFrame1214 -> Screenshots/noscroll3 (frame_*.png = this check's own pictures);
    ///   the log's [Frame] ROW / TABLE / SUMMARY lines.
    /// It names no member of this round's code (names and fields by reflection), so the same file
    /// measures the base for the OLD numbers.
    /// </summary>
    public static partial class HomePcPreview
    {
        static readonly (string name, int w, int h)[] FrameSizes =
        {
            ("phone_wide", 1998, 891),
            ("landscape_16x9", 1280, 720),
            ("tablet_4x3", 1024, 768),
            // His 2000 x 1093 screenshots are the WINDOW, title bar and all: the game's own picture in them is
            // 2000 x 1069, which is past 1.85 to 1 and so takes the large (handheld) column - five car rows
            // a page, as his pictures show. 2000 x 1093 itself would lay out the small desktop column.
            ("owner_2000x1069", 2000, 1069),
        };

        /// <summary>Set by CaptureFrame1214: the sweep of CaptureNoScroll3 then runs at these sizes with this probe as well.</summary>
        static (string name, int w, int h)[] sweepSizes;
        static System.Action<LifeHomeScreen, string> sweepProbe;

        struct FrameRow { public string label, size; public float range; public string rangeOf; public int pagers, screens; public string moved, reach; public bool reachBad; }
        static readonly List<FrameRow> frameRows = new List<FrameRow>();

        static string Letters(string s)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char c in s ?? "") if (char.IsLetter(c)) sb.Append(char.ToUpperInvariant(c));
            return sb.ToString();
        }

        static string Caption(Component c)
        {
            var t = c != null ? c.GetComponentInChildren<Text>(false) : null;
            return t != null ? t.text ?? "" : "";
        }

        static T[] All<T>() where T : Object => Object.FindObjectsByType<T>();

        static float ScrollRange(out string of)
        {
            float range = 0f; of = "";
            foreach (var sr in All<ScrollRect>())
            {
                if (sr == null || !sr.isActiveAndEnabled || !sr.vertical || sr.content == null) continue;
                var vp = sr.viewport != null ? sr.viewport : (RectTransform)sr.transform;
                float r = sr.content.rect.height - vp.rect.height;
                if (r > range) { range = r; of = sr.gameObject.name; }
            }
            return range;
        }

        /// <summary>Things that turn a list or a page on this screen: NEXT, or MORE (n / m).</summary>
        static int CountPagers()
        {
            var seen = new HashSet<Transform>();
            foreach (var t in All<Text>())
            {
                if (t == null || !t.isActiveAndEnabled) continue;
                string raw = t.text ?? "";
                bool next = Letters(raw) == "NEXT" || Letters(raw) == "PAGEDOWN";
                bool more = raw.StartsWith("MORE") && raw.Contains(" / ");
                if (next || more) seen.Add(t.transform.parent != null ? t.transform.parent : t.transform);
            }
            return seen.Count;
        }

        static Button NextButton()
        {
            Button byCaption = null;
            foreach (var b in All<Button>())
            {
                if (b == null || !b.isActiveAndEnabled || !b.IsInteractable()) continue;
                if (b.gameObject.name == "Btn_pager_next" || b.gameObject.name == "Btn_PAGE DOWN") return b;
                if (Letters(Caption(b)) == "NEXT") byCaption = b;
            }
            return byCaption;
        }

        static RectTransform BodyOf(LifeHomeScreen screen)
        {
            var f = typeof(LifeHomeScreen).GetField("body", BindingFlags.NonPublic | BindingFlags.Instance);
            return f != null ? f.GetValue(screen) as RectTransform : null;
        }

        static int StaticInt(string name)
        {
            var f = typeof(LifeHomeScreen).GetField(name, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static);
            return f != null && f.FieldType == typeof(int) ? (int)f.GetValue(null) : int.MinValue;
        }

        /// <summary>The rectangles that may not move when a page turns.</summary>
        static Dictionary<string, Rect> FrameRects(Camera cam, LifeHomeScreen screen, string[] captions)
        {
            var d = new Dictionary<string, Rect>();
            foreach (string root in new[] { "Header", "Tabs" })
            {
                var go = GameObject.Find(root);
                if (go == null) continue;
                int i = 0;
                foreach (var g in go.GetComponentsInChildren<Graphic>(false))
                    d[root + ":" + (i++) + ":" + g.gameObject.name] = ScreenRect(cam, g.rectTransform);
            }
            foreach (string n in new[] { "Btn_pager_prev", "Btn_pager_next", "PagerWhere" })
            {
                var go = GameObject.Find(n);
                if (go != null) d["pager:" + n] = ScreenRect(cam, (RectTransform)go.transform);
            }
            // The page's title line: the topmost row of the body when it is words, not a control.
            var body = BodyOf(screen);
            if (body != null)
            {
                RectTransform top = null; float topY = float.NegativeInfinity;
                for (int i = 0; i < body.childCount; i++)
                {
                    if (!(body.GetChild(i) is RectTransform rt) || !rt.gameObject.activeInHierarchy) continue;
                    if (rt.anchorMin.y < 0.999f || rt.anchorMax.y < 0.999f) continue;
                    float y = rt.anchoredPosition.y + rt.sizeDelta.y * (1f - rt.pivot.y);
                    if (y > topY) { topY = y; top = rt; }
                }
                if (top != null && top.GetComponentInChildren<Selectable>(false) == null && top.sizeDelta.y <= 64f && Caption(top).Length > 0)
                    d["title:" + Caption(top)] = ScreenRect(cam, top);
                // The computer: a page in a box (PcPageView / EvPageView). Everything of the window but the
                // box's content is frame: the title bar, the address, the bar and its buttons, the box itself.
                if (GameObject.Find("PcPageView") != null || GameObject.Find("EvPageView") != null)
                    for (int i = 0; i < body.childCount; i++)
                        if (body.GetChild(i) is RectTransform rt && rt.gameObject.activeInHierarchy)
                            d["pc:" + i + ":" + rt.gameObject.name] = ScreenRect(cam, rt);
            }
            if (captions != null)
                foreach (var b in All<Button>())
                {
                    if (b == null || !b.isActiveAndEnabled) continue;
                    string c = Caption(b);
                    foreach (string want in captions)
                        if (c == want || (want.EndsWith("*") && c.StartsWith(want.TrimEnd('*')))) d["btn:" + want] = ScreenRect(cam, (RectTransform)b.transform);
                }
            return d;
        }

        static string FrameDiff(Dictionary<string, Rect> a, Dictionary<string, Rect> b)
        {
            foreach (var kv in a)
            {
                if (!b.TryGetValue(kv.Key, out var r)) return kv.Key + " GONE";
                var o = kv.Value;
                if (Mathf.Abs(o.xMin - r.xMin) > 0.75f || Mathf.Abs(o.xMax - r.xMax) > 0.75f ||
                    Mathf.Abs(o.yMin - r.yMin) > 0.75f || Mathf.Abs(o.yMax - r.yMax) > 0.75f)
                    return kv.Key + " MOVED (px: left " + (r.xMin - o.xMin).ToString("0.#") + " right " + (r.xMax - o.xMax).ToString("0.#") +
                           " bottom " + (r.yMin - o.yMin).ToString("0.#") + " top " + (r.yMax - o.yMax).ToString("0.#") + ")";
            }
            return null;
        }

        static void FrameSnap(Camera cam, string path)
        {
            var rtex = cam.targetTexture;
            if (rtex == null) return;
            Canvas.ForceUpdateCanvases();
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rtex;
            var tex = new Texture2D(rtex.width, rtex.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rtex.width, rtex.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        static bool OriginIs(string origin, string filter)
        {
            if (string.IsNullOrEmpty(filter)) return true;
            if (filter != "eur") return origin == filter;
            return origin == "ger" || origin == "gbr" || origin == "fra" || origin == "ita" || origin == "eur";
        }

        static void FrameProbe(LifeHomeScreen screen, string where)
        {
            var camGo = GameObject.Find("PreviewCam");
            var cam = camGo != null ? camGo.GetComponent<Camera>() : null;
            if (cam == null) return;
            int slash = where.IndexOf('/');
            string label = where.Substring(0, slash), size = where.Substring(slash + 1);
            bool owner = size.StartsWith("owner");
            string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "noscroll3");
            bool addCar = label.StartsWith("debug_addcar_");
            string[] captions = addCar ? new[] { "BACK", "ALL", "JPN", "USA", "EUR", "SORT*" } : null;

            Canvas.ForceUpdateCanvases();
            var row = new FrameRow { label = label, size = size, rangeOf = "", reach = "n/a" };
            row.range = ScrollRange(out row.rangeOf);
            row.pagers = CountPagers();
            var frame0 = FrameRects(cam, screen, captions);

            // His screen: the first screen of the page; and the page scrolled to its end where it can scroll.
            if (owner && (addCar || row.range > 0.5f || NextButton() != null))
            {
                FrameSnap(cam, Path.Combine(dir, "frame_" + label + "_p1.png"));
                if (row.range > 0.5f)
                {
                    var moved = new List<ScrollRect>();
                    foreach (var sr in All<ScrollRect>())
                        if (sr != null && sr.isActiveAndEnabled && sr.vertical && sr.content != null) { sr.verticalNormalizedPosition = 0f; moved.Add(sr); }
                    FrameSnap(cam, Path.Combine(dir, "frame_" + label + "_scrolled.png"));
                    foreach (var sr in moved) sr.verticalNormalizedPosition = 1f;
                    Canvas.ForceUpdateCanvases();
                }
            }

            // ---- the walk: NEXT to the end ----
            int built = StaticInt("PagerBuilt"), head = StaticInt("PagerHead"), items = StaticInt("PagerItems");
            int controlsSum = 0, itemsSum = 0, carRows = 0;
            var cars = new HashSet<string>();
            var sigs = new HashSet<string>();
            void Count()
            {
                var body = BodyOf(screen);
                int n = 0;
                var sig = new System.Text.StringBuilder();
                // (What tells one screen from the next: every word on it. A screen of reading matter has no control of its own.)
                if (body != null)
                    foreach (var t in body.GetComponentsInChildren<Text>(false)) sig.Append(t.text).Append('\n');
                if (body != null)
                    foreach (var s in body.GetComponentsInChildren<Selectable>(false))
                    {
                        string nm = s.gameObject.name;
                        string cap = Caption(s);
                        if (nm == "Btn_pager_prev" || nm == "Btn_pager_next") continue;
                        n++;
                        if (addCar && cap.Contains(" hp ")) { carRows++; cars.Add(nm.StartsWith("Car_") ? nm : cap); }
                    }
                controlsSum += n;
                int shown = StaticInt("PagerItemsShown");
                if (shown > 0) itemsSum += shown;
                sigs.Add(sig.ToString());
            }
            Count();
            int turns = 0;
            while (turns < 90)
            {
                var next = NextButton();
                if (next == null) break;
                int before = sigs.Count;
                next.onClick.Invoke();
                Canvas.ForceUpdateCanvases();
                turns++;
                string of;
                float r = ScrollRange(out of);
                if (r > row.range) { row.range = r; row.rangeOf = of; }
                row.pagers = Mathf.Max(row.pagers, CountPagers());
                if (row.moved == null) row.moved = FrameDiff(frame0, FrameRects(cam, screen, captions));
                Count();
                if (sigs.Count == before) { controlsSum = int.MinValue; break; }   // the same screen again: a NEXT that leads nowhere
            }
            row.screens = turns + 1;

            if (addCar)
            {
                string org = label.Contains("_jpn_") ? "jpn" : label.Contains("_usa_") ? "usa" : label.Contains("_eur_") ? "eur" : "";
                int want = 0;
                foreach (var c in CarCatalog.All) if (OriginIs(c.origin, org)) want++;
                row.reach = cars.Count + "/" + want + " cars (" + carRows + " rows)";
                row.reachBad = cars.Count != want || carRows != want;
            }
            else if (turns > 0 && items > 0)
            {
                row.reach = itemsSum + "/" + items + " list rows";
                row.reachBad = itemsSum != items;
            }
            else if (turns > 0 && built > 0 && head >= 0)
            {
                int got = controlsSum - head * turns;
                row.reach = got + "/" + built + " controls";
                row.reachBad = got != built;
            }
            else if (turns > 0) row.reach = "not counted (" + controlsSum + " controls met)";

            frameRows.Add(row);
            Debug.Log("[Frame] ROW " + where + " screens=" + row.screens + " range=" + row.range.ToString("0.#") +
                      (row.range > 0.5f ? " of " + row.rangeOf : "") + " pagers=" + row.pagers +
                      " frame=" + (row.moved ?? "same") + " reach=" + row.reach + (row.reachBad ? " SHORT" : ""));
        }

        public static void CaptureFrame1214()
        {
            frameRows.Clear();
            sweepSizes = FrameSizes;
            sweepProbe = FrameProbe;
            try { CaptureNoScroll3(); }
            finally { sweepSizes = null; sweepProbe = null; }

            int scroll = 0, twoPagers = 0, moved = 0, reachBad = 0, turned = 0;
            var order = new List<string>();
            var by = new Dictionary<string, List<FrameRow>>();
            foreach (var r in frameRows)
            {
                if (r.range > 0.5f) scroll++;
                if (r.pagers > 1) twoPagers++;
                if (r.moved != null) moved++;
                if (r.reachBad) reachBad++;
                if (r.screens > 1) turned++;
                if (!by.TryGetValue(r.label, out var l)) { by[r.label] = l = new List<FrameRow>(); order.Add(r.label); }
                l.Add(r);
            }
            foreach (string label in order)
            {
                var l = by[label];
                string ranges = "", screens = "", reach = "";
                int pagers = 0; string mv = null; bool bad = false;
                foreach (var r in l)
                {
                    ranges += (ranges.Length > 0 ? " " : "") + r.range.ToString("0");
                    screens += (screens.Length > 0 ? " " : "") + r.screens;
                    pagers = Mathf.Max(pagers, r.pagers);
                    if (r.moved != null && mv == null) mv = r.moved;
                    bad |= r.reachBad;
                    reach = r.reach;
                }
                Debug.Log("[Frame] TABLE " + label + " | range " + ranges + " | pagers " + pagers + " | screens " + screens +
                          " | frame " + (mv ?? "same") + " | reach " + reach + (bad ? " SHORT" : ""));
            }
            Debug.Log("[Frame] SUMMARY pairs=" + frameRows.Count + " (pages " + order.Count + " x sizes " + FrameSizes.Length + ") SCROLL>0=" + scroll +
                      " TWO_PAGERS=" + twoPagers + " FRAME_MOVED=" + moved + " REACH_SHORT=" + reachBad + " pairs_with_more_than_one_screen=" + turned +
                      " OFF_SCREEN_AT_REST=" + noScrollFails.Count);
        }
    }
}
