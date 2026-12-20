using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace PSXRacing
{
    /// <summary>
    /// Gamepad and keyboard navigation for the runtime-built menus.
    ///
    /// The menus were mouse- and touch-only, and not because the input module
    /// was missing: <c>InputSystemUIInputModule</c> assigns its default action
    /// set when it is added, so Navigate/Submit/Cancel were being generated the
    /// whole time. They had nowhere to go. UGUI routes a navigation event to the
    /// CURRENTLY SELECTED object, and nothing in this game ever selected
    /// anything — so with a pad in hand every screen was inert.
    ///
    /// Three parts, and all of them are needed:
    ///   * a CREATION-ORDER chain (<see cref="Column"/>), wired the instant a
    ///     page is built. It is never wrong about which controls exist, only
    ///     about where they are, and it is what makes the page live on the
    ///     frame it appears.
    ///   * a GEOMETRIC grid (<see cref="Grid"/>), which replaces that chain one
    ///     frame later, once the layout system has resolved the rects. Creation
    ///     order is reading order only while a page is one control per line: a
    ///     fault row is a caption and then DIY / MECH / DLR side by side, so
    ///     the chain walked DOWN through three buttons that share a line —
    ///     reported as "going sideways instead of down when I press down", and
    ///     as taking ten presses to cross a page with four faults on it.
    ///     Measuring is only safe once the rects exist, which is exactly what
    ///     <see cref="MenuNavWatch"/> waits for; measuring in the build frame is
    ///     the stale-rect trap that has broken this UI's layout twice.
    ///   * <see cref="MenuNavWatch"/> itself, which keeps a selection alive (a
    ///     mouse click on empty space clears it, and a cleared selection is a
    ///     dead pad) and scrolls the selected row into view.
    /// </summary>
    public static class MenuNav
    {
        /// <summary>
        /// Every navigable control under <paramref name="root"/>, in creation
        /// order. Non-interactable entries are skipped: this UI disables a
        /// button by passing a null handler, and letting the cursor land on
        /// "RACED TODAY — SLEEP FIRST" would read as the pad being stuck.
        /// </summary>
        public static List<Selectable> Collect(Transform root)
        {
            var found = new List<Selectable>();
            if (root == null) return found;
            root.GetComponentsInChildren(false, found);
            for (int i = found.Count - 1; i >= 0; i--)
                if (found[i] == null || !found[i].IsInteractable()) found.RemoveAt(i);
            return found;
        }

        /// <summary>Chain a vertical list: up/down walk it, and it wraps at both
        /// ends so a long list is reachable from either direction.</summary>
        public static void Column(IList<Selectable> items, bool wrap = true)
        {
            if (items == null || items.Count == 0) return;
            for (int i = 0; i < items.Count; i++)
            {
                var nav = new Navigation { mode = Navigation.Mode.Explicit };
                if (i > 0) nav.selectOnUp = items[i - 1];
                else if (wrap && items.Count > 1) nav.selectOnUp = items[items.Count - 1];
                if (i < items.Count - 1) nav.selectOnDown = items[i + 1];
                else if (wrap && items.Count > 1) nav.selectOnDown = items[0];
                items[i].navigation = nav;
            }
        }

        /// <summary>Chain a horizontal row (the tab bar). Always wraps — a tab
        /// strip that stops at the ends makes the far tab feel unreachable.</summary>
        public static void Row(IList<Selectable> items)
        {
            if (items == null || items.Count == 0) return;
            for (int i = 0; i < items.Count; i++)
            {
                var nav = new Navigation { mode = Navigation.Mode.Explicit };
                nav.selectOnLeft = items[(i - 1 + items.Count) % items.Count];
                nav.selectOnRight = items[(i + 1) % items.Count];
                items[i].navigation = nav;
            }
        }

        // ==============================================================
        //  Geometric grid
        // ==============================================================

        /// <summary>
        /// True once every control in <paramref name="items"/> has a resolved
        /// rect, i.e. the layout system has run at least once since they were
        /// created. An unresolved rect reports zero size, and grouping controls
        /// into lines by a position that is still (0,0) puts the whole page on
        /// one line — which is worse than the creation-order chain, not better.
        /// </summary>
        public static bool RectsResolved(IList<Selectable> items)
        {
            if (items == null) return false;
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i] == null) continue;
                var rt = items[i].transform as RectTransform;
                if (rt == null) return false;
                if (rt.rect.width <= 1f || rt.rect.height <= 1f) return false;
            }
            return true;
        }

        /// <summary>
        /// Split a set of controls into the LINES they actually occupy on
        /// screen, top to bottom, each ordered left to right.
        ///
        /// Two controls share a line when their centres are vertically closer
        /// than half the shorter one is tall. That tolerance is derived rather
        /// than fixed because these menus mix 40-unit repair buttons with
        /// 62-unit primary actions, and a constant that suits one splits the
        /// other in two.
        /// </summary>
        public static List<List<Selectable>> Lines(IList<Selectable> items)
        {
            var lines = new List<List<Selectable>>();
            if (items == null || items.Count == 0) return lines;

            var sorted = new List<Selectable>(items);
            sorted.RemoveAll(s => s == null || !(s.transform is RectTransform));
            // Top of the screen first. World space is safe here: these canvases
            // are axis-aligned overlays, so world Y is screen Y up to a scale.
            sorted.Sort((a, b) => CentreY(b).CompareTo(CentreY(a)));

            foreach (var s in sorted)
            {
                var line = lines.Count > 0 ? lines[lines.Count - 1] : null;
                if (line != null && SameLine(line[line.Count - 1], s)) line.Add(s);
                else lines.Add(new List<Selectable> { s });
            }
            foreach (var line in lines)
                line.Sort((a, b) => CentreX(a).CompareTo(CentreX(b)));
            return lines;
        }

        static float CentreY(Selectable s)
        {
            var rt = (RectTransform)s.transform;
            return rt.TransformPoint(rt.rect.center).y;
        }

        static float CentreX(Selectable s)
        {
            var rt = (RectTransform)s.transform;
            return rt.TransformPoint(rt.rect.center).x;
        }

        static float WorldHeight(Selectable s)
        {
            var rt = (RectTransform)s.transform;
            return Mathf.Abs(rt.rect.height * rt.lossyScale.y);
        }

        /// <summary>One canvas unit in world units. The floors and slacks below were written as world units on
        /// overlay canvases, where a world unit is about a pixel; on the computer's CRT (the house menu's canvas fed
        /// to the modelled PC, PcModel) the whole canvas is a world unit or two high, so a "4" put every desktop
        /// icon on one line - DOWN went nowhere and the pad could not walk the icons (owner, 2026-12-19, slide 12).
        /// Measured in the canvas's own units they mean the same on every canvas.</summary>
        static float Unit(Selectable s) => Mathf.Max(1e-6f, Mathf.Abs(((RectTransform)s.transform).lossyScale.y));

        static bool SameLine(Selectable a, Selectable b)
        {
            float tol = Mathf.Max(4f * Unit(a), Mathf.Min(WorldHeight(a), WorldHeight(b)) * 0.5f);
            return Mathf.Abs(CentreY(a) - CentreY(b)) <= tol;
        }

        /// <summary>
        /// Wire a page as the two-dimensional thing it is: left/right walk the
        /// controls on one line, up/down walk the COLUMN the cursor is in.
        ///
        /// Down is not "the next line", it is "the next line THIS column appears
        /// on", and the difference is the whole point. MAIN is two columns: the
        /// race on the left, the day on the right. Stepping to the next line
        /// regardless of column meant pressing down on FREE ROAM — with SLEEP
        /// sitting directly under it on screen, one greyed-out shift button
        /// between — threw the cursor across the page to "TIME >" in the left
        /// column, because that row happens to be the next thing down in Y.
        /// SLEEP was still reachable, one more press later, but not by any route
        /// a player would find: reported as being unable to get to it at all.
        /// Lines with nothing in this column are skipped, so a column reads as
        /// the list it looks like.
        ///
        /// A column that runs out wraps to its own top rather than spilling into
        /// the neighbouring one, for the same reason: crossing columns is what
        /// left/right is for.
        ///
        /// Left/right deliberately do NOT wrap. Wrapping a three-button repair
        /// row means pressing left on DIY throws the cursor to DLR at the far
        /// side of the page, which reads as being flung rather than moved. The
        /// tab bar wraps because it is a strip you cycle; a page is not.
        ///
        /// They DO fall out of the line when the line has nothing that way —
        /// see <see cref="NearestInDirection"/>. Wiring left/right strictly
        /// within a line assumes the page's columns are combed into rows, and
        /// MAIN is not: the race column steps in 44s and 100s while the day
        /// column steps in 48s and 76s, so the two touched on exactly one
        /// accidental pair of buttons (GET IN CAR at y -220 and the clock-in
        /// row at -235, 15 apart under a 23 tolerance). On a day the shop is
        /// shut that button carries a null handler, Collect drops it as
        /// non-interactable, and the ONLY bridge between the two halves of the
        /// page went with it — the left column became an island the pad could
        /// not leave and, because the cursor starts there, usually could not
        /// leave FROM. Reported as "I have to be on clock in to go left" and
        /// "on race track I can't go right".
        /// </summary>
        public static void Grid(IList<Selectable> items)
        {
            var lines = Lines(items);
            for (int r = 0; r < lines.Count; r++)
            {
                var line = lines[r];
                for (int c = 0; c < line.Count; c++)
                {
                    var nav = new Navigation { mode = Navigation.Mode.Explicit };
                    if (c > 0) nav.selectOnLeft = line[c - 1];
                    else nav.selectOnLeft = NearestInDirection(items, line[c], -1);
                    if (c < line.Count - 1) nav.selectOnRight = line[c + 1];
                    else nav.selectOnRight = NearestInDirection(items, line[c], 1);
                    nav.selectOnUp = StepColumn(lines, r, -1, line[c]);
                    nav.selectOnDown = StepColumn(lines, r, 1, line[c]);
                    line[c].navigation = nav;
                }
            }
        }

        /// <summary>
        /// The nearest control CLEARLY to one side of <paramref name="from"/>,
        /// used only when its own line has nothing that way.
        ///
        /// "Clearly" means no horizontal overlap at all: a wide banner sitting
        /// above a narrow button is not to its left, and treating it as such is
        /// how a fallback turns into the flinging the header comment rejects.
        /// Vertical distance is weighted three to one and then CAPPED at four
        /// times the taller control, so the answer is always the neighbouring
        /// column at roughly this height — never something at the far end of a
        /// long page that merely happens to be sideways.
        /// </summary>
        static Selectable NearestInDirection(IList<Selectable> all, Selectable from, int dir)
        {
            if (all == null || from == null) return null;
            float fx = CentreX(from), fy = CentreY(from);
            float fMin = MinX(from), fMax = MaxX(from);
            Selectable best = null;
            float bestScore = float.MaxValue;
            for (int i = 0; i < all.Count; i++)
            {
                var s = all[i];
                if (s == null || s == from || !(s.transform is RectTransform)) continue;
                float slack = Unit(from);   // one canvas unit (see Unit)
                if (dir < 0 ? MaxX(s) > fMin + slack : MinX(s) < fMax - slack) continue;
                float dy = Mathf.Abs(CentreY(s) - fy);
                if (dy > Mathf.Max(WorldHeight(s), WorldHeight(from)) * 4f) continue;
                float score = Mathf.Abs(CentreX(s) - fx) + dy * 3f;
                if (score < bestScore) { bestScore = score; best = s; }
            }
            return best;
        }

        /// <summary>
        /// The control one step up or down IN THE SAME COLUMN as
        /// <paramref name="from"/>: the first line that way carrying anything
        /// horizontally overlapping it, wrapping round the page once before
        /// giving up.
        ///
        /// The fallback matters as much as the rule. A control that overlaps
        /// nothing anywhere — a lone wide banner, a button in a column of one —
        /// takes the old nearest-in-the-adjacent-line answer rather than
        /// becoming a vertical dead end, because a dead end is the bug this is
        /// fixing and it would be perverse to introduce a new one.
        /// </summary>
        static Selectable StepColumn(List<List<Selectable>> lines, int row, int step, Selectable from)
        {
            for (int i = 1; i <= lines.Count; i++)
            {
                int r = row + step * i;
                // One wrap, and never back onto the line we started from.
                r = ((r % lines.Count) + lines.Count) % lines.Count;
                if (r == row) break;
                var hit = OverlappingInLine(lines[r], from);
                if (hit != null) return hit;
            }
            int adj = row + step;
            if (adj >= 0 && adj < lines.Count) return NearestInLine(lines[adj], CentreX(from));
            if (lines.Count > 1)
                return NearestInLine(lines[step > 0 ? 0 : lines.Count - 1], CentreX(from));
            return null;
        }

        /// <summary>The control on <paramref name="line"/> whose horizontal
        /// extent overlaps <paramref name="from"/>'s, nearest first when several
        /// do — which is what a row of three repair buttons under one wide
        /// caption needs.</summary>
        static Selectable OverlappingInLine(List<Selectable> line, Selectable from)
        {
            float aMin = MinX(from), aMax = MaxX(from), x = CentreX(from);
            Selectable best = null;
            float bestD = float.MaxValue;
            foreach (var s in line)
            {
                if (MaxX(s) <= aMin || MinX(s) >= aMax) continue;
                float d = Mathf.Abs(CentreX(s) - x);
                if (d < bestD) { bestD = d; best = s; }
            }
            return best;
        }

        static float MinX(Selectable s)
        {
            var rt = (RectTransform)s.transform;
            return CentreX(s) - Mathf.Abs(rt.rect.width * rt.lossyScale.x) * 0.5f;
        }

        static float MaxX(Selectable s)
        {
            var rt = (RectTransform)s.transform;
            return CentreX(s) + Mathf.Abs(rt.rect.width * rt.lossyScale.x) * 0.5f;
        }

        static Selectable NearestInLine(List<Selectable> line, float x)
        {
            Selectable best = null;
            float bestD = float.MaxValue;
            foreach (var s in line)
            {
                float d = Mathf.Abs(CentreX(s) - x);
                if (d < bestD) { bestD = d; best = s; }
            }
            return best;
        }

        /// <summary>
        /// Join a tab row to the body beneath it in CREATION order: DOWN off any
        /// tab enters the body at its first control, UP off that control returns
        /// to <paramref name="activeTab"/> — the tab you are actually on, not the
        /// first one, so the cursor comes back where it left.
        ///
        /// Measures nothing, so it is safe in the frame the page is built.
        /// <see cref="JoinLines"/> replaces it once the rects exist.
        /// </summary>
        public static void Join(IList<Selectable> row, IList<Selectable> column, Selectable activeTab)
        {
            if (row == null || column == null || column.Count == 0) return;
            Selectable up = activeTab != null ? activeTab : (row.Count > 0 ? row[0] : null);
            for (int i = 0; i < row.Count; i++)
            {
                var nav = row[i].navigation;
                nav.selectOnDown = column[0];
                // And back the other way — see JoinLines for why this line is
                // not optional.
                nav.selectOnUp = column[column.Count - 1];
                row[i].navigation = nav;
            }
            var first = column[0].navigation;
            first.selectOnUp = up;
            column[0].navigation = first;
            var last = column[column.Count - 1].navigation;
            last.selectOnDown = up;
            column[column.Count - 1].navigation = last;
        }

        /// <summary>
        /// The same join, done properly once the layout has resolved.
        ///
        /// Works in LINES rather than in a flat list, because a body whose top
        /// row is three buttons wide has three controls that must all lead back
        /// up to the tabs, and only one of them is <c>column[0]</c> — and
        /// because DOWN from a tab should land under that tab rather than at
        /// the left edge of the page.
        ///
        /// Never call this in the frame the page was built: it measures.
        /// </summary>
        public static void JoinLines(IList<Selectable> row, IList<Selectable> column, Selectable activeTab)
        {
            if (row == null || column == null || column.Count == 0) return;
            var lines = Lines(column);
            if (lines.Count == 0) return;
            Selectable up = activeTab != null ? activeTab : (row.Count > 0 ? row[0] : null);

            for (int i = 0; i < row.Count; i++)
            {
                var nav = row[i].navigation;
                nav.selectOnDown = NearestInLine(lines[0], CentreX(row[i]));
                // THE WRAP HAS TO CLOSE IN BOTH DIRECTIONS.
                //
                // Row builds each tab's Navigation fresh with left/right only,
                // so up and down start null and Explicit mode does no
                // fallback; the loop below then overwrites the LAST line's
                // selectOnDown with the tab bar. So down off the bottom of the
                // page reached the tabs and one more down reached the top of
                // the body, while up off the tabs reached nothing at all —
                // "when I press up it doesn't put me back to the bottom".
                nav.selectOnUp = NearestInLine(lines[lines.Count - 1], CentreX(row[i]));
                row[i].navigation = nav;
            }

            foreach (var s in lines[0])
            {
                var nav = s.navigation;
                nav.selectOnUp = up;
                s.navigation = nav;
            }
            // Wrapping past the bottom would jump the cursor back over the whole
            // page; landing on the tab bar instead matches how the last row
            // reads on screen. Unconditional, so a single-line page can also be
            // left downwards and not only upwards.
            foreach (var s in lines[lines.Count - 1])
            {
                var nav = s.navigation;
                nav.selectOnDown = up;
                s.navigation = nav;
            }
        }

        /// <summary>Select a control, tolerating a null EventSystem (the editor
        /// preview tools build these screens with no event system at all).</summary>
        public static void Select(Selectable s)
        {
            if (s == null || EventSystem.current == null) return;
            EventSystem.current.SetSelectedGameObject(s.gameObject);
        }

        /// <summary>The control the cursor is on, if it is under
        /// <paramref name="root"/>. Null covers both "nothing selected" and
        /// "selected something else", which callers restoring a cursor across a
        /// rebuild treat alike.</summary>
        public static Selectable Selected(Transform root)
        {
            var es = EventSystem.current;
            if (es == null || es.currentSelectedGameObject == null) return null;
            var s = es.currentSelectedGameObject.GetComponent<Selectable>();
            if (s == null) return null;
            if (root != null && !s.transform.IsChildOf(root)) return null;
            return s;
        }

        /// <summary>Attach (or reuse) the watchdog on a menu root.</summary>
        public static MenuNavWatch Watch(GameObject host, Selectable fallback)
        {
            if (host == null) return null;
            var w = host.GetComponent<MenuNavWatch>();
            if (w == null) w = host.AddComponent<MenuNavWatch>();
            w.fallback = fallback;
            return w;
        }

        /// <summary>
        /// Ask the watchdog to re-wire this page geometrically as soon as the
        /// layout system has resolved its rects.
        ///
        /// The creation-order chain the caller has already installed stays live
        /// until then, so the page is navigable on the frame it appears and
        /// simply becomes more correct one frame later.
        /// </summary>
        public static void Defer(MenuNavWatch watch, IList<Selectable> row,
                                 IList<Selectable> column, Selectable activeTab)
        {
            if (watch == null) return;
            watch.SetPending(row, column, activeTab);
        }

        // ==============================================================
        //  Scrolling on through a page (owner, 2026-11-14)
        // ==============================================================

        /// <summary>
        /// PSX_NAV_SCROLL=0: UP and DOWN only ever move the cursor, as before
        /// (a press at the last control of a long page wraps to the top).
        /// </summary>
        public static bool ScrollOn = System.Environment.GetEnvironmentVariable("PSX_NAV_SCROLL") != "0";

        /// <summary>Every UP / DOWN the scroll rule handled, for the preview
        /// tools' navigation log. Null in the game.</summary>
        public static System.Action<string> Trace;

        /// <summary>The vertical ScrollRect whose CONTENT holds
        /// <paramref name="t"/>, or null (a control on a fixed strip or footer
        /// sits beside a scroll area, not in it).</summary>
        public static ScrollRect ScrollOf(Transform t)
        {
            var s = t != null ? t.GetComponentInParent<ScrollRect>() : null;
            if (s == null || !s.vertical || s.content == null || !t.IsChildOf(s.content)) return null;
            return s;
        }

        /// <summary>
        /// "ON CONTROLLER, I CAN'T SCROLL DOWN TO SEE THE CAR FAULTS. IT SENDS
        /// ME BACK TO THE TOP OF THE SCREEN INSTEAD OF SCROLLING DOWN" (owner,
        /// 2026-11-14). A pad only scrolls by moving to a control, so words
        /// below the last control - the car page's fault list when no repair
        /// can be booked - were unreachable, and DOWN there wrapped.
        ///
        /// The rule, for a press that the graph sent from <paramref name="from"/>
        /// to <paramref name="to"/> (null: nowhere): DOWN scrolls the page half
        /// a viewport instead of moving when (a) the move would leave the page
        /// or wrap back up while page remains below the viewport, or (b) more
        /// than that half viewport of page lies hidden between the viewport's
        /// bottom and the control it would reach. UP mirrors it. The cursor
        /// stays where it is while the page scrolls; at the end the graph's
        /// own move (the wrap included) stands. The same rule for every page:
        /// it acts on any control inside a ScrollRect's content.
        /// Returns true when it scrolled (the caller keeps the cursor).
        /// </summary>
        public static bool ScrollInstead(ScrollRect scroll, Selectable from, Selectable to, int dir)
        {
            if (!ScrollOn || scroll == null || from == null || scroll.content == null) return false;
            var content = scroll.content;
            var viewport = scroll.viewport != null ? scroll.viewport : (RectTransform)scroll.transform;
            float viewH = viewport.rect.height;
            float scrollable = content.rect.height - viewH;
            if (viewH <= 1f || scrollable <= 1f) return false;
            float cur = Mathf.Clamp01(1f - scroll.verticalNormalizedPosition) * scrollable;
            float step = Mathf.Max(60f, viewH * 0.5f);

            float fromTop = Depth(content, from, out float fromBottom);
            bool toInside = to != null && to != from && to.transform.IsChildOf(content);
            float toTop = 0f, toBottom = 0f;
            if (toInside) toTop = Depth(content, to, out toBottom);

            // A cursor the page has scrolled away from (by these presses, or
            // the wheel) is scrolled back to first, a step at a time, before
            // it moves: the words between are what the press is for.
            float want;
            if (dir > 0)
            {
                if (scrollable - cur <= 1f) return false;
                bool leaves = !toInside || toTop < fromTop - 1f;
                bool cursorBelow = fromTop >= cur + viewH - 1f;
                if (!leaves && !cursorBelow && toTop - (cur + viewH) <= step) return false;
                want = cur + step;
            }
            else
            {
                if (cur <= 1f) return false;
                bool leaves = !toInside || toTop > fromTop + 1f;
                bool cursorAbove = fromBottom <= cur + 1f;
                if (!leaves && !cursorAbove && cur - toBottom <= step) return false;
                want = cur - step;
            }
            want = Mathf.Clamp(want, 0f, scrollable);
            scroll.StopMovement();
            scroll.verticalNormalizedPosition = 1f - want / scrollable;
            Trace?.Invoke((dir > 0 ? "DOWN" : "UP") + " on " + from.name + ": page scrolled " +
                          cur.ToString("0") + " -> " + want.ToString("0") + " of " + scrollable.ToString("0") +
                          " (the graph said " + (to != null && to != from ? to.name : "nowhere") + ")");
            return true;
        }

        /// <summary>Distance from the content's top edge down to the control's
        /// top edge (returned) and bottom edge, in content units.</summary>
        static float Depth(RectTransform content, Selectable s, out float bottom)
        {
            var rt = (RectTransform)s.transform;
            var c = new Vector3[4];
            rt.GetWorldCorners(c);
            float top = content.rect.yMax - content.InverseTransformPoint(c[1]).y;
            bottom = content.rect.yMax - content.InverseTransformPoint(c[0]).y;
            return top;
        }

        /// <summary>
        /// Did the player just ask to move around a menu? Used to decide whether
        /// a lost selection should be restored — restoring it on any frame at
        /// all would fight a mouse user, who clears the selection deliberately
        /// every time they click the background.
        /// </summary>
        public static bool NavigationRequested()
        {
            var pad = Gamepad.current;
            if (pad != null)
            {
                if (pad.dpad.up.wasPressedThisFrame || pad.dpad.down.wasPressedThisFrame ||
                    pad.dpad.left.wasPressedThisFrame || pad.dpad.right.wasPressedThisFrame ||
                    pad.buttonSouth.wasPressedThisFrame) return true;
                Vector2 stick = pad.leftStick.ReadValue();
                if (stick.sqrMagnitude > 0.36f) return true;
            }
            var kb = Keyboard.current;
            if (kb != null &&
                (kb.upArrowKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame ||
                 kb.leftArrowKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame ||
                 kb.tabKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame))
                return true;
            return false;
        }
    }

    /// <summary>
    /// Keeps a menu usable from a pad once it has been built: re-wires the
    /// navigation graph geometrically once the rects exist, restores a lost
    /// selection, and keeps the selected control on screen.
    /// </summary>
    public class MenuNavWatch : MonoBehaviour
    {
        public Selectable fallback;

        GameObject lastSelected;

        List<Selectable> pendingRow;
        List<Selectable> pendingColumn;
        Selectable pendingActive;
        /// <summary>Frames spent waiting for the rects. A page whose controls
        /// never resolve (an inactive canvas, a preview harness that runs no
        /// layout pass at all) must not keep re-measuring for the rest of the
        /// scene.</summary>
        int waited;

        public void SetPending(IList<Selectable> row, IList<Selectable> column, Selectable activeTab)
        {
            pendingRow = row != null ? new List<Selectable>(row) : null;
            pendingColumn = column != null ? new List<Selectable>(column) : null;
            pendingActive = activeTab;
            waited = 0;
            applied = null;
        }

        /// <summary>Run once the geometric graph is in (a page's own links on
        /// top of it, such as the NEW GAME plans' DOWN to NEXT). Cleared by
        /// every <see cref="SetPending"/>, so it belongs to one page.</summary>
        public System.Action applied;

        void Update()
        {
            var es = EventSystem.current;
            if (es == null || fallback == null) return;

            var cur = es.currentSelectedGameObject;
            bool alive = cur != null && cur.activeInHierarchy;
            if (!alive && MenuNav.NavigationRequested() && fallback.IsActive())
                es.SetSelectedGameObject(fallback.gameObject);
        }

        void LateUpdate()
        {
            ApplyPending();

            var es = EventSystem.current;
            if (es == null) return;
            var cur = es.currentSelectedGameObject;
            if (cur == lastSelected) return;
            lastSelected = cur;
            if (cur == null) return;

            // Safe to measure here and only here: LateUpdate runs after the
            // layout the build frame queued, so these rects are resolved.
            var scroll = cur.GetComponentInParent<ScrollRect>();
            if (scroll != null)
            {
                EnsureVisible(scroll, cur.GetComponent<RectTransform>());
                // UP / DOWN on it scroll on through the page (MenuNav.ScrollInstead).
                if (MenuNav.ScrollOn && MenuNav.ScrollOf(cur.transform) != null &&
                    cur.GetComponent<MenuNavScroll>() == null)
                    cur.AddComponent<MenuNavScroll>();
            }
            else
            {
                // On the fixed strip above the page: show the page's top, or a
                // pad has no way to read the heading it has just passed. A
                // footer BELOW the page (the settings menu's BACK) leaves the
                // page where it is: it is reached from the last row, and
                // throwing the list back to its top there read as a jump.
                scroll = cur.transform.root.GetComponentInChildren<ScrollRect>();
                if (scroll != null && !(MenuNav.ScrollOn && BelowView(scroll, cur.transform as RectTransform)))
                    scroll.verticalNormalizedPosition = 1f;
            }
        }

        static bool BelowView(ScrollRect scroll, RectTransform rt)
        {
            var vp = scroll.viewport != null ? scroll.viewport : scroll.transform as RectTransform;
            if (vp == null || rt == null) return false;
            var a = new Vector3[4];
            var b = new Vector3[4];
            vp.GetWorldCorners(a);
            rt.GetWorldCorners(b);
            return b[1].y <= a[0].y + 1f;   // its top at or under the viewport's bottom
        }

        /// <summary>
        /// Swap the creation-order chain for a graph built from where the
        /// controls actually ended up, on the first frame that is possible.
        /// </summary>
        void ApplyPending()
        {
            if (pendingColumn == null) return;
            pendingColumn.RemoveAll(s => s == null);
            if (pendingRow != null) pendingRow.RemoveAll(s => s == null);
            if (pendingColumn.Count == 0) { pendingColumn = null; pendingRow = null; return; }

            if (!MenuNav.RectsResolved(pendingColumn))
            {
                // Ten frames is a sixth of a second and far longer than the one
                // frame this normally takes; past that the page is not going to
                // resolve and the creation-order chain remains the answer.
                if (++waited > 10) { pendingColumn = null; pendingRow = null; }
                return;
            }

            MenuNav.Grid(pendingColumn);
            if (pendingRow != null && pendingRow.Count > 0)
                MenuNav.JoinLines(pendingRow, pendingColumn, pendingActive);
            pendingColumn = null;
            pendingRow = null;
            applied?.Invoke();
        }

        /// <summary>
        /// Scroll the minimum amount that brings <paramref name="target"/> fully
        /// inside the viewport. Centring instead would make every step down a
        /// long list re-scroll the whole page, which reads as the list moving
        /// rather than the cursor.
        /// </summary>
        public static void EnsureVisible(ScrollRect scroll, RectTransform target)
        {
            if (scroll == null || target == null) return;
            var content = scroll.content;
            var viewport = scroll.viewport != null ? scroll.viewport
                                                   : scroll.GetComponent<RectTransform>();
            if (content == null || viewport == null) return;

            float viewH = viewport.rect.height;
            float scrollable = content.rect.height - viewH;
            if (scrollable <= 1f) return;

            // Distance from the content's top edge down to the target's edges.
            Vector3 centreWorld = target.TransformPoint(target.rect.center);
            Vector2 local = content.InverseTransformPoint(centreWorld);
            float contentTopLocal = content.rect.yMax;
            float top = contentTopLocal - (local.y + target.rect.height * 0.5f);
            float bottom = contentTopLocal - (local.y - target.rect.height * 0.5f);

            float current = Mathf.Clamp01(1f - scroll.verticalNormalizedPosition) * scrollable;
            const float Pad = 24f;
            float want = current;
            if (top - Pad < current) want = top - Pad;
            else if (bottom + Pad > current + viewH) want = bottom + Pad - viewH;

            // THE FIRST AND LAST CONTROLS TAKE THE PAGE TO ITS ENDS. A pad only
            // scrolls by moving to a control, so words above the first one or
            // below the last could never be brought back into view (owner: "I
            // can't move to the top of a car's Parts + Tuning menu"). Only when the
            // control can still be seen from there: a page whose first or only
            // row sits below the fold keeps the row on screen and takes the page
            // to whichever end it can (the strip shows the top).
            bool above = false, below = false;
            foreach (var s in content.GetComponentsInChildren<Selectable>(false))
            {
                if (!s.IsInteractable() || s.transform == target) continue;
                float y = content.InverseTransformPoint(
                    s.transform.TransformPoint(((RectTransform)s.transform).rect.center)).y;
                if (y > local.y + target.rect.height * 0.5f) above = true;
                else if (y < local.y - target.rect.height * 0.5f) below = true;
            }
            if (!above && bottom + Pad <= viewH) want = 0f;
            else if (!below && top - Pad >= scrollable) want = scrollable;

            want = Mathf.Clamp(want, 0f, scrollable);
            scroll.verticalNormalizedPosition = 1f - want / scrollable;
        }
    }

    /// <summary>
    /// On a control inside a scrolling page (added by <see cref="MenuNavWatch"/>
    /// when the cursor first lands on it): UP / DOWN scroll on through the page
    /// where moving would skip words or wrap (<see cref="MenuNav.ScrollInstead"/>).
    ///
    /// It runs AFTER the control's own Selectable.OnMove - components answer an
    /// event in the order they were added - so the graph has already moved the
    /// cursor; when the page should scroll instead, the cursor is put back on
    /// this control in the same frame (nothing is drawn in between). The graph
    /// itself is never changed: every test that reads a control's
    /// navigation still reads the page's real layout.
    /// </summary>
    [DisallowMultipleComponent]
    public class MenuNavScroll : MonoBehaviour, IMoveHandler
    {
        public void OnMove(AxisEventData e)
        {
            if (e == null || !MenuNav.ScrollOn) return;
            if (e.moveDir != MoveDirection.Down && e.moveDir != MoveDirection.Up) return;
            var self = GetComponent<Selectable>();
            var scroll = MenuNav.ScrollOf(transform);
            if (self == null || scroll == null) return;
            var now = e.selectedObject;
            var to = now != null ? now.GetComponent<Selectable>() : null;
            if (!MenuNav.ScrollInstead(scroll, self, to, e.moveDir == MoveDirection.Down ? 1 : -1)) return;
            if (now != gameObject) e.selectedObject = gameObject;
            e.Use();
        }
    }
}
