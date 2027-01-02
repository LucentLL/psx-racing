// Split the boggle vehicle pack into the shape PSX Racing wants: per model, a
// body OBJ and a wheels OBJ, plus a folder of colour skins with filesystem-safe
// names.
//
// Two files rather than one tagged file because Unity's OBJ importer splits on
// MATERIAL, not on object: the pack paints a whole car from a single 128x128
// sheet, so an OBJ carrying `o body` and `o wheel_FL` imports as one merged
// mesh named "default" and the axles are gone. Splitting at the file boundary
// is the only split the importer is guaranteed to honour.
//
// Nothing here moves geometry. Every vertex keeps the coordinate it was
// authored at, and the Unity-side baker (CarModelBaker) measures the imported
// mesh to find the axles - guessing at OBJ->Unity axis conventions in a text
// tool is how a car ends up driving backwards, and the editor can just look.
//
//   node tools/carmodels/export_models.mjs
//
import fs from 'fs';
import path from 'path';
import { fileURLToPath } from 'url';

const here = path.dirname(fileURLToPath(import.meta.url));
const project = path.resolve(here, '..', '..');
const pack = 'C:/Users/mcgee/OneDrive/Documents/Game Development/PSX Assets/psx_vehicles_by_boggle_V28062025/psx_vehicles_by_boggle';
const smallPickup = 'C:/Users/mcgee/OneDrive/Documents/Game Development/PSX Assets/small_pickup/small_pickup';
const outRoot = path.join(project, 'Assets/PSXRacing/Art/Car/Models');
const ownerCars = 'C:/Users/mcgee/OneDrive/Documents/Game Development/PSX Assets/PSX Racing/Cars';

