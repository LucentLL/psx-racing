#ifndef PSX_DECKPIECE_INCLUDED
#define PSX_DECKPIECE_INCLUDED
// What a deck's piece carries in its scale (PSXDeckPiece.shader has the words): x the tubes' light 0..1.5, y the day 0..0.65, z its place.
float3 DrPieceOwn(float3 scale)
{
    float3 v = ((scale - 1.0) * 100.0 * 263.0 - 8.0) / 255.0;
    if (scale.x < 1.00015) return float3(0.45, 0.10, 0.0);
    return saturate(v) * float3(1.5, 0.65, 1.0);
}

// Under a slab: the bake's light on the face it measured, less of it on the ones turned away.
float3 DrPieceLight(float3 own, float3 n, float3 sky, float3 sun, float tubes)
{
    bool housing = own.z > 0.25;
    float on = max(tubes, 0.80), up = housing ? lerp(1.0, 0.35, saturate(n.y)) : n.y > 0.0 ? lerp(0.72, 1.0, n.y) : lerp(0.72, 0.34, -n.y);
    return sky * (own.y * (n.y < -0.5 ? 0.62 : n.y > 0.5 ? 1.0 : 0.85)) + sun * (own.y * 0.05) + DR_TUBE_COL * (DR_TUBE_LIGHT * on * own.x * up);
}
#endif
