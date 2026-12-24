// A SHOWER ON THE LAND AND IN THE SKY (weatherlayers-1223; Showers.cs is the field, ShowersDriver.cs lays it out round
// the camera and sets what stands here). The owner: "sometime rain just lasts a few minutes, or a single cloud rains."
//   * what a shower has left on the road and on the ground: one map of 64 m places, 4 km round the camera, the tyres' own
//     (ShowersDriver.Water): G the road's, A the ground's; and in the same texture's R the height of the highest road over
//     every 2 m of the 128 m round the camera, so that the road under a bridge stays dry;
//   * its cloud's shadow, as the share of the sun left at a place (Showers.SunAt);
//   * the rain hanging under it, as the sky draws it.
// _PSXShower.x 0 (no showers, every scene that never heard of them): nothing here is evaluated.
#ifndef PSX_SHOWER_INCLUDED
#define PSX_SHOWER_INCLUDED

float4 _PSXShower;        // x on, y the wettest road about, z 1 / the sun's share at the camera, w how high its puddles stand
float4 _PSXShowerC0, _PSXShowerC1, _PSXShowerC2, _PSXShowerC3, _PSXShowerC4, _PSXShowerC5;   // a cloud: x, z, 1 / radius, 0..1

#ifndef PSX_SHOWER_SKY
float4 _PSXShowerMap;     // xy the camera's x, z; z 1 / the map's metres; w how far from the camera it reaches
float4 _PSXShowerCover;   // x 1 / the cover's metres, y the height its 0 stands for, z the metres its 1 does, w its reach
float4 _PSXShowerSun;     // xy from a place to where its sun crosses the clouds' base (m), z the sun a raining cloud takes, w what is left under any number of them

static float PSXShRoad = 0.0, PSXShGround = 0.0, PSXShOpen = 1.0;

float PSXShowerShadeOf(float2 p, float4 c)
{
    float2 d = (p - c.xy) * c.z;
    float k = saturate((1.0 - dot(d, d)) * 1.8);
    return 1.0 - _PSXShowerSun.z * saturate(c.w * 2.0 - 1.0) * k * k * (3.0 - 2.0 * k);   // (Showers.SunAt)
}
// The sun here as a share of the camera's, which _PSXLightColor already is.
float PSXShowerSunK(float2 xz)
{
    if (_PSXShower.x < 0.5) return 1.0;
    float2 p = xz + _PSXShowerSun.xy;
    return max(PSXShowerShadeOf(p, _PSXShowerC0) * PSXShowerShadeOf(p, _PSXShowerC1) * PSXShowerShadeOf(p, _PSXShowerC2)
             * PSXShowerShadeOf(p, _PSXShowerC3) * PSXShowerShadeOf(p, _PSXShowerC4) * PSXShowerShadeOf(p, _PSXShowerC5), _PSXShowerSun.w) * _PSXShower.z;
}

// Once a fragment, before PSXRain2At and PSXWetAmount: what the showers have left here.
void PSXShowerAt(sampler2D map, float3 wpos)
{
    float2 far2 = abs(wpos.xz - _PSXShowerMap.xy);
    float far1 = max(far2.x, far2.y);
    float k = saturate((_PSXShowerMap.w - far1) / 300.0);
    PSXShRoad = 0.0; PSXShGround = 0.0; PSXShOpen = 1.0;
    [branch] if (k > 0.0)
    {
        float2 m = tex2Dlod(map, float4(wpos.xz * _PSXShowerMap.z, 0.0, 0.0)).ga * k;
        [branch] if (far1 < _PSXShowerCover.w)
        {
            float h = _PSXShowerCover.y + tex2Dlod(map, float4(wpos.xz * _PSXShowerCover.x, 0.0, 0.0)).r * _PSXShowerCover.z;
            PSXShOpen = 1.0 - smoothstep(1.5, 3.0, h - wpos.y);
        }
        m *= PSXShOpen;
        PSXShRoad = m.x; PSXShGround = m.y;
    }
}
#else
// ---- in the sky (PSX/Sky) ----------------------------------------------------------------------------------------------
float4 _PSXShowerS0, _PSXShowerS1, _PSXShowerS2, _PSXShowerS3, _PSXShowerS4, _PSXShowerS5;   // its rain: x, z, radius (m), strength
float4 _PSXShowerSky;     // xy how far its rain trails a metre of height, z the clouds' base over the eye's ground, w 1

#define SHOWER_K      0.00085   // what a metre of a downpour takes from what is behind it
#define SHOWER_VEIL   0.50      // the rain's own light, a share of the air's at the horizon (never more than what is behind it)

// What stands in front of col: grey, and never brighter than what it hides (its own grey, not the channels': a blue sky seen
// through rain is grey, not green).
float3 ShowerOver(float3 col, float3 veil, float o)
{
    const float3 lum = float3(0.2126, 0.7152, 0.0722);
    return lerp(col, veil * min(1.0, dot(col, lum) / max(dot(veil, lum), 1e-5)), o);
}

