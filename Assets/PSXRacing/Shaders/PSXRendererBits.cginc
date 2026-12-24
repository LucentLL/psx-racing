// WHAT ONE RENDERER SAYS ABOUT ITSELF, WITHOUT A PROPERTY BLOCK (srpbatch-1221, 2026-12-21; Scripts/RendererBits.cs).
//
// A MaterialPropertyBlock takes its renderer off Unity's SRP batcher, and every renderer of every city tile carried
// one for a single small number (the tile fade's mode). MeshRenderer.SetShaderUserValue puts a whole number in the
// per-draw data instead (unity_RenderingLayer.y, beside the object's matrix): free, and the batcher keeps the draw.
//   bits 0..2   the tile fade's mode, CityTileFade.Mode* (0 none)
//   bit  3      the structure atlas's gutter pans hold running water (RAIN 2; Rain2.TagRenderer)
// The instanced variants (the forest, the props) have no value of their own: 0.
// ONLY WHILE THE BATCHER IS ON (_PSXRendererBitsOn, RendererBits.Live). Off, or never set, these bits are 0 and every
// renderer carries the shipped property block.
// THE PHONE (GLES3, Vulkan) IS AS IT WAS: its programs have no constant buffers (HLSLSupport.cginc), so nothing batches
// there and nothing is won; its renderers keep their property blocks (_TileFade, _PoolBand) and these bits are 0.
#ifndef PSX_RENDERER_BITS_INCLUDED
#define PSX_RENDERER_BITS_INCLUDED

#define PSX_BITS_FADE 7u
#define PSX_BITS_PAN  8u

float _PSXRendererBitsOn;

uint PSXRendererBits()
{
#if !defined(SHADER_API_D3D11) || defined(UNITY_INSTANCING_ENABLED) || defined(UNITY_PROCEDURAL_INSTANCING_ENABLED)
    return 0u;   // (Direct3D 12 compiles as D3D11)
#else
    return _PSXRendererBitsOn > 0.5 ? asuint(unity_RenderingLayer.y) : 0u;
#endif
}

#endif
