using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// A PLAY TEST WITHOUT THE GRAPHICS CARD (tools\card-lock.ps1, -Card none: -nographics and PSX_NODRAW=1).
    ///
    /// With no device the render pipeline throws on every frame, writes a call stack for it, and in a snow scene it once
    /// took the editor down (STARTSIDE 12-22). So no camera draws: every one that is on is switched off after the last
    /// LateUpdate and back on before the next frame's first script, so the game and the test still find Camera.main and
    /// every camera as the game left it. The cars' reflection probes render on request, camera or not: they stay off.
    ///
    /// Asks nothing of a runner and does nothing in any other run: a device, or no PSX_NODRAW, and it never starts.
    /// </summary>
    [InitializeOnLoad]
    static class HeadlessPlay
    {
        static bool Wanted => SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null &&
                              System.Environment.GetEnvironmentVariable("PSX_NODRAW") == "1";
        static GameObject guard;

        static HeadlessPlay()
        {
            if (Wanted) EditorApplication.playModeStateChanged += s => { if (s == PlayModeStateChange.EnteredPlayMode) Put(); };
        }

        // before the first scene's first frame, where the editor calls it; the state change above where it does not
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Put()
        {
            if (guard != null || !Wanted || !Application.isPlaying) return;
            guard = new GameObject("HeadlessPlay") { hideFlags = HideFlags.DontSave };
            Object.DontDestroyOnLoad(guard);
            guard.AddComponent<CamerasBack>();
            guard.AddComponent<CamerasOff>();
            Debug.Log("[HeadlessPlay] no graphics device: no camera draws in this test");
        }

        internal static readonly List<Camera> Off = new List<Camera>();

        [DefaultExecutionOrder(-32000)]
        class CamerasBack : MonoBehaviour
        {
            void FixedUpdate() => Back();
            void Update() => Back();
            static void Back()
            {
                if (Off.Count == 0) return;
                foreach (var c in Off) if (c != null) c.enabled = true;
                Off.Clear();
            }
        }

        [DefaultExecutionOrder(32000)]
        class CamerasOff : MonoBehaviour
        {
            void LateUpdate()
            {
                foreach (var c in Camera.allCameras) if (c != null) { c.enabled = false; Off.Add(c); }
                foreach (var r in Object.FindObjectsByType<CarReflections>()) if (r != null) r.enabled = false;
            }
        }
    }
}
