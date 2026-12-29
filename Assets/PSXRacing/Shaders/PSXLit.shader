// PSX-era surface shader: per-vertex lighting, vertex snapping to the
// low-res grid, affine texture mapping, and manual distance fog.
// Renders via the SRPDefaultUnlit pass so it works under URP.
//
// Global uniforms driven by PSXGlobals.cs:
//   _PSXLightDir, _PSXLightColor, _PSXAmbient,
//   _PSXFogColor, _PSXFogNear, _PSXFogFar, _PSXSnap,
//   _PSXWetness, _PSXNight (both 0 in any scene that never applied an hour)
// and by their own owners: the headlight table (CarLights), the lamp table
// (StreetLights) and the hour's sky (TimeOfDay.ApplySky).
//
// THE NIGHT PASS, 2026-09-21. The owner, on Need for Speed (2015): "I like how
// dark the night is, how much the skybox effects the color and mood of the
// world and cars, how street lights bathe the road." Three things were added
// here for it, and all three are exactly ZERO on a dry day (no lamp lit, no
// wetness, no night), so every daylight picture the owner signed off before
// is the same picture. That was checked in the compiled code (fxc), not
// assumed: the dry path is today's instruction sequence plus one select that
// only ever changes a zero-length normal (which used to be a NaN).
//
//   * STREET LAMPS, PER PIXEL (PSXLamps.cginc). A street light used to be an
//     additive 16 m disc laid on the road, which never lit the road - it lay
//     on top of it, lit the kerb and the wall behind it not at all, and at a
//     grazing angle read as a sticker. Now the lamp table is light that
//     multiplies the texture, like the headlights: a pool of sodium on the
//     tarmac, the kerb, the post's own foot and the car driving through it.
//   * WET SURFACES. NFS's night is always wet, and it is the wet that makes
//     the lamps "bathe" a road: the tarmac goes darker, mirrors the sky at a
//     grazing angle (the same sky the car paint reflects, PSXSkyReflect.cginc),
//     and every lamp and beam draws a streak down it. How wet is the
//     material's _Wet (which surfaces CAN be wet: roads, pavements, kerbs -
//     the builders set it) times the hour's _PSXWetness (rain, fog, snow, and
//     the licence that clear nights are damp: TimeOfDay). Only faces that
//     look UP take it, so a wall, a deck's soffit or a kerb's face stays dry
//     under the same material. The numbers are the WET_* #defines below.
//   * LIT WINDOWS on the city facades at night (_NightMask/_NightWin), one
//     texel mask per facade texture that says where the windows are.
//
// THE DAY PASS, 2026-09-21, the same day. The owner, with five daylight
// frames of Forza Horizon: improved lighting "during morning, day, and
// afternoon ... when headlights and street lights are not the major driving
// factors". PSXSunShadow.cginc says what was measured; what changed HERE:
//
//   * THE SUN IS SHADOWED, PER PIXEL. The vertex shader still works out the
//     lambert, but hands the sun and the ambient on SEPARATELY, so the pixel
//     can ask the shadow map how much of the sun reaches it. A road under a
//     deck, the far side of a tower, the ground under a car: lit by the sky
//     alone, which is why a shadow is blue. Under a tree the sun is dappled;
//     and where there is a ROOF overhead - a tunnel, an underpass - a second
//     map takes most of the sky's light away too (PSXSkyOpen).
//   * THE CLAMP AT 1 IS A SHOULDER. `saturate(ambient + sun)` in the vertex
//     shader made every face within 66 degrees of a noon sun the same flat
//     1.0 and threw the sun's colour away with the overshoot. Now the light
//     is untouched up to WORLD_TOE and rolls off above it toward
//     WORLD_TOE + WORLD_SPAN: a wall square-on to the sun is brighter than
//     the road beside it, and a low sun is still gold where it lands.
//   * THE HAZE GLOWS TOWARD THE SUN (PSXFogTowardSun).
//
// All three hang off globals only TimeOfDay.Apply sets (_PSXSunModel,
// _PSXShadowParams, _PSXFogSun). A scene that never applied an hour - every
// interior - reads zeros, takes the old clamp IN THE VERTEX SHADER exactly as
// before, and draws the picture it always drew. At night the sun and ambient
// together are under 0.1, far below the toe, and the shadows are off: the
// night the owner signed off is untouched.
//
// THE COLOUR PASS, 2026-09-29 (C2-C4; PSXTone.cginc says it in full). The
// owner: noon "blinding and washed out", headlights that "completely wash out
// anything in front of the car". The shoulder above rolled off the LIGHT and
// nothing rolled off the radiance, so a light surface in a bright light - the
// concrete deck at noon, snow, the deck in the beam - clipped at 1.0 and the
// grade laid it on its cream ceiling as one flat code. Now, once an hour is
// applied (_PSXToneOn):
//   * every light this surface receives is multiplied by the hour's EXPOSURE
//     (0.68 at a clear noon, 1 at every hour that never passed the old
//     shoulder), and the shoulder is skipped;
//   * the lit radiance - the wet road's reflection included - goes through
//     THE ONE CURVE (Khronos PBR Neutral, its shoulder only: identity under
//     0.76) before the fog;
//   * the fog and the sky in the wet road are the sky's, never exposed (C3),
//     and the fog is rolled off exactly as the sky's horizon band is (the
//     shoulder per channel, PSXFogTone), so land and sky still meet in one
//     paint; the lit windows, which are light sources, go on top of it all;
//   * the ALPHA is the emitter mask: 0 for a lit surface, the share of the
//     pixel that is a lamp's streak on a wet road, a lit window, or an
//     emissive sign at night - so PSX/Blit's halation and PSX/Lens's dirt
//     glow round lamps and never round a lit deck.
// With no hour applied - every interior - _PSXToneOn is 0 and all of it is an
// exact no-op: the picture the interiors always had.
Shader "PSX/Lit"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        [HideInInspector] _MainTexRaw ("16-bit texel decode (set at runtime by PSXTexDecode.cs)", Float) = 0
        // THE HD TIER (TextureHD, the PC build): the PBR set's other maps, put
        // in at runtime with the PSX_HD keyword, never saved in a material.
        [HideInInspector] _HDNormal ("HD normal", 2D) = "bump" {}
        [HideInInspector] _HDRough ("HD roughness", 2D) = "white" {}
        [HideInInspector] _HDAO ("HD ambient occlusion", 2D) = "white" {}
        // THE ROAD BASE (TextureHD road path, Charlotte texture batch 01): a
        // carriageway drawn as the HD base surface along/across its ribbon
        // with the lane paint from a mask over it - set at runtime, never saved.
        [HideInInspector] _RoadBaseOn ("Road base on", Float) = 0
        // (night5) NIGHT 4's cap reads the surface's MEAN colour: measured once a material on the GPU
        // (StreetLights.Night4 N4Mean*: the city's textures have no mips), w 1 when known; runtime only
        [HideInInspector] _PSXN4Mean ("NIGHT 4 mean of _MainTex", Vector) = (0,0,0,0)
        [HideInInspector] _PSXN4MeanRB ("NIGHT 4 mean of _RoadBaseTex", Vector) = (0,0,0,0)
        [HideInInspector] _PSXN4MeanG ("NIGHT 4 mean of _GutterTex", Vector) = (0,0,0,0)
        [HideInInspector] _RoadBaseTex ("Road base colour", 2D) = "grey" {}
        [HideInInspector] _RoadPaint ("Road paint mask (R white, G yellow, B rumble/2)", 2D) = "black" {}
        [HideInInspector] _RoadBaseRepeat ("Base tiles per uv (x across, y along), z mask on", Vector) = (1,1,0,0)
        // Vector, not Color: a Color property is gamma-converted on the way
        // in (first frames, 08:31: the yellow came out orange); these are linear
        [HideInInspector] _RoadPaintW ("Paint white (linear)", Vector) = (0.578,0.578,0.552,1)
        [HideInInspector] _RoadPaintY ("Paint yellow (linear)", Vector) = (0.552,0.352,0.021,1)
        // ROUND 2: the gutter pan on a curbed street's road base, and the facade
        // atlas's column 7 parts (TextureHD; runtime only, never saved)
        [HideInInspector] _RoadGutter ("Gutter: x on, y road width m", Vector) = (0,0,0,0)
        [HideInInspector] _GutterTex ("Gutter pan colour", 2D) = "grey" {}
        [HideInInspector] _GutterNrm ("Gutter pan normal", 2D) = "bump" {}
        // THE ROAD SURFACE (asphalt-1221, PSXAsphalt.cginc): this road's lanes and what it is laid in (AsphaltLook; runtime only)
        [HideInInspector] _RoadLane ("Road: left shoulder m, lane m, lanes, kind", Vector) = (0,0,0,0)
        [HideInInspector] _RoadLane2 ("Road: width m, metres a v, turn lane, seed", Vector) = (0,12.192,-1,0)
        [HideInInspector] _FacadePartsOn ("Facade column 7 parts on", Float) = 0
        [HideInInspector] _FacadeParts ("Facade column 7 parts colour", 2D) = "grey" {}
        // ROUND 3: the facade atlas's other columns in HD, one array slice a column
        [HideInInspector] _FacadeHDArr ("Facade HD columns on", Float) = 0
        // (srpbatch 12-22: NAMED, not arrays. Measured: with the SRP batcher on a float array of a material reads 0 or leftover
        // memory, so brick buildings changed to a glass look; and a copied material loses its arrays, batcher or not)
        [HideInInspector] _FacadeHDOn0 ("Facade columns 0-3: slice + 1", Vector) = (0,0,0,0)
        [HideInInspector] _FacadeHDOn1 ("Facade columns 4-7: slice + 1", Vector) = (0,0,0,0)
        [HideInInspector] _FacadeHDOn2 ("Facade columns 8-11: slice + 1", Vector) = (0,0,0,0)
        [HideInInspector] _FacadeHDOn3 ("Facade columns 12-15: slice + 1", Vector) = (0,0,0,0)
        [HideInInspector] _PSXN4FacMean0 ("Night 4: facade column 0 mean", Vector) = (0,0,0,0)
        [HideInInspector] _PSXN4FacMean1 ("Night 4: facade column 1 mean", Vector) = (0,0,0,0)
        [HideInInspector] _PSXN4FacMean2 ("Night 4: facade column 2 mean", Vector) = (0,0,0,0)
        [HideInInspector] _PSXN4FacMean3 ("Night 4: facade column 3 mean", Vector) = (0,0,0,0)
        [HideInInspector] _PSXN4FacMean4 ("Night 4: facade column 4 mean", Vector) = (0,0,0,0)
        [HideInInspector] _PSXN4FacMean5 ("Night 4: facade column 5 mean", Vector) = (0,0,0,0)
        [HideInInspector] _PSXN4FacMean6 ("Night 4: facade column 6 mean", Vector) = (0,0,0,0)
        [HideInInspector] _PSXN4FacMean7 ("Night 4: facade column 7 mean", Vector) = (0,0,0,0)
        [HideInInspector] _PSXN4FacMean8 ("Night 4: facade column 8 mean", Vector) = (0,0,0,0)
        [HideInInspector] _PSXN4FacMean9 ("Night 4: facade column 9 mean", Vector) = (0,0,0,0)
        [HideInInspector] _PSXN4FacMean10 ("Night 4: facade column 10 mean", Vector) = (0,0,0,0)
        [HideInInspector] _PSXN4FacMean11 ("Night 4: facade column 11 mean", Vector) = (0,0,0,0)
        [HideInInspector] _PSXN4FacMean12 ("Night 4: facade column 12 mean", Vector) = (0,0,0,0)
        [HideInInspector] _PSXN4FacMean13 ("Night 4: facade column 13 mean", Vector) = (0,0,0,0)
        [HideInInspector] _PSXN4FacMean14 ("Night 4: facade column 14 mean", Vector) = (0,0,0,0)
        [HideInInspector] _PSXN4FacMean15 ("Night 4: facade column 15 mean", Vector) = (0,0,0,0)
        [HideInInspector] _FacadeHDCol ("Facade HD colour (array)", 2DArray) = "" {}
        [HideInInspector] _FacadeHDNrm ("Facade HD normal (array)", 2DArray) = "" {}
        [HideInInspector] _FacadeHDMask ("Facade HD rough/ao/glass (array)", 2DArray) = "" {}
        // THE TERRAIN DETAIL amounts per channel of the detail sheet (R grass,
        // G dirt, B rock, A snow): stamped at runtime from the main texture by
        // TerrainDetail.cs, never saved. The sheet and its switch are globals
        // (_PSXDetailTex, _PSXDetailParams) and deliberately NOT named here.
        [HideInInspector] _PSXDetailMask ("Terrain detail (set at runtime by TerrainDetail.cs)", Vector) = (0,0,0,0)
        _Color ("Tint", Color) = (1,1,1,1)
        _Cutoff ("Alpha Cutoff", Range(0,1)) = 0
        // MeshForest's dithered LOD hand-over (PSX_LODFADE): x..y fade in,
        // z..w fade out, metres from the camera; 0 = no fade that side.
        [HideInInspector] _PSXLodFade ("LOD fade", Vector) = (0,0,0,0)
        // x > 0: the draw limit THINS the plants out instead of ending them on
        // a ring - each instance leaves at its own distance, down to x of it
        [HideInInspector] _PSXLodThin ("LOD thin", Vector) = (0,0,0,0)
        // A FAR impostor GROWS with distance (x from, y to, z the factor): a
        // narrow tree card under a pixel wide vanishes in its own alpha test,
        // and the far slopes read bare (owner 2026-11-09)
        [HideInInspector] _PSXFarGrow ("Far grow", Vector) = (0,0,1,0)
        // ... about this point of the card (object space): the tree's FOOT, where
        // the card's own origin is the mesh's (TREE MATCH: a far card shares its
        // mesh's origin, so both draw the same per-tree colour). 0 = the origin.
        [HideInInspector] _PSXGrowFoot ("Grow foot", Vector) = (0,0,0,0)
        // (leaflight) the crown's frame (MeshForest sets it on its draw copies): xyz the plant's foot in object space, w its height per unit of the matrix scale; w 0 = the origin and LEAF_H_M
        [HideInInspector] _PSXCrownFrame ("Crown frame", Vector) = (0,0,0,0)
        // (leaflight round 2) the crown's shape from the species' leaf bounds, shares of its height: x centre, y half width, z half height
        [HideInInspector] _PSXCrownBox ("Crown box", Vector) = (0,0,0,0)
        // x > 0: a tree's far card, lit as its crown (the vertex light's normal is
        // x times the direction to the eye from the tree, plus y straight up);
        // z = n > 0 (PSX_LODFADE): the card turns to the eye, its sheet n views in a row
        [HideInInspector] _PSXCrownCard ("Crown card", Vector) = (0,0,0,0)
        // The mountain forest's leaves (MeshForest): saturation and brightness
        // of the texel before the light - 1, 1 everywhere else.
        [HideInInspector] _LeafVivid ("Leaf vivid", Vector) = (1,1,0,0)
        // w > 0: the leaf texel RECOLOURED toward this colour by its own
        // luminance (a green-only scan's autumn: the tulip poplar's yellow)
        [HideInInspector] _LeafTarget ("Leaf target", Color) = (1,1,1,1)
        // (foliage-look 12-17, Scripts/FoliageLook.cs stamps MeshForest's draw copies) x the mean luminance of the
        // sheet's LEAF texels, y the kind (0 a broadleaf, 1 a conifer), w 1 = stamped
        [HideInInspector] _LeafMean ("Leaf mean", Vector) = (0,0,0,0)
        // (foliage-look) rgb the species' leaf colour this dress (linear), w 1 = a leaf that turns in fall
        [HideInInspector] _LeafHue ("Leaf hue", Vector) = (0,0,0,0)
        // a > 0 (PSX_LODFADE, the canopy in fall): that share of the trees,
        // each by its own number, turns to this colour at the texel's own
        // luminance - the tulip tree's clear yellow on the broad crowns
        [HideInInspector] _LeafTulip ("Leaf tulip", Color) = (0,0,0,0)
        // FALL 2 (the fallcolour round): x 1 = a fall leaf the season's phase moves (_PSXFallPhase)
        [HideInInspector] _LeafFall ("Leaf fall", Vector) = (0,0,0,0)
        // (trees 12-01) x > 0: snow on what faces the sky (the conifer models' snow dress): x load, y..z facing band, w albedo
        [HideInInspector] _LeafSnow ("Leaf snow", Vector) = (0,0,0,0)
        // (trees 12-01b) x > 0: a conifer's own cone shade (its needles)
        [HideInInspector] _NeedleShade ("Needle shade", Vector) = (0,0,0,0)
        // FALL 2 leaves on a stage's road: x 1 on, y the road's width (m), z its texture's metres along a v unit
        [HideInInspector] _RoadLeaves ("Road leaves", Vector) = (0,0,0,0)
        // A SECOND GROUND LAYER (PSX_GROUNDBLEND, the mountain stages on PC):
        // _BlendTex in world-space patches over the main texture.
        // _BlendParams: x its repeats a metre, y the patches' size (m), z cover 0..1
        [HideInInspector] _BlendTex ("Blend layer", 2D) = "white" {}
        [HideInInspector] _BlendParams ("Blend params", Vector) = (0.25, 14, 0.45, 0)
        // the second layer's own tint over _Color (FALL 2's leaf patches; white = as before)
        [HideInInspector] _BlendTint ("Blend tint", Color) = (1,1,1,1)
        // THE ROAD CUT'S ROCK (PSX_ROCKFACE, the mountain stages on PC): a
        // photoscanned cliff projected in world space on the face's own plane
        // at two scales, stained, streaked, mossed on what faces up, with its
        // normal map lighting the sun per pixel. _RockParams: x 1 / fine repeat
        // (m), y 1 / coarse repeat (m), z normal strength, w moss amount.
        [HideInInspector] _RockTex ("Rock albedo", 2D) = "grey" {}
        [HideInInspector] _RockNrm ("Rock normal", 2D) = "bump" {}
        [HideInInspector] _RockParams ("Rock params", Vector) = (0.14, 0.045, 1.0, 1.0)
        // (tunnel2) 1: a THIRD projection on the ground plane for what faces up or down (a bore's crown, a
        // stone's top): the two side planes alone stretch the scan to streaks there. 0 (default): as before.
        [HideInInspector] _RockTop ("Rock top plane", Float) = 0
        [HideInInspector] _RockTile ("Its texture is a tile (RockTile.cs)", Float) = 0
        [HideInInspector] _RockShade ("The cuts' second light, vertex colour gba (RockShade.cs)", Float) = 0
        [HideInInspector] _SkyShareOff ("Its baked share of the sky is not used (GroundSky.cs)", Float) = 0
        // (tunnel2b, PSX_ROADSIDEUV2) > 0: the main texture (and the second ground layer) sampled on the world plane
        // the surface faces, at this many repeats a metre; the top plane is exactly a stage ground mesh's own uv, so
        // flat ground is unchanged and a steep face is no longer the top plane's streak. 0 (default): the mesh uv.
        [HideInInspector] _GroundTri ("Ground triplanar (1/tile)", Float) = 0
        // (snow 12-21, SnowHD.cs) > 0: the main texture's uv is the WORLD ground plane at this many repeats a metre
        // (the pack's snow at its real 2 m tile on every snowy ground, whatever the mesh's own uv); 0 (default): the mesh uv.
        [HideInInspector] _SnowWorld ("Snow world uv (1/tile)", Float) = 0
        // (grass 5.6, CityLawnSet.Low / StageGrass) A LAWN SEEN ALONG ITS BLADES: x strength (0 default: off), y / z the
        // sine of the angle the eye meets the ground at where it starts / is whole, w the share of the photograph's patches kept.
        [HideInInspector] _LawnGraze ("Lawn at a shallow angle", Vector) = (0,0,0,0)
        // the lawn's sheet: x its repeats a metre (3.25 m a repeat), y its texels a repeat, z the blades' contrast seen low
        [HideInInspector] _LawnSheet ("Lawn sheet", Vector) = (0.3076923, 4096, 0.9, 0)
        // (grass 12-22, LawnBlades.cs) the lawn's photograph without its dark patches: x on (its share), y the size over which it is evened (m), z how dark a gap between blades may stay, w the soft change of tone over the field
        [HideInInspector] _LawnEven ("Lawn evened", Vector) = (0,0,0,0)
        // x the share of the lawns gone dormant (straw), y fallen leaves (cover), z thin worn turf (share), w clover (share)
        // rgb the verge grass's colour, w the strip's width (m; 0 = not a shoulder): the grass that creeps in over a mountain road's shoulder
        [HideInInspector] _LawnFringe ("Grass on the shoulder", Vector) = (0,0,0,0)
        [HideInInspector] _LawnKind ("Lawn: dormant, leaves, worn, clover", Vector) = (0,0,0,0)
        // (bldgmtn 12-23) a mountain town's lawn carries its own edge in UV2.y (0 inside, 0.5 the edge, 1 outside): x on, y the metres from 0 to 1, z the fallen leaves that gather along the edge
        [HideInInspector] _LawnRim ("Town lawn's edge", Vector) = (0,0,0,0)
        // (fleet 5.6, SnowWindrow.cs) 1 on the ploughed bank alone: the snow on the mesh's own uv (metres over its surface
        // from the road side, metres along) and the grit and spray on its road side
        [HideInInspector] _SnowBank ("Ploughed bank", Float) = 0
        // (snowcar2-1222, SnowHD) what shows through where a snowy face is too steep to hold snow: the stage's bare winter
        // ground, and its repeats a metre (0: nothing shows through)
        [HideInInspector] _SnowEarth ("Ground under the snow", 2D) = "black" {}
        [HideInInspector] _SnowEarthS ("Its repeats a metre", Float) = 0
        // (ground-1224, WoodFloor.cs) the floor of a city wood: x on (the mesh's vertex alpha is the field: metres inside the wood), z / w
        // patchy snow lies on it (PatchySnow's size and share). It is the one thing here that is blended: One Zero (nothing blended) is
        // every other material's.
        [HideInInspector] _WoodFloor ("A city wood's floor", Vector) = (0,0,0,0)
        [HideInInspector] _BlSrc ("Blend: source", Float) = 1
        [HideInInspector] _BlDst ("Blend: what is there", Float) = 0
        [HideInInspector] _BlSrcA ("Blend: source alpha", Float) = 1
        [HideInInspector] _BlDstA ("Blend: the alpha there", Float) = 0
        _Emission ("Emission", Range(0,1)) = 0
        // 1 = full PS1 affine texture warping, 0 = perspective correct.
        //
        // DEFAULTS TO ZERO, on the owner's instruction: "textures stretch and
        // transform depending on the camera angle. this should not happen in
        // any part of the game." The warp is only ever right on small
        // triangles, and almost nothing in this game is made of small
        // triangles â€” a door leaf, a wall, a road ribbon and a building facade
        // are all one or two quads each, and on those it reads as a bug rather
        // than as a PlayStation. The look survives without it: the vertex
        // snapping below and the low-resolution framebuffer are what actually
        // carry it.
        //
        // The property stays so a specific mesh can opt back IN deliberately,
        // but nothing does today and nothing should without a reason.
        _Affine ("Affine Warping", Range(0,1)) = 0
        // 2 = Back (every material that never set it), 0 = Off.
        //
        // OFF FOR TREES, on the owner's word: "All trees need the x-pattern to
        // simulate 3D. Some trees are still 2 dimensions and flat." Every
        // tree the builders plant is two crossed quads, and under Cull Back a
        // crossed pair drawn one side only is an X from a quarter of the
        // compass, a single flat card from half of it, and NOTHING from the
        // last quarter â€” the reported bug exactly. Drawing both faces costs no
        // geometry, where emitting a mirrored twin of every quad would double
        // sixty thousand trees' worth of forest mesh against a build that is
        // already 86 MB of GitHub's 100.
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
        // How wet this surface CAN get (the NIGHT PASS in the header): 1 for
        // a road, less for a pavement or a kerb, 0 for everything else, which
        // is every material that never set it. The hour's wetness is the
        // global _PSXWetness and is deliberately NOT a property here: a
        // global named in a Properties block reads the material's 0 instead.
        // MakeMat writes this on every build, so a stale value on disk is
        // reset rather than kept.
        _Wet ("Wet", Range(0,1)) = 0
        // Lit windows at night: a mask sharing the facade's UVs (R = window,
        // G = a random id per window, B = shopfront, A = window) and a switch.
        // "black" and 0 by default, so a material that never set them draws
        // no windows and never samples the mask.
        _NightMask ("Night windows", 2D) = "black" {}
        _NightWin ("Night windows on", Float) = 0
        // LIT SIGN FACES (WP-23, Charlotte's billboards and pole signs): with
        // _NightWin on, the mask's cover makes the texel glow in ITS OWN
        // colours after dark (a floodlit or lit-from-inside face), not in a
        // window's flat warm or cool. 0 everywhere else: a facade is unchanged.
        _NightFace ("Night: lit sign faces (fraction: the share by day)", Float) = 0
        // LIT GUIDE SIGNS (signs round 2): the freeway guide signs' overhead
        // panels, lit from below by the 1990s mercury-vapour luminaires on
        // their catwalks. Each vertex carries its share of the light in UV2.x
        // (CitySigns), so a face is brighter toward its lamps; the glow is the
        // texel in the lamps' colour (_NightTint, mercury white-green). 0 on
        // every other material: nothing below is read.
        [HideInInspector] _NightVtx ("Night: lit by its vertices (guide signs)", Float) = 0
        [HideInInspector] _NightTint ("Night: the sign lamps' colour", Color) = (1,1,1,1)
        // THE SWASH (2026-09-26, the Tidewater pass): 1 on a beach's sand,
        // whose _ShoreY is the sea's height. 0 everywhere else, and then
        // nothing below is read.
        _Shore ("Shore swash", Float) = 0
        _ShoreY ("Sea level", Float) = 0
        // THE FAR SKYLINE (Uptown B4, CitySkyline): 0 on every material but
        // the skyline's two copies, where it is the haze's e-folding distance
        // in metres - see the switch in vert.
        [HideInInspector] _Skyline ("Skyline haze (m)", Float) = 0
        // ...and which of its three draws this copy is (THE SKYLINE'S OWN
        // DEPTH, in vert): 0 everywhere else. The render state below is the
        // three draws' too; every other material keeps On / LEqual / RGBA.
        [HideInInspector] _SkylinePass ("Skyline pass", Float) = 0
        [HideInInspector] _HouseTint ("House siding colour from the vertex colour (CityMeshes.HouseWalls)", Float) = 0
        [HideInInspector] _SkyZWrite ("Skyline ZWrite", Float) = 1
        [HideInInspector] _SkyZTest ("Skyline ZTest", Float) = 4
        [HideInInspector] _SkyColorMask ("Skyline ColorMask", Float) = 15
        // THE FAR LAND (CityFarLand, 2026-10-24): 1 on the far ground's
        // skyline copies only - drawn where the streamed world cannot reach
        // (past the squeeze's start), never over it. 0 everywhere else.
        [HideInInspector] _SkyFarLand ("Far land", Float) = 0
        // THE STAGE HORIZON's corridor stand-in (the builder's BuildStageHorizon,
        // PSXRacingBuilder.Horizon): the far grid's coarse cells over the road
        // corridor, drawn only past this many metres - where the near ground
        // that owns the corridor is at its draw limit. 0 = off.
        [HideInInspector] _NearCut ("Near cut (m)", Float) = 0
        // 1 = the LAND a stage draws to its horizon (the far ring, the horizon
        // tiers, the stand-ins): it never takes the detail's dissolve below.
        [HideInInspector] _Horizon ("Horizon land", Float) = 0
        // THE LAND AT DISTANCE (owner 2026-11-09: the Meadow and Forest packs
        // first, "especially for distant mountain terrain"). Up close the land
        // is the pack's forest floor, the near ground's own; from far away a
        // mountainside is its CANOPY, so past _HorizonFade.x metres it turns,
        // by .y, into _HorizonCanopy (the dress's forest seen from above: rgb,
        // a = how much) shaped by the Meadow pack's background-hill map laid
        // top-down and mirrored (_HorizonMacro; .z = tiles per metre, .w = the
        // map's mean luminance, so the canopy colour is the mean).
        [HideInInspector] [NoScaleOffset] _HorizonMacro ("Horizon macro", 2D) = "gray" {}
        [HideInInspector] _HorizonCanopy ("Horizon canopy", Color) = (0,0,0,0)
        [HideInInspector] _HorizonFade ("Horizon fade", Vector) = (300, 1800, 0.000167, 0.34)
        // THE FAR CANOPY (PSXRacingBuilder.Horizon, linncove 2026-11-16): the
        // land past the forest as crowns in the dress's palette, and the ridges'
        // crown fringe cards. 0 = off (every material that never set it).
        [HideInInspector] _HorizonCrowns ("Far canopy", Float) = 0
        [HideInInspector] _HorizonFringe ("Ridge fringe card", Float) = 0
        // (foliage-look 12-17) 1 = the far mountains' crown shells (Scripts/FarCrowns.cs): the land's own mesh, lifted
        // by the vertex colour's alpha x FOL_SHELL_TOP, cut to the crowns that stand that high
        [HideInInspector] _HorizonShell ("Far crown shells", Float) = 0
        [HideInInspector] _CanopyP0 ("Canopy 0", Color) = (0.2, 0.2, 0.1, 1)
        [HideInInspector] _CanopyP1 ("Canopy 1", Color) = (0.2, 0.2, 0.1, 1)
        [HideInInspector] _CanopyP2 ("Canopy 2", Color) = (0.2, 0.2, 0.1, 1)
        [HideInInspector] _CanopyP3 ("Canopy 3", Color) = (0.2, 0.2, 0.1, 1)
        [HideInInspector] _CanopyP4 ("Canopy 4", Color) = (0.2, 0.2, 0.1, 1)
        [HideInInspector] _CanopyConifer ("Canopy conifer", Color) = (0.03, 0.05, 0.03, 1)
        [HideInInspector] _CanopyGap ("Canopy gap", Color) = (0.02, 0.02, 0.015, 1)
        [HideInInspector] _CanopySpruce ("Canopy spruce band", Vector) = (99999, 100000, 0.1, 0.1)
        // CITY POP-IN (city-popin, 2026-10-28; CityTileFade.cs): how this draw
        // takes part in Charlotte's tile fade. 0 on every material (the other
        // venues never read the table); set per renderer by a
        // number of its own on the tiles (MeshRenderer.SetShaderUserValue:
        // PSXRendererBits.cginc; no property block, the SRP batcher keeps
        // them), and here on their own copies by the far buildings
        // (CityProxies) and the skyline: 1 a tile's object
        // fading in, 2 a far-building proxy, 3 a tile's tree-frame object,
        // 4 a tile's buildings, 5 a skyline copy.
        [HideInInspector] _TileFade ("Tile fade mode", Float) = 0
        // THE FOREST'S CROWN CARDS (the PC forest, 2026-11-03): 1 on the crown
        // material only. A crown is a level card, so from a grazing angle it
        // is a sliver floating over the trees; it dithers out below ~25 degrees.
        [HideInInspector] _CrownFade ("Crown fade", Float) = 0
        // CITY FLICKER (city-popin): a polygon offset toward the eye - 0 on
        // every material but the city's median barriers' copy (CityWorld),
        // which wins the line where its foot meets the road instead of
        // trading pixels with it along the whole barrier
        [HideInInspector] _ZOffF ("Depth offset factor", Float) = 0
        [HideInInspector] _ZOffU ("Depth offset units", Float) = 0
        // ...and the far ROADS' lead in its own depth (metres nearer in draw
        // 1): a ribbon on the far land wins over the coarse land round it
        [HideInInspector] _SkyLeadM ("Far land lead (m)", Float) = 0
        // (srpbatch-1221) NUMBERS SCRIPTS SET ON A MATERIAL, named here so they live in its own buffer (below). Unnamed, one
        // material's value would be read by every draw batched after it.
        //   the far land's colours (CityFar.FarMaterial; THE FAR LAND'S LOOK): Vectors, already LINEAR (a Color is converted)
        [HideInInspector] _FarGround ("Far land: grass", Vector) = (0,0,0,0)
        [HideInInspector] _FarBroad ("Far land: broadleaf", Vector) = (0,0,0,0)
        [HideInInspector] _FarPine ("Far land: pine", Vector) = (0,0,0,0)
        [HideInInspector] _FarRoad ("Far land: roads", Vector) = (0,0,0,0)
        [HideInInspector] _FarRoof ("Far land: roofs", Vector) = (0,0,0,0)
        [HideInInspector] _FarWater ("Far land: water", Vector) = (0,0,0,0)
        [HideInInspector] _FarBump ("Far land: crowns", Vector) = (0,0,0,0)
        //   1: lit from the lamp table, not the lamp field (the grey noise walls, CityWorld.NoiseWallMat)
        [HideInInspector] _LampFieldOff ("Lamp field off", Float) = 0
        //   the prop atlas's mipped copy (StreetLights.N4MeansBatch; read only where _PSXN4Mean.w is 2)
        [HideInInspector] [NoScaleOffset] _PSXN4AtlasMip ("NIGHT 4 prop atlas, mipped", 2D) = "black" {}
        // THE PROP ATLAS (Charlotte WP-07, PSX_ATLAS_RECT): one texture for a
        // whole city house, whose pack materials TILE (UVs well past 0..1).
        // Each vertex carries the texel rect of its own texture's cell in the
        // vertex COLOUR (r, g = the cell's corner, b = its side - 1, in texels
        // of a _AtlasPx sheet) and the pixel wraps its UV inside that cell
        // with frac(). Point-sampled with no mips, so a wrap is exact. Only
        // the city prop variants set the keyword; every other material is
        // the variant it always was.
        _AtlasPx ("Atlas side (px)", Float) = 256
        // THE ROADSIDE FURNITURE (Charlotte WP-15, PSX_FURNITURE): the prop
        // atlas above, plus WIRES. A wire vertex sits ON the wire's line and
        // carries (side, half width) in TEXCOORD1 and the wire's direction in
        // its normal; the vertex shader stands the ribbon across the line,
        // square to the eye, never thinner than WIRE_MIN_PX framebuffer
        // pixels (a thinner one breaks into dashes that crawl as the camera
        // moves), and fades it into the fog from WIRE_FADE_NEAR metres out,
        // gone by WIRE_GONE. Every other vertex has TEXCOORD1 = 0 and is the
        // atlas variant's own.
    }
    // ==== THE MATERIAL'S OWN BUFFER (SRP batcher; tools/srpbatch.py checks and writes it) ====
    // Every number of the Properties list the code reads, here and nowhere else, one block for every pass: then
    // Unity keeps it on the GPU and a draw with another material costs next to nothing. A new property goes HERE,
    // never beside the code that reads it (py tools/srpbatch.py finds a stray one; --fix moves it). No #if round it.
    CGINCLUDE
    #define PSX_BLOCK_MAINTEXRAW 1   // PSXTexDecode.cginc declares it for a shader with no block
    #define PSX_BLOCK_WETCULL 1   // PSXWetSSR.cginc declares it for a shader with no block
    #define PSX_BLOCK_ROADLANE 1   // PSXAsphalt.cginc declares it for a shader with no block
    #define PSX_BLOCK_ROADLANE2 1   // PSXAsphalt.cginc declares it for a shader with no block
    #define PSX_BLOCK_ROADPAINT_TEXELSIZE 1   // PSXAsphalt.cginc declares it for a shader with no block
    CBUFFER_START(UnityPerMaterial)
        float _RoadBaseOn;
        float4 _RoadBaseRepeat, _RoadPaintW, _RoadPaintY;
        float4 _RoadGutter;
        float _FacadePartsOn;
        float _FacadeHDArr;
        float4 _FacadeHDOn0, _FacadeHDOn1, _FacadeHDOn2, _FacadeHDOn3;   // (column c: vector c / 4, part c % 4)
        float4 _MainTex_ST;
        float4 _MainTex_TexelSize;   // (night5: the surface mean's mip, NIGHT 4's cap)
        float4 _PSXN4Mean, _PSXN4MeanRB, _PSXN4MeanG;   // (night5: the measured means, w 1 when known)
        // (NIGHT 4 round 3: each facade column's mean, w 1 when known; StreetLights.N4MeansBatch)
        float4 _PSXN4FacMean0, _PSXN4FacMean1, _PSXN4FacMean2, _PSXN4FacMean3, _PSXN4FacMean4, _PSXN4FacMean5, _PSXN4FacMean6, _PSXN4FacMean7;
        float4 _PSXN4FacMean8, _PSXN4FacMean9, _PSXN4FacMean10, _PSXN4FacMean11, _PSXN4FacMean12, _PSXN4FacMean13, _PSXN4FacMean14, _PSXN4FacMean15;
        fixed4 _Color;
        float _Cutoff;
        float4 _PSXLodFade;
        float4 _PSXLodThin;
        float4 _PSXFarGrow;
        float4 _PSXGrowFoot;
        float4 _PSXCrownFrame;
        float4 _PSXCrownBox;
        float4 _PSXCrownCard;
        float4 _LeafVivid;
        float4 _LeafTarget;
        float4 _LeafTulip;
        float4 _LeafFall;
        float4 _LeafSnow;
        float4 _NeedleShade;   // (trees 12-01b) x > 0: a conifer's needles shade their own cone (the strength)
        float4 _RoadLeaves;
        float4 _BlendParams;
        float4 _BlendTint;
        float4 _RockParams;
        float _RockTop;
        float _GroundTri;
        float _SnowWorld;
        float _Emission;
        float _Affine;
        float _Cull;
        float _Wet;
        float _NightWin;
        float _NightFace;
        float _NightVtx;            // signs round 2: lit guide signs (UV2.x the light's share)
        fixed4 _NightTint;
        float _Shore;
        float _ShoreY;
        float _AtlasPx;
        float _Skyline;
        float _SkylinePass;
        float _HouseTint;   // HOUSE WALLS: x2 the vertex colour on the siding's light (0 = off)
        float _SkyFarLand;
        float _NearCut;
        float _Horizon;
        fixed4 _HorizonCanopy;
        float4 _HorizonFade;
        float _HorizonCrowns;       // 1 = this land wears the crown field (the far canopy)
        float _HorizonFringe;       // 1 = a ridge's crown fringe card: its own alpha, faded in by _HorizonFade.xy
        fixed4 _CanopyP0, _CanopyP1, _CanopyP2, _CanopyP3, _CanopyP4;   // the dress's broadleaf crowns, linear albedo
        fixed4 _CanopyConifer, _CanopyGap;
        float4 _CanopySpruce;       // the conifers' share: x world y where it starts rising, y where it is whole, z share below, w above
        float4 _LeafMean, _LeafHue;
        float _HorizonShell;
        float _TileFade;
        float _CrownFade;
        float _SkyLeadM;
        float4 _PSXDetailMask;
        float _MainTexRaw;
        float4 _FarGround, _FarBroad, _FarPine, _FarRoad, _FarBump;   // the far land's copies (THE FAR LAND'S LOOK)
        float4 _FarRoof, _FarWater;
        float _LampFieldOff;        // 1: the lamp table, not the lamp field (a noise wall)
        float4 _LawnGraze, _LawnSheet;
        float _SnowBank;
        float4 _RoadLane;
        float4 _RoadLane2;
        float4 _RoadPaint_TexelSize;
        float4 _LawnEven, _LawnKind;
        float4 _LawnFringe;
        float _RockTile;    // (rocktile-1222, RockTile.cs) 1: _RockTex / _RockNrm are a seamless tile
        float _RockShade;   // (rockshade-1223, RockShade.cs) 1: the light by the cut's smoothed normal and its own sky share (vertex colour gba)
        float _SnowEarthS;
        float4 _LawnRim;
        float _SkyShareOff; // (skybake-1223, GroundSky.cs, LAB "groundsky") 1: this material as if its meshes had no baked sky
        float4 _WoodFloor;  // (ground-1224, WoodFloor.cs)
    CBUFFER_END
    ENDCG
    // ==== END OF THE MATERIAL'S OWN BUFFER ====
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Cull [_Cull]
            Blend [_BlSrc] [_BlDst], [_BlSrcA] [_BlDstA]
            ZWrite [_SkyZWrite]
            ZTest [_SkyZTest]
            ColorMask [_SkyColorMask]
            Offset [_ZOffF], [_ZOffU]
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma shader_feature_local __ PSX_ATLAS_RECT PSX_FURNITURE PSX_FACADE
            // THE BAKED SKY (GT4 study gap 3; PSXRacingBuilder.BakedLight.cs):
            // colour.r is the share of the sky the vertex sees (the terrain,
            // the walls and cuts, the decks, the forest's crowns), baked by the
            // stage builder. It scales the AMBIENT only - never the sun, which
            // has its own shadow maps - as min() with the sky map's PSXSkyOpen
            // (the same quantity, measured two ways). It rides in amb.w: no
            // new interpolator. The builder keys only materials whose every
            // mesh carries the colour; the atlas/facade variants use COLOR for
            // something else and never take it.
            #pragma shader_feature_local __ PSX_SKYVIS
            // THE HD TIER (TextureHD, owner 2026-11-02: "PS3-PS4 era visual
            // fidelity"): the sun per pixel off the PBR set's normal map, its AO
            // map on the sky's light, a roughness highlight. Set at runtime, so a
            // multi_compile; fragment-only; HDVariantStripper keeps it out of
            // every build but the Windows player's.
            #pragma multi_compile_local_fragment __ PSX_HD
            // THE UPTOWN LOOK (UptownWear.cs): set at runtime on Uptown's own copy of the facade material and on nothing else, so no other
            // wall carries its code or its arrays (12-25: with the look off in the one shader it still cost near 3 ms at 4K). Vertex half too, for the
            // ribs. WITHOUT THE KEYWORD NOTHING OF THE LOOK MAY STAND IN THE CODE (tools/uptown-plain-check.py compares the text).
            // HDVariantStripper keeps it off everything but PSX_FACADE and out of every build but the Windows player's.
            #pragma multi_compile_local __ PSX_UPTOWN_LOOK
            // CHARLOTTE'S NIGHT AIR (CharlotteAir.cs, PSXCharlotteLight.cginc; uptown4 12-29): set at runtime, at dusk and night with LAB
            // "UPTOWN LOOK" on, on the city's own roads, far land, crowns, houses and walls, and on nothing else (an Uptown wall's own
            // variant has the air in it already). HDVariantStripper keeps it off the sets that never wear it and out of every build but the
            // Windows player's. WITHOUT IT NOTHING OF THE AIR MAY STAND IN THE CODE (tools/uptown-plain-check.py).
            #pragma multi_compile_local_fragment __ PSX_CLT_AIR
            // GPU instancing, for MeshForest's Graphics.RenderMeshInstanced (the
            // mountain forest's ~250k plants a stage): UnityCG's instancing
            // macros make unity_ObjectToWorld the instance's own matrix after
            // UNITY_SETUP_INSTANCE_ID, so every path below reads it as before.
            #pragma multi_compile_instancing
            // THE GPU-DRIVEN FOREST (MeshForest.Gpu.cs, 2026-11-09): the same
            // plants from buffers made once a stage, drawn with
            // Graphics.RenderMeshIndirect - PSXForestSetup (below) reads the
            // instance's matrix where the instancing arrays held it. Its
            // variants (PROCEDURAL_INSTANCING_ON) ship in the Windows player
            // only (ForestVariantStripper): no web or phone build compiles them.
            #pragma instancing_options procedural:PSXForestSetup
            #pragma target 4.5 PROCEDURAL_INSTANCING_ON
            #pragma shader_feature_local __ PSX_LODFADE
            #pragma shader_feature_local_fragment __ PSX_GROUNDBLEND
            #pragma shader_feature_local_fragment __ PSX_ROCKFACE
            // the furniture draws from the prop atlas too
            #if defined(PSX_ATLAS_RECT) || defined(PSX_FURNITURE)
                #define PSX_ATLAS 1
            #endif
            #if defined(PSX_SKYVIS) && !defined(PSX_ATLAS) && !defined(PSX_FACADE)
                #define PSX_BAKEDSKY 1
            #endif
            // THE FACADE ATLAS (Uptown B1, 2026-10-04; tools/city/facade_atlas.py):
            // one texture of FACADE_COLS looks side by side, each a full-height
            // column that repeats in V by itself. The vertex colour carries the
            // building: rgb its tint (x2, so 128 is the texel as painted), alpha
            // its column (x32). U wraps inside the column; the texture and the
            // night mask are read with the WRAPPED uv's own derivatives, so the
            // mips (the atlas is the one city texture that keeps them) are
            // chosen by distance and not by the wrap's jump.
            // BUILDING PASS (2026-10-28): SIXTEEN columns. Column = alpha / 32
            // + 8 x the red channel's low bit (CityMeshes.TintR; every other
            // tint keeps that bit clear). FAC_T_* are the columns' own tables
            // (tools/city/facade_atlas.py, CityMeshes.FacadeLooks): storeys a
            // repeat, bays a repeat, a bay in metres, the wall's own linear
            // level (the structure's stone parts). 0-2 the curtain walls,
            // re-laid at 8 floors x 8 bays; 7 the structure's parts (drawn as
            // a surface by the cornices and roof gear: 8 m a repeat up it).
            #define FACADE_COLS 16.0
            #if defined(PSX_UPTOWN_LOOK) && defined(PSX_FACADE) && (defined(SHADER_API_D3D11) || defined(SHADER_API_D3D12)) && defined(UNITY_SEPARATE_TEXTURE_SAMPLER)
                // THE UPTOWN WALLS (uptown-1224, look and art by Codex): City/UptownFacades.cs, UptownDistrict.cginc. A PC's facades
                // only; _UptownOn 0 off, 1 the Enhanced slices, 2 the HD ones. In HD no sampler of its own.
                #define UPTOWN_WALL
                float _UptownOn;
                Texture2DArray _UptownColour;
                #ifdef PSX_HD
                    Texture2DArray _UptownNormal, _UptownSurface;
                    #define UPTOWN_SAMPLER sampler_HDNormal
                #else
                    SamplerState sampler_UptownColour;
                    #define UPTOWN_SAMPLER sampler_UptownColour
                #endif
                float _UptownOldArt;   // (for the pictures. 0: the list CLT_NEW; 1: today's art everywhere under the new glass and light; 2: the new art everywhere)
                float _UptownFillK;   // (for the pictures. 0: a wall at night has only the light that reaches it, unless the night air is on; 1: R4's)
                float _UptownBaseK;   // (for the pictures. 0: CLT_BASE_K; 0.18 = as it was: the share of the lamps' light a stone ground floor keeps at night)
                float _UptownStoneK;  // (for the pictures. 0: CLT_STONE_K; 0.1 to 1: that much of a pale stone's tint above 0.80 is kept, 1 = as baked)
                float _UptownBoxes;   // how many neighbors a pane is tested for (UptownDistrict.cginc). 0, as shipped 12-25: none, the glass mirrors the sky; 3; 8
                float _UptownSteep;   // (for the pictures. 0: lit rooms calm between ribs; 1: as before that cure)
                float _UptownLod;     // 1: relief, panes and rooms only where a wall stands near enough to show them (UPT_NEAR_M); 0: everywhere
                float _UptownEarly;   // 1: a far copy whose tile stands is thrown away before the wall program, not in the middle of it (CITY POP-IN's own rule)
                float _UptownNoCols;  // 1: the HD building columns by LAB "bldgmat" alone, as on every other wall of the city
                #define UPT_NEAR_M 40.0
                #define UPT_NEAR_FADE_M 9.0
                float _UptownRooms;   // (0: the lit panes as Codex drew them; 1: a ceiling line over a dim room, each pane its own)
                #include "UptownDistrict.cginc"
                // (light on a wall that no lamp gives: with the night air only, LAB "UPTOWN NIGHT AIR")
                #ifdef PSX_HD
                    #define UPT_FILL max(CltLightWeight(),_UptownFillK)
                #else
                    #define UPT_FILL _UptownFillK
                #endif
                // the nine towers' columns, by tower
                static const float UPTOWN_COL[10] = {0,5,1,5,1,2,5,2,15,6};
              #ifdef PSX_HD
                #define CLT_FINISH       // (R4) the finish of Uptown's walls, the HD tier's
                float _UptownR4;         // 1: the wall arrays carry R4's four columns (tools/uptown_kit_r4.py)
                float _UptownAllCols;    // 1: LAB "bldgmat" is on, so the building columns stand on every wall and not on Uptown's alone
              #endif
            #endif
            #if defined(CLT_FINISH) || defined(PSX_CLT_AIR)
                #define CLT_AIR
            #endif
            static const float FAC_T_FLOORS[16] = { 8.0, 8.0, 8.0, 4.0, 4.0, 8.0, 8.0, 2.105, 6.0, 4.0, 4.0, 4.0, 6.0, 4.0, 4.0, 8.0 };
            static const float FAC_T_BAYS[16]   = { 8.0, 8.0, 8.0, 4.0, 4.0, 8.0, 8.0, 1.0, 3.0, 3.0, 4.0, 6.0, 4.0, 4.0, 4.0, 4.0 };
            static const float FAC_T_BAYM[16]   = { 1.9, 2.4, 2.85, 3.3, 3.3, 1.9, 1.9, 2.0, 3.4, 2.6, 3.0, 2.2, 2.6, 2.4, 2.6, 3.0 };
            static const float FAC_T_CLAD[16]   = { 0.33, 0.33, 0.33, 0.33, 0.25, 0.39, 0.60, 0.50, 0.18, 0.43, 0.22, 0.18, 0.21, 0.33, 0.26, 0.44 };
            // WINDOWS SET INTO THE WALL (the building pass, by day): a punched
            // window's glass this far behind its wall, drawn whole inside
            // FAC_INSET_NEAR and gone by FAC_INSET_FAR; the in-plane carry of
            // the eye's ray at most FAC_INSET_MAX (a grazing look)
            #define FAC_INSET_M        0.20
            #define FAC_INSET_NEAR     70.0
            #define FAC_INSET_FAR      140.0
            #define FAC_INSET_MAX      0.55
            #define FAC_REVEAL_JAMB    0.60   // a jamb (the opening's side) of the wall's own texel
            #define FAC_REVEAL_HEAD    0.42   // the head, in its own shadow (the eye below it)
            #define FAC_REVEAL_SILL    0.95   // the sill, under the sky (the eye above it)
            #define FAC_WIN_MASK_GLASS 0.70   // near, a punched window is glass where its mask says (not only where it is dark)
            #define WIRE_MIN_PX        1.0    // a wire is at least this many framebuffer pixels across
            #define WIRE_FADE_NEAR   100.0    // metres: past this a wire fades into the fog...
            #define WIRE_FADE_SPAN    80.0    //   ...wholly fogged this much further out
            #define WIRE_GONE        200.0    // and past this it is not drawn at all (zero width)
            // A hero's CROWN MEMBERS (a fin, the needle: UV1 w -1 / -2,
            // CityMeshes.Bucket.MemberOn; 2026-10-16, the owner's night video:
            // the spired crown's fins sparkled 1-1.5 km out). A 0.6 m blade is
            // a fifth of a pixel there, drawn only where it covers a pixel
            // centre, so it popped in and out as the eye moved; in the far
            // skyline it also tied in depth with the wall a few metres behind
            // it (the squeeze keeps towers ~6 m apart in order at 1 km, not
            // a fin and its own crown). A fin is kept at least CROWN_MIN_PX
            // thick and deep, the needle CROWN_MIN_PX across, and in the skyline
            // a fin turned toward the eye is drawn CROWN_LEAD_STEPS depth
            // steps nearer (the same pixel; one step of the 24-bit buffer at
            // the squeezed distance), so it always wins over that wall.
            #define CROWN_MIN_PX       1.0    // a crown member is at least this many framebuffer pixels across
            #define CROWN_LEAD_STEPS   2.0    // a skyline fin facing the eye: this many depth steps nearer
            #include "UnityCG.cginc"
            // Colour texels of the 16-bit set arrive undecoded: PSXMainTex decodes them.
            #include "PSXTexDecode.cginc"
            // The per-pixel lights: the cars' headlights...
            #include "PSXHeadlights.cginc"
            // ...and the street lamps and tail lamps (the NIGHT PASS in the
            // header). Each declares its own table; both are guarded.
            #define PSX_FIELD_W (_PSXLampFieldST.w * (1.0 - _LampFieldOff))   // (a noise wall takes the lamp table instead)
          #ifdef CLT_AIR
            #include "PSXCharlotteLight.cginc"
          #endif
            #include "PSXLamps.cginc"
            // The hour's exposure, the one tone curve and the emitter mask
            // (the COLOUR PASS in the header).
            #include "PSXTone.cginc"

            sampler2D _MainTex;
        #ifdef PSX_HD
            // THE SAMPLER BUDGET: D3D11 has 16 sampler states and the HD
            // variant was at the limit - round 2's three new maps as their own
            // sampler2Ds turned every PSX_HD material magenta. Every HD map
            // shares the HD normal's sampler (the importer gives them all the
            // same: repeat, trilinear, 8x aniso); _HDNormal is read by every
            // PSX_HD variant, so that sampler always exists.
          #ifdef UNITY_SEPARATE_TEXTURE_SAMPLER
            Texture2D _HDNormal, _HDRough, _HDAO, _RoadBaseTex, _GutterTex, _GutterNrm, _FacadeParts;
            SamplerState sampler_HDNormal;
            #define PSX_RB_GRAD(t, u, dx, dy) t.SampleGrad(sampler_HDNormal, u, dx, dy)
            #define PSX_RB_LOD(t, u, l) t.SampleLevel(sampler_HDNormal, u, l)
          #else
            sampler2D _HDNormal, _HDRough, _HDAO, _RoadBaseTex, _GutterTex, _GutterNrm, _FacadeParts;
            #define PSX_RB_GRAD(t, u, dx, dy) tex2Dgrad(t, u, dx, dy)
            #define PSX_RB_LOD(t, u, l) tex2Dlod(t, float4(u, 0.0, l))
          #endif
            sampler2D _RoadPaint;
            // ROUND 3: the facade columns in HD (TextureHDMap.facadeCols)
          #ifdef UNITY_SEPARATE_TEXTURE_SAMPLER
            Texture2DArray _FacadeHDCol, _FacadeHDNrm, _FacadeHDMask;
          #endif
        #endif
        #ifdef PSX_ATLAS
            // (NIGHT 4 round 3) the prop atlas's mipped 128 px copy (StreetLights.N4MeansBatch; _PSXN4Mean.w 2 when bound),
            // read at a cell's own mip: on D3D through the sun maps' inline point-clamp sampler (PSXSunShadow.cginc, THE
            // SAMPLER BUDGET: no sampler added)
            #define PSX_N4_ATLAS_PX 128.0   // StreetLights.N4AtlasMipPx
          #if (defined(SHADER_API_D3D11) || defined(SHADER_API_D3D12)) && !defined(PSX_SHADOWMAP_COMBINED)
            Texture2D _PSXN4AtlasMip;
            #define PSX_N4_ATLAS(uv, l) _PSXN4AtlasMip.SampleLevel(psx_point_clamp_sampler, uv, l).rgb
          #else
            // (fix round, D11) elsewhere (GLES3, Vulkan: the phone) a texture there is a sampler of its own: none is
            // added - the cell reads the sheet's mean, night5's
            #define PSX_N4_ATLAS(uv, l) _PSXN4Mean.rgb
          #endif
        #endif
            // the pop measure's LOD eye (MeshForest.LodEyeOn, a global): w > 0.5 =
            // the forest's levels and rings as seen from xyz, not from the camera
            float4 _PSXLodEye;
            // (desktop APIs only - D3D11 covers D3D12: should a procedural
            // variant ever be compiled for a web or phone API, it is an empty one)
        #if defined(UNITY_PROCEDURAL_INSTANCING_ENABLED) && (defined(SHADER_API_D3D11) || defined(SHADER_API_VULKAN) || defined(SHADER_API_METAL) || defined(SHADER_API_GLCORE))
            #define PSX_FOREST_PROCEDURAL 1
        #endif
        #ifdef PSX_FOREST_PROCEDURAL
            // The forest's buffers: three rows a plant (object to world, as
            // MeshForest baked them), and this draw's list of the plants the
            // cull kept (PSXForestCull.compute). The list begins at _ForestBase
            // (a number on the draw) plus the draw command's own startInstance
            // (UnityIndirect.cginc reads it from the command buffer): MeshForest
            // uses one or the other (MeshForest.BaseFromArgs).
            #define UNITY_INDIRECT_DRAW_ARGS IndirectDrawIndexedArgs
            #include "UnityIndirect.cginc"
            StructuredBuffer<float4> _ForestMat;
            StructuredBuffer<uint> _ForestVis;
            float _ForestBase;
        #endif
            void PSXForestSetup()
            {
            #ifdef PSX_FOREST_PROCEDURAL
                InitIndirectDrawArgs(0);
                uint fe = _ForestVis[(uint)(_ForestBase + 0.5) + GetIndirectInstanceID_Base(unity_InstanceID)] * 3;
                float4 f0 = _ForestMat[fe], f1 = _ForestMat[fe + 1], f2 = _ForestMat[fe + 2];
                unity_ObjectToWorld = float4x4(f0, f1, f2, float4(0.0, 0.0, 0.0, 1.0));
                // its inverse (affine): the columns are the rows' cross products over the determinant
                float3 c0 = cross(f1.xyz, f2.xyz), c1 = cross(f2.xyz, f0.xyz), c2 = cross(f0.xyz, f1.xyz);
                float fdet = dot(f0.xyz, c0);
                float finv = abs(fdet) > 1e-20 ? 1.0 / fdet : 0.0;
                float3 i0 = float3(c0.x, c1.x, c2.x) * finv, i1 = float3(c0.y, c1.y, c2.y) * finv, i2 = float3(c0.z, c1.z, c2.z) * finv;
                float3 ft = float3(f0.w, f1.w, f2.w);
                unity_WorldToObject = float4x4(float4(i0, -dot(i0, ft)), float4(i1, -dot(i1, ft)), float4(i2, -dot(i2, ft)), float4(0.0, 0.0, 0.0, 1.0));
            #endif
            }
            #define NEEDLE_CONE  0.30   // the cone's radius at its foot, a share of the tree's height
            #define NEEDLE_CORE  0.40   // the light at the cone's axis
            #define NEEDLE_UNDER 0.60   // on a needle facing straight down
            #define NEEDLE_LOW   0.65   // at the foot of the tree
            #define NEEDLE_CARD  0.72   // a far card's: the mean of the needles its model shows from the side
            float _PSXSnowCover;   // (global, SeasonDress) 1: the snow dress with SNOW ON TREES AND ROCKS on; 0 everywhere else
            // (trees 12-01) the conifers' snow: its colour (linear, a touch blue as the ground's snow in shade), and how
            // much a needle texel's own brightness moves it along the facing band (bright tips catch snow first)
            #define LEAF_SNOW_TINT   float3(0.93, 0.96, 1.0)
            #define LEAF_SNOW_TEXEL  3.0
            #define LEAF_SNOW_FLOOR  0.08
            #define LEAF_SNOW_CAP    0.90
            // a far card's snow by the eye's elevation over it (sine): none level with it, LEAF_CARD_SNOW from 17 degrees down
            #define LEAF_CARD_SNOW_LO 0.03
            #define LEAF_CARD_SNOW_HI 0.30
            #define LEAF_CARD_SNOW    0.80
            // FALL 2's leaf light (see the foliage light): the crown shade's floor, the sky and the sun let through
            #define FALL2_AO_FLOOR 0.55
            #define FALL2_THRU_SKY 0.30
            #define FALL2_THRU_SUN 0.22
            // the shadowed side's warmer target (linear: green and blue pulled down) and the luminance band it fades over
            #define FALL2_WARM_DARK float3(1.0, 0.45, 0.35)
            #define FALL2_GOLD_GAIN 1.25
            #define FALL2_WARM_LO 0.04
            #define FALL2_WARM_HI 0.24
            #ifndef PSX_RAINLOOK_DECL
            #define PSX_RAINLOOK_DECL
            float4 _PSXRainLookOff;   // (rainlook, RainLook.cs) w 0: the road's leaves in world metres
            float4 _PSXLookOff2;      // x 0: the foliage light falls with the sun (no glow at dusk and by day)
            // (HISROWS 12-21) THE CROWN LIGHT'S SHADE FILLED where FOLIAGE LOOK does not hold (Charlotte, the coast, winter):
            // the row TREES: SUN AND SHADE lit a crown's far side and its inside at a tenth of the road - near black, one tree
            // neon beside another black (the owner: "strangely bright and strangely dull"). 0 = that; 1 = the shade a wood
            // really has, as the mountain stages have had it since 12-17. The leaves keep their own colours.
            float _PSXLeafFill;
            #endif
            float _PSXIdMask;         // (rainlook round 2, tools only) 1: the id pass (see the frag's end)
            // (rainlook round 4) TREE COLOUR: CALMER BY DAY - the share of a leaf's brightness taken off by day and at
            // dusk (none at night). THE ONE STRENGTH: RainLook.TreeCalmK may override it (0 = this).
            #define TREE_CALM_K 0.30
            float4 _PSXFallPhase;   // global (SeasonDress): x 1 = live, y the fall's phase 0 early .. 0.5 peak .. 1 late
            // A leaf texel in another colour AT ITS OWN LUMINANCE (owner
            // 2026-11-11, the title's drone: the poplars "not following the
            // same lighting as the other trees"). The recolour this replaced,
            // target x saturate(lum x 5.1), was the flat target colour on any
            // texel brighter than a fifth: a textureless albedo of 0.76 where
            // the beeches' fall leaves average 0.51 - an even glow, sun side
            // and shade side alike. Kept in gamut: a deep red cannot carry a
            // pale texel's luminance, so it stops at full red.
            float3 LeafRecolour(float3 target, float lumV)
            {
                float lt = max(dot(target, float3(0.2126, 0.7152, 0.0722)), 0.05);
                float mx = max(max(target.r, target.g), max(target.b, 1e-3));
                return target * min(lumV / lt, 1.0 / mx);
            }
            sampler2D _BlendTex;
            float PSXBlendHash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float PSXBlendNoise(float2 p)
            {
                float2 i0 = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = PSXBlendHash(i0), b = PSXBlendHash(i0 + float2(1, 0));
                float c = PSXBlendHash(i0 + float2(0, 1)), d = PSXBlendHash(i0 + float2(1, 1));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }
            sampler2D _RockTex;
            sampler2D _RockNrm;
            // (grass 5.6) A LAWN SEEN ALONG ITS BLADES. Measured on the baked city (Lombardy Circle, the owner's "streaks on
            // sloped yards"): the yard falls 14 degrees away from the road, the eye meets it at 3 to 10 degrees, so a round dark
            // patch of the lawn's photograph is drawn 6 to 20 times wider than high - streaks along the road. The mesh UVs are
            // true (planar from above, a 14 degree slope stretches them by 3 %). On a real lawn seen that low the eye meets the
            // tips of the blades, never the pattern on the ground. So there: the photograph's patches at a third of their
            // contrast, and its BLADES DRAWN UPRIGHT - the same sheet laid with its depth axis drawn out by as much as the view
            // squeezes it (in steps of two, along the nearest of eight headings, the steps dithered), so a blade is as high on
            // the screen as it is wide in the world and stays where it is as the car moves; with a soft change of tone over 6
            // and 21 m, so a field is not one flat value. Four reads of the sheet, where the eye comes in low only.
            float PSXLawnLow(float3 wpos, float3 nrm, out float s)
            {
                float3 v = wpos - _WorldSpaceCameraPos;
                s = abs(dot(v, nrm)) / max(sqrt(dot(v, v) * max(dot(nrm, nrm), 1e-8)), 1e-6);
                return _LawnGraze.x * (1.0 - smoothstep(_LawnGraze.z, _LawnGraze.y, s));
            }
            float3 PSXLawnRead(float2 uv, float lod) { return PSXTexDecode(tex2Dlod(_MainTex, float4(uv, 0.0, lod)).rgb, _MainTexRaw); }
            float3 PSXLawnTips(float3 wpos, float3 nrm, float2 pix, float s)
            {
                float r = _LawnSheet.x, tx = _LawnSheet.x * _LawnSheet.y;   // repeats and texels a metre
                float3 v3 = wpos - _WorldSpaceCameraPos, n = normalize(nrm);
                float2 v = (v3 - n * dot(v3, n)).xz, px = floor(pix);        // the way the view runs along the ground
                // a pixel here: this many metres across the view, 1 / s times as many along it (from the lens, not from the
                // position's derivatives: a yard that tilts sideways to the view has none that is the short one)
                float pm = length(v3) * 2.0 / max(abs(UNITY_MATRIX_P[1][1]) * _ScreenParams.y, 1.0);
                float d1 = frac(52.9829189 * frac(dot(px, float2(0.06711056, 0.00583715))));
                float d2 = frac(52.9829189 * frac(dot(px + 17.0, float2(0.00583715, 0.06711056))));
                // (0.8 of a step short of the whole squeeze: a mown blade shows its upper half, and the steps' dither never
                // draws one taller than the photograph has it)
                float sq = log2(1.0 / max(s, 0.02)), j = clamp(floor(sq - 0.8 + d1), 0.0, 4.0);
                float h = atan2(v.y, v.x) * 0.31830989; h -= floor(h);
                float k = floor(h * 8.0 + d2); k -= 8.0 * step(7.5, k);
                float sn, cs; sincos(k * 0.39269908, sn, cs);
                float2 uv = float2(dot(wpos.xz, float2(-sn, cs)) + k * 1.37 + j * 0.71, dot(wpos.xz, float2(cs, sn)) * exp2(-j) + k * 0.53) * r;
                float fine = log2(0.05 * tx), at = log2(max(pm * tx, 1e-3));                   // (5 cm: under it a blade, over it a patch)
                float lod = max(at + 0.5 * max(sq - j, 0.0), 0.0), lodP = max(at + sq - 1.0, fine);
                float3 blade = PSXLawnRead(uv, lod) / max(PSXLawnRead(uv, max(lod, fine)), 1e-3);
                float3 tone = lerp(PSXLawnRead(uv, log2(_LawnSheet.y)), PSXLawnRead(wpos.xz * r, lodP), _LawnGraze.w);
                tone *= 1.0 + 0.16 * (PSXBlendNoise(wpos.xz / 6.0) - 0.5) + 0.12 * (PSXBlendNoise(wpos.xz / 21.0 + 5.3) - 0.5);
                return tone * (1.0 + _LawnSheet.z * (min(blade, 3.0) - 1.0));
            }
            // (snowcar2-1222, SnowHD.Steep, LAB "snowsteep") SNOW ON A STEEP FACE. The snow was laid on the ground from straight
            // above, so on a cut bank or the lip of a rock wall its relief, its dark hollows and its patches ran down the face in
            // grey streaks metres long. A global: 1 = on such a face every one of them is laid from the side it faces, and from
            // about 45 degrees on the snow lies only on what catches it: the ground shows through.
            float _PSXSnowSteep;
            #define SNOW_HOLD_LO 0.24   // N.y (76 degrees) at which no snow lies...
            #define SNOW_HOLD_HI 0.84   // ...and at which (33 degrees) nothing shows through (half and half near 57)
            #if defined(PSX_HD) && defined(PSX_GROUNDBLEND) && !defined(PSX_ROCKFACE) && !defined(PSX_FACADE) && defined(UNITY_SEPARATE_TEXTURE_SAMPLER)
            #define PSX_SNOW_EARTH
            Texture2D _SnowEarth;       // (read through the HD normal's sampler: the variant has none to spare)
            #endif
            float _PSXSnowNear;   // (fleet 5.6, SnowHD.PushGlobals, LAB "snownear") a global: 1 = the crust at the wheels and sparkle
            #define SNOW_NEAR_M  15.0
            #define SNOW_SPARKLE 1.2
            #define SNOW_GRIT    float3(0.47, 0.44, 0.40)   // the bank's grime, x the snow
            // one octave of value noise on a sine-free hash (FALL 2's verge noise, as a function)
            float PSXCheapNoise(float2 p)
            {
                float2 i0 = floor(p), f = p - i0;
                f = f * f * (3.0 - 2.0 * f);
                float4 hx = float4(i0.x, i0.x + 1.0, i0.x, i0.x + 1.0), hy = float4(i0.y, i0.y, i0.y + 1.0, i0.y + 1.0);
                float4 h4 = frac(frac(hx * 0.1031 + hy * 0.11369) * (hx * 0.13787 + hy * 0.09113 + 33.33) * 19.19);
                return lerp(lerp(h4.x, h4.y, f.x), lerp(h4.z, h4.w, f.x), f.y);
            }
            // (grass 12-22) THE LAWN'S PICTURE EVENED. The photograph's blades are 4 to 5 mm wide, but what a driver sees of it from 5 m
            // on are its dark gaps between the tufts, 2 to 3 cm wide and 20 to 25 cm long, and he reads those as the blades ("feet long
            // and inches wide"). So each spot is taken against the mean of the 2 cm round it: what is thinner than that (the blades)
            // stays, what is wider (the gaps, the patches) goes, at every distance and every angle; and the blades go to their mean
            // where a pixel is wider than one, before they can sparkle. In place of the patches the soft change of tone and colour of a
            // mown lawn, over 0.4 (near), 1.4, 5 and 19 m: round spots, never strokes, so a field is not one flat value.
            // (12-22) AND WHAT A LAWN HAS ON IT (_LawnKind, a dress each: LawnBlades.KindOf): warm-season grass goes straw from the first
            // frosts, lot by lot, while the fescue beside it stays green; thin worn turf with the soil showing through; clover, darker
            // and bluer; fallen leaves, 5 to 8 cm, more of them in some places than in others. All from the same four noises.
            #define LAWN_FINE 2.0
            static float psxLawnLeaves = 0.0;   // (leaves more than the lawn's own, set by its edge)
            float3 PSXLawnEven(float3 wpos, float2 uv, float2 gx, float2 gy)
            {
                float gl = max(length(gx), length(gy)) / max(_LawnSheet.x, 1e-3);   // the pixel's long side on the ground, m
                uv *= LAWN_FINE; gx *= LAWN_FINE; gy *= LAWN_FINE;   // (judged in the game: at the sheet's own size its strokes still read as blades a foot long)
                float tx = _LawnSheet.x * _LawnSheet.y * LAWN_FINE;   // texels a metre
                float pm = length(wpos - _WorldSpaceCameraPos) * 2.0 / max(abs(UNITY_MATRIX_P[1][1]) * _ScreenParams.y, 1.0);   // a pixel, m
                float3 c = PSXTexDecode(tex2Dgrad(_MainTex, uv, gx, gy).rgb, _MainTexRaw);
                float3 near = PSXLawnRead(uv, log2(max(_LawnEven.y, pm) * tx)), all = PSXLawnRead(uv, log2(_LawnSheet.y) - 1.0);
                float3 q = min(c / max(near, 1e-3), 2.5);
                q = lerp(1.0, q, (q < 1.0 ? _LawnEven.z : 1.0) * lerp(1.0, 0.25, smoothstep(0.003, 0.012, pm)));
                float s0 = (PSXCheapNoise(wpos.xz / 0.41 + 3.7) - 0.5) * (1.0 - smoothstep(0.06, 0.25, pm)), s1 = PSXCheapNoise(wpos.xz / 1.4 + 11.3) - 0.5;
                float s2 = PSXCheapNoise(wpos.xz / 5.0) - 0.5, s3 = PSXCheapNoise(wpos.xz / 19.0 + 5.3) - 0.5;
                // tufts a hand wide, as far as the pixel's long side still shows them: past the blades the lawn is no felt
                float brk = PSXCheapNoise(wpos.xz / 0.17 + 31.0) - 0.5;
                float tuft = brk * (1.0 - smoothstep(0.05, 0.19, gl));
                float3 tone = 1.0 + _LawnEven.w * ((s0 * 0.5 + s1 * 0.8 + tuft * 0.9) * float3(1.0, 1.0, 0.8) + s2 * float3(1.0, 0.8, 0.4) + s3 * float3(1.3, 0.9, 0.3));
                float3 lawn = lerp(near, all, _LawnEven.x) * q * tone * _Color.rgb;
                [branch] if (dot(_LawnKind, 1.0) > 0.0)
                {
                    float3 body = q * tone;
                    float grain = dot(q, 0.3333) - 1.0;   // (a border follows the blades, it is no airbrushed line)
                    float lot = lerp(0.42, -0.42, _LawnKind.x);
                    brk *= 1.0 - smoothstep(0.03, 0.12, pm);   // breaks every border up into tufts
                    lawn = lerp(lawn, float3(0.222, 0.184, 0.114) * body, _LawnKind.x > 0.0 ? smoothstep(lot - 0.05, lot + 0.05, s3 + 0.14 * s1 + 0.10 * s0 + 0.16 * brk + 0.05 * grain) * 0.88 : 0.0);
                    float clo = lerp(0.62, 0.10, _LawnKind.w);
                    lawn *= lerp(1.0, float3(0.79, 0.90, 0.97), _LawnKind.w > 0.0 ? smoothstep(clo, clo + 0.10, s1 - 0.55 * s3 + 0.35 * s0 + 0.18 * brk + 0.05 * grain) : 0.0);
                    float wr = lerp(0.66, 0.12, _LawnKind.z);
                    lawn = lerp(lawn, float3(0.150, 0.133, 0.078) * body, _LawnKind.z > 0.0 ? smoothstep(wr, wr + 0.20, s2 + 0.55 * s1 + 0.55 * s0 + 0.60 * brk - 0.12 * grain) * 0.55 : 0.0);
                    if (_LawnKind.y > 0.0)
                    {
                        // one leaf a cell of 14 cm at the most; farther off than a leaf is two pixels wide, their mean
                        float some = min(_LawnKind.y * saturate(1.0 + 2.6 * (s2 - 0.4 * s1)) + psxLawnLeaves, 0.62);
                        float2 lp = wpos.xz / 0.14, lc = floor(lp), lf = lp - lc - 0.5;
                        float4 lh = frac(frac(lc.x * float4(0.1031, 0.1307, 0.0973, 0.1523) + lc.y * float4(0.11369, 0.0891, 0.1471, 0.1033)) * (lc.x * 0.13787 + lc.y * 0.09113 + 33.33) * 19.19);
                        lf -= (lh.xy - 0.5) * 0.42;
                        float la = lh.z * 6.2832; float2 ld = float2(lf.x * cos(la) + lf.y * sin(la), lf.y * cos(la) - lf.x * sin(la));
                        float r = length(ld * float2(1.0, 1.7)) / lerp(0.20, 0.30, lh.x);
                        float3 leafMean = float3(0.200, 0.092, 0.029);
                        float3 leaf = lerp(float3(0.27, 0.115, 0.026), float3(0.13, 0.070, 0.032), lh.y) * (0.75 + 0.5 * lh.x);
                        float far1 = smoothstep(0.018, 0.045, pm);
                        lawn = lerp(lawn, lerp(leaf, leafMean, far1), lerp((lh.w < some * 1.6 ? 1.0 : 0.0) * (1.0 - smoothstep(0.80, 1.0, r)), some * 0.19, far1));
                    }
                }
                return lawn;
            }
            // (ground-1224) THE FLOOR OF A CITY WOOD (WoodFloor.cs): how much of the ground here is litter, 0 to 1. a = the mesh's field,
            // metres inside the wood over 12 (0.5 the edge). The edge wanders by a metre and more: nothing of the mesh's 4 m grid is
            // left in it. PSX/LawnField has the same lines: no blade of grass stands where the litter lies.
            float PSXWoodShare(float2 p, float a)
            {
                float d = (a - 0.5) * 12.0 + (PSXCheapNoise(p / 4.3 + 23.0) - 0.5) * 2.6 + (PSXCheapNoise(p / 1.1 + 5.0) - 0.5) * 1.4 + (PSXCheapNoise(p / 0.37 + 11.0) - 0.5) * 0.9;
                return smoothstep(-1.5, 1.3, d);
            }
            // (bldgmtn 12-23) A TOWN LAWN'S EDGE: no line. The edge itself wanders by half a metre and more, and over the last metre the turf goes
            // over into the leaves in tufts: a share of it stands, less and less. Returns the turf's share here, 0 to 1 (under 0: nothing drawn).
            float PSXLawnRim(float2 p, float far0, float pm)
            {
                float d = (0.5 - far0) * _LawnRim.y + (PSXCheapNoise(p / 2.7 + 41.0) - 0.5) * 1.3 + (PSXCheapNoise(p / 0.62 + 7.0) - 0.5) * 0.6;   // m inside
                float share = smoothstep(-0.50, 0.45, d);
                float tuft = PSXCheapNoise(p / 0.13 + 3.0) * 0.62 + PSXCheapNoise(p / 0.045 + 19.0) * 0.38;
                // (where a tuft is under two pixels: its mean, a cut at half the share)
                tuft = lerp(saturate((tuft - 0.5) * 1.5 + 0.5), 0.5, smoothstep(0.03, 0.11, pm));
                clip(share - tuft * 0.96 - 0.02);
                psxLawnLeaves = _LawnRim.z * (1.0 - smoothstep(-0.2, 1.7, d));
                return share;
            }
            // (grass 12-22) THE GRASS THAT CREEPS IN OVER THE SHOULDER: a mountain road's gravel strip ends in a ruler line against the mown
            // verge; here the verge comes in over it by 5 to 60 cm, in tufts. d = m from the strip's outer edge. PSX/LawnField has the same
            // lines (PSXFringe): the blades stand where the picture is green.
            float PSXFringe(float2 p, float d)
            {
                float reach = lerp(0.02, 0.66, PSXCheapNoise(p / 3.1 + 17.0));
                float n = 0.6 * PSXCheapNoise(p / 0.42 + 5.0) + 0.4 * PSXCheapNoise(p / 0.13 + 9.0);
                return smoothstep(-0.09, 0.09, reach - d + (n - 0.5) * 0.42);
            }
            // (snow 12-21) SnowHD's relief in flat light (PSX_HD) and its broad drifts (every tier)
            #define SNOW_CAVITY  3.0
            #define SNOW_SKYTILT 0.45
            #define SNOW_MACRO   0.10
            // the lattice folded into a 512-cell period first (seamless, the
            // fold is on the integer corners): the sine hash loses its digits
            // on a coordinate in the thousands
            float PSXRockHash(float2 q) { q -= 512.0 * floor(q / 512.0); return frac(sin(dot(q, float2(127.1, 311.7))) * 43758.5453); }
            float PSXRockNoise(float2 p)
            {
                float2 i0 = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = PSXRockHash(i0), b = PSXRockHash(i0 + float2(1, 0));
                float c = PSXRockHash(i0 + float2(0, 1)), d = PSXRockHash(i0 + float2(1, 1));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }
            // (rocktile-1222) the same noise in the solid, and the cuts' chooser: the old rock draws its patches in "along the face", which is
            // the world place weighed by the normal, so a kilometre from the origin the least turn of a smooth normal moved it metres
            // (the combed lines in the tunnel); the tile's are cut out of the solid, whatever way the face looks
            float PSXRockHash3(float3 q) { q -= 512.0 * floor(q / 512.0); return frac(sin(dot(q, float3(127.1, 311.7, 74.7))) * 43758.5453); }
            float PSXRockNoise3(float3 p)
            {
                float3 i0 = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float4 lo = float4(PSXRockHash3(i0), PSXRockHash3(i0 + float3(1, 0, 0)), PSXRockHash3(i0 + float3(0, 1, 0)), PSXRockHash3(i0 + float3(1, 1, 0)));
                float4 hi = float4(PSXRockHash3(i0 + float3(0, 0, 1)), PSXRockHash3(i0 + float3(1, 0, 1)), PSXRockHash3(i0 + float3(0, 1, 1)), PSXRockHash3(i0 + float3(1, 1, 1)));
                float4 v = lerp(lo, hi, f.z);
                // (blending eight corners flattens it by 0.86 against four: opened again, so the thresholds below mean the same)
                return 0.5 + 1.16 * (lerp(lerp(v.x, v.y, f.x), lerp(v.z, v.w, f.x), f.y) - 0.5);
            }
            // ah: along the face and height; fr: waves a metre in each; off: the patch's own place
            float PSXRockPatch(float3 wp, float2 ah, float2 fr, float2 off)
            {
                float n;
                [branch] if (_RockTile > 0.5) n = PSXRockNoise3(wp * fr.xyx + off.xyx); else n = PSXRockNoise(ah * fr + off);
                return n;
            }
            // (rocktile-1222) one laying of the rock tile on a plane: p the plane's metres, s repeats a metre, turn (cos, sin) the
            // quarter it is turned by, so that its layers dip as asked. nW: its relief in the PLANE's own axes.
            // The tile's layers run 37 degrees down to the right as drawn; turned back by 26 and by 11.
            #define RKT_A      float2(0.8988, -0.4384)
            #define RKT_B      float2(0.9816, -0.1908)
            #define RKT_GAIN   0.86      // the scan's mean (0.1375 linear) over the tile's (0.1604): the cuts keep their light
            #define RKT_RELIEF 1.0
            float3 PSXRockTile(float2 p, float2 gx, float2 gy, float s, float2 turn, float off, out float2 nW)
            {
                float2x2 m = float2x2(turn.x, -turn.y, turn.y, turn.x);
                float2 uv = mul(m, p) * s + float2(off, off * 1.7), dx = mul(m, gx) * s, dy = mul(m, gy) * s;
                float3 t = UnpackNormal(tex2Dgrad(_RockNrm, uv, dx, dy));
                nW = mul(t.xy, m);     // (the transpose: back out of the tile's turn)
                return tex2Dgrad(_RockTex, uv, dx, dy).rgb;
            }
            sampler2D _NightMask;
            // (nightmask 12-25) THE LIT WINDOWS' MASK BETWEEN TWO OF ITS LEVELS. The mask is read point to point, so half way between two levels it
            // changed at once: over a brick or stone tower ran a line, windows on one side, their gaps lit too on the other (tower 8 at 952 m in 4K,
            // 440 m at 998 lines). The two levels are mixed over the middle half of the way; near a level it is the one read it was. PC picture only.
            #if defined(PSX_FACADE) && defined(PSX_HD)
            #define NIGHT_MASK_TEXELS float2(2048.0, 256.0)   // city_facade_atlas_night.png
            float _PSXMaskHard;   // (for the pictures. 0: mixed; 1: the levels jump, as before)
            float4 PSXNightMaskSoft(float2 u, float2 gx, float2 gy)
            {
                float2 tx = gx * NIGHT_MASK_TEXELS, ty = gy * NIGHT_MASK_TEXELS;
                float l = max(0.5 * log2(max(max(dot(tx, tx), dot(ty, ty)), 1e-8)), 0.0);
                float lo = floor(l), f = l - lo;
                float k = _PSXMaskHard > 0.5 ? step(0.5, f) : smoothstep(0.25, 0.75, f);
                float4 m = tex2Dlod(_NightMask, float4(u, 0.0, k < 1.0 ? lo : lo + 1.0));
                [branch] if (k > 0.0 && k < 1.0) m = lerp(m, tex2Dlod(_NightMask, float4(u, 0.0, lo + 1.0)), k);
                return m;
            }
            #endif
            // ==== NIGHT-LOOK PASS 5 (2026-10-28): globals only (PSXGlobals.Apply), never Properties ====
            sampler2D _PSXRoomTex;      // Resources/CityRooms.png: the rooms' surfaces as luminance (FacRoom)
            float _PSXRoomTexPx;        // its width (PSXGlobals.BindRooms): 256 Classic, 512 the Enhanced twin
            float _PSXRoomsOn;          // 1 = the sheet is bound and the rooms are on
            float _PSXFacInset;         // BUILDING PASS: 1 = punched windows set into the wall (PSX_FAC_INSET=0: flat)
            float _PSXHDFrame;          // (relief 12-25, HDRelief.cs, LAB "hdrelief") 1 = every normal map the right way round, 0 = as it was
            float4 _PSXDistHaze;        // THE DISTANT HAZE: x amount (0 = off, the default), y start m, z 1/scale m
            float4 _PSXWinOccupancy;    // THE CLOCK'S WINDOWS (TimeOfDay.OccupancyFor): x offices' mean lit share, y home factor, z shop factor
            // ==== END NIGHT-LOOK PASS 5 ====
            // (night-r1 12-07, NightR1.cs) lampglints: x on, y the glint's power, z its gain on glass (x Fresnel), w on metal (x albedo)
            float4 _PSXLampGlints;
            // the row's test; a tool compiling the shader without the step (NightR1Shots' instruction counts) defines PSX_R1_NO_GLINT
            #ifdef PSX_R1_NO_GLINT
            #define PSX_R1_GLINT false
            #else
            #define PSX_R1_GLINT (_PSXLampGlints.x > 0.5)
            #endif
            // (night-r1, retroreflect) a guide sign's sheeting is its atlas above the bottom metal strip
            // (tools/city/guide_atlas.py: galvanised, aluminium and concrete in the last 64 of 512 rows)
            #define RETRO_GUIDE_V   0.125
            #define RETRO_WET_LOSS  0.70    // water over the beads: a wet line returns this much less (a sign is not wet)
            #define RETRO_PAINT     0.35    // glass-bead paint returns about a third of what sign sheeting does (R_L against R_A)
            sampler2D _HorizonMacro;
            // ==== THE FAR CANOPY (linncove, owner 2026-11-16: "It would be nice to
            // find a solution to the barren mountains in the distance on mountain
            // maps"; his title frame: the far hills "bare smooth brown ground").
            // Past the forest's reach a mountainside is seen as its canopy: crowns
            // eight to twelve metres across, each its own colour out of the dress's
            // palette (the near forest's own leaf sheets), lit as a dome by the sun,
            // dark gaps between them, stands of one colour a hundred metres across,
            // spruce-fir dark on the high ridges. Procedural in world space (no
            // tile to repeat), and where a crown gets smaller than a pixel it
            // turns into the mean it stands for, so nothing shimmers.
            // PSXRacingBuilder.Horizon (HorizonDress, BuildHorizonFringe). ====
            float _PSXFarCanopyOff;     // GLOBAL (StageCulling): 1 = PSX_FARCANOPY=0, the land as it was
            float _PSXFringeOn;         // GLOBAL (StageCulling): 1 = PSX_RIDGEFRINGE=1, the ridge fringe drawn (default 0)
            // ==== THE BLUE DISTANCE, v2 (LookChoices.AerialDepth): the air between
            // the eye and a far ridge, 1 - exp(-d / L) past x m - layered ridges, each
            // a step paler and bluer (the owner's Linn Cove photograph). GLOBAL, set
            // by TimeOfDay; w 0 = off. ====
            float4 _PSXAerial;          // x start m, y 1/L, z most it takes, w 1 = on
            float4 _PSXAerialCol;       // the air's colour (linear)

            float2 PSXCanopyHash2(float2 q)
            {
                q -= 4096.0 * floor(q / 4096.0);   // 37 km of crowns before a repeat; the digits stay
                float3 p3 = frac(q.xyx * float3(0.1031, 0.1030, 0.0973));
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.xx + p3.yz) * p3.zy);
            }
            /// The crown over a point (cell = the crowns' spacing, m): x its dome's
            /// height 0..1 (0 = a gap between crowns), y its own number 0..1, zw the
            /// point's offset from its centre in radii. The tallest dome wins, so
            /// overlapping crowns meet on a curve, as a canopy does.
            float4 PSXCrownAt(float2 w, float cell)
            {
                float2 g = w / cell, gi = floor(g), gf = g - gi;
                float bestH = 0.0;
                float4 res = float4(0.0, 0.0, 0.0, 0.0);
                [unroll] for (int cj = -1; cj <= 1; cj++)
                [unroll] for (int ci = -1; ci <= 1; ci++)
                {
                    float2 o = float2(ci, cj);
                    float2 h = PSXCanopyHash2(gi + o);
                    float2 c = o + 0.12 + 0.76 * h;
                    float r = 0.50 + 0.32 * frac(h.x * 13.17 + h.y * 7.31);
                    float2 d = (gf - c) / r;
                    float dd = dot(d, d);
                    float hh = (1.0 - dd) * r;
                    if (hh > bestH) { bestH = hh; res = float4(sqrt(saturate(1.0 - dd)), frac(h.x * 31.7 + h.y * 17.3), d); }
                }
                return res;
            }
            float3 PSXCanopyPick(float t)
            {
                float k = floor(frac(t) * 5.0);
                return k < 1.0 ? _CanopyP0.rgb : k < 2.0 ? _CanopyP1.rgb : k < 3.0 ? _CanopyP2.rgb : k < 4.0 ? _CanopyP3.rgb : _CanopyP4.rgb;
            }
            // ==== FAR FOREST 2 (lure-far 12-06; LAB "farforest2", Scripts/FarForest2.cs). The owner, 12-06: "the
            // distant mountains without trees looked very bare with 'tree textures' that only covered small
            // portions". Measured (gtstudy1206): the far canopy was 63-73 % smooth against 7 % on the real
            // mountain, fine texture 3.7-4.0 against 7.8 - its crowns turned into their flat mean once a pixel
            // covered 1.6-4.5 m, and the clumps by 14 m. NEW keeps a forest's grain at every distance: the crowns
            // while they span about two pixels, then groups of them (18-288 m, one octave each) each drawn while it
            // spans a pixel and a half, at the amplitude a canopy still shows from that far; the evergreens as dark
            // specks at the smallest size drawn; the stands' colours varied continuously (no blocks); the dress's
            // colour graded toward the far cards in front (_PSXFF2Grade, per dress). World-anchored and band-
            // limited by the pixel's footprint: nothing finer than a pixel and a half is drawn, so nothing
            // shimmers. GLOBALS; 0 = the canopy exactly as it was. ====
            float _PSXFarForest2;
            float4 _PSXFF2Grade;   // x luminance gain, y saturation gain, z warmth (+ warmer, - cooler grey), w evergreens' share gain
            float4 _PSXFF2Tex;     // x grain, y amplitude kept per octave, z evergreen specks, w px a crown must span to be drawn as one
            float4 _PSXFF2Card;    // x: the far cards' dissolve starts this many m before the detail fade's own; y: steep-face rock share
            float _PSXFF2Debug;    // tools only: 1 = the far layers as flat keys (see the end of the fragment)
            float4 _PSXFF2Dress;   // per dress (FarForest2.Dress): x grain gain, y the 9 m crowns' own layer, z the darkest the grain takes a stand, w amplitude kept per octave
            float4 _PSXFF2Edge;    // x: metres a stand's far edge comes nearer (world-anchored, 0 = a circle round the eye as before), y: its stands' size (m), z: the evergreen specks' lift toward the stand (0 = the conifer colour)
            float PSXFF2Noise(float2 p)
            {
                float2 i0 = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = PSXCanopyHash2(i0).x, b = PSXCanopyHash2(i0 + float2(1, 0)).x;
                float c = PSXCanopyHash2(i0 + float2(0, 1)).x, d = PSXCanopyHash2(i0 + float2(1, 1)).x;
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }
            /// The dress's broadleaf crowns as one continuous ramp (P0..P4): a stand's colour drifts, never steps.
            float3 PSXFF2Ramp(float t)
            {
                t = saturate(t) * 4.0;
                float3 a = t < 1.0 ? _CanopyP0.rgb : t < 2.0 ? _CanopyP1.rgb : t < 3.0 ? _CanopyP2.rgb : _CanopyP3.rgb;
                float3 b = t < 1.0 ? _CanopyP1.rgb : t < 2.0 ? _CanopyP2.rgb : t < 3.0 ? _CanopyP3.rgb : _CanopyP4.rgb;
                return lerp(a, b, frac(min(t, 3.999)));
            }
            // ==== FOLIAGE LOOK (foliage-look-1217; LAB "foliagelook", Scripts/FoliageLook.cs). The owner, 12-17, six slides
            // of mountain stages: "Tree leaves colors are unbelievable (strangely bright and strangely dull)", "How is all
            // of tree 1 darker than tree 3, while tree 2 is extremely bright", "Why does distant mountain look completely
            // barren of trees?", "Trees are completely different color from lighting up close, in distance, and then
            // non-existent on distant areas like mountains". THREE CAUSES, one answer each:
            //   * every pack's leaf sheet kept its own brightness, under gains of its own (x1.6 vivid, x1.3 fall, x1.25
            //     gold) - here a leaf's albedo is its species' HUE at the one luminance its kind has (_LeafMean: the
            //     sheet's own mean taken out), so two trees in one light differ in hue, never in exposure;
            //   * the fall leaves had their own extra light (FALL2_THRU_*) and the rest had not - here every leaf takes
            //     PSXLeafLight, near model, far card and far mountain alike;
            //   * the mountains past the cards were paint on smooth land - here they are the same crowns, in the same
            //     colours, under the same light, standing up off the land (the shells) so a ridge has a treeline.
            // GLOBALS; _PSXFol.x 0 = everything as it was. ====
            float4 _PSXFol;         // x 1 = on, y the dress (0 winter 1 spring 2 summer 3 fall 4 snow), z the shells' reach (m, 0 = none), w a far card's light to its mesh's
            float4 _PSXFolGreen;    // rgb the dress's broadleaf green (linear), w its luminance
            float4 _PSXFolNeedle;   // rgb the conifers' green (linear), w its luminance
            float4 _PSXFolTune;     // x luminance of a burgundy crown, y of a gold one, z the far canopy's light to the cards', w the air: 1 / m
            float4 _PSXFolPal[8];   // the fall's broadleaf hues as the near woods mix them (linear)
            float4 _PSXFolLight;    // x the shade's light (sky and bounce) on a leaf, y the sun's, z the crown's own shade (its leaf density), as shares of PSXLeafLight's own, w the sun a leaf in a leaf's shadow keeps
            float4 _PSXFolShade;    // x the near shadow map's say over the crown's own shade, y the warmth of a sunlit wood's shade, z a gold leaf's green share, w how far the crowns have turned at the peak
            float _PSXFolWrap;      // how far the sun reaches round a crown (its leaves are no solid ball: flecks of it come through to the side turned away)
            // ==== LEAVES IN A LIGHT BY NIGHT (leafbeam-1223; LAB "leafbeam", Scripts/LeafBeam.cs). The owner, 12-23: "trees and
            // foliage seems too bright when headlights illuminate them. They look like they're radioactive." TWO CAUSES:
            //   * THE COLOUR. By day a leaf has a real leaf's albedo (FOLIAGE LOOK below, a summer green 0.066); at full night that rule
            //     switches off and the raw sheet comes back under its gains (x1.6, saturation x1.3): a fern 0.39, a dogwood 0.27 with
            //     next to no blue, beside asphalt the beam reads at 0.09. The unlit night was judged so; the beam was not.
            //   * THE LIGHT. A two-sided leaf's normal is turned to the eye, the eye stands behind the lamps, and the beam's facing is
            //     all or nothing: every leaf took the whole beam, and one that looks up the lift meant for dark asphalt besides.
            // So the light of beams and street lamps, and only that, falls on the leaf's own colour (lbC below: the day's rule where it
            // holds, else the sheet without its gains, no leaf over a real leaf's ceiling), by the way each leaf faces, in the shade of
            // its own clump. What the sky and the moon light is not touched: an unlit wood is the same picture, bit for bit. All of it
            // rides on _PSXHeadNight (0 by day and through sunset and dawn), and its colour is the same rule at every hour: no step.
            // Foliage = the leaves with the foliage light, and what the forest (or LeafBeam) gives a crown frame and cuts out.
            float4 _PSXLeafBeam;    // x 1 = on (0 = as it was), y the ceiling of a green leaf's luminance, z of a dry or turned one, w the share of a clump's light that does not ask how a leaf faces
            float4 _PSXLeafBeam2;   // x the gain under the ceiling, y the saturation kept, z the clump's own shade, w how much of the sheets' own difference stays (a pale fern, a dark laurel: the day's rule brings them all to one level)
            #define FOL_LW          float3(0.2126, 0.7152, 0.0722)
            #define FOL_SHELL_TOP   22.0    // the tallest far crown (m over the land)
            #define FOL_RISE_FROM   1400.0  // the far crowns stand up over this stretch, behind the tree cards
            #define FOL_RISE_TO     1900.0
            #define FOL_PX          3.5     // a far crown spans at least this many pixels (bigger groups farther out)

            /// A fall hue as a mid to late October leaf in the NC mountains has it: the packs' neon orange, scarlet and
            /// lemon brought to russet, burgundy and old gold, each at the luminance of its kind.
            float3 PSXFolFall(float3 hue)
            {
                float3 t = hue / max(max(hue.r, hue.g), 1e-3);
                float y = saturate((t.g / max(t.r, 1e-3) - 0.05) / 0.50);   // 0 a red .. 1 a gold
                float g = lerp(0.135, _PSXFolShade.z, pow(y, 0.85)), b = lerp(0.070, 0.062, y);
                float3 c = float3(1.0, g, b);
                return c * (lerp(_PSXFolTune.x, _PSXFolTune.y, y) / dot(c, FOL_LW));
            }
            /// The dress's broadleaf green, each tree a little yellower or bluer than the next (rnd its own number).
            float3 PSXFolGreen(float rnd)
            {
                float v = frac(rnd * 13.7 + 0.61) - 0.5;
                float3 c = _PSXFolGreen.rgb * (1.0 + v * float3(0.34, 0.0, -0.20));
                return c * (_PSXFolGreen.w / max(dot(c, FOL_LW), 1e-3));
            }
            /// How far a leaf has turned, 0 green .. 1 its fall colour: the calendar's phase, the tree's own number, and
            /// its place - the top and the outside of a crown turn first, branch by branch.
            float PSXFolTurn(float rnd, float up, float n)
            {
                float pk = saturate(_PSXFallPhase.y * 2.0);
                float t = lerp(-0.45, _PSXFolShade.w, pk) + frac(rnd * 5.31 + 0.17) * 1.05 - 0.15 + (up - 0.5) * 0.55 + (n - 0.5) * 0.75;
                return smoothstep(0.05, 0.60, t);
            }
            /// A leaf's colour this dress: hue its species' (linear), turns 1 = it turns in fall.
            float3 PSXFolLeaf(float3 hue, float turns, float rnd, float up, float n)
            {
                float3 green = PSXFolGreen(rnd);
                if (_PSXFol.y < 2.5 || turns < 0.5) return green;
                float3 f = PSXFolFall(hue);
                float v = frac(rnd * 13.7 + 0.61) - 0.5;
                f *= 1.0 + v * float3(0.10, 0.22, 0.0) + (n - 0.5) * float3(0.05, 0.30, 0.0);
                // between green and gold a leaf is yellow-green, never grey: mixed in light, then the lerp's own way
                float3 c = lerp(green, f, PSXFolTurn(rnd, up, n));
                // late fall: brown and thin
                float late = saturate(_PSXFallPhase.y * 2.0 - 1.0);
                return lerp(c, float3(0.105, 0.052, 0.022), late * 0.75);
            }

            /// The far crowns at a height h (m over the land) of one size (cell, m), shrunk by grow (0..1: a size coming in or
            /// going out): the best crown found so far in res (xy the offset in radii, z its number, w how far inside it the
            /// point is) and foot (xz). h < 0: seen on the land itself, the whole dome.
            void PSXFolCrownAt(float2 w, float cell, float h, float grow, inout float4 res, inout float4 foot)
            {
                if (grow <= 0.02) return;
                float2 g = w / cell, gi = floor(g), gf = g - gi;
                [unroll] for (int cj = -1; cj <= 1; cj++)
                [unroll] for (int ci = -1; ci <= 1; ci++)
                {
                    float2 o = float2(ci, cj);
                    float2 hs = PSXCanopyHash2(gi + o + cell * 3.7);
                    float2 c = o + 0.14 + 0.72 * hs;
                    float id = frac(hs.x * 31.7 + hs.y * 17.3);
                    float r = (0.52 + 0.26 * frac(hs.x * 13.17 + hs.y * 7.31)) * grow;
                    float2 d = (gf - c) / r;
                    float top = FOL_SHELL_TOP * (0.58 + 0.40 * id), mid = top * 0.55;
                    float v = h < 0.0 ? 0.0 : saturate((h - mid) / (top - mid));
                    float inn = 1.0 - v * v - dot(d, d);
                    if (inn > res.w) { res = float4(d, id, inn); foot = float4(c.x + gi.x, top, c.y + gi.y, cell); }
                }
            }

            /// The graded colour (luminance kept apart from chroma, then a warmth tilt).
            float3 PSXFF2GradeCol(float3 c)
            {
                if (_PSXFF2Grade.x <= 0.0) return c;   // never pushed: as it was
                float l = dot(c, float3(0.2126, 0.7152, 0.0722));
                c = max(lerp(l.xxx, c, _PSXFF2Grade.y), 0.0) * _PSXFF2Grade.x;
                return c * float3(1.0 + 0.12 * _PSXFF2Grade.z, 1.0, 1.0 - 0.12 * _PSXFF2Grade.z);
            }
            // THE DETAIL'S EDGE (StageCulling, a stage with a horizon): everything
            // but the land dissolves between x and y metres from the eye, on the
            // screen-door pattern, so nothing pops where its layer stops being
            // drawn - the land behind it is already there. Zero = off (every
            // other scene, every other platform).
            float4 _PSXDetailFade;
            // CITY POP-IN (CityTileFade.cs): the fade table, 32 x 32 tiles
            // wrapped (texel = tile mod 32; point, repeat). r: a live tile's
            // buildings in, its proxies out; g: its objects in; b: its tree
            // frame in; a: its proxies in (0: the tile draws its own buildings
            // out to the far plane). _PSXTileFadeOn.x: 1 while the proxies draw.
            sampler2D _PSXTileFadeTex;
            float4 _PSXTileFadeOn;
            #include "PSXRendererBits.cginc"
            // this draw's mode: its material's (a proxy's, a skyline copy's) or its renderer's own (a tile's)
            float PSXTileFadeMode() { return max(_TileFade, (float)(PSXRendererBits() & PSX_BITS_FADE)); }
            // THE FLICKER FINDER (Editor/CityFlickerFinder.cs, city-popin): a
            // global switch and, per renderer x submesh, its flat ID colour
            float _PSXIdOn;
            float4 _PSXIdCol;
            // THE FAR LAND'S LOOK (CityFar): its colours, measured off the
            // city's own textures; a far-land vertex's UV says which (x the
            // woods' share, y the pines' share of the woods; x 2 a road). Set
            // only on the far land's copies (Vector properties, linear), whose
            // _SkyFarLand is 2 (1 = a far TREE card: the clip, no tint).
            // _FarBump.x: a whole wood's crowns stand this high over the land,
            // from _FarBump.y metres out to all of it by _FarBump.z (inside
            // that the far trees are the woods; their cards stand on the land).
            // THE FAR LAND'S COVER (city perf round 1, CityFar.LandCover): the
            // roofs' and the water's measured colours; a node's y packs the
            // buildings' and the pavement's shares of its square in eighths
            // over the pines' share (y = pine + 2 (bld + 8 pav)), x 3 a lake
            // THE TERRAIN DETAIL (TerrainDetail.cs; the GT4 study, gap 4): a
            // luminance-only sheet, one class per channel at mean 0.5, read at
            // a world-space repeat and multiplied into the albedo near the eye.
            // _PSXDetailParams: x 1 / repeat (m), y fade start (m), z 1 / fade
            // span, w on (the TEXTURES row's ENHANCED). Globals.
            sampler2D _PSXDetailTex;
            float4 _PSXDetailParams;
            // THE FAR SKYLINE (Uptown B4, 2026-10-04; CitySkyline.cs). The
            // camera's far plane stops at 500 m and the world fades just
            // before it; the skyline's towers stand kilometres out. Past the
            // fade start A each vertex is moved in ALONG ITS OWN LINE OF
            // SIGHT to A + (B - A)(1 - e^-(d - A)/(B - A)), B just inside the
            // far plane: the same pixel, the depth squeezed but still in
            // order (and never deeper than the real point, so a tile's own
            // copy of a fading tower stays behind it). Its haze is by the
            // REAL distance, 1 - e^-(d / _Skyline), toward the horizon colour
            // the world's edge fades to - not the edge fade itself.
            #define SKYLINE_FAR        0.997  // the far plane's share the fade runs to (CitySkyline.FarShare)
            #define SKYLINE_BAND       0.70   // B: this far into the world's edge fade, where the fade
                                              //   is about half (CitySkyline.BandShare). The world's last
                                              //   metres are mostly sky colour; a far tower drawn behind
                                              //   them was cut to a sliver by faded treetops
            // THE FAR TAIL (owner, 2026-10-16: distant buildings "flicker in and
            // out of constantly overlapping layers"). The squeeze alone ran out
            // in a few spans: by clear night the band is 400-469 m, and every
            // tower past ~1 km landed within a millimetre of 469 m - one depth
            // for the whole skyline, so which tower won a pixel was float
            // noise, frame to frame. Now the exponential has 70% of the band
            // and the last 30% is a log TAIL that starts where it runs out
            // (6 of its spans) and reaches the band's end at SKYLINE_TAIL_TO:
            // towers ~6 m apart in distance at 1 km keep their order, ~13 m at
            // 2 km, ~21 m at 3 km (one 24-bit depth step at 470 m). Still
            // never deeper than the real point (CitySkyline.Squeeze, the same).
            #define SKYLINE_TAIL       0.30   // the band's share given to the far tail
            #define SKYLINE_TAIL_FROM  6.0    // the tail starts this many squeeze spans past A
            #define SKYLINE_TAIL_C     400.0  // the tail's log knee, metres
            #define SKYLINE_TAIL_TO    9000.0 // the tail reaches the band's end here, metres
            // THE SKYLINE'S OWN DEPTH (owner, 2026-10-17, a live video on PC:
            // the crowns and tower tops "flickering layers" still). The band
            // is 400-469 m of a 24-bit buffer whose near plane is 0.25 m:
            // ~1,800 steps for every tower from 400 m to 9 km, so at 1 km any
            // two faces of one tower closer than ~5 m in depth (a crown on its
            // roof, a fin on its band, a tier on its outline) tied, and which
            // won was rounding, frame to frame. No squeeze can fix that, so
            // the skyline is drawn FIRST, in three draws of one mesh
            // (CitySkyline: queues 1985, 1987, 1988, before the world; the far
            // city's lights draw at 1986, in the depth draw 1 wrote):
            //   1 colour, depth by the REAL distance over its own range,
            //     SKYLINE_OWN_NEAR..FAR (1.2 cm a step at 1 km): the towers
            //     cover each other as they really stand;
            //   2 no colour, depth set to the far plane wherever they drew;
            //   3 no colour, the squeezed depth (the nearest of them) - what
            //     the world, the beacons and the sky then meet, as before.
            // The same pixels in all three (only z differs), so 2 and 3 reach
            // exactly what 1 drew. The world draws after and covers what it
            // stands in front of; the sky draws only where nothing did.
            #define SKYLINE_OWN_NEAR   5.0
            #define SKYLINE_OWN_FAR    40000.0
            #if defined(UNITY_REVERSED_Z)
                #define SKYLINE_FAR_CLIP   0.0    // the far plane's clip z / w (UNITY_NEAR_CLIP_VALUE's partner)
            #else
                #define SKYLINE_FAR_CLIP   1.0
            #endif

            float4 _PSXLightDir;    // xyz = direction TO light (world)
            fixed4 _PSXLightColor;
            fixed4 _PSXAmbient;
            // The ambient for faces that look UP: the hour's own sky colour
            // at the ambient's brightness (PSXGlobals.skyAmbient). Equal to
            // _PSXAmbient in any scene that never applied an hour.
            fixed4 _PSXSkyAmbient;
            fixed4 _PSXFogColor;
            float _PSXFogNear;
            float _PSXFogFar;
            // Bends the band so it closes late instead of evenly;
            // see PSXGlobals.fogCurve. Floored at 1 in the maths
            // below, so an unset global (0) is the old straight ramp.
            float _PSXFogCurve;
            float _PSXSnap;         // 1 = vertex snapping on
            // How wet the world is this hour (rain 1, fog, snow, and damp
            // clear nights) and how night-time it is, both 0..1: pushed every
            // frame by PSXGlobals from the fields TimeOfDay writes. Uniforms
            // ONLY - never properties (see _Wet) - and 0 in any scene that
            // never applied an hour, which is what keeps indoors dry and dark-
            // windowed.
            float _PSXWetness;
            float _PSXGroundWet;     // (weatherlayers-1223) the GROUND layer's own water, 0..1
            static float patchSnow = 0.0;   //   ...and where a patch of snow lies on it
            float _PSXNight;
            float _PSXRoadEven;      // 1: concrete and asphalt take the city night's UNLIT light closer together (NightDark.RoadEven)
            float4 _PSXCityBounce;   // the lit city's bounce on a facade (StreetLights.Field.cs), 0 off it
            // 1 once an hour has been applied (TimeOfDay.Apply): the shoulder
            // and the per-pixel sun. 0 = the old vertex clamp, bit for bit.
            float _PSXSunModel;
            float _PSXPaintLamp;   // (BLDGCLT 12-22) 1: a painted surface (_HouseTint) keeps its paint under the lamps and the headlights (CityWorld)

            // THE SHOULDER (the DAY PASS in the header). Linear light. Up to
            // the toe nothing changes; above it the light approaches
            // TOE + SPAN and never arrives. 0.80 / 0.50: a noon road (raw
            // 1.95) lands at 1.25, a wall square-on to an afternoon sun at
            // 1.2 in the red and 1.0 in the blue - gold, where the clamp had
            // it white - and everything that was under 0.8 is where it was.
            #define WORLD_TOE          0.80
            #define WORLD_SPAN         0.50
            // The shadow map and the sun in the haze. After _PSXLightDir.
            // This shader draws the WORLD the cars' shadows land on (the
            // cars' own map treats it as never in that map: PSXCarShadow).
            #define PSX_WORLD_RECEIVER
            #include "PSXSunShadow.cginc"
            #include "PSXShower.cginc"

            // LEAF LIGHT (leaflight, 2026-11-27; RainLook.LeafLight, LAB "TREES: SUN AND SHADE", _PSXLookOff2.w 0 = on).
            // The owner: "The tree leaves are the same color top to bottom. Like they all have the exact same light on
            // all parts." Measured on his five photographs (scratchpad leaflight): inside one sunlit crown the bright
            // tenth of the leaves is 16-24x the dark tenth, the top third 1.4-1.9x the bottom third, the leaves 0.6x the
            // road; the game's crowns were lit almost evenly - a wrap of 0.55 round every leaf, the sky from every side,
            // a share of sun and sky let THROUGH the canopy onto every leaf, and every far card (all of a tree past
            // 240 m) lit by ONE normal. Here each leaf is lit PER PIXEL by where it sits in its CROWN, the same model
            // for the mesh tree and for its far card (the card's pixel is put back on the crown's sphere), so a tree
            // looks the same at every distance:
            //   q       the leaf in the crown's own frame (a spheroid round the trunk, 0 at its centre, 1 at its shell)
            //   sun     through the crown: exp(-density x the leaf's path out of the spheroid toward the sun) - the sun
            //           side lit, the far side and the core in the crown's own shade - times the leaf's facing; less
            //           low on the crown (the neighbours' crowns, more at a low sun), each tree its own share of a
            //           neighbour's shade (its own number: the same near and far), next to none at a grazing sun
            //   shade   the light let through and between the sunlit leaves, in the LEAVES' colour (not the sky's blue)
            //   through light through the leaf where the eye looks toward the sun, at the crown's rim
            //   sky     a crown's leaf sees part of the sky: from above by how much it faces up, less inside and low down
            // Day only: at night (_PSXNight 1) the vertex light is used as it was, bit for bit.
            #define LEAF_H_M        15.0    // a tree's height per unit of its instance's scale (NatureManufacture's are 12-20 m)
            #define LEAF_CY         0.60    // the crown's centre, a share of the height
            #define LEAF_RX         0.30    // its half width, a share of the height
            #define LEAF_RY         0.36    // its half height
            #define LEAF_BOX_GROW   1.10    // (round 2) the leaf bounds' half sizes to the spheroid's (a box's corners lie past its inscribed spheroid)
            #define LEAF_WRAP       0.10
            #define LEAF_AMB_LO     0.85    // (round 3) the shade's light under a sun 37 degrees up and lower ...
            #define LEAF_AMB_HI     2.60    // ... and under a sun 68 degrees up (noon on Blue Ridge)
            #define LEAF_SUN_LO     0.85    // the lit side's, the same
            #define LEAF_SUN_HI     1.10
            #define LEAF_CARD_SUN   1.15    // (round 4) a far card's sun: its leaves at every depth catch the sun's glints its mesh shows (far/near 0.74 -> the haze's 0.84)
            #define LEAF_CARD_MID   0.70    // (round 3) a far card's pixel: the mid-plane leaf's share of its sun
            #define LEAF_DENS       0.60    // the crown's leaf density: the sun through a crown's whole width (2 units) x exp(-2.8)
            #define LEAF_CORE_SKY   0.25    // the sky reaching a leaf at the crown's centre, 1 at the shell
            #define LEAF_LOW_SKY    0.35    // the sky at the foot of the crown, 1 at its top
            #define LEAF_THRU       0.65    // light through a leaf straight toward the sun
            #define LEAF_CARD_CORE  0.88    // a far card's crown: the mean core term its mesh's SEEN leaves take
            #define LEAF_GAIN       1.50    // the sunlit side's gain (a leaf square to the sun at the shell)
            #define LEAF_BARK_SKY   0.50    // (round 2) a trunk's sky under the canopy
            #define LEAF_BARK_SUN   0.35    // and its sun through the canopy, past the shadow map
            #define LEAF_ALBEDO_CUT 0.30    // (round 2) by day the leaf colour gains' lift taken out (the rows TREE COLOUR / NO GLOW inert)
            #define LEAF_BACK_SKY   0.30    // (round 2) the sky left on a crown seen against a low sun
            #define LEAF_SKY_SEEN   0.30    // the share of the sky a crown's leaf sees (the rest is its crown and its neighbours); a road sees it all
            #define LEAF_FAR_SHADE  0.25    // the share of trees standing in a neighbour's shade (sun x LEAF_NBR_SUN), more at a low sun
            #define LEAF_NBR_SUN    0.45
            #define LEAF_BOUNCE     0.020    // the sun let through and between the leaves into a crown's shade: it takes the LEAVES' colour
                                            // (his photographs: shaded leaves deep red and copper, sat 0.78-0.83, never blue-grey)

            // sunL, ambL out: the leaf's sun and sky light (the hour's colours in them; the shadow map still acts on sunL).
            // wpos the pixel, nLeaf its face's normal, crown xyz the tree's foot (w its height in m; 0 = no crown frame:
            // a merged card mesh, lit as the mean of a crown), card 1 = a far card turned to the eye, rnd the tree's number.
            // (leaflight round 2) THE TERMS APART for the tools' false-colour pass (_PSXLeafDiag, Editor only):
            // [0] the crown's own shade (selfT, or the map where it reaches), [1] the facing, [2] the sky share,
            // [3] the neighbours (nbr x tree), [4] the light through, [5..7] the frame (shell r, height hN, has a frame)
            static float gLeafDbg[8];
            float _PSXLeafDiag;
            float _PSXBareDress;      // (round 3) MeshForest: 1 = the broadleaves are bare this dress (no crown shade on bark)
            float _PSXTrunkLine;      // (trunkline-1224) FoliageLook.TrunkLine: 1 = the shade of leaves ends unevenly on a stage tree's bark; 0 = the straight line
            // the noise's reach up and down the ray (m); the ramp from lit to shaded (m), near the eye and per metre away from it (the
            // noise is steep: without the ramp its edge would crawl from pixel to pixel); where (m) its fine half and then all of it is
            // gone: a trunk half a metre thick is 12 pixels wide at 40 m and 4 at 120
            #define TRUNK_EDGE_M     1.7
            #define TRUNK_EDGE_SOFT  0.30
            #define TRUNK_EDGE_SOFT_PER_M 0.022
            #define TRUNK_EDGE_FAR_SOFT 2.0
            #define TRUNK_EDGE_FINE  float2(25.0, 60.0)
            #define TRUNK_EDGE_NEAR  40.0
            #define TRUNK_EDGE_FAR   120.0
            // (leaflight round 2) THE SUN'S SHADOW MAP ON A LEAF: leaf on leaf, tree on tree, near the eye. PSXSunShadow
            // gives a cutout receiver no shade from leaves (a tree card in its own shadow); here a crown's leaf takes it,
            // tested a little toward the sun (LEAF_MAP_LIFT: past its own card's plane, so a crown is not acne) and
            // through the leaves at LEAF_MAP_THRU. Only the LEAF channel: the solids are PSXSunShadow's already.
            // w out: how much to trust it (the map's strength and rim, faded out by LEAF_MAP_FAR to the crown's model).
            #define LEAF_MAP_LIFT   1.20
            #define LEAF_MAP_THRU   0.10
            #define LEAF_MAP_NEAR   100.0
            #define LEAF_MAP_FAR    150.0
            float PSXLeafMapVis(float3 wpos, float eyeDist, out float w)
            {
                w = 0.0;
                float strength = _PSXShadowParams.x;
                if (strength <= 0.001) return 1.0;
                float3 L = normalize(_PSXLightDir.xyz);
                float3 s = mul(_PSXShadowMatrix, float4(wpos + L * LEAF_MAP_LIFT, 1.0)).xyz;
                float2 fromMid = abs(s.xy - 0.5) * 2.0;
                float rim = saturate((1.0 - max(fromMid.x, fromMid.y)) * PSX_SHADOW_RIM);
                if (rim <= 0.0 || s.z >= 1.0 || s.z <= 0.0) return 1.0;
                float res = _PSXShadowParams.y;
                float2 tt = s.xy * res - 0.5;
                float2 f = frac(tt);
                float2 uv0 = (floor(tt) + 0.5) / res;
                float st = 1.0 / res;
                float z = s.z - _PSXShadowParams.w;
                float a = lerp(LEAF_MAP_THRU, 1.0, step(z, PSXShadowTexel(_PSXShadowMap, uv0).y));
                float b = lerp(LEAF_MAP_THRU, 1.0, step(z, PSXShadowTexel(_PSXShadowMap, uv0 + float2(st, 0.0)).y));
                float c = lerp(LEAF_MAP_THRU, 1.0, step(z, PSXShadowTexel(_PSXShadowMap, uv0 + float2(0.0, st)).y));
                float d = lerp(LEAF_MAP_THRU, 1.0, step(z, PSXShadowTexel(_PSXShadowMap, uv0 + float2(st, st)).y));
                w = strength * rim * (1.0 - smoothstep(LEAF_MAP_NEAR, LEAF_MAP_FAR, eyeDist));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            void PSXLeafLight(float3 wpos, float3 nLeaf, float4 crown, float card, float rnd, float mapVis, float mapW, float2 cardUV, out float3 sunL, out float3 ambL, out float bounce)
            {
                float3 L = normalize(_PSXLightDir.xyz);
                bool folL = _PSXFol.x > 0.5 || _PSXLeafFill > 0.0;   // (the light of a real wood: FOLIAGE LOOK's stages, or the row's own fill)
                float3 eye = _WorldSpaceCameraPos;
                float3 vDir = normalize(wpos - eye);
                float H = max(crown.w, 1.0);
                float3 rel = wpos - crown.xyz;
                // (round 2) the species' own crown (MeshForest: its leaves' bounds) where it is known
                float cy = LEAF_CY, rx = LEAF_RX, ry = LEAF_RY;
                if (_PSXCrownBox.y > 0.0) { cy = _PSXCrownBox.x; rx = _PSXCrownBox.y * LEAF_BOX_GROW; ry = _PSXCrownBox.z * LEAF_BOX_GROW; }
                float3 q = float3(rel.x / (rx * H), (rel.y - cy * H) / (ry * H), rel.z / (rx * H));
                float hN = saturate(rel.y / H);
                float3 q0 = q; float isCard = 0.0;
                if (crown.w <= 0.0 && cardUV.x >= 0.0)
                {
                    // (round 4) A CITY TILE CARD (CityTrees: two crossed cards a tree, each wearing one cell of a 4 x 4
                    // atlas, the cell's bottom at the tree's foot and its top at the crown's): its own crown frame from
                    // its UV - across the cell = across the crown, up the cell = up the tree - put back on the crown's
                    // sphere as a far card is. No data baked: the frame is the cell the card already wears.
                    float cu = frac(cardUV.x * 4.0) * 2.0 - 1.0, cv = frac(cardUV.y * 4.0);
                    float3 e = -vDir; e.y = 0.0; e = normalize(e + float3(1e-4, 0.0, 0.0));
                    float3 side = float3(-e.z, 0.0, e.x);
                    // (trees-1214 round 4) a CONIFER's cell: its crown is the top of the tree, not its middle. A card material
                    // with its own crown box (_PSXCrownBox: the freeway wall's pine card, CityMeshTrees.WallCardMat) is put on
                    // that crown; every other tile card has none and stays on LEAF_CY / LEAF_RY (cy, ry above: the same crown as before).
                    q = side * cu + float3(0.0, (cv - cy) / ry, 0.0);
                    q0 = q; isCard = 1.0;
                    q += e * sqrt(saturate(1.0 - dot(q, q)));
                    hN = cv;
                }
                else if (crown.w <= 0.0)
                {
                    // no frame: the crown's mean as the eye sees it (the TREE MATCH normal), its mean height
                    q = normalize(-vDir * 0.6 + float3(0.0, 0.5, 0.0));
                    hN = 0.65;
                }
                else if (card > 0.5)
                {
                    // a far card stands through the trunk, square to the eye: the pixel back onto the crown's sphere
                    float2 te = eye.xz - crown.xz;
                    float3 e = float3(te.x, 0.0, te.y) * rsqrt(max(dot(te, te), 1e-6));
                    q -= e * dot(q, e);
                    q0 = q; isCard = 1.0;
                    q += e * sqrt(saturate(1.0 - dot(q, q)));
                }
                // (foliage-look) a small plant (a fern, a sapling, a grass tuft under 2.5 m) is no crown: no foot in its own
                // shade, no neighbours' crowns round its top - the shadow map and the wood's shade are its light
                float folSmall = folL && crown.w > 0.0 ? 1.0 - smoothstep(2.5, 6.0, crown.w) : 0.0;
                hN = lerp(hN, 0.80, folSmall);
                float r = length(q);
                float3 cN = q / max(r, 1e-4);
                if (folSmall > 0.0) cN = normalize(lerp(cN, normalize(nLeaf * 0.5 + float3(0.0, 0.75, 0.0)), folSmall));
                // the mesh's own leaf normal a little (its cards' tilt), never on a far card (one normal there)
                float3 nL = (crown.w > 0.0 && card < 0.5) ? normalize(cN * 0.8 + nLeaf * 0.2) : cN;
                float shell = (crown.w > 0.0 && card < 0.5) ? smoothstep(0.25, 1.0, r) : LEAF_CARD_CORE;
                if (crown.w <= 0.0) shell = LEAF_CARD_CORE;
                // (trees-1214 round 4) a tile card with its own crown box AND a depth (_PSXCrownBox.w > 0: the freeway wall's pine card,
                // an open crown the eye sees INTO): the core term by where the pixel is across its crown - dark at the trunk, full at
                // the rim - as a mesh's leaf takes it by its place in its crown (for a tile card _PSXCrownBox.y is the crown's half width as a
                // share of the CELL's half width). Every other card has no depth (w 0) and is not touched.
                if (crown.w <= 0.0 && cardUV.x >= 0.0 && _PSXCrownBox.y > 0.0 && _PSXCrownBox.w > 0.0)
                    shell = lerp(LEAF_CARD_CORE, smoothstep(0.25, 1.0, length(float2(length(q0.xz) / max(_PSXCrownBox.y, 0.05), q0.y))), saturate(_PSXCrownBox.w));
                // (foliage-look round 2) a roadside wood is mostly seen from its shaded side: with no sun at all there it stood
                // a third darker than the same species across the valley
                float leafWrap = folL ? _PSXFolWrap : LEAF_WRAP;
                float sd = saturate((dot(nL, L) + leafWrap) / (1.0 + leafWrap));
                // THE CROWN'S OWN SHADE: the sun's path from the leaf out of the crown toward the sun (a spheroid of
                // leaves): a leaf on the sun's side has none of it, one on the far side or deep inside the whole chord
                float qL = dot(q, L), qq = dot(q, q);
                float disc = qL * qL - (qq - 1.0);
                float path = qq <= 1.0 ? (-qL + sqrt(max(disc, 0.0))) : ((qL < 0.0 && disc > 0.0) ? 2.0 * sqrt(disc) : 0.0);
                float leafDens = folL ? LEAF_DENS * _PSXFolLight.z : LEAF_DENS;
                float selfP = exp(-leafDens * path);
                // (round 3) A FAR CARD'S PIXEL IS A COLUMN OF LEAVES, not only its front one: the mesh shows the eye
                // leaves at every depth through its gaps (the round-2 approach: a card's front point alone gave the
                // far forest 0.16 of the facing where its mesh had 0.39, the far wall 2.5 times darker). Its sun is the
                // front leaf's and the mid-plane leaf's, LEAF_CARD_MID of the latter.
                if (isCard > 0.5)
                {
                    float r0 = max(length(q0), 1e-4);
                    float sd0 = saturate((dot(q0 / r0, L) + leafWrap) / (1.0 + leafWrap));
                    float qL0 = dot(q0, L), qq0 = dot(q0, q0);
                    float disc0 = qL0 * qL0 - (qq0 - 1.0);
                    float path0 = qq0 <= 1.0 ? (-qL0 + sqrt(max(disc0, 0.0))) : ((qL0 < 0.0 && disc0 > 0.0) ? 2.0 * sqrt(disc0) : 0.0);
                    sd = lerp(sd, sd0, LEAF_CARD_MID);
                    selfP = lerp(selfP, exp(-leafDens * path0), LEAF_CARD_MID);
                }
                // (foliage-look) a leaf in a leaf's shadow still has a share of the sun that comes between and through them
                if (folL) { mapVis = lerp(_PSXFolLight.w, 1.0, mapVis); selfP = lerp(selfP, 1.0, folSmall); shell = lerp(shell, 0.9, folSmall); }
                // (round 2) near the eye the shadow map patterns a crown, it does not decide its level: past its reach the same
                // crown is lit by the model alone, and a near tree was a third darker than its kind at 140 m
                float selfT = lerp(selfP, mapVis, mapW * (folL ? _PSXFolShade.x : 1.0));
                // the low sun: the lower crown in the neighbours' shade, the forest lit at its tops
                float lowSun = 1.0 - smoothstep(0.08, 0.65, L.y);
                float nbr = lerp(1.0, smoothstep(0.15, 0.95, hN), lerp(0.35, 1.0, lowSun));
                // one tree in sun, the next in a neighbour's shade (its own number: the same at every level)
                float inShade = step(frac(rnd * 5.17 + 0.43), LEAF_FAR_SHADE * (0.6 + 0.8 * lowSun));
                float tree = lerp(1.0, LEAF_NBR_SUN, inShade);
                // and a sun at the horizon reaches next to none of a forest's leaves through the others
                float grazing = lerp(0.12, 1.0, smoothstep(0.0, 0.35, L.y));
                // light THROUGH the leaf: looking toward the sun, strongest at the crown's rim (thin there)
                float VL = saturate(dot(vDir, L));
                float rim = 1.0 - abs(dot(cN, -vDir));
                float thru = VL * VL * VL * VL * (0.2 + 0.8 * rim * rim) * LEAF_THRU;
                // (round 2) the facing at its full range: the crown's far side has no sun (it had 0.55 of it - with the sky
                // and the bounce that was round 1's flat crown: a spread of 3 where his photographs read 16-24)
                float sunK = (selfT * sd + thru * shell) * nbr * tree * grazing * LEAF_GAIN * lerp(1.0, LEAF_CARD_SUN, isCard);
                float shSun = PSXShowerSunK(wpos.xz);     // (weatherlayers-1223) a shower's cloud over it or not
                sunL = _PSXLightColor.rgb * (sunK * shSun);
                // the shade's own light: the sun through and off the sunlit leaves round it (a share of the sun's
                // luminance; the caller tints it by the leaf's colour), none where the leaf is in the sun itself
                bounce = shSun * dot(_PSXLightColor.rgb, float3(0.2126, 0.7152, 0.0722)) * LEAF_BOUNCE * (1.0 - selfT) * grazing * lerp(0.6, 1.0, shell);
                // the sky: the sky's colour from above, the plain ambient from the side and below (as every surface),
                // less inside the crown and low on it
                float up = saturate(cN.y * 0.5 + 0.5);
                // (round 2) a crown between the eye and a low sun: the face the eye sees is the one the sky behind it
                // does not light - toward a silhouette (the sky's glow is what the eye sees round it)
                float backK = lerp(1.0, LEAF_BACK_SKY, lowSun * smoothstep(0.3, 0.9, VL));
                float skyK = LEAF_SKY_SEEN * (lerp(LEAF_CORE_SKY, 1.0, shell) * lerp(LEAF_LOW_SKY, 1.0, hN) * lerp(0.45, 1.0, up)) * backK;
                ambL = lerp(_PSXAmbient.rgb, _PSXSkyAmbient.rgb, up) * skyK;
                // (round 3) A HIGH SUN REACHES INTO THE CANOPY: through the gaps between crowns a vertical sun lights the
                // inner and lower leaves a low one cannot (his fall-day photograph: the median leaf half the road, ours
                // a quarter at noon), and the lit side under a sun at 38 degrees is what read 0.95 of the road
                float hiSun = smoothstep(0.60, 0.93, L.y);
                ambL *= lerp(LEAF_AMB_LO, LEAF_AMB_HI, hiSun);
                bounce *= lerp(LEAF_AMB_LO, LEAF_AMB_HI, hiSun);
                sunL *= lerp(LEAF_SUN_LO, LEAF_SUN_HI, hiSun);
                // (foliage-look) the shade a wood really has by day: not a cave (his photographs: the shaded half of a crown
                // a third to a half of the road, ours a tenth)
                // what stands under the canopy (a fern to a 9 m sapling) sees less of the sky than a crown does; a far card
                // shows its lit shell only, its mesh the leaves behind it too: _PSXFol.w brings it to its mesh
                if (folL)
                {
                    // the shade of a SUNLIT wood is filled by its own sunlit leaves; under a grey or a dusk sky there is only
                    // that sky, and a crown is never the brightest thing under it
                    float folSunny = smoothstep(0.6, 3.0, dot(_PSXLightColor.rgb, FOL_LW) / max(dot(_PSXSkyAmbient.rgb, FOL_LW), 1e-3));
                    // (12-17, the built PC129 in rain at noon: the woods read pale mint under a dark sky) a grey sky with the sun high
                    // gives half the share a dusk sky does: picked by picture, PSX_FOL_LIGHT x = 4 / 7 / 11 / 17 in the game, between 7 and 11
                    float folSky = _PSXFolLight.x * lerp(lerp(0.30, 0.14, smoothstep(0.30, 0.60, L.y)), 1.0, folSunny) * (crown.w > 0.0 ? lerp(0.30, 1.0, smoothstep(2.0, 11.0, crown.w)) : 1.0) * lerp(1.0, _PSXFol.w, isCard);
                    folSky = lerp(1.0, folSky, saturate(_PSXFol.x + _PSXLeafFill));   // (no branch here: the D3D compiler overflows its stack on one)
                    ambL *= folSky; bounce *= folSky; sunL *= _PSXFolLight.y * lerp(1.0, _PSXFol.w, isCard);
                    // (round 2) what lights the inside of a sunlit crown came through and off its leaves: warm, not the
                    // sky's blue, which made olive mud of gold
                    float folA = dot(ambL, FOL_LW);
                    ambL = lerp(ambL, folA * float3(1.16, 0.98, 0.72), _PSXFolShade.y * folSunny);
                }
                gLeafDbg[0] = selfT; gLeafDbg[1] = sd; gLeafDbg[2] = skyK; gLeafDbg[3] = nbr * tree;
                gLeafDbg[4] = thru; gLeafDbg[5] = saturate(r); gLeafDbg[6] = hN; gLeafDbg[7] = crown.w > 0.0 ? (card > 0.5 ? 0.5 : 1.0) : 0.0;
            }
            /// (foliage-look) a far crown's leaf under that same light: no shadow map out there, a mesh leaf's path.
            void PSXFolFarLight(float3 p, float3 n, float4 crown, float rnd, out float3 sunL, out float3 ambL, out float bounce)
            {
                PSXLeafLight(p, n, crown, 0.0, rnd, 1.0, 0.0, float2(-1.0, -1.0), sunL, ambL, bounce);
                float lv = lerp(0.88, 1.08, rnd);
                sunL *= lv; ambL *= lv;
            }

            // THE WET ROAD (the NIGHT PASS in the header): its numbers, the
            // land band for a road, the hash and noise its puddles use and
            // the hour's sky (PSXSkyReflect.cginc) - in one include, because
            // the "PSXWetSSR" pass below measures the same water.
            #include "PSXWet.cginc"
            // The horizon ring (PSXFogRing.cginc): the fog's colour by bearing.
            // After SkyReflect, whose _PSXSkyRotation it is turned by.
            #include "PSXFogRing.cginc"
            // THE FAR HAZE v2 (PSXFarHaze.cginc): no fog brighter than the sky behind it.
            #define PSX_FARHAZE_FOG
            #include "PSXFarHaze.cginc"
            // THE ROAD SURFACE (asphalt-1221): the HD tier's asphalt, off unless _PSXAsph.x (Scripts/AsphaltLook.cs)
            #include "PSXAsphalt.cginc"
        #ifdef PSX_FACADE
            // THE FACADE'S MATERIALS (Uptown B1b, 2026-10-04). The owner on the
            // B1 facades: "that white coating washed out faded look that cars
            // used to have". The cars' old cause exactly: every texel of the
            // atlas - three curtain walls that are mostly glass, stone and
            // brick with glass windows - was lit as MATTE PAINT, so glass wore
            // whatever the hour's ambient made of a grey texel (silver towers
            // at 0.04-0.07 saturation under a noon sky, brighter than the sky
            // behind them at sunset and dusk) and never the sky it mirrors.
            // Now each pixel answers as its material:
            //   GLASS  the hour's sky (low down the city round it, then the
            //          city) by Schlick, tinted by the glass's own hue, plus
            //          the sun's glint, keeping only FAC_GLASS_DIFF of the
            //          matte light (the room and the frit behind the pane);
            //   METAL  a curtain wall's frames and mullions, and whatever the
            //          vertex alpha's half step marks (crowns, roof shapes,
            //          OSM metal): the matte light under a reflection tinted
            //          by its albedo, and a broad sun highlight;
            //   STONE / BRICK  the matte light as before; their windows glass.
            // Which is which: the column (vertex alpha) and the texel. On a
            // curtain wall the dark texels are panes and the bright ones
            // frames; on stone and brick the dark AND colourless texels are
            // windows (brick is dark too, but red). The far mips average a
            // column toward its own material, so a distant tower keeps it.
            #define FAC_GLASS_F0        0.12   // a curtain wall's coated glass, face-on
            #define FAC_WIN_F0          0.06   // a punched window in stone or brick
            #define FAC_GLASS_DIFF      0.55   // what a pane keeps of the matte light (the pane as painted)
            #define FAC_GLASS_TINT      0.85   // how much the glass's own hue colours what it mirrors
            #define FAC_GLINT           1.50   // the sun in the glass...
            #define FAC_GLINT_POW       400.0  // ...a few degrees across
            #define FAC_METAL_REFL      0.45   // a frame's or crown's reflection share (in its albedo's colour)
            #define FAC_METAL_SPEC      0.40   // the sun's highlight on metal...
            #define FAC_METAL_POW       24.0   // ...a broad one
            #define FAC_SKY_LOD         1.5
            #define FAC_PANE_PATTERN    6.0    // no two panes sit quite flat: the reflection follows the painted pane (0.5 + this x its luminance)
            #define FAC_CITY_TOP        0.12   // R.y: below this a tower mirrors the city round it, above it the sky
            #define FAC_CITY_HAZE       0.35   // how much of the sky's haze lies over that city
            #define FAC_WORLD_CITY      0.16   // the city's walls, linear albedo, lit by the hour...
            #define FAC_CITY_SUN        0.70   // ...and by the sun where the ray meets their sunny side
            #define FAC_GROUND_K        2.5    // how fast a downward reflection reaches the ground
            #define FAC_WORLD_GROUND    0.10   // the ground below, linear albedo (roofs, streets, trees)
            #define FAC_DAY_SKY_EXPOSE  0.50   // by day the sky in the glass takes this share of the exposure gap (PSX/CarPaint)
            float4 _PSXPaintWorld;  // x: 1 at a sunlit or low-sun hour (TimeOfDay.Apply), else 0
            // THE SKYLINE PASS (2026-10-29), the owner's daytime aerial of
            // uptown from the stadium side: our towers "mostly dark grey/brown
            // boxes", his "WHITE/CREAM stone towers and LIGHT blue/teal glass".
            // Measured at the photograph's pose (Editor/SkylineMatchShots.cs):
            // its glass (550 S Tryon) linear Y 0.22, ours 0.047 at noon and
            // 0.061 with the photograph's own afternoon sun - glass 4x dark at
            // any hour - while the stone towers matched it under that sun
            // (0.20 vs 0.20) and fell to a third at noon, their west faces in
            // the shade. Three causes, by day only (the night is as shipped):
            //   * THE CITY'S DAY BOUNCE. A wall's light was the sky's fill
            //     (cut to 0.35 for the harsh sun) and the sun. A wall in a city
            //     also sees the sunlit street and the sunlit walls across it -
            //     its lower half-sky - and in the shade that is most of its
            //     light: about 15% of a level road's in clear air (half the
            //     sky's 12% plus a fifth of the ground's light), ours 12.7%.
            //     FAC_DAY_BOUNCE puts it back on the facades (the roads, cars
            //     and the owner's shadow calibration untouched).
            //   * THE MIRRORED HORIZON. Below FAC_CITY_TOP (7 degrees up) a pane
            //     mirrored "the city", the dark walls a street-level ray meets -
            //     but a pane 100 m up a tower looks over most of the city to
            //     the horizon's sky. Now the city's band thins with the pane's
            //     height (FAC_CITY_CLEAR_*), and the city it does mirror is lit
            //     with its own bounce under more of the day's haze.
            //   * THE GLASS ITSELF. A curtain wall of coated glass reflects a
            //     fifth to a third of the light by day (FAC_GLASS_F0_DAY), and
            //     its reflection is less tinted than the pane's body seen
            //     through it (FAC_GLASS_TINT_DAY; 0.35 measured too grey
            //     against the photograph's blue glass, 0.60 kept it).
            // PSX_FACDAY=0 (PSXGlobals: _PSXFacDayOff) is the city as it was.
            #define FAC_DAY_BOUNCE      0.075  // the city's albedo x a wall's view of it (lower half-sky)
            #define FAC_GLASS_F0_DAY    0.28   // a curtain wall's coated glass face-on, by day (reflective coated: 0.2-0.4)
            #define FAC_GLASS_TINT_DAY  0.60   // how much the glass's hue colours what it mirrors, by day
            #define FAC_CITY_CLEAR_FROM 25.0   // a pane this high (m) still mirrors the city's band...
            #define FAC_CITY_CLEAR_TO   120.0  // ...and from this high only the horizon's sky above level
            #define FAC_CITY_HAZE_DAY   0.55   // the day's haze over the mirrored city
            float _PSXFacDayOff;
            // A column's entry in the material's two tables (0..15, whole), picked by its bits
            float PSXFacHDOn(float c)
            {
                float4 v = c < 7.5 ? (c < 3.5 ? _FacadeHDOn0 : _FacadeHDOn1) : (c < 11.5 ? _FacadeHDOn2 : _FacadeHDOn3);
                float k = c - 4.0 * floor(c * 0.25);
                return k < 1.5 ? (k < 0.5 ? v.x : v.y) : (k < 2.5 ? v.z : v.w);
            }
            float4 PSXN4FacMean(float c)
            {
                float h = floor(c * 0.5);
                bool b0 = c - 2.0 * h > 0.5;
                float4 a0 = b0 ? _PSXN4FacMean1 : _PSXN4FacMean0, a1 = b0 ? _PSXN4FacMean3 : _PSXN4FacMean2;
                float4 a2 = b0 ? _PSXN4FacMean5 : _PSXN4FacMean4, a3 = b0 ? _PSXN4FacMean7 : _PSXN4FacMean6;
                float4 a4 = b0 ? _PSXN4FacMean9 : _PSXN4FacMean8, a5 = b0 ? _PSXN4FacMean11 : _PSXN4FacMean10;
                float4 a6 = b0 ? _PSXN4FacMean13 : _PSXN4FacMean12, a7 = b0 ? _PSXN4FacMean15 : _PSXN4FacMean14;
                float4 lo = h < 1.5 ? (h < 0.5 ? a0 : a1) : (h < 2.5 ? a2 : a3);
                float4 hi = h < 5.5 ? (h < 4.5 ? a4 : a5) : (h < 6.5 ? a6 : a7);
                return h < 3.5 ? lo : hi;
            }
            // How much of the day a facade sees (0 at dusk and night: the night is as shipped)
            inline float FacDay() { return saturate(_PSXPaintWorld.x) * _PSXSunModel * (1.0 - step(0.5, _PSXFacDayOff)); }
            // The city's light bouncing onto a facade by day (lower half-sky):
            // the sun on the level ground and the sky's fill, at the city's albedo
            inline float3 FacDayBounce(float3 N)
            {
                // (never normalize(0): a scene that applies no hour has no light direction)
                float ly = _PSXLightDir.y * rsqrt(max(dot(_PSXLightDir.xyz, _PSXLightDir.xyz), 1e-6));
                float3 ground = _PSXLightColor.rgb * saturate(ly) + _PSXSkyAmbient.rgb;
                return ground * (FAC_DAY_BOUNCE * (1.0 - saturate(N.y)) * FacDay());
            }
            // What a facade pixel mirrors along R. Above FAC_CITY_TOP the
            // hour's sky, adapted and never exposed (C3) - by day with half
            // the exposure gap, as the paint does. Below it THE CITY round the
            // tower, not the pale horizon band (the first cut mirrored that:
            // every noon tower a flat pale cyan): by a sunlit hour walls lit
            // by the hour and exposed - brighter where the ray meets their
            // sunny side, so a tower's faces differ - under some of the haze;
            // at any other hour the night ground's dark fog colour. Further
            // down, the ground.
            float3 FacadeEnv(float3 R, float adapt, float paneM)
            {
                // (the skyline pass) by day the city's band thins as the pane rises over it
                float fd = FacDay();
                float cityTop = FAC_CITY_TOP * (1.0 - fd * smoothstep(FAC_CITY_CLEAR_FROM, FAC_CITY_CLEAR_TO, paneM));
                float3 sky = PSXSkyIn(float3(R.x, max(R.y, cityTop), R.z), FAC_SKY_LOD) * adapt;
                float day = saturate(_PSXPaintWorld.x);
                if (_PSXToneOn > 0.5) sky *= lerp(1.0, lerp(1.0, _PSXExposure, FAC_DAY_SKY_EXPOSE), day);
                float expoW = PSXExposureGain();
                float2 lh = _PSXLightDir.xz;
                float sunSide = saturate(-dot(R.xz, lh) * rsqrt(max(dot(R.xz, R.xz) * dot(lh, lh), 1e-6)));
                float3 cityLit = (_PSXAmbient.rgb + _PSXLightColor.rgb * (sunSide * FAC_CITY_SUN) + FacDayBounce(float3(0, 0, 0))) * (expoW * FAC_WORLD_CITY);
                float3 groundLit = (_PSXSkyAmbient.rgb + _PSXLightColor.rgb * saturate(_PSXLightDir.y)) * (expoW * FAC_WORLD_GROUND);
                float3 dark = _PSXFogColor.rgb * (GROUND_REFLECT * adapt);
                float3 city = lerp(dark, lerp(cityLit, sky, lerp(FAC_CITY_HAZE, FAC_CITY_HAZE_DAY, fd)), day);
                float3 env = lerp(city, sky, smoothstep(0.0, max(cityTop, 1e-3), R.y));
                return lerp(env, lerp(dark, groundLit, day), saturate(-R.y * FAC_GROUND_K));
            }

            // THE TOWER-SCALE STRUCTURE (facade structure, 2026-10-16). The
            // atlas repeats ONE window tile floor after floor, so up close
            // and by day a tower read as a flat textured box. Over it, drawn
            // at the scale a tower is BUILT at, from the wall each vertex
            // stands on (UV1, CityMeshes.Bucket.fac: metres from the wall's
            // start and to its end, its top in storeys, the packed scheme):
            //   a BASE    the lobby (one storey, two on a tall tower): dark
            //             clear glass between mullions or stone piers, a
            //             canopy band over it, a stone plinth under it;
            //   a TOP     a plant band of louvres under a coping line;
            //   BANDS     a spandrel every floor (HORIZONTAL: ribbons), a
            //             belt every 4-6 (GRID), a plant floor every 12-15 up
            //             a tall VERTICAL tower;
            //   PIERS     at every convex corner (stone or metal), and fins
            //             on every bay line of a VERTICAL tower;
            //   PANES     each its own tint, tilt and reflection, a few with
            //             their blinds down - a glass wall is not one sheet;
            //   AO        the foot of the wall and its inside corners darker
            //             (sky light, most of the reflection, some of the sun).
            // Which scheme a tower wears is MEASURED for the real uptown ones
            // (ref_looks.py --rhythm), so they read as themselves. Every edge
            // is box-filtered by the pixel's footprint (PSXPulseBox, FstSpan):
            // past two pixels a band shows its mean, never a crawling line,
            // and the per-pane variety fades to its mean the same way.
            #define FST_PIER_GLASS     float3(0.35, 0.5, 0.9)  // a curtain tower's corner pier, m: horizontal, grid, vertical
            #define FST_PIER_STONE     float3(1.2, 1.6, 2.2)   // a stone tower's
            #define FST_FIN_GLASS      0.30   // a vertical tower's fin on every bay line (m)
            #define FST_FIN_STONE      0.50   // a stone pier carried up through the spandrels (m)
            #define FST_SPANDREL       0.34   // a ribbon tower's spandrel, share of the storey (centred on the slab)
            #define FST_SPANDREL_GLASS 0.42   // on glass it is spandrel GLASS: the same glass, opaque behind, this dark
            #define FST_METAL_GRAIN    0.35   // how much of the panels' grain a glass tower's aluminium keeps (stone and louvres keep all of theirs)
            #define FST_BELT           0.30   // a grid tower's belt band, share of a storey
            #define FST_COPING         0.08   // the coping at a wall's top, storeys (~0.3 m)
            #define FST_PLANT_MIN      10.0   // a wall this many storeys tall has a plant band at its top...
            #define FST_PLANT          1.0    // ...this many storeys deep (1.5 from 30 storeys)
            #define FST_CANOPY         0.12   // the band over the lobby, storeys
            #define FST_PLINTH         0.12   // the stone under it
            #define FST_LOBBY_MULL_M   1.5    // the lobby glass's mullion pitch (glass towers), m...
            #define FST_LOBBY_PIER_M   4.5    // ...and its stone pier pitch (stone towers)
            #define FST_METAL_LIN      0.30   // aluminium, linear, before the building's hue...
            #define FST_BRONZE_LIN     0.085  // ...or a dark bronze / charcoal frame
            #define FST_LOBBY_GLASS    0.030  // the lobby's clear glass, linear (a dark room behind it)
            #define FST_TINT_VAR       0.28   // a pane's brightness spread
            #define FST_HUE_VAR        0.05   // ...and its hue's
            #define FST_TILT           0.07   // a pane's tilt (radians, about): its reflection is its own
            #define FST_F0_VAR         0.40   // a pane's reflectance spread (x F)
            #define FST_BLIND_SHARE    0.12   // share of panes with their blinds part-way down
            #define FST_BLIND_LIN      0.30   // the blind, linear
            #define FST_AO_FOOT        0.50   // sky light kept at the foot of a wall...
            #define FST_AO_FOOT_S      2.2    // ...back to whole this many storeys up
            #define FST_AO_CANYON      0.88   // the street canyon: the lower ten storeys a little darker
            #define FST_AO_CORNER      0.50   // sky light lost at an inside corner...
            #define FST_AO_CORNER_M    2.5    // ...falling off over this many metres
            #define FST_AO_SUN         0.30   // share of the AO the sun takes too (the baked look)
            #define FST_AO_ENV         0.60   // share of it the reflection takes

            // The share of [x - fw/2, x + fw/2] inside [lo, hi].
            float FstSpan(float x, float lo, float hi, float fw)
            {
                fw = max(fw, 1e-4);
                return saturate((min(x + 0.5 * fw, hi) - max(x - 0.5 * fw, lo)) / fw);
            }
            // n = 3q + r for a small integer n carried in a float, robust to
            // a GPU's approximate divide: (n + 0.5) / d is never within 1/6
            // of an integer.
            float FstDiv(float n, float d) { return floor((n + 0.5) / d); }
        #endif

            // THE LIT WINDOWS (the NIGHT PASS in the header). The facade's
            // mask says where the windows are; which of them are lit is a
            // hash, so a street is not a lit grid. Colours are linear.
            #define WIN_CELL_M         23.0   // world cell for the per-building variety, metres
            #define WIN_LIT_FRAC       0.34   // share of office windows lit at full night (x the clock's home factor, 2026-10-29; was x _PSXNight):
                                              //   dusk (0.75) lights ~25%, night ~34% (Uptown B1; was 0.42)
            // EVERY LIT WINDOW IS ONE YELLOW (owner, 2026-10-24, on the "sky
            // blue windows": "No blue/white windows. Yellow like the NFS
            // screenshot I shared"; then, of the paler yellow that took their
            // slot: "a different shade yellow than the other windows. I'm not
            // a fan of that"). The cool tube colour read as the day sky's
            // reflection pasted on a night tower (measured 122,146,162, sat
            // 0.25). Windows differ in brightness only, never in hue.
            #define WIN_WARM           float3(1.00, 0.74, 0.42)
            #define WIN_SHOP           float3(1.00, 0.80, 0.48)   // shopfront glass: always lit at night (yellow, 2026-10-24; was a cream 0.86/0.62)
            #define WIN_DIM            0.55   // the dimmest lit window, as a share of the brightest
            #define WIN_GAIN           1.1
            // THE LIT CITY at night (the city-night pass, 2026-10-05; only
            // while the lamp field is on, i.e. Charlotte): measured on the
            // owner's uptown photographs, lit windows Ycode 106-135 over faces
            // 19-45 (ours 164-193 over 4-7), 6-27% of a tower lit, and whole
            // office FLOORS lit as bands, not only random cells.
            #define WIN_LIT_FRAC_CITY  0.20   // random lit windows (x the clock's home factor; was x _PSXNight)
            #define WIN_BAND_FRAC      0.16   // whole storeys of a building lit
            #define WIN_STOREY_M       3.8
            #define WIN_CITY_GAIN      0.62   // a lit window's glow x this in the city (0.50 until 2026-10-24: the NFS frame's windows are brighter)
            // THE TENANTS (the uptown night pass, 2026-10-16; UG2's Bayview and
            // the owner's photographs: offices light in ROWS and BLOCKS, not
            // window by window). On the atlas facades a building's storeys
            // come in stacks of 1-3 (a tenant's floors); a stack is lit whole,
            // dark, or lit in office blocks - runs of 2-5 curtain bays or 1-2
            // punched repeats - each block one tenant's colour. A punched
            // window in a lit block is dark one time in WIN_DROP. The means
            // match the old 0.20 random + 0.16 bands (~0.33 of a tower lit).
            // ==== NIGHT-LOOK PASS 5 (2026-10-28): LATE AT NIGHT A TOWER IS MOSTLY DARK ====
            // The owner's own Tryon frames: "SOLID YELLOW GRIDS - whole floors
            // and whole buildings lit"; his NFS frames: dark towers, scattered
            // lit windows, a few lit floors (lit share of a box 1.4-2.4%, ours
            // 10-60%). The means were ~0.36 of a tower's windows lit, whole
            // stacks of 1-3 storeys at 0.13 and curtain blocks of 7-20 bays
            // unbroken. Now ~0.12: few whole floors (0.13 -> 0.035), fewer
            // part-lit stacks and blocks (0.50 -> 0.36, 0.46 -> 0.32), shorter
            // curtain blocks (BLK_CURT_*), and a curtain bay in a lit block is
            // dark one time in CURT_DROP - offices lit desk by desk, each window
            // its own brightness (WIN_DIM_FAC; the hue never moves).
            #define WIN_FULL_FRAC      0.035  // stacks lit whole at the late night (WinShares: the clock's; 0.13 before pass 5)
            #define WIN_PART_FRAC      0.36   // stacks lit in blocks at the late night (WinShares; 0.50 before)
            #define WIN_PLANT_ON       0.13   // (BLDGCLT 12-23) a plant's windows: the share lit for the night shift, and how brightly
            #define WIN_PLANT_DIM      0.45
            #define WIN_HOME_ON        0.34   // (BLDGCLT 12-23, _PSXPaintLamp) a block of flats: each window its own, this share lit in the evening, never a whole storey
            #define WIN_BLOCK_ON       0.32   // share of a part-lit stack's blocks that are lit (0.46 before)
            #define WIN_DROP           0.12   // a dark window inside a lit punched block
            #define CURT_DROP          0.30   // a dark bay inside a lit curtain block (none before)
            #define BLK_CURT_MIN       1.0    // a curtain block is this many four-bay units...
            #define BLK_CURT_SPAN      3.0    // ...plus 0..2 more (2..5 before)
            #define WIN_DIM_FAC        0.38   // the dimmest lit facade window, as a share of the brightest (WIN_DIM 0.55 before)
            // ==== END NIGHT-LOOK PASS 5 ====
            // ==== THE CLOCK'S WINDOWS (the 1990s city, 2026-10-29) ====
            // The owner: "Yes, more lit up earlier in afternoon". WHICH windows
            // are lit follows the clock (_PSXWinOccupancy, TimeOfDay.OccupancyFor);
            // how brightly a lit one glows stays on _PSXNight and adapt, so by
            // day a lit office never glows (and the whole branch is off at
            // noon). The shares above were x _PSXNight: dusk had FEWER lit
            // offices than the late night. Now the late night's tower (mean
            // 0.12, WIN_OCC_NIGHT) is the floor and an occupied hour lights
            // WHOLE stacks above it - his 1990s photograph at dusk: the office
            // towers 0.34-0.72 of their windows lit, mean 0.55 - more in some
            // buildings than others (WIN_BLDG_LO..HI). Homes: the late night's
            // share x the home factor (lit in the evening, dark late); shops
            // lit while open (z).
            #define WIN_OCC_NIGHT      0.12   // the late night's mean office share: PSXGlobals.WinOccNight
            #define WIN_BLDG_LO        0.5    // a building's share of the occupied excess, by its hash...
            #define WIN_BLDG_HI        1.5    // ...mean 1
            #define WIN_HOME_CAP       0.60   // a house's lit share at most (the plain windows)
            #define FAR_BLOCK_PX       2.5    // a far lit run of bays is at least this many pixels...
            #define FAR_BLOCK_WIDE     2.0    // ...times this across (2026-10-17: never coarsened UP a tower)
            #define FAR_COVER          0.65   // the least a far lit floor's window cover is
            #define FAR_TAPS           4      // storeys sampled across a far pixel's footprint (the box filter)
            // the atlas facades' own window colour (2026-10-17, the owner: the
            // cream read close to the grey wall): a warmer, yellower tungsten
            // than WIN_WARM - the one colour of a facade's lit windows, its
            // shopfronts and its reflected floors too.
            // VIBRANT, NOT CREAM (owner, 2026-10-26: "windows are washed out
            // yellow vs blacks and vibrant yellow of NFS"). (1, .64, .24) is
            // sRGB (255, 209, 134): a cream, HSV sat 0.47, and the grade took
            // our lit windows to Ycode 100-142 at sat 0.54-0.58, hue 38-42 -
            // tan. And a bright one clipped per channel ((1.5, .96, .36) ->
            // (1, .96, .36)): a pale lemon, hue 62, sat 0.40. Now a golden
            // yellow - graded sat 0.76-0.80, hue 41-46 - and never clipped
            // (WIN_PEAK below): brightness varies, the hue never does.
            // ==== THE 1990s CITY (2026-10-29): TWO FAMILIES OF LIT WINDOW ====
            // The owner, with a 1990s photograph of uptown at dusk: "The city
            // (logic and technology) should resemble the 90s ... LEDs were not
            // common. Looks like yellow and white/green were common colors for
            // office lighting" (this supersedes 2026-10-24's ONE yellow; never
            // blue). Measured on his photograph (tools/night/photo_families.py,
            // lit pixels split by g - r): INCANDESCENT hue 36, sat 0.35, value
            // 0.75; FLUORESCENT hue 75, sat 0.19, value 0.77 - a pale green-white,
            // Ycode 192 against 164 (1.4x the light). By building, as the photo
            // has them: one tower ~all yellow, two ~all fluorescent, three
            // mostly fluorescent with yellow floors - fluorescent 2:1 by lit
            // pixel (photo_families.py: tube share 0.17 / 0.93, 1.00 / 0.73-0.83).
            // So a building is a YELLOW one (FLUO_BLDG_YELLOW), a
            // FLUORESCENT one (FLUO_BLDG_TUBE) or MIXED; a mixed one draws each
            // tenant stack (1-3 storeys) by FLUO_MIX_P - never window by window.
            // Homes (the vertex alpha's home bit: apartments, 1999 homes) stay
            // incandescent. The yellow keeps the owner's vibrant gold
            // (2026-10-26; the print's 0.35 is a faded photograph's), its hue
            // already the photo's (ours graded 41-46).
            #define FAC_WIN_GOLD       float3(1.00, 0.58, 0.09)   // incandescent (linear)
            #define FAC_WIN_TUBE       float3(0.87, 0.95, 0.67)   // fluorescent (linear): sRGB (240, 249, 215), hue 76, sat 0.14 - graded ~0.19 (the grade adds ~1.35x)
            #define FLUO_BLDG_YELLOW   0.25   // share of office buildings lit incandescent...
            #define FLUO_BLDG_TUBE     0.40   // ...fluorescent; the rest MIXED...
            #define FLUO_MIX_P         0.70   // ...a mixed building's tenant stack fluorescent this often (the photo's mixed towers 0.73-0.83)
            #define FLUO_IN_YELLOW     0.06   // (a yellow building's odd fluorescent stack, a tube one's odd yellow)
            #define FLUO_IN_TUBE       0.94
            #define SHOP_TUBE_P        0.45   // shopfronts lit by tubes (by building), the rest warm
            #define FAC_WIN_CITY_GAIN  0.80   // a facade's lit window x this in the city (WIN_CITY_GAIN 0.62 before 2026-10-26)
            #define WIN_PEAK           1.0    // a facade's lit window is scaled down WHOLE to this peak channel, never clipped
            #define BOUNCE_HIGH        0.30   // the lit streets' bounce high on a tower, as a share of the street's
            #define BOUNCE_FALL_M      40.0   //   halving every 40 m up: upper walls stay dark behind their lit blocks
            #define UPL_SHARE          0.35   // buildings with a warm uplight on the lower facade
            #define UPL_GAIN           0.55
            #define UPL_FALL_M         6.0    // the wash halves every 6 m up: the base of a building, not its
                                              //   face (14 m until 2026-10-26: it is added after the night
                                              //   wall keep, and still lit a tower's photo brown-grey 60 m up -
                                              //   the I-277 tower's walls did not move when the keep halved)
            #define UPL_COL            float3(1.00, 0.72, 0.42)
            #define CROWN_GAIN_CITY    0.85   // a named landmark's floodlit crown in the lit city (NightCrowns)
            #define CITY_ROAD_KEEP     0.06   // share of the asphalt texel's tint the city's lamps keep
            #define CITY_ROAD_LIFT     1.35   // the lamps on a lit city pavement x this (night v3: refs' road Ycode 90-141)
            // (pause-1223) THE UNLIT ROAD OF THE CITY NIGHT (NightDark.RoadEven, LAB row "roadeven"). Bridge decks are concrete
            // (mean 0.24-0.47), the ground's roads asphalt (0.04-0.05 at night): under the same unlit light a deck read 8/4/3
            // of 255 and the road after it the picture's floor, a black hole with a straight edge where the bridge ends. The
            // lamps and the beams level the two already (BEAM_ALBEDO_FLOOR, NIGHT 4's cap); this does it for the unlit light:
            // x (REF / the surface's mean) ^ POW. 5-9 : 1 becomes about 1.7-2.4 : 1, the step the same two have by day.
            #define ROAD_EVEN_REF      0.14
            #define ROAD_EVEN_POW      0.65
            #define ROAD_EVEN_GREY     0.5    // share of the pavement's own tint taken away, as the lamps take it (roadN)
            #define N4_ROAD_FLOOR      0.10   // NIGHT 4's cap on a road stops here: what the lit asphalt itself reads
            #define CW_SPANDREL        0.22   // a curtain floor's dark slab, as a share of the storey
            #define CW_MULLION         0.12   // a curtain bay's mullion, as a share of the bay
            #define SIGN_GAIN          0.85   // a lit sign face after dark, as a share of its texel (WP-23)
            #define GUIDE_LIT_GAIN     1.6    // signs round 2: a lit guide panel at its lamps (UV2.x 1), over its headlight-lit face
            #define GUIDE_LEAD_STEPS   3.0    // signs round 2: a guide legend's depth lead over its backing, 24-bit depth steps
            #define GUIDE_LEAD_MAX     1.0    // ...and its most, metres: binds only past ~430 m in the cockpit, where nothing a metre in front of a face overlaps it on screen
            #define CROWN_GAIN         0.42   // a floodlit crown's wash at full night, x its texel (leftovers 2026-10-05; 0.55 washed a close crown as bright as its lit windows)
            // THE 1990s CITY (2026-10-29): no LED crowns, no LED lines. A tower
            // top is floodlit WARM (the owner's photograph's floodlit tower,
            // measured: hue 48, sat 0.23 - sRGB (255, 243, 196)), floodlit by
            // METAL HALIDE (a white a little cool, sat 0.06, never blue) or DARK
            // (his photograph: one tower of six floodlit, the rest dark tops
            // with red beacons). Named towers by CityMeshes.NightCrowns.
            #define CROWN_DARK_SHARE   0.35   // share of tall towers with no crown light
            #define CROWN_WARM_SHARE   0.35   // ...floodlit warm; the rest metal halide
            #define CROWN_WARM         float3(1.00, 0.90, 0.55)
            #define CROWN_HALIDE       float3(0.86, 0.94, 1.00)
            #define CROWN_ROOF_CUT     0.7    // a face looking up takes 30% of the wash: the floods aim up the walls
            #define WIN_FOG_CUT        0.6    // a lit window is fogged only 40% as hard as the wall: it
                                              //   punches through the night haze the way a lamp does
            // THE ROOM BEHIND THE GLASS. A flat emission made every lit window
            // one cream rectangle: the blinds, the lamp on the sill and the
            // shop's racks - the whole point of photographed facades - were
            // painted out (tools/night/window_masks_sheet.png, 'night'
            // column). So the glow is scaled by the facade texel under it:
            // lerp(LO, HI, sqrt(luminance)). sqrt of the LINEAR luminance is
            // roughly the texel's lightness as painted (sRGB), which is where
            // a photo keeps its detail - in linear, the mid facade's dark
            // interiors are all crushed under 0.1. LO/HI are set so the MEAN
            // is unchanged: measured over every glass texel of the five masks
            // at import size (sqrt-luminance mean 0.53), the displayed window
            // brightness moves -0.2% overall - tower +6%, mid and glass about
            // 1%, house and shopfronts -7%, the shop atlas's two office fronts
            // -11% (a shop interior photographs darker than office glass).
            // Shopfronts take it too: a lit shop window is the goods in it.
            #define WIN_DETAIL_LO      0.50   // glow over a black texel, as a share of the flat glow
            #define WIN_DETAIL_HI      1.50   // glow over a white texel
            #define WIN_HD_C04         2.00   // (street5) a lit window of the HD column against the old sheet's (the mean of "detail" over the lit
            #define WIN_HD_C08         1.65   // panes): 1.10 / 0.54, 0.87 / 0.52; column 15 is brighter than the old one already (0.51, 0.36)
            // A LIT WINDOW IS A DIM LIGHT SOURCE (review, 2026-09-29): its
            // share of the emitter mask is scaled into the LOW band of the
            // alpha (0..WIN_EMIT). PSX/Lens's dirt only takes the band above
            // it (DIRT_SRC_MIN, the same number) - lamp heads, lenses, glints,
            // a lamp's streak in the water - so a tower of lit windows no longer
            // throws the orange rings of grime the owner's night frame had over
            // the Samuel Street block. The halation still reads the whole
            // alpha: windows keep a soft glow, a quarter of a lamp's.
            #define WIN_EMIT           0.25
            // THE NIGHT SILHOUETTE (owner, 2026-10-24, an NFS night frame:
            // "The city buildings look black and lit up from distance").
            // Measured on our I-277 night frame, uptown's walls sat at the
            // sky's own level (median Ycode 35-40 on a sky of 30): a tower read
            // as a grey slab, not a shape. At night a facade's walls - the
            // matte light and the glass's reflection - keep less of themselves
            // the further off they are (FAR_WALL_KEEP by FAR_DARK_FAR). Its lit
            // windows do not, and from FAR_WIN_NEAR out they brighten (x 1 +
            // FAR_WIN_GAIN by FAR_WIN_FAR): a lit floor a mile off still reads,
            // and glows in the halation, the way a city's lights carry.
            // BLACKER (owner, 2026-10-26: "Uptown buildings are still very
            // gray"): measured on our night frames the walls between the lit
            // windows sat at Ycode 21-33 (p75 to 42), a brown grey (26,21,17)
            // with the whole facade photo showing through, under lit windows
            // only 4-6x as bright; the NFS frame's darks are near black,
            // its lights 7x and more. FAR_WALL_KEEP 0.35 -> 0.16 and
            // NIGHT_WALL_KEEP 0.45 -> 0.18 (from 5 storeys up, not 6): the
            // structure stays, faintly, and the street's own two storeys
            // keep their lamps.
            #define FAR_DARK_NEAR      150.0
            #define FAR_DARK_FAR       900.0
            #define FAR_WALL_KEEP      0.16
            #define FAR_WIN_NEAR       300.0
            #define FAR_WIN_FAR        1600.0
            #define FAR_WIN_GAIN       1.0
            // ...and at ANY distance (the owner's I-277 frame, 2026-10-24:
            // "something looks VERY wrong"): the walls and mullions up a tower
            // read Ycode 73-78 against the photographs' 19-45, the frames 3x
            // the glass - a lit cage, a day facade with the sky put out. From
            // NIGHT_WALL_FROM storeys over the street (the lamps' own reach,
            // which stays lit) to NIGHT_WALL_FULL, a wall keeps NIGHT_WALL_KEEP
            // of its light. A lit pane REPLACES the wall it is cut in (WIN_OVER
            // of the wall's light taken out from under it): it was added on
            // top, so a window was only 1.8x its wall.
            #define NIGHT_WALL_KEEP    0.18
            #define NIGHT_WALL_FROM    2.0
            #define NIGHT_WALL_FULL    5.0
            #define WIN_OVER           0.85

            // The share of one pixel's footprint [x - fw/2, x + fw/2] (fw in
            // periods) where frac(x) < w: a train of thin lines box-filtered,
            // so a pane edge or an LED line a fraction of a pixel tall fades to
            // its mean (w) instead of breaking into dots.
            float PSXPulseBox(float x, float w, float fw)
            {
                fw = max(fw, 1e-4);
                float a = x - 0.5 * fw, b = x + 0.5 * fw;
                return ((floor(b) * w + min(frac(b), w)) - (floor(a) * w + min(frac(a), w))) / fw;
            }

        #ifdef PSX_FACADE
            #ifdef CLT_FINISH
            // THE FINISH OF UPTOWN'S WALLS (Codex, Charlotte_PC146_Uptown_R4). Only in the Uptown look's own variant, and there only on
            // the district's buildings (cltOn in frag: a far copy draws the walls of the whole city in one mesh).

            // Light caught on the return of a punched window. Use the authored glass, never a
            // second grid of holes. All frequencies below are in bays, floors or metres.
            float3 CltNightWall(float3 albedo, float3 n, float glazing, float tower, float facadeAO,
                                float floorY, float bayRand, float viewDistance, float pixel, float rain)
            {
                float foot = 1.0 - smoothstep(0.3, 5.5, floorY);
                float sky = saturate(0.53 + dot(n.xz, float2(0.34, -0.31)));
                float3 fill = lerp(float3(0.011,0.015,0.022), float3(0.029,0.040,0.057), sky);
                float3 response = 0.12 + 1.32 * sqrt(saturate(albedo));
                float3 reflection = lerp(float3(0.25,0.34,0.47), float3(0.64,0.77,0.94), tower);
                float fine = 1.0 - smoothstep(0.08, 0.39, pixel);
                float pane = 1.0 + (bayRand - 0.5) * fine * 0.46;
                response = lerp(response, reflection * pane, glazing);
                float3 walk = float3(0.034,0.022,0.011) * (foot * (0.67 + 0.5 * sky));
                float haze = smoothstep(85.0, 980.0, viewDistance) * (0.40 + 0.60 * saturate(rain));
                return (fill + walk) * response * lerp(0.52,1.0,facadeAO) + float3(0.010,0.013,0.019) * haze;
            }

            // Occupancy and the original mask still decide which windows light. Avoid
            // changing an entire floor in unison, or sending a subpixel blind into a mip.
            float3 CltRoomLamp(float3 lamp, float seed, float f, float sizePx, float home, float curtain)
            {
                float resolved = 1.0 - smoothstep(0.09,0.36,sizePx);
                float blind = step(0.58, frac(seed * 5.71));
                float edge = lerp(0.38,0.79,frac(seed * 19.1));
                float t = frac(f);
                float shade = 1.0 - 0.62 * blind * smoothstep(edge-sizePx,edge+sizePx+0.025,t);
                float slats = cos(t * 94.24778) * (1.0-smoothstep(0.014,0.044,sizePx));
                shade *= 1.0 + 0.12 * slats * blind * step(edge,t);
                // Vary the shade and filament within the tenant's family. Multiplying
                // the incoming colour also preserves distant partial occupancy.
                float filament = frac(seed*31.7);
                float3 varied = lamp * lerp(float3(1.0,0.875,0.77),float3(1.0,1.015,1.085),
                                             filament*(1.0-home*0.22)+0.08*curtain);
                float shutter = lerp(0.54,1.19,frac(seed*47.1)) * shade;
                return lerp(lamp*0.93, varied * shutter, resolved);
            }

            // One 1.9 m storefront lite. Project to different depths along the line of sight.
            // Counters and shelving share a fixed coordinate system behind adjacent panes.
            float3 CltDisplay(float2 pane, float2 slope, float key, float fp, float shop, float night, float openK)
            {
                float aa = max(0.007,fp*0.65);
                float design = frac(key*11.81);
                float2 rear = pane + slope*(2.1+design*1.1);
                float2 nearP = pane + slope*(0.55+design*0.4);
                float sector = floor(rear.x*0.64+key);
                float unit = CltHash(float2(sector, key*43.0));
                float2 q = frac(float2(rear.x*0.64+key,rear.y));
                float partition = smoothstep(0.012,0.042+aa,min(q.x,1.0-q.x));
                float cornice = 0.78+0.12*frac(key*29.7);
                float ceiling = smoothstep(cornice-aa,cornice+aa,rear.y);
                float2 lightUV = float2(q.x-0.5,rear.y-cornice+0.054);
                float shortK = step(0.48,design);
                float lamp = 1.0-smoothstep(0.006,0.016+aa,abs(lightUV.y));
                lamp *= 1.0-smoothstep(0.035,0.055+aa,abs(lightUV.x)-0.18*shortK);
                float cone = saturate(-lightUV.y*3.6);
                float pool = (1.0-smoothstep(0.035,0.23+cone*0.30,abs(lightUV.x))) * (1.0-0.85*cone);
                float strip = (0.68*lamp+0.21*pool*(1.0-ceiling))*lerp(0.53,1.0,unit);
                float wall = 0.32+0.62*smoothstep(0.05,0.83,rear.y);
                float base = (0.12+0.26*unit)*wall*partition*(1.0-0.61*ceiling);
                float3 tint = lerp(float3(1.0,0.567,0.172),CLT_PHOSPHOR,smoothstep(0.35,0.85,key));
                // Framed wall panels with a warm pool of light above. Vary positions by room.
                float2 panel = float2(lightUV.x,rear.y-0.49+unit*0.06);
                float rim = max(abs(panel.x)-0.15,abs(panel.y)-0.125);
                float mat = (1.0-smoothstep(-aa,aa,rim))*step(0.29,unit);
                float3 printCol = lerp(float3(0.022,0.027,0.033),tint*0.30,1.0-smoothstep(-0.024-aa,-0.014+aa,rim));
                printCol *= lerp(1.0,0.38+unit*0.29,1.0-smoothstep(-0.044-aa,-0.044+aa,rim));
                float3 interior = lerp(tint*base,printCol,mat) + tint*strip;
                // Vary the projected outline, palette and height. Leave space between displays.
                float fine = 1.0-smoothstep(0.025,0.11,fp);
                float2 display = float2(nearP.x*(7.5+1.6*design),(nearP.y-0.19)*(8.4+design));
                float2 obj = frac(display);
                float item = CltHash(floor(display)+key*23.0);
                float aaY = aa*5.0;
                float shelf = (1.0-smoothstep(0.05,0.13+aaY,obj.y));
                float stock = (1.0-smoothstep(0.26,0.39+aaY,abs(obj.x-0.5))) *
                              (1.0-smoothstep(0.26+0.55*item,0.40+0.55*item+aaY,obj.y));
                float gap = abs(frac(nearP.x*0.59+key)-0.50);
                float reach = 1.0-smoothstep(0.28-aa,0.28+aa,gap);
                float bookcase = step(0.55,design)*shop;
                float rack = bookcase*smoothstep(0.17,0.19,nearP.y)*(1.0-smoothstep(3.0-aaY,3.0+aaY,display.y))*reach;
                float3 goods = lerp(float3(0.28,0.073,0.028),float3(0.046,0.092,0.096),frac(item*6.3+key));
                interior = lerp(interior,goods*(0.19+item),rack*fine*stock);
                interior *= 1.0-rack*fine*shelf*0.82;
                float counter = 0.175+(1.0-bookcase)*(0.08+design*0.11);
                float ledge = nearP.y-counter;
                float3 wood = tint*(0.032+0.016*reach+0.12*(1.0-smoothstep(0.004,0.015+aa,abs(ledge))));
                interior = lerp(interior,wood,reach*(1.0-smoothstep(-aa,aa,ledge-0.008)));
                interior *= 0.18+0.82*smoothstep(0.065,0.14+aa,nearP.y);
                float roomOn = lerp(0.34+0.53*unit,openK,shop);
                return interior*lerp(0.43,1.08,night)*roomOn;
            }
            #endif
            // THE LIT CITY IN THE GLASS (the uptown night pass, 2026-10-16;
            // UG2's Bayview and the owner's uptown photographs). At night the
            // city round a tower is not the dark fog colour: it is streets of
            // sodium and LED and the lit floors of the next tower. Below the
            // horizon and a little above it, so a curtain wall reads as glossy
            // dark glass carrying a band of the city's light, not as black.
            // Only in the lit city (Charlotte's lamp field) and only at night.
            #define FAC_NIGHT_BAND      0.30   // linear: the sodium band at the horizon
            #define FAC_NIGHT_FLOORS    0.38   // a reflected lit floor
            #define FAC_NIGHT_FLOOR_P   0.30   // the share of a reflected tower's floors that are lit
            #define FAC_NIGHT_TOWER_P   0.55   // the share of the reflected bearings with a tower in them
            #define FAC_NIGHT_FAR_M     260.0  // past this the reflected windows go to their mean
            #define FAC_NIGHT_SKYGLOW   0.05   // the city's glow on the sky low down
            float3 FacadeNightCity(float3 R, float dist)
            {
                float el = R.y;
                // the band: brightest just under the horizon, gone 25 degrees down and 12 up
                float band = exp(-max(-el, 0.0) * 5.5) * (1.0 - smoothstep(0.0, 0.21, el));
                float3 sodium = float3(1.00, 0.62, 0.30);
                // the next towers' lit floors: a tower every ~2.4 degrees of
                // bearing (or not), its floors rows ~0.7 degrees tall, lit or
                // not, warm or cool - rows, not static - from 20 down to 12 up
                float azc = floor(atan2(R.x, R.z) * 24.0);
                float tw = step(PSXLitHash(float2(azc, 97.0)), FAC_NIGHT_TOWER_P);
                float2 cell = float2(azc, floor(el * 80.0));
                float hc = PSXLitHash(cell + 431.0);
                float floorP = min(FAC_NIGHT_FLOOR_P * _PSXWinOccupancy.x / WIN_OCC_NIGHT, 0.85);   // (the clock's)
                float lit = step(hc, floorP) * tw;
                lit = lerp(lit, floorP * FAC_NIGHT_TOWER_P, saturate(dist / FAC_NIGHT_FAR_M));
                // (the 1990s city: each reflected tower its own family, ~0.6 of them tubes)
                float3 winC = lerp(FAC_WIN_GOLD, FAC_WIN_TUBE, step(PSXLitHash(float2(azc, 53.0)), 0.6));
                float tower = step(-0.36, el) * (1.0 - smoothstep(0.08, 0.21, el));
                float3 c = sodium * (FAC_NIGHT_BAND * band) + winC * (FAC_NIGHT_FLOORS * lit * tower);
                c += sodium * (FAC_NIGHT_SKYGLOW * exp(-max(el, 0.0) * 6.0));
                return c;
            }

            // THE 1990s CITY: a tenant stack's family - 1 fluorescent, 0
            // incandescent - by its building's kind (yellow, tube or mixed) and
            // the stack; a home's always incandescent.
            float FacTube(float bk, float stack, float home)
            {
                float kind = frac(bk * 17.93 + 0.37);
                float p = kind < FLUO_BLDG_YELLOW ? FLUO_IN_YELLOW : kind < FLUO_BLDG_YELLOW + FLUO_BLDG_TUBE ? FLUO_IN_TUBE : FLUO_MIX_P;
                return step(PSXLitHash(float2(bk * 43.7 + 11.0, stack + bk * 23.0)), p) * (1.0 - home);
            }

            // A tenant's window colour and brightness from its hash: its
            // family's colour (tube 0..1), dimmer or brighter.
            float3 FacWinColour(float th, float cityGain, float tube)
            {
                // (NIGHT-LOOK PASS 5: WIN_DIM_FAC, a wider spread, was WIN_DIM)
                return lerp(FAC_WIN_GOLD, FAC_WIN_TUBE, tube) * (lerp(WIN_DIM_FAC, 1.0, frac(th * 11.3)) * WIN_GAIN * cityGain);
            }

            // THE CLOCK'S WINDOWS: a building's stack shares at this hour -
            // x lit whole, y lit in blocks - from the occupancy, never the
            // darkness (a home by the home factor x the late night's share)
            float2 WinShares(float bk, float home)
            {
                float occ = lerp(_PSXWinOccupancy.x, WIN_OCC_NIGHT * _PSXWinOccupancy.y, home);
                float baseN = saturate(occ / WIN_OCC_NIGHT);
                float bv = lerp(WIN_BLDG_LO, WIN_BLDG_HI, frac(bk * 7.31 + 0.11));
                return float2(WIN_FULL_FRAC * baseN + max(occ - WIN_OCC_NIGHT, 0.0) * bv, WIN_PART_FRAC * baseN);
            }

            // ONE STOREY's state along a run of bays (THE FAR FLOORS): its
            // tenant stack lit whole, part-lit in runs (bU, the run at its
            // coarsening level lvU), or dark. rgb its colour, a lit or not.
            float4 FacFloorLit(float st, float bU, float lvU, float bk, float keepW, float cityGain, float home)
            {
                float stackH = 1.0 + floor(frac(bk * 5.31) * 3.0);
                float stack = floor(st / stackH);
                float occ = PSXLitHash(float2(bk * 211.0 + 3.0, stack + bk * 17.0));
                float2 shares = WinShares(bk, home);   // (the clock's, not the darkness')
                float fullP = shares.x * step(1.0, st);
                float partP = shares.y;
                float isFull = step(occ, fullP);
                float isPart = step(occ, fullP + partP) * (1.0 - isFull);
                float hB = PSXLitHash(float2(bU + bk * 977.0 + lvU * 131.0, st + bk * 389.0));
                float on = max(isFull, isPart * step(hB, WIN_BLOCK_ON * keepW));
                if (home > 0.5 && _PSXPaintLamp > 0.5) { on = step(hB, WIN_HOME_ON * saturate(_PSXWinOccupancy.y)); isFull = 0.0; }
                return float4(FacWinColour(isFull > 0.5 ? occ * 7.13 + stack : hB, cityGain, FacTube(bk, stack, home)), on);
            }

            // ==== NIGHT-LOOK PASS 5 (2026-10-28): THE ROOMS BEHIND THE GLASS ====
            // The owner's NFS frames against his own: our lit window was one
            // flat yellow pane, "nothing behind the glass". Near a facade a lit
            // window now shows a ROOM - interior mapping (van Dongen 2008): no
            // geometry, the eye's ray traced through a box behind the pane to
            // the wall, ceiling or floor it leaves by, and ONE texture fetch.
            // The surfaces are the owner's pack textures as LUMINANCE
            // (Resources/CityRooms.png, tools/night/room_atlas.py: R
            // wallpaper_wall_pt_1 with its wainscot, G building_ceiling_pt_1, B
            // carpet_pt_1_1, A wooden_floor_pt_1), lit by the window's own
            // colour - so a room varies the brightness, never the hue (its
            // window's family: incandescent or fluorescent, the 1990s city). Full to ROOM_NEAR, gone by ROOM_FAR and under
            // ~2 px a room (the unit's sharpness), where the flat glow carries on.
            #define ROOM_NEAR          110.0  // metres: rooms whole inside this...
            #define ROOM_FAR           180.0  // ...the flat glow past this
            #define ROOM_WALL_M        2.0    // metres along a wall one repeat of the wallpaper covers (floor to ceiling up it)
            #define ROOM_CEIL_M        1.2    // ...of the ceiling tile
            #define ROOM_FLOOR_M       1.6    // ...of the carpet or the boards
            #define ROOM_TEX_AMT       0.55   // how much of its pattern a surface shows (the planes' light reads first)
            #define ROOM_DEPTH_LO      4.5    // a room's depth behind the glass, metres, by the room
            #define ROOM_DEPTH_HI      8.5
            #define ROOM_AO            0.50   // a room's corners and edges, as a share of the open surface...
            #define ROOM_AO_W          0.14   // ...over this share of the face from its edge
            #define ROOM_GAIN          1.75   // the room's mean x this ~ the flat glow's mean (WIN_DETAIL's)
            #define ROOM_TEX_PX        max(_PSXRoomTexPx, 256.0)  // the bound sheet's texels a repeat (its mip pick; 256 before the first bind)
            #define ROOM_TEX_M         1.6    // (the mip pick's metres a repeat)
            // rx, ry: the pixel on the window plane (0..1 across the room, 0..1
            // up the storey: floor to ceiling); d: the eye's ray into the room
            // in room units (x across, y up, z in, z > 0); roomW, storeyM,
            // depthM its size in metres; seed the room's; lod the fetch's mip.
            float FacRoom(float rx, float ry, float3 d, float roomW, float storeyM, float depthM, float seed, float lod)
            {
                float3 o = float3(rx, ry, 0.0);
                float3 dd = float3(d.x >= 0.0 ? max(d.x, 1e-4) : min(d.x, -1e-4),
                                   d.y >= 0.0 ? max(d.y, 1e-4) : min(d.y, -1e-4), max(d.z, 1e-4));
                // the exit through each pair of walls: x 0..1, y 0..1, z 0..1 (z = 1 the back wall)
                float3 tEx = (step(0.0, dd) - o) / dd;
                float isZ = step(tEx.z, min(tEx.x, tEx.y));
                float isY = (1.0 - isZ) * step(tEx.y, tEx.x);
                float isX = (1.0 - isZ) * (1.0 - isY);
                float t = min(tEx.z, min(tEx.x, tEx.y));
                float3 h = saturate(o + dd * t);
                float ceilg = isY * step(0.0, dd.y);
                float flr = isY - ceilg;
                // repeats along the surface it hits (a wall's v floor to
                // ceiling, one repeat: the wainscot stands on the floor)
                float2 mB = float2(h.x * roomW / ROOM_WALL_M, h.y);
                float2 mS = float2(h.z * depthM / ROOM_WALL_M, h.y);
                float2 mF = float2(h.x * roomW, h.z * depthM) / lerp(ROOM_FLOOR_M, ROOM_CEIL_M, ceilg);
                float2 tuv = isZ * mB + isX * mS + isY * mF + float2(frac(seed * 3.71), isY * frac(seed * 7.31));
                float4 t4 = tex2Dlod(_PSXRoomTex, float4(tuv, 0.0, lod));
                float floorL = frac(seed * 5.17) < 0.6 ? t4.b : t4.a;     // carpet, or wood
                float s = (isZ + isX) * t4.r + ceilg * t4.g + flr * floorL;
                // the sheet holds sqrt(linear luminance) at a mean of 0.5; a
                // surface shows ROOM_TEX_AMT of its pattern
                float lum = lerp(1.0, s * s * 4.0, ROOM_TEX_AMT);
                // THE ROOM READS BY ITS PLANES: lit from the ceiling fittings -
                // the ceiling brightest, the back wall less (brighter up toward
                // the fittings), the side walls and the floor darker, all of it
                // darker deeper in - and darker into every corner and edge
                // (each face's own 0..1 coordinates)
                float shade = isZ * 0.55 + isX * 0.40 + ceilg * 1.00 + flr * 0.30;
                shade *= lerp(1.0, lerp(0.70, 1.15, h.y), isZ + isX);
                shade *= lerp(1.0, 0.50, h.z);
                float2 f2 = isZ * h.xy + isX * h.zy + isY * h.xz;
                float edge = min(min(f2.x, 1.0 - f2.x), min(f2.y, 1.0 - f2.y));
                shade *= lerp(ROOM_AO, 1.0, smoothstep(0.0, ROOM_AO_W, edge));
                return lum * shade * ROOM_GAIN;
            }
            // ==== END NIGHT-LOOK PASS 5 ====
        #endif

            // THE SWASH on a beach (_Shore): Tidewater's run-up curve
            // (ShoreWaves.shoreSwashRunup) - an uprush over the first 0.4 of
            // the period that eases in as 1-(1-s)^1.5, a backwash over the
            // next 0.55 that falls as 1-s^1.6, and a pause. Heights over the
            // sea: the bake holds land 0.4 m above it, so that is where the
            // sand starts. Under the front the sand is a sheet of water; under
            // the highest reach it is damp; the front carries a foam bead.
            #define SWASH_T            8.5    // seconds per wave
            #define SWASH_BASE         0.40   // where the sand meets the sea, m over it
            #define SWASH_RUN          0.50   // how far up (in height) a wave runs
            #define SWASH_DAMP         0.62   // the damp band tops out this far up
            #define SWASH_LOBE         0.08   // the front is lobed along the beach, +/- m
            #define SWASH_SHEET        0.85   // how wet the sheet under the front is (mirror)
            #define SWASH_DAMP_W       0.45   // and the damp sand above it
            #define SWASH_DARKEN       0.42   // wet sand is darker: albedo x (1 - this)
            #define SWASH_FOAM         float3(0.90, 0.92, 0.90)

            // (water3-1221) _Shore 2: the ocean beach at its real slope, wet by the surf strip's own waves
            #include "PSXSurf.cginc"
            #define SURF_WET_DARK      0.56   // sand the sheet has just left: albedo x (1 - this)
            #define SURF_DAMP_DARK     0.42   // the tide's damp band above it

            // (seaspeed-1223) THE SHELTERED SHORE. Where the ocean beach has its own strip (_Shore 2), sand of this kind is the shore
            // behind the island: no swell comes there, so the water only laps, and leaves no line of foam up the sand.
            // _PSXShoreCalm: the strip's line on the map, z = x * .x + .y (StageWater.ShoreCalm); .w 0: no strip here, every shore as
            // before. The ocean front lies 17 to 71 m north of that line, the nearest shore behind the island 275 m.
            float4 _PSXShoreCalm;
            #define SWASH_LAP          0.10   // what is left of a wave's run on a sheltered shore
            float ShoreCalm(float2 xz) { return saturate((xz.y - _PSXShoreCalm.x * xz.x - _PSXShoreCalm.y - 130.0) / 60.0) * _PSXShoreCalm.w; }

            // peak: the height this wave reaches at its highest   n: which wave   tau: the share of its period gone
            float SwashFront(float2 xz, float calm, out float peak, out float n, out float tau)
            {
                // Neighbouring stretches of beach are a little out of step.
                float phase = PSXLitNoise(xz * 0.02) * 0.35;
                float q = _Time.y / SWASH_T + phase;
                n = floor(q); tau = q - n;
                float r = 0.0;
                if (tau < 0.4) { float su = tau / 0.4; r = 1.0 - pow(1.0 - su, 1.5); }
                else if (tau < 0.95) { float sb = (tau - 0.4) / 0.55; r = 1.0 - pow(sb, 1.6); }
                float lobe = sin(xz.x * 0.61 + xz.y * 0.37 + n * 2.3) * 0.5
                           + sin(xz.x * 0.23 - xz.y * 0.51 + n * 1.1) * 0.5;
                peak = SWASH_BASE + (SWASH_RUN + SWASH_LOBE * lobe) * lerp(1.0, SWASH_LAP, calm);
                return SWASH_BASE + (peak - SWASH_BASE) * r;
            }

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
            // (HOUSE WALLS 2026-11-11: read in every variant now - the house siding's colour, _HouseTint)
                float4 color : COLOR;       // the cell: see _AtlasPx (PSX_FACADE: tint + column; PSX_BAKEDSKY: r = the sky seen) - full precision: its bytes are decoded bit by bit
            #ifdef PSX_FURNITURE
                float2 wire : TEXCOORD1;    // (side -1/+1, half width m); (0, 0) off a wire
            #endif
            #ifdef PSX_FACADE
                float4 fac : TEXCOORD1;     // the wall (THE TOWER-SCALE STRUCTURE): m from its start, m to its end, its top in storeys, the scheme
            #endif
                // CITY POP-IN: a proxy's / skyline copy's building tile (+512 in
                // x: a tile the proxies do not wholly draw); (0, 0) on other meshes
                // (far-1219) a far crown shell's: xyz its land chunk's centre (mesh space), w its radius in m (< 0: OLD)
                float4 uv2 : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                // Affine mapping is emulated rather than declared: interpolation
                // qualifiers are compile-time, so `noperspective` could not be
                // varied per material. Premultiplying by w and dividing it back
                // out in the fragment gives the same warp, continuously dialled.
                float3 uvw : TEXCOORD0;
                fixed fog : TEXCOORD1;
                // For the per-pixel work - headlights, lamps, the wet road,
                // the lit windows and the sun's shadow.
                float3 wpos : TEXCOORD2;
                float3 wnrm : TEXCOORD3;
                // The light, per vertex as it always was, but in two parts
                // and UNCLAMPED (TEXCOORDs, not COLOR0: a colour interpolator
                // may be clamped to 0..1 by the hardware, and the sun at noon
                // is 1.9). amb is what the sky gives the face whatever is in
                // the way; sun is what the shadow map gets a say in.
            #ifdef PSX_BAKEDSKY
                half4 amb : TEXCOORD4;      // w: the baked share of the sky
            #else
                half3 amb : TEXCOORD4;
            #endif
                half3 sun : TEXCOORD5;
                // The horizon ring's ratio for this vertex's bearing: exactly
                // 1 in a scene that never applied an hour.
                half3 ring : TEXCOORD6;
            #ifdef PSX_ATLAS
                // the cell as a UV rect: xy its first texel's centre, zw the
                // span from there to its last texel's centre
                float4 atlas : TEXCOORD7;
            #endif
            #ifdef PSX_FACADE
                // rgb the building's tint (x2), w its atlas column (+0.5: metal)
                // (float: the column reaches 15 with the LED's 1/80 steps under it)
                float4 facade : TEXCOORD7;
                // the wall, as given (full float: metres along a 200 m wall)
                float4 fac : TEXCOORD8;
            #endif
                // CITY POP-IN: xy the fade table's texel, z 1 = a proxy of a tile
                // the proxies wholly draw
                float3 tileUV : TEXCOORD9;
            #if !defined(PSX_FACADE) && !defined(PSX_ATLAS) && !defined(PSX_LODFADE)
                #define PSX_PAINTVARY 1
                // (BLDGCLT 12-22) the paint (_HouseTint: x2 the vertex colour), for the lights added per pixel. It rode on the sun's
                // and the sky's light only: at night a green house, a black mailbox and a bronze shopfront were all cream under a lamp
                half3 paint : TEXCOORD10;
            #endif
            #ifdef PSX_LODFADE
                // the INSTANCE's distance (its origin), not the pixel's: a level
                // hands over for the whole tree at once (MeshForest buckets by it)
                float4 lodD : TEXCOORD10;   // x: the instance's distance, y: its own 0..1; z, w: a far card's other view's u and its share
                // (leaflight) the tree's foot (xyz) and its height in metres (w), for the crown's light (PSXLeafLight)
                float4 crownF : TEXCOORD11;
            #endif
            // (PSX_HD is the FRAGMENT stage's alone: a v2f member under it is missing from the vertex stage and the draw is lost)
            #if defined(SHADER_API_D3D11) || defined(SHADER_API_D3D12)
                #define PSX_ROAD_ID 1
                // (asphalt-1221) which road this is (AsphaltRoads.cs): x metres run before it, y its number (0 none), z its class
                nointerpolation float4 road : TEXCOORD12;
            #endif
            };

            #ifdef PSX_ROAD_ID
                #define PSX_ROAD_OF(i) i.road
            #else
                #define PSX_ROAD_OF(i) float4(0.0, 0.0, 0.0, 0.0)
            #endif

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                // (foliage-look) A FAR CROWN SHELL: the land's mesh lifted to its height, rising with distance behind the
                // tree cards; nearer than that, and past the shells' reach, it is folded away (no pixels)
                float folLift = 0.0;
                if (_HorizonShell > 0.5)
                {
                    float folD = length(mul(unity_ObjectToWorld, v.vertex).xyz - _WorldSpaceCameraPos);
                    float folR = smoothstep(FOL_RISE_FROM, FOL_RISE_TO, folD) * (1.0 - smoothstep(_PSXFol.z * 0.75, _PSXFol.z, folD));
                    // (the crowns come UP OUT OF the land whole, tops first: squeezed flat they floated over a bare bank as
                    // flecks, at full width they lay on it as stripes; color.r 0 = land under a lake, where none stand)
                    folLift = v.color.a * FOL_SHELL_TOP - (1.0 - folR * v.color.r) * (FOL_SHELL_TOP + 2.0);
                    v.vertex.y += folLift;
                    // (far-1219) folded WHOLE: a vertex folded alone dragged its triangles from the mountains to the mesh's
                    // origin (the owner's slide 1, sheets across the far ridges). The chunk goes only when all of it is
                    // nearer than the rise or past the reach; a vertex short of them sinks under the land (folLift < 0).
                    bool folGone;
                    if (v.uv2.w > 0.0)
                    {
                        float folC = length(mul(unity_ObjectToWorld, float4(v.uv2.xyz, 1.0)).xyz - _WorldSpaceCameraPos);
                        folGone = folC + v.uv2.w < FOL_RISE_FROM || folC - v.uv2.w > _PSXFol.z;
                    }
                    else folGone = folR < 0.01;
                    if (_PSXFol.x < 0.5 || folGone) v.vertex.xyz = float3(0.0, 0.0, 0.0);
                }
            #ifdef PSX_LODFADE
                {
                    float3 it = float3(unity_ObjectToWorld._m03, unity_ObjectToWorld._m13, unity_ObjectToWorld._m23);
                    float3 p3 = frac(it * 0.1031);
                    p3 += dot(p3, p3.yzx + 33.33);
                    o.lodD = float4(length(it - (_PSXLodEye.w > 0.5 ? _PSXLodEye.xyz : _WorldSpaceCameraPos)), frac((p3.x + p3.y) * p3.z), 0.0, 0.0);
                    // (leaflight) the crown's frame: the instance's origin (the same world point for the mesh and its
                    // far card: FarMatrix puts the card on its mesh's origin) and its height, grown as a far card grows
                    {
                        float lfS = length(float3(unity_ObjectToWorld._m01, unity_ObjectToWorld._m11, unity_ObjectToWorld._m21));
                        float lfG = (_PSXFarGrow.z > 1.0 && _PSXFarGrow.y > _PSXFarGrow.x)
                                  ? lerp(1.0, _PSXFarGrow.z, saturate((o.lodD.x - _PSXFarGrow.x) / (_PSXFarGrow.y - _PSXFarGrow.x))) : 1.0;
                        float3 lfFoot = _PSXCrownFrame.w > 0.0 ? mul(unity_ObjectToWorld, float4(_PSXCrownFrame.xyz, 1.0)).xyz : it;
                        o.crownF = float4(lfFoot, (_PSXCrownFrame.w > 0.0 ? _PSXCrownFrame.w : LEAF_H_M) * lfS * lfG);
                    }
                    // TREE MATCH: a tree's FAR CARD TURNS TO THE EYE about the tree's
                    // own upright (_PSXCrownCard.z = n > 0), wearing the nearest of the
                    // 2n pictures taken round its mesh (n over the half turn, in a row
                    // on its sheet; the other half are those mirrored: a tree seen from
                    // behind is its own outline flipped). A cross of two fixed cards
                    // showed a crown 0.79 of its width from 30 degrees off a card and
                    // 0.71 from 45 - the outline changed at the hand-over.
                    if (_PSXCrownCard.z > 0.5)
                    {
                        float3 ccFoot = _PSXGrowFoot.xyz;
                        float3 ccEye = mul(unity_WorldToObject, float4(_WorldSpaceCameraPos, 1.0)).xyz - ccFoot;
                        float ccTh = atan2(-ccEye.x, -ccEye.z);
                        float ccN = _PSXCrownCard.z;
                        float ccF = ccTh / (3.14159265 / ccN);
                        // (VIEW FADE, _PSXCrownCard.w = b > 0: the two views either side of the
                        // eye's bearing - the one at or before it, ccK, and the next, ccK2 - and
                        // within b of a view step of the half-way bearing between them the next
                        // one takes a 2 x 2 pixel screen-door share of the card, 0 to all of it
                        // across the band, ALWAYS by the same pixels for the same pair, so no
                        // pixel flips back and forth; outside the band the nearer view whole.
                        // b = 0: the nearer view whole, switched at the half-way bearing - an
                        // eye passing a far tree saw its leaves and outline jump every 45 degrees.)
                        float ccK = floor(ccF);
                        float ccT = ccF - ccK;
                        float ccK2 = ccK + 1.0;
                        float ccW = _PSXCrownCard.w > 0.0 ? saturate((ccT - (0.5 - _PSXCrownCard.w)) / (2.0 * _PSXCrownCard.w)) : step(0.5, ccT);
                        ccK -= 2.0 * ccN * floor(ccK / (2.0 * ccN));
                        bool ccMir = ccK > ccN - 0.5;
                        if (ccMir) ccK -= ccN;
                        ccK2 -= 2.0 * ccN * floor(ccK2 / (2.0 * ccN));
                        bool ccMir2 = ccK2 > ccN - 0.5;
                        if (ccMir2) ccK2 -= ccN;
                        float3 ccP = v.vertex.xyz - ccFoot;
                        float ccS, ccC;
                        sincos(ccTh, ccS, ccC);
                        v.vertex.xyz = ccFoot + float3(ccC * ccP.x, ccP.y, -ccS * ccP.x);
                        float ccU = v.uv.x;
                        v.uv.x = (ccMir ? 1.0 / ccN - ccU : ccU) + ccK / ccN;
                        o.lodD.zw = float2((ccMir2 ? 1.0 / ccN - ccU : ccU) + ccK2 / ccN, ccW);
                    }
                    // A THINNED plant at its draw limit SHRINKS to nothing about
                    // its own origin rather than dissolving in a screen-door
                    // dither (owner: "a speckled dotted effect" in game).
                    if (_PSXFarGrow.z > 1.0 && _PSXFarGrow.y > _PSXFarGrow.x)
                        v.vertex.xyz = _PSXGrowFoot.xyz + (v.vertex.xyz - _PSXGrowFoot.xyz) * lerp(1.0, _PSXFarGrow.z, saturate((o.lodD.x - _PSXFarGrow.x) / (_PSXFarGrow.y - _PSXFarGrow.x)));
                    if (_PSXLodThin.x > 0.0 && _PSXLodFade.w > _PSXLodFade.z)
                    {
                        float lv = o.lodD.x / lerp(_PSXLodThin.x, 1.0, o.lodD.y);
                        v.vertex.xyz *= 1.0 - saturate((lv - _PSXLodFade.z) / (_PSXLodFade.w - _PSXLodFade.z));
                    }
                }
            #endif
            #ifdef PSX_FURNITURE
                // A WIRE: the ribbon stood across its line, square to the eye,
                // at least WIRE_MIN_PX pixels wide, collapsed past WIRE_GONE.
                float wireFade = 0.0;
                if (v.wire.y > 0.0)
                {
                    float3 wc = mul(unity_ObjectToWorld, v.vertex).xyz;
                    float3 wt = mul((float3x3)unity_ObjectToWorld, v.normal);
                    float wt2 = dot(wt, wt);
                    wt = wt2 > 1e-8 ? wt * rsqrt(wt2) : float3(1, 0, 0);
                    float3 toCam = _WorldSpaceCameraPos - wc;
                    float wd = max(length(toCam), 1e-3);
                    float3 across = cross(wt, toCam / wd);
                    float ac2 = dot(across, across);
                    across = ac2 > 1e-8 ? across * rsqrt(ac2) : float3(0, 1, 0);
                    // one framebuffer pixel at this distance
                    float onePx = 2.0 * wd / max(abs(UNITY_MATRIX_P[1][1]) * _ScreenParams.y, 1.0);
                    // (ROADS-1B) an ORTHOGRAPHIC camera (the editor's plan shots; no game camera in the city is one): a pixel is
                    // the same size at every distance. The perspective formula made a wire 150 m under a plan camera 7-8 m wide:
                    // the "pale flat bands along the pole runs" of the census's top views
                    if (unity_OrthoParams.w > 0.5) onePx = 2.0 * unity_OrthoParams.y / max(_ScreenParams.y, 1.0);
                    float hw = max(v.wire.y, 0.5 * WIRE_MIN_PX * onePx) * step(wd, WIRE_GONE);
                    wc += across * (v.wire.x * hw);
                    v.vertex = mul(unity_WorldToObject, float4(wc, 1.0));
                    // lit as a face looking up: the sky's colour, dark anyway
                    v.normal = mul((float3x3)unity_WorldToObject, float3(0, 1, 0));
                    wireFade = saturate((wd - WIRE_FADE_NEAR) / WIRE_FADE_SPAN);
                    // (wet-look-1217, FAR KEEPS ITS LIGHT; the owner's slide 16: "distant objects glow with the color
                    // of the sky") a far wire was faded INTO THE FOG - the sky's horizon colour - while it stood one
                    // pixel wide in front of dark trees or the road: a pale blue line on a pole, a pale strip across
                    // the far road. Now it keeps its own dark colour and goes by its WIDTH instead, to nothing over
                    // the same 100-180 m (no extra fog).
                    if (_PSXWetLook.z > 0.5)
                    {
                        wc += across * (v.wire.x * hw * -wireFade);
                        v.vertex = mul(unity_WorldToObject, float4(wc, 1.0));
                        wireFade = 0.0;
                    }
                }
            #endif
                // A CROWN MEMBER (the block above CROWN_MIN_PX), never pulled in.
                // The needle: pushed out from its axis to half a pixel (its tip,
                // a point, stays a point). A fin: across its blade half a pixel
                // either side of its outer edge, and back from that edge a whole
                // pixel (it has one side there), so it is a pixel wide face-on
                // or edge-on. A fin's skyline lead, in depth steps: full while its
                // outward bearing is no more than square to the eye, none once it
                // faces away (the ring's far side keeps its depth).
                float crownLead = 0.0;
            #ifdef PSX_FACADE
                if (v.fac.w < -0.5 && v.fac.z > -8000.0)   // (uptown-1224: not a wall's rib, whose w is a bearing too)
                {
                    float3 mc = mul(unity_ObjectToWorld, v.vertex).xyz;
                    float3 mo = mul((float3x3)unity_ObjectToWorld, float3(v.fac.x, 0.0, v.fac.y));
                    float md = max(length(_WorldSpaceCameraPos - mc), 1e-3);
                    float mPx = 2.0 * md / max(abs(UNITY_MATRIX_P[1][1]) * _ScreenParams.y, 1.0);
                    float mHalf = 0.5 * CROWN_MIN_PX * mPx;
                    float3 mOut = normalize(mul((float3x3)unity_ObjectToWorld, float3(cos(v.fac.z), 0.0, sin(v.fac.z))));
                    float3 mPush;
                    if (v.fac.w > -1.5)
                    {
                        float3 mN = float3(-mOut.z, 0.0, mOut.x);
                        float mT = dot(mo, mN), mS = -dot(mo, mOut);
                        float mT2 = mT >= 0.0 ? max(mT, mHalf) : min(mT, -mHalf);
                        float mS2 = mS > 1e-3 ? max(mS, 2.0 * mHalf) : mS;
                        mPush = mN * (mT2 - mT) - mOut * (mS2 - mS);
                        float2 mEye = _WorldSpaceCameraPos.xz - mc.xz;
                        crownLead = saturate(dot(mOut.xz, mEye) * rsqrt(max(dot(mEye, mEye), 1e-8)) * 3.0 + 1.0) * CROWN_LEAD_STEPS;
                    }
                    else
                    {
                        float moL = length(mo);
                        mPush = moL > 1e-4 ? mo * (max(moL, mHalf) / moL - 1.0) : float3(0.0, 0.0, 0.0);
                    }
                    mc += mPush;
                    v.vertex = mul(unity_WorldToObject, float4(mc, 1.0));
                }
                // AN UPTOWN WALL'S RIB OR SLAB EDGE (CityMeshes.UptownTrim.cs): x across the bar from its middle line, y out of
                // the wall, w the wall's bearing. Whole while it is over a pixel and a third thick, drawn in to nothing at half
                // a pixel; nothing while the look is off.
              #ifdef UPTOWN_WALL
                if (v.fac.z < -8000.0 && v.fac.z > -9000.0)   // (-9100: a tower's modelled profile, TowerRelief.cs)
              #else
                if (v.fac.z < -8000.0)
              #endif
                {
                    float barK = 0.0;
                  #ifdef UPTOWN_WALL
                    float barD = max(length(_WorldSpaceCameraPos - mul(unity_ObjectToWorld, v.vertex).xyz), 1e-3);
                    barK = step(0.5, _UptownOn) * saturate((abs(v.fac.x) * abs(UNITY_MATRIX_P[1][1]) * _ScreenParams.y / barD - 0.5) * 1.2);
                    // (the far copies have none: gone before the tile hands its walls over to them at _PSXFogNear, 951 m on the PC. By its
                    // thickness alone the widest rib still stood there at 4K, and went out in one frame)
                    if (_PSXTileFadeOn.x > 0.5) barK *= saturate((_PSXFogNear - barD) / max(0.25 * _PSXFogNear, 1.0));
                  #endif
                    float2 barN = float2(cos(v.fac.w), sin(v.fac.w));
                    float3 barA = v.fac.z < -8196.0 ? float3(0.0, 1.0, 0.0) : float3(-barN.y, 0.0, barN.x);
                    // (gone: every corner on the bar's middle line, no area to draw)
                    v.vertex.xyz -= (float3(barN.x, 0.0, barN.y) * v.fac.y + barA * v.fac.x) * (1.0 - barK);
                }
            #endif
                // THE FAR LAND'S WOODS (_FarBump, above): the crowns' height on
                // a wooded vertex past the far trees' reach
                if (_SkyFarLand > 1.5 && v.uv.x < 1.5)
                {
                    float3 bw = mul(unity_ObjectToWorld, v.vertex).xyz;
                    float bd = length(bw.xz - _WorldSpaceCameraPos.xz);
                    // (city perf round 1: _FarBump.w the crowns' own unevenness - each
                    // node's wood a hash of its place taller or lower, so a far
                    // treeline is ragged as a canopy is, not a smooth hill; 0 = smooth)
                    float jag = frac(sin(dot(floor(bw.xz / 64.0), float2(12.9898, 78.233))) * 43758.5453);
                    float crown = lerp(1.0, 0.55 + 0.9 * jag, _FarBump.w);
                    bw.y += _FarBump.x * crown * saturate(v.uv.x) * smoothstep(_FarBump.y, max(_FarBump.z, _FarBump.y + 1.0), bd);
                    v.vertex = mul(unity_WorldToObject, float4(bw, 1.0));
                }
                float4 clipPos;
                if (_Skyline > 0.0)
                {
                    float3 sw = mul(unity_ObjectToWorld, v.vertex).xyz;
                    float3 rel = sw - _WorldSpaceCameraPos;
                    float sd = length(rel);
                    float sF = _ProjectionParams.z * SKYLINE_FAR;
                    float sA = min(_PSXFogNear, sF - 30.0);
                    sA = sA < 50.0 ? min(50.0, sF * 0.5) : sA;
                    float span = max((sF - sA) * SKYLINE_BAND, 1.0);
                    float spanE = span * (1.0 - SKYLINE_TAIL);
                    float sx = max(sd - sA, 0.0);
                    float sT0 = SKYLINE_TAIL_FROM * spanE;
                    float sTail = saturate(log(1.0 + max(sx - sT0, 0.0) / SKYLINE_TAIL_C)
                                         / log(1.0 + max(SKYLINE_TAIL_TO - sA - sT0, 1.0) / SKYLINE_TAIL_C));
                    float sdc = sd <= sA ? sd : sA + spanE * (1.0 - exp(-sx / spanE)) + span * SKYLINE_TAIL * sTail;
                    // a crown member's lead: depth steps at the squeezed distance (z^2 / near / 2^24)
                    sdc -= crownLead * sdc * sdc / (max(_ProjectionParams.y, 1e-3) * 16777216.0);
                    clipPos = mul(UNITY_MATRIX_VP, float4(_WorldSpaceCameraPos + rel * (sdc / max(sd, 1e-3)), 1.0));
                    // THE SKYLINE'S OWN DEPTH: draw 1 the real point's eye depth
                    // on its own range (affine in 1/z, so a face's depth is exact
                    // across the squeezed triangle: the same rays), draw 2 the far
                    // plane, draw 3 the squeeze above, untouched.
                    if (_SkylinePass > 0.5 && _SkylinePass < 2.5)
                    {
                        float d01 = 0.999999;
                        if (_SkylinePass < 1.5)
                        {
                            float zr = clamp(-dot(UNITY_MATRIX_V[2].xyz, rel) - _SkyLeadM, SKYLINE_OWN_NEAR, SKYLINE_OWN_FAR);
                            d01 = (1.0 / SKYLINE_OWN_NEAR - 1.0 / zr) / (1.0 / SKYLINE_OWN_NEAR - 1.0 / SKYLINE_OWN_FAR);
                        }
                        clipPos.z = lerp(UNITY_NEAR_CLIP_VALUE, SKYLINE_FAR_CLIP, d01) * clipPos.w;
                    }
                }
                else clipPos = UnityObjectToClipPos(v.vertex);

                // Vertex snapping: quantize NDC xy to the render target grid.
                if (_PSXSnap > 0.5 && clipPos.w > 0.0)
                {
                    float2 grid = _ScreenParams.xy * 0.5;
                    float2 ndc = clipPos.xy / clipPos.w;
                    ndc = floor(ndc * grid + 0.5) / grid;
                    clipPos.xy = ndc * clipPos.w;
                }
                o.pos = clipPos;
                float k = lerp(1.0, max(clipPos.w, 1e-4), _Affine);
                o.uvw = float3(TRANSFORM_TEX(v.uv, _MainTex) * k, k);

                // Per-vertex diffuse (half-lambert-ish so shaded sides stay readable).
                // Guarded: a zero-length normal makes normalize() produce NaN, and
                // GLSL ES leaves clamp(NaN) undefined, so a WebGL driver that
                // propagates it renders garbage rather than merely flat shading.
                float3 rawN = UnityObjectToWorldNormal(v.normal);
                float nl2 = dot(rawN, rawN);
                float3 n = nl2 > 1e-8 ? rawN * rsqrt(nl2) : float3(0, 1, 0);
                // (rockshade-1223, LAB "rockshade", RockShade.cs) THE ROCK CUTS' SECOND LIGHT. The relief's facets are lit one by one
                // (every triangle its own normal, and a baked sky share that is the wrong way round on them): hard squares, some
                // near black. The builder keeps a second light in the free bytes of the vertex colour: g the sky's share taken from
                // the cut round the vertex, b and a the smoothed normal (octahedral, +y the middle).
                // a at 1: never measured (an older bake, and the tunnels, whose vertex colour is a tint).
                float rkShare = v.color.r;
                float3 rkFacet = n;
                float rkUnder = 0.0;
                [branch] if (_RockShade > 0.5 && v.color.a < 0.994)
                {
                    float2 oc = v.color.ba * 2.0 - 1.0;
                    float3 on = float3(oc.x, 1.0 - abs(oc.x) - abs(oc.y), oc.y);
                    if (on.y < 0.0) on.xz = (1.0 - abs(on.zx)) * float2(on.x >= 0.0 ? 1.0 : -1.0, on.z >= 0.0 ? 1.0 : -1.0);
                    n = normalize(UnityObjectToWorldNormal(on));
                    rkShare = v.color.g;
                    rkUnder = saturate(0.2 - n.y) / 1.2;
                }
                float3 wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                // A face drawn from both sides is lit from the side you SEE.
                // The vertex normal points out of the front, so from behind
                // every card would take the light of the face turned away â€”
                // the sunlit side of a tree drawn in shadow. Per vertex is
                // exact here: the camera is on one side of a flat card, so all
                // four corners agree. Only when culling is off; a closed mesh
                // never shows its back.
                if (_Cull < 0.5 && dot(n, _WorldSpaceCameraPos - wpos) < 0.0) n = -n;
                // TREE MATCH: a tree's far CARD is lit as its CROWN is, not as a flat
                // board. A crown shows the eye leaves facing every way in the half
                // of space turned toward it: the mean of those normals is half the
                // direction to the eye (0.64 of it for a bare tree's limbs, turned
                // round their own axes). Both cards of the cross, at every vertex,
                // take that - so the card answers the sun as its mesh does from
                // any side at any hour (a flat board with its own normal measured
                // 1.6 to 1.8 times its mesh at noon, and darker than it at dusk).
                // (from the vertex itself: a far card is small in the view, so its
                // corners agree - and a tile's merged card mesh has no origin of its own)
                if (_PSXCrownCard.x > 0.0)
                    n = normalize(_WorldSpaceCameraPos - wpos) * _PSXCrownCard.x + float3(0.0, _PSXCrownCard.y, 0.0);
                float ndl = saturate(dot(n, normalize(_PSXLightDir.xyz)));
                // Hemispheric: the sky's colour from above, the plain ambient
                // from the side and below. A cheap per-vertex lerp, and the
                // one thing that makes a roof under a blue sky read as being
                // under a blue sky.
                half3 amb = lerp(_PSXAmbient.rgb, _PSXSkyAmbient.rgb, saturate(n.y));
                // (rockshade) what the lit road and verge throw back up at a cut's undersides: they never were black.
                // A cut turned from the sun stands over a road in its own shadow: nothing to throw.
                float3 rkL = normalize(_PSXLightDir.xyz);
                amb += (half3)(_PSXLightColor.rgb * float3(0.30, 0.25, 0.19) * (rkUnder * saturate(rkL.y) * saturate(0.3 + 1.2 * dot(n.xz, rkL.xz))));
                // FOLIAGE LIGHT (the mountain forest's leaves, _LeafVivid.z):
                // a leaf is not a wall. Turned from the sun it still passes
                // light (wrap), looked at against the sun it glows
                // (translucency), and it sees the sky all round a crown. All of
                // it rides on the hour's own sun and sky, so dusk, overcast and
                // shade dim it (owner 2026-11-08: a flat brightness boost had
                // the leaves "getting direct sunlight, even when it is dusk").
                if (_LeafVivid.z > 0.5)
                {
                    float3 lDir = normalize(_PSXLightDir.xyz);
                    float wrapL = saturate((dot(n, lDir) + 0.55) / 1.55);
                    float3 vDir = normalize(wpos - _WorldSpaceCameraPos);
                    float transL = pow(saturate(dot(vDir, lDir)), 3.0) * 0.55;
                    // A FOREST'S OWN SHADE: the lower the sun, the more trees
                    // stand between it and any one leaf - at dusk a forest is
                    // lit at its edges and crowns, not all through. Measured:
                    // without it the leaves held 1.95x the road at dusk (the
                    // old cards 1.73x, noon 1.03x for both).
                    float canopy = lerp(0.3, 1.0, saturate(lDir.y / 0.55));
                    // (rainlook 11-27, RainLook.DuskLeaves, _PSXLookOff2.x 0; the owner: "trees in daylight or
                    // dusk seem to be glowing like objects in a blacklight") The 0.3 floor kept a third of a
                    // grazing sun on every leaf, wrapped round the crown, unshadowed (a cutout takes no leaf
                    // shade): measured on West Trade at DUSK (the sun 2.5 degrees up) the crowns held 2.24x the
                    // road's luminance and 1.33x the SKY's. A sun at the horizon reaches next to none of a
                    // crown's leaves through the others: the share now goes to 0.05 there, rising smoothly to
                    // the whole of it by 30 degrees (afternoon and noon as before). Not at night (_PSXNight 1):
                    // the night look is the bit-for-bit same.
                    if (_PSXLookOff2.x < 0.5)
                        canopy = lerp(canopy, lerp(0.05, 1.0, smoothstep(0.0, 0.55, lDir.y)), saturate((1.0 - _PSXNight) * 8.0));
                    ndl = saturate(wrapL + transL) * canopy;
                    // DEFINITION where the sky is most of the light (dusk,
                    // overcast, shade - owner: "It all just blends to one
                    // color. No definition or shadows"): the sky by which way
                    // a leaf faces (crown tops lit, undersides not); the lower
                    // part of a tree in its own shade (metres above the
                    // instance's foot); and each tree its own shade of light.
                    amb = lerp(_PSXAmbient.rgb, _PSXSkyAmbient.rgb, saturate(n.y * 0.5 + 0.5));
                    float hUp = wpos.y - unity_ObjectToWorld._m13;
                    // and INSIDE the crown: near the trunk's axis a leaf has
                    // the rest of the crown all round it
                    float rOut = length(wpos.xz - float2(unity_ObjectToWorld._m03, unity_ObjectToWorld._m23));
                    float crownAO = lerp(0.38, 1.0, saturate(hUp / 16.0)) * lerp(0.5, 1.0, saturate(rOut / 5.0));
                    // FALL 2 (the fallcolour round; _LeafFall on the fall leaves only): A TURNED LEAF
                    // GLOWS. His pictures' canopy is lit through the leaf - 5-13 % of it darker than
                    // L 0.30, where ours was 56-71 % under a clear noon (scratchpad fallcolour
                    // measure1): a crown's inside is not a cave, light comes down through the leaves
                    // above. The crown's own shade kept but shallower, and a share of the hour's sky
                    // and sun passed THROUGH the canopy onto every leaf whichever way it faces (the
                    // sun's share by the canopy factor, so dusk and overcast stay their own).
                    if (_LeafFall.x > 0.5 && _PSXFallPhase.x > 0.5)
                    {
                        // (rainlook 11-27, RainLook.DuskLeaves, _PSXLookOff2.x 0; the owner: "trees in daylight or
                        // dusk seem to be glowing like objects in a blacklight") The light let THROUGH the canopy
                        // and the shallower crown shade are a high sun's: they now fade as the sun goes down (a
                        // forest at a low sun is lit at its edges, the leaves inside in each other's shade), and
                        // not at all at night (_PSXNight 1), so the night look is the bit-for-bit same.
                        float thruK = 1.0;
                        if (_PSXLookOff2.x < 0.5)
                            thruK = lerp(1.0, saturate(lDir.y / 0.5), saturate((1.0 - _PSXNight) * 8.0));
                        crownAO = lerp(crownAO, lerp(FALL2_AO_FLOOR, 1.0, crownAO), thruK);
                        amb += (_PSXSkyAmbient.rgb * FALL2_THRU_SKY + _PSXLightColor.rgb * (FALL2_THRU_SUN * canopy)) * (crownAO * thruK);
                    }
                    amb *= crownAO;
                    ndl *= sqrt(crownAO);
                #ifdef PSX_LODFADE
                    float treeVar = lerp(0.7, 1.2, o.lodD.y);
                    amb *= treeVar;
                    ndl *= treeVar;
                    // (trees 12-01b) A CONIFER'S OWN SHADE (_NeedleShade.x > 0: the conifer models' needles). A cutout
                    // takes no leaf shade, and a broadleaf crown's shade came from its neighbours; in winter the
                    // beeches round a fir are bare, nothing shades it, and the wrap and the sky lit it evenly top to
                    // bottom (the owner, PC89/PC90 winter: "the new green trees are very bright"). Now its cone shades
                    // itself: the needles deep inside it, the undersides and the low tiers take less sun and sky.
                    if (_NeedleShade.x > 0.0 && o.crownF.w > 0.0)
                    {
                        float ndH = o.crownF.w;
                        float ndHf = saturate((wpos.y - o.crownF.y) / ndH);
                        float ndR = max((1.0 - ndHf) * ndH * NEEDLE_CONE, 0.6);
                        float ndDepth = 1.0 - saturate(length(wpos.xz - o.crownF.xz) / ndR);
                        float ndAO = lerp(1.0, NEEDLE_CORE, ndDepth) * lerp(NEEDLE_UNDER, 1.0, saturate(n.y * 0.5 + 0.5)) * lerp(NEEDLE_LOW, 1.0, ndHf);
                        // (a far card: the mean its model's seen needles take, no step at the hand-over)
                        if (_PSXCrownCard.z > 0.5) ndAO = NEEDLE_CARD;
                        ndAO = lerp(1.0, ndAO, _NeedleShade.x);
                        amb *= ndAO;
                        ndl *= ndAO;
                    }
                #endif
                }
                half3 sunL = _PSXLightColor.rgb * ndl;
                sunL *= PSXShowerSunK(wpos.xz);     // (weatherlayers-1223) under a shower's cloud, or out in the sun beside it
                // THE FAR LAND'S LOOK (above): its albedo rides on its light (its
                // texture is white), so a far field mottles grass, oak and pine
                // with no new interpolator
                if (_SkyFarLand > 1.5)
                {
                    // THE FAR LAND'S COVER (above): the open ground is the grass,
                    // the roofs and the pavement by their shares, the woods over it
                    float coverQ = floor(v.uv.y * 0.5);
                    float farPine = saturate(v.uv.y - 2.0 * coverQ);
                    float farBld = fmod(coverQ, 8.0) / 7.0, farPav = floor(coverQ / 8.0) / 7.0;
                    float farSum = max(1.0, farBld + farPav);
                    farBld /= farSum; farPav /= farSum;
                    float3 farRoadC = _FarRoad.rgb;
                #if defined(SHADER_API_D3D11) || defined(SHADER_API_D3D12)
                    farRoadC *= PSXAsphFarGain();   // (asphalt-1221) the far roads and lots with the near ones: 1 while the road surface is off
                #endif
                    float3 farOpen = _FarGround.rgb * saturate(1.0 - farBld - farPav) + _FarRoof.rgb * farBld + farRoadC * farPav;
                    float3 farTint = v.uv.x > 2.5 ? _FarWater.rgb
                                   : v.uv.x > 1.5 ? farRoadC
                                   : lerp(farOpen, lerp(_FarBroad.rgb, _FarPine.rgb, farPine), saturate(v.uv.x));
                    amb *= farTint;
                    sunL *= farTint;
                }
                // No hour applied (an interior): the old light, clamped HERE
                // and handed on whole, so the pixel shader's sum is the very
                // number it used to be given.
                // HOUSE WALLS (CityMeshes.HouseWalls.cs): a house's siding colour, x2 the vertex colour (128 grey = as painted)
                // (houses round 3: 2 = the roof shingles - only vertices marked alpha 1 by the house roofs take it)
                half3 hkL = half3(1, 1, 1);
                if (_HouseTint > 0.5 && (_HouseTint < 1.5 || v.color.a > 0.99)) { half3 hk = (half3)(v.color.rgb * 2.0); amb *= hk; sunL *= hk; if (_PSXPaintLamp > 0.5) hkL = hk; }
            #ifdef PSX_PAINTVARY
                o.paint = hkL;
            #endif
                if (_PSXSunModel < 0.5) { amb = saturate(amb + sunL); sunL = half3(0, 0, 0); }
            #ifdef PSX_BAKEDSKY
                // no hour applied, the sun is inside amb: leave it whole
                o.amb = half4(amb, _PSXSunModel < 0.5 || _SkyShareOff > 0.5 ? 1.0 : rkShare);
            #else
                o.amb = amb;
            #endif
                o.sun = sunL;
                o.wpos = wpos;
                o.wnrm = n;

                // Manual fog by view distance: a linear band, bent by a curve
                float dist = length(mul(UNITY_MATRIX_MV, v.vertex).xyz);
                float fogT = saturate((dist - _PSXFogNear) / max(_PSXFogFar - _PSXFogNear, 1.0));
                o.fog = pow(fogT, max(_PSXFogCurve, 1.0));
                if (_Skyline > 0.0) o.fog = 1.0 - exp(-dist / _Skyline);
            #ifdef PSX_FURNITURE
                o.fog = max(o.fog, wireFade);
            #endif
                o.ring = PSXFogRing(wpos - _WorldSpaceCameraPos, _PSXSkyRotation);
                // ...never brighter than the sky behind it (PSXFarHaze.cginc), the blue distance too
                bool farAir = _PSXAerial.w > 0.5;
                o.ring = PSXFarHazeRing(o.ring, wpos - _WorldSpaceCameraPos, max(o.fog, farAir && dist > _PSXAerial.x ? 1.0 : 0.0),
                                        farAir ? _PSXAerialCol.rgb : float3(0, 0, 0));
            #ifdef PSX_ATLAS
                float4 cell = floor(v.color * 255.0 + 0.5);
                float px = max(_AtlasPx, 1.0);
                o.atlas = float4((cell.xy + 0.5) / px, cell.zz / px);
            #endif
            #ifdef PSX_FACADE
                // alpha = column x 32, + 16 for METAL (a crown, a roof shape,
                // OSM metal): w = column + 0.5 for metal, read back by floor
                // with a quarter's margin either way
                // (+ 8 for a floodlit CROWN, leftovers 2026-10-05: w = column
                // + 0.5 metal + 0.25 crown)
                float fa8 = floor(v.color.a * 255.0 + 0.5);
                float fcol = floor(fa8 / 32.0 + 0.01);
                float frem = fa8 - fcol * 32.0;
                float fmet = step(15.5, frem);
                // (+ 0..7, w + index / 80, under the crown's quarter with room
                // to spare: the 1990s city's flood code 0..3 + 4 for a HOME -
                // CityMeshes.NightCrowns, FacadeHomeBit; was the LED colour)
                float fcrn = step(7.5, frem - 16.0 * fmet);
                float fled = frem - 16.0 * fmet - 8.0 * fcrn;
                // BUILDING PASS: columns 8-15 - the red channel's low bit (CityMeshes.TintR)
                fcol += 8.0 * fmod(floor(v.color.r * 255.0 + 0.5), 2.0);
                o.facade = float4(v.color.rgb * 2.0, fcol + 0.5 * fmet + 0.25 * fcrn + fled / 80.0);
                o.fac = v.fac;
              #ifdef UPTOWN_WALL
                if (v.fac.z < -8000.0 && v.fac.z > -9000.0) o.fac = float4(0.0, 0.0, -8192.0, 0.0);
              #else
                if (v.fac.z < -8000.0) o.fac = float4(0.0, 0.0, -8192.0, 0.0);
              #endif
            #endif
                // CITY POP-IN: this draw's tile in the fade table - a tile's
                // object by its origin (the tile root's corner; a prop at its
                // lot), a proxy or skyline copy by its building's tile (UV2)
                o.tileUV = float3(0.0, 0.0, 1.0);
            #ifdef PSX_ROAD_ID
                o.road = float4(0.0, 0.0, 0.0, 0.0);
                if (_RoadLane.z > 0.5 && _RoadLane2.w < 80.0 && v.color.a < 0.5)
                {
                    float3 rc = floor(v.color.rgb * 255.0 + 0.5);
                    float rh = floor(rc.g / 16.0);
                    o.road = float4((rc.r + (rc.g - rh * 16.0) * 256.0) * _RoadLane2.y, rc.b, rh, floor(v.color.a * 255.0 + 0.5) * 0.1);
                }
                // a stage's side road or lot (asphalt2-1222, PSXRacingBuilder.StageSideRoads.SideAge): the scene build's own numbers
                if (_RoadLane.z < -0.5 && v.uv2.w > 255.5) o.road = float4(v.uv2.x * 4.0, v.uv2.z, v.uv2.w, v.uv2.y);
            #endif
                if (_RockShade > 0.5) o.tileUV = rkFacet;   // (rockshade) the facet's own normal: no rock is a proxy, a sign or a far crown
                if (_HorizonShell > 0.5) o.tileUV.x = v.color.a * FOL_SHELL_TOP;
                float tileFade = PSXTileFadeMode();
                if (tileFade > 0.5)
                {
                    float2 tl = floor(float2(unity_ObjectToWorld._m03, unity_ObjectToWorld._m23) / 256.0 + 1e-5);
                    float cov = 1.0;
                    if ((tileFade > 1.5 && tileFade < 2.5) || tileFade > 4.5)
                    {
                        cov = v.uv2.x > 256.0 ? 0.0 : 1.0;
                        tl = v.uv2.xy - float2(512.0 * (1.0 - cov), 0.0);
                    }
                    o.tileUV = float3((tl + 0.5) / 32.0, cov);
                }
                // LIT GUIDE SIGNS (signs round 2): the vertex's share of its
                // luminaires' light rides in tileUV.z (a guide draw is never a
                // proxy, the only reader of z): no new interpolator
                if (_NightVtx > 0.5) o.tileUV.z = v.uv2.x;
                if (_WoodFloor.x > 0.5) o.tileUV.z = v.color.a;   // (ground-1224: metres inside the wood; no proxy, no sign)
                if (_LawnRim.x > 0.5 || _NightVtx > 1.5) o.tileUV.x = v.uv2.y;   // (a town's lawn: how far out of it; a town's sash: its own number)
                // THE GUIDE LEGENDS LEAD (signs round 2, the glyph fix): a legend
                // mosaic's vertex (UV2.y 1) is pulled GUIDE_LEAD_STEPS steps of a
                // 24-bit depth buffer toward the eye along its own ray - the same
                // pixel - so the green backing a few cm behind it (only there to
                // fill a hairline crack of the mosaic) never wins the depth test
                // in bands at a distance (I-85 exit 36's "6"). At most
                // GUIDE_LEAD_MAX: the catwalk and the luminaires below a panel
                // (0.85-0.95 m in front) cover its foot on screen only within ~12 m.
                if (_NightVtx > 0.5 && _NightVtx < 1.5 && v.uv2.y > 0.5)
                {
                    float3 relL = wpos - _WorldSpaceCameraPos;
                    float dL = length(relL);
                    float leadL = min(GUIDE_LEAD_STEPS * 2.0 * dL * dL / (max(_ProjectionParams.y, 1e-3) * 16777216.0), GUIDE_LEAD_MAX);
                    float4 cL = mul(UNITY_MATRIX_VP, float4(wpos - relL * (leadL / max(dL, 1e-3)), 1.0));
                    o.pos.z = cL.z / max(cL.w, 1e-6) * o.pos.w;
                }
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float2 uv = i.uvw.xy / i.uvw.z;
            #ifdef PSX_ATLAS
                uv = i.atlas.xy + frac(uv) * i.atlas.zw;
            #endif
                // (snow 12-21, SnowHD.cs) the snowy ground on the world plane at the pack's tile: a uniform branch,
                // taken before every derivative below, so the HD normal's frame and the mips follow it. Not folded
                // (a fold puts a one-pixel wrong-mip line on the ground at each period): the position itself holds
                // ~1 mm at 8 km, a texel of the 2048 snow at its 2 m tile.
                // (the ploughed bank, _SnowBank: its own metres over its surface - its faces are steep, and a plane from above
                // smears down them)
                if (_SnowWorld > 0.0) uv = (_SnowBank > 0.5 ? uv : i.wpos.xz) * _SnowWorld;
            #ifdef PSX_LODFADE
                // TREE MATCH VIEW FADE: a 2 x 2 pixel screen-door share of the far
                // card wears its next view (whole pixel quads, so the texture's mip
                // is taken within one view); all of it past the band
                if (i.lodD.w > 0.0)
                {
                    float2 vpx = floor(i.pos.xy * 0.5);
                    float vdith = frac(52.9829189 * frac(dot(vpx, float2(0.06711056, 0.00583715)) + 0.37));
                    if (i.lodD.w > 0.999 || vdith < i.lodD.w) uv.x = i.lodD.z * _MainTex_ST.x + _MainTex_ST.z;
                }
            #endif
                // Where the facade texture repeats, for the lit windows below.
                // Taken HERE, before the clip and outside every branch: a
                // derivative after a discard or inside flow control is
                // undefined on GLES/Vulkan and an error on some D3D compilers.
                float3 gx = ddx(float3(i.wpos.xz, uv.x));
                float3 gy = ddy(float3(i.wpos.xz, uv.x));
                // ...and the world position's own, for the terrain detail's
                // fetch (taken here for the same reason)
                float3 dWx = ddx(i.wpos);
                float3 dWy = ddy(i.wpos);
            #ifdef PSX_HD
                // ...and the uv's, for the HD normal's frame (taken here too)
                float2 uvDx = ddx(uv), uvDy = ddy(uv);
                // THE ROAD BASE (TextureHD road path): the HD maps tile
                // _RoadBaseRepeat times per unit of the road's own uv (4 m along
                // and across the ribbon); every other HD material samples at uv
                float2 rbRep = _RoadBaseOn > 0.5 ? _RoadBaseRepeat.xy : float2(1.0, 1.0);
                float2 hdUV = uv * rbRep;
                float2 hdDx = uvDx * rbRep, hdDy = uvDy * rbRep;
                float rbPaint = 0.0;
                // the gutter pan (road base) and the facade parts: where the
                // HD maps do NOT apply on a material that wears PSX_HD (hdOff 1:
                // a facade column other than 7), and the gutter's own normal
                float hdOff = 0.0, rbGutter = 0.0, gSide = 1.0, rbDayGain = 1.0;
                // ROUND 3: a facade pixel on an HD column (its slice), and its glass mask
                float facArr = 0.0, facGlassHD = 0.0, facSlice = 0.0, facLitK = 1.0;
                float2 gUV = float2(0.0, 0.0), gDx = float2(0.0, 0.0), gDy = float2(0.0, 0.0);
                // (asphalt-1221) the road surface (PSXAsphalt.cginc); asphOn 0: everything as it was
                float asphOn = 0.0;
                PSXAsph asph = (PSXAsph)0;
            #endif
                // the repeat the lit-window hash is anchored to: the TILED uv
                float2 winUV = uv;
                float gtSide = 0.0;   // (tunnel2b) _GroundTri: the side planes' share, their weights
                float3 gtW = 0.0;
                float snSteep = 0.0;  // (snowcar2-1222) this is a snowy ground, and LAB "snowsteep" is on
                float2 snQ = i.wpos.xz;
                float snBare = 0.0;   // ...and how much of the ground shows through here
            #ifdef PSX_FACADE
                float2 fdx = ddx(uv) * float2(1.0 / FACADE_COLS, 1.0);
                float2 fdy = ddy(uv) * float2(1.0 / FACADE_COLS, 1.0);
                float facCol = floor(i.facade.w + 0.1);
                float facMetal = step(0.375, i.facade.w - facCol);
                float facCrown = step(0.125, i.facade.w - facCol - 0.5 * facMetal);
                float facLed = floor((i.facade.w - facCol - 0.5 * facMetal - 0.25 * facCrown) * 80.0 + 0.5);
                // THE 1990s CITY: those low bits are a HOME (4: incandescent
                // windows only) and a crown's FLOOD (0 by the tower's hash, 1
                // warm, 2 metal halide, 3 dark: CityMeshes.NightCrowns)
                float facHome = step(3.5, facLed);
                // (uptown-1224) the building's row, out of the wall code and the wall top: with the look off, and on every tier, the
                // plain descriptor is what is left. (A crown member's w is under 0.)
                float towerID = floor(max(0.0, i.fac.w + 0.5) / 4096.0);
                float wallCode = i.fac.w - towerID * 4096.0;
                float hostID = towerID > 9.5 ? floor((i.fac.z+0.25)/128.0) : towerID;
              #ifdef UPTOWN_WALL
                float2 ribS = float2(ddx(i.fac.x),ddy(i.fac.x));   // (metres along the wall, per pixel: TOWER RIBS below)
                // THE DEAD FIRST (12-29): the far copies are drawn before the world, across the whole picture, and those whose tile stands
                // are thrown away at CITY POP-IN far below. The same two tests here, for the pixels that are gone whole.
                [branch] if (_UptownEarly > 0.5)
                {
                    float goneMode = PSXTileFadeMode();
                    if ((goneMode > 1.5 && goneMode < 2.5) || goneMode > 4.5)
                    {
                        float4 goneT = tex2Dlod(_PSXTileFadeTex, float4(i.tileUV.xy, 0.0, 0.0));
                        float goneF = _ProjectionParams.z * SKYLINE_FAR, goneA = min(_PSXFogNear, goneF - 30.0);
                        goneA = goneA < 50.0 ? min(50.0, goneF * 0.5) : goneA;
                        if ((goneT.r > 0.999 && length(i.wpos - _WorldSpaceCameraPos) <= goneA) || (goneMode < 2.5 && i.tileUV.z > 0.5 && goneT.a < 0.001)) discard;
                    }
                }
                float upNear = 1.0 - _UptownLod*smoothstep(UPT_NEAR_M,UPT_NEAR_M+UPT_NEAR_FADE_M,length(_WorldSpaceCameraPos-i.wpos));
                // the nine towers (1..9; another column's art, its bays kept whole), and every wall of the district (0 or 1)
                float tower = _UptownOn > 0.5 && towerID <= 9.0 && facMetal < 0.5 ? towerID : 0.0;
                tower *= _UptownOldArt > 1.5 ? 1.0 : _UptownOldArt > 0.5 ? 0.0 : UPTOWN_NEW[(int)tower];
                float towerAt = tower;   // (its light, whatever art it wears)
                // THE STREET FLOORS OF A GLASS WALL keep today's art and no neighbour in the panes: at a car's length the new art's soft
                // bars and the mirrored grid stood over the real mullions as ghost lines
                float streetGlass = step(facCol,2.5)*step(uv.y*FAC_T_FLOORS[(int)clamp(facCol,0.0,15.0)],2.0);
                tower *= 1.0 - streetGlass;
                [branch] if (tower > 0.5)
                {
                    // Adapt a change of layout to the target bay count without changing the base mesh.
                    int fromCol = (int)clamp(facCol,0.0,15.0);
                    facCol = UPTOWN_COL[(int)tower];
                    int toCol = (int)facCol;
                    float wallM = i.fac.x + i.fac.y;
                    float sourceBays = FAC_T_BAYS[fromCol], targetBays = FAC_T_BAYS[toCol];
                    float sourceN = wallM / (sourceBays*FAC_T_BAYM[fromCol]);
                    float targetN = wallM / (targetBays*FAC_T_BAYM[toCol]);
                    // Mirror CityMeshes.FacadeReps including its short-wall rule.
                    sourceN = sourceN > 2.5 ? round(sourceN) : max(1.0,round(sourceN*sourceBays))/sourceBays;
                    targetN = targetN > 2.5 ? round(targetN) : max(1.0,round(targetN*targetBays))/targetBays;
                    float2 ratio = float2(targetN / max(0.01,sourceN),FAC_T_FLOORS[fromCol]/FAC_T_FLOORS[toCol]);
                    uv *= ratio;
                    winUV = uv;
                    fdx *= ratio;
                    fdy *= ratio;
                    facHome = tower == 7.0 || tower == 8.0 ? 1.0 : 0.0;
                }
                float district = _UptownOn > 0.5 && hostID > 0.5 && facMetal < 0.5 ? 1.0 : 0.0;
                float wallSlice = tower > 0.5 ? tower : district*step(9.5,hostID)*CLT_COL[(int)clamp(facCol,0.0,15.0)];
                float wallNew = CLT_NEW[(int)clamp(facCol,0.0,15.0)];
              #ifdef CLT_FINISH
                // (uptown4 12-29) R4'S FINISH, on Uptown's own buildings: a wall by its building's row, the pieces that carry none (stone
                // parts, metal, a crown, a modelled profile) by the circle the rows were given in. A far copy draws the whole city's walls in
                // one mesh, and a wall must not change when its tile takes over. The four columns of R4 lie in the wall arrays.
                float2 cltAt = i.wpos.xz-float2(-2400.0,4650.0);
                float cltBare = max(max(facMetal,facCrown),max(step(abs(facCol-7.0),0.5),step(i.fac.z,-3900.0)));
                float cltOn = step(1.5,_UptownOn)*max(step(0.5,hostID),cltBare*step(dot(cltAt,cltAt),1562500.0));
                wallNew = max(wallNew,cltOn*step(0.5,_UptownR4)*CLT_R4[(int)clamp(facCol,0.0,15.0)]);
              #endif
                wallSlice *= tower > 0.5 || _UptownOldArt > 1.5 ? 1.0 : _UptownOldArt > 0.5 ? 0.0 : wallNew;
                wallSlice *= 1.0 - streetGlass;
              #endif
                float facFlood = facLed - 4.0 * step(3.5, facLed);
                // (BLDGCLT 12-23) a home, dark and "metal" at once: a plant's steel window (CityMeshes.LgSteel), lit whole or not at all
                float facPlant = facMetal * facHome * step(2.5, facFlood);
                facMetal *= 1.0 - facPlant;
                // BUILDING PASS: column 7 drawn as a SURFACE (cornices, canopies,
                // roof gear: CityMeshes.BuildingDetail.cs) wraps inside its stone
                // half, or on a metal vertex its aluminium-panel quarter
                float facC7 = step(6.5, facCol) * step(facCol, 7.5);
                float facSub = lerp(1.0, lerp(0.5, 0.25, facMetal), facC7);
                uv = float2((facCol + 0.5 * facMetal * facC7 + frac(uv.x) * facSub) * (1.0 / FACADE_COLS), uv.y);
                // ==== BUILDING PASS (2026-10-28): WINDOWS SET INTO THE WALL ====
                // A punched window's glass stands FAC_INSET_M behind its wall. Near
                // a facade the eye's ray is carried on to that plane (parallax): the
                // glass seen there, or - where the ray meets the opening's side, head
                // or sill on the way - the wall's own texel just outside the opening
                // (what the reveal is built of), shaded as that face (FAC_REVEAL_*).
                // The night mask (R = A = glass) is the opening, so a lit window is
                // set in too, its reveal dark. Curtain walls (0-2) are flush; column
                // 7 is no facade. The wall's own frame (metres per repeat along and
                // up it) as NIGHT-LOOK PASS 5's rooms solve it. _PSXFacInset 0
                // (PSX_FAC_INSET=0) is the flat wall as it was.
                float facReveal = 0.0, facRevealK = 1.0, facWinMask = 0.0;
                {
                    float3 insE = _WorldSpaceCameraPos - i.wpos;
                    float insD = length(insE);
                    float insOn = _PSXFacInset * step(2.5, facCol) * (1.0 - facC7)
                                * (1.0 - smoothstep(FAC_INSET_NEAR, FAC_INSET_FAR, insD));
                    if (insOn > 0.001)
                    {
                        float2 iU = float2(fdx.x, fdy.x) * FACADE_COLS, iV = float2(fdx.y, fdy.y);
                        float iDet = iU.x * iV.y - iV.x * iU.y;
                        float iInv = abs(iDet) > 1e-14 ? 1.0 / iDet : 0.0;
                        float3 tU = (dWx * iV.y - dWy * iV.x) * iInv;
                        float3 tV = (dWy * iU.x - dWx * iU.y) * iInv;
                        float3 Vn = insE / max(insD, 1e-3);
                        float3 Nn = normalize(i.wnrm);
                        float ndv = max(dot(Nn, Vn), 0.12);
                        float3 dP = (Nn - Vn / ndv) * FAC_INSET_M;
                        dP *= min(1.0, FAC_INSET_MAX / max(length(dP), 1e-4));
                        float lu2 = max(dot(tU, tU), 1e-8), lv2 = max(dot(tV, tV), 1e-8);
                        float2 dRep = float2(dot(dP, tU) / lu2, dot(dP, tV) / lv2) * insOn;
                        float4 m0 = tex2Dgrad(_NightMask, uv, fdx, fdy);
                        if (m0.r * m0.a > 0.5)
                        {
                            float2 uvG = float2((facCol + frac(winUV.x + dRep.x)) * (1.0 / FACADE_COLS), winUV.y + dRep.y);
                            float4 mG = tex2Dgrad(_NightMask, uvG, fdx, fdy);
                            facReveal = 1.0 - step(0.5, mG.r * mG.a);
                            float mu = abs(dot(dP, tU)) * rsqrt(lu2), mv = abs(dot(dP, tV)) * rsqrt(lv2);
                            facRevealK = mv > mu ? (dRep.y > 0.0 ? FAC_REVEAL_HEAD : FAC_REVEAL_SILL) : FAC_REVEAL_JAMB;
                            facWinMask = insOn * (1.0 - facReveal);
                            uv = uvG;
                        }
                    }
                }
                // ==== END BUILDING PASS ====
              #ifdef UPTOWN_WALL
                // (the price, 12-29) the atlas is read last, and only where no sheet of its own gives the wall its color: it was read for every
                // pixel and written over
                float4 texF = float4(0.0, 0.0, 0.0, 1.0); float texOld = 1.0;
              #else
                float4 texF = tex2Dgrad(_MainTex, uv, fdx * float2(facSub, 1.0), fdy * float2(facSub, 1.0));
                texF.rgb = PSXTexDecode(texF.rgb, _MainTexRaw);
              #endif
              #ifdef PSX_HD
                // THE COLUMN 7 PARTS (round 2, TextureHD): Codex's HD set for
                // the atlas's column 7 - the same layout, 4x across and 8x up
                // (512 x 2048) - read at the column's own coordinate; every
                // other column keeps the atlas and takes no HD maps (hdOff)
                {
                    float facPartsK = facC7 * step(0.5, _FacadePartsOn);
                  #ifdef CLT_FINISH
                    // (an Uptown material carries the building columns whatever LAB "bldgmat" says: TextureHD.LookColumns)
                    float cltCols = max(cltOn*(1.0-_UptownNoCols),step(0.5,_UptownAllCols));
                    facPartsK *= cltCols;
                  #endif
                    hdOff = 1.0 - facPartsK;
                    hdUV = float2(uv.x * FACADE_COLS - facCol, uv.y);
                    hdDx = float2(fdx.x * FACADE_COLS * facSub, fdx.y);
                    hdDy = float2(fdy.x * FACADE_COLS * facSub, fdy.y);
                  #ifdef CLT_FINISH
                    // (uptown4 12-29) A FOOTBRIDGE'S UNDERSIDE AND ROOF: CityMeshes.EmitSkybridgeLook lays column 7 ONCE over the whole of it, so the
                    // one upright joint of the HD set lay across the street a metre wide. A level stone face whose picture covers more than ten times
                    // the area it should (2 x 8 m) takes it at a slab's size instead: 4 x 2 m, square to Uptown's streets.
                    float3 levelN = normalize(i.wnrm);
                    [branch] if (facPartsK*(1.0-facMetal)*step(0.7,abs(levelN.y)) > 0.5 && length(cross(dWx,dWy)) > 160.0*abs(fdx.x*fdy.y-fdx.y*fdy.x))
                    {
                        const float2 slabU = float2(0.764,0.645)/4.0, slabV = float2(-0.645,0.764)/32.0;
                        hdUV = float2(frac(dot(i.wpos.xz,slabU))*facSub, dot(i.wpos.xz,slabV));
                        hdDx = float2(dot(dWx.xz,slabU)*facSub, dot(dWx.xz,slabV)); hdDy = float2(dot(dWy.xz,slabU)*facSub, dot(dWy.xz,slabV));
                    }
                  #endif
                    [branch] if (facPartsK > 0.5)
                        texF.rgb = PSX_RB_GRAD(_FacadeParts, hdUV, hdDx, hdDy).rgb;
                  #ifdef UPTOWN_WALL
                    texOld = 1.0 - facPartsK;
                  #endif
                  #ifdef UNITY_SEPARATE_TEXTURE_SAMPLER
                    // ROUND 3: every other column from its array slice (same
                    // column-local uv: the column 8x across and 8x up)
                    // (tex4: _FacadeHDOn is the column's slice + 1, 0 = none: the
                    // arrays hold only the delivered columns)
                    float facOnV = PSXFacHDOn(clamp(floor(facCol + 0.5), 0.0, 15.0));
                  #ifdef CLT_FINISH
                    facOnV *= max(cltCols,step(facCol,2.5));
                  #endif
                    facSlice = max(facOnV - 1.0, 0.0);
                    facArr = (_FacadeHDArr > 0.5 && facPartsK < 0.5 && facC7 < 0.5) ? step(0.5, facOnV) : 0.0;
                  #ifdef UPTOWN_WALL
                    if (wallSlice > 0.5) facArr = 0.0;
                  #endif
                    [branch] if (facArr > 0.5)
                    {
                        texF.rgb = _FacadeHDCol.SampleGrad(sampler_HDNormal, float3(hdUV, facSlice), hdDx, hdDy).rgb;
                        hdOff = 0.0;
                        // (street5 12-25) the new sheets' glass is dark by day, as glass is, and the lit window takes its light from the
                        // picture: brick flats would shine half as bright at night as today's. Their lit panes' mean over the old sheet's
                        facLitK = facCol < 3.5 ? 1.0 : facCol < 4.5 ? WIN_HD_C04 : (facCol > 7.5 && facCol < 8.5) ? WIN_HD_C08 : 1.0;
                    }
                  #ifdef UPTOWN_WALL
                    texOld *= 1.0 - facArr;
                  #endif
                  #endif
                }
              #endif
              #ifdef UPTOWN_WALL
                [branch] if (wallSlice > 0.5)
                {
                    float2 tu = float2(uv.x * FACADE_COLS - facCol, uv.y);
                  #ifdef CLT_FINISH
                    [branch] if (cltOn*_UptownR4*CLT_R4[(int)clamp(facCol,0.0,15.0)] > 0.5 && tower < 0.5)
                    {
                        // c13 has four interchangeable loft panes. At full size the glass is
                        // x[64,960) and y[48,424) in each 1024 x 512 row, origin bottom left.
                        // Reassign inside the sash only. Keep all three arrays, repeat derivatives,
                        // the masonry and the night occupancy mask registered.
                        float2 loft = float2(tu.x,frac(tu.y*4.0));
                        float2 paneID = float2(floor(winUV.x),floor(tu.y*4.0));
                        float coord = frac(dot(paneID,float2(0.527,0.318)) + floor(i.facade.r*127.5+0.5)*0.41);
                        float inside = step(abs(loft.x-0.5),0.4375)*step(0.09375,loft.y)*step(loft.y,0.828125);
                        tu.y += (floor(coord*4.0)*0.25)*inside*step(abs(facCol-13.0),0.5);
                        // Lit pane detail (.12 + 1.55*sqrt(Y)), masked mean over old / new glass.
                        // Retain the brightness of occupied flats when using the darker physical glass.
                        facLitK += 0.70*step(abs(facCol-11.0),0.5) + 0.48*step(abs(facCol-14.0),0.5);
                    }
                  #endif
                    texF.rgb = _UptownColour.SampleGrad(UPTOWN_SAMPLER, float3(tu,wallSlice-1.0),
                        fdx * float2(FACADE_COLS,1.0)*(1.0+0.25*district),
                        fdy * float2(FACADE_COLS,1.0)*(1.0+0.25*district)).rgb;
                  #ifdef PSX_HD
                    if (_UptownOn > 1.5) { hdOff = 0.0; facArr = 1.0; }
                  #endif
                }
                else
                {
                    [branch] if (texOld > 0.5)
                    {
                        texF = tex2Dgrad(_MainTex, uv, fdx * float2(facSub, 1.0), fdy * float2(facSub, 1.0));
                        texF.rgb = PSXTexDecode(texF.rgb, _MainTexRaw);
                    }
                }
              #endif
                fixed4 tex = texF * _Color;
                tex.rgb *= i.facade.rgb;
                tex.rgb *= lerp(1.0, facRevealK, facReveal);   // BUILDING PASS: a reveal, as its face is lit
                // THE FACADE'S OWN FLOORS (the city-night correction): uv.y
                // counts repeats up from the building's ground and a repeat is
                // FacadeLooks' floors (CityMeshes; tools/city/facade_atlas.py),
                // so the storey and the bay are the texture's - the lit floors,
                // windows, LED lines and uplights follow them, never a world
                // height. Storeys and repeats per pixel feed the box filters.
                // (granite and precast, 5 and 6, are 8 floors a repeat: they
                // read 16 and 4 here from before they were built, 2026-10-16)
                // (BUILDING PASS: the columns' own tables, FAC_T_*)
                int facI = (int)clamp(facCol, 0.0, 15.0);
                float facRows = FAC_T_FLOORS[facI];
                float facCurt = step(facCol, 2.5);
                float facBays = FAC_T_BAYS[facI];
                float facYF = winUV.y * facRows;
                // (uptown-1224) the storey the NIGHT asks. The modelled ground floors (CityMeshes.GroundFloors: gfV0 0) count a part's v from
                // the SEA, not from the building's foot: a lobby's pier stood in the 50th floor and kept NIGHT_WALL_KEEP of its lamps, a
                // slate blue base under a warm wall. Such a part says so itself (its v is its height in the world): it stands at the street.
                float facYN = facYF;
              #ifdef UPTOWN_WALL
                float2 partAt = i.wpos.xz - float2(-2400.0,4650.0);
                float partOn = step(0.5,_UptownOn)*step(dot(partAt,partAt),1562500.0);
                float footPart = partOn*facC7*step(abs(winUV.y*8.0-i.wpos.y),0.35)*step(20.0,i.wpos.y);
                // ...and so do the louvers and the lobby doors (one dark texel of column 4: GfUv)
                float darkPart = partOn*step(abs(facCol-4.0),0.5)*step(hostID,0.5)*step(abs(i.facade.r-0.36),0.03)
                               * step(abs(winUV.x-0.4824),0.0003)*step(abs(winUV.y-0.77245),0.00025);
                footPart = max(footPart,darkPart);
                facYN = lerp(facYF,0.6,footPart);
              #endif
                float facFpF = max(length(float2(fdx.y, fdy.y)) * facRows, 1e-4);
                float facFpU = max(length(float2(fdx.x, fdy.x)) * FACADE_COLS, 1e-4);
                // The building's key, from its 8-bit tint ROUNDED first. It was
                // frac(dot(tint, ...) x 43.758) on the interpolated half: a
                // one-ulp wobble across the triangle moved that dot by ~0.6, so
                // every pixel drew its own key - the lit storeys and windows
                // (and a crown's accent) broke into the glittering static.
                float3 facQ = floor(i.facade.rgb * 127.5 + 0.5);
                float facKey = PSXLitHash(float2(facQ.r + facQ.g * 256.0, facQ.b + 17.0));
                // ==== NIGHT-LOOK PASS 5: the wall's own frame for THE ROOMS (FacRoom) ====
                // world metres per repeat along (u) and up (v) the wall, solved
                // from the screen derivatives of the world position and the
                // tiled uv (exact on a plane) - here, outside every branch
                float2 rmU = float2(fdx.x, fdy.x) * FACADE_COLS, rmV = float2(fdx.y, fdy.y);
                float rmDet = rmU.x * rmV.y - rmV.x * rmU.y;
                float rmInv = abs(rmDet) > 1e-14 ? 1.0 / rmDet : 0.0;
                float3 facTu = (dWx * rmV.y - dWy * rmV.x) * rmInv;
                float3 facTv = (dWy * rmU.x - dWx * rmU.y) * rmInv;
                // ==== END NIGHT-LOOK PASS 5 ====

                // THE TOWER-SCALE STRUCTURE (the header above FstSpan). The
                // wall from UV1 (w = 2 + its pack, CityMeshes.FacadeStructPack;
                // anything less - a deck, a hero's own panel, a mesh with no
                // UV1 - wears none); storeys and bays are the atlas's own, as
                // the lit windows count them; metres along the wall the mesh's.
                // Straight-line code: the derivatives below are taken outside
                // any branch, as the ones above.
                float fstW = floor(wallCode + 0.5) - 2.0;
                float fstOn = step(0.0, fstW);
                fstW = max(fstW, 0.0);
                float fstQ3 = FstDiv(fstW, 3.0);
                float fstCA = fstW - 3.0 * fstQ3;                  // the start corner: 0 none, 1 convex, 2 inside
                float fstS = FstDiv(fstQ3, 3.0);
                float fstCB = fstQ3 - 3.0 * fstS;                  // the end corner
                float fstQ = FstDiv(fstS, 4.0);
                float fstScheme = fstS - 4.0 * fstQ;               // 0 grid, 1 vertical, 2 horizontal, 3 plain
                float fstBelt = FstDiv(fstQ, 4.0);                 // a band every this many storeys (0 none)
                float fstBase = fstQ - 4.0 * fstBelt;              // the lobby's storeys
                float fstGrid = step(fstScheme, 0.5);
                float fstVert = step(0.5, fstScheme) * step(fstScheme, 1.5);
                float fstHorz = step(1.5, fstScheme) * step(fstScheme, 2.5);
                float fstPlain = step(2.5, fstScheme);
                float fstStone = max(step(4.5, facCol), fstPlain);  // stone office (5, 6) or a photographed mid-rise
                // the atlas's storeys and bays a repeat (FacadeLooks), and a bay in metres
                float fstFloors = facRows;
                float fstBays = facBays;
                float fstBayM = FAC_T_BAYM[facI];
                float sF = winUV.y * fstFloors;                                          // storeys up from the ground floor
                float sFw = max(length(float2(fdx.y, fdy.y)) * fstFloors, 1e-4);         // ...per pixel
                float bX = winUV.x * fstBays;                                            // bays along the wall
                float bXw = max(length(float2(fdx.x, fdy.x)) * FACADE_COLS * fstBays, 1e-4);
                float aM = i.fac.x, eM = i.fac.y;                                        // metres from the start corner, to the end
                float2 dAM = float2(ddx(i.fac.x), ddy(i.fac.x));
                float mW = max(length(dAM), 1e-4);                                       // ...per pixel
                float topS = i.fac.z < -3900.0 ? 0.0 : i.fac.z - (towerID > 9.5 ? hostID * 128.0 : 0.0);   // the wall's top, in storeys

                // PIERS at the convex corners, and the reveal's shadow beside them
                float3 fstMix = float3(fstHorz, fstGrid, fstVert);
                float pierM = lerp(dot(FST_PIER_GLASS, fstMix), dot(FST_PIER_STONE, fstMix), fstStone) * (1.0 - fstPlain);
                float cvA = step(0.5, fstCA) * step(fstCA, 1.5), cvB = step(0.5, fstCB) * step(fstCB, 1.5);
                float pier = max(cvA * FstSpan(aM, -1.0, pierM, mW), cvB * FstSpan(eM, -1.0, pierM, mW));
                float reveal = step(0.01, pierM) * max(cvA * FstSpan(aM, pierM, pierM + 0.15, mW),
                                                       cvB * FstSpan(eM, pierM, pierM + 0.15, mW));
                // FINS on the bay lines of a vertical tower: metal on glass
                // (every bay or every other, by the building), stone piers
                // carried up through the spandrels on stone
                float finEvery = fstStone > 0.5 ? 1.0 : (facKey < 0.5 ? 1.0 : 2.0);
                float finW = lerp(FST_FIN_GLASS, FST_FIN_STONE, fstStone) / (fstBayM * finEvery);
                float fin = fstVert * PSXPulseBox(bX / finEvery + 0.5 * finW, finW, bXw / finEvery);
                // the TOP: coping, and a plant band of louvres under it
                float hasPlant = step(FST_PLANT_MIN, topS) * (1.0 - fstPlain);
                float plantS = topS >= 30.0 ? 1.5 : FST_PLANT;
                float coping = FstSpan(sF, topS - FST_COPING, topS + 1.0, sFw);
                float plant = hasPlant * FstSpan(sF, topS - FST_COPING - plantS, topS - FST_COPING, sFw);
                // the BASE: the lobby, the canopy band over it, the plinth under it
                float lobbyOn = step(0.5, fstBase);
                float lobby = lobbyOn * FstSpan(sF, -100.0, fstBase - FST_CANOPY, sFw);
                float canopy = lobbyOn * FstSpan(sF, fstBase - FST_CANOPY, fstBase + 0.04, sFw);
                float plinth = lobbyOn * FstSpan(sF, -100.0, FST_PLINTH, sFw);
                float lobbyPitch = lerp(FST_LOBBY_MULL_M, FST_LOBBY_PIER_M, fstStone);
                float lobbyW = lerp(0.10, 0.90, fstStone) / lobbyPitch;
                float lobbyMull = lobby * PSXPulseBox(aM / lobbyPitch + 0.5 * lobbyW, lobbyW, mW / lobbyPitch);
                // the SHAFT between them, and its bands: a spandrel every floor
                // (ribbons, on glass: the precast column draws its own), a belt
                // every few (a grid), a plant floor every 12-15 (a tall pier tower)
                float shaft = FstSpan(sF, fstBase + 0.04, topS - FST_COPING - plantS * hasPlant, sFw);
                float spandrel = shaft * fstHorz * (1.0 - fstStone) * PSXPulseBox(sF + 0.5 * FST_SPANDREL, FST_SPANDREL, sFw);
                float beltP = max(fstBelt, 1.0);
                float beltX = (sF - fstBase) / beltP;
                float beltOn = step(0.5, fstBelt) * shaft;
                float belt = beltOn * fstGrid * PSXPulseBox(beltX + 0.5 * FST_BELT / beltP, FST_BELT / beltP, sFw / beltP);
                float mech = beltOn * fstVert * step(1.0, beltX) * PSXPulseBox(beltX, 1.0 / beltP, sFw / beltP);
                fin *= shaft;

                // What each part is made of: the stone the tower's walls are
                // (its column's cladding x its tint), aluminium or dark bronze
                // in its hue, louvres, the lobby's dark glass - the stone, the
                // panels and the louvres with their own surfaces from the
                // owner's PSX textures (atlas column 7, grey at a linear mean
                // of 0.5: facade_atlas.py parts()).
                float3 fstHue = i.facade.rgb / max(dot(i.facade.rgb, float3(0.3333, 0.3333, 0.3333)), 0.05);
                float3 metalC = (facKey < 0.35 ? FST_BRONZE_LIN : FST_METAL_LIN) * lerp(float3(1, 1, 1), fstHue, 0.25);
                float cladLvl = FAC_T_CLAD[facI];
                float3 stoneC = cladLvl * i.facade.rgb * (abs(facCol - 5.0) < 0.5 ? float3(1.0, 0.985, 0.96) : float3(1, 1, 1));
                float louv = max(mech, plant);
                float solidS = fstStone * max(max(pier, fin), max(belt, max(coping, lobbyMull)));
                solidS = max(solidS, plinth);
                float solidM = (1.0 - fstStone) * max(max(pier, fin), max(coping, lobbyMull));
                solidM = max(solidM * (1.0 - plinth), max(louv, canopy) * (1.0 - plinth));
                // a glass tower's spandrels and belts are spandrel GLASS: its
                // own glass, darker, opaque (no room, no blinds, never lit)
                float spandG = (1.0 - fstStone) * max(spandrel, belt) * (1.0 - solidM) * (1.0 - plinth);
                float lobbyGlass = lobby * (1.0 - lobbyMull) * (1.0 - plinth) * (1.0 - pier);
                float3 sCol = stoneC * lerp(1.0, 1.10, max(fin, belt)) * lerp(1.0, 1.18, coping);
                float3 mCol = metalC;
                // the part's surface: one more fetch, only where there is a
                // part (explicit gradients, so the branch is safe): stone 2 m
                // wide, panels and louvres 1 m, all 8 m a repeat
                if (fstOn * max(solidS, solidM) > 0.001)
                {
                    float useStone = step(solidM, solidS);
                    float useLouv = (1.0 - useStone) * step(0.5, louv);
                    float partU = lerp(lerp(0.5 + 0.25 * frac(aM), 0.75 + 0.25 * frac(aM), useLouv), 0.5 * frac(aM * 0.5), useStone);
                    float vk = fstFloors * (WIN_STOREY_M / 8.0);
                    float2 partUV = float2((7.0 + partU) / FACADE_COLS, sF * (WIN_STOREY_M / 8.0));
                    float3 partT = PSXTexDecode(tex2Dgrad(_MainTex, partUV,
                                       float2(dAM.x * (0.25 / FACADE_COLS), fdx.y * vk),
                                       float2(dAM.y * (0.25 / FACADE_COLS), fdy.y * vk)).rgb, _MainTexRaw);
                    float partD = dot(partT, float3(0.2126, 0.7152, 0.0722)) * 2.0;
                    sCol *= partD;
                    mCol *= lerp(1.0, partD, max(max(fstStone, useLouv), FST_METAL_GRAIN));
                }
                tex.rgb = lerp(tex.rgb, FST_LOBBY_GLASS * lerp(float3(1, 1, 1), fstHue, 0.3), lobbyGlass * fstOn);
                tex.rgb *= lerp(1.0, FST_SPANDREL_GLASS, spandG * fstOn);
                tex.rgb = lerp(tex.rgb, sCol, solidS * fstOn);
                tex.rgb = lerp(tex.rgb, mCol, solidM * fstOn);
                tex.rgb *= 1.0 - 0.35 * reveal * fstOn * (1.0 - max(solidS, solidM));
                // read by the materials block (and the lit windows: a solid part is never a lit window)
                float facSolid = fstOn * max(max(solidS, solidM), spandG);
                float fstMetalW = fstOn * solidM, fstStoneW = fstOn * solidS, fstGlassW = fstOn * max(lobbyGlass, spandG);

                // PANES: each its own tint, tilt and reflectance, a few with
                // the blinds part-way down - faded to the mean (no variety at
                // all) once a pane is under two pixels, so a far wall never
                // glitters with per-pixel coins
                float2 paneC = float2(floor(bX), floor(sF));
                float ph1 = PSXLitHash(paneC + float2(facKey * 517.0, facKey * 91.0));
                float ph2 = PSXLitHash(paneC.yx * 1.37 + float2(facKey * 233.0 + 3.1, 7.7));
                float paneSharp = fstOn * (1.0 - fstPlain) * (1.0 - spandG) * saturate(2.0 - 2.0 * max(sFw, bXw));
                float3 paneTint = lerp(float3(1, 1, 1), (1.0 + FST_TINT_VAR * (ph1 - 0.5))
                                * lerp(float3(1.0 - FST_HUE_VAR, 1.0, 1.0 + FST_HUE_VAR), float3(1.0 + FST_HUE_VAR, 1.0, 1.0 - FST_HUE_VAR), ph2), paneSharp);
                float2 paneTilt = (float2(ph2, frac(ph1 * 7.31)) - 0.5) * (FST_TILT * paneSharp);
                float paneF = 1.0 + FST_F0_VAR * (frac(ph1 * 3.17) - 0.5) * paneSharp;
                float blind = paneSharp * (1.0 - facSolid) * step(frac(ph1 * 13.7), FST_BLIND_SHARE)
                            * step(1.0 - 0.75 * frac(ph2 * 5.13), frac(sF));

                // AO: the foot of the wall (and a little the street canyon),
                // its inside corners
                float aoFoot = lerp(FST_AO_FOOT, 1.0, smoothstep(-0.3, FST_AO_FOOT_S, sF)) * lerp(FST_AO_CANYON, 1.0, saturate(sF / 10.0));
                float aoCorner = 1.0 - FST_AO_CORNER * max(step(1.5, fstCA) * exp(-max(aM, 0.0) / FST_AO_CORNER_M),
                                                           step(1.5, fstCB) * exp(-max(eM, 0.0) / FST_AO_CORNER_M));
                float facAO = lerp(1.0, aoFoot * aoCorner, fstOn);
              #ifdef PSX_HD
                #define PSX_NIGHT_MASK(u) PSXNightMaskSoft(u, fdx, fdy)
              #else
                #define PSX_NIGHT_MASK(u) tex2Dgrad(_NightMask, u, fdx, fdy)
              #endif
            #else
                fixed4 tex = PSXMainTex(_MainTex, uv) * _Color;
                // (bldgmtn 12-23) a mountain town's paint: eight colours of one clapboard in one draw, the colour in the corner (from 2 up;
                // a pane's number and a lawn's edge stay under 1): 7 bits a channel of the linear colour's root (MkOneColour)
                if (_NightVtx > 1.5 && i.tileUV.x > 1.9)
                {
                    float tq = floor(i.tileUV.x - 2.0), tr = floor(tq / 16384.0); tq -= tr * 16384.0; float tg = floor(tq / 128.0);
                    float3 tc = float3(tr, tg, tq - tg * 128.0) / 127.0; tex.rgb *= tc * tc;
                }
                // (snow 12-21, round 2) SnowHD: broad drifts and wind-packed hollows, two octaves of world noise
                // at 9 m and 31 m (+-SNOW_MACRO), so a field of snow is never one flat value nor a repeat at distance
                if (_SnowWorld > 0.0)
                {
                    if (_SnowBank < 0.5) snSteep = _PSXSnowSteep;
                    snQ += i.wpos.y * float2(0.8, 0.6) * snSteep;   // (the noise goes on down a face, instead of running down it)
                    tex.rgb *= 1.0 + SNOW_MACRO * ((PSXBlendNoise(snQ / 9.0) - 0.5) + 0.8 * (PSXBlendNoise(snQ / 31.0 + 7.1) - 0.5));
                }
                // (tunnel2b) THE GROUND ON A STEEP FACE: the side planes where the surface faces sideways (weights
                // |n|^8, so a facet under ~23 deg is the top plane alone - the uv it always had)
                if (_GroundTri > 0.0 || snSteep > 0.5)
                {
                    float3 gtN = abs(normalize(i.wnrm));
                    gtW = pow(gtN + 1e-3, 8.0); gtW /= (gtW.x + gtW.y + gtW.z);
                    gtSide = 1.0 - gtW.y;
                    if (gtSide > 0.002)
                    {
                        float s = snSteep > 0.5 ? _SnowWorld : _GroundTri;
                        float4 tX = tex2Dgrad(_MainTex, i.wpos.zy * s, dWx.zy * s, dWy.zy * s);
                        float4 tZ = tex2Dgrad(_MainTex, i.wpos.xy * s, dWx.xy * s, dWy.xy * s);
                        float4 tS = (tX * gtW.x + tZ * gtW.z) / max(gtW.x + gtW.z, 1e-4);
                        tS.rgb = PSXTexDecode(tS.rgb, _MainTexRaw);
                        tex = lerp(tex, tS * _Color, gtSide);
                    }
                }
                #define PSX_NIGHT_MASK(u) tex2Dlod(_NightMask, float4(u, 0.0, 0.0))
              #ifdef PSX_HD
                // THE ROAD BASE: the carriageway is the HD base surface, the lane
                // paint laid over it from the mask (R white, G yellow) in the
                // painter's own colours, the freeway shoulder's rumble grooves
                // (B = factor / 2) on the base; the Classic grain is not drawn
                [branch] if (_RoadBaseOn > 0.5)
                {
                    float3 rb;
                    // (asphalt-1221) THE ROAD SURFACE: tone, wear, cracks and repairs, the grain in world metres
                    asphOn = (_PSXAsph.x > 0.5 && _RoadLane.w > 0.5) ? 1.0 : 0.0;
                    [branch] if (asphOn > 0.5) { asph = PSXAsphaltAt(i.wpos.xz, dWx.xz, dWy.xz, uv, uvDx, uvDy, PSXAsphArea(i.wpos, i.wnrm), PSX_ROAD_OF(i)); rb = asph.alb / max(_Color.rgb, 1e-3); }   // (its tone is its own: not the pale road's tint too)
                    else rb = PSX_RB_GRAD(_RoadBaseTex, hdUV, hdDx, hdDy).rgb;
                    // the mask's mip by its ACROSS footprint: at a driver's
                    // grazing angle the along-road derivative is many times the
                    // across one, and a mip picked by it blurred a 12 cm line
                    // across into a dim brown smear (first frames, 08:30);
                    // the Classic paint was point-sampled and crisp. A line's
                    // coverage is lifted half again so a filtered edge keeps
                    // the painted brightness.
                    float2 pDx = float2(uvDx.x, uvDx.y * 0.25), pDy = float2(uvDy.x, uvDy.y * 0.25);
                    float2 pUV = uv;
                    if (asphOn > 0.5) pUV = PSXAsphPaintUV(uv, uvDx, uvDy, asph.rag);   // (asphalt-1221) a crisp edge up close
                    float4 pm = _RoadBaseRepeat.z > 0.5 ? tex2Dgrad(_RoadPaint, pUV, pDx, pDy) : float4(0.0, 0.0, 0.5, 1.0);
                    float cov = saturate((pm.r + pm.g) * 1.5);
                    if (asphOn > 0.5) cov *= 1.0 - asph.wear;   // (asphalt-1221) worn paint, and tar over it
                    float3 paint = (_RoadPaintW.rgb * pm.r + _RoadPaintY.rgb * pm.g) / max(pm.r + pm.g, 1e-3);
                    rb *= pm.b * 2.0;
                    // THE GUTTER PAN (round 2): on a curbed street, the outer metre
                    // of each edge is Codex's gutter set (4 m along x 1 m across,
                    // y 0 at the curb), fully over the base to 0.62 m out, gone by
                    // 0.80 m; the lane paint still goes on top
                    [branch] if (_RoadGutter.x > 0.5)
                    {
                        float wM = _RoadGutter.y;
                        float acr = uv.x * wM;
                        float dEdge = min(acr, wM - acr);
                        gSide = acr < wM - acr ? 1.0 : -1.0;
                        rbGutter = 1.0 - smoothstep(0.62, 0.80, dEdge);
                        gUV = float2(hdUV.y, dEdge / 1.0);
                        gDx = float2(hdDx.y, uvDx.x * wM * gSide);
                        gDy = float2(hdDy.y, uvDy.x * wM * gSide);
                        if (rbGutter > 0.0)
                            rb = lerp(rb, PSX_RB_GRAD(_GutterTex, gUV, gDx, gDy).rgb, rbGutter);
                    }
                    tex.rgb = lerp(rb, paint, cov) * _Color.rgb;
                    rbPaint = cov;
                    // THE BLACK ROAD IN SHADE (round 2): the surface's DAYLIGHT gain
                    // (TextureHDMap.BaseGain) on the pavement, not the paint; applied
                    // to the sun and sky below, never to the lamps or the beams (the
                    // night look already reads a dark road at a real reflectance)
                    rbDayGain = lerp(_RoadBaseRepeat.w > 0.0 ? _RoadBaseRepeat.w : 1.0, 1.0, cov);
                    // (asphalt-1221) the set's other maps on the surface's own world frame from here on
                    if (asphOn > 0.5) { hdUV = asph.uvA; hdDx = asph.axA; hdDy = asph.ayA; rbDayGain = 1.0; }
                }
              #endif
            #endif
            // FALL 2: LEAVES ON THE ROAD (his pictures: leaves drift along the road's edge and lie
            // scattered across the lanes). A stage road's u runs edge to edge (0..1) and its v along
            // (_RoadLeaves.z metres a unit): in 35 cm cells, a leaf in a cell by a hash, thick within
            // a metre of each edge and sparse in the lanes, an ellipse at its own turn and size in
            // the canopy's colours. Past where a pixel covers ~8 cm the leaves turn into their mean
            // tint (no shimmer). Only while the fall dress is on (_PSXFallPhase.x), more as it ends.
            [branch] if (_RoadLeaves.x > 0.5 && _PSXFallPhase.x > 0.5)
            {
                float2 ruv = (uv - _MainTex_ST.zw) / _MainTex_ST.xy;
                float2 rm = float2(ruv.x * _RoadLeaves.y, ruv.y * _RoadLeaves.z);
                float dEdge = min(rm.x, _RoadLeaves.y - rm.x);
                float dens = lerp(0.65, 0.03, saturate((dEdge - 0.25) / 1.0)) * lerp(0.35, 1.35, saturate(_PSXFallPhase.y));
                // (eyes 12-21, RainLook.LeafCut, LAB "leafcut", _PSXRainLookOff.w -1) A LEAF, NOT A COIN: 8 to 12 cm, three times as
                // many, five points or an oval with a tip, folded along the rib, a little dark round it where it lies on the road.
                #ifdef SHADER_API_MOBILE
                const bool leafCut = false;   // (a phone's shader stays as it was)
                #else
                bool leafCut = _PSXRainLookOff.w < -0.5;
                #endif
                float RLCell = leafCut ? 0.20 : 0.35;
                // (rainlook 11-27, RainLook.RoadLeaves, _PSXRainLookOff.w 0; the owner at Linn Cove: "Stretched
                // road textures ... causes leaves to stretch into unsightly rectangles") The road's V counts the
                // track's nominal station spacing, not the metres its points really lie apart, so where those
                // differ the cells (and every leaf in them) were drawn out along the road. The leaves now lie on
                // the ground itself, in world metres: square whatever the road's UV does. The edge distance
                // (how thick they lie) still comes from U, which is exact across the road.
                if (_PSXRainLookOff.w < 0.5) rm = float2(dot(i.wpos.xz, float2(0.8, 0.6)), dot(i.wpos.xz, float2(-0.6, 0.8)));
                float pix = max(fwidth(rm.x), fwidth(rm.y));
                float nearK = saturate(1.6 - pix * (leafCut ? 21.0 : 12.0));
                float3 farMix = lerp(tex.rgb, float3(0.38, 0.15, 0.03), dens * 0.16);
                // (the leaves themselves only where they can be drawn: past ~13 cm a pixel, the mean tint alone)
                [branch] if (nearK > 0.0)
                {
                    float2 rc = floor(rm / RLCell), rf = frac(rm / RLCell);
                    float2 rp = frac(rc * float2(0.1031, 0.11369));
                    rp += dot(rp, rp.yx + 33.33);
                    float rh0 = frac((rp.x + rp.y) * rp.x * 19.19);
                    float4 rh = frac(rh0 * float4(1.0, 37.719, 91.313, 13.591) + float4(0.0, 0.217, 0.613, 0.389));
                    float ang = rh.w * 6.2832;
                    float ca = cos(ang), sa = sin(ang);
                    float2 q = rf - (0.3 + 0.4 * rh.yz);
                    q = float2(q.x * ca + q.y * sa, -q.x * sa + q.y * ca);
                    float sz = 0.20 + 0.10 * frac(rh.x * 7.13);   // half-length in cells (7-10 cm)
                    float e = dot(q / float2(sz, sz * 0.55), q / float2(sz, sz * 0.55));
                    float leafIn = (rh.x < dens) ? saturate((1.0 - e) * 6.0) : 0.0;
                    float leafFold = 1.0;
                    [branch] if (leafCut && rh.x < dens)
                    {
                        float2 lp = q / sz;
                        float lt = abs(atan2(lp.y, lp.x + 1e-4)) / 0.97, lk = floor(lt + 0.5);
                        float rr = frac(rh.w * 3.17) < 0.6 ? length(lp) / lerp(1.0 - 0.17 * lk, 0.46, sqrt(saturate(abs(lt - lk) * 2.0)))
                                                          : lp.x * lp.x + abs(lp.y) * 2.2;
                        leafIn = saturate((1.0 - rr) / max(2.0 * pix / (sz * RLCell), 0.12) + 0.5);
                        leafFold = lp.y > 0.0 ? 1.15 : 0.82;
                        tex.rgb *= 1.0 - 0.40 * saturate((1.25 - rr) * 4.0);
                    }
                    float pick = frac(rh.y * 5.31 + rh.z * 2.17);
                    float3 leafCol = pick < 0.28 ? float3(0.55, 0.30, 0.02) : pick < 0.52 ? float3(0.50, 0.15, 0.010)
                                   : pick < 0.68 ? float3(0.40, 0.040, 0.020) : pick < 0.86 ? float3(0.25, 0.090, 0.030) : float3(0.16, 0.080, 0.030);
                    leafCol *= (0.8 + 0.4 * frac(rh.z * 3.7)) * leafFold;
                    farMix = lerp(farMix, lerp(tex.rgb, leafCol, leafIn), nearK);
                }
                tex.rgb = farMix;
            }
            #ifdef PSX_GROUNDBLEND
                // THE SECOND LAYER, in patches (owner 2026-11-08: the ground "not
                // anywhere nearly as detailed as the asset pack displayed" - the
                // pack's own terrain blends several layers): two octaves of
                // world-space noise, a soft edge, the layer at its own scale.
                {
                    float2 wq = snQ / max(_BlendParams.y, 1.0);
                    float bn;
                    // FALL 2's verge (_BlendParams.w 1): one octave on a sine-free hash - the verge is a
                    // big share of a chase frame and two octaves of PSXBlendNoise cost ~0.5 ms there
                    [branch] if (_BlendParams.w > 1.5)   // (weatherlayers-1223) PatchySnow.cs: the noise the tyres can read too (RoadSurface.Noise)
                        bn = PSXLitNoise(wq) * 0.65 + PSXLitNoise(wq * 2.7 + 17.3) * 0.35;
                    else if (_BlendParams.w > 0.5)
                    {
                        float2 i0 = floor(wq), f = frac(wq);
                        f = f * f * (3.0 - 2.0 * f);
                        float4 hx = float4(i0.x, i0.x + 1.0, i0.x, i0.x + 1.0), hy = float4(i0.y, i0.y, i0.y + 1.0, i0.y + 1.0);
                        float4 h4 = frac(frac(hx * 0.1031 + hy * 0.11369) * (hx * 0.13787 + hy * 0.09113 + 33.33) * 19.19);
                        bn = lerp(lerp(h4.x, h4.y, f.x), lerp(h4.z, h4.w, f.x), f.y);
                    }
                    else
                        bn = PSXBlendNoise(wq) * 0.65 + PSXBlendNoise(wq * 2.7 + 17.3) * 0.35;
                    float bm = smoothstep(1.0 - _BlendParams.z - 0.12, 1.0 - _BlendParams.z + 0.12, bn);
                    if (_BlendParams.w > 1.5) patchSnow = bm;     // (weatherlayers-1223: snow is not wet ground)
                    [branch] if (bm > 0.0)
                    {
                        float4 bt = PSXMainTex(_BlendTex, i.wpos.xz * _BlendParams.x);
                    // (tunnel2b) on a steep face the layer on the side planes too (as the main texture above)
                    if (gtSide > 0.002)
                    {
                        float bs = _BlendParams.x;
                        float4 bX = tex2Dgrad(_BlendTex, i.wpos.zy * bs, dWx.zy * bs, dWy.zy * bs);
                        float4 bZ = tex2Dgrad(_BlendTex, i.wpos.xy * bs, dWx.xy * bs, dWy.xy * bs);
                        float4 bS = (bX * gtW.x + bZ * gtW.z) / max(gtW.x + gtW.z, 1e-4);
                        bS.rgb = PSXTexDecode(bS.rgb, _MainTexRaw);
                        bt = lerp(bt, bS, gtSide);
                    }
                        tex.rgb = lerp(tex.rgb, bt.rgb * _Color.rgb * _BlendTint.rgb, bm);
                    }
                }
                #ifdef PSX_SNOW_EARTH
                // (snowcar2-1222) WHAT IS TOO STEEP TO HOLD SNOW: the bare winter ground, from the side it faces, the snow caught on
                // it in ledges that run level across it, thinner the steeper it is
                [branch] if (snSteep > 0.5 && _SnowEarthS > 0.0)
                {
                    float eY = normalize(i.wnrm).y;
                    [branch] if (eY < SNOW_HOLD_HI + 0.12)
                    {
                        float2 eq = float2(dot(i.wpos.xz, float2(0.8, 0.6)) + dot(i.wpos.xz, float2(-0.6, 0.8)) * 0.35, i.wpos.y);
                        float en = PSXCheapNoise(eq * float2(0.21, 0.55) + 5.3) * 0.34 + PSXCheapNoise(eq * float2(0.9, 2.3)) * 0.30 + PSXCheapNoise(eq * float2(2.6, 6.1) + 11.7) * 0.22 + PSXCheapNoise(eq * float2(8.3, 17.0) + 3.1) * 0.14;
                        float hold = smoothstep(SNOW_HOLD_LO, SNOW_HOLD_HI, eY);
                        snBare = 1.0 - smoothstep(-0.07, 0.07, hold * 1.10 - 0.05 - en);
                        [branch] if (snBare > 0.003)
                        {
                            float es = _SnowEarthS;
                            float3 eT = _SnowEarth.SampleGrad(sampler_HDNormal, i.wpos.xz * es, dWx.xz * es, dWy.xz * es).rgb * gtW.y
                                      + _SnowEarth.SampleGrad(sampler_HDNormal, i.wpos.zy * es, dWx.zy * es, dWy.zy * es).rgb * gtW.x
                                      + _SnowEarth.SampleGrad(sampler_HDNormal, i.wpos.xy * es, dWx.xy * es, dWy.xy * es).rgb * gtW.z;
                            // (soaked by the snow above it: darker, and the leaves' autumn colour half gone)
                            eT = lerp(eT, dot(eT, float3(0.2126, 0.7152, 0.0722)) * float3(1.12, 0.99, 0.84), 0.5);
                            tex.rgb = lerp(tex.rgb, eT * 0.66, snBare);
                        }
                    }
                }
                #endif
                // (fleet 5.6) THE PLOUGHED BANK'S GRIT (SnowWindrow.cs, _SnowBank; in the snow's own variant, so no other
                // material carries it): what the blade scraped up and the wheels threw lies on the road side of the ridge, in
                // streaks along it and specks, thinning to nothing at the crest; a few specks on its back. The mesh's own uv:
                // x metres over the surface from the toe, y along.
                [branch] if (_SnowBank > 0.5)
                {
                    float2 bq = i.uvw.xy / i.uvw.z;
                    float bpx = max(length(dWx), length(dWy));   // a pixel here, m: the specks go to their mean before they shimmer
                    float foot = saturate(1.0 - bq.x / 0.68); foot *= foot;
                    float bs = PSXCheapNoise(float2(bq.y * 1.9, bq.x * 5.0)) * 0.6 + PSXCheapNoise(float2(bq.y * 5.3 + 7.0, bq.x * 11.0)) * 0.4;
                    float bg = lerp(0.16, smoothstep(0.66, 0.84, PSXCheapNoise(bq.yx * 36.0)), saturate(1.6 - bpx * 40.0));
                    float grime = foot * (0.22 + 0.85 * smoothstep(0.38, 0.74, bs)) + bg * (0.12 + 0.55 * foot);
                    tex.rgb *= lerp(float3(1.0, 1.0, 1.0), SNOW_GRIT, saturate(grime));
                }
            #endif
            #ifndef PSX_FACADE
                // (grass 12-22) the lawn's picture without its dark patches (it needs no second layer: with them goes the repeat)
                [branch] if (_LawnEven.x > 0.0)
                {
                    float2 lawnUV = i.uvw.xy / i.uvw.z, lgx = ddx(lawnUV), lgy = ddy(lawnUV);
                    float turf = 1.0;
                    [branch] if (_LawnRim.x > 0.5) turf = PSXLawnRim(i.wpos.xz, i.tileUV.x, length(i.wpos - _WorldSpaceCameraPos) * 2.0 / max(abs(UNITY_MATRIX_P[1][1]) * _ScreenParams.y, 1.0));
                    tex.rgb = PSXLawnEven(i.wpos, lawnUV, lgx, lgy);
                    // (thin turf at its edge: drier, the soil in it)
                    tex.rgb = lerp(tex.rgb, tex.rgb * float3(1.02, 0.86, 0.80), (1.0 - turf) * 0.8);
                }
                [branch] if (_LawnFringe.w > 0.0)
                {
                    float fv = i.uvw.y / i.uvw.z;
                    float fw = PSXFringe(i.wpos.xz, (1.0 - fv) * _LawnFringe.w);
                    float fg = PSXCheapNoise(i.wpos.xz * float2(61.0, 47.0)) * 0.7 + PSXCheapNoise(i.wpos.xz * 23.0) * 0.6 + 0.35;   // blades and tufts
                    float fp = length(i.wpos - _WorldSpaceCameraPos) * 2.0 / max(abs(UNITY_MATRIX_P[1][1]) * _ScreenParams.y, 1.0);
                    tex.rgb = lerp(tex.rgb, _LawnFringe.rgb * lerp(fg, 1.0, smoothstep(0.004, 0.02, fp)), fw * 0.92);
                }
                // (grass 5.6) the lawn seen from low down, over both layers (nothing left for it to do on an evened lawn)
                [branch] if (_LawnGraze.x > 0.0 && _LawnEven.x <= 0.0)
                {
                    float lawnS, lawnLow = PSXLawnLow(i.wpos, i.wnrm, lawnS);
                    [branch] if (lawnLow > 0.004) tex.rgb = lerp(tex.rgb, PSXLawnTips(i.wpos, i.wnrm, i.pos.xy, lawnS) * _Color.rgb, lawnLow);
                }
            #endif
                // (ground-1224) THE FLOOR OF A CITY WOOD: leaf litter and straw that thins out into the grass
                float woodA = 1.0;
            #ifndef PSX_FACADE
                [branch] if (_WoodFloor.x > 0.5)
                {
                    float2 wp = i.wpos.xz, wuv = i.uvw.xy / i.uvw.z;
                    float wpm = length(i.wpos - _WorldSpaceCameraPos) * 2.0 / max(abs(UNITY_MATRIX_P[1][1]) * _ScreenParams.y, 1.0);   // a pixel, m
                    float share = PSXWoodShare(wp, i.tileUV.z);
                    // leaf by leaf near the eye; where a leaf is under two pixels, its mean
                    float leaf = PSXCheapNoise(wp / 0.16 + 3.0) * 0.55 + PSXCheapNoise(wp / 0.055 + 19.0) * 0.45;
                    leaf = saturate((leaf - 0.5) * 1.5 + 0.5);
                    woodA = lerp(smoothstep(leaf - 0.13, leaf + 0.13, share * 1.26 - 0.13), share, smoothstep(0.02, 0.08, wpm));
                    [branch] if (_WoodFloor.z > 0.0)   // (patchy snow: the lawn's own patches run on over the litter)
                    {
                        float2 sq = wp / _WoodFloor.z;
                        float sn = PSXLitNoise(sq) * 0.65 + PSXLitNoise(sq * 2.7 + 17.3) * 0.35;
                        woodA *= 1.0 - smoothstep(1.0 - _WoodFloor.w - 0.12, 1.0 - _WoodFloor.w + 0.12, sn);
                    }
                    clip(woodA - 0.012);
                    // the one picture at two sizes and two ways round, in patches: no repeat; straw here, old leaves there
                    float wn = PSXCheapNoise(wp / 3.7 + 9.0), wn2 = PSXCheapNoise(wp / 13.0 + 2.0);
                    tex.rgb = lerp(tex.rgb, PSXMainTex(_MainTex, float2(wuv.y, -wuv.x) * 0.61 + 0.37).rgb * _Color.rgb, smoothstep(0.38, 0.62, wn));
                    tex.rgb *= lerp(float3(0.82, 0.83, 0.86), float3(1.14, 1.05, 0.94), smoothstep(0.25, 0.75, wn2 * 0.6 + wn * 0.4));
                }
            #endif
                // THE LAND AT DISTANCE (see _HorizonMacro): the floor turns into
                // the canopy over it, shaped by the pack's hill map; without the
                // map (no store files) the tile is blended with itself at a
                // seventh of the scale, so one tile never draws its own grid
                // over a mountainside.
                // THE FAR CANOPY's light on this pixel (1 = none; applied with the sun below)
                float cnSun = 1.0, cnAO = 1.0;
                // (foliage-look) the far crowns' own light (PSXLeafLight, with the near trees'), folK of it
                float3 folSun = 0.0, folAmb = 0.0; float folK = 0.0;
                if (_Horizon > 0.5 && _HorizonCrowns > 0.5 && _PSXFol.x > 0.5 && _PSXFol.y > 0.5 && _PSXFol.y < 3.5 && _PSXFarCanopyOff < 0.5 && _HorizonFringe < 0.5)
                {
                    float fD = length(i.wpos - _WorldSpaceCameraPos);
                    bool fShell = _HorizonShell > 0.5;
                    float fHf = fShell ? 1.0 : smoothstep(1000.0, 1700.0, fD);   // (nearer, the pattern lay on the bare bank between the trees as stripes)
                    float3 fNg = normalize(i.wnrm);
                    // rock on the steepest facets only, broken by crowns
                    float fRk = smoothstep(0.62, 0.48, fNg.y) * 0.6;
                    if (fHf > 0.0)
                    {
                        // a pixel's size here, and the crowns' size that spans FOL_PX of them: two neighbouring sizes, the
                        // small one shrinking as the big one grows in, so nothing changes at once
                        float fPx = fD * 2.0 / max(abs(UNITY_MATRIX_P[1][1]) * _ScreenParams.y, 1.0);
                        float fL = max(log2(max(fPx * FOL_PX / 9.0, 1e-3)), 0.0), fLi = floor(fL), fLf = fL - fLi;
                        float fC0 = 9.0 * exp2(fLi);
                        float fH = fShell ? i.tileUV.x : -1.0;
                        float4 fRes = float4(0.0, 0.0, 0.0, 0.0), fFoot = float4(0.0, 1.0, 0.0, fC0);
                        PSXFolCrownAt(i.wpos.xz, fC0, fH, 1.0 - smoothstep(0.55, 1.0, fLf), fRes, fFoot);
                        [branch] if (fLf > 0.0) PSXFolCrownAt(i.wpos.xz, fC0 * 2.0, fH, smoothstep(0.0, 0.6, fLf), fRes, fFoot);
                        if (fShell) clip(min(fRes.w - 1e-4, frac(fRes.z * 7.77 + 0.2) - fRk * 1.3));
                        // the share of this land pixel the shells stand over: what shows between them is the shade under the crowns
                        float fUnder = fShell || _PSXFol.z <= 0.0 ? 0.0 : smoothstep(FOL_RISE_FROM, FOL_RISE_TO, fD) * (1.0 - smoothstep(_PSXFol.z * 0.75, _PSXFol.z, fD));
                        float fRnd = fRes.z;
                        // STANDS: the mix drifts over a hundred metres or so (coves of hemlock, a slope of oak)
                        float fS = PSXRockNoise(i.wpos.xz / 110.0) * 0.6 + PSXRockNoise(i.wpos.xz / 340.0 + 3.7) * 0.4;
                        float fShare = saturate(lerp(_CanopySpruce.z, _CanopySpruce.w, smoothstep(_CanopySpruce.x, _CanopySpruce.y, i.wpos.y)) * (0.45 + 1.1 * PSXRockNoise(i.wpos.xz / 150.0 + 11.3)));
                        float fPick = frac(fRnd * 0.62 + fS * 0.95 + 0.13);
                        float3 fHue = _PSXFolPal[(int)min(fPick * 8.0, 7.0)].rgb;
                        // the crown's point: its dome's normal, up its height
                        float fUp = sqrt(saturate(1.0 - dot(fRes.xy, fRes.xy)));
                        float3 fN = normalize(float3(fRes.x, max(fUp, 0.05), fRes.y));
                        float3 fCol = PSXFolLeaf(fHue, 1.0, frac(fRnd * 3.17 + 0.21), 0.55 + 0.4 * fUp, PSXRockNoise(i.wpos.xz / (fFoot.w * 0.45)));
                        float3 fNeedle = _PSXFolNeedle.rgb * (_PSXFolNeedle.w / max(dot(_PSXFolNeedle.rgb, FOL_LW), 1e-3));
                        if (frac(fRnd * 7.13 + 0.37) < fShare) fCol = fNeedle;
                        // a group of crowns is nearer the stand's mean than one crown is
                        float3 fMean = lerp(PSXFolLeaf(_PSXFolPal[2].rgb, 1.0, 0.5, 0.7, 0.5), fNeedle, fShare * 0.8);
                        fCol = lerp(fMean, fCol, pow(9.0 / fFoot.w, 0.45) * 0.9);
                        // ON THE LAND ITSELF the crowns are a plan laid over it: true on a gentle slope under standing shells, a
                        // stretched smear on a steep bank - there and in front of the shells only the stand's mean
                        float fPlan = fShell ? 1.0 : smoothstep(0.78, 0.93, fNg.y) * smoothstep(FOL_RISE_FROM, FOL_RISE_TO, fD);
                        fCol = lerp(fMean, fCol, fPlan);
                        fN = normalize(lerp(float3(0.0, 1.0, 0.0), fN, fPlan));
                        fCol *= 0.86 + 0.28 * fS;
                        // no crown over this land pixel: the shade between crowns
                        float fOn = lerp(0.6, saturate(fRes.w * 4.0), fPlan);
                        // THE LIGHT: the near trees' own, for a leaf at this place of a crown 18 m tall
                        float fTop = fFoot.y;
                        float4 fCrown = float4(i.wpos.x - fN.x * fTop * LEAF_RX, i.wpos.y, i.wpos.z - fN.z * fTop * LEAF_RX, fTop);
                        float3 fP = fCrown.xyz + float3(fN.x * LEAF_RX, LEAF_CY + fN.y * LEAF_RY, fN.z * LEAF_RX) * fTop;
                        float fB;
                        PSXFolFarLight(fP, fN, fCrown, fRnd, folSun, folAmb, fB);
                        float fLum = max(dot(fCol, FOL_LW), 0.02);
                        folAmb += min(fCol / fLum, 2.2) * fB;
                        // the slope itself: a hillside turned from the sun has less of it, its crowns in each other's shade
                        float3 fLd = normalize(_PSXLightDir.xyz);
                        float fSlope = clamp((dot(fNg, fLd) + 0.12) / (max(fLd.y, 0.0) + 0.12), 0.18, 1.45);
                        folSun *= fSlope * _PSXFolTune.z; folAmb *= _PSXFolTune.z;
                        float fDark = lerp(1.0, lerp(0.42, 1.0, fOn), 1.0 - 0.35 * saturate(log2(fFoot.w / 9.0)));
                        fDark *= lerp(1.0, 0.52, fUnder);
                        folSun *= fDark; folAmb *= lerp(0.5, 1.0, fDark);
                        // a cliff: bare grey rock under the land's own light
                        fCol = lerp(fCol, float3(0.13, 0.125, 0.115), fShell ? 0.0 : fRk);
                        tex.rgb = lerp(tex.rgb, fCol, fHf);
                        folK = fHf;
                    }
                }
                else if (_Horizon > 0.5)
                {
                    float cnHd = length(i.wpos - _WorldSpaceCameraPos);
                    // A ridge's crown fringe (BuildHorizonFringe): only with the far
                    // canopy, and dithered in past the forest's own reach
                    if (_HorizonFringe > 0.5)
                    {
                        float2 cnPx = floor(i.pos.xy);
                        float cnDith = frac(52.9829189 * frac(dot(cnPx, float2(0.06711056, 0.00583715))));
                        float cnIn = saturate((cnHd - _HorizonFade.x) / max(_HorizonFade.y - _HorizonFade.x, 1.0));
                        clip(_PSXFarCanopyOff > 0.5 || _PSXFringeOn < 0.5 ? -1.0 : cnIn - cnDith - 1e-5);
                    }
                    if (_HorizonCrowns > 0.5 && _PSXFarCanopyOff < 0.5)
                    {
                        // (FAR FOREST 2: the land between the far tree cards turns into canopy nearer, _PSXFF2Card.zw,
                        // so a gap in the band shows more forest, not the floor - the study's visible floor 11 -> 3 %
                        // in leaf, 27 -> 7 % in winter)
                        float2 cnFd = _PSXFarForest2 > 0.5 && _PSXFF2Card.w > _PSXFF2Card.z ? _PSXFF2Card.zw : _HorizonFade.xy;
                        float cnHf = _HorizonFringe > 0.5 ? 1.0
                                 : saturate((cnHd - cnFd.x) / max(cnFd.y - cnFd.x, 1.0));
                        if (cnHf > 0.0)
                        {
                            const float cnCell = 9.0;
                            float2 cnW = i.wpos.xz;
                            float4 cnCr = PSXCrownAt(cnW, cnCell);
                            // crowns to a pixel: from about a fifth of a crown a
                            // pixel the field turns into the mean it stands for
                            float cnFp = max(length(dWx), length(dWy));
                            float cnVis = 1.0 - saturate((cnFp / cnCell - 0.18) / 0.32);
                            // STANDS: one colour runs a hundred metres or so; the
                            // conifers gather in their own (coves of hemlock, spruce)
                            float cnS = PSXRockNoise(cnW / 90.0) * 0.6 + PSXRockNoise(cnW / 280.0 + 3.7) * 0.4;
                            float cnS2 = PSXRockNoise(cnW / 150.0 + 11.3);
                            float cnShare = lerp(_CanopySpruce.z, _CanopySpruce.w, smoothstep(_CanopySpruce.x, _CanopySpruce.y, i.wpos.y));
                            cnShare = saturate(cnShare * (0.45 + 1.1 * cnS2));
                            float cnR2 = frac(cnCr.y * 7.13 + 0.37), cnR3 = frac(cnCr.y * 53.3 + 0.11);
                            float3 cnBroad = PSXCanopyPick(cnS * 0.7 + cnCr.y * 0.45) * (0.8 + 0.4 * cnR3);
                            float3 cnCrown = cnR2 < cnShare ? _CanopyConifer.rgb * (0.85 + 0.3 * cnR3) : cnBroad;
                            float cnOnC = cnCr.x > 0.0 ? 1.0 : 0.0;
                            float3 cnPix = lerp(_CanopyGap.rgb, cnCrown, cnOnC);
                            // the stand's own mean, SMOOTH across stands (a pick of discrete
                            // crowns read as camouflage blotches at 5 km): warm to cool
                            float3 cnWarm = (_CanopyP0.rgb + _CanopyP1.rgb + _CanopyP2.rgb) * (1.0 / 3.0);
                            float3 cnCool = (_CanopyP3.rgb + _CanopyP4.rgb) * 0.5;
                            float3 cnMeanB = lerp(cnWarm, cnCool, smoothstep(0.25, 0.75, cnS)) * (0.92 + 0.16 * cnS2);
                            float3 cnMean = lerp(lerp(cnMeanB, _CanopyConifer.rgb, cnShare), _CanopyGap.rgb, 0.12);
                            // CLUMPS: crowns gather in clumps 20-60 m across, lit and shaded - the
                            // grain the eye still reads on a ridge 5-10 km off, where one crown is
                            // under a pixel (mean-preserving; gone where a clump is under ~2 px)
                            float cnG = PSXRockNoise(cnW / 23.0) * 0.6 + PSXRockNoise(cnW / 61.0 + 7.1) * 0.4;
                            cnMean *= 1.0 + 0.76 * saturate(1.0 - cnFp / 14.0) * (cnG - 0.5);
                            float3 cnCol = lerp(cnMean, cnPix, cnVis);
                            // the DOME's light: its normal leans out from its centre;
                            // a gap is in its neighbours' shade, more so at a low sun
                            float3 cnNg = normalize(i.wnrm);
                            float3 cnLs = normalize(_PSXLightDir.xyz);
                            float3 cnNd = normalize(cnNg + float3(cnCr.z, 0.0, cnCr.w) * 0.85);
                            float cnHigh = saturate(cnLs.y * 1.6);
                            float cnDome = min(saturate(dot(cnNd, cnLs)) / max(saturate(dot(cnNg, cnLs)), 0.08), 2.0);
                            float cnSunPix = cnOnC > 0.5 ? cnDome : lerp(0.15, 0.55, cnHigh);
                            float cnAoPix = cnOnC > 0.5 ? lerp(0.62, 1.0, cnCr.x) : 0.4;
                            float cnSunF = lerp(lerp(0.72, 0.92, cnHigh), cnSunPix, cnVis);
                            float cnAoF = lerp(0.8, cnAoPix, cnVis);
                            // a cliff at the 60 m grid's own scale: grey rock between
                            // fewer crowns (Linville Gorge's walls, Grandfather's crest)
                            float cnRk = smoothstep(0.80, 0.66, cnNg.y) * 0.65;
                            // FAR FOREST 2: the canopy's grain at every distance (see _PSXFarForest2)
                            if (_PSXFarForest2 > 0.5)
                            {
                                float ffFp = max(cnFp, 0.05);
                                float ffPx = cnCell / ffFp;   // pixels one 9 m crown spans
                                // the crowns themselves while one spans about _PSXFF2Tex.w px (3); their dark gaps
                                // only by ffGapK below (fix 12-06: at 2-5 px a crown with a black gap read as a
                                // cobblestone with black mortar)
                                float ffPxW = max(_PSXFF2Tex.w, 0.5);
                                float ffVc = smoothstep(ffPxW * 0.6, ffPxW * 1.4, ffPx) * (_PSXFF2Dress.y > 0.0 ? _PSXFF2Dress.y : 1.0);
                                // a gap's shade only where the gap itself spans pixels (a crown 1.2-2.4x the drawn
                                // size); smaller, a gap is the stand's mean colour and light: band-limited, no dark
                                // mortar, nothing under a pixel to shimmer
                                float ffGapK = smoothstep(ffPxW * 1.2, ffPxW * 2.4, ffPx);
                                float ffKeep = _PSXFF2Dress.w > 0.0 ? _PSXFF2Dress.w : _PSXFF2Tex.y;
                                // groups of crowns, 18-288 m: each octave while it spans 1.2-2.4 px or more; the
                                // smallest drawn one also carries the evergreens' specks and the stands' colour
                                float ffG = 0.0, ffAmp = 1.0, ffSpk = 0.0, ffSpkW = 0.0, ffHue = 0.0, ffHueW = 0.0;
                                [unroll] for (int ffK = 1; ffK <= 5; ffK++)
                                {
                                    float ffCell = cnCell * exp2((float)ffK);
                                    float ffVis = smoothstep(1.2, 2.4, ffCell / ffFp);
                                    float2 ffQ = cnW / ffCell + float2(17.3, 5.1) * ffK;
                                    ffG += (PSXFF2Noise(ffQ) - 0.5) * ffAmp * ffVis;
                                    ffAmp *= ffKeep;
                                    // the first octave drawn (and the one before it fading out): specks and hue
                                    float ffFirst = ffVis * (1.0 - ffSpkW);
                                    ffSpk += PSXFF2Noise(ffQ * 1.37 + 41.7) * ffFirst; ffSpkW += ffFirst;
                                    ffHue += PSXFF2Noise(ffQ * 0.61 + 9.2) * ffFirst; ffHueW += ffFirst;
                                }
                                ffSpk = ffSpkW > 1e-3 ? ffSpk / ffSpkW : 0.5;
                                ffHue = ffHueW > 1e-3 ? ffHue / ffHueW : 0.5;
                                // the stands' broadleaf colour, continuous (old: a hard pick per stand read as blotches)
                                float3 ffBroad = PSXFF2Ramp(cnS * 0.35 + ffHue * 0.35 + 0.15) * (0.92 + 0.16 * cnS2);
                                float ffShare = saturate(cnShare * _PSXFF2Grade.w);
                                float3 ffMean = lerp(lerp(ffBroad, _CanopyConifer.rgb, ffShare * 0.5), _CanopyGap.rgb, 0.12);
                                // the evergreens: dark specks where the smallest drawn octave says so
                                float ffSpkM = smoothstep(1.0 - ffShare - 0.10, 1.0 - ffShare + 0.06, ffSpk) * _PSXFF2Tex.z * saturate(ffSpkW);
                                // (fix 12-06: a speck is an evergreen in the stand, not a black hole: _PSXFF2Edge.z lifts it)
                                ffMean = lerp(ffMean, lerp(_CanopyConifer.rgb * 1.1, ffMean, saturate(_PSXFF2Edge.z)), ffSpkM);
                                // the grain (mean-preserving), a little stronger toward a low sun (lit and shaded crowns);
                                // per dress its strength (_PSXFF2Dress.x) and the darkest it takes a stand (.z)
                                float ffLow = _PSXFF2Dress.z > 0.0 ? _PSXFF2Dress.z : 0.4;
                                float ffGrain = 1.0 + clamp(ffG * _PSXFF2Tex.x * (_PSXFF2Dress.x > 0.0 ? _PSXFF2Dress.x : 1.0) * lerp(1.25, 0.9, cnHigh), ffLow - 1.0, 0.6);
                                float3 ffFar = ffMean * ffGrain;
                                // the crowns where they are big enough (their own colour, dome and gap), else the groups;
                                // the gaps' colour, shade and the domes' light only as far as ffGapK allows
                                // (an evergreen crown lifted toward the stand as its specks are: job 3b drew them as
                                // near-black blots on a fall slope)
                                float3 ffCon = lerp(_CanopyConifer.rgb * (0.85 + 0.3 * cnR3), ffBroad, saturate(_PSXFF2Edge.z));
                                float3 ffCrC = cnR2 < ffShare ? ffCon : ffBroad * (0.8 + 0.4 * cnR3);
                                float3 ffPix = cnOnC > 0.5 ? ffCrC : lerp(ffMean, _CanopyGap.rgb, ffGapK);
                                cnCol = lerp(ffFar, ffPix * lerp(1.0, ffGrain, 0.5), ffVc);
                                float ffSunFar = lerp(0.72, 0.92, cnHigh);
                                float ffSunPix = cnOnC > 0.5 ? lerp(ffSunFar, cnDome, ffGapK) : lerp(ffSunFar, lerp(0.15, 0.55, cnHigh), ffGapK);
                                float ffAoPix = cnOnC > 0.5 ? lerp(0.8, lerp(0.62, 1.0, cnCr.x), ffGapK) : lerp(0.8, 0.4, ffGapK);
                                cnSunF = lerp(ffSunFar, ffSunPix, ffVc);
                                cnAoF = lerp(0.8, ffAoPix, ffVc);
                                // rock only on the steepest facets (old: every facet past ~37 degrees went grey)
                                cnRk = smoothstep(0.62, 0.48, cnNg.y) * _PSXFF2Card.y;
                                cnOnC *= ffVc;
                                cnVis = ffVc;
                            }
                            cnCol = lerp(cnCol, float3(0.15, 0.15, 0.145), cnRk * (1.0 - cnOnC * cnVis * 0.5));
                            // the fringe card: its own shading, the land's colour
                            if (_HorizonFringe > 0.5) { cnCol *= tex.rgb * 2.0; cnSunF = 1.0; cnAoF = 1.0; }
                            // FAR FOREST 2: the dress's colour graded toward the far cards in front
                            if (_PSXFarForest2 > 0.5) cnCol = PSXFF2GradeCol(cnCol);
                            tex.rgb = lerp(tex.rgb, cnCol, cnHf);
                            cnSun = lerp(1.0, cnSunF, cnHf);
                            cnAO = lerp(1.0, cnAoF, cnHf);
                        }
                    }
                    else if (_HorizonCanopy.a > 0.0)
                    {
                        float hf = saturate((cnHd - _HorizonFade.x) / max(_HorizonFade.y - _HorizonFade.x, 1.0)) * _HorizonCanopy.a;
                        if (hf > 0.0)
                        {
                            float2 mu = abs(frac(i.wpos.xz * (_HorizonFade.z * 0.5)) * 2.0 - 1.0);
                            float3 macro = tex2D(_HorizonMacro, mu).rgb;
                            float ml = dot(macro, float3(0.2126, 0.7152, 0.0722)) / max(_HorizonFade.w, 0.01);
                            tex.rgb = lerp(tex.rgb, _HorizonCanopy.rgb * ml, hf);
                        }
                    }
                    else
                        tex.rgb = tex.rgb * 0.5 + PSXMainTex(_MainTex, uv * 0.137 + float2(0.31, 0.17)).rgb * _Color.rgb * 0.5;
                }
                // LEAF VIVID (the mountain forest, owner 2026-11-08: "the tree
                // leave colors still seems dull and lifeless")
                // (foliage-look) THE LEAF'S ALBEDO, one rule for every pack: what is leaf on the sheet (its twigs and bark,
                // grey, stay) takes its species' hue this dress at the luminance of its kind; the sheet gives only the
                // texel's own light and dark about its mean.
                bool folRule = _PSXFol.x > 0.5 && _LeafVivid.z > 0.5 && _LeafMean.w > 0.5 && _PSXFol.y > 0.5 && _PSXFol.y < 3.5;
                bool folLeaf = folRule && _PSXNight < 0.999;   // (at night the old picture, bit for bit)
                // (leafbeam-1223) this pixel is a leaf and the hour has beams: lbC, its colour to them (LEAVES IN A LIGHT BY NIGHT, above)
            #if defined(PSX_FACADE) || defined(PSX_ATLAS)
                const bool lbOn = false;
            #else
                bool lbOn = _PSXLeafBeam.x > 0.0 && _PSXHeadNight > 0.0 && (_LeafVivid.z > 0.5 || (_Cutoff > 0.001 && _PSXCrownFrame.w > 0.0));
            #endif
                float3 lbC = tex.rgb;
                if (folLeaf || (folRule && lbOn))
                {
                    float flL = dot(tex.rgb, FOL_LW), flMx = max(tex.r, max(tex.g, tex.b));
                    float flSat = (flMx - min(tex.r, min(tex.g, tex.b))) / max(flMx, 1e-3);
                    float flLeaf = _LeafMean.y > 0.5 && _LeafMean.y < 1.5 ? 1.0 : smoothstep(0.26, 0.42, flSat);
                    float flRel = pow(clamp(flL / max(_LeafMean.x, 1e-3), 0.12, 3.2), 0.80);
                    float flRnd = 0.5, flUp = 0.6;
                #ifdef PSX_LODFADE
                    flRnd = i.lodD.y;
                    if (i.crownF.w > 0.0) flUp = saturate((i.wpos.y - i.crownF.y) / i.crownF.w);
                #endif
                    float2 flQ = float2(i.wpos.x + i.wpos.z * 0.73, i.wpos.y * 1.3 + i.wpos.z * 0.31);
                    float flN = PSXFF2Noise(flQ / 2.3) * 0.65 + PSXFF2Noise(flQ / 0.8 + 7.7) * 0.35;
                    float3 flHue = _LeafHue.rgb;
                #ifdef PSX_LODFADE
                    // the tulip trees among the broad crowns (their own share, as built): old gold
                    if (_LeafTulip.a > 0.01 && frac(flRnd * 7.31 + 0.27) < _LeafTulip.a) flHue = _LeafTulip.rgb;
                #endif
                    float3 flC;
                    if (_LeafMean.y > 0.5 && _LeafMean.y < 1.5) flC = _PSXFolNeedle.rgb * (_PSXFolNeedle.w / max(dot(_PSXFolNeedle.rgb, FOL_LW), 1e-3)) * (0.9 + 0.2 * flRnd);
                    else if (_LeafHue.w < 0.5 && _PSXFol.y > 2.5) flC = PSXFolGreen(flRnd) * 0.80;   // (rhododendron, laurel: green all year)
                    else flC = PSXFolLeaf(flHue, _LeafHue.w, flRnd, flUp, flN);
                    // (twigs and bark on the sheet: a fair grey-brown at the sheet's own light and dark)
                    float3 flBark = tex.rgb * clamp(0.055 / max(flL, 1e-3), 0.5, 1.6);
                    lbC = lerp(flBark, flC * flRel, flLeaf);
                    if (folLeaf) tex.rgb = lbC;
                    lbC *= clamp(pow(max(_LeafMean.x, 1e-3) / 0.11, _PSXLeafBeam2.w), 0.75, 1.4);   // (leafbeam-1223; read by the beam alone)
                }
                if (!folLeaf && (_LeafVivid.x != 1.0 || _LeafVivid.y != 1.0))
                {
                    float lum = dot(tex.rgb, float3(0.2126, 0.7152, 0.0722));
                    tex.rgb = max(lerp(lum.xxx, tex.rgb, _LeafVivid.x), 0.0) * _LeafVivid.y;
                    float lumV = lum * _LeafVivid.y;   // (the saturation step keeps luminance)
                    // FALL 2: the turned leaf's shadowed side runs warmer and redder than its lit side
                    // (gold to copper, orange to rust, scarlet to blood red - his pictures' "brown" is
                    // copper h 48-55, ours went olive h 64-78), and the leaf a little brighter (_LeafFall.y;
                    // a far card's sheet already holds it: its copy carries 1)
                    float fallOn = _LeafFall.x > 0.5 ? 1.0 : 0.0;
                    float fallWarm = fallOn * (1.0 - smoothstep(FALL2_WARM_LO, FALL2_WARM_HI, lumV));
                    if (_LeafVivid.w > 0.0)
                        tex.rgb = lerp(tex.rgb, LeafRecolour(_LeafTarget.rgb * lerp(1.0, FALL2_WARM_DARK, fallWarm), lumV), _LeafVivid.w);
                #ifdef PSX_LODFADE
                    // EACH TREE ITS OWN (lodD.y: the instance's own number, the
                    // same at every level - the impostor shares the mesh's
                    // origin): a share of the canopy in tulip-poplar yellow, and
                    // every crown a little warmer or cooler than the next
                    if (_LeafTulip.a > 0.0)
                    {
                        if (frac(i.lodD.y * 7.31 + 0.27) < _LeafTulip.a)
                            tex.rgb = lerp(tex.rgb, LeafRecolour(_LeafTulip.rgb * lerp(1.0, FALL2_WARM_DARK, fallWarm), lumV), 0.85) * lerp(1.0, FALL2_GOLD_GAIN, fallOn);
                        float hv = frac(i.lodD.y * 13.7 + 0.61) - 0.5;
                        tex.rgb *= 1.0 + hv * float3(0.16, 0.03, -0.16);
                    }
                #endif
                    if (fallOn > 0.5 && _LeafFall.y > 0.0) tex.rgb *= _LeafFall.y;
                    // FALL 2: EARLY, PEAK AND LATE FALL (the calendar's day, Seasons.FallPhase). The
                    // build paints the peak; before it a share of the crowns has not turned yet (the
                    // tree's own number, as the tulip share: the same at every level and on its far
                    // card) and the rest is half turned; after it the colour goes russet and dull.
                    // A draw with no instance number (the far chunk cards) takes the same mean.
                    if (_LeafFall.x > 0.5 && _PSXFallPhase.x > 0.5)
                    {
                        float ph = _PSXFallPhase.y;
                        float lumF = dot(tex.rgb, float3(0.2126, 0.7152, 0.0722));
                        float early = saturate(1.0 - ph * 2.0);
                        float late = saturate(ph * 2.0 - 1.0);
                        if (early > 0.0)
                        {
                        #ifdef PSX_LODFADE
                            float still = step(frac(i.lodD.y * 3.71 + 0.13), early * 0.8);
                            float gk = saturate(still + early * 0.3);
                        #else
                            float gk = early * 0.8 + early * 0.3 * (1.0 - early * 0.8);
                        #endif
                            tex.rgb = lerp(tex.rgb, LeafRecolour(float3(0.636, 1.0, 0.182), lumF), gk);
                        }
                        if (late > 0.0)
                            tex.rgb = lerp(tex.rgb, LeafRecolour(float3(1.0, 0.292, 0.074), lumF) * 0.72, saturate(late * 1.25) * 0.85);
                    }
                }
                // (leafbeam-1223) the colour a beam finds: without the gains the daylight sheets wear, bright sheets brought under a
                // real leaf's ceiling (each texel's own light and dark kept), and its green a leaf's, not a lamp's
                if (lbOn)
                {
                    if (!folRule) lbC = tex.rgb / max(min(_LeafVivid.y, 1.6) * (_LeafFall.x > 0.5 ? max(_LeafFall.y, 1.0) : 1.0), 1.0);
                    float lbL = max(dot(lbC, FOL_LW), 1e-4);
                    float lbDry = saturate((lbC.r - lbC.g * 0.95) / max(lbC.r, 1e-4) * 4.0);
                    float lbTop = lerp(_PSXLeafBeam.y, _PSXLeafBeam.z, lbDry);
                    lbC = max(lerp(lbL.xxx, lbC, _PSXLeafBeam2.y), 0.0) * (lbTop * (1.0 - exp(-lbL * _PSXLeafBeam2.x / lbTop)) / lbL);
                }
                // (rainlook round 4, RainLook.TreeCalm; _PSXLookOff2.y 1 = OLD, z the strength, 0 = TREE_CALM_K)
                // TREE COLOUR: CALMER BY DAY. The owner: trees "glowing like objects in a blacklight" at dusk and
                // by day, night right. Measured: the light on the city's leaves at dusk is a third of the road's,
                // yet they read brighter - their own colour gains (LeafVivid's brightness x1.6, the fall's gold
                // gain) are what lift them. Their BRIGHTNESS only is eased by day and at dusk: the colour is
                // scaled as a whole, so its hue and saturation (the fall's red, orange and gold) are kept.
                // Off at night (_PSXNight 1): the night picture is the bit-for-bit same. The foliage path only
                // (_LeafVivid.z): fences, signs, poles and bark are not touched.
                // (leaflight round 2) with TREES: SUN AND SHADE on, this row is inert: the leaf light decides, and the
                // colour gains' lift by day is taken out here by its own LEAF_ALBEDO_CUT (night: x1, the same picture)
                if (folLeaf) { }
                else if (_LeafVivid.z > 0.5 && _PSXLookOff2.w < 0.5)
                    tex.rgb *= 1.0 - LEAF_ALBEDO_CUT * saturate((1.0 - _PSXNight) * 8.0);
                else if (_LeafVivid.z > 0.5 && _PSXLookOff2.y < 0.5)
                {
                    float calmK = _PSXLookOff2.z > 0.0 ? _PSXLookOff2.z : TREE_CALM_K;
                    tex.rgb *= 1.0 - calmK * saturate((1.0 - _PSXNight) * 8.0);
                }
                // (trees 12-01) SNOW ON THE CONIFER MODELS (_LeafSnow.x > 0: the snow dress's needles only, set by the
                // stage builder; 0 on every other material, which then skips this). What faces the sky carries snow:
                // the upper sides of the needle tiers and the tops white, fading to the green under the boughs; a share
                // of the spray's own texel structure is kept so the load reads as snow on needles, not paint.
                // x the load (1 = the snow dress), y z the facing band (N.y from y to z), w the snow's albedo.
                // (coordinator 12-01) EVERY MESH TREE: the beeches' limbs and held leaves, the barks, the kit's rocks,
                // logs and rails carry _LeafSnow too, worn in every dress - so the term also waits for the global
                // _PSXSnowCover (SeasonDress: 1 only in the snow dress with the LAB row SNOW ON TREES AND ROCKS NEW).
                // (winter 12-03) _LeafSnow.x < 0: a kit plant's (the beeches, barks, rocks, logs, rails), worn only with
                // the LAB row SNOW ON EVERY PLANT AND ROCK (_PSXSnowCover 2); its load is -x
                if (_LeafSnow.x != 0.0 && _PSXSnowCover > (_LeafSnow.x < 0.0 ? 1.5 : 0.5))
                {
                    float snLoad = abs(_LeafSnow.x);
                    float snN = normalize(i.wnrm).y;
                    float snLum = dot(tex.rgb, float3(0.2126, 0.7152, 0.0722));
                    // (a floor: the frost and the snow caught in every spray, so a bough seen from below is not summer
                    // green; a cap: the needles show through the load)
                    float snK = max(smoothstep(_LeafSnow.y, _LeafSnow.z, snN + (snLum - 0.12) * LEAF_SNOW_TEXEL), LEAF_SNOW_FLOOR) * LEAF_SNOW_CAP * snLoad;
                    // A TREE'S FAR CARD (_PSXCrownCard.z: the tree-match card, its sheet drawn from the side with the snow
                    // a side view shows): seen from above, its model shows the white tops of every tier, so the card
                    // whitens by how far the eye looks down on it - no step in whiteness at the hand-over from a ridge
                    if (_PSXCrownCard.z > 0.5)
                        snK = smoothstep(LEAF_CARD_SNOW_LO, LEAF_CARD_SNOW_HI, normalize(_WorldSpaceCameraPos - i.wpos).y) * LEAF_CARD_SNOW * snLoad;
                    float3 snCol = LEAF_SNOW_TINT * _LeafSnow.w * lerp(0.78, 1.04, saturate(snLum * 5.0));
                    tex.rgb = lerp(tex.rgb, snCol, saturate(snK));
                    lbC = lerp(lbC, snCol, saturate(snK));   // (leafbeam-1223: snow on a leaf is snow in a beam)
                }
                clip(tex.a - _Cutoff);
            #ifdef PSX_LODFADE
                // THE LOD HAND-OVER (MeshForest): one level dithers out over a
                // band while the next dithers in over the same band, on the
                // same screen-door pattern - the out side draws where the
                // pattern is under its share, the in side where it is over
                // the other's - so a tree changes level without a pop, and a
                // plant at its draw limit dissolves instead of vanishing.
                {
                    float ld = i.lodD.x;
                    // thinned: this instance's own limit somewhere in [x, 1] of the band
                    float lo = _PSXLodThin.x > 0.0 ? ld / lerp(_PSXLodThin.x, 1.0, i.lodD.y) : ld;
                    float2 lpx = floor(i.pos.xy);
                    float ldith = frac(52.9829189 * frac(dot(lpx, float2(0.06711056, 0.00583715))));
                    if (_PSXLodFade.y > _PSXLodFade.x)
                        clip(ldith - (1.0 - saturate((ld - _PSXLodFade.x) / (_PSXLodFade.y - _PSXLodFade.x))) + 1e-5);
                    if (_PSXLodFade.w > _PSXLodFade.z && _PSXLodThin.x <= 0.0)
                        clip((1.0 - saturate((lo - _PSXLodFade.z) / (_PSXLodFade.w - _PSXLodFade.z))) - ldith - 1e-5);
                }
            #endif
                // A CROWN CARD (_CrownFade): shown from 28 degrees above the
                // level and steeper, gone under 15, dithered between. The card
                // faces up and culls its back, so the eye is always above it.
                if (_CrownFade > 0.5)
                {
                    float crownUp = normalize(_WorldSpaceCameraPos - i.wpos).y;
                    float2 cpx = floor(i.pos.xy);
                    float cDith = frac(52.9829189 * frac(dot(cpx, float2(0.06711056, 0.00583715))));
                    clip(saturate((crownUp - 0.26) / 0.21) - cDith - 1e-5);
                }
                // THE STAGE HORIZON's corridor stand-in: nothing nearer than its cut
                if (_NearCut > 0.0) clip(length(i.wpos - _WorldSpaceCameraPos) - _NearCut);
                // and the detail's edge: all but the land dissolves into it
                if (_PSXDetailFade.y > 0.0 && _Horizon < 0.5)
                {
                    float dd = length(i.wpos - _WorldSpaceCameraPos);
                    // FAR FOREST 2: a far tree card (it grows with distance) thins out over a longer stretch, so
                    // the forest's far edge is a gradient into the canopy behind it, not a line
                    bool ddFF = _PSXFarForest2 > 0.5 && _PSXFarGrow.z > 1.0;
                    float ddFrom = _PSXDetailFade.x - (ddFF ? _PSXFF2Card.x : 0.0);
                    float ddTo = _PSXDetailFade.y;
                    // (fix 12-06) and its far edge follows the stands, not a circle round the eye: a world-anchored
                    // field pulls a stand's edge up to _PSXFF2Edge.x nearer, so the band's top is ragged on screen
                    if (ddFF && _PSXFF2Edge.x > 0.0)
                    {
                        float2 ddQ = i.wpos.xz / max(_PSXFF2Edge.y, 10.0);
                        float ddPull = (PSXFF2Noise(ddQ) * 0.6 + PSXFF2Noise(ddQ * 2.7 + 5.3) * 0.4) * _PSXFF2Edge.x;
                        ddFrom -= ddPull; ddTo -= ddPull;
                    }
                    if (dd > ddFrom)
                    {
                        float2 dpx2 = floor(i.pos.xy);
                        float ddith = frac(52.9829189 * frac(dot(dpx2, float2(0.06711056, 0.00583715))));
                        clip((1.0 - saturate((dd - ddFrom) / max(ddTo - ddFrom, 1.0))) - ddith - 1e-5);
                    }
                }
                // THE FAR LAND (CityFarLand): only past the squeeze's start A,
                // where the streamed world has stopped - in all three draws, so
                // the depth-only two write nothing over the world's own ground
                if (_SkyFarLand > 0.5)
                {
                    float fF = _ProjectionParams.z * SKYLINE_FAR;
                    float fA = min(_PSXFogNear, fF - 30.0);
                    fA = fA < 50.0 ? min(50.0, fF * 0.5) : fA;
                    clip(length(i.wpos - _WorldSpaceCameraPos) - fA);
                }
                // CITY POP-IN (CityTileFade.cs): the 0.5 s fade of a tile that
                // stands up, and the hand-overs, as ONE dither both sides share
                // pixel for pixel (one draws exactly where the other does not,
                // so a proxy and the building it stands for never fight in
                // depth): nearer than the squeeze's start A a live tile draws
                // its buildings and the proxy steps out; past A the proxy
                // (squeezed in front) draws them and the tile's own copy steps
                // out. In all three skyline draws alike.
                float tileFade = PSXTileFadeMode();
                if (tileFade > 0.5)
                {
                    float4 tf = tex2Dlod(_PSXTileFadeTex, float4(i.tileUV.xy, 0.0, 0.0));
                    float2 dpx = floor(i.pos.xy);
                    float dith = frac(52.9829189 * frac(dot(dpx, float2(0.06711056, 0.00583715))));
                    float tF = _ProjectionParams.z * SKYLINE_FAR;
                    float tA = min(_PSXFogNear, tF - 30.0);
                    tA = tA < 50.0 ? min(50.0, tF * 0.5) : tA;
                    bool past = length(i.wpos - _WorldSpaceCameraPos) > tA;
                    bool proxyLike = (tileFade > 1.5 && tileFade < 2.5) || tileFade > 4.5;
                    // in: this side's share (a dither under it draws)
                    float inF = tileFade < 1.5 ? tf.g : tileFade < 2.5 ? (i.tileUV.z > 0.5 ? tf.a : 1.0)
                              : tileFade < 3.5 ? tf.b : tileFade < 4.5 ? tf.g : 1.0;
                    if (inF < 0.999) clip(inF < 0.001 ? -1.0 : inF - dith - 1e-5);
                    // out: the other side's share of a hand-over (a dither under it does not)
                    float outF = proxyLike ? (past ? 0.0 : tf.r)
                               : (tileFade > 3.5 && past && _PSXTileFadeOn.x > 0.5 ? tf.a : 0.0);
                    if (outF > 0.001) clip(outF > 0.999 ? -1.0 : dith - outF);
                }
                // THE FLICKER FINDER: the draw's ID, alpha its distance (2 km = 1)
                // (_PSXIdOn 2: THE TREE MATCH BAKE - Editor/PSXRacingBuilder.TreeMatch.cs - reads a tree's own
                // surface colour off its mesh for its far card: the albedo as worked out above, halved to
                // keep a leaf brightened past 1 inside the 8 bits; never set in the game)
                if (_PSXIdOn > 0.5) return _PSXIdOn > 1.5 ? fixed4(tex.rgb * 0.5, 1.0) : fixed4(_PSXIdCol.rgb, saturate(length(i.wpos - _WorldSpaceCameraPos) / 2000.0));
                // the skyline's depth-only draws (2, 3): nothing to shade
                if (_SkylinePass > 1.5) return fixed4(0, 0, 0, 0);

                // The pixel's normal, guarded like the vertex's: two
                // interpolated normals can cancel, and normalize(0) is a NaN
                // that GLSL ES leaves undefined.
                float nl2 = dot(i.wnrm, i.wnrm);
                float3 N = nl2 > 1e-8 ? i.wnrm * rsqrt(nl2) : float3(0, 1, 0);
                float3 toEye = _WorldSpaceCameraPos - i.wpos;
                float eyeDist = length(toEye);
                float3 V = toEye / max(eyeDist, 1e-4);
                float3 Ngeo = N;   // (the face's own; N below may take the HD relief)
              #ifdef UPTOWN_WALL
                // THE STONE BASES (uptown-1224): level courses 0.76 m high with a joint 25 mm deep in its own shadow and a lit lip under
                // it, each course a little its own tone. Box filtered: far off it is the mean and never shimmers. No texture read.
                float stoneY = i.wpos.y/0.76, stoneFw = fwidth(stoneY);
                float2 stoneAt = i.wpos.xz - float2(-2400.0,4650.0);
                [branch] if (_UptownOn > 0.5 && facC7*(1.0-facMetal)*(1.0-facCrown)*step(hostID,0.5)*step(-3900.0,i.fac.z) > 0.5
                             && abs(Ngeo.y) < 0.3 && dot(stoneAt,stoneAt) < 1562500.0)   // (not facYF: a part's v is its height over the SEA)
                {
                    float joint = PSXPulseBox(stoneY,0.033,stoneFw), lip = PSXPulseBox(stoneY+0.022,0.022,stoneFw);
                    float tone = (CltHash(float2(floor(stoneY),facKey))-0.5)*0.11*saturate(1.6-2.0*stoneFw);
                    tex.rgb *= (1.0+tone)*(1.0-0.58*joint)*(1.0+0.16*lip);
                    // (the pale stones were chosen in a test box that drew them at 0.43 of their albedo: held back here, no new tiles)
                    float stoneHi = max(max(i.facade.r,i.facade.g),max(i.facade.b,1e-3));
                    tex.rgb *= min(1.0,(0.80+(stoneHi-0.80)*(_UptownStoneK > 0.05 ? _UptownStoneK : CLT_STONE_K))/stoneHi);
                }
                // THE ROLL-UP DOOR (it carries the kit's DarkDoor tint and the empty descriptor): gray steel in slats of 0.10 m, each round
                // at its top and in shade at its foot, filtered as the courses are.
                [branch] if (_UptownOn > 0.5 && abs(facCol-4.0) < 0.5 && hostID < 0.5 && abs(Ngeo.y) < 0.3 && dot(stoneAt,stoneAt) < 1562500.0
                             && all(abs(i.facade.rgb-float3(0.80,1.60,1.99)) < 0.03))
                {
                    float slatY = i.wpos.y/0.10, slatFw = fwidth(slatY), slatK = saturate(1.5-2.0*slatFw);
                    float gap = PSXPulseBox(slatY,0.14,slatFw), bow = (frac(slatY)-0.45)*0.30*slatK;
                    tex.rgb = dot(tex.rgb,float3(0.2126,0.7152,0.0722))*float3(1.02,1.0,0.97)*(1.0+bow)*(1.0-0.55*gap);
                }
                // THE LOUVERS AND THE LOBBY DOORS (black by day, red-brown under a sodium lamp): gray metal before a dark hollow; and a piece as
                // tall and wide as a pair of doors IS one: bronze stiles, a rail at the foot and at the head, dark glass between.
                float2 doorGlass = 0.0;   // x: how much of the pixel is a door's glass, y: how far up the door
                [branch] if (darkPart > 0.5)
                {
                    bool gray = i.facade.g > 0.71;
                    tex.rgb = gray ? float3(0.150,0.146,0.138) : float3(0.030,0.029,0.027);
                    float2 q = (winUV-float2(0.4822,0.7723))/float2(0.0004,0.0003), along = float2(-Ngeo.z,Ngeo.x);
                    float2 stepM = float2(length(float2(dot(dWx.xz,along),dot(dWy.xz,along))),length(float2(dWx.y,dWy.y)));
                    float2 size = stepM/max(float2(length(float2(fdx.x,fdy.x))*FACADE_COLS/0.0004,length(float2(fdx.y,fdy.y))/0.0003),1e-6);
                    if (gray && abs(Ngeo.y) < 0.3 && size.y > 1.6 && size.x > 1.2 && size.x < 8.0)
                    {
                        float2 at = saturate(q)*size, soft = max(stepM,0.004);
                        float leaf = size.x/(size.x > 2.6 ? 4.0 : 2.0);
                        float stile = abs(at.x-round(at.x/leaf)*leaf);
                        float bar = max(saturate((0.055-stile)/soft.x+0.5),max(saturate((0.20-at.y)/soft.y+0.5),saturate((0.09-size.y+at.y)/soft.y+0.5)));   // (no push bar: the quad's uv is too coarse for one)
                        doorGlass = float2(1.0-bar,at.y/size.y);
                        tex.rgb = lerp(float3(0.030,0.026,0.021),float3(0.125,0.104,0.080),bar);
                    }
                }
                // (the red brick of column 12 was the brightest thing on its street at night: down to the old brown brick's level, the day as it is)
                if (wallSlice > 0.5 && abs(facCol-12.0) < 0.5) tex.rgb *= lerp(float3(1.0,1.0,1.0),float3(0.60,0.72,0.66),_PSXNight);
              #endif
            #ifdef PSX_HD
                // THE HD NORMAL: the set's tangent-space normal in a frame built
                // from the screen derivatives of position and uv (Schueler's
                // cotangent frame) - the generated meshes carry no tangents, and
                // need none. Every light below reads this N.
                float3 hdT, hdB;
                {
                    float3 p1 = cross(dWy, N), p2 = cross(N, dWx);
                    hdT = p1 * hdDx.x + p2 * hdDy.x;
                    hdB = p1 * hdDx.y + p2 * hdDy.y;
                    float hdInv = rsqrt(max(max(dot(hdT, hdT), dot(hdB, hdB)), 1e-20));
                    // (relief 12-25) THE FRAME WAS MIRRORED. hdT is D x the slope of u, hdB D x the slope of v, with D = dot(dWx, p1): the
                    // way round in which the picture is drawn. Unity draws into a texture, D is negative there, and both axes pointed
                    // backwards: every bump was lit as a dent. Its sign taken out holds in a texture, on the screen, on every device, on a
                    // mirrored uv and from behind.
                    if (_PSXHDFrame > 0.5 && dot(dWx, p1) < 0.0) hdInv = -hdInv;
                    hdT *= hdInv; hdB *= hdInv;
                }
              #ifdef UPTOWN_WALL
                float4 hdN4 = float4(0.5, 0.5, 1.0, 1.0); float hdAOs = 1.0, hdRs = 1.0;
                [branch] if (facArr < 0.5 && hdOff < 0.5)   // (a wall out of the arrays reads its own three below, a wall of the old sheet has no relief: these were read and thrown away)
                {
                    hdN4 = PSX_RB_GRAD(_HDNormal, hdUV, hdDx, hdDy);
                    hdAOs = PSX_RB_GRAD(_HDAO, hdUV, hdDx, hdDy).r; hdRs = PSX_RB_GRAD(_HDRough, hdUV, hdDx, hdDy).r;
                }
              #else
                float4 hdN4 = PSX_RB_GRAD(_HDNormal, hdUV, hdDx, hdDy);
                float hdAOs = PSX_RB_GRAD(_HDAO, hdUV, hdDx, hdDy).r, hdRs = PSX_RB_GRAD(_HDRough, hdUV, hdDx, hdDy).r;
              #endif
              #if defined(PSX_FACADE) && defined(UNITY_SEPARATE_TEXTURE_SAMPLER)
                [branch] if (facArr > 0.5)
                {
                    #ifdef UPTOWN_WALL
                    [branch] if (wallSlice > 0.5 && _UptownOn > 1.5)
                    {
                        float3 tuv = float3(hdUV,wallSlice-1.0);
                        [branch] if (upNear > 0.0) hdN4 = _UptownNormal.SampleGrad(UPTOWN_SAMPLER,tuv,hdDx*(1.0+0.25*district),hdDy*(1.0+0.25*district));
                        float3 packU = _UptownSurface.SampleGrad(UPTOWN_SAMPLER,tuv,hdDx*(1.0+0.25*district),hdDy*(1.0+0.25*district)).rgb;
                        hdRs = packU.r; hdAOs = packU.g; facGlassHD = packU.b;
                    }
                    else
                  #endif
                    {
                    hdN4 = _FacadeHDNrm.SampleGrad(sampler_HDNormal, float3(hdUV, facSlice), hdDx, hdDy);
                    float4 fmk = _FacadeHDMask.SampleGrad(sampler_HDNormal, float3(hdUV, facSlice), hdDx, hdDy);
                    hdRs = fmk.r; hdAOs = fmk.g; facGlassHD = fmk.b;
                    }
                }
              #endif
                float3 hdNT = UnpackNormal(hdN4);
              #ifdef UPTOWN_WALL
                if (wallSlice > 0.5 && _UptownOn > 1.5)
                {
                    hdNT.xy = (hdN4.rg * 2.0 - 1.0) * upNear;
                    hdNT.z = sqrt(saturate(1.0 - dot(hdNT.xy,hdNT.xy)));
                }
              #endif
                float3 snAdd = 0.0;
                // (snow 12-21, SnowHD) THE SNOW'S RELIEF WITHOUT A GRID: the one normal map at its 2.3 m tile drew a
                // lattice under a low sun at 8 x 8 (tile check); a second read of it, turned a quarter and at 0.43 of
                // the scale (a non-integer ratio, so the two periods never meet), added in the tangent plane. Only
                // on a material that sets _SnowWorld: a uniform branch, one more fetch there.
                [branch] if (_SnowWorld > 0.0)
                {
                    float2 rUV = float2(hdUV.y, -hdUV.x) * 0.43 + float2(0.31, 0.57);
                    float3 n2 = UnpackNormal(PSX_RB_GRAD(_HDNormal, rUV, float2(hdDx.y, -hdDx.x) * 0.43, float2(hdDy.y, -hdDy.x) * 0.43));
                    hdNT = normalize(float3(hdNT.xy * 0.75 + float2(-n2.y, n2.x) * 0.6, hdNT.z));
                #ifdef PSX_GROUNDBLEND
                    // (round 3, LAB "snownear") THE CRUST AT THE WHEELS: within ~15 m the same map once more at 4.3 x the
                    // frequency (a 53 cm repeat: footprint-scale clumps and crust edges a 2.3 m tile cannot hold at a
                    // driver's eye), faded out by 15 m before its own repeat could show
                    float nearK = _PSXSnowNear < 0.5 ? 0.0 : saturate(1.0 - (eyeDist - SNOW_NEAR_M * 0.4) / (SNOW_NEAR_M * 0.6));
                    [branch] if (nearK > 0.0)
                    {
                        float3 n3 = UnpackNormal(PSX_RB_GRAD(_HDNormal, hdUV * 4.3 + float2(0.71, 0.13), hdDx * 4.3, hdDy * 4.3));
                        hdNT = normalize(float3(hdNT.xy + n3.xy * 0.7 * nearK, hdNT.z));
                    }
                #endif
                    // (snow 12-21, round 2) THE RELIEF IN FLAT LIGHT: under an overcast sky after a snowfall the sun
                    // term is weak and the first frames read as flat white paint; real snow shows its crust by the
                    // sky's light - the pits darker (cavity), the faces toward the brighter sky a little lighter
                    float2 snTilt = hdNT.xy;
                    [branch] if (snSteep > 0.5 && gtSide > 0.002)
                    {
                        // (snowcar2-1222) A STEEP FACE'S RELIEF from the side it faces (as the rock's, below): the read from above
                        // is a streak there. hdNT keeps the share of the face that looks up; snAdd is the rest, in world axes.
                        float s = _SnowWorld * 1.0;
                        float3 nX = UnpackNormal(PSX_RB_GRAD(_HDNormal, i.wpos.zy * s, dWx.zy * s, dWy.zy * s));
                        float3 nZ = UnpackNormal(PSX_RB_GRAD(_HDNormal, i.wpos.xy * s, dWx.xy * s, dWy.xy * s));
                        float2 w2 = gtW.xz / max(gtW.x + gtW.z, 1e-4);
                        float sideZ = nX.z * w2.x + nZ.z * w2.y;
                        snAdd = (float3(0.0, nX.y, nX.x) * w2.x + float3(nZ.x, nZ.y, 0.0) * w2.y) * gtSide;
                        snTilt = lerp(hdNT.xy, float2(0.0, nX.y * w2.x + nZ.y * w2.y), gtSide);
                        hdNT = float3(hdNT.xy * (1.0 - gtSide), lerp(hdNT.z, sideZ, gtSide));
                        hdAOs = lerp(hdAOs, 0.92, gtSide); hdRs = lerp(hdRs, 0.85, gtSide);
                    }
                    tex.rgb *= saturate(1.0 - SNOW_CAVITY * (1.0 - hdNT.z) * (1.0 - 0.6 * snBare) + SNOW_SKYTILT * dot(snTilt, float2(0.55, 0.45)));
                #ifdef PSX_GROUNDBLEND
                    // SPARKLE: ice grains that catch the light for one view and not the next (the cell's hash keyed to the
                    // view direction, so they twinkle as the car moves); by day only, gone by ~9 m where a grain is under
                    // a pixel. (fleet 5.6) They were 16 mm SQUARES on the ground plane: white confetti at the driver's
                    // side, streaks down a bank's face. Now round points of 2-3 mm in 7 mm cells of all three axes.
                    float spK = _PSXSnowNear < 0.5 ? 0.0 : saturate(1.0 - eyeDist / 9.0) * saturate(1.0 - _PSXNight * 1.5);
                    [branch] if (spK > 0.0)
                    {
                        float3 spP = i.wpos * 140.0, spC = floor(spP);
                        spC -= 2048.0 * floor(spC / 2048.0);
                        float spH = PSXLitHash(spC.xz + spC.y * float2(37.0, 61.0) + floor(V.xz * 9.0) * 17.31);
                        float3 spD = frac(spP) - 0.5;
                        tex.rgb *= 1.0 + SNOW_SPARKLE * spK * step(0.9955, spH) * saturate(1.5 - dot(spD, spD) * 9.0);
                    }
                #endif
                }
                // (asphalt-1221) the second grain copy's relief turned back into the first's frame; tar flat and smooth
                [branch] if (asphOn > 0.5)
                {
                    [branch] if (asph.mixB > 0.004)
                    {
                        float3 aN = UnpackNormal(PSX_RB_GRAD(_HDNormal, asph.uvB, asph.axB, asph.ayB));
                        hdNT = lerp(hdNT, float3(PSXAsphBack(aN.xy), aN.z), asph.mixB);
                    }
                    hdNT = normalize(float3(hdNT.xy * (1.0 - 0.85 * asph.tar), max(hdNT.z, 0.2)));
                    hdRs = lerp(hdRs - 0.06 * asph.polish, 0.50, asph.tar);
                }
                // road paint: thermoplastic fills the aggregate - flatter,
                // smoother, no cavities (rbPaint 0 off the road base)
                // the gutter pan's own relief, turned into the road's frame (its
                // x runs along = the road's y; its y runs away from the curb)
                if (rbGutter > 0.0)
                {
                    float3 gN = UnpackNormal(PSX_RB_GRAD(_GutterNrm, gUV, gDx, gDy));
                    hdNT = lerp(hdNT, float3(gN.y * gSide, gN.x, gN.z), rbGutter);
                }
                hdNT = lerp(hdNT, float3(0.0, 0.0, 1.0), max(rbPaint * 0.7, hdOff));
                N = normalize(hdNT.x * hdT + hdNT.y * hdB + hdNT.z * N + snAdd);
                float hdAO = lerp(hdAOs, 1.0, max(rbPaint, max(hdOff, rbGutter)));
                float hdRough = lerp(lerp(hdRs, 0.80, rbGutter), 0.55, rbPaint);
                hdRough = lerp(hdRough, 1.0, hdOff);
            #endif
            #ifdef PSX_ROCKFACE
                // THE ROAD CUT'S ROCK (owner 2026-11-11: the cuts read as "just
                // flat rock textures. Very bland, repetitive"; his Parkway
                // photographs: grey-brown gneiss, tan iron staining, dark seep
                // streaks down from the ledges, moss and lichen on what faces
                // up). The pack's photoscanned cliff, projected in WORLD space
                // on the two vertical planes (weighted by the facet's normal,
                // so a block's side takes the other projection) at a fine and
                // a coarse scale on a turned frame - no tile reads twice - and
                // its normal map lighting the sun per pixel below.
                float3 rkN0 = N;
                // (rockshade) which plane the stone is drawn on goes by the facet the player sees, not by the light's smoothed
                // normal: a flat ledge drawn from the side is a comb of streaks. A share of the smoothed one keeps the change
                // from facet to facet soft
                float3 rkNw = N;
                if (_RockShade > 0.5) rkNw = normalize(normalize(i.tileUV) + 0.7 * N);
                float rkSun = 1.0, rkAO = 1.0;
                {
                    float3 an = abs(rkNw);
                    // (rockshade) sharper on the second light: two unrelated planes half and half washed out every leaning face
                    float rkPw = _RockShade > 0.5 ? 10.0 : 4.0;
                    float2 wSide = pow(an.xz + 1e-3, rkPw); wSide /= (wSide.x + wSide.y);
                    float s1 = _RockParams.x, s2 = _RockParams.y;
                    // (tunnel2, _RockTop) the up / down plane's share
                    float wTop = 0.0;
                    if (_RockTop > 0.5) { float3 p4 = pow(an + 1e-3, rkPw); wTop = p4.y / (p4.x + p4.y + p4.z); }
                    wSide *= 1.0 - wTop;
                    float2 pX = i.wpos.zy, pZ = i.wpos.xy;
                    float2 gXx = dWx.zy, gXy = dWy.zy, gZx = dWx.xy, gZy = dWy.xy;
                    float2 pY = i.wpos.xz, gYx = dWx.xz, gYy = dWy.xz;
                    // along the face (whichever plane it is drawn on), and height: the stains, seeps, moss and snow below are drawn in them
                    float along = i.wpos.z * wSide.x + i.wpos.x * wSide.y;
                    float hY = i.wpos.y;
                    float3 rock, rkD = 0.0;
                    float lf, lc, rkFlat = 0.0;     // (rkFlat 1: a ledge seen from above, NEW alone)
                    [branch] if (_RockTile > 0.5)
                    {
                        // (rocktile-1222, LAB "rocktile") A TILE, NOT A SCAN'S SHEET. The scan is an unwrapped one: the fans of colour
                        // between its islands were laid on the cuts with the stone, every 7.5 m. This is the owner's Mountain pack's layered
                        // gneiss, seamless both ways, twice - at two sizes, its layers dipping 11 and 26 degrees the same way all along the
                        // road - and patches of the one lie in the other, so neither repeat can be counted.
                        if (rkNw.y > 0.0) rkFlat = smoothstep(0.35, 0.65, wTop);
                        float mk = PSXRockNoise3(i.wpos / 6.3 + 9.1) * 0.66 + PSXRockNoise3(i.wpos / 1.9 + 3.3) * 0.34;
                        float rA = _RockParams.x * 1.10, rB = _RockParams.x * 0.71;
                        float3 cA = 0.0, cB = 0.0, dA = 0.0, dB = 0.0;
                        float2 n2;
                        [branch] if (mk < 0.60)
                        {
                            [branch] if (wSide.x > 0.02) { cA += PSXRockTile(pX, gXx, gXy, rA, RKT_A, 0.13, n2) * wSide.x; dA += float3(0.0, n2.y, n2.x) * wSide.x; }
                            [branch] if (wSide.y > 0.02) { cA += PSXRockTile(pZ, gZx, gZy, rA, RKT_A, 0.41, n2) * wSide.y; dA += float3(n2.x, n2.y, 0.0) * wSide.y; }
                            [branch] if (wTop > 0.02)    { cA += PSXRockTile(pY, gYx, gYy, rA, RKT_A, 0.67, n2) * wTop;    dA += float3(n2.x, 0.0, n2.y) * wTop; }
                            float kA = (wSide.x > 0.02 ? wSide.x : 0.0) + (wSide.y > 0.02 ? wSide.y : 0.0) + (wTop > 0.02 ? wTop : 0.0);
                            cA /= kA;
                        }
                        [branch] if (mk > 0.40)
                        {
                            [branch] if (wSide.x > 0.02) { cB += PSXRockTile(pX, gXx, gXy, rB, RKT_B, 0.59, n2) * wSide.x; dB += float3(0.0, n2.y, n2.x) * wSide.x; }
                            [branch] if (wSide.y > 0.02) { cB += PSXRockTile(pZ, gZx, gZy, rB, RKT_B, 0.23, n2) * wSide.y; dB += float3(n2.x, n2.y, 0.0) * wSide.y; }
                            [branch] if (wTop > 0.02)    { cB += PSXRockTile(pY, gYx, gYy, rB, RKT_B, 0.83, n2) * wTop;    dB += float3(n2.x, 0.0, n2.y) * wTop; }
                            float kB = (wSide.x > 0.02 ? wSide.x : 0.0) + (wSide.y > 0.02 ? wSide.y : 0.0) + (wTop > 0.02 ? wTop : 0.0);
                            cB /= kB;
                        }
                        // the join runs along the stone's own cracks: whichever is the darker there gives way last
                        float jn = dot(cA - cB, float3(0.2126, 0.7152, 0.0722));
                        float mB = smoothstep(0.42, 0.58, mk + clamp(jn * 0.6, -0.05, 0.05) * saturate(1.0 - abs(mk - 0.5) * 10.0));
                        rock = lerp(cA, cB, mB) * RKT_GAIN;
                        rkD = lerp(dA, dB, mB);
                        lf = dot(rock, float3(0.2126, 0.7152, 0.0722));
                        // broad masses, a tenth lighter and darker, over 11 m (the tile is even, so it needs its own)
                        rock *= 0.84 + 0.32 * PSXRockNoise3(i.wpos / 11.0 + 1.7);
                        lc = lf;
                        rkAO = saturate(0.55 + 0.9 * lc);
                    }
                    else
                    {
                        // fine: on each plane; coarse: the same planes turned 31 degrees
                        const float2x2 rkRot = float2x2(0.857, -0.515, 0.515, 0.857);
                        float3 aX = tex2Dgrad(_RockTex, pX * s1, gXx * s1, gXy * s1).rgb;
                        float3 aZ = tex2Dgrad(_RockTex, pZ * s1 + 0.37, gZx * s1, gZy * s1).rgb;
                        float3 cX = tex2Dgrad(_RockTex, mul(rkRot, pX) * s2 + 0.11, mul(rkRot, gXx) * s2, mul(rkRot, gXy) * s2).rgb;
                        float3 cZ = tex2Dgrad(_RockTex, mul(rkRot, pZ) * s2 + 0.71, mul(rkRot, gZx) * s2, mul(rkRot, gZy) * s2).rgb;
                        float3 fine = aX * wSide.x + aZ * wSide.y;
                        float3 coarse = cX * wSide.x + cZ * wSide.y;
                        if (wTop > 0.001)
                        {
                            fine += tex2Dgrad(_RockTex, pY * s1 + 0.53, gYx * s1, gYy * s1).rgb * wTop;
                            coarse += tex2Dgrad(_RockTex, mul(rkRot, pY) * s2 + 0.29, mul(rkRot, gYx) * s2, mul(rkRot, gYy) * s2).rgb * wTop;
                        }
                        // the fine's detail on the coarse's tone: the coarse sets the
                        // light and dark masses, the fine the grain
                        lf = dot(fine, float3(0.2126, 0.7152, 0.0722));
                        lc = dot(coarse, float3(0.2126, 0.7152, 0.0722));
                        rock = fine * lerp(1.0, lc / max(lf, 0.03), 0.45);
                        rkAO = saturate(0.55 + 0.9 * lc);
                    }
                    // THE STAIN: grey gneiss and tan iron-stained rock in broad
                    // patches (12-30 m), a warmer weathered band here and there
                    float stain = PSXRockPatch(i.wpos, float2(along, hY), 1.0 / 13.0, 0.0) * 0.6 + PSXRockPatch(i.wpos, float2(along, hY), 1.0 / 31.0, 5.3) * 0.4;
                    float lum = dot(rock, float3(0.2126, 0.7152, 0.0722));
                    float3 rkGrey = float3(0.47, 0.465, 0.45), rkTan = float3(0.70, 0.58, 0.42);
                    float3 hue = lerp(rkGrey, rkTan, smoothstep(0.38, 0.72, stain));
                    rock = lerp(rock, lum * hue * 2.4, 0.62);
                    // SEEP STREAKS: narrow dark runs down the face (stretched
                    // noise, 0.6 m wide, 12 m long), wetter and darker low down
                    float seep = PSXRockPatch(i.wpos, float2(along, hY), float2(1.7, 0.085), float2(0.0, 3.1)) * 0.7 + PSXRockPatch(i.wpos, float2(along, hY), float2(4.3, 0.2), 0.0) * 0.3;
                    float seepM = (1.0 - rkFlat) * smoothstep(0.6, 0.8, seep) * (0.55 + 0.45 * PSXRockPatch(i.wpos, float2(along, hY), float2(1.0 / 9.0, 0.0), float2(0.0, 1.7)));
                    rock *= lerp(1.0, 0.42, seepM);
                    rock = lerp(rock, rock * float3(0.85, 0.95, 0.80), seepM * 0.5);
                    // MOSS where the rock faces up (the ledges, the block tops)
                    // and a mossy band in patches; LICHEN as pale flecks
                    float up = saturate((rkN0.y - 0.28) / 0.35);
                    float mossN = PSXRockPatch(i.wpos, float2(along, hY), 0.7, 0.0) * 0.6 + PSXRockPatch(i.wpos, float2(along, hY), 1.0 / 6.0, 2.2) * 0.4;
                    // (in patches, never a whole ledge: a lit up-facing facet
                    // took the moss to a lime band the length of the cut)
                    float moss = saturate(up * smoothstep(0.45, 0.7, mossN) * 0.75 + smoothstep(0.78, 0.9, mossN) * 0.45) * _RockParams.w;
                    float3 mossC = float3(0.11, 0.135, 0.055) * (0.8 + 0.6 * lf);
                    if (_RockTile > 0.5)
                    {
                        // (rocktile) moss roots in the cracks and dies back on the bare humps: broken by the stone under it, darker,
                        // drier in hue, and never the flat lime sheet a whole lit facet wore
                        float hump = lf / 0.138;
                        moss *= 0.85 * saturate(1.75 - hump) * smoothstep(0.30, 0.62, PSXRockNoise3(i.wpos * 2.9 + 5.1) * 0.6 + PSXRockNoise3(i.wpos * 8.3) * 0.4);
                        mossC = float3(0.092, 0.102, 0.046) * (0.35 + 0.65 * hump);
                    }
                    rock = lerp(rock, mossC, moss);
                    float lichen = smoothstep(0.83, 0.92, PSXRockPatch(i.wpos, float2(along, hY), 5.0, 7.7)) * (1.0 - moss);
                    rock = lerp(rock, float3(0.58, 0.59, 0.55), lichen * 0.25);
                    // (trees 12-01) SNOW ON THE LEDGES AND TOPS in the snow dress (_PSXSnowCover): what faces up
                    // carries it, broken in patches, never on a sheer face
                    if (_PSXSnowCover > 1.5)   // (2: PSX_SNOW_ALL=1, the next round)
                    {
                        float snUp = saturate((rkN0.y - 0.22) / 0.33);
                        float snNz = PSXRockPatch(i.wpos, float2(along, hY), 1.3, 4.1) * 0.65 + PSXRockPatch(i.wpos, float2(along, hY), 4.0, 1.9) * 0.35;
                        // (snowcar2-1222, "snowsteep") on what faces up the side planes' "along" flips from one axis to the other
                        // with the least tilt, and drew a comb of stripes over every ledge: from above there
                        [branch] if (_PSXSnowSteep > 0.5)
                            snNz = lerp(snNz, PSXRockNoise(i.wpos.xz * 1.3 + 4.1) * 0.65 + PSXRockNoise(i.wpos.xz * 4.0 + 1.9) * 0.35, smoothstep(0.35, 0.70, abs(rkN0.y)));
                        float snR = saturate(snUp * 1.25 - smoothstep(0.55, 0.85, snNz) * 0.6) * smoothstep(0.02, 0.12, snUp);
                        rock = lerp(rock, LEAF_SNOW_TINT * 0.80 * (0.88 + 0.24 * lf), snR);
                        moss *= 1.0 - snR;
                    }
                    tex.rgb = rock * _Color.rgb;

                    float rkK = _RockParams.z * (1.0 - moss * 0.6);
                    [branch] if (_RockTile > 0.5)
                        N = normalize(N + rkD * (rkK * RKT_RELIEF));
                    else
                    {
                        // THE NORMAL: the scan's own, on whichever plane carries it
                        float3 nX = UnpackNormal(tex2Dgrad(_RockNrm, pX * s1, gXx * s1, gXy * s1));
                        float3 nZ = UnpackNormal(tex2Dgrad(_RockNrm, pZ * s1 + 0.37, gZx * s1, gZy * s1));
                        float sx = rkNw.x >= 0.0 ? 1.0 : -1.0, sz = rkNw.z >= 0.0 ? 1.0 : -1.0;
                        // (relief 12-25) the planes are the world's own (pX, pZ are not turned with the face), so their relief is too: turned
                        // with the face, the cuts that look west and north were lit mirrored along the road
                        if (_PSXHDFrame > 0.5) { sx = 1.0; sz = -1.0; }
                        // plane x: tangent along z (flipped with the face), up y
                        float3 dX = float3(0.0, nX.y, nX.x * sx);
                        float3 dZ = float3(nZ.x * -sz, nZ.y, 0.0);
                        float3 dY = 0.0;
                        if (wTop > 0.001)
                        {
                            float3 nY = UnpackNormal(tex2Dgrad(_RockNrm, pY * s1 + 0.53, gYx * s1, gYy * s1));
                            dY = float3(nY.x, 0.0, nY.y) * wTop;
                        }
                        N = normalize(N + (dX * wSide.x + dZ * wSide.y + dY) * rkK);
                    }
                    float3 Ld0 = normalize(_PSXLightDir.xyz);
                    rkSun = min(saturate(dot(N, Ld0)) / max(saturate(dot(rkN0, Ld0)), 0.08), 2.5);
                }
            #endif

                // THE TERRAIN DETAIL (TerrainDetail.cs): grass, dirt, rock and
                // snow carry a photographed grain near the eye. The sheet is
                // projected on the world plane this surface faces most (the
                // ground from above, a cut or bank from the side) at a 2 m
                // repeat and a coarser one, and only its LUMINANCE moves the
                // albedo, by 1 on average, so the dress's colour and
                // the snow's whiteness stay theirs. Gone by the fade's end, and
                // its point-filtered mips run to grey before that. The branch
                // is uniform per material until the fade, then per pixel:
                // tex2Dgrad with the derivatives taken above, so neither the
                // branch nor the projection's switch can pick a wrong mip.
                float4 dAmt = _PSXDetailMask * _PSXDetailParams.w;
                float dSum = dot(dAmt, float4(1.0, 1.0, 1.0, 1.0));
                float dFade = saturate(1.0 - (eyeDist - _PSXDetailParams.y) * _PSXDetailParams.z);
                if (dSum * dFade > 0.0)
                {
                    float3 an = abs(N);
                    float2 dP = i.wpos.xz, dGx = dWx.xz, dGy = dWy.xz;
                    if (an.y < max(an.x, an.z))
                    {
                        if (an.x >= an.z) { dP = i.wpos.zy; dGx = dWx.zy; dGy = dWy.zy; }
                        else              { dP = i.wpos.xy; dGx = dWx.xy; dGy = dWy.xy; }
                    }
                    // TWO OCTAVES of the one sheet: the fine grain at the repeat
                    // and the same grain DETAIL_COARSE x larger (offset, at a
                    // non-integer ratio, so neither grid lines up with the
                    // other). At 480 lines the fine one alone has gone into its
                    // mips by 10-15 m, and the slope or the cut beyond the wall
                    // stayed as smooth as before; the coarse one carries clumps
                    // and facets out to the fade. Each octave weighs 0.75:
                    // k = 1 + 0.75 x sum over both of amount x (2t - 1).
                    #define DETAIL_COARSE 0.27
                    float dS = _PSXDetailParams.x;
                    float dC = dS * DETAIL_COARSE;
                    float4 dT = tex2Dgrad(_PSXDetailTex, dP * dS, dGx * dS, dGy * dS);
                    float4 dU = tex2Dgrad(_PSXDetailTex, dP * dC + float2(0.37, 0.61), dGx * dC, dGy * dC);
                    tex.rgb *= max(1.0 + 1.5 * (dot(dT + dU, dAmt) - dSum) * dFade, 0.0);
                }

                // WHAT A SHOWER LEFT HERE, AND WET GROUND (weatherlayers-1223; the owner's fall: "road can be damp, terrain can
                // be wet"). The ground has a layer of its own (_PSXGroundWet, TimeOfDay from WeatherLayers), and a shower's
                // over it. Wet soil is much darker, wet rock and gravel darker, wet grass a little and deeper in colour, and
                // seen flat along the ground all of them shine; snow is not wet. Two uniform tests where nothing is.
                float gWet = 0.0;
                {
                    float gAny = _PSXDetailMask.x + _PSXDetailMask.y + _PSXDetailMask.z;
                    [branch] if (_PSXShower.x > 0.5 && gAny + _Wet > 0.001) PSXShowerAt(_PSXRain2CoverTex, i.wpos);
                    [branch] if (gAny > 0.001 && _PSXDetailMask.w <= 0.0 && _PSXGroundWet + _PSXShower.x > 0.001)
                    {
                        gWet = (_PSXGroundWet + (1.0 - _PSXGroundWet) * PSXShGround) * saturate(N.y * 2.5 - 0.25) * (1.0 - patchSnow);
                        // (it is the near and the middle ground that shows it; the far land's paint is the dress's)
                        gWet *= lerp(1.0, 0.45, saturate((eyeDist - 120.0) / 380.0));
                        float3 gK = _PSXDetailMask.xyz / gAny;
                        float gL = dot(tex.rgb, float3(0.2126, 0.7152, 0.0722));
                        float3 gDeep = max(lerp(gL.xxx, tex.rgb, 1.18), 0.0);
                        tex.rgb = lerp(tex.rgb, gDeep * dot(gK, float3(0.74, 0.56, 0.60)), gWet);
                    #ifdef PSX_HD
                        hdRough *= 1.0 - 0.45 * gWet;
                    #endif
                        // (the sheen sits on the lighter grains, the hollows stay dark: a flat veil made a wet ditch read as grey asphalt)
                        gWet *= dot(gK, float3(0.45, 0.62, 0.62)) * (0.25 + 0.75 * smoothstep(0.02, 0.22, gL));
                    }
                }

                // Headlights and lamps are added to the vertex light, not to
                // the result: a beam on a texture lights the texture. Each
                // table is walked ONCE for what it lights and - on a wet
                // material - what it streaks down the water. specOn is this
                // material's _Wet times the hour's wetness, the same for every
                // pixel of a draw, so the spec branch inside is uniform and a
                // dry surface (every one in daylight) never pays for it.
                float wetMat = _Wet * _PSXWetness;
                // RAIN 2 (PSXRain2.cginc): where the water stands here and the
                // rings the rain throws on it - found once, before the lamp
                // tables (their glints read the water's tilt) and PSXWetAmount.
                // A uniform branch: off, nothing below it is evaluated.
                if (_PSXRain2.x > 0.5) PSXRain2At(wetMat, i.wpos, N, eyeDist, uv);
                float specOn = (wetMat > WET_MIN || _Shore > 0.5) ? 1.0 : 0.0;
                float3 headD, headS, lampD, lampS;
                // (leafbeam-1223) a clump of leaves stands square to the light that finds it (V: the eye stands by the lamps; a beam from
                // beyond a leaf gives it none, as before); how one leaf in it faces is taken where the light meets the leaf, below
                float lbW = lbOn ? saturate(_PSXLeafBeam.x * _PSXHeadNight) : 0.0;
                // (leafground-1224) this N carries a relief: the surface's own face says whether a beam reaches it (PSXBeamFacing);
                // the stages' planted ground (_GroundTri) says so with a relief and without one
                if (_PSXGroundBeam.x > 0.5 && _Cutoff <= 0.001 && !lbOn)
                {
            #if defined(PSX_HD) || defined(PSX_ROCKFACE)
                    const float relief = 1.0;
            #else
                    const float relief = 0.0;
            #endif
                    _PSXReliefFace = float4(Ngeo, _GroundTri > 0.0 && _PSXGroundCover.x > 0.0 ? 2.0 : relief);
                }
                PSXHeadlightsBoth(i.wpos, lbOn ? V : N, V, WET_HEAD_POW, specOn, headD, headS);
                PSXLampsBoth(i.wpos, N, V, WET_LAMP_POW, specOn, lampD, lampS);
            #ifdef PSX_PAINTVARY
                headD *= i.paint; lampD *= i.paint;
            #endif
            #ifdef PSX_FACADE
                // (night-r1 12-07, lampglints; NightR1.cs) THE LAMPS IN DRY GLASS AND METAL, at night: the facade's
                // glass and metal (the materials block below) walk the facades' own glint table (StreetLights: the
                // best-ranked street lamps, wet or dry; PSXLamps.cginc PSXLampGlints). A uniform switch.
                float glintOn = (PSX_R1_GLINT && _PSXNight > 0.01) ? 1.0 : 0.0;
            #endif
                // THE SUN, shadowed; THE SKY, if there is any overhead; and
                // the shoulder (the DAY PASS in the header). With no hour
                // applied i.sun is zero, i.amb is the old clamped light - under
                // the toe by construction - and both maps answer 1.
                // A cutout (a tree card, a fence) takes no shade from leaves -
                // PSXSunShadow says why. _Cutoff is a uniform.
                float leaf = _Cutoff > 0.001 ? 1.0 : 0.0;
                // A CAR's shadow takes some of the sky too, where the sun
                // alone leaves it too faint to see (PSXCarAmbientKeep).
                float carVis;
                float3 shN = N;
            #ifdef PSX_ROCKFACE
                // (rockshade) the shadow map is asked a step off the ROCK, not off the stone's own grain: a frayed edge else
                if (_RockShade > 0.5) shN = rkN0;
            #endif
            #ifdef PSX_LODFADE
                // (trunkline-1224) A STAGE TREE'S BARK UNDER LEAVES (PSXSunShadow.cginc, psxLeafShift): the noise is the trunk's own,
                // measured from its foot, two octaves on two slants so that neither runs in stripes down the trunk; nothing of it
                // knows the screen or the clock. Far off it is gone, and the edge is a slow ramp.
                if (_PSXTrunkLine > 0.5 && _Cutoff <= 0.001 && _LeafVivid.z < 0.5 && _Horizon < 0.5)
                {
                    float3 tlQ = i.wpos - i.crownF.xyz;
                    float tlFar = smoothstep(TRUNK_EDGE_NEAR, TRUNK_EDGE_FAR, eyeDist);
                    // blotches of 0.33 and 0.13 m: narrower than a trunk, or the edge only leans (seen: 0.6 m on trunks of 0.3 to 0.5 m)
                    float tlN = PSXShadeNoise(float2(tlQ.x + tlQ.y * 0.55, tlQ.z - tlQ.y * 0.35) * 3.0 + 71.0) * 0.5
                              + lerp(PSXShadeNoise(float2(tlQ.x - tlQ.y * 0.70, tlQ.z + tlQ.y * 0.90) * 8.0 + 37.0), 0.5,
                                     smoothstep(TRUNK_EDGE_FINE.x, TRUNK_EDGE_FINE.y, eyeDist)) * 0.5;
                    psxLeafShift = (tlN * 2.0 - 1.0) * TRUNK_EDGE_M * (1.0 - tlFar);
                    psxLeafSoft = clamp(eyeDist * TRUNK_EDGE_SOFT_PER_M, TRUNK_EDGE_SOFT, TRUNK_EDGE_FAR_SOFT);
                }
            #endif
                float sunVis = PSXSunShadowCar(i.wpos, shN, eyeDist, leaf, carVis);
                float skyKeep = PSXSkyOpen(i.wpos, N, leaf);
                // (bridgeshade) the same factors with no map in the way: the lit
                // reference whose hue a shaded point keeps (PSXShadeKeepHue)
                float skyOwn = 1.0, sunOwn = 1.0;
            #ifdef PSX_BAKEDSKY
                skyKeep = min(skyKeep, i.amb.w);
                skyOwn = i.amb.w;
            #endif
            #ifdef PSX_FACADE
                // the tower's AO (THE TOWER-SCALE STRUCTURE): the sky's light,
                // and a little of the sun's
                skyKeep *= facAO;
                sunVis *= lerp(1.0, facAO, FST_AO_SUN);
                skyOwn *= facAO;
                sunOwn *= lerp(1.0, facAO, FST_AO_SUN);
            #endif
                float3 sunIn = i.sun;
                float3 ambIn = i.amb.rgb;
                // LEAF LIGHT (leaflight, above PSXLeafLight): the foliage's light per pixel by its place in its crown,
                // by day and at dusk; at night (_PSXNight 1) the vertex light as it was, bit for bit. Uniform branch.
                if (_LeafVivid.z > 0.5 && _PSXLookOff2.w < 0.5 && _PSXSunModel > 0.5 && _PSXNight < 0.999)
                {
                    float4 lfCrown = float4(0.0, 0.0, 0.0, 0.0);
                    float lfCard = 0.0, lfRnd = 0.5;
                #ifdef PSX_LODFADE
                    lfCrown = i.crownF;
                    lfCard = _PSXCrownCard.z > 0.5 ? 1.0 : 0.0;
                    lfRnd = i.lodD.y;
                #endif
                    float3 lfSun, lfAmb;
                    float lfBounce;
                    float lfMapW;
                    float lfMap = PSXLeafMapVis(i.wpos, eyeDist, lfMapW);
                    float2 lfUV = (lfCrown.w <= 0.0 && _PSXCrownCard.x > 0.0 && _PSXCrownCard.z < 0.5) ? uv : float2(-1.0, -1.0);
                    PSXLeafLight(i.wpos, normalize(i.wnrm), lfCrown, lfCard, lfRnd, lfMap, lfMapW, lfUV, lfSun, lfAmb, lfBounce);
                    // (round 2, tools only) one term alone in false colour: 1 the crown's shade, 2 the facing, 3 the sky
                    // share, 4 the neighbours, 5 the light through (x4), 6 the frame (r shell, g height, b 1 mesh /
                    // 0.5 far card / 0 none), 7 the map's say (r its sun, g its weight)
                    if (_PSXLeafDiag > 0.5)
                    {
                        int dm = (int)(_PSXLeafDiag + 0.5);
                        if (dm == 6) return fixed4(gLeafDbg[5], gLeafDbg[6], gLeafDbg[7], 1.0);
                        if (dm == 7) return fixed4(lfMap, lfMapW, 0.0, 1.0);
                        if (dm == 8) return fixed4(saturate(dot(lfSun, float3(0.2126, 0.7152, 0.0722)) * 0.5).xxx, 1.0);   // the sun it gets, /2
                        if (dm == 9) return fixed4(saturate(dot(lfAmb, float3(0.2126, 0.7152, 0.0722)) * 2.0).xxx, 1.0);   // the sky and bounce, x2
                        float dv = dm == 1 ? gLeafDbg[0] : dm == 2 ? gLeafDbg[1] : dm == 3 ? gLeafDbg[2] : dm == 4 ? gLeafDbg[3] : saturate(gLeafDbg[4] * 4.0);
                        return fixed4(dv, dv, dv, 1.0);
                    }
                    // the shade's light in the leaf's own colour (its chroma at unit luminance, held to 2.2x a channel)
                    float lfLum = max(dot(tex.rgb, float3(0.2126, 0.7152, 0.0722)), 0.02);
                    lfAmb += min(tex.rgb / lfLum, 2.2) * lfBounce;
                    float lfVar = lerp(0.88, 1.08, lfRnd);
                    float lfDay = saturate((1.0 - _PSXNight) * 8.0);
                    sunIn = lerp(sunIn, lfSun * lfVar, lfDay);
                    ambIn = lerp(ambIn, lfAmb * lfVar, lfDay);
                }
            #ifdef PSX_LODFADE
                // (leaflight round 2) A TRUNK UNDER ITS CROWN: a forest tree's bark (the same draw's frame, not a leaf)
                // sees the sky round its crown and its neighbours' (LEAF_BARK_SKY), and past the leaf shadow map's
                // reach the sun as the forest's mean through the leaves (near the eye the map already patterns it)
                if (_LeafVivid.z < 0.5 && _Horizon < 0.5 && i.crownF.w > 0.0 && _PSXBareDress < 0.5 && _PSXLookOff2.w < 0.5 && _PSXSunModel > 0.5 && _PSXNight < 0.999)
                {
                    float bkW; PSXLeafMapVis(i.wpos, eyeDist, bkW);
                    float bkDay = saturate((1.0 - _PSXNight) * 8.0);
                    ambIn *= lerp(1.0, _PSXFol.x > 0.5 || _PSXLeafFill > 0.0 ? 0.85 : LEAF_BARK_SKY, bkDay);
                    sunIn *= lerp(1.0, LEAF_BARK_SUN, (1.0 - bkW) * bkDay);
                }
            #endif
            #ifdef PSX_HD
                // the sun at THIS pixel's normal: the vertex's sun, scaled by how
                // much more (or less) the mapped normal faces it than the face
                // does - so an hour with no sun still has none - and the sky's
                // light through the set's AO
                float3 Ld = normalize(_PSXLightDir.xyz);
                float geoNdl = saturate(dot(Ngeo, Ld)), hdNdl = saturate(dot(N, Ld));
                sunIn = i.sun * min(hdNdl / max(geoNdl, 0.05), 3.0);
                ambIn *= hdAO;
                // the road base's daylight gain, faded out by dusk (_PSXNight 0.75)
                // so the lamp-lit dusk and night roads stay exactly as tuned
                {
                    float dayG = lerp(rbDayGain, 1.0, saturate(_PSXNight / 0.75));
                    sunIn *= dayG; ambIn *= dayG;
                }
                // (bldgmtn 12-22) a mountain town's wall the sun only grazes (under ~9 degrees) leaves the sun by degrees: such a wall runs
                // along its own shadow map's texels and stood in upright dark stripes. Only the towns' materials (_NightVtx 2), only walls
                if (_NightVtx > 1.5 && abs(Ngeo.y) < 0.35) sunIn *= smoothstep(0.03, 0.16, geoNdl);
            #endif
            #ifdef PSX_ROCKFACE
                sunIn *= rkSun;
                ambIn *= rkAO;
            #endif
                // the far canopy's domes and gaps (1 everywhere else)
                sunIn *= cnSun;
                ambIn *= cnAO;
                // (foliage-look) the far crowns under the near trees' light, by day; at night the land's own
                if (folK > 0.0 && _PSXSunModel > 0.5)
                {
                    float fkD = folK * saturate((1.0 - _PSXNight) * 8.0);
                    sunIn = lerp(sunIn, folSun, fkD);
                    ambIn = lerp(ambIn, folAmb, fkD);
                }
                // (bldgmtn 12-23) A MOUNTAIN TOWN'S WALL AFTER DARK: beside grass in a lamp's light the walls the lamps do not reach stood black. No
                // lamp more: the night's own light on them, stronger, the dark walls (brick, logs) more than the pale ones, and the baked shade of
                // eaves and trees half as deep. _NightTint.a = how much (1 = as it was)
                if (_NightVtx > 1.5 && _PSXNight > 0.01 && _NightTint.a > 1.0 && abs(Ngeo.y) < 0.35)
                {
                    float pale = saturate(dot(tex.rgb, float3(0.2126, 0.7152, 0.0722)) * 2.5);
                    ambIn *= lerp(1.0, lerp(_NightTint.a, 1.0 + (_NightTint.a - 1.0) * 0.3, pale), _PSXNight);
                    skyKeep = lerp(skyKeep, sqrt(saturate(skyKeep)), _PSXNight);
                }
                float3 sunAmb = ambIn * (skyKeep * PSXCarAmbientKeep(carVis, ambIn, sunIn, N)) + sunIn * sunVis;
                // (bridgeshade) shade keeps the lit surface's hue: scaled, not re-coloured
                sunAmb = PSXShadeKeepHue(sunAmb, ambIn * skyOwn + sunIn * sunOwn);
                // The shoulder is the old tone curve, on the LIGHT: with the
                // colour pass's one curve on (_PSXToneOn) the light goes
                // through unrolled and the curve acts on the radiance below.
                float3 over = max(sunAmb - WORLD_TOE, 0.0) * (_PSXSunModel * (1.0 - _PSXToneOn));
                sunAmb = sunAmb - over + WORLD_SPAN * (1.0 - exp(-over / WORLD_SPAN));
                // Every light this surface receives, times the hour's
                // exposure (exactly 1 with the tone off and at every hour
                // but a bright noon).
                float expo = PSXExposureGain();
                // The beam reads a dark road at a real road's reflectance at
                // night (PSXHeadlights.cginc, BEAM_ALBEDO_FLOOR) - off the dry
                // texel, so a wet road still darkens under it.
                // THE LIT CITY STREET (StreetLights.Field.cs): in Charlotte at
                // night the street lamps read a dark road at a real road's
                // reflectance, as the beam does - the owner's asphalt colour,
                // seen under a lamp the way his photographs see it - and a
                // facade takes the lit streets' bounce off the next tower.
                float cityNight = step(0.5, PSX_FIELD_W) * step(0.01, _PSXNight);
                // the street level here (the field's heads less a cobra-head): the
                // facades count their storeys from it - one fetch, night in the city only
            #ifndef PSX_FACADE
                float streetY = cityNight > 0.5 ? PSXFieldStreetY(i.wpos) : i.wpos.y;
            #endif
                float beamGain = PSXBeamAlbedoGain(tex.rgb, N);
                // ...and reads it GREY (the correction round). Under the lamps
                // a pavement's own tint showed: old concrete (sRGB sat 0.24)
                // lit to Ycode 70-110 read as sand, sat 0.22-0.52 at the
                // reference spots where the photographs' pavement is 0.06-0.21
                // (colour_stats citynight + roadhue). On an upward texel of low
                // chroma - asphalt, concrete, pavement; not grass or paint -
                // the lamps and the beam in the city see its luminance with
                // CITY_ROAD_KEEP of its tint. The light's colour (warm bulbs,
                // mercury vapour on some streets) stays; by day nothing changes.
                // (night v3, 2026-10-06: KEEP 0.15 -> 0.06, and the lamps' share
                // on a lit pavement x CITY_ROAD_LIFT - the refs' lit roads read
                // Ycode 90-141 at sat 0.06-0.21, ours 26-107 at 0.18-0.43. An
                // unlit road takes no lamp light, so it does not move.)
                float3 roadN = float3(1.0, 1.0, 1.0);
                float roadLift = 1.0;
                if (cityNight > 0.5)
                {
                    float lumR = dot(tex.rgb, float3(0.2126, 0.7152, 0.0722));
                    float3 toGrey = clamp(lumR / max(tex.rgb, 1e-4), 0.4, 2.5);
                    float3 sq = sqrt(max(tex.rgb, 0.0));
                    float mxS = max(sq.r, max(sq.g, sq.b));
                    float chromaS = (mxS - min(sq.r, min(sq.g, sq.b))) / max(mxS, 0.05);
                    float paved = saturate(N.y * 3.0 - 1.5) * (1.0 - smoothstep(0.30, 0.45, chromaS));
                    roadN = lerp(float3(1.0, 1.0, 1.0), toGrey, (1.0 - CITY_ROAD_KEEP) * paved);
                    roadLift = 1.0 + (CITY_ROAD_LIFT - 1.0) * paved;
                }
                float lampGain = lerp(1.0, beamGain, cityNight) * roadLift;
                // NIGHT 4 (StreetLights.Night4.cs): a lamp-lit surface reads at most _PSXNight4.z of
                // effective albedo - a pale pavement, plaza or face no brighter under the lamp than
                // the lit asphalt beside it (his frames: pavements 33-45 against our 166, faces dark)
                if (_PSXNight4.w > 0.5 && cityNight > 0.5)
                {
                    float effA = dot(tex.rgb, float3(0.2126, 0.7152, 0.0722)) * lampGain;
                    // (4b) the HEADLIGHTS too, on the ground: a pale pavement or plaza in a car's beam reads at
                    // most the same cap (about 1.3x the lit asphalt beside it, which the beam floor lifts to
                    // ~0.09), never the whole pale albedo - his side street reads 89-104 where ours read 200+
                    float effB = dot(tex.rgb, float3(0.2126, 0.7152, 0.0722)) * beamGain;
                    // (night5, PC67: that per-TEXEL cap flattened every texel over it to one value - the white
                    // lane paint, crosswalks and stop bars to the lit asphalt beside them, the paving joints,
                    // kerb edges and grain to nothing.) _PSXNight4.w 2 (StreetLights.N4PaintKeep): the cap
                    // limits the SURFACE's MEAN, not each texel - the material's own colour texture at its last
                    // mip (the whole tile's mean; a facade's own column; a prop atlas's own cell; the road
                    // base's asphalt and gutter, never its paint mask) - and the one factor it gives scales
                    // every texel alike: paint stays paint on the lit asphalt, a joint stays a joint on the
                    // darkened pale pavement. One fetch; every pixel of a surface reads the same texel.
                    if (_PSXNight4.w > 1.5)
                    {
                    #ifdef PSX_FACADE
                        float n4Lod = max(log2(max(_MainTex_TexelSize.z, 1.0) / FACADE_COLS), 0.0);
                        float2 n4UV = float2((floor(frac(uv.x) * FACADE_COLS) + 0.5) / FACADE_COLS, uv.y);
                        // (round 3, _PSXNight4.w 3) the COLUMN's own mean, measured once: night5's read at the texel's own
                        // height capped the window rows and the wall rows each to one level - the pattern flattened
                        float4 n4FM = PSXN4FacMean(floor(clamp(facCol, 0.0, 15.0)));
                        float3 n4FT = n4FM.rgb;
                        [branch] if (_PSXNight4.w < 2.5 || n4FM.w < 0.5) n4FT = tex2Dlod(_MainTex, float4(n4UV, 0.0, n4Lod)).rgb;
                        float3 n4M = PSXTexDecode(n4FT, _MainTexRaw) * _Color.rgb * i.facade.rgb;
                    #else
                        float n4Lod = 14.0;
                        float2 n4UV = uv;
                      #ifdef PSX_ATLAS
                        n4UV = i.atlas.xy + 0.5 * i.atlas.zw;
                        n4Lod = max(log2(max(max(_MainTex_TexelSize.z * i.atlas.z, _MainTex_TexelSize.w * i.atlas.w), 1.0)), 0.0);
                      #endif
                        // the measured mean when the material has one (most of the city's textures carry no mips,
                        // so the last mip IS the texel: the PC67 per-texel cap again); else the last mip
                        float3 n4M = _PSXN4Mean.rgb;
                        [branch] if (_PSXN4Mean.w < 0.5) n4M = tex2Dlod(_MainTex, float4(n4UV, 0.0, n4Lod)).rgb;   // (no fetch once measured)
                      #ifdef PSX_ATLAS
                        // (round 3, _PSXNight4.w 3) the CELL's own mean: the atlas's mipped copy at the cell's middle, at the
                        // mip where the cell is one texel (night5: the whole sheet's mean, or its middle texel)
                        // (fix round, 12-07) only on a face, never on the ground: the stop bars and the arrows are
                        // CitySignals' PSX_FURNITURE cells of pure paint, and their own mean capped them to the asphalt
                        // (Trade at Tryon's stop bar 172.7 -> 87.1, the PC67 failure). A texel looking up keeps the
                        // sheet's mean, as night5 had it; a sign, a cabinet or a pole's face takes its cell's
                        float n4Up = saturate(N.y * 3.0 - 1.5);
                        [branch] if (_PSXNight4.w > 2.5 && _PSXN4Mean.w > 1.5 && n4Up < 0.999)
                            n4M = lerp(PSX_N4_ATLAS(n4UV, floor(log2(max(PSX_N4_ATLAS_PX * i.atlas.z, 1.0)) + 0.5)), n4M, n4Up);
                      #endif
                        n4M = PSXTexDecode(n4M, _MainTexRaw);
                      #ifdef PSX_HD
                        [branch] if (_RoadBaseOn > 0.5)
                        {
                            n4M = _PSXN4MeanRB.rgb;
                            if (_PSXN4MeanRB.w < 0.5) n4M = PSX_RB_LOD(_RoadBaseTex, hdUV, 14.0).rgb;
                            if (asphOn > 0.5) n4M *= asph.meanK / max(_Color.rgb, 1e-3);   // (asphalt-1221)
                            if (rbGutter > 0.0)
                            {
                                float3 n4G = _PSXN4MeanG.rgb;
                                if (_PSXN4MeanG.w < 0.5) n4G = PSX_RB_LOD(_GutterTex, gUV, 14.0).rgb;
                                n4M = lerp(n4M, n4G, rbGutter);
                            }
                        }
                      #endif
                        n4M *= _Color.rgb;
                    #endif
                        float n4L = dot(n4M, float3(0.2126, 0.7152, 0.0722));
                        float n4BG = PSXBeamAlbedoGain(n4M, N);
                        effA = n4L * lerp(1.0, n4BG, cityNight) * roadLift;
                        effB = n4L * n4BG;
                    }
                    float n4CapA = min(1.0, _PSXNight4.z / max(effA, 1e-4)), n4CapB = min(1.0, _PSXNight4.z / max(effB, 1e-4));
                    // (LIGHTS, 12-21) WHAT LIES IN A ROAD IS NEVER CAPPED UNDER THE ASPHALT: the thin dark lines along the lanes
                    // of PC107 were the STREETCAR'S RAILS on West Trade and Elizabeth (CityRail.EmitEmbedded: dark iron on the
                    // structure atlas). A prop-atlas texel looking up is capped by the whole sheet's mean, pale concrete: iron as
                    // dark as the asphalt beside it (no line with NIGHT 4 off) went to a third of it. A texel over the asphalt's
                    // level is brought down to it and no lower, on a road and on what looks up off the atlas.
                    float n4Road = step(0.99, _Wet);
                  #ifdef PSX_ATLAS
                    n4Road = max(n4Road, saturate(N.y * 3.0 - 1.5));
                  #endif
                    [branch] if (n4Road > 0.0)
                    {
                        float n4T = dot(tex.rgb, float3(0.2126, 0.7152, 0.0722));
                        n4CapA = max(n4CapA, n4Road * min(1.0, N4_ROAD_FLOOR / max(n4T * lampGain, 1e-4)));
                        n4CapB = max(n4CapB, n4Road * min(1.0, N4_ROAD_FLOOR / max(n4T * beamGain, 1e-4)));
                    }
                    lampGain *= n4CapA;
                    beamGain *= lerp(1.0, n4CapB, saturate(N.y * 3.0 - 1.5));
                }
                // (snowcar2-1222, "snowroad") WHAT LIES ON THE ROAD TAKES THE LAMPS AT ITS OWN ALBEDO. Both gains were worked out
                // for the dark tarmac, to lift it to a real road's reflectance; the slush or snow painted over it below is 5 to
                // 15 times paler and took the same gain: a slushy street at night as bright as by day.
                #ifndef PSX_FACADE
                #ifdef PSX_HD
                PSXSnowTrack = PSXSnowTrackOf(_RoadLane, _RoadLane2, uv);
                #endif
                [branch] if (_PSXSnowRoad > 0.5 && _PSXNight > 0.01 && _Wet > 0.01 && _PSXRoadSnow + _PSXRoadSlush > 0.01)
                {
                    float cvS = PSXRoadSnowAt(_Wet, N, i.wpos), cvL = PSXRoadSlushAt(_Wet, N, i.wpos), cv = max(cvS, cvL);
                    float cvG = min(1.0, COVER_NIGHT / lerp(0.17, 0.50, cvS / max(cvS + cvL, 1e-3)));
                    beamGain = lerp(beamGain, cvG, cv); lampGain = lerp(lampGain, cvG, cv);
                }
                #endif
                // (pause-1223) the unlit light on concrete and on asphalt (ROAD_EVEN_* above). The surface's MEAN sets it, never the
                // texel: grain, cracks and joints keep their own contrast. Not the paint, the gutter pan, snow or slush, a face, or
                // anything by day, at dusk or outside the lit city: there the branch is not taken.
            #if !defined(PSX_FACADE) && !defined(PSX_ATLAS)
                [branch] if (_PSXRoadEven > 0.0 && cityNight > 0.5 && _PSXNight > 0.75 && _Wet > 0.99)
                {
                    float3 reM = _PSXN4Mean.rgb;
                    float reK = _PSXRoadEven * saturate((_PSXNight - 0.75) * 4.0) * saturate(N.y * 3.0 - 1.5);   // (NightDark.NightGate: at dusk, 0.75, the sky still lights the road)
                    [branch] if (_PSXN4Mean.w < 0.5) reM = tex2Dlod(_MainTex, float4(uv, 0.0, 14.0)).rgb;
                    reM = PSXTexDecode(reM, _MainTexRaw);
                  #ifdef PSX_HD
                    [branch] if (_RoadBaseOn > 0.5)
                    {
                        reM = _PSXN4MeanRB.rgb;
                        [branch] if (_PSXN4MeanRB.w < 0.5) reM = PSX_RB_LOD(_RoadBaseTex, hdUV, 14.0).rgb;
                        if (asphOn > 0.5) reM *= asph.meanK / max(_Color.rgb, 1e-3);
                        reK *= (1.0 - rbPaint) * (1.0 - rbGutter);
                    }
                  #endif
                    [branch] if (_PSXRoadSnow + _PSXRoadSlush > 0.01) reK *= 1.0 - PSXRoadCoverAt(N, i.wpos);
                    float reL = max(dot(reM * _Color.rgb, float3(0.2126, 0.7152, 0.0722)), 0.01);
                    sunAmb *= lerp(float3(1.0, 1.0, 1.0), pow(ROAD_EVEN_REF / reL, ROAD_EVEN_POW) * lerp(float3(1.0, 1.0, 1.0), roadN, ROAD_EVEN_GREY), reK);
                }
            #endif
                // (leafbeam-1223) the beams' and the lamps' light on a leaf's own colour, no lift; added to lit below
                float3 leafC = float3(0.0, 0.0, 0.0);
                if (lbOn)
                {
                    // the clump's own shade: patches of leaves behind leaves, deeper toward the stem and at a plant's foot
                    float2 lbQ = float2(i.wpos.x + i.wpos.z * 0.73, i.wpos.y * 1.3 + i.wpos.z * 0.31);
                    float lbSh = lerp(0.45, 1.15, PSXFF2Noise(lbQ / 0.45) * 0.6 + PSXFF2Noise(lbQ / 0.16 + 3.1) * 0.4);
                #ifdef PSX_LODFADE
                    if (i.crownF.w > 0.0)
                    {
                        float lbR = length(i.wpos.xz - i.crownF.xz) / max((_PSXCrownBox.y > 0.0 ? _PSXCrownBox.y : LEAF_RX) * i.crownF.w, 0.05);
                        lbSh *= lerp(0.60, 1.0, smoothstep(0.10, 0.75, lbR)) * lerp(0.70, 1.0, smoothstep(0.0, 0.45, (i.wpos.y - i.crownF.y) / i.crownF.w));
                    }
                #endif
                    // how the leaf faces: a share of the light whichever way (a clump's leaves turn every way), the rest by its slant to
                    // the lamps' line, the eye's own (its normal is turned to the eye, so never less than edge on)
                    float lbFace = lerp(_PSXLeafBeam.w, 1.0, saturate(dot(N, V)));
                    leafC = lbC * (headD * lbFace + lampD) * (lerp(1.0, lbSh, _PSXLeafBeam2.z) * lbW * expo);
                    beamGain *= 1.0 - lbW; lampGain *= 1.0 - lbW;
                }
                // (leafground-1224, GroundBeam.cs) FALL'S LITTER IN A LAMP'S LIGHT. The fall floor wears a copper tint measured on the
                // owner's daylight pictures (red over blue x4), and a halogen lamp puts another x3 on it: by night the bank was the most
                // colourful thing beside the yellow line. A lamp's light finds a calmer red (the leaves' rule, above): only on what the
                // tint has made redder than any leaf litter is (red over green past 1.7; straw, soil, turf and moss lie under it), only
                // in the light of beams and street lamps. x > 0.5 = the row is on, w = the share of the colour that stays.
                else if (_GroundTri > 0.0 && _PSXGroundBeam.x > 0.5)
                {
                    float grK = smoothstep(1.7, 3.0, tex.r / max(tex.g, 1e-3)) * saturate(_PSXHeadNight) * (1.0 - _PSXGroundBeam.w);
                    leafC = (dot(tex.rgb, FOL_LW) - tex.rgb) * (headD * beamGain + lampD * lampGain) * (grK * expo);
                }
                float3 light = (sunAmb + (headD * beamGain + lampD * lampGain) * roadN) * expo;
                // (night-r1 12-07, retroreflect; PSXHeadlights.cginc PSXHeadRetro) the paint and the signs' sheeting
                // send the own car's low beam back to the eye: the road base's paint mask (the HD road, PC), and a
                // guide sign's face (its atlas over the metal strip). The dry texel's colour; added to lit below.
                float3 retroC = float3(0.0, 0.0, 0.0);
                {
                    float retroM = 0.0, retroK = RETRO_PAINT;
                    bool retroRB = false;
                #ifdef PSX_HD
                    retroRB = _RoadBaseOn > 0.5;
                    retroM = rbPaint;
                #endif
                    // a road (_Wet 1: a road's, a pavement's is less) drawn without the HD base: its lane paint is
                    // the texture's own white and yellow texels (CityMeshes.Marks cuts every mark from them) -
                    // bright and grey, or the paint's yellow (green 0.5-0.8 of red, next to no blue); asphalt,
                    // concrete (under 0.5) and fallen leaves (green under half the red) are none
                    if (!retroRB && _Wet > 0.99 && PSX_R1_RETRO)
                    {
                        float3 tp = tex.rgb;
                        float lumP = dot(tp, float3(0.2126, 0.7152, 0.0722));
                        float mxP = max(tp.r, max(tp.g, tp.b));
                        float chP = (mxP - min(tp.r, min(tp.g, tp.b))) / max(mxP, 1e-3);
                        float grP = tp.g / max(tp.r, 1e-3);
                        float whiteP = smoothstep(0.50, 0.58, lumP) * (1.0 - smoothstep(0.12, 0.25, chP));
                        float yellowP = smoothstep(0.28, 0.38, tp.r) * step(0.5, grP) * step(grP, 0.8) * smoothstep(0.6, 0.8, chP);
                        retroM = max(whiteP, yellowP);
                    }
                    if (_NightVtx > 0.5 && _NightVtx < 1.5) { retroM = step(RETRO_GUIDE_V, frac(uv.y)); retroK = 1.0; }
                    // (snow or slush over a line hides its beads: PSXWet.cginc's cover, 0 on a sign)
                    [branch] if (PSX_R1_RETRO && _PSXRetroOwn.z > 0.5 && retroM > 0.001)
                        retroC = tex.rgb * (retroM * retroK * expo * (1.0 - PSXRoadCoverAt(N, i.wpos))) * PSXHeadRetro(i.wpos, N, V);
                }
            #ifdef PSX_FACADE
                light += _PSXCityBounce.rgb * ((1.0 - 0.6 * saturate(N.y)) * _PSXNight * expo
                       * lerp(BOUNCE_HIGH, 1.0, exp2(-max(facYN, 0.0) * WIN_STOREY_M / BOUNCE_FALL_M)));
                // (the skyline pass) and by day the sunlit city's (0 at dusk and night)
                light += FacDayBounce(N) * expo;
            #endif

                // THE WET ROAD, one: how wet THIS pixel is - only if it looks
                // up, more in the puddles - and the darker albedo of wet
                // tarmac. w <= wetMat, so wherever w is set, specOn was 1.
                float w = PSXWetAmount(wetMat, N, i.wpos, eyeDist);
                if (w > 0.0) tex.rgb *= 1.0 - WET_DARKEN * w * lerp(DAMP_DARKER, 1.0, PSXWetFilm());
            #ifdef PSX_HD
                if (asphOn > 0.5) tex.rgb *= lerp(PSXAsphWet(w, asph.pale), 1.0, rbPaint);   // (asphalt-1221) a paler road is not a paler wet road
            #endif
                w *= PSXWetGloss(i.wpos);
                // SNOW AND SLUSH ON THE ROAD (weather layers): an untreated
                // road under snow, a treated one under churned slush, in the
                // same patches the tyres read (RoadSurface.cs), TEXTURED from
                // the owner's pack (PSXRoadCoverAlbedo). Both MATTE:
                // PSXWetAmount already took the water out from under them.
                tex.rgb = PSXRoadCoverAlbedo(tex.rgb, _Wet, N, i.wpos, dWx, dWy);

                // THE SWASH (the SWASH_* #defines). A uniform branch: only a
                // beach's sand ever takes it.
                UNITY_BRANCH
                if (_Shore > 1.5)
                {
                    // THE SURF ON THE SAND (PSXSurf.cginc): each wave the strip brings in runs up as a thin sheet,
                    // drains, and leaves the sand a mirror that dulls in seconds; above it the band the tide left damp.
                    float upM = (i.wpos.y - _ShoreY) / SURF_SAND, al = i.wpos.x;
                    float reach, waveN, waveA;
                    float2 run = SurfSwash(max(upM, 0.0), al, _Time.y, reach, waveN, waveA);
                    // (the bed under the sea is only sand; the wet sand's mirror goes over into the water's own within the 3 m the
                    // water takes to thicken - cut off at 0.6 m it drew a second, hard shoreline)
                    float shown = upM > -0.6 ? 1.0 : 0.0, mirror = smoothstep(-3.4, -0.2, upM);
                    float pxM = (abs(dWx.y) + abs(dWy.y)) / SURF_SAND;       // metres of sand a pixel covers, across the edge
                    float over = saturate((run.x - upM) / max(pxM, 0.05) + 0.5);
                    float film = upM < 0.0 ? 1.0 : run.y;                    // (under the sea: always wet, never pulsing with the waves)
                    float tide = 17.0 + 3.0 * sin(al * 0.05) + 2.0 * PSXLitNoise(i.wpos.xz * 0.35);
                    float damp = 1.0 - smoothstep(tide - 5.0, tide + 1.0, upM);
                    // (water5-1223) not one even grey: the sand lies in long shallow ripples along the beach, their hollows hold the water
                    float hollow = SurfNoise(float2(al * 0.12, upM * 0.42)) * 0.6 + SurfNoise(float2(al * 0.47 + 7.0, upM * 1.6)) * 0.4;
                    hollow = clamp((hollow - 0.5) * 3.0, -1.0, 1.0) * smoothstep(0.0, 1.5, upM);
                    film *= 1.0 + 0.17 * min(hollow, 0.4) - 0.07 * smoothstep(0.0, 1.5, upM); damp *= 1.0 + 0.16 * hollow;
                    tex.rgb *= 1.0 - max(SURF_WET_DARK * film, SURF_DAMP_DARK * damp);
                    // its foam: the thread along the edge, what it leaves at the wave's reach, the torn net behind it
                    float swFoam = SurfSandFoam(run.x - upM, reach - upM, float2(al, upM), waveN, waveA, 0.36, SURF_T, pxM) * shown;
                    UNITY_BRANCH if (upM > 0.0 && upM < run.x - 0.6) swFoam = max(swFoam, SurfOldLines(upM, run.x, al, waveN, pxM));
                    tex.rgb = lerp(tex.rgb, SWASH_FOAM * lerp(0.80, 1.0, swFoam), swFoam);
                    float sw = max(over * 0.95, film * 0.85 + damp * 0.12) * mirror * saturate(N.y * 2.0) * (1.0 - 0.8 * swFoam) * (0.88 + 0.12 * hollow);
                    w = max(w, sw);
                }
                else UNITY_BRANCH if (_Shore > 0.5)
                {
                    float h = i.wpos.y - _ShoreY;
                    float peak, waveN, waveA, calm = ShoreCalm(i.wpos.xz);
                    float front = SwashFront(i.wpos.xz, calm, peak, waveN, waveA);
                    // (water4-1223) heights into metres along the sand, by the ground's own slope: a line as thin on the flat as on the steep
                    float perM = 1.0 / max(length(N.xz) / max(N.y, 0.2), 0.02);
                    float pxM = (abs(dWx.y) + abs(dWy.y)) * perM;
                    float sheet = saturate((front - h) * perM / max(pxM, 0.05) + 0.5);
                    float damp = 1.0 - smoothstep(front, SWASH_BASE + SWASH_DAMP, h);
                    float sw = max(sheet * SWASH_SHEET, damp * SWASH_DAMP_W) * saturate(N.y * 2.0);
                    tex.rgb *= 1.0 - SWASH_DARKEN * max(sheet, damp);
                    w = max(w, sw);
                    // The foam: the same thread, reach and net as on the new shore (it was dithered on 17 cm squares: a crackled band)
                    float swFoam = SurfSandFoam((front - h) * perM, (peak - h) * perM, i.wpos.xz, waveN, waveA, 0.4, SWASH_T, pxM) * step(SWASH_BASE + 0.03, front) * step(0.0, h) * (1.0 - calm);
                    tex.rgb = lerp(tex.rgb, SWASH_FOAM * lerp(0.80, 1.0, swFoam), swFoam);
                    w *= 1.0 - 0.8 * swFoam;
                }

                float3 lit = tex.rgb * lerp(light, float3(1,1,1), _Emission);
                // (weatherlayers-1223) wet ground, seen flat along it, shows some of the sky
                if (gWet > 0.0) lit += _PSXSkyAmbient.rgb * (gWet * 0.20 * pow(1.0 - saturate(dot(N, V)), 5.0) * skyKeep * expo);
                // (retroreflect) the beam returned off the paint and the sheeting; water over a line drowns its beads
                lit += retroC * (1.0 - RETRO_WET_LOSS * saturate(w));
                lit += leafC;   // (leafbeam-1223)
            #ifdef PSX_HD
                {
                    // the sun's highlight on the PBR set: GGX, Smith-Schlick,
                    // Schlick's Fresnel off a dielectric's 4% - the gloss of wet
                    // rock, worn asphalt, varnished timber the vertex light
                    // never had. Shadowed as the sun is.
                    float3 Hh = normalize(Ld + V);
                    float nh = saturate(dot(N, Hh)), nv = max(dot(N, V), 1e-3), vh = saturate(dot(V, Hh));
                    float a = max(hdRough * hdRough, 0.02), a2 = a * a;
                    float dd = nh * nh * (a2 - 1.0) + 1.0;
                    float D = a2 / (3.14159 * dd * dd);
                    float kk = a * 0.5;
                    float Vis = 0.25 / ((hdNdl * (1.0 - kk) + kk) * (nv * (1.0 - kk) + kk));
                    float F = 0.04 + 0.96 * pow(1.0 - vh, 5.0);
                    lit += sunIn * sunVis * (D * Vis * F) * expo;
                }
            #endif
            #ifdef PSX_FACADE
                // (night-r1, lampglints) the glints this pixel shows, for the emitter mask below
                #ifdef CLT_FINISH
                    float streetPane = 0.0;
                #endif
                float3 facGlint = float3(0.0, 0.0, 0.0);
                // THE FACADE'S MATERIALS (the header above FacadeEnv).
                {
                    float lumT = dot(texF.rgb, float3(0.2126, 0.7152, 0.0722));
                    float mxT = max(texF.r, max(texF.g, texF.b));
                    float chromaT = (mxT - min(texF.r, min(texF.g, texF.b))) / max(mxT, 0.08);
                    float curtain = step(facCol, 2.5);      // 0 silver grid, 1 blue, 2 teal
                    float silver = step(facCol, 0.5);
                    // panes: on the silver grid everything darker than its
                    // white frames; on blue and teal nearly all of it
                    float paneCW = 1.0 - smoothstep(lerp(0.14, 0.16, silver), lerp(0.30, 0.42, silver), lumT) * lerp(0.85, 1.0, silver);
                    float paneM = (1.0 - smoothstep(0.045, 0.11, lumT)) * (1.0 - smoothstep(0.20, 0.45, chromaT));
                    float glass = lerp(paneM, paneCW, curtain);
                  #ifdef PSX_HD
                    // ROUND 3: an HD column says where its glass is (the mask's B),
                    // instead of guessing it from the colour
                    glass = lerp(glass, facGlassHD, facArr);
                  #endif
                    // BUILDING PASS: near, a punched window is glass where its mask
                    // says (a pale curtain behind the pane still mirrors the sky)
                    glass = max(glass, facWinMask * FAC_WIN_MASK_GLASS);
                    float metal = (1.0 - glass) * curtain;
                    glass *= 1.0 - 0.7 * facMetal;
                    metal = lerp(metal, 1.0 - glass, facMetal);
                    // THE TOWER-SCALE STRUCTURE: its solid parts are metal or
                    // stone whatever the texel was, the lobby's glass glass
                    glass = lerp(glass, 1.0, fstGlassW) * (1.0 - max(fstMetalW, fstStoneW));
                    metal = lerp(lerp(metal, 1.0, fstMetalW), 0.0, fstStoneW) * (1.0 - fstGlassW);
                    // ...and each pane its own tilt: its own piece of the sky
                    float3 Nm = N;
                  #ifdef PSX_HD
                    // (street5 12-25) a pane is flat: at its rim the HD normal still leans with the frame's edge (60 degrees), and the sky in
                    // that one texel was a jagged white line round every pane. The punched columns alone; the curtain walls as they were
                    if (facArr > 0.5 && facCol > 2.5) Nm = Ngeo;
                  #endif
                    float3 Np = Nm;
                    {
                        float3 tw = float3(Nm.z, 0.0, -Nm.x);
                        float tl = dot(tw, tw);
                        tw = tl > 1e-6 ? tw * rsqrt(tl) : float3(1, 0, 0);
                        Np = normalize(Nm + (tw * paneTilt.x + float3(0, paneTilt.y, 0)) * glass);
                    }

                    float ndv = saturate(dot(Nm, V));
                    float fres = pow(1.0 - ndv, 5.0);
                    float3 Rf = reflect(-V, Np);
                    float3 env = FacadeEnv(Rf, PSXAdaptGain(), max(facYF, 0.0) * WIN_STOREY_M) * lerp(1.0, facAO, FST_AO_ENV);
                    // the lit city mirrored, in the GLASS only: a white frame
                    // or a crown's concrete is no mirror (the first cut lit
                    // every white mullion and the open frame's crown grey)
                    float cityN = cityNight * _PSXNight * (1.0 - saturate(_PSXPaintWorld.x));
                    float3 envN = cityN > 0.001 ? FacadeNightCity(Rf, eyeDist) * (cityN * PSXAdaptGain()) : float3(0, 0, 0);
                    float3 L = normalize(_PSXLightDir.xyz);
                    float ndh = saturate(dot(Np, normalize(L + V)));
                    // the sun as it lands here: shadowed, exposed, on the lit side only
                    float3 sunE = _PSXLightColor.rgb * (PSXShowerSunK(i.wpos.xz) * sunVis * PSXExposureGain() * step(0.0, dot(N, L)) * _PSXSunModel);

                    // (the skyline pass) a curtain wall's coated glass by day
                    float facDay = FacDay();
                    float F = lerp(FAC_WIN_F0, lerp(FAC_GLASS_F0, FAC_GLASS_F0_DAY, facDay), curtain);
                    F += (1.0 - F) * fres;
                    F = saturate(F * paneF);
                    float3 hue = saturate(tex.rgb / max(max(tex.r, max(tex.g, tex.b)), 0.02));
                    float3 glassCol = lit * (FAC_GLASS_DIFF * (1.0 - F))
                                    + (env + envN) * lerp(float3(1, 1, 1), hue, lerp(FAC_GLASS_TINT, FAC_GLASS_TINT_DAY, facDay)) * (F * clamp(0.5 + FAC_PANE_PATTERN * lumT, 0.6, 1.4))
                                    + sunE * (pow(ndh, FAC_GLINT_POW) * FAC_GLINT * F);
                    // each pane its own glass, and a few blinds down: the room's light, matte, behind the reflection
                    glassCol *= paneTint;
                  #ifdef UPTOWN_WALL
                    [branch] if (tower > 0.5)
                    {
                        // Residue below the head & at lower seals. Everything stays in bay space.
                        // Fade the fine variation with screen footprint to avoid distant sparkle.
                        float nearK = saturate(1.5 - 4.0 * max(sFw,bXw));
                        float2 cell = frac(float2(bX,sF));
                        float edgeU = min(cell.x,1.0-cell.x);
                        float seam = (1.0-smoothstep(0.025,0.16,edgeU)) * (0.2+0.8*ph1);
                        float drip = 1.0-smoothstep(0.01,0.135,abs(cell.x-0.13-0.74*ph2));
                        float wash = saturate(0.54*seam + 0.60*drip*cell.y*cell.y +
                            0.7*(1.0-smoothstep(0.03,0.28,cell.y)));
                        float unit = PSXLitHash(floor(paneC/float2(3,1))+float2(13.0*tower,facKey*17.0));
                        float film = 0.11 + nearK * (0.18*wash + 0.14*(ph2-0.5) + 0.19*(unit-0.5));
                        float3 dusty = min(lit * float3(1.10,1.03,0.93),glassCol*0.62);
                        glassCol = lerp(glassCol,dusty,saturate(film));
                    }
                    [branch] if (district > 0.5 && glass > 0.02)
                    {
                        float dayK = FacDay();
                        // (the pane's own tilt only: with the wall's relief in it the mirrored windows were frayed at every edge)
                        float3 ray = reflect(-V,normalize(Ngeo+0.14*(Np-N)));
                        float h = max(facYF,0.0)*WIN_STOREY_M;
                        // (a plain window mirrors a third of what coated glass does; column 3's mask takes a window air conditioner for glass: none there)
                        float share = lerp(saturate(0.30+1.4*fres),1.0,curtain)*step(0.5,abs(facCol-3.0))*(1.0-streetGlass);
                        if(_UptownBoxes > 0.5 && eyeDist<CLT_MIRROR_M && share>0.01) glassCol=CltMirror(glassCol,hostID,i.wpos.xz,h,ray,eyeDist,dayK,
                            saturate(_PSXWinOccupancy.x/WIN_OCC_NIGHT), share);
                        // (today's art has its own blinds and curtains)
                        [branch] if(wallSlice > 0.5 && upNear > 0.0) glassCol = lerp(glassCol,CltPane(glassCol,hostID,float2(bX,sF),float2(bXw,sFw),h,dayK,facKey),upNear);
                    }
                  #endif
                    glassCol = lerp(glassCol, glassCol * 0.45 + light * (FST_BLIND_LIN * (1.0 - F)), blind);
                    float3 alb = saturate(tex.rgb * 1.5);
                    float3 metalCol = lit * (1.0 - FAC_METAL_REFL) + env * alb * FAC_METAL_REFL
                                    + sunE * alb * (pow(ndh, FAC_METAL_POW) * FAC_METAL_SPEC);
                    // (night-r1, lampglints) each street lamp's glint - sharper than the wet road's (glass is a mirror),
                    // each pane at its own tilt (Np, as the sky in it) - in the glass by its Fresnel, in the metal by
                    // its colour, exposed as the lamps' light is. Walked only where there is glass or metal (stone,
                    // brick and render take none: most of a punched facade); the diffuse walk above is untouched.
                    [branch] if (glintOn > 0.5 && glass + metal > 0.02)
                    {
                        _PSXSpecBend = Np - N;
                        float3 gl = PSXLampGlints(i.wpos, N, V, _PSXLampGlints.y) * expo;
                        _PSXSpecBend = float3(0.0, 0.0, 0.0);
                        float3 gG = gl * (_PSXLampGlints.z * F) * paneTint;
                        float3 gM = gl * alb * _PSXLampGlints.w;
                        glassCol += gG;
                        metalCol += gM;
                        facGlint = lerp(lerp(float3(0, 0, 0), gM, metal), gG, glass);
                    }
                    #ifdef CLT_FINISH
                        streetPane = glass;
                    #endif
                    lit = lerp(lerp(lit, metalCol, metal), glassCol, glass);
                  #ifdef UPTOWN_WALL
                    [branch] if (district > 0.5)
                    {
                        float finish = CltHash(float2(hostID,0.313));
                        float3 stoneTint = lerp(float3(1.06,1.02,0.95),float3(0.89,0.97,1.10),finish);
                        if(tower==6.0) stoneTint = float3(1.31,0.93,0.82);
                        if(tower==1.0 || tower==4.0) stoneTint = float3(1.24,1.19,1.08);
                        float nearK = 1.0-smoothstep(0.09,0.38,max(sFw,bXw));
                        float weather = CltHash(floor(float2(bX,sF*0.26))+hostID);
                        float reveal = (1.0-smoothstep(0.0,0.18,frac(sF))) * nearK;
                        float patch = (weather-0.5)*0.23*nearK - reveal*0.19;
                        float warm = 1.0-smoothstep(0.3,6.0,sF);
                        float skyK = saturate(0.61+Ngeo.x*0.33-Ngeo.z*0.19);
                        float3 faceLit = lit*stoneTint*(1.07+patch) + tex.rgb*skyK*0.095*FacDay();
                        lit=lerp(faceLit,lit,glass);
                        float3 amb = lerp(float3(0.0045,0.0050,0.0060),float3(0.016,0.010,0.006),warm);
                        lit+=amb*(0.32+skyK)*(0.4+lumT)*_PSXNight;
                        // Illuminated security desks, ceiling strips and side returns in lobby glazing.
                        float suite = CltHash(float2(floor(bX/3.0),hostID+facKey));
                        float bottom = 1.0-smoothstep(0.94,1.18,sF);
                        float mask = max(fstGlassW,glass*bottom)*(1.0-facCrown)*(1.0-facHome*0.83);
                        float2 xy = frac(float2(bX,sF));
                        float mull = smoothstep(0.018,0.06+bXw,min(xy.x,1.0-xy.x));
                        float strip = 1.0-smoothstep(0.015,0.047+sFw,abs(xy.y-0.77));
                        float inside = (0.07+strip*0.41+0.08*smoothstep(0.6,0.8,xy.y))*mull;
                        float3 foyer = lerp(CLT_WARM,FAC_WIN_TUBE,step(0.73,suite));
                        float openK = lerp(0.10,1.0,step(0.35,suite));
                        lit += mask*foyer*inside*openK*nearK*lerp(0.03,1.0,_PSXNight);   // (by day the lamps' line was an orange smear across the pane)
                    }
                    else if (_UptownOn > 0.5 && i.fac.z < -8000.0 && facMetal < 0.5)
                    {
                        // a stone rib or belt in the same light as the wall it stands on (it carries no row, so no district of its own)
                        lit = lit*1.07 + tex.rgb*saturate(0.61+Ngeo.x*0.33-Ngeo.z*0.19)*0.095*FacDay();
                    }
                    [branch] if (doorGlass.x > 0.01)
                    {
                        // the street in a lobby door's dark glass, and a hint of the lit lobby behind it
                        float3 dv = reflect(-V,Ngeo);
                        lit += doorGlass.x*(FacadeEnv(dv,PSXAdaptGain(),1.5)*(0.07+0.60*pow(1.0-saturate(dot(Ngeo,V)),5.0))
                             + CLT_WARM*(0.15+1.0*doorGlass.y*doorGlass.y)*lerp(0.020,0.032,_PSXNight));
                    }
                  #endif
                }
                // THE NIGHT SILHOUETTE (FAR_WALL_KEEP, NIGHT_WALL_KEEP): the
                // walls up a tower and far off, not the windows
                float wallKeep = min(lerp(1.0, NIGHT_WALL_KEEP, smoothstep(NIGHT_WALL_FROM, NIGHT_WALL_FULL, facYN)),
                                     lerp(1.0, FAR_WALL_KEEP, smoothstep(FAR_DARK_NEAR, FAR_DARK_FAR, eyeDist)));
              #ifdef UPTOWN_WALL
                // (a base's share of that light; a pier's sides and the underside of a head less than the faces on Tryon and its cross streets,
                // or a row of piers seen along the street was one flat band. A far one still fades as its wall does.)
                wallKeep *= lerp(1.0, (_UptownBaseK > 0.05 ? _UptownBaseK : CLT_BASE_K)*(0.62+0.38*abs(dot(Ngeo,float3(-0.645,0.0,0.764)))+0.30*saturate(Ngeo.y)), footPart);
              #endif
                #ifdef CLT_FINISH
                    // The existing falloff can discard 84% of the wall, including its sky reflection.
                    // Preserve the distance rolloff, but retain a directional sky and pavement return.
                    float streetK = cltOn * (1.0 - facCrown) * (1.0 - facPlant);
                    float blueNight = _PSXCharlotteAir.x;
                    // (uptown4 12-29) LIGHT THAT NO LAMP GIVES belongs to the night air (LAB "UPTOWN NIGHT AIR"). Without it a wall takes what
                    // reaches it, as the road before it does: Uptown's walls stood evenly lit over a black street (pictures u4 p1).
                    float airFill = UPT_FILL;
                    wallKeep = lerp(wallKeep, max(wallKeep, 0.38 - blueNight*facCurt*0.14), streetK*airFill);
                #endif
                lit *= lerp(1.0, wallKeep, _PSXNight);
                #ifdef CLT_FINISH
                    // Allow a small blue return on otherwise unlit crown cladding too.
                    lit += float3(0.004,0.005,0.008) * (cltOn * facCrown * _PSXNight * airFill);
                    [branch] if (streetK > 0.5)
                    {
                        float fpStreet = max(sFw, bXw);
                        float frameK = (1.0-facC7)*(1.0-facMetal)*(1.0-smoothstep(0.055,0.29,fpStreet));
                        float facing = saturate(abs(Ngeo.y)*5.0);
                        // Contact shade along the base of vertical masonry and below the existing reveal.
                        float toe = 1.0-smoothstep(-0.07,0.22,facYN);
                        float housing = (1.0-facCurt)*(1.0-streetPane)*frameK;
                        float overhang = 1.0-smoothstep(0.0,0.085,abs(i.fac.z - facYF));
                        float topK = overhang * step(0.55,i.fac.z) * step(i.fac.z,127.0);
                        lit *= 1.0 - (1.0-facing)*(0.30*toe+0.22*topK)*housing;
                        lit *= 1.0 - frameK*facReveal*0.23;
                        if (_PSXNight * airFill > 0.001)
                        {
                            float3 returnLight = CltNightWall(tex.rgb, Ngeo, streetPane, facCurt, facAO,
                                facYN, ph1, eyeDist, fpStreet, _PSXWetness);
                            returnLight *= lerp(float3(1.0,1.0,1.0),float3(0.25,0.31,0.46),blueNight*lerp(0.34,1.0,facCurt));
                            lit += returnLight * _PSXNight * airFill * (1.0-facing) * (1.0-0.56*facMetal) * lerp(0.80,0.56,facCurt);
                        }
                    }
                #endif
              #ifdef UPTOWN_WALL
                // A low reflected sky and street fill, gated to the nine shafts. Preserve shading,
                // floodlights, the black floor outside these materials, exposure and fog.
                [branch] if (towerAt > 0.5 && _PSXNight > 0.001)
                {
                    float foot = 1.0 - smoothstep(1.5,11.5,facYF);
                    float3 bounce = lerp(float3(0.0036,0.0036,0.0040),float3(0.0076,0.0057,0.0041),foot);
                    float val = saturate(dot(tex.rgb,float3(0.62,1.55,0.31)));
                    float shadeU = 0.68 + 0.32*saturate(0.5+0.38*N.x-0.31*N.z);
                    lit += bounce * ((0.39+val) * shadeU * lerp(1.0,facAO,0.55) *
                        _PSXNight * (1.0-facCrown));
                }
                #ifdef CLT_FINISH
                [branch] if (cltOn > 0.5)
                {
                    if (i.fac.z < -9000.0)
                        lit = CltReveal(lit,Ngeo,V,i.fac,i.facade.rgb,FacDay());
                    else if (hostID > 0.5 && topS > 14.0 && facMetal < 0.5 && facC7 < 0.5 && abs(Ngeo.y)<0.12)
                        lit = CltEnvelope(lit,Ngeo,V,hostID,towerID,facCol,float2(bX,sF),float2(bXw,sFw),
                                          float2(aM,eM),mW,topS,streetPane,FacDay());
                }
                #endif
              #endif
            #endif
                // The haze is brighter toward the sun (zero extra with no
                // _PSXFogSun set, which is every interior and every night).
                // THE FOG IS THE SKY'S COLOUR (C3): never exposed, and rolled
                // off exactly as the sky's horizon band is (PSXFogTone, the
                // shoulder per channel) - the band is the same paint, so a
                // hill fading into the haze still meets the sky with no seam.
                // THE ONE CURVE (PSXTone.cginc) goes on the LIT radiance,
                // before the fog (and before the lit windows, which are light
                // sources).
                float adapt = PSXAdaptGain();
                float3 fogCol = PSXFogTone(PSXFogTowardSun(_PSXFogColor.rgb * i.ring, V));
                float3 col = lerp(PSXTone(lit), fogCol, i.fog);
                // (foliage-look) A LITTLE AIR on the far crowns only: a tenth of the sky's own colour at 5 km (no haze band:
                // it starts where the cards end and never whitens a ridge)
                if (folK > 0.0 && _PSXFolTune.w > 0.0)
                {
                    float aK = folK * (1.0 - exp(-max(eyeDist - 1800.0, 0.0) * _PSXFolTune.w)) * saturate((1.0 - _PSXNight) * 8.0);
                    col = lerp(col, PSXFogTone(_PSXFogColor.rgb * i.ring), min(aK, 0.35) * (1.0 - i.fog));
                }
                // THE BLUE DISTANCE v2 (_PSXAerial; off unless LookChoices.AerialDepth)
                if (_PSXAerial.w > 0.5)
                {
                    float aF = min(1.0 - exp(-max(eyeDist - _PSXAerial.x, 0.0) * _PSXAerial.y), _PSXAerial.z);
                    col = lerp(col, PSXFogTone(PSXFogTowardSun(_PSXAerialCol.rgb * i.ring, V)), aF);
                }
                // The emitter mask (PSXTone.cginc): a lit surface is no light
                // source. Its streaks on a wet road are (below), and so are
                // its lit windows and an emissive sign at night.
                float emit = 0.0;
              #if defined(CLT_AIR) && !defined(PSX_FACADE)
                // Beyond the streamed terrain, the canopy and roads see the
                // same blue scatter as the bases of the skyline buildings.
                if (_SkyFarLand > 1.5 && _PSXCharlotteAir.x>0.001)
                {
                    float farAir4 = 1.0-exp2(-max(eyeDist-320.0,0.0)*0.00028);
                    float3 cityNight4=col*float3(0.40,0.48,0.61);
                    cityNight4=lerp(cityNight4,float3(0.008,0.012,0.027),farAir4*0.89);
                    col=lerp(col,cityNight4,_PSXCharlotteAir.x);
                }
              #endif

                #ifdef CLT_FINISH
                [branch] if (_PSXCharlotteAir.x>0.001 && cltOn>0.5)
                {
                    float riseK = smoothstep(1.3,4.5,sF)*step(0.5,hostID);
                    float ambientK = max(riseK,smoothstep(110.0,440.0,eyeDist));
                    float nightK = ambientK*_PSXCharlotteAir.x;
                    // A grazing band of light on curtain glass follows the
                    // reflected horizon. Downward and inland faces stay dark.
                    float3 rr4 = reflect(-V,Ngeo);
                    float az4 = saturate(0.44+0.48*dot(rr4.xz,float2(-0.82,0.57)));
                    float band4 = exp2(-abs(rr4.y+0.027+rr4.z*0.06)*18.0);
                    float grazing4 = 1.0-saturate(dot(Ngeo,V));
                    float3 blue4 = float3(0.008,0.016,0.029)*(0.17+0.83*az4);
                    float3 return4 = blue4*(0.12+0.86*band4+0.23*grazing4)*facCurt*streetPane;
                    float trim4 = (i.fac.z < -9000.0) ? saturate(0.29+5.0*i.fac.w) : 0.0;
                    float keep4 = lerp(0.175+0.14*az4,0.90,max(trim4,facCrown));
                    col=lerp(col,col*keep4+return4,nightK*(1.0-i.fog));
                }
                #endif

                // THE WET ROAD, two: the mirror. Water reflects what the car
                // paint reflects - the hour's own sky, through the same lookup
                // - weighted by Schlick, so the road is dark tarmac under the
                // car and a sheet of sky toward the horizon; what it reflects
                // it does not let through. The lamps' and beams' streaks ride
                // on top of it. Then the fog, as always.
                //
                // It REPLACES col rather than editing lit on purpose: with lit
                // reassigned in a branch, the compiler can no longer fold the
                // dry path's texture x light into the fog lerp (measured with
                // fxc: a mul + add instead of today's mad, a last-bit change
                // on every dry pixel). This way the dry path is today's
                // instruction sequence exactly, and only a wet pixel pays for
                // the second fog lerp.
                if (w > 0.0)
                {
                    // (RAIN 2: the sky in the water bends with the rings)
                    float3 Nw = N;
                    if (_PSXRain2.x > 0.5) Nw = PSXRain2Normal(N);
                    float3 R = reflect(-V, Nw);
                    float fres = PSXWetFresnelAt(N, V, eyeDist);   // (wet-look-1217: FAR KEEPS ITS LIGHT, PSXWet.cginc)
                    // The sky in the water is the sky (adapted, not exposed);
                    // the lamps' and beams' streaks are their light (exposed).
                    // On a PC with REFLECTIONS on, the "PSXWetSSR" pass below
                    // then trades this sky for the world wherever the mirrored
                    // ray meets something on the screen.
                  #ifdef CLT_AIR
                    float3 refl = PSXWetSkyCity(R, adapt, _PSXLightDir.xz);
                  #else
                    float3 refl = PSXWetSky(R, adapt);
                  #endif
                    // (night-r1 12-07, wetspecocc; PSXWet.cginc says why) the sky only as far as this point still
                    // sees it: the sky map the ambient reads by day; at dusk and night - the ambient takes no map
                    // then - the one SunShadows draws for this mirror alone; softened over _PSXWetSO.z metres
                    // (PSXSkyOpenSoft), and the baked share where a stage has it. A uniform branch: OLD reads nothing.
                    if (PSX_R1_WSO)
                    {
                        float soStr = _PSXSkyParams.x > 0.001 ? _PSXSkyParams.x : (_PSXWetSOMap > 0.5 ? 1.0 : 0.0);
                        float wVis = PSXSkyOpenSoft(i.wpos, N, leaf, soStr, _PSXWetSO.z, _PSXWetSO.w);
                    #ifdef PSX_BAKEDSKY
                        wVis = min(wVis, i.amb.w);
                    #endif
                        refl *= PSXWetSpecOcc(wVis, N, V, R);
                    }
                    refl *= PSXDampSky(R, _PSXLightDir.xyz);   // (weatherlayers-1223) a damp road is dark, but toward the light
                    // NOT THE WORLD AROUND THE CAR (2026-10-17; it was read
                    // here by day from 2026-10-13). CarReflections' panorama is
                    // taken from the player's roof, so on a road the size of a
                    // street it put things where the CAR sees them, not where
                    // this pixel's mirror does: the owner's rain videos showed
                    // houses sliding ACROSS the road as he drove past them, a
                    // red car alongside smeared over the far side of the road,
                    // and the faces' time-sliced refresh flashing the road.
                    // A car's paint is small enough for one viewpoint; a road
                    // is not. The road keeps the hour's sky (infinitely far,
                    // so right from every pixel) and the lamps' streaks.
                  #ifdef CLT_AIR
                    // A film between the stones is a broken reflection, while a standing
                    // puddle keeps a long glint. Use the surface position, never the camera,
                    // to anchor the break-up. The street lamp alpha is derived from the
                    // adjusted light below. Keep oncoming headlights and signals legible.
                    float3 streetReturn = float3(0.0,0.0,0.0);
                    [branch] if (CltLightWeight()>0.001 && _Wet>0.90 && _PSXRoadSlush<0.001 && _PSXRoadSnow<0.001)
                    {
                        float poolK = saturate(PSXR2Pool*2.0);
                        float filmK = (1.0-poolK)*PSXWetFilm();
                        float grainK = 1.0-smoothstep(12.0,36.0,eyeDist);
                        float broken = 0.5;
                        if (grainK > 0.0)
                        {
                            float2 roadXZ = i.wpos.xz;
                            float2 q = float2(roadXZ.x+0.37*roadXZ.y,roadXZ.y-0.37*roadXZ.x);
                            broken = lerp(0.5,smoothstep(0.24,0.76,
                                PSXLitNoise(q*2.7)*0.66 + PSXLitNoise(q*8.2+61.3)*0.34),grainK);
                        }
                        lampS *= 1.0-saturate(CltLightWeight())*filmK*(0.72-0.63*broken);
                        // A small sky return on road aggregate, modulated by albedo.
                        // This is independent of the screen-space reflection term.
                        float3 baseBounce = float3(0.0038,0.0068,0.0130);
                        float surfaceK = saturate(dot(tex.rgb,float3(1.6,3.0,0.8)));
                        streetReturn = baseBounce * (surfaceK*w*expo*(1.0-poolK)*_PSXCharlotteAir.x);
                    }
                  #endif
                    float3 spec = (lampS * WET_LAMP_GAIN + headS * WET_HEAD_GAIN) * expo;
                    float3 wetLit = lit * (1.0 - fres * w) + (refl * fres + spec * (WET_SPEC_BASE + fres)) * w;
                  #ifdef CLT_AIR
                    wetLit += streetReturn;
                  #endif
                    col = lerp(PSXTone(wetLit), fogCol, i.fog);
                    // A street lamp's streak is that lamp seen in the water: a
                    // light source. The beams' is not - it is our own low beam
                    // spread over the tarmac ahead (measured 2026-09-29: it
                    // is most of a damp road's light in the beam), and that
                    // is the pool that must never bloom.
                    emit = PSXEmitShare(lampS * (WET_LAMP_GAIN * expo * (WET_SPEC_BASE + fres) * w * (1.0 - i.fog)), col);
                }

                // An emissive surface (a zone post, a lit sign) is a light
                // source at night.
                emit = max(emit, _Emission * _PSXNight);
            #ifdef PSX_FACADE
                // (night-r1, lampglints) a lamp seen in a window is a light source, as its streak on a wet road is
                if (glintOn > 0.5) emit = max(emit, PSXEmitShare(facGlint * (1.0 - i.fog), col));
            #endif

                // THE LIT WINDOWS. Both switches are uniforms, so the mask is
                // read only by a facade material, only at night; tex2Dlod
                // because the mask has no mips (LOD 0 is what tex2D would
                // pick) and needs no derivative inside this branch.
                // (bldgmtn 12-23) _NightFace's fraction = the share of it by day: a shop's own warm lamps on its goods, so that they can be read from
                // the road under an awning; no light source (no bloom), gone in the night's own share
                if (_NightWin > 0.5 && _NightFace > 0.5 && (_PSXNight > 0.01 || frac(_NightFace) > 0.01))
                {
                    // A lit sign: the face in its own colours, as bright as
                    // the mask says (brightest at a billboard's foot, where
                    // its floodlights are), fogged like a window.
                    float4 m = PSX_NIGHT_MASK(uv);
                    float3 glow = tex.rgb * (m.r * m.a * SIGN_GAIN * _PSXNight);
                  #if defined(CLT_AIR) && !defined(PSX_FACADE)
                    // The two authored crown meshes use the sign mask on the
                    // metallic strips. Only the existing lights get this uplight.
                    // Restrict it to the installed crown mounting volumes in Charlotte.
                    if (CltLightWeight()>0.001 && i.wpos.y>305.0)
                    {
                        float2 d1 = abs(i.wpos.xz-float2(-2231.22,4751.11));
                        float2 d3 = abs(i.wpos.xz-float2(-2080.95,4794.91));
                        float apex = step(max(d1.x,d1.y),36.0)*step(347.0,i.wpos.y);
                        float flute = step(max(d3.x,d3.y),59.0)*step(i.wpos.y,342.0);
                        float3 lamp = lerp(float3(1.0,0.73,0.42),float3(1.0,0.61,0.24),apex);
                        float k = max(apex,flute)*saturate(CltLightWeight());
                        float gradient = 0.25+0.75*saturate(0.5+0.35*Ngeo.x-0.4*Ngeo.z);
                        float phase = (i.wpos.y-lerp(306.0,347.0,apex))/lerp(7.6,5.0,apex);
                        float tier = exp2(-2.8*frac(phase));
                        float rib = smoothstep(0.13,0.38,m.r*m.a);
                        float headK = 0.34+0.66*gradient;
                        float3 shine = lamp*headK*lerp(0.027+0.044*tier,0.26+0.45*tier,rib);
                        float3 duskGlow = float3(0.009,0.020,0.041)*saturate(1.0-rib);
                        glow = lerp(glow,(glow*lamp*1.55+shine+duskGlow)*_PSXNight,k);
                    }
                  #endif
                    glow += tex.rgb * float3(1.0, 0.92, 0.80) * (m.r * m.a * SIGN_GAIN * frac(_NightFace) * (1.0 - _PSXNight));
                    col += glow * (1.0 - WIN_FOG_CUT * i.fog);
                }
                // LIT GUIDE SIGNS (signs round 2): the face in its own colours
                // under its mercury lamps, as bright as its vertices say
                // (bldgmtn 12-22: 2 = a mountain town's walls, porches and walks in the light of its shop windows and lamps, baked: the
                // glow alone, none of the guide signs' other rules, and a window of the same material still lights below)
                if (_NightVtx > 0.5 && _PSXNight > 0.01)
                {
                    float3 glowG = tex.rgb * _NightTint.rgb * (i.tileUV.z * GUIDE_LIT_GAIN * _PSXNight);
                    col += glowG * (1.0 - WIN_FOG_CUT * i.fog);
                }
                // (bldgmtn 12-21) _NightFace 2 = ONLY its own colours: at 1 a lit face falls through to here too (the signs round put its
                // own test between the two) and takes a window's flat warm light over them - a shop's display washed out to cream
                if ((_NightVtx < 0.5 || _NightVtx > 1.5) && _NightWin > 0.5 && _NightFace < 1.5 && _PSXNight > 0.01)
                {
                    float4 m = PSX_NIGHT_MASK(uv);
                    // R = A = the window. Both, multiplied: right whether or
                    // not the importer kept the alpha channel (without it A
                    // reads 1 and R alone decides).
                    float cover = m.r * m.a;
                    float lumT = dot(tex.rgb, float3(0.2126, 0.7152, 0.0722));
                    float detail = lerp(WIN_DETAIL_LO, WIN_DETAIL_HI, sqrt(max(lumT, 0.0)));
                    float cityGain = lerp(1.0, WIN_CITY_GAIN, cityNight);
                #ifdef PSX_FACADE
                    // THE ATLAS FACADES (the city-night correction). The lit
                    // unit was keyed by the mask's G id through the mask's MIPS:
                    // a mip averages neighbouring ids into a new number every
                    // pixel, so each pixel of a far facade drew its own coin -
                    // the glittering static on the glass - and at the last mips
                    // one averaged texel spanned whole floors - the checkerboard
                    // blocks. Now a unit is the texture's own: on a curtain wall
                    // a floor's four-bay segment, on a punched facade its window
                    // (the id read at LOD 0, where it is exact), keyed by the
                    // building and the storey. A whole lit storey is a band the
                    // width of the building, its panes cut by a dark spandrel
                    // and mullions. Anything under two pixels - a unit, a storey,
                    // a mullion - shows its MEAN, never a per-pixel coin.
                    float bk = facKey;
                    cityGain = lerp(1.0, FAC_WIN_CITY_GAIN, cityNight);
                    float storey = floor(facYF);
                    float gid = tex2Dlod(_NightMask, float4(uv, 0.0, 0.0)).g * 255.0;
                    float shop = step(0.5, m.b);
                    // a storey is resolved once it is two pixels tall; a unit
                    // once it is two pixels both ways
                    float sharpF = saturate(2.0 - 2.0 * facFpF);
                    // (BUILDING PASS: a curtain unit is four bays - a quarter repeat of
                    // 16 bays, a half of the re-laid 8: facBays / 4 units a repeat)
                    float curtUnits = facBays * 0.25;
                    float sharpU = saturate(2.0 - 2.0 * (facCurt > 0.5 ? max(facFpF, facFpU * curtUnits) : max(facFpF * 2.0, facFpU * 8.0)));
                    // THE TENANTS (WIN_FULL_FRAC and on): the stack, its lot,
                    // the block along the floor, the window
                    float stackH = 1.0 + floor(frac(bk * 5.31) * 3.0);
                    float stack = floor(storey / stackH);
                    float occ = PSXLitHash(float2(bk * 211.0 + 3.0, stack + bk * 17.0));
                    float2 shares = WinShares(bk, facHome);   // THE CLOCK'S WINDOWS (was x _PSXNight)
                    float fullP = shares.x * step(1.0, storey);
                    float partP = shares.y;
                    float isFull = step(occ, fullP);
                    float isPart = step(occ, fullP + partP) * (1.0 - isFull);
                    // (NIGHT-LOOK PASS 5: shorter curtain blocks, BLK_CURT_*)
                    float blkW = facCurt > 0.5 ? BLK_CURT_MIN + floor(frac(bk * 7.77) * BLK_CURT_SPAN) : 1.0 + floor(frac(bk * 3.33) * 2.0);
                    float unitX = facCurt > 0.5 ? floor(winUV.x * curtUnits) : floor(winUV.x);
                    float blk = floor(unitX / blkW);
                    float hb = PSXLitHash(float2(blk + bk * 977.0, storey + bk * 389.0));
                    // ==== NIGHT-LOOK PASS 5: a WINDOW of a curtain wall is its
                    // room (two bays), so a lit block is broken bay pair by bay
                    // pair (CURT_DROP) and each window its own brightness ====
                    float winKey = facCurt > 0.5 ? floor(winUV.x * facBays * 0.5) : gid + unitX * 311.0;
                    float hw = PSXLitHash(float2(winKey, storey + bk * 59.0));
                    float keepW = facCurt > 0.5 ? 1.0 - CURT_DROP : 1.0 - WIN_DROP;
                    float onU = max(isFull, isPart * step(hb, WIN_BLOCK_ON) * step(facCurt > 0.5 ? CURT_DROP : WIN_DROP, hw));
                    // ==== END NIGHT-LOOK PASS 5 ====
                    if (facHome > 0.5 && _PSXPaintLamp > 0.5) { onU = step(hw, WIN_HOME_ON * saturate(_PSXWinOccupancy.y)); hb = frac(hw * 91.7); isFull = 0.0; }
                    float floorMean = isFull + isPart * WIN_BLOCK_ON * keepW;
                    float litMean = fullP + partP * WIN_BLOCK_ON * keepW;
                    // THE FAR FLOORS (the owner, 2026-10-17, on the far blocks
                    // that replaced the far MEAN: "the buildings still look very
                    // low quality. Nothing like UG2" - his frame: every far tower
                    // in cream and blue patches several storeys tall, camouflage).
                    // The mean had made a far tower one grey glow (the haze); the
                    // blocks of 2^n STOREYS made squares. Real towers at night,
                    // and UG2's, read as FLOOR LINES: rows of lit windows with dark
                    // spandrels between. So a storey is never merged with the next:
                    // each keeps its own tenant state, and a storey under two
                    // pixels is box-filtered over the pixel's footprint (FAR_TAPS
                    // storeys averaged), a fainter steady line rather than a
                    // skipped one. Only ALONG the floor are bays coarsened, into
                    // runs FAR_BLOCK_PX x FAR_BLOCK_WIDE pixels long, so a tower
                    // shows lit floor strips of varying length on a dark wall.
                    float upx = facCurt > 0.5 ? facFpU * curtUnits : facFpU;
                    float lvU = max(ceil(log2(max(upx * FAR_BLOCK_PX * FAR_BLOCK_WIDE, 1e-4))), 0.0);
                    float bU = floor(unitX / exp2(lvU));
                    float farOn = step(0.5, facFpF) + step(0.5, lvU);
                    float3 unitGlow;
                    if (farOn > 0.5)
                    {
                        float fw = max(facFpF, 1e-3);
                        float3 acc = float3(0, 0, 0);
                        [unroll] for (int tk = 0; tk < FAR_TAPS; tk++)
                        {
                            float st = floor(facYF + ((tk + 0.5) / FAR_TAPS - 0.5) * fw);
                            float4 fl = FacFloorLit(st, bU, lvU, bk, keepW, cityGain, facHome);
                            acc += fl.rgb * fl.a;
                        }
                        unitGlow = acc / FAR_TAPS;
                    }
                    // (NIGHT-LOOK PASS 5: the brightness by the window, hw, not the block)
                    else unitGlow = FacWinColour(hw * 3.17 + (isFull > 0.5 ? occ * 7.13 + stack : hb), cityGain, FacTube(bk, stack, facHome)) * onU;
                    #ifdef UPTOWN_WALL
                    // Suites on otherwise dark floors and partly shaded rooms on a full floor.
                    // Reuse the clock, the game's room key and its aperture masks. No emission atlas.
                    [branch] if (tower > 0.5 && farOn < 0.5 && shop < 0.5)
                    {
                        float tenant = PSXLitHash(float2(winKey+tower*241.0,storey+bk*173.0));
                        float after = lerp(saturate(_PSXWinOccupancy.x/WIN_OCC_NIGHT),
                                           saturate(_PSXWinOccupancy.y),facHome);
                        float suite = step(tenant,after*lerp(0.088,0.135,facHome));
                        float3 quiet = FacWinColour(hw*9.53,cityGain,FacTube(bk,stack,facHome)) *
                            (suite * (0.14+0.34*frac(hw*4.13)));
                        float dim = lerp(0.34,1.0,smoothstep(0.04,0.34,frac(hw*31.17)));
                        float fadeU = saturate(2.0-3.5*max(facFpF,facFpU*facBays));
                        unitGlow = lerp(unitGlow,max(unitGlow*dim,quiet),fadeU);
                    }
                  #endif
                    if (facPlant > 0.5) unitGlow = lerp(FAC_WIN_GOLD, FAC_WIN_TUBE, step(0.35, frac(bk * 91.3))) * (WIN_GAIN * cityGain * WIN_PLANT_DIM * step(frac(bk * 37.7), WIN_PLANT_ON));
                    // a shopfront in the facade's own colours (WIN_SHOP's cream
                    // under vivid office floors was a second shade, 2026-10-26):
                    // the 1990s city's tubes in some, warm display light in the rest
                    float shopTube = step(frac(bk * 29.17 + 0.61), SHOP_TUBE_P);
                    float shopOpen = step(frac(bk * 61.3 + 0.29), _PSXWinOccupancy.z);   // (the clock: shops lit while open)
                    unitGlow = lerp(unitGlow, lerp(FAC_WIN_GOLD, FAC_WIN_TUBE, shopTube) * (WIN_GAIN * cityGain * shopOpen), shop);
                    // the curtain's panes, box-filtered: its own mask is all glass
                    // (blue, teal) or a luminance cut of the photo (silver)
                    float pane = (1.0 - PSXPulseBox(facYF, CW_SPANDREL, facFpF))
                               * (1.0 - PSXPulseBox(winUV.x * facBays, CW_MULLION, facFpU * facBays));
                    cover = lerp(cover, pane, facCurt);
                    // a far lit floor is the floor's windows seen whole, not its
                    // mip's average of glass and wall...
                    cover = farOn > 0.5 ? max(cover, FAR_COVER) : cover;
                    // ...and a pier, fin, spandrel, belt or louvre is never a lit
                    // window (facade structure) - after the floor, so far off
                    // they stay dark too
                    cover *= 1.0 - facSolid;
                  #ifdef CLT_FINISH
                    // The far-window minimum would put luminous dashes on the
                    // metal/stone strips. Keep the decorative geometry solid.
                    if (i.fac.z < -8000.0 && cltOn>0.5) cover=0.0;
                  #endif
                    // ==== NIGHT-LOOK PASS 5: THE ROOMS BEHIND THE GLASS (FacRoom) ====
                    // two curtain bays or one punched window a room; only a near,
                    // resolved, lit office window (never a shopfront, never past
                    // ROOM_FAR), and the fetch only where there is light to show
                    float roomsPer = facCurt > 0.5 ? facBays * 0.5 : fstBays;
                    float mPerU = length(facTu);
                    float storeyM = length(facTv) / facRows;
                    float roomPx = 1.0 / max(facFpU * roomsPer, 1e-4);
                    float roomK = _PSXRoomsOn * (1.0 - step(0.5, farOn)) * (1.0 - shop)
                                * (1.0 - smoothstep(ROOM_NEAR, ROOM_FAR, eyeDist)) * smoothstep(3.0, 6.0, roomPx)
                                * step(0.5, mPerU) * step(0.5, storeyM);
                    // (BLDGCLT 12-23) most flats have their curtains or blinds drawn: the picture's own, lit from behind
                    if (facHome > 0.5 && _PSXPaintLamp > 0.5) { roomK *= step(frac(hw * 53.7), 0.25); detail = 0.12 + 1.55 * sqrt(max(lumT, 0.0)); }
                #ifdef PSX_HD
                    detail *= facLitK;
                #endif
                    float roomL = 1.0;
                    if (roomK > 0.001 && max(unitGlow.r, unitGlow.g) * cover > 1e-4)
                    {
                        float3 rT = facTu / mPerU, rB = facTv / (storeyM * facRows);
                        float roomW = mPerU / roomsPer;
                        float rxc = winUV.x * roomsPer;
                        float seed = PSXLitHash(float2(floor(rxc) + bk * 131.0, storey + bk * 71.0));
                        float depthM = lerp(ROOM_DEPTH_LO, ROOM_DEPTH_HI, frac(seed * 13.7));
                        float3 rd = float3(dot(-V, rT) / roomW, dot(-V, rB) / storeyM, abs(dot(V, N)) / depthM);
                        float lod = log2(max(ROOM_TEX_PX * facFpU * mPerU / ROOM_TEX_M, 1.0));
                        roomL = FacRoom(frac(rxc), frac(facYF), rd, roomW, storeyM, depthM, seed, lod);
                    }
                    // the room IS the window's light on its surfaces: the photo's
                    // own texel (WIN_DETAIL) gives way to it
                    detail = lerp(detail, roomL, roomK);
                    // ==== END NIGHT-LOOK PASS 5 ====
                    // (a crown marked DARK - NightCrowns' FloodDark: the open
                    // frame's glass, a dark-crowned tower's top band - has no
                    // office behind it: no lit windows)
                  #ifdef UPTOWN_WALL
                    [branch] if (district>0.5 && farOn<0.5 && shop<0.5 && facPlant<0.5 && upNear>0.0)
                    {
                        float pairID = floor(bX*0.5);
                        float roomSeed = CltHash(float2(pairID+17.0*hostID,storey+bk));
                        float tenantK = CltHash(float2(floor(pairID/3.0)+hostID,storey+bk));
                        float activity = lerp(saturate(_PSXWinOccupancy.x/WIN_OCC_NIGHT),saturate(_PSXWinOccupancy.y),facHome);
                        float visibleK = (1.0-smoothstep(0.13,0.51,max(sFw,bXw)))*upNear;
                        float3 bulb = lerp(CLT_WARM,FAC_WIN_TUBE,step(0.52+0.33*facHome,tenantK));
                        float empty = step(0.16,roomSeed);
                        float shadeK = 1.0-0.62*smoothstep(0.4,0.77,frac(sF))*step(0.67,roomSeed);
                        float lamp = step(roomSeed,activity*0.13)*step(0.30,tenantK);
                        float3 afterHours = bulb*(lamp*cityGain*(0.17+0.36*frac(roomSeed*41.0)));
                        float3 changed = max(afterHours,unitGlow*lerp(0.10,0.42+0.63*roomSeed,empty)*lerp(1.0,bulb,0.41));
                        // Transoms, partition edges and recessed ceiling fittings on the lit side of the glass.
                        float2 localRoom = frac(float2(bX*0.5,sF));
                        float wall = smoothstep(0.04,0.13,abs(localRoom.x-0.27-0.5*tenantK));
                        float ceiling = 1.0-smoothstep(0.02,0.068+sFw,abs(localRoom.y-0.73));
                        float screen = smoothstep(0.12,0.52,localRoom.y);
                        float roomShape = 0.36+0.53*screen+0.55*ceiling;
                        // (uptown-1224) a lit office behind a glass wall, seen from the street at night: the thin bright line of its ceiling lights over a dim room, and
                        // every pane for itself (they came on in pairs, and a lit pane filled its whole storey)
                        float curtR = facCurt*_UptownRooms;
                        float tubes = 1.0-smoothstep(0.012,0.040+sFw,abs(localRoom.y-0.80));
                        roomShape = lerp(roomShape,0.15+0.34*screen+1.30*tubes,curtR);
                        shadeK *= lerp(1.0,lerp(0.28,1.0,step(0.36,CltHash(float2(floor(bX)+hostID*3.0,storey+bk*7.0)))),curtR);
                        float textureK = (0.54+0.46*wall)*roomShape*(0.70+0.50*ph2);
                        unitGlow=lerp(unitGlow,changed*shadeK*lerp(1.0,textureK,visibleK),visibleK);
                    }
                  #endif
                  #ifdef UPTOWN_WALL
                    // BETWEEN A TOWER'S RIBS (12-25): where a wall runs away from the eye its ribs (CityMeshes.UptownTrim.cs, the numbers are
                    // its own) leave a lit room a strip a pixel or less wide, and it flashed on and off from frame to frame. How much of this
                    // room is seen between the two ribs, in pixels: under one it takes its storey's mean, from three on it is itself.
                    [branch] if (_UptownOn > 0.5 && _UptownSteep < 0.5 && towerID > 0.5 && towerID < 6.5 && towerID != 2.0 && farOn < 0.5 && shop < 0.5)
                    {
                        int rb = (int)towerID;
                        float spanM = i.fac.x+i.fac.y;
                        float reps = spanM/RIB_REP_M[rb];
                        reps = reps > 2.5 ? round(reps) : max(1.0,round(reps*8.0))/8.0;
                        float pitch = RIB_STEP[rb]*spanM/max(2.0,round(reps*8.0));
                        float drawn = saturate((RIB_HALF[rb]*abs(UNITY_MATRIX_P[1][1])*_ScreenParams.y/max(eyeDist,1e-3)-0.5)*1.2);
                        float rise = dot(ribS,float2(fdx.x,fdy.x)) < 0.0 ? -1.0 : 1.0;
                        float tanA = dot(V,facTu)*rise/(max(mPerU,1e-4)*max(abs(dot(V,Ngeo)),0.02));
                        float hidden = RIB_DEEP[rb]*drawn*abs(tanA), ribW = RIB_HALF[rb]*drawn;
                        float gap = floor(i.fac.x/pitch)*pitch;
                        float lo = gap+ribW+(tanA < 0.0 ? hidden : 0.0), hi = gap+pitch-ribW-(tanA > 0.0 ? hidden : 0.0);
                        float cellN = facCurt > 0.5 ? 2.0 : 1.0, cellM = cellN*mPerU/facBays;
                        float inCell = frac(winUV.x*facBays/cellN);
                        float r0 = i.fac.x-(rise > 0.0 ? inCell : 1.0-inCell)*cellM;
                        float seenPx = (min(hi,r0+cellM)-max(lo,r0))/max(length(ribS),1e-6);
                        float busy = lerp(saturate(_PSXWinOccupancy.x/WIN_OCC_NIGHT),saturate(_PSXWinOccupancy.y),facHome);
                        float3 meanGlow = FacWinColour(0.0442,cityGain,FacTube(bk,stack,facHome))*(floorMean*0.45+busy*0.03);
                        unitGlow = lerp(meanGlow,unitGlow,smoothstep(1.0,3.0,seenPx));
                    }
                  #endif
                    #ifdef CLT_FINISH
                        // The sharp mask ID is stable over each punched pane. Fade before that ID aliases.
                        [branch] if (streetK > 0.5 && shop < 0.5 && farOn < 0.5 && upNear > 0.0)
                        {
                            float seedK = frac(hw * 11.27 + bk * 3.81);
                            unitGlow = lerp(unitGlow,CltRoomLamp(unitGlow,seedK,facYF,max(facFpF,facFpU*facBays),facHome,facCurt),upNear);
                        }
                    #endif
                  #ifdef CLT_FINISH
                    // A lit office spans several bays. Give the ceiling strip,
                    // dropped blinds and the occasional dark bay a stable pitch.
                    [branch] if (_UptownOn>1.5 && streetK>0.5 && topS>14.0 && hostID>0.5 && shop<0.5)
                    {
                        float2 suiteId = floor(float2(bX*0.5,sF));
                        float suite = CltHash(suiteId+float2(hostID,1.72*hostID));
                        float clearK = 1.0-smoothstep(0.21,0.74,max(bXw,sFw));
                        float header = CltJoint(sF-0.735,0.076,sFw);
                        float bar = CltJoint(bX,0.036,bXw);
                        float blocked = step(suite,0.17+0.12*facCurt);
                        float interior = (0.62+0.74*suite)*(1.0-0.84*blocked);
                        float ceiling = (0.80+0.70*header)*(1.0-0.58*bar);
                        // Small occupied suites in otherwise dark office stacks.
                        // Tie the supplementary light to the office clock.
                        float office = (1.0-facHome)*step(0.5,hostID)*saturate(_PSXWinOccupancy.x/WIN_OCC_NIGHT);
                        float staff = step(0.882,CltHash(suiteId+float2(0.79*hostID,18.2)));
                        float3 lateLamp = lerp(CLT_TUNGSTEN,CLT_PHOSPHOR,step(0.53,suite));
                        unitGlow = max(unitGlow,lateLamp*(staff*office*clearK*0.29*cityGain));
                        unitGlow *= lerp(0.80,interior*ceiling,clearK);
                        // Whole tenants use one lamp family. Stair cores, a small
                        // office working late and a bank of dim rooms have different
                        // intensity. Resolve the floor grouping before single panes.
                        float night4 = _PSXCharlotteAir.x;
                        float2 seed4=float2(hostID*2.71+bk,hostID*0.73);
                        float floor4 = floor(sF);
                        float level4 = CltHash(float2(hostID,floor4+23.77));
                        // Stagger leases by floor. Both width and start use
                        // complete bays so a change never bisects a room pane.
                        float floorKey4 = CltHash(seed4+float2(7.03,floor4));
                        float bays4 = 2.0+floor(6.0*floorKey4);
                        float start4 = floor(level4*bays4);
                        float bay4 = floor(bX);
                        float2 zone4 = float2(floor((bay4+start4)/bays4),floor4);
                        float tenancy = CltHash(zone4+seed4);
                        float cluster = CltHash(float2(zone4.x,floor(sF*0.5))+seed4*1.41);
                        float tube4 = step(0.46+0.45*facHome,0.61*cluster+0.39*level4);
                        float3 colour4 = lerp(CLT_TUNGSTEN,CLT_PHOSPHOR,tube4);
                        float ceiling4=CltJoint(sF-0.715,0.071,sFw);
                        float readable4=1.0-smoothstep(0.37,0.95,sFw);
                        float rooms4 = 1.0-smoothstep(0.46,1.35,bXw);
                        float occupancy4=lerp(saturate(_PSXWinOccupancy.x/WIN_OCC_NIGHT),saturate(_PSXWinOccupancy.y),facHome);
                        // A quiet floor can have a single security light. Busy
                        // floors retain contiguous suites split by drawn blinds.
                        float blind4 = CltHash(float2(bay4,floor4)+seed4*1.63);
                        float shift4 = smoothstep(0.11,0.37,level4);
                        float open4 = step(0.265-0.17*floorKey4,blind4);
                        float working = step(0.864-0.115*level4,tenancy)*open4*occupancy4;
                        float existing = max(unitGlow.r,unitGlow.g);
                        float variable = lerp(0.09,1.26,tenancy*tenancy);
                        float lamp4 = max(existing*variable,working*cityGain*(0.20+1.11*cluster*cluster));
                        float overtime4 = step(0.963,blind4);
                        lamp4 *= lerp(0.04,1.0,max(shift4,overtime4))*lerp(0.17,1.0,open4);
                        // Keep subpixel lights integrated over their area. No
                        // random screen-space sparkles and no floor-wide bars.
                        float stable4=lerp(existing*0.84,lamp4,rooms4*readable4);
                        float light4 = stable4*lerp(1.0,0.43+1.26*ceiling4+0.44*suite,clearK);
                        float3 resolved4 = colour4*light4;
                        float3 blurred4 = lerp(CLT_TUNGSTEN,CLT_PHOSPHOR,step(0.52,CltHash(seed4)))*stable4;
                        unitGlow=lerp(unitGlow,lerp(blurred4,resolved4,rooms4*readable4),night4);
                        // A distant wall still shows dark slab lines. Fade the
                        // separation away again above one storey per pixel.
                        float ledge=CltJoint(sF-0.045,0.16,sFw);
                        cover *= 1.0-night4*readable4*ledge*0.8;

                    }
                  #endif
                    float3 glow = unitGlow * (cover * detail * _PSXNight * (1.0 - facCrown * step(2.5, facFlood)));
                #else
                    // WHICH windows are lit must not change inside a window.
                    // A plain world cell would cut a window in half wherever
                    // a 23 m line crosses it (half lit, half dark). So the
                    // cell is taken at the ORIGIN of this texture repeat:
                    // on a wall, world XZ moves only with u, and ddx/ddy give
                    // metres per u exactly (least squares over both screen
                    // axes), so wpos - metresPerU * frac(u) is the same point
                    // for every pixel of the repeat. The repeat index itself
                    // joins the hash, so the repeats of one wall differ.
                    float du2 = gx.z * gx.z + gy.z * gy.z;
                    float2 perU = (gx.xy * gx.z + gy.xy * gy.z) / max(du2, 1e-10);
                    float2 anchor = i.wpos.xz - perU * frac(winUV.x);
                    float2 cell = floor(anchor / WIN_CELL_M);
                    float h = frac(m.g * 7.13 + PSXLitHash(cell + floor(winUV) * float2(131.0, 37.0)));
                    // (bldgmtn 12-23) a mountain town's sash brings its own number (UV2.y, k / 64): where a repeat's origin lay on a line of the 23 m grid
                    // each pixel drew its own cell - black specks over a lit window (Chimney Rock village, 7900 m right)
                    if (_NightVtx > 1.5 && i.tileUV.x > 0.008) h = frac(m.g * 7.13 + floor(i.tileUV.x * 64.0 + 0.5) / 64.0);
                    float shop = step(0.5, m.b);
                    // THE CLOCK'S WINDOWS: the late night's share x the home
                    // factor (was x _PSXNight), a shopfront while it is open
                    float homeK = _PSXWinOccupancy.y;
                    float on = max(shop * step(frac(h * 5.31 + 0.17), _PSXWinOccupancy.z),
                                   step(h, min(lerp(WIN_LIT_FRAC, WIN_LIT_FRAC_CITY, cityNight * (_PSXPaintLamp > 0.5 && _HouseTint > 0.5 ? 0.0 : 1.0)) * homeK, WIN_HOME_CAP)));
                    float3 hue = WIN_WARM;
                    // the city's whole lit storeys: one key per building and
                    // storey, so a band runs the width of the building
                    float bk = PSXLitHash(cell);
                    float storey = floor((i.wpos.y - streetY) / WIN_STOREY_M);
                    float bh = PSXLitHash(float2(bk * 113.0 + 7.0, storey));
                    float band = cityNight * step(bh, min(WIN_BAND_FRAC * homeK, WIN_HOME_CAP)) * step(1.0, storey);
                    // (BLDGCLT 12-22: a house has no lit storeys - the storey's line ran through its windows, lit above it and dark under it)
                    if (_PSXPaintLamp > 0.5 && _HouseTint > 0.5) band = 0.0;
                    on = max(on, band);
                    hue = lerp(hue, WIN_SHOP, shop);
                    float bright = lerp(WIN_DIM, 1.0, frac(h * 11.3)) * WIN_GAIN * cityGain;
                    // The room behind the glass (WIN_DETAIL_*, above): the
                    // facade's own texel, as sampled above. A facade never takes
                    // the wet darkening (that needs a face looking up), so this
                    // is the painted texel x _Color.
                    float3 glow = hue * (bright * on * cover * detail * _PSXNight);
                #endif
                    // Added after the fog, and fogged only 40% as hard.
                    float3 win = glow * ((1.0 - WIN_FOG_CUT * i.fog) * adapt);
                #ifdef PSX_FACADE
                    // THE NIGHT SILHOUETTE: a far lit floor carries, and a lit
                    // pane replaces the wall under it (WIN_OVER)
                    win *= 1.0 + FAR_WIN_GAIN * smoothstep(FAR_WIN_NEAR, FAR_WIN_FAR, eyeDist);
                    // ...never past WIN_PEAK in any channel, scaled WHOLE: a
                    // clipped red turned the brightest windows lemon-cream
                    float winPk = max(win.r, max(win.g, win.b));
                    win *= WIN_PEAK / max(winPk, WIN_PEAK);
                #ifdef CLT_FINISH
                    // Gentle roll-off before the RGB peak cap can homogenise
                    // a whole office. A bright tube retains its green cast.
                    float peak4=max(win.r,win.g);
                    float shoulder4=1.0/(1.0+0.48*peak4);
                    win*=lerp(1.0,shoulder4,_PSXCharlotteAir.x*streetK*smoothstep(50.0,120.0,eyeDist));
                #endif
                    col *= 1.0 - WIN_OVER * saturate(max(glow.r, max(glow.g, glow.b)) * 4.0);
                #endif
                    col += win;
                    emit = max(emit, PSXEmitShare(win, col) * WIN_EMIT);
                }
            #ifdef PSX_FACADE
                // FLOODLIT CROWNS (leftovers 2026-10-05): a tall tower's top
                // storeys and its crown metal, washed by floodlights after
                // dark - the facade's own texel lit, warm sodium or cool
                // white by the building (its tint), up the walls more than
                // on a roof. An accent on the dark city, not a bright one:
                // CROWN_GAIN under the lit windows' gain, fogged like them.
                // THE 1990s CITY (2026-10-29): floodlights only - warm, metal
                // halide or none - by the tower (CROWN_DARK_SHARE...) unless
                // CityMeshes.NightCrowns names its own (facFlood 1 warm, 2
                // halide, 3 dark), a named one washed harder in the lit city.
                // (The 2026-10-16 LED palette - blue, violet, teal, gold, green -
                // its LED lines and the podiums' LED lines are gone: 2020s light.)
                float ch = facKey;
                float named = step(0.5, facFlood);
                float fd = named > 0.5 ? facFlood : ch < CROWN_DARK_SHARE ? 3.0 : ch < CROWN_DARK_SHARE + CROWN_WARM_SHARE ? 1.0 : 2.0;
                if (_NightWin > 0.5 && _PSXNight > 0.01 && cityNight > 0.5)
                {
                    // the lower facade: a warm uplight wash on some buildings
                    // (heights from the facade's own storeys)
                    float hs = facYN * WIN_STOREY_M;
                    float side = 1.0 - saturate(abs(N.y));
                    // (BLDGCLT 12-23) a block of flats: always some, the lamps at its doors and walks, whatever its brick's hash says
                    float uplOn = (facHome > 0.5 && _PSXPaintLamp > 0.5) ? 0.5 * (1.0 - facPlant) : step(frac(ch * 7.7), UPL_SHARE);
                    float upl = uplOn * exp2(-max(hs, 0.0) / UPL_FALL_M) * side;
                    float3 low = saturate(tex.rgb) * UPL_COL * (upl * UPL_GAIN);
                    low *= (1.0 - WIN_FOG_CUT * i.fog) * adapt * _PSXNight;
                    col += low;
                    emit = max(emit, PSXEmitShare(low, col) * WIN_EMIT * 0.5);
                }
                if (_NightWin > 0.5 && _PSXNight > 0.01 && facCrown > 0.5 && fd < 2.5)
                {
                    float3 flood = fd < 1.5 ? CROWN_WARM : CROWN_HALIDE;
                    float up = 1.0 - CROWN_ROOF_CUT * saturate(abs(N.y));
                    float3 wash = saturate(tex.rgb) * flood * (lerp(CROWN_GAIN, lerp(CROWN_GAIN, CROWN_GAIN_CITY, named), cityNight) * up * _PSXNight * _PSXNight);
                    wash *= (1.0 - WIN_FOG_CUT * i.fog) * adapt;
                    col += wash;
                    emit = max(emit, PSXEmitShare(wash, col) * WIN_EMIT * 0.5);
                }
            #endif
              #ifdef UPTOWN_WALL
                [branch] if (_UptownOn>0.5)
                {
                    // The stone PARTS of the district's buildings (a lobby's piers, sills, plinths: column 7) carry no row of their own.
                    // They stood black between lit panes: the same soft light, and near the walk what the lit street throws back.
                    float2 upc = i.wpos.xz - float2(-2400.0,4650.0);
                    float part = facC7*(1.0-facMetal)*(1.0-facCrown)*step(hostID,0.5)*step(-3900.0,i.fac.z)*step(dot(upc,upc),1562500.0);
                    if (district+part>0.5 && _PSXNight>0.001)
                    {
                        // Soft hemispheric sky on the unlit side. Preserve the dark panes.
                        float facingK=saturate(0.6+0.34*Ngeo.x-0.25*Ngeo.z);
                        float3 skylight=float3(0.011,0.012,0.014)*(0.58+facingK);
                        float fY=1.0-smoothstep(0.8,7.5,facYN);
                        float3 bounced=lerp(skylight,float3(0.017,0.013,0.011),fY);
                        float val=saturate(dot(tex.rgb,float3(0.49,1.42,0.35)));
                        col += bounced*(0.29+val+0.19*facCurt)*_PSXNight*UPT_FILL*(1.0-i.fog)*(1.0-facCrown);
                    }
                    if (i.fac.z < -9000.0) { /* (a modelled profile: shaded above, CltReveal) */ }
                    else if (i.fac.z < -8000.0)
                    {
                        col *= lerp(1.0,0.48,_PSXNight);
                        col += float3(0.009,0.009,0.010)*(1.0-i.fog)*_PSXNight*UPT_FILL;
                    }
                    else if (i.fac.z < -3900.0)
                    {
                        float key = CltHash(float2(round(i.fac.x*100.0),facKey));
                        float2 xy=float2(winUV.x*8.0,(facYF-1.0)/max(i.fac.y,1.0));
                        float fp=max(facFpU*8.0,facFpF);
                        float cosV=max(0.33,abs(dot(V,Ngeo)));
                        float2 back=xy+float2(dot(V,float3(-Ngeo.z,0.0,Ngeo.x))*0.86,-V.y*0.35)/cosV;
                        float frame=smoothstep(0.012,0.048+facFpU*5.0,min(frac(xy.x),1.0-frac(xy.x)));
                        float soffit=1.0-smoothstep(0.014,0.042+facFpF*0.6,abs(back.y-0.83));
                        float paneK=CltHash(float2(floor(back.x*0.66),key*71.0));
                        float mull=smoothstep(0.02,0.068+0.32*fp,abs(frac(back.x*0.62)-0.45));
                        float lamps=soffit*smoothstep(0.12,0.28,abs(frac(back.x*0.72)-0.5));
                        float baseK=smoothstep(0.12+0.18*paneK,0.35+0.11*paneK,back.y);
                        float lightK=(baseK*(0.10+0.22*paneK)+0.86*lamps+0.02)*(0.22+0.78*mull);
                        float3 tone=lerp(CLT_WARM,FAC_WIN_TUBE,smoothstep(0.55,0.81,key));
                        float3 lobbyLight=tone*lightK*(0.12+0.88*smoothstep(0.22,0.37,key));
                        // (a lobby is lit all night, a shop while it is open: the clock of its fellows above)
                        lobbyLight*=1.0-0.93*step(0.5,i.fac.w)*(1.0-step(frac(key*61.3+0.29),_PSXWinOccupancy.z));
                        #ifdef CLT_FINISH
                            [branch] if (streetK > 0.5 && fp < 0.33)
                            {
                                float retail = step(0.5,i.fac.w);
                                float openK = lerp(0.052,1.0,step(frac(key*61.3+0.29),_PSXWinOccupancy.z));
                                // At 5 km from zero, ddx(world) is noisy on a close pane. Get the handedness
                                // only, then project on the flat wall with GfGlass's nominal glazing pitch.
                                float3 across = float3(-Ngeo.z,0.0,Ngeo.x);
                                across *= dot(across,facTu)<0.0 ? -1.0 : 1.0;
                                float2 slope = -float2(dot(V,across)*0.56,V.y*0.265) / cosV;
                                float3 display = CltDisplay(xy,slope,key,fp,retail,_PSXNight,openK);
                                float reach = 1.0-smoothstep(0.086,0.33,fp);
                                lobbyLight = lerp(lobbyLight,display,reach);
                                col *= lerp(1.0,0.61,reach*frame*(1.0-pow(1.0-cosV,5.0)));
                            }
                        #endif
                        lobbyLight*=frame*(1.0-smoothstep(0.16,0.54,fp))*(1.0-i.fog)*(0.25+0.75*_PSXNight);
                        col=col*(1.0-_PSXNight*0.65)+lobbyLight;
                        emit=max(emit,PSXEmitShare(lobbyLight,col)*_PSXNight*0.57);
                    }
                }
              #endif
                // ==== NIGHT-LOOK PASS 5 (2026-10-28): THE DISTANT HAZE ====
                // The owner: "Light haze far out only" (LookChoices.DistantHaze,
                // OFF until his A/B). TimeOfDay sets the amount in the lit city
                // at dusk and night only - 0 by day, in Fog, everywhere else - so
                // this uniform branch costs nothing when it is off. Past
                // _PSXDistHaze.y (1 km) the world gathers a little of the sky's
                // own horizon paint (fogCol: the band is the same colour, so a
                // far tower settles into it with no seam); lit windows and the
                // halation's emitters thin with it. Never near the car.
                if (_PSXDistHaze.x > 0.0)
                {
                    float hz = _PSXDistHaze.x * (1.0 - exp(-max(eyeDist - _PSXDistHaze.y, 0.0) * _PSXDistHaze.z));
                    col = lerp(col, fogCol, hz);
                    emit *= 1.0 - hz;
                }
                #ifdef CLT_AIR
                    // Scattered light over the distant city only. A lit office keeps a
                    // distinct core while successive unlit silhouettes recede into blue.
                    float blueH = _PSXCharlotteAir.y;
                    float distanceK = 1.0-exp2(-max(eyeDist-145.0,0.0)*0.0018);
                    float kAir = (_PSXCharlotteAir.x+blueH)*distanceK*(1.0-i.fog);
                    float3 cityScatter = lerp(float3(0.012,0.020,0.043),float3(0.048,0.114,0.182),blueH/max(_PSXCharlotteAir.x+blueH,0.0001));
                    float litCore = saturate(max(col.r,max(col.g,col.b))*4.6);
                    // Dense, cooler valley air at the feet of the distant
                    // buildings. Keep nearby buildings in silhouette and let
                    // each successive block pick up more of the sky.
                    float depth4=1.0-exp2(-max(eyeDist-180.0,0.0)*0.00057);
                    float base4=1.0-smoothstep(140.0,360.0,i.wpos.y);
                    float3 air4=lerp(float3(0.006,0.011,0.028),float3(0.013,0.022,0.048),base4);
                    float shaft4=saturate(1.0-litCore);
                    float3 prev4=lerp(col,cityScatter,kAir*(0.71-0.47*litCore));
                    float3 nightCol=lerp(col,air4,depth4*(0.39+0.49*shaft4)*(1.0-i.fog));
                    col=lerp(prev4,nightCol,_PSXCharlotteAir.x);
                #endif
                // ==== END NIGHT-LOOK PASS 5 ====
                // The alpha is the emitter mask (PSXTone.cginc) on the PSX
                // camera's own frame: this pass blends nothing, the clip above
                // has already used tex.a, and that frame's alpha is what
                // PSX/Blit's halation and PSX/Lens's dirt glow by. Any other
                // camera's render texture (the mirror, the pizza cam) is shown
                // by a RawImage that blends by alpha: the texel's, as ever.
                // (rainlook round 2, tools only: Editor/RainLookShots.cs) THE ID PASS: _PSXIdMask 1 draws
                // r = foliage (the foliage light, _LeafVivid.z), g = paved ground (wet-able, facing up, not a
                // cutout), b = any PSX/Lit surface (alpha 1: the leaves draw alpha-to-coverage); never set in the game (a uniform branch, 0)
                // 2: the light on THIS pixel, halved (r the sun as shadowed, g the sky and ambient as kept, b the
                // lamps and beams), 3: r _Emission, g the albedo's luminance, b the exposure / 4
                // (round 3: x 0.1 and no exposure, so the display's curve stays in its straight part)
                // 2: r the street lamps' light arriving (lampD), g what this surface takes of it (x lampGain, roadN),
                //    b the beams; 3: r the sun as shadowed, g the sky and ambient as kept, b the exposure
                // (trees 12-01, tools only: ConiferShots LightMatch) 4: the material's class colour (_PSXIdCol, set
                // at run time by the tool on the needle, leaf and bark materials), black elsewhere
                // (bridgeshade round 3, tools only) the light taken apart, x 0.4: 5 = r the ambient arriving (ambIn, after the
                // material's own AO), g the sky kept (skyKeep), b the sun let through (sunVis); 6 = r the albedo, g the
                // vertex ambient as the mesh brings it (i.amb), b the exposure x 0.1
                if (_PSXIdMask > 5.5)
                {
                    float3 lw6 = float3(0.2126, 0.7152, 0.0722);
                    return fixed4(dot(tex.rgb, lw6) * 0.4, dot(i.amb.rgb, lw6) * 0.4, expo * 0.1, 1.0);
                }
                if (_PSXIdMask > 4.5)
                    return fixed4(dot(ambIn, float3(0.2126, 0.7152, 0.0722)) * 0.4, skyKeep * 0.4, sunVis * 0.4, 1.0);
                if (_PSXIdMask > 3.5)
                    return fixed4(_PSXIdCol.rgb, 1.0);
                if (_PSXIdMask > 2.5)
                {
                    float3 lw3 = float3(0.2126, 0.7152, 0.0722);
                    return fixed4(dot(sunIn * sunVis, lw3) * 0.1, dot(ambIn * skyKeep, lw3) * 0.1, expo * 0.1, 1.0);
                }
                if (_PSXIdMask > 1.5)
                {
                    float3 lw = float3(0.2126, 0.7152, 0.0722);
                    return fixed4(dot(lampD, lw) * 0.1, dot(lampD * lampGain * roadN, lw) * 0.1, dot(headD * beamGain, lw) * 0.1, 1.0);
                }
                if (_PSXIdMask > 0.5)
                    return fixed4(_LeafVivid.z > 0.5 ? 1.0 : 0.0, (N.y > 0.85 && _Wet > 0.001 && _Cutoff < 0.001) ? 1.0 : 0.0, 1.0, 1.0);
                // (lure-far 12-06, tools only: FarForestShots' masks) the far layers as flat keys: magenta the far
                // canopy land, yellow the ridge fringe, cyan a far tree card, green any other cut-out foliage
                if (_PSXFF2Debug > 0.5)
                    return fixed4(_Horizon > 0.5 ? (_HorizonFringe > 0.5 ? float3(1, 1, 0) : float3(1, 0, 1))
                                : _PSXFarGrow.z > 1.0 ? float3(0, 1, 1) : _Cutoff > 0.001 ? float3(0, 1, 0) : float3(0, 0, 0), 1.0);
                if (_WoodFloor.x > 0.5) return fixed4(col, woodA);   // (blended; the picture's own alpha stays what lies under it)
                return fixed4(col, _PSXEmitWrite > 0.5 ? emit : tex.a);
            }
            ENDCG
        }

        // THE WORLD IN THE WATER (2026-10-17; PSXWetSSR.cginc says it all):
        // drawn only by SpeedBlurFeature's WetPass, only for the renderers
        // WetReflections tagged wet, only on a PC with REFLECTIONS on. URP's
        // own passes never pick it: its LightMode is nobody else's. The
        // camera's depth is bound as a TEXTURE here and the fragment tests
        // itself against it, with a tolerance of 5 cm and a little; where two
        // wet surfaces lie closer than that (a kerb's foot, the gutter over the
        // road) THE NEAREST WINS, by the pass's own depth buffer (12-23: the
        // last one drawn did, and Unity's order moves with the view).
        Pass
        {
            Name "WetSSR"
            Tags { "LightMode" = "PSXWetSSR" }
            Cull [_Cull]
            Offset [_ZOffF], [_ZOffU]
            ZWrite On
            ZTest LEqual
            CGPROGRAM
            #pragma vertex vertSSR
            #pragma fragment fragSSR
            // (night-r1, wetspecocc) a stage road's baked sky share, read as the first pass reads it
            #pragma shader_feature_local __ PSX_SKYVIS
            // (wet-ssr2, LAB row "wetssr2") the rough, streaked mirror: a GLOBAL keyword that SpeedBlurFeature's
            // WetPass sets around its own draw only while the row is on (WetSSR2.cs); this pass only, fragment only,
            // so with the row off every PSX/Lit program is the one it was. Kept out of every build but the Windows
            // player's (WetSSR2VariantStripper: a phone never runs this pass).
            #pragma multi_compile_fragment __ PSX_WETSSR2
            // (uptown4) Charlotte's night air, as in the first pass: the mirror takes away the sky that pass laid on the water, so both read one sky
            #pragma multi_compile_local_fragment __ PSX_CLT_AIR
            #ifdef PSX_CLT_AIR
                #define CLT_AIR
            #endif
            #include "PSXWetSSR.cginc"
            ENDCG
        }
    }
}
