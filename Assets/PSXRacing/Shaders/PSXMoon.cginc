// THE MOON (moon-1221, MoonSky.cs). The owner, 2026-12-21: "the moon has no detail and is just a blank,
// dull white circle." Drawn by PSX/Sky over either sky (photograph or computed), where the real moon is for
// the game's date and clock: its own map (Resources/Sky/moon_albedo.png - the near side, orthographic,
// north up, RGB albedo, A height), lit toward the real sun with the lunar surface's flat law
// (Lommel-Seeliger: 2 mu0 / (mu0 + mu) - a full moon is evenly bright to its rim, a crescent's horns are
// not dimmed), a little relief where the terminator crosses the craters, earthshine on the dark side, the
// face turned as it is seen at that hour, and its colour by height (MoonSky.AirColour) in _PSXMoonCol.
// Only the disc's own pixels do any of this (one cosine test for the rest of the sky).
#ifndef PSX_MOON_INCLUDED
#define PSX_MOON_INCLUDED

float4 _PSXMoon2;      // x 1 = this moon (0: the old one, nothing here runs), y cos(angular radius), z earthshine, w radius (rad)
float4 _PSXMoonPos;    // xyz toward the moon, w 0..1 up (gone a degree under the horizon)
float4 _PSXMoonSun;    // xyz toward the real sun, w illuminated fraction
float4 _PSXMoonNorth;  // xyz the moon's north on the sky, w its light relative to a full moon
float4 _PSXMoonCol;    // rgb the air's tint x the hour's gain x the weather's veil, a the veil at NIGHT, 0 by day (its glow)
sampler2D _PSXMoonTex;

#define MOON_GAIN      1.4     // map albedo (highlands ~0.6 linear) to display, then MOON_SHOULDER: highlands ~0.90 linear at full (sRGB ~243),
                               //   seas ~0.47 (~181). At 1.25 with no shoulder the disc read as a grey picture of a moon, not as a light (PC136 frames)
#define MOON_SHOULDER  1.582   // 1 / (1 - exp(-1)): the bright ground rolls off, the seas keep their shapes
#define MOON_AIR_BLUE  float3(0.70, 0.98, 1.55)   // the wide glow's colour: moonlight scattered by clear air is blue (in the disc's own
                               //   warm white it turned the whole night sky round a full moon grey-brown)
#define MOON_RELIEF    0.035   // height slope's share of the terminator's light
#define MOON_TEXEL     (4.0 / 512.0)
#define MOON_LUM       float3(0.2126, 0.7152, 0.0722)

// the wide glow, a radians from the moon: a tight part, a wide one, and what a bright moon lends the whole sky (with the
// full moon behind the driver the sky was as black as on a moonless night)
#define MOON_AIR(a)    (exp(-14.0 * (a)) * 0.10 + exp(-2.5 * (a)) * 0.025 + 0.012)

/// The angle one pixel of this camera covers at the middle of its frame, radians.
float PSXMoonPixel()
{
    return 2.0 / max(1.0, _ScreenParams.y * abs(UNITY_MATRIX_P._m11));
}

/// The moon's glow in the air round it (night only, by its phase brightness): inside the computed sky's
/// scattering in the place of the old aureole, and over the photograph (whose own went out with its disc).
float3 PSXMoonGlow(float3 dir)
{
    if (_PSXMoon2.x < 0.5 || _PSXMoonPos.w <= 0.001) return float3(0, 0, 0);
    float a = acos(clamp(dot(dir, normalize(_PSXMoonPos.xyz)), -1.0, 1.0));
    float k = _PSXMoonCol.a * _PSXMoonNorth.w * _PSXMoonPos.w;
    return MOON_AIR_BLUE * (dot(_PSXMoonCol.rgb, MOON_LUM) * MOON_AIR(a) * k);
}

/// The light round the disc itself, in its own colour: half gone within half a radius of the rim. Added with the
/// disc, after the dark night's cut, so it is the same over a mountain road and over the city. Its middle is the
/// LIT part's (a half moon's lies 0.4 radii toward the sun). Nothing by day, under a closed sky, 20 degrees off.
float3 PSXMoonHalo(float3 dir)
{
    float3 md = normalize(_PSXMoonPos.xyz);
    float k = _PSXMoonCol.a * _PSXMoonPos.w;
    if (_PSXMoon2.x < 0.5 || k <= 0.001 || dot(dir, md) < 0.94) return float3(0, 0, 0);
    float3 toSun = _PSXMoonSun.xyz - md * dot(_PSXMoonSun.xyz, md);
    float lit = saturate(_PSXMoonSun.w);
    float3 mid = md + toSun * ((1.0 - lit) * 0.8 * _PSXMoon2.w / max(length(toSun), 1e-3));
    float x = max(0.0, length(dir - mid) / _PSXMoon2.w - lerp(0.45, 1.0, lit));
    return _PSXMoonCol.rgb * ((exp(-1.8 * x) * 0.045 + exp(-0.45 * x) * 0.0125) * sqrt(saturate(_PSXMoonNorth.w)) * k);
}

/// What moonlight leaves of the stars and of the Milky Way in direction dir: all of them on a moonless night, two
/// thirds under a full moon, few beside its disc.
float PSXMoonStars(float3 dir)
{
    float a = length(dir - normalize(_PSXMoonPos.xyz));
    return 1.0 - (0.33 + 0.55 * exp(-6.0 * a)) * sqrt(saturate(_PSXMoonNorth.w)) * _PSXMoonCol.a * _PSXMoonPos.w;
}

