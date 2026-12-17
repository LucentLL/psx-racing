"""New sign words for the pizzeria pack facades (BRANDS-1217). Edit the words here
and run repaint_signs.py again. Plain generic trade words until the owner picks
his own; no names, no addresses, phone numbers only as 704 555-01xx.

rect  = the sign area in texture pixels (x0, y0, x1, y1), cleared of old lettering
        ('solid': [r,g,b] paints a fresh panel instead, for posters and decals)
lines = new words: box (x0, y0, x1, y1) the letters fill, f a Windows font file,
        c colour, optional stroke / shadow / vertical / align.
"""

PACK_COMMIT = '8320a502'  # the untouched pack pictures, read back from git

NAVY = (36, 40, 110)
WHITE = (236, 236, 228)
CREAM = (232, 226, 200)
RED = (178, 34, 38)
YEL = (238, 200, 60)
GOLD = (214, 170, 70)
BLUE = (30, 70, 150)
GREEN = (24, 110, 70)
BLACK = (28, 28, 30)


def L(box, t, f, c, **k):
    d = dict(box=box, t=t, f=f, c=c)
    d.update(k)
    return d


FACADES = {
    # FA-01 = the SLICE HOUSE front (every Slice House in Charlotte + the Pizzeria scene)
    'building_01.png': [
        dict(rect=(0, 551, 357, 632), lines=[
            L((14, 572, 343, 610), 'NAIL SALON', 'FRAHV.TTF', NAVY),
            L((40, 615, 318, 627), 'MANICURE  -  PEDICURE  -  WAXING', 'arialbd.ttf', NAVY)]),
        dict(rect=(364, 526, 696, 606), lines=[
            L((382, 541, 678, 596), 'SLICE HOUSE', 'COOPBL.TTF', CREAM, shadow=(10, 50, 35))]),
        dict(rect=(364, 607, 696, 632), lines=[
            L((380, 612, 680, 628), 'PIZZA  *  SUBS  *  CALZONES  *  SALADS', 'arialbd.ttf', WHITE)]),
    ],
    # FA-02
    'building_05.png': [
        dict(rect=(4, 644, 285, 695), lines=[
            L((14, 648, 275, 668), 'DISCOUNT', 'ariblk.ttf', NAVY),
            L((14, 672, 275, 692), 'VARIETY STORE', 'ariblk.ttf', NAVY)]),
        dict(rect=(381, 656, 832, 697), lines=[
            L((392, 659, 822, 694), 'HARDWARE', 'impact.ttf', BLUE)]),
        dict(rect=(381, 699, 832, 722), bg=(40, 62, 140), thr=60, lines=[
            L((392, 703, 822, 718), 'HOUSEWARES  -  PAINT  -  PLUMBING  -  ELECTRICAL', 'arialbd.ttf', YEL)]),
        # a memorial mural of real people: a painted plywood panel instead
        dict(rect=(420, 738, 642, 892), solid=(96, 102, 94), lines=[
            L((450, 800, 612, 830), 'POST NO BILLS', 'STENCIL.TTF', (40, 42, 40), wear=0.5)]),
    ],
    # FA-03
    'building_08.png': [
        dict(rect=(0, 851, 484, 912), lines=[
            L((20, 855, 464, 884), 'CHINESE FOOD', 'ROCKEB.TTF', RED),
            L((60, 888, 424, 908), 'TAKE OUT  -  EAT IN  -  FAST DELIVERY', 'arialbd.ttf', BLUE)]),
    ],
    # FA-04 (had a real money-transfer logo)
    'building_15.png': [
        dict(rect=(8, 589, 265, 661), lines=[
            L((16, 593, 257, 620), 'CHECKS CASHED', 'impact.ttf', RED),
            L((16, 626, 257, 654), 'MONEY ORDERS', 'BRLNSB.TTF', BLACK)]),
        dict(rect=(266, 599, 430, 705), lines=[
            L((276, 612, 420, 650), 'HAIR', 'BERNHC.TTF', RED),
            L((276, 658, 420, 690), 'BRAIDING', 'BERNHC.TTF', BLACK)]),
        dict(rect=(437, 617, 832, 694), lines=[
            L((460, 623, 810, 655), 'FISH MARKET', 'ROCKEB.TTF', (244, 214, 80)),
            L((460, 663, 810, 686), 'FRESH SEAFOOD DAILY', 'arialbd.ttf', WHITE)]),
        dict(rect=(641, 786, 688, 828), solid=(225, 222, 210), lines=[
            L((644, 798, 685, 816), 'OPEN', 'impact.ttf', RED)]),
    ],
    # FA-05
    'building_16.png': [
        dict(rect=(0, 831, 325, 898), lines=[
            L((16, 838, 309, 875), 'HAIR SALON', 'BRITANIC.TTF', WHITE),
            L((30, 881, 295, 894), 'WALK-INS WELCOME', 'arialbd.ttf', WHITE)]),
        dict(rect=(551, 823, 832, 885), lines=[
            L((566, 830, 820, 864), 'LAUNDRY', 'timesbd.ttf', WHITE),
            L((580, 868, 806, 881), 'WASH  -  DRY  -  FOLD', 'arialbd.ttf', WHITE)]),
    ],
    # FA-06
    'building_17.png': [
        dict(rect=(61, 649, 490, 700), lines=[
            L((80, 655, 470, 695), 'Wings & Subs', 'BRUSHSCI.TTF', (30, 110, 90), h=1.0)]),
        dict(rect=(61, 701, 490, 720), lines=[
            L((80, 704, 470, 717), 'WINGS  -  SUBS  -  SALADS  -  PLATTERS', 'arialbd.ttf', WHITE)]),
        dict(rect=(363, 368, 411, 604), lines=[
            L((363, 380, 411, 592), 'WINGS', 'arialbd.ttf', (30, 120, 100), vertical=True)]),
        dict(rect=(498, 649, 832, 711), lines=[
            L((520, 652, 810, 672), 'CORNER DELI', 'arialbd.ttf', BLUE),
            L((520, 675, 810, 708), 'GROCERY', 'ROCKEB.TTF', RED)]),
        dict(rect=(498, 712, 832, 738), lines=[
            L((512, 717, 818, 733), 'COLD DRINKS  -  SANDWICHES  -  COFFEE', 'arialbd.ttf', BLUE)]),
    ],
    # FA-07 (NC sells liquor only in state stores: beer and wine)
    'building_18.png': [
        dict(rect=(0, 592, 418, 695), lines=[
            L((24, 612, 394, 655), 'Fish Market', 'COOPBL.TTF', WHITE),
            L((60, 665, 358, 686), 'FRESH FISH DAILY', 'arialbd.ttf', WHITE)]),
        dict(rect=(438, 546, 832, 632), lines=[
            L((455, 556, 815, 600), 'BEER & WINE', 'ROCKEB.TTF', (196, 140, 50), shadow=(90, 60, 30)),
            L((470, 608, 800, 625), 'COLD BEER  -  WINE  -  ICE', 'arialbd.ttf', RED)]),
        dict(rect=(757, 342, 796, 528), lines=[
            L((757, 355, 796, 515), 'BEER', 'arialbd.ttf', RED, vertical=True)]),
        dict(rect=(600, 726, 785, 800), solid=(40, 62, 120), lines=[
            L((612, 745, 773, 780), 'WEEKLY SPECIALS', 'impact.ttf', WHITE)]),
        dict(rect=(199, 697, 256, 720), solid=(36, 70, 140), lines=[
            L((202, 702, 253, 715), 'FOR RENT', 'arialbd.ttf', WHITE)]),
    ],
    # PS-01
    'building_02.png': [
        dict(rect=(66, 44, 737, 325), lines=[
            L((110, 52, 693, 92), 'FAMILY MEDICAL', 'BOD_B.TTF', CREAM),
            L((200, 100, 603, 138), 'CENTER', 'BOD_B.TTF', CREAM),
            L((90, 172, 390, 194), 'GENERAL PRACTICE', 'georgiab.ttf', GOLD, align='l'),
            L((90, 202, 390, 224), 'PEDIATRICS', 'georgiab.ttf', GOLD, align='l'),
            L((90, 232, 390, 254), 'PHYSICAL THERAPY', 'georgiab.ttf', GOLD, align='l'),
            L((420, 172, 720, 194), 'WALK-INS WELCOME', 'georgiab.ttf', GOLD, align='l'),
            L((420, 202, 720, 224), 'X-RAY & LAB', 'georgiab.ttf', GOLD, align='l'),
            L((420, 232, 720, 254), 'OPEN SATURDAYS', 'georgiab.ttf', GOLD, align='l'),
            L((250, 282, 553, 308), 'MEDICAL OFFICE', 'georgiab.ttf', CREAM)]),
        dict(rect=(201, 646, 465, 697), solid=(228, 228, 222), lines=[
            L((215, 652, 451, 692), 'FOR LEASE', 'impact.ttf', RED)]),
        dict(rect=(201, 698, 465, 788), solid=(190, 36, 40), lines=[
            L((215, 708, 451, 732), 'RETAIL / OFFICE SPACE', 'arialbd.ttf', WHITE),
            L((215, 745, 451, 775), '704 555-0142', 'impact.ttf', WHITE)]),
    ],
    # PS-02
    'building_04.png': [
        dict(rect=(0, 614, 426, 700), lines=[
            L((20, 628, 406, 668), 'CHINESE KITCHEN', 'BOD_B.TTF', (214, 180, 70)),
            L((60, 676, 366, 692), 'EAT IN  -  TAKE OUT', 'arialbd.ttf', CREAM)]),
        dict(rect=(431, 613, 832, 700), lines=[
            L((450, 638, 812, 688), 'OPTICIAN', 'FRAHV.TTF', WHITE)]),
        dict(rect=(431, 704, 832, 725), bg=(226, 224, 218), thr=60, lines=[
            L((445, 707, 818, 722), 'EYE EXAMS  -  GLASSES  -  CONTACT LENSES', 'arialbd.ttf', RED)]),
    ],
    # PS-03
    'building_06.png': [
        dict(rect=(0, 627, 418, 704), lines=[
            L((24, 642, 394, 694), 'PHARMACY', 'ROCKEB.TTF', WHITE)]),
        dict(rect=(0, 705, 418, 723), lines=[
            L((20, 708, 398, 720), 'PRESCRIPTIONS  -  VITAMINS  -  CARDS & GIFTS', 'arialbd.ttf', WHITE)]),
        dict(rect=(421, 640, 832, 731), lines=[
            L((440, 655, 812, 700), 'LAUNDROMAT', 'FRADMCN.TTF', WHITE),
            L((470, 710, 782, 724), 'SELF SERVICE  &  DROP OFF', 'arialbd.ttf', WHITE)]),
    ],
    # PS-04
    'building_07.png': [
        dict(rect=(0, 626, 416, 731), bg=(232, 232, 230), thr=16, lines=[
            L((20, 636, 396, 672), 'DISCOUNT', 'ariblk.ttf', BLUE),
            L((20, 680, 396, 724), 'DRUGS', 'ariblk.ttf', RED)]),
        dict(rect=(426, 632, 597, 731), lines=[
            L((436, 648, 587, 690), 'NAIL', 'GILSANUB.TTF', RED),
            L((436, 698, 587, 722), 'SALON', 'GILSANUB.TTF', BLACK)]),
        dict(rect=(602, 642, 832, 711), lines=[
            L((612, 656, 822, 700), 'BURGERS', 'COOPBL.TTF', RED)]),
        dict(rect=(662, 609, 768, 689), bg=(236, 190, 60), thr=60, ellipse=True),
        dict(rect=(602, 712, 832, 732), lines=[
            L((610, 715, 824, 729), 'FRIES  -  SHAKES  -  HOT DOGS', 'arialbd.ttf', WHITE)]),
    ],
    # PS-05
    'building_09.png': [
        dict(rect=(0, 736, 460, 808), lines=[
            L((20, 740, 440, 776), 'FAMILY RESTAURANT', 'timesbd.ttf', WHITE),
            L((40, 782, 420, 802), 'BREAKFAST  -  LUNCH  -  DINNER', 'arialbd.ttf', WHITE)]),
        dict(rect=(463, 740, 832, 791), lines=[
            L((480, 752, 815, 788), 'BARBER SHOP', 'GILSANUB.TTF', (20, 60, 120))]),
        dict(rect=(463, 792, 832, 808), lines=[
            L((480, 794, 815, 806), 'HAIRCUTS  -  SHAVES  -  WALK-INS', 'arialbd.ttf', WHITE)]),
    ],
    # PS-06 (had a real charity with phone and web address)
    'building_10.png': [
        dict(rect=(0, 636, 368, 710), lines=[
            L((20, 648, 348, 690), 'REAL ESTATE', 'georgiab.ttf', WHITE)]),
        dict(rect=(0, 711, 368, 735), lines=[
            L((16, 715, 352, 730), 'RENTALS  -  SALES  -  MORTGAGES', 'arialbd.ttf', WHITE)]),
        dict(rect=(371, 633, 832, 735), lines=[
            L((390, 644, 812, 698), 'TAX SERVICE', 'FRAHV.TTF', WHITE),
            L((390, 713, 812, 731), 'TAX RETURNS  -  NOTARY  -  INSURANCE', 'arialbd.ttf', WHITE)]),
    ],
    # PS-07
    'building_12.png': [
        dict(rect=(0, 626, 425, 703), lines=[
            L((20, 630, 405, 698), 'VIDEO', 'GILSANUB.TTF', RED)]),
        dict(rect=(0, 704, 425, 731), lines=[
            L((16, 708, 409, 727), 'RENTALS  -  NEW RELEASES  -  GAMES', 'arialbd.ttf', BLUE)]),
        dict(rect=(429, 640, 832, 733), lines=[
            L((450, 650, 812, 690), 'Coffee Shop', 'SCRIPTBL.TTF', WHITE, h=1.0),
            L((470, 700, 792, 726), 'BREAKFAST ALL DAY', 'BRLNSB.TTF', WHITE)]),
        dict(rect=(429, 734, 832, 757), lines=[
            L((450, 738, 812, 753), 'COFFEE  -  EGGS  -  GRITS  -  BISCUITS', 'arialbd.ttf', WHITE)]),
    ],
    # PS-08
    'building_13.png': [
        dict(rect=(0, 324, 349, 386), lines=[
            L((12, 328, 337, 348), 'BARGAINS  *  EVERY DAY', 'arialbd.ttf', GREEN),
            L((12, 352, 337, 382), 'DISCOUNT STORE', 'impact.ttf', RED)]),
        dict(rect=(602, 287, 786, 350), lines=[
            L((612, 296, 776, 330), 'LAUNDROMAT', 'impact.ttf', RED),
            L((620, 334, 768, 346), 'COIN WASH  -  DRY', 'arialbd.ttf', BLUE)]),
    ],
    # PS-09
    'building_14.png': [
        # the round tattoo-shop logo had its own lettering round a spade
        dict(rect=(168, 660, 259, 755), bg=(30, 30, 32), thr=60, disc=(226, 222, 208), rim=(40, 40, 44), lines=[
            L((180, 697, 247, 718), 'TATTOO', 'BRLNSB.TTF', BLACK)]),
        dict(rect=(471, 671, 779, 728), lines=[
            L((490, 674, 760, 708), 'Hair Studio', 'BRUSHSCI.TTF', BLACK, h=1.0),
            L((520, 711, 730, 725), 'CUTS  -  COLOR  -  STYLE', 'georgia.ttf', BLACK)]),
    ],
    # PS-10
    'building_19.png': [
        dict(rect=(0, 593, 425, 656), lines=[
            L((20, 598, 405, 630), 'DRY CLEANERS', 'BOD_B.TTF', CREAM),
            L((40, 636, 385, 651), 'ALTERATIONS  -  SAME DAY SERVICE', 'arialbd.ttf', CREAM)]),
        dict(rect=(441, 553, 832, 640), lines=[
            L((460, 562, 812, 604), 'FAMILY SHOES', 'BRLNSB.TTF', BLUE),
            L((470, 612, 802, 632), 'SNEAKERS  -  BOOTS  -  DRESS SHOES', 'arialbd.ttf', RED)]),
    ],
    # PS-11
    'building_20.png': [
        dict(rect=(196, 578, 780, 636), lines=[
            L((215, 583, 761, 632), 'BEER  *  WINE  *  ICE', 'impact.ttf', RED)]),
        dict(rect=(236, 560, 268, 582), clone=(-32, 0)),
        dict(rect=(236, 630, 268, 650), clone=(-32, 0)),
        dict(rect=(312, 708, 410, 886), solid=(186, 40, 46), lines=[
            L((322, 760, 400, 790), 'COLD', 'impact.ttf', WHITE),
            L((322, 800, 400, 830), 'BEER', 'impact.ttf', WHITE)]),
    ],
    # PS-12 (the deli ovals imitated a real cold-cut mark)
    'building_21.png': [
        dict(rect=(0, 666, 386, 748), lines=[
            L((20, 676, 366, 718), 'DENTAL OFFICE', 'timesbd.ttf', WHITE),
            L((50, 726, 336, 742), 'FAMILY DENTISTRY', 'arialbd.ttf', WHITE)]),
        dict(rect=(391, 666, 790, 733), lines=[
            L((540, 670, 650, 700), 'DELI', 'arialbd.ttf', WHITE),
            L((420, 706, 770, 726), 'SANDWICHES  -  SUBS  -  SALADS', 'arialbd.ttf', RED)]),
        dict(rect=(391, 734, 790, 765), lines=[
            L((470, 737, 712, 762), 'Grocery', 'COOPBL.TTF', CREAM)]),
        dict(rect=(391, 766, 790, 779), lines=[
            L((400, 767, 780, 778), 'COLD CUTS  -  COLD DRINKS  -  SNACKS', 'arialbd.ttf', RED)]),
    ],
    # PS-14
    'building_22_01.png': [
        dict(rect=(770, 48, 1282, 203), lines=[
            L((800, 85, 1262, 160), 'MEAT MARKET', 'BOD_B.TTF', RED, soft=1.6)]),
    ] + [
        dict(rect=r, solid=(212, 212, 206), lines=[
            L((r[0] + 6, r[1] + 6, r[2] - 6, r[1] + 24), w, 'arialbd.ttf', BLUE, soft=1.3),
            L((r[0] + 6, r[1] + 30, r[2] - 6, r[3] - 8), p, 'impact.ttf', RED, soft=1.3)])
        for r, w, p in [
            ((831, 213, 935, 292), 'CHICKEN', '89c lb'), ((966, 213, 1070, 292), 'PORK CHOPS', '$1.79'),
            ((831, 299, 935, 366), 'GROUND BEEF', '$1.49'), ((966, 299, 1070, 366), 'SODA 2 LTR', '79c'),
            ((831, 376, 935, 445), 'HOT DOGS', '4/$5'), ((966, 376, 1070, 445), 'STEAKS', '$3.99'),
            ((831, 453, 935, 524), 'EGGS', '99c'), ((966, 453, 1070, 524), 'BACON', '$1.99')]
    ],
}

