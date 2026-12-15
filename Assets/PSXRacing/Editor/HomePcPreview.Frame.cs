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

        struct FrameRow { public string label, size; public float range; public string rangeOf; public int pagers, screens; public string moved, reach; public bool reachBad; public int clipped, ellipses, texts; public string clipFirst; }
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
                bool next = Letters(raw) == "NEXT" || Letters(raw) == "PAGEDOWN" || Letters(raw) == "NEXTCAR";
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
                // The dealer's site (part B) is drawn straight on the window: everything of it is frame
                // but the page's content, whose objects are named Lot... (cards, a car's lines, its bars).
                if (GameObject.Find("PcDealerMark") != null)
                {
                    var ord = new Dictionary<string, int>();
                    for (int i = 0; i < body.childCount; i++)
                    {
                        if (!(body.GetChild(i) is RectTransform rt) || !rt.gameObject.activeInHierarchy) continue;
                        string nm = rt.gameObject.name;
                        if (nm.StartsWith("Lot")) continue;
                        ord.TryGetValue(nm, out int k);
                        ord[nm] = k + 1;
                        d["pc:" + nm + ":" + k] = ScreenRect(cam, rt);
                    }
                }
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
            // (A showroom stage is drawn at its panel's pixel size: again, now that the page is laid out.)
            foreach (var v in All<CarViewer>()) if (v != null && v.Studio) v.RenderNow();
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

        /// <summary>
        /// THE CLIPPED-TEXT MEASURE (part B; the owner's rule: no text may clip). Every word on the
        /// screen, by its drawn glyphs: (1) a glyph outside the screen or outside a mask over it;
        /// (2) a text whose own box cut it (fewer characters drawn than it holds). Returns how many
        /// texts fail; names the first. Also counts the lines cut on purpose with an ellipsis.
        /// </summary>
        static int ClippedTexts(Camera cam, out string first, out int ellipses, out int measured)
        {
            first = null; ellipses = 0; measured = 0;
            int n = 0;
            foreach (var t in All<Text>())
            {
                if (t == null || !t.isActiveAndEnabled || string.IsNullOrEmpty(t.text) || t.color.a < 0.02f) continue;
                string s = t.text;
                if (s.EndsWith("â€¦") || s.EndsWith("...")) { ellipses++; if (frameEllipsisLog) Debug.Log("[Frame] ELLIPSIS '" + s + "'"); }
                var gen = t.cachedTextGenerator;
                var verts = gen.verts;
                if (verts == null || verts.Count == 0) continue;
                measured++;
                string why = null;
                if (s.IndexOf('<') < 0 && gen.characterCountVisible < s.TrimEnd().Length) why = "cut by its own box";
                else
                {
                    float ppu = Mathf.Max(0.01f, t.pixelsPerUnit);
                    Vector2 lo = new Vector2(float.MaxValue, float.MaxValue), hi = new Vector2(float.MinValue, float.MinValue);
                    for (int i = 0; i + 3 < verts.Count; i += 4)
                    {
                        // (a space's quad has no size: it is not ink)
                        Vector2 a = verts[i].position, c = verts[i + 2].position;
                        if (Mathf.Abs(a.x - c.x) < 0.01f || Mathf.Abs(a.y - c.y) < 0.01f) continue;
                        lo = Vector2.Min(lo, Vector2.Min(a, c)); hi = Vector2.Max(hi, Vector2.Max(a, c));
                    }
                    if (lo.x > hi.x) continue;
                    Vector2 p0 = cam.WorldToScreenPoint(t.transform.TransformPoint(lo / ppu));
                    Vector2 p1 = cam.WorldToScreenPoint(t.transform.TransformPoint(hi / ppu));
                    var r = Rect.MinMaxRect(Mathf.Min(p0.x, p1.x), Mathf.Min(p0.y, p1.y), Mathf.Max(p0.x, p1.x), Mathf.Max(p0.y, p1.y));
                    var area = VisibleArea(cam, t.transform);
                    const float Tol = 2f;
                    if (r.xMin < area.xMin - Tol || r.xMax > area.xMax + Tol || r.yMin < area.yMin - Tol || r.yMax > area.yMax + Tol)
                        why = "outside its view by " + Mathf.Max(Mathf.Max(area.xMin - r.xMin, r.xMax - area.xMax), Mathf.Max(area.yMin - r.yMin, r.yMax - area.yMax)).ToString("0.#") + " px";
                }
                if (why == null) continue;
                n++;
                if (first == null) first = "'" + (s.Length > 28 ? s.Substring(0, 28) : s).Replace('\n', ' ') + "' " + why;
            }
            return n;
        }

        /// <summary>Name every line cut with an ellipsis (on for the dealer's pages).</summary>
        static bool frameEllipsisLog;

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
            bool paperLot = label.StartsWith("computer_paper_");
            bool dealer = (label.StartsWith("computer_dealer_") && GameObject.Find("PcDealerMark") != null) || paperLot;
            string[] captions = addCar ? new[] { "BACK", "ALL", "JPN", "USA", "EUR", "SORT*" } : null;

            Canvas.ForceUpdateCanvases();
            frameEllipsisLog = dealer;
            var row = new FrameRow { label = label, size = size, rangeOf = "", reach = "n/a" };
            row.range = ScrollRange(out row.rangeOf);
            row.pagers = CountPagers();
            var frame0 = FrameRects(cam, screen, captions);

            // His screen: the first screen of the page; and the page scrolled to its end where it can scroll.
            // (The dealer's pages: the first screen at every size.)
            if (dealer && !owner) FrameSnap(cam, Path.Combine(dir, "frame_" + label + "_" + size + "_p1.png"));
            if (owner && (addCar || dealer || row.range > 0.5f || NextButton() != null))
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
            var lotSeen = new HashSet<string>();
            int lotCards = 0, lotPics = 0;
            void Count()
            {
                var body = BodyOf(screen);
                int n = 0;
                // (every word on this screen, measured for clipping)
                int clip = ClippedTexts(cam, out string clipFirst, out int ell, out int meas);
                row.clipped += clip;
                row.ellipses += ell;
                row.texts += meas;
                if (row.clipFirst == null) row.clipFirst = clipFirst;
                if (dealer && body != null)
                    foreach (var tr in body.GetComponentsInChildren<Transform>(false))
                    {
                        string nm = tr.gameObject.name;
                        if (nm.StartsWith("Lot_") || nm.StartsWith("LotCar_")) { lotSeen.Add(nm); lotCards++; }
                        else if (nm == "LotPic" || nm == "ShowroomView")
                        {
                            var raw = tr.GetComponent<RawImage>();
                            if (raw != null && raw.texture != null && raw.color.a > 0.5f) lotPics++;
                        }
                    }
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
                        if (addCar && (nm.StartsWith("Car_") || cap.Contains(" hp "))) { carRows++; cars.Add(nm.StartsWith("Car_") ? nm : cap); }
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
                if (dealer && owner && turns <= 2) FrameSnap(cam, Path.Combine(dir, "frame_" + label + "_p" + (turns + 1) + ".png"));
                if (sigs.Count == before) { controlsSum = int.MinValue; break; }   // the same screen again: a NEXT that leads nowhere
            }
            row.screens = turns + 1;

            if (dealer)
            {
                var st = LifeSimManager.State;
                int want = st == null ? -1 : paperLot ? (st.newspaper != null ? st.newspaper.Count : 0) : st.dealerLot != null ? st.dealerLot.Count : -1;
                row.reach = lotSeen.Count + "/" + want + " cars, " + lotPics + "/" + lotCards + " pictures";
                row.reachBad = lotSeen.Count != want || lotPics != lotCards;
            }
            else if (addCar)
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
                      " frame=" + (row.moved ?? "same") + " reach=" + row.reach + (row.reachBad ? " SHORT" : "") +
                      " clipped=" + row.clipped + (row.clipped > 0 ? " (" + row.clipFirst + ")" : "") + " ellipses=" + row.ellipses + " texts=" + row.texts);
        }

        public static void CaptureFrame1214()
        {
            frameRows.Clear();
            sweepSizes = FrameSizes;
            sweepProbe = FrameProbe;
            try { CaptureNoScroll3(); }
            finally { sweepSizes = null; sweepProbe = null; }

            int scroll = 0, twoPagers = 0, moved = 0, reachBad = 0, turned = 0, clippedPairs = 0, clippedTexts = 0, ellipses = 0;
            long texts = 0;
            var order = new List<string>();
            var by = new Dictionary<string, List<FrameRow>>();
            foreach (var r in frameRows)
            {
                if (r.range > 0.5f) scroll++;
                if (r.pagers > 1) twoPagers++;
                if (r.moved != null) moved++;
                if (r.reachBad) reachBad++;
                if (r.screens > 1) turned++;
                if (r.clipped > 0) clippedPairs++;
                clippedTexts += r.clipped;
                ellipses += r.ellipses;
                texts += r.texts;
                if (!by.TryGetValue(r.label, out var l)) { by[r.label] = l = new List<FrameRow>(); order.Add(r.label); }
                l.Add(r);
            }
            foreach (string label in order)
            {
                var l = by[label];
                string ranges = "", screens = "", reach = "";
                int pagers = 0; string mv = null; bool bad = false;
                string clips = "", clipFirst = null; int ell = 0;
                foreach (var r in l)
                {
                    clips += (clips.Length > 0 ? " " : "") + r.clipped;
                    if (clipFirst == null && r.clipped > 0) clipFirst = r.size + ": " + r.clipFirst;
                    ell += r.ellipses;
                    ranges += (ranges.Length > 0 ? " " : "") + r.range.ToString("0");
                    screens += (screens.Length > 0 ? " " : "") + r.screens;
                    pagers = Mathf.Max(pagers, r.pagers);
                    if (r.moved != null && mv == null) mv = r.moved;
                    bad |= r.reachBad;
                    reach = r.reach;
                }
                Debug.Log("[Frame] TABLE " + label + " | range " + ranges + " | pagers " + pagers + " | screens " + screens +
                          " | frame " + (mv ?? "same") + " | reach " + reach + (bad ? " SHORT" : "") +
                          " | clipped " + clips + (clipFirst != null ? " (" + clipFirst + ")" : "") + " | ellipses " + ell);
            }
            Debug.Log("[Frame] SUMMARY pairs=" + frameRows.Count + " (pages " + order.Count + " x sizes " + FrameSizes.Length + ") SCROLL>0=" + scroll +
                      " TWO_PAGERS=" + twoPagers + " FRAME_MOVED=" + moved + " REACH_SHORT=" + reachBad + " pairs_with_more_than_one_screen=" + turned +
                      " OFF_SCREEN_AT_REST=" + noScrollFails.Count + " TEXT_CLIPPED_PAIRS=" + clippedPairs + " (texts " + clippedTexts + " of " + texts +
                      " measured) ELLIPSES=" + ellipses);
        }
    }
}
