// (snowcar2-1222) THE FALLING FLAKES, AT THEIR REAL SIZE. SnowFall.cs; LAB row "flakes"; PSX_FLAKES=0: PSX/Decal's discs.
//
// THE CAUSE of the blurred squares: a flake was a billboard 10 cm wide wearing an 8 x 8 texture read by point. Metres off it was a dot;
// a metre or two from the lens it was a square of 8 x 8 blocks, 40 pixels across. A real flake is a clump of crystals 4 to 14 mm wide.
//
// Nothing here is a particle and nothing is moved by the processor. One fixed mesh holds a few thousand quads, each with a place in a box
// (0..1). The vertex stage lays that box round WHATEVER CAMERA DRAWS (a mirror gets its own), moves it by the wind and the fall
// (_SnowOff, wrapped so it never grows), and a flake that leaves on one side comes in on the other, where it is faded out: no pop, no edge,
// no camera to outrun it at speed. Four boxes (8, 16, 40, 80 m) hold the same number each: as many flakes on the
// picture near as far.
//
// SIZE. The quad is the flake's real size at its real distance. Smaller than a pixel it is drawn a pixel wide and as much fainter (its
// light is kept, so it does not twinkle); nearer than the lens can focus it swells and thins out, never past SNOW_MAX_H of the picture's
// height; within half a metre it is gone.
// SPEED. The shutter is open 1/90 s: a flake smears along its own way across the picture in that time, and thins as it smears. At rest
// that is nothing; at 130 km/h a flake beside the car is a short soft streak, one straight ahead still a dot.
// LIGHT. What PSX/Rain takes, per vertex: the hour's ambient and sky, a share of the sun, every street lamp, every car's beam. A flake is
// matt and white, so it is drawn OVER the scene (premultiplied), not added to it: pale before a dark wood, a shade darker than the sky.
//
// Always included (ProjectSettings/GraphicsSettings.asset): only Shader.Find reaches it.
Shader "PSX/SnowFall"
{
    Properties
    {
        _MainTex ("Flakes, 4 x 4 (R = cover)", 2D) = "white" {}
        // Named on purpose, and in no material block: that keeps this one draw off the SRP batcher. A shader that names no
        // number may be taken for compatible, and then nothing SnowFall.cs sets arrives, the shelters' arrays first of all.
        [HideInInspector] _SnowOff ("", Vector) = (0,0,0,0)
        [HideInInspector] _SnowVel ("", Vector) = (0,0,0,0)
        [HideInInspector] _SnowWind ("", Vector) = (0,0,0,0)
        [HideInInspector] _SnowLook ("", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "Queue"="Transparent+20" "RenderType"="Transparent" "IgnoreProjector"="True" "PreviewType"="Plane" }
        Pass
        {
            Blend One OneMinusSrcAlpha, Zero One    // (the emitter mask under it stays)
            ZWrite Off
            ZTest LEqual
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "PSXTone.cginc"
            #include "PSXHeadlights.cginc"
            #include "PSXLamps.cginc"

            #define SNOW_SKY     0.50     // PSX/Decal's scene light, so the snow's white is the one it was tuned to...
            #define SNOW_SUN     0.35
            #define SNOW_LAMP    1.00     // ...and the lamps and beams of the old flake
            #define SNOW_HEAD    1.15     // (a flake throws a beam back: the cone ahead of the car)
            #define SNOW_ALBEDO  0.90
            #define SNOW_MIN_PX  1.10     // the smallest radius drawn, in pixels
            #define SNOW_MAX_H   0.0085   // the largest, in picture heights (9 px of 1080: a flake is never a coin)
            #define SNOW_BLUR    0.0016   // a lens focused down the road: how fast a flake close to it swells (heights x metres)
            #define SNOW_NEAR0   0.45     // gone at, whole from (m)
            #define SNOW_NEAR1   1.30
            #define SNOW_STREAK  0.036    // the longest streak, in picture heights
            #define SNOW_BOXES   8

            sampler2D _MainTex;
            float4 _SnowOff;      // xyz how far the air has carried them (m, wrapped at 320), w a clock (s, wrapped at 64)
            float4 _SnowVel;      // xyz the camera's velocity (m/s), w the shutter (s)
            float4 _SnowWind;     // xyz the flakes' own velocity: the wind, the fall (y < 0); w how many of them fall, 0..1
            float4 _SnowLook;     // x size, y cover, z streak gain, w the shelters below in use
            float4 _SnowShelterC[SNOW_BOXES], _SnowShelterH[SNOW_BOXES];
            // the cabin the camera sits in (CabinClip.cs, a gate open only for that camera): none falls inside it
            float _PSXCabinOn;
            float4x4 _PSXCabinW2L;
            float4 _PSXCabinBox;            // the glass's foot (z), half its width, its top + 0.8 m, its tail

            float4 _PSXLightColor, _PSXAmbient, _PSXSkyAmbient;
            fixed4 _PSXFogColor;
            float _PSXSkyRotation;
            #include "PSXFarHaze.cginc"
            float _PSXFogNear, _PSXFogFar, _PSXFogCurve;

            struct appdata
            {
                float4 vertex : POSITION;       // xyz its place in the box, 0..1
                float4 uv : TEXCOORD0;          // xy the corner (-1, 1), z the box's side (m), w its rank among them, 0..1
            };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float4 q : TEXCOORD0;           // xy from the flake's middle in radii, z half its streak in radii, w how much of its shape shows
                float4 cell : TEXCOORD1;        // xy its cell of the sheet, z the mip its size asks for
                float4 col : TEXCOORD2;         // rgb the light off it, a its cover
            };

            // off the picture
            #define SNOW_NONE { o.pos = float4(2.0, 2.0, 0.5, 1.0); o.q = 0.0; o.cell = 0.0; o.col = 0.0; return o; }

            v2f vert (appdata v)
            {
                v2f o;
                float3 s = v.vertex.xyz;
                float box = v.uv.z;
                // (a mirror's picture is a few hundred lines high: a third of them)
                if (v.uv.w > _SnowWind.w * (_ScreenParams.y < 420.0 ? 0.35 : 1.0)) SNOW_NONE
                float4 h = frac(s.xyzx * float4(91.7, 57.3, 73.1, 33.9) + s.yzxz * float4(17.1, 41.9, 29.3, 67.7));

                // WHERE IT IS. It falls at 0.75, 1, 1.25 or 1.5 of the mean (quarters: the wrap at 320 m stays whole in every box)
                float3 cam = _WorldSpaceCameraPos, fwd = -UNITY_MATRIX_V[2].xyz;
                float3 cen = cam + float3(fwd.x, 0.5 * fwd.y, fwd.z) * (0.38 * box);
                float k = 0.75 + 0.25 * floor(h.x * 3.999);
                float3 rel = frac(s + frac(float3(_SnowOff.x, _SnowOff.y * k, _SnowOff.z) / box) - frac(cen / box)) - 0.5;
                float edge = 2.0 * max(abs(rel.x), max(abs(rel.y), abs(rel.z)));
                float cover = 1.0 - smoothstep(0.72, 0.98, edge);
                // it wanders as it comes down: a slow sway and a quick one, whole turns in the clock's 64 s
                float2 t = _SnowOff.w * (6.2831853 / 64.0) * float2(floor(5.0 + h.y * 9.0), floor(40.0 + h.z * 50.0));
                float4 ph = 6.2831853 * h.zwxy;
                float3 p = cen + rel * box
                         + float3(sin(t.x + ph.x), 0.4 * sin(t.x + ph.y), cos(t.x + ph.z)) * 0.22
                         + float3(sin(t.y + ph.w), 0.5 * cos(t.y + ph.x), cos(t.y + ph.y)) * 0.018;
                if (cover <= 0.001) SNOW_NONE

                // no roof lets it through, and none falls in the car's own cabin
                int n = (int)_SnowLook.w;
                for (int j = 0; j < SNOW_BOXES; j++)
                {
                    if (j >= n) break;
                    if (all(abs(p - _SnowShelterC[j].xyz) < _SnowShelterH[j].xyz)) SNOW_NONE
                }
                if (_PSXCabinOn > 0.5)
                {
                    float3 b = mul(_PSXCabinW2L, float4(p, 1.0)).xyz;
                    if (b.z < _PSXCabinBox.x && b.z > _PSXCabinBox.w && abs(b.x) < _PSXCabinBox.y && b.y < _PSXCabinBox.z - 0.75) SNOW_NONE
                }

                float4 c0 = mul(UNITY_MATRIX_VP, float4(p, 1.0));
                float w = c0.w;
                if (w < SNOW_NEAR0) SNOW_NONE
                cover *= smoothstep(SNOW_NEAR0, SNOW_NEAR1, w);

                // HOW LARGE, in pixels: 4 to 14 mm across, most of them small (the clump fills three quarters of its quad)
                float H = _ScreenParams.y;
                float mm = 4.0 + 10.0 * h.w * h.w * h.w;
                float rr = mm * 0.00067 * _SnowLook.x * 0.5 * H * abs(UNITY_MATRIX_P[1][1]) / w;
                float r = max(sqrt(rr * rr + pow(SNOW_BLUR * H / w, 2.0)), SNOW_MIN_PX);
                r = min(r, SNOW_MAX_H * H);
                // the light it takes is its own size's, whatever size it is drawn; a far one stands for the many too far to draw
                cover *= min(rr * rr / (r * r) * pow(box * 0.1, 1.7), 1.0);

                // THE STREAK: from where it was when the shutter opened to where it is
                float3 vr = float3(_SnowWind.x, _SnowWind.y * k, _SnowWind.z) - _SnowVel.xyz;
                float4 c1 = mul(UNITY_MATRIX_VP, float4(p - vr * _SnowVel.w, 1.0));
                float2 a0 = c0.xy / w, a1 = c1.xy / max(c1.w, 0.3);
                float2 L = (a0 - a1) * 0.5 * _ScreenParams.xy;
                float len = length(L);
                float2 dir = len > 1e-3 ? L / len : float2(0.0, 1.0);
                float lenC = min(len, SNOW_STREAK * H);
                float hl = 0.5 * lenC / r;                       // half of it, in radii
                float ang = ph.z + (h.y < 0.5 ? 1.0 : -1.0) * t.x;
                float2 own = float2(cos(ang), sin(ang));
                own *= dot(own, dir) < 0.0 ? -1.0 : 1.0;
                float2 ax = normalize(lerp(own, dir, saturate(hl * 2.0)) + 1e-5);
                float2 q = float2(v.uv.x * (1.0 + hl), v.uv.y);
                float2 px = (ax * q.x + float2(-ax.y, ax.x) * q.y) * r;
                float2 mid = a0 - dir * lenC / _ScreenParams.xy;   // (its middle)
                o.pos = float4((mid + px * 2.0 / _ScreenParams.xy) * w, c0.z, w);
                // smeared over that much more of the picture (the eye still finds a streak: less loss than the light's own)
                cover *= pow(1.0 / (1.0 + 1.27 * hl), 0.62) * _SnowLook.z;
                o.q = float4(q, hl, smoothstep(2.2, 5.0, r) * saturate(1.0 - hl * 1.5));
                float ci = floor(frac(h.x * 7.7 + h.z * 3.1) * 15.999);
                o.cell = float4(fmod(ci, 4.0), floor(ci * 0.25), clamp(log2(32.0 / r), 0.0, 3.0), 0.0);

                // THE LIGHT IT HANGS IN
                float3 light = float3(1.0, 1.0, 1.0);
                if (_PSXToneOn > 0.5)
                    light = (_PSXAmbient.rgb + _PSXSkyAmbient.rgb * SNOW_SKY + _PSXLightColor.rgb * SNOW_SUN
                           + PSXLampsAt(p) * SNOW_LAMP + PSXHeadlightsAt(p) * SNOW_HEAD) * PSXExposureGain();
                float3 col = PSXTone(light * (SNOW_ALBEDO * (0.82 + 0.30 * h.y)));
                float dist = length(p - cam);
                float fog = pow(saturate((dist - _PSXFogNear) / max(_PSXFogFar - _PSXFogNear, 1.0)), max(_PSXFogCurve, 1.0));
                if (fog > 0.001)
                    col = lerp(col, PSXFogTone(_PSXFogColor.rgb * PSXFarHazeScale(_PSXFogColor.rgb, p - cam, fog)), fog);
                o.col = float4(col, saturate(cover * _SnowLook.y));
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                // a disc smeared along x: its middle is the streak's own line
                float2 q = float2(sign(i.q.x) * max(abs(i.q.x) - i.q.z, 0.0), i.q.y);
                float soft = saturate(1.0 - dot(q, q));
                soft *= soft;
                // (a streak thins toward its ends: the flake was there only while the shutter opened or shut)
                soft *= 1.0 - 0.55 * saturate(i.q.z) * pow(abs(i.q.x) / (1.0 + i.q.z), 2.0);
                float a = soft;
                [branch] if (i.q.w > 0.0)
                {
                    float2 uv = (i.cell.xy + saturate(i.q.xy * 0.5 + 0.5)) * 0.25;
                    a = lerp(soft, tex2Dlod(_MainTex, float4(uv, 0.0, i.cell.z)).r, i.q.w);
                }
                a *= i.col.a;
                return float4(i.col.rgb * a, a);
            }
            ENDCG
        }
    }
}
