// A PARKING DECK BEHIND ITS OPENINGS (decks2-1224, 2026-12-24): the city's slot DeckRoom (CityMeshes.DeckFronts.cs), the quads that stood
// flat dark grey behind a deck's columns, and its open top. PSXDeckRoom.cginc traces what is inside; this file lights it like the walls
// round it: the hour's ambient through the openings, a low sun's patches on the floor, the fluorescent tubes after dark, the player's
// beams, the same haze and tone curve. No light of the scene, no map of its own; one more draw a tile that holds a deck.
//
// PER VERTEX:  UV0 the place in the deck's plan (metres from its middle, x along its long side); UV1 x the storey (0 = the lowest floor,
// 1.5 = half way up the second), yz its half length and half width, w the plan's bearing (radians); COLOUR r the storey's height
// (2.5 m + r * 1.5 m), g the number of storeys (x 255), b the deck's own number, a what this quad is (x 255): 0 the room behind an
// opening, 1 the open top, 2 a face inside the entrance (floor, soffit), 3 a lamp's lens on the open top, 4 to 10 a drivable deck's own
// faces (the slot DeckFloor, CityMeshes.DeckInside.cs), 12 its floor with the sheet, the oil, the rubber and the stalls' lines.
//
// _PSXDeckRoom (global): 1 the traced room, 0 the plain dark band of before (a phone; LAB "DECK INTERIORS" OLD).
Shader "PSX/DeckRoom"
{
    Properties
    {
        _DrTex ("Surfaces: R wall, G ceiling, B floor, A column (grey = plain)", 2D) = "grey" {}
        _DrFloor ("A drivable deck's floor: R slab, G oil, B rubber, A polish (tools/deck_floor_art.py)", 2D) = "grey" {}
        _DrFloorOn ("The floor's sheet is there", Float) = 0
        _Color ("Tint", Color) = (1,1,1,1)
        [HideInInspector] _TileFade ("Tile fade mode", Float) = 0
    }
    // ==== THE MATERIAL'S OWN BUFFER (SRP batcher; tools/srpbatch.py checks and writes it) ====
    // Every number of the Properties list the code reads, here and nowhere else, one block for every pass: then
    // Unity keeps it on the GPU and a draw with another material costs next to nothing. A new property goes HERE,
    // never beside the code that reads it (py tools/srpbatch.py finds a stray one; --fix moves it). No #if round it.
    CGINCLUDE
    CBUFFER_START(UnityPerMaterial)
        fixed4 _Color;
        float _DrFloorOn;
        float _TileFade;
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
            #include "UnityCG.cginc"
            #include "PSXHeadlights.cginc"
            #include "PSXLamps.cginc"
            #include "PSXTone.cginc"

            sampler2D _DrTex;
            sampler2D _DrFloor;
            float _PSXDeckRoom;

            float4 _PSXLightDir;    // xyz = direction TO light (world)
            fixed4 _PSXLightColor;
            fixed4 _PSXAmbient;
            fixed4 _PSXSkyAmbient;
            fixed4 _PSXFogColor;
            float _PSXFogNear;
            float _PSXFogFar;
            float _PSXFogCurve;
            float _PSXSnap;
            float _PSXNight;
            float _PSXWetness;
            float _PSXSnowCover;
            #include "PSXSunShadow.cginc"
            float _PSXSkyRotation;
            #include "PSXFogRing.cginc"
            #define PSX_FARHAZE_FOG
            #include "PSXFarHaze.cginc"
            // the tile's fade (PSX/Lit has the whole story: CityTileFade.cs)
            sampler2D _PSXTileFadeTex;
            float4 _PSXTileFadeOn;
            #include "PSXRendererBits.cginc"
            float _PSXIdOn;
            float4 _PSXIdCol;
            #include "PSXDeckRoom.cginc"

            #define DR_TUBE_COL    float3(1.00, 0.98, 0.84)   // a warm-white fluorescent tube (1999: no LED)
            #define DR_TUBE_LIGHT  0.75                       // what the tubes put on the deck, in the street lamps' units
            #define DR_TUBE_GLOW   0.85                       // the tube itself
            #define DR_TUBE_SPEC   22.0                       // a tube against the floor it lights (thrown back by a polished slab)
            #define DR_POLE_COL    float3(1.00, 0.76, 0.48)   // the open top's poles: high-pressure sodium, half corrected
            #define DR_POLE_LIGHT  0.55
            #define DR_FLAT_NEAR   230.0                      // the room gives way to its mean between these, metres
            #define DR_FLAT_FAR    330.0
            #define DR_FINE_NEAR   120.0                      // the cars and the tees to here
            #define DR_SKYLINE_FAR 0.997                      // (SKYLINE_FAR of PSX/Lit)

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                float4 deck : TEXCOORD1;
                float4 color : COLOR;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 plan : TEXCOORD0;                 // the deck's plan x, z; y the storey
                float fog : TEXCOORD1;
                float3 wpos : TEXCOORD2;
                float3 wnrm : TEXCOORD3;
                nointerpolation float4 deck : TEXCOORD4; // half length, half width, cos, sin of the plan's bearing
                nointerpolation float4 kind : TEXCOORD5; // storey height, storeys, the deck's number, what the quad is
                nointerpolation float2 tile : TEXCOORD6;
            };

            float DrTileMode() { return max(_TileFade, (float)(PSXRendererBits() & PSX_BITS_FADE)); }

            v2f vert (appdata v)
            {
                v2f o;
                float4 clipPos = UnityObjectToClipPos(v.vertex);
                if (_PSXSnap > 0.5 && clipPos.w > 0.0)
                {
                    float2 grid = _ScreenParams.xy * 0.5;
                    float2 ndc = floor(clipPos.xy / clipPos.w * grid + 0.5) / grid;
                    clipPos.xy = ndc * clipPos.w;
                }
                o.pos = clipPos;
                o.wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.wnrm = UnityObjectToWorldNormal(v.normal);
                o.plan = float3(v.uv.x, v.deck.x, v.uv.y);
                o.deck = float4(v.deck.yz, cos(v.deck.w), sin(v.deck.w));
                o.kind = float4(2.5 + v.color.r * 1.5, floor(v.color.g * 255.0 + 0.5), v.color.b, floor(v.color.a * 255.0 + 0.5));
                // a kind there is no such face of (a mesh whose colours were lost reads 255): plain concrete by the way it faces, a storey of
                // CityDecks.FloorM. Until PC142 it fell through to the hazard bar, and a whole deck was striped yellow and black.
                if (o.kind.w > 12.5) o.kind = float4(3.05, 8.0, 0.5, v.normal.y > 0.5 ? 4.0 : v.normal.y < -0.5 ? 5.0 : 7.0);
                float dist = length(o.wpos - _WorldSpaceCameraPos);
                float fogT = saturate((dist - _PSXFogNear) / max(_PSXFogFar - _PSXFogNear, 1.0));
                o.fog = pow(fogT, max(_PSXFogCurve, 1.0));
                o.tile = (floor(float2(unity_ObjectToWorld._m03, unity_ObjectToWorld._m23) / 256.0 + 1e-5) + 0.5) / 32.0;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float3 toEye = _WorldSpaceCameraPos - i.wpos;
                float eyeDist = length(toEye);
                float3 V = toEye / max(eyeDist, 1e-4);
                float mode = DrTileMode();
                if (mode > 0.5)
                {
                    // (PSX/Lit's own steps, for a tile's object - 1 - and its buildings - 4 -: in with the tile, out under a far copy)
                    float4 tf = tex2Dlod(_PSXTileFadeTex, float4(i.tile, 0.0, 0.0));
                    float dith = frac(52.9829189 * frac(dot(floor(i.pos.xy), float2(0.06711056, 0.00583715))));
                    float tF = _ProjectionParams.z * DR_SKYLINE_FAR, tA = min(_PSXFogNear, tF - 30.0);
                    tA = tA < 50.0 ? min(50.0, tF * 0.5) : tA;
                    if (tf.g < 0.999) clip(tf.g < 0.001 ? -1.0 : tf.g - dith - 1e-5);
                    float outF = mode > 3.5 && eyeDist > tA && _PSXTileFadeOn.x > 0.5 ? tf.a : 0.0;
                    if (outF > 0.001) clip(outF > 0.999 ? -1.0 : dith - outF);
                }
                if (_PSXIdOn > 0.5) return fixed4(_PSXIdCol.rgb, saturate(eyeDist / 2000.0));

                float3 N = normalize(i.wnrm);
                float expo = PSXExposureGain(), adapt = PSXAdaptGain();
                float3 L = normalize(_PSXLightDir.xyz);
                float2 cs = i.deck.zw;
                DrDeck k = DrMake(i.deck.xy, i.kind.x, max(i.kind.y, 1.0), i.kind.z);
                float storey = clamp(floor(i.plan.y), 0.0, k.levels - 1.0);
                float3 p0 = float3(i.plan.x, (i.plan.y - storey) * k.lh, i.plan.z);
                float3 d = float3(-(V.x * cs.x + V.z * cs.y), -V.y, V.x * cs.y - V.z * cs.x);
                float px = 2.0 / max(abs(UNITY_MATRIX_P[1][1]) * _ScreenParams.y, 1.0);
                float3 fogCol = PSXFogTone(PSXFogTowardSun(_PSXFogColor.rgb * PSXFarHazeRing(PSXFogRing(-V, _PSXSkyRotation), -V, i.fog, 0), V));
                float3 skyA = lerp(_PSXAmbient.rgb, _PSXSkyAmbient.rgb, 0.35);
                float dark = saturate(_PSXNight * 1.35 - 0.05), tubes = max(dark, 0.80 * _PSXDeckDay);   // (a deck burns its tubes by day too, as the ones one drives into did; its roof's poles do not)
                float sunUp = saturate(L.y);
                float3 lf = float3(L.x * cs.x + L.z * cs.y, L.y, -L.x * cs.y + L.z * cs.x);   // the way to the sun, the deck's frame
                float3 col, glow = 0.0;
                float3 dpx = ddx(i.plan) * float3(1.0, k.lh, 1.0), dpy = ddy(i.plan) * float3(1.0, k.lh, 1.0);

                // (cityfix-1231, slide 17) below the lowest floor there is no room: solid wall. An entrance whose street lies lower than the deck
                // showed what the trace made of a place under its own floor - gray smears, and above them parked cars with nothing under them.
                float kw = i.kind.w < 0.5 && p0.y < 0.0 && _PSXDeckRoom > 0.5 ? 7.0 : i.kind.w;

                [branch] if (kw > 3.5)
                {
                    // A DRIVABLE DECK'S INSIDE (CityMeshes.DeckInside.cs): real faces. 4 floor, 5 ceiling, 6 column, 7 wall, 8 tube, 9 metal, 10 hazard bar, 12 floor with its sheet
                    float w = px * eyeDist / max(abs(dot(N, V)), 0.05);
                    float3 nf = float3(N.x * cs.x + N.z * cs.y, N.y, -N.x * cs.y + N.z * cs.x);
                    float3 q = float3(p0.x, clamp(p0.y, 0.02, k.hc - 0.02), p0.z), alb;
                    float key = storey * 7.0 + k.seed * 613.0, x0 = 0.8 - k.h.x, shine = 0.0;
                    bool side = abs(nf.x) > 0.5;
                    if (kw > 11.5 && _DrFloorOn > 0.5) alb = DrFloorReal(k, _DrFloor, q, dpx.xz, dpy.xz, storey, shine);
                    else if (kw < 4.5 || kw > 11.5) alb = DrAlbFloor(k, _DrTex, q, w, key, x0);
                    else if (kw < 5.5) alb = float3(0.38, 0.375, 0.36) * lerp(1.0, side ? DrLumG(_DrTex, p0.zy, 3.0, float4(0, 1, 0, 0), dpx.zy, dpy.zy) : DrLumG(_DrTex, p0.xz, 3.0, float4(0, 1, 0, 0), dpx.xz, dpy.xz), 0.5);
                    else if (kw < 6.5) alb = DrColumnPaint(side ? DrLumG(_DrTex, p0.zy, 2.0, float4(0, 0, 0, 1), dpx.zy, dpy.zy) : DrLumG(_DrTex, p0.xy, 2.0, float4(0, 0, 0, 1), dpx.xy, dpy.xy), p0, w);
                    else if (kw < 7.5) alb = float3(0.36, 0.355, 0.34) * (side ? DrLumG(_DrTex, p0.zy, 3.0, float4(1, 0, 0, 0), dpx.zy, dpy.zy) : DrLumG(_DrTex, p0.xy, 3.0, float4(1, 0, 0, 0), dpx.xy, dpy.xy));
                    else if (kw < 8.5) alb = float3(0.62, 0.62, 0.60);
                    else if (kw < 9.5) alb = float3(0.20, 0.205, 0.21) * DrLum(_DrTex, p0.xz + p0.yy, 3.0, float4(1, 0, 0, 0), w);
                    else if (kw > 10.5) alb = float3(0.36, 0.355, 0.34) * DrLum(_DrTex, p0.xz + p0.yy, 3.0, float4(1, 0, 0, 0), w);
                    else alb = lerp(float3(0.58, 0.37, 0.035), float3(0.02, 0.02, 0.02), smoothstep(0.25 - w, 0.25 + w, abs(frac((p0.x + p0.z + p0.y) / 0.8) - 0.5)));
                    float3 light, spec = 0.0;
                    [branch] if (storey > k.levels - 1.5)
                    {
                        // the open top: the sky, the sun, its poles' lamps
                        alb *= lerp(1.0, 0.62, _PSXWetness);
                        if (N.y > 0.7) alb = lerp(alb, float3(0.80, 0.82, 0.86), saturate(_PSXSnowCover) * 0.85);
                        light = lerp(_PSXAmbient.rgb, _PSXSkyAmbient.rgb, saturate(N.y * 0.5 + 0.5)) * 0.95 + PSXLamps(i.wpos, N);
                        float nl = dot(N, L);
                        if (nl > 0.0) light += _PSXLightColor.rgb * (nl * PSXSunShadow(i.wpos, N, eyeDist, 0.0));
                    }
                    else
                    {
                        // under a slab: the day by the openings, a low sun's patches, the storey's own tubes (they burn by day too, seen only where it is dim)
                        float on = i.kind.w > 3.5 ? max(tubes, 0.80) : tubes;
                        float2 day = DrDay(k, q, nf);
                        light = skyA * day.x + _PSXLightColor.rgb * (sunUp * day.y);
                        float nl = dot(nf, lf);
                        [branch] if (nl > 0.0 && lf.y > 0.02 && lf.y < 0.80)
                        {
                            float in_ = DrSun(k, q, lf, 1.0);
                            if (in_ > 0.01) light += _PSXLightColor.rgb * (nl * in_);
                        }
                        light += DR_TUBE_COL * (DR_TUBE_LIGHT * on * DrTubeLight(k, q, nf, storey));
                        if (kw > 7.5 && kw < 8.5) glow = DR_TUBE_COL * (DR_TUBE_GLOW * on);
                        if (shine > 0.0) spec = DR_TUBE_COL * (DR_TUBE_SPEC * on * DrTubeShine(k, q, nf, d, storey, shine));
                    }
                    light += PSXHeadlights(i.wpos, N);
                    col = PSXTone((alb * _Color.rgb * light + spec) * expo);
                }
                else if (kw > 2.5)
                {
                    // a lamp's lens over the open top
                    col = 0.10 * skyA * expo;
                    glow = DR_POLE_COL * (1.1 * dark);
                    col = PSXTone(col);
                }
                else if (kw > 0.5)
                {
                    // THE OPEN TOP, and the faces inside the entrance: a surface like any other
                    float w = px * eyeDist / max(abs(dot(N, V)), 0.05);
                    bool top = kw < 1.5, soffit = N.y < -0.5;
                    float l = DrLum(_DrTex, i.plan.xz, 3.0, soffit ? float4(0, 1, 0, 0) : float4(0, 0, 1, 0), w);
                    float3 alb = soffit ? float3(0.38, 0.375, 0.36) : top ? float3(0.300, 0.293, 0.278) : float3(0.235, 0.230, 0.220);
                    // the weather's broad stains, the tees' joints
                    float big = DrLum(_DrTex, i.plan.xz + 7.7, 23.0, float4(0, 0, 1, 0), w);
                    alb *= lerp(1.0, l, soffit ? 0.45 : 0.85) * lerp(1.0, big, top ? 0.55 : 0.25);
                    if (top && k.tees > 0.5)
                    {
                        float j = abs(frac(i.plan.x / (2.0 * DR_TEE_PITCH) + 0.5) - 0.5) * 2.0 * DR_TEE_PITCH;
                        alb *= 1.0 - 0.30 * saturate((0.03 - j) / max(w, 0.004) + 0.5) * min(1.0, 0.06 / max(w, 0.004));
                    }
                    if (top) alb = lerp(alb, float3(0.60, 0.60, 0.57), DrStalls(k, i.plan.xz, w) * 0.8);
                    alb *= lerp(1.0, 0.62, _PSXWetness * (top ? 1.0 : 0.3));
                    if (top) alb = lerp(alb, float3(0.80, 0.82, 0.86), saturate(_PSXSnowCover) * 0.85);
                    float3 light;
                    if (top)
                    {
                        float sun = PSXSunShadow(i.wpos, N, eyeDist, 0.0);
                        light = _PSXSkyAmbient.rgb * 0.92 + _PSXLightColor.rgb * (saturate(dot(N, L)) * sun);
                        // its own poles (CityMeshes.DeckFronts.cs stands them): every third bay, on the module's line nearest the middle
                        float zp = (floor(k.nm * 0.5 + 0.01) - k.nm * 0.5) * k.mod, xb = 3.0 * k.bay;
                        float2 q = float2((frac(i.plan.x / xb) - 0.5) * xb, i.plan.z - zp);
                        light += DR_POLE_COL * (DR_POLE_LIGHT * dark / (1.0 + dot(q, q) * 0.012) + 0.02 * dark);
                    }
                    else
                    {
                        float3 q = float3(p0.x, clamp(p0.y, 0.05, k.hc - 0.05), p0.z);
                        float2 day = DrDay(k, q, float3(0, soffit ? -1 : 1, 0));
                        light = skyA * day.x + _PSXLightColor.rgb * (sunUp * day.y * _PSXDeckDay) + DR_TUBE_COL * (DR_TUBE_LIGHT * tubes * DrTubeLight(k, q, float3(0, soffit ? -1 : 1, 0), storey));
                    }
                    light += PSXHeadlights(i.wpos, N);
                    col = PSXTone(alb * _Color.rgb * light * expo);
                }
                else
                {
                    // THE ROOM: its mean far out, and all there is on a phone
                    float hy = saturate(p0.y / k.lh);
                    float3 mean = (skyA * lerp(0.050, 0.140, _PSXDeckDay) + _PSXLightColor.rgb * (0.070 * sunUp * _PSXDeckDay)) * (0.55 + 0.9 * hy) + DR_TUBE_COL * (0.142 * DR_TUBE_LIGHT * tubes * (0.6 + 0.8 * hy));
                    float farK = _PSXDeckRoom > 0.5 ? smoothstep(DR_FLAT_NEAR, DR_FLAT_FAR, eyeDist) : 1.0;
                    col = PSXTone(mean * _Color.rgb * expo);
                    [branch] if (farK < 0.999)
                    {
                        DrHit r = DrTrace(k, _DrTex, p0, d, storey, px, eyeDist, eyeDist < DR_FINE_NEAR ? 1.0 : 0.0);
                        // the day through the openings; the street's sunlight thrown back up at the ceilings
                        float2 day = DrDay(k, r.p, r.n);
                        float3 light = skyA * day.x + _PSXLightColor.rgb * (sunUp * day.y);
                        // a low sun's own patch: the way from this place towards it leaves the deck through an opening
                        float ndl = dot(r.n, lf);
                        [branch] if (ndl > 0.0 && lf.y > 0.02 && lf.y < 0.80)
                        {
                            float in_ = DrSun(k, r.p, lf, 0.0);
                            if (in_ > 0.01) light += _PSXLightColor.rgb * (ndl * in_ * PSXSunShadow(i.wpos + N * 1.4, N, eyeDist, 0.0));
                        }
                        light += DR_TUBE_COL * (DR_TUBE_LIGHT * tubes * DrTubeLight(k, r.p, r.n, storey));
                        // the player's beams reach the floor at the street
                        [branch] if (storey < 0.5 && eyeDist < 60.0)
                        {
                            float3 wn = float3(r.n.x * cs.x - r.n.z * cs.y, r.n.y, r.n.x * cs.y + r.n.z * cs.x);
                            light += PSXHeadlights(i.wpos - V * r.t, wn);
                        }
                        float3 c = PSXTone(r.alb * _Color.rgb * light * expo);
                        c = lerp(c, fogCol * 0.90, r.sky * 0.92);
                        // the parked cars before all that, in the light where they stand (their pictures hold what the tubes overhead do to a roof and a side)
                        [branch] if (r.car.a > 0.004)
                        {
                            float3 up = float3(0.0, 1.0, 0.0);
                            float2 cd = DrDay(k, r.carAt, up);
                            float3 cl = skyA * (cd.x * 0.95) + _PSXLightColor.rgb * (sunUp * cd.y);
                            [branch] if (lf.y > 0.02 && lf.y < 0.80) cl += _PSXLightColor.rgb * (0.55 * DrSun(k, r.carAt, lf, 0.0) * PSXSunShadow(i.wpos + N * 1.4, N, eyeDist, 0.0));
                            cl += DR_TUBE_COL * (DR_TUBE_LIGHT * tubes * DrTubeLight(k, r.carAt, up, storey));
                            [branch] if (storey < 0.5 && eyeDist < 60.0) cl += PSXHeadlights(i.wpos - V * length(r.carAt - p0), V);
                            c = lerp(c, PSXTone(r.car.rgb / max(r.car.a, 0.004) * _Color.rgb * cl * expo), r.car.a);
                        }
                        col = lerp(c, col, farK);
                        glow = DR_TUBE_COL * (DR_TUBE_GLOW * r.glow * tubes * (1.0 - farK) * (1.0 - r.car.a));
                    }
                }
                col = lerp(col, fogCol, i.fog);
                float3 add = glow * ((1.0 - 0.6 * i.fog) * adapt);
                col += add;
                return fixed4(col, _PSXEmitWrite > 0.5 ? PSXEmitShare(add, col) * 0.25 : 1.0);
            }
            ENDCG
        }
        // ONE PICTURE OF A PARKED CAR for the sheet _PSXDeckCars (DeckCars.cs asks for this pass by its number, once, when a city loads; no
        // camera ever draws it: the LightMode is nobody's). Flat from the side it is seen from, in the light of tubes overhead.
        Pass
        {
            Name "DeckCar"
            Tags { "LightMode"="PSXDeckCarPicture" }
            Cull Off
            ZWrite On
            ZTest LEqual
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "UnityCG.cginc"
            #include "PSXTexDecode.cginc"
            sampler2D _DeckCarSkin;
            float4 _DeckCarTint;      // rgb, w how the skin's texels are stored (PSXTexDecode.cs)
            float4 _DeckCarCell;      // column, row, columns, rows
            float4 _DeckCarSize;      // the cell's width and height, metres; its middle's height; the angle, radians

            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 p : TEXCOORD1; float3 n : TEXCOORD2; float2 cell : TEXCOORD3; };

            v2f vert (appdata_base v)
            {
                v2f o;
                float3 p = mul(unity_ObjectToWorld, v.vertex).xyz, q = p - float3(0.0, _DeckCarSize.z, 0.0);   // (the car stands at the origin, nose to +z)
                float sn, cs; sincos(_DeckCarSize.w, sn, cs);
                float3 e = float3(sn * 0.9962, 0.0872, cs * 0.9962), u = float3(-sn * 0.0872, 0.9962, -cs * 0.0872);
                o.cell = float2(dot(q.xz, float2(-cs, sn)) / _DeckCarSize.x, dot(q, u) / _DeckCarSize.y) + 0.5;
                float2 at = (o.cell + _DeckCarCell.xy) / _DeckCarCell.zw * 2.0 - 1.0;
                float z = saturate(0.5 - dot(q, e) / 16.0);
                #if UNITY_UV_STARTS_AT_TOP
                at.y = -at.y;
                #endif
                #if UNITY_REVERSED_Z
                z = 1.0 - z;
                #endif
                o.pos = float4(at, z, 1.0); o.uv = v.texcoord.xy; o.p = p; o.n = UnityObjectToWorldNormal(v.normal);
                return o;
            }

            float4 frag (v2f i) : SV_Target
            {
                clip(0.496 - abs(i.cell - 0.5));
                float sn, cs; sincos(_DeckCarSize.w, sn, cs);
                float3 e = float3(sn * 0.9962, 0.0872, cs * 0.9962), n = normalize(i.n); n *= dot(n, e) < 0.0 ? -1.0 : 1.0;
                float3 alb = PSXTexDecode(tex2D(_DeckCarSkin, i.uv).rgb, _DeckCarTint.w) * _DeckCarTint.rgb;
                float l = lerp(0.42, 1.0, saturate(n.y * 0.62 + 0.38)) * lerp(0.40, 1.0, saturate(i.p.y / 0.55));
                float3 g = normalize(e + float3(0.0, 1.0, 0.0)); float gl = saturate(dot(n, g)); gl *= gl; gl *= gl; gl *= gl; gl *= gl;
                return float4(alb * l + gl * 0.10, 1.0);
            }
            ENDCG
        }
    }
}
