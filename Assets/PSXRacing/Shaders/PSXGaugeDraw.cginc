#ifndef PSX_GAUGE_DRAW_INCLUDED
#define PSX_GAUGE_DRAW_INCLUDED

// THE NEW INSTRUMENTS' SHARED HAND (2026-12-24, GaugeLook.cs): what PSX/CabinGauge2 (the cockpit's dials) and
// PSX/HudGauge (the dials over the picture) draw alike. Everything here is a shape from numbers, softened by the size
// of a pixel, so it is as sharp at 3840 x 2160 as on a phone and nothing is written to a texture while driving.

// how far p is outside a box of half size h with corners of radius r (negative inside)
float GBox(float2 p, float2 h, float r)
{
    float2 d = abs(p) - h + r;
    return length(max(d, 0.0)) + min(max(d.x, d.y), 0.0) - r;
}

// the share of a pixel (aa wide) that a shape covers, from its distance
float GCover(float sd, float aa) { return saturate(0.5 - sd / aa); }

// the larger of two, with the corner between them rounded by k
float GSoftMax(float a, float b, float k)
{
    float h = saturate(0.5 + 0.5 * (a - b) / k);
    return lerp(b, a, h) + k * h * (1.0 - h);
}

// THE GEAR ON AN LCD: ten segments in a cell 1 wide and 1.8 high, which ones are dark in `bits` (GaugeLook.GearBits).
// Seven for a figure, the middle one in two halves, and two slanted ones for the R and the N. x: the lit segments'
// cover, y: the cover of the ones that are off - a real display shows them faintly.
float2 GSegments(float2 p, float bits, float w, float aa)
{
    const float4 seg[10] =
    {
        float4(0.055, 1.80, 0.945, 1.80), float4(1.0, 1.745, 1.0, 0.955), float4(1.0, 0.845, 1.0, 0.055), float4(0.055, 0.0, 0.945, 0.0),
        float4(0.0, 0.055, 0.0, 0.845), float4(0.0, 0.955, 0.0, 1.745), float4(0.055, 0.90, 0.467, 0.90), float4(0.533, 0.90, 0.945, 0.90),
        float4(0.17, 1.62, 0.42, 1.04), float4(0.58, 0.76, 0.83, 0.18)
    };
    float2 best = 9.0;
    [unroll] for (int k = 0; k < 10; k++)
    {
        float2 ab = seg[k].zw - seg[k].xy;
        float len = length(ab);
        float2 u = ab / len, q = p - (seg[k].xy + seg[k].zw) * 0.5;
        float along = abs(dot(q, u)), across = abs(dot(q, float2(u.y, -u.x)));
        // the ends are cut to a point, so two neighbors leave the thin gap between them
        float sd = max(across - w, along + across - len * 0.5 - (k < 8 ? w * 0.15 : 0.0));
        float on = fmod(floor(bits / exp2((float)k)), 2.0);
        best = min(best, on > 0.5 ? float2(sd, 9.0) : float2(9.0, sd));
    }
    return saturate(0.5 - best / aa);
}

// A NEEDLE from its tail through the pin to the tip. z: the place, from the pin; dir: where it points; all in one unit.
// x: cover, y: across it (-1 one edge .. 1 the other), z: along it (0 the pin .. 1 the tip)
float3 GNeedle(float2 z, float2 dir, float len, float tail, float half_, float tip, float grow, float soft)
{
    float along = dot(z, dir), across = dot(z, float2(dir.y, -dir.x));
    float wide = half_ * lerp(1.0, tip, saturate(along / len)) + grow;
    float c = saturate((wide - abs(across)) / soft + 0.5) * saturate((len + grow - along) / soft + 0.5) * saturate((along + tail + grow) / soft + 0.5);
    return float3(c, across / max(wide, 1e-4), saturate(along / len));
}

// which of its two slopes a needle turns to the light from above
float GNeedleSide(float3 n, float2 dir)
{
    return clamp(n.y * 2.4, -1.0, 1.0) * (-dir.x - 0.35 * dir.y >= 0.0 ? 1.0 : -1.0);
}

// THE LAUNCH BAND (GaugeLook.LaunchBand): an arc between two angles and two radii, soft by a pixel
float GArc(float2 p, float2 ends, float2 radii, float aa)
{
    float r = length(p), a = atan2(p.x, p.y);
    float off = max(max(radii.x - r, r - radii.y), max(ends.x - a, a - ends.y) * r);
    return saturate(0.5 - off / aa);
}

// the bulbs behind a face: two of them, upper left and right of the pin, and what the light guide carries on
float GBulbs(float2 p, float spread)
{
    float2 a = p - float2(-0.42, 0.27), b = p - float2(0.42, 0.27);
    return 0.66 + 0.46 * (exp(-dot(a, a) / spread) + exp(-dot(b, b) / spread));
}

#endif