// `parts` lists the body objects to keep, in source naming. Wheels are found by
// name and never listed. Leaving `parts` null keeps every non-wheel object,
// which is what all but the winged Charger want.
const MODELS = [
  { key: 'supra_a80',    obj: `${pack}/Japanese/grand_tourer/grand_tourer.obj` },
  { key: 'skyline_r32',  obj: `${here}/converted/4WD_Sport.obj`,
    tex: `${pack}/Japanese/4WD_Sport/textures` },
  { key: 'jdm_pickup',   obj: `${smallPickup}/small_pickup.obj` },

  { key: 'gto_66',       obj: `${pack}/American/2_door_coupe/2_door_coupe.obj` },
  { key: 'mustang_67',   obj: `${pack}/American/grand_tourer/grand_tourer.obj` },
  // One model, two cars: the nose cone and the tall wing are separate objects,
  // so dropping them gives the plain '69 Charger the Daytona was built from.
  // Both take the plain colours. The pack's stripe variants paint the tail
  // black or white on the sheet, and on the winged car that is the WING — a
  // slab of flat black hanging over the boot, which reads as a hole rather
  // than as a stripe.
  { key: 'charger_69',   obj: `${pack}/American/muscle/muscle.obj`, parts: ['2_seat_coupe'],
    skins: /^(?!.*_(black|white|no)_stripe$)/ },
  { key: 'daytona_69',   obj: `${pack}/American/muscle/muscle.obj`,
    skins: /^(?!.*_(black|white|no)_stripe$)/ },

  // (12-23, wheel-paint-check.py: a twentieth of its tread lay on the paint beside the tyre's picture, a texel too far out)
  { key: 'bmw_e30', evenGlass: { at: [0.7925, 0.9622, 0.5824], n: [-0.3214, 0.0000, -0.9469], faces: 1 },      obj: `${pack}/European/2door_saloon/2door_saloon.obj`,
    treadUv: { size: 128, move: [{ from: [89.7, 23.7, 92.3, 26.6], by: [-1, 0] }, { from: [93.4, 20.1, 96.1, 23.0], by: [-2, 0] }] } },
  { key: 'audi_saloon',  obj: `${pack}/European/4_door_saloon/4_door_saloon.obj` },
  { key: 'euro_hatch',   obj: `${pack}/European/compact_hatchback/compact_hatchback.obj` },
  { key: 'volvo_estate', obj: `${pack}/European/estate/estate.obj` },
  { key: 'citroen_cx',   obj: `${pack}/European/executive/executive.obj` },
  { key: 'mb_pagoda',    obj: `${pack}/European/grand_tourer/grand_tourer.obj` },
  { key: 'landrover',    obj: `${pack}/European/pickup/pickup.obj` },
  { key: 'classic_van',  obj: `${pack}/European/van/van.obj` },

  // The owner's EG Civic (2026-09-25), from its own folder. One atlas, so
  // `skins` names it — the folder also holds reference shots and renders
  // that must not become liveries. Sized to GT4's own spec sheet for the
  // SiR-II (EG): "reference dimensions should be in GT4 specs for scaling".
  // The FAITHFUL revision (2026-09-25, "best and newest"): built to
  // Docs/CarModelSpec.md on the original Civic's proportions - 1,740 body
  // tris, 92 per wheel, sealed, matte alpha 128, red/amber/clear tail lamps,
  // stock-size rims. Replaced the repaired shell whose bumper looked "run
  // over by a train" (and the spec_rebuild / uv_corrected tries between).
  // 2026-10-02: the same body with an FF UNDERBODY - one 512x256 atlas, the
  // old 256 sheet untouched in its left half, the underside in the right
  // (the folder root's eg_civic.obj; "older cleaned/source_psx variants are
  // not this update"). PSXTextureCaps keeps a *_512x256 sheet at 512.
  // 2026-10-05: the owner's independent rebuild of the 1993 hatch
  // (Cars/EG_Independent_Textured_v01: 3,994 tris with the wheels, one red
  // 512x256 atlas, underside in the right half). GLB only -> glb2obj.py ->
  // converted/hatch_93_v01. `skinAs` gives the copied atlas a neutral name.
  // 2026-10-05 later: revision 03 (spoiler lowered 34 mm to meet the revised
  // rear glass, the painted strip between them gone; 3,970 tris, atlas
  // unchanged), converted/hatch_93_v03.
  // 2026-10-10: revision 05 (wheelhouse brake art; 3,958 tris, 288 per
  // wheel), converted/hatch_93_v05 with the GLB's own atlas beside it.
  // 2026-10-26: revision 07 (EG_Independent_Textured_v07: painted mirror
  // sail panels, recessed headlamp optics, opaque colored tail plastic;
  // 9,636 tris), converted/hatch_93_v07, atlas eg_red_512x256 copied in as
  // hatch_93_red_512x256. The body keeps the mirror inserts and the OPAQUE
  // Taillight_Lenses (they carry the tail-lamp art); the 4.5%-opaque clear
  // Headlight_Lenses cover is left off (the OBJ path would paint it opaque).
  // 2026-11-11: revision 21 (EG_Independent_Textured_v21, 9,990 tris, an HD
  // 2048x1024 PBR delivery): converted/hatch_93_v21. The game keeps its 512x256
  // sheet: the HD colour is box-filtered 4x4 there and its alpha (a material
  // class) takes each block's commonest value; the normal/roughness/AO maps are
  // not read by PSX/CarPaint. Same parts as v07.
  // 2026-12-06 (cars-1206, owner: "new car models just replace their old
  // versions"): revision 30 (EG_Independent_Textured_v30: independent mirror
  // housings MirrorExterior_L/R on their own sails, 2.55 mm gasket, stock
  // five-spoke wheels 997 tris a corner; body 10,000 tris), converted/hatch_93_v30;
  // the 512x256 sheet is the delivery's Game/civic_eg/textures copy. The body
  // and wheel OBJs are the delivery's Game/civic_eg files (`game`: the ones its
  // Fit_checks.json hashes as checked in a game sandbox; their mirror housings
  // stand 9.9 mm wider than eg_1993_red.glb's); the clear headlamp covers come
  // from the GLB through this export (the Game folder has none).
  // 2026-12-28 (civic147): EG_Independent_Textured_v39 in the place of v31, converted/hatch_93_v39. Every sheet and mask is the same
  // file as v31's; new are the roof's roll into both pillars, parked wipers and the closed rim. Two files of the delivery: `obj` the
  // driving exterior with its closed floor (the car as it drives), `openObj` the inspection car that opens (doors, upper glass, hood,
  // bay with both towers), converted with prep/civic_v39.py; both have the same skin, so shut and open lie on each other.
  // The lower gate opens in the delivery too; the game knows one rear lid (the upper glass), so it stays shut.
  // 2026-12-31 (civic154): the working model of 17:41, Cars/_work/EG_Overhaul_v59/FilletFit.glb, in the place of v39, converted/hatch_93_v59.
  // Same sheets, lamps, wheels, axles and mount; the skin is cut along real gaps, bumpers and fenders are parts of their own (they come off in
  // a crash). Both cars come out of that one file with prep/civic_v59.py: `obj` the car as it drives (the skin and what shows behind its
  // gaps, 15,900 triangles without the wheels), `openObj` the whole of it. Floor and wheel wells are v39's.
  { key: 'civic_eg',     obj: `${here}/converted/hatch_93_v59/hatch_93_v59.obj`,
    openObj: `${here}/converted/hatch_93_v59/hatch_93_v59_open.obj`,
    opening: `${here}/converted/hatch_93_v59/hatch_93_v59_open_parts.json`,
    closedCap: 16200, openCap: 9600,
    tex: `${here}/converted/hatch_93_v59`, skins: /^hatch_93_red_512x256$/,
    // the spokes stand open and the wheel's back looks inward only: from beside the car the road under it showed through the rim
    gt4LengthM: 4.070, closeRims: true },
  // The owner's S13 hatch (the 180SX that America sold as the 240SX) — GT4's
  // "Nissan 240SX `96": 4520 mm, 2475 mm wheelbase. The S14 is its own row.
  // 2026-10-04 ("NSX, 240SX, and RX7 were updated"): the independent 1989
  // S13 rebuild, Cars/S13_180SX_Independent_v07 - pop-up lamps with level
  // lenses in closed casings, stepped early tail lamps, 3,937 tris with the
  // wheels, one 512x256 atlas (underside in the right half). GLB only, so
  // glb2obj.py made converted/nissan_180sx_v07 from s13_1989_down.glb and
  // its _up twin from s13_1989_up.glb (same atlas, same frame), which
  // becomes the `lampsUp` body. Replaced Nissan_240SX_PSX/reference_v2.
  // 2026-10-05: revision 08 (rear-panel pass: hatch perimeter, bumper joint,
  // quarter seams; 3,997 tris), converted/fastback_89_v08, same layout as v07.
  { key: 'nissan_180sx', obj: `${here}/converted/fastback_89_v08/fastback_89_v08.obj`,
    lampsUp: `${here}/converted/fastback_89_v08/fastback_89_v08_up.obj`,
    tex: `${ownerCars}/S13_180SX_Independent_v08`, skins: /^s13_512x256$/,
    gt4LengthM: 4.520 },

  // The owner's FD RX-7 (2026-10-04), Cars/FD_Shared_Independent_v01/
  // Textured_08: one body in three spoilers, each with its lamps closed and
  // raised, on one shared 512x256 atlas. GT4's FD sheets: 4280 mm (4285-4295
  // on a few early rows), wb 2425. The spoilers are years, as the README
  // names them: the 1993 hoop spoiler on every FD up to `97, the 1999
  // adjustable wing on the `98 Type RS (the 280 PS series-5 car), and no
  // spoiler at all (no catalog FD is wingless - the shell is there for the
  // car that is). The built-in FD (rx7_fd, the scene's own) is unchanged.
  // 2026-10-10: Textured_12 (modelled muffler/tips, steel exhaust art, the
  // downpipe joined; 3,856-3,986 tris), converted/rx7_fd_*_t12, the shared
  // atlas once, in rx7_fd_93_t12.
  // 2026-10-26: Textured_14 (pop-up housings refitted, no exposed hinge
  // barrel, new rear optics; 9,686-9,884 tris), converted/rx7_fd_*_t14. Each
  // spoiler now has its OWN atlas (paint shading under the wing differs), so
  // each key carries its spoiler's DOWN sheet, copied in as fd_shared_512x256
  // (the raised sheet differs only in 201 lid-shading texels; one sheet a
  // shell). The body keeps the mirror inserts; the nine clear LensCover_*
  // objects are left off (the lamp art is on the recessed backing).
  // 2026-11-11: Textured_17 (raised-lamp housing reworked, front fascia and
  // lower rear bumper rebuilt, hidden bay contained; 9,613-9,809 tris; HD
  // 2048x1024 PBR), converted/rx7_fd_*_t17, each spoiler's DOWN sheet box-
  // filtered to fd_shared_512x256 (see civic_eg). Covers left off as before.
  // 2026-11-11 afternoon: Textured_18 (spoiler feet rebuilt, false tail-lamp
  // projection off the raised hatch, amber optics moved inboard, 6.5 mm pop-up
  // lid edges, optical mouth 18 mm lower; 9,787-9,991 tris; bounds, wheels and
  // mirrors unchanged, so the same scale), converted/rx7_fd_*_t18.
// 2026-11-16 (owner: "Please add these updated car models to the game"):
// Textured_27 (11-14: quarter panels on new sections beside the rear lamps,
// lofted mirror shells seated on the doors, a formed rear underbody return,
// the floor contoured round the exhaust; 9,782-9,996 tris; same frame and
// 4.280 m), converted/rx7_fd_*_t27, each spoiler's DOWN sheet box-filtered.
  // 2026-12-21 evening (cars2-1221): FD_HD_v38, three wings, down / up, one shared sheet (body with mirrors 13,720 to
  // 14,284 tris; the optical covers of all lamps go to the covers); rims + tyres -> wheelsheet.py, textures/wheel.png.
  { key: 'rx7_fd_93', obj: `${here}/converted/rx7_fd_93_v38/rx7_fd_93_v38.obj`,
    lampsUp: `${here}/converted/rx7_fd_93_v38/rx7_fd_93_v38_up.obj`,
    tex: `${here}/converted/rx7_fd_93_v38`, skins: /^fd_shared_512x256$/,
    gt4LengthM: 4.280, dropMtl: /^FD_OpticalCover$/ },
  { key: 'rx7_fd_99', obj: `${here}/converted/rx7_fd_99_v38/rx7_fd_99_v38.obj`,
    lampsUp: `${here}/converted/rx7_fd_99_v38/rx7_fd_99_v38_up.obj`,
    tex: `${here}/converted/rx7_fd_99_v38`, skins: /^fd_shared_512x256$/,
    gt4LengthM: 4.280, dropMtl: /^FD_OpticalCover$/ },
  { key: 'rx7_fd_nowing', obj: `${here}/converted/rx7_fd_nowing_v38/rx7_fd_nowing_v38.obj`,
    lampsUp: `${here}/converted/rx7_fd_nowing_v38/rx7_fd_nowing_v38_up.obj`,
    tex: `${here}/converted/rx7_fd_nowing_v38`, skins: /^fd_shared_512x256$/,
    gt4LengthM: 4.280, dropMtl: /^FD_OpticalCover$/ },

  // The owner's Viper GTS (2026-09-25, "I added Dodge Viper model"): the GT1
  // rip rebuilt as a game asset - reflection shell gone, levelled on its
  // wheels, arches cut, panel backs closed. It is GT4's "Dodge VIPER GTS `99"
  // (4488 mm, 2443 mm wheelbase), not traffic.
  // 2026-10-06: the owner's independent rebuild, revision 02
  // (Cars/Viper_Independent_Textured_v02: 3,925 tris with the wheels, smoother
  // glass, raised tail-lamp housings, three-spoke wheels), in TWO paints on
  // identical geometry and UVs - blue with white stripes, and solid red. GLB
  // -> converted/viper_v02; both atlases sit beside the OBJ under neutral
  // names and bake as the shell's two liveries. The catalog colour picks the
  // nearer one (CarModelDef.SkinFor), a respray the other.
  // 2026-10-10: revision 06 (3,967 tris, dark plate surround), both paints
  // again on identical geometry and UVs, converted/viper_v06.
  // 2026-11-01: revision 08 (Viper_Independent_Textured_v08: body 8,914 tris),
  // both paints on identical geometry and UVs,
  // converted/viper_v08. The two clear Headlight_Lens covers are left off.
  // 2026-11-11: Viper_GTS_RearOptics_v13 (rear optics rebuilt; 9,939 tris; HD
  // 2048x1024 PBR, both paints on identical geometry and UVs),
  // converted/viper_v13, sheets box-filtered to 512x256 (see civic_eg). Its
  // Headlight_Lens_L/R objects carry the clear cover AND atlas-painted faces:
  // those stay, the Clear_headlight_cover faces go (dropMtl).
  // 2026-11-11 afternoon: Viper_GTS_HoodSightline_v14 (cowl-side inlets and
  // centre intake rebuilt, 9,999 tris; bounds, wheels, lenses unchanged),
  // converted/viper_v14 (from the red GLB, as v13).
  // 2026-12-17 (cars-props-1217): Viper_GTS_HD_v19 (Assembled.glb, the red car; BlueStripe.glb is the same
  // geometry and UVs): body 14,970 tris with mirrors and the two clear headlamp covers (recessed openings,
  // 47 matched edges a side), three-spoke rims + tyres a corner at the WheelFitment.json sockets (wb 2.466,
  // track 1.510 / 1.535, the 17 x 10 / 17 x 13 fit). The covers go to the covers by the material rule; rims
  // and tyres on textures/wheel.png (wheelsheet.py, after rim_/tire_ were renamed Rim_/Tire_); both 2048x1024
  // colour maps box-filtered to the 512 skins (hd2sheet.py). converted/viper_v19.
  { key: 'viper_gts',    obj: `${here}/converted/viper_v19/viper_v19.obj`,
    tex: `${here}/converted/viper_v19`, skins: /^coupe_96_(blue_white|red)_512x256$/,
    gt4LengthM: 4.488, dropMtl: /^Clear_lens$/ },

  // The owner's FlatSix Coupe (2026-09-26, "add FlatSixCoupe for all Porsche
  // 911's and/or RUF or the Yellowbird one"): an unbranded rear-engined coupe
  // built to Docs/CarModelSpec.md - 2,290 body tris, 92 per wheel, sealed,
  // one 256 atlas with matte alpha 128. Kept at its delivered, reference-
  // scaled 4.276 m (a G-body 911 is 4.29 m; the catalog carries no length).
  // 2026-10-10: the owner's independent yellow coupe, Cars/CTR_Independent_v06
  // (3,946 tris with the wheels, one 512x256 atlas, underbody right), GLB ->
  // converted/flatsix_coupe_v06. Now sized to the GT4 sheet its two wearers
  // share (the `86 BTR and `87 CTR: 4151 mm, wb 2272).
  // 2026-11-11: the HD rebuild in two equipment/paint variants of ONE body
  // (CTR_Blue_HD_Spoilerless_v05 9,970 tris, and CTR_Yellowbird_HD_v01 9,968:
  // the blue car's body with its engine-lid grille swapped for a whale-tail
  // Spoiler, yellow paint). Different geometry, so two shells, each on its own
  // catalog row: the blue spoilerless car on the RUF BTR `86 (flatsix_coupe),
  // the yellow whale-tail car on the CTR "Yellow Bird" `87 (flatsix_coupe_87).
  // Sheets box-filtered to 512x256 (see civic_eg); the clear Headlight_Cover_L/R
  // are left off. Same GT4 sheet length as before.
  // 2026-11-11 afternoon: CTR_Blue_HD_Spoilerless_v06 (9,998) and
  // CTR_Yellowbird_HD_v02 (9,996): mirror heads 28 mm outboard on new necks,
  // front shoulders refilled; bounds and wheels unchanged, so the same scale.
  // converted/flatsix_coupe_hd06 (flatsix_coupe_v06 is the 10-10 coupe).
  // 2026-12-21 evening (cars2-1221): CTR_Blue_HD_Spoilerless_v11 (body + mirrors 11,336) and CTR_Yellowbird_HD_v08
  // (11,640 with the wing); the fluted headlamp glasses go to the covers, rims + tyres -> wheelsheet.py,
  // textures/wheel.png. converted/flatsix_coupe_v11, converted/flatsix_coupe_87_v08.
  { key: 'flatsix_coupe', obj: `${here}/converted/flatsix_coupe_v11/flatsix_coupe_v11.obj`,
    tex: `${here}/converted/flatsix_coupe_v11`, skins: /^flatsix_coupe_blue_512x256$/,
    gt4LengthM: 4.151, dropMtl: /clear_molded_glass/ },
  { key: 'flatsix_coupe_87', obj: `${here}/converted/flatsix_coupe_87_v08/flatsix_coupe_87_v08.obj`,
    tex: `${here}/converted/flatsix_coupe_87_v08`, skins: /^flatsix_coupe_87_yellow_512x256$/,
    gt4LengthM: 4.151, dropMtl: /clear_molded_glass/ },

  // The owner's 2026-10-01 set ("I made more"), same spec and layout as the
  // FlatSix Coupe (Body + Wheel_FL/FR/RL/RR, nose -Z, one 256 atlas, matte
  // alpha 128), each sized to its GT4 sheet:
  //   FlatSix Turbo 96 = RUF CTR2 `96 (993): 4290 mm, wb 2302.
  //   Midship Coupe    = Honda NSX `90: 4430 mm, wb 2530.
  //   Classic Roadster = Mazda MX-5 Miata (NA) `89: 3955 mm, wb 2265.
  { key: 'flatsix_turbo_96', obj: `${ownerCars}/FlatSix_Turbo_96_PSX/flat_six_turbo_96.obj`,
    tex: `${ownerCars}/FlatSix_Turbo_96_PSX`, skins: /^coupe_atlas_256$/,
    gt4LengthM: 4.290 },
  // 2026-10-03 ("I updated NSX and S2000 models"): v04 of the independent
  // NSX (Cars/NSX_Independent_Textured_v04) - lower wedge headlight lids,
  // the 1.55 m swept rear lens band, shallow painted side intakes, MR
  // underbody kept; 2,922 body tris + 4 x 124, one 512x256 atlas (yellow).
  // Delivered as GLB only: tools/carmodels/glb2obj.py turned the HEADLIGHTS-
  // DOWN variant (pop-ups closed) into converted/midship_coupe_v04, and
  // (owner 2026-10-03: "two models for NSX. One with headlights down and one
  // with headlights flipped-up") the same folder's coupe_v04_headlights_up.glb
  // into midship_coupe_v04_up - same atlas, same frame, lamps raised. It
  // becomes the shell's second BODY (`lampsUp`): no wheels of its own, and the
  // DOWN body's scale, so the two coincide everywhere but the lamps.
  // 2026-10-10: revision 09 (down 3,646 / up 3,702 tris), converted/midship_coupe_v09.
  // 2026-10-26: revision 15 (NSX_Independent_v15: down 8,588 / up 8,240 tris
  // with the wheels; Body + four wheels only), converted/midship_coupe_v15.
// 2026-11-16: NSX_Yellow_HD_v31 (the HD rebuild v23-v31: crowned raised-lamp
// lenses, the v29 rear lighting; down 75,716 / up 76,776 tris - seven times
// the other shells - Body + four wheels, mirrors in the Body), down/up GLBs ->
// converted/midship_coupe_v31, the 2048 sheet box-filtered to 512x256.
  // 2026-12-21 evening (cars2-1221): NSX_Yellow_HD_v41 down / up (14,998 body tris with mirrors, pods and wipers,
  // was 75,716; no clear cover); rims + tyres -> wheelsheet.py, textures/wheel.png. converted/midship_coupe_v41.
  { key: 'midship_coupe', evenGlass: true, plateSeat: { x: [0.2, 0.224], z: 2.1, y: [[0.3, 0.3], [0.351, 0.334], [0.477, 0.492], [0.502, 0.514], [0.56, 0.56]] },
    obj: `${here}/converted/midship_coupe_v41/midship_coupe_v41.obj`,
    lampsUp: `${here}/converted/midship_coupe_v41/midship_coupe_v41_up.obj`,
    tex: `${here}/converted/midship_coupe_v41`, skins: /^midship_coupe_yellow_512x256$/,
    // his pipes end 18 mm before the bumper line; on both reference NSXs it is 85 to 125 mm, at the same height
    exhaust: { box: { x: [0, 0.66], y: [0.15, 0.33], z: [1.8, 2.26] }, inside: 0.095, y: 0.267, hold: 1.99 },
    gt4LengthM: 4.430 },
  { key: 'classic_roadster', obj: `${ownerCars}/Classic_Roadster_PSX/classic_roadster.obj`,
    tex: `${ownerCars}/Classic_Roadster_PSX`, skins: /^roadster_atlas_256$/,
    gt4LengthM: 3.955 },
  // 2026-10-05, the owner's pop-up-lamp roadster rebuild (the first
  // generation, 1989-97; the fixed-lamp second generation keeps
  // classic_roadster): closed 3,837 / raised 3,987 tris, soft top up, red
  // 512x256. GLB -> converted/roadster_na_popup_v01. Its underside is darkened
  // by a 0.45 COLOR_0 vertex tint that neither the OBJ path nor PSX/CarPaint
  // keeps, so the tint is BAKED into the atlas copy there (every tinted
  // triangle samples only the right-half underside, no texel shared with an
  // untinted one - an exact equivalent). Same GT4 sheet as classic_roadster.
  // 2026-10-10: revision 05 (stepped hood, seated pop-ups, muffler, brake
  // art; closed 3,788 / raised 3,996 tris). No vertex tint any more: the
  // GLB's atlas is used as is. converted/roadster_na_popup_v05.
  // 2026-11-01: Miata_NA_Independent_v08 closed/raised, converted/roadster_na_popup_v08.
  // 2026-12-13 (cars-1213, owner: "please work in the new/updated car models"): Miata_NA_HD_v15 closed / raised (body 14,287 / 15,115 tris with
  // the detachable mirrors; 2048x1024 HD set box-filtered to the 512 sheet; opaque lamp optics, no clear cover; daisy
  // rims + 185 tyres are separate modules -> wheelsheet.py, textures/wheel.png), converted/roadster_na_popup_v15.
  // exhaust (tools/exhaust-check.py, 12-23): 15 mm up in its cut-out
  { key: 'roadster_na_popup', exhaust: { box: { x: [0.33, 0.58], y: [0.24, 0.39], z: [1.69, 1.95] }, inside: 0, y: 0.309 }, obj: `${here}/converted/roadster_na_popup_v15/roadster_na_popup_v15.obj`,
    lampsUp: `${here}/converted/roadster_na_popup_v15/roadster_na_popup_v15_up.obj`,
    tex: `${here}/converted/roadster_na_popup_v15`, skins: /^roadster_na_red_512x256$/,
    gt4LengthM: 3.955 },
  // 2026-10-05, the owner's 1983 pop-up-lamp hatch (white over black, 3,992
  // tris either way, 512x256 with the underfloor on the right): the catalog's
  // one pop-up variant of that car; its fixed-lamp twin keeps its scored
  // shell. GT4: 4205 mm, wb 2400. GLB -> converted/hatch_83_popup_v02.
  // 2026-10-05 later: revision 07 (rebuilt hood / headlight / front-fascia
  // junction, raised housings 50 mm forward, black upper fascia; same stance
  // and paint; 3,988 tris either way), converted/hatch_83_popup_v07.
  // 2026-10-06: revision 09 (pop-up covers and their housing junctions
  // rebuilt: the painted cover curves down to the hood, hinge on its sloping
  // rear edge, 70-degree open pose, dark brow; 3,990 tris either way),
  // converted/hatch_83_popup_v09.
  // 2026-10-10: revision 11 (hood, fender tips, pop-up covers, brow, wells
  // and fascia corrected; 3,923 tris either way), converted/hatch_83_popup_v11.
  // 2026-10-26: revision 15 (AE86_Independent_v15: rebuilt lamps, molded
  // opaque colored tail plastic, mirror inserts; 9,727 tris either way),
  // converted/hatch_83_popup_v15, atlas ae86_white_black_512x256 copied in as
  // hatch_83_white_black_512x256. The body keeps the mirror inserts and the
  // opaque Taillight_Lenses; the clear front Headlight_Lenses is left off.
  // 2026-12-06 (cars-1206): AE86_HD_v20 (closed / raised, 10,000 body tris with
  // the mirror assemblies; 2048x1024 HD PBR set box-filtered to the 512 sheet by
  // hd2sheet.py), converted/hatch_83_popup_v20. Its stock wheels are separate
  // rim + tyre modules with their own textures: wheelsheet.py merges each corner
  // into Wheel_XX on a dedicated textures/wheel.png (the baker's "wheel" sheet).
  // exhaust: the pipe ended 7 mm BEHIND the bumper line; on both reference AE86s 64 and 69 mm before it, 0.275 up. The
  // silencer sits where theirs does: it stays, the pipe is shortened
  { key: 'hatch_83_popup', exhaust: { box: { x: [0.37, 0.57], y: [0.22, 0.36], z: [1.57, 2.2] }, inside: 0.066, y: 0.315, hold: 1.944, silencer: { to: 1.944, y: 0.323 } },
    obj: `${here}/converted/hatch_83_popup_v20/hatch_83_popup_v20.obj`,
    lampsUp: `${here}/converted/hatch_83_popup_v20/hatch_83_popup_v20_up.obj`,
    tex: `${here}/converted/hatch_83_popup_v20`, skins: /^hatch_83_white_black_512x256$/,
    gt4LengthM: 4.205, parts: ['Body', 'MirrorAssembly_L', 'MirrorAssembly_R', 'MirrorGlass_L', 'MirrorGlass_R', 'Taillight_Lenses'] },

  // The owner's Hatch 76 (2026-10-06, Cars/Hatch_76_Original/Revision_02): an
  // unbadged three-door 1976 GTI-style hatch, 2,926 tris with the wheels, one
  // 512x256 atlas with the shared FF underbody. GLB -> converted/hatch_76_r02.
  // The folder also holds the atlas's source layers, so `skins` names the one
  // sheet. GT4: Golf I GTI `76, 3705 mm, wb 2400.
  // 2026-10-10: Hatch_76_Release_v06 (3,098 tris, white), converted/hatch_76_v06.
  // 2026-11-01: Hatch_76_Release_v07 (body 9,026 tris), converted/hatch_76_v07.
  // 2026-12-13 (cars-1213, owner: "please work in the new/updated car models"): Hatch_76_HD_v08 (body + mirrors 10,776 tris, its first HD set;
  // eight-slot cast rims + tyres are separate modules -> wheelsheet.py, textures/wheel.png), converted/hatch_76_v08.
  // 2026-12-14 (cars-1214, owner: "can you at least add recently updated car models?"): Hatch_76_HD_v11 (body +
  // mirrors 10,516 tris, the v10 shape with 6,446 fewer triangles; rim 708 + tyre 288 a corner), converted/hatch_76_v11.
  // 2026-12-15 (cars-1215 round 2): Hatch_76_HD_v12, a mesh-only repair of v11 (both rear shoulders, the lower hatch
  // reveal, the arch-to-bumper returns; 148 vertices moved up to 14 mm, UVs of 309 triangles; the same 10,516 + 4 x
  // 996 triangles, every texture byte-identical). Its AUTHORED NORMALS carry the fix (the false gap over each outer
  // lamp was a 49 degree jump of split normals): this file writes the OBJ's vn through, and the OBJ imports with
  // normals Imported and mesh compression off - do not change either. converted/hatch_76_v12.
  // 2026-12-17 (cars-props-1217 round 2): the owner's newest finished delivery (glb2obj -> wheelsheet -> hd2sheet; see HANDOFF).
  { key: 'hatch_76',     obj: `${here}/converted/hatch_76_v13/hatch_76_v13.obj`,
    tex: `${here}/converted/hatch_76_v13`, skins: /^hatch_76_512x256$/,
    gt4LengthM: 3.705 },

  // The owner's Rally Coupe 98 (2026-10-07, v02 - v01 superseded): an
  // unbadged 1998 widebody turbo-4WD coupe, 3,787 tris with the wheels (Body +
  // Wheel_FL/FR/RL/RR, Y-up, nose -Z, wb 2.520, tracks 1.480/1.500), one
  // 512x256 atlas (exterior left, underbody right). GLB ->
  // converted/rally_coupe_98_v02 by glb2obj.py; the atlas is renamed on the
  // way in. GT4: the `98 widebody coupe sheet, 4365 mm, 1770 wide, wb 2520.
  // 2026-10-10: v05 (side glass, screen and rear glass redrawn; 3,891
  // tris), converted/rally_coupe_98_v05.
  // 2026-11-01: Impreza_22B_Independent_Textured_v06, converted/rally_coupe_98_v06;
  // its clear Headlight_Lenses are left off.
  // 2026-11-27 (cars-1127): Impreza_22B_HD_v12, the HD delivery (9,996 tris,
  // 2048x1024 PBR, box-filtered to 512x256), converted/rally_coupe_98_v12. The
  // mirrors are separate assemblies now (foot + housing + glass), all kept; the
  // clear "headlight overcover" goes to the covers by the material rule.
  { key: 'rally_coupe_98', obj: `${here}/converted/rally_coupe_98_v12/rally_coupe_98_v12.obj`,
    tex: `${here}/converted/rally_coupe_98_v12`, skins: /^rally_coupe_98_blue_512x256$/,
    // delivered 28 mm BEHIND the bumper line, 0.20 m up, 0.56 m off the middle, the silencer in full view; the reference
    // 22B: 46 mm inside, 0.287 up in a cut-out of the bumper, 0.352 off the middle, no silencer to be seen. This bumper
    // has no cut-out: the tip sits right under its edge (0.240), the silencer goes up behind it
    exhaust: { box: { x: [0.4, 0.7], y: [0.1, 0.3], z: [1.8, 2.25] }, inside: 0.046, y: 0.240, x: 0.352, silencer: { to: 2.075, y: 0.300 } },
    corners: [{ why: 'mirror glass into its housing', objects: /^MirrorGlass_[LR]$/, list: [
      [[0.789126, 0.898209, -0.457286], [0.775200, 0.898200, -0.457300]], [[0.789126, 0.974485, -0.457286], [0.767500, 0.974500, -0.457000]],
      [[0.765073, 0.936347, -0.457286], [0.743300, 0.936300, -0.457300]], [[0.897356, 0.910921, -0.457286], [0.878900, 0.910900, -0.457300]],
      [[0.899764, 0.936347, -0.457286], [0.878000, 0.936300, -0.457300]], [[0.875711, 0.898209, -0.457286], [0.861800, 0.898200, -0.457300]],
      [[0.897356, 0.961773, -0.457286], [0.875600, 0.961800, -0.457300]], [[0.875711, 0.974485, -0.457286], [0.853900, 0.974500, -0.457300]],
      [[0.889839, 0.970070, -0.457286], [0.868100, 0.970100, -0.457300]], [[0.832418, 0.975899, -0.457286], [0.810600, 0.975900, -0.457300]],
      [[0.832418, 0.896795, -0.457286], [0.819100, 0.896800, -0.457300]], [[0.774997, 0.970070, -0.457286], [0.753700, 0.970100, -0.456600]],
      [[0.767481, 0.961773, -0.457286], [0.746100, 0.961800, -0.456700]], [[0.767481, 0.910921, -0.457286], [0.749000, 0.910900, -0.457300]],
      [[0.774997, 0.902624, -0.457286], [0.759400, 0.902600, -0.457300]], [[0.889839, 0.902624, -0.457286], [0.874200, 0.902600, -0.457300]]] }],
    gt4LengthM: 4.365,
    parts: ['Body', 'MirrorFoot_L', 'MirrorFoot_R', 'MirrorHousing_L', 'MirrorHousing_R', 'MirrorGlass_L', 'MirrorGlass_R'] },

  // The owner's 2026-10-10 set, three NEW shells (unbadged, Y-up, nose -Z,
  // Body + Wheel_FL/FR/RL/RR, one 512x256 atlas, underbody right), each GLB
  // -> converted/<key>_vNN with its atlas renamed beside it:
  //   Long-nose Coupe 71 = Cars/Fairlady_280Z_Independent_v01 (an S30 by its
  //     shape: headlight bowls, long nose): the catalog's one S30, the 240ZG
  //     (HS30) `71, 4305 mm, wb 2305. 3,844 tris.
  //   Rally Sedan 99 = Cars/EvoVI_Independent_Textured_v07: the three `99
  //     Evolution VI rows, 4350 mm, wb 2510. 4,000 tris.
  //   Fastback 96 = Cars/TypeX_Refined_v04_White, pop-ups down and up: the
  //     late-face S13 hatch, GT4's 240SX `96, 4520 mm, wb 2475. 3,972 tris.
  // 2026-12-13 (cars-1213, owner: "please work in the new/updated car models"): Fairlady_280Z_HD_v06 (301 light brown metallic; body + mirrors
  // 11,212 tris, its first HD set; stock rim + tyre modules -> wheelsheet.py, textures/wheel.png) replaces the
  // 10-10 first build on the same row, scaled as v01 was to the row's 4.305 m. converted/longnose_71_v06.
  // exhaust (tools/exhaust-check.py, 12-23): the pipe hung 20 mm free under the valance
  { key: 'longnose_71', exhaust: { box: { x: [0.44, 0.53], y: [0.24, 0.34], z: [1.55, 2.08] }, inside: 0, y: 0.286 }, obj: `${here}/converted/longnose_71_v06/longnose_71_v06.obj`,
    tex: `${here}/converted/longnose_71_v06`, skins: /^longnose_71_brown_512x256$/,
    gt4LengthM: 4.305 },
  // 2026-11-11: EvoVI_HD_Textured_v17 (GSR, reference blue; 10,000 tris; HD
  // 2048x1024 PBR), converted/rally_sedan_99_v17, sheet box-filtered to
  // rally_sedan_99_blue_512x256 (see civic_eg). The clear Headlight_Cover_L/R
  // are left off; the mirror inserts stay.
  // 2026-12-17 (cars-props-1217 round 2): the owner's newest finished delivery (glb2obj -> wheelsheet -> hd2sheet; see HANDOFF).
  // EvoVI_HD_Textured_v21: its two clear headlamp covers go to the covers; GSR rims + tyres on textures/wheel.png.
  // exhaust: stood 4 cm past the bumper's lower edge and half inside it; on the reference Evo VI it ends with the edge, whole
  // in sight in a notch. This bumper has no notch: the pipe goes right under the edge and 1 cm past it
  { key: 'rally_sedan_99', evenGlass: true, exhaust: { box: { x: [0.34, 0.57], y: [0.19, 0.43], z: [1.32, 2.2] }, inside: 0.047, y: 0.316 },
    obj: `${here}/converted/rally_sedan_99_v21/rally_sedan_99_v21.obj`,
    tex: `${here}/converted/rally_sedan_99_v21`, skins: /^rally_sedan_99_blue_512x256$/,
    gt4LengthM: 4.350, dropMtl: /fitted_clear_optical_covers/ },
  // 2026-11-01: TypeX_Refined_v08_White headlights down/up, converted/fastback_96_v08;
  // the clear sealed-beam Lens_L/R faces are left off.
// 2026-11-16: TypeX_White_HD_v13 (11-15: both 10,000-tri poses on the v12
// panel paths, soft recesses at the bumper steps and lamp joins; 2048 HD
// PBR), converted/fastback_96_v13; the sealed-beam Lens_L/R are covers.
  // 2026-12-24 (cars6-1224): TypeX_White_HD_v19 (body 11,686 closed / 11,778 raised) in the place of v13. It comes in many objects,
  // the same set in both poses: all of them but the wheels. Its sealed-beam lenses wear the body's sheet and stay in the body: no covers.
  // exhaust: the twin tips hung 31 mm free under the bumper and stood past it; on the reference Type X their middle is 0.225 up, 9 mm
  // under the edge, and they end 67 mm before the bumper's line
  { key: 'fastback_96', exhaust: { box: { x: [0.36, 0.67], y: [0.12, 0.26], z: [1.45, 2.31] }, inside: 0.067, y: 0.225 },
    obj: `${here}/converted/fastback_96_v20/fastback_96_v20.obj`,
    lampsUp: `${here}/converted/fastback_96_v20/fastback_96_v20_up.obj`,
    // the hood opens (483 tris outside, 1,109 inside, the bay 1,861): the first real pop-up shell with parts; the raised pose has the same sets
    opening: `${here}/converted/fastback_96_v20/fastback_96_v20_parts.json`,
    closedCap: 16000,
    tex: `${here}/converted/fastback_96_v20`, skins: /^fastback_96_white_512x256$/,
    // the arm's outer end came through the mirror glass (12 mm before it, 16 % of the picture hidden from the seat): bent behind the glass
    // black faces thinner than a pixel, a row of dots on the white paint: the lamp wells behind the lids' shut line (closed car only) and the
    // walls of the high brake lamp, 1.5 mm: the top one stands on paint and takes it, the others touch the lens and take its red, each lit as its neighbour. The drawn
    // shut line beside the lids stays
    hairlines: [
      { why: 'lid gap', pose: 'body', objects: /^(Body|Popup_[LR])$/, box: { x: [0.370, 0.705], y: [0.425, 0.690], z: [-2.110, -1.805] }, from: [128.5, 239.5], to: [191, 240], faces: 156 },
      { why: 'brake lamp wall, top', objects: /^Body$/, wall: true, box: { x: [0, 0.173], y: [0.845, 0.870], z: [2.110, 2.155] }, from: [128.5, 239.5], to: [191, 240], n: [0, 0.5, 0.866], faces: 8 },
      { why: 'brake lamp wall', objects: /^Body$/, wall: true, box: { x: [0, 0.173], y: [0.795, 0.870], z: [2.110, 2.155] }, from: [128.5, 239.5], to: [191.5, 110], n: [0, 0.1, 0.995], faces: 12 }],
    corners: [{ why: 'mirror arm behind its glass', objects: /^MirrorHousing_[LR]$/, list: [
      [[0.80861, 0.82079, -0.39094], [0.80861, 0.82079, -0.41144]], [[0.79568, 0.85521, -0.39293], [0.79568, 0.85521, -0.41343]],
      [[0.78882, 0.81476, -0.39389], [0.78882, 0.81476, -0.41639]], [[0.78438, 0.85130, -0.39504], [0.78438, 0.85130, -0.41554]],
      [[0.75147, 0.84940, -0.40554], [0.75147, 0.84940, -0.41854]], [[0.74870, 0.81268, -0.40579], [0.74870, 0.81268, -0.41979]]] }],
    gt4LengthM: 4.520 },

  // THE OWNER'S 2026-11-16 SET ("Please add these updated car models to the
  // game. Some of them are WIP, but they can be updated again later."), five
  // new unbadged shells, each 2048x1024 HD PBR box-filtered to 512x256:
  //   Coupe 88        Silvia_S13_HD_v03: the fixed-lamp S13 notchback (10,000
  //                   tris), the four S13 Silvia rows (they wore the 180SX
  //                   hatch). GT4 4470 mm. Its clear headlamp covers are
  //                   "Fluted front glazing": a cover by `cover`, not by the
  //                   default rule.
  //   Rotary Coupe 87 FC_1987_Bronze_HD_v03 closed/raised (9,726 / 9,998), the
  //                   three FC rows (they wore the built-in FD). GT4 4310 mm.
  //   Lux Coupe 97    Soarer_1998_HD_v03 (garnet, 9,800): the SC300 `97 row (it
  //                   wore the pack's grand tourer). GT4 4900 mm. v03 split the
  //                   glass into tinted Window_* objects over a new Cabin; the
  //                   game draws glass opaque off the sheet, so the windows stay
  //                   in the body, and the backlight's and sunroof's UVs, which
  //                   land on paint in this sheet, are pinned to the quarter
  //                   glass's texels (`uvPin`). The Cabin carries the rear
  //                   wheelhouse walls, so it stays.
  //   GT Liftback 88  MA70_TurboA_HD_v03 (black Turbo A, 9,936): only a
  //                   HEADLIGHTS-UP pose was delivered, so that is the body
  //                   (lamps always up until a closed pose comes). The `88
  //                   Turbo A and `90 2.5GT Twin Turbo R rows (both A70s; they
  //                   wore the pack's A80-like grand tourer). GT4 4620 mm.
  //   Pony Coupe 67   Camaro67_SS350_HD_v02 (blue, white nose band, 9,912;
  //                   v03 is a texture set without a model): a NEW catalog
  //                   row, the `67 SS 350 (no `67 in the GT4 sheet). Kept at
  //                   its delivered 4.670 m (108 in wheelbase).
  // 2026-11-27 (cars-1127): Silvia_S13_HD_v07 (9,992 tris: front bumper and
  // sills re-sectioned, twin tips; README + Validation.json), converted/coupe_88_v07.
  // (Silvia_S13_HD_v13 was tried in cars2-1221 and left out: its door and glass normals ripple in the reflections.)
  // the plate's cut-out is 34 mm too low for a US plate: from the chase camera it hung 20 mm under the bumper, its holder 44.
  { key: 'coupe_88', plateSeat: { x: [0.2145, 0.3], z: 2.1, y: [[0.422, 0.422], [0.46, 0.494], [0.4725, 0.5065], [0.487, 0.514], [0.531, 0.531]], drawn: true,
      blank: { x: [0, 0.16], y: [0.27, 0.475], z: [2.203, 2.216] } },
    obj: `${here}/converted/coupe_88_v07/coupe_88_v07.obj`,
    tex: `${here}/converted/coupe_88_v07`, skins: /^coupe_88_green_512x256$/,
    gt4LengthM: 4.470, dropMtl: /^Fluted_front_glazing$/, cover: /glazing/i },
  // 2026-12-21 (cars-1221): FC_1987_Bronze_HD_v06 closed / raised (body 11,036 / 11,616 with mirrors, wipers, rear
  // clusters, position lenses; every non-wheel object kept); cast 16 in rims + 205 tyres are separate modules ->
  // wheelsheet.py, textures/wheel.png. converted/rotary_coupe_87_v06 (v03 folder kept).
  { key: 'rotary_coupe_87', obj: `${here}/converted/rotary_coupe_87_v06/rotary_coupe_87_v06.obj`,
    lampsUp: `${here}/converted/rotary_coupe_87_v06/rotary_coupe_87_v06_up.obj`,
    tex: `${here}/converted/rotary_coupe_87_v06`, skins: /^rotary_coupe_87_bronze_512x256$/,
    gt4LengthM: 4.310 },
  // 2026-12-22 (cars2-1222): Soarer_1998_HD_v13 (body 14,687 with the seven opaque smoke windows, the high
  // stop, mirrors and parked wipers; the four headlamp covers go to the covers; no cabin any more). The windows wear an
  // untextured tint: stage_carhd_fix.py paints it once into an unused block of the sheet and `uvPin.at` puts every
  // window corner on it. Rims + tyres -> wheelsheet.py, textures/wheel.png. converted/lux_coupe_97_v13.
  { key: 'lux_coupe_97', plateSeat: { x: [0.198, 0.23], z: 2.4, y: [[0.288, 0.288], [0.394, 0.379], [0.517, 0.537], [0.602, 0.602]] },
    obj: `${here}/converted/lux_coupe_97_v13/lux_coupe_97_v13.obj`,
    tex: `${here}/converted/lux_coupe_97_v13`, skins: /^lux_coupe_97_garnet_512x256$/,
    gt4LengthM: 4.900, dropMtl: /optical_outer_glass/,
    uvPin: { objects: ['Window_Backlight', 'Window_Door_L', 'Window_Door_R', 'Window_Quarter_L', 'Window_Quarter_R',
                       'Window_Sunroof', 'Window_Windscreen'], at: [864 / 2048, 1 - 32 / 1024] } },
  // 2026-12-21 (cars-1221): MA70_TurboA_HD_v05 (still headlights-up only; body 14,156 + mirrors + wipers; the two
  // sealed-beam outer glasses go to the covers by dropMtl); rims + tyres -> wheelsheet.py, textures/wheel.png.
  // converted/gt_liftback_88_v05.
  // 2026-12-21 evening (cars2-1221): MA70_TurboA_HD_v06, v05 with re-seated parked wipers (152 tris each; every map
  // byte-identical to v05's). converted/gt_liftback_88_v06.
  // cars3-1222: lamps DOWN in daylight like every other pop-up. The delivery has only the raised pose, so gt_liftback_88_v06.obj
  // is ours: v06 with each lamp pod folded about its rear edge until its lid lies in the bonnet. Replace it when a lamps-down body comes.
  // exhaust (tools/exhaust-check.py, 12-23): seen in PC137 from the chase camera, both tips hung 65 mm free under the bumper with
  // road round them, the silencer with them; up until the mouths meet the edge
  { key: 'gt_liftback_88', plateSeat: { x: [0.155, 0.2], z: 2.1, y: [[0.567, 0.567], [0.657, 0.648], [0.8, 0.807], [0.884, 0.884]] },
    exhaust: { box: { x: [0.3, 0.53], y: [0.2, 0.33], z: [1.76, 2.23] }, inside: 0, y: 0.305 }, obj: `${here}/converted/gt_liftback_88_v06/gt_liftback_88_v06.obj`,
    lampsUp: `${here}/converted/gt_liftback_88_v06/gt_liftback_88_v06_up.obj`,
    tex: `${here}/converted/gt_liftback_88_v06`, skins: /^gt_liftback_88_black_512x256$/,
    gt4LengthM: 4.620, dropMtl: /sealed-beam_outer_glass/ },
  // 2026-12-17 (cars-props-1217 r2): Camaro67_SS350_HD_v04 (14,930 body + steel rims / tyres on textures/wheel.png); the
  // 512 sheet's alpha (the material class) comes from its matmask: the delivered colour alpha is surface data.
  { key: 'pony_coupe_67', obj: `${here}/converted/pony_coupe_67_v04/pony_coupe_67_v04.obj`,
    // delivered with both mirror heads looking 20 degrees OUTWARD: the far one showed the driver its back. 40 back in, as
    // the other shells' mirrors stand (12-22)
    turn: { why: 'mirror heads turned to the driver', objects: /^Mirror(Housing|Glass)_[LR]$/, box: { x: [0.80, 0.95], y: [0.86, 0.97], z: [-0.24, -0.11] },
            pivot: [0.8700, -0.1750], deg: 40 },
    tex: `${here}/converted/pony_coupe_67_v04`, skins: /^pony_coupe_67_blue_512x256$/ },
  // THE OWNER'S 2026-11-26/27 SN95 (cars-1127, "You can add/update the models
  // 11/26 and 11/27"): SN95_AtlanticBlue_HD_v10, an unbadged 1996 pony coupe
  // (9,992 tris, 2048x1024 HD PBR box-filtered to 512x256, 19-inch authored
  // wheels, 668 mm tyres). Its nose is Blender -Y, so the conversion turned it
  // 180 deg about the vertical (scratch conv.py) before the usual OBJ export.
  // The mirror housings are separate objects (Mirror_L/R), kept; the clear
  // fluted headlamp covers go to the covers by the material rule. A NEW catalog
  // row (no SN95 in the GT4 sheet); length to the published 181.5 in (4.610 m).
  // 2026-12-06 (cars-1206): SN95_AtlanticBlue_HD_v26 replaces v10. The delivery's
  // Game folder holds the game's files in the game frame and scale (body 9,920
  // faces with the mirrors, clear covers 80, stock 19-in wheels 1,000 tris a
  // corner UV'd onto the one 512x256 sheet): copied verbatim (`game`).
  { key: 'pony_coupe_96', game: `${here}/converted/pony_coupe_96_v26` },

  // The owner's 2026-10-02 set ("Integra, S2000, and Prelude have been
  // added"), same layout (Body + Wheel_FL/FR/RL/RR, nose -Z, matte alpha 128),
  // each sized to its GT4 sheet:
  //   Liftback 95 = Honda INTEGRA TYPE R (DC2): 4380 mm, wb 2570 (FF underbody,
  //                 512x256). Reference-derived from OUTPISTON's Sketchfab
  //                 Integra, CC BY-NC-SA 4.0 (Cars/Liftback_95_PSX/READ_ME_FIRST).
  //   Roadster 99 = Honda S2000 `99: 4135 mm, wb 2400. 2026-10-04: v06,
  //                 the final independent rebuild (Cars/S2000_Independent_
  //                 Textured_v06: 3,466 tris with the wheels, red 512x256
  //                 with an underbody), GLB -> converted/roadster_99_v06 by
  //                 glb2obj.py. Replaced v02 (2026-10-03), which had replaced
  //                 Roadster_99_Original/Revision_02.
  //   Coupe 99    = Honda PRELUDE (5th gen) `96-`98: 4520 mm, wb 2585
  //                 (Revision_04, FF underbody, 512x256).
  // 2026-10-18: Integra_Textured_v15 (glb2obj.py -> converted/liftback_95);
  // its clear lamp covers rode as the lens variant, the body kept the rest.
  // 2026-12-15 (cars-1215): Integra_HD_v20 (Assembled.glb: body 10,928 tris + two mirrors 868 + two clear headlamp
  // covers 180 = 11,976, eight-spoke rims 648 + tyres 352 a corner at the WheelFitment.json sockets: wb 2.570,
  // track 1.480 / 1.470, tyre radius 0.298; 4.380 x 1.695 x 1.320 m as delivered). The two clear covers go to the
  // covers by the material rule; v20 has NO clear tail cover, so the lens variant (it needs a head and a tail
  // cover) is gone: no shell carries one any more. 2048x1024 HD set box-filtered to the 512 sheet (hd2sheet.py);
  // rims and tyres on a dedicated textures/wheel.png (wheelsheet.py). converted/liftback_95_v20.
  // 2026-12-17 (cars-props-1217 round 2): the owner's newest finished delivery (glb2obj -> wheelsheet -> hd2sheet; see HANDOFF).
  // exhaust (tools/exhaust-check.py, 12-23): 4 mm up, as far as the bumper's lip lets it; the box ends under that lip
  { key: 'liftback_95', plateSeat: { x: [0.19, 0.248], z: 2.0, y: [[0.329, 0.329], [0.368, 0.356], [0.5, 0.514], [0.568, 0.568]] },
    exhaust: { box: { x: [0.26, 0.51], y: [0.17, 0.3185], z: [1.6, 2.13] }, inside: 0, y: 0.2805, hold: 1.66, welded: 1 }, obj: `${here}/converted/liftback_95_v23/liftback_95_v23.obj`,
    tex: `${here}/converted/liftback_95_v23`, skins: /^liftback_95_512x256$/,
    gt4LengthM: 4.380, dropMtl: /^Clear_lens$/ },
  // 2026-10-10: roadster_99 v07 (3,636 tris), converted/roadster_99_v07, its
  // atlas renamed roadster_99_red_512x256.
  // 2026-11-01: S2000_Independent_Textured_v08, converted/roadster_99_v08; its
  // clear Headlight_Lenses and Taillight_Lenses covers are left off.
  // 2026-11-11: S2000_Independent_Textured_v12 (9,997 tris; HD 2048x1024 PBR),
  // converted/roadster_99_v12, sheet box-filtered to 512x256 (see civic_eg);
  // its clear Headlight_Lenses / Taillight_Lenses covers are left off.
  // 2026-12-17 (cars-props-1217 round 2): the owner's newest finished delivery (glb2obj -> wheelsheet -> hd2sheet; see HANDOFF).
  // S2000_HD_v17 (AP1): head and tail clear covers (AP1_ClearCover) go to the covers; rims + tyres on textures/wheel.png.
  { key: 'roadster_99', obj: `${here}/converted/roadster_99_v17/roadster_99_v17.obj`,
    tex: `${here}/converted/roadster_99_v17`, skins: /^roadster_99_red_512x256$/,
    gt4LengthM: 4.135, dropMtl: /^AP1_ClearCover$/ },
  // 2026-12-13 (cars-1213, owner: "please work in the new/updated car models"): Prelude_TypeS_v16 (carmine; non-wheel 19,180 tris: the 16,868
  // main mesh, lamp reflectors / bulbs, exhausts; the two clear headlamp covers go to the covers by the material
  // rule; stock rim + tyre modules -> wheelsheet.py, textures/wheel.png) replaces the 10-02 first build (2,528
  // tris) under the same key and sheet name. converted/coupe_99_v16.
  // 2026-12-14 (cars-1214): Prelude_TypeS_v19 (new mirror assemblies welded to the body, v18's cowl, vents and
  // panel joints; non-wheel 14,998 tris, was 19,180; the standard exterior GLB, not the cockpit's split-mirror
  // variant), converted/coupe_99_v19.
  { key: 'coupe_99', obj: `${here}/converted/coupe_99_v19/coupe_99_v19.obj`,
    tex: `${here}/converted/coupe_99_v19`, skins: /^coupe_512x256$/,
    gt4LengthM: 4.520, dropMtl: /^Clear_headlamp/ },

  // Ripped PS1-era cars from the owner's Cars folder (2026-09-25: "add these
  // vehicles as traffic"), converted by convert_rip.py - aligned, sized to
  // the real car, wheels split out, every source page baked onto one 512
  // atlas (the one exemption from the 256 clamp: ConfigureTextureImporters).
  // Configs in rips/.
  // crown_victoria is now the owner's own full-size sedan (2026-10-12,
  // Crown_Victoria_Independent_v06 Passenger_Silver), unbadged; the rip it
  // replaced stays in converted/crown_victoria. 5385 mm, the '98-'02 P71.
  // 2026-12-14 (cars-1214): Crown_Victoria_Traffic_v11, the traffic family rebuilt (near car 9,450-9,930 tris with
  // four 528-tri wheels ON the body atlas: no wheel sheet; no clear cover; opaque glass). Its TrafficImport GLBs are
  // made for this exporter (Body + Wheel_FL/FR/RL/RR, named by the traffic key). ONE paint a key: the folder's
  // sheet is the 4x4 box of the delivered 2048x1024 atlas under the game's old sheet name. converted/<key>_v11
  // (fullsize_01 and the three 10-12 liveried folders removed).
  // 2026-12-24 (cars6-1224, his slide 5: the old full-size sedan of the pack leaves the traffic for this one): `far`, the
  // delivery's one-mesh _Far.glb (glb2obj.py), and five more paints, the delivery's own palette (recolour.py).
  { key: 'crown_victoria', obj: `${here}/converted/crown_victoria_v11/crown_victoria_v11.obj`,
    far: `${here}/converted/crown_victoria_v11/crown_victoria_v11_far.obj`, farPlate: { y: 0.815, by: 0.068 },
    tex: `${here}/converted/crown_victoria_v11`, skins: /^fullsize_01(_(cream|blue|dark_red|green|charcoal))?_512x256$/, gt4LengthM: 5.385 },
  { key: 'camry_2001',     obj: `${here}/converted/camry_2001/camry_2001.obj`,
    tex: `${here}/converted/camry_2001`, skins: /^camry_2001_atlas_512$/ },
  { key: 'ford_transit', evenGlass: { at: [0.9408, 1.4080, -1.3881], n: [-0.1639, 0.0000, 0.9865], faces: 11 },   obj: `${here}/converted/ford_transit/ford_transit.obj`,
    tex: `${here}/converted/ford_transit`, skins: /^ford_transit_atlas_512$/ },
  // The owner's 2026-10-12 set: R32 v05 (player), Accord coupe v05 (player),
  // Accord sedan v05 and the three liveried full-size sedans (traffic).
  // `lens`: the owner's lens test B (2026-10-16, R32_LensTest_v04 via
  // blend2obj.py) - the same car with recessed lamp optics and two separate
  // clear-cover objects - written beside the body as the shell's LENS VARIANT.
  // 2026-10-26: R32_Refined_v09 (KH2 gun grey paint, recessed projector
  // optics behind a clear front cover, crowned opaque colored rear lenses,
  // mirror inserts; 9,970 tris), converted/gtr_89_v09, atlas R32_KH2_512x256
  // copied in as gtr_89_512x256 (the lamp mask is unchanged). The body keeps
  // the mirrors and the opaque ColoredLamp_Lenses; the clear Headlight_Lenses
  // is left off. v09 has no rear clear cover, so the lens test B (the
  // 2026-10-16 R32_LensTest_v04 body) is retired with the shell it matched.
  // 2026-12-13 (cars-1213, owner: "please work in the new/updated car models"): R32_KH2_HD_v17 (modular body 16,886 tris with the spoiler, the
  // mirror assemblies and the opaque ColoredLamp_Lenses; the clear Headlight_Lenses go to the covers; its first HD
  // set). The delivery has NO wheels ("production wheel library IDs are pending"): the game's own v09 R32 wheels
  // are carried over onto the v17 mounts (2-3 mm apart, same 0.316 m radius) on textures/wheel.png = the v09 atlas
  // (carry_wheels.py). converted/gtr_89_v17.
  // exhaust: ended 17 mm before the bumper line, on the reference R32 33; the height is right
  { key: 'gtr_89', plateSeat: { x: [0.26, 0.3], z: 2.1, y: [[0.367, 0.367], [0.402, 0.398], [0.437, 0.42], [0.536, 0.572], [0.58, 0.604], [0.65, 0.65]] },
    exhaust: { box: { x: [0.37, 0.63], y: [0.19, 0.37], z: [1.69, 2.28] }, inside: 0.033 },
    obj: `${here}/converted/gtr_89_v17/gtr_89_v17.obj`,
    tex: `${here}/converted/gtr_89_v17`, skins: /^gtr_89_512x256$/, gt4LengthM: 4.545,
    parts: ['Body', 'Spoiler', 'Mirror_L', 'Mirror_R', 'MirrorGlass_L', 'MirrorGlass_R', 'ColoredLamp_Lenses'] },
  // 2026-11-01: Accord_Coupe_Independent_v09 (Nighthawk black), converted/coupe_03_v09;
  // the clear Headlight_Lens covers are left off.
  // 2026-11-30 (cars-1130): Accord_Coupe_HD_v18 (finished 11-28, Nighthawk Black Pearl,
  // 9,999 tris with four 188-tri wheels, 2048x1024 HD PBR box-filtered to 512x256),
  // converted/coupe_03_v18 (nose already Blender +Y: no turn). Delivered 4.758 m long,
  // wb 2.670, tracks 1.554/1.534, tyres 652 mm (the real 6th-gen coupe); scaled, as v09
  // was, to the row's 4.680 m. Mirrors are separate (MirrorHousing_L/R); the clear
  // Headlight_Lens objects (Accord_Clear_Cover) are left out of `parts`: they go to the covers.
  // 2026-12-21 (cars-1221): Accord_Coupe_HD_v23 (body + fittings 11,999: markers, fender inserts, door pulls, fuel
  // flap and parked wipers now kept too; the two Accord_Clear_Cover headlamp covers go to the covers by dropMtl).
  // Its 680 rim + 320 tyre per corner are painted off the BODY atlas, so conv2 merged Rim_XX + Tire_XX into
  // Wheel_XX (UVs untouched, no wheel sheet), as v18's wheels were. converted/coupe_03_v23 (v18 folder kept).
  // exhaust: the tips stood 11 cm past the bumper's lower edge like two rods and everything hung under it (silencers 98 mm).
  // On the reference Accord coupe tip and edge end together, 0.268 up. This bumper tucks further under, its edge is 0.245 up
  // at z 2.13: tips right under it and 4 cm past, silencers behind it, 44 mm nearer the middle (reference 0.515) or their
  // outer corners come through the bumper
  { key: 'coupe_03', exhaust: { box: { x: [0.5, 0.73], y: [0.13, 0.26], z: [1.7, 2.26] }, inside: 0.231, y: 0.216, x: 0.575, hold: 2.063, silencer: { to: 2.07, y: 0.265 } },
    obj: `${here}/converted/coupe_03_v23/coupe_03_v23.obj`,
    tex: `${here}/converted/coupe_03_v23`, skins: /^coupe_03_512x256$/, gt4LengthM: 4.680,
    dropMtl: /^Accord_Clear_Cover$/ },
  // 2026-11-01, three new hand-only shells:
  //  fixed_roof_99    C5_DarkBowlingGreen_v04 closed/raised pop-ups (a 2000 fixed
  //                   roof), on the new catalog row Chevrolet Corvette Z06 (C5) `99;
  //                   GT4's Z06 (C5) is 4566 mm.
  //  pony_fastback_69 Mustang_WinterBlue_v04 (a 1969 fastback), kept at its
  //                   delivered 4.755 m (GT4 has no `69 row to scale it to).
  //  gt_hardtop_73    Kenmeri_Refinement_v03 (KPGC110), built to GT4's own 2610 mm
  //                   wheelbase and 1395/1375 mm tracks, so kept at its size.
  // Clear lens covers are left off on all three.
  // 2026-12-13 (cars-1213, owner: "please work in the new/updated car models"): C5_DarkBowlingGreen_HD_v07 closed / raised (non-wheel 16,658
  // tris; the two clear Lens_L/R covers go to the covers / covers_up; five-spoke 17 / 18 in rims + tyres are
  // separate modules -> wheelsheet.py, textures/wheel.png; its first HD set), converted/fixed_roof_99_v07.
  // exhaust (tools/exhaust-check.py, 12-23): 12 mm up, the four mouths under the arch of the bumper instead of below it
  { key: 'fixed_roof_99', exhaust: { box: { x: [0.06, 0.65], y: [0.22, 0.35], z: [1.73, 2.15] }, inside: 0, y: 0.286 }, obj: `${here}/converted/fixed_roof_99_v07/fixed_roof_99_v07.obj`,
    lampsUp: `${here}/converted/fixed_roof_99_v07/fixed_roof_99_v07_up.obj`,
    tex: `${here}/converted/fixed_roof_99_v07`, skins: /^fixed_roof_99_green_512x256$/,
    gt4LengthM: 4.566, parts: ['Body', 'HeadlightCarrier_L', 'HeadlightCarrier_R', 'MirrorGlass_L', 'MirrorGlass_R',
                               'MirrorShell_L', 'MirrorShell_R', 'MirrorStem_L', 'MirrorStem_R'] },
  // 2026-12-22 (cars2-1222): GTO_HD_v11 closed / raised (body 14,638 / 14,976 with mirrors and parked wipers; opaque
  // glass, no clear cover), a NEW shell for the catalog's eight 3000GT rows. Kept at its delivered size: its wheelbase
  // IS the sheet's 2.470 m. Rims + tyres -> wheelsheet.py, textures/wheel.png. converted/gt_coupe_92_v11. Red is the
  // delivery; black, blue, silver and white are the same map through its paint mask (recolour.py).
  { key: 'gt_coupe_92', obj: `${here}/converted/gt_coupe_92_v11/gt_coupe_92_v11.obj`,
    lampsUp: `${here}/converted/gt_coupe_92_v11/gt_coupe_92_v11_up.obj`,
    tex: `${here}/converted/gt_coupe_92_v11`, skins: /^gt_coupe_92_(red|black|blue|silver|white)_512x256$/ },
  // 2026-12-17 (cars-props-1217 round 2): the owner's newest finished delivery (glb2obj -> wheelsheet -> hd2sheet; see HANDOFF).
  // Mustang_HD_v09: steel rims + tyres on textures/wheel.png; its first HD set.
  // exhaust (tools/exhaust-check.py, 12-23): the tips hung 47 mm free under the valance
  { key: 'pony_fastback_69', exhaust: { box: { x: [0.43, 0.51], y: [0.18, 0.3], z: [2.02, 2.27] }, inside: 0, y: 0.271 }, obj: `${here}/converted/pony_fastback_69_v09/pony_fastback_69_v09.obj`,
    tex: `${here}/converted/pony_fastback_69_v09`, skins: /^pony_fastback_69_blue_512x256$/, closeRims: true },
  // 2026-12-13 (cars-1213): Kenmeri_Silver_HD_v04 (landed 18:28 that day, complete: README, hashes, ZIP; non-wheel
  // 15,596 tris; the clear Headlight_Lenses go to the covers; steel rims + tyres are separate modules ->
  // wheelsheet.py, textures/wheel.png; its first HD set), kept at its delivered size as v03 was (wb 2.610).
  // converted/gt_hardtop_73_v04.
  // 2026-12-14 (cars-1214): Kenmeri_Silver_HD_v07 (the rear body repair: bumper corners, lamp seats, the crease
  // under the rear glass; non-wheel 14,902 tris), converted/gt_hardtop_73_v07.
  // exhaust: the two big pipes are the car's and stay in sight, but they ended 32 mm BEHIND the chrome bumper and the
  // silencer hung 133 mm under the valance. No reference model of this car: pipes just before the bumper, right under the edge
  { key: 'gt_hardtop_73', exhaust: { box: { x: [0.44, 0.69], y: [0.15, 0.3], z: [1.95, 2.41] }, inside: 0.030, y: 0.264 },
    obj: `${here}/converted/gt_hardtop_73_v07/gt_hardtop_73_v07.obj`,
    tex: `${here}/converted/gt_hardtop_73_v07`, skins: /^gt_hardtop_73_silver_512x256$/, closeRims: true,
    dropMtl: /^Headlight_clear/ },
  // 2026-10-18: R34_Bayside_Blue v05 (every R34 GT-R) and Charger_Independent
  // v01 (the Charger 440 R/T `70), via glb2obj.py. The R34's two clear covers
  // ride as its lens variant; the Charger's one cover object has no head/tail
  // split, so it is left off (the lamps are painted on the atlas under it).
  // 2026-12-06 (cars-1206): R34_Bayside_Blue_v15 (Fitment/..._StockPreview.glb:
  // exterior 16,508 tris, opaque moulded rear lenses on the atlas, one clear
  // headlamp cover -> the covers by the material rule; the old lens variant is
  // gone). 2048x1024 HD set box-filtered to the 512 sheet (hd2sheet.py); its
  // six-spoke rims and tyres are separate modules: wheelsheet.py puts them on a
  // dedicated textures/wheel.png. converted/gtr_99_v15.
  { key: 'gtr_99', obj: `${here}/converted/gtr_99_v15/gtr_99_v15.obj`,
    tex: `${here}/converted/gtr_99_v15`, skins: /^gtr_99_512x256$/, gt4LengthM: 4.600,
    parts: ['Body', 'Rear_Molded_Lenses', 'MirrorFootStalk_L', 'MirrorFootStalk_R', 'MirrorHousing_L', 'MirrorHousing_R', 'MirrorGlass_L', 'MirrorGlass_R'] },
  // 2026-12-23 (cars5-1223): R33_HD_v05 (his 1997 twin-turbo coupe: exterior 14,566 without the two swept headlamp glasses,
  // which go to the covers; parked wipers and mirrors kept; opaque glass), a NEW shell for the catalog's eight R33 rows and two NISMO cars, off the
  // R32's body. Kept at its delivered size: its wheelbase IS the sheet's 2.720 m. Rims + tyres -> wheelsheet.py,
  // textures/wheel.png. converted/gtr_97_v10. Silver is the delivery; the other six are the same map through its paint
  // mask (recolour.py).
  // exhaust: v10 has the real car's cut-out and its pipes hang in it as on his reference model (50 mm of air over them): not moved, no
  // `exhaust` row; tools/exhaust-check.py holds them to that measure (MEASURED).
  // 2026-12-24 (cars6-1224): R33_HD_v10 (front ducts, roof shoulder, a cut-out for the pipes, new wheels: 19 inch, a lip that is 77 %
  // of the tyre, the tyre's outside unchanged) in the place of v05; the two splits v05 had are gone.
  { key: 'gtr_97', plateSeat: { blank: { x: [0, 0.153], y: [0.421, 0.575], z: [2.245, 2.26] } },
    obj: `${here}/converted/gtr_97_v10/gtr_97_v10.obj`,
    tex: `${here}/converted/gtr_97_v10`, skins: /^gtr_97_(silver|black|blue|purple|red|white|yellow)_512x256$/,
    dropMtl: /^R33_swept_outer_glass$/, closeRims: true, evenGlass: true },
  // 2026-12-24 (cars5-1223): S14_HD_v05 (his 1997 coupe of the later series, narrow lamps: exterior 11,892 without the two headlamp
  // glasses, which go to the covers; parked wipers front and rear, mirrors, low wing), a NEW shell for the catalog's five rows of
  // that body, off the RX-7's. Kept at its delivered size: its wheelbase IS the sheet's 2.525 m. Rims + tyres -> wheelsheet.py,
  // textures/wheel.png. Red is the delivery; the other six are the same map through its paint mask (recolour.py).
  // 2026-12-24 (cars6-1224): S14_HD_v06 (mirrors that sweep back, windscreen corners, lamp ends, rear corners) in the place of v05;
  // the frame of its rear side window is whole, our repair of it is gone. converted/coupe_97_v06.
  { key: 'coupe_97', plateSeat: { blank: { x: [0, 0.154], y: [0.410, 0.567], z: [2.214, 2.228] } },
    obj: `${here}/converted/coupe_97_v06/coupe_97_v06.obj`,
    tex: `${here}/converted/coupe_97_v06`, skins: /^coupe_97_(red|black|blue|green|silver|white|yellow)_512x256$/,
    dropMtl: /^S14_projector_outer_glass$/, closeRims: true },
  // 2026-12-13 (cars-1213, owner: "please work in the new/updated car models"): Charger_BurntOrange_HD_v06 (a 1969 R/T, burnt orange; body
  // 10,268 + the one door mirror 340 tris, no clear cover; pressed five-slot road wheels + redline tyres are
  // separate modules -> wheelsheet.py, textures/wheel.png; its first HD set) replaces Charger_Independent_v01 under
  // the same key (the catalog's one Charger row of the owner's, the 440 R/T `70). converted/charger_70_v06.
  // exhaust (tools/exhaust-check.py, 12-23): the mouths hung 21 mm free under the edge
  { key: 'charger_70', exhaust: { box: { x: [0.33, 0.45], y: [0.31, 0.39], z: [2.5, 2.67] }, inside: 0, y: 0.365 }, obj: `${here}/converted/charger_70_v06/charger_70_v06.obj`,
    tex: `${here}/converted/charger_70_v06`, skins: /^charger_70_512x256$/, gt4LengthM: 5.283 },
  // 2026-10-26: the owner's fourth-generation turbo liftback
  // (Supra_MKIV_GlossBlack_v37: unbadged, gloss black, 10,000 tris; mirrors in
  // the Body), on the catalog's two `97 rows of that body. GT4: 4520 mm, wb
  // 2550. The four clear LensCover_* objects are left off.
  // 2026-12-13 (cars-1213, owner: "please work in the new/updated car models"): Supra_MKIV_GlossBlack_HD_v47 (10,000 body tris in 45 objects:
  // seated lamps, carriers, handles, mirrors, the wing; the four flush clear LensCover_* shells go to the covers by
  // the material rule; five-spoke 17 in rims + tyres are separate modules -> wheelsheet.py, textures/wheel.png; its
  // first HD set), converted/gt_liftback_97_v47.
  // 2026-12-17 (cars-props-1217 round 2): the owner's newest finished delivery (glb2obj -> wheelsheet -> hd2sheet; see HANDOFF).
  { key: 'gt_liftback_97', evenGlass: { at: [0.8779, 0.9151, -0.2713], n: [-0.2334, 0.0000, 0.9724], near: .0008, faces: 20 }, obj: `${here}/converted/gt_liftback_97_v49/gt_liftback_97_v49.obj`,
    tex: `${here}/converted/gt_liftback_97_v49`, skins: /^gt_liftback_97_512x256$/, gt4LengthM: 4.520,
    dropMtl: /flush_clear_optical_shells/,
    pinHidden: [{ objects: /^Tail_/, from: 'RearLampCarrier_1' }, { objects: /^Head_/, from: 'LensSeal__Headlight_housing_1' }] },
  // 2026-12-21 evening (cars2-1221): Accord_Sedan_Traffic_v11 (the near car: body 7,294 + mirrors 376, four 532-tri
  // wheels ON the body atlas, two clear headlamp covers -> the covers; its first HD set and mask). The sheet's alpha
  // is a finish weight in this delivery: stage_carhd_fix.py turns it into the game's 128 / 255 class. converted/sedan_98_v11.
  // (cars6-1224: and its far mesh, `far`.)
  // exhaust: the tip stood 14 cm past the bumper's lower edge and the silencer hung 137 mm under it; on the reference Accord
  // sedan tip and edge end together, 0.248 up, silencer 0.25. This bumper's edge is 0.248 up at z 2.16, the floor 0.22: tip
  // right under the edge and 5 cm past it, silencer into the floor
  { key: 'sedan_98', plateSeat: { x: [0.2, 0.212], z: 2.1, y: [[0.579, 0.579], [0.672, 0.656], [0.8, 0.816], [0.9, 0.9]] },
    exhaust: { box: { x: [0.42, 0.63], y: [0.1, 0.22], z: [1.88, 2.3] }, inside: 0.148, y: 0.210, hold: 2.155, silencer: { to: 2.16, y: 0.225 } },
    obj: `${here}/converted/sedan_98_v11/sedan_98_v11.obj`, far: `${here}/converted/sedan_98_v11/sedan_98_v11_far.obj`, farPlate: { y: 0.716, by: 0.027 },
    tex: `${here}/converted/sedan_98_v11`, skins: /^sedan_98(_(white|silver|blue|dark_red|green))?_512x256$/, gt4LengthM: 4.680,
    dropMtl: /^Accord_Clear_Cover$/,
    // the mirrors' feet stood 60 mm further back than the arm needs, before the glass's lower inner corner as the driver
    // sees it: 9 % of the far picture (12-22)
    corners: [{ why: 'mirror feet clear of the glass', objects: /^MirrorFoot_[LR]$/, list: [
      [[0.7571, 0.9885, -0.6284], [0.7571, 0.9885, -0.6700]], [[0.7597, 0.9905, -0.5880], [0.7597, 0.9905, -0.6480]],
      [[0.7817, 0.9885, -0.6284], [0.7817, 0.9885, -0.6700]], [[0.7843, 0.9905, -0.5880], [0.7843, 0.9905, -0.6480]],
      [[0.7884, 0.9244, -0.5870], [0.7884, 0.9244, -0.6380]], [[0.8131, 0.9244, -0.5870], [0.8131, 0.9244, -0.6380]]] }] },
  // 2026-12-14 (cars-1214): the three service liveries of Crown_Victoria_Traffic_v11 (see crown_victoria).
  { key: 'fullsize_taxi', obj: `${here}/converted/fullsize_taxi_v11/fullsize_taxi_v11.obj`,
    far: `${here}/converted/fullsize_taxi_v11/fullsize_taxi_v11_far.obj`, farPlate: { y: 0.815, by: 0.068 },
    tex: `${here}/converted/fullsize_taxi_v11`, skins: /^fullsize_taxi_512x256$/, gt4LengthM: 5.385 },
  { key: 'fullsize_police', obj: `${here}/converted/fullsize_police_v11/fullsize_police_v11.obj`,
    far: `${here}/converted/fullsize_police_v11/fullsize_police_v11_far.obj`, farPlate: { y: 0.812, by: 0.069 },
    tex: `${here}/converted/fullsize_police_v11`, skins: /^fullsize_police_512x256$/, gt4LengthM: 5.385 },
  { key: 'fullsize_trooper', obj: `${here}/converted/fullsize_trooper_v11/fullsize_trooper_v11.obj`,
    far: `${here}/converted/fullsize_trooper_v11/fullsize_trooper_v11_far.obj`, farPlate: { y: 0.815, by: 0.069 },
    tex: `${here}/converted/fullsize_trooper_v11`, skins: /^fullsize_trooper_512x256$/, gt4LengthM: 5.385 },
];

