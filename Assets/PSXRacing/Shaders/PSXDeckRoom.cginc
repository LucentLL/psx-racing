#ifndef PSX_DECKROOM_INCLUDED
#define PSX_DECKROOM_INCLUDED
// A PARKING DECK'S INSIDE, TRACED BEHIND ITS OPENINGS (decks2-1224, 2026-12-24). The owner: "the underground parking deck assets can be
// used for the above ground parking decks in the game too". 290 decks stand in the city and the car goes into six of them; the others are
// seen from the street, where a flat dark grey stood behind the columns. Here the quads behind the openings work out, for each pixel, what
// the eye would see inside: the storey's floor and ceiling with its tees, the rows of columns, the ramps' upstands, parked cars, the
// fluorescent tubes, and the daylight at the far side.
//
// THE DECK'S OWN FRAME. Everything is laid out in the DECK's plan (x along its long side, z across it, metres from its middle; y up from
// the storey's floor), never in the wall's: two walls that meet at a corner look into the same room, and nothing slides when the eye
// moves. CityMeshes.DeckFronts.cs hands over that plan point per vertex and lays its columns, poles and parapets by the same rules:
//   modules (two stall rows and an aisle) of DR_MODULE_M, whole ones across the deck; columns every DR_BAY_M, whole ones along it.
// Straight planes and boxes only, no texture coordinates of a wall: at any angle the picture is the true perspective.

#define DR_MODULE_M   18.0
#define DR_BAY_M      8.5
#define DR_SLAB_M     0.28
#define DR_PARAPET_M  1.05
#define DR_STALL_M    2.74
#define DR_STALL_L    5.20
#define DR_TEE_PITCH  1.30
#define DR_TEE_DROP   0.38
#define DR_FAR        1e6

// what the material says (PSX/DeckRoom's Properties)
// _DrTex: the kit's surfaces as luminance around 0.5 - R wall, G ceiling, B floor, A column (0.5 grey without the kit)

float DrHash(float2 p)
{
    float3 q = frac(float3(p.xyx) * 0.1031);
    q += dot(q, q.yzx + 33.33);
    return frac((q.x + q.y) * q.z);
}

float DrNz(float v) { return abs(v) < 1e-5 ? (v < 0.0 ? -1e-5 : 1e-5) : v; }

struct DrDeck
{
    float2 h;        // half length, half width
    float lh;        // storey to storey
    float levels;
    float seed;      // 0..1
    float bay, mod;  // the bay along x, the module across z
    float nm;        // modules
    float hc;        // the slab's underside over the floor
    float tees;      // 1: precast double tees, 0: a flat slab
};

DrDeck DrMake(float2 h, float lh, float levels, float seed)
{
    DrDeck k;
    k.h = max(h, 2.0); k.lh = lh; k.levels = levels; k.seed = seed;
    k.bay = 2.0 * k.h.x / max(1.0, floor(2.0 * k.h.x / DR_BAY_M + 0.5));
    k.nm = max(1.0, floor(2.0 * k.h.y / DR_MODULE_M + 0.5));
    k.mod = 2.0 * k.h.y / k.nm;
    k.hc = lh - DR_SLAB_M;
    k.tees = step(0.35, frac(seed * 7.31));
    return k;
}

