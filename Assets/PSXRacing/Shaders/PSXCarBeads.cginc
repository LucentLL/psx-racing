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
// NEW, on the PAINT that faces the sky (the bonnet, the roof, the boot lid, the tops of the wings: the world
// normal's y over 0.35, wholly over 0.8). Everything else - the sides, the glass, the rivulets, the snow - keeps the
// look before it exactly, and so does a dry car (no water: nothing is evaluated).
//   * WHICH BEADS: CD2's own small beads (its cell, sizes, share and life), from the rain falling (_PSXCarDrops.x)
//     OR the film it left (_PSXCarWet). With no rain falling the beads stay put and shrink as the car dries.
//   * A SPARK in every bead where its dome faces halfway between the eye and a light: the sun, the street and tail
//     lamps of the lamp table (folded into one direction, the brightest winning), the sky above (broad and soft),
//     the beams of a car behind. A dome of water (contact angle ~65 degrees) has a slope for most of them.
//   * A DARK RIM on LIGHT paint (fix round): a spark cannot read on white, silver or yellow - the paint is already
//     on the picture's shoulder - but a real bead on a white car reads by its rim, where the steep dome mirrors the
//     dark street at a grazing Fresnel and traps the light it lets in. So on paint whose base colour is light
//     (linear luma 0.15 -> 0.35) each bead's rim keeps CB_RING less of the paint's light; dark and saturated paint keeps
//     the never-darker look (its rim is dark already).
//   * Drawn large (the garage viewer, the showroom, a near car at 4K) a bead also shows its own curved mirror of the
//     world (the car's panorama or the sky along the dome's normal, at water's Fresnel) - but only where that is
//     BRIGHTER than what is there (the PC102 rule for the coat).
//   * STEADY UNDER MOTION (fix round; the first round point-sampled ONE cell per pixel through a round kernel whose
//     sum over the pixels went from 1.0 to 2.0 of a spark as it moved, so a moving or jittered eye re-drew different
//     sparks every frame): a bead or spark under a pixel is laid in through a BILINEAR TENT on the screen's own pixel
//     grid (a partition of unity: the pixels round it hold exactly its area wherever it falls), and every pixel reads
//     the 3 x 3 cells round it, which hold every bead its tent can touch while the tent reaches under 0.85 of a cell.
//     Past that (a far or grazing panel) the same water as a quarter as many beads on a 14 mm grid (level 1, read the
//     same way), and past 1.7 cells the cells' mean (the same light per square metre). The levels blend by the
//     pixel's footprint: no switch, no cell sampled at random.
//   * NO DOTS (dots-1225; the owner, many times: "dots on car in shade"). From the chase camera a bead is 0.4 - 1.2 pixels
//     in radius, so its whole rim fell on ONE pixel: on a pale car in fog, or on a damp road after rain, with nothing to
//     sparkle, the boot lid and the roof were sown with single dark pixels, some with a light one beside them (PC142, Lake
//     Lure: 43 in 240 x 150 pixels in fog, 117 on a damp road, none on a dry one). Now a bead's RIM - and on light paint its
//     spark and mirror too - comes in between CB_SEE_LO and CB_SEE_HI pixels of radius (3 to 6 across); what a smaller bead
//     takes from the light it takes as the mean, evenly over the panel. DARK paint showed the same beads as LIGHT dots (the
//     sky's sparks) in fog and on a damp road: with no rain falling the sky's and the sun's sparks go the same way there.
//     It keeps them all while it rains, and the lamps' and the beams' always (the beads he asked for, 12-01).
#ifndef PSX_CAR_BEADS_INCLUDED
#define PSX_CAR_BEADS_INCLUDED

float4 _PSXCarBeads;   // x 1 = NEW (CarBeads.On); y 1 = the first round's sampling (one cell, round kernel): the bench's shimmer A/B only;
                       // z 1 = a bead too small to see is its mean, not a dot (CarBeads.Fade, dots-1225)

