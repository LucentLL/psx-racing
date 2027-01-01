"""The rim size every car leaves the factory on, out of the tire labels of gt4_specs.json ("205/55 R16"), for the wheel shop (WheelSize.Stock).
   python tools/gt4/wheel_stock.py <gt4_specs.json> <rg2_cars.json> <out: Resources/wheel_stock.txt>
One line a car: id, front rim, rear rim (inches); "?" behind it: the sheet has no such car, the size is assumed (ASSUMED below)."""
import json, re, sys
ASSUMED = {'Nissan 240SX `94': (15, 15), 'Honda ACCORD Coupe Type S `99': (16, 16), 'Chevrolet Corvette Z06 (C5) `99': (17, 18), 'Chevrolet Camaro SS 350 `67': (14, 14), 'Pony Coupe GT `96': (16, 16)}
specs, cars = json.load(open(sys.argv[1], encoding='utf-8-sig'))['cars'], json.load(open(sys.argv[2], encoding='utf-8-sig'))
if isinstance(cars, dict): cars = max((v for v in cars.values() if isinstance(v, list)), key=len)
key = lambda s: re.sub(r'[^a-z0-9]', '', s.lower()); by = {}
for k, v in specs.items(): by.setdefault(key(k), v)
out = []
for c in cars:
    v = by.get(key(c['name'])); rims = []
    for ax in 'FR':
        m = re.match(r'\d+/[\d.]+\s*Z?R\s*(\d+)', str((v or {}).get('Tyre Size (%s)' % ax)))
        rims.append(int(m[1]) if m else ASSUMED[c['name']]['FR'.index(ax)])
    for ax, rim in zip('FR', rims):
        aspect = (c['tyre%sDiaMm' % ax] - rim * 25.4) / 2 / (c['tyre%sWidthMm' % ax] or 1) * 100
        if not 25 <= aspect <= 90 or not v: print(c['name'], ax, rim, 'in, tire', c['tyre%sWidthMm' % ax], 'aspect %.0f' % aspect, '' if v else 'ASSUMED')
    out.append('%s %d %d%s' % (c['id'], rims[0], rims[1], '' if v else ' ?'))
open(sys.argv[3], 'w', encoding='ascii', newline='\n').write('\n'.join(out) + '\n'); print(len(out), 'cars')