float ShowerNoise(float2 p)
{
    float2 i = floor(p), f = frac(p); f = f * f * (3.0 - 2.0 * f);
    float4 h = frac(sin(float4(dot(i, float2(12.9898, 78.233)), dot(i + float2(1, 0), float2(12.9898, 78.233)),
                               dot(i + float2(0, 1), float2(12.9898, 78.233)), dot(i + float2(1, 1), float2(12.9898, 78.233)))) * 43758.5453);
    return lerp(lerp(h.x, h.y, f.x), lerp(h.z, h.w, f.x), f.y);
}

// How much rain the look along h (unit, level) x s, rising t a metre, goes through: a leaning column under the cloud's base.
float ShowerColumn(float4 c, float2 eye, float2 h, float t)
{
    [branch] if (c.w <= 0.0) return 0.0;
    float H = _PSXShowerSky.z;
    float2 q = eye - c.xy + _PSXShowerSky.xy * H, d = h - _PSXShowerSky.xy * t;
    float dd = dot(d, d), mid = -dot(q, d) / dd;
    float2 off = q + d * mid;
    float bb = dot(off, off) / (c.z * c.z);
    if (bb >= 1.0) return 0.0;
    float halfC = c.z * sqrt((1.0 - bb) / dd), top = t > 1e-4 ? H / t : 1e6;
    float s0 = max(mid - halfC, 0.0), s1 = min(mid + halfC, top);
    // (the rain comes out of the cloud by degrees: its last fifth of height is thinner)
    return c.w * (1.0 - bb) * max(s1 - s0, 0.0);
}

// The cloud itself where no cloud is marched (a photographed sky, a phone): a dark column over the rain.
float ShowerCloudAt(float4 c, float2 eye, float2 h, float t)
{
    [branch] if (c.w <= 0.0 || t < 1e-4) return 0.0;
    float2 q = eye - c.xy; float mid = -dot(q, h);
    float2 off = (q + h * mid) * c.z;
    float bb = dot(off, off);
    if (bb >= 1.0) return 0.0;
    float halfC = sqrt(1.0 - bb) / c.z, H = _PSXShowerSky.z;
    float s0 = max(mid - halfC, H / t), s1 = min(mid + halfC, (H + 1900.0 * c.w) / t);
    return c.w * max(s1 - s0, 0.0) * (1.0 - bb);
}

// The sky with the showers in it. air: the hour's colour at the horizon; flat 1: draw their clouds too. seen: the share of
// what is behind that is still seen (the sun's disc).
float3 PSXShowerSky(float3 dir, float3 col, float3 air, float flatClouds, out float seen)
{
    seen = 1.0;
    float hl = length(dir.xz);
    if (dir.y < -0.02 || hl < 1e-3) return col;
    float2 h = dir.xz / hl, eye = _WorldSpaceCameraPos.xz;
    float t = max(dir.y, 0.0) / hl, slant = sqrt(1.0 + t * t);
    float airL = dot(air, float3(0.2126, 0.7152, 0.0722));
    [branch] if (flatClouds > 0.5)
    {
        // broken at its edges: the same lumps wherever one looks, sliding with nothing (it is far, and it is a photograph's)
        float n = ShowerNoise(h * 9.0 + t * float2(13.0, -11.0)) * 0.6 + ShowerNoise(h * 23.0 + t * float2(-31.0, 29.0) + 3.7) * 0.4;
        float c = ShowerCloudAt(_PSXShowerC0, eye, h, t) + ShowerCloudAt(_PSXShowerC1, eye, h, t) + ShowerCloudAt(_PSXShowerC2, eye, h, t)
                + ShowerCloudAt(_PSXShowerC3, eye, h, t) + ShowerCloudAt(_PSXShowerC4, eye, h, t) + ShowerCloudAt(_PSXShowerC5, eye, h, t);
        float o = 1.0 - exp(-c * slant * 0.0022);
        o = smoothstep(0.15 + 0.35 * n, 0.55 + 0.35 * n, o) * 0.92;
        float3 grey = airL * float3(0.50, 0.53, 0.58) * (0.86 + 0.28 * n);
        col = ShowerOver(col, grey, o); seen *= 1.0 - o;
    }
    float r = ShowerColumn(_PSXShowerS0, eye, h, t) + ShowerColumn(_PSXShowerS1, eye, h, t) + ShowerColumn(_PSXShowerS2, eye, h, t)
            + ShowerColumn(_PSXShowerS3, eye, h, t) + ShowerColumn(_PSXShowerS4, eye, h, t) + ShowerColumn(_PSXShowerS5, eye, h, t);
    [branch] if (r > 0.0)
    {
        // it falls in curtains: upright bands, a degree or two wide
        float n = ShowerNoise(h * 38.0 + t * 1.5) * 0.6 + ShowerNoise(h * 97.0 + 7.0 - t * 2.5) * 0.4;
        float o = 1.0 - exp(-r * slant * SHOWER_K * (0.62 + 0.76 * n));
        float3 veil = airL * SHOWER_VEIL * float3(0.92, 0.98, 1.08);
        col = ShowerOver(col, veil, o); seen *= 1.0 - o;
    }
    return col;
}
#endif
#endif
