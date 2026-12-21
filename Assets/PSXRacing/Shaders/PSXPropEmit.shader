// props-1217: a street prop's lit part (the material slots named EMIT_*: the lamp globes, a canopy's soffit
// lights). By day the frosted glass is its own colour under the sky's ambient; after dark CityPropKit's drawer
// sets _EmissionColor (warm, by the sun's light gone) and the glass glows. Opaque, instanced as the kit draws it.
Shader "PSX/PropEmit"
{
    Properties
    {
        _MainTex ("Colour", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _EmissionColor ("Emission (set at night by CityPropKit)", Color) = (0,0,0,0)
    }
    // ==== THE MATERIAL'S OWN BUFFER (SRP batcher; tools/srpbatch.py checks and writes it) ====
    // Every number of the Properties list the code reads, here and nowhere else, one block for every pass: then
    // Unity keeps it on the GPU and a draw with another material costs next to nothing. A new property goes HERE,
    // never beside the code that reads it (py tools/srpbatch.py finds a stray one; --fix moves it). No #if round it.
    CGINCLUDE
    CBUFFER_START(UnityPerMaterial)
        float4 _MainTex_ST;
        fixed4 _Color;
        float4 _EmissionColor;
    CBUFFER_END
    ENDCG
    // ==== END OF THE MATERIAL'S OWN BUFFER ====
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _PSXAmbient, _PSXSkyAmbient;
            fixed4 _PSXFogColor;
            float _PSXFogNear, _PSXFogFar;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; float3 normal : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 n : TEXCOORD1; float dist : TEXCOORD2; };

            v2f vert(appdata v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.n = UnityObjectToWorldNormal(v.normal);
                o.dist = length(_WorldSpaceCameraPos - mul(unity_ObjectToWorld, v.vertex).xyz);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 tex = tex2D(_MainTex, i.uv) * _Color;
                float up = saturate(i.n.y * 0.5 + 0.5);
                float3 amb = lerp(_PSXAmbient.rgb, _PSXSkyAmbient.rgb, up);
                if (dot(amb, amb) < 1e-6) amb = float3(0.75, 0.75, 0.75);   // no PSX globals (an editor preview)
                // (coordinator, 12-17) a lit globe keeps its lamp's warm colour: over 1 every channel clipped and it read pure
                // white. The brightness is capped on the brightest channel, the hue kept and leaned to a 1999 street lamp's.
                float eTop = max(_EmissionColor.r, max(_EmissionColor.g, _EmissionColor.b));
                float3 eCol = eTop > 1e-4 ? (_EmissionColor.rgb / eTop) * float3(1.0, 0.90, 0.70) * min(eTop, 0.98) : 0.0;
                float3 col = tex.rgb * amb * (1.0 - 0.8 * saturate(eTop)) + eCol * (0.35 + 0.65 * dot(tex.rgb, float3(0.3, 0.59, 0.11)));
                float f = _PSXFogFar > _PSXFogNear ? saturate((i.dist - _PSXFogNear) / (_PSXFogFar - _PSXFogNear)) : 0.0;
                col = lerp(col, _PSXFogColor.rgb, f * (1.0 - saturate(dot(_EmissionColor.rgb, float3(1, 1, 1)))));
                return fixed4(col, 1);
            }
            ENDCG
        }
    }
}