# PZ-02, the tin-sign wall in every SLICE HOUSE (Decorative_Sign.png, 512x512).
# The tins that carried or imitated real marks (cigarette name, motorcycle
# shields, cola bottles and discs, HOLLYWOOD GASOLINE, route shields) become
# plain invented enamel tins in the same cells. The clean tins stay.
DECO = 'Decorative_Sign.png'
TINS = [
    # rect (x0, y0, x1, y1), tin colour, letter colour, words (one line each), fonts
    ((97, 104, 185, 148), (34, 36, 34), (226, 146, 56), ['GARAGE', 'TIRES - OIL'], ['ROCKEB.TTF', 'arialbd.ttf']),
    ((103, 157, 185, 210), (226, 214, 180), (176, 40, 36), ['OPEN', 'LATE'], ['COOPBL.TTF', 'COOPBL.TTF']),
    ((425, 102, 486, 186), (60, 130, 130), (240, 232, 204), ['ICE', 'COLD', 'MILK', 'SHAKES'], ['BRLNSB.TTF'] * 4),
    ((25, 202, 93, 297), (170, 44, 40), (240, 226, 190), ['FRESH', 'PIES', 'DAILY'], ['ROCKEB.TTF'] * 3),
    ((263, 185, 327, 271), (232, 190, 70), (170, 36, 32), ['EAT'], ['COOPBL.TTF']),
    ((102, 278, 182, 336), (96, 60, 40), (238, 220, 180), ['HOT', 'COFFEE'], ['BRITANIC.TTF'] * 2),
    ((255, 280, 352, 334), (36, 70, 120), (236, 210, 120), ['SERVICE', 'STATION'], ['ROCKEB.TTF'] * 2),
    ((25, 344, 128, 408), (190, 52, 40), (244, 232, 200), ['OPEN', '7 DAYS'], ['impact.ttf'] * 2),
    ((136, 344, 232, 403), (230, 222, 196), (40, 90, 140), ['DRIVE-IN', 'CAR HOP'], ['BERNHC.TTF'] * 2),
    ((241, 344, 373, 408), (40, 110, 80), (240, 226, 180), ['HAMBURGERS', 'FRIES - MALTS'], ['COOPBL.TTF', 'arialbd.ttf']),
    ((382, 347, 487, 405), (120, 36, 30), (240, 200, 90), ['BARBECUE', 'PIT COOKED'], ['ROCKEB.TTF', 'arialbd.ttf']),
    ((25, 415, 130, 494), (228, 214, 170), (30, 70, 120), ['SWEET', 'TEA', 'ICE COLD'], ['COOPBL.TTF', 'COOPBL.TTF', 'arialbd.ttf']),
    ((139, 416, 195, 494), (40, 40, 44), (236, 196, 70), ['HOT', 'DOGS'], ['impact.ttf'] * 2),
    ((204, 416, 245, 492), (214, 70, 50), (244, 230, 196), ['PIE', '10c'], ['COOPBL.TTF'] * 2),
    ((365, 412, 471, 493), (60, 120, 130), (244, 226, 170), ['CHEESE', 'BURGERS'], ['COOPBL.TTF'] * 2),
]


