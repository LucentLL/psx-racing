using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// SOUNDS-1224: traffic going by. Moving traffic had no sound at all, so an oncoming car on a two-lane road passed
    /// in silence. The three nearest cars that move get a voice: the tyres' roar at their own speed, in the place where
    /// they are, with doppler, so it comes and goes by itself. Three voices for any amount of traffic; the list is
    /// looked through five times a second.
    /// Made by <see cref="RollAudio"/> for the scene the player drives in; the same LAB row.
    /// </summary>
    public sealed class TrafficRoll : MonoBehaviour
    {
        const int Voices = 3;
        const float Reach = 75f, Near = 5f;
        sealed class Voice { public AudioSource src; public AudioLowPassFilter wall; public Rigidbody of; public float gain, tone; public Vector3 was; }
        readonly Voice[] v = new Voice[Voices];
        readonly Rigidbody[] best = new Rigidbody[Voices];
        readonly float[] bestD = new float[Voices];
        readonly bool[] bestHeavy = new bool[Voices];
        float nextLook;
        Transform ear;
        CarController own;
        static TrafficRoll me;
        /// <summary>For the checks: cars given a voice since the scene loaded, and the loudest it has been.</summary>
        public static int Heard; public static float Loudest;

        public static void Ensure(CarController player) { if (me == null) me = new GameObject("TrafficRoll").AddComponent<TrafficRoll>(); me.own = player; }

        void Awake()
        {
            var clip = PackSounds.One("roll_high");
            for (int i = 0; i < Voices; i++)
            {
                var go = new GameObject("snd_traffic" + i);
                go.transform.SetParent(transform, false);
                var s = go.AddComponent<AudioSource>();
                s.clip = clip; s.loop = true; s.playOnAwake = false; s.volume = 0f;
                s.spatialBlend = 1f; s.rolloffMode = AudioRolloffMode.Logarithmic; s.minDistance = Near; s.maxDistance = Reach; s.dopplerLevel = 1f; s.spread = 40f;
                SoundMix.Route(s);
                AudioLoopStarter.PlayLoop(s);
                v[i] = new Voice { src = s };
            }
        }

        /// <summary>LUFS at 5 m, the next lane as seen from behind the car. A slow car is heard by its engine rather than its tyres,
        /// so it falls off with the speed only half as fast as the player's own rolling: in the street, beside his engine at
        /// idle (about -21), a car at 35 km/h was 15 dB under it.</summary>
        public static float Level(float mps) => Mathf.Min(-21f + 11f * Mathf.Log10(Mathf.Max(mps, 1f) / 27.8f), -16f);

        /// <summary>The speed a car is as loud as: its own, or a share of the speed the two meet at - the rush of air of one that
        /// comes the other way (45 km/h traffic met at 130 was lost under the engine).</summary>
        public static float Heeds(Vector3 car, Vector3 player) => Mathf.Max(car.magnitude, 0.6f * (car - player).magnitude);
        /// <summary>The level moves at most this much a second: a voice given to a car already near comes up, it does not start.</summary>
        const float Slew = 0.8f;

        /// <summary>For the checks.</summary>
        public static AudioSource Source(int i, out Rigidbody of) { of = null; if (me == null || i >= Voices) return null; of = me.v[i].of; return me.v[i].src; }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            bool on = PackSounds.Live && !RollAudio.Held;
            if (on && Time.unscaledTime >= nextLook) { nextLook = Time.unscaledTime + 0.2f; Look(); }
            float seat = ChaseCamera.Current == ChaseCamera.View.Cockpit && !OnFoot.ForecourtMode.OnFoot ? 0.55f : 1f, all = AudioPrefs.Effects * (SoundTable.On ? SoundTable.Gain(SoundTable.Src.Others) : seat);
            Vector3 mine = own != null && own.Body != null ? own.Body.linearVelocity : Vector3.zero;
            foreach (var x in v)
            {
                bool wanted = on && x.of != null && x.of.gameObject.activeInHierarchy && Wanted(x.of);
                float to = 0f, speed = 0f;
                if (x.of != null)
                {
                    Vector3 p = x.of.transform.position;
                    speed = x.of.linearVelocity.magnitude;
                    if ((p - x.was).sqrMagnitude > (3f + 90f * dt) * (3f + 90f * dt)) x.of = null;   // put elsewhere by its system: the sound ends where the car was
                    else
                    {
                        x.was = p; x.src.transform.position = p;
                        float d = ear != null ? Vector3.Distance(ear.position, p) : Reach;
                        // the source's own fall-off never ends: brought to nothing at the reach
                        if (wanted && speed > 2f) to = Mathf.Min(1f, Mathf.Pow(10f, (Level(Heeds(x.of.linearVelocity, mine)) - RollAudio.HighIs) * 0.05f)) * Mathf.Clamp01((Reach - d) / 25f) * all;
                        x.src.pitch = (0.72f + 0.45f * Mathf.Clamp01(speed / 45f)) * x.tone;
                    }
                }
                x.gain = Mathf.MoveTowards(x.gain, to, Slew * dt);
                if (x.gain < 0.0005f)
                {
                    if (x.src.volume != 0f) x.src.volume = 0f;
                    if (!wanted) x.of = null;       // free for the next car
                    continue;
                }
                Loudest = Mathf.Max(Loudest, x.gain);
                x.src.volume = x.gain;
                SoundTable.Muffle(x.src, ref x.wall, SoundTable.Src.Others);
            }
        }

        bool Wanted(Rigidbody t) { for (int i = 0; i < Voices; i++) if (best[i] == t) return true; return false; }

        void Look()
        {
            for (int i = 0; i < Voices; i++) { best[i] = null; bestD[i] = Reach * Reach; }
            var cam = Camera.main;
            ear = cam != null ? cam.transform : null;
            if (ear == null) return;
            Vector3 at = ear.position;
            var ts = TrafficSystem.Instance;
            if (ts != null) for (int i = 0; i < ts.Obstacles.Count; i++) if (ts.Obstacles[i] != null) Offer(ts.Obstacles[i], i < ts.ObstacleHalfW.Count && ts.ObstacleHalfW[i] > 1.05f, at);
            var ct = City.CityTraffic.Instance;
            if (ct != null) for (int i = 0; i < ct.RollCount; i++) { var t = ct.RollCar(i, out bool heavy); if (t != null) Offer(t, heavy, at); }
            for (int i = 0; i < Voices; i++)
            {
                if (best[i] == null) continue;
                bool has = false; Voice free = null;
                foreach (var x in v) { if (x.of == best[i]) has = true; else if (x.of == null && x.gain < 0.0005f && free == null) free = x; }
                if (has || free == null) continue;   // (none free: the one it takes over from fades out first)
                free.of = best[i]; free.gain = 0f; Heard++;
                // its own tone: by the car, not by chance, so it is the same car when it comes back
                free.tone = (bestHeavy[i] ? 0.78f : 1f) * (0.92f + 0.16f * ((best[i].GetHashCode() & 0x7fffffff) % 17) / 16f);
                free.src.transform.position = free.was = best[i].transform.position;
            }
        }

        void Offer(Rigidbody t, bool heavy, Vector3 at)
        {
            if (t.linearVelocity.sqrMagnitude < 4f) return;   // a queue at a light does not keep the voices
            float d = (t.position - at).sqrMagnitude;
            // a car that has a voice keeps it against one only a little nearer
            foreach (var x in v) if (x.of == t) { d *= 0.7f; break; }
            for (int i = 0; i < Voices; i++)
            {
                if (d >= bestD[i]) continue;
                for (int k = Voices - 1; k > i; k--) { best[k] = best[k - 1]; bestD[k] = bestD[k - 1]; bestHeavy[k] = bestHeavy[k - 1]; }
                best[i] = t; bestD[i] = d; bestHeavy[i] = heavy;
                return;
            }
        }
    }
}

namespace PSXRacing.City
{
    // (here and not in Scripts/City: a new file there would make the baked city count as out of date)
    public partial class CityTraffic
    {
        /// <summary>(sounds-1224) The cars on the streets now, for their sound.</summary>
        public int RollCount => live.Count;
        public Rigidbody RollCar(int i, out bool heavy) { var c = live[i]; heavy = c.heavy; return c.active && !c.wrecked ? c.rb : null; }
    }
}
