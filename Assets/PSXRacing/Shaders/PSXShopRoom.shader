// The inside of the clothing shop and the wheel shop (People/ShopRoom.cs): one picture, lit by its own track lights, no light of a scene. What a surface
// is, _Kind says: 0 a garment of the wardrobe (its dyes and its bare skin are worked out here, by the rule of PSXWear.shader), 1 slat wall, 2 floor boards,
// 3 paint, 4 chrome, 5 a lamp, 6 a wheel. Soft shadows on the wall come from the boxes of what hangs before it (_ShopBox).
Shader "PSX/ShopRoom"
{
    Properties
    {
        _MainTex ("Color", 2D) = "white" {}
        _WearM ("Mask", 2D) = "black" {}
        _WearS ("Relief, gloss, shade", 2D) = "grey" {}
        _Color ("Color", Color) = (1,1,1,1)
        _Kind ("Kind", Float) = 3
        _Pick ("In the hand", Float) = 0
        _Gloss ("Gloss", Float) = 0.2
        _Dye ("Dye", Vector) = (0,0,0,0)
        _Dye2 ("Second dye", Vector) = (0,0,0,0)
        _Mid ("Middle", Vector) = (0.5,0.5,0,0)
    }
    CGINCLUDE
    CBUFFER_START(UnityPerMaterial)
        float4 _MainTex_ST, _Color, _Dye, _Dye2, _Mid;
        float _Kind, _Pick, _Gloss;
    CBUFFER_END
    ENDCG
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Cull Off ZWrite On
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "UnityCG.cginc"
            sampler2D _MainTex, _WearM, _WearS;
            float4 _ShopAt, _ShopBox[64]; float _ShopBoxes;
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 p : TEXCOORD1; float3 n : TEXCOORD2; };
            v2f vert(appdata_base v)
            {
                v2f o; float4 w = mul(unity_ObjectToWorld, v.vertex); o.pos = mul(UNITY_MATRIX_VP, w); o.uv = v.texcoord.xy; o.p = w.xyz - _ShopAt.xyz; o.n = mul((float3x3)unity_ObjectToWorld, v.normal); return o;
            }
            float3 ToPaint(float3 c) { c = max(c, 0); return c <= 0.0031308 ? c * 12.92 : 1.055 * pow(max(c, 1e-6), 1 / 2.4) - 0.055; }
            float3 ToLight(float3 c) { c = saturate(c); return c <= 0.04045 ? c / 12.92 : pow((c + 0.055) / 1.055, 2.4); }
            float Cloth(float3 c, float mid) { float v = (c.r + c.g + c.b) / (3 * mid); return v <= 1 ? pow(max(v, 1e-4), 0.78) : 1 + 0.65 * (v - 1) / (1 + 0.48 * (v - 1)); }
            float3 Bright(float3 c) { float m = max(c.r, max(c.g, c.b)); return m > 0.6 ? c * ((0.6 + 0.33 * (1 - exp((0.6 - m) / 0.33))) / m) : c; }
            // a wheel in another color: the metal takes it, the tire and the dark between the spokes stay
            float3 Rim(float3 t, float3 ink) { return t * lerp(1, ink, smoothstep(0.045, 0.15, max(t.r, max(t.g, t.b)))); }
            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float Noise(float2 p) { float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f); return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y); }

            // the track lights under the ceiling, each on its own piece of the wall, and the ceiling's own pale light
            void Lights(float3 p, float3 n, float3 eye, float gloss, out float3 soft, out float3 shine)
            {
                soft = lerp(float3(0.25, 0.23, 0.22), float3(0.50, 0.50, 0.51), n.y * 0.5 + 0.5) + 0.10 * saturate(-n.z) * float3(1, 0.97, 0.93); shine = 0;
                for (int i = 0; i < 7; i++)
                {
                    float3 at = float3(-3.3 + i * 1.1, 3.45, -1.95), to = at - p; float d2 = dot(to, to); to *= rsqrt(d2);
                    float3 axis = normalize(float3(0, -2.05, 1.95)); float cone = smoothstep(0.80, 0.965, dot(-to, axis)); float3 ink = float3(1, 0.885, 0.735) * (7.2 * cone / d2);
                    soft += ink * saturate(dot(n, to)); float3 h = normalize(to + eye); shine += ink * pow(saturate(dot(n, h)), lerp(6, 90, gloss)) * gloss * gloss * 0.9;
                }
            }

            // what hangs there keeps the lamps off the wall behind and below it
            float Shade(float3 p)
            {
                float dark = 0; int n = (int)_ShopBoxes;
                for (int i = 0; i < n; i++) { float4 b = _ShopBox[i]; float2 q = abs(p.xy - b.xy - float2(0, -0.05)) - b.zw * 0.86; float d = length(max(q, 0)) + min(max(q.x, q.y), 0); dark = max(dark, 1 - smoothstep(-0.07, 0.11, d)); }
                return 1 - 0.62 * dark;
            }

            float4 frag(v2f i, float face : VFACE) : SV_Target
            {
                float3 p = i.p, n = normalize(i.n) * (face > 0 ? 1 : -1), eye = normalize(_WorldSpaceCameraPos - _ShopAt.xyz - p), c = _Color.rgb; float gloss = _Gloss, shade = 1;
                if (_Kind < 0.5)
                {
                    float4 m = tex2D(_WearM, i.uv), s = tex2D(_WearS, i.uv); clip(0.42 - m.r); float3 o = ToPaint(tex2D(_MainTex, i.uv).rgb);
                    o = lerp(o, Bright(_Dye.rgb * Cloth(o, _Mid.x)), m.b * _Dye.a); o = lerp(o, Bright(_Dye2.rgb * Cloth(o, _Mid.y)), m.a * _Dye2.a); c = ToLight(o); gloss = s.b * s.b * 0.5; shade = lerp(0.45, 1, s.a);
                    if (face > 0)
                    {
                        float3 a = ddx(i.p), b = ddy(i.p); float2 u = ddx(i.uv), v = ddy(i.uv); float3 x = cross(b, n), y = cross(n, a), t = x * u.x + y * v.x, k = x * u.y + y * v.y; float big = max(dot(t, t), dot(k, k));
                        float2 r = (s.rg * 2 - 1) * 0.9; if (big > 1e-20) n = normalize(n * sqrt(saturate(1 - dot(r, r))) + (t * r.x + k * r.y) * rsqrt(big));
                    }
                    else { shade *= 0.35; gloss = 0; }
                }
                else if (_Kind < 1.5)
                {
                    float y = frac(p.y / 0.1016) * 0.1016, groove = smoothstep(0.0, 0.0035, y) * (1 - smoothstep(0.0125, 0.016, y)); float grain = Noise(float2(p.x * 2.2, p.y * 95)) * 0.6 + Noise(float2(p.x * 9, p.y * 240)) * 0.4, board = Hash(float2(floor((p.x + 8) / 1.22), 3));
                    c *= 0.86 + 0.20 * grain + 0.07 * (board - 0.5); c *= 1 - 0.74 * groove; c *= 1 + 0.16 * smoothstep(0.016, 0.021, y) * (1 - smoothstep(0.021, 0.028, y)); c *= 1 - 0.35 * (1 - smoothstep(0, 0.004, abs(frac((p.x + 8) / 1.22) * 1.22))); shade = Shade(p) * lerp(0.62, 1, smoothstep(0, 0.35, p.y));
                }
                else if (_Kind < 2.5)
                {
                    float2 q = float2(p.x / 1.5, p.z / 0.13); q.x += Hash(float2(floor(q.y), 1)) * 7; float2 id = floor(q), f = frac(q); float line1 = min(min(f.y, 1 - f.y) * 0.13, min(f.x, 1 - f.x) * 1.5);
                    c *= 0.72 + 0.34 * Hash(id) + 0.16 * (Noise(float2(p.x * 3, p.z * 60)) - 0.5); c *= lerp(0.35, 1, smoothstep(0, 0.004, line1)); shade = lerp(0.62, 1, smoothstep(0, 1.0, -p.z));
                }
                else if (_Kind > 3.5 && _Kind < 4.5)
                {
                    float3 r = reflect(-eye, n); c *= lerp(0.10, 1.15, smoothstep(-0.25, 0.75, r.y)) + 0.5 * pow(saturate(r.y), 12); gloss = 0.8;
                }
                else if (_Kind > 4.5 && _Kind < 5.5) return float4(c, 1);
                else if (_Kind > 5.5) { c = Rim(tex2D(_MainTex, i.uv).rgb, c) * 0.62; }
                float3 soft, shine; Lights(p, n, eye, gloss, soft, shine); c = c * soft * shade + shine * shade; c *= 1 + 0.42 * _Pick;
                float hi = max(c.r, max(c.g, c.b)); c *= hi > 0.7 ? (0.7 + 0.3 * (1 - exp((0.7 - hi) / 0.3))) / hi : 1; return float4(c, 1);
            }
            ENDCG
        }
        // 1: the wheel's own sheet in that color, once (WheelKinds.cs)
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex, _Mask; float4 _Ink; float _ByMask;   // (_Mask: where the color goes, for a wheel that brings one)
            float4 frag(v2f_img i) : SV_Target { float4 t = tex2D(_MainTex, i.uv); return float4(t.rgb * lerp(1, _Ink.rgb, _ByMask > 0.5 ? tex2D(_Mask, i.uv).r : smoothstep(0.045, 0.15, max(t.r, max(t.g, t.b)))), t.a); }
            ENDCG
        }
    }
}
