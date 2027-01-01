# Stage the artist's HD car deliveries in the game's names (the HD car tier's
# source folder, PSX_CAR_HD_SRC). One set per GAME LIVERY SHEET:
#   <body>__<sheet>_hd.png          colour, sRGB, alpha = material class (128 matte / 255 reflective)
#   <body>__<sheet>_hd_normal.png   tangent normal, +Y (OpenGL)
#   <body>__<sheet>_hd_orm.png      linear R = AO, G = roughness, B = metallic, A = clear coat (255 when not delivered)
# and one lamp map per body:
#   <body>_lightmask_hd.png         linear R running, G brake, B projector core, A lens scatter
# The lamp map takes the in-game 512 map's corrections (the 11/11 import zeroed
# texels / derived A): wherever the 512 map disagrees with the HD map's 4x4 box,
# that HD block is scaled (or filled) to the 512 value.
# Usage: py -I stage_carhd.py <repo> <cars dir> <stage dir>
import sys, os, json, shutil
import numpy as np
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import recolour   # cars2-1222: further liveries through the paint mask
import stage_carhd_fix as fix   # cars2-1221: the window swatch / alpha class corrections, shared with the 512 sheet

repo, cars, stage = sys.argv[1], sys.argv[2], sys.argv[3]
os.makedirs(stage, exist_ok=True)
MODELS = os.path.join(repo, 'Assets', 'PSXRacing', 'Art', 'Car', 'Models')
LAMPS = os.path.join(repo, 'Assets', 'PSXRacing', 'Resources', 'CarLights')