// THE SYNTHETIC 5A TEST CARS (carparts stage 2): box-built cars with every
// opening-panel name (tools/carmodels/test/make_test_car.py -> glb2parts.py).
// Exported ONLY when named on the command line, never in a full run, and never
// in the catalog: `node export_models.mjs test5a_2door test5a_4door`.
const TEST_MODELS = ['test5a_2door', 'test5a_4door'].map(k => ({
  key: k, test: true, obj: `${here}/test/out/${k}/${k}.obj`, tex: `${here}/test/out/${k}/textures`,
  opening: `${here}/test/out/${k}/${k}_parts.json`,
}));
// ...and a stand-in with every panel, cut out of the fastback_96's own two bodies (test/cut_standin.mjs): the proof of a
// pop-up car that opens, before a real one exists. Its parts are sawn, not drawn: the limits do not apply to it.
TEST_MODELS.push({
  key: 'test5a_popup', test: true, obj: `${here}/test/out/test5a_popup/test5a_popup.obj`, lampsUp: `${here}/test/out/test5a_popup/test5a_popup_up.obj`,
  tex: `${here}/test/out/test5a_popup/textures`, opening: `${here}/test/out/test5a_popup/test5a_popup_parts.json`,
  gt4LengthM: 4.520, closedCap: 40000, openCap: 40000,
});
// ...and the real Type X (v20) with its front cover and fenders cut along the gaps it draws (test/cut_typex.mjs)
TEST_MODELS.push({
  key: 'test5b_nose', test: true, obj: `${here}/test/out/test5b_nose/test5b_nose.obj`, lampsUp: `${here}/test/out/test5b_nose/test5b_nose_up.obj`,
  tex: `${here}/test/out/test5b_nose/textures`, opening: `${here}/test/out/test5b_nose/test5b_nose_parts.json`,
  gt4LengthM: 4.520, closedCap: 40000, openCap: 40000,
});

