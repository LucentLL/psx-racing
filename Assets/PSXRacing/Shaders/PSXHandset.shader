// THE PHONE IN THE HAND (phone144-1225): plastic, rubber keys and a small screen, always in the same studio light, so the handset
// looks the same over the computer at night, in the garage and beside the monitor. It reads nothing of the scene it is in: no sun,
// no lamps, no fog. Key light from the upper left in front, a cooler fill from the right, and a soft box overhead in the gloss.
Shader "PSX/Handset"
{
    Properties
    {
        _MainTex ("Colour", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        [Normal] _BumpMap ("Normal", 2D) = "bump" {}
        _MetalSmooth ("Metal (R), smoothness (A)", 2D) = "white" {}
        _Metal ("Metal x", Range(0,1)) = 0
        _Smooth ("Smoothness x", Range(0,1)) = 0.5
        _AoMap ("Occlusion", 2D) = "white" {}
        _GlowMap ("Glow", 2D) = "black" {}
        _Glow ("Glow colour", Color) = (0,0,0,0)
    }
    // ==== THE MATERIAL'S OWN BUFFER (SRP batcher; tools/srpbatch.py checks and writes it) ====
    CGINCLUDE
    CBUFFER_START(UnityPerMaterial)
        float4 _MainTex_ST;
        fixed4 _Color;
        float _Metal;
        float _Smooth;
        fixed4 _Glow;
    CBUFFER_END
    ENDCG
    // ==== END OF THE MATERIAL'S OWN BUFFER ====
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Cull Back
            ZWrite On
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            sampler2D _MainTex, _BumpMap, _MetalSmooth, _AoMap, _GlowMap;

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float4 tangent : TANGENT; float2 uv : TEXCOORD0; };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 wpos : TEXCOORD1;
                float3 n : TEXCOORD2;
                float4 t : TEXCOORD3;
            };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.n = UnityObjectToWorldNormal(v.normal);
                o.t = float4(UnityObjectToWorldDir(v.tangent.xyz), v.tangent.w * unity_WorldTransformParams.w);
                return o;
            }

            float ggx (float3 n, float3 v, float3 l, float a, float3 f0, out float3 f)
            {
                float3 h = normalize(v + l);
                float nh = saturate(dot(n, h)), nl = saturate(dot(n, l)), nv = saturate(dot(n, v)) + 1e-3, vh = saturate(dot(v, h));
                float a2 = a * a, d = nh * nh * (a2 - 1) + 1, k = a * 0.5;
                f = f0 + (1 - f0) * pow(1 - vh, 5);
                return a2 / (3.14159 * d * d) / (4 * (nl * (1 - k) + k) * (nv * (1 - k) + k)) * nl;
            }

            // what stands round it: a dim room, a wide soft box overhead, a window's strip at the left
            float3 studio (float3 r, float a)
            {
                float soft = 0.06 + a * 0.75;
                float box = smoothstep(0.80 - soft, 0.80 + soft, r.y - 0.35 * abs(r.x));
                float strip = smoothstep(0.86 - soft, 0.86 + soft, dot(r, normalize(float3(-0.80, 0.18, -0.55))));
                float room = lerp(0.05, 0.13, saturate(r.y * 0.5 + 0.5));
                return room * float3(0.98, 1, 1.05) + box * 0.85 * float3(1, 0.98, 0.94) + strip * 0.42 * float3(0.94, 0.98, 1.06);
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float3 n = normalize(i.n);
                float3 t = i.t.xyz - n * dot(n, i.t.xyz);
                float3 nt = UnpackNormal(tex2D(_BumpMap, i.uv));
                if (dot(t, t) > 1e-6)
                {
                    t = normalize(t);
                    n = normalize(t * nt.x + cross(n, t) * i.t.w * nt.y + n * nt.z);
                }
                float3 v = normalize(_WorldSpaceCameraPos - i.wpos);
                float3 c = tex2D(_MainTex, i.uv).rgb * _Color.rgb;
                float4 ms = tex2D(_MetalSmooth, i.uv);
                float metal = ms.r * _Metal, a = 1 - saturate(ms.a * _Smooth);
                a = max(a * a, 0.02);
                float ao = tex2D(_AoMap, i.uv).r;
                float3 f0 = lerp(0.04, c, metal), dif = c * (1 - metal), f;

                float3 key = normalize(float3(-0.42, 0.79, -0.46)), fill = normalize(float3(0.80, 0.31, -0.50));
                float3 col = dif * (saturate(dot(n, key)) * float3(1.02, 0.975, 0.91) * 1.05 + saturate(dot(n, fill)) * float3(0.72, 0.80, 1) * 0.34);
                float s = ggx(n, v, key, a, f0, f);
                col += s * f * float3(1, 0.955, 0.89) * 1.5;
                s = ggx(n, v, fill, max(a, 0.09), f0, f);
                col += s * f * float3(0.72, 0.80, 1) * 0.5;
                col *= lerp(1, ao, 0.45);
                // from all sides, and what the gloss sees
                col += dif * lerp(float3(0.13, 0.125, 0.12), float3(0.27, 0.28, 0.31), saturate(n.y * 0.5 + 0.5)) * ao;
                float nv = saturate(dot(n, v));
                float3 fr = f0 + (max(1 - a, f0) - f0) * pow(1 - nv, 5);
                col += studio(reflect(-v, n), a) * fr * lerp(0.35, 1, ao);
                col += tex2D(_GlowMap, i.uv).rgb * _Glow.rgb;
                // the brightest gloss rolls off instead of clipping
                col = lerp(col, 0.7 + 0.3 * (1 - exp(-max(col - 0.7, 0) / 0.3)), step(0.7, col));
                return fixed4(col, 1);
            }
            ENDCG
        }
    }
}
