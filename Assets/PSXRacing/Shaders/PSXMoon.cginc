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
float4 _PSXMoonCol;    // rgb the air's tint x the hour's gain x the weather's veil, a 1 at NIGHT (its glow)
sampler2D _PSXMoonTex;

#define MOON_GAIN      1.25    // map albedo (highlands ~0.6 linear) to display: highlands ~0.75 linear (sRGB ~0.88) at full
#define MOON_RELIEF    0.05    // height slope's share of the terminator's light
#define MOON_LOD       2.0     // the map's mip: 128 px across, about the disc's size on a 1080-line screen
#define MOON_TEXEL     (4.0 / 512.0)

/// The moon's glow in the air round it (night only, by its phase brightness): for the computed sky,
/// inside its scattering, in the place of the old aureole.
float3 PSXMoonGlow(float3 dir)
{
    if (_PSXMoon2.x < 0.5 || _PSXMoonPos.w <= 0.001) return float3(0, 0, 0);
    float a = acos(clamp(dot(dir, normalize(_PSXMoonPos.xyz)), -1.0, 1.0));
    float k = _PSXMoonCol.a * _PSXMoonNorth.w * _PSXMoonPos.w;
    return _PSXMoonCol.rgb * (exp(-14.0 * a) * 0.10 + exp(-2.5 * a) * 0.025) * k;
}

/// The disc in direction dir, in the display's range, and how much of the sky behind it it covers
/// (the stars go behind it).
float3 PSXMoonDisc(float3 dir, out float cover)
{
    cover = 0.0;
    if (_PSXMoon2.x < 0.5 || _PSXMoonPos.w <= 0.001) return float3(0, 0, 0);
    float3 md = normalize(_PSXMoonPos.xyz);
    float c = dot(dir, md);
    // a pixel's margin past the rim for the soft edge (the radius is ~1 degree: cos within 2e-4)
    if (c < _PSXMoon2.y - 0.0002) return float3(0, 0, 0);
    float3 north = normalize(_PSXMoonNorth.xyz);
    float3 right = normalize(cross(north, md));       // Unity: right = cross(up, forward)
    float sr = sin(_PSXMoon2.w);
    float3 off = dir - md * c;
    float2 p = float2(dot(off, right), dot(off, north)) / sr;
    float r = length(p);
    // no screen derivatives inside this branch (the sky's other pixels skipped it): a fixed soft rim and
    // an explicit mip (the disc is 15-60 pixels across: the 512 map at mip 2-3)
    float edge = saturate((1.0 - r) / 0.05);
    if (edge <= 0.0) return float3(0, 0, 0);
    float z = sqrt(saturate(1.0 - r * r));
    float3 n = p.x * right + p.y * north - z * md;     // the sphere's normal, facing us
    float3 sun = normalize(_PSXMoonSun.xyz);
    float mu0 = dot(n, sun);
    float2 uv = p * 0.5 + 0.5;
    float4 m = tex2Dlod(_PSXMoonTex, float4(uv, 0, MOON_LOD));
    // relief: the height's slope along the sun's way across the disc, only near the terminator
    float2 sd = float2(dot(sun, right), dot(sun, north));
    float sl = length(sd);
    if (sl > 1e-3)
    {
        sd /= sl;
        float dh = (tex2Dlod(_PSXMoonTex, float4(uv + sd * MOON_TEXEL, 0, MOON_LOD)).a -
                    tex2Dlod(_PSXMoonTex, float4(uv - sd * MOON_TEXEL, 0, MOON_LOD)).a) / (2.0 * MOON_TEXEL);
        mu0 += dh * MOON_RELIEF * saturate(1.0 - abs(mu0) * 4.0);
    }
    float ls = mu0 > 0.0 ? 2.0 * mu0 / (mu0 + z + 1e-4) : 0.0;
    float3 col = m.rgb * MOON_GAIN * (min(ls, 1.4) + _PSXMoon2.z) * _PSXMoonCol.rgb;
    cover = edge * _PSXMoonPos.w;
    return col * cover;
}

#endif