/// SECTION 5A CAPS (carparts decision 3): the closed set inside the rev45 cap,
/// the open-only set inside its own pilot cap. A car over either is refused.
// (CM_CAP_CLOSED / CM_CAP_OPEN: test/test_caps.mjs lowers them to prove the refusal)
const CLOSED_CAP = +(process.env.CM_CAP_CLOSED || 10000);
// (`closedCap` on a model's entry: that car's own limit for the closed set, from its notes; the HD shells pass 10,000)
// THE LOOSE PANELS (Bumper_*, Fender_*, 2026-12-24) bring their own rears, crash bars and wheel wells: extra open-only triangles.
const LOOSE_OPEN_EXTRA = +(process.env.CM_CAP_LOOSE || 1200);
const OPEN_CAP_2DOOR = +(process.env.CM_CAP_OPEN || 3000), OPEN_CAP_4DOOR = +(process.env.CM_CAP_OPEN || 3500);
const tris = faces => faces.reduce((a, f) => a + Math.max(0, f.length - 2), 0);

// `node export_models.mjs civic_eg` re-exports one model and leaves the rest
// of the folder exactly as it is.
const only = process.argv.slice(2);

// Not liveries: a specular map, a shading swatch, the pickup's UV template, and
// the one model that paints its wheels off a sheet of their own — copied
// alongside the liveries but never offered as a colour.
const NOT_A_SKIN = new Set(['metallic', 'shade', 'pickup', 'uv', 'windows', 'lines', 'details', 'wheel']);

