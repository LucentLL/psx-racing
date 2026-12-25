// A PIECE INSIDE A DRIVABLE DECK (decks3-1224, 2026-12-25): the wheel stops, the tubes' housings, the doors, cabinets and risers of
// CityMeshes.DeckInside.cs. PSX/Lit gave them the street's light: nothing under a slab by day, the flat lamp field after dark, so they
// stood nearly black on a floor lit by its own tubes. Here each piece carries what the bake measured at its own place: how much of the
// tubes' light and of the day reaches it (CityMeshes.DkPiece), told in the third decimal of its scale (CityPropKit.BldgMatrix), so the
// drawer still hands over matrices alone and no draw is added.
//   length of the matrix's column - 1 = 0.0003 to 0.01: x the tubes' light, y the day, z 0 below the tubes, half: a tube's own housing,
//   1: under the open sky. A piece of an older bake has a scale of 1: the mean of a storey.
Shader "PSX/DeckPiece"
{
    Properties
    {
        _MainTex ("Colour", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
    }
    // ==== THE MATERIAL'S OWN BUFFER (SRP batcher; tools/srpbatch.py checks and writes it) ====
    // Every number of the Properties list the code reads, here and nowhere else, one block for every pass: then
    // Unity keeps it on the GPU and a draw with another material costs next to nothing. A new property goes HERE,
    // never beside the code that reads it (py tools/srpbatch.py finds a stray one; --fix moves it). No #if round it.
    CGINCLUDE
    CBUFFER_START(UnityPerMaterial)
        float4 _MainTex_ST;
        fixed4 _Color;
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
            #pragma target 3.5
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            #include "PSXHeadlights.cginc"
            #include "PSXLamps.cginc"
            #include "PSXTone.cginc"

            sampler2D _MainTex;
            float4 _PSXLightDir;
            fixed4 _PSXLightColor;
            fixed4 _PSXAmbient;
            fixed4 _PSXSkyAmbient;
            fixed4 _PSXFogColor;
            float _PSXFogNear;
            float _PSXFogFar;
            float _PSXFogCurve;
            float _PSXNight;
            float _PSXWetness;
            float _PSXSnowCover;
            #include "PSXSunShadow.cginc"
            float _PSXSkyRotation;
            #include "PSXFogRing.cginc"
            #define PSX_FARHAZE_FOG
            #include "PSXFarHaze.cginc"
            float _PSXIdOn;
            float4 _PSXIdCol;

            #define DR_TUBE_COL    float3(1.00, 0.98, 0.84)   // (PSX/DeckRoom's own)
            #define DR_TUBE_LIGHT  0.75
            #include "PSXDeckPiece.cginc"

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float fog : TEXCOORD1;
                float3 wpos : TEXCOORD2;
                float3 wnrm : TEXCOORD3;
                nointerpolation float3 own : TEXCOORD4;
                nointerpolation float block : TEXCOORD5;   // 1: a wheel stop, drawn as cast concrete
            };

            v2f vert (appdata v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                // A WHEEL STOP is a block of cast concrete here, as in most American decks. The kit's own is black rubber with yellow pads, one at
                // the head of nearly every stall; a deck keeps its yellow for the bar at the entrance and the columns' feet (12-25, the owner:
                // "crazy with the yellow/black lines everywhere"). Its strip of the pieces' picture (tools/deck_kit_pieces.py, "stop") is laid on
                // the plain grey of the unlit lamp's housing; nothing else lies at these heights of the picture.
                o.block = v.uv.y > 0.375 && v.uv.y < 0.487 ? 1.0 : 0.0;
                float2 uv = o.block > 0.5 ? float2(0.325 + 0.49 * v.uv.x, 0.557 + (v.uv.y - 0.388) * 0.55) : v.uv;
                o.uv = TRANSFORM_TEX(uv, _MainTex);
                o.wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.wnrm = UnityObjectToWorldNormal(v.normal);
                float3x3 m = (float3x3)unity_ObjectToWorld;
                o.own = DrPieceOwn(float3(length(float3(m[0].x, m[1].x, m[2].x)), length(float3(m[0].y, m[1].y, m[2].y)), length(float3(m[0].z, m[1].z, m[2].z))));
                float dist = length(o.wpos - _WorldSpaceCameraPos);
                o.fog = pow(saturate((dist - _PSXFogNear) / max(_PSXFogFar - _PSXFogNear, 1.0)), max(_PSXFogCurve, 1.0));
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float3 toEye = _WorldSpaceCameraPos - i.wpos;
                float eyeDist = length(toEye);
                float3 V = toEye / max(eyeDist, 1e-4), N = normalize(i.wnrm);
                if (_PSXIdOn > 0.5) return fixed4(_PSXIdCol.rgb, saturate(eyeDist / 2000.0));
                float3 alb = tex2D(_MainTex, i.uv).rgb * _Color.rgb, L = normalize(_PSXLightDir.xyz), light;
                if (i.block > 0.5) alb = float3(0.52, 0.51, 0.485) * lerp(1.0, saturate(dot(alb, float3(0.3, 0.59, 0.11)) * 7.5), 0.55);
                [branch] if (i.own.z > 0.75)
                {
                    // the open top: the sky, the sun, the poles' lamps
                    alb *= lerp(1.0, 0.62, _PSXWetness);
                    if (N.y > 0.7) alb = lerp(alb, float3(0.80, 0.82, 0.86), saturate(_PSXSnowCover) * 0.85);
                    light = lerp(_PSXAmbient.rgb, _PSXSkyAmbient.rgb, saturate(N.y * 0.5 + 0.5)) * 0.95 + PSXLamps(i.wpos, N);
                    float nl = dot(N, L);
                    if (nl > 0.0) light += _PSXLightColor.rgb * (nl * PSXSunShadow(i.wpos, N, eyeDist, 0.0));
                }
                else light = DrPieceLight(i.own, N, lerp(_PSXAmbient.rgb, _PSXSkyAmbient.rgb, 0.35), _PSXLightColor.rgb * saturate(L.y), saturate(_PSXNight * 1.35 - 0.05));
                light += PSXHeadlights(i.wpos, N);
                float3 col = PSXTone(alb * light * PSXExposureGain());
                float3 fogCol = PSXFogTone(PSXFogTowardSun(_PSXFogColor.rgb * PSXFarHazeRing(PSXFogRing(-V, _PSXSkyRotation), -V, i.fog, 0), V));
                col = lerp(col, fogCol, i.fog);
                return fixed4(col, _PSXEmitWrite > 0.5 ? 0.0 : 1.0);
            }
            ENDCG
        }
    }
}
