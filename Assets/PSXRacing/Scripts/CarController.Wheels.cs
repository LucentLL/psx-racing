using PSXRacing.LifeSim;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// A SET OF WHEELS IN ANOTHER SIZE, on the road (WheelSize, WheelFit): grip of each axle, the car's weight, the share of its pull that is left for it, a wide
    /// tire in standing water, and a set that rubs: less lock, a sound where it touches (WheelRub). Track and drawing come with the car's fit (CarBody). All of
    /// it is exactly 1 or 0 for a car on its own size or on a set without one: nothing changes for them, nor for any rival.
    /// </summary>
    public partial class CarController
    {
        /// <summary>The set on this car (a key, WheelKinds). Given before ApplySpec, which puts it to work.</summary>
        [System.NonSerialized] public string wheelSet = "";
        float sizeMuF = 1f, sizeMuR = 1f, sizeWetF = 1f, sizeWetR = 1f, sizePull = 1f; int sizeLockDeg = WheelSize.FullLock; bool sizeRubs, sizeRubsAlways; int sizeRubAxle;
        /// <summary>What the set weighs more than the car's own (kg), for ApplySpec.</summary>
        int SizeKg(CarSpec spec)
        {
            sizeMuF = sizeMuR = sizeWetF = sizeWetR = sizePull = 1f; sizeLockDeg = WheelSize.FullLock; sizeRubs = sizeRubsAlways = false; sizeRubAxle = 0; if (spec == null || !WheelSize.Read(wheelSet, out var z)) return 0;
            var e = WheelSize.On(spec, z, WheelKinds.Light(wheelSet)); sizeMuF = e.gripF; sizeMuR = e.gripR; sizeWetF = e.wetF; sizeWetR = e.wetR; sizePull = e.pull;
            var v = WheelFit.Of(spec, z); sizeRubs = v.result == WheelFit.Result.Rubs; sizeRubsAlways = sizeRubs && (v.axle == 1 || v.lockDeg <= 0); sizeRubAxle = v.axle; sizeLockDeg = v.axle == 0 ? v.lockDeg : WheelSize.FullLock;
            if (sizeRubs && GetComponent<WheelRub>() == null) gameObject.AddComponent<WheelRub>(); return WheelSize.KgOn(wheelSet, spec);
        }
        /// <summary>Less lock for a tire that touches the fender: two degrees past where it begins, and never so little that he cannot turn round.</summary>
        float SizeLock(float maxSteer) => sizeLockDeg >= WheelSize.FullLock ? maxSteer : Mathf.Min(maxSteer, Mathf.Max(20f, sizeLockDeg + 2f));

        /// <summary>How hard a tire rubs at this moment (0 to 1), and on which axle.</summary>
        public float Rubbing(out int axle)
        {
            axle = sizeRubAxle; if (!sizeRubs || Mathf.Abs(forwardSpeed) < 1f) return 0f; float at = 0f; int l = axle * 2;
            for (int i = l; i < l + 2; i++) { if (!wheelGrounded[i]) continue; float up = Mathf.Clamp01((wheelLoad[i] / Mathf.Max(1f, massKg * 2.4525f) - 1.25f) / 0.6f); at = Mathf.Max(at, sizeRubsAlways ? up : Mathf.Clamp01((Mathf.Abs(steerAngleDeg) - sizeLockDeg + 1f) / 3f) * (0.35f + 0.65f * up)); }
            return at;
        }
    }

    /// <summary>The sound of a tire on the inside of a fender: a dull hiss in the wheel's own beat. Only on a car whose set rubs.</summary>
    public sealed class WheelRub : MonoBehaviour
    {
        static AudioClip clip; CarController car; AudioSource src; float heard;
        static AudioClip Hiss()
        {
            if (clip != null) return clip; const int Hz = 22050; var d = new float[Hz]; var r = new System.Random(5); float a = 0f, b = 0f;
            // (noise through two soft filters, once as loud every quarter of the loop: the seam of the tire; the ends are laid over one another)
            for (int i = 0; i < Hz; i++) { float n = (float)r.NextDouble() * 2f - 1f; a += 0.16f * (n - a); b += 0.02f * (a - b); float t = i * 4f / Hz % 1f; d[i] = (a - b) * (0.55f + 0.45f * Mathf.Exp(-18f * t * t)) * 1.6f; }
            for (int i = 0; i < 1000; i++) { float k = i / 1000f; d[i] = d[i] * k + d[Hz - 1000 + i] * (1f - k); } var cut = new float[Hz - 1000]; System.Array.Copy(d, cut, cut.Length); clip = AudioClip.Create("WheelRub", cut.Length, 1, Hz, false); clip.SetData(cut, 0); return clip;
        }
        void Update()
        {
            if (car == null) { car = GetComponent<CarController>(); if (car == null) return; } float want = car.Rubbing(out int axle); heard = Mathf.MoveTowards(heard, want, Time.deltaTime * 6f); if (heard <= 0.001f && src == null) return;
            if (src == null)
            {
                var o = new GameObject("snd_wheel_rub"); o.transform.SetParent(transform, false); src = o.AddComponent<AudioSource>(); src.clip = Hiss(); src.loop = true; src.playOnAwake = false; src.volume = 0f; src.spatialBlend = 1f; src.rolloffMode = AudioRolloffMode.Linear; src.minDistance = 4f; src.maxDistance = 45f; src.dopplerLevel = 0f; SoundMix.Route(src); src.Play();
            }
            src.transform.localPosition = new Vector3(0f, 0f, (axle == 0 ? 0.5f : -0.5f) * car.wheelbase); src.volume = Time.timeScale > 0f ? 0.5f * heard : 0f; src.pitch = Mathf.Clamp(Mathf.Abs(car.forwardSpeed) / 14f, 0.5f, 1.8f);
        }
    }
}
