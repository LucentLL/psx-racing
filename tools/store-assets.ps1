# Paid Asset Store files the builder uses. The repo is PUBLIC, so they are
# gitignored (Assets/StoreAssets/) and extracted here from the owner's local
# Asset Store cache into a checkout or sandbox. Each file keeps its package
# GUID (.meta comes from the package too), so materials and scenes that point
# at it survive a re-extract. A missing package is a warning, not an error:
# every builder that reads Assets/StoreAssets falls back to its old geometry.
#
#   powershell -ExecutionPolicy Bypass -File tools\store-assets.ps1 [-Dest <project root>] [-Only <part of a package name>]
#
# MADE FROM THESE FILES LATER, by the PC content pass in Unity, not here: a copy of each of the eight scanned trunks' pictures
# (four beeches, four Meadow poplars) whose upper end runs over into the pack's tiling bark (PSXRacingBuilder.BarkRunOver.cs):
#   NMForest/Trees/Gen/T_beech_trunk_0x_BC_runover1.png and Meadow/Poplar/Gen/T_Poplar_trunk_0x_BC_runover1.png, 2 to 6 MB each on disk.
# They stand in for the scans' own pictures at the same size and format, so the game holds no more in memory. Cut from the packs:
# gitignored like the rest of Assets/StoreAssets, never committed. Missing = the scans as they are.
#
# -Only "UAA - City Props" extracts just the packages whose name contains that text (a lean
# sandbox that needs one pack, not the forest's gigabytes).
param([string]$Dest = (Split-Path -Parent $PSScriptRoot), [string]$Only = "")

$ErrorActionPreference = "Stop"
$cache = Join-Path $env:APPDATA "Unity\Asset Store-5.x"

