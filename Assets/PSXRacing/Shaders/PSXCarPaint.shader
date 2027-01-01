// PSX/Lit for a car's bodywork: the same snap, affine premultiply and manual
// fog as PSX/Lit — copied, which is the house style in this folder — with
// the lighting done PER PIXEL and built around ONE LIGHT SOURCE.
//
// THE THIRD CUT, and what the first two got wrong. The owner's verdicts were
// "matte blobs of polygons dipped in flour" and then "still covered in flour
// or glazed... this does not reflect real lighting", against a Gran Turismo 2
// frame where the sun is on the right of the sky, the right of the car is lit
// and the left is in shadow. That frame is the spec. What the second cut did
// instead, and why each of these is gone:
//
//   * IT LERPED THE SKY OVER THE PAINT. Half the sky at the silhouette,
//     replacing the diffuse — so every edge of every panel went pale sky
//     colour whichever side of the car the sun was on. That was the glaze.
//     A reflection is ADDED, the way the PS1 drew its environment maps (a
//     second additive pass), and it is small: a tenth of what it was face-on.
//   * IT HAD A BROAD SHEEN. pow(N.H, 10) at 22% is a pale wash over every
//     panel that faces halfway between the sun and the camera, which from a
//     chase camera is most of the car. That was the flour. Only the tight
//     highlight survives.
//   * ITS SHADOWS WERE NOT DARK. The ambient share was 0.7 of the hour's
//     ambient on the sides — and this project renders in LINEAR colour, where
//     0.19 of light is 0.47 on the display. A shadow side at 47% grey next to
//     a lit side at 90% is a two-to-one picture, and the reference is closer
//     to four. Vertical panels now take 0.4 of the ambient, the underside
//     0.14, and the paint takes 0.8 of all of it: a car in shadow is darker
//     than the road in shadow, as it is in every reference frame.
//   * ITS LIT SIDE CLIPPED. amb + sun at noon is 1.7 and saturate() made the
//     whole sun-facing half of the car one flat white-ish tone with no
//     gradient across it — the "polygon blob". A soft knee (1 - exp(-1.5x))
//     keeps the curve: 0.19 stays 0.25, 1.0 becomes 0.78, 1.7 becomes 0.92,
//     and a bonnet that curves away from the sun darkens as it curves.
//
// What is kept from the first cut, because it was right: the glass is FOUND
// from the sheet's dark pixels (there is no glass submesh in the pack), it
// reflects harder and sharper than paint and takes a tighter highlight; the
// environment is the actual hour's sky panorama through the _PSXSky* globals
// (TimeOfDay.ApplySky), turned to face the same sun the diffuse uses, so the
// reflection and the light can never disagree; below the horizon the
// reflection is a dark ground; metallic paint tints what it reflects.
//
// THE LOOK IS THE SHADER'S. The numbers are the #defines below, not material
// properties, so changing them never means rebaking three hundred livery
// materials; the one property a renderer can set is _Dull, which
// CarPaint.DullWheels puts on the wheels through a property block.
//
// The car also takes the headlights of the car behind it (PSXHeadlights.cginc),
// added to the light before the knee like the sun.
//
// THE FOURTH CUT, 2026-09-19. The owner, over a frame of a white saloon on
// Mount Mitchell: "cars have this very unrealistic white glow. I understand
// reflections are supposed to be added, but this is not how real cars look."
// Three things were glowing, and none of them was the amount of reflection:
//
//   * THE SUN'S HIGHLIGHT WAS A FLOODLIGHT. pow(N.H, 36) at 0.9 is a lobe
//     fifteen degrees wide at mirror strength. From a chase camera with the
//     sun anywhere ahead, H is straight up - so the whole roof, boot and
//     bonnet sat inside it and took +0.4 of white. Lacquer shows the sun as
//     a GLINT a few degrees across (pow 160: a spark on a curve, nothing on a
//     flat roof); what is broad is the metallic flake under it, and that is
//     weak and the PAINT'S colour, not white.
//   * THE SILHOUETTE REFLECTED SKY WHERE A ROAD HAS LAND. The fresnel term
//     is right - lacquer does mirror at a grazing angle - but what a flank
//     mirrors at a grazing angle is the hillside, the trees and the wall
//     beside the road, which are DARK. The environment here was sky all the
//     way down to the horizon, blurred to one pale tone, so every edge that
//     turned away from the camera got a white rim: the textbook rim-light
//     glow. The reflection now has LAND in it between the horizon and ten
//     degrees up, with a crisp top, which is also what draws the bright line
//     along a real car's shoulder where the side turns up to meet the sky.
//   * NOTHING ROLLED OFF. White paint is 0.8 of 1.17 of light plus the sky
//     plus the highlight: over 1.0 across every sunlit panel, which the
//     framebuffer clips to one flat white with no shape left in it. The sum
//     now goes through a shoulder (hue kept: it scales by the brightest
//     channel) - white paint in full sun lands near 0.89 on the display, a
//     glint near 0.94, and nothing a car wears is ever 1.0.
//
// And the lacquer keeps its books: what it reflects it does not let through,
// so the reflection replaces that share of the paint instead of piling on it.
//
// THE SAME EVENING, over the glow check's own contact sheet: "Something is
// still wrong with the reflections. The taillights look like they're hidden
// under a layer of smoke" - and that the lamps and plates of the column with
// the sun BEHIND the car "look best". Measured (tools/paint/sheet_survey.py):
//
//   * GLASS WAS "ANYTHING DARK", and a tail lamp is dark. The pack's lamp
//     texels are sRGB (0.62, 0.16, 0.14) - 0.12 of linear luminance - so the
//     rule made them 30-47% GLASS and laid a window's worth of sky over
//     them: a grey film on a red lens. Glass is dark AND COLOURLESS now; a
//     saturated texel, however dark, is paint or a lens and takes lacquer's
//     four percent. (A colour-only LENS mask, to go further and light the
//     lamps, is not possible: it takes 77-83% of every red livery's sheet.)
//   * WHAT IS LEFT AS GLASS REFLECTED LIKE A MIRROR. The near-black liveries
//     ("midnight blue" is sRGB 0.10 0.13 0.13, the very colour other sheets
//     paint their windows) are glass all over by any rule a texel can
//     answer, and at 0.16 face-on with a sharp lookup the whole car wore a
//     mottled grey film of cloud. 0.10, softer.
//   * THE SHADE SIDE WAS AN EIGHTH OF THE LIT ONE. The third cut aimed for
//     the reference's four to one and then raised the sun's weight to 1.5
//     without raising the fill, so a panel out of the sun got 0.13 of light:
//     a white plate at 35% grey, a lamp near black. Vertical panels take
//     0.65 of the ambient now, which is four to one again.
//
// THE NIGHT PASS, 2026-09-21. The owner, on Need for Speed (2015): "how much
// the skybox effects the color and mood of the world and cars, how street
// lights bathe the road". Two things reach the paint, and neither is allowed
// to bring back the glow the fourth cut removed:
//
//   * THE STREET LAMPS LIGHT IT like the sun does. PSXLamps.cginc is a per-
//     pixel table of sodium street lamps (and every car's tail lamps); its
//     diffuse joins rawLight BEFORE the knee (LAMP_PAINT), so a car rolling
//     under a lamp takes an orange roof and bonnet with the same soft
//     roll-off as a sunlit one, and a car between lamps goes dark.
//   * THE LAMPS SHOW IN THE LACQUER AS GLINTS, and only as glints. The owner
//     has rejected "flour", "glazed" and "white glow" in turn, and each of
//     those was something BROAD laid over whole panels. So a lamp is a
//     spark: pow 180 (tighter than the sun's 160, doubled on glass like the
//     sun's), half the sun's gain, the same wheel/glass mask the sun glint
//     wears, and it goes through the same shoulder, so nothing it adds can
//     reach 1.0. Another
//     car's low beams glint the same way (a car behind you shows in your
//     boot lid), gated by the beam's own spread so a lamp aimed away from
//     the car shows nothing.
//
// The sky lookup moved to PSXSkyReflect.cginc the same day, verbatim, so the
// wet road in PSX/Lit reflects the very same sky; SkyIn() below is now a one-
// line wrapper and the LAND band #defines stay HERE (the self-test reads them
// from this file).
//
// THE COLOUR PASS, 2026-09-29 (PSXTone.cginc). One exposure for the whole
// picture: the paint's light (sun, ambient, lamps, beams, and the glints
// they make) is multiplied by the hour's exposure BEFORE the knee - the knee
// stays, it is how this paint answers light. The paint's own shoulder
// (PAINT_TOE/PAINT_MAX) stays too, as the paint's ONE curve: the tone curve
// the lit world ends in is not stacked on it (measured: in its place, white
// paint glowed again - see THE SHOULDER below). The sky in the lacquer is the
// sky, adapted and not exposed (C3); the haze is the fog as the road beside
// the car takes it. The alpha is the emitter mask: the glints' share of the
// pixel. With the tone off (no hour applied, or PSX_TONE=0 in a tool) it is
// the fourth cut's paint exactly.
//
// THE NIGHT-PAINT PASS, 2026-10-26. The owner, at Linn Cove in the rain from
// the bumper cam, behind a purple rival in his low beams: "headlights (and
// possibly street lights) do not reflect in the paint, but instead make
// objects appear matte and flat ... especially since most racing is at
// night". Its rear bumper was one flat beige panel - linear (0.78, 0.56,
// 0.27), measured off his frame, which is Halogen.linear x 2 lamps x 0.25
// through the shoulder: the beams' GLINT, not their light. Reproduced (Editor/
// ReflectionMapCheck part "nightpaint"): in a third of the rival's paint
// pixels the glint was over half the pixel, on a panel the low beam's cutoff
// leaves unlit. Three changes, all at the lamps:
//   * THE GLINTS ARE THE LENSES' MIRROR IMAGES (PSXLampImage, in
//     PSXHeadlights.cginc): a lamp beside the eye put a whole flat panel
//     inside a Blinn-Phong lobe fourteen degrees wide. Now a clean coat shows
//     each lens as a small hot spot, a dull one as a wide faint glow, scaled
//     by the coat's own k - and a hot core goes white, as on film.
//   * A BEAM SHADES THE BODY BY N.L. The road's `facing` saturates at a
//     grazing 0.02 so the tarmac takes the whole plateau; on a body it gave
//     every panel turned toward the lamp the same tone.
//   * THE CLEAR COAT AT EVERY HOUR (CLEAR_NIGHT): a clean or wet car mirrors
//     the lit street, the lamps and the dusk sky in their own colours, its
//     darks dark, as by day; a dull coat keeps the old mix.
// The beam cone in the air (PSX/Beam) was measured over the rival's paint
// too: +0.0005 linear on 0.12 - not a veil, left as it is.
//
// _PSXPaintDebug (a global the screenshot tool sets) swaps the output for one
// term at a time: 1 = N.L, 2 = the normal, 3 = the light before the knee,
// 4 = the reflection alone, 5 = the sheet, 6 = what the lacquer sees in
// direction R (before how much and the tint), 7 = how much (k), 8 = the paint
// without its reflection, 13 = the glints (sun and lamps), 14 = the HD tier's AO / lacquer share. When a picture disagrees with the
// arithmetic, this is how to find out which of them is lying.
Shader "PSX/CarPaint"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        [HideInInspector] _MainTexRaw ("16-bit texel decode (set at runtime by PSXTexDecode.cs)", Float) = 0
        _Color ("Tint", Color) = (1,1,1,1)
        _Cutoff ("Alpha Cutoff", Range(0,1)) = 0
        _Emission ("Emission", Range(0,1)) = 0
        _Affine ("Affine Warping", Range(0,1)) = 0
        // 1 turns the paint's shine down to a rim's dull sheen: the wheels
        // share the body's sheet and material, and a black tyre would
        // otherwise read as glass. Set per renderer by CarPaint.DullWheels.
        _Dull ("Dull (wheels)", Range(0,1)) = 0
        // THE LAMP CONTROL MAP (the owner's method, 2026-10-15): set per
        // renderer by CarLights through a property block, never baked into a
        // livery. Black / 0 / 0 = no lamps, and the paint is the paint.
        [NoScaleOffset] _LightMask ("Lamp control map (linear: R running, G brake, B projector core, A lens scatter)", 2D) = "black" {}
        [HideInInspector] _RunningLights ("Running lights 0/1", Float) = 0
        [HideInInspector] _Brake ("Brake 0..1", Float) = 0
        // The car's own tail lenses on its own body (CarLights.OwnSpillBack):
        // xyz a lens's light (world), w its reach; rgb the light, w on.
        [HideInInspector] _PSXOwnLampA ("Own tail lamp A", Vector) = (0, 0, 0, 1)
        [HideInInspector] _PSXOwnLampB ("Own tail lamp B", Vector) = (0, 0, 0, 1)
        [HideInInspector] _PSXOwnLampCol ("Own tail lamp light", Vector) = (0, 0, 0, 0)
        // The finish (CarLights / PaintGloss): 1 a clean car in good paint,
        // toward 0 a dirty one or a dead finish. See THE FINISH.
        [HideInInspector] _PSXGloss ("Paint gloss", Float) = 1
        // The air over this car in its body's frame (xyz) and how fast it is
        // going (w, 0 parked .. 1 at speed): CarLights, for PSXCarDrops.
        [HideInInspector] _PSXCarWind ("Air over the car", Vector) = (0, 0, 0, 0)
        // The streaks' clock: x its value at time y, rising z a second (CarLights).
        [HideInInspector] _PSXCarRun ("Streak clock", Vector) = (0, 0, 0, 0)
        // 0/1: the headlamps' B/A channels (CarLights: lights on AND an RGBA
        // map - a legacy R/G map never has B/A read).
        [HideInInspector] _HeadLights ("Headlamps 0/1", Float) = 0
        // 1 on a lens variant's body (recessed optics behind clear covers):
        // the covers carry their share of the light (PSXLampMap.cginc).
        [HideInInspector] _LensLayer ("Lens layer 0/1", Float) = 0
        // 1 on the PLAYER'S renderers only (a property block, CabinClip): cut at
        // the windscreen for a camera inside the car (PSXCabinClip.cginc).
        [HideInInspector] _PSXCabinOwn ("Cut for a camera inside 0/1", Float) = 0
        // THE HD CAR TIER (CarHD.cs, PC only): set at runtime with the
        // PSX_CAR_HD keyword, never saved in a material.
        [HideInInspector][NoScaleOffset] _CarHDNormal ("HD tangent normal (+Y)", 2D) = "bump" {}
        [HideInInspector][NoScaleOffset] _CarHDORM ("HD R ao, G rough, B metal, A coat (linear)", 2D) = "white" {}
        // THE MATERIAL MASK (paintrefl 12-05, CarMatMask.cs): the shell's sheet layout, linear RGBA coverage -
        // R glass, G bright metal, B unpainted trim (tyres too), A body paint, all 0 = everything else. A delivered
        // <shell>_matmask_hd.png or the per-shell fallback baked in the editor; set at runtime, never saved.
        [HideInInspector][NoScaleOffset] _CarMatMask ("Material mask (R glass, G metal, B trim, A paint)", 2D) = "black" {}
        [HideInInspector] _CarMatMaskOn ("Material mask present 0/1", Float) = 0
        // PAINT MIX (paint-1224, PaintMix.cs): any colour from three sliders, no sheet of its own; keyword PSX_PAINT_MIX.
        // rgb the mixed colour (linear); and the base sheet's own paint colour (linear) with w = how hard its shade reads
        // (1 as drawn, less where the sheet carries baked light). Numbers of the MATERIAL (SRP batcher), never a property block.
        [HideInInspector] _PSXTint ("Mixed paint rgb, on", Vector) = (0, 0, 0, 0)
        [HideInInspector] _PSXTintFrom ("The sheet's own paint rgb, shade power", Vector) = (1, 1, 1, 1)
        [HideInInspector] _PSXWear ("Rust and peeling coat (CarWear.cs)", Vector) = (0,0,0,0)
        [HideInInspector] _PSXWearB ("Rust and peeling coat (CarWear.cs)", Vector) = (0,0,0,0)
        [HideInInspector] _PSXWearC ("Rust and peeling coat (CarWear.cs)", Vector) = (0,0,0,0)
        [HideInInspector] _PSXWearD ("Rust and peeling coat (CarWear.cs)", Vector) = (0,0,0,0)
        // THE SHELL'S INSIDE, DARK (2026-11-11, owner: from the seat "I can see
        // the road ahead under my hood ... I should [not] be able to see
        // through the front bumper area"). A second renderer of the player's
        // body (CockpitInterior.InsideShell) on a copy of its material with
        // _PSXCull 1 (front faces culled: the BACK faces draw) and _PSXInside
        // 1: drawn only while the cockpit's cut is open and only AHEAD of the
        // windscreen's base, as a dark engine bay / hood underside / bumper
        // inside. Every other material keeps Cull Back (2) and 0.
        [HideInInspector] _PSXCull ("Cull mode (2 back, 1 front)", Float) = 2
        [HideInInspector] _PSXInside ("Inside of the shell 0/1", Float) = 0
        // DAMAGE ROUND 3 (DamageCabin.cs): THE COCKPIT THROUGH A HOLE. Two
        // companion renderers of a holed body, on copies of its material, both
        // after every shell (render queue 2001, 2002): _PSXHoleMode 1 marks the
        // hole's pixels in the stencil (no colour, no depth); 2 pushes the
        // body's depth 3 m back along each sightline in the marked pixels only,
        // so the cockpit model (PSX/Cabin, stencil-tested, 2003) draws inside
        // the hole and nowhere else. Every other material keeps these defaults:
        // stencil untouched, depth as before, all colour.
        [HideInInspector] _PSXHoleMode ("Hole pass 0 / 1 mark / 1.25 mark the panes / 2 depth / 3 depth back", Float) = 0
        [HideInInspector] _PSXStRef ("Stencil ref", Float) = 0
        [HideInInspector] _PSXStRead ("Stencil read mask", Float) = 255
        [HideInInspector] _PSXStWrite ("Stencil write mask", Float) = 255
        [HideInInspector] _PSXStComp ("Stencil compare (8 always)", Float) = 8
        [HideInInspector] _PSXStPass ("Stencil pass op (0 keep)", Float) = 0
        [HideInInspector] _PSXZWrite ("Depth write", Float) = 1
        [HideInInspector] _PSXZTest ("Depth test (4 less-equal)", Float) = 4
        [HideInInspector] _PSXColorMask ("Colour mask (15 all)", Float) = 15
    }
    // ==== THE MATERIAL'S OWN BUFFER (SRP batcher; tools/srpbatch.py checks and writes it) ====
    // Every number of the Properties list the code reads, here and nowhere else, one block for every pass: then
    // Unity keeps it on the GPU and a draw with another material costs next to nothing. A new property goes HERE,
    // never beside the code that reads it (py tools/srpbatch.py finds a stray one; --fix moves it). No #if round it.
    CGINCLUDE
    #define PSX_BLOCK_CABINOWN 1   // PSXCabinClip.cginc declares it for a shader with no block
    #define PSX_BLOCK_CARRUN 1   // PSXCarDrops.cginc declares it for a shader with no block
    #define PSX_BLOCK_MAINTEXRAW 1   // PSXTexDecode.cginc declares it for a shader with no block
    CBUFFER_START(UnityPerMaterial)
        float4 _MainTex_ST;
        fixed4 _Color;
        float _Cutoff;
        float _Emission;
        float _Affine;
        float _Dull;
        float _RunningLights;
        float _Brake;
        float4 _PSXOwnLampA, _PSXOwnLampB, _PSXOwnLampCol;
        float _PSXGloss;
        float4 _PSXCarWind;
        float _HeadLights;
        float _LensLayer;
        float _PSXInside;
        float _PSXHoleMode;
        float _CarMatMaskOn;
        float _PSXCabinOwn;
        float4 _PSXCarRun;
        float _MainTexRaw;
        float4 _PSXTint;      // (paint mix) at the END: every other number keeps its place, and the program without the mix its bytes
        float4 _PSXTintFrom;
        float4 _PSXWear, _PSXWearB, _PSXWearC, _PSXWearD;   // (rust154) PSXCarWear.cginc; CarWear.cs writes them
    CBUFFER_END
    ENDCG
    // ==== END OF THE MATERIAL'S OWN BUFFER ====
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Cull [_PSXCull]
            ZWrite [_PSXZWrite]
            ZTest [_PSXZTest]
            ColorMask [_PSXColorMask]
            Stencil
            {
                Ref [_PSXStRef]
                ReadMask [_PSXStRead]
                WriteMask [_PSXStWrite]
                Comp [_PSXStComp]
                Pass [_PSXStPass]
            }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            // THE HD CAR TIER (2026-11-11; CarHD.cs): the artist's 2048 sheet,
            // its normal map and its AO/roughness on the PC profile. Stripped
            // from every non-Windows build (Editor/CarHDTool.cs).
            #pragma multi_compile_local __ PSX_CAR_HD
            // PAINT MIX (paint-1224): a program of its own for a car in a mixed colour. Every other car runs the program it ran
            // before, instruction for instruction: nothing it can change, nothing it costs.
            #pragma multi_compile_local_fragment __ PSX_PAINT_MIX
            // RUST AND PEELING CLEAR COAT (rust154): a program of its own for a worn car, as the mix has. A sound car runs what it ran.
            #pragma multi_compile_local_fragment __ PSX_CAR_WEAR
            #include "UnityCG.cginc"
            // Colour texels of the 16-bit set arrive undecoded: PSXMainTex decodes them.
            #include "PSXTexDecode.cginc"
            #include "PSXHeadlights.cginc"
            // The street lamps and tail lamps, per pixel (the NIGHT PASS in
            // the header). Declares its own _PSXLamp* table; guarded.
            #define PSX_LAMP_WIDE   // (taillamps-1225) this paint mirrors a car's two tail lamps, not the one light between them
            #include "PSXLamps.cginc"
            // The hour's exposure, the one tone curve and the emitter mask
            // (THE COLOUR PASS in the header).
            #include "PSXTone.cginc"
            // The player's own shell, cut at its windscreen for a camera inside it.
            #include "PSXCabinClip.cginc"

            sampler2D _MainTex;
            sampler2D _LightMask;
            // THE FINISH: this car's (_PSXGloss, per renderer) and the rain's
            // water film on every car (_PSXCarWet, global, CarLights).
            float _PSXCarWet;
            // One tail lens's pool on its own body: windowed falloff to its
            // reach, on the faces turned toward it. The lens is a strip across the car, `along` its half length and its direction
            // (12-29: one point in its middle had to reach 0.95 m to light its ends, and a light car's whole tail was red).
            float OwnLamp(float4 P, float3 along, float3 wpos, float3 N)
            {
                float3 L = P.xyz - wpos;
                L -= along * clamp(dot(L, along) / max(dot(along, along), 1e-5), -1.0, 1.0);
                float d = max(length(L), 0.02);
                float a = 1.0 - saturate(d / max(P.w, 0.1));
                return a * a * saturate(dot(N, L / d));
            }
            // How far behind the glass a hole's depth is pushed (_PSXHoleMode 2): past
            // the far side of any cabin, so the cockpit model inside passes its test.
            #define HOLE_DEPTH_M 3.0

            // THE HD CAR TIER (owner, 2026-11-11, a yellow FD at a seller's drive:
            // "why are body panel lines so smeared? I used bitmap for these to give
            // the cars depth, but in game they are just blurry lines that fade
            // away"). The Classic sheet is 512 x 256, point sampled, no mips, lit
            // from vertex normals: the artist's 2 px shut lines at 2048 are half a
            // texel there, and the groove's depth is in a normal map nothing read.
            // Under PSX_CAR_HD (CarHD.cs, the PC profile, a body with a delivered
            // set) _MainTex is the 2048 sheet itself (mipped, trilinear, 16x
            // aniso), the light, the reflection and the glints are all taken off
            // the MAPPED normal, and the packed map's AO and roughness answer the
            // two things a groove does to paint: it sees less sky, and the
            // lacquer does not lie flat in it. Everything else - glass by
            // luminance, matte by alpha, the lamps, the rain, the wheels' _Dull -
            // reads the same inputs it always did.
            #ifdef PSX_CAR_HD
            sampler2D _CarHDNormal;
            sampler2D _CarHDORM;
            #endif
            #define HD_NORMAL_GAIN     1.0    // the normal map's tilt, as delivered (1 = the artist's bake)
            #define HD_COLOUR_LOD_BIAS -0.75  // the HD sheet read this many mips sharper (shut lines hold to the chase camera)
            #define HD_NORMAL_LOD_BIAS -0.5   // ...and the normal map (a groove's two walls average flat a mip early)
            #define HD_PANE_TILT_LO    0.13   // on dark glass without a mask: a tilt under this (7 degrees) is the bake's, not a groove...
            #define HD_PANE_TILT_HI    0.22   // ...and over this it is a groove and stays
            #define HD_AO_SKY          1.0    // the AO's share on the sky light (ambient)...
            #define HD_AO_REFLECT      0.8    // ...and on what the lacquer mirrors (a groove sees less world)
            #define HD_AO_SUN          0.35   // ...and a little on the sun (the AO bakes a crevice's own shadow)
            #define HD_ROUGH_LO        0.50   // a texel rougher than this starts to lose its lacquer (the six
            #define HD_ROUGH_HI        0.85   //   deliveries' PAINT sits at 0.17-0.43: untouched) - all of it by this...
            #define HD_ROUGH_KEEP      0.25   // ...down to this share of the reflection and the glints
            #define HD_ROUGH_LOD       3.0    // and this many panorama mips softer

            // THE LOOK. Linear-space numbers; see the header for what each
            // one is answering.
            #define SIDE_AMBIENT       0.65   // a vertical panel's share of the hour's ambient: with the sun
                                              //   at 1.5 this is the reference's four-to-one, lit to shade
            #define UNDER_AMBIENT      0.25   // the underside's share (sills, the underside of a wing)
            #define PAINT_AMBIENT      0.80   // the paint's share of all of it
            #define PAINT_SUN          1.5    // the sun's weight on the paint: the pack's sheets are mid
                                              //   greys (the "silver" RX-7 is 0.25 linear), and at 1.0 a lit
                                              //   side could never reach the reference's brightness
            #define SUN_KNEE           1.6    // soft clip with headroom: light = KNEE * (1 - exp(-raw / KNEE)),
                                              //   so 0.13 stays 0.125, 1.0 becomes 0.75, 2.2 becomes 1.2
            // THE LACQUER. A dielectric: four percent face-on, a mirror at
            // the silhouette - half, not all, because at 240 lines an edge
            // pixel is mostly not edge.
            #define COAT_F0            0.04
            #define COAT_FMAX          0.50
            #define PAINT_METALLIC     0.45   // how much of the reflection wears the paint's colour (the flake)
            #define GLASS_LUM          0.22   // sheet luminance under which a pixel is glass or trim...
            #define GLASS_GREY_FLOOR   0.08   // ...if it is also COLOURLESS: chroma over max(brightest channel, this),
                                              //   so the noise in a near-black texel is not mistaken for a hue
            #define GLASS_F0           0.10   // glass face-on: dark behind it, so the sky is most of what it shows
            #define GLASS_FMAX         0.70
            #define GLASS_LOD          1.5    // how soft the sky is in it (paint is 2.5)
            // The panorama's blur, in mips OF A 512-WIDE PANORAMA: PSXEnvIn adds
            // _PSXEnvLodBias (log2 of the real width over 512), so the same
            // number is the same blur in degrees at 1024 (desktop) and 256
            // (phones). Negative = sharper than the old 512 could be.
            #define ENV_PAINT_LOD      0.6    // how soft the world is in the paint (CarReflections' panorama)
            #define ENV_GLASS_LOD      -1.0   // ...and in the glass: the full 1024 panorama, sharp
            #define ENV_MIX            1.0    // the world replaces the sky lookup where it is drawn
            // THE GT4 RETUNE (2026-10-15). The owner, beside GT4's Trial
            // Mountain: "The reflections seem much better than mine" - and
            // his red Viper's rear read GOLD. In GT4 the paint stays its own
            // colour (a weak reflection, a sky sheen on the roof, sills darker
            // than the roof) and the STRONG reflection is on the glass. Ours
            // reflected the world at 0.10 face-on and 0.62 at the edge - and
            // what the lower body reflected was the SUNLIT VERGE seen from the
            // ROOF (where the probe stands): yellow centre lines, tan grass,
            // the wall, a few metres out. A sill a foot off the road sees the
            // shadowed tarmac under the car instead; the roof probe cannot
            // know that, so the paint does not trust its lower half.
            #define ENV_COAT_F0        0.04   // lacquer as it is: four percent face-on (was 0.10)...
            #define ENV_COAT_FMAX      0.30   // ...and under a third at the edge (was 0.62)
            #define PAINT_UP_LO        -0.05  // the paint's world is the UPPER hemisphere: from R.y = this...
            #define PAINT_UP_HI        0.25   // ...to this it fades in; below, the ground is
            #define PAINT_LOW_KEEP     0.30   // (unused since 2026-10-23: the world below, PAINT_LOW_*)
            // THE WORLD BELOW THE HORIZON (owner, 2026-10-23, the Charger:
            // reflections ran ACROSS the bonnet "when they should move" down
            // the flank). Under the retune above everything below the horizon
            // was dull grey, so the flanks - which mirror the street, the verge
            // and the houses beside the car, the reflections that run front to
            // back as it drives - showed nothing, and only the bonnet's and the
            // roof's sky moved: sideways, as a passing house turns away. Now
            // the lower half is the world (Renv traces it to the road and the
            // walls round the car), a little desaturated, and DARK where its ray
            // meets the road inside the car's own footprint: the car's shadow,
            // which the roof probe (blind to its own car) draws sunlit - the
            // gold verge the retune guarded against.
            #define PAINT_LOW_WORLD    0.80   // the world below the horizon, at this share...
            #define PAINT_LOW_SAT      0.60   // ...this much of its colour (the rest its grey)...
            #define PAINT_LOW_SHADOW   0.20   // ...and this share of it under the car itself:
            #define PAINT_FOOT_IN      1.6    //   road hits nearer than this to the car's axis (m)...
            #define PAINT_FOOT_OUT     3.2    //   ...rising to the whole world by this
            // THE FINISH (owner, 2026-10-23: "Car paint should have reflection
            // when car is clean/washed (potentially dirty cars or cars with
            // poor paint (from age or damage) do not reflect) and in rain").
            // A clean coat over the GT4 retune's 0.04 / 0.30, which the owner
            // read as matte now that the world below the horizon is trusted.
            #define WEAR_GLASS_MIP     4.0    // (rust154) the mask's mip that says "glass is near": 16 texels of 2048, about 3 cm
            #define WEAR_BARE_COAT     0.20   // ...and what chalk keeps of a dull coat's mirror
            #define SHINE_F0           0.08   // a clean lacquer face-on...
            #define SHINE_FMAX         0.60   // ...and at the edge...
            #define SHINE_LOD          0.0    // ...sharp enough to show the trees (ENV_PAINT_LOD is a dull coat's)
            #define DULL_COAT          0.25   // a dirty or dead finish keeps this share of the lacquer...
            #define DULL_LOD           2.5    // ...and blurs it this many mips more
            #define WET_COAT_F0        0.12   // the rain's water film: stronger face-on...
            #define WET_COAT_FMAX      0.80   // ...near a mirror at the edge...
            #define WET_COAT_LOD      -0.4    // ...and sharp, whatever is under it
            // THE CLEAR COAT BY DAY (owner, 2026-10-26, a new R34 with every
            // fault cleared on West Trade St at a clear noon: "How come when
            // the car is clean the paint still doesn't reflect? ... You can see
            // reflection on the windows, but not the paint" - and in rain the
            // roof did). The coat above reflected a fifth of the world on the
            // roof at chase height, the sky in it at 0.78 of its brightness
            // (DAY_SKY_EXPOSE) and wearing 45% of the paint's colour
            // (PAINT_METALLIC): a blue car added ~6% of a blue sky to blue
            // paint. A clear coat - and a water film - is a DIELECTRIC: what it
            // reflects is the world's colour, at the world's brightness, and
            // its darks are dark. So by day (the sunlit and low-sun hours:
            // _PSXPaintWorld.x; dusk and night keep the signed-off look) a
            // clean or wet coat gets these instead, in proportion to how
            // clean (gloss) or wet it is; a dull coat keeps the old mix.
            // Measured on the owner's spot (ReflectionMapCheck "paint", the mix
            // rebuilt offline from the raw channels): the R34's boot sat at
            // k 0.08-0.11 and its roof at 0.2 from the chase eye, and the paint
            // there is lit to about half of what the lacquer sees - so a
            // physical 4-10% could only ever tint it. Where the coat mirrors
            // something BRIGHT (the sky, a cloud, a sunlit wall) its rise to
            // the edge is a softer power than Schlick's 5 (the boot ~0.4, the
            // roof ~0.65, a door seen square still 0.12); where it mirrors the
            // road or a dark wall Schlick's own keeps the paint's colour (at the
            // soft power everywhere a Charger's flank went brick-dark from a
            // rear quarter, and a white car grey). The HDR stretch that made a pale
            // sky white-hot on every roof is cut to CLEAR_HDR of itself, and
            // the darks get their weight back, so the reflection DRAWS - the
            // horizon, the towers, the trees - instead of washing the panel.
            #define CLEAR_F0           0.12   // face-on...
            #define CLEAR_FMAX         0.95   // ...and at the silhouette...
            #define CLEAR_POW          2.0    // ...rising as (1 - N.V)^this (Schlick's 5 for a dull coat)
            #define CLEAR_BRIGHT_LO    0.10   //   ...where what it mirrors is bright: from this luminance (the
            #define CLEAR_BRIGHT_HI    0.35   //   panorama's, as on screen) to this; a dark wall keeps Schlick's 5
            #define CLEAR_HDR          0.40   // the share of ENV_HDR's stretch of the brights it keeps
            #define CLEAR_TINT         0.08   // the flake's share of the colour under it (PAINT_METALLIC for a dull coat)
            #define CLEAR_SKY_EXPOSE   0.00   // the day's dimming of the sky in it (DAY_SKY_EXPOSE for a dull coat)
            #define CLEAR_CONTRAST     1.50   // the world's darks pushed down in it (a power on the luminance under
            #define CLEAR_PIVOT        0.35   //   this pivot; the brights are left alone): a tower, a tree, a lamp
                                              //   post reads as a dark shape against the sky, not as a dimmer sky
            #define LOW_GLOW_LO        0.70   // a light below the horizon (a headlight, a lamp) is not ground:
            #define LOW_GLOW_HI        1.00   //   from this max channel up it passes as it is
            // HEADROOM. The faces are LDR (ARGB32: the WebGL-safe target), so
            // the sky in them stops at 1 and a sheen of it is dull. The bright
            // end of the UPPER hemisphere is expanded back above 1; the paint's
            // shoulder rolls it off. Dark skies (night) are untouched.
            #define ENV_HDR            1.60   // x(1 + this) at a clipped white
            #define ENV_HDR_LO         0.55   // from this max channel up
            // THE GLASS is the mirror: dark, with the sky and the canopy in it
            // in hard streaks.
            #define ENV_GLASS_F0       0.24   // was 0.16
            #define ENV_GLASS_FMAX     0.90
            #define GLASS_CONTRAST     2.20   // the world's darks pushed down in the glass (a power on its luminance)...
            #define GLASS_GAIN         1.20   // ...and its brights kept
            // THE SKY OCCLUDED LOW ON THE BODY: the sky light and the sky in
            // the lacquer fall off from the roof to the sills (metres above
            // the model's ground, which is its mesh's y = 0).
            #define SILL_SKY           0.62   // the sills' share
            #define SILL_LO            0.20
            #define SILL_HI            1.00
            // THE SUN IN THE PAINT: a glint in the lacquer, a sheen in the flake.
            #define SUN_GLINT          0.70   // the sun's mirror image...
            #define SUN_GLINT_POW      160.0  // ...about six degrees across (doubled on glass)
            #define GSUN_CORE          8.0    // (glasssun) the core on glass, x the sun's light: white to its edge...
            #define GSUN_FOOT          0.9    // ...and no smaller than this many of the pixel's own steps on the mirror
            #define GSUN_SPREAD        4.0    // ...but spread over more than this many times its own area it dims (a sliver of glass at the car's outline, seen edge on)
            #define GSUN_LOD           3.0    // the panorama is asked at the sun over about 3 degrees...
            #define GSUN_SEEN_LO       0.55   // ...under this it is behind a cloud or a tree: nothing
            #define GSUN_SEEN_HI       0.92   // ...from here on it stands free
            #define FLAKE_SHEEN        0.10   // the broad metallic lobe, in the paint's own colour
            #define FLAKE_POW          14.0
            #define DULL_REFLECT       0.10   // a wheel's reflection, as a fraction
            #define DULL_SPEC          0.20   // a wheel's highlight, as a fraction
            // THE WORLD IN THE PAINT. Sky above the land, land up to LAND_TOP
            // (the sine of ten degrees), a dark road below the horizon.
            #define LAND_TOP           0.17
            #define LAND_SOFT          0.045
            #define LAND_REFLECT       0.40   // how bright the land is in the paint (x fog colour)
            #define GROUND_REFLECT     0.25   // how bright the ground is in the paint (x fog colour)
            // THE SUNLIT WORLD IN THE PAINT (2026-10-01, _PSXPaintWorld.x = 1
            // at a morning, noon or afternoon). Owner: "when the sun is up
            // cars still look completely washed out and white. Cars look
            // decent at Dusk and Night." The land and ground above are the
            // hour's FOG colour - near white by day (0.74-0.84), dark blue at
            // dusk, black at night - and never exposed, while the real road
            // and trees on screen are dark albedo under the hour's light times
            // its exposure (0.55 at a clear noon). So by day every direction a
            // panel could mirror was pale and every car wore a milky film.
            // Now the sunlit world is what the world is: an albedo, lit by the
            // sky from above and the sun, exposed like everything lit.
            #define WORLD_GROUND       0.08   // road and verge, linear albedo (lit from above)
            #define WORLD_LAND         0.08   // treeline, hillside, walls (lit side-on)
            #define WORLD_LAND_SUN     0.35   // how much of the sun a side-on treeline gets, on average
            #define SNOW_GROUND        0.55   // under the snow dress the ground in the paint is white...
            #define SNOW_LAND          0.25   // ...and the treeline snowy
            #define DAY_SKY_EXPOSE     0.50   // by day the sky in the lacquer takes this share of the
                                              //   hour's exposure (0 = the visible sky's brightness, 1 = fully
                                              //   exposed like the paint under it)
            // THE SHOULDER. Below the toe the picture is untouched; above it
            // rolls off toward the ceiling and never arrives.
            #define PAINT_TOE          0.50
            #define PAINT_MAX          0.88
            // THE LAMPS (the NIGHT PASS in the header). Diffuse joins the
            // sun before the knee; the glints are sparks, never a sheen.
            #define SNOW_LAMP_MORE     0.6    // (snowcar2-1222) the street lamps on the car's snow, this much more than on its paint
            #define LAMP_PAINT         1.0    // street/tail lamp diffuse on the paint, x the lamp table's light
            // THE LAMPS' MIRROR IMAGES (the night-paint pass, 2026-10-26: see the
            // header and PSXLampImage in PSXHeadlights.cginc). These replace the
            // Blinn-Phong glints (street lamps pow 180 x 0.35, beams pow 120 x
            // 0.25): a lobe that wide put a lamp's colour over a whole flat panel
            // whenever the lamp stood beside the eye - the owner's beige bumper.
            // A lamp's image is its lens, blurred by the coat:
            #define IMG_ROUGH_CLEAN    0.030  // a clean coat's blur, radians (1.7 deg): a small hot spot...
            #define IMG_ROUGH_DULL     0.12   // ...a dirty or tired one's (7 deg): a wide faint glow...
            #define IMG_ROUGH_WET      0.022  // ...a water film's, over any finish...
            #define IMG_ROUGH_GLASS    0.018  // ...the glass's...
            #define IMG_ROUGH_WHEEL    0.20   // ...and a wheel's
            #define HEAD_IMAGE         700.0  // a headlamp lens's brightness, x the table's glint light (Halogen x GlintIntensity):
                                              //   a clean coat's image of one 11 m off peaks near 6x the display's white
            #define LAMP_IMAGE         30.0   // a street or tail lamp's, x the table's light
            #define IMG_WHITE          0.60   // a hot image's core goes this far to white, from 1x to 4x the display's white
            // THE CROWN. A real car's panels are convex - a bumper wraps, a roof and
            // a boot lid are crowned - so a lamp's image on one is a compact spot
            // where the curve happens to face it. The pack's panels are flat: a
            // flat panel's mirror ray moves only with the view across it (a
            // rival's rear 11 m ahead: five degrees), so a lamp's image either
            // misses it or, with any blur wide enough to land, covers all of it.
            // For the lamps' images ONLY (not the light, not the world in the
            // lacquer) the normal is bent as an ellipsoid's would be: by this
            // many radians at the edges of the body's box, toward its outside.
            #define IMG_CROWN          0.35
            #define CROWN_C            float3(0.0, 0.65, 0.0)   // the box: centre in the body's frame (m, mesh origin
            #define CROWN_H            float3(0.90, 0.65, 2.20) //   on the ground) and half-extents - a typical shell's
            #define STREAK_IN          1.6    // (lampstreak) no streak on a pane nearer the eye than this (m: the cockpit's own)...
            #define STREAK_OUT         2.6    // ...all of it from here on
            #define DROP_LAMP          0.35   // the lamps' light in a rain bead's glint (the sun's share, below)
            // THE CLEAR COAT AT EVERY HOUR (the same pass): the coat a clean or
            // wet car wears by day (CLEAR_*), at dusk and night as well, at this
            // share: what it mirrors at night is the lamps and the lit street,
            // its darks dark (CLEAR_CONTRAST). Not all of it: at the whole day's
            // coat a clean rival's flat rear at dusk in the rain mirrored the wet
            // road behind it in one grey tone (tint 0.08); at this share the
            // reflection keeps a quarter of the paint's colour.
            #define CLEAR_NIGHT        0.6
            // THE LAMP CONTROL MAP (owner, 2026-10-15/16): his authored lit
            // lamps, R running / G brake / B projector core / A lens scatter.
            // The numbers and the maths live in PSXLampMap.cginc, shared with
            // PSX/CarLens (a lens variant's clear covers) so the two halves of
            // a split lamp can never disagree.
            #include "PSXLampMap.cginc"

            float4 _PSXLightDir;    // xyz = direction TO light (world)
            fixed4 _PSXLightColor;
            fixed4 _PSXAmbient;
            fixed4 _PSXSkyAmbient;
            fixed4 _PSXFogColor;
            float _PSXFogNear;
            float _PSXFogFar;
            // Bends the band so it closes late instead of evenly;
            // see PSXGlobals.fogCurve. Floored at 1 in the maths
            // below, so an unset global (0) is the old straight ramp.
            float _PSXFogCurve;
            float _PSXSnap;         // 1 = vertex snapping on
            float _PSXPaintDebug;   // 0 in the game
            // PAINT REFLECTS ON EVERY COLOUR (paintrefl 12-05, PaintRefl.cs; the owner: "black cars look great
            // (because they are like windows), but non-black cars look dirty and with few reflections").
            // _PSXPaintRefl 1 = NEW (unset 0 = the old look): what is glass / metal / trim / paint comes from the
            // shell's material mask (_CarMatMask) instead of "dark and colourless = glass", and the clear coat on
            // paint of ANY colour sits ON TOP of its colour - the reflection shows where it is brighter than the
            // paint it covers and never darkens or greys the base (a clean white door is never darker than the
            // same door with reflections off; black paint shows the world as a black car did, as paint).
            // _PSXPaintProbe 1 (tools only) = every reflection and glint off, for the "never darker" measure.
            sampler2D _CarMatMask;
            #define TINT_HUE_LO 0.45   // paint mix: how far a texel's hue stands from the sheet's paint before it is a stripe
            #define TINT_HUE_HI 0.75
            float _PSXPaintRefl;
            float _PSXPaintProbe;
            float _PSXCoatR1;      // (tools only) 1 = PAINT-1217 round 1 (gates kept, PR_GIVE 0.8), for the OLD | R1 | NEW sheet
            #define PR_PAINT_LOD       -1.0   // a clean coat's world: as sharp as the glass's (ENV_GLASS_LOD)...
            #define PR_PAINT_CONTRAST  2.2    // ...its darks as deep (GLASS_CONTRAST): black paint keeps the black car's look
            #define PR_METAL_K         0.75   // bright metal: a mirror of the world, no body colour...
            #define PR_METAL_LOD       -0.5   // ...as sharp as a clean coat
            #define PR_TRIM_K          0.12   // unpainted trim and tyres keep this share of a coat's mirror...
            #define PR_TRIM_SPEC       0.25   // ...and of its glints...
            #define PR_TRIM_LOD        2.5    // ...a soft one
            // (paint-1217, LAB paintcoat) THE COAT TRADES, IT DOES NOT FLOOR. "Never under the bare paint, per
            // channel" (12-05) kept a pale car's paint wherever the paint outshone what it mirrored: on a mint
            // bonnet in daylight the dark trees vanished and the sky showed in BLUE ALONE (PC129, hood view, Lake
            // Lure 9650 m: R and G never moved). Now the coat gives up PR_GIVE of its share k of the paint, the
            // three channels alike, and the mirror is laid on top: lit * (1 - k * PR_GIVE) + refl. Not the full
            // k (that is the grey "dirty" look of 12-05): a door seen square on (k ~ 0.1) loses ~4 %.
            #define PR_GIVE            0.6
            #define PR_LIGHT_LO        0.06   // bare paint luminance where the gates start to fade (dark paint below: untouched)...
            #define PR_LIGHT_HI        0.22   // ...and where they are gone
            #define PR_LIGHT_CONTRAST  1.1    // a light coat's world keeps its own tones (contrast ~1)
            #define PR_LIGHT_LOD       0.8    // and is read this many mips softer

            // The hour's sky, as TimeOfDay.ApplySky hands it to the sky
            // material: the _PSXSky* globals and the lookup itself live in
            // PSXSkyReflect.cginc now (shared with the wet road in PSX/Lit).
            // Included HERE, after the fog/ambient/light uniforms it reads
            // and after this file's LAND_* #defines, which it keeps: its own
            // are #ifndef-guarded defaults.
            #include "PSXSkyReflect.cginc"
            #include "PSXWetLook.cginc"     // (wet-look-1217) _PSXWetLook.y: the coat at every hour and in shade
            #include "PSXCarDrops.cginc"
            #include "PSXCarBeads.cginc"    // (carbeads 12-07) the paint's beads: sky-facing panels, sparks, every distance
            #define PSX_CAR_HAS_MATMASK 1   // (PSXCarDamage.cginc: _CarMatMask is declared above)
            #include "PSXCarDamage.cginc"   // R1a part 2a: the hit on the body (DamageLook)
            // DAMAGE ROUND 2: the panes and the lenses that read as broken, the wheels' rash (PSXCarGlass.cginc)
            #ifdef PSX_CAR_HD
            #define PSX_CAR_TAP(uvq, dx, dy) (tex2Dgrad(_MainTex, uvq, dx, dy).rgb * _Color.rgb)
            #else
            #define PSX_CAR_TAP(uvq, dx, dy) (PSXTexDecode(tex2Dgrad(_MainTex, uvq, dx, dy).rgb, _MainTexRaw) * _Color.rgb)
            #endif
            #include "PSXCarGlass.cginc"
            // THE SNOW at its real size (snowcar-1222): flakes, the settled film, drifts, powder in the wind. A shell with no
            // material mask finds its glass by the sheet, as the glass above does.
            #ifdef PSX_CAR_HD
            float CSGlassTap(float2 uvq) { return GlsIsGlass(tex2Dlod(_MainTex, float4(uvq, 0.0, 3.0)).rgb * _Color.rgb); }
            #else
            float CSGlassTap(float2 uvq) { return GlsIsGlass(PSXTexDecode(tex2Dlod(_MainTex, float4(uvq, 0.0, 0.0)).rgb, _MainTexRaw) * _Color.rgb); }
            #endif
            #include "PSXCarSnow.cginc"
            float _PSXNight;   // (PSXGlobals; snowcar2-1222: the lamps on the snow)
            // The sun's shadow map and the sun in the haze (the DAY PASS,
            // 2026-09-21: PSXSunShadow.cginc). A car under an avenue is
            // dappled with the road it is on, and one in a tunnel is lit by
            // the sky it cannot see no more than the walls are. Off (exactly
            // 1) at night, at dusk and in every scene that set no hour.
            #include "PSXSunShadow.cginc"
            // (cars4 12-23) how far up the sun's ray the car's own body reaches from here (metres): nothing nearer shades it
            #define PSX_OWN_BOX_C float3(0.0, 0.95, 0.0)   // a body's box in its own frame (m, mesh origin on the ground):
            #define PSX_OWN_BOX_H float3(1.05, 1.25, 2.75) //   wider than any shell, nothing else stands inside it
            float PSXCarOwnReach(float3 bpos, float3 L)
            {
                float3 axisLen = float3(length(unity_ObjectToWorld._m00_m10_m20), length(unity_ObjectToWorld._m01_m11_m21),
                                        length(unity_ObjectToWorld._m02_m12_m22));
                float3 d = mul(L, (float3x3)unity_ObjectToWorld) / max(axisLen, 1e-5);
                float3 s = float3(d.x < 0.0 ? -1.0 : 1.0, d.y < 0.0 ? -1.0 : 1.0, d.z < 0.0 ? -1.0 : 1.0);
                float3 t = (PSX_OWN_BOX_H - s * (bpos - PSX_OWN_BOX_C)) / max(abs(d), 1e-4);
                return max(min(t.x, min(t.y, t.z)), 0.0);
            }
            #include "PSXFogRing.cginc"
            #define PSX_FARHAZE_FOG
            #include "PSXFarHaze.cginc"   // no fog brighter than the sky behind it
            #include "PSXArchFlare.cginc"
            #ifdef PSX_CAR_WEAR
            #include "PSXCarWear.cginc"
            #endif

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                float4 rest : TEXCOORD3;    // DAMAGE-1224: a bent body's rest place, scrape (read only under _PSXDentOn)
                float crease : TEXCOORD4;   // ...and how far its metal turned
            #ifdef PSX_CAR_HD
                float4 tangent : TANGENT;   // the OBJ importer's MikkTSpace (tangentImportMode 3), as Blender bakes
            #endif
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 uvw : TEXCOORD0;
                fixed fog : TEXCOORD1;
                float3 wnrm : TEXCOORD2;
                float3 wpos : TEXCOORD3;
                float4 hgt : TEXCOORD4;     // x: metres above the model's ground (mesh y, scaled); yzw: the mesh's own point, before dents (PSXMirrorGlassClip)
                float3 bpos : TEXCOORD5;    // the body's frame, metres (PSXCarDrops)
                float3 bnrm : TEXCOORD6;
            #ifdef PSX_CAR_HD
                float4 wtan : TEXCOORD7;    // world tangent, w = the bitangent's sign (mirror and scale folded in)
            #endif
                float2 scrape : TEXCOORD8;  // DAMAGE-1224: x scraped, y turned
                float3 dpos : TEXCOORD9;    // ...and where the metal is now (car frame, metres: a facet's own normal)
            };

            v2f vert (appdata v)
            {
                v2f o;
                bool bent = _PSXDentOn > 0.5;   // DAMAGE-1224
                o.hgt.yzw = bent ? v.rest.xyz : v.vertex.xyz;
                o.scrape = bent ? float2(v.rest.w, v.crease) : float2(0.0, 0.0);
                v.vertex.xyz = PSXArchFlare(v.vertex.xyz);   // borrowed shell, bigger tyre (ArchFlare.cs)
                v.vertex.xyz = PSXCarDamageVert(v.vertex.xyz);   // R1a part 2a: a dent pushes the skin in
                v.vertex.xyz = PSXWheelBend(v.vertex.xyz);       // DAMAGE-1219: a gouged wheel is bent
                float4 clipPos = UnityObjectToClipPos(v.vertex);
                // round 3, the hole's depth pass: the same pixel, further along its sightline
                if (_PSXHoleMode > 1.5)
                {
                    float3 vp = UnityObjectToViewPos(v.vertex.xyz);
                    vp *= 1.0 + HOLE_DEPTH_M / max(length(vp), 1e-3);
                    if (_PSXHoleMode < 2.5) clipPos = mul(UNITY_MATRIX_P, float4(vp, 1.0));   // (3: its own depth put back, to the bit)
                }

            #ifndef PSX_CAR_HD
                // (the HD tier never snaps or warps: a PS3-PS4 car is still)
                if (_PSXSnap > 0.5 && clipPos.w > 0.0)
                {
                    float2 grid = _ScreenParams.xy * 0.5;
                    float2 ndc = clipPos.xy / clipPos.w;
                    ndc = floor(ndc * grid + 0.5) / grid;
                    clipPos.xy = ndc * clipPos.w;
                }
                float k = lerp(1.0, max(clipPos.w, 1e-4), _Affine);
            #else
                float k = 1.0;
                o.wtan = float4(UnityObjectToWorldDir(v.tangent.xyz) * step(1e-6, dot(v.tangent.xyz, v.tangent.xyz)),
                                v.tangent.w * unity_WorldTransformParams.w);
            #endif
                o.pos = clipPos;
                o.uvw = float3(TRANSFORM_TEX(v.uv, _MainTex) * k, k);

                float3 rawN = UnityObjectToWorldNormal(v.normal);
                float nl2 = dot(rawN, rawN);
                o.wnrm = nl2 > 1e-8 ? rawN * rsqrt(nl2) : float3(0, 1, 0);
                o.wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.hgt.x = v.vertex.y * length(float3(unity_ObjectToWorld._m01, unity_ObjectToWorld._m11, unity_ObjectToWorld._m21));
                float3 axisLen = float3(length(unity_ObjectToWorld._m00_m10_m20), length(unity_ObjectToWorld._m01_m11_m21),
                                        length(unity_ObjectToWorld._m02_m12_m22));
                o.bpos = (bent ? v.rest.xyz : v.vertex.xyz) * axisLen;
                o.dpos = v.vertex.xyz * axisLen;
                o.bnrm = v.normal;

                float dist = length(mul(UNITY_MATRIX_MV, v.vertex).xyz);
                float fogT = saturate((dist - _PSXFogNear) / max(_PSXFogFar - _PSXFogNear, 1.0));
                o.fog = pow(fogT, max(_PSXFogCurve, 1.0));
                return o;
            }

            /// What the sky looks like in direction R — the same lookup and
            /// the same hour tint PSXSky.shader applies, at a blur picked by
            /// the caller (paint is a soft reflection, glass a sharper one).
            /// The body moved verbatim to PSXSkyReflect.cginc (2026-09-21) so
            /// the wet road reflects the same sky; this keeps the name.
            ///
            /// By day (_PSXPaintWorld.x) the land and ground under LAND_TOP
            /// are the sunlit WORLD instead of the fog colour (the WORLD_*
            /// header block): albedo x the light the world gets x the hour's
            /// exposure. The caller's PSXAdaptGain() completes the exposure,
            /// exactly as the world's own PSXExposureGain() is
            /// _PSXExposure x _PSXAdapt. At 0 this is the old lookup bit for bit.
            float4 _PSXPaintWorld;
            float4 _PSXPaintEdge;  // PaintEdge.cs: x on, y 0 the lit paint, 1 its own colour
            float4 _PSXGlassSun;   // GlassSun.cs: x on, y the core's radius, z the halo's reach (radians), w its middle
            float4 _PSXGlassSky;   // GlassSky.cs: x on, y the curve, z the share of the white's lift, w the gain at luminance 1

            float3 SkyIn(float3 R, float lod)
            {
                float3 col = PSXSkyIn(R, lod);
                float day = saturate(_PSXPaintWorld.x);
                if (day > 0.001)
                {
                    float snow = saturate(_PSXPaintWorld.y);
                    float expoW = _PSXToneOn > 0.5 ? _PSXExposure : 1.0;
                    float3 sunC = _PSXLightColor.rgb;
                    float3 groundLight = (_PSXSkyAmbient.rgb + sunC * saturate(_PSXLightDir.y)) * expoW;
                    float3 landLight = (_PSXAmbient.rgb + sunC * WORLD_LAND_SUN) * expoW;
                    float3 ground = groundLight * lerp(WORLD_GROUND, SNOW_GROUND, snow);
                    float3 land = landLight * lerp(WORLD_LAND, SNOW_LAND, snow);
                    float3 world = lerp(land, ground, saturate(-R.y * 4.0));
                    float under = 1.0 - smoothstep(LAND_TOP - LAND_SOFT, LAND_TOP + LAND_SOFT, R.y);
                    col = lerp(col, world, under * day);
                }
                return col;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                PSXCabinClip(i.wpos);
                PSXMirrorGlassClip(i.hgt.yzw);
                if (_PSXInside > 0.5)
                {
                    float3 cp = mul(_PSXCabinW2L, float4(i.wpos, 1.0)).xyz;
                    if (_PSXCabinOn * _PSXCabinOwn < 0.5 || cp.z < _PSXCabinBox.x) discard;
                    if (_PSXDentOn > 0.5 && i.scrape.y > 1.99 && i.scrape.y < 2.99) discard;   // DAMAGE-1224: a bent body's own dark bay is an inside already
                    return fixed4(0.018, 0.018, 0.02, _PSXEmitWrite > 0.5 ? 0.0 : 1.0);
                }
                // round 3: the hole's depth (ColorMask 0; the stencil picks the pixels)
                if (_PSXHoleMode > 1.5) return fixed4(0, 0, 0, 0);
            #ifdef PSX_CAR_HD
                // (a shut line is 2-3 texels at 2048: read a little sharper than the
                // mip the pixel's footprint asks for, so it holds out to the chase
                // camera instead of averaging away a mip early; 16x aniso keeps it clean)
                fixed4 tex = tex2Dbias(_MainTex, float4(i.uvw.xy / i.uvw.z, 0.0, HD_COLOUR_LOD_BIAS)) * _Color;
            #else
                fixed4 tex = PSXMainTex(_MainTex, i.uvw.xy / i.uvw.z) * _Color;
            #endif
                clip(tex.a - _Cutoff);

            #ifdef PSX_PAINT_MIX
                // PAINT MIX (paint-1224): the sheet's paint in another colour. What tools/carmodels/recolour.py bakes into a
                // sheet, done here: the mixed colour times the texel's shade over the sheet's own paint, by the mask's paint
                // channel - so the shut lines and the wear drawn in the sheet stay, and glass, lamps, trim, plates and
                // tyres (outside that channel) never change. A wheel (_Dull) never does. BEFORE the damage: bare metal,
                // scratches, rust and dirt lie over the new paint in their own colours.
                float tintA = 0.0;
                {
                    const float3 LW = float3(0.30, 0.59, 0.11);
                    float fromL = max(dot(_PSXTintFrom.rgb, LW), 1e-4), texL = max(dot(tex.rgb, LW), 1e-5);
                    float shade = texL / fromL;
                    // a stripe or badge painted in another HUE keeps its own colour (a dark seam does not count: too dark to have one)
                    float3 hueFrom = _PSXTintFrom.rgb / fromL, hueOff = abs(tex.rgb / texL - hueFrom);
                    float off = max(hueOff.r, max(hueOff.g, hueOff.b)) / max(1.0, max(hueFrom.r, max(hueFrom.g, hueFrom.b)) / 1.5);
                    // (carfix145, "a white line of paint around the third brake light": the mask is as large as the sheet now and
                    // is read as the sheet is: the same mip on the HD sheet, the 4 x 4 texels behind a texel of the small one)
                #ifdef PSX_CAR_HD
                    float cover = tex2Dbias(_CarMatMask, float4(i.uvw.xy / i.uvw.z, 0.0, HD_COLOUR_LOD_BIAS)).a;
                #else
                    float cover = tex2Dlod(_CarMatMask, float4((floor(i.uvw.xy / i.uvw.z * float2(512.0, 256.0)) + 0.5) / float2(512.0, 256.0), 0.0, 2.0)).a;
                #endif
                    float keep = smoothstep(TINT_HUE_LO, TINT_HUE_HI, off) * smoothstep(0.25, 0.45, shade) * saturate(cover * 4.0 - 3.0);
                    tintA = cover * step(0.5, _PSXTint.w) * (1.0 - _Dull) * (1.0 - keep);
                    // AT AN EDGE a pixel is part paint, part lamp (or seal, or vent), in the sheet and by the filter: tex = cover * paint
                    // + rest. The paint's part takes the new colour, the rest stays as it is. One lerp over the whole pixel kept the
                    // same share of the OLD paint in it: a white line round every lamp of a white car. (Whole paint, 1: as before.)
                    // (a pixel brighter than the paint is lit paint only where it is all paint; at an edge it is chrome)
                    float lit = clamp(shade, 1.0, 1.2) + max(shade - 1.2, 0.0) * saturate(tintA * 16.0 - 15.0);
                    float part = min(shade, tintA * lit);
                    float3 rest = max(tex.rgb - _PSXTintFrom.rgb * part, 0.0) * saturate((1.0 - tintA) * 16.0);
                    tex.rgb = _PSXTint.rgb * (tintA * pow(part / max(tintA, 1e-3), _PSXTintFrom.w)) + rest;
                }
            #endif

                float3 N = normalize(i.wnrm);
                // THE HD CAR TIER: the groove's shape, off the artist's normal map
                // (tangent space, +Y = +V, the convention Unity unpacks), its AO
                // and roughness. 1 / 1 / 0 without the tier, and nothing below changes.
                float hdAO = 1.0, hdRoughK = 1.0, hdRoughLod = 0.0;
            #ifdef PSX_CAR_HD
                {
                    float2 uvHD = i.uvw.xy / i.uvw.z;
                    float3 tn = UnpackNormal(tex2Dbias(_CarHDNormal, float4(uvHD, 0.0, HD_NORMAL_LOD_BIAS)));
                    tn.xy *= HD_NORMAL_GAIN;
                    // A PANE IS SMOOTH (12-23): its bend is the mesh's own normal, never the map's. The map's gentle tilt has
                    // steps of half a degree (8 bits a channel), the pane mirrors the world as sharp as it is drawn, and a
                    // bright cloud in the S13's rear window broke into facets and stair steps along them. With no material
                    // mask the sheet's dark texels are the glass, so there only a tilt too gentle for a groove goes.
                    float pane = 0.0;
                    if (_CarMatMaskOn > 0.5) pane = tex2D(_CarMatMask, uvHD).r;
                    else
                    {
                        float pLum = dot(tex.rgb, float3(0.30, 0.59, 0.11)), pHi = max(tex.r, max(tex.g, tex.b)), pLo = min(tex.r, min(tex.g, tex.b));
                        pane = saturate((GLASS_LUM - pLum) / GLASS_LUM * 4.0) * (1.0 - saturate((pHi - pLo) / max(pHi, GLASS_GREY_FLOOR) * 2.5 - 0.75))
                             * (1.0 - smoothstep(HD_PANE_TILT_LO, HD_PANE_TILT_HI, length(tn.xy)));
                    }
                    tn.xy *= 1.0 - pane;
                    float tl = dot(i.wtan.xyz, i.wtan.xyz);
                    if (tl > 1e-8)
                    {
                        float3 T = i.wtan.xyz - N * dot(i.wtan.xyz, N);
                        float tt = dot(T, T);
                        if (tt > 1e-10)
                        {
                            T *= rsqrt(tt);
                            float3 B = cross(N, T) * (i.wtan.w < 0.0 ? -1.0 : 1.0);
                            N = normalize(T * tn.x + B * tn.y + N * max(tn.z, 1e-3));
                        }
                    }
                    float4 orm = tex2D(_CarHDORM, uvHD);
                    hdAO = orm.r;
                    float rough = smoothstep(HD_ROUGH_LO, HD_ROUGH_HI, orm.g);
                    hdRoughK = lerp(1.0, HD_ROUGH_KEEP, rough);
                    hdRoughLod = HD_ROUGH_LOD * rough;
                }
            #endif
            #ifdef PSX_CAR_WEAR
                // RUST AND PEELING CLEAR COAT (rust154, PSXCarWear.cginc): over the paint, mixed or not, under what a hit does to it
                float wearBare = 0.0, wearRust = 0.0;
                {
                    float2 uvWr = i.uvw.xy / i.uvw.z;
                    float cov = _CarMatMaskOn > 0.5 ? tex2D(_CarMatMask, uvWr).a * (1.0 - _Dull) : 0.0;
                    // how near the glass stands, off the mask's own small mips (the sheet draws a car's sides to scale)
                    float nearG = smoothstep(0.03, 0.30, tex2Dlod(_CarMatMask, float4(uvWr, 0.0, WEAR_GLASS_MIP)).r);
                    float wearH;
                    PSXCarWear(tex.rgb, cov, nearG, i.bpos, normalize(i.bnrm), wearBare, wearRust, wearH);
                    N = WearBump(N, i.wpos, wearH);
                    hdRoughK *= lerp(1.0, WEAR_BARE_COAT, wearBare) * lerp(1.0, 0.25, wearRust);
                }
            #endif
                // R1a PART 2a: THE HIT ON THE BODY (PSXCarDamage.cginc; 0 on a car never hit)
                float dmgAlive = 1.0, dmgMatte = 0.0;
                // DAMAGE ROUND 2: glsFlat = the mirror a break took, glsCave = the cabin through a hole
                float glsFlat = 0.0, glsCave = 0.0;
                float2 uvD = i.uvw.xy / i.uvw.z;
                float3 dbx = ddx(i.bpos), dby = ddy(i.bpos);
                float2 uvDx = ddx(uvD), uvDy = ddy(uvD);
                float3 dentF = cross(ddy(i.dpos), ddx(i.dpos));
                if (_PSXDentOn > 0.5 && i.scrape.y > 0.004)
                {
                    // DAMAGE-1224: creased steel is flats and edges, not a smooth cloth
                    float3 axisD = max(DmgAxes(), 1e-5);
                    float3 fW = mul((float3x3)unity_ObjectToWorld, dentF / axisD);
                    float fl = dot(fW, fW);
                    if (fl > 1e-20)
                    {
                        fW *= rsqrt(fl);
                        if (dot(fW, N) < 0.0) fW = -fW;
                        N = normalize(lerp(N, fW, DENT_FACET * i.scrape.y * step(i.scrape.y, 1.5)));
                    }
                }
                if (_PSXDmgOn > 0.5)
                {
                    float3 dmgCol = tex.rgb;
                    psxDentScrape = i.scrape.x;
                    psxDentLens = step(2.99, i.scrape.y) * saturate(i.scrape.y - 3.0);
                    dmgAlive = PSXCarDamage(dmgCol, N, dmgMatte, i.bpos, i.bnrm, i.uvw.xy / i.uvw.z, _Dull);
                    if (_PSXGlsOn > 0.5)
                        PSXCarGlass2(dmgCol, N, glsFlat, glsCave, i.bpos, i.bnrm, uvD, dbx, dby, uvDx, uvDy,
                                     i.wpos - _WorldSpaceCameraPos);
                    tex.rgb = dmgCol;
                }
                // round 3: the hole's mark - its pixels and nothing else (ColorMask 0, stencil replace)
                if (_PSXHoleMode > 0.5)
                {
                    // (drivers151) 1.25: the panes of a masked shell instead, whole ones only (Drivers.cs draws who sits behind them)
                    if (_PSXHoleMode > 1.1) { if (glsCave > 0.5 || _CarMatMaskOn < 0.5 || tex2Dgrad(_CarMatMask, uvD, uvDx, uvDy).r < 0.5) discard; }
                    else if (glsCave < 0.5) discard;
                    return fixed4(0, 0, 0, 0);
                }
                if (_PSXWheelRash.x > 0.001)
                {
                    float3 rashCol = tex.rgb;
                    PSXWheelRash(rashCol, i.bpos, i.bnrm, uvD, dbx, dby, uvDx, uvDy);
                    tex.rgb = rashCol;
                }
                float3 V = normalize(_WorldSpaceCameraPos - i.wpos);
                float3 L = normalize(_PSXLightDir.xyz);

                // Glass and black trim: the dark AND COLOURLESS pixels of the
                // sheet. A tail lamp is dark too, and so is navy paint, but
                // they have a hue; a window does not.
                float lum = dot(tex.rgb, float3(0.30, 0.59, 0.11));
                float hi3 = max(tex.r, max(tex.g, tex.b)), lo3 = min(tex.r, min(tex.g, tex.b));
                float chroma = (hi3 - lo3) / max(hi3, GLASS_GREY_FLOOR);
                float glass = saturate((GLASS_LUM - lum) / GLASS_LUM) * (1.0 - saturate(chroma * 2.5 - 0.75));
                // MATTE, flagged in the sheet's alpha at one half. The ripped
                // PS1 cars (convert_rip.py) have no cut-out wheel arches: the
                // wells are BLACK PAINT on flat side panels, and by the rule
                // above black is glass, so every arch became a grey mirror. The
                // converter marks the black texels low on the body. Of the
                // other 130 car sheets only the pickup's wheel sheet has any
                // texels in this band (32), on a wheel that is dulled anyway.
                float matte = step(abs(tex.a - 0.5), 0.1);
                glass *= 1.0 - matte;
                glass *= 1.0 - glsFlat;   // a crack, crazed glass, a hole: no mirror
            #ifdef PSX_PAINT_MIX
                glass *= 1.0 - tintA;     // mixed paint is paint, however dark
            #endif
            #ifdef PSX_CAR_WEAR
                glass *= 1.0 - max(wearBare, wearRust);   // ...and so are chalk and rust
            #endif
                // (paintrefl) the material classes: the shell's mask when it has one, the sheet rule's glass otherwise
                float4 mClass = float4(0, 0, 0, 0);
                if (_CarMatMaskOn > 0.5) mClass = tex2D(_CarMatMask, uvD);
                float pr = step(0.5, _PSXPaintRefl);
                float mMetal = 0.0, mTrim = 0.0, mPaint = 0.0;
                if (pr > 0.5)
                {
                    if (_CarMatMaskOn > 0.5)
                    {
                        glass = mClass.r * (1.0 - matte) * (1.0 - glsFlat);
                        mMetal = mClass.g; mTrim = mClass.b; mPaint = mClass.a;
                    }
                    else mPaint = 1.0 - glass;
                    // cars-props-1217 r3: a texel flagged MATTE (alpha one half: the tyre band of a wheel sheet, which
                    // carries no mask) is rubber or bare plastic - unpainted trim, never coated paint, never glass.
                    // (A masked shell's matte texels are already its B class.)
                    if (_CarMatMaskOn < 0.5) { mPaint *= 1.0 - matte; mTrim = max(mTrim, matte); }
                }
                float dull = _Dull;

                // THE ONE LIGHT. A hemisphere ambient — the sky's colour from
                // above, less from the side, least from below — and the sun's
                // lambert with a real terminator: the side that faces the sun
                // is lit, the side that does not is not. The headlights of
                // whoever is behind, and the street lamps overhead, add to
                // the same light.
                float up = N.y;
                float3 sideA = _PSXAmbient.rgb * SIDE_AMBIENT;
                float3 amb = up >= 0.0 ? lerp(sideA, _PSXSkyAmbient.rgb, up)
                                       : lerp(sideA, _PSXAmbient.rgb * UNDER_AMBIENT, -up);
                // Under a roof there is no sky to light the car or to be seen
                // in its lacquer: the ambient and the sky's reflection both
                // answer to the map that looks straight down (1 in the open,
                // and 1 whenever the day pass is off).
                float skyOpen = PSXSkyOpen(i.wpos, N, 0.0);
                // ...and low on the body the car itself hides the sky: the
                // roof-to-sill gradient (not on a wheel, whose mesh is centred
                // on its axle).
                float occ = lerp(lerp(SILL_SKY, 1.0, smoothstep(SILL_LO, SILL_HI, i.hgt.x)), 1.0, dull);
                amb *= PAINT_AMBIENT * skyOpen * occ * lerp(1.0, hdAO, HD_AO_SKY);
                // What the shadow map lets through: the sun's lambert, its
                // glint and the flake's sheen all go with it - a shadowed
                // bonnet has no sun in the lacquer either.
                // (cars4 12-23) not its own body's shade: PSXCarOwnReach (a wheel stands in the arch's, as before)
                if (_PSXShadowParams.x > 0.001 && dull < 0.5) psxCarOwnReach = PSXCarOwnReach(i.bpos, L);
                float sunVis = PSXSunShadow(i.wpos, N, length(_WorldSpaceCameraPos - i.wpos), 0.0);
                float ndl = saturate(dot(N, L)) * sunVis * lerp(1.0, hdAO, HD_AO_SUN);
                // Each lamp table walked ONCE for both what it lights and
                // what it glints (the *Both functions share the distance and
                // attenuation between the two). The glint power doubles on
                // glass, exactly as the sun's does below. With no lamp lit
                // and no beam on - every daylight hour - both tables early-
                // out with exact zeros, and adding a zero changes nothing:
                // the paint is the signed-off paint.
                // (since the night-paint pass: a beam shades the body by N.L, and
                // the glints are each lens's mirror image, as sharp as the finish -
                // THE FINISH below: a clean coat, a dull one, the rain's film)
            #ifdef PSX_CAR_WEAR
                // the coat that is still there keeps its shine (the peeled spots and the rust have none): that contrast is the look
                float shine = max(saturate(_PSXGloss), _PSXWearC.w) * (1.0 - dmgMatte) * (1.0 - wearBare), wetC = saturate(_PSXCarWet);
            #else
                float shine = saturate(_PSXGloss) * (1.0 - dmgMatte), wetC = saturate(_PSXCarWet);
            #endif
                float imgRough = lerp(lerp(lerp(IMG_ROUGH_DULL, IMG_ROUGH_CLEAN, shine), IMG_ROUGH_WET, wetC),
                                      IMG_ROUGH_GLASS, glass);
                imgRough = lerp(imgRough, IMG_ROUGH_WHEEL, dull);
                // the lamps' mirror ray, off the CROWNED normal (IMG_CROWN; not on a
                // wheel, whose mesh is centred on its axle)
                float3 bN = normalize(i.bnrm);
                float3 cE = (i.bpos - CROWN_C) / CROWN_H;
                float3 cT = cE - bN * dot(cE, bN);
                float3 cW = mul((float3x3)unity_ObjectToWorld, cT);
                cW *= length(cT) / max(length(cW), 1e-5);
                float3 Nimg = normalize(N + cW * (IMG_CROWN * (1.0 - dull)));
                float3 Rimg = reflect(-V, Nimg);
                float3 headD, headS, lampD, lampS;
                PSXHeadlightsPaint(i.wpos, N, Rimg, imgRough, headD, headS);
                PSXLampsPaint(i.wpos, N, Rimg, imgRough, lampD, lampS);
                float3 rawLight = amb + _PSXLightColor.rgb * (ndl * PAINT_SUN) + headD;
                // The street lamps light the paint like the sun: before the
                // knee, so a bonnet under a sodium lamp rolls off the same way.
                rawLight += lampD * LAMP_PAINT;
                // THE CAR'S OWN TAIL LAMPS on its bumper, tail panel and boot
                // edge (owner, 2026-10-19; CarLights.OwnSpillBack): the table's
                // tail lamp never lights its own car, so each lens does here.
                if (_PSXOwnLampCol.w > 0.5)
                {
                    float3 across = _PSXOwnLampB.xyz - _PSXOwnLampA.xyz;
                    across *= (_PSXOwnLampCol.w - 1.0) / max(length(across), 0.05);
                    rawLight += (OwnLamp(_PSXOwnLampA, across, i.wpos, N) + OwnLamp(_PSXOwnLampB, across, i.wpos, N)) * _PSXOwnLampCol.rgb;
                }
                // THE COLOUR PASS: every light the paint receives through the
                // hour's exposure, BEFORE the knee - the knee is this paint's
                // own response to light, and it is fed the light the rest of
                // the world gets (exactly 1 with the tone off).
                float expo = PSXExposureGain();
                rawLight *= expo;
                // The knee: the lit side keeps its gradient instead of
                // clipping to one tone, and can go a little over 1 where
                // the sun is full on it.
                float3 light = SUN_KNEE * (1.0 - exp(-rawLight / SUN_KNEE));
                float3 lit = tex.rgb * lerp(light, float3(1, 1, 1), _Emission);
                // the cabin through a hole: its own dim light, never the sun on the pane
                if (glsCave > 0.0)
                    lit = lerp(lit, tex.rgb * (light * 0.45 + amb * (0.9 * expo)), glsCave);

                // THE WORLD IN THE LACQUER: four percent face-on, half at the
                // silhouette (Schlick), more on the glass, a tenth of it on a
                // wheel. What the lacquer reflects it does not let through,
                // so the paint under it gives up the same share.
                float ndv = saturate(dot(N, V));
                float fres = pow(1.0 - ndv, 5.0);
                float envOn = step(0.5, _PSXEnvOn);
                float coatF0 = lerp(COAT_F0, ENV_COAT_F0, envOn), coatFMax = lerp(COAT_FMAX, ENV_COAT_FMAX, envOn);
                // THE FINISH: a clean coat's sheen, dulled by dirt and a tired
                // finish, and the rain's film over any of them.
                // (shine and wetC: read above, with the lamps)
                // the clean coat is the CLEAR coat (the header block): by day, and
                // since the night-paint pass at dusk and night too (CLEAR_NIGHT)
                // (wet-look-1217, PAINT KEEPS ITS COAT) the coat is the finish's, not the probe's: with no world
                // panorama drawn (its first frames, reflections OFF) it mirrors the sky lookup instead of going matte
                float coatAll = step(0.5, _PSXWetLook.y);
                float dayC = lerp(CLEAR_NIGHT, 1.0, saturate(_PSXPaintWorld.x)) * max(envOn, coatAll);
                coatF0 = max(coatF0, lerp(SHINE_F0, CLEAR_F0, dayC) * max(envOn, coatAll));
                coatFMax = max(coatFMax, lerp(SHINE_FMAX, CLEAR_FMAX, dayC) * max(envOn, coatAll));
                float dullK = lerp(DULL_COAT, 1.0, shine);
                // (a film of water is never less of a mirror than the clean coat under it)
                coatF0 = lerp(coatF0 * dullK, max(WET_COAT_F0, coatF0), wetC);
                coatFMax = lerp(coatFMax * dullK, max(WET_COAT_FMAX, coatFMax), wetC);
                // how much of a clear mirror the top of the paint is: clean or wet
                float clearC = max(shine, wetC) * dayC * (1.0 - _Dull);
                float paintLod = lerp(lerp(ENV_PAINT_LOD + DULL_LOD, SHINE_LOD, shine), WET_COAT_LOD, wetC) + hdRoughLod;
                // (paintrefl) a clean coat as sharp as a black car's was; metal sharp; trim soft
                paintLod = lerp(paintLod, min(paintLod, PR_PAINT_LOD + hdRoughLod), pr * shine * mPaint);
                // (paint-1217 r2) ONE CONTINUOUS MIRROR ON LIGHT PAINT: the coat's two brightness gates (darkW's
                // contrast under the pivot, softW's bright-only early rise) cut a pale bonnet's mirror into hard brown
                // islands at the tree outlines - stains. They fade out by how bright the BARE paint is (lightW: 0 on
                // black and dark paint, which keep exactly their look; 1 from a mid paint up), and light paint reads
                // the panorama a little softer (PR_LIGHT_LOD) so the trees stay one soft shape.
                // (rearglass-1223, LAB row "paintedge") by day measured on the brightest channel: a strong red, orange or
                // blue is light paint to the eye and dark by luminance (PaintEdge.cs)
                float paintL = dot(lit, float3(0.2126, 0.7152, 0.0722));
                if (_PSXPaintEdge.x > 0.5)
                {
                    float3 bare = lerp(lit, tex.rgb, _PSXPaintEdge.y);
                    paintL = lerp(paintL, max(bare.r, max(bare.g, bare.b)), saturate(_PSXPaintWorld.x));
                }
                float lightW = coatAll * mPaint * (1.0 - glass) * (1.0 - step(0.5, _PSXCoatR1))
                             * smoothstep(PR_LIGHT_LO, PR_LIGHT_HI, paintL);
                paintLod += PR_LIGHT_LOD * lightW;
                paintLod = lerp(paintLod, PR_METAL_LOD, mMetal);
                paintLod += PR_TRIM_LOD * mTrim;
                float dentC = _PSXDentOn > 0.5 ? saturate(abs(i.scrape.y) * 4.2) * (1.0 - glass) : 0.0;     // DAMAGE-1224 (under 0: a hollow in a side, soft and without facets)
                // (black and grey paint without a class mask counts as glass above: the hollow in a dark door mirrored the horizon as a
                // hard dark patch, 12-25. A hollow is soft on whatever it is)
                float dish = _PSXDentOn > 0.5 ? saturate(i.scrape.y * -4.2) : 0.0;
                dentC = max(dentC, dish);
                paintLod += DENT_MIRROR_LOD * dentC;
                lightW = max(lightW, dentC);     // (dark paint's contrast cut the trees in a dent into hard islands: a dent mirrors as light paint does, one soft shape)
                float glassF0 = lerp(GLASS_F0, ENV_GLASS_F0, envOn), glassFMax = lerp(GLASS_FMAX, ENV_GLASS_FMAX, envOn);
                float3 R = reflect(-V, N);
                float kCoat = coatF0 + (coatFMax - coatF0) * fres;
                float kGlass = glassF0 + (glassFMax - glassF0) * fres;
                float dullR = lerp(1.0, DULL_REFLECT, dull);
                float k = lerp(kCoat, kGlass, glass) * dullR;
                // (the clear coat's softer rise, CLEAR_POW, joins below where the
                // world it mirrors is BRIGHT - the sky, a cloud, a sunlit wall:
                // the part the paint outshines. Where it mirrors a dark wall or the
                // road, Schlick's own rise keeps the paint's colour: at the softer
                // power everywhere the Charger's flank went brick-dark from a rear
                // quarter.)
                float softW = 0.0;
                // The panorama is read where this pixel's own mirror ray meets
                // the world round the car, not at infinity (PSXEnvRay), and no
                // sharper than one pixel's mirror covers (PSXEnvPixelLod).
                float3 Renv = PSXEnvRay(i.wpos, R);
                float envPix = PSXEnvPixelLod(Renv);
                // The sky in the lacquer is the sky: adapted, never exposed
                // (C3), the same as the sky above the car.
                float3 sky = SkyIn(R, lerp(2.5, GLASS_LOD, glass)) * PSXAdaptGain();
                // THE WORLD IN THE LACQUER (2026-10-12, the GT look plan):
                // what CarReflections drew from this car's roof - the road,
                // the trees and buildings, other cars, the sky - as it is on
                // screen, so it stands in for the adapted sky lookup outright.
                // The day's dimming of the sky part below still applies.
                // THE GT4 RETUNE (the header block at ENV_COAT_F0): the paint
                // reads the UPPER hemisphere, with the ground below it grey and
                // dark (a light passes); the glass reads all of it, its darks
                // pushed down; the bright sky in both gets its headroom back.
                float upW = 1.0;
                if (_PSXEnvOn > 0.5)
                {
                    float3 env = PSXEnvIn(Renv, max(lerp(paintLod, ENV_GLASS_LOD + DISH_GLASS_LOD * dish, glass), envPix));
                    float em = max(env.r, max(env.g, env.b));
                    upW = smoothstep(PAINT_UP_LO - DENT_HORIZON * dentC, PAINT_UP_HI + DENT_HORIZON * dentC, R.y);
                    // (wet-look-1217 r3, PAINT KEEPS ITS COAT: the bonnet view) the world between the horizon and
                    // R.y 0.25 was read as "ground", grey and dimmed (PAINT_LOW_WORLD) - and a bonnet seen from its
                    // own lens a hand over the cowl mirrors exactly that band: the tree line and the bright gap of
                    // the road ahead. The bonnet came out flat dark grey with one faint blue smudge where a ray
                    // reached the sky (slides 2, 12, 13), while the roof and boot in the chase view (rays well up)
                    // mirrored the trees. A clean or wet coat now mirrors the world down to the horizon; only below
                    // it does the ground's grey take over.
                    if (coatAll > 0.5) upW = lerp(upW, smoothstep(-0.10 - DENT_HORIZON * dentC, 0.02 + DENT_HORIZON * dentC, R.y), clearC * (1.0 - glass));
                    float hdrRise = ENV_HDR * smoothstep(ENV_HDR_LO, 1.0, em) * upW;
                    float hdr = 1.0 + hdrRise;
                    float hdrP = 1.0 + hdrRise * lerp(1.0, CLEAR_HDR, clearC);   // (the paint's: CLEAR_HDR)
                    float lumE = dot(env, float3(0.2126, 0.7152, 0.0722));
                    // the world below the horizon, dark under the car itself
                    float lowShade = 1.0;
                    if (R.y < -1e-3 && _PSXEnvEye.w > 0.001)
                    {
                        float3 eo = i.wpos - _PSXEnvEye.xyz;
                        float tRoad = max((-_PSXEnvEye.w - eo.y) / R.y, 0.0);
                        lowShade = lerp(PAINT_LOW_SHADOW, 1.0,
                                        smoothstep(PAINT_FOOT_IN, PAINT_FOOT_OUT, length(eo.xz + R.xz * tRoad)));
                    }
                    float3 lowWorld = lerp(lumE.xxx, env, PAINT_LOW_SAT) * (PAINT_LOW_WORLD * lowShade);
                    float3 low = lerp(lowWorld, env, smoothstep(LOW_GLOW_LO, LOW_GLOW_HI, em));
                    // the clear coat's darks (CLEAR_CONTRAST): only under the pivot
                    // (wet-look-1217, PAINT KEEPS ITS COAT) the darks are pushed down under a pivot that follows
                    // the world round the car: a fixed 0.35 put a whole forest, an overcast or a dusk panorama under
                    // it and crushed the coat's world to nothing - a black car went matte in the shade. Now the pivot
                    // is the panorama's own mean brightness about this ray (its top mips), so in the trees the trunks
                    // stay dark and the gaps bright, and in the open nothing changes (the mean is over 0.35 there).
                    float pivot = CLEAR_PIVOT;
                    if (coatAll > 0.5)
                    {
                        float3 envMean = PSXEnvIn(Renv, 5.0);
                        pivot = clamp(dot(envMean, float3(0.2126, 0.7152, 0.0722)) * 1.1, 0.05, CLEAR_PIVOT);
                    }
                    float darkW = min(pow(max(lumE, 1e-4) / pivot, lerp(lerp(CLEAR_CONTRAST, PR_PAINT_CONTRAST, pr * mPaint), PR_LIGHT_CONTRAST, lightW) - 1.0), 1.0);
                    float3 envPaint = lerp(low, env * (hdrP * lerp(1.0, darkW, clearC)), upW);
                    // (wet-look-1217) "bright" is bright for this place too: the same pivot scales the soft rise's band
                    float brightK = pivot / CLEAR_PIVOT;
                    // (paint-1217 r2) on light paint the same k for a dark and a bright texel at the same angle
                    softW = clearC * upW * lerp(smoothstep(CLEAR_BRIGHT_LO * brightK, CLEAR_BRIGHT_HI * brightK, lumE), 1.0, lightW);
                    // (on the luminance, so a blue sky goes dark navy and a
                    // cloud or a gap in the canopy stays a bright streak)
                    float3 envGlass = env * (pow(saturate(lumE), GLASS_CONTRAST - 1.0) * GLASS_GAIN * hdr);
                    // (rearglass-1223, LAB row "glasssky") by day a small cloud was a white cut-out in a black pane: the sky
                    // above the horizon under a curve near its own (GlassSky.cs)
                    if (_PSXGlassSky.x > 0.5)
                        envGlass = lerp(envGlass, env * (pow(max(lumE, 1e-4), _PSXGlassSky.y) * _PSXGlassSky.w * (1.0 + hdrRise * _PSXGlassSky.z)),
                                        saturate(_PSXPaintWorld.x) * upW);
                    // (paintrefl) bright metal mirrors the whole world, its own darks and brights as they are
                    envPaint = lerp(envPaint, env * hdr, mMetal);
                    sky = lerp(sky, lerp(envPaint, envGlass, glass), ENV_MIX);
                }
                if (softW > 0.001)
                    k = lerp(lerp(kCoat, coatF0 + (coatFMax - coatF0) * pow(1.0 - ndv, CLEAR_POW), softW), kGlass, glass) * dullR;
                // (paintrefl) metal a bright mirror, trim nearly none
                k = lerp(k, max(k, PR_METAL_K * dullR), mMetal * (1.0 - glass));
                k *= lerp(1.0, PR_TRIM_K, mTrim);
                // (HD: a rough texel - a groove's floor, rubber, a seal - loses its lacquer)
                k *= hdRoughK * (1.0 - 0.25 * dentC);
                // ...except by day (2026-10-01): the paint under it is exposed
                // (0.55 at a clear noon) and a full-brightness sky over an
                // exposed panel is the white wash on every roof and boot.
                // Half the exposure gap (DAY_SKY_EXPOSE); the world part of
                // the lookup is already exposed and is not dimmed twice.
                float dayW = saturate(_PSXPaintWorld.x);
                if (dayW > 0.001 && _PSXToneOn > 0.5)
                {
                    float skyPart = smoothstep(LAND_TOP - LAND_SOFT, LAND_TOP + LAND_SOFT, R.y);
                    // (a clear coat: the sky at its own brightness, CLEAR_SKY_EXPOSE)
                    float skyExpose = lerp(DAY_SKY_EXPOSE, CLEAR_SKY_EXPOSE, clearC * (1.0 - glass));
                    sky *= lerp(1.0, lerp(1.0, _PSXExposure, skyExpose), skyPart * dayW);
                }
                // The flake under the lacquer tints its share; glass does not,
                // and a clear coat hardly (CLEAR_TINT).
                float3 body = saturate(tex.rgb * 1.6);
                float3 tint = lerp(float3(1, 1, 1), body, lerp(PAINT_METALLIC, CLEAR_TINT, clearC) * (1.0 - glass) * (1.0 - mMetal));
                // (the world panorama already shows a roof over the car, so
                // the sky-openness guess is not laid over it as well)
                // The sky in the lacquer is occluded low on the body like the
                // sky light (paint only: the glass sits up top anyway).
                // (the world BELOW the horizon is not the sky: the fall-off down
                // the body is the sky's, so it goes on the upper half only)
                float3 refl = sky * tint * (k * (_PSXEnvOn > 0.5 ? 1.0 : skyOpen)
                                              * lerp(lerp(occ, 1.0, glass), 1.0, envOn * (1.0 - upW)))
                           * lerp(1.0, hdAO, HD_AO_REFLECT);

                // THE SUN: a glint a few degrees across in the lacquer - a
                // spark on a curve, nothing at all across a flat roof - and
                // under it the flake's broad sheen, weak and paint-coloured.
                float3 H = normalize(L + V);
                float ndh = saturate(dot(N, H));
                float glint = pow(ndh, SUN_GLINT_POW * (1.0 + glass)) * SUN_GLINT * (1.0 + glass * 0.8) * hdRoughK;
                // (glasssun-1224, LAB row "glasssun") THE SUN IN THE GLASS by day: that power is 15 degrees of mirror wide, a
                // fifth of a rear window. A small core where the panorama has the sun (Renv, the ray it is read with: one
                // sun, not two) and a faint halo close round it (GlassSun.cs).
                if (_PSXGlassSun.x > 0.5)
                {
                    float gsFoot = 0.5 * length(fwidth(Renv));
                    float gsW = glass * dayW;
                    if (gsW > 0.004)
                    {
                        float3 gsD = Renv - L;
                        float gsA = dot(gsD, gsD);   // (the angle squared, near the sun)
                        float gsC = _PSXGlassSun.y * _PSXGlassSun.y * 0.2025 + 1e-10;
                        float gsS = gsC + gsFoot * gsFoot * (GSUN_FOOT * GSUN_FOOT);
                        float gsQ = 1.0 + gsA / (_PSXGlassSun.z * _PSXGlassSun.z);
                        float gsun = GSUN_CORE * min(1.0, GSUN_SPREAD * gsC / gsS) * exp(-0.5 * gsA / gsS) + _PSXGlassSun.w / (gsQ * sqrt(gsQ));
                        if (_PSXEnvOn > 0.5)
                            gsun *= smoothstep(GSUN_SEEN_LO, GSUN_SEEN_HI, dot(PSXEnvIn(L, GSUN_LOD), float3(0.2126, 0.7152, 0.0722)));
                        glint = lerp(glint, gsun * hdRoughK, gsW);
                    }
                }
                float sheen = pow(ndh, FLAKE_POW) * FLAKE_SHEEN * (1.0 - glass) * step(0.0001, ndl);
                float dullSpec = lerp(1.0, DULL_SPEC, dull);
                float3 hi = _PSXLightColor.rgb * ((glint + sheen * body) * dullSpec * sunVis);
                // A glint is the sun's or a lamp's light: exposed like it.
                hi *= expo;
                // THE LAMPS IN THE LACQUER (the night-paint pass): each street
                // lamp's, tail lamp's and aimed beam's LENS, mirrored - its image
                // at the lens's own brightness (LAMP_IMAGE, HEAD_IMAGE) times what
                // this coat reflects here (k: the clean, dull or wet coat, the
                // glass, a wheel's tenth), as sharp as the finish (imgRough). Added
                // where the sun's glint is, so the shoulder below rolls it off. A
                // hot image's core goes toward white, as an over-exposed lamp does
                // on film: rolled off on its brightest channel alone, a halogen
                // image keeps its hue and reads as a beige patch, only smaller.
                float3 lampGlint = (lampS * LAMP_IMAGE + headS * HEAD_IMAGE) * (k * expo);
                float imgTop = max(lampGlint.r, max(lampGlint.g, lampGlint.b));
                lampGlint = lerp(lampGlint, imgTop.xxx, IMG_WHITE * smoothstep(1.0, 4.0, imgTop));
                hi += lampGlint;
                // (rearglass-1223, LAB row "lampstreak") the street lamps' soft streaks in the film on the GLASS, wet
                // night or dry (on a dry one the table above holds no street lamp, so a pane showed none). Glass only: the
                // material mask says where; a shell without one: the sheet rule's glass, above the belt and not on the roof.
                // Not from inside: his own panes in the cockpit view are a hand to two metres from the eye.
                if (_PSXLampStreak.x > 0.5 && _PSXGlintCount > 0.5)
                {
                    float foot = 0.5 * length(fwidth(Rimg));
                    float pane = glass * (1.0 - dull) * skyOpen;
                    if (_CarMatMaskOn < 0.5) pane *= smoothstep(0.75, 0.95, i.hgt.x) * (1.0 - smoothstep(0.80, 0.92, N.y));
                    pane *= saturate(dot(N, V) * 8.0) * smoothstep(STREAK_IN, STREAK_OUT, length(_WorldSpaceCameraPos - i.wpos));
                    if (pane > 0.004) hi += PSXLampStreaks(i.wpos, Nimg, V, foot) * (pane * expo);
                }

                k *= 1.0 - glsFlat;
                refl *= 1.0 - glsFlat;
                hi *= 1.0 - glsFlat * 0.6;
                hi *= lerp(1.0, PR_TRIM_SPEC, mTrim);
                // (tools: every reflection off - the "never darker" measure's reference)
                if (_PSXPaintProbe > 0.5) { k = 0.0; refl = 0.0; hi = 0.0; lampGlint = 0.0; }
                float3 col = lit * (1.0 - k) + refl;
                // (paintrefl) PAINT: the clear coat's reflection sits on top of the colour. Where what it mirrors
                // is brighter than the paint it covers it shows (the sky, a cloud, a sunlit wall, the horizon's
                // step across a door - on a black car all of it); where it is darker the paint keeps its colour
                // instead of going grey. Never under the bare paint, per channel.
                float give = _PSXCoatR1 > 0.5 ? 0.8 : PR_GIVE;
                float3 coatFloor = lit * (1.0 - k * give) + refl;
                col = lerp(col, coatAll > 0.5 ? coatFloor : max(col, lit), mPaint * (1.0 - glass));
                col += hi;

                // THE RAIN AND SNOW ON THE BODY (PSXCarDrops.cginc). Water is
                // a little lens: the paint deeper under a bead, a dark rim,
                // the sky in its dome and one glint where it faces the light.
                // Snow is white in the light the paint gets. Not on a wheel.
                // (carbeads 12-07, PSXCarBeads.cginc: _PSXCarBeads.x 1) the PAINT's beads drawn by the new model,
                // from the rain falling OR the film it left (none on a dry car); the glass keeps this block as it was
                float cbOn = step(0.5, _PSXCarBeads.x) * step(_PSXCarDrops2Off.x, 0.5);
                float cbAmt = cbOn * saturate(max(_PSXCarDrops.x, saturate(_PSXCarWet))) * (1.0 - saturate(_PSXCarDrops.y));
                float3 cbSpark = float3(0.0, 0.0, 0.0);
                float3 cbDbg = float3(0.0, 0.0, 0.0);
                float cbRim = 0.0;   // (carbeads) the beads' rims on light paint: laid on the picture after the shoulder
                // (snowcar-1222) the new snow is laid on the picture, after the shoulder; the old block then draws no snow
                float snowNew = step(0.5, _PSXCarSnow.x) * step(0.002, _PSXCarDrops.y);
                float snowOld = _PSXCarDrops.y * (1.0 - snowNew);
                if (_PSXCarDrops.x + snowOld + cbAmt > 0.002)
                {
                    float3 colIn = col;
                    float3 axisL = float3(length(unity_ObjectToWorld._m00_m10_m20), length(unity_ObjectToWorld._m01_m11_m21),
                                          length(unity_ObjectToWorld._m02_m12_m22));
                    float3 downB = normalize(mul((float3x3)unity_WorldToObject, float3(0, -1, 0)) * axisL);
                    float snowH;
                    float hW = CarDropsH(i.bpos, normalize(i.bnrm), downB, _PSXCarWind.xyz,
                                         saturate(N.y), saturate(_PSXCarWind.w), snowH) * (1.0 - dull);
                    snowH *= 1.0 - dull;
                    // (derivatives in uniform flow: the branch is on a global)
                    float2 gradD = float2(ddx(hW), ddy(hW)) / max(fwidth(hW), 1e-3);
                    float coverD = smoothstep(0.0, 0.12, hW);
                    float edgeD = 1.0 - smoothstep(0.05, 0.55, hW);
                    float glintD = pow(saturate(-gradD.y * 0.7 + gradD.x * 0.3), 6.0) * smoothstep(0.25, 0.6, hW);
                    // (RAINGLASS) the whole bead no longer darkened like a spot of dirt: its rim is (below)
                    float darkD = _PSXCarDrops.z > 0.5 ? lerp(0.04, 0.22, edgeD) : lerp(0.18, 0.45, edgeD);
                    // (sprayfix CARDROPS2; the owner: "weird shadow dots on car in shade") a bead is a lens of
                    // the paint under it, not a spot of dirt: in shade, with nothing to glint, it must not
                    // read as a dark speck - its darkening is a faint third of the old, and only where
                    // there is light to balance it (the sky's dome term below adds that light back)
                    if (_PSXCarDrops2Off.x < 0.5)
                        darkD *= 0.3 * saturate(dot(sky + (headD + lampD) * expo, float3(0.30, 0.59, 0.11)) * 4.0);
                    col = col * (1.0 - coverD * darkD)
                        + coverD * (1.0 - edgeD) * sky * lerp(0.16, 0.30, glass)
                        + glintD * (sky * 0.6 + (_PSXLightColor.rgb * (0.35 * sunVis) + (headD + lampD) * DROP_LAMP) * expo);
                    // (RAINGLASS, Rain2.CarGlass) every bead holds a bright point of the light
                    // round it near its upper edge and a dark rim - so the glass and the paint
                    // read as beaded from the chase camera by day and under street lamps.
                    // A bead under about a pixel gives its average instead (no sparkle crawl).
                    if (_PSXCarDrops.z > 0.5 && _PSXCarDrops.x > 0.002)
                    {
                        float2 up2; float pxR;
                        float4 bl = CarBeadLens(i.bpos, normalize(i.bnrm), downB, saturate(_PSXCarWind.w), glass, up2, pxR);
                        float lens = bl.x * saturate(1.0 - dull * 3.0)    // (not on a wheel: its tyre would sparkle - nor on the
                                   * lerp(1.0, smoothstep(0.55, 0.80, i.hgt.x), glass);   // dark rubber low on a body whose wheels are its own texels)
                        float resolved = saturate((pxR - 0.8) / 1.6);
                        float pt = 1.0 - smoothstep(0.0, 0.38, length(bl.yz - up2 * 0.45));
                        float ring = smoothstep(0.55, 0.95, length(bl.yz)) * step(0.001, lens);
                        float3 lightIn = sky * lerp(0.7, 1.1, glass) + (_PSXLightColor.rgb * (0.55 * sunVis) + (headD + lampD) * 1.6) * expo;
                        float spot = lerp(smoothstep(0.0, 0.2, lens) * 0.16, pt * step(0.001, lens), resolved);
                        if (_PSXRain2Glass3.x > 0.5)   // (RAINGLASS2) the sky soft over the bead's top, points only from real lights
                            col = CarBeadShade2(col, bl, up2, lens, resolved, glass, sky, (_PSXLightColor.rgb * (0.55 * sunVis) + (headD + lampD) * 1.6) * expo);
                        else
                        col = col * (1.0 - ring * resolved * lerp(0.16, 0.45, glass)) + lightIn * spot * lerp(0.45, 1.0, glass);
                    }
                    float flake = smoothstep(0.05, 0.35, snowH);
                    col = lerp(col, light * 0.92, flake * 0.92);
                    if (cbOn > 0.5)
                    {
                        // THE BEAD PLANE: the panel's projection (CarDropsH's, by its largest axis) and its axes in
                        // the world, square to the panel (the geometric normal: beads sit on the panel, not in a groove)
                        float3 bnB = normalize(i.bnrm);
                        float3 abB = abs(bnB);
                        float topB = step(abB.x, abB.y) * step(abB.z, abB.y);
                        float sideB = (1.0 - topB) * step(abB.z, abB.x);
                        float endB = 1.0 - topB - sideB;
                        float2 qb = i.bpos.xz * topB + i.bpos.zy * sideB + i.bpos.xy * endB;
                        float3 Np = normalize(i.wnrm);
                        float3 Tb = unity_ObjectToWorld._m00_m10_m20 * (topB + endB) + unity_ObjectToWorld._m02_m12_m22 * sideB;
                        float3 Bb = unity_ObjectToWorld._m02_m12_m22 * topB + unity_ObjectToWorld._m01_m11_m21 * (sideB + endB);
                        Tb -= Np * dot(Tb, Np);
                        Tb *= rsqrt(max(dot(Tb, Tb), 1e-8));
                        Bb -= Np * dot(Bb, Np) + Tb * dot(Bb, Tb);
                        Bb *= rsqrt(max(dot(Bb, Bb), 1e-8));
                        // the pixel's footprint on the panel (m): both axes, not the long one alone (THE CAUSE)
                        float2 jx = ddx(qb), jy = ddy(qb);
                        float detJ = jx.x * jy.y - jy.x * jx.y;
                        float aPx = max(abs(detJ), 1e-12);
                        float pxLen = sqrt(aPx);
                        float detS = detJ >= 0.0 ? max(detJ, 1e-12) : min(detJ, -1e-12);
                        float2x2 Jinv = float2x2(jy.y, -jy.x, -jx.y, jx.x) / detS;
                        // WHERE: the PAINT that faces the sky (the sides, the glass, trim and wheels keep the block above
                        // exactly as it was - and cost nothing more: the rest is skipped there, the derivatives are taken)
                        float skyK = smoothstep(CB_SKY_LO, CB_SKY_HI, Np.y);
                        float paintB = pr > 0.5 ? mPaint : 1.0 - glass;   // the shell's paint class, or the old rule's not-glass
                        float whereB = skyK * paintB * (1.0 - dull);
                        if (whereB > 0.001)
                        {
                        // WHICH: CD2's own small beads - its cell, sizes, share and life - from the rain falling OR the film
                        // it left; with no rain falling they stay put and shrink as the car dries
                        float windB = saturate(saturate(_PSXCarWind.w) * 1.5);
                        float densB = cbAmt * lerp(0.60, 0.45, windB);
                        float dryB = max(step(_PSXCarDrops.w, -0.5), 1.0 - saturate(_PSXCarDrops.x * 4.0));
                        float keepB = (1.0 - cd2Wipe) * whereB;
                        float oneB = step(0.5, _PSXCarBeads.y);   // the first round's sampling (the bench's shimmer A/B only)
                        // THE LIGHTS, the same in every bead: the sun, the lamp table (one direction, the brightest wins), the
                        // beams of a car behind (from about the eye), the sky above (broad); where each spark sits in a bead
                        float3 dirL, colL;
                        CBLamps(i.wpos, dirL, colL);
                        float3 Ls = normalize(_PSXLightDir.xyz);
                        float3 sunI = _PSXLightColor.rgb * (sunVis * expo * CB_GAIN_SUN) * saturate(dot(Ls, Np) * 4.0 + 0.6);
                        float3 lampI = colL * (expo * CB_GAIN_LAMP) * saturate(dot(dirL, Np) * 4.0 + 0.6);
                        float3 headI = headD * (expo * CB_GAIN_HEAD);
                        float3 skyI = _PSXSkyAmbient.rgb * (expo * skyOpen * CB_GAIN_SKY);
                        float3 sS = CBSparkAt(normalize(Ls + V), Tb, Bb, Np, V);
                        float3 sL = CBSparkAt(normalize(dirL + V), Tb, Bb, Np, V);
                        float3 sH = CBSparkAt(V, Tb, Bb, Np, V);
                        float3 sK = CBSparkAt(normalize(float3(0.0, 1.0, 0.0) + V), Tb, Bb, Np, V);
                        // THE LEVELS, by how far the pixel's one-pixel tent reaches across the panel (per grid axis, in cells):
                        // level 0 (7 mm cells) while its 3 x 3 cells hold every bead the tent can touch (under 0.85 of a cell),
                        // level 1 (14 mm, the same water as a quarter as many beads) to 1.7, then the cells' mean - weights, no switch
                        float2 extB = float2(abs(jx.x) + abs(jy.x), abs(jx.y) + abs(jy.y)) / CB_CELL;
                        float ext0 = max(extB.x, extB.y);
                        float w1 = smoothstep(0.65, 0.85, ext0) * (1.0 - oneB);
                        float wAvg = oneB > 0.5 ? smoothstep(0.7, 2.0, pxLen / CB_CELL) : smoothstep(1.10, 1.70, ext0);
                        // (dots-1225, NO DOTS in PSXCarBeads.cginc) a bead too small to see: its rim is the mean; so are its spark and
                        // mirror on light paint, and on any paint with no rain falling (there the lamps' and beams' stay)
                        float lightB = smoothstep(CB_LIGHT_LO, CB_LIGHT_HI, dot(tex.rgb, float3(0.30, 0.59, 0.11))) * (1.0 - oneB);
                        float3 seeB = float3(1.0, max(lightB, dryB), lightB) * (step(0.5, _PSXCarBeads.z) * (1.0 - oneB));
                        float2 bd0 = float2(0.0, 0.0), bd1 = float2(0.0, 0.0);
                        float4 sp0 = float4(0.0, 0.0, 0.0, 0.0), sp1 = float4(0.0, 0.0, 0.0, 0.0);
                        float4 best0 = float4(0.0, 0.0, 0.0, 0.0), best1 = float4(0.0, 0.0, 0.0, 0.0);
                        if (w1 < 0.999 && wAvg < 0.999)
                            CBLevel(qb, CB_CELL, 1.7, densB, dryB, 1.0, oneB, Jinv, pxLen, sS.xy, sL.xy, sH.xy, sK.xy, seeB, bd0, sp0, best0);
                        if (w1 > 0.001 && wAvg < 0.999)
                            CBLevel(qb, CB_CELL * 2.0, 5.3, densB, dryB, 0.0, 0.0, Jinv, pxLen, sS.xy, sL.xy, sH.xy, sK.xy, seeB, bd1, sp1, best1);
                        float2 bdR = lerp(bd0, bd1, w1) * keepB;   // (an energy: a splat may hold over a pixel's worth)
                        float2 bdB = saturate(bdR);
                        float4 spB = lerp(sp0, sp1, w1) * keepB;
                        // the bead with the most of this pixel (level 0), drawn large: its dome's normal here and water's Fresnel
                        float rB = max(best0.z, 1e-6);
                        float2 pB = best0.xy / rB;
                        float plB = length(pB);
                        float rPx = best0.z / pxLen;
                        float resB = (oneB > 0.5 ? smoothstep(0.6, 1.4, rPx) : smoothstep(1.2, 2.4, rPx)) * (1.0 - w1);
                        float covB = saturate(best0.w * keepB);
                        float2 pcB = pB / max(plB, 1.0);
                        float3 nbW = normalize(Np * sqrt(max(1.0 - CB_SIN_EDGE * CB_SIN_EDGE * dot(pcB, pcB), 0.0))
                                             + (Tb * pcB.x + Bb * pcB.y) * CB_SIN_EDGE);
                        float fB = 1.0 - saturate(dot(nbW, V));
                        float FB = CB_WATER_F0 + (1.0 - CB_WATER_F0) * fB * fB * fB * fB * fB;
                        // what it mirrors: the world along its own normal (drawn large), or about halfway between the
                        // sky and the panel's own mirror (its mean, under a pixel); below the horizon the road, dark
                        float3 RbU = normalize(lerp(normalize(Np + R), reflect(-V, nbW), resB));
                        float lodB = lerp(6.0, clamp(log2(163.0 / max(rPx, 0.5)), 2.0, 6.0), resB);
                        float3 envB;
                        if (_PSXEnvOn > 0.5) envB = PSXEnvIn(RbU, lodB);
                        else envB = SkyIn(RbU, 2.5) * PSXAdaptGain();
                        envB *= lerp(0.25, 1.0, smoothstep(-0.12, 0.08, RbU.y));
                        // THE COAT'S RULE (PC102): a bead drawn large shows its own mirror only where that is brighter than
                        // what is already there (the sky's crescent on a dark coat, a lamp's image); under a pixel its mean light
                        // goes on top; past 1.7 cells the cells' mean (the same light per square metre)
                        float rMean = CB_CELL * 0.5 * (CD2_RS_MIN + CD2_RS_MAX);
                        float areaB = saturate(densB * (1.0 - cd2Wipe)) * whereB * 0.75 * 3.14159 * rMean * rMean / (CB_CELL * CB_CELL);
                        // (dots-1225) the share of that mean the beads left out above owe the panel, as seeB
                        float3 oweB = seeB * (1.0 - smoothstep(CB_SEE_LO, CB_SEE_HI, rMean / pxLen));
                        float3 colNew = col;
                        float3 mirB = colIn * (1.0 - FB) + envB * FB;
                        colNew = lerp(colNew, max(colNew, mirB), covB * resB);
                        colNew += envB * (CB_AVG_REFL * (bdR.x * (1.0 - resB) + areaB * oweB.y));
                        colNew = lerp(colNew, col + envB * (CB_AVG_REFL * areaB), wAvg);
                        // THE RIM, on light paint (a spark cannot read on white): the steep dome mirrors the dark street and
                        // traps the light it lets in; dark and saturated paint keep the never-darker look (the first round's).
                        // Laid on the PICTURE, after the shoulder and the coat's dry floor below: a white car sits on the
                        // shoulder, where a darker radiance barely moves the picture, and the floor (the coat never under
                        // the bare paint) would lift it back - the rim is the water's, not the coat's
                        // THE SPARKS: each bead's, through the tent (steady under motion), or their mean
                        float3 spark = sunI * (sS.z * spB.x) + lampI * (sL.z * spB.y) + headI * (sH.z * spB.z) + skyI * (sK.z * spB.w);
                        float areaS = areaB * CB_SPARK * CB_SPARK, areaK = areaB * CB_SPARK_SKY * CB_SPARK_SKY;
                        float3 avgDay = sunI * (sS.z * areaS) + skyI * (sK.z * areaK), avgLamp = (lampI * sL.z + headI * sH.z) * areaS;
                        spark = lerp(spark + avgDay * oweB.y + avgLamp * oweB.z, avgDay + avgLamp, wAvg);
                        colNew += spark;
                        // the glass keeps its own beads (the block above)
                        col = lerp(colNew, col, glass);
                        cbSpark = spark * (1.0 - glass);
                        cbRim = saturate(CB_RING * lightB * lerp(saturate(bdB.y + areaB * CB_RING_MEAN * oweB.x), areaB * CB_RING_MEAN, wAvg)) * (1.0 - glass);
                        cbDbg = float3(lerp(bdB.x, areaB, wAvg) * (1.0 - glass), dot(cbSpark, float3(0.30, 0.59, 0.11)), skyK);
                        }
                    }
                }
                // THE EMITTER MASK (PSXTone.cginc): the GLINTS are light
                // sources - the soft halation the owner signed off round
                // "lamps and glints" - and neither the paint under them nor
                // the flake's broad sheen is.
                float emit = PSXEmitShare(_PSXLightColor.rgb * (glint * dullSpec * sunVis) * expo + lampGlint + cbSpark, col);

                // THE SHOULDER, on the brightest channel so the hue holds:
                // a white car in full sun keeps its shape instead of clipping.
                // THIS IS THE PAINT'S ONE CURVE, tone on or off (the colour
                // pass): the one tone curve the lit world ends in (PSXTone)
                // is NOT laid over it as well. Measured with the paint-glow
                // check (2026-09-29): with PSXTone in its place a white car in
                // full sun had 13-43% of its paint over 0.90 on the display
                // (p99 up to 0.954) against 0-17% (p99 0.92) - the "white
                // glow" the owner rejected in the fourth cut. So the paint
                // keeps the roll-off it was signed off with, fed the hour's
                // exposure like everything else.
                float top = max(col.r, max(col.g, col.b));
                float shoulderS = 1.0;
                if (top > PAINT_TOE)
                {
                    float span = PAINT_MAX - PAINT_TOE;
                    float rolled = PAINT_TOE + span * (1.0 - exp(-(top - PAINT_TOE) / span));
                    shoulderS = rolled / top;
                    col *= shoulderS;
                }
                // (paintrefl) the shoulder keeps the hue by scaling all three channels by the brightest one's
                // roll-off, so a reflection that lifts one channel would pull the others under the bare paint:
                // a dry clean coat stays at or over the bare paint through the shoulder too (rain keeps its beads)
                if (pr * mPaint * (1.0 - glass) > 0.001 && _PSXCarDrops.x + snowOld <= 0.002)
                {
                    float tl = max(lit.r, max(lit.g, lit.b));
                    float3 ls = lit;
                    if (tl > PAINT_TOE)
                        ls *= (PAINT_TOE + (PAINT_MAX - PAINT_TOE) * (1.0 - exp(-(tl - PAINT_TOE) / (PAINT_MAX - PAINT_TOE)))) / tl;
                    // (paint-1217) the floor is the coat's trade on the rolled paint, the mirror on top as rolled
                    float3 lsFloor = coatAll > 0.5 ? ls * (1.0 - k * give) + refl * shoulderS : ls;
                    col = lerp(col, max(col, lsFloor), mPaint * (1.0 - glass));
                }
                // (carbeads) THE RIMS of the beads on light paint, on the picture (see THE RIM in the drop block)
                col *= 1.0 - cbRim;
                // THE SNOW ON THE CAR (snowcar-1222, PSXCarSnow.cginc): white in the light this panel gets, through the paint's
                // own shoulder, over everything the lacquer shows; not on a wheel (its mesh turns).
                float snowA = 0.0;
                if (snowNew > 0.5 && dull < 0.5)
                {
                    float3 downS = mul((float3x3)unity_WorldToObject, float3(0, -1, 0));
                    downS *= rsqrt(max(dot(downS, downS), 1e-8));
                    float3 sAlb; float sRel;
                    PSXCarSnowAt(i.bpos, normalize(i.bnrm), normalize(i.wnrm), dbx, dby, uvD, uvDx, uvDy, glass, hdAO, downS,
                                 _PSXCarWind, _PSXCarRun, L, sunVis * saturate(dot(_PSXLightColor.rgb, float3(0.5, 0.5, 0.5))), snowA, sAlb, sRel);
                    snowA *= 1.0 - glsCave;
                    float3 sLight = light;
                    [branch] if (_PSXCarSnow.x > 1.5 && _PSXNight > 0.01)
                    {
                        // (snowcar2-1222, "carsnowlamp") UNDER A STREET LAMP SNOW IS THE LAMP'S COLOUR. The paint's light at night is
                        // one part the lamp's and one part a blue-grey sky's, and the snow's own white leans cool: it lay grey on
                        // the car in an amber street. Snow scatters all that reaches it, the lamp's most; its white is neutral then.
                        float nK = saturate(_PSXNight);
                        float3 sRaw = rawLight + lampD * (SNOW_LAMP_MORE * nK * expo);
                        sLight = SUN_KNEE * (1.0 - exp(-sRaw / SUN_KNEE));
                        // (the shoulder above washes the hue out of a bright light: the lamp's share of it keeps the lamp's own)
                        const float3 lw = float3(0.2126, 0.7152, 0.0722);
                        float lampL = max(dot(lampD, lw), 1e-5), share = saturate(lampL * (1.0 + SNOW_LAMP_MORE) * expo / max(dot(sRaw, lw), 1e-4));
                        sLight = lerp(sLight, dot(sLight, lw) * lampD / lampL, share * nK);
                        sAlb = lerp(sAlb, dot(sAlb, float3(0.2126, 0.7152, 0.0722)), nK);
                    }
                    float3 sCol = sLight * sAlb * sRel;
                    float sTop = max(sCol.r, max(sCol.g, sCol.b));
                    if (sTop > PAINT_TOE)
                        sCol *= (PAINT_TOE + (PAINT_MAX - PAINT_TOE) * (1.0 - exp(-(sTop - PAINT_TOE) / (PAINT_MAX - PAINT_TOE)))) / sTop;
                    col = lerp(col, sCol, snowA);
                    emit *= 1.0 - snowA;
                }

                // DAMAGE-1224: what a folded bonnet opens on (its underside, the bay: CrashSource marks them 2 to 3, by the light that
                // falls in there) is a dark gray, whatever the lacquer shows
                float dentShut = _PSXDentOn > 0.5 ? saturate(i.scrape.y * 4.0 - 6.0) * step(i.scrape.y, 2.99) : 0.0;
                // (from 2.86 on: the trunk's own walls, a gray of their own. Times the paint's picture they were black on a dark car, 12-29.
                // Dark carpet: at twice this the floor looked like a second lip on a white car, coordinator, 12-29)
                float3 shutC = i.scrape.y > 2.855 ? light * lerp(0.006, 0.043, saturate((i.scrape.y - 2.86) * 8.3)) : lit * lerp(0.012, 0.10, saturate(i.scrape.y - 2.0));
                col = lerp(col, shutC, dentShut);
                emit *= 1.0 - dentShut;

                // THE LAMP CONTROL MAP (the LAMP_* block above). Skipped by one
                // uniform branch unless CarLights has lit something on THIS
                // renderer: a car with no map never gets a property block, so
                // both inputs are 0 and its pixels are the paint's, bit for bit.
                if (_RunningLights > 0.001 || _Brake > 0.001)
                {
                    float4 lampM = PSX_LAMPMAP(_LightMask, i.uvw.xy / i.uvw.z);
                    // A lens variant's body keeps what its covers do not take.
                    float layer = saturate(_LensLayer);
                    float3 lampE = PSXLampRear(lampM.rg, tex.rgb, _RunningLights, _Brake) * (1.0 - LENS_REAR_SHARE * layer);
                    // The headlamps (an RGBA map with the lights on): the
                    // projector core stays here whole, the scatter splits.
                    if (_HeadLights > 0.001)
                        lampE += PSXLampCore(lampM.b, _HeadLights)
                               + PSXLampScatter(lampM.a, tex.rgb, _HeadLights) * (1.0 - LENS_HEAD_SHARE * layer);
                    lampE *= PSXAdaptGain() * dmgAlive;   // a broken lamp: no glow
                    lampE *= 1.0 - 0.6 * snowA;           // (snowcar-1222) seen through the snow on it
                    col += lampE;
                    // A lit lens is a light source: the halation catches it.
                    emit = max(emit, PSXEmitShare(lampE, col));
                }

                if (_PSXPaintDebug > 0.5)
                {
                    if (_PSXPaintDebug < 1.5) col = float3(ndl, ndl, ndl);
                    else if (_PSXPaintDebug < 2.5) col = N * 0.5 + 0.5;
                    else if (_PSXPaintDebug < 3.5) col = rawLight;
                    else if (_PSXPaintDebug < 4.5) col = refl;
                    else if (_PSXPaintDebug < 5.5) col = tex.rgb;
                    else if (_PSXPaintDebug < 6.5) col = sky;            // what the lacquer sees (before k, tint)
                    else if (_PSXPaintDebug < 7.5) col = float3(k, k, k); // how much of it
                    else if (_PSXPaintDebug < 8.5) col = lit;             // the paint without it
                    // (the paint-shine instruments, ReflectionMapCheck "paint":
                    // the mix rebuilt offline from these)
                    else if (_PSXPaintDebug < 9.5)
                        col = float3(fres, glass, smoothstep(LAND_TOP - LAND_SOFT, LAND_TOP + LAND_SOFT, R.y)
                                                  * saturate(_PSXPaintWorld.x) * step(0.5, _PSXToneOn));
                    else if (_PSXPaintDebug < 10.5)
                        col = float3((_PSXEnvOn > 0.5 ? 1.0 : skyOpen) * lerp(lerp(occ, 1.0, glass), 1.0, envOn * (1.0 - upW)),
                                     upW, R.y * 0.5 + 0.5);
                    else if (_PSXPaintDebug < 11.5) col = float3(0, 0, 0); // the car's mask: this...
                    else if (_PSXPaintDebug < 12.5) col = float3(1.0, 1.0 - dull, 1.0 - glass); // ...against this
                    else if (_PSXPaintDebug < 13.5) col = hi;             // 13: the glints (sun + lamps), exposed
                    else if (_PSXPaintDebug > 20.5) col = cbDbg;          // 21: (carbeads) bead cover, spark luminance, sky-facing
                    else if (_PSXPaintDebug > 19.5) col = (_CarMatMaskOn > 0.5 ? mClass.a : 1.0 - glass).xxx * (1.0 - dull); // 20: paint (mask A, or not-glass)
                    else if (_PSXPaintDebug > 18.5) col = _CarMatMaskOn > 0.5 ? mClass.rgb : float3(glass, 0, dull);   // 19: mask R glass, G metal, B trim
                    else col = float3(hdAO, hdRoughK, 0);                 // 14: the HD tier's AO and lacquer share
                    return fixed4(col, 1);
                }

                // Into the haze - the sky's colour, never exposed, rolled off
                // as the sky's horizon is (PSXFogTone, C3) - exactly as PSX/Lit
                // fogs the road beside the car.
                col = lerp(col, PSXFogTone(PSXFogTowardSun(_PSXFogColor.rgb * PSXFarHazeRing(PSXFogRing(-V, _PSXSkyRotation), -V, i.fog, 0), V)), i.fog);
                // The alpha: the emitter mask on the PSX camera's own frame
                // (PSXTone.cginc); the old coverage on any other camera's
                // render texture (the mirror, the car viewer), which a
                // RawImage blends by.
                return fixed4(col, _PSXEmitWrite > 0.5 ? emit * (1.0 - i.fog) : lerp(tex.a, 1.0, matte));
            }
            ENDCG
        }

        // THE PAINT THAT IS SEEN (the replayfx round, 2026-11-26; the owner,
        // over a night replay: "During replays I can see an illuminated
        // silhouette of cars through objects"). The pass above marks stencil
        // bit 128 on every paint pixel it draws (CarDots), and nothing clears
        // it when a pole, a trunk, a fence or a leaf card is drawn over the
        // car later in the opaques: CarDots' keep pass then handed those
        // pixels back WITHOUT the occlusion - a lighter patch in the car's
        // exact shape on whatever stood in front of it. Drawn by CarDots
        // after every opaque and cutout (never by the camera's own passes:
        // only its LightMode is asked for), this pass marks bit 32 where the
        // paint was drawn (bit 128) AND the car's surface is the nearest
        // thing at the end of the opaques: the same vertices as the pass
        // above, pulled a hair toward the lens so they land on their own
        // depth, tested against the final depth. Bit 32 is never cleared, so
        // the order the cars come in does not matter. No colour, no depth.
        Pass
        {
            Name "PSXCarSeen"
            Tags { "LightMode"="PSXCarSeen" }
            Cull [_PSXCull]
            ZWrite Off
            ZTest LEqual
            ColorMask 0
            Stencil
            {
                Ref 160
                ReadMask 128
                WriteMask 32
                Comp Equal
                Pass Replace
            }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local __ PSX_CAR_HD
            #include "UnityCG.cginc"
            #include "PSXCabinClip.cginc"
            #include "PSXArchFlare.cginc"
            sampler2D _LightMask;   // (PSXCarDamage.cginc reads it in its pixel half, unused here)
            #include "PSXCarDamage.cginc"

            float _PSXSnap;

            // A hair toward the lens along each vertex's own ray (same pixel,
            // less depth): MARK_PULL_M + MARK_PULL_K x its distance - 2.5 cm
            // at 50 m. Nothing in front of a car stands that close to it.
            #define MARK_PULL_M 0.002
            #define MARK_PULL_K 0.0005

            struct appdata { float4 vertex : POSITION; float4 rest : TEXCOORD3; };
            struct v2f { float4 pos : SV_POSITION; float3 wpos : TEXCOORD0; float3 mpos : TEXCOORD1; };

            v2f vert (appdata v)
            {
                v2f o;
                o.mpos = _PSXDentOn > 0.5 ? v.rest.xyz : v.vertex.xyz;   // DAMAGE-1224
                v.vertex.xyz = PSXArchFlare(v.vertex.xyz);
                v.vertex.xyz = PSXCarDamageVert(v.vertex.xyz);
                v.vertex.xyz = PSXWheelBend(v.vertex.xyz);
                o.wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                // the pass above's position and snap, operation for operation: the same pixels
                // (a snap worked out from a pulled vertex can round to the next cell, a line of misses)
                float4 clipPos = UnityObjectToClipPos(v.vertex);
            #ifndef PSX_CAR_HD
                if (_PSXSnap > 0.5 && clipPos.w > 0.0)
                {
                    float2 grid = _ScreenParams.xy * 0.5;
                    float2 ndc = clipPos.xy / clipPos.w;
                    ndc = floor(ndc * grid + 0.5) / grid;
                    clipPos.xy = ndc * clipPos.w;
                }
            #endif
                // ...and only the DEPTH pulled toward the lens along the vertex's ray
                float3 vp = UnityObjectToViewPos(v.vertex.xyz);
                float d = max(length(vp), 1e-4);
                vp *= max(d - (MARK_PULL_M + MARK_PULL_K * d), 0.5 * d) / d;
                float4 pulled = mul(UNITY_MATRIX_P, float4(vp, 1.0));
                if (pulled.w > 1e-6) clipPos.z = pulled.z / pulled.w * clipPos.w;
                // DamageCabin's hole companions (its mark, its depth) are not paint
                if (_PSXHoleMode > 0.5) clipPos = float4(0, 0, -2, 1);
                o.pos = clipPos;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                // the pass above's cuts (the player's shell from the cockpit, its own mirror glass, its dark inside)
                PSXCabinClip(i.wpos);
                PSXMirrorGlassClip(i.mpos);
                if (_PSXInside > 0.5)
                {
                    float3 cp = mul(_PSXCabinW2L, float4(i.wpos, 1.0)).xyz;
                    if (_PSXCabinOn * _PSXCabinOwn < 0.5 || cp.z < _PSXCabinBox.x) discard;
                }
                return 0;
            }
            ENDCG
        }
    }
}
