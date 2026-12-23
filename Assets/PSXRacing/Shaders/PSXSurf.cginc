// THE SURF (water3-1221). The owner, 2026-12-21: "New water assets/physics not used in Charlotte or beach maps."
// Emerald Isle's ocean met its beach as a flat sheet cut off by a step in the ground: no breaker, no white line, no wet
// sand. The stage builder now lays the beach at its real slope (PSXRacingBuilder.Beach.cs, PSX_BEACH_SHORE) and draws
// the ocean's last 120 m as a fine strip of its own; this file is what happens on it, read by BOTH sides of the
// waterline so they keep one clock:
//   PSX/Water (classic and HD)  the waves stand up, break in patches, run in as white rollers and leave foam
//   PSX/Lit   (_Shore 2)        each one runs up the sand as a thin sheet, drains, and leaves the sand mirror-wet
// "off" = metres seaward of the still waterline (minus: up the beach); "along" = metres along the beach (world x: the
// Bogue beaches run east-west). A broken wave runs at sqrt(g x depth), so on an even slope the time it still needs to
// the sand is 2 sqrt(off / (g x slope)): that travel time is the phase, and the crests bunch up toward the shore and
// follow its curve by themselves.
#ifndef PSX_SURF_INCLUDED
#define PSX_SURF_INCLUDED

#define SURF_NOT       -4096.0   // "off" on a mesh that is not the strip
#define SURF_T         8.5       // seconds from wave to wave
#define SURF_ACC       0.334     // g x the bed's slope (9.81 x 0.034)
#define SURF_H_M       0.95      // the tallest wave at the break
#define SURF_BREAK_A   40.0      // inside this many metres every wave is white along its whole length ...
#define SURF_BREAK_B   88.0      // ... and the first patches of white stand this far out
#define SURF_OUT_A     84.0      // past here the waves hand over to the sea's own swell ...
#define SURF_OUT_B     112.0
#define SURF_RUN_M     10.0      // how far up the sand a middling wave runs
#define SURF_SAND      0.048     // the foreshore's slope (the builder's ShoreSlopeUp)

// The strip's vertices, TEXCOORD2: off, 1, the way out (x, z). Small numbers on purpose: a player build squeezes this
// channel to half precision (ProjectSettings, VertexChannelCompressionMask 4054), where a world coordinate would step by
// metres. "along" is therefore the vertex's own world x, as the sand's side has it.
//
// A MESH WITHOUT THIS CHANNEL DOES NOT READ 0 HERE (water4-1222). Unity hands the shader the last uv channel the mesh does
// have, as (u, v, 0, 1). A river's last one is its flow, so wherever the Rocky Broad ran more than 0.5 m/s toward +z
// (river 3,614-3,750 m and 4,636-4,760 m) it passed for a beach a metre from the sand and turned white from bank to bank,
// every 8.5 s, with every water row off: the owner's "white rapids on a flat water surface", in PC136 and PC137. The last
// number tells them apart: never above 0.99 on the strip (PSXRacingBuilder.BeachShore.cs), 1 on what Unity fills in.
bool SurfStrip(float4 v) { return v.y > 0.5 && v.w < 0.995; }
float4 SurfVertex(float4 v, float worldX) { return SurfStrip(v) ? float4(v.x, worldX, v.zw) : float4(SURF_NOT, 0.0, 0.0, 0.0); }

float SurfHash(float2 p)
{
    float3 p3 = frac(p.xyx * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.x + p3.y) * p3.z);
}

float SurfNoise(float2 p)
{
    float2 i = floor(p), f = p - i;
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(SurfHash(i), SurfHash(i + float2(1, 0)), f.x),
                lerp(SurfHash(i + float2(0, 1)), SurfHash(i + float2(1, 1)), f.x), f.y);
}

// Foam on water is a net: bright strings round dark cells. p in metres.
float SurfLace(float2 p)
{
    float2 w = float2(SurfNoise(p * 0.55 + 7.3), SurfNoise(p * 0.55 + 31.7)) - 0.5;
    float a = 1.0 - abs(SurfNoise(p * 0.95 + w * 1.9) * 2.0 - 1.0);
    float b = 1.0 - abs(SurfNoise(p * 2.3 + w * 2.6 + 13.1) * 2.0 - 1.0);
    return saturate(a * a * 0.62 + b * b * 0.38);
}

// (noise on a square grid shows its squares when several of them lie on the world's axes: the fine ones lie askew)
float2 SurfTurn(float2 p) { return float2(p.x * 0.819 - p.y * 0.574, p.x * 0.574 + p.y * 0.819); }

