// THE DIALS OVER THE PICTURE, THE NEW ONES (owner, 2026-12-24: "Please update the speedometer and tachometer in
// cockpit and outside of cockpit. These were made when the game was much lower fidelity."). LAB row "gauges"; OLD is
// GaugeCluster's baked sprites, untouched.
//
// WHY THE OLD ONES LOOKED THEIR AGE at 3840 x 2160: the canvas is laid out for 1280 x 720 and scaled up by three. A
// face was baked at twice its LAYOUT size, 364 pixels for a dial that covers 546, with marks that were on or off per
// texel. Here the print (GaugeLook.cs) is made at the dial's own size on the screen, pixel for pixel, and everything
// else is drawn from numbers at the screen's resolution.
//
// The owner's rules stay: the smoked glass (0.38 / 0.62 by night, 0.70 / 0.85 by day), the sweep, the scale, the small
// gauges whose marks stand on the big ring and aim at the small pin, red needles in every bulb, no red along the
// coolant scale but H's own mark.
//
//   _Mode 0  a dial      uv 0.5 +- 0.5 is +- _Span of its radius
//   _Mode 1  the panel between the two dials: the seven warning lamps where he drew them and the gear, in the same
//            smoked glass, its sides following the dials' rims, so the lamps belong to the cluster
//   _Mode 2  the lamps alone, in a row (touch screens): only a lit one is there at all
//
// Premultiplied: one pass, one quad per piece, no texture written while driving.
Shader "PSX/HudGauge"
{
    Properties
    {
        [PerRendererData] _MainTex ("(the canvas asks for it)", 2D) = "white" {}
        _FaceTex ("The print, one ink a channel", 2D) = "black" {}
        _Mode ("Mode", Float) = 0
        _Span ("The quad's half width, in radii", Float) = 1.08
        _Needle ("Needle (angle, length, tail, half width)", Vector) = (0, 0.90, 0.19, 0.047)
        _Sub ("Small needle (angle, length, tail, half width)", Vector) = (0, 0.40, 0.13, 0.034)
        _SubPin ("Small pin (below the big one; -1 none), its cap, the big cap, tip share", Vector) = (-1, 0.078, 0.098, 0.22)
        _Glass ("Smoked glass (middle, rim)", Vector) = (0.70, 0.85, 0, 0)
        _Lit ("The bulbs are on", Range(0, 1)) = 0
        _InkColor ("Main ink", Color) = (0.92, 0.92, 0.90, 1)
        _SecondColor ("Second ink", Color) = (0.66, 0.66, 0.65, 1)
        _RedColor ("Red ink", Color) = (0.88, 0.15, 0.10, 1)
        _FaceColor ("Face", Color) = (0.04, 0.04, 0.04, 1)
        _NeedleColor ("Needle", Color) = (0.93, 0.22, 0.17, 1)
        _SubColor ("Small needle", Color) = (0.93, 0.22, 0.17, 1)
        _Gear ("LCD segments (-1: no LCD)", Float) = -1
        _GearAt ("LCD window (middle, half size, in radii)", Vector) = (0, -0.735, 0.195, 0.195)
        _Launch ("Launch band (from, to in radians, how bright)", Vector) = (0, 0, 0, 0)
        _LaunchColor ("Launch band", Color) = (0.25, 0.80, 0.42, 1)
        _LampHalf ("A lamp window's half size, in radii", Float) = 0.16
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
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="False" }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest Always
        Blend One OneMinusSrcAlpha
        ColorMask RGB
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "PSXGaugeDraw.cginc"

            sampler2D _FaceTex;
            float4 _FaceTex_TexelSize;
            float _Mode, _Span, _Lit, _Gear, _LampHalf;
            float4 _Needle, _Sub, _SubPin, _Glass, _GearAt;
            float4 _InkColor, _SecondColor, _RedColor, _FaceColor, _NeedleColor, _SubColor, _Launch, _LaunchColor;
            float4 _Lamp0, _Lamp1, _Lamp2, _Lamp3, _Lamp4, _Lamp5, _Lamp6;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; fixed fade : TEXCOORD1; };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.fade = v.color.a;
                return o;
            }

            // one more layer over what is there (premultiplied)
            void Lay(inout float4 c, float3 rgb, float a) { a = saturate(a); c = float4(c.rgb * (1.0 - a) + rgb * a, c.a * (1.0 - a) + a); }

            // a needle on its pin, with the shadow it drops, a dark edge for a bright road behind it, and its cap
            void Hand(inout float4 c, float2 p, float4 hand, float capR, float3 color, float px, float inside)
            {
                float2 dir; sincos(hand.x, dir.x, dir.y);
                float tip = _SubPin.w;
                Lay(c, 0.0, GNeedle(p + float2(-0.018, 0.030), dir, hand.y, hand.z, hand.w, tip, 0.004, 0.055).x * 0.50 * inside);
                Lay(c, 0.0, GNeedle(p, dir, hand.y, hand.z, hand.w, tip, px * 1.4, px * 1.3).x * 0.62);
                float3 n = GNeedle(p, dir, hand.y, hand.z, hand.w, tip, 0.0, px * 1.2);
                Lay(c, color * (0.84 + 0.24 * GNeedleSide(n, dir)) + 0.05 * saturate(1.0 - abs(n.y) * 3.0), n.x);
                Lay(c, 0.0, saturate((capR * 1.28 - length(p + float2(-0.012, 0.020))) / 0.05 + 0.5) * 0.45 * inside);
                float2 h = p / capR;
                float r = length(h), cham = smoothstep(0.70, 0.86, r);
                float2 hl = h - float2(-0.22, 0.34);
                float knob = cham * (0.028 + 0.36 * pow(saturate(dot(h, float2(-0.38, 0.92))), 1.6))
                           + (1.0 - cham) * (0.007 + 0.040 * exp(-dot(hl, hl) / 0.10) + 0.010 * saturate(h.y));
                Lay(c, float3(1.0, 1.0, 1.02) * (knob * lerp(1.0, 0.45, _Lit)) + _InkColor.rgb * (0.03 * cham * _Lit), saturate((1.0 - r) * capR / (px * 1.2) + 0.5));
            }

            float4 Dial(float2 uv, float2 p, float px)
            {
                float4 c = 0.0;
                float r = length(p), inside = saturate((1.0 - r) / px + 0.5);
                float out_ = saturate(1.0 - (r - 1.0) / 0.075);
                Lay(c, 0.0, 0.42 * out_ * out_ * (1.0 - inside));                      // its soft shadow on the road behind
                float ramp = saturate(r / 0.9);
                Lay(c, _FaceColor.rgb, lerp(_Glass.x, _Glass.y, ramp * ramp) * inside);
                float lip = saturate(1.0 - (0.955 - r) / 0.10);
                Lay(c, 0.0, inside * lip * lip * 0.38 * (0.65 + 0.35 * clamp(p.y, -1.0, 1.0)));

                float4 m = tex2D(_FaceTex, p * 0.5 + 0.5) * step(r, 0.975);
                float bulbs = GBulbs(p, 0.16) * 0.98;
                float lit = lerp(1.0 + 0.05 * p.y, bulbs, _Lit);
                Lay(c, 0.0, saturate(m.a * lerp(1.7, 1.0, _Lit)) * lerp(0.86, 0.42, _Lit) * inside);                    // the dark every mark stands in
                c.rgb += _InkColor.rgb * (m.a * 0.10 * bulbs * inside * _Lit);          // and, lit, its light in the glass
                [branch] if (_Launch.z > 0.0)
                {
                    Lay(c, 0.0, GArc(p, _Launch.xy + float2(-0.02, 0.02), float2(0.885, 0.968), px * 2.0) * 0.55 * _Launch.z);
                    Lay(c, _LaunchColor.rgb, GArc(p, _Launch.xy, float2(0.903, 0.952), px) * _Launch.z);
                }
                Lay(c, _SecondColor.rgb * lit, m.b);
                Lay(c, _InkColor.rgb * lit, m.r);
                Lay(c, _RedColor.rgb * lit, m.g);

                [branch] if (_SubPin.x > 0.0) Hand(c, p + float2(0.0, _SubPin.x), _Sub, _SubPin.y, _SubColor.rgb, px, inside);
                Hand(c, p, _Needle, _SubPin.z, _NeedleColor.rgb, px, inside);

                // the ring: two turned faces, one light from above, a dark line inside and out
                float th = dot(p, float2(-0.42, 0.91)) / max(r, 1e-3);
                float rp = saturate((r - 0.968) / 0.028);
                float bev = rp < 0.5 ? -th : th;
                float metal = 0.060 + 0.40 * pow(saturate(bev), 1.6) + 0.05 * saturate(-bev);
                float ring = saturate((r - 0.968) / px + 0.5) * saturate((0.996 - r) / px + 0.5);
                Lay(c, float3(0.97, 0.985, 1.02) * (metal * lerp(1.0, 0.40, _Lit)) + _SecondColor.rgb * (0.22 * (1.0 - rp) * _Lit), ring * 0.94);
                Lay(c, 0.0, saturate((0.968 - r) / px + 0.5) * saturate((r - 0.957) / px + 0.5) * 0.5);
                Lay(c, 0.0, saturate((r - 0.996) / px + 0.5) * inside * 0.7);
                // the glass: one soft band of sky along the top
                float gl = saturate((0.93 - r) / 0.05) * smoothstep(0.35, 0.95, r) * exp(-(th - 1.0) * (th - 1.0) * 39.0);
                c.rgb += float3(0.90, 0.96, 1.05) * (gl * lerp(0.030, 0.010, _Lit));
                return c;
            }

            void Lamp(inout float4 c, float2 p, float4 lamp, float symbol, float glow, float px, float row)
            {
                float box = GBox(p - lamp.xy, float2(_LampHalf, _LampHalf), 0.035), a = GCover(box, px);
                float3 bulb = lamp.z > 0.5 ? float3(1.0, 0.391, 0.007) : float3(1.0, 0.024, 0.010);
                float on = lamp.w, there = lerp(1.0, on, row);
                Lay(c, 0.0, GCover(box, 0.10) * lerp(0.06, lerp(0.26, 0.62, row), on) * there);
                Lay(c, (bulb * 0.050 + 0.018) * lerp(1.0, 0.45, _Lit), symbol * a * 0.80 * (1.0 - on) * (1.0 - row));   // off: a shade in the film
                float2 q = (p - lamp.xy) / (_LampHalf * 1.35);
                float near = saturate(1.0 - dot(q, q));
                c.rgb += bulb * (glow * near * near * 0.95 * on);
                Lay(c, bulb + 0.03, symbol * a * on);
            }

            float4 Lamps(float4 c, float2 p, float px, float row)
            {
                float2 uv = p / (2.0 * _Span) + 0.5;
                float symbol = tex2D(_FaceTex, uv).g, glow = tex2Dlod(_FaceTex, float4(uv, 0.0, log2(_FaceTex_TexelSize.z) - 5.2)).g;
                Lamp(c, p, _Lamp0, symbol, glow, px, row); Lamp(c, p, _Lamp1, symbol, glow, px, row); Lamp(c, p, _Lamp2, symbol, glow, px, row);
                Lamp(c, p, _Lamp3, symbol, glow, px, row); Lamp(c, p, _Lamp4, symbol, glow, px, row); Lamp(c, p, _Lamp5, symbol, glow, px, row);
                Lamp(c, p, _Lamp6, symbol, glow, px, row);
                return c;
            }

            float PlateShape(float2 p)
            {
                // a rounded panel, with the two dials' circles (1.4 radii either way) cut out of it
                float sd = GBox(p, float2(0.70, 1.0), 0.10);
                sd = GSoftMax(sd, 1.05 - length(p - float2(1.4, 0.0)), 0.05);
                return GSoftMax(sd, 1.05 - length(p + float2(1.4, 0.0)), 0.05);
            }

            float4 Plate(float2 uv, float2 p, float px)
            {
                float4 c = 0.0;
                float sd = PlateShape(p), inside = saturate(0.5 - sd / px);
                float off = saturate(1.0 - sd / 0.07);
                float rims = saturate((min(length(p - float2(1.4, 0.0)), length(p + float2(1.4, 0.0))) - 1.0) / 0.05);
                Lay(c, 0.0, 0.36 * off * off * (1.0 - inside) * rims);
                Lay(c, _FaceColor.rgb, lerp(0.74, 0.46, _Lit) * inside);
                float lip = saturate(1.0 + sd / 0.07);
                Lay(c, 0.0, lip * lip * 0.35 * inside);
                // its edge, lit from the same side as the dials' rings
                float2 e = float2(PlateShape(p + float2(0.004, 0.0)) - PlateShape(p - float2(0.004, 0.0)), PlateShape(p + float2(0.0, 0.004)) - PlateShape(p - float2(0.0, 0.004)));
                float th = dot(e / max(length(e), 1e-5), float2(-0.42, 0.91));
                float edge = saturate((1.0 - abs(sd + 0.009) / max(0.008, px * 0.9)) * 1.6);
                Lay(c, (0.05 + 0.30 * pow(saturate(th), 1.6)) * lerp(1.0, 0.45, _Lit), edge * 0.90);

                c = Lamps(c, p, px, 0.0);
                float4 m = tex2D(_FaceTex, uv);
                Lay(c, 0.0, m.a * 0.35 * (1.0 - m.g) * inside);
                Lay(c, _InkColor.rgb, m.r * 0.92);

                // the gear: a dark display let into the panel, its lit segments in the bulb's color (white by day, as the print)
                [branch] if (_Gear > -0.5)
                {
                    float2 q = p - _GearAt.xy, h = _GearAt.zw;
                    float low = saturate(0.5 - q.y / h.y * 0.55);
                    Lay(c, (0.012 + 0.10 * low * low * low) * lerp(1.0, 0.4, _Lit), GCover(GBox(q, h + 0.020, 0.035), px));
                    float a = GCover(GBox(q, h, 0.018), px);
                    Lay(c, float3(0.0045, 0.0050, 0.0045) + lerp(0.002, _InkColor.rgb * 0.012, _Lit), a);
                    const float High = 0.290;
                    float cell = High / 1.8;
                    float2 g = float2((q.x - q.y * 0.09) / cell + 0.5, (q.y + High * 0.5) / cell);
                    float2 seg = GSegments(g, _Gear, 0.115, px / cell * 1.1);
                    Lay(c, _InkColor.rgb, seg.y * 0.030 * a);
                    c.rgb += _InkColor.rgb * (GSegments(g, _Gear, 0.115, 0.55).x * 0.10 * a);
                    Lay(c, _InkColor.rgb, seg.x * a);
                }
                return c;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float2 p = (i.uv - 0.5) * 2.0 * _Span;
                float px = max(max(fwidth(p.x), fwidth(p.y)), 1e-4);
                float4 c;
                if (_Mode < 0.5) c = Dial(i.uv, p, px);
                else if (_Mode < 1.5) c = Plate(i.uv, p, px);
                else c = Lamps(0.0, p, px, 1.0);
                return c * i.fade;
            }
            ENDCG
        }
    }
}
