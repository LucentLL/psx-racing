using System.Collections.Generic;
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
    /// With the cook made slow (150 ms a mesh, editor) 11 of 16 leaves said "Failed to resolve instance id", and the 16th fell over inside the cook
    /// (Mesh::GetTriangles under Physics.BakeMesh). So nothing goes until the workers' hands are empty: no new work for them from the moment a scene is asked
    /// for, what they have is finished and handed over, then the load begins. After a tenth of a second it begins anyway: the loose meshes are held here instead.
    /// Scripts/City itself stays as it is (the baked tiles carry the number of its code).
    /// One place for every SceneManager.LoadScene of the game: the scene manager's own hook. PSX_SCENELEAVE=0: as before.
    /// </summary>
    public static class SceneLeave
    {
        /// <summary>He never waits longer than this for them, s (when the game closes: <see cref="QuitS"/>, nothing holds a mesh then).</summary>
        public static float LongestS = 0.1f;
        const float QuitS = 3f;
        static readonly bool On = System.Environment.GetEnvironmentVariable("PSX_SCENELEAVE") != "0";
        static bool held, before, told;
        /// <summary>Time was up: every mesh that nothing in the scene shows or collides with, among them the ones being cooked. A worker's tile destroys its own when it comes back.</summary>
        static Mesh[] kept; static float keptAt;

        /// <summary>For the tools: the last wait, the longest, how many there were, and jobs left when the time was up.</summary>
        public static double LastMs { get; private set; }
        public static double WorstMs { get; private set; }
        public static int Waits { get; private set; }
        public static int Left { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook()
        {
            held = told = false; kept = null; LastMs = WorstMs = 0; Waits = Left = 0; if (!On) return;
            if (SceneManagerAPI.overrideAPI == null) SceneManagerAPI.overrideAPI = new Api();
            SceneManager.sceneUnloaded -= Gone; SceneManager.sceneUnloaded += Gone;   // (the old city is gone: the next one stands up with its workers)
            SceneManager.sceneLoaded -= Back; SceneManager.sceneLoaded += Back;
            Application.quitting -= Quit; Application.quitting += Quit;
        }

        sealed class Api : SceneManagerAPI
        {
            protected override AsyncOperation LoadSceneAsyncByNameOrIndex(string sceneName, int sceneBuildIndex, LoadSceneParameters parameters, bool mustCompleteNextFrame)
            {
                if (parameters.loadSceneMode == LoadSceneMode.Single)
                {
                    string what = string.IsNullOrEmpty(sceneName) ? "scene " + sceneBuildIndex : sceneName; var clock = Stopwatch.StartNew();
                    Settle(what);
                    // (once a start, in every scene: whether the scene manager asks here at all can only be seen in the finished game)
                    if (!told) { told = true; UnityEngine.Debug.Log($"[SceneLeave] the hook is in place: {what} asked for, {clock.Elapsed.TotalMilliseconds:0.0} ms until its load begins"); }
                }
                var op = base.LoadSceneAsyncByNameOrIndex(sceneName, sceneBuildIndex, parameters, mustCompleteNextFrame);
                if (op == null) Free();   // (no such scene: the city goes on)
                return op;
            }
        }

        static void Quit() { Settle("the game closes", QuitS); Free(); }
        static void Gone(Scene s) => Free();
        static void Back(Scene s, LoadSceneMode m) => Free();
        static void Free() { if (!held) return; held = false; CityWorker.Enabled = before; }

        /// <summary>The workers finish what they have and get nothing new until the city is gone.</summary>
        public static void Settle(string why, float longest = 0f)
        {
            if (!On) return;
            if (longest <= 0f) longest = LongestS;
            int had = CityWorker.InFlight; if (had == 0) kept = null;
            // (behind the loading screen the city that asked is gone already: only what its workers still had)
            if (!held && CityWorld.Active != null) { held = true; before = CityWorker.Enabled; CityWorker.Enabled = false; }
            if (had == 0) return;
            var clock = Stopwatch.StartNew();
            for (CityWorker.Pump(); CityWorker.InFlight > 0 && clock.Elapsed.TotalSeconds < longest; CityWorker.Pump()) Thread.Sleep(1);
            LastMs = clock.Elapsed.TotalMilliseconds; Waits++; if (LastMs > WorstMs) WorstMs = LastMs; int left = CityWorker.InFlight; Left += left; kept = left > 0 ? Loose() : null;
            string line = $"[SceneLeave] {had} jobs of the city were in hand when {why} was asked for: {LastMs:0} ms until {(left == 0 ? "all were done" : $"time was up, {left} still in hand, {kept.Length} loose meshes held")}";
            if (left == 0) UnityEngine.Debug.Log(line); else UnityEngine.Debug.LogWarning(line);
        }

        static Mesh[] Loose()
        {
            // (what was held a minute ago and longer has been cooked since: it may go with this load)
            float now = Time.realtimeSinceStartup; var used = kept != null && now - keptAt > 60f ? new HashSet<Mesh>(kept) : new HashSet<Mesh>(); keptAt = now;
            foreach (var f in Resources.FindObjectsOfTypeAll<MeshFilter>()) if (f.sharedMesh != null) used.Add(f.sharedMesh);
            foreach (var c in Resources.FindObjectsOfTypeAll<MeshCollider>()) if (c.sharedMesh != null) used.Add(c.sharedMesh);
            var loose = new List<Mesh>(); foreach (var m in Resources.FindObjectsOfTypeAll<Mesh>()) if (!used.Contains(m)) loose.Add(m);
            return loose.ToArray();
        }
    }
}
