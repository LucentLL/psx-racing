using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// The engine on the rollers: his car's own voice and its own heat, without the car. A switched-off CarController stands in front
    /// of the listener for <see cref="EngineAudio"/> to read (revs, pedal, speed); nothing drives it and nothing can hit it. The
    /// sound goes through SoundMix like the car's on the road, and <see cref="EngineTemp"/> is the drive's own model, stepped by hand.
    /// </summary>
    public sealed class DynoCar : MonoBehaviour
    {
        public CarController car;
        public EngineAudio sound;
        public EngineTemp temp;
        CarSpec spec;
        AudioListener ear;

        public static DynoCar Make(Transform under, OwnedCar owned, CarSpec spec, in EngineCurve e)
        {
            var go = new GameObject("DynoCar");
            go.SetActive(false);
            go.transform.SetParent(under, false);
            var rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            rb.detectCollisions = false;
            var d = go.AddComponent<DynoCar>();
            d.spec = spec;
            d.car = go.AddComponent<CarController>();
            d.car.enabled = false;
            d.car.idleRPM = e.idle; d.car.redlineRPM = e.redline; d.car.revLimitRPM = e.limiter;
            if (spec.topSpeedMps > 1f) d.car.topSpeedMps = spec.topSpeedMps;
            d.temp = go.AddComponent<EngineTemp>();
            d.temp.enabled = false;
            d.temp.car = d.car;
            if (Application.isPlaying) { d.sound = go.AddComponent<EngineAudio>(); d.sound.car = d.car; }
            go.SetActive(true);
            d.car.currentRPM = e.idle;
            d.car.currentGear = Dyno.GearOf(spec);
            if (d.sound != null) { d.sound.SetFamily(spec); d.sound.SetVoice(spec); }
            // the car's own cooling, as a race is given it (LifeHomeScreen.FillCarRequestFor, RaceHandoffApplier)
            var t = d.temp;
            t.coolMult = Mathf.Clamp(1f / Mathf.Max(1f, FaultCatalog.Aggregate_(owned).engineWearMult), 0.3f, 1f);
            t.radiatorCond = owned.radiator; t.fanCond = owned.fan; t.hoseCond = owned.hoses; t.coolantPct = owned.coolant;
            t.engineHealth = Mathf.Clamp01(owned.engine * 0.01f);
            t.StartCold(CoolingModel.CurrentAmbientC);
            return d;
        }

        /// <summary>The drive over: a quarter of an hour in town.</summary>
        public void DroveOver() { for (int i = 0; i < 1800; i++) temp.Tick(0.5f, 0.3f, 0f, 55f); }
        /// <summary>Standing there with the engine idling.</summary>
        public void Idle(float seconds) { for (float t = 0f; t < seconds; t += 0.25f) temp.Tick(0.25f, EngineTemp.Load(0f, 0f), 0f, 0f); }

        /// <summary>What the engine's heat leaves of the power after so many seconds of this load; the car stands still, so only its own fan cools it.</summary>
        public float Heat(float dt, float load, float overRev)
        {
            if (dt > 0f) temp.Tick(dt, load, overRev, 0f);
            return temp.PowerMult;
        }

        public float Fahrenheit => temp.celsius * 1.8f + 32f;

        /// <summary>What the drums turn at, m/s, with the engine at these revs in the pull's gear.</summary>
        public float Drum(float rpm)
        {
            const float Radius = 0.31f, Final = 4.1f;
            if (ratios == null) ratios = spec.BuildGearRatios(Radius, Final);
            int g = Mathf.Clamp(Dyno.GearOf(spec), 1, ratios.Length);
            return rpm / 60f * 2f * Mathf.PI * Radius / Mathf.Max(0.05f, ratios[g - 1] * Final);
        }
        float[] ratios;

        /// <summary>What it is heard doing.</summary>
        public void Set(float rpm, float pedal)
        {
            car.currentRPM = rpm;
            car.throttleInput = pedal;
            car.speedKmh = Drum(rpm) * 3.6f;
            if (ear == null) ear = FindAnyObjectByType<AudioListener>();
            if (ear != null) transform.SetPositionAndRotation(ear.transform.position + ear.transform.forward * 4f, ear.transform.rotation * Quaternion.Euler(0f, 150f, 0f));
        }
    }

    /// <summary>A button that says whether it is being held: by a mouse or a finger here, by the pad's A or ENTER through the cursor.</summary>
    public sealed class DynoHold : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        bool down;
        public void OnPointerDown(PointerEventData e) => down = true;
        public void OnPointerUp(PointerEventData e) => down = false;
        void OnDisable() => down = false;

        public bool Held
        {
            get
            {
                if (down) return true;
                var es = EventSystem.current;
                if (es == null || es.currentSelectedGameObject != gameObject) return false;
                var pad = UnityEngine.InputSystem.Gamepad.current;
                var kb = UnityEngine.InputSystem.Keyboard.current;
                return pad != null && pad.buttonSouth.isPressed || kb != null && (kb.enterKey.isPressed || kb.numpadEnterKey.isPressed || kb.spaceKey.isPressed);
            }
        }
    }

    /// <summary>The rev counter of the run screen: a dial, its red, a needle.</summary>
    public sealed class DynoTach : MaskableGraphic
    {
        public float top = 8000f, red = 7000f;
        float rpm;
        static readonly Color Face = new Color(0.055f, 0.06f, 0.068f), Rim = new Color(0.80f, 0.84f, 0.85f), Red = new Color(0.86f, 0.15f, 0.14f), Needle = new Color(1f, 0.33f, 0.13f);

        public float Rpm { set { if (Mathf.Abs(value - rpm) < 4f) return; rpm = value; SetVerticesDirty(); } }

        /// <summary>Which way a reading points, from the middle (y up).</summary>
        public Vector2 Way(float r)
        {
            float a = Mathf.Lerp(225f, -45f, Mathf.Clamp01(r / Mathf.Max(1f, top))) * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(a), Mathf.Sin(a));
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var box = rectTransform.rect;
            Vector2 c = box.center;
            float R = Mathf.Min(box.width, box.height) * 0.5f - 2f;
            DynoChart.Disc(vh, c, R, Rim, 48);
            DynoChart.Disc(vh, c, R - 2.4f, Face, 48);
            var arc = new Vector2[9];
            for (int i = 0; i < arc.Length; i++) arc[i] = c + Way(Mathf.Lerp(red, top, i / (arc.Length - 1f))) * (R - 7f);
            DynoChart.Strip(vh, arc, 6f, Red);
            for (int k = 0; k * 1000f <= top + 1f; k++)
                DynoChart.Strip(vh, new[] { c + Way(k * 1000f) * (R - 4f), c + Way(k * 1000f) * (R - 14f) }, 2.4f, Rim);
            var w = Way(rpm);
            DynoChart.Strip(vh, new[] { c - w * 10f, c + w * (R - 16f) }, 3.6f, Needle);
            DynoChart.Disc(vh, c, 6f, Rim, 18);
        }
    }
}
