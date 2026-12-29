// THE CITY'S WALLS, DEPTH FIRST (uptown4 12-29, Scripts/WallDepth.cs): a live tile's walls written into the depth buffer before anything
// of the city is shaded, so that a wall behind another wall is thrown away by the card before PSX/Lit's long pixel program runs on it.
// No colour is written, and the depth lies a hair BEHIND the wall (Offset): the wall's own draw always passes, so the picture is the one
// without this draw. The forest does the same (MeshForest.DepthPre).
Shader "Hidden/PSX/WallDepth"
{
    Properties { _Fold ("1: this submesh draws nothing", Float) = 0 }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry-1" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Back
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Offset 1, 256
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_PSXTileFadeTex); SAMPLER(sampler_PSXTileFadeTex);
            float _PSXFogNear, _PSXSnap;
            CBUFFER_START(UnityPerMaterial)
                float _Fold;
            CBUFFER_END

            float4 vert(float3 position : POSITION, float4 fac : TEXCOORD1) : SV_POSITION
            {
                // THE WHOLE TILE OR NOTHING, the same for every vertex: not while it fades in (PSX/Lit dithers it, _PSXTileFadeTex.g), and not
                // when any of it stands past the distance where its walls give way to the far copies (PSX/Lit's tA)
                float2 org = float2(unity_ObjectToWorld._m03, unity_ObjectToWorld._m23);
                float inF = SAMPLE_TEXTURE2D_LOD(_PSXTileFadeTex, sampler_PSXTileFadeTex, (floor(org / 256.0 + 1e-5) + 0.5) / 32.0, 0).g;
                float2 toFar = max(abs(_WorldSpaceCameraPos.xz - org), abs(_WorldSpaceCameraPos.xz - org - 256.0));
                float past = min(_PSXFogNear, _ProjectionParams.z * 0.997 - 30.0) - length(float3(toFar, 400.0));
                bool fold = _Fold > 0.5 || _PSXSnap > 0.5 || inF < 0.999 || past < 1.0;
                // (the ribs and slab edges of the look are drawn thinner with distance: left out, they are shaded as before)
                fold = fold || fac.z < -8000.0;
                return fold ? float4(2.0, 2.0, 2.0, 1.0) : TransformObjectToHClip(position);
            }
            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
