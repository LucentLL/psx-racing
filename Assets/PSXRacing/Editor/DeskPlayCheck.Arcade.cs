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
            for (int i = 0; i < 200 && ListPage > 0; i++) yield return Press(GamepadButton.LeftShoulder);
            yield return Turns("Btn_model_");
            ArcadeMode.Simulate(false);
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
