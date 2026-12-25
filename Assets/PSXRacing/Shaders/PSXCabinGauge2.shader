// THE COCKPIT'S FOUR DIALS, THE NEW ONES (owner, 2026-12-24: "Please update the speedometer and tachometer in cockpit
// and outside of cockpit. These were made when the game was much lower fidelity."). LAB row "gauges"; OLD is
// PSX/CabinGauge, untouched (it also draws every mirror).
//
// The model has a flat disc where each dial goes. This shader treats that disc as the dial's GLASS and looks through
// it: the ray from the eye goes on into the dash, meets the bezel's inner wall or the printed face _Depth behind the
// glass, and passes the needle on the way. So the dial has a real inside: the wall shows on the side away from the
// driver, the needle stands off the face and drops a shadow on it, and all of it shifts when the head moves. No vertex,
// no draw and no texture more than before.
//
// _FaceTex is the print (GaugeLook.cs), one channel per ink: R the main one, G the red one and the warning symbols,
// B the second one, A the marks blurred. What color an ink has is a number here: the printed white of the day, or the
// player's bulb at night, brighter near its two bulbs and spreading a little in the film round every numeral.
//
//   _Needle  angle (radians clockwise from up), length, tail, half width at the pin: shares of the radius
//   _Pin     x the cap's radius (share of the radius), y the needle's width at the tip as a share of the pin's
//   _Gear    the LCD's segments (GaugeLook.GearBits); -1 = this dial has no LCD
//   _Lamp0-6 a warning symbol's window: middle (UV), 1 for amber, how bright its bulb is now (0..1)
//   _AxisU/V the disc's right and up over its whole width, _AxisN toward the driver; object space
//   _Day     how much of the day's light falls on the print
// Everything is self-lit and toned like the old dials: a face reads in the cabin's shade by day and glows at night.
Shader "PSX/CabinGauge2"
{
    Properties
    {
        _FaceTex ("The print, one ink a channel", 2D) = "black" {}
        _Needle ("Needle (angle, length, tail, half width)", Vector) = (0, 0.86, 0.24, 0.030)
        _Pin ("Cap radius, needle tip share", Vector) = (0.128, 0.30, 0, 0)
        _Gear ("LCD segments (-1: no LCD)", Float) = -1
        _Lcd ("LCD window (middle, half size, UV)", Vector) = (0.5, 0.266, 0.066, 0.055)
        _Depth ("The face's depth behind the glass (diameters)", Float) = 0.07
        _Lit ("The bulbs are on", Range(0, 1)) = 0
        _Day ("Daylight on the print", Float) = 0.66
        _InkColor ("Main ink", Color) = (0.92, 0.92, 0.90, 1)
        _SecondColor ("Second ink", Color) = (0.94, 0.52, 0.12, 1)
        _RedColor ("Red ink", Color) = (0.88, 0.15, 0.10, 1)
        _FaceColor ("Face", Color) = (0.04, 0.04, 0.04, 1)
        _NeedleColor ("Needle", Color) = (0.93, 0.27, 0.27, 1)
        _FlipU ("Flip U", Float) = 0
        _AxisU ("Right, over the disc's width", Vector) = (1, 0, 0, 0)
        _AxisV ("Up, over the disc's width", Vector) = (0, 1, 0, 0)
        _AxisN ("Toward the driver", Vector) = (0, 0, -1, 0)
        _Launch ("Launch band (from, to in radians, how bright)", Vector) = (0, 0, 0, 0)
        _LaunchColor ("Launch band", Color) = (0.25, 0.80, 0.42, 1)
        _Lamps ("Has warning lamps", Float) = 0
        _Lamp0 ("Lamp 0", Vector) = (0, 0, 0, 0)
        _Lamp1 ("Lamp 1", Vector) = (0, 0, 0, 0)
        _Lamp2 ("Lamp 2", Vector) = (0, 0, 0, 0)
        _Lamp3 ("Lamp 3", Vector) = (0, 0, 0, 0)
        _Lamp4 ("Lamp 4", Vector) = (0, 0, 0, 0)
        _Lamp5 ("Lamp 5", Vector) = (0, 0, 0, 0)
        _Lamp6 ("Lamp 6", Vector) = (0, 0, 0, 0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Cull Back
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "PSXCameraRel.cginc"
            #include "PSXTone.cginc"
            #include "PSXGaugeDraw.cginc"

            sampler2D _FaceTex;
            float4 _FaceTex_TexelSize;
            float4 _Needle, _Pin, _Lcd;
            float _Gear, _Depth, _Lit, _Day, _FlipU, _Lamps;
            float4 _InkColor, _SecondColor, _RedColor, _FaceColor, _NeedleColor, _Launch, _LaunchColor;
            float4 _AxisU, _AxisV, _AxisN;
            float4 _Lamp0, _Lamp1, _Lamp2, _Lamp3, _Lamp4, _Lamp5, _Lamp6;
            float4 _PSXLightDir;
            fixed4 _PSXLightColor;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 ray : TEXCOORD1;                     // from the eye, in dial diameters: right, up, into the dash
                float3 sun : TEXCOORD2;     // toward the sun: right, up, toward the driver
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = PSXObjectToClipRel(v.vertex);
                float side = _FlipU > 0.5 ? -1.0 : 1.0;
                o.uv = _FlipU > 0.5 ? float2(1.0 - v.uv.x, v.uv.y) : v.uv;
                // camera-relative, as the position: 5 km from the origin a difference of two world places is noise
                float3 rel = mul((float3x3)unity_ObjectToWorld, v.vertex.xyz) + (unity_ObjectToWorld._m03_m13_m23 - _WorldSpaceCameraPos);
                float3 U = mul((float3x3)unity_ObjectToWorld, _AxisU.xyz), V = mul((float3x3)unity_ObjectToWorld, _AxisV.xyz);
                float3 N = normalize(cross(V, U)); N *= dot(N, mul((float3x3)unity_ObjectToWorld, _AxisN.xyz)) < 0.0 ? -1.0 : 1.0;
                float lu = length(U), lv = length(V);
                o.ray = float3(side * dot(rel, U) / (lu * lu), dot(rel, V) / (lv * lv), -dot(rel, N) / lu);
                float3 L = normalize(_PSXLightDir.xyz + float3(0.0, 1e-4, 0.0));
                o.sun = float3(side * dot(L, U) / lu, dot(L, V) / lv, dot(L, N));
                return o;
            }

            float3 OneLamp(float3 col, float2 uv, float4 lamp, float symbol, float glow, float aa)
            {
                float2 q = uv - lamp.xy;
                float box = GBox(q, 0.040, 0.010);
                float3 bulb = lamp.z > 0.5 ? float3(1.0, 0.391, 0.007) : float3(1.0, 0.024, 0.010);
                float inside = symbol * GCover(box, aa);
                // off: the symbol is only a shade in the black film
                col = lerp(col, col * 0.75 + (bulb * 0.55 + 0.45) * lerp(0.0065 * _Day, 0.0010, _Lit), inside * (1.0 - lamp.w));
                // lit: the bulb behind it, and its light in the film round it
                float2 r = q / 0.056;
                float near = saturate(1.0 - dot(r, r));
                col += bulb * (glow * near * near * 0.85 * lamp.w);
                return lerp(col, bulb + 0.02, inside * lamp.w);
            }

            fixed4 frag(v2f i) : SV_Target
            {
                const float RimFront = 0.5, RimBack = 0.470;      // the bezel narrows as it goes in
                float2 p = i.uv - 0.5;
                float px = max(max(fwidth(i.uv.x), fwidth(i.uv.y)), 1e-4);
                float2 s = clamp(i.ray.xy / max(i.ray.z, 1e-3), -2.5, 2.5);   // how far the ray moves over, per depth
                float D = max(_Depth, 1e-3);

                // ---- where the ray meets the bezel's wall (a cone) -----------------------
                float k = (RimFront - RimBack) / D;
                float a = dot(s, s) - k * k, b = 2.0 * (dot(p, s) + RimFront * k), c = dot(p, p) - RimFront * RimFront;
                float t = -2.0 * c / max(b + sqrt(max(b * b - 4.0 * a * c, 0.0)), 1e-5);
                t = b > 1e-4 ? t : 9.0;
                float wall = saturate((D - t) / (px * 2.4) + 0.5);
                t = clamp(t, 0.0, D);

                // ---- the print, at its depth ---------------------------------------------
                float2 f = p + s * D;
                float2 fuv = f + 0.5;
                float4 m = tex2Dbias(_FaceTex, float4(fuv, 0.0, -0.35));
                float deep = log2(_FaceTex_TexelSize.z);
                float lampZone = 0.0, symbol = m.g;
                [branch] if (_Lamps > 0.5 && fuv.y < 0.33)
                {
                    float4 boxA = float4(GBox(fuv - _Lamp0.xy, 0.040, 0.010), GBox(fuv - _Lamp1.xy, 0.040, 0.010), GBox(fuv - _Lamp2.xy, 0.040, 0.010), GBox(fuv - _Lamp3.xy, 0.040, 0.010));
                    float3 boxB = float3(GBox(fuv - _Lamp4.xy, 0.040, 0.010), GBox(fuv - _Lamp5.xy, 0.040, 0.010), GBox(fuv - _Lamp6.xy, 0.040, 0.010));
                    float d = min(min(min(boxA.x, boxA.y), min(boxA.z, boxA.w)), min(boxB.x, min(boxB.y, boxB.z)));
                    lampZone = step(d, 0.0);
                }
                float ink = m.r, red = m.g * (1.0 - lampZone), second = m.b;

                float edge = RimBack - length(f);
                // shade under the lip, deeper at the top; the light over the hood lands low on the face
                float shade = 0.45 + 0.55 * smoothstep(0.0, 0.055, edge - 0.024 * saturate(f.y / 0.47));
                float fall = clamp(1.15 - 1.1 * f.y + 0.35 * f.x, 0.35, 2.2);
                float bulbs = GBulbs(f * 2.0, 0.14);
                float3 face = lerp(_FaceColor.rgb * (1.45 * shade * fall * _Day), _FaceColor.rgb * (0.55 * shade * (0.7 + 0.5 * bulbs)) + _InkColor.rgb * (m.a * 0.055 * bulbs), _Lit);
                float print = lerp((shade * 0.25 + 0.75) * clamp(1.0 + 0.10 * (fall - 1.15), 0.85, 1.12) * _Day, bulbs, _Lit);
                [branch] if (_Launch.z > 0.0)
                {
                    // inside the numerals: from most seats the wheel's rim hides the top of the outer ring
                    float arc = GArc(f, _Launch.xy, float2(0.2340, 0.2520), px) * _Launch.z;
                    face = lerp(face, _LaunchColor.rgb * lerp(_Day * 1.15, 0.95, _Lit), arc);
                }
                float3 col = lerp(face, _InkColor.rgb * print, ink);
                col = lerp(col, _SecondColor.rgb * print, second);
                col = lerp(col, _RedColor.rgb * print, red);

                // ---- the warning lamps -----------------------------------------------------
                [branch] if (_Lamps > 0.5 && fuv.y < 0.34)
                {
                    float glow = tex2Dlod(_FaceTex, float4(fuv, 0.0, deep - 6.0)).g;
                    symbol *= lampZone;
                    col = OneLamp(col, fuv, _Lamp0, symbol, glow, px); col = OneLamp(col, fuv, _Lamp1, symbol, glow, px);
                    col = OneLamp(col, fuv, _Lamp2, symbol, glow, px); col = OneLamp(col, fuv, _Lamp3, symbol, glow, px);
                    col = OneLamp(col, fuv, _Lamp4, symbol, glow, px); col = OneLamp(col, fuv, _Lamp5, symbol, glow, px);
                    col = OneLamp(col, fuv, _Lamp6, symbol, glow, px);
                }

                // ---- the gear's LCD: a window let into the face ----------------------------
                [branch] if (_Gear > -0.5)
                {
                    float2 q = fuv - _Lcd.xy, h = _Lcd.zw;
                    float up = saturate(0.5 - q.y / h.y * 0.6);
                    col = lerp(col, float3(0.0100, 0.0105, 0.0110) * ((0.5 + 2.6 * up) * lerp(_Day, 0.35, _Lit)), GCover(GBox(q, h + 0.011, 0.012), px));
                    // a positive display: a pale pane, a little deeper than its frame, with dark segments. Lit, the bulb is behind it.
                    float3 pane = float3(0.258, 0.319, 0.228) * ((0.80 + 0.30 * up) * _Day * 0.64);
                    float2 e = q / h;
                    float3 paneLit = (float3(0.343, 0.420, 0.274) * 0.35 + _InkColor.rgb * 0.65) * (0.42 * (1.12 - 0.175 * dot(e, e)));
                    pane = lerp(pane, paneLit, _Lit) * (0.55 + 0.45 * saturate((h.y - q.y) / 0.022) * saturate((q.x + h.x) / 0.012 + 0.4));
                    const float High = 0.083;
                    float cell = High / 1.8;
                    float2 g = float2((q.x - q.y * 0.10) / cell + 0.5, (q.y + High * 0.5) / cell);
                    // a small dial (720p, a phone) gets a bolder figure and no ghost of the segments that are off
                    float coarse = saturate((px / cell - 0.10) * 5.0);
                    float2 seg = GSegments(g, _Gear, 0.118 + 0.030 * coarse, px / cell * (1.1 - 0.35 * coarse));
                    // the segments' shadow on the reflector behind them
                    float under = GSegments(g + float2(-0.13, 0.13), _Gear, 0.105, px / cell * 1.1 + 0.22).x;
                    pane *= (1.0 - 0.055 * seg.y * (1.0 - coarse)) * (1.0 - 0.30 * under * (1.0 - 0.6 * coarse));
                    pane = lerp(pane, float3(0.006, 0.008, 0.007) * lerp(_Day, 1.0, _Lit), seg.x);
                    col = lerp(col, pane, GCover(GBox(q, h, 0.006), px));
                }

                // ---- the needle, its shadow, the cap (shares of the radius from here on) ---
                float2 dir; sincos(_Needle.x, dir.x, dir.y);
                float px2 = px * 4.4;
                float hush = 1.0 - 0.5 * _Lit;                    // a lit face has little light to cast a shadow with
                float3 sh = GNeedle(f * 2.0 + float2(-0.020, 0.040), dir, _Needle.y, _Needle.z, _Needle.w, _Pin.y, 0.004, 0.050);
                float capShade = saturate((_Pin.x + 0.007 - length(f * 2.0 + float2(-0.024, 0.044))) / 0.07 + 0.5);
                col *= 1.0 - max(sh.x * 0.55, capShade * 0.72) * hush;
                float2 z = (p + s * (D * 0.38)) * 2.0;
                float3 n = GNeedle(z, dir, _Needle.y, _Needle.z, _Needle.w, _Pin.y, 0.0, px2 * 0.5);
                float slope = GNeedleSide(n, dir);
                float3 blade = lerp(_NeedleColor.rgb * ((0.86 + 0.26 * slope) * _Day) + 0.020 * _Day * saturate(1.0 - abs(n.y) * 3.2),
                                    _NeedleColor.rgb * float3(1.05, 0.62, 0.55) * ((0.95 + 0.12 * slope) * (1.12 - 0.35 * n.z)), _Lit);
                col = lerp(col, blade, n.x);
                float2 h2 = (p + s * (D * 0.26)) * 2.0 / _Pin.x;   // the cap stands nearest the glass
                float r = length(h2);
                float cham = smoothstep(0.74, 0.90, r);
                float knob = 0.0065 + 0.075 * cham * pow(saturate(dot(h2, float2(-0.35, 0.94))), 1.8) + 0.008 * saturate(0.5 + h2.y * 0.6 - h2.x * 0.2) * (1.0 - cham)
                           + 0.022 * exp(-dot(h2 - float2(-0.22, 0.34), h2 - float2(-0.22, 0.34)) / 0.10);
                float3 cap = float3(1.0, 1.0, 1.03) * (knob * lerp(_Day, 0.30, _Lit)) + _InkColor.rgb * (0.006 * cham * _Lit);
                col = lerp(col, cap, saturate((1.0 - r) * _Pin.x / (px2 * 0.5) + 0.5));

                // ---- the bezel's wall: satin black, one soft light that follows the sun ----
                col *= 1.0 - 0.6 * saturate(1.0 - abs(edge) / 0.0045) * (1.0 - wall);         // the dark joint at its foot
                float2 w = p + s * t;
                float al = atan(k);
                float3 wn = float3(-w / max(length(w), 1e-4) * cos(al), sin(al));
                float sunUp = saturate(dot(_PSXLightColor.rgb, 0.45)) * (1.0 - _Lit);
                float3 L = normalize(float3(-0.30, 0.80, 0.52) + float3(i.sun.x, max(i.sun.y, 0.0), i.sun.z * 0.3) * (0.7 * sunUp));
                float nd = saturate(dot(wn, L)), dep = saturate(t / D);
                float wl = (0.0045 + 0.050 * pow(nd, 2.2)) * (1.0 - 0.72 * dep) + 0.085 * exp(-(dep - 0.10) * (dep - 0.10) * 100.0) * nd * nd * nd;
                float3 wc = float3(1.0, 1.01, 1.04) * (wl * lerp(_Day, 0.25, _Lit)) + _InkColor.rgb * (0.018 * (0.35 + 0.65 * dep) * _Lit);
                col = lerp(col, wc, wall);

                // ---- the glass: two faint bands of window light that slide as the car turns and the head moves ----
                float band = dot(p, float2(0.45, 0.89)) + 0.10 * i.sun.x + 0.30 * (s.x + s.y + 0.40);
                float g1 = exp(-(band - 0.29) * (band - 0.29) * 140.0) + 0.45 * exp(-(band - 0.10) * (band - 0.10) * 700.0);
                float sheen = (0.0026 + 0.013 * g1 * saturate(1.0 - length(p) * 1.6)) * lerp(_Day * (0.6 + 0.7 * sunUp), 0.16, _Lit);
                col += float3(0.92, 0.97, 1.05) * sheen;

                return fixed4(PSXTone(col * PSXAdaptGain()), 0.0);
            }
            ENDCG
        }

        // the cabin kept from the occlusion: PSX/CabinGauge's own pass, word for word (CarDots.CabinMark switches it)
        Pass
        {
            Name "PSXCarSeen"
            Tags { "LightMode"="PSXCarSeen" }
            Cull Back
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

            float4 vert(float4 vertex : POSITION) : SV_POSITION { return PSXObjectToClipRel(vertex); }

            fixed4 frag() : SV_Target { return 0; }
            ENDCG
        }
    }
}
