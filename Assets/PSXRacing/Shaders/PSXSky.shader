// The sky, and the one thing in this game allowed to look better than the rest
// of it.
//
// That is not a slip in the art direction, it is the art direction: a PS1 or
// N64 game spent almost nothing on its skybox at runtime (a handful of polygons
// at infinity, no lighting, no z, no overdraw worth the name) and so could
// afford to hang a photograph up there while the road underneath it was a 64 px
// tile. Ridge Racer, Gran Turismo and Wave Race all look like this. The owner's
// words: "skyboxes and distant art around maps on PSX and N64 normally looked
// better than the 3D textures... part of driving is enjoying the view."
//
// So this samples a real equirectangular sky, and everything else in here is
// about making a photograph belong to a scene that is not one:
//
//   * IT WEARS THE HOUR'S COLOURS. _Tint pulls the photo toward the same three
//     gradient stops this shader used to be built from, so the seven hours are
//     still seven hours rather than seven photographs.
//   * IT MEETS THE FOG. The band either side of the horizon fades to
//     _HorizonColor, which the hour table keeps in step with the fog colour.
//     Without it the world ends at a hard line where the terrain stops.
//   * IT TURNS TO FACE THE SUN. _Rotation spins the panorama about Y so its
//     baked sun lands where the scene's directional light actually is.
//     TimeOfDay computes it FROM the light, so the two cannot drift apart.
//   * IT DOES NOT QUANTIZE. PSXBlit already does the 15-bit cut with a 4x4
//     Bayer dither over the whole frame, which is what a PS1 did and is why its
//     gradients did not band. The `floor(col * 31) / 31` that used to be at the
//     bottom of this file was a SECOND quantize with no dither: invisible on a
//     flat gradient, and tree rings on a photographed sky.
//
// With no panorama assigned it is the old three-stop gradient, exactly.
Shader "PSX/Sky"
{
    Properties
    {
        _TopColor ("Top", Color) = (0.18, 0.16, 0.38, 1)
        _HorizonColor ("Horizon", Color) = (0.95, 0.60, 0.40, 1)
        _BottomColor ("Bottom", Color) = (0.25, 0.20, 0.22, 1)
        _HorizonSharpness ("Horizon Sharpness", Range(1, 16)) = 5
        [NoScaleOffset] _MainTex ("Panorama (equirect)", 2D) = "white" {}
        _PanoAmount ("Panorama Amount", Range(0, 1)) = 0
        _Rotation ("Rotation (deg)", Float) = 0
        _Tint ("Hour Tint", Range(0, 1)) = 0.55
        _Exposure ("Exposure", Range(0.1, 3)) = 1
        _HorizonFade ("Horizon Fade", Range(0.005, 0.5)) = 0.10
        _Stars ("Stars", Range(0, 1)) = 0
        // 1 = the DYNAMIC sky (PSXAtmosphere.cginc) instead of the photograph:
        // the owner's switch (SkyModePrefs), set by TimeOfDay.ApplySky.
        _Dynamic ("Dynamic sky", Float) = 0
        // Toward the sun as this sky SHOWS it (TimeOfDay.ApplySky: the
        // photograph's measured sun height on the light's bearing; w = 1 when
        // set). The emitter disc sits there; w = 0 keeps it on the light.
        [HideInInspector] _SunSeen ("Sun as shown", Vector) = (0, 0, 0, 0)
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            // Charlotte's night air (CharlotteAir.cs; a global keyword, set at dusk and night with LAB "UPTOWN LOOK" on)
            #pragma multi_compile_fragment __ PSX_CLT_NIGHT
            #include "UnityCG.cginc"

            fixed4 _TopColor;
            fixed4 _HorizonColor;
            fixed4 _BottomColor;
            float _HorizonSharpness;
            sampler2D _MainTex;
            float _PanoAmount;
            float _Rotation;
            float _Tint;
            float _Exposure;
            float _HorizonFade;
            float _Stars;
            float _Dynamic;
            float4 _PSXN4SkyZen, _PSXN4SkyHor;   // NIGHT 4's gradient: overhead, low (w the city glow's share)
          #ifdef PSX_CLT_NIGHT
            #include "PSXCharlotteLight.cginc"
          #endif
            float4 _SunSeen;
            // THE SUN IN THE HAZE (the DAY PASS, 2026-09-21; PSXSunShadow.cginc
            // and TimeOfDay.FogSunFor). The world's fog is brighter toward the
            // sun now, and the horizon band below IS the fog's colour - the two
            // are one pair - so it takes the same term from the same globals.
            // SKY_SUN_GLOW is the share of it the sky ABOVE the band takes: the
            // air is thinner up there, and the photograph has its own sun.
            float4 _PSXLightDir;
            float4 _PSXFogSun;
            float4 _PSXFogColor;
            // CLEAR-WEATHER BAND CUT (TimeOfDay): 0 = the full horizon band (fog,
            // rain, any scene that never applied an hour), 1 = none. Owner
            // 2026-11-09: a pale haze band in the dusk sky outside fog and rain.
            float _PSXHorizonBandCut;
            #define SKY_SUN_GLOW 0.45
            // The horizon ring (PSXFogRing.cginc): the band below is the fog's
            // colour, so it takes the fog's ratio by bearing - through this
            // material's own rotation, the one the photograph is turned by.
            #include "PSXFogRing.cginc"
            #include "PSXAtmosphere.cginc"
            // THE COLOUR PASS (C3, PSXTone.cginc): the sky is where the owner
            // signed it off. It is not lit by anything, so it is never
            // EXPOSED; it takes the eye's adaptation (1 until C10) and the
            // tone curve's shoulder CHANNEL BY CHANNEL (PSXToneSky), which
            // leaves every channel under 0.76 exactly as it was and turns the
            // clip of the rest into a roll-off. Measured, 2026-09-29, S1 noon:
            // the photograph's blue is over 1.0 across the whole top of the
            // sky and its clouds over 1.0 in all three, the flat cream the
            // owner's noon frame had; the hue-keeping curve the lit surfaces
            // take would have darkened that sky 13%, and no curve at all left
            // the clouds on the grade's ceiling (p99 235). The DYNAMIC sky
            // ends in its own 1 - exp(-x) (PSXAtmosphere.cginc), its only
            // curve above the horizon band.
            #include "PSXTone.cginc"
            // THE FAR HAZE v2 (PSXFarHaze.cginc): the band is never brighter than
            // the dome a few degrees over it - the same sky row the land's fog
            // is held to, so land, band and dome stay one paint.
            float _PSXSkyRotation;
            #include "PSXFarHaze.cginc"
            // (weatherlayers-1223) the rain hanging under a shower's cloud, and that cloud where none are marched
            #define PSX_SHOWER_SKY
            #include "PSXShower.cginc"
            // The EMITTER MASK in the sky: the sun's disc, and nothing else, so
            // a bright noon sky no longer haloes onto itself and over the
            // skyline. Taken from the scene's own light (the direction the
            // photograph is turned to face), not from the picture's
            // brightness: the noon photograph is over 1.0 in its blue across
            // most of the sky (measured, 2026-09-29), and a brightness test
            // marked the whole sky a light source. Cosines of the disc's
            // angular radius: full inside 1.5 degrees, gone by 4.
            #define SKY_SUN_COS_IN    0.99966
            #define SKY_SUN_COS_OUT   0.99756
            // THE NIGHT SKY (the Tidewater pass). Stars twinkle - more near
            // the horizon, where the air is thicker - and a band of the Milky
            // Way crosses the sky: denser stars and a faint glow along a great
            // circle whose pole is MILKY_POLE.
            #define TWINKLE_HIGH   0.06   // twinkle depth overhead
            #define TWINKLE_LOW    0.30   // and near the horizon
            #define MILKY_POLE     float3(0.34, 0.52, -0.78)
            #define MILKY_WIDTH    3.6    // band = exp(-(dot(dir, pole) * WIDTH)^2)
            #define MILKY_STARS    0.10   // extra share of cells holding a star inside the band
            #define MILKY_GLOW     float3(0.030, 0.032, 0.042)
            // THE CITY'S GLOW (owner, 2026-10-24, an NFS night frame: the
            // skyline black against a lit haze). A lit city lights the air
            // over it: low over its bearing the night sky is brighter, and
            // its towers stand black against that. IN THE SKY ONLY - nothing
            // in front of it is tinted (the owner's rule: no fog unless the
            // weather is Fog). Pushed by CityWorld (CityFarLand.PushGlow):
            // _PSXCityGlow xz the glow's centre (uptown), y the lit city's
            // radius in metres, w its strength (0 = off: every other venue,
            // every day hour, fog); _PSXCityGlowCol rgb its colour (linear),
            // a the height of the lit air in metres. Across: a Gaussian in the
            // bearing, as wide as the city's angular radius from here (all
            // round once inside it); up: a Gaussian over the lit air's height
            // as seen from here, never under GLOW_MIN_EL (measured 2026-10-24:
            // an e-folding one lifted the sky 30 degrees up from 17 to 35-48).
            #define GLOW_MIN_EL    0.035   // radians: the least angular height of the glow
            #define GLOW_ROUND     0.25    // share of the glow all round the horizon when inside the city
            // (_PSXCityGlow, _PSXCityGlowCol: declared in PSXVolClouds.cginc,
            // whose cloud bases take the same glow.)
            float3 CityGlow(float3 dir)
            {
                if (_PSXCityGlow.w <= 0.0) return float3(0, 0, 0);
                float2 to = _PSXCityGlow.xz - _WorldSpaceCameraPos.xz;
                float d = length(to);
                float R = max(_PSXCityGlow.y, 1.0);
                float2 h = dir.xz;
                float hl = length(h);
                float cosB = hl > 1e-4 && d > 1e-3 ? dot(h / hl, to / d) : 1.0;
                float ang = acos(clamp(cosB, -1.0, 1.0));
                float angR = atan2(R, max(d, 1.0));
                float across = exp(-(ang * ang) / (angR * angR));
                float inside = saturate(1.0 - d / R);
                across = max(across, GLOW_ROUND * inside);
                float elR = max(atan2(_PSXCityGlowCol.a, max(d, R * 0.5)), GLOW_MIN_EL);
                float el = asin(clamp(dir.y, -1.0, 1.0));
                float u = max(el, 0.0) / elR;
                float up = exp(-u * u);
                return _PSXCityGlowCol.rgb * (_PSXCityGlow.w * across * up);
            }

            struct appdata { float4 vertex : POSITION; };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 viewDir : TEXCOORD0;
            };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.viewDir = v.vertex.xyz;
                return o;
            }

            // One star field, cheap: chop the sphere into cells and put at most
            // one point in each, at a hashed offset inside it. Sizing the cells
            // off the DIRECTION rather than off screen space is what nails a
            // star to the sky while the car turns underneath it.
            // Dave Hoskins' hash13, sine-free: sin() of a large argument loses
            // its fraction on a mobile GPU, and the old hash put the same
            // stars in rows there (PSX/Lit's PSXLitHash says the same).
            float StarHash(float3 p3)
            {
                p3 = frac(p3 * 0.1031);
                p3 += dot(p3, p3.zyx + 31.32);
                return frac((p3.x + p3.y) * p3.z);
            }

            float StarField(float3 dir, float density)
            {
                float3 p = dir * 190.0;
                float3 cell = floor(p);
                float3 f = p - cell;
                float h = StarHash(cell);
                // Most cells are empty. A star in one cell in fourteen is a
                // country sky; a star in every cell is white noise.
                if (h > density) return 0.0;
                h /= density;
                float3 at = float3(frac(h * 137.13), frac(h * 311.7), frac(h * 71.9));
                float d = length(f - at);
                // Magnitude varies per star, and the faint ones are most of them.
                float mag = 0.35 + frac(h * 953.7) * 0.65;
                // Twinkle: each star on its own beat, harder low in the sky.
                float depth = lerp(TWINKLE_LOW, TWINKLE_HIGH, saturate(dir.y * 2.0));
                float tw = 1.0 + sin(_Time.y * (h * 9.0 + 5.0) + h * 40.0) * depth;
                return saturate(1.0 - d * 6.0) * mag * tw;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float3 dir = normalize(i.viewDir);
                float y = dir.y;

                // The three-stop gradient. Still the whole shader when no
                // panorama is assigned, and the tint target when one is.
                float above = pow(saturate(y), 1.0 / _HorizonSharpness * 4.0);
                float below = pow(saturate(-y), 0.35);
                fixed3 grad = lerp(_HorizonColor.rgb, _TopColor.rgb, above);
                grad = lerp(grad, _BottomColor.rgb, below);

                fixed3 col = grad;
                float moonVeil = 1.0;   // what the photograph's own cloud leaves of the moon's disc (PSXMoon.cginc)
                // How much of the sky behind the dynamic sky's clouds shows:
                // the stars go under them, and so does the sun's emitter.
                float cloudT = 1.0;
                // NIGHT 4: the stars are added after the lit city's gradient (below), not into the source
                float3 starAdd = float3(0, 0, 0), milkyAdd = float3(0, 0, 0);
                if (_Dynamic > 0.5)
                {
                    // THE DYNAMIC SKY (PSXAtmosphere.cginc), with the stars
                    // under it the way they go under the photograph's cloud.
                    col = PSXDynamicSkyT(dir, cloudT);
                    if (_Stars > 0.001)
                    {
                        float lum = dot(col, float3(0.299, 0.587, 0.114));
                        float clear = saturate(1.0 - lum * 3.2) * cloudT;
                        float high = saturate((y - 0.04) * 5.0);
                        float band = exp(-pow(dot(dir, normalize(MILKY_POLE)) * MILKY_WIDTH, 2.0));
                        starAdd = StarField(dir, 0.072 + MILKY_STARS * band) * _Stars * clear * high;
                        milkyAdd = MILKY_GLOW * band * _Stars * clear * high;
                    }
                }
                else if (_PanoAmount > 0.001)
                {
                    // Equirectangular lookup. u wraps with azimuth; v is the
                    // SINE of the elevation, so the photographed horizon lands
                    // at exactly v = 0.5 whatever the camera is doing.
                    float u = atan2(dir.z, dir.x) * (0.5 / UNITY_PI) + 0.5 + _Rotation / 360.0;
                    float v = 0.5 + asin(clamp(y, -1.0, 1.0)) / UNITY_PI;
                    // Sampled with EXPLICIT gradients, because u is built from
                    // atan2 and therefore jumps from 1 back to 0 down one
                    // meridian of the sky. The hardware reads that jump as a
                    // whole texture's worth of detail in one pixel, picks the
                    // smallest mip, and draws a blurred vertical stripe from
                    // horizon to zenith — the classic equirect seam, and it
                    // lands in a different place every time the panorama is
                    // rotated. Subtracting the wrap turns the spike back into
                    // the real one-texel step it is.
                    float2 uv = float2(u, v);
                    float2 gx = ddx(uv), gy = ddy(uv);
                    if (abs(gx.x) > 0.5) gx.x -= sign(gx.x);
                    if (abs(gy.x) > 0.5) gy.x -= sign(gy.x);
                    fixed3 pano = tex2Dgrad(_MainTex, uv, gx, gy).rgb * _Exposure;
                    // THE MOON BEHIND THE PHOTOGRAPH'S CLOUD (PSXMoon.cginc)
                    if (_PSXMoon2.x > 0.5) moonVeil = PSXMoonBehind(_MainTex, uv, dir);

                    // Wear the hour. The photograph keeps its structure and its
                    // luminance; the palette supplies the colour. Times two
                    // because a mid-grey palette stop would otherwise halve the
                    // brightness of the sky every time the tint went up.
                    fixed3 tinted = pano * grad * 2.0;
                    pano = lerp(pano, tinted, _Tint);

                    // Stars go UNDER the cloud, not over it: scaling them by how
                    // dark the photograph is here means a moonlit bank of cloud
                    // occludes them, which is most of why a real night sky reads
                    // as having depth at all. Added AFTER the tint, because the
                    // tint is what darkens the night sky and a star it dimmed
                    // with everything else would be no star.
                    if (_Stars > 0.001)
                    {
                        float lum = dot(pano, float3(0.299, 0.587, 0.114));
                        float clear = saturate(1.0 - lum * 3.2);
                        // None below the horizon, and none in the haze just
                        // above it, where a real star is extinguished.
                        float high = saturate((y - 0.04) * 5.0);
                        float band = exp(-pow(dot(dir, normalize(MILKY_POLE)) * MILKY_WIDTH, 2.0));
                        starAdd = StarField(dir, 0.072 + MILKY_STARS * band) * _Stars * clear * high * _PanoAmount;
                        milkyAdd = MILKY_GLOW * band * _Stars * clear * high * _PanoAmount;
                    }


                    col = lerp(grad, pano, _PanoAmount);
                    // NIGHT 4: the photograph darkened over the lit city as the dynamic sky is
                    if (_PSXNight4.w > 0.5 && _PSXN3Sky > 0.001) col *= _PSXN3Sky;
                }
                // NIGHT 4 (StreetLights.Night4.cs): ONE NIGHT SKY over the lit city - a smooth
                // gradient (near-black overhead, a little lighter low down) with the source sky's
                // clouds kept only as a faint modulation of it, the stars over it, eased in with
                // the city and the hour; the city's own low warm glow is added below
                if (_PSXNight4.w > 0.5 && _PSXNight4.x > 0.001)
                {
                    float3 baseN4 = lerp(_PSXN4SkyHor.rgb, _PSXN4SkyZen.rgb, sqrt(saturate(y)));
                    col = lerp(col, baseN4, saturate(_PSXNight4.y) * _PSXNight4.x);
                }
                // THE MOON (moon-1221, PSXMoon.cginc): the disc where the real moon is, in front of the stars
                // - and the photograph lit round it, in this one place: with the glow inside the photograph's own
                // branch the Direct3D compiler ran out of stack (2026-12-21)
                [branch] if (_Dynamic < 0.5 && _PSXMoon2.x > 0.5) col = PSXMoonlitSky(dir, col);
                float moonCover;
                float3 moonCol = PSXMoonDisc(dir, moonCover) * moonVeil;
                // the disc hides the stars behind it; the Milky Way's glow it does not, or its dark side is a hole
                // blacker than the sky (PC136's 19 November moon) - and moonlight washes both out
                float3 moonHalo = float3(0, 0, 0);
                [branch] if (_PSXMoon2.x > 0.5)
                {
                    float seen = PSXMoonStars(dir);
                    starAdd *= seen * (1.0 - moonCover); milkyAdd *= seen;
                    moonHalo = PSXMoonHalo(dir);
                }
                col += starAdd + milkyAdd;

                // Into the fog at the horizon, from both sides. This is what
                // stops the terrain ending at a visible line: the last band of
                // sky IS the fog colour, so the two meet in the same paint.
                float3 sunHaze = float3(0, 0, 0);
                if (_PSXFogSun.a >= 1.0)
                {
                    float toward = saturate(dot(dir, normalize(_PSXLightDir.xyz)));
                    sunHaze = _PSXFogSun.rgb * pow(toward, _PSXFogSun.a);
                    col += sunHaze * (SKY_SUN_GLOW * saturate(y * 4.0 + 0.2));
                }
                float showerSeen = 1.0;
                [branch] if (_PSXShower.x > 0.5)
                    col = PSXShowerSky(dir, col, _Dynamic > 0.5 ? _PSXFogColor.rgb : _HorizonColor.rgb,
                                       _PSXShowerSky.w > 1.5 && (_Dynamic < 0.5 || _PSXVolOn < 0.5) ? 1.0 : 0.0, showerSeen);
                float hz = saturate(1.0 - abs(y) / _HorizonFade);
                // The dynamic sky's band is the FOG's colour by bearing, which
                // DynamicSky.Ring sets from the scattering itself (orange toward
                // a low sun, blue-violet opposite): the same paint the land
                // fades into, in every direction. The photograph keeps its
                // hour's horizon stop, which its own ring was measured against.
                float3 bandCol = _Dynamic > 0.5 ? _PSXFogColor.rgb : _HorizonColor.rgb;
                // THE COLOUR PASS (see the note by the include): the eye's
                // adaptation on all of it, and the shoulder channel by channel
                // on the photograph, the band and the ground - the band exactly
                // as the land's fog takes it (PSXFogTone), so the two still
                // meet in the same paint. The dynamic sky above the band keeps
                // its own 1 - exp(-x), its only curve. All a no-op with the
                // tone off.
                // An UNLIT night (NightDark, 2026-10-13): the sky, the photo's
                // band and the ground below keep PSX_SKY_DARK_KEEP of
                // themselves; the dynamic sky's band is the fog colour, which
                // C# has already scaled by the same share (the pair rule).
                // Exactly 1 at any hour but an unlit night.
                float keep = PSXNightSkyKeep();
                if (_Dynamic < 0.5) bandCol *= keep;
                float adapt = PSXAdaptGain();
                float3 upper = col * (adapt * keep);
                if (_Dynamic < 0.5) upper = PSXToneSky(upper);
                float3 bandRing = bandCol * PSXFogRing(dir, _Rotation);
                float bandW = hz * hz * (1.0 - saturate(_PSXHorizonBandCut));
                if (_PSXFarHaze.x > 0.5 && bandW > 0.0)
                    bandRing *= PSXFarHazeKeep(dot(bandRing, PSX_FARHAZE_LUM), dot(PSXSkyBehind(dir), PSX_FARHAZE_LUM),
                                               dot(sunHaze, PSX_FARHAZE_LUM));
                col = lerp(upper, PSXToneSky((bandRing + sunHaze) * adapt), bandW);
              #ifdef PSX_CLT_NIGHT
                // Preserve the source panorama or dynamic clouds as luminance detail. Work
                // below the moon and city glow. This is a vertical scattering profile, with a
                // thin solar band at blue hour only, aligned with the actual sun bearing.
                float cityAir = saturate(CltLightWeight());
                [branch] if (cityAir > 0.001)
                {
                    col = lerp(col, CltAirColour(col, dir, _PSXLightDir.xz), cityAir);
                }
              #endif
                // the moon over it all, through the clouds that cover it (the computed sky's; the photograph's
                // cover is MoonSky's veil by the weather) and sinking into the horizon's haze
                // (its halo is seen on a cloud that covers it too: a quarter of it)
                float moonT = _Dynamic > 0.5 ? cloudT : 1.0;
                col += (moonCol * moonT + moonHalo * (0.25 + 0.75 * moonT)) * (adapt * (1.0 - 0.6 * bandW));
                // THE CITY'S GLOW (above), over the band and the sky alike
              #ifdef PSX_CLT_NIGHT
                float3 cityDome = CityGlow(dir);
                cityDome = lerp(cityDome,float3(0.30,0.47,0.79)*min(0.020,dot(cityDome,float3(0.37,0.53,0.10))),cityAir);
                col += cityDome * adapt * (_PSXNight4.w > 0.5 ? lerp(1.0, _PSXN4SkyHor.w, _PSXNight4.x) : 1.0);
              #else
                col += CityGlow(dir) * adapt * (_PSXNight4.w > 0.5 ? lerp(1.0, _PSXN4SkyHor.w, _PSXNight4.x) : 1.0);
              #endif
                // And below is the ground colour, not a mirror of the sky —
                // these panoramas render the lower hemisphere as a reflection,
                // which seen from a bridge deck is a lake hanging in the air.
                col = lerp(col, PSXToneSky(_BottomColor.rgb * (adapt * keep)), saturate(-y * 3.0 - 0.15));

                // The sun's disc is the one emitter here (above the horizon:
                // a sun below it is behind the ground, which the sky's lower
                // half is painted as).
                // On the sun the player SEES (_SunSeen), which for the
                // photographs is not the light's height (TimeOfDay's
                // skyTexElevation): the halation and the sun glare key on it.
                float3 seenSun = _SunSeen.w > 0.5 ? _SunSeen.xyz : _PSXLightDir.xyz;
                float emit = smoothstep(SKY_SUN_COS_OUT, SKY_SUN_COS_IN, dot(dir, normalize(seenSun)))
                           * step(0.0, y) * cloudT * showerSeen;
                // Opaque on any camera but the PSX camera's own frame, whose
                // alpha is the emitter mask (PSXTone.cginc).
                return fixed4(col, _PSXEmitWrite > 0.5 ? emit : 1.0);
            }
            ENDCG
        }
    }
}
