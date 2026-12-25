using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// WHAT A ROOM SOUNDS LIKE WITH NOBODY TALKING (envpacks-1224): the air handler and the ballasts of the tubes, very low, under the menu.
    /// Made here, no file: eight seconds of soft noise that close on themselves, and mains hum. It goes the way of every menu sound
    /// (SoundMix: AIR), so MASTER and the fades hold it.
    /// </summary>
    public class RoomTone : MonoBehaviour
    {
        const int Rate = 22050, Seconds = 8;
        AudioSource src;
        float full, want;
        public string room;

        /// <summary>The room's tone, faded in; it hangs on the screen, not on the room, so a page built again does not cut it.</summary>
        public static RoomTone On(Transform screen, string name)
        {
            if (!Application.isPlaying) return null;
            var room = new GameObject("RoomTone " + name);
            room.transform.SetParent(screen, false);
            var t = room.AddComponent<RoomTone>();
            t.room = name;
            bool shop = name == "Service", under = name == "Garage", home = name == "Home";   // (at home no fan runs: the shop lights and the yard)
            t.src = room.AddComponent<AudioSource>();
            t.src.clip = Make(name, under ? 0.012f : home ? 0.020f : shop ? 0.030f : 0.045f, under ? 1f : home ? 0.40f : shop ? 0.55f : 0.16f);
            t.src.loop = true; t.src.playOnAwake = false; t.src.spatialBlend = 0f; t.src.priority = 200;
            t.src.bypassListenerEffects = true; t.src.bypassReverbZones = true;
            t.full = under ? 0.10f : home ? 0.045f : shop ? 0.085f : 0.06f;
            t.src.volume = 0f;
            SoundMix.Route(t.src);
            t.want = t.full;
            t.src.Play();
            return t;
        }

        public void Stay() { want = full; }
        /// <summary>Fades out and is gone.</summary>
        public void Leave() { want = 0f; }

        void Update()
        {
            if (src == null) return;
            if (src.volume != want) src.volume = Mathf.MoveTowards(src.volume, want, full * Time.unscaledDeltaTime * (want > 0f ? 0.8f : 2.5f));
            else if (want == 0f) Destroy(gameObject);
        }

        static AudioClip Make(string name, float cut, float hum)
        {
            int n = Rate * Seconds, over = Rate;
            var raw = new float[n + over];
            var rng = new System.Random(name.GetHashCode() & 0xffff);
            float a = 0f, b = 0f, dc = 0f;
            for (int i = -Rate; i < raw.Length; i++)
            {
                float w = (float)rng.NextDouble() * 2f - 1f;
                a += (w - a) * cut; b += (a - b) * cut * 2f; dc += (b - dc) * 0.0008f;
                if (i >= 0) raw[i] = b - dc;
            }
            var d = new float[n];
            float peak = 1e-6f;
            for (int i = 0; i < n; i++)
            {
                // the first second is the one after the last, faded in by equal power: no seam
                float v = raw[i];
                if (i < over) { float k = i / (float)over * Mathf.PI * 0.5f; v = raw[i] * Mathf.Sin(k) + raw[n + i] * Mathf.Cos(k); }
                d[i] = v;
                peak = Mathf.Max(peak, Mathf.Abs(v));
            }
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                // 120 Hz and its fellows: whole cycles in eight seconds
                float h = Mathf.Sin(2f * Mathf.PI * 120f * t) + 0.45f * Mathf.Sin(2f * Mathf.PI * 240f * t + 0.6f) + 0.16f * Mathf.Sin(2f * Mathf.PI * 600f * t + 1.9f);
                d[i] = d[i] / peak * 0.75f + h * 0.11f * hum;
            }
            var c = AudioClip.Create("RoomTone " + name, n, 1, Rate, false);
            c.SetData(d, 0);
            return c;
        }

        void OnDestroy() { if (src != null && src.clip != null) Destroy(src.clip); }
    }
}
