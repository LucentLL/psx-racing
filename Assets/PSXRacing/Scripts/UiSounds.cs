using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace PSXRacing
{
    /// <summary>
    /// SOUNDS-1224: the menus make a sound. They had none.
    ///
    /// One listener for every page, whoever builds it: it finds the button under the press (mouse, finger) or under the
    /// cursor (keys, pad) and hangs a <see cref="UiClick"/> on it, which hears the button's own click or submit. So a
    /// new page needs nothing. What a press sounds like is decided at the end of the frame, by what it did:
    /// money moved = coins; a button that is off = a low buzz; BACK, CLOSE, the back key = the lower click; else a click.
    /// The cursor moving under the keys or the pad ticks. Short and dry on purpose: a mouse button and a switch, 1999.
    /// Plays through a pause (the game's sounds stand still then) and into the mixer's Air group.
    /// </summary>
    public sealed class UiSounds : MonoBehaviour
    {
        /// <summary>LAB row "menusounds" (live).</summary>
        public static bool On = System.Environment.GetEnvironmentVariable("PSX_MENUSOUNDS") != "0";

        static UiSounds me;
        AudioSource src;
        AudioClip move, click, back, no, money;
        GameObject wasSelected, leaving;
        bool wasPaused;
        int purse = NoPurse;
        float quiet;
        enum Kind { None, Move, Back, Click, No }
        Kind next;
        /// <summary>For the checks: how often each has played (move, back, click, no, money).</summary>
        public static readonly int[] Played = new int[5];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (me != null || PackSounds.One("ui_click") == null) return;
            var go = new GameObject("UiSounds");
            DontDestroyOnLoad(go);
            me = go.AddComponent<UiSounds>();
        }

        void Awake()
        {
            src = gameObject.AddComponent<AudioSource>();
            src.playOnAwake = false; src.spatialBlend = 0f;
            src.ignoreListenerPause = true; src.bypassListenerEffects = true; src.bypassReverbZones = true;
            SoundMix.Route(src);
            move = PackSounds.One("ui_move"); click = PackSounds.One("ui_click"); back = PackSounds.One("ui_back");
            no = PackSounds.One("ui_no"); money = PackSounds.One("ui_money");
        }

        const int NoPurse = int.MinValue;
        /// <summary>Never opens the save (Loaded, not State).</summary>
        static int Purse() { var s = LifeSim.LifeSimManager.Loaded; return s != null ? s.money : NoPurse; }

        void Update()
        {
            quiet -= Time.unscaledDeltaTime;
            var es = EventSystem.current;
            if (!On || es == null) { wasSelected = null; return; }

            // the press: before its click (that comes with the release)
            var p = Pointer.current;
            if (p != null && p.press.wasPressedThisFrame) Hang(Under(es, p.position.ReadValue()));

            var sel = es.currentSelectedGameObject;
            if (sel != null && !sel.activeInHierarchy) sel = null;
            // (with the wheel in hand the arrows steer and pad B is the handbrake: a button that is still selected, on the
            // screen or on a page switched off by its canvas, hears neither. A page those keys do close is still heard to close.)
            bool drives = Drives;
            if (sel != wasSelected)
            {
                if (sel != null) { Hang(sel.GetComponent<Selectable>()); if (wasSelected != null && !drives && MenuNav.NavigationRequested()) Want(Kind.Move); }
            }
            if (sel != null || wasSelected != null)
            {
                var kb = Keyboard.current; var pad = Gamepad.current;
                if (kb != null && kb.escapeKey.wasPressedThisFrame || pad != null && pad.buttonEast.wasPressedThisFrame)
                {
                    if (!drives) Want(Kind.Back);
                    else if (sel == null || Shown(sel)) leaving = sel != null ? sel : wasSelected;
                }
            }
            wasSelected = sel;
        }

        /// <summary>The player has the car (as PlayerCarInput's own keys ask it), and no page of the pause or the replay is up.</summary>
        static bool Drives
        {
            get
            {
                var p = PlayerCarInput.Active;
                return p != null && p.isActiveAndEnabled && p.inputEnabled && Time.timeScale > 0f && !DriveSession.ResultsUp && !RollAudio.Held;
            }
        }

        static bool Shown(GameObject g)
        {
            if (g == null || !g.activeInHierarchy) return false;
            var c = g.GetComponentInParent<Canvas>();
            return c != null && c.isActiveAndEnabled && c.rootCanvas.isActiveAndEnabled;
        }

        void LateUpdate()
        {
            // the back key at the wheel: only if the page went with it
            if (leaving is object) { if (On && !Shown(leaving)) Want(Kind.Back); leaving = null; }
            if (PauseMenu.IsOpen != wasPaused) { wasPaused = PauseMenu.IsOpen; if (On) Want(wasPaused ? Kind.Click : Kind.Back); }
            int had = purse; purse = Purse();
            var k = next; next = Kind.None;
            if (k == Kind.None || !On) return;
            bool paid = k >= Kind.Back && k != Kind.No && had != NoPurse && purse != NoPurse && had != purse;
            if (k == Kind.Move && quiet > 0f) return;
            quiet = k == Kind.Move ? 0.045f : 0.10f;
            Played[paid ? 4 : (int)k - 1]++;
            var c = paid ? money : k == Kind.Move ? move : k == Kind.Back ? back : k == Kind.No ? no : click;
            if (c != null) src.PlayOneShot(c, AudioPrefs.Effects * (k == Kind.Move ? 0.8f : 0.9f));
        }

        void Want(Kind k) { if (k > next) next = k; }

        static readonly System.Collections.Generic.List<RaycastResult> hits = new System.Collections.Generic.List<RaycastResult>();
        static Selectable Under(EventSystem es, Vector2 at)
        {
            hits.Clear();
            es.RaycastAll(new PointerEventData(es) { position = at }, hits);
            return hits.Count > 0 && hits[0].gameObject != null ? hits[0].gameObject.GetComponentInParent<Selectable>() : null;
        }

        /// <summary>The ear on a control, and what a press of it would be now.</summary>
        static void Hang(Selectable s)
        {
            if (s == null || !(s is Button || s is Toggle || s is Slider)) return;
            var c = s.GetComponent<UiClick>();
            if (c == null) c = s.gameObject.AddComponent<UiClick>();
            c.Ready(s);
        }

        internal static void Pressed(bool live, bool isBack) { if (me != null) me.Want(!live ? Kind.No : isBack ? Kind.Back : Kind.Click); }
        internal static void Slid() { if (me != null) me.Want(Kind.Move); }
    }

    /// <summary>Hears one control for <see cref="UiSounds"/>, beside the control's own handler.</summary>
    public sealed class UiClick : MonoBehaviour, IPointerClickHandler, ISubmitHandler
    {
        bool live, isBack, sliding;
        bool isSlider;

        /// <summary>Asked before the press lands: its handler may switch the control off or rebuild the page.</summary>
        internal void Ready(Selectable s)
        {
            live = s.IsInteractable();
            isSlider = s is Slider;
            if (isSlider && !sliding) { sliding = true; ((Slider)s).onValueChanged.AddListener(_ => UiSounds.Slid()); }
            var t = isSlider ? null : s.GetComponentInChildren<Text>();
            isBack = t != null && IsBack(t.text);
        }

        public static bool IsBack(string label)
        {
            if (string.IsNullOrEmpty(label)) return false;
            string l = label.TrimStart('<', ' ', '\u2190', '\u2039', '\u00AB').ToUpperInvariant();
            foreach (var w in new[] { "BACK", "CLOSE", "CANCEL", "RESUME", "LEAVE", "NEVER MIND" }) if (l.StartsWith(w, System.StringComparison.Ordinal) && (l.Length == w.Length || !char.IsLetter(l[w.Length]))) return true;
            return l == "X" || l == "NO";
        }

        public void OnPointerClick(PointerEventData e) { if (!isSlider && e.button == PointerEventData.InputButton.Left) UiSounds.Pressed(live, isBack); }
        public void OnSubmit(BaseEventData e) { if (!isSlider) UiSounds.Pressed(live, isBack); }
    }
}
