// CAR BEADS (12-07, the afterdark round, agent C; LAB row "carbeads", CarBeads.cs; _PSXCarBeads.x 1 = NEW,
// an unset global 0 = the look before it). The owner, 12-01, over the black coupe in the rain from the chase
// camera: "Same car, in rain, is shiny on rear bumper, but matte hood/trunk lid with no water beads".
//
// THE CAUSE (CARDROPS 2 in PSXCarDrops.cginc, the body's beads): a bead is drawn as itself only while its
// radius is over 0.6 of the pixel's footprint, and the footprint there is length(fwidth(q)) - the LONG axis of
// the pixel laid on the panel. A bonnet, a roof or a boot lid is seen from the chase eye at 15-25 degrees,
// where that axis is three to four times the short one: on the boot lid four metres away every 2-6 mm bead is
// "under a pixel" and is replaced by its average - a uniform 6 % that the bead shading then turns into almost
// nothing - while the same bead on the rear panel, seen square, is drawn. So the panels that face the sky, the
// ones that hold the most water, showed none, and the vertical ones showed speckle. (The film over the paint,
// _PSXCarWet, was there all along: the panels were wet, not beaded.)
//
// NEW, on PAINT (the glass keeps its beads exactly as they were):
//   * WHERE: beads on every painted panel, most on the ones that face the sky (the world normal's y): dense
//     and up to 6.3 mm across on a bonnet, a roof, a boot lid and the tops of the wings, sparse and small on
//     the sides. One water: a rivulet's track has none (CD2's wipe), and the rivulets are CD2's own.
//   * WHEN: while rain falls (_PSXCarDrops.x) and while the film it left is there (_PSXCarWet: after the rain
//     the spray off a wet road keeps it; an owned car in the menus dries over CarWater's minutes). A dry car
//     has none (both 0: nothing is evaluated). With no rain falling the beads stay put and shrink as it dries.
//   * WHAT A BEAD IS: a dome of water (a contact angle near 65 degrees). Drawn large enough (the garage viewer,
//     the showroom, a near car at 4K) it shows the world in its own curved mirror - the car's panorama (or the
//     sky) along the dome's own normal, at water's Fresnel - and a rim, darker only where there is light to
//     show one. Every bead holds a SPARK where its dome faces halfway between the eye and a light: the sun, the
//     street and tail lamps of the lamp table (folded into one direction, the brightest winning), the sky
//     above (broad and soft), the beams of a car behind.
//   * THE SAME AT EVERY DISTANCE: a spark, or a bead, smaller than a pixel keeps its ENERGY - it is laid into
//     the pixel it falls in through a one-pixel kernel on the pixel's own (anisotropic) footprint, at its own
//     area's share of that pixel - so a boot lid at 15 degrees sparkles as a door seen square does, nothing
//     switches with distance, and once a pixel holds more than a bead the cells give way to their average
//     (the same light per square metre).
#ifndef PSX_CAR_BEADS_INCLUDED
#define PSX_CAR_BEADS_INCLUDED

float4 _PSXCarBeads;   // x 1 = NEW (CarBeads.On)

#define CB_SKY_LO     0.35    // world N.y from which a panel holds water like a bonnet...
#define CB_SKY_HI     0.80    // ...and wholly from here (roof, bonnet, boot lid, the tops of the wings)
#define CB_CELL       0.0070  // the bead grid (m): CD2's small layer, the same seed - the beads stand where they stood
#define CB_RMIN_TOP   0.20    // a bead's radius as a share of its cell on a sky-facing panel: 2.8 - 6.3 mm across...
#define CB_RMAX_TOP   0.45
#define CB_RMIN_SIDE  0.15    // ...and on a side: 2.1 - 5 mm
#define CB_RMAX_SIDE  0.36
#define CB_DENS_TOP   0.85    // the share of cells holding a bead on a sky-facing panel...
#define CB_DENS_SIDE  0.30    // ...on a side (CD2: 0.60 everywhere)...
#define CB_DENS_WIND  0.45    // ...and of a side's that stay on at speed
#define CB_SIN_EDGE   0.90    // the dome's slope at its rim: sin of the contact angle (~65 degrees, water on a waxed coat)
#define CB_WATER_F0   0.02    // water, face-on
#define CB_SPARK      0.16    // a point light's spark: its radius as a share of its bead's (a lamp is not a point, nor the dome a sphere)
#define CB_SPARK_SKY  0.42    // the sky's: broad and soft
#define CB_RING       0.38    // the rim's darkening at full light (total internal reflection at the edge of the dome)
#define CB_RIM_LO     0.60    // the rim: from this share of the radius...
#define CB_RIM_HI     0.97    // ...to the edge
#define CB_GAIN_SUN   1.6     // the sun's spark, x the sun's light (x water's Fresnel over its face-on value, 1 .. 50)
#define CB_GAIN_LAMP  2.4     // a lamp's, x the table's light at the car
#define CB_GAIN_HEAD  1.2     // a beam's from behind, x the light it lays on the panel
#define CB_GAIN_SKY   0.55    // the sky's, x the sky's light from above
#define CB_FRES_MAX   6.0     // the most the Fresnel rise multiplies a spark by (grazing sparks are not 50x)
#define CB_AVG_REFL   0.07    // a bead's mean reflectance (water's Fresnel over its dome, seen from a chase eye)

