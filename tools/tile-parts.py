# ONE CITY FROM SEVERAL EDITORS (review144, 2026-12-25; the parts are made by CityTileBake with PSX_BAKE_ROWS and PSX_BAKE_WARM).
#   tile-parts.py same <part folder> <whole city folder> [older files first ...]   are the part's tiles, byte for byte, those of the whole city?
#   tile-parts.py join <new folder> <39140> <part folder> <part folder> ...        one city: hard links on the same drive (no space), else copies; its manifest last
# join writes nothing unless every tile is there once, in its size, and all parts carry the same fingerprint, format, settings and trees.
import os, shutil, sys, collections
def man(d):
    h, t = {}, []
    raw = open(os.path.join(d, 'manifest.txt'), 'rb').read().decode('utf-8-sig')
    for l in raw.splitlines():
        if l.startswith('#') or not l.strip(): continue
        if '=' in l: k, v = l.split('=', 1); h[k] = v
        else: x, z, b = l.split(','); t.append((int(x), int(z), int(b)))
    return raw, h, t
name = lambda x, z: 't%d_%d.bin' % (x, z)
def same(part, whole, first):
    _, h, t = man(part); eq = 0; bad = []; rows = collections.Counter()
    for x, z, b in t:
        p = next((os.path.join(d, name(x, z)) for d in first + [whole] if os.path.exists(os.path.join(d, name(x, z)))), None)
        a = open(os.path.join(part, name(x, z)), 'rb').read(); c = open(p, 'rb').read() if p else b''
        if a == c: eq += 1
        else: bad.append((x, z, len(a) - len(c))); rows[z] += 1
    print('%d tiles, rows %d to %d, %s: %d the same byte for byte, %d not' % (len(t), min(q[1] for q in t), max(q[1] for q in t), h.get('fingerprint', '')[:12], eq, len(bad)))
    for z in sorted(rows): print('   row %d: %d' % (z, rows[z]))
    print('   ' + ' '.join('%d,%d(%+d)' % q for q in bad[:60])); return 0 if not bad else 1
def join(new, want, parts):
    bad = []; heads = []; seen = {}; body = []
    for d in parts:
        raw, h, t = man(d); heads.append((d, h, raw))
        if int(h.get('tiles', -1)) != len(t): bad.append('%s: its manifest names %s tiles and lists %d' % (d, h.get('tiles'), len(t)))
        for x, z, b in t:
            f = os.path.join(d, name(x, z))
            if (x, z) in seen: bad.append('%s is in two parts: %s, %s' % (name(x, z), seen[(x, z)], d))
            seen[(x, z)] = d
            if not os.path.exists(f) or os.path.getsize(f) != b: bad.append('%s: not there or not in its size' % f)
            body.append((z, x, b, f))
    a = heads[0][1]; cut = lambda n: n.split(' baked ')[0]
    for d, h, _ in heads[1:]:
        for k in ('format', 'fingerprint', 'settings', 'trees'):
            if h.get(k) != a.get(k): bad.append('%s: %s is %s, the first part has %s' % (d, k, h.get(k), a.get(k)))
        if cut(h['note']) != cut(a['note']): bad.append('%s: %s / %s' % (d, h['note'], a['note']))
    xs, zs = [k[0] for k in seen], [k[1] for k in seen]; full = (max(xs) - min(xs) + 1) * (max(zs) - min(zs) + 1)
    if len(seen) != full or full != want: bad.append('%d tiles, the block from %d,%d to %d,%d has %d, ordered are %d' % (len(seen), min(xs), min(zs), max(xs), max(zs), full, want))
    if os.path.exists(new) and os.listdir(new): bad.append('%s is not empty' % new)
    for b in bad[:20]: print('NO:', b)
    if bad: print('NOTHING IS JOINED'); return 1
    os.makedirs(new, exist_ok=True); links = 0
    for z, x, b, f in body:
        to = os.path.join(new, name(x, z))
        try: os.link(f, to); links += 1
        except OSError: shutil.copyfile(f, to)
        if os.path.getsize(to) != b: print('NO:', to, 'has another size'); return 1
    body.sort(); raw = heads[0][2]; eol = '\r\n' if '\r\n' in raw else '\n'; out = []
    for l in raw.splitlines():
        if l.startswith('cover='): l = 'cover=all'
        elif l.startswith('tiles='): l = 'tiles=%d' % len(body)
        elif l.startswith('note='): l += ', from %d parts' % len(parts)
        elif l and not l.startswith('#') and '=' not in l: continue
        out.append(l)
    out += ['%d,%d,%d' % (x, z, b) for z, x, b, _ in body]
    open(os.path.join(new, 'manifest.txt'), 'wb').write((eol.join(out) + eol).encode('utf-8'))
    print('JOINED: %d tiles from %d parts, %d as links, %.0f MB, %s' % (len(body), len(parts), links, sum(q[2] for q in body) / 1048576, a['fingerprint'][:12])); return 0
if __name__ == '__main__':
    if len(sys.argv) >= 4 and sys.argv[1] == 'same': sys.exit(same(sys.argv[2], sys.argv[3], sys.argv[4:]))
    if len(sys.argv) >= 6 and sys.argv[1] == 'join': sys.exit(join(sys.argv[2], int(sys.argv[3]), sys.argv[4:]))
    print(open(__file__, encoding='utf-8').read().split('import os')[0]); sys.exit(2)
