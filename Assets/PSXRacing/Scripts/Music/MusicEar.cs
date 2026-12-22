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
        /// <summary>For the check: what it is like without.</summary>
        public static bool Off;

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
        static void Loaded(Scene s, LoadSceneMode m) { Look(); }

        /// <summary>Every frame: is the scene's listener still there and on? Cheap while it is.</summary>
        public static void Watch()
        {
            if (scenes == null || !scenes.isActiveAndEnabled) Look();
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
            Spare(scenes == null);
        }

        static void Spare(bool on)
        {
            if (spare != null && !Off && spare.activeSelf != on) spare.SetActive(on);
            else if (spare != null && Off && spare.activeSelf) spare.SetActive(false);
        }

        // on the scene's own listener: it goes with its scene, in the middle of a load, where no Update comes by
        void OnEnable() { Spare(false); }
        void OnDisable() { if (!quitting) Spare(true); }
    }
}
