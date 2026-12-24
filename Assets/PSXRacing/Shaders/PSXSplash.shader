// THE WATER A CAR THROWS (water5-1223). One mesh per wet car, one draw call: every patch in it is a piece of a thin sheet
// of water that left the tyre (or the nose) along one edge and flies from there. The mesh holds where and when each edge left
// and how fast; this shader flies it (drag, gravity), so the CPU writes a patch once and never touches it again.
//
// WHY NOT PARTICLE CARDS. The second look (1c54c9d7) was judged "cotton balls: round, equally sized, opaque white,
// standing apart". A puff starts somewhere near the wheel and is the same from every side; water off a tyre is a fan that hangs
// together from the tread to its torn outer edge. So a patch's v runs along the flight, from the slow water that stays at
// the tread (f 0) to the fast water at the edge (f 1), and all patches of a wheel together are the fan.
//
// Water is gone where it lands: a sheet draws in to the part of it that is still in the air.
//
// Reached by Resources/Water/WaterSplash.mat, so a player build carries it.
Shader "PSX/Splash"
{
    Properties
    {
        // red, green: which way the water leans; blue: how thick; alpha: cover. Made at run time (WaterSplash.cs)
        _MainTex ("Streaks (runtime)", 2D) = "black" {}
        // (named here so that Unity's batcher leaves this shader alone: tools/srpbatch.py; WaterSplash.cs sets it on the renderer)
        [HideInInspector] _SplashNow ("Clock (WaterSplash.cs)", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            // (premultiplied; the target's alpha - the emitter mask - is never touched)
            Blend One OneMinusSrcAlpha, Zero One
            ZWrite Off
            ZTest LEqual
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "PSXHeadlights.cginc"
            #include "PSXLamps.cginc"
            #include "PSXTone.cginc"
            #include "PSXOwnCarClip.cginc"

            #define SPLASH_WHITE    float3(0.90, 0.925, 0.94)
            #define SPLASH_LAMP     0.75
            #define SPLASH_LAMP_CAP 0.22     // (a tail lamp a metre away tints the water, it does not set it on fire)
            #define SPLASH_NEAR_M   0.8      // gone this near the lens, whole 1.8 m further
            #define SPLASH_LAND_M   0.02     // (water this far under the surface is not drawn any more)

            sampler2D _MainTex;
            float _SplashNow;                // the splash's own clock (s): it stands while the game does
            float4 _PSXLightDir, _PSXLightColor, _PSXAmbient, _PSXSkyAmbient;
            float _PSXFogNear, _PSXFogFar, _PSXFogCurve, _PSXSnap;

            struct appdata
            {
                float3 vertex : POSITION;    // where this edge left, on the water
                float  t0 : TEXCOORD0;       // when
                float4 v0 : TEXCOORD1;       // xyz: the speed of its slowest water; w: f, the share of the way to the fastest
                float4 v1 : TEXCOORD2;       // xyz: what the fastest has on top; w: u, across the patch
                float4 m  : TEXCOORD3;       // x: tile 0..3, y: life (s), z: opacity, w: drag (1/s); under 0: foam lying on the water
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 wpos : TEXCOORD1;
                float4 d : TEXCOORD2;        // x: how whole it is where it meets the water (0 none, 1 whole), y: f, z: share of its life, w: opacity
                float3 lamps : TEXCOORD3;
            };

            v2f vert (appdata v)
            {
                v2f o = (v2f)0;
                float age = _SplashNow - v.t0, f = v.v0.w;
                // Not yet left, or over: all six points of the edge stand in one place, on the water, with nothing in them. (Never thrown
                // outside the picture: the two edges of a sheet do not end in the very same frame, and the sheet between one that is
                // thrown out and one that is not is a pale triangle across the whole screen.)
                bool none = age < 0.0 || age >= v.m.y || v.m.z <= 0.0;
                float s = saturate(age / max(v.m.y, 0.01)), whole = 1.0, pull = 0.04;
                float3 p = v.vertex;
                if (none) { }
                else if (v.m.w < 0.0)
                {
                    p += v.v1.xyz * (0.62 + 0.30 * saturate(age * 1.6) + 0.25 * s) + v.v0.xyz * age;
                    p.y += 0.03; pull = 0.10;
                }
                else
                {
                    float D = (1.0 - exp(-v.m.w * age)) / max(v.m.w, 0.01);
                    // (what has landed is not drawn: the patch draws in to the part still in the air)
                    if (age > 0.02) f = max(f, saturate(((4.905 * age * age - SPLASH_LAND_M) / D - v.v0.y) / max(v.v1.y, 0.05)));
                    float3 q = (v.v0.xyz + v.v1.xyz * f) * D;
                    float h = q.y - 4.905 * age * age;
                    // (a skin is whole where it leaves the tyre; its foot frays, a few centimetres high, once that has gone on. The
                    // loose sheets fray at once: no tyre hides the straight edge they begin with)
                    whole = h / (0.30 * age + 0.004) + (v.m.x < 0.5 ? saturate(1.0 - age * 16.0) : 0.0);
                    p += float3(q.x, max(h, 0.015), q.z);
                }
                float3 wpos = mul(unity_ObjectToWorld, float4(p, 1.0)).xyz;
                float3 eye = _WorldSpaceCameraPos - wpos;
                float dist = max(length(eye), 0.01);
                // (a little toward the lens, on the same pixel: a ripple a few centimetres high does not cut it)
                float4 clipPos = mul(UNITY_MATRIX_VP, float4(wpos + eye * min(pull / dist, 0.2), 1.0));
                if (_PSXSnap > 0.5 && clipPos.w > 0.0)
                {
                    float2 grid = _ScreenParams.xy * 0.5;
                    clipPos.xy = floor(clipPos.xy / clipPos.w * grid + 0.5) / grid * clipPos.w;
                }
                o.pos = clipPos; o.wpos = wpos;
                float2 tile = float2(fmod(v.m.x, 2.0), floor(v.m.x * 0.5));
                o.uv = (tile + float2(v.v1.w, f) * 0.984 + 0.008) * 0.5;
                float fogT = saturate((dist - _PSXFogNear) / max(_PSXFogFar - _PSXFogNear, 1.0));
                float seen = (1.0 - pow(fogT, max(_PSXFogCurve, 1.0))) * saturate((dist - SPLASH_NEAR_M) / 1.8);
                o.d = float4(whole, v.m.w < 0.0 ? -1.0 : f, s, none ? 0.0 : v.m.z * seen);
                float3 lamps = (PSXLampsAt(wpos) + PSXHeadlightsAt(wpos)) * SPLASH_LAMP;
                o.lamps = lamps / (1.0 + max(lamps.r, max(lamps.g, lamps.b)) / SPLASH_LAMP_CAP);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                PSXOwnCarClip(i.wpos);
                float3 px = ddx(i.wpos), py = ddy(i.wpos); float2 ux = ddx(i.uv), uy = ddy(i.uv);
                float4 t = tex2D(_MainTex, i.uv);
                bool lies = i.d.y < -0.5; float f = max(i.d.y, 0.0), s = i.d.z;
                // it does not fade as a whole: thin places open first, then strands are left, then drops
                float left = lies ? 1.0 - 0.85 * s * s : 1.0 - 0.30 * f - 0.50 * s * s;
                clip(t.a + left - 1.003);                                    // (most of a sheet is air: gone before any light is worked out)
                float cover = saturate((t.a + left - 1.0) * 1.55) * i.d.w * (lies ? 1.0 - s : lerp(1.0, 0.55, f));
                cover *= smoothstep(0.0, 1.0, i.d.x);
                float3 V = normalize(_WorldSpaceCameraPos - i.wpos);
                // (a sheet seen along its own plane would draw as a bundle of straight whiskers: the others of the fan stand for it)
                if (!lies) cover *= smoothstep(0.05, 0.34, abs(dot(normalize(cross(px, py) + 1e-9), V)));
                clip(cover - 0.004);
                float turned = ux.x * uy.y - uy.x * ux.y < 0.0 ? -1.0 : 1.0;
                float3 T = normalize((px * uy.y - py * ux.y) * turned + 1e-7), B = normalize((py * ux.x - px * uy.x) * turned + 1e-7);
                float2 l = t.rg * 2.0 - 1.0;
                float3 n = normalize(lies ? float3(l.x, 1.6, l.y) : T * l.x + B * l.y + V * 0.75 + float3(0.0, 0.35, 0.0));
                float3 L = _PSXLightDir.xyz;
                float sun = saturate(dot(n, L) * 0.55 + 0.45) + 0.55 * pow(saturate(-dot(V, L)), 8.0) * (1.0 - t.b);   // (thin water against the sun glows)
                float3 sky = lerp(_PSXAmbient.rgb * 0.75, _PSXSkyAmbient.rgb, n.y * 0.5 + 0.5);
                float3 lit = (_PSXLightColor.rgb * sun * 0.85 + sky) * lerp(1.0, 0.88, t.b) * PSXExposureGain() + i.lamps;
                return float4(PSXTone(SPLASH_WHITE * lit) * cover, cover);
            }
            ENDCG
        }
    }
}