/// The PHOTOGRAPH's sky round the moon: its cloud lit from behind (up to two and a half times as bright beside
/// the disc, a fifth more 20 degrees off) and the same glow over it. Nothing by day and under a closed sky.
float3 PSXMoonlitSky(float3 dir, float3 col)
{
    float a = acos(clamp(dot(dir, normalize(_PSXMoonPos.xyz)), -1.0, 1.0));
    float k = _PSXMoonCol.a * _PSXMoonPos.w, l = saturate(_PSXMoonNorth.w);
    return col * (1.0 + 1.5 * exp(-6.0 * a) * sqrt(l) * k)
         + MOON_AIR_BLUE * (dot(_PSXMoonCol.rgb, MOON_LUM) * MOON_AIR(a) * k * l);
}

/// The share of the disc the PHOTOGRAPH's cloud lets through in direction dir. The picture has no depth, so
/// cloud is told from sky by the row: what is brighter or darker than the same row a little to each side is
/// a cloud's edge or streak, and it lies over the moon, not under it. Only the disc's own pixels pay for it.
float PSXMoonBehind(sampler2D pano, float2 uv, float3 dir)
{
    if (_PSXMoonPos.w <= 0.001 || dot(dir, normalize(_PSXMoonPos.xyz)) < _PSXMoon2.y - 0.0004) return 1.0;
    float l = dot(tex2Dlod(pano, float4(uv, 0, 0)).rgb, MOON_LUM);
    float m = dot((tex2Dlod(pano, float4(uv.x - 0.030, uv.y, 0, 2)).rgb + tex2Dlod(pano, float4(uv.x - 0.014, uv.y, 0, 2)).rgb +
                   tex2Dlod(pano, float4(uv.x + 0.014, uv.y, 0, 2)).rgb + tex2Dlod(pano, float4(uv.x + 0.030, uv.y, 0, 2)).rgb) * 0.25, MOON_LUM);
    float c = saturate((abs(l / max(m, 1e-4) - 1.0) - 0.04) * 3.0);
    return 1.0 - 0.75 * c;
}

/// The disc in direction dir, in the display's range, and how much of the sky behind it it covers
/// (the stars go behind it).
float3 PSXMoonDisc(float3 dir, out float cover)
{
    cover = 0.0;
    if (_PSXMoon2.x < 0.5 || _PSXMoonPos.w <= 0.001) return float3(0, 0, 0);
    float3 md = normalize(_PSXMoonPos.xyz);
    float c = dot(dir, md);
    // a pixel's margin past the rim for the soft edge (the radius is 1.2 to 2.2 degrees: cos within 2e-4)
    if (c < _PSXMoon2.y - 0.0002) return float3(0, 0, 0);
    float3 north = normalize(_PSXMoonNorth.xyz);
    float3 right = normalize(cross(north, md));       // Unity: right = cross(up, forward)
    float sr = sin(_PSXMoon2.w);
    float3 off = dir - md * c;
    float2 p = float2(dot(off, right), dot(off, north)) / sr;
    float r = length(p);
    // no screen derivatives inside this branch (the sky's other pixels skipped it): the pixel's own angle
    // gives the soft rim (a pixel and a half) and the map's mip (half a level sharp)
    float px = PSXMoonPixel() / sr;                    // one pixel in disc radii
    float edge = saturate((1.0 - r) / clamp(1.5 * px, 0.02, 0.2));
    if (edge <= 0.0) return float3(0, 0, 0);
    float lod = clamp(log2(max(px * 256.0, 1e-3)) - 0.5, 0.0, 5.0);
    float z = sqrt(saturate(1.0 - r * r));
    float3 n = p.x * right + p.y * north - z * md;     // the sphere's normal, facing us
    float3 sun = normalize(_PSXMoonSun.xyz);
    float mu0 = dot(n, sun);
    float2 uv = p * 0.5 + 0.5;
    float4 m = tex2Dlod(_PSXMoonTex, float4(uv, 0, lod));
    // relief: the height's slope along the sun's way across the disc, only near the terminator
    float2 sd = float2(dot(sun, right), dot(sun, north));
    float sl = length(sd);
    if (sl > 1e-3)
    {
        sd /= sl;
        float rl = max(lod, 1.0), st = MOON_TEXEL * exp2(max(rl - 2.0, 0.0));
        float dh = (tex2Dlod(_PSXMoonTex, float4(uv + sd * st, 0, rl)).a -
                    tex2Dlod(_PSXMoonTex, float4(uv - sd * st, 0, rl)).a) / (2.0 * st);
        mu0 += dh * MOON_RELIEF * saturate(1.0 - abs(mu0) * 4.0);
    }
    float ls = mu0 > 0.0 ? 2.0 * mu0 / (mu0 + z + 1e-4) : 0.0;
    float3 col = (1.0 - exp(-m.rgb * (MOON_GAIN * (min(ls, 1.4) + _PSXMoon2.z)))) * MOON_SHOULDER * _PSXMoonCol.rgb;
    cover = edge * _PSXMoonPos.w;
    return col * cover;
}

#endif
