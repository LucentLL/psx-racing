// A ROOM'S WINDOW PANE (envpacks-1224): nearly clear, a little green, and it mirrors the room by Fresnel, which is what a shop window is
// after dark. The room's panorama and box as PSX/Room reads them. The picture's alpha (the RawImage it lands in) is left alone.
Shader "PSX/RoomGlass"
{
    Properties
    {
        _Color ("Tint (a = how much it holds back)", Color) = (0.80,0.86,0.84,0.10)
        _Mirror ("Mirror", Range(0,1)) = 0.9
    }
    CGINCLUDE
    CBUFFER_START(UnityPerMaterial)
        float4 _Color;
        float _Mirror;
    CBUFFER_END
    ENDCG
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" }
        Pass
        {
            Blend One OneMinusSrcAlpha, Zero One
            ZWrite Off Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            sampler2D _PSXEnvPano;
            float _PSXEnvOn, _PSXEnvLodBias;
            float4 _RoomBoxMin, _RoomBoxMax, _RoomEye;
            struct v2f { float4 pos : SV_POSITION; float3 w : TEXCOORD0; float3 n : TEXCOORD1; };
            v2f vert (appdata_base v)
            {
                v2f o;
                o.w = mul(unity_ObjectToWorld, float4(v.vertex.xyz, 1)).xyz;
                o.pos = mul(UNITY_MATRIX_VP, float4(o.w, 1));
                o.n = UnityObjectToWorldNormal(v.normal);
                return o;
            }
            float4 frag (v2f i) : SV_Target
            {
                float3 V = normalize(_WorldSpaceCameraPos - i.w), N = normalize(i.n);
                if (dot(N, V) < 0) N = -N;
                float3 R = reflect(-V, N);
                float3 inv = 1.0 / (abs(R) > 1e-4 ? R : 1e-4);
                float3 q = max((_RoomBoxMax.xyz - i.w) * inv, (_RoomBoxMin.xyz - i.w) * inv);
                float t = max(min(q.x, min(q.y, q.z)), 0.0);
                float3 D = lerp(R, normalize(i.w + R * t - _RoomEye.xyz), _RoomBoxMin.w);
                float u = atan2(D.z, D.x) * (0.5 / UNITY_PI) + 0.5, v = 0.5 + asin(clamp(D.y, -1, 1)) / UNITY_PI;
                float3 m = _PSXEnvOn > 0.5 ? tex2Dlod(_PSXEnvPano, float4(u, v, 0, max(_PSXEnvLodBias, 0))).rgb : 0;
                float f = (0.08 + 0.92 * pow(1 - saturate(dot(N, V)), 5)) * _Mirror;   // two faces of the pane
                float a = saturate(_Color.a + f);
                return float4(m * f + _Color.rgb * _Color.a * 0.04, a);
            }
            ENDCG
        }
    }
    Fallback Off
}
