// WHAT LIES OUTSIDE A ROOM'S DOOR (envpacks-1224): the lot, the street behind it and the lamps on them, for PSX/RoomSky. The street is a
// picture taken from the kerb (EnvRoom.cs, StreetPic). Its ground is laid flat where it belongs: every line of sight that goes down meets
// the lot first, then the road and the yards across it, each at its own distance, so no edge stands where one ends and the other begins.
// The lamps need no bake: the light of a lamp that looks straight down, worked out where the pixel's ground is. A photocell holds them
// out by day (EnvRoom.cs pushes nothing then).
#ifndef PSX_ROOM_OUT
#define PSX_ROOM_OUT
float4 _RoomOut0;         // the lamp over the door (or on the lot): where (world), .w how strong
float4 _RoomOutCol;       // the lamps' colour at this hour, .w 1 = they burn
float4 _RoomOutGround;    // the lot's own colour, .w its height (world)
float4 _RoomStreetAt;     // where the street's picture was taken from, as it stands before this door (world x, z), and which way it looks
float4 _RoomStreetRow;    // the street lamps, from there: how far across, how far apart, how high, how strong

// the lamp over the door on level ground: the cosine at the lamp and the one on the ground are the same, height over distance
float RoomDoorLamp(float3 p)
{
    float3 a = _RoomOut0.xyz - p;
    float q = max(dot(a, a), 0.25);
    return _RoomOut0.w * a.y * a.y / (q * q);
}
// the row along the street, the two nearest lamps, on the ground (x along the street, z across it, from the picture's own place)
float RoomRowGround(float2 g)
{
    float x = (frac(g.x / _RoomStreetRow.y) - 0.5) * _RoomStreetRow.y, z = g.y - _RoomStreetRow.x, h2 = _RoomStreetRow.z * _RoomStreetRow.z;
    float x2 = abs(x) - _RoomStreetRow.y, a = x * x + z * z + h2, b = x2 * x2 + z * z + h2;
    return _RoomStreetRow.w * h2 * (1.0 / (a * a) + 1.0 / (b * b));
}
// ... and on the fronts behind it, which stand <back> metres past the lamps
float RoomRowFront(float x, float y, float back)
{
    x = (frac(x / _RoomStreetRow.y) - 0.5) * _RoomStreetRow.y;
    float up = max(_RoomStreetRow.z - y, 0.0), x2 = abs(x) - _RoomStreetRow.y, q = up * up + back * back, a = x * x + q, b = x2 * x2 + q;
    return _RoomStreetRow.w * back * up * (1.0 / (a * a) + 1.0 / (b * b));
}
#endif
