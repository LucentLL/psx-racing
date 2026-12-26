using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE MOVE TO THE FIRST TOUCH IS NOT SEEN (physics-1226, CarController.Catapult.cs; LAB row CRASHES: NO CATAPULT). The body
    /// is put where the crash begins, up to one step's way ahead, and the engine drops the pose it would have drawn from: at 240
    /// pictures a second a car at 100 mph went 46 cm from one picture to the next instead of 19. So what is DRAWN of the car
    /// starts at the place it had and goes the way at the speed it came with, and the camera's target with it: shell, wheels,
    /// cabin, mirrors, lamps and lens keep their places to each other. The body, and everybody who asks the car's own transform
    /// (contacts, damage, checkpoints, the AI, the replay's record), has the real place all the time: only the children are
    /// set aside, after the last script has placed them and until the next step or frame begins.
    /// </summary>
    public partial class CarController
    {
        /// <summary>The offset is gone this long after the crash at the latest (it takes one step at the speed he came with).</summary>
        const float EaseSeconds = 0.05f;
        Vector3 easeOff; float easeAt, easeMps, easeLeast;

        /// <summary>How far what is drawn stands from the car's own transform in this picture. Zero but for a step or two after a crash.</summary>
        public Vector3 DrawnOffset
        {
            get
            {
                if (easeOff == Vector3.zero) return Vector3.zero;
                float t = Time.time;
                if (Time.timeScale == 0f || Body == null || Body.isKinematic || t - easeAt > EaseSeconds) { easeOff = Vector3.zero; return easeOff; }
                if (t > easeAt)
                {
                    // (no picture may show more than the speed he came with: what the body itself still goes is taken off)
                    float goes = Mathf.Max(0f, Vector3.Dot(Body.linearVelocity, -easeOff.normalized));
                    easeOff = Vector3.MoveTowards(easeOff, Vector3.zero, Mathf.Max(easeMps - goes, easeLeast) * (t - easeAt)); easeAt = t;
                }
                return easeOff;
            }
        }

        /// <summary>The body is about to be put <paramref name="move"/> further on; it came with <paramref name="mps"/>.</summary>
        void EaseMove(Vector3 move, float mps)
        {
            easeOff = DrawnOffset - move; easeAt = Time.fixedTime; easeMps = mps; easeLeast = easeOff.magnitude / EaseSeconds;
            CrashEase.Take(this);
        }

        /// <summary>He is put somewhere else (a reset, a teleport, a replay): nothing to ease.</summary>
        public void DropEase() => easeOff = Vector3.zero;
    }

    /// <summary>Sets the drawn children of the cars that need it aside, for the drawing only.</summary>
    [DefaultExecutionOrder(1350)]   // after the lean (0), the cockpit (1000) and the rain (1100); before the contact shade (1450)
    public class CrashEase : MonoBehaviour
    {
        static CrashEase one; static readonly List<CarController> cars = new List<CarController>(); static readonly List<(Transform t, Vector3 at)> set = new List<(Transform, Vector3)>();
        public static void Take(CarController car)
        {
            if (one == null) { var go = new GameObject("CrashEase") { hideFlags = HideFlags.HideAndDontSave }; one = go.AddComponent<CrashEase>(); go.AddComponent<CrashEaseBack>(); }
            if (!cars.Contains(car)) cars.Add(car);
        }
        void LateUpdate()
        {
            Back();
            for (int c = cars.Count - 1; c >= 0; c--)
            {
                var car = cars[c]; Vector3 off = car != null ? car.DrawnOffset : Vector3.zero;
                if (off == Vector3.zero) { cars.RemoveAt(c); continue; }
                Transform root = car.transform; Vector3 local = root.InverseTransformVector(off);
                for (int i = 0; i < root.childCount; i++)
                {
                    var t = root.GetChild(i);
                    if (t.GetComponentInChildren<AudioSource>(true) != null && t.GetComponentInChildren<Renderer>(true) == null) continue;   // (what is only heard stays with the body)
                    set.Add((t, t.localPosition)); t.localPosition += local;
                }
            }
        }
        /// <summary>The offset of the car with this transform: for whoever draws by the car's own place (the camera, the cabin's cut, the contact shadow).</summary>
        public static Vector3 Of(Transform car)
        {
            for (int c = 0; c < cars.Count; c++) if (cars[c] != null && ReferenceEquals(cars[c].transform, car)) return cars[c].DrawnOffset;
            return Vector3.zero;
        }
        /// <summary>Every child back to where the scripts put it.</summary>
        public static void Back() { for (int i = 0; i < set.Count; i++) if (set[i].t != null) set[i].t.localPosition = set[i].at; set.Clear(); }
        void OnDisable() { Back(); cars.Clear(); }
    }

    /// <summary>Before anything else in the next step or frame.</summary>
    [DefaultExecutionOrder(-32000)]
    public class CrashEaseBack : MonoBehaviour { void FixedUpdate() => CrashEase.Back(); void Update() => CrashEase.Back(); }
}