# 2026-11-11 afternoon: FD Textured_18, Viper v14, CTR blue v06, Yellowbird v02.
# 2026-11-16 (cars-1116): FD Textured_27, NSX v31, Type X v13 and the five new
# shells (S13 Silvia v03, FC v03, Soarer v03, MA70 v03, Camaro v02).
FD = 'FD_HD_v38/'   # cars2-1221: v38, one sheet for the three wings (was FD_Shared_Independent_v01/Textured_27)
VIP = 'Viper_GTS_HD_v19/'   # cars-props-1217: v19 (was HoodSightline_v14); red = stem 'viper', one normal + surface for both
CTRB = 'CTR_Blue_HD_Spoilerless_v11/Maps/'   # cars2-1221: v11 (was v06)
CTRY = 'CTR_Yellowbird_HD_v08/Maps/'   # cars2-1221: v08 (was v02)
EVO = 'EvoVI_HD_Textured_v21/'   # cars-props-1217 r2: v21 (was v17)
EG = 'EG_Independent_Textured_v39/'   # civic147-1228: v39 (every map is v31's, byte for byte)
S2K = 'S2000_HD_v17/'   # cars-props-1217 r2: the AP1 HD v17 (was Independent v12)
M69 = 'Mustang_HD_v09/'   # cars-props-1217 r2: the first HD set of pony_fastback_69
NSX = 'NSX_Yellow_HD_v41/'   # cars2-1221: v41 (was v31)
TYPEX = '_work/TypeX_Glass_Fit/Textured/'   # fastback_96 (12-31 10:20; TypeX_White_HD_v20 before typex154-1231)
# 2026-11-27 (cars-1127): S13 v07, Impreza 22B v12 (first HD set for rally_coupe_98), SN95 v10 (new).
S13 = 'Silvia_S13_HD_v07/'
IMP = 'Impreza_22B_HD_v12/'
SN95 = 'SN95_AtlanticBlue_HD_v26/'   # cars-1206: v26 (was v10)
# 2026-12-06 (cars-1206): the first HD sets of the R34 (v15) and the AE86 (v20).
R34 = 'R34_Bayside_Blue_v15/'
AE86 = 'AE86_HD_v20/Textures/'
# 2026-11-30 (cars-1130): the Accord coupe HD v18, the first HD set for coupe_03 (update in place).
ACC = 'Accord_Coupe_HD_v23/'   # cars-1221: v23 (was v18)
# 2026-12-13 (cars-1213): Supra v47, Charger v06, Prelude v16, Miata NA v15, C5 v07, Hatch 76 v08, R32 v17, 280Z v06.
SUPRA = 'Supra_MKIV_GlossBlack_HD_v49/'   # cars-props-1217 r2: v49 (was v47)
CHG = 'Charger_BurntOrange_HD_v06/'
PRE = 'Prelude_TypeS_v19/'   # cars-1214: v19 (was v16)
MIATA = 'Miata_NA_HD_v15/'
C5 = 'C5_DarkBowlingGreen_HD_v07/'
H76 = 'Hatch_76_HD_v13/'   # cars-props-1217 r2: v13 (was v12)   # cars-1215 round 2: v12 (a mesh-only repair of v11; every map byte-identical)
R32 = 'R32_KH2_HD_v17/Textures/'
Z = 'Fairlady_280Z_HD_v06/Textures/'
KEN = 'Kenmeri_Silver_HD_v07/Textures/'   # cars-1214: v07 (was v04)
# 2026-12-14 (cars-1214): the traffic full-size sedan family, its first HD sets (four keys, one atlas each).
CV = 'Crown_Victoria_Traffic_v11/'
# 2026-12-15 (cars-1215): Integra_HD_v20, the first HD set of liftback_95 (its body maps carry the stem 'coupe').
ITR = 'Integra_HD_v23/'   # cars-props-1217 r2: v23 (was v20)
FC = 'FC_1987_Bronze_HD_v06/'   # cars-1221: v06 (was v03); lamp map + mask at the folder root
SC = 'Soarer_1998_HD_v13/'   # cars2-1222: v13 (was v03)
GTO = 'GTO_HD_v11/'   # cars2-1222: gt_coupe_92, a new shell
R33 = 'R33_HD_v10/'   # gtr_97 (v05 of cars5-1223, v10 of cars6-1224)
S14 = 'S14_HD_v06/'   # coupe_97 (v05 of cars5-1223, v06 of cars6-1224)
ACS = 'Accord_Sedan_Traffic_v11/Maps/'   # cars2-1221: the traffic sedan's first HD set
MA70 = 'MA70_TurboA_HD_v06/'   # cars2-1221: v06 (maps byte-identical to v05's); lamp map + mask at the folder root
CAM = 'Camaro67_SS350_HD_v04/'   # cars-props-1217 r2: v04 (the v02 folder is gone)
# body, game sheet, delivery stem, surface kind ('orm' RGB AO/rough/metal, 'ormA' RGBA AO/rough/metal/coat,
# 'surface' RGBA coat/rough/metal/AO, 'ctr' RGB AO/rough/metal)
SETS = [
    ('rx7_fd_93', 'fd_shared_512x256', FD + 'RX7_FD', 'orm'),
    ('rx7_fd_99', 'fd_shared_512x256', FD + 'RX7_FD', 'orm'),
    ('rx7_fd_nowing', 'fd_shared_512x256', FD + 'RX7_FD', 'orm'),
    ('viper_gts', 'coupe_96_blue_white_512x256', VIP + 'viper_blue_white', 'surface@' + VIP + 'viper_overhaul1_hd_surface.png'),
    ('viper_gts', 'coupe_96_red_512x256', VIP + 'viper', 'surface'),
    ('flatsix_coupe', 'flatsix_coupe_blue_512x256', CTRB + 'ctr_blue', 'ctr'),
    ('flatsix_coupe_87', 'flatsix_coupe_87_yellow_512x256', CTRY + 'ctr_yellowbird', 'ctr'),
    ('rally_sedan_99', 'rally_sedan_99_blue_512x256', EVO + 'evo_vi', 'surface'),
    ('civic_eg', 'hatch_93_red_512x256', EG + 'eg_red', 'surface'),
    ('roadster_99', 'roadster_99_red_512x256', S2K + 'S2000_AP1', 'orm'),
    ('pony_fastback_69', 'pony_fastback_69_blue_512x256', M69 + 'Mustang69', 'orm'),
    ('midship_coupe', 'midship_coupe_yellow_512x256', NSX + 'nsx_yellow', 'orm'),
    ('fastback_96', 'fastback_96_white_512x256', TYPEX + 'TypeX_White', 'orm'),
    ('coupe_88', 'coupe_88_green_512x256', S13 + 'Silvia_S13', 'ormA'),
    ('rotary_coupe_87', 'rotary_coupe_87_bronze_512x256', FC + 'FC_1987_Bronze', 'ormA'),
    ('lux_coupe_97', 'lux_coupe_97_garnet_512x256', SC + 'Soarer_Garnet', 'ormA'),
    ('gt_liftback_88', 'gt_liftback_88_black_512x256', MA70 + 'MA70_Black', 'ormA'),
    ('pony_coupe_67', 'pony_coupe_67_blue_512x256', CAM + 'Camaro67', 'orm'),
    ('rally_coupe_98', 'rally_coupe_98_blue_512x256', IMP + 'impreza_22b_blue', 'surface'),
    ('pony_coupe_96', 'pony_coupe_96_blue_512x256', SN95 + 'SN95_AtlanticBlue', 'orm'),
    ('coupe_03', 'coupe_03_512x256', ACC + 'Accord_Nighthawk', 'surface'),
    ('gtr_99', 'gtr_99_512x256', R34 + 'R34', 'orm'),
    ('hatch_83_popup', 'hatch_83_white_black_512x256', AE86 + 'ae86_white_black', 'surface'),
    # 2026-12-13 (cars-1213): the first HD sets of eight shells. `kind@file`: the packed map under its own name.
    ('gt_liftback_97', 'gt_liftback_97_512x256', SUPRA + 'Supra_GlossBlack', 'orm@' + SUPRA + 'Supra_GlossBlack_ORM.png'),
    ('charger_70', 'charger_70_512x256', CHG + 'Charger_BurntOrange', 'orm'),
    ('coupe_99', 'coupe_512x256', PRE + 'coupe', 'orm@' + PRE + 'coupe_orm_hd.png'),
    ('roadster_na_popup', 'roadster_na_red_512x256', MIATA + 'Miata_NA_Red', 'orm'),
    ('fixed_roof_99', 'fixed_roof_99_green_512x256', C5 + 'C5', 'surface'),
    ('hatch_76', 'hatch_76_512x256', H76 + 'Hatch76', 'orm'),
    ('gtr_89', 'gtr_89_512x256', R32 + 'R32_KH2', 'surface@' + R32 + 'R32_KH2_surface_hd.png'),
    ('longnose_71', 'longnose_71_brown_512x256', Z + 'Fairlady_301', 'surface'),
    ('gt_hardtop_73', 'gt_hardtop_73_silver_512x256', KEN + 'Kenmeri', 'surface'),
    ('liftback_95', 'liftback_95_512x256', ITR + 'coupe', 'orm@' + ITR + 'coupe_orm_hd.png'),
    ('crown_victoria', 'fullsize_01_512x256', CV + 'CV_Civilian', 'orm'),
    ('fullsize_taxi', 'fullsize_taxi_512x256', CV + 'CV_Taxi', 'orm'),
    ('fullsize_police', 'fullsize_police_512x256', CV + 'CV_Police', 'orm'),
    ('fullsize_trooper', 'fullsize_trooper_512x256', CV + 'CV_Trooper', 'orm'),
    ('sedan_98', 'sedan_98_512x256', ACS + 'Accord_Sedan', 'surface'),   # cars2-1221
    ('gt_coupe_92', 'gt_coupe_92_red_512x256', GTO + 'GTO_Red', 'ormA'),   # cars2-1222
    ('gtr_97', 'gtr_97_silver_512x256', R33 + 'R33_Silver', 'ormA'),   # cars5-1223
    ('coupe_97', 'coupe_97_red_512x256', S14 + 'S14', 'ormA'),   # cars5-1223
]
LAMPMAPS = {
    'rx7_fd_93': FD + 'RX7_FD_lightmask_hd.png', 'rx7_fd_99': FD + 'RX7_FD_lightmask_hd.png', 'rx7_fd_nowing': FD + 'RX7_FD_lightmask_hd.png',
    'viper_gts': VIP + 'viper_lightmask_hd.png',
    'flatsix_coupe': CTRB + 'ctr_blue_lightmask_hd.png',
    'flatsix_coupe_87': CTRY + 'ctr_yellowbird_lightmask_hd.png',
    'rally_sedan_99': EVO + 'evo_vi_lightmask_hd.png',
    'civic_eg': EG + 'Civic_LightMask_RGB.png',
    'roadster_99': S2K + 'S2000_AP1_lightmask_hd.png',
    'pony_fastback_69': M69 + 'Mustang69_lightmask_hd.png',
    'midship_coupe': NSX + 'NSX_lightmask_hd.png',
    'fastback_96': TYPEX + 'TypeX_lightmask_hd.png',
    'coupe_88': S13 + 'Lighting/Silvia_S13_LightMask_RGBA.png',
    'rotary_coupe_87': FC + 'FC_lightmask_hd.png',
    'lux_coupe_97': SC + 'Lighting/Soarer_LightMask_RGB.png',
    'gt_liftback_88': MA70 + 'MA70_lightmask_hd.png',
    'pony_coupe_67': CAM + 'Camaro67_lightmask_hd.png',
    'rally_coupe_98': IMP + 'Lighting/Impreza_LightMask_RGB.png',
    'pony_coupe_96': SN95 + 'Game/HD/pony_coupe_96_lightmask_hd.png',
    'coupe_03': ACC + 'Accord_LightMask_RGB.png',
    'gtr_99': R34 + 'R34_lightmask_hd.png',
    'hatch_83_popup': AE86 + 'AE86_LightMask_RGBA_hd.png',
    'gt_liftback_97': SUPRA + 'Supra_GlossBlack_LightMask_RGB.png',
    'charger_70': CHG + 'Charger_BurntOrange_lightmask_hd.png',
    'coupe_99': PRE + 'coupe_lightmask_hd.png',
    'roadster_na_popup': MIATA + 'Miata_NA_lightmask_hd.png',
    'fixed_roof_99': C5 + 'C5_lightmask_hd.png',
    'hatch_76': H76 + 'Hatch76_LightMask.png',
    'gtr_89': R32 + 'R32_KH2_lightmask_hd.png',
    'longnose_71': Z + 'Fairlady_LightMask_RGB.png',
    'gt_hardtop_73': KEN + 'Kenmeri_lightmask_hd.png',
    'liftback_95': ITR + 'coupe_lightmask_hd.png',
    'crown_victoria': CV + 'CV_Civilian_lightmask_hd.png',
    'fullsize_taxi': CV + 'CV_Taxi_lightmask_hd.png',
    'fullsize_police': CV + 'CV_Police_lightmask_hd.png',
    'fullsize_trooper': CV + 'CV_Trooper_lightmask_hd.png',
    'sedan_98': ACS + 'Accord_lightmask_hd.png',
    'gt_coupe_92': GTO + 'GTO_lightmask_hd.png',
    'gtr_97': R33 + 'R33_lightmask_hd.png',
    'coupe_97': S14 + 'S14_lightmask_hd.png',
}
# cars-1206: the delivered material masks (RGBA glass / bright metal / bare trim / paint, in the sheet's layout),
# staged as <body>_matmask_hd.png for CarMatMaskBaker (a delivered mask is trusted).
MATMASKS = {
    'civic_eg': EG + 'civic_eg_matmask_hd.png',
    'pony_coupe_96': SN95 + 'Game/HD/pony_coupe_96_matmask_hd.png',
    'gtr_99': R34 + 'R34_matmask_hd.png',
    'hatch_83_popup': AE86 + 'ae86_matmask_hd.png',
    'gt_liftback_97': SUPRA + 'Supra_GlossBlack_matmask_hd.png',
    'charger_70': CHG + 'Charger_BurntOrange_matmask_hd.png',
    'coupe_99': PRE + 'coupe_matmask_hd.png',
    'roadster_na_popup': MIATA + 'Miata_NA_matmask_hd.png',
    'fixed_roof_99': C5 + 'C5_matmask_hd.png',
    'hatch_76': H76 + 'Hatch76_matmask_hd.png',
    'rally_sedan_99': EVO + 'evo_vi_matmask_hd.png',
    'roadster_99': S2K + 'S2000_AP1_matmask_hd.png',
    'pony_fastback_69': M69 + 'Mustang69_matmask_hd.png',
    'pony_coupe_67': CAM + 'Camaro67_matmask_hd.png',
    'gtr_89': R32 + 'R32_KH2_matmask_hd.png',
    'longnose_71': Z + 'Fairlady_matmask_hd.png',
    'gt_hardtop_73': KEN + 'Kenmeri_matmask_hd.png',
    'liftback_95': ITR + 'coupe_matmask_hd.png',
    'viper_gts': VIP + 'viper_matmask_hd.png',
    'crown_victoria': CV + 'CV_Civilian_matmask_hd.png',
    'fullsize_taxi': CV + 'CV_Taxi_matmask_hd.png',
    'fullsize_police': CV + 'CV_Police_matmask_hd.png',
    'fullsize_trooper': CV + 'CV_Trooper_matmask_hd.png',
    # cars-1221: the three deliveries bring their own masks (gt_liftback_88's first: its fallback was untrusted)
    'coupe_03': ACC + 'Accord_matmask_hd.png',
    'rotary_coupe_87': FC + 'FC_matmask_hd.png',
    'gt_liftback_88': MA70 + 'MA70_matmask_hd.png',
    # cars2-1221: the evening batch brings its own masks too
    'lux_coupe_97': SC + 'Lighting/Soarer_matmask_hd.png',
    'sedan_98': ACS + 'Accord_matmask_hd.png',
    'gt_coupe_92': GTO + 'GTO_matmask_hd.png',
    'gtr_97': R33 + 'R33_matmask_hd.png',
    'coupe_97': S14 + 'S14_matmask_hd.png',
    'fastback_96': TYPEX + 'TypeX_matmask_hd.png',
    'midship_coupe': NSX + 'NSX_matmask_hd.png',
    'flatsix_coupe': CTRB + 'ctr_blue_matmask_hd.png',
    'flatsix_coupe_87': CTRY + 'ctr_yellowbird_matmask_hd.png',
    'rx7_fd_93': FD + 'RX7_FD_matmask_hd.png', 'rx7_fd_99': FD + 'RX7_FD_matmask_hd.png', 'rx7_fd_nowing': FD + 'RX7_FD_matmask_hd.png',
}
# cars2-1222: a shell's further liveries, made from its delivered one through its paint mask (recolour.py): the same
# normal and surface maps, another colour map.
for _b, (_sheet, _mask, _cols) in recolour.LIVERIES.items():
    _t = next(t for t in SETS if t[0] == _b and t[1] == _sheet)
    SETS += [(_b, s, _t[2], _t[3]) for s in _cols]
