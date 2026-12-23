using UnityEngine;
using UnityEngine.SceneManagement;

namespace PSXRacing
{
    /// <summary>
    /// SOMEBODY ALWAYS LISTENS. The game's AudioListener sits on the scene's camera and goes with the scene; until
    /// the next scene's camera is there nobody listens, and what nobody listens to is not sure to be played. So a
    /// spare listener of the music's own stands in from the moment the scene's one goes until the next one comes
    /// (the same frame for the game, seconds for the player). It is switched off, object and all, as long as the
    /// scene has its own: nothing that looks for the listener finds this one then.
    /// </summary>
    public sealed class MusicEar : MonoBehaviour
    {
        static GameObject spare;
        static AudioListener scenes;
        static bool quitting;

        /// <summary>The player makes the spare one, once.</summary>
        public static void Make(Transform parent)
        {
            quitting = false;
            if (spare != null) return;
            spare = new GameObject("Spare listener");
            spare.SetActive(false);
            spare.transform.SetParent(parent, false);
            spare.AddComponent<AudioListener>();
            SceneManager.sceneLoaded -= Loaded;
            SceneManager.sceneLoaded += Loaded;
            Application.quitting -= Quit;
            Application.quitting += Quit;
        }

        static void Quit() { quitting = true; }
        static void Loaded(Scene s, LoadSceneMode m)
        {
            Look();
            loadedAt = Time.realtimeSinceStartupAsDouble;
            Tone(false);        // the clean-up after a scene comes right behind this
        }

        /// <summary>Every frame: is the scene's listener still there and on? Cheap while it is.</summary>
        public static void Watch()
        {
            if (scenes == null || !scenes.isActiveAndEnabled) Look();
        }

        // ---- the filter on the listener ----
        // A clean-up of the game's memory stops every C# thread, and with it the sound card's mixer when a filter
        // written in C# stands in its path: AudioToneChain does, on the scene's listener. After a city load that is
        // a second of nothing, music and all (seen in PC137's recording: 1025 ms in the Uptown load, 624 ms on the
        // way back to the menu; and measured apart: with such a filter the mixer stands still for as long as the
        // clean-up takes, without one it goes on). Behind a loading screen the game itself makes no sound that
        // needs the filter, so it is out of the path there and for a moment after every scene load.
        static AudioToneChain tone;
        static double loadedAt = -10.0;

        /// <summary>PSX_MUSIC_TONEHOLD=0: the filter stays in the path, as in PC137 (for the comparison).</summary>
        static readonly bool HoldOn = System.Environment.GetEnvironmentVariable("PSX_MUSIC_TONEHOLD") != "0";

        /// <summary>Every frame: is the loading screen up?</summary>
        public static void Covered(bool loading) => Tone(!loading && Time.realtimeSinceStartupAsDouble - loadedAt > 0.3);

        static void Tone(bool on)
        {
#if !UNITY_WEBGL || UNITY_EDITOR
            if (!HoldOn || tone == null || tone.enabled == on) return;
            tone.enabled = on;
#endif
        }

        static void Look()
        {
            if (spare == null) return;
            if (scenes == null || !scenes.isActiveAndEnabled)
            {
                scenes = null;
                foreach (var l in FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude))
                    if (l != null && l.isActiveAndEnabled && l.gameObject != spare) { scenes = l; break; }
                if (scenes != null && scenes.GetComponent<MusicEar>() == null) scenes.gameObject.AddComponent<MusicEar>();
            }
            tone = scenes != null ? scenes.GetComponent<AudioToneChain>() : null;
            Spare(scenes == null);
        }

        static void Spare(bool on)
        {
            if (spare != null && spare.activeSelf != on) spare.SetActive(on);
        }

        // on the scene's own listener: it goes with its scene, in the middle of a load, where no Update comes by
        void OnEnable() { Spare(false); }
        void OnDisable() { if (!quitting) Spare(true); }
    }
}
