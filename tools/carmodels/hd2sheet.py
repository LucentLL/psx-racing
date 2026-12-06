# cars-1206: the game's Classic 512x256 sheet from a 2048x1024 HD colour map, as
# the 11-11 HD batches made theirs: RGB = the 4x4 box mean, alpha (the material
# class) = each block's commonest value. Also the 512 lamp map (box mean of all
# four channels) and a check against an artist's own 512 copy.
# Usage: py -I hd2sheet.py colour <hd.png> <out 512.png> [compare 512.png]
#        py -I hd2sheet.py lamps  <hd lamp map.png> <out 512.png>
import sys
import numpy as np
from PIL import Image

def box4(a):
    h, w = a.shape[0] // 4, a.shape[1] // 4
    return a.reshape(h, 4, w, 4, *a.shape[2:]).astype(np.float64).mean(axis=(1, 3))

mode, src, dst = sys.argv[1:4]
im = Image.open(src)
if mode == 'colour':
    a = np.asarray(im.convert('RGBA'))
    if a.shape[1] % 512 or a.shape[0] % 256 or a.shape[1] // 512 != 4: raise SystemExit('not a 2048x1024 sheet: %s' % (a.shape,))
    rgb = np.round(box4(a[..., :3]))
    h, w = a.shape[0] // 4, a.shape[1] // 4
    blk = a[..., 3].reshape(h, 4, w, 4).transpose(0, 2, 1, 3).reshape(h, w, 16)
    alpha = np.zeros((h, w))
    for y in range(h):
        for x in range(w):
            v, c = np.unique(blk[y, x], return_counts=True)
            alpha[y, x] = v[np.argmax(c)]
    out = np.concatenate([rgb, alpha[..., None]], -1).astype(np.uint8)
    Image.fromarray(out, 'RGBA').save(dst)
    print('sheet', dst, out.shape, 'alpha values', sorted(np.unique(out[..., 3]))[:8])
    if len(sys.argv) > 4:
        ref = np.asarray(Image.open(sys.argv[4]).convert('RGBA')).astype(np.int32)
        d = np.abs(ref - out.astype(np.int32))
        print('vs %s: RGB mean %.2f max %d, alpha differs in %d texels' % (sys.argv[4], d[..., :3].mean(), d[..., :3].max(), int((d[..., 3] > 0).sum())))
else:
    a = np.asarray(im.convert('RGBA')).astype(np.float64)
    if im.mode in ('RGB', 'L'): a[..., 3] = 0
    out = np.clip(np.round(box4(a)), 0, 255).astype(np.uint8)
    Image.fromarray(out, 'RGBA').save(dst)
    print('lamps', dst, out.shape, 'nonzero texels per channel', [int((out[..., c] > 0).sum()) for c in range(4)])
