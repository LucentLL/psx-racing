using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing
{
    /// <summary>
    /// THE TREE BESIDE THE WORDS (12-30). The real lamps stand 12 m in front of the line and are four to nine centimeters small: from behind the
    /// car nobody reads them, and the owner did not see what he was waiting for. While he stages, and until he has read his start, both sides of
    /// his tree hang beside the words of the HUD, lamp for lamp as the tree has them (<see cref="DragRun.Lamps"/>), his own side marked. On the
    /// driver's side of the picture: in the seat the mirror hangs on the other one. One mesh, written only when a lamp changes.
    /// </summary>
    // (the renderer REQUIRED, as Image and Text declare it: a Graphic alone makes none and draws nothing)
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class HudDragTree : MaskableGraphic
    {
        // HUD units: the frame is 480 high. Beside 480 units of words, still inside a 4:3 picture, and under the MENU button there (on a touch screen under the ACTION button)
        const float W = 66f, H = 113f, Side = 247f, Top = 56f, TouchTop = 74f, ColA = 18f, ColB = 48f, R = 6.4f, Small = 3.1f;
        static readonly float[] Rows = { 9f, 19f, 33f, 48f, 63f, 78f, 93f };
        static readonly Color32 Box = new Color32(10, 10, 12, 232), Rim = new Color32(120, 122, 130, 255), Mine = new Color32(52, 56, 68, 255), Ring = new Color32(74, 74, 80, 255);
        int shown = -1, side = -1; Text you;

        /// <summary>Every frame of the city's HUD.</summary>
        public static void Tick(Transform hud, CarController car, ref HudDragTree t)
        {
            if (!DragRun.Lamps(out var left, out var right, out int mine)) { Off(t); return; }
            if (t == null) t = Make(hud); else if (!t.gameObject.activeSelf) t.gameObject.SetActive(true);
            t.Show(left, right, mine, (ChaseCamera.Current == ChaseCamera.View.Cockpit && !DriveSide.IsRHD(car) ? 0 : 1) + (TouchControls.Showing ? 2 : 0));
        }
        public static void Off(HudDragTree t) { if (t != null && t.gameObject.activeSelf) t.gameObject.SetActive(false); }

        static HudDragTree Make(Transform hud)
        {
            var go = new GameObject("Drag tree lamps") { layer = hud.gameObject.layer }; go.transform.SetParent(hud, false);
            var t = go.AddComponent<HudDragTree>(); t.raycastTarget = false;
            var w = new GameObject("You") { layer = go.layer }; w.transform.SetParent(go.transform, false);
            t.you = w.AddComponent<SafeText>(); t.you.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); t.you.fontSize = 11; t.you.color = Color.white; t.you.alignment = TextAnchor.MiddleCenter; t.you.raycastTarget = false;
            t.you.horizontalOverflow = HorizontalWrapMode.Overflow; t.you.verticalOverflow = VerticalWrapMode.Overflow; t.you.text = "YOU"; HudOnTop.AddOutline(w);
            var r = t.you.rectTransform; r.anchorMin = r.anchorMax = new Vector2(0f, 1f); r.pivot = new Vector2(0.5f, 0.5f); r.sizeDelta = new Vector2(30f, 14f);
            HudOnTop.Apply(go); return t;
        }

        void Show(DragClock.Lamp left, DragClock.Lamp right, int mine, int at)
        {
            if (at != side)
            {
                side = at; var r = rectTransform; r.anchorMin = r.anchorMax = new Vector2(0.5f, 1f); r.pivot = new Vector2(0f, 1f); r.sizeDelta = new Vector2(W, H); r.anchoredPosition = new Vector2((at & 1) == 0 ? -Side - W : Side, at > 1 ? -TouchTop : -Top);
            }
            int key = (int)left | (int)right << 8 | mine << 16; if (key == shown) return;
            shown = key; you.rectTransform.anchoredPosition = new Vector2(mine == 0 ? ColA : ColB, -H - 8f); SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear(); if (shown < 0) return;
            Plate(vh, 0f, 0f, W, H, Rim); Plate(vh, 1f, 1f, W - 1f, H - 1f, Box); int mine = shown >> 16 & 1; float c = mine == 0 ? ColA : ColB; Plate(vh, c - 12.5f, 2.5f, c + 12.5f, H - 2.5f, Mine);
            for (int s = 0; s < 2; s++)
                for (int k = 0; k < DragClock.Lamps; k++)
                {
                    bool on = (shown >> (s * 8 + k) & 1) != 0; float x = s == 0 ? ColA : ColB; var col = DragTree.Of(k, on);
                    if (k < 2) { Disc(vh, x - 5f, Rows[k], Small, col, on); Disc(vh, x + 5f, Rows[k], Small, col, on); } else Disc(vh, x, Rows[k], R, col, on);
                }
        }
        static void Plate(VertexHelper vh, float x0, float y0, float x1, float y1, Color32 c)
        {
            int i = vh.currentVertCount; vh.AddVert(new Vector3(x0, -y1), c, Vector2.zero); vh.AddVert(new Vector3(x0, -y0), c, Vector2.zero); vh.AddVert(new Vector3(x1, -y0), c, Vector2.zero); vh.AddVert(new Vector3(x1, -y1), c, Vector2.zero);
            vh.AddTriangle(i, i + 1, i + 2); vh.AddTriangle(i, i + 2, i + 3);
        }
        static void Disc(VertexHelper vh, float x, float y, float r, Color32 c, bool on)
        {
            if (!on) Round(vh, x, y, r + 0.9f, Ring); Round(vh, x, y, on ? r + 0.9f : r, c);
        }
        static void Round(VertexHelper vh, float x, float y, float r, Color32 c)
        {
            const int N = 18; int i = vh.currentVertCount; vh.AddVert(new Vector3(x, -y), c, Vector2.zero);
            for (int k = 0; k < N; k++) { float a = 2f * Mathf.PI * k / N; vh.AddVert(new Vector3(x + r * Mathf.Sin(a), -y + r * Mathf.Cos(a)), c, Vector2.zero); }
            for (int k = 0; k < N; k++) vh.AddTriangle(i, i + 1 + k, i + 1 + (k + 1) % N);
        }
    }
}
