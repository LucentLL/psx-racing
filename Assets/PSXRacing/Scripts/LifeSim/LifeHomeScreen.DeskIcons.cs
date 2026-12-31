using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// HIS ICONS WHERE HE WANTS THEM (owner, 2026-12-31, slide 12: "I want to be able to drag shortcut icons to new locations on the computer background").
    /// Dragged with the mouse or a finger, let go they snap to the nearest free place of a loose grid; pressed without a drag they open as before. With the
    /// keys SHIFT and the arrows move the one under the cursor by a place, on the pad X and the d-pad. "Line Up Icons" in the start menu puts them all back in
    /// the row. Where one stands is kept with the career as a part of the desktop's width and height, so on another screen it stands in the same corner. Never
    /// under the taskbar, never two on one place. LAB row "deskicons".
    /// </summary>
    public partial class LifeHomeScreen
    {
        static int deskIconsOn = -1;
        public const bool DeskIconsStartOn = true;
        /// <summary>PSX_DESKICONS=1 / 0, LAB "deskicons".</summary>
        public static bool DeskIconsOn
        {
            get
            {
                if (deskIconsOn < 0) deskIconsOn = (System.Environment.GetEnvironmentVariable("PSX_DESKICONS") is string v && v.Length > 0 ? v == "1" : DeskIconsStartOn) ? 1 : 0;
                return deskIconsOn == 1;
            }
            set => deskIconsOn = value ? 1 : 0;
        }

        /// <summary>An icon is in his hand.</summary>
        bool iconHeld;
        int iconCols = 1, iconRows = 1;
        readonly Dictionary<string, Vector2Int> iconAt = new Dictionary<string, Vector2Int>();

        /// <summary>The program's icons and the bin on the grid. <paramref name="H"/>: the desktop above the taskbar.</summary>
        void PcDeskIcons(List<PcProgram> progs, float H, float icon, float cellW, float cellH, bool full)
        {
            const float GapX = 6f, GapY = 8f, Top = -8f;
            float stepX = cellW + GapX, stepY = cellH + GapY, x0 = pcDeskR.x + 2f;
            iconRows = Mathf.Max(1, Mathf.FloorToInt((H - 10f) / stepY));
            iconCols = Mathf.Max(1, Mathf.FloorToInt((pcDeskR.width - 4f + GapX) / stepX));
            stepX += Mathf.Max(0f, (pcDeskR.width - 4f + GapX - iconCols * stepX) / Mathf.Max(1, iconCols - 1));   // (the last column stands at the right edge)
            iconHeld = false;
            var all = new List<PcProgram>(progs) { new PcProgram { id = "bin", label = PcBinName, run = () => PcOpenOwn("bin") } };
            PlaceIcons(all.ConvertAll(p => p.id), S.pcIcons, iconCols, iconRows, iconAt);
            pcIconsRight = pcDeskR.x; pcBinLeft = pcDeskR.x + pcDeskR.width;
            foreach (var p in all)
            {
                var at = iconAt[p.id];
                float left = x0 + at.x * stepX, top = Top - at.y * stepY;
                // (a notice stands between the icons of the left third and those of the right one)
                if (at.x * 3 < iconCols) pcIconsRight = Mathf.Max(pcIconsRight, left + cellW); else if (at.x * 3 >= iconCols * 2) pcBinLeft = Mathf.Min(pcBinLeft, left);
                var b = PcDeskIcon(p, left, top, cellW, cellH, icon, p.id == "bin" ? (full ? "bin" : "bin0") : null);
                IconDrag(b, p.id, new Vector2(stepX, stepY));
            }
        }

        /// <summary>
        /// Everybody's place on a grid of this size: first those he put somewhere, each on the free place nearest to where he put it, the last one he moved
        /// first; then the others down the columns from the top left, as they always stood.
        /// </summary>
        public static void PlaceIcons(List<string> ids, List<string> kept, int cols, int rows, Dictionary<string, Vector2Int> into)
        {
            into.Clear();
            var taken = new HashSet<Vector2Int>();
            cols = Mathf.Max(cols, Mathf.CeilToInt(ids.Count / (float)Mathf.Max(1, rows)));   // (a very small screen: beside the edge rather than two on one place)
            if (kept != null)
                for (int k = kept.Count - 1; k >= 0; k--)
                {
                    if (!Kept(kept[k], out string id, out Vector2 part) || !ids.Contains(id) || into.ContainsKey(id)) continue;
                    var at = Free(new Vector2(part.x * (cols - 1), part.y * (rows - 1)), cols, rows, taken);
                    into[id] = at; taken.Add(at);
                }
            int n = 0;
            foreach (string id in ids)
            {
                if (into.ContainsKey(id)) continue;
                while (taken.Contains(new Vector2Int(n / rows, n % rows))) n++;
                var at = new Vector2Int(n / rows, n % rows);
                into[id] = at; taken.Add(at);
            }
        }

        static Vector2Int Free(Vector2 want, int cols, int rows, HashSet<Vector2Int> taken)
        {
            var best = Vector2Int.zero; float least = float.MaxValue;
            for (int c = 0; c < cols; c++)
                for (int r = 0; r < rows; r++)
                {
                    var at = new Vector2Int(c, r);
                    float d = (new Vector2(c, r) - want).sqrMagnitude;
                    if (d < least && !taken.Contains(at)) { least = d; best = at; }
                }
            return best;
        }

        static bool Kept(string row, out string id, out Vector2 part)
        {
            id = ""; part = default;
            int cut = (row ?? "").IndexOf(':'), comma = (row ?? "").IndexOf(',');
            if (cut < 1 || comma < cut) return false;
            id = row.Substring(0, cut);
            bool ok = float.TryParse(row.Substring(cut + 1, comma - cut - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out float x) &
                      float.TryParse(row.Substring(comma + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out float y);
            part = new Vector2(Mathf.Clamp01(x), Mathf.Clamp01(y));
            return ok;
        }

        /// <summary>He put this one there: a place that is taken gives the nearest free one.</summary>
        void PutIcon(string id, Vector2 want)
        {
            var taken = new HashSet<Vector2Int>();
            foreach (var kv in iconAt) if (kv.Key != id) taken.Add(kv.Value);
            var at = Free(want, iconCols, iconRows, taken);
            if (iconAt.TryGetValue(id, out var was) && was == at) return;
            // Everybody keeps the place he sees them in: the first move writes them all down.
            iconAt[id] = at;
            S.pcIcons.Clear();
            foreach (var kv in iconAt) if (kv.Key != id) S.pcIcons.Add(Row(kv.Key, kv.Value));
            S.pcIcons.Add(Row(id, at));
            LifeSimManager.Save();
            string Row(string who, Vector2Int c) => string.Format(CultureInfo.InvariantCulture, "{0}:{1:0.###},{2:0.###}", who,
                iconCols > 1 ? c.x / (float)(iconCols - 1) : 0f, iconRows > 1 ? c.y / (float)(iconRows - 1) : 0f);
        }

        /// <summary>"Line Up Icons": the row they came in.</summary>
        void PcLineUp()
        {
            pcStart = false;
            S.pcIcons.Clear();
            LifeSimManager.Save();
            Rebuild();
        }

        void IconDrag(Button b, string id, Vector2 step)
        {
            var rt = (RectTransform)b.transform;
            Vector2 from = default, home = rt.anchoredPosition;
            var d = b.gameObject.AddComponent<PcDrag>();
            d.begin = p =>
            {
                if (!PcPoint(p, out from)) return false;
                iconHeld = true;
                rt.SetAsLastSibling();
                return true;
            };
            d.move = p =>
            {
                if (!PcPoint(p, out var at)) return;
                Vector2 to = home + at - from;
                float w = rt.sizeDelta.x * 0.5f, y0 = -(iconRows - 1) * step.y - 8f;
                rt.anchoredPosition = new Vector2(Mathf.Clamp(to.x, pcDeskR.x + w, pcDeskR.x + pcDeskR.width - w), Mathf.Clamp(to.y, y0, -4f));
            };
            d.end = () =>
            {
                var c = iconAt[id]; Vector2 by = rt.anchoredPosition - home;
                focusAfterRebuild = b.gameObject.name.Replace("Btn_", "");
                PutIcon(id, new Vector2(c.x + by.x / step.x, c.y - by.y / step.y));
                iconHeld = false;
                Rebuild();
            };
            var keys = b.gameObject.AddComponent<PcIconKeys>();
            keys.move = way => { var c = iconAt[id]; focusAfterRebuild = b.gameObject.name.Replace("Btn_", ""); PutIconBeside(id, c, way); Rebuild(); };
        }

        /// <summary>One place on, over whoever stands there.</summary>
        void PutIconBeside(string id, Vector2Int from, Vector2Int way)
        {
            for (var at = from + way; at.x >= 0 && at.y >= 0 && at.x < iconCols && at.y < iconRows; at += way)
            {
                bool free = true;
                foreach (var kv in iconAt) if (kv.Value == at && kv.Key != id) free = false;
                if (free) { PutIcon(id, at); return; }
            }
        }
    }

    /// <summary>SHIFT and the arrows, or X and the d-pad: the icon under the cursor goes a place on, and the cursor with it. After the button's own OnMove, as ShowroomBrowseKeys.</summary>
    public sealed class PcIconKeys : MonoBehaviour, IMoveHandler
    {
        public System.Action<Vector2Int> move;

        public void OnMove(AxisEventData e)
        {
            var kb = UnityEngine.InputSystem.Keyboard.current; var pad = UnityEngine.InputSystem.Gamepad.current;
            if (move == null || !(kb != null && kb.shiftKey.isPressed || pad != null && pad.buttonWest.isPressed)) return;
            if (e.selectedObject != gameObject) e.selectedObject = gameObject;
            e.Use();
            move(e.moveDir == MoveDirection.Left ? Vector2Int.left : e.moveDir == MoveDirection.Right ? Vector2Int.right : e.moveDir == MoveDirection.Up ? new Vector2Int(0, -1) : new Vector2Int(0, 1));
        }
    }
}