// Close by, foam is bubbles: its thin parts come apart into holes and grains of 4 to 12 cm. q: metres, moving with the foam.
float SurfBubbles(float foam, float2 q, float px)
{
    float near = saturate(1.6 - px * 26.0) * step(0.004, foam);
    if (near <= 0.0) return foam;
    q = SurfTurn(q);
    float b = SurfNoise(q * 6.5) * 0.34 + SurfNoise(q * 17.0 + 5.7) * 0.36 + SurfNoise(q * 41.0 + 2.3) * 0.30;   // (mean 0.5, mostly 0.3 .. 0.7)
    float thin = 0.86 - foam * 0.72;                                        // whole foam: nearly closed; half of it: half holes
    return lerp(foam, smoothstep(thin - 0.10, thin + 0.16, b) * lerp(0.55, 0.96, saturate(foam * 1.2)), near);
}

// No wave is straight, and no two stretches of beach are in step.
float SurfWob(float along)
{
    return 0.20 * sin(along * 0.0187 + 0.7) + 0.12 * sin(along * 0.0531 + 2.1) + 0.035 * sin(along * 0.163 + 4.0);
}

// Waves come in sets, and none is the same height along the beach. 0.2 .. 1
float SurfAmp(float n, float along)
{
    return clamp(0.66 + 0.22 * sin(n * 2.3999 + along * 0.0083) + 0.20 * sin(n * 1.113 + 1.7 - along * 0.0217)
                 + 0.06 * sin(n * 4.1 + along * 0.071), 0.2, 1.0);
}

float SurfTau(float off) { return 2.0 * sqrt(max(off, 0.0) / SURF_ACC) / SURF_T; }

// Goes up by one with every wave; a crest stands where it is whole.
float SurfPhase(float off, float along, float t) { return t / SURF_T + SurfTau(off) + SurfWob(along); }

// How much of a period a crest's steep front takes: 1.5 m of it, at the speed it runs there.
float SurfFront(float off) { return clamp(1.5 / (sqrt(SURF_ACC * max(off, 1.5)) * SURF_T), 0.03, 0.16); }

float SurfTall(float off)
{
    float inside = saturate(off / 62.0);
    return SURF_H_M * inside * (1.45 - 0.45 * inside) * (1.0 - smoothstep(SURF_OUT_A, SURF_OUT_B, off));
}

// The water over the still sea, m: steep in front of a crest, long behind it.
float SurfHeight(float off, float along, float t)
{
    float q = SurfPhase(off, along, t);
    float n = floor(q), a = q - n;
    float rise = smoothstep(1.0 - SurfFront(off), 1.0, a) * SurfAmp(n + 1.0, along);
    float tail = exp(-a * 5.5) * SurfAmp(n, along);
    return SurfTall(off) * (max(rise, tail) - 0.13);
}

// Its slope toward the sea (dy per metre of off), for the light on it.
float SurfSlope(float off, float along, float t)
{
    return (SurfHeight(off + 0.3, along, t) - SurfHeight(off - 0.3, along, t)) / 0.6;
}

// Where wave n first breaks here: patches 30 to 90 m long along the beach, each wave its own.
float SurfBreaks(float n, float along)
{
    float p = 0.5 + 0.5 * sin(along * 0.0713 + n * 3.7 + 1.9 * sin(along * 0.0231 + n * 1.3));
    return lerp(SURF_BREAK_A, SURF_BREAK_B, p * p);
}