# STAGE_ONLY=body,body stages only those bodies (the older deliveries need not still be on disk).
_only = [b for b in os.environ.get('STAGE_ONLY', '').split(',') if b]
if _only:
    SETS = [t for t in SETS if t[0] in _only]
    LAMPMAPS = {k: v for k, v in LAMPMAPS.items() if k in _only}
    MATMASKS = {k: v for k, v in MATMASKS.items() if k in _only}

# cars-props-1217: a livery delivered as a colour map only shares the body's one normal map.
SHARED_NORMAL = {'viper_gts': VIP + 'viper_overhaul1_hd_normal.png'}

def load(p, mode=None):
    im = Image.open(p)
    if mode: im = im.convert(mode)
    return np.asarray(im)

def box4(a):
    h, w = a.shape[0] // 4, a.shape[1] // 4
    return a.reshape(h, 4, w, 4, *a.shape[2:]).astype(np.float64).mean(axis=(1, 3))

def save(arr, path, mode):
    Image.fromarray(arr.astype(np.uint8), mode).save(path, optimize=False, compress_level=6)

report = {'sets': [], 'lamps': []}
for body, sheet, stem, kind in SETS:
    key = body + '__' + sheet
    src = os.path.join(cars, stem)
    col = fix.colour(body, load(src + '_overhaul1_hd.png', 'RGBA'), cars)
    livery = recolour.LIVERIES.get(body, (None, None, {}))
    if sheet in livery[2]: col = recolour.paint(col, load(os.path.join(cars, livery[1]), 'RGBA'), livery[2][sheet])
    game = load(os.path.join(MODELS, body, 'textures', sheet + '.png'), 'RGBA').astype(np.float64)
    d = np.abs(box4(col)[..., :3] - game[..., :3])
    if fix.touched(body) or sheet in livery[2]: save(col, os.path.join(stage, key + '_hd.png'), 'RGBA')
    else: shutil.copyfile(src + '_overhaul1_hd.png', os.path.join(stage, key + '_hd.png'))
    nrm = src + '_overhaul1_hd_normal.png'
    if not os.path.exists(nrm) and body in SHARED_NORMAL: nrm = os.path.join(cars, SHARED_NORMAL[body])   # cars-props-1217
    if body in fix.SWATCH or body in fix.STUB: save(fix.normal(body, load(nrm, 'RGB')), os.path.join(stage, key + '_hd_normal.png'), 'RGB')
    else: shutil.copyfile(nrm, os.path.join(stage, key + '_hd_normal.png'))
    H, W = col.shape[:2]
    packed = None
    if '@' in kind: kind, packed = kind.split('@', 1); packed = os.path.join(cars, packed)   # cars-1213
    if kind == 'surface':
        s = load(packed or src + '_overhaul1_hd_surface.png', 'RGBA')
        orm = np.stack([s[..., 3], s[..., 1], s[..., 2], s[..., 0]], -1)
    elif kind == 'ormA':
        orm = load(src + '_overhaul1_hd_orm.png', 'RGBA')
    else:
        s = load(packed or src + ('_overhaul1_hd_orm.png' if kind == 'orm' else '_overhaul1_hd_surface.png'), 'RGB')
        orm = np.concatenate([s, np.full((H, W, 1), 255, np.uint8)], -1)
    orm = fix.orm(body, orm)
    save(orm, os.path.join(stage, key + '_hd_orm.png'), 'RGBA')
    # paint stats: strongly coloured, reflective-class texels
    c = col[..., :3].astype(np.float64) / 255
    hi, lo = c.max(-1), c.min(-1)
    paint = ((hi - lo) / np.maximum(hi, 0.08) > 0.45) & (hi > 0.25) & (col[..., 3] > 200)
    st = {k: float(np.median(orm[..., i][paint])) / 255 for i, k in enumerate(['ao', 'rough', 'metal', 'coat'])} if paint.any() else {}
    report['sets'].append({'key': key, 'src': stem, 'size': [W, H], 'game_vs_box4_mean': float(d.mean()), 'game_vs_box4_max': float(d.max()),
                           'paint_share': float(paint.mean()), 'paint_median': st,
                           'alpha_values': sorted({int(v) for v in np.unique(col[..., 3])})[:8]})

