Shader "PSXRacing/Props/Indicator"
{
    Properties {
        [MainTexture] _BaseMap("Lens colour",2D)="white"{}
        [HDR] _EmissionColor("Lamp",Color)=(0,0,0,0)
    }
    SubShader {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _EmissionColor;
            CBUFFER_END
            struct Varyings { float4 position:SV_POSITION; float2 uv:TEXCOORD0; };
            Varyings vert(float3 position:POSITION, float2 uv:TEXCOORD0) {
                Varyings o; o.position=TransformObjectToHClip(position); o.uv=uv; return o;
            }
            half4 frag(Varyings i):SV_Target {
                half3 lens=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).rgb;
                return half4(lens*.62h+_EmissionColor.rgb,1);
            }
            ENDHLSL
        }
    }
}
