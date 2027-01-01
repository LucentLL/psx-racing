using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// THE QUESTION BEFORE SOMETHING BOOKED IS SKIPPED (life148-1228; the owner, 2026-12-28: "There should be a confirmation
    /// prompt before skipping Events or obligations like Car Meets or Work Shift").
    ///
    /// One prompt for every press that moves the clock, wherever it is pressed: the house menu, the bed, the lift in the
    /// garage, the line at the end of the street, the pause menu's way home. It says WHAT is missed and WHAT IT COSTS
    /// (<see cref="SkipAsk"/>) and offers two answers, the cursor on the one that misses nothing. With nothing on the
    /// calendar it is never seen: the press does what it always did.
    ///
    /// A window of its own over whatever drew the button (house, street, pause menu). While it is up the world stands
    /// still and every key is its own (<see cref="Blocks"/>, which <see cref="PauseMenu.IsOpen"/> says as well).
    /// </summary>
    public class SkipPrompt : MonoBehaviour
    {
        /// <summary>Over the pause menu (200), under the settings and the bench (210).</summary>
        public const int Order = 205;
        /// <summary>PSX_SKIPASK=0: never asks (the long unattended runs, which press these buttons with nobody there).</summary>
        public static bool On = System.Environment.GetEnvironmentVariable("PSX_SKIPASK") != "0";

        /// <summary>The self test listens here: what would be asked, in place of the window.</summary>
        public static System.Action<List<SkipAsk.Miss>, Doing, System.Action> Asked;

        public static SkipPrompt Up { get; private set; }
        static int closedAt = -1;
        /// <summary>It is up, or was closed by a press of this very frame: that press is nobody else's.</summary>
        public static bool Blocks => Up != null || closedAt == Time.frameCount;

        /// <summary>What the press would do, in the words of the question.</summary>
        public struct Doing
        {
            /// <summary>"SLEEP THROUGH {0}?"</summary>
            public string ask;
            /// <summary>What takes the time: "A NAP. YOU ARE UP AT NOON."</summary>
            public string line;
            /// <summary>The two answers: "SLEEP ANYWAY", "STAY UP".</summary>
            public string yes, no;
            /// <summary>Errands that are one trip share their yes ("drive", "bench"); others are their own.</summary>
            public string group;
        }

        /// <summary>Anything but sleep: "MISS ROOKIE - RACE 1 OF 2?", and what takes the block ("THE RIDE THERE").</summary>
        public static Doing Takes(string what, string yes, string group = "", string no = "NOT NOW", int blocks = 1) =>
            new Doing { ask = "MISS {0}?", line = what + (blocks > 1 ? " CAN TAKE " + blocks + " BLOCKS OF THE DAY" : " TAKES THIS BLOCK OF THE DAY"), yes = yes, no = no, group = group };

        /// <summary>The legs of one trip: out of the town, to the start line, home again. Asked once.</summary>
        public static Doing Driving(string what, string yes, string no = "NOT NOW") => Takes(what, yes, "drive", no);

        public static Doing Sleeping(LifeState s) =>
            new Doing { ask = "SLEEP THROUGH {0}?", line = LifeRules.SleepCaption(s), yes = "SLEEP ANYWAY", no = "STAY UP", group = "sleep" };

        /// <summary>
        /// THE ONE FUNCTION, in front of everything that takes time: <c>if (SkipPrompt.Ask(...)) return;</c>
        /// False: nothing is booked in the next <paramref name="blocks"/> blocks (or he has said yes to it already), go on.
        /// True: the question is up and nothing may happen yet; <paramref name="go"/> runs when he says yes,
        /// <paramref name="not"/> when he does not.
        /// </summary>
        public static bool Ask(LifeState s, int blocks, Doing d, System.Action go, string attending = null, System.Action not = null)
        {
            return Put(s, On ? SkipAsk.Open(s, blocks, d.group, attending) : null, d, go, not);
        }
        /// <summary>The same question about something that is on no list of the calendar (the drag event he is in the middle of).</summary>
        public static bool Put(LifeState s, List<SkipAsk.Miss> list, Doing d, System.Action go, System.Action not = null)
        {
            if (list == null || list.Count == 0) return false;
            if (Up != null) return true;   // (one question at a time)
            if (Asked != null) { Asked(list, d, go); return true; }
            if (!Application.isPlaying) return false;   // (the page checks of the editor: nobody can answer there)
            var p = new GameObject("SkipPrompt").AddComponent<SkipPrompt>();
            p.s = s; p.list = list; p.d = d; p.go = go; p.not = not;
            Up = p;
            p.cursorOn = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            p.Hold();
            p.Build();
            return true;
        }

        LifeState s;
        List<SkipAsk.Miss> list;
        Doing d;
        System.Action go, not;
        Canvas canvas;
        Button safe, sure;
        bool closed;
        /// <summary>The button that was pressed: the cursor goes back to it after a no.</summary>
        GameObject cursorOn;

        // ---------------- the world stands still ----------------
        bool stopped, soundWas;
        float scaleWas;
        OnFoot.FirstPersonWalk walk;
        OnFoot.FootInteractor hands;
        bool looking;
        CursorLockMode lockWas; bool cursorWas;

        void Hold()
        {
            // The house menu has no clock to stop. A street has: the car, the walker, the sound (as the pause menu does it).
            walk = OnFoot.FirstPersonWalk.Current;
            stopped = walk != null || RaceManager.Instance != null || City.CityMode.Instance != null;
            if (!stopped) return;
            scaleWas = Time.timeScale; soundWas = AudioListener.pause;
            Time.timeScale = 0f; AudioListener.pause = true;
            bool head = CockpitLook.HoldsPointer;   // (the cockpit's mouse look takes the pointer again by itself)
            lockWas = head ? CursorLockMode.None : Cursor.lockState; cursorWas = head || Cursor.visible;
            if (walk != null) { looking = walk.MouseCaptured; walk.enabled = false; }
            hands = FindAnyObjectByType<OnFoot.FootInteractor>();
            if (hands != null && hands.enabled) hands.enabled = false; else hands = null;
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
        }

        void Release()
        {
            if (!stopped) return;
            stopped = false;
            Time.timeScale = scaleWas; AudioListener.pause = soundWas;
            if (hands != null) hands.enabled = true;
            if (walk != null) { walk.enabled = true; if (looking) walk.TakePointer(); }
            else { Cursor.lockState = lockWas; Cursor.visible = cursorWas; }
        }

        // ---------------- the window ----------------

        void Build()
        {
            MenuKit.EnsureEventSystem();
            canvas = MenuKit.Canvas(transform, "SkipPromptCanvas", Order);
            Draw(canvas);
        }

        float drawnH;
        int drawnW;

        void Draw(Canvas on)
        {
            for (int i = on.transform.childCount - 1; i >= 0; i--) { var o = on.transform.GetChild(i).gameObject; o.SetActive(false); if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }
            drawnH = MenuKit.DesignHeight; drawnW = Screen.width;
            Paint(on.transform, list, d, () => Answer(true), () => Answer(false), out sure, out safe);
            MenuNav.Select(safe);
        }

        /// <summary>The window itself, on any canvas (the page pictures draw it too).</summary>
        public static void Paint(Transform on, List<SkipAsk.Miss> list, Doing d, UnityEngine.Events.UnityAction yes, UnityEngine.Events.UnityAction no,
                                 out Button sure, out Button safe)
        {
            const int Shown = 3;   // (three need the whole of a phone's screen; the rest are counted)
            var shade = MenuKit.Panel(on, "SkipShade", new Color(0.02f, 0.02f, 0.03f, 0.84f));
            shade.GetComponent<Image>().raycastTarget = true;   // nothing under it takes a click

            Canvas.ForceUpdateCanvases();
            float wide = ((RectTransform)on).rect.width; if (wide < 200f) wide = MenuKit.DesignHeight * 16f / 9f;
            float w = Mathf.Min(wide - 40f, 820f), pad = 26f, l = -w * 0.5f + pad, inner = w - pad * 2f;
            var mid = new Vector2(0.5f, 0.5f);
            var box = MenuKit.Rect(on, "SkipBox", mid, mid, Vector2.zero, new Vector2(w, 100f), new Color(0.10f, 0.10f, 0.13f, 1f));
            box.GetComponent<Image>().raycastTarget = true;
            var top = new Vector2(0.5f, 1f);
            MenuKit.Rect(box, "SkipRule", top, top, Vector2.zero, new Vector2(w, 3f), MenuKit.Accent).GetComponent<Image>().raycastTarget = false;

            float y = -20f;
            // the question, whole: smaller type before a second line, a second line before anything is cut
            var t = MenuKit.Label(box, SkipAsk.Title(list, d.ask), MenuKit.Head, top, new Vector2(l, y), TextAnchor.UpperLeft, MenuKit.Accent, inner, 40f, bold: true);
            t.name = "SkipTitle";
            while (t.fontSize > 24 && t.preferredWidth > inner) t.fontSize--;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            float th = Mathf.Ceil(t.preferredHeight) + 2f;
            t.rectTransform.pivot = new Vector2(0f, 1f); t.rectTransform.sizeDelta = new Vector2(inner, th);
            y -= th + 4f;
            if (!string.IsNullOrEmpty(d.line))
            {
                MenuKit.Para(box, d.line, MenuKit.Tiny, top, new Vector2(l, y), out float lh, TextAnchor.UpperLeft, MenuKit.Dim, inner);
                y -= lh + 4f;
            }
            y -= 8f;
            for (int i = 0; i < list.Count && i < Shown; i++)
            {
                var m = list[i];
                var row = MenuKit.Rect(box, "SkipRow", top, top, new Vector2(0f, y), new Vector2(inner, 60f), new Color(1f, 1f, 1f, 0.055f));
                row.GetComponent<Image>().raycastTarget = false;
                float rl = -inner * 0.5f + 14f, rw = inner - 28f, ry = -9f;
                var when = MenuKit.Label(row, m.when, MenuKit.Tiny, top, new Vector2(inner * 0.5f - 14f, ry), TextAnchor.UpperRight, MenuKit.Dim, rw, 26f);
                float ww = Mathf.Ceil(when.preferredWidth);
                var name = MenuKit.Label(row, m.name, 22, top, new Vector2(rl, ry), TextAnchor.UpperLeft, Color.white, rw, 28f, bold: true);
                if (name.preferredWidth > rw - ww - 18f)
                {
                    // a long name keeps its line, the date takes the next
                    while (name.fontSize > MenuKit.MinLabelSize && name.preferredWidth > rw) name.fontSize--;
                    ry -= 28f;
                    when.alignment = TextAnchor.UpperLeft; when.rectTransform.pivot = new Vector2(0f, 1f);
                    when.rectTransform.anchoredPosition = new Vector2(rl, ry);
                    ry -= 26f;
                }
                else ry -= 30f;
                MenuKit.Para(row, m.cost, MenuKit.Tiny, top, new Vector2(rl, ry), out float ch, TextAnchor.UpperLeft, new Color(1f, 0.72f, 0.58f), rw);
                ry -= ch + 9f;
                row.sizeDelta = new Vector2(inner, -ry);
                y += ry - 8f;
            }
            if (list.Count > Shown)
            {
                MenuKit.Label(box, "AND " + (list.Count - Shown) + " MORE", MenuKit.Tiny, top, new Vector2(l, y), TextAnchor.UpperLeft, MenuKit.Dim, inner, 26f);
                y -= 28f;
            }
            y -= 8f;
            const float Gap = 14f, Bh = 56f;
            float bw = (inner - Gap) * 0.5f;
            safe = MenuKit.Button(box, d.no, top, new Vector2(-(bw + Gap) * 0.5f, y), new Vector2(bw, Bh), no, 20, new Color(0.20f, 0.30f, 0.24f, 1f));
            sure = MenuKit.Button(box, d.yes, top, new Vector2((bw + Gap) * 0.5f, y), new Vector2(bw, Bh), yes, 20);
            safe.name = "Btn_skip_no"; sure.name = "Btn_skip_yes";
            foreach (var b in new[] { safe, sure })
            {
                var bt = b.GetComponentInChildren<Text>();
                while (bt.fontSize > MenuKit.MinLabelSize && bt.preferredWidth > bw - 20f) bt.fontSize--;
            }
            // the two of them and nothing else: every direction goes to the other one or stays
            Link(safe, sure, true); Link(sure, safe, false);
            y -= Bh + 24f;
            box.sizeDelta = new Vector2(w, -y);
            // more than a phone's screen is tall: smaller, whole
            float room = MenuKit.DesignHeight - 16f;
            if (-y > room) box.localScale = Vector3.one * (room / -y);
        }

        static void Link(Button b, Button other, bool left)
        {
            var n = b.navigation;
            n.mode = Navigation.Mode.Explicit;
            n.selectOnLeft = left ? null : other; n.selectOnRight = left ? other : null;
            n.selectOnUp = n.selectOnDown = null;
            b.navigation = n;
        }

        // ---------------- his answer ----------------

        void Update()
        {
            if (closed) { if (Time.frameCount > closedAt) { Release(); Destroy(gameObject); } return; }
            if (canvas != null && (Screen.width != drawnW || !Mathf.Approximately(MenuKit.DesignHeight, drawnH))) Draw(canvas);
            var pad = UnityEngine.InputSystem.Gamepad.current;
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (pad != null && pad.buttonEast.wasPressedThisFrame || kb != null && kb.escapeKey.wasPressedThisFrame) Answer(false);
        }

        void LateUpdate()
        {
            if (closed || EventSystem.current == null) return;
            // the pages underneath put their own cursor back where they think it belongs
            var on = EventSystem.current.currentSelectedGameObject;
            if (on == null || on != safe.gameObject && on != sure.gameObject) MenuNav.Select(safe);
        }

        /// <summary>The pressed button (and the checks).</summary>
        public void Answer(bool yes)
        {
            if (closed) return;
            closed = true;
            closedAt = Time.frameCount;
            if (Up == this) Up = null;
            if (canvas != null) Destroy(canvas.gameObject);
            if (yes)
            {
                Release();   // (what he said yes to starts from a running world: most of it loads the next one)
                SkipAsk.SaidYes(s, d.group, list);
                go?.Invoke();
            }
            else
            {
                if (EventSystem.current != null && cursorOn != null && cursorOn.activeInHierarchy) EventSystem.current.SetSelectedGameObject(cursorOn);
                not?.Invoke();
            }
        }

        void OnDestroy()
        {
            if (Up == this) Up = null;
            Release();
        }
    }
}