# Props whose labels imitated real soft-drink or flour marks (BRANDS-1217 round 2).
_LS = 'Assets/PSXRacing/Art/LifeSim/'
BROWN = (92, 48, 26)
PROPS = [
    ([_LS + 'Pizzeria/Textures/Can_Soda.png', _LS + 'PizzeriaScene/Textures/Can_Soda.png'], 'cola_cans'),
    ([_LS + 'Groceries/Sodas2L.png'], [
        dict(rect=(0, 70, 63, 141), solid=(206, 164, 58), lines=[
            L((4, 92, 59, 118), 'COLA', 'COOPBL.TTF', BROWN, wear=0.1)]),
        dict(rect=(66, 70, 127, 126), solid=(236, 236, 214), lines=[
            L((69, 84, 124, 96), 'LEMON', 'arialbd.ttf', GREEN, wear=0.1),
            L((69, 100, 124, 112), 'LIME', 'arialbd.ttf', GREEN, wear=0.1)]),
        dict(rect=(130, 105, 190, 212), thr=60, lines=[
            L((133, 140, 187, 156), 'GINGER', 'arialbd.ttf', GREEN, wear=0.1),
            L((133, 162, 187, 178), 'ALE', 'arialbd.ttf', GREEN, wear=0.1)]),
        dict(rect=(194, 90, 254, 150), thr=50, lines=[
            L((197, 110, 251, 130), 'SODA', 'arialbd.ttf', WHITE, wear=0.1)]),
    ]),
    ([_LS + 'House/Textures/Bottle.png'], [
        dict(rect=r, solid=(222, 206, 160), lines=[
            L((r[0] + 3, r[1] + 6, r[2] - 3, r[1] + 17), 'ROOT', 'ROCKEB.TTF', BROWN, wear=0.1),
            L((r[0] + 3, r[1] + 19, r[2] - 3, r[3] - 5), 'BEER', 'ROCKEB.TTF', BROWN, wear=0.1)])
        for r in [(2, 127, 59, 157), (64, 127, 121, 157), (125, 127, 157, 157), (161, 127, 194, 157)]
    ]),
    ([_LS + 'Burger/Textures/Soda_fountain.png'], [
        dict(rect=(137, 474, 167, 511), solid=BROWN, lines=[
            L((139, 486, 165, 498), 'COLA', 'arialbd.ttf', CREAM, wear=0.1)]),
        dict(rect=(66, 476, 94, 510), thr=50, lines=[
            L((68, 482, 92, 492), 'LEMON', 'arialbd.ttf', GREEN, wear=0.1),
            L((68, 495, 92, 505), 'LIME', 'arialbd.ttf', GREEN, wear=0.1)]),
    ]),
    ([_LS + 'Pizzeria/Textures/Flour.png', _LS + 'PizzeriaScene/Textures/Flour.png'], [
        dict(rect=(136, 66, 191, 98), thr=45, lines=[
            L((140, 80, 187, 94), 'BAKERS', 'arialbd.ttf', BLUE, wear=0.1)]),
        dict(rect=(134, 128, 192, 198), thr=45, lines=[
            L((138, 140, 188, 160), 'FLOUR', 'ROCKEB.TTF', BLUE, wear=0.1),
            L((138, 166, 188, 175), 'ALL PURPOSE', 'arialbd.ttf', RED, wear=0.1),
            L((138, 182, 188, 190), '25 LB', 'arialbd.ttf', BLUE, wear=0.1)]),
    ]),
]
