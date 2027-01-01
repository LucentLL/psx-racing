// THE OWNER'S COCKPIT v08 (2026-10-16): his cabin, lit by OUR world.
//
// Owner: "Updated cockpit is ready." The v08 cabin is real PBR trim - pebbled
// vinyl, satin ABS, a woven headliner, leather - whose relief is all in tiled
// normal maps (SurfaceUV, 0.128 m tiles). PSX/Lit lights a vertex and has no
// normal map, so this is PSX/Lit's lighting done PER PIXEL on the normal-
// mapped normal, with a roughness-driven sheen:
//   * the hour's sun (with the car's own shadow map - a cabin is in its car's
//     shade - and the sky-open map), the sky's ambient, the street lamps and
//     any car's beams: the same globals and the same functions PSX/Lit uses,
//     so the cabin is as dark as the night outside it;
//   * the exposure and THE ONE CURVE (PSXTone), no fog (it is a metre away);
//   * alpha 0: the cabin is never a light source for the halation.
//
// _Mode picks the material (CockpitModel.cs makes them, one per draw):
//   0 SURFACE  the packed 512 tile (cockpit_v08_tex.py): A,G = normal X,Y;
//              R = roughness; B = base luminance / mean (0.75..1.25). The mean
//              colour is _BaseColor (linear). A vertex whose colour alpha is
//              1 takes its rgb (sRGB) instead - the vents are a flat dark on
//              the ABS grain.
//   1 ATLAS    _AtlasTex (sRGB) on the geometric normal, roughness _Rough
//              (seats, floor, pedals, column - and the hands, on their skin).
//   2 SOLID    every flat-coloured part in one draw: vertex rgb (sRGB) is
//              the colour, vertex alpha the roughness.
// No keywords: the three paths are a uniform branch.
Shader "PSX/Cabin"
{
    Properties
    {
        _SurfTex ("Surface tile (packed)", 2D) = "bump" {}
        _AtlasTex ("Atlas (sRGB)", 2D) = "white" {}
        _BaseColor ("Mean base colour (linear)", Color) = (0.02, 0.02, 0.02, 1)
        _Mode ("Mode", Float) = 0
        _Rough ("Roughness (atlas)", Range(0, 1)) = 0.8
        // (people153) the driver's hands in the color of the person's own (CockpitArms.Person.cs), linear; 1 = the atlas as it is
        [HideInInspector] _AtlasTint ("Atlas times this (linear)", Vector) = (1, 1, 1, 1)
        _Bump ("Normal strength", Range(0, 2)) = 1
        // (asphalt2-1222) the driver's arms run down from the wheel into the cabin's own dark. The screen's occlusion said so, in
        // black dots; with the cabin kept out of it (CarDots.Cabin) the forearm was as light at the lap as at the wrist, the palest
        // thing in the car at dusk. This says it calmly: the ambient falls by this share from the wheel's height on down, by the
        // angle below the eye, which stands still in the cabin. Set on the skin alone (CarDots.CabinMark); 0 = none.
        [HideInInspector] _CabDeep ("Shade toward the lap", Range(0, 1)) = 0
        // DAMAGE ROUND 3 (DamageCabin.cs): the same cabin seen from OUTSIDE,
        // through a broken pane. Copies of the materials test the stencil the
        // holed body marked (PSX/CarPaint _PSXHoleMode), so the cabin is drawn
        // inside the hole and nowhere else, and _PSXCabOut 1 lights it as a
        // room under its roof and fogs it as the paint round it is fogged.
        // The cockpit's own materials keep these defaults (no test, 0).
        [HideInInspector] _PSXStRef ("Stencil ref", Float) = 0
        [HideInInspector] _PSXStRead ("Stencil read mask", Float) = 255
        [HideInInspector] _PSXStComp ("Stencil compare (8 always)", Float) = 8
        [HideInInspector] _PSXCabOut ("Seen from outside the car 0/1", Float) = 0
        // Seen from outside, both faces: a shell's window can be larger than the
        // cabin's own, and the back of its door card or pillar trim is what
        // shows there (culled, it was a hole onto the dark cabin behind).
        [HideInInspector] _PSXCabCull ("Cull (2 back, 0 off)", Float) = 2
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Cull [_PSXCabCull]
            Stencil
            {
                Ref [_PSXStRef]
                ReadMask [_PSXStRead]
                Comp [_PSXStComp]
            }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "PSXCameraRel.cginc"
            #include "PSXHeadlights.cginc"
            #include "PSXLamps.cginc"
            #include "PSXTone.cginc"

            sampler2D _SurfTex;
            sampler2D _AtlasTex;
            float4 _SurfTex_ST;
            fixed4 _BaseColor;
            float _AtlasRaw;    // the atlas is stored undecoded (PSXTexDecode: the pizza boxes' own pictures, CockpitCargoMirror)
            float _Mode;
            float _Rough;
            float _Bump;
            float _CabDeep;
            float4 _AtlasTint;

            float4 _PSXLightDir;
            fixed4 _PSXLightColor;
            fixed4 _PSXAmbient;
            fixed4 _PSXSkyAmbient;
            fixed4 _PSXFogColor;
            float _PSXNight;
            float _PSXSunModel;
            float _PSXCabOut;
            float _PSXFogNear, _PSXFogFar, _PSXFogCurve;

            #define WORLD_TOE  0.80
            #define WORLD_SPAN 0.50
            #define PSX_WORLD_RECEIVER
            #include "PSXSunShadow.cginc"
            #include "PSXSkyReflect.cginc"
            #include "PSXFogRing.cginc"
            #define PSX_FARHAZE_FOG
            #include "PSXFarHaze.cginc"   // no fog brighter than the sky behind it

            #define CABIN_F0       0.04   // plastic, vinyl, leather: a dielectric's face-on reflectance
            #define CABIN_SKY_KEEP 0.35   // the sky a cabin surface can see is mostly its own roof
            // Seen from outside (_PSXCabOut): a room under its own roof, lit through its windows. The
            // sun reaches a patch of it, the sky a share; the car shadow map does this for the driven
            // car only (a parked or showroom car has none).
            #define CABIN_OUT_SUN  0.40
            #define CABIN_OUT_AMB  1.00

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float4 tangent : TANGENT;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 wpos : TEXCOORD1;
                float3 wnrm : TEXCOORD2;
                float4 wtan : TEXCOORD3;
                fixed4 color : TEXCOORD4;
                float fog : TEXCOORD5;     // seen from outside: the paint's haze
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = PSXObjectToClipRel(v.vertex);
                o.uv = v.uv;
                o.wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.wnrm = UnityObjectToWorldNormal(v.normal);
                // A mirrored (RHD) cabin flips the bitangent with the scale.
                o.wtan = float4(UnityObjectToWorldDir(v.tangent.xyz), v.tangent.w * unity_WorldTransformParams.w);
                o.color = v.color;
                // the haze as PSX/CarPaint takes it (camera-relative, 5 km from the origin)
                float dist = length(mul((float3x3)unity_ObjectToWorld, v.vertex.xyz) + (unity_ObjectToWorld._m03_m13_m23 - _WorldSpaceCameraPos));
                float fogT = saturate((dist - _PSXFogNear) / max(_PSXFogFar - _PSXFogNear, 1.0));
                o.fog = _PSXCabOut > 0.5 ? pow(fogT, max(_PSXFogCurve, 1.0)) : 0.0;
                return o;
            }

            float3 FromSRGB(float3 c) { return c * (c * (c * 0.305306011 + 0.682171111) + 0.012522878); }

            // (cockpit-1219) The atlas's prints (knob icons, fan numbers, A/C, radio LCD), set on the trim
            // material by CockpitModel.PrintBoxes: centre and half size in UV, a negative half width an
            // ellipse. On a mirrored draw each print is turned about its own centre, so it reads right
            // and stays on its knob.
            float4 _CabPrint[12];
            float _CabPrintN;
            float _CabPrintFlip;
            float2 CabPrintUV(float2 uv)
            {
                [unroll] for (int k = 0; k < 12; k++)
                {
                    if (k < (int)_CabPrintN)
                    {
                        float4 b = _CabPrint[k];
                        float2 d = (uv - b.xy) / max(abs(b.zw), 1e-5);
                        bool inside = b.z < 0.0 ? dot(d, d) <= 1.0 : (abs(d.x) <= 1.0 && abs(d.y) <= 1.0);
                        if (inside) return float2(2.0 * b.x - uv.x, uv.y);
                    }
                }
                return uv;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float3 Ng = normalize(i.wnrm);
                float3 toEye = _WorldSpaceCameraPos - i.wpos;
                float eyeDist = length(toEye);
                float3 V = toEye / max(eyeDist, 1e-4);
                // seen from outside, a face's back is lit as its front (Cull Off there)
                if (_PSXCabOut > 0.5 && dot(Ng, V) < 0.0) { Ng = -Ng; i.wtan.w = -i.wtan.w; }
                float3 N = Ng;
                float3 base;
                float rough;
                if (_Mode < 0.5)
                {
                    float4 t = tex2D(_SurfTex, i.uv);
                    float2 nxy = (float2(t.a, t.g) * 2.0 - 1.0) * _Bump;
                    float nz = sqrt(saturate(1.0 - dot(nxy, nxy)));
                    float3 T = normalize(i.wtan.xyz - Ng * dot(i.wtan.xyz, Ng));
                    float3 B = cross(Ng, T) * i.wtan.w;
                    N = normalize(T * nxy.x + B * nxy.y + Ng * nz);
                    base = _BaseColor.rgb * lerp(0.75, 1.25, t.b);
                    base = i.color.a > 0.5 ? FromSRGB(i.color.rgb) : base;
                    rough = t.r;
                }
                else if (_Mode < 1.5)
                {
                    // An RHD cabin is drawn under a -1 x scale: its prints are turned back (CabPrintUV).
                    // The mip comes from the unflipped UV, so a print's edge draws no seam.
                    float2 auv = (_CabPrintFlip > 0.5 && unity_WorldTransformParams.w < 0.0) ? CabPrintUV(i.uv) : i.uv;
                    base = tex2Dgrad(_AtlasTex, auv, ddx(i.uv), ddy(i.uv)).rgb * _AtlasTint.rgb;
                    rough = _Rough;
                    if (_AtlasRaw > 0.5) base = FromSRGB(base);
                }
                else
                {
                    base = FromSRGB(i.color.rgb);
                    rough = i.color.a;
                }

                // ---- PSX/Lit's light, per pixel ------------------------------
                float3 L = normalize(_PSXLightDir.xyz);
                float ndl = saturate(dot(N, L));
                float3 amb = lerp(_PSXAmbient.rgb, _PSXSkyAmbient.rgb, saturate(N.y));
                float3 sunL = _PSXLightColor.rgb * ndl;
                if (_PSXCabOut < 0.5) amb *= 1.0 - _CabDeep * smoothstep(0.28, 0.52, V.y);
                if (_PSXSunModel < 0.5) { amb = saturate(amb + sunL); sunL = 0; }
                float carVis;
                float sunVis = PSXSunShadowCar(i.wpos, Ng, eyeDist, 0.0, carVis);
                if (_PSXCabOut > 0.5) { sunVis = min(sunVis, CABIN_OUT_SUN); amb *= CABIN_OUT_AMB; }
                float3 sunAmb = amb * (PSXSkyOpen(i.wpos, Ng, 0.0) * PSXCarAmbientKeep(carVis, amb, sunL, Ng)) + sunL * sunVis;
                float3 over = max(sunAmb - WORLD_TOE, 0.0) * (_PSXSunModel * (1.0 - _PSXToneOn));
                sunAmb = sunAmb - over + WORLD_SPAN * (1.0 - exp(-over / WORLD_SPAN));
                float3 headD, headS, lampD, lampS;
                PSXHeadlightsBoth(i.wpos, N, V, 32.0, 0.0, headD, headS);
                PSXLampsBoth(i.wpos, N, V, 32.0, 0.0, lampD, lampS);
                float expo = PSXExposureGain();
                float3 light = (sunAmb + headD + lampD) * expo;
                float3 lit = base * light;

                // ---- the sheen: sun highlight + the sky's ambient glancing ----
                float gloss = saturate(1.0 - rough);
                float sp = exp2(gloss * 9.0 + 1.0);                       // 2 .. 1024
                float3 H = normalize(L + V);
                float fres = CABIN_F0 + (1.0 - CABIN_F0) * pow(1.0 - saturate(dot(N, V)), 5.0);
                float3 spec = _PSXLightColor.rgb * (sunVis * ndl * pow(saturate(dot(N, H)), sp) * (sp + 8.0) / 25.0 * CABIN_F0);
                float3 sky = PSXSkyIn(reflect(-V, N), 4.0 * rough + 1.0) * PSXAdaptGain();
                float3 sheen = sky * (fres * gloss * gloss * CABIN_SKY_KEEP * carVis + fres * gloss * 0.08);
                lit += (spec * _PSXSunModel * expo + sheen * (1.0 - saturate(_PSXNight)));
                float3 outC = PSXTone(lit);
                if (_PSXCabOut > 0.5)
                    outC = lerp(outC, PSXFogTone(PSXFogTowardSun(_PSXFogColor.rgb * PSXFarHazeRing(PSXFogRing(-V, _PSXSkyRotation), -V, i.fog, 0), V)), i.fog);
                return fixed4(outC, 0.0);
            }
            ENDCG
        }

        // THE CABIN KEPT FROM THE OCCLUSION (eyes 12-21; CarDots.Cabin, LAB "cabindots"). The owner's cockpit picture of 12-19 (slide 15):
        // the mirrors' sky full of black dots, grey static on the sun visor, on the arms and on the door. URP's occlusion looks 0.6 m round
        // every pixel with eight blue-noise samples, and here everything stands closer to the lens than that: nearly every sample lands on
        // some other part of the cabin, and what eight of them say changes from pixel to pixel and from frame to frame. The cars' paint was
        // taken out of it on 11-23 (CarDots); the cabin, the arms and the mirrors' glass never were. As PSX/CarPaint's own pass of this
        // name: after every opaque, no colour, against the finished depth, bit 32 where this surface is the one on screen; CarDots hands
        // those pixels back as they were drawn. Switched per material (CarDots.CabinMark): off, it is not drawn.
        Pass
        {
            Name "PSXCarSeen"
            Tags { "LightMode"="PSXCarSeen" }
            Cull [_PSXCabCull]
            ZWrite Off
            ZTest LEqual
            Offset -1, -1
            ColorMask 0
            Stencil
            {
                Ref 32
                WriteMask 32
                Comp Always
                Pass Replace
            }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "PSXCameraRel.cginc"

            // the first pass's position, operation for operation: the same pixels
            float4 vert(float4 vertex : POSITION) : SV_POSITION { return PSXObjectToClipRel(vertex); }

            fixed4 frag() : SV_Target { return 0; }
            ENDCG
        }
    }
}
