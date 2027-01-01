// WHO SITS BEHIND THE GLASS (drivers151, 2026-12-30; Scripts/People/Drivers.cs): the driver, the seats' backs and the wheel, seen from outside
// through a shell whose panes are opaque paint. The shell marks its panes in the stencil, this draws on those pixels alone, with a depth laid before the
// pane (PSXBehindGlass.cginc), and the shell puts its own back. First only the depth (PSX/BehindGlassDepth), so that the nearest surface wins; then this adds the light that comes through to the pane as it is drawn (blend One One), never
// less than the pane alone: a reflection lies on the glass and covers everything behind it alike, so no outline of him cuts through it. In a broken
// pane, and through an open door, it covers (blend One Zero): there is no glass there.
// At the corners (Drivers.Whole): alpha 1 = his picture, alpha 0 = the corner's own color (seats, wheel), alpha 0.5 = the light of the windows on the far side.
// DARK PEOPLE (12-31). What is added to a pane and is dark adds nothing: of a dark person only the hands were left. So nothing of him is darker than
// _OwnFloor, his dark half is lifted (_OwnLift under 1; dark stays darker than light), the far windows stand behind him, brighter than his darkest
// part, and their light catches his edge (_FarEdge).
// Lit as PSX/Cabin seen from outside: a room under its roof, by the hour's own light, lamps and beams.
// A CABIN'S LIGHT (12-31, PC152 slide 14: "Characters are too bright, especially when driving inside cars"; LAB "peoplelight"). He had all of the
// hour's sky, as if he sat on the roof, and the seats' gray was read as light and not as paint: three to five times too much of both. Now what goes in
// through a tinted pane, comes round under a roof and goes out through the pane again is left (CAB_AMB), more on the side that is turned to the eye's
// own window, less on what faces the roof; and through the far windows one sees the world behind the car (the paint's own panorama), not a gray.
// He sits deeper in it than the seat's own back, and is no lamp beside it: his bright parts most of all (CAB_SELF, CAB_SKIN). Through the far
// windows comes the gray of the world out there and little of its colors: a red car ahead stood as a red band in the windshield.
// _PSXCabinOld 1 = as in PC152.
Shader "PSX/BehindGlass"
{
    Properties
    {
        _MainTex ("Picture", 2D) = "white" {}
        _Color ("Colour", Color) = (1, 1, 1, 1)
        _Through ("Light that comes through", Range(0, 1)) = 0.95
        [HideInInspector] _PSXStRef ("Stencil ref", Float) = 16
        [HideInInspector] _PSXStRead ("Stencil read mask", Float) = 16
        [HideInInspector] _PSXSrc ("Blend source", Float) = 1
        [HideInInspector] _PSXDst ("Blend destination", Float) = 1
        [HideInInspector] _PSXZWrite ("Depth write", Float) = 0
        [HideInInspector] _PSXColorMask ("Colour mask", Float) = 14
        _LapDark ("Dark down in the lap 0/1", Range(0, 1)) = 1
        _OwnFloor ("The darkest thing on him", Range(0, 0.3)) = 0.05
        _OwnLift ("His dark half lifted, 1 = not", Range(0.4, 1)) = 0.75
        _FarWindow ("The windows of the far side", Range(0, 0.6)) = 0.26
        _FarEdge ("Their light on his edge", Range(0, 1)) = 0.18
        [HideInInspector] _PSXCovers ("Covers, does not add 0/1", Float) = 0
        [HideInInspector] _PSXSeatUp ("The cabin's height at a world point, a plane", Vector) = (0, 0, 0, 1)
        [HideInInspector] _PSXSeatSeen ("How much of it is seen", Vector) = (1, 0, 0, 0)
    }
    // ==== THE MATERIAL'S OWN BUFFER (SRP batcher; tools/srpbatch.py checks and writes it) ====
    // Every number of the Properties list the code reads, here and nowhere else, one block for every pass: then
    // Unity keeps it on the GPU and a draw with another material costs next to nothing. A new property goes HERE,
    // never beside the code that reads it (py tools/srpbatch.py finds a stray one; --fix moves it). No #if round it.
    CGINCLUDE
    CBUFFER_START(UnityPerMaterial)
        float4 _MainTex_ST;
        float4 _Color;
        float _Through, _LapDark, _PSXCovers;
        float _OwnFloor, _OwnLift, _FarWindow, _FarEdge;
        float4 _PSXSeatUp, _PSXSeatSeen;
    CBUFFER_END
    ENDCG
    // ==== END OF THE MATERIAL'S OWN BUFFER ====
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Cull Back
            ZWrite [_PSXZWrite]
            ZTest LEqual
            Blend [_PSXSrc] [_PSXDst]
            ColorMask [_PSXColorMask]
            Stencil
            {
                Ref [_PSXStRef]
                ReadMask [_PSXStRead]
                Comp Equal
            }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "PSXCameraRel.cginc"
            #include "PSXBehindGlass.cginc"
            #include "PSXHeadlights.cginc"
            #include "PSXLamps.cginc"
            #include "PSXTone.cginc"

            sampler2D _MainTex;
            // per car: the cabin's height at a world point (a plane), and x how much of it is seen at all (it fades out far away)

            float4 _PSXLightDir;
            fixed4 _PSXLightColor;
            fixed4 _PSXAmbient;
            fixed4 _PSXSkyAmbient;
            fixed4 _PSXFogColor;
            float _PSXSunModel;
            float _PSXFogNear, _PSXFogFar, _PSXFogCurve;
            float _PSXCabinOld;

            #define WORLD_TOE  0.80
            #define WORLD_SPAN 0.50
            #define PSX_WORLD_RECEIVER
            #include "PSXSunShadow.cginc"
            #include "PSXSkyReflect.cginc"
            #include "PSXFogRing.cginc"
            #define PSX_FARHAZE_FOG
            #include "PSXFarHaze.cginc"

            #define SEAT_SUN  0.40    // a patch of sun reaches a cabin (PSX/Cabin's CABIN_OUT_SUN)
            #define CAB_AMB   0.42    // of the hour's sky, what is left in a cabin and out through its pane
            #define CAB_ROOF  0.55    // what faces the roof (or the floor) gets that much less
            #define CAB_SUN   0.30    // a patch of sun, through two panes
            #define CAB_LAMP  0.45    // street lamps and other cars' beams
            #define CAB_PANE  0.50    // the world behind the car, through the far window and the near one
            #define CAB_CLOTH 1.35    // the seats' and the wheel's corner colors are paint, near sRGB
            #define CAB_SELF  0.62    // he, beside the seat
            #define CAB_SKIN  1.60    // and his bright parts (skin, a white shirt) less again
            #define LAP_Y0    0.40    // the light ends between the wheel's hub and the seat: door cards and dash stand in its way
            #define LAP_Y1    0.66

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 wpos : TEXCOORD1; float3 wnrm : TEXCOORD2; float4 color : TEXCOORD3; float fog : TEXCOORD4; };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = PSXObjectToClipRel(v.vertex); if (_PSXCovers < 0.5) o.pos = PSXBeforeThePane(o.pos);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.wnrm = UnityObjectToWorldNormal(v.normal);
                o.color = v.color;
                float dist = length(mul((float3x3)unity_ObjectToWorld, v.vertex.xyz) + (unity_ObjectToWorld._m03_m13_m23 - _WorldSpaceCameraPos));
                o.fog = pow(saturate((dist - _PSXFogNear) / max(_PSXFogFar - _PSXFogNear, 1.0)), max(_PSXFogCurve, 1.0));
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float3 N = normalize(i.wnrm), toEye = _WorldSpaceCameraPos - i.wpos;
                float eyeDist = length(toEye); float3 V = toEye / max(eyeDist, 1e-4);
                float up = dot(_PSXSeatUp.xyz, i.wpos) + _PSXSeatUp.w, lap = lerp(1.0, smoothstep(LAP_Y0, LAP_Y1, up), _LapDark), seen = (1.0 - i.fog) * _PSXSeatSeen.x;
                float3 sky = 0.5 * (_PSXAmbient.rgb + _PSXSkyAmbient.rgb);
                UNITY_BRANCH
                if (i.color.a > 0.25 && i.color.a < 0.75)
                {
                    float3 beyond = sky * (_FarWindow * PSXExposureGain());
                    if (_PSXCabinOld < 0.5) { beyond = _PSXEnvOn > 0.5 ? PSXEnvIn(PSXEnvRay(i.wpos, -V), 5.0) * CAB_PANE : beyond * 0.6; beyond = lerp(dot(beyond, float3(0.30, 0.59, 0.11)).xxx, beyond, 0.30); }
                    return fixed4(PSXTone(beyond * i.color.r) * seen, 0.0);
                }
                bool he = i.color.a > 0.5; float3 base = he ? tex2D(_MainTex, i.uv).rgb * _Color.rgb : _PSXCabinOld > 0.5 ? i.color.rgb : pow(i.color.rgb, CAB_CLOTH);
                if (he) { float most = max(max(base.r, max(base.g, base.b)), 1e-3); base = base * (pow(most, _OwnLift - 1.0) * (1.0 - _OwnFloor)) + _OwnFloor; if (_PSXCabinOld < 0.5) base *= CAB_SELF / (1.0 + CAB_SKIN * max(base.r, max(base.g, base.b))); }
                float ndl = saturate(dot(N, normalize(_PSXLightDir.xyz)));
                float3 amb = lerp(_PSXAmbient.rgb, _PSXSkyAmbient.rgb, saturate(N.y)), sunL = _PSXLightColor.rgb * ndl; float lampKeep = 1.0, sunMost = SEAT_SUN;
                if (_PSXCabinOld < 0.5)
                {
                    amb = lerp(_PSXAmbient.rgb, _PSXSkyAmbient.rgb, 0.3) * (CAB_AMB * (_PSXCovers > 0.5 ? 1.35 : 1.0) * (1.0 - CAB_ROOF * abs(N.y)) * lerp(0.72, 1.12, saturate(dot(N, V))));
                    lampKeep = CAB_LAMP; sunMost = CAB_SUN;
                }
                if (_PSXSunModel < 0.5) { amb = saturate(amb + sunL); sunL = 0; }
                float carVis, sunVis = min(PSXSunShadowCar(i.wpos, N, eyeDist, 0.0, carVis), sunMost);
                float3 light = amb * (PSXSkyOpen(i.wpos, N, 0.0) * PSXCarAmbientKeep(carVis, amb, sunL, N)) + sunL * sunVis;
                float3 over = max(light - WORLD_TOE, 0.0) * (_PSXSunModel * (1.0 - _PSXToneOn));
                light = light - over + WORLD_SPAN * (1.0 - exp(-over / WORLD_SPAN));
                float3 headD, headS, lampD, lampS;
                PSXHeadlightsBoth(i.wpos, N, V, 32.0, 0.0, headD, headS);
                PSXLampsBoth(i.wpos, N, V, 32.0, 0.0, lampD, lampS);
                float3 c = base * (light + (headD + lampD) * lampKeep);
                if (he) { float e = 1.0 - saturate(dot(N, V)); c += sky * (_FarEdge * (_PSXCabinOld > 0.5 ? 1.0 : CAB_AMB) * e * e * e); }
                c *= PSXExposureGain() * lap;
                if (_PSXCovers > 0.5)
                {
                    c = PSXTone(c);
                    return fixed4(lerp(c, PSXFogTone(PSXFogTowardSun(_PSXFogColor.rgb * PSXFarHazeRing(PSXFogRing(-V, _PSXSkyRotation), -V, i.fog, 0), V)), i.fog), 0.0);
                }
                return fixed4(PSXTone(c * _Through) * seen, 0.0);
            }
            ENDCG
        }
    }
}