// x: how white (0..1)   y: the thin green face of a wave about to break (0..1)
// p: world x,z   px: metres of "off" one pixel covers
float2 SurfFoam(float off, float along, float2 p, float t, float px)
{
    float q = SurfPhase(off, along, t);
    float n = floor(q), a = q - n;
    float speed = sqrt(SURF_ACC * max(off, 1.0));
    float lace = SurfLace(p * float2(0.85, 1.25));
    float behind = a * SURF_T * speed;                     // metres behind the crest that last went by
    float front = SurfFront(off);
    float ahead = (1.0 - a) * SURF_T * speed;              // metres to the crest coming next
    float soft = 0.5 + px;
    // the wave that went by: its roller, then what it left behind
    float at0 = SurfBreaks(n, along), amp0 = SurfAmp(n, along);
    float whole0 = 1.0 - smoothstep(at0 - 7.0, at0 + 7.0, off + (lace - 0.4) * 6.0);
    float thick = lerp(1.2, 3.4, amp0) * smoothstep(0.0, 14.0, off) + 0.35;
    float roller = 1.0 - smoothstep(thick - soft, thick + soft, behind + (lace - 0.45) * 2.2);
    float left = exp(-a * SURF_T / 3.4) * (0.45 + 0.55 * amp0);
    float wash = saturate((lace + left - 1.0) * 2.8 + left * 0.30);
    wash = lerp(wash, left * 0.5, saturate(px * 0.6));     // far out the net is under a pixel: its average
    float white = whole0 * max(roller, wash);
    // the one coming: white tumbling down its face
    float at1 = SurfBreaks(n + 1.0, along);
    float whole1 = 1.0 - smoothstep(at1 - 6.0, at1 + 4.0, off);
    float toe = 1.0 - smoothstep(0.55, 1.15 + px, ahead + (lace - 0.4) * 0.7);
    white = max(white, whole1 * toe);
    white *= (1.0 - smoothstep(SURF_OUT_A, SURF_OUT_B, off)) * smoothstep(0.3, 3.0, off);   // (at the sand the sheet's own edge takes over: no thread of white along the still waterline)
    float face = smoothstep(1.0 - front, 1.0 - front * 0.3, a) * (1.0 - whole1) * saturate(SurfTall(off) * 1.6);
    return float2(saturate(white), face);
}

// How much light the white holds: a roller is a heap tumbling toward the sand, bright on its knobs, grey in its hollows and
// under its front (flat white bands looked painted on). 0.5 .. 1; far out, under a pixel, its mean.
float SurfFoamLit(float off, float along, float2 p, float t, float px)
{
    float q = SurfPhase(off, along, t), a = q - floor(q);
    float heap = SurfNoise(p * float2(0.75, 1.5) - float2(0.0, t * 2.0)) * 0.45 + SurfNoise(SurfTurn(p) * 2.9 - float2(-t * 1.5, t * 3.4)) * 0.33 + SurfNoise(SurfTurn(p) * 9.0 - float2(0.0, t * 5.0)) * 0.22;
    heap = lerp(smoothstep(0.28, 0.70, heap), 0.62, saturate(px * 0.7));
    float close = saturate(1.6 - px * 26.0);                                 // (a metre from the lens the heaps are froth)
    if (close > 0.0) heap = saturate(heap + (SurfNoise(SurfTurn(p) * 31.0) * 0.6 + SurfNoise(p.yx * 67.0) * 0.4 - 0.5) * 0.7 * close);
    float under = smoothstep(1.0 - SurfFront(off) * 1.15, 1.0, a) * saturate(SurfTall(off) * 2.0);
    return lerp(0.50, 0.98, heap) * (1.0 - 0.28 * under);
}

// ---- the sand's side ----
// How the sheet runs: up in the first 0.36 of the wave, back over the next 0.58, then a pause.
float SurfRun(float a) { return a < 0.36 ? 1.0 - pow(1.0 - a / 0.36, 1.6) : 1.0 - pow(saturate((a - 0.36) / 0.58), 1.7); }

// The mirror a wave leaves on the sand "up" metres in, once its sheet has drained from there: 1 as it goes, dull in seconds.
// reach: how far that wave came; a: how much of a period ago it broke on the sand.
float SurfFilm(float up, float reach, float a)
{
    float gone = (a - (0.36 + 0.58 * pow(saturate(1.0 - up / reach), 0.588))) * SURF_T;
    return (gone > 0.0 ? exp(-gone / 3.2) : 0.0) * saturate((reach - up) / (0.10 * reach + 0.3));   // (it ends softly where the wave ended)
}

// THE WHITE LINE at the edge of a sheet on the sand (water4-1223; it was a crackled band of 17 cm squares, dithered, and
// single squares of it stood on the dry sand). behind: metres back from the edge, minus = dry sand ahead of it, where
// nothing is ever white. A thread 0 to 0.3 m wide that comes and goes along the beach, each wave its own (seed). px: metres
// of sand one pixel covers across it - the line is the share of the pixel it fills, so it neither crawls nor breaks into
// steps far away. broken: how much of its length is missing, 0..1.
float SurfThread(float behind, float along, float seed, float broken, float px)
{
    float stretch = SurfNoise(float2(along * 0.19 + seed * 5.13, seed * 3.7 + 0.5)) * 0.65 + SurfNoise(float2(along * 0.83 - seed * 2.9, seed * 1.3 + 9.5)) * 0.35;
    float wide = (0.04 + 0.24 * SurfNoise(float2(along * 2.3 + seed * 7.7, seed + 4.5))) * smoothstep(broken - 0.12, broken + 0.16, stretch);
    behind -= 0.10 * SurfNoise(float2(along * 3.1 - seed, seed * 2.1 + 17.5));                          // (a frayed edge, back from the sheet's, never ahead of it)
    px = max(px, 0.02);
    // (thick at its front, thin toward its back: close by it frays into bubbles there)
    return saturate((min(behind + px * 0.5, wide) - max(behind - px * 0.5, 0.0)) / px) * lerp(1.0, 0.42, saturate(behind / max(wide, 0.05)) * saturate(1.4 - px * 14.0));
}

