// RUST AND PEELING CLEAR COAT (owner, 2026-12-31: "I'd like to add rust and clear coat peal ... great for junkyards,
// inspecting old cars that have been sitting, beaters, and rat rods"). Scripts/CarWear.cs turns a car's save into these
// numbers; PSX/CarPaint reads this file only under PSX_CAR_WEAR, a program of its own for a worn car.
// Everything is drawn from the body's REST place in metres (bpos) and the car's own seed: the same car wears the same
// spots every day and in every view, and a dent takes its rust along. No sampler of its own; the shell's mask says what is paint.
//   _PSXWear   x peeling coat 0..1, y rust 0..1, z sun-faded 0..1, w the car's seed
//   _PSXWearB  the body mesh frame, metres: x front axle z, y rear axle z, z hub height, w arch radius
//   _PSXWearC  x sill height, y belt line, z dirt and dust 0..1, w the shine the coat keeps where it still lies
//   _PSXWearD  x top of the plastic bumpers (0: steel or chrome ones)
#ifndef PSX_CAR_WEAR_INCLUDED
#define PSX_CAR_WEAR_INCLUDED

float WearHash(float3 p) { p = frac(p * 0.1031); p += dot(p, p.zyx + 31.32); return frac((p.x + p.y) * p.z); }
float WearNoise(float3 x)
{
    float3 i = floor(x), f = frac(x); f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(lerp(WearHash(i), WearHash(i + float3(1, 0, 0)), f.x), lerp(WearHash(i + float3(0, 1, 0)), WearHash(i + float3(1, 1, 0)), f.x), f.y),
                lerp(lerp(WearHash(i + float3(0, 0, 1)), WearHash(i + float3(1, 0, 1)), f.x), lerp(WearHash(i + float3(0, 1, 1)), WearHash(i + 1.0), f.x), f.y), f.z);
}
// noise finer than a pixel is its mean: no crawl in the distance
float WearFine(float3 p, float k, float px) { float s = saturate(2.0 - px * k * 2.0); return s > 0.0 ? lerp(0.5, WearNoise(p * k), s) : 0.5; }

