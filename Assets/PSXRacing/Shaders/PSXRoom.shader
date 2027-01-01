// A ROOM WITH ITS OWN LIGHT (envpacks-1224): the showroom, the service garage and the underground garage.
//
// Every other interior of the game is PSX/Lit with no hour applied: one sun and one ambient for the whole room, so a corner is as
// bright as the middle and a lamp lights nothing. These rooms carry TWO BAKED LIGHTS, worked out once by the room builder
// (Editor/EnvRoomBuilder.cs) and stored in the second uv set:
//   _LMDay    what a white sky outside the windows and doors puts on every surface, bounces included;
//   _LMLamp   what the room's own lamps put there.
// The hour only weighs them (_RoomDay, _RoomLamp: EnvRoom.cs), so one room has every time of day, for two texture reads.
// Both are stored as sqrt(light / range), 8 bits a channel: the same picture on a PC and on a phone.
//
// THE SUN: a room keeps up to four window openings on one wall plane as plain rectangles (_RoomWin); a pixel is in the sun when the line
// from it to the sun leaves through one of them. No shadow map, no bake: the patch walks over the floor with the hour.
//
// THE MIRROR: the floor (_MirrorK over 0) shows the car and the room upside down from a picture a second camera takes under the
// floor (EnvRoom.cs), blurred by the surface and held back by Fresnel. Everything else mirrors the room's panorama
// (_PSXEnvPano, the same one the car paint reads), looked up from where the pixel stands (box projection).
//
// With no baked light (_LMOn 0: the module sheets) it is lit as the rest of the game is: the globals PSXGlobals pushes.
Shader "PSX/Room"
{
    Properties
    {
        _MainTex ("Colour", 2D) = "white" {}
        [HideInInspector] _MainTexRaw ("16-bit texel decode (set at runtime by PSXTexDecode.cs)", Float) = 0
        _Color ("Tint", Color) = (1,1,1,1)
        _BumpMap ("Normal", 2D) = "bump" {}
        _BumpScale ("Normal strength", Range(0,2)) = 1
        _MetalTex ("Metal (R), smoothness (A)", 2D) = "black" {}
        _MetalOn ("Read the metal map", Float) = 0
        _Metallic ("Metal without a map", Range(0,1)) = 0
        _Gloss ("Smoothness (scale of the map's)", Range(0,1)) = 0.35
        _AOTex ("Ambient occlusion", 2D) = "white" {}
        _EmitTex ("Lit part", 2D) = "white" {}
        _EmitColor ("Light it gives off (0 = none), weighed with the lamps (w 2: only after dark)", Vector) = (0,0,0,0)
        _EmitDown ("Only its underside glows (a lamp's housing does not)", Range(0,1)) = 0
        _Fill ("Least light: what a recess gets back from the room", Range(0,1)) = 0
        _Cutoff ("Cut out under this alpha (0 = solid)", Range(0,1)) = 0
        _WearTex ("A floor's wear over the whole room: colour, polish left (A)", 2D) = "white" {}
        _WearMap ("Its place in the room: x0, z0, 1 / width, 1 / depth (0 = none)", Vector) = (0,0,0,0)
        _LMDay ("Baked daylight", 2D) = "black" {}
        _LMLamp ("Baked lamps", 2D) = "black" {}
        _LMRange ("x day range, y lamp range", Vector) = (1,1,0,0)
        _LMOn ("Baked light present", Float) = 0
        _MirrorK ("Floor mirror (0 none)", Range(0,1)) = 0
        _MirrorBlur ("Floor mirror blur, mips", Range(0,6)) = 1.5
        _Outside ("Ground outside: only the bake sees it (PSX/RoomSky draws it)", Range(0,1)) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
    }
    // ==== THE MATERIAL'S OWN BUFFER (SRP batcher; tools/srpbatch.py checks and writes it) ====
    CGINCLUDE
    #define PSX_BLOCK_MAINTEXRAW 1   // PSXTexDecode.cginc declares it for a shader with no block
    CBUFFER_START(UnityPerMaterial)
        float4 _MainTex_ST;
        fixed4 _Color;
        float4 _EmitColor;
        float4 _LMRange;
        float4 _WearMap;
        float _BumpScale;
        float _EmitDown;
        float _Fill;
        float _MetalOn;
        float _Metallic;
        float _Gloss;
        float _Cutoff;
        float _LMOn;
        float _MirrorK;
        float _MirrorBlur;
        float _Outside;
        float _MainTexRaw;
    CBUFFER_END
    ENDCG
    // ==== END OF THE MATERIAL'S OWN BUFFER ====
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Cull [_Cull]
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "PSXTexDecode.cginc"
            #include "PSXTone.cginc"

            sampler2D _MainTex, _BumpMap, _MetalTex, _AOTex, _EmitTex, _LMDay, _LMLamp, _WearTex;

            float4 _PSXLightDir, _PSXLightColor, _PSXAmbient, _PSXSkyAmbient;
            sampler2D _PSXEnvPano;
            float _PSXEnvOn, _PSXEnvLodBias;

            // the room, pushed by EnvRoom.cs while it draws
            float4 _RoomDay, _RoomLamp;          // rgb weights of the two baked lights; _RoomLamp.a the lamps' own glow
            float4 _RoomBoxMin, _RoomBoxMax;     // the box its panorama is projected on (world), .w 1 = on
            float4 _RoomEye;                     // where the panorama was taken
            float4 _RoomSunDir, _RoomSunCol;     // toward the sun; colour, .w 1 = shines in
            float4 _RoomWinPlane;                // the windows' wall: xyz normal into the room, w distance
            float4 _RoomWinU;                    // its horizontal axis
            float4 _RoomWin0, _RoomWin1, _RoomWin2, _RoomWin3;   // openings: u0, y0, u1, y1 (metres)
            float4 _RoomWheel;                   // its wheels: half the track, front axle, rear axle (along the car), .w half a tire's width (0 = none)
            float4 _RoomCar, _RoomCarSize;       // the car on its spot: place, yaw; half its size, .w 1 = there
            float4 _RoomOutCol;                  // .w 1 = the lamps outside burn (EnvRoom.Outside)
            sampler2D _RoomMirror;
            float _RoomMirrorOn;
            float _RoomPanoGain;                 // the paint's panorama is held back (RoomPano.shader); the room's own polish is not
            float _RoomRaw;                      // the builder's: 1 the panoramas, light as it is, no shoulder; 2 the light alone

            struct appdata
            {
                float4 vertex : POSITION; float3 normal : NORMAL; float4 tangent : TANGENT;
                float2 uv : TEXCOORD0; float2 uv2 : TEXCOORD1;
            };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float4 uv : TEXCOORD0;      // xy colour, zw baked light
                float3 wpos : TEXCOORD1;
                float3 n : TEXCOORD2;
                float4 t : TEXCOORD3;
                float4 spos : TEXCOORD4;
                float2 at : TEXCOORD5;      // where in the room (its meshes are welded in the room's own space)
            };

            v2f vert (appdata v)
            {
                v2f o;
                o.wpos = mul(unity_ObjectToWorld, float4(v.vertex.xyz, 1.0)).xyz;
                o.pos = mul(UNITY_MATRIX_VP, float4(o.wpos, 1.0));
                o.uv = float4(TRANSFORM_TEX(v.uv, _MainTex), v.uv2);
                o.at = v.vertex.xz;
                o.n = UnityObjectToWorldNormal(v.normal);
                o.t = float4(UnityObjectToWorldDir(v.tangent.xyz), v.tangent.w * unity_WorldTransformParams.w);
                o.spos = ComputeScreenPos(o.pos);
                return o;
            }

            float3 Pano(float3 R, float lod)
            {
                float u = atan2(R.z, R.x) * (0.5 / UNITY_PI) + 0.5;
                float v = 0.5 + asin(clamp(R.y, -1.0, 1.0)) / UNITY_PI;
                return tex2Dlod(_PSXEnvPano, float4(u, v, 0, max(lod + _PSXEnvLodBias, 0.0))).rgb * max(_RoomPanoGain, 1.0);
            }

            // the panorama as seen from this pixel: along R to the room's box, then back to the eye it was taken from
            float3 RoomRay(float3 p, float3 R)
            {
                float3 inv = 1.0 / (abs(R) > 1e-4 ? R : 1e-4);
                float3 far = max((_RoomBoxMax.xyz - p) * inv, (_RoomBoxMin.xyz - p) * inv);
                float t = max(min(far.x, min(far.y, far.z)), 0.0);
                return lerp(R, normalize(p + R * t - _RoomEye.xyz), _RoomBoxMin.w);
            }

            float InWin(float4 w, float2 q, float soft)
            {
                float2 a = smoothstep(w.xy - soft, w.xy + soft, q) * (1.0 - smoothstep(w.zw - soft, w.zw + soft, q));
                return a.x * a.y * step(w.x + 1e-3, w.z);
            }

            // the car's own shadow in that sun: how much of a box the ray to the sun goes through (the body, then the cabin on it)
            float Through(float3 o, float3 d, float3 lo, float3 hi)
            {
                float3 inv = 1.0 / (abs(d) > 1e-4 ? d : 1e-4);
                float3 a = (lo - o) * inv, b = (hi - o) * inv;
                float3 n = min(a, b), f = max(a, b);
                return max(min(f.x, min(f.y, f.z)) - max(max(n.x, max(n.y, n.z)), 0.0), 0.0);
            }
            // how far the car is off the floor, on stands or on the lift (EnvRoom.Push)
            float CarUp() { return max(_RoomCarSize.w - 1.0, 0.0); }
            float CarShade(float3 p, float3 L)
            {
                if (_RoomCarSize.w < 0.5) return 1.0;
                float s, c; sincos(_RoomCar.w, s, c);
                float3 q = p - _RoomCar.xyz;
                q = float3(q.x * c - q.z * s, q.y - CarUp(), q.x * s + q.z * c);
                float3 d = float3(L.x * c - L.z * s, L.y, L.x * s + L.z * c), h = _RoomCarSize.xyz;
                float t = Through(q, d, float3(-h.x * 0.94, h.y * 0.22, -h.z * 0.97), float3(h.x * 0.94, h.y * 1.18, h.z * 0.97))
                        + Through(q, d, float3(-h.x * 0.76, h.y * 1.1, -h.z * 0.62), float3(h.x * 0.76, h.y * 1.96, h.z * 0.28));
                return 1.0 - smoothstep(0.0, 0.35, t);
            }

            // WHAT THE CAR KEEPS FROM THE FLOOR (no bake knows the car): under it the body is a lid a hand and a half over the
            // floor, beside it a wall as high as its flank. Both are the plain view factors of an endless edge, 0.5 (1 - d / |d, h|),
            // over the distance d from the body's own rounded footprint, so the shade is black under the sills, soft past them and
            // gone a car's height away. A car that is up is a lid that much higher, and a wall that begins there.
            float CarOver(float3 p, float3 N)
            {
                if (_RoomCarSize.w < 0.5) return 1.0;
                float s, c; sincos(_RoomCar.w, s, c);
                float3 q = p - _RoomCar.xyz;
                float2 f = abs(float2(q.x * c - q.z * s, q.x * s + q.z * c)) - _RoomCarSize.xz * float2(0.93, 0.955) + 0.34;
                float d = length(max(f, 0.0)) + min(max(f.x, f.y), 0.0) - 0.34;
                float up = CarUp(), gap = 0.17 + up;
                float lid = 0.5 - 0.5 * d / sqrt(d * d + gap * gap);
                float h = _RoomCarSize.y * 1.5 + up, o = max(d, 0.0);
                float flank = 0.34 * ((up > 0.0 ? o / sqrt(o * o + up * up) : 1.0) - o / sqrt(o * o + h * h));
                float dark = 1.0 - (1.0 - lid) * (1.0 - flank);
                if (_RoomWheel.w > 0.0)
                {
                    // where a tire stands: the gap under its round side closes to nothing, a dark line that is gone a hand away
                    float2 a = float2(q.x * c - q.z * s, q.x * s + q.z * c);
                    float2 g = abs(float2(abs(a.x) - _RoomWheel.x, min(abs(a.y - _RoomWheel.y), abs(a.y - _RoomWheel.z)))) - float2(_RoomWheel.w, 0.09);
                    float t = length(max(g, 0.0)) + min(max(g.x, g.y), 0.0) - 0.02;
                    dark = 1.0 - (1.0 - dark) * (1.0 - 0.92 * saturate(0.5 - 0.5 * t / sqrt(t * t + 0.035 * 0.035)));
                }
                return 1.0 - dark * saturate(N.y * 1.4 - 0.4) * saturate(1.0 - max(q.y, 0.0) * 4.0);
            }

            // how far the mirrored line of sight goes from the floor: to the car if it meets it, else to the room's walls
            float MirrorWay(float3 p, float3 R)
            {
                float3 inv = 1.0 / (abs(R) > 1e-4 ? R : 1e-4);
                float3 a = max((_RoomBoxMax.xyz - p) * inv, (_RoomBoxMin.xyz - p) * inv);
                float t = clamp(min(a.x, min(a.y, a.z)), 0.02, 30.0);
                if (_RoomCarSize.w < 0.5) return t;
                float s, c; sincos(_RoomCar.w, s, c);
                float3 q = p - _RoomCar.xyz, d = float3(R.x * c - R.z * s, R.y, R.x * s + R.z * c), h = _RoomCarSize.xyz;
                q = float3(q.x * c - q.z * s, q.y - CarUp(), q.x * s + q.z * c);
                inv = 1.0 / (abs(d) > 1e-4 ? d : 1e-4);
                float3 lo = float3(-h.x, 0.0, -h.z), hi = float3(h.x, h.y * 1.7, h.z), n = min((lo - q) * inv, (hi - q) * inv), f = max((lo - q) * inv, (hi - q) * inv);
                float in0 = max(max(n.x, max(n.y, n.z)), 0.02), out0 = min(f.x, min(f.y, f.z));
                return out0 > in0 ? min(in0, t) : t;
            }

            float SunIn(float3 p, float3 N)
            {
                if (_RoomSunCol.w < 0.5) return 0.0;
                float3 L = _RoomSunDir.xyz;
                float ln = dot(L, _RoomWinPlane.xyz);
                if (ln > -1e-3) return 0.0;                       // the sun stands behind another wall
                float t = -(dot(p, _RoomWinPlane.xyz) - _RoomWinPlane.w) / ln;
                if (t < 0.0) return 0.0;
                float3 q = p + L * t;
                float2 w = float2(dot(q, _RoomWinU.xyz), q.y);
                float soft = 0.03 + t * 0.02;                     // the sun is half a degree wide, the bright sky round it a good deal more
                float s = InWin(_RoomWin0, w, soft) + InWin(_RoomWin1, w, soft) + InWin(_RoomWin2, w, soft) + InWin(_RoomWin3, w, soft);
                return saturate(s) * saturate(dot(N, L)) * CarShade(p, L);
            }

            // the shoulder of PSXTone, always on in here: a lamp's own patch of ceiling must not clip flat
            float3 Shoulder(float3 c)
            {
                float peak = max(c.r, max(c.g, c.b));
                if (peak < PSX_TONE_START) return c;
                const float d = 1.0 - PSX_TONE_START;
                float np = 1.0 - d * d / (peak + d - PSX_TONE_START);
                c *= np / peak;
                float g = 1.0 - 1.0 / (PSX_TONE_DESAT * (peak - np) + 1.0);
                return lerp(c, np.xxx, g);
            }

            float4 frag (v2f i, float face : VFACE) : SV_Target
            {
                float4 tex = PSXMainTex(_MainTex, i.uv.xy) * _Color;
                if (_Cutoff > 0.0) clip(tex.a - _Cutoff);
                float3 Ng = normalize(i.n) * (face < 0 ? -1.0 : 1.0);
                float3 T = normalize(i.t.xyz + 1e-5), B = cross(Ng, T) * i.t.w;
                float3 tn = UnpackNormal(tex2D(_BumpMap, i.uv.xy));
                tn.xy *= _BumpScale;
                float3 N = normalize(T * tn.x + B * tn.y + Ng * max(tn.z, 0.05));
                float4 mt = tex2D(_MetalTex, i.uv.xy);
                float metal = lerp(_Metallic, mt.r, _MetalOn), smooth = _Gloss * lerp(1.0, mt.a, _MetalOn);
                float ao = tex2D(_AOTex, i.uv.xy).g;
                if (_WearMap.z > 0.0)
                {
                    // tyre tracks, oil and saw joints: they lie once in the room, not once a tile
                    float4 wear = tex2D(_WearTex, (i.at - _WearMap.xy) * _WearMap.zw);
                    tex.rgb *= wear.rgb; smooth *= wear.a;
                }
                float3 V = normalize(_WorldSpaceCameraPos - i.wpos);
                float3 light, lampL = 0;
                if (_LMOn > 0.5)
                {
                    float3 d = tex2D(_LMDay, i.uv.zw).rgb, l = tex2D(_LMLamp, i.uv.zw).rgb;
                    lampL = l * l * _LMRange.y * _RoomLamp.rgb;
                    light = d * d * _LMRange.x * _RoomDay.rgb + lampL;
                    // the relief: a baked light has no direction, so the map leans it by how far the grain turns from the face
                    light *= lerp(1.0, saturate(0.35 + 0.65 * dot(N, Ng)) * (1.0 + 0.35 * dot(N - Ng, float3(0, 1, 0))), 0.9);
                    light += SunIn(i.wpos, N) * _RoomSunCol.rgb;
                }
                else
                {
                    float up = N.y;
                    light = lerp(_PSXAmbient.rgb, up > 0 ? _PSXSkyAmbient.rgb : _PSXAmbient.rgb * 0.7, abs(up))
                          + _PSXLightColor.rgb * saturate(dot(N, normalize(_PSXLightDir.xyz)));
                }
                if (_RoomRaw > 1.5) return float4(light, 1.0);
                // (nothing indoors is black while the lamps burn: full in a hole, gone where the baked light is well over it)
                float3 fill = _Fill * (_RoomLamp.rgb + 0.3 * _RoomDay.rgb);
                light += _LMOn * fill * fill / max(fill + light, 1e-4);
                light *= ao * CarOver(i.wpos, Ng);

                float3 albedo = tex.rgb * (1.0 - metal);
                float3 F0 = lerp(0.04, tex.rgb, metal);
                float nv = saturate(dot(N, V));
                float rough = 1.0 - smooth;
                float3 F = F0 + (max(smooth.xxx, F0) - F0) * pow(1.0 - nv, 5.0);
                float3 R = reflect(-V, N);
                float occ = saturate(dot(light, 0.6) + 0.15);       // a dark corner mirrors no bright room
                float3 spec = 0;
                if (_PSXEnvOn > 0.5) spec = Pano(RoomRay(i.wpos, R), rough * 7.0) * (_LMOn > 0.5 ? occ * ao : ao);
                else spec = light * 0.6;
                if (_MirrorK > 0.0 && _RoomMirrorOn > 0.5)
                {
                    // the camera under the floor sees everything the other way round: u is flipped back here
                    float2 suv = i.spos.xy / i.spos.w;
                    suv = float2(1.0 - suv.x, suv.y) + tn.xy * 0.03;
                    // a floor that is not quite smooth: sharp where a thing stands on it, softer the longer the way from the floor to the thing
                    float way = MirrorWay(i.wpos, R), off = length(_WorldSpaceCameraPos - i.wpos);
                    float wide = (exp2(_MirrorBlur) - 1.0) * 2.4 * way / (way + off), lod = log2(1.0 + wide);
                    float2 o = 0.5 * exp2(lod) * (_ScreenParams.zw - 1.0);
                    float4 m = 0.25 * (tex2Dlod(_RoomMirror, float4(suv + float2(o.x, o.y * 0.4), 0, lod)) + tex2Dlod(_RoomMirror, float4(suv + float2(-o.x * 0.4, o.y), 0, lod))
                                     + tex2Dlod(_RoomMirror, float4(suv + float2(-o.x, -o.y * 0.4), 0, lod)) + tex2Dlod(_RoomMirror, float4(suv + float2(o.x * 0.4, -o.y), 0, lod)));
                    spec = lerp(spec, m.rgb, _MirrorK * m.a);
                }
                float3 emit = _EmitColor.rgb * tex2D(_EmitTex, i.uv.xy).rgb * (_LMOn > 0.5 ? _RoomLamp.a : 1.0) * (_EmitColor.w > 1.5 ? step(0.5, _RoomOutCol.w) : 1.0);
                emit *= lerp(1.0, 0.03 + 0.97 * smoothstep(0.25, 0.75, -Ng.y), _EmitDown);
                float3 col = albedo * light + spec * F * (1.0 / (1.0 + rough * rough));
                if (_RoomRaw < 0.5) col = Shoulder(col);
                col += emit;
                float e = PSXEmitShare(emit, col);
                return float4(col, _PSXEmitWrite > 0.5 ? e : 1.0);
            }
            ENDCG
        }
        // depth for anything that reads it (the camera's depth picture, soft particles)
        Pass
        {
            Tags { "LightMode"="DepthOnly" }
            ZWrite On ColorMask 0 Cull [_Cull]
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert (appdata_base v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = TRANSFORM_TEX(v.texcoord, _MainTex); return o; }
            float4 frag (v2f i) : SV_Target { if (_Cutoff > 0.0) clip(tex2D(_MainTex, i.uv).a * _Color.a - _Cutoff); return 0; }
            ENDCG
        }
    }
    Fallback Off
}
