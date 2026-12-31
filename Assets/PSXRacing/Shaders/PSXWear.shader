// The made person's one picture, a piece a cell (People/Wear.cs): 0 colors with the dyes, 1 relief, 2 gloss, 3 shade.
// The dye rule is the wardrobe's own (Codex, Creator_v06, ModularDriver.Dye), in the values as painted (gamma), with soft edges between the parts.
Shader "Hidden/PSX/Wear"
{
    Properties { _Beard ("Beard", Vector) = (0,0,0,0) }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        CGINCLUDE
        #include "UnityCG.cginc"
        sampler2D _WearC, _WearM, _WearS;
        float4 _Cell, _Gutter, _Tone, _Skin, _Dye, _Dye2, _Mid, _Beard, _BeardInk; float _Kind;
        struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
        v2f vert(uint id : SV_VertexID)
        {
            v2f o; float2 c = float2(id == 1 || id == 2 || id == 4 ? 1 : 0, id == 2 || id == 4 || id == 5 ? 1 : 0);
            float2 p = (_Cell.xy + c * _Cell.zw) * 2 - 1;
            #if UNITY_UV_STARTS_AT_TOP
            p.y = -p.y;
            #endif
            o.pos = float4(p, 0.5, 1); o.uv = c * _Gutter.x - _Gutter.y; return o;
        }
        float3 ToPaint(float3 c) { c = max(c, 0); return c <= 0.0031308 ? c * 12.92 : 1.055 * pow(max(c, 1e-6), 1 / 2.4) - 0.055; }
        float3 ToLight(float3 c) { c = saturate(c); return c <= 0.04045 ? c / 12.92 : pow((c + 0.055) / 1.055, 2.4); }
        float Cloth(float3 c, float mid) { float v = (c.r + c.g + c.b) / (3 * mid); return v <= 1 ? pow(max(v, 1e-4), 0.78) : 1 + 0.65 * (v - 1) / (1 + 0.48 * (v - 1)); }
        // (white and cream keep their folds and laces: what would run over full white is bent under it, all three by the same share)
        float3 Bright(float3 c) { float m = max(c.r, max(c.g, c.b)); return m > 0.6 ? c * ((0.6 + 0.33 * (1 - exp((0.6 - m) / 0.33))) / m) : c; }
        ENDCG

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            float4 frag(v2f i) : SV_Target
            {
                float2 uv = saturate(i.uv); float3 c = ToPaint(tex2D(_WearC, uv).rgb); float4 m = tex2D(_WearM, uv); float3 o = c;
                float3 to = _Skin.rgb; if (_Kind < 0.5 && _Dye.a > 0.5) to = lerp(_Skin.rgb, _Dye.rgb, m.g);
                float3 s = c * (1 + (to / _Tone.rgb - 1) * m.r);
                if (_Kind > 0.5) { float3 v = s * 255, w = 201 + 54 * (v - 201) / max(v - 147, 1); s = (v > 201 && _Skin.rgb > _Tone.rgb) ? w / 255 : s; }
                if (_Skin.a > 0.5) o = s;
                if (_Kind > 0.5)
                {
                    // (the moustache's channel holds the brows too, over the eyes, where no beard is: they take the hair's color)
                    float up = step(0.58, uv.y); o = lerp(o, _Dye2.rgb * 0.85, m.g * up * _Dye2.a); o = lerp(o, _BeardInk.rgb, saturate(dot(float3(m.g * (1 - up), m.ba), _Beard.xyz)));
                }
                else
                {
                    o = lerp(o, Bright(_Dye.rgb * Cloth(c, _Mid.x)), m.b * _Dye.a);
                    o = lerp(o, Bright(_Dye2.rgb * Cloth(c, _Mid.y)), m.a * _Dye2.a);
                }
                return float4(ToLight(o), 1);
            }
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag(v2f i) : SV_Target { return float4(tex2D(_WearS, saturate(i.uv)).rg, 1, 1); }
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag(v2f i) : SV_Target { return float4(tex2D(_WearS, saturate(i.uv)).bbb, 1); }
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag(v2f i) : SV_Target { return float4(tex2D(_WearS, saturate(i.uv)).aaa, 1); }
            ENDCG
        }
    }
}
