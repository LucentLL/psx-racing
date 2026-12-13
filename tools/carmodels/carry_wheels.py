# cars-1213: R32_KH2_HD_v17 ships the body only ("production wheel library IDs are pending"): the game's own
# R32 wheels (gtr_89 v09's Wheel_FL..RR, UV'd on the v09 atlas) are carried over onto the v17 mounts, on a
# dedicated wheel sheet (wheel.png = the v09 atlas, UVs unchanged).
# usage: py -I carry_wheels.py <new raw.obj> <old v09.obj> <out.obj> mountX mountY mountZ
import sys, re
new, old, out = sys.argv[1:4]
mx, my, mz = map(float, sys.argv[4:7])
def parse(p):
    v, vt, vn, objs, cur = [], [], [], [], None
    for l in open(p, encoding='utf-8'):
        if l.startswith('v '): v.append(tuple(map(float, l.split()[1:4])))
        elif l.startswith('vt '): vt.append(tuple(map(float, l.split()[1:3])))
        elif l.startswith('vn '): vn.append(tuple(map(float, l.split()[1:4])))
        elif l.startswith('o '): cur = {'name': l[2:].strip(), 'faces': []}; objs.append(cur)
        elif l.startswith('f ') and cur is not None: cur['faces'].append([tuple(int(x) if x else 0 for x in (c.split('/') + ['', ''])[:3]) for c in l.split()[1:]])
    return v, vt, vn, objs
nl = open(new, encoding='utf-8').read().rstrip('\n').split('\n')
nv = sum(1 for l in nl if l.startswith('v ')); nvt = sum(1 for l in nl if l.startswith('vt ')); nvn = sum(1 for l in nl if l.startswith('vn '))
v, vt, vn, objs = parse(old)
add = []
ov, ovt, ovn = [], [], []
for o in objs:
    n = re.sub('[^a-z]', '', o['name'].lower())
    m = re.match(r'^wheel.*(fl|fr|rl|rr)$', n)
    if not m: continue
    ids = sorted({c[0] for f in o['faces'] for c in f})
    xs = [v[i - 1][0] for i in ids]; ys = [v[i - 1][1] for i in ids]; zs = [v[i - 1][2] for i in ids]
    cx, cy, cz = (min(xs) + max(xs)) / 2, (min(ys) + max(ys)) / 2, (min(zs) + max(zs)) / 2
    r = (max(ys) - min(ys)) / 2
    s = my / r
    tx = mx if cx > 0 else -mx; tz = mz if cz > 0 else -mz
    print('%s old centre %.3f %.3f %.3f r %.3f width %.3f -> %.3f %.3f %.3f scale %.4f' % (o['name'], cx, cy, cz, r, max(xs) - min(xs), tx, my, tz, s))
    vm, tm, nm = {}, {}, {}
    add.append('o Wheel_' + m.group(1).upper()); add.append('usemtl Wheel')
    for f in o['faces']:
        cs = []
        for a, b, c in f:
            if a not in vm:
                p = v[a - 1]; ov.append((tx + (p[0] - cx) * s, my + (p[1] - cy) * s, tz + (p[2] - cz) * s)); vm[a] = nv + len(ov)
            if b and b not in tm: ovt.append(vt[b - 1]); tm[b] = nvt + len(ovt)
            if c and c not in nm: ovn.append(vn[c - 1]); nm[c] = nvn + len(ovn)
            cs.append('%d/%s/%s' % (vm[a], tm[b] if b else '', nm[c] if c else ''))
        add.append('f ' + ' '.join(cs))
lines = nl + ['v %.6f %.6f %.6f' % p for p in ov] + ['vt %.6f %.6f' % p for p in ovt] + ['vn %.4f %.4f %.4f' % p for p in ovn] + add
open(out, 'w', encoding='utf-8', newline='\n').write('\n'.join(lines) + '\n')
print('wrote', out, 'wheels verts', len(ov))
