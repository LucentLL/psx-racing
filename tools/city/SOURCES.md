# Charlotte data: sources and licences

The registry of every source Charlotte's data is made from, what it is used
for, its licence and what that licence asks of us. Every package of the
Charlotte refinement that adds a source adds it here first (plan section 2.3,
"Sources"). Nothing from Google goes into any file: Google Maps, Street View
and satellite imagery are looked at, at named spots, and never saved, traced or
copied.

## Credits

**This table is read by tools** (`tools/city/lib/sources.mjs`). Each row is
one credit line, and everything that prints a credit is made from it:

- `tools/city/export_osm.mjs` joins the `credit` lines (one per line, in this
  order, every row) into the attribution it writes into `charlotte_city.bytes`
  (section META) and `charlotte_routes.json` (`attribution`);
- `tools/city/credits.mjs --write` writes, for each EDITION (see below), the
  pause menu's **CREDITS** page (`Assets/PSXRacing/Resources/psx_credits.txt`
  for ALL, `psx_credits_main.txt`, `psx_credits_city.txt`; `CreditsPanel.Text`
  loads the one for the build), the one-line credit a front page prints
  (`psx_credits_line.txt`, one `EDITION: line` row each, made from the `short`
  column; the CITY front page, `CityFrontEnd`, prints CITY's) and
  **`LICENSES.txt`**, which every WebGL build carries beside `index.html`
  (`Assets/WebGLTemplates/PSXMobile/LICENSES.txt` for ALL, `LICENSES-MAIN.txt`,
  `LICENSES-CITY.txt`; `PSXBuildWebGL.PickLicenses` publishes the build's own
  edition's as `LICENSES.txt`);
- `node tools/city/credits.mjs` (no flag) checks all of them are up to date,
  and `credits.mjs --build <Build/WebGL> --edition CITY` checks the
  `LICENSES.txt` a finished build carries is that edition's
  (`tools/build-and-publish.ps1` runs it before a deploy).

**THE EDITIONS** (the owner, 2026-09-28: "Charlotte map and Charlotte tracks
should be in their own version until being united"): MAIN, at the site root,
ships the stages and none of Charlotte's data; CITY, at `/city/`, ships
Charlotte and none of the stages. So a credit belongs to the editions whose
build carries its data, and that is what `shipped in` says: one
`EDITION: what` group per edition, separated by `;` (MAIN or CITY). A row
credits the editions it names there and no others; ALL (the one game again)
credits every row.

All of it refuses to run if the table is missing or a row is malformed. Keep
the `credit`, `short`, `licence`, `licence link` and `shipped in` columns plain
ASCII, one line, with no `|`. After an edit here: `credits.mjs --write`, then
the export (`--out ...`), so the data, the pages and the files say the same
thing. (The export writes every row into Charlotte's data, the stages' terrain
line included - the attribution predates the editions, and narrowing it to
CITY's rows changes `charlotte_city.bytes`, so it waits for the next export.)
The in-race HUD shows its own short OpenStreetMap line
(`RaceHUD.OsmAttribution`) for the first seven seconds; the full credits are
these lines.

| id | credit | short | licence | licence link | shipped in |
|---|---|---|---|---|---|
| osm | Road network data (c) OpenStreetMap contributors, ODbL 1.0 | Map data (c) OpenStreetMap contributors, ODbL | ODbL 1.0 | https://opendatacommons.org/licenses/odbl/1-0/ | CITY: charlotte_city.bytes, charlotte_bld.bytes, charlotte_routes.json, charlotte_sigtags.bytes, charlotte_stops.bytes, charlotte_turnlanes.bytes (turn:lanes per way, tools/city/turn_lanes.mjs); MAIN: the stage roads (Resources/*_stage.json, bogue_*.json) |
| usgs3dep | Terrain and creek beds: U.S. Geological Survey, 3D Elevation Program (3DEP) | Terrain and creek beds: USGS 3DEP | public domain | https://www.usgs.gov/3d-elevation-program | CITY: charlotte_dem.bytes, charlotte_city.bytes |
| meckgis | Creeks, lakes and ponds in Mecklenburg: Mecklenburg County GIS, CC0 1.0 | Creeks and lakes: Mecklenburg County GIS | CC0 1.0 | https://creativecommons.org/publicdomain/zero/1.0/ | CITY: charlotte_city.bytes |
| usgs3dhp | Creeks and lakes outside Mecklenburg: U.S. Geological Survey, 3D Hydrography Program (3DHP) | Creeks and lakes outside the county: USGS 3DHP | public domain | https://www.usgs.gov/3d-hydrography-program | CITY: charlotte_city.bytes |
| usfstcc | Tree canopy: USDA Forest Service, NLCD Tree Canopy Cover (2024) | Tree canopy: USDA Forest Service | public domain | https://data.fs.usda.gov/geodata/rastergateway/treecanopycover/ | CITY: charlotte_canopy.bytes |
| ncdot | Billboard density: NCDOT GIS Unit (statistics only) | Billboard density: NCDOT GIS | public record, no licence stated | https://connect.ncdot.gov/resources/gis/pages/gis-data-layers.aspx | CITY: charlotte_signs.bytes |
| terrain | Mountain stage terrain: AWS Terrain Tiles (Mapzen/Tilezen); 3DEP and SRTM data courtesy of the U.S. Geological Survey | Stage terrain: AWS Terrain Tiles, USGS | public domain; attribution requested | https://github.com/tilezen/joerd/blob/master/docs/attribution.md | MAIN: the stages' ground, mountain roads and Bogue Banks (tools/roads, tools/brp, tools/bogue) |
| integra | Liftback 95 car model (the Integra Type R DC2s): adapted from "1995 Honda Integra Type R" by OUTPISTON (https://sketchfab.com/outpiston), CC BY-NC-SA 4.0; reduced, debadged and given an underbody for this game | - | CC BY-NC-SA 4.0 | https://creativecommons.org/licenses/by-nc-sa/4.0/ | MAIN: Art/Car/Models/liftback_95; CITY: Art/Car/Models/liftback_95 |
| v8icon | Engine icon in the parts shop: drawn from "Disassembled V8 Engine Block" by Tomaso (https://sketchfab.com/Tomasoo), CC BY 4.0; parts moved and simplified into a one-colour drawing for this game | - | CC BY 4.0 | https://creativecommons.org/licenses/by/4.0/ | MAIN: Resources/PartIcons/tile_engine.png; CITY: Resources/PartIcons/tile_engine.png |

## Registry

### In use

| Source | Used for | Licence | Duty | Files, snapshot |
|---|---|---|---|---|
| **OpenStreetMap**, via the Overpass API | Roads, ramps, junction controls, streets in the core, building footprints, the three race routes; since WP-23 the billboards (`advertising=billboard`), the businesses that put up pole signs (shops, restaurants, fuel, banks, motels: `layers/business.json`), commercial and industrial land (`layers/landuse.json`: billboard zoning and frontage), the motorway junctions (`layers/junctions.json`: the guide signs' exit numbers, 2026-10-29) and `destination:lanes` on the ways into an exit (gantry panels), in `charlotte_signs.bytes`; since city fuel r1 (2026-10-30) the filling stations (`amenity=fuel` nodes, ways and multipolygons from `layers/business.json` and the building caches: where each station's model stands, its frontage, driveways and the station's own kiosk it replaces) in `charlotte_fuel.bytes` (`tools/city/stations.mjs`; no name, brand or operator tag is read) | ODbL 1.0 | Credit (above). Keep the city graph a separable derivative: non-OSM data goes in its own sections (WATR) or files. | `tools/city/cache/` (gitignored, on this machine only; sha256 in `cache_manifest.json`). `ways_all.json` and `nodes_all.json` snapshot `2026-09-12T02:44:33Z`; `streets_core.json` and `buildings_core.json` `2026-09-12T02:39:51Z`; `parts_core.json` (building:part, Uptown B2, fetched 2026-10-04 as of `[date:"2026-09-12T02:44:33Z"]`). Queries: `tools/city/fetch/`. |
| **OpenStreetMap** landuse (city-ground, 2026-12-03) | The city ground's asphalt yards: `landuse=commercial / retail / industrial` outlines from `layers/landuse.json` (the same cached layer as above), simplified to 0.5 m, in `Resources/charlotte_landuse.bytes` (`tools/city/landuse_ground.py`; no names or other tags; with the NLCD 2024 canopy grid already in `charlotte_canopy.bytes` as the green cut) | ODbL 1.0 | Credit (above): (c) OpenStreetMap contributors | `layers/landuse.json` osm_base `2026-09-29T20:30:52Z`; 2,265 rings, 34,146 vertices, 164 KB |
| **OpenStreetMap** green outlines (city ground, fetched 2026-12-04 with the owner's yes) | Where the ground is green by the map: `leisure=park / garden / golf_course / pitch / playground / recreation_ground / nature_reserve / dog_park`, `landuse=cemetery / grass / recreation_ground / village_green / meadow`, `amenity=school / grave_yard / college / university`, as outlines, pinned to the road snapshot (`fetch_layers.mjs --only green`; 9,576 elements, 10.2 MB in the cache, see `fetch/layers_manifest.json`). THE OWNER'S CONDITION (2026-12-04): "do not make them too accurate out of respect for the cemeteries and to avoid issues with schools": a cemetery and a school's grounds are plain lawn and trees; no graves, no names, no real layout. Only derived outlines may ship. | ODbL 1.0, (c) OpenStreetMap contributors (the OSM credit covers it) |
| **USGS 3DEP 1/3 arc-second DEM**, cells n35w081, n35w082, n36w081, n36w082 (Last-Modified 2026-04-17 on the USGS staging bucket) | Charlotte's 30 m ground grid (`charlotte_dem.bytes`, PDEM v3 in delta-coded 1 km blocks: the mean of the pixels in each 30 m cell, no filter; WP-13, 60 m from WP-04; the roads read it rebuilt at 60 m) and the creek beds (section WBED; WP-04b) | Public domain (US Government work) | Credit "U.S. Geological Survey, 3D Elevation Program" (above). | `tools/city/fetch/fetch_3dep.mjs` range-reads the COGs from `https://prd-tnm.s3.amazonaws.com/StagedProducts/Elevation/13/TIFF/current/` into `tools/city/cache/3dep/box13.f32` (or `%PSX_GIS_DIR%\3dep`), 6102 x 5616 px, 137 MB, gitignored; `box13.json` holds the georeference, the source files' Last-Modified/ETag and the sha256 (also in `cache_manifest.json`). |
| **Mecklenburg County GIS "Creeks and Streams"** (`CreeksAndStreams/FeatureServer/0`) and **"Lakes and Ponds"** (`LakesAndPonds/FeatureServer/0`) | Creek centrelines inside the county (class `mt640`: open channels draining more than 640 acres; the smaller open channels `mt100`/`mt300` as ravines, whose road crossings are WP-25's culverts), the lakes and ponds of 2 ha or more (section WATR; WP-04b) and the ponds of 0.2-2 ha (WP-25) | **CC0 1.0.** The county's Open Mapping site: "Unless otherwise specified, our data is released under a CC0 ('No Rights Reserved') license and our open source software projects are released under a MIT software license" (checked 2026-09-28). The layers' metadata specifies no other licence (its use limitations are a warranty disclaimer and "does not support secondary distribution", i.e. no support, not a restriction). The "MIT" the surveys quoted is the site's software licence, not the data's. | Credit (above), as a courtesy. | `tools/city/fetch/fetch_water.mjs` into `tools/city/cache/water/meck_creeks.geojson` and `meck_lakes.geojson` (gitignored); query, fetch time, count and sha256 in `tools/city/fetch/water_manifest.json`. |
| **USGS 3D Hydrography Program (3DHP)** flowlines (layer 50) and waterbodies (layer 60) | Creek centrelines outside Mecklenburg (channel lines of Strahler order 4 or more; orders 2-3 as ravines), the stream order that sets every creek's modelled width, and lakes outside the county (WP-04b), down to ponds of 0.2 ha (WP-25) | Public domain (US Government work) | Credit "U.S. Geological Survey, 3D Hydrography Program" (above). | `fetch_water.mjs` into `tools/city/cache/water/usgs_flowlines.geojson` and `usgs_waterbodies.geojson`; see `water_manifest.json`. |
| **US Census TIGERweb**, Mecklenburg County boundary (GEOID 37119) | Deciding which creeks are inside the county (county lines) and which outside (3DHP) | Public domain (US Government work) | None; not shipped. | `tools/city/cache/water/county.geojson`, same manifest. |
| **Mecklenburg County GIS, commercial impervious surface** (a local copy of 2026-12-20; its live service is never asked) | One verdict (paved or built; where the survey has nothing, by eye from a State overhead photo, NC OneMap: `tools/city/box_photo.tsv`) for each of the city's 126 made-up shop boxes: `Resources/charlotte_boxes.bytes`, by `tools/city/box_survey.py`. Places and one byte; no outline, no attribute of the survey | Mecklenburg County open data | Credit: Mecklenburg County GIS | none in the repository |
| **Mecklenburg County GIS, commercial impervious surface** (the same local copy) | One answer (flats, or a row of town houses) and a number of storeys for each of 2,702 buildings OpenStreetMap leaves unnamed and the export had made shops: `Resources/charlotte_flatuse.bytes`, by `tools/city/flatuse.py`. Places and two bytes; no name, no outline | Mecklenburg County open data | Credit: Mecklenburg County GIS | none in the repository |
| **AWS Terrain Tiles "skadi"** (Mapzen/Tilezen joerd; in the US a bare-earth mosaic built from USGS NED/3DEP, with SRTM) | The mountain stages' ground (`tools/roads`). Charlotte's ground until WP-04 (2026-09-28) | Built on public-domain USGS data; Tilezen asks for attribution | Credit (above), while any of it ships. | `tools/roads/cache/*.hgt.gz` from `https://s3.amazonaws.com/elevation-tiles-prod/skadi/`. |
| **Quarry outlines**, OpenStreetMap ways 246229420 (Arrowood Quarry) and 246229422 (Pineville Quarry) | Naming the two places where the ground may be clamped to the datum (`DEM_CLAMP` in the exporter) | ODbL 1.0 | Covered by the OSM credit. | Hand-entered boxes in `export_osm.mjs`, keyed by the way ids. |
| **USGS 3DEP** 1 m, 1/3" (the flatness survey, 2026-09-27; the exporter's own 1/3" box since WP-04) | Editor-only truth for the metrics: `tools/city/truth/` (8 transects at 2 m, core at 10 m, city at 120 m) | Public domain | Credit "U.S. Geological Survey, 3D Elevation Program" wherever it is shown. Not shipped in the game. | `tools/city/truth/`; `transects_meta.json` says how each file was made. |
| **USDA Forest Service NLCD Tree Canopy Cover** v2025.6, the 2024 layer (`nlcd_tcc_conus_wgs84_v2025_6_20240101_20241231`, catalog raster 79 of the image service `Vegetation/USFS_EDW_NLCD_TCC_CONUS` on the Interagency Imagery Portal, imagery.geoplatform.gov; the old apps.fs.usda.gov endpoint answers "migrated to IIPP") | Charlotte's canopy grid (`charlotte_canopy.bytes`, WP-08): percent tree canopy averaged onto the DEM's 60 m lattice (4 x 4 samples a cell), stored in 4-point steps. Where and how many trees each tile plants; the tree audit's truth within 25 m of the roads (the 30 m raster itself, over the audit's samples). PRESENT DAY by the owner's Q3 (the latest full year; the release's 2025 layer is its own year) | Public domain (US Government work) | Credit "USDA Forest Service" (above). | `tools/city/fetch/fetch_canopy.mjs` (exportImage of that one raster in its own projection, ESRI:102008 Albers, 30 m, snapped to its lattice, nearest neighbour, uncompressed) into `tools/city/cache/canopy/tcc2024.u8` (1928 x 2263 px, 4.4 MB, gitignored; or `%PSX_GIS_DIR%\canopy`) with `tcc2024.json` (the request, the catalog item, fetch time, sha256). `tools/city/canopy.mjs --check` rebuilds the shipped grid byte for byte. |
| **Owner's PSX texture packs** | Every material (owner rule). The city's trees (WP-08) wear the stage forest's five season atlases, composed from the CC0 "Ultimate Retro PSX Tree Pack" (elegantcrow) in the owner's art folder. The signs (WP-23) wear one atlas composed ONLY of pack pictures by `tools/city/signs_atlas.py` (plan Q6's default, pack faces only; nothing lettered in code): BurgerPiz `menu_burger.png`, the All pack's `Foods_04.jpg` (a pizza), `Foods.jpg` (bananas, a watermelon), `Paintings.jpg` (a palm beach, desert mountains), `Clothing.png` (a shirt) and `Electronics.jpg` (an old television), the Gas_station pack's own fictional `6twelve` logo and price board and its striped `Sign.jpg`, the Pizzeria pack's `sign.png` and five pictures of its `Decorative_Sign.png` (every one of its 36 looked at: two EAT GOOD FOOD tins, BURGERS BEST IN TOWN, a dancing couple, a made-up NORTH CAROLINA plate; the CAMEL, Harley-Davidson, contour-bottle and HOLLYWOOD GASOLINE signs are left out), the PSX Mega Pack's `gold_bar_mp_1.png`, the NEUROZAM-9 pill bottle's label (`T_PillBottle_PSX.png`, a made-up drug), a wheel of the boggle vehicles pack (`2_door_coupe`), PSX Textures `water_1.png`, and the lamp posts' metal (LifeSim House `Metal.jpg`, tinted for the signs' grounds). The freeway guide signs (the highway signs pass, 2026-10-29) are lettered, not pictured: their atlas `Art/City/Signs/CityGuide.png` (`tools/city/guide_atlas.py`) sets the Overpass face (row below) white on green and black on yellow, and its steel is PSX Textures II (512) `metal_roofing_pt_1.png` (galvanised: the posts, the trusses, lighter for the panels' aluminium backs) and `concrete_pt_1.png` (the footings). The roadside furniture (WP-15: utility poles, their wires and cobra-heads, the street lamps, uptown's acorn posts) wears one 256 px atlas of pack art by `tools/city/furniture_atlas.py`: PSX Textures II `wood_pt_4.png` (the guardrail posts' wood) for the poles and crossarms, and the lamp posts' LifeSim House `Metal.jpg`, tinted in linear light for the lamp posts, for black paint (the acorn posts) and for the wires; nothing drawn in code | The packs' own licences (the tree pack is CC0) | Materials only from the packs; every brand on a sign fictional (the owner). The Buildings pack's `Shops_01-31` are NOT used for signs: they are photographs of real storefronts with real names and phone numbers. The Gas_station pack's own store was `6twelve`, a parody of a real chain's name and logo, with a real oil company's grade names on its price board, and its shelves, fridges and stock room were photographs of real products with legible brands: `tools/city/fuel_art.py` (city fuel r1, 2026-10-30) rebuilds them from the pack's originals in the owner's art folder - the store as the made-up PUMPWREN (its sign and badge from the pack's own stripes, metal and a lightbox white, lettered in Overpass), every product label re-printed soft (the colours and shapes kept, no letter or logo) - under the same file names, so the town station, the circuits' fuel stops, the city's stations and the garage's crates (`Deposit.jpg`) all change with it. | `Assets/PSXRacing/Art` (trees: `Art/BRP/Gen/TreeAtlas*.png`; signs: `Art/City/Signs/CitySigns.png` and its night mask; furniture: `Art/City/Furniture/CityFurniture.png`). |
| **Uptown facades (Uptown B1, 2026-10-04)**: the owner's **skyscraper_pack** (`PSX Assets/PSX Racing/skyscraper_pack/textures`) `building_03.png` (silver grid curtain wall), `building_04.png` (blue glass), `building_08.png` (teal glass, its lower half), copied to `Assets/PSXRacing/Art/City/Facade/Source/skyscraper_building_03/04/08.png`; and the **Buildings** pack's `building_10.jpg` (precast stone) and `building_01.jpg` (brick), already in the game as `Art/City/city_facade_mid.jpg` / `city_facade_tower.jpg` | The facade atlas every OSM tower, midrise and brick block wears (`Art/City/Facade/city_facade_atlas.png` + `_night.png`, made by `py tools/city/facade_atlas.py`): five looks, tinted per building from OSM `building:colour`/`building:material` (PBLD v2) or a palette by type. Window art only - no lettering, logos or brand marks in any of the five | **Owner's licensed asset (owner confirmed 2026-10-04)** for the skyscraper_pack, Buildings pack and PSX Mega Pack (the Mega Pack is not used here); PSX Textures v3.1 and II v1.6 (Pizza Doggy) allow commercial use, attribution appreciated | None required; no brands in any texture (owner rule). | `Art/City/Facade/` (sources in `Source/`, fixed-GUID metas). |
| **Office-tower facades (2026-10-12)**: Pizza Doggy **PSX Textures v3.1** `256/Color Maps/concrete_2.png` (copied to `Art/City/Facade/Source/psx_concrete_2.png`) as the stone grain, the skyscraper_pack `building_04.png` glass in the windows, the window grid drawn by `tools/city/facade_atlas.py` | Facade atlas columns 5 (granite office, punched windows) and 6 (precast office, ribbon windows), classic and the Enhanced twin | Owner's licensed packs (as above; PSX Textures allows commercial use). NOT used, by owner rule 2026-10-12: the Low Poly City packs and the Environment_Overhaul1 urban art (rights unresolved) | None required | `Art/City/Facade/` |
| **Tower-scale structure parts (2026-10-16)**: Pizza Doggy **PSX Textures II v1.6** `256/Color Maps/metal_panels_pt_4.png` and `metal_shutters_pt_1.png` (copied to `Art/City/Facade/Source/psx2_metal_panels_4.png` / `psx2_metal_shutters_1.png`), and the **PSX Textures v3.1** `concrete_2` already there, made grey (linear mean 0.5) by `tools/city/facade_atlas.py` `parts()` | Facade atlas column 7 (classic and the Enhanced twin): the surfaces of the corner piers, fins, spandrel and belt bands, louvred plant floors, copings and lobby frames PSX/Lit's facade structure draws on every tower; the bands themselves are laid out in the shader. Which pattern a real uptown tower wears is MEASURED off the reference model (`ref/blender_wallrhythm.py`, `ref_looks.py --rhythm`): two sums per wall triangle, no pixel of it shipped | Owner's licensed packs (PSX Textures allows commercial use) | None required; no brands | `Art/City/Facade/` |
| **NCDOT Outdoor Advertising Public View** (ArcGIS item `8c45d63946404849aaaeb736db851229`, `NCDOT_Outdoor_Advertising_Public_View/FeatureServer/0`) | STATISTICS ONLY (plan Q8's default): billboards per km of each interstate and US/NC route in Mecklenburg (the plan critic's `billboard_density.mjs`, 2026-09-28: I-77 1.20, I-85 1.49, I-277 1.97, I-485 0.29, US 74 1.25 ... per km; interstates 0.87, US/NC 0.60 as class figures), and the sizes and heights the boards are built to (face median 12 x 36 ft, p90 14 x 48; total height median 44 ft). No position, record or attribute of a permit is shipped: `tools/city/signs.mjs` holds the per-route figures as constants and places the boards at random on each route's zoned stretches | Public record; no licence stated | Credit "NCDOT GIS Unit" (above). | Not cached in the repo; the critic's copy is in the planning scratchpad. |
| **Overpass** (Delve Withrington and the Overpass Project Authors, Red Hat; google/fonts `ofl/overpass/Overpass[wght].ttf`, downloaded 2026-10-29, kept as `tools/city/fonts/Overpass-Variable.ttf` with its `OFL.txt`) | The freeway guide signs' letters (the highway signs pass): the open face drawn from the FHWA Standard Alphabets ("Highway Gothic", 1990s US guide signs; not Clearview), rasterised at weight 720 into `Art/City/Signs/CityGuide.png` by `tools/city/guide_atlas.py`; and (city fuel r1, 2026-10-30) the filling stations' brand-free lettering - PUMPWREN, FOOD MART, REGULAR 87, the flip numerals, SELF SERVE - rasterised into the Gas_station pack's `6twelve.jpg`, `6twelve_Sign.png` and `6twelve_Sign_Emissor.png` by `tools/city/fuel_art.py` | SIL Open Font License 1.1 | None for rasterised letters (the font file itself is never shipped; were it ever, `OFL.txt` goes with it and the name stays). | `tools/city/fonts/` |
| **North Carolina 19A NCAC 02E .0203** (outdoor advertising on controlled routes) | Where a billboard may stand: commercial or industrial land within 660 ft of the right of way; 500 ft between structures on the same side of a freeway, 100 ft inside a town; faces of at most 1,200 sq ft. Read 2026-09-29 from NCDOT's copy of the rule | Law (formulas only) | Nothing copied. | - |

### Planned (not used yet): add the row above when a package starts using it

| Source | For | Licence | Duty |
|---|---|---|---|
| USGS 3DEP 1 m / NC Phase 4 QL1 lidar (2016-17) | Ditch templates and spot checks (not shipped) | Public domain | Same credit. |
| NC Spatial Data Download / NC OneMap | Alternative lidar access | Verify the terms first | Record on use. |
| USGS NHDPlus HR | Flow and slope attributes, if ever needed (3DHP replaced it for WP-04b) | Public domain | Credit USGS. |
| Mecklenburg County GIS (TreeCanopy (optional edge sharpening for WP-08; not used), Streets `SPEEDLIMIT`/`NUMBEROFLANES`/`PAVEMENTWIDTH`, EdgeOfPavement) | WP-08, 20, 25, 32; metrics ACCURACY | CC0 unless a layer says otherwise (see the Creeks and Streams row above; the "MIT" is the county site's software licence) | Check each layer's metadata before shipping it. |
| City of Charlotte open data (signals, street trees, sidewalks, resurfacing `CURB`, storm channels) | WP-16, 20, 22, 25 | CC BY 4.0 | In-game credit "City of Charlotte", a licence link, and a note that the data was modified. |
| NLCD land cover | WP-21 | Public domain | Credit USGS/MRLC. (The tree canopy is in use: see above.) |
| FHWA NBI | Bridges | Public domain | - |
| NCDOT GIS (structures, guardrail, road characteristics, signals, AADT; outdoor advertising is in use as statistics, above) | Validation and statistics only | No licence stated | Derived placements only with the owner's OK and NCDOT's confirmation. Credit "NCDOT GIS Unit". Strip `Google_Map` / `GOOGLE_LINK` fields from anything kept. |
| FHWA MUTCD; AASHTO | Taper lengths, sign mounting, radii | Formulas only | Nothing copied. |
| npm `geotiff` | Not needed: `fetch_3dep.mjs` reads the COGs itself (TIFF directory, LZW, floating-point predictor) | MIT | - |
| tinf inflate (only if `DeflateStream` fails on WebGL) | WP-13 | zlib | Keep the notice in the source. |

### Retired

| Source | Used for | Until | Notes |
|---|---|---|---|
| **Racing-Game-2 traced water** (owner's own work) | The creeks and Lake Wylie (WATR) and the water spans they caused | WP-04b (2026-09-28) | 30 lines and 2 lakes traced from RG2 `Maps/Rivers and Lake.png`, registered with a 23 m ICP residual; none of its lines passed within 50 m of the five creek beds the terrain audit measures. What the drawing was traced over was never recorded; nothing ships from it now. Kept byte for byte in `tools/city/vendor/rg2/` as the record. |
| **Racing-Game-2 I-485 rows** | Registering that traced water (ICP) | WP-04b | `tools/city/vendor/rg2/i485_fit.json`, kept as the record. |

### Not a source

Google Maps, Street View and satellite imagery: **look only**, at the spots a
package names. Nothing saved, traced or copied; no bulk scraping. The same goes
for NCDOT signal design plans (`Signal_Pla`).

## Notes

- **One pinned fetch for the layers later packages need** (critic C19):
  `tools/city/fetch/fetch_layers.mjs` fetches pedestrian crossings, turn
  restrictions, traffic calming, railways and level crossings, power poles and
  lines, trees, advertising, barriers and culverts over the beltway bbox,
  every query pinned with `[date:"2026-09-12T02:44:33Z"]` (the road
  snapshot's `timestamp_osm_base`), so node ids and way splits match the
  graph. Bodies in `tools/city/cache/layers/` (gitignored); what was fetched,
  when, how many elements and each body's sha256 in
  `tools/city/fetch/layers_manifest.json` (committed). An answer from a server
  whose data ends before the pinned date is refused (a stale mirror silently
  answers a future `[date:]` with its own last state). OpenStreetMap, ODbL,
  covered by the OSM credit. Nothing ships from these until a package uses
  them.
- **City rail (2026-12-04)** uses the railways layer: `tools/city/railways.mjs`
  writes `Assets/PSXRacing/Resources/charlotte_rail.txt` (the ways' geometry,
  kind, service, bridge / tunnel / layer, the level-crossing nodes and platform
  centres; no name, operator or network tag). OpenStreetMap, ODbL, covered by
  the OSM credit. The crossings' signs atlas `Resources/city_rail_signs.png` is
  drawn by `tools/city/rail_signs_atlas.py` (generic MUTCD hardware, no source).
- The fetch scripts in `tools/city/fetch/` that made the road cache send a
  User-Agent with the owner's e-mail address, and they are in the public
  repository. Replacing it with the repository URL is owner question Q12; they
  are unchanged until he answers (the new `fetch_layers.mjs` names the
  repository only).