for body, rel in LAMPMAPS.items():
    hd = load(os.path.join(cars, rel), 'RGBA').astype(np.float64)
    if Image.open(os.path.join(cars, rel)).mode in ('RGB', 'L'):
        hd[..., 3] = 0
    game = load(os.path.join(LAMPS, body + '_lightmask.png'), 'RGBA').astype(np.float64)
    b = box4(hd)
    fixed = hd.copy()
    changed = 0
    for ch in range(4):
        diff = np.abs(b[..., ch] - game[..., ch]) > 2.5
        ys, xs = np.nonzero(diff)
        for y, x in zip(ys, xs):
            blk = fixed[y * 4:y * 4 + 4, x * 4:x * 4 + 4, ch]
            g = game[y, x, ch]
            if g <= 0.5: blk[:] = 0
            elif ch == 3 and b[y, x, 2] > 0.5: blk[:] = fixed[y * 4:y * 4 + 4, x * 4:x * 4 + 4, 2] * (g / b[y, x, 2])
            elif b[y, x, ch] > 0.5: blk[:] = blk * (g / b[y, x, ch])
            else: blk[:] = g
            changed += 1
    fixed = np.clip(np.round(fixed), 0, 255)
    after = np.abs(box4(fixed) - game).max()
    save(fixed, os.path.join(stage, body + '_lightmask_hd.png'), 'RGBA')
    report['lamps'].append({'body': body, 'src': rel, 'size': list(hd.shape[1::-1]), 'blocks_fixed': changed, 'max_diff_after_vs_512': float(after)})

report['matmasks'] = []
for body, rel in MATMASKS.items():
    m = Image.open(os.path.join(cars, rel))
    if body in fix.SWATCH or body in fix.STUB or body in fix.REPAINT: save(fix.matmask(body, load(os.path.join(cars, rel), 'RGBA'), cars), os.path.join(stage, body + '_matmask_hd.png'), 'RGBA')
    else: shutil.copyfile(os.path.join(cars, rel), os.path.join(stage, body + '_matmask_hd.png'))
    report['matmasks'].append({'body': body, 'src': rel, 'size': list(m.size), 'mode': m.mode})

json.dump(report, open(os.path.join(stage, 'stage_manifest.json'), 'w'), indent=1)
print(json.dumps(report, indent=1))
