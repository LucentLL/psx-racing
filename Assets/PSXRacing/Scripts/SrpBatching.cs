using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing
{
    /// <summary>
    /// UNITY'S SRP BATCHER, ON OR OFF (srpbatch-1221, 2026-12-21; the LAB row "srpbatch"). The batcher keeps every
    /// material's numbers in a buffer of its own on the GPU, so a draw with another material of the same shader costs the
    /// CPU next to nothing. It was on in the pipeline asset all along and never batched one draw: no shader of the game
    /// kept its material's numbers in one block (tools/srpbatch.py checks that now), and every city renderer carried a
    /// property block (RendererBits). The picture is the same either way; only the time is not.
    /// DEFAULT OFF until it has been seen running (12-21: typechecked and compiled, no engine run yet): every draw then takes
    /// Unity's plain path, as in PC136. PSX_SRPBATCH=1 in the environment, or a perf tour's ab=SrpBatching.On:1: on.
    /// </summary>
    public static class SrpBatching
    {
        static bool on = System.Environment.GetEnvironmentVariable("PSX_SRPBATCH") == "1";

        public static bool On
        {
            get => on;
            set { on = value; Apply(); }
        }

        /// <summary>The pipeline sets the switch from its asset whenever one is made (a quality level, a new asset): ours
        /// goes on top of it.</summary>
        static void Apply()
        {
            if (GraphicsSettings.useScriptableRenderPipelineBatching != on) GraphicsSettings.useScriptableRenderPipelineBatching = on;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            RenderPipelineManager.activeRenderPipelineCreated -= Apply;
            RenderPipelineManager.activeRenderPipelineCreated += Apply;
            Apply();
        }
    }
}