function parseObj(file) {
  const txt = fs.readFileSync(file, 'utf8');
  const v = [], vt = [], vn = [], objects = [];
  let cur = null, mtl = '';
  for (const raw of txt.split(/\r?\n/)) {
    const line = raw.trim();
    if (line.startsWith('v ')) { const p = line.split(/\s+/); v.push([+p[1], +p[2], +p[3]]); }
    else if (line.startsWith('vt ')) { const p = line.split(/\s+/); vt.push([+p[1], +p[2]]); }
    else if (line.startsWith('vn ')) { const p = line.split(/\s+/); vn.push([+p[1], +p[2], +p[3]]); }
    else if (line.startsWith('o ')) { cur = { name: line.slice(2).trim(), faces: [] }; objects.push(cur); }
    else if (line.startsWith('usemtl ')) mtl = line.slice(7).trim();
    else if (line.startsWith('f ')) {
      if (!cur) { cur = { name: 'body', faces: [] }; objects.push(cur); }
      const f = line.split(/\s+/).slice(1).map(c => {
        const [a, b, n] = c.split('/');
        return { v: +a, vt: b ? +b : 0, vn: n ? +n : 0 };
      });
      f.mtl = mtl;
      cur.faces.push(f);
    }
  }
  return { v, vt, vn, objects };
}

/// `dropMtl` (2026-11-11): an object that mixes a clear cover with atlas-painted
/// faces (the Viper v13's Headlight_Lens_L/R carry their gasket on the body
/// sheet) keeps the painted faces and loses only the faces of the cover's own
/// material, which the OBJ path would paint opaque.
const keepFace = (m, f) => !m.dropMtl || !m.dropMtl.test(f.mtl || '');

/// THE CLEAR LAMP COVERS (owner, 2026-11-11: "Why don't I see the headlight
/// lens on cars? I specifically made these layers to cover the headlight
/// textures"). Until then every clear cover was left off - the OBJ path paints
/// a mesh with the body's opaque material. Now the rule is the import's, not a
/// car's: every face of a cover material that the body does NOT keep (an
/// object outside `parts`, or a face `dropMtl` takes off a kept object) goes to
/// `${key}_covers.obj` (and `${key}_covers_up.obj` from the lamps-up source),
/// through exactly the transform the body went through (the same file, the same
/// scale), and the baker draws it with PSX/CarLens over the body.
/// A cover material is named clear / cover / glass, and is not a coloured or
/// opaque part or the body's own atlas material.
const isCoverMtl = n => /clear|cover|glass/i.test(n || '') && !/opaque|colou?red|atlas|enamel|paint|mirror/i.test(n || '');
/// A model's own cover materials (`cover`, 2026-11-16: the S13's clear headlamp
/// covers are "Fluted front glazing"), on top of the rule above.
const isCover = (m, n) => isCoverMtl(n) || (!!m.cover && m.cover.test(n || ''));
function coverFaces(m, src) {
  const out = [];
  for (const o of src.objects) {
    if (wheelSlot(o.name)) continue;
    const kept = !m.parts || m.parts.includes(o.name);
    for (const f of o.faces) {
      if (!isCover(m, f.mtl)) continue;
      if (!kept || !keepFace(m, f)) out.push(f);
    }
  }
  return out;
}
const coverReport = [];

/// Group name -> the game's wheel slot, or null for bodywork. The pack spells
/// these four different ways across its folders — WheelFL, wheel_FL, wheel.FR,
/// and one typo'd `wheell_.RL` — so match on letters only and read the corner
/// off the end rather than trying to enumerate the separators.
function wheelSlot(name) {
  const n = name.replace(/[^a-z]/gi, '').toLowerCase();
  if (!n.startsWith('wheel')) return null;
  const m = /(fl|fr|rl|rr)$/.exec(n);
  return m ? `wheel_${m[1].toUpperCase()}` : null;
}

/// THE EXHAUST RULE (12-22, the NSX v41 and the 22B v12: pipes that stand out behind the bumper and hang under it, in
/// the delivered files). A step of the export, not an edit of the converted mesh, so that the next delivery goes
/// through it too. In game metres, nose at -Z, after the car has its scale (the 22B's pipe was its rearmost point: the
/// scale is taken from the file as delivered and nothing but the exhaust moves).
///   box    |x|, y and z limits; every connected part that lies wholly inside one is the exhaust
///   inside how far the tip must end before the rearmost point of the bodywork (under 0.6 m)
///   y, x   height and |x| of the tip's middle (left out = as delivered); sideways the whole exhaust goes, hold or not
///   hold   parts up to this z stay, the pipe behind it is shortened; left out = the whole exhaust moves as one piece
///   welded 1 or -1: a pipe that is one mesh with the floor, on that side; needs `hold` past its foremost ring; keep the box clear of the bumper's lip
///   silencer { to, y }: what lies up to this z (as delivered) gets its middle at this height instead of the tip's
/// The numbers come from the detailed reference models of the real cars (Cars/References); of the '73 there is none. A tip that already ends far
/// enough inside is not pulled out. No part in the box = an error: measure the new delivery, do not drop the rule.
function seatExhaust(m, src, what) {
  if (!m.exhaust) return;
  const R = m.exhaust, id = new Map(), par = [];
  const key = i => { const k = src.v[i - 1].map(n => n.toFixed(4)).join(' '); if (!id.has(k)) { id.set(k, par.length); par.push(par.length); } return id.get(k); };
  const root = a => { while (par[a] !== a) a = par[a] = par[par[a]]; return a; };
  const faces = src.objects.filter(o => !wheelSlot(o.name) && (!m.parts || m.parts.includes(o.name))).flatMap(o => o.faces);
  for (const f of faces) for (const c of f) par[root(key(c.v))] = root(key(f[0].v));
  const parts = new Map();
  for (const f of faces) for (const c of f) { const r = root(key(c.v)); if (!parts.has(r)) parts.set(r, new Set()); parts.get(r).add(c.v); }
  const inBox = p => Math.abs(p[0]) >= R.box.x[0] && Math.abs(p[0]) <= R.box.x[1] && p[1] >= R.box.y[0] && p[1] <= R.box.y[1] && p[2] >= R.box.z[0] && p[2] <= R.box.z[1];
  const own = new Set(); let rear = -Infinity;
  for (const s of parts.values()) if ([...s].every(i => inBox(src.v[i - 1]))) for (const i of s) own.add(i);
  // `welded`: the pipe is one mesh with the floor, so it is the faces that lie wholly in the box; its foremost ring holds on (`hold`)
  if (R.welded) for (const f of faces) if (f.every(c => inBox(src.v[c.v - 1]) && src.v[c.v - 1][0] * R.welded > 0)) for (const c of f) own.add(c.v);
  if (!own.size) throw new Error(`${m.key}: exhaust rule finds no part in its box (${what}): measure this delivery and set the box`);
  for (const s of parts.values()) for (const i of s) { const p = src.v[i - 1]; if (!own.has(i) && p[1] < 0.6) rear = Math.max(rear, p[2]); }
  const P = [...own].map(i => src.v[i - 1]), z0 = P.map(p => p[2]), end = Math.max(...P.map(p => p[2])), tip = P.filter(p => p[2] > end - 0.012);
  const mid = k => { const a = tip.map(p => k ? p[1] : Math.abs(p[0])); return (Math.min(...a) + Math.max(...a)) / 2; };
  const dz = Math.min(0, rear - R.inside - end), dy = R.y === undefined ? 0 : R.y - mid(1), dx = R.x === undefined ? 0 : R.x - mid(0);
  for (const p of P) {
    let w = 1, z = p[2] + dz;
    if (R.hold !== undefined) { const t = Math.max(0, (p[2] - R.hold) / (end - R.hold)); z = p[2] + dz * t; w = Math.min(1, t / 0.3); }
    p[0] += Math.sign(p[0]) * dx; p[1] += dy * w; p[2] = z;
  }
  const mm = n => (n * 1000).toFixed(0);
  if (R.silencer) {
    const S = P.filter((p, i) => z0[i] <= R.silencer.to), ys = S.map(p => p[1]);
    if (!S.length) throw new Error(`${m.key}: exhaust rule finds no silencer up to z ${R.silencer.to} (${what})`);
    const up = R.silencer.y - (Math.min(...ys) + Math.max(...ys)) / 2;
    for (const p of S) p[1] += up;
  }
  report.push(`${m.key.padEnd(14)} exhaust (${what}): ${own.size} vertices; tip ended ${mm(end - rear)} mm behind the bodywork, now ${mm(end + dz - rear)}; ${R.hold === undefined ? 'moved' : 'shortened'} ${mm(-dz)} mm, raised ${mm(dy)}, sideways ${mm(dx)}`);
}

/// THE NUMBER PLATE'S SEAT (`plateSeat`, 12-23: recesses cut for a smaller plate than the 305 x 152 mm of a US car, tools/plate-check.py).
/// Heights at the tail are mapped through `y` [[as delivered, as wanted], ...], straight between the pairs, nothing outside them;
/// in full where |x| <= x[0], not at all past x[1], only behind z. Everything there moves together, so walls, rims and trim stay
/// closed. Game metres, before the car is lowered on its smaller tyres. A seat with no corner in it is an error.
///   drawn  true = the drawing stays where it is on the car while the corners move over it (a two-tone line would bend with them)
///   blank  { x, y, z }: the delivery's own plate (every connected part wholly in the box, |x|) is taken out; the game mounts its own
///          (without `y` that is all: a seat that is large enough)
function openPlateSeat(m, src, what) {
  if (!m.plateSeat) return;
  const { x: X, y: Y, z } = m.plateSeat; let n = 0, most = 0;
  if (m.plateSeat.blank) takePart(m, src, m.plateSeat.blank, `plate of the delivery (${what})`);
  if (!Y) return;   // the seat is large enough as it is
  const to = y => { for (let i = 1; i < Y.length; i++) if (y >= Y[i - 1][0] && y <= Y[i][0]) return Y[i - 1][1] + (y - Y[i - 1][0]) / (Y[i][0] - Y[i - 1][0]) * (Y[i][1] - Y[i - 1][1]); return y; };
  const by = src.v.map(p => p[2] < z || Math.abs(p[0]) >= X[1] ? 0 : (to(p[1]) - p[1]) * Math.min(1, (X[1] - Math.abs(p[0])) / (X[1] - X[0])));
  if (m.plateSeat.drawn) for (const o of src.objects) if (!wheelSlot(o.name)) for (const f of o.faces) {
    if (!f.every(c => c.vt) || !f.some(c => Math.abs(by[c.v - 1]) > 1e-6)) continue;
    // the face's own drawing continued in its plane to where each corner goes: d = a * e1 + b * e2 (least squares, d straight up)
    const P = f.map(c => src.v[c.v - 1]), T = f.map(c => src.vt[c.vt - 1]), sub = (a, b) => a.map((q, i) => q - b[i]), dot = (a, b) => a.reduce((t, q, i) => t + q * b[i], 0);
    let e1, e2, t1, t2, D = 0;
    for (let i = 1; i < f.length - 1; i++) { const a = sub(P[i], P[0]), b = sub(P[i + 1], P[0]), k = dot(a, a) * dot(b, b) - dot(a, b) ** 2; if (k > D) [e1, e2, t1, t2, D] = [a, b, sub(T[i], T[0]), sub(T[i + 1], T[0]), k]; }
    if (D < 1e-14) continue;
    f.forEach((c, i) => {
      const d = by[c.v - 1]; if (Math.abs(d) < 1e-6) return;
      const p = e1[1] * d, q = e2[1] * d, a = (p * dot(e2, e2) - q * dot(e1, e2)) / D, b = (q * dot(e1, e1) - p * dot(e1, e2)) / D;
      src.vt.push([T[i][0] + a * t1[0] + b * t2[0], T[i][1] + a * t1[1] + b * t2[1]]); c.vt = src.vt.length;
    });
  }
  src.v.forEach((p, i) => { const d = by[i]; if (Math.abs(d) > 1e-6) { p[1] += d; n++; most = Math.max(most, Math.abs(d)); } });
  if (!n) throw new Error(`${m.key}: plateSeat finds no corner (${what}): measure this delivery, tools/plate-check.py`);
  report.push(`${m.key.padEnd(14)} plate seat (${what}): ${n} corners, at most ${(most * 1000).toFixed(0)} mm`);
}

/// Every connected part of the bodywork that lies wholly in the box (|x|, y, z, game metres) is left out. None = an error.
function takePart(m, src, box, why) {
  const id = new Map(), par = [], key = i => { const k = src.v[i - 1].map(n => n.toFixed(4)).join(' '); if (!id.has(k)) { id.set(k, par.length); par.push(par.length); } return id.get(k); };
  const root = a => { while (par[a] !== a) a = par[a] = par[par[a]]; return a; }, objs = src.objects.filter(o => !wheelSlot(o.name));
  for (const o of objs) for (const f of o.faces) for (const c of f) par[root(key(c.v))] = root(key(f[0].v));
  const out = new Set(), inside = p => ['x', 'y', 'z'].every((a, k) => { const q = k ? p[k] : Math.abs(p[0]); return q >= box[a][0] && q <= box[a][1]; });
  for (const o of objs) for (const f of o.faces) for (const c of f) if (!inside(src.v[c.v - 1])) out.add(root(key(c.v)));
  let n = 0; for (const o of objs) o.faces = o.faces.filter(f => out.has(root(key(f[0].v))) || (n++, false));
  if (!n) throw new Error(`${m.key}: ${why}: no part in the box: measure this delivery`);
  report.push(`${m.key.padEnd(14)} ${why}: ${n} faces left out`);
}

/// A REPAIR OF SINGLE CORNERS that must outlive the next export (12-22: the 22B's mirror glass, set into its housing in
/// the game's OBJ by 3a7ac70f, would have been lost with the first re-export). `corners`: [as delivered, as repaired]
/// for the +x side, in game metres; the -x side is its mirror image. A corner that is not there is an error.
function moveCorners(m, src, what) {
  for (const R of m.corners || []) {
    const ids = new Set(src.objects.filter(o => R.objects.test(o.name)).flatMap(o => o.faces.flat().map(c => c.v)));
    let n = 0; const jobs = [];
    for (const [a, b] of R.list) for (const side of [1, -1]) {
      const hit = [...ids].filter(i => { const p = src.v[i - 1]; return Math.hypot(p[0] - side * a[0], p[1] - a[1], p[2] - a[2]) < 2e-4; });
      if (!hit.length) throw new Error(`${m.key}: ${R.why} (${what}): no corner at ${side * a[0]} ${a[1]} ${a[2]}: measure this delivery, tools/mirror-fit-check.py`);
      for (const i of hit) jobs.push([i, [side * b[0], b[1], b[2]]]);
    }
    for (const [i, p] of jobs) { src.v[i - 1] = p; n++; }
    report.push(`${m.key.padEnd(14)} ${R.why} (${what}): ${n} corners`);
  }
}

