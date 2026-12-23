using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// WHAT ONE RENDERER SAYS ABOUT ITSELF (srpbatch-1221; the shader side is Shaders/PSXRendererBits.cginc). A
    /// MaterialPropertyBlock takes its renderer off Unity's SRP batcher, and every renderer of every city tile carried
    /// one for one small number. Unity 6 gives each mesh renderer a whole number of its own that travels with the
    /// object's matrix (SetShaderUserValue): no block, no extra material, the draw stays batched. Not saved with a scene.
    /// Only while the batcher is ON (<see cref="Live"/>). OFF is the shipped game: <see cref="Set"/> answers false, the
    /// caller writes the property block it always wrote, and the shader does not look at the number. The number is stored
    /// all the same, so <see cref="Turn"/> can change every standing renderer over when the LAB row is flipped.
    /// Direct3D only: the phone's programs have no constant buffers, nothing batches there, it keeps its blocks for good.
    /// </summary>
    public static class RendererBits
    {
        /// <summary>Bits 0..2: the tile fade's mode (City.CityTileFade.Mode*).</summary>
        public const uint FadeMask = 7u;
        /// <summary>Bit 3: the structure atlas's gutter pans hold running water (Rain2.TagRenderer).</summary>
        public const uint Pan = 8u;
        /// <summary>Bit 8, read by no shader: the property block on this renderer holds these marks and nothing else, so it
        /// may come off whole (a block cannot lose one value).</summary>
        const uint OwnBlock = 0x100u;

        /// <summary>Can this graphics device read the number (PSXRendererBits.cginc)?</summary>
        public static readonly bool Native = SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Direct3D11
                                          || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Direct3D12;

        /// <summary>The shaders read the number now, and no block is written.</summary>
        public static bool Live => Native && SrpBatching.On;

        static readonly int LiveId = Shader.PropertyToID("_PSXRendererBitsOn");
        static int told = -1;
        /// <summary>The shaders' side of <see cref="Live"/> (never set: 0, the blocks).</summary>
        static void Tell()
        {
            int now = Live ? 1 : 0;
            if (told == now) return;
            told = now;
            Shader.SetGlobalFloat(LiveId, now);
        }

        public static uint Get(Renderer r) =>
            r is MeshRenderer m ? m.GetShaderUserValue() : r is SkinnedMeshRenderer s ? s.GetShaderUserValue() : 0u;

        static bool Store(Renderer r, uint mask, uint value)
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

        /// <summary>Set the bits of <paramref name="mask"/> to <paramref name="value"/>, the others kept. False: say it with
        /// a property block too (<see cref="SetBlock"/>): the batcher is off, this kind of renderer has no number of its own
        /// (particles, lines), or this device does not read it.</summary>
        public static bool Set(Renderer r, uint mask, uint value)
        {
            if (!Store(r, mask, value) || !Live) return false;
            Tell();
            return true;
        }

        /// <summary>The block that says what the bits say. Remembers whether it is the renderer's only one.</summary>
        public static void SetBlock(Renderer r, MaterialPropertyBlock b)
        {
            if (!r.HasPropertyBlock()) Store(r, OwnBlock, OwnBlock);
            r.SetPropertyBlock(b);
        }

        /// <summary>A stand-in renderer says what its original says (a property block is copied beside this).</summary>
        public static void Copy(Renderer from, Renderer to) => Copy(Get(from), to);
        /// <summary>The same when the original is gone by then: <paramref name="all"/> is its <see cref="Get"/>.</summary>
        public static void Copy(uint all, Renderer to) => Store(to, uint.MaxValue, all);

        /// <summary>The batcher was switched on or off: every standing renderer that says something changes over, blocks off
        /// or blocks back on. All of them, hidden and unsaved ones too (FindObjectsByType leaves those out).</summary>
        public static void Turn()
        {
            Tell();
            if (!Native) return;
            var b = new MaterialPropertyBlock();
            foreach (var r in Resources.FindObjectsOfTypeAll<MeshRenderer>()) Turn(r, b);
            foreach (var r in Resources.FindObjectsOfTypeAll<SkinnedMeshRenderer>()) Turn(r, b);
        }

        static void Turn(Renderer r, MaterialPropertyBlock b)
        {
            uint bits = Get(r);
            if ((bits & (FadeMask | Pan)) == 0u) return;
            if (Live)
            {
                if ((bits & OwnBlock) == 0u) return;   // (somebody else's values are in it: it stays, and says the same)
                r.SetPropertyBlock(null);
                Store(r, OwnBlock, 0u);
                return;
            }
            r.GetPropertyBlock(b);
            if ((bits & FadeMask) != 0u) b.SetFloat(City.CityTileFade.ModeId, bits & FadeMask);
            if ((bits & Pan) != 0u) b.SetVector(Rain2.PoolBandId, Rain2.PanBand);
            SetBlock(r, b);
        }
    }
}