// A ROW OF LIKE BOXES along x: centres at off + k * pitch, half length hx, between z0 and z1, y0 and y1. The first one the ray meets before
// tMax, a share `keep` of the places standing (an empty stall), none past `lim` from the middle; DR_FAR where it meets none. id: its number in the row; n: the face met.
float DrRow(float3 o, float3 d, float3 inv, float z0, float z1, float y0, float y1, float off, float pitch, float hx, float keep, float key, float lim, float tMax,
            out float id, out float3 n)
{
    id = 0.0; n = float3(0.0, 1.0, 0.0);
    float a = (z0 - o.z) * inv.z, b = (z1 - o.z) * inv.z;
    float c = (y0 - o.y) * inv.y, e = (y1 - o.y) * inv.y;
    float tz = min(a, b), ty = min(c, e);
    float t0 = max(max(tz, ty), 0.0), t1 = min(min(max(a, b), max(c, e)), tMax);
    if (t1 <= t0) return DR_FAR;
    float s = d.x < 0.0 ? -1.0 : 1.0;
    float x0 = (o.x + d.x * t0 - off) * s, x1 = (o.x + d.x * t1 - off) * s, ad = max(abs(d.x), 1e-5);
    float k = ceil((x0 - hx) / pitch);
    [unroll] for (int i = 0; i < 3; i++)
    {
        float lo = k * pitch - hx;
        if (lo > x1) return DR_FAR;
        if (keep > 0.999 || (abs(k) * pitch < lim && DrHash(float2(k * s + 57.0, key)) < keep))
        {
            id = k * s;
            if (lo > x0) { n = float3(-s, 0.0, 0.0); return t0 + (lo - x0) / ad; }
            n = tz > ty ? float3(0.0, 0.0, d.z < 0.0 ? 1.0 : -1.0) : float3(0.0, d.y < 0.0 ? 1.0 : -1.0, 0.0);
            return t0;
        }
        k += 1.0;
    }
    return DR_FAR;
}

// How open a point inside is to the day: the four open sides, each falling off with the way to it.
float DrOpen(DrDeck k, float3 p)
{
    float4 s = max(float4(k.h.x - p.x, k.h.x + p.x, k.h.y - p.z, k.h.y + p.z), 0.0) / 3.4;
    float4 w = 1.0 / (1.0 + s * s);
    return min(dot(w, float4(0.30, 0.30, 0.42, 0.42)), 0.62) + 0.012;
}

// The tubes over a module's aisle: one a bay, a share of them dead, a few dim. x: this place's light, 0..1
float DrTubeOn(DrDeck k, float bay, float m, float storey)
{
    float h = DrHash(float2(bay * 1.7 + m * 31.0, storey * 13.0 + k.seed * 911.0));
    return h < 0.09 ? 0.0 : h < 0.16 ? 0.35 : 1.0;
}

// The tubes' light arriving at p on a face n (1 = the lit floor right under a tube).
float DrTubeLight(DrDeck k, float3 p, float3 n, float storey)
{
    float m = clamp(floor((p.z + k.h.y) / k.mod), 0.0, k.nm - 1.0);
    float zc = -k.h.y + (m + 0.5) * k.mod;
    float bx = (p.x + k.h.x) / k.bay - 0.5, b0 = floor(bx);
    float e = 0.0, yt = k.hc - 0.45;
    [unroll] for (int i = -1; i < 3; i++)
    {
        float b = b0 + i;
        float3 v = float3(-k.h.x + (b + 0.5) * k.bay - p.x, yt - p.y, zc - p.z);
        float r2 = dot(v, v) + 0.35;
        float c = max(dot(v, n) * rsqrt(r2), 0.0);
        e += DrTubeOn(k, b, m, storey) * (c * 0.92 + 0.10) / (1.0 + r2 * 0.16);
    }
    return e * 0.95 + 0.120;   // (and what the other surfaces give back: a deck is dim between its tubes, never black)
}

// The stalls' lines on a floor (and on the open top): 0..1. p in the deck's plan, w the width of a pixel on it, metres.
float DrStalls(DrDeck k, float2 p, float w)
{
    float q = (p.y + k.h.y) / k.mod, m = floor(q), z = (q - m) * k.mod;
    float in0 = min(z, k.mod - z);                                  // metres from the module's line
    float sx = abs(frac(p.x / DR_STALL_M) - 0.5) * DR_STALL_M;       // from a stall's middle: the line stands at half a stall
    float ln = DR_STALL_M * 0.5 - sx;
    float hw = 0.055, ww = max(w, 0.004);
    float a = saturate((hw - ln) / ww + 0.5) * min(1.0, 2.0 * hw / ww);
    a *= saturate((DR_STALL_L - in0) / ww + 0.5) * step(abs(p.x), k.h.x - 5.6);
    return a * step(12.0, k.mod);
}

struct DrHit
{
    float3 alb;      // its colour, linear
    float3 p, n;
    float t;
    float glow;      // a tube's own light, 0..1
    float sky;       // the far opening, 0..1
};

