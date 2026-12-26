# THE PITS' THINGS (dragstrip145, 2026-12-26): tires, a gas can, a tool cart, an air compressor and a drum out of the owner's bought garage pack, made
# small: one picture (2048), one file of meshes. Paid content and a public repository: neither is ever committed (Resources/DragStrip/Kit is
# gitignored); tools/drag-kit.ps1 lays them into a project. No maker's name stays on them. Made once, with python and Blender:
#   python -I tools/dragstrip/pitkit.py <pack.unitypackage> <work folder> <kit folder>
import gzip, os, re, subprocess, sys, tarfile
import numpy as np
from PIL import Image
PACK, WORK, KIT = sys.argv[1:4]; HERE = os.path.dirname(os.path.abspath(__file__)); os.makedirs(WORK, exist_ok=True); os.makedirs(KIT, exist_ok=True)
NAMES = ['Tire', 'JerryCan', 'AirCompressor', 'Cart', 'Barell']; WANT = re.compile(r'MarioParadiso/(Mesh|Textures)/(%s)(_Albedo|_AO)?\.(fbx|png)$' % '|'.join(NAMES))
if not all(os.path.isfile(os.path.join(WORK, n + e)) for n in NAMES for e in ('.fbx', '_Albedo.png', '_AO.png')):
    held = {}; name = {}
    with gzip.open(PACK, 'rb') as z, tarfile.open(fileobj=z, mode='r|') as t:
        for m in t:
            p = m.name.split('/')
            if len(p) < 2: continue
            if p[-1] == 'asset' and m.isfile() and m.size < 90e6: held = {p[-2]: t.extractfile(m).read()}
            elif p[-1] == 'pathname':
                n = t.extractfile(m).read().decode('utf8', 'replace').split('\n')[0]
                if WANT.search(n) and p[-2] in held: open(os.path.join(WORK, os.path.basename(n)), 'wb').write(held[p[-2]])
def pic(n, size):
    a = np.asarray(Image.open(os.path.join(WORK, n + '_Albedo.png')).convert('RGB').resize((size, size), Image.LANCZOS), np.float32) / 255
    o = np.asarray(Image.open(os.path.join(WORK, n + '_AO.png')).convert('L').resize((size, size), Image.LANCZOS), np.float32) / 255
    return a, o[..., None]
S = 2048; out = np.full((S, S, 3), .5, np.float32); rng = np.random.default_rng(5)
CELL = {'Tire': (0, 0, 1024), 'AirCompressor': (1024, 0, 1024), 'Cart': (0, 1024, 1024), 'JerryCan': (1024, 1024, 512), 'Barell': (1536, 1024, 512)}   # x, y from the top, size
for n, (x, y, z) in CELL.items():
    a, o = pic(n, z)
    if n == 'AirCompressor':   # (the maker's sign on the tank goes: plain paint of the tank's other side over it, soft at its edges)
        x0, x1, y0, y1 = [int(v * z) for v in (.190, .455, .655, .780)]; h, w = y1 - y0, x1 - x0; src = a[int(.21 * z):int(.21 * z) + h, int(.21 * z):int(.21 * z) + (w + 1) // 2]; src = np.concatenate([src, src[:, ::-1]], 1)[:, :w]
        yy, xx = np.mgrid[0:h, 0:w]; k = np.clip(np.minimum(np.minimum(xx, w - 1 - xx), np.minimum(yy, h - 1 - yy)) / 10., 0, 1)[..., None]; a[y0:y1, x0:x1] = a[y0:y1, x0:x1] * (1 - k) + src * k
    if n == 'JerryCan':        # (a gas can is red over here; the paint's own wear stays)
        g = a.max(2, keepdims=True); green = np.clip((a[..., 1:2] - np.maximum(a[..., 0:1], a[..., 2:3]) - .015) * 25, 0, 1); red = np.clip(g / .16, .35, 1.25) * np.array([.50, .050, .035], np.float32); a = a * (1 - green) + red * green
    out[y:y + z, x:x + z] = a * (.25 + .75 * o)
Image.fromarray((np.clip(out, 0, 1) * 255 + .5).astype(np.uint8)).save(os.path.join(KIT, 'drag_pit.png'), optimize=True)
blender = r'C:\Program Files\Blender Foundation\Blender 4.1\blender.exe'
r = subprocess.run([blender, '--background', '--python-exit-code', '3', '--python', os.path.join(HERE, 'pitkit_mesh.py'), '--', WORK, os.path.join(KIT, 'drag_pit.bytes')] + ['%s:%g:%g:%g' % (n, CELL[n][0] / S, 1 - (CELL[n][1] + CELL[n][2]) / S, CELL[n][2] / S) for n in NAMES], capture_output=True, text=True)
print('\n'.join(l for l in r.stdout.splitlines() if l.startswith('PIT'))); sys.exit(0 if r.returncode == 0 and os.path.isfile(os.path.join(KIT, 'drag_pit.bytes')) else 'PITKIT FAILED\n' + r.stdout[-1500:] + r.stderr[-1500:])
