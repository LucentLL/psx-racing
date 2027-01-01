using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// WHAT THE HANDS AND FEET DO, in pictures, by the pad's own buttons (2026-12-31): a shift and the e-brake from the
    /// seat and from outside, the clutch, heel and toe; and the hand on the boxes against a shift and the e-brake, by
    /// hand and automatic. A thirtieth of a second a frame, whatever the drawing takes.
    ///   -executeMethod PSXRacing.EditorTools.CockpitLookPlayCheck.Sheet -> Screenshots/CockpitSheet, PSXRacing_cockpitlook_sheet.txt
    /// </summary>
    public partial class CockpitLookPlayCheckRunner
    {
        Vector3 eye; float k, side; Camera cam; CockpitInterior ci; float fov;

        /// <summary>Only the pictures are drawn: every camera is off while the editor draws its frame, and on again for the
        /// scripts (drawn by the processor a frame takes a second, and the sheet needs some hundred).</summary>
        static readonly System.Collections.Generic.List<Camera> resting = new System.Collections.Generic.List<Camera>();
        [DefaultExecutionOrder(32000)]
        class CamerasOff : MonoBehaviour
        {
            void LateUpdate()
            {
                foreach (var c in Camera.allCameras) if (c != null && c.enabled) { c.enabled = false; resting.Add(c); }
                foreach (var cr in FindObjectsByType<CarReflections>()) if (cr != null) cr.enabled = false;
            }
        }
        [DefaultExecutionOrder(-32000)]
        class CamerasOn : MonoBehaviour
        {
            void Update() { foreach (var c in resting) if (c != null) c.enabled = true; resting.Clear(); }
        }

        void PadAll(float gas, float brake, params GamepadButton[] b)
        {
            var s = new GamepadState { rightTrigger = gas, leftTrigger = brake };
            foreach (var x in b) s = s.WithButton(x);
            InputSystem.QueueStateEvent(pad, s);
        }

        string State => $"gear {car.currentGear}, {(car.manualMode ? "manual" : "automatic")}, e-brake {(car.handbrakeInput ? "on" : "off")}, {car.speedKmh:0} km/h, hand on the boxes {PizzaHold.Amount:0.0}, {PizzaHold.Hint ?? "no hint"}";

        /// <summary>The moment held still, and pictures of it: eye and target in the car's own meters.</summary>
        IEnumerator Snap(string name, params (string tag, Vector3 from, Vector3 to, float fov)[] views)
        {
            CockpitLookPlayCheck.log.AppendLine($"  {name}: {State}");
            Time.timeScale = 0.001f; yield return null;
            var t = car.transform; float was = cam.fieldOfView;
            foreach (var v in views)
            {
                cam.fieldOfView = v.fov; Vector3 a = t.TransformPoint(v.from), b = t.TransformPoint(v.to);
                PSXScreenshotTool.ShotAs(cam, "CockpitSheet/" + name + "_" + v.tag, a, Quaternion.LookRotation(b - a, t.up));
            }
            cam.fieldOfView = was; Time.timeScale = 1f; yield return null;
        }

        /// <summary>The inboard arm in every frame it is away from the rim: how far its shoulder came forward, how far the upper arm's end is off it, both lengths, and how deep it is in the wheel and the cabin.</summary>
        float came, off, deepWheel, deepCabin; Vector2 upper, fore;
        void Fresh() { came = off = deepWheel = deepCabin = 0f; upper = fore = new Vector2(9f, 0f); }
        void LateUpdate()
        {
            if (ci == null || ci.Arms == null || ci.Arms.Plan.R.mode != CockpitArms.Mode.Away) return; var a = ci.Arms;
            a.ChainNow(false, out var s, out var e, out var w, out var end, out _); a.Depths(out float f, out float h, out float fa); var at = CockpitArms.ShoulderJoint; at.x = -at.x; at += CockpitModel.L.eye;
            came = Mathf.Max(came, (s - at).magnitude); off = Mathf.Max(off, (end - s).magnitude); deepWheel = Mathf.Max(deepWheel, f, Mathf.Max(h, fa)); deepCabin = Mathf.Max(deepCabin, a.CabinDepth());
            float u = (end - e).magnitude, l = (w - e).magnitude; upper = new Vector2(Mathf.Min(upper.x, u), Mathf.Max(upper.y, u)); fore = new Vector2(Mathf.Min(fore.x, l), Mathf.Max(fore.y, l));
        }
        void Measured(string what) => Check(off < 0.03f && deepWheel < 0.005f && deepCabin < 0.005f && upper.y - upper.x < 0.002f && fore.y - fore.x < 0.002f, what + ": the arm keeps its length and goes through nothing",
            $"shoulder {came * 100f:0.0} cm forward, upper arm {upper.x * 100f:0.0}-{upper.y * 100f:0.0} cm, {off * 100f:0.0} cm off it, forearm {fore.x * 100f:0.0}-{fore.y * 100f:0.0} cm, in the wheel {deepWheel * 1000f:0} mm, in the cabin {deepCabin * 1000f:0} mm");

        Vector3 From(float inboard, float up, float ahead) => eye + new Vector3(side * inboard, up, ahead) * k;

        IEnumerator Sheet()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) { Check(false, "an editor that draws"); yield break; }
            gameObject.AddComponent<CamerasOn>(); gameObject.AddComponent<CamerasOff>(); Time.captureDeltaTime = 1f / 30f;
            yield return Ready(); if (car == null || !input.inputEnabled) yield break;
            foreach (var old in System.IO.Directory.Exists("Screenshots/CockpitSheet") ? System.IO.Directory.GetFiles("Screenshots/CockpitSheet") : new string[0]) System.IO.File.Delete(old);
            System.IO.Directory.CreateDirectory("Screenshots/CockpitSheet");
            ChaseCamera.PreviewView(ChaseCamera.View.Cockpit); yield return Sec(1f);
            cam = Camera.main; ci = FindAnyObjectByType<CockpitInterior>(); Check(cam != null && ci != null, "a cabin"); if (cam == null || ci == null) yield break;
            eye = car.transform.InverseTransformPoint(cam.transform.position); k = ci.Current.scale > 0f ? ci.Current.scale : 1f; side = CockpitLook.PassengerSign; fov = cam.fieldOfView;
            var start = car.transform.position; var way = car.transform.rotation;
            var knob = ("lever", From(0f, 0f, 0f), From(0.36f, -0.48f, 0.34f), fov);
            var feet = ("feet", From(0.03f, -0.27f, 0.60f), From(0f, -0.80f, 1.04f), 66f);
            // (from outside in the car's own meters: DriverShots' places, the passenger's side for the hand)
            var pane = ("pane", new Vector3(side * 2.9f, eye.y + 0.30f, 0.75f), new Vector3(-side * 0.10f, eye.y - 0.24f, 0f), 24f);
            var door = ("door", new Vector3(-side * 2.9f, eye.y + 0.35f, 0.55f), new Vector3(0f, eye.y - 0.24f, 0.05f), 24f);
            var front = ("front", new Vector3(side * 0.5f, eye.y + 0.75f, 4.2f), new Vector3(0f, eye.y - 0.25f, 0.1f), 20f);

            // ---- by hand, from the seat: every other frame of a shift, a pull, a downshift on the brake
            // (a pad has no button for it: the first shift by hand is it)
            PadAll(0f, 0f, GamepadButton.RightShoulder); yield return Frames(3); PadAll(0f, 0f); yield return Sec(1.2f);
            PadAll(0f, 0f, GamepadButton.LeftShoulder); yield return Frames(3); PadAll(0f, 0f); yield return Sec(1.2f); Check(car.manualMode, "RB, LB: by hand");
            yield return Snap("in_0rest", knob, feet); Fresh();
            PadAll(0f, 0f, GamepadButton.RightShoulder);
            for (int i = 1; i <= 7; i++) { yield return Frames(2); if (i == 2) PadAll(0f, 0f); yield return Snap("in_1shift" + i, knob, feet); }
            yield return Sec(0.8f); Measured("shift, left-hand drive"); Fresh();
            PadAll(0f, 0f, GamepadButton.East); for (int i = 1; i <= 4; i++) { yield return Frames(3); yield return Snap("in_2ebrake" + i, knob); }
            yield return Sec(0.4f); Check(car.handbrakeInput, "B: the e-brake"); yield return Snap("in_2ebrake", knob);
            PadAll(0f, 0f); yield return Sec(0.8f); Measured("e-brake, left-hand drive");
            PadAll(0f, 0.7f); yield return Sec(0.5f); PadAll(0f, 0.7f, GamepadButton.LeftShoulder);
            for (int i = 1; i <= 5; i++) { yield return Frames(2); if (i == 2) PadAll(0f, 0.7f); yield return Snap("in_3heeltoe" + i, feet); }
            PadAll(0f, 0f); yield return Sec(0.8f);

            // ---- the other drive side (the cabin turns round where it stands)
            DriveSide.Override = true; yield return Sec(0.6f); side = CockpitLook.PassengerSign; eye = car.transform.InverseTransformPoint(cam.transform.position); Check(side < 0f, "right-hand drive");
            knob = ("lever", From(0f, 0f, 0f), From(0.36f, -0.48f, 0.34f), fov); Fresh(); PadAll(0f, 0f, GamepadButton.RightShoulder);
            for (int i = 1; i <= 7; i++) { yield return Frames(2); if (i == 2) PadAll(0f, 0f); if (i == 3 || i == 5 || i == 7) yield return Snap("rhd_1shift" + i, knob); }
            yield return Sec(0.8f); Measured("shift, right-hand drive"); Fresh(); PadAll(0f, 0f, GamepadButton.East); yield return Sec(0.9f); yield return Snap("rhd_2ebrake", knob);
            PadAll(0f, 0f, GamepadButton.LeftShoulder); yield return Frames(3); PadAll(0f, 0f); yield return Sec(1.2f); Measured("e-brake, right-hand drive");
            DriveSide.Override = null; yield return Sec(0.6f); side = CockpitLook.PassengerSign; eye = car.transform.InverseTransformPoint(cam.transform.position);

            // ---- the same from outside
            ChaseCamera.PreviewView(ChaseCamera.View.Chase); yield return Sec(0.8f);
            yield return Snap("out_0rest", pane, door, front);
            PadAll(0f, 0f, GamepadButton.RightShoulder);
            for (int i = 1; i <= 6; i++) { yield return Frames(2); if (i == 2) PadAll(0f, 0f); yield return Snap("out_1shift" + i, pane, door, front); }
            yield return Sec(0.8f);
            PadAll(0f, 0f, GamepadButton.East); yield return Sec(0.6f); yield return Snap("out_2ebrake", pane, door, front);
            PadAll(0f, 0f); yield return Sec(0.8f);

            // ---- the hand on the boxes: refused by hand, done by an automatic
            ChaseCamera.PreviewView(ChaseCamera.View.Cockpit); yield return Sec(0.5f);
            var cargo = PizzaCargo.Spawn(car, new[] { 0, 3, 6 }, 2); Check(cargo != null, "(three pizzas and two bottles)"); if (cargo == null) yield break; yield return Sec(1f);
            var both = ("seat", From(0f, 0f, 0f), From(0.52f, -0.42f, 0.34f), 74f);
            int gear = car.currentGear;
            PadAll(0f, 0f, GamepadButton.South); yield return Sec(0.9f); yield return Snap("box_1manual_held", both);
            PadAll(0f, 0f, GamepadButton.South, GamepadButton.RightShoulder); yield return Frames(3); PadAll(0f, 0f, GamepadButton.South); yield return Frames(5);
            Check(car.currentGear == gear && PizzaHold.Holding, "manual, boxes held: RB changes nothing", State); yield return Snap("box_2manual_RB", both);
            PadAll(0f, 0f, GamepadButton.South, GamepadButton.East); yield return Sec(0.4f);
            Check(!car.handbrakeInput && PizzaHold.Holding, "manual, boxes held: B pulls nothing", State); yield return Snap("box_3manual_B", both);
            PadAll(0f, 0f); yield return Sec(0.5f); Keys(Key.M); yield return Frames(3); Keys(); yield return Frames(3); Check(!car.manualMode, "M: automatic");
            car.TeleportTo(start, way); yield return Sec(0.3f);
            PadAll(0f, 0f, GamepadButton.South); yield return Sec(0.9f); gear = car.currentGear;
            PadAll(1f, 0f, GamepadButton.South); for (float t = Time.time; Time.time - t < 7f && (car.currentGear <= gear || car.currentGear < 2);) yield return null; yield return Frames(4);
            Check(car.currentGear > gear && PizzaHold.Holding && PizzaHold.Amount >= 1f, "automatic, boxes held: it drives and changes up by itself", State); yield return Snap("box_4auto_drives", both);
            PadAll(0f, 0f, GamepadButton.South, GamepadButton.East); yield return Sec(0.45f);
            Check(car.handbrakeInput && !PizzaHold.Holding, "automatic, boxes held: B pulls the e-brake, the hand goes there for it", State); yield return Snap("box_5auto_B", both);
            PadAll(0f, 0.6f, GamepadButton.South); yield return Sec(0.8f);
            Check(PizzaHold.Holding && PizzaHold.Amount >= 1f, "B let go: back on the boxes", State); yield return Snap("box_6auto_again", both);
            PadAll(0f, 0f); Time.captureDeltaTime = 0f;
        }
    }
}