// The kit's surface sheet at plan metres q, one repeat every m metres, ch its channel; w the pixel's width there, metres.
float DrLum(sampler2D tex, float2 q, float m, float4 ch, float w)
{
    float lod = log2(max(w * 1024.0 / m, 1.0));
    return dot(tex2Dlod(tex, float4(q / m, 0.0, lod)), ch) * 2.0;
}

// THE SURFACES, shared by what is traced behind an opening and by a drivable deck's real faces. p over the deck's plan (y over the
// storey's floor), w a pixel's width there, metres.
float3 DrAlbFloor(DrDeck k, sampler2D tex, float3 p, float w, float key, float x0)
{
    float l = DrLum(tex, p.xz, 3.0, float4(0, 0, 1, 0), w);
    float q = frac((p.z + k.h.y) / k.mod) * k.mod, in0 = min(q, k.mod - q);
    // the wheels' tracks down the aisle, the drips where the engines stand
    float worn = 1.0 - 0.16 * smoothstep(1.3, 0.3, abs(abs(in0 - k.mod * 0.5) - 0.9));
    float sx = (p.x - x0) / DR_STALL_M;
    float2 st = float2((frac(sx) - 0.5) * DR_STALL_M, in0 - 1.5);
    worn *= 1.0 - 0.35 * exp(-dot(st, st) * 1.6) * DrHash(float2(floor(sx), key + floor((p.z + k.h.y) / k.mod * 2.0)));
    return float3(0.235, 0.230, 0.220) * (l * worn);
}

float3 DrAlbColumn(sampler2D tex, float3 p, float3 n, float w)
{
    float2 q = abs(n.x) > 0.5 ? p.zy : p.xy;
    float l = DrLum(tex, q, 2.0, float4(0, 0, 0, 1), w);
    // the worn yellow band round a column's foot
    float band = smoothstep(0.02 + w, 0.02 - w, abs(p.y - 0.72) - 0.52);
    return lerp(float3(0.37, 0.365, 0.35) * l, float3(0.58, 0.37, 0.035) * l, band * saturate(l * 2.6 - 1.15));
}

float3 DrAlbWall(sampler2D tex, float3 p, float3 n, float w)
{
    return float3(0.36, 0.355, 0.34) * DrLum(tex, abs(n.x) > 0.5 ? p.zy : p.xy, 3.0, float4(1, 0, 0, 0), w);
}

// A low sun's own patch: does the way from p towards the sun (lf, the deck's frame) leave through an opening? spine: a wall along the middle.
float DrSun(DrDeck k, float3 p, float3 lf, float spine)
{
    float sx = ((lf.x > 0.0 ? k.h.x : -k.h.x) - p.x) / (abs(lf.x) < 1e-4 ? 1e-4 : lf.x), sz = ((lf.z > 0.0 ? k.h.y : -k.h.y) - p.z) / (abs(lf.z) < 1e-4 ? 1e-4 : lf.z);
    float so = max(min(sx, sz), 0.0), sy = p.y + lf.y * so;
    float2 at = p.xz + lf.xz * so;
    float u = sx < sz ? at.y + k.h.y : at.x + k.h.x, cp = sx < sz ? k.mod * 0.5 : k.bay;
    float bar = smoothstep(0.26, 0.38, abs(frac(u / cp + 0.5) - 0.5) * cp);
    return smoothstep(DR_PARAPET_M - 0.04, DR_PARAPET_M + 0.04, sy) * smoothstep(k.hc + 0.02, k.hc - 0.10, sy) * bar * (spine > 0.5 && at.y * p.z < 0.0 ? 0.0 : 1.0);
}

float3 DrCarPaint(float h)
{
    // the car parks of 1999: white, silver, black, dark blue, dark green, red, tan
    return h < 0.24 ? float3(0.56, 0.56, 0.54) : h < 0.42 ? float3(0.30, 0.31, 0.32) : h < 0.58 ? float3(0.022, 0.022, 0.026) : h < 0.72 ? float3(0.03, 0.05, 0.13)
         : h < 0.82 ? float3(0.02, 0.07, 0.05) : h < 0.92 ? float3(0.26, 0.02, 0.02) : float3(0.30, 0.24, 0.17);
}

