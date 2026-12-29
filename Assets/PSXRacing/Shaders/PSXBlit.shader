// Final upscale shader for the 320x240 render target:
// 15-bit color quantization with a 4x4 Bayer dither, like PS1 output.
//
// And, before the quantizer, THE FILM GRADE (2026-09-19). The owner, over four
// frames of a car film: "a nostalgic color grade I would like added as a
// filter... the old, nostalgic, 90s feeling. Like playing this game is a
// dream." Those frames were MEASURED, not eyeballed, and what they share is:
//
//   * no black. The darkest half-percent of every frame sits at 0.10-0.18 on
//     the display, neutral to a touch warm: a faded print's matte floor;
//   * no white. The brightest tenth of a percent stops at 0.91-0.96, and it
//     is cream with a breath of green in it (r .895 g .927 b .914), never
//     paper;
//   * little colour, except the warm ones. Mean saturation 0.12-0.16, but
//     the orange Beetle and the yellow Golf are as loud as they ever were:
//     blues and greens fade, reds, oranges and yellows hold, and foliage
//     leans olive;
//   * light that BLEEDS. Tail lamps, windows and the sun's glint each sit in
//     a soft warm halo - the diffusion filter on the lens. That is the dream.
//
// It lives here rather than in a pass of its own because this is the one
// place every picture the game draws already goes through, on every pipeline
// asset, in the preview tools as well as the player - and BEFORE the dither,
// so the quantizer's pattern breaks up the grade's gradients the way it does
// every other one. _Grade 0 is the picture exactly as it was.
//
// THE NIGHT GRADE (2026-09-21, the NFS pass). The owner, on Need for Speed
// (2015): "I like how dark the night is, how much the skybox effects the color
// and mood of the world and cars". Measured off NFS night frames: the darkest
// 0.1% of the display at 0.008-0.015, the median at 0.09-0.17, a third to a
// half of the frame under 0.10, mean saturation 0.50-0.58. Ours at night had
// a floor of 0.108 and NOTHING under 0.10 - and the reason was here: the
// matte lift above is a floor of 0.11 under every pixel, so no night could be
// darker than a faded print's black. But a lift IS lens veiling glare, and
// veiling glare scales with how much light the scene has: a film shot at
// night does not have a grey floor. So, keyed by the global _PSXGradeNight
// (TimeOfDay.GradeNightFor; 1 at night, 0 all day):
//
//   * the lift fades - to a fifth of itself at full night
//     (GRADE_NIGHT_LIFT_CUT), and the vignette falls to that SAME lower floor
//     (one `lift` for both, or the corners would stop at a floor the middle
//     no longer has);
//   * the vignette deepens (GRADE_VIGNETTE_NIGHT): night lenses are shot wide
//     open, and a dark corner is where the NFS frames are darkest;
//   * blues and greens keep their colour (GRADE_SAT_COOL_NIGHT): the day
//     grade drains them to 0.72, which at night turns a blue sky and a
//     sodium street into one beige;
//   * and a SHADOW SPLIT-TONE from the global _PSXMood (TimeOfDay.MoodFor):
//     the darks lean to the hour's hue - sodium-brown in a city night,
//     blue-grey on a mountain, blue at dusk - the sky's mood reaching the
//     parts of the picture no lamp lights.
//
// With _PSXGradeNight 0 and _PSXMood.a 0 - every daylight hour, and every
// scene that never applies an hour, since PSXGlobals pushes zero defaults -
// the grade is BIT-IDENTICAL to the one the owner signed off: each new term is
// added to the day's untouched expression times exactly zero, or sits in a
// uniform branch that is not taken (see the note above Grade). Both are
// GLOBALS, declared below as plain uniforms and never in Properties (a
// property of the same name would shadow the global and read its own 0).
// Like the rest of the grade they need FILM GRADE on; without it there is no
// lift to remove, and the night presets are dark on their own.
//
// The lens (rain drops, bokeh) is NOT here: the race HUD is already inside
// this framebuffer, and a drop would refract the lap counter. It is its own
// URP pass, PSX/Lens, drawn before the HUD (see SpeedBlurFeature).
//
// THE HALATION GLOWS ROUND LIGHTS (the colour pass, C4, 2026-09-29). It used
// to key on anything brighter than 0.57 linear - which the owner's noon deck,
// the snow, the noon sky and his own headlight pool all were, so the "soft
// halation round lamps and glints" he signed off became a cream bloom over
// half the picture. The framebuffer's ALPHA is now the EMITTER MASK
// (PSXTone.cginc): how much of each pixel is a light source - a lamp head, a
// lens, a lit window, a glint, a lamp's streak on a wet road, the sun's core
// - and every tap's excess over the knee counts only by that much. A lamp
// glows exactly as it did (its alpha is 1); a lit surface, however bright,
// does not glow at all. Keyed by the global _PSXEmitKey, which TimeOfDay sets
// outdoors: 0 - every interior, and PSX_EMITKEY=0 in a tool - is the old
// rule, bit for bit. The grade itself is untouched.
//
// THE OWNER'S C11 CHOICE, "G1" (the colour pass, 2026-09-29; SHIPS OFF). The
// matte lift is veiling glare, and the night end already takes most of it
// away where there is little light to veil with. G1 is the other end: under a
// hard clear sun a lens's veil is thin against the shadows it would lift,
// so the lift fades by GRADE_SUN_LIFT_CUT (half) there - a floor of Ycode 16
// instead of 28 through the dither, about 6.5 stops at noon instead of 6.2.
// Keyed by the global _PSXGradeSun, which TimeOfDay writes only when
// LookChoices.SunLift is on (1 at a clear morning, noon or afternoon); at 0 the
// branch that applies it is not taken and the grade is the signed-off one bit
// for bit. It also lowers how the owner's sunlit fresh asphalt DISPLAYS (about
// 53 to 40), which is why it is his call.
Shader "PSX/Blit"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _ColorDepth ("Bits per channel", Range(3,8)) = 5
        _DitherStrength ("Dither", Range(0,1)) = 1
        _Grade ("Film grade", Range(0,1)) = 0
        // 1 = the grade without its halation: a measuring switch for the
        // colour protocol's bloom on/off frames (PSX_HALATION=0 in a tool).
        // 0 in every saved material and in the game.
        [HideInInspector] _GlowOff ("Halation off (measuring)", Float) = 0
        // The halation's glow (Halation.cs builds it; 0 = none built).
        [HideInInspector] _GlowTex ("Halation glow", 2D) = "black" {}
        [HideInInspector] _GlowOn ("Halation built", Float) = 0
        // 1 = FXAA over the framebuffer before the grade (PSXCameraOutput:
        // HD in the PC tier's picture, PlatformProfile.PCPicture). 0 in every
        // saved material.
        [HideInInspector] _Fxaa ("FXAA", Float) = 0
        // RENDER SCALE under 100 % (RenderScalePrefs): the framebuffer is
        // scaled up to the display, and sharpened by this much. 0 in every
        // saved material and at 100 %.
        [HideInInspector] _Sharpen ("Upscale sharpen", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            // 3.0 for the FXAA's explicit-LOD taps (tex2Dlod); every target
            // the game ships (D3D11/12, GLES3, WebGL 2) has it
            #pragma target 3.0
            // Charlotte's night air (CharlotteAir.cs; a global keyword, set at dusk and night with LAB "UPTOWN LOOK" on)
            #pragma multi_compile_fragment __ PSX_CLT_NIGHT
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float _ColorDepth;
            float _DitherStrength;
            float _Grade;
            float _GlowOff;
            sampler2D _GlowTex;     // the halation, built by Halation.cs
            float _GlowOn;          // 1 = _GlowTex was built for this material's frame
            float _Fxaa;            // 1 = FXAA (the PC tier's HD picture)
            float _Sharpen;         // > 0 = the picture is scaled up: sharpen it (RenderScalePrefs)
            // Globals (PSXGlobals pushes them every frame from the hour;
            // see the header). NOT in Properties, on purpose.
            float _PSXGradeNight;   // 0 day .. 1 night
            #ifndef PSX_NIGHTDARK_DECLARED
            #define PSX_NIGHTDARK_DECLARED
            float _PSXNightDark;    // 0 lit / day .. 1 an unlit night (NightDark.cs)
            #endif
            float4 _PSXLampFieldST; // the lamp field's switch (.w), StreetLights.Field.cs - the lit city
            float4 _PSXMood;        // rgb = shadow hue at any brightness, a = amount
          #ifdef PSX_CLT_NIGHT
            float4 _PSXCharlotteAir;   // (PSXCharlotteLight.cginc)
          #endif
            float _PSXEmitKey;      // 1 = the halation glows by the emitter mask (alpha)
            float _PSXGradeSun;     // the owner's C11 choice: 0 (ships) .. 1 at a clear sunlit hour
            float _PSXGradeClear;   // the skyline pass's sky A/B (LookChoices.ClearDay, ships OFF): 1 at a clear sunlit hour
            // ...where the day's blues keep this much of their colour (the
            // owner's aerial: a deep blue sky and light blue/teal glass, which
            // GRADE_SAT_COOL's 0.72 turns grey-blue - its horizon sat 0.26,
            // ours 0.05 after the grade)
            #define GRADE_SAT_COOL_CLEAR  0.95

            // THE GRADE. Display-space numbers (the grade is done on gamma
            // values, like every grade); tools/grade/grade_proto.py is the
            // same arithmetic in numpy, and is how they were tuned against
            // the reference frames' measured floor, ceiling and saturation.
            #define GRADE_LIFT        float3(0.112, 0.108, 0.104)   // the matte floor
            #define GRADE_CEIL        float3(0.915, 0.935, 0.915)   // the cream ceiling
            #define GRADE_SAT_COOL    0.72    // what blues and greens keep of their colour...
            #define GRADE_SAT_WARM    0.96    // ...and what reds, oranges and yellows keep
            #define GRADE_CONTRAST    0.22    // how much of an S is mixed into the middle
            #define GRADE_WARM_MID    0.022   // the mids lean amber
            #define GRADE_OLIVE       0.10    // foliage greens pulled toward olive
            #define GRADE_VIGNETTE    0.20
            // The night end of the same grade, reached at _PSXGradeNight 1.
            #define GRADE_NIGHT_LIFT_CUT  0.80  // how much of the matte lift a full night takes away
            #define GRADE_VIGNETTE_NIGHT  0.34  // the corners at night
            #define GRADE_SAT_COOL_NIGHT  1.00  // what blues and greens keep at night
            // The owner's C11 choice (G1): how much of the lift a clear or
            // snowy sunlit hour takes away, at _PSXGradeSun 1. ON since
            // 2026-10-01 at a NIGHT-SIZED 0.80 (his "D", off player frames:
            // by day the full floor made every car pink or lavender, while
            // night already took 80% of it away).
            #define GRADE_SUN_LIFT_CUT    0.80
            // ...and the whole night picture is pushed a little PAST its own
            // colour. The day grade's faded print is 0.12-0.16 mean saturation;
            // the NFS night frames MEASURE 0.50-0.58, because at night almost
            // every lit pixel is lit by one coloured lamp (sodium orange, a red
            // tail light, a lit window) and the darks are that light's murk.
            // First shots of this pass with the day's fade still on: 0.30-0.49.
            // Multiplies `keep`, so it is exactly 1 - a no-op - by day.
            #define GRADE_SAT_NIGHT_BOOST 1.18
            #define GRADE_MOOD_LO         0.05  // the split-tone is full below this luma...
            #define GRADE_MOOD_HI         0.45  // ...and gone above this one: shadows only
            // THE LIT CITY (night v3, 2026-10-06): in Charlotte at night with the
            // lamp field on (_PSXLampFieldST.w, 0 everywhere else - Town and the
            // mountains are bit-identical) the sodium split-tone stops at a
            // lower luma, so the murk stays brown but a lamp-lit road keeps the
            // lamps' own (white LED) colour, and the mids' amber lean is cut.
            // Lit roads read sat 0.18-0.43 hue 31-42; the refs 0.06-0.21.
            #define CITY_MOOD_HI          0.20
            #define CITY_WARM_CUT         0.75
            // The halation: what is brighter than the knee bleeds, warm. The
            // knee (0.57 linear, 0.78 on the display) and the two ring widths
            // live with the blur that builds the glow: PSXHalation.shader and
            // Halation.cs.
            #define GLOW_GAIN         0.55
            #define GLOW_TINT         float3(1.00, 0.86, 0.66)

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            static const float bayer[16] =
            {
                 0.0,  8.0,  2.0, 10.0,
                12.0,  4.0, 14.0,  6.0,
                 3.0, 11.0,  1.0,  9.0,
                15.0,  7.0, 13.0,  5.0
            };

            // THE GLOW ITSELF (2026-10-16) is built once a frame, as a real
            // blur, by Halation.cs through Hidden/PSX/Halation: the excess over
            // the knee times the emitter mask, block-averaged to ~120 lines and
            // spread by two Gaussians as wide as the two rings that used to be
            // sampled HERE - sixteen taps per screen pixel, turned by the Bayer
            // cell, which printed ghost copies of a small bright lamp (the R32's
            // braking discs) in a ring round it. One bilinear tap at the source
            // pixel's centre, so the glow still steps with the PSX pixels.
            // _GlowOn 0 (a material nobody built a glow for): no halation.
            float3 Halation(float2 srcPixel)
            {
                if (_GlowOn < 0.5) return 0;
                float3 glow = tex2D(_GlowTex, (srcPixel + 0.5) * _MainTex_TexelSize.xy).rgb;
                // A linear excess is worth about half of itself on the
                // display near the knee (the old taps' 0.53 / 12.8 of a
                // weighted sum; the glow is already the weighted mean).
                #ifndef UNITY_COLORSPACE_GAMMA
                return glow * 0.53;
                #else
                return glow;
                #endif
            }

            // HOW THE NIGHT TERMS ARE WRITTEN. Each one is the day's own
            // expression, untouched, PLUS (or minus) a night term that is
            // multiplied by `night` (or, for the mood, a uniform branch that
            // is not taken). At night 0 each added term is an exact zero, so
            // a daylight frame runs the same arithmetic on the same constants
            // it always did - bit for bit, not merely "within a rounding".
            // Folding the night into the constants instead (a lerp of lerps,
            // `lift + (GRADE_CEIL - lift) * s`) turns a literal the compiler
            // folds into a subtraction done at run time, which can land an
            // ulp away and flip a pixel over a quantizer step.
            float3 Grade(float3 c, float2 uv, float3 glow)
            {
                // 0 all day, 1 at full night (TimeOfDay.GradeNightFor).
                float night = saturate(_PSXGradeNight);
                float cityLit = night * step(0.5, _PSXLampFieldST.w);

                c += glow * GLOW_GAIN * GLOW_TINT;

                // Foliage greens toward olive.
                float greenness = saturate((c.g - max(c.r, c.b)) * 3.0);
                c.r += greenness * GRADE_OLIVE * c.g;
                c.b -= greenness * GRADE_OLIVE * 0.5 * c.g;

                // Colour fades, by how warm it is - and at night the cool
                // colours fade far less: the day grade's 0.72 would turn a
                // blue night sky and an orange sodium street into one beige.
                // (That is lerp(lerp(COOL, COOL_NIGHT, night), WARM, warm),
                // written as the day's lerp plus its night difference.)
                float l = dot(c, float3(0.299, 0.587, 0.114));
                float warm = saturate((c.r - c.b) * 2.5);
                float keep = lerp(GRADE_SAT_COOL, GRADE_SAT_WARM, warm)
                           + (GRADE_SAT_COOL_NIGHT - GRADE_SAT_COOL) * night * (1.0 - warm);
                keep *= 1.0 + (GRADE_SAT_NIGHT_BOOST - 1.0) * night;
                // (the sky A/B: an exact zero term at _PSXGradeClear 0, which ships)
                keep += (GRADE_SAT_COOL_CLEAR - GRADE_SAT_COOL) * saturate(_PSXGradeClear) * (1.0 - warm) * (1.0 - night);
                c = l + (c - l) * keep;
                c = saturate(c);

                // THE SHADOW SPLIT-TONE: the darks lean to the hour's hue
                // (_PSXMood, TimeOfDay.MoodFor) and the lights keep their own.
                // The hue is normalised to luminance 1 so the tint moves
                // colour, not brightness; `l` is the luma the desaturation
                // just preserved. Saturated after, because a blue hue of
                // luminance 1 carries a blue channel over 1.
                if (_PSXMood.a > 0.0)
                {
                  #ifdef PSX_CLT_NIGHT
                    float3 shadowTint = lerp(_PSXMood.rgb, float3(0.57,0.78,1.0), _PSXCharlotteAir.x);
                    float3 hue = shadowTint / max(dot(shadowTint, float3(0.299, 0.587, 0.114)), 1e-3);
                  #else
                    float3 hue = _PSXMood.rgb / max(dot(_PSXMood.rgb, float3(0.299, 0.587, 0.114)), 1e-3);
                  #endif
                    float sh = 1.0 - smoothstep(GRADE_MOOD_LO, lerp(GRADE_MOOD_HI, CITY_MOOD_HI, cityLit), l);
                    c = saturate(lerp(c, c * hue, saturate(_PSXMood.a) * sh));
                }

                // A little S in the middle, and the mids lean amber.
                c = lerp(c, c * c * (3.0 - 2.0 * c), GRADE_CONTRAST);
                l = dot(c, float3(0.299, 0.587, 0.114));
                float mid = 4.0 * l * (1.0 - l);
                float amber = GRADE_WARM_MID * (1.0 - CITY_WARM_CUT * cityLit);
                c.r += amber * mid;
                c.b -= amber * mid;

                // The floor and the ceiling. `lift` is the floor THIS hour
                // has: the matte lift is veiling glare, and at night there is
                // little light to veil with, so it fades toward a fifth of
                // itself. The ONE lift for both the remap and the vignette
                // below - a vignette falling to the day's floor would leave
                // the corners greyer than the middle of a night frame.
                // Written as the day's remap minus the lift night gives back:
                // it IS lift + (GRADE_CEIL - lift) * s.
                // And on an UNLIT night (NightDark, 2026-10-13) the last of it
                // goes too: with no lamp, no city glow and no moon to veil
                // with, black is black (Touge Attack's median is 0). At
                // _PSXNightDark 0 - every lit night and every day - this is
                // the line it always was.
                float3 lift = GRADE_LIFT * (1.0 - GRADE_NIGHT_LIFT_CUT * night) * (1.0 - saturate(_PSXNightDark));
                float3 given = GRADE_LIFT - lift;
                // G1, the owner's C11 choice (see the header): a uniform
                // branch, not taken at _PSXGradeSun 0 - which is every frame
                // until he says yes - so the grade above is untouched.
                if (_PSXGradeSun > 0.0)
                {
                    lift -= GRADE_LIFT * (GRADE_SUN_LIFT_CUT * saturate(_PSXGradeSun));
                    given = GRADE_LIFT - lift;
                }
                float3 s = saturate(c);
                c = GRADE_LIFT + (GRADE_CEIL - GRADE_LIFT) * s - given * (1.0 - s);

                // The lens falls off toward the corners - down to the floor,
                // not to black; deeper at night (GRADE_VIGNETTE_NIGHT), down
                // to the night's lower floor. The return IS
                // lift + (c - lift) * vig.
                float2 q = (uv - 0.5) * 2.0;
                float r2 = dot(q, q) * 0.5;
                float fall = saturate((r2 - 0.25) / 0.75);
                float vig = 1.0 - GRADE_VIGNETTE * fall * sqrt(fall)
                          - (GRADE_VIGNETTE_NIGHT - GRADE_VIGNETTE) * night * fall * sqrt(fall);
                return GRADE_LIFT + (c - GRADE_LIFT) * vig - given * (1.0 - vig);
            }

            // THE PC PICTURE'S EDGES (2026-11-03, the PS3-PS4 target). FXAA
            // 3.11, the quality path's eight-step edge search, on the
            // framebuffer as it is shown (HD in the PC tier: one buffer pixel a
            // screen pixel, sampled bilinear - PSXCameraOutput - so the
            // half-pixel taps blend). Before the grade, so the grade's lift
            // and vignette are not smeared along an edge; the HUD is in this
            // buffer too and is smoothed with everything else. Luma is the
            // square root of linear luminance: near enough the display's
            // gamma for finding edges, and one sqrt a tap.
            #define FXAA_EDGE      0.125   // an edge: 1/8 of its brightest neighbour...
            #define FXAA_EDGE_MIN  0.0625  // ...and never under this (night murk is not an edge)
            #define FXAA_SUBPIX    0.5     // sub-pixel smoothing (FXAA's default 0.75 softened the HUD's type)
            // the edge search's strides after the first pixel (FXAA's quality preset 12)
            static const float FxaaSteps[7] = { 1.5, 2.0, 2.0, 2.0, 2.0, 4.0, 8.0 };

            float FxaaLuma(float3 c) { return sqrt(max(dot(c, float3(0.299, 0.587, 0.114)), 0.0)); }
            float3 FxaaTap(float2 uv) { return tex2Dlod(_MainTex, float4(uv, 0, 0)).rgb; }
            float FxaaL(float2 uv) { return FxaaLuma(FxaaTap(uv)); }

            float3 Fxaa(float2 posM)
            {
                float2 px = _MainTex_TexelSize.xy;
                float3 rgbM = FxaaTap(posM);
                float lumaM = FxaaLuma(rgbM);
                // FXAA's compass: north is -v
                float lumaS = FxaaL(posM + float2(0, px.y));
                float lumaE = FxaaL(posM + float2(px.x, 0));
                float lumaN = FxaaL(posM - float2(0, px.y));
                float lumaW = FxaaL(posM - float2(px.x, 0));
                float rangeMax = max(max(lumaN, lumaW), max(max(lumaE, lumaS), lumaM));
                float rangeMin = min(min(lumaN, lumaW), min(min(lumaE, lumaS), lumaM));
                float range = rangeMax - rangeMin;
                if (range < max(FXAA_EDGE_MIN, rangeMax * FXAA_EDGE)) return rgbM;

                float lumaNW = FxaaL(posM + float2(-px.x, -px.y));
                float lumaSE = FxaaL(posM + float2( px.x,  px.y));
                float lumaNE = FxaaL(posM + float2( px.x, -px.y));
                float lumaSW = FxaaL(posM + float2(-px.x,  px.y));

                // which way the edge runs
                float lumaNS = lumaN + lumaS, lumaWE = lumaW + lumaE;
                float edgeHorz = abs(-2.0 * lumaW + lumaNW + lumaSW) + 2.0 * abs(-2.0 * lumaM + lumaNS) + abs(-2.0 * lumaE + lumaNE + lumaSE);
                float edgeVert = abs(-2.0 * lumaS + lumaSW + lumaSE) + 2.0 * abs(-2.0 * lumaM + lumaWE) + abs(-2.0 * lumaN + lumaNW + lumaNE);
                bool horzSpan = edgeHorz >= edgeVert;

                // how far the pixel stands from its neighbourhood: the sub-pixel blend
                float subpixA = 2.0 * (lumaNS + lumaWE) + lumaNW + lumaSE + lumaNE + lumaSW;
                float subpixC = saturate(abs(subpixA * (1.0 / 12.0) - lumaM) / range);
                float subpixF = (-2.0 * subpixC + 3.0) * subpixC * subpixC;
                float subpixH = subpixF * subpixF * FXAA_SUBPIX;

                // the side of the edge M's pair lies on
                float lengthSign = horzSpan ? px.y : px.x;
                if (!horzSpan) { lumaN = lumaW; lumaS = lumaE; }
                float gradientN = lumaN - lumaM, gradientS = lumaS - lumaM;
                bool pairN = abs(gradientN) >= abs(gradientS);
                float gradient = max(abs(gradientN), abs(gradientS));
                if (pairN) lengthSign = -lengthSign;
                float lumaNN = (pairN ? lumaN : lumaS) + lumaM;

                // walk both ways along the edge until it ends
                float2 posB = posM;
                float2 offNP = horzSpan ? float2(px.x, 0) : float2(0, px.y);
                if (horzSpan) posB.y += lengthSign * 0.5; else posB.x += lengthSign * 0.5;
                float2 posN = posB - offNP, posP = posB + offNP;
                float gradientScaled = gradient * 0.25;
                float lumaMM = lumaM - lumaNN * 0.5;
                float lumaEndN = FxaaL(posN) - lumaNN * 0.5;
                float lumaEndP = FxaaL(posP) - lumaNN * 0.5;
                bool doneN = abs(lumaEndN) >= gradientScaled;
                bool doneP = abs(lumaEndP) >= gradientScaled;
                UNITY_UNROLL
                for (int k = 0; k < 7; k++)
                {
                    if (doneN && doneP) break;
                    if (!doneN) { posN -= offNP * FxaaSteps[k]; lumaEndN = FxaaL(posN) - lumaNN * 0.5; doneN = abs(lumaEndN) >= gradientScaled; }
                    if (!doneP) { posP += offNP * FxaaSteps[k]; lumaEndP = FxaaL(posP) - lumaNN * 0.5; doneP = abs(lumaEndP) >= gradientScaled; }
                }

                // where along the span M is, and so how far to slide its sample
                float dstN = horzSpan ? posM.x - posN.x : posM.y - posN.y;
                float dstP = horzSpan ? posP.x - posM.x : posP.y - posM.y;
                bool lumaMLTZero = lumaMM < 0.0;
                bool goodSpanN = (lumaEndN < 0.0) != lumaMLTZero;
                bool goodSpanP = (lumaEndP < 0.0) != lumaMLTZero;
                bool directionN = dstN < dstP;
                float dst = min(dstN, dstP);
                bool goodSpan = directionN ? goodSpanN : goodSpanP;
                float pixelOffset = 0.5 - dst / (dstP + dstN);
                float offset = max(goodSpan ? pixelOffset : 0.0, subpixH);
                if (horzSpan) posM.y += offset * lengthSign; else posM.x += offset * lengthSign;
                return FxaaTap(posM);
            }

            fixed4 frag (v2f i) : SV_Target
            {
                // a uniform branch, not ?: - HLSL's select would run the FXAA
                // on every pixel of the web and phone pictures that never ask
                float3 col;
                UNITY_BRANCH
                if (_Fxaa > 0.5) col = Fxaa(i.uv);
                else col = tex2D(_MainTex, i.uv).rgb;
                // THE UPSCALE'S SHARPEN (RENDER SCALE under 100 %): an unsharp
                // mask from the four neighbours one FRAMEBUFFER pixel away,
                // held inside those five samples' own range - so an edge gets
                // steeper and never rings past either side of it.
                UNITY_BRANCH
                if (_Sharpen > 0.001)
                {
                    float2 sts = _MainTex_TexelSize.xy;
                    float3 sn = FxaaTap(i.uv + float2(0.0, -sts.y)), ss = FxaaTap(i.uv + float2(0.0, sts.y));
                    float3 se = FxaaTap(i.uv + float2(sts.x, 0.0)), sw = FxaaTap(i.uv - float2(sts.x, 0.0));
                    float3 smn = min(col, min(min(sn, ss), min(se, sw)));
                    float3 smx = max(col, max(max(sn, ss), max(se, sw)));
                    col = clamp(col + (col - (sn + ss + se + sw) * 0.25) * _Sharpen, smn, smx);
                }

                // QUANTIZE IN GAMMA SPACE. The project renders in linear
                // colour, so the framebuffer sample here is linear, and 31
                // steps of LINEAR light are nothing like the PS1's 31 steps:
                // the first step above black is already 19% grey on the
                // display and everything darker than that is a dither between
                // black and it. That crushed every shadow in the game to a
                // speckle - the dark side of a car, a night road, the sills -
                // and reads as "flat" because it IS flat: the darks have two
                // levels. The PS1's 15-bit framebuffer was gamma-encoded, so
                // its steps were perceptually even. Convert, quantize, convert
                // back; the display encode at the end of the pipeline then
                // lands the values where the console would have put them.
                #ifndef UNITY_COLORSPACE_GAMMA
                col = LinearToGammaSpace(col);
                #endif

                // Dither in source-pixel space so the pattern is 1:1 with the low-res buffer
                float2 srcPixel = floor(i.uv * _MainTex_TexelSize.zw);
                int idx = (int)(fmod(srcPixel.x, 4.0)) + 4 * (int)(fmod(srcPixel.y, 4.0));
                float threshold = (bayer[idx] + 0.5) / 16.0 - 0.5;

                // The grade goes in BEFORE the quantizer, so its gradients
                // are dithered like everything else's.
                if (_Grade > 0.001)
                    col = lerp(col, Grade(col, i.uv, _GlowOff > 0.5 ? float3(0, 0, 0) : Halation(srcPixel)), _Grade);

                float levels = pow(2.0, _ColorDepth) - 1.0;
                col += threshold * (_DitherStrength / levels);
                col = floor(col * levels + 0.5) / levels;

                #ifndef UNITY_COLORSPACE_GAMMA
                col = GammaToLinearSpace(col);
                #endif
                return fixed4(col, 1);
            }
            ENDCG
        }
    }
}