/// A HAIRLINE THAT BREAKS INTO DOTS (`hairlines`, 12-24: the Type X's lamp lids and its high brake lamp). A black face behind a gap, or a
/// black side wall, that is thinner than a pixel at any distance draws as a row of dots on light paint. The faces of `objects` that lie wholly
/// in the box (both sides, game metres), wear the swatch `from` (`wall`: only those that do not face along the car) take the swatch `to`
/// (texels of a 512 x 256 sheet, one colour each). `pose` 'body' = only the closed car. With `n` they are lit as the
/// face beside them (a wall that looks up mirrors the sky: white dashes). Another count of faces is an error: measure this delivery.
function paintHairlines(m, src, what) {
  for (const R of m.hairlines || []) {
    if (R.pose && R.pose !== what) continue;
    const at = p => ['x', 'y', 'z'].every((k, i) => { const q = i ? p[i] : Math.abs(p[0]); return q >= R.box[k][0] && q <= R.box[k][1]; });
    src.vt.push([R.to[0] / 512, 1 - R.to[1] / 256]); const id = src.vt.length; let n = 0; if (R.n) src.vn.push(R.n);
    for (const o of src.objects) if (R.objects.test(o.name)) for (const f of o.faces) {
      if (!f.every(c => Math.abs(src.vt[c.vt - 1][0] * 512 - R.from[0]) < .6 && Math.abs((1 - src.vt[c.vt - 1][1]) * 256 - R.from[1]) < .6) || !f.every(c => at(src.v[c.v - 1]))) continue;
      if (R.wall) { const z = f.map(c => src.v[c.v - 1][2]), y = f.map(c => src.v[c.v - 1][1]), x = f.map(c => src.v[c.v - 1][0]), a = [x[1] - x[0], y[1] - y[0], z[1] - z[0]], b = [x[2] - x[0], y[2] - y[0], z[2] - z[0]], g = [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]]; if (Math.abs(g[2]) > .5 * Math.hypot(...g)) continue; }
      for (const c of f) { c.vt = id; if (R.n) c.vn = src.vn.length; } n++;
    }
    if (n !== R.faces) throw new Error(`${m.key}: ${R.why} (${what}): ${n} faces, not ${R.faces}: measure this delivery`);
    report.push(`${m.key.padEnd(14)} ${R.why} (${what}): ${n} faces take the colour beside them`);
  }
}

/// ONE NORMAL FOR A DOOR MIRROR'S GLASS (`evenGlass`, 12-24: the R33's glass is a fan of 16 faces round a middle 2 mm proud, its
/// normals off an even curve by 2 degrees: the road's white line came back from it as a bright zigzag that kinked at every face).
/// true = the parts MirrorGlass_*, their faces that look back along the car (not a rim, not the back of a closed glass); { at, n, faces } = a glass without a name
/// of its own: the faces of each side within 4 mm (`near`) of the plane through `at` (+x side, game metres; the -x side is the mirror image)
/// that look along `n`. Each side takes the mean of its own normals, by area; no corner moves. tools/mirror-fit-check.py, gate 4.
function evenGlass(m, src, what) {
  const R = m.evenGlass; if (!R) return;
  const geo = f => { const [a, b, c] = f.map(k => src.v[k.v - 1]), e = b.map((x, i) => x - a[i]), g = c.map((x, i) => x - a[i]); return [e[1] * g[2] - e[2] * g[1], e[2] * g[0] - e[0] * g[2], e[0] * g[1] - e[1] * g[0]]; };
  const dot = (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2], unit = a => { const l = Math.hypot(...a) || 1; return a.map(x => x / l); };
  const sides = R === true ? src.objects.filter(o => /^MirrorGlass_[LR]$/.test(o.name) && o.faces.length).map(o => [o.name, o.faces, null])
    : [1, -1].map(s => { const at = [s * R.at[0], R.at[1], R.at[2]], n = unit([s * R.n[0], R.n[1], R.n[2]]); return [s > 0 ? 'glass +x' : 'glass -x', src.objects.filter(o => !wheelSlot(o.name)).flatMap(o => o.faces).filter(f => f.every(c => { const d = src.v[c.v - 1].map((x, i) => x - at[i]); return Math.abs(dot(d, n)) < (R.near || .004) && Math.hypot(...d) < .16; })), n]; });
  if (R === true && sides.length !== 2) throw new Error(`${m.key}: evenGlass (${what}): ${sides.length} mirror glasses, not 2`);
  for (const [name, all, way] of sides) {
    let n = way; if (!n) { const s = [0, 0, 0]; for (const f of all) if (geo(f)[2] > 0) for (const k of f) src.vn[k.vn - 1].forEach((x, i) => { s[i] += x * Math.hypot(...geo(f)); }); n = unit(s); }
    const front = all.filter(f => { const g = geo(f); return dot(unit(g), n) > .9 && Math.hypot(...g) > 1e-9; }), sum = [0, 0, 0]; let most = 0;
    if (!front.length || R.faces && front.length !== R.faces) throw new Error(`${m.key}: evenGlass (${what}): ${name} has ${front.length} faces, not ${R.faces}: measure this delivery`);
    // the way the faces themselves look (their corners' normals may lean far off a flat glass), on the side the normals are on
    for (const f of front) { const g = geo(f), s = Math.sign(dot(g, f.reduce((q, k) => q.map((x, i) => x + src.vn[k.vn - 1][i]), [0, 0, 0]))) || 1; g.forEach((x, i) => { sum[i] += s * x; }); }
    const one = unit(sum); src.vn.push(one);
    for (const f of front) for (const k of f) { most = Math.max(most, Math.acos(Math.min(1, dot(unit(src.vn[k.vn - 1]), one)))); k.vn = src.vn.length; }
    report.push(`${m.key.padEnd(14)} even mirror glass (${what}): ${name} ${front.length} faces, turned by at most ${(most * 180 / Math.PI).toFixed(1)} degrees`);
  }
}

/// A WINDOW FRAME THAT STOPS SHORT (`frames`, 12-24: the S14's black strip round the rear side window ended before the corner, whose
/// last faces were bare glass up to the paint). The `faces` faces lying wholly on the points `at` (+x side, game metres, 6 mm; the -x side
/// is the mirror image) are cut anew over the same surface: `black` takes the trim's texel, `pane` keeps the glass's own UVs. `add` = a
/// new point inside one of the old faces. Another count of faces is an error: measure this delivery.
function closeFrames(m, src, what) {
  for (const R of m.frames || []) {
    for (const side of [1, -1]) {
      const name = i => { const p = src.v[i - 1]; for (const [k, q] of Object.entries(R.at)) if (Math.hypot(p[0] - side * q[0], p[1] - q[1], p[2] - q[2]) < 6e-3) return k; return null; };
      const C = {}, turn = f => { const [a, b, c] = f.map(k => src.v[k.v - 1]); return Math.sign((b[1] - a[1]) * (c[2] - a[2]) - (b[2] - a[2]) * (c[1] - a[1])); }; let n = 0, home = null, way = 0, mtl;
      for (const o of src.objects) if (!wheelSlot(o.name)) o.faces = o.faces.filter(f => {
        const k = f.map(c => name(c.v)); if (k.some(q => !q)) return true;
        f.forEach((c, i) => { C[k[i]] = c; }); home = o; mtl = f.mtl; way = turn(f); n++; return false;
      });
      if (n !== R.faces || Object.keys(R.at).some(k => !C[k])) throw new Error(`${m.key}: ${R.why} (${what}): ${n} faces on its points, not ${R.faces}: measure this delivery`);
      for (const [k, q] of Object.entries(R.add || {})) {
        const [a, b, c] = q.on.map(i => C[i]), [A, B, D] = [a, b, c].map(i => src.v[i.v - 1]), d = (B[1] - D[1]) * (A[2] - D[2]) + (D[2] - B[2]) * (A[1] - D[1]);
        const u = ((B[1] - D[1]) * (q.z - D[2]) + (D[2] - B[2]) * (q.y - D[1])) / d, w = ((D[1] - A[1]) * (q.z - D[2]) + (A[2] - D[2]) * (q.y - D[1])) / d;
        if (Math.min(u, w, 1 - u - w) < 0) throw new Error(`${m.key}: ${R.why}: ${k} is outside its face`);
        const mix = (pool, i) => pool[a[i] - 1].map((x, j) => x * u + pool[b[i] - 1][j] * w + pool[c[i] - 1][j] * (1 - u - w)), vn = mix(src.vn, 'vn'), len = Math.hypot(...vn);
        src.v.push(mix(src.v, 'v')); src.vt.push(mix(src.vt, 'vt')); src.vn.push(vn.map(x => x / len)); C[k] = { v: src.v.length, vt: src.vt.length, vn: src.vn.length };
      }
      src.vt.push([...R.trim]); const black = src.vt.length;
      for (const [list, dark] of [[R.black, true], [R.pane, false]]) for (const k of list) {
        let f = k.map(i => ({ ...C[i], ...(dark ? { vt: black } : {}) })); if (turn(f) !== way) f = [f[0], f[2], f[1]]; f.mtl = mtl; home.faces.push(f);
      }
    }
    report.push(`${m.key.padEnd(14)} ${R.why} (${what}): ${R.faces} faces a side cut into ${R.black.length} black and ${R.pane.length} glass`);
  }
}

/// A MIRROR HEAD TURNED TO THE DRIVER (`turn`, 12-22: both heads of the '67 looked 20 degrees OUTWARD, the far one's glass
/// away from the driver). Every connected part of the named objects that lies wholly in the box (|x|, y, z, game metres)
/// turns by `deg` about the vertical through `pivot` [x, z], places and normals; the -x side is the mirror image. Positive
/// = the glass (it faces +Z) toward the car's middle. No part in the box is an error. DoorMirrors.Table.cs carries the
/// same turn.
function turnMirrors(m, src, what) {
  if (!m.turn) return;
  const R = m.turn, id = new Map(), par = [];
  const key = i => { const k = src.v[i - 1].map(n => n.toFixed(4)).join(' '); if (!id.has(k)) { id.set(k, par.length); par.push(par.length); } return id.get(k); };
  const root = a => { while (par[a] !== a) a = par[a] = par[par[a]]; return a; };
  const faces = src.objects.filter(o => R.objects.test(o.name)).flatMap(o => o.faces);
  for (const f of faces) for (const c of f) par[root(key(c.v))] = root(key(f[0].v));
  const parts = new Map();
  for (const f of faces) { const r = root(key(f[0].v)); if (!parts.has(r)) parts.set(r, []); parts.get(r).push(f); }
  const inBox = p => ['x', 'y', 'z'].every((a, k) => { const q = k ? p[k] : Math.abs(p[0]); return q >= R.box[a][0] && q <= R.box[a][1]; });
  const vs = new Map(), ns = new Map(); let heads = 0;
  for (const fs of parts.values()) {
    if (!fs.every(f => f.every(c => inBox(src.v[c.v - 1])))) continue;
    heads++;
    for (const f of fs) for (const c of f) { const side = Math.sign(src.v[c.v - 1][0]); vs.set(c.v, side); if (c.vn) ns.set(`${c.vn} ${side}`, 0); }
  }
  if (!heads) throw new Error(`${m.key}: ${R.why} (${what}): no part in the box: measure this delivery, tools/mirror-fit-check.py`);
  const spin = (x, z, side) => { const a = -side * R.deg * Math.PI / 180, c = Math.cos(a), n = Math.sin(a); return [x * c + z * n, z * c - x * n]; };
  // (a normal may be shared with the other side or with a part that stays: every turned one is a new one)
  for (const k of ns.keys()) { const [i, side] = k.split(' ').map(Number), q = src.vn[i - 1], [x, z] = spin(q[0], q[2], side); src.vn.push([x, q[1], z]); ns.set(k, src.vn.length); }
  for (const fs of parts.values()) for (const f of fs) for (const c of f) if (vs.has(c.v) && c.vn) c.vn = ns.get(`${c.vn} ${vs.get(c.v)}`) || c.vn;
  for (const [i, side] of vs) { const p = src.v[i - 1], px = side * R.pivot[0], [x, z] = spin(p[0] - px, p[2] - R.pivot[1], side); src.v[i - 1] = [px + x, p[1], R.pivot[1] + z]; }
  report.push(`${m.key.padEnd(14)} ${R.why} (${what}): ${heads} parts, ${vs.size} vertices turned ${R.deg} degrees`);
}

/// THE TREAD'S PLACE ON THE SHEET MOVED ONTO RUBBER (`treadUv`): the wheel faces whose corners all lie in `from` (texels, V
/// up) move `by` texels. No face there is an error.
function moveTread(m, src) {
  if (!m.treadUv) return;
  for (const { from: [a, b, c, d], by } of m.treadUv.move) {
    const in_ = i => { const [x, y] = src.vt[i - 1].map(t => t * m.treadUv.size); return x >= a && x <= c && y >= b && y <= d; }; let n = 0;
    for (const o of src.objects) if (wheelSlot(o.name)) for (const f of o.faces) if (f.every(k => k.vt && in_(k.vt))) { n++; for (const k of f) { const t = src.vt[k.vt - 1]; src.vt.push([t[0] + by[0] / m.treadUv.size, t[1] + by[1] / m.treadUv.size]); k.vt = src.vt.length; } }
    if (!n) throw new Error(`${m.key}: treadUv finds no wheel face at ${a} ${b}: look at tools/wheel-paint-check.py`);
    report.push(`${m.key.padEnd(14)} tread moved on the sheet by ${by} texels: ${n} faces`);
  }
}

/// THE RIMS CLOSED ON THE INSIDE (`closeRims`, 12-22: the '69 and the '73, whose barrel has one side only: from low down
/// one looked through the far wheel, and from beside it between the spokes through the whole car). A dark disc on the
/// tyre's own open ring, both sides, two triangles an edge; its texel is the mean of the ring's (rubber). Nothing moves,
/// no extent changes. A tyre without exactly one such ring is an error: the delivery has changed, look whether it still
/// needs the disc.
function closeRims(m, src) {
  if (!m.closeRims) return;
  const said = [];
  for (const o of src.objects) {
    if (!wheelSlot(o.name)) continue;
    const id = new Map(), par = [];
    const key = i => { const k = src.v[i - 1].map(n => n.toFixed(4)).join(' '); if (!id.has(k)) { id.set(k, par.length); par.push(par.length); } return id.get(k); };
    const root = a => { while (par[a] !== a) a = par[a] = par[par[a]]; return a; };
    for (const f of o.faces) for (const c of f) par[root(key(c.v))] = root(key(f[0].v));
    const P = [...new Set(o.faces.flat().map(c => c.v))].map(i => src.v[i - 1]);
    const mid = [0, 1, 2].map(k => (Math.min(...P.map(p => p[k])) + Math.max(...P.map(p => p[k]))) / 2);
    const rad = i => { const p = src.v[i - 1]; return Math.hypot(p[1] - mid[1], p[2] - mid[2]); };
    let far = 0, tyre = -1;
    for (const f of o.faces) for (const c of f) if (rad(c.v) > far) { far = rad(c.v); tyre = root(key(c.v)); }
    const edges = new Map();
    for (const f of o.faces) if (root(key(f[0].v)) === tyre)
      for (let i = 0; i < f.length; i++) {
        const a = f[i], b = f[(i + 1) % f.length], ka = key(a.v), kb = key(b.v), k = ka < kb ? `${ka} ${kb}` : `${kb} ${ka}`;
        if (!edges.has(k)) edges.set(k, []); edges.get(k).push([a, b]);
      }
    const ring = [...edges.values()].filter(e => e.length === 1).map(e => e[0]).filter(e => e.every(c => Math.abs(src.v[c.v - 1][0]) < Math.abs(mid[0])));
    const ends = new Map(); for (const e of ring) for (const c of e) ends.set(key(c.v), (ends.get(key(c.v)) || 0) + 1);
    if (ring.length < 8 || ends.size !== ring.length || [...ends.values()].some(n => n !== 2))
      throw new Error(`${m.key}: closeRims finds no single open ring on the inside of ${o.name}'s tyre (${ring.length} edges, ${ends.size} corners)`);
    const mean = (pool, pick) => { const L = ring.map(e => pool[pick(e[0]) - 1]); return L[0].map((_, k) => L.reduce((a, p) => a + p[k], 0) / L.length); };
    src.v.push(mean(src.v, c => c.v)); src.vt.push(mean(src.vt, c => c.vt)); src.vn.push([-Math.sign(mid[0]), 0, 0], [Math.sign(mid[0]), 0, 0]);
    const at = (v, out) => ({ v, vt: src.vt.length, vn: src.vn.length - (out ? 0 : 1) }), hub = src.v.length;
    for (const [a, b] of ring) for (const out of [false, true]) {
      const f = out ? [at(a.v, out), at(b.v, out), at(hub, out)] : [at(b.v, out), at(a.v, out), at(hub, out)];
      f.mtl = o.faces[0].mtl; o.faces.push(f);
    }
    said.push(`${o.name} ${2 * ring.length}`);
  }
  report.push(`${m.key.padEnd(14)} rims closed on the inside, triangles: ${said.join(', ')}`);
}

/// CALM PAINT (12-23: the coordinator saw the light break into waves and teeth along a tail). calm.json (calm.py) holds, for the
/// shells where it helps, the paint's corners whose normals swing to and fro from one thin face to the next: place, old normal,
/// new normal. Here those corners take the new one; no corner moves. An entry that finds no corner stops the export: the
/// delivery has changed. The windows of panes.json get theirs afterwards (smoothPanes).
const CALM = fs.existsSync(`${here}/calm.json`) ? JSON.parse(fs.readFileSync(`${here}/calm.json`, 'utf8')) : {};
function calmPaint(m, dir) {
  if (!CALM[m.key]) return;
  const raw = Buffer.from(CALM[m.key], 'base64'), at = new Map(), all = raw.length / 18; let body = true;
  for (let i = 0; i < all; i++) {
    const q = Array.from({ length: 9 }, (_, k) => raw.readInt16LE(i * 18 + k * 2)), k = q.slice(0, 3).join(' ');
    if (!at.has(k)) at.set(k, []); at.get(k).push({ i, old: q.slice(3, 6).map(x => x / 32767), vn: 'vn ' + q.slice(6).map(x => (x / 32767).toFixed(6)).join(' ') });
  }
  for (const file of [m.key + '.obj', m.key + '_lampsup.obj', ...(m.openObj ? [m.key + '_part_Hatch.obj'] : [])].map(f => path.join(dir, f)).filter(f => fs.existsSync(f))) {
    const lines = fs.readFileSync(file, 'utf8').split(/\r?\n/), v = [], vn = [], fresh = [], id = new Map(), hit = new Set(); let last = 0, corners = 0;
    lines.forEach((l, i) => { if (l.startsWith('v ')) v.push(l.split(/\s+/).slice(1, 4).map(x => Math.round(x * 1e4))); else if (l.startsWith('vn ')) { vn.push(l.split(/\s+/).slice(1, 4).map(Number)); last = i; } });
    const near = p => { const o = []; for (let a = -1; a < 2; a++) for (let b = -1; b < 2; b++) for (let c = -1; c < 2; c++) o.push(...(at.get([p[0] + a, p[1] + b, p[2] + c].join(' ')) || [])); return o; };
    lines.forEach((l, i) => {
      if (!l.startsWith('f ')) return;
      lines[i] = 'f ' + l.trim().split(/\s+/).slice(1).map(c => {
        const q = c.split('/'), n = vn[q[2] - 1], len = Math.hypot(...n) || 1; let best = null, far = Math.cos(Math.PI / 180 * 4.5);
        for (const e of near(v[q[0] - 1])) { const d = (n[0] * e.old[0] + n[1] * e.old[1] + n[2] * e.old[2]) / len; if (d > far) { far = d; best = e; } }
        if (!best) return c;
        if (!id.has(best.vn)) { fresh.push(best.vn); id.set(best.vn, vn.length + fresh.length); }
        hit.add(best.i); corners++; q[2] = String(id.get(best.vn)); return q.join('/');
      }).join(' ');
    });
    if (body && hit.size < all) throw new Error(`${m.key}: ${all - hit.size} of ${all} corners of calm.json are not in ${path.basename(file)}: run tools/carmodels/calm.py on this delivery`);
    lines.splice(last + 1, 0, ...fresh);
    fs.writeFileSync(file, lines.join('\n'));
    report.push(`${m.key.padEnd(14)} calm paint (${path.basename(file)}): ${hit.size} corners, ${corners} face corners turned`); body = false;
  }
}