// The eye's ray into storey `storey` from p0 (deck plan, y over that storey's floor) along d; px: a pixel's width per metre of way; t0: the
// way from the eye to p0; fine: 1 with the cars and the tees, 0 far out.
DrHit DrTrace(DrDeck k, sampler2D tex, float3 p0, float3 d, float storey, float px, float t0, float fine)
{
    float3 inv = 1.0 / float3(DrNz(d.x), DrNz(d.y), DrNz(d.z));
    DrHit r;
    r.glow = 0.0; r.sky = 0.0;
    float hc = k.hc;
    // out at the far side
    float tx = ((d.x > 0.0 ? k.h.x : -k.h.x) - p0.x) * inv.x, tz = ((d.z > 0.0 ? k.h.y : -k.h.y) - p0.z) * inv.z;
    float tOut = max(min(tx, tz), 0.0);
    float tY = (d.y > 0.0 ? hc - p0.y : -p0.y) * inv.y;
    tY = max(tY, 0.0);
    float t = min(tOut, tY);
    float kind = tOut < tY ? 3.0 : d.y > 0.0 ? 1.0 : 0.0;           // 0 floor, 1 ceiling, 3 the far side, 2 column, 4 car, 5 tube, 6 upstand, 7 tee
    float3 n = kind < 0.5 ? float3(0, 1, 0) : kind < 1.5 ? float3(0, -1, 0) : tx < tz ? float3(d.x > 0.0 ? -1 : 1, 0, 0) : float3(0, 0, d.z > 0.0 ? -1 : 1);
    float id = 0.0, i2, row = 0.0; float3 n2; float tt;
    float s = d.z < 0.0 ? -1.0 : 1.0;
    float m0 = clamp(floor((p0.z + k.h.y) / k.mod), 0.0, k.nm - 1.0);
    float busy = lerp(0.72, 0.30, saturate(storey / max(k.levels - 1.0, 1.0))) * lerp(0.75, 1.1, frac(k.seed * 3.7));
    float key = storey * 7.0 + k.seed * 613.0;
    // the tees' stems, square to the aisle (precast): their sides are what makes a deck's ceiling
    if (k.tees > 0.5 && fine > 0.02 && d.y > 0.0)
    {
        tt = DrRow(p0, d, inv, -k.h.y, k.h.y, hc - DR_TEE_DROP, hc + 0.1, 0.0, DR_TEE_PITCH, 0.08, 1.0, 0.0, 0.0, t, i2, n2);
        if (tt < t) { t = tt; n = n2; kind = 7.0; }
    }
    [loop] for (int i = 0; i < 4; i++)
    {
        float m = m0 + i * s;
        if (m < -0.5 || m > k.nm - 0.5) break;
        float zl = -k.h.y + m * k.mod, zh = zl + k.mod, zn = s > 0.0 ? zl : zh, zf = s > 0.0 ? zh : zl;
        if ((zn - p0.z) * inv.z > t) break;
        // the module's far line: its columns, and a ramp's upstand on some of the lines
        float line_ = s > 0.0 ? m + 1.0 : m;
        bool inner = line_ > 0.5 && line_ < k.nm - 0.5;
        tt = DrRow(p0, d, inv, zf - 0.30, zf + 0.30, -0.1, hc + 0.1, -k.h.x, k.bay, 0.30, 1.0, 0.0, 0.0, t, i2, n2);
        if (tt < t) { t = tt; n = n2; kind = 2.0; id = i2; }
        if (i == 0)
        {
            tt = DrRow(p0, d, inv, zn - 0.30, zn + 0.30, -0.1, hc + 0.1, -k.h.x, k.bay, 0.30, 1.0, 0.0, 0.0, t, i2, n2);
            if (tt < t && tt > 0.05) { t = tt; n = n2; kind = 2.0; id = i2; }
        }
        if (inner && DrHash(float2(line_, k.seed * 77.0)) < 0.7)
        {
            float a = (zf - 0.10 - p0.z) * inv.z, b = (zf + 0.10 - p0.z) * inv.z, c = min(a, b);
            float yy = p0.y + d.y * c;
            if (c > 0.0 && c < t && yy < 1.02) { t = c; n = float3(0, 0, -s); kind = 6.0; }
        }
        // the tubes over the aisle: at least a pixel wide, their light spread over it
        float zc = zl + 0.5 * k.mod, thick = max(0.055, px * (t0 + abs(zc - p0.z)) * 0.5);
        tt = DrRow(p0, d, inv, zc - 0.13, zc + 0.13, hc - DR_TEE_DROP - 0.06 - thick, hc - DR_TEE_DROP - 0.06, -k.h.x + 0.5 * k.bay, k.bay, 0.62, 1.0, 0.0, 0.0, t, i2, n2);
        if (tt < t) { t = tt; n = n2; kind = 5.0; id = i2; row = m; r.glow = DrTubeOn(k, i2, m, storey) * min(1.0, 0.055 / thick); }
        // the parked cars, nose to the lines: a body and a cabin
        if (fine > 0.02 && k.mod > 12.0)
        {
            [unroll] for (int e = 0; e < 2; e++)
            {
                float zw = e == 0 ? zl : zh, q = e == 0 ? 1.0 : -1.0, ck = key + m * 5.0 + e * 2.3;
                tt = DrRow(p0, d, inv, zw + q * 0.55, zw + q * 5.05, 0.20, 0.82, 0.0, DR_STALL_M, 0.87, busy, ck, k.h.x - 6.8, t, i2, n2);
                if (tt < t) { t = tt; n = n2; kind = 4.0; id = i2; row = ck; }
                tt = DrRow(p0, d, inv, zw + q * 1.55, zw + q * 4.15, 0.80, 1.38, 0.0, DR_STALL_M, 0.70, busy, ck, k.h.x - 6.8, t, i2, n2);
                if (tt < t) { t = tt; n = n2; kind = 4.5; id = i2; row = ck; }
            }
        }
    }
    float3 p = p0 + d * t;
    r.p = p; r.n = n; r.t = t;
    float w = px * (t0 + t) / max(abs(dot(n, d)), 0.06);
    if (kind < 0.5)
    {
        r.alb = DrAlbFloor(k, tex, p, w, key, DR_STALL_M * 0.5);
        r.alb = lerp(r.alb, float3(0.52, 0.52, 0.49), DrStalls(k, p.xz, w) * 0.75);
    }
    else if (kind < 1.5 || kind > 6.5) r.alb = float3(0.38, 0.375, 0.36) * lerp(1.0, DrLum(tex, kind > 6.5 && abs(n.x) > 0.5 ? p.zy : p.xz, 3.0, float4(0, 1, 0, 0), w), 0.5) * (kind > 6.5 && n.y < -0.5 ? 1.06 : 1.0);
    else if (kind < 2.5)
        r.alb = DrAlbColumn(tex, p, n, w);
    else if (kind < 3.5)
    {
        // the far side: its columns, its parapet, the day over it
        float u = abs(n.x) > 0.5 ? p.z + k.h.y : p.x + k.h.x, cp = abs(n.x) > 0.5 ? k.mod * 0.5 : k.bay;
        float c = abs(frac(u / cp + 0.5) - 0.5) * cp;
        float open = smoothstep(0.30 - w, 0.30 + w, c) * smoothstep(DR_PARAPET_M - w, DR_PARAPET_M + w, p.y);
        r.sky = open;
        r.alb = DrAlbWall(tex, p, n, w);
    }
    else if (kind < 5.0)
    {
        float h = DrHash(float2(id + 9.0, row));
        float3 paint = DrCarPaint(h);
        if (kind > 4.2) r.alb = n.y > 0.5 ? paint : lerp(float3(0.012, 0.013, 0.015), paint, smoothstep(0.03, 0.0, 1.38 - p.y));
        else
        {
            float under = smoothstep(0.46, 0.30, p.y);
            r.alb = lerp(paint, float3(0.012, 0.012, 0.012), under);
            // the lamps at the tail, or the bumper's shade
            float x = (frac(p.x / DR_STALL_M + 0.5) - 0.5) * DR_STALL_M;
            if (abs(n.z) > 0.5) r.alb = lerp(r.alb, float3(0.22, 0.008, 0.006), step(0.52, abs(x)) * step(abs(p.y - 0.66), 0.07));
        }
    }
    else if (kind < 5.5) r.alb = float3(0.62, 0.62, 0.60);
    else r.alb = DrAlbWall(tex, p, n, w);
    if (kind != 5.0) r.glow = 0.0;
    return r;
}

#endif
