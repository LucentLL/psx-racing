using PSXRacing.People;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// NEW GAME, WHO ARE YOU? (owner, 2026-12-30: "add to New Game character select"): one figure at a time on a stage, 36 of his 100, between the name
    /// and the license question. LEFT / RIGHT, the shoulders, PageUp / PageDown, the wheel and the &lt; &gt; buttons step, a head of the row under him goes there; a drag, the right stick and , .
    /// turn. Somebody is there from the start, so one press goes on. Nothing is written before the career itself is (AskLicense, Begin).
    /// LAB row "personpick"; without the figures' kit there is no page. A career that is already there gets the same page once, and any day from OPTIONS.
    /// </summary>
    public partial class LifeHomeScreen
    {
        /// <summary>Which of PeopleCast.Select stands there; it stays when he goes back to the name and comes again.</summary>
        int wizPerson = -1;
        /// <summary>Where the license question's BACK goes; null = the name page, as before.</summary>
        System.Action licenseBack;

        static bool PersonPageOn => PersonLook.On && PeopleKit.Ready;

        void AskPerson(RectTransform root, string chosen) => PersonPage(root, "NEXT", (page, again) =>
        {
            wizMade = null;
            licenseBack = () => { if (page == null) return; page.gameObject.SetActive(true); again(); };
            page.gameObject.SetActive(false); AskLicense(root, chosen);
        }, "<  BACK", page =>
        {
            page.SetParent(null); Destroy(page.gameObject); licenseBack = null; WirePanelNavigation(root);
            WizardPlanLinks(root); var w = GetComponent<MenuNavWatch>(); if (w != null) w.applied = () => { if (root != null) WizardPlanLinks(root); };
            foreach (var s in root.GetComponentsInChildren<Selectable>(false)) if (s.name == "Btn_NEXT: PICK A CAR") MenuNav.Select(s);
        }, onMade: (page, again, look) =>
        {
            wizMade = look; licenseBack = () => { if (page != null) creatorOpen?.Invoke(); }; AskLicense(root, chosen);   // (BACK from there: his own person again, as he left him)
        });

        /// <summary>The page itself, over <paramref name="root"/>. <paramref name="yes"/> hands on the page and the way to put the cursor back on it.</summary>
        RectTransform PersonPage(RectTransform root, string yes, System.Action<RectTransform, System.Action> onYes, string no, System.Action<RectTransform> onNo, string note = null, bool keepHeads = false, System.Action<RectTransform, System.Action, Wear.Look> onMade = null)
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
            if (note != null) MenuKit.Para(page, note, MenuKit.Small, new Vector2(1f, 1f), new Vector2(x, y - 136f), out _, TextAnchor.UpperLeft, MenuKit.Dim, colW);

            var faces = new RawImage[Near * 2 + 1]; var places = HeadPlaces(order);
            int way = 1;
            void Stand()
            {
                // the three before and the three after him: one sheet that is loaded with the page, so a step only moves its windows
                if (heads != null) for (int i = 0; i < faces.Length; i++)
                {
                    faces[i].enabled = HeadAt(places, list[(wizPerson + i - Near + list.Length) % list.Length], out var at); if (faces[i].enabled) faces[i].uvRect = at;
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

            Button next = null, back = null, own = null;
            void Cursor(Selectable on)
            {
                MenuNav.Column(own != null ? new Selectable[] { next, back, own } : new Selectable[] { next, back }); MenuNav.Select(on);
                MenuNav.Defer(MenuNav.Watch(gameObject, next), null, null, null);   // (no grid: the arrows are not on the cursor's way)
            }
            void Back() => onNo(page);
            next = MenuKit.Button(page, yes, new Vector2(1f, 0f), new Vector2(-Side, Foot + 62f), new Vector2(colW, 62f), () => onYes(page, () => Cursor(next)), MenuKit.Body, new Color(0.62f, 0.48f, 0.12f, 1f));
            back = MenuKit.Button(page, no, new Vector2(1f, 0f), new Vector2(-Side, Foot), new Vector2(colW, 52f), Back, MenuKit.Small);
            if (onMade != null && Wear.Ready)
            {
                // a person of his own: the page over this one, which waits (LifeHomeScreen.Creator.cs)
                void Create()
                {
                    var from = creatorFrom ?? wizMade ?? (S != null && S.person != null && S.person.Made ? Wear.Read(S.person.wear) : Wear.Start(Random.Range(0, Wear.ReadyLooks.Length))); creatorFrom = null;
                    page.gameObject.SetActive(false); creatorOver = CreatorPage(root, from.Copy(), look => { creatorOver = null; onMade(page, () => Cursor(next), look); }, () => { creatorOver = null; page.gameObject.SetActive(true); Cursor(own); }, keepHeads ? S : null);   // (a career that is there: out of his closet)
                }
                own = MenuKit.Button(page, wizMade != null || S != null && S.person != null && S.person.Made ? "CHANGE YOUR OWN" : "CREATE YOUR OWN", new Vector2(1f, 0f), new Vector2(-Side, Foot + 62f + 74f), new Vector2(colW, 62f), Create, MenuKit.Small, new Color(0.20f, 0.26f, 0.34f, 1f)); creatorOpen = Create;
            }
            foreach (var b in new[] { next, back, own }) if (b != null) b.gameObject.AddComponent<ShowroomBrowseKeys>().browse = Step;
            var keys = page.gameObject.AddComponent<PersonPageKeys>(); keys.step = Step; keys.back = Back; keys.heads = keepHeads ? null : heads;
            Cursor(next); Stand(); return page;
        }

        /// <summary>The kit's one sheet of heads: which figure lies where on it.</summary>
        static System.Collections.Generic.List<string> HeadPlaces(TextAsset order) =>
            order == null ? null : new System.Collections.Generic.List<string>(order.text.Split(new[] { ' ', '\n', '\r' }, System.StringSplitOptions.RemoveEmptyEntries));
        static bool HeadAt(System.Collections.Generic.List<string> places, int figure, out Rect at)
        {
            int k = places != null ? places.IndexOf(figure.ToString()) : -1, n = places != null ? Mathf.CeilToInt(Mathf.Sqrt(places.Count)) : 1;
            at = new Rect(k % n / (float)n, 1f - (k / n + 1f) / n, 1f / n, 1f / n); return k >= 0;
        }

        // ---- a career that is already there (owner, 2026-12-30: existing careers pick once) ---------------------------------------------------
        /// <summary>The page over the house; everything of the house waits under it.</summary>
        RectTransform personOver, creatorOver; int personShut = -1;
        /// <summary>The door of the page that is up, and what the creator opens with (the window changed its shape while it was up).</summary>
        System.Action creatorOpen; Wear.Look creatorFrom;
        bool personFirst;
        bool PersonBusy => personOver != null || personShut == Time.frameCount;

        /// <summary>
        /// A career from before the page is shown it ONCE, on the first screen after the title, over the ordinary home page; LATER is an answer too. Only
        /// when nothing else has the floor (a race's result, a letter, a page he was sent to): then the next start. A test run is not asked (PSX_PERSONASK=1: it is).
        /// </summary>
        void AskPersonOnce(bool quiet)
        {
            if (!quiet || !PersonPageOn || tab != "main" || popup != null || OverUp || SkipPrompt.Blocks || LifeSimManager.ReadOnly) return;
            if ((LabSwitches.TestRun || PerfTour.Active) && System.Environment.GetEnvironmentVariable("PSX_PERSONASK") != "1") return;
            if (S.person != null && (S.person.Chosen || S.person.asked)) return;
            OpenPerson(true);
        }

        /// <summary>From OPTIONS, any day: the same page with the one he is on it, and BACK.</summary>
        void OpenPerson(bool first)
        {
            wizPerson = Mathf.Max(0, System.Array.IndexOf(PeopleCast.Select, S.person != null ? S.person.ReadyFigure : PersonLook.Default));
            personFirst = first; wizMade = null; PutPerson(); if (S.person != null && S.person.Made && Wear.Ready) creatorOpen?.Invoke();
        }

        void PutPerson() => personOver = PersonPage((RectTransform)canvas.transform, "THIS IS ME", (page, again) =>
        {
            // (the career is not written for a press that changes nothing)
            int him = PeopleCast.Select[wizPerson]; if (S.person == null || !S.person.Chosen || S.person.Figure != him) { S.person = PersonLook.Of(him); LifeSimManager.Save(); }
            ShutPerson();
        }, personFirst ? "LATER" : "<  BACK", page =>
        {
            if (personFirst) { if (S.person == null) S.person = new PersonLook(); S.person.asked = true; LifeSimManager.Save(); }
            ShutPerson();
        }, personFirst ? "You can change this any day in OPTIONS." : null, keepHeads: true, onMade: (page, again, look) =>
        {
            string was = S.person != null ? S.person.wear : ""; if (S.person == null || !S.person.Made || was != look.Json) { S.person = PersonLook.Of(look, S.person != null ? S.person.ReadyFigure : 0); Closet.Fill(S); LifeSimManager.Save(); }
            ShutPerson();
        });

        void ShutPerson()
        {
            if (personOver == null) return;
            var gone = personOver.gameObject; personOver = null; personShut = Time.frameCount; gone.SetActive(false); Destroy(gone);
            if (!personFirst) focusAfterRebuild = PersonDoor; Rebuild();
        }

        /// <summary>The window changed its shape: the house was laid out anew, so the page over it is too, with the same person on it.</summary>
        void PersonAgain()
        {
            if (personOver == null) return;
            var made = creatorOver != null ? creatorOver.GetComponent<PersonCreator>() : null; Wear.Look at = made != null ? made.Look.Copy() : null; if (creatorOver != null) { ShutCreator(creatorOver); creatorOver = null; }
            var gone = personOver.gameObject; gone.SetActive(false); Destroy(gone); PutPerson(); if (at != null) { creatorFrom = at; creatorOpen?.Invoke(); }
        }

        const string PersonDoor = "WHO ARE YOU?";

        /// <summary>OPTIONS' first card: his name, his face, and the way to the page. Returns the top of what comes under it.</summary>
        float PersonCard(float y)
        {
            const float H = 92f; float l = -ColW * 0.5f; bool chosen = S.person != null && S.person.Chosen, made = S.person != null && S.person.Figure == Wear.Id; int him = S.person != null ? S.person.Figure : PersonLook.Default;
            var b = CdButton("Btn_" + PersonDoor, ColL, y, ColW, H, CdPressBg, () => OpenPerson(false));
            var frame = PcRect(b.transform, "Face", l + 14f, -11f, 70f, 70f, MenuKit.Accent); frame.GetComponent<Image>().raycastTarget = false;
            var face = MenuKit.Stretch(frame, "Head", Vector2.zero, Vector2.one, 2f, 2f, 2f, -2f).gameObject.AddComponent<RawImage>(); face.raycastTarget = false;
            if (made) { var small = face.gameObject.AddComponent<PersonStage>(); small.Portrait(); small.Ask(Wear.Id); }   // (no sheet of heads has him: he looks out of his own small window)
            face.enabled = HeadAt(HeadPlaces(Resources.Load<TextAsset>("People/facelist")), him, out var at) || made; if (!made && face.enabled) { face.texture = Resources.Load<Texture2D>("People/faces"); face.uvRect = at; }
            float pw = CdPill(b.transform, chosen ? "CHANGE" : "CHOOSE", l + ColW - 44f, -(H - 28f) * 0.5f, StWaitBg);
            CdChevron(b.transform, l + ColW - 14f, -(H - 36f) * 0.5f, 36f); float tw = ColW - 102f - pw - 60f;
            EvLine(string.IsNullOrEmpty(S.playerName) ? "DRIVER" : S.playerName.ToUpperInvariant(), 28, l + 102f, -12f, tw, 36f, Color.white, TextAnchor.MiddleLeft, true, b.transform);
            EvLine(made ? "This is you, as you made yourself." : chosen ? "This is you: figure " + him.ToString("000") + "." : "Who are you? Nobody is chosen yet.", 22, l + 102f, -50f, tw, 28f, EvSilver, TextAnchor.MiddleLeft, false, b.transform);
            return y - H - 12f;
        }

        /// <summary>The career is made: who he is goes into it (with the row off the record stays empty, as in a career from before).</summary>
        void KeepPerson()
        {
            if (!PersonPageOn || wizPerson < 0) return;
            LifeSimManager.State.person = wizMade != null ? PersonLook.Of(wizMade, PeopleCast.Select[wizPerson]) : PersonLook.Of(PeopleCast.Select[wizPerson]); Closet.Fill(LifeSimManager.State); LifeSimManager.Save();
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
