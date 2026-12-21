using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// WHAT ONE RENDERER SAYS ABOUT ITSELF (srpbatch-1221; the shader side is Shaders/PSXRendererBits.cginc). A
    /// MaterialPropertyBlock takes its renderer off Unity's SRP batcher, and every renderer of every city tile carried
    /// one for one small number. Unity 6 gives each mesh renderer a whole number of its own that travels with the
    /// object's matrix (SetShaderUserValue): no block, no extra material, the draw stays batched. Not saved with a scene.
    /// Direct3D only: the phone's programs have no constant buffers, nothing batches there, and its renderers keep their
    /// property blocks exactly as before (<see cref="Set"/> answers false: the caller takes the block).
    /// </summary>
    public static class RendererBits
    {
        /// <summary>Bits 0..2: the tile fade's mode (City.CityTileFade.Mode*).</summary>
        public const uint FadeMask = 7u;
        /// <summary>Bit 3: the structure atlas's gutter pans hold running water (Rain2.TagRenderer).</summary>
        public const uint Pan = 8u;

        /// <summary>Does this graphics device read the number (PSXRendererBits.cginc)?</summary>
        public static readonly bool Native = SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Direct3D11
                                          || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Direct3D12;

        public static uint Get(Renderer r) =>
            r is MeshRenderer m ? m.GetShaderUserValue() : r is SkinnedMeshRenderer s ? s.GetShaderUserValue() : 0u;

        /// <summary>Set the bits of <paramref name="mask"/> to <paramref name="value"/>, the others kept. False: this kind
        /// of renderer has no number of its own (particles, lines), or this device does not read it.</summary>
        public static bool Set(Renderer r, uint mask, uint value)
        {
            if (!Native) return false;
            if (r is MeshRenderer m)
            {
                uint was = m.GetShaderUserValue(), now = (was & ~mask) | (value & mask);
                if (now != was) m.SetShaderUserValue(now);
                return true;
            }
            if (r is SkinnedMeshRenderer s)
            {
                uint was = s.GetShaderUserValue(), now = (was & ~mask) | (value & mask);
                if (now != was) s.SetShaderUserValue(now);
                return true;
            }
            return false;
        }

        /// <summary>A stand-in renderer says what its original says (a property block is copied beside this).</summary>
        public static void Copy(Renderer from, Renderer to) => Set(to, uint.MaxValue, Get(from));
    }
}
