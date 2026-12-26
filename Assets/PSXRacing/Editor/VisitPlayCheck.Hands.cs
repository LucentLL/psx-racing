using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using PSXRacing.LifeSim;
using PSXRacing.OnFoot;
using PSXRacing.Town;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// The errand on foot with the pad, with the keys and with a finger: each device by its own events, the other two put away (the words on
    /// the glass follow). Used by the driven run (VisitPlayCheck.Driven.cs): out of the car, all the way round the seller's, the talk, under
    /// it, back, into his own car, which stands where it stood.
    /// </summary>
    public partial class PhoneFootCheckRunner
    {
        string hands = "pad"; Touchscreen screen; Vector2 thumb, look; bool thumbOn, lookOn;

        IEnumerator Take(string with)
        {
            Let();
            hands = with;
            if (with == "pad") { if (pad == null) pad = InputSystem.AddDevice<Gamepad>(); }
            else if (pad != null) { InputSystem.RemoveDevice(pad); pad = null; }
            if (with == "finger") { if (screen == null) screen = InputSystem.AddDevice<Touchscreen>(); }
            else if (screen != null) { InputSystem.RemoveDevice(screen); screen = null; }
            if (TouchControls.Instance != null) TouchControls.Instance.SetVisible(with == "finger" && !ForecourtMode.OnFoot);
            yield return Frames(5);
        }

        /// <summary>One frame of walking and looking: both -1..1, x to the right, y ahead or up.</summary>
        void Go(Vector2 move, Vector2 turn)
        {
            if (hands == "pad") InputSystem.QueueStateEvent(pad, new GamepadState { leftStick = move, rightStick = turn });
            else if (hands == "keys")
            {
                var down = new System.Collections.Generic.List<Key>();
                if (move.y > 0.38f) down.Add(Key.W); if (move.y < -0.38f) down.Add(Key.S); if (move.x > 0.38f) down.Add(Key.D); if (move.x < -0.38f) down.Add(Key.A);
                // (an arrow is all or nothing: for a little turn it is tapped every third frame)
                bool tap = Time.frameCount % 3 == 0;
                if (Mathf.Abs(turn.x) > 0.6f || turn.x != 0f && tap) down.Add(turn.x > 0f ? Key.RightArrow : Key.LeftArrow);
                if (turn.y != 0f && tap) down.Add(turn.y > 0f ? Key.UpArrow : Key.DownArrow);
                InputSystem.QueueStateEvent(keys, new KeyboardState(down.ToArray()));
            }
            else
            {
                Vector2 low = new Vector2(Screen.width * 0.15f, Screen.height * 0.25f);
                if (move.sqrMagnitude > 0.01f)
                {
                    thumb = low + move * (Screen.height * 0.13f);
                    InputSystem.QueueStateEvent(screen, new TouchState { touchId = 7, phase = thumbOn ? UnityEngine.InputSystem.TouchPhase.Moved : UnityEngine.InputSystem.TouchPhase.Began, position = thumbOn ? thumb : low });
                    thumbOn = true;
                }
                else if (thumbOn) { InputSystem.QueueStateEvent(screen, new TouchState { touchId = 7, phase = UnityEngine.InputSystem.TouchPhase.Ended, position = thumb }); thumbOn = false; }
                if (turn.sqrMagnitude > 0.001f)
                {
                    if (!lookOn || look.x > Screen.width * 0.95f || look.x < Screen.width * 0.5f || look.y > Screen.height * 0.9f || look.y < Screen.height * 0.1f)
                    {
                        if (lookOn) InputSystem.QueueStateEvent(screen, new TouchState { touchId = 8, phase = UnityEngine.InputSystem.TouchPhase.Ended, position = look });
                        else { look = new Vector2(Screen.width * 0.72f, Screen.height * 0.5f); InputSystem.QueueStateEvent(screen, new TouchState { touchId = 8, phase = UnityEngine.InputSystem.TouchPhase.Began, position = look }); }
                        lookOn = !lookOn;
                    }
                    else { look += turn * (Screen.height * 0.02f); InputSystem.QueueStateEvent(screen, new TouchState { touchId = 8, phase = UnityEngine.InputSystem.TouchPhase.Moved, position = look }); }
                }
                else if (lookOn) { InputSystem.QueueStateEvent(screen, new TouchState { touchId = 8, phase = UnityEngine.InputSystem.TouchPhase.Ended, position = look }); lookOn = false; }
            }
        }

        /// <summary>Everything let go.</summary>
        void Let()
        {
            if (hands == "pad" && pad != null) InputSystem.QueueStateEvent(pad, new GamepadState());
            else if (hands == "keys") InputSystem.QueueStateEvent(keys, new KeyboardState());
            else if (hands == "finger" && screen != null)
            {
                if (thumbOn) InputSystem.QueueStateEvent(screen, new TouchState { touchId = 7, phase = UnityEngine.InputSystem.TouchPhase.Ended, position = thumb });
                if (lookOn) InputSystem.QueueStateEvent(screen, new TouchState { touchId = 8, phase = UnityEngine.InputSystem.TouchPhase.Ended, position = look });
            }
            thumbOn = lookOn = false;
        }

        FootTouchPanel Glove => FindObjectsByType<FootTouchPanel>().FirstOrDefault(p => p.isActiveAndEnabled);

        /// <summary>The first and the second thing he is offered on foot; the door from the car.</summary>
        IEnumerator Do1() { if (hands == "pad") yield return Press(GamepadButton.South); else if (hands == "keys") yield return Type(Key.F); else yield return Tap(screen, (RectTransform)Of(Glove, "useRect")); yield return Frames(6); }
        IEnumerator Do2() { if (hands == "pad") yield return Press(GamepadButton.West); else if (hands == "keys") yield return Type(Key.E); else yield return Tap(screen, (RectTransform)Of(Glove, "use2Rect")); yield return Frames(6); }
        IEnumerator DoOut() { if (hands == "pad") yield return Press(GamepadButton.West); else if (hands == "keys") yield return Type(Key.E); else yield return Finger(screen, TouchControls.Instance.ActionRect); yield return Frames(3); }

        IEnumerator DoBack()
        {
            if (hands == "pad") yield return Press(GamepadButton.East);
            else if (hands == "keys") yield return Type(Key.Escape);
            else
            {
                var back = FindObjectsByType<Button>().FirstOrDefault(b => b.isActiveAndEnabled && b.IsInteractable() && b.name.StartsWith("Btn_") && b.name.EndsWith("BACK")) ?? Find("Btn_BACK_TO_CAR")?.GetComponent<Button>();
                if (back == null) { Check(false, "a BACK for the finger"); yield break; }
                yield return Finger(screen, (RectTransform)back.transform);
            }
            yield return Frames(6);
        }

        /// <summary>A button of the page: the finger on it; keys and pad go there from where they stand, by their arrows, and press.</summary>
        IEnumerator Choose(string name)
        {
            var on = Find(name);
            Check(on != null, name + " is on the page (" + hands + ")");
            if (on == null) yield break;
            if (hands == "finger") { yield return Finger(screen, (RectTransform)on.transform); yield break; }
            int steps = 0; string way = "";
            for (; steps < 24; steps++)
            {
                var es = EventSystem.current; var now = es != null ? es.currentSelectedGameObject : null;
                if (now == on.gameObject) break;
                Vector3 d = now != null ? on.transform.position - now.transform.position : Vector3.down;
                bool flat = Mathf.Abs(d.x) > Mathf.Abs(d.y) * 1.2f; if (steps % 5 == 4) flat = !flat;
                way += flat ? (d.x > 0f ? ">" : "<") : (d.y > 0f ? "^" : "v");
                if (hands == "pad") yield return Press(flat ? (d.x > 0f ? GamepadButton.DpadRight : GamepadButton.DpadLeft) : (d.y > 0f ? GamepadButton.DpadUp : GamepadButton.DpadDown));
                else yield return Type(flat ? (d.x > 0f ? Key.RightArrow : Key.LeftArrow) : (d.y > 0f ? Key.UpArrow : Key.DownArrow));
            }
            var at = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            Check(at == on.gameObject, name + ", by the " + hands + "'s arrows", steps + " presses " + way + (at != on.gameObject ? ", stands on " + (at != null ? at.name : "nothing") : ""));
            if (hands == "pad") yield return Press(GamepadButton.South); else yield return Type(Key.Enter);
            yield return Frames(4);
        }

        /// <summary>To the door of his own car, round the seller's, never through it.</summary>
        IEnumerator ToOwnDoor(CarController car, Transform seller, Action<bool> done)
        {
            Vector3 door = car.transform.position - car.transform.right * 1.75f + car.transform.forward * 0.2f;
            Vector3 local = seller.InverseTransformPoint(Walk.transform.position), goal = seller.InverseTransformPoint(door);
            var ring = Ring(seller); Vector3 On(Vector2 c) => seller.TransformPoint(new Vector3(c.x, 0f, c.y));
            foreach (var c in new[] { local.x < 0f ? 0 : 6, goal.x < 0f ? 0 : 6 }) if (Vector2.Distance(Flat(On(ring[c])), Flat(Walk.transform.position)) > 0.8f && goal.z > 0f) yield return WalkTo(On(ring[c]), null, 9f);
            yield return WalkTo(door, done, 14f);
            yield return LookOver(car.transform.position + Vector3.up * 0.8f);
        }

        static string Offered() { var h = FindFirstObjectByType<FootInteractor>(); return h == null ? "nobody there" : h.Current == null ? "nothing" : h.Current.name + ": " + h.Current.title + " / " + h.Current.action + " / " + h.Current.action2; }

        /// <summary>The whole visit without buying, from his own seat and back to it, by this device.</summary>
        IEnumerator VisitBy(string with, CityVisit here, CarController car, Transform seller)
        {
            yield return Take(with);
            string by = " (" + with + ")"; Vector3 stood = car.transform.position; var faced = car.transform.rotation;
            yield return Until(() => ForecourtMode.OfferGetOut, 4f);
            string word = ForecourtMode.Prompt;
            yield return DoOut();
            yield return Until(() => ForecourtMode.OnFoot, 6f);
            Check(ForecourtMode.OnFoot, "out of the car" + by, "\"" + word + "\"");
            if (!ForecourtMode.OnFoot) yield break;
            yield return Frames(15);
            yield return RoundIt(seller);
            yield return LookOver(seller.position + Vector3.up * 0.9f);
            Check(Offered().StartsWith("SellerCar"), "he is offered the seller" + by, Offered());
            yield return Do1();
            menu = Of(here, "page") as LifeHomeScreen;
            Check(menu != null && Get<string>("tab") == "viewing", "he talks to the seller" + by, menu != null ? Get<string>("tab") : "no page");
            if (menu == null) yield break;
            yield return DoBack();
            Check(Of(here, "page") as LifeHomeScreen == null && Walk != null && Walk.enabled && !PauseMenu.IsOpen, "back at the car" + by);
            yield return Do2();
            menu = Of(here, "page") as LifeHomeScreen;
            Check(menu != null && Get<string>("tab") == "inspect", "under the car" + by, menu != null ? Get<string>("tab") : "no page");
            for (int i = 0; i < 3 && Of(here, "page") as LifeHomeScreen != null; i++) yield return DoBack();
            Check(Of(here, "page") as LifeHomeScreen == null && Walk != null && Walk.enabled, "and back at the car" + by);
            bool at = false;
            yield return ToOwnDoor(car, seller, o => at = o);
            Check(at && Offered().Contains("GET IN"), "at his own car's door" + by, Offered());
            yield return Do1();
            yield return Until(() => !ForecourtMode.OnFoot, 8f);
            yield return Frames(10);
            Check(!ForecourtMode.OnFoot && Vector3.Distance(car.transform.position, stood) < 0.25f && Quaternion.Angle(car.transform.rotation, faced) < 3f, "in his own car, where it stood" + by, (Vector3.Distance(car.transform.position, stood) * 100f).ToString("0") + " cm");
        }
    }
}