/// SMOOTH PANES (12-23: the coordinator saw the S13's rear window mirror a cloud in facets; ten more shells break one because
/// the normals of their glass bend from triangle to triangle). panes.json (panes.py) names the glass faces by their centres
/// and gives one smooth surface for each window; here those faces take its normals, in the body and its lamps-up twin. No
/// corner moves; the neighbours keep their own normals. A pane that is not all there is an error: a new delivery, run panes.py.
const PANES = fs.existsSync(`${here}/panes.json`) ? JSON.parse(fs.readFileSync(`${here}/panes.json`, 'utf8')) : {};
function smoothPanes(m, dir) {
  if (!PANES[m.key]) return;
  const down = new Map();   // window -> the corners and the area it has on the body
  for (const file of [m.key + '.obj', m.key + '_lampsup.obj', ...(m.openObj ? [m.key + '_part_Hatch.obj'] : [])].map(f => path.join(dir, f)).filter(f => fs.existsSync(f))) {
    const lines = fs.readFileSync(file, 'utf8').split(/\r?\n/), v = [], vn = []; let last = 0;
    lines.forEach((l, i) => { if (l.startsWith('v ')) v.push(l.split(/\s+/).slice(1, 4).map(Number)); else if (l.startsWith('vn ')) { vn.push(l); last = i; } });
    const faces = lines.map((l, i) => l.startsWith('f ') ? [i, l.trim().split(/\s+/).slice(1).map(c => c.split('/'))] : null).filter(Boolean);
    const mid = faces.map(([, f]) => [0, 1, 2].map(k => 1000 * f.reduce((a, c) => a + v[c[0] - 1][k], 0) / f.length));
    const cell = p => p.map(x => Math.floor(x / 4)).join(' '), grid = new Map();
    mid.forEach((p, i) => { const k = cell(p); if (!grid.has(k)) grid.set(k, []); grid.get(k).push(i); });
    const fresh = [], id = new Map(), said = [];
    const at = c => v[c[0] - 1].map(x => x.toFixed(4)).join(' ');
    const cross = f => { const [a, b, c] = f.map(q => v[q[0] - 1]), e = b.map((x, k) => x - a[k]), g = c.map((x, k) => x - a[k]); return [e[1] * g[2] - e[2] * g[1], e[2] * g[0] - e[0] * g[2], e[0] * g[1] - e[1] * g[0]]; };
    const area = set => [...set].reduce((a, i) => a + Math.hypot(...cross(faces[i][1])) / 2, 0);
    for (const S of PANES[m.key]) {
      let lost = 0; const hit = new Set(), was = down.get(S.pane);
      // (the lamps-up body may cut the same window into other triangles: there it is every face between the body's corners)
      if (was) faces.forEach(([, f], i) => { if (f.every(c => was.on.has(at(c)))) { const g = cross(f), n = Math.hypot(...g); if (n > 0 && (g[0] * S.n[0] + g[1] * S.n[1] + g[2] * S.n[2]) / n > 0.5) hit.add(i); } });
      else for (let q = 0; q < S.faces.length; q += 3) {
        const p = S.faces.slice(q, q + 3); let best = -1, far = 1.2;
        for (let a = -1; a < 2; a++) for (let b = -1; b < 2; b++) for (let c = -1; c < 2; c++)
          for (const i of grid.get(cell([p[0] + 4 * a, p[1] + 4 * b, p[2] + 4 * c])) || []) { const d = Math.hypot(...mid[i].map((x, k) => x - p[k])); if (d < far && !hit.has(i)) { far = d; best = i; } }
        if (best < 0) lost++; else hit.add(best);
      }
      if (was && Math.abs(area(hit) / was.area - 1) > 0.01) lost = Math.round(1000 * Math.abs(area(hit) / was.area - 1));
      if (!was) down.set(S.pane, { on: new Set([...hit].flatMap(i => faces[i][1].map(at))), area: area(hit) });
      if (lost) throw new Error(`${m.key}: the ${S.pane} pane is not all in ${path.basename(file)} (${lost} ${was ? 'thousandths of its area' : `of ${S.faces.length / 3} faces`}): run tools/carmodels/panes.py on this delivery`);
      const dot = (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2], K = S.k;
      for (const i of hit) for (const c of faces[i][1]) {
        const p = v[c[0] - 1], x = p[0], u = dot(p.map((w, k) => w - S.c[k]), S.e);
        const hx = 2 * K[4] * x + 4 * K[5] * x ** 3 + 2 * K[6] * x * u + 2 * K[7] * x * u * u, hu = K[1] + 2 * K[2] * u + 3 * K[3] * u * u + K[6] * x * x + 2 * K[7] * x * x * u;
        const n = [0, 1, 2].map(k => S.n[k] - S.e[k] * hu - (k ? 0 : hx)), len = Math.hypot(...n), t = 'vn ' + n.map(w => (w / len).toFixed(6)).join(' ');
        if (!id.has(t)) { fresh.push(t); id.set(t, vn.length + fresh.length); }
        c[2] = String(id.get(t));
      }
      for (const i of hit) lines[faces[i][0]] = 'f ' + faces[i][1].map(c => c.join('/')).join(' ');
      said.push(`${S.pane} ${hit.size} faces`);
    }
    lines.splice(last + 1, 0, ...fresh);
    fs.writeFileSync(file, lines.join('\n'));
    report.push(`${m.key.padEnd(14)} smooth panes (${path.basename(file)}): ${said.join(', ')}; ${fresh.length} new normals`);
  }
}

/// Emit one OBJ. `groups` is [{name, faces}] over the shared vertex pools,
/// re-indexed so the file stands alone.
/// THE FAR LEVEL'S PLATE RECESS (`farPlate`, 2026-12-24). The far meshes have the plate's panel as a flat face up to 67 mm in front of
/// the place where the near body carries its plate, so the game's number plate and the light on it vanished at the change of the mesh.
/// Every face that looks back and lies over the plate goes `by` metres in, and its open edge is closed with walls.
///   y   the plate's middle; the rectangle is 0.32 m wide and 0.16 m high.    by   how far in (metres)
function sinkPlate(src, faces, R) {
  const nz = f => { const [a, b, c] = f.map(q => src.v[q.v - 1]); const u = b.map((x, i) => x - a[i]), w = c.map((x, i) => x - a[i]);
    const n = [u[1] * w[2] - u[2] * w[1], u[2] * w[0] - u[0] * w[2], u[0] * w[1] - u[1] * w[0]]; return n[2] / (Math.hypot(...n) || 1); };
  const back = Math.max(...src.v.map(p => p[2])), over = f => { const P = f.map(c => src.v[c.v - 1]), r = k => [Math.min(...P.map(p => p[k])), Math.max(...P.map(p => p[k]))];
    const [x, y, z] = [r(0), r(1), r(2)]; return z[0] > back - 0.3 && x[0] < 0.16 && x[1] > -0.16 && y[0] < R.y + 0.08 && y[1] > R.y - 0.08 && nz(f) > 0.3; };
  const G = faces.filter(over); if (!G.length) throw new Error('farPlate: no face over the plate');
  const open = new Map(), old = new Map(), key = (a, b) => a + ' ' + b;
  for (const f of G) f.forEach((c, i) => { const d = f[(i + 1) % f.length]; if (!open.delete(key(d.v, c.v))) open.set(key(c.v, d.v), [{ ...c }, { ...d }]); });
  const sunk = i => { if (!old.has(i)) { const p = src.v[i - 1]; src.v.push([p[0], p[1], p[2] - R.by]); old.set(i, src.v.length); } return old.get(i); };
  for (const [a, b] of open.values()) { const w = [a, b, { ...b, v: sunk(b.v) }, { ...a, v: sunk(a.v) }]; w.mtl = G[0].mtl; faces.push(w); }
  for (const f of G) for (const c of f) c.v = sunk(c.v);
  return `far level: ${G.length} faces over the plate ${Math.round(R.by * 1000)} mm in, ${open.size} walls`;
}

function writeObj(file, src, groups, mtlName) {
  const vMap = new Map(), tMap = new Map(), nMap = new Map();
  const vOut = [], tOut = [], nOut = [];
  const remap = (map, out, pool, i) => {
    if (i === 0) return 0;
    if (!map.has(i)) { out.push(pool[i - 1]); map.set(i, out.length); }
    return map.get(i);
  };
  const body = [];
  for (const g of groups) {
    body.push(`o ${g.name}`);
    body.push(`usemtl ${mtlName}`);
    for (const f of g.faces) {
      body.push('f ' + f.map(c =>
        `${remap(vMap, vOut, src.v, c.v)}/${remap(tMap, tOut, src.vt, c.vt) || ''}/${remap(nMap, nOut, src.vn, c.vn) || ''}`
          .replace(/\/+$/, '')).join(' '));
    }
  }
  const head = [`# PSX Racing car model — generated by tools/carmodels/export_models.mjs`,
                `mtllib ${path.basename(file, ".obj")}.mtl`];
  const lines = head
    .concat(vOut.map(p => `v ${p.map(n => n.toFixed(6)).join(' ')}`))
    .concat(tOut.map(p => `vt ${p.map(n => n.toFixed(6)).join(' ')}`))
    .concat(nOut.map(p => `vn ${p.map(n => n.toFixed(6)).join(' ')}`))
    .concat(body);
  fs.writeFileSync(file, lines.join('\n') + '\n');
  return { verts: vOut.length, faces: groups.reduce((a, g) => a + g.faces.length, 0) };
}

const safe = n => n.toLowerCase().replace(/[^a-z0-9]+/g, '_').replace(/^_|_$/g, '');

