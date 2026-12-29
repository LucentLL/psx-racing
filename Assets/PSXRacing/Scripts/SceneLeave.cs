using System.Diagnostics;
using System.Threading;
using PSXRacing.City;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PSXRacing
{
    /// <summary>
    /// LEAVING CHARLOTTE (2026-12-29). The city's workers cook the colliders of the tiles that are on their way (Physics.BakeMesh). Whoever pressed RESTART or
    /// MAIN MENU while one was at it: the scene load threw away every mesh nobody held any more, and what a worker has in hand is held by nothing but the worker.
    /// The log said "Failed to resolve instance id", and a mesh taken away in the middle of its cooking is torn memory: the game may fall over some seconds
    /// later, anywhere. So nothing goes until the workers' hands are empty: no new work for them from the moment a scene is asked for, what they have is
    /// finished and handed over, then the load begins. Scripts/City itself stays as it is (the baked tiles carry the number of its code).
    /// One place for every SceneManager.LoadScene of the game: the scene manager's own hook. PSX_SCENELEAVE=0: as before.
    /// </summary>
    public static class SceneLeave
    {
        /// <summary>He never waits longer than this for them, s.</summary>
        const float LongestS = 1.5f;
        static readonly bool On = System.Environment.GetEnvironmentVariable("PSX_SCENELEAVE") != "0";
        static bool held, before;

        /// <summary>For the tools: the last wait, the longest, how many there were, and jobs left when the time was up.</summary>
        public static double LastMs { get; private set; }
        public static double WorstMs { get; private set; }
        public static int Waits { get; private set; }
        public static int Left { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook()
        {
            held = false; LastMs = WorstMs = 0; Waits = Left = 0; if (!On) return;
            if (SceneManagerAPI.overrideAPI == null) SceneManagerAPI.overrideAPI = new Api();
            SceneManager.sceneLoaded -= Back; SceneManager.sceneLoaded += Back;
            Application.quitting -= Quit; Application.quitting += Quit;
        }

        sealed class Api : SceneManagerAPI
        {
            protected override AsyncOperation LoadSceneAsyncByNameOrIndex(string sceneName, int sceneBuildIndex, LoadSceneParameters parameters, bool mustCompleteNextFrame)
            {
                if (parameters.loadSceneMode == LoadSceneMode.Single) Settle(string.IsNullOrEmpty(sceneName) ? "scene " + sceneBuildIndex : sceneName);
                var op = base.LoadSceneAsyncByNameOrIndex(sceneName, sceneBuildIndex, parameters, mustCompleteNextFrame);
                if (op == null) Free();   // (no such scene: the city goes on)
                return op;
            }
        }

        static void Quit() { Settle("the game closes"); Free(); }
        static void Back(Scene s, LoadSceneMode m) => Free();
        static void Free() { if (!held) return; held = false; CityWorker.Enabled = before; }

        /// <summary>The workers finish what they have and get nothing new until a scene has come.</summary>
        public static void Settle(string why)
        {
            if (!On || CityWorker.InFlight == 0 && CityWorld.Active == null) return;
            if (!held) { held = true; before = CityWorker.Enabled; CityWorker.Enabled = false; }
            int had = CityWorker.InFlight; if (had == 0) return;
            var clock = Stopwatch.StartNew();
            for (CityWorker.Pump(); CityWorker.InFlight > 0 && clock.Elapsed.TotalSeconds < LongestS; CityWorker.Pump()) Thread.Sleep(1);
            LastMs = clock.Elapsed.TotalMilliseconds; Waits++; if (LastMs > WorstMs) WorstMs = LastMs; int left = CityWorker.InFlight; Left += left;
            string line = $"[SceneLeave] {had} jobs of the city were in hand when {why} was asked for: {LastMs:0} ms until {(left == 0 ? "all were done" : "time was up, " + left + " still in hand")}";
            if (left == 0) UnityEngine.Debug.Log(line); else UnityEngine.Debug.LogWarning(line);
        }
    }
}