# package (relative to the cache) -> list of (guid, path under Assets/StoreAssets)
$wanted = @(
    @{ Pkg = "Testmobile\3D ModelsEnvironments\UAA - Business - Paint booth.unitypackage"
       Files = @(
         @("205f38c8ca6458843ae7c41f7e35dd6e", "PaintBooth/PaintBooth.fbx"),
         @("0274b023e4dbe244fac4188afbe58795", "PaintBooth/PaintBooth.psd"),
         @("936c9acc3bbf27d4e815a9d8ad3bb4ea", "PaintBooth/PaintBooth.mat"),
         @("e177add074387204780e488ef24ed147", "PaintBooth/PaintBooth.prefab")) },
    @{ Pkg = "NatureManufacture\3D ModelsVegetation\Forest Environment - Dynamic Nature.unitypackage"
       Files = @(
         @("4cc27bd429a223f40ac611afbccac943", "NMForest/Trees/T_beech_atlas_BC.tga"),
         @("6bb59cb60f1363f49b1c4c14e99351af", "NMForest/Trees/T_beech_atlas_Maskmap.tga"),
         @("fe6cc3f9821c7cf468ab343446d0b534", "NMForest/Trees/T_beech_atlas_N.tga"),
         @("108bb32b3ae516444aa4d347cd11db83", "NMForest/Trees/T_beech_bark_01_BC.tga"),
         @("34453a332c22bbe4f8b8ace2cb142853", "NMForest/Trees/T_beech_bark_01_MaskMap.tga"),
         @("862c78df8baca6c46abe192a1f9d2b99", "NMForest/Trees/T_beech_bark_01_N.tga"),
         @("9590d59b02bd9d6438db6ec2e8872de8", "NMForest/Trees/T_beech_bark_02_BC.tga"),
         @("f35c1447312f57047a1dabfa554e5022", "NMForest/Trees/T_beech_bark_02_MaskMap.tga"),
         @("e0fa558b10ffe8b45a2254efd66d3e7f", "NMForest/Trees/T_beech_bark_02_N.tga"),
         @("6bc36933f2eb3a541b21e511ec969790", "NMForest/Trees/T_beech_trunk_02_BC.tga"),
         @("1ea360b2f877d924c9f2ccdd6a7f9e48", "NMForest/Trees/T_beech_trunk_02_MaskMap.tga"),
         @("70d17b7f7e31ec44bb922af4b4dbc780", "NMForest/Trees/T_beech_trunk_02_N.tga"),
         @("fa07e5a779d44de448d90aa654866987", "NMForest/Trees/T_beech_trunk_03_BC.tga"),
         @("4b18f34816cfc0d45ae4ce635d8e33ea", "NMForest/Trees/T_beech_trunk_03_MaskMap.tga"),
         @("bc002fdc234b9ef4d86f1b96be2ef649", "NMForest/Trees/T_beech_trunk_03_N.tga"),
         @("583a61a478e003347850106461a3e68f", "NMForest/Trees/T_beech_trunk_06_BC.tga"),
         @("b9d7e19edc777044490978287adc8a49", "NMForest/Trees/T_beech_trunk_06_MaskMap.tga"),
         @("3a558fc990e2e574ba058651e0b1c939", "NMForest/Trees/T_beech_trunk_06_N.tga"),
         @("ad52be398ab9669478ed520f21046b37", "NMForest/Trees/T_beech_trunk_07_BC.tga"),
         @("3f18eb1dd0dc9354abc71d1b7334725c", "NMForest/Trees/T_beech_trunk_07_MaskMap.tga"),
         @("8df1c4f3bfd6bd84794d054cdbd7e832", "NMForest/Trees/T_beech_trunk_07_N.tga"),
         @("da7e7750376bf2649ae825bc9d2e5739", "NMForest/Trees/beech_tree_01.FBX"),
         @("8fb09a02eea01134184ab701e75f51dd", "NMForest/Trees/beech_tree_02.FBX"),
         @("8ea4d9b8b8edcf84eb3dd453c78f0905", "NMForest/Trees/beech_tree_03.FBX"),
         @("764eea74b24d6ad44ba2a0607480b983", "NMForest/Trees/beech_tree_06.FBX"),
         @("7609a6571b8ed55499aa110c02cd764d", "NMForest/Trees/beech_tree_07.FBX"),
         @("a7205cd30aa86c740bf4e4d3dbf7b90a", "NMForest/Trees/beech_tree_08.FBX"),
         @("5af05d805d74c974286984104e05ccd9", "NMForest/Ground/T_ground_beech_forest_leaves_01_BC_SM.tga"),
         @("3905e92499e0b194587776e8f6cd4c75", "NMForest/Ground/T_ground_beech_forest_leaves_01_N.png"),
         @("9ba3ffdf81bfde0458fbee298134e5a5", "NMForest/Ground/T_ground_beech_forest_leaves_02_BC_SM.tga"),
         @("a19ce1611dc05c54fa247710907e8871", "NMForest/Ground/T_ground_beech_forest_leaves_02_N.png"),
         @("55c91db62ff79ac4a95ec25ac2e05a7e", "NMForest/Ground/T_ground_beech_forest_moss_02_BC_SM.tga"),
         @("f5f011fa4047c2a4faefe3788490b062", "NMForest/Ground/T_ground_beech_forest_moss_02_N.png"),
         @("2da5b1647d91761429a14e1b39899ad5", "NMForest/Ground/T_ground_beech_forest_plants_01_BC_SM.tga"),
         @("57fb86875251b1c40a0b2a7ff8779dca", "NMForest/Ground/T_ground_beech_forest_plants_01_N.png"),
         @("a5834c0ff764b0e4a9df15774c59b6af", "NMForest/Ground/T_ground_beech_forest_rocks_01_BC_SM.tga"),
         @("35c67879cd7202246993b5fad84a9872", "NMForest/Ground/T_ground_beech_forest_rocks_01_N.png"),
         @("2d286ecf643e7314989e0c27af290aad", "NMForest/Ground/T_ground_beech_forest_soil_01_BC_SM.tga"),
         @("352e3ca834b69d440b37ab66433b63e4", "NMForest/Ground/T_ground_beech_forest_soil_01_N.png"),
         @("745b1ac00b719f74fb3e4abf91a846cd", "NMForest/Ground/T_ground_beech_forest_stones_01_BC_SM.tga"),
         @("692f0a190c8c11043ae938fbed12869e", "NMForest/Ground/T_ground_beech_forest_stones_01_N.png"),
         @("7f7afb2ea25258e48b955e950d68498d", "NMForest/Rocks/T_beech_forest_stones_01_BC_SM.tga"),
         @("35087183b332c44418e1d4c71262a724", "NMForest/Rocks/T_beech_forest_stones_01_N.png"),
         @("dec5cddd7e32edf409f4410a4fc52b6f", "NMForest/Under/beech_tree_00_A.FBX"),
         @("35cbd4d9534afde4789fe462a90affac", "NMForest/Under/beech_tree_00_B.FBX"),
         @("b3f400b7fe747aa4eb3f6ad0ce29bd25", "NMForest/Under/beech_tree_00_C.FBX"),
         @("991374844a123ac469d5e626031905d3", "NMForest/Under/beech_tree_00_D.FBX"),
         @("32fbd98a946c7594eadbd4d79680c80e", "NMForest/Under/Forest_black_cherry_00.FBX"),
         @("53a5f4a5cfed71841863fefa353e96b8", "NMForest/Under/Forest_black_cherry_01.FBX"),
         @("d4a598ba79e8a1b48b208d38a079ed4e", "NMForest/Under/Forest_black_cherry_02.FBX"),
         @("48db8f629b5b62046938deb87352149c", "NMForest/Under/Forest_black_cherry_03.FBX"),
         @("086a7ef964ce4534ab62109983902276", "NMForest/Under/Forest_black_cherry_04.FBX"),
         @("14835cb9bdb85924299ec60f415cac06", "NMForest/Under/Forest_black_cherry_05.FBX"),
         @("951631ab54189f643956d255364fe292", "NMForest/Under/Black_cherry_MaskMap.png"),
         @("2a84d7d5bf042dd49990bde48ed10206", "NMForest/Under/Forest_black_cherry_BC.png"),
         @("65b4e508c7456014798c1b31f94b24ce", "NMForest/Under/Forest_black_cherry_N.png"),
         @("d9e406607ec43bb44a5d25896ca10075", "NMForest/Trees/T_beech_tree_01_BC_A.png"),
         @("fa54f3d0151ca2d43a51901a1f39c3a2", "NMForest/Trees/T_beech_tree_01_M.png"),
         @("51f275e9ec1c6644b9e93c3b844c73cc", "NMForest/Trees/T_beech_tree_01_N.png"),
         @("acdc4b1379c8aea4683ee7c532184d44", "NMForest/Trees/T_beech_tree_02_BC_A.png"),
         @("b4725fcdaac7d234b9c91e5fa1ac6cac", "NMForest/Trees/T_beech_tree_02_M.png"),
         @("8dc1fe65232e099479490c534838925a", "NMForest/Trees/T_beech_tree_02_N.png"),
         @("574938b2ff13a1b4a90a3f3c7c57d313", "NMForest/Trees/T_beech_tree_03_BC_A.png"),
         @("cf2b2b1461409964fbb01f9214b07c1f", "NMForest/Trees/T_beech_tree_03_M.png"),
         @("a3f5d88d59fe3924998c67c52fc4adcf", "NMForest/Trees/T_beech_tree_03_N.png"),
         @("b687f3544da252b4cb6a93f9e55c632c", "NMForest/Trees/T_beech_tree_06_BC_A.png"),
         @("9df0d2464b3be3d4184ef64cd721d47a", "NMForest/Trees/T_beech_tree_06_M.png"),
         @("909bf24dc6417e744bbf2d60f923a4d6", "NMForest/Trees/T_beech_tree_06_N.png"),
         @("128b893858c3ad2428afaec6c5dfa7d6", "NMForest/Trees/T_beech_tree_07_BC_A.png"),
         @("34930c7dd29171246bd33e9e70d3041c", "NMForest/Trees/T_beech_tree_07_M.png"),
         @("40faa368496056c4ba8cf0115284d117", "NMForest/Trees/T_beech_tree_07_N.png"),
         @("f2bad4d243eea3d4abd955b36294834f", "NMForest/Trees/T_beech_tree_08_BC_A.png"),
         @("0b4a8df126e503b45a05443f9ee578f5", "NMForest/Trees/T_beech_tree_08_M.png"),
         @("b0a1c116310068a41902be4476f194f1", "NMForest/Trees/T_beech_tree_08_N.png"),
         @("17662ef9a5452e94ca19272ebd546eca", "NMForest/Trees/beech_tree_01_s.FBX"),
         @("1c7938ea3bf4b9d40a84d28fa49f5213", "NMForest/Trees/beech_tree_02_s.FBX"),
         @("52a42d4a3458cd044b5228fb61273cfa", "NMForest/Trees/beech_tree_03_s.FBX"),
         @("1f7ada168ea1ee1429a70e04742eff49", "NMForest/Trees/beech_tree_06_s.FBX"),
         @("ced3325ba33f95947aee1e75c98c5698", "NMForest/Trees/beech_tree_07_s.FBX"),
         @("c6e42d07694d77e43b3df8e506a6085a", "NMForest/Trees/beech_tree_08_s.FBX"),
         @("66f3925eef7750a4e8a6309cea7ba162", "NMForest/Cover/T_fern_beech_forest_01_BC_M.tga"),
         @("02d6ddbf419327245b430554923b9085", "NMForest/Cover/T_fern_beech_forest_01_MT_AO_SM.tga"),
         @("f31a956c97ee87542b7f71bafcd6bac1", "NMForest/Cover/T_fern_beech_forest_01_N.png"),
         @("9e29e24fd0262414abec75fd4f12d0f0", "NMForest/Cover/T_grass_beech_forest_01_BC_M.tga"),
         @("67d012a6752cb2b47a6b5b2f97f36dc6", "NMForest/Cover/T_grass_beech_forest_01_MT_AO_SM.tga"),
         @("411e30eecfedf884da59a95cf292ce2a", "NMForest/Cover/T_grass_beech_forest_01_N.png"),
         @("6dbe9058e0c62894dbbf95dbfdff6984", "NMForest/Cover/T_grass_beech_forest_02_BC_M.tga"),
         @("a7512b6d967bd96478796722c4bb797a", "NMForest/Cover/T_grass_beech_forest_02_MT_AO_SM.tga"),
         @("1bb667c911bd3474596944d212e7c5c9", "NMForest/Cover/T_grass_beech_forest_02_N.png"),
         @("1bae9eb90e3b17344a81f8fd598cc293", "NMForest/Cover/T_grass_beech_forest_03_BC_M.tga"),
         @("998ab74471d0e2e48b780e72c687799b", "NMForest/Cover/T_grass_beech_forest_03_MT_AO_SM.tga"),
         @("76798a4cc54082d47a24935f5793c71a", "NMForest/Cover/T_grass_beech_forest_03_N.png"),
         @("549e78d8244885d40a804274b1123e30", "NMForest/Cover/T_plant_beech_forest_01_AO_SM.tga"),
         @("baca900bcdf4d5e4eb2a9cbd7dd7a11c", "NMForest/Cover/T_plant_beech_forest_01_BC_M.tga"),
         @("4913ff5de82df974196188bc44b41ef2", "NMForest/Cover/T_plant_beech_forest_01_N.png"),
         @("7350bda4517884542b2221b73606833c", "NMForest/Cover/T_plant_beech_forest_02_BC_M.tga"),
         @("90686d1997ff2c541a6102d5bfba3b00", "NMForest/Cover/T_plant_beech_forest_02_MT_AO_SM.tga"),
         @("e35bfe1596382b84eb8e6d48917db8b9", "NMForest/Cover/T_plant_beech_forest_02_N.png"),
         @("34097f786da9b5b43b3468f133b4ce19", "NMForest/Cover/T_plant_beech_forest_03_AO_SM.tga"),
         @("b6a6ef3f0a0669d42a29393e47bbfa30", "NMForest/Cover/T_plant_beech_forest_03_BC_M.tga"),
         @("67703f856ec80874e8d6ed141ec4dc4a", "NMForest/Cover/T_plant_beech_forest_03_N.png"),
         @("ccd6965d521800c47a53d0e98fa9980d", "NMForest/Cover/T_shaggy_soldier_beech_forest_01_AO_SM.tga"),
         @("d95c31533e2865949a3f809e2efd6864", "NMForest/Cover/T_shaggy_soldier_beech_forest_01_BC_M.tga"),
         @("101a0988238469443adca888279b79b5", "NMForest/Cover/T_shaggy_soldier_beech_forest_01_N.png"),
         @("b057516a5b05d9b4f8965eb46886c45f", "NMForest/Cover/foliage_fern_01_1.fbx"),
         @("1cdfae11bca99944295f991c48e52b65", "NMForest/Cover/foliage_fern_01_2.fbx"),
         @("344986d05ad5aed4db9af8a1ec3a156a", "NMForest/Cover/foliage_fern_01_3.fbx"),
         @("bd529c55f12bc9840a9f622f43021825", "NMForest/Cover/foliage_fern_01_4.fbx"),
         @("0fa07d932dfb84c4b8d3fba76793e5c1", "NMForest/Cover/grass_beech_forest_01_1.fbx"),
         @("ba54c1401f1ebd3409aa51649e84c4d8", "NMForest/Cover/grass_beech_forest_01_2.fbx"),
         @("00bd8af57d588ad40a10cc63f59866b2", "NMForest/Cover/grass_beech_forest_01_3.fbx"),
         @("6bc894472945e0f47a893d45e8a88148", "NMForest/Cover/grass_beech_forest_01_4.fbx"),
         @("02a7ac27dfe42bf459d84cb1742a2390", "NMForest/Cover/grass_beech_forest_02_1.fbx"),
         @("aebd439a77f456c489696f8cf3a65ea8", "NMForest/Cover/grass_beech_forest_02_2.fbx"),
         @("f0d216df985a5f64fbf3741a9743ed3b", "NMForest/Cover/grass_beech_forest_02_3.fbx"),
         @("74256eacdc260024aad6db17290785e8", "NMForest/Cover/grass_beech_forest_03_1.fbx"),
         @("1f7508c82ff38aa4883a5ca27cd964be", "NMForest/Cover/grass_beech_forest_03_2.fbx"),
         @("70476273fc8e7f646ba881cc54df9661", "NMForest/Cover/grass_beech_forest_03_3.fbx"),
         @("aad64395b6e778a44af735d6b8d847e1", "NMForest/Cover/plant_beech_forest_01_1.fbx"),
         @("9b8dff9dfda6af948ac3c086810ddde0", "NMForest/Cover/plant_beech_forest_01_2.fbx"),
         @("1fb5bca18fbbabf4db732b2dcd7cd7ab", "NMForest/Cover/plant_beech_forest_01_3.fbx"),
         @("156548a23a9ce0c4ea689be2bd84bc24", "NMForest/Cover/plant_beech_forest_01_4.fbx"),
         @("08644d9068b29a84595a75945888db13", "NMForest/Cover/plant_beech_forest_02_1.fbx"),
         @("26e1302f3c195854da5a9b52e8b9992e", "NMForest/Cover/plant_beech_forest_02_2.fbx"),
         @("4a6f660ffffb173408d7d410b66513e1", "NMForest/Cover/shaggy_soldier_beech_forest_01_1.fbx"),
         @("5581eaa30d0491f4a8c3a28599fcd2c6", "NMForest/Cover/shaggy_soldier_beech_forest_01_2.fbx"),
         @("27efaf628d9ee164ba60280eae9aae3b", "NMForest/Cover/shaggy_soldier_beech_forest_01_3.fbx"),
         @("3b444d2f019180f4eab3c664beddc121", "NMForest/Debris/T_beech_forest_details_01_BC_M.tga"),
         @("0166341a389ff1f4a927c60b48635665", "NMForest/Debris/T_beech_forest_details_01_N.png"),
         @("0a2b0b0b47d278444b57d4ddb0ed8bb9", "NMForest/Debris/T_beech_forest_moss_01_BC_SM.tga"),
         @("1dbef6b018e442b428e2c49c77d227c6", "NMForest/Debris/T_beech_forest_moss_01_N.png"),
         @("2e405d042a8ab494281cc7b750698f71", "NMForest/Debris/beech_forest_detail_branches_01.fbx"),
         @("7562ffd725b457e41a97675ff8da09e6", "NMForest/Debris/beech_forest_detail_branches_02.fbx"),
         @("bc3db5393581997419209ff2aa52e139", "NMForest/Debris/beech_forest_detail_branches_03.fbx"),
         @("7789395437417a14098169276bac23f2", "NMForest/Debris/beech_forest_detail_leaves_01.fbx"),
         @("2b33ed0b774cf9349a1504040214e14b", "NMForest/Debris/beech_forest_detail_leaves_02.fbx"),
         @("3de8d26af8481e44cabeddfd4eb4a162", "NMForest/Debris/beech_forest_detail_leaves_03.fbx"),
         @("eabb086fc275ddf4d9902a7d2c9a1b22", "NMForest/Debris/beech_forest_detail_moss_01_1.fbx"),
         @("13ebb65a800874844b22b38953976d5f", "NMForest/Debris/beech_forest_detail_moss_01_2.fbx"),
         @("13300af2397606440935590ab87217b5", "NMForest/Debris/beech_forest_stones_01_1.fbx"),
         @("6f831031093f2fb42bb43598bd99dd4c", "NMForest/Debris/beech_forest_stones_01_10.fbx"),
         @("8d3cc89fc2a57134e8c7ac65f6d8698f", "NMForest/Debris/beech_forest_stones_01_11.fbx"),
         @("29c22f234f1f7694dbfbcbfcc7bfc8be", "NMForest/Debris/beech_forest_stones_01_12.fbx"),
         @("c066145505851ec4daf1e746d0c16e08", "NMForest/Debris/beech_forest_stones_01_13.fbx"),
         @("4f3e969432bf95242a4f07518d6c9c4e", "NMForest/Debris/beech_forest_stones_01_14.fbx"),
         @("55b6e49353c3d6a448dbaaa14e65a89a", "NMForest/Debris/beech_forest_stones_01_2.fbx"),
         @("f9e1657da836ed24d90af5adc9863fe5", "NMForest/Debris/beech_forest_stones_01_3.fbx"),
         @("6a34f645448be3c42a8307259f1ffb1f", "NMForest/Debris/beech_forest_stones_01_4.fbx"),
         @("3e3a949e2ac70c544b93b3cfc9dd916e", "NMForest/Debris/beech_forest_stones_01_5.fbx"),
         @("1080dfb56cb132c4c8922a48e161b7f1", "NMForest/Debris/beech_forest_stones_01_6.fbx"),
         @("c89ab33515cb8744194d4240ba904eff", "NMForest/Debris/beech_forest_stones_01_7.fbx"),
         @("6136fcd9297d0b24cbb72b6aa0a44bd3", "NMForest/Debris/beech_forest_stones_01_8.fbx"),
         @("8008a18e065decc4dacd6aeffbb0c7c2", "NMForest/Debris/beech_forest_stones_01_9.fbx"),
         @("f963ab18113bcc141975c4e7c686005b", "NMForest/Debris/T_beech_dead_logs_01_BC.tga"),
         @("7e7dcf44b0cbd404caa30cf19ca1fcda", "NMForest/Debris/T_beech_dead_logs_01_N.tga"),
         @("a8cdb86f6c086454a9a321ad467076c6", "NMForest/Debris/T_beech_forest_branches_01_BC_SM.tga"),
         @("149ad1d68baaca34884551a9b0ec4ec0", "NMForest/Debris/T_beech_forest_branches_01_N.png"),
         @("c07a53f7c49026948908c4bdf8fc7916", "NMForest/Debris/T_beech_forest_stumps_01_BC_SM.tga"),
         @("39f3a9e544d22644d926bffd09c8bb27", "NMForest/Debris/T_beech_forest_stumps_01_N.png"),
         @("d2b06831757154442b701bd22cac5c51", "NMForest/Debris/beech_forest_branch_01_1.fbx"),
         @("b29836f792eca8e4eb46d9b8b5c3e79a", "NMForest/Debris/beech_forest_branch_01_2.fbx"),
         @("d583664470c56584f809193ebdf518c0", "NMForest/Debris/beech_forest_branch_01_3.fbx"),
         @("8427f5c0fa9165949a838fd1eb316a26", "NMForest/Debris/beech_forest_branch_01_4.fbx"),
         @("8cc504f5d27298a4d9430b662219b690", "NMForest/Debris/beech_forest_branch_01_5.fbx"),
         @("04838d019d445af4bba64d1b0f83c3d2", "NMForest/Debris/beech_forest_stump_01_1.fbx"),
         @("045b5f5ce40e6a145a5f0521fc478cc4", "NMForest/Debris/beech_forest_stump_01_2.fbx"),
         @("1494edb7de029294da2f248c81e37d02", "NMForest/Debris/beech_forest_stump_01_3.fbx"),
         @("709ea712aad68464aaea5739fa45092a", "NMForest/Debris/dead_log_01.FBX"),
         @("e3644191f061d994b969b5258672f3b0", "NMForest/Debris/dead_log_02.FBX"),
         @("68a386d7f664d1846be1bba575dabccd", "NMForest/Debris/dead_log_03.FBX"),
         @("75a31514d9c930744802dbf2bd81b58a", "NMForest/Debris/dead_log_04.FBX"),
         @("90c7bf6c95da84545be7be9c32a31913", "NMForest/Debris/dead_log_05.FBX")) },
    @{ Pkg = "NatureManufacture\3D ModelsEnvironmentsLandscapes\Autumn Valley - Level.unitypackage"
       Files = @(
         @("fcfe3543dfe2f474883ede02af1c6adb", "NMForest/Trees/T_beech_atlas_BC_autumn.tga"),
         @("ace9571fd70fe5e4598b3ec2b64202b3", "NMForest/Autumn/T_beech_tree_01.png"),
         @("14891d73ab7b0f04c8ba592783f41279", "NMForest/Autumn/T_beech_tree_02.png"),
         @("b316ba5d18f55d54c8b4d466287d5c74", "NMForest/Autumn/T_beech_tree_03.png"),
         @("d048d3e310eccce44b7d6b4cd6045b80", "NMForest/Autumn/T_beech_tree_06.png"),
         @("070f112b5aa63d34a8c2abe87702ac52", "NMForest/Autumn/T_beech_tree_07.png"),
         @("109ffc61c782fb04b81bf70196d89443", "NMForest/Autumn/T_beech_tree_08.png")) },
    @{ Pkg = "Objective Environment\3D ModelsVegetation\Big Poplar Tree FREE.unitypackage"
       Files = @(
         @("be915314847e75b49baf8d9aeb050d28", "OE/Poplar/PoplarTree001.fbx"),
         @("d7e1bc1cf7e548c42ab1a3e87bb7a549", "OE/Poplar/BranchesPoplar001.tga"),
         @("f0ee2b666bf7b4943a6415517ca86f94", "OE/Poplar/BranchesPoplar001_N.tga"),
         @("30703dd7617354e4494e425b32656f5d", "OE/Poplar/PoplarTree001_Billboard.tga"),
         @("e42d5f50ff117174f8da43a7785a4531", "OE/Poplar/Poplar_Bark001.png"),
         @("8815b262b15479d4d85d57c0552dda18", "OE/Poplar/Poplar_Bark001_N.png")) },
    @{ Pkg = "Objective Environment\Textures MaterialsNature\Grass Flowers Pack Free.unitypackage"
       Files = @(
         ,@("38bb15d6b378aff46b461e248592d1da", "OE/Grass/Grass01_BigUV.png")) },
    @{ Pkg = "NatureManufacture\3D ModelsVegetation\Meadow Environment - Dynamic Nature.unitypackage"
       Files = @(
         @("a258be2ed1511214b84b1864ea422611", "Meadow/Hills/T_Meadow_Hill_01_A.png"),
         @("ac475ca2b38de82468e64d316e08d1bd", "Meadow/Maple/T_maple_bush_BC.tga"),
         @("02c316396b3927340a84d0ffceec55b7", "Meadow/Maple/T_maple_bush_N.tga"),
         @("6a61f2999d031544e9f8f3dbb0479d97", "Meadow/Maple/maple_bush_01.FBX"),
         @("78a937e44ed7be74aaf6f1d4faacb723", "Meadow/Maple/maple_bush_02.FBX"),
         @("f44f971287dc1b64989f2cb895342b92", "Meadow/Maple/maple_bush_03.FBX"),
         @("10bdf740f77180b4891444f55cd4c0bd", "Meadow/Maple/maple_bush_04.FBX"),
         @("792508a5d9dfc0a47a874cf73c407350", "Meadow/Cliffs/T_Photoscanned_Cliff_01_BC.tga"),
         @("95f188ae7ba6fce4dbb61962f00c0b0d", "Meadow/Cliffs/T_Photoscanned_Cliff_01_Normal.tga"),
         @("4fb810299ebbd644a9a96a4d7f716120", "Meadow/Cliffs/cliff_base_01.FBX"),
         @("fb9398e39409c0e409233fcf335873db", "Meadow/Cliffs/cliff_base_02.FBX"),
         @("2133495e3605ea547876fa3180c63436", "Meadow/Cliffs/cliff_base_03.FBX"),
         @("640cd9d732d11e942833201204703c08", "Meadow/Cliffs/cliff_base_04.FBX"),
         @("75cb61786c851ed418cbd49e24e27692", "Meadow/Cliffs/cliff_base_05.FBX"),
         @("34370874dbbc004438fb1e9c8f130e3c", "Meadow/Cliffs/cliff_base_06.FBX"),
         @("b0b707f469236554e865dbcf955d75ff", "Meadow/Cliffs/cliff_base_07.FBX"),
         @("5e0507071fc9a7e45be0bb4cb471ecbc", "Meadow/Cliffs/cliff_piece_01.FBX"),
         @("22f72d18901bf94469c7faf265ea1e6f", "Meadow/Cliffs/cliff_piece_02.FBX"),
         @("0a4781d8d86a7e94cb6aac4bbc5b2cc3", "Meadow/Cliffs/cliff_piece_03.FBX"),
         @("5394bac53d2ded840b48871f431cf6dc", "Meadow/Cliffs/cliff_piece_04.FBX"),
         @("345684cd1bf9d454f9414cbe77ebde02", "Meadow/Cliffs/cliff_piece_05.FBX"),
         @("8943087ec59bcee458e8eaa7a4a24ba1", "Meadow/Cliffs/cliff_piece_06.FBX"),
         @("93e915561d452974dae3fec290f31f17", "Meadow/Cliffs/cliff_piece_07.FBX"),
         @("bdde6ab511ff0f84dbe071bfee136c1b", "Meadow/Cliffs/cliff_piece_08.FBX"),
         @("2a0450fda6d856c4a95fb23f1441bca2", "Meadow/Cliffs/cliff_piece_09.FBX"),
         @("a270a66ed15add04da09314148d223c9", "Meadow/Cliffs/cliff_piece_10.FBX"),
         @("e7df6b595eabc86468b33ac9132c426c", "Meadow/Fence/T_Wood_fence_BC.tga"),
         @("2ab5455d9bd12804ab61a56706254cf9", "Meadow/Fence/T_Wood_fence_N.tga"),
         @("28931f0ac6f4c7440b244d3f37ecff7f", "Meadow/Fence/wood_fence_type_03_A.FBX"),
         @("c6db38cf5a49abd478b8f9c76da19094", "Meadow/Fence/wood_fence_type_03_B.FBX"),
         @("fddcdd8f8fdd0c8449b9d18362be49d7", "Meadow/Fence/wood_fence_type_03_C.FBX"),
         @("78f16e48fca1d9247b1a2f9957a6fa67", "Meadow/Fence/wood_fence_type_04_A.FBX"),
         @("50d9b77f2eda09747beb0663b2e496d8", "Meadow/Fence/wood_fence_type_04_B.FBX"),
         @("1f97ea21868807847aafc8516834ded7", "Meadow/Ground/T_forest_ground_grass_01_A_SM.tga"),
         @("dc799eaceb0934442bdad22840e196b3", "Meadow/Ground/T_forest_ground_grass_01_N.png"),
         @("9c30581f43556f545a014cf4d9179265", "Meadow/Ground/T_forest_ground_leaves_01_A_SM.tga"),
         @("f0465c816db0a7d45bc908b0c3fa31c6", "Meadow/Ground/T_forest_ground_leaves_01_N.png"),
         @("211cf1761d6159142891c536074c08a1", "Meadow/Ground/T_forest_ground_needles_01_A_SM.tga"),
         @("6dd57bb2cf9450e45ad405c82801c859", "Meadow/Ground/T_forest_ground_needles_01_N.png"),
         @("e003e969c645eb7469595bf8140f0988", "Meadow/Ground/T_ground_meadow_grass_01_A_SM.tga"),
         @("5a2a364351bbb2245a45c344799805a7", "Meadow/Ground/T_ground_meadow_grass_01_N.png"),
         @("3d22ddd82c1120b41b60455e124e074a", "Meadow/Ground/T_ground_meadow_grass_02_A_SM.tga"),
         @("16d9471febc948547b653ae363485aa2", "Meadow/Ground/T_ground_meadow_grass_02_N.png"),
         # Charlotte's mesh trees (2026-11-11, ctrees): six of the broad poplars (their parts
         # per LOD are merged by the city tree kit), their pack impostor sheets (4 views in a
         # 4x1 strip), the leaf atlas and the trunks they wear; the grey willow bushes
         @("6e6c2bd6e66cea943b3e319bbc4468e7", "Meadow/Poplar/01_Poplar.FBX"),
         @("fafbf7f7fce8f2e4ab6925da2bcdce4f", "Meadow/Poplar/02_Poplar.FBX"),
         @("3bd600bd6ad25274c91c12e6a282c1e2", "Meadow/Poplar/03_Poplar_skan.FBX"),
         @("aa040970f08693e41910f1b92814249e", "Meadow/Poplar/04_Poplar_skan.FBX"),
         @("8435d3e8989cf524d8a7a46d921cd375", "Meadow/Poplar/05_Poplar_skan.FBX"),
         @("b1a6e933be59796439ea3881727ed1de", "Meadow/Poplar/07_Poplar_skan.FBX"),
         @("d8e0d23e7e6bdb6479ee14940ff81078", "Meadow/Poplar/T_Poplar_01_Cross_A_T.png"),
         @("a892e483931309d428b7ba642f9cbc21", "Meadow/Poplar/T_Poplar_02_Cross_A_T.png"),
         @("2a41f516f0718e647a651aea6450e5a0", "Meadow/Poplar/T_Poplar_03_Cross_A_T.png"),
         @("9e9e13d22e5471d4db0a7cbdbc9ffbaa", "Meadow/Poplar/T_Poplar_04_Cross_A_T.png"),
         @("605aa0163216dcf4e86e9d063345af4b", "Meadow/Poplar/T_Poplar_05_Cross_A_T.png"),
         @("3f745f95a001fc54aab1daa84421290b", "Meadow/Poplar/T_Poplar_07_Cross_A_T.png"),
         @("d75a2afefd95f3043a6398c181ceedcc", "Meadow/Poplar/T_Poplar_leaves_BC.tga"),
         @("5bc99059428f3e541a97142fad9594e1", "Meadow/Poplar/T_Poplar_leaves_N.tga"),
         @("f38b02fd951167c459c4d5ca45e69f60", "Meadow/Poplar/T_Poplar_bark_06_BC.tga"),
         @("12b81aa2a42aeca4fa315dd4c73ff7aa", "Meadow/Poplar/T_Poplar_bark_06_N.tga"),
         @("e9b191a368e7339449045e8ad31c5c83", "Meadow/Poplar/T_Poplar_trunk_03_BC.tga"),
         @("33d19f8ba96958f41803c935b95bfc2e", "Meadow/Poplar/T_Poplar_trunk_04_BC.tga"),
         @("8e57d4f7180f9534297aa67d040abc09", "Meadow/Poplar/T_Poplar_trunk_05_BC.tga"),
         @("dde3461f8477eb34ba4ae42022e38d05", "Meadow/Poplar/T_Poplar_trunk_07_BC.tga"),
         @("71b61815de35c0643863ce396beb6339", "Meadow/Willow/grey_willow_01.FBX"),
         @("dc38a750cb6443f44954dadbbcecc97a", "Meadow/Willow/grey_willow_02.FBX"),
         @("a7a1ad4c01b146844badd72af16311f4", "Meadow/Willow/grey_willow_03.FBX"),
         @("ab62159611683b747bdb81618f0d20d0", "Meadow/Willow/grey_willow_04.FBX"),
         @("09433f66e3e024d40aaa1c2e361bb7c5", "Meadow/Willow/T_Grey_willow_BC.tga"),
         @("fdffb75f2c5e9de41b37d64081b73049", "Meadow/Willow/T_Grey_willow_N.tga")) },
    # THE MOUNTAIN FIRS (2026-11-30, agent "firs"): NatureManufacture Mountain Trees, read by the stage builder's
    # conifers-as-models switch (PSX_CONIFER_MODELS, PSXRacingBuilder.Conifers.cs). About 0.31 GB; only the eight
    # fir models, the needle atlas (+ normal) and the three barks the switch uses (each FBX bark material's main texture: 01, 02; 07 = the dead wood of Fir_08).
    # -Only "Mountain Trees" stages just these.
    @{ Pkg = "NatureManufacture\3D ModelsVegetationTrees\Mountain Trees - Dynamic Nature.unitypackage"
       Files = @(
         @("4130f8ed1bba55d41aa2a906be5fac7e", "NMMountain/Trees/Fir_01_Plant.FBX"),
         @("930e3747c79fedb42bfa84b744f57759", "NMMountain/Trees/Fir_02_Small.FBX"),
         @("d33215fc339f51347b539c98045721bd", "NMMountain/Trees/Fir_03_Medium.FBX"),
         @("c06827ac4420a41468dc6c63f6761025", "NMMountain/Trees/Fir_04_Standalone.FBX"),
         @("aaf5f2d06cb9bac408699c18015ee1bd", "NMMountain/Trees/Fir_05_Standalone.FBX"),
         @("00c6102e36e77af478deb3f2d0f3ce85", "NMMountain/Trees/Fir_06_Forest.FBX"),
         @("afc9fb05d8496ad4dbf079e28f3665c5", "NMMountain/Trees/Fir_07_Forest.FBX"),
         @("96695e094911cb84bb200489fc34ca7b", "NMMountain/Trees/Fir_08_Dead.FBX"),
         @("dc4210dc3ffe4194ba341b9e1d7f865f", "NMMountain/Trees/T_Fir_leaves_BC_T.TGA"),
         @("307bf4af402c5674e993cb258ec621e5", "NMMountain/Trees/T_Fir_leaves_N.TGA"),
         @("ab2c32e69a0549e4c90f643594161289", "NMMountain/Trees/T_Fir_bark_01_BC.tga"),
         @("417896788875ec342b0909ce3a419dbf", "NMMountain/Trees/T_Fir_bark_01_N.tga"),
         @("525c7f9f4e075fe4993c176cd10e7a1b", "NMMountain/Trees/T_Fir_bark_02_BC.tga"),
         @("81d2843cc8b002f4e98844afa4ff9d32", "NMMountain/Trees/T_Fir_bark_02_N.tga"),
         @("0322efa54a182de48b69273a9ef35aa8", "NMMountain/Trees/T_Fir_bark_07_BC.tga"),
         @("e8f963163a629b6478acae860d935b87", "NMMountain/Trees/T_Fir_bark_07_N.tga")) },
    # THE PAINTED BEECH LEAVES (2026-12-01, agent "trees1201"): NatureManufacture Forest 2 Environment's autumn and
    # winter beech atlases (4096 PNG, 18 MB each; the same layout and cut as the owned summer sheet, checked), read by the
    # stage builder's PSX_BEECH_PAINTED (PSXRacingBuilder.MeshTrees PaintedBeech). The owned normal map serves them.
    # -Only "Forest 2" stages just these.
    @{ Pkg = "NatureManufacture\3D ModelsVegetation\Forest 2 Environment - Dynamic Nature.unitypackage"
       Files = @(
         @("d7f1aa429fc19e94994fe2509394b4b7", "NMForest/Trees/T_beech_atlas_autumn_BC_M.png"),
         @("8dc2f8ff316f6dd42a0501bd572a552e", "NMForest/Trees/T_beech_atlas_winter_BC_M.png"),
         # the snow floor (PSX_WINTER_GROUND): roots under snow + leaves under snow, colour and normal (2048, 45 MB)
         @("cb46da563a6f2e1438bcb1b91e3fd32d", "NMForest/Ground/T_ground_beech_forest_roots_01_snow_BC_SM.png"),
         @("39c050bcb0f4f72489e9553f2b91c0b9", "NMForest/Ground/T_ground_beech_forest_roots_01_snow_N.png"),
         @("dcf41c7ab0571f243a58579f53938b4b", "NMForest/Ground/T_ground_beech_forest_leaves_01_snow_BC_SM.png"),
         @("0236eb1302b6f4443af8da9f6ac789db", "NMForest/Ground/T_ground_beech_forest_leaves_01_snow_N.png"),
         # (winter 12-03, agent "winter2") the snow weather's floor: the pack's "Snow and Ice" snow, colour and normal
         @("7a93d017a31ec864fb39894393f46f5b", "NMForest/Ground/T_snow_01_BC.png"),
         @("c9823dd1f52f3ad45a38260815b7dcfa", "NMForest/Ground/T_snow_01_N.png"),
         # (snow 12-21, agent "snow") SNOW HD: every snowy ground in the game (Charlotte, the coast, the circuits and
         # every stage) wears the pack's "Snow and Ice" terrain snow at runtime (Scripts/SnowHD.cs, LAB "snowhd").
         # The no-tracks sets the pack's own winter terrain paints with (Terrain_Layer4_Snow / _Snow_Deep, 2 m tile);
         # loaded through Resources, so they sit under a Resources folder. Import capped at 2048 by SnowHDImport.
         @("56f373275d5a6f045bd6eef70349cdc0", "SnowHD/Resources/SnowHD/T_snow_01_noT_BC.png"),
         @("fafac500a8462e244823000b77296166", "SnowHD/Resources/SnowHD/T_snow_01_noT_N.png"),
         @("8bcf24fdcabed4d4e82264e69d4302f8", "SnowHD/Resources/SnowHD/T_snow_02_noT_BC.png"),
         @("5d030ae78ce7c8149a3b1535f8a19e48", "SnowHD/Resources/SnowHD/T_snow_02_noT_N.png")) },
    # THE MOUNTAIN PINES (2026-11-30, agent "firs"): NatureManufacture Mountain Environment, the eastern white pine
    # double of the conifers-as-models switch (PSX_CONIFER_MODELS=pine) and the tall pine snag. Only the forms the
    # switch uses (young 00_B / 00_C, mature 08 / 09, edge 07, dead 10), the needle atlas and their trunks.
    # -Only "Mountain Environment" stages just these.
    @{ Pkg = "NatureManufacture\3D ModelsVegetation\Mountain Environment - Dynamic Nature.unitypackage"
       Files = @(
         # (rocktile-1222, agent "snowcar") the road cuts' rock as a real tile (Scripts/RockTile.cs, LAB "rocktile"), loaded
         # through Resources: layered stone, 4096, seamless both ways, colour and normal
         @("24401c9e0694af34db3ce8eb5798fbfc", "RockTile/Resources/RockTile/T_Flat_rock_01_tiled_BC.tga"),
         @("346e2cc6567437946b16e81fa3e1d1b5", "RockTile/Resources/RockTile/T_Flat_rock_01_tiled_N.tga"),
         @("450ab38d2252c0e429a7c9f3d030acec", "NMMountainEnv/Pines/Forest_pine_tree_00_B.FBX"),
         @("3f1a6b61afc79724aa40e24b77dbba68", "NMMountainEnv/Pines/Forest_pine_tree_00_C.FBX"),
         @("756601d4df4a85d41a84f73ec97b4c0b", "NMMountainEnv/Pines/Forest_pine_07.FBX"),
         @("f84ec59d062785a41aed4786b99b136c", "NMMountainEnv/Pines/Forest_pine_08.FBX"),
         @("01e7c79b87a3db44b9b96e1d18592c2f", "NMMountainEnv/Pines/Forest_pine_09.FBX"),
         @("d96226d155dcd82419c6d102ffc7881e", "NMMountainEnv/Pines/Forest_pine_10_dead.FBX"),
         @("3bbeccae7ada0f2429aae8662a33c04f", "NMMountainEnv/Pines/T_Pine_atlas_01_BC.tga"),
         @("8dccbaa7cd8786c4889a4a6d63d7097e", "NMMountainEnv/Pines/T_Pine_atlas_01_N.tga"),
         @("12981035f3fc40e47b8896aa19f09943", "NMMountainEnv/Pines/T_Pine_trunk_01_BC.tga"),
         @("66f707d25b6ea4544b3076494869fbf8", "NMMountainEnv/Pines/T_Pine_trunk_01_N.tga"),
         @("1433e52cd963dad45a9219f6d34e7eba", "NMMountainEnv/Pines/T_Pine_trunk_07_BC.tga"),
         @("5799a3ca5f91e104ca1d1d1631843d2c", "NMMountainEnv/Pines/T_Pine_trunk_07_N.tga"),
         @("e1254d666c27f1d479edfe39b36697db", "NMMountainEnv/Pines/T_Pine_trunk_08_BC.tga"),
         @("c1b8865a274bdbf46bb698ee78216f3b", "NMMountainEnv/Pines/T_Pine_trunk_08_N.tga"),
         @("4a139d164a1b3c847a609812353413e2", "NMMountainEnv/Pines/T_Pine_trunk_09_BC.tga"),
         @("d52bbf5811c127e4dab8b6a1a371b20d", "NMMountainEnv/Pines/T_Pine_trunk_09_N.tga"),
         @("ddba1b08c457736439b047b61fd2ee94", "NMMountainEnv/Pines/T_Pine_trunk_10_BC.tga"),
         @("15deffbd4c0748f40ba532facd199625", "NMMountainEnv/Pines/T_Pine_trunk_10_N.tga")) },
    # THE BOGUE BANKS DUNES (2026-12-03, agent "beach-dunes"): NatureManufacture Coast & Dunes, read by the stage
    # builder's beach dress (PSX_BEACH_DUNES, PSXRacingBuilder.Beach.cs) on EmeraldIsle / LangstonBridge /
    # AtlanticBeachBridge: five sand grounds (+2 normals), the dune grasses and sea holly, beach rose and sea
    # buckthorn as the dune scrub, the lighter beach pines, the wrack line (seaweed, shells, driftwood). 70 files,
    # about 0.45 GB. -Only "Coast" stages just these.
    @{ Pkg = "NatureManufacture\3D ModelsVegetation\Coast Dunes Environment - Dynamic Nature Beach Sea Islands Dry Desert.unitypackage"
       Files = @(
         @("2b4c4f1c2f9dd5f48b8d10263553be67", "Coast/Bushes/T_beach_rose_BC_O.png"),
         @("e27f2660b4029db4f9fe22f48ee95f90", "Coast/Bushes/T_sea_buckthorn_BC_O.png"),
         @("3e6c7f4bcf0d81040a7210b634a84a87", "Coast/Bushes/beach_rose_01.fbx"),
         @("e9afcc8c1077eea498ccdea5801cb528", "Coast/Bushes/beach_rose_02.fbx"),
         @("0fd7a41435b188d498fe4d04b28f1263", "Coast/Bushes/beach_rose_03.fbx"),
         @("ab9ed7a6ce6f9a648ab74feb5929ca86", "Coast/Bushes/beach_rose_04.fbx"),
         @("50760c8f4fbc1bc4a99904225d6cb9ba", "Coast/Bushes/beach_rose_05.fbx"),
         @("254813dfd3b721e4abcf67609890c198", "Coast/Bushes/sea_buckthorn_01.fbx"),
         @("a304e703ba2c7bc4faae8c23d308d82a", "Coast/Bushes/sea_buckthorn_02.fbx"),
         @("58dae1f629af1e740a7c1d5a3ebe8504", "Coast/Bushes/sea_buckthorn_03.fbx"),
         @("5f6d7cad70834f64282787751acb3b30", "Coast/Bushes/sea_buckthorn_04.fbx"),
         @("419a572137a55ca48a7c595b4289741c", "Coast/Grass/T_beach_grass_01_BC_O.png"),
         @("37416c6bd63541442913599f97fb1ca6", "Coast/Grass/T_beach_grass_02_BC_O.png"),
         @("576f98d12db35db4fbb3adef7c3d903f", "Coast/Grass/T_dune_plants_misc_BC_O.png"),
         @("375efd8454602f34b9fc0614f8bee611", "Coast/Grass/beach_grass_01_1.fbx"),
         @("f55227ebc2d80a040b5b215ffa3a512c", "Coast/Grass/beach_grass_01_2.fbx"),
         @("332a12449dec907498c506f3f8acc59e", "Coast/Grass/beach_grass_01_3.fbx"),
         @("66b12231051724749ab193919dd8cb2a", "Coast/Grass/beach_grass_01_4.fbx"),
         @("5df8c81e02d81664baeb9fe0a540b5d9", "Coast/Grass/beach_grass_02_1.fbx"),
         @("b0842a1c3d7a9f749be34485857c169c", "Coast/Grass/beach_grass_02_2.fbx"),
         @("f78af5449dbe40c428133c647ec34ad7", "Coast/Grass/beach_grass_02_3.fbx"),
         @("8b8d677f789242040a1b608935944630", "Coast/Grass/beach_grass_02_4.fbx"),
         @("b7c0e5f124dc38f40a7a780ecb87dcf9", "Coast/Grass/beach_grass_03_1.fbx"),
         @("9ba252c18d89de3479b9e41aea709e09", "Coast/Grass/beach_grass_03_2.fbx"),
         @("9bc5b56f4184756408cba5a2cf9413f1", "Coast/Grass/beach_grass_03_3.fbx"),
         @("7b4bec846d42d0d4b92485a9990186b4", "Coast/Grass/sea_holly_01.fbx"),
         @("1fa228e0241265f48b884577113c3975", "Coast/Grass/sea_holly_02.fbx"),
         @("e18cfd6c657116c488235d9e29628f5a", "Coast/Grass/sea_holly_03.fbx"),
         @("8dc58dc31e9d40b46a1dba836fcd4282", "Coast/Ground/T_ground_sand_03_BC.png"),
         @("3773e8841969b3e49b5ec8030ac62bec", "Coast/Ground/T_ground_sand_06_BC.png"),
         @("3462e4c933cab4d488afbb5fd84b459c", "Coast/Ground/T_ground_sand_07_BC.png"),
         @("07ca111ef38dde24e827d6eabcc1d80f", "Coast/Ground/T_ground_sand_07_N.png"),
         @("c01e76c3ce9b1d4409e6bd542645eb22", "Coast/Ground/T_ground_sand_14_BC.png"),
         @("1beb80bca778d194480e20f15bd3447b", "Coast/Ground/T_ground_sand_14_N.png"),
         @("8b84fc332ae738d45959072232193492", "Coast/Ground/T_ground_sand_15_BC.png"),
         @("b553433795066294ea39250c72039033", "Coast/Pines/Pine_beach_crooked_01.fbx"),
         @("98f7767947d2d014bb6841761bde2bb7", "Coast/Pines/Pine_beach_crooked_02.fbx"),
         @("fbb2509f06f1677458926cc2f0e843f8", "Coast/Pines/Pine_beach_medium_01.fbx"),
         @("c7cdf56ace891724a9f68c0d455998c1", "Coast/Pines/Pine_beach_medium_02.fbx"),
         @("201d6e69016f3a74487e95b7d658ac71", "Coast/Pines/Pine_beach_medium_03.fbx"),
         @("4b84ad3cc7cc8ba44ac2c2d53fc11c3e", "Coast/Pines/Pine_beach_medium_04.fbx"),
         @("7f99f88fec6ec7d44a7e29701450e473", "Coast/Pines/Pine_beach_short_01.fbx"),
         @("fce514c24d98fc046b26646e5d57224e", "Coast/Pines/Pine_beach_short_02.fbx"),
         @("39ac3d48c20c11f44b612926830bb727", "Coast/Pines/Pine_beach_small_01.fbx"),
         @("7c16a085d9be4f04fbbf50db74857bbc", "Coast/Pines/Pine_beach_small_02.fbx"),
         @("5ef69374362209c418a5137f95f60748", "Coast/Pines/Pine_beach_small_03.fbx"),
         @("8dfb1eeca58d29b40af9315652e354b2", "Coast/Pines/Pine_beach_small_04.fbx"),
         @("b8df0f2cff5791847a28116f75d0fc41", "Coast/Pines/T_Pine_atlas_02_BC.tga"),
         @("f254b0a4d4e6fdc4f8dcac0390738d9c", "Coast/Pines/T_beach_pine_bark_01_BC.png"),
         @("1047cf1f2262646418de7ce5fb386b92", "Coast/Pines/T_beach_pine_bark_02_BC.png"),
         @("5a230b7878fff834ea03782c36ccbb29", "Coast/Pines/T_beach_pine_bark_03_BC.png"),
         @("3d4ccfb6655960c4e8f91e4787497f34", "Coast/Pines/T_beach_pine_bark_04_BC.png"),
         @("f393cd00cd1ad534eae3f8a3b7456241", "Coast/Wrack/T_beach_driftwood_01_BC.png"),
         @("f31f782cc2d38754c9100f4f3c888c5f", "Coast/Wrack/T_details_01_BC_O.png"),
         @("9957227e8b7b9614f8292390d08a91ca", "Coast/Wrack/beach_driftwood_01.fbx"),
         @("3e274f6db49ddf343968aa5558969f38", "Coast/Wrack/beach_driftwood_02.fbx"),
         @("27d8b0310bce9664bab0d9d4c77c6c03", "Coast/Wrack/beach_driftwood_03.fbx"),
         @("bb603b1f66aaa57488337d6ad4a45ede", "Coast/Wrack/beach_driftwood_04.fbx"),
         @("da5e4c0da58665944b8da96f8be2f455", "Coast/Wrack/beach_driftwood_05.fbx"),
         @("7b8d53d87a060d74588a5783993c3011", "Coast/Wrack/beach_driftwood_06.fbx"),
         @("751c29ef2d8f8cf418592c42140681f4", "Coast/Wrack/beach_driftwood_07.fbx"),
         @("be5abdb6d1b253b4dbb2ad50c9f10122", "Coast/Wrack/beach_driftwood_08.fbx"),
         @("7a67227524ba763468e308dcb784afbd", "Coast/Wrack/beach_driftwood_09.fbx"),
         @("c48c60ad326577f469bbd886ccec5611", "Coast/Wrack/seaweed_01_A.fbx"),
         @("0ba0f9b87d1d11446945bfe0a6136816", "Coast/Wrack/seaweed_01_B.fbx"),
         @("d1ae496f9be7d934aa9005e100c3d6fa", "Coast/Wrack/seaweed_01_C.fbx"),
         @("8b5d4c8cd7fbb8c4991d6f6b29b9dd8f", "Coast/Wrack/seaweed_01_D.fbx"),
         @("d87576c1455582540882c757bdb3ff0f", "Coast/Wrack/seaweed_01_E.fbx"),
         @("6243368ea1bccd049af1c368072c439e", "Coast/Wrack/shells_01_A.fbx"),
         @("251209da0792f5040bdeb0dbd0352954", "Coast/Wrack/shells_01_B.fbx")) },
    # Charlotte's willow-oak stand-in and park/yard hero tree (2026-11-11, ctrees)
    @{ Pkg = "Objective Environment\3D ModelsVegetation\Big Oak Tree FREE.unitypackage"
       Files = @(
         @("6366e10f9cacd274ebee65ade5a76def", "OE/Oak/OakBigTree01.fbx"),
         @("e251468106f8d5b409d6ee86caa99cc5", "OE/Oak/barkOak001.png"),
         @("4e42be3377eaccd40abd3f48bd6554a5", "OE/Oak/barkOak001_N.png"),
         @("211ca27924489134f88b69b65575eaaf", "OE/Oak/BranchesOak001.tif"),
         @("bd54ef767ea3f2e44b44c035dc07379d", "OE/Oak/BranchesOak001_N.png"),
         @("1883fac2a09401945b4d1b5f0c903f5e", "OE/Oak/BigOakBillboard01.tif")) },
    # Charlotte's house brick (2026-11-15, the house mix: Editor/PSXRacingBuilder.HouseMix.cs makes the
    # three texture tiers from these at kit-build time). Brick02 = the red brick, Brick01_TileMed = the
    # old brick and the painted brick. Not listed: Brick01_TileDown (does not repeat upward), Brick03
    # and Brick04 (derelict walls).
    @{ Pkg = "Objective Environment\Textures Materials\PBR Bricks Materials.unitypackage"
       Files = @(
         @("1b845707778f2134b893b8f7d3a01ce7", "PBRBricks/Brick02.png"),
         @("4487aeb52b4413140b75e0b2628b2a6c", "PBRBricks/Brick02_N.png"),
         @("41118d5a9061c424caf737f84ac066f0", "PBRBricks/Brick02_AO.png"),
         @("4116efa6f624aa444bbed8ca48174589", "PBRBricks/Brick02_DISP.png"),
         @("0dec8928d4e93f24db1b9924363587b8", "PBRBricks/Brick01_TileMed_D.png"),
         @("61e7f5c6cd688da479b616a37a5e55c2", "PBRBricks/Brick01_TileMed_N.png"),
         @("030b48fe363ef38489277f0288f56661", "PBRBricks/Brick01_TileMed_AO.png"),
         @("98d85bfa85026a9429426a11bb03a5c5", "PBRBricks/Brick01_TileMed_DISP.png")) },
    # The owner's Country House FREE (bldgmtn 12-21): its weathered wood atlas. PSXRacingBuilder.StageTown3
    # (Town3PackGen) cuts the horizontal plank panel (a mountain shop's weathered wall) and the vertical
    # board strip (porch skirting) into Assets/StoreAssets/Gen/LureTown3; without them the drawn set stays.
    @{ Pkg = "Objective Environment\3D ModelsEnvironmentsUrban\ountry House FREE.unitypackage"
       # (the leading comma: a lone pair must stay a list of one pair, or the loop below walks its two strings)
       Files = @(, @("557a9b4b099e55e4c96ca5de52f89a7f", "CountryHouse/OldHouseMapWood01.png")) },
    # The owner's traffic vehicles (2026-11-15, traffic-uaa): both model files, every
    # texture, the pack's prefabs (they hold the wheel positions and the colour variants)
    # and their materials. Editor/TrafficUaaBaker.cs makes the game's traffic shells from
    # them; without them the traffic keeps the models it had.
    @{ Pkg = "Testmobile\3D ModelsVehiclesLand\UAA - City Props - Vehicles.unitypackage"
       Files = @(
         @("e9d96ffec57c82c4face56ee1063eb87", "UAAVehicles/CarPack.FBX"),
         @("0053170aa403f354ba416b1fcf4d77b5", "UAAVehicles/TrafficCars.FBX"),
         @("693b2f57e776c8145acc56229b61cb66", "UAAVehicles/car1.psd"),
         @("5a7b3bda83515984e8dd12c6815f25a9", "UAAVehicles/Car2.PSD"),
         @("585b067114173d647866cc6b7fe8b3a6", "UAAVehicles/CarBus.psd"),
         @("e2ae23e0eb3a12e42a45d9659bc5569c", "UAAVehicles/CarPolice.psd"),
         @("2449818001d639347af4d2c5b988c606", "UAAVehicles/CarRig.psd"),
         @("90831b74bd0c3fa478ed1b631cc023f1", "UAAVehicles/CarSuv.psd"),
         @("83cf6adc426e51d4781bced09b79a82d", "UAAVehicles/CarTaxi.psd"),
         @("5580e8d795e70c34eba7199d97067b25", "UAAVehicles/CarTaxiB.PSD"),
         @("05254825a4eca4f4c9d6fd546229b1d9", "UAAVehicles/carvan.PSD"),
         @("a9a6de314a04125489ad153bcde0e9b0", "UAAVehicles/CarWag.psd"),
         @("0447c62bcaa3c424c8e75653f20bff28", "UAAVehicles/trafficCars.PSD"),
         @("e5f14c992e770bc45b7b2f8f7b56b34f", "UAAVehicles/Materials/car1.mat"),
         @("9cde05260a93ce948b3a6e982e73e766", "UAAVehicles/Materials/Car2.mat"),
         @("d8c85b1030e8b5e42a5b2878d6244694", "UAAVehicles/Materials/CarBus.mat"),
         @("0f3dc394ca2f90d408abe68234041f06", "UAAVehicles/Materials/CarPolice.mat"),
         @("8886b57b4a6fa8b48bd293569ff135e5", "UAAVehicles/Materials/CarRig.mat"),
         @("6ae35ba76ede09f48a61fdaf9d4f7ec4", "UAAVehicles/Materials/CarSuv.mat"),
         @("be2a73450d8cb104b94db16a6050e22f", "UAAVehicles/Materials/CarTaxi.mat"),
         @("a733abcac8bdd5243947296360faa6aa", "UAAVehicles/Materials/CarTaxiB.mat"),
         @("29051f965392f0d479ce3dcd9fcb4a1c", "UAAVehicles/Materials/carvan.mat"),
         @("d9739af41571ffb48814bb8c27be1405", "UAAVehicles/Materials/CarWag.mat"),
         @("6ba4ba49ea201f642b438a2b25b19c42", "UAAVehicles/Materials/trafficCars.mat"),
         @("f042cb04bb98f4649ad4d54da66f8100", "UAAVehicles/Prefabs/Big Rig.prefab"),
         @("0c015dbff2c36e94089df72dedec0b0e", "UAAVehicles/Prefabs/Car1.prefab"),
         @("c636709dfd7fe1f438f063a9d74e44b1", "UAAVehicles/Prefabs/Car2.prefab"),
         @("62b8dae48bd74e44c9d44fbb59e6c12e", "UAAVehicles/Prefabs/City Bus.prefab"),
         @("38578129bfa01a24e8383820c8fb1613", "UAAVehicles/Prefabs/Police Car.prefab"),
         @("49ddca32621bf7d4cb7d2351bdfae676", "UAAVehicles/Prefabs/Suv.prefab"),
         @("870974ec79eb7ea4582831b4a98b968e", "UAAVehicles/Prefabs/Taxi B.prefab"),
         @("905302bafe1c35d41a358c50fbbaf5b5", "UAAVehicles/Prefabs/Taxi.prefab"),
         @("69218bbca8d800c4bb9d56d77816fe24", "UAAVehicles/Prefabs/Van.prefab"),
         @("4af1320c0a6a7c247927f3b1b0e1f0be", "UAAVehicles/Prefabs/Wagon.prefab"),
         @("e74fd2289406d214c9e094e2f913deb9", "UAAVehicles/PrefabsB/Traffic B - BigSedan 1.prefab"),
         @("566938e064390544b84e4d36dc2f8cbd", "UAAVehicles/PrefabsB/Traffic B - BigSedan 2.prefab"),
         @("8eee684eb534b2645b57fd47fff1dbbb", "UAAVehicles/PrefabsB/Traffic B - BigSedan 3.prefab"),
         @("9f23c531fb46abf4aa1af8c61fdfb18c", "UAAVehicles/PrefabsB/Traffic B - BigSedan 4.prefab"),
         @("2e5efb68ad2afcd45ba8f0193e8b58e7", "UAAVehicles/PrefabsB/Traffic B - BigSedan.prefab"),
         @("b197f5263aa27fe488ecd6fa7f97039b", "UAAVehicles/PrefabsB/Traffic B - MidSedan 1.prefab"),
         @("fb51c78cbf83c66479120b593483ae84", "UAAVehicles/PrefabsB/Traffic B - MidSedan 2.prefab"),
         @("382faf0957e39bf41b73549cd6fc2e8e", "UAAVehicles/PrefabsB/Traffic B - MidSedan 3.prefab"),
         @("540a37f296791904c987c7ffb747ae2d", "UAAVehicles/PrefabsB/Traffic B - MidSedan 4.prefab"),
         @("ac9b34f61c042ed45b9d4c7da1e4cd93", "UAAVehicles/PrefabsB/Traffic B - MidSedan.prefab"),
         @("de0664e8af3cc80458f4f1153565b524", "UAAVehicles/PrefabsB/Traffic B - OldSedan 1.prefab"),
         @("266ced9dec048eb4ba79de043b69506d", "UAAVehicles/PrefabsB/Traffic B - OldSedan 3.prefab"),
         @("4f190f3c667e18740967f7785eaabab6", "UAAVehicles/PrefabsB/Traffic B - OldSedan 4.prefab"),
         @("e3aa5097556f0d34f8b9f07a0146fca7", "UAAVehicles/PrefabsB/Traffic B - OldSedan 5.prefab"),
         @("c5df3265d7b55f44bb3bdbf0c942e6ed", "UAAVehicles/PrefabsB/Traffic B - OldSedan 6.prefab"),
         @("4f3b46d22459b2c468546b901f2a489d", "UAAVehicles/PrefabsB/Traffic B - OldSedan.prefab"),
         @("aab64e2bf19a9754dae64a03bf79a424", "UAAVehicles/PrefabsB/Traffic B - OldWagon 1.prefab"),
         @("554fc4683233ce6458730fcb664c091b", "UAAVehicles/PrefabsB/Traffic B - OldWagon 2.prefab"),
         @("bb1b39381246d6540b408974d9159e6a", "UAAVehicles/PrefabsB/Traffic B - OldWagon 3.prefab"),
         @("5eccbabcc6e9a6843bd3bcf7ca85706d", "UAAVehicles/PrefabsB/Traffic B - OldWagon 4.prefab"),
         @("a8d7b2e9fb1e4f943b088dfbc8b9ef6f", "UAAVehicles/PrefabsB/Traffic B - OldWagon 5.prefab"),
         @("2c59bc70b9da308469dadbcdbb1bacc7", "UAAVehicles/PrefabsB/Traffic B - OldWagon.prefab"),
         @("f91336dfcda69084db008c3df49bbcee", "UAAVehicles/PrefabsB/Traffic B - Small_Car.prefab"),
         @("83108cda3d32edb4880d9e49bc847c9e", "UAAVehicles/PrefabsB/Traffic B - Taxi 1.prefab"),
         @("a59a6677665c95e4b941b9c87a1284b0", "UAAVehicles/PrefabsB/Traffic B - Taxi 2.prefab"),
         @("1c1554d784ee185448c6c3699c5248ad", "UAAVehicles/PrefabsB/Traffic B - Taxi 3.prefab"),
         @("7cab82116a8696d4fb48acb33b5782ec", "UAAVehicles/PrefabsB/Traffic B - Taxi 4.prefab"),
         @("876e3e4790d7eba42a6728d777e1a9cf", "UAAVehicles/PrefabsB/Traffic B - Taxi.prefab"),
         @("de98251347cb8a8478def5b3457f2e95", "UAAVehicles/PrefabsB/Traffic B - Truck.prefab"),
         @("3da7295d3f87e2f44ab5868a6b9e3303", "UAAVehicles/PrefabsB/Traffic B - Van.prefab")) }
)

