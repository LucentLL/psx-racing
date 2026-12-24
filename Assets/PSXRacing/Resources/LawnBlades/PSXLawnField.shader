// THE LAWN SEEN FROM ABOVE (Scripts/LawnBlades.cs): the ground round the camera drawn top-down into a height and a lawn
// mask, for PSX/LawnBlades. Pass 0 a lawn material's submesh, pass 1 anything else: the topmost surface wins, so a kerb, a
// walk, a drive, a road or a deck over the lawn has no grass on it. R = the height above _LawnBase.y (m), G = 1 on lawn.
// Loaded from Resources (never stripped); the Windows player draws it, no other platform does.
Shader "Hidden/PSX/LawnField"
{
    // (srpbatch 12-23) One number named here and read outside any material block: without one Unity takes the shader for
    // batcher-compatible, and what the script sets on the material may never arrive (measured: 3 of 4 materials wrong).
    Properties { [HideInInspector] _LawnField ("Window (LawnBlades.Draw.cs)", Vector) = (0,0,0,0) }
    SubShader
    {
        CGINCLUDE
        #pragma target 4.5
        #pragma only_renderers d3d11 vulkan metal
        #include "UnityCG.cginc"
        float4 _LawnField;   // xy the window's low corner (world x, z), z texels a metre, w texels a side
        float4 _LawnBase;    // y the height the field counts from, z how far up and down it reaches (m), w (pass 2) texels a cell
        struct v2f { float4 pos : SV_POSITION; float h : TEXCOORD0; };
        v2f vert(float4 vertex : POSITION)
        {
            v2f o;
            float3 w = mul(unity_ObjectToWorld, float4(vertex.xyz, 1.0)).xyz;
            float2 c = (w.xz - _LawnField.xy) * (_LawnField.z / _LawnField.w) * 2.0 - 1.0;
        #if UNITY_UV_STARTS_AT_TOP
            c.y = -c.y;
        #endif
            o.h = w.y - _LawnBase.y;
            float z = saturate(0.5 + 0.5 * o.h / _LawnBase.z);
        #if !UNITY_REVERSED_Z
            z = 1.0 - z;
        #endif
            o.pos = float4(c, z, 1.0);
            return o;
        }
        ENDCG
        Cull Off ZWrite On ZTest LEqual
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float2 frag(v2f i) : SV_Target { return float2(i.h, 1.0); }
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float2 frag(v2f i) : SV_Target { return float2(i.h, 0.0); }
            ENDCG
        }
        // 2: is there any lawn in a cell of blades at all? One texel a cell (every second texel of the field looked at), read
        // back by the CPU, which then sends no blades to the road
        Pass
        {
            ZWrite Off ZTest Always
            CGPROGRAM
            #pragma vertex vertAll
            #pragma fragment fragAny
            Texture2D<float2> _LawnTex;
            float4 vertAll(uint id : SV_VertexID) : SV_POSITION { float2 p = float2((id << 1) & 2, id & 2); return float4(p * 2.0 - 1.0, 0.5, 1.0); }
            float fragAny(float4 pos : SV_POSITION) : SV_Target
            {
                int n = (int)(_LawnBase.w + 0.5);
                int2 o = int2(pos.xy) * n;
                float any1 = 0.0;
                for (int y = 0; y < n; y += 2) for (int x = 0; x < n; x += 2) any1 = max(any1, _LawnTex.Load(int3(o + int2(x, y), 0)).y);
                return any1;
            }
            ENDCG
        }
        // 3: a mountain road's gravel shoulder: lawn where the verge has crept in over it (PSX/Lit _LawnFringe: the same lines)
        Pass
        {
            CGPROGRAM
            #pragma vertex vertUV
            #pragma fragment frag
            float4 _LawnFringe;
            struct v3f { float4 pos : SV_POSITION; float h : TEXCOORD0; float3 q : TEXCOORD1; };
            v3f vertUV(float4 vertex : POSITION, float2 uv : TEXCOORD0)
            {
                v2f a = vert(vertex);
                v3f o; o.pos = a.pos; o.h = a.h;
                o.q = float3(mul(unity_ObjectToWorld, float4(vertex.xyz, 1.0)).xz, uv.y);
                return o;
            }
            float PSXCheapNoise(float2 p)
            {
                float2 i0 = floor(p), f = p - i0;
                f = f * f * (3.0 - 2.0 * f);
                float4 hx = float4(i0.x, i0.x + 1.0, i0.x, i0.x + 1.0), hy = float4(i0.y, i0.y, i0.y + 1.0, i0.y + 1.0);
                float4 h4 = frac(frac(hx * 0.1031 + hy * 0.11369) * (hx * 0.13787 + hy * 0.09113 + 33.33) * 19.19);
                return lerp(lerp(h4.x, h4.y, f.x), lerp(h4.z, h4.w, f.x), f.y);
            }
            float PSXFringe(float2 p, float d)
            {
                float reach = lerp(0.02, 0.66, PSXCheapNoise(p / 3.1 + 17.0));
                float n = 0.6 * PSXCheapNoise(p / 0.42 + 5.0) + 0.4 * PSXCheapNoise(p / 0.13 + 9.0);
                return smoothstep(-0.09, 0.09, reach - d + (n - 0.5) * 0.42);
            }
            float2 frag(v3f i) : SV_Target { return float2(i.h, PSXFringe(i.q.xy, (1.0 - i.q.z) * _LawnFringe.w) > 0.5 ? 1.0 : 0.0); }
            ENDCG
        }
        // 4: the floor of a city wood (WoodFloor.cs): no lawn where its litter lies (PSX/Lit PSXWoodShare: the same lines), the lawn
        // under it as it was everywhere else
        Pass
        {
            CGPROGRAM
            #pragma vertex vertWood
            #pragma fragment frag
            struct v3f { float4 pos : SV_POSITION; float h : TEXCOORD0; float3 q : TEXCOORD1; };
            v3f vertWood(float4 vertex : POSITION, float4 color : COLOR)
            {
                v2f a = vert(vertex);
                v3f o; o.pos = a.pos; o.h = a.h;
                o.q = float3(mul(unity_ObjectToWorld, float4(vertex.xyz, 1.0)).xz, color.a);
                return o;
            }
            float PSXCheapNoise(float2 p)
            {
                float2 i0 = floor(p), f = p - i0;
                f = f * f * (3.0 - 2.0 * f);
                float4 hx = float4(i0.x, i0.x + 1.0, i0.x, i0.x + 1.0), hy = float4(i0.y, i0.y, i0.y + 1.0, i0.y + 1.0);
                float4 h4 = frac(frac(hx * 0.1031 + hy * 0.11369) * (hx * 0.13787 + hy * 0.09113 + 33.33) * 19.19);
                return lerp(lerp(h4.x, h4.y, f.x), lerp(h4.z, h4.w, f.x), f.y);
            }
            float PSXWoodShare(float2 p, float a)
            {
                float d = (a - 0.5) * 12.0 + (PSXCheapNoise(p / 4.3 + 23.0) - 0.5) * 2.6 + (PSXCheapNoise(p / 1.1 + 5.0) - 0.5) * 1.4 + (PSXCheapNoise(p / 0.37 + 11.0) - 0.5) * 0.9;
                return smoothstep(-1.5, 1.3, d);
            }
            float2 frag(v3f i) : SV_Target
            {
                float leaf = PSXCheapNoise(i.q.xy / 0.16 + 3.0) * 0.5 + 0.25;   // (a tuft here, none there, over the last metre)
                clip(PSXWoodShare(i.q.xy, i.q.z) - leaf);
                return float2(i.h, 0.0);
            }
            ENDCG
        }
    }
}
