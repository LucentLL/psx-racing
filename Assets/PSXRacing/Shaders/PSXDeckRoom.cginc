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

// THE DAY IN A DECK (light154, 2026-12-31). Seen from the street at noon a deck's openings were nearly black: a ceiling 10 m in had 3 % of
// the light of the wall round it, the floor one drives in over had 26 of 255. Three things were missing. An opening 1.7 m high lights
// deeper than DrOpen let it. The sunlit street below it throws its light up at the ceilings and in on the columns. And what comes in goes
// round: floor, ceiling and walls hand it on, so the middle is dim, not black. x: the sky's share, y: the sun's, both of light on open ground.
float _PSXDeckDay;      // 1 this (Scripts/DeckDay.cs; LAB "PARKING DECKS: DAYLIGHT"), 0 as it was

float2 DrDay(DrDeck k, float3 p, float3 n)
{
    float open = DrOpen(k, p);
    float2 was = float2(open * (n.y < -0.5 ? 0.62 : n.y > 0.5 ? 1.0 : 0.85), open * (n.y < -0.5 ? 0.20 : 0.05));
    float4 s = max(float4(k.h.x - p.x, k.h.x + p.x, k.h.y - p.z, k.h.y + p.z), 0.0) / 4.8;
    float near_ = min(dot(1.0 / (1.0 + s * s), float4(0.34, 0.34, 0.44, 0.44)), 0.66);
    // ceiling: mostly the street's light from below; floor: the sky over the parapet; a column or a wall: both
    float2 day = n.y < -0.5 ? float2(0.72, 0.30) : n.y > 0.5 ? float2(1.00, 0.10) : float2(0.92, 0.22);
    return lerp(was, near_ * day + float2(0.060, 0.030), _PSXDeckDay);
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

// ---- A DRIVABLE DECK'S REAL FACES (decks3-1224) ----------------------------------------------------------------------------------
// They have derivatives of their own, so a floor seen flat across the bonnet keeps its grain (the traced room's one width a pixel took the
// long side of the pixel for both: that was the soft floor).
float DrLumG(sampler2D tex, float2 q, float m, float4 ch, float2 dx, float2 dy)
{
    return dot(tex2Dgrad(tex, q / m, dx / m, dy / m), ch) * 2.0;
}

// CityMeshes.Decks.cs: a bay's stalls and its aisle, metres
#define DR_REAL_STALL_L   5.49
#define DR_REAL_WALL      0.30
#define DR_REAL_SPINE     0.15
#define DR_REAL_COL       8.22
#define DR_REAL_FIRST     0.80
#define DR_LANE_M         2.7
#define DR_LANE_LEN       9.0

// One of the sheet's sixteen oil stains, 1 m across, its middle at q = 0; h picks it.
float DrStain(sampler2D sheet, float2 q, float h, float2 dx, float2 dy)
{
    if (max(abs(q.x), abs(q.y)) > 0.49) return 0.0;
    float c = floor(h * 15.99);
    float2 cell = float2(c - 4.0 * floor(c * 0.25), floor(c * 0.25));
    return tex2Dgrad(sheet, (q + 0.5 + cell) * 0.25, dx * 0.25, dy * 0.25).g;
}

// THE FLOOR of a drivable deck: the slab at 512 texels a metre with its joints, oil where the engines stand, the rubber of the lanes round
// the ramps, the stalls' white lines (coverage, not faces: they lie in the floor's own light and cost no triangle).
// p the deck's plan, dx and dy a pixel's steps on it. shine: how polished it is there.
float3 DrFloorReal(DrDeck k, sampler2D sheet, float3 p, float2 dx, float2 dy, float storey, out float shine)
{
    float turn = k.h.y * 0.5 + 3.2, ax = abs(p.x), az = abs(p.z), sx = p.x < 0.0 ? -1.0 : 1.0, sz = p.z < 0.0 ? -1.0 : 1.0;
    float wx = max(length(float2(dx.x, dy.x)), 0.002), wz = max(length(float2(dx.y, dy.y)), 0.002);
    float2 o = p.xz + storey * float2(1.37, 2.11);
    float4 s = tex2Dgrad(sheet, o / 4.0, dx / 4.0, dy / 4.0);
    // the slab again, turned and broader: no repeat shows down a long bay
    float2 t0 = float2(0.8, -0.6), t1 = float2(0.6, 0.8);
    float4 bs = tex2Dgrad(sheet, float2(dot(o, t0), dot(o, t1)) / 13.3, float2(dot(dx, t0), dot(dx, t1)) / 13.3, float2(dot(dy, t0), dot(dy, t1)) / 13.3);
    float b = bs.r * 2.0, pol = lerp(s.a, bs.a, 0.6);   // (the polish has a patch one would see come back every 4 m)
    float l = s.r * 2.0 * lerp(1.0, b, 0.85);
    // the joints at the column lines and down each bay's middle
    float jx = abs(frac((p.x + k.h.x - DR_REAL_FIRST) / DR_REAL_COL + 0.5) - 0.5) * DR_REAL_COL, mid = k.h.y * 0.5 - 0.075, jz = abs(az - mid);
    float joint = max(saturate((0.007 - jx) / wx + 0.5) * min(1.0, 0.014 / wx), saturate((0.007 - jz) / wz + 0.5) * min(1.0, 0.014 / wz));
    // the lanes: down both aisles and half round about the ends of the ramps' wall, up on the outer side and down on the inner (CityDecks.BuildLap)
    float x1 = k.h.x - turn;
    float2 c = float2(max(ax - x1, 0.0), az);
    float ring = length(c) - mid, side = ring < 0.0 ? -1.0 : 1.0;
    float2 g = c / max(length(c), 1e-3);
    float quarter = x1 + mid * 1.5708, way = c.x > 0.0 ? x1 + mid * atan2(c.x, c.y) : ax;
    way = sx * (sz > 0.0 ? way : 2.0 * quarter - way);
    float rl = max(floor(4.0 * quarter / DR_LANE_LEN + 0.5), 1.0) / (4.0 * quarter);
    float2 gw = float2(g.x * sx, g.y * sz), tw = float2(-gw.y, gw.x);
    float rub = abs(ring) < DR_LANE_M ? tex2Dgrad(sheet, float2(way * rl + side * 0.29 + storey * 0.37, (abs(ring) - DR_LANE_M * 0.5) / DR_LANE_M),
                                                  float2(dot(dx, tw) * rl, dot(dx, gw) / DR_LANE_M), float2(dot(dy, tw) * rl, dot(dy, gw) / DR_LANE_M)).b : 0.0;
    rub *= c.x > 0.0 ? 0.95 : 0.70;
    // the stalls: numbered from the first column line; the lines stand at whole numbers between the turning bays
    float n = (p.x + k.h.x - DR_REAL_FIRST) / DR_STALL_M, n0 = ceil((turn + 1.5 - DR_REAL_FIRST) / DR_STALL_M - 1e-3), n1 = floor((2.0 * k.h.x - turn - 1.5 - DR_REAL_FIRST) / DR_STALL_M + 1e-3);
    float inA = az - DR_REAL_SPINE, inB = k.h.y - DR_REAL_WALL - az, head = min(inA, inB), st = floor(n), row = (inA < inB ? 1.0 : 2.0) * sz;
    float h = DrHash(float2(st + 5.0, storey * 7.0 + row * 1.9 + k.seed * 613.0)), h2 = frac(h * 57.31), h3 = frac(h * 913.7);
    float oil = 0.0;
    if (st > n0 - 0.5 && st < n1 - 0.5 && head < DR_REAL_STALL_L)
    {
        // where an engine stands, nose in or (one in five) backed in
        float2 q = float2((n - st - 0.5) * DR_STALL_M + (h2 - 0.5) * 0.7, head - (h3 < 0.8 ? 1.75 : 3.55) + (h3 * 7.0 - floor(h3 * 7.0) - 0.5) * 0.5);
        // (the sheet's drips are a hand wide: 1.7 times as large here, in the soft patch years of them soaked into the slab)
        float2 q2 = q / 1.7, dx2 = dx / 1.7, dy2 = dy / 1.7;
        oil = DrStain(sheet, h2 < 0.5 ? q2 : q2.yx * float2(1.0, -1.0), h, h2 < 0.5 ? dx2 : dx2.yx * float2(1.0, -1.0), h2 < 0.5 ? dy2 : dy2.yx * float2(1.0, -1.0)) * (h > 0.22 ? 0.95 : 0.40);
        float soak = saturate(1.25 - length(float2(q.x, q.y > 0.0 == (h3 < 0.8) ? q.y * 0.55 : q.y) / float2(0.66 + 0.26 * h2, 0.95 + 0.45 * h3)) + (l - 1.0) * 0.8);
        oil = max(oil, soak * soak * (3.0 - 2.0 * soak) * (0.28 + 0.46 * h));
    }
    else
    {
        // and here and there where one waited
        float2 cell = floor(o / 4.3); float e = DrHash(cell + k.seed * 71.0), e2 = frac(e * 91.7);
        if (e < 0.30) oil = DrStain(sheet, o - (cell + 0.5) * 4.3 - (float2(e2, frac(e2 * 37.0)) - 0.5) * 2.6, frac(e * 531.1), dx, dy) * 0.80;
    }
    // the edge by the parapet: where the rain comes in
    l *= 1.0 - 0.20 * smoothstep(1.5, 0.0, min(inB, k.h.x - DR_REAL_WALL - ax)) * saturate(b * 1.6 - 0.6);
    float ln = abs(n - floor(n + 0.5)) * DR_STALL_M, ni = floor(n + 0.5), hw = 0.075;   // (six inches: four fell under a pixel a few stalls on)
    float line_ = ni > n0 - 0.5 && ni < n1 + 0.5 ? saturate((hw - ln) / wx + 0.5) * min(1.0, 2.0 * hw / wx) * saturate((DR_REAL_STALL_L - head) / wz + 0.5) : 0.0;
    // paint worn through on the slab's high grain, more so where the wheels cross its end
    line_ *= 0.68 + 0.32 * saturate((s.r * 2.0 - lerp(0.93, 1.02, saturate(head / DR_REAL_STALL_L))) * 9.0 + 0.9);
    float3 alb = lerp(float3(0.242, 0.236, 0.224) * l, float3(0.60, 0.60, 0.565) * lerp(1.0, l, 0.6), line_);
    alb *= 1.0 - 0.55 * joint;
    alb *= 1.0 - 0.74 * rub;
    alb *= 1.0 - 0.86 * oil * float3(0.94, 0.98, 1.0);
    shine = saturate(lerp(pol, 1.0, saturate(oil * 1.3)) * (1.0 - 0.6 * line_) * (1.0 - 0.7 * joint) + rub * 0.12);
    return alb;
}

// THE TUBES IN A POLISHED SLAB: the way the eye's ray is thrown back meets the tubes' height; how near a tube it comes there. d the eye's ray.
float DrTubeShine(DrDeck k, float3 p, float3 n, float3 d, float storey, float shine)
{
    float3 v = reflect(d, n);
    if (v.y < 0.04) return 0.0;
    float t = (k.hc - 0.50 - p.y) / v.y;
    float2 at = p.xz + v.xz * t;
    float m = clamp(floor((at.y + k.h.y) / k.mod), 0.0, k.nm - 1.0), b = floor((at.x + k.h.x) / k.bay);
    float2 e = float2(at.x - (-k.h.x + (b + 0.5) * k.bay), at.y - (-k.h.y + (m + 0.5) * k.mod));
    e.x -= clamp(e.x, -0.61, 0.61);
    float2 a = v.xz / max(length(v.xz), 1e-3);
    float al = dot(e, a) * v.y, ac = dot(e, float2(-a.y, a.x)), s = lerp(0.34, 0.13, shine) * t;
    float f = 1.0 - saturate(-dot(d, n)); f = 0.035 + 0.965 * f * f * f * f * f;
    return DrTubeOn(k, b, m, storey) * f * min(0.06 / (3.14 * s * s), 1.0) * exp(-(al * al + ac * ac) / (s * s)) * shine * step(abs(at.x), k.h.x) * step(abs(at.y), k.h.y);
}

struct DrHit
{
    float3 alb;      // its colour, linear
    float3 p, n;
    float t;
    float glow;      // a tube's own light, 0..1
    float sky;       // the far opening, 0..1
    float4 car;      // the parked cars before it: their paint times the share of the pixel they cover, that share
    float3 carAt;    // where the first of them stands in the ray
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

float3 DrColumnPaint(float l, float3 p, float w)
{
    // the worn yellow band round a column's foot
    float band = smoothstep(0.02 + w, 0.02 - w, abs(p.y - 0.72) - 0.52);
    return lerp(float3(0.37, 0.365, 0.35) * l, float3(0.47, 0.325, 0.07) * l, band * (0.12 + 0.80 * smoothstep(0.80, 1.02, l)));
}

float3 DrAlbColumn(sampler2D tex, float3 p, float3 n, float w)
{
    return DrColumnPaint(DrLum(tex, abs(n.x) > 0.5 ? p.zy : p.xy, 2.0, float4(0, 0, 0, 1), w), p, w);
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

// ---- THE PARKED CARS (deckcars148, 2026-12-28; the owner: "Not a fan of these lowpoly cars in the parking garage. Should be traffic
// cars, or just empty"). Until PC147 a car in here was two traced boxes. Now it is the traffic's own car, as pictures: when the city loads
// DeckCars.cs draws each of the lot's cars from 13 sides (0 to 180 degrees round it, the other half is the mirror image) into one sheet
// with the pass DeckCar of PSXDeckRoom.shader, and the eye's ray meets the picture that looks its way, standing in the middle of the stall.
// No sheet (a phone, a build without the cars): the stalls are empty. Never a box again.
sampler2D _PSXDeckCars;      // rgb the paint times how much of the texel the car covers, a that share
float4 _PSXDeckCarsOn;       // x 1: the sheet is there; y how many cars; z the pictures round one; w the smallest mip whose cells hold
#define DR_CAR_W      6.20   // what one cell of the sheet shows, metres (DeckCars.cs has the same three)
#define DR_CAR_H      2.325
#define DR_CAR_Y      1.0625 // the cell's middle over the floor
#define DR_CAR_CELL   304.0  // texels over DR_CAR_W
#define DR_CAR_SIN    0.0872 // the pictures are taken from 5 degrees up
#define DR_CAR_COS    0.9962

// How wide a car 4.6 m long and 1.8 m wide stands before an eye whose way to it makes this angle with its nose.
float DrCarWide(float sn, float cs) { return 4.6 * abs(sn) + 1.8 * abs(cs); }

// The picture `col` of the car in row `row`, met by the ray. c its middle, f its nose (the plan), side 1 or -1 (the mirrored half). rgb covered, a cover.
float4 DrCarPic(float3 p0, float3 d, float3 c, float2 f, float side, float col, float row, float wide, float px, float t0, out float t)
{
    float sn, cs; sincos(col * 3.14159265 / (_PSXDeckCarsOn.z - 1.0), sn, cs);
    float2 h = f * cs + float2(f.y, -f.x) * (side * sn);                       // from the car to where this picture was taken
    float3 e = float3(h.x * DR_CAR_COS, DR_CAR_SIN, h.y * DR_CAR_COS), u = float3(-h.x * DR_CAR_SIN, DR_CAR_COS, -h.y * DR_CAR_SIN);
    t = dot(c - p0, e) / min(dot(d, e), -0.08);
    float3 q = p0 + d * t - c;
    // (as wide as the car is from where the eye is, not from where the picture was taken: the two pictures of a turn have one outline, and none shines through the other)
    float2 uv = float2(dot(q.xz, float2(-h.y, h.x)) * side * DrCarWide(sn, cs) / (DR_CAR_W * wide), dot(q, u) / DR_CAR_H) + 0.5;
    if (any(abs(uv - 0.5) > 0.495)) return 0.0;
    float w = px * (t0 + max(t, 0.0)) * DR_CAR_CELL / DR_CAR_W;                // texels a pixel
    float4 s = tex2Dlod(_PSXDeckCars, float4((uv + float2(col, row)) / _PSXDeckCarsOn.zy, 0.0, clamp(log2(max(w, 1e-3)), 0.0, _PSXDeckCarsOn.w)));
    // seen from nearer than it was drawn its outline is drawn sharp again
    float a = saturate((s.a - 0.5) * clamp(1.0 / max(w, 1e-3), 1.0, 5.0) + 0.5);
    return float4(s.rgb * (a / max(s.a, 0.02)), a);
}

// Is there a car in stall `id` of the row with this key, and which.
bool DrCarIn(DrDeck k, float id, float ck, float busy) { return abs(id) * DR_STALL_M < k.h.x - 6.8 && DrHash(float2(id + 57.0, ck)) < busy; }

// One row of stalls, nose to the line at zw, q the way into the module: its cars laid over what the ray has met so far. tMax the nearest solid thing.
void DrCarRow(DrDeck k, float3 p0, float3 d, float3 inv, float zw, float q, float ck, float busy, float px, float t0, float tMax, inout float4 lay, inout float3 at)
{
    float a = (zw + q * 0.05 - p0.z) * inv.z, b = (zw + q * 5.75 - p0.z) * inv.z, c = -p0.y * inv.y, e = (2.2 - p0.y) * inv.y;
    float ta = max(max(min(a, b), min(c, e)), 0.0), tb = min(min(max(a, b), max(c, e)), tMax + 2.6);
    if (tb <= ta) return;
    float s = d.x < 0.0 ? -1.0 : 1.0, id = floor((p0.x + d.x * ta) / DR_STALL_M + 0.5), n = min(abs(floor((p0.x + d.x * tb) / DR_STALL_M + 0.5) - id), 5.0);
    float2 eye = p0.xz - d.xz * t0;
    [loop] for (int i = 0; i < 6; i++)
    {
        if (i > n + 0.5 || lay.a > 0.99) return;
        float me = id + i * s;
        [branch] if (DrCarIn(k, me, ck, busy))
        {
            float h = DrHash(float2(me + 9.0, ck)), h2 = frac(h * 57.31), h3 = frac(h * 913.7), h4 = frac(h * 331.3);
            float3 mid = float3(me * DR_STALL_M + (h2 - 0.5) * 0.30, DR_CAR_Y, zw + q * (2.90 + (h3 - 0.5) * 0.35));
            float2 f = normalize(float2((h4 - 0.5) * 0.07, (h3 < 0.80 ? -q : q)));     // one in five backed in
            float2 to = normalize(eye - mid.xz + 1e-4);
            float side = dot(to, float2(f.y, -f.x)) < 0.0 ? -1.0 : 1.0;
            float g = acos(clamp(dot(to, f), -1.0, 1.0)) / 3.14159265 * (_PSXDeckCarsOn.z - 1.0), g0 = min(floor(g), _PSXDeckCarsOn.z - 2.0);
            float row = min(floor(frac(h * 71.9) * _PSXDeckCarsOn.y), _PSXDeckCarsOn.y - 1.0), mix_ = smoothstep(0.35, 0.65, g - g0), t = 0.0, t2, wide = DrCarWide(dot(to, float2(f.y, -f.x)), dot(to, f));
            float4 l = 0.0;
            [branch] if (mix_ < 0.999) l = DrCarPic(p0, d, mid, f, side, g0, row, wide, px, t0, t) * (1.0 - mix_);
            [branch] if (mix_ > 0.001) { l += DrCarPic(p0, d, mid, f, side, g0 + 1.0, row, wide, px, t0, t2) * mix_; t = mix_ > 0.5 ? t2 : t; }
            if (l.a > 0.003 && t > 0.02 && t < tMax)
            {
                if (lay.a < 0.5) at = p0 + d * t;
                lay += l * (1.0 - lay.a);
            }
        }
    }
}

// How dark the floor lies under a car: p on the floor.
float DrCarShade(DrDeck k, float3 p, float key, float busy)
{
    float m = floor((p.z + k.h.y) / k.mod), z = p.z + k.h.y - m * k.mod, e = z > k.mod * 0.5 ? 1.0 : 0.0, in0 = e > 0.5 ? k.mod - z : z, id = floor(p.x / DR_STALL_M + 0.5);
    float ck = key + m * 5.0 + e * 2.3;
    if (in0 > 5.9 || !DrCarIn(k, id, ck, busy)) return 1.0;
    float h = DrHash(float2(id + 9.0, ck)), x = abs(p.x - id * DR_STALL_M - (frac(h * 57.31) - 0.5) * 0.30), l = abs(in0 - 2.90 - (frac(h * 913.7) - 0.5) * 0.35);
    return 1.0 - 0.78 * smoothstep(1.18, 0.62, x) * smoothstep(2.75, 1.95, l);
}

// The eye's ray into storey `storey` from p0 (deck plan, y over that storey's floor) along d; px: a pixel's width per metre of way; t0: the
// way from the eye to p0; fine: 1 with the tees, 0 far out.
DrHit DrTrace(DrDeck k, sampler2D tex, float3 p0, float3 d, float storey, float px, float t0, float fine)
{
    float3 inv = 1.0 / float3(DrNz(d.x), DrNz(d.y), DrNz(d.z));
    DrHit r;
    r.glow = 0.0; r.sky = 0.0; r.car = 0.0; r.carAt = p0;
    float hc = k.hc;
    // out at the far side
    float tx = ((d.x > 0.0 ? k.h.x : -k.h.x) - p0.x) * inv.x, tz = ((d.z > 0.0 ? k.h.y : -k.h.y) - p0.z) * inv.z;
    float tOut = max(min(tx, tz), 0.0);
    float tY = (d.y > 0.0 ? hc - p0.y : -p0.y) * inv.y;
    tY = max(tY, 0.0);
    float t = min(tOut, tY);
    float kind = tOut < tY ? 3.0 : d.y > 0.0 ? 1.0 : 0.0;           // 0 floor, 1 ceiling, 3 the far side, 2 column, 5 tube, 6 upstand, 7 tee
    float3 n = kind < 0.5 ? float3(0, 1, 0) : kind < 1.5 ? float3(0, -1, 0) : tx < tz ? float3(d.x > 0.0 ? -1 : 1, 0, 0) : float3(0, 0, d.z > 0.0 ? -1 : 1);
    float id = 0.0, i2, row = 0.0; float3 n2; float tt;
    float s = d.z < 0.0 ? -1.0 : 1.0;
    float m0 = clamp(floor((p0.z + k.h.y) / k.mod), 0.0, k.nm - 1.0);
    float busy = lerp(0.72, 0.30, saturate(storey / max(k.levels - 1.0, 1.0))) * lerp(0.75, 1.1, frac(k.seed * 3.7));
    float key = storey * 7.0 + k.seed * 613.0;
    bool cars = _PSXDeckCarsOn.x > 0.5 && k.mod > 12.0;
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
        // the parked cars, nose to the lines: the nearer row first
        [branch] if (cars)
        {
            float qn = zn < zf ? 1.0 : -1.0, en = s > 0.0 ? 0.0 : 1.0;
            DrCarRow(k, p0, d, inv, zn, qn, key + m * 5.0 + en * 2.3, busy, px, t0, t, r.car, r.carAt);
            DrCarRow(k, p0, d, inv, zf, -qn, key + m * 5.0 + (1.0 - en) * 2.3, busy, px, t0, t, r.car, r.carAt);
        }
    }
    float3 p = p0 + d * t;
    r.p = p; r.n = n; r.t = t;
    float w = px * (t0 + t) / max(abs(dot(n, d)), 0.06);
    if (kind < 0.5)
    {
        r.alb = DrAlbFloor(k, tex, p, w, key, DR_STALL_M * 0.5);
        r.alb = lerp(r.alb, float3(0.52, 0.52, 0.49), DrStalls(k, p.xz, w) * 0.75);
        if (cars) r.alb *= DrCarShade(k, p, key, busy);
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
    else if (kind < 5.5) r.alb = float3(0.62, 0.62, 0.60);
    else r.alb = DrAlbWall(tex, p, n, w);
    if (kind != 5.0) r.glow = 0.0;
    return r;
}

#endif