$root = Join-Path $Dest "Assets\StoreAssets"
foreach ($w in $wanted) {
    if ($Only -and $w.Pkg.IndexOf($Only, [System.StringComparison]::OrdinalIgnoreCase) -lt 0) { continue }
    $pkg = Join-Path $cache $w.Pkg
    if (-not (Test-Path $pkg)) { Write-Warning "missing package: $($w.Pkg) (download it in Package Manager > My Assets)"; continue }
    # a list of pairs, even when ONE file is missing (a lone pair would unroll into its two strings)
    $need = New-Object System.Collections.ArrayList
    foreach ($f in $w.Files) { if (-not (Test-Path (Join-Path $root $f[1]))) { [void]$need.Add($f) } }
    if ($need.Count -eq 0) { Write-Host "up to date: $($w.Pkg)"; continue }
    $tmp = Join-Path $env:TEMP ("storeassets_" + [guid]::NewGuid().ToString("N"))
    New-Item -ItemType Directory -Force $tmp | Out-Null
    try {
        $members = @(); foreach ($f in $need) { $members += "$($f[0])/asset"; $members += "$($f[0])/asset.meta" }
        & "$env:SystemRoot\System32\tar.exe" -xzf $pkg -C $tmp @members
        if ($LASTEXITCODE -ne 0) { throw "tar failed on $pkg" }
        foreach ($f in $need) {
            $out = Join-Path $root $f[1]
            New-Item -ItemType Directory -Force (Split-Path -Parent $out) | Out-Null
            Copy-Item (Join-Path $tmp "$($f[0])\asset") $out -Force
            Copy-Item (Join-Path $tmp "$($f[0])\asset.meta") "$out.meta" -Force
            Write-Host "extracted $($f[1])"
        }
    } finally { Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue }
}