// One bead cell: xy where `q` (m) lies in its bead (in bead radii from its centre), z the radius (m), w alive (0..1).
// `dry` 1: no new drops land - each bead stays where it is and shrinks as `density` falls (CD2's drying).
float4 CBCell(float2 q, float rMin, float rMax, float density, float seed, float dry)
{
    float2 id = floor(q / CB_CELL);
    float4 h = CDHash(id + seed);
    float2 c = (id + 0.5 + (h.xy - 0.5) * 0.5) * CB_CELL;
    float life = frac(_Time.y * (0.05 + 0.08 * h.w) + h.z);
    float alive = step(h.z, density) * lerp(smoothstep(0.0, 0.08, life) * (1.0 - smoothstep(0.75, 1.0, life)), 1.0, dry);
    float r = CB_CELL * lerp(rMin, rMax, h.w) * lerp(1.0, saturate((density - h.z) * 6.0 + 0.35), dry);
    return float4((q - c) / max(r, 1e-5), r, alive);
}

// How much of THIS pixel a disc covers: `d` the disc's centre from the pixel's centre (m, in the panel's plane),
// `rad` its radius (m); `Jinv` metres to pixels (the inverse of the pixel's footprint), `pxLen` the footprint's
// mean side (m). A pixel-sized disc or more: a soft edge a pixel wide. Smaller: its own area's share of the
// pixel through a one-pixel kernel (the kernel's sum over the pixels round it is pi/2, hence the 2): it lands in
// about one pixel wherever it falls, and the pixels it lands in hold all its energy between them.
float CBSpot(float2 d, float rad, float2x2 Jinv, float pxLen)
{
    float rPx = rad / pxLen;
    float2 dp = mul(Jinv, d);
    float big = saturate((rad - length(d)) / pxLen + 0.5);
    float small = 2.0 * rPx * rPx * saturate(1.0 - dot(dp, dp));
    return lerp(small, big, smoothstep(0.6, 1.2, rPx));
}

// The lamps a bead mirrors: the table's street and tail lamps (PSXLamps.cginc), as far as each one's glint
// reaches, folded into ONE direction (each weighted by the square of its light here: the brightest wins) and
// their summed light. Zero light with nothing lit (every daylight hour: one uniform branch).
void CBLamps(float3 wpos, out float3 dirL, out float3 colL)
{
    dirL = float3(0.0, 1.0, 0.0);
    colL = float3(0.0, 0.0, 0.0);
    if (_PSXLampCount < 0.5) return;
    int count = (int)_PSXLampCount;
    float3 acc = float3(0.0, 0.0, 0.0);
    for (int j = 0; j < PSX_MAX_LAMPS; j++)
    {
        if (j >= count) break;
        float4 P = _PSXLampPos[j];
        float4 C = _PSXLampColor[j];
        float radius = max(P.w, 0.5);
        float3 L = P.xyz - wpos;
        float d = max(length(L), 0.05);
        if (d >= radius * LAMP_SPEC_REACH) continue;
        float3 l = L / d;
        float street = 1.0 - step(0.5, C.w);
        float reach = 1.0 - saturate(d / (radius * LAMP_SPEC_REACH));
        reach *= reach;
        float coneS = lerp(1.0, saturate(l.y * 1.5 + 0.35), street);
        float nearCut = lerp(saturate((d - POINT_NEAR_M) / POINT_NEAR_RAMP), 1.0, street);
        float3 c = C.rgb * (reach * coneS * nearCut);
        float w = dot(c, float3(0.30, 0.59, 0.11));
        acc += l * (w * w);
        colL += c;
    }
    float al = dot(acc, acc);
    if (al > 1e-12) dirL = acc * rsqrt(al);
}

// One light's spark in the bead at this pixel: `H` the half vector (world), `T`/`B` the bead plane's axes and
// `Np` its normal (world), `p` where the pixel is in the bead (radii), `r` the bead's radius (m), `ndv` the eye
// on the panel. Returns x the spark's share of the pixel x its Fresnel rise, y the Fresnel rise where the dome
// has such a slope at all (the caller's mean, for a pixel holding many beads); the light's colour is the caller's.
float2 CBSpark(float3 H, float3 T, float3 B, float3 Np, float2 p, float r, float sparkR, float2x2 Jinv, float pxLen, float3 V)
{
    // where the dome faces H: its tangential tilt is the position's sin-scaled share of the radius
    float2 lp = float2(dot(H, T), dot(H, B)) / CB_SIN_EDGE;
    float there = saturate((1.0 - dot(lp, lp)) * 6.0) * step(0.0, dot(H, Np));
    float vh = saturate(dot(V, H));
    float f = 1.0 - vh;
    float fr = min(1.0 + (1.0 / CB_WATER_F0 - 1.0) * (f * f) * (f * f) * f, CB_FRES_MAX) * there;
    return float2(CBSpot((lp - p) * r, sparkR * r, Jinv, pxLen) * fr, fr);
}
#endif
