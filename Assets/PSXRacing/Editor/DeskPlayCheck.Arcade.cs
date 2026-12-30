using System.Collections;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>THE ARCADE'S LISTS turned with every input (12-29): the shoulders, PAGE UP / DOWN, the wheel, a click, a finger, the
    /// cursor on NEXT; a finger dragged over the list moves nothing; out of a course (a car) of the second page and back to it.
    /// LifePc148.PlayArcade</summary>
    public partial class DeskPlayRunner
    {
        ArcadeFrontEnd arcade;
        int ListPage => (int)typeof(ArcadeFrontEnd).GetField("listPage", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        int ListPages => (int)typeof(ArcadeFrontEnd).GetField("listPages", Inst).GetValue(arcade);
        string ArcadePage => (string)typeof(ArcadeFrontEnd).GetField("page", Inst).GetValue(arcade);
        string Listing() => ArcadePage + " " + (ListPage + 1) + "/" + ListPages + ", cursor " + Sel();

        IEnumerator Wheel(float y)
        {
            Vector2 mid = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            InputSystem.QueueStateEvent(mouse, new MouseState { position = mid, scroll = new Vector2(0f, y) });
            yield return Frames(2);
            InputSystem.QueueStateEvent(mouse, new MouseState { position = mid });
            yield return new WaitForSecondsRealtime(0.3f);
        }

        IEnumerator ArcadeLists()
        {
            DontDestroyOnLoad(gameObject);
            ArcadeMode.Simulate(true);
            ArcadeFrontEnd.PendingPage = "mode";
            UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
            yield return Frames(10);
            yield return Until(() => (screen = FindFirstObjectByType<LifeHomeScreen>()) != null && (arcade = FindFirstObjectByType<ArcadeFrontEnd>()) != null && Find("Btn_mode_race") != null, 20f);
            Ok(arcade != null && Find("Btn_mode_race") != null, "the arcade is up");
            if (arcade == null) yield break;
            keys = InputSystem.AddDevice<Keyboard>();
            yield return Frames(5);
            navFrom = Sel();
            yield return PadPress("Btn_mode_race");
            yield return Frames(6);
            Ok(ArcadePage == "courses" && ListPage == 0 && Find("Btn_course_" + TrackCatalog.StripId) != null, "RACE: the courses, the drag strip on the first page", Listing());
            Ok(Sel() == "Btn_course_" + TrackCatalog.StripId, "the cursor stands on the drag strip", Sel());
            yield return Turns("Btn_course_");
            yield return Type(Key.Escape); yield return Frames(6);
            Ok(ArcadePage == "mode", "ESC: the modes", ArcadePage);
            navFrom = Sel();
            yield return PadPress("Btn_car");
            yield return Frames(6);
            Ok(ArcadePage == "cars", "the cars", Listing());
            // (it opens on the car he drives)
            int his = ListPage; string row = Sel();
            for (int i = 0; i < 200 && ListPage > 0; i++) yield return Press(GamepadButton.LeftShoulder);
            yield return Turns("Btn_model_");
            yield return Holds();
            yield return Type(Key.Escape); yield return Frames(6);
            navFrom = Sel();
            yield return PadPress("Btn_car"); yield return Frames(6);
            Ok(ListPage == his && Sel() == row && row.StartsWith("Btn_model_"), "the list opens on the page of the car he drives, the cursor on it", Listing());
            ArcadeMode.Simulate(false);
        }

        /// <summary>A shoulder, PAGE UP, A on NEXT, a finger and the mouse kept down: it runs on; let go, it stands.</summary>
        IEnumerator Holds()
        {
            int pages = ListPages;
            IEnumerator Way(string what, System.Action down, System.Action up, int to)
            {
                int was = ListPage; float t0 = Time.realtimeSinceStartup;
                down(); yield return new WaitForSecondsRealtime(0.3f); int soon = Mathf.Abs(ListPage - was);
                while (ListPage != to && Time.realtimeSinceStartup - t0 < 30f) yield return null;
                float took = Time.realtimeSinceStartup - t0;
                yield return new WaitForSecondsRealtime(0.7f); int stood = ListPage;      // (at the end it stays there, whatever is still down)
                up(); yield return Frames(4); int at = ListPage;
                yield return new WaitForSecondsRealtime(0.4f);
                Ok(at == to && stood == to && ListPage == to && soon <= 1, what + ": runs on to page " + (to + 1) + " and stays there", took.ToString("0.0") + " s for " + Mathf.Abs(to - was) + " pages, " + Listing());
            }
            Vector2 next = At(Find("Btn_pager_next")), prev = At(Find("Btn_pager_prev"));
            void Pad(GamepadButton? b) => InputSystem.QueueStateEvent(pad, b.HasValue ? new GamepadState(b.Value) : new GamepadState());
            void Finger(Vector2 p, bool on) => InputSystem.QueueStateEvent(touch, new TouchState { touchId = 31, phase = on ? UnityEngine.InputSystem.TouchPhase.Began : UnityEngine.InputSystem.TouchPhase.Ended, position = p });
            void Hand(Vector2 p, bool on) => InputSystem.QueueStateEvent(mouse, new MouseState { position = p }.WithButton(MouseButton.Left, on));
            while (ListPage > 0) yield return Press(GamepadButton.LeftShoulder);
            yield return Way("RB kept down", () => Pad(GamepadButton.RightShoulder), () => Pad(null), pages - 1);
            yield return Way("LB kept down", () => Pad(GamepadButton.LeftShoulder), () => Pad(null), 0);
            yield return Way("PAGE DOWN kept down", () => InputSystem.QueueStateEvent(keys, new KeyboardState(Key.PageDown)), () => InputSystem.QueueStateEvent(keys, new KeyboardState()), pages - 1);
            yield return Way("a finger kept on PREVIOUS", () => Finger(prev, true), () => Finger(prev, false), 0);
            yield return Way("the mouse kept on NEXT", () => Hand(next, true), () => Hand(next, false), pages - 1);
            yield return Way("the mouse kept on PREVIOUS", () => Hand(prev, true), () => Hand(prev, false), 0);
            navFrom = Sel();
            yield return PadTo("Btn_pager_next", v => { });
            yield return Way("A kept down on NEXT", () => Pad(GamepadButton.South), () => Pad(null), pages - 1);
        }

        IEnumerator Turns(string row)
        {
            string First() { var b = FindObjectsByType<Button>().Where(x => x.isActiveAndEnabled && x.name.StartsWith(row)).OrderBy(x => x.transform.GetSiblingIndex()).FirstOrDefault(); return b != null ? b.name : ""; }
            int pages = ListPages; string one = First();
            if (pages < 2) { Ok(false, "more than one page here", Listing()); yield break; }
            yield return Press(GamepadButton.RightShoulder); yield return Frames(4);
            string two = First();
            Ok(ListPage == 1 && two != one && Sel().StartsWith(row), "RB: the next page, the cursor on its first row", Listing());
            yield return Press(GamepadButton.LeftShoulder); yield return Frames(4);
            Ok(ListPage == 0 && First() == one, "LB: back", Listing());
            yield return Press(GamepadButton.LeftShoulder); yield return Frames(4);
            Ok(ListPage == 0, "LB on the first page: nothing", Listing());
            yield return Type(Key.PageDown); yield return Frames(4);
            Ok(ListPage == 1, "PAGE DOWN", Listing());
            yield return Type(Key.PageUp); yield return Frames(4);
            Ok(ListPage == 0, "PAGE UP", Listing());
            yield return Wheel(-120f);
            Ok(ListPage == 1, "the wheel down", Listing());
            yield return Wheel(120f);
            Ok(ListPage == 0, "the wheel up", Listing());
            yield return Click(Find("Btn_pager_next")); yield return Frames(4);
            Ok(ListPage == 1, "a click on NEXT", Listing());
            yield return TapOn("Btn_pager_prev"); yield return Frames(4);
            Ok(ListPage == 0, "a finger on PREVIOUS", Listing());
            yield return TapOn("Btn_pager_next"); yield return Frames(4);
            Ok(ListPage == 1, "a finger on NEXT", Listing());
            // a finger drawn over the list: the frame does not move
            var body = Find(two).transform.parent as RectTransform; Vector2 was = body.anchoredPosition;
            Vector2 from = At(Find(two)); float worst = 0f;
            InputSystem.QueueStateEvent(touch, new TouchState { touchId = 21, phase = UnityEngine.InputSystem.TouchPhase.Began, position = from });
            yield return Frames(2);
            for (int i = 1; i <= 12; i++)
            {
                InputSystem.QueueStateEvent(touch, new TouchState { touchId = 21, phase = UnityEngine.InputSystem.TouchPhase.Moved, position = from + Vector2.down * (Screen.height * 0.03f * i) });
                yield return null;
                if (body != null) worst = Mathf.Max(worst, (body.anchoredPosition - was).magnitude);
            }
            InputSystem.QueueStateEvent(touch, new TouchState { touchId = 21, phase = UnityEngine.InputSystem.TouchPhase.Ended, position = from + Vector2.down * (Screen.height * 0.36f) });
            yield return new WaitForSecondsRealtime(0.4f);
            if (body != null) worst = Mathf.Max(worst, (body.anchoredPosition - was).magnitude);
            Ok(worst < 0.01f && ListPage == 1, "a finger drawn over the list moves nothing", worst.ToString("0.00"));
            EveryButton("the second page");
            // the cursor walks to NEXT and stays there while it is pressed
            yield return Press(GamepadButton.LeftShoulder); yield return Frames(4);
            navFrom = Sel();
            yield return PadPress("Btn_pager_next"); yield return Frames(4);
            Ok(ListPage == 1 && Sel() == (pages > 2 ? "Btn_pager_next" : "Btn_pager_prev"), "the cursor on NEXT, A: the page turns, the cursor stays at the pager", Listing());
            // into a row of the second page and back to it
            two = First(); navFrom = Sel();
            yield return PadPress(two); yield return Frames(6);
            Ok(ArcadePage == "card" || ArcadePage == "carcard", "A on a row: its page", ArcadePage);
            yield return Type(Key.Escape); yield return Frames(6);
            Ok(ListPage == 1 && Sel() == two, "ESC: back on the second page, the cursor on that row", Listing());
        }
    }
}
