using PSXRacing.People;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// NEW GAME, WHO ARE YOU? (owner, 2026-12-30: "add to New Game character select"): one figure at a time on a stage, 36 of his 100, between the name
    /// and the license question. LEFT / RIGHT, the shoulders, PageUp / PageDown, the wheel and the &lt; &gt; buttons step, a head of the row under him goes there; a drag, the right stick and , .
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

            // The stage takes what the column on the right and the row of heads under it leave, on every screen.
            float colW = MenuKit.HalfWidth * 2f < 1100f ? 250f : 300f; const float Side = 40f, Gap = 22f, Foot = 24f, Head = 84f, Between = 6f; const int Near = 3;
            var heads = Resources.Load<Texture2D>("People/faces"); var order = Resources.Load<TextAsset>("People/facelist"); if (order == null) heads = null;   // (a kit from before: no row)
            float cell = Mathf.Min(MenuKit.DesignHeight < 700f ? 58f : 72f, (MenuKit.HalfWidth * 2f - 160f - Side - colW - Gap - Between * Near * 2f) / (Near * 2 + 1)), row = heads != null ? cell + 10f : 0f;
            var stage = MenuKit.Stretch(page, "PersonStage", Vector2.zero, Vector2.one, Side, Side + colW + Gap, Foot + row, -Head, new Color(0.016f, 0.016f, 0.02f, 1f));
            var glass = MenuKit.Stretch(stage, "View", Vector2.zero, Vector2.one, 0f, 0f, 0f, 0f); glass.gameObject.AddComponent<RawImage>(); var figure = glass.gameObject.AddComponent<PersonStage>();
            foreach (float edge in new[] { 0f, 1f }) MenuKit.Stretch(stage, "Rule", new Vector2(0f, edge), new Vector2(1f, edge), 0f, 0f, edge > 0.5f ? -2f : 0f, edge > 0.5f ? 0f : 2f, MenuKit.Line).GetComponent<Image>().raycastTarget = false;
            MenuKit.Label(stage, "DRAG TO TURN", 14, new Vector2(0f, 1f), new Vector2(16f, -6f), TextAnchor.MiddleLeft, new Color(0.50f, 0.50f, 0.53f), 200f, height: 26f);

            float x = -(Side + colW), y = -Head;
            MenuKit.Label(page, "FIGURE", MenuKit.Small, new Vector2(1f, 1f), new Vector2(x, y), TextAnchor.MiddleLeft, MenuKit.Dim, colW, height: 30f);
            var number = MenuKit.Label(page, "", MenuKit.Title, new Vector2(1f, 1f), new Vector2(x, y - 34f), TextAnchor.MiddleLeft, Color.white, colW, height: 54f, bold: true);
            var count = MenuKit.Label(page, "", MenuKit.Small, new Vector2(1f, 1f), new Vector2(x, y - 92f), TextAnchor.MiddleLeft, MenuKit.Dim, colW, height: 30f);

            var faces = new RawImage[Near * 2 + 1]; var places = order != null ? new System.Collections.Generic.List<string>(order.text.Split(new[] { ' ', '\n', '\r' }, System.StringSplitOptions.RemoveEmptyEntries)) : null;
            int way = 1;
            void Stand()
            {
                // the three before and the three after him: one sheet that is loaded with the page, so a step only moves its windows
                if (heads != null) for (int i = 0; i < faces.Length; i++)
                {
                    int k = places.IndexOf(list[(wizPerson + i - Near + list.Length) % list.Length].ToString()), n = Mathf.CeilToInt(Mathf.Sqrt(places.Count));
                    faces[i].enabled = k >= 0; if (k >= 0) faces[i].uvRect = new Rect(k % n / (float)n, 1f - (k / n + 1f) / n, 1f / n, 1f / n);
                }
                number.text = list[wizPerson].ToString("000"); count.text = (wizPerson + 1) + " / " + list.Length;
                // (he comes a frame or two later; the two beside him, the way of the last step first, are fetched while he is looked at)
                figure.Ask(list[wizPerson], list[(wizPerson + way + list.Length) % list.Length], list[(wizPerson - way + list.Length) % list.Length]);
            }
            void Step(int d) { if (d == 0) return; way = d < 0 ? -1 : 1; wizPerson = (wizPerson + d + list.Length) % list.Length; Stand(); }

            var none = new Navigation { mode = Navigation.Mode.None };   // (the mouse's and the finger's: the keys step from any place of the page)
            MenuKit.Button(stage, "<", new Vector2(0f, 0.5f), new Vector2(10f, 0f), new Vector2(60f, 104f), () => Step(-1), MenuKit.Head, new Color(0.10f, 0.10f, 0.11f, 0.92f)).navigation = none;
            MenuKit.Button(stage, ">", new Vector2(1f, 0.5f), new Vector2(-10f, 0f), new Vector2(60f, 104f), () => Step(1), MenuKit.Head, new Color(0.10f, 0.10f, 0.11f, 0.92f)).navigation = none;

            if (heads != null)
            {
                var line = MenuKit.Stretch(page, "Heads", Vector2.zero, new Vector2(1f, 0f), Side, Side + colW + Gap, Foot, Foot + cell);
                for (int i = 0; i < faces.Length; i++)
                {
                    int d = i - Near; bool him = d == 0;
                    var box = MenuKit.Rect(line, "Head " + d, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(d * (cell + Between), 0f), new Vector2(cell, cell), him ? MenuKit.Accent : new Color(0.20f, 0.20f, 0.21f, 1f));
                    float edge = him ? 3f : 1f; faces[i] = MenuKit.Stretch(box, "Face", Vector2.zero, Vector2.one, edge, edge, edge, -edge).gameObject.AddComponent<RawImage>();
                    faces[i].texture = heads; faces[i].color = him ? Color.white : new Color(0.72f, 0.72f, 0.72f, 1f); faces[i].raycastTarget = false;
                    var b = box.gameObject.AddComponent<Button>(); b.targetGraphic = box.GetComponent<Image>(); b.navigation = none; b.onClick.AddListener(() => Step(d));
                }
            }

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
            var keys = page.gameObject.AddComponent<PersonPageKeys>(); keys.step = Step; keys.back = Back; keys.heads = heads;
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
        public Texture2D heads;
        float wheelAt; int bornAt;

        void OnEnable() { bornAt = Time.frameCount; }
        void OnDestroy() { if (heads != null) Resources.UnloadAsset(heads); }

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
