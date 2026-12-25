// (PC143 FALLBACK: this is PC142's file, unchanged but for its name, for the two shops of PC142's kit; the new one stands beside it)
// THE LAMPS OUTSIDE A ROOM'S DOOR (envpacks-1224): the sodium lamp over the door and one on a pole towards the street, as every shop had
// in 1999. No bake: the light of a lamp that looks straight down on level ground, worked out where the pixel's ground is, so the lot
// (PSX/Room, _Outside) and the ground of the street's picture behind it (PSX/RoomSky) are lit as one. A photocell holds them out by
// day (EnvRoom.cs pushes nothing then): the day's picture is the one without them.
#ifndef PSX_ROOM_OUT
#define PSX_ROOM_OUT
float4 _RoomOut0, _RoomOut1;   // the lamps: where (world), .w how strong
float4 _RoomOutCol;            // their colour at this hour, .w 1 = they burn
float4 _RoomOutGround;         // the lot's own colour, .w its height (world)
float3 RoomOutside(float3 p)
{
    if (_RoomOutCol.w < 0.5) return 0;
    float3 a = _RoomOut0.xyz - p, b = _RoomOut1.xyz - p;
    float da = max(dot(a, a), 0.25), db = max(dot(b, b), 0.25);
    // the cosine at the lamp and the one on the ground are the same: height over distance
    return (_RoomOut0.w * a.y * a.y / (da * da) + _RoomOut1.w * b.y * b.y / (db * db)) * _RoomOutCol.rgb;
}
#endif