#define CB_SKY_LO     0.35    // world N.y from which a panel holds water like a bonnet...
#define CB_SKY_HI     0.80    // ...and wholly from here (roof, bonnet, boot lid, the tops of the wings)
#define CB_CELL       0.0070  // the bead grid (m): CD2_CELL_S, with CD2's seed - the beads stand where its beads stand
#define CB_SIN_EDGE   0.90    // the dome's slope at its rim: sin of the contact angle (~65 degrees, water on a waxed coat)
#define CB_WATER_F0   0.02    // water, face-on
#define CB_SPARK      0.18    // a point light's spark: its radius as a share of its bead's (a lamp is not a point, nor the dome a sphere)
#define CB_SPARK_SKY  0.42    // the sky's: broad and soft
#define CB_GAIN_SUN   1.6     // the sun's spark, x the sun's light (x water's Fresnel over its face-on value, 1 .. CB_FRES_MAX)
#define CB_GAIN_LAMP  3.6     // a lamp's, x the table's light at the car
#define CB_GAIN_HEAD  1.2     // a beam's from behind, x the light it lays on the panel
#define CB_GAIN_SKY   0.65    // the sky's, x the sky's light from above
#define CB_FRES_MAX   6.0     // the most the Fresnel rise multiplies a spark by (grazing sparks are not 50x)
#define CB_AVG_REFL   0.07    // a bead's mean reflectance (water's Fresnel over its dome, seen from a chase eye)
#define CB_RING       0.70    // light paint: the share of the paint's light a bead's rim takes away (the rim keeps 30 %)
#define CB_RING_MEAN  0.43    // the rim profile smoothstep(0.55, 0.95, rho) over a disc's area: a bead under a pixel
#define CB_SEE_LO     1.5     // a bead's radius on screen (pixels) from which its rim is drawn as a rim...
#define CB_SEE_HI     3.0     // ...wholly from here; under it the rim is the panel's mean (no single dark pixels)
#define CB_LIGHT_LO   0.15    // base-colour LINEAR luma from which paint gets the rim (white 0.85, yellow 0.63, silver 0.40)...
#define CB_LIGHT_HI   0.35    // ...wholly from here (red 0.17, blue 0.11 and black keep the never-darker look)

// One bead cell `id` of a grid of `cell` metres: xy its centre (m), z its radius (m), w alive (0..1).
// `dry` 1: no new drops land - each bead stays where it is and shrinks as `density` falls (CD2's drying).
float4 CBCell(float2 id, float cell, float density, float seed, float dry)
{
    float4 h = CDHash(id + seed);
    float2 c = (id + 0.5 + (h.xy - 0.5) * 0.5) * cell;
    float life = frac(_Time.y * (0.05 + 0.08 * h.w) + h.z);
    float alive = step(h.z, density) * lerp(smoothstep(0.0, 0.08, life) * (1.0 - smoothstep(0.75, 1.0, life)), 1.0, dry);
    float r = cell * lerp(CD2_RS_MIN, CD2_RS_MAX, h.w) * lerp(1.0, saturate((density - h.z) * 6.0 + 0.35), dry);
    return float4(c, r, alive);
}

// How much of THIS pixel a disc covers: `d` the disc's centre from the pixel's centre (m, in the panel's plane),
// `rad` its radius (m); `Jinv` metres to screen pixels, `pxLen` the footprint's mean side (m); `big` 0 keeps the
// under-a-pixel form at any size (level 1: no 12 mm disc drawn as one). A disc over ~2 px across (radius 1.2 - 2.4 px
// on: a soft disc a pixel wide at the edge sums to its area only +-10 % as it moves, so smaller ones splat): a soft edge a
// pixel wide. Smaller: its AREA through a bilinear tent on the screen's pixel grid - a partition of unity, so the
// pixels round it hold exactly its area wherever it falls and a moving eye neither loses nor gains it.
// `rk` 1: the first round's kernel (2 rPx^2 (1 - |dp|^2): 1.0 - 2.0 of the disc as it moves), the bench's A/B only.
float CBSpot(float2 d, float rad, float2x2 Jinv, float pxLen, float big, float rk)
{
    float rPx = rad / pxLen;
    float2 dp = mul(Jinv, d);
    float2 t = saturate(1.0 - abs(dp));
    float small = rk > 0.5 ? 2.0 * rPx * rPx * saturate(1.0 - dot(dp, dp)) : 3.14159 * rPx * rPx * t.x * t.y;
    float disc = saturate((rad - length(d)) / pxLen + 0.5);
    return lerp(small, disc, (rk > 0.5 ? smoothstep(0.6, 1.2, rPx) : smoothstep(1.2, 2.4, rPx)) * big);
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
        float nearCut = lerp(saturate((d - POINT_NEAR_M) / POINT_NEAR_RAMP), 1.0, street) * PSXLampAim(C.w, l);
        float3 c = C.rgb * (reach * coneS * nearCut);
        float w = dot(c, float3(0.30, 0.59, 0.11));
        acc += l * (w * w);
        colL += c;
    }
    float al = dot(acc, acc);
    if (al > 1e-12) dirL = acc * rsqrt(al);
}

