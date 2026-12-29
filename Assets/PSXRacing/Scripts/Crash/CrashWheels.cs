using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE DRAWN WHEELS OF A CAR STRUCK HARD IN THE FRONT (LAB "frontpush", 12-29): driven back in the arch and askew, as far as the crash
    /// worked out (<see cref="CrashWork.shoved"/>). It moves the holder under each hub (or the parked prop's), never the hub: suspension,
    /// steering and grip read the hub and know nothing of it. Sits on the body it belongs to; asleep on a car whose wheels stand right.
    /// </summary>
    [DefaultExecutionOrder(950)]
    public class CrashWheels : MonoBehaviour
    {
        Transform frame;
        readonly Transform[] holder = new Transform[4];
        readonly Vector3[] restP = new Vector3[4], putP = new Vector3[4], go = new Vector3[4];
        readonly Quaternion[] restQ = new Quaternion[4], putQ = new Quaternion[4];
        readonly bool[] held = new bool[4];
        bool any;

        /// <summary>The wheels of this body: a car's own (null where it has none that can be moved, traffic).</summary>
        public static CrashWheels For(MeshFilter body)
        {
            if (body == null) return null;
            var c = body.GetComponentInParent<CrashWheels>(true);
            if (c != null && c.frame != null) return c;
            var car = body.GetComponentInParent<CarBody>(true);
            return car != null && car.bodyFilter != null ? Bind(car.bodyFilter, car.transform, car.wheelRenderers) : null;
        }

        /// <summary><paramref name="frame"/>: the car's own (nose +Z, up +Y); <paramref name="wheels"/>: FL, FR, RL, RR, each under its holder.</summary>
        public static CrashWheels Bind(MeshFilter body, Transform frame, Renderer[] wheels)
        {
            if (body == null || frame == null || wheels == null || wheels.Length < 4) return null;
            for (int i = 0; i < 4; i++) if (wheels[i] == null || wheels[i].transform.parent == null) return null;
            var c = body.GetComponent<CrashWheels>();
            if (c == null) { c = body.gameObject.AddComponent<CrashWheels>(); c.enabled = false; }
            c.frame = frame;
            for (int i = 0; i < 4; i++)
            {
                var h = wheels[i].transform.parent;
                if (c.holder[i] == h) continue;
                c.Back(i); c.holder[i] = h;
            }
            return c;
        }

        /// <summary>Where they stand from now on (null: where they belong).</summary>
        public static void Put(MeshFilter body, Vector3[] shoved)
        {
            var c = body != null ? body.GetComponent<CrashWheels>() : null;
            if (c == null) return;
            c.any = false;
            for (int i = 0; i < 4; i++) { c.go[i] = shoved != null ? shoved[i] : Vector3.zero; if (c.go[i] == Vector3.zero) c.Back(i); else c.any = true; }
            c.enabled = c.any;
            if (c.any) c.LateUpdate();
        }

        void Back(int i)
        {
            if (!held[i]) return;
            held[i] = false;
            var h = holder[i];
            // (a car re-fitted in between has put its holders where they belong itself)
            if (h != null && h.localPosition == putP[i] && h.localRotation == putQ[i]) { h.localPosition = restP[i]; h.localRotation = restQ[i]; }
        }

        void LateUpdate()
        {
            if (!any || frame == null) { enabled = false; return; }
            for (int i = 0; i < 4; i++)
            {
                var h = holder[i];
                if (h == null || go[i] == Vector3.zero) continue;
                if (!held[i] || h.localPosition != putP[i] || h.localRotation != putQ[i]) { restP[i] = h.localPosition; restQ[i] = h.localRotation; held[i] = true; }
                // (the hub above it steers: the shove is along the car, not along the wheel)
                var up = h.parent;
                Quaternion into = up != null ? Quaternion.Inverse(up.rotation) * frame.rotation : frame.rotation;
                h.localPosition = restP[i] + into * new Vector3(go[i].x, 0f, go[i].y);
                h.localRotation = into * Quaternion.Euler(0f, go[i].z, 0f) * Quaternion.Inverse(into) * restQ[i];
                putP[i] = h.localPosition; putQ[i] = h.localRotation;
            }
        }

        void OnDisable() { if (!any) for (int i = 0; i < 4; i++) Back(i); }
    }
}
