using PSXRacing.People;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// NEW GAME, WHO ARE YOU? (owner, 2026-12-30: "add to New Game character select"): one figure at a time on a stage, 36 of his 100, between the name
    /// and the license question. LEFT / RIGHT, the shoulders, PageUp / PageDown, the wheel and the &lt; &gt; buttons step; a drag, the right stick and , .
    /// turn. Somebody is there from the start, so one press goes on. Nothing is written before the career itself is (AskLicense, Begin).
    /// LAB row "personpick"; without the figures' kit there is no page.
    /// </summary>
    public partial class LifeHomeScreen
    {
        /// <summary>Which of PeopleCast.Select stands there; it stays when he goes back to the name and comes again.</summary>
        int wizPerson = -1;
        /// <summary>Where the license question's BACK goes; null = the name page, as before.</summary>
        System.Action licenseBack;

        static bool PersonPageOn => PersonLook.On && PeopleKit.Ready;

        void AskPerson(RectTransform root, string chosen)
        {
            var list = PeopleCast.Select; if (wizPerson < 0) wizPerson = Mathf.Max(0, System.Array.IndexOf(list, PersonLook.Default));
            var page = MenuKit.Stretch(root, "Person", Vector2.zero, Vector2.one, 0f, 0f, 0f, 0f, tunnelBlack ? new Color(0.045f, 0.045f, 0.045f, 1f) : new Color(0.08f, 0.08f, 0.08f, 1f));
            MenuKit.Label(page, "WHO ARE YOU?", MenuKit.Title, new Vector2(0.5f, 1f), new Vector2(0f, -18f), TextAnchor.MiddleCenter, MenuKit.Accent, 700f, bold: true).rectTransform.pivot = new Vector2(0.5f, 1f);

            // The stage takes what the column on the right leaves, on every screen.
            float colW = MenuKit.HalfWidth * 2f < 1100f ? 250f : 300f; const float Side = 40f, Gap = 22f, Foot = 24f, Head = 84f;
            var stage = MenuKit.Stretch(page, "PersonStage", Vector2.zero, Vector2.one, Side, Side + colW + Gap, Foot, -Head, new Color(0.016f, 0.016f, 0.02f, 1f));
            var glass = MenuKit.Stretch(stage, "View", Vector2.zero, Vector2.one, 0f, 0f, 0f, 0f); glass.gameObject.AddComponent<RawImage>(); var figure = glass.gameObject.AddComponent<PersonStage>();
            foreach (float edge in new[] { 0f, 1f }) MenuKit.Stretch(stage, "Rule", new Vector2(0f, edge), new Vector2(1f, edge), 0f, 0f, edge > 0.5f ? -2f : 0f, edge > 0.5f ? 0f : 2f, MenuKit.Line).GetComponent<Image>().raycastTarget = false;
            MenuKit.Label(stage, "DRAG TO TURN", 14, new Vector2(0f, 1f), new Vector2(16f, -6f), TextAnchor.MiddleLeft, new Color(0.50f, 0.50f, 0.53f), 200f, height: 26f);

            float x = -(Side + colW), y = -Head;
            MenuKit.Label(page, "FIGURE", MenuKit.Small, new Vector2(1f, 1f), new Vector2(x, y), TextAnchor.MiddleLeft, MenuKit.Dim, colW, height: 30f);
            var number = MenuKit.Label(page, "", MenuKit.Title, new Vector2(1f, 1f), new Vector2(x, y - 34f), TextAnchor.MiddleLeft, Color.white, colW, height: 54f, bold: true);
            var count = MenuKit.Label(page, "", MenuKit.Small, new Vector2(1f, 1f), new Vector2(x, y - 92f), TextAnchor.MiddleLeft, MenuKit.Dim, colW, height: 30f);

            void Stand()
            {
                number.text = list[wizPerson].ToString("000"); count.text = (wizPerson + 1) + " / " + list.Length;
                if (!figure.Show(list[wizPerson])) Debug.LogWarning("NEW GAME: no figure " + list[wizPerson]);
            }
            void Step(int d) { wizPerson = (wizPerson + d + list.Length) % list.Length; Stand(); }

            var none = new Navigation { mode = Navigation.Mode.None };   // (the mouse's and the finger's: the keys step from any place of the page)
            MenuKit.Button(stage, "<", new Vector2(0f, 0.5f), new Vector2(10f, 0f), new Vector2(60f, 104f), () => Step(-1), MenuKit.Head, new Color(0.10f, 0.10f, 0.11f, 0.92f)).navigation = none;
            MenuKit.Button(stage, ">", new Vector2(1f, 0.5f), new Vector2(-10f, 0f), new Vector2(60f, 104f), () => Step(1), MenuKit.Head, new Color(0.10f, 0.10f, 0.11f, 0.92f)).navigation = none;

            Button next = null, back = null;
            void Cursor(Selectable on)
            {
                MenuNav.Column(new Selectable[] { next, back }); MenuNav.Select(on);
                MenuNav.Defer(MenuNav.Watch(gameObject, next), null, null, null);   // (no grid: the arrows are not on the cursor's way)
            }
            void Back()
            {
                page.SetParent(null); Destroy(page.gameObject); licenseBack = null; WirePanelNavigation(root);
                WizardPlanLinks(root); var w = GetComponent<MenuNavWatch>(); if (w != null) w.applied = () => { if (root != null) WizardPlanLinks(root); };
                foreach (var s in root.GetComponentsInChildren<Selectable>(false)) if (s.name == "Btn_NEXT: PICK A CAR") MenuNav.Select(s);
            }
            next = MenuKit.Button(page, "NEXT", new Vector2(1f, 0f), new Vector2(-Side, Foot + 62f), new Vector2(colW, 62f), () =>
            {
                licenseBack = () => { if (page == null) return; page.gameObject.SetActive(true); Cursor(next); };
                page.gameObject.SetActive(false); AskLicense(root, chosen);
            }, MenuKit.Body, new Color(0.62f, 0.48f, 0.12f, 1f));
            back = MenuKit.Button(page, "<  BACK", new Vector2(1f, 0f), new Vector2(-Side, Foot), new Vector2(colW, 52f), Back, MenuKit.Small);
            foreach (var b in new[] { next, back }) b.gameObject.AddComponent<ShowroomBrowseKeys>().browse = Step;
            var keys = page.gameObject.AddComponent<PersonPageKeys>(); keys.step = Step; keys.back = Back;
            Cursor(next); Stand();
        }

        /// <summary>The career is made: who he is goes into it (with the row off the record stays empty, as in a career from before).</summary>
        void KeepPerson()
        {
            if (!PersonPageOn || wizPerson < 0) return;
            LifeSimManager.State.person = PersonLook.Of(PeopleCast.Select[wizPerson]); LifeSimManager.Save();
        }
    }

    /// <summary>The page's own keys, read by hand like the pager's: the home screen's are off while the wizard is up.</summary>
    public sealed class PersonPageKeys : MonoBehaviour
    {
        public System.Action<int> step;
        public System.Action back;
        float wheelAt; int bornAt;

        void OnEnable() { bornAt = Time.frameCount; }

        void Update()
        {
            if (Time.frameCount - bornAt < 2) return;   // (the press that opened the page is not one of its own)
            var pad = UnityEngine.InputSystem.Gamepad.current; var kb = UnityEngine.InputSystem.Keyboard.current;
            if (pad != null && pad.buttonEast.wasPressedThisFrame || kb != null && kb.escapeKey.wasPressedThisFrame) { back?.Invoke(); return; }
            int d = LifeHomeScreen.PagerWheel(ref wheelAt);
            if (pad != null) d += (pad.rightShoulder.wasPressedThisFrame ? 1 : 0) - (pad.leftShoulder.wasPressedThisFrame ? 1 : 0);
            if (kb != null) d += (kb.pageDownKey.wasPressedThisFrame ? 1 : 0) - (kb.pageUpKey.wasPressedThisFrame ? 1 : 0);
            if (d != 0) step?.Invoke(d > 0 ? 1 : -1);
        }
    }
}