let report = [];
for (const m of MODELS.concat(TEST_MODELS)) {
  if (only.length && !only.includes(m.key)) continue;
  if (m.test && !only.includes(m.key)) continue;
  // `game` (cars-1206): a delivery whose own Game folder already holds the game's
  // files (made by the artist with this exporter and checked in a game sandbox).
  // Those files are copied verbatim over this export's (`.obj`/`.mtl` here,
  // `.png` into textures/); with `obj` unset nothing else is exported.
  const copyGame = () => {
    const dir = path.join(outRoot, m.key);
    fs.mkdirSync(path.join(dir, 'textures'), { recursive: true });
    const got = [];
    for (const f of fs.readdirSync(m.game)) {
      if (/\.(obj|mtl)$/i.test(f)) { fs.copyFileSync(path.join(m.game, f), path.join(dir, f)); got.push(f); }
      else if (/\.png$/i.test(f)) { fs.copyFileSync(path.join(m.game, f), path.join(dir, 'textures', f)); got.push('textures/' + f); }
    }
    report.push(`${m.key.padEnd(14)} game files copied verbatim from ${path.relative(here, m.game)}: ${got.join(', ')}`);
  };
  if (m.game && !m.obj) { copyGame(); calmPaint(m, path.join(outRoot, m.key)); smoothPanes(m, path.join(outRoot, m.key)); continue; }
  const src = parseObj(m.obj);
  // THE ONE EXCEPTION to "nothing here moves geometry": a model that comes
  // with a GT4 length is scaled, uniformly, to it. A car's length is its
  // longest extent whichever way the file is turned, so this needs no axis
  // convention — which is the reason the rule above exists.
  let s = 1;
  if (m.gt4LengthM) {
    let len = 0;
    for (let k = 0; k < 3; k++) {
      let lo = Infinity, hi = -Infinity;
      for (const p of src.v) { lo = Math.min(lo, p[k]); hi = Math.max(hi, p[k]); }
      len = Math.max(len, hi - lo);
    }
    s = m.gt4LengthM / len;
    for (const p of src.v) { p[0] *= s; p[1] *= s; p[2] *= s; }
    report.push(`${m.key.padEnd(14)} scaled x${s.toFixed(4)}: ${len.toFixed(3)} m -> GT4 ${m.gt4LengthM.toFixed(3)} m long`);
  }
  // `openObj`: the car that opens is a file of its own beside the driving one (the EG v39: its floor under the engine is open, the driving
  // car's is closed). The shut car is all of `obj`; the open body and the panels come from here, at the same scale.
  const opened = m.openObj ? parseObj(m.openObj) : src;
  if (m.openObj) {
    for (const k of ['corners', 'evenGlass', 'hairlines', 'exhaust', 'plateSeat', 'parts', 'dropMtl', 'lampsUp', 'uvPin', 'pinHidden']) if (m[k]) throw new Error(`${m.key}: ${k} is not written for a car with an openObj`);
    for (const p of opened.v) { p[0] *= s; p[1] *= s; p[2] *= s; }
  }
  moveCorners(m, src, 'body'); closeFrames(m, src, 'body'); evenGlass(m, src, 'body'); paintHairlines(m, src, 'body');
  turnMirrors(m, src, 'body');
  seatExhaust(m, src, 'body');
  openPlateSeat(m, src, 'body');
  closeRims(m, src);
  moveTread(m, src);
  const texDir = m.tex || path.join(path.dirname(m.obj), 'textures');
  const dir = path.join(outRoot, m.key);
  fs.mkdirSync(path.join(dir, 'textures'), { recursive: true });

  // `uvPin` (2026-11-16, the Soarer v03's backlight and sunroof): every corner
  // of the named objects takes ONE texel, the mean UV of the `from` object's
  // corners - their own UVs land on paint in the sheet, and the game draws
  // glass opaque off the sheet.
  if (m.uvPin) {
    let su = 0, sv = 0, sn = 0;
    if (m.uvPin.at) { [su, sv] = m.uvPin.at; sn = 1; }   // a fixed sheet position (a swatch, stage_carhd_fix.py)
    else {
      const from = src.objects.find(o => o.name === m.uvPin.from);
      if (!from) throw new Error(`${m.key}: uvPin from ${m.uvPin.from} missing`);
      for (const f of from.faces) for (const c of f) if (c.vt) { su += src.vt[c.vt - 1][0]; sv += src.vt[c.vt - 1][1]; sn++; }
    }
    src.vt.push([su / sn, sv / sn]);
    const pin = src.vt.length;
    for (const o of src.objects)
      if (m.uvPin.objects.includes(o.name)) for (const f of o.faces) for (const c of f) c.vt = pin;
    report.push(`${m.key.padEnd(14)} uvPin ${m.uvPin.objects.join('+')} -> (${(su / sn).toFixed(4)}, ${(sv / sn).toFixed(4)}) of ${m.uvPin.from || 'the swatch'}`);
  }

  // `pinHidden` (2026-12-13, cars-1213, the Supra v47's seated lamps): a lamp that is a closed solid behind a
  // clear cover carries its lit texels on its hidden back plate too (a tail lamp's faces that look FORWARD, a
  // head lamp's that look BACK, inside the body). The lamp map would light them and CarLampMapCheck counts them
  // ("...on faces that look back"). Those faces keep their place and take ONE texel, the mean UV of the `from`
  // object's corners (a dark housing). Nose at -Z, as every converted source is.
  if (m.pinHidden) {
    for (const rule of m.pinHidden) {
      const from = src.objects.find(o => o.name === rule.from);
      if (!from) throw new Error(`${m.key}: pinHidden from ${rule.from} missing`);
      let su = 0, sv = 0, sn = 0;
      for (const f of from.faces) for (const c of f) if (c.vt) { su += src.vt[c.vt - 1][0]; sv += src.vt[c.vt - 1][1]; sn++; }
      src.vt.push([su / sn, sv / sn]);
      const pin = src.vt.length;
      let n = 0, objs = 0;
      for (const o of src.objects) {
        if (!rule.objects.test(o.name)) continue;
        objs++;
        for (const f of o.faces) {
          let nz = 0, cz = 0;
          for (const c of f) { if (c.vn) nz += src.vn[c.vn - 1][2]; cz += src.v[c.v - 1][2]; }
          const rear = cz / f.length > 0;
          if (rear ? nz <= 0 : nz >= 0) { for (const c of f) c.vt = pin; n++; }
        }
      }
      report.push(`${m.key.padEnd(14)} pinHidden ${rule.objects}: ${n} hidden back faces of ${objs} lamp objects -> (${(su / sn).toFixed(4)}, ${(sv / sn).toFixed(4)}) of ${rule.from}`);
    }
  }

  const bodyFaces = [];
  const axle = { F: [], R: [] };
  const corners = new Set();
  for (const o of src.objects) {
    const slot = wheelSlot(o.name);
    if (slot) { corners.add(slot); axle[slot[6]].push(...o.faces); continue; }
    if (m.parts && !m.parts.includes(o.name)) continue;
    bodyFaces.push(...o.faces.filter(f => keepFace(m, f) && !(m.openObj && isCover(m, f.mtl))));
  }
  if (corners.size !== 4) throw new Error(`${m.key}: expected 4 wheels, got ${[...corners]}`);

  // SECTION 5A, OPENING PANELS (`opening`: glb2parts.py's <car>_parts.json).
  // Today's merge above would put the whole open-only set (inner skins, jambs,
  // bay, trunk well) into the body of every copy of the car, traffic included,
  // so for such a car the body is rebuilt here from the sets:
  //   <key>.obj               the CLOSED car: Body + the outer panels + what
  //                           they carry (mirrors, lid lenses): today's path
  //                           and every reader see the closed car as now
  //   <key>_open.obj          Body + Jamb_L + Jamb_R + Bay + TrunkWell (+ what
  //                           else sits on Body): worn only while a part is open
  //   <key>_part_<Panel>.obj  the panel, its _Inner and everything parented to
  //                           it at any depth
  //   <key>_openonly.obj      the open-only objects alone (the closed-match check)
  //   <key>_covers.obj        every clear cover (over the closed body, as today);
  //   <key>_covers_open.obj   the covers on Body (over the open body);
  //   <key>_part_<Panel>_covers.obj  a cover a lid carries (it moves with the lid)
  //   <key>_open_up.obj       (pop-up car, `lampsUp`) the open body with the lamps raised, cut along the same lines;
  //   <key>_covers_open_up.obj  its covers on Body. The panels are the same objects in both states: one file each,
  //                           and the export fails where the two deliveries' panels differ.
  //   <key>_parts.json        the hinges, the mount and the kit empties, scaled
  //                           by the body's factor s, in the vertices' frame.
  // Open-only objects never enter the closed body. A cover's faces never enter
  // an opaque mesh (the OBJ path would paint them opaque).
  let opening = null;
  if (m.opening) {
    if (m.lens) throw new Error(`${m.key}: opening parts are refused on a lens-variant shell`);
    const pj = JSON.parse(fs.readFileSync(m.opening, 'utf8'));
    // `loose` (Bumper_F, Bumper_R, Fender_L, Fender_R): cut out like the panels that open, but they only hang or come off
    const loose = pj.loose || [];
    for (const p of loose) { p.open_deg = 0; if (!p.mounts || p.mounts.length !== 2) throw new Error(`${m.key}: ${p.name} has no two mounts in ${path.basename(m.opening)}`); }
    const cutOut = pj.panels.concat(loose);
    if (pj.problems && pj.problems.length) throw new Error(`${m.key}: ${m.opening} carries glb2parts problems: ${pj.problems.join('; ')}`);
    const panelNames = new Set(cutOut.map(p => p.name));
    const parentOf = new Map(), setOf = new Map();
    for (const p of cutOut) { parentOf.set(p.name, p.parent); setOf.set(p.name, 'closed'); }
    for (const o of pj.objects) { parentOf.set(o.name, o.parent); setOf.set(o.name, o.set); }
    const carrier = n => { for (let c = n, i = 0; c && i < 64; c = parentOf.get(c), i++) if (panelNames.has(c)) return c; return null; };
    if (m.parts) {
      const missing = [...setOf.keys()].filter(n => !wheelSlot(n) && !m.parts.includes(n));
      if (missing.length) throw new Error(`${m.key}: an opening car's parts list must be null or name every 5A object; missing ${missing.join(', ')}`);
    }
    const facesOf = (from, what) => {
      const map = new Map();
      for (const o of from.objects) {
        if (wheelSlot(o.name)) continue;   // (a wheel made of rim and tyre carries another name in the parts file)
        if (!setOf.has(o.name)) throw new Error(`${m.key}: ${what} object ${o.name} is not in ${path.basename(m.opening)}`);
        map.set(o.name, o.faces);
      }
      return map;
    };
    const objFaces = facesOf(opened, 'OBJ');
    const isCov = f => isCover(m, f.mtl);
    const pick = (test, cov = false, from = objFaces) => {
      const out = [];
      for (const [n, faces] of from) {
        if (wheelSlot(n) || (m.parts && !m.parts.includes(n)) || !test(n)) continue;
        out.push(...faces.filter(f => keepFace(m, f) && (cov ? isCov(f) : !isCov(f))));
      }
      return out;
    };
    const closedF = pick(n => setOf.get(n) === 'closed');
    const openF = pick(n => carrier(n) === null);
    const onlyF = pick(n => setOf.get(n) === 'open');
    const partF = new Map(cutOut.map(p => [p.name, pick(n => carrier(n) === p.name)]));
    const partCov = new Map(cutOut.map(p => [p.name, pick(n => carrier(n) === p.name, true)]));
    const allCov = m.openObj ? src.objects.filter(o => !wheelSlot(o.name)).flatMap(o => o.faces.filter(isCov)) : pick(() => true, true);
    const bodyCov = pick(n => carrier(n) === null, true);
    // the triangle report: per object, the two sets, the caps
    const perObj = [...objFaces].map(([n, f]) => ({ name: n, parent: parentOf.get(n) || '', set: setOf.get(n), carrier: carrier(n) || '', tris: tris(f) }));
    const closedTris = perObj.filter(o => o.set === 'closed').reduce((a, o) => a + o.tris, 0);
    const openTris = perObj.filter(o => o.set === 'open').reduce((a, o) => a + o.tris, 0);
    const doors = pj.panels.some(p => p.name === 'Door_RL' || p.name === 'Door_RR') ? 4 : 2;
    const openCap = m.openCap || (doors === 4 ? OPEN_CAP_4DOOR : OPEN_CAP_2DOOR) + (loose.length ? LOOSE_OPEN_EXTRA : 0);
    const closedCap = m.closedCap || CLOSED_CAP;
    report.push(`${m.key.padEnd(14)} 5A ${doors}-door: closed set ${closedTris} tris (cap ${closedCap}), open-only set ${openTris} tris (cap ${openCap})`);
    for (const o of perObj) report.push(`    ${o.name.padEnd(18)} ${o.set.padEnd(6)} ${String(o.tris).padStart(5)} tris  ${o.carrier ? 'on ' + o.carrier : 'on Body'}`);
    if (closedTris > closedCap) throw new Error(`${m.key}: closed set ${closedTris} tris over the cap ${closedCap}`);
    if (openTris > openCap) throw new Error(`${m.key}: open-only set ${openTris} tris over the ${doors}-door cap ${openCap}`);
    // the hinge data in the vertices' frame: scaled by the body's factor s
    const S = v => v.map(x => x * s);
    const bounds = (faces, from = opened) => {
      const lo = [Infinity, Infinity, Infinity], hi = [-Infinity, -Infinity, -Infinity];
      for (const f of faces) for (const c of f) { const p = from.v[c.v - 1]; for (let k = 0; k < 3; k++) { lo[k] = Math.min(lo[k], p[k]); hi[k] = Math.max(hi[k], p[k]); } }
      return { lo, hi };
    };
    const em = pj.engine_mount;
    const panelJson = p => {
      const b = bounds(partF.get(p.name));
      return { name: p.name, file: `${m.key}_part_${p.name}`, coverFile: partCov.get(p.name).length ? `${m.key}_part_${p.name}_covers` : '',
               origin: S(p.origin), axis: p.axis, openDeg: p.open_deg, boundsMin: b.lo, boundsMax: b.hi,
               ...(p.mounts ? { mountA: S(p.mounts[0]), mountB: S(p.mounts[1]) } : {}) };
    };
    // the lamps-up delivery through the same sieve (called where that file is read, below)
    const raised = up => {
      const upFaces = facesOf(up, 'lamps-up');
      for (const p of cutOut) {
        const a = partF.get(p.name), b = pick(n => carrier(n) === p.name, false, upFaces), ba = bounds(a), bb = bounds(b, up);
        const off = Math.max(...[0, 1, 2].flatMap(k => [Math.abs(ba.lo[k] - bb.lo[k]), Math.abs(ba.hi[k] - bb.hi[k])]));
        if (tris(a) !== tris(b) || !(off < 0.001)) throw new Error(`${m.key}: ${p.name} is not the same with the lamps up (${tris(a)} / ${tris(b)} tris, ${(off * 1000).toFixed(1)} mm apart): cut both states alike`);
      }
      return { closedF: pick(n => setOf.get(n) === 'closed', false, upFaces), openF: pick(n => carrier(n) === null, false, upFaces),
               allCov: pick(() => true, true, upFaces), bodyCov: pick(n => carrier(n) === null, true, upFaces) };
    };
    opening = {
      closedF, openF, onlyF, partF, partCov, allCov, bodyCov, raised,
      json: {
        key: m.key, scale: s, doors, trisClosed: closedTris, trisOpenOnly: openTris,
        space: 'OBJ / GLB frame (metres, Y up, nose -Z), scaled by the body factor; Unity imports it with x negated',
        panels: pj.panels.map(panelJson),
        loose: loose.map(panelJson),
        plates: (pj.plates || []).map(p => ({ name: p.name, parent: p.parent || '', origin: S(p.origin), normal: p.normal })),
        hasMount: !!em,
        mount: em ? { origin: S(em.origin), x: em.axes.x, y: em.axes.y, z: em.axes.z, layout: em.layout || '',
                      clearBox: S(em.clear_box_m || []), downpipe: em.downpipe_m ? S(em.downpipe_m) : [0, 0, 0],
                      downpipeSide: em.downpipe_side || '' } : null,
        kits: (pj.kits || []).map(k => ({ name: k.name, origin: S(k.origin), yawDeg: k.yaw_deg })),
        objects: perObj,
      },
    };
    if (m.openObj) report.push(`${m.key.padEnd(14)} shut car from its own file: ${tris(bodyFaces)} tris (the opening car's closed set ${tris(closedF)})`);
    else { bodyFaces.length = 0; bodyFaces.push(...closedF); }
  }
  if (bodyFaces.length === 0) throw new Error(`${m.key}: no body faces`);

  const skins = fs.readdirSync(texDir).filter(f => /\.png$/i.test(f))
    .filter(f => !NOT_A_SKIN.has(safe(path.basename(f, path.extname(f)))))
    .filter(f => !m.skins || m.skins.test(path.basename(f, '.png')))
    .sort();
  // `skinAs` renames a model's ONE atlas on the way in (no brands in our
  // file names, whatever the source folder calls it).
  if (m.skinAs && skins.length !== 1) throw new Error(`${m.key}: skinAs needs exactly one skin`);
  const skinName = f => m.skinAs || safe(path.basename(f, '.png'));
  const first = skinName(skins[0]);

  // Front and rear axles go to separate files so the baker never has to GUESS
  // which end of an imported mesh is the nose. Overhang heuristics look sound
  // until a cab-over van turns up with its front axle further from the bumper
  // than its rear one is from the tailgate — and a car facing backwards is not
  // a subtle bug.
  const parts = [
    [`${m.key}.obj`, m.key, bodyFaces],
    [`${m.key}_wheels_f.obj`, m.key + '_wheels_f', axle.F],
    [`${m.key}_wheels_r.obj`, m.key + '_wheels_r', axle.R],
  ];
  const stats = {};
  for (const [file, mtl, faces] of parts) {
    stats[mtl] = writeObj(path.join(dir, file), src, [{ name: mtl, faces }], mtl);
    fs.writeFileSync(path.join(dir, file.replace('.obj', '.mtl')),
      `# PSX Racing car model\nnewmtl ${mtl}\nKa 1 1 1\nKd 1 1 1\nillum 1\nmap_Kd textures/${first}.png\n`);
  }

  // THE FAR LEVEL (`far`, traffic shells): the delivery's one mesh of body and standing wheels on the body's own sheet, in the
  // body's frame and scale. Bake: CarModelDef.farMesh; worn past about 100 m (TrafficModels.Dress).
  if (m.far) {
    const far = parseObj(m.far), mtl = m.key + '_far'; for (const p of far.v) { p[0] *= s; p[1] *= s; p[2] *= s; }
    const faces = far.objects.flatMap(o => o.faces);
    if (m.farPlate) report.push(`${m.key.padEnd(14)} ${sinkPlate(far, faces, m.farPlate)}`);
    stats[mtl] = writeObj(path.join(dir, mtl + '.obj'), far, [{ name: mtl, faces }], mtl);
    fs.writeFileSync(path.join(dir, mtl + '.mtl'), `# PSX Racing car model\nnewmtl ${mtl}\nKa 1 1 1\nKd 1 1 1\nillum 1\nmap_Kd textures/${first}.png\n`);
    report.push(`${m.key.padEnd(14)} far level: ${tris(faces)} tris with its wheels (body ${tris(bodyFaces)})`);
  }

  // THE CLEAR LAMP COVERS (coverFaces above): written beside the body, or any
  // stale file removed when the source has none.
  const writeCovers = (faces, suffix, from) => {
    const file = path.join(dir, m.key + suffix + '.obj');
    if (faces.length === 0) {
      for (const ext of ['.obj', '.mtl', '.obj.meta', '.mtl.meta']) { const p = path.join(dir, m.key + suffix + ext); if (fs.existsSync(p)) fs.unlinkSync(p); }
      return 0;
    }
    const mtl = m.key + suffix;
    stats[mtl] = writeObj(file, from, [{ name: mtl, faces }], mtl);
    fs.writeFileSync(path.join(dir, mtl + '.mtl'), `# PSX Racing car model\nnewmtl ${mtl}\nKa 1 1 1\nKd 1 1 1\nillum 1\n`);
    return faces.length;
  };
  const nCovers = writeCovers(opening ? opening.allCov : coverFaces(m, src), '_covers', src);
  if (opening) {
    const writeMesh = (name, faces, textured) => {
      stats[name] = writeObj(path.join(dir, name + '.obj'), opened, [{ name, faces }], name);
      fs.writeFileSync(path.join(dir, name + '.mtl'),
        `# PSX Racing car model\nnewmtl ${name}\nKa 1 1 1\nKd 1 1 1\nillum 1\n` + (textured ? `map_Kd textures/${first}.png\n` : ''));
    };
    // stale part files of an older export go first
    for (const f of fs.readdirSync(dir)) if (f.startsWith(m.key + '_part_') && !f.endsWith('.meta')) fs.unlinkSync(path.join(dir, f));
    writeMesh(m.key + '_open', opening.openF, true);
    writeMesh(m.key + '_openonly', opening.onlyF, true);
    for (const p of opening.json.panels.concat(opening.json.loose)) {
      writeMesh(p.file, opening.partF.get(p.name), true);
      if (p.coverFile) writeMesh(p.coverFile, opening.partCov.get(p.name), false);
    }
    writeCovers(opening.bodyCov, '_covers_open', opened);
    fs.writeFileSync(path.join(dir, m.key + '_parts.json'), JSON.stringify(opening.json, null, 1));
    report.push(`${m.key.padEnd(14)} 5A files: _open ${stats[m.key + '_open'].faces}f, ` +
      opening.json.panels.concat(opening.json.loose).map(p => `${p.name}${p.mountA ? ' (loose)' : ''} ${stats[p.file].faces}f${p.coverFile ? ' +cover ' + stats[p.coverFile].faces + 'f' : ''}`).join(', ') +
      `, covers ${opening.allCov.length}f (on Body ${opening.bodyCov.length}f), mount ${opening.json.hasMount ? opening.json.mount.layout : 'none'}, kits ${opening.json.kits.map(k => k.name).join('+') || 'none'}`);
  }
  coverReport.push(`${m.key.padEnd(17)} covers ${String(nCovers).padStart(4)}f` +
    (nCovers ? '  [' + [...new Set(src.objects.filter(o => o.faces.some(f => isCover(m, f.mtl) && (!(!m.parts || m.parts.includes(o.name)) || !keepFace(m, f)))).map(o => o.name))].join(', ') + ']' : ''));

  // POP-UP LAMPS: the lamps-raised body, `${key}_lampsup.obj`. Scaled by the
  // DOWN body's factor, never its own: a raised lamp could stand proud of the
  // nose and change the longest extent, and then the two bodies would no
  // longer coincide. The baker hangs it on the same yaw and offsets.
  if (m.lampsUp) {
    const up = parseObj(m.lampsUp);
    for (const p of up.v) { p[0] *= s; p[1] *= s; p[2] *= s; }
    moveCorners(m, up, 'lamps up'); evenGlass(m, up, 'lamps up'); paintHairlines(m, up, 'lamps up');
    turnMirrors(m, up, 'lamps up');
    seatExhaust(m, up, 'lamps up');
    openPlateSeat(m, up, 'lamps up');
    const upFaces = [], cut = opening ? opening.raised(up) : null;
    if (cut) upFaces.push(...cut.closedF);
    else for (const o of up.objects)
      if (!wheelSlot(o.name) && (!m.parts || m.parts.includes(o.name))) upFaces.push(...o.faces.filter(f => keepFace(m, f)));
    if (upFaces.length === 0) throw new Error(`${m.key}: no lamps-up body faces`);
    const mtl = m.key + '_lampsup';
    stats[mtl] = writeObj(path.join(dir, mtl + '.obj'), up, [{ name: mtl, faces: upFaces }], mtl);
    fs.writeFileSync(path.join(dir, mtl + '.mtl'),
      `# PSX Racing car model
newmtl ${mtl}
Ka 1 1 1
Kd 1 1 1
illum 1
map_Kd textures/${first}.png
`);
    report.push(`${m.key.padEnd(14)} lamps-up body=${stats[mtl].faces}f (x${s.toFixed(4)}, the body's scale)`);
    const nUp = writeCovers(cut ? cut.allCov : coverFaces(m, up), '_covers_up', up);
    if (cut) {
      // the open body with the lamps up: what CarLights trades the open body for
      const om = m.key + '_open_up';
      stats[om] = writeObj(path.join(dir, om + '.obj'), up, [{ name: om, faces: cut.openF }], om);
      fs.writeFileSync(path.join(dir, om + '.mtl'), `# PSX Racing car model\nnewmtl ${om}\nKa 1 1 1\nKd 1 1 1\nillum 1\nmap_Kd textures/${first}.png\n`);
      writeCovers(cut.bodyCov, '_covers_open_up', up);
      report.push(`${m.key.padEnd(14)} 5A lamps up: _open_up ${stats[om].faces}f, covers on Body ${cut.bodyCov.length}f, every panel the same in both states`);
    }
    if (nCovers || nUp) coverReport.push(`${m.key.padEnd(17)} covers on the lamps-up body ${String(nUp).padStart(4)}f`);
  }

  // LENS VARIANT (CarModelDef.lensBodyMesh / lensHeadMesh / lensTailMesh): the
  // body with its lamp optics recessed behind separate clear covers. Three
  // files - `${key}_lens.obj` (the body: every non-wheel, non-cover object),
  // `${key}_lens_head.obj` and `${key}_lens_tail.obj` (one cover object each,
  // their own files because the covers wear their own material and Unity's
  // OBJ importer merges by material). Scaled by the A body's factor, never its
  // own, so all of them coincide with the body; the wheels are the A wheels.
  if (m.lens) {
    const ln = parseObj(m.lens);
    for (const p of ln.v) { p[0] *= s; p[1] *= s; p[2] *= s; }
    const isHead = n => /^Headlight_Lenses/i.test(n), isTail = n => /^Taillight_Lenses/i.test(n);
    const groups = { body: [], head: [], tail: [] };
    for (const o of ln.objects) {
      if (wheelSlot(o.name)) continue;
      (isHead(o.name) ? groups.head : isTail(o.name) ? groups.tail : groups.body).push(...o.faces);
    }
    for (const [suffix, faces] of [['_lens', groups.body], ['_lens_head', groups.head], ['_lens_tail', groups.tail]]) {
      if (faces.length === 0) throw new Error(`${m.key}: lens variant has no ${suffix} faces`);
      const mtl = m.key + suffix;
      stats[mtl] = writeObj(path.join(dir, mtl + '.obj'), ln, [{ name: mtl, faces }], mtl);
      fs.writeFileSync(path.join(dir, mtl + '.mtl'),
        `# PSX Racing car model
newmtl ${mtl}
Ka 1 1 1
Kd 1 1 1
illum 1
map_Kd textures/${first}.png
`);
    }
    report.push(`${m.key.padEnd(14)} lens variant body=${stats[m.key + '_lens'].faces}f head=${stats[m.key + '_lens_head'].faces}f tail=${stats[m.key + '_lens_tail'].faces}f (x${s.toFixed(4)}, the body's scale)`);
  }

  for (const f of skins)
    fs.copyFileSync(path.join(texDir, f), path.join(dir, 'textures', skinName(f) + '.png'));
  // A dedicated wheel sheet, where the model has one. Not a livery, but the
  // baker needs it to keep the pickup's wheels from being painted body colour.
  if (fs.existsSync(path.join(texDir, 'wheel.png')))
    fs.copyFileSync(path.join(texDir, 'wheel.png'), path.join(dir, 'textures', 'wheel.png'));

  if (m.game) copyGame();
  calmPaint(m, dir);
  smoothPanes(m, dir);
  report.push(`${m.key.padEnd(14)} body=${String(stats[m.key].faces).padStart(4)}f ` +
              `wheels=${stats[m.key + '_wheels_f'].faces}+${stats[m.key + '_wheels_r'].faces}f ` +
              `skins=${String(skins.length).padStart(2)}  ${m.parts ? 'parts=' + m.parts.join('+') : ''}`);
}
console.log(report.join('\n'));
// THE COVER CHECK: every exported shell, with its covers; a shell whose source
// has cover faces the export did not write is a failure, named.
console.log('\nCLEAR LAMP COVERS\n' + coverReport.join('\n'));
const missing = coverReport.filter(l => / covers +0f/.test(l));
console.log(`${coverReport.filter(l => !/ +0f/.test(l) && !/lamps-up/.test(l)).length} shells with covers, ${missing.length} without (their sources have none)`);
console.log(`\n${MODELS.length} models -> ${path.relative(project, outRoot)}`);