/// The paint's colour, worn. cover: the mask's paint share. Gives the share of coat that is gone (chalk and rust: no mirror),
/// the rust's share, and a height in metres for the light on the edges.
void PSXCarWear(inout float3 col, float cover, float nearGlass, float3 p, float3 n, out float bare, out float rust, out float height)
{
    bare = 0.0; rust = 0.0; height = 0.0;
    float px = length(fwidth(p));
    if (cover < 0.004) return;
    float seed = _PSXWear.w; float3 q = p + seed * float3(3.1, 1.7, 5.3);
    float sill = _PSXWearC.x, belt = _PSXWearC.y, side = smoothstep(0.35, 0.75, abs(n.x));
    float sun = max(smoothstep(0.30, 0.85, n.y), 0.45 * smoothstep(belt - 0.30, belt + 0.02, p.y) * smoothstep(-0.1, 0.15, n.y));
    float big = WearNoise(q * 1.3), mid = WearNoise(q * 4.3 + 7.1), small_ = WearFine(q + 3.3, 13.0, px), fine = WearFine(q + 9.7, 43.0, px);
    const float3 LW = float3(0.30, 0.59, 0.11);

    // 1. THE SUN: the colour goes toward gray and pale, most on top, in patches
    float fade = _PSXWear.z * (0.25 + 0.75 * sun) * (0.65 + 0.7 * (mid - 0.5));
    float lum = dot(col, LW);
    col = lerp(col, lum * float3(1.05, 1.02, 0.97) + 0.018, 0.42 * fade);

    // 2. THE CLEAR COAT lifts where the sun stands on it: a few small spots, then islands with a hard, ragged edge.
    // Inside them the colour lies bare: chalky, pale, no mirror. Round them the old coat still shines, milky at the lifted rim.
    float f = big * 0.34 + mid * 0.32 + small_ * 0.22 + fine * 0.12;
    float level = lerp(0.80, 0.34, _PSXWear.x) + (1.0 - sun) * 0.42;
    float d = f - level, e = max(0.004, px * 1.2);
    float peel = smoothstep(-e, e, d) * step(0.01, _PSXWear.x);
    float rim = smoothstep(-0.030, -0.004, d) * (1.0 - peel) * step(0.01, _PSXWear.x);
    float3 chalk = lerp(col, dot(col, LW).xxx, 0.30) * (0.86 + 0.38 * fine) + 0.030;
    // light paint has no darker chalk of its own: it dulls and yellows, and dirt lies along the lifted rim
    float light = smoothstep(0.25, 0.75, dot(col, LW));
    chalk *= lerp(1.0, float3(0.80, 0.77, 0.70), light);
    // in the heart of a big, old island the colour is gone too: the gray primer
    float primer = smoothstep(0.17, 0.21, d + (small_ - 0.5) * 0.12) * smoothstep(0.55, 0.95, _PSXWear.x);
    chalk = lerp(chalk, float3(0.150, 0.146, 0.142) * (0.62 + 0.76 * small_) * (0.85 + 0.3 * fine), primer);
    col = lerp(col, chalk, peel);
    col = lerp(col, lerp(dot(col, LW) + 0.16, dot(col, LW) * float3(0.62, 0.57, 0.48), light), 0.34 * rim * (1.0 + light));

    // 3. RUST where the water sits: round the wheel openings, along the sills and the foot of the doors, round the
    // glass, under the trunk's edge. First bubbles under the paint, then brown with a dark heart, and a thin stain running down.
    float zA = abs(p.z - _PSXWearB.x) < abs(p.z - _PSXWearB.y) ? _PSXWearB.x : _PSXWearB.y;
    float2 a = float2(p.z - zA, p.y - _PSXWearB.z);
    float ra = length(a) - _PSXWearB.w;
    float arch = side * (1.0 - smoothstep(0.015, 0.15, ra)) * smoothstep(-0.12, 0.0, a.y + 0.10);
    float rocker = side * (1.0 - smoothstep(0.02, 0.24, p.y - sill));
    float edge = nearGlass * (0.55 + 0.45 * smoothstep(0.0, 0.5, n.y));
    float tail = (1.0 - smoothstep(0.03, 0.20, p.y - sill)) * 0.8;
    float pot = max(max(arch, rocker), max(edge * 0.70, max(tail, primer * 0.55)));
    // a plastic bumper never rusts: all that stands before the front wheels or behind the rear ones, up to its top
    float past = max((abs(p.z) - max(abs(_PSXWearB.x), abs(_PSXWearB.y))) - _PSXWearB.w, 0.0);
    pot *= 1.0 - smoothstep(0.02, 0.05, past) * step(p.y, _PSXWearD.x);
    float amount = _PSXWear.y;
    // patches, not an even band: a slow noise says which end of the car caught it, two faster ones draw the patch's edge
    float where_ = (WearNoise(q * 0.9 + 50.0) - 0.5) * 2.6;
    float v = (WearNoise(q * 2.9 + 21.0) * 0.38 + WearNoise(q * 8.7 + 33.0) * 0.28 + small_ * 0.20 + fine * 0.14 - 0.5) * 9.0 + where_;
    float th = lerp(2.3, -0.3, amount) + (1.0 - pot) * 2.4, er = max(0.05, px * 9.0);
    float on = step(0.01, amount) * step(0.02, pot);
    rust = smoothstep(th - er, th + er, v) * on;
    float margin = smoothstep(th - 1.0, th - 0.1, v) * (1.0 - rust) * on;
    float bubble = smoothstep(0.60, 0.74, WearFine(q + 1.9, 62.0, px)) * margin;
    float grain = WearFine(q + 5.5, 88.0, px);
    float3 brown = lerp(float3(0.190, 0.066, 0.024), float3(0.058, 0.025, 0.016), smoothstep(0.25, 1.5, v - th + (small_ - 0.5) * 1.4));
    brown *= 0.62 + 0.76 * grain;
    // the stain: the same rust a hand higher, drawn out in threads
    float run = 0.0;
    if (on > 0.0 && side > 0.05)
    {
        float3 o = q + float3(0.0, 0.09, 0.0);
        float above = (WearNoise(o * 2.9 + 21.0) * 0.38 + WearNoise(o * 8.7 + 33.0) * 0.28 + 0.17 - 0.5) * 9.0 + where_;
        run = smoothstep(th - 0.2, th + 0.5, above) * smoothstep(0.50, 0.80, WearFine(float3(q.x, q.y * 0.07, q.z), 46.0, px)) * side * (1.0 - rust);
    }
    col = lerp(col, col * float3(0.62, 0.40, 0.25) + float3(0.030, 0.010, 0.002), 0.75 * run);
    col = lerp(col, col * float3(0.80, 0.62, 0.48), 0.8 * bubble);
    col = lerp(col, brown, rust);

    // 4. AN OLD CAR THAT SAT: dust on what faces up, dirt from the sills
    float dirt = smoothstep(sill + 0.50, sill + 0.02, p.y + mid * 0.22) * 0.62 * _PSXWearC.z;
    float dust = smoothstep(0.35, 0.9, n.y) * (0.30 + 0.35 * mid) * _PSXWearC.z;
    col = lerp(col, float3(0.105, 0.083, 0.060), dirt);
    col = lerp(col, float3(0.235, 0.215, 0.180), dust);

    bare = saturate(max(max(peel, rust), max(0.35 * rim, max(bubble * 0.5, max(run * 0.6, max(dirt, dust))))));
    height = 0.0006 * bubble + 0.0004 * rust * grain - 0.00025 * peel + 0.0002 * rim;
    col = max(col, 0.0);
    bare *= cover; rust *= cover; height *= cover;
}

/// A height field's light: the surface tilted by the screen's own slopes of it (no more noise than was drawn).
float3 WearBump(float3 N, float3 wpos, float h)
{
    float3 sx = ddx(wpos), sy = ddy(wpos), r1 = cross(sy, N), r2 = cross(N, sx);
    float det = dot(sx, r1);
    float3 g = sign(det) * (ddx(h) * r1 + ddy(h) * r2);
    float3 t = abs(det) * N - g;
    float l = dot(t, t);
    return l > 1e-20 ? t * rsqrt(l) : N;
}
#endif
