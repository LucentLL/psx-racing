// DEPTH AND MARKS ALONE for who sits behind the glass (Scripts/People/Drivers.cs, 12-31): no color, no light. What PSX/CarPaint's _PSXHoleMode
// 1.25, 2 and 3 do on a car's panes, and the driver's own depth, without the paint's hundred settings: a draw cost 0.04 ms with those.
// The corners go where the paint puts them (its own functions: arches, dents). A pane that is out of its frame is known to the paint alone, so a
// car with broken glass keeps the paint's own pass for the mark.
//   _PaneMode 0 a figure's depth, 1 mark the panes, 2 step their depth back, 3 put it back
Shader "PSX/BehindGlassDepth"
{
    Properties
    {
        _CarMatMask ("Which texels are glass", 2D) = "white" {}
        _PaneST ("The sheet's scale and shift", Vector) = (1, 1, 0, 0)
        _PaneMode ("0 figure, 1 mark, 2 back, 3 mended", Float) = 0
        _PaneSnap ("The corners snap as the paint's do 0/1", Float) = 0
        [HideInInspector] _PSXStRef ("Stencil ref", Float) = 16
        [HideInInspector] _PSXStRead ("Stencil read mask", Float) = 16
        [HideInInspector] _PSXStWrite ("Stencil write mask", Float) = 0
        [HideInInspector] _PSXStComp ("Stencil test", Float) = 3
        [HideInInspector] _PSXStPass ("Stencil pass", Float) = 0
        [HideInInspector] _PSXZWrite ("Depth write", Float) = 1
        [HideInInspector] _PSXZTest ("Depth test", Float) = 4
        [HideInInspector] _PaneOffset ("Depth offset", Float) = 0
    }
    // ==== THE MATERIAL'S OWN BUFFER (SRP batcher; tools/srpbatch.py checks and writes it) ====
    // Every number of the Properties list the code reads, here and nowhere else, one block for every pass: then
    // Unity keeps it on the GPU and a draw with another material costs next to nothing. A new property goes HERE,
    // never beside the code that reads it (py tools/srpbatch.py finds a stray one; --fix moves it). No #if round it.
    CGINCLUDE
    CBUFFER_START(UnityPerMaterial)
        float4 _PaneST;
        float _PaneMode, _PaneSnap;
    CBUFFER_END
    ENDCG
    // ==== END OF THE MATERIAL'S OWN BUFFER ====
    CGINCLUDE
    #include "UnityCG.cginc"
    ENDCG
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Cull Back
            ZWrite [_PSXZWrite]
            ZTest [_PSXZTest]
            Offset [_PaneOffset], [_PaneOffset]
            ColorMask 0
            Stencil
            {
                Ref [_PSXStRef]
                ReadMask [_PSXStRead]
                WriteMask [_PSXStWrite]
                Comp [_PSXStComp]
                Pass [_PSXStPass]
            }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            sampler2D _CarMatMask, _LightMask;
            #include "PSXCarDamage.cginc"
            #include "PSXArchFlare.cginc"
            #include "PSXCameraRel.cginc"

            #define HOLE_DEPTH_M 3.0   // (PSX/CarPaint's)

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

            v2f vert(appdata v)
            {
                v2f o; o.uv = v.uv * _PaneST.xy + _PaneST.zw;
                if (_PaneMode < 0.5) { o.pos = PSXObjectToClipRel(v.vertex); return o; }   // (as PSX/BehindGlass places him)
                v.vertex.xyz = PSXCarDamageVert(PSXArchFlare(v.vertex.xyz));
                float4 clipPos = UnityObjectToClipPos(v.vertex);
                if (_PaneMode > 1.5 && _PaneMode < 2.5)
                {
                    float3 vp = UnityObjectToViewPos(v.vertex.xyz);
                    vp *= 1.0 + HOLE_DEPTH_M / max(length(vp), 1e-3);
                    clipPos = mul(UNITY_MATRIX_P, float4(vp, 1.0));
                }
                if (_PaneSnap > 0.5 && clipPos.w > 0.0)
                {
                    float2 grid = _ScreenParams.xy * 0.5, ndc = clipPos.xy / clipPos.w;
                    clipPos.xy = floor(ndc * grid + 0.5) / grid * clipPos.w;
                }
                o.pos = clipPos; return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                if (_PaneMode > 0.5 && _PaneMode < 1.5) clip(tex2D(_CarMatMask, i.uv).r - 0.5);
                return 0;
            }
            ENDCG
        }
    }
}