// x: metres up the sand the sheet's edge stands now   y: how wet the sand is "up" metres in (1 under the sheet)
// reach: how far up this wave comes   n: which wave   a: how much of its period is gone
float2 SurfSwash(float up, float along, float t, out float reach, out float n, out float a)
{
    float q = SurfPhase(0.0, along, t);
    n = floor(q); a = q - n;
    // the edge is scalloped: lobes 4 to 12 m wide, each wave its own
    float lobe = 0.5 * sin(along * 0.52 + n * 1.7) + 0.3 * sin(along * 1.31 + n * 2.9) + 0.2 * sin(along * 0.233 - n);
    float last = 0.5 * sin(along * 0.52 + (n - 1.0) * 1.7) + 0.3 * sin(along * 1.31 + (n - 1.0) * 2.9) + 0.2 * sin(along * 0.233 - (n - 1.0));
    reach = SURF_RUN_M * (0.45 + 0.85 * SurfAmp(n, along)) * (1.0 + 0.16 * lobe);
    float before = SURF_RUN_M * (0.45 + 0.85 * SurfAmp(n - 1.0, along)) * (1.0 + 0.16 * last);
    float edge = reach * SurfRun(a);
    float wet = up < edge ? 1.0 : max(SurfFilm(up, reach, a), SurfFilm(up, before, a + 1.0));
    return float2(edge, wet);
}

// THE FAINT LINES BEHIND THE EDGE (water5-1223): what is left of the foam of earlier waves, drawn out along the beach by the
// sheet that carries it. Three or four between the water and the edge, broken, slanting into each other, a quarter as white as the
// edge; they ride with the sheet (spaced by its reach now) and never come within 60 cm of its edge, let alone past it.
float SurfOldLines(float up, float edge, float along, float n, float px)
{
    float cell = max(edge, 2.0) / 3.4, x = up / cell + 1.3 * SurfNoise(float2(along * 0.11, n * 2.7)), k = floor(x);
    float line1 = SurfThread((0.5 - (x - k)) * cell, along, n * 1.7 + k * 4.3, 0.57, px) * smoothstep(0.6, 1.4, edge - up) * step(0.0, up);
    // (bubbles that have half gone, not a painted ribbon)
    float worn = saturate(SurfNoise(float2(along * 1.9 + k * 3.0, up * 4.1)) * 0.62 + SurfNoise(SurfTurn(float2(along, up)) * 11.0) * 0.38 - 0.22) * 1.7;
    return SurfBubbles(line1 * saturate(worn), float2(along, up + k), px) * 0.36;
}

// The white on the sand, the sheet's edge "behind" metres further up (minus: dry): the thread it carries while it runs up, what
// it lets lie at the wave's reach as it drains (gone in three seconds), and the torn net on the sheet's last metres.
// a0: the share of the period the run up takes.
float SurfSandFoam(float behind, float back, float2 p, float n, float a, float a0, float period, float px)
{
    float up = 1.0 - smoothstep(a0, a0 + 0.12, a);                                                      // 1 while it still runs up
    float thread = SurfThread(behind, p.x, n, lerp(0.62, 0.34, up), px) * lerp(0.45, 1.0, up);
    float lies = SurfThread(back, p.x, n + 0.41, 0.46 + 0.5 * saturate((a - a0) * 1.6), px) * (1.0 - up) * exp(-(a - a0) * period / 1.6) * 0.8;
    float lace = SurfLace(float2(p.x * 1.1, behind * 1.5 + n * 11.0));                                 // (it rides on the sheet, not on the sand)
    float net = saturate((lace + 0.72 * exp(-max(behind, 0.0) / 1.3) - 1.02) * 3.2) * step(0.0, behind) * lerp(0.35, 0.8, up) * saturate(1.0 - px * 1.2);
    return max(SurfBubbles(saturate(max(thread, net)), float2(p.x, behind + n * 3.1), px), SurfBubbles(lies, p, px));
}

#endif