// Where in a bead one light's spark sits: xy the spot (bead radii from its centre) where the dome faces the half
// vector `H` (`T`/`B`/`Np` the bead plane's axes and normal, world), z water's Fresnel rise there over its face-on
// value (1 .. CB_FRES_MAX), 0 where the dome has no such slope. The same in every bead: computed once a pixel.
float3 CBSparkAt(float3 H, float3 T, float3 B, float3 Np, float3 V)
{
    float2 lp = float2(dot(H, T), dot(H, B)) / CB_SIN_EDGE;
    float there = saturate((1.0 - dot(lp, lp)) * 6.0) * step(0.0, dot(H, Np));
    float vh = saturate(dot(V, H));
    float f = 1.0 - vh;
    float fr = min(1.0 + (1.0 / CB_WATER_F0 - 1.0) * (f * f) * (f * f) * f, CB_FRES_MAX) * there;
    return float3(lp, fr);
}

// One grid level's beads at this pixel: its own cell and the eight round it (`one` 1: its own only, the first
// round's sampling), each laid in by CBSpot. `lpS/L/H/K` the four sparks' spots (bead radii: sun, lamps, beams,
// sky). Out: `body` x the beads' cover, y their rims' cover (drawn large: the ring where the dome is steep; under a
// pixel: its mean share); `spk` each light's spark cover; `best` the bead with the most of this pixel - xy the
// pixel from its centre (m), z its radius (m, 0 none), w its cover - for the drawn-large mirror.
// `see` (dots-1225): how far a bead too small to see is left out here (the caller lays its mean): x its rim, y its cover and the
// sun's and sky's sparks, z the lamps' and beams'; a level's beads are judged by the size of the REAL ones they stand for (CB_CELL's).
void CBLevel(float2 q, float cell, float seed, float density, float dry, float big, float one,
             float2x2 Jinv, float pxLen, float2 lpS, float2 lpL, float2 lpH, float2 lpK, float3 see,
             out float2 body, out float4 spk, out float4 best)
{
    body = float2(0.0, 0.0);
    spk = float4(0.0, 0.0, 0.0, 0.0);
    best = float4(0.0, 0.0, 0.0, 0.0);
    float2 id0 = floor(q / cell);
    [unroll]
    for (int k = 0; k < 9; k++)
    {
        if (one > 0.5 && k != 4) continue;
        float2 id = id0 + float2((float)(k % 3) - 1.0, (float)(k / 3) - 1.0);
        float4 b = CBCell(id, cell, density, seed, dry);
        if (b.w <= 0.0) continue;
        float2 dq = b.xy - q;
        float r = b.z;
        float cov = CBSpot(dq, r, Jinv, pxLen, big, one) * b.w;
        float res = (one > 0.5 ? smoothstep(0.6, 1.4, r / pxLen) : smoothstep(1.2, 2.4, r / pxLen)) * big;
        float3 seen = 1.0 - see * (1.0 - smoothstep(CB_SEE_LO, CB_SEE_HI, r * (CB_CELL / cell) / pxLen));
        body += float2(cov, cov * lerp(CB_RING_MEAN, smoothstep(0.55, 0.95, length(dq) / r), res)) * seen.yx;
        if (cov > best.w) best = float4(-dq, r, cov);
        spk += float4(CBSpot(dq + lpS * r, CB_SPARK * r, Jinv, pxLen, big, one),
                      CBSpot(dq + lpL * r, CB_SPARK * r, Jinv, pxLen, big, one),
                      CBSpot(dq + lpH * r, CB_SPARK * r, Jinv, pxLen, big, one),
                      CBSpot(dq + lpK * r, CB_SPARK_SKY * r, Jinv, pxLen, big, one)) * (b.w * seen.yzzy);
    }
}
#endif
