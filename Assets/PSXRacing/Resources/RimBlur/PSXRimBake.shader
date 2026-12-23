// THE ROLLING RIM, its picture (RimBlur.cs; the owner 12-22: "the wheels/tires don't seem to rotate at the accurate
// speeds, matching their cars"). Made once for each rim: pass 0 draws the wheel's outer face square on, unlit, into
// three targets (colour + cover; the paint shader's material classes; ambient shade, roughness and the face's tilt),
// pass 1 averages one of them over the whole turn into a 64-texel line, axle to edge. PSX/CarPaint reads the lines
// (PSXRimBlur.cginc). Drawn into textures only, never on screen.
Shader "Hidden/PSX/RimBake"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        [HideInInspector] _MainTexRaw ("16-bit texel decode", Float) = 0
        _Color ("Tint", Color) = (1,1,1,1)
        _CarHDORM ("HD ORM", 2D) = "white" {}
        _CarMatMask ("Material mask", 2D) = "black" {}
        _CarMatMaskOn ("Mask present", Float) = 0
        _RimHD ("HD sheet", Float) = 0
        _RimBox ("x 1 / radius drawn, y inner x, z 1 / depth", Vector) = (1,0,1,0)
    }
    SubShader
    {
        Pass
        {
            Cull Off ZWrite On ZTest LEqual Blend Off
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "Assets/PSXRacing/Shaders/PSXTexDecode.cginc"
            sampler2D _MainTex; float4 _MainTex_ST; fixed4 _Color;
            sampler2D _CarHDORM, _CarMatMask;
            float _CarMatMaskOn, _RimHD;
            float4 _RimBox;
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 nrm : TEXCOORD1; float2 yz : TEXCOORD2; };
            v2f vert (appdata v)
            {
                v2f o;
                float d = saturate((v.vertex.x - _RimBox.y) * _RimBox.z);   // 1 = the outermost point
            #if defined(UNITY_REVERSED_Z)
                float z = d;
            #else
                float z = 1.0 - 2.0 * d;
            #endif
                o.pos = float4(v.vertex.zy * _RimBox.x, z, 1.0);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.nrm = v.normal;
                o.yz = v.vertex.yz;
                return o;
            }
            struct Out { float4 col : SV_Target0; float4 cls : SV_Target1; float4 srf : SV_Target2; };
            Out frag (v2f i)
            {
                Out o;
                fixed4 raw = tex2D(_MainTex, i.uv);
                float3 c = (_RimHD > 0.5 ? raw.rgb : PSXTexDecode(raw.rgb, _MainTexRaw)) * _Color.rgb;
                o.col = float4(c, 1.0);
                // the paint shader's own classes (R glass, G metal, B trim, A paint)
                float matte = step(abs(raw.a * _Color.a - 0.5), 0.1);
                if (_CarMatMaskOn > 0.5)
                {
                    float4 m = tex2D(_CarMatMask, i.uv);
                    o.cls = float4(m.r * (1.0 - matte), m.gba);
                }
                else
                {
                    float hi = max(c.r, max(c.g, c.b)), lo = min(c.r, min(c.g, c.b));
                    float glass = saturate((0.22 - dot(c, float3(0.30, 0.59, 0.11))) / 0.22)
                                * (1.0 - saturate((hi - lo) / max(hi, 0.08) * 2.5 - 0.75)) * (1.0 - matte);
                    o.cls = float4(glass, 0.0, matte, (1.0 - glass) * (1.0 - matte));
                }
                float3 n = normalize(i.nrm);
                float2 orm = _RimHD > 0.5 ? tex2D(_CarHDORM, i.uv).rg : float2(1.0, 0.0);
                o.srf = float4(orm, dot(n.yz, i.yz / max(length(i.yz), 1e-4)) * 0.5 + 0.5, n.x * 0.5 + 0.5);
                return o;
            }
            ENDCG
        }
        Pass
        {
            Cull Off ZWrite Off ZTest Always Blend Off
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _RimSharp;
            struct v2f { float4 pos : SV_POSITION; float u : TEXCOORD0; };
            v2f vert (uint id : SV_VertexID)
            {
                v2f o;
                float2 p = float2(id == 1 ? 3.0 : -1.0, id == 2 ? 3.0 : -1.0);
                o.pos = float4(p, 0.5, 1.0);
                o.u = p.x * 0.5 + 0.5;
                return o;
            }
            float4 frag (v2f i) : SV_Target
            {
                float4 s = 0.0;
                for (int k = 0; k < 180; k++)
                {
                    float2 d;
                    sincos((k + 0.5) * (6.2831853 / 180.0), d.x, d.y);
                    s += tex2Dlod(_RimSharp, float4(0.5 + d * (0.5 * i.u), 0.0, 0.0));
                }
                return s / 180.0;
            }
            ENDCG
        }
    }
}
